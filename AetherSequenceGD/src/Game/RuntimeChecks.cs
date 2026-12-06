using Godot;
using AetherSequence.Art;

namespace AetherSequence.Game;

/// <summary>Проверки нативных текстур: запуск с --headless -- --test-assets.</summary>
internal static class RuntimeChecks
{
    public static void Run(SceneTree tree)
    {
        try
        {
            if (Assets.TryLoadSolidFx("__missing_test_asset__.png") is not null)
                throw new InvalidOperationException("Отсутствующий ассет должен вернуть null");
            using Image image = Image.CreateEmpty(4, 1, false, Image.Format.Rgba8);
            image.SetPixel(0, 0, new Color(1, 0, 0, 0));
            image.SetPixel(1, 0, new Color(1, 0, 0, 50f / 255));
            image.SetPixel(2, 0, new Color(1, 0, 0, 100f / 255));
            image.SetPixel(3, 0, new Color(1, 0, 0, 150f / 255));
            Assets.NormalizeAlpha(image);
            for (int x = 0; x < 4; x++)
                if (MathF.Abs(image.GetPixel(x, 0).A - x / 3f) > 0.005f)
                    throw new InvalidOperationException("Пропорции прозрачности потеряны");
            Assets.NormalizeAlpha(image);
            if (MathF.Abs(image.GetPixel(1, 0).A - 1f / 3) > 0.005f)
                throw new InvalidOperationException("Повторная нормализация изменила альфу");
            // Опциональные файлы могут отсутствовать, но имеющаяся картинка не должна
            // загружаться в GPU заново на каждом кадре HUD или эффекта.
            ImageTexture? icon = Assets.TryLoadUi("rune_fire.png");
            ImageTexture? glow = Assets.TryLoadFx("glow.png");
            int loaded = Assets.LoadedCount;
            for (int i = 0; i < 100; i++)
                if (!ReferenceEquals(icon, Assets.TryLoadUi("rune_fire.png"))
                    || !ReferenceEquals(glow, Assets.TryLoadFx("glow.png")))
                    throw new InvalidOperationException("Повторный запрос создал новую текстуру");
            if (Assets.LoadedCount != loaded) throw new InvalidOperationException("Повторный запрос перечитал файл");
            bool procedural = Assets.ProceduralOnly;
            try
            {
                Assets.ProceduralOnly = true;
                if (Assets.TryLoadUi("rune_fire.png") is not null || Assets.TryLoadFx("glow.png") is not null)
                    throw new InvalidOperationException("Процедурный режим обходит кеш неправильно");
            }
            finally { Assets.ProceduralOnly = procedural; }
            CheckCursedArt();
            Console.WriteLine($"[assets-test] cache OK: 100 повторов, icon={icon is not null}, glow={glow is not null}");
            Console.WriteLine("[assets-test] OK: отсутствие файла, градации альфы, повторная нормализация");
            tree.Quit();
        }
        catch (Exception e) { Console.Error.WriteLine(e); tree.Quit(1); }
    }

    private static void CheckCursedArt()
    {
        int frames = 0;
        foreach (string key in new[] { "mage", "archer", "samurai", "slime", "minislime", "knight", "shade", "sentinel", "warden", "rotking", "golem" })
        foreach (bool echo in new[] { false, true })
        for (int pose = 0; pose < 12; pose++)
        {
            ImageTexture texture = CursedArt.Frame(key, pose, echo)
                ?? throw new InvalidOperationException($"Не загружен новый клип {key}:{pose}, echo={echo}");
            using Image image = texture.GetImage();
            int width = image.GetWidth(), height = image.GetHeight();
            if (width != height || width is not (96 or 192)) throw new InvalidOperationException("Неверный холст клипа");
            for (int x = 0; x < width; x++)
                if (image.GetPixel(x, 0).A > 0f || image.GetPixel(x, height - 1).A > 0f)
                    throw new InvalidOperationException($"Кадр касается края: {key}:{pose}");
            for (int y = 0; y < height; y++)
                if (image.GetPixel(0, y).A > 0f || image.GetPixel(width - 1, y).A > 0f)
                    throw new InvalidOperationException($"Кадр касается края: {key}:{pose}");
            if (!ReferenceEquals(texture, CursedArt.Frame(key, pose, echo))) throw new InvalidOperationException("Клип перечитывается");
            frames++;
        }
        var mage = new AetherSequence.Entities.PlayerLogic { Class = AetherSequence.Entities.PlayerClass.Mage, CastFlash = 1f };
        if (CursedArt.HeroPose(mage, 999f) != 6) throw new InvalidOperationException("Каст не совпадает с выпуском снаряда");
        mage.CastFlash = .2f;
        if (CursedArt.HeroPose(mage, 999f) != 7) throw new InvalidOperationException("Нет восстановления после каста");
        var samurai = new AetherSequence.Entities.PlayerLogic { Class = AetherSequence.Entities.PlayerClass.Samurai };
        samurai.Samurai.ForceDashingForTest();
        if (CursedArt.HeroPose(samurai, 999f) != 8) throw new InvalidOperationException("Рассечение ошибочно ждёт обычного рывка");
        bool procedural = Assets.ProceduralOnly;
        try
        {
            Assets.ProceduralOnly = true;
            if (CursedArt.Frame("mage", 0) is not null) throw new InvalidOperationException("Новый арт обошёл процедурный режим");
        }
        finally { Assets.ProceduralOnly = procedural; }
        Console.WriteLine($"[assets-test] cursed16 OK: {frames} кадров, границы, кеш, каст, процедурный режим");
    }
}
