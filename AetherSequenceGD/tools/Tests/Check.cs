using System.Numerics;

namespace AetherSequence.Tests;

/// <summary>
/// Рамка перенесённых проверок.
///
/// Устройство повторяет старую версию: тест печатает строку и бросает
/// исключение, если условие не выполнено. Это оказалось удобнее
/// пользовательских assert'ов - падение видно сразу, а остальные тесты
/// не останавливаются.
///
/// Отличие одно: проверки идут по очереди, и первая упавшая запоминается,
/// чтобы в конце показать итог. Иначе не был бы виден масштаб проблемы.
/// </summary>
internal static class Check
{
    private static int _passed;

    private static readonly List<string> Failures = new();

    /// <summary>Заголовок группы проверок.</summary>
    public static void Group(string title)
    {
        Console.WriteLine();
        Console.WriteLine($"=== {title} ===");
    }

    /// <summary>
    /// Проверить условие. Сообщение печатается всегда, вердикт - в конце,
    /// чтобы по логу было видно весь ход проверки.
    /// </summary>
    public static void That(string label, bool ok, string detail = "")
    {
        if (ok)
        {
            _passed++;
            Console.WriteLine($"[ok]   {label}{(detail.Length > 0 ? " -> " + detail : "")}");
            return;
        }

        Failures.Add(label);
        Console.WriteLine($"[FAIL] {label}{(detail.Length > 0 ? " -> " + detail : "")}");
    }

    /// <summary>Числа почти равны - с допуском, как в старой версии.</summary>
    public static bool Near(float a, float b, float tolerance = 0.001f)
        => MathF.Abs(a - b) <= tolerance;

    public static int Passed => _passed;

    public static IReadOnlyList<string> AllFailures => Failures;

    /// <summary>Итог и код возврата для процесса.</summary>
    public static int Summary()
    {
        Console.WriteLine();
        if (Failures.Count == 0)
        {
            Console.WriteLine($"=== все проверки пройдены: {_passed} ===");
            return 0;
        }

        Console.WriteLine($"=== провалено {Failures.Count} из проверок, пройдено {_passed} ===");
        foreach (string f in Failures) Console.WriteLine($"    - {f}");
        return 1;
    }

    /// <summary>Жёсткое утверждение: бросает исключение, если условие неверно.</summary>
    public static void Fatal(string what, bool ok)
    {
        if (!ok) throw new InvalidOperationException(what);
    }
}

/// <summary>Общие числа перенесённой версии, чтобы тесты говорили о том же.</summary>
internal static class Facts
{
    /// <summary>Ширина мира в старой версии - нужно для сверки генератора.</summary>
    public const int OldViewW = 640;

    public const int OldViewH = 360;

    /// <summary>
    /// Видимый кадр мира в мировых пикселях.
    ///
    /// Сначала был поднят до 960x540 «для качества», затем игру
    /// увеличили ещё сильнее - зумом камеры 3. Такой кадр в окно
    /// 1920x1080 не влезает, поэтому вид вернулся к 640x360:
    /// крупность теперь задаётся зумом, а не размером кадра.
    /// </summary>
    public const int ViewW = 640;

    public const int ViewH = 360;
}
