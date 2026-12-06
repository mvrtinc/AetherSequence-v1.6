using Godot;

namespace AetherSequence.Core;

/// <summary>Код мыши не пересекается со специальными клавишами Godot (4194304+).</summary>
internal static class BindingCode
{
    private const int MouseBase = 1 << 28;
    private const int LegacyMouseBase = 4194000;
    public static int EncodeMouse(MouseButton button) => MouseBase + (int)button;

    public static bool TryDecode(int code, out Key key, out MouseButton mouse)
    {
        key = Key.None;
        mouse = MouseButton.None;
        foreach (int start in new[] { MouseBase, LegacyMouseBase })
        {
            int value = code - start;
            if (value > 0 && value <= (int)MouseButton.Xbutton2)
            {
                mouse = (MouseButton)value;
                return true;
            }
        }
        if (code <= 0 || (code >= 0x110000 && !Enum.IsDefined((Key)code))) return false;
        key = (Key)code;
        return true;
    }
}
