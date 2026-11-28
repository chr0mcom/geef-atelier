using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Microsoft.Extensions.Options;

namespace Geef.Atelier.Tests.Review.Roles;

public sealed class ModelCallGateTests
{
    private static ModelCallGate Gate() => new(Options.Create(new ReviewOptions()));

    [Fact]
    public async Task Each_provider_has_its_own_limit()
    {
        var gate = Gate();
        var none = TimeSpan.Zero;

        Assert.NotNull(await gate.EnterAsync("codex-cli", none, default));
        Assert.Null(await gate.EnterAsync("codex-cli", none, default));
        for (var i = 0; i < 3; i++)
            Assert.NotNull(await gate.EnterAsync("claude-cli", none, default));
        Assert.Null(await gate.EnterAsync("claude-cli", none, default));
        Assert.NotNull(await gate.EnterAsync("openrouter", none, default));
        Assert.NotNull(await gate.EnterAsync("openrouter", none, default));
        Assert.Null(await gate.EnterAsync("openrouter", none, default));
    }

    [Fact]
    public async Task A_provider_without_a_limit_never_waits()
    {
        var gate = Gate();
        for (var i = 0; i < 20; i++)
            Assert.NotNull(await gate.EnterAsync("ollama", TimeSpan.Zero, default));
    }

    [Fact]
    public async Task Disposing_releases_the_slot_once()
    {
        var gate = Gate();
        var first = await gate.EnterAsync("codex-cli", TimeSpan.Zero, default);
        var waiting = gate.EnterAsync("codex-cli", TimeSpan.FromSeconds(30), default);
        Assert.False(waiting.IsCompleted);

        first!.Dispose();
        first.Dispose();

        Assert.NotNull(await waiting);
        Assert.Null(await gate.EnterAsync("codex-cli", TimeSpan.Zero, default));
    }

    [Fact]
    public async Task Waiting_ends_with_the_cancellation_and_with_a_negative_wait()
    {
        var gate = Gate();
        await gate.EnterAsync("codex-cli", TimeSpan.Zero, default);
        Assert.Null(await gate.EnterAsync("codex-cli", TimeSpan.FromSeconds(-5), default));

        using var cancel = new CancellationTokenSource();
        var waiting = gate.EnterAsync("codex-cli", TimeSpan.MaxValue, cancel.Token);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }
}
