using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusExplorer.Core.Abstractions;

namespace NexusExplorer.App.ViewModels;

/// <summary>
/// Manages the single transient bottom-center toast notification (with optional Undo action).
/// </summary>
public sealed partial class ToastViewModel : ObservableObject
{
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromSeconds(6);
    public static readonly TimeSpan UndoDuration = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(100);

    private readonly Func<Guid, Task<UndoResult>> _undoByIdAsync;
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;

    private CancellationTokenSource? _timerCts;
    private bool _isPointerOver;
    private bool _isFocusWithin;
    private TimeSpan _targetDuration;

    [ObservableProperty]
    private bool _isVisible;

    [ObservableProperty]
    private string _message = string.Empty;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    private bool _canUndo;

    [ObservableProperty]
    private Guid? _operationId;

    [ObservableProperty]
    private bool _isPaused;

    public ToastViewModel(
        Func<Guid, Task<UndoResult>> undoByIdAsync,
        Func<TimeSpan, CancellationToken, Task>? delayAsync = null)
    {
        _undoByIdAsync = undoByIdAsync ?? throw new ArgumentNullException(nameof(undoByIdAsync));
        _delayAsync = delayAsync ?? ((d, ct) => Task.Delay(d, ct));
    }

    public void Show(string message, Guid? operationId = null, bool isError = false)
    {
        CancelTimer();

        Message = message;
        IsError = isError;
        OperationId = isError ? null : operationId;
        CanUndo = !isError && operationId.HasValue;
        IsVisible = true;

        if (!isError)
        {
            _targetDuration = CanUndo ? UndoDuration : DefaultDuration;
            StartAutoDismissTimer();
        }
    }

    public void AttachUndo(Guid operationId)
    {
        if (!IsVisible || IsError || OperationId.HasValue)
            return;

        OperationId = operationId;
        CanUndo = true;
        _targetDuration = UndoDuration;
    }

    public void ClearUndo()
    {
        OperationId = null;
        CanUndo = false;
    }

    public void SetPointerOver(bool isOver)
    {
        _isPointerOver = isOver;
        IsPaused = _isPointerOver || _isFocusWithin;
    }

    public void SetFocusWithin(bool hasFocus)
    {
        _isFocusWithin = hasFocus;
        IsPaused = _isPointerOver || _isFocusWithin;
    }

    [RelayCommand]
    private async Task UndoAsync()
    {
        if (!CanUndo || OperationId is not { } opId)
            return;

        CancelTimer();
        ClearUndo();

        var result = await _undoByIdAsync(opId);
        if (!result.Success || !string.IsNullOrWhiteSpace(result.Error))
        {
            Show(result.Error ?? Resources.Strings.ErrorGeneric, isError: true);
            return;
        }

        Dismiss();
    }

    [RelayCommand]
    public void Dismiss()
    {
        CancelTimer();
        IsVisible = false;
        ClearUndo();
        IsError = false;
        _isPointerOver = false;
        _isFocusWithin = false;
        IsPaused = false;
    }

    private void StartAutoDismissTimer()
    {
        var cts = new CancellationTokenSource();
        _timerCts = cts;
        _ = RunAutoDismissAsync(cts.Token);
    }

    private async Task RunAutoDismissAsync(CancellationToken ct)
    {
        var elapsed = TimeSpan.Zero;
        try
        {
            while (elapsed < _targetDuration)
            {
                await _delayAsync(TickInterval, ct);
                if (ct.IsCancellationRequested)
                    return;

                if (!IsPaused)
                    elapsed += TickInterval;
            }

            if (!ct.IsCancellationRequested)
                Dismiss();
        }
        catch (OperationCanceledException)
        {
            // Replaced or dismissed.
        }
    }

    private void CancelTimer()
    {
        var cts = Interlocked.Exchange(ref _timerCts, null);
        if (cts is not null)
        {
            cts.Cancel();
            cts.Dispose();
        }
    }
}
