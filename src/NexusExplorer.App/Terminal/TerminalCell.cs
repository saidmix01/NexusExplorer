namespace NexusExplorer.App.Terminal;

/// <summary>
/// Represents a single cell in the terminal grid with character and display attributes.
/// </summary>
public struct TerminalCell
{
    public char Character;
    public int ForegroundIndex; // -1 = default, 0-255 = palette, 0x1000000 | RGB = truecolor
    public int BackgroundIndex; // -1 = default, 0-255 = palette, 0x1000000 | RGB = truecolor
    public CellAttributes Attributes;

    public static TerminalCell Empty => new()
    {
        Character = ' ',
        ForegroundIndex = -1,
        BackgroundIndex = -1,
        Attributes = CellAttributes.None
    };
}

[Flags]
public enum CellAttributes : byte
{
    None = 0,
    Bold = 1,
    Underline = 2,
    Inverse = 4,
    Dim = 8,
    Italic = 16
}
