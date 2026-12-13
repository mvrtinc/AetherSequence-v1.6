namespace AetherSequence.Entities;

/// <summary>Первый проход v3: давление по роли, без ускорения предупреждений.</summary>
internal static class EnemyPressure
{
    public static float AttackRate(EnemyLogic enemy) => enemy.IsBoss ? 1.3f
        : enemy.Kind == EnemyKind.Sentinel ? 1.8f : 1.5f;

    public static void Apply(EnemyLogic enemy)
    {
        enemy.Hp = enemy.MaxHp *= enemy.IsBoss ? 1.35f : 1.5f;
        enemy.ContactDamage *= 1.55f;
        enemy.Speed *= enemy.Kind switch
        {
            EnemyKind.Slime => 1.5f,
            EnemyKind.MiniSlime => 1.4f,
            EnemyKind.Knight => 1.5f,
            EnemyKind.Shade => 1.35f,
            EnemyKind.Sentinel => 1.4f,
            _ => 1.3f,
        };
    }
}
