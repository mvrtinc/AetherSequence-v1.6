using System.Numerics;

namespace AetherSequence.Entities.Samurai;

/// <summary>
/// Ввод Самурая на один кадр.
///
/// Флагами, а не чтением клавиш: узлы Godot не должны проникать в
/// игровую логику, иначе её нельзя проверить headless. Так же сделан
/// <see cref="AetherSequence.Entities.Bow.BowInput"/>, и проверки у
/// обоих классов читаются одинаково.
/// </summary>
internal struct SamuraiInput
{
    /// <summary>Вектор движения клавишами. Задаёт направление рывка.</summary>
    public Vector2 Move;

    /// <summary>
    /// Атака нажата именно сейчас.
    ///
    /// Именно нажатие, а не удержание: цепочка требует повторного
    /// нажатия в окне, и удержание сделало бы её автоматической,
    /// что и запрещено условием, и убило бы всю идею класса.
    /// </summary>
    public bool AttackPressed;

    /// <summary>Эхо пустоты нажато.</summary>
    public bool EchoPressed;

    /// <summary>Ультимейт нажат.</summary>
    public bool UltPressed;
}

/// <summary>
/// Состояния боевой машины Самурая.
///
/// Явная машина, а не набор флагов: правил много, и в флагах
/// «идёт рывок», «можно продолжать» и «идёт ультимейт» рано или
/// поздно начали бы противоречить друг другу - например, ультимейт
/// запускался бы посреди рывка.
/// </summary>
internal enum SamuraiState
{
    /// <summary>Обычное управление.</summary>
    Ready,

    /// <summary>Активная фаза рывка-рассечения.</summary>
    Dashing,

    /// <summary>Окно ожидания повторного нажатия после попадания.</summary>
    ChainWindow,

    /// <summary>Завершение атаки и восстановление.</summary>
    Recovery,

    /// <summary>Решимость на максимуме, ультимейт можно применить.</summary>
    UltimateReady,

    /// <summary>Автоматическая серия ударов.</summary>
    Ultimate,

    /// <summary>Завершающая анимация ультимейта.</summary>
    UltimateEnd,
}
