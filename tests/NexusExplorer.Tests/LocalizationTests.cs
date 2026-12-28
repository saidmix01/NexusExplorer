using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using NexusExplorer.App.Resources;
using NexusExplorer.Core.Models;
using NexusExplorer.Infrastructure.Persistence;
using Xunit;

namespace NexusExplorer.Tests;

public partial class LocalizationTests
{
    private static string ResourcesDir
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "NexusExplorer.slnx")))
                dir = dir.Parent;
            Assert.NotNull(dir);
            return Path.Combine(dir!.FullName, "src", "NexusExplorer.App", "Resources");
        }
    }

    private static Dictionary<string, string> LoadResx(string fileName)
    {
        var doc = XDocument.Load(Path.Combine(ResourcesDir, fileName));
        return doc.Root!
            .Elements("data")
            .ToDictionary(
                e => e.Attribute("name")!.Value,
                e => e.Element("value")?.Value ?? string.Empty);
    }

    [GeneratedRegex(@"\{(\d+)(?:,[^}]*)?(?::[^}]*)?\}")]
    private static partial Regex PlaceholderRegex();

    private static IReadOnlyList<string> ExtractPlaceholders(string text)
        => PlaceholderRegex()
            .Matches(text)
            .Select(m => m.Groups[1].Value)
            .Distinct()
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

    [Fact]
    public void ResxFiles_HaveIdenticalKeysAndPlaceholders()
    {
        var en = LoadResx("Strings.resx");
        var es = LoadResx("Strings.es.resx");

        var missingInEs = en.Keys.Except(es.Keys).ToList();
        var extraInEs = es.Keys.Except(en.Keys).ToList();

        Assert.True(missingInEs.Count == 0, $"Missing in Strings.es.resx: {string.Join(", ", missingInEs)}");
        Assert.True(extraInEs.Count == 0, $"Extra in Strings.es.resx: {string.Join(", ", extraInEs)}");

        foreach (var (key, enValue) in en)
        {
            var esValue = es[key];
            Assert.False(string.IsNullOrWhiteSpace(enValue), $"Empty English value for '{key}'");
            Assert.False(string.IsNullOrWhiteSpace(esValue), $"Empty Spanish value for '{key}'");

            var enPlaceholders = ExtractPlaceholders(enValue);
            var esPlaceholders = ExtractPlaceholders(esValue);
            Assert.Equal(enPlaceholders, esPlaceholders);
        }
    }

    [Fact]
    public void Strings_ResolvesBothEnglishAndSpanish()
    {
        var en = CultureInfo.GetCultureInfo("en-US");
        Assert.Equal("Show Nexus Explorer", Strings.ResourceManager.GetString(nameof(Strings.ShowNexusExplorer), en));
        Assert.Equal("Settings", Strings.ResourceManager.GetString(nameof(Strings.Settings), en));
        Assert.Equal("Exit", Strings.ResourceManager.GetString(nameof(Strings.Exit), en));

        var es = CultureInfo.GetCultureInfo("es-ES");
        Assert.Equal("Mostrar Nexus Explorer", Strings.ResourceManager.GetString(nameof(Strings.ShowNexusExplorer), es));
        Assert.Equal("Configuración", Strings.ResourceManager.GetString(nameof(Strings.Settings), es));
        Assert.Equal("Salir", Strings.ResourceManager.GetString(nameof(Strings.Exit), es));
    }

    [Fact]
    public async Task SessionPersistence_RoundTrip_WorksUnderEsCoCulture()
    {
        var prevCulture = CultureInfo.CurrentCulture;
        var prevUiCulture = CultureInfo.CurrentUICulture;
        // Isolated folder: the default one holds the user's real tabs, favorites and settings.
        var stateDir = Path.Combine(Path.GetTempPath(), $"NexusStateTest_{Guid.NewGuid():N}");
        try
        {
            var esCo = CultureInfo.GetCultureInfo("es-CO");
            CultureInfo.CurrentCulture = esCo;
            CultureInfo.CurrentUICulture = esCo;

            var service = new StatePersistenceService(NullLogger<StatePersistenceService>.Instance, stateDir);
            var state = new AppState
            {
                Preferences = new UserPreferences
                {
                    Theme = ThemeMode.System,
                    Accent = AccentColor.Teal,
                    Language = AppLanguage.Spanish,
                    IconZoomLevel = 62.5,
                    ShowColorColumn = true
                },
                Tabs =
                [
                    new TabState
                    {
                        CurrentPath = "C:\\Users\\Test",
                        Title = "Test",
                        SplitRatio = 0.65
                    }
                ],
                ActiveTabIndex = 0
            };

            await service.SaveAsync(state);
            var loaded = await service.LoadAsync();

            Assert.NotNull(loaded);
            Assert.Equal(AppLanguage.Spanish, loaded!.Preferences.Language);
            Assert.Equal(AccentColor.Teal, loaded.Preferences.Accent);
            Assert.Equal(62.5, loaded.Preferences.IconZoomLevel);
            Assert.Equal(0.65, loaded.Tabs[0].SplitRatio);
        }
        finally
        {
            if (Directory.Exists(stateDir))
                Directory.Delete(stateDir, recursive: true);
            CultureInfo.CurrentCulture = prevCulture;
            CultureInfo.CurrentUICulture = prevUiCulture;
        }
    }

    [Fact]
    public void Views_HaveNoHardcodedEnglishUiStrings()
    {
        var viewsDir = Path.GetFullPath(Path.Combine(ResourcesDir, "..", "Views"));
        var axamlFiles = Directory.GetFiles(viewsDir, "*.axaml", SearchOption.AllDirectories)
            .Append(Path.GetFullPath(Path.Combine(ResourcesDir, "..", "App.axaml")))
            .Where(File.Exists);

        // Short allowlist for proper nouns / non-translatable literals
        var allowlist = new HashSet<string>(StringComparer.Ordinal)
        {
            "Nexus Explorer",
            "Height",
            "Terminal"
        };

        var attrRegex = new Regex(
            @"(?:Text|Content|Header|ToolTip\.Tip|Watermark|AutomationProperties\.Name)=""([A-Za-z][^""{]*)""",
            RegexOptions.Compiled);

        var violations = new List<string>();
        foreach (var file in axamlFiles)
        {
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                foreach (Match m in attrRegex.Matches(lines[i]))
                {
                    var val = m.Groups[1].Value;
                    if (!allowlist.Contains(val))
                        violations.Add($"{Path.GetFileName(file)}:{i + 1}: {m.Value}");
                }
            }
        }

        Assert.True(violations.Count == 0, "Hardcoded English strings found in XAML:\n" + string.Join("\n", violations));
    }

    [Fact]
    public void ViewModels_DoNotAssignHardcodedStringsToStatusErrorOrConfirmations()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "NexusExplorer.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);

        var vmDir = Path.Combine(dir!.FullName, "src", "NexusExplorer.App", "ViewModels");
        var vmFiles = Directory.GetFiles(vmDir, "*.cs");

        var assignmentRegex = new Regex(
            @"(?:StatusText|ErrorMessage|DeleteConfirmationMessage|CloseConfirmationMessage|ConflictMessage|ConflictSourceInfo|ConflictDestinationInfo|GroupDialogError)\s*=\s*\$?""([^""]+)""",
            RegexOptions.Compiled);

        var violations = new List<string>();
        foreach (var file in vmFiles)
        {
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                var match = assignmentRegex.Match(line);
                if (!match.Success) continue;
                var literal = Regex.Replace(match.Groups[1].Value, @"\{[^}]*\}", string.Empty);
                if (Regex.IsMatch(literal, @"[A-Za-z]{2,}"))
                    violations.Add($"{Path.GetFileName(file)}:{i + 1}: {line.Trim()}");
            }
        }

        Assert.True(
            violations.Count == 0,
            "Hardcoded string literals assigned to StatusText/ErrorMessage/confirmations in ViewModels:\n"
            + string.Join("\n", violations));
    }

    [Fact]
    public void VirtualPathDisplayHelper_ReturnsLocalizedNames()
    {
        var es = CultureInfo.GetCultureInfo("es-ES");
        Assert.Equal("Este equipo", NexusExplorer.App.Helpers.VirtualPathDisplayHelper.GetDisplayName(VirtualPaths.ThisPC, es));
        Assert.Equal("Red", NexusExplorer.App.Helpers.VirtualPathDisplayHelper.GetDisplayName(VirtualPaths.Network, es));
        Assert.Equal("Papelera", NexusExplorer.App.Helpers.VirtualPathDisplayHelper.GetDisplayName(VirtualPaths.RecycleBin, es));
        Assert.Equal("Este equipo", NexusExplorer.App.Helpers.VirtualPathDisplayHelper.GetTabDisplayTitle(new TabItem(VirtualPaths.ThisPC), es));

        var en = CultureInfo.GetCultureInfo("en-US");
        Assert.Equal("This PC", NexusExplorer.App.Helpers.VirtualPathDisplayHelper.GetDisplayName(VirtualPaths.ThisPC, en));
        Assert.Equal("Network", NexusExplorer.App.Helpers.VirtualPathDisplayHelper.GetDisplayName(VirtualPaths.Network, en));
        Assert.Equal("Recycle Bin", NexusExplorer.App.Helpers.VirtualPathDisplayHelper.GetDisplayName(VirtualPaths.RecycleBin, en));
        Assert.Equal("This PC", NexusExplorer.App.Helpers.VirtualPathDisplayHelper.GetTabDisplayTitle(new TabItem(VirtualPaths.ThisPC), en));
    }
}
