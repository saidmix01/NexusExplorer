using System.Windows.Input;
using FluentIcons.Common;
using NexusExplorer.App.Resources;
using NexusExplorer.App.ViewModels;
using NexusExplorer.Core.Models;

namespace NexusExplorer.App.Helpers;

/// <summary>
/// Builds the Command Palette's static action list by delegating to existing ViewModel commands.
/// </summary>
public static class CommandPaletteRegistry
{
    public static IReadOnlyList<CommandPaletteItem> BuildCommands(MainWindowViewModel vm)
    {
        var items = new List<CommandPaletteItem>
        {
            FromCommand("file.new-folder", Strings.NewFolder, "new folder carpeta nueva", Symbol.FolderAdd, Strings.CategoryFiles, vm.CreateFolderCommand, () => vm.CanCreateInCurrentDirectory),
            FromCommand("file.new-file", Strings.NewFile, "new file archivo nuevo", Symbol.DocumentAdd, Strings.CategoryFiles, vm.CreateFileCommand, () => vm.CanCreateInCurrentDirectory),
            FromCommand("file.paste", Strings.Paste, "paste pegar", Symbol.ClipboardPaste, Strings.CategoryFiles, vm.PasteCommand),
            FromCommand("file.rename", Strings.Rename, "rename renombrar", Symbol.Rename, Strings.CategoryFiles, vm.StartRenameCommand),
            FromCommand("file.delete", Strings.Delete, "delete eliminar borrar trash", Symbol.Delete, Strings.CategoryFiles, vm.DeleteSelectedCommand, () => vm.CanDeleteSelection),
            FromCommand("file.copy-path", Strings.CopyPath, "copy path copiar ruta", Symbol.Copy, Strings.CategoryFiles, vm.CopyPathCommand, () => vm.HasSelection),
            FromCommand("file.undo", Strings.Undo, "undo deshacer ctrl+z", Symbol.ArrowUndo, Strings.CategoryFiles, vm.UndoCommand, () => vm.CanUndo),

            FromCommand("view.extra-large", Strings.ExtraLargeIcons, "extra large icons iconos muy grandes", Symbol.Grid, Strings.CategoryView, vm.SetExtraLargeIconsViewCommand),
            FromCommand("view.large", Strings.LargeIcons, "large icons iconos grandes", Symbol.Grid, Strings.CategoryView, vm.SetLargeIconsViewCommand),
            FromCommand("view.medium", Strings.MediumIcons, "medium icons iconos medianos", Symbol.Grid, Strings.CategoryView, vm.SetMediumIconsViewCommand),
            FromCommand("view.small", Strings.SmallIcons, "small icons iconos pequenos", Symbol.Grid, Strings.CategoryView, vm.SetSmallIconsViewCommand),
            FromCommand("view.list", Strings.List, "list vista lista", Symbol.AppsList, Strings.CategoryView, vm.SetListViewCommand),
            FromCommand("view.details", Strings.Details, "details detalles tabla", Symbol.TextAlignLeft, Strings.CategoryView, vm.SetDetailsViewCommand),

            FromCommand("sort.name", $"{Strings.SortBy}: {Strings.SortName}", "sort name ordenar nombre", Symbol.ArrowSort, Strings.CategoryView, vm.SetSortModeCommand, parameter: FileSortMode.Name),
            FromCommand("sort.modified", $"{Strings.SortBy}: {Strings.SortDateModified}", "sort date modified ordenar fecha", Symbol.ArrowSort, Strings.CategoryView, vm.SetSortModeCommand, parameter: FileSortMode.DateModified),
            FromCommand("sort.size", $"{Strings.SortBy}: {Strings.SortSize}", "sort size ordenar tamano", Symbol.ArrowSort, Strings.CategoryView, vm.SetSortModeCommand, parameter: FileSortMode.Size),
            FromCommand("sort.type", $"{Strings.SortBy}: {Strings.SortType}", "sort type ordenar tipo", Symbol.ArrowSort, Strings.CategoryView, vm.SetSortModeCommand, parameter: FileSortMode.Type),

            FromCommand("view.hidden", Strings.ShowHiddenFiles, "hidden files archivos ocultos", Symbol.Eye, Strings.CategoryView, vm.ToggleShowHiddenFilesCommand),
            FromCommand("view.preview", Strings.ShowHidePreview, "preview panel vista previa", Symbol.PanelRight, Strings.CategoryView, vm.TogglePreviewCommand),
            FromCommand("view.terminal", Strings.Terminal, "terminal powershell console", Symbol.WindowConsole, Strings.CategoryView, vm.ToggleTerminalCommand),

            FromCommand("tab.new", Strings.NewTab, "new tab nueva pestana", Symbol.TabAdd, Strings.CategoryNavigation, vm.NewTabCommand),
            FromCommand("tab.close", Strings.CloseTab, "close tab cerrar pestana", Symbol.Dismiss, Strings.CategoryNavigation, vm.CloseActiveTabCommand, () => vm.Tabs.Count > 1),
            new CommandPaletteItem
            {
                Id = "tab.duplicate",
                Title = Strings.DuplicateTab,
                Keywords = "duplicate tab duplicar pestana",
                IconSymbol = Symbol.TabDesktopMultiple,
                Category = Strings.CategoryNavigation,
                CanExecute = () => vm.Tabs.Any(t => t.IsActive),
                Execute = _ =>
                {
                    var activeId = vm.Tabs.FirstOrDefault(t => t.IsActive)?.Id;
                    if (activeId is not null && vm.DuplicateTabCommand.CanExecute(activeId))
                        vm.DuplicateTabCommand.Execute(activeId);
                }
            },

            new CommandPaletteItem
            {
                Id = "nav.home",
                Title = Strings.GoToHome,
                Keywords = "home inicio pagina start",
                IconSymbol = Symbol.Home,
                Category = Strings.CategoryNavigation,
                Execute = newTab => vm.OpenLocationFromPalette(VirtualPaths.Home, newTab)
            },

            new CommandPaletteItem
            {
                Id = "theme.system",
                Title = Strings.ThemeSystem,
                Keywords = "theme system tema sistema",
                IconSymbol = Symbol.Desktop,
                Category = Strings.CategoryAppearance,
                Execute = _ => vm.CurrentTheme = ThemeMode.System
            },
            new CommandPaletteItem
            {
                Id = "theme.light",
                Title = Strings.ThemeLight,
                Keywords = "theme light claro minimal",
                IconSymbol = Symbol.WeatherSunny,
                Category = Strings.CategoryAppearance,
                Execute = _ => vm.CurrentTheme = ThemeMode.RefinedMinimalism
            },
            new CommandPaletteItem
            {
                Id = "theme.dark",
                Title = Strings.ThemeDark,
                Keywords = "theme dark oscuro night",
                IconSymbol = Symbol.WeatherMoon,
                Category = Strings.CategoryAppearance,
                Execute = _ => vm.CurrentTheme = ThemeMode.ContextualDark
            },

            new CommandPaletteItem
            {
                Id = "accent.blue",
                Title = $"{Strings.SettingsAccentColor}: {Strings.AccentBlue}",
                Keywords = "accent blue acento azul",
                IconSymbol = Symbol.Color,
                Category = Strings.CategoryAppearance,
                Execute = _ => vm.CurrentAccent = AccentColor.Blue
            },
            new CommandPaletteItem
            {
                Id = "accent.indigo",
                Title = $"{Strings.SettingsAccentColor}: {Strings.AccentIndigo}",
                Keywords = "accent indigo acento indigo",
                IconSymbol = Symbol.Color,
                Category = Strings.CategoryAppearance,
                Execute = _ => vm.CurrentAccent = AccentColor.Indigo
            },
            new CommandPaletteItem
            {
                Id = "accent.teal",
                Title = $"{Strings.SettingsAccentColor}: {Strings.AccentTeal}",
                Keywords = "accent teal acento verde azulado",
                IconSymbol = Symbol.Color,
                Category = Strings.CategoryAppearance,
                Execute = _ => vm.CurrentAccent = AccentColor.Teal
            },
            new CommandPaletteItem
            {
                Id = "accent.green",
                Title = $"{Strings.SettingsAccentColor}: {Strings.AccentGreen}",
                Keywords = "accent green acento verde",
                IconSymbol = Symbol.Color,
                Category = Strings.CategoryAppearance,
                Execute = _ => vm.CurrentAccent = AccentColor.Green
            },
            new CommandPaletteItem
            {
                Id = "accent.amber",
                Title = $"{Strings.SettingsAccentColor}: {Strings.AccentAmber}",
                Keywords = "accent amber acento ambar",
                IconSymbol = Symbol.Color,
                Category = Strings.CategoryAppearance,
                Execute = _ => vm.CurrentAccent = AccentColor.Amber
            },
            new CommandPaletteItem
            {
                Id = "accent.rose",
                Title = $"{Strings.SettingsAccentColor}: {Strings.AccentRose}",
                Keywords = "accent rose acento rosa",
                IconSymbol = Symbol.Color,
                Category = Strings.CategoryAppearance,
                Execute = _ => vm.CurrentAccent = AccentColor.Rose
            },

            FromCommand("app.settings", Strings.Settings, "settings preferences configuracion ajustes", Symbol.Settings, Strings.CategoryAppearance, vm.OpenSettingsCommand)
        };

        return items;
    }

    private static CommandPaletteItem FromCommand(
        string id,
        string title,
        string keywords,
        Symbol icon,
        string category,
        ICommand command,
        Func<bool>? extraCanExecute = null,
        object? parameter = null)
    {
        return new CommandPaletteItem
        {
            Id = id,
            Title = title,
            Keywords = keywords,
            IconSymbol = icon,
            Shortcut = ShortcutDefinitions.Get(id),
            Category = category,
            CanExecute = () => (extraCanExecute is null || extraCanExecute()) && command.CanExecute(parameter),
            Execute = _ =>
            {
                if (command.CanExecute(parameter))
                    command.Execute(parameter);
            }
        };
    }
}
