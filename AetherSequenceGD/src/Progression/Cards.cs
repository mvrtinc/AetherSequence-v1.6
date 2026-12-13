using AetherSequence.Art;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using Color = Godot.Color;

namespace AetherSequence.Progression;

// Точечное включение nullable, см. PlayerLogic.
#nullable enable

/// <summary>
/// Карта: награда за повышение уровня.
///
/// Это таблица, а не поведение. Применение карты описано лямбдой над
/// игроком, потому что все карты правят его поля напрямую и отдельный
/// интерфейс из сорока реализаций тут ничего бы не дал.
/// </summary>
internal sealed class CardDef
{
    public string Name = string.Empty;
    public string Desc = string.Empty;
    public string Rarity = "Common";
    public Color Color = GameMath.Rgb(159, 179, 200);
    public Action<PlayerLogic> Apply = _ => { };
    public int MaxStacks = 3;
    public Func<PlayerLogic, bool> Available = _ => true;

    /// <summary>
    /// Класс, которому карта принадлежит.
    ///
    /// null - карта для обоих классов. Стрелок получает руны кнопкой, а не
    /// прогрессом, поэтому карты мага про ману ему просто нечего давать.
    /// </summary>
    public PlayerClass? Only = null;

    /// <summary>Подходит ли карта этому персонажу.</summary>
    public bool Fits(PlayerClass cls) => Only is null || Only == cls;

    /// <summary>
    /// Редкость словами для интерфейса.
    ///
    /// В таблице лежит английский ключ: по нему считается вес при наборе,
    /// и строка в ключе ломалась бы опечаткой молча. Игрок при этом видит
    /// русский текст - ключ не для него.
    /// </summary>
    public string RarityName => Rarity switch
    {
        "Rare" => "РЕДКАЯ",
        "Uncommon" => "НЕОБЫЧНАЯ",
        _ => "ОБЫЧНАЯ",
    };
}

/// <summary>
/// База карт: 40 карт, из них 14 стрелковых.
///
/// Перенесена из старой версии без правок в числах. Различаются три вещи:
/// цвет, Godot.Color вместо System.Drawing, и ResonanceWindow - в старой
/// версии это было поле игрока, а теперь это <c>SpellBuffer.Window</c>.
/// Карты про резонанс правят буфер напрямую, потому что окно смешивания
/// принадлежит ему, а не персонажу.
/// </summary>
internal static class Cards
{
    public static readonly List<CardDef> All = new();

    private static void Add(CardDef card)
    {
        // Ресурсы и руны мага не являются универсальными наградами.
        if (card.Only is null && card.Name is "Глубокий колодец" or "Быстрый поток" or "Кровавый ритуал"
            or "Скупой маг" or "Дыхание эфира" or "Резонанс" or "Руна Земли" or "Двойной залп"
            or "Катализатор" or "Жажда силы" or "Руна Света" or "Сердце Аэтера" or "Мастер резонанса" or "Голодание")
            card.Only = PlayerClass.Mage;
        if (card.Rarity == "Rare") card.MaxStacks = 1;
        switch (card.Name)
        {
            case "Руна Земли": card.Available = p => !p.RuneUnlocked[(int)Element.Earth]; card.MaxStacks = 1; break;
            case "Руна Света": card.Available = p => !p.RuneUnlocked[(int)Element.Light]; card.MaxStacks = 1; break;
            case "Целитель": card.Available = p => p.Hp < p.MaxHp - 10f; card.MaxStacks = 99; break;
            case "Скупой маг": card.Available = p => p.CostMul > 0.4f; break;
            case "Магический барьер": card.Available = p => p.DamageTakenMul > 0.35f; break;
            case "Вечная тетива": card.Available = p => p.TensionCostMul > 0.5f; break;
            case "Раскалённый пробой": card.MaxStacks = 1; card.Available = p => !p.PierceFireTrail; break;
            case "Золотая струна": card.Available = p => !p.PerfectCritAlways; break;
            case "Добивание": card.Available = p => !p.QuickFinish; break;
        }
        All.Add(card);
    }

    static Cards()
    {
        Add(new CardDef
        {
            Name = "Живучесть",
            Desc = "+35 к максимуму здоровья",
            Apply = p =>
            {
           p.MaxHp += 35f;
                p.Hp += 35f;
   },
        });
        Add(new CardDef
        {
            Name = "Глубокий колодец",
        Desc = "+25 к максимуму маны",
            Apply = p =>
            {
                p.MaxMana += 25f;
                p.Mana = MathF.Min(p.MaxMana, p.Mana + 25f);
            },
        });
        Add(new CardDef
        {
      Name = "Быстрый поток",
            Desc = "+3 к восстановлению маны в секунду",
            Apply = p => p.ManaRegen += 3f,
        });
        Add(new CardDef
        {
 Name = "Огненное сердце",
            Desc = "+25% к урону всех атак",
            Apply = p => p.DamageMul += 0.25f,
        });
        Add(new CardDef
        {
            Name = "Ученик мастера",
            Desc = "+20% получаемого опыта",
  Apply = p => p.XpMul += 0.2f,
   });
        Add(new CardDef
        {
    Name = "Целитель",
      Desc = "Немедленно восстановить 45 здоровья",
   Apply = p => p.Heal(45f),
   });
        Add(new CardDef
        {
 Name = "Лёгкий рывок",
            Desc = "-18% к перезарядке рывка",
Apply = p => p.DashCooldown *= 0.82f,
    });
        Add(new CardDef
        {
   Name = "Кровавый ритуал",
    Desc = "Убийства восстанавливают 2.5 маны",
        Apply = p => p.ManaOnKill += 2.5f,
        });
        Add(new CardDef
     {
   Name = "Стеклянный шар",
    Desc = "+45% урона всех атак, но -22 здоровья",
            Apply = p =>
  {
                p.DamageMul += 0.45f;
        p.MaxHp = MathF.Max(30f, p.MaxHp - 22f);
       p.Hp = MathF.Min(p.Hp, p.MaxHp);
      },
     });
        Add(new CardDef
        {
Name = "Скупой маг",
     Desc = "-9% к стоимости заклинаний",
            Apply = p => p.CostMul = MathF.Max(0.4f, p.CostMul - 0.09f),
    });
        Add(new CardDef
        {
            Name = "Дыхание эфира",
  Desc = "Рывок возвращает 5 маны",
            Apply = p => p.ManaOnDash += 5f,
        });

   Add(new CardDef
        {
            Name = "Резонанс",
            Desc = "Окно смешивания стихий +0.22с",
      Rarity = "Uncommon",
 Color = GameMath.Rgb(78, 201, 176),
            Apply = p => WidenResonance(p, 0.22f),
        });
  Add(new CardDef
        {
            Name = "Руна Земли",
    Desc = "Открывает стихию Земли (клавиша 4)",
            Rarity = "Uncommon",
            Color = GameMath.Rgb(78, 201, 176),
        Apply = p => p.RuneUnlocked[(int)Element.Earth] = true,
  });
    Add(new CardDef
        {
        Name = "Двойной залп",
            Desc = "Снарядные заклинания выпускают +1 снаряд",
            Rarity = "Uncommon",
 Color = GameMath.Rgb(78, 201, 176),
 Apply = p => p.ExtraBolts += 1,
});
        Add(new CardDef
        {
      Name = "Критический поток",
      Desc = "+12% шанса критического удара (x2 урона)",
     Rarity = "Uncommon",
 Color = GameMath.Rgb(78, 201, 176),
            Apply = p => p.CritChance += 0.12f,
        });
   Add(new CardDef
        {
            Name = "Вампиризм",
    Desc = "Восстанавливает 5% здоровья от урона",
        Rarity = "Uncommon",
 Color = GameMath.Rgb(78, 201, 176),
            Apply = p => p.Lifesteal += 0.05f,
        });
        Add(new CardDef
        {
            Name = "Магический барьер",
            Desc = "-15% получаемого урона",
            Rarity = "Uncommon",
   Color = GameMath.Rgb(78, 201, 176),
Apply = p => p.DamageTakenMul = MathF.Max(0.35f, p.DamageTakenMul - 0.15f),
  });
   Add(new CardDef
        {
            Name = "Катализатор",
   Desc = "+45% урона резонансных фузий",
            Rarity = "Uncommon",
Color = GameMath.Rgb(78, 201, 176),
            Apply = p => p.FusionDamageMul += 0.45f,
});
        Add(new CardDef
        {
  Name = "Тёмная аура",
 Desc = "Враги в радиусе 40 получают 7 урона в секунду",
            Rarity = "Uncommon",
            Color = GameMath.Rgb(78, 201, 176),
     Apply = p =>
  {
      p.BurnAura += 7f;
  p.BurnAuraRadius = 40f;
            },
    });
        Add(new CardDef
        {
            Name = "Фазовый шаг",
            Desc = "-30% перезарядка рывка, рывок дешевле",
    Rarity = "Uncommon",
Color = GameMath.Rgb(78, 201, 176),
    Apply = p =>
 {
        p.DashCooldown *= 0.7f;
   p.DashCost = MathF.Max(0f, p.DashCost - 1.5f);
      },
        });
    Add(new CardDef
        {
        Name = "Жажда силы",
            Desc = "+7 маны в секунду, -15 к максимуму маны",
 Rarity = "Uncommon",
  Color = GameMath.Rgb(78, 201, 176),
  Apply = p =>
   {
      p.ManaRegen += 7f;
           p.MaxMana = MathF.Max(40f, p.MaxMana - 15f);
     p.Mana = MathF.Min(p.Mana, p.MaxMana);
            },
        });
        Add(new CardDef
        {
 Name = "Точность",
       Desc = "+35% к урону всех атак",
        Rarity = "Uncommon",
 Color = GameMath.Rgb(78, 201, 176),
       Apply = p => p.DamageMul += 0.35f,
        });

        Add(new CardDef
        {
            Name = "Руна Света",
   Desc = "Открывает стихию Света (клавиша 6)",
         Rarity = "Rare",
      Color = Palette.Gold,
     Apply = p => p.RuneUnlocked[(int)Element.Light] = true,
     });
      Add(new CardDef
     {
      Name = "Сердце Аэтера",
            Desc = "Восполняет ману, +20 к её максимуму",
     Rarity = "Rare",
   Color = Palette.Gold,
  Apply = p =>
       {
       p.MaxMana += 20f;
      p.Mana = p.MaxMana;
            },
    });
        Add(new CardDef
{
            Name = "Мастер резонанса",
            Desc = "+0.35с окна фузий и +30% их урона",
   Rarity = "Rare",
Color = Palette.Gold,
            Apply = p =>
       {
       WidenResonance(p, 0.35f);
        p.FusionDamageMul += 0.3f;
            },
        });
    Add(new CardDef
        {
            Name = "Голодание",
            Desc = "+20% урона, +40 маны, -3 реген маны",
            Rarity = "Rare",
    Color = Palette.Gold,
            Apply = p =>
 {
        p.DamageMul += 0.2f;
      p.MaxMana += 40f;
      p.ManaRegen = MathF.Max(2f, p.ManaRegen - 3f);
      p.Mana = MathF.Min(p.MaxMana, p.Mana + 40f);
     },
        });
        Add(new CardDef
  {
  Name = "Абсолютная воля",
  Desc = "-25% получаемого урона, +25 здоровья",
            Rarity = "Rare",
            Color = Palette.Gold,
      Apply = p =>
   {
 p.DamageTakenMul = MathF.Max(0.3f, p.DamageTakenMul - 0.25f);
   p.MaxHp += 25f;
                p.Hp = MathF.Min(p.MaxHp, p.Hp + 25f);
   },
     });
        Add(new CardDef
        {
     Name = "Скорострельность",
            Desc = "-40% к перезарядке рывка",
            Rarity = "Rare",
   Color = Palette.Gold,
Apply = p => p.SpellCooldownMul = MathF.Max(0.4f, p.SpellCooldownMul - 0.4f),
});
      Add(new CardDef
 {
       Name = "Второе сердце",
            Desc = "+60 к максимуму здоровья",
Rarity = "Rare",
            Color = Palette.Gold,
  Apply = p =>
   {
   p.MaxHp += 60f;
     p.Hp = p.MaxHp;
            },
        });

    AddArcherCards();
    AddSamuraiCards();
    }

    /// <summary>
    /// Расширить окно смешивания стихий.
    ///
    /// В старой версии окно было полем игрока и копировалось в буфер при
 /// касте. Здесь окно принадлежит буферу, поэтому карта должна дотянуться
    /// до него. Если буфера нет (стрелок), карта просто ничего не делает:
    /// резонанс для мага, и у стрелка его механики нет.
    /// </summary>
    private static void WidenResonance(PlayerLogic p, float seconds)
    {
        if (p.Buffer is null) return;
        p.Buffer.Window += seconds;
    }

  /// <summary>
    /// Карты стрелка.
    ///
    /// Смысл каждой карты - в его собственном цикле, а не в общих числах
    /// маны. Карта, которая даёт ману стрелку, была бы пустой: он её
    /// не тратит.
    /// </summary>
    private static void AddArcherCards()
    {
      // --- Обычные.

Add(new CardDef
        {
   Name = "Точная рука",
            Desc = "+18% урона стрел",
  Only = PlayerClass.Archer,
        Color = GameMath.Rgb(150, 220, 140),
            Apply = p => p.DamageMul += 0.18f,
        });
Add(new CardDef
  {
 Name = "Короткий натяг",
 Desc = "+20% урона быстрых тапов",
 Only = PlayerClass.Archer,
    Color = GameMath.Rgb(150, 220, 140),
Apply = p => p.TapDamageBonus += 0.2f,
 });
    Add(new CardDef
        {
       Name = "Прочный лук",
            Desc = "Стрелы пробивают на одну цель больше",
            Only = PlayerClass.Archer,
        Color = GameMath.Rgb(150, 220, 140),
      Apply = p => p.ArrowPierceAdd += 1,
        });
        Add(new CardDef
        {
    Name = "Глубокий колчан",
   Desc = "+20 к максимуму натяжения",
            Only = PlayerClass.Archer,
            Color = GameMath.Rgb(150, 220, 140),
            Apply = p =>
       {
       p.TensionMaxBonus += 20f;
     p.Tension = MathF.Min(p.Tension, p.TensionMax);
     },
  });

    // --- Необычные.

        Add(new CardDef
 {
            Name = "Длинная тетива",
 Desc = "+25% дальности выстрелов",
            Rarity = "Uncommon",
   Only = PlayerClass.Archer,
     Color = GameMath.Rgb(78, 201, 176),
            Apply = p => p.ArrowRangeMul += 0.25f,
        });
   Add(new CardDef
        {
            Name = "Вечная тетива",
            Desc = "-15% к расходу натяжения (минимум 50%)",
 Rarity = "Uncommon",
         Only = PlayerClass.Archer,
    Color = GameMath.Rgb(78, 201, 176),
            Apply = p => p.TensionCostMul = MathF.Max(0.5f, p.TensionCostMul - 0.15f),
});
        Add(new CardDef
   {
            Name = "Острый слух",
 Desc = "+45% получаемого фокуса",
    Rarity = "Uncommon",
            Only = PlayerClass.Archer,
            Color = GameMath.Rgb(78, 201, 176),
            Apply = p => p.FocusGainMul += 0.45f,
   });
    Add(new CardDef
{
  Name = "Живучий след",
     Desc = "Следы от рун живут дольше и жгут сильнее",
 Rarity = "Uncommon",
            Only = PlayerClass.Archer,
      Color = GameMath.Rgb(78, 201, 176),
   Apply = p => p.MarkPowerMul += 0.4f,
 });
  Add(new CardDef
        {
     Name = "Меткий глаз",
            Desc = "+30% бонуса за дальность",
            Rarity = "Uncommon",
            Only = PlayerClass.Archer,
  Color = GameMath.Rgb(78, 201, 176),
     Apply = p => p.RangeBonusAdd += 0.3f,
    });

        // --- Редкие.

        Add(new CardDef
        {
   Name = "Золотая струна",
      Desc = "Идеальный выстрел всегда идёт с критом",
            Rarity = "Rare",
            Only = PlayerClass.Archer,
     Color = Palette.Gold,
 Apply = p => p.PerfectCritAlways = true,
        });
 Add(new CardDef
        {
            Name = "Колчан теней",
    Desc = "Цепные приёмы перескакивают на две цели больше",
     Rarity = "Rare",
  Only = PlayerClass.Archer,
   Color = Palette.Gold,
            Apply = p => p.ChainAdd += 2,
        });
        Add(new CardDef
        {
 Name = "Пепел и угли",
            Desc = "+70% урона фьюзий и следов",
Rarity = "Rare",
            Only = PlayerClass.Archer,
            Color = Palette.Gold,
  Apply = p => p.MarkPowerMul += 0.7f,
        });
        Add(new CardDef
        {
  Name = "Бесконечная нить",
  Desc = "Фокус не тратится, а растёт сам",
        Rarity = "Rare",
         Only = PlayerClass.Archer,
            Color = Palette.Gold,
            Apply = p =>
            {
       p.FocusCostMul = MathF.Max(0f, p.FocusCostMul - 1f);
    p.FocusRegen = MathF.Max(p.FocusRegen, 7f);
    },
    });

    // --- Карты-модификаторы техник (ECHOES).
    //
    // Ровно три, и каждая меняет один конкретный приём колчана: не
    // «стрелок бьёт сильнее», а «этот приём начал делать то, чего раньше
    // не делал». Поэтому здесь нет ни процента к общему урону, ни цепочек
    // срабатываний - только новое поведение у существующей техники.
    Add(new CardDef
    {
        Name = "Раскалённый пробой",
        Desc = "ПРОБОЙ оставляет огненный след по пути полёта",
        Rarity = "Uncommon",
        Only = PlayerClass.Archer,
        Color = GameMath.Rgb(78, 201, 176),
        Apply = p => p.PierceFireTrail = true,
    });
    Add(new CardDef
    {
        Name = "Щедрый залп",
        Desc = "ЗАЛП выпускает +1 стрелу, натяжение дороже",
        Rarity = "Uncommon",
        Only = PlayerClass.Archer,
        Color = GameMath.Rgb(78, 201, 176),
        Apply = p =>
        {
            p.VolleyCountAdd += 1;
            p.VolleyCostMul = MathF.Min(2f, p.VolleyCostMul + 0.5f);
        },
    });
    Add(new CardDef
    {
        Name = "Добивание",
        Desc = "БЫСТРЫЙ наносит +50% урона целям ниже 35% здоровья",
        Rarity = "Rare",
        Only = PlayerClass.Archer,
        Color = Palette.Gold,
        Apply = p => p.QuickFinish = true,
    });
    }

    /// <summary>
    /// Набросить несколько карт на выбор.
    ///
    /// Карты не повторяются внутри одного выбора: три одинаковых «Живучести»
 /// подряд сделали бы выбор бессмысленным - игрок всё равно взял бы одну.
 /// </summary>
    private static void AddSamuraiCards()
    {
        void Samurai(string name, string desc, Action<PlayerLogic> apply, string rarity = "Uncommon")
            => Add(new CardDef { Name = name, Desc = desc, Apply = apply, Rarity = rarity,
                Only = PlayerClass.Samurai, Color = rarity == "Rare" ? Palette.Gold : GameMath.Rgb(120, 232, 214) });
        Samurai("Острый клинок", "+30% урона рассечений и ультимейта", p => p.DamageMul += 0.3f, "Common");
        Samurai("Глубокое дыхание", "+35% Решимости и возврата Дыхания за попадание рывком", p => p.SamuraiBreathMul += 0.35f);
        Samurai("Широкая дуга", "+25% ширины рассечения", p => p.SamuraiWidthMul += 0.25f);
        Samurai("Тихий отзвук", "-35% к перезарядке эха", p => p.SamuraiEchoMul *= 0.65f);
        Samurai("Непрерывный танец", "+50% времени на продолжение цепочки", p => p.SamuraiChainMul += 0.5f);
        Samurai("Последний вздох", "+20% шанса критического удара", p => p.CritChance += 0.2f, "Rare");
    }

    public static List<CardDef> Roll(Rng rng, int count, Func<CardDef, bool>? filter = null)
    {
        List<CardDef> pool = new();
        foreach (CardDef card in All)
     {
     if (filter is not null && !filter(card)) continue;
      pool.Add(card);
        }

        List<CardDef> result = new();
        while (result.Count < count && pool.Count > 0)
        {
  CardDef? chosen = null;
     int guard = 0;
         while (guard++ < 40)
   {
         CardDef candidate = WeightedPick(rng, pool);
         if (!result.Contains(candidate))
      {
          chosen = candidate;
        break;
          }
    }

    chosen ??= pool[rng.Next(0, pool.Count)];
   result.Add(chosen);
     pool.Remove(chosen);
        }

        return result;
    }

    /// <summary>
    /// Взвешенный выбор: редкие карты выпадают реже.
 ///
    /// Веса подобраны так, чтобы «Редкая» была событием, а не наградой:
    /// примерно одна на два десятка обычных.
    /// </summary>
    private static CardDef WeightedPick(Rng rng, List<CardDef> pool)
    {
    int total = 0;
        foreach (CardDef card in pool) total += Weight(card);
        int roll = rng.Next(0, Math.Max(1, total));
        foreach (CardDef card in pool)
     {
  roll -= Weight(card);
      if (roll < 0) return card;
   }

        return pool[pool.Count - 1];
    }

    private static int Weight(CardDef card) => card.Rarity switch
    {
        "Rare" => 8,
     "Uncommon" => 24,
   _ => 48,
    };
}
