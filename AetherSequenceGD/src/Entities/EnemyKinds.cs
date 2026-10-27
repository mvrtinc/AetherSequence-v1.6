namespace AetherSequence.Entities;

internal enum EnemyKind
{
    Slime,
    MiniSlime,
    Knight,
    Shade,
    Sentinel,
    Boss,
}

/// <summary>Какой из трёх боссов стоит на глубине 5 / 10 / 15.</summary>
internal enum BossKind
{
    Warden,      // Страж Эфира - глубина 5
    RotKing,     // Гнилой Король - глубина 10
    AshGolem,    // Пепельный Голем - глубина 15
}
