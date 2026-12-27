using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;

namespace NexusExplorer.Platform.Windows;

/// <summary>
/// Windows system clipboard implementation using CF_HDROP and "Preferred DropEffect"
/// so copy/cut/paste interoperates seamlessly with Windows Explorer and other apps (F-02).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsClipboardService : IClipboardService
{
    private const uint CF_HDROP = 15;
    private const uint GMEM_MOVEABLE = 0x0002;
    private const uint GMEM_ZEROINIT = 0x0040;
    private const uint GHND = GMEM_MOVEABLE | GMEM_ZEROINIT;
    private const int DROPEFFECT_COPY = 1;
    private const int DROPEFFECT_MOVE = 2;

    private static readonly uint CfPreferredDropEffect = RegisterClipboardFormat("Preferred DropEffect");

    private readonly List<string> _fallbackPaths = [];
    private bool _fallbackIsCut;

    public event EventHandler? ClipboardChanged;

    public ClipboardOperation? Current
    {
        get
        {
            var sys = TryReadSystemClipboard();
            if (sys is not null)
                return sys;

            if (_fallbackPaths.Count == 0)
                return null;

            return new ClipboardOperation
            {
                Paths = _fallbackPaths.AsReadOnly(),
                IsCut = _fallbackIsCut
            };
        }
    }

    public bool HasContent => Current is { Paths.Count: > 0 };

    public int Count => Current?.Paths.Count ?? 0;

    public void SetCopy(IReadOnlyList<string> paths)
    {
        var distinct = paths.Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (TryWriteSystemClipboard(distinct, isCut: false))
        {
            _fallbackPaths.Clear();
            _fallbackIsCut = false;
        }
        else
        {
            _fallbackIsCut = false;
            _fallbackPaths.Clear();
            _fallbackPaths.AddRange(distinct);
        }

        ClipboardChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetCut(IReadOnlyList<string> paths)
    {
        var distinct = paths.Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (TryWriteSystemClipboard(distinct, isCut: true))
        {
            _fallbackPaths.Clear();
            _fallbackIsCut = false;
        }
        else
        {
            _fallbackIsCut = true;
            _fallbackPaths.Clear();
            _fallbackPaths.AddRange(distinct);
        }

        ClipboardChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        _fallbackPaths.Clear();
        _fallbackIsCut = false;

        if (OpenClipboardWithRetry())
        {
            try { EmptyClipboard(); }
            finally { CloseClipboard(); }
        }

        ClipboardChanged?.Invoke(this, EventArgs.Empty);
    }

    private static bool TryWriteSystemClipboard(IReadOnlyList<string> paths, bool isCut)
    {
        if (paths.Count == 0 || !OpenClipboardWithRetry())
            return false;

        try
        {
            EmptyClipboard();

            // Build DROPFILES (20 bytes) + double-null-terminated UTF-16 path list
            var sb = new StringBuilder();
            foreach (var p in paths)
            {
                sb.Append(p);
                sb.Append('\0');
            }
            sb.Append('\0');

            var pathBytes = Encoding.Unicode.GetBytes(sb.ToString());
            const int dropFilesSize = 20;
            var totalSize = (nuint)(dropFilesSize + pathBytes.Length);

            var hDrop = GlobalAlloc(GHND, totalSize);
            if (hDrop == IntPtr.Zero)
                return false;

            var ptr = GlobalLock(hDrop);
            if (ptr == IntPtr.Zero)
            {
                GlobalFree(hDrop);
                return false;
            }

            try
            {
                Marshal.WriteInt32(ptr, 0, dropFilesSize); // pFiles
                Marshal.WriteInt32(ptr, 4, 0);             // pt.x
                Marshal.WriteInt32(ptr, 8, 0);             // pt.y
                Marshal.WriteInt32(ptr, 12, 0);            // fNC
                Marshal.WriteInt32(ptr, 16, 1);            // fWide = TRUE
                Marshal.Copy(pathBytes, 0, IntPtr.Add(ptr, dropFilesSize), pathBytes.Length);
            }
            finally
            {
                GlobalUnlock(hDrop);
            }

            if (SetClipboardData(CF_HDROP, hDrop) == IntPtr.Zero)
            {
                GlobalFree(hDrop);
                return false;
            }

            // Set Preferred DropEffect (1 = copy, 2 = move)
            if (CfPreferredDropEffect != 0)
            {
                var hEffect = GlobalAlloc(GHND, 4);
                if (hEffect != IntPtr.Zero)
                {
                    var effectPtr = GlobalLock(hEffect);
                    if (effectPtr != IntPtr.Zero)
                    {
                        try
                        {
                            Marshal.WriteInt32(effectPtr, 0, isCut ? DROPEFFECT_MOVE : DROPEFFECT_COPY);
                        }
                        finally
                        {
                            GlobalUnlock(hEffect);
                        }
                        if (SetClipboardData(CfPreferredDropEffect, hEffect) == IntPtr.Zero)
                            GlobalFree(hEffect);
                    }
                    else
                    {
                        GlobalFree(hEffect);
                    }
                }
            }

            return true;
        }
        finally
        {
            CloseClipboard();
        }
    }

    private static ClipboardOperation? TryReadSystemClipboard()
    {
        if (!IsClipboardFormatAvailable(CF_HDROP) || !OpenClipboardWithRetry())
            return null;

        try
        {
            var hDrop = GetClipboardData(CF_HDROP);
            if (hDrop == IntPtr.Zero)
                return null;

            var count = DragQueryFileW(hDrop, 0xFFFFFFFF, null, 0);
            if (count == 0)
                return null;

            var files = new List<string>((int)count);
            for (uint i = 0; i < count; i++)
            {
                var len = DragQueryFileW(hDrop, i, null, 0);
                if (len == 0) continue;
                var buf = new char[len + 1];
                var copied = DragQueryFileW(hDrop, i, buf, (uint)buf.Length);
                if (copied > 0)
                    files.Add(new string(buf, 0, (int)copied));
            }

            if (files.Count == 0)
                return null;

            var isCut = false;
            if (CfPreferredDropEffect != 0 && IsClipboardFormatAvailable(CfPreferredDropEffect))
            {
                var hEffect = GetClipboardData(CfPreferredDropEffect);
                if (hEffect != IntPtr.Zero)
                {
                    var effectPtr = GlobalLock(hEffect);
                    if (effectPtr != IntPtr.Zero)
                    {
                        try
                        {
                            var effect = Marshal.ReadInt32(effectPtr);
                            isCut = (effect & DROPEFFECT_MOVE) != 0;
                        }
                        finally
                        {
                            GlobalUnlock(hEffect);
                        }
                    }
                }
            }

            return new ClipboardOperation
            {
                Paths = files.AsReadOnly(),
                IsCut = isCut
            };
        }
        finally
        {
            CloseClipboard();
        }
    }

    private static bool OpenClipboardWithRetry()
    {
        for (int i = 0; i < 5; i++)
        {
            if (OpenClipboard(IntPtr.Zero))
                return true;
            Thread.Sleep(10);
        }
        return false;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr hWndNewOwner);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetClipboardData(uint uFormat);

    [DllImport("user32.dll")]
    private static extern bool IsClipboardFormatAvailable(uint format);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormat(string lpszFormat);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalAlloc(uint uFlags, nuint dwBytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr hMem);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint DragQueryFileW(IntPtr hDrop, uint iFile, char[]? lpszFile, uint cch);
}
