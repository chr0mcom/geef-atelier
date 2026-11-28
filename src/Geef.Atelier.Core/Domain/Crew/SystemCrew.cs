using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Crew.Profiles;

namespace Geef.Atelier.Core.Domain.Crew;

/// <summary>
/// The setups that exist only in code: the direct path (<see cref="DirectTemplate"/>) and the path with review rounds
/// (<see cref="ReviewedTemplate"/>) with their writer, check and role profiles. Models are never literals here: every LLM role carries a <see cref="ModelSlot"/> and takes its displayed binding from <see cref="ModelMatrix"/>;
/// the concrete model is assigned per run at snapshot-build time (D-066).
/// </summary>
public static class SystemCrew
{
    /// <summary>Name of the code-only template of the direct path.</summary>
    public const string DirectTemplateName = "direct";

    /// <summary>Name of the code-only template of the path with review rounds.</summary>
    public const string ReviewedTemplateName = "reviewed";

    /// <summary>Profile name of the requirements review.</summary>
    public const string RequirementsReviewName = "requirements-review";

    /// <summary>Profile name of the critical first reader.</summary>
    public const string ReaderReviewName = "reader-review";

    /// <summary>Profile name of the checks of the style edit without a model.</summary>
    public const string StyleGuardName = "style-guard";

    /// <summary>Profile name of the fidelity comparison.</summary>
    public const string FidelityReviewName = "fidelity-review";

    /// <summary>Role name of the strategy advisor.</summary>
    public const string StrategyAdvisorName = "strategy-advisor";

    /// <summary>Role name of the iteration advisor.</summary>
    public const string IterationAdvisorName = "iteration-advisor";

    /// <summary>Role name of the style editor.</summary>
    public const string StyleEditorName = "style-editor";

    /// <summary>Writer of the direct path: one writing pass from the request and the attached files.</summary>
    public static readonly ExecutorProfile DirectWriterProfile = new(
        Name: "direct-writer",
        DisplayName: "Writer",
        Description: "Writes the requested text in one pass from the request and the attached files; never invents facts.",
        SystemPrompt: SystemPrompts.DirectWriter,
        Provider: ModelMatrix.Primary(ModelSlot.Executor).Provider,
        Model: ModelMatrix.Primary(ModelSlot.Executor).Model,
        MaxTokens: 256000,
        IsSystem: true,
        ModelSlot: ModelSlot.Executor);

    /// <summary>Checks without an AI model; the implementation is injected at pipeline build time, this entry only registers the profile.</summary>
    public static readonly ReviewerProfile DeterministicChecksProfile = new(
        Name: "deterministic-checks",
        DisplayName: "Automatic checks",
        Description: "Checks length, placeholders, forbidden patterns, required terms and language without an AI model. Injected at pipeline build time.",
        SystemPrompt: "",
        Provider: "",
        Model: "",
        MaxTokens: 0,
        IsSystem: true);

    /// <summary>
    /// Fact check of the direct path against the request, the answers, the profile and the files; the implementation and its
    /// versioned prompt are injected at pipeline build time, this entry only registers the profile and its model slot.
    /// </summary>
    public static readonly ReviewerProfile SourceFactCheckProfile = new(
        Name: "source-fact-check",
        DisplayName: "Fact check",
        Description: "Compares the facts in the text with the request, the answers, the profile and the files. Injected at pipeline build time.",
        SystemPrompt: "Source fact check -- injected at pipeline build time.",
        Provider: ModelMatrix.Primary(ModelSlot.FactReviewer).Provider,
        Model: ModelMatrix.Primary(ModelSlot.FactReviewer).Model,
        MaxTokens: 8192,
        IsSystem: true,
        ModelSlot: ModelSlot.FactReviewer);

    /// <summary>
    /// Check of the review rounds whether the text does what was asked; the implementation and its prompt are injected at pipeline
    /// build time.
    /// </summary>
    public static readonly ReviewerProfile RequirementsReviewProfile = ReviewCheck(
        RequirementsReviewName, "Your rules and the purpose",
        "Checks whether the text does what was asked and serves its purpose. Injected at pipeline build time.",
        ModelSlot.RequirementsReviewer, 6144);

    /// <summary>Check of the review rounds that reads the text as its recipient would; injected at pipeline build time.</summary>
    public static readonly ReviewerProfile ReaderReviewProfile = ReviewCheck(
        ReaderReviewName, "A critical first reader",
        "Reads the text as its recipient would and reports what stands in the way. Injected at pipeline build time.",
        ModelSlot.ReaderReviewer, 4096);

    /// <summary>Checks of the final style edit without an AI model; injected at pipeline build time.</summary>
    public static readonly ReviewerProfile StyleGuardProfile = new(
        Name: StyleGuardName,
        DisplayName: "Checks of the final edit",
        Description: "Compares the edited text with the checked text without an AI model. Injected at pipeline build time.",
        SystemPrompt: "",
        Provider: "",
        Model: "",
        MaxTokens: 0,
        IsSystem: true);

    /// <summary>Comparison of the final style edit with the checked text by a model; injected at pipeline build time.</summary>
    public static readonly ReviewerProfile FidelityReviewProfile = ReviewCheck(
        FidelityReviewName, "Comparison with the checked text",
        "Checks that the final style edit changed, added or lost no information. Injected at pipeline build time.",
        ModelSlot.FidelityReviewer, 4096);

    /// <summary>Advisor before the first draft: works out what the text has to meet.</summary>
    public static readonly RoleProfile StrategyAdvisorProfile = Role(
        StrategyAdvisorName, "Planning",
        "Works out before the first draft what the text has to meet.",
        ModelSlot.StrategicAdvisor, 4096);

    /// <summary>Advisor before every revision: turns the review points into a revision plan.</summary>
    public static readonly RoleProfile IterationAdvisorProfile = Role(
        IterationAdvisorName, "Revision plan",
        "Decides between two versions what the writer changes and what stays.",
        ModelSlot.IterationAdvisor, 4096);

    /// <summary>Editor of the final style edit; its output limit follows from the length of the text.</summary>
    public static readonly RoleProfile StyleEditorProfile = Role(
        StyleEditorName, "Final style edit",
        "Edits the wording of the checked text.",
        ModelSlot.StyleEditor, null);

    /// <summary>Code-only template of the direct path.</summary>
    public static readonly CrewTemplate DirectTemplate = new(
        Name: DirectTemplateName,
        DisplayName: "Direct",
        Description: "One writing pass with all files in full text, automatic checks without a model and a fact check by a model of another family, at most one correction.",
        ExecutorProfileName: DirectWriterProfile.Name,
        ReviewerProfileNames: [DeterministicChecksProfile.Name, SourceFactCheckProfile.Name],
        EvaluationStrategy: EvaluationStrategy.Parallel,
        ConvergenceOverride: new ConvergencePolicyOverride(MaxIterations: 2, AbortOnCritical: false, DetectRegression: false, StagnationThreshold: 2),
        Domain: ModelDomain.General);

    /// <summary>
    /// Code-only template of the path with review rounds. Its convergence override is only shown; the stop rules of the review rounds
    /// decide when a run ends.
    /// </summary>
    public static readonly CrewTemplate ReviewedTemplate = new(
        Name: ReviewedTemplateName,
        DisplayName: "Reviewed",
        Description: "A plan, a first version with all files in full text, review rounds with revisions where they help, and a final style edit that is compared with the checked text.",
        ExecutorProfileName: DirectWriterProfile.Name,
        ReviewerProfileNames:
        [
            DeterministicChecksProfile.Name, SourceFactCheckProfile.Name, RequirementsReviewName, ReaderReviewName,
            StyleGuardName, FidelityReviewName,
        ],
        EvaluationStrategy: EvaluationStrategy.Staged,
        ConvergenceOverride: new ConvergencePolicyOverride(MaxIterations: 7, AbortOnCritical: false, DetectRegression: false, StagnationThreshold: 2),
        Domain: ModelDomain.General,
        RoleProfileNames: [StrategyAdvisorName, IterationAdvisorName, StyleEditorName]);

    /// <summary>Executor profiles that exist only in code, indexed by name.</summary>
    public static readonly IReadOnlyDictionary<string, ExecutorProfile> CodeOnlyExecutorProfiles =
        new Dictionary<string, ExecutorProfile>
        {
            [DirectWriterProfile.Name] = DirectWriterProfile,
        };

    /// <summary>Reviewer profiles that exist only in code, indexed by name.</summary>
    public static readonly IReadOnlyDictionary<string, ReviewerProfile> CodeOnlyReviewerProfiles =
        new Dictionary<string, ReviewerProfile>
        {
            [DeterministicChecksProfile.Name] = DeterministicChecksProfile,
            [SourceFactCheckProfile.Name] = SourceFactCheckProfile,
            [RequirementsReviewProfile.Name] = RequirementsReviewProfile,
            [ReaderReviewProfile.Name] = ReaderReviewProfile,
            [StyleGuardProfile.Name] = StyleGuardProfile,
            [FidelityReviewProfile.Name] = FidelityReviewProfile,
        };

    /// <summary>Role profiles that exist only in code, indexed by name.</summary>
    public static readonly IReadOnlyDictionary<string, RoleProfile> CodeOnlyRoleProfiles =
        new Dictionary<string, RoleProfile>
        {
            [StrategyAdvisorProfile.Name] = StrategyAdvisorProfile,
            [IterationAdvisorProfile.Name] = IterationAdvisorProfile,
            [StyleEditorProfile.Name] = StyleEditorProfile,
        };

    /// <summary>Crew templates that exist only in code, indexed by name.</summary>
    public static readonly IReadOnlyDictionary<string, CrewTemplate> CodeOnlyTemplates =
        new Dictionary<string, CrewTemplate>
        {
            [DirectTemplate.Name] = DirectTemplate,
            [ReviewedTemplate.Name] = ReviewedTemplate,
        };

    private static ReviewerProfile ReviewCheck(string name, string displayName, string description, ModelSlot slot, int maxTokens) => new(
        Name: name,
        DisplayName: displayName,
        Description: description,
        SystemPrompt: $"{displayName} -- injected at pipeline build time.",
        Provider: ModelMatrix.Primary(slot).Provider,
        Model: ModelMatrix.Primary(slot).Model,
        MaxTokens: maxTokens,
        IsSystem: true,
        ModelSlot: slot);

    private static RoleProfile Role(string name, string displayName, string description, ModelSlot slot, int? maxTokens) => new(
        Name: name,
        DisplayName: displayName,
        Description: description,
        Provider: ModelMatrix.Primary(slot).Provider,
        Model: ModelMatrix.Primary(slot).Model,
        MaxTokens: maxTokens,
        ModelSlot: slot);
}
