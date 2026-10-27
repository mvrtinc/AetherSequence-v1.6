using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Core;
using Color = Godot.Color;

namespace AetherSequence.Entities;

/// <summary>Что подобрано: опыт, мана или здоровье.</summary>
internal enum PickupKind
{
    Xp,
    Mana,
    Health,
}

/// <summary>
/// То, что выпало из врага и притягивается к игроку.
///
/// Срок жизни ограничен: иначе на длинной глубине в комнате накапливались
/// бы сотни висящих огоньков. Притяжение включается только рядом с игроком,
/// поэтому выпавшее далеко лежит на месте и не собирается само - за него
/// приходится идти.
/// </summary>
internal sealed class Pickup
{
    public Vector2 Pos;
    public Vector2 Vel;
    public PickupKind Kind;
    public float Value;
public float Life = 16f;
    public float Age;
    public bool Dead;
    public float Wave;

    /// <summary>
    /// Лежит до конца этажа, а не исчезает по таймеру.
    ///
    /// Обычный огонёк живёт 16 секунд: за это время есть смысл вернуться
    /// и подобрать. Находка в тупике стоит того, чтобы до неё дойти, но
    /// торчать в мёртвом коридоре ради огонька, который потухнет через
    /// четверть минуты, смысла не имеет - либо лежит, пока не заберут,
    /// либо не нужна вовсе.
    /// </summary>
    public bool Permanent;

    public void Update(float dt, Vector2 target, float magnetRange)
  {
      Age += dt;
        if (!Permanent) Life -= dt;

      if (Life <= 0f)
        {
  Dead = true;
            return;
        }

        Vector2 to = target - Pos;
        float dist = to.Length();
        if (dist < magnetRange)
        {
            Vel += GameMath.Normalized(to) * (420f * dt);
            Vel = GameMath.ClampLength(Vel, 210f);
        }
        else
        {
            Vel *= MathF.Max(0f, 1f - 5f * dt);
        }

        Pos += Vel * dt;
    }

    /// <summary>
    /// Цвет огонька. Живёт здесь, потому что по нему же логика решает,
    /// какой звук и какой эффект сопровождают подбор.
    /// </summary>
    public static Color KindColor(PickupKind kind) => kind switch
    {
        PickupKind.Xp => Palette.Xp,
        PickupKind.Mana => Palette.Mana,
        _ => Palette.Health,
    };
}
