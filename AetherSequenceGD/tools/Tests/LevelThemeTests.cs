using AetherSequence.Art;
using AetherSequence.Entities;
using Color = Godot.Color;

namespace AetherSequence.Tests;

/// <summary>
/// Темы пещер и классы персонажа.
///
/// Обе вещи - визуальная идентичность игры. Темы проверяются на то, что
/// у каждой есть все слои: раньше в GDI+ недостающий слой просто тихо
/// рисовался цветом по умолчанию, и тема выглядела «не совсем».
/// </summary>
internal static class LevelThemeTests
{
    public static void Run()
    {
        var profiles = Enumerable.Range(1, 15).Select(DepthVisualProfiles.ForDepth).ToArray();
        Check.That("каждая глубина имеет свой профиль и отдельную композицию", profiles.Select(p => p.Id).Distinct().Count() == 15 && profiles.Select(p => p.Landmark).Distinct().Count() == 15);
        Check.That("профили не выходят за пределы импортированного атласа", profiles.All(p => p.FloorVariant is >= 0 and < 4 && p.Landmark is >= 0 and < 15 && p.DetailStride >= 4 && p.DetailOpacity is > 0 and <= 1));
        Check.That("за пределами забега профиль ограничивается краями", DepthVisualProfiles.ForDepth(int.MinValue).Depth == 1 && DepthVisualProfiles.ForDepth(int.MaxValue).Depth == 15);
        Check.That("дизайн этажей имеет непустые имена", profiles.All(p => !string.IsNullOrWhiteSpace(p.Title)));
        Check.Group("темы: покрытие глубин");

        Check.That("1-5 - Залы Первой Печати, включая Стража",
    LevelThemes.ForDepth(1) == LevelTheme.Crystal
            && LevelThemes.ForDepth(5) == LevelTheme.Crystal);

        Check.That("6-10 - катакомбы, включая Короля",
            LevelThemes.ForDepth(6) == LevelTheme.Bone
        && LevelThemes.ForDepth(10) == LevelTheme.Bone);

      Check.That("за пределами глубин тема прижимается к началу/концу",
      LevelThemes.ForDepth(0) == LevelTheme.Crystal
       && LevelThemes.ForDepth(16) == LevelTheme.Ash);

  Check.That("11-15 - Пепельная Кузня, включая Голема",
    LevelThemes.ForDepth(11) == LevelTheme.Ash
         && LevelThemes.ForDepth(15) == LevelTheme.Ash);
        Check.That("границы регионов соответствуют глубинам боссов",
            LevelThemes.FirstDepth(LevelTheme.Crystal) == 1 && LevelThemes.LastDepth(LevelTheme.Crystal) == 5
            && LevelThemes.FirstDepth(LevelTheme.Bone) == 6 && LevelThemes.LastDepth(LevelTheme.Bone) == 10
            && LevelThemes.FirstDepth(LevelTheme.Ash) == 11 && LevelThemes.LastDepth(LevelTheme.Ash) == 15);

        Check.Group("темы: полнота палитры");

        foreach (LevelTheme theme in new[]
                 {
                     LevelTheme.Crystal, LevelTheme.Toxic, LevelTheme.Bone, LevelTheme.Ash,
                 })
        {
            ThemeColors c = LevelThemes.Of(theme);
   bool filled = true;

     foreach (Color col in new[]
   {
          c.Floor, c.FloorAlt, c.FloorLine, c.WallTop, c.WallEdge, c.WallShadow,
      c.Pillar, c.PillarTop, c.ExitClosed, c.ExitOpen, c.MinimapWall,
      c.MinimapFloor, c.MinimapPillar, c.Vignette, c.Deep, c.Seam, c.PanelLit,
    c.WallFace, c.Neon, c.NeonGlow, c.Cable,
      })
       {
      if (col.A <= 0f) filled = false;
     }

       filled &= c.WallBody.Length == 4 && c.Decor.Length == 12;
      filled &= c.WallBody.All(w => w.A > 0f) && c.Decor.All(d => d.A > 0f);

        Check.That($"тема {theme} заполнена полностью", filled);
        }

   Check.Group("темы: слои различаются");

        ThemeColors crystal = LevelThemes.Of(LevelTheme.Crystal);
    ThemeColors ash = LevelThemes.Of(LevelTheme.Ash);
     Check.That("темы не выглядят одинаково", crystal.Floor != ash.Floor,
   $"кристалл={crystal.Floor} пепел={ash.Floor}");

        Check.That("пол и стена различаются и внутри темы",
            Check.Near(crystal.Floor.R, crystal.WallTop.R, 0.02f) == false
     || Check.Near(crystal.Floor.G, crystal.WallTop.G, 0.02f) == false
            || Check.Near(crystal.Floor.B, crystal.WallTop.B, 0.02f) == false);

        Check.Group("темы: враги по глубинам");

        Check.That("на первой глубине есть слизни",
     LevelThemes.EnemyPool(1).Contains(EnemyKind.Slime));
        Check.That("на глубине есть стражники",
     LevelThemes.EnemyPool(13).Contains(EnemyKind.Sentinel));
     Check.That("пул врагов не пустой",
            LevelThemes.EnemyPool(1).Count > 0 && LevelThemes.EnemyPool(15).Count > 0);

        Check.Group("классы");

        // Число классов берётся из самого реестра и сверяется с числом
        // значений перечисления: раньше здесь стояло «классов два», и
        // добавление третьего класса тихо ломало проверку вместо того,
        // чтобы её увидеть.
        Check.That("число классов совпадает с перечислением",
 CharacterClasses.Count == Enum.GetValues<PlayerClass>().Length,
 $"реестр={CharacterClasses.Count} перечисление={Enum.GetValues<PlayerClass>().Length}");

        Check.That("в реестре есть самурай",
    (int)PlayerClass.Samurai < CharacterClasses.Count,
    $"индекс самурая={(int)PlayerClass.Samurai}");

        Check.That("маг живучее стрелка",
            CharacterClasses.MaxHp(PlayerClass.Mage) > CharacterClasses.MaxHp(PlayerClass.Archer),
        $"маг={CharacterClasses.MaxHp(PlayerClass.Mage)} стрелок={CharacterClasses.MaxHp(PlayerClass.Archer)}");

    Check.That("стрелок быстрее по рывку",
            CharacterClasses.DashCooldown(PlayerClass.Archer)
  < CharacterClasses.DashCooldown(PlayerClass.Mage));

    Check.That("стрелок чаще критует",
            CharacterClasses.CritChance(PlayerClass.Archer) > CharacterClasses.CritChance(PlayerClass.Mage));

        Check.That("у классов разный свет",
            CharacterClasses.AuraColor(PlayerClass.Mage) != CharacterClasses.AuraColor(PlayerClass.Archer));

        Check.That("факел мерцает, кристалл нет",
        CharacterClasses.AuraFlicker(PlayerClass.Archer) > 0f
            && CharacterClasses.AuraFlicker(PlayerClass.Mage) == 0f);

        Check.That("маяки разные",
            CharacterClasses.Beacon(PlayerClass.Mage) == BeaconKind.Crystal
       && CharacterClasses.Beacon(PlayerClass.Archer) == BeaconKind.Campfire);

        Check.That("имена классов на месте",
   CharacterClasses.Name(PlayerClass.Mage).Length > 0
         && CharacterClasses.Name(PlayerClass.Archer).Length > 0,
            $"{CharacterClasses.Name(PlayerClass.Mage)} / {CharacterClasses.Name(PlayerClass.Archer)}");

// Круг проверяется целиком для каждого класса: при трёх классах
        // проверка на пару маг-стрелок врала бы в обе стороны - и на
      // отсутствие самурая, и на порядок.
        bool ringOk = true;
        for (int i = 0; i < CharacterClasses.Count; i++)
        {
  PlayerClass c = CharacterClasses.Clamp(i);
 PlayerClass fwd = CharacterClasses.Next(c, 1);
   PlayerClass back = CharacterClasses.Next(c, -1);

            // Из класса нельзя уйти в себя - это ломает листание.
     if (fwd == c || back == c) ringOk = false;

       // И обратный шаг обязан вернуть ровно туда, откуда ушли.
  if (CharacterClasses.Next(fwd, -1) != c) ringOk = false;
        }

    Check.That("смена класса ходит по кругу", ringOk,
 $"классов {CharacterClasses.Count}");
    }
}
