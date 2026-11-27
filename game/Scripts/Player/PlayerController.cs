using Godot;

namespace BloodRemake.Player;

/// <summary>Bridges input/collisions to the preserved prototype or the fixed-step Blood-inspired simulation.</summary>
public partial class PlayerController : CharacterBody3D
{
    public enum MovementMode { Prototype, Blood }

    [ExportGroup("Blood movement")]
    [Export] public BloodMovementProfile? MovementProfile { get; set; }
    [Export] public bool StartWithBloodMovement { get; set; } = true;

    [ExportGroup("Prototype movement (preserved)")]
    [Export(PropertyHint.Range, "0.1,20,0.1")] public float WalkSpeed { get; set; } = 5.0f;
    [Export(PropertyHint.Range, "0.1,30,0.1")] public float SprintSpeed { get; set; } = 8.0f;
    [Export(PropertyHint.Range, "0.1,100,0.1")] public float GroundAcceleration { get; set; } = 30.0f;
    [Export(PropertyHint.Range, "0.1,100,0.1")] public float GroundDeceleration { get; set; } = 35.0f;
    [Export(PropertyHint.Range, "0.1,100,0.1")] public float AirAcceleration { get; set; } = 8.0f;
    [Export(PropertyHint.Range, "0.1,100,0.1")] public float Gravity { get; set; } = 24.0f;
    [Export(PropertyHint.Range, "0.1,30,0.1")] public float JumpVelocity { get; set; } = 8.0f;

    [ExportGroup("CharacterBody3D")]
    [Export(PropertyHint.Range, "0,2,0.01")] public float FloorSnapDistance { get; set; } = 0.3f;
    [Export(PropertyHint.Range, "0,89,0.5")] public float MaxFloorAngleDegrees { get; set; } = 50.0f;

    [ExportGroup("View")]
    [Export(PropertyHint.Range, "0.0001,0.02,0.0001")] public float MouseSensitivity { get; set; } = 0.0025f;
    [Export(PropertyHint.Range, "1,89,0.5")] public float MaxLookPitchDegrees { get; set; } = 88.0f;

    public MovementMode ActiveMode { get; private set; }
    public float HorizontalSpeed => new Vector2(Velocity.X, Velocity.Z).Length();
    public float VerticalSpeed => Velocity.Y;
    public bool IsGrounded => IsOnFloor();
    public bool IsCrouching { get; private set; }
    public float TargetHorizontalSpeed { get; private set; }
    public float AccelerationTimeSeconds { get; private set; }
    public float MovementSimulationHz => ActiveMode == MovementMode.Blood
        ? MovementProfile?.SimulationHz ?? 30
        : Engine.PhysicsTicksPerSecond;
    public string MovementState => BuildMovementState();

    private Node3D _cameraPivot = null!;
    private CollisionShape3D _collisionShape = null!;
    private CapsuleShape3D _capsule = null!;
    private RayCast3D _crouchClearance = null!;
    private BloodMovementSimulation? _bloodSimulation;
    private float _lookPitch;
    private double _bloodAccumulator;
    private bool _jumpQueued;

    public override void _Ready()
    {
        _cameraPivot = GetNode<Node3D>("CameraPivot");
        _collisionShape = GetNode<CollisionShape3D>("CollisionShape3D");
        _capsule = (CapsuleShape3D)_collisionShape.Shape;
        _crouchClearance = GetNode<RayCast3D>("CrouchClearance");
        MotionMode = MotionModeEnum.Grounded;
        UpDirection = Vector3.Up;
        FloorSnapLength = FloorSnapDistance;
        FloorMaxAngle = Mathf.DegToRad(MaxFloorAngleDegrees);

        MovementProfile ??= new BloodMovementProfile();
        _bloodSimulation = new BloodMovementSimulation(MovementProfile);
        _bloodSimulation.Reset(Velocity);
        ActiveMode = StartWithBloodMovement ? MovementMode.Blood : MovementMode.Prototype;
        CaptureMouse();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("release_cursor"))
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event.IsActionPressed("toggle_movement_profile"))
        {
            ToggleMovementMode();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event.IsActionPressed("jump"))
            _jumpQueued = true;
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }
            && Input.MouseMode != Input.MouseModeEnum.Captured)
        {
            CaptureMouse();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event is not InputEventMouseMotion mouseMotion || Input.MouseMode != Input.MouseModeEnum.Captured)
            return;

        RotateY(-mouseMotion.Relative.X * MouseSensitivity);
        float maxPitch = Mathf.DegToRad(MaxLookPitchDegrees);
        _lookPitch = Mathf.Clamp(_lookPitch - mouseMotion.Relative.Y * MouseSensitivity, -maxPitch, maxPitch);
        _cameraPivot.Rotation = new Vector3(_lookPitch, 0.0f, 0.0f);
    }

    public override void _PhysicsProcess(double delta)
    {
        UpdateCrouch((float)delta);
        if (ActiveMode == MovementMode.Blood)
            ProcessBloodMovement(delta);
        else
            ProcessPrototypeMovement((float)delta);
    }

    private void ProcessPrototypeMovement(float delta)
    {
        Vector2 input = Input.GetVector("move_left", "move_right", "move_forward", "move_backward");
        Vector3 direction = Transform.Basis * new Vector3(input.X, 0.0f, input.Y);
        direction.Y = 0.0f;
        direction = direction.Normalized();
        float speed = Input.IsActionPressed("sprint") ? SprintSpeed : WalkSpeed;
        TargetHorizontalSpeed = input.IsZeroApprox() ? 0.0f : speed;
        Vector3 target = direction * speed;
        Vector3 horizontal = new(Velocity.X, 0.0f, Velocity.Z);
        float acceleration = !IsOnFloor() ? AirAcceleration
            : input.IsZeroApprox() ? GroundDeceleration : GroundAcceleration;
        horizontal = horizontal.MoveToward(target, acceleration * delta);
        UpdateAccelerationTimer(TargetHorizontalSpeed, delta);

        float vertical = Velocity.Y;
        if (IsOnFloor())
        {
            if (_jumpQueued) vertical = JumpVelocity;
            else if (vertical < 0.0f) vertical = -0.1f;
        }
        else vertical -= Gravity * delta;

        _jumpQueued = false;
        Velocity = new Vector3(horizontal.X, vertical, horizontal.Z);
        MoveAndSlide();
    }

    private void ProcessBloodMovement(double delta)
    {
        BloodMovementProfile profile = MovementProfile!;
        BloodMovementSimulation simulation = _bloodSimulation!;
        _bloodAccumulator = Mathf.Min(_bloodAccumulator + delta, profile.FixedStep * 4.0);
        Vector2 localInput = ReadRawMovementInput();
        Basis basis = GlobalTransform.Basis;
        Vector3 right = basis.X; right.Y = 0.0f; right = right.Normalized();
        Vector3 forward = basis.Z; forward.Y = 0.0f; forward = forward.Normalized();
        Vector3 wish = right * localInput.X + forward * localInput.Y;
        Vector2 worldInput = new(wish.X, wish.Z);
        bool running = Input.IsActionPressed("sprint");
        bool jumpConsumed = false;
        TargetHorizontalSpeed = localInput.Length() * profile.IdealAxisSpeed(running, IsCrouching);

        while (_bloodAccumulator + 1e-9 >= profile.FixedStep)
        {
            bool jump = _jumpQueued && IsOnFloor() && !jumpConsumed;
            BloodMovementSimulation.StepResult result = simulation.Step(
                worldInput, running, IsCrouching, IsOnFloor(), jump);
            Velocity = result.Velocity;
            _bloodAccumulator -= profile.FixedStep;
            jumpConsumed |= jump;
        }
        if (jumpConsumed) _jumpQueued = false;

        UpdateAccelerationTimer(TargetHorizontalSpeed, (float)delta);
        Velocity = simulation.Velocity;
        Vector2 requestedHorizontal = new(Velocity.X, Velocity.Z);
        MoveAndSlide();
        Vector2 resolvedHorizontal = new(Velocity.X, Velocity.Z);
        if (!requestedHorizontal.IsEqualApprox(resolvedHorizontal))
            simulation.ReconcileHorizontal(Velocity, IsOnFloor());
        if (IsOnFloor() && Velocity.Y <= 0.0f) simulation.Land();
        if (IsOnCeiling()) simulation.HitCeiling();
    }

    private Vector2 ReadRawMovementInput() => new(
        Input.GetActionStrength("move_right") - Input.GetActionStrength("move_left"),
        Input.GetActionStrength("move_backward") - Input.GetActionStrength("move_forward"));

    private void UpdateCrouch(float delta)
    {
        BloodMovementProfile profile = MovementProfile!;
        bool requested = Input.IsActionPressed("crouch");
        if (!requested && IsCrouching)
        {
            _crouchClearance.ForceRaycastUpdate();
            requested = _crouchClearance.IsColliding();
        }
        IsCrouching = requested;
        float targetHeight = IsCrouching ? profile.CrouchingHeight : profile.StandingHeight;
        float oldHeight = _capsule.Height;
        float newHeight = Mathf.MoveToward(oldHeight, targetHeight, profile.CrouchTransitionSpeed * delta);
        float bottomCorrection = (newHeight - oldHeight) * 0.5f;
        _capsule.Height = newHeight;
        _collisionShape.Position += Vector3.Up * bottomCorrection;

        float cameraTarget = IsCrouching ? profile.CrouchingCameraOffset : profile.StandingCameraOffset;
        Vector3 pivot = _cameraPivot.Position;
        pivot.Y = Mathf.MoveToward(pivot.Y, cameraTarget, profile.CrouchTransitionSpeed * delta);
        _cameraPivot.Position = pivot;
        _crouchClearance.Position = _collisionShape.Position + Vector3.Up * (newHeight * 0.5f);
        _crouchClearance.TargetPosition = Vector3.Up * Mathf.Max(0.0f, profile.StandingHeight - newHeight);
    }

    private void ToggleMovementMode()
    {
        ActiveMode = ActiveMode == MovementMode.Blood ? MovementMode.Prototype : MovementMode.Blood;
        _bloodAccumulator = 0.0;
        _bloodSimulation!.Reset(Velocity);
        AccelerationTimeSeconds = 0.0f;
    }

    private void UpdateAccelerationTimer(float target, float delta)
    {
        if (target > 0.0f && HorizontalSpeed < target * 0.9f) AccelerationTimeSeconds += delta;
        else if (target <= 0.0f) AccelerationTimeSeconds = 0.0f;
    }

    private string BuildMovementState()
    {
        string posture = IsCrouching ? "crouched" : IsOnFloor() ? "grounded" : "airborne";
        string gait = Input.IsActionPressed("sprint") ? "running" : "walking";
        return $"{ActiveMode} / {posture} / {gait}";
    }

    public override void _ExitTree()
    {
        if (Input.MouseMode == Input.MouseModeEnum.Captured) Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    private static void CaptureMouse() => Input.MouseMode = Input.MouseModeEnum.Captured;
}
