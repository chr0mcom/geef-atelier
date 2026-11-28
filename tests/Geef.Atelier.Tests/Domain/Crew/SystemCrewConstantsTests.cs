using Geef.Atelier.Core.Domain.Crew;

namespace Geef.Atelier.Tests.Domain.Crew;

/// <summary>The setups are the code-only templates of the direct path and of the path with review rounds.</summary>
public sealed class SystemCrewConstantsTests
{
    [Fact]
    public void AllCodeOnlyProfiles_HaveIsSystemTrue()
    {
        Assert.All(SystemCrew.CodeOnlyExecutorProfiles.Values, p => Assert.True(p.IsSystem, p.Name));
        Assert.All(SystemCrew.CodeOnlyReviewerProfiles.Values, p => Assert.True(p.IsSystem, p.Name));
    }

    [Fact]
    public void TheTemplatesAreTheDirectAndTheReviewedTemplate()
    {
        Assert.Equal([SystemCrew.DirectTemplateName, SystemCrew.ReviewedTemplateName], SystemCrew.CodeOnlyTemplates.Keys.ToList());
    }

    [Fact]
    public void TheReviewedTemplateHasItsChecksAndRolesInOrder()
    {
        var template = SystemCrew.ReviewedTemplate;

        Assert.Equal(
            ["deterministic-checks", "source-fact-check", "requirements-review", "reader-review", "style-guard", "fidelity-review"],
            template.ReviewerProfileNames);
        Assert.Equal(["strategy-advisor", "iteration-advisor", "style-editor"], template.RoleProfileNames);
        Assert.Equal(SystemCrew.DirectWriterProfile.Name, template.ExecutorProfileName);
        Assert.Equal(EvaluationStrategy.Staged, template.EvaluationStrategy);
        Assert.Equal(new ConvergencePolicyOverride(7, false, false, 2), template.ConvergenceOverride);
        Assert.Null(SystemCrew.DirectTemplate.RoleProfileNames);
    }

    [Fact]
    public void EveryTemplateReferencesExistingCodeOnlyProfiles()
    {
        foreach (var template in SystemCrew.CodeOnlyTemplates.Values)
        {
            Assert.True(SystemCrew.CodeOnlyExecutorProfiles.ContainsKey(template.ExecutorProfileName), template.Name);
            Assert.All(template.ReviewerProfileNames, name => Assert.True(SystemCrew.CodeOnlyReviewerProfiles.ContainsKey(name), $"{template.Name}/{name}"));
            Assert.All(template.RoleProfileNames ?? [], name => Assert.True(SystemCrew.CodeOnlyRoleProfiles.ContainsKey(name), $"{template.Name}/{name}"));
        }
    }
}
