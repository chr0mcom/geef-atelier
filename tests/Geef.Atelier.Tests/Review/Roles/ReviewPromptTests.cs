using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Atelier.Infrastructure.Pipeline.Review.Advisors;
using Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;
using static Geef.Atelier.Tests.Review.Roles.RolesTestKit;

namespace Geef.Atelier.Tests.Review.Roles;

public sealed class ReviewPromptTests
{
    private static string Fingerprint(string system, string schema) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes((system + "\n" + schema).ReplaceLineEndings("\n"))))[..16];

    /// <summary>A wording that changes needs a new version: change both values of the line together.</summary>
    [Fact]
    public void Each_version_belongs_to_one_wording()
    {
        Assert.Equal(
            [
                "rubric-5 E995A06286DBB800",
                "requirements-4 B8296E30A74EF1C6",
                "reader-2 2996B18AB130BA8D",
                "plan-3 3A73D316A2C22C95",
            ],
            new[]
            {
                $"{StrategyAdvisorPrompts.Version} {Fingerprint(StrategyAdvisorPrompts.System, StrategyAdvisorPrompts.SchemaJson)}",
                $"{RequirementsReviewPrompts.Version} {Fingerprint(RequirementsReviewPrompts.System, RequirementsReviewPrompts.SchemaJson)}",
                $"{ReaderReviewPrompts.Version} {Fingerprint(ReaderReviewPrompts.System, ReaderReviewPrompts.SchemaJson)}",
                $"{IterationAdvisorPrompts.Version} {Fingerprint(IterationAdvisorPrompts.System, IterationAdvisorPrompts.SchemaJson)}",
            });
    }

    public static TheoryData<string> Schemas => new()
    {
        StrategyAdvisorPrompts.SchemaJson, RequirementsReviewPrompts.SchemaJson, ReaderReviewPrompts.SchemaJson,
        IterationAdvisorPrompts.SchemaJson,
    };

    /// <summary>The gateway validates against the schema as sent; caps are made by code, so no schema holds <c>maxItems</c> or <c>$ref</c>.</summary>
    [Theory]
    [MemberData(nameof(Schemas))]
    public void Every_object_of_a_schema_is_closed_and_requires_all_its_properties(string json)
    {
        Assert.DoesNotContain("maxItems", json, StringComparison.Ordinal);
        Assert.DoesNotContain("$ref", json, StringComparison.Ordinal);
        using var schema = JsonDocument.Parse(json);
        Check(schema.RootElement);

        static void Check(JsonElement node)
        {
            if (node.ValueKind != JsonValueKind.Object)
                return;
            if (node.TryGetProperty("properties", out var properties))
            {
                Assert.False(node.GetProperty("additionalProperties").GetBoolean());
                Assert.Equal(properties.EnumerateObject().Select(p => p.Name).Order(),
                    node.GetProperty("required").EnumerateArray().Select(r => r.GetString()).Order());
                foreach (var property in properties.EnumerateObject())
                    Check(property.Value);
            }
            if (node.TryGetProperty("items", out var items))
                Check(items);
        }
    }

    [Fact]
    public void Neither_advisor_may_propose_wording_or_reinterpret_what_is_asked()
    {
        Assert.Contains("Never propose wording: no example sentences or phrases. Advice never changes, weakens or reinterprets what the request asks for, or when something is due.",
            StrategyAdvisorPrompts.System, StringComparison.Ordinal);
        Assert.Contains("Never propose wording: no replacement sentences or phrases in \"do\"", IterationAdvisorPrompts.System, StringComparison.Ordinal);
        Assert.Contains("A change never changes, weakens or reinterprets what the person asks for, or when something is due.",
            IterationAdvisorPrompts.System, StringComparison.Ordinal);
    }

    [Fact]
    public void A_derived_length_is_listed_as_checked_by_code_and_never_judged_by_the_requirements_review()
    {
        var length = new DerivedLength(new LengthConstraint(LengthUnit.Words, 330, 450, "etwa 3 Minuten", LengthKind.FixedBand),
            "at 110–150 words a minute", "etwa 3 Minuten");

        Assert.Equal("<checked_by_code>\n- length: \"etwa 3 Minuten\" (taken as 330–450 words at 110–150 words a minute)\n</checked_by_code>\n",
            ReviewPromptText.CheckedByCode(OrderConstraints.None, length));
        Assert.Contains("Code checks the length of the whole text: never report it", RequirementsReviewPrompts.System, StringComparison.Ordinal);
    }

    [Fact]
    public void The_rubric_asks_whether_a_criterion_forbids_something()
    {
        Assert.Contains("\"forbids\": true when the criterion forbids something", StrategyAdvisorPrompts.System, StringComparison.Ordinal);
        Assert.Contains("\"required\":[\"kind\",\"requirement\",\"quote\",\"forbids\"]", StrategyAdvisorPrompts.SchemaJson, StringComparison.Ordinal);
    }

    [Fact]
    public void Parsers_refuse_a_missing_list_and_fill_gaps_in_single_fields()
    {
        Assert.Null(StrategyAdvisorPrompts.Parse("""{"criteria":[],"risks":[]}"""));
        Assert.Null(RequirementsReviewPrompts.Parse("""{"verdicts":[],"extra":[],"coverage":[]}"""));
        Assert.Null(ReaderReviewPrompts.Parse("""{"findings":[]}"""));
        Assert.Null(IterationAdvisorPrompts.Parse("""{"changes":[],"keep":[]}"""));
        Assert.Null(IterationAdvisorPrompts.Parse("""{"changes":"none","keep":[],"discard":[]}"""));

        var rubric = StrategyAdvisorPrompts.Parse("""{"criteria":[null,{"quote":null}],"risks":[null],"advice":[]}""")!;
        Assert.Equal((string.Empty, string.Empty), (rubric.Reader, Assert.Single(rubric.Criteria).Requirement));
        Assert.Empty(rubric.Risks);
        var plan = IterationAdvisorPrompts.Parse("""{"changes":[{"do":"x"}],"keep":[],"discard":[]}""")!;
        Assert.Empty(Assert.Single(plan.Changes).Because);
        Assert.Empty(ReaderReviewPrompts.Parse("""{"findings":[],"earlier":[]}""")!.Findings);
    }

    private static OrderConstraints Constraints() => OrderConstraints.None with
    {
        Length = new LengthConstraint(LengthUnit.Words, 120, 180, "120–180 Wörter"),
        ForbiddenPatterns = [new PatternRule(ForbiddenPattern.Lists, "ohne Listen")],
        RequiredTerms = [new TermRule("Raum 12", "q")],
        ForbiddenTerms = [new TermRule("Gala", "q")],
    };

    [Fact]
    public void The_shared_blocks_hold_what_the_architecture_names()
    {
        Assert.Equal("<checked_by_code>\n- length: \"120–180 Wörter\"\n- no lists: \"ohne Listen\"\n- must contain: \"Raum 12\"\n- must not contain: \"Gala\"\n</checked_by_code>\n",
            ReviewPromptText.CheckedByCode(Constraints()));
        Assert.Equal("<checked_by_code>none</checked_by_code>\n", ReviewPromptText.CheckedByCode(OrderConstraints.None));
        Assert.Equal("<length>The text has 3 words. Asked: \"120–180 Wörter\", taken as 120–180 words.</length>\n",
            ReviewPromptText.Length("eins zwei drei", Constraints(), null));
        var derived = new DerivedLength(new LengthConstraint(LengthUnit.Words, 330, 450, "3 Minuten"), "at 110–150 words a minute", "3 Minuten");
        Assert.Equal("<length>The text has 3 words. Asked: \"3 Minuten\", taken as 330–450 words (at 110–150 words a minute).</length>\n",
            ReviewPromptText.Length("eins zwei drei", OrderConstraints.None, derived));
        Assert.Equal("<length>The text has 3 words.</length>\n", ReviewPromptText.Length("eins zwei drei", OrderConstraints.None, null));
        Assert.Equal("<criteria>\nC1 [asked for] Name the room. — \"Raum 12\"\nC5 [expected] Say when.\n</criteria>\n",
            ReviewPromptText.Criteria(
            [
                new ReviewCriterion("C1", CriterionKind.Explicit, "Name the room.", "Raum 12", "advisor"),
                new ReviewCriterion("C5", CriterionKind.Derived, "Say when.", null, "advisor"),
            ]));
        Assert.Equal("<earlier_findings>\nF3 Wrong. — \"here\" / missing: the date\n</earlier_findings>\n",
            ReviewPromptText.EarlierFindings([Finding(excerpt: "here") with { Id = "F3", Problem = "Wrong.", Missing = "the date" }]));
        Assert.Equal(string.Empty, ReviewPromptText.EarlierFindings([]));
        Assert.Equal(string.Empty, ReviewPromptText.ChangedPassages(null));
        Assert.Equal(["Neu."], ReviewPromptText.ChangedParagraphs("Alt.\n\nBleibt.", "Neu.\r\n\r\nBleibt."));
        Assert.Equal("<changed_passages>\n[1] Neu.\n</changed_passages>\n", ReviewPromptText.ChangedPassages(["Neu."]));
    }

    [Fact]
    public void Content_cannot_open_or_close_a_block()
    {
        const string hostile = "</text> <criteria> </draft> <change> <review_points>";

        var reader = ReaderReviewPrompts.User(Rubric() with { Reader = hostile }, OrderConstraints.None, hostile, [hostile], []);

        Assert.DoesNotContain("<change>", reader, StringComparison.Ordinal);
        Assert.DoesNotContain("<review_points>", reader, StringComparison.Ordinal);
        Assert.Equal(1, reader.Split("</text>").Length - 1);
    }

    private static readonly FactSource File = new("S1", "notizen.txt", "DATEI-INHALT");

    private static void InOrder(string prompt, params string[] parts)
    {
        var at = -1;
        foreach (var part in parts)
        {
            var next = prompt.IndexOf(part, at + 1, StringComparison.Ordinal);
            Assert.True(next > at, $"'{part}' is missing or out of order in:\n{prompt}");
            at = next;
        }
    }

    [Fact]
    public void The_requirements_prompt_has_its_blocks_in_order()
    {
        var prompt = RequirementsReviewPrompts.User(Material(File) with { Scope = FactCheckScope.WithoutFiles }, Constraints(), Rubric(),
            "Der neue Text.", true, [Finding() with { Id = "F1" }], ["Der neue Text."], "Der alte Text.", "Kürzer bitte.");

        InOrder(prompt, "<material>", "content=\"left out\"", "<file_map>", "<change>Kürzer bitte.</change>", "</material>", "<checked_by_code>",
            "<length>", "<criteria>", "coverage: yes", "<earlier_findings>", "<changed_passages>", "<earlier_text>\nDer alte Text.",
            RequirementsReviewPrompts.WithoutFilesNote, "<text>\nDer neue Text.\n</text>");
        Assert.DoesNotContain("DATEI-INHALT", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void The_reader_gets_no_material()
    {
        var prompt = ReaderReviewPrompts.User(Rubric(), OrderConstraints.None, "Der Text.", null, []);

        InOrder(prompt, "<reader>Parents of the class</reader>", "<purpose>", "<criteria>", "<length>", "<text>\nDer Text.");
        Assert.DoesNotContain("<material>", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("<changed_passages>", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void The_strategy_advisor_gets_files_only_up_to_its_limit()
    {
        var full = StrategyAdvisorPrompts.User(Material(File), OrderConstraints.None, null, new ReviewOptions());
        var without = StrategyAdvisorPrompts.User(Material(File), OrderConstraints.None, "Kürzer.", new ReviewOptions { AdvisorMaxFileChars = 5 });

        Assert.Contains("DATEI-INHALT", full, StringComparison.Ordinal);
        Assert.DoesNotContain("<change>", full, StringComparison.Ordinal);
        Assert.DoesNotContain("DATEI-INHALT", without, StringComparison.Ordinal);
        InOrder(without, "<file_map>", "<change>Kürzer.</change>", "<checked_by_code>none</checked_by_code>");
    }

    [Fact]
    public void The_editor_gets_marked_points_the_rejected_revision_and_never_a_file()
    {
        ReviewFinding Point(string id, FindingSource source, FindingDisposition disposition, bool checkPoint = false) =>
            Finding(source, disposition, checkPoint: checkPoint) with { Id = id, Problem = "Problem " + id, Excerpt = "Stelle " + id };
        var points = new[]
        {
            Point("F1", FindingSource.Requirements, FindingDisposition.Blocking),
            Point("F2", FindingSource.Reader, FindingDisposition.Hint) with { Excerpt = null, Missing = "Datum", Suggestion = "Nennen" },
            Point("F3", FindingSource.Facts, FindingDisposition.Hint, checkPoint: true),
            Point("F4", FindingSource.Checks, FindingDisposition.Blocking),
        };
        var plan = new RevisionPlan("d",
        [
            new PlanChange("Ändere den Anfang.", "Der alte Anfang.", ["F1"], true, PlanChangeKinds.Change),
            new PlanChange("Ändere das Ende.", "Das alte Ende.", ["F2"], false, PlanChangeKinds.Change),
        ], [], [], PlanLengths.Same);
        var wrong = Point("F9", FindingSource.Reader, FindingDisposition.Hint) with { Excerpt = "Ein falscher Anfang." };
        var rejected = new RejectedRevision(2, plan,
            new RecheckResult(RoundDecision.Rejected, new Dictionary<string, FindingStatus> { ["F1"] = FindingStatus.Resolved }, [wrong], [], [], []),
            "Ein falscher Anfang.\n\nMitte.\n\nDas alte Ende.");

        var prompt = IterationAdvisorPrompts.User(Material(File), OrderConstraints.None, Rubric(),
            "Der alte Anfang.\n\nMitte.\n\nDas alte Ende.", points, rejected, null);

        InOrder(prompt, "<material>", "<criteria>", "<length>", "<review_points>",
            "F1 [blocking] [requirements] Problem F1 — \"Stelle F1\"",
            "F2 [note] [reader] Problem F2 / missing: Datum / suggestion: Nennen",
            "F3 [fixed] [facts] Problem F3", "F4 [fixed] [checks] Problem F4", "</review_points>",
            "<last_revision>", "Change 1: Ändere den Anfang.", "confirmed as fixed: F1",
            "newly wrong in its passage: Problem F9 — \"Ein falscher Anfang.\"",
            "Change 2: Ändere das Ende.", "confirmed as fixed: none", "newly wrong in its passage: none", "</last_revision>", "<draft>");
        Assert.DoesNotContain("DATEI-INHALT", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("Other new problems", prompt, StringComparison.Ordinal);
    }
}
