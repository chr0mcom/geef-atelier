namespace Geef.Atelier.Core.Domain;

/// <summary>
/// The finalized pipeline output: the converged Markdown text and the number of
/// evaluation iterations it took. Produced by the Finalize phase.
/// </summary>
public sealed record FinalizedDocument
{
    /// <summary>The final converged document in Markdown.</summary>
    public required string Markdown { get; init; }

    /// <summary>Number of execution/evaluation iterations performed.</summary>
    public required int IterationCount { get; init; }

    /// <summary>
    /// Iteration whose version was delivered, when the finalizer knows it; <c>null</c> lets the iteration be derived from the SDK
    /// history. With a partly used style edit the delivered text is a mix that equals no stored iteration.
    /// </summary>
    public int? DeliveredIteration { get; init; }

    /// <summary>Fixed sentence that says why a run that did not converge stopped; <c>null</c> keeps the sentence of the stop reason.</summary>
    public string? StopMessage { get; init; }
}
