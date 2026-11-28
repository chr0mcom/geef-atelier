using Bunit;
using Bunit.TestDoubles;
using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Orders;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Intake;
using Geef.Atelier.Web.Components;
using Geef.Atelier.Web.Components.Pages;
using Geef.Atelier.Web.Components.UI.Orders;
using Geef.Atelier.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;

namespace Geef.Atelier.Tests.Web.Components.Orders;

/// <summary>
/// Changing a delivered text on the order page (contract stage 5, 4.3): the button "Change something" only for the owner of a finished
/// order while changing is switched on, the card with quick buttons and own words, refusals in the card, the earlier version staying on
/// the page while a new one is written or after it could not be finished, the visible list of versions with the changes as plain text,
/// and open points of an earlier version.
/// </summary>
public sealed class OrderChangeTests : TestContext
{
    private const string FirstText = "Liebe Eltern,\n\nder Elternabend ist am **12. Mai** um 19 Uhr.\n\n<b>Wir</b> freuen uns auf Sie.";

    private const string SecondText = "Liebe Eltern,\n\nder Elternabend ist am **5. Mai** um 19 Uhr.\n\n<b>Wir</b> freuen uns auf Sie.";

    private const string Asked = "The meeting is on 5 May, not 12 May.";

    private readonly FakeOrderService _orders = new();

    private readonly FakeOrderExports _exports = new();

    private ReviseMode _revise = ReviseMode.On;

    public OrderChangeTests()
    {
        Services.AddSingleton<IOrderService>(_orders);
        Services.AddSingleton<IOrderExportService>(_exports);
        Services.AddSingleton<IRunUpdateFeed>(new ScriptedOrderFeed());
        Services.AddScoped<CircuitDataGate>();
        Services.AddOptions();
        Services.Configure<OrderOptions>(o => o.Revise = _revise);
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static OrderRunView RunView(int version, RunStatus status, RunOutcome? outcome, int? words, string? asked = null, int minutes = 0) =>
        new(Guid.NewGuid(), version, status, outcome, OrderTestData.Start.AddMinutes(minutes), OrderTestData.Start.AddMinutes(minutes),
            status is RunStatus.Pending or RunStatus.Running ? null : OrderTestData.Start.AddMinutes(minutes + 2), words, asked);

    private OrderView AddOrder(OrderDisplayState state, IReadOnlyList<OrderRunView> runs, string owner = "alice")
    {
        var view = OrderTestData.View(state, hasText: runs[^1].WordCount is > 0) with { Runs = runs, CurrentRun = runs[^1] };
        return _orders.Add(owner, view);
    }

    private static OrderResult Result(OrderView view, int version, int latest, string text, string? note = null) =>
        OrderTestData.Result(view, text: text, note: note) with { Version = version, LatestVersion = latest, RunId = view.Runs.First(r => r.Version == version).RunId };

    private OrderView Delivered(params OrderRunView[] extra)
    {
        var runs = new List<OrderRunView> { RunView(1, RunStatus.Completed, RunOutcome.Converged, 14) };
        runs.AddRange(extra);
        var view = AddOrder(OrderDisplayState.Delivered, runs);
        var shown = runs.Last(r => r.WordCount is > 0).Version!.Value;
        _orders.SetResult(Result(view, shown, runs[^1].Version!.Value, shown == 1 ? FirstText : SecondText));
        _exports.Texts[(view.OrderId, 1)] = FirstText;
        _exports.Texts[(view.OrderId, 2)] = SecondText;
        return view;
    }

    private IRenderedComponent<OrderDetail> Render(OrderView view, string user = "alice", params string[] roles)
    {
        var auth = this.AddTestAuthorization().SetAuthorized(user);
        if (roles.Length > 0)
            auth.SetRoles(roles);
        return RenderComponent<OrderDetail>(p => p.Add(c => c.OrderId, view.OrderId));
    }

    [Fact]
    public void The_owner_of_a_finished_order_opens_a_card_with_the_quick_buttons_and_a_field()
    {
        var cut = Render(Delivered());

        cut.Find("[data-testid='order-change-open']").Click();

        var card = cut.Find("[data-testid='order-change-card']");
        Assert.Equal("Change something", card.QuerySelector("h2")!.TextContent);
        Assert.Equal(["Shorter", "More formal", "Friendlier", "Simpler words"], cut.FindAll("[data-testid='order-change-quick']").Select(b => b.TextContent));
        Assert.Empty(cut.FindAll("[data-quick='Longer']"));
        Assert.All(cut.FindAll("[data-testid='order-change-quick']"), b => Assert.Equal("false", b.GetAttribute("aria-pressed")));
        Assert.Equal("What should change?", cut.Find("label[for='order-change-text']").TextContent);
        Assert.Equal("For example: The meeting is on 5 May, not 12 May. Or: Add that parking is free.", cut.Find("[data-testid='order-change-text']").GetAttribute("placeholder"));
        Assert.Equal("2000", cut.Find("[data-testid='order-change-text']").GetAttribute("maxlength"));
        Assert.Equal("The writer is asked to make only this change. The final style edit at the end can also reword other passages; the result says how many. “Show changes” then shows what was changed.",
            cut.Find("[data-testid='order-change-promise']").TextContent);
        Assert.Equal("Make the change", cut.Find("[data-testid='order-change-make']").TextContent.Trim());
        Assert.Equal("Cancel", cut.Find("[data-testid='order-change-cancel']").TextContent);
        var markup = cut.Markup;
        Assert.True(markup.IndexOf("data-testid=\"order-result\"", StringComparison.Ordinal) < markup.IndexOf("data-testid=\"order-change-card\"", StringComparison.Ordinal));

        cut.Find("[data-testid='order-change-cancel']").Click();
        Assert.Empty(cut.FindAll("[data-testid='order-change-card']"));
        Assert.Single(cut.FindAll("[data-testid='order-change-open']"));
    }

    [Fact]
    public void Without_review_rounds_the_card_names_no_final_style_edit()
    {
        Services.Configure<ReviewOptions>(o => o.Mode = ReviewMode.Off);
        var cut = Render(Delivered());

        cut.Find("[data-testid='order-change-open']").Click();

        Assert.Equal("The writer is asked to make only this change. “Show changes” then shows what was changed.", cut.Find("[data-testid='order-change-promise']").TextContent);
    }

    [Fact]
    public void Quick_buttons_and_own_words_go_to_the_service_as_the_owner_and_the_card_closes()
    {
        var view = Delivered();
        var cut = Render(view);
        cut.Find("[data-testid='order-change-open']").Click();

        cut.Find("[data-quick='Simpler']").Click();
        cut.Find("[data-quick='Shorter']").Click();
        cut.Find("[data-quick='MoreFormal']").Click();
        cut.Find("[data-quick='MoreFormal']").Click();
        cut.Find("[data-testid='order-change-text']").Input("  " + Asked + "  ");
        Assert.Equal("true", cut.Find("[data-quick='Shorter']").GetAttribute("aria-pressed"));
        cut.Find("[data-testid='order-change-make']").Click();

        var request = Assert.Single(_orders.Revised);
        Assert.Equal((view.OrderId, "alice", Asked, OrderEntry.Web), (request.OrderId, request.RequestingUsername, request.Change, request.Entry));
        Assert.Equal([RevisionQuick.Shorter, RevisionQuick.Simpler], request.Quick);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='order-change-card']")));
    }

    [Fact]
    public void A_kept_entry_with_the_former_button_longer_opens_without_it()
    {
        var view = Delivered();
        var cut = RenderComponent<OrderChangeCard>(p => p
            .Add(c => c.OrderId, view.OrderId)
            .Add(c => c.RequestingUsername, "alice")
            .Add(c => c.Draft, new OrderChangeDraft("Add the room number.", [RevisionQuick.Longer, RevisionQuick.Shorter])));

        Assert.Equal("true", cut.Find("[data-quick='Shorter']").GetAttribute("aria-pressed"));
        Assert.Empty(cut.FindAll("[data-quick='Longer']"));
        cut.Find("[data-testid='order-change-make']").Click();

        var request = Assert.Single(_orders.Revised);
        Assert.Equal([RevisionQuick.Shorter], request.Quick);
        Assert.Equal("Add the room number.", request.Change);
    }

    [Fact]
    public void A_clearly_longer_version_says_so_above_the_text()
    {
        var view = Delivered(RunView(2, RunStatus.Completed, RunOutcome.Converged, 21, "Bitte mach den Text länger.", 5));
        _orders.SetResult(Result(view, 2, 2, SecondText) with { LengthNotice = RevisionLines.LongerThanBefore });

        var cut = Render(view);

        var notice = cut.Find("[data-testid='order-longer-notice']");
        Assert.Equal("This version is noticeably longer than the one before. Please check the new parts: the writer may have added things you did not ask for.", notice.TextContent);
        Assert.Equal("note", notice.GetAttribute("role"));
        var markup = cut.Markup;
        Assert.True(markup.IndexOf("data-testid=\"order-longer-notice\"", StringComparison.Ordinal) < markup.IndexOf("order-result-sheet", StringComparison.Ordinal));
        Assert.Single(cut.FindAll("[data-testid='order-longer-notice']"));
    }

    [Fact]
    public void A_version_that_did_not_grow_shows_no_sentence_about_its_length()
    {
        var view = Delivered(RunView(2, RunStatus.Completed, RunOutcome.Converged, 13, Asked, 5));

        var cut = Render(view);

        Assert.Empty(cut.FindAll("[data-testid='order-longer-notice']"));
        Assert.DoesNotContain(RevisionLines.LongerThanBefore, cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_words_and_buttons_the_card_says_what_to_do_and_asks_nobody()
    {
        var cut = Render(Delivered());
        cut.Find("[data-testid='order-change-open']").Click();

        cut.Find("[data-testid='order-change-make']").Click();

        Assert.Equal(RevisionLines.NoChangeGiven, cut.Find("[data-testid='order-change-error'] span").TextContent);
        Assert.Empty(_orders.Revised);
    }

    [Fact]
    public void A_refusal_of_the_service_stays_in_the_card_with_the_words_of_the_person()
    {
        _orders.ReviseError = new OrderRevisionException("This order already has 10 versions, the most one order can have. Please start a new order for further changes.");
        var cut = Render(Delivered());
        cut.Find("[data-testid='order-change-open']").Click();
        cut.Find("[data-testid='order-change-text']").Input(Asked);

        cut.Find("[data-testid='order-change-make']").Click();

        cut.WaitForAssertion(() => Assert.Equal(_orders.ReviseError.Message, cut.Find("[data-testid='order-change-error'] span").TextContent));
        Assert.Equal(Asked, cut.Find("[data-testid='order-change-text']").GetAttribute("value"));
    }

    [Fact]
    public void A_failure_on_our_side_keeps_the_words_and_says_so_plainly()
    {
        _orders.ReviseError = new TimeoutException("db");
        var cut = Render(Delivered());
        cut.Find("[data-testid='order-change-open']").Click();
        cut.Find("[data-testid='order-change-text']").Input(Asked);

        cut.Find("[data-testid='order-change-make']").Click();

        cut.WaitForAssertion(() => Assert.Equal("Something went wrong on our side. Your words are still here. Try again in a moment.",
            cut.Find("[data-testid='order-change-error'] span").TextContent));
        Assert.DoesNotContain("db", cut.Find("[data-testid='order-change-error']").TextContent);
    }

    [Fact]
    public void A_change_already_being_made_is_said_on_the_page()
    {
        var view = Delivered();
        _orders.OnRevise = r =>
        {
            _orders.Update(r.OrderId, v => v with
            {
                Display = new OrderDisplay(OrderDisplayState.Working, false, false),
                Runs = [.. v.Runs, RunView(2, RunStatus.Running, null, null, "Shorter", 5)],
            });
            return new OrderRevision(r.OrderId, OrderDisplayState.Working, Guid.NewGuid(), 2, [RevisionLines.Busy]);
        };
        var cut = Render(view);
        cut.Find("[data-testid='order-change-open']").Click();
        cut.Find("[data-quick='Shorter']").Click();

        cut.Find("[data-testid='order-change-text']").Input("Add the room number.");
        cut.Find("[data-testid='order-change-make']").Click();

        cut.WaitForAssertion(() => Assert.Equal(RevisionLines.Busy, cut.Find("[data-testid='order-change-notice']").TextContent));
        Assert.Equal("Add the room number.", cut.Find("[data-testid='order-change-text']").GetAttribute("value"));
        Assert.Equal("true", cut.Find("[data-quick='Shorter']").GetAttribute("aria-pressed"));
        Assert.Single(cut.FindAll("[data-testid='order-change-make']"));
    }

    [Fact]
    public void After_a_change_that_could_not_be_finished_the_top_still_asks_to_check_the_version_shown_when_it_has_open_points()
    {
        var runs = new[] { RunView(1, RunStatus.Completed, RunOutcome.Converged, 14), RunView(2, RunStatus.Failed, RunOutcome.Failed, null, Asked, 5) };
        var view = AddOrder(OrderDisplayState.Failed, runs);
        _orders.SetResult(Result(view, 1, 2, FirstText, string.Format(RevisionLines.NotFinishedFormat, 2, 1)) with
        {
            Display = view.Display,
            Placeholders = ["[Raum]"],
        });

        var cut = Render(view);

        var banner = cut.Find("[data-testid='order-banner']");
        Assert.Equal("earlier-version", banner.GetAttribute("data-state"));
        Assert.Equal(RevisionLines.EarlierStillToCheck, banner.QuerySelector("[data-testid='order-banner-check']")!.TextContent);
    }

    [Fact]
    public void Assumptions_of_a_changed_version_are_said_to_be_noted_for_the_first_version_and_none_is_left_out()
    {
        var view = Delivered(RunView(2, RunStatus.Completed, RunOutcome.Converged, 13, Asked, 5));
        _orders.SetResult(Result(view, 2, 2, SecondText) with
        {
            Assumptions =
            [
                new IntakeAssumption("a1", GapTopic.Formality, "Die Eltern werden mit Sie angesprochen.", AssumptionConfidence.Sure),
                new IntakeAssumption("a2", GapTopic.Facts, "Das Treffen ist in Raum A.", AssumptionConfidence.Unsure),
            ],
            NotGivenFacts = ["Das Treffen ist in Raum A."],
            WriterAssumptions = ["Die Länge ist etwa eine halbe Seite."],
            EarlierOpenPoints = [new OrderEarlierPoint(1, "Die Anmeldefrist ist Freitag.", EarlierPointKind.Assumption)],
            AssumptionsVersion = 1,
        });

        var cut = Render(view);

        Assert.Equal("Noted for version 1 – you had not said this then, so it was assumed. Your change may have settled it:",
            cut.Find("[data-testid='order-assumptions-noted-lead']").TextContent);
        Assert.Equal("Noted for version 1 – you had not given these facts then, so they were left open instead of assumed. Your change may have given them:",
            cut.Find("[data-testid='order-not-given-lead']").TextContent);
        Assert.Equal(["Die Länge ist etwa eine halbe Seite.", "Die Eltern werden mit Sie angesprochen."], cut.FindAll("[data-testid='order-assumption']").Select(a => a.TextContent));
        Assert.Equal("The writer noted while making your change:", cut.Find("[data-testid='order-assumptions-change-lead']").TextContent);
        Assert.DoesNotContain("You did not say this, so it was assumed:", cut.Find("[data-testid='order-assumptions']").TextContent, StringComparison.Ordinal);
        var collapsed = cut.Find("[data-testid='order-assumptions'] [data-testid='order-earlier-details']");
        Assert.False(collapsed.HasAttribute("open"));
        Assert.Equal("2 notes about version 1", collapsed.QuerySelector("summary")!.TextContent);
        Assert.NotNull(collapsed.QuerySelector("[data-testid='order-assumptions-noted-lead']"));
        Assert.NotNull(collapsed.QuerySelector("[data-testid='order-not-given']"));
        Assert.Null(collapsed.QuerySelector("[data-testid='order-assumptions-change-lead']"));
        Assert.Null(cut.FindAll("[data-testid='order-assumption']")[0].GetAttribute("data-noted-for"));
        Assert.Equal("1", cut.FindAll("[data-testid='order-assumption']")[1].GetAttribute("data-noted-for"));
        Assert.Equal(["Das Treffen ist in Raum A."], cut.FindAll("[data-testid='order-not-given']").Select(a => a.TextContent));
        Assert.DoesNotContain("You did not give these facts", cut.Markup);
        var earlier = cut.Find("[data-testid='order-earlier-point']");
        Assert.Equal("assumption", earlier.GetAttribute("data-kind"));
        Assert.Equal("Assumed: Die Anmeldefrist ist Freitag.", earlier.TextContent);
    }

    [Fact]
    public void A_first_version_keeps_the_sentences_about_assumptions_as_before()
    {
        var view = Delivered();
        _orders.SetResult(Result(view, 1, 1, FirstText) with
        {
            Assumptions = [new IntakeAssumption("a1", GapTopic.Facts, "Das Treffen ist in Raum A.", AssumptionConfidence.Unsure)],
            NotGivenFacts = ["Das Treffen ist in Raum A."],
        });

        var cut = Render(view);

        Assert.Equal("You did not give these facts, so they were left open instead of assumed:", cut.Find("[data-testid='order-not-given-lead']").TextContent);
        Assert.Empty(cut.FindAll("[data-testid='order-assumptions-noted-lead']"));
        Assert.Empty(cut.FindAll("[data-testid='order-earlier-details']"));
        Assert.Empty(cut.FindAll("[data-testid='order-assumptions-change-lead']"));
    }

    [Fact]
    public void Notes_of_earlier_versions_are_folded_behind_one_line_with_their_number_and_none_is_left_out()
    {
        var view = Delivered(RunView(2, RunStatus.Completed, RunOutcome.Converged, 13, Asked, 5), RunView(3, RunStatus.Completed, RunOutcome.Converged, 12, "Shorter", 9));
        _orders.SetResult(Result(view, 3, 3, SecondText) with
        {
            WriterOpenPoints = ["Der Raum fehlt noch."],
            EarlierOpenPoints =
            [
                new OrderEarlierPoint(1, "Es fehlt, bis wann man sich anmelden soll."),
                new OrderEarlierPoint(1, "Die Anrede ist Sie.", EarlierPointKind.Assumption),
                new OrderEarlierPoint(2, "Der Name der Lehrkraft fehlt."),
                new OrderEarlierPoint(1, "1 flagged passage could not be checked or listed.", EarlierPointKind.Note),
            ],
        });

        var cut = Render(view);

        var open = cut.Find("[data-testid='order-open-points']");
        var details = open.QuerySelector("[data-testid='order-earlier-details']")!;
        Assert.False(details.HasAttribute("open"));
        var summary = details.QuerySelector("summary")!;
        Assert.Same(details.FirstElementChild, summary);
        Assert.Equal("3 notes about earlier versions", summary.TextContent);
        Assert.Equal(
            ["Es fehlt, bis wann man sich anmelden soll.", "Assumed: Die Anrede ist Sie.", "Der Name der Lehrkraft fehlt."],
            details.QuerySelectorAll("[data-testid='order-earlier-point']").Select(p => p.TextContent));
        Assert.Equal(2, details.QuerySelectorAll("[data-testid='order-earlier-lead']").Length);
        Assert.Null(details.QuerySelector("[data-testid='order-earlier-notes-lead']"));
        var note = open.QuerySelector("[data-testid='order-earlier-notes'] [data-testid='order-earlier-point']")!;
        Assert.Equal("1 flagged passage could not be checked or listed.", note.TextContent);
        Assert.Null(note.Closest("details"));
        Assert.Equal("About version 1:", open.QuerySelector("[data-testid='order-earlier-notes-lead']")!.TextContent);
        Assert.Equal(4, open.QuerySelectorAll("[data-testid='order-earlier-point']").Length);
        Assert.Equal("Der Raum fehlt noch.", open.QuerySelector("[data-testid='order-writer-open-point']")!.TextContent);
        Assert.Null(open.QuerySelector("[data-testid='order-writer-open']")!.Closest("details"));
        HonestResultData.AssertPlain(open.ChildNodes);
    }

    [Fact]
    public void The_sentence_that_the_checks_of_the_earlier_version_were_not_taken_over_always_stands_open()
    {
        var view = Delivered(RunView(2, RunStatus.Completed, RunOutcome.Converged, 13, Asked, 5));
        var notTakenOver = "The checks of version 1 were not taken over, so anything they left open was not checked again.";
        _orders.SetResult(Result(view, 2, 2, SecondText) with { EarlierOpenPoints = [new OrderEarlierPoint(1, notTakenOver, EarlierPointKind.Note)] });

        var cut = Render(view);

        var note = cut.Find("[data-testid='order-open-points'] [data-testid='order-earlier-notes'] [data-testid='order-earlier-point']");
        Assert.Equal(notTakenOver, note.TextContent);
        Assert.Null(note.Closest("details"));
        Assert.Empty(cut.FindAll("[data-testid='order-earlier-details']"));
    }

    [Fact]
    public void One_earlier_note_is_named_in_the_singular()
    {
        var view = Delivered(RunView(2, RunStatus.Completed, RunOutcome.Converged, 13, Asked, 5));
        _orders.SetResult(Result(view, 2, 2, SecondText) with { EarlierOpenPoints = [new OrderEarlierPoint(1, "Es fehlt, bis wann man sich anmelden soll.")] });

        var cut = Render(view);

        Assert.Equal("1 note about version 1", cut.Find("[data-testid='order-earlier-details'] summary").TextContent);
    }

    [Fact]
    public void A_version_that_is_not_newer_than_the_first_keeps_the_plain_link_to_the_versions()
    {
        var view = AddOrder(OrderDisplayState.Working, [RunView(1, RunStatus.Completed, RunOutcome.Converged, 14), RunView(2, RunStatus.Running, null, null, Asked, 5)]);
        _orders.SetResult(Result(view, 1, 2, FirstText, string.Format(RevisionLines.StillWritingFormat, 1)));

        var cut = Render(view);

        Assert.Equal("See all versions", cut.Find("[data-testid='order-versions-link']").TextContent);
    }

    [Fact]
    public void A_second_version_after_a_first_one_without_text_keeps_the_plain_link_because_there_is_nothing_to_compare()
    {
        var view = AddOrder(OrderDisplayState.Delivered, [RunView(1, RunStatus.Failed, RunOutcome.Failed, null), RunView(2, RunStatus.Completed, RunOutcome.Converged, 14, minutes: 5)]);
        _orders.SetResult(Result(view, 2, 2, FirstText));

        var cut = Render(view);

        Assert.Equal("See all versions", cut.Find("[data-testid='order-versions-link']").TextContent);
        Assert.Empty(cut.FindAll("[data-testid='order-version-toggle']"));
    }

    [Fact]
    public void No_button_when_changing_is_switched_off()
    {
        _revise = ReviseMode.Off;

        var cut = Render(Delivered());

        Assert.Single(cut.FindAll("[data-testid='order-result']"));
        Assert.Empty(cut.FindAll("[data-testid='order-change-open']"));
    }

    [Fact]
    public void No_button_for_an_administrator_looking_at_the_order_of_someone_else()
    {
        var cut = Render(Delivered(), "root", "admin");

        Assert.Single(cut.FindAll("[data-testid='order-result']"));
        Assert.Empty(cut.FindAll("[data-testid='order-change-open']"));
    }

    [Fact]
    public void The_link_from_another_page_opens_the_card_right_away()
    {
        var view = Delivered();
        this.AddTestAuthorization().SetAuthorized("alice");

        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo($"/orders/{view.OrderId}?change=1");

        var cut = RenderComponent<OrderDetail>(p => p.Add(c => c.OrderId, view.OrderId));

        Assert.Single(cut.FindAll("[data-testid='order-change-card']"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("yes please")]
    public void Any_other_value_of_the_link_leaves_the_card_closed(string value)
    {
        var view = Delivered();
        this.AddTestAuthorization().SetAuthorized("alice");
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo($"/orders/{view.OrderId}?change={Uri.EscapeDataString(value)}");

        var cut = RenderComponent<OrderDetail>(p => p.Add(c => c.OrderId, view.OrderId));

        Assert.Empty(cut.FindAll("[data-testid='order-change-card']"));
        Assert.Single(cut.FindAll("[data-testid='order-change-open']"));
    }

    [Fact]
    public void While_a_new_version_is_written_the_earlier_one_stays_with_the_sentence_and_no_button()
    {
        var runs = new[] { RunView(1, RunStatus.Completed, RunOutcome.Converged, 14), RunView(2, RunStatus.Running, null, null, Asked, 5) };
        var view = AddOrder(OrderDisplayState.Working, runs);
        var note = string.Format(RevisionLines.StillWritingFormat, 1);
        _orders.SetResult(Result(view, 1, 2, FirstText, note) with { Display = view.Display });

        var cut = Render(view);

        Assert.Single(cut.FindAll("[data-testid='order-progress']"));
        Assert.Contains("12. Mai", cut.Find("[data-testid='order-result']").TextContent);
        Assert.Equal(note, cut.Find("[data-testid='order-version-now'] span").TextContent);
        Assert.Empty(cut.FindAll("[data-testid='order-note']"));
        Assert.Empty(cut.FindAll("[data-testid='order-change-open']"));
        var markup = cut.Markup;
        Assert.True(markup.IndexOf("data-testid=\"order-version-now\"", StringComparison.Ordinal) < markup.IndexOf("data-testid=\"order-result\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(OrderDisplayState.Failed, RunStatus.Failed, RunOutcome.Failed, "The change could not be finished.")]
    [InlineData(OrderDisplayState.Stopped, RunStatus.Aborted, RunOutcome.Aborted, "The change was stopped.")]
    public void After_a_version_that_could_not_be_finished_the_earlier_one_is_shown_and_can_be_changed_again(
        OrderDisplayState state, RunStatus status, RunOutcome outcome, string headline)
    {
        var runs = new[] { RunView(1, RunStatus.Completed, RunOutcome.Converged, 14), RunView(2, status, outcome, null, Asked, 5) };
        var view = AddOrder(state, runs);
        var note = string.Format(RevisionLines.NotFinishedFormat, 2, 1);
        _orders.SetResult(Result(view, 1, 2, FirstText, note) with { Display = view.Display });

        var cut = Render(view);

        var banner = cut.Find("[data-testid='order-banner']");
        Assert.Equal("earlier-version", banner.GetAttribute("data-state"));
        Assert.Equal(headline, banner.QuerySelector("strong")!.TextContent);
        Assert.Equal("The earlier version is still here. You can try again with “Change something”.", banner.QuerySelector("span")!.TextContent);
        Assert.DoesNotContain("No text was written", cut.Markup);
        Assert.Contains("12. Mai", cut.Find("[data-testid='order-result']").TextContent);
        Assert.Equal(note, cut.Find("[data-testid='order-version-now'] span").TextContent);
        Assert.Single(cut.FindAll("[data-testid='order-change-open']"));
        Assert.Contains("version=1", cut.Find("[data-testid='order-download-md']").GetAttribute("href"));
    }

    [Fact]
    public void Versions_are_listed_newest_first_with_what_was_asked_and_a_download_each()
    {
        var view = Delivered(RunView(2, RunStatus.Completed, RunOutcome.Converged, 13, "Shorter, " + Asked, 5));

        var cut = Render(view);

        Assert.Equal("This is version 2, the newest.", cut.Find("[data-testid='order-version-now'] span").TextContent);
        Assert.Equal($"/orders/{view.OrderId}#order-versions", cut.Find("[data-testid='order-versions-link']").GetAttribute("href"));
        Assert.Equal("See what changed and all versions", cut.Find("[data-testid='order-versions-link']").TextContent);
        Assert.Equal("Versions", cut.Find("[data-testid='order-versions'] h2").TextContent);
        var versions = cut.FindAll("[data-testid='order-version']");
        Assert.Equal(["2", "1"], versions.Select(v => v.GetAttribute("data-version")));
        Assert.Equal($"Version 2 · {OrderTestData.Start.AddMinutes(5).ToListDate()} · 13 words", versions[0].QuerySelector("[data-testid='order-version-line']")!.TextContent);
        Assert.Equal($"You asked: “Shorter, {Asked}”", versions[0].QuerySelector("[data-testid='order-version-asked']")!.TextContent);
        Assert.Equal("Shown above", versions[0].QuerySelector("[data-testid='order-version-shown']")!.TextContent);
        Assert.Null(versions[1].QuerySelector("[data-testid='order-version-asked']"));
        Assert.Null(versions[1].QuerySelector("[data-testid='order-version-toggle']"));
        Assert.Equal($"/orders/{view.OrderId}/export/docx?version=1", versions[1].QuerySelector("[data-testid='order-version-download-docx']")!.GetAttribute("href"));
        Assert.Equal($"/orders/{view.OrderId}/export/pdf?version=2", versions[0].QuerySelector("[data-testid='order-version-download-pdf']")!.GetAttribute("href"));
        var markup = cut.Markup;
        Assert.True(markup.IndexOf("data-testid=\"order-versions\"", StringComparison.Ordinal) < markup.IndexOf("data-testid=\"order-how-made\"", StringComparison.Ordinal));
    }

    [Fact]
    public void One_version_shows_no_list_and_no_version_line()
    {
        var cut = Render(Delivered());

        Assert.Empty(cut.FindAll("[data-testid='order-versions']"));
        Assert.Empty(cut.FindAll("[data-testid='order-version-now']"));
    }

    [Fact]
    public void Show_changes_compares_with_the_version_before_as_plain_text()
    {
        var view = Delivered(RunView(2, RunStatus.Completed, RunOutcome.Converged, 13, Asked, 5));
        var cut = Render(view);

        cut.Find("[data-version='2'] [data-testid='order-version-toggle']").Click();

        var diff = cut.WaitForElement("[data-testid='order-diff']");
        Assert.Equal("Compared with version 1:", diff.QuerySelector("[data-testid='order-diff-lead']")!.TextContent);
        var removed = Assert.Single(cut.FindAll("[data-testid='order-diff-removed']"));
        var added = Assert.Single(cut.FindAll("[data-testid='order-diff-added']"));
        Assert.Equal("Removed", removed.QuerySelector(".order-diff-mark")!.TextContent);
        Assert.Equal("der Elternabend ist am **12. Mai** um 19 Uhr.", removed.QuerySelector(".order-diff-text")!.TextContent);
        Assert.Equal("Added", added.QuerySelector(".order-diff-mark")!.TextContent);
        Assert.Equal("der Elternabend ist am **5. Mai** um 19 Uhr.", added.QuerySelector(".order-diff-text")!.TextContent);
        Assert.True(diff.InnerHtml.IndexOf("order-diff-removed", StringComparison.Ordinal) < diff.InnerHtml.IndexOf("order-diff-added", StringComparison.Ordinal));
        var same = cut.FindAll("[data-testid='order-diff-same']");
        Assert.Equal(2, same.Count);
        Assert.All(same, s => Assert.Null(s.GetAttribute("open")));
        Assert.Equal("1 paragraph without changes", same[1].QuerySelector("summary")!.TextContent);
        Assert.Empty(diff.QuerySelectorAll("b, strong"));
        Assert.Contains("&lt;b&gt;Wir&lt;/b&gt;", diff.InnerHtml);
        Assert.Equal([(view.OrderId, 2, "alice"), (view.OrderId, 1, "alice")], _exports.Calls);
        Assert.Equal("Hide changes", cut.Find("[data-version='2'] [data-testid='order-version-toggle']").TextContent);

        cut.Find("[data-version='2'] [data-testid='order-version-toggle']").Click();
        Assert.Empty(cut.FindAll("[data-testid='order-diff']"));
        cut.Find("[data-version='2'] [data-testid='order-version-toggle']").Click();
        cut.WaitForElement("[data-testid='order-diff']");
        Assert.Equal(2, _exports.Calls.Count);
    }

    [Fact]
    public void A_version_that_could_not_be_loaded_says_so_and_nothing_breaks()
    {
        var view = Delivered(RunView(2, RunStatus.Completed, RunOutcome.Converged, 13, Asked, 5));
        _exports.Texts.Clear();
        var cut = Render(view);

        cut.Find("[data-version='2'] [data-testid='order-version-toggle']").Click();

        cut.WaitForAssertion(() => Assert.Equal(OrderVersions.LoadFailed, cut.Find("[data-testid='order-version-error']").TextContent));
    }

    [Fact]
    public void A_version_without_text_says_why_and_the_next_one_compares_with_the_last_one_with_text()
    {
        var view = Delivered(
            RunView(2, RunStatus.Failed, RunOutcome.Failed, null, "Longer", 5),
            RunView(3, RunStatus.Completed, RunOutcome.Converged, 13, Asked, 9));
        _exports.Texts[(view.OrderId, 3)] = SecondText;
        _orders.SetResult(Result(view, 3, 3, SecondText));
        var cut = Render(view);

        var failed = cut.Find("[data-version='2']");
        Assert.EndsWith(" · could not be finished", failed.QuerySelector("[data-testid='order-version-line']")!.TextContent);
        Assert.Null(failed.QuerySelector("[data-testid='order-version-download']"));
        cut.Find("[data-version='3'] [data-testid='order-version-toggle']").Click();
        Assert.Equal("Compared with version 1:", cut.WaitForElement("[data-testid='order-diff-lead']").TextContent);
    }

    [Fact]
    public void Open_points_of_an_earlier_version_and_where_a_passage_was_found_are_shown()
    {
        var view = Delivered(RunView(2, RunStatus.Completed, RunOutcome.Converged, 13, Asked, 5));
        _orders.SetResult(Result(view, 2, 2, SecondText) with
        {
            EarlierOpenPoints = [new OrderEarlierPoint(1, "Es fehlt, bis wann man sich anmelden soll."), new OrderEarlierPoint(1, " ")],
            UnbackedPassages = [new OrderUnbackedPassage("Wir freuen uns auf Sie.", FactFindingKind.Unsupported, null, true, FromVersion: 1)],
        });

        var cut = Render(view);

        Assert.Equal("Noted for version 1 – your change may have settled it:", cut.Find("[data-testid='order-earlier-lead']").TextContent);
        Assert.Equal(["Es fehlt, bis wann man sich anmelden soll."], cut.FindAll("[data-testid='order-earlier-point']").Select(p => p.TextContent));
        Assert.Equal("Found in version 1.", cut.Find("[data-testid='order-unbacked'] [data-testid='order-passage-from']").TextContent);
    }

    [Fact]
    public void Fixed_sentences_about_an_earlier_version_stand_under_their_own_neutral_lead()
    {
        var view = Delivered(RunView(2, RunStatus.Completed, RunOutcome.Converged, 13, Asked, 5));
        _orders.SetResult(Result(view, 2, 2, SecondText) with
        {
            EarlierOpenPoints =
            [
                new OrderEarlierPoint(1, "Es fehlt, bis wann man sich anmelden soll."),
                new OrderEarlierPoint(1, "The checks of version 1 were not taken over, so anything they left open was not checked again.", EarlierPointKind.Note),
            ],
        });

        var cut = Render(view);

        Assert.Equal(["Es fehlt, bis wann man sich anmelden soll."],
            cut.FindAll("[data-testid='order-earlier-points'] [data-testid='order-earlier-point']").Select(p => p.TextContent));
        Assert.Equal("About version 1:", cut.Find("[data-testid='order-earlier-notes-lead']").TextContent);
        var note = cut.Find("[data-testid='order-earlier-notes'] [data-testid='order-earlier-point']");
        Assert.Equal(("note", "The checks of version 1 were not taken over, so anything they left open was not checked again."), (note.GetAttribute("data-kind"), note.TextContent));
    }

    [Fact]
    public void Only_fixed_sentences_about_an_earlier_version_never_say_that_the_change_may_have_settled_them()
    {
        var view = Delivered(RunView(2, RunStatus.Completed, RunOutcome.Converged, 13, Asked, 5));
        _orders.SetResult(Result(view, 2, 2, SecondText) with
        {
            EarlierOpenPoints = [new OrderEarlierPoint(1, "1 flagged passage could not be checked or listed.", EarlierPointKind.Note)],
        });

        var cut = Render(view);

        Assert.Empty(cut.FindAll("[data-testid='order-earlier-lead']"));
        Assert.DoesNotContain("may have settled", cut.Find("[data-testid='order-open-points']").TextContent, StringComparison.Ordinal);
        Assert.Equal("About version 1:", cut.Find("[data-testid='order-earlier-notes-lead']").TextContent);
    }

    [Theory]
    [InlineData(InstructionOrigin.Stated, "Do not mention the price.", "Asked for: “Do not mention the price.”")]
    [InlineData(InstructionOrigin.Memory, "Never use exclamation marks.", "Your About me details say: “Never use exclamation marks.”")]
    [InlineData(InstructionOrigin.Memory, null, "This may go against the About me details of the person who ordered the text; they are hidden here.")]
    public void A_passage_against_an_instruction_from_before_the_latest_change_is_a_hint_that_says_so(InstructionOrigin origin, string? instruction, string asked)
    {
        var view = Delivered(RunView(2, RunStatus.Completed, RunOutcome.Converged, 13, Asked, 5));
        _orders.SetResult(Result(view, 2, 2, SecondText) with
        {
            UnbackedPassages = [new OrderUnbackedPassage("Wir freuen uns auf Sie.", FactFindingKind.Instruction, instruction, false, origin, BeforeLastChange: true)],
        });

        var cut = Render(view);

        Assert.Empty(cut.FindAll("[data-testid='order-against-instruction']"));
        Assert.DoesNotContain("may not follow", cut.Markup, StringComparison.Ordinal);
        var hint = cut.Find("[data-testid='order-hint'][data-kind='against-instruction']");
        Assert.Contains(asked, hint.TextContent, StringComparison.Ordinal);
        Assert.Equal(RevisionLines.BeforeLastChangeNote, hint.QuerySelector("[data-testid='order-passage-before-change']")!.TextContent);
        Assert.Equal("This instruction applied before your latest change; your change may have replaced it.", RevisionLines.BeforeLastChangeNote);
    }

    [Fact]
    public void The_diff_component_renders_unchanged_text_and_says_when_nothing_changed()
    {
        var cut = RenderComponent<OrderVersionDiff>(p => p.Add(c => c.Before, FirstText).Add(c => c.After, FirstText).Add(c => c.BeforeVersion, 1));

        Assert.Equal(OrderVersionDiff.NoChange, cut.Find("[data-testid='order-diff-none']").TextContent);
        Assert.Equal("3 paragraphs without changes", cut.Find("[data-testid='order-diff-same'] summary").TextContent);
        Assert.Empty(cut.FindAll("[data-testid='order-diff-added'], [data-testid='order-diff-removed']"));
    }

    [Theory]
    [InlineData(OrderDisplayState.Failed, RunStatus.Failed, RunOutcome.Failed)]
    [InlineData(OrderDisplayState.Stopped, RunStatus.Aborted, RunOutcome.Aborted)]
    [InlineData(OrderDisplayState.Working, RunStatus.Running, null)]
    public void Warnings_of_a_new_version_say_which_version_they_concern_and_never_hide_those_of_the_text_shown(
        OrderDisplayState state, RunStatus status, RunOutcome? outcome)
    {
        var runs = new[] { RunView(1, RunStatus.Completed, RunOutcome.Converged, 14), RunView(2, status, outcome, null, Asked, 5) };
        var newWarning = Warning(runs[1].RunId, "The writer could not be reached.");
        var shownWarning = Warning(runs[0].RunId, "Some pages of bill.pdf have no text.");
        var view = _orders.Add("alice", OrderTestData.View(state, hasText: false) with { Runs = runs, CurrentRun = runs[1], Warnings = [newWarning] });
        var note = OrderTestData.IsFinished(state) ? string.Format(RevisionLines.NotFinishedFormat, 2, 1) : string.Format(RevisionLines.StillWritingFormat, 1);
        _orders.SetResult(Result(view, 1, 2, FirstText, note) with { Display = view.Display, Warnings = [shownWarning] });

        var cut = Render(view);

        var blocks = cut.FindAll("[data-testid='run-warnings']");
        Assert.Equal(["1", "2"], blocks.Select(b => b.GetAttribute("data-version")));
        Assert.Equal("Warnings for version 1", blocks[0].QuerySelector("h2")!.TextContent);
        Assert.Equal("The result is ready, but not everything went as planned. Please keep this in mind when you use it.", blocks[0].QuerySelector("[data-testid='run-warnings-intro']")!.TextContent);
        Assert.Equal(["Some pages of bill.pdf have no text."], blocks[0].QuerySelectorAll("[data-testid='run-warning']").Select(w => w.TextContent));
        Assert.Equal("Warnings for version 2", blocks[1].QuerySelector("h2")!.TextContent);
        var intro = blocks[1].QuerySelector("[data-testid='run-warnings-intro']")!.TextContent;
        Assert.Equal(status == RunStatus.Running
            ? "Version 2 is still being written. So far, not everything went as planned with it. This does not concern the text above (version 1):"
            : "Version 2 could not be finished. These problems came up while it was written. They do not concern the text above (version 1), which is unchanged:", intro);
        Assert.Equal(["The writer could not be reached."], blocks[1].QuerySelectorAll("[data-testid='run-warning']").Select(w => w.TextContent));
        Assert.DoesNotContain("ended without a result", cut.Markup);
        Assert.Equal(2, cut.FindAll("h2[id^='run-warnings-title']").Select(h => h.Id).Distinct().Count());
        Assert.Contains("12. Mai", cut.Find("[data-testid='order-result']").TextContent);
    }

    [Fact]
    public void A_single_version_keeps_the_warnings_block_as_before()
    {
        var view = Delivered();
        var warning = Warning(view.Runs[0].RunId, "Some pages of bill.pdf have no text.");
        _orders.SetResult(Result(view, 1, 1, FirstText) with { Warnings = [warning] });

        var cut = Render(view);

        var block = cut.Find("[data-testid='run-warnings']");
        Assert.Null(block.GetAttribute("data-version"));
        Assert.Equal("Warnings", block.QuerySelector("h2")!.TextContent);
        Assert.Equal("run-warnings-title", block.QuerySelector("h2")!.Id);
    }

    private static Geef.Atelier.Core.Domain.Warnings.RunWarningEntity Warning(Guid runId, string message) => new()
    {
        Id = Guid.NewGuid(),
        RunId = runId,
        Source = Geef.Atelier.Core.Domain.Warnings.RunWarningSources.Grounding,
        Code = "grounding.provider_skipped",
        Message = message,
        CreatedAt = OrderTestData.Start,
    };
}
