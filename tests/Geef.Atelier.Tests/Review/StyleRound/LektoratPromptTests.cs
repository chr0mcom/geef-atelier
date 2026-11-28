using System.Security.Cryptography;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Infrastructure.Pipeline.Review.Style;

namespace Geef.Atelier.Tests.Review.StyleRound;

public sealed class LektoratPromptTests
{
    /// <summary>SHA-256 of the prompt template the resource is a byte-exact copy of.</summary>
    private const string TemplateSha256 = "5ab9f012c60e4499b3ed56bc17a31d4b1be9f066820a4767c82193801922f019";

    [Fact]
    public void The_embedded_prompt_is_the_template_byte_for_byte()
    {
        using var stream = typeof(StyleEditor).Assembly.GetManifestResourceStream(StyleEditor.PromptResourceName);
        Assert.NotNull(stream);
        var hash = Convert.ToHexStringLower(SHA256.HashData(stream));

        Assert.Equal(TemplateSha256, hash);
        Assert.Equal("lektorat-1", StyleEditor.PromptVersion);
    }

    [Fact]
    public void The_prompt_text_is_read_whole()
    {
        var prompt = StyleEditor.PromptFile;

        Assert.StartsWith("# Lektorat", prompt, StringComparison.Ordinal);
        Assert.EndsWith("<textsorte></textsorte>\n<befund></befund>\n\n<text>\n[TEXT EINFÜGEN]\n</text>\n", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void The_system_message_ends_with_the_last_separator_before_the_placeholders()
    {
        var (system, _) = StylePassEnvelope.SplitPrompt(StyleEditor.PromptFile);

        Assert.StartsWith("# Lektorat", system, StringComparison.Ordinal);
        Assert.EndsWith("\n---", system.TrimEnd('\n'), StringComparison.Ordinal);
        Assert.DoesNotContain("[TEXT EINFÜGEN]", system, StringComparison.Ordinal);
    }
}
