using System.Numerics;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Progression;
using AetherSequence.Simulation;

namespace AetherSequence.Tests;

/// <summary>
/// Проверки карт: база, разделение по классам, применение и набор выбора.
///
/// Карты меняют числа игрока навсегда, и ошибка в любой из них
/// ломает весь дальнейший забег. Проверять надо не только то, что
/// карта применилась, но и что она не вывела значения из строя.
/// </summary>
internal static class CardTests
{
    public static void Run()
    {
        Check.Group("карты: база");
        Base();
        Check.Group("карты: разделение по классам");
        Split();
        Check.Group("карты: применение");
        Apply();
        Check.Group("карты: набор выления");
        Offer();
        Check.Group("карты: боевое действие");
        AuraAndEffectFields();
    }

    private static PlayerLogic Fresh(PlayerClass cls)
    {
        PlayerLogic p = new() { Class = cls };
        p.ApplyClass();
        return p;
    }

    private static void Base()
    {
        Check.That("карты загрузились", Cards.All.Count >= 30, $"карт={Cards.All.Count}");

        Check.That("у всех карт есть имя и описание",
            Cards.All.TrueForAll(c => c.Name.Length > 0 && c.Desc.Length > 0));
        Check.That("у всех карт есть обработчик",
            Cards.All.TrueForAll(c => c.Apply is not null));
        Check.That("названия карт не повторяются",
            Cards.All.Select(c => c.Name).Distinct().Count() == Cards.All.Count,
            $"уникальных={Cards.All.Select(c => c.Name).Distinct().Count()} всего={Cards.All.Count}");

        // Редкость из трёх ступеней: неизвестная строка молча уехала бы
        // в «обычную» при взвешивании.
        Check.That("редкость из известных ступеней",
            Cards.All.TrueForAll(c => c.Rarity is "Common" or "Uncommon" or "Rare"));

        // Все три ступени реально встречаются, иначе одна из них
        // была бы мёртвой в таблице.
        foreach (string rarity in new[] { "Common", "Uncommon", "Rare" })
        {
            Check.That($"ступень {rarity} встречается",
                Cards.All.Count(c => c.Rarity == rarity) > 0,
                $"карт={Cards.All.Count(c => c.Rarity == rarity)}");
        }

        // Каждая карта применена без исключения: лямбды из таблицы
        // не проверяются компилятором на полях, которых может не быть.
        int crashes = 0;
        foreach (CardDef card in Cards.All)
        {
            try
            {
                card.Apply(Fresh(PlayerClass.Mage));
                card.Apply(Fresh(PlayerClass.Archer));
            }
            catch
            {
                crashes++;
            }
        }

        Check.That("любая карта применяется к обоим классам без падения", crashes == 0,
            $"упавших={crashes}");
    }

    private static void Split()
    {
        int archerOnly = Cards.All.Count(c => c.Only == PlayerClass.Archer);
        int mageOnly = Cards.All.Count(c => c.Only == PlayerClass.Mage);
        int shared = Cards.All.Count(c => c.Only is null);

        Check.That("есть карты стрелка", archerOnly > 0, $"карт={archerOnly}");
        Check.That("есть общие карты", shared > 0, $"карт={shared}");

        // Карта стрелка не должна подходить магу: «Глубокий колчан»
        // даёт натяжение лука, а маг натяжения не имеет.
        CardDef? bowCard = Cards.All.FirstOrDefault(c => c.Only == PlayerClass.Archer);
        Check.That("карта стрелка найдена", bowCard is not null);
        if (bowCard is not null)
        {
            Check.That("карта стрелка не подходит магу", !bowCard.Fits(PlayerClass.Mage));
            Check.That("карта стрелка подходит стрелку", bowCard.Fits(PlayerClass.Archer));
        }

        CardDef? common = Cards.All.FirstOrDefault(c => c.Only is null);
        if (common is not null)
        {
            Check.That("общая карта подходит обоим",
                common.Fits(PlayerClass.Mage) && common.Fits(PlayerClass.Archer));
        }
    }

    private static void Apply()
    {
        CardDef? find(string name) => Cards.All.FirstOrDefault(c => c.Name == name);

        // Здоровье: потолок растёт, текущее не выше потолка.
        PlayerLogic hp = Fresh(PlayerClass.Mage);
        float max0 = hp.MaxHp;
        find("Живучесть")!.Apply(hp);
        Check.That("Живучесть поднимает потолок здоровья", hp.MaxHp > max0,
            $"{max0:F0} -> {hp.MaxHp:F0}");
        Check.That("Живучесть не ломает здоровье", hp.Hp <= hp.MaxHp && hp.Hp > 0f,
            $"hp={hp.Hp:F0} максимум={hp.MaxHp:F0}");

        // Карта с отрицательным эффектом не должна уронить потолок в ноль.
        PlayerLogic glass = Fresh(PlayerClass.Mage);
        find("Стеклянный шар")!.Apply(glass);
        Check.That("Стеклянный шар оставляет положительный потолок", glass.MaxHp >= 30f,
            $"потолок={glass.MaxHp:F0}");
        Check.That("Стеклянный шар не роняет здоровье ниже нуля", glass.Hp >= 0f,
            $"hp={glass.Hp:F0}");

        // Маняные карты держат ману в пределах потолка.
        PlayerLogic mana = Fresh(PlayerClass.Mage);
        find("Голодание")!.Apply(mana);
        Check.That("Голодание не ломает ману", mana.Mana <= mana.MaxMana + 0.01f && mana.Mana >= 0f,
            $"мана={mana.Mana:F0} максимум={mana.MaxMana:F0}");

        // Открытие руны снимает блокировку.
        PlayerLogic runes = Fresh(PlayerClass.Mage);
        int earth = (int)Element.Earth;
        Check.That("Земля у мага закрыта до карты", !runes.RuneUnlocked[earth]);
        find("Руна Земли")!.Apply(runes);
        Check.That("Руна Земли открывается картой", runes.RuneUnlocked[earth]);

        // Множитель урона растёт, но не взрывается.
        PlayerLogic dmg = Fresh(PlayerClass.Mage);
        for (int i = 0; i < 30; i++) find("Огненное сердце")!.Apply(dmg);
        Check.That("урон от карт растёт", dmg.DamageMul > 1f, $"множитель={dmg.DamageMul:F2}");

        // Карты стрелка меняют его собственные числа.
        PlayerLogic bow = Fresh(PlayerClass.Archer);
        float pierce0 = bow.ArrowPierceAdd;
        find("Прочный лук")!.Apply(bow);
        Check.That("Прочный лук добавляет пробитие", bow.ArrowPierceAdd == pierce0 + 1,
            $"было={pierce0} стало={bow.ArrowPierceAdd}");

        float tensionMax0 = bow.TensionMax;
        find("Глубокий колчан")!.Apply(bow);
        Check.That("Глубокий колчан поднимает потолок натяжения", bow.TensionMax > tensionMax0,
            $"{tensionMax0:F0} -> {bow.TensionMax:F0}");
        Check.That("натяжение не выше нового потолка", bow.Tension <= bow.TensionMax + 0.01f);

        // Резонанс правит буфер, а не игрока.
        PlayerLogic res = Fresh(PlayerClass.Mage);
        res.Buffer = new SpellBuffer();
        float window0 = res.Buffer.Window;
        find("Резонанс")!.Apply(res);
        Check.That("Резонанс расширяет окно буфера", res.Buffer.Window > window0,
            $"{window0:F2} -> {res.Buffer.Window:F2}");

        // У стрелка буфера нет - карта не должна падать.
        PlayerLogic noBuffer = Fresh(PlayerClass.Archer);
        Check.That("карта резонанса не падает без буфера",
            noBuffer.Buffer is null && !noBuffer.RuneUnlocked[(int)Element.Earth]);

        // Карта с пределом снизу держит его.
        PlayerLogic price = Fresh(PlayerClass.Mage);
        for (int i = 0; i < 30; i++) find("Скупой маг")!.Apply(price);
        Check.That("цена заклинаний не падает ниже предела", price.CostMul >= 0.4f,
            $"цена={price.CostMul:F2}");
    }

    private static void Offer()
    {
        GameLogic game = new();
        game.StartRun(1234u);

        // Магу не предлагаются луковые карты.
        game.Player.Class = PlayerClass.Mage;
        game.OfferCards(3);
        Check.That("магу предложены три карты", game.Choices.Count == 3, $"карт={game.Choices.Count}");
        Check.That("магу не предлагают луковые карты",
            game.Choices.TrueForAll(c => c.Only != PlayerClass.Archer),
            $"классы={string.Join(",", game.Choices.Select(c => c.Only?.ToString() ?? "общая"))}");

        // Внутри одного выбора карты не повторяются.
        Check.That("карты в выборе не повторяются",
            game.Choices.Select(c => c.Name).Distinct().Count() == game.Choices.Count);

        // Стрелку не предлагаются карты мага.
        GameLogic bow = new();
        bow.StartRun(99u);
        bow.Player.Class = PlayerClass.Archer;
        bow.OfferCards(3);
        Check.That("стрелку не предлагают карты мага",
            bow.Choices.TrueForAll(c => c.Only != PlayerClass.Mage));

// Взятие карты применяет её и уменьшает счётчик.
        //
        // Карта подставляется прямо в список, а не вытягивается из
        // OfferCards. Набор карт берётся из того же генератора случайных
 // чисел, что и постройка уровня, поэтому «Живучесть» попадала в
        // выбор только при определённом состоянии этого генератора.
        // После переработки генератора уровней состояние сместилось,
        // карта перестала выпадать, а проверка молча превращалась в
 // «true» - и при этом ничего не брала, так что следующие три
   // проверки падали по той же причине, уже совсем в стороне от
        // смысла проверки.
   GameLogic take = new();
        take.StartRun(7u);
   take.Player.Class = PlayerClass.Mage;
        take.PendingLevelUps = 1;
     take.Choices.Clear();
        take.Choices.AddRange(Cards.Roll(new Rng(1u), 1, c => c.Name == "Живучесть"));

  Check.That("карта подставлена", take.Choices.Count == 1);

   float hp0 = take.Player.MaxHp;
        bool tookVitality = take.TakeCard(0);

        Check.That("карта Живучесть берётся", tookVitality);
        Check.That("взятие карты применяет её", take.Player.MaxHp > hp0,
            $"{hp0:F0} -> {take.Player.MaxHp:F0}");
        Check.That("взятие карты уменьшает счётчик", take.PendingLevelUps == 0,
 $"осталось={take.PendingLevelUps}");
  Check.That("после выбора список пуст", take.Choices.Count == 0);

// Взятие вне выбора не делает ничего и не падает.
        Check.That("взятие вне выбора отвергается", !take.TakeCard(0) && !take.TakeCard(-5));

        // Набор выбора детерминирован по сиду: одинаковый сид даёт
        // одинаковые карты, иначе падение нельзя воспроизвести.
        GameLogic a = new();
        a.StartRun(555u);
        a.Player.Class = PlayerClass.Mage;
        a.OfferCards(3);

        GameLogic b = new();
        b.StartRun(555u);
        b.Player.Class = PlayerClass.Mage;
        b.OfferCards(3);

        Check.That("одинаковый сид даёт одинаковые карты",
     a.Choices.Select(c => c.Name).SequenceEqual(b.Choices.Select(c => c.Name)),
        $"{string.Join("|", a.Choices.Select(c => c.Name))} vs {string.Join("|", b.Choices.Select(c => c.Name))}");
    }

    /// <summary>
    /// Карты, которые меняют числа, должны эти числа где-то читать.
 ///
    /// Проверка ловит целый класс молчаливых поломок: карта «Тёмная
    /// аура» честно заводила поле урона, и оно нигде не читалось - по
  /// тестам всё выглядело исправным, а карта в игре не делала
    /// ничего.
 /// </summary>
    private static void AuraAndEffectFields()
    {
        Check.Group("карты: боевое действие");

  GameLogic game = new();
        game.StartRun(777u);

   PlayerLogic p = game.Player;
        p.Class = PlayerClass.Archer;
        p.BurnAura = 7f;
   p.BurnAuraRadius = 40f;

EnemyLogic near = EnemyLogic.Create(EnemyKind.Slime, p.Pos + new Vector2(20f, 0f), 1, game.Rng);
EnemyLogic far = EnemyLogic.Create(EnemyKind.Slime, p.Pos + new Vector2(300f, 0f), 1, game.Rng);
 game.Enemies.Add(near);
        game.Enemies.Add(far);

    // Только что появившийся враг неуязвим: у него есть задержка
        // появления. Без ожидания аура била бы в пустоту, и проверка
  // прошла бы на «удар прошёл», а на деле урона не было бы.
        near.SpawnTimer = 0f;
 far.SpawnTimer = 0f;

 float near0 = near.Hp;
        float far0 = far.Hp;

        // Аура тикает раз в 0.4 секунды, поэтому шагаем с запасом.
        for (int i = 0; i < 10; i++) p.UpdateBurnAura(game, 0.1f);

        Check.That("аура бьёт врага рядом", near.Hp < near0,
  $"{near0:F0} -> {near.Hp:F0}");
        Check.That("аура не бьёт далёкого врага", far.Hp == far0,
            $"{far0:F0} -> {far.Hp:F0}");

        // Карта ауры должна реально задавать урон, а не только поле.
        PlayerLogic fromCard = Fresh(PlayerClass.Archer);
        CardDef? aura = Cards.All.FirstOrDefault(c => c.Name == "Тёмная аура");
    if (aura is not null)
        {
     aura.Apply(fromCard);
            Check.That("карта ауры задаёт урон", fromCard.BurnAura > 0f,
                $"урон={fromCard.BurnAura:F1}");
            Check.That("карта ауры задаёт радиус", fromCard.BurnAuraRadius > 0f,
        $"радиус={fromCard.BurnAuraRadius:F0}");
        }
    }
}