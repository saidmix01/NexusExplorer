using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace NexusExplorer.App.Terminal;

/// <summary>
/// Render-only terminal control with scrollback, text selection, 256/truecolor support, and brush caching.
/// </summary>
public sealed class TerminalControl : Control
{
    private RichTerminalBuffer? _buffer;
    private TerminalTheme _theme = TerminalTheme.LinuxDark;
    private readonly Typeface _typeface = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Courier New");
    private readonly Dictionary<uint, IBrush> _brushCache = new();
    private double _cellWidth;
    private double _cellHeight;
    private const double FontSize = 14;

    // Cursor blink
    private bool _cursorVisible = true;
    private readonly DispatcherTimer? _cursorTimer;
    private bool _showCursor;

    // Scrollback & selection (in absolute row coordinates: 0 .. ScrollbackCount + Rows - 1)
    private int _scrollOffset;
    private int _lastKnownScrollback;
    private long _lastKnownTotal;
    private int _firstRenderedAbsRow;
    private (int Row, int Col)? _selStart;
    private (int Row, int Col)? _selEnd;
    private bool _isSelecting;

    // Batching
    private bool _renderPending;

    public bool HasSelection => _selStart.HasValue && _selEnd.HasValue && _selStart != _selEnd;

    public int VisibleRowCount =>
        _cellHeight > 0 && Bounds.Height > 0 ? Math.Max(1, (int)(Bounds.Height / _cellHeight)) : 24;

    public TerminalControl()
    {
        ClipToBounds = true;
        IsHitTestVisible = true;

        _cursorTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(530) };
        _cursorTimer.Tick += (_, _) =>
        {
            _cursorVisible = !_cursorVisible;
            InvalidateVisual();
        };
    }

    public void SetBuffer(RichTerminalBuffer buffer)
    {
        _buffer = buffer;
        _scrollOffset = 0;
        _lastKnownScrollback = buffer.ScrollbackCount;
        _lastKnownTotal = buffer.TotalScrolledLines;
        ClearSelection();
        MeasureCellSize();
        InvalidateVisual();
    }

    public void SetTheme(TerminalTheme theme)
    {
        _theme = theme;
        _brushCache.Clear();
        InvalidateVisual();
    }

    public void ShowCursor(bool show)
    {
        _showCursor = show;
        if (show)
            _cursorTimer?.Start();
        else
            _cursorTimer?.Stop();
        _cursorVisible = true;
        InvalidateVisual();
    }

    public void ScrollBy(int deltaLines)
    {
        if (_buffer is null) return;
        // Full-screen programs (vim, less) have no history to scroll through.
        var maxOffset = _buffer.IsAlternateScreen ? 0 : _buffer.ScrollbackCount;
        _scrollOffset = Math.Clamp(_scrollOffset + deltaLines, 0, maxOffset);
        InvalidateVisual();
    }

    public void ScrollToBottom()
    {
        if (_scrollOffset == 0) return;
        _scrollOffset = 0;
        InvalidateVisual();
    }

    public void ClearSelection()
    {
        if (_selStart is null && _selEnd is null) return;
        _selStart = null;
        _selEnd = null;
        _isSelecting = false;
        InvalidateVisual();
    }

    public string GetSelectedText()
    {
        if (_buffer is null || !HasSelection) return string.Empty;
        var (start, end) = NormalizeSelection(_selStart!.Value, _selEnd!.Value);
        return _buffer.GetPlainText(start.Row, start.Col, end.Row, end.Col, false, 0);
    }

    public void NotifyOutputChanged()
    {
        if (_buffer is not null)
        {
            var currentScrollback = _buffer.ScrollbackCount;
            var added = _buffer.TotalScrolledLines - _lastKnownTotal;
            if (currentScrollback < _lastKnownScrollback)
            {
                // History was erased: old positions no longer exist.
                _scrollOffset = 0;
                ClearSelection();
            }
            else
            {
                // Keep the user's viewport pinned on the same lines while scrolled up.
                if (_scrollOffset > 0)
                    _scrollOffset = (int)Math.Min(currentScrollback, _scrollOffset + added);

                // Once the ring is full every new line discards the oldest one, so absolute
                // rows shift: move the selection with its text.
                var discarded = added - (currentScrollback - _lastKnownScrollback);
                if (discarded > 0 && _selStart is { } s && _selEnd is { } en)
                {
                    if (Math.Min(s.Row, en.Row) < discarded)
                        ClearSelection();
                    else
                    {
                        _selStart = (s.Row - (int)discarded, s.Col);
                        _selEnd = (en.Row - (int)discarded, en.Col);
                    }
                }
            }
            _lastKnownScrollback = currentScrollback;
            _lastKnownTotal = _buffer.TotalScrolledLines;
        }

        if (!_renderPending)
        {
            _renderPending = true;
            Dispatcher.UIThread.Post(() =>
            {
                _renderPending = false;
                InvalidateVisual();
            }, DispatcherPriority.Render);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        MeasureCellSize();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _cursorTimer?.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_buffer is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        var cell = HitTestCell(e.GetPosition(this));
        _selStart = cell;
        _selEnd = cell;
        _isSelecting = true;
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_isSelecting || _buffer is null) return;

        _selEnd = HitTestCell(e.GetPosition(this));
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_isSelecting)
        {
            _isSelecting = false;
            e.Pointer.Capture(null);
            if (_selStart == _selEnd)
            {
                _selStart = null;
                _selEnd = null;
                InvalidateVisual();
            }
        }
    }

    private (int Row, int Col) HitTestCell(Point p)
    {
        if (_buffer is null || _cellWidth <= 0 || _cellHeight <= 0)
            return (0, 0);

        var maxAbsRow = Math.Max(0, _buffer.ScrollbackCount + _buffer.Rows - 1);
        var relRow = Math.Max(0, (int)(p.Y / _cellHeight));
        var absRow = Math.Clamp(_firstRenderedAbsRow + relRow, 0, maxAbsRow);
        var col = Math.Clamp((int)(p.X / _cellWidth), 0, Math.Max(0, _buffer.Columns - 1));
        return (absRow, col);
    }

    private static ((int Row, int Col) Start, (int Row, int Col) End) NormalizeSelection(
        (int Row, int Col) a, (int Row, int Col) b)
    {
        if (a.Row < b.Row || (a.Row == b.Row && a.Col <= b.Col))
            return (a, b);
        return (b, a);
    }

    private static bool IsCellSelected(
        int absRow, int col, (int Row, int Col) start, (int Row, int Col) end)
    {
        if (absRow < start.Row || absRow > end.Row) return false;
        if (start.Row == end.Row) return col >= start.Col && col <= end.Col;
        if (absRow == start.Row) return col >= start.Col;
        if (absRow == end.Row) return col <= end.Col;
        return true;
    }

    public override void Render(DrawingContext context)
    {
        var bounds = Bounds;
        context.DrawRectangle(GetBrush(_theme.Background), null, new Rect(bounds.Size));

        if (_buffer is null || _cellWidth <= 0 || _cellHeight <= 0) return;

        var visibleRows = Math.Min((int)(bounds.Height / _cellHeight), _buffer.Rows);
        if (visibleRows <= 0) return;

        var scrollbackCount = _buffer.ScrollbackCount;
        _scrollOffset = Math.Clamp(_scrollOffset, 0, _buffer.IsAlternateScreen ? 0 : scrollbackCount);

        // Anchor the bottom of the viewport at the cursor (or last row) minus _scrollOffset.
        var bottomScreenRow = Math.Max(visibleRows - 1, _buffer.CursorRow);
        var bottomAbsRow = scrollbackCount + Math.Min(_buffer.Rows - 1, bottomScreenRow) - _scrollOffset;
        _firstRenderedAbsRow = Math.Max(0, bottomAbsRow - visibleRows + 1);

        var hasSel = HasSelection;
        var normSel = hasSel ? NormalizeSelection(_selStart!.Value, _selEnd!.Value) : default;
        var selBrush = GetBrush(Color.FromArgb(140, 58, 125, 216));

        for (var i = 0; i < visibleRows; i++)
        {
            var absRow = _firstRenderedAbsRow + i;
            TerminalCell[] rowCells;
            if (absRow < scrollbackCount)
                rowCells = _buffer.GetScrollbackRow(absRow);
            else
            {
                var screenRow = absRow - scrollbackCount;
                if (screenRow >= _buffer.Rows) break;
                rowCells = _buffer.GetScreenRow(screenRow);
            }

            var y = i * _cellHeight;
            var maxCols = Math.Min(_buffer.Columns, rowCells.Length);

            for (var col = 0; col < maxCols && col * _cellWidth < bounds.Width; col++)
            {
                var cell = rowCells[col];
                var x = col * _cellWidth;
                var cellRect = new Rect(x, y, _cellWidth, _cellHeight);

                var fg = ResolveColor(cell.ForegroundIndex, _theme.Foreground,
                    cell.Attributes.HasFlag(CellAttributes.Bold), isForeground: true);
                var bg = ResolveColor(cell.BackgroundIndex, _theme.Background,
                    isBold: false, isForeground: false);

                if (cell.Attributes.HasFlag(CellAttributes.Inverse))
                    (fg, bg) = (bg, fg);

                if (cell.Attributes.HasFlag(CellAttributes.Dim))
                    fg = Color.FromArgb(fg.A, (byte)(fg.R * 2 / 3), (byte)(fg.G * 2 / 3), (byte)(fg.B * 2 / 3));

                if (bg != _theme.Background)
                    context.DrawRectangle(GetBrush(bg), null, cellRect);

                if (hasSel && IsCellSelected(absRow, col, normSel.Start, normSel.End))
                    context.DrawRectangle(selBrush, null, cellRect);

                var ch = cell.Character;
                if (ch > ' ')
                {
                    var weight = cell.Attributes.HasFlag(CellAttributes.Bold) ? FontWeight.Bold : FontWeight.Normal;
                    var style = cell.Attributes.HasFlag(CellAttributes.Italic) ? FontStyle.Italic : FontStyle.Normal;
                    var tf = new Typeface(_typeface.FontFamily, style, weight);

                    var formattedText = new FormattedText(
                        ch.ToString(),
                        System.Globalization.CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight,
                        tf,
                        FontSize,
                        GetBrush(fg));

                    context.DrawText(formattedText, new Point(x, y));
                }

                if (cell.Attributes.HasFlag(CellAttributes.Underline))
                {
                    var pen = new Pen(GetBrush(fg), 1);
                    context.DrawLine(pen, new Point(x, y + _cellHeight - 2), new Point(x + _cellWidth, y + _cellHeight - 2));
                }
            }
        }

        // Cursor: only visible when scrolled to the bottom (_scrollOffset == 0)
        if (_showCursor && _cursorVisible && _scrollOffset == 0)
        {
            var cursorAbsRow = scrollbackCount + _buffer.CursorRow;
            var cursorVisualRow = cursorAbsRow - _firstRenderedAbsRow;

            if (cursorVisualRow >= 0 && cursorVisualRow < visibleRows)
            {
                var cx = _buffer.CursorCol * _cellWidth;
                var cy = cursorVisualRow * _cellHeight;
                context.DrawRectangle(GetBrush(_theme.CursorColor), null, new Rect(cx, cy, 2, _cellHeight));
            }
        }
    }

    public Color ResolveColor(int colorValue, Color defaultColor, bool isBold, bool isForeground)
    {
        if (colorValue < 0) return defaultColor;
        if ((colorValue & 0x1000000) != 0)
        {
            return Color.FromRgb(
                (byte)((colorValue >> 16) & 0xFF),
                (byte)((colorValue >> 8) & 0xFF),
                (byte)(colorValue & 0xFF));
        }
        if (colorValue < 16)
        {
            var idx = colorValue;
            if (isForeground && isBold && idx < 8) idx += 8;
            return _theme.AnsiColors[idx];
        }
        if (colorValue < 232)
        {
            ReadOnlySpan<byte> levels = [0, 95, 135, 175, 215, 255];
            var n = colorValue - 16;
            return Color.FromRgb(levels[n / 36], levels[(n / 6) % 6], levels[n % 6]);
        }
        if (colorValue <= 255)
        {
            var gray = (byte)(8 + 10 * (colorValue - 232));
            return Color.FromRgb(gray, gray, gray);
        }
        return defaultColor;
    }

    private IBrush GetBrush(Color color)
    {
        var key = ((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
        if (!_brushCache.TryGetValue(key, out var brush))
        {
            brush = new SolidColorBrush(color);
            _brushCache[key] = brush;
        }
        return brush;
    }

    private void MeasureCellSize()
    {
        var formattedText = new FormattedText(
            "M",
            System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            _typeface,
            FontSize,
            Brushes.White);

        _cellWidth = formattedText.Width;
        _cellHeight = formattedText.Height + 2;
    }

    public double CellWidth => _cellWidth;
    public double CellHeight => _cellHeight;

    public event Action<int, int>? TerminalSizeChanged;

    protected override Size ArrangeOverride(Size finalSize)
    {
        var result = base.ArrangeOverride(finalSize);

        if (_cellWidth > 0 && _cellHeight > 0
            && finalSize.Width >= _cellWidth * 10
            && finalSize.Height >= _cellHeight * 2)
        {
            var cols = TerminalSizeHelper.CalculateColumns(finalSize.Width, _cellWidth);
            var rows = TerminalSizeHelper.CalculateRows(finalSize.Height, _cellHeight);
            TerminalSizeChanged?.Invoke(cols, rows);
        }

        return result;
    }
}
