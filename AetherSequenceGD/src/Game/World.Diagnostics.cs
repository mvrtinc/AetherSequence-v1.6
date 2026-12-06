using Godot;
using System;
using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Audio;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;
using Color = Godot.Color;
using NVector2 = System.Numerics.Vector2;
using GVector2 = Godot.Vector2;
using Vector2 = System.Numerics.Vector2;

namespace AetherSequence.Game;

// Diagnostics: отдельная обязанность корневого узла.

public partial class World : Node2D
{

    /// <summary>Кадров до снимка, если задан флаг --shot.</summary>
    private int _shotFrames;

    /// <summary>Куда положить снимок кадра.</summary>
    private string _shotPath = "user://shot.png";

/// <summary>
    /// Показать по одному кадру каждого листа анимации заклинаний.
///
/// Маг в автоматическом снимке не кастует - автобой стреляет только
    /// из лука, - а без каста растровые анимации нечем проверить.
    /// Листы выкладываются в ряд перед игроком, по одному на позицию.
    /// </summary>
    private void StageCastForShot()
    {
        if (!_shotCast) return;

        string[] sheets =
        {
            "fire-bolt", "smoke-bolt", "claw-bolt",
            "arcane-nova", "ring-nova", "shock-ring",
            "comet-rain", "shard-rain", "void-field",
        };

        NVector2 here = _sim.Player.Pos;
        int placed = 0;

        // Жизнь здесь намеренно большая. Обычный каст живёт треть
        // секунды, а снимок берётся на двадцатом кадре: к тому моменту
        // короткая анимация уже истекла, и на кадре было пусто. Плюс
        // возраст выставляется вручную - так каждый лист попадает на
        // свой кадр, а не на первый.
        const float life = 6f;

        for (int i = 0; i < sheets.Length; i++)
        {
            // Разброс намеренно мал: круг света игрока гаснет примерно к
            // шестидесяти мировым пикселям, а раньше листы раскладывались
            // вдоль 270 пикселей - семь из девяти попадали за пределы света
            // и маска темноты съедала их целиком.
            NVector2 at = here + new NVector2((i - 4) * 15f, -18f + (i % 2) * 30f);

            _sim.Effects.CastSpriteAt(at, sheets[i], 40f, life);

            CastSprite cs = _sim.Effects.CastSprites[^1];
            cs.Age = life * (0.05f + 0.1f * i);
            _sim.Effects.CastSprites[^1] = cs;
            placed++;
        }

        Console.WriteLine($"[gd] анимации каста для снимка: {placed}, " +
            $"листы на диске: {(SpellSheets.Available ? "есть" : "НЕТ")}");
    }

    /// <summary>
    /// Разбор флагов запуска: --shot[=путь] снимает кадр и выходит.
    ///
    /// Снимок делается из текстуры вьюпорта, а не с рабочего стола:
    /// в кадр попадает ровно то, что нарисовала игра, без панелей
    /// и без того, что на экране лежит что-то ещё.
    /// </summary>
    private void ParseShotArgs()
    {
foreach (string arg in OS.GetCmdlineUserArgs())
     {
    // --shot-frames разбирается раньше --shot, иначе строка попала бы
   // в --shot как путь: "--shot-frames=400" начинается с "--shot",
        // и имя файла вышло бы "400".
        if (arg.StartsWith("--shot-frames="))
        {
  int frames = int.Parse(arg[14..]);
       _shotFrames = Math.Clamp(frames, 1, 3000);
   Console.WriteLine($"[gd] снимок через {_shotFrames} кадров");
         continue;
    }

if (!arg.StartsWith("--shot")) continue;

   // Снимок -- это ровно "--shot" или "--shot=путь". Все подкоманды
          // вида --shot-enemies / --shot-cast / --shot-menu начинаются с
   // того же "--shot" и без этой проверки попадали сюда: путь не
          // находился, и снимок молча писался в user://shot.png вместо
    // запрошенного имени.
   if (arg.Length > 6 && arg[6] == '-') continue;

          _shotFrames = _shotFrames > 0 ? _shotFrames : 30;
        int eq = arg.IndexOf('=');
        _shotPath = eq >= 0 ? arg[(eq + 1)..] : "user://shot.png";
    }

        foreach (string arg in OS.GetCmdlineUserArgs())
        {
if (arg == "--no-shadow") _noShadow = true;
            if (arg == "--no-dark") _noDark = true;

// Автобой нужен только для снимков кадра: без него в кадре
     // пустая пещера, потому что стрелять некому.
     if (arg == "--auto-fight") _autoFight = true;

  // Маг колдует сам. Без этого --auto-fight для мага бесполезен:
        // он держит лук, а у мага лука нет.
        if (arg == "--auto-cast") _autoCast = true;

// Показать экран карт для снимка. Отдельно от реального
  // выбора: карты нужно увидеть, не убивая врагов.
  if (arg == "--show-cards") _showCards = true;

            // Зажечь маяки для снимка. Иначе маяк не горит, а подойти
            // и постоять у него в автоматическом снимке невозможно:
            // значит проверить его свет нечем. Только для диагностики.
if (arg == "--light-beacons") _lightBeacons = true;

   if (arg == "--shot-enemies") _shotEnemies = true;

  if (arg == "--shot-cast") _shotCast = true;

// Снимок главного меню.
if (arg == "--shot-menu") _shotMenu = true;

// Снимки паузы и финала.
if (arg == "--shot-pause") _shotPause = true;
     if (arg == "--shot-confirm") _shotConfirm = true;
if (arg == "--shot-end") _shotEnd = true;
if (arg == "--shot-win") _shotWin = true;

// Снимок экрана настроек из главного меню.
if (arg == "--shot-settings") _shotSettings = true;

// Снимки экрана колчана.
if (arg == "--shot-quiver") _shotQuiver = true;

// Снимок экрана клавиш.
if (arg == "--shot-keys") _shotKeys = true;

// Проверка ввода внутри игры.
if (arg == "--test-input") _testInput = true;

// Проверка паузы изнутри.
            if (arg == "--test-pause") _testPause = true;

      // Проверка сброса клавиш изнутри игры.
        if (arg == "--test-keyreset") _testKeyReset = true;

   // Подвести игрока к маяку для снимка: подсказку «УДЕРЖИВАЙ F» и
        // идущую зарядку иначе не на чем увидеть - в пустой пещере
   // игрок стоит далеко от любого кристалла.
 if (arg == "--near-beacon") _nearBeacon = true;
            if (arg == "--near-wall") _nearWall = true;
   if (arg == "--narrow-pass") _inNarrowPass = true;

            // Подвести игрока к выходу и/или открыть портал: снимок
            // портала делается у дальней комнаты, а путь там открывается
            // только после зачистки этажа.
            if (arg == "--near-exit") _nearExit = true;
            if (arg == "--exit-open") _exitOpen = true;
            if (arg == "--dump-frames") _dumpFrames = true;

            // Подвести игрока к особой комнате для снимка: и зал кристалла,
            // и испытание стоят вдали от спавна, и без телепорта к ним
            // не подойти - путь через весь этаж в автоматическом прогоне
            // не проходится.
            if (arg == "--near-shrine") _nearShrine = true;
            if (arg == "--near-trial") _nearTrial = true;

// Тень ореола игрока включается только флагом: по умолчанию её нет,
        // она давала ложное впечатление, будто тени идут не от того.
   if (arg == "--no-glow-shadow") _noGlowShadow = true;

// Класс переключается флагом. Он же отключает главное меню: класс
        // уже выбран, спрашивать ещё раз незачем.
        if (arg.StartsWith("--class="))
  {
         _playerClass = CharacterClasses.FromFileTag(arg[8..]);
   _startInMenu = false;
        }

        // Снимок боя идёт сразу в игру - см. конец разбора флагов.


            // Сид и глубина задаются флагами, иначе падение генератора
     // невозможно воспроизвести: тот же уровень нельзя будет получить
    // второй раз.
if (arg.StartsWith("--seed="))
   {
uint parsed = uint.Parse(arg[7..]);
     _seed = parsed;
         // Явный сид должен пережить перезапуск сцены: иначе
         // «начать забег» после выхода в меню выдала бы другой
         // уровень, чем тот, который запросили флагом.
        _flagSeed = parsed;
   _runSeed = parsed;
    }

  if (arg.StartsWith("--depth="))
      {
 _depth = int.Parse(arg[8..]);
            }
      }

    // Решение про главное меню принимается только после разбора всех
        // флагов, а не внутри цикла.
        //
        // Снимок боя идёт сразу в игру: --shot снимает кадр сражения,
        // и меню перед ним только закрыло бы обзор. Но настройки
        // снимаются из главного меню: пункт «НАСТРОЙКИ» стоит третьим,
    // и --shot-settings ставит курсор именно на него. Проверка внутри
        // цикла решала это на первом же аргументе, когда --shot-settings
        // ещё не был прочитан, и снимок получался боевым.
        //
        // Экраны клавиш и колчана в исключение НЕ входят: они
        // открываются прямо из кода, главное меню им не нужно, и
        // запускать их поверх боя полезнее - видно игру под экраном.
        if (_shotFrames > 0 && !_shotMenu && !_shotSettings) _startInMenu = false;
    }

    private bool _noShadow;
    private bool _noDark;
    private bool _autoFight;

    /// <summary>Маг набирает руны сам: только по флагу --auto-cast.</summary>
    private bool _autoCast;

    /// <summary>Диагностика света: зажечь маяки перед снимком кадра.</summary>
    private bool _lightBeacons;

    /// <summary>Подранить и подвинуть врагов для снимка: --shot-enemies.</summary>
    private bool _shotEnemies;

    /// <summary>Показать анимации каста для снимка: --shot-cast.</summary>
    private bool _shotCast;

    /// <summary>Снимок кадра самого меню: --shot иначе уводит запуск в бой.</summary>
    private bool _shotMenu;

    /// <summary>Снимок экрана паузы.</summary>
    private bool _shotPause;

    /// <summary>Снимок диалога подтверждения выхода.</summary>
    private bool _shotConfirm;

    /// <summary>Снимок финального экрана.</summary>
    private bool _shotEnd;

    /// <summary>Снимок экрана победы, а не поражения.</summary>
    private bool _shotWin;

    /// <summary>Снимок экрана настроек.</summary>
    private bool _shotSettings;

    /// <summary>Снимок экрана колчана.</summary>
    private bool _shotQuiver;

    /// <summary>Снимок экрана клавиш.</summary>
    private bool _shotKeys;

    /// <summary>Проверка ввода внутри игры.</summary>
    private bool _testInput;

    /// <summary>Проверка паузы изнутри.</summary>
    private bool _testPause;

    /// <summary>
    /// Проверка сброса клавиш изнутри.
    ///
    /// Сброс на BACKSPACE без окна в фокусе не нажмёшь, а ошибка в нём
    /// стоит тихой потери второй клавиши: у ходьбы пропадали стрелки, у
    /// рывка - ПКМ и Пробел. Поэтому каждая строка сбрасывается и
    /// результат печатается.
 /// </summary>
    private void RunKeyResetSelfTest()
    {
        _testKeyReset = false;

        (string action, string label)[] rows = KeyBindScreen.Actions();
        Console.WriteLine("[сброс-тест] проверка сброса клавиш");

        for (int i = 0; i < rows.Length; i++)
        {
            // Перед сбросом ломаем строку нарочно: иначе сбросу нечего
            // возвращать и проверка ничего не доказывает.
            InputMap.ActionEraseEvents(rows[i].action);
            InputMap.ActionAddEvent(rows[i].action,
                new InputEventKey { PhysicalKeycode = Key.Key9 });

            _keys.ResetRowAt(i);

            List<string> got = new();
            foreach (InputEvent ev in InputMap.ActionGetEvents(rows[i].action))
            {
                got.Add(ev switch
                {
                    InputEventKey k => KeyName((k.PhysicalKeycode != 0 ? k.PhysicalKeycode : k.Keycode)),
                    InputEventMouseButton m => MouseButtonName(m.ButtonIndex),
                    _ => "?",
                });
            }

            Console.WriteLine($"  {rows[i].label}: {string.Join(", ", got)}");
        }

        Console.WriteLine("[сброс-тест] проверка завершена");
    }

    /// <summary>Клавиша читаемым именем для отчёта.</summary>
    private static string KeyName(Key key)
    {
        if (key == Key.Up) return "Up";
        if (key == Key.Down) return "Down";
        if (key == Key.Left) return "Left";
        if (key == Key.Right) return "Right";
        if (key == Key.Backspace) return "Backspace";
        return key.ToString();
    }

    /// <summary>Кнопка мыши читаемым именем для отчёта.</summary>
    private static string MouseButtonName(MouseButton button) => button switch
    {
        MouseButton.Left => "ЛКМ",
        MouseButton.Right => "ПКМ",
        MouseButton.Middle => "СКМ",
        _ => button.ToString(),
    };

    private bool _testKeyReset;

    /// <summary>Диагностика света: поставить игрока к маяку.</summary>
    private bool _nearBeacon;

    /// <summary>Диагностика света: игрок вплотную к стене.</summary>
    private bool _nearWall;

    /// <summary>Диагностика света: игрок в проходе шириной в клетку.</summary>
    private bool _inNarrowPass;

    /// <summary>Подставить игрока к выходу для снимка портала.</summary>
    private bool _nearExit;

    /// <summary>Открыть портал для снимка, не дожидаясь зачистки этажа.</summary>
    private bool _exitOpen;

    /// <summary>Подвести игрока к залу кристалла для снимка.</summary>
    private bool _nearShrine;

    /// <summary>Подвести игрока к испытанию для снимка волны.</summary>
    private bool _nearTrial;

    /// <summary>Диагностика анимации: выгрузить все кадры тел в лист.</summary>
    private bool _dumpFrames;

    /// <summary>
    /// Выгрузить кадры анимации тел всех классов одним листом.
 ///
    /// Задумано как проверка руками, а не как тест. Консольные
  /// проверки бросают нативный Godot: любой вызов Image или
    /// ResourceLoader из них кончается AccessViolationException, поэтому
    /// выведенные кадры там не проверить в принципе. Здесь нативный
    /// движок есть, и кадры можно выписать и посмотреть.
    ///
    /// Лист нужен, чтобы увидеть главное: кадры обязаны отличаться
 /// друг от друга. Если бы все они совпадали, анимация выглядела бы
    /// работающей, а на деле ничего не двигала бы.
 /// </summary>
    private void DumpAnimationFrames()
    {
        if (!_dumpFrames) return;

        PlayerClass[] classes =
        {
            PlayerClass.Mage, PlayerClass.Archer, PlayerClass.Samurai,
        };

_dumpFrames = false;

        foreach (PlayerClass cls in classes)
        {
            string tag = CharacterClasses.FileTag(cls);
            ImageTexture body = CharacterClasses
                .Body(cls)
                .Texture(CharacterClasses.BodyName(cls));

            ImageTexture[]? idle = BodyAnimator.IdleFramesOf(tag, body);
            ImageTexture[]? walk = BodyAnimator.WalkFramesOf(tag, body);
            ImageTexture[]? dash = BodyAnimator.DashFramesOf(tag, body);
            ImageTexture[]? cast = BodyAnimator.CastFramesOf(tag, body);

            ImageTexture[]?[] all = { idle, walk, dash, cast };
            string[] names = { "покой", "ходьба", "рывок", "замах" };

            for (int s = 0; s < all.Length; s++)
            {
                ImageTexture[]? frames = all[s];
                if (frames is null) continue;

                int w = frames[0].GetWidth();
                int h = frames[0].GetHeight();

                Image sheet = Image.CreateEmpty(w * frames.Length, h, false, Image.Format.Rgba8);

        for (int i = 0; i < frames.Length; i++)
   {
                    Image frame = frames[i].GetImage();
           for (int y = 0; y < h; y++)
       {
     for (int x = 0; x < w; x++)
   {
        sheet.SetPixel(i * w + x, y, frame.GetPixel(x, y));
          }
             }
    }

        Error err = sheet.SavePng($"user://anim_{tag}_{names[s]}.png");
    Console.WriteLine($"[gd] анимация {tag}/{names[s]}: {frames.Length} кадров {w}x{h}, {err}");
       }
        }
    }

    /// <summary>Диагностика света: тень у ореола игрока поверх.</summary>
  private bool _noGlowShadow;
    private bool _showCards;

    private void SaveShot()
    {
        Image img = GetViewport().GetTexture().GetImage();
        Error err = img.SavePng(_shotPath);

        // Средняя яркость кадра - единственный честный признак того,
        // что темнота не съела всё: на чёрном кадре освещённого коридора
        // быть не может.
        float sum = 0f;
        long samples = 0;
        for (int y = 0; y < img.GetHeight(); y += 4)
        {
            for (int x = 0; x < img.GetWidth(); x += 4)
            {
  Color c = img.GetPixel(x, y);
 sum += (c.R + c.G + c.B) / 3f;
                samples++;
   }
        }

        Console.WriteLine($"[gd] снимок сохранён: {err} " +
            $"размер {img.GetWidth()}x{img.GetHeight()}, " +
        $"средняя яркость {sum / Math.Max(1, samples):F3}");

        ProfileLine(img);
    }

    /// <summary>Пауза была открыта перед удержанием.</summary>

    private bool _beforePause;


    /// <summary>Шаг проверки паузы.</summary>
    private int _pauseStep;

    /// <summary>
    /// Проверка паузы без клавиатуры.
    ///
    /// Проверяется ровно то, что было сломано: пауза открывается по
 /// одному нажатию, мир на ней стоит и по второму нажатию
 /// отпускается. Раньше Escape ловился напрямую, и при удержании
 /// пауза включалась и выключалась каждый кадр.
 /// </summary>
    private void RunPauseSelfTest()
    {
        _pauseStep++;

        switch (_pauseStep)
        {
case 1:
   // Стартуем с чистого состояния: ни паузы, ни меню. Иначе
      // следующее же нажатие уходило в ветку «уже на паузе».
      _paused = false;
      _menu.Close();
        _end.Close();
      PressEscape(true);
        break;

case 3:
  Report("Escape открывает паузу", _menu.IsOpen && _paused);
        PressEscape(false);
        break;

            case 4:
                // Пока клавиша не отпущена, повторного нажатия быть
                // не должно: иначе мир только запускался бы.
                _beforePause = _menu.IsOpen;
                break;

            case 5:
                Report("удержание не переключает паузу", _menu.IsOpen == _beforePause);
                PressEscape(true);
                break;

            case 7:
                Report("повторное нажатие снимает паузу", !_menu.IsOpen);
                PressEscape(false);
                break;

            case 8:
                Console.WriteLine("[пауза-тест] проверка завершена");
                RequestQuit();
                break;
        }
    }
    private static void PressEscape(bool pressed)
    {
        Input.ParseInputEvent(new InputEventKey
        {
            Keycode = Key.Escape,
            PhysicalKeycode = Key.Escape,
            Pressed = pressed,
        });
    }

    private static void Report(string what, bool ok)
     => Console.WriteLine($"[пауза-тест] {(ok ? "ОК  " : "СБОЙ")} {what}");

    /// <summary>
    /// Профиль яркости поперёк кадра через игрока.
    ///
    /// Нужен для отладки света: на глаз «темновато» и «слишком темно» не
    /// отличить, а профиль показывает, где кончается пятно света и не
    /// съедает ли его темнота или виньетка. Остаётся вместе с флагом
    /// --shot, потому что настройка света ещё не закончена.
    /// </summary>
    private void ProfileLine(Image img)
    {
        int cy = img.GetHeight() / 2;
        var row = new System.Text.StringBuilder("яркость по горизонтали: ");
        for (int step = 0; step <= 10; step++)
        {
   int x = step * (img.GetWidth() - 1) / 10;
            Color c = img.GetPixel(x, cy);
 row.Append($"{(c.R + c.G + c.B) / 3f:F2} ");
   }
        Console.WriteLine($"[gd] {row}");

        var column = new System.Text.StringBuilder("яркость по вертикали:   ");
        for (int step = 0; step <= 10; step++)
  {
         int y = step * (img.GetHeight() - 1) / 10;
     Color c = img.GetPixel(img.GetWidth() / 2, y);
   column.Append($"{(c.R + c.G + c.B) / 3f:F2} ");
}
        Console.WriteLine($"[gd] {column}");

// Свет теперь в LightRig: у него много источников, и диагностика
        // одного узла рассказывала бы только про ореол игрока. Печатаем
        // освещённость в трёх точках вокруг игрока - по ней видно, темно
        // ли в пещере на самом деле, а не только то, что числа у узла верные.
    LightRig l = _light;
        if (l is null) return;

        Console.WriteLine($"[gd] свет: фон={l.AmbientLevel:F3} " +
            $"у игрока={l.ProbeAt(l.PlayerPos):F2} " +
       $"через 200 пикселей={l.ProbeAt(l.PlayerPos + new NVector2(200f, 0f)):F2} " +
   $"через 400 пикселей={l.ProbeAt(l.PlayerPos + new NVector2(400f, 0f)):F2}");
    }

    /// <summary>
    /// Камера.
    ///
    /// Границ уровня у узла намеренно нет: их прижимает логика в
    /// <c>Camera.Follow</c>, и результат она отдаёт готовым. Раньше
    /// прижимка была в обоих местах одновременно, и при выходе к краю
    /// камера получала две несовместимые поправки - вид прыгал на
    /// несколько пикселей при подходе к стене.
    ///
    /// Остаётся только зум и сглаживание позиции.
    /// </summary>
    /// <summary>
    /// Поставить игрока вплотную к маяку по флагу --near-beacon.
 ///
    /// Только для снимка: подсказка «УДЕРЖИВАЙ F» и кольцо зарядки
 /// рисуются рядом с кристаллом, а игрок в снимке стоит в центре
    /// комнаты. Без этого флага их не на чем увидеть.
    /// </summary>
    private void MovePlayerNearBeaconForShot()
    {
  if (!_nearBeacon) return;
        if (_sim.Crystals.Count == 0) return;

        PlayerLogic p = _sim.Player;
        if (p is null) return;

        Crystal target = _sim.Crystals[0];
        p.Pos = target.Pos + new NVector2(0f, 30f);

  Console.WriteLine($"[gd] игрок поставлен к маяку ({p.Pos.X:F0}, {p.Pos.Y:F0})");
    }

    /// <summary>
    /// Подвести игрока к залу кристалла по флагу --near-shrine.
    ///
    /// Только для снимка. Предпочтительно встаём у кристалла зала:
    /// именно там показываются подсказка зарядки и награда за находку.
    /// Если кристалла нет (Самурай), встаём в центр комнаты - зал всё
    /// равно остаётся ролью с увеличенным размером.
    /// </summary>
    private void MovePlayerNearShrineForShot()
    {
        if (!_nearShrine) return;

        PlayerLogic p = _sim.Player;
        if (p is null) return;

        int room = -1;
        for (int i = 0; i < _sim.Level.Rooms.Count; i++)
        {
            if (_sim.Level.Rooms[i].Kind == RoomKind.CrystalShrine)
            {
                room = i;
                break;
            }
        }

        if (room < 0)
        {
            Console.WriteLine("[gd] зала кристалла на этаже нет - флаг --near-shrine пропущен");
            return;
        }

        foreach (Crystal c in _sim.Crystals)
        {
            if (c.RoomIndex != room) continue;

            p.Pos = c.Pos + new NVector2(0f, 30f);
            Console.WriteLine($"[gd] игрок поставлен в зал кристалла (комната {room})");
            return;
        }

        // Кристалла в зале нет - берём свободную точку от центра, иначе
        // можно встать в колонну или мусор и спрятаться за ними.
        RoomRect shrine = _sim.Level.Rooms[room];
        foreach (NVector2 off in ShotOffsets())
        {
            NVector2 pos = shrine.CenterPx + off;
            int tx = (int)(pos.X / Level.TileSize);
            int ty = (int)(pos.Y / Level.TileSize);
            if (tx < 1 || ty < 1 || tx >= _level.W - 1 || ty >= _level.H - 1) continue;
            if (_level.Solid(tx, ty)) continue;

            p.Pos = pos;
            break;
        }

        Console.WriteLine($"[gd] игрок поставлен в зал кристалла без маяка (комната {room})");
    }

    /// <summary>
    /// Подвести игрока к испытанию по флагу --near-trial.
    ///
    /// Только для снимка: волна элит поднимается по входу в комнату, а
    /// путь от спавна до испытания идёт через весь этаж - в
    /// автоматическом прогоне игрок туда не доходит. Позиция берётся
    /// со смещением от центра, чтобы волна не встала поверх игрока.
    /// </summary>
    private void MovePlayerNearTrialForShot()
    {
        if (!_nearTrial) return;

        PlayerLogic p = _sim.Player;
        if (p is null) return;

        int room = -1;
        for (int i = 0; i < _sim.Level.Rooms.Count; i++)
        {
            if (_sim.Level.Rooms[i].Kind == RoomKind.Trial)
            {
                room = i;
                break;
            }
        }

        if (room < 0)
        {
            Console.WriteLine("[gd] испытания на этаже нет - флаг --near-trial пропущен");
            return;
        }

        RoomRect trial = _sim.Level.Rooms[room];
        foreach (NVector2 off in ShotOffsets())
        {
            NVector2 pos = trial.CenterPx + off;
            int tx = (int)(pos.X / Level.TileSize);
            int ty = (int)(pos.Y / Level.TileSize);
            if (tx < 1 || ty < 1 || tx >= _level.W - 1 || ty >= _level.H - 1) continue;
            if (_level.Solid(tx, ty)) continue;

            p.Pos = pos;
            break;
        }

        Console.WriteLine($"[gd] игрок поставлен к испытанию (комната {room})");
    }

    /// <summary>Смещения от центра комнаты для снимочных телепортов.</summary>
    private static NVector2[] ShotOffsets() => new NVector2[]
    {
        new(0f, 44f), new(44f, 0f), new(-44f, 0f), new(0f, -44f), new(0f, 0f),
    };

    /// <summary>
    /// Подвести игрока к выходу и/или открыть портал по флагам
    /// --near-exit и --exit-open.
    ///
    /// Только для снимка. Выход живёт в дальней комнате: без флага
    /// снимок портала делался бы там, где игрок только что вошёл на
    /// этаж, и про портал было бы видно ровно ничего. Флаг --exit-open
    /// открывает путь напрямую - иначе для одного снимка пришлось бы
    /// вычищать весь этаж.
    /// </summary>
    private void StageExitForShot()
    {
        if (!_nearExit && !_exitOpen) return;

        if (_exitOpen)
        {
            _sim.Level.ExitOpen = true;
            Console.WriteLine("[gd] портал открыт для снимка");
        }

        if (!_nearExit) return;

        PlayerLogic p = _sim.Player;
        if (p is null) return;

        NVector2 exit = _sim.Level.ExitPos;

        // Ближе 15 пикселей ставиться нельзя: на этом расстоянии
        // CheckLevelState считает, что игрок вошёл в портал, и уводит
        // на следующий этаж - до снимка кадра он бы не дожил.
        NVector2[] tries =
        {
            new(0f, 44f), new(44f, 0f), new(-44f, 0f), new(0f, -44f),
        };

        foreach (NVector2 off in tries)
        {
            NVector2 pos = exit + off;
            int tx = (int)(pos.X / Level.TileSize);
            int ty = (int)(pos.Y / Level.TileSize);

            if (tx < 1 || ty < 1 || tx >= _level.W - 1 || ty >= _level.H - 1) continue;
            if (_level.Solid(tx, ty)) continue;

            p.Pos = pos;
            break;
        }

        _sim.Camera.SnapTo(p.Pos, new Vector2(ViewW, ViewH),
            _level.PixelSize, Level.BorderPixels);

        Console.WriteLine($"[gd] игрок поставлен к выходу ({p.Pos.X:F0}, {p.Pos.Y:F0})");
    }

    /// <summary>
    /// Диагностика света: поставить игрока вплотную к стене.
 ///
 /// Именно этот случай давал самый жёсткий клин тени: факел вровень
    /// со стеной, и половина круга закрывается. Ставить по клеткам
    /// нечего - нужно вплотную, поэтому ищем полупроходимую клетку.
  /// </summary>
    private void MovePlayerNearWallForShot()
    {
        if (!_nearWall) return;

        PlayerLogic p = _sim.Player;
        if (p is null) return;

        int ts = Level.TileSize;

        for (int ty = 2; ty < _level.H - 2; ty++)
        {
            for (int tx = 2; tx < _level.W - 2; tx++)
            {
                if (_level.TileAt(tx, ty) != Tile.Floor) continue;
  if (!_level.Solid(tx - 1, ty)) continue;

// Клетка должна быть окружена полом, иначе это не комната,
    // а щель, и снимок ничего не покажет.
     if (_level.Solid(tx + 1, ty)) continue;
   if (_level.Solid(tx, ty - 1)) continue;
    if (_level.Solid(tx, ty + 1)) continue;

   // И нужен простор по другую сторону стены: именно тогда клин
         // тени уходит через полкомнаты, как его и видели.
    bool open = true;
      for (int k = 1; k <= 7 && open; k++)
      {
       if (_level.Solid(tx + k, ty)) open = false;
   }
       if (!open) continue;

p.Pos = new NVector2((tx + 0.5f) * ts, (ty + 0.5f) * ts);
  Console.WriteLine($"[gd] игрок поставлен к стене ({tx},{ty})");
return;
        }
   }
      }

    /// <summary>
    /// Диагностика света: поставить игрока в проход шириной в клетку.
    ///
    /// Там стены по бокам стоят вплотную к источнику, и видно, чем
    /// становится свет: полосой вдоль прохода или кляксой у игрока.
    /// Проходы шириной в клетку есть уже на первой глубине.
    /// </summary>
    private void MovePlayerIntoNarrowPassForShot()
    {
        if (!_inNarrowPass) return;

        PlayerLogic p = _sim.Player;
        if (p is null) return;

        int ts = Level.TileSize;

        for (int ty = 1; ty < _level.H - 1; ty++)
        {
  for (int tx = 1; tx < _level.W - 1; tx++)
       {
      if (_level.Solid(tx, ty)) continue;

         bool h = _level.Solid(tx - 1, ty) && _level.Solid(tx + 1, ty);
   bool v = _level.Solid(tx, ty - 1) && _level.Solid(tx, ty + 1);
            if (!h && !v) continue;

       // Проход должен куда-то вести, иначе это щель в стене.
           int stepX = h ? 1 : 0;
        int stepY = h ? 0 : 1;
       int openX = stepX != 0 && !_level.Solid(tx + 2 * stepX, ty) ? 1 : 0;
    int openY = stepY != 0 && !_level.Solid(tx, ty + 2 * stepY) ? 1 : 0;
            if (openX == 0 && openY == 0) continue;

      p.Pos = new NVector2((tx + 0.5f) * ts, (ty + 0.5f) * ts);
    Console.WriteLine($"[gd] игрок поставлен в узкий проход ({tx},{ty})");
            return;
            }
        }
    }

    /// <summary>
    /// Подготовить врагов для снимка: подранить и подвинуть к игроку.
 ///
    /// Полоски здоровья и тени видны только у раненого врага рядом
    /// с игроком. В обычном снимке их не бывает: враги спавнятся по
    /// комнатам, а автобой успевает их убить раньше, чем кадр снят.
    /// Без этого флага подключение полосок нечем проверить глазами.
    /// </summary>
    private void StageEnemiesForShot()
    {
        if (!_shotEnemies) return;

     NVector2 here = _sim.Player.Pos;
        int damaged = 0;

   for (int i = 0; i < _sim.Enemies.Count; i++)
        {
        EnemyLogic e = _sim.Enemies[i];

  // Каждому врагу своя доля здоровья, чтобы на кадре были видны все
            // три состояния полоски: зелёная, жёлтая и красная.
      e.Hp = e.MaxHp * (0.15f + 0.3f * (i % 3));

            // Спавн сброшен: иначе виден только кольцо появления, а
   // сам враг ещё полупрозрачный.
e.SpawnTimer = 0f;

    // Первые шесть - в свет игрока, остальные - рядом с ними.
      e.Pos = i < 6
          ? here + new NVector2((i - 3) * 22f, 26f)
 : here + new NVector2((i - 6) * 26f, -20f);

  damaged++;
  }

        _sim.Camera.SnapTo(_sim.Player.Pos, new Vector2(ViewW, ViewH),
  _level.PixelSize, Level.BorderPixels);

        Console.WriteLine($"[gd] враги для снимка: ранено {damaged}");
    }

    /// <summary>Зажечь маяки по флагу --light-beacons.
    ///
    /// Маяк зажигается зарядкой, а в автоматическом снимке стоять у него
    /// некому. Без этого флага свет маяка нечем проверить: он всегда
    /// не зажжён, и узел света маяка ни разу не включается.
    /// </summary>
    private void IgniteBeaconsForShot()
    {
        MovePlayerNearBeaconForShot();
    MovePlayerNearWallForShot();
        MovePlayerIntoNarrowPassForShot();
        MovePlayerNearShrineForShot();
        MovePlayerNearTrialForShot();
        DumpAnimationFrames();

        if (!_lightBeacons) return;

        foreach (Crystal c in _sim.Crystals)
        {
c.Activated = true;
     c.Charge = Crystal.ChargeSeconds;
        }

        Console.WriteLine($"[gd] маяки зажжены для снимка: {_sim.Crystals.Count}");
    }

    private bool _reviewMetrics;
    private bool _reviewCombat;
    private int _reviewWarmupFrames;
    private readonly List<double> _reviewFrameTimes = new();

    private void TrackReviewFrame(double delta)
    {
        if (!_reviewMetrics || ++_reviewWarmupFrames <= 60 || _reviewFrameTimes.Count >= 10000) return;
        _reviewFrameTimes.Add(delta * 1000.0);
    }

    private void ReportReviewMetrics()
    {
        if (!_reviewMetrics || _reviewFrameTimes.Count == 0) return;
        double[] frames = _reviewFrameTimes.Order().ToArray();
        double mean = frames.Average();
        double p95 = frames[(int)((frames.Length - 1) * 0.95)];
        Console.WriteLine(FormattableString.Invariant(
            $"[review-metrics] frames={frames.Length} mean_ms={mean:F2} p95_ms={p95:F2} avg_fps={1000.0 / Math.Max(0.001, mean):F1} enemies={_sim.Enemies.Count} particles={_sim.Effects.Particles.Count}"));
    }
}
