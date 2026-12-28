using System.Text;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NexusExplorer.App.Terminal;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;
using NexusExplorer.Infrastructure.Logging;

namespace NexusExplorer.App.ViewModels;

/// <summary>
/// ViewModel for the terminal panel. Manages session lifecycle, I/O buffering,
/// and working directory synchronization for the active tab.
/// </summary>
public partial class TerminalViewModel : ObservableObject
{
    private readonly ITerminalSessionService _terminalSessionService;
    private readonly ILogger _logger;
    private readonly Dictionary<string, RichTerminalBuffer> _tabBuffers = new();
    private RichTerminalBuffer _buffer = new();
    private TerminalControl? _control;

    /// <summary>
    /// Fired when the terminal's working directory changes (detected via OSC 9;9).
    /// The MainWindowViewModel hooks this to sync Explorer navigation.
    /// </summary>
    public event Action<string>? TerminalDirectoryChanged;

    /// <summary>
    /// Fired when the terminal is closed via the X button. The MainWindowViewModel
    /// hooks this to collapse the terminal panel back to Explorer-only layout.
    /// </summary>
    public event Action? TerminalCloseRequested;

    [ObservableProperty]
    private bool _isTerminalOpen;

    [ObservableProperty]
    private bool _isSessionActive;

    [ObservableProperty]
    private string _workingDirectory = string.Empty;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _shellName = "PowerShell";

    private TabItem? _currentTab;
    private ITerminalSession? _currentSession;

    // Tracks when the shell last produced output and whether it is sitting at the prompt (T-03).
    private DateTime _lastOutputTime = DateTime.MinValue;
    private bool _isAtPrompt;

    // Tab whose output is being written to its buffer right now (UI thread only).
    private TabItem? _writingTab;

    /// <summary>
    /// True if the shell appears to be busy (received output within the last 800ms).
    /// Used to skip directory sync when a process is actively running.
    /// </summary>
    public bool IsShellBusy => IsSessionActive && (DateTime.UtcNow - _lastOutputTime).TotalMilliseconds < 800;

    public TerminalViewModel(ITerminalSessionService terminalSessionService, ILogger? logger = null)
    {
        _terminalSessionService = terminalSessionService;
        _logger = logger ?? NexusLog.Create(nameof(TerminalViewModel));
    }

    public TerminalViewModel()
    {
        _terminalSessionService = null!;
        _logger = NexusLog.Create(nameof(TerminalViewModel));
    }

    /// <summary>
    /// Called by the View to attach the rendering control.
    /// </summary>
    public void AttachControl(TerminalControl control)
    {
        _control = control;
        _control.SetBuffer(_buffer);
        _control.SetTheme(TerminalTheme.LinuxDark);

        // If the control already has a known size, resize the buffer to match
        if (control.CellWidth > 0 && control.CellHeight > 0
            && control.Bounds.Width >= control.CellWidth * 10
            && control.Bounds.Height >= control.CellHeight * 2)
        {
            var cols = Terminal.TerminalSizeHelper.CalculateColumns(control.Bounds.Width, control.CellWidth);
            var rows = Terminal.TerminalSizeHelper.CalculateRows(control.Bounds.Height, control.CellHeight);
            _buffer.Resize(cols, rows);
        }

        // Wire CWD detection from terminal output
        WireBufferEvents(_buffer);
    }

    private void WireBufferEvents(RichTerminalBuffer buffer)
    {
        buffer.WorkingDirectoryChanged -= OnBufferWorkingDirectoryChanged;
        buffer.WorkingDirectoryChanged += OnBufferWorkingDirectoryChanged;
    }

    private void OnBufferWorkingDirectoryChanged(string path)
    {
        // A background tab changed directory: remember it, but do not navigate the active tab.
        if (_writingTab is not null && !ReferenceEquals(_writingTab, _currentTab))
        {
            _writingTab.TerminalWorkingDirectory = path;
            return;
        }

        _isAtPrompt = true;
        WorkingDirectory = path;
        if (_currentTab is not null)
            _currentTab.TerminalWorkingDirectory = path;
        TerminalDirectoryChanged?.Invoke(path);
    }

    /// <summary>
    /// Switches the terminal view to the given tab's state.
    /// </summary>
    public void SwitchToTab(TabItem tab)
    {
        DetachSession();
        // The flag belongs to the previous tab's shell; wait for this one to report its prompt.
        _isAtPrompt = false;
        _currentTab = tab;
        IsTerminalOpen = tab.IsTerminalOpen;

        if (tab.TerminalSession is not null && tab.TerminalSession.IsRunning)
        {
            _currentSession = tab.TerminalSession;
            IsSessionActive = true;
            WorkingDirectory = tab.TerminalWorkingDirectory ?? tab.CurrentPath;
            HasError = false;
            ErrorMessage = null;

            // Output is captured per session for its whole life (see CaptureOutput).
            _currentSession.ProcessExited -= OnProcessExited;
            _currentSession.ProcessExited += OnProcessExited;

            if (tab.TerminalError is not null)
            {
                HasError = true;
                ErrorMessage = tab.TerminalError;
            }
        }
        else
        {
            _currentSession = null;
            IsSessionActive = false;
            WorkingDirectory = tab.CurrentPath;
            HasError = tab.TerminalError is not null;
            ErrorMessage = tab.TerminalError;
        }

        // Preserve per-tab terminal buffer so switching tabs doesn't wipe output (M-22).
        if (!_tabBuffers.TryGetValue(tab.Id, out var tabBuffer))
        {
            tabBuffer = new RichTerminalBuffer(_buffer.Columns, _buffer.Rows);
            WireBufferEvents(tabBuffer);
            _tabBuffers[tab.Id] = tabBuffer;
        }
        var (columns, rows) = (_buffer.Columns, _buffer.Rows);
        _buffer = tabBuffer;
        // The panel may have been resized while this tab was in the background.
        if (tabBuffer.Columns != columns || tabBuffer.Rows != rows)
            _ = ResizeAsync(columns, rows);
        _control?.SetBuffer(_buffer);
        _control?.NotifyOutputChanged();
    }

    [RelayCommand]
    public async Task OpenTerminalAsync()
    {
        if (_currentTab is null) return;

        IsTerminalOpen = true;
        _currentTab.IsTerminalOpen = true;
        HasError = false;
        ErrorMessage = null;

        if (_currentTab.TerminalSession is not null && _currentTab.TerminalSession.IsRunning)
        {
            _currentSession = _currentTab.TerminalSession;
            _currentSession.ProcessExited -= OnProcessExited;
            _currentSession.ProcessExited += OnProcessExited;
            IsSessionActive = true;
            return;
        }

        await CreateSessionAsync(_currentTab.CurrentPath);
    }

    /// <summary>
    /// Opens the terminal at a specific path. If a session is already active,
    /// syncs the working directory. Otherwise creates a new session at that path.
    /// </summary>
    public async Task OpenTerminalAtPathAsync(string path)
    {
        if (_currentTab is null) return;

        IsTerminalOpen = true;
        _currentTab.IsTerminalOpen = true;
        HasError = false;
        ErrorMessage = null;

        if (_currentTab.TerminalSession is not null && _currentTab.TerminalSession.IsRunning)
        {
            // Session already exists — just sync the working directory
            _currentSession = _currentTab.TerminalSession;
            _currentSession.ProcessExited -= OnProcessExited;
            _currentSession.ProcessExited += OnProcessExited;
            IsSessionActive = true;
            await SyncWorkingDirectoryAsync(path);
            return;
        }

        await CreateSessionAsync(path);
    }

    [RelayCommand]
    public void CloseTerminal()
    {
        IsTerminalOpen = false;
        if (_currentTab is not null)
            _currentTab.IsTerminalOpen = false;
    }

    [RelayCommand]
    public async Task TerminateTerminalAsync()
    {
        if (_currentSession is not null)
        {
            DetachSession();
            await _currentSession.CloseAsync();
            _currentSession.Dispose();
            _currentSession = null;
        }

        if (_currentTab is not null)
        {
            _currentTab.TerminalSession = null;
            _currentTab.IsTerminalOpen = false;
            _currentTab.TerminalWorkingDirectory = null;
        }

        IsTerminalOpen = false;
        IsSessionActive = false;
        // Keep the buffer visible — just append a separator so the user can see what ran
        _buffer.Write("\r\n\x1b[90m─── Terminal closed. Open a new terminal with the + button. ───\x1b[0m\r\n");
        _control?.NotifyOutputChanged();

        // Ask the host window to collapse the terminal panel.
        TerminalCloseRequested?.Invoke();
    }

    [RelayCommand]
    public async Task NewTerminalAsync()
    {
        if (_currentTab is null) return;

        if (_currentSession is not null)
        {
            DetachSession();
            await _currentSession.CloseAsync();
            _currentSession.Dispose();
            _currentSession = null;
            if (_currentTab.TerminalSession is not null)
                _currentTab.TerminalSession = null;
        }

        _buffer.Clear();
        _control?.NotifyOutputChanged();
        await CreateSessionAsync(_currentTab.CurrentPath);
    }

    [RelayCommand]
    public void ClearOutput()
    {
        _buffer.Clear();
        _control?.NotifyOutputChanged();
    }

    public async Task SendInputAsync(string text)
    {
        if (_currentSession is null || !_currentSession.IsRunning) return;
        // Any typed text means the prompt line is no longer empty: never append a command to it.
        if (text.Length > 0)
            _isAtPrompt = false;
        try { await _currentSession.WriteInputAsync(text); }
        catch (Exception ex) { HasError = true; ErrorMessage = Resources.Strings.Format(nameof(Resources.Strings.TerminalInputFailedFormat), ex.Message); }
    }

    public async Task SendKeyAsync(byte[] data)
    {
        if (_currentSession is null || !_currentSession.IsRunning) return;
        if (data.Length > 0)
            _isAtPrompt = false;
        try { await _currentSession.WriteInputAsync(data.AsMemory()); }
        catch (Exception ex) { HasError = true; ErrorMessage = Resources.Strings.Format(nameof(Resources.Strings.TerminalInputFailedFormat), ex.Message); }
    }

    public async Task SyncWorkingDirectoryAsync(string path)
    {
        if (_currentSession is null || !_currentSession.IsRunning || !_isAtPrompt || IsShellBusy) return;
        if (string.Equals(WorkingDirectory, path, StringComparison.OrdinalIgnoreCase)) return;

        var escapedPath = System.Text.RegularExpressions.Regex.Replace(path, "['\u2018\u2019\u201A\u201B]", "$0$0");
        var command = $"Set-Location -LiteralPath '{escapedPath}'\r";

        try
        {
            await _currentSession.WriteInputAsync(command);
            WorkingDirectory = path;
            if (_currentTab is not null)
                _currentTab.TerminalWorkingDirectory = path;
        }
        catch (Exception ex) { HasError = true; ErrorMessage = Resources.Strings.Format(nameof(Resources.Strings.TerminalSyncFailedFormat), ex.Message); }
    }

    public async Task ResizeAsync(int columns, int rows)
    {
        if (columns < 10 || rows < 2)
            return;

        _buffer.Resize(columns, rows);
        if (_currentSession is null || !_currentSession.IsRunning) return;
        try { await _currentSession.ResizeAsync(columns, rows); } catch { }
    }

    public void DisposeTabTerminal(TabItem tab)
    {
        if (tab.TerminalSession is not null)
        {
            if (_currentSession == tab.TerminalSession)
                DetachSession();
            tab.TerminalSession.Dispose();
            tab.TerminalSession = null;
        }
        _tabBuffers.Remove(tab.Id);
    }

    private async Task CreateSessionAsync(string workingDirectory)
    {
        if (string.IsNullOrWhiteSpace(workingDirectory) || !Directory.Exists(workingDirectory))
            workingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        if (!Directory.Exists(workingDirectory))
        {
            _logger.LogWarning("Terminal requested in non-existent directory {WorkingDirectory}", workingDirectory);
        }

        if (!_terminalSessionService.IsSupported)
        {
            _logger.LogWarning("Terminal requested on unsupported platform.");
            HasError = true;
            ErrorMessage = Resources.Strings.TerminalUnsupportedPlatform;
            if (_currentTab is not null) _currentTab.TerminalError = ErrorMessage;
            return;
        }

        var shellPath = _terminalSessionService.GetDefaultShellPath();
        if (shellPath is null)
        {
            _logger.LogWarning("No supported shell found for terminal session.");
            HasError = true;
            ErrorMessage = Resources.Strings.TerminalNoSupportedShell;
            if (_currentTab is not null) _currentTab.TerminalError = ErrorMessage;
            return;
        }

        var shellFileName = Path.GetFileNameWithoutExtension(shellPath).ToLowerInvariant();
        ShellName = shellFileName switch
        {
            "pwsh" => "PowerShell 7",
            "powershell" => "Windows PowerShell",
            _ => shellFileName
        };

        // The user may switch tabs while the shell starts: keep working on the tab that asked.
        var tab = _currentTab;
        var buffer = _buffer;
        if (tab is not null)
            _tabBuffers[tab.Id] = buffer;

        try
        {
            var options = new TerminalSessionOptions
            {
                WorkingDirectory = workingDirectory,
                ShellPath = shellPath,
                Columns = buffer.Columns,
                Rows = buffer.Rows
            };

            _logger.LogInformation(
                "Starting terminal session: Shell={ShellPath}, Cwd={WorkingDirectory}, Size={Columns}x{Rows}",
                options.ShellPath,
                options.WorkingDirectory,
                options.Columns,
                options.Rows);

            var session = await _terminalSessionService.CreateSessionAsync(options);
            _logger.LogInformation(
                "Terminal session started: Id={SessionId}, Pid={ProcessId}",
                session.Id,
                session.ProcessId);
            if (tab is not null)
            {
                tab.TerminalSession = session;
                tab.TerminalWorkingDirectory = workingDirectory;
                tab.TerminalError = null;
            }
            CaptureOutput(session, tab, buffer);

            if (!ReferenceEquals(tab, _currentTab))
                return;

            _currentSession = session;
            _currentSession.ProcessExited += OnProcessExited;
            WorkingDirectory = workingDirectory;
            IsSessionActive = true;
            HasError = false;
            ErrorMessage = null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to start terminal session in {WorkingDirectory}", workingDirectory);
            var message = $"Failed to start terminal: {ex.Message}";
            if (tab is not null) tab.TerminalError = message;
            if (!ReferenceEquals(tab, _currentTab)) return;
            HasError = true;
            ErrorMessage = message;
            IsSessionActive = false;
        }
    }

    /// <summary>
    /// Writes everything a session prints to the buffer of its own tab, also while that tab is in
    /// the background. Otherwise the output of a long command is lost when the user switches tabs.
    /// </summary>
    private void CaptureOutput(ITerminalSession session, TabItem? tab, RichTerminalBuffer buffer)
    {
        // One decoder per session: a multi-byte character can be split between two reads.
        var decoder = Encoding.UTF8.GetDecoder();
        var firstOutputLogged = false;

        session.OutputReceived += (_, data) =>
        {
            if (!firstOutputLogged)
            {
                firstOutputLogged = true;
                _logger.LogInformation(
                    "Terminal session received first output: Id={SessionId}, Bytes={ByteCount}",
                    session.Id,
                    data.Length);
            }

            if (ReferenceEquals(session, _currentSession))
                _lastOutputTime = DateTime.UtcNow;

            var span = data.Span;
            var chars = new char[Encoding.UTF8.GetMaxCharCount(span.Length)];
            var count = decoder.GetChars(span, chars, flush: false);
            var text = new string(chars, 0, count);

            Dispatcher.UIThread.Post(() =>
            {
                // The session was closed or replaced: drop what it still had pending.
                if (tab is not null && !ReferenceEquals(tab.TerminalSession, session))
                    return;

                _writingTab = tab;
                try { buffer.Write(text); }
                finally { _writingTab = null; }

                if (ReferenceEquals(buffer, _buffer))
                    _control?.NotifyOutputChanged();
            });
        };
    }

    private void OnProcessExited(object? sender, int exitCode)
    {
        var pid = (sender as ITerminalSession)?.ProcessId;
        _logger.LogInformation("Terminal session exited: Pid={ProcessId}, ExitCode={ExitCode}", pid, exitCode);
        Dispatcher.UIThread.Post(() =>
        {
            IsSessionActive = false;
            _buffer.Write($"\r\n[Process exited with code {exitCode}]\r\n");
            _control?.NotifyOutputChanged();
        });
    }

    private void DetachSession()
    {
        if (_currentSession is not null)
        {
            _currentSession.ProcessExited -= OnProcessExited;
        }
    }
}
