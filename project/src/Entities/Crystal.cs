using System.Numerics;
using AetherSequence.Core;

namespace AetherSequence.Entities;

/// <summary>
/// Кристалл освещения - награда за исследование комнаты.
///
/// Пока не активирован, это тёмный силуэт в центре комнаты. Чтобы его
/// разбудить, игрок подходит, целится и полторы секунды удерживает
/// зарядку, стоя на месте. Взамен комната получает постоянный свет и
/// полностью открывается на карте, но враги внутри тоже получают цель.
///
/// Здесь только состояние. Вид маяка выбирается классом игрока и рисуется
/// Godot-слоем, поэтому в классе нет ни одного ветвления по поведению -
/// только вид и цвет.
/// </summary>
internal sealed class Crystal
{
    public Vector2 Pos;

    /// <summary>Индекс комнаты, в которой стоит кристалл.</summary>
    public int RoomIndex;

    public bool Activated;

    /// <summary>Прогресс зарядки в секундах. Растёт, пока игрок держит посох.</summary>
    public float Charge;

    /// <summary>
    /// Сколько секунд игрок уже заряжает, с точностью до анимации.
    /// Нужно, чтобы отпустивший клавишу игрок увидел, что кристалл
    /// погас, а не просто исчез.
    /// </summary>
    public float ChargeTime;

    /// <summary>Радиус постоянного света после активации.</summary>
    public const float LightRadius = 96f;

    /// <summary>Сколько секунд нужно удерживать зарядку.</summary>
    public const float ChargeSeconds = 1.5f;

    /// <summary>С какого расстояния посох вообще достаёт до кристалла.</summary>
    public const float Reach = 46f;

    /// <summary>Случайная фаза, чтобы кристаллы не пульсировали в унисон.</summary>
    public float Wave;

    public Crystal(Vector2 pos, int roomIndex, float wave)
    {
        Pos = pos;
        RoomIndex = roomIndex;
        Wave = wave;
    }

    public float ChargeRatio => Charge / ChargeSeconds;

    /// <summary>
    /// Активен ли кристалл для игрока: уже активирован либо заряжается прямо
    /// сейчас. Оба состояния дают видимый свет, иначе игрок не поймёт,
    /// куда направить посох.
    /// </summary>
    public bool GivingLight => Activated || Charge > 0.02f;

    public void Update(float dt)
    {
        if (ChargeTime <= 0f) return;
        ChargeTime = MathF.Max(0f, ChargeTime - dt);
        if (ChargeTime <= 0f) Charge = 0f;
    }

    public void Reset()
    {
        Charge = 0f;
        ChargeTime = 0f;
    }
}
