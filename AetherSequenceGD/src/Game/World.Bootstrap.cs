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

// Bootstrap: отдельная обязанность корневого узла.

public partial class World : Node2D
{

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
        _sim.StartRun(seed, _playerClass);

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
    _quiver = new QuiverScreen { Name = "QuiverScreen", Layer = 42 };
        AddChild(_quiver);
        _quiver.Setup(_sim.Player, _settings);

            _keys = new KeyBindScreen { Name = "KeyBindScreen", Layer = 42 };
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
                if (self) return;

                AudioHooks.PlayerHurt?.Invoke();

                // Красная вспышка экрана при уроне: данные для неё всегда
                // были в симуляции, но рисовать их никто не рисовал. Игрок
                // должен узнать о попадании краем глаз, даже если враг
                // ударил со спины.
                _sim.Flash(Palette.Danger, 0.34f);
            },
       Died = _ => AudioHooks.Death?.Invoke(),
   };

  _sim.Player.Callbacks = hooks;
    }
}
