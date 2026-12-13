using System.Numerics;
using AetherSequence.Audio;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Simulation;
using AetherSequence.World;
using Color = Godot.Color;

// Nullable включается точечно, как у PlayerLogic: проект перенесён
// дословно и отключил его ради старого шума, а здесь без него
// компилятор ругается на необязательные ссылки в полях ультимейта.
#nullable enable

namespace AetherSequence.Entities.Samurai;

/// <summary>
/// Боевой класс «Самурай»: рывок-рассечение, цепочка, Дыхание,
/// ультимейт и эхолокация.
///
/// Живёт в игровой логике без узлов Godot - ровно как <c>ArcherCombat</c>
/// и <c>PlayerLogic.UpdateBow</c>. Благодаря этому всё поведение
/// проверяется headless-тестами, а узлы только рисуют состояние.
///
/// Урон идёт через общий <see cref="CombatUtil.HitFrom"/>, перемещение -
/// через общий <see cref="Level.Move"/>, геометрия - через
/// <see cref="Level.LineClear"/> и <see cref="Level.RayLength"/>. Своих
/// систем столкновений и урона здесь нет и не появится.
/// </summary>
internal sealed class SamuraiLogic
{
    // --- Состояние.

    public SamuraiState State { get; private set; } = SamuraiState.Ready;

    /// <summary>Сколько осталось времени в текущем состоянии, секунды.</summary>
    private float StateTimer;

    /// <summary>Сколько рывков подряд в текущей цепочке.</summary>
    public int ChainCount;

    /// <summary>Попадал ли последний рывок. Показывает окно продолжения в интерфейсе.</summary>
    public bool ChainOpen => State == SamuraiState.ChainWindow;

    /// <summary>
    /// Сколько осталось окна продолжения, секунды.
    ///
    /// Отдаётся наружу для шкалы в интерфейсе. Именно остаток, а не
    /// «окно открыто»: игрок должен видеть, сколько ещё есть времени,
    /// иначе короткое окно неотличимо от мгновенного.
    /// </summary>
    public float ChainWindowLeft => State == SamuraiState.ChainWindow ? StateTimer : 0f;

    /// <summary>
    /// Прячет ли логика перемещение у обычного движения игрока.
    ///
    /// На рывке и внутри ультимейта скорость считает здесь, а не
    /// <c>PlayerLogic.Update</c>: две скорости на одном шаге разъехались бы
    /// и игрок летел бы вдвое быстрее задуманного.
    /// </summary>
    public bool DrivesMovement => State is SamuraiState.Dashing or SamuraiState.Ultimate;
    /// <summary>Read-only facing for the active slash animation.</summary>
    public Vector2 DashFacing => DashDir;
    /// <summary>Прогресс рассечения для рисования; не использует таймер обычного рывка.</summary>
    public float DashProgress => GameMath.Clamp01(DashElapsed / SamuraiTuning.DashTime);

    // --- Дыхание.

    public float Breath { get; private set; }

    /// <summary>
    /// Дыхание зафиксировано на максимуме, пока открыто окно ультимейта.
    ///
    /// Отдельно от значения: проверка «Дыхание равно 100» не должна была бы
    /// запускать окно заново каждый кадр.
    /// </summary>
    private bool BreathPinned;

    /// <summary>Сколько осталось времени нажать ультимейт, секунды.</summary>
    public float UltReadyLeft;

    /// <summary>Дыхание сейчас можно применить как ультимейт.</summary>
    public bool UltReady => State == SamuraiState.UltimateReady;

    /// <summary>Только что кончилось окно ультимейта - короткая вспышка в интерфейсе.</summary>
    public float UltLostFlash;

    // --- Рывок.

    private Vector2 DashDir;

    /// <summary>
    /// Сколько секунд рывок уже идёт.
    /// </summary>
    private float DashElapsed;

    /// <summary>
    /// Постоянная скорость рывка, пиксели в секунду.
    ///
    /// Считается один раз при старте из «дальность / время». Раньше
    /// скорость пересчитывалась каждый кадр от остатка хода, и рывок
 /// тихо терял больше половины дальности: за 0.16 секунды он проходил
    /// 127 пикселей вместо 190, потому что к последнему кадру «осталось»
  /// почти три четверти пути, а следовавшая из них скорость была вдвое
    /// меньше начальной.
    /// </summary>
    private float DashSpeed;

    /// <summary>
    /// Всего целей задето текущим рывком.
    ///
    /// Суммируется по кадрам. Раньше итог брался из последнего кадра
    /// рывка, а к его концу цель оставалась позади: попадание
    /// засчитывалось как промах, и цепочка не открывалась никогда.
 /// </summary>
    private int DashTotalHits;

    /// <summary>С какой позиции рывок начался.</summary>
    private Vector2 DashStart;

    /// <summary>
    /// Идентификаторы врагов, которых этот рывок уже задел.
    ///
    /// Именно идентификаторы, а не позиции: враг мог сдвинуться внутри
    /// рывка, и по позиции он считался бы целью второй раз.
    /// </summary>
    private readonly HashSet<int> DashHits = new();

    /// <summary>Сколько целей задел последний рывок - для интерфейса.</summary>
    public int LastDashTargets;

    /// <summary>Последний рывок попал. Короткая вспышка обратной связи.</summary>
    public float HitFlash;

    /// <summary>Последний рывок промахнулся. Тоже со вспышкой, но красной.</summary>
    public float MissFlash;

    // --- Ультимейт.

    private int UltHitsLeft;

    /// <summary>Сколько секунд до следующего удара ультимейта.</summary>
    private float UltTimer;

    /// <summary>Цели, по которым ультимейт уже бил.</summary>
    private readonly HashSet<int> UltVisited = new();

    /// <summary>Сколько ударов ультимейта уже легло на одну цель.</summary>
    private readonly Dictionary<int, int> UltPerTarget = new();

    /// <summary>Ударов ультимейта нанесено. Показывается баннером.</summary>
    public int UltHitsDone;

    // --- Эхо пустоты.

    /// <summary>Осталось перезарядки эха, секунды.</summary>
    public float EchoCooldownLeft;

    /// <summary>Идёт ли сейчас волна.</summary>
    public bool EchoActive;

    /// <summary>Точка, от которой пошла волна.</summary>
    public Vector2 EchoOrigin;

    /// <summary>Текущий радиус волны, пиксели.</summary>
    public float EchoRadius;

    /// <summary>Осталось времени активной фазы волны, секунды.</summary>
    private float EchoTimer;

    private float EchoPrevRadius;

    /// <summary>Нормализованный прогресс фронта волны, 0..1. Для отрисовки.</summary>
    public float EchoProgress => EchoActive
        ? GameMath.Clamp01(1f - EchoTimer / SamuraiTuning.EchoExpand)
        : 0f;

    // --- Счётчики для интерфейса.

    /// <summary>Врагов нашёл последняя волна. Показывается числом у кольца.</summary>
    public int EchoLastFound;

    /// <summary>Найдено за волну всего - суммируется, пока эхо на перезарядке.</summary>
    public int EchoTotalFound;

    /// <summary>Конструктор берёт стартовое Дыхание.</summary>
    public SamuraiLogic()
    {
        Breath = 0f;
    }

    /// <summary>
    /// Полный сброс. Вызывается при смерти и смене забега.
    ///
    /// Всё, что осталось бы жить после смерти, выглядело бы как зависший
    /// рывок или вечная готовность ультимейта на экране финала.
    /// </summary>
    public void Reset()
    {
        State = SamuraiState.Ready;
        StateTimer = 0f;
        ChainCount = 0;
        Breath = 0f;
        BreathPinned = false;
        UltReadyLeft = 0f;
        UltLostFlash = 0f;

        DashElapsed = 0f;
        DashDir = Vector2.Zero;
        DashStart = Vector2.Zero;
        DashHits.Clear();
        LastDashTargets = 0;

        UltHitsLeft = 0;
        UltTimer = 0f;
        UltHitsDone = 0;
        UltVisited.Clear();
        UltPerTarget.Clear();

        EchoCooldownLeft = 0f;
        EchoActive = false;
        EchoTimer = 0f;
        EchoPrevRadius = 0f;
        EchoRadius = 0f;
        EchoOrigin = Vector2.Zero;
        EchoLastFound = 0;
        EchoTotalFound = 0;

        HitFlash = 0f;
        MissFlash = 0f;
    }

    /// <summary>
    /// Смена комнаты. Дыхание переживает спуск, всё остальное - нет.
    ///
    /// Рывок через границу этажа и волна эха, начатая в прошлой комнате,
    /// физически относятся к старому уровню и должны умереть вместе с ним.
    /// </summary>
    public void OnLevelChanged()
    {
        if (State is SamuraiState.Dashing or SamuraiState.Ultimate or SamuraiState.UltimateEnd)
        {
            State = SamuraiState.Ready;
        }

        DashHits.Clear();
        UltVisited.Clear();
        UltPerTarget.Clear();
        UltHitsDone = 0;

        EchoActive = false;
        EchoTimer = 0f;
        EchoPrevRadius = 0f;
        EchoRadius = 0f;
    }

    /// <summary>
    /// Направление рывка.
    ///
    /// Приоритет: свежий ввод движения, затем угол прицела. Направление
    /// на глаз не берётся ни при каких условиях - рывок в случайную
    /// сторону обиднее всего.
    /// </summary>
    private static Vector2 DashDirection(PlayerLogic p, Vector2 move)
        => move.LengthSquared() > 0.01f
            ? GameMath.Normalized(move)
            : GameMath.FromAngle(p.AimAngle);

    /// <summary>
    /// Шаг боевой машины. Вызывается только для класса «самурай».
    /// </summary>
    public void Update(GameLogic game, SamuraiInput input, float dt)
    {
        PlayerLogic p = game.Player;

        // Все таймеры идут по игровой дельте. Ни одного «минус единица за
        // кадр»: при 30 и при 144 кадрах в секунду класс вёл бы себя
        // по-разному.
        HitFlash = MathF.Max(0f, HitFlash - dt * 4f);
        MissFlash = MathF.Max(0f, MissFlash - dt * 3f);
        UltLostFlash = MathF.Max(0f, UltLostFlash - dt * 2f);
        EchoCooldownLeft = MathF.Max(0f, EchoCooldownLeft - dt);

        switch (State)
        {
            case SamuraiState.Dashing:
                StepDash(game, dt);
                break;

            case SamuraiState.ChainWindow:
                StepChainWindow(game, input, dt);
                break;

            case SamuraiState.Recovery:
                StepTimed(dt, SamuraiState.Ready);
                break;

            case SamuraiState.UltimateReady:
                StepUltimateReady(game, input, dt);
                break;

            case SamuraiState.Ultimate:
                StepUltimate(game, dt);
                break;

            case SamuraiState.UltimateEnd:
                StepTimed(dt, SamuraiState.Ready);
                break;

            default:
                StepReady(game, input, dt);
                break;
        }

        UpdateEcho(game, input, dt);
        UpdateBreath(dt);
    }

    /// <summary>Состояние с просто таймером: отсчитал и перешёл дальше.</summary>
    private void StepTimed(float dt, SamuraiState next)
    {
        StateTimer -= dt;
        if (StateTimer > 0f) return;

        State = next;
        StateTimer = 0f;

        if (next == SamuraiState.Ready) ChainCount = 0;
    }

    /// <summary>Обычное управление: доступен запуск рывка и ультимейта.</summary>
    private void StepReady(GameLogic game, SamuraiInput input, float dt)
    {
        if (input.AttackPressed && game.Player.DashCooldownTimer <= 0f)
        {
            StartDash(game, DashDirection(game.Player, input.Move),
                SamuraiTuning.DashTime, SamuraiTuning.DashDistance);
            return;
        }

        if (input.UltPressed) TryStartUltimate(game);
    }

    /// <summary>
    /// Окно готовности ультимейта.
    ///
    /// Дыхание зафиксировано на 100, поэтому промах не отбирает
    /// возможность, за которую игрок ударил. Рывки при этом доступны -
    /// окно не должно отнимать бой на три с половиной секунды.
    /// </summary>
    private void StepUltimateReady(GameLogic game, SamuraiInput input, float dt)
    {
UltReadyLeft -= dt;
        if (UltReadyLeft <= 0f)
        {
     UltReadyLeft = 0f;
   BreathPinned = false;

    // Ресурс сразу уходит со ста: пока он стоит ровно на сотне, порог
       // «Дыхание полное» срабатывает снова в следующем же кадре и окно
       // открывается бесконечно. Теперь после неудачного окна надо
            // снова набить Дыхание, чтобы ультимейт снова стал готов.
       Breath = SamuraiTuning.BreathMax - 1f;

State = SamuraiState.Ready;
            UltLostFlash = 0.8f;
            return;
        }

        if (input.UltPressed && TryStartUltimate(game)) return;

        if (input.AttackPressed && game.Player.DashCooldownTimer <= 0f)
        {
            StartDash(game, DashDirection(game.Player, input.Move),
                SamuraiTuning.DashTime, SamuraiTuning.DashDistance);
        }
    }

    /// <summary>
    /// Окно продолжения цепочки.
    ///
    /// Цепочка не запускается сама: без повторного нажатия окно тихо
    /// истекает. Никакого буфера ввода - раннее нажатие не должно
    /// запускать рывок спустя произвольное время.
    /// </summary>
    private void StepChainWindow(GameLogic game, SamuraiInput input, float dt)
    {
        if (input.AttackPressed && ChainCount < SamuraiTuning.MaxChain)
        {
            StartDash(game, DashDirection(game.Player, input.Move),
                SamuraiTuning.DashTime, SamuraiTuning.DashDistance);
            return;
        }

        if (input.UltPressed && TryStartUltimate(game)) return;

        StepTimed(dt, SamuraiState.Recovery);
    }

    /// <summary>Начать обычный рывок.</summary>
    private void StartDash(GameLogic game, Vector2 dir, float dashTime, float distance)
    {
        PlayerLogic p = game.Player;

        State = SamuraiState.Dashing;
   DashDir = GameMath.Normalized(dir);
     DashElapsed = 0f;
        DashStart = p.Pos;
        DashDistanceLeft = distance;
        DashSpeed = distance / MathF.Max(0.0001f, dashTime);
    DashTotalHits = 0;

        DashHits.Clear();
        LastDashTargets = 0;
        HitFlash = 0f;
        MissFlash = 0f;

        // Неуязвимость только на активной фазе рывка: между рывками
        // Самурай обычный, иначе класс стал бы вечно неуязвимым.
        p.Invuln = MathF.Max(p.Invuln, SamuraiTuning.DashInvuln);

        p.DashCooldownTimer = p.DashCooldown * p.SpellCooldownMul;

        // Счётчик убийств запоминается до рывка: награда за убийство
        // начисляется по разнице, иначе Самурай получал бы Дыхание за
        // чужие смерти, случившиеся в те же секунды.
        RememberKills(game);

        game.Effects.Ring(p.Pos, 18f, SamuraiColor, 0.25f, 2f);
        AudioHooks.Dash?.Invoke();
    }

    private float DashDistanceLeft;

    /// <summary>
    /// Активная фаза рывка: перемещение и урон по пройденному отрезку.
    /// </summary>
    private void StepDash(GameLogic game, float dt)
    {
PlayerLogic p = game.Player;

   DashElapsed += dt;

     float dashTime = MathF.Max(0.0001f, SamuraiTuning.DashTime);

        // Скорость постоянная, а не «остаток за оставшееся время».
   Vector2 delta = DashDir * DashSpeed * dt;

        // Ограничиваем остаток хода, чтобы рывок не вышел за заданную
        // дальность из-за одного длинного кадра.
        if (delta.Length() > DashDistanceLeft) delta = DashDir * DashDistanceLeft;
        DashDistanceLeft -= delta.Length();

        Vector2 from = p.Pos;

        // Общий метод перемещения: он останавливает у стены ровно так же,
        // как и ходьба, поэтому рывок не проходит сквозь геометрию.
        p.Pos = game.Level.Move(from, delta, p.Radius);
        p.Vel = Vector2.Zero;

        DashTotalHits += ResolveSlash(game, from, p.Pos);

        // След по пути рывка.
        game.Effects.Burst(p.Pos, SamuraiColor, 3, 55f, 1.4f, 0.18f);

    if (DashElapsed >= dashTime || DashDistanceLeft <= 0f)
        {
    FinishDash(game, DashTotalHits);
        }
    }

/// <summary>
    /// Рывок закончился: попадание открывает окно цепочки, промах обрывает.
    /// </summary>
    private void FinishDash(GameLogic game, int hits)
    {
        LastDashTargets = hits;

   if (hits > 0)
        {
    RewardBreathForDash(game, hits);

ChainCount++;
            State = SamuraiState.ChainWindow;
            StateTimer = SamuraiTuning.ChainWindow * game.Player.SamuraiChainMul;
  HitFlash = 1f;
    return;
     }

        // Промах: цепочка обрывается и Дыхание теряется.
        State = SamuraiState.Recovery;
        StateTimer = SamuraiTuning.DashRecovery;
        ChainCount = 0;
        MissFlash = 1f;
   ApplyMissPenalty();
    }

/// <summary>
    /// Штраф за промах.
///
    /// Промах обрывает цепочку и отнимает Дыхание. Штраф стоял 25,
    /// потом его убрали, посчитав наказанием за промах; в темноте
    /// промахи не rarer, а чаще, и без цены цепочка копила Дыхание
    /// рывками вхолостую. Обнуление ниже порога отдельно не
    /// проверяется: при списании 25 и нуле в остатке выходит то же
    /// самое.
    ///
    /// Метод оставлен на месте, а не удалён, потому что вызывается из
    /// одного места и появление нового штрафа не должно требовать
    /// правок в вызывающем коде.
    /// </summary>
    private void ApplyMissPenalty()
    {
        // Пока окно ультимейта открыто, ресурс закреплён на сотне, и
    // UpdateBreath вернёт его туда в том же кадре. Списывать в этот
        // момент нечего: промах обрывает цепочку, а Дыхание и так
        // полное и достанется следующему попаданию.
      if (BreathPinned) return;

        Breath = MathF.Max(0f, Breath - SamuraiTuning.BreathOnMiss);
    }

    /// <summary>
    /// Урон по отрезку рывка.
    ///
    /// Цель задевается один раз за рывок: попадание нескольких целей
    /// засчитывается по идентификатору, а не по пересечению в кадре.
    /// </summary>
    private int ResolveSlash(GameLogic game, Vector2 from, Vector2 to)
    {
        PlayerLogic p = game.Player;
        int count = 0;

for (int i = 0; i < game.Enemies.Count; i++)
      {
            EnemyLogic e = game.Enemies[i];
  if (e.Dead || e.Intangible) continue;

    // Расстояние проверяется ПЕРВЫМ. Раньше здесь сначала стояло
     // запоминание цели, и враг «тратился» на первом кадре рывка,
   // когда до него ещё было полпещеры: урон не наносился, а
  // засчитывался как попадание.
float d = CombatUtil.DistToSegment(e.Pos, from, to);
            if (d > SamuraiTuning.SlashWidth * game.Player.SamuraiWidthMul + e.Radius + SamuraiTuning.SlashPadding) continue;

            // И только реально задетое попадание попадает в список.
            if (!DashHits.Add(e.Id)) continue;

ApplySlashDamage(game, e, SamuraiTuning.BaseDamage, from);
            count++;
        }

        return count;
    }

    /// <summary>
    /// Один удар рассечения: общий урон игры, критический удар и эффект.
    /// </summary>
    private void ApplySlashDamage(GameLogic game, EnemyLogic e, float damage, Vector2 from)
    {
        PlayerLogic p = game.Player;

        CombatUtil.HitFrom(game, p, e, damage * p.DamageMultiplier, from,
            SamuraiTuning.Knockback, SamuraiTuning.Stun, 0f, Element.Neutral);

        game.Effects.Burst(e.Pos, SamuraiColor, 7, 110f, 2.4f, 0.28f);
    }

/// <summary>
    /// Дыхание за попадания всего рывка.
    ///
 /// Считается один раз, в момент его окончания. Раньше награда
    /// выдавалась в каждом кадре, где кто-то попал под клинок, и пять
  /// целей вдоль одного рывка давали пять отдельных наград вместо
    /// одной за все пять - потолок не помогал.
    /// </summary>
    private void RewardBreathForDash(GameLogic game, int targets)
    {
        float gain = SamuraiTuning.BreathOnHit
    + SamuraiTuning.BreathPerExtra * (targets - 1);
 Breath = MathF.Min(SamuraiTuning.BreathMax, Breath + MathF.Min(gain, SamuraiTuning.BreathPerDashCap) * game.Player.SamuraiBreathMul);

  // За убийство - отдельно и тоже не больше одного раза за смерть:
        // враг мог умереть только от этого удара.
        if (game.Kills > _killsBeforeDash)
   {
   Breath = MathF.Min(SamuraiTuning.BreathMax,
      Breath + SamuraiTuning.BreathOnKill * (game.Kills - _killsBeforeDash));
        }
    }

    private int _killsBeforeDash;

    /// <summary>Запомнить счётчик убийств перед рывком.</summary>
    private void RememberKills(GameLogic game) => _killsBeforeDash = game.Kills;

    // --- Дыхание.

    /// <summary>
    /// Убывание и вход в окно готовности.
    ///
    /// Проверка «Дыхание полное и окно ещё не открыто» - обязательное
    /// условие: без него окно перезапускалось бы каждый кадр, пока
    /// значение стоит на сотне, и игрок никогда его не терял бы.
    /// </summary>
/// <summary>
    /// Порог готовности ультимейта и фиксация Дыхания.
    ///
    /// Убывания здесь нет: Дыхание не испаряется и держится, пока
    /// игрок его не потратит. Раньше ресурс таял на 2 в секунду, и
    /// цепочка из трёх рывков подряд почти никогда не приводила к
    /// ультимейту - а именно цепочка ради него и сделана.
    /// </summary>
    private void UpdateBreath(float dt)
    {
        if (BreathPinned)
        {
            Breath = SamuraiTuning.BreathMax;
      return;
        }

        // Порог проверяется ДО всего остального, иначе окно не
        // открылось бы никогда: ресурс, дошедший ровно до сотни, падал
        // бы вниз и условие «не меньше ста» переставало выполняться.
        if (Breath < SamuraiTuning.BreathMax) return;

        Breath = SamuraiTuning.BreathMax;
        BreathPinned = true;
        UltReadyLeft = SamuraiTuning.UltReadyWindow;
        State = SamuraiState.UltimateReady;
        AudioHooks.LevelUp?.Invoke();
    }

    // --- Ультимейт.

    /// <summary>
    /// Попытка применить ультимейт.
    ///
    /// Без доступной цели ресурс не тратится: игрок не должен терять
    /// полное Дыхание, нажав кнопку в пустой комнате.
    /// </summary>
    private bool TryStartUltimate(GameLogic game)
    {
        if (!BreathPinned || Breath < SamuraiTuning.BreathMax) return false;

        EnemyLogic? first = PickUltimateTarget(game);
        if (first is null) return false;

        Breath = 0f;
        BreathPinned = false;
        UltReadyLeft = 0f;

        State = SamuraiState.Ultimate;
        UltHitsLeft = SamuraiTuning.UltMaxSlashes;
        UltTimer = 0f;
        UltHitsDone = 0;
        UltVisited.Clear();
        UltPerTarget.Clear();
        ChainCount = 0;

        game.Banner = "ТЫСЯЧА РАССЕЧЕНИЙ";
        game.BannerTimer = 1.6f;
        AudioHooks.BossRoar?.Invoke();

        return true;
    }

/// <summary>
    /// Ближайшая доступная цель ультимейта.
    ///
    /// Сначала ищутся ещё не посещённые цели, и только если таких не
    /// осталось - любые: иначе при трёх врагах в комнате серия из шести
    /// ударов обрывалась бы на третьем, и половина набранного Дыхания
    /// пропадала бы впустую.
    /// </summary>
    private EnemyLogic? PickUltimateTarget(GameLogic game)
    {
        PlayerLogic p = game.Player;

        EnemyLogic? bestFresh = null;
        float bestFreshDist = float.MaxValue;
        EnemyLogic? bestAny = null;
        float bestAnyDist = float.MaxValue;

        for (int i = 0; i < game.Enemies.Count; i++)
        {
            EnemyLogic e = game.Enemies[i];
            if (e.Dead || e.Intangible) continue;

            // Одна цель не должна съедать всю серию.
            if (UltPerTarget.TryGetValue(e.Id, out int taken) &&
                taken >= SamuraiTuning.UltMaxHitsPerTarget) continue;

            // Расстояние считается от текущей позиции Самурая, а не от
            // той, с которой серия начиналась: он уже переместился.
            float d = Vector2.Distance(e.Pos, p.Pos);
            if (d > SamuraiTuning.UltTargetRadius) continue;

            if (!UltVisited.Contains(e.Id))
            {
                if (d >= bestFreshDist) continue;
                bestFreshDist = d;
                bestFresh = e;
            }
            else if (d < bestAnyDist)
            {
                bestAnyDist = d;
                bestAny = e;
            }
        }

        return bestFresh ?? bestAny;
    }

    /// <summary>
    /// Автоматическая серия ударов.
    ///
    /// Управление не принимается: обычная атака в это время игнорируется,
    /// иначе игрок мог бы вклиниться в собственную серию.
    /// </summary>
    private void StepUltimate(GameLogic game, float dt)
    {
        PlayerLogic p = game.Player;

        UltTimer -= dt;
        if (UltTimer > 0f) return;

        UltTimer = SamuraiTuning.UltHitInterval;

        EnemyLogic? target = PickUltimateTarget(game);

        if (target is null)
        {
            State = SamuraiState.UltimateEnd;
            StateTimer = SamuraiTuning.UltEndTime;
            game.Effects.Ring(p.Pos, 40f, SamuraiColor, 0.5f, 3f);
            return;
        }

        UltimateStrike(game, target);

        if (--UltHitsLeft <= 0)
        {
            State = SamuraiState.UltimateEnd;
            StateTimer = SamuraiTuning.UltEndTime;
        }
    }

    /// <summary>
    /// Один авто-рывок ультимейта: сокращение расстояния и удар.
    /// </summary>
    private void UltimateStrike(GameLogic game, EnemyLogic target)
    {
        PlayerLogic p = game.Player;

        Vector2 to = target.Pos - p.Pos;
        float dist = to.Length();
        Vector2 dir = dist > 0.01f ? to / dist : GameMath.FromAngle(p.AimAngle);

        float step = MathF.Min(SamuraiTuning.UltDashDistance, dist);

        // Тот же Move, что и у ходьбы и рывка: сквозь стену не проходит.
        Vector2 from = p.Pos;
        p.Pos = game.Level.Move(from, dir * step, p.Radius);

        p.Vel = Vector2.Zero;
        p.Invuln = MathF.Max(p.Invuln, SamuraiTuning.DashInvuln * 0.5f);

        // Удар засчитывается только если после рывка цель реально в
        // досягаемости и видна по прямой. Иначе стена между ними дала бы
        // урон сквозь себя.
        bool reachable = Vector2.Distance(p.Pos, target.Pos)
            <= SamuraiTuning.SlashWidth + target.Radius + SamuraiTuning.SlashPadding
            && game.Level.LineClear(p.Pos, target.Pos);

        if (reachable)
        {
            float damage = SamuraiTuning.UltDamage * p.DamageMultiplier;
            if (target.IsBoss) damage *= SamuraiTuning.UltBossDamageMul;

            CombatUtil.HitFrom(game, p, target, damage, from,
                SamuraiTuning.Knockback * 0.5f, SamuraiTuning.Stun, 0f, Element.Neutral);

            UltVisited.Add(target.Id);
            UltPerTarget[target.Id] = UltPerTarget.TryGetValue(target.Id, out int n) ? n + 1 : 1;
            UltHitsDone++;

            game.Effects.Burst(target.Pos, SamuraiColor, 9, 130f, 2.6f, 0.26f);
        }

        game.Effects.Burst(p.Pos, SamuraiColor, 4, 70f, 1.8f, 0.16f);
    }

    // --- Эхо пустоты.

    /// <summary>
    /// Эхо: перезарядка, запуск и жизнь волны.
    ///
    /// Живёт отдельно от машины состояний и потому работает во время
    /// обычной ходьбы, рывка и ультимейта.
    /// </summary>
    private void UpdateEcho(GameLogic game, SamuraiInput input, float dt)
    {
        if (input.EchoPressed && EchoCooldownLeft <= 0f && !EchoActive)
        {
            EchoActive = true;
            EchoTimer = SamuraiTuning.EchoExpand;
            EchoPrevRadius = 0f;
            EchoRadius = 0f;
            EchoOrigin = game.Player.Pos;
            EchoCooldownLeft = SamuraiTuning.EchoCooldown * game.Player.SamuraiEchoMul;
            EchoLastFound = 0;

            game.Effects.Ring(EchoOrigin, 10f, EchoColor, 0.5f, 2f);
            AudioHooks.Dash?.Invoke();
        }

        if (!EchoActive) return;

        EchoTimer -= dt;
        if (EchoTimer <= 0f)
        {
            EchoActive = false;
            EchoTimer = 0f;
            EchoRadius = 0f;
            EchoPrevRadius = 0f;
            return;
        }

        float progress = 1f - EchoTimer / SamuraiTuning.EchoExpand;
        EchoPrevRadius = EchoRadius;
        EchoRadius = SamuraiTuning.EchoRadius * progress;

// Только те враги, через которых фронт прошёл именно сейчас.
        // Проверка всех каждый кадр была бы в разы дороже и дала бы
        // тот же результат.
        int foundThisFrame = 0;

    for (int i = 0; i < game.Enemies.Count; i++)
        {
            EnemyLogic e = game.Enemies[i];
     if (e.Dead) continue;

      float d = Vector2.Distance(e.Pos, EchoOrigin);
            if (d <= EchoPrevRadius || d > EchoRadius) continue;

            // Сквозь непроходимую стену волна не доходит: это главное
  // требование эхолокации и главное отличие её от круга.
      if (!game.Level.LineClear(EchoOrigin, e.Pos)) continue;

    e.EchoReveal = SamuraiTuning.EchoRevealTime;
foundThisFrame++;
      game.Effects.Ring(e.Pos, e.Radius + 6f, EchoColor, 0.45f, 2f);
        }

   EchoLastFound += foundThisFrame;
        EchoTotalFound += foundThisFrame;

        EchoWallEchoes(game);
    }

    /// <summary>
    /// Отметки там, где фронт волны упёрся в геометрию.
    ///
    /// Даёт представление о расстоянии до стен: волна рисуется не
    /// идеальным кругом, а остановившейся на препятствии дугой.
    /// </summary>
    private void EchoWallEchoes(GameLogic game)
    {
        const int rays = 16;

        for (int i = 0; i < rays; i++)
        {
            float angle = GameMath.Tau * i / rays;
            Vector2 dir = GameMath.FromAngle(angle);

            float reach = game.Level.RayLength(EchoOrigin, dir, EchoRadius);

            // Фронт ещё не дошёл до препятствия - отметки рано.
            if (reach > EchoRadius) continue;

            // Отметка ставится один раз на стену, когда фронт её коснулся.
            float wallDist = reach - 1f;
            if (wallDist < EchoPrevRadius) continue;

            Vector2 at = EchoOrigin + dir * wallDist;
            game.Effects.Burst(at, EchoColor, 1, 40f, 1.6f, 0.3f);
        }
    }

    /// <summary>Цвет клинка и рывка.</summary>
    public static Color SamuraiColor => GameMath.Rgb(226, 236, 248);

    /// <summary>Цвет волны эха: холоднее клинка, чтобы не путать удары с импульсом.</summary>
    public static Color EchoColor => GameMath.Rgb(120, 232, 214);

    // --- Хуки для проверок.
    //
    // Нужны, чтобы из headless-теста можно было поставить машину в
    // нужное состояние напрямую. Через обычный ввод это невозможно:
    // рывок надо сначала начать и дождаться конца, а проверять надо
    // именно состояние «рывок идёт».

    /// <summary>Добавить Дыхание напрямую, с тем же зажимом, что у обычных наград.</summary>
    public void AddBreath(float amount)
        => Breath = GameMath.Clamp(Breath + amount, 0f, SamuraiTuning.BreathMax);

    /// <summary>
    /// Поставить машину в состояние активного рывка.
    ///
    /// Только для проверок: боевая машина никогда не попадает в рывок
 /// иначе, чем через реальное нажатие.
 /// </summary>
    public void ForceDashingForTest() => State = SamuraiState.Dashing;
}
