using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Audio;
using AetherSequence.Bow;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;
using Color = Godot.Color;

// Точечное включение, см. PlayerLogic.
#nullable enable

namespace AetherSequence.Combat;

/// <summary>
/// Всё, что превращает параметры заклинания или выстрела в урон, частицы
/// и следы на земле.
///
/// Здесь нет ни одного вызова Input, звука или узла движка: класс
/// проверяется headless вместе со всей остальной логикой. Звук был убран
/// при переносе, потому что в старой версии он дёргался из тридцати точек
/// этого файла - и в Godot звук должен рождаться в одном месте, а не
/// расползаться по логике боя.
/// </summary>
internal static class CombatUtil
{
    public static int CastCost(SpellDef def, bool fusion, bool repeated = false)
    {
        int cost = Math.Max(def.Cost, fusion ? 30 : def.Combo.Length >= 4 ? 32 : def.Combo.Length == 3 ? 24 : 0);
        if (fusion) cost = (int)(cost * 1.2f);
        if (repeated) cost = (int)(cost * .85f);
        return cost;
    }

    public static bool Cast(GameLogic game, PlayerLogic p, SpellDef def, bool fusion, bool repeated = false)
    {
        // TODO(порт): game.Caster больше не существует. В старой версии здесь
        // записывался кастовавший игрок, и по нему Hit считал крит и лечение.
        // Теперь единственный игрок - game.Player, поэтому писать некуда.
        //
        // TODO(порт): владельца снаряда в дуэли больше нет, поэтому owner
        // всегда -1. Значение возвращается вместе с дуэлью.
        int owner = -1;

        int cost = CastCost(def, fusion, repeated);
        if (!p.Pay(cost)) return false;
        float power = 1f;
        // Собственный дождь безопасен; явная цена редких заклинаний задаётся отдельно.
        if (def.SelfDamage > 0f) p.TakeDamage(def.SelfDamage, p.Pos, selfInflicted: true);

        float damage = def.Damage * p.DamageMultiplier * power;
        if (fusion) damage *= p.FusionDamageMul;

        p.Flow = MathF.Min(1f, p.Flow + def.FlowGain);
        p.CastFlash = 1f;
        p.ManaRegenDelay = 1.25f;
        p.LastElement = def.Element;
        p.ElementTint = def.Color;
        p.ElementTintTimer = 0.5f;

        // TODO(порт): p.RememberCast(def, fusion) убран вместе с памятью
        // заклинаний - в PlayerLogic её нет. Память колчана и рун
        // восстановится вместе с системой стрелка.

        game.Camera.Add(def.Shake * (fusion ? 1.4f : 1f) * power);
        game.Flash(def.Color, fusion ? 0.4f : 0.14f);
        game.Score += def.Score + (fusion ? 3 : 0);
        game.AnnounceSpell(def, fusion);

   // Звук по стихии: у каждой свой тембр, и по нему слышно, чем
        // игрок бьёт, не глядя на вспышку. Слияние звучит отдельно -
        // это самое сильное, что может произойти в бою.
    if (fusion) AudioHooks.Fusion?.Invoke();
        else AudioHooks.Cast?.Invoke(def.Element);

        Vector2 aim = GameMath.FromAngle(p.AimAngle);
        Vector2 origin = p.Pos + aim * (p.Radius + 3f);
        string sheet = def.SheetKey;

        // Растровая анимация каста. Размер и точка зависят от вида заклинания,
        // чтобы вспышка совпадала с тем, что заклинание реально делает.
        switch (def.Kind)
        {
            case SpellKind.Nova:
                game.Effects.CastSpriteAt(p.Pos, sheet, def.Radius * 2.1f, 0.42f);
                break;
            case SpellKind.Cone:
                game.Effects.CastSpriteAt(p.Pos + aim * (def.Radius * 0.4f), sheet, def.Radius * 1.5f, 0.36f, p.AimAngle);
                break;
            case SpellKind.Field:
                if (!sheet.StartsWith("c16-", StringComparison.Ordinal)) game.Effects.CastSpriteAt(p.Pos + aim * 16f, sheet, def.Radius * 1.8f, 0.5f);
                break;
            case SpellKind.Beam:
                if (!sheet.StartsWith("c16-", StringComparison.Ordinal)) game.Effects.CastSpriteAt(p.Pos, sheet, def.BeamWidth * 5.5f, 0.34f);
                break;
            case SpellKind.Bolt:
                game.Effects.CastSpriteAt(origin, sheet, 40f, 0.3f, p.AimAngle);
                break;
            case SpellKind.Rain:
                // У дождя анимация идёт в точку падения, а не в игрока.
                if (!sheet.StartsWith("c16-", StringComparison.Ordinal)) game.Effects.CastSpriteAt(p.Pos, sheet, 64f, 0.32f);
                break;
        }


        switch (def.Kind)
        {
            case SpellKind.Bolt:
            {
                int count = def.Count + p.ExtraBolts;
                for (int i = 0; i < count; i++)
                {
                    float t = count == 1 ? 0f : i / (float)(count - 1) - 0.5f;
                    float a = p.AimAngle + t * def.Spread + game.Rng.Range(-0.04f, 0.04f);
                    Projectile pr = new()
                    {
                        VisualKey = sheet,
                        VisualSize = 24 + def.Score * 3,
                        Pos = origin + GameMath.FromAngle(a) * (i * 4f),
                        Vel = GameMath.FromAngle(a) * def.Speed,
                        Aim = GameMath.FromAngle(a),
                        Radius = def.Explode ? 5f : 3.5f,
                        Size = def.Explode ? 6f : 4f,
                        Damage = damage,
                        Color = def.Color,
                        Element = def.Element,
                        Pierce = def.Pierce,
                        Life = def.Life,
                        Owner = owner,
                        Explode = def.Explode,
                        ExplodeRadius = def.ExplodeRadius * (fusion ? 1.3f : 1f),
                        Slow = def.Slow,
                        Knockback = def.Knockback,
                        Stun = def.Stun,
                        Homing = def.Homing ? 3.2f : 0f,
                        Stretch = def.Speed > 220f,
                        Style = def.Element switch
                        {
                            Element.Earth => ProjectileStyle.Rock,
                            Element.Light => ProjectileStyle.Star,
                            Element.Dark => ProjectileStyle.Vortex,
                            Element.Water => ProjectileStyle.Shard,
                            Element.Wind => ProjectileStyle.Bolt,
                            _ => ProjectileStyle.Orb,
                        },
                        Wave = game.Rng.Range(0f, GameMath.Tau),
                    };
                    game.Projectiles.Add(pr);
                }
                game.Effects.Burst(origin, def.Color, 10 + def.Score * 2, 110f, 3f, 0.3f);
                break;
            }

            case SpellKind.Nova:
            {
                AreaDamage(game, p.Pos, def.Radius, damage, def.Color, def.Element, def.Knockback, def.Stun, def.Slow, def.Pull);
                if (!sheet.StartsWith("c16-", StringComparison.Ordinal))
                {
                game.Effects.Ring(p.Pos, def.Radius, def.Color, 0.42f, 3f, true);
                game.Effects.Ring(p.Pos, def.Radius * 0.65f, Godot.Colors.White, 0.28f, 2f);
                }
                game.Effects.Burst(p.Pos, def.Color, 40, def.Radius * 5.5f, 3f, 0.5f);
                if (def.Heal > 0f) p.Heal(def.Heal);
                break;
            }

            case SpellKind.Cone:
            {
                ConeDamage(game, p.Pos, aim, def.Radius, def.Angle, damage, def.Color, def.Element, def.Knockback, def.Stun, def.Slow);
                game.Effects.Burst(p.Pos + aim * (def.Radius * 0.45f), def.Color, 34, def.Radius * 4f, 3f, 0.45f, true, def.Angle, p.AimAngle - def.Angle * 0.5f);
                game.Effects.Ring(p.Pos + aim * (def.Radius * 0.4f), def.Radius * 0.6f, def.Color, 0.3f, 2f);
                if (def.Heal > 0f) p.Heal(def.Heal);
                break;
            }

            case SpellKind.Field:
            {
                MagicField f = game.Effects.Field(p.Pos + aim * 16f, def, def.Radius, def.Duration, damage, def.Pull, def.Slow, def.Stun, def.Knockback);
                f.Drift = aim * (fusion ? 60f : def.Kind == SpellKind.Field ? 46f : 0f);
                game.Effects.Ring(f.Pos, def.Radius, def.Color, 0.4f, 2f);
                game.Effects.Burst(f.Pos, def.Color, 26, 120f, 3f, 0.5f);
                break;
            }

            case SpellKind.Rain:
            {
                for (int i = 0; i < def.Count; i++)
                {
                    Vector2 target = p.Pos + game.Rng.InsideCircle(96f);
                    target.X = GameMath.Clamp(target.X, 20f, game.Level.PixelSize.X - 20f);
                    target.Y = GameMath.Clamp(target.Y, 20f, game.Level.PixelSize.Y - 20f);
                    if (game.Level.SolidAt(target))
                    {
                        target = p.Pos + game.Rng.InsideCircle(40f);
                        target.X = GameMath.Clamp(target.X, 20f, game.Level.PixelSize.X - 20f);
                        target.Y = GameMath.Clamp(target.Y, 20f, game.Level.PixelSize.Y - 20f);
                    }
                    game.Effects.Telegraph(target, def.Radius, def.Delay * (i + 1) + 0.18f, def.Color, damage, def.Knockback, def.Stun, sheet, hostile: false);
                }
                break;
            }

            case SpellKind.Beam:
            {
                float length = game.Level.RayLength(p.Pos, aim, def.BeamLength);
                BeamHit(game, p.Pos, aim, length, def.BeamWidth, damage, def);
                break;
            }
        }

        if (def.Kind is not SpellKind.Rain)
        {
            game.Effects.Burst(origin, def.Color, fusion ? 26 : 12, fusion ? 190f : 120f, 2.5f, 0.35f, true, 1.1f, p.AimAngle - 0.55f);
        }
        return true;
    }

    public static void Hit(GameLogic game, EnemyLogic enemy, float amount, Vector2 from, float knockback, float stun, float slow, Element element, bool criticalResolved = false)
        => HitFrom(game, game.Player, enemy, amount, from, knockback, stun, slow, element, criticalResolved);

    /// <summary>
    /// Нанести урон от имени конкретного стрелка. Отдельный метод нужен
    /// следам на земле: они тикают позже каста, и если брать последнего
    /// кастовавшего, урон припишется не тому, - крит и лечение от уйдут
    /// не туда.
    /// </summary>
    public static void HitFrom(GameLogic game, PlayerLogic shooter, EnemyLogic enemy, float amount, Vector2 from,
        float knockback, float stun, float slow, Element element, bool criticalResolved = false)
    {
float dmg = amount;
    if (!criticalResolved && game.Rng.Chance(shooter.CritChance)) dmg *= 2f;
    float hpBefore = enemy.Hp;
  enemy.Hurt(game, dmg, from, element, knockback, stun, slow);
    if (shooter.Lifesteal > 0f) shooter.Heal(MathF.Max(0f, hpBefore - enemy.Hp) * shooter.Lifesteal);

        // Звук попадания. Стрела и магия звучат по-разному, и по одному
        // этому можно понять, чем сделан урон, не глядя на эффект.
        AudioHooks.EnemyHurt?.Invoke();
    }

    /// <summary>
/// Выстрел стрелка. Единственная точка, где стрела попадает в мир:
 /// дальше всё происходит в <see cref="UpdateProjectile"/> как у любого
    /// снаряда.
    ///
    /// Снаряд помечается как стрелка через <see cref="Projectile.IsArrow"/>,
    /// и тогда получает сегментную коллизию, отражения от стен и цепные
  /// переходы, которых у магических болтов нет.
    ///
    /// auto - выстрел авто-стрельбы: он идёт непрерывно, пока натянут лук,
    /// и камеру не трясёт (см. Camera.Add ниже).
    /// </summary>
    public static void ShootArrow(GameLogic game, PlayerLogic p, ArrowShot shot, Element element,
  bool perfect, bool perfectFocus, bool auto = false)
    {
   int slot = p.QuiverSlot;
    Vector2 aim = GameMath.FromAngle(p.AimAngle);
        Vector2 origin = p.Pos + aim * (p.Radius + 4f);

        // Идеальный выстрел усиливает руну на два уровня выше: F из одной
  // руны превращается в FFF. Это главная награда за тайминг.
        int effectiveLevel = ArcherCombat.BoostLevel(shot.RuneLevel, perfect, perfectFocus);
        RuneTier rune = RuneTiers.Get(element, effectiveLevel);
        TechniqueDef tech = shot.Technique;

        // Идеальная стрела тоньше и быстрее - её видно как отдельную.
     float radius = perfect ? 2f : 3f;
        float size = perfect ? 4f : 5f;

        p.CastFlash = 1f;

        // Авто-стрельба не трясёт камеру. Она бьёт каждые десятки
        // миллисекунд, и от её тряски экран дрожит непрерывно, вместо
        // того чтобы отмечать удар: постоянное мелкое дрожание и есть
        // «ненужная тряска». Ручные выстрелы (и идеальные - сильнее)
        // остаются с прежней силой.
        if (!auto) game.Camera.Add(perfect ? 1.6f : 0.8f);

        game.Effects.Burst(origin, shot.Color, perfect ? 14 : 8, 140f, 2.5f, 0.35f);

        bool rain = tech.Form == ArrowForm.Rain;

        // «Щедрый залп»: ЗАЛП получает лишнюю стрелу. Число считается
        // один раз и дальше везде по циклу - иначе четыре стрелы
        // раскладывались бы по трем углам дуги, и веер сбивался бы.
        int arrowCount = tech.Count;
        var resourceBudget = new ArrowResourceBudget
        {
            TimedRelease = perfect,
            TensionLeft = MathF.Min(4f, shot.PaidTension * .4f),
        };
        if (p.VolleyCountAdd > 0 && TechniqueSet.Is(tech, TechniqueSet.VolleyIndex))
        {
            arrowCount += p.VolleyCountAdd;
        }

        for (int i = 0; i < Math.Max(1, arrowCount); i++)
        {
   float t = arrowCount == 1 ? 0f : i / (float)(arrowCount - 1) - 0.5f;
            float a = p.AimAngle + t * tech.Spread + game.Rng.Range(-.03f - shot.Spread + tech.Spread, .03f + shot.Spread - tech.Spread);
            Vector2 dir = GameMath.FromAngle(a);

       // Дождь падает сверху по площади перед стрелком, а не летит по
   // направлению прицела. Раскидка задаётся приёмом, поэтому «ДОЖДЬ»
    // накрывает больше места, чем «ГРАД», при меньшем уроне.
      Vector2 pos = origin + dir * (i * 4f);
     Vector2 vel = dir * shot.Speed;

            if (rain)
            {
    Vector2 ground = origin + dir * tech.Scatter;
    ground += game.Rng.InsideCircle(tech.Scatter * 0.45f);
    ground = game.Level.Move(ground, Vector2.Zero, 2f);

   // Стартовая высота задана так, чтобы стрела падала около
       // двух третей секунды: дольше - игрок успевает выйти, короче -
       // телеграфа не видно.
        pos = ground + new Vector2(0f, -130f);
            vel = new Vector2(0f, 620f);
            }

        Projectile pr = new()
  {
            ResourceBudget = resourceBudget,
         Pos = pos,
       Vel = vel,
      Radius = radius,
        Size = size,
   Length = 11f,
            Damage = shot.Damage,
            Element = element,
      Color = shot.Color,
                Owner = -1,
  Pierce = tech.Pierce + rune.Pierce + p.ArrowPierceAdd,

  // Дальность растёт через время жизни, а не через скорость: скорость
    // влияет ещё и на промах, и карта «Длинная тетива» не должна
    // делать стрелу неуправляемой.
          Life = shot.Life * p.ArrowRangeMul,
            Slow = rune.Slow,
       Stun = rune.Stun,
     Knockback = tech.Knockback + rune.Knockback + (perfect ? 60f : 0f),
         Explode = rune.Explode > 0f,
 ExplodeRadius = MathF.Max(rune.Explode, tech.Radius) + (perfectFocus ? 12f : 0f),
            Homing = rune.Homing,
   Stretch = shot.Speed > 400f,
         Style = tech.Form == ArrowForm.Sniper ? ProjectileStyle.Shard
     : GameMath.Mix(shot.Color, Godot.Colors.White, 0.25f).R > 128
      ? ProjectileStyle.Shard : ProjectileStyle.Bolt,
            Wave = game.Rng.Range(0f, GameMath.Tau),
  ShooterPos = p.Pos,
      };

            ApplyArrowTuning(game, p, pr, shot, element, perfect, perfectFocus, slot, i);
       game.Projectiles.Add(pr);
  }
    }

    /// <summary>
    /// Дописать в снаряд то, что у стрелы есть, а у заклинания нет:
  /// форму приёма, уровень руны, след на земле и данные для фьюзий.
    /// </summary>
    private static void ApplyArrowTuning(GameLogic game, PlayerLogic p, Projectile pr, ArrowShot shot,
        Element element, bool perfect, bool perfectFocus, int slot, int index)
    {
        int effectiveLevel = ArcherCombat.BoostLevel(shot.RuneLevel, perfect, perfectFocus);
        RuneTier rune = RuneTiers.Get(element, effectiveLevel);
        TechniqueDef tech = shot.Technique;

        pr.IsArrow = true;
        pr.ArrowForm = tech.Form;

        // Имя файла стрелы: форма приёма плюс цвет руны. Само поле
        // пустое у приёмов-зон, которые не летят.
        pr.ArrowArt = ArrowArt.Name(tech.Form, element, rune.Explode > 0f);

        pr.RuneLevel = effectiveLevel;
        pr.ArrowSlot = slot;
        pr.Shooter = p;
        pr.BonusDamage = perfect ? shot.Damage * 0.45f : 0f;

        // Карта «Золотая струна»: идеальный выстрел всегда критует.
        pr.GuaranteedCrit = perfectFocus || (p.PerfectCritAlways && perfect);

    // Отражения и цепные переходы работают не на всех рунах: без них
        // огненная стрела рикошетила бы по всей комнате.
      pr.BounceLeft = rune.Bounce;
        pr.ChainLeft = (tech.Form == ArrowForm.Chain ? Math.Max(1, rune.Chain) : rune.Chain) + p.ChainAdd;
      pr.Curve = rune.Curve;
        pr.MinRange = tech.MinRange;
        pr.RangeBonus = shot.RangeBonus;

        // Карты-модификаторы техник ECHOES. Флаг ставится здесь, а не при
        // взятии карты: только в этом месте известно, какая именно техника
        // сейчас выпущена, а карта меняет свой приём, а не весь урон.
        pr.PierceFireTrail = p.PierceFireTrail
            && TechniqueSet.Is(tech, TechniqueSet.PierceIndex);
        pr.QuickFinish = p.QuickFinish
            && TechniqueSet.Is(tech, TechniqueSet.QuickIndex);

        // След на земле оставляется в точке падения, а не в полёте:
    // иначе огненная стрела выжигала бы дорожку через всю комнату.
        pr.DropKind = rune.Drop;

        // След усиливается картой целиком: и по площади, и по времени, и по
        // урону. Иначе «Живучий след» был бы картой, которая делает
        // только одно из трёх.
        pr.MarkRadius = rune.MarkRadius * p.MarkPowerMul;
        pr.MarkLife = rune.MarkLife * p.MarkPowerMul;
     pr.MarkDps = rune.MarkDps * p.MarkPowerMul * p.DamageMultiplier;
        pr.LightRadius = rune.LightRadius;
        pr.LightLife = rune.LightLife;

        // Приём «МАЯК» оставляет маяк независимо от руны: его суть в том,
        // чтобы осветить тёмную комнату, а не в том, какая стихия выбрана.
    // Поэтому маяк ставится всегда, а руна поверх добавляет свой след.
if (tech.Form == ArrowForm.Beacon)
        {
        pr.DropKind = MarkKind.Light;
     pr.MarkRadius = MathF.Max(20f, pr.MarkRadius);
            pr.MarkLife = MathF.Max(4f, pr.MarkLife);
     pr.MarkDps = MathF.Max(2f, pr.MarkDps);
      pr.LightRadius = MathF.Max(56f, pr.LightRadius);
    pr.LightLife = MathF.Max(7f, pr.LightLife);
        }

  // Телеграфные приёмы не летят, а падают сверху: они помечаются
        // флагом RainFall, а не выключаются, потому что должны работать
    // с рунами, следами и фьюзиями так же, как обычные стрелы.
  if (tech.Form == ArrowForm.Rain)
{
            pr.RainFall = true;
            pr.RainDelay = tech.Delay;
        }

        // «ПРИЗРАК»: касание мгновенное, урон с задержкой.
        if (tech.Form == ArrowForm.Phantom)
     {
            pr.PhantomDelay = 0.12f;
        }

        // Приёмы-зоны не бьют по пути: носитель летит с нулевым уроном и
        // нулём пробития, а работа приёма делается зоной на земле.
   if (tech.Form == ArrowForm.Field || tech.Form == ArrowForm.Trap)
    {
    pr.IsArrow = false;
      pr.DropKind = MarkKind.None;
            pr.LightRadius = 0f;
            pr.Damage = 0f;
      pr.Explode = false;
            pr.Knockback = 0f;
      pr.Stun = 0f;
      pr.Slow = 0f;

   pr.ZoneDamage = shot.Damage;
            pr.ZoneRadius = tech.Radius;
    pr.ZoneLife = tech.Form == ArrowForm.Trap ? 8f : 3.2f;
      pr.ZonePull = tech.Form == ArrowForm.Field ? 210f : 0f;
      pr.ZoneSlow = tech.Slow + rune.Slow * 0.5f;
      pr.ZoneStun = rune.Stun * 0.5f;
            pr.ZoneKnockback = tech.Knockback + rune.Knockback;
   }

     // Ловушка бьёт только врагов: своя ловушка не должна кусать
        // того, кто её поставил.
        pr.FriendlyTrap = tech.Form == ArrowForm.Trap;

        // 255 - одиночная игра. В дуэли здесь будет peer id соперника.
        pr.OwnerShooter = 255;
    }

/// <summary>
    /// Нанести урон сопернику в дуэли (если он есть и жив).
    ///
    /// TODO(порт): тела нет. В этой версии нет ни дуэли, ни второго
    /// игрока: GameLogic не знает о сопернике, поэтому искать некого.
    /// Метод оставлен, потому что на него ссылаются AreaDamage,
    /// ConeDamage и HitFoeOnly - убрать его оттуда значило бы выкинуть
    /// вызовы вместе с их логикой. Когда появится дуэль, тело
    /// восстанавливается из старой версии дословно.
    ///
    /// Тело намеренно пустое, и это не забытый код: три боевых пути
    /// вызывают его на каждом попадании, и без пояснения пустой
    /// фигурой читается как вырезанный кусок логики урона.
 /// </summary>
    private static void HitFoe(GameLogic game, Vector2 pos, float radius, float damage, Vector2 from, float knockback, Element element)
    {
   // Соперника в одиночной игре не существует. Проверять нечего:
        // ни GameLogic, ни уровень о сопернике не знают.
        _ = game; _ = pos; _ = radius; _ = damage;
        _ = from; _ = knockback; _ = element;
    }

    /// <summary>Попадание по обоим: врагам (обычный режим) и сопернику (дуэль).</summary>
    public static void HitFoeOnly(GameLogic game, Vector2 pos, float radius, float damage, Vector2 from, float knockback, Element element)
    {
        HitFoe(game, pos, radius, damage, from, knockback, element);
    }

    public static void AreaDamage(GameLogic game, Vector2 center, float radius, float damage, Color color, Element element, float knockback, float stun, float slow, float pull = 0f)
    {
        for (int enemyIndex = 0; enemyIndex < game.Enemies.Count; enemyIndex++)
        {
            EnemyLogic enemy = game.Enemies[enemyIndex];
            if (enemy.Dead || enemy.SpawnTimer > 0f) continue;
            float d = Vector2.Distance(enemy.Pos, center);
            float reach = radius + enemy.Radius;
            if (d > reach) continue;
            float falloff = GameMath.Clamp01(1.35f - d / reach);
            if (pull > 0f)
            {
                Vector2 dir = GameMath.Normalized(center - enemy.Pos);
                enemy.Vel += dir * pull * 0.35f;
            }
            Hit(game, enemy, damage * falloff, center, knockback * falloff, stun * falloff, slow, element);
            game.Effects.Burst(enemy.Pos, color, 6, 90f, 2.5f, 0.3f);
        }
        HitFoe(game, center, radius, damage, center, knockback, element);
    }

    public static void ConeDamage(GameLogic game, Vector2 origin, Vector2 dir, float radius, float angle, float damage, Color color, Element element, float knockback, float stun, float slow)
    {
        for (int enemyIndex = 0; enemyIndex < game.Enemies.Count; enemyIndex++)
        {
            EnemyLogic enemy = game.Enemies[enemyIndex];
            if (enemy.Dead || enemy.SpawnTimer > 0f) continue;
            Vector2 to = enemy.Pos - origin;
            float d = to.Length();
            if (d > radius + enemy.Radius) continue;
            float a = MathF.Abs(MathF.Atan2(MathF.Sin(GameMath.AngleOf(to) - GameMath.AngleOf(dir)), MathF.Cos(GameMath.AngleOf(to) - GameMath.AngleOf(dir))));
            if (a > angle * 0.5f) continue;
            float falloff = GameMath.Clamp01(1.3f - d / (radius + enemy.Radius));
            Hit(game, enemy, damage * falloff, origin, knockback * falloff, stun * falloff, slow, element);
            game.Effects.Burst(enemy.Pos, color, 5, 80f, 2.5f, 0.28f);
        }

        // TODO(порт): проверка попадания по сопернику в конусе убрана вместе с
        // дуэлью. Сама геометрия конуса и условия по ней сохранятся при
        // возврате - см. HitFoe.
    }

    public static void BeamHit(GameLogic game, Vector2 origin, Vector2 dir, float length, float width, float damage, SpellDef def)
    {
        Vector2 side = new(-dir.Y, dir.X);
        for (int enemyIndex = 0; enemyIndex < game.Enemies.Count; enemyIndex++)
        {
            EnemyLogic enemy = game.Enemies[enemyIndex];
            if (enemy.Dead || enemy.SpawnTimer > 0f) continue;
            Vector2 to = enemy.Pos - origin;
            float along = to.X * dir.X + to.Y * dir.Y;
            if (along < -enemy.Radius || along > length + enemy.Radius) continue;
            Vector2 closest = origin + dir * GameMath.Clamp(along, 0f, length);
            float d = Vector2.Distance(enemy.Pos, closest);
            if (d > width * 0.5f + enemy.Radius) continue;
            Hit(game, enemy, damage, closest, def.Knockback, def.Stun, def.Slow, def.Element);
        }

        // TODO(порт): попадание по сопернику лучом убрано вместе с дуэлью,
        // см. HitFoe.

        Vector2 perpendicular = side * (width * 0.5f);
        Vector2 end = origin + dir * length;
        game.Effects.BeamFX(origin, end, perpendicular, def.Color, 0.28f, def.SheetKey);
        for (int i = 0; i < 26; i++)
        {
            float t = i / 25f;
            game.Effects.Burst(Vector2.Lerp(origin, end, t), def.Color, 3, 130f, 2.5f, 0.35f);
        }
    }

public static void Explode(GameLogic game, Projectile pr)
    {
    AreaDamage(game, pr.Pos, pr.ExplodeRadius, pr.Damage * 0.65f, pr.Color, pr.Element, pr.Knockback * 0.6f, pr.Stun * 0.5f, pr.Slow);
   game.Effects.RingArt(pr.Pos, pr.ExplodeRadius, pr.Color, 0.34f,
      Elements.FileTag(pr.Element) == "fire" ? "fx_explosion_fire" : "fx_arrow_burst",
 2.5f, true);
  game.Effects.Burst(pr.Pos, pr.Color, 22, 150f, 3f, 0.45f);
    game.Effects.Smoke(pr.Pos, Palette.Fade(pr.Color, 0.4f), 8, 40f, 5f, 0.7f);
     game.Camera.Add(1.6f);

    AudioHooks.Explode?.Invoke();
    }

    /// <summary>
    /// Взрыв в точке без снаряда.
    ///
    /// Нужен ловушкам и фьюзиям: у них нет снаряда, который можно
/// <summary>
    /// Какой рисунок взрыва показать для стихии.
    ///
    /// Файлы нарисованы под конкретные стихии, и подмена «на глаз»
/// означала бы, что взрыв огня рисуется вспышкой света. Соответствие
    /// живёт здесь, рядом с логикой, а не в слое отрисовки: там же
    /// нет типов стихий.
    /// </summary>
    private static string ExplosionArt(Element element) => element switch
    {
     Element.Fire => "fx_explosion_fire",
  Element.Water => "fx_water_splash",
Element.Wind => "fx_wind_slash",
        Element.Earth => "fx_earth_impact",
   Element.Dark => "fx_dark_rift",
        Element.Light => "fx_light_flash",
        _ => "fx_arrow_burst",
    };

    /// <summary>
    /// Взорвать, но урон по площади им требуется. Отдельный метод, а не
    /// флаг у стрелы, потому что площадной взрыв всегда одноразовый и
    /// всегда от определённого стрелка.
 /// </summary>
    public static void ExplodeAt(GameLogic game, Vector2 pos, float damage, Element element,
        Color color, PlayerLogic? shooter)
    {
        float radius = 30f;

        game.Effects.RingArt(pos, radius, color, 0.3f, ExplosionArt(element), 2f, true);
        game.Effects.Burst(pos, color, 14, 130f, 2.8f, 0.4f);

        for (int e = 0; e < game.Enemies.Count; e++)
        {
            EnemyLogic enemy = game.Enemies[e];
            if (enemy.Dead || enemy.SpawnTimer > 0f || enemy.Intangible) continue;
            if (Vector2.Distance(enemy.Pos, pos) > radius + enemy.Radius) continue;

            if (shooter is not null)
            {
                HitFrom(game, shooter, enemy, damage, pos, 140f, 0f, 0f, element);
            }
            else
            {
                Hit(game, enemy, damage, pos, 140f, 0f, 0f, element);
            }
        }

        HitFoeOnly(game, pos, radius, damage, pos, 140f, element);
    }

    public static void ResolveTelegraph(GameLogic game, Telegraph t)
    {
        if (t.Line)
        {
            Vector2 side = new Vector2(-t.Dir.Y, t.Dir.X) * (t.Width * 0.5f);
            Vector2 end = t.Pos + t.Dir * t.Length;
            Vector2 mid = t.Pos + t.Dir * (t.Length * 0.5f);
            for (int enemyIndex = 0; enemyIndex < game.Enemies.Count; enemyIndex++)
            {
                EnemyLogic enemy = game.Enemies[enemyIndex];
                if (t.Hostile || enemy.Dead || enemy.SpawnTimer > 0f) continue;
                if (DistToSegment(enemy.Pos, t.Pos, end) > t.Width * 0.5f + enemy.Radius) continue;
                Hit(game, enemy, t.Damage, mid, t.Knockback, t.Stun, 0f, Element.Fire);
            }

            // Раньше телеграф босса бил только его собственных минионов:
            // игрока в этом методе не было вообще, поэтому AoE был безвреден.
            PlayerLogic p = game.Player;
            if (t.Hostile && p.Alive && DistToSegment(p.Pos, t.Pos, end) <= t.Width * 0.5f + p.Radius)
            {
                p.TakeDamage(t.Damage, mid);
            }

            game.Effects.BeamFX(t.Pos, end, side, t.Color, 0.22f);
            game.Effects.Burst(end, t.Color, 20, 150f, 3f, 0.4f);
            if (DistToSegment(p.Pos, t.Pos, end) < t.Width + 90f) game.Camera.Add(2f);
            return;
        }
        if (!t.Hostile)
            AreaDamage(game, t.Pos, t.Radius, t.Damage, t.Color, Element.Fire, t.Knockback, t.Stun, 0f);

        PlayerLogic victim = game.Player;
        if (t.Hostile && victim.Alive && Vector2.Distance(victim.Pos, t.Pos) <= t.Radius + victim.Radius)
        {
            bool hit = victim.Invuln <= 0f && !victim.Dashing;
            victim.TakeDamage(t.Damage, t.Pos);
            if (hit && t.Slow > 0f)
            {
                victim.SlowFactor = 1f - GameMath.Clamp01(t.Slow);
                victim.SlowTimer = t.SlowDuration;
            }
        }
        if (t.FieldDuration > 0f)
            game.Effects.Field(t.Pos, new SpellDef { Color = t.Color, Element = Element.Fire },
                t.Radius, t.FieldDuration, t.FieldDps, 0f, 0f, 0f, 0f, hostile: t.Hostile);

        game.Effects.RingArt(t.Pos, t.Radius, t.Color, 0.3f, "fx_explosion_fire", 3f, true);
        game.Effects.Burst(t.Pos, t.Color, 20, 160f, 3f, 0.4f);

        // Анимацию удара дождя рисуем только для заклинаний игрока:
        // у телеграфов боссов Sheet пустой.
        if (!string.IsNullOrEmpty(t.Sheet))
        {
            game.Effects.CastSpriteAt(t.Pos, t.Sheet, t.Radius * 2.6f, 0.34f);
        }

        if (Vector2.Distance(victim.Pos, t.Pos) < t.Radius + 90f) game.Camera.Add(1.3f);
    }

    public static void FieldTick(GameLogic game, MagicField f)
    {
        // Поля босса и игрока имеют разные цели. Лава не лечит сложность
        // самоуроном босса и не остаётся безвредной для героя.
        if (f.Hostile)
        {
            PlayerLogic p = game.Player;
            if (p.Alive && Vector2.Distance(p.Pos, f.Pos) <= f.Radius + p.Radius * 0.5f)
                p.TakeDamage(f.Dps * 0.3f, f.Pos);
            return;
        }
        if (f.Pull > 0f)
        {
            for (int enemyIndex = 0; enemyIndex < game.Enemies.Count; enemyIndex++)
            {
                EnemyLogic enemy = game.Enemies[enemyIndex];
                if (enemy.Dead || enemy.SpawnTimer > 0f) continue;
                float d = Vector2.Distance(enemy.Pos, f.Pos);
                if (d > f.Radius) continue;
                Vector2 dir = GameMath.Normalized(f.Pos - enemy.Pos);
                enemy.Vel += dir * f.Pull * 0.3f;
            }
        }
        for (int enemyIndex = 0; enemyIndex < game.Enemies.Count; enemyIndex++)
        {
            EnemyLogic enemy = game.Enemies[enemyIndex];
            if (enemy.Dead || enemy.SpawnTimer > 0f) continue;
            float d = Vector2.Distance(enemy.Pos, f.Pos);
            if (d > f.Radius + enemy.Radius * 0.5f) continue;
            Hit(game, enemy, f.Dps * 0.3f, f.Pos, f.Knockback * 0.3f, 0f, f.Slow, f.Element);
        }
        game.Effects.Burst(f.Pos + game.Rng.InsideCircle(f.Radius * 0.8f), f.Color, 3, 60f, 2.5f, 0.3f);
    }

    public static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float len2 = ab.LengthSquared();
        if (len2 < 0.0001f) return Vector2.Distance(p, a);
        float t = GameMath.Clamp01(Vector2.Dot(p - a, ab) / len2);
        return Vector2.Distance(p, a + ab * t);
    }

    public static void UpdateProjectile(GameLogic game, Projectile pr, float dt)
    {
        pr.FlightFrom = pr.Pos;
        pr.Age += dt;
        pr.Life -= dt;
        if (pr.Life <= 0f)
        {
            if (pr.Explode) Explode(game, pr);
            DropArrow(game, pr);
            pr.Dead = true;
            return;
        }

        // Дождь сначала висит над точкой падения, показывая телеграф.
        // Всё это время он не летит, не бьёт и не оставляет следов: иначе
        // игрок получил бы урон в пустоту, до которой даже не долетел.
        if (pr.RainFall && pr.RainDelay > 0f)
        {
            pr.RainDelay -= dt;
            pr.Pos += new Vector2(0f, dt * 26f);
            pr.TrailTimer -= dt;
            if (pr.TrailTimer <= 0f)
            {
                pr.TrailTimer = 0.05f;
                game.Effects.AddParticle(new Particle
                {
                    Pos = pr.Pos,
                    Vel = new Vector2(0f, -30f),
                    Life = 0.2f,
                    MaxLife = 0.2f,
                    Size = pr.Size * 0.8f,
                    Color = Palette.Fade(pr.Color, 0.4f),
                    Additive = true,
                    Drag = 1f,
                });
            }
            return;
        }

        // Кривизна: вектор скорости медленно поворачивается. Она у стрел нужна
        // для водяных и цепных, поэтому не трогаем магические снаряды.
        if (pr.IsArrow && pr.Curve != 0f)
        {
            float a = pr.Age * pr.Curve;
            float c = MathF.Cos(a);
            float s = MathF.Sin(a);
            pr.Vel = new Vector2(pr.Vel.X * c - pr.Vel.Y * s, pr.Vel.X * s + pr.Vel.Y * c);
        }

        if (pr.Homing > 0f)
        {
            EnemyLogic? best = null;
            float bestDist = 190f;
            for (int enemyIndex = 0; enemyIndex < game.Enemies.Count; enemyIndex++)
            {
                EnemyLogic enemy = game.Enemies[enemyIndex];
                if (enemy.Dead || enemy.SpawnTimer > 0f || enemy.Intangible || pr.Hits.Contains(enemy.Id)) continue;
                float d = Vector2.Distance(enemy.Pos, pr.Pos);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = enemy;
                }
            }
            if (best is not null)
            {
                Vector2 want = GameMath.Normalized(best.Pos - pr.Pos) * pr.Speed;
                pr.Vel = Vector2.Lerp(pr.Vel, want, MathF.Min(1f, pr.Homing * dt));
            }
        }

        Vector2 next = game.Level.Move(pr.Pos, pr.Vel * dt, pr.Radius);
        if (MathF.Abs(next.X - pr.Pos.X) < 0.001f && MathF.Abs(next.Y - pr.Pos.Y) < 0.001f && pr.Speed > 1f)
        {
            // Огонь на воде рикошетит, а маг когда упирается в стену просто
            // исчезает. Отскок зеркалит скорость, а не меняет её длину.
            if (pr.IsArrow && pr.BounceLeft > 0)
            {
                Vector2 moved = pr.Vel * dt;
                if (moved.X != 0f) pr.Vel = new Vector2(-pr.Vel.X, pr.Vel.Y);
                if (moved.Y != 0f) pr.Vel = new Vector2(pr.Vel.X, -pr.Vel.Y);
                pr.BounceLeft--;
                pr.BouncedThisFrame = true;
                pr.Hits.Clear();
                game.Effects.Burst(pr.Pos, pr.Color, 4, 50f, 1.8f, 0.2f);
                return;
            }

            if (pr.Explode) Explode(game, pr);
            else
            {
                game.Effects.Burst(pr.Pos, pr.Color, 5, 60f, 2f, 0.25f);
            }
            DropArrow(game, pr);
            pr.Dead = true;
            return;
        }
        pr.Pos = next;

        // Фьюзия проверяется на всём отрезке полёта, а не только при
        // попадании. Иначе огненная стрела должна была бы попасть в
        // ту же точку, где лежит водяной след, - а по замыслу она
        // просто пролетает сквозь него по прямой.
        if (pr.IsArrow && pr.Shooter is not null)
        {
            ArrowFusions.TryPlace(game, pr.Shooter, pr.FlightFrom, pr.Pos, pr.Element);
        }

        pr.TrailTimer -= dt;
        if (pr.TrailTimer <= 0f)
        {
            pr.TrailTimer = 0.018f;
            game.Effects.AddParticle(new Particle
            {
                Pos = pr.Pos,
                Vel = -pr.Vel * 0.12f,
                Life = 0.26f,
                MaxLife = 0.26f,
                Size = pr.Size * 1.5f,
                Color = pr.Color,
                Additive = true,
                Drag = 3f,
            });
        }

        // «Раскалённый пробой»: ПРОБОЙ калит землю огнём прямо на лету.
        //
        // Кладка идёт по таймеру, а не каждый кадр: иначе одна стрела
        // выкладывала бы сплошную ленту из сотни следов, а хранилище и так
        // держит потолок в 48 отметок и вытесняет самые старые.
        if (pr.PierceFireTrail && pr.IsArrow && pr.Shooter is not null)
        {
            pr.FireTrailTimer -= dt;
            if (pr.FireTrailTimer <= 0f)
            {
                pr.FireTrailTimer = 0.2f;

                PlayerLogic trailOwner = pr.Shooter;
                float mul = trailOwner.MarkPowerMul;
                RuneTier rune = RuneTiers.Get(pr.Element, pr.RuneLevel);
                trailOwner.Marks.Add(pr.Pos, MarkKind.Fire, pr.Element,
                    13f * mul, 1.4f * mul, 6f * mul * trailOwner.DamageMultiplier,
                    rune.Slow, rune.Pull, rune.Knockback,
                    0f, 0f, pr.Color, pr.OwnerShooter, trailOwner);
            }
        }

        if (pr.Hostile)
        {
            PlayerLogic p = game.Player;
            if (p.Alive && Vector2.Distance(pr.Pos, p.Pos) < pr.Radius + p.Radius)
            {
                p.TakeDamage(pr.Damage, pr.Pos);
                pr.Dead = true;
            }
            return;
        }

        // TODO(порт): блока попадания по сопернику нет - в этой версии нет
        // дуэли, а Owner у любого снаряда равен -1, поэтому условие и не
        // выполняется. Само условие и тело восстанавливаются из старой
        // версии дословно вместе с дуэлью.
        if (pr.Owner >= 0)
        {
        }

        for (int enemyIndex = 0; enemyIndex < game.Enemies.Count; enemyIndex++)
        {
            EnemyLogic enemy = game.Enemies[enemyIndex];
            if (enemy.Dead || enemy.SpawnTimer > 0f || enemy.Intangible) continue;
            if (pr.Hits.Contains(enemy.Id)) continue;
            if (Vector2.Distance(pr.Pos, enemy.Pos) > pr.Radius + enemy.Radius) continue;

            pr.Hits.Add(enemy.Id);
            float dmg = pr.Damage + pr.BonusDamage;

            // Бонус дальности: скупой стрелок бьёт через всю комнату сильнее,
            // но только за пределом MinRange.
            if (pr.IsArrow && pr.RangeBonus > 0f)
            {
                float d = Vector2.Distance(enemy.Pos, pr.ShooterPos);
                if (d > pr.MinRange) dmg *= 1f + pr.RangeBonus * (d - pr.MinRange) / 100f;
            }

            // «Добивание»: БЫСТРЫЙ заканчивает раненых. Бонус считается по
            // текущему здоровью цели в момент удара - это условие на цель,
            // а не копящийся стак, поэтому здесь нет ни счётчиков, ни
            // повторных срабатываний.
            if (pr.QuickFinish && enemy.MaxHp > 0f && enemy.Hp < enemy.MaxHp * 0.35f)
            {
                dmg *= 1.5f;
            }

            bool crit = pr.GuaranteedCrit || game.Rng.Chance(game.Player.CritChance);
            if (crit) dmg *= 2f;

            // «ПРИЗРАК»: касание отмечается сейчас, урон приходит чуть позже.
            if (pr.PhantomDelay > 0f)
            {
                game.PendingHits.Add(new PendingHit
                {
                    EnemyId = enemy.Id,
                    Damage = dmg,
                    From = pr.Pos,
                    Knockback = pr.Knockback,
                    Stun = pr.Stun,
                    Slow = pr.Slow,
                    Element = pr.Element,
                    Life = pr.PhantomDelay,
                    Color = pr.Color,
                    Shooter = pr.Shooter,
                    Owner = pr.OwnerShooter,
                    CriticalResolved = true,
                });
            }
            else
            {
                HitFrom(game, pr.Shooter ?? game.Player, enemy, dmg, pr.Pos, pr.Knockback, pr.Stun, pr.Slow, pr.Element, criticalResolved: true);
            }

            game.Effects.Burst(pr.Pos, pr.Color, 7, 90f, 2.5f, 0.28f);
            if (crit && Vector2.Distance(pr.Pos, game.Player.Pos) < 160f) game.Camera.Add(.4f);

            // Попадание возвращает натяжение и даёт фокус: это и есть цикл
            // стрелка, ради которого он не тратит ману.
            if (pr.IsArrow && pr.Shooter is not null) OnArrowHit(game, pr, crit);

            if (pr.Explode)
            {
                Explode(game, pr);
                DropArrow(game, pr);
                pr.Dead = true;
                return;
            }

            if (pr.Pierce-- <= 0)
            {
                // Цепной приём уходит к следующей цели вместо того, чтобы
                // просто исчезнуть после первой.
                if (pr.IsArrow && pr.ChainLeft > 0 && ChainTo(game, pr)) return;

                DropArrow(game, pr);
                pr.Dead = true;
                return;
            }
        }
    }

    /// <summary>
    /// Попадание стрелы: возврат натяжения, фокус за крит, отметка и
    /// запись в память колчана.
    ///
    /// Формула натяжения собрана из трёх слагаемых, а не из двух. В старой
    /// версии крит давал больше натяжения через отдельную проверку, и при
    /// переносе легко было потерять этот кусок, оставив только базовые 3.
    /// </summary>
private static void OnArrowHit(GameLogic game, Projectile pr, bool crit)
    {
        game.Effects.CastSpriteAt(pr.Pos, "arrow-" + Elements.FileTag(pr.Element), crit ? 34 : 24, .32f);
            PlayerLogic s = pr.Shooter!;
   s.StreakHit();

   // Стрела звучит отдельно от магии: по стуку слышно, что попадание
   // было твоим выстрелом, а не следом на земле.
  AudioHooks.ArrowHit?.Invoke();

        // Серия попаданий возвращает натяжение сильнее: с пятого попадания
        // подряд стрелок заметно устойчивее к расходу рун.
        var budget = pr.ResourceBudget ??= new ArrowResourceBudget();
        float refund = MathF.Min(budget.TensionLeft, ArcherCombat.TensionOnHit + (crit ? ArcherCombat.TensionOnCrit : 0f));
        budget.TensionLeft -= refund;
        s.Tension = MathF.Min(s.TensionMax, s.Tension + refund);

   // Фокус копится от попаданий, крит даёт втрое больше. Промах и урон
    // по стрелку его отнимают - иначе ресурс был бы только вверх.
        if (!budget.FocusGranted)
        {
            float gain = ArcherCombat.FocusOnHit + (budget.TimedRelease ? ArcherCombat.FocusOnPerfectShot : 0);
            if (crit) gain *= ArcherCombat.FocusGainCrit;
            if (s.Vel.LengthSquared() > 25f) gain *= .25f;
            s.Focus = MathF.Min(ArcherCombat.FocusMax, s.Focus + gain * s.FocusGainMul);
            budget.FocusGranted = true;
        }

        // Память ячейки: ячейка запоминает руну, которой по ней стреляли.
        if (pr.ArrowSlot >= 0 && pr.ArrowSlot < s.QuiverMemory.Length)
{
      s.QuiverMemory[pr.ArrowSlot] = pr.Element;
      s.QuiverMemoryLevel[pr.ArrowSlot] = pr.RuneLevel;
        }
    }

    /// <summary>
    /// Переход цепного приёма на ближайшую цель, к которой он ещё не
    /// бил. Возвращает true, если стрела улетела дальше.
    /// </summary>
    private static bool ChainTo(GameLogic game, Projectile pr)
    {
        EnemyLogic? best = null;
        float bestDist = 170f;
        for (int i = 0; i < game.Enemies.Count; i++)
        {
            EnemyLogic e = game.Enemies[i];
            if (e.Dead || e.SpawnTimer > 0f || e.Intangible) continue;
            if (pr.Hits.Contains(e.Id)) continue;
            float d = Vector2.Distance(e.Pos, pr.Pos);
            if (d < bestDist)
            {
                bestDist = d;
                best = e;
            }
        }

        if (best is null) return false;

        pr.ChainLeft--;
        pr.Hits.Clear();
        pr.Hits.Add(best.Id);

        // Переход мгновенный: попадание по новой цели происходит на
        // следующем кадре, но телепорт даёт ощущение разрыва между
        // двумя атаками, как у молнии.
        pr.Pos = best.Pos;
        pr.Vel = GameMath.Normalized(new Vector2(
            game.Rng.Range(-1f, 1f), game.Rng.Range(-1f, 1f))) * MathF.Max(260f, pr.Speed);
        pr.Curve = 0f;
        game.Effects.Burst(pr.Pos, pr.Color, 5, 70f, 2f, 0.22f);
        return true;
    }

/// <summary>
    /// Всё, что стрела оставляет после себя: зону приёма, след на земле и свет.
    /// Вызывается и при попадании, и при истечении времени жизни.
 /// </summary>
 private static void DropArrow(GameLogic game, Projectile pr)
    {
        // Приёмы-зоны обрабатываются раньше проверки IsArrow: носитель зоны
        // специально не стрела, иначе он не долетел бы до точки.
        if (pr.ZoneRadius > 0f && pr.Shooter is { } zoneOwner)
   {
 zoneOwner.Zones.Add(pr.Pos, pr.ArrowForm, pr.ZoneRadius, pr.ZoneLife,
    pr.ZoneDamage, pr.ZoneSlow, pr.ZonePull, pr.ZoneStun, pr.ZoneKnockback,
          pr.Color, pr.Element, pr.RuneLevel, zoneOwner, pr.OwnerShooter);

       game.Effects.Ring(pr.Pos, pr.ZoneRadius, pr.Color, 0.35f, 2f);
    return;
        }

        if (!pr.IsArrow || pr.Shooter is null) return;

        if (pr.DropKind != MarkKind.None)
      {
            // Приём-зона не оставляет следа: он и так остаётся на земле полем,
            // иначе одна стрела дала бы две сущности.
         if (!TechniqueSet.IsZone(pr.ArrowForm))
       {
                RuneTier rune = RuneTiers.Get(pr.Element, pr.RuneLevel);
                pr.Shooter.Marks.Add(pr.Pos, pr.DropKind, pr.Element, pr.MarkRadius,
   pr.MarkLife, pr.MarkDps, rune.Slow, rune.Pull, rune.Knockback,
    pr.LightRadius, pr.LightRadius * 2.2f, pr.Color,
                    pr.OwnerShooter, pr.Shooter);
     }
        }

   // Свет живёт дольше следа: он помогает целиться, а не показывает урон,
   // поэтому отдельным таймером.
   //
   // Проверка DropKind != Light обязательна: световая руна уже роняет маяк
        // через Drop, и без этой проверки на земле появлялось бы по два
        // маяка от одной стрелы.
        if (pr.DropKind != MarkKind.Light && pr.LightRadius > 0f && pr.LightLife > 0f)
     {
         pr.Shooter.Marks.Add(pr.Pos, MarkKind.Light, pr.Element, 6f,
         pr.LightLife, 0f, 0f, 0f, 0f, pr.LightRadius, pr.LightRadius * 2.2f,
    pr.Color, pr.OwnerShooter, pr.Shooter);
        }
    }
}

/// <summary>
/// Обновление систем, которые живут на земле: следы, зоны и раскрытие
/// тумана войны.
///
/// Вынесено из GameLogic, чтобы тот не знал про луковые контейнеры:
/// следами и зонами владеет каждый игрок, а не мир. В дуэли у каждого
/// свои, и общий список означал бы, что следы соперника попадут в сеть
/// дважды.
/// </summary>
internal static class ArrowSystems
{
    public static void Update(GameLogic game, float dt)
    {
        PlayerLogic p = game.Player;
        p.Marks.Update(dt, game);
        p.Zones.Update(dt, game);
        p.Marks.Reveal(game);
    }
}
