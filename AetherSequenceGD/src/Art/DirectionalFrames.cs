namespace AetherSequence.Art;

/// <summary>Atlas indices shared by body and echo renderers.</summary>
internal static class DirectionalFrames
{
    public static int Actor(int direction, int pose) => Math.Clamp(direction, 0, 3) * 12 + Math.Clamp(pose, 0, 11);
    public static int Mob(int region, int direction, int phase) => Math.Clamp(region, 0, 2) * 16 + Math.Clamp(direction, 0, 3) * 4 + Math.Clamp(phase, 0, 3);
}
