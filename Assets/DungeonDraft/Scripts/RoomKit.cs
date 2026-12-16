using UnityEngine;
using UnityEngine.Rendering;

namespace DungeonDraft
{
    /// <summary>
    /// Builds a room from KayKit dungeon pieces: flagstones, low walls with corner pillars, a tall back wall on the
    /// top row, and the room's own props. Glowing things (fire, portals, crystals, runes) stay code-built so they can glow.
    /// One merged mesh per room (structure + props), plus a small code-built mesh, lights and particle anchors.
    /// </summary>
    public static class RoomKit
    {
        public static int Act = 1;   // 1 Crypt, 2 Sewers, 3 Ice Caves (set by Diorama.SetAct)

        static readonly string[] FloorVariants =
        {
            "floor_tile_small", "floor_tile_small", "floor_tile_small", "floor_tile_small_broken_A",
            "floor_tile_small_broken_B", "floor_tile_small_decorated", "floor_tile_small_weeds_A", "floor_tile_small_weeds_B",
        };

        public static GameObject Build(string id, bool[] closed, int seed, bool topRow, string style, Material lit, bool live = true)
        {
            var rnd = new System.Random(seed);
            var rm = new Kit.RoomMesh();
            var mb = new MB();
            float s = Kit.DungeonScale;
            float floorY = -0.05f * s; // the floor tile's top (0.05 m) sits at 0

            // ---- floor ----
            string bigFloor = null;
            switch (id)
            {
                case "spike_hall": bigFloor = "floor_tile_big_spikes"; break;
                case "gas_vent": bigFloor = "floor_tile_big_grate"; break;
                case "pit": bigFloor = "floor_tile_big_grate_open"; break;
                case "ghoul_pit": bigFloor = "floor_dirt_large_rocky"; break;
                case "gem_vein": bigFloor = "floor_tile_large_rocks"; break;
                case "rat_nest": case "spider_lair": bigFloor = "floor_dirt_large"; break;
            }
            if (id == "collapsing_bridge")
            {
                // stone ledges at both ends, a chasm in the middle
                foreach (float z in new[] { -0.375f, 0.375f })
                    foreach (float x in new[] { -0.25f, 0.25f })
                        rm.Add("floor_tile_small", new Vector3(x, floorY, z), rnd.Next(4) * 90f, new Vector3(1f, 1f, 0.5f), true);
            }
            else if (bigFloor != null) rm.Add(bigFloor, new Vector3(0, floorY, 0), rnd.Next(4) * 90f, null, true);
            else
                for (int ix = 0; ix < 2; ix++)
                    for (int iz = 0; iz < 2; iz++)
                        rm.Add(FloorVariants[rnd.Next(FloorVariants.Length)], new Vector3(-0.25f + ix * 0.5f, floorY, -0.25f + iz * 0.5f), rnd.Next(4) * 90f, null, true);

            // ---- walls ----
            float t = 0.12f;
            Vector3[] dir = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
            for (int i = 0; i < 4; i++)
            {
                if (!closed[i]) continue;
                bool tall = i == 0 && topRow;
                var pos = dir[i] * (0.5f - t * 0.5f);
                string wall = "wall";
                if (tall && id == "exit") wall = "wall_doorway";
                else if (tall && (id == "boss_warden" || id == "boss_lich")) wall = "wall_gated";
                else if (tall && id == "wraith_gate") wall = "wall_arched";
                if (wall == "wall" && !tall) { int r = rnd.Next(6); wall = r == 0 ? "wall_cracked" : r == 1 ? "wall_broken" : "wall"; }
                else if (wall == "wall" && rnd.Next(3) == 0) wall = "wall_cracked";
                rm.Add(wall, pos, i * 90f, new Vector3(1f, tall ? 0.85f : i == 2 ? 0.16f : 0.28f, t / s), true);  // walls are 1 m thick in KayKit: scale to t
            }
            foreach (var c in new[] { new Vector3(-0.47f, 0, -0.47f), new Vector3(0.47f, 0, -0.47f), new Vector3(-0.47f, 0, 0.47f), new Vector3(0.47f, 0, 0.47f) })
            {
                bool tall = topRow && c.z > 0;
                rm.Add(tall && rnd.Next(2) == 0 ? "pillar_decorated" : "pillar", c, 0, new Vector3(0.28f, tall ? 0.9f : 0.36f, 0.28f), true);
                if (tall && Fx.High) Art.Cobweb(mb, c + new Vector3(-Mathf.Sign(c.x) * 0.03f, 0.55f, -0.03f), -Mathf.Sign(c.x), rnd);
            }

            // ---- props ----
            Props(id, rm, mb, rnd, topRow);
            Clutter(id, rm, mb, rnd);
            ActDecor(id, closed, topRow, rm, mb, rnd);

            var go = new GameObject("room " + id);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = rm.Build();
            var mr = go.AddComponent<MeshRenderer>();
            var tint = Kit.StyleTint(style) * 0.6f;
            float smooth = style == "tiles_obsidian" || style == "tiles_marble" ? 0.55f : 0.15f;
            if (Act == 2) { tint = new Color(tint.r * 0.78f, tint.g * 0.98f, tint.b * 0.82f); smooth += 0.2f; }
            if (Act == 3) { tint = new Color(tint.r * 0.9f, tint.g * 1.05f, tint.b * 1.3f); smooth += 0.35f; }
            var stone = Kit.Stone(Kit.DungeonTex + "#a" + Act, tint, smooth);
            if (Act == 2 && Fx.High) stone.SetFloat("_Wet", 1f);
            mr.sharedMaterials = new[] { stone, Kit.Mat(Kit.DungeonTex, new Color(0.85f, 0.82f, 0.8f)) };
            mr.shadowCastingMode = ShadowCastingMode.On;

            if (mb.Count > 0)
            {
                var extra = new GameObject("extras");
                extra.transform.SetParent(go.transform, false);
                extra.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh(id);
                var er = extra.AddComponent<MeshRenderer>();
                er.sharedMaterial = lit;
                er.shadowCastingMode = ShadowCastingMode.On;
            }
            SpawnLive(go, rm);
            if (!live) return go;
            int nLights = 0;
            foreach (var l in rm.lights)
            {
                if (!Fx.High && nLights >= 1) break;
                nLights++;
                Diorama.AddLight(go.transform, l.pos, l.col, l.range, l.intensity, l.flicker);
            }
            foreach (var f in rm.fx) Fx.Attach(go.transform, f.pos, f.kind);
            return go;
        }

        static void SpawnLive(GameObject room, Kit.RoomMesh rm)
        {
            foreach (var l in rm.live)
            {
                var g = Kit.Spawn("KK/Dungeon/" + l.name);
                if (g == null) continue;
                var local = g.transform.localRotation; var sc = g.transform.localScale;
                g.name = "live_" + l.name;
                g.transform.SetParent(room.transform, false);
                g.transform.localPosition = l.pos;
                g.transform.localRotation = Quaternion.Euler(0, l.yaw, 0) * local;
                g.transform.localScale = sc * l.scale * Kit.DungeonScale;
                var mat = Kit.Mat(Kit.DungeonTex, new Color(0.85f, 0.82f, 0.8f));
                foreach (var r in g.GetComponentsInChildren<Renderer>(true)) { r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.On; }
            }
        }

        /// <summary>Per-act details: sewer pipes, sludge and drips; ice crystals and frost.</summary>
        static void ActDecor(string id, bool[] closed, bool topRow, Kit.RoomMesh rm, MB mb, System.Random rnd)
        {
            if (Act == 1 || id == "collapsing_bridge" || id == "pit") return;
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            if (Act == 2)
            {
                // a rusty pipe along a closed wall, green sludge in a corner
                for (int i = 0; i < 4; i++)
                {
                    if (!closed[i] || rnd.Next(2) == 0) continue;
                    var n = i == 0 ? Vector3.forward : i == 1 ? Vector3.right : i == 2 ? Vector3.back : Vector3.left;
                    if (i == 2) continue;   // never in front of the camera
                    var along = Vector3.Cross(Vector3.up, n);
                    var c = n * 0.4f + Vector3.up * 0.2f;
                    mb.Mat(0.6f, 0.7f);
                    mb.Push(c, Quaternion.LookRotation(along).eulerAngles + new Vector3(90, 0, 0), Vector3.one);
                    mb.Cyl(new Vector3(0, -0.42f, 0), 0.035f, 0.84f, 8, Pal.H("5A4A3A"));
                    mb.Pop();
                    mb.Mat(0.1f);
                    break;
                }
                mb.Disc(new Vector3(R(-0.3f, 0.3f), 0.012f, R(0.2f, 0.36f)), R(0.07f, 0.12f), 10, Pal.Glow("3F8A3A", 0.12f));
                if (Fx.High && rnd.Next(2) == 0) rm.Fx(new Vector3(R(-0.3f, 0.3f), 0.6f, 0.38f), "drip");
            }
            else if (Act == 3)
            {
                // ice crystals in the back corners, frost on the floor edges
                foreach (var cx in new[] { -0.38f, 0.38f })
                {
                    if (rnd.Next(3) == 0) continue;
                    for (int k = 0; k < 3; k++)
                        Art.Crystal(mb, new Vector3(cx + R(-0.05f, 0.05f), 0.01f, R(0.28f, 0.4f)), R(0.035f, 0.07f), R(0, 360), Pal.Glow(rnd.Next(4) == 0 ? "C8F0FF" : "7FD0FF", 0.25f));
                }
                for (int k = 0; k < 3; k++) mb.Disc(new Vector3(R(-0.38f, 0.38f), 0.011f + k * 0.001f, R(-0.38f, 0.38f)), R(0.05f, 0.1f), 9, Pal.H("D8E8F4"));
            }
        }

        /// <summary>Small things that make a room look lived-in close up: rubble, bones, a skull, broken gear.</summary>
        static void Clutter(string id, Kit.RoomMesh rm, MB mb, System.Random rnd)
        {
            if (id == "collapsing_bridge" || id == "pit" || id == "fountain" || id == "darkness") return;
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            // keep clutter on the edges, away from the path through the middle and the monsters
            Vector3 Edge()
            {
                float a = R(0, 4);
                float e = R(-0.36f, 0.36f), k = R(0.34f, 0.4f);
                return a < 1 ? new Vector3(e, 0, k) : a < 2 ? new Vector3(k, 0, e) : a < 3 ? new Vector3(-k, 0, e) : new Vector3(e, 0, -k);
            }
            int bones = id == "skeleton_crypt" || id == "ghoul_pit" || id == "boss_warden" || id == "boss_lich" ? 3 : rnd.Next(0, 2);
            for (int i = 0; i < bones; i++) Art.Bones(mb, Edge(), R(0, 360), rnd);
            if (rnd.Next(3) == 0) rm.Add("rubble_large", Edge(), R(0, 360), Vector3.one * 0.06f);
            if (rnd.Next(5) == 0 && id != "armory") rm.Add("sword_shield_broken", Edge() + Vector3.up * 0.01f, R(0, 360), Vector3.one * 0.22f);
            if (rnd.Next(6) == 0) rm.Add("barrel_small_stack", Edge(), R(0, 360), Vector3.one * 0.45f);
        }

        static void Torch(Kit.RoomMesh rm, Vector3 pos, float yaw, bool light = true)
        {
            rm.Add("torch_mounted", pos, yaw, Vector3.one * 0.55f);
            rm.Fx(pos + Quaternion.Euler(0, yaw, 0) * new Vector3(0, 0.15f, 0.12f), "torch");
            if (light) rm.Light(pos + Quaternion.Euler(0, yaw, 0) * new Vector3(0, 0.2f, 0.18f), Pal.H("FFA24A"), 1.6f, 1.1f);
        }

        static void Candle(Kit.RoomMesh rm, Vector3 pos, string kind = "candle_triple")
        {
            rm.Add(kind, pos, 0, Vector3.one * 0.6f);
            rm.Fx(pos + Vector3.up * 0.14f, "candle");
        }

        static void Props(string id, Kit.RoomMesh rm, MB mb, System.Random rnd, bool topRow)
        {
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            switch (id)
            {
                case "entrance":
                    Art.Room(mb, "entrance_stairs", 0);
                    Torch(rm, new Vector3(-0.38f, 0.12f, -0.44f), 0);
                    Torch(rm, new Vector3(0.38f, 0.12f, -0.44f), 0, false);
                    break;
                case "exit":
                    if (topRow) { Art.Portal(mb, new Vector3(0, 0, 0.42f), Pal.Glow("4FB8E8", 0.55f)); rm.Fx(new Vector3(0, 0.25f, 0.38f), "portal"); }
                    rm.Light(new Vector3(0, 0.35f, 0.25f), Pal.H("7FD8FF"), 1.8f, 1.3f, false);
                    Candle(rm, new Vector3(-0.32f, 0, 0.2f), "candle_lit");
                    Candle(rm, new Vector3(0.32f, 0, 0.2f), "candle_lit");
                    break;
                case "boss_warden":
                case "boss_lich":
                {
                    bool lich = id == "boss_lich";
                    if (topRow) Art.Portal(mb, new Vector3(0, 0, 0.42f), lich ? Pal.Glow("7A3ADF", 0.55f) : Pal.Glow("D8541E", 0.55f));
                    rm.Add(lich ? "banner_patternA_blue" : "banner_red", new Vector3(-0.3f, 0.05f, 0.36f), 0, Vector3.one * 0.6f);
                    rm.Add(lich ? "banner_patternA_blue" : "banner_red", new Vector3(0.3f, 0.05f, 0.36f), 0, Vector3.one * 0.6f);
                    Torch(rm, new Vector3(-0.44f, 0.15f, 0.05f), 90f);
                    Torch(rm, new Vector3(0.44f, 0.15f, 0.05f), -90f, false);
                    rm.Light(new Vector3(0, 0.45f, 0.2f), lich ? Pal.H("B06AFF") : Pal.H("FF7A3A"), 2.2f, 1.5f);
                    rm.Fx(new Vector3(0, 0.05f, 0.1f), lich ? "boss_lich" : "boss_warden");
                    break;
                }
                case "rat_nest":
                    rm.Add("barrel_small", new Vector3(0.32f, 0, 0.3f), 30f, Vector3.one * 0.8f);
                    rm.Add("rubble_half", new Vector3(-0.42f, 0, 0.32f), 0, Vector3.one * 0.12f);
                    mb.Disc(new Vector3(-0.18f, 0.015f, -0.2f), 0.12f, 10, Pal.H("2E5A22"));
                    break;
                case "goblin_den":
                    rm.Add("crates_stacked", new Vector3(0.32f, 0, 0.3f), -20f, Vector3.one * 0.45f);
                    rm.Add("box_small", new Vector3(-0.33f, 0, 0.3f), 15f, Vector3.one * 0.7f);
                    rm.Add("banner_green", new Vector3(0, 0.02f, 0.34f), 0, Vector3.one * 0.45f);
                    rm.Add("keg", new Vector3(-0.34f, 0, -0.28f), 40f, Vector3.one * 0.3f);
                    break;
                case "skeleton_crypt":
                    rm.Add("trunk_large_A", new Vector3(0.3f, 0, 0.26f), 90f, Vector3.one * 0.55f);
                    rm.Add("trunk_large_A", new Vector3(-0.3f, 0, 0.26f), 90f, Vector3.one * 0.55f);
                    Candle(rm, new Vector3(0, 0, 0.36f));
                    rm.Add("column", new Vector3(-0.36f, 0, -0.3f), 0, Vector3.one * 0.5f);
                    break;
                case "spider_lair":
                    rm.Add("bottle_A_green", new Vector3(0.3f, 0, 0.3f), 0, Vector3.one * 0.6f);
                    rm.Add("bottle_B_green", new Vector3(0.36f, 0, 0.22f), 40f, Vector3.one * 0.6f);
                    rm.Add("barrel_small", new Vector3(-0.32f, 0, 0.3f), 0, Vector3.one * 0.7f);
                    for (int i = 0; i < 3; i++) mb.Disc(new Vector3(R(-0.35f, 0.35f), 0.015f + i * 0.001f, R(-0.35f, 0.1f)), R(0.06f, 0.12f), 9, Pal.H("2C4A1E"));
                    rm.Fx(new Vector3(0, 0.05f, 0), "toxic");
                    break;
                case "ghoul_pit":
                    rm.Add("rubble_half", new Vector3(0.38f, 0, 0.3f), 180f, Vector3.one * 0.12f);
                    mb.Disc(new Vector3(0.15f, 0.02f, 0.2f), 0.14f, 10, Pal.H("120E0C"));
                    rm.Fx(new Vector3(0, 0.05f, 0), "miasma");
                    break;
                case "orc_barracks":
                    rm.Add("banner_red", new Vector3(-0.25f, 0.02f, 0.34f), 0, Vector3.one * 0.45f);
                    rm.Add("banner_red", new Vector3(0.25f, 0.02f, 0.34f), 0, Vector3.one * 0.45f);
                    rm.Add("sword_shield", new Vector3(0.43f, 0.16f, 0f), -90f, Vector3.one * 0.35f);
                    rm.Add("table_medium", new Vector3(-0.3f, 0, -0.25f), 90f, Vector3.one * 0.35f);
                    rm.Add("barrel_small", new Vector3(0.32f, 0, -0.3f), 0, Vector3.one * 0.7f);
                    break;
                case "mimic_hall":
                case "vault":
                    rm.Add("chest_gold", new Vector3(-0.28f, 0, 0.27f), -20f, Vector3.one * 0.35f);
                    rm.Add("coin_stack_large", new Vector3(0.28f, 0, 0.28f), 0, Vector3.one * 0.35f);
                    rm.Add("coin_stack_small", new Vector3(-0.32f, 0, -0.28f), 0, Vector3.one * 0.45f);
                    if (id == "vault") { rm.Live("chest", new Vector3(0, 0, 0.05f), 180f, 0.4f); rm.Fx(new Vector3(0, 0.15f, 0.05f), "sparkle"); }
                    break;
                case "wraith_gate":
                    if (topRow) Art.Portal(mb, new Vector3(0, 0, 0.42f), Pal.Glow("4A5DDF", 0.5f));
                    Candle(rm, new Vector3(-0.3f, 0, -0.25f), "candle_melted");
                    Candle(rm, new Vector3(0.3f, 0, -0.25f), "candle_melted");
                    rm.Fx(new Vector3(0, 0.15f, 0.1f), "wisps");
                    break;
                case "coin_cache":
                    rm.Add("coin_stack_large", new Vector3(0, 0, 0.08f), 0, Vector3.one * 0.4f);
                    rm.Add("coin_stack_medium", new Vector3(0.28f, 0, 0.3f), 0, Vector3.one * 0.4f);
                    rm.Add("trunk_small_A", new Vector3(-0.3f, 0, 0.3f), 20f, Vector3.one * 0.8f);
                    rm.Fx(new Vector3(0, 0.15f, 0.08f), "sparkle");
                    break;
                case "armory":
                    rm.Add("sword_shield", new Vector3(0, 0.18f, 0.42f), 0, Vector3.one * 0.4f);
                    rm.Add("sword_shield", new Vector3(-0.43f, 0.16f, 0.05f), 90f, Vector3.one * 0.35f);
                    rm.Add("table_medium", new Vector3(-0.15f, 0, 0.2f), 0, Vector3.one * 0.3f);
                    rm.Live("chest", new Vector3(0.12f, 0, -0.02f), 180f, 0.36f);
                    rm.Add("box_small", new Vector3(0.33f, 0, -0.3f), 0, Vector3.one * 0.6f);
                    break;
                // ---- event rooms ----
                case "gambler":
                    rm.Add("table_small_decorated_A", new Vector3(0, 0, 0.12f), 0, Vector3.one * 0.4f);
                    rm.Add("stool", new Vector3(-0.2f, 0, 0.08f), 30f, Vector3.one * 0.5f);
                    rm.Add("coin_stack_medium", new Vector3(0.08f, 0.11f, 0.12f), 0, Vector3.one * 0.25f);
                    Candle(rm, new Vector3(0.3f, 0, 0.3f), "candle_lit");
                    break;
                case "wishing_well":
                    mb.Cyl(new Vector3(0, 0, 0.05f), 0.16f, 0.12f, 14, Pal.H("6A6470"));
                    mb.Disc(new Vector3(0, 0.121f, 0.05f), 0.13f, 14, Pal.Glow("2E6CB0", 0.35f));
                    rm.Add("coin_stack_small", new Vector3(0.24f, 0, -0.2f), 0, Vector3.one * 0.35f);
                    rm.Fx(new Vector3(0, 0.15f, 0.05f), "sparkle");
                    rm.Light(new Vector3(0, 0.2f, 0.05f), Pal.H("6AB8FF"), 1.0f, 0.8f, false);
                    break;
                case "cursed_chest":
                    rm.Live("chest_gold", new Vector3(0, 0, 0.08f), 180f, 0.4f);
                    Art.Runes(mb);
                    rm.Fx(new Vector3(0, 0.1f, 0.08f), "wisps");
                    rm.Light(new Vector3(0, 0.2f, 0.08f), Pal.H("B060FF"), 1.0f, 0.9f, true);
                    break;
                case "ambush":
                    rm.Add("crates_stacked", new Vector3(-0.3f, 0, 0.28f), 15f, Vector3.one * 0.35f);
                    rm.Add("barrel_large", new Vector3(0.32f, 0, 0.26f), 0, Vector3.one * 0.45f);
                    rm.Add("box_large", new Vector3(0.3f, 0, -0.25f), 40f, Vector3.one * 0.45f);
                    break;
                case "blood_altar":
                    rm.Add("column", new Vector3(0, 0, 0.12f), 0, Vector3.one * 0.5f);
                    mb.Disc(new Vector3(0, 0.012f, 0.12f), 0.2f, 14, Pal.Glow("8A0A0A", 0.25f));
                    Candle(rm, new Vector3(-0.25f, 0, 0.25f), "candle_melted");
                    Candle(rm, new Vector3(0.25f, 0, 0.25f), "candle_melted");
                    rm.Light(new Vector3(0, 0.3f, 0.12f), Pal.H("FF2A2A"), 1.1f, 1.0f, true);
                    break;
                case "lost_adventurer":
                    Art.Bones(mb, new Vector3(0.05f, 0, 0.1f), 30f, rnd);
                    rm.Add("sword_shield_broken", new Vector3(-0.12f, 0.01f, 0.18f), 60f, Vector3.one * 0.3f);
                    rm.Add("trunk_small_A", new Vector3(0.26f, 0, 0.26f), -30f, Vector3.one * 0.7f);
                    Art.Campfire(mb, new Vector3(-0.2f, 0, -0.18f));
                    rm.Fx(new Vector3(-0.2f, 0.05f, -0.18f), "torch");
                    break;
                case "relic_altar":
                    rm.Add("column", new Vector3(0, 0, 0.12f), 0, Vector3.one * 0.55f);
                    Art.Orb(mb, new Vector3(0, 0.36f, 0.12f), Pal.Glow("E8B040", 0.4f));
                    rm.Light(new Vector3(0, 0.45f, 0.12f), Pal.H("FFD86A"), 1.3f, 1f, false);
                    Candle(rm, new Vector3(-0.32f, 0, -0.22f));
                    Candle(rm, new Vector3(0.32f, 0, -0.22f));
                    rm.Fx(new Vector3(0, 0.36f, 0.12f), "sparkle");
                    break;
                case "gem_vein":
                    Art.Crystals(mb, rnd);
                    rm.Light(new Vector3(0, 0.3f, 0), Pal.H("7FE0FF"), 1.3f, 0.9f, false);
                    rm.Fx(new Vector3(0, 0.1f, 0), "sparkle");
                    break;
                case "campfire":
                    Art.Campfire(mb, new Vector3(0, 0, 0.02f));
                    rm.Add("stool", new Vector3(-0.3f, 0, 0.25f), 30f, Vector3.one * 0.5f);
                    rm.Add("plate_food_A", new Vector3(0.3f, 0, 0.28f), 0, Vector3.one * 0.35f);
                    rm.Light(new Vector3(0, 0.3f, 0.02f), Pal.H("FF9A3A"), 2.2f, 1.7f);
                    rm.Fx(new Vector3(0, 0.05f, 0.02f), "fire");
                    break;
                case "shrine":
                    rm.Add("column", new Vector3(0, 0, 0.12f), 0, Vector3.one * 0.5f);
                    Art.Orb(mb, new Vector3(0, 0.34f, 0.12f), Pal.Glow("4FA8E8", 0.4f));
                    rm.Light(new Vector3(0, 0.45f, 0.12f), Pal.H("7FD0FF"), 1.4f, 1f, false);
                    Candle(rm, new Vector3(-0.3f, 0, -0.18f));
                    Candle(rm, new Vector3(0.3f, 0, -0.18f));
                    rm.Fx(new Vector3(0, 0.34f, 0.12f), "holy");
                    break;
                case "library":
                    rm.Add("shelves", new Vector3(-0.2f, -0.17f, 0.3f), 0, Vector3.one * 0.38f);
                    rm.Add("shelves", new Vector3(0.22f, -0.17f, 0.3f), 0, Vector3.one * 0.38f);
                    rm.Add("table_small_decorated_A", new Vector3(0.05f, 0, -0.08f), 0, Vector3.one * 0.32f);
                    rm.Add("chair", new Vector3(-0.2f, 0, -0.15f), 90f, Vector3.one * 0.35f);
                    Candle(rm, new Vector3(0.3f, 0, -0.32f), "candle_lit");
                    break;
                case "fountain":
                    Art.Fountain(mb);
                    rm.Light(new Vector3(0, 0.35f, 0), Pal.H("4AB8FF"), 1.4f, 0.9f, false);
                    rm.Fx(new Vector3(0, 0.3f, 0.02f), "fountain");
                    break;
                case "blacksmith":
                    Art.Forge(mb);
                    rm.Add("sword_shield", new Vector3(0.43f, 0.16f, 0.15f), -90f, Vector3.one * 0.35f);
                    rm.Add("barrel_small", new Vector3(0.3f, 0, -0.3f), 0, Vector3.one * 0.7f);
                    rm.Light(new Vector3(-0.2f, 0.35f, 0.3f), Pal.H("FF7A2A"), 1.8f, 1.4f);
                    rm.Fx(new Vector3(-0.22f, 0.21f, 0.3f), "embers");
                    break;
                case "merchant":
                    rm.Add("table_long_tablecloth_decorated_A", new Vector3(0, 0, 0.26f), 0, Vector3.one * 0.3f);
                    rm.Add("keg", new Vector3(-0.35f, 0, -0.25f), 0, Vector3.one * 0.28f);
                    rm.Add("bottle_A_labeled_brown", new Vector3(0.32f, 0, -0.28f), 0, Vector3.one * 0.6f);
                    rm.Add("banner_patternA_blue", new Vector3(0, 0.02f, 0.36f), 0, Vector3.one * 0.45f);
                    break;
                case "spike_hall":
                    rm.Add("rubble_half", new Vector3(0.4f, 0, 0.35f), 180f, Vector3.one * 0.1f);
                    break;
                case "collapsing_bridge":
                    Art.Bridge(mb, rnd);
                    break;
                case "gas_vent":
                    mb.Disc(new Vector3(0, 0.02f, 0), 0.24f, 12, Pal.H("33501F"));
                    rm.Add("barrel_small", new Vector3(0.33f, 0, 0.3f), 0, Vector3.one * 0.7f);
                    rm.Light(new Vector3(0, 0.25f, 0), Pal.H("7CFF4A"), 1.2f, 0.8f, false);
                    rm.Fx(new Vector3(0, 0.03f, 0), "gas");
                    break;
                case "pit":
                    mb.Disc(new Vector3(0, -0.03f, 0), 0.4f, 14, Pal.H("040305"));
                    rm.Add("rubble_half", new Vector3(-0.4f, 0, 0.35f), 0, Vector3.one * 0.1f);
                    break;
                case "haunted_corridor":
                    Art.Runes(mb);
                    Candle(rm, new Vector3(0.32f, 0, 0.3f), "candle_melted");
                    rm.Add("banner_white", new Vector3(-0.25f, 0.02f, 0.36f), 0, Vector3.one * 0.4f);
                    rm.Fx(new Vector3(0, 0.15f, 0), "wisps");
                    break;
                case "cursed_idol":
                    Art.Idol(mb);
                    Candle(rm, new Vector3(-0.3f, 0, -0.2f), "candle_melted");
                    rm.Fx(new Vector3(0, 0.3f, 0.1f), "curse");
                    break;
                case "darkness":
                    Art.Darkness(mb, rnd);
                    rm.Fx(new Vector3(0, 0.1f, 0), "dark");
                    break;
            }
        }
    }
}
