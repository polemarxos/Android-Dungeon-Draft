using UnityEngine;

namespace DungeonDraft
{
    /// <summary>Particle effects built in code: looping room effects (fire, torches, magic) and one-shot bursts (hits, coins, heals).</summary>
    public static class Fx
    {
        static Material add, alpha;
        public static bool High = true;   // graphics setting: Low skips the ambient effects and thins the rest
        static Transform burstRoot;

        static void Init()
        {
            if (add != null) return;
            add = new Material(Shader.Find("DungeonDraft/ParticleAdd") ?? Resources.Load<Shader>("ParticleAdd"));
            alpha = new Material(Shader.Find("DungeonDraft/ParticleAlpha") ?? Resources.Load<Shader>("ParticleAlpha"));
        }

        static Gradient Grad(params (Color c, float t)[] keys)
        {
            var g = new Gradient();
            var ck = new GradientColorKey[keys.Length];
            var ak = new GradientAlphaKey[keys.Length];
            for (int i = 0; i < keys.Length; i++) { ck[i] = new GradientColorKey(keys[i].c, keys[i].t); ak[i] = new GradientAlphaKey(keys[i].c.a, keys[i].t); }
            g.SetKeys(ck, ak);
            return g;
        }

        static ParticleSystem Make(Transform parent, Vector3 local, string name, bool additive = true)
        {
            Init();
            var go = new GameObject("fx " + name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.layer = parent != null ? parent.gameObject.layer : 0;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.playOnAwake = true;
            main.maxParticles = 200;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = additive ? add : alpha;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingFudge = additive ? 0f : 10f;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.02f;
            return ps;
        }

        static void Colour(ParticleSystem ps, Gradient g)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(g);
        }

        static void Shrink(ParticleSystem ps, float end = 0f)
        {
            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, end));
        }

        /// <summary>A looping effect in a room (room-local position).</summary>
        public static void Attach(Transform parent, Vector3 local, string kind)
        {
            bool ambient = kind == "sparkle" || kind == "wisps" || kind == "dark" || kind == "miasma" || kind == "holy" || kind == "toxic";
            if (!High && ambient) return;
            ParticleSystem ps = null;
            ParticleSystem.MainModule main;
            ParticleSystem.EmissionModule em;
            switch (kind)
            {
                case "torch":
                case "candle":
                {
                    bool t = kind == "torch";
                    ps = Make(parent, local, kind);
                    main = ps.main;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(t ? 0.35f : 0.25f, t ? 0.55f : 0.4f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(t ? 0.12f : 0.05f, t ? 0.25f : 0.1f);
                    main.startSize = new ParticleSystem.MinMaxCurve(t ? 0.05f : 0.022f, t ? 0.09f : 0.035f);
                    main.gravityModifier = t ? -0.05f : -0.02f;
                    em = ps.emission; em.rateOverTime = High ? (t ? 26f : 10f) : (t ? 12f : 5f);
                    var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 8f; sh.radius = t ? 0.02f : 0.006f;
                    sh.rotation = new Vector3(-90f, 0, 0);
                    Colour(ps, Grad((new Color(1f, 0.95f, 0.6f, 1f), 0f), (new Color(1f, 0.55f, 0.15f, 0.9f), 0.4f), (new Color(0.9f, 0.2f, 0.05f, 0f), 1f)));
                    Shrink(ps, 0.2f);
                    break;
                }
                case "fire":
                {
                    ps = Make(parent, local, kind);
                    main = ps.main;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
                    main.gravityModifier = -0.08f;
                    em = ps.emission; em.rateOverTime = High ? 46f : 20f;
                    var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 12f; sh.radius = 0.06f; sh.rotation = new Vector3(-90f, 0, 0);
                    Colour(ps, Grad((new Color(1f, 0.95f, 0.6f, 1f), 0f), (new Color(1f, 0.5f, 0.12f, 0.85f), 0.45f), (new Color(0.6f, 0.1f, 0.05f, 0f), 1f)));
                    Shrink(ps, 0.15f);
                    Embers(parent, local, 10f);
                    if (High) Smoke(parent, local + Vector3.up * 0.25f);
                    break;
                }
                case "embers":
                    Embers(parent, local, 14f);
                    return;
                case "portal":
                case "holy":
                case "boss_lich":
                case "boss_warden":
                case "wisps":
                case "curse":
                case "sparkle":
                {
                    Color c = kind == "portal" ? new Color(0.45f, 0.85f, 1f, 1f) : kind == "holy" ? new Color(0.75f, 0.9f, 1f, 1f)
                        : kind == "boss_lich" ? new Color(0.7f, 0.35f, 1f, 1f) : kind == "boss_warden" ? new Color(1f, 0.45f, 0.2f, 1f)
                        : kind == "wisps" ? new Color(0.65f, 0.55f, 1f, 1f) : kind == "curse" ? new Color(1f, 0.25f, 0.35f, 1f) : new Color(1f, 0.85f, 0.4f, 1f);
                    ps = Make(parent, local, kind);
                    main = ps.main;
                    bool spark = kind == "sparkle";
                    main.startLifetime = new ParticleSystem.MinMaxCurve(spark ? 0.5f : 1.2f, spark ? 1f : 2.2f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, spark ? 0.04f : 0.08f);
                    main.startSize = new ParticleSystem.MinMaxCurve(spark ? 0.02f : 0.025f, spark ? 0.045f : 0.06f);
                    main.gravityModifier = spark ? 0f : -0.02f;
                    em = ps.emission; em.rateOverTime = (High ? 1f : 0.5f) * (kind == "portal" ? 18f : spark ? 8f : 10f);
                    var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = kind == "portal" ? 0.16f : kind.StartsWith("boss") ? 0.3f : 0.18f;
                    Colour(ps, Grad((new Color(c.r, c.g, c.b, 0f), 0f), (c, spark ? 0.3f : 0.25f), (new Color(c.r, c.g, c.b, 0f), 1f)));
                    var nz = ps.noise; nz.enabled = !spark; nz.strength = 0.08f; nz.frequency = 1.2f;
                    break;
                }
                case "toxic":
                case "gas":
                case "miasma":
                case "dark":
                {
                    bool dark = kind == "dark", mias = kind == "miasma";
                    ps = Make(parent, local, kind, !dark && !mias);
                    main = ps.main;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.6f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.24f);
                    main.gravityModifier = -0.01f;
                    em = ps.emission; em.rateOverTime = (High ? 1f : 0.5f) * (kind == "gas" ? 10f : 6f);
                    var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.25f;
                    Color c = dark ? new Color(0.02f, 0.01f, 0.04f, 0.7f) : mias ? new Color(0.12f, 0.2f, 0.08f, 0.45f) : new Color(0.45f, 1f, 0.3f, 0.25f);
                    Colour(ps, Grad((new Color(c.r, c.g, c.b, 0f), 0f), (c, 0.35f), (new Color(c.r, c.g, c.b, 0f), 1f)));
                    var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.6f, 1, 1.4f));
                    break;
                }
                case "drip":
                {
                    ps = Make(parent, local, kind, false);
                    main = ps.main;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
                    main.startSpeed = 0f;
                    main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.02f);
                    main.gravityModifier = 0.5f;
                    em = ps.emission; em.rateOverTime = 1.6f;
                    var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.01f;
                    Colour(ps, Grad((new Color(0.6f, 0.9f, 0.7f, 0.8f), 0f), (new Color(0.5f, 0.8f, 0.6f, 0.6f), 1f)));
                    break;
                }
                case "elite":
                {
                    ps = Make(parent, local, kind);
                    main = ps.main;
                    main.simulationSpace = ParticleSystemSimulationSpace.Local;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.15f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
                    main.gravityModifier = -0.08f;
                    em = ps.emission; em.rateOverTime = High ? 18f : 8f;
                    var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.14f; sh.rotation = new Vector3(90f, 0, 0);
                    Colour(ps, Grad((new Color(1f, 0.6f, 0.2f, 1f), 0f), (new Color(1f, 0.25f, 0.1f, 0.8f), 0.5f), (new Color(0.6f, 0.05f, 0.05f, 0f), 1f)));
                    break;
                }
                case "fountain":
                {
                    ps = Make(parent, local, kind);
                    main = ps.main;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.6f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 0.5f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.03f);
                    main.gravityModifier = 0.25f;
                    em = ps.emission; em.rateOverTime = High ? 40f : 18f;
                    var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 18f; sh.radius = 0.01f; sh.rotation = new Vector3(-90f, 0, 0);
                    Colour(ps, Grad((new Color(0.6f, 0.9f, 1f, 0.9f), 0f), (new Color(0.3f, 0.7f, 1f, 0f), 1f)));
                    break;
                }
                default: return;
            }
            if (ps != null) ps.Play();
        }

        static void Embers(Transform parent, Vector3 local, float rate)
        {
            var ps = Make(parent, local, "embers");
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.018f);
            main.gravityModifier = -0.05f;
            var em = ps.emission; em.rateOverTime = High ? rate : rate * 0.4f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 25f; sh.radius = 0.05f; sh.rotation = new Vector3(-90f, 0, 0);
            Colour(ps, Grad((new Color(1f, 0.8f, 0.3f, 1f), 0f), (new Color(1f, 0.4f, 0.1f, 0f), 1f)));
            var nz = ps.noise; nz.enabled = true; nz.strength = 0.15f; nz.frequency = 2f;
            ps.Play();
        }

        static void Smoke(Transform parent, Vector3 local)
        {
            var ps = Make(parent, local, "smoke", false);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.18f);
            var em = ps.emission; em.rateOverTime = 5f;
            Colour(ps, Grad((new Color(0.2f, 0.18f, 0.2f, 0f), 0f), (new Color(0.2f, 0.18f, 0.2f, 0.25f), 0.3f), (new Color(0.2f, 0.18f, 0.2f, 0f), 1f)));
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.6f, 1, 2f));
            ps.Play();
        }

        /// <summary>Slow dust motes floating over the whole board.</summary>
        public static void Dust(Transform parent)
        {
            if (!High) return;
            var ps = Make(parent, new Vector3(0, 0.6f, 2f), "dust");
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.005f, 0.02f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.02f);
            main.maxParticles = 120;
            main.prewarm = true;
            main.loop = true;
            var em = ps.emission; em.rateOverTime = 12f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(3.6f, 0.9f, 5.6f);
            Colour(ps, Grad((new Color(1f, 0.85f, 0.6f, 0f), 0f), (new Color(1f, 0.85f, 0.6f, 0.35f), 0.5f), (new Color(1f, 0.85f, 0.6f, 0f), 1f)));
            var nz = ps.noise; nz.enabled = true; nz.strength = 0.05f; nz.frequency = 0.5f;
            ps.Play();
        }

        /// <summary>Ice Caves: slow snow falling over the board.</summary>
        public static void Snow(Transform parent)
        {
            var ps = Make(parent, new Vector3(0, 2.4f, 2f), "snow");
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
            main.gravityModifier = 0.03f;
            main.maxParticles = High ? 260 : 90;
            main.prewarm = true; main.loop = true;
            var em = ps.emission; em.rateOverTime = High ? 40f : 14f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(4.6f, 0.1f, 7f);
            Colour(ps, Grad((new Color(0.9f, 0.95f, 1f, 0f), 0f), (new Color(0.9f, 0.95f, 1f, 0.8f), 0.15f), (new Color(0.9f, 0.95f, 1f, 0.6f), 0.85f), (new Color(0.9f, 0.95f, 1f, 0f), 1f)));
            var nz = ps.noise; nz.enabled = true; nz.strength = 0.08f; nz.frequency = 0.4f;
            ps.Play();
        }

        /// <summary>Sewers: water dripping from the ceiling around the board.</summary>
        public static void Drips(Transform parent)
        {
            if (!High) return;
            foreach (var p in new[] { new Vector3(-2.0f, 2.2f, 0.8f), new Vector3(2.1f, 2.2f, 2.4f), new Vector3(-1.9f, 2.2f, 4.2f), new Vector3(1.8f, 2.2f, 5.2f) })
                Attach(parent, p, "drip");
        }

        /// <summary>Low ground mist drifting across the board.</summary>
        public static void Mist(Transform parent)
        {
            if (!High) return;
            var ps = Make(parent, new Vector3(0, 0.06f, 2f), "mist", false);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 11f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.04f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.maxParticles = 50;
            main.prewarm = true;
            main.loop = true;
            var em = ps.emission; em.rateOverTime = 5f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(4.2f, 0.04f, 6.2f);
            var c = new Color(0.55f, 0.5f, 0.7f, 0.11f);
            Colour(ps, Grad((new Color(c.r, c.g, c.b, 0f), 0f), (c, 0.5f), (new Color(c.r, c.g, c.b, 0f), 1f)));
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.03f, 0.06f); vel.y = new ParticleSystem.MinMaxCurve(0f, 0f); vel.z = new ParticleSystem.MinMaxCurve(-0.01f, 0.01f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            ps.Play();
        }

        /// <summary>The additive particle material (weapon trails use it too).</summary>
        public static Material Additive { get { Init(); return add; } }

        /// <summary>A glowing bolt flying from one point to another, bursting on arrival (spells, wands, the Lich).</summary>
        public static void Bolt(Vector3 from, Vector3 to, Color c, float dur = 0.22f, string impact = "magic")
        {
            Init();
            if (burstRoot == null) burstRoot = new GameObject("Bursts").transform;
            var go = new GameObject("bolt");
            go.transform.SetParent(burstRoot, false);
            go.transform.position = from;
            var tr = go.AddComponent<TrailRenderer>();
            tr.sharedMaterial = add;
            tr.time = 0.18f;
            tr.minVertexDistance = 0.01f;
            tr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.06f), new Keyframe(1f, 0f));
            tr.colorGradient = Grad((new Color(1f, 1f, 1f, 1f), 0f), (new Color(c.r, c.g, c.b, 0.8f), 0.3f), (new Color(c.r, c.g, c.b, 0f), 1f));
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var core = Make(go.transform, Vector3.zero, "boltcore");
            var m = core.main;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            m.startLifetime = 0.25f; m.startSpeed = 0.05f; m.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.06f);
            var em = core.emission; em.rateOverTime = High ? 70f : 30f;
            var sh = core.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.015f;
            Colour(core, Grad((new Color(1f, 1f, 1f, 1f), 0f), (c, 0.4f), (new Color(c.r, c.g, c.b, 0f), 1f)));
            core.Play();
            go.AddComponent<Flyer>().Go(from, to, dur, impact);
        }

        class Flyer : MonoBehaviour
        {
            Vector3 a, b; float t, dur; string impact; bool done;
            public void Go(Vector3 from, Vector3 to, float d, string imp) { a = from; b = to; dur = Mathf.Max(0.05f, d); impact = imp; }
            void Update()
            {
                if (done) return;
                t += Time.deltaTime / dur;
                var p = Vector3.Lerp(a, b, Mathf.Clamp01(t));
                p.y += Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * 0.06f;
                transform.position = p;
                if (t >= 1f)
                {
                    done = true;
                    if (impact != null) Burst(b, impact);
                    var ps = GetComponentInChildren<ParticleSystem>();
                    if (ps != null) ps.Stop();
                    Destroy(gameObject, 0.4f);
                }
            }
        }

        // ---------------------------------------------------------------- one-shot bursts
        public static void Burst(Vector3 world, string kind)
        {
            Init();
            if (burstRoot == null) burstRoot = new GameObject("Bursts").transform;
            Color c; int n; float speed, size, life, grav; bool addv = true;
            switch (kind)
            {
                case "hit": c = new Color(1f, 0.95f, 0.75f, 1f); n = 14; speed = 0.9f; size = 0.03f; life = 0.25f; grav = 0.3f; break;
                case "hurt": c = new Color(1f, 0.3f, 0.25f, 1f); n = 12; speed = 0.7f; size = 0.03f; life = 0.3f; grav = 0.5f; break;
                case "coins": c = new Color(1f, 0.8f, 0.25f, 1f); n = 16; speed = 0.8f; size = 0.035f; life = 0.7f; grav = 1.6f; break;
                case "heal": c = new Color(0.45f, 1f, 0.55f, 1f); n = 18; speed = 0.25f; size = 0.04f; life = 0.9f; grav = -0.25f; break;
                case "level": c = new Color(1f, 0.9f, 0.4f, 1f); n = 40; speed = 0.6f; size = 0.04f; life = 1.0f; grav = -0.1f; break;
                case "death": c = new Color(0.25f, 0.22f, 0.28f, 0.6f); n = 14; speed = 0.3f; size = 0.12f; life = 0.9f; grav = -0.1f; addv = false; break;
                case "summon": c = new Color(0.7f, 0.4f, 1f, 1f); n = 30; speed = 0.5f; size = 0.045f; life = 0.8f; grav = -0.2f; break;
                case "magic": c = new Color(0.55f, 0.75f, 1f, 1f); n = 26; speed = 0.9f; size = 0.04f; life = 0.6f; grav = 0f; break;
                case "trap": c = new Color(0.85f, 0.85f, 0.9f, 1f); n = 16; speed = 0.7f; size = 0.03f; life = 0.35f; grav = 1.2f; break;
                case "bone": c = new Color(0.92f, 0.88f, 0.78f, 1f); n = 9; speed = 0.9f; size = 0.028f; life = 0.6f; grav = 2.2f; addv = false; break;
                case "slime": c = new Color(0.45f, 0.9f, 0.35f, 0.9f); n = 12; speed = 0.8f; size = 0.032f; life = 0.55f; grav = 2.0f; addv = false; break;
                case "blood": c = new Color(0.55f, 0.06f, 0.05f, 0.9f); n = 10; speed = 0.8f; size = 0.025f; life = 0.5f; grav = 2.2f; addv = false; break;
                case "ichor": c = new Color(0.4f, 0.75f, 1f, 0.9f); n = 10; speed = 0.8f; size = 0.028f; life = 0.5f; grav = 1.5f; break;
                case "dust": c = new Color(0.55f, 0.5f, 0.45f, 0.35f); n = 4; speed = 0.12f; size = 0.05f; life = 0.6f; grav = -0.05f; addv = false; break;
                case "crit": c = new Color(1f, 0.85f, 0.35f, 1f); n = 26; speed = 1.4f; size = 0.035f; life = 0.35f; grav = 0.2f; break;
                case "gas": c = new Color(0.55f, 0.85f, 0.3f, 0.35f); n = 14; speed = 0.25f; size = 0.16f; life = 1.4f; grav = -0.08f; addv = false; break;
                case "splinters": c = new Color(0.45f, 0.32f, 0.2f, 1f); n = 12; speed = 0.6f; size = 0.03f; life = 0.9f; grav = 2.5f; addv = false; break;
                default: c = Color.white; n = 10; speed = 0.5f; size = 0.03f; life = 0.4f; grav = 0f; break;
            }
            if (!High) n = Mathf.Max(4, n / 2);
            var ps = Make(burstRoot, world, kind, addv);
            var main = ps.main;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            main.gravityModifier = grav;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)n) });
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.05f;
            Colour(ps, Grad((c, 0f), (new Color(c.r, c.g, c.b, c.a * 0.8f), 0.5f), (new Color(c.r, c.g, c.b, 0f), 1f)));
            ps.Play();
        }
    }
}
