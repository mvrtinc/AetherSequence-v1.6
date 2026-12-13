using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Audio;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Simulation;
using AetherSequence.World;
using Color = Godot.Color;

#nullable enable

namespace AetherSequence.Entities;

internal static class BossDef
{
    public sealed record Data(
        string Name,
        BossKind Kind,
        float HpPerDepth,
        float Radius,
        float Speed,
        float ContactDamage,
        int XpValue,
        Color Tint,
        Color Crystal,
        Color Body,
        string Taunt);

    public static readonly Data[] All =
    {
        new("СТРАЖ ЭФИРА", BossKind.Warden, 100f, 13f, 34f, 18f, 120,
            GameMath.Rgb(255, 190, 120), GameMath.Rgb(150, 110, 255), GameMath.Rgb(64, 70, 96),
            "не дай Стражу дотронуться до тебя"),

        new("ГНИЛОЙ КОРОЛЬ", BossKind.RotKing, 148f, 14f, 30f, 20f, 160,
            GameMath.Rgb(206, 232, 168), GameMath.Rgb(150, 255, 190), GameMath.Rgb(86, 92, 76),
            "король зовёт костяную стражу - не дай ему собрать её"),

        new("ПЕПЕЛЬНЫЙ ГОЛЕМ", BossKind.AshGolem, 205f, 17f, 24f, 26f, 220,
            GameMath.Rgb(255, 148, 78), GameMath.Rgb(255, 208, 120), GameMath.Rgb(92, 56, 46),
            "скала проснулась: пока горит - она идёт"),
    };

    /// <summary>
    /// Босс для глубины. Глубины 5, 10 и 15 дают трёх разных.
    ///
    /// Индекс прижат к нулю снизу. В старой версии здесь стояло
    /// <c>All[(Math.Max(1, depth) / 5 - 1) % All.Length]</c>, и на глубине
    /// меньше пяти это давало индекс -1, то есть падение. На практике так
    /// не случалось: босс ставится только на глубинах, кратных пяти.
    /// Прижать здесь ничего не меняет для 5, 10 и 15, но убирает мину в
    /// индексе - иначе любой новый вызов с не-ареной уронит игру.
    /// </summary>
    public static Data ForDepth(int depth)
    {
        int slot = Math.Max(1, depth) / 5 - 1;
        return All[Math.Max(0, slot) % All.Length];
    }

    public static BossKind KindForDepth(int depth) => ForDepth(depth).Kind;
}

internal sealed partial class EnemyLogic
{
    public EnemyKind Kind;
    public Vector2 Pos;
    public Vector2 Vel;
    public float Radius = 6f;
    public float Hp = 20f;
    public float MaxHp = 20f;
    public float Speed = 40f;
    public float ContactDamage = 8f;

    /// <summary>Освещённость врага в этом кадре: 0 - тьма, 1 - полный свет.</summary>
    public float LightLevel;

    /// <summary>
    /// Источник освещённости точки мира.
    ///
    /// В старой версии его давал рендерер из маски света. Здесь маски нет:
    /// свет считает движок и рисует его узлами, поэтому пробует Godot-слой -
    /// он задаёт функцию. Пока она не задана, считается, что темноты нет,
    /// и поведение остаётся прежним.
    /// </summary>
    public static Func<Vector2, float>? LightProbe;

    /// <summary>
    /// Обновляет LightLevel из маски света. В дуэли и на аренах темноты нет,
    /// поэтому там всегда 1 и поведение остаётся прежним.
    /// </summary>
    private void LightAt(GameLogic game) => LightLevel = LightProbe?.Invoke(Pos) ?? 1f;

    /// <summary>
    /// Пробуждение. Разбуженный враг держится активным, пока не истечёт
    /// таймер, даже если свет погас: увидев игрока, он его не забудет.
    /// </summary>
    private void UpdateAwaken(float dt)
    {
        if (AwakenTimer > 0f) AwakenTimer = MathF.Max(0f, AwakenTimer - dt);

        // Свет сам по себе будит: если посох направлен прямо на врага.
        if (!Awakened && LightLevel > 0.45f)
        {
            Awakened = true;
            AwakenTimer = 10f;
        }
    }

    public float XpValue = 6f;
    public Color Tint = Godot.Colors.White;
    public float Flash;
    public float Stun;
    public float SlowFactor = 1f;
    public float SlowTimer;
    public float Angle;
    public int State;
    public float StateTimer;
    public float AttackCd;
    public bool Dead;
    public float DeathTimer;
    public float AnimTime;
    public float Wave;
    public int Id;
    public float ContactCd;
    public float Phase;
    public bool Intangible;
    public float Scale = 1f;
    public float SpawnTimer = 0.35f;
    public float TelegraphAngle;
    public float TelegraphLength = 90f;
public int PatternIndex;
    public float ChargeDir;
    public float Age;

    /// <summary>
 /// Сколько секунд враг остаётся видимым после волны «Эхо пустоты».
    ///
    /// Отдельное поле, а не флаг: у эха есть таймер, и без него контур
  /// либо горел бы вечно, либо исчезал бы в тот же кадр, когда волна
    /// дошла. Задаёт <c>SamuraiLogic</c>, гасится в <see cref="Update"/>,
  /// поэтому между комнатами и после смерти не остаётся ничего.
    /// </summary>
    public float EchoReveal;

    /// <summary>
    /// Разбужен ли враг. В темноте враги спят, пока игрок не зажжёт кристалл:
    /// свет в комнате будит тех, кто в ней есть, и притягивает тех, кто рядом.
    /// </summary>
    public bool Awakened;

    /// <summary>Сколько секунд враг остаётся разбуждённым.</summary>
    public float AwakenTimer;

    /// <summary>Боится света: в освещённом месте не бьёт и отступает.</summary>
    public bool FearsLight;

    /// <summary>Тянется к свету: сам идёт в освещённые комнаты.</summary>
    public bool DrawnToLight;

    private static int _nextId;

    public bool IsBoss => Kind == EnemyKind.Boss;

    /// <summary>Какой из трёх боссов (у обычных врагов - Warden по умолчанию).</summary>
    public BossKind Boss;

    /// <summary>Индекс босса в BossDef.All - для выбора набора частей спрайта.</summary>
    public int BossVariant;

    /// <summary>Имя босса для HUD.</summary>
    public string BossName = BossDef.All[0].Name;

    /// <summary>
    /// Считать ли врага для зачистки этажа.
    ///
    /// false ставят только элиты испытания: их волна - опциональная
    /// драка, и игрок, в зал не зашедший, не должен ждать её гибели,
    /// чтобы открылся выход. По этому же флагу считается строка
    /// «ОСТАЛОСЬ» в HUD.
    /// </summary>
    public bool CountsForClear = true;

    /// <summary>
    /// Элита испытания: поднята по входу в комнату и отличается
    /// опасным кольцом на полу. Цвет корпуса остался цветом вида -
    /// кольцо добавляет статус, не стирая того, во что бьёшь.
    /// </summary>
    public bool TrialElite;

    /// <summary>Кристалл в теле босса - задаётся палитрой темы.</summary>
    public Color BossCrystal = BossDef.All[0].Crystal;

    /// <summary>Основной цвет корпуса босса.</summary>
    public Color BossBody = BossDef.All[0].Body;

    /// <summary>Открытая враждебная зона: босс не стойкий, а телеграфит удар.</summary>
    public float ShockCooldown;

    public static EnemyLogic Create(EnemyKind kind, Vector2 pos, int depth, Rng rng)
    {
        EnemyLogic e = new() { Kind = kind, Pos = pos, Wave = rng.Range(0f, GameMath.Tau), Id = ++_nextId };
        float d = MathF.Max(0, depth - 1);
        switch (kind)
        {
            case EnemyKind.Slime:
                e.Radius = 7f;
                e.MaxHp = e.Hp = 22f + d * 3.2f;
                e.Speed = 46f;
                e.ContactDamage = 7f + d * 0.5f;
                e.XpValue = 6f + d * 0.4f;
                e.Tint = GameMath.Rgb(120, 230, 170);
                e.AttackCd = rng.Range(0.6f, 1.6f);
                // Слизни лезут к свету: как только кристалл зажжён, они идут туда.
                e.DrawnToLight = true;
                break;
            case EnemyKind.MiniSlime:
                e.Radius = 4f;
                e.MaxHp = e.Hp = 9f + d * 1.1f;
                e.Speed = 62f;
                e.ContactDamage = 5f;
                e.XpValue = 3f;
                e.Tint = GameMath.Rgb(150, 240, 190);
                e.Scale = 0.75f;
                e.StateTimer = rng.Range(0.2f, 0.6f);
                e.SpawnTimer = 0.15f;
                break;
            case EnemyKind.Knight:
                e.Radius = 6.5f;
                e.MaxHp = e.Hp = 56f + d * 7f;
                e.Speed = 52f;
                e.ContactDamage = 14f + d * 0.8f;
                e.XpValue = 14f + d * 0.9f;
                e.Tint = GameMath.Rgb(120, 255, 220);
                e.AttackCd = rng.Range(0.4f, 1.4f);
                break;
            case EnemyKind.Sentinel:
                e.Radius = 7f;
                e.MaxHp = e.Hp = 66f + d * 8f;
                e.Speed = 34f;
                e.ContactDamage = 8f + d * 0.4f;
                e.XpValue = 16f + d * 1.1f;
                e.Tint = GameMath.Rgb(102, 255, 224);
                e.AttackCd = rng.Range(0.6f, 1.6f);
                break;
            case EnemyKind.Shade:
                e.Radius = 5.5f;
                e.MaxHp = e.Hp = 32f + d * 4.4f;
                e.Speed = 74f;
                e.ContactDamage = 15f + d * 0.9f;
                e.XpValue = 11f + d * 0.7f;
                e.Tint = GameMath.Rgb(200, 170, 255);
                e.AttackCd = rng.Range(1.2f, 2.6f);
                // Тени боятся света: в освещённом не бьют и отходят в темноту.
                // Отсюда же они срывают зарядку - подойти вплотную в темноте проще.
                e.FearsLight = true;
                break;
            case EnemyKind.Boss:
            {
                BossDef.Data def = BossDef.ForDepth(depth);
                e.Boss = def.Kind;
                e.BossVariant = Math.Clamp(depth / 5 - 1, 0, BossDef.All.Length - 1);
                e.BossName = def.Name;
                e.BossCrystal = def.Crystal;
                e.BossBody = def.Body;
                e.Radius = def.Radius;
                e.MaxHp = e.Hp = 420f + d * def.HpPerDepth;
                e.Speed = def.Speed;
                e.ContactDamage = def.ContactDamage + d * 1.2f;
                e.XpValue = def.XpValue;
                e.Tint = def.Tint;
                e.AttackCd = 1.2f;
                e.ShockCooldown = 3f;
                break;
            }
        }
        EnemyPressure.Apply(e);
        return e;
    }

    public void Update(GameLogic game, float dt)
    {
Age += dt;
        AnimTime += dt;
        Flash = MathF.Max(0f, Flash - dt * 5f);
        SlowTimer -= dt;
        if (SlowTimer <= 0f) SlowFactor = 1f;
        ContactCd = MathF.Max(0f, ContactCd - dt);
  SpawnTimer = MathF.Max(0f, SpawnTimer - dt);
   AttackCd -= dt * EnemyPressure.AttackRate(this);
    EchoReveal = MathF.Max(0f, EchoReveal - dt);

        if (Dead)
        {
            DeathTimer -= dt;
            return;
        }

        if (Stun > 0f)
        {
            Stun -= dt;
            Vel *= MathF.Max(0f, 1f - 6f * dt);
            Integrate(game, dt);
            return;
        }

        Vector2 toPlayer = game.Player.Pos - Pos;
        float dist = toPlayer.Length();

        // Насколько врага сейчас освещён. Раньше такой проверки не было
        // вовсе, поэтому все враги вели себя одинаково в свете и в темноте.
        LightAt(game);
        UpdateAwaken(dt);

// В темноте и не разбуженный враг не двигается - он спит, пока
        // свет не дойдёт до него. Это и есть базовое правило новой механики.
        //
        // Исключение - слепой класс. Правило «спит в темноте» работает,
      // только пока игрок сам что-то излучает: у Самурая нет ни
        // факела, ни ореола, ни маяков, свет у него 0.015, и порог 0.3
        // не проходил никогда. Все враги на уровне оставались
     // дремлющими, ни один не подходил и не бил: класс без света был
        // не сложным, а неиграбельным. Теперь у него враги не спят.
   bool blindPlayer = game.Player.Class == PlayerClass.Samurai;

        bool dormant = !Awakened && LightLevel < 0.3f && !blindPlayer;
        if (dormant && !IsBoss)
        {
            // Сон отменяет замах Тени: таймер здесь не идёт, поэтому
            // оставленная неуязвимость иначе никогда не закончится.
            if (Kind == EnemyKind.Shade)
            {
                State = 0;
                StateTimer = 0f;
                Intangible = false;
                AttackCd = MathF.Max(AttackCd, .4f);
            }
            Vel *= MathF.Max(0f, 1f - 6f * dt);
            Integrate(game, dt);
            return;
        }

        // Страх света: в освещённом месте враг не идёт на игрока, а
        // отступает в темноту. Урон он при этом всё ещё может нанести вплотную.
        if (FearsLight && !IsBoss)
        {
            if (LightLevel > 0.5f && dist < 70f)
            {
                Vector2 away = GameMath.Normalized(Pos - game.Player.Pos);
                Vel += away * 190f * dt;
                Vel = GameMath.ClampLength(Vel, Speed * 0.9f);
                State = 0;
                Intangible = false;
                StateTimer = 0.2f;
                AttackCd = MathF.Max(AttackCd, 0.4f);
                Integrate(game, dt);
                return;
            }
        }

        switch (Kind)
        {
            case EnemyKind.Slime:
            case EnemyKind.MiniSlime:
                UpdateSlime(game, dt, dist);
                break;
            case EnemyKind.Knight:
                UpdateKnight(game, dt, dist, toPlayer);
                break;
            case EnemyKind.Shade:
                UpdateShade(game, dt, dist, toPlayer);
                break;
            case EnemyKind.Sentinel:
                UpdateSentinel(game, dt, dist, toPlayer);
                break;
            case EnemyKind.Boss:
                UpdateBoss(game, dt, dist, toPlayer);
                break;
        }

        SteerGroup(game, dt);
        Integrate(game, dt);
        TouchPlayer(game);
    }

    private bool HasAttackSlot(GameLogic game)
    {
        int committed = 0;
        foreach (EnemyLogic e in game.Enemies)
            if (e != this && !e.Dead && !e.IsBoss && e.Kind is EnemyKind.Knight or EnemyKind.Shade
                && e.State is 1 or 2 && Vector2.DistanceSquared(e.Pos, game.Player.Pos) < 220f * 220f)
                committed++;
        return committed < 2;
    }

    private void SteerGroup(GameLogic game, float dt)
    {
        if (IsBoss || State != 0 || Kind is EnemyKind.Slime or EnemyKind.MiniSlime) return;
        if (!EnemyNavigation.WalkClear(game.Level, Pos, game.Player.Pos, Radius))
            Vel = game.EnemyNavigation.Direction(game.Level, Pos, game.Player.Pos, Radius, game.Time) * Speed;
        else if (Kind == EnemyKind.Sentinel)
        {
            Vector2 toward = GameMath.Normalized(game.Player.Pos - Pos);
            float d = Vector2.Distance(Pos, game.Player.Pos);
            Vector2 desired = d < 85f ? -toward : d > 175f ? toward : GameMath.Rotate(toward, Id % 2 == 0 ? 1.57f : -1.57f) * .45f;
            Vel += desired * 150f * dt;
        }
        foreach (EnemyLogic e in game.Enemies)
        {
            if (e == this || e.Dead || e.SpawnTimer > 0) continue;
            Vector2 away = Pos - e.Pos;
            float distance = away.Length();
            if (distance > 0.1f && distance < Radius + e.Radius + 5f)
                Vel += away / distance * (Radius + e.Radius + 5f - distance) * 12f * dt;
        }
        Vel = GameMath.ClampLength(Vel, Speed);
    }

    private void Integrate(GameLogic game, float dt)
    {
        float factor = SlowFactor;
        Vector2 delta = Vel * (factor * dt);
        Vector2 next = game.Level.Move(Pos, delta, Radius);
        bool blocked = Vector2.DistanceSquared(next, Pos + delta) > 0.04f;
        if (blocked && Kind == EnemyKind.Knight && State == 2)
        {
            Stun = 1.5f;
            Vel = Vector2.Zero;
            game.Effects.Burst(Pos, Palette.WallEdge, 10, 80f, 2f, 0.35f);
            State = 3;
            StateTimer = 1.5f;
            if (Vector2.Distance(Pos, game.Player.Pos) < 160f) game.Camera.Add(1.5f);
        }
        if (blocked && IsBoss && Boss == BossKind.AshGolem && _bossChargeLeft > 0f)
        {
            _bossChargeLeft = 0f;
            Stun = 1.6f;
            State = 2;
            StateTimer = 1.8f;
            Vel = Vector2.Zero;
            game.Effects.Ring(Pos, 30f, Palette.WallEdge, .5f, 3f);
            if (Vector2.Distance(Pos, game.Player.Pos) < 200f) game.Camera.Add(3f);
        }
        Pos = next;
    }

    private void TouchPlayer(GameLogic game)
    {
        if (Intangible || ContactCd > 0f || game.State != GameState.Playing) return;
        PlayerLogic p = game.Player;
        float reach = Radius + p.Radius;
        if (Vector2.Distance(Pos, p.Pos) > reach) return;
        p.TakeDamage(ContactDamage, Pos);
        ContactCd = 0.6f;
        Vector2 push = GameMath.Normalized(p.Pos - Pos);
        Vel = push * (Kind == EnemyKind.Boss ? 90f : 150f);
    }

    private void UpdateSlime(GameLogic game, float dt, float dist)
    {
        StateTimer -= dt;
        if (StateTimer <= 0f)
        {
            State = State == 0 ? 1 : 0;
            StateTimer = State == 1 ? 0.45f : 0.5f;
            if (State == 1)
            {
                Vector2 dir = game.EnemyNavigation.Direction(game.Level, Pos, game.Player.Pos, Radius, game.Time);
                Vel = dir * (Speed * 2.4f);
            }
        }
        if (State == 0)
        {
            Vel *= MathF.Max(0f, 1f - 5f * dt);
        }
        Angle = MathF.Atan2(game.Player.Pos.Y - Pos.Y, game.Player.Pos.X - Pos.X);
        Scale = 1f + (State == 1 ? 0.12f : -0.08f) * GameMath.Clamp(1f - StateTimer * 2f, 0f, 1f);
    }

    private void UpdateKnight(GameLogic game, float dt, float dist, Vector2 toPlayer)
    {
        Angle = GameMath.ApproachAngle(Angle, GameMath.AngleOf(toPlayer), dt * 6f);
        switch (State)
        {
            case 1:
                StateTimer -= dt;
                if (StateTimer > 0.18f) TelegraphAngle = MathF.Atan2(toPlayer.Y, toPlayer.X);
                Vel *= MathF.Max(0f, 1f - 8f * dt);
                if (StateTimer <= 0f)
                {
                    State = 2;
                    StateTimer = 0.5f;
                    ChargeDir = TelegraphAngle;
                    Vel = GameMath.FromAngle(ChargeDir) * 340f;
                    game.Effects.Burst(Pos, Palette.Rgb(120, 255, 220), 8, 100f, 2f, 0.3f);
                }
                break;
            case 2:
                StateTimer -= dt;
                if (StateTimer <= 0f)
                {
                    State = 3;
                    StateTimer = 0.45f;
                    Vel *= 0.3f;
                }
                break;
            case 3:
                StateTimer -= dt;
                Vel *= MathF.Max(0f, 1f - 5f * dt);
                if (StateTimer <= 0f) State = 0;
                break;
            default:
                if (dist > 150f)
                {
                    Vel += game.EnemyNavigation.Direction(game.Level, Pos, game.Player.Pos, Radius, game.Time) * 240f * dt;
                    Vel = GameMath.ClampLength(Vel, Speed);
                }
                else
                {
                    Vel *= MathF.Max(0f, 1f - 4f * dt);
                    if (dist < 90f)
                    {
                        Vel += GameMath.Normalized(-toPlayer) * 120f * dt;
                    }
                }
                if (AttackCd <= 0f && dist < 190f && HasAttackSlot(game))
                {
                    if (dist < 165f && game.Level.LineClear(Pos, game.Player.Pos))
                    {
                        State = 1;
                        StateTimer = 0.62f;
                        AttackCd = 2.6f;
                    }
                    else if (dist > 70f && game.Level.LineClear(Pos, game.Player.Pos))
                    {
                        Shoot(game, 1, 0f, 118f, 9f, Palette.Rgb(120, 255, 220));
                        AttackCd = 2.1f;
                    }
                }
                break;
        }
    }

    private void UpdateShade(GameLogic game, float dt, float dist, Vector2 toPlayer)
    {
        float weave = GameMath.AngleOf(toPlayer) + MathF.Sin(AnimTime * 3.4f) * 0.6f;
        switch (State)
        {
            case 1:
                StateTimer -= dt;
                Intangible = StateTimer > 0f;
                // Направление замаха обновляется вслед за игроком и видно
                // в телеграфе: Тень ринется туда, куда игрок смотрит в
                // момент рывка, и без индикации уклонение было бы угадыванием.
                if (StateTimer > 0.18f) TelegraphAngle = MathF.Atan2(toPlayer.Y, toPlayer.X);
                Vel *= MathF.Max(0f, 1f - 6f * dt);
                if (StateTimer <= 0f)
                {
                    State = 2;
                    StateTimer = 0.3f;
                    Intangible = false;
                    Angle = TelegraphAngle;
                    Vel = GameMath.FromAngle(Angle) * 430f;
                    game.Effects.Burst(Pos, Palette.Rgb(200, 170, 255), 10, 90f, 2.5f, 0.3f);
                }
                break;
            case 2:
                StateTimer -= dt;
                if (StateTimer <= 0f)
                {
                    State = 0;
                    Vel *= 0.2f;
                    AttackCd = 2.4f;
                }
                break;
            default:
                if (AttackCd <= 0f && dist < 180f && game.Level.LineClear(Pos, game.Player.Pos) && HasAttackSlot(game))
                {
                    State = 1;
                    StateTimer = 0.65f;
                    break;
                }
                Vector2 route = game.EnemyNavigation.Direction(game.Level, Pos, game.Player.Pos, Radius, game.Time);
                if (dist > 65f && EnemyNavigation.WalkClear(game.Level, Pos, game.Player.Pos, Radius))
                    route = GameMath.Rotate(route, Id % 2 == 0 ? 0.5f : -0.5f);
                Vel += route * 320f * dt;
                Vel = GameMath.ClampLength(Vel, Speed);
                break;
        }
        if (State == 0) Angle = GameMath.AngleOf(Vel);
    }

    private void UpdateSentinel(GameLogic game, float dt, float dist, Vector2 toPlayer)
    {
        if (State != 1 || StateTimer > .18f)
            Angle = GameMath.ApproachAngle(Angle, GameMath.AngleOf(toPlayer), dt * 1.6f);
        Vel *= MathF.Max(0f, 1f - 6f * dt);

        switch (State)
        {
            // Прицеливание: веер виден заранее, и игрок может уйти из
            // полосы огня. Без фазы прицела залп из трёх болтов приходил
            // внезапно, а уклонение сводилось к везению.
            case 1:
                StateTimer -= dt;
                if (StateTimer <= 0f)
                {
                    State = 0;
                    Shoot(game, 3, 0.36f, 132f, 10f, Palette.Rgb(102, 255, 224), Angle);
                    AttackCd = 1.9f;
                    game.Effects.Burst(Pos + GameMath.FromAngle(Angle) * 7f, Palette.Rgb(102, 255, 224), 6, 70f, 2f, 0.25f);
                }
                break;
            default:
                if (AttackCd <= 0f && dist < 230f && game.Level.LineClear(Pos, game.Player.Pos)
                    && game.Enemies.Count(e=>!e.Dead && e.Kind==EnemyKind.Sentinel && e.State==1
                        && Vector2.DistanceSquared(e.Pos,game.Player.Pos)<230f*230f)<2)
                {
                    Angle=GameMath.AngleOf(toPlayer);
                    State = 1;
                    StateTimer = SentinelAimSeconds;
                }
                break;
        }
    }

    private void Shoot(GameLogic game, int count, float spread, float speed, float damage, Color color, float? lockedAngle=null)
    {
        Vector2 dir = lockedAngle.HasValue ? GameMath.FromAngle(lockedAngle.Value)
            : GameMath.Normalized(game.Player.Pos - Pos);
        for (int i = 0; i < count; i++)
        {
            float a = count == 1 ? 0f : (i / (float)(count - 1) - 0.5f) * spread;
            SpawnBolt(game, GameMath.Rotate(dir, a) * speed, damage, color);
        }
    }

    private void SpawnBolt(GameLogic game, Vector2 vel, float damage, Color color)
    {
        Projectile p = new()
        {
            Pos = Pos + GameMath.Normalized(vel) * (Radius + 3f),
            Vel = vel * 1.4f,
            Damage = damage * 1.55f,
            Color = color,
            Element = Element.Light,
            Hostile = true,
            Radius = 4f,
            Size = 4f,
            Life = 5f,
            Style = ProjectileStyle.Orb,
        };
        game.Projectiles.Add(p);
        game.Effects.Burst(p.Pos, color, 4, 60f, 2f, 0.2f);
    }

    public void Hurt(GameLogic game, float amount, Vector2 from, Element element, float knockback, float stun, float slow = 0f)
    {
        if (Dead || SpawnTimer > 0f) return;
        if (Intangible) return;

        // Реальный урон - это убранное здоровье, а не объём выстрела:
        // при добивании хватило бы одного броска в мишень с пятью
        // процентами, чтобы итоги залпами раздулись вдвое. Перебой
        // в счёт не идёт.
        game.DamageDealt += MathF.Min(amount, MathF.Max(0f, Hp));

        Hp -= amount;
        Flash = 1f;
        if (knockback > 0f)
        {
            Vector2 dir = GameMath.Normalized(Pos - from);
            if (dir.LengthSquared() > 0.01f) Vel += dir * knockback;
        }
        if (stun > 0f && !IsBoss) Stun = MathF.Max(Stun, stun);
        if (slow > 0f)
        {
            SlowFactor = 1f - slow;
            SlowTimer = 2.2f;
        }
        game.Effects.Burst(Pos, Tint, 5, 70f, 2f, 0.25f);
        game.Effects.Label(Pos + new Vector2(game.Rng.Range(-4f, 4f), -Radius - 4f), $"{MathF.Round(amount)}", element == Element.Light ? Palette.Rgb(255, 240, 190) : Godot.Colors.White);
        if (Hp <= 0f) Die(game);
        else if (IsBoss) AudioHooks.BossPhase?.Invoke();
    }

    private void Die(GameLogic game)
{
   if (Dead) return;
        Dead = true;
        DeathTimer = 0.32f;
   Hp = 0f;
        if (SummonerId != 0 && !game.Enemies.Any(e => !e.Dead && e.SummonerId == SummonerId))
            game.Enemies.FirstOrDefault(e => !e.Dead && e.Id == SummonerId)?.OpenBossWindow();

  // У босса свой звук: он длинный и низкий, и обычный хруст слизня
        // на его месте не читается как смерть. Раньше рёв звучал при
        // каждой смерти - на волне слизней экран превращался в хор.
    if (IsBoss)
        {
            AudioHooks.BossRoar?.Invoke();
            game.HitStop(0.18f);
            game.Camera.Add(4.5f);
        }
        else
        {
            AudioHooks.EnemyDeath?.Invoke();
            // Короткая пауза только у «весомых» врагов: смерть мелочи
            // не должна останавливать темп залпа.
            if (Kind != EnemyKind.MiniSlime) game.HitStop(0.045f);
        }

        game.Kills++;
        game.Score += (int)(XpValue * 2f);
        game.Player.AddMana(game.Player.ManaOnKill);

        // Вспышка и кольцо смерти. Белое ядро поверх цвета вида читается
        // даже в темноте: игрок видит, что цель убита, а не «пропала».
        game.Effects.Burst(Pos, Godot.Colors.White, 8, 150f, 2.2f, 0.22f);
        game.Effects.Burst(Pos, Tint, 18, 130f, 3f, 0.5f);
        game.Effects.Ring(Pos, Radius * 2.6f, Tint, 0.35f, 2f);
        game.Effects.Ring(Pos, Radius * 1.4f, Godot.Colors.White, 0.22f, 1.5f);

        if (Kind == EnemyKind.Slime)
        {
            for (int i = 0; i < 2; i++)
            {
                Vector2 offset = game.Rng.InsideCircle(9f);
                Vector2 p = Pos + offset;
                if (game.Level.OverlapsSolid(p.X, p.Y, 4f)) p = Pos;
                EnemyLogic mini = Create(EnemyKind.MiniSlime, p, game.Depth, game.Rng);
                mini.Vel = offset * 3f;
                game.Enemies.Add(mini);
            }
        }

        int xpDrops = Math.Max(1, (int)(XpValue / 5f));
        for (int i = 0; i < xpDrops; i++)
        {
            game.SpawnPickup(PickupKind.Xp, Pos, 4f + XpValue / xpDrops);
        }
        float roll = game.Rng.NextFloat();
        if (roll < 0.3f) game.SpawnPickup(PickupKind.Mana, Pos, 6f);
        else if (roll < 0.36f && game.Player.Hp < game.Player.MaxHp * 0.6f) game.SpawnPickup(PickupKind.Health, Pos, 10f);
    }

    // --- Данные для отрисовки.
    //
    // В старой версии всё это считалось прямо в Draw. Здесь числа остались
    // теми же, но вынесены наружу: слой Godot читает их и рисует сам,
    // поэтому логику можно проверять без запуска движка.

    /// <summary>
    /// Спрайт текущего вида. У босса спрайта нет - он рисуется частями
    /// (BossParts / RotKingParts / AshGolemParts по <see cref="BossVariant"/>).
    /// </summary>
    public AetherSequence.Art.Sprite? Sprite => Kind switch
    {
        EnemyKind.Slime => Sprites.Slime,
        EnemyKind.MiniSlime => Sprites.SlimeMini,
        EnemyKind.Knight => Sprites.Knight,
        EnemyKind.Shade => Sprites.Shade,
        EnemyKind.Sentinel => Sprites.Sentinel,
        _ => null,
    };

    /// <summary>Прозрачность врага: призрачный Тень видно наполовину.</summary>
    public float Alpha => Intangible ? 0.45f : 1f;

    /// <summary>Покачивание по вертикали, чтобы враг жил.</summary>
    public float Bob => MathF.Sin(AnimTime * 4f + Wave) * 1.1f;

    /// <summary>Рыцарь разворачивается спиной, когда игрок уходит за него.</summary>
    public bool Flip => Kind == EnemyKind.Knight && MathF.Cos(Angle) < 0f;

    /// <summary>Дыхание спрайта: едва заметное изменение размера.</summary>
    public float Breathe => 1f + 0.045f * MathF.Sin(AnimTime * 3.2f + Wave);

    /// <summary>Размер рисунка: спрайта вида или набора частей босса.</summary>
    public Vector2 DrawSize
    {
        get
        {
            if (IsBoss) return new Vector2(Sprites.BossWidthFor(Boss), Sprites.BossHeightFor(Boss));

            AetherSequence.Art.Sprite? sprite = Sprite;
            if (sprite is null) return Vector2.Zero;

            float sq = Scale;
            float sx = 1f / MathF.Max(0.4f, sq);
            return new Vector2(sprite.Width * sx, sprite.Height * sq);
        }
    }

    /// <summary>Левый верхний угол рисунка в мировых координатах.</summary>
    public Vector2 DrawOrigin
    {
        get
        {
            Vector2 size = DrawSize;
            float dx = Pos.X - size.X * 0.5f;
            float dy = Kind switch
            {
                EnemyKind.Slime or EnemyKind.MiniSlime => Pos.Y - size.Y * 0.5f + Bob,
                EnemyKind.Shade => Pos.Y - size.Y + Radius * 1.6f + Bob,
                _ => Pos.Y - size.Y + Radius + Bob,
            };
            return new Vector2(dx, dy);
        }
    }

    /// <summary>Тёмный контур вокруг силуэта, расширенный на пиксель.</summary>
    public static Color OutlineColor => GameMath.Rgb(6, 5, 12);

    /// <summary>Прозрачность контура.</summary>
    public float OutlineAlpha => 0.8f * Alpha;

    /// <summary>Прозрачность пятна тени под врагом.</summary>
    public float ShadowAlpha => 0.38f * Alpha;

    /// <summary>Тень рисуется под телом, с привязкой к низу радиуса.</summary>
    public Vector2 ShadowOffset => new(0f, Radius * 0.8f);

    public float ShadowRadius => Radius * 0.95f;

    /// <summary>Светится ли враг своим Tint - у боссов кристалл в теле.</summary>
    public bool HasTint => Tint.A > 0;

    /// <summary>Пульс собственного свечения. Время - игровое, от слоя отрисовки.</summary>
    public float GlowPulse(float time) => (0.16f + 0.1f * MathF.Sin(time * 3f + Wave)) * Alpha;

    public float GlowRadius => Radius * 2.1f;

    /// <summary>
    /// Кольцо замаха рыцаря: рисуется, пока идёт телеграф удара.
    /// </summary>
    public bool ShowChargeTelegraph => State == 1 && Kind == EnemyKind.Knight;

    /// <summary>Тень замахивается перед рывком: виден клин направления.</summary>
    public bool ShowShadeTelegraph => State == 1 && Kind == EnemyKind.Shade;

    /// <summary>Сентинел целится: виден веер будущих болтов.</summary>
    public bool ShowSentinelAim => State == 1 && Kind == EnemyKind.Sentinel;

    /// <summary>Прыжок слизня: короткий импульс перед отрывом.</summary>
    public bool ShowJumpTelegraph => State == 0 && StateTimer < SlimeWindup &&
        (Kind == EnemyKind.Slime || Kind == EnemyKind.MiniSlime);

    /// <summary>Сколько длится замах каждого вида - для полосы прогресса.</summary>
    public float WindupSeconds => Kind switch
    {
        EnemyKind.Shade => ShadeWindup,
        EnemyKind.Sentinel => SentinelAimSeconds,
        _ => KnightWindup,
    };

    /// <summary>Сколько длится замах рыцаря, Тени и прицел Сентинела.</summary>
    public const float KnightWindup = 0.62f;

    public const float ShadeWindup = 0.65f;

    public const float SentinelAimSeconds = 0.5f;

    /// <summary>За сколько секунд до прыжка слизень подаёт сигнал.</summary>
    public const float SlimeWindup = 0.25f;

    /// <summary>Насколько заполнена полоса замаха: 0 - только основа, 1 - весь размах.</summary>
    public float TelegraphProgress => GameMath.Clamp01(1f - StateTimer / WindupSeconds);

    /// <summary>Пульс подсветки на теле врага, когда он замахнулся.</summary>
    public float TelegraphPulse(float time) => 0.5f + 0.5f * MathF.Sin(time * 22f);

    /// <summary>Кольцо вокруг призрачного врага.</summary>
    public static Color IntangibleRingColor => GameMath.Rgb(200, 170, 255);

    /// <summary>Полоска здоровья: ширина и высота над врагом.</summary>
    public float HpBarWidth => Radius * 2.6f;

    public Vector2 HpBarOrigin => new(Pos.X - HpBarWidth * 0.5f, Pos.Y - Radius - 6f);

    /// <summary>Полоска показывается, только когда враг ранен и он не босс.</summary>
    public bool ShowHpBar => Hp < MaxHp * 0.999f && !IsBoss;

    public float Hp01 => GameMath.Clamp01(Hp / MaxHp);

    /// <summary>Прозрачность при смерти.</summary>
    public float DeathAlpha => GameMath.Clamp01(DeathTimer / 0.32f);

    /// <summary>Прогресс появления: 0 - только вспышка, 1 - враг виден целиком.</summary>
    public float SpawnProgress => 1f - SpawnTimer / 0.35f;

    /// <summary>Пока враг проявляется, он рисуется только кольцом на полу.</summary>
    public bool OnlySpawnRing => SpawnTimer > 0f && !IsBoss && SpawnProgress < 0.6f;

    /// <summary>Радиус кольца при появлении.</summary>
    public float SpawnRingRadius => Radius + (1f - SpawnProgress) * 8f;
}
