using AetherSequence.Core;

namespace AetherSequence.Tests;

/// <summary>
/// Генератор случайных чисел.
///
/// Проверяется не только арифметика, но и главное свойство: одинаковый
/// сид обязан давать одинаковую последовательность. На нём стоят все
/// уровни, все раскладки декора и сетевые снимки - если xorshift
/// «поплывёт», старые рекорды станут невоспроизводимыми.
/// </summary>
internal static class RngTests
{
    public static void Run()
    {
        Check.Group("rng: воспроизводимость");

        Rng a = new(12345u);
        Rng b = new(12345u);
        bool same = true;
        for (int i = 0; i < 200; i++)
        {
            if (a.NextUInt() != b.NextUInt()) same = false;
        }

        Check.That("одинаковый сид даёт одинаковый поток", same);

        Rng c = new(12346u);
        Rng d = new(12345u);
        Check.That("разный сид даёт разный поток", c.NextUInt() != d.NextUInt());

        Check.Group("rng: диапазоны");

        Rng r = new(777u);
        bool inRange = true;
        bool sawZero = false;
        bool sawHigh = false;
        for (int i = 0; i < 2000; i++)
        {
            int v = r.Next(10, 20);
            if (v < 10 || v >= 20) inRange = false;
            if (v == 10) sawZero = true;
            if (v == 19) sawHigh = true;
        }

        Check.That("Next попадает в [min, max)", inRange);
        Check.That("Next достаёт нижнюю границу", sawZero);
        Check.That("Next достаёт верхнюю границу минус один", sawHigh);

        Check.That("Next с пустым диапазоном возвращает минимум", r.Next(5, 5) == 5);
        Check.That("Next с перевёрнутым диапазоном не падает", r.Next(10, 2) == 10);

        r = new(42u);
        float min = 1f;
        float max = 0f;
        for (int i = 0; i < 5000; i++)
        {
            float v = r.NextFloat();
            if (v < min) min = v;
            if (v > max) max = v;
        }

    Check.That("NextFloat в [0,1)", min >= 0f && max < 1f, $"min={min:F4} max={max:F4}");
        Check.That("NextFloat покрывает диапазон", max > 0.99f && min < 0.01f);

        Check.Group("rng: вспомогательное");

        r = new(9u);
        bool insideCircle = true;
        for (int i = 0; i < 500; i++)
     {
            var v = r.InsideCircle(30f);
  if (v.Length() > 30.5f) insideCircle = false;
        }

      Check.That("InsideCircle не выходит за радиус", insideCircle);

        r = new(11u);
        List<int> list = new() { 1, 2, 3, 4, 5, 6, 7, 8 };
      r.Shuffle(list);
        Check.That("Shuffle не теряет элементы",
 list.Count == 8 && list.Contains(1) && list.Contains(8));

        r = new(13u);
     Check.That("Hash детерминирован", r.Hash(12345u) == r.Hash(12345u));
    }
}