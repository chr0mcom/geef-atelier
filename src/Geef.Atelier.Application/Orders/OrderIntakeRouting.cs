using Geef.Atelier.Core.Domain.Intake;

namespace Geef.Atelier.Application.Orders;

/// <summary>How a new order is started.</summary>
internal enum OrderIntakeRoute
{
    /// <summary>Run v1 at once, as in stage 1.</summary>
    StartNow = 0,

    /// <summary>No run yet; the order waits in <c>Analyzing</c> for the intake.</summary>
    Clarify = 2,
}

/// <summary>The switch of <c>SubmitAsync</c> between clarifying first and starting at once.</summary>
internal static class OrderIntakeRouting
{
    /// <summary>
    /// <see cref="OrderIntakeRoute.Clarify"/> when the mode is On and nothing bypasses the intake (questions not allowed, request longer
    /// than <paramref name="skipAboveChars"/>).
    /// </summary>
    public static OrderIntakeRoute Decide(IntakeMode mode, bool allowQuestions, int requestChars, int skipAboveChars) =>
        mode == IntakeMode.On && allowQuestions && requestChars <= skipAboveChars ? OrderIntakeRoute.Clarify : OrderIntakeRoute.StartNow;
}
