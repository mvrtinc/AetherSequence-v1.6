namespace AetherSequence.Core;

/// <summary>Размер раскладки зависит от масштаба: панели сохраняют привязку к краям.</summary>
internal readonly record struct HudLayout(float Scale, float Width, float Height)
{
    public static HudLayout Compute(float viewportWidth, float viewportHeight, float uiScale, bool fitWindow)
    {
        float width = MathF.Max(1f, viewportWidth);
        float height = MathF.Max(1f, viewportHeight);
        float scale = Math.Clamp(uiScale, 0.8f, 1.4f);
        if (fitWindow) scale *= GameMath.UniformUiScale(width, height);
        return new HudLayout(scale, width / scale, height / scale);
    }

    // Между левыми полосами и центральной надписью глубины нужен зазор.
    public static float VitalsWidth(float layoutWidth) => MathF.Min(320f, layoutWidth * 0.3f);
}
