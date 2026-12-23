using Authentix.Core;
using Authentix.Desktop.Services;

namespace Authentix.Desktop.ViewModels;

public sealed class MainWindowViewModel
{
    public MainWindowViewModel(AuthentixServices services, IShell shell)
    {
        Library = new LibraryViewModel(services, shell, Activity, RefreshAsync);
        Backends = new BackendsViewModel(services, shell, Activity, RefreshAsync);
        Roms = new RomsViewModel(services, shell, Activity, RefreshAsync);
    }

    public ActivityViewModel Activity { get; } = new();

    public LibraryViewModel Library { get; }

    public BackendsViewModel Backends { get; }

    public RomsViewModel Roms { get; }

    /// <summary>Installing an emulator or ROM can change every tab, so they refresh together.</summary>
    public async Task RefreshAsync()
    {
        try
        {
            await Task.WhenAll(Library.RefreshAsync(), Backends.RefreshAsync(), Roms.RefreshAsync());
        }
        catch (Exception e) when (e is Core.Common.AuthentixException or IOException or UnauthorizedAccessException)
        {
            Activity.Report(e.Message, isError: true);
        }
    }
}
