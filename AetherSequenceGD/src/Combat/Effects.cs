using System.Numerics;
using AetherSequence.Bow;
using AetherSequence.Audio;
using AetherSequence.Core;
using AetherSequence.Simulation;
using AetherSequence.World;
using Color = Godot.Color;

namespace AetherSequence.Combat;

// Точечное включение, см. PlayerLogic.
#nullable enable

/// <summary>Частица. Живёт своей жизнью и исчезает, когда кончается Life.</summary>
internal struct Particle
{
    public Vector2 Pos;
    public Vector2 Vel;
    public float Life;
    public float MaxLife;
    public float Size;
    public float Drag;
    public float Gravity;
    public Color Color;
    public bool Additive;
}

/// <summary>Всплывающий текст: числа урона, лечения, подобранной маны.</summary>
internal struct FloatingText
{
    public Vector2 Pos;
    public Vector2 Vel;
    public string Value;
    public Color Color;
    public float Life;
    public float MaxLife;
    public bool Big;
}

/// <summary>Расходящееся кольцо. Основной признак взрывов и нов.</summary>
internal struct MagicRing
{
    public Vector2 Pos;
    public float Radius;
    public float MaxRadius;
    public float Life;
    public float MaxLife;
    public float Thickness;
    public Color Color;
    public bool Filled;

    /// <summary>
    /// Какой рисунок показать вместо простого круга.
    ///
    /// Пусто - рисуется обычное кольцо, как раньше. Заполняется не
    /// по цвету: цвет кольца меняется от вспышки, и два разных
    /// эффекта с одним оттенком не различить. Признак ставит тот,
    /// кто кольцо создаёт, потому что только он знает, что именно
    /// произошло.
    /// </summary>
    public string Art = string.Empty;

    /// <summary>
    /// Конструктор обязателен из-за инициализатора поля: без него
    /// структуру с таким полем нельзя создавать в выражениях, а
 /// кольца создаются именно так.
    /// </summary>
    public MagicRing()
    {
    }
}

/// <summary>
/// Телеграф: зона, которая сначала показывается, а потом бьёт.
///
/// Это не украшение. Игрок обязан видеть, где прилетит, и успеть
/// выйти. Поэтому у телеграфа есть таймер, и урон приходит строго в
/// момент, когда Ring становится максимальным.
/// </summary>
internal struct Telegraph
{
    public bool Hostile;
    public float Slow;
    public float SlowDuration;
    public float FieldDuration;
    public float FieldDps;
    public Vector2 Pos;
    public float Radius;
    public float Timer;
    public float MaxTimer;
    public Color Color;
    public float Damage;
    public float Knockback;
    public float Stun;

    /// <summary>Это полоса удара, а не круг. Например, замах босса.</summary>
    public bool Line;

    public Vector2 Dir;
    public float Length;
    public float Width;

    /// <summary>
    /// Анимация удара. null - значит это телеграф врага, а не дождь игрока.
    /// Инициализатора нет намеренно: иначе struct требует явный конструктор,
    /// а поле всё равно всегда задаётся при создании телеграфа.
    /// </summary>
    public string? Sheet;
}

/// <summary>
/// Магическое поле на земле: длится, тянет и жжёт, пока не истечёт Life.
/// Отличается от телеграфа тем, что работает не один раз, а тиками.
/// </summary>
internal sealed class MagicField
{
    public string Sheet = string.Empty;
    public bool Hostile;
    public Vector2 Pos;

    /// <summary>Поле медленно едет и упирается в стены. Торнадо из «FFFF» так уезжает.</summary>
    public Vector2 Drift;

    public float Radius;
    public float Life;
    public float MaxLife;
    public float Dps;
    public float Pull;
    public float Slow;
    public float Stun;
    public float Knockback;
    public Color Color;
    public Element Element;
    public float Tick;
    public float Angle;

    public float Life01 => MaxLife <= 0f ? 0f : GameMath.Clamp(Life / MaxLife, 0f, 1f);
}

/// <summary>След луча: короткая линия, которая гаснет за доли секунды.</summary>
internal struct BeamFx
{
    public string? Sheet;
    public Vector2 Start;
    public Vector2 End;
    public Vector2 Perpendicular;
    public Color Color;
    public float Life;
    public float MaxLife;
}

/// <summary>
/// Анимация каста заклинания, проигрываемая один раз.
///
/// Лист - имя из реестра спрайтов заклинаний. В старой версии это был
/// путь к файлу картинок; здесь будет имя ключа в <c>SpellSprites</c>.
/// </summary>
internal sealed class CastSprite
{
    public float Rotation;
    public Vector2 Pos;
    public string Sheet = string.Empty;
    public float Size;
    public float Age;
    public float Life;

    /// <summary>Прогресс анимации 0..1.</summary>
    public float T01 => Life <= 0f ? 1f : GameMath.Clamp01(Age / Life);

    /// <summary>0.78 от размера эффекта - сам кадр местами уже вчетверо больше нужного.</summary>
    public const float SizeScale = 0.78f;
}

/// <summary>
/// Всё, что выглядит, но не решает: частицы, тексты, кольца, телеграфы,
/// поля, лучи и анимации каста.
///
/// Исключение - телеграфы и поля: они наносят урон. Поэтому система
/// обновляется в логике мира, а рисование вынесено в Godot-слой. Разрыв
/// тут намеренный: иначе проверять эффекты можно было бы только запуском
/// игры.
///
/// Перенесено из старой версии без правок, кроме отказа от Graphics.
/// </summary>
internal sealed class EffectSystem
{
    /// <summary>
    /// Потолок частиц. Раньше был таким же, и это важно: без ограничения
    /// плотный бой на глубине 15 накапливал десятки тысяч частиц и память
    /// уходила вверх.
    /// </summary>
    public const int MaxParticles = 1500;

    public readonly List<Particle> Particles = new();
    public readonly List<FloatingText> Texts = new();
    public readonly List<MagicRing> Rings = new();
    public readonly List<Telegraph> Telegraphs = new();
    public readonly List<MagicField> Fields = new();

    public readonly List<BeamFx> Beams = new();
    public readonly List<CastSprite> CastSprites = new();

    public void Clear()
    {
        Particles.Clear();
        Texts.Clear();
        Rings.Clear();
        Telegraphs.Clear();
        Fields.Clear();
        Beams.Clear();
        CastSprites.Clear();
    }

    /// <summary>
    /// Проигрывает растровую анимацию заклинания.
    ///
    /// Если лист неизвестен - эффект не создаётся и игра работает как
    /// раньше. Это осознанно: лучше нет анимации, чем падение в середине
    /// боя из-за отсутствующего ассета.
    /// </summary>
    public void CastSpriteAt(Vector2 pos, string sheet, float size, float life = 0.36f, float rotation = 0f)
    {
        if (CastSprites.Count >= 48) return;

        CastSprites.Add(new CastSprite
        {
            Pos = pos,
            Rotation = rotation,
            Sheet = sheet,
            Size = size * ((sheet.StartsWith("c16-", StringComparison.Ordinal) || sheet.StartsWith("arrow-", StringComparison.Ordinal)) ? 1f : CastSprite.SizeScale),
            Age = 0f,
            Life = life,
        });
    }

    public void BeamFX(Vector2 start, Vector2 end, Vector2 perpendicular, Color color, float life, string? sheet = null)
    {
        Beams.Add(new BeamFx
        {
            Start = start,
            Sheet = sheet,
            End = end,
            Perpendicular = perpendicular,
            Color = color,
            Life = life,
            MaxLife = life,
        });
    }

    /// <summary>
    /// Обновление всех эффектов.
    ///
    /// Списки чистятся с конца, и удалённые элементы не сдвигают ещё не
    /// просмотренные - иначе в середине прохода пропускался бы элемент.
    /// Телеграф в момент истечения передаётся в CombatUtil: система
    /// эффектов не решает, что именно он наносит.
    /// </summary>
    public void Update(float dt, GameLogic game)
    {
        for (int i = Particles.Count - 1; i >= 0; i--)
        {
            Particle p = Particles[i];
            p.Life -= dt;
            if (p.Life <= 0f)
            {
                Particles.RemoveAt(i);
                continue;
            }

            p.Vel *= MathF.Max(0f, 1f - p.Drag * dt);
            p.Vel.Y += p.Gravity * dt;
            p.Pos += p.Vel * dt;
            Particles[i] = p;
        }

        for (int i = Texts.Count - 1; i >= 0; i--)
        {
            FloatingText t = Texts[i];
            t.Life -= dt;
            if (t.Life <= 0f)
            {
                Texts.RemoveAt(i);
                continue;
            }

            t.Pos += t.Vel * dt;
            t.Vel *= MathF.Max(0f, 1f - 2.2f * dt);
            Texts[i] = t;
        }

        for (int i = Rings.Count - 1; i >= 0; i--)
        {
            MagicRing r = Rings[i];
            r.Life -= dt;
            if (r.Life <= 0f)
            {
                Rings.RemoveAt(i);
                continue;
            }

            // Радиус растёт по корню из времени жизни, а не линейно:
            // по линейному кольцо долго почти не двигается, и взрыв
            // выглядит как пауза перед ударом.
            float t = 1f - GameMath.Clamp(r.Life / r.MaxLife, 0f, 1f);
            r.Radius = GameMath.Lerp(r.MaxRadius * 0.15f, r.MaxRadius, MathF.Sqrt(t));
            Rings[i] = r;
        }

        for (int i = Telegraphs.Count - 1; i >= 0; i--)
        {
            Telegraph t = Telegraphs[i];
            t.Timer -= dt;
            if (t.Timer <= 0f)
            {
                Telegraphs.RemoveAt(i);
                CombatUtil.ResolveTelegraph(game, t);
                continue;
            }

            Telegraphs[i] = t;
        }

        for (int i = Beams.Count - 1; i >= 0; i--)
        {
            BeamFx b = Beams[i];
            b.Life -= dt;
            if (b.Life <= 0f)
            {
                Beams.RemoveAt(i);
                continue;
            }

            Beams[i] = b;
        }

        for (int i = CastSprites.Count - 1; i >= 0; i--)
        {
            CastSprite c = CastSprites[i];
            c.Age += dt;
            if (c.Age >= c.Life)
            {
                CastSprites.RemoveAt(i);
                continue;
            }

            CastSprites[i] = c;
        }

        for (int i = Fields.Count - 1; i >= 0; i--)
        {
            MagicField f = Fields[i];
            f.Life -= dt;
            f.Angle += dt * 6f;
            if (f.Life <= 0f)
            {
                Fields.RemoveAt(i);
                continue;
            }

            if (f.Drift.LengthSquared() > 0.01f)
            {
                Vector2 next = game.Level.Move(f.Pos, f.Drift * dt, f.Radius * 0.55f);
                if (Vector2.Distance(next, f.Pos) < 0.05f) f.Drift = Vector2.Zero;
                f.Pos = next;
            }

            f.Tick -= dt;
            if (f.Tick <= 0f)
            {
                f.Tick = 0.3f;
                CombatUtil.FieldTick(game, f);
                Fields[i] = f;
            }
        }
    }

    public void AddParticle(Particle p)
    {
        if (Particles.Count >= MaxParticles) return;
        Particles.Add(p);
    }

    /// <summary>
    /// Разлёт частиц из точки.
    ///
    /// Разброс считается не через Rng, а детерминированно по индексу
    /// частицы. Это сделано в старой версии, и смысл здесь такой же:
    /// одинаковый взрыв каждый раз выглядит одинаково, глаз не ловит
    /// дрожание, и эффект не зависит от того, сколько раз до него
    /// бросали кубик.
    /// </summary>
    public void Burst(Vector2 pos, Color color, int count, float speed, float size, float life,
        bool additive = true, float spread = GameMath.Tau, float angle = 0f)
    {
        for (int i = 0; i < count; i++)
        {
            float a = angle + gameRandom(i, count) * spread;
            float sp = speed * (0.45f + gameRandom(i * 7 + 3, count) * 0.9f);
            AddParticle(new Particle
            {
                Pos = pos,
                Vel = GameMath.FromAngle(a) * sp,
                Life = life * (0.6f + gameRandom(i * 13 + 5, count) * 0.7f),
                MaxLife = life,
                Size = size * (0.6f + gameRandom(i * 3 + 1, count) * 0.8f),
                Drag = 2.2f,
                Color = color,
                Additive = additive,
            });
        }
    }

    /// <summary>
    /// Псевдослучайное число из индекса частицы.
    ///
    /// Золотое сечение вместо Rng: индекс известен, состояние не нужно.
    /// </summary>
    private static float gameRandom(int i, int count)
    {
        float x = (i * 0.6180339887f + 0.31f) * (count + 1);
        return GameMath.Clamp(x - MathF.Floor(x), 0f, 1f);
    }

    /// <summary>Дым: медленный, с подъёмом, без аддитивного смешивания.</summary>
    public void Smoke(Vector2 pos, Color color, int count, float speed, float size, float life)
    {
        for (int i = 0; i < count; i++)
        {
            float a = (i / (float)Math.Max(1, count)) * GameMath.Tau;
            AddParticle(new Particle
            {
                Pos = pos,
                Vel = GameMath.FromAngle(a) * speed * (0.4f + gameRandom(i, count) * 0.8f),
                Life = life * (0.7f + gameRandom(i * 5, count) * 0.6f),
                MaxLife = life,
                Size = size,
                Drag = 1.4f,
                Gravity = -8f,
                Color = color,
                Additive = false,
            });
        }
    }

public void Ring(Vector2 pos, float maxRadius, Color color, float life, float thickness = 2f, bool filled = false,
        string art = "")
    {
     Rings.Add(new MagicRing
        {
            Pos = pos,
MaxRadius = maxRadius,
            Radius = maxRadius * 0.15f,
   Life = life,
    MaxLife = life,
    Color = color,
      Thickness = thickness,
    Filled = filled,
            Art = art,
        });
    }

    /// <summary>
    /// Кольцо с рисунком взрыва по стихии.
 ///
    /// Отдельный метод, а не необязательный аргумент у Ring: в двадцати
 ///    четырёх местах вызова строки с именем файла выглядели бы как
    /// шум, и никто бы не догадался, что это за параметр.
    /// </summary>
    public void RingArt(Vector2 pos, float maxRadius, Color color, float life, string art,
        float thickness = 2f, bool filled = false)
    {
        Ring(pos, maxRadius, color, life, thickness, filled, art);
    }

    /// <summary>
    /// Всплывающее число.
    ///
    /// Больше 90 надписей одновременно не держим: в свалке боя они всё
    /// равно не читаются, а стоят памяти и времени на отрисовку.
    /// </summary>
    public void Label(Vector2 pos, string value, Color color, bool big = false, float life = 0.8f)
    {
        if (Texts.Count > 90) Texts.RemoveAt(0);
        Texts.Add(new FloatingText
        {
            Pos = pos,
            Vel = new Vector2(0f, -26f),
            Value = value,
            Color = color,
            Life = life,
            MaxLife = life,
            Big = big,
        });
    }

public void Telegraph(Vector2 pos, float radius, float delay, Color color, float damage,
        float knockback = 0f, float stun = 0f, string sheet = "", bool hostile = true,
        float slow = 0f, float slowDuration = 0f, float fieldDuration = 0f, float fieldDps = 0f)
    {
        // Телеграф - предупреждение об ударе. Звук здесь обязателен:
        // телеграф виден краем глаза, а слышно его всегда, и это
        // единственная подсказка, что враг собирается ударить.
      if (hostile) AudioHooks.Telegraph?.Invoke();

        Telegraphs.Add(new Telegraph
        {
            Pos = pos,
            Radius = radius,
            Timer = delay,
            MaxTimer = delay,
            Color = color,
            Damage = damage,
            Knockback = knockback,
            Stun = stun,
            Sheet = sheet,
            Hostile = hostile,
            Slow = slow,
            SlowDuration = slowDuration,
            FieldDuration = fieldDuration,
            FieldDps = fieldDps,
        });
    }

    public void LineTelegraph(Vector2 pos, Vector2 dir, float length, float width, float delay,
        Color color, float damage, float knockback = 0f, float stun = 0f, bool hostile = true)
    {
        if (hostile) AudioHooks.Telegraph?.Invoke();
        Telegraphs.Add(new Telegraph
        {
            Pos = pos,
            Line = true,
            Hostile = hostile,
            Dir = GameMath.Normalized(dir),
            Length = length,
            Width = width,
            Timer = delay,
            MaxTimer = delay,
            Color = color,
            Damage = damage,
            Knockback = knockback,
            Stun = stun,
        });
    }

    public MagicField Field(Vector2 pos, SpellDef def, float radius, float duration, float dps,
        float pull, float slow, float stun, float knockback, bool hostile = false)
    {
        MagicField f = new()
        {
            Sheet = def.SheetKey,
            Hostile = hostile,
            Pos = pos,
            Radius = radius,
            Life = duration,
            MaxLife = duration,
            Dps = dps,
            Pull = pull,
            Slow = slow,
            Stun = stun,
            Knockback = knockback,
            Color = def.Color,
            Element = def.Element,
            Tick = 0.35f,
        };
        Fields.Add(f);
        return f;
    }

    /// <summary>Остаток жизни текста 0..1: по нему рисуется прозрачность.</summary>
    public static float TextAlpha(in FloatingText t)
        => t.MaxLife <= 0f ? 0f : GameMath.Clamp01(t.Life / t.MaxLife);
}
