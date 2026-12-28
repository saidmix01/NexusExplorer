using System.Threading.Channels;
using NexusExplorer.App.ViewModels;
using NexusExplorer.Core.Abstractions;

namespace NexusExplorer.Tests;

public class ToastViewModelTests
{
    private sealed class VirtualClock
    {
        private readonly Channel<TaskCompletionSource> _ticks = Channel.CreateUnbounded<TaskCompletionSource>();

        public async Task DelayAsync(TimeSpan _, CancellationToken ct)
        {
            var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await _ticks.Writer.WriteAsync(tcs, ct);
            using var reg = ct.Register(() => tcs.TrySetCanceled(ct));
            await tcs.Task;
        }

        public async Task AdvanceAsync(TimeSpan duration)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            int steps = (int)(duration.TotalMilliseconds / 100);
            for (int i = 0; i < steps; i++)
            {
                var tcs = await _ticks.Reader.ReadAsync(timeout.Token);
                tcs.TrySetResult();
                await Task.Yield();
            }
        }
    }

    [Fact]
    public async Task Show_WithoutUndo_AutoDismissesAfter6Seconds()
    {
        var clock = new VirtualClock();
        var sut = new ToastViewModel(_ => Task.FromResult(UndoResult.Ok()), clock.DelayAsync);

        sut.Show("1 item permanently deleted");
        Assert.True(sut.IsVisible);
        Assert.False(sut.CanUndo);

        await clock.AdvanceAsync(TimeSpan.FromSeconds(5.9));
        Assert.True(sut.IsVisible);

        await clock.AdvanceAsync(TimeSpan.FromMilliseconds(100));
        Assert.False(sut.IsVisible);
    }

    [Fact]
    public async Task Show_WithUndo_AutoDismissesAfter8Seconds()
    {
        var clock = new VirtualClock();
        var opId = Guid.NewGuid();
        var sut = new ToastViewModel(_ => Task.FromResult(UndoResult.Ok()), clock.DelayAsync);

        sut.Show("3 items moved to Recycle Bin", opId);
        Assert.True(sut.IsVisible);
        Assert.True(sut.CanUndo);

        await clock.AdvanceAsync(TimeSpan.FromSeconds(7.5));
        Assert.True(sut.IsVisible);

        await clock.AdvanceAsync(TimeSpan.FromMilliseconds(500));
        Assert.False(sut.IsVisible);
    }

    [Fact]
    public async Task Show_WhenPausedByPointerOrFocus_DoesNotDismissUntilResumed()
    {
        var clock = new VirtualClock();
        var sut = new ToastViewModel(_ => Task.FromResult(UndoResult.Ok()), clock.DelayAsync);

        sut.Show("Renamed to 'notes.txt'");
        sut.SetPointerOver(true);
        Assert.True(sut.IsPaused);

        await clock.AdvanceAsync(TimeSpan.FromSeconds(10));
        Assert.True(sut.IsVisible);

        sut.SetPointerOver(false);
        Assert.False(sut.IsPaused);

        await clock.AdvanceAsync(TimeSpan.FromSeconds(6));
        Assert.False(sut.IsVisible);
    }

    [Fact]
    public async Task Show_ErrorToast_NeverAutoDismisses()
    {
        var sut = new ToastViewModel(
            _ => Task.FromResult(UndoResult.Ok()),
            (_, _) => throw new InvalidOperationException("Error toast should not start a timer"));

        sut.Show("Access denied", isError: true);

        await Task.Yield();
        Assert.True(sut.IsVisible);
        Assert.True(sut.IsError);
        Assert.False(sut.CanUndo);
    }

    [Fact]
    public void Show_ReplacesPreviousToast()
    {
        var op1 = Guid.NewGuid();
        var op2 = Guid.NewGuid();
        var sut = new ToastViewModel(_ => Task.FromResult(UndoResult.Ok()));

        sut.Show("First", op1);
        sut.Show("Second", op2);

        Assert.True(sut.IsVisible);
        Assert.Equal("Second", sut.Message);
        Assert.Equal(op2, sut.OperationId);
    }

    [Fact]
    public void ClearUndo_HidesUndoButton()
    {
        var sut = new ToastViewModel(_ => Task.FromResult(UndoResult.Ok()));
        sut.Show("Deleted", Guid.NewGuid());
        Assert.True(sut.CanUndo);

        sut.ClearUndo();

        Assert.True(sut.IsVisible);
        Assert.False(sut.CanUndo);
        Assert.Null(sut.OperationId);
    }

    [Fact]
    public async Task UndoCommand_InvokesCallbackWithOperationId_AndDismissesOnSuccess()
    {
        Guid? invokedId = null;
        var opId = Guid.NewGuid();
        var sut = new ToastViewModel(id =>
        {
            invokedId = id;
            return Task.FromResult(UndoResult.Ok());
        });

        sut.Show("Moved 1 item", opId);
        await sut.UndoCommand.ExecuteAsync(null);

        Assert.Equal(opId, invokedId);
        Assert.False(sut.IsVisible);
    }
}
