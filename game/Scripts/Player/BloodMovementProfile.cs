using Godot;

namespace BloodRemake.Player;

/// <summary>
/// Data-only description of the Blood-inspired locomotion model.
/// Original integer constants are kept visible; world scale and Godot-facing
/// dimensions remain deliberately configurable.
/// </summary>
[GlobalClass]
public partial class BloodMovementProfile : Resource
{
    [ExportGroup("Verified Blood 1.21 reference values")]
    [Export(PropertyHint.Range, "1,240,1")]
    public int SimulationHz { get; set; } = 30;

    [Export] public int WalkInput { get; set; } = 1024;
    [Export] public int RunInput { get; set; } = 2048;
    [Export] public int StandingAcceleration { get; set; } = 0x4000;
    [Export] public int CrouchingAcceleration { get; set; } = 0x2000;
    [Export] public int AirDrag { get; set; } = 128;
    [Export] public int GroundDrag { get; set; } = 0x2a00;
    [Export] public int StopThreshold { get; set; } = 0x1000;
    [Export] public int Gravity { get; set; } = 58254;
    [Export] public int JumpVelocity { get; set; } = -0xbaaaa;

    [ExportGroup("Provisional adaptation")]
    [Export(PropertyHint.Range, "0.00001,0.1,0.00001")]
    public float BuildUnitsToGodotUnits { get; set; } = 1.0f / 512.0f;

    [Export(PropertyHint.Range, "0,8,1")]
    public int NearGroundAirControlSteps { get; set; } = 1;

    [Export(PropertyHint.Range, "0,1,0.01")]
    public float HighAirControlFactor { get; set; } = 0.0f;

    [Export(PropertyHint.Range, "0.5,3,0.01")]
    public float StandingHeight { get; set; } = 1.8f;

    [Export(PropertyHint.Range, "0.5,3,0.01")]
    public float CrouchingHeight { get; set; } = 1.2f;

    [Export(PropertyHint.Range, "-1,2,0.01")]
    public float StandingCameraOffset { get; set; } = 0.65f;

    [Export(PropertyHint.Range, "-1,2,0.01")]
    public float CrouchingCameraOffset { get; set; } = 0.10f;

    [Export(PropertyHint.Range, "0.1,30,0.1")]
    public float CrouchTransitionSpeed { get; set; } = 8.0f;

    public float FixedStep => 1.0f / Mathf.Max(1, SimulationHz);
    public float AirRetention => 1.0f - AirDrag / 65536.0f;
    public float GroundRetention => 1.0f - GroundDrag / 65536.0f;

    public float InputAccelerationIncrement(bool running, bool crouching)
    {
        int acceleration = crouching ? CrouchingAcceleration : StandingAcceleration;
        int input = running ? RunInput : WalkInput;
        return (acceleration * input) / 256.0f;
    }

    public float InternalVelocityToGodotPerSecond(float internalVelocity)
        => internalVelocity * SimulationHz / 4096.0f * BuildUnitsToGodotUnits;

    public float GodotPerSecondToInternalVelocity(float godotVelocity)
        => godotVelocity / BuildUnitsToGodotUnits * 4096.0f / SimulationHz;

    public float IdealAxisSpeed(bool running, bool crouching)
    {
        float increment = InputAccelerationIncrement(running, crouching);
        float internalVelocity = increment * AirRetention
            / (1.0f - AirRetention * GroundRetention);
        return InternalVelocityToGodotPerSecond(internalVelocity);
    }
}
