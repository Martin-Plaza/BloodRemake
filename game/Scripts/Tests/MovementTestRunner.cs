using System;
using Godot;
using BloodRemake.Player;

namespace BloodRemake.Tests;

/// <summary>Small dependency-free executable checks for the pure movement recurrence.</summary>
public partial class MovementTestRunner : Node
{
    private int _failures;

    public override void _Ready() => CallDeferred(MethodName.RunAll);

    private void RunAll()
    {
        BloodMovementProfile profile = new();
        TestAccelerationAndDeceleration(profile);
        TestDiagonalAndCrouch(profile);
        TestHostRateIndependence(profile);
        GD.Print($"Movement tests: {(_failures == 0 ? "PASS" : "FAIL")} ({_failures} failures)");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void TestAccelerationAndDeceleration(BloodMovementProfile profile)
    {
        BloodMovementSimulation simulation = new(profile);
        float ideal = profile.IdealAxisSpeed(running: false, crouching: false);
        int ticksToNinety = 0;
        for (int tick = 1; tick <= 120; tick++)
        {
            simulation.Step(Vector2.Right, false, false, true, false);
            if (ticksToNinety == 0 && simulation.Velocity.X >= ideal * 0.9f)
                ticksToNinety = tick;
        }

        CheckNear("steady walk speed", simulation.Velocity.X, ideal, ideal * 0.02f);
        Check("90% acceleration between 10 and 16 ticks", ticksToNinety is >= 10 and <= 16,
            $"observed {ticksToNinety}");

        int stopTicks = 0;
        float previous = simulation.Velocity.X;
        while (simulation.Velocity.X > 0.0f && stopTicks < 120)
        {
            simulation.Step(Vector2.Zero, false, false, true, false);
            Check("deceleration is monotonic", simulation.Velocity.X <= previous + 0.0001f,
                $"tick {stopTicks}: {previous} -> {simulation.Velocity.X}");
            previous = simulation.Velocity.X;
            stopTicks++;
        }
        Check("walk stop between 20 and 35 ticks", stopTicks is >= 20 and <= 35,
            $"observed {stopTicks}");
    }

    private void TestDiagonalAndCrouch(BloodMovementProfile profile)
    {
        BloodMovementSimulation axial = RunForTicks(profile, Vector2.Right, false, false, 120);
        BloodMovementSimulation diagonal = RunForTicks(profile, Vector2.One, false, false, 120);
        float ratio = diagonal.Velocity.Length() / axial.Velocity.Length();
        CheckNear("diagonal ratio", ratio, Mathf.Sqrt(2.0f), 0.01f);

        BloodMovementSimulation crouched = RunForTicks(profile, Vector2.Right, false, true, 120);
        CheckNear("crouch/stand speed ratio", crouched.Velocity.X / axial.Velocity.X, 0.5f, 0.01f);
    }

    private void TestHostRateIndependence(BloodMovementProfile profile)
    {
        float distance30 = SimulateFromHostRate(profile, 30);
        float distance60 = SimulateFromHostRate(profile, 60);
        float distance144 = SimulateFromHostRate(profile, 144);
        CheckNear("30 vs 60 Hz host distance", distance60, distance30, 0.0001f);
        CheckNear("30 vs 144 Hz host distance", distance144, distance30, 0.0001f);
    }

    private static BloodMovementSimulation RunForTicks(
        BloodMovementProfile profile, Vector2 input, bool running, bool crouching, int ticks)
    {
        BloodMovementSimulation simulation = new(profile);
        for (int tick = 0; tick < ticks; tick++)
            simulation.Step(input, running, crouching, true, false);
        return simulation;
    }

    private static float SimulateFromHostRate(BloodMovementProfile profile, int hostHz)
    {
        BloodMovementSimulation simulation = new(profile);
        double accumulator = 0.0;
        float distance = 0.0f;
        int frames = hostHz * 2;
        for (int frame = 0; frame < frames; frame++)
        {
            accumulator += 1.0 / hostHz;
            while (accumulator + 1e-9 >= profile.FixedStep)
            {
                distance += simulation.Step(Vector2.Right, true, false, true, false).Displacement.X;
                accumulator -= profile.FixedStep;
            }
        }
        return distance;
    }

    private void CheckNear(string name, float actual, float expected, float tolerance)
        => Check(name, Mathf.Abs(actual - expected) <= tolerance,
            $"expected {expected:F6} +/- {tolerance:F6}, got {actual:F6}");

    private void Check(string name, bool condition, string details)
    {
        if (condition)
        {
            GD.Print($"PASS: {name} ({details})");
            return;
        }
        _failures++;
        GD.PushError($"FAIL: {name} ({details})");
    }
}
