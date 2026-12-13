using System;

namespace AetherSequence.Art;

class Program
{
    static int Main()
    {
        int passed = 0;
        int failed = 0;

        void Assert(bool condition, string name)
        {
            if (condition)
            {
                passed++;
                Console.WriteLine($"[PASS] {name}");
            }
            else
            {
                failed++;
                Console.WriteLine($"[FAIL] {name}");
            }
        }

        try
        {
            for (int frame = 0; frame < 4; frame++)
                Assert(VisualTimeline.Once((frame + .5f) * .1f, .4f, 4) == frame, "Once_EveryFrameGetsTime_" + frame);
            Assert(VisualTimeline.Once(.399f, .4f, 4) == 3, "Once_FinalFrameVisibleBeforeExpiry");
            Assert(VisualTimeline.Loop(float.MaxValue, 4, float.MaxValue) is >= 0 and < 4, "Loop_LargeFiniteValues");
            Assert(VisualTimeline.Direction(0f) == 0, "Direction_East_Zero");
            Assert(VisualTimeline.Direction(MathF.PI / 2f) == 1, "Direction_South_HalfPi");
            Assert(VisualTimeline.Direction(MathF.PI) == 2, "Direction_West_Pi");
            Assert(VisualTimeline.Direction(-MathF.PI / 2f) == 3, "Direction_North_MinusHalfPi");
            Assert(VisualTimeline.Direction(MathF.Tau * 2f) == 0, "Direction_Wrap_FullTurns");
            Assert(VisualTimeline.Direction(float.NaN) == 0, "Direction_NonFinite_NaN");
            Assert(VisualTimeline.Direction(float.PositiveInfinity) == 0, "Direction_NonFinite_Infinity");

            Assert(VisualTimeline.Loop(0f, 10, 10f) == 0, "Loop_AgeZero_ReturnsZero");
            Assert(VisualTimeline.Loop(-1f, 10, 10f) == 0, "Loop_AgeNegative_ReturnsZero");
            Assert(VisualTimeline.Loop(1f, 1, 10f) == 0, "Loop_DegenerateFrames_One_ReturnsZero");
            Assert(VisualTimeline.Loop(1f, 0, 10f) == 0, "Loop_DegenerateFrames_Zero_ReturnsZero");
            Assert(VisualTimeline.Loop(1f, 10, 0f) == 0, "Loop_ZeroFps_ReturnsZero");
            Assert(VisualTimeline.Loop(float.NaN, 10, 10f) == 0, "Loop_NonFiniteAge_ReturnsZero");
            Assert(VisualTimeline.Loop(1f, 10, float.NaN) == 0, "Loop_NonFiniteFps_ReturnsZero");
            Assert(VisualTimeline.Loop(0.5f, 10, 10f) == 5, "Loop_ValidIntermediatePhase");
            Assert(VisualTimeline.Loop(1.5f, 10, 10f) == 5, "Loop_WrapAround");

            Assert(VisualTimeline.Once(0f, 10f, 10) == 0, "Once_ElapsedZero_ReturnsZero");
            Assert(VisualTimeline.Once(-1f, 10f, 10) == 0, "Once_ElapsedNegative_ReturnsZero");
            Assert(VisualTimeline.Once(float.NaN, 10f, 10) == 0, "Once_NonFiniteElapsed_ReturnsZero");
            Assert(VisualTimeline.Once(1f, 10f, 1) == 0, "Once_DegenerateFrames_ReturnsZero");
            Assert(VisualTimeline.Once(1f, 0f, 10) == 9, "Once_ZeroDuration_ReturnsFramesMinusOne");
            Assert(VisualTimeline.Once(1f, float.NaN, 10) == 9, "Once_NonFiniteDuration_ReturnsFramesMinusOne");
            Assert(VisualTimeline.Once(5f, 10f, 10) == 5, "Once_ValidIntermediatePhase");
            Assert(VisualTimeline.Once(20f, 10f, 10) == 9, "Once_ClampsAfterDuration");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[EXCEPTION] {ex}");
            failed++;
        }

        Console.WriteLine($"\nSummary: {passed} passed, {failed} failed.");
        return failed > 0 ? 1 : 0;
    }
}
