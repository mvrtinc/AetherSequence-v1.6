using AetherSequence.Art;
using AetherSequence.Core;
using Color = Godot.Color;

namespace AetherSequence.Entities;

/// <summary>Класс персонажа. Боевая механика у классов общая, различается вид и свет.</summary>
internal enum PlayerClass
{
    Mage = 0,
    Archer = 1,

    /// <summary>
    /// Самурай. Ближний бой: рывок-рассечение, цепочка, Дыхание.
    ///
    /// Добавлен третьим, поэтому нумерация классов в файле настроек и
    /// рекордах остаётся прежней: старые сохранения мага и стрелка
    /// читаются без правок.
    /// </summary>
    Samurai = 2,
}

/// <summary>Чем засветляет комнату персонаж.</summary>
internal enum BeaconKind
{
    /// <summary>Каменный постамент с кристаллом.</summary>
    Crystal,

    /// <summary>Кострище из камней и поленьев.</summary>
    Campfire,
}

/// <summary>
/// Реестр классов. Всё, что отличает одного персонажа от другого, описано
/// здесь: числа, спрайты, источник света и вид маяка освещения.
///
/// Классы намеренно не меняют боевые числа заклинаний - оба кастуют одни и
/// те же 38 умений через общий буфер стихий. Разница только в том, чем
/// персонаж светит и как выглядит, иначе "выбор класса" ничего не значил бы.
/// </summary>
internal static class CharacterClasses
{
    public const int Count = 3;

    public static readonly string[] Names = { "МАГ", "СТРЕЛОК", "САМУРАЙ" };

    /// <summary>
    /// Короткая строка под портретом в меню выбора. Держим в пределах
 /// 21 символа: панель узкая, а Text не переносит строки и не ужимает.
    /// </summary>
    public static readonly string[] Summaries =
  {
      "ЭФИР И РЕЗОНАНС",
      "ОГОНЬ И ЛУК",
   "ДЫХАНИЕ И КЛИНОК",
    };

    /// <summary>Строка подсказки на титульном экране: что зажигает этот класс.</summary>
    public static readonly string[] BeaconNames = { "КРИСТАЛЛ ОСВЕЩЕНИЯ", "КОСТЁР", "ЭХО ПУСТОТЫ" };

    public static string Name(PlayerClass c) => Names[(int)c];

    public static string Summary(PlayerClass c) => Summaries[(int)c];

    public static string BeaconName(PlayerClass c) => BeaconNames[(int)c];

    public static PlayerClass Clamp(int value) => (PlayerClass)GameMath.ClampI(value, 0, Count - 1);

    /// <summary>
    /// Класс по короткому имени файла: mage, archer, samurai.
    ///
    /// Нужен для флага командной строки и для разбора сохранения. Без
    /// него любое новое имя молча превращалось в «стрелок»: флаг
    /// <c>--class=samurai</c> запускал игру за другого персонажа,
    /// и это выглядело бы как ошибка в самом классе.
 /// </summary>
    public static PlayerClass FromFileTag(string tag)
    {
        for (int i = 0; i < Count; i++)
        {
            // Без OrdinalIgnoreCase тег из флага командной строки
            // приходилось бы набирать ровно в том регистре, в каком он
            // записан в реестре. Ошибка в регистре молча запускала игру
            // за другим классом, и снимок кадра выглядел исправным:
            // я снял три класса подряд, два раза попросил мага, а получил
            // стрелка дважды - и обе картинки совпали до третьего знака.
            if (string.Equals(FileTag(Clamp(i)), tag, StringComparison.OrdinalIgnoreCase))
            {
                return Clamp(i);
            }
        }

        // Молчаливый откат на стрелка был хуже ошибки: непонятно,
        // правильный ли класс запущен. Теперь о нём сказано вслух.
        Console.WriteLine($"[class] тег '{tag}' не знаю, беру стрелка");

        return PlayerClass.Archer;
    }

    /// <summary>
    /// Следующий класс по кругу. Именно по кругу, а не с ограничением:
    /// при клампе стрелка «вправо» на последнем классе ничего не делала,
    /// и переключить класс обратно было бы нечем.
    /// </summary>
    public static PlayerClass Next(PlayerClass c, int direction)
    {
        int next = (int)c + (direction < 0 ? -1 : 1);
        return Clamp(((next % Count) + Count) % Count);
    }

    /// <summary>Спрайт тела: у всех классов одинаковый размер 16x20.</summary>
    public static Sprite Body(PlayerClass c) => c switch
    {
        PlayerClass.Archer => Sprites.ArcherBody,
        PlayerClass.Samurai => Sprites.SamuraiBody,
        _ => Sprites.MageBody,
    };

    /// <summary>
    /// ASCII-имя спрайта тела: оно же имя файла в res\assets\sprites.
    ///
    /// Отдельный метод рядом с Body, а не разбор имени поля: при
    /// переименовании поля связь с файлом потерялась бы молча, и
    /// игра тихо вернулась бы к ASCII-рисунку.
    /// </summary>
    public static string BodyName(PlayerClass c) => c switch
    {
        PlayerClass.Archer => "ArcherBody",
        PlayerClass.Samurai => "SamuraiBody",
    _ => "MageBody",
    };

    /// <summary>Плащ для контрового света. У стрелка он короче и плотнее.</summary>
    public static Sprite Cape(PlayerClass c) => c switch
    {
    PlayerClass.Archer => Sprites.ArcherCape,
        _ => Sprites.MageCape,
    };

    /// <summary>ASCII-имя плаща: оно же имя файла.</summary>
  public static string CapeName(PlayerClass c) => c switch
  {
      PlayerClass.Archer => "ArcherCape",
        _ => "MageCape",
    };

    /// <summary>
    /// Короткое имя класса для имён файлов: archer или mage.
    ///
    /// Отдельный метод, потому что имя класса в интерфейсе
    /// («СТРЕЛОК») и имя файла (archer) - разные строки, и брать одно
    /// из другого значило бы переписывать имена при каждом переводе.
    /// </summary>
    public static string FileTag(PlayerClass c) => c switch
    {
        PlayerClass.Archer => "archer",
   PlayerClass.Samurai => "samurai",
  _ => "mage",
    };

    public static BeaconKind Beacon(PlayerClass c)
        => c switch { PlayerClass.Archer => BeaconKind.Campfire, _ => BeaconKind.Crystal };

    /// <summary>
    /// Базовый радиус ореола героя. У мага свет ровный и исходит из посоха,
    /// у стрелка - из факела в руке, он треплеться и бьёт дальше.
    /// </summary>
    public static float AuraRadius(PlayerClass c) => c switch
    {
        PlayerClass.Archer => 62f,
        PlayerClass.Samurai => AetherSequence.Entities.Samurai.SamuraiTuning.AuraRadius,
        _ => 58f,
    };

    /// <summary>Радиус ореола во время зарядки маяка: оба класса видят хуже.</summary>
    public static float ChargingRadius(PlayerClass c) => c switch
    {
        PlayerClass.Archer => 36f,
        PlayerClass.Samurai => 30f,
        _ => 34f,
    };

    /// <summary>Цвет собственного света, если стихия не окрашивает его.</summary>
    public static Color AuraColor(PlayerClass c)
        => c switch { PlayerClass.Archer => GameMath.Rgb(255, 168, 78), PlayerClass.Samurai => GameMath.Rgb(196, 226, 236), _ => GameMath.Rgb(150, 220, 255) };

    /// <summary>
    /// Доля стихии в цвете ореола. У факела огонь своё и стихию он почти не
    /// перебивает, у посоха наоборот - кристалл перекрашивается кастом.
    /// </summary>
    public static float AuraElementMix(PlayerClass c) => c switch
    {
        PlayerClass.Archer => 0.18f,
        _ => 0.35f,
    };

    /// <summary>
    /// Амплитуда мерцания факела. У мага ноль: сфера посоха стабильна.
    /// Именно по этому признаку в тесте отличаются классы на свету.
    /// </summary>
    public static float AuraFlicker(PlayerClass c) => c switch
    {
        PlayerClass.Archer => 0.09f,
        // У Самурая нет огня, поэтому ореол ровный: мерцание было бы
        // визуальным признаком факела, которого у него нет.
        _ => 0f,
    };

    /// <summary>Цвет света зажжённого маяка.</summary>
    public static Color BeaconColor(PlayerClass c)
        => c switch { PlayerClass.Archer => GameMath.Rgb(255, 150, 62), PlayerClass.Samurai => GameMath.Rgb(196, 226, 236), _ => GameMath.Rgb(150, 220, 255) };

    /// <summary>Мерцание света маяка: костёр дышит, кристалл горит ровно.</summary>
    public static float BeaconFlicker(PlayerClass c) => c switch
    {
        PlayerClass.Archer => 0.11f,
        _ => 0f,
    };

    /// <summary>Максимальное здоровье класса.</summary>
    public static float MaxHp(PlayerClass c) => c switch
    {
        PlayerClass.Archer => 108f,
        PlayerClass.Samurai => AetherSequence.Entities.Samurai.SamuraiTuning.MaxHp,
        _ => 120f,
    };

    /// <summary>Перезарядка рывка, секунды.</summary>
    public static float DashCooldown(PlayerClass c) => c switch
    {
        PlayerClass.Archer => 0.40f,
        PlayerClass.Samurai => AetherSequence.Entities.Samurai.SamuraiTuning.DashCooldown,
        _ => 0.52f,
    };

    /// <summary>Шанс критического удара.</summary>
    public static float CritChance(PlayerClass c) => c switch
    {
        PlayerClass.Archer => 0.14f,
        PlayerClass.Samurai => AetherSequence.Entities.Samurai.SamuraiTuning.CritChance,
        _ => 0.05f,
    };

    /// <summary>Регенерация маны в секунду.</summary>
    // У Самурая нет маны: она тратится на заклинания мага и натяжение
    // лука стрелка. Значение оставлено, чтобы полоса в интерфейсе не
    // прыгала при смене класса.
    public static float ManaRegen(PlayerClass c) => c switch
    {
        PlayerClass.Archer => 16f,
        PlayerClass.Samurai => 0f,
        _ => 18f,
    };
}
