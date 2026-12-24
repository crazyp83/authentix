using Authentix.Core;
using Authentix.Core.Backends;
using Authentix.Core.Library;
using Authentix.Desktop.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Authentix.Desktop.ViewModels;

public sealed record BackendItem(
    BackendDescriptor Backend, string Platforms, Badge Status, bool CanInstall, bool IsInstalled, BackendsViewModel Owner)
{
    public string InstallLabel => IsInstalled ? "Update" : "Install";
}

public sealed partial class BackendsViewModel(
    AuthentixServices services, IShell shell, ActivityViewModel activity, Func<Task> refreshAll) : ObservableObject
{
    [ObservableProperty]
    private IReadOnlyList<BackendItem> _items = [];

    public ActivityViewModel Activity => activity;

    public string HostSummary { get; } = $"{(services.Host.IsWindows ? "Windows" : "Linux")} "
        + $"{(services.Host.Rid.EndsWith("arm64", StringComparison.Ordinal) ? "ARM64" : "x64")} ({services.Host.Rid})";

    public async Task RefreshAsync() => Items = await Task.Run(() =>
        (IReadOnlyList<BackendItem>)[.. BackendCatalog.All.Select(backend =>
        {
            var installed = services.Emulators.GetInstalled(backend.Id);
            var supported = backend.Supports(services.Host);
            var status = installed is not null ? new Badge($"Installed {installed.Version}", BadgeKind.Good)
                : supported ? new Badge("Not installed", BadgeKind.Neutral)
                : backend.IsInstallable ? new Badge($"No {services.Host.Rid} build", BadgeKind.Neutral)
                : new Badge("Manual install", BadgeKind.Neutral);
            return new BackendItem(
                backend,
                string.Join(", ", backend.Platforms.Select(p => p.DisplayName())),
                status,
                supported,
                installed is not null,
                this);
        })]);

    [RelayCommand]
    private Task InstallAsync(BackendItem item)
    {
        var before = services.Emulators.GetInstalled(item.Backend.Id);
        return activity.RunAsync($"Installing {item.Backend.Name}", async (progress, ct) =>
        {
            var installed = await services.Emulators.InstallAsync(item.Backend.Id, progress: progress, ct: ct);
            return installed == before
                ? $"{item.Backend.Name} {installed.Version} is already the latest version."
                : $"{item.Backend.Name} {installed.Version} is installed.";
        }, refreshAll);
    }

    [RelayCommand]
    private Task OpenHomepageAsync(BackendItem item) => shell.OpenAsync(new Uri(item.Backend.Homepage));
}
