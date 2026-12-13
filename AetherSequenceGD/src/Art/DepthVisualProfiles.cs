namespace AetherSequence.Art;

internal readonly record struct DepthVisualProfile(
    int Depth,
    string Id,
    string Title,
    int FloorVariant,
    int Landmark,
    int DetailStride,
    float DetailOpacity
);

internal static class DepthVisualProfiles
{
    public const int Count = 15;

    private static readonly DepthVisualProfile[] Profiles = new DepthVisualProfile[]
    {
        new(1, "seal-threshold", "Порог Печати", 0, 0, 9, 0.4f),
        new(2, "guard-gallery", "Галерея стражей", 1, 1, 7, 0.43f),
        new(3, "seal-archive", "Архив Печати", 2, 2, 6, 0.46f),
        new(4, "bell-cloister", "Колокольный клуатр", 3, 3, 5, 0.48f),
        new(5, "warden-sanctum", "Святилище Стража", 2, 4, 8, 0.5f),
        new(6, "burial-passages", "Погребальные ходы", 0, 5, 8, 0.4f),
        new(7, "ossuary", "Костницы", 1, 6, 6, 0.44f),
        new(8, "fungal-crypt", "Грибная усыпальница", 2, 7, 5, 0.47f),
        new(9, "decay-chamber", "Палата разложения", 3, 8, 4, 0.48f),
        new(10, "rotten-throne", "Трон Гнилого Короля", 1, 9, 7, 0.5f),
        new(11, "dead-furnaces", "Потухшие горны", 0, 10, 9, 0.4f),
        new(12, "casting-channels", "Литейные каналы", 1, 11, 7, 0.43f),
        new(13, "chain-halls", "Цепные залы", 2, 12, 6, 0.46f),
        new(14, "forge-heart", "Сердце кузни", 3, 13, 5, 0.48f),
        new(15, "golem-crucible", "Горн Пепельного Голема", 1, 14, 8, 0.5f),
    };

    public static DepthVisualProfile ForDepth(int depth) => Profiles[System.Math.Clamp(depth, 1, 15) - 1];
}
