using System.Text.RegularExpressions;

namespace NexusExplorer.App.Terminal;

/// <summary>
/// A fixed-grid terminal buffer that preserves ANSI color/style attributes per cell.
/// Models a real VT100 terminal screen with scrollback.
/// </summary>
public sealed partial class RichTerminalBuffer
{
    private int _cols;
    private int _rows;
    private TerminalCell[][] _screen;
    private readonly TerminalCell[]?[] _scrollbackRing = new TerminalCell[MaxScrollback][];
    private int _scrollbackHead;
    private int _scrollbackCount;
    private const int MaxScrollback = 5000;

    private bool _isAlternateScreen;
    private TerminalCell[][]? _savedMainScreen;
    private int _savedMainCursorRow;
    private int _savedMainCursorCol;
    private int _savedMainFg = -1;
    private int _savedMainBg = -1;
    private CellAttributes _savedMainAttrs;

    private int _cursorRow;
    private int _cursorCol;
    private int _savedRow;
    private int _savedCol;

    // Current SGR state applied to new characters.
    private int _currentFg = -1; // default
    private int _currentBg = -1; // default
    private CellAttributes _currentAttrs = CellAttributes.None;

    public int Columns => _cols;
    public int Rows => _rows;
    public int CursorRow => _cursorRow;
    public int CursorCol => _cursorCol;
    public int ScrollbackCount => _scrollbackCount;
    /// <summary>Lines ever pushed to the scrollback; keeps growing once the ring is full.</summary>
    public long TotalScrolledLines { get; private set; }
    public bool IsAlternateScreen => _isAlternateScreen;
    public bool IsDirty { get; private set; } = true;

    [GeneratedRegex(@"\x1b\[([0-9;?]*)([A-Za-z@])")]
    private static partial Regex CsiRegex();

    [GeneratedRegex(@"\x1b\][^\x07\x1b]*(?:\x07|\x1b\\)")]
    private static partial Regex OscRegex();

    public RichTerminalBuffer(int columns = 120, int rows = 30)
    {
        _cols = Math.Max(1, columns);
        _rows = Math.Max(1, rows);
        _screen = CreateScreen(_rows, _cols);
    }

    public void MarkClean() => IsDirty = false;

    public TerminalCell[] GetScreenRow(int row)
    {
        if (row >= 0 && row < _rows)
            return _screen[row];
        return CreateRow(_cols);
    }

    public TerminalCell[] GetScrollbackRow(int index)
    {
        if (index >= 0 && index < _scrollbackCount)
        {
            var start = (_scrollbackHead - _scrollbackCount + MaxScrollback) % MaxScrollback;
            var ringIndex = (start + index) % MaxScrollback;
            return _scrollbackRing[ringIndex] ?? CreateRow(_cols);
        }
        return CreateRow(_cols);
    }

    public void Resize(int columns, int rows)
    {
        columns = Math.Max(1, columns);
        rows = Math.Max(1, rows);
        if (columns == _cols && rows == _rows) return;

        var newScreen = CreateScreen(rows, columns);
        for (var r = 0; r < Math.Min(rows, _rows); r++)
            for (var c = 0; c < Math.Min(columns, _cols); c++)
                newScreen[r][c] = _screen[r][c];

        if (_savedMainScreen is not null)
        {
            var newSaved = CreateScreen(rows, columns);
            for (var r = 0; r < Math.Min(rows, _savedMainScreen.Length); r++)
                for (var c = 0; c < Math.Min(columns, _savedMainScreen[r].Length); c++)
                    newSaved[r][c] = _savedMainScreen[r][c];
            _savedMainScreen = newSaved;
        }

        _screen = newScreen;
        _cols = columns;
        _rows = rows;
        _cursorRow = Math.Clamp(_cursorRow, 0, _rows - 1);
        _cursorCol = Math.Clamp(_cursorCol, 0, _cols - 1);
        IsDirty = true;
    }

    public void Clear()
    {
        Array.Clear(_scrollbackRing);
        _scrollbackHead = 0;
        _scrollbackCount = 0;
        _isAlternateScreen = false;
        _savedMainScreen = null;
        _screen = CreateScreen(_rows, _cols);
        _cursorRow = 0;
        _cursorCol = 0;
        _currentFg = -1;
        _currentBg = -1;
        _currentAttrs = CellAttributes.None;
        IsDirty = true;
    }

    /// <summary>
    /// Fired when an OSC 9;9 sequence reports a new working directory.
    /// </summary>
    public event Action<string>? WorkingDirectoryChanged;

    [GeneratedRegex(@"\x1b\]9;9;([^\x07\x1b]*?)(?:\x07|\x1b\\)")]
    private static partial Regex OscCwdRegex();

    private enum ParserState { Ground, Escape, Csi, Osc, OscEscape, Charset }

    private ParserState _parserState = ParserState.Ground;
    private readonly System.Text.StringBuilder _csiParams = new();
    private readonly System.Text.StringBuilder _oscData = new();

    public void Write(string rawText)
    {
        foreach (var ch in rawText)
        {
            switch (_parserState)
            {
                case ParserState.Ground:
                    if (ch == '\x1b')
                    {
                        _parserState = ParserState.Escape;
                    }
                    else
                    {
                        switch (ch)
                        {
                            case '\r': _cursorCol = 0; break;
                            case '\n': LineFeed(); break;
                            case '\b': if (_cursorCol > 0) _cursorCol--; break;
                            case '\t':
                                var next = ((_cursorCol / 8) + 1) * 8;
                                _cursorCol = Math.Min(next, _cols - 1);
                                break;
                            case '\x07': case '\0': break;
                            default:
                                if (ch >= ' ') PutChar(ch);
                                break;
                        }
                    }
                    break;

                case ParserState.Escape:
                    switch (ch)
                    {
                        case '[':
                            _csiParams.Clear();
                            _parserState = ParserState.Csi;
                            break;
                        case ']':
                            _oscData.Clear();
                            _parserState = ParserState.Osc;
                            break;
                        case '(':
                        case ')':
                        case '*':
                        case '+':
                            _parserState = ParserState.Charset;
                            break;
                        case '7':
                            _savedRow = _cursorRow;
                            _savedCol = _cursorCol;
                            _parserState = ParserState.Ground;
                            break;
                        case '8':
                            _cursorRow = _savedRow;
                            _cursorCol = _savedCol;
                            _parserState = ParserState.Ground;
                            break;
                        case 'M':
                            ReverseIndex();
                            _parserState = ParserState.Ground;
                            break;
                        default:
                            _parserState = ParserState.Ground;
                            break;
                    }
                    break;

                case ParserState.Charset:
                    _parserState = ParserState.Ground;
                    break;

                case ParserState.Csi:
                    if (ch >= '@' && ch <= '~')
                    {
                        // Sequences with intermediate bytes (e.g. ESC[!p) are not supported: ignore them (V-05).
                        if (!_csiParams.ToString().Any(c => c < '0'))
                            ProcessCsi(_csiParams.ToString(), ch);
                        _parserState = ParserState.Ground;
                    }
                    else if (ch == '\x1b')
                    {
                        _parserState = ParserState.Escape;
                    }
                    else if (ch is >= ' ' and <= '?')
                    {
                        _csiParams.Append(ch);
                    }
                    else
                    {
                        _parserState = ParserState.Ground;
                    }
                    break;

                case ParserState.Osc:
                    if (ch == '\x07')
                    {
                        HandleOsc(_oscData.ToString());
                        _parserState = ParserState.Ground;
                    }
                    else if (ch == '\x1b')
                    {
                        _parserState = ParserState.OscEscape;
                    }
                    else
                    {
                        _oscData.Append(ch);
                    }
                    break;

                case ParserState.OscEscape:
                    if (ch == '\\')
                    {
                        HandleOsc(_oscData.ToString());
                        _parserState = ParserState.Ground;
                    }
                    else if (ch == '\x1b')
                    {
                        _parserState = ParserState.Escape;
                    }
                    else
                    {
                        _parserState = ParserState.Ground;
                    }
                    break;
            }
        }

        IsDirty = true;
    }

    private void HandleOsc(string osc)
    {
        if (osc.StartsWith("9;9;", StringComparison.Ordinal))
        {
            var path = osc[4..];
            if (!string.IsNullOrEmpty(path))
                WorkingDirectoryChanged?.Invoke(path);
        }
    }

    /// <summary>
    /// Gets plain text content for a row range (for copy/selection).
    /// </summary>
    public string GetPlainText(int startRow, int startCol, int endRow, int endCol, bool isScrollback, int scrollOffset)
    {
        var sb = new System.Text.StringBuilder();
        var lineSb = new System.Text.StringBuilder();

        for (var absRow = startRow + scrollOffset; absRow <= endRow + scrollOffset; absRow++)
        {
            TerminalCell[] row;
            if (absRow < _scrollbackCount)
                row = GetScrollbackRow(absRow);
            else
            {
                var screenRow = absRow - _scrollbackCount;
                if (screenRow < 0 || screenRow >= _rows) continue;
                row = _screen[screenRow];
            }

            var fromCol = (absRow == startRow + scrollOffset) ? Math.Max(0, startCol) : 0;
            var toCol = (absRow == endRow + scrollOffset) ? endCol : row.Length - 1;
            toCol = Math.Min(toCol, row.Length - 1);

            lineSb.Clear();
            for (var c = fromCol; c <= toCol; c++)
                lineSb.Append(row[c].Character == '\0' ? ' ' : row[c].Character);

            sb.Append(lineSb.ToString().TrimEnd());
            if (absRow < endRow + scrollOffset)
                sb.AppendLine();
        }

        return sb.ToString();
    }

    private void PutChar(char c)
    {
        if (_cursorCol >= _cols)
        {
            _cursorCol = 0;
            LineFeed();
        }

        _screen[_cursorRow][_cursorCol] = new TerminalCell
        {
            Character = c,
            ForegroundIndex = _currentFg,
            BackgroundIndex = _currentBg,
            Attributes = _currentAttrs
        };
        _cursorCol++;
    }

    private void LineFeed()
    {
        if (_cursorRow < _rows - 1)
            _cursorRow++;
        else
            ScrollUp();
    }

    private void ReverseIndex()
    {
        if (_cursorRow > 0) _cursorRow--;
    }

    private void ScrollUp()
    {
        if (!_isAlternateScreen)
        {
            _scrollbackRing[_scrollbackHead] = _screen[0];
            _scrollbackHead = (_scrollbackHead + 1) % MaxScrollback;
            if (_scrollbackCount < MaxScrollback)
                _scrollbackCount++;
            TotalScrolledLines++;
        }

        for (var r = 0; r < _rows - 1; r++)
            _screen[r] = _screen[r + 1];
        _screen[_rows - 1] = CreateRow(_cols);
    }

    private void EnterAlternateScreen()
    {
        if (_isAlternateScreen) return;
        _savedMainScreen = _screen;
        _savedMainCursorRow = _cursorRow;
        _savedMainCursorCol = _cursorCol;
        _savedMainFg = _currentFg;
        _savedMainBg = _currentBg;
        _savedMainAttrs = _currentAttrs;

        _isAlternateScreen = true;
        _screen = CreateScreen(_rows, _cols);
        _cursorRow = 0;
        _cursorCol = 0;
    }

    private void ExitAlternateScreen()
    {
        if (!_isAlternateScreen || _savedMainScreen is null) return;
        _screen = _savedMainScreen;
        _savedMainScreen = null;
        _isAlternateScreen = false;
        _cursorRow = Math.Clamp(_savedMainCursorRow, 0, _rows - 1);
        _cursorCol = Math.Clamp(_savedMainCursorCol, 0, _cols - 1);
        _currentFg = _savedMainFg;
        _currentBg = _savedMainBg;
        _currentAttrs = _savedMainAttrs;
    }

    private void ProcessCsi(string parameters, char command)
    {
        var isPrivate = parameters.StartsWith('?');
        var args = ParseArgs(parameters);

        if (isPrivate && (command is 'h' or 'l'))
        {
            foreach (var arg in args)
            {
                if (arg == 1049)
                {
                    if (command == 'h') EnterAlternateScreen();
                    else ExitAlternateScreen();
                }
            }
            return;
        }

        switch (command)
        {
            case 'A': _cursorRow = Math.Max(0, _cursorRow - GetArg(args, 0, 1)); break;
            case 'B': _cursorRow = Math.Min(_rows - 1, _cursorRow + GetArg(args, 0, 1)); break;
            case 'C': _cursorCol = Math.Min(_cols - 1, _cursorCol + GetArg(args, 0, 1)); break;
            case 'D': _cursorCol = Math.Max(0, _cursorCol - GetArg(args, 0, 1)); break;
            case 'E': _cursorRow = Math.Min(_rows - 1, _cursorRow + GetArg(args, 0, 1)); _cursorCol = 0; break;
            case 'F': _cursorRow = Math.Max(0, _cursorRow - GetArg(args, 0, 1)); _cursorCol = 0; break;
            case 'G': _cursorCol = Math.Clamp(GetArg(args, 0, 1) - 1, 0, _cols - 1); break;
            case 'H': case 'f':
                _cursorRow = Math.Clamp(GetArg(args, 0, 1) - 1, 0, _rows - 1);
                _cursorCol = Math.Clamp(GetArg(args, 1, 1) - 1, 0, _cols - 1);
                break;
            case 'd': _cursorRow = Math.Clamp(GetArg(args, 0, 1) - 1, 0, _rows - 1); break;
            case 'J': EraseInDisplay(GetArg(args, 0, 0)); break;
            case 'K': EraseInLine(GetArg(args, 0, 0)); break;
            case 'P': DeleteChars(GetArg(args, 0, 1)); break;
            case '@': InsertChars(GetArg(args, 0, 1)); break;
            case 'X': EraseChars(GetArg(args, 0, 1)); break;
            case 'm': ProcessSgr(args); break;
            case 's': _savedRow = _cursorRow; _savedCol = _cursorCol; break;
            case 'u': _cursorRow = _savedRow; _cursorCol = _savedCol; break;
            case 'h': case 'l': case 'r': case 'n': case 'c': case 't': break;
        }
    }

    private void ProcessSgr(int[] args)
    {
        if (args.Length == 0)
        {
            ResetSgr();
            return;
        }

        for (var i = 0; i < args.Length; i++)
        {
            var code = args[i];
            switch (code)
            {
                case 0: ResetSgr(); break;
                case 1: _currentAttrs |= CellAttributes.Bold; break;
                case 2: _currentAttrs |= CellAttributes.Dim; break;
                case 3: _currentAttrs |= CellAttributes.Italic; break;
                case 4: _currentAttrs |= CellAttributes.Underline; break;
                case 7: _currentAttrs |= CellAttributes.Inverse; break;
                case 22: _currentAttrs &= ~(CellAttributes.Bold | CellAttributes.Dim); break;
                case 23: _currentAttrs &= ~CellAttributes.Italic; break;
                case 24: _currentAttrs &= ~CellAttributes.Underline; break;
                case 27: _currentAttrs &= ~CellAttributes.Inverse; break;
                case >= 30 and <= 37: _currentFg = code - 30; break;
                case 38:
                    if (i + 1 < args.Length && args[i + 1] == 5 && i + 2 < args.Length)
                    {
                        _currentFg = Math.Clamp(args[i + 2], 0, 255);
                        i += 2;
                    }
                    else if (i + 1 < args.Length && args[i + 1] == 2 && i + 4 < args.Length)
                    {
                        var r = Math.Clamp(args[i + 2], 0, 255);
                        var g = Math.Clamp(args[i + 3], 0, 255);
                        var b = Math.Clamp(args[i + 4], 0, 255);
                        _currentFg = 0x1000000 | (r << 16) | (g << 8) | b;
                        i += 4;
                    }
                    break;
                case 39: _currentFg = -1; break;
                case >= 40 and <= 47: _currentBg = code - 40; break;
                case 48:
                    if (i + 1 < args.Length && args[i + 1] == 5 && i + 2 < args.Length)
                    {
                        _currentBg = Math.Clamp(args[i + 2], 0, 255);
                        i += 2;
                    }
                    else if (i + 1 < args.Length && args[i + 1] == 2 && i + 4 < args.Length)
                    {
                        var r = Math.Clamp(args[i + 2], 0, 255);
                        var g = Math.Clamp(args[i + 3], 0, 255);
                        var b = Math.Clamp(args[i + 4], 0, 255);
                        _currentBg = 0x1000000 | (r << 16) | (g << 8) | b;
                        i += 4;
                    }
                    break;
                case 49: _currentBg = -1; break;
                case >= 90 and <= 97: _currentFg = code - 90 + 8; break;
                case >= 100 and <= 107: _currentBg = code - 100 + 8; break;
            }
        }
    }

    private void ResetSgr()
    {
        _currentFg = -1;
        _currentBg = -1;
        _currentAttrs = CellAttributes.None;
    }

    private void EraseInDisplay(int mode)
    {
        switch (mode)
        {
            case 0:
                EraseInLine(0);
                for (var r = _cursorRow + 1; r < _rows; r++) ClearRow(r);
                break;
            case 1:
                for (var r = 0; r < _cursorRow; r++) ClearRow(r);
                EraseInLine(1);
                break;
            case 2: case 3:
                for (var r = 0; r < _rows; r++) ClearRow(r);
                if (mode == 3)
                {
                    // ESC[3J (sent by cls / Clear-Host) also erases the saved lines.
                    Array.Clear(_scrollbackRing);
                    _scrollbackHead = 0;
                    _scrollbackCount = 0;
                }
                break;
        }
    }

    private void EraseInLine(int mode)
    {
        var row = _screen[_cursorRow];
        switch (mode)
        {
            case 0: for (var c = _cursorCol; c < _cols; c++) row[c] = TerminalCell.Empty; break;
            case 1: for (var c = 0; c <= _cursorCol && c < _cols; c++) row[c] = TerminalCell.Empty; break;
            case 2: for (var c = 0; c < _cols; c++) row[c] = TerminalCell.Empty; break;
        }
    }

    private void DeleteChars(int count)
    {
        var row = _screen[_cursorRow];
        count = Math.Min(count, _cols - _cursorCol);
        for (var c = _cursorCol; c < _cols; c++)
            row[c] = (c + count < _cols) ? row[c + count] : TerminalCell.Empty;
    }

    private void InsertChars(int count)
    {
        var row = _screen[_cursorRow];
        count = Math.Min(count, _cols - _cursorCol);
        for (var c = _cols - 1; c >= _cursorCol + count; c--)
            row[c] = row[c - count];
        for (var c = _cursorCol; c < _cursorCol + count && c < _cols; c++)
            row[c] = TerminalCell.Empty;
    }

    private void EraseChars(int count)
    {
        var row = _screen[_cursorRow];
        for (var c = _cursorCol; c < Math.Min(_cursorCol + count, _cols); c++)
            row[c] = TerminalCell.Empty;
    }

    private void ClearRow(int r)
    {
        for (var c = 0; c < _cols; c++)
            _screen[r][c] = TerminalCell.Empty;
    }

    private static TerminalCell[][] CreateScreen(int rows, int cols)
    {
        var screen = new TerminalCell[rows][];
        for (var r = 0; r < rows; r++)
            screen[r] = CreateRow(cols);
        return screen;
    }

    private static TerminalCell[] CreateRow(int cols)
    {
        var row = new TerminalCell[cols];
        for (var c = 0; c < cols; c++)
            row[c] = TerminalCell.Empty;
        return row;
    }

    private static int[] ParseArgs(string parameters)
    {
        var clean = parameters.TrimStart('?');
        if (string.IsNullOrEmpty(clean)) return [];
        return clean.Split(';', StringSplitOptions.None)
            .Select(s => int.TryParse(s, out var v) ? v : 0)
            .ToArray();
    }

    private static int GetArg(int[] args, int index, int defaultValue)
    {
        if (index >= args.Length) return defaultValue;
        return args[index] > 0 ? args[index] : defaultValue;
    }
}
