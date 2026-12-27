using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using NexusExplorer.Core.Models;

namespace NexusExplorer.App.Services;

/// <summary>
/// Manages the application theme. Swaps resource dictionaries at runtime to provide
/// real-time theme switching without recreating the visual tree.
///
/// Four themes are supported (see <see cref="ThemeMode"/>):
///   RefinedMinimalism, ModernPastel, AdvancedHierarchy, ContextualDark.
/// Legacy persisted values (Light/Dark/System) are normalized to the closest new theme.
/// </summary>
public sealed class ThemeService
{
    private static ThemeService? _instance;
    public static ThemeService Instance => _instance ??= new ThemeService();

    private ResourceDictionary? _currentThemeDictionary;
    private ThemeMode _selectedMode = ThemeMode.System;
    private ThemeMode _effectiveMode = ThemeMode.RefinedMinimalism;
    private AccentColor _currentAccent = AccentColor.Blue;
    private bool _platformHooked;

    /// <summary>
    /// Raised on the UI thread after the effective theme changes (including live OS theme changes).
    /// </summary>
    public event Action? ThemeApplied;

    /// <summary>
    /// The currently active (effective) theme mode.
    /// </summary>
    public ThemeMode CurrentMode => _effectiveMode;

    /// <summary>
    /// The currently active accent color.
    /// </summary>
    public AccentColor CurrentAccent => _currentAccent;

    /// <summary>
    /// Whether the current effective theme is a dark theme.
    /// </summary>
    public bool IsDark => _effectiveMode == ThemeMode.ContextualDark;

    /// <summary>
    /// Applies the given theme and optional accent color. Swaps resource dictionaries on the
    /// Application and adjusts the RequestedThemeVariant so FluentTheme built-in controls also adapt.
    /// </summary>
    public void ApplyTheme(ThemeMode mode, AccentColor? accent = null)
    {
        _selectedMode = mode;
        if (accent.HasValue)
            _currentAccent = accent.Value;

        var theme = ResolveEffectiveTheme(mode);
        _effectiveMode = theme;

        var app = Application.Current;
        if (app is null) return;

        EnsurePlatformColorListener(app);

        // Remove the old Nexus theme dictionary if present
        if (_currentThemeDictionary is not null)
        {
            app.Resources.MergedDictionaries.Remove(_currentThemeDictionary);
        }

        // Load the appropriate resource dictionary
        var uri = new Uri(GetThemeUri(theme));

        _currentThemeDictionary = new ResourceDictionary();
        var loaded = (ResourceDictionary)AvaloniaXamlLoader.Load(uri);
        // Copy all resources to our tracked dictionary
        foreach (var kvp in loaded)
        {
            _currentThemeDictionary.Add(kvp.Key, kvp.Value);
        }

        // Apply accent-derived resources for Light/Dark themes
        if (theme is ThemeMode.RefinedMinimalism or ThemeMode.ContextualDark)
        {
            ApplyAccentResources(_currentThemeDictionary, _currentAccent, theme == ThemeMode.ContextualDark);
        }

        app.Resources.MergedDictionaries.Add(_currentThemeDictionary);

        // Also set the Avalonia theme variant so FluentTheme built-in controls adjust
        app.RequestedThemeVariant = theme == ThemeMode.ContextualDark
            ? ThemeVariant.Dark
            : ThemeVariant.Light;

        ThemeApplied?.Invoke();
    }

    /// <summary>
    /// Applies only the accent color onto the current theme.
    /// </summary>
    public void ApplyAccent(AccentColor accent) => ApplyTheme(_selectedMode, accent);

    /// <summary>
    /// Returns the hex string for the given accent color in Light or Dark mode.
    /// </summary>
    public static string GetAccentHex(AccentColor accent, bool isDark) => (accent, isDark) switch
    {
        (AccentColor.Blue, false) => "#2563EB",
        (AccentColor.Blue, true) => "#60A5FA",
        (AccentColor.Indigo, false) => "#4F46E5",
        (AccentColor.Indigo, true) => "#818CF8",
        (AccentColor.Teal, false) => "#0F766E",
        (AccentColor.Teal, true) => "#2DD4BF",
        (AccentColor.Green, false) => "#15803D",
        (AccentColor.Green, true) => "#4ADE80",
        (AccentColor.Amber, false) => "#B45309",
        (AccentColor.Amber, true) => "#FBBF24",
        (AccentColor.Rose, false) => "#BE185D",
        (AccentColor.Rose, true) => "#F472B6",
        _ => isDark ? "#60A5FA" : "#2563EB"
    };

    private static readonly string[] SolidAccentKeys =
    [
        "NexusAccent",
        "NexusTabActiveBorder",
        "NexusSidebarItemSelectedBorder",
        "NexusFocusBorder",
        "NexusAddressBarEditBorder",
        "NexusSearchFocusBorder",
        "NexusProgressForeground",
        "NexusInputFocusBorder",
        "NexusDriveUsageForeground"
    ];

    private static readonly string[] TranslucentAccentKeys =
    [
        "NexusSidebarItemSelected",
        "NexusSelection",
        "NexusSelectionHover",
        "NexusSelectionFocused",
        "NexusIconSelection",
        "NexusIconSelectionHover",
        "NexusRubberBandFill",
        "NexusRubberBandStroke"
    ];

    private static void ApplyAccentResources(ResourceDictionary dict, AccentColor accent, bool isDark)
    {
        var baseColor = Color.Parse(GetAccentHex(accent, isDark));

        foreach (var key in SolidAccentKeys)
            dict[key] = new SolidColorBrush(baseColor);

        foreach (var key in TranslucentAccentKeys)
        {
            byte alpha = 0x33;
            if (dict.TryGetValue(key, out var existing) && existing is SolidColorBrush brush)
                alpha = brush.Color.A;

            dict[key] = new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B));
        }

        // Hover state: slightly darker in light mode, slightly brighter/deeper in dark mode
        var hoverTarget = isDark ? Colors.Black : Colors.Black;
        var hoverColor = Blend(baseColor, hoverTarget, isDark ? 0.14 : 0.18);
        dict["NexusAccentHover"] = new SolidColorBrush(hoverColor);

        // Foreground on accent buttons: white or dark slate, whichever meets >= 4.5 contrast
        dict["NexusAccentForeground"] = new SolidColorBrush(PickHighContrastForeground(baseColor));

        // Subtle surface tint
        var subtleBase = isDark ? Color.Parse("#0F172A") : Colors.White;
        dict["NexusAccentSubtle"] = new SolidColorBrush(Blend(baseColor, subtleBase, isDark ? 0.85 : 0.90));
    }

    private static Color PickHighContrastForeground(Color background)
    {
        var white = Colors.White;
        var dark = Color.Parse("#0F172A");
        return ContrastRatio(background, white) >= ContrastRatio(background, dark) ? white : dark;
    }

    private static double ContrastRatio(Color a, Color b)
    {
        var la = RelativeLuminance(a);
        var lb = RelativeLuminance(b);
        var lighter = Math.Max(la, lb);
        var darker = Math.Min(la, lb);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance(Color c)
    {
        static double Linearize(byte channel)
        {
            var s = channel / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Linearize(c.R) + 0.7152 * Linearize(c.G) + 0.0722 * Linearize(c.B);
    }

    private static Color Blend(Color from, Color to, double amount)
    {
        byte Mix(byte a, byte b) => (byte)Math.Clamp(Math.Round(a + (b - a) * amount), 0, 255);
        return Color.FromArgb(255, Mix(from.R, to.R), Mix(from.G, to.G), Mix(from.B, to.B));
    }

    private void EnsurePlatformColorListener(Application app)
    {
        if (_platformHooked || app.PlatformSettings is not { } platformSettings)
            return;

        _platformHooked = true;
        platformSettings.ColorValuesChanged += OnPlatformColorValuesChanged;
    }

    private void OnPlatformColorValuesChanged(object? sender, PlatformColorValues e)
    {
        if (_selectedMode != ThemeMode.System)
            return;

        Dispatcher.UIThread.Post(() =>
        {
            if (_selectedMode == ThemeMode.System)
                ApplyTheme(ThemeMode.System);
        });
    }

    /// <summary>
    /// Maps a (normalized) theme to its packaged resource-dictionary URI.
    /// </summary>
    private static string GetThemeUri(ThemeMode theme) => theme switch
    {
        ThemeMode.ModernPastel => "avares://NexusExplorer.App/Themes/ModernPastelTheme.axaml",
        ThemeMode.AdvancedHierarchy => "avares://NexusExplorer.App/Themes/AdvancedHierarchyTheme.axaml",
        ThemeMode.ContextualDark => "avares://NexusExplorer.App/Themes/ContextualDarkTheme.axaml",
        _ => "avares://NexusExplorer.App/Themes/RefinedMinimalismTheme.axaml"
    };

    /// <summary>
    /// Resolves any <see cref="ThemeMode"/> (including System) to an actual theme dictionary.
    /// </summary>
    private static ThemeMode ResolveEffectiveTheme(ThemeMode mode) => mode switch
    {
        ThemeMode.RefinedMinimalism or
        ThemeMode.ModernPastel or
        ThemeMode.AdvancedHierarchy or
        ThemeMode.ContextualDark => mode,

        // Legacy mappings
        ThemeMode.Light => ThemeMode.RefinedMinimalism,
        ThemeMode.Dark => ThemeMode.ContextualDark,
        ThemeMode.System => IsOsDark() ? ThemeMode.ContextualDark : ThemeMode.RefinedMinimalism,
        _ => ThemeMode.RefinedMinimalism
    };

    /// <summary>
    /// Detects whether the OS is currently in dark mode.
    /// </summary>
    private static bool IsOsDark()
    {
        var app = Application.Current;
        if (app is not null)
        {
            try
            {
                var platformSettings = app.PlatformSettings;
                if (platformSettings is not null)
                {
                    var colorValues = platformSettings.GetColorValues();
                    // PlatformColorValues.ThemeVariant is a PlatformThemeVariant enum (Dark=1)
                    if ((int)colorValues.ThemeVariant == 1)
                        return true;
                }
            }
            catch
            {
                // Fallback if platform settings not available
            }
        }
        return false;
    }
}
