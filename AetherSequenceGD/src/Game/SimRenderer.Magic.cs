using AetherSequence.Art;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Simulation;
using Godot;

namespace AetherSequence.Game;

internal sealed partial class SimRenderer
{
    private readonly CanvasItemMaterial _magicMaterial = new() { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded };

    private void SetupMagicArt()
    {
        AddChild(new MageEffectsLayer
        {
            Name = "MageEffects", Game = _game, ZIndex = -1, Material = _magicMaterial,
            TextureFilter = TextureFilterEnum.Nearest,
        });
    }

    /// <summary>Own magic emits light visually without revealing any undiscovered creature.</summary>
    private sealed partial class MageEffectsLayer : Node2D
    {
        internal GameLogic Game = null!;
        public override void _Process(double delta) => QueueRedraw();
        private void Sprite(string key, float progress, Vector2 center, Vector2 size, float alpha, float angle = 0)
        {
            var frame = SpellSheets.Frame(key, progress);
            if (frame is null) return;
            DrawSetTransform(center, angle);
            DrawTextureRect(frame, new Rect2(-size * .5f, size), false, new Color(1, 1, 1, alpha));
            DrawSetTransform(Vector2.Zero);
        }
        public override void _Draw()
        {
            foreach (var telegraph in Game.Effects.Telegraphs)
            {
                if (telegraph.Hostile || telegraph.Sheet?.StartsWith("c16-", StringComparison.Ordinal) != true) continue;
                float progress = 1 - GameMath.Clamp01(telegraph.Timer / Math.Max(.001f, telegraph.MaxTimer));
                Vector2 target = GameMath.ToGodot(telegraph.Pos);
                DrawArc(target, telegraph.Radius, 0, Mathf.Tau, 32, new Color(telegraph.Color, .34f), .6f);
                for (int i = 0; i < 4; i++)
                {
                    Vector2 d = Vector2.FromAngle(i * Mathf.Pi * .5f + Mathf.Pi * .25f);
                    DrawLine(target + d * telegraph.Radius * .82f, target + d * telegraph.Radius, new Color(telegraph.Color, .55f), .8f);
                }
                Vector2 falling = target + new Vector2(-.3f, -1) * (telegraph.Radius * 3 + 40) * (1 - progress);
                Sprite(telegraph.Sheet, 0, falling, Vector2.One * telegraph.Radius * 2.4f, MathF.Min(1, progress * 3));
            }
            foreach (var f in Game.Effects.Fields)
            {
                if (f.Hostile || !f.Sheet.StartsWith("c16-", StringComparison.Ordinal)) continue;
                float age = f.MaxLife - f.Life;
                float alpha = MathF.Min(1, age * 8) * MathF.Min(1, f.Life * 4);
                float phase = age < .18f ? age / .18f * .5f : f.Life < .22f ? .75f : .25f + ((int)(age * 7) % 2) * .25f;
                Sprite(f.Sheet, phase, GameMath.ToGodot(f.Pos), Vector2.One * f.Radius * 2.25f, alpha * .82f);
            }
            foreach (var cast in Game.Effects.CastSprites)
            {
                if (!cast.Sheet.StartsWith("c16-", StringComparison.Ordinal)) continue;
                float fade = MathF.Min(1, (1 - cast.T01) * 5);
                Sprite(cast.Sheet, cast.T01, GameMath.ToGodot(cast.Pos), Vector2.One * cast.Size, fade, cast.Rotation);
            }
            foreach (var b in Game.Effects.Beams)
            {
                if (b.Sheet?.StartsWith("c16-", StringComparison.Ordinal) != true) continue;
                Vector2 start = GameMath.ToGodot(b.Start), end = GameMath.ToGodot(b.End);
                float life = GameMath.Clamp01(b.Life / Math.Max(.001f, b.MaxLife));
                float width = b.Perpendicular.Length() * 2;
                Sprite(b.Sheet, 1 - life, (start + end) * .5f, new Vector2((end - start).Length(), width * 3), MathF.Min(1, life * 4), (end - start).Angle());
            }
        }
    }
}
