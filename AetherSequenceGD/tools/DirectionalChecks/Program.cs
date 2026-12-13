using System;

namespace AetherSequence.Art
{
    class Program
    {
        static void Main(string[] args)
        {
            int failures = 0;

            void Assert(bool condition, string message)
            {
                if (!condition)
                {
                    Console.WriteLine($"[FAIL] {message}");
                    failures++;
                }
                else
                {
                    Console.WriteLine($"[PASS] {message}");
                }
            }

            // 16+ Named Assertions as requested
            // Actor explicit goldens and boundary/phase checks
            Assert(DirectionalFrames.Actor(0, 0) == 0, "Actor East Walk0 is 0");
            Assert(DirectionalFrames.Actor(1, 4) == 16, "Actor South Attack0 is 16");
            Assert(DirectionalFrames.Actor(2, 7) == 31, "Actor West Attack3 is 31");
            Assert(DirectionalFrames.Actor(3, 11) == 47, "Actor North Recovery3 is 47");

            Assert(DirectionalFrames.Actor(-1, 7) == 7, "Actor clamps direction independently");
            Assert(DirectionalFrames.Actor(2, -1) == 24, "Actor clamps pose independently");
            Assert(DirectionalFrames.Actor(99, 2) == 38, "Actor high direction keeps pose");
            Assert(DirectionalFrames.Mob(-1, 2, 1) == 9, "Mob clamps region independently");
            Assert(DirectionalFrames.Mob(1, -1, 3) == 19, "Mob clamps direction independently");
            Assert(DirectionalFrames.Mob(2, 1, -1) == 36, "Mob clamps phase independently");
            Assert(DirectionalFrames.Mob(0, 0, 99) == 3, "Mob high phase keeps region and direction");
            // Actor negative / out-of-range clamping tests
            Assert(DirectionalFrames.Actor(-1, -1) == 0, "Actor negative clamp to 0");
            Assert(DirectionalFrames.Actor(99, 99) == 47, "Actor large clamp to 47");

            // Mob explicit goldens and boundary/phase checks
            Assert(DirectionalFrames.Mob(0, 0, 0) == 0, "Mob Region0 Dir0 Phase0 is 0");
            Assert(DirectionalFrames.Mob(1, 2, 2) == 26, "Mob Region1 Dir2 Phase2 is 26");
            Assert(DirectionalFrames.Mob(2, 3, 3) == 47, "Mob Region2 Dir3 Phase3 is 47");

            // Mob negative / out-of-range clamping tests
            Assert(DirectionalFrames.Mob(-5, -5, -5) == 0, "Mob negative clamp to 0");
            Assert(DirectionalFrames.Mob(10, 10, 10) == 47, "Mob large clamp to 47");

            // Additional explicit assertions to reach >= 16 named assertions
            Assert(DirectionalFrames.Actor(0, 11) == 11, "Actor East max pose is 11");
            Assert(DirectionalFrames.Actor(3, 0) == 36, "Actor North min pose is 36");
            Assert(DirectionalFrames.Mob(0, 3, 3) == 15, "Mob Region0 max is 15");
            Assert(DirectionalFrames.Mob(2, 0, 0) == 32, "Mob Region2 min is 32");
            Assert(DirectionalFrames.Mob(1, 0, 0) == 16, "Mob Region1 min is 16");
            Assert(DirectionalFrames.Actor(1, 0) == 12, "Actor South min pose is 12");

            // Exhaustive unique coverage of all 48 indices for Actor
            bool[] actorCovered = new bool[48];
            for (int d = 0; d < 4; d++)
            {
                for (int p = 0; p < 12; p++)
                {
                    int val = DirectionalFrames.Actor(d, p);
                    if (val >= 0 && val < 48)
                    {
                        actorCovered[val] = true;
                    }
                }
            }
            int actorCount = 0;
            foreach (bool covered in actorCovered)
            {
                if (covered) actorCount++;
            }
            Assert(actorCount == 48, "Actor exhaustive coverage of all 48 unique indices");

            // Exhaustive unique coverage of all 48 indices for Mob
            bool[] mobCovered = new bool[48];
            for (int r = 0; r < 3; r++)
            {
                for (int d = 0; d < 4; d++)
                {
                    for (int p = 0; p < 4; p++)
                    {
                        int val = DirectionalFrames.Mob(r, d, p);
                        if (val >= 0 && val < 48)
                        {
                            mobCovered[val] = true;
                        }
                    }
                }
            }
            int mobCount = 0;
            foreach (bool covered in mobCovered)
            {
                if (covered) mobCount++;
            }
            Assert(mobCount == 48, "Mob exhaustive coverage of all 48 unique indices");

            if (failures > 0)
            {
                Console.WriteLine($"\nRegression suite failed with {failures} error(s).");
                Environment.Exit(1);
            }
            else
            {
                Console.WriteLine("\nAll regression tests passed successfully.");
                Environment.Exit(0);
            }
        }
    }
}
