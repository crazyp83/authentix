using Authentix.Core;
using Authentix.Desktop.Services;
using Authentix.Desktop.ViewModels;
using Authentix.Desktop.Views;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Authentix.Desktop;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = new AuthentixServices();
            var window = new MainWindow();
            var viewModel = new MainWindowViewModel(services, new WindowShell(window));
            window.DataContext = viewModel;
            window.Opened += async (_, _) => await viewModel.RefreshAsync();
            desktop.MainWindow = window;
            desktop.Exit += (_, _) => services.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
