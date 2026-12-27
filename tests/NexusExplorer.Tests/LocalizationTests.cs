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
        var previousCulture = Strings.Culture;
        try
        {
            Strings.Culture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("Show Nexus Explorer", Strings.ShowNexusExplorer);
            Assert.Equal("Settings", Strings.Settings);
            Assert.Equal("Exit", Strings.Exit);

            Strings.Culture = CultureInfo.GetCultureInfo("es-ES");
            Assert.Equal("Mostrar Nexus Explorer", Strings.ShowNexusExplorer);
            Assert.Equal("Configuración", Strings.Settings);
            Assert.Equal("Salir", Strings.Exit);
        }
        finally
        {
            Strings.Culture = previousCulture;
        }
    }

    [Fact]
    public async Task SessionPersistence_RoundTrip_WorksUnderEsCoCulture()
    {
        var prevCulture = CultureInfo.CurrentCulture;
        var prevUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            var esCo = CultureInfo.GetCultureInfo("es-CO");
            CultureInfo.CurrentCulture = esCo;
            CultureInfo.CurrentUICulture = esCo;

            var service = new StatePersistenceService(NullLogger<StatePersistenceService>.Instance);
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
            CultureInfo.CurrentCulture = prevCulture;
            CultureInfo.CurrentUICulture = prevUiCulture;
        }
    }
}
