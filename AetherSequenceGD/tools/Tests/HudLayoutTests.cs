using AetherSequence.Core;

namespace AetherSequence.Tests;

internal static class HudLayoutTests
{
    public static void Run()
    {
        Check.Group("HUD: границы при масштабе и размере окна");
        int failures = 0;
        foreach (var size in new[] { (960f, 540f), (1280f, 720f), (1920f, 1080f), (800f, 750f) })
        foreach (float scale in new[] { 0.8f, 1f, 1.4f })
        foreach (bool fit in new[] { false, true })
        {
            var l = HudLayout.Compute(size.Item1, size.Item2, scale, fit);
            if (!Check.Near(l.Width * l.Scale, size.Item1) || !Check.Near(l.Height * l.Scale, size.Item2)) failures++;
            if (48f - 22f - 17f < 0f || 48f + HudLayout.VitalsWidth(l.Width) >= l.Width) failures++;
        }
        Check.That("углы раскладки совпадают с viewport во всех 24 вариантах", failures == 0);
        var small = HudLayout.Compute(1280f, 720f, 0.8f, true);
        var large = HudLayout.Compute(1280f, 720f, 1.4f, true);
        Check.That("увеличение действительно увеличивает элементы", large.Scale > small.Scale);
        Check.That("раскладка освобождает края при увеличении", large.Width < small.Width && large.Height < small.Height);
        var native = HudLayout.Compute(1920, 1080, 1, false);
        Check.That("режим без растяжения использует реальные границы", native.Scale == 1 && native.Width == 1920 && native.Height == 1080);
    }
}
