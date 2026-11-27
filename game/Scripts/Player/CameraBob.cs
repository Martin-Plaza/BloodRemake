using Godot;

namespace BloodRemake.Player;

/// <summary>Visual-only camera motion; never feeds back into collision or velocity.</summary>
public partial class CameraBob : Camera3D
{
    [Export(PropertyHint.Range, "0,0.2,0.001")]
    public float HorizontalAmplitude { get; set; } = 0.025f;

    [Export(PropertyHint.Range, "0,0.2,0.001")]
    public float VerticalAmplitude { get; set; } = 0.035f;

    [Export(PropertyHint.Range, "0,30,0.1")]
    public float Frequency { get; set; } = 10.0f;

    [Export(PropertyHint.Range, "0.1,20,0.1")]
    public float ReferenceSpeed { get; set; } = 5.5f;

    [Export(PropertyHint.Range, "0.1,30,0.1")]
    public float Smoothing { get; set; } = 14.0f;

    private PlayerController? _player;
    private Vector3 _restPosition;
    private float _phase;

    public override void _Ready()
    {
        _player = GetParent().GetParent<PlayerController>();
        _restPosition = Position;
    }

    public override void _Process(double delta)
    {
        if (_player is null)
            return;

        float speedFactor = Mathf.Clamp(_player.HorizontalSpeed / ReferenceSpeed, 0.0f, 1.5f);
        bool active = _player.IsGrounded && speedFactor > 0.02f;
        if (active)
            _phase += (float)delta * Frequency * speedFactor;

        float crouchScale = _player.IsCrouching ? 0.65f : 1.0f;
        Vector3 target = _restPosition;
        if (active)
        {
            target.X += Mathf.Cos(_phase * 0.5f) * HorizontalAmplitude * speedFactor * crouchScale;
            target.Y += Mathf.Sin(_phase) * VerticalAmplitude * speedFactor * crouchScale;
        }

        Position = Position.Lerp(target, 1.0f - Mathf.Exp(-Smoothing * (float)delta));
    }
}
