using AetherSequence.Art;
using Godot;

namespace AetherSequence.Tests;

internal static class GateMenuTests
{
    public static void Run()
    {
        Check.Group("живое меню: раскладка и попадание мыши");
        foreach (Vector2 viewport in new[] { new Vector2(1920, 1080), new(1280, 720), new(1024, 768), new(2560, 1080), new(720, 1280) })
        {
            float scale = GateMenuLayout.Scale(viewport);
            Vector2 origin = GateMenuLayout.Origin(viewport);
            bool hit = true;
            for (int i = 0; i < 3; i++)
            {
                Vector2 button = GateMenuLayout.Button(i).GetCenter();
                Vector2 portrait = GateMenuLayout.Portrait(i).GetCenter();
                hit &= GateMenuLayout.HitButton(GateMenuLayout.ToDesign(origin + button * scale, viewport)) == i;
                hit &= GateMenuLayout.HitPortrait(GateMenuLayout.ToDesign(origin + portrait * scale, viewport)) == i;
            }
            Check.That($"клики совпадают с картинкой {viewport}", hit);
            Check.That($"весь экран меню помещается {viewport}", origin.X >= 0 && origin.Y >= 0
                && origin.X + 960 * scale <= viewport.X + .01f && origin.Y + 540 * scale <= viewport.Y + .01f);
        }
        Check.That("промежутки между кнопками не активируют команды",
            GateMenuLayout.HitButton(new Vector2(100, 230)) == -1 && GateMenuLayout.HitButton(new Vector2(800, 200)) == -1);
        bool separate = true;
        for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++)
        {
            separate &= !GateMenuLayout.Button(i).Intersects(GateMenuLayout.Portrait(j));
            if (i != j) separate &= !GateMenuLayout.Button(i).Intersects(GateMenuLayout.Button(j))
                && !GateMenuLayout.Portrait(i).Intersects(GateMenuLayout.Portrait(j));
        }
        Check.That("кнопки и портреты не перекрывают друг друга", separate);
        bool rejected = false;
        try { GateMenuLayout.Scale(new Vector2(0, 540)); }
        catch (ArgumentOutOfRangeException) { rejected = true; }
        Check.That("нулевой вьюпорт не даёт бесконечные координаты", rejected);
    }
}
