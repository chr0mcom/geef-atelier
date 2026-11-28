namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>
/// The sections of one edit with what they keep, worked out once for the whole edit and not once per section, so that the checks of a
/// text with many sections stay fast. Not thread-safe; the checks of an edit run one after the other.
/// </summary>
internal sealed class StyleDocument(IReadOnlyList<StyleSection> sections)
{
    private readonly Dictionary<string, Dictionary<string, (int Count, int First)>> _kept = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Kind, string Key), (int First, int Second)> _holders = [];

    private readonly Dictionary<int, (string Original, string Edited)> _comparable = [];

    public IReadOnlyList<StyleSection> Sections => sections;

    /// <summary>Both sides of <paramref name="section"/> as <paramref name="prepare"/> makes them comparable, worked out once.</summary>
    public (string Original, string Edited) Comparable(StyleSection section, Func<string, string> prepare)
    {
        if (!_comparable.TryGetValue(section.Index, out var found))
            _comparable[section.Index] = found = (prepare(section.Original), prepare(section.Edited));
        return found;
    }

    /// <summary>
    /// True when a section other than <paramref name="section"/> states <paramref name="key"/> before and after the edit, as
    /// <paramref name="read"/> reads the keys of a text; the keys of each kind are read once for all sections.
    /// </summary>
    public bool KeptElsewhere(string kind, StyleSection section, Func<string, IEnumerable<string>> read, string key,
        CancellationToken cancellationToken)
    {
        if (!_kept.TryGetValue(kind, out var index))
        {
            index = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
            foreach (var other in sections)
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var kept in read(other.Original).Intersect(read(other.Edited), StringComparer.Ordinal))
                    index[kept] = index.TryGetValue(kept, out var found) ? (found.Count + 1, found.First) : (1, other.Index);
            }
            _kept[kind] = index;
        }

        return index.TryGetValue(key, out var entry) && (entry.Count > 1 || entry.First != section.Index);
    }

    /// <summary>
    /// True when a section other than <paramref name="section"/> holds <paramref name="key"/> according to <paramref name="holds"/>;
    /// each key is looked up once for all sections.
    /// </summary>
    public bool HeldElsewhere(string kind, StyleSection section, string key, Func<StyleSection, bool> holds,
        CancellationToken cancellationToken)
    {
        if (!_holders.TryGetValue((kind, key), out var found))
        {
            found = (-1, -1);
            foreach (var other in sections)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!holds(other))
                    continue;
                if (found.First < 0)
                {
                    found.First = other.Index;
                }
                else
                {
                    found.Second = other.Index;
                    break;
                }
            }
            _holders[(kind, key)] = found;
        }

        return found.Second >= 0 || found.First >= 0 && found.First != section.Index;
    }
}
