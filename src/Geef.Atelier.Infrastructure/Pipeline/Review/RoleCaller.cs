using System.Diagnostics;
using System.Net;
using Geef.Atelier.Application.Pricing;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Infrastructure.Pipeline.Direct.FactCheck;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>
/// <see cref="IRoleCaller"/> over the gateway for one run. <paramref name="slotFallback"/> is the substitute rule
/// (<see cref="SlotFallback.For"/> in production), <paramref name="domain"/> the model domain of the run.
/// </summary>
internal sealed class RoleCaller(
    ILlmClientResolver resolver,
    IModelCallGate gate,
    IRunBudget budget,
    Func<ModelSlot, string, ModelDomain, ModelCandidate?> slotFallback,
    ModelDomain domain,
    IPricingCatalog? pricing,
    ICostAccumulator? costs,
    ILogger<RoleCaller> logger) : IRoleCaller
{
    /// <inheritdoc/>
    public async Task<RoleResult<T>> CallAsync<T>(RoleCall call, Func<string, T?> parse, CancellationToken ct) where T : class
    {
        var first = await AttemptAsync(call, call.Profile.Provider, call.Profile.Model, call.Timeout, parse, ct);
        if (first.Value is not null || !call.AllowFallback || !IsWorthASecondAttempt(first.ErrorCode)
            || slotFallback(call.Slot, call.Profile.Provider, domain) is not { } substitute)
            return first;

        logger.LogWarning("{Role}: the call to {Provider}/{Model} failed ({Code}); trying {Substitute} once.",
            call.Profile.Name, first.Provider, first.Model, first.ErrorCode, substitute);
        var second = await AttemptAsync(call, substitute.Provider, substitute.Model, call.FallbackTimeout, parse, ct);
        return second.ErrorCode is RoleErrorCodes.Budget or RoleErrorCodes.OutOfTime
            ? first
            : second with { Calls = first.Calls + second.Calls };
    }

    private static bool IsWorthASecondAttempt(string? errorCode) => errorCode is
        RoleErrorCodes.QueueTimeout or RoleErrorCodes.Timeout or RoleErrorCodes.Unreachable
        or RoleErrorCodes.Refusal or RoleErrorCodes.NoJson or RoleErrorCodes.UnusableJson;

    private async Task<RoleResult<T>> AttemptAsync<T>(RoleCall call, string provider, string model, TimeSpan timeout,
        Func<string, T?> parse, CancellationToken ct) where T : class
    {
        RoleResult<T> NoCall(string code) => new(null, code, model, provider, 0);

        var left = budget.TimeLeft(call.Slot);
        if (left <= LlmFactChecker.ProxyTimeoutMargin)
            return NoCall(RoleErrorCodes.OutOfTime);

        using var lease = await gate.EnterAsync(provider, left, ct);
        if (lease is null)
        {
            logger.LogWarning("{Role}: no slot for {Provider} became free in time.", call.Profile.Name, provider);
            return NoCall(RoleErrorCodes.QueueTimeout);
        }

        left = budget.TimeLeft(call.Slot);
        if (left <= LlmFactChecker.ProxyTimeoutMargin)
            return NoCall(RoleErrorCodes.OutOfTime);
        var limit = timeout < left ? timeout : left;

        ILlmClient client;
        LlmRequest request;
        try
        {
            var (resolved, resolvedModel, maxTokens) = resolver.ForProfile(provider, model, call.MaxTokens);
            var (tools, toolChoice, responseFormat) = StructuredOutput.Build(call.Tool, resolver.SupportsStructuredOutputs(provider));
            client = resolved;
            model = resolvedModel;
            request = new LlmRequest
            {
                Model = resolvedModel,
                SystemPrompt = call.System,
                UserPrompt = call.User,
                MaxTokens = maxTokens,
                Tools = tools,
                ToolChoice = toolChoice,
                ResponseFormat = responseFormat,
                ReasoningEffort = string.IsNullOrWhiteSpace(call.ReasoningEffort) ? null : call.ReasoningEffort,
                DisableFailover = true,
                ProxyTimeoutSeconds = LlmFactChecker.ProxyTimeoutSeconds(limit),
            };
        }
        catch (Exception ex)
        {
            logger.LogError("{Role}: no client for {Provider} ({Error}).", call.Profile.Name, provider, ex.ToRedactedLogText());
            return NoCall(RoleErrorCodes.Unreachable);
        }

        if (!budget.TryTakeCall(call.Slot, call.System.Length + call.User.Length))
        {
            logger.LogWarning("{Role}: the call or input budget of the run is used up.", call.Profile.Name);
            return NoCall(RoleErrorCodes.Budget);
        }

        var watch = Stopwatch.StartNew();
        RoleResult<T> Failed(string code, string detail)
        {
            logger.LogWarning("{Role}: {Provider}/{Model} failed after {DurationMs} ms ({Code}, {Detail}).",
                call.Profile.Name, provider, model, watch.ElapsedMilliseconds, code, detail);
            return new RoleResult<T>(null, code, model, provider, 1);
        }

        LlmResponse response;
        using var ownLimit = new CancellationTokenSource(limit);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, ownLimit.Token);
        try
        {
            response = await client.CompleteAsync(request, linked.Token);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return Failed(RoleErrorCodes.Timeout, "own time limit");
        }
        catch (HttpRequestException ex) when (LlmFactChecker.IsQueueTimeout(ex))
        {
            return Failed(RoleErrorCodes.QueueTimeout, "no free slot at the gateway");
        }
        catch (HttpRequestException ex) when (ex.ErrorCode() == LlmApiError.CliTimeoutCode || ex.StatusCode == HttpStatusCode.GatewayTimeout)
        {
            return Failed(RoleErrorCodes.Timeout, "the gateway ended the call at its limit");
        }
        catch (HttpRequestException ex)
        {
            return Failed(RoleErrorCodes.Unreachable, $"status {(int?)ex.StatusCode}, error code {ex.ErrorCode()}");
        }
        catch (Exception ex)
        {
            return Failed(RoleErrorCodes.Unreachable, ex.GetType().Name);
        }

        RecordCost(call, response, provider, model);

        if (!string.IsNullOrWhiteSpace(response.Refusal))
            return Failed(RoleErrorCodes.Refusal, $"finish reason {response.FinishReason}");
        if (StructuredOutput.ExtractJson(response) is not { } json || !json.Contains('{'))
            return Failed(RoleErrorCodes.NoJson, $"finish reason {response.FinishReason}");

        T? value;
        try
        {
            value = parse(json);
        }
        catch (Exception ex)
        {
            return Failed(RoleErrorCodes.UnusableJson, ex.GetType().Name);
        }
        if (value is null)
            return Failed(RoleErrorCodes.UnusableJson, $"finish reason {response.FinishReason}");

        logger.LogInformation("{Role}: {Provider}/{Model} answered in {DurationMs} ms.", call.Profile.Name, provider, model, watch.ElapsedMilliseconds);
        return new RoleResult<T>(value, null, model, provider, 1);
    }

    private void RecordCost(RoleCall call, LlmResponse response, string provider, string model)
    {
        if (costs is null)
            return;
        try
        {
            var usage = response.TokenUsage;
            var cached = usage.CachedInputTokens ?? 0;
            var costEur = (response.CostUsd is { } usd ? pricing?.ConvertUsdToEur(usd) : null)
                ?? pricing?.CalculateCostEur(model, usage.InputTokens, usage.OutputTokens, provider, cachedInputTokens: cached);
            costs.RecordActorCost(call.Iteration, call.Actor, call.Profile.Name, model, usage.InputTokens, usage.OutputTokens, costEur,
                providerName: provider, cachedInputTokens: cached, reasoningTokens: usage.ReasoningTokens ?? 0);
        }
        catch (Exception ex)
        {
            logger.LogError("{Role}: the cost of a call could not be recorded: {Error}", call.Profile.Name, ex.ToRedactedLogText());
        }
    }
}
