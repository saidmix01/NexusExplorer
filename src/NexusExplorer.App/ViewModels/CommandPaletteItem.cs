using FluentIcons.Common;

namespace NexusExplorer.App.ViewModels;

/// <summary>
/// Represents a single actionable entry in the Command Palette.
/// </summary>
public sealed class CommandPaletteItem
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string Subtitle { get; init; } = string.Empty;
    public string Keywords { get; init; } = string.Empty;
    public Symbol IconSymbol { get; init; } = Symbol.Flash;
    public string? Shortcut { get; init; }
    public required string Category { get; init; }
    public bool IsFolder { get; init; }
    public Func<bool>? CanExecute { get; init; }
    public required Action<bool> Execute { get; init; }

    public bool HasShortcut => !string.IsNullOrEmpty(Shortcut);
    public bool HasSubtitle => !string.IsNullOrEmpty(Subtitle);

    public bool CheckCanExecute() => CanExecute is null || CanExecute();
}
