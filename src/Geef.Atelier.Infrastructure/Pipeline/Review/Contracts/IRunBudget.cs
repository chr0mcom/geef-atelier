using Geef.Atelier.Core.Domain.Crew.Models;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>The call, input and time budget of one run with review rounds. Thread-safe.</summary>
internal interface IRunBudget
{
    /// <summary>Model calls made so far.</summary>
    int ModelCalls { get; }

    /// <summary>Prompt characters of the new roles so far.</summary>
    long InputChars { get; }

    /// <summary>Time since the run started.</summary>
    TimeSpan Elapsed { get; }

    /// <summary>Counts a call of the writer, which the budget never refuses; its prompt does not count against the input cap.</summary>
    void CountCall();

    /// <summary>
    /// The first <see cref="Core.Configuration.ReviewOptions.StyleCallReserve"/> calls of the style edit are never refused, so that
    /// repeated calls of other roles, the writer's included, can never take the style edit away.
    /// Takes one call of <paramref name="slot"/> with <paramref name="inputChars"/> prompt characters (system and user prompt), or
    /// returns <c>false</c> without counting anything when a cap would be exceeded. Slots other than
    /// <see cref="ModelSlot.StyleEditor"/> and <see cref="ModelSlot.FidelityReviewer"/> cannot take the calls reserved for the
    /// style edit.
    /// </summary>
    bool TryTakeCall(ModelSlot slot, int inputChars);

    /// <summary>
    /// Time a call of <paramref name="slot"/> may still take, never negative; waiting at the gate and the call's own limit are both
    /// cut to it. For the style editor and the fidelity comparison it is what is left of the style time limit and of the run; for every
    /// other slot what is left of the run without the reserve for the style edit.
    /// </summary>
    TimeSpan TimeLeft(ModelSlot slot);

    /// <summary>Starts the clock of the style time limit; later calls change nothing.</summary>
    void StartStylePhase();
}
