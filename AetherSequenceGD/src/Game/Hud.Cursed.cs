using AetherSequence.Art;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using Godot;

namespace AetherSequence.Game;

internal sealed partial class Hud
{
    private void DrawMageDock(PlayerLogic player)
    {
        if (player.Class != PlayerClass.Mage) return;
        float width = HudLayout.VitalsWidth(ViewW);
        Rect2 box = new(48, 96, width, 68);
        CursedUi.Frame(this, box, edge: 8);
        SpellDef? spell = player.Buffer?.PendingSpell ?? player.LastCast;
        if (spell is null)
        {
            CursedUi.Image(this, new Rect2(56, 104, 48, 48), "cursed/talent-arcane");
            Text(new Vector2(114, 119), "СОБЕРИ КОМБИНАЦИЮ", CursedUi.Paper, 10);
            Text(new Vector2(114, 140), "1–6: РУНЫ · N: ВЫПУСК", CursedUi.Muted, 9);
            return;
        }
        var frame = SpellSheets.Frame(spell.SheetKey, .5f);
        if (frame is not null) DrawTextureRect(frame, new Rect2(54, 102, 54, 54), false);
        int size = 11;
        while (size > 8 && _font.GetStringSize(spell.Name, fontSize: size).X > width - 76) size--;
        Text(new Vector2(114, 117), spell.Name, CursedUi.Paper, size);
        string keys = spell.Fusion ? "СЛИЯНИЕ" : string.Join(" → ", spell.Combo.Select(c => ("FWAEDL".IndexOf(c) + 1).ToString()));
        Text(new Vector2(114, 135), keys, CursedUi.Gold, 10);
        bool blocked = player.Buffer?.PaymentBlocked == true;
        Text(new Vector2(114, 151), blocked ? "НЕ ХВАТАЕТ МАНЫ · РУНЫ СОХРАНЕНЫ" : player.Buffer?.HasPending == true ? "ГОТОВО К ВЫПУСКУ" : "ПОСЛЕДНЕЕ ЗАКЛИНАНИЕ", blocked ? Palette.Danger : CursedUi.Muted, 8);
    }

    private void DrawSamuraiIcons(PlayerLogic player)
    {
        if (player.Class != PlayerClass.Samurai) return;
        string[] names = { "slash", "echo", "ultimate" };
        string[] keys = { "SPACE", "R", "V" };
        for (int i = 0; i < 3; i++)
        {
            Rect2 box = new(48 + i * 56, 223, 42, 42);
            bool ready = i == 0 ? player.Samurai.CanDash : (i == 1 ? player.Samurai.EchoCooldownLeft <= 0 : player.Samurai.UltReady);
            CursedUi.Frame(this, box, ready ? "slot-active" : "slot", 6);
            CursedUi.Image(this, box.Grow(-5), "cursed/icon-" + names[i], new Color(1, 1, 1, ready ? 1 : .35f));
            CenteredText(new Vector2(box.GetCenter().X, 278), keys[i], CursedUi.Muted, 8);
        }
    }
}
