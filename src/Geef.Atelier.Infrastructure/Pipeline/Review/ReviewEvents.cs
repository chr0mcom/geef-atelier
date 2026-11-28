using Geef.Atelier.Core.Domain.Review;
using Geef.Sdk.Events;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>A revision begins: published by the iteration advisor before it calls its model for <paramref name="Iteration"/>.</summary>
internal sealed record RevisionRoundStartedEvent(string RunId, int Iteration, DateTimeOffset Timestamp) : IGeefEvent;

/// <summary>A style round begins: published by the execution step before the style editor runs; <paramref name="Attempt"/> is 1 or 2.</summary>
internal sealed record StyleRoundStartedEvent(string RunId, int Iteration, int Attempt, DateTimeOffset Timestamp) : IGeefEvent;

/// <summary>A round is closed; <paramref name="Decision"/> is one of <see cref="IterationDecisionCodes"/>.</summary>
internal sealed record RoundDecidedEvent(string RunId, int Iteration, RoundKind Kind, string Decision, DateTimeOffset Timestamp) : IGeefEvent;
