using System;
using System.Threading.Tasks;
using NexusExplorer.App.Services.Thumbnails;
using Xunit;

namespace NexusExplorer.Tests;

public class ShellIconTests
{
    [Theory]
    [InlineData(".nexusxyz")]
    [InlineData(".md")]
    [InlineData(".json")]
    [InlineData(".txt")]
    [InlineData(".yml")]
    [InlineData("")]
    public async Task ExtensionIcon_DoesNotReturnBlankGenericSheet(string extension)
    {
        if (!OperatingSystem.IsWindows())
            return;

        // Unknown extension must never report a real associated program
        Assert.False(WindowsShellIconExtractor.HasAssociatedProgram(".nexusxyz"));

        // Extensions without a distinct native icon (or OpenWith.exe) return null so Nexus
        // keeps its own crisp vector/fluent icon instead of a blank Windows sheet.
        var icon = await WindowsShellIconExtractor.GetOrExtractAssociatedIconAsync(extension, 20);
        if (extension is ".nexusxyz" or "")
        {
            Assert.Null(icon);
        }
        else
        {
            // Either null (uses Nexus icon) or a real distinct non-empty icon bitmap
            if (icon is not null)
                Assert.True(icon.PixelSize.Width > 0 && icon.PixelSize.Height > 0);
        }
    }
}
