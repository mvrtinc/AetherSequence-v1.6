#nullable enable

using System.Numerics;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using Color = Godot.Color;


/// <summary>
/// Приземляющаяся зона стрелка. Это «поле» и «ловушка» из спецификации:
/// приёмы, которые ставят объект на землю, а не летят сами.
///
/// Отдельный класс, а не переиспользование MagicField, потому что у мага
/// поле бьёт всех, включая того, кто его поставил, а у стрелка ловушка
/// не должна кусать владельца. И ещё потому, что поле мага не видит
/// соперника в дуэли, а стрелку нужно и то и другое.
/// </summary>
internal sealed class ArrowZone
{
    public Vector2 Pos;

    /// <summary>Поле или ловушка: ловушка взрывается один раз и не бьёт владельца.</summary>
    public ArrowForm Form;

    public float Radius;
    public float Life;
    public float MaxLife;

    public float Damage;
    public float Slow;
    public float Pull;
    public float Stun;
    public float Knockback;

    public Color Tint;

    /// <summary>Стихия приёма: по ней и по руне считается финальный урон.</summary>
    public Element Element;

    /// <summary>Уровень руны выстрела: поле мага не знает про руны, стрелок знает.</summary>
    public int RuneLevel;

    public PlayerLogic? ShooterPlayer;
    public byte Shooter;

    /// <summary>
    /// Ловушка взводится, а не бьёт сразу: иначе можно было бы ставить
    /// её под собственные ноги.
    /// </summary>
    public float ArmDelay;

    public bool Armed => ArmDelay <= 0f;

    /// <summary>Сработала ли ловушка. Поставленная ловушка тратится один раз.</summary>
    public bool Spent;

    /// <summary>Общий тик урона на систему, а не на зону.</summary>
    public float Tick = 0.3f;

    /// <summary>Фаза вращения: соседние зоны выглядят по-разному.</summary>
    public float Wave;

    public float Life01 => MaxLife <= 0f ? 0f : GameMath.Clamp01(Life / MaxLife);

    /// <summary>Сколько зона прожила. Крутится воронка поля по этой фазе.</summary>
    public float Age;
}

/// <summary>
/// Зоны на земле, поставленные стрелком.
///
/// Живут у каждого игрока свои: в дуэли иначе зоны соперника попали бы
/// в сетевой снимок дважды и обновлялись бы чужой тик.
/// </summary>
internal sealed class ArrowZoneSystem
{
    /// <summary>Потолок одновременных зон: больше - уже нечитаемо в темноте.</summary>
    public const int MaxZones = 12;

    /// <summary>Общий тик урона на все зоны разом.</summary>
    private const float Tick = 0.3f;

    /// <summary>Сколько ловушка взводится. Заметно, иначе это просто второй взрыв.</summary>
    private const float TrapArm = 0.35f;

    public readonly List<ArrowZone> Zones = new();

    private Rng _rng = new(1u);

    public void SetSeed(uint seed) => _rng = new Rng(seed == 0u ? 1u : seed);

    public void Clear() => Zones.Clear();

    /// <summary>Поставить зону. При переполнении вытесняется самая старая.</summary>
    public ArrowZone Add(Vector2 pos, ArrowForm form, float radius, float life, float damage,
        float slow, float pull, float stun, float knockback, Color tint,
        Element element, int runeLevel, PlayerLogic? shooter, byte shooterId)
    {
        if (Zones.Count >= MaxZones) Zones.RemoveAt(0);

        ArrowZone zone = new()
        {
            Pos = pos,
            Form = form,
            Radius = radius,
            Life = life,
            MaxLife = life,
            Damage = damage,
            Slow = slow,
            Pull = pull,
            Stun = stun,
            Knockback = knockback,
            Tint = tint,
            Element = element,
            RuneLevel = runeLevel,
            ShooterPlayer = shooter,
            Shooter = shooterId,
            ArmDelay = form == ArrowForm.Trap ? TrapArm : 0f,
            Wave = _rng.Range(0f, GameMath.Tau),
        };

        Zones.Add(zone);
        return zone;
    }

    /// <summary>
    /// Обновить зоны. Урон тикает раз в 0.3 с на все зоны разом, а не на
    /// каждую: десяток зон не должен превращаться в десяток проходов
    /// по врагам каждый кадр.
    /// </summary>
    public void Update(float dt, GameLogic game)
    {
        for (int i = Zones.Count - 1; i >= 0; i--)
        {
            ArrowZone z = Zones[i];
            z.Life -= dt;
            z.Age += dt;
            if (z.ArmDelay > 0f) z.ArmDelay -= dt;

            if (z.Life <= 0f)
            {
                Zones.RemoveAt(i);
                continue;
            }

            z.Tick -= dt;
            if (z.Tick > 0f) continue;
            z.Tick = Tick;

            TickZone(game, z);
        }
    }

    private static void TickZone(GameLogic game, ArrowZone z)
    {
        PlayerLogic shooter = z.ShooterPlayer ?? game.Player;

        if (z.Form == ArrowForm.Trap)
        {
            // Ловушка не тикает уроном: она ждёт, пока кто-то в неё войдёт,
            // и тратится один раз. Тик здесь только на проверку входа.
            if (z.Spent || !z.Armed) return;

            for (int e = 0; e < game.Enemies.Count; e++)
            {
                EnemyLogic enemy = game.Enemies[e];
                if (enemy.Dead || enemy.SpawnTimer > 0f || enemy.Intangible) continue;
                if (Vector2.Distance(enemy.Pos, z.Pos) > z.Radius + enemy.Radius) continue;

                Detonate(game, z, shooter);
                return;
            }

            return;
        }

        // Поле: тянет и бьёт постоянно. К концу жизни слабеет, иначе зона
        // держалась бы на максимуме почти всё время своего существования.
        float scale = z.Life01 > 0.35f ? 1f : 0.35f + 0.65f * (z.Life01 / 0.35f);

        for (int e = 0; e < game.Enemies.Count; e++)
        {
            EnemyLogic enemy = game.Enemies[e];
            if (enemy.Dead || enemy.SpawnTimer > 0f || enemy.Intangible) continue;

            float reach = z.Radius + enemy.Radius;
            float dist = Vector2.Distance(enemy.Pos, z.Pos);
            if (dist > reach) continue;

            if (z.Pull > 0f && dist > 1f)
            {
                enemy.Vel -= GameMath.Normalized(enemy.Pos - z.Pos) * z.Pull * Tick;
            }

            CombatUtil.HitFrom(game, shooter, enemy, z.Damage * Tick * scale, z.Pos,
                z.Knockback * Tick, z.Stun * Tick, z.Slow, z.Element);
        }

        game.Effects.Burst(z.Pos + game.Rng.InsideCircle(z.Radius * 0.75f), z.Tint, 2, 45f, 2f, 0.3f);
    }

    /// <summary>
    /// Ловушка сработала: урон по площади, зона тратится.
    ///
    /// Владельца не бьёт - это и есть смысл ловушки, иначе приём был бы
    /// обычным взрывом с задержкой.
    /// </summary>
    private static void Detonate(GameLogic game, ArrowZone z, PlayerLogic shooter)
    {
        z.Spent = true;
        z.Life = 0f;

        RuneTier rune = RuneTiers.Get(z.Element, z.RuneLevel);
        float damage = z.Damage * (1f + rune.DamageMul * 0.5f);

        game.Effects.Burst(z.Pos, z.Tint, 16, 170f, 3f, 0.4f);
        // Ловушка тикает, и срабатывание выглядит как ловушка: сетка
        // на полу, а не круг в воздухе.
        game.Effects.RingArt(z.Pos, z.Radius * 1.4f, z.Tint, 0.3f, "fx_arrow_trap", 2f);
        game.Camera.Add(1.2f);

        for (int e = 0; e < game.Enemies.Count; e++)
        {
            EnemyLogic enemy = game.Enemies[e];
            if (enemy.Dead || enemy.SpawnTimer > 0f || enemy.Intangible) continue;
            if (Vector2.Distance(enemy.Pos, z.Pos) > z.Radius + enemy.Radius) continue;

            CombatUtil.HitFrom(game, shooter, enemy, damage, z.Pos,
                z.Knockback + rune.Knockback, z.Stun, z.Slow + rune.Slow, z.Element);

            // Руна замедления работает и на саму ловушку: FFFF на воде даёт
            // замедление и след, а ловушка просто усиливает то, что уже есть.
            if (rune.Explode > 0f)
            {
                CombatUtil.ExplodeAt(game, z.Pos, damage * 0.5f, z.Element, z.Tint, shooter);
            }
        }
    }
}
