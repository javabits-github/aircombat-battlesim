using AirCombat.Core.Vectors;
using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The chase camera (W4 - phase 1 of the shared 3D-view concept): the slot geometry (behind +
/// above, widening with speed), the frame-rate-independent exponential follow, the look-ahead
/// lead point, and the guards (a stalled window must not teleport the camera; a degenerate
/// forward reads as north, never NaN).
/// </summary>
public class ChaseCameraTests
{
    private static readonly Vec3 North = new(0, 1, 0);

    // --- The slot geometry ---------------------------------------------------------------------

    [Fact]
    public void Snap_PutsTheCameraBehindAndAboveTheJet()
    {
        var cam = new ChaseCamera();
        var jet = new Vec3(1_000, 2_000, 8_000);

        cam.Snap(jet, North, speedMs: 0.0);

        // At rest: 20 m astern, 6.5 m above, looking at the jet itself (no lead at zero speed).
        Assert.Equal(new Vec3(1_000, 2_000 - 20.0, 8_000 + 6.5), cam.Position);
        Assert.Equal(jet, cam.LookAt);
    }

    [Fact]
    public void Snap_WidensTheSlotWithSpeed()
    {
        var slow = new ChaseCamera();
        var fast = new ChaseCamera();
        var jet = new Vec3(0, 0, 8_000);

        slow.Snap(jet, North, speedMs: 100.0);
        fast.Snap(jet, North, speedMs: 300.0);

        // The fast jet gets the wider frame: further back, higher up.
        Assert.True(fast.Position.Y < slow.Position.Y);
        Assert.True(fast.Position.Z > slow.Position.Z);

        // The exact numbers: back = 20 + 0.055*v, up = 6.5 + 0.016*v.
        Assert.Equal(-20.0 - 0.055 * 300.0, fast.Position.Y, 9);
        Assert.Equal(8_000 + 6.5 + 0.016 * 300.0, fast.Position.Z, 9);
    }

    [Fact]
    public void Snap_FacesTheJetFromBehind()
    {
        var cam = new ChaseCamera();

        // A jet flying east: the camera sits to its west, looking east along the lead point.
        cam.Snap(new Vec3(0, 0, 8_000), new Vec3(1, 0, 0), speedMs: 200.0);

        Assert.True(cam.Position.X < 0.0); // behind (west of) the jet
        Assert.Equal(200.0 * 0.15, cam.LookAt.X, 9); // the lead point: 30 m ahead of the jet
        Assert.Equal(0.0, cam.LookAt.Y, 9);
    }

    // --- The follow ------------------------------------------------------------------------------

    [Fact]
    public void Update_EasesTowardTheNewSlot()
    {
        var cam = new ChaseCamera();
        cam.Snap(new Vec3(0, 0, 8_000), North, speedMs: 0.0);

        // The jet jumps 1 km north; the camera eases after it.
        var target = new Vec3(0, 1_000, 8_000);
        for (var i = 0; i < 300; i++) // 5 s at 60 fps
        {
            cam.Update(target, North, speedMs: 0.0, dt: 1.0 / 60.0);
        }

        // After 5 s the follow (stiffness 6/s) has all but converged: e^(-30) ~ 9e-14.
        var desired = new Vec3(0, 1_000 - 20.0, 8_000 + 6.5);
        var d = cam.Position - desired;
        Assert.True(d.Length < 0.01, $"the camera never caught up: {cam.Position}");
    }

    [Fact]
    public void Update_IsFrameRateIndependent()
    {
        // One 1 s step and sixty 1/60 s steps converge to the same position (the exponential
        // follow composes exactly for a constant target): the view moves the same at any rate.
        var target = new Vec3(0, 5_000, 8_000);

        var coarse = new ChaseCamera();
        coarse.Snap(Vec3.Zero, North, speedMs: 0.0);
        coarse.Update(target, North, speedMs: 0.0, dt: 1.0);

        var fine = new ChaseCamera();
        fine.Snap(Vec3.Zero, North, speedMs: 0.0);
        for (var i = 0; i < 60; i++)
        {
            fine.Update(target, North, speedMs: 0.0, dt: 1.0 / 60.0);
        }

        Assert.Equal(coarse.Position.X, fine.Position.X, 6);
        Assert.Equal(coarse.Position.Y, fine.Position.Y, 6);
        Assert.Equal(coarse.Position.Z, fine.Position.Z, 6);
    }

    [Fact]
    public void Update_WithABadDt_HoldsThePosition()
    {
        var cam = new ChaseCamera();
        cam.Snap(new Vec3(0, 0, 8_000), North, speedMs: 0.0);
        var before = cam.Position;

        cam.Update(new Vec3(0, 9_000, 8_000), North, speedMs: 0.0, dt: double.NaN);
        Assert.Equal(before, cam.Position);

        cam.Update(new Vec3(0, 9_000, 8_000), North, speedMs: 0.0, dt: -1.0);
        Assert.Equal(before, cam.Position);

        cam.Update(new Vec3(0, 9_000, 8_000), North, speedMs: 0.0, dt: 0.0);
        Assert.Equal(before, cam.Position);
    }

    [Fact]
    public void Update_LeadsTheTurn()
    {
        var cam = new ChaseCamera();
        cam.Snap(Vec3.Zero, North, speedMs: 0.0);

        // The jet banks east at speed: the look-at point swings ahead of the nose (the view
        // leads the turn instead of lagging it), while the camera eases around from behind.
        cam.Update(new Vec3(0, 0, 8_000), new Vec3(1, 0, 0), speedMs: 250.0, dt: 1.0 / 60.0);

        Assert.Equal(250.0 * 0.15, cam.LookAt.X, 9); // 37.5 m of lead, east
        Assert.Equal(0.0, cam.LookAt.Y, 9);
    }

    // --- The guards -------------------------------------------------------------------------------

    [Fact]
    public void ADegenerateForward_ReadsAsNorth()
    {
        var cam = new ChaseCamera();

        cam.Snap(Vec3.Zero, Vec3.Zero, speedMs: 0.0); // no direction at all: north, never NaN

        Assert.Equal(new Vec3(0, -20.0, 6.5), cam.Position);
        Assert.All(new[] { cam.Position.X, cam.Position.Y, cam.Position.Z }, v => Assert.False(double.IsNaN(v)));
    }

    [Fact]
    public void ClampAbove_OnlyPushesUp()
    {
        var cam = new ChaseCamera();
        cam.Snap(new Vec3(0, 0, 10.0), North, speedMs: 0.0); // the slot sits at z = 16.5

        cam.ClampAbove(50.0);
        Assert.Equal(50.0, cam.Position.Z, 9); // lifted clear of the ground

        cam.ClampAbove(5.0); // already above: untouched
        Assert.Equal(50.0, cam.Position.Z, 9);

        cam.ClampAbove(double.NaN); // a bad terrain query changes nothing
        Assert.Equal(50.0, cam.Position.Z, 9);
    }

    // --- ForwardFrom ------------------------------------------------------------------------------

    [Fact]
    public void ForwardFrom_RidesHeadingAndPitch()
    {
        // East, level: straight down +X.
        var east = ChaseCamera.ForwardFrom(Math.PI / 2, 0.0);
        Assert.Equal(1.0, east.X, 9);
        Assert.Equal(0.0, east.Y, 9);
        Assert.Equal(0.0, east.Z, 9); // cos(pi/2) ~ 6e-17, not exact zero

        // North, 30 degrees up: no east component, cos(30) north (+Y), half up (+Z) - the
        // formula matches Aircraft.Velocity (FromHeading(heading) * speed: heading 0 = +Y).
        var f = ChaseCamera.ForwardFrom(0.0, Math.PI / 6);
        Assert.Equal(0.0, f.X, 9);
        Assert.Equal(Math.Cos(Math.PI / 6), f.Y, 9);
        Assert.Equal(0.5, f.Z, 9);

        // Level north is straight north: the nose rides the jet's actual flight direction.
        Assert.Equal(new Vec3(0.0, 1.0, 0.0), ChaseCamera.ForwardFrom(0.0, 0.0));

        // The result is a unit vector at every heading/pitch.
        Assert.Equal(1.0, ChaseCamera.ForwardFrom(1.0, -0.3).Length, 9);
    }

    // --- Determinism -------------------------------------------------------------------------------

    [Fact]
    public void TheFollow_IsDeterministic()
    {
        static Vec3[] Run()
        {
            var cam = new ChaseCamera();
            cam.Snap(new Vec3(0, 0, 8_000), North, speedMs: 250.0);
            var path = new Vec3[5];
            var t = new Vec3(0, 2_000, 9_000);
            for (var i = 0; i < 5; i++)
            {
                cam.Update(t, new Vec3(0.3, 0.9, 0.1), speedMs: 250.0 + i, dt: 1.0 / 60.0);
                path[i] = cam.Position;
            }

            return path;
        }

        Assert.Equal(Run(), Run());
    }
}
