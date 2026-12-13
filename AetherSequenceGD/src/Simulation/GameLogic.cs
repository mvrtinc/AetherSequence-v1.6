using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Combat;
using AetherSequence.Audio;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Progression;
using AetherSequence.World;
using Color = Godot.Color;

namespace AetherSequence.Simulation;

#nullable enable

/// <summary>Состояния игры. Меню отсюда уехали в отдельный слой Godot.</summary>
internal enum GameState
{
    Playing,
    LevelUp,
    Paused,
    GameOver,
    Victory,
}

/// <summary>Как наводится прицел.</summary>
internal enum AimMode
{
    /// <summary>Только мышь, без подсказок.</summary>
    Mouse,

    /// <summary>Курсор подхватывает цель, если она рядом с ним.</summary>
    MouseSoftLock,

    /// <summary>Цель выбирается всегда, мышь не участвует.</summary>
    AutoTarget,
}

/// <summary>
/// Отложенный урон приёма «ПРИЗРАК».
///
/// Стрела касается врага сразу, но урон приходит через <see cref="Life"/>.
/// Если бы касание тоже откладывалось, приём «проходит сквозь всех» выглядел
/// бы как «бьёт всех мгновенно» - то есть обещание механики перестало бы
/// выполняться.
/// </summary>
internal struct PendingHit
{
    public int EnemyId;
    public float Damage;
    public Vector2 From;
    public float Knockback;
    public float Stun;
    public float Slow;
    public Element Element;
    public float Life;
    public Color Color;
    public PlayerLogic? Shooter;
    public byte Owner;
    public bool CriticalResolved;
}

/// <summary>
/// Мир: уровень, игрок, враги, снаряды, эффекты.
///
/// Это чистая логика без узлов Godot - такой же приём, как с игроком.
/// Причина та же: всё, что здесь происходит, нужно проверять headless,
/// а в узле это невозможно. Godot-слой (см. <c>World</c>) только читает
/// состояние и рисует его.
///
/// Отличие от старой версии - намеренное. Там Game был бог-объектом: в нём
/// же жили меню, настройки, музыка и FPS. Сюда перенесено только то, что
/// влияет на состояние мира. Навигация по меню в Godot делается узлами
/// интерфейса, и тащить её сюда значило бы тащить и Graphics, и WinForms,
/// и чтение клавиатуры Win32.
/// </summary>
internal sealed partial class GameLogic
{
    /// <summary>Глубина, на которой забег считается пройденным.</summary>
    public const int FinalDepth = 15;

    public GameState State = GameState.Playing;

    public Rng Rng = Rng.FromTime();

    public uint Seed;

    public Level Level { get; set; } = new();

    public PlayerLogic Player { get; set; } = new();

    public readonly List<EnemyLogic> Enemies = new();
    public readonly List<Projectile> Projectiles = new();
    public readonly List<Crystal> Crystals = new();
    public readonly List<Pickup> Pickups = new();
    public readonly List<PendingHit> PendingHits = new();

    public readonly EffectSystem Effects = new();

    public readonly Camera Camera = new();

    // Зарядка кристалла. Пока идёт, игрок стоит на месте.
    public bool ChargeActive;

    public Crystal? Charging;

    private float ChargeBreakLock;

    public int Depth = 1;
    public int Kills;
    public int Score;
    public float Elapsed;
    public float Time;

    /// <summary>
    /// Сколько урона забег нанёс по врагам.
    ///
    /// Считается реальный урон по здоровью (без перебоя), а не сумма
    /// выстрелов: экран итогов обязан показывать правду, иначе цифра
    /// «нанесено» расходилась бы с оставшимся здоровьем врагов.
    /// Сбрасывается только в StartRun - между глубинами это один забег.
    /// </summary>
    public float DamageDealt;

    /// <summary>Сколько карт взято за забег: уровень, зал кристалла, испытание.</summary>
    public int UpgradesTaken;

    /// <summary>
    /// Видимый кадр мира в мировых пикселях.
    ///
    /// Дефолт совпадает с игрой (кадр 640x360 при зуме камеры 3);
    /// World и тесты задают его явно, но и без них камера получает
    /// разумное число, а не нулевое.
    /// </summary>
    public Vector2 ViewSize = new(640f, 360f);

    /// <summary>Вспышка на весь кадр: цвет и сила.</summary>
    public Color FlashColor = Godot.Colors.White;

    public float FlashAmount;

    /// <summary>
    /// Хит-стоп: короткая заморозка мира на сильных событиях.
    ///
    /// Считается в игровых секундах и тратится в <c>Update</c>, передавая
    /// миру почти нулевой dt. Ноль не передаётся намеренно: логика
    /// продолжает получать крошечный шаг, и таймеры не встают в точку -
    /// иначе зарядка кристалла или неуязвимость могли бы застыть вместе
    /// с миром.
    /// </summary>
    public float HitStopTimer;

    /// <summary>
    /// Ставит хит-стоп. Длительности не складываются: сильный удар
    /// перекрывает слабый, а не удлиняет его.
    /// </summary>
    public void HitStop(float seconds)
    {
        HitStopTimer = MathF.Max(HitStopTimer, seconds);
    }

    public string SpellAnnouncement = string.Empty;
    public float SpellTimer;
    public Color SpellColor = Godot.Colors.White;
    public bool SpellFusion;

    public string Banner = string.Empty;
    public float BannerTimer;

    /// <summary>Сколько раз игрок ещё должен выбрать карту.</summary>
    public int PendingLevelUps;

    /// <summary>
    /// Волна испытания, которая идёт прямо сейчас.
    ///
    /// Пусто - если игрок в испытание не заходил или волна уже зачищена.
    /// Список хранит самих врагов, а не номер комнаты: «остались ли живые»
    /// видно только по врагам, а комната игрока за время драки может
    /// смениться - и награда ушла бы не туда.
    /// </summary>
    private readonly List<EnemyLogic> TrialWave = new();

    /// <summary>
    /// Комнаты, где волна уже поднималась.
    ///
    /// Нужен именно набор, а не счётчик: игрок может ходить туда-сюда,
    /// и каждый новый вход поднимал бы новую волну - испытание превратилось
    /// бы в ферму элит.
    /// </summary>
    private readonly HashSet<int> TrialStarted = new();

    /// <summary>
    /// Карты, предложенные на выбор.
    ///
    /// Пока список пуст до самого выбора, а не пуст потому что предложения
    /// нет: пока нет экрана выбора, и наполнять его в StepPlaying незачем -
    /// карты копятся, а показывать их всё равно нечем.
    /// </summary>
    public readonly List<CardDef> Choices = new();
    public readonly Dictionary<string, int> CardStacks = new();
    public readonly EnemyNavigation EnemyNavigation = new();

    /// <summary>
    /// Предложить карты на выбор.
    ///
    /// Фильтр по классу обязателен: стрелку нельзя предлагать карты про
    /// ману, а магу - про натяжение лука. Карты без класса подходят обоим.
    /// </summary>
    public void OfferCards(int count = 3)
    {
        Choices.Clear();
        Choices.AddRange(Cards.Roll(Rng, count, c => c.Fits(Player.Class) && c.Available(Player)
            && CardStacks.GetValueOrDefault(c.Name) < c.MaxStacks));
    }

    /// <summary>
    /// Взять карту из предложенных.
    ///
    /// Индекс проверяется, а не берётся вслепую: вызов может прийти из
    /// ввода по устаревшему кадру, когда выбор уже сделан.
    /// </summary>
    public bool TakeCard(int index)
    {
        if (index < 0 || index >= Choices.Count) return false;

CardDef card = Choices[index];
        Choices.Clear();

        AudioHooks.CardPick?.Invoke();

        card.Apply(Player);
        CardStacks[card.Name] = CardStacks.GetValueOrDefault(card.Name) + 1;
        UpgradesTaken++;

        if (PendingLevelUps > 0) PendingLevelUps--;
        return true;
    }

    public EnemyLogic? LockedTarget { get; private set; }

    /// <summary>
    /// Как наводится прицел. В старой версии это был режим в настройках;
    /// здесь то же самое, потому что разница между режимами меняет всю
    /// логику выбора цели, а не только рисование.
    /// </summary>
    public AimMode Aim = AimMode.Mouse;

    /// <summary>На сколько градусов мягкий захват «схватывает» цель.</summary>
    public float AutoAimDegrees = 12f;

    /// <summary>Позиция мыши в мировых координатах. Задаёт Godot-слой.</summary>
    public Vector2 MouseWorld;

    public bool MouseInside = true;

    /// <summary>
    /// Сколько врагов осталось до открытия выхода.
    ///
    /// Элиты испытания не считаются (флаг CountsForClear): испытание
    /// опционально, и игрок, в него не зашедший, не должен ждать их
    /// гибели. По числу здесь же считается строка «ОСТАЛОСЬ» в HUD -
    /// она показывает ровно то, что ждётся для зачистки этажа.
    /// </summary>
    public int EnemiesLeft
    {
        get
        {
            int n = 0;
            foreach (EnemyLogic e in Enemies)
            {
                if (!e.Dead && e.CountsForClear) n++;
            }

            return n;
        }
    }

    public EnemyLogic? Boss
    {
        get
        {
            foreach (EnemyLogic e in Enemies)
            {
                if (e.Kind == EnemyKind.Boss && !e.Dead) return e;
            }

            return null;
        }
    }

    /// <summary>Начало забега: сид, глубина, первый уровень.</summary>
    public void StartRun(uint seed, PlayerClass playerClass = PlayerClass.Archer)
    {
        _stepDistance = _autoFireTimer = _autoCastTimer = 0f;
        _autoCastStep = 0;
        Seed = seed;
        Rng = new Rng(seed == 0u ? 1u : seed);
        Depth = 1;
        Kills = 0;
        Score = 0;
        Elapsed = 0f;
        Time = 0f;
        PendingLevelUps = 0;
        Choices.Clear();
        HitStopTimer = FlashAmount = SpellTimer = BannerTimer = 0f;
        CardStacks.Clear();
        SpellAnnouncement = Banner = string.Empty;
        SpellFusion = false;
        ChargeHeld = false;
        ChargeBreakLock = 0f;
        State = GameState.Playing;
        DamageDealt = 0f;
        UpgradesTaken = 0;

        Player = new PlayerLogic { Class = playerClass };
        Player.ApplyClass();
        BuildLevel();
    }

    /// <summary>
    /// Построить уровень текущей глубины и заселить его.
    ///
    /// Порядок важен: сначала уровень, потом игрок на спавне, потом враги -
    /// и только потом кристаллы. Кристаллы ищут свободную точку в комнате,
    /// и для этого уровень должен быть готов.
    /// </summary>
    public void BuildLevel()
    {
        // Имя класса уровня уточнено полностью: в этом же namespace есть
        // узел World, и простое Level.Generate() разрешилось бы в него.
        Level = AetherSequence.World.Level.Generate(Rng, Depth);
        Enemies.Clear();
        Projectiles.Clear();
        Pickups.Clear();
        Effects.Clear();
        PendingHits.Clear();
        Player.OnLevelChanged();
        Player.Teleport(Level.Spawn);
        Player.Buffer?.Clear();
        Camera.SnapTo(Player.Pos, ViewSize, Level.PixelSize);
        Level.ExitOpen = false;
        LockedTarget = null;

        // Испытания живут на этаже: волна и отметки о старте относятся к
        // комнатам только что построенной пещеры и на новом этаже сбрасываются.
        TrialWave.Clear();
        TrialStarted.Clear();

SpawnEnemies();
        SpawnCrystals();
        SpawnCaches();
        SpawnShrineFinds();
    }

    /// <summary>
    /// По кристаллу в каждую комнату обычного уровня. На аренах боссов
    /// кристаллов нет: там один большой зал, он и так освещён целиком.
    /// </summary>
private void SpawnCrystals()
    {
        Crystals.Clear();
   ChargeActive = false;
        Charging = null;

     // У Самурая маяков нет вообще: класс слепой, и зажжённый кристалл
        // дал бы ему постоянный свет, то есть ровно то, чего быть не
      // должно. Ориентироваться он должен эхом.
        if (Player.Class == PlayerClass.Samurai) return;

        SpawnCrystalsForRoomLayout();
    }

    /// <summary>
    /// Поставить кристалл в каждую комнату обычного уровня.
    ///
    /// Вынесено отдельно от проверки класса: смена класса в меню
  /// происходит уже после сборки уровня, и кристаллы нужно убрать
    /// или вернуть, не пересобирая пещеру целиком.
    /// </summary>
    public void SpawnCrystalsForRoomLayout()
    {
        if (Level.IsBoss || Level.Rooms.Count == 0) return;

        // У Самурая маяков нет вообще: класс слепой, и зажжённый кристалл
        // дал бы ему постоянный свет, то есть ровно то, чего у него
        // быть не должно. Ориентироваться он должен эхом.
        if (Player.Class == PlayerClass.Samurai) return;

for (int i = 0; i < Level.Rooms.Count; i++)
        {
            RoomRect room = Level.Rooms[i];

   // Не в каждую комнату. У ниши и арены маяка нет по существу,
    // а не по правилу: ниша размером в три тайла уже, чем маяк с
  // его свечением, а арена и задумана тёмной - маяк в ней превращал
     // бы драку в освещённую комнату с одним заранее известным выходом.
      if (!room.AllowBeacon) continue;

     Vector2 pos = room.CenterPx;

      // В центре комнаты может стоять колонна - ищем свободную
          // точку рядом с центром.
    //
    // Раньше здесь стоял RandomFloorPoints(Rng, 1, CenterPx, 0f),
         // и это была главная причина «смещённых костров»: с
    // minDist = 0 и без верхней границы расстояния он сэмплировал
  // точку по ВСЕМУ уровню. Маяк из середины одной комнаты
       // оказывался в другой части пещеры, а RoomIndex оставался
          // прежним - и при зарядке он открывал и будил комнату, в
      // которой его не было.
        if (Level.SolidAt(pos))
      {
    Vector2 free = FindBeaconSpot(room);
     if (!free.Equals(pos))
         pos = free;
            }

          Crystals.Add(new Crystal(pos, i, Rng.Range(0f, GameMath.Tau)));
        }
  }

    /// <summary>
    /// Забег уже начат, и пункт «начать забег» должен перезапустить
    /// его с нуля, а не продолжить с места остановки.
    ///
 /// Пока это свойство не проверяли, выход в главное меню посреди
    /// боя возвращал игру ровно туда же: та же глубина, те же враги, те
 /// же карты. Условие вынесено сюда, чтобы его покрыла проверка -
 /// слой Godot в консольные тесты не входит.
    /// </summary>
public bool RunInProgress => Elapsed > 0f || Depth > 1 || Kills > 0 || Score > 0;

    /// <summary>
    /// Свободная точка рядом с центром комнаты для маяка.
    ///
    /// Сначала круг в 4 тайла вокруг центра, потом расширение до 10.
  /// Случайность оставлена, но только внутри комнаты: маяк должен
    /// стоять в своей комнате, иначе он перестаёт быть её светом.
  /// Если комната забита колоннами, берётся просто её середина -
  /// маяк, стоящий на колонне, лучше маяка в соседнем зале.
    /// </summary>
private Vector2 FindBeaconSpot(RoomRect room)
    {
        Vector2 center = room.CenterPx;

        // Радиус поиска ограничен половиной комнаты: круг такого
        // радиуса вокруг центра целиком лежит внутри прямоугольника,
     // поэтому маяк физически не может уйти в соседнюю комнату,
    // даже если RandomFloorPoints выбросил точку за краем.
    float limit = MathF.Min(room.W, room.H) * Level.TileSize * 0.5f - 2f;
  if (limit < 16f) return center;

        for (float ring = 0.5f; ring <= 1.6f; ring += 0.55f)
   {
    float far = MathF.Min(limit, ring * limit);
            float near = far * 0.45f;
            List<Vector2> spots = Level.RandomFloorPoints(Rng, 1, center, near, far);
        if (spots.Count > 0) return spots[0];
    }

        return center;
    }

    /// <summary>
    /// Зарядка кристалла. Игрок стоит на месте, целится и удерживает клавишу
    /// полторы секунды. Любой урон сбрасывает зарядку - это и есть риск,
    /// который приходится переживать в темноте.
    ///
    /// Здесь нужен только таймер и выбор цели. Нажата ли клавиша - решает
    /// Godot-слой и передаёт это флагом <see cref="ChargeHeld"/>.
    /// </summary>
    private void UpdateCrystals(float dt)
    {
        // Цель прошлого кадра нужна после обнуления полей: по ней гасим
        // зарядку, если игрок отпустил клавишу, увёл прицел или получил урон.
        Crystal? previous = Charging;
        ChargeActive = false;
        Charging = null;
        ChargeBreakLock = MathF.Max(0f, ChargeBreakLock - dt);

        for (int i = 0; i < Crystals.Count; i++)
        {
            Crystals[i].Update(dt);
        }

        if (Crystals.Count == 0) return;

        PlayerLogic p = Player;
        if (!p.Alive || State != GameState.Playing) return;

        // После удара зарядку нельзя тут же продолжить, иначе урон ничего не стоит.
        if (ChargeBreakLock > 0f)
        {
            StopCharge(previous);
            return;
        }

        // Кандидат - ближайший незаряженный кристалл в пределах досягаемости.
        Crystal? target = null;
        float best = Crystal.Reach;
        for (int i = 0; i < Crystals.Count; i++)
        {
            Crystal c = Crystals[i];
            if (c.Activated) continue;
            float d = Vector2.Distance(p.Pos, c.Pos);
            if (d >= best) continue;
            best = d;
            target = c;
        }

        // Зарядка идёт на отдельной клавише, а не на кнопке атаки: держать
        // ЛКМ, чтобы зажечь кристалл, - это то же самое, что и выстрел.
        if (target is null || !ChargeHeld)
        {
            StopCharge(previous);
            return;
        }

        // Посох должен смотреть в кристалл, иначе зарядка не идёт.
        Vector2 toCrystal = GameMath.Normalized(target.Pos - p.Pos);
        float dot = Vector2.Dot(toCrystal, GameMath.FromAngle(p.AimAngle));
        float aim = MathF.Acos(GameMath.Clamp(dot, -1f, 1f));
        if (aim > 0.5f)
        {
            StopCharge(previous);
            return;
        }

        ChargeActive = true;
        Charging = target;
        target.Charge = MathF.Min(Crystal.ChargeSeconds, target.Charge + dt);
        target.ChargeTime = 0.3f;

        // Чем ближе к готовности, тем гуще частицы - зарядка должна быть видна.
        float k = target.ChargeRatio;
        if (Rng.Chance(dt * (6f + k * 40f)))
        {
            float a = Rng.Range(0f, GameMath.Tau);
            Vector2 around = target.Pos + GameMath.FromAngle(a) * 22f;
            Effects.Burst(around, CharacterClasses.BeaconColor(Player.Class), 1,
                40f + k * 60f, 1.5f + k, 0.3f, true);
        }

        if (target.Charge >= Crystal.ChargeSeconds) ActivateCrystal(target);
    }

    /// <summary>Клавиша зарядки кристалла нажата. Задаётся Godot-слоем.</summary>
    public bool ChargeHeld;

    /// <summary>
    /// Гасит начатую зарядку. Вызывается из урона игроку: держать клавишу
    /// под ударом бессмысленно, кристалл должен начать сначала.
    /// </summary>
    public void BreakCharge()
    {
        if (Charging is null) return;
        StopCharge(Charging);
        ChargeActive = false;
        Charging = null;
        ChargeBreakLock = 0.35f;
    }

    private void StopCharge(Crystal? c)
    {
        if (c is null || c.Activated || c.Charge <= 0f) return;
        c.Reset();
        Effects.Burst(c.Pos, Palette.Muted, 6, 60f, 2f, 0.25f);
    }

    /// <summary>
    /// Активация: вспышка, постоянный свет комнаты и вскрытие на карте.
    /// Враги внутри получают цель и переходят в наступление - свет зовёт их.
    /// </summary>
private void ActivateCrystal(Crystal c)
  {
      c.Activated = true;
      c.Charge = Crystal.ChargeSeconds;
      ChargeActive = false;
      Charging = null;

      // Звук зажигания маяка. Отдельный, а не общий взрыв: огонь
      // разгорается секунду, и по нему слышно, что комната открылась.
      AudioHooks.BeaconLight?.Invoke();

        // Комната открывается на карте целиком: силуэт и враги внутри
        // становятся видны сразу, без захода в темноту.
        Level.RevealRoom(c.RoomIndex);

        // Эффект зажигания берёт цвет маяка: у стрелка костёр полыхает
        // янтарным, а не холодным кристалльным. Иначе вспышка выдавала бы
        // класс, который только что исчез с экрана.
        Color hot = CharacterClasses.BeaconColor(Player.Class);

        Effects.Ring(c.Pos, 90f, hot, 0.9f, 4f, true);
        Effects.Ring(c.Pos, 54f, Godot.Colors.White, 0.6f, 2f);
        Effects.Burst(c.Pos, hot, 34, 180f, 3f, 0.7f);
        Flash(hot, 0.3f);
        Camera.Add(5f);

        Banner = CharacterClasses.Beacon(Player.Class) == BeaconKind.Campfire
            ? "КОСТЁР ЗАЖЖЁН"
            : "КОМНАТА ОСВЕЩЕНА";
        BannerTimer = 2f;

        // Зал кристалла платит сверх обычного маяка. Свет и вскрытие
        // комнаты игрок уже получил - дальше за дорогу следует находка:
        // выбор карты, тот же, что за уровень. Потолок общий с опытом,
        // иначе зал вставал бы в очередь на десяток карт подряд.
        if (c.RoomIndex >= 0 && c.RoomIndex < Level.Rooms.Count
            && Level.Rooms[c.RoomIndex].Kind == RoomKind.CrystalShrine)
        {
            GrantCardChoice();
            Banner = "ЗАЛ КРИСТАЛЛА — НАХОДКА";
            BannerTimer = 2.4f;
        }

        // Свет привлекает врагов: из тёмных комнат начинают подтягиваться.
        RouseRoom(c.RoomIndex);
    }

    /// <summary>
    /// Выбор карты вне опыта - награда за зал кристалла и за испытание.
    ///
    /// Потолок тот же, что в GainXp (четыре выбора подряд): награда за
    /// комнату не должна превращаться в марафон выбора в середине боя.
    /// </summary>
    private void GrantCardChoice()
    {
        if (PendingLevelUps >= 4) return;

        PendingLevelUps++;
        if (PendingLevelUps == 1) AudioHooks.LevelUp?.Invoke();
    }

    /// <summary>
    /// Враги в комнате получают цель, а соседние комнаты присылают подкрепление.
    /// Раньше враги реагировали только на расстояние, поэтому в темноте они
    /// просто стояли - теперь свет их будит.
    /// </summary>
    private void RouseRoom(int roomIndex)
    {
        if (roomIndex < 0 || roomIndex >= Level.Rooms.Count) return;
        RoomRect room = Level.Rooms[roomIndex];

        for (int i = 0; i < Enemies.Count; i++)
        {
            EnemyLogic e = Enemies[i];
            if (e.Dead) continue;
            if (Level.RoomAt(e.Pos) != roomIndex) continue;

            e.Awakened = true;
            e.AwakenTimer = 12f;
        }

        // Подкрепление из соседних комнат: только те виды, что тянутся к свету.
        List<Vector2> spawns = Level.RandomFloorPoints(Rng, 3, Player.Pos, 170f);
        int added = 0;
        foreach (Vector2 pos in spawns)
        {
            if (added >= 2) break;
            EnemyLogic spawn = EnemyLogic.Create(EnemyKind.MiniSlime, pos, Depth, Rng);
            spawn.Awakened = true;
            spawn.AwakenTimer = 12f;
            Enemies.Add(spawn);
            added++;
        }
    }

    private void SpawnEnemies()
    {
        if (Level.IsBoss)
        {
            Vector2 bossPos = Level.ExitPos + new Vector2(0f, 30f);
            Enemies.Add(EnemyLogic.Create(EnemyKind.Boss, bossPos, Depth, Rng));

            // Эскорт берётся из пула темы, а не из фиксированной пары.
            List<EnemyKind> escortPool = LevelThemes.EnemyPool(Depth);
            if (escortPool.Count == 0) escortPool.Add(EnemyKind.Knight);
            List<Vector2> escortPoints = Level.RandomFloorPoints(Rng, 5, Level.Spawn, 140f);
            foreach (Vector2 p in escortPoints)
            {
                Enemies.Add(EnemyLogic.Create(Rng.Pick(escortPool), p, Depth, Rng));
            }

            Flash(Level.Colors.ExitOpen, 0.35f);
            return;
        }

int budget = LevelThemes.EnemyBudget(Depth);

        // Враги раскладываются по комнатам, а не сэмплятся по всему
    // полу. Раньше точка выпадала где угодно, и враг появлялся прямо
        // в коридоре шириной в тайл: его было видно с двух сторон и
        // обойти его в проходе было нечем. Теперь у каждой комнаты своя
    // доля, и роль комнаты на неё влияет.
        //
  // Ниша - это не боевая комната, в ней врага нет вовсе. Тупик с
        // находкой тоже пуст: заглянуть в него стоит, а драться там не
        // за что. Арена, наоборот, получает заметно больше остальных -
        // это единственная комната, где драка задумана.
     int totalWeight = 0;
    foreach (RoomRect room in Level.Rooms) totalWeight += RoomEnemyWeight(room);

        foreach (RoomRect room in Level.Rooms)
        {
int weight = RoomEnemyWeight(room);
        if (weight <= 0) continue;

         int share = Math.Max(1, budget * weight / Math.Max(1, totalWeight));

// maxDist намеренно не задан. Там стоит "должно быть не
            // дальше", и ноль означал бы "должно быть ровно в точке
            // избегания": сэмпл отбраковывался целиком, и этаж выходил
            // вовсе без врагов. Параметр называется через near и
   // nearRadius именно для этого случая.
      List<Vector2> spots = Level.RandomFloorPoints(Rng, share + 4,
   Level.Spawn, 60f, near: room.CenterPx, nearRadius: radiusLimit(room));

            int placed = 0;
 foreach (Vector2 p in spots)
            {
   if (placed >= share) break;
    if (!InsideRoom(room, p)) continue;

     Enemies.Add(EnemyLogic.Create(PickKind(), p, Depth, Rng));
     placed++;
       }
        }
    }

    /// <summary>
    /// Вклад комнаты в число врагов на этаже.
    ///
    /// Вес - доля от общего числа, а не количество: так при одной и той
    /// же сумме арена забирает себе заметную часть, а клад и ниша
 /// не занимают её вовсе.
    ///
    /// Особые комнаты платят сами: в зале кристалла драки нет - там
    /// награда, а в испытании волна поднимается по входу. Если бы обе
    /// комнаты получали обычную долю, элиты волны стояли бы рядом с
    /// обычными обитателями, и игрок получил бы двойную толпу.
    /// </summary>
    private static int RoomEnemyWeight(RoomRect room) => room.Kind switch
    {
        RoomKind.Nook => 0,
        RoomKind.Cache => 0,
        RoomKind.CrystalShrine => 0,
        RoomKind.Trial => 0,
  RoomKind.Arena => 3,
  _ => 1 + Math.Clamp(room.Area / 90, 0, 2),
    };

    /// <summary>
    /// Насколько далеко от центра комнаты ищется место для врага.
    ///
    /// Ограничение нужно, чтобы враг не встал в дверях между комнатами:
    /// сэмпл по всей карте возвращал точки где угодно, и соседние
    /// комнаты делили одного врага пополам.
    /// </summary>
    private static float radiusLimit(RoomRect room)
        => MathF.Min(room.W, room.H) * Level.TileSize * 0.5f - 4f;

    private static bool InsideRoom(RoomRect room, Vector2 p)
        => room.Contains((int)MathF.Floor(p.X / Level.TileSize),
              (int)MathF.Floor(p.Y / Level.TileSize));

    /// <summary>
    /// Выбор вида врага. Пул задаёт тема пещеры, но сложность всё равно растёт
    /// с глубиной: новые виды открываются только там, где это уже можно пережить.
    /// </summary>
    private EnemyKind PickKind()
    {
        List<EnemyKind> pool = LevelThemes.EnemyPool(Depth);
        // Вес стрелков задан пулом региона; повторное добавление превращало
        // каждую вторую цель катакомб в Дозорного уже с седьмой глубины.
        return Rng.Pick(pool);
    }

    public void AnnounceSpell(SpellDef def, bool fusion)
    {
        SpellAnnouncement = def.Name;
        SpellTimer = 1.1f;
        SpellColor = def.Color;
        SpellFusion = fusion;
    }

    /// <summary>
    /// Вспышка кадра. Более слабая вспышка игнорируется: иначе слабый урон
    /// поверх сильного перебивал бы его своим экраном.
    /// </summary>
    public void Flash(Color color, float amount)
    {
        if (amount <= FlashAmount) return;
        FlashColor = color;
        FlashAmount = MathF.Min(0.55f, amount);
    }

public void SpawnPickup(PickupKind kind, Vector2 pos, float value)
    {
        SpawnPickup(kind, pos, value, false);
    }

    /// <summary>
    /// Кладётся огонёк.
    ///
    /// Постоянные не исчезают: так заводится находка в тупике, до
    /// которой есть смысл дойти. Давно мигающие огоньки с таймером
    /// для этого не годились - за двадцать секунд обхода этажа они
    /// успевали бы потухнуть раньше, чем игрок туда доберётся.
    /// </summary>
    public void SpawnPickup(PickupKind kind, Vector2 pos, float value, bool permanent)
    {
   Pickups.Add(new Pickup
  {
     Pos = pos,
         Vel = permanent ? Vector2.Zero : Rng.InsideCircle(46f),
         Kind = kind,
        Value = value,
            Wave = Rng.Range(0f, GameMath.Tau),
         Permanent = permanent,
    });
    }

    /// <summary>
    /// Клад в тупиках.
    ///
    /// По одной находке на комнату с кладом, вид выбирается на месте:
    /// что именно лежит в тупике, должно зависеть от глубины, а не от
    /// одного броска. На глубоких этажах полезнее здоровье, на ранних -
///     опыт, потому что там врагов мало и нехватка опыта чувствуется
    /// сильнее всего.
    /// </summary>
    private void SpawnCaches()
    {
        foreach (RoomRect room in Level.Rooms)
        {
            if (room.Kind != RoomKind.Cache) continue;

            Vector2 pos = room.CenterPx;
  if (Level.SolidAt(pos)) continue;

            PickupKind kind = Rng.Chance(0.3f)
           ? PickupKind.Health
         : PickupKind.Xp;

       float value = kind == PickupKind.Health
        ? 18f + Depth * 3f
              : 8f + Depth * 2f;

   SpawnPickup(kind, pos, value, permanent: true);
        }
    }

    /// <summary>
    /// Находка в зале кристалла, когда маяка в нём нет.
    ///
    /// У Самурая класс слепой и кристаллов на уровне вовсе - зал остался
    /// бы пустой комнатой, за которую нечем было бы платить. Поэтому, если
    /// в зале не оказалось кристалла, туда кладётся постоянная находка,
    /// как в тупик: заходить всё равно стоит, иначе роль комнаты
    /// обесценивается для одного класса из четырёх.
    /// </summary>
    private void SpawnShrineFinds()
    {
        if (Level.IsBoss) return;

        for (int i = 0; i < Level.Rooms.Count; i++)
        {
            if (Level.Rooms[i].Kind != RoomKind.CrystalShrine) continue;

            bool hasCrystal = false;
            foreach (Crystal c in Crystals)
            {
                if (c.RoomIndex != i) continue;
                hasCrystal = true;
                break;
            }

            if (hasCrystal) continue;

            Vector2 pos = Level.Rooms[i].CenterPx;
            if (Level.SolidAt(pos)) continue;

            PickupKind kind = Rng.Chance(0.5f) ? PickupKind.Xp : PickupKind.Health;
            float value = kind == PickupKind.Health
                ? 20f + Depth * 3f
                : 10f + Depth * 3f;

            SpawnPickup(kind, pos, value, permanent: true);
        }
    }

    /// <summary>
    /// Начисление опыта. Уровней может быть несколько за раз, поэтому цикл,
    /// а не одна проверка. Больше четырёх выборов карт за раз не копится:
    /// иначе на сильном враге игроку пришлось бы выбирать десяток раз
    /// подряд, не выходя из боя.
    /// </summary>
    public void GainXp(float amount)
    {
        Player.Xp += amount * Player.XpMul;
while (Player.Xp >= Player.XpToNextLevel && PendingLevelUps < 4)
        {
            Player.Xp -= Player.XpToNextLevel;
      Player.Level++;
      PendingLevelUps++;

    // Звук уровня - на первой ступени только. При четырёх подряд
            // полученных уровнях он иначе превратится в трель.
     if (PendingLevelUps == 1) AudioHooks.LevelUp?.Invoke();
        }
    }

    /// <summary>
    /// Испытание: волна по входу в комнату и награда за зачистку.
    ///
    /// Вызывается каждый кадр после врагов, чтобы убитые в этом же кадре
    /// уже числились мёртвыми. Проверка дешёвая - одно положение игрока
    /// и, пока волна идёт, обход списка в три-шесть врагов.
    /// </summary>
    private void UpdateTrial()
    {
        if (TrialWave.Count == 0)
        {
            int room = Level.RoomAt(Player.Pos);
            if (room >= 0 && Level.Rooms[room].Kind == RoomKind.Trial
                && TrialStarted.Add(room))
            {
                StartTrial(room);
            }

            return;
        }

        for (int i = 0; i < TrialWave.Count; i++)
        {
            if (!TrialWave[i].Dead) return;
        }

        // Волна зачищена. Список очищается до награды: иначе следующий
        // кадр выдал бы её повторно, а повторного входа в комнату и так
        // не будет - волна там поднялась один раз.
        TrialWave.Clear();
        GrantTrialReward();
    }

    /// <summary>
    /// Поднять волну испытания по входу в комнату.
    ///
    /// Элиты крепче и злее обычных врагов того же вида, но помечены
    /// CountsForClear = false: испытание опционально, и выход не должен
    /// ждать игрока, который заходил в зал лишь посмотреть. Зато за
    /// зачистку волны выдаётся награда - только она и делает комнату
    /// посещаемой.
    /// </summary>
    private void StartTrial(int roomIndex)
    {
        RoomRect room = Level.Rooms[roomIndex];

        int count = Math.Clamp(3 + Depth / 4, 3, 6);
        List<EnemyKind> pool = LevelThemes.EnemyPool(Depth);
        if (pool.Count == 0) pool.Add(EnemyKind.Slime);

        List<Vector2> spots = Level.RandomFloorPoints(Rng, count, Player.Pos, 55f,
            near: room.CenterPx, nearRadius: radiusLimit(room));

        foreach (Vector2 pos in spots)
        {
            if (TrialWave.Count >= count) break;
            if (!InsideRoom(room, pos)) continue;

            EnemyLogic e = MakeTrialElite(pos, pool);
            TrialWave.Add(e);
            Enemies.Add(e);
        }

        // Страховка: если в комнате не нашлось свободной точки (вся
        // площадь занята колоннами и мусором), волна встаёт в центр.
        // Испытание без врагов превратилось бы в комнату, которая
        // врёт своим названием.
        if (TrialWave.Count == 0)
        {
            EnemyLogic e = MakeTrialElite(room.CenterPx, pool);
            TrialWave.Add(e);
            Enemies.Add(e);
        }

        Banner = "ИСПЫТАНИЕ";
        BannerTimer = 1.6f;
        Flash(Palette.Danger, 0.4f);
        Camera.Add(4f);
        AudioHooks.Telegraph?.Invoke();

        Effects.Ring(room.CenterPx, MathF.Min(room.W, room.H) * Level.TileSize * 0.5f,
            Palette.Danger, 0.9f, 3f);
    }

    /// <summary>Сделать элиту испытания: усиленный враг с флагом волны.</summary>
    private EnemyLogic MakeTrialElite(Vector2 pos, List<EnemyKind> pool)
    {
        EnemyLogic e = EnemyLogic.Create(Rng.Pick(pool), pos, Depth, Rng);

        // Усиление - по процентам от уже посчитанных под глубину значений,
        // а не фиксированное: на четырнадцатой глубине плюс пять к урону
        // означал бы не элиту, а поднять ей здоровье второй раз.
        e.MaxHp *= 1.45f;
        e.Hp = e.MaxHp;
        e.ContactDamage *= 1.2f;
        e.Speed *= 1.08f;

        e.CountsForClear = false;
        e.TrialElite = true;
        e.Awakened = true;
        e.AwakenTimer = 60f;
        return e;
    }

    /// <summary>
    /// Награда за зачистку испытания: лечение плюс выбор карты.
    ///
    /// Лечение ставится первым и не зависит от потолка карт: даже если
    /// четыре выбора уже копятся, за пройденную драку игрок что-то
    /// получает всегда.
    /// </summary>
    private void GrantTrialReward()
    {
        Banner = "ИСПЫТАНИЕ ПРОЙДЕНО";
        BannerTimer = 2.4f;

        Color c = Palette.ExitOpen;
        Effects.Ring(Player.Pos, 70f, c, 0.9f, 3f);
        Effects.Burst(Player.Pos, c, 26, 160f, 3f, 0.6f);
        Flash(c, 0.45f);
        Camera.Add(5f);

        Player.Heal(18f + Depth * 2.5f);
        GrantCardChoice();
    }

    /// <summary>
    /// Один шаг мира.
    ///
    /// Порядок здесь неочевиден и его нельзя менять местами:
    /// сначала прицел, потом зарядка кристалла (она гасит движение), потом
    /// игрок, потом враги, потом снаряды, и только в конце следы стрелка.
    /// Снаряды после врагов нужны, чтобы подрывная стрела взрывалась уже по
    /// обновлённым позициям.
    /// </summary>
    public void StepPlaying(float dt)
    {
        if (!Player.Alive)
        {
            Player.DeathTimer += dt;
            if (Player.DeathTimer < dt * 1.5f)
            {
                Effects.Burst(Player.Pos, Palette.Rgb(120, 240, 255), 40, 170f, 3.5f, 0.7f);
                Effects.Ring(Player.Pos, 60f, Palette.Rgb(120, 240, 255), 0.7f, 3f);
                Flash(Palette.Danger, 0.5f);
                Camera.Add(7f);
            }

            if (Player.DeathTimer > 1.3f)
            {
                State = GameState.GameOver;
                BannerTimer = SpellTimer = 0f;
            }
            Effects.Update(dt, this);
            return;
        }

        Elapsed += dt;

        UpdateAim();

        // Пока идёт зарядка кристалла, игрок стоит на месте. Сужающийся
        // свет - это и есть цена, которую платишь за решение постоять.
        if (ChargeActive) Player.Vel = Vector2.Zero;

        UpdateCrystals(dt);
        UpdatePendingHits(dt);

        for (int i = 0; i < Enemies.Count; i++)
        {
            Enemies[i].Update(this, dt);
        }

        for (int i = Projectiles.Count - 1; i >= 0; i--)
        {
            Projectile pr = Projectiles[i];
            CombatUtil.UpdateProjectile(this, pr, dt);
            if (pr.Dead) Projectiles.RemoveAt(i);
        }

        for (int i = Pickups.Count - 1; i >= 0; i--)
        {
            Pickup pk = Pickups[i];
            pk.Update(dt, Player.Pos, 40f);
            if (!pk.Dead && Vector2.Distance(pk.Pos, Player.Pos) < Player.Radius + 5f)
            {
                Collect(pk);
                pk.Dead = true;
            }

            if (pk.Dead) Pickups.RemoveAt(i);
        }

        for (int i = Enemies.Count - 1; i >= 0; i--)
        {
            EnemyLogic e = Enemies[i];
            if (e.Dead && e.DeathTimer <= 0f) Enemies.RemoveAt(i);
        }

        // Следы, зоны и отложенные удары. В старой версии это вызывалось
        // только в дуэли, поэтому в одиночной игре следы стрелка никогда не
        // старели, зоны не тикали, а «ПРИЗРАК» наносил урон через раз.
        ArrowSystems.Update(this, dt);

        // Запас кадра за границу уровня: он нужен, чтобы был виден переход
        // к темноте за внешней стеной. Без него камера упиралась ровно в
        // край карты, и стена обрывалась линией на краю экрана.
        Camera.Follow(Player.Pos, ViewSize, Level.PixelSize, dt,
            overscan: Level.BorderPixels);

        // Отметка посещённой комнаты. Делается здесь, раз в кадр, по
        // позиции игрока: заход в новую комнату - единственный честный
        // источник «я тут был», и никакой свет его не заменяет. Проверка
        // дешёвая - линейный поиск по числу комнат (до 16) плюс набор.
        int here = Level.RoomAt(Player.Pos);
        if (here >= 0) Level.VisitRoom(here,Player.Class!=PlayerClass.Samurai);

        // Эффекты тоже наносят урон. Детонации и аура должны завершиться до
        // наград и портала: иначе смертельный удар мог прийти уже после Victory.
        Effects.Update(dt, this);
        if (Player.Alive) Player.UpdateBurnAura(this, dt);

        // Испытание - после врагов, чтобы смерть волны в этом же кадре
        // уже считалась, и до проверки выхода: награда выдаётся раньше,
        // чем игрок увидит следствие очистки этажа.
        UpdateTrial();
        CheckLevelState();
    }

    /// <summary>Игровое время кадра; таймер hit-stop считает обычное время.</summary>
    public float WorldDelta(float dt) => HitStopTimer > 0f ? dt * 0.08f : dt;

    /// <summary>Шаг мира для изолированных проверок; полный игровой кадр вызывает Step.</summary>
    public void Update(float dt) => Update(dt, WorldDelta(dt));

    private void Update(float dt, float worldDt)
    {
        Time += dt;

        // Хит-стоп: на долю секунды мир идёт почти остановленно. Такой
        // удар читается телом - но только сильные события его ставят,
        // иначе залп стрелка превратился бы в постоянную залипку.
        if (HitStopTimer > 0f)
        {
            HitStopTimer -= dt;
        }

        if (State == GameState.Playing) StepPlaying(worldDt);
        else Effects.Update(worldDt, this);
        Camera.Update(dt);

        FlashAmount = MathF.Max(0f, FlashAmount - dt * 2.2f);
        SpellTimer = MathF.Max(0f, SpellTimer - dt);
        BannerTimer = MathF.Max(0f, BannerTimer - dt);
    }

    /// <summary>
    /// Отложенные удары «ПРИЗРАКА». Ищут врага по идентификатору, а не по
    /// позиции: враг мог умереть или уйти, и урон должен уйти туда же,
    /// куда целилась стрела, а не в того, кто оказался рядом.
    /// </summary>
    private void UpdatePendingHits(float dt)
    {
        for (int i = PendingHits.Count - 1; i >= 0; i--)
        {
            PendingHit h = PendingHits[i];
            h.Life -= dt;
            if (h.Life > 0f)
            {
                PendingHits[i] = h;
                continue;
            }

            PendingHits.RemoveAt(i);

            EnemyLogic? target = null;
            for (int e = 0; e < Enemies.Count; e++)
            {
                if (Enemies[e].Id != h.EnemyId) continue;
                target = Enemies[e];
                break;
            }

            if (target is null || target.Dead || target.Intangible) continue;

            if (h.Shooter is not null)
            {
                CombatUtil.HitFrom(this, h.Shooter, target, h.Damage, h.From,
                    h.Knockback, h.Stun, h.Slow, h.Element, h.CriticalResolved);
            }
            else
            {
                CombatUtil.Hit(this, target, h.Damage, h.From, h.Knockback, h.Stun, h.Slow, h.Element, h.CriticalResolved);
            }

            Effects.Burst(target.Pos, h.Color, 5, 70f, 2.2f, 0.25f);
        }
    }

    /// <summary>
    /// Прицел.
    ///
    /// В автоматическом режиме цель выбирается сама, в мягком захвате -
    /// только если цель рядом с курсором, иначе берётся направление на мышь.
    /// Замыкание круга проверяется через LineClear: иначе прицел
    /// цеплялся бы к врагу за стеной.
    /// </summary>
    private void UpdateAim()
    {
        LockedTarget = null;
        PlayerLogic p = Player;

        if (Aim == AimMode.AutoTarget)
        {
            EnemyLogic? auto = FindTargetEnemy(240f, GameMath.Tau, 0f);
            if (auto is not null)
            {
                p.AimAngle = GameMath.AngleOf(auto.Pos - p.Pos);
                LockedTarget = auto;
            }

            return;
        }

        if (!MouseInside) return;

        Vector2 toMouse = MouseWorld - p.Pos;
        if (toMouse.LengthSquared() < 16f) return;
        float mouseAngle = GameMath.AngleOf(toMouse);

        if (Aim == AimMode.MouseSoftLock && AutoAimDegrees > 0f)
        {
            EnemyLogic? target = FindTargetEnemy(320f, AutoAimDegrees * GameMath.DegToRad, mouseAngle);
            if (target is not null)
            {
                p.AimAngle = GameMath.AngleOf(target.Pos - p.Pos);
                LockedTarget = target;
                return;
            }
        }

        p.AimAngle = mouseAngle;
    }

    /// <summary>
    /// Поиск цели: ближайшая живая цель в конусе и по прямой видимости.
    /// Дистанция меньше 4 отбрасывается - иначе прицел липнет к врагу,
    /// через которого игрок уже прошёл.
    ///
    /// Открытый метод: цель ищет не только прицел, но и сущности, которым
    /// нужно взять ближайшего врага (пороги, рикошеты, подсказки боя).
    /// </summary>
    public EnemyLogic? FindTargetEnemy(float range, float coneRad, float centerAngle)
    {
        EnemyLogic? best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < Enemies.Count; i++)
        {
            EnemyLogic e = Enemies[i];
            if (e.Dead || e.Intangible) continue;
            Vector2 d = e.Pos - Player.Pos;
            float dist = d.Length();
            if (dist < 4f || dist > range) continue;
            if (coneRad < GameMath.Tau)
            {
                float angle = GameMath.AngleOf(d);
                float diff = MathF.Abs(MathF.Atan2(MathF.Sin(angle - centerAngle), MathF.Cos(angle - centerAngle)));
                if (diff > coneRad) continue;
            }

            if (!Level.LineClear(Player.Pos, e.Pos)) continue;
            if (dist >= bestDist) continue;
            bestDist = dist;
            best = e;
        }

        return best;
    }

private void Collect(Pickup pk)
 {
        Color c = Pickup.KindColor(pk.Kind);
      Effects.Burst(pk.Pos, c, 5, 50f, 2f, 0.25f);

        // Подбор звучит по типу: опыт, мана и здоровье отличаются,
        // и по звуку видно, что именно подобралось, не глядя на эффект.
        AudioHooks.Pickup?.Invoke(pk.Kind);

        switch (pk.Kind)
        {
            case PickupKind.Xp:
                GainXp(pk.Value);
                break;
            case PickupKind.Mana:
                Player.AddMana(pk.Value);
                break;
            default:
                Player.Heal(pk.Value);
                break;
        }
    }

    /// <summary>
    /// Проверка состояния уровня: открылся ли выход и не дошёл ли игрок до него.
    ///
    /// Условие зачистки разное для арены и обычного этажа: на арене важен
    /// только босс, и падать с мелочью нельзя.
    /// </summary>
    private void CheckLevelState()
    {
        // Смертельный удар в этом кадре имеет приоритет над входом в портал.
        if (!Player.Alive) return;
        bool cleared = Level.IsBoss ? Boss is null : EnemiesLeft == 0;
        if (cleared && !Level.ExitOpen)
        {
            Level.ExitOpen = true;
            Banner = Level.IsBoss ? "ПУТЬ ОТКРЫТ" : "УРОВЕНЬ ЗАЧИЩЕН";
            BannerTimer = 2f;
            Effects.Ring(Level.ExitPos, 40f, Palette.ExitOpen, 0.8f, 2f);
        }

        if (Level.ExitOpen && Vector2.Distance(Player.Pos, Level.ExitPos) < 15f)
        {
            Descend();
        }
    }

    /// <summary>
    /// Спуск на следующую глубину.
    ///
    /// Перед новым уровнем мана восполняется полностью и даётся секунда
    /// неуязвимости: иначе игрок входил бы на новый этаж уже под уроном
    /// от спавнившихся врагов.
    /// </summary>
public void Descend()
    {
        if (State != GameState.Playing || !Player.Alive) return;
        bool sealRest=Depth is 5 or 10 && Level.IsBoss && EnemiesLeft==0;

        // Звук перехода: спуск на новую глубину должен быть слышен,
        // иначе смена уровня выглядит как обычный кадр боя.
      AudioHooks.Portal?.Invoke();

        if (Depth >= FinalDepth)
     {
            State = GameState.Victory;
             BannerTimer = SpellTimer = 0f;
   AudioHooks.Victory?.Invoke();
            return;
        }

        Depth++;
        BuildLevel();
        Player.Mana = Player.MaxMana;
        if(sealRest)
        {
            Player.Heal(MathF.Max(0,Player.MaxHp*.7f-Player.Hp));
            Player.Tension=Player.TensionMax;
            Player.Samurai.RestAtSeal();
        }
        Player.Invuln = 1f;
        Banner = Level.IsBoss ? $"ГЛУБИНА {Depth} — СТРАЖ" : $"ГЛУБИНА {Depth}";
        if(sealRest)Banner=$"ГЛУБИНА {Depth} — ПЕЧАТЬ СНЯТА";
        BannerTimer = 2.4f;
        Flash(Palette.ExitOpen, 0.4f);
    }
}
