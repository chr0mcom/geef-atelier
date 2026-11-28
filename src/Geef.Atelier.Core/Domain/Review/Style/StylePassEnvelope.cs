namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>The request and answer format of the style editor model.</summary>
public static class StylePassEnvelope
{
    /// <summary>Splits the prompt file into the system message and the template of the data block.</summary>
    public static (string System, string DataTemplate) SplitPrompt(string promptFile) => throw new NotImplementedException();

    /// <summary>The data block (user message) for <paramref name="text"/>.</summary>
    public static string BuildData(string text, string? textsorte, StyleConstraints constraints) => throw new NotImplementedException();

    /// <summary>The condition lines; empty when there is no condition.</summary>
    public static string Auflagen(StyleConstraints constraints) => throw new NotImplementedException();

    /// <summary>Reads the answer of the model about <paramref name="original"/>.</summary>
    public static StyleAnswer Parse(string? response, string original) => throw new NotImplementedException();

    /// <summary>Defuses the marks of the request format in <paramref name="text"/>.</summary>
    public static string Defuse(string text) => throw new NotImplementedException();

    /// <summary>Undoes <see cref="Defuse"/>.</summary>
    public static string Restore(string text) => throw new NotImplementedException();
}
