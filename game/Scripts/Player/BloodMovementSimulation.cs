using Godot;

namespace BloodRemake.Player;

/// <summary>
/// Fixed-step, engine-independent movement state. It owns no Node, input,
/// camera or collision query, which makes the recurrence directly testable.
/// </summary>
public sealed class BloodMovementSimulation
{
    public readonly record struct StepResult(Vector3 Velocity, Vector3 Displacement);

    private readonly BloodMovementProfile _profile;
    private Vector2 _horizontalInternal;
    private float _verticalInternal;
    private Vector3 _currentVelocity;
    private int _airborneSteps;

    public BloodMovementSimulation(BloodMovementProfile profile) => _profile = profile;

    public Vector3 Velocity => _currentVelocity;

    public StepResult Step(Vector2 worldInput, bool running, bool crouching, bool grounded, bool jump)
    {
        if (grounded)
            _airborneSteps = 0;
        else
            _airborneSteps++;

        float control = grounded || _airborneSteps <= _profile.NearGroundAirControlSteps
            ? 1.0f
            : _profile.HighAirControlFactor;
        float increment = _profile.InputAccelerationIncrement(running, crouching) * control;
        _horizontalInternal += worldInput * increment;

        _horizontalInternal *= _profile.AirRetention;
        Vector2 movementHorizontal = _horizontalInternal;

        if (grounded)
        {
            _horizontalInternal *= _profile.GroundRetention;
            if (Mathf.Abs(_horizontalInternal.X) < _profile.StopThreshold)
                _horizontalInternal.X = 0.0f;
            if (Mathf.Abs(_horizontalInternal.Y) < _profile.StopThreshold)
                _horizontalInternal.Y = 0.0f;
        }

        if (grounded)
        {
            _verticalInternal = jump ? _profile.JumpVelocity : 0.0f;
        }
        else
        {
            _verticalInternal -= _verticalInternal * _profile.AirDrag / 65536.0f;
            _verticalInternal += _profile.Gravity;
        }

        _currentVelocity = new Vector3(
            _profile.InternalVelocityToGodotPerSecond(movementHorizontal.X),
            -_profile.InternalVelocityToGodotPerSecond(_verticalInternal),
            _profile.InternalVelocityToGodotPerSecond(movementHorizontal.Y));
        return new StepResult(_currentVelocity, _currentVelocity * _profile.FixedStep);
    }

    public void ReconcileHorizontal(Vector3 godotVelocity, bool grounded)
    {
        _horizontalInternal = new Vector2(
            _profile.GodotPerSecondToInternalVelocity(godotVelocity.X),
            _profile.GodotPerSecondToInternalVelocity(godotVelocity.Z));
        if (grounded)
            _horizontalInternal *= _profile.GroundRetention;
        _currentVelocity.X = godotVelocity.X;
        _currentVelocity.Z = godotVelocity.Z;
    }

    public void Land()
    {
        _verticalInternal = 0.0f;
        _currentVelocity.Y = 0.0f;
    }

    public void HitCeiling()
    {
        if (_verticalInternal < 0.0f)
            _verticalInternal = 0.0f;
        if (_currentVelocity.Y > 0.0f)
            _currentVelocity.Y = 0.0f;
    }

    public void Reset(Vector3 godotVelocity)
    {
        ReconcileHorizontal(godotVelocity, grounded: false);
        _verticalInternal = -_profile.GodotPerSecondToInternalVelocity(godotVelocity.Y);
        _currentVelocity = godotVelocity;
        _airborneSteps = 0;
    }
}
