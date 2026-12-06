using System.Numerics;

namespace AetherSequence.Core;

/// <summary>
/// Камера: положение, упреждение и тряска.
///
/// Тряска - не декорация, а обратная связь: без неё не видно, откуда
/// прилетел удар, когда в темноте всё происходит за доли секунды.
/// Синусы берутся с некратными частотами специально - при кратных
/// тряска выглядит как ровное дрожание, а не как удар.
///
/// Перенесено из старой версии без правок.
/// </summary>
internal sealed class Camera
{
    private float _time;
    private Vector2 _lastTarget;
    private Vector2 _lead;

    public Vector2 Position;

    public float Shake;

    /// <summary>
    /// Смещение от тряски. Прибавляется к позиции при отрисовке и само
    /// по себе камеру не двигает - иначе границы уровня перестали бы
    /// работать, камера «отталкивалась» бы от них обратно.
    /// </summary>
    public Vector2 Offset => new(
        MathF.Sin(_time * 83.7f) * Shake + MathF.Sin(_time * 31.1f) * Shake * 0.4f,
        MathF.Cos(_time * 71.3f) * Shake + MathF.Cos(_time * 27.7f) * Shake * 0.4f);

    /// <summary>Потолок тряски. Больше 13 качаний подряд читается как поломка.</summary>
    public void Add(float amount) => Shake = MathF.Min(Shake + amount, 13f);

    public void Update(float dt)
    {
        _time += dt;
        Shake = GameMath.Approach(Shake, 0f, dt * 30f);
    }

public void SnapTo(Vector2 target, Vector2 view, Vector2 world, float overscan = 0f)
    {
        _lastTarget = target;
        _lead = Vector2.Zero;
        Position = Fit(target - view * 0.5f, view, world, overscan);
    }

/// <summary>
    /// Ведение камеры за игроком с упреждением.
    ///
 /// Упреждение смотрит не в сторону прицела, а в сторону движения от
    /// текущего центра кадра: так игрок видит чуть больше впереди себя.
    /// Сглаживание экспоненциальное, а не линейное, чтобы камера
    /// догоняла одинаково быстро на любой скорости и не дёргалась при рывке.
    ///
 /// overscan - запас кадра за границу уровня. Нужен, чтобы был виден
    /// переход к чёрному за внешней стеной: без него камера упиралась
    /// ровно в край карты, и стена кончалась обрывом на краю экрана.
    /// </summary>
    public void Follow(Vector2 target, Vector2 view, Vector2 world, float dt,
      float lead = 26f, float overscan = 0f)
    {
        // Упреждение зависит от движения цели, а не от ошибки камеры:
        // пересечение центра кадра иначе каждый раз меняло его знак.
        Vector2 motion = target - _lastTarget;
        _lastTarget = target;
        Vector2 wantedLead = GameMath.ClampLength(motion / MathF.Max(dt, 0.001f) * 0.16f, lead);
        _lead += (wantedLead - _lead) * (1f - MathF.Exp(-dt * 6f));
        Vector2 desired = target + _lead - view * 0.5f;
        desired = Fit(desired, view, world, overscan);
        float k = 1f - MathF.Exp(-dt * 9f);
        Position += (desired - Position) * k;
    }

    /// <summary>
    /// Положение кадра, при котором уровень целиком в кадре, а игрок
    /// по центру.
    ///
    /// Если уровень больше кадра, позиция зажимается краями - камера
    /// ведёт игрока и не пускает показать пустоту за картой.
    ///
/// Если уровень МЕНЬШЕ кадра (бывает на малых залах: кадр теперь 640x360 при зуме 3),
    /// зажимать нечем: нижняя граница выходит за верхнюю,
    /// и обычный Clamp возвращал не меньше нуля, а отрицательное число -
/// то есть камера уезжала влево и вверх, показывая пустоту. Здесь в
 /// этом случае уровень центрируется, а за его краями видно только
    /// чёрную подложку.
    ///
    /// Запас за границу берётся симметрично с обеих сторон. Сдвиг в
  /// одну сторону дал бы асимметрию: слева стена кончалась бы обрывом,
 /// справа уходила бы в темноту.
    /// </summary>
    private static Vector2 Fit(Vector2 desired, Vector2 view, Vector2 world, float overscan)
     => new(
            Axis(desired.X, view.X, world.X, overscan),
        Axis(desired.Y, view.Y, world.Y, overscan));

    private static float Axis(float desired, float view, float world, float overscan)
    {
      if (world <= view) return (world - view) * 0.5f;
        return Mathf(desired, -overscan, world - view + overscan);
    }

    public static Vector2 Clamp(Vector2 v, Vector2 min, Vector2 max)
        => new(Mathf(v.X, min.X, max.X), Mathf(v.Y, min.Y, max.Y));

    private static float Mathf(float v, float min, float max) => v < min ? min : v > max ? max : v;
}
