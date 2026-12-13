using System.Text;
using AetherSequence.Core;

// Nullable включается точечно, см. PlayerLogic: проект отключил его ради
// старого шума, а здесь null - часть контракта (заклинание может не
// собраться) и без проверки это легко принять за ошибку.
#nullable enable

namespace AetherSequence.Combat;

/// <summary>
/// Буфер рун мага: принимает нажатия стихий и решает, когда из них
/// получается заклинание.
///
/// Тонкое место здесь - «ожидание». Если набрано «FF», это ещё может
/// стать «FFF», поэтому заклинание не отдаётся сразу, а ждёт
/// <see cref="CommitMax"/>. Если за это время пришла ещё одна руна,
/// заклинание продлевается. Именно на этом стоит вся глубина ввода
/// мага, и проверять его надо именно на таймингах.
///
/// Перенесено из старой версии без правок.
/// </summary>
internal sealed class SpellBuffer
{
    public const int Capacity = 4;

    private static readonly HashSet<string> ExtendablePrefixes = BuildPrefixes();

    private readonly List<Element> _runes = new();
    private SpellDef? _pending;
    private int _pendingLen;

    public IReadOnlyList<Element> Sequence => _runes;

    public int RuneCount => _runes.Count;

    public Element? LastElement { get; private set; }

    public float ResonanceLeft { get; private set; }

    public float Window { get; set; } = 0.55f;

    public float CommitMax { get; set; } = 0.17f;

    public float CommitLeft { get; private set; }

    public bool HasPending => _pending is not null;

    public SpellDef? PendingSpell => _pending;

    /// <summary>Проверка оплаты до расхода рун и изменения резонанса.</summary>
    public Func<SpellDef, bool, bool>? CanCommit { get; set; }
    public bool PaymentBlocked { get; private set; }

    public float ResonanceRatio => Window <= 0f ? 0f : GameMath.Clamp(ResonanceLeft / Window, 0f, 1f);

    public float CommitRatio => CommitMax <= 0f ? 0f : GameMath.Clamp(CommitLeft / CommitMax, 0f, 1f);

    public string ComboText
    {
        get
        {
            if (_runes.Count == 0) return string.Empty;
            StringBuilder sb = new(_runes.Count);
            foreach (Element e in _runes) sb.Append(Runes.Glyph(e));
            return sb.ToString();
        }
    }

    /// <summary>
    /// Все комбинации, которые ещё можно продолжить.
    ///
    /// Считается один раз при загрузке базы. Если бы префиксы искались
    /// на каждый ввод, сборка комбинаций стоила бы десятки проходов по
    /// всей таблице на каждое нажатие.
    /// </summary>
    private static HashSet<string> BuildPrefixes()
    {
        HashSet<string> set = new(StringComparer.Ordinal);
        foreach (SpellDef def in SpellDB.All)
        {
            for (int len = 1; len < def.Combo.Length; len++)
            {
                set.Add(def.Combo[..len]);
            }
        }

        return set;
    }

    public bool Push(Element element, out SpellDef? spell, out bool fusion)
    {
        PaymentBlocked = false;
        CommitLeft = 0f;
        _pending = null;
        _runes.Add(element);
        if (_runes.Count > Capacity) _runes.RemoveAt(0);
        Evaluate(out spell, out fusion);
        return spell is not null;
    }

    public bool Update(float dt, out SpellDef? spell, out bool fusion)
    {
        spell = null;
        fusion = false;
        ResonanceLeft -= dt;
        if (ResonanceLeft < 0f) ResonanceLeft = 0f;
        if (CommitLeft <= 0f) return false;
        CommitLeft -= dt;
        if (CommitLeft > 0f) return false;
        CommitLeft = 0f;
        return FirePending(out spell, out fusion);
    }

    public bool Flush(out SpellDef? spell, out bool fusion)
    {
        CommitLeft = 0f;
        if (_pending is null)
        {
            _runes.Clear();
            spell = null;
            fusion = false;
            return false;
        }

        return FirePending(out spell, out fusion);
    }

    private bool FirePending(out SpellDef? spell, out bool fusion)
    {
        SpellDef pending = _pending!;
        if (!TryResolve(pending, out spell, out fusion)) return false;
        if (_pendingLen > 0 && _pendingLen <= _runes.Count)
        {
            _runes.RemoveRange(_runes.Count - _pendingLen, _pendingLen);
        }

        _runes.Clear();
        _pending = null;
        return true;
    }

    public void Clear()
    {
        PaymentBlocked = false;
        _runes.Clear();
        _pending = null;
        CommitLeft = 0f;
        ResonanceLeft = 0f;
        LastElement = null;
    }

    /// <summary>
    /// Разбор набранного набора рун, от длинных комбинаций к коротким.
    ///
    /// Длинные проверяются первыми намеренно: «FFFF» должно найтись как
    /// «FFFF», а не как «FF». Совпавшая комбинация либо отдаётся сразу,
    /// либо ставится на ожидание, если её ещё можно продолжить.
    /// </summary>
    private void Evaluate(out SpellDef? spell, out bool fusion)
    {
        spell = null;
        fusion = false;
        while (_runes.Count > 0)
        {
            int count = _runes.Count;
            bool matched = false;
            for (int len = count; len >= 1; len--)
            {
                if (!TryBuild(count - len, len, out string combo)) continue;
                SpellDef? def = SpellDB.Find(combo);
                if (def is null) continue;
                matched = true;
                if (!ExtendablePrefixes.Contains(combo) || count >= Capacity)
                {
                    if (!TryResolve(def, out spell, out fusion))
                    {
                        _pending = def;
                        _pendingLen = len;
                        CommitLeft = 0f;
                        return;
                    }
                    _runes.RemoveRange(count - len, len);
                    _pending = null;
                    CommitLeft = 0f;
                    return;
                }

                _pending = def;
                _pendingLen = len;
                CommitLeft = CommitMax;
                return;
            }

            if (matched) return;

            // Ничего не совпало: первая руна точно лишняя, иначе набор
            // не начинался бы ни с чего.
            _runes.RemoveAt(0);
        }
    }

    private bool TryBuild(int start, int len, out string combo)
    {
        StringBuilder sb = new(len);
        for (int i = 0; i < len; i++) sb.Append(Runes.Glyph(_runes[start + i]));
        combo = sb.ToString();
        return combo.Length == len;
    }

    /// <summary>
    /// Проверка на слияние: если предыдущая стихия ещё «звенит» и отличается
    /// от текущей, заклинания объединяются.
    /// </summary>
    private bool TryResolve(SpellDef def, out SpellDef? spell, out bool fusion)
    {
        Resolve(def, out spell, out fusion, false);
        PaymentBlocked = CanCommit?.Invoke(spell!, fusion) == false;
        if (PaymentBlocked) { spell = null; fusion = false; return false; }
        Resolve(def, out spell, out fusion, true);
        return true;
    }

    private void Resolve(SpellDef def, out SpellDef? spell, out bool fusion, bool commit)
    {
        fusion = false;
        SpellDef? fusionSpell = null;
        if (LastElement.HasValue && ResonanceLeft > 0f && LastElement.Value != def.Element)
        {
            fusionSpell = SpellDB.FindFusion(LastElement.Value, def.Element);
        }

        if (fusionSpell is not null)
        {
            spell = fusionSpell;
            fusion = true;
            if (commit) { LastElement = fusionSpell.Element; ResonanceLeft = Window * 0.55f; }
        }
        else
        {
            spell = def;
            if (commit) { LastElement = def.Element; ResonanceLeft = Window; }
        }
    }
}
