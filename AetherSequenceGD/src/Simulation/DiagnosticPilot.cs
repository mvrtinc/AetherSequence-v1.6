using System.Numerics;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Entities.Samurai;
using AetherSequence.World;

namespace AetherSequence.Simulation;

/// <summary>
/// Воспроизводимый диагностический ввод без усиления игрока или изменения врагов.
/// Видит карту и позиции всех врагов, поэтому не заменяет проверку человеком.
/// </summary>
internal sealed class DiagnosticPilot
{
    private Level? _level;
    private readonly Queue<Vector2> _path = new();
    private Vector2 _goal;
    private int _frame;
    private string _mageCombo = string.Empty;
    private int _mageRune;
    private float _mageNextInput, _mageNextCast;
    private float _archerNextDraw;
    private EnemyLogic? _progressTarget;
    private float _progressTargetHp;
    private int _targetProgressFrame;
    private bool _unproductiveTarget;
    private Vector2 _progressPosition;
    private int _progressFrame, _ignorePickupsUntil;

    public GameInput Read(GameLogic g)
    {
        _frame++;
        if (!ReferenceEquals(_level, g.Level))
        {
            _level = g.Level;
            _path.Clear();
            _mageCombo = string.Empty;
            _progressPosition=g.Player.Pos;_progressFrame=_frame;_ignorePickupsUntil=0;
        }
        var p = g.Player;
        if(Vector2.DistanceSquared(p.Pos,_progressPosition)>16f)
        { _progressPosition=p.Pos;_progressFrame=_frame; }
        else if(_frame-_progressFrame>240)
        { _ignorePickupsUntil=_frame+600;_progressFrame=_frame; }
        // Optional guards still threaten a pilot walking to the exit. Do not ignore
        // nearby active guards merely because they do not count for floor clear.
        var target = g.Enemies.Where(e => !e.Dead && (e.CountsForClear
            || (Vector2.DistanceSquared(p.Pos,e.Pos)<22500f && g.Level.LineClear(p.Pos,e.Pos)
                && (e.Awakened || e.State!=0 || p.Class==PlayerClass.Samurai))))
            .OrderBy(e => Vector2.DistanceSquared(p.Pos, e.Pos)).FirstOrDefault();
        if(!ReferenceEquals(target,_progressTarget) || target is not null && target.Hp<_progressTargetHp-.01f)
        { _progressTarget=target;_progressTargetHp=target?.Hp??0;_targetProgressFrame=_frame; }
        _unproductiveTarget=target is not null && !target.IsBoss && !target.Awakened && _frame-_targetProgressFrame>360;
        Vector2 goal = target?.Pos ?? g.Level.ExitPos;
        float distance = Vector2.Distance(goal, p.Pos);
        bool clear = g.Level.LineClear(p.Pos, goal);
        Vector2 move;
        float keepDistance=p.Class==PlayerClass.Samurai && p.Samurai.CanDash ? 90f : 125f;
        if (target is not null && clear && distance < keepDistance)
        {
            // Держим дистанцию, но не прижимаемся вечно к стене.
            Vector2 away = GameMath.Normalized(p.Pos - goal);
            Vector2 side = new(-away.Y, away.X);
            float retreatAt=p.Class==PlayerClass.Samurai ? p.Samurai.CanDash ? 55f : 85f : 65f;
            move = distance < retreatAt ? away : side * (_frame / 240 % 2 == 0 ? 1f : -1f);
            if (g.Level.OverlapsSolid(p.Pos.X + move.X * 18f, p.Pos.Y + move.Y * 18f, p.Radius))
                move = -side;
        }
        else move = Navigate(g.Level, p.Pos, goal, p.Radius);

        // Подбираем опыт поблизости после драки, не телепортируя находки к игроку.
        if (target is null && _frame>=_ignorePickupsUntil)
        {
            var pickup = g.Pickups.Where(x => !x.Dead && Vector2.DistanceSquared(x.Pos, p.Pos) < 22500f
                    && !g.Level.OverlapsSolid(x.Pos.X, x.Pos.Y, p.Radius))
                .OrderBy(x => Vector2.DistanceSquared(x.Pos, p.Pos)).FirstOrDefault();
            if (pickup is not null) move = Navigate(g.Level, p.Pos, pickup.Pos, p.Radius);
        }
        var input = new GameInput { Move = move, MouseWorld = goal, MouseInside = true };
        bool attack = target is not null && clear;
        if (p.Class == PlayerClass.Mage)
        {
            ReadMage(g, target, attack, distance, ref input);
            // Луч до центра может быть свободен, хотя болты задевают угол стены.
            // Меняем позицию обычной ходьбой вместо бесконечного обстрела оттуда же.
            if(_unproductiveTarget && clear && distance>42f)
                input.Move=Navigate(g.Level,p.Pos,goal,p.Radius);
            if (target is not null && distance > 80f && _frame>=_ignorePickupsUntil)
            {
                var pickup = g.Pickups.Where(x => !x.Dead && Vector2.DistanceSquared(x.Pos, p.Pos) < 3600f
                    && !g.Level.OverlapsSolid(x.Pos.X, x.Pos.Y, p.Radius))
                    .OrderBy(x => Vector2.DistanceSquared(x.Pos, p.Pos)).FirstOrDefault();
                if (pickup is not null) input.Move = Navigate(g.Level, p.Pos, pickup.Pos, p.Radius);
            }
        }
        if (p.Class == PlayerClass.Archer)
        {
            var bow = BowInput.Empty();
            // Проверяем сильный/точный выпуск по фактическому времени натяжения,
            // а не короткий полузарядный спам по номеру кадра.
            if(p.BowHeld>=.8f)_archerNextDraw=g.Elapsed+.25f;
            bow.FireDown = attack && p.BowHeld<.8f && g.Elapsed>=_archerNextDraw;
            bow.RunePressed[0] = bow.FireDown && p.Bow==BowState.Idle;
            input.Bow = bow;
        }
        if (p.Class == PlayerClass.Samurai)
            input.Samurai = new SamuraiInput
            {
                Move = attack ? GameMath.Normalized(goal - p.Pos) : move,
                // Тень в замахе нематериальна. Пилот иначе попадал в вечный
                // синхронный цикл промахов, повторяя удар каждые 12 кадров.
                AttackPressed = attack && target is { Intangible: false } && distance < 105f && _frame % 13 == 0,
                EchoPressed = p.Samurai.EchoCooldownLeft <= 0f,
                UltPressed = p.Samurai.UltReady,
            };
        // Обычный рывок тоже тратит ресурсы и даёт только штатную защиту.
        input.DashPressed = attack && distance < 45f && _frame % 45 == 0;
        return input;
    }

    private void ReadMage(GameLogic g, EnemyLogic? target, bool attack, float distance, ref GameInput input)
    {
        var p = g.Player;
        if (p.Buffer is { PaymentBlocked: true, PendingSpell: { } pending })
        {
            if (p.CanPay(CombatUtil.CastCost(pending, false))) input.FlushPressed = true;
            return;
        }
        if (_mageCombo.Length == 0)
        {
            if (!attack || g.Elapsed < _mageNextCast) return;
            string combo = distance < 75f && p.Hp < p.MaxHp - 12f ? "DDDD" :
                target?.Kind is EnemyKind.Sentinel or EnemyKind.Boss || distance < 140f ? "FAD" : "DDD";
            // Дешёвое добивание — настоящая часть набора Мага. Не тратим
            // тяжёлую комбинацию на остаток здоровья одного противника.
            if(target is not null && target.Hp<=5f*p.DamageMultiplier)combo="F";
            if(_unproductiveTarget && distance<64f)combo="WWW";
            var spell = SpellDB.Find(combo)!;
            int cost = CombatUtil.CastCost(spell, false);
            // Слияние может заменить заклинание и увеличить цену: считаем его до набора.
            if (p.Buffer?.LastElement is { } last && p.Buffer.ResonanceLeft > 0f && last != spell.Element)
            {
                var fusion = SpellDB.FindFusion(last, spell.Element);
                if (fusion is not null) cost = Math.Max(cost, CombatUtil.CastCost(fusion, true));
            }
            if (!p.CanPay(cost + (int)MathF.Ceiling(p.DashCost))) return;
            _mageCombo = combo;
            _mageRune = 0;
            _mageNextInput = g.Elapsed;
        }
        if (g.Elapsed < _mageNextInput) return;
        if (_mageRune < _mageCombo.Length)
        {
            int slot = "FWAEDL".IndexOf(_mageCombo[_mageRune]);
            if (!p.RuneUnlocked[slot]) { _mageCombo = string.Empty; return; }
            input.RuneMask = 1 << slot;
            _mageRune++;
            _mageNextInput = g.Elapsed + .06f;
        }
        else
        {
            input.FlushPressed = true;
            _mageCombo = string.Empty;
            // Пауза даёт начаться обычному восстановлению маны после каста.
            _mageNextCast = g.Elapsed + .7f;
        }
    }

    private Vector2 Navigate(Level level, Vector2 from, Vector2 goal, float radius)
    {
        if (WalkClear(level, from, goal, radius)) { _path.Clear(); return GameMath.Normalized(goal - from); }
        if (_path.Count == 0 || _frame % 30 == 0 || Vector2.DistanceSquared(goal, _goal) > 1024f)
        {
            _goal = goal;
            _path.Clear();
            int sx = (int)(from.X / Level.TileSize), sy = (int)(from.Y / Level.TileSize);
            int tx = (int)(goal.X / Level.TileSize), ty = (int)(goal.Y / Level.TileSize);
            if (sx < 0 || sy < 0 || tx < 0 || ty < 0 || sx >= level.W || tx >= level.W || sy >= level.H || ty >= level.H)
                return Vector2.Zero;
            int start = sy * level.W + sx, end = ty * level.W + tx;
            var previous = new int[level.W * level.H];
            Array.Fill(previous, -1);
            var queue = new Queue<int>();
            previous[start] = start;
            queue.Enqueue(start);
            while (queue.TryDequeue(out int at) && previous[end] == -1)
            {
                int x = at % level.W, y = at / level.W;
                foreach (var (nx, ny) in new[] { (x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1) })
                {
                    if (nx < 0 || ny < 0 || nx >= level.W || ny >= level.H) continue;
                    int next = ny * level.W + nx;
                    var center = new Vector2((nx + .5f) * Level.TileSize, (ny + .5f) * Level.TileSize);
                    if (previous[next] != -1 || level.OverlapsSolid(center.X, center.Y, radius)) continue;
                    previous[next] = at;
                    queue.Enqueue(next);
                }
            }
            if (previous[end] != -1)
            {
                var reverse = new Stack<Vector2>();
                for (int at = end; at != start; at = previous[at])
                    reverse.Push(new Vector2((at % level.W + .5f) * Level.TileSize, (at / level.W + .5f) * Level.TileSize));
                foreach (var at in reverse) _path.Enqueue(at);
            }
        }
        while (_path.TryPeek(out var point) && Vector2.DistanceSquared(from, point) < 25f) _path.Dequeue();
        return _path.TryPeek(out var nextPoint) ? GameMath.Normalized(nextPoint - from) : Vector2.Zero;
    }

    private static bool WalkClear(Level level, Vector2 from, Vector2 to, float radius)
    {
        float distance = Vector2.Distance(from, to);
        int steps = Math.Max(1, (int)MathF.Ceiling(distance / 4f));
        for (int i = 1; i <= steps; i++)
        {
            Vector2 point = Vector2.Lerp(from, to, (float)i / steps);
            if (level.OverlapsSolid(point.X, point.Y, radius)) return false;
        }
        return true;
    }

    public static int ChooseCard(GameLogic g)
    {
        // Выбираются только предложенные игрой карты, свойства игрока не подменяются.
        int best = 0, priority = int.MinValue;
        for (int i = 0; i < g.Choices.Count; i++)
        {
            var card = g.Choices[i];
            int value = card.Name == "Живучесть" ? 100 :
                card.Name == "Целитель" && g.Player.Hp < g.Player.MaxHp - 35f ? 110 :
                card.Desc.Contains("урон", StringComparison.OrdinalIgnoreCase) ? 50 : 0;
            if (card.Name == "Стеклянный шар") value = -100;
            if (value > priority) { priority = value; best = i; }
        }
        return best;
    }
}
