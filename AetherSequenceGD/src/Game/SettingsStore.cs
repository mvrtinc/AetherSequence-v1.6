#nullable enable
using AetherSequence.Entities;
using Godot;
using FileAccess = Godot.FileAccess;

namespace AetherSequence.Game;

/// <summary>
/// Настройки игрока и их сохранение.
///
/// Хранятся в обычном текстовом файле в <c>user://</c>, а не в
/// ресурсах Godot: настройки меняются во время игры и должны переживать
/// перезапуск, а <c>ResourceSaver</c> для шести чисел избыточен.
///
/// Файл читается один раз при старте и пишется только при изменении.
/// Каждая запись перезаписывает файл целиком: полнота важнее
/// скорости, а писать несколько раз в секунду нельзя - это портит
/// диск.
/// </summary>
internal sealed class SettingsStore
{
    private const string Path = "user://aether_settings.cfg";

    /// <summary>Класс, с которым запускается игра.</summary>
  public PlayerClass Class { get; set; } = PlayerClass.Archer;

    /// <summary>Громкость звуков, 0..1.</summary>
    public float SfxVolume { get; set; } = 0.75f;

    /// <summary>Громкость музыки, 0..1.</summary>
  public float MusicVolume { get; set; } = 0.4f;

    /// <summary>Тихие шаги в интерфейсе.</summary>
    public bool UiSound { get; set; } = true;

/// <summary>Тряска камеры от взрывов.</summary>
    public bool ScreenShake { get; set; } = true;

    /// <summary>
    /// Повтор последнего заклинания по отдельной кнопке.
    ///
    /// Выключается не «на всякий случай», а по двум причинам.
    /// Во-первых, повтор дешевле набора рун заново, и привычка
    /// жать одну кнопку незаметно превращает игру в нажатие одной
    /// кнопки. Во-вторых, на геймпаде средняя кнопка рядом с
/// лицом, и её нажатие легко задеть вместе с другими.
 /// </summary>
    public bool QuickCast { get; set; } = true;

    /// <summary>
    /// Миникарта в правом верхнем углу.
    ///
 /// Выключается не из-за красоты, а из-за размера: на окне
    /// 1366x768 панель съедает заметный кусок экрана, а игрок
    /// всё равно смотрит в центр, где идёт бой.
    /// </summary>
    public bool Minimap { get; set; } = true;

    /// <summary>Обводить цель мягкого захвата.</summary>
    public bool TargetLock { get; set; } = true;

    /// <summary>
    /// Свой прицел вместо системного.
    ///
    /// Системный курсор на чёрной пещере почти не виден, а играть
    /// приходится в темноте. По умолчанию выключено: свой прицел
 /// не умеет того, что умеет системный, вроде смены формы на
    /// текстовом поле.
    /// </summary>
    public bool OwnCrosshair { get; set; }

    /// <summary>
    /// Три приёма колчана, номера в <c>TechniqueSet</c>.
    ///
    /// Хранятся номерами, а не названиями: при переименовании приёма
    /// настройки не поедут, и в файле читается «приём 3», а не
 /// «МАЯК».
    /// </summary>
    public int[] Quiver { get; set; } = { 1, 3, 0 };

    /// <summary>
    /// Режим прицела: 0 - только мышь, 1 - мягкий захват цели.
    ///
    /// Мягкий захват берёт цель, если она близко к курсору. Сама механика
 /// перенесена вместе с логикой, но выставить её было негде.
    /// </summary>
    public int AimMode { get; set; }

    /// <summary>
    /// Радиус мягкого захвата в градусах.
    ///
    /// 12 - значение из старой версии. Больше - прицел сам притягивается
    /// к врагам, меньше - прицел ведёт себя как обычный.
    /// </summary>
    public int AutoAimDegrees { get; set; } = 12;

    /// <summary>Масштаб интерфейса, 0.8..1.4.</summary>
    public float UiScale { get; set; } = 1f;

    /// <summary>Показывать счётчик кадров.</summary>
    public bool ShowFps { get; set; }

    /// <summary>
    /// Прятать системный курсор над игрой.
    ///
    /// Нужен, когда прицел рисуется своим курсором, иначе видны оба.
    /// </summary>
    public bool LockCursor { get; set; }
    /// <summary>
  /// Авто-стрельба включена.
    ///
    /// Лук, натянутый до конца, сам начинал пускать стрелы каждые 0.22
  /// секунды. Выключатель нужен, чтобы таймер можно было удерживать.
    /// </summary>
    public bool AutoFire { get; set; } = true;

    /// <summary>Пауза между авто-выстрелами, сотые доли секунды.</summary>
    public int AutoFireInterval { get; set; } = 22;

    /// <summary>
    /// Качество графики: 0 - низкое, 1 - среднее, 2 - высокое.
    ///
    /// Перенесено из старой версии вместе со смыслом. Низкое отключает
    /// темноту и лужи света - на слабой машине это самый дорогой
    /// кусок отрисовки. Среднее возвращает темноту и свет, но без
    /// пыли. Высокое добавляет пылинки в воздухе.
    ///
    /// По умолчанию высокое: игра и так тёмная, и лишать её света
    /// ради экономии никто не просил.
    /// </summary>
    public int GraphicsQuality { get; set; } = 2;

    /// <summary>
    /// Пылинки в воздухе.
    ///
    /// Отдельный выключатель, а не часть качества: на среднем
    /// качестве пыли нет по умолчанию, но включить её можно и там.
    /// </summary>
    public bool Dust { get; set; } = true;

    /// <summary>
    /// Масштабирование окна: 0 - целое, 1 - по окну.
    ///
    /// Целое масштабирует картинку только в целое число раз и
    /// добивает остаток чёрными полосами. Так пиксель остаётся
    /// квадратным, и мыло не появляется. По окну заполняет окно
    /// целиком, но на неудобном размере картинка растягивается
    /// дробно и пиксели становятся неровными.
    /// </summary>
    public int ScaleMode { get; set; }

    /// <summary>
    /// Интерфейс в масштабе окна.
    ///
    /// Включён - интерфейс растягивается вместе с игрой. Выключен -
    /// рисуется один к одному, и на большом окне подписи остаются
    /// мелкими и чёткими. Нужен на мониторах, где игру растягивают
    /// на нецелое число, а мелкий текст мылится сильнее картинки.
    /// </summary>
    public bool NativeUi { get; set; } = true;

    /// <summary>
    /// Переназначенные клавиши: действие - список кодов через запятую.
    ///
    /// Хранятся числами, а не именами: имена в Godot менялись, а код
 /// клавиши - нет. Ключ-строка используется как есть, поэтому
  /// переназначение любого действия подхватывается одинаково.
 /// </summary>
    public Dictionary<string, string> Bindings { get; } = new();

    /// <summary>
    /// Рекорды по классам: глубина, очки, убийства, число забегов.
    ///
    /// В старой версии это были четыре списка по числу классов. Здесь
    /// то же самое, но парами «ключ-значение»: список фиксированной
    /// длины приходилось бы расширять полями при каждой правке, а
    /// здесь добавление нового рекорда не трогает формат файла.
    ///
    /// Рекорды пишутся только при реальном улучшении, иначе файл
    /// переписывался бы после каждого забега впустую.
    /// </summary>
    public Dictionary<string, int> Records { get; } = new();

    private static string Key(PlayerClass c, string name) =>
        CharacterClasses.FileTag(c) + "_" + name;

    /// <summary>Рекорд класса по глубине, 0 - забегов ещё не было.</summary>
    public int BestDepth(PlayerClass c) => ReadRecord(c, "depth");

    public int BestScore(PlayerClass c) => ReadRecord(c, "score");

    public int BestKills(PlayerClass c) => ReadRecord(c, "kills");

    /// <summary>Сколько забегов отыграно за класс.</summary>
    public int Runs(PlayerClass c) => ReadRecord(c, "runs");

    private int ReadRecord(PlayerClass c, string name)
        => Records.TryGetValue(Key(c, name), out int v) ? v : 0;

    private void WriteRecord(PlayerClass c, string name, int value)
        => Records[Key(c, name)] = value;

    /// <summary>
    /// Записать результат забега.
    ///
    /// Глубина, очки и убийства обновляются только при улучшении, а
 /// счётчик забегов растёт всегда - поэтому метод всегда изменяет
    /// данные и вызывающий код должен писать файл при любом вызове.
    /// Возвращать признак изменения здесь незачем: он был бы всегда
 /// истинным и только вводил бы в заблуждение.
    /// </summary>
    public void RecordRun(PlayerClass c, int depth, int score, int kills)
    {
   if (depth > BestDepth(c)) WriteRecord(c, "depth", depth);
        if (score > BestScore(c)) WriteRecord(c, "score", score);
        if (kills > BestKills(c)) WriteRecord(c, "kills", kills);

        WriteRecord(c, "runs", Runs(c) + 1);
    }

    /// <summary>
    /// Прочитать настройки. Отсутствующий или испорченный файл не
  /// считается ошибкой: игра запускается с значениями по умолчанию.
    /// </summary>
    public static SettingsStore Load()
    {
    SettingsStore s = new();
        if (!FileAccess.FileExists(Path)) return s;

        using FileAccess? f = FileAccess.Open(Path, FileAccess.ModeFlags.Read);
    if (f is null) return s;

    foreach (string line in f.GetAsText().Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
        // Файл правится руками, поэтому строка без разделителя и с
        // лишним пробелом - обычное дело, а не ошибка программы.
            int eq = line.IndexOf('=');
      if (eq <= 0) continue;

string key = line[..eq].Trim();
            string value = line[(eq + 1)..].Trim();

// Привязки клавиш разбираются отдельно и ПО ПРЕФИКСУ, а не
      // через switch: case "bind_" сравнивает строку целиком, и строка
      // "bind_rune1" с ним никогда не совпала бы. Переназначение
      // молча не загружалось - игра просто забывала его при
      // каждом запуске.
            //
    // Рекорды разбираются так же: префикс "rec_", а всё, что за ним,
  // и есть ключ записи.
            if (key.StartsWith("rec_", StringComparison.Ordinal))
    {
    string name = key[4..];
      if (name.Length > 0 && int.TryParse(value, out int record)) s.Records[name] = record;
  continue;
       }

            if (key.StartsWith("bind_", StringComparison.Ordinal))
            {
       string action = key[5..];
      if (action.Length > 0) s.Bindings[action] = value;
   continue;
            }

            switch (key)
            {
case "class":
     // Граница берётся из реестра, а не константой: при «cls < 2»
   // выбор третьего класса молча отбрасывался, и Самурай нельзя
  // было бы выбрать ни в меню, ни через файл настроек - он просто
       // тихо возвращался к стрелку.
     if (int.TryParse(value, out int cls) && cls >= 0 && cls < CharacterClasses.Count)
   {
        s.Class = (PlayerClass)cls;
          }
   break;

        case "sfx":
              s.SfxVolume = ParseVolume(value, s.SfxVolume);
    break;

     case "music":
              s.MusicVolume = ParseVolume(value, s.MusicVolume);
    break;

         case "ui_sound":
     s.UiSound = value == "1";
            break;

case "shake":
    s.ScreenShake = value == "1";
            break;

case "quickcast":
    s.QuickCast = value == "1";
             break;

        case "minimap":
      s.Minimap = value == "1";
            break;

     case "target_lock":
    s.TargetLock = value == "1";
   break;

  case "own_crosshair":
       s.OwnCrosshair = value == "1";
            break;

          case "quiver":
              {
      // Колчан читается одной строкой "q1,q2,q3". Номера приёмов, а
      // не названия: при переименовании приёма настройки не поедут.
     string[] parts = value.Split(',');
            int[] picked = new int[3];
    int got = 0;

        foreach (string part in parts)
  {
        if (!int.TryParse(part.Trim(), out int idx)) continue;
 if (got >= 3) break;
     picked[got++] = idx;
            }

   if (got == 3)
    {
    // Диапазон не проверяется здесь: настройки живут в Godot-слое и не
    // видят TechniqueSet из src\Entities. Номер проверяется в момент
     // применения колчана, где список приёмов уже под рукой.
      for (int i = 0; i < 3; i++) s.Quiver[i] = Math.Max(0, picked[i]);
        }
       break;
      }

                case "aim_mode":
      // 0 - только мышь, 1 - мягкий захват. Всё, что не 1,
    // считается мышью: битая настройка не должна ломать игру.
    s.AimMode = value == "1" ? 1 : 0;
  break;

              case "auto_aim":
  s.AutoAimDegrees = int.TryParse(value, out int aim) ? Math.Clamp(aim, 0, 45) : 12;
      break;

        case "ui_scale":
            s.UiScale = int.TryParse(value, out int us)
        ? AetherSequence.Core.GameMath.Clamp(us / 100f, 0.8f, 1.4f)
   : 1f;
             break;

case "show_fps":
   s.ShowFps = value == "1";
    break;

        case "lock_cursor":
   s.LockCursor = value == "1";
   break;


      case "auto_fire":
   s.AutoFire = value == "1";
   break;


        case "auto_fire_interval":
    // Сотые доли секунды: 5 - это 0.05 с, чаще лук стрелять не должен.
     s.AutoFireInterval = int.TryParse(value, out int af) ? Math.Clamp(af, 5, 200) : 22;
    break;

        case "graphics":
            s.GraphicsQuality = int.TryParse(value, out int gq) ? Math.Clamp(gq, 0, 2) : 2;
        break;

    case "dust":
 s.Dust = value == "1";
            break;

        case "scale_mode":
            s.ScaleMode = value == "1" ? 1 : 0;
      break;

        case "native_ui":
    s.NativeUi = value == "1";
  break;
        }
}

        return s;
    }

    /// <summary>
    /// Громкость из текста.
 ///
    /// В процентах, а не в долях: в файле «70» читается человеком,
 /// а «0.7» приходится угадывать. Приводится сразу к 0..1.
    /// </summary>
    private static float ParseVolume(string value, float fallback)
    {
        if (!int.TryParse(value, out int pct)) return fallback;
        return AetherSequence.Core.GameMath.Clamp01(pct / 100f);
}

    /// <summary>
    /// Записать настройки.
    ///
    /// Ошибка записи не роняет игру: если папка недоступна, настройки
    /// просто не переживут перезапуск, но это лучше, чем вылет при
    /// переключении громкости.
 /// </summary>
    public void Save()
    {
        try
        {
        using FileAccess f = FileAccess.Open(Path, FileAccess.ModeFlags.Write);
            if (f is null) return;

     f.StoreLine($"class={(int)Class}");
f.StoreLine($"sfx={MathF.Round(SfxVolume * 100f)}");
      f.StoreLine($"music={MathF.Round(MusicVolume * 100f)}");
            f.StoreLine($"ui_sound={(UiSound ? 1 : 0)}");
    f.StoreLine($"shake={(ScreenShake ? 1 : 0)}");
 f.StoreLine($"quickcast={(QuickCast ? 1 : 0)}");
  f.StoreLine($"minimap={(Minimap ? 1 : 0)}");
   f.StoreLine($"target_lock={(TargetLock ? 1 : 0)}");
 f.StoreLine($"own_crosshair={(OwnCrosshair ? 1 : 0)}");
   f.StoreLine($"quiver={Quiver[0]},{Quiver[1]},{Quiver[2]}");
            f.StoreLine($"aim_mode={AimMode}");
        f.StoreLine($"auto_aim={AutoAimDegrees}");
f.StoreLine($"ui_scale={MathF.Round(UiScale * 100f)}");
     f.StoreLine($"show_fps={(ShowFps ? 1 : 0)}");
            f.StoreLine($"lock_cursor={(LockCursor ? 1 : 0)}");
            f.StoreLine($"auto_fire={(AutoFire ? 1 : 0)}");
        f.StoreLine($"auto_fire_interval={AutoFireInterval}");
            f.StoreLine($"graphics={GraphicsQuality}");
            f.StoreLine($"dust={(Dust ? 1 : 0)}");
            f.StoreLine($"scale_mode={ScaleMode}");
        f.StoreLine($"native_ui={(NativeUi ? 1 : 0)}");

foreach (KeyValuePair<string, string> kv in Bindings)
  f.StoreLine($"bind_{kv.Key}={kv.Value}");

            // Рекорды пишутся ключ-значение, а не списками: новый
  // вид рекорда не требует менять формат файла, и старые версии
            // файла читаются без правок.
        foreach (KeyValuePair<string, int> kv in Records)
                f.StoreLine($"rec_{kv.Key}={kv.Value}");
        }
  catch (System.Exception)
   {
   // Настройки не записались. Игра продолжается с текущими
         // значениями в памяти.
        }
    }
}