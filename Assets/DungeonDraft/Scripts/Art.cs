using UnityEngine;

namespace DungeonDraft
{
    /// <summary>Procedural low-poly art: room tiles and their props, monsters and heroes. Units: one room = 1.</summary>
    public static class Art
    {
        public static readonly Color Stone = Pal.H("4B4553");
        public static readonly Color StoneDark = Pal.H("2E2A35");
        public static readonly Color StoneLight = Pal.H("6A6375");
        public static readonly Color Wood = Pal.H("6B4A2E");
        public static readonly Color WoodDark = Pal.H("4A321F");
        public static readonly Color Gold = Pal.H("E8B64A");
        public static readonly Color Iron = Pal.H("6F7580");
        public static readonly Color Bone = Pal.H("E4DFCF");

        const float Half = 0.47f;

        // ---- tile style (cosmetic) ----
        static Color tStone = Pal.H("4B4553"), tLight = Pal.H("6A6375"), tDark = Pal.H("2E2A35"), tAccent = Pal.H("3F6A2E");
        static float tSmooth = 0.15f;
        static string tStyle = "tiles_crypt";
        public static string TileStyle => tStyle;

        /// <summary>Picks the colours every tile is built with. Returns true if the style changed.</summary>
        public static bool SetTileStyle(string id)
        {
            if (id == tStyle) return false;
            tStyle = id;
            tSmooth = 0.15f;
            switch (id)
            {
                case "tiles_marble": tStone = Pal.H("8E8B95"); tLight = Pal.H("C2BFC8"); tDark = Pal.H("55525C"); tSmooth = 0.55f; break;
                case "tiles_moss": tStone = Pal.H("454E40"); tLight = Pal.H("5E6852"); tDark = Pal.H("262C22"); tAccent = Pal.H("3F7A2A"); break;
                case "tiles_sand": tStone = Pal.H("86694A"); tLight = Pal.H("AA8A62"); tDark = Pal.H("54412C"); break;
                case "tiles_obsidian": tStone = Pal.H("231E2A"); tLight = Pal.H("332B3C"); tDark = Pal.H("110E15"); tAccent = Pal.H("8A4AF0"); tSmooth = 0.8f; break;
                case "tiles_bone": tStone = Pal.H("B8AF9C"); tLight = Pal.H("D9D0BE"); tDark = Pal.H("7A715F"); break;
                default: tStone = Pal.H("4B4553"); tLight = Pal.H("6A6375"); tDark = Pal.H("2E2A35"); break;
            }
            return true;
        }

        /// <summary>Stone floor tile with low walls on the sides listed as closed (N, E, S, W).</summary>
        public static void Tile(MB mb, bool[] closed, Color tint, int seed)
        {
            var rnd = new System.Random(seed);
            mb.Mat(tSmooth, 0f, 1f);
            // base slab: its top sits just below 0 so the flagstones and every prop at floor level show above it
            mb.Slab(new Vector3(0, -0.11f, 0), new Vector3(0.96f, 0.2f, 0.96f), Color.Lerp(tStone, tint, 0.12f), tDark);
            // flagstones
            for (int x = 0; x < 3; x++)
                for (int z = 0; z < 3; z++)
                {
                    float k = 0.85f + (float)rnd.NextDouble() * 0.25f;
                    var c = Pal.Mul(Color.Lerp(tLight, tint, 0.15f), k);
                    mb.Slab(new Vector3(-0.3f + x * 0.3f, -0.007f + (float)rnd.NextDouble() * 0.004f, -0.3f + z * 0.3f), new Vector3(0.27f, 0.022f, 0.27f), c, tDark);
                }
            // style details: moss patches, glowing seams, little bones
            if (tStyle == "tiles_moss")
                for (int i = 0; i < 5; i++)
                {
                    float px = ((float)rnd.NextDouble() - 0.5f) * 0.8f, pz = ((float)rnd.NextDouble() - 0.5f) * 0.8f;
                    mb.Disc(new Vector3(px, 0.012f, pz), 0.05f + (float)rnd.NextDouble() * 0.06f, 7, Pal.Mul(tAccent, 0.8f + (float)rnd.NextDouble() * 0.4f));
                }
            if (tStyle == "tiles_obsidian")
            {
                mb.Mat(0.2f);
                for (int i = 1; i < 3; i++)
                {
                    float o = -0.45f + i * 0.3f;
                    mb.Box(new Vector3(o, 0.006f, 0), new Vector3(0.012f, 0.004f, 0.88f), Pal.Glow("8A4AF0", 0.35f));
                    mb.Box(new Vector3(0, 0.006f, o), new Vector3(0.88f, 0.004f, 0.012f), Pal.Glow("8A4AF0", 0.35f));
                }
            }
            if (tStyle == "tiles_bone")
                for (int i = 0; i < 3; i++)
                {
                    float px = ((float)rnd.NextDouble() - 0.5f) * 0.7f, pz = ((float)rnd.NextDouble() - 0.5f) * 0.7f;
                    mb.Sphere(new Vector3(px, 0.025f, pz), new Vector3(0.03f, 0.025f, 0.035f), Pal.H("EDE6D6"), 6, 4);
                }
            mb.Mat(tSmooth, 0f, 1f);
            // walls
            Vector3[] dir = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
            for (int i = 0; i < 4; i++)
            {
                Vector3 d = dir[i];
                Vector3 side = new Vector3(d.z, 0, -d.x);
                if (closed[i])
                {
                    for (int b = 0; b < 4; b++)
                    {
                        float off = -0.36f + b * 0.24f;
                        float h = 0.16f + (float)rnd.NextDouble() * 0.06f;
                        var c = Pal.Mul(tStone, 0.85f + (float)rnd.NextDouble() * 0.3f);
                        mb.Slab(d * Half + side * off + Vector3.up * (h * 0.5f + 0.02f), Abs(side * 0.23f + d * 0.08f + Vector3.up * h), c, tDark);
                    }
                }
                else
                {
                    // door posts either side of the opening
                    foreach (float s in new[] { -0.36f, 0.36f })
                        mb.Slab(d * Half + side * s + Vector3.up * 0.12f, new Vector3(0.09f, 0.22f, 0.09f), tLight, tDark);
                }
            }
            mb.Mat(0.1f);
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x) + 0.0001f, Mathf.Abs(v.y), Mathf.Abs(v.z) + 0.0001f);

        // ---------------------------------------------------------------- Rooms
        /// <summary>Props for a room card (not the monsters, which are separate actors).</summary>
        public static void Room(MB mb, string id, int seed)
        {
            var r = new System.Random(seed);
            switch (id)
            {
                case "entrance_stairs":
                    for (int i = 0; i < 4; i++)
                        mb.Slab(new Vector3(0, 0.02f + i * 0.05f, -0.28f + i * 0.09f), new Vector3(0.5f, 0.05f, 0.1f), StoneLight, StoneDark);
                    break;
                case "entrance":
                    // stairs coming up from below
                    for (int i = 0; i < 4; i++)
                        mb.Slab(new Vector3(0, 0.02f + i * 0.05f, -0.28f + i * 0.09f), new Vector3(0.5f, 0.05f, 0.1f), StoneLight, StoneDark);
                    Torch(mb, new Vector3(-0.33f, 0, -0.3f));
                    Torch(mb, new Vector3(0.33f, 0, -0.3f));
                    break;
                case "exit":
                    Arch(mb, new Vector3(0, 0, 0.3f), Pal.Glow("4FB8E8", 0.45f));
                    break;
                case "rat_nest":
                    Straw(mb, r, new Vector3(0.18f, 0, 0.2f), 0.22f);
                    Bones(mb, r, new Vector3(-0.25f, 0, 0.25f));
                    break;
                case "goblin_den":
                    Straw(mb, r, new Vector3(-0.22f, 0, 0.22f), 0.18f);
                    Crate(mb, new Vector3(0.28f, 0, 0.26f), 0.14f, 15f);
                    Crate(mb, new Vector3(0.3f, 0.14f, 0.26f), 0.1f, -10f);
                    Banner(mb, new Vector3(0, 0, 0.4f), Pal.H("5E9E3A"));
                    break;
                case "skeleton_crypt":
                    Coffin(mb, new Vector3(0.24f, 0, 0.18f), 20f, true);
                    Coffin(mb, new Vector3(-0.26f, 0, 0.2f), -15f, false);
                    Candles(mb, r, new Vector3(0, 0, 0.36f));
                    break;
                case "spider_lair":
                    Web(mb, new Vector3(-0.28f, 0, 0.3f));
                    Web(mb, new Vector3(0.3f, 0, -0.28f));
                    Bones(mb, r, new Vector3(0.24f, 0, 0.24f));
                    mb.Sphere(new Vector3(-0.25f, 0.07f, -0.25f), new Vector3(0.08f, 0.1f, 0.08f), Pal.H("E8E2D6"));
                    break;
                case "ghoul_pit":
                    mb.Disc(new Vector3(0.2f, 0.022f, 0.2f), 0.18f, 10, Pal.H("15120F"));
                    Bones(mb, r, new Vector3(-0.25f, 0, 0.22f));
                    Bones(mb, r, new Vector3(0.25f, 0, -0.25f));
                    break;
                case "orc_barracks":
                    Banner(mb, new Vector3(-0.2f, 0, 0.4f), Pal.H("8A2A1E"));
                    Banner(mb, new Vector3(0.2f, 0, 0.4f), Pal.H("8A2A1E"));
                    WeaponRack(mb, new Vector3(0.34f, 0, 0f), 90f);
                    Crate(mb, new Vector3(-0.3f, 0, -0.3f), 0.15f, 10f);
                    break;
                case "mimic_hall":
                case "vault":
                    Chest(mb, new Vector3(-0.25f, 0, 0.27f), 0.1f, -20f, false);
                    Coins(mb, r, new Vector3(0.24f, 0, 0.25f), 9);
                    Coins(mb, r, new Vector3(-0.28f, 0, -0.22f), 5);
                    Pillar(mb, new Vector3(0.36f, 0, -0.36f));
                    if (id == "vault") Chest(mb, new Vector3(0, 0, 0.05f), 0.14f, 0f, true);
                    break;
                case "wraith_gate":
                    Arch(mb, new Vector3(0, 0, 0.32f), Pal.Glow("4A5DDF", 0.45f));
                    Candles(mb, r, new Vector3(-0.3f, 0, -0.25f));
                    Candles(mb, r, new Vector3(0.3f, 0, -0.25f));
                    break;
                case "coin_cache":
                    Coins(mb, r, new Vector3(0, 0, 0.05f), 16);
                    Coins(mb, r, new Vector3(0.26f, 0, 0.26f), 7);
                    Pot(mb, new Vector3(-0.26f, 0, 0.24f), Pal.H("8A5A3A"));
                    break;
                case "armory":
                    WeaponRack(mb, new Vector3(0, 0, 0.34f), 0f);
                    Shield(mb, new Vector3(-0.32f, 0.16f, 0.05f), 90f, Pal.H("4A6FA5"));
                    Shield(mb, new Vector3(0.32f, 0.16f, 0.05f), -90f, Pal.H("A54A4A"));
                    Chest(mb, new Vector3(0, 0, -0.05f), 0.11f, 0f, true);
                    break;
                case "relic_altar":
                    mb.Mat(0.3f, 0f, 1f);
                    mb.Slab(new Vector3(0, 0.12f, 0.1f), new Vector3(0.36f, 0.22f, 0.24f), StoneLight, Stone);
                    mb.Mat(0.6f, 0.6f);
                    mb.Sphere(new Vector3(0, 0.3f, 0.1f), 0.07f, Pal.Glow("E8B040", 0.35f), 8, 5);
                    mb.Mat(0.1f);
                    Candles(mb, r, new Vector3(-0.3f, 0, -0.2f));
                    Candles(mb, r, new Vector3(0.3f, 0, -0.2f));
                    break;
                case "gem_vein":
                    for (int i = 0; i < 7; i++)
                    {
                        float a = (float)r.NextDouble() * 6.28f, d = 0.12f + (float)r.NextDouble() * 0.25f;
                        Crystal(mb, new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d), 0.05f + (float)r.NextDouble() * 0.06f, (float)r.NextDouble() * 360f,
                            i % 3 == 0 ? Pal.Glow("FF5FA8", 0.5f) : Pal.Glow("5FE3FF", 0.5f));
                    }
                    break;
                case "campfire":
                    Campfire(mb, new Vector3(0, 0, 0.02f));
                    Log(mb, new Vector3(-0.28f, 0.04f, 0.22f), 70f);
                    Log(mb, new Vector3(0.28f, 0.04f, -0.24f), -30f);
                    break;
                case "shrine":
                    mb.Mat(0.3f, 0f, 1f);
                    mb.Cyl(new Vector3(0, 0, 0.12f), 0.1f, 0.26f, 8, StoneLight);
                    mb.Mat(0.6f);
                    mb.Sphere(new Vector3(0, 0.36f, 0.12f), 0.08f, Pal.Glow("4FA8E8", 0.35f), 10, 6);
                    mb.Mat(0.1f);
                    Candles(mb, r, new Vector3(-0.25f, 0, -0.15f));
                    Candles(mb, r, new Vector3(0.25f, 0, -0.15f));
                    break;
                case "library":
                    Shelf(mb, r, new Vector3(-0.2f, 0, 0.36f), 0f);
                    Shelf(mb, r, new Vector3(0.2f, 0, 0.36f), 0f);
                    mb.Slab(new Vector3(0, 0.1f, -0.05f), new Vector3(0.26f, 0.04f, 0.16f), Wood, WoodDark);
                    mb.Box(new Vector3(0, 0.04f, -0.05f), new Vector3(0.04f, 0.08f, 0.04f), WoodDark);
                    mb.Box(new Vector3(0, 0.13f, -0.05f), new Vector3(0.12f, 0.02f, 0.09f), Pal.H("E8DCC0"));
                    Candles(mb, r, new Vector3(0.28f, 0, -0.3f));
                    break;
                case "fountain":
                    mb.Mat(0.3f, 0f, 1f);
                    mb.Cyl(new Vector3(0, 0, 0.02f), 0.3f, 0.1f, 12, StoneLight);
                    mb.Mat(0.9f);
                    mb.Disc(new Vector3(0, 0.105f, 0.02f), 0.26f, 12, Pal.Glow("3FA9E0", 0.35f));
                    mb.Mat(0.3f, 0f, 1f);
                    mb.Cyl(new Vector3(0, 0.1f, 0.02f), 0.05f, 0.18f, 8, StoneLight);
                    mb.Cyl(new Vector3(0, 0.28f, 0.02f), 0.1f, 0.03f, 8, StoneLight);
                    mb.Mat(0.1f);
                    break;
                case "blacksmith":
                    // anvil
                    mb.Mat(0.5f, 0.8f);
                    mb.Box(new Vector3(0.1f, 0.06f, 0f), new Vector3(0.1f, 0.12f, 0.08f), Iron);
                    mb.Box(new Vector3(0.1f, 0.14f, 0f), new Vector3(0.22f, 0.05f, 0.1f), Iron);
                    mb.Mat(0.2f, 0f, 1f);
                    // forge
                    mb.Slab(new Vector3(-0.22f, 0.1f, 0.3f), new Vector3(0.28f, 0.2f, 0.2f), Stone, StoneDark);
                    mb.Mat(0.1f);
                    mb.Box(new Vector3(-0.22f, 0.205f, 0.3f), new Vector3(0.2f, 0.02f, 0.12f), Pal.Glow("FF6A1F", 0.8f));
                    WeaponRack(mb, new Vector3(0.36f, 0, 0.25f), 90f);
                    break;
                case "merchant":
                    // stall with a canopy
                    mb.Slab(new Vector3(0, 0.12f, 0.25f), new Vector3(0.5f, 0.08f, 0.16f), Wood, WoodDark);
                    foreach (float x in new[] { -0.23f, 0.23f }) mb.Box(new Vector3(x, 0.2f, 0.32f), new Vector3(0.03f, 0.4f, 0.03f), WoodDark);
                    mb.Push(new Vector3(0, 0.42f, 0.27f), new Vector3(-20f, 0, 0), Vector3.one);
                    for (int i = 0; i < 5; i++) mb.Box(new Vector3(-0.22f + i * 0.11f, 0, 0), new Vector3(0.11f, 0.02f, 0.22f), i % 2 == 0 ? Pal.H("B33A3A") : Pal.H("E8DCC0"));
                    mb.Pop();
                    Pot(mb, new Vector3(-0.12f, 0.16f, 0.25f), Pal.Glow("E04A6A", 0.4f), 0.5f);
                    Pot(mb, new Vector3(0.05f, 0.16f, 0.25f), Pal.Glow("4AE06A", 0.4f), 0.5f);
                    Pot(mb, new Vector3(0.17f, 0.16f, 0.25f), Pal.Glow("4A8AE0", 0.4f), 0.5f);
                    break;
                case "spike_hall":
                    mb.Mat(0.5f, 0.8f);
                    for (int x = 0; x < 4; x++)
                        for (int z = 0; z < 4; z++)
                            mb.Cone(new Vector3(-0.27f + x * 0.18f, 0.01f, -0.27f + z * 0.18f), 0.035f, 0.12f + (float)r.NextDouble() * 0.05f, 5, Iron);
                    mb.Mat(0.1f);
                    break;
                case "collapsing_bridge":
                    mb.Disc(new Vector3(0, 0.022f, 0), 0.4f, 14, Pal.H("0D0B10"));
                    for (int i = 0; i < 6; i++)
                    {
                        float z = -0.3f + i * 0.12f;
                        if (i == 3) continue; // a missing plank
                        mb.Box(new Vector3(((float)r.NextDouble() - 0.5f) * 0.02f, 0.04f, z), new Vector3(0.22f, 0.025f, 0.09f), i % 2 == 0 ? Wood : WoodDark);
                    }
                    foreach (float x in new[] { -0.13f, 0.13f }) mb.Box(new Vector3(x, 0.05f, 0), new Vector3(0.015f, 0.015f, 0.8f), Pal.H("A08A60"));
                    break;
                case "gas_vent":
                    mb.Mat(0.4f, 0.7f);
                    mb.Cyl(new Vector3(0, 0.01f, 0), 0.2f, 0.03f, 10, Iron);
                    for (int i = -2; i <= 2; i++) mb.Box(new Vector3(i * 0.06f, 0.045f, 0), new Vector3(0.02f, 0.01f, 0.32f), Pal.H("3A3F48"));
                    mb.Mat(0.1f);
                    mb.Disc(new Vector3(0, 0.035f, 0), 0.17f, 10, Pal.Glow("7CFF4A", 0.6f));
                    Barrel(mb, new Vector3(0.3f, 0, 0.3f), Pal.H("5A7A2A"));
                    break;
                case "pit":
                    mb.Disc(new Vector3(0, 0.022f, 0), 0.3f, 12, Pal.H("070608"));
                    mb.Mat(0.2f, 0f, 1f);
                    for (int i = 0; i < 10; i++)
                    {
                        float a = i * 0.628f;
                        mb.Slab(new Vector3(Mathf.Cos(a) * 0.32f, 0.03f, Mathf.Sin(a) * 0.32f), new Vector3(0.09f, 0.04f, 0.09f), StoneLight, StoneDark);
                    }
                    mb.Mat(0.1f);
                    break;
                case "haunted_corridor":
                    for (int i = 0; i < 3; i++)
                        Rune(mb, new Vector3(-0.25f + i * 0.25f, 0.024f, ((i % 2) - 0.5f) * 0.3f), Pal.Glow("B06AFF", 0.6f));
                    Candles(mb, r, new Vector3(0.3f, 0, 0.3f));
                    break;
                case "cursed_idol":
                    mb.Mat(0.6f, 0.9f);
                    mb.Slab(new Vector3(0, 0.06f, 0.1f), new Vector3(0.2f, 0.12f, 0.2f), StoneDark, StoneDark);
                    mb.Cyl(new Vector3(0, 0.12f, 0.1f), 0.06f, 0.16f, 6, Gold, 0.04f);
                    mb.Sphere(new Vector3(0, 0.32f, 0.1f), 0.06f, Gold);
                    mb.Mat(0.1f);
                    mb.Box(new Vector3(-0.022f, 0.33f, 0.155f), new Vector3(0.02f, 0.015f, 0.01f), Pal.Glow("FF2A2A", 0.9f));
                    mb.Box(new Vector3(0.022f, 0.33f, 0.155f), new Vector3(0.02f, 0.015f, 0.01f), Pal.Glow("FF2A2A", 0.9f));
                    Rune(mb, new Vector3(0, 0.024f, -0.2f), Pal.Glow("B06AFF", 0.5f));
                    break;
                case "darkness":
                    mb.Disc(new Vector3(0, 0.025f, 0), 0.44f, 14, Pal.H("050407"));
                    for (int i = 0; i < 5; i++)
                    {
                        float a = (float)r.NextDouble() * 6.28f, d = (float)r.NextDouble() * 0.3f;
                        mb.Sphere(new Vector3(Mathf.Cos(a) * d, 0.07f, Mathf.Sin(a) * d), new Vector3(0.012f, 0.008f, 0.012f), Pal.Glow("FFE08A", 0.95f));
                    }
                    break;
                case "boss_warden":
                case "boss_lich":
                    Arch(mb, new Vector3(0, 0, 0.32f), id == "boss_lich" ? Pal.Glow("7A3ADF", 0.5f) : Pal.Glow("D8541E", 0.5f));
                    Candles(mb, r, new Vector3(-0.32f, 0, -0.3f));
                    Candles(mb, r, new Vector3(0.32f, 0, -0.3f));
                    break;
            }
        }


        // ---------------------------------------------------------------- glowing extras for KayKit rooms
        public static void Portal(MB mb, Vector3 p, Color glow)
        {
            var dark = Pal.H("0A0812");
            mb.Quad(p + new Vector3(-0.2f, 0.0f, 0.0f), p + new Vector3(0.2f, 0.0f, 0.0f), p + new Vector3(0.2f, 0.62f, 0.0f), p + new Vector3(-0.2f, 0.62f, 0.0f), dark, Vector3.back);
            for (int i = 0; i < 5; i++)
            {
                float y0 = i * 0.1f, y1 = y0 + 0.1f;
                var c = new Color(glow.r, glow.g, glow.b, 1f - (1f - glow.a) * (1f - i / 5f));
                mb.Quad(p + new Vector3(-0.19f, y0, -0.01f), p + new Vector3(0.19f, y0, -0.01f), p + new Vector3(0.19f, y1, -0.01f), p + new Vector3(-0.19f, y1, -0.01f), Pal.Mul(c, 1f - i * 0.15f), Vector3.back);
            }
        }

        public static void Orb(MB mb, Vector3 p, Color c)
        {
            mb.Mat(0.6f);
            mb.Sphere(p, 0.065f, c, 10, 6);
            mb.Mat(0.1f);
        }

        public static void Crystals(MB mb, System.Random r)
        {
            for (int i = 0; i < 8; i++)
            {
                float a = (float)r.NextDouble() * 6.28f, d = 0.1f + (float)r.NextDouble() * 0.28f;
                Crystal(mb, new Vector3(Mathf.Cos(a) * d, 0.02f, Mathf.Sin(a) * d), 0.05f + (float)r.NextDouble() * 0.06f, (float)r.NextDouble() * 360f,
                    i % 3 == 0 ? Pal.Glow("FF5FA8", 0.5f) : Pal.Glow("5FE3FF", 0.5f));
            }
        }

        public static void Fountain(MB mb) => Room(mb, "fountain", 1);
        public static void Forge(MB mb)
        {
            mb.Mat(0.5f, 0.8f);
            mb.Box(new Vector3(0.1f, 0.06f, 0f), new Vector3(0.1f, 0.12f, 0.08f), Iron);
            mb.Box(new Vector3(0.1f, 0.14f, 0f), new Vector3(0.22f, 0.05f, 0.1f), Iron);
            mb.Mat(0.2f, 0f, 1f);
            mb.Slab(new Vector3(-0.22f, 0.1f, 0.3f), new Vector3(0.28f, 0.2f, 0.2f), Stone, StoneDark);
            mb.Mat(0.1f);
            mb.Box(new Vector3(-0.22f, 0.205f, 0.3f), new Vector3(0.2f, 0.02f, 0.12f), Pal.Glow("FF6A1F", 0.7f));
        }
        public static void Bridge(MB mb, System.Random r) => Room(mb, "collapsing_bridge", r.Next());
        public static void Runes(MB mb)
        {
            for (int i = 0; i < 3; i++)
                Rune(mb, new Vector3(-0.25f + i * 0.25f, 0.02f, ((i % 2) - 0.5f) * 0.3f), Pal.Glow("B06AFF", 0.55f));
        }
        public static void Idol(MB mb)
        {
            mb.Mat(0.6f, 0.9f);
            mb.Slab(new Vector3(0, 0.06f, 0.1f), new Vector3(0.2f, 0.12f, 0.2f), StoneDark, StoneDark);
            mb.Cyl(new Vector3(0, 0.12f, 0.1f), 0.06f, 0.16f, 6, Gold, 0.04f);
            mb.Sphere(new Vector3(0, 0.32f, 0.1f), 0.06f, Gold);
            mb.Mat(0.1f);
            mb.Box(new Vector3(-0.022f, 0.33f, 0.155f), new Vector3(0.02f, 0.015f, 0.01f), Pal.Glow("FF2A2A", 0.8f));
            mb.Box(new Vector3(0.022f, 0.33f, 0.155f), new Vector3(0.02f, 0.015f, 0.01f), Pal.Glow("FF2A2A", 0.8f));
            Rune(mb, new Vector3(0, 0.02f, -0.2f), Pal.Glow("B06AFF", 0.5f));
        }
        public static void Darkness(MB mb, System.Random r) => Room(mb, "darkness", r.Next());

        /// <summary>A few scattered bones, sometimes with a skull.</summary>
        public static void Bones(MB mb, Vector3 p, float yaw, System.Random r)
        {
            var bone = Pal.H("D8CDB0");
            var dark = Pal.H("2A241C");
            mb.Push(p, yaw, 1f);
            mb.Box(new Vector3(0, 0.006f, 0), new Vector3(0.07f, 0.008f, 0.01f), bone);
            mb.Box(new Vector3(-0.035f, 0.007f, 0), new Vector3(0.014f, 0.012f, 0.016f), bone);
            mb.Box(new Vector3(0.035f, 0.007f, 0), new Vector3(0.014f, 0.012f, 0.016f), bone);
            mb.Push(new Vector3(0.01f, 0, 0.03f), 50f, 1f);
            mb.Box(new Vector3(0, 0.005f, 0), new Vector3(0.05f, 0.007f, 0.008f), bone);
            mb.Pop();
            if (r.Next(2) == 0)
            {
                mb.Sphere(new Vector3(-0.03f, 0.022f, -0.03f), 0.022f, bone, 8, 6);
                mb.Box(new Vector3(-0.03f, 0.012f, -0.012f), new Vector3(0.026f, 0.012f, 0.012f), bone);
                mb.Box(new Vector3(-0.038f, 0.026f, -0.01f), new Vector3(0.008f, 0.008f, 0.004f), dark);
                mb.Box(new Vector3(-0.022f, 0.026f, -0.01f), new Vector3(0.008f, 0.008f, 0.004f), dark);
            }
            mb.Pop();
        }

        /// <summary>A cobweb in the top corner of a tall wall: radial strands and two rings of thread.</summary>
        public static void Cobweb(MB mb, Vector3 corner, float side, System.Random r)
        {
            var c = Pal.H("8E8A94");
            float len = 0.16f + (float)r.NextDouble() * 0.06f;
            for (int i = 0; i < 5; i++)
            {
                float a = i / 4f * 90f;
                var dir = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad) * side, -Mathf.Sin(a * Mathf.Deg2Rad), 0);
                var mid = corner + dir * len * 0.5f;
                mb.Push(mid, new Vector3(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg), Vector3.one);
                mb.Box(Vector3.zero, new Vector3(len, 0.0025f, 0.0025f), c);
                mb.Pop();
            }
            foreach (float k in new[] { 0.45f, 0.8f })
                for (int i = 0; i < 4; i++)
                {
                    float a0 = i / 4f * 90f * Mathf.Deg2Rad, a1 = (i + 1) / 4f * 90f * Mathf.Deg2Rad;
                    var p0 = corner + new Vector3(Mathf.Cos(a0) * side, -Mathf.Sin(a0), 0) * len * k;
                    var p1 = corner + new Vector3(Mathf.Cos(a1) * side, -Mathf.Sin(a1), 0) * len * k;
                    var d = p1 - p0;
                    mb.Push((p0 + p1) * 0.5f + Vector3.down * 0.006f, new Vector3(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg), Vector3.one);
                    mb.Box(Vector3.zero, new Vector3(d.magnitude, 0.002f, 0.002f), c);
                    mb.Pop();
                }
        }

        static void Torch(MB mb, Vector3 p)
        {
            mb.Box(p + Vector3.up * 0.14f, new Vector3(0.025f, 0.28f, 0.025f), WoodDark);
            mb.Cone(p + Vector3.up * 0.28f, 0.035f, 0.08f, 6, Pal.Glow("FFB040", 0.9f));
        }

        public static void Campfire(MB mb, Vector3 p)
        {
            mb.Mat(0.2f, 0f, 1f);
            for (int i = 0; i < 8; i++)
            {
                float a = i * 0.785f;
                mb.Slab(p + new Vector3(Mathf.Cos(a) * 0.14f, 0.03f, Mathf.Sin(a) * 0.14f), new Vector3(0.06f, 0.05f, 0.06f), StoneLight, StoneDark);
            }
            mb.Mat(0.1f);
            for (int i = 0; i < 3; i++) Log(mb, p + Vector3.up * 0.03f, i * 60f, 0.2f);
            mb.Cone(p + Vector3.up * 0.04f, 0.08f, 0.2f, 7, Pal.Glow("FF7A1F", 0.92f));
            mb.Cone(p + Vector3.up * 0.04f, 0.05f, 0.28f, 6, Pal.Glow("FFD040", 0.95f));
        }

        static void Log(MB mb, Vector3 p, float yaw, float len = 0.26f)
        {
            mb.Push(p, new Vector3(0, yaw, 90f), Vector3.one);
            mb.Cyl(new Vector3(0, -len * 0.5f, 0), 0.03f, len, 6, Wood);
            mb.Pop();
        }

        static void Arch(MB mb, Vector3 p, Color glow)
        {
            mb.Mat(0.2f, 0f, 1f);
            mb.Slab(p + new Vector3(-0.22f, 0.25f, 0), new Vector3(0.1f, 0.5f, 0.12f), StoneLight, Stone);
            mb.Slab(p + new Vector3(0.22f, 0.25f, 0), new Vector3(0.1f, 0.5f, 0.12f), StoneLight, Stone);
            mb.Slab(p + new Vector3(0, 0.54f, 0), new Vector3(0.56f, 0.09f, 0.14f), StoneLight, Stone);
            mb.Mat(0.1f);
            // dark doorway with a glowing band low down, fading upwards
            var dark = Pal.H("0A0812");
            mb.Quad(p + new Vector3(-0.17f, 0.02f, 0.02f), p + new Vector3(0.17f, 0.02f, 0.02f), p + new Vector3(0.17f, 0.5f, 0.02f), p + new Vector3(-0.17f, 0.5f, 0.02f), dark, Vector3.back);
            for (int i = 0; i < 4; i++)
            {
                float y0 = 0.02f + i * 0.07f, y1 = y0 + 0.07f;
                var c = new Color(glow.r, glow.g, glow.b, 1f - (1f - glow.a) * (1f - i / 4f));
                mb.Quad(p + new Vector3(-0.16f, y0, 0.01f), p + new Vector3(0.16f, y0, 0.01f), p + new Vector3(0.16f, y1, 0.01f), p + new Vector3(-0.16f, y1, 0.01f), Pal.Mul(c, 1f - i * 0.18f), Vector3.back);
            }
        }

        static void Coffin(MB mb, Vector3 p, float yaw, bool open)
        {
            mb.Push(p, yaw);
            mb.Slab(new Vector3(0, 0.05f, 0), new Vector3(0.16f, 0.1f, 0.34f), WoodDark, Pal.Mul(WoodDark, 0.8f));
            if (open)
            {
                mb.Box(new Vector3(0, 0.101f, 0), new Vector3(0.12f, 0.005f, 0.3f), Pal.H("120E0C"));
                mb.Push(new Vector3(0.14f, 0.03f, 0), new Vector3(0, 0, 70f), Vector3.one);
                mb.Box(Vector3.zero, new Vector3(0.02f, 0.17f, 0.34f), Wood);
                mb.Pop();
            }
            else mb.Slab(new Vector3(0, 0.115f, 0), new Vector3(0.17f, 0.03f, 0.35f), Wood, WoodDark);
            mb.Pop();
        }

        static void Candles(MB mb, System.Random r, Vector3 p)
        {
            for (int i = 0; i < 3; i++)
            {
                var q = p + new Vector3((float)r.NextDouble() * 0.08f - 0.04f, 0, (float)r.NextDouble() * 0.08f - 0.04f) + new Vector3(i * 0.03f - 0.03f, 0, 0);
                float h = 0.05f + (float)r.NextDouble() * 0.05f;
                mb.Cyl(q, 0.012f, h, 5, Pal.H("E8DCC0"));
                mb.Cone(q + Vector3.up * h, 0.01f, 0.03f, 4, Pal.Glow("FFD060", 0.95f));
            }
        }

        static void Bones(MB mb, System.Random r, Vector3 p)
        {
            mb.Sphere(p + new Vector3(0, 0.04f, 0), new Vector3(0.045f, 0.04f, 0.05f), Bone, 6, 4);
            for (int i = 0; i < 3; i++)
            {
                float a = (float)r.NextDouble() * 6.28f;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.09f;
                mb.Stick(p + new Vector3(0.04f, 0.015f, 0.02f * i) - d, p + new Vector3(0.04f, 0.015f, 0.02f * i) + d, 0.02f, Bone);
            }
        }

        static void Straw(MB mb, System.Random r, Vector3 p, float size)
        {
            for (int i = 0; i < 14; i++)
            {
                float a = (float)r.NextDouble() * 6.28f, d = (float)r.NextDouble() * size;
                var q = p + new Vector3(Mathf.Cos(a) * d, 0.015f, Mathf.Sin(a) * d);
                float b = (float)r.NextDouble() * 6.28f;
                mb.Stick(q, q + new Vector3(Mathf.Cos(b), 0.05f, Mathf.Sin(b)) * 0.1f, 0.012f, Pal.H("B8A050"));
            }
        }

        static void Crate(MB mb, Vector3 p, float s, float yaw)
        {
            mb.Push(p, yaw);
            mb.Box(new Vector3(0, s * 0.5f, 0), Vector3.one * s, Wood);
            mb.Box(new Vector3(0, s * 0.5f, 0), new Vector3(s * 1.02f, s * 0.2f, s * 1.02f), WoodDark);
            mb.Pop();
        }

        static void Barrel(MB mb, Vector3 p, Color band)
        {
            mb.Cyl(p, 0.07f, 0.18f, 8, Wood);
            mb.Cyl(p + Vector3.up * 0.03f, 0.073f, 0.02f, 8, band, -1f, false);
            mb.Cyl(p + Vector3.up * 0.13f, 0.073f, 0.02f, 8, band, -1f, false);
        }

        static void Banner(MB mb, Vector3 p, Color c)
        {
            mb.Box(p + new Vector3(0, 0.45f, 0), new Vector3(0.2f, 0.02f, 0.02f), WoodDark);
            mb.Box(p + new Vector3(0, 0.33f, 0.005f), new Vector3(0.16f, 0.24f, 0.01f), c);
            mb.Tri(p + new Vector3(-0.08f, 0.21f, 0.005f), p + new Vector3(0.08f, 0.21f, 0.005f), p + new Vector3(0, 0.15f, 0.005f), c, p + new Vector3(0, 0.2f, 0.1f));
        }

        static void Chest(MB mb, Vector3 p, float s, float yaw, bool open)
        {
            mb.Push(p, yaw);
            mb.Slab(new Vector3(0, s * 0.35f, 0), new Vector3(s * 1.5f, s * 0.7f, s), Wood, WoodDark);
            mb.Mat(0.6f, 0.9f);
            mb.Box(new Vector3(0, s * 0.35f, 0), new Vector3(s * 1.55f, s * 0.12f, s * 1.04f), Gold);
            mb.Mat(0.1f);
            if (open)
            {
                mb.Box(new Vector3(0, s * 0.71f, 0), new Vector3(s * 1.3f, 0.01f, s * 0.8f), Pal.Glow("E8B040", 0.3f));
                mb.Push(new Vector3(0, s * 0.75f, s * 0.55f), new Vector3(-70f, 0, 0), Vector3.one);
                mb.Box(new Vector3(0, s * 0.25f, 0), new Vector3(s * 1.5f, s * 0.5f, s * 0.12f), Wood);
                mb.Pop();
            }
            else
            {
                mb.Box(new Vector3(0, s * 0.85f, 0), new Vector3(s * 1.5f, s * 0.3f, s), Wood);
                mb.Mat(0.6f, 0.9f);
                mb.Box(new Vector3(0, s * 0.6f, s * 0.51f), new Vector3(s * 0.2f, s * 0.25f, 0.01f), Gold);
                mb.Mat(0.1f);
            }
            mb.Pop();
        }

        static void Coins(MB mb, System.Random r, Vector3 p, int n)
        {
            mb.Mat(0.7f, 1f);
            for (int i = 0; i < n; i++)
            {
                float a = (float)r.NextDouble() * 6.28f, d = (float)r.NextDouble() * 0.07f;
                mb.Cyl(p + new Vector3(Mathf.Cos(a) * d, 0.012f + (i / 5) * 0.012f, Mathf.Sin(a) * d), 0.025f, 0.01f, 6, Gold);
            }
            mb.Mat(0.1f);
        }

        static void Pot(MB mb, Vector3 p, Color c, float s = 1f)
        {
            mb.Sphere(p + Vector3.up * 0.06f * s, new Vector3(0.06f, 0.065f, 0.06f) * s, c, 8, 5);
            mb.Cyl(p + Vector3.up * 0.11f * s, 0.025f * s, 0.04f * s, 6, c);
        }

        static void Pillar(MB mb, Vector3 p)
        {
            mb.Mat(0.2f, 0f, 1f);
            mb.Cyl(p, 0.06f, 0.4f, 8, StoneLight);
            mb.Slab(p + Vector3.up * 0.41f, new Vector3(0.15f, 0.04f, 0.15f), StoneLight, Stone);
            mb.Mat(0.1f);
        }

        static void WeaponRack(MB mb, Vector3 p, float yaw)
        {
            mb.Push(p, yaw);
            mb.Box(new Vector3(0, 0.12f, 0), new Vector3(0.36f, 0.02f, 0.04f), WoodDark);
            mb.Box(new Vector3(0, 0.28f, 0), new Vector3(0.36f, 0.02f, 0.04f), WoodDark);
            mb.Mat(0.6f, 0.9f);
            for (int i = 0; i < 3; i++)
            {
                float x = -0.12f + i * 0.12f;
                mb.Box(new Vector3(x, 0.23f, 0.03f), new Vector3(0.025f, 0.3f, 0.01f), Pal.H("C8CCD6"));
                mb.Box(new Vector3(x, 0.09f, 0.03f), new Vector3(0.07f, 0.015f, 0.015f), Gold);
            }
            mb.Mat(0.1f);
            mb.Pop();
        }

        static void Shield(MB mb, Vector3 p, float yaw, Color c)
        {
            mb.Push(p, yaw);
            mb.Cyl(Vector3.zero, 0.08f, 0.02f, 8, c);
            mb.Mat(0.6f, 0.9f);
            mb.Cyl(new Vector3(0, 0.02f, 0), 0.025f, 0.01f, 6, Gold);
            mb.Mat(0.1f);
            mb.Pop();
        }

        public static void Crystal(MB mb, Vector3 p, float s, float yaw, Color c)
        {
            mb.Mat(0.8f, 0.2f);
            mb.Push(p, new Vector3(((yaw * 7) % 30) - 15, yaw, ((yaw * 3) % 30) - 15), Vector3.one);
            mb.Cyl(Vector3.zero, s * 0.5f, s * 1.6f, 5, c, s * 0.4f);
            mb.Cone(Vector3.up * s * 1.6f, s * 0.4f, s * 0.6f, 5, c);
            mb.Pop();
            mb.Mat(0.1f);
        }

        static void Shelf(MB mb, System.Random r, Vector3 p, float yaw)
        {
            mb.Push(p, yaw);
            mb.Slab(new Vector3(0, 0.22f, 0), new Vector3(0.3f, 0.44f, 0.1f), WoodDark, Pal.Mul(WoodDark, 0.8f));
            for (int row = 0; row < 3; row++)
            {
                float x = -0.12f;
                while (x < 0.12f)
                {
                    float w = 0.02f + (float)r.NextDouble() * 0.02f;
                    float h = 0.08f + (float)r.NextDouble() * 0.04f;
                    var col = Color.HSVToRGB((float)r.NextDouble(), 0.5f, 0.5f + (float)r.NextDouble() * 0.3f);
                    mb.Box(new Vector3(x + w * 0.5f, 0.06f + row * 0.13f + h * 0.5f, -0.055f), new Vector3(w * 0.9f, h, 0.06f), col);
                    x += w;
                }
            }
            mb.Pop();
        }

        static void Web(MB mb, Vector3 p)
        {
            var c = Pal.H("D8D4CC");
            for (int i = 0; i < 6; i++)
            {
                float a = i * 1.047f;
                mb.Stick(p + Vector3.up * 0.2f, p + new Vector3(Mathf.Cos(a) * 0.15f, 0.2f + Mathf.Sin(a) * 0.15f, 0), 0.006f, c);
            }
            for (int ring = 1; ring <= 2; ring++)
                for (int i = 0; i < 6; i++)
                {
                    float a0 = i * 1.047f, a1 = (i + 1) * 1.047f, d = ring * 0.06f;
                    mb.Stick(p + new Vector3(Mathf.Cos(a0) * d, 0.2f + Mathf.Sin(a0) * d, 0), p + new Vector3(Mathf.Cos(a1) * d, 0.2f + Mathf.Sin(a1) * d, 0), 0.005f, c);
                }
        }

        static void Rune(MB mb, Vector3 p, Color c)
        {
            mb.Push(p, 0f);
            for (int i = 0; i < 5; i++)
            {
                float a0 = i * 1.2566f * 2f, a1 = (i + 1) * 1.2566f * 2f;
                mb.Stick(new Vector3(Mathf.Cos(a0) * 0.08f, 0, Mathf.Sin(a0) * 0.08f), new Vector3(Mathf.Cos(a1) * 0.08f, 0, Mathf.Sin(a1) * 0.08f), 0.012f, c);
            }
            mb.Pop();
        }

        // ---------------------------------------------------------------- Figures
        /// <summary>A monster figure standing at the origin, facing +Z.</summary>
        public static void Monster(MB mb, int art, Color skin)
        {
            var dark = Pal.Mul(skin, 0.6f);
            var eye = Pal.Glow("FFE04A", 0.9f);
            switch (art)
            {
                case 0: // rat
                    mb.Sphere(new Vector3(0, 0.05f, 0), new Vector3(0.06f, 0.05f, 0.09f), skin, 7, 4);
                    mb.Sphere(new Vector3(0, 0.06f, 0.09f), new Vector3(0.035f, 0.035f, 0.05f), skin, 6, 4);
                    mb.Sphere(new Vector3(-0.025f, 0.1f, 0.08f), 0.018f, Pal.H("D8A0A0"), 5, 3);
                    mb.Sphere(new Vector3(0.025f, 0.1f, 0.08f), 0.018f, Pal.H("D8A0A0"), 5, 3);
                    mb.Box(new Vector3(-0.015f, 0.075f, 0.125f), new Vector3(0.01f, 0.01f, 0.01f), Pal.Glow("FF3030", 0.9f));
                    mb.Box(new Vector3(0.015f, 0.075f, 0.125f), new Vector3(0.01f, 0.01f, 0.01f), Pal.Glow("FF3030", 0.9f));
                    mb.Stick(new Vector3(0, 0.04f, -0.08f), new Vector3(0.03f, 0.02f, -0.2f), 0.012f, Pal.H("C89A8A"));
                    break;
                case 1: // goblin
                    Biped(mb, skin, Pal.H("6B4A2E"), 0.75f);
                    mb.Tri(new Vector3(-0.05f, 0.25f, 0), new Vector3(-0.05f, 0.21f, 0), new Vector3(-0.12f, 0.26f, -0.02f), skin, new Vector3(-0.05f, 0.23f, -0.1f));
                    mb.Tri(new Vector3(0.05f, 0.25f, 0), new Vector3(0.05f, 0.21f, 0), new Vector3(0.12f, 0.26f, -0.02f), skin, new Vector3(0.05f, 0.23f, -0.1f));
                    Eyes(mb, 0.235f, 0.04f, eye);
                    Blade(mb, new Vector3(0.1f, 0.12f, 0.05f), 0.12f);
                    break;
                case 2: // skeleton
                {
                    var b = skin;
                    mb.Stick(new Vector3(-0.03f, 0, 0), new Vector3(-0.03f, 0.13f, 0), 0.025f, b);
                    mb.Stick(new Vector3(0.03f, 0, 0), new Vector3(0.03f, 0.13f, 0), 0.025f, b);
                    for (int i = 0; i < 4; i++) mb.Box(new Vector3(0, 0.15f + i * 0.03f, 0), new Vector3(0.1f - i * 0.005f, 0.012f, 0.06f), b);
                    mb.Stick(new Vector3(0, 0.13f, 0), new Vector3(0, 0.27f, 0), 0.02f, b);
                    mb.Stick(new Vector3(-0.06f, 0.25f, 0), new Vector3(-0.08f, 0.13f, 0.04f), 0.02f, b);
                    mb.Stick(new Vector3(0.06f, 0.25f, 0), new Vector3(0.09f, 0.15f, 0.06f), 0.02f, b);
                    mb.Sphere(new Vector3(0, 0.31f, 0), new Vector3(0.05f, 0.055f, 0.055f), b, 7, 5);
                    Eyes(mb, 0.315f, 0.05f, Pal.Glow("60D0FF", 0.9f));
                    Blade(mb, new Vector3(0.1f, 0.15f, 0.08f), 0.14f);
                    break;
                }
                case 3: // spider
                    mb.Sphere(new Vector3(0, 0.07f, -0.05f), new Vector3(0.08f, 0.065f, 0.09f), skin, 8, 5);
                    mb.Sphere(new Vector3(0, 0.06f, 0.05f), 0.045f, skin, 6, 4);
                    mb.Box(new Vector3(0, 0.09f, -0.06f), new Vector3(0.04f, 0.04f, 0.04f), Pal.Glow("C02020", 0.7f));
                    for (int s = -1; s <= 1; s += 2)
                        for (int i = 0; i < 4; i++)
                        {
                            float z = 0.08f - i * 0.05f;
                            var knee = new Vector3(s * 0.12f, 0.12f, z);
                            mb.Stick(new Vector3(s * 0.03f, 0.06f, 0.04f - i * 0.02f), knee, 0.012f, skin);
                            mb.Stick(knee, new Vector3(s * 0.18f, 0f, z + 0.01f), 0.01f, skin);
                        }
                    Eyes(mb, 0.075f, 0.09f, Pal.Glow("FF3030", 0.9f));
                    break;
                case 4: // ghoul
                    mb.Push(new Vector3(0, 0, 0), new Vector3(18f, 0, 0), Vector3.one);
                    Biped(mb, skin, Pal.H("3A3A30"), 0.95f);
                    mb.Pop();
                    Eyes(mb, 0.29f, 0.1f, Pal.Glow("A0FF60", 0.9f));
                    mb.Stick(new Vector3(-0.07f, 0.22f, 0.05f), new Vector3(-0.09f, 0.1f, 0.16f), 0.025f, skin);
                    mb.Stick(new Vector3(0.07f, 0.22f, 0.05f), new Vector3(0.09f, 0.1f, 0.16f), 0.025f, skin);
                    break;
                case 5: // orc
                    Biped(mb, skin, Pal.H("4A3A2A"), 1.3f);
                    Eyes(mb, 0.4f, 0.06f, Pal.Glow("FF6A20", 0.9f));
                    mb.Cone(new Vector3(-0.03f, 0.36f, 0.06f), 0.01f, 0.04f, 4, Bone);
                    mb.Cone(new Vector3(0.03f, 0.36f, 0.06f), 0.01f, 0.04f, 4, Bone);
                    Axe(mb, new Vector3(0.16f, 0.18f, 0.05f));
                    break;
                case 6: // mimic: a chest with teeth
                    mb.Slab(new Vector3(0, 0.06f, 0), new Vector3(0.22f, 0.12f, 0.15f), Wood, WoodDark);
                    mb.Push(new Vector3(0, 0.12f, -0.075f), new Vector3(-35f, 0, 0), Vector3.one);
                    mb.Box(new Vector3(0, 0.03f, 0.075f), new Vector3(0.22f, 0.06f, 0.15f), Wood);
                    mb.Pop();
                    mb.Box(new Vector3(0, 0.125f, 0.02f), new Vector3(0.18f, 0.01f, 0.1f), Pal.H("A02030"));
                    for (int i = 0; i < 6; i++)
                        mb.Cone(new Vector3(-0.09f + i * 0.036f, 0.12f, 0.07f), 0.012f, 0.035f, 4, Bone);
                    mb.Mat(0.6f, 0.9f);
                    mb.Box(new Vector3(0, 0.06f, 0), new Vector3(0.23f, 0.02f, 0.16f), Gold);
                    mb.Mat(0.1f);
                    mb.Sphere(new Vector3(0, 0.2f, 0.0f), 0.025f, Pal.Glow("FFE04A", 0.85f), 5, 3);
                    break;
                case 7: // wraith: floating cloak
                    mb.Cone(new Vector3(0, 0.04f, 0), 0.11f, 0.36f, 8, skin);
                    mb.Sphere(new Vector3(0, 0.32f, 0.01f), new Vector3(0.06f, 0.065f, 0.06f), dark, 7, 4);
                    Eyes(mb, 0.325f, 0.055f, Pal.Glow("9AD0FF", 0.9f));
                    mb.Stick(new Vector3(-0.06f, 0.24f, 0.03f), new Vector3(-0.14f, 0.16f, 0.12f), 0.02f, skin);
                    mb.Stick(new Vector3(0.06f, 0.24f, 0.03f), new Vector3(0.14f, 0.16f, 0.12f), 0.02f, skin);
                    break;
                case 8: // Bone Warden: a big armoured skeleton
                    mb.Push(Vector3.zero, 0f, 1.7f);
                    Monster(mb, 2, skin);
                    mb.Mat(0.6f, 0.8f);
                    mb.Slab(new Vector3(0, 0.2f, 0), new Vector3(0.13f, 0.1f, 0.08f), Iron, Pal.Mul(Iron, 0.7f));
                    mb.Cone(new Vector3(0, 0.355f, 0), 0.06f, 0.06f, 6, Iron);
                    mb.Mat(0.1f);
                    mb.Pop();
                    break;
                case 9: // Lich King: robed, crowned, staff
                    mb.Push(Vector3.zero, 0f, 1.6f);
                    mb.Cyl(Vector3.zero, 0.1f, 0.26f, 8, skin, 0.06f);
                    mb.Sphere(new Vector3(0, 0.31f, 0), new Vector3(0.05f, 0.055f, 0.055f), Bone, 7, 5);
                    Eyes(mb, 0.315f, 0.05f, Pal.Glow("C06AFF", 0.9f));
                    mb.Mat(0.7f, 1f);
                    for (int i = 0; i < 5; i++)
                    {
                        float a = i * 1.2566f;
                        mb.Cone(new Vector3(Mathf.Cos(a) * 0.04f, 0.35f, Mathf.Sin(a) * 0.04f), 0.012f, 0.05f, 4, Gold);
                    }
                    mb.Mat(0.1f);
                    mb.Stick(new Vector3(0.1f, 0f, 0.05f), new Vector3(0.1f, 0.42f, 0.05f), 0.015f, WoodDark);
                    mb.Sphere(new Vector3(0.1f, 0.45f, 0.05f), 0.035f, Pal.Glow("B06AFF", 0.6f), 6, 4);
                    mb.Pop();
                    break;
            }
        }

        static void Eyes(MB mb, float y, float z, Color c)
        {
            mb.Box(new Vector3(-0.018f, y, z), new Vector3(0.014f, 0.012f, 0.01f), c);
            mb.Box(new Vector3(0.018f, y, z), new Vector3(0.014f, 0.012f, 0.01f), c);
        }

        /// <summary>Generic humanoid, about 0.32 tall at s = 1.</summary>
        static void Biped(MB mb, Color skin, Color cloth, float s)
        {
            mb.Push(Vector3.zero, 0f, s);
            mb.Box(new Vector3(-0.03f, 0.05f, 0), new Vector3(0.035f, 0.1f, 0.04f), cloth);
            mb.Box(new Vector3(0.03f, 0.05f, 0), new Vector3(0.035f, 0.1f, 0.04f), cloth);
            mb.Box(new Vector3(0, 0.15f, 0), new Vector3(0.1f, 0.11f, 0.06f), cloth);
            mb.Box(new Vector3(-0.065f, 0.15f, 0.01f), new Vector3(0.03f, 0.1f, 0.03f), skin);
            mb.Box(new Vector3(0.065f, 0.15f, 0.01f), new Vector3(0.03f, 0.1f, 0.03f), skin);
            mb.Sphere(new Vector3(0, 0.24f, 0), new Vector3(0.055f, 0.05f, 0.05f), skin, 7, 5);
            mb.Pop();
        }

        static void Blade(MB mb, Vector3 p, float len)
        {
            mb.Mat(0.7f, 0.9f);
            mb.Box(p + new Vector3(0, 0, len * 0.5f), new Vector3(0.012f, 0.03f, len), Pal.H("B8BCC6"));
            mb.Mat(0.1f);
            mb.Box(p, new Vector3(0.02f, 0.05f, 0.02f), WoodDark);
        }

        static void Axe(MB mb, Vector3 p)
        {
            mb.Box(p + new Vector3(0, 0.08f, 0), new Vector3(0.02f, 0.26f, 0.02f), WoodDark);
            mb.Mat(0.7f, 0.9f);
            mb.Box(p + new Vector3(0, 0.18f, 0.04f), new Vector3(0.015f, 0.08f, 0.07f), Pal.H("9098A5"));
            mb.Mat(0.1f);
        }

        /// <summary>Hero figure at the origin facing +Z, about 0.34 tall.</summary>
        public static void Hero(MB mb, HeroDef h) => Hero(mb, h, h.cloak, h.skin);

        /// <summary>Hero figure with a chosen colour (cosmetic).</summary>
        public static void Hero(MB mb, HeroDef h, Color cloak, Color skin)
        {
            var leather = Pal.H("5A3E2A");
            // legs and boots
            mb.Box(new Vector3(-0.028f, 0.05f, 0), new Vector3(0.034f, 0.1f, 0.04f), leather);
            mb.Box(new Vector3(0.028f, 0.05f, 0), new Vector3(0.034f, 0.1f, 0.04f), leather);
            // body
            mb.Box(new Vector3(0, 0.155f, 0), new Vector3(0.1f, 0.12f, 0.065f), h.art == 2 ? skin : cloak);
            mb.Box(new Vector3(0, 0.105f, 0), new Vector3(0.105f, 0.02f, 0.07f), leather);
            // arms
            mb.Box(new Vector3(-0.065f, 0.155f, 0.005f), new Vector3(0.03f, 0.11f, 0.035f), h.art == 2 ? skin : cloak);
            mb.Box(new Vector3(0.065f, 0.155f, 0.005f), new Vector3(0.03f, 0.11f, 0.035f), h.art == 2 ? skin : cloak);
            // head
            mb.Sphere(new Vector3(0, 0.25f, 0), new Vector3(0.05f, 0.05f, 0.05f), skin, 8, 5);
            mb.Box(new Vector3(-0.017f, 0.255f, 0.047f), new Vector3(0.01f, 0.01f, 0.005f), Pal.H("1A1A1A"));
            mb.Box(new Vector3(0.017f, 0.255f, 0.047f), new Vector3(0.01f, 0.01f, 0.005f), Pal.H("1A1A1A"));
            switch (h.art)
            {
                case 0: // rogue: hood + cape + two daggers
                    mb.Sphere(new Vector3(0, 0.27f, -0.008f), new Vector3(0.058f, 0.05f, 0.056f), cloak, 8, 4);
                    mb.Cone(new Vector3(0, 0.3f, -0.03f), 0.03f, 0.06f, 5, cloak);
                    mb.Box(new Vector3(0, 0.13f, -0.045f), new Vector3(0.11f, 0.2f, 0.015f), Pal.Mul(cloak, 0.8f));
                    Blade(mb, new Vector3(-0.07f, 0.1f, 0.03f), 0.08f);
                    Blade(mb, new Vector3(0.07f, 0.1f, 0.03f), 0.08f);
                    break;
                case 1: // cleric: white robe, gold trim, mace
                    mb.Cyl(new Vector3(0, 0f, 0), 0.07f, 0.12f, 8, cloak, 0.055f);
                    mb.Mat(0.7f, 1f);
                    mb.Box(new Vector3(0, 0.16f, 0.034f), new Vector3(0.02f, 0.1f, 0.005f), Gold);
                    mb.Box(new Vector3(0, 0.18f, 0.034f), new Vector3(0.06f, 0.02f, 0.005f), Gold);
                    mb.Mat(0.1f);
                    mb.Box(new Vector3(0.08f, 0.13f, 0.05f), new Vector3(0.015f, 0.12f, 0.015f), WoodDark);
                    mb.Mat(0.7f, 0.9f);
                    mb.Sphere(new Vector3(0.08f, 0.2f, 0.05f), 0.025f, Iron, 6, 4);
                    mb.Mat(0.1f);
                    break;
                case 2: // barbarian: fur, horned helm, big axe
                    mb.Box(new Vector3(0, 0.2f, 0), new Vector3(0.12f, 0.03f, 0.075f), Pal.H("8A6A4A"));
                    mb.Mat(0.6f, 0.8f);
                    mb.Sphere(new Vector3(0, 0.275f, 0), new Vector3(0.054f, 0.035f, 0.054f), Iron, 8, 4);
                    mb.Mat(0.1f);
                    mb.Stick(new Vector3(-0.05f, 0.28f, 0), new Vector3(-0.08f, 0.33f, 0.01f), 0.015f, Bone);
                    mb.Stick(new Vector3(0.05f, 0.28f, 0), new Vector3(0.08f, 0.33f, 0.01f), 0.015f, Bone);
                    Axe(mb, new Vector3(0.09f, 0.08f, 0.04f));
                    break;
            }
        }
    }
}
