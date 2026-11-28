using System.Text;
using Geef.Atelier.Core.Domain.FactCheck;

namespace Geef.Atelier.Infrastructure.Pipeline.Direct;

/// <summary>
/// The block <c>&lt;material&gt;</c> of the prompts that check a text or plan its revision: the request, the answers, the profile and
/// the files. Shared by the fact check and the roles of the review rounds; each passes its own rule that defuses tag-like text.
/// Without <c>change</c> the output is that of the measured fact check, character for character.
/// </summary>
internal static class MaterialBlock
{
    /// <summary>Content of an empty part.</summary>
    public const string NoneValue = "none";

    /// <summary>
    /// Appends the block for <paramref name="material"/>. Every file is given in full; with <see cref="FactCheckScope.WithoutFiles"/>
    /// only its id and name, followed by the file map. A non-blank <paramref name="change"/>, the newest change the person asked for,
    /// follows as <c>&lt;change&gt;</c>.
    /// </summary>
    public static void Append(StringBuilder prompt, FactMaterial material, Func<string, string> defuse, string? change = null)
    {
        prompt.Append("<material>\n");
        prompt.Append("<request>").Append(defuse(material.Request.Trim())).Append("</request>\n");
        prompt.Append("<answers_by_person>").Append(Lines([.. material.PersonAnswers, .. (material.Changes ?? []).Select(c => c.Marked)], defuse)).Append("</answers_by_person>\n");
        prompt.Append("<answers_by_assistant>").Append(Lines(material.AssistantAnswers, defuse)).Append("</answers_by_assistant>\n");
        prompt.Append("<about_the_person>").Append(string.IsNullOrWhiteSpace(material.Profile) ? NoneValue : defuse(material.Profile.Trim())).Append("</about_the_person>\n");
        AppendFiles(prompt, material, defuse);
        if (!string.IsNullOrWhiteSpace(change))
            prompt.Append("<change>").Append(defuse(change.Trim())).Append("</change>\n");
        prompt.Append("</material>\n");
    }

    /// <summary>Appends <paramref name="text"/> with unified line ends between the lines <c>&lt;tag&gt;</c> and <c>&lt;/tag&gt;</c>.</summary>
    public static void AppendTagged(StringBuilder prompt, string tag, string text, Func<string, string> defuse) =>
        prompt.Append('<').Append(tag).Append(">\n").Append(defuse(Content(text))).Append("\n</").Append(tag).Append(">\n");

    private static void AppendFiles(StringBuilder prompt, FactMaterial material, Func<string, string> defuse)
    {
        if (material.Files.Count == 0 && (material.Scope == FactCheckScope.Full || string.IsNullOrWhiteSpace(material.FileMap)))
        {
            prompt.Append("<files>").Append(NoneValue).Append("</files>\n");
            return;
        }

        prompt.Append("<files>\n");
        foreach (var file in material.Files)
        {
            var open = $"<source id=\"{Attribute(file.Id, defuse)}\" name=\"{Attribute(file.FileName, defuse)}\"";
            if (material.Scope == FactCheckScope.WithoutFiles)
                prompt.Append(open).Append(" content=\"left out\" />\n");
            else
                prompt.Append(open).Append(">\n").Append(defuse(Content(file.Text))).Append("\n</source>\n");
        }
        if (material.Scope == FactCheckScope.WithoutFiles && !string.IsNullOrWhiteSpace(material.FileMap))
            prompt.Append("<file_map>\n").Append(defuse(material.FileMap.Trim())).Append("\n</file_map>\n");
        prompt.Append("</files>\n");
    }

    private static string Lines(IReadOnlyList<string> lines, Func<string, string> defuse)
    {
        var kept = lines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => defuse(l.Trim())).ToList();
        return kept.Count == 0 ? NoneValue : "\n" + string.Join('\n', kept) + "\n";
    }

    private static string Content(string text) =>
        (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim('\n');

    private static string Attribute(string value, Func<string, string> defuse) =>
        defuse(value.Replace('"', '\'').Replace('\n', ' ').Replace('\r', ' '));
}
