using Geef.Atelier.Application.Crew;
using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Tests.Fakes;

namespace Geef.Atelier.Tests.Orders;

/// <summary>Which setup a new run of an order gets: the one with review rounds only when the switch is on for its owner.</summary>
public sealed class OrderRunSnapshotTests
{
    private const string Listed = "listed-user";

    [Theory]
    [InlineData(ReviewMode.Off, null, "someone", SystemCrew.DirectTemplateName)]
    [InlineData(ReviewMode.On, null, "someone", SystemCrew.ReviewedTemplateName)]
    [InlineData(ReviewMode.On, null, null, SystemCrew.ReviewedTemplateName)]
    [InlineData(ReviewMode.Off, ReviewMode.On, Listed, SystemCrew.ReviewedTemplateName)]
    [InlineData(ReviewMode.Off, ReviewMode.On, "someone", SystemCrew.DirectTemplateName)]
    [InlineData(ReviewMode.On, ReviewMode.Off, Listed, SystemCrew.DirectTemplateName)]
    public async Task The_switch_and_its_override_choose_the_template(ReviewMode mode, ReviewMode? forListed, string? user, string expected)
    {
        var options = new ReviewOptions { Mode = mode };
        if (forListed is { } value)
            options.ModeOverrides[Listed] = value;

        var resolved = await new TemplateEcho().ResolveOrderSnapshotAsync(options, user, CancellationToken.None);

        Assert.Equal(expected, resolved.Snapshot.TemplateName);
    }

    private sealed class TemplateEcho : StubCrewServiceBase;
}
