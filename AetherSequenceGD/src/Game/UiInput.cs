using Godot;

namespace AetherSequence.Game;

/// <summary>Сохраняет короткие нажатия до конца кадра, даже если клавишу уже отпустили.</summary>
internal sealed partial class UiInput : Node
{
    private static readonly HashSet<Key> Keys = new();
    private static readonly HashSet<MouseButton> Buttons = new();
    public static bool Consume(Key key) => Keys.Remove(key);
    public static bool Consume(MouseButton button) => Buttons.Remove(button);

    public override void _Input(InputEvent ev)
    {
        if (OS.GetCmdlineUserArgs().Contains("--trace-input") && ev is InputEventKey trace)
            Console.WriteLine($"[input] {trace.PhysicalKeycode}/{trace.Keycode} down={trace.Pressed}");
        if (ev is InputEventKey { Pressed: true, Echo: false } key)
        {
            // Навигация поддерживает логический код и физические WASD на любой раскладке.
            if (key.Keycode != Key.None) Keys.Add(key.Keycode);
            if (key.PhysicalKeycode != Key.None) Keys.Add(key.PhysicalKeycode);
        }
        if (ev is InputEventMouseButton { Pressed: true } button) Buttons.Add(button.ButtonIndex);
    }

    // Этот узел имеет ProcessPriority=1000: очистка идёт после экранов.
    public override void _Process(double delta) { Keys.Clear(); Buttons.Clear(); }
    public override void _ExitTree() { Keys.Clear(); Buttons.Clear(); }
}
