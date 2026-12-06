using AetherSequence.Core;
using Godot;

namespace AetherSequence.Game;

/// <summary>Граница сохранённых кодов и InputMap, общая для запуска и проверок.</summary>
internal static class KeyBindings
{
    public static void Apply(IReadOnlyDictionary<string, string> bindings)
    {
        foreach (var (action, encoded) in bindings)
        {
            if (!InputMap.HasAction(action) || string.IsNullOrWhiteSpace(encoded) || encoded.Trim() == "-") continue;
            var events = new List<InputEvent>();
            foreach (string part in encoded.Split(','))
            {
                if (!int.TryParse(part.Trim(), out int code) || !BindingCode.TryDecode(code, out Key key, out MouseButton mouse)) continue;
                events.Add(mouse != MouseButton.None
                    ? new InputEventMouseButton { ButtonIndex = mouse }
                    : new InputEventKey { PhysicalKeycode = key });
            }
            if (events.Count == 0) continue;
            InputMap.ActionEraseEvents(action);
            foreach (InputEvent ev in events) { InputMap.ActionAddEvent(action, ev); ev.Dispose(); }
        }
    }
}
