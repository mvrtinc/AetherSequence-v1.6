#nullable enable

using System.Numerics;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using Color = Godot.Color;


/// <summary>
/// Фьюзии стрелка: две стрелы разных стихий встречаются, и получается
/// то, чего ни одна из них не умеет делать сама по себе.
///
/// Смысл в том, что стрелок не выбирает фьюзию заранее. Он просто сначала
/// стреляет огнём в сторону врага, потом водой по той же оси, и комбинация
/// случается сама. Поэтому фьюзия ищет не по кнопке, а по геометрии:
/// попал ли отрезок полёта стрелы в уже лежащий след.
///
/// Каждая пара стихий даёт ровно один результат, их 15 - все сочетания
/// шести рун между собой. Ни одна пара не повторяет другую.
/// </summary>
internal static class ArrowFusions
{
    /// <summary>Базовый урон фьюзии, до множителя пары.</summary>
    private const float BaseDamage = 26f;

    /// <summary>Сколько живёт след, оставленный фьюзией.</summary>
    private const float MarkLife = 2.2f;

    /// <summary>
    /// Проверить, задевает ли стрела чужой след, и если да - породить
    /// фьюзию.
    ///
    /// Вызывается на всём отрезке полёта за кадр, а не только на попадании:
    /// иначе фьюзия срабатывала бы, когда стрела летит вплотную к следу.
    /// </summary>
    public static void TryPlace(GameLogic game, PlayerLogic shooter, Vector2 from, Vector2 to, Element arrow)
    {
        ArrowMark? mark = shooter.Marks.Crosses(from, to, arrow, out float t);
        if (mark is null) return;

        // Точка встречи на отрезке полёта, а не в конце стрелы: визуально
        // фьюзия возникает там, где стрела пересекла след, а не у цели.
        Vector2 at = from + (to - from) * t;

        Element a = mark.Owner;
        Element b = arrow;
        if (a == b) return;

        if (!TryDefine(a, b, out Element outKind, out float mul, out float radius,
                out float life, out float dps, out Color tint, out bool pull))
        {
            return;
        }

        shooter.FusionLeft = 0.4f;

        // Фьюзия тратит время на проявление, а не происходит мгновенно:
        // иначе игрок не успевает понять, что произошло, и не свяжет
        // результат со своим вторым выстрелом.
        game.Effects.Burst(at, tint, 22, 200f, 3.2f, 0.5f);
        game.Effects.Ring(at, radius * 1.6f, tint, 0.45f, 2f);
        game.Camera.Add(1.4f);

        shooter.Focus = MathF.Min(ArcherCombat.FocusMax,
            shooter.Focus + ArcherCombat.FocusOnFusion);

        // След, который породил фьюзию, исчезает: он выполнил роль триггера,
        // и оставлять его значило бы получить двойной урон из одного выстрела.
        shooter.Marks.Marks.Remove(mark);

        game.Level.MarkExplored(at, radius * 2f);

        // Урон по площади сразу, а не тиками: фьюзия должна читаться как
        // вспышка, а не как ещё один след под ногами.
        for (int i = 0; i < game.Enemies.Count; i++)
        {
            EnemyLogic e = game.Enemies[i];
            if (e.Dead || e.SpawnTimer > 0f || e.Intangible) continue;

            float reach = radius + e.Radius;
            float dist = Vector2.Distance(e.Pos, at);
            if (dist > reach) continue;

            // Крит считает сам HitFrom: считать его здесь значило бы
            // удвоить шанс, а не урон.
            float dmg = BaseDamage * mul;

            Vector2 dir = dist > 1f
                ? (e.Pos - at) / dist
                : GameMath.FromAngle(game.Rng.Range(0f, GameMath.Tau));

            CombatUtil.HitFrom(game, shooter, e, dmg, at, 240f, 0f, 0f, outKind);

            if (pull) e.Vel -= dir * 160f;

            // Попадание фьюзией тоже считается попаданием в серию: иначе
            // фьюзия обрывала бы комбо из обычных стрел, за которое её
            // и готовили.
            shooter.HitStreak++;
            shooter.Tension = MathF.Min(shooter.TensionMax,
                shooter.Tension + ArcherCombat.TensionOnHit);
        }

        // Затухающий след на месте вспышки: фьюзия оставляет след того, чем её
        // создали, иначе следующая стрела по тому же месту не найдёт пару и
        // игрок решит, что фьюзии больше нет.
        shooter.Marks.Add(at, MarkKindFor(outKind), outKind, radius * 0.8f,
            life > 0f ? life : MarkLife, dps, 0f, 0f, 0f, 0f, radius * 2f, tint, 255, shooter);
    }

    /// <summary>След для стихии фьюзии: у света он один, у остальных - свой.</summary>
    private static MarkKind MarkKindFor(Element e) => e switch
    {
        Element.Fire => MarkKind.Fire,
        Element.Water => MarkKind.Water,
        Element.Dark => MarkKind.Shadow,
        Element.Light => MarkKind.Light,
        _ => MarkKind.None,
    };

    /// <summary>
    /// Таблица 15 фьюзий. Каждая пара рун даёт один результат, и все
    /// сочетания разобраны: F+W, F+A, F+E, F+D, F+L, W+A, и так далее.
    ///
    /// Порядок стихий в параметрах не важен: перед сравнением они
    /// приводятся к фиксированному виду, поэтому F+W и W+F дают одно и то же.
    /// </summary>
    public static bool TryDefine(Element a, Element b, out Element kind, out float mul,
        out float radius, out float life, out float dps, out Color tint, out bool pull)
    {
        // Приводим пару к каноническому порядку, чтобы не держать 30 записей
        // в таблице, а 15.
        if ((int)a > (int)b) (a, b) = (b, a);

        kind = a;
        mul = 1f;
        radius = 34f;
        life = 1.6f;
        dps = 6f;
        pull = false;
        tint = Godot.Colors.White;

        switch ((a, b))
        {
            // --- Огонь + Ветер: единственная огненная фьюзия, которая не про
            // огонь. Ветру нечего поджигать, но он может разнести горящий след.
            case (Element.Fire, Element.Wind):
                kind = Element.Fire; mul = 1.35f; radius = 48f; life = 2.4f; dps = 11f;
                tint = GameMath.Mix(Elements.Color(Element.Fire), Elements.Color(Element.Wind), 0.35f);
                break;

            // --- Огонь + Вода: пар. Сильнее и короче, чем огненный след:
            // вода срезает его, но взамен получает площадь и отбрасывание.
            case (Element.Fire, Element.Water):
                kind = Element.Water; mul = 1.2f; radius = 56f; life = 2.0f; dps = 8f;
                tint = GameMath.Argb(255, 235, 214, 180);
                break;

            // --- Огонь + Земля: магма. Медленно, но держит врагов и бьёт сильнее
            // всего остального: единственная фьюзия, которую стоит готовить.
            case (Element.Fire, Element.Earth):
                kind = Element.Fire; mul = 1.5f; radius = 40f; life = 3.0f; dps = 15f;
                tint = GameMath.Argb(255, 255, 128, 40);
                break;

            // --- Огонь + Тьма: адское пламя. Единственная огненная фьюзия,
            // которая тянет врагов к центру: огонь сам по себе отталкивает,
            // и тьма этот отпор ломает.
            case (Element.Fire, Element.Dark):
                kind = Element.Dark; mul = 1.3f; radius = 46f; life = 1.8f; dps = 10f;
                tint = GameMath.Argb(255, 180, 40, 70); pull = true;
                break;

            // --- Огонь + Свет: солнечный столб. Единственная, что лечит
            // и светит одновременно.
            case (Element.Fire, Element.Light):
                kind = Element.Light; mul = 1.1f; radius = 44f; life = 2.2f; dps = 7f;
                tint = GameMath.Argb(255, 255, 246, 200);
                break;

            // --- Ветер + Вода: вихрь. Толкает, не бьёт почти.
            case (Element.Wind, Element.Water):
                kind = Element.Wind; mul = 0.9f; radius = 52f; life = 1.6f; dps = 4f;
                tint = GameMath.Argb(255, 200, 240, 255);
                break;

            // --- Ветер + Земля: песчаная буря. Растягивает во времени и
            // маскирует: за то время, пока она живёт, не видно, что происходит.
            case (Element.Wind, Element.Earth):
                kind = Element.Earth; mul = 1.05f; radius = 50f; life = 2.6f; dps = 9f;
                tint = GameMath.Argb(255, 226, 196, 140);
                break;

            // --- Ветер + Тьма: вихрь тьмы. Единственная фьюзия, которая
            // работает как контроль, а не как урон.
            case (Element.Wind, Element.Dark):
                kind = Element.Dark; mul = 1f; radius = 48f; life = 1.8f; dps = 8f;
                tint = GameMath.Argb(255, 130, 110, 170); pull = true;
                break;

            // --- Ветер + Свет: нимб. Только свет и лечение.
            case (Element.Wind, Element.Light):
                kind = Element.Light; mul = 0.8f; radius = 44f; life = 2.4f; dps = 3f;
                tint = GameMath.Argb(255, 255, 252, 226);
                break;

            // --- Вода + Земля: грязь. Замедляет и утопает, слабый урон.
            case (Element.Water, Element.Earth):
                kind = Element.Water; mul = 0.85f; radius = 44f; life = 2.8f; dps = 7f;
                tint = GameMath.Argb(255, 150, 130, 100);
                break;

            // --- Вода + Тьма: трясина. Тянет сильнее всех.
            case (Element.Water, Element.Dark):
                kind = Element.Dark; mul = 0.9f; radius = 50f; life = 2.2f; dps = 8f;
                tint = GameMath.Argb(255, 90, 110, 140); pull = true;
                break;

            // --- Вода + Свет: световая лужа. Только лечение.
            case (Element.Water, Element.Light):
                kind = Element.Light; mul = 0.75f; radius = 42f; life = 2.0f; dps = 3f;
                tint = GameMath.Argb(255, 230, 248, 255);
                break;

            // --- Земля + Тьма: провал. Затягивает и бьёт из-под земли.
            case (Element.Earth, Element.Dark):
                kind = Element.Dark; mul = 1.15f; radius = 46f; life = 2.2f; dps = 12f;
                tint = GameMath.Argb(255, 70, 55, 90); pull = true;
                break;

            // --- Земля + Свет: кристаллы. Только свет.
            case (Element.Earth, Element.Light):
                kind = Element.Light; mul = 0.85f; radius = 40f; life = 3.0f; dps = 6f;
                tint = GameMath.Argb(255, 250, 238, 190);
                break;

            // --- Тьма + Свет: затмение. Единственная фьюзия, которая забирает
            // свет, а не даёт его.
            case (Element.Dark, Element.Light):
                kind = Element.Dark; mul = 1.25f; radius = 52f; life = 1.4f; dps = 11f;
                tint = GameMath.Argb(255, 46, 40, 70); pull = true;
                break;

            default:
                return false;
        }

        return true;
    }
}
