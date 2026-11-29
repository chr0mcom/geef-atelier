using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;

namespace Geef.Atelier.Web.Display;

/// <summary>
/// Whether the films of the start page are part of this installation. They are not part of the repository, so a build from a plain
/// checkout has none; the start page then leaves the section out instead of showing a player that cannot play.
/// </summary>
/// <param name="Present">Both films are among the files the application serves.</param>
public sealed record LandingFilmFiles(bool Present)
{
    /// <summary>Looks for both films among the files the application serves.</summary>
    /// <param name="webRoot">The files the application serves.</param>
    public static LandingFilmFiles In(IFileProvider webRoot) =>
        new(webRoot.GetFileInfo("media/atelier-film-en.mp4").Exists && webRoot.GetFileInfo("media/atelier-film-de.mp4").Exists);
}

/// <summary>Registers <see cref="LandingFilmFiles"/>.</summary>
public static class LandingFilmFilesRegistration
{
    /// <summary>Looks once for the films among the files this application serves.</summary>
    /// <param name="services">The services of the application.</param>
    public static IServiceCollection AddLandingFilmFiles(this IServiceCollection services)
    {
        services.TryAddSingleton(provider =>
            LandingFilmFiles.In(provider.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider));
        return services;
    }
}
