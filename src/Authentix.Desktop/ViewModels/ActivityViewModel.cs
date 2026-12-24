using Authentix.Core.Common;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Authentix.Desktop.ViewModels;

/// <summary>Runs one long operation at a time and shows its progress and outcome in the status bar.</summary>
public sealed partial class ActivityViewModel : ObservableObject
{
    private CancellationTokenSource? _cancellation;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _message = "Ready";

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIndeterminate))]
    private double? _fraction;

    public bool IsIdle => !IsBusy;

    public bool IsIndeterminate => Fraction is null;

    /// <param name="work">Runs off the UI thread and returns the message to show when it succeeds.</param>
    /// <param name="completed">Runs on the UI thread after the operation, whether or not it succeeded.</param>
    public async Task RunAsync(
        string name,
        Func<IProgress<OperationProgress>, CancellationToken, Task<string>> work,
        Func<Task>? completed = null)
    {
        if (IsBusy)
        {
            return;
        }

        using var cancellation = _cancellation = new CancellationTokenSource();
        IsBusy = true;
        IsError = false;
        Fraction = null;
        Message = name;
        // Late reports are dropped so they cannot overwrite the final message.
        var progress = new Progress<OperationProgress>(p =>
        {
            if (ReferenceEquals(_cancellation, cancellation))
            {
                Message = $"{name}: {p.Stage}";
                Fraction = p.Fraction;
            }
        });

        string result;
        var failed = false;
        try
        {
            result = await Task.Run(() => work(progress, cancellation.Token));
        }
        catch (OperationCanceledException)
        {
            result = $"{name}: canceled";
        }
        catch (Exception e) when (e is AuthentixException or IOException or UnauthorizedAccessException)
        {
            result = e is BackendNotInstalledException ? $"{e.Message} Install it from the Backends tab." : e.Message;
            failed = true;
        }

        _cancellation = null;
        if (completed is not null)
        {
            await completed();
        }

        IsBusy = false;
        Report(result, failed);
    }

    public void Report(string message, bool isError = false)
    {
        Message = message;
        IsError = isError;
    }

    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Cancel() => _cancellation?.Cancel();
}
