using System.Xml.Linq;
using Avalonia.Media;

namespace NexusExplorer.Tests;

/// <summary>
/// Verifies WCAG contrast requirements from MEJORAS_UI.md (1.4):
/// - Text >= 4.5:1 on its card/window background
/// - Icons >= 3.0:1 on the file view background
/// </summary>
public sealed class ThemeContrastTests
{
    private static string ThemesDir
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "NexusExplorer.slnx")))
                dir = dir.Parent;
            Assert.NotNull(dir);
            return Path.Combine(dir!.FullName, "src", "NexusExplorer.App", "Themes");
        }
    }

    public static IEnumerable<object[]> ThemeFiles() =>
    [
        ["RefinedMinimalismTheme.axaml"],
        ["ContextualDarkTheme.axaml"],
        ["ModernPastelTheme.axaml"],
        ["AdvancedHierarchyTheme.axaml"]
    ];

    [Theory]
    [MemberData(nameof(ThemeFiles))]
    public void Theme_SecondaryAndTertiaryText_MeetWcagContrast45(string fileName)
    {
        var colors = LoadColors(Path.Combine(ThemesDir, fileName));
        var cardBg = colors["NexusFileViewBackground"];
        var statusBg = colors["NexusBackground"];

        string[] cardTextKeys =
        [
            "NexusTextSecondary",
            "NexusTextTertiary",
            "NexusFileItemSecondaryText",
            "NexusFileItemInfoText",
            "NexusDetailsHeaderForeground",
            "NexusPreviewMetadata"
        ];

        foreach (var key in cardTextKeys)
        {
            var fg = AlphaBlend(colors[key], cardBg);
            var ratio = ContrastRatio(fg, cardBg);
            Assert.True(ratio >= 4.5, $"{fileName} {key} contrast {ratio:F2} < 4.5 on NexusFileViewBackground");
        }

        foreach (var key in new[] { "NexusStatusBarText", "NexusStatusBarTextSecondary" })
        {
            var fg = AlphaBlend(colors[key], statusBg);
            var ratio = ContrastRatio(fg, statusBg);
            Assert.True(ratio >= 4.5, $"{fileName} {key} contrast {ratio:F2} < 4.5 on NexusBackground");
        }
    }

    [Theory]
    [MemberData(nameof(ThemeFiles))]
    public void Theme_IconBrushes_MeetWcagContrast30(string fileName)
    {
        var colors = LoadColors(Path.Combine(ThemesDir, fileName));
        var cardBg = colors["NexusFileViewBackground"];

        string[] iconKeys =
        [
            "NexusFolderIcon", "NexusIconImage", "NexusIconVideo", "NexusIconAudio",
            "NexusIconPdf", "NexusIconCode", "NexusIconData", "NexusIconArchive",
            "NexusIconSheet", "NexusIconDatabase", "NexusIconText", "NexusIconBook",
            "NexusIconCertificate", "NexusIconLink", "NexusIconDefault"
        ];

        foreach (var key in iconKeys)
        {
            var fg = AlphaBlend(colors[key], cardBg);
            var ratio = ContrastRatio(fg, cardBg);
            Assert.True(ratio >= 3.0, $"{fileName} {key} contrast {ratio:F2} < 3.0 on NexusFileViewBackground");
        }
    }

    private static Dictionary<string, Color> LoadColors(string path)
    {
        var doc = XDocument.Load(path);
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var dict = new Dictionary<string, Color>(StringComparer.Ordinal);
        foreach (var el in doc.Root!.Elements())
        {
            var key = el.Attribute(x + "Key")?.Value;
            if (string.IsNullOrEmpty(key)) continue;

            var hex = el.Name.LocalName == "SolidColorBrush"
                ? el.Attribute("Color")?.Value
                : el.Name.LocalName == "Color"
                    ? el.Value
                    : null;

            if (!string.IsNullOrEmpty(hex) && Color.TryParse(hex, out var parsed))
                dict[key] = parsed;
        }
        return dict;
    }

    private static Color AlphaBlend(Color fg, Color bg)
    {
        if (fg.A == 255) return fg;
        var a = fg.A / 255.0;
        var r = (byte)Math.Round(fg.R * a + bg.R * (1 - a));
        var g = (byte)Math.Round(fg.G * a + bg.G * (1 - a));
        var b = (byte)Math.Round(fg.B * a + bg.B * (1 - a));
        return Color.FromRgb(r, g, b);
    }

    private static double ContrastRatio(Color a, Color b)
    {
        var l1 = RelativeLuminance(a);
        var l2 = RelativeLuminance(b);
        var lighter = Math.Max(l1, l2);
        var darker = Math.Min(l1, l2);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}
