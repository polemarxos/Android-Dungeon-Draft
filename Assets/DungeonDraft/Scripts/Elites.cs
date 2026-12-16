using UnityEngine;

namespace DungeonDraft
{
    /// <summary>
    /// Elite monsters: from floor 3 some monster rooms hold a stronger monster with one or two traits.
    /// Decided from the run seed and the room's cell, so the board (glow during building) and the fight agree.
    /// </summary>
    public static class Elites
    {
        public static readonly string[] Traits = { "Armored", "Vampiric", "Enraged", "Shielded", "Explosive", "Summoner" };

        public static string Text(string trait)
        {
            switch (trait)
            {
                case "Armored": return "much higher DEF";
                case "Vampiric": return "heals half the damage it deals";
                case "Enraged": return "+50% ATK below half HP";
                case "Shielded": return "your first hit does nothing";
                case "Explosive": return "explodes when it dies (25% of its HP)";
                case "Summoner": return "calls a smaller copy every 3 rounds";
            }
            return "";
        }

        public static float Chance(RunState run)
        {
            if (run.floor < 3) return 0f;
            float c = 0.06f + 0.02f * (run.ActFloor - 1) + 0.07f * (run.Act - 1) + 0.02f * run.asc + 0.12f * run.Cycle
                      + (run.mode == "daily" ? 0.12f : 0f) + (Daily.Has(run, "elites") ? 0.3f : 0f);
            return Mathf.Clamp(c, 0f, Daily.Has(run, "elites") ? 0.8f : 0.55f);
        }

        /// <summary>Traits of the first monster in this room, or null if it's an ordinary one.</summary>
        /// <summary>Screenshot tour only: every monster room gets an elite.</summary>
        public static bool Force;

        public static string[] Roll(RunState run, Vector2Int cell)
        {
            if (run == null) return null;
            var rng = new System.Random(run.seed * 7919 + run.floor * 104729 + cell.x * 31 + cell.y * 977 + 17);
            if (!Force && rng.NextDouble() >= Chance(run)) return null;
            int n = (run.Act >= 3 || run.asc >= 5 || run.Cycle > 0) && rng.NextDouble() < 0.5 ? 2 : 1;
            var a = Traits[rng.Next(Traits.Length)];
            if (n == 1) return new[] { a };
            string b;
            do b = Traits[rng.Next(Traits.Length)]; while (b == a);
            return new[] { a, b };
        }

        /// <summary>Evolved model for an elite, where the pack has one (else -1: the normal model, bigger and glowing).</summary>
        public static int EvolvedArt(int art)
        {
            switch (art)
            {
                case 11: return 31; case 12: return 32; case 15: return 35; case 16: return 36; case 20: return 40;
            }
            return -1;
        }
    }
}
