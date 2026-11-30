using Geef.Atelier.Core.Domain.Crew.Models;

namespace Geef.Atelier.Tests.Domain.Crew.Models;

public sealed class CliRouteTests
{
    [Theory]
    [InlineData("openrouter", "anthropic/claude-opus-5", VendorFamily.Anthropic)]
    [InlineData("claude-cli", "anything", VendorFamily.Anthropic)]
    [InlineData("codex-cli", "anything", VendorFamily.OpenAi)]
    [InlineData("openai-direct", "o1", VendorFamily.OpenAi)]
    [InlineData("openrouter", "google/gemini-4-neon", VendorFamily.Google)]
    [InlineData("google-ai-studio", "models/gemini-3.6-flash", VendorFamily.Google)]
    [InlineData("xai", "grok-4.5", VendorFamily.Other)]
    [InlineData("deepseek", "deepseek-v4-pro", VendorFamily.Other)]
    public void FamilyOfRecognisesVendors(string provider, string model, VendorFamily expected) =>
        Assert.Equal(expected, CliRoute.FamilyOf(provider, model));

    [Theory]
    [InlineData("claude-opus-4.8", "anthropic/claude-opus-4-8", true)]
    [InlineData("claude-opus-latest", "claude-opus-5-5", true)]
    [InlineData("claude-opus-5-5", "claude-opus-latest", true)]
    [InlineData("claude-sonnet-latest", "claude-opus-5-5", false)]
    [InlineData("claude-opus-5", "claude-opus-5-5", false)]
    [InlineData("gpt-6.2-sol", "gpt-6.2-astra", false)]
    [InlineData("gpt-6.2-sol", "openai/gpt-6.2-sol", true)]
    [InlineData("gpt-sol-latest", "gpt-6.2-sol", true)]
    [InlineData("gpt-6.2-sol", "gpt-sol-latest", true)]
    [InlineData("gpt-sol-latest", "gpt-6.2-astra", false)]
    [InlineData("gpt-astra-latest", "claude-opus-latest", false)]
    [InlineData("gpt-oss-latest", "gpt-oss-120b", false)]
    public void IsSameModelComparesAcrossSpellingsAndClaudeAliases(string a, string b, bool expected) =>
        Assert.Equal(expected, CliRoute.IsSameModel(a, b));
}
