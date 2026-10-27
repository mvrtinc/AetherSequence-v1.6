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

// Точечное включение, см. PlayerLogic: здесь null - это «узел ещё не собран»,
// и без проверки компилятора это легко принять за ошибку в порядке _Ready.
#nullable enable

namespace AetherSequence.Game;

/// <summary>
/// Корневой узел игры.
///
/// Первый кадр на Godot: коридор, игрок-стрелок с факелом, темнота и
/// тени от стен. Никакого боя, HUD и меню - проверяется только рендер,
/// потому что именно он был причиной переезда.
///
/// Векторы здесь намеренно двух типов: System.Numerics - это мир игры,
/// он же перенесён из старой версии, а Godot - это координаты узлов.
/// Смешивать их в одном выражении нельзя, поэтому конвертация
/// происходит в двух местах: чтение ввода и запись в узлы.
/// </summary>
public partial class World : Node2D
{
 /// <summary>Размер мира в пикселях. Выше 640x360, как и планировалось: 960x540.</summary>
    public const int ViewW = 960;

    public const int ViewH = 540;

    /// <summary>Зум камеры: мир 960x540 в окно 1920x1080 - ровно вдвое.</summary>
    private const float Zoom = 2f;

    private Level _level = default!;
    private PlayerActor _player = default!;
    private Camera2D _camera = default!;

    /// <summary>Текстура уровня. Пересоздаётся на каждой новой глубине.</summary>
    private Sprite2D? _map;

    /// <summary>Затемняющие фигуры стен. Пересоздаются вместе с текстурой.</summary>
    private Node2D? _occluders;

    /// <summary>
    /// Уровень, для которого сейчас собрана картинка.
    ///
    /// Симуляция при спуске строит новый уровень, а текстура и тени
    /// оставались от прежнего: игрок спускался на глубину, а ходил по
    /// старой пещере, и маяки стояли не там, где нарисовано. Сравнение
    /// ссылок ловит смену уровня без единого события в логике.
    /// </summary>
    private Level? _drawnLevel;

    /// <summary>Шаг мира: уровень, игрок, враги, снаряды, эффекты.</summary>
    private GameLogic _sim = default!;

    /// <summary>Отрисовка всего, что двигается и выглядит.</summary>
    private SimRenderer _renderer = default!;

    /// <summary>Здоровье, мана, руны, глубина, мини-карта.</summary>
    private Hud _hud = default!;

    /// <summary>Всё освещение: ореол игрока, маяки, следы.</summary>
    private LightRig _light = default!;

    /// <summary>Экран выбора карты при повышении уровня.</summary>
    private CardScreen _cards = default!;

    /// <summary>Экран финала забега.</summary>
    private EndScreen _end = default!;

    /// <summary>Диалог подтверждения выхода из забега.</summary>
    private ConfirmScreen _confirm = default!;

    /// <summary>Меню и пауза: один узел на оба экрана.</summary>
    private MenuScreen _menu = default!;

    /// <summary>Экран экипировки колчана.</summary>
    private QuiverScreen _quiver = default!;

    /// <summary>Экран переназначения клавиш.</summary>
    private KeyBindScreen _keys = default!;

/// <summary>Настройки игрока, переживают перезапуск.</summary>
    private SettingsStore _settings = default!;

    /// <summary>
    /// Начинать ли с главного меню.
    ///
    /// По умолчанию - да: класс выбирается в меню, а не флагом.
 /// Снимку кадра меню мешает, поэтому при --shot запуск идёт сразу
    /// в бой.
    /// </summary>
    private bool _startInMenu = true;

    /// <summary>
/// Пауза.
    ///
/// Отдельный флаг, а не <c>GameState.Paused</c>: у логики есть своё
    /// состояние, и меню не должно его занимать. Иначе симуляция
    /// решила бы, что забег идёт, а мир стоял.
    /// </summary>
    private bool _paused;

    /// <summary>
    /// Класс персонажа. Пока всегда стрелок: меню выбора классов портится
    /// позже. Само перемещение от класса почти не зависит - числа приходят
    /// из PlayerLogic.ApplyClass, и разница только в перезарядке рывка.
    /// </summary>
    private PlayerClass _playerClass = PlayerClass.Archer;

    /// <summary>Кадров до снимка, если задан флаг --shot.</summary>
    private int _shotFrames;

    /// <summary>Куда положить снимок кадра.</summary>
    private string _shotPath = "user://shot.png";

public override void _Ready()
    {
     // Флаги разбираются первыми: раньше они читались в конце _Ready,
        // и --no-dark успевал не подействовать, потому что темнота к тому
        // моменту уже была собрана.
    ParseShotArgs();

        _settings = SettingsStore.Load();

  BuildSimulation();
     BuildLevel();
IgniteBeaconsForShot();
        StageEnemiesForShot();
        StageCastForShot();
        BuildPlayer();
   BuildCamera();
  BuildVignette();
        BuildDust();

        // Диагностика запуска. В GDI+ версии кадр рисовался в bitmap и
        // падал бы молча, поэтому здесь печатаем, что мир и текстуры
        // действительно собрались.
        bool mapOk = GetNode<Sprite2D>("Map").Texture is not null;
        bool torchOk = _light is not null;
        int occluders = GetNode<Node2D>("Occluders").GetChildCount();

Console.WriteLine($"[gd] мир {_level.W}x{_level.H} тайлов, " +
      $"текстура уровня {(mapOk ? "есть" : "НЕТ")}, " +
 $"спрайт стрелка {Sprites.ArcherBody.Width}x{Sprites.ArcherBody.Height}, " +
            $"текстура света {(torchOk ? "есть" : "НЕТ")}, " +
$"occluder'ов {occluders}");

        // Какие именно файлы подхватились. Печатается здесь, а не в
        // симуляции: к этому моменту запрошены и враги, и игрок, и
        // маяки, иначе строка показывала бы не всё.
        Console.WriteLine(Assets.Summary());

        ApplySettings();
        ApplySavedBindings();
        StartRun();

        // Снимки экранов: состояние выставляется принудительно, потому
        // что дождаться паузы или смерти в снимке нельзя - ввода нет.
        // Снимки экранов: меню, пауза, финал, настройки.
        _menu.SelfTest = _testInput;
        if (_testKeyReset) RunKeyResetSelfTest();
        if (_shotKeys) _keys.Open(() => { });
        if (_shotQuiver)
        {
            _sim.Player.Class = PlayerClass.Archer;
            _sim.Player.ApplyClass();
            ApplySavedQuiver();
            _quiver.Open(() => { });
        }
          if (_shotSettings) _menu.Force(2);
        if (_shotPause) TogglePause();

   // Снимок диалога подтверждения. Без отдельного флага он
    // недостижим: он открывается только по пункту меню, а ввод
        // в снимке невозможен.
        if (_shotConfirm) AskExitToMenu();
if (_shotEnd)
        {
   _sim.Kills = 37;
     _sim.Score = 12480;
      _sim.Depth = 9;
            _sim.Elapsed = 412.5f;
  _sim.Player.Level = 6;
            _sim.Player.HitStreak = 11;

     // Победа и поражение рисуются по-разному, поэтому по умолчанию
    // здесь смерть, а победа снимается флагом --shot-win.
   _sim.State = _shotWin ? GameState.Victory : GameState.GameOver;

      if (_shotWin) _sim.Depth = GameLogic.FinalDepth;
        }
    }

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
            NVector2 at = here + new NVector2((i - 4) * 34f, -30f + (i % 2) * 46f);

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
    /// Перенести настройки в звук и камеру.
    ///
    /// Вызывается и при старте, и после каждой правки в меню: иначе
    /// ползунок громкости двигал бы картинку, а звук оставался бы
    /// прежним.
    /// </summary>
    private void ApplySettings()
    {
        if (_audio is not null)
     {
   _audio.SetSfxVolume(_settings.SfxVolume);
            _audio.SetMusicVolume(_settings.MusicVolume);
   }

   ShakeEnabled = _settings.ScreenShake;

        // Режим прицела и мягкий захват живут в логике, а настройка -
  // в Godot-слое: связать их можно только здесь.
if (_sim is not null)
    {
        _sim.Aim = _settings.AimMode == 1 ? AimMode.MouseSoftLock : AimMode.Mouse;
        _sim.AutoAimDegrees = _settings.AutoAimDegrees;

  // Авто-стрельба и её интервал живут в логике стрелка, а настройка -
        // в Godot-слое.
        _sim.Player.AutoFireEnabled = _settings.AutoFire;
      _sim.Player.AutoFireInterval = _settings.AutoFireInterval / 100f;
    }

        // Интерфейс масштабируется и показывает FPS по тем же настройкам.
        if (_hud is not null)
        {
   _hud.UiScale = _settings.UiScale;
     _hud.ShowFps = _settings.ShowFps;
      _hud.ShowMinimap = _settings.Minimap;
            _hud.ShowTargetLock = _settings.TargetLock;
            _hud.OwnCrosshair = _settings.OwnCrosshair;
    _hud.NativeUi = _settings.NativeUi;
   }

        // Темнота, тени и пыль зависят от качества графики.
        ApplyGraphics();

     // Целое масштабирование окна: пиксель остаётся квадратным.
        // Применяется к окну, а не к настройкам проекта, потому что
        // настройка меняется на лету из меню.
        GetWindow().ContentScaleStretch = _settings.ScaleMode == 0
      ? Window.ContentScaleStretchEnum.Integer
            : Window.ContentScaleStretchEnum.Fractional;

        // Курсор прячется по требованию и возвращается при выходе из
        // игры: иначе его некуда будет вернуть. Свой прицел тоже
        // требует спрятать системный, иначе на экране будут сразу два.
        bool hideCursor = _settings.LockCursor || _settings.OwnCrosshair;
  Input.MouseMode = hideCursor ? Input.MouseModeEnum.Hidden : Input.MouseModeEnum.Visible;

        Console.WriteLine($"[gd] настройки: класс={CharacterClasses.Name(_settings.Class)} " +
            $"звук={_settings.SfxVolume:F2} музыка={_settings.MusicVolume:F2} " +
      $"прицел={_settings.AimMode} захват={_settings.AutoAimDegrees}° " +
 $"автострельба={( _settings.AutoFire ? $"{_settings.AutoFireInterval}мс" : "выкл")} " +
            $"ui={_settings.UiScale:F2} fps={_settings.ShowFps} курсор={_settings.LockCursor} " +
 $"колчан={string.Join(',', _settings.Quiver)} привязок={_settings.Bindings.Count}");
    }

    /// <summary>
 /// Тряска отключается не в камере, а в логике.
///
/// У <c>Camera</c> нет выключателя: настройка повесина на флаг, и
    /// <c>Camera.Add</c> просто не зовётся. Иначе пришлось бы хранить
  /// состояние в двух местах сразу.
    /// </summary>
    public bool ShakeEnabled = true;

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
            new MenuItem("НАСТРОЙКИ", () => ShowSettings(true)),
            new MenuItem("ВЫХОД", () => GetTree().Quit()),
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

        TogglePause();
    }

    /// <summary>Экран настроек открыт поверх главного меню.</summary>
    private bool _settingsMenu;

/// <summary>
/// Открыть экран переназначения клавиш.
/// </summary>
private void OpenKeyBinds()
    {
    _paused = true;
        _keys.Open(() =>
        {
    _paused = false;
   _audio.PlayMusic(_sim.Depth);
        });
    }

    /// <summary>
/// Применить сохранённые клавиши при старте.
///
/// Читается после того, как InputMap уже загружен из файла настроек.
/// Иначе переназначения переживали бы только текущий запуск.
/// </summary>
    private void ApplySavedBindings()
    {
foreach (KeyValuePair<string, string> kv in _settings.Bindings)
   {
      if (string.IsNullOrEmpty(kv.Value)) continue;
         if (!InputMap.HasAction(kv.Key)) continue;

        // Прочерк значит «у этого действия нет клавиш, оставь как
        // есть». Так помечается, например, сброс рун: он работает
        // только по правой кнопке.
      if (kv.Value.Trim() == "-") continue;

      // Коды записаны числами, а не именами: имена клавиш в Godot
   // менялись между версиями, а код остаётся тем же.
      string[] parts = kv.Value.Split(',');
      List<InputEvent> events = new();

      foreach (string part in parts)
      {
     if (!int.TryParse(part.Trim(), out int code)) continue;

// Мышь и клавиатуру приходится различать: у рывка есть и ПКМ,
        // и клавиши. Раньше сохранялись только клавиши, и при перезапуске
        // ApplySavedBindings стирал события целиком и добавлял
        // обратно одни клавиши - правая кнопка исчезала, а рывок
        // переставал работать по мыши без единого сообщения.
   //
   // Смещение 1000 выбран не просто так: коды стрелок в Godot
        // начинаются с 4194304, и при разборе порог обязан быть
   // выше них. Иначе файл, записанный старой версией экрана
  // клавиш, читался как «всё это мышь».
        if (code >= MouseCodeBase)
        {
            events.Add(new InputEventMouseButton
   {
  ButtonIndex = (MouseButton)(code - MouseCodeBase),
       });
     }
        else
        {
      events.Add(new InputEventKey
   {
                PhysicalKeycode = (Key)code,
       });
   }
        }

if (events.Count == 0) continue;

    InputMap.ActionEraseEvents(kv.Key);
        foreach (InputEvent ev in events) InputMap.ActionAddEvent(kv.Key, ev);

        Console.WriteLine($"[gd] привязка {kv.Key} -> {DescribeAll(events)}");
        }
    }

    /// <summary>Человеческое описание привязки для отладочной строки.</summary>
    private static string DescribeAll(List<InputEvent> events)
        => string.Join('+', events.Select(Describe));

    /// <summary>Одно событие привязки словами: «клавиша 32» или «мышь 2».</summary>
    private static string Describe(InputEvent ev)
        => ev is InputEventMouseButton m
  ? $"мышь{(int)m.ButtonIndex}"
            : $"клавиша{((int)((InputEventKey)ev).PhysicalKeycode)}";

    /// <summary>
    /// С какого кода в файле настроек начинается запись мышиной кнопки.
    ///
    /// Коды клавиш Godot занимают диапазон 0-65535, а коды мышиных
 /// кнопок маленькие и накладывались бы на них (1 - это и Escape в
 /// другой системе, и левая кнопка). Поэтому мышь пишется со
 /// смещением, и по первой цифре видно, что это кнопка.
    /// </summary>
    private const int MouseCodeBase = 4194000;

    /// <summary>
/// Открыть экран колчана.
 ///
 /// Пункт есть только у стрелка: магу колчан не нужен, и лишний
    /// пункт в меню только путает.
    /// </summary>
    private void OpenQuiver()
    {
        if (_sim.Player.Class != PlayerClass.Archer) return;

        _paused = true;
        _quiver.Open(() =>
        {
     _paused = false;
      _audio.PlayMusic(_sim.Depth);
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

    /// <summary>
    /// Перенести состав колчана из настроек в игрока.
    ///
    /// Номера проверяются здесь, а не при чтении файла: список приёмов
    /// живёт в игровой логике, а настройки - в слое Godot, и он её не
    /// видит. Битый номер в файле приводил бы к вылету на первом
    /// же выстреле.
    /// </summary>
    private void ApplySavedQuiver()
    {
    for (int i = 0; i < 3; i++)
      {
    int t = _settings.Quiver[i];
    if (t < 0 || t >= TechniqueSet.Count) t = 0;
    _sim.Player.Quiver[i] = t;
        }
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
   items.Add(new MenuItem("ЭФИРНЫЙ КОЛЧАН", () => { TogglePause(); OpenQuiver(); }));
        }

        items.Add(new MenuItem("КЛАВИШИ", () => { TogglePause(); OpenKeyBinds(); }));
        items.Add(new MenuItem("В МЕНЮ", AskExitToMenu));
        items.Add(new MenuItem("ВЫХОД", () => GetTree().Quit()));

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

    /// <summary>
    /// Симуляция и её отрисовка.
    ///
    /// Порядок обязателен: сначала создаётся <see cref="GameLogic"/>, потому
    /// что уровень, игрок и рендерер читают его состояние. Раньше World сам
    /// держал уровень и игрока, и шага мира не было вовсе - кадр был
    /// статичной картинкой с одним ходящим телом.
    /// </summary>
    private void BuildSimulation()
    {
        // Сид без флага --seed берётся по времени, поэтому два запуска
        // без него дают разные пещеры. С флагом уровень повторяемый.
        uint seed = _seed != 0u ? _seed : Rng.FromTime().Seed;

        _sim = new GameLogic { ViewSize = new Vector2(ViewW, ViewH) };
        _sim.StartRun(seed);

        // Глубина задаётся после StartRun: он всегда начинает с первой.
        if (_depth > 1)
        {
            _sim.Depth = 1;
            for (int i = 1; i < _depth; i++) _sim.Descend();
        }

        _level = _sim.Level;

        _level = _sim.Level;

        // Буфер рун создаётся здесь, а не в StartRun: он нужен только
        // магу, и пока класс всегда стрелок.
        _sim.Player.Buffer ??= new SpellBuffer();

        _renderer = new SimRenderer { Name = "Sim", ZIndex = 10 };
        AddChild(_renderer);
        _renderer.Setup(_sim);

// Интерфейс живёт в отдельном слое поверх мира и не двигается вместе
        // с камерой - иначе полосы уезжали бы за край экрана.
        // Слой создаёт World, а не Hud: рисование есть только у Node2D,
        // а у CanvasLayer - нет.
        CanvasLayer hudLayer = new() { Name = "HudLayer", Layer = 10 };
        AddChild(hudLayer);

        _hud = new Hud { Name = "Hud" };
        hudLayer.AddChild(_hud);
  _hud.Setup(_sim);

      // Экран карт живёт выше HUD: пока карты выбираются, панель
        // состояния всё равно нужна - видно, что карта изменит.
_cards = new CardScreen { Name = "CardScreen", Layer = 20 };
        AddChild(_cards);
  _cards.Setup(_sim);

        // Экраны меню и финала. Слои выше карт: меню должно закрывать
  // и их, иначе поверх затемнения меню проглядывали бы карты.
   _end = new EndScreen { Name = "EndScreen", Layer = 30 };
        AddChild(_end);
      _end.Setup(_sim);
        _end.Bind(RestartRun, ShowMainMenu);

_menu = new MenuScreen { Name = "MenuScreen", Layer = 40 };
    AddChild(_menu);

      // Диалог подтверждения лежит выше всего: он открывается поверх
        // паузы и обязан перехватывать её ввод.
      _confirm = new ConfirmScreen { Name = "Confirm", Layer = 45 };
     AddChild(_confirm);

      // Экран колчана лежит ниже меню, но выше карт: открывается он
        // поверх паузы, а не вместо неё.
    _quiver = new QuiverScreen { Name = "QuiverScreen", Layer = 35 };
        AddChild(_quiver);
        _quiver.Setup(_sim.Player, _settings);

            _keys = new KeyBindScreen { Name = "KeyBindScreen", Layer = 36 };
            AddChild(_keys);
            _keys.Setup(_settings);

        // Класс меняется стрелками у карточки справа. Мир при этом
        // перестраивается сразу: игрок видит спрайт и управление
        // выбранного класса ещё до начала забега, а не после.
_menu.BindClassChange(cls =>
      {
       _settings.Class = cls;
     _settings.Save();
     ApplyClassToPlayer(cls);
        });

        // Рекорды нужны меню для отрисовки, но лежат в настройках.
        // Экран о файле настроек ничего не знает и получает числа
  // через чтение - иначе ему пришлось бы знать про путь к файлу.
        _menu.ReadRecords = (cls, what) => what switch
     {
     'r' => _settings.Runs(cls),
 'd' => _settings.BestDepth(cls),
      'k' => _settings.BestKills(cls),
            _ => _settings.BestScore(cls),
        };

   // Освещение собирается после всего: LightRig ставит темноту и
   // источники света, а также подключает пробу освещённости для
   // врагов. Проба здесь больше не нужна - она считается по тем же
        // узлам света, что видны на экране, иначе враги засыпали бы
        // на глазах у зажжённого маяка.
        _light = new LightRig { Name = "Light" };
        AddChild(_light);
        _light.Setup(_sim);

        // Темнота и тени ставятся здесь, а не ниже по коду: ими
        // управляет ещё и качество графики, и второй источник
        // истины перетирал бы настройку из меню.
        ApplyGraphics();

        // Тень у ореола игрока по умолчанию выключена: от маленького
        // источника в руке она шла через всю комнату и выглядела так,
        // будто объект отбрасывает тень в сторону маяка. Включается
// флагом --no-glow-shadow - посмотреть, чем отличается картинка.
  // Знак именно минус: тень ореола теперь включена по умолчанию,
        // и флаг, который её включает, был бы пустым.
   _light.SetGlowShadow(!_noGlowShadow);

     BuildAudio();
    }

    /// <summary>
    /// Звук: узел и подписки на события логики.
    ///
    /// Логика сама звуков не создаёт - она зовёт статические хуки из
    /// <c>AudioHooks</c>, а этот метод превращает их в вызовы узла.
    /// Разделение нужно потому, что тесты собираются без Godot: если бы
    /// логика держала <c>AudioStreamPlayer</c>, они бы не собрались.
 ///
    /// Подписки снимаются на выходе, иначе удалённый узел продолжал бы
 /// принимать вызовы и держать звуки живыми после выхода в меню.
    /// </summary>
    private void BuildAudio()
    {
     _audio = new AudioSystem { Name = "Audio" };
        AddChild(_audio);
        _audio.Setup();

        AudioHooks.Cast = e => _audio.Play(CastSfx(e));
        AudioHooks.Fusion = () => _audio.Play(Sfx.Fusion);
        AudioHooks.Explode = () => _audio.Play(Sfx.Spark);
        AudioHooks.PlayerHurt = () => _audio.Play(Sfx.PlayerHurt);
        AudioHooks.EnemyHurt = () => _audio.Play(Sfx.EnemyHurt);
    AudioHooks.EnemyDeath = () => _audio.Play(Sfx.EnemyDeath);
        AudioHooks.LevelUp = () => _audio.Play(Sfx.LevelUp);
  AudioHooks.CardPick = () => _audio.Play(Sfx.CardPick);
        AudioHooks.Pickup = k => _audio.Play(PickupSfx(k));
      AudioHooks.BeaconLight = () => _audio.Play(Sfx.BeaconLight);
AudioHooks.Dash = () => _audio.Play(Sfx.Dash);
        AudioHooks.BowDraw = () => _audio.Play(Sfx.BowDraw, 0.7f);
        AudioHooks.BowRelease = perfect => _audio.Play(perfect ? Sfx.BowPerfect : Sfx.BowRelease);
 AudioHooks.ArrowHit = () => _audio.Play(Sfx.ArrowHit, 0.8f);
        AudioHooks.Telegraph = () => _audio.Play(Sfx.Telegraph, 0.55f);
        AudioHooks.BossRoar = () => _audio.Play(Sfx.BossRoar);
        AudioHooks.BossPhase = () => _audio.Play(Sfx.BossPhase);
        AudioHooks.Portal = () => _audio.Play(Sfx.Portal);
        AudioHooks.Victory = () => _audio.Play(Sfx.Victory);
        AudioHooks.Death = () => _audio.Play(Sfx.Death);
        AudioHooks.Step = () => _audio.Step();
        AudioHooks.UiMove = () => _audio.Ui(Sfx.UiMove);
        AudioHooks.UiSelect = () => _audio.Ui(Sfx.UiSelect);
        AudioHooks.UiBack = () => _audio.Ui(Sfx.UiBack);
    }

    /// <summary>Звук заклинания по стихии.</summary>
    private static Sfx CastSfx(Element e) => e switch
    {
        Element.Fire => Sfx.CastFire,
Element.Wind => Sfx.CastWind,
        Element.Water => Sfx.CastWater,
        Element.Earth => Sfx.CastEarth,
Element.Dark => Sfx.CastDark,
        _ => Sfx.CastLight,
    };

    /// <summary>Звук подбора по типу предмета.</summary>
    private static Sfx PickupSfx(PickupKind k) => k switch
  {
        PickupKind.Mana => Sfx.PickupMana,
        PickupKind.Health => Sfx.PickupHealth,
        _ => Sfx.Pickup,
    };

/// <summary>
    /// Звуковой узел. Живёт дольше одного забега, поэтому настройки
    /// громкости переживают переходы между уровнями.
 /// </summary>
    private AudioSystem _audio = default!;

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
            if (arg == "--dump-frames") _dumpFrames = true;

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

    public override void _Process(double delta)
    {
        // Снимок кадра по флагу --shot: сцена доходит до устойчивого
        // состояния, отдаёт PNG и выходит. Так кадр проверяется без
        // скриншота чужого рабочего стола и без ручного "посмотри, как вышло".
        if (_shotFrames > 0 && --_shotFrames == 0)
        {
    SaveShot();
            GetTree().Quit();
            return;
        }

        // Узлы строятся в _Ready, и до их готовности _Process уже может
        // прийти. Раньше это давало NullReferenceException в первом же
        // кадре, если сборка мира упала: кадр показывал серую пустоту
     // и ошибку в логе, а не понятное «мир не собрался».
if (_player is null || _camera is null || _sim is null) return;

// Пауза и открытые экраны останавливают мир. Сама симуляция не
   // знает про паузу: это забота слоя узлов, и иначе логике пришлось бы
        // держать состояние, о котором она ничего не знает.
   //
  // Escape ловится здесь, а не через действие ui_cancel: встроенные
  // действия на этой машине срабатывали через раз. И важно именно
// однократное нажатие - при удержании клавиши мир то запускался,
   // то снова останавливался, и это выглядело как зависание.
// Проверка паузы изнутри: Escape подкладывается напрямую,
        // потому что окно игры часто не во фокусе и нажатие снаружи
        // доходит не туда.
        if (_testPause) RunPauseSelfTest();

        // Escape разбирается только здесь. В меню он тоже не ловится:
        // если бы ловился в обоих узлах, нажатие открывало бы паузу и
        // закрывало её же в том же кадре.
        if (IsEscapePressed())
        {
      // Из финала Escape выходит в меню, из паузы и настроек -
    // отменяет их. Из главного меню не выходит: там некуда.
    if (_end.IsOpen)
       {
  _end.Close();
   ShowMainMenu();
        }
   else if (_quiver.IsOpen)
            {
  _quiver.Close();
  }
   else if (_keys.IsOpen)
            {
  _keys.Close();
  }
   else if (_menu.IsOpen)
            {
  if (_paused || _settingsMenu)
     {
   AudioHooks.UiBack?.Invoke();
   _settingsMenu = false;
         _menu.Close();
    _paused = false;
     _audio.PlayMusic(_sim.Depth);
   }
            }
        else
            {
      TogglePause();
       }
        }

_end.Refresh();
        RecordRunOnce();

  // Диалог подтверждения не должен пережить паузу. Если игрок
        // ушёл с экрана не через диалог - например, финал наступил
        // прямо поверх него, - блокировка меню иначе осталась бы
        // висеть, и меню перестало бы принимать ввод навсегда.
        if (_confirm.IsOpen && !_menu.IsOpen)
        {
    _confirm.Close();
  _menu.InputBlocked = false;
        }

        if (!_paused && !_menu.IsOpen && !_end.IsOpen && !_quiver.IsOpen && !_keys.IsOpen)
        {
    StepSimulation((float)delta);
            SyncCamera();
        }

        // Спуск строит новый уровень в логике. Картинка и тени должны
    // поехать за ним сразу же, иначе игрок на глубине видит
        // пещеру предыдущей.
        EnsureLevelView();

// Пыль светится вокруг игрока, поэтому её круг ходит за ним.
     UpdateDust();

  // Силуэт героя поверх темноты. Без него слепой класс не видел бы
        // сам себя и играть в него было бы физически невозможно.
    SyncWallVeil();
    }

    private bool _escapeHeld;

    /// <summary>
    /// Escape нажат именно сейчас.
    ///
    /// Состояние прошлого кадра хранится в поле узла: иначе при
    /// удержании клавиши пауза включалась бы и выключалась каждый кадр,
    /// и игра выглядела бы зависшей.
    /// </summary>
private bool IsEscapePressed()
    {
 bool now = Input.IsKeyPressed(Key.Escape);
        bool before = _escapeHeld;
        _escapeHeld = now;
        return now && !before;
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
                GetTree().Quit();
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
    /// Один кадр игры.
    ///
    /// Здесь ввод, шаг симуляции и считывание результата. Слой узлов
    /// (PlayerActor) в это время не обновляет логику: она живёт в
    /// симуляции, а узел только рисует. Раньше движение читалось прямо
    /// здесь и в узле дублировалось - теперь источник один, и потому
    /// кадр всегда показывает ровно то, что посчитала логика.
    /// </summary>
    private void StepSimulation(float dt)
    {
        // Пока выбирается карта, мир стоит. Карта меняет числа игрока
        // на ходу, и продолжать бой в тот же кадр означало бы применить
        // её к уже просчитанному урону.
        if (_cards.IsOpen)
        {
  _cards.ReadInput();
            return;
        }

PlayerLogic p = _sim.Player;

   Vector2 move = ReadMove();

        // У Самурая кнопка атаки - это его рывок-рассечение, а не
   // отдельный рывок игрока. Поэтому обычному Update ввод рывка не
   // передаётся: два рывка на одном нажатии разъехались бы, и второй
        // отменял бы первый вместе с окном цепочки.
        bool samurai = p.Class == PlayerClass.Samurai;

        p.Update(_level, move, ReadAimAngle(),
            wantDash: !samurai && Input.IsActionJustPressed("dash"), dt);

        ReadRuneInput(p);
        ReadChargeInput();

        _sim.MouseWorld = ReadMouseWorld();
        _sim.MouseInside = GetViewport().GetVisibleRect().HasPoint(GetViewport().GetMousePosition());
// Экран карт ставит State = LevelUp, когда накоплен выбор. Проверка идёт
        // здесь, а не внутри симуляции: пока Godot-слой не умеет показывать
        // карты, молча копить их впустую нельзя.
        if (_showCards || _sim.PendingLevelUps > 0)
        {
            if (_sim.Choices.Count == 0)
            {
   _sim.State = GameState.LevelUp;
    _sim.OfferCards();
            }
        }

        _sim.Update(dt);

// Лук обновляется только для стрелка: у мага этот путь не должен
        // касаться его совсем, иначе механика заклинаний поедет вместе с нашей.
   if (p.Class == PlayerClass.Archer)
        {
      // При автобое ввод подменяется: иначе держать ЛКМ некому, и в
  // кадре не будет ни выстрелов, ни следов. Подмена идёт в
            // тот же самый UpdateBow, а не вторым вызовом поверх - два
      // прохода за кадр дублировали и выстрелы, и их звук.
BowInput input = _autoFight ? AutoFightInput(p, dt) : ReadBowInput();
  p.UpdateBow(_sim, input, dt);
        }

    // Боевой класс Самурая: рывок-рассечение, цепочка, Дыхание,
        // ультимейт и эхо. Идёт после шага симуляции, тем же порядком,
   // что и лук: логика читает уже обновлённый мир.
if (samurai)
   {
   // При автобое ввод подменяется так же, как у лука: иначе в кадре
     // не будет ни одного рывка и класс нечего будет проверять.
      Entities.Samurai.SamuraiInput si = _autoFight
   ? AutoSamuraiInput(p, dt)
    : ReadSamuraiInput(move);

   p.UpdateSamurai(_sim, si, dt);
        }

        UpdateFootsteps(p, dt);

        _player.SyncVisual(dt);
    }

    /// <summary>
    /// Шаги по камню.
    ///
    /// Звук ставится по пройденному расстоянию, а не по таймеру: иначе
    /// шаг звучал бы и стоя на месте, а бегом игрок делал бы шаг через
    /// шаг. То же самое делает пробел - тот же игрок ходит.
    /// </summary>
    private void UpdateFootsteps(PlayerLogic p, float dt)
    {
        _stepDistance += p.Vel.Length() * dt;
        if (_stepDistance < 46f) return;

        _stepDistance = 0f;
        AudioHooks.Step?.Invoke();
    }

    private float _stepDistance;

    /// <summary>
    /// Имитация игрока для снимка кадра.
    /// <summary>Только по флагу --auto-fight. Держит лук натянутым и наводится
    /// на ближайшего врага, чтобы в кадре оказались стрелы, следы и
 /// фьюзии - то, что иначе невозможно увидеть без живого боя.
 /// </summary>
    /// <summary>
    /// Автоввод для Самурая: рывок в ближайшего врага и эхо по таймеру.
    ///
 /// Нужен ровно так же, как автобой лука: без него в снимке кадра
    /// Самурай стоял бы на месте, и кадр ничего не показывал бы о его
    /// механике. Цепочка при этом не набивается - атака идёт как
    /// одиночные нажатия, а не удержание.
    /// </summary>
    private Entities.Samurai.SamuraiInput AutoSamuraiInput(PlayerLogic p, float dt)
    {
   Entities.Samurai.SamuraiInput input = new();

        EnemyLogic? target = FindNearestEnemy(p.Pos);
        Vector2 dir = Vector2.Zero;

        if (target is not null)
        {
   p.AimAngle = GameMath.AngleOf(target.Pos - p.Pos);
            dir = GameMath.Normalized(target.Pos - p.Pos);
        }

   _autoFireTimer -= dt;

    // Атакуем только тогда, когда перезарядка кончилась: иначе рывки
  // шли бы каждый кадр, и проверка кадра показывала бы не механику,
        // а мешанину.
        input.Move = dir;
        if (dir != Vector2.Zero && _autoFireTimer <= 0f)
        {
        _autoFireTimer = 0.7f;
            input.AttackPressed = true;
        }

     // Эхо и ультимейт - на своих таймерах, чтобы обе способности
        // попали в кадр, а не только рывки.
        if (p.Samurai.EchoCooldownLeft <= 0f) input.EchoPressed = true;
        if (p.Samurai.UltReady) input.UltPressed = true;

        return input;
    }

    private BowInput AutoFightInput(PlayerLogic p, float dt)
    {
 EnemyLogic? target = FindNearestEnemy(p.Pos);
      if (target is not null)
        {
      p.AimAngle = GameMath.AngleOf(target.Pos - p.Pos);
        }

        _autoFireTimer -= dt;

   BowInput auto = BowInput.Empty();

   // Лук держится 0.45 секунды и отпускается. Держать ЛКМ постоянно
        // нельзя: лук переходит в состояние полного натяжения, после
  // которого выстрела больше не будет - там срабатывает автосброс.
  // Раньше это маскировалось вторым вызовом UpdateBow за кадр, из-за
    // чего лук то натягивался, то отпускался дважды.
        auto.FireDown = _autoFireTimer > 0.15f;

   // Руна огня перед каждым выстрелом: повторные нажатия одной руны
        // поднимают её уровень, и след с фьюзией видны в кадре.
        if (_autoFireTimer <= 0f)
   {
      _autoFireTimer = 0.6f;
     auto.RunePressed[0] = true;
        }

        // Фокус добирается до полного, иначе PERFECT FOCUS не проверить.
  if (_autoFocus < ArcherCombat.FocusMax)
{
            p.Focus = Math.Min(ArcherCombat.FocusMax, p.Focus + 40f * dt);
        }

     return auto;
    }

    private float _autoFireTimer;
    private float _autoFocus;

private EnemyLogic? FindNearestEnemy(NVector2 from)
    {
     EnemyLogic? best = null;
        float bestDist = 400f;
        foreach (EnemyLogic e in _sim.Enemies)
        {
            if (e.Dead || e.Intangible || e.SpawnTimer > 0f) continue;
   float d = NVector2.Distance(e.Pos, from);
    if (d >= bestDist) continue;
        bestDist = d;
        best = e;
     }

        return best;
    }

    /// <summary>
    /// Маг колдует сам, по флагу --auto-cast.
    ///
    /// Руны набираются по кругу через одну, с паузой между
    /// заклинаниями: подряд без паузы буфер переполняется и следующий
    /// каст не проходит. Пауза короче жизни анимации, поэтому в кадре
    /// всегда есть незаконченный каст - иначе снимок поймает момент
    /// между ними и покажет пустоту.
    /// </summary>
    private void AutoCastRunes(PlayerLogic p, SpellBuffer buffer)
    {
     _autoCastTimer -= (float)GetProcessDeltaTime();

        EnemyLogic? target = FindNearestEnemy(p.Pos);
        if (target is not null) p.AimAngle = GameMath.AngleOf(target.Pos - p.Pos);

        if (_autoCastTimer > 0f) return;
    _autoCastTimer = 0.22f;

    for (int offset = 0; offset < 6; offset++)
        {
            int slot = (_autoCastStep + offset) % 6;
        if (!p.RuneUnlocked[slot]) continue;

            p.SelectedRune = slot;

    if (buffer.Push(Runes.Order[slot], out SpellDef? spell, out bool fusion))
         {
        _autoCastStep = slot + 1;
         CastSpell(p, spell!, fusion);
     return;
        }
        }
    }

    private float _autoCastTimer;
    private int _autoCastStep;

/// <summary>
    /// Собрать ввод стрелка на кадр.
    ///
 /// Один объект на кадр, а не чтение клавиш по месту: логика лука
    /// проверяется headless, и она не должна знать про InputMap.
 ///
    /// Ячейки колчана стоят на нижнем ряду клавиатуры (Z X C), а руны
    /// мага - на верхнем (1-6). Раньше ячейки висели на 1-3, то есть
    /// ровно на рунах мага: один и тот же класс нажимал бы две разные
    /// механики одними и теми же клавишами.
    /// </summary>
    private BowInput ReadBowInput()
    {
        BowInput input = BowInput.Empty();

  for (int slot = 0; slot < 6; slot++)
        {
 input.RunePressed[slot] = Input.IsActionJustPressed($"rune{slot + 1}");
        }

        input.QuiverPressed[0] = Input.IsActionPressed("quiver1");
        input.QuiverPressed[1] = Input.IsActionPressed("quiver2");
input.QuiverPressed[2] = Input.IsActionPressed("quiver3");

        input.FireDown = Input.IsMouseButtonPressed(MouseButton.Left);

  return input;
    }

/// <summary>
    /// Ввод рун мага.
    ///
    /// Только для класса «маг». У стрелка те же цифры означают ячейки
    /// колчана, и без проверки класса он кастовал бы заклинания и
    /// одновременно менял приёмы - две разные механики на одних клавишах.
    ///
    /// Нажатие кнопки кладёт стихию в буфер, а заклинание выходит само -
    /// либо сразу, либо по истечении окна ожидания. Нажатие ПКМ делает
    /// то же принудительно: без него задержку ввода пришлось бы ждать
    /// на каждом касте.
    /// </summary>
private void ReadRuneInput(PlayerLogic p)
    {
        if (p.Class != PlayerClass.Mage) return;

        SpellBuffer? buffer = p.Buffer;
    if (buffer is null) return;

   // По флагу руны набираются сами. Без него маг в автобое молчит:
        // --auto-fight управляет только луком, а у мага лука нет, и
   // заклинания в кадре снимка просто не появляются.
        if (_autoCast)
        {
        AutoCastRunes(p, buffer);
      return;
   }

    for (int slot = 0; slot < 6; slot++)
        {
     if (!Input.IsActionJustPressed($"rune{slot + 1}")) continue;
     if (!p.RuneUnlocked[slot]) continue;

 p.SelectedRune = slot;
     if (buffer.Push(Runes.Order[slot], out SpellDef? spell, out bool fusion))
 {
       CastSpell(p, spell!, fusion);
   }
        }

if (Input.IsActionJustPressed("flush"))
    {
  if (buffer.Flush(out SpellDef? forced, out bool forcedFusion))
      {
        CastSpell(p, forced!, forcedFusion);
      }
    }

  // Повтор последнего заклинания стоит после сброса комбинации:
        // две кнопки рядом, и порядок должен быть тот же, что в
        // старой версии.
        if (Input.IsActionJustPressed("quickcast"))
        {
   RepeatLastCast(p);
      }

        if (buffer.Update((float)GetProcessDeltaTime(), out SpellDef? timed, out bool timedFusion))
     {
     CastSpell(p, timed!, timedFusion);
   }
    }

    private void CastSpell(PlayerLogic p, SpellDef def, bool fusion)
    {
        if (!p.CanPay(fusion ? (int)(def.Cost * 1.2f) : def.Cost) && p.Mana < 1f) return;

        CombatUtil.Cast(_sim, p, def, fusion);

        // Запоминается всегда, и это правильно: Cast не отказывается
        // при нехватке маны, а кастует ослабленным, с силой 0.55. То
        // есть заклинание действительно выпущено, и повторять есть
        // что. Раньше здесь стоял комментарий, что Cast «бросает выход
  // сам», и по нему выглядело, будто запоминание надо guarded-ить
        // проверкой результата - хотя Cast возвращает void и всегда
        // доводит каст до конца.
      p.RememberCast(def, fusion);
    }

    /// <summary>
    /// Повтор последнего заклинания.
    ///
    /// Отдельный метод, а не прямой вызов из обработчика ввода: здесь
    /// же проверяется флаг настройки и наличие предыдущего каста,
    /// иначе эти две проверки пришлось бы повторять в двух местах.
    /// </summary>
    private void RepeatLastCast(PlayerLogic p)
    {
        if (!_settings.QuickCast) return;

        SpellDef? last = p.LastCast;
        if (last is null) return;

        // repeated: true снижает цену на пятнадцать процентов -
        // повтор должен быть выгоднее набора рун заново.
        int cost = p.LastCastWasFusion ? (int)(last.Cost * 1.2f) : last.Cost;
        if (!p.CanPay((int)(cost * 0.85f))) return;

        CombatUtil.Cast(_sim, p, last, p.LastCastWasFusion, repeated: true);
    }

    /// <summary>
    /// Клавиша зарядки кристалла. Зарядка идёт на отдельной клавише, а не
    /// на кнопке атаки: держать ЛКМ ради освещения комнаты было бы тем
    /// же самым, что и выстрел.
    /// </summary>
    private void ReadChargeInput() => _sim.ChargeHeld = Input.IsActionPressed("charge");

    /// <summary>
    /// Ввод Самурая на текущий кадр.
    ///
    /// Нажатие читается через JustPressed, а не IsActionPressed: цепочка
    /// требует повторного нажатия в окне, и удержание сделало бы её
 /// автоматической.
    /// </summary>
    private static Entities.Samurai.SamuraiInput ReadSamuraiInput(System.Numerics.Vector2 move)
        => new()
  {
      Move = move,
            AttackPressed = Input.IsActionJustPressed("dash"),
  EchoPressed = Input.IsActionJustPressed("samurai_echo"),
            UltPressed = Input.IsActionJustPressed("samurai_ultimate"),
        };

    private Vector2 ReadMove()
    {
        GVector2 raw = Input.GetVector("move_left", "move_right", "move_up", "move_down");
        Vector2 v = new(raw.X, raw.Y);
        return v.LengthSquared() > 1f ? GameMath.Normalized(v) : v;
    }

    /// <summary>Мировая позиция курсора: через камеру, иначе на краях мира врёт.</summary>
    private Vector2 ReadMouseWorld()
    {
        GVector2 mouse = GetViewport().GetMousePosition();
        return _camera is null
            ? GameMath.FromGodot(mouse)
            : GameMath.FromGodot(GetViewport().GetCanvasTransform().AffineInverse() * mouse);
    }

    private float ReadAimAngle() => GameMath.AngleOf(ReadMouseWorld() - _sim.Player.Pos);

    /// <summary>
    /// Камера следует за игроком.
    ///
    /// Позиция берётся из логики, а не задаётся напрямую: там уже есть
    /// сглаживание, упреждение и прижимание к краям уровня. Тряска
    /// добавляется поверх - иначе она двигала бы и границы, и камера
    /// выталкивалась бы обратно на каждом кадре.
    ///
    /// Половина размера вида прибавляется потому, что логика и движок
    /// считают по-разному: <c>Camera.Follow</c> возвращает левый верхний
    /// угол кадра (так прижимать к краям удобнее), а <c>Camera2D</c>
    /// показывает своё смещение в центре экрана. Без этой поправки мир
    /// уезжал на пол-экрана вправо и вниз.
    /// </summary>
    private void SyncCamera()
    {
        GVector2 window = GetViewport().GetVisibleRect().Size;
        GVector2 view = new(window.X / Zoom, window.Y / Zoom);

        // Смещение обнуляется, когда тряска выключена: сама камера о флаге
        // не знает, и настройка повешена здесь.
        Vector2 offset = ShakeEnabled ? _sim.Camera.Offset : Vector2.Zero;

        Vector2 pos = _sim.Camera.Position + offset
            + GameMath.FromGodot(view) * 0.5f;
        _camera.Position = GameMath.ToGodot(pos);
    }


    /// <summary>
    /// Настоящий уровень, собранный генератором из старой версии.
    ///
    /// Раньше здесь был ручной коридор: первый кадр должен был быть
    /// предсказуемым. Он и был предсказуемым, и на нём не видно было
    /// настоящей планировки - а именно она определяет, читается ли пещера.
    /// Генератор перенесён дословно и покрыт проверками в tools\Tests, так
    /// что подключать его безопасно.
    ///
    /// Сид задаётся флагом, чтобы падение генератора можно было
 /// воспроизвести: --seed=1234 даёт тот же уровень, что и в прошлый раз.
    /// </summary>
private void BuildLevel()
    {
        BuildLevelView();
        Console.WriteLine($"[gd] уровень сгенерирован: {_level.W}x{_level.H} тайлов, " +
     $"комнат={_level.Rooms.Count}, глубина={_level.Depth}, тема={_level.Theme}, " +
  $"босс={_level.IsBoss}");
    }

    /// <summary>
    /// Собрать картинку уровня: подложку, текстуру и тени.
    ///
    /// Уровень берётся у симуляции, а не генерируется заново. Раньше
    /// здесь стояло <c>Level.Generate(new Rng(_seed), _depth)</c> - свой
    /// независимый генератор с тем же сидом. На первой глубине это
    /// совпадало, а на любой следующей картинка и коллизии брались из
    /// разных пещер.
    /// </summary>
    private void BuildLevelView()
    {
        _level = _sim.Level;
        _drawnLevel = _level;

        // Подложка под миром. За краями уровня не должно быть видно
        // ничего: цвет очистки вьюпорта на чёрном фоне пещеры читается
        // как дыра в игре. Особенно на арене босса, которая уже кадра.
        //
        // Слой отрицательный: подложка всегда позади мира и не зависит
        // от камеры. В мировом слое прямоугольник пришлось бы двигать
        // вместе с камерой, и на краях карты он всё равно кончался бы.
        CanvasLayer voidLayer = new() { Name = "Void", Layer = -10 };
        AddChild(voidLayer);

        ColorRect voidFill = new()
        {
            Name = "VoidFill",
            Color = new Color(0.015f, 0.015f, 0.03f, 1f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        voidFill.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        voidLayer.AddChild(voidFill);

        _map = new Sprite2D
        {
            Name = "Map",
Texture = LevelTexture.Build(_level, 1),
            // Текстура уровня шире самого уровня на полосу затухания, и
            // в мировых координатах она начинается левее и выше нуля.
            // Сдвиг ровно на ширину полосы, иначе стена съехала бы внутрь
            // пещеры и уехала с противоположного края.
    Position = new GVector2(-Level.BorderPixels, -Level.BorderPixels),
            Centered = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        AddChild(_map);

     BuildWallVeil();
        ApplyWallVeil();

        BuildOccluders();
    }

    /// <summary>
    /// Слой, где в темноте проступают одни стены.
    ///
    /// Для класса Самурая. Темнота сделана CanvasModulate и гасит весь
    /// холст целиком, поэтому поднять яркость одних стен нельзя - она
  /// поднимется вместе с полом и врагами. Здесь отдельный слой выше
  /// темноты с текстурой без пола: в кромешной тьме видно, где проход
    /// и где глухая стена, а всё живое остаётся невидимым.
    ///
    /// Для остальных классов слой выключен: у них есть свой свет.
    /// </summary>
    private void BuildWallVeil()
    {
     _wallVeilLayer = new CanvasLayer
        {
            Name = "WallVeil",
            Layer = 4,

   // Масштаб обязателен: слой не едет вместе с миром, поэтому
       // рисует он прямо в пикселях окна, а весь мир показан с
    // увеличением в два раза. Без этого уровень 1184x720 пикселей
            // умещался бы в левый верхний угол окна 1920x1080, и
    // стены стояли бы там, где нет прохода.
        Scale = new GVector2(Zoom, Zoom),
        };
        AddChild(_wallVeilLayer);

        _wallVeil = new Sprite2D
  {
Name = "WallVeilMap",
    Texture = LevelTexture.BuildWallsOnly(_level, 1),
 Position = new GVector2(0f, 0f),
        Centered = false,
      TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        _wallVeilLayer.AddChild(_wallVeil);

_playerVeil = new PlayerVeil { Name = "PlayerVeil" };
        _wallVeilLayer.AddChild(_playerVeil);

        // Эхо идёт последним: контуры должны лежать поверх силуэта
        // героя, иначе рывок в упор к врагу гасит половину сигнала.
        _echoVeil = new EchoVeil { Name = "EchoVeil", Sim = _sim };
        _wallVeilLayer.AddChild(_echoVeil);
    }

    /// <summary>
    /// Силуэт героя в слое стен.
    ///
    /// Нужен потому, что темнота гасит и самого игрока тоже: без него
    /// слепой Самурай не видел бы, где находится, и играть было бы
    /// невозможно. Рисуется только герой - без света вокруг, без
    /// подсветки пола. Ровно «вижу себя и стены», как задумано классом.
 /// </summary>
    private partial class PlayerVeil : Node2D
    {
        public ImageTexture? Texture;

   /// <summary>Позиция в экранных координатах слоя стен.</summary>
        public GVector2 WorldPos;

        public bool Active;

        public override void _Draw()
        {
if (!Active || Texture is null) return;

            // Спрайт героя тёмный, а фон под ним теперь абсолютно чёрный.
            // Без осветления силуэт не читается: тёмно-серый на чёрном.
      // Это не свет вокруг - пятна нет, - просто видимость самого героя.
   DrawTexture(Texture, new GVector2(WorldPos.X, WorldPos.Y),
      SamLight);
        }
    }

    private PlayerVeil? _playerVeil;

    /// <summary>
    /// Эхо пустоты и контуры найденных врагов — в слое, который не гасит
    /// темнота.
    ///
    /// Эти контуры рисовались в мировом холсте, а темнота - это
    /// CanvasModulate на весь слой целиком. Для Самурая, у которого своего
    /// света нет, холст гасился почти в ноль, и контуры исчезали вместе
    /// с ним: эхо честно находило врага, помечало его в логике, и игрок
    /// ничего не видел. Комментарий в SimRenderer обещал «поверх
    /// темноты», но рисовал в ту же тьму.
    ///
    /// Поэтому эхо рисуется здесь - в слое стен, который темноту не
    /// наследует. Координаты мировые, камера вычитается так же, как у
    /// стен и силуэта.
    /// </summary>
    private sealed partial class EchoVeil : Node2D
    {
        public bool Active;

        public GameLogic Sim = default!;

        public Vector2 Camera;

        public override void _Draw()
        {
            if (!Active) return;

            Entities.Samurai.SamuraiLogic? s = Sim.Player.Samurai;
            if (s is null) return;

            float t = (float)Sim.Time;

            // Фронт волны: дуги, а не сплошной круг. Круг читался бы как
            // подсветка комнаты, а нужно ощущение импульса.
            if (s.EchoActive && s.EchoRadius > 1f)
            {
                GVector2 origin = new(s.EchoOrigin.X - Camera.X, s.EchoOrigin.Y - Camera.Y);
                float fade = s.EchoProgress;

                for (int i = 0; i < 3; i++)
                {
                    float arc = s.EchoRadius - i * 2.5f;
                    if (arc <= 1f) continue;

                    DrawArc(origin, arc, 0f, Mathf.Tau, 40,
                        GameMath.Fade(Entities.Samurai.SamuraiLogic.EchoColor,
                            0.75f * fade * (1f - i * 0.3f)), 2f);
                }
            }

            float pulse = 0.5f + 0.5f * MathF.Sin(t * 7f);

            for (int i = 0; i < Sim.Enemies.Count; i++)
            {
                Entities.EnemyLogic e = Sim.Enemies[i];
                if (e.Dead || e.EchoReveal <= 0f) continue;

                float a = GameMath.Clamp01(
                    e.EchoReveal / Entities.Samurai.SamuraiTuning.EchoRevealTime);

                Color c = GameMath.Fade(Entities.Samurai.SamuraiLogic.EchoColor,
                    0.45f + 0.5f * a * pulse);

                GVector2 p = new(e.Pos.X - Camera.X, e.Pos.Y - Camera.Y);
                float r = e.Radius + 4f;

                // Кольцо и четыре штриха по диагоналям: контур читается как
                // «здесь кто-то есть», а не как кружок миникарты.
                DrawArc(p, r, 0f, Mathf.Tau, 14, c, 2f);

                for (int k = 0; k < 4; k++)
                {
                    float ang = Mathf.Tau * k / 4f + 0.4f;
                    GVector2 dir = new(Mathf.Cos(ang), Mathf.Sin(ang));
                    DrawLine(p + dir * (r + 1f), p + dir * (r + 4f), c, 2f);
                }
            }
        }
    }

    private EchoVeil? _echoVeil;

    /// <summary>Осветление силуэта героя в темноте.</summary>
    private static readonly Color SamLight = new(1.9f, 1.9f, 1.95f, 1f);

    private CanvasLayer? _wallVeilLayer;

    private Sprite2D? _wallVeil;

    /// <summary>Видны ли стены в темноте. Только у Самурая.</summary>
    private void ApplyWallVeil()
    {
        if (_wallVeil is null) return;

_wallVeil.Visible = _playerClass == PlayerClass.Samurai;
        _wallVeil.Modulate = new Color(1f, 1f, 1f,
      Entities.Samurai.SamuraiTuning.WallVisibility);

if (_playerVeil is not null)
        {
  _playerVeil.Active = _wallVeil.Visible;
     _playerVeil.Texture = CharacterClasses
 .Body(_playerClass).Texture(CharacterClasses.BodyName(_playerClass));
        }

        // Эхо рисуется только Самураю. У остальных классов темноту
        // возвращают их собственные источники света, и контуры врагов
        // и так видны без всякой подсветки.
  if (_echoVeil is not null) _echoVeil.Active = _wallVeil.Visible;
    }

/// <summary>
    /// Держать слой стен и силуэт героя в одном пространстве с камерой.
    ///
    /// Слой не едет вместе с миром - он экранный, - поэтому смещение
    /// камеры вычитается вручную и у стен, и у героя. Иначе стены
    /// стояли бы в абсолютных координатах уровня, а герой - в
  /// координатах камеры, и они разошлись бы: в кадре это выглядит
    /// как «стены есть, а герой где-то не здесь».
    /// </summary>
    private void SyncWallVeil()
    {
        if (_wallVeil is null) return;

        Vector2 cam = _sim.Camera.Position;

        // Минус ширина полосы затухания - по той же причине, что и у
        // карты: текстура шире уровня и в мировых координатах начинается
        // со сдвигом на неё.
        float pad = Level.BorderPixels;
        _wallVeil.Position = new GVector2(-cam.X - pad, -cam.Y - pad);

        // Эхо обновляется даже когда силуэт выключен: у Самурая он
        // включается тем же флагом, но обновление не должно зависеть от
        // порядка проверок - иначе слой остался бы с прошлым кадром.
        if (_echoVeil is not null)
        {
            _echoVeil.Camera = cam;
        _echoVeil.QueueRedraw();
        }

        if (_playerVeil is null || !_playerVeil.Active) return;

        Vector2 world = _sim.Player.Pos;
        _playerVeil.WorldPos = new GVector2(world.X - cam.X, world.Y - cam.Y);
   _playerVeil.QueueRedraw();
    }

    /// <summary>
    /// Пересобрать картинку, если симуляция перешла на новый уровень.
    ///
    /// Вызывается каждый кадр: сравнение ссылок стоит ничего, а событие
    /// «уровень сменился» пришлось бы протягивать через чистую логику,
    /// где Godot-типов быть не должно.
    /// </summary>
    private void EnsureLevelView()
    {
if (ReferenceEquals(_drawnLevel, _sim.Level)) return;

    _map?.QueueFree();
     _occluders?.QueueFree();
        _map = null;
        _occluders = null;

        // Слой стен пересоздаётся BuildLevelView, а EnsureLevelView про
        // него забывал: на каждом спуске оставался ещё один CanvasLayer
        // с текстурой прошлого этажа. Слои не едут вместе с миром, поэтому
        // старые стены замирали на экране и висели поверх новых - спуск
        // на глубину больше первого показывал сразу два этажа.
        //
        // RemoveChild, а не только QueueFree: освобождение отложено до конца
        // кадра, и без этого прошлый этаж мигнул бы на кадр перехода.
        if (_wallVeilLayer is not null)
        {
            RemoveChild(_wallVeilLayer);
            _wallVeilLayer.QueueFree();
        }
_wallVeilLayer = null;
        _wallVeil = null;
        _playerVeil = null;
        _echoVeil = null;

     BuildLevelView();

      // Незавершённая механика класса относится к прежнему этажу:
        // рывок через границу и волна эха должны умереть вместе с ним.
        _sim.Player.OnLevelChanged();

  Console.WriteLine($"[gd] картинка перестроена на глубину {_sim.Depth}: " +
  $"{_level.W}x{_level.H} тайлов");
    }

    /// Читается при создании узла, а перезагрузка сцены создаёт узел
    /// заново - поэтому новый World должен подхватить тот же сид.
/// Читается при создании узла, а перезагрузка сцены создаёт узел
    /// заново - поэтому новый World должен подхватить тот же сид.
    private uint _seed = _runSeed != 0u ? _runSeed : 20260810u;

    /// <summary>
    /// Сид, заданный флагом командной строки: 0 - не задан.
    ///
    /// Пока он не задан, каждый новый забег получает случайную
    /// пещеру. Отдельно от <see cref="_runSeed"/>: если бы оба были
 /// одним полем, то второй перезапуск в том же процессе получил бы
    /// сид первого забега, и игрок увидел бы ту же пещеру дважды.
    /// </summary>
    private static uint _flagSeed;

    /// <summary>
    /// Сид текущего забега, переживающий перезагрузку сцены.
    ///
    /// «Начать забег» пересоздаёт World, и обычное поле было бы потеряно.
    /// </summary>
    private static uint _runSeed;

    /// <summary>Сид для следующего забега: заданный флагом или случайный.</summary>
    private static uint NextSeed()
    {
        uint seed = _flagSeed != 0u ? _flagSeed : Rng.FromTime().Seed;
        _runSeed = seed;
        return seed;
    }

    private int _depth = 1;

    /// <summary>
    /// Затемняющие фигуры для стен и колонн.
    ///
 /// Godot считает тени сам по этим полигонам. Ставить occluder на
    /// каждый тайл нельзя: на пещере 80x46 это около трёх с половиной
 /// тысяч узлов, и каждый из них участвует в построении карты тен.
 /// Вместо этого соседние блоки по горизонтали склеиваются в один
  /// прямоугольник: на типичной стене это 80x46 -> меньше сотни узлов,
    /// а силуэт тени на прямом участке не меняется.
    ///
 /// Склейка только по горизонтали, не по прямоугольникам: вертикальная
    /// склейка съедала бы тень от угла, а именно углы читаются как
    /// объём помещения.
    /// </summary>
private int BuildOccluders()
    {
        Node2D root = new() { Name = "Occluders" };
        AddChild(root);
        _occluders = root;

        int ts = Level.TileSize;
        int count = 0;

for (int ty = 0; ty < _level.H; ty++)
        {
            int tx = 0;
      while (tx < _level.W)
            {
// Колонна держит свет, но не всякий: только костёр. Тень от факела
                // в руке или от следа от стрелы читалась чёрным прямоугольником
      // через полкомнаты. Разведено масками движка: у колонны своя
     // маска, и на неё откликаются только костры.
       if (_level.TileAt(tx, ty) == Tile.Pillar)
    {
            AddOccluder(root, tx * ts + PillarInsetX, ty * ts,
         ts - PillarInsetX * 2, ts, $"Occ_{tx}_{ty}",
        LightRig.LightMasks.Pillars);
count++;
       tx++;
            continue;
        }

         if (!_level.BlocksLight(tx, ty))
        {
        tx++;
  continue;
     }

                int runEnd = tx + 1;
    while (runEnd < _level.W && _level.BlocksLight(runEnd, ty)) runEnd++;

                int runW = (runEnd - tx) * ts;
                AddOccluder(root, tx * ts, ty * ts, runW, ts, $"Occ_{tx}_{ty}");
                count++;

    tx = runEnd;
            }
        }

 return count;
    }

private static void AddOccluder(Node2D root, float x, float y, float w, float h, string name, int lightMask = LightRig.LightMasks.Walls)
    {
        int pw = Math.Max(1, (int)MathF.Round(w));
        int ph = Math.Max(1, (int)MathF.Round(h));

        LightOccluder2D occluder = new()
        {
            Name = name,
// Фигура стоит НИЖЕ тайла, а не на нём.
            //
  // Источник света лежит в той же плоскости, что и пол. Если
     // occluder совпадает с нарисованной стеной, то ровно
 // сама стена оказывается в собственной тени и гаснет
   // до чёрного. Сдвига нет, и occluder совпадает с клеткой
     // целиком: стена уходит в тень там, где стоит.
            Position = new GVector2(x + w * 0.5f, y + h * 0.5f + OccluderShiftY),
            Occluder = MakeOccluderPolygon(new GVector2(w, h)),
            LightMask = lightMask,
    };
  root.AddChild(occluder);
    }

    /// <summary>
    /// Насколько occluder опускается относительно тайла.
    ///
    /// Ноль. Сдвиг в 5 пикселей пробовали ради «потолка» у стены в
    /// 2.5D, но измерением он не подтвердился: кадры при сдвиге 0, 3
    /// и 5 совпали пиксель в пиксель, и за стеной было темно во всех
 /// трёх. Щели сдвиг не создавал - occluder ниже по-прежнему
    /// перекрывал путь насквозь.
    ///
 /// Оставлено нулём как более точное совпадение с клеткой, а не
    /// потому, что сдвиг что-то чинил.
    /// </summary>
    private const float OccluderShiftY = 0f;

    /// <summary>Отступ колонны от края тайла. Тот же, что в LevelTexture.</summary>
    private const int PillarInsetX = 2;

    private static OccluderPolygon2D MakeOccluderPolygon(GVector2 size)
    {
    float hw = size.X * 0.5f;
        float hh = size.Y * 0.5f;

        OccluderPolygon2D poly = new();
        poly.Polygon = new GVector2[]
    {
            new(-hw, -hh),
  new(hw, -hh),
        new(hw, hh),
       new(-hw, hh),
        };
        // Closed не даёт свету просачиваться сквозь шов между
        // многоугольником и его первой вершиной.
        poly.Closed = true;
        return poly;
    }

    /// <summary>
    /// <summary>
    /// Игрок.
    ///
    /// Узел сам обновляет логику: логика вынесена в PlayerLogic, чтобы её
    /// можно было проверять headless, а узел оставился тонким. Раньше здесь
    /// был тестовый Node2D с прямой проверкой IsKeyPressed - как только
    /// появилась настоящая логика с рывком и уроном, опрашивать клавиши
 /// в World и дублировать Update было бы уже нельзя.
 /// </summary>
    private void BuildPlayer()
    {
        _sim.Player.Class = _playerClass;
        _sim.Player.ApplyClass();
        _sim.Player.Teleport(_level.Spawn);

        _player = new PlayerActor { Name = "Player" };
        AddChild(_player);

// Привязка к логике симуляции, а не создание своей: см. Attach.
        _player.Attach(_sim.Player);

        SubscribePlayerAudio();

        Console.WriteLine($"[gd] игрок: класс={CharacterClasses.Name(_playerClass)} " +
            $"hp={_sim.Player.MaxHp} рывок={_sim.Player.DashCooldown:F2}с " +
            $"мана={_sim.Player.ManaRegen:F0}/с " +
            $"спавн=<{_level.Spawn.X:F0} {_level.Spawn.Y:F0}>");
    }

/// <summary>
    /// Звук через колбэки игрока.
 ///
    /// Урон и смерть идут отдельными колбэками, а не через статические
    /// хуки: они уже есть в <c>PlayerLogic</c> и смотрят на позицию и
/// величину урона. Заводить для этого ещё одну таблицу значило бы
 /// держать два способа подписаться на одно и то же событие.
    /// </summary>
    private void SubscribePlayerAudio()
    {
        PlayerLogic.Hooks hooks = new()
        {
   Damaged = (_, _, self) =>
            {
                if (!self) AudioHooks.PlayerHurt?.Invoke();
            },
       Died = _ => AudioHooks.Death?.Invoke(),
   };

  _sim.Player.Callbacks = hooks;
    }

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
        DumpAnimationFrames();

        if (!_lightBeacons) return;

        foreach (Crystal c in _sim.Crystals)
        {
c.Activated = true;
     c.Charge = Crystal.ChargeSeconds;
        }

        Console.WriteLine($"[gd] маяки зажжены для снимка: {_sim.Crystals.Count}");
    }

    private void BuildCamera()
    {
        _camera = new Camera2D
        {
            Name = "Camera",
            Enabled = true,
            Zoom = new GVector2(Zoom, Zoom),
        };

        AddChild(_camera);

        // Видимый размер в мировых пикселях берётся из вьюпорта, а не из
        // project.godot: окно может оказаться меньше заявленного (рамка
        // съедает несколько пикселей), и тогда прижимка камеры уедет.
        GVector2 window = GetViewport().GetVisibleRect().Size;
        GVector2 view = new(window.X / Zoom, window.Y / Zoom);

        Console.WriteLine($"[gd] камера: мир {_level.W}x{_level.H} тайлов, " +
            $"вид {view.X:F0}x{view.Y:F0}, прижимку ведёт логика");
    }

    /// <summary>
    /// Темнота.
    ///
  private void BuildVignette()
    {
        CanvasLayer layer = new() { Name = "Overlay" };
        AddChild(layer);

ColorRect rect = new()
        {
         Name = "Vignette",
    Size = new GVector2(ViewW * Zoom, ViewH * Zoom),
        Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/vignette.gdshader") },
      MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        layer.AddChild(rect);
 }

    /// <summary>
    /// Пыль в воздухе.
    ///
    /// Отдельный слой, а не часть света: пыль не светит, а ловит свет,
/// и на низком качестве её просто нет. Позиция игрока передаётся в
    /// шейдер каждый кадр, иначе освещённый круг уезжал бы вместе с
    /// камерой, а пыль оставалась бы в углу.
    /// </summary>
    private void BuildDust()
    {
        _dustLayer = new CanvasLayer { Name = "Dust" };
        _dustLayer.Layer = 1;
        AddChild(_dustLayer);

        _dustRect = new ColorRect
     {
        Name = "DustRect",
            Size = new GVector2(ViewW * Zoom, ViewH * Zoom),
    Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/dust.gdshader") },
       MouseFilter = Control.MouseFilterEnum.Ignore,
    };
        _dustLayer.AddChild(_dustRect);
  }

    private CanvasLayer? _dustLayer;

    private ColorRect? _dustRect;

    /// <summary>
    /// Применить качество графики.
    ///
    /// На низком отключается темнота и тени: это самый дорогой кусок
    /// отрисовки, и на слабой машине игра уходила в неё одной
    /// настройкой. Качество не трогает настройки --no-dark и
    /// --no-shadow, а дополняет их: флаг приоритетнее.
 /// </summary>
    private void ApplyGraphics()
    {
        if (_settings is null) return;

        int quality = Math.Clamp(_settings.GraphicsQuality, 0, 2);

        if (_light is not null)
        {
            _light.SetDarkness(!_noDark && quality > 0);
            _light.SetShadows(!_noShadow && quality > 0);
        }

        bool dust = _dustRect is not null && quality >= 2 && _settings.Dust;
        if (_dustLayer is not null) _dustLayer.Visible = dust;
    }

    /// <summary>
    /// Держать освещённый круг пыли на игроке.
    ///
    /// Слой пыли лежит поверх мира и не знает о камере, поэтому позиция
 /// считается вручную: левый верхний угол видимого мира - это позиция
    /// камеры минус половина вида. Позиция камеры уже прижата логикой к
 /// границам уровня, поэтому на маленькой пещере круг уедет вместе с
    /// игроком, а не застрянет в центре экрана.
    /// </summary>
    private void UpdateDust()
    {
        if (_dustRect?.Material is not ShaderMaterial mat) return;
    if (_sim is null) return;

        GVector2 window = GetViewport().GetVisibleRect().Size;
        if (window.X <= 0f || window.Y <= 0f) return;

   Vector2 view = GameMath.FromGodot(window) / Zoom;
        Vector2 topLeft = _sim.Camera.Position - view * 0.5f;
        Vector2 delta = _sim.Player.Pos - topLeft;

        mat.SetShaderParameter("player_uv",
    new GVector2(delta.X / view.X, delta.Y / view.Y));
  }
}
