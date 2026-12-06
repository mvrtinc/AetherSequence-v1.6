using System.Numerics;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using Entities = AetherSequence.Entities;

#nullable enable
namespace AetherSequence.Simulation;

// Автобой служит только диагностическим запускам и использует общий игровой шаг.
internal sealed partial class GameLogic
{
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
        if (p.Focus < ArcherCombat.FocusMax)
        {
            p.Focus = Math.Min(ArcherCombat.FocusMax, p.Focus + 40f * dt);
        }

        return auto;
    }

    private float _autoFireTimer;

    private EnemyLogic? FindNearestEnemy(Vector2 from)
    {
        EnemyLogic? best = null;
        float bestDist = 400f;
        foreach (EnemyLogic e in Enemies)
        {
            if (e.Dead || e.Intangible || e.SpawnTimer > 0f) continue;
            float d = Vector2.Distance(e.Pos, from);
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
    private void AutoCastRunes(PlayerLogic p, SpellBuffer buffer, float dt)
    {
        _autoCastTimer -= dt;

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

}
