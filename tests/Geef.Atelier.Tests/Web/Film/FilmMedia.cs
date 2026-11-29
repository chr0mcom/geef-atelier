using Geef.Atelier.Tests.Web.HowItWorks;

namespace Geef.Atelier.Tests.Web.Film;

/// <summary>
/// The recordings and films that are not part of the repository. A checkout that has them is checked against them; in one without
/// them the tests that need them are reported as skipped, never as passed.
/// </summary>
internal static class FilmMedia
{
    /// <summary>The scene pieces and the music, relative to <c>tools/film</c>.</summary>
    public static readonly string[] Recordings =
    [
        .. from language in new[] { "de", "en" } from scene in Enumerable.Range(1, 6) select $"public/audio/{language}/scene-{scene}.mp3",
        "public/audio/music.mp3",
    ];

    /// <summary>The two rendered films, by name in <c>wwwroot/media</c>.</summary>
    public static readonly string[] Films = ["atelier-film-de.mp4", "atelier-film-en.mp4"];

    /// <summary>Why a test did not run.</summary>
    public const string Absent = "The recordings and films are not part of the repository and are not in this checkout.";

    /// <summary>Every one of these files, with its full path.</summary>
    public static IReadOnlyList<string> Paths()
    {
        var repo = LandingLinksTests.RepoRoot();
        return
        [
            .. Recordings.Select(name => Path.Combine(repo, "tools", "film", name)),
            .. Films.Select(name => Path.Combine(repo, "src", "Geef.Atelier.Web", "wwwroot", "media", name)),
        ];
    }

    /// <summary>All of them are in this checkout.</summary>
    public static bool Present => Paths().All(File.Exists);
}

/// <summary>A fact that needs the recordings and films.</summary>
public sealed class FilmMediaFactAttribute : FactAttribute
{
    /// <summary>Skips the test where the files are not there.</summary>
    public FilmMediaFactAttribute()
    {
        if (!FilmMedia.Present) Skip = FilmMedia.Absent;
    }
}

/// <summary>A theory that needs the recordings and films.</summary>
public sealed class FilmMediaTheoryAttribute : TheoryAttribute
{
    /// <summary>Skips the test where the files are not there.</summary>
    public FilmMediaTheoryAttribute()
    {
        if (!FilmMedia.Present) Skip = FilmMedia.Absent;
    }
}
