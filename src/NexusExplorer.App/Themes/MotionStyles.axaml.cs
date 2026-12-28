using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace NexusExplorer.App.Themes;

/// <summary>Every interface animation. Not loaded when the user turned animations off.</summary>
public partial class MotionStyles : Styles
{
    public MotionStyles()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
