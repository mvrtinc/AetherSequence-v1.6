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
/// Собирает сцену, читает ввод и управляет экранами. Игровой кадр
/// выполняет GameLogic.Step; узлы отображают полученное состояние.
///
/// Векторы здесь намеренно двух типов: System.Numerics - это мир игры,
/// он же перенесён из старой версии, а Godot - это координаты узлов.
/// Смешивать их в одном выражении нельзя, поэтому конвертация
/// происходит в двух местах: чтение ввода и запись в узлы.
/// </summary>
public partial class World : Node2D
{
 /// <summary>
    /// Видимый размер мира в мировых пикселях (при окне 1920x1080).
    ///
    /// Это не размер окна, а размер кадра камеры: сколько мира
    /// помещается на экране. Раньше было 960x540, но при зуме 3
    /// такой кадр не влез в бы окно, поэтому вид ужат до 640x360 -
    /// за счёт обзора растёт крупность картинки.
    /// </summary>
    public const int ViewW = 640;

    public const int ViewH = 360;

    /// <summary>
    /// Зум камеры: мир 640x360 в окно 1920x1080 - ровно втрое.
    ///
    /// Крупнее - «качественнее» на вид: модельки и стены занимают
    /// больше экрана. Цена - меньше обзор, как и договаривались.
    /// </summary>
    private const float Zoom = 3f;

    /// <summary>
    /// Зум, при котором подбиралась тряска камеры.
    ///
    /// Константы тряски (потолок, затухание, силы ударов) записаны в
    /// мировых пикселях и настроены при зуме 2. См. SyncCamera: там
    /// смещение тряски приводится к этому зуму, иначе увеличение
    /// масштаба увеличивало бы и тряску - экран качало бы в 1.5 раза
    /// сильнее просто от того, что мир стал крупнее.
    /// </summary>
    private const float ShakeRefZoom = 2f;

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

public override void _Ready()
    {
     // Флаги разбираются первыми: раньше они читались в конце _Ready,
        // и --no-dark успевал не подействовать, потому что темнота к тому
        // моменту уже была собрана.
    GetTree().AutoAcceptQuit = false;
    ParseShotArgs();
        _reviewMetrics = OS.GetCmdlineUserArgs().Contains("--review-metrics");
        _reviewCombat = OS.GetCmdlineUserArgs().Contains("--review-combat");
        Assets.ProceduralOnly = OS.GetCmdlineUserArgs().Contains("--no-assets");
        if (OS.GetCmdlineUserArgs().Contains("--test-assets"))
        {
            RuntimeChecks.Run(GetTree());
            return;
        }

        string? profile = OS.GetCmdlineUserArgs().FirstOrDefault(arg => arg.StartsWith("--settings-path="));
        bool diagnosticProfile = OS.GetCmdlineUserArgs().Any(arg => arg is "--test-resource-input" or "--test-final-animation" or "--test-arrows" or "--test-regions" or "--test-interface" or "--test-ui" or "--test-audit" or "--test-cursed" or "--test-gates" or "--record-gate-menu" or "--test-mage-input" or "--probe-run" or "--stress-effects");
        _settings = SettingsStore.Load(profile is null ? (diagnosticProfile ? UiCheckProfile : SettingsStore.DefaultPath) : profile[16..]);
        // Диагностический --class имеет приоритет, обычный запуск берёт профиль.
        if (!OS.GetCmdlineUserArgs().Any(arg => arg.StartsWith("--class=")))
            _playerClass = _settings.Class;

  BuildSimulation();
     BuildLevel();
        StageEnemiesForShot();
        StageCastForShot();
        BuildPlayer();

        // После BuildPlayer: тот телепортирует игрока на спавн и затирает
        // любую подстановку позиции. Поэтому всё, что ставит игрока для
        // снимка (маяк, стена, проход, выход), идёт именно здесь - раньше
        // оно переносилось, но молча откатывалось телепортом.
        IgniteBeaconsForShot();
        StageExitForShot();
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

        AddChild(new UiInput { Name = "UiInput", ProcessPriority = 1000 });
        GetWindow().SizeChanged += ApplyWindowScale;
        ApplySettings();
        ApplySavedBindings();
        StartRun();
        if (OS.GetCmdlineUserArgs().Contains("--test-shutdown")) _shutdownAfterFrames = 120;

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

            // Те же вымышленные числа для новых строк итогов. Без них
            // снимок показывал бы «УРОН 0» при 37 убийствах, а строки
            // рекорда и любимой техники не появились бы вовсе - снимок
            // перестал бы походить на настоящий экран.
            _sim.DamageDealt = 8640f;
            _sim.UpgradesTaken = 5;
            _sim.Player.BestStreak = 11;
            _sim.Player.TechniqueShots[3] = 42;
            _sim.Player.TechniqueShots[0] = 18;
            _sim.Player.TechniqueShots[1] = 7;

     // Победа и поражение рисуются по-разному, поэтому по умолчанию
    // здесь смерть, а победа снимается флагом --shot-win.
   _sim.State = _shotWin ? GameState.Victory : GameState.GameOver;

      if (_shotWin) _sim.Depth = GameLogic.FinalDepth;
        }
        if (OS.GetCmdlineUserArgs().Contains("--test-resource-input")) RunResourceInputChecks();
        if (OS.GetCmdlineUserArgs().Contains("--test-final-animation")) RunFinalAnimationChecks();
        if (OS.GetCmdlineUserArgs().Contains("--test-arrows")) RunArrowChecks();
        if (OS.GetCmdlineUserArgs().Contains("--test-regions")) RunRegionChecks();
        if (OS.GetCmdlineUserArgs().Contains("--test-ui")) RunUiChecks();
        if (OS.GetCmdlineUserArgs().Contains("--test-audit")) RunAuditChecks();
        if (OS.GetCmdlineUserArgs().Contains("--test-cursed")) RunCursedChecks();
        if (OS.GetCmdlineUserArgs().Contains("--test-gates")) RunGateChecks();
        if (OS.GetCmdlineUserArgs().Contains("--test-interface")) RunInterfaceChecks();
        if (OS.GetCmdlineUserArgs().Contains("--record-gate-menu")) RecordGateMenu();
        StartRunProbe();
        StartEffectStress();
        if (OS.GetCmdlineUserArgs().Contains("--test-mage-input")) RunMageInputChecks();
    }

/// <summary>
    /// Звуковой узел. Живёт дольше одного забега, поэтому настройки
    /// громкости переживают переходы между уровнями.
 /// </summary>
    private AudioSystem _audio = default!;

    public override void _Process(double delta)
    {
        if (_quitting || _player is null || _camera is null || _sim is null) return;
        FillStressEffects();
        TrackReviewFrame(delta);
        if (_reviewCombat)
        {
            // Только диагностический прогон: бой не прерывается смертью и выбором карты.
            _sim.Player.Invuln = 30f;
            if (_cards.IsOpen) _cards.Choose(0);
        }
        if (_shutdownAfterFrames > 0 && --_shutdownAfterFrames == 0)
        {
            Console.WriteLine($"[shutdown-test] class={_sim.Player.Class}, time={_sim.Time:F3}");
            RequestQuit();
            return;
        }
        // Снимок кадра по флагу --shot: сцена доходит до устойчивого
        // состояния, отдаёт PNG и выходит. Так кадр проверяется без
        // скриншота чужого рабочего стола и без ручного "посмотри, как вышло".
        if (_shotFrames > 0 && --_shotFrames == 0)
        {
    SaveShot();
            RequestQuit();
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
        if (IsEscapePressed()) HandleEscape();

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
        _light.HintAvoidance = _hud.LeftPanelScreenBounds;

// Пыль светится вокруг игрока, поэтому её круг ходит за ним.
     UpdateDust();

  // Силуэт героя поверх темноты. Без него слепой класс не видел бы
        // сам себя и играть в него было бы физически невозможно.
    SyncWallVeil();
        UpdateRunProbe(delta);
        EndStressFrame();
    }
}
