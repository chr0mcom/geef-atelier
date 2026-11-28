using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>What still holds for the delivered text after the style edit.</summary>
public static class DeliveredFacts
{
    /// <summary>The verdicts for the delivered text: a met verdict whose passage is gone becomes <c>met_before_edit</c>.</summary>
    public static IReadOnlyList<CriterionVerdict> VerdictsAfterEdit(IReadOnlyList<CriterionVerdict> verdicts, string delivered) =>
        throw new NotImplementedException();

    /// <summary>Paragraphs that the change had left as they were and the delivered text words differently.</summary>
    public static int RewordedOutsideChange(string seed, string champion, string delivered) => throw new NotImplementedException();

    /// <summary>The notes of the writer that name a passage or placeholder of the checked text that the delivered text no longer has.</summary>
    public static IReadOnlyList<string> NotesReferringToRemovedText(WriterNotes notes, string champion, string delivered) =>
        throw new NotImplementedException();
}
