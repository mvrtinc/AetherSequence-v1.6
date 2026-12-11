using AetherSequence.Art;
using AetherSequence.Core;
using Godot;

namespace AetherSequence.Game;

internal sealed partial class MenuScreen
{
    private partial class Panel
    {
        private int _pointerDown = -1;
        private float _skinTime;
        private Vector2 _pointer;

        private Rect2 ModernRow(int index)
        {
            if (_items is null) return default;
            if (_mode == Mode.Settings)
            {
                int rows = (_items.Count + 1) / 2;
                float step = MathF.Min(30, 330f / Math.Max(1, rows));
                return new Rect2(65 + index / rows * 426, 132 + index % rows * step, 402, step - 3);
            }
            float gap = MathF.Min(43, 280f / Math.Max(1, _items.Count));
            return new Rect2(314, 185 + index * gap, 332, gap - 7);
        }

        internal bool Pointer(InputEvent ev)
        {
            if (_screen is null || _items is null) return false;
            if (ev is InputEventMouseMotion motion) _pointer = (motion.Position - Position) / Scale;
            else if (ev is InputEventMouseButton mouse) _pointer = (mouse.Position - Position) / Scale;
            else return false;
            int hit = -1;
            for (int i = 0; i < _items.Count; i++)
                if (_items[i].Enabled && ModernRow(i).HasPoint(_pointer)) { hit = i; break; }
            if (hit >= 0) _screen.FocusFromPointer(hit);
            if (ev is not InputEventMouseButton button || button.ButtonIndex != MouseButton.Left) return hit >= 0;
            if (button.Pressed) { _pointerDown = hit; return hit >= 0; }
            int down = _pointerDown; _pointerDown = -1;
            if (hit < 0 || hit != down) return down >= 0;
            var item = _items[hit];
            if (item.IsValue && _pointer.X >= ModernRow(hit).End.X - 120)
            {
                item.Shift(_pointer.X > ModernRow(hit).End.X - 44 ? 1 : -1);
                Audio.AudioHooks.UiSelect?.Invoke();
            }
            else if (!item.IsValue) _screen.ActivateFromPointer(hit);
            return true;
        }

        private void DrawCursedPanel()
        {
            if (_items is null) return;
            DrawRect(new Rect2(0, 0, 960, 540), new Color(.025f, .03f, .045f, .96f));
            CursedUi.Image(this, new Rect2(0, 0, 960, 540), "gates/background", new Color(.25f, .27f, .28f, .6f));
            bool settings = _mode == Mode.Settings;
            CursedUi.Frame(this, settings ? new Rect2(32, 28, 896, 477) : new Rect2(238, 42, 484, 458), edge: 24);
            Centered(settings ? "НАСТРОЙКИ" : "ПАУЗА", settings ? 78 : 99, CursedUi.Paper, settings ? 29 : 33);
            Centered(settings ? "ЗВУК · УПРАВЛЕНИЕ · ИНТЕРФЕЙС" : "ВОЗВРАЩЕНИЕ К ПЕЧАТИ", settings ? 102 : 125, CursedUi.Gold, 11);
            if (!settings) Centered(_hint, 153, CursedUi.Muted, 10);
            else
            {
                DrawLine(new Vector2(480, 124), new Vector2(480, 466), new Color(.38f,.28f,.15f,.5f));
                DrawLine(new Vector2(70, 115), new Vector2(890, 115), new Color(.38f,.28f,.15f,.5f));
            }
            for (int i = 0; i < _items.Count; i++)
            {
                var item = _items[i];
                Rect2 box = ModernRow(i);
                bool active = i == _cursor && item.Enabled;
                bool pressed = _pointerDown == i;
                if (!settings)
                {
                    CursedUi.Image(this, pressed ? new Rect2(box.Position + Vector2.Down, box.Size) : box,
                        "gates/button_" + (pressed ? "pressed" : active ? "hover" : "normal"));
                    CenteredAt(item.Label, box.GetCenter().X, box.GetCenter().Y + 5 + (pressed ? 1 : 0),
                        item.Enabled ? active ? CursedUi.Gold : CursedUi.Paper : CursedUi.Muted, 14);
                }
                else
                {
                    if (active) CursedUi.Frame(this, box, "slot-active", 5);
                    else if (i % 2 == 0) DrawRect(box, new Color(.03f,.04f,.05f,.32f));
                    float baseline = box.GetCenter().Y + 4;
                    int fontSize = 11;
                    float maxWidth = item.IsValue ? 256 : 360;
                    while (fontSize > 8 && _font.GetStringSize(item.Label, fontSize: fontSize).X > maxWidth) fontSize--;
                    DrawString(_font, new Vector2(box.Position.X + 13, baseline), item.Label, fontSize: fontSize,
                        modulate: item.Enabled ? CursedUi.Paper : CursedUi.Muted);
                    if (item.IsValue)
                    {
                        CenteredAt("‹", box.End.X - 100, baseline, CursedUi.Gold, 14);
                        CenteredAt(item.ValueText, box.End.X - 58, baseline, active ? CursedUi.Gold : CursedUi.Muted, 11);
                        CenteredAt("›", box.End.X - 17, baseline, CursedUi.Gold, 14);
                    }
                }
                if (active)
                {
                    float pulse = .55f + .15f * MathF.Sin(_skinTime * 3);
                    DrawCircle(new Vector2(box.Position.X - 7, box.GetCenter().Y), 2, new Color(CursedUi.Gold, pulse));
                }
            }
            Centered("МЫШЬ / ↑↓  ВЫБОР     ←→  ЗНАЧЕНИЕ     ENTER  ПОДТВЕРДИТЬ     ESC  НАЗАД", 524, CursedUi.Muted, 9);
        }
    }
}
