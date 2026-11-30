using System.Text;
using Geef.Atelier.Infrastructure.Sources.Extraction;

namespace Geef.Atelier.Tests.Sources;

/// <summary>The plain reference of neutralising page-marker look-alikes line by line, to compare the production code with.</summary>
internal static class PageMarkerReference
{
    /// <summary>Returns <paramref name="text"/> with every line that looks like a page marker neutralised.</summary>
    public static string DefusePageMarkerLines(this string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!text.Contains("[[", StringComparison.Ordinal))
            return text;

        var builder = new StringBuilder(text.Length + 16);
        var first = true;
        foreach (var line in text.Split('\n'))
        {
            if (!first)
                builder.Append('\n');
            first = false;
            builder.Append(line.DefusePageMarker());
        }

        return builder.ToString();
    }
}
