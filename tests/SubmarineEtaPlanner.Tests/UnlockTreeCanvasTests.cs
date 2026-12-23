using System.Numerics;
using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class UnlockTreeCanvasTests
{
    [Theory]
    [InlineData(1000, 1, false)]
    [InlineData(1500, 1.5f, false)]
    [InlineData(640, 1, true)]
    [InlineData(780, 1.5f, true)]
    public void MapOneFitsAtBothScalesWithRoomForRingsAndLabels(float width, float scale, bool vertical)
    {
        var layout = new UnlockTreeLayout(12, 8, new Dictionary<uint, UnlockTreePoint>());
        var label = new Vector2(59, 18) * scale;
        var canvas = UnlockTreeCanvas.Fit(layout, width, 700 * scale, scale, new Vector2(20, 18) * scale, Vector2.Zero, label);
        Assert.Equal(vertical, canvas.Vertical);
        Assert.Equal(width, canvas.Size.X);

        var origin = canvas.Center(new(0, 0));
        var end = canvas.Center(new(11, 7));
        var clearance = canvas.Radius + 9 * scale;
        Assert.True(origin.X >= clearance && origin.Y >= clearance);
        Assert.True(canvas.Size.X - end.X >= clearance + (vertical ? 0 : label.X));
        Assert.True(canvas.Size.Y - end.Y >= clearance + (vertical ? label.Y : 0));
        var forward = canvas.Center(new(1, 0)) - origin;
        var sideways = canvas.Center(new(0, 1)) - origin;
        Assert.True((vertical ? forward.Y : forward.X) >= clearance * 2);
        Assert.True((vertical ? sideways.X : sideways.Y) >= clearance * 2);
    }

    [Fact]
    public void VeryNarrowPanelsUseScrollableWidthInsteadOfOverlappingBranches()
    {
        var layout = new UnlockTreeLayout(12, 8, new Dictionary<uint, UnlockTreePoint>());
        var canvas = UnlockTreeCanvas.Fit(layout, 300, 400, 1.5f, new(36, 24), new(110, 24), new(85, 24));
        Assert.True(canvas.Vertical);
        Assert.True(canvas.Size.X > 300);
        Assert.True(canvas.Center(new(0, 0)).X >= 55);
        Assert.True(canvas.Center(new(0, 0)).Y >= 24 + canvas.Radius);
        Assert.True(canvas.Step.X > canvas.Radius * 2);
        Assert.True(canvas.Radius > new Vector2(36, 24).Length() / 2);
    }

    [Fact]
    public void SingleRemainingSectorIsCenteredBetweenTheMapLabels()
    {
        var layout = new UnlockTreeLayout(1, 1, new Dictionary<uint, UnlockTreePoint>());
        var canvas = UnlockTreeCanvas.Fit(layout, 600, 0, 1, new(12, 16), new(80, 16), new(50, 16));
        Assert.Equal(new Vector2(315, canvas.Size.Y / 2), canvas.Center(new(0, 0)));
    }

    [Fact]
    public void RowsMoveCloserBeforeTheTreeScrollsAndSpreadNoFurtherThanTheyRead()
    {
        var layout = new UnlockTreeLayout(12, 8, new Dictionary<uint, UnlockTreePoint>());
        UnlockTreeCanvas Fit(float height) => UnlockTreeCanvas.Fit(layout, 1000, height, 1, new(20, 18), Vector2.Zero, new(59, 18));

        var tight = Fit(430);
        Assert.Equal(430, tight.Size.Y, 1);
        Assert.True(tight.Step.Y >= tight.Radius * 2 + 9);
        Assert.True(Fit(200).Size.Y > 200);

        var tall = Fit(900);
        Assert.Equal(62, tall.Step.Y, 1);
        Assert.Equal(900, tall.Size.Y);
        Assert.Equal(450, (tall.Center(new(0, 0)).Y + tall.Center(new(0, 7)).Y) / 2, 1);
    }

    [Fact]
    public void AFewStepsStayCloseTogetherInTheMiddle()
    {
        var layout = new UnlockTreeLayout(2, 3, new Dictionary<uint, UnlockTreePoint>());
        var canvas = UnlockTreeCanvas.Fit(layout, 1000, 400, 1, new(20, 18), Vector2.Zero, Vector2.Zero);
        Assert.Equal(150, canvas.Step.X);
        Assert.Equal(500, (canvas.Center(new(0, 0)).X + canvas.Center(new(1, 0)).X) / 2, 1);
    }
}
