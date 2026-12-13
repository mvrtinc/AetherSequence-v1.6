namespace AetherSequence.Entities.Samurai;

/// <summary>
/// Баланс Самурая. Все числа собраны здесь и больше нигде не дублируются.
///
/// Мир измеряется в пикселях, поэтому значения из задания указаны прямо
/// в пикселях: менять их пришлось бы только если бы сцена перешла на другую
/// единицу длины. Шаг таймера везде берётся из дельты игрового времени, а не
/// из числа кадров.
/// </summary>
internal static class SamuraiTuning
{
    public const float BreathMax = 100f;
    public const float DashBreathCost = 36f;
    public const float BreathRegen = 22f;
    public const float BreathRegenDelay = 1.15f;
    public const float DashBreathRefundCap = 8f;
    // --- Рывок-рассечение.

    /// <summary>Дальность рывка в пикселях. Указана по прямой, без нормализации угла.</summary>
    public const float DashDistance = 190f;

    /// <summary>Длительность рывка, секунды.</summary>
    public const float DashTime = 0.16f;

    /// <summary>Восстановление после рывка, секунды.</summary>
    public const float DashRecovery = 0.25f;

    /// <summary>Базовый урон одного рассечения.</summary>
    public const float BaseDamage = 26f;

    /// <summary>
    /// Ширина луча рассечения вокруг отрезка рывка, пиксели.
    ///
    /// Отрезок, а не только конечная точка: игрок должен попадать тем,
    /// кого пролетел сквозь, а не тем, кто стоял ровно в конце.
    /// </summary>
    public const float SlashWidth = 13f;

    /// <summary>Половина радиуса, который считается попаданием по цели.</summary>
    public const float SlashPadding = 6f;

    /// <summary>
    /// Неуязвимость на активной фазе рывка, секунды.
    ///
    /// Только на рывке: между рывками Самурай обычный, иначе он был бы
    /// неуязвимым постоянно.
    /// </summary>
    public const float DashInvuln = 0.20f;

    /// <summary>Отбрасывание врага ударом, пиксели в секунду.</summary>
    public const float Knockback = 150f;

    /// <summary>Оглушение от попадания, секунды.</summary>
    public const float Stun = 0.18f;

    // --- Цепочка.

    /// <summary>Окно, в которое нужно повторно нажать атаку, секунды.</summary>
    public const float ChainWindow = 0.45f;

    /// <summary>
    /// Максимум рывков в одной цепочке.
    ///
    /// Ограничивает цепочку, даже если игрок жмёт безупречно: бесконечный
    /// ритм снял бы смысл Решимости и убрал уклонение из боя.
    /// </summary>
    public const int MaxChain = 3;

    // --- Решимость.

    public const float ResolveMax = 100f;

    /// <summary>Решимость за первое попадание рывка.</summary>
    public const float ResolveOnHit = 20f;

    /// <summary>Решимость за каждую следующую поражённую цель в том же рывке.</summary>
    public const float ResolvePerExtra = 8f;

    /// <summary>Решимость за убийство.</summary>
    public const float ResolveOnKill = 5f;

    /// <summary>Потолок награды за один рывок без учёта убийств.</summary>
    public const float ResolvePerDashCap = 36f;

/// <summary>
    /// Штраф за рывок без единого попадания.
    ///
    /// Применяется. Промах обрывает цепочку и отнимает Решимость: у
    /// слепого класса в кромешной тьме промахи неизбежны, и без
    /// цены за них цепочка превращалась в бесплатный размен
    /// времени на удары. Сначала штраф убрали как «наказание за
    /// промах», но в темноте промахи не rarer, а чаще, и вышло ровно
    /// то, чего класс не должен давать: ультимейт, ради которого
    /// существует вся цепочка, копился рывками вхолостую.
 ///
/// Число 25 - примерно полтора попадания: <see cref="ResolveOnHit"/>
    /// равен 20. Один промах не обнуляет ресурс целиком, но съедает
    /// ощутимую часть цепочки.
    /// </summary>
    public const float ResolveOnMiss = 25f;

    /// <summary>
    /// Порог, ниже которого промах обнуляет Решимость.
    ///
    /// Отдельного правила нет: при списании 25 и нуле в остатке
    /// результат тот же. Константа оставлена как явная запись того
    /// же правила - если штраф когда-нибудь станет меньше 25, обнуление
    /// придётся включить здесь, иначе оно молча исчезнет.
    /// </summary>
    public const float ResolveWipeBelow = 25f;

    /// <summary>
    /// Естественное убывание Решимости, ноль.
    ///
    /// Ресурс не испаряется: он копится за цепочку и живёт, пока игрок
    /// его не потратит. Единственное, что его уменьшает, - ультимейт.
    /// </summary>
    public const float ResolveDecay = 0f;

    // --- Ультимейт «Тысяча рассечений».

    /// <summary>Радиус выбора целей, пиксели.</summary>
    public const float UltTargetRadius = 300f;

    /// <summary>Максимум рывков в серии.</summary>
    public const int UltMaxSlashes = 6;

    /// <summary>Пауза между ударами ультимейта, секунды.</summary>
    public const float UltHitInterval = 0.12f;

    /// <summary>Завершающая анимация, секунды.</summary>
    public const float UltEndTime = 0.32f;

    /// <summary>
    /// Урон одного удара ультимейта.
    ///
    /// Ниже обычного рассечения: серия короткая, и полный урон за каждый
    /// удар выбивал бы шесть попаданий подряд из крупной цели.
    /// </summary>
    public const float UltDamage = 17f;

    /// <summary>
    /// Множитель урона по боссу.
    ///
    /// Восемь сходящихся ударов по цели, которая и так живёт дольше всех
    /// на уровне, не должны заканчиваться одним ультимейтом.
    /// </summary>
    public const float UltBossDamageMul = 0.45f;

    /// <summary>
    /// Максимум ударов ультимейта по одной цели.
    ///
    /// Второй предел поверх множителя: даже с ослабленным уроном девятый
    /// удар в того же босса не должен выпадать из серии целиком.
    /// </summary>
    public const int UltMaxHitsPerTarget = 3;

    /// <summary>Окно, в которое нужно успеть нажать ультимейт, секунды.</summary>
    public const float UltReadyWindow = 3.5f;

    /// <summary>Дальность авто-рывка ультимейта, пиксели.</summary>
    public const float UltDashDistance = 190f;

    /// <summary>Длительность авто-рывка ультимейта, секунды.</summary>
    public const float UltDashTime = 0.10f;

    // --- Эхо пустоты.

    public const float EchoCooldown = 6f;

    /// <summary>За сколько секунд волна доходит до максимального радиуса.</summary>
    public const float EchoExpand = 0.5f;

    /// <summary>Максимальный радиус волны, пиксели.</summary>
    public const float EchoRadius = 260f;

    /// <summary>Сколько секунд держится контур найденного врага.</summary>
    public const float EchoRevealTime = 2f;

    /// <summary>
    /// Шаг проверки луча эха, пиксели.
    ///
    /// Тот же порядок, что у <see cref="World.Level.LineClear"/>: волна
    /// должна упираться в стену там же, где это делает видимость прицела.
    /// </summary>
    public const float EchoRayStep = 4f;

// --- Общее.

    /// <summary>
    /// Базовый ореол света, ноль.
    ///
    /// У Самурая нет своего света вообще: он слепой, в темноте видит
 /// только стены, а врагов - по эху. Ноль здесь не «слабый свет»,
    /// а признак класса: значение читает <c>LightRig</c>, и при нём
/// узел источника света выключается целиком, а не гасится.
    ///
 /// Раньше здесь стояло 30, и это было моё решение вопреки условию:
    /// в кромешной тьме не видно ни собственных рук, ни врага в упор.
    /// Теперь ориентироваться помогает эхо, и это и есть замысел.
 /// </summary>
    public const float AuraRadius = 0f;

    /// <summary>
    /// Видимость стен в темноте, 0..1.
    ///
 /// Геометрия проступает всегда и одинаково: игрок должен видеть,
 /// где проход, иначе слепой боец не отличит коридор от глухой
    /// стены. Пол и враги при этом остаются невидимыми.
    /// </summary>
    public const float WallVisibility = 0.34f;

    /// <summary>Максимальное здоровье Самурая.</summary>
    public const float MaxHp = 124f;

    /// <summary>Перезарядка рывка вне цепочки, секунды.</summary>
    public const float DashCooldown = 0.40f;

    /// <summary>Шанс крита.</summary>
    public const float CritChance = 0.18f;
}
