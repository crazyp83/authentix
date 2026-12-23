using Authentix.Core;
using Authentix.Core.Roms;
using Authentix.Desktop.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Authentix.Desktop.ViewModels;

public sealed record RomFileItem(string Path, Badge Status, string Detail);

public sealed record RomProfileItem(
    string Name, string Description, string Summary, Badge Status, IReadOnlyList<RomFileItem> Files);

public sealed record RomImportRow(string File, Badge Outcome, string Detail);

public sealed partial class RomsViewModel(
    AuthentixServices services, IShell shell, ActivityViewModel activity, Func<Task> refreshAll) : ObservableObject
{
    [ObservableProperty]
    private IReadOnlyList<RomProfileItem> _profiles = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImportResults))]
    private IReadOnlyList<RomImportRow> _importResults = [];

    [ObservableProperty]
    private RomProfileItem? _official;

    [ObservableProperty]
    private RomProfileItem? _xtide;

    public ActivityViewModel Activity => activity;

    // Avalonia 11 cannot receive drops on X11, so Linux must not be told to drag files here.
    public string ImportTitle { get; } = services.Host.IsWindows
        ? "Drop ROM files, folders or .zip archives here"
        : "Import ROM files, folders or .zip archives";

    public bool HasImportResults => ImportResults.Count > 0;

    public async Task RefreshAsync()
    {
        var reports = await Task.Run(services.Roms.EvaluateAll);
        Official = ToItem(reports.First(r => r.Profile.Kind == RomProfileKind.OfficialSet));
        Xtide = ToItem(reports.First(r => r.Profile.Kind == RomProfileKind.Xtide));
        // The official set has its own card and no per-file list.
        Profiles = [.. reports.Where(r => r.Profile.Kind != RomProfileKind.OfficialSet).Select(ToItem)];
    }

    public Task ImportAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return Task.CompletedTask;
        }

        IReadOnlyList<RomImportItem> items = [];
        return activity.RunAsync("Importing ROMs", async (_, ct) =>
        {
            items = await services.RomImport.ImportAsync(paths, ct: ct);
            var imported = items.Count(i => i.Outcome == RomImportOutcome.Imported);
            return $"Imported {imported} of {items.Count} files.";
        }, () =>
        {
            ImportResults = [.. items.Select(i => new RomImportRow(i.Source, ToBadge(i.Outcome), i.Detail))];
            return refreshAll();
        });
    }

    [RelayCommand]
    private async Task ImportFilesAsync() =>
        await ImportAsync(await shell.PickFilesAsync("Choose ROM files or .zip archives", multiple: true));

    [RelayCommand]
    private async Task ImportFolderAsync()
    {
        if (await shell.PickFolderAsync("Choose a ROM folder") is { } folder)
        {
            await ImportAsync([folder]);
        }
    }

    [RelayCommand]
    private Task SyncOfficialAsync() => activity.RunAsync("Syncing 86Box ROMs", async (progress, ct) =>
    {
        var result = await services.RomSync.SyncAsync(progress: progress, ct: ct);
        return $"86Box ROM set {result.Tag} is {(result.AlreadyCurrent ? "already current" : "installed")}. {result.Warning}".TrimEnd();
    }, refreshAll);

    [RelayCommand]
    private Task CheckXtideAsync() => activity.RunAsync("Checking XTIDE Universal BIOS", async (_, ct) =>
        $"The latest XTIDE Universal BIOS is r{await services.Xtide.CheckAsync(ct)}.", refreshAll);

    [RelayCommand]
    private Task DownloadXtideAsync() => activity.RunAsync("Downloading XTIDE Universal BIOS", async (_, ct) =>
    {
        var folder = await services.Xtide.StageAsync(await services.Xtide.CheckAsync(ct), ct);
        return $"Saved to {folder}. Configure an image with XTIDECFG.COM, then import it here.";
    }, refreshAll);

    private static RomProfileItem ToItem(RomProfileReport report) => new(
        report.Profile.Name, report.Profile.Description, report.Summary, Badge.For(report.Status),
        [.. report.Files.Select(f => new RomFileItem(f.Path, Badge.For(f.Status), f.Detail))]);

    private static Badge ToBadge(RomImportOutcome outcome) => outcome switch
    {
        RomImportOutcome.Imported => new Badge("Imported", BadgeKind.Good),
        RomImportOutcome.AlreadyPresent => new Badge("Already present", BadgeKind.Good),
        RomImportOutcome.Unrecognized => new Badge("Not recognized", BadgeKind.Warn),
        RomImportOutcome.Conflict => new Badge("Kept existing", BadgeKind.Warn),
        _ => new Badge("Skipped", BadgeKind.Neutral),
    };
}
