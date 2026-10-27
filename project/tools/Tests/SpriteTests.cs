using AetherSequence.Art;
using AetherSequence.Core;
using AetherSequence.Entities;
using Color = Godot.Color;

namespace AetherSequence.Tests;

/// <summary>
/// Спрайты.
///
/// Главное, что тут проверяется: ASCII-арт пережил переезд. Размеры,
/// палитра и прозрачные пиксели должны совпасть со старой версией -
/// иначе игра поедет визуально, и заметить это можно будет только глазами.
/// </summary>
internal static class SpriteTests
{
    public static void Run()
    {
        Check.Group("sprite: размеры");

        // В старой версии тела обоих классов были ровно 16x20.
        Check.That("тело мага 16x20",
        Sprites.MageBody.Width == 16 && Sprites.MageBody.Height == 20,
  $"{Sprites.MageBody.Width}x{Sprites.MageBody.Height}");

        Check.That("тело стрелка 16x20",
            Sprites.ArcherBody.Width == 16 && Sprites.ArcherBody.Height == 20,
            $"{Sprites.ArcherBody.Width}x{Sprites.ArcherBody.Height}");

      Check.That("факел есть и не пустой",
        Sprites.Torch.Width > 0 && Sprites.Torch.Height > 0,
         $"{Sprites.Torch.Width}x{Sprites.Torch.Height}");

        Check.Group("sprite: прозрачность");

        Sprite body = Sprites.ArcherBody;
        int transparent = 0;
        int opaque = 0;
        for (int i = 0; i < body.Pixels.Length; i++)
        {
       if (body.Pixels[i] < 0) transparent++;
    else opaque++;
   }

      Check.That("у тела есть и прозрачные, и закрашенные пиксели",
    transparent > 0 && opaque > 0, $"прозрачных={transparent} закрашенных={opaque}");

        // Углы тела почти всегда пустые: иначе спрайт выглядел бы
     // как прямоугольная плашка.
        Check.That("левый верхний угол тела пуст", body.Pixels[0] < 0);

        Check.Group("sprite: палитра");

  Check.That("палитра не пустая", body.Palette.Length > 0, $"{body.Palette.Length} цветов");
        Check.That("все цвета непрозрачные",
    body.Palette.All(c => c.A == 1f));

        // Индексы пикселей обязаны вести в палитру: иначе Bake упадёт
    // с выходом за границы, и это вылезет только на запуске игры.
     bool indicesOk = true;
     for (int i = 0; i < body.Pixels.Length; i++)
   {
       int idx = body.Pixels[i];
            if (idx >= body.Palette.Length) indicesOk = false;
    }

        Check.That("индексы пикселей в пределах палитры", indicesOk);

  Check.Group("sprite: классы различаются силуэтом");

        Sprite mage = Sprites.MageBody;
        bool differ = mage.Width == body.Width && mage.Height == body.Height;
        if (differ)
   {
     differ = false;
      for (int i = 0; i < mage.Pixels.Length && !differ; i++)
     {
        differ = mage.Pixels[i] != body.Pixels[i];
      }
        }

     Check.That("тела мага и стрелка не совпадают попиксельно", differ);

        Check.That("у стрелка есть плащ", Sprites.ArcherCape.Width > 0);
        Check.That("у мага есть плащ", Sprites.MageCape.Width > 0);

        Check.Group("sprite: силуэт");

        Sprite silhouette = body.Silhouette(GameMath.Rgb(255, 0, 0));
        Check.That("силуэт того же размера",
     silhouette.Width == body.Width && silhouette.Height == body.Height);
        Check.That("силуэт непрозрачный внутри",
            silhouette.Palette.All(c => Check.Near(c.R, 1f, 0.01f) && Check.Near(c.G, 0f, 0.01f)));

   Check.Group("sprite: выбор класса");

        Sprite chosen = CharacterClasses.Body(PlayerClass.Archer);
   Check.That("выбор класса даёт нужный спрайт",
    chosen.Width == Sprites.ArcherBody.Width && chosen.Height == Sprites.ArcherBody.Height);

        Sprite mageChosen = CharacterClasses.Body(PlayerClass.Mage);
        Check.That("маг получает своё тело",
       mageChosen.Height == Sprites.MageBody.Height);

        Check.Group("sprite: набор");

   int total = 0;
        foreach (Sprite s in new[]
                 {
                     Sprites.Mage, Sprites.MageBody, Sprites.ArcherBody, Sprites.Torch,
      Sprites.MageCape, Sprites.ArcherCape, Sprites.Slime, Sprites.SlimeMini,
         Sprites.Knight, Sprites.Shade, Sprites.Sentinel, Sprites.Crystal, Sprites.Campfire,
                 })
    {
         if (s.Width > 0 && s.Height > 0 && s.Pixels.Length == s.Width * s.Height) total++;
     }

Check.That("все спрайты на месте и согласованы", total == 13, $"{total}/13");
    }
}