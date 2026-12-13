using AetherSequence.Art;
using AetherSequence.Combat;
using AetherSequence.Simulation;
using Godot;

namespace AetherSequence.Game;

internal sealed partial class SimRenderer
{
    private void SetupArrowArt() => AddChild(new ArrowGroundLayer
    {
        Name = "ArrowGround", Game = _game, ZIndex = -1, Material = _magicMaterial,
        TextureFilter = TextureFilterEnum.Nearest,
    });

    /// <summary>Ground artwork stays below bodies and never reveals enemies.</summary>
    private sealed partial class ArrowGroundLayer : Node2D
    {
        internal GameLogic Game = null!;
        public override void _Process(double delta) => QueueRedraw();
        private void Sprite(Element element, int frame, System.Numerics.Vector2 pos, float radius, float alpha)
        {
            var tex = ArrowSheets.Frame(element, "impact", frame);
            if (tex is null) return;
            float side = Math.Clamp(radius * 2, 12, 144);
            DrawTextureRect(tex, new Rect2(pos.X - side / 2, pos.Y - side / 2, side, side), false, new Color(1, 1, 1, alpha));
        }
        public override void _Draw()
        {
            foreach (var mark in Game.Player.Marks.Marks)
                Sprite(mark.Owner, 1 + VisualTimeline.Loop(mark.MaxLife - mark.Life, 2, 6), mark.Pos, mark.Radius, MathF.Min(1, mark.Life * 3) * .55f);
            foreach (var zone in Game.Player.Zones.Zones)
            {
                bool waiting = zone.Form == ArrowForm.Trap && !zone.Armed;
                Sprite(zone.Element, waiting ? 0 : 1 + VisualTimeline.Loop(zone.Age, 2, 7), zone.Pos, zone.Radius, waiting ? .25f : .65f);
            }
            foreach (var cast in Game.Effects.CastSprites)
            {
                if (!cast.Sheet.StartsWith("arrow-", StringComparison.Ordinal)) continue;
                string tag = cast.Sheet[6..];
                int element = Array.IndexOf(Elements.Tags, tag);
                if (element < 0) continue;
                Sprite((Element)element, VisualTimeline.Once(cast.Age, cast.Life, 4), cast.Pos, cast.Size / 2, MathF.Min(1, (1 - cast.T01) * 5));
            }
        }
    }
}
