using System.Globalization;
using System.Text;
using Authentix.Core.Backends;
using Authentix.Core.Common;
using Authentix.Core.Launch;
using Authentix.Core.Roms;

namespace Authentix.Core.Library;

public sealed record NewGame(
    string Title,
    GamePlatform Platform,
    string? Backend = null,
    string? ExecutablePath = null,
    string? ConfigPath = null,
    string? RomProfile = null,
    bool Fullscreen = false,
    string? Id = null);

public sealed class GameLibrary(AppPaths paths, RomLibrary roms)
{
    private readonly JsonFileStore<GameLibraryDocument> _store = new(
        paths.GamesFile, CoreJson.Default.GameLibraryDocument, () => GameLibraryDocument.Empty);

    public IReadOnlyList<GameProfile> List() =>
        [.. _store.Load().Games.OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase)];

    public GameProfile Get(string id) =>
        _store.Load().Games.FirstOrDefault(g => IsId(g, id)) ?? throw NotFound(id);

    public GameProfile Add(NewGame game)
    {
        if (string.IsNullOrWhiteSpace(game.Title))
        {
            throw new AuthentixException("Enter a title.");
        }

        var executable = ExistingPath(game.ExecutablePath, "The game path");
        var config = ExistingPath(game.ConfigPath, "The config path");
        if (executable is null && config is null)
        {
            throw new AuthentixException("Choose a game file or folder, a config file, or both.");
        }

        if (game.Platform == GamePlatform.MsDos && DosFileName.GetProblem(executable) is { } problem)
        {
            throw new AuthentixException(problem);
        }

        var backend = NullIfBlank(game.Backend)?.ToLowerInvariant() ?? BackendCatalog.Auto;
        if (backend != BackendCatalog.Auto)
        {
            var descriptor = BackendCatalog.Get(backend);
            if (!descriptor.Platforms.Contains(game.Platform))
            {
                throw new AuthentixException($"{descriptor.Name} does not support {game.Platform.DisplayName()} games.");
            }
        }

        var profile = NullIfBlank(game.RomProfile) is { } id ? roms.GetProfile(id).Id : null;
        GameProfile? added = null;
        _store.Update(doc =>
        {
            added = new GameProfile(
                ChooseId(game, doc.Games), game.Title.Trim(), game.Platform, backend, executable, config, profile,
                game.Fullscreen);
            return doc with { Games = [.. doc.Games, added] };
        });
        return added!;
    }

    public void Remove(string id) => _store.Update(doc =>
    {
        var remaining = doc.Games.Where(g => !IsId(g, id)).ToList();
        return remaining.Count < doc.Games.Count ? doc with { Games = remaining } : throw NotFound(id);
    });

    private static string ChooseId(NewGame game, IReadOnlyList<GameProfile> existing)
    {
        if (NullIfBlank(game.Id) is { } requested)
        {
            return Slugify(requested) != requested
                ? throw new AuthentixException("A game id can only use lower-case letters, digits and single hyphens.")
                : existing.Any(g => IsId(g, requested))
                    ? throw new AuthentixException($"A game with the id '{requested}' already exists.")
                    : requested;
        }

        var slug = Slugify(game.Title) is { Length: > 0 } s ? s : "game";
        var id = slug;
        for (var n = 2; existing.Any(g => IsId(g, id)); n++)
        {
            id = $"{slug}-{n.ToString(CultureInfo.InvariantCulture)}";
        }

        return id;
    }

    private static string Slugify(string text)
    {
        var slug = new StringBuilder();
        foreach (var c in text.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                slug.Append(c);
            }
            else if (slug.Length > 0 && slug[^1] != '-' && c != '\'')
            {
                slug.Append('-');
            }
        }

        return slug.ToString().TrimEnd('-');
    }

    private static string? ExistingPath(string? path, string what)
    {
        if (NullIfBlank(path) is not { } value)
        {
            return null;
        }

        var full = Path.GetFullPath(value);
        return Path.Exists(full) ? full : throw new AuthentixException($"{what} was not found: {full}");
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsId(GameProfile game, string id) => game.Id.Equals(id, StringComparison.OrdinalIgnoreCase);

    private static AuthentixException NotFound(string id) => new($"There is no game with the id '{id}'.");
}
