using Godot;
using BloodRemake.Player;

namespace BloodRemake.UI;

/// <summary>
/// Read-only presentation of runtime player and engine metrics.
/// </summary>
public partial class DebugHud : CanvasLayer
{
    [Export]
    public NodePath PlayerPath { get; set; } = new("../Player");

    private Label _statsLabel = null!;
    private PlayerController? _player;

    public override void _Ready()
    {
        _statsLabel = GetNode<Label>("%StatsLabel");
        _player = GetNodeOrNull<PlayerController>(PlayerPath)
            ?? GetTree().GetFirstNodeInGroup("player") as PlayerController;
    }

    public override void _Process(double delta)
    {
        if (_player is null || !IsInstanceValid(_player))
        {
            _statsLabel.Text = "FPS prototype\nPlayer: not found";
            return;
        }

        Vector3 position = _player.GlobalPosition;
        _statsLabel.Text =
            $"FPS: {Engine.GetFramesPerSecond()}\n" +
            $"Simulation: {_player.MovementSimulationHz,5:F1} Hz\n" +
            $"State: {_player.MovementState}\n" +
            $"Horizontal: {_player.HorizontalSpeed,7:F3}\n" +
            $"Target:     {_player.TargetHorizontalSpeed,7:F3}\n" +
            $"Vertical:   {_player.VerticalSpeed,7:F3}\n" +
            $"Acceleration time: {_player.AccelerationTimeSeconds,5:F2} s\n" +
            $"Position: {position.X,7:F2}, {position.Y,7:F2}, {position.Z,7:F2}\n" +
            $"On floor: {(_player.IsGrounded ? "yes" : "no")}\n" +
            "F2: compare movement profiles";
    }
}
