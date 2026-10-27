namespace AetherSequence.Bow;

/// <summary>
/// Ввод стрелка на один кадр.
///
/// Существует вместо чтения клавиш внутри PlayerLogic. Причина та же, что
/// и у всего остального переноса: если бы логика лука сама спрашивала
/// Input, её нельзя было бы проверить без запуска движка - а именно
/// натяжение, фокус и уровни рун ломаются чаще всего.
///
/// Значения собирает Godot-слой один раз на кадр и передаёт сюда копией.
/// </summary>
internal sealed class BowInput
{
    /// <summary>Нажата ли руна слота 0-5 в этом кадре.</summary>
    public readonly bool[] RunePressed = new bool[6];

    /// <summary>Нажата ли ячейка колчана 0-2 в этом кадре.</summary>
    public readonly bool[] QuiverPressed = new bool[3];

    /// <summary>Удерживается ли кнопка выстрела.</summary>
    public bool FireDown;

    /// <summary>Пустой ввод: удобнее, чем null, и не нужен отдельный класс.</summary>
    public static BowInput Empty() => new();
}