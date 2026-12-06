using System.Numerics;
using AetherSequence.Audio;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using Entities = AetherSequence.Entities;

#nullable enable
namespace AetherSequence.Simulation;

/// <summary>Снимок ввода на кадр. Никаких обращений к устройствам или узлам.</summary>
internal struct GameInput
{
    public Vector2 Move { get; set; }
    public Vector2 MouseWorld { get; set; }
    public bool MouseInside { get; set; }
    public bool DashPressed { get; set; }
    public bool ChargeHeld { get; set; }
    public int RuneMask { get; set; }
    public bool FlushPressed { get; set; }
    public bool RepeatPressed { get; set; }
    public BowInput? Bow { get; set; }
    public Entities.Samurai.SamuraiInput Samurai { get; set; }
    // Только для диагностических запусков и снимков.
    public bool AutoFight { get; set; }
    public bool AutoCast { get; set; }
}

internal sealed partial class GameLogic
{
    /// <summary>
    /// Полный игровой кадр: движение и маг до мира, лук и Самурай после.
    /// Масштаб времени фиксируется до атак: новый hit-stop влияет на следующий кадр.
    /// </summary>
    public void Step(float dt, GameInput input)
    {
        if (State is GameState.Paused or GameState.LevelUp) return;
        if (State != GameState.Playing) { Update(dt); return; }
        if (Player.Alive && PendingLevelUps > 0)
        {
            if (Choices.Count == 0) OfferCards();
            State = GameState.LevelUp;
            return;
        }

        float worldDt = WorldDelta(dt);
        PlayerLogic p = Player;
        MouseWorld = input.MouseWorld;
        MouseInside = input.MouseInside;
        ChargeHeld = input.ChargeHeld;
        Vector2 before = p.Pos;
        var levelBefore = Level;
        if (p.Alive)
        {
            float angle = MouseInside ? GameMath.AngleOf(MouseWorld - p.Pos) : p.AimAngle;
            p.Update(Level, input.Move, angle,
                p.Class != PlayerClass.Samurai && input.DashPressed, worldDt);
            UpdateAim();
            ApplyMageInput(p, input, worldDt);
        }
        Update(dt, worldDt);
        if (State == GameState.Playing && p.Alive && ReferenceEquals(Level, levelBefore))
        {
            if (p.Class == PlayerClass.Archer)
                p.UpdateBow(this, input.AutoFight ? AutoFightInput(p, worldDt) : input.Bow ?? BowInput.Empty(), worldDt);
            if (p.Class == PlayerClass.Samurai)
                p.UpdateSamurai(this, input.AutoFight ? AutoSamuraiInput(p, worldDt) : input.Samurai, worldDt);
            // Переход этажа телепортирует игрока и не должен звучать как шаг.
            if (ReferenceEquals(Level, levelBefore))
                UpdateFootsteps(Vector2.Distance(before, p.Pos));
        }
    }

    private void UpdateFootsteps(float distance)
    {
        _stepDistance += distance;
        if (_stepDistance < 46f) return;

        _stepDistance = 0f;
        AudioHooks.Step?.Invoke();
    }

    private float _stepDistance;

    private void ApplyMageInput(PlayerLogic p, GameInput input, float dt)
    {
        if (p.Class != PlayerClass.Mage) return;

        SpellBuffer? buffer = p.Buffer;
        if (buffer is null) return;

        // По флагу руны набираются сами. Без него маг в автобое молчит:
        // --auto-fight управляет только луком, а у мага лука нет, и
        // заклинания в кадре снимка просто не появляются.
        if (input.AutoCast)
        {
            AutoCastRunes(p, buffer, dt);
            return;
        }

        for (int slot = 0; slot < 6; slot++)
        {
            if ((input.RuneMask & (1 << slot)) == 0) continue;
            if (!p.RuneUnlocked[slot]) continue;

            p.SelectedRune = slot;
            if (buffer.Push(Runes.Order[slot], out SpellDef? spell, out bool fusion))
            {
                CastSpell(p, spell!, fusion);
            }
        }

        if (input.FlushPressed)
        {
            if (buffer.Flush(out SpellDef? forced, out bool forcedFusion))
            {
                CastSpell(p, forced!, forcedFusion);
            }
        }

        // Повтор последнего заклинания стоит после сброса комбинации:
        // две кнопки рядом, и порядок должен быть тот же, что в
        // старой версии.
        if (input.RepeatPressed)
        {
            RepeatLastCast(p);
        }

        if (buffer.Update(dt, out SpellDef? timed, out bool timedFusion))
        {
            CastSpell(p, timed!, timedFusion);
        }
    }

    private void CastSpell(PlayerLogic p, SpellDef def, bool fusion)
    {
        if (!p.CanPay(fusion ? (int)(def.Cost * 1.2f) : def.Cost) && p.Mana < 1f) return;

        CombatUtil.Cast(this, p, def, fusion);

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

        SpellDef? last = p.LastCast;
        if (last is null) return;

        // repeated: true снижает цену на пятнадцать процентов -
        // повтор должен быть выгоднее набора рун заново.
        int cost = p.LastCastWasFusion ? (int)(last.Cost * 1.2f) : last.Cost;
        if (!p.CanPay((int)(cost * 0.85f))) return;

        CombatUtil.Cast(this, p, last, p.LastCastWasFusion, repeated: true);
    }

}
