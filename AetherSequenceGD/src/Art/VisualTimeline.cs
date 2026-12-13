namespace AetherSequence.Art;

/// <summary>Pure visual timing. Never changes simulation time, RNG or combat.</summary>
internal static class VisualTimeline
{
    // Godot coordinates: east, south, west, north. Boundaries belong clockwise.
    public static int Direction(float angle)
    {
        if (!float.IsFinite(angle)) return 0;
        float turn = (angle % MathF.Tau + MathF.Tau) % MathF.Tau;
        return (int)MathF.Floor((turn + MathF.PI / 4) / (MathF.PI / 2)) % 4;
    }

    public static int Loop(float age, int frames, float fps)
    {
        if (frames <= 1 || !float.IsFinite(age) || !float.IsFinite(fps) || age <= 0 || fps <= 0) return 0;
        double phase = (double)age * fps % frames;
        return (int)phase;
    }

    public static int Once(float elapsed, float duration, int frames)
    {
        if (frames <= 1 || !float.IsFinite(elapsed) || elapsed <= 0) return 0;
        if (!float.IsFinite(duration) || duration <= 0) return frames - 1;
        return (int)Math.Min(frames - 1, Math.Clamp((double)elapsed / duration, 0, 1) * frames);
    }
}
