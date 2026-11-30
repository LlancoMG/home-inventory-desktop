using System.Windows.Input;
using HomeInventory.Desktop.Presentation;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class Scene3DCameraMotionTests
{
    [Fact]
    public void Press_OnlyAcceptsNavigationKeys()
    {
        var motion = new Scene3DCameraMotion();

        Assert.False(motion.Press(Key.F));
        Assert.False(motion.Press(Key.Space));
        Assert.False(motion.HasKeys);

        foreach (var key in new[] { Key.W, Key.S, Key.A, Key.D, Key.Q, Key.E })
        {
            Assert.True(motion.Press(key));
        }

        Assert.True(motion.HasKeys);
        Assert.True(motion.Release(Key.W));
        Assert.False(motion.Release(Key.W));
    }

    [Fact]
    public void Advance_WithoutKeys_ReturnsAnEmptyStep()
    {
        var motion = new Scene3DCameraMotion();

        var step = motion.Advance(0.016, fast: false);

        Assert.False(step.IsActive);
        Assert.False(step.HasMovement);
        Assert.False(step.HasOrbit);
        Assert.False(motion.IsSettling);
    }

    [Fact]
    public void Advance_HoldingForward_RampsUpAndConvergesToTheCruiseSpeed()
    {
        var motion = new Scene3DCameraMotion();
        motion.Press(Key.W);

        var first = motion.Advance(0.016, fast: false);
        var second = motion.Advance(0.016, fast: false);

        Assert.True(first.ForwardCentimeters > 0);
        Assert.True(second.ForwardCentimeters > first.ForwardCentimeters);

        var cruise = AdvanceMany(motion, ticks: 120);
        Assert.Equal(
            Scene3DCameraMotion.move_speed_centimeters_per_second * 0.016,
            cruise.ForwardCentimeters,
            precision: 2);
        Assert.Equal(0.0, cruise.RightCentimeters);
        Assert.Equal(0.0, cruise.OrbitDegrees);
    }

    [Fact]
    public void Advance_ReleasingTheKey_DecaysToZeroAndStops()
    {
        var motion = new Scene3DCameraMotion();
        motion.Press(Key.W);
        AdvanceMany(motion, ticks: 120);
        motion.Release(Key.W);

        var first = motion.Advance(0.016, fast: false);
        Assert.True(first.ForwardCentimeters > 0);
        Assert.True(motion.IsSettling);

        Scene3DCameraStep? last = null;
        for (var i = 0; i < 60; i++)
        {
            last = motion.Advance(0.016, fast: false);
        }

        Assert.False(motion.IsSettling);
        Assert.NotNull(last);
        Assert.False(last.Value.IsActive);
    }

    [Fact]
    public void Advance_DiagonalMovement_KeepsTheCruiseSpeed()
    {
        var motion = new Scene3DCameraMotion();
        motion.Press(Key.W);
        motion.Press(Key.D);

        var step = AdvanceMany(motion, ticks: 120);
        var speed = Math.Sqrt(
            (step.ForwardCentimeters * step.ForwardCentimeters)
            + (step.RightCentimeters * step.RightCentimeters));

        Assert.Equal(
            Scene3DCameraMotion.move_speed_centimeters_per_second * 0.016,
            speed,
            precision: 2);
        Assert.Equal(step.ForwardCentimeters, step.RightCentimeters, precision: 3);
    }

    [Fact]
    public void Advance_QAndE_OrbitInOppositeDirections()
    {
        var left = new Scene3DCameraMotion();
        left.Press(Key.Q);
        var left_step = AdvanceMany(left, ticks: 120);

        var right = new Scene3DCameraMotion();
        right.Press(Key.E);
        var right_step = AdvanceMany(right, ticks: 120);

        Assert.True(left_step.OrbitDegrees > 0);
        Assert.True(right_step.OrbitDegrees < 0);
        Assert.Equal(left_step.OrbitDegrees, -right_step.OrbitDegrees, precision: 3);
        Assert.Equal(
            Scene3DCameraMotion.orbit_speed_degrees_per_second * 0.016,
            left_step.OrbitDegrees,
            precision: 2);
    }

    [Fact]
    public void Advance_Fast_MultipliesMovementAndOrbit()
    {
        var normal = new Scene3DCameraMotion();
        normal.Press(Key.W);
        normal.Press(Key.Q);
        var normal_step = AdvanceMany(normal, ticks: 120);

        var fast = new Scene3DCameraMotion();
        fast.Press(Key.W);
        fast.Press(Key.Q);
        var fast_step = AdvanceMany(fast, ticks: 120, fast: true);

        Assert.Equal(
            Scene3DCameraMotion.fast_move_multiplier,
            fast_step.ForwardCentimeters / normal_step.ForwardCentimeters,
            precision: 3);
        Assert.Equal(
            Scene3DCameraMotion.fast_orbit_multiplier,
            fast_step.OrbitDegrees / normal_step.OrbitDegrees,
            precision: 3);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(-1)]
    public void Advance_ClampsTheElapsedTime(double elapsed_seconds)
    {
        var motion = new Scene3DCameraMotion();
        motion.Press(Key.W);
        AdvanceMany(motion, ticks: 120);

        var step = motion.Advance(elapsed_seconds, fast: false);

        var expected = elapsed_seconds > 0
            ? Scene3DCameraMotion.move_speed_centimeters_per_second
                * Scene3DCameraMotion.maximum_elapsed_seconds
            : 0;
        Assert.Equal(expected, step.ForwardCentimeters, precision: 1);
    }

    [Fact]
    public void Advance_WithANonFiniteElapsedTime_ReturnsAnEmptyStep()
    {
        var motion = new Scene3DCameraMotion();
        motion.Press(Key.W);
        AdvanceMany(motion, ticks: 120);

        var step = motion.Advance(double.NaN, fast: false);

        Assert.False(step.IsActive);
    }

    [Fact]
    public void Reset_ForgetsKeysAndVelocity()
    {
        var motion = new Scene3DCameraMotion();
        motion.Press(Key.W);
        AdvanceMany(motion, ticks: 30);

        motion.Reset();

        Assert.False(motion.HasKeys);
        Assert.False(motion.IsSettling);
        Assert.False(motion.Advance(0.016, fast: false).IsActive);
    }

    [Fact]
    public void OppositeKeys_CancelEachOther()
    {
        var motion = new Scene3DCameraMotion();
        motion.Press(Key.W);
        motion.Press(Key.S);
        motion.Press(Key.Q);
        motion.Press(Key.E);

        var step = AdvanceMany(motion, ticks: 20);

        Assert.False(step.IsActive);
    }

    private static Scene3DCameraStep AdvanceMany(
        Scene3DCameraMotion motion,
        int ticks,
        bool fast = false)
    {
        var step = new Scene3DCameraStep();
        for (var i = 0; i < ticks; i++)
        {
            step = motion.Advance(0.016, fast);
        }

        return step;
    }
}
