using System.Windows;
using SCMJF.Telefonia.App.Services;

namespace SCMJF.Telefonia.App.Tests.Services;

public sealed class WindowBoundsCalculatorTests
{
    [Fact]
    public void CentersPreferredWindowInsideLaptopWorkingArea()
    {
        var result = WindowBoundsCalculator.CenterWithinWorkingArea(
            new Size(1360, 850),
            new Rect(0, 0, 1366, 738),
            8);

        Assert.Equal(new Rect(8, 8, 1350, 722), result);
    }

    [Fact]
    public void PreservesPreferredSizeOnLargerWorkingArea()
    {
        var result = WindowBoundsCalculator.CenterWithinWorkingArea(
            new Size(1360, 850),
            new Rect(0, 0, 1920, 1040),
            8);

        Assert.Equal(new Rect(280, 95, 1360, 850), result);
    }

    [Fact]
    public void CentersCorrectlyOnMonitorWithNegativeCoordinates()
    {
        var result = WindowBoundsCalculator.CenterWithinWorkingArea(
            new Size(1360, 850),
            new Rect(-1920, 0, 1920, 1040),
            8);

        Assert.Equal(new Rect(-1640, 95, 1360, 850), result);
    }

    [Fact]
    public void ClampsOversizedOffscreenWindowIntoWorkingArea()
    {
        var result = WindowBoundsCalculator.ClampToWorkingArea(
            new Rect(-10, -56, 1360, 850),
            new Rect(0, 0, 1366, 738),
            8);

        Assert.Equal(new Rect(8, 8, 1350, 722), result);
    }

    [Fact]
    public void KeepsAlreadyVisibleBoundsUntouchedWithoutMargin()
    {
        var bounds = new Rect(24, 32, 1200, 680);

        var result = WindowBoundsCalculator.ClampToWorkingArea(
            bounds,
            new Rect(0, 0, 1366, 738),
            0);

        Assert.Equal(bounds, result);
    }

    [Fact]
    public void FitsPreferredWindowInsideVerySmallWorkingArea()
    {
        var result = WindowBoundsCalculator.CenterWithinWorkingArea(
            new Size(1360, 850),
            new Rect(0, 0, 800, 600),
            8);

        Assert.Equal(new Rect(8, 8, 784, 584), result);
    }
}
