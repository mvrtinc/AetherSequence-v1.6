#nullable enable

using System.Numerics;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using Color = Godot.Color;


/// <summary>
/// След на земле, оставленный стрелой. Это общий механизм для трёх вещей
/// из спецификации: горящий след огненной стрелы, лужа водяной, и
/// взаимодействие двух стрел через него - огненная стрела оставила след,
/// ветровая прошла через него, получилось огненное торнадо.
///
/// След тикает уроном, светит (световой) и раскрывает туман войны.
/// </summary>
internal sealed class ArrowMark
{
    public Vector2 Pos;
    public MarkKind Kind;

    /// <summary>Стихия, оставившая след: по ней фьюзии узнают, с чем столкнулись.</summary>
    public Element Owner;

    public float Radius;
    public float Life;
    public float MaxLife;
    public float Dps;
    public float Slow;
    public float Pull;
    public float Knockback;

    /// <summary>Кто оставил след: 0 - хост дуэли, 1 - гость, 255 - одиночная игра.</summary>
    public byte Shooter;

    /// <summary>Стрелок, оставивший след. Нужен для крита и лечения от урона следа.</summary>
    public PlayerLogic? ShooterPlayer;

    /// <summary>Радиус света для MarkKind.Light, иначе ноль.</summary>
    public float LightRadius;

    /// <summary>Радиус раскрытия тумана войны, ноль - не раскрывает.</summary>
    public float RevealRadius;

    public Color Tint;

    /// <summary>Фаза для покачивания - у соседних следов разная.</summary>
    public float Wave;

    public bool Alive => Life > 0f;

    public float Life01 => MaxLife > 0f ? GameMath.Clamp01(Life / MaxLife) : 0f;
}

/// <summary>
/// Хранилище следов. Обновляется раз в кадр, читается рендером для света
/// и тумана войны. Следов бывает много, поэтому у каждого свой таймер
/// жизни и никаких общих контейнеров эффектов.
/// </summary>
internal sealed class MarkSystem
{
    /// <summary>Потолок одновременных следов: больше - уже нечитаемо и дорого.</summary>
    public const int MaxMarks = 48;

    /// <summary>Общий тик урона на систему, а не на след.</summary>
    private const float Tick = 0.3f;

    public readonly List<ArrowMark> Marks = new();

    private float _timer;
    private Rng _rng = new(1u);

    public void SetSeed(uint seed) => _rng = new Rng(seed == 0u ? 1u : seed);

    public void Clear() => Marks.Clear();

    /// <summary>
    /// Поставить след. При переполнении вытесняется самый старый - свежий
    /// след важнее, потому что он отвечает за только что выстреленную руну.
    /// </summary>
    public ArrowMark Add(Vector2 pos, MarkKind kind, Element owner, float radius,
        float life, float dps, float slow, float pull, float knockback,
        float lightRadius, float revealRadius, Color tint, byte shooter, PlayerLogic? shooterPlayer)
    {
        if (Marks.Count >= MaxMarks) Marks.RemoveAt(0);

        ArrowMark mark = new()
        {
            Pos = pos,
            Kind = kind,
            Owner = owner,
            Radius = radius,
            Life = life,
            MaxLife = life,
            Dps = dps,
            Slow = slow,
            Pull = pull,
            Knockback = knockback,
            LightRadius = lightRadius,
            RevealRadius = revealRadius,
            Tint = tint,
            Shooter = shooter,
            ShooterPlayer = shooterPlayer,
            Wave = _rng.Range(0f, GameMath.Tau),
        };
        Marks.Add(mark);
        return mark;
    }

    /// <summary>
    /// Урон от следов раз в 0.3 с. Тик общий на систему, поэтому десяток
    /// следов не превращается в десяток проверок на каждого врага в кадре.
    /// </summary>
    public void Update(float dt, GameLogic game)
    {
        _timer -= dt;
        bool damageTick = _timer <= 0f;
        if (damageTick) _timer = Tick;

        for (int i = Marks.Count - 1; i >= 0; i--)
        {
            ArrowMark m = Marks[i];
            m.Life -= dt;
            if (m.Life <= 0f)
            {
                Marks.RemoveAt(i);
                continue;
            }

            if (!damageTick || m.Dps <= 0f) continue;

            // Урон слабеет к концу жизни: иначе пятно на полу резко исчезало бы.
            float dps = m.Dps * m.Life01;

            for (int e = 0; e < game.Enemies.Count; e++)
            {
                EnemyLogic enemy = game.Enemies[e];
                if (enemy.Dead || enemy.SpawnTimer > 0f || enemy.Intangible) continue;

                float reach = m.Radius + enemy.Radius;
                Vector2 d = enemy.Pos - m.Pos;
                float dist = d.Length();
                if (dist > reach) continue;

                // Притягивание мгновенное, а не импульсом: след не двигается,
                // и импульс по скорости тут не работал бы.
                if (m.Pull > 0f && dist > 1f)
                {
                    enemy.Vel -= GameMath.Normalized(d) * m.Pull * Tick;
                }

                // Урон от имени стрелка, который оставил след, а не от
                // последнего кастера: в дуэли это разные игроки.
                CombatUtil.HitFrom(game, m.ShooterPlayer ?? game.Player, enemy,
                    dps * Tick, m.Pos, m.Knockback * Tick, 0f, m.Slow, m.Owner);
            }
        }
    }

    /// <summary>
    /// Найти след, через который проходит отрезок. Используется фьюзиями:
    /// огненная стрела оставила след, ветровая его пересекает - получается
    /// огненное торнадо.
    ///
    /// След той же стихии пропускается, иначе каждая стрела срабатывала бы
    /// о свой собственный след.
    /// </summary>
    public ArrowMark? Crosses(Vector2 from, Vector2 to, Element arrow, out float t)
    {
        t = 0f;
        ArrowMark? best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < Marks.Count; i++)
        {
            ArrowMark m = Marks[i];
            if (m.Kind == MarkKind.None) continue;
            if (m.Owner == arrow) continue;

            float reach = m.Radius + 6f;
            if (CombatUtil.DistToSegment(m.Pos, from, to) > reach) continue;

            float d = Vector2.Distance(m.Pos, from);
            if (d >= bestDist) continue;
            bestDist = d;
            best = m;
        }

        if (best is not null)
        {
            Vector2 ab = to - from;
            float len = ab.Length();
            if (len > 0.001f)
            {
                t = GameMath.Clamp01(Vector2.Dot(best.Pos - from, ab) / (len * len));
            }
        }

        return best;
    }

    /// <summary>Раскрыть туман войны вокруг следов, которые светят.</summary>
    public void Reveal(GameLogic game)
    {
        for (int i = 0; i < Marks.Count; i++)
        {
            ArrowMark m = Marks[i];
            if (m.RevealRadius <= 0f) continue;
            game.Level.MarkExplored(m.Pos, m.RevealRadius);
        }
    }

    /// <summary>
    /// Собрать источники света от следов. Godot-слой превращает их в узлы
    /// PointLight2D каждый кадр.
    /// </summary>
    public void CollectLights(List<(Vector2 Pos, float Radius, Color Color, float Intensity)> output)
    {
        for (int i = 0; i < Marks.Count; i++)
        {
            ArrowMark m = Marks[i];
            if (m.LightRadius <= 0f) continue;

            // Свет гаснет вместе со следом: последние 30 % жизни -
            // только мерцание, иначе в конце след давал вспышку.
            float fade = m.Life01 > 0.3f ? 1f : m.Life01 / 0.3f;
            float pulse = 1f + 0.08f * MathF.Sin(m.Wave + m.Life * 7f);
            output.Add((m.Pos, m.LightRadius * pulse, m.Tint, 0.85f * fade));
        }
    }
}
