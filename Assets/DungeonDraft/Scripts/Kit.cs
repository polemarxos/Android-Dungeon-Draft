using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DungeonDraft
{
    /// <summary>An animated character built from a KayKit or Quaternius model.</summary>
    public class Rig
    {
        public GameObject root;          // holder we move and turn
        public Animation anim;
        public readonly List<Renderer> rends = new List<Renderer>();
        public string idle = "Idle", walk = "Walk", attack = "Punch", hit = "HitReact", death = "Death", cheer = "Yes", spawn;
        public string[] attacks, hits, deaths;
        public string block, taunt;
        public string personality;       // rogue, cleric, barbarian for heroes; null for monsters
        public float height = 0.5f;      // model height (board units)
        public bool floating;

        public string Pick(string[] list, string fallback)
        {
            if (list == null || list.Length == 0) return fallback;
            for (int tries = 0; tries < 4; tries++)
            {
                var c = list[Random.Range(0, list.Length)];
                if (Has(c)) return c;
            }
            return fallback;
        }

        public bool Has(string clip) => anim != null && clip != null && anim.GetClip(clip) != null;

        public void Play(string clip, float fade = 0.15f)
        {
            if (!Has(clip)) return;
            anim.CrossFade(clip, fade);
        }

        /// <summary>Plays a one-shot clip, then returns to idle (or stays on the last frame for deaths).</summary>
        public void Once(string clip, float fade = 0.08f, bool thenIdle = true)
        {
            if (!Has(clip)) return;
            anim.CrossFade(clip, fade);
            if (thenIdle && Has(idle)) anim.CrossFadeQueued(idle, 0.2f, QueueMode.CompleteOthers);
        }

        public void SetSpeed(float s)
        {
            if (anim == null) return;
            foreach (AnimationState st in anim) st.speed = s;
        }
    }

    /// <summary>Loads the CC0 model packs (KayKit, Quaternius) and turns them into game pieces.</summary>
    public static class Kit
    {
        static Shader tex;
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
        public static float DungeonScale = 0.25f;   // KayKit dungeon metres -> board units (a 4 m floor tile = one room)
        public static bool Ready;

        public static void Init()
        {
            tex = Shader.Find("DungeonDraft/LitTex") ?? Resources.Load<Shader>("LitTex");
            Shader.SetGlobalTexture("_DDNoise", Noise());
            // measure a floor tile so the dungeon fits a room exactly, whatever unit the FBX came in with
            var go = Spawn("KK/Dungeon/floor_tile_large");
            if (go != null)
            {
                var b = Bounds(go, false);
                if (b.size.x > 0.01f) DungeonScale = 1f / b.size.x;
                Object.DestroyImmediate(go);
                Ready = true;
            }
            else Debug.LogWarning("[DungeonDraft] KayKit models missing: falling back to code-built art");
        }

        public static GameObject Prefab(string path)
        {
            if (prefabs.TryGetValue(path, out var p)) return p;
            p = Resources.Load<GameObject>(path);
            prefabs[path] = p;
            if (p == null) Debug.LogWarning("[DungeonDraft] missing model " + path);
            return p;
        }

        public static GameObject Spawn(string path)
        {
            var p = Prefab(path);
            return p != null ? Object.Instantiate(p) : null;
        }

        /// <summary>Textured material for an atlas, optionally tinted. Shared per (texture, tint).</summary>
        /// <summary>Wet, grimy, bumpy stone for floors and walls (High graphics only).</summary>
        public static Material Stone(string texPath, Color tint, float smooth)
        {
            var m = Mat(texPath + "#stone", tint, smooth);
            m.SetFloat("_Wet", Fx.High ? 0.6f : 0f);
            return m;
        }

        static Texture2D noise;
        /// <summary>Tiling noise: r = fine grain (grime, bumps), g = big blotches (where puddles form).</summary>
        static Texture2D Noise()
        {
            if (noise != null) return noise;
            const int N = 128;
            float Lattice(int x, int y, int seed)
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
            float Value(float x, float y, int period, int seed)
            {
                int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
                float fx = x - x0, fy = y - y0;
                fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
                int X0 = ((x0 % period) + period) % period, Y0 = ((y0 % period) + period) % period;
                int X1 = (X0 + 1) % period, Y1 = (Y0 + 1) % period;
                float a = Lattice(X0, Y0, seed), b = Lattice(X1, Y0, seed), c = Lattice(X0, Y1, seed), d = Lattice(X1, Y1, seed);
                return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
            }
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = x / (float)N, v = y / (float)N;
                    float fine = Value(u * 16, v * 16, 16, 1) * 0.5f + Value(u * 32, v * 32, 32, 2) * 0.3f + Value(u * 64, v * 64, 64, 3) * 0.2f;
                    float blot = Value(u * 4, v * 4, 4, 4) * 0.65f + Value(u * 8, v * 8, 8, 5) * 0.35f;
                    px[y * N + x] = new Color32((byte)(fine * 255), (byte)(blot * 255), 0, 255);
                }
            noise = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "dd noise" };
            noise.SetPixels32(px);
            noise.Apply(true, true);
            return noise;
        }

        public static Material Mat(string texPath, Color? tint = null, float smooth = 0.2f)
        {
            Color t = tint ?? Color.white;
            string key = texPath + "|" + ColorUtility.ToHtmlStringRGBA(t) + "|" + smooth;
            if (mats.TryGetValue(key, out var m)) return m;
            m = new Material(tex) { name = key };
            int hash = texPath.IndexOf('#');
            var tx = Resources.Load<Texture2D>(hash >= 0 ? texPath.Substring(0, hash) : texPath);
            if (tx != null) m.SetTexture("_MainTex", tx);
            m.SetColor("_Tint", t);
            m.SetFloat("_Smooth", smooth);
            mats[key] = m;
            return m;
        }

        public const string DungeonTex = "KK/Tex/dungeon_texture";
        public const string SkeletonTex = "KK/Tex/skeleton_texture";
        public const string MonsterTex = "QM/Tex/Atlas_Monsters";

        public static Bounds Bounds(GameObject go, bool skinnedOnly)
        {
            bool any = false;
            var b = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (skinnedOnly && !(r is SkinnedMeshRenderer)) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return b;
        }

        public static void SetLayer(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform t in go.transform) SetLayer(t.gameObject, layer);
        }

        static Transform Find(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var f = Find(c, name); if (f != null) return f; }
            return null;
        }

        // ---------------------------------------------------------------- characters
        public class CharSpec
        {
            public string path, tex;
            public float height = 0.5f;
            public string[] hide;
            public string weaponR, weaponL;   // KayKit skeleton weapons, attached to the hand slots
            public Color tint = Color.white;
            public Color rim = new Color(1f, 0.85f, 0.7f, 0.35f);
            public Color emit = Color.clear;
            public string kind = "kk";        // kk, kks (skeletons), big, blob, fly
            public string attack;
            public float yaw;                 // corrects a model that faces the wrong way
            public string[] tintParts;        // only these meshes get the tint (cosmetic hero colours)
            public string personality;        // heroes: rogue, cleric, barbarian
            public string[] hideLate;         // hidden after sizing (worn-gear parts like helmets, so the body size stays the same)
            public string[] partsR, partsL;   // built-in weapon meshes in each hand
            public Color glowR, glowL;        // rarity glow on the weapons
            public float bleach;              // whitens the tinted parts (the Cleric's robes)
        }

        public static Rig Character(CharSpec s, Transform parent)
        {
            var model = Spawn(s.path);
            if (model == null) return null;
            var holder = new GameObject(s.path);
            holder.transform.SetParent(parent, false);
            var rig = new Rig { root = holder };
            model.transform.SetParent(holder.transform, false);
            model.transform.localRotation = model.transform.localRotation * Quaternion.Euler(0, s.yaw, 0);

            if (s.hide != null)
                foreach (var n in s.hide) { var t = Find(model.transform, n); if (t != null) t.gameObject.SetActive(false); }

            Material baseMat = Mat(s.tex, s.tintParts == null ? s.tint : (Color?)null);
            Material partMat = s.tintParts != null ? Mat(s.tex + (s.bleach > 0 ? "#bleach" : ""), s.tint) : null;
            if (partMat != null && s.bleach > 0) partMat.SetFloat("_Desat", s.bleach);
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                bool part = partMat != null && System.Array.IndexOf(s.tintParts, r.name) >= 0;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = part ? partMat : baseMat;
                if (mats.Length == 0) mats = new[] { part ? partMat : baseMat };
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.On;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            }

            var wr = AttachWeapon(model.transform, "handslot.r", s.weaponR, s.tex);
            var wl = AttachWeapon(model.transform, "handslot.l", s.weaponL, s.tex);

            rig.anim = model.GetComponent<Animation>() ?? model.GetComponentInChildren<Animation>();
            ApplyKind(rig, s);
            rig.personality = s.personality;
            rig.height = s.height;
            if (s.personality == "rogue" && rig.Has("Walking_B")) rig.walk = "Walking_B";
            if (s.personality == "barbarian" && rig.Has("Walking_C")) rig.walk = "Walking_C";
            if (rig.anim != null)
            {
                rig.anim.cullingType = AnimationCullingType.AlwaysAnimate;
                if (rig.Has(rig.idle)) { rig.anim.Play(rig.idle); rig.anim.Sample(); }
            }

            // size: body height from the skinned meshes, feet on the floor
            var b = Bounds(model, true);
            if (b.size.y < 0.0001f) b = Bounds(model, false);
            if (b.size.y > 0.0001f)
            {
                float k = s.height / b.size.y;
                model.transform.localScale *= k;
                b = Bounds(model, true);
                if (b.size.y < 0.0001f) b = Bounds(model, false);
                model.transform.position += Vector3.up * (holder.transform.position.y - b.min.y);
            }

            if (s.hideLate != null)
                foreach (var n in s.hideLate) { var t = Find(model.transform, n); if (t != null) t.gameObject.SetActive(false); }

            foreach (var r in model.GetComponentsInChildren<Renderer>()) rig.rends.Add(r);
            var mpb = new MaterialPropertyBlock();
            foreach (var r in rig.rends)
            {
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_Rim", s.rim);
                bool right = (wr != null && r.transform.IsChildOf(wr.transform)) || (s.partsR != null && System.Array.IndexOf(s.partsR, r.name) >= 0);
                bool left = (wl != null && r.transform.IsChildOf(wl.transform)) || (s.partsL != null && System.Array.IndexOf(s.partsL, r.name) >= 0);
                mpb.SetColor("_Emit", right && s.glowR.a > 0 ? s.glowR : left && s.glowL.a > 0 ? s.glowL : s.emit);
                r.SetPropertyBlock(mpb);
            }
            return rig;
        }

        static GameObject AttachWeapon(Transform model, string slot, string path, string texPath)
        {
            if (string.IsNullOrEmpty(path)) return null;
            var hand = Find(model, slot);
            var w = Spawn(path);
            if (hand == null || w == null) { if (w != null) Object.Destroy(w); return null; }
            var local = w.transform.localRotation;
            var scale = w.transform.localScale;
            w.transform.SetParent(hand, false);
            w.transform.localPosition = Vector3.zero;
            w.transform.localRotation = local;
            w.transform.localScale = scale;
            var m = Mat(texPath);
            foreach (var r in w.GetComponentsInChildren<Renderer>()) r.sharedMaterial = m;
            return w;
        }

        static void ApplyKind(Rig r, CharSpec s)
        {
            switch (s.kind)
            {
                case "kk":
                    r.idle = "Idle"; r.walk = "Walking_A"; r.attack = s.attack ?? "1H_Melee_Attack_Chop";
                    r.hit = "Hit_A"; r.death = "Death_A"; r.cheer = "Cheer";
                    r.attacks = Attacks(r.attack); r.hits = new[] { "Hit_A", "Hit_B" }; r.deaths = new[] { "Death_A", "Death_B" };
                    r.block = "Block_Hit"; r.taunt = "Cheer";
                    break;
                case "kks":
                    r.idle = "Idle_Combat"; r.walk = "Walking_D_Skeletons"; r.attack = s.attack ?? "1H_Melee_Attack_Chop";
                    r.hit = "Hit_A"; r.death = "Death_C_Skeletons"; r.cheer = "Taunt"; r.spawn = "Spawn_Ground_Skeletons";
                    r.attacks = Attacks(r.attack); r.hits = new[] { "Hit_A", "Hit_B" }; r.block = "Block_Hit"; r.taunt = "Taunt";
                    if (r.anim != null && r.anim.GetClip(r.idle) == null) r.idle = "Idle";
                    break;
                case "big":
                    r.idle = "Idle"; r.walk = "Walk"; r.attack = s.attack ?? "Punch"; r.hit = "HitReact"; r.death = "Death"; r.cheer = "Yes";
                    r.attacks = r.attack == "Weapon" ? new[] { "Weapon", "Weapon", "Punch" } : new[] { "Punch" }; r.taunt = "Yes";
                    break;
                case "blob":
                    r.idle = "Idle"; r.walk = "Walk"; r.attack = "Bite_Front"; r.hit = "HitRecieve"; r.death = "Death"; r.cheer = "Dance"; break;
                case "fly":
                    r.idle = "Flying_Idle"; r.walk = "Fast_Flying"; r.attack = s.attack ?? "Headbutt"; r.hit = "HitReact"; r.death = "Death"; r.cheer = "Yes";
                    r.floating = true; break;
            }
        }

        static string[] Attacks(string main)
        {
            if (main == null) return null;
            if (main.StartsWith("Dualwield")) return new[] { "Dualwield_Melee_Attack_Slice", "Dualwield_Melee_Attack_Chop", "Dualwield_Melee_Attack_Stab" };
            if (main.StartsWith("2H")) return new[] { "2H_Melee_Attack_Chop", "2H_Melee_Attack_Slice", "2H_Melee_Attack_Stab", "2H_Melee_Attack_Spin" };
            if (main.StartsWith("Spellcast")) return new[] { "Spellcast_Shoot", "Spellcast_Shoot", "Spellcast_Long" };
            return new[] { "1H_Melee_Attack_Chop", "1H_Melee_Attack_Slice_Diagonal", "1H_Melee_Attack_Slice_Horizontal", "1H_Melee_Attack_Stab" };
        }

        // ---------------------------------------------------------------- who is who
        static Color Glow(Item it)
        {
            if (it == null || it.r < 2) return Color.clear;
            var c = Items.RarityColor(it.R);
            return new Color(c.r, c.g, c.b, it.r >= 3 ? 0.45f : 0.25f);
        }

        /// <summary>The hero model wearing the run's gear: weapons in hand, helmet only with a head item, weapon glow by rarity.</summary>
        public static CharSpec Hero(HeroDef h, CosmeticDef look, RunState run)
        {
            var s = Hero(h, look);
            if (run == null) return s;
            var late = new List<string>();
            var main = run.Worn(EqSlot.Main); var off = run.Worn(EqSlot.Off); var head = run.Worn(EqSlot.Head);
            switch (h.id)
            {
                case "rogue":
                    if (main == null) late.Add("Knife");
                    if (off == null) late.Add("Knife_Offhand");
                    s.partsR = new[] { "Knife" }; s.partsL = new[] { "Knife_Offhand" };
                    s.glowR = Glow(main); s.glowL = Glow(off);
                    break;
                case "barbarian":
                {
                    bool two = main != null && Items.TwoHanded(main.B);
                    // two-hander: the built-in great axe, or a greatsword model
                    if (!two || main.B.icon == "sword2") late.Add("2H_Axe");
                    if (two && main.B.icon == "sword2") s.weaponR = "KK/Weapons/sword_2handed";
                    // one-handers: the built-in axes for axes and maces, sword models for swords
                    if (two || main == null || main.B.icon == "sword1") late.Add("1H_Axe");
                    if (!two && main != null && main.B.icon == "sword1") s.weaponR = "KK/Weapons/sword_1handed";
                    if (off == null || off.B.icon == "sword1") late.Add("1H_Axe_Offhand");
                    if (off != null && off.B.icon == "sword1") s.weaponL = "KK/Weapons/sword_1handed";
                    if (main != null && !two && off != null) s.attack = "Dualwield_Melee_Attack_Slice";
                    else if (main != null && !two) s.attack = "1H_Melee_Attack_Chop";
                    if (head == null) late.Add("Barbarian_Hat");
                    s.partsR = new[] { "2H_Axe", "1H_Axe" }; s.partsL = new[] { "1H_Axe_Offhand" };
                    s.glowR = Glow(main); s.glowL = Glow(off);
                    break;
                }
                case "paladin":
                {
                    if (main == null) late.Add("1H_Sword");
                    string shield = off == null ? null : off.B.legendary ? "Spike_Shield" : off.B.icon == "buckler" ? "Round_Shield" : off.B.tier >= 8 ? "Rectangle_Shield" : "Badge_Shield";
                    foreach (var sh in new[] { "Round_Shield", "Badge_Shield", "Rectangle_Shield", "Spike_Shield" }) if (sh != shield) late.Add(sh);
                    if (head == null) late.Add("Knight_Helmet");
                    s.partsR = new[] { "1H_Sword" }; s.partsL = shield != null ? new[] { shield } : null;
                    s.glowR = Glow(main); s.glowL = Glow(off);
                    break;
                }
                case "cleric":
                case "wizard":
                {
                    bool staff = main != null && main.B.slot == ItemSlot.Staff;
                    if (!staff) late.Add("2H_Staff");
                    if (staff || main == null) late.Add("Spellbook_open");
                    if (staff || off == null) late.Add("1H_Wand");
                    if (h.id == "wizard" && head == null) late.Add("Mage_Hat");
                    s.partsR = new[] { "2H_Staff", "Spellbook_open" }; s.partsL = new[] { "1H_Wand" };
                    s.glowR = Glow(main); s.glowL = Glow(off);
                    break;
                }
            }
            s.hideLate = late.ToArray();
            return s;
        }

        public static CharSpec Hero(HeroDef h, CosmeticDef look)
        {
            var s = new CharSpec { kind = "kk", height = 0.5f, rim = new Color(1f, 0.85f, 0.6f, 0.45f) };
            switch (h.id)
            {
                case "paladin":
                    s.path = "KK/Chars/Knight"; s.tex = "KK/Tex/knight_texture";
                    s.hide = new[] { "1H_Sword_Offhand", "2H_Sword" };
                    s.tintParts = new[] { "Knight_Cape" };
                    break;
                case "cleric":
                    // the Mage body in white and gold robes, without the pointed hat
                    s.path = "KK/Chars/Mage"; s.tex = "KK/Tex/mage_texture"; s.attack = "Spellcast_Shoot";
                    s.hide = new[] { "Mage_Hat", "2H_Staff", "Spellbook" };
                    s.tintParts = new[] { "Mage_Body", "Mage_Cape", "Mage_ArmLeft", "Mage_ArmRight" };
                    s.tint = Pal.H("F4ECD8");
                    s.bleach = 0.85f;
                    break;
                case "wizard":
                    s.path = "KK/Chars/Mage"; s.tex = "KK/Tex/mage_texture"; s.attack = "Spellcast_Shoot";
                    s.hide = new[] { "Spellbook" };
                    s.tintParts = new[] { "Mage_Cape", "Mage_Hat" };
                    break;
                case "barbarian":
                    s.path = "KK/Chars/Barbarian"; s.tex = "KK/Tex/barbarian_texture"; s.attack = "2H_Melee_Attack_Chop";
                    s.hide = new[] { "1H_Axe_Offhand", "Barbarian_Round_Shield", "1H_Axe", "Mug" };
                    s.tintParts = new[] { "Barbarian_Cape" };
                    break;
                default:
                    s.path = "KK/Chars/RogueHooded"; s.tex = "KK/Tex/rogue_texture"; s.attack = "Dualwield_Melee_Attack_Slice";
                    s.hide = new[] { "1H_Crossbow", "2H_Crossbow", "Throwable" };
                    s.tintParts = new[] { "Rogue_Cape", "Rogue_Head_Hooded" };
                    break;
            }
            s.personality = h.id;
            if (look != null && look.cost > 0) s.tint = Color.Lerp(Color.white, look.a * 1.6f, 0.75f);
            else if (h.id != "cleric") s.tintParts = null;
            return s;
        }

        /// <summary>Monster model for a MonsterDef art id (see Data.cs).</summary>
        static CharSpec Q(string model, string kind, float height, Color rim, Color emit = default, string attack = null)
            => new CharSpec { path = "QM/" + model, tex = MonsterTex, kind = kind, height = height, rim = rim, emit = emit, attack = attack };

        public static CharSpec Monster(int art)
        {
            switch (art)
            {
                case 0: return new CharSpec { path = "QM/Slime", tex = MonsterTex, kind = "blob", height = 0.2f, rim = new Color(0.6f, 1f, 0.5f, 0.3f) };
                case 1: return new CharSpec { path = "QM/Goblin", tex = MonsterTex, kind = "big", height = 0.42f, attack = "Weapon" };
                case 2: return new CharSpec { path = "KK/Chars/Skeleton_Warrior", tex = SkeletonTex, kind = "kks", height = 0.47f, weaponR = "KK/Weapons/Skeleton_Blade", weaponL = "KK/Weapons/Skeleton_Shield_Small_A", rim = new Color(0.6f, 0.85f, 1f, 0.35f) };
                case 3: return new CharSpec { path = "QM/Toad", tex = MonsterTex, kind = "big", height = 0.34f, rim = new Color(0.8f, 1f, 0.3f, 0.3f) };
                case 4: return new CharSpec { path = "QM/Ghoul", tex = MonsterTex, kind = "big", height = 0.5f, rim = new Color(0.6f, 1f, 0.6f, 0.35f) };
                case 5: return new CharSpec { path = "QM/Orc", tex = MonsterTex, kind = "big", height = 0.62f, attack = "Weapon" };
                case 7: return new CharSpec { path = "QM/Wraith", tex = MonsterTex, kind = "fly", height = 0.5f, rim = new Color(0.6f, 0.7f, 1f, 0.7f), emit = new Color(0.25f, 0.2f, 0.5f, 0.6f) };
                case 8: return new CharSpec { path = "KK/Chars/Skeleton_Warrior", tex = SkeletonTex, kind = "kks", height = 0.82f, weaponR = "KK/Weapons/Skeleton_Axe", weaponL = "KK/Weapons/Skeleton_Shield_Large_A", tint = Pal.H("F2E6C8"), rim = new Color(1f, 0.55f, 0.25f, 0.6f), attack = "1H_Melee_Attack_Chop" };
                case 9: return new CharSpec { path = "KK/Chars/Skeleton_Mage", tex = SkeletonTex, kind = "kks", height = 0.7f, weaponR = "KK/Weapons/Skeleton_Staff", tint = Pal.H("C8B0F0"), rim = new Color(0.75f, 0.45f, 1f, 0.8f), emit = new Color(0.3f, 0.1f, 0.5f, 0.35f), attack = "Spellcast_Shoot" };
                case 10: return new CharSpec { path = "KK/Chars/Skeleton_Minion", tex = SkeletonTex, kind = "kks", height = 0.42f, weaponR = "KK/Weapons/Skeleton_Blade", rim = new Color(0.6f, 0.85f, 1f, 0.35f) };
                // ---- Act II: the Sewers ----
                case 11: return Q("Armabee", "fly", 0.36f, new Color(1f, 0.85f, 0.3f, 0.3f));
                case 12: return Q("Mushnub", "blob", 0.3f, new Color(1f, 0.5f, 0.5f, 0.3f));
                case 13: return Q("Squidle", "fly", 0.42f, new Color(0.7f, 0.6f, 1f, 0.35f));
                case 14: return Q("PinkBlob", "blob", 0.24f, new Color(1f, 0.6f, 0.85f, 0.3f));
                case 15: return Q("Glub", "fly", 0.42f, new Color(0.5f, 1f, 0.7f, 0.3f));
                case 16: return Q("Goleling", "fly", 0.45f, new Color(0.8f, 0.8f, 0.85f, 0.3f));
                case 17: return Q("Ghost", "fly", 0.48f, new Color(0.6f, 0.9f, 1f, 0.7f), new Color(0.15f, 0.3f, 0.4f, 0.5f));
                // ---- Act III: the Ice Caves ----
                case 18: return Q("Birb", "big", 0.34f, new Color(0.6f, 0.85f, 1f, 0.3f));
                case 19: return Q("Ninja", "big", 0.48f, new Color(0.7f, 0.7f, 1f, 0.3f), default, "Weapon");
                case 20: return Q("Alpaking", "fly", 0.42f, new Color(1f, 0.95f, 0.85f, 0.3f));
                case 21: return Q("Tribal", "big", 0.5f, new Color(1f, 0.75f, 0.5f, 0.3f), default, "Weapon");
                case 22: return Q("Yeti", "big", 0.66f, new Color(0.75f, 0.9f, 1f, 0.35f));
                case 23: return Q("Demon", "big", 0.58f, new Color(1f, 0.45f, 0.25f, 0.5f), new Color(0.3f, 0.05f, 0f, 0.3f), "Weapon");
                case 27: return new CharSpec { path = "KK/Chars/Skeleton_Warrior", tex = SkeletonTex, kind = "kks", height = 0.5f, weaponR = "KK/Weapons/Skeleton_Blade", weaponL = "KK/Weapons/Skeleton_Shield_Small_A", tint = Pal.H("B8E0FF"), rim = new Color(0.5f, 0.85f, 1f, 0.6f) };
                // ---- act bosses ----
                case 24: return Q("BlueDemon", "big", 0.8f, new Color(0.4f, 0.6f, 1f, 0.7f), new Color(0.05f, 0.1f, 0.35f, 0.35f), "Weapon");
                case 25: return Q("MushroomKing", "big", 0.8f, new Color(1f, 0.55f, 0.5f, 0.6f), default, "Weapon");
                case 26: return Q("Dragon_Evolved", "fly", 0.86f, new Color(1f, 0.4f, 0.2f, 0.7f), new Color(0.35f, 0.05f, 0f, 0.3f));
                case 28: return Q("Yeti", "big", 0.82f, new Color(0.6f, 0.85f, 1f, 0.75f), new Color(0.1f, 0.2f, 0.35f, 0.35f));
                // ---- evolved forms (elites) ----
                case 31: return Q("Armabee_Evolved", "fly", 0.46f, new Color(1f, 0.3f, 0.2f, 0.6f));
                case 32: return Q("Mushnub_Evolved", "blob", 0.4f, new Color(1f, 0.3f, 0.2f, 0.6f));
                case 35: return Q("Glub_Evolved", "fly", 0.55f, new Color(1f, 0.3f, 0.2f, 0.6f));
                case 36: return Q("Goleling_Evolved", "fly", 0.58f, new Color(1f, 0.3f, 0.2f, 0.6f));
                case 40: return Q("Alpaking_Evolved", "fly", 0.55f, new Color(1f, 0.3f, 0.2f, 0.6f));
                default: return null; // 6: the mimic stays a code-built chest with teeth
            }
        }

        // ---------------------------------------------------------------- dungeon pieces
        /// <summary>Collects dungeon pieces for one room and merges them into a single mesh (two submeshes: structure, props).</summary>
        public class RoomMesh
        {
            readonly List<CombineInstance> structure = new List<CombineInstance>();
            readonly List<CombineInstance> props = new List<CombineInstance>();
            public readonly List<(Vector3 pos, Color col, float range, float intensity, bool flicker)> lights = new List<(Vector3, Color, float, float, bool)>();
            public readonly List<(Vector3 pos, string kind)> fx = new List<(Vector3, string)>();

            /// <summary>Adds a piece at a room-local position (board units), turned by yaw, scaled relative to the dungeon scale.</summary>
            public void Add(string name, Vector3 pos, float yaw = 0f, Vector3? scale = null, bool structural = false)
            {
                var p = Prefab("KK/Dungeon/" + name);
                if (p == null) return;
                Vector3 sc = (scale ?? Vector3.one) * DungeonScale;
                var m = Matrix4x4.TRS(pos, Quaternion.Euler(0, yaw, 0), sc);
                foreach (var mf in p.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    // includes the root's own import rotation/scale (the prefab asset has no parent)
                    var rel = mf.transform.localToWorldMatrix;
                    for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
                        (structural ? structure : props).Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = s, transform = m * rel });
                }
            }

            public void Light(Vector3 pos, Color c, float range, float intensity, bool flicker = true) => lights.Add((pos, c, range, intensity, flicker));
            public void Fx(Vector3 pos, string kind) => fx.Add((pos, kind));
            /// <summary>A separate, animatable piece (a chest whose lid opens).</summary>
            public readonly List<(string name, Vector3 pos, float yaw, float scale)> live = new List<(string, Vector3, float, float)>();
            public void Live(string name, Vector3 pos, float yaw, float scale) => live.Add((name, pos, yaw, scale));

            public Mesh Build()
            {
                var parts = new List<CombineInstance>();
                foreach (var list in new[] { structure, props })
                {
                    var sub = new Mesh { indexFormat = IndexFormat.UInt32 };
                    if (list.Count > 0) sub.CombineMeshes(list.ToArray(), true, true);
                    parts.Add(new CombineInstance { mesh = sub, transform = Matrix4x4.identity });
                }
                var mesh = new Mesh { indexFormat = IndexFormat.UInt32, name = "room" };
                mesh.CombineMeshes(parts.ToArray(), false, false);
                foreach (var c in parts) Object.Destroy(c.mesh);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        /// <summary>Tile-style tint for floors and walls (cosmetic).</summary>
        public static Color StyleTint(string style)
        {
            switch (style)
            {
                case "tiles_marble": return new Color(1.45f, 1.42f, 1.5f);
                case "tiles_moss": return new Color(0.82f, 1.05f, 0.72f);
                case "tiles_sand": return new Color(1.35f, 1.08f, 0.78f);
                case "tiles_obsidian": return new Color(0.78f, 0.66f, 1.0f);
                case "tiles_bone": return new Color(1.45f, 1.36f, 1.15f);
                default: return Color.white;
            }
        }
    }
}
