using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DungeonDraft
{
    /// <summary>A figure in the dungeon (hero or monster) with simple code animation: walk hops, lunges, hit flashes, death.</summary>
    public class Actor : MonoBehaviour
    {
        public static float Speed = 1f;
        MeshRenderer mr;
        MaterialPropertyBlock mpb;
        public Vector3 home;
        Vector3 from, to;
        float moveT = 1f, moveDur = 0.3f;
        float lungeT = 1f; Vector3 lungeDir;
        float hitT = 1f; Color hitCol;
        float dieT = -1f;
        float spawnT = 0f;
        float yaw, yawTarget;
        float bob;
        public bool floating;
        public float baseScale = 1f;
        public int art = -1;                 // monster art id (for impact bits); -1 for heroes and code-built monsters
        TrailRenderer swing;                 // weapon trail, only drawn while swinging
        float stepT;

        Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var r = FindDeep(c, name); if (r != null) return r; }
            return null;
        }

        /// <summary>The right hand (weapon or wand tip), for bolts and trails.</summary>
        public Vector3 HandPos()
        {
            if (rig != null)
            {
                var h = FindDeep(rig.root.transform, "handslot.r");
                if (h != null) return h.position;
            }
            return transform.position + Vector3.up * 0.25f;
        }

        void MakeSwing()
        {
            if (swing != null || rig == null || rig.personality == null) return;
            var h = FindDeep(rig.root.transform, "handslot.r");
            if (h == null) return;
            var go = new GameObject("swing");
            go.transform.SetParent(h, false);
            go.transform.localPosition = new Vector3(0f, 0.6f, 0f);   // along the blade (KayKit hand space, model scale ~0.25)
            swing = go.AddComponent<TrailRenderer>();
            swing.sharedMaterial = Fx.Additive;
            swing.time = 0.14f;
            swing.minVertexDistance = 0.005f;
            swing.widthCurve = new AnimationCurve(new Keyframe(0f, 0.05f), new Keyframe(1f, 0f));
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.85f), 0f), new GradientColorKey(new Color(0.8f, 0.85f, 1f), 1f) },
                      new[] { new GradientAlphaKey(0.55f, 0f), new GradientAlphaKey(0f, 1f) });
            swing.colorGradient = g;
            swing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            swing.emitting = false;
        }
        public bool Dead => dieT >= 0f;
        public Rig rig;
        float busy;           // seconds left on a one-shot clip (attack, hit, spawn, cheer)
        string loopClip;
        float lastSpeed = -1f;
        bool flashOn;

        /// <summary>An actor driven by an animated model (KayKit / Quaternius) instead of a code-built mesh.</summary>
        public static Actor MakeRig(Rig rig, Vector3 pos, float yaw, Transform parent)
        {
            var go = new GameObject("actor " + rig.root.name);
            go.transform.SetParent(parent, false);
            rig.root.transform.SetParent(go.transform, false);
            rig.root.transform.localPosition = Vector3.zero;
            var a = go.AddComponent<Actor>();
            a.rig = rig;
            a.mpb = new MaterialPropertyBlock();
            a.home = a.from = a.to = pos;
            a.yaw = a.yawTarget = yaw;
            a.floating = rig.floating;
            a.bob = Random.value * 6f;
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            a.loopClip = rig.idle;
            return a;
        }

        void Clip(string c, float hold)
        {
            if (rig == null || !rig.Has(c)) return;
            rig.Once(c, 0.08f, false);
            busy = Mathf.Max(0.1f, Mathf.Min(hold, rig.anim[c].length));
            loopClip = null;
        }

        public void Cheer() { if (rig != null && !Dead) Clip(rig.cheer, 1.6f); }

        // ---- richer animation: one-shot actions, short sequences, idle wandering
        readonly List<(string clip, float hold)> seq = new List<(string, float)>();
        public bool wander;               // monsters pace around their room until a fight starts
        Vector3 wanderHome; float wanderT = -1f;
        Vector3 knockDir; float knockT = 1f;

        public bool Can(string clip) => rig != null && rig.Has(clip);

        /// <summary>Play a clip once (if this model has it) and hold it for up to <paramref name="hold"/> seconds.</summary>
        public bool Act(string clip, float hold)
        {
            if (!Can(clip) || Dead) return false;
            seq.Clear();
            Clip(clip, hold);
            return true;
        }

        /// <summary>Several clips in a row, e.g. sit down, sit, stand up.</summary>
        public bool Sequence(params (string clip, float hold)[] steps)
        {
            if (rig == null || Dead) return false;
            seq.Clear();
            foreach (var st in steps) if (rig.Has(st.clip)) seq.Add(st);
            if (seq.Count == 0) return false;
            var first = seq[0]; seq.RemoveAt(0);
            rig.anim.CrossFade(first.clip, 0.12f);
            busy = first.hold; loopClip = null;
            return true;
        }

        public void HitFlash(Color c) { hitT = 0f; hitCol = c; }
        public void Knock(Vector3 from) { knockDir = from; knockDir.y = 0; knockDir = knockDir.sqrMagnitude > 0.0001f ? knockDir.normalized : Vector3.zero; knockT = 0f; }

        public void StartWander() { wander = true; wanderHome = home; wanderT = Random.Range(0.5f, 3f); }

        void Wander(float dt)
        {
            if (!wander || rig == null || Dead || moveT < 1f || busy > 0f) return;
            wanderT -= dt;
            if (wanderT > 0f) return;
            wanderT = Random.Range(2.2f, 5f);
            if (Random.value < 0.25f && rig.Has(rig.taunt)) { Clip(rig.taunt, 1.2f); return; }
            var off = new Vector3(Random.Range(-0.12f, 0.12f), 0f, Random.Range(-0.1f, 0.1f));
            var dest = wanderHome + off;
            Face(dest - transform.localPosition);
            MoveTo(dest, (dest - transform.localPosition).magnitude / 0.18f + 0.3f);
        }

        /// <summary>Stop pacing and go back to the spot the room put us on.</summary>
        public void StopWander() { if (!wander) return; wander = false; if ((transform.localPosition - wanderHome).sqrMagnitude > 0.0004f) MoveTo(wanderHome, 0.25f); }

        public static Actor Make(Mesh mesh, Material mat, Vector3 pos, float yaw, Transform parent, float scale = 1f)
        {
            var go = new GameObject("actor");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.On;
            var a = go.AddComponent<Actor>();
            a.mr = r;
            a.mpb = new MaterialPropertyBlock();
            a.home = a.from = a.to = pos;
            a.yaw = a.yawTarget = yaw;
            a.baseScale = scale;
            a.bob = Random.value * 6f;
            go.transform.localPosition = pos;
            go.transform.localScale = Vector3.one * scale;
            return a;
        }

        public void MoveTo(Vector3 p, float dur)
        {
            from = transform.localPosition;
            from.y = home.y;
            to = p;
            home = p;
            moveT = 0f;
            moveDur = Mathf.Max(0.05f, dur);
            Vector3 d = p - from;
            if (d.sqrMagnitude > 0.0001f) yawTarget = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        public void Place(Vector3 p) { home = from = to = p; moveT = 1f; transform.localPosition = p; }
        public void Face(Vector3 dir) { if (dir.sqrMagnitude > 0.0001f) yawTarget = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg; }
        public void Lunge(Vector3 dir) { lungeDir = dir.normalized; lungeT = 0f; Face(dir); seq.Clear(); if (rig != null) Clip(rig.Pick(rig.attacks, rig.attack), 0.7f); if (Fx.High) MakeSwing(); }
        public void Hit(Color c) => Hit(c, false);
        /// <summary>Flash and flinch; a light hit (blocked by armour) plays a block instead.</summary>
        public void Hit(Color c, bool light)
        {
            hitT = 0f; hitCol = c;
            if (rig == null || Dead || (busy > 0.05f && seq.Count == 0)) return;
            seq.Clear();
            Clip(light && rig.Has(rig.block) ? rig.block : rig.Pick(rig.hits, rig.hit), 0.45f);
        }
        public void Die()
        {
            if (dieT >= 0f) return;
            dieT = 0f;
            seq.Clear(); wander = false;
            if (rig != null && rig.Has(rig.death)) { rig.anim.CrossFade(rig.Pick(rig.deaths, rig.death), 0.08f); busy = 99f; loopClip = null; }
        }
        public void Spawn()
        {
            if (rig != null && rig.Has(rig.spawn)) { Clip(rig.spawn, 1.2f); spawnT = 1f; return; }
            spawnT = 0.0001f; transform.localScale = Vector3.zero;
        }

        void Update()
        {
            float dt = Time.deltaTime * Speed;
            bob += dt * 4f;
            Vector3 p = home;
            bool moving = moveT < 1f;
            if (moveT < 1f)
            {
                moveT = Mathf.Min(1f, moveT + dt / moveDur);
                float e = rig != null ? moveT : moveT * moveT * (3f - 2f * moveT);
                p = Vector3.Lerp(from, to, e);
                if (rig == null) p.y += Mathf.Abs(Mathf.Sin(moveT * Mathf.PI * 2f)) * 0.04f;
            }
            if (swing != null) swing.emitting = lungeT < 0.85f && !Dead;
            if (moving && rig != null && rig.personality != null && Fx.High && !floating)
            {
                stepT -= dt;
                if (stepT <= 0f) { stepT = 0.32f; Fx.Burst(transform.position + Vector3.up * 0.01f, "dust"); }
            }
            if (lungeT < 1f)
            {
                lungeT = Mathf.Min(1f, lungeT + dt / (rig != null ? 0.4f : 0.28f));
                p += lungeDir * Mathf.Sin(lungeT * Mathf.PI) * (rig != null ? 0.08f : 0.14f);
            }
            if (knockT < 1f)
            {
                knockT = Mathf.Min(1f, knockT + dt / 0.3f);
                p += knockDir * Mathf.Sin(knockT * Mathf.PI) * 0.06f;
            }
            if (floating) p.y += 0.05f + Mathf.Sin(bob * 0.7f) * 0.025f;
            float sc = baseScale * (rig != null ? 1f : 1f + Mathf.Sin(bob) * 0.015f);
            if (rig != null)
            {
                if (!Mathf.Approximately(lastSpeed, Speed)) { rig.SetSpeed(Speed); lastSpeed = Speed; }
                if (dieT < 0f)
                {
                    busy -= dt;
                    if (busy <= 0f && seq.Count > 0)
                    {
                        var st = seq[0]; seq.RemoveAt(0);
                        rig.anim.CrossFade(st.clip, 0.15f);
                        busy = st.hold; loopClip = null;
                    }
                    Wander(dt);
                    if (busy <= 0f)
                    {
                        string want = moving ? rig.walk : rig.idle;
                        if (want != loopClip) { rig.Play(want, 0.15f); loopClip = want; }
                    }
                    else if (moving && rig.Has(rig.walk) && busy < 0.25f) { rig.Play(rig.walk, 0.2f); loopClip = rig.walk; busy = 0f; }
                }
            }
            if (spawnT > 0f && spawnT < 1f)
            {
                spawnT = Mathf.Min(1f, spawnT + dt / 0.4f);
                sc *= Mathf.SmoothStep(0f, 1f, spawnT);
            }
            if (hitT < 1f)
            {
                hitT = Mathf.Min(1f, hitT + dt / 0.25f);
                p += new Vector3(Mathf.Sin(hitT * 60f), 0, Mathf.Cos(hitT * 47f)) * 0.012f * (1f - hitT);
            }
            if (dieT >= 0f)
            {
                if (rig != null)
                {
                    // play the death clip, lie still a moment, then sink through the floor
                    dieT = Mathf.Min(1f, dieT + dt / 2.0f);
                    float k = Mathf.Clamp01((dieT - 0.55f) / 0.45f);
                    p.y -= k * k * 0.3f;
                    if (dieT >= 1f) { gameObject.SetActive(false); return; }
                }
                else
                {
                    dieT = Mathf.Min(1f, dieT + dt / 0.6f);
                    p.y -= dieT * dieT * 0.25f;
                    sc *= 1f - dieT * 0.9f;
                    if (dieT >= 1f) { gameObject.SetActive(false); return; }
                }
            }
            yaw = Mathf.MoveTowardsAngle(yaw, yawTarget, dt * 720f);
            transform.localPosition = p;
            transform.localRotation = Quaternion.Euler(dieT >= 0f && rig == null ? dieT * 70f : 0f, yaw, 0f);
            transform.localScale = Vector3.one * sc;

            bool flash = hitT < 1f;
            if (!flash && !flashOn) return;
            flashOn = flash;
            var fc = flash ? new Color(hitCol.r, hitCol.g, hitCol.b, (1f - hitT) * 1.6f) : Color.clear;
            if (rig != null)
                foreach (var r in rig.rends)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(mpb);
                    mpb.SetColor("_Flash", fc);
                    r.SetPropertyBlock(mpb);
                }
            else { mpb.SetColor("_Flash", fc); mr.SetPropertyBlock(mpb); }
        }
    }

    /// <summary>Builds and owns the 3D dungeon: tiles, props, actors, highlights, lights and the camera.</summary>
    public class Diorama : MonoBehaviour
    {
        public Camera cam;
        public Material lit, glow;
        Light moon;
        PostFX post;

        // ---------------------------------------------------------------- hero portrait (camp equipment screen)
        public const int PortraitLayer = 29;
        Camera pCam;
        RenderTexture pRT;
        Transform pRoot;
        Rig pRig;
        float pYaw = 200f;
        int pWanted = -10;

        /// <summary>Rebuilds the standing 3D portrait of the hero in their current gear.</summary>
        public void BuildPortrait(HeroDef h, CosmeticDef look, RunState run)
        {
            if (!Kit.Ready) return;
            if (pRoot == null)
            {
                pRoot = new GameObject("Portrait").transform;
                pRoot.position = new Vector3(0, -60f, 0);
                var cgo = new GameObject("Portrait camera");
                cgo.transform.SetParent(pRoot, false);
                pCam = cgo.AddComponent<Camera>();
                pCam.cullingMask = 1 << PortraitLayer;
                pCam.clearFlags = CameraClearFlags.SolidColor;
                pCam.backgroundColor = new Color(0.08f, 0.07f, 0.1f, 1f);
                pCam.fieldOfView = 26f;
                pCam.nearClipPlane = 0.05f; pCam.farClipPlane = 10f;
                pCam.transform.localPosition = new Vector3(0, 0.36f, -1.55f);
                pCam.transform.localRotation = Quaternion.Euler(6f, 0, 0);
                pRT = new RenderTexture(320, 384, 16, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "portrait" };
                pCam.targetTexture = pRT;
                pCam.enabled = false;
                foreach (var (dir, col, inten) in new[] { (new Vector3(40, 150, 0), new Color(1f, 0.9f, 0.78f), 1.25f), (new Vector3(20, -40, 0), new Color(0.55f, 0.6f, 1f), 0.55f), (new Vector3(-10, 0, 0), new Color(1f, 0.7f, 0.45f), 0.6f) })
                {
                    var lg = new GameObject("portrait light");
                    lg.transform.SetParent(pRoot, false);
                    lg.transform.localRotation = Quaternion.Euler(dir);
                    var l = lg.AddComponent<Light>();
                    l.type = LightType.Directional; l.color = col; l.intensity = inten; l.cullingMask = 1 << PortraitLayer; l.shadows = LightShadows.None;
                }
                var disc = new MB();
                disc.Disc(new Vector3(0, 0.002f, 0), 0.24f, 24, Pal.H("2A2430"));
                disc.Disc(new Vector3(0, 0.004f, 0), 0.2f, 24, Pal.H("3A3242"));
                var dg = new GameObject("plinth");
                dg.transform.SetParent(pRoot, false);
                dg.AddComponent<MeshFilter>().sharedMesh = disc.ToMesh("plinth");
                dg.AddComponent<MeshRenderer>().sharedMaterial = lit;
                dg.layer = PortraitLayer;
            }
            if (pRig != null && pRig.root != null) Destroy(pRig.root);
            pRig = Kit.Character(Kit.Hero(h, look != null && look.hero == h.id ? look : null, run), pRoot);
            if (pRig == null) return;
            Kit.SetLayer(pRig.root, PortraitLayer);
            foreach (var r in pRig.rends) if (r != null) r.shadowCastingMode = ShadowCastingMode.Off;
            if (pRig.Has(pRig.idle)) pRig.Play(pRig.idle);
        }

        // ---------------------------------------------------------------- hero gallery (hero select)
        Transform gRoot;
        readonly Dictionary<string, (Rig rig, Camera cam, RenderTexture rt)> gallery = new Dictionary<string, (Rig, Camera, RenderTexture)>();
        int gWanted = -10;
        float gYaw = 200f;

        /// <summary>A small standing 3D portrait of a hero for the hero select screen (one camera each, only while shown).</summary>
        public Texture HeroShot(HeroDef h, CosmeticDef look)
        {
            if (!Kit.Ready) return null;
            gWanted = Time.frameCount;
            if (gallery.TryGetValue(h.id, out var g)) return g.rt;
            if (gRoot == null) { gRoot = new GameObject("Hero gallery").transform; gRoot.position = new Vector3(0, -90f, 0); }
            int i = gallery.Count;
            var holder = new GameObject("g " + h.id).transform;
            holder.SetParent(gRoot, false);
            holder.localPosition = new Vector3(i * 4f, 0, 0);
            var rig = Kit.Character(Kit.Hero(h, look != null && look.hero == h.id ? look : null, null), holder);
            if (rig == null) return null;
            Kit.SetLayer(holder.gameObject, PortraitLayer);
            foreach (var r in rig.rends) if (r != null) r.shadowCastingMode = ShadowCastingMode.Off;
            if (rig.Has(rig.idle)) rig.Play(rig.idle);
            var cgo = new GameObject("cam");
            cgo.transform.SetParent(holder, false);
            var cam2 = cgo.AddComponent<Camera>();
            cam2.cullingMask = 1 << PortraitLayer;
            cam2.clearFlags = CameraClearFlags.SolidColor;
            cam2.backgroundColor = new Color(0, 0, 0, 0);
            cam2.fieldOfView = 24f;
            cam2.nearClipPlane = 0.05f; cam2.farClipPlane = 3f;
            cam2.transform.localPosition = new Vector3(0, 0.3f, -1.3f);
            cam2.transform.localRotation = Quaternion.Euler(5f, 0, 0);
            var rt = new RenderTexture(220, 260, 16, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "hero " + h.id };
            cam2.targetTexture = rt;
            cam2.enabled = false;
            if (gallery.Count == 0)
                foreach (var (dir, col, inten) in new[] { (new Vector3(40, 150, 0), new Color(1f, 0.9f, 0.78f), 1.3f), (new Vector3(20, -40, 0), new Color(0.55f, 0.6f, 1f), 0.6f), (new Vector3(-10, 0, 0), new Color(1f, 0.7f, 0.45f), 0.6f) })
                {
                    var lg = new GameObject("gallery light");
                    lg.transform.SetParent(gRoot, false);
                    lg.transform.localRotation = Quaternion.Euler(dir);
                    var l = lg.AddComponent<Light>();
                    l.type = LightType.Directional; l.color = col; l.intensity = inten; l.cullingMask = 1 << PortraitLayer; l.shadows = LightShadows.None;
                }
            gallery[h.id] = (rig, cam2, rt);
            return rt;
        }

        void UpdateGallery()
        {
            bool on = Time.frameCount - gWanted <= 2;
            foreach (var g in gallery.Values)
            {
                if (g.cam != null) g.cam.enabled = on;
                if (on && g.rig != null && g.rig.root != null) g.rig.root.transform.localRotation = Quaternion.Euler(0, 200f, 0);
            }
        }

        /// <summary>The portrait texture; call every frame it's on screen (the camera only renders while it's shown).</summary>
        public Texture Portrait() { pWanted = Time.frameCount; return pRT; }

        void UpdatePortrait()
        {
            if (pCam == null) return;
            bool on = Time.frameCount - pWanted <= 2 && pRig != null;
            pCam.enabled = on;
            if (!on) return;
            // standing still, a three-quarter view towards the camera (no spinning)
            if (pRig.root != null) pRig.root.transform.localRotation = Quaternion.Euler(0, 200f, 0);
        }
        ReflectionProbe probe;
        float probeDirty = -1f;   // seconds until the reflections are re-rendered (after the board changes)

        public void RefreshReflections() { if (probe != null) probeDirty = 0.6f; }

        /// <summary>Soft beams of light falling from cracks in the ceiling (additive, no lighting cost).</summary>
        void LightShafts(Transform parent)
        {
            var mb = new MB();
            void Beam(Vector3 top, Vector3 bottom, float w0, float w1, Color c)
            {
                var axis = (bottom - top).normalized;
                foreach (var side in new[] { Vector3.right, Vector3.forward })
                {
                    var s = Vector3.Cross(axis, side).normalized;
                    if (s.sqrMagnitude < 0.01f) s = side;
                    var ct = new Color(c.r, c.g, c.b, c.a);
                    var cb = new Color(c.r, c.g, c.b, 0f);
                    // two halves so the beam fades out toward its edges
                    mb.QuadC(top, top + s * w0, bottom + s * w1, bottom, ct, Color.clear, Color.clear, cb);
                    mb.QuadC(top, top - s * w0, bottom - s * w1, bottom, ct, Color.clear, Color.clear, cb);
                }
            }
            var warm = new Color(1f, 0.8f, 0.55f, 0.075f);
            var cold = new Color(0.55f, 0.7f, 1f, 0.06f);
            Beam(new Vector3(-1.2f, 3.2f, 4.6f), new Vector3(-0.6f, 0f, 3.2f), 0.12f, 0.45f, cold);
            Beam(new Vector3(1.4f, 3.2f, 2.6f), new Vector3(0.7f, 0f, 1.6f), 0.1f, 0.4f, warm);
            Beam(new Vector3(-0.4f, 3.2f, 1.2f), new Vector3(-0.1f, 0f, 0.1f), 0.08f, 0.35f, warm);
            Beam(new Vector3(0.6f, 3.2f, 5.6f), new Vector3(0.1f, 0f, 4.4f), 0.1f, 0.4f, cold);
            var go = new GameObject("light shafts");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh("shafts");
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = glow;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>High: HDR + bloom/grade, soft shadows, more lights and particles. Low: plain render for weak phones.</summary>
        public void ApplyQuality()
        {
            bool hi = Fx.High;
            QualitySettings.shadows = hi ? ShadowQuality.All : ShadowQuality.HardOnly;
            QualitySettings.shadowResolution = hi ? ShadowResolution.High : ShadowResolution.Low;
            QualitySettings.shadowDistance = 14f;
            QualitySettings.shadowCascades = 1;
            QualitySettings.pixelLightCount = hi ? 6 : 2;
            QualitySettings.antiAliasing = hi ? 4 : 0;
            QualitySettings.skinWeights = hi ? SkinWeights.FourBones : SkinWeights.TwoBones;
            QualitySettings.realtimeReflectionProbes = hi;
            if (cam != null)
            {
                cam.allowHDR = hi;
                cam.allowMSAA = hi;
                if (post != null) post.enabled = hi;
            }
            if (moon != null) moon.shadows = hi ? LightShadows.Soft : LightShadows.Hard;
        }

        /// <summary>Rebuilds the board's 3D pieces (after a graphics or tile-style change).</summary>
        public void RebuildEnvironment()
        {
            if (envRoot != null) Destroy(envRoot.gameObject);
            envRoot = new GameObject("Env").transform;
            BuildEnvironment();
        }
        Transform boardRoot, envRoot, fxRoot;
        readonly Dictionary<Vector2Int, GameObject> tiles = new Dictionary<Vector2Int, GameObject>();
        readonly Dictionary<Vector2Int, List<Actor>> monsters = new Dictionary<Vector2Int, List<Actor>>();
        readonly Dictionary<Vector2Int, string> tileKey = new Dictionary<Vector2Int, string>();
        public Actor hero;
        Light heroLight;
        MeshRenderer slotsR, routeR, combosR, pulseR;
        MeshFilter slotsF, routeF, combosF, pulseF;
        public readonly Dictionary<string, Texture2D> cardArt = new Dictionary<string, Texture2D>();
        RenderTexture artRT;

        /// <summary>Renders the art camera once and keeps the picture as a plain texture (no live render target per card).</summary>
        Texture2D BakeArt(Camera ac, string id)
        {
            if (artRT == null) { artRT = new RenderTexture(320, 320, 16, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "card art" }; artRT.Create(); }
            ac.targetTexture = artRT;
            ac.Render();
            ac.targetTexture = null;
            var prev = RenderTexture.active;
            RenderTexture.active = artRT;
            var t = new Texture2D(artRT.width, artRT.height, TextureFormat.RGB24, false) { name = "card " + id, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            t.ReadPixels(new Rect(0, 0, artRT.width, artRT.height), 0, 0, false);
            t.Apply(false, true);          // upload and drop the CPU copy
            RenderTexture.active = prev;
            return t;
        }
        readonly Dictionary<string, Mesh> monsterMeshes = new Dictionary<string, Mesh>();
        float fitW, fitH, fitTop, fitBottom;
        public float shake;
        Vector3 camBase;

        public static Vector3 Cell(Vector2Int p) => new Vector3(p.x - 1, 0f, p.y);

        public void Init()
        {
            var litShader = Shader.Find("DungeonDraft/Lit") ?? Resources.Load<Shader>("Lit");
            var glowShader = Shader.Find("DungeonDraft/Glow") ?? Resources.Load<Shader>("Glow");
            lit = new Material(litShader) { enableInstancing = false };
            glow = new Material(glowShader);

            Kit.Init();

            cam = Camera.main;
            if (cam == null) { var cg = new GameObject("Main Camera") { tag = "MainCamera" }; cam = cg.AddComponent<Camera>(); cg.AddComponent<AudioListener>(); }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Pal.H("0B0910");
            cam.fieldOfView = 32f;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 40f;
            cam.cullingMask = ~((1 << 30) | (1 << PortraitLayer));
            post = cam.GetComponent<PostFX>() ?? cam.gameObject.AddComponent<PostFX>();
            ApplyQuality();

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Pal.H("3E3860");
            RenderSettings.ambientEquatorColor = Pal.H("2C2640");
            RenderSettings.ambientGroundColor = Pal.H("141018");
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Pal.H("0B0910");
            RenderSettings.fogStartDistance = 7f;
            RenderSettings.fogEndDistance = 16f;

            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) Destroy(l.gameObject);
            moon = new GameObject("Moon").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = Pal.H("9FA8E8");
            moon.intensity = 0.85f;
            moon.shadows = Fx.High ? LightShadows.Soft : LightShadows.Hard;
            moon.shadowStrength = 0.75f;
            moon.transform.rotation = Quaternion.Euler(58f, -35f, 0f);
            moon.cullingMask = ~(1 << 30);

            envRoot = new GameObject("Env").transform;
            boardRoot = new GameObject("Board").transform;
            fxRoot = new GameObject("Fx").transform;
            BuildEnvironment();

            slotsR = FxObj("slots", out slotsF);
            routeR = FxObj("route", out routeF);
            combosR = FxObj("combos", out combosF);
            pulseR = FxObj("pulse", out pulseF);
        }

        MeshRenderer FxObj(string name, out MeshFilter mf)
        {
            var go = new GameObject(name);
            go.transform.SetParent(fxRoot, false);
            mf = go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = new Material(glow);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        // ---------------------------------------------------------------- act themes
        public int Act { get; private set; } = 1;

        /// <summary>Switches the dungeon's look to an act: Crypt (purple dark), Sewers (green, wet), Ice Caves (blue, frosty).</summary>
        public void SetAct(int act)
        {
            act = Mathf.Clamp(act, 1, 3);
            RoomKit.Act = act;
            bool changed = act != Act;
            Act = act;
            switch (act)
            {
                case 2:
                    RenderSettings.ambientSkyColor = Pal.H("2E4A3E"); RenderSettings.ambientEquatorColor = Pal.H("203428"); RenderSettings.ambientGroundColor = Pal.H("0E1610");
                    RenderSettings.fogColor = Pal.H("08100C"); if (moon != null) moon.color = Pal.H("9FE0B8");
                    if (cam != null) cam.backgroundColor = Pal.H("08100C");
                    break;
                case 3:
                    RenderSettings.ambientSkyColor = Pal.H("5A7090"); RenderSettings.ambientEquatorColor = Pal.H("3A4A66"); RenderSettings.ambientGroundColor = Pal.H("1A2230");
                    RenderSettings.fogColor = Pal.H("101824"); if (moon != null) moon.color = Pal.H("C8E0FF");
                    if (cam != null) cam.backgroundColor = Pal.H("101824");
                    break;
                default:
                    RenderSettings.ambientSkyColor = Pal.H("3E3860"); RenderSettings.ambientEquatorColor = Pal.H("2C2640"); RenderSettings.ambientGroundColor = Pal.H("141018");
                    RenderSettings.fogColor = Pal.H("0B0910"); if (moon != null) moon.color = Pal.H("9FA8E8");
                    if (cam != null) cam.backgroundColor = Pal.H("0B0910");
                    break;
            }
            if (changed && envRoot != null) RebuildEnvironment();
        }

        void BuildEnvironment()
        {
            var mb = new MB();
            var rnd = new System.Random(3);
            // dark flagstone floor around the board
            mb.Mat(0.1f, 0f, 1f);
            for (int x = -7; x <= 7; x++)
                for (int z = -6; z <= 12; z++)
                {
                    if (x >= -1 && x <= 1 && z >= 0 && z <= 4) continue;
                    float k = 0.5f + (float)rnd.NextDouble() * 0.25f;
                    mb.Slab(new Vector3(x, -0.13f - (float)rnd.NextDouble() * 0.03f, z), new Vector3(0.96f, 0.1f, 0.96f), Pal.Mul(Art.Stone, k), Art.StoneDark);
                }
            // pillars and rubble
            var pillars = new[] { new Vector3(-2.4f, 0, 0.2f), new Vector3(2.4f, 0, 0.2f), new Vector3(-2.4f, 0, 2.6f), new Vector3(2.4f, 0, 2.6f), new Vector3(-2.4f, 0, 5f), new Vector3(2.4f, 0, 5f) };
            var kk = Kit.Ready ? new Kit.RoomMesh() : null;
            foreach (var p in pillars)
            {
                if (kk != null)
                {
                    kk.Add("pillar", p + Vector3.down * 0.1f, 0f, new Vector3(1.2f, 2.6f, 1.2f), true);
                    // a torch on the side that faces the board
                    float side = p.x < 0 ? 1f : -1f;
                    var tp = p + new Vector3(side * 0.24f, 0.75f, 0f);
                    kk.Add("torch_mounted", tp, side > 0 ? 90f : -90f, Vector3.one * 0.7f);
                    kk.Fx(tp + new Vector3(side * 0.1f, 0.2f, 0f), "torch");
                    if (Fx.High || p.z > 1f) kk.Light(tp + new Vector3(side * 0.25f, 0.25f, 0f), Pal.H("FFA050"), 2.6f, 0.9f);
                }
                else
                {
                    mb.Cyl(p + Vector3.down * 0.15f, 0.22f, 2.6f, 10, Art.Stone);
                    mb.Slab(p + Vector3.up * 0.0f, new Vector3(0.55f, 0.18f, 0.55f), Art.StoneLight, Art.StoneDark);
                }
            }
            if (kk != null)
            {
                var rnd2 = new System.Random(11);
                foreach (var p in new[] { new Vector3(-2.0f, 0, -0.6f), new Vector3(1.9f, 0, 1.4f), new Vector3(-2.1f, 0, 3.8f), new Vector3(2.05f, 0, 4.5f) })
                    kk.Add(rnd2.Next(2) == 0 ? "barrel_large" : "crates_stacked", p, rnd2.Next(360), Vector3.one * 0.5f);
                kk.Add("rubble_half", new Vector3(-1.95f, 0, 1.6f), 30f, Vector3.one * 0.25f);
                kk.Add("rubble_half", new Vector3(2.0f, 0, -0.2f), 200f, Vector3.one * 0.25f);
                var kg = new GameObject("kit env");
                kg.transform.SetParent(envRoot, false);
                kg.AddComponent<MeshFilter>().sharedMesh = kk.Build();
                var kr = kg.AddComponent<MeshRenderer>();
                var envTint = Act == 2 ? Pal.H("5E7466") : Act == 3 ? Pal.H("8496B4") : Pal.H("6E6878");
                kr.sharedMaterials = new[] { Kit.Stone(Kit.DungeonTex + "#env", envTint, Act == 3 ? 0.5f : 0.2f), Kit.Mat(Kit.DungeonTex, new Color(0.85f, 0.82f, 0.8f)) };
                kr.shadowCastingMode = ShadowCastingMode.On;
                foreach (var l in kk.lights) AddLight(kg.transform, l.pos, l.col, l.range, l.intensity, l.flicker);
                foreach (var f in kk.fx) Fx.Attach(kg.transform, f.pos, f.kind);
                Fx.Dust(envRoot);
                Bat.Spawn(envRoot, lit, Act == 3 ? 0 : Fx.High ? 5 : 2);
                if (Act == 3) Fx.Snow(envRoot);
                if (Act == 2) Fx.Drips(envRoot);
                if (Fx.High)
                {
                    LightShafts(envRoot);
                    Fx.Mist(envRoot);
                    var probeGo = new GameObject("reflections");
                    probeGo.transform.SetParent(envRoot, false);
                    probeGo.transform.localPosition = new Vector3(0, 0.6f, 2f);
                    probe = probeGo.AddComponent<ReflectionProbe>();
                    probe.mode = ReflectionProbeMode.Realtime;
                    probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                    probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
                    probe.resolution = 64;
                    probe.size = new Vector3(5f, 2.5f, 7f);
                    probe.boxProjection = true;
                    probe.cullingMask = ~(1 << 30);
                    probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
                    probe.backgroundColor = Pal.H("0B0910");
                    probe.intensity = 0.9f;
                    probeDirty = 0.5f;
                }
            }
            for (int i = 0; i < 40; i++)
            {
                float x = ((float)rnd.NextDouble() - 0.5f) * 12f, z = -3f + (float)rnd.NextDouble() * 13f;
                if (Mathf.Abs(x) < 1.7f && z > -0.7f && z < 4.7f) continue;
                float s = 0.06f + (float)rnd.NextDouble() * 0.12f;
                mb.Slab(new Vector3(x, -0.08f + s * 0.5f, z), new Vector3(s, s, s * 1.3f), Pal.Mul(Art.Stone, 0.7f), Art.StoneDark);
            }
            mb.Mat(0.1f);
            // the board's own dark bed
            mb.Slab(new Vector3(0, -0.12f, 2f), new Vector3(3.1f, 0.1f, 5.1f), Pal.H("15121A"), Art.StoneDark);
            var go = new GameObject("floor");
            go.transform.SetParent(envRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh("env");
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = lit;
            r.shadowCastingMode = ShadowCastingMode.On;

            // two braziers at the far end for warm light
            foreach (float x in new[] { -2.1f, 2.1f })
            {
                var b = new MB();
                b.Mat(0.4f, 0.7f);
                b.Cyl(Vector3.zero, 0.12f, 0.5f, 8, Art.Iron, 0.18f);
                b.Mat(0.1f);
                b.Cone(Vector3.up * 0.5f, 0.15f, 0.3f, 7, Pal.Glow("FF8A2A", 0.9f));
                var bg = new GameObject("brazier");
                bg.transform.SetParent(envRoot, false);
                bg.transform.localPosition = new Vector3(x, -0.08f, 4.2f);
                bg.AddComponent<MeshFilter>().sharedMesh = b.ToMesh();
                bg.AddComponent<MeshRenderer>().sharedMaterial = lit;
                AddLight(bg.transform, new Vector3(0, 0.75f, 0), Pal.H("FF9A4A"), 3.2f, 1.1f, true);
                Fx.Attach(bg.transform, new Vector3(0, 0.52f, 0), "fire");
            }
        }

        public static Light AddLight(Transform parent, Vector3 local, Color c, float range, float intensity, bool flicker)
        {
            var go = new GameObject("light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            l.cullingMask = ~(1 << 30);
            if (flicker) go.AddComponent<Flicker>().baseIntensity = intensity;
            return l;
        }

        // ---------------------------------------------------------------- camera
        /// <summary>Frames the board between the given screen fractions (from the bottom).</summary>
        public void Fit(float bottom, float top)
        {
            if (Mathf.Approximately(fitW, Screen.width) && Mathf.Approximately(fitH, Screen.height) && Mathf.Approximately(fitTop, top) && Mathf.Approximately(fitBottom, bottom)) return;
            fitW = Screen.width; fitH = Screen.height; fitTop = top; fitBottom = bottom;
            var keepPos = cam.transform.position; var keepRot = cam.transform.rotation; float keepFov = cam.fieldOfView;
            cam.fieldOfView = 32f;
            var rot = Quaternion.Euler(56f, 0f, 0f);
            cam.transform.rotation = rot;
            Vector3 target = new Vector3(0, 0, 2f);
            float dist = 9f;
            Vector3 shift = Vector3.zero;
            var corners = new List<Vector3>();
            foreach (float x in new[] { -1.55f, 1.55f })
                foreach (float z in new[] { -0.55f, 4.55f })
                    foreach (float y in new[] { 0f, 0.55f })
                        corners.Add(new Vector3(x, y, z));
            for (int it = 0; it < 40; it++)
            {
                cam.transform.position = target - rot * Vector3.forward * dist + shift;
                float minx = 9, maxx = -9, miny = 9, maxy = -9;
                foreach (var c in corners)
                {
                    var v = cam.WorldToViewportPoint(c);
                    minx = Mathf.Min(minx, v.x); maxx = Mathf.Max(maxx, v.x);
                    miny = Mathf.Min(miny, v.y); maxy = Mathf.Max(maxy, v.y);
                }
                float sx = (maxx - minx) / 0.94f, sy = (maxy - miny) / (top - bottom);
                float s = Mathf.Max(sx, sy);
                dist *= Mathf.Lerp(1f, s, 0.7f);
                float frustumH = 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                float dy = (miny + maxy) * 0.5f - (top + bottom) * 0.5f;
                shift += rot * Vector3.up * dy * frustumH * 0.8f;
            }
            camBase = cam.transform.position;
            camBaseRot = rot;
            if (camMode != CamMode.Board || blend < 1f) { cam.transform.position = keepPos; cam.transform.rotation = keepRot; cam.fieldOfView = keepFov; }
            if (camMode == CamMode.Board && blend >= 1f) { camPos = camBase; camRot = rot; }
        }

        // ---------------------------------------------------------------- cinematic camera (walk phase)
        public enum CamMode { Board, Follow, Fight, Intro }
        Actor introTarget;
        float fightTall;
        float introT;

        /// <summary>Boss intro: a slow swoop up to the boss's face before the fight view.</summary>
        public void BossIntro(Actor boss, float seconds)
        {
            if (camMode == CamMode.Board || boss == null) return;
            introTarget = boss;
            introT = seconds;
            camMode = CamMode.Intro;
        }
        public CamMode camMode = CamMode.Board;
        /// <summary>The camera is still gliding (keep the frame rate up until it settles).</summary>
        public bool Moving => (followBlend > 0.001f && followBlend < 0.999f) || camVel.sqrMagnitude > 0.0004f;
        public bool cinematic = true;      // menu setting: follow cam during the walk, or keep the board view
        Quaternion camBaseRot = Quaternion.Euler(56f, 0, 0);
        Vector3 camPos, camVel;
        Quaternion camRot = Quaternion.Euler(56f, 0, 0);
        float camFov = 32f, blend = 1f;
        float headingYaw;                  // smoothed travel direction of the hero
        Vector3 lastHeroPos;
        Vector3 fightMid, fightAxis;
        float fightSide = 1f, fightBoss;
        float punch;                       // short zoom-in on a big hit or a kill
        float followBlend;
        public float slowmo = 1f;          // 1 = normal speed; dips on killing blows
        float slowT;

        /// <summary>Start following the hero for the walk (no-op when the player prefers the board view).</summary>
        public void BeginFollow()
        {
            if (!cinematic || hero == null) return;
            camMode = CamMode.Follow;
            headingYaw = 0f;
            lastHeroPos = hero.transform.position;
            blend = 0f;
        }

        /// <summary>Swing to a side-on view of the fight between the hero and these foes.</summary>
        /// <summary>Co-op: the whole party (null or one hero when playing alone).</summary>
        public List<Actor> fightParty;
        bool partyView;

        public void FightFocus(List<Actor> foes, bool boss)
        {
            if (camMode == CamMode.Board || hero == null) return;
            Vector3 c = Vector3.zero; int n = 0;
            foreach (var f in foes) if (f != null) { c += f.transform.position; n++; }
            if (n == 0) return;
            c /= n;
            fightTall = 0f;
            foreach (var f in foes) if (f != null && f.rig != null) fightTall = Mathf.Max(fightTall, f.rig.height * f.baseScale);
            var h = hero.transform.position;
            partyView = false;
            if (fightParty != null && fightParty.Count > 1)
            {
                // the middle of the living party, so the shot frames all of them
                Vector3 ps = Vector3.zero; int pn = 0;
                foreach (var a in fightParty) if (a != null && a.gameObject.activeSelf && !a.Dead) { ps += a.transform.position; pn++; }
                if (pn > 1) { h = ps / pn; partyView = true; }
            }
            fightMid = (h + c) * 0.5f;
            fightAxis = c - h; fightAxis.y = 0;
            if (fightAxis.sqrMagnitude < 0.0001f) fightAxis = Vector3.forward;
            fightAxis.Normalize();
            // stay on whichever side the camera is already on, preferring the side facing the player (south)
            var side = Vector3.Cross(Vector3.up, fightAxis);
            fightSide = Vector3.Dot(side, cam.transform.position - fightMid) >= 0f ? 1f : -1f;
            if (Mathf.Abs(fightAxis.x) > 0.7f) fightSide = Vector3.Dot(side, Vector3.back) >= 0f ? 1f : -1f;
            fightBoss = boss ? 1f : 0f;
            camMode = CamMode.Fight;
        }

        public void EndFight() { if (camMode == CamMode.Fight) camMode = CamMode.Follow; }

        /// <summary>Back to the whole-board view (end of the walk, skip, or menu).</summary>
        public void ToBoard()
        {
            if (camMode == CamMode.Board) return;
            camMode = CamMode.Board;
            punch = 0f;
            slowmo = 1f; slowT = 0f;
        }

        /// <summary>A beat of emphasis: zoom in a little and (optionally) slow time for a moment.</summary>
        public void Punch(float amount, float slow)
        {
            if (camMode == CamMode.Board) { shake = Mathf.Max(shake, amount * 0.6f); return; }
            punch = Mathf.Max(punch, amount);
            if (slow > 0f) { slowT = slow; slowmo = 0.3f; }
        }

        void UpdateCamera(float dt)
        {
            if (cam == null || camBase == Vector3.zero) return;
            if (slowT > 0f) { slowT -= dt; if (slowT <= 0f) slowmo = 1f; }
            else slowmo = Mathf.MoveTowards(slowmo, 1f, dt * 3f);
            punch = Mathf.MoveTowards(punch, 0f, dt * 1.6f);

            Vector3 wantPos; Quaternion wantRot; float wantFov;
            if (camMode == CamMode.Board || hero == null || !hero.gameObject.activeInHierarchy)
            {
                wantPos = camBase; wantRot = camBaseRot; wantFov = 32f;
            }
            else
            {
                var h = hero.transform.position;
                if (fightParty != null && fightParty.Count > 1)
                {
                    // co-op: follow the middle of the living party, so everyone stays in the shot
                    Vector3 ps = Vector3.zero; int pn = 0;
                    foreach (var a in fightParty) if (a != null && a.gameObject.activeSelf && !a.Dead) { ps += a.transform.position; pn++; }
                    if (pn > 1) h = ps / pn;
                }
                var mv = h - lastHeroPos; mv.y = 0;
                lastHeroPos = h;
                if (mv.sqrMagnitude > 0.000004f)
                {
                    float y = Mathf.Atan2(mv.x, mv.z) * Mathf.Rad2Deg;
                    // never look back at the player: keep the chase within 70 deg of "up the board"
                    y = Mathf.Clamp(Mathf.DeltaAngle(0f, y), -70f, 70f);
                    headingYaw = Mathf.LerpAngle(headingYaw, y, 1f - Mathf.Exp(-dt * 1.6f));
                }
                if (camMode == CamMode.Intro)
                {
                    introT -= dt;
                    if (introT <= 0f || introTarget == null) camMode = CamMode.Fight;
                }
                if (camMode == CamMode.Intro && introTarget != null)
                {
                    var bp = introTarget.transform.position;
                    float hgt = introTarget.rig != null ? introTarget.rig.height : 0.6f;
                    var face = introTarget.transform.rotation * Vector3.forward; face.y = 0;
                    if (face.sqrMagnitude < 0.01f) face = Vector3.back;
                    face.Normalize();
                    float ik = Mathf.Clamp01(1f - introT / 2f);       // eases in over the intro
                    var sideI = Vector3.Cross(Vector3.up, face);        // off to one side so the hero doesn't block the boss
                    wantPos = bp + face * (1.3f + hgt * 1.4f - ik * 0.3f) + sideI * (0.9f + hgt * 0.6f) + Vector3.up * (hgt * 1.25f + 0.3f);
                    wantRot = Quaternion.LookRotation(bp + Vector3.up * hgt * 0.6f - wantPos);
                    wantFov = 40f - ik * 4f;
                }
                else if (camMode == CamMode.Fight)
                {
                    var side = Vector3.Cross(Vector3.up, fightAxis) * fightSide;
                    float tall = Mathf.Max(0f, fightTall - 0.55f);   // big foes (act bosses) pull the camera back and up
                    float d = 2.2f + fightBoss * 0.6f + tall * 1.1f - punch * 0.5f;
                    // high three-quarter view: from the side and behind the hero, looking down so nobody blocks the shot
                    // (big bosses: climb higher rather than back away, so room walls never get between camera and fight)
                    wantPos = fightMid + (side * 0.8f - fightAxis * 0.6f).normalized * d + Vector3.up * (1.9f + fightBoss * 0.4f + tall * 3.0f);
                    var look = fightMid + Vector3.up * (0.2f + fightBoss * 0.12f + tall * 0.35f);
                    if (partyView && tall <= 0.05f)
                    {
                        // party fights: from behind the heroes, so their row spreads across the screen instead of hiding each other
                        float pd = d + 0.35f;
                        wantPos = fightMid - fightAxis * pd * 0.85f + side * pd * 0.3f + Vector3.up * (2.0f + fightBoss * 0.4f);
                        look = fightMid + Vector3.up * 0.2f;
                    }
                    if (tall > 0.05f)
                    {
                        // giant foes: a steep view from the south, high above the room walls, so nothing can block it
                        wantPos = fightMid + Vector3.back * (1.1f + tall * 1.4f - punch * 0.3f) + Vector3.up * (2.6f + tall * 2.4f - punch * 0.4f);
                        look = fightMid + Vector3.up * (0.25f + tall * 0.3f);
                    }
                    wantRot = Quaternion.LookRotation(look - wantPos);
                    wantFov = 42f - punch * 7f;
                }
                else
                {
                    var fwd = Quaternion.Euler(0, headingYaw, 0) * Vector3.forward;
                    wantPos = h - fwd * (2.5f - punch * 0.5f) + Vector3.up * 2.2f;
                    var look = h + fwd * 0.9f + Vector3.up * 0.05f;
                    wantRot = Quaternion.LookRotation(look - wantPos);
                    wantFov = 42f - punch * 6f;
                }
            }
            blend = Mathf.Min(1f, blend + dt * 0.9f);
            float k = 1f - Mathf.Exp(-dt * (camMode == CamMode.Board ? 3.2f : 4.5f));
            if (camPos == Vector3.zero) { camPos = wantPos; camRot = wantRot; }
            camPos = Vector3.SmoothDamp(camPos, wantPos, ref camVel, camMode == CamMode.Board ? 0.45f : 0.28f, 40f, dt);
            camRot = Quaternion.Slerp(camRot, wantRot, k);
            camFov = Mathf.Lerp(camFov, wantFov, k);
            // once the camera has settled back on the board, lock it exactly (taps map to cells precisely)
            if (camMode == CamMode.Board && (camPos - camBase).sqrMagnitude < 0.00001f && Quaternion.Angle(camRot, camBaseRot) < 0.05f) { camPos = camBase; camRot = camBaseRot; camFov = 32f; }
            // atmosphere follows the camera: thicker fog and depth of field when close to the hero
            followBlend = Mathf.MoveTowards(followBlend, camMode == CamMode.Board ? 0f : 1f, dt * 1.2f);
            RenderSettings.fogStartDistance = Mathf.Lerp(7f, 1.3f, followBlend);
            RenderSettings.fogEndDistance = Mathf.Lerp(16f, 6.5f, followBlend);
            if (post != null)
            {
                post.dof = Fx.High ? followBlend * (camMode == CamMode.Fight ? 0.8f : 1f) : 0f;
                var subject = camMode == CamMode.Fight ? fightMid + Vector3.up * 0.2f : (hero != null ? hero.transform.position + Vector3.up * 0.25f : camPos);
                post.focus = Vector3.Distance(camPos, subject);
            }
            bool overlays = followBlend < 0.5f;
            if (combosR != null) combosR.enabled = overlays;
            if (routeR != null) routeR.enabled = overlays;
            TickGhost(Time.deltaTime, overlays && routeF != null && routeF.sharedMesh != null);
            cam.fieldOfView = camFov;
            cam.nearClipPlane = camMode == CamMode.Board ? 0.2f : 0.05f;
            cam.transform.rotation = camRot;
            cam.transform.position = camPos;
        }

        public bool CameraSettled => camMode == CamMode.Board && camPos == camBase;

        void LateUpdate()
        {
            UpdateCamera(Mathf.Min(Time.deltaTime, 0.1f));
            UpdatePortrait();
            UpdateGallery();
            if (shake > 0f)
            {
                shake = Mathf.Max(0f, shake - Time.deltaTime * 2.5f);
                cam.transform.position += Random.insideUnitSphere * shake * (camMode == CamMode.Board ? 0.05f : 0.018f);
            }
            if (probeDirty > 0f) { probeDirty -= Time.deltaTime; if (probeDirty <= 0f && probe != null) probe.RenderProbe(); }
            float t = Time.time;
            if (slotsR != null) slotsR.sharedMaterial.color = new Color(1, 1, 1, 0.75f + 0.25f * Mathf.Sin(t * 4f));
            if (combosR != null) combosR.sharedMaterial.color = new Color(1, 1, 1, 0.65f + 0.35f * Mathf.Sin(t * 3f));
            if (routeR != null) routeR.sharedMaterial.color = new Color(1, 1, 1, 0.8f + 0.2f * Mathf.Sin(t * 5f));
        }

        // ---------------------------------------------------------------- board
        static readonly Vector2Int[] Dirs = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

        /// <summary>Rebuilds the tiles that changed. Monster actors are (re)spawned for monster rooms.</summary>
        public void SyncBoard(Board b, bool showMonsters = true)
        {
            RefreshReflections();
            var want = new Dictionary<Vector2Int, string>();
            for (int x = 0; x < GameInfo.GridW; x++)
                for (int y = 0; y < GameInfo.GridH; y++)
                {
                    var p = new Vector2Int(x, y);
                    if (!b.Node(p)) continue;
                    string id = p == GameInfo.Entrance ? "entrance" : p == GameInfo.Exit ? (b.boss ?? "exit") : b.At(p);
                    var closed = new bool[4];
                    for (int i = 0; i < 4; i++)
                    {
                        var q = p + Dirs[i];
                        closed[i] = !b.Node(q);
                    }
                    if (p == GameInfo.Entrance) closed[2] = true;
                    if (p == GameInfo.Exit) closed[0] = true;
                    want[p] = id + "|" + string.Join("", System.Array.ConvertAll(closed, c => c ? "1" : "0"));
                }
            // remove stale
            var oldRoom = new Dictionary<Vector2Int, string>();
            foreach (var kv in tileKey) oldRoom[kv.Key] = kv.Value.Split('|')[0];
            var drop = new List<Vector2Int>();
            foreach (var kv in tileKey) if (!want.TryGetValue(kv.Key, out var w) || w != kv.Value) drop.Add(kv.Key);
            foreach (var p in drop)
            {
                bool roomChanged = !want.ContainsKey(p) || want[p].Split('|')[0] != tileKey[p].Split('|')[0];
                Destroy(tiles[p]);
                tiles.Remove(p);
                tileKey.Remove(p);
                if (roomChanged) ClearMonsters(p);
            }
            foreach (var kv in want)
            {
                if (tileKey.ContainsKey(kv.Key)) continue;
                var parts = kv.Value.Split('|');
                var closed = new bool[4];
                for (int i = 0; i < 4; i++) closed[i] = parts[1][i] == '1';
                bool fresh = !oldRoom.TryGetValue(kv.Key, out var was) || was != parts[0];
                tiles[kv.Key] = BuildTile(kv.Key, parts[0], closed, fresh);
                tileKey[kv.Key] = kv.Value;
                if (showMonsters && !monsters.ContainsKey(kv.Key)) SpawnRoomMonsters(kv.Key, parts[0]);
            }
        }

        GameObject BuildTile(Vector2Int p, string id, bool[] closed, bool fresh)
        {
            if (Kit.Ready)
            {
                var room = RoomKit.Build(id, closed, p.x * 31 + p.y * 7 + id.Length, p.y == GameInfo.GridH - 1, Art.TileStyle, lit);
                room.transform.SetParent(boardRoot, false);
                room.transform.localPosition = Cell(p);
                if (fresh) room.AddComponent<TileDrop>();
                return room;
            }
            var mb = new MB();
            Color tint = Db.Cards.TryGetValue(id, out var cd) ? Db.TypeColor(cd.type) : Pal.H("5A6A9A");
            Art.Tile(mb, closed, tint, p.x * 31 + p.y * 7);
            Art.Room(mb, id, p.x * 13 + p.y * 5 + id.Length);
            var go = new GameObject("tile " + id);
            go.transform.SetParent(boardRoot, false);
            go.transform.localPosition = Cell(p);
            go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh(id);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = lit;
            r.shadowCastingMode = ShadowCastingMode.On;
            if (fresh) go.AddComponent<TileDrop>();
            switch (id)
            {
                case "campfire": AddLight(go.transform, new Vector3(0, 0.3f, 0), Pal.H("FF9A3A"), 2.2f, 1.6f, true); break;
                case "blacksmith": AddLight(go.transform, new Vector3(-0.2f, 0.35f, 0.3f), Pal.H("FF7A2A"), 1.8f, 1.3f, true); break;
                case "entrance": AddLight(go.transform, new Vector3(0, 0.45f, -0.25f), Pal.H("FFB060"), 2.0f, 1.0f, true); break;
                case "exit": AddLight(go.transform, new Vector3(0, 0.4f, 0.2f), Pal.H("8FE3FF"), 1.8f, 1.2f, false); break;
                case "boss_warden": AddLight(go.transform, new Vector3(0, 0.5f, 0.1f), Pal.H("FF7A3A"), 2.2f, 1.4f, true); break;
                case "boss_lich": AddLight(go.transform, new Vector3(0, 0.5f, 0.1f), Pal.H("B06AFF"), 2.2f, 1.6f, true); break;
                case "fountain": AddLight(go.transform, new Vector3(0, 0.35f, 0), Pal.H("4AB8FF"), 1.4f, 0.9f, false); break;
                case "shrine": AddLight(go.transform, new Vector3(0, 0.45f, 0.12f), Pal.H("7FD0FF"), 1.4f, 0.9f, false); break;
                case "gem_vein": AddLight(go.transform, new Vector3(0, 0.3f, 0), Pal.H("7FE0FF"), 1.3f, 0.8f, false); break;
                case "gas_vent": AddLight(go.transform, new Vector3(0, 0.25f, 0), Pal.H("7CFF4A"), 1.2f, 0.8f, false); break;
                case "relic_altar": AddLight(go.transform, new Vector3(0, 0.45f, 0.1f), Pal.H("FFD86A"), 1.3f, 0.9f, false); break;
            }
            return go;
        }

        public Mesh MonsterMesh(int art, Color skin)
        {
            string key = art + ":" + ColorUtility.ToHtmlStringRGB(skin);
            if (monsterMeshes.TryGetValue(key, out var m)) return m;
            var mb = new MB();
            Art.Monster(mb, art, skin);
            m = mb.ToMesh("monster" + art);
            monsterMeshes[key] = m;
            return m;
        }

        static Vector3[] Spots(int n)
        {
            if (n <= 1) return new[] { new Vector3(0, 0.02f, 0.1f) };
            if (n == 2) return new[] { new Vector3(-0.15f, 0.02f, 0.1f), new Vector3(0.15f, 0.02f, 0.1f) };
            return new[] { new Vector3(-0.18f, 0.02f, 0.05f), new Vector3(0.18f, 0.02f, 0.05f), new Vector3(0f, 0.02f, 0.22f) };
        }

        void SpawnRoomMonsters(Vector2Int p, string id)
        {
            if (!Db.Cards.TryGetValue(id, out var c) || c.mon == null) return;
            var list = new List<Actor>();
            var spots = Spots(c.mon.count);
            var elite = !c.boss && !c.mon.mimic ? Elites.Roll(CurrentRun, p) : null;
            for (int i = 0; i < c.mon.count; i++)
            {
                int art = c.mon.art;
                if (i == 0 && elite != null && Elites.EvolvedArt(art) >= 0) art = Elites.EvolvedArt(art);
                var a = MakeMonster(art, c.mon.skin, Cell(p) + spots[i], c.boss);
                if (i == 0 && elite != null) EliteLook(a, art != c.mon.art);
                if (a.rig != null && !c.boss) a.StartWander();
                if (c.mon.mimic) a.gameObject.SetActive(false); // the mimic hides as a chest in the room art until it springs
                list.Add(a);
            }
            monsters[p] = list;
        }

        public List<Actor> MonstersAt(Vector2Int p) => monsters.TryGetValue(p, out var l) ? l : null;

        public void ClearMonsters(Vector2Int p)
        {
            if (!monsters.TryGetValue(p, out var l)) return;
            foreach (var a in l) if (a != null) Destroy(a.gameObject);
            monsters.Remove(p);
        }

        public void ClearBoard()
        {
            foreach (var kv in tiles) Destroy(kv.Value);
            tiles.Clear();
            tileKey.Clear();
            foreach (var p in new List<Vector2Int>(monsters.Keys)) ClearMonsters(p);
            SetSlots(null);
            SetRoute(null);
            SetCombos(null);
        }

        /// <summary>Spawns the monsters of a fight (used when a fight's list differs from the room's idle figures).</summary>
        public Actor SpawnFoe(Vector2Int p, int art, Color skin, Vector3 offset)
        {
            var a = MakeMonster(art == 2 && Kit.Ready ? 10 : art, skin, Cell(p) + offset, art == 8 || art == 9 || (art >= 24 && art <= 28 && art != 27));
            a.Spawn();
            if (!monsters.TryGetValue(p, out var l)) { l = new List<Actor>(); monsters[p] = l; }
            l.Add(a);
            return a;
        }

        // ---------------------------------------------------------------- room animations
        /// <summary>Plays a room's moving part: the chest lid opens, spikes shoot up, bridge planks fall, gas puffs.</summary>
        public void RoomAnim(Vector2Int cell, string kind, Vector3 at)
        {
            tiles.TryGetValue(cell, out var room);
            switch (kind)
            {
                case "chest":
                {
                    if (room == null) return;
                    var c = room.transform.Find("live_chest");
                    if (c == null) return;
                    Transform lid = null;
                    foreach (var t in c.GetComponentsInChildren<Transform>(true)) if (t.name.Contains("lid")) lid = t;
                    if (lid != null && lid.GetComponent<Opener>() == null) lid.gameObject.AddComponent<Opener>();
                    Fx.Burst(c.position + Vector3.up * 0.1f, "coins");
                    break;
                }
                case "spikes":
                {
                    var g = new GameObject("spikes");
                    g.transform.SetParent(boardRoot, false);
                    g.transform.position = at;
                    var mb = new MB();
                    var rnd = new System.Random(cell.x * 7 + cell.y);
                    for (int i = 0; i < 9; i++)
                    {
                        float a = i * 40f * Mathf.Deg2Rad, r = 0.04f + 0.06f * (i % 3);
                        mb.Cyl(new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), 0.014f, 0.09f + (float)rnd.NextDouble() * 0.04f, 6, Pal.H("A8A8B4"), 0f);
                    }
                    g.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh("spikes");
                    g.AddComponent<MeshRenderer>().sharedMaterial = lit;
                    g.AddComponent<Popper>().Go(0.09f, 0.5f);
                    break;
                }
                case "bridge":
                {
                    for (int i = 0; i < 3; i++)
                    {
                        var p = new GameObject("plank");
                        p.transform.SetParent(boardRoot, false);
                        p.transform.position = at + new Vector3((i - 1) * 0.07f, -0.01f, Random.Range(-0.04f, 0.04f));
                        var pm = new MB();
                        pm.Box(Vector3.zero, new Vector3(0.06f, 0.012f, 0.18f), Pal.H(i == 1 ? "6B4A2E" : "5A3E26"));
                        p.AddComponent<MeshFilter>().sharedMesh = pm.ToMesh("plank");
                        p.AddComponent<MeshRenderer>().sharedMaterial = lit;
                        p.AddComponent<Faller>();
                    }
                    Fx.Burst(at, "splinters");
                    break;
                }
                case "gas":
                    for (int i = 0; i < 3; i++) Fx.Burst(at + new Vector3(Random.Range(-0.12f, 0.12f), 0.05f, Random.Range(-0.12f, 0.12f)), "gas");
                    break;
            }
        }

        class Opener : MonoBehaviour
        {
            float t; Quaternion start;
            void Start() { start = transform.localRotation; }
            void Update()
            {
                if (t >= 1f) return;
                t = Mathf.Min(1f, t + Time.deltaTime * 2.2f);
                float e = 1f - (1f - t) * (1f - t);
                transform.localRotation = start * Quaternion.Euler(-80f * e, 0, 0);
            }
        }

        class Popper : MonoBehaviour
        {
            float t, rise, hold;
            Vector3 basePos;
            public void Go(float h, float holdTime) { rise = h; hold = holdTime; basePos = transform.position; transform.position = basePos - Vector3.up * rise; }
            void Update()
            {
                t += Time.deltaTime;
                float up = t < 0.08f ? t / 0.08f : t < 0.08f + hold ? 1f : 1f - (t - 0.08f - hold) / 0.3f;
                transform.position = basePos - Vector3.up * rise * (1f - Mathf.Clamp01(up));
                if (up <= 0f && t > 0.2f) Destroy(gameObject);
            }
        }

        class Faller : MonoBehaviour
        {
            Vector3 v, spin; float t;
            void Start() { v = new Vector3(Random.Range(-0.1f, 0.1f), 0.05f, Random.Range(-0.1f, 0.1f)); spin = Random.insideUnitSphere * 300f; }
            void Update()
            {
                t += Time.deltaTime;
                v += Vector3.down * 2.2f * Time.deltaTime;
                transform.position += v * Time.deltaTime;
                transform.Rotate(spin * Time.deltaTime);
                if (t > 1.6f) Destroy(gameObject);
            }
        }

        /// <summary>The run being played (for elite rolls while the board is built).</summary>
        public static RunState CurrentRun;

        /// <summary>Elites glow red, swirl embers and (without an evolved model) stand a size bigger.</summary>
        public void EliteLook(Actor a, bool evolved)
        {
            if (a == null) return;
            if (!evolved) a.baseScale *= 1.22f;
            if (a.rig != null)
            {
                var mpb = new MaterialPropertyBlock();
                foreach (var r in a.rig.rends)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(mpb);
                    mpb.SetColor("_Rim", new Color(1f, 0.3f, 0.15f, 0.9f));
                    r.SetPropertyBlock(mpb);
                }
            }
            Fx.Attach(a.transform, new Vector3(0, 0.12f, 0), "elite");
        }

        Actor MakeMonster(int art, Color skin, Vector3 pos, bool boss)
        {
            if (Kit.Ready)
            {
                var spec = Kit.Monster(art);
                var rig = spec != null ? Kit.Character(spec, null) : null;
                if (rig != null) { var ra = Actor.MakeRig(rig, pos, 180f, boardRoot); ra.art = art; return ra; }
            }
            if (art == 10) art = 2;
            var a = Actor.Make(MonsterMesh(art, skin), lit, pos, 180f, boardRoot, boss || art >= 8 ? 1.15f : 1.3f);
            a.floating = art == 7;
            return a;
        }

        public void SpawnHero(HeroDef h, CosmeticDef look = null, RunState run = null)
        {
            if (hero != null) Destroy(hero.gameObject);
            if (Kit.Ready)
            {
                var rig = Kit.Character(Kit.Hero(h, look != null && look.hero == h.id ? look : null, run), null);
                if (rig != null)
                {
                    hero = Actor.MakeRig(rig, Cell(GameInfo.Entrance) + new Vector3(0, 0.02f, -0.15f), 0f, boardRoot);
                    heroLight = AddLight(hero.transform, new Vector3(0.1f, 0.4f, 0.1f), Pal.H("FFB868"), 1.8f, 1.5f, true);
                    return;
                }
            }
            var mb = new MB();
            if (look != null && look.hero == h.id) Art.Hero(mb, h, look.a, look.b);
            else Art.Hero(mb, h);
            hero = Actor.Make(mb.ToMesh("hero"), lit, Cell(GameInfo.Entrance) + new Vector3(0, 0.02f, -0.15f), 0f, boardRoot, 1.45f);
            heroLight = AddLight(hero.transform, new Vector3(0.1f, 0.4f, 0.1f), Pal.H("FFB868"), 1.8f, 1.5f, true);
        }

        public void HideHero() { if (hero != null) { Destroy(hero.gameObject); hero = null; } ClearPartners(); }

        /// <summary>Co-op: the other heroes of the party (no light of their own; the camera follows yours).</summary>
        public readonly List<Actor> partners = new List<Actor>();

        public Actor SpawnPartner(HeroDef h, CosmeticDef look, RunState run, Vector3 pos)
        {
            Actor a = null;
            if (Kit.Ready)
            {
                var rig = Kit.Character(Kit.Hero(h, look != null && look.hero == h.id ? look : null, run), null);
                if (rig != null) a = Actor.MakeRig(rig, pos, 0f, boardRoot);
            }
            if (a == null)
            {
                var mb = new MB();
                Art.Hero(mb, h);
                a = Actor.Make(mb.ToMesh("partner"), lit, pos, 0f, boardRoot, 1.45f);
            }
            partners.Add(a);
            return a;
        }

        public void ClearPartners()
        {
            foreach (var a in partners) if (a != null) Destroy(a.gameObject);
            partners.Clear();
        }

        // ---------------------------------------------------------------- glow overlays
        public void SetSlots(Board b, bool show = true, Dictionary<Vector2Int, List<ComboKind>> hints = null, Vector2Int? guide = null)
        {
            if (b == null || !show) { slotsF.sharedMesh = null; return; }
            var mb = new MB();
            for (int x = 0; x < GameInfo.GridW; x++)
                for (int y = 0; y < GameInfo.GridH; y++)
                {
                    var p = new Vector2Int(x, y);
                    if (b.Node(p)) continue;
                    bool ok = b.CanPlace(p);
                    var c = ok ? new Color(1f, 0.82f, 0.4f, 0.55f) : new Color(0.5f, 0.45f, 0.7f, 0.12f);
                    bool combo = ok && hints != null && hints.ContainsKey(p);
                    if (combo) c = ComboColor(hints[p][0]);
                    if (guide != null) { c = p == guide.Value ? new Color(0.4f, 1f, 0.5f, 0.95f) : new Color(0.5f, 0.45f, 0.7f, 0.1f); ok = p == guide.Value; combo = false; }
                    Frame(mb, Cell(p) + Vector3.up * 0.02f, ok ? 0.42f : 0.4f, ok ? (combo || guide != null ? 0.07f : 0.045f) : 0.02f, c);
                    if (ok) Fill(mb, Cell(p) + Vector3.up * 0.015f, 0.4f, combo || guide != null ? new Color(c.r, c.g, c.b, 0.2f) : new Color(1f, 0.75f, 0.3f, 0.08f));
                }
            slotsF.sharedMesh = mb.ToMesh("slots");
        }

        static void Frame(MB mb, Vector3 c, float h, float w, Color col)
        {
            Fill(mb, c + new Vector3(0, 0, h - w * 0.5f), new Vector2(h, w * 0.5f), col);
            Fill(mb, c + new Vector3(0, 0, -h + w * 0.5f), new Vector2(h, w * 0.5f), col);
            Fill(mb, c + new Vector3(h - w * 0.5f, 0, 0), new Vector2(w * 0.5f, h - w), col);
            Fill(mb, c + new Vector3(-h + w * 0.5f, 0, 0), new Vector2(w * 0.5f, h - w), col);
        }

        static void Fill(MB mb, Vector3 c, float h, Color col) => Fill(mb, c, new Vector2(h, h), col);
        static void Fill(MB mb, Vector3 c, Vector2 half, Color col)
        {
            mb.Quad(c + new Vector3(-half.x, 0, -half.y), c + new Vector3(half.x, 0, -half.y), c + new Vector3(half.x, 0, half.y), c + new Vector3(-half.x, 0, half.y), col, Vector3.up);
        }

        /// <summary>The planned route: a faint dotted trail, walked over and over by a ghost of the hero.</summary>
        public void SetRoute(List<Vector2Int> route)
        {
            if (route == null || route.Count < 2) { routeF.sharedMesh = null; SetGhost(null); return; }
            var mb = new MB();
            var drawn = new HashSet<(Vector2Int, Vector2Int)>();
            for (int i = 0; i + 1 < route.Count; i++)
            {
                var a = route[i]; var b = route[i + 1];
                if (!drawn.Add((a, b)) || drawn.Contains((b, a))) continue;   // a way back over the same step isn't drawn twice
                Vector3 pa = Cell(a), pb = Cell(b);
                for (int s = 1; s <= 5; s++)
                {
                    Vector3 m = Vector3.Lerp(pa, pb, s / 6f) + Vector3.up * 0.05f;
                    Fill(mb, m, 0.018f, new Color(1f, 0.88f, 0.55f, 0.45f));
                }
            }
            routeF.sharedMesh = mb.ToMesh("route");
            SetGhost(route);
        }

        // ---------------------------------------------------------------- ghost walk
        GameObject ghost;
        Animation ghostAnim;
        List<Vector3> ghostPath;
        float ghostT, ghostPause;
        int ghostSeg;
        string ghostWalk, ghostIdle;
        Material ghostMat;

        void SetGhost(List<Vector2Int> route)
        {
            if (route == null || hero == null || hero.rig == null)
            {
                if (ghost != null) ghost.SetActive(false);
                ghostPath = null;
                return;
            }
            if (ghost == null || ghost.name != "ghost " + hero.rig.root.name)
            {
                if (ghost != null) Destroy(ghost);
                ghost = Instantiate(hero.rig.root, boardRoot);
                ghost.name = "ghost " + hero.rig.root.name;
                foreach (var l in ghost.GetComponentsInChildren<Light>(true)) Destroy(l.gameObject);
                foreach (var ps in ghost.GetComponentsInChildren<ParticleSystem>(true)) Destroy(ps.gameObject);
                foreach (var tr in ghost.GetComponentsInChildren<TrailRenderer>(true)) Destroy(tr.gameObject);
                if (ghostMat == null)
                {
                    var gs = Shader.Find("DungeonDraft/Ghost") ?? Resources.Load<Shader>("Ghost");
                    ghostMat = gs != null ? new Material(gs) : new Material(glow);
                    ghostMat.color = new Color(0.4f, 0.7f, 1f, 0.9f);
                }
                foreach (var r in ghost.GetComponentsInChildren<Renderer>(true))
                {
                    var ms = new Material[r.sharedMaterials.Length];
                    for (int i = 0; i < ms.Length; i++) ms[i] = ghostMat;
                    r.sharedMaterials = ms;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
                ghostAnim = ghost.GetComponentInChildren<Animation>();
                ghostWalk = hero.rig.walk; ghostIdle = hero.rig.idle;
                if (ghostAnim != null) ghostAnim.cullingType = AnimationCullingType.AlwaysAnimate;
            }
            ghostPath = new List<Vector3>();
            foreach (var c in route) ghostPath.Add(Cell(c) + new Vector3(0f, 0.02f, c == GameInfo.Entrance ? -0.15f : 0f));
            ghostSeg = 0; ghostT = 0f; ghostPause = 0.4f;
            ghost.transform.localPosition = ghostPath[0];
            ghost.transform.localRotation = Quaternion.identity;
            ghost.SetActive(true);
            if (ghostAnim != null && ghostIdle != null && ghostAnim.GetClip(ghostIdle) != null) ghostAnim.CrossFade(ghostIdle, 0.1f);
        }

        void TickGhost(float dt, bool show)
        {
            if (ghost == null) return;
            bool on = show && ghostPath != null && ghostPath.Count >= 2;
            if (ghost.activeSelf != on) ghost.SetActive(on);
            if (!on) return;
            if (ghostPause > 0f)
            {
                ghostPause -= dt;
                if (ghostPause <= 0f && ghostAnim != null && ghostWalk != null && ghostAnim.GetClip(ghostWalk) != null) ghostAnim.CrossFade(ghostWalk, 0.15f);
                return;
            }
            var a = ghostPath[ghostSeg]; var b = ghostPath[ghostSeg + 1];
            float len = Mathf.Max(0.01f, Vector3.Distance(a, b));
            ghostT += dt * 1.1f / len;                        // about one room a second
            var p = Vector3.Lerp(a, b, Mathf.Clamp01(ghostT));
            ghost.transform.localPosition = p;
            var d = b - a; d.y = 0;
            if (d.sqrMagnitude > 0.0001f) ghost.transform.localRotation = Quaternion.Slerp(ghost.transform.localRotation, Quaternion.LookRotation(d), dt * 10f);
            if (ghostT >= 1f)
            {
                ghostT = 0f; ghostSeg++;
                if (ghostSeg >= ghostPath.Count - 1)
                {
                    // reached the exit: rest, then start again from the entrance
                    ghostSeg = 0;
                    ghostPause = 1.0f;
                    ghost.transform.localPosition = ghostPath[0];
                    ghost.transform.localRotation = Quaternion.identity;
                    if (ghostAnim != null && ghostIdle != null && ghostAnim.GetClip(ghostIdle) != null) ghostAnim.CrossFade(ghostIdle, 0.1f);
                }
            }
        }

        static void Chevron(MB mb, Vector3 c, Vector3 dir, float s, Color col)
        {
            Vector3 side = new Vector3(dir.z, 0, -dir.x);
            Vector3 tip = c + dir * s, l = c - dir * s * 0.4f + side * s, r = c - dir * s * 0.4f - side * s;
            Vector3 li = c - dir * s * 0.05f + side * s * 0.55f, ri = c - dir * s * 0.05f - side * s * 0.55f, ti = c + dir * s * 0.45f;
            mb.Quad(l, tip, ti, li, col, Vector3.up);
            mb.Quad(tip, r, ri, ti, col, Vector3.up);
        }

        public void SetCombos(List<Combo> combos)
        {
            if (combos == null || combos.Count == 0) { combosF.sharedMesh = null; return; }
            var mb = new MB();
            foreach (var c in combos)
            {
                Vector3 a = Cell(c.a) + Vector3.up * 0.33f, b = Cell(c.b) + Vector3.up * 0.33f;
                Vector3 dir = (b - a).normalized;
                Vector3 side = new Vector3(dir.z, 0, -dir.x) * 0.03f;
                var col = ComboColor(c.kind);
                mb.Quad(a - side, b - side, b + side, a + side, col, Vector3.up);
                mb.Quad(a - Vector3.up * 0.03f, b - Vector3.up * 0.03f, b + Vector3.up * 0.03f, a + Vector3.up * 0.03f, col, side);
                foreach (var e in new[] { a, b }) mb.Sphere(e, 0.05f, col, 6, 4);
            }
            combosF.sharedMesh = mb.ToMesh("combos");
        }

        public static Color ComboColor(ComboKind k)
        {
            switch (k)
            {
                case ComboKind.Scroll: return new Color(0.6f, 0.7f, 1f, 0.8f);
                case ComboKind.Bonfire: return new Color(1f, 0.6f, 0.25f, 0.8f);
                case ComboKind.Spikes: return new Color(0.9f, 0.9f, 1f, 0.7f);
                case ComboKind.Gas: return new Color(0.5f, 1f, 0.35f, 0.75f);
                case ComboKind.Gems: return new Color(0.4f, 1f, 1f, 0.8f);
                case ComboKind.Blessed: return new Color(0.5f, 0.85f, 1f, 0.8f);
                default: return new Color(1f, 0.35f, 0.3f, 0.8f);
            }
        }

        /// <summary>A soft ring under a cell (where the selected card would go / the hero's fight).</summary>
        public void SetPulse(Vector2Int? p, Color c)
        {
            if (p == null) { pulseF.sharedMesh = null; return; }
            var mb = new MB();
            var ctr = Cell(p.Value) + Vector3.up * 0.03f;
            for (int i = 0; i < 24; i++)
            {
                float a0 = i * Mathf.PI / 12f, a1 = (i + 1) * Mathf.PI / 12f;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                mb.Quad(ctr + d0 * 0.36f, ctr + d1 * 0.36f, ctr + d1 * 0.44f, ctr + d0 * 0.44f, c, Vector3.up);
            }
            pulseF.sharedMesh = mb.ToMesh("pulse");
        }

        // ---------------------------------------------------------------- picking
        public bool ScreenToCell(Vector2 screen, out Vector2Int cell)
        {
            cell = default;
            var ray = cam.ScreenPointToRay(screen);
            if (Mathf.Abs(ray.direction.y) < 0.0001f) return false;
            float t = (0.05f - ray.origin.y) / ray.direction.y;
            if (t < 0f) return false;
            var hit = ray.origin + ray.direction * t;
            int x = Mathf.RoundToInt(hit.x + 1f), y = Mathf.RoundToInt(hit.z);
            cell = new Vector2Int(x, y);
            return Board.Inside(cell) && Mathf.Abs(hit.x + 1f - x) < 0.5f && Mathf.Abs(hit.z - y) < 0.5f;
        }

        public Vector2 WorldToGui(Vector3 w, out bool visible)
        {
            var s = cam.WorldToScreenPoint(w);
            visible = s.z > 0f;
            return new Vector2(s.x, Screen.height - s.y);
        }

        // ---------------------------------------------------------------- card art
        /// <summary>Renders every room card's picture once: the tile, its props and its monsters, lit from the side.</summary>
        public void RenderCardArt()
        {
            const int layer = 30;
            var rig = new GameObject("CardArtRig");
            var origin = new Vector3(60f, 0f, 60f);
            rig.transform.position = origin;
            var acGo = new GameObject("ArtCam");
            acGo.transform.SetParent(rig.transform, false);
            var ac = acGo.AddComponent<Camera>();
            ac.enabled = false;
            ac.cullingMask = 1 << layer;
            ac.clearFlags = CameraClearFlags.SolidColor;
            ac.backgroundColor = Pal.H("231B2C");
            ac.orthographic = true;
            ac.orthographicSize = 0.39f;               // closer: the room fills the picture
            ac.nearClipPlane = 0.1f;
            ac.farClipPlane = 10f;
            ac.allowHDR = false;
            acGo.transform.position = origin + Quaternion.Euler(42f, -28f, 0) * Vector3.back * 4f + new Vector3(0, 0.1f, 0);
            acGo.transform.rotation = Quaternion.Euler(42f, -28f, 0f);
            var key = new GameObject("ArtKey").AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.35f;
            key.color = Pal.H("FFE6C8");
            key.cullingMask = 1 << layer;
            key.shadows = LightShadows.None;
            key.transform.rotation = Quaternion.Euler(50f, -60f, 0f);
            var fill = new GameObject("ArtFill").AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.5f;
            fill.color = Pal.H("8090FF");
            fill.cullingMask = 1 << layer;
            fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(30f, 120f, 0f);
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            // brighter shadows for the small pictures (the dungeon's own ambient is very dark)
            var amb = (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor);
            RenderSettings.ambientSkyColor = Pal.H("6A6290"); RenderSettings.ambientEquatorColor = Pal.H("4E4766"); RenderSettings.ambientGroundColor = Pal.H("2A2434");

            var ids = new List<string>();
            foreach (var c in Db.CardList) ids.Add(c.id);
            foreach (var id in ids)
            {
                var cd = Db.Cards[id];
                if (Kit.Ready)
                {
                    var holder = new GameObject("art " + id);
                    holder.transform.position = origin;
                    var room = RoomKit.Build(id, new[] { true, true, false, false }, id.Length * 7, false, Art.TileStyle, lit, false);
                    room.transform.SetParent(holder.transform, false);
                    if (cd.mon != null)
                    {
                        var spots = Spots(cd.mon.count);
                        for (int i = 0; i < cd.mon.count; i++)
                        {
                            var spec = Kit.Monster(cd.mon.art);
                            var rg = spec != null ? Kit.Character(spec, holder.transform) : null;
                            if (rg != null)
                            {
                                rg.root.transform.localPosition = spots[i];
                                rg.root.transform.localRotation = Quaternion.Euler(0, 200f, 0);
                                if (rg.Has(rg.idle)) { rg.anim[rg.idle].time = 0.3f * i; rg.anim.Sample(); }
                            }
                            else
                            {
                                var mm = new MB();
                                mm.Push(spots[i], 200f, cd.boss ? 0.95f : 1f);
                                Art.Monster(mm, cd.mon.art, cd.mon.skin);
                                mm.Pop();
                                var mg = new GameObject("m");
                                mg.transform.SetParent(holder.transform, false);
                                mg.AddComponent<MeshFilter>().sharedMesh = mm.ToMesh("m");
                                mg.AddComponent<MeshRenderer>().sharedMaterial = lit;
                            }
                        }
                    }
                    Kit.SetLayer(holder, layer);
                    cardArt[id] = BakeArt(ac, id);
                    foreach (var f in holder.GetComponentsInChildren<MeshFilter>())
                        if (f.sharedMesh != null && (f.sharedMesh.name == "room" || f.sharedMesh.name == "m" || f.sharedMesh.name == id)) DestroyImmediate(f.sharedMesh);
                    DestroyImmediate(holder);
                    continue;
                }
                var mb = new MB();
                Art.Tile(mb, new[] { true, true, false, false }, Db.TypeColor(cd.type), id.Length * 7);
                Art.Room(mb, id, id.Length * 3);
                if (cd.mon != null)
                {
                    var spots = Spots(cd.mon.count);
                    for (int i = 0; i < cd.mon.count; i++)
                    {
                        mb.Push(spots[i], 200f, cd.boss ? 0.95f : 1f);
                        Art.Monster(mb, cd.mon.art, cd.mon.skin);
                        mb.Pop();
                    }
                }
                var go = new GameObject("art " + id) { layer = layer };
                go.transform.position = origin;
                go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh(id);
                go.AddComponent<MeshRenderer>().sharedMaterial = lit;
                cardArt[id] = BakeArt(ac, id);
                var used = go.GetComponent<MeshFilter>().sharedMesh;
                DestroyImmediate(go);
                DestroyImmediate(used);
            }
            if (artRT != null) { artRT.Release(); Destroy(artRT); artRT = null; }
            RenderSettings.fog = fog;
            RenderSettings.ambientSkyColor = amb.Item1; RenderSettings.ambientEquatorColor = amb.Item2; RenderSettings.ambientGroundColor = amb.Item3;
            Destroy(rig);
            Destroy(key.gameObject);
            Destroy(fill.gameObject);
        }

        /// <summary>Re-renders card art if the GPU lost the textures (app paused on some phones).</summary>
        public bool ArtLost()
        {
            foreach (var kv in cardArt) return kv.Value == null;
            return false;
        }

        public void RebuildArt()
        {
            foreach (var kv in cardArt) if (kv.Value != null) Destroy(kv.Value);
            cardArt.Clear();
            RenderCardArt();
        }
    }

    /// <summary>Drops a freshly placed tile into position.</summary>
    public class TileDrop : MonoBehaviour
    {
        float t;
        Vector3 basePos;
        void Start() { basePos = transform.localPosition; transform.localPosition = basePos + Vector3.up * 0.4f; }
        void Update()
        {
            if (t >= 1f) return;
            t = Mathf.Min(1f, t + Time.deltaTime / 0.22f);
            float e = 1f - (1f - t) * (1f - t);
            transform.localPosition = basePos + Vector3.up * 0.4f * (1f - e);
            if (t >= 1f) transform.localPosition = basePos;
        }
    }

    public class Flicker : MonoBehaviour
    {
        public float baseIntensity = 1f;
        Light l;
        float seed;
        void Start() { l = GetComponent<Light>(); seed = Random.value * 100f; }
        void Update()
        {
            float t = Time.time * 9f + seed;
            l.intensity = baseIntensity * (0.85f + 0.1f * Mathf.Sin(t) + 0.06f * Mathf.Sin(t * 2.7f + 1.3f));
        }
    }
}
