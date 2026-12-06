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

// Menus: отдельная обязанность корневого узла.

public partial class World : Node2D
{

    // --- Меню, пауза и финал.

    /// <summary>
    /// Записать результат забега в рекорды, один раз.
    ///
    /// Срабатывает и на финале, и при выходе в меню посреди забега -
/// так считаются и слитые попытки, а не только доигранные.
 /// Флаг снимается после записи, потому что проверка идёт каждый кадр
    /// и без него счётчик забегов рос бы на число кадров.
  /// </summary>
    private bool _runRecorded;

    private void RecordRunOnce()
    {
        if (_runRecorded) return;
    if (_sim.State != GameState.Victory && _sim.State != GameState.GameOver) return;

        _runRecorded = true;

        _settings.RecordRun(_sim.Player.Class, _sim.Depth, _sim.Score, _sim.Kills);
  _settings.Save();

        Console.WriteLine($"[gd] забег записан: класс={CharacterClasses.Name(_sim.Player.Class)} " +
            $"глубина={_sim.Depth} очки={_sim.Score} убийства={_sim.Kills}");
    }

    /// <summary>
 /// Начать забег: либо в мир, либо в главное меню.
    ///
    /// Меню показывается при старте, если класс не задан флагом:
/// иначе нельзя было бы выбрать класс без перезапуска, а это
 /// неудобно.
 /// </summary>
    private void StartRun()
    {
        if (_startInMenu) ShowMainMenu();
        else ResumeRun();
    }

/// <summary>
    /// Спросить подтверждение выхода в главное меню.
    ///
    /// Из паузы подтверждение обязательно: там «В МЕНЮ» стоит рядом
    /// с «ПРОДОЛЖИТЬ», и одно нажатие вверх с Enter сбрасывало
    /// забег целиком. Из финального экрана не спрашиваем - там забег
    /// уже закончился и терять нечего.
    /// </summary>
    private void AskExitToMenu()
  {
  if (!_sim.RunInProgress)
    {
      ShowMainMenu();
       return;
        }

  _menu.InputBlocked = true;

        _confirm.Open(
    () =>
    {
   _menu.InputBlocked = false;
  ShowMainMenu();
   },
() => _menu.InputBlocked = false);
    }

    /// <summary>
    /// Показать главное меню.
    ///
    /// Симуляция остаётся в памяти, но мир стоит. Пересоздавать сцену
    /// не нужно: при старте забега состояние и так сбрасывается через
    /// <see cref="ResumeRun"/>.
    /// </summary>
    private void ShowMainMenu()
    {
        _paused = true;
        _end.Close();

        _audio.PlayMusic(0);

        // Пункты те же, что и в старой версии, в том же порядке.
        // Дуэль оставлена выключенной: сетевой режим ещё не перенесён,
        // и пункт, который ничего не делает, хуже отсутствующего.
        List<MenuItem> items = new()
        {
            new MenuItem("НАЧАТЬ ЗАБЕГ", StartFromMenu),
            new MenuItem("ДУЭЛЬ", () => { }, enabled: false),
            new MenuItem("НАСТРОЙКИ", () => ShowSettings(false)),
            new MenuItem("ВЫХОД", RequestQuit),
        };

    _menu.ShownClass = _settings.Class;
        _menu.Open(MenuScreen.Mode.Main, "AETHER SEQUENCE",
        "ЭФИРНЫЙ ЗАБЕГ " + CharacterClasses.Name(_settings.Class).ToUpperInvariant(), items);
    }

    /// <summary>
    /// Экран настроек из главного меню.
    ///
    /// Отдельный экран, а не часть главного: пунктов много, и на
    /// главном они отжимали бы сами пункты меню. Настройки те же, что
    /// были в списке до этого - просто вынесены на свой экран.
    /// </summary>
private void ShowSettings(bool fromPause = false)
    {
        _settingsMenu = !fromPause;
        _settingsFromPause = fromPause;

        List<MenuItem> items = new()
        {
   new MenuItem("ГРОМКОСТЬ ЗВУКОВ", _settings.SfxVolume, v =>
            {
         _settings.SfxVolume = v;
         _settings.Save();
      ApplySettings();
   }),
    new MenuItem("ГРОМКОСТЬ МУЗЫКИ", _settings.MusicVolume, v =>
   {
    _settings.MusicVolume = v;
      _settings.Save();
           ApplySettings();
    _audio.PlayMusic(0);
            }),
       new MenuItem("ЗВУК ИНТЕРФЕЙСА", new[] { "ВКЛ", "ВЫКЛ" },
        _settings.UiSound ? 0 : 1, i =>
    {
       _settings.UiSound = i == 0;
            _settings.Save();
      ApplySettings();
          }),
new MenuItem("ТРЯСКА ЭКРАНА", new[] { "ВКЛ", "ВЫКЛ" },
     _settings.ScreenShake ? 0 : 1, i =>
       {
        _settings.ScreenShake = i == 0;
        _settings.Save();
     ApplySettings();
 }),
   new MenuItem("ПОВТОР ЗАКЛИНАНИЯ", new[] { "ВКЛ", "ВЫКЛ" },
      _settings.QuickCast ? 0 : 1, i =>
     {
    _settings.QuickCast = i == 0;
      _settings.Save();
        ApplySettings();
    }),
   new MenuItem("МИНИКАРТА", new[] { "ВКЛ", "ВЫКЛ" },
      _settings.Minimap ? 0 : 1, i =>
      {
      _settings.Minimap = i == 0;
     _settings.Save();
        ApplySettings();
   }),
     new MenuItem("МЕТКА ЦЕЛИ", new[] { "ВКЛ", "ВЫКЛ" },
    _settings.TargetLock ? 0 : 1, i =>
      {
   _settings.TargetLock = i == 0;
        _settings.Save();
          ApplySettings();
        }),
        new MenuItem("СВОЙ ПРИЦЕЛ", new[] { "ВЫКЛ", "ВКЛ" },
        _settings.OwnCrosshair ? 1 : 0, i =>
         {
     _settings.OwnCrosshair = i == 1;
 _settings.Save();
      ApplySettings();
        }),
      new MenuItem("КОЛЧАН СТРЕЛКА", OpenQuiver),
      new MenuItem("КЛАВИШИ", OpenKeyBinds),
            new MenuItem("ПРИЦЕЛ", new[] { "ТОЛЬКО МЫШЬ", "МЯГКИЙ ЗАХВАТ" },
  _settings.AimMode, i =>
       {
       _settings.AimMode = i;
        _settings.Save();
          ApplySettings();
      }),
        new MenuItem("РАДИУС ЗАХВАТА", _settings.AutoAimDegrees, 0f, 45f, 1f, v =>
    {
      _settings.AutoAimDegrees = (int)MathF.Round(v);
            _settings.Save();
        ApplySettings();
            }, v => $"{MathF.Round(v)}°"),
        new MenuItem("МАСШТАБ ИНТЕРФЕЙСА", _settings.UiScale, 0.8f, 1.4f, 0.05f, v =>
        {
       _settings.UiScale = MathF.Round(v * 20f) / 20f;
            _settings.Save();
  ApplySettings();
   }, v => $"{MathF.Round(v * 100f)}%"),
         new MenuItem("ПОКАЗЫВАТЬ FPS", new[] { "ВЫКЛ", "ВКЛ" },
     _settings.ShowFps ? 1 : 0, i =>
      {
        _settings.ShowFps = i == 1;
  _settings.Save();
        ApplySettings();
        }),
            new MenuItem("ПРЯТАТЬ КУРСОР", new[] { "ВЫКЛ", "ВКЛ" },
        _settings.LockCursor ? 1 : 0, i =>
     {
 _settings.LockCursor = i == 1;
    _settings.Save();
    ApplySettings();
      }),
            new MenuItem("АВТО-СТРЕЛЬБА", new[] { "ВЫКЛ", "ВКЛ" },
    _settings.AutoFire ? 1 : 0, i =>
       {
        _settings.AutoFire = i == 1;
   _settings.Save();
  ApplySettings();
      }),
        new MenuItem("ИНТЕРВАЛ АВТО-ВЫСТРЕЛА", _settings.AutoFireInterval, 5f, 200f, 5f, v =>
     {
        _settings.AutoFireInterval = (int)MathF.Round(v);
    _settings.Save();
            ApplySettings();
   }, v => $"{MathF.Round(v)} МС"),
            new MenuItem("КАЧЕСТВО ГРАФИКИ", new[] { "НИЗКОЕ", "СРЕДНЕЕ", "ВЫСОКОЕ" },
   _settings.GraphicsQuality, i =>
            {
         _settings.GraphicsQuality = i;
       _settings.Save();
   ApplySettings();
            }),
            new MenuItem("ПЫЛЬ В ВОЗДУХЕ", new[] { "ВЫКЛ", "ВКЛ" },
       _settings.Dust ? 1 : 0, i =>
    {
       _settings.Dust = i == 1;
            _settings.Save();
        ApplySettings();
        }),
            new MenuItem("МАСШТАБ ОКНА", new[] { "ЦЕЛЫЙ", "ПО ОКНУ" },
     _settings.ScaleMode, i =>
    {
     _settings.ScaleMode = i;
   _settings.Save();
            ApplySettings();
            }),
            new MenuItem("ИНТЕРФЕЙС В ОКНЕ", new[] { "ВЫКЛ", "ВКЛ" },
      _settings.NativeUi ? 1 : 0, i =>
            {
   _settings.NativeUi = i == 1;
            _settings.Save();
         ApplySettings();
            }),
 new MenuItem("НАЗАД", () => BackFromSettings(fromPause)),
     };

        _menu.Open(MenuScreen.Mode.Settings, "НАСТРОЙКИ",
            fromPause ? "ИЗ ПАУЗЫ" : "ГРОМКОСТЬ, ЗВУК И ТРЯСКА", items);
    }

    /// <summary>
    /// Куда возвращаться из настроек.
    ///
    /// Раньше пункт «НАЗАД» вёл в главное меню всегда, и настройки,
 /// открытые из паузы посреди забега, выкидывали в главный экран.
    /// Теперь возвращает туда, откуда открыли.
 /// </summary>
    private void BackFromSettings(bool fromPause)
    {
        _settingsMenu = false;
   if (!fromPause)
     {
 ShowMainMenu();
       return;
  }

        _paused = false;
        TogglePause();
    }

    /// <summary>Экран настроек открыт поверх главного меню.</summary>
    private bool _settingsMenu;
    private bool _settingsFromPause;

/// <summary>
/// Открыть экран переназначения клавиш.
/// </summary>
private void OpenKeyBinds() => OpenOverlay(onClose => _keys.Open(onClose));

    private void OpenQuiver()
    {
        if (_sim.Player.Class == PlayerClass.Archer)
            OpenOverlay(onClose => _quiver.Open(onClose));
    }

    private void OpenOverlay(Action<Action> open)
    {
        bool wasPaused = _paused;
        _paused = true;
        _menu.InputBlocked = true;
        open(() =>
        {
            _menu.InputBlocked = false;
            _paused = wasPaused;
        });
    }

/// <summary>Класс из меню применён к уже построенному игроку.</summary>
private void ApplyClassToPlayer(PlayerClass cls)
    {
        _playerClass = cls;
        _sim.Player.Class = cls;
        _sim.Player.ApplyClass();
ApplySavedQuiver();

  // Смена класса в меню меняет и видимость: слой стен нужен только
        // Самураю, а маяки у него не зажигаются вовсе.
   ApplyWallVeil();
        RebuildCrystalsForClass();
    }

    /// <summary>
    /// Пересобрать маяки под текущий класс.
    ///
    /// Маяки зажигаются вместе с уровнем, а смена класса в меню
    /// происходит после: переход в Самурая оставлял бы кристаллы от
    /// прежнего класса, и зажжённый маяк дал ему свет, которого у
  /// него быть не должно.
    /// </summary>
    private void RebuildCrystalsForClass()
    {
        if (_sim.Level.Rooms.Count == 0 || _sim.Level.IsBoss) return;

   _sim.Crystals.Clear();
        if (_playerClass == PlayerClass.Samurai) return;

   _sim.SpawnCrystalsForRoomLayout();
    }

/// <summary>Пункт «начать забег» из главного меню.</summary>
    private void StartFromMenu()
    {
        _settings.Save();

        // Забег всегда начинается заново. Раньше здесь стоял
 // ResumeRun, который просто закрывал меню, и после выхода
        // в главное меню посреди боя игра продолжалась ровно с
        // того места, где игрок остановился: та же глубина, те же
        // враги, та же карта в руках.
if (!_sim.RunInProgress)
    {
    ResumeRun();
    return;
        }

_seed = NextSeed();
        Console.WriteLine($"[gd] новый забег, сид {_seed}");
        RestartRun();
    }

    /// <summary>
    /// Вернуться в игру из меню.
    ///
    /// Мир не перестраивается: забег начинается с того состояния,
 /// которое уже собрано, а новый уровень берётся по флагу глубины.
    /// </summary>
    private void ResumeRun()
    {
        _menu.Close();
   _end.Close();
  _paused = false;

   // Состав колчана переносится при каждом старте забега, а не только
     // при смене класса. Раньше он читался из файла только там, и на
   // обычном запуске выбор молча возвращался к трём первым
        // приёмам: игрок менял колчан, выходил, запускал - и получал
        // ПРОБОЙ, ЗАЛП и БЫСТРЫЙ обратно.
        ApplySavedQuiver();

        _audio.PlayMusic(_sim.Depth);
    }

    /// <summary>
    /// Пауза по ESC.
///
/// Отдельный экран, а не главное меню: в нём нужен пункт
    /// «продолжить», а в главном меню его нет и там другой набор.
 /// </summary>
    private void TogglePause()
  {
     if (_end.IsOpen) return;

        if (_paused)
   {
      if (_menu.IsOpen)
            {
        _paused = false;
         _menu.Close();
            _audio.PlayMusic(_sim.Depth);
            }
       return;
     }

_paused = true;

        // Меню паузы - это список действий, а не настройки звука.
 // Раньше здесь стояли два ползунка громкости, и на Escape
        // игрок попадал будто в экран настроек. Всё, что
    // настраивается, живёт на своём экране за пунктом НАСТРОЙКИ.
        List<MenuItem> items = new()
    {
       new MenuItem("ПРОДОЛЖИТЬ", () => { _paused = false; _menu.Close(); }),
  new MenuItem("НАСТРОЙКИ", () => ShowSettings(true)),
        };

        if (_sim.Player.Class == PlayerClass.Archer)
    {
   items.Add(new MenuItem("ЭФИРНЫЙ КОЛЧАН", OpenQuiver));
        }

        items.Add(new MenuItem("КЛАВИШИ", OpenKeyBinds));
        items.Add(new MenuItem("В МЕНЮ", AskExitToMenu));
        items.Add(new MenuItem("ВЫХОД", RequestQuit));

        _menu.Open(MenuScreen.Mode.Pause, "ПАУЗА",
            $"ГЛУБИНА {_sim.Depth}   УБИТО {_sim.Kills}   ОЧКИ {_sim.Score}", items);
    }

    /// <summary>
    /// Начать забег заново после финала.
 ///
    /// Сцена перезагружается целиком: это единственный способ
 /// гарантированно сбросить всё состояние симуляции, не перечисляя
    /// каждое поле. Дешевле, чем идти в меню и обратно.
    /// </summary>
    private void RestartRun()
    {
        // Сцена перезагружается целиком. Так надёжнее, чем сбрасывать
        // поля симуляции по списку: после финала в ней остались
        // счётчики, выбранные карты и мир прошлого забега, и забыть
        // хотя бы одно поле означает начать не с чистого листа.
   GetTree().ReloadCurrentScene();
    }
}
