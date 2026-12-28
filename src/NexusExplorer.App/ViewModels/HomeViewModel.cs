using CommunityToolkit.Mvvm.ComponentModel;

namespace NexusExplorer.App.ViewModels;

/// <summary>
/// ViewModel for the Home virtual location (<c>shell:Home</c>).
/// </summary>
public sealed partial class HomeViewModel : ObservableObject
{
    public Task RefreshAsync(CancellationToken ct = default)
        => Task.CompletedTask;
}
