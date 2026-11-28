namespace Geef.Atelier.Core.Domain.Review;

/// <summary>What one iteration of a run with review rounds does.</summary>
public enum RoundKind { Draft = 0, Revision = 1, Repair = 2, StylePass = 3 }

/// <summary>Whether a criterion was asked for in so many words or follows from the kind of text.</summary>
public enum CriterionKind { Explicit = 0, Derived = 1 }

/// <summary>Where the rubric of a run comes from.</summary>
public enum RubricOrigin { Advisor = 0, Fallback = 1 }

/// <summary>Reviewer that raised a finding.</summary>
public enum FindingSource { Checks = 0, Facts = 1, Requirements = 2, Reader = 3 }

/// <summary>How much a finding harms the purpose of the text.</summary>
public enum FindingImpact { Low = 0, Medium = 1, High = 2 }

/// <summary>What the code lets a finding do.</summary>
public enum FindingDisposition { Blocking = 0, Hint = 1, Unverified = 2 }

/// <summary>State of a finding on one version of the text.</summary>
public enum FindingStatus { Open = 0, Resolved = 1, StillThere = 2, Unknown = 3 }

/// <summary>What the acceptance rule decided about a version.</summary>
public enum RoundDecision { First = 0, Accepted = 1, Rejected = 2, Repair = 3, Unchanged = 4, Unconfirmed = 5 }

/// <summary>Why the revision loop ended.</summary>
public enum ReviewStopReason { Clean = 0, MaxVersions = 1, NoProgress = 2, Budget = 3, RevisionFailed = 4, ReviewersUnavailable = 5 }

/// <summary>What became of the final style edit.</summary>
public enum StylePassState { Applied = 0, PartlyApplied = 1, AppliedNoChange = 2, NotApplied = 3 }

/// <summary>What the next iteration of a run does, or that the run is done.</summary>
public enum NextStep { Revise = 0, Repair = 1, StylePass = 2, StyleRetry = 3, Finish = 4 }
