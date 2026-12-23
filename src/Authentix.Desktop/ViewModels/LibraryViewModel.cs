using Authentix.Core;
using Authentix.Core.Backends;
using Authentix.Core.Common;
using Authentix.Core.Library;
using Authentix.Desktop.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Authentix.Desktop.ViewModels;

public sealed record Choice<T>(string Name, T Value)
{
    public override string ToString() => Name;
}

public sealed record GameItem(
    GameProfile Game, string PlatformName, Badge Backend, Badge? Roms, string LaunchBoxCommand, LibraryViewModel Owner);

public sealed partial class LibraryViewModel : ObservableObject
{
    private readonly AuthentixServices _services;
    private readonly IShell _shell;
    private readonly ActivityViewModel _activity;
    private readonly Func<Task> _refreshAll;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    [NotifyPropertyChangedFor(nameof(HasGames))]
    private IReadOnlyList<GameItem> _games = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private bool _isAdding;

    [ObservableProperty]
    private string _title = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Backends))]
    private Choice<GamePlatform> _platform;

    [ObservableProperty]
    private Choice<string>? _backend;

    [ObservableProperty]
    private string _executablePath = "";

    [ObservableProperty]
    private string _configPath = "";

    [ObservableProperty]
    private Choice<string?> _romProfile;

    [ObservableProperty]
    private bool _fullscreen;

    [ObservableProperty]
    private string? _formError;

    public LibraryViewModel(AuthentixServices services, IShell shell, ActivityViewModel activity, Func<Task> refreshAll)
    {
        (_services, _shell, _activity, _refreshAll) = (services, shell, activity, refreshAll);
        RomProfiles = [new("None", null), .. services.Roms.Profiles.Select(p => new Choice<string?>(p.Name, p.Id))];
        _platform = Platforms[0];
        _backend = Backends[0];
        _romProfile = RomProfiles[0];
    }

    public ActivityViewModel Activity => _activity;

    public bool HasGames => Games.Count > 0;

    public bool IsEmpty => !HasGames && !IsAdding;

    public IReadOnlyList<Choice<GamePlatform>> Platforms { get; } =
        [.. Enum.GetValues<GamePlatform>().Select(p => new Choice<GamePlatform>(p.DisplayName(), p))];

    public IReadOnlyList<Choice<string>> Backends =>
    [
        new("Auto", BackendCatalog.Auto),
        .. BackendCatalog.All
            .Where(b => b.Supports(_services.Host) && b.Platforms.Contains(Platform.Value))
            .Select(b => new Choice<string>(b.Name, b.Id)),
    ];

    public IReadOnlyList<Choice<string?>> RomProfiles { get; }

    public async Task RefreshAsync() => Games = await Task.Run(() =>
    {
        // Profiles are shared by many games, and validating one reads every file in it.
        var games = _services.Games.List();
        var reports = games.Select(g => g.RomProfile).OfType<string>().Distinct()
            .ToDictionary(id => id, _services.Roms.Evaluate);
        return (IReadOnlyList<GameItem>)[.. games.Select(game => new GameItem(
            game,
            game.Platform.DisplayName(),
            BackendBadge(game),
            game.RomProfile is { } id
                ? Badge.For(reports[id].Status, reports[id].Summary) is var badge ? badge with { Text = $"ROMs {badge.Text.ToLowerInvariant()}" } : null
                : null,
            LaunchBoxExporter.ToCommand(_services.LaunchBox.Export(game, LaunchBoxExporter.DefaultCliPath())),
            this))];
    });

    private Badge BackendBadge(GameProfile game)
    {
        try
        {
            var backend = _services.Planner.ResolveBackend(game);
            return _services.Emulators.GetInstalled(backend.Id) is { } installed
                ? new Badge($"{backend.Name} {installed.Version}", BadgeKind.Good)
                : new Badge($"{backend.Name} not installed", BadgeKind.Warn, "Install it from the Backends tab.");
        }
        catch (AuthentixException e)
        {
            return new Badge("No usable backend", BadgeKind.Bad, e.Message);
        }
    }

    [RelayCommand]
    private Task LaunchAsync(GameItem item) => _activity.RunAsync($"Starting {item.Game.Title}", (_, _) =>
    {
        var plan = _services.Planner.Plan(item.Game);
        using var running = _services.Launcher.Start(plan);
        var warning = plan.Warnings.Count > 0 ? $" {string.Join(' ', plan.Warnings)}" : "";
        return Task.FromResult($"Started {item.Game.Title} in {plan.Backend.Name}.{warning}");
    });

    [RelayCommand]
    private async Task CopyLaunchBoxAsync(GameItem item)
    {
        await _shell.CopyAsync(item.LaunchBoxCommand);
        _activity.Report($"Copied the LaunchBox command for {item.Game.Title}.");
    }

    [RelayCommand]
    private Task RemoveAsync(GameItem item) => _activity.RunAsync($"Removing {item.Game.Title}", (_, _) =>
    {
        _services.Games.Remove(item.Game.Id);
        return Task.FromResult($"Removed {item.Game.Title}. Its files were kept.");
    }, _refreshAll);

    [RelayCommand]
    private async Task ExportLaunchBoxAsync()
    {
        if (await _shell.PickSaveFileAsync("Export LaunchBox commands", "authentix-launchbox.json") is { } path)
        {
            await _activity.RunAsync("Exporting LaunchBox commands", async (_, ct) =>
            {
                var entries = _services.Games.List()
                    .Select(g => _services.LaunchBox.Export(g, LaunchBoxExporter.DefaultCliPath())).ToList();
                await File.WriteAllTextAsync(path, LaunchBoxExporter.ToJson(entries), ct);
                return $"Exported {entries.Count} LaunchBox commands to {path}.";
            });
        }
    }

    [RelayCommand]
    private void BeginAdd() => IsAdding = true;

    [RelayCommand]
    private void CancelAdd()
    {
        IsAdding = false;
        FormError = null;
        Title = ExecutablePath = ConfigPath = "";
        Fullscreen = false;
        RomProfile = RomProfiles[0];
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        try
        {
            var game = _services.Games.Add(new NewGame(
                Title, Platform.Value, Backend?.Value, ExecutablePath, ConfigPath, RomProfile.Value, Fullscreen));
            CancelAdd();
            await _refreshAll();
            _activity.Report($"Added {game.Title}.");
        }
        catch (Exception e) when (e is AuthentixException or IOException or UnauthorizedAccessException)
        {
            FormError = e.Message;
        }
    }

    [RelayCommand]
    private async Task BrowseExecutableAsync() =>
        ExecutablePath = (await _shell.PickFilesAsync("Choose the game", multiple: false)).FirstOrDefault() ?? ExecutablePath;

    [RelayCommand]
    private async Task BrowseConfigAsync() =>
        ConfigPath = (await _shell.PickFilesAsync("Choose the config file", multiple: false)).FirstOrDefault() ?? ConfigPath;

    partial void OnPlatformChanged(Choice<GamePlatform> value) => Backend = Backends[0];
}
