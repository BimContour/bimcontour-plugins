using BimContour.UI.State;

namespace BimContour.UI.Core.Tests;

public sealed class StatusBannerStateTests
{
    [Test]
    public async Task From_WithMessage_IsNormal()
    {
        var state = StatusBannerState.From("Готово", isError: false, isBusy: false);

        await Assert.That(state.Kind).IsEqualTo(StatusKind.Normal);
        await Assert.That(state.IsVisible).IsTrue();
        await Assert.That(state.Message).IsEqualTo("Готово");
    }

    [Test]
    public async Task From_ErrorWinsOverBusy()
    {
        var state = StatusBannerState.From("Не удалось", isError: true, isBusy: true);

        await Assert.That(state.Kind).IsEqualTo(StatusKind.Error);
        await Assert.That(state.IsError).IsTrue();
        await Assert.That(state.IsBusy).IsFalse();
    }

    [Test]
    public async Task From_BusyWithoutMessage_IsVisibleBusy()
    {
        var state = StatusBannerState.From(null, isError: false, isBusy: true);

        await Assert.That(state.Kind).IsEqualTo(StatusKind.Busy);
        await Assert.That(state.IsVisible).IsTrue();
        await Assert.That(state.Message).IsEmpty();
    }

    [Test]
    public async Task From_EmptyMessage_IsHidden()
    {
        var state = StatusBannerState.From("   ", isError: false, isBusy: false);

        await Assert.That(state.Kind).IsEqualTo(StatusKind.Empty);
        await Assert.That(state.IsVisible).IsFalse();
    }

    [Test]
    public async Task Create_EmptyWithMessage_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Task.FromResult(StatusBannerState.Create(StatusKind.Empty, "текст")));
    }
}
