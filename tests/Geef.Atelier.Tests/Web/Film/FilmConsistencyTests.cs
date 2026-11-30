using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Tests.Web.HowItWorks;
using Geef.Atelier.Web.Components.UI.Landing;

namespace Geef.Atelier.Tests.Web.Film;

/// <summary>
/// The film on the start page is rendered ahead of time by <c>tools/film</c>. These tests keep it from drifting away from the
/// application: its fixed sentences, the length the page names, and the files it was made from. They need neither Node nor a
/// browser. When one is red after an intended change, render the film again (<c>tools/film/README.md</c>). The recordings and
/// the films themselves are not part of the repository (see <see cref="FilmMedia"/>).
/// </summary>
public sealed class FilmConsistencyTests
{
    private static readonly string Repo = LandingLinksTests.RepoRoot();
    private static readonly string Film = Path.Combine(Repo, "tools", "film");
    private static readonly string Media = Path.Combine(Repo, "src", "Geef.Atelier.Web", "wwwroot", "media");

    private static readonly string[] Outputs =
    [
        "atelier-film-de-poster.jpg", "atelier-film-de.mp4", "atelier-film-de.vtt",
        "atelier-film-en-poster.jpg", "atelier-film-en.mp4", "atelier-film-en.vtt",
    ];

    [Fact]
    public void The_box_of_the_film_says_what_the_application_says()
    {
        var report = Json("content", "ui.json").GetProperty("report");

        Assert.Equal(OrderCheckLines.Heading, report.GetProperty("heading").GetString());
        Assert.Equal(
            string.Format(CultureInfo.InvariantCulture, OrderCheckLines.ReviewChecksFormat, 4) + OrderCheckLines.ReviewRevisedOnce + OrderCheckLines.AutomaticEnd,
            report.GetProperty("review").GetString());
        Assert.Equal(ExpectedCheckLines.FactsCheckedNoFiles, report.GetProperty("facts").GetString());
    }

    [Fact]
    public void The_two_sentences_of_the_box_are_what_the_result_page_would_show_for_the_run_in_the_film()
    {
        // The run the film shows: a first draft read by the checks of the standard way, one revision, checked again and taken;
        // the facts of the delivered draft checked without files, with nothing left that is not backed.
        var checks = SystemCrew.ReviewedTemplate.ReviewerProfileNames
            .Where(name => name != SystemCrew.StyleGuardName && name != SystemCrew.FidelityReviewName)
            .ToList();
        var reviewers = checks.Select(name => new ReportReviewer(name, "answered", null)).ToList();
        ReportRound Round(int iteration, RoundKind kind, string decision) =>
            new(iteration, iteration, kind, reviewers, 0, 0, 0, decision, [], [], 0, 0, 0, 0);
        var rounds = new[] { Round(1, RoundKind.Draft, IterationDecisionCodes.First), Round(2, RoundKind.Revision, IterationDecisionCodes.Accepted) };
        var review = new RunReportReview(null, rounds, 2, 2, ReviewStopReason.Clean, true, [], [], [],
            new ReportStyle(StylePassState.NotApplied, StylePassReasons.Rejected, "model", null, null, 0, 0, 0, 10, 10, 0, 0, null, [], [], [], [], []),
            1, 1, new Dictionary<string, string>());

        var facts = new FactCheckSummary(FactCheckMode.On, FactCheckScope.Full, FactCheckState.Checked, [], [], [], 1, "model", false, "1");

        var shown = OrderCheckLines.Build(
            new RunReport(3, "direct", OrderConstraints.None, [], [], [], 1, rounds.Length, FactCheck: facts, Review: review), hasOpenPoints: false);

        var box = Json("content", "ui.json").GetProperty("report");
        Assert.Equal(shown.Checked[0], box.GetProperty("review").GetString());
        Assert.Contains(box.GetProperty("facts").GetString()!, shown.Checked);
        var names = Json("content", "ui.json").GetProperty("checks");
        Assert.Equal(
            checks.Select(name => SystemCrew.CodeOnlyReviewerProfiles[name].DisplayName),
            new[] { "automatic", "fact", "requirements", "reader" }.Select(key => names.GetProperty(key).GetString()!));
    }

    [Fact]
    public void The_four_checks_of_the_film_carry_the_names_of_the_application()
    {
        var checks = Json("content", "ui.json").GetProperty("checks");

        Assert.Equal(SystemCrew.DeterministicChecksProfile.DisplayName, checks.GetProperty("automatic").GetString());
        Assert.Equal(SystemCrew.SourceFactCheckProfile.DisplayName, checks.GetProperty("fact").GetString());
        Assert.Equal(SystemCrew.RequirementsReviewProfile.DisplayName, checks.GetProperty("requirements").GetString());
        Assert.Equal(SystemCrew.ReaderReviewProfile.DisplayName, checks.GetProperty("reader").GetString());
    }

    [Fact]
    public void The_card_and_the_margin_notes_of_the_film_read_like_the_example_of_the_start_page()
    {
        var ui = Json("content", "ui.json");
        var example = File.ReadAllText(Path.Combine(Repo, "src", "Geef.Atelier.Web", "Components", "UI", "Landing", "LandingExample.razor"));
        string[] lines =
        [
            ui.GetProperty("card").GetProperty("title").GetString()!,
            ui.GetProperty("card").GetProperty("skip").GetString()!,
            ui.GetProperty("card").GetProperty("skipHint").GetString()!,
            ui.GetProperty("notes").GetProperty("fillIn").GetString()!,
            ui.GetProperty("notes").GetProperty("fromAnswer").GetString()!,
            ui.GetProperty("notes").GetProperty("mayNotBeBacked").GetString()!,
        ];

        Assert.All(lines, line => Assert.Contains(line, example, StringComparison.Ordinal));
    }

    [Fact]
    public void The_start_page_names_the_length_of_the_rendered_film()
    {
        var timeline = Json("timeline.json");
        var total = timeline.GetProperty("totalSeconds").GetDouble();

        Assert.Equal(LandingFilm.LengthSeconds, (int)Math.Round(total, MidpointRounding.AwayFromZero));
        Assert.InRange(total, 1, 60);
        Assert.Equal(timeline.GetProperty("totalFrames").GetInt32(), timeline.GetProperty("scenes").EnumerateArray().Sum(s => s.GetProperty("frames").GetInt32()));
    }

    [Fact]
    public void The_films_were_rendered_from_the_project_as_it_is_now()
    {
        var rendered = Json("rendered.json");
        var expected = new[] { "content", "lib", "scripts", "src", Path.Combine("public", "audio") }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(Film, folder), "*", SearchOption.AllDirectories))
            .Select(path => Path.GetRelativePath(Film, path).Replace(Path.DirectorySeparatorChar, '/'))
            .Where(name => !name.Split('/').Contains("generated"))
            .Union(FilmMedia.Recordings)
            .Concat(["timeline.json", "package-lock.json"])
            .Order(StringComparer.Ordinal)
            .ToArray();

        var inputs = rendered.GetProperty("inputs").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString());
        Assert.Equal(expected, inputs.Keys.Order(StringComparer.Ordinal));
        Assert.All(inputs.Where(input => !FilmMedia.Recordings.Contains(input.Key)), input => AssertUnchanged(input.Key, input.Value));
        Assert.True(rendered.GetProperty("music").GetBoolean(), "The shipped film has music.");
    }

    [FilmMediaFact]
    public void The_films_were_rendered_with_these_recordings()
    {
        var inputs = Json("rendered.json").GetProperty("inputs");

        Assert.All(FilmMedia.Recordings, name => AssertUnchanged(name, inputs.GetProperty(name).GetString()));
    }

    [Fact]
    public void The_films_were_drawn_with_the_fonts_and_the_brand_mark_of_the_application()
    {
        var wwwroot = Path.Combine(Repo, "src", "Geef.Atelier.Web", "wwwroot");
        var assets = Json("rendered.json").GetProperty("assets").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString());
        // The fonts the stylesheet declares; an unused file in the folder is none of them.
        var fonts = Regex.Matches(File.ReadAllText(Path.Combine(wwwroot, "atelier.css")), @"url\('/fonts/([^']+)'\)")
            .Select(match => "fonts/" + match.Groups[1].Value).Distinct(StringComparer.Ordinal).ToList();
        Assert.NotEmpty(fonts);

        Assert.Equal(fonts.Order(StringComparer.Ordinal), assets.Keys.Where(name => name.StartsWith("fonts/", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        var mark = Assert.Single(assets.Keys, name => !name.StartsWith("fonts/", StringComparison.Ordinal));
        Assert.StartsWith("img/brand/", mark, StringComparison.Ordinal);
        Assert.All(assets, asset => Assert.True(Hash(Path.Combine(wwwroot, asset.Key)) == asset.Value,
            $"wwwroot/{asset.Key} changed after the film was rendered: run \"npm run render\" in tools/film."));
    }

    [Fact]
    public void The_still_pictures_and_captions_are_those_of_that_rendering()
    {
        var outputs = Json("rendered.json").GetProperty("outputs").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString());

        Assert.Equal(Outputs, outputs.Keys.Order(StringComparer.Ordinal));
        Assert.All(outputs.Where(output => !FilmMedia.Films.Contains(output.Key)),
            output => Assert.Equal(output.Value, Hash(Path.Combine(Media, output.Key))));
        Assert.All(Outputs.Where(name => name.EndsWith(".vtt", StringComparison.Ordinal)),
            name => Assert.StartsWith("WEBVTT", File.ReadAllText(Path.Combine(Media, name)), StringComparison.Ordinal));
    }

    [FilmMediaFact]
    public void The_two_films_are_those_of_that_rendering()
    {
        var outputs = Json("rendered.json").GetProperty("outputs");

        Assert.All(FilmMedia.Films, name =>
        {
            Assert.Equal(outputs.GetProperty(name).GetString(), Hash(Path.Combine(Media, name)));
            Assert.InRange(new FileInfo(Path.Combine(Media, name)).Length, 1, 5_000_000);
        });
    }

    [Fact]
    public void The_recordings_and_films_are_all_there_or_none_is()
    {
        var missing = FilmMedia.Paths().Where(path => !File.Exists(path)).ToList();

        Assert.True(missing.Count == 0 || missing.Count == FilmMedia.Paths().Count,
            "Part of the recordings and films is missing: " + string.Join(", ", missing.Select(path => Path.GetRelativePath(Repo, path))));
    }

    [Fact]
    public void The_repository_holds_no_audio_or_video_but_the_two_tones_of_the_film_project()
    {
        // An unpacked download has no git folder and nothing that could be committed.
        var git = Path.Combine(Repo, ".git");
        if (!Directory.Exists(git) && !File.Exists(git)) return;
        using var process = Process.Start(new ProcessStartInfo("git", ["-C", Repo, "ls-files", "-z"]) { RedirectStandardOutput = true })!;
        var tracked = process.StandardOutput.ReadToEnd().Split('\0', StringSplitOptions.RemoveEmptyEntries);
        process.WaitForExit();

        Assert.Equal(0, process.ExitCode);
        Assert.NotEmpty(tracked);
        Assert.Equal(
            ["tools/film/public/audio/accent-check.mp3", "tools/film/public/audio/accent-mark.mp3"],
            tracked.Where(name => Regex.IsMatch(name, @"\.(mp3|mp4|m4a|wav|aac|ogg|opus|flac|mov|webm|m4v|mkv|avi|wmv|wma|aif|aiff|mpg|mpeg)$", RegexOptions.IgnoreCase))
                .Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_old_film_is_gone()
    {
        Assert.Empty(Directory.EnumerateFiles(Media, "geef-film*"));
    }

    private static void AssertUnchanged(string name, string? checksum) => Assert.True(Hash(Path.Combine(Film, name)) == checksum,
        $"{name} changed after the film was rendered: run \"npm run render\" in tools/film.");

    private static JsonElement Json(params string[] parts) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine([Film, .. parts]))).RootElement.Clone();

    private static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
}
