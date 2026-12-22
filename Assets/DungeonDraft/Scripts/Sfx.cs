using System.Collections.Generic;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>
    /// Sound: recorded CC0 samples (Kenney packs in Resources/Audio) with several variants per sound,
    /// pitch and volume jitter, stereo placement and a light dungeon echo; a few musical cues are
    /// synthesised (level up, heal, magic, win, lose, roar). One music loop per act.
    /// Volumes: Music and Effects, saved in PlayerPrefs (dd_music, dd_sfx).
    /// </summary>
    public class Sfx : MonoBehaviour
    {
        public static Sfx I;
        const int Rate = 44100;

        // a playable sound: one or more layers, each a bank of variants
        class Layer { public string bank; public float vol = 1f, pitch = 1f, jitter = 0.06f, delay; }
        class Cue { public Layer[] layers; public bool ui; public float gap = 0.04f; }

        readonly Dictionary<string, List<AudioClip>> banks = new Dictionary<string, List<AudioClip>>();
        readonly Dictionary<string, Cue> cues = new Dictionary<string, Cue>();
        readonly Dictionary<string, float> lastPlay = new Dictionary<string, float>();
        readonly Dictionary<string, int> lastVariant = new Dictionary<string, int>();
        readonly List<AudioSource> world = new List<AudioSource>(), ui = new List<AudioSource>();
        AudioSource music, musicB;
        string musicName;
        int act = 1;
        bool inRun;

        /// <summary>Master switch kept for old saves ("Sound off"); the sliders are the real control.</summary>
        public bool on = true;
        public float MusicVol { get; private set; }
        public float SfxVol { get; private set; }

        public static Sfx Create(Transform parent)
        {
            var go = new GameObject("Sfx");
            go.transform.SetParent(parent);
            var s = go.AddComponent<Sfx>();
            I = s;
            s.Build();
            return s;
        }

        void Build()
        {
            MusicVol = PlayerPrefs.GetFloat("dd_music", 0.6f);
            SfxVol = PlayerPrefs.GetFloat("dd_sfx", 1f);

            // world sounds share a light stone-room echo; interface sounds stay dry
            var w = new GameObject("World");
            w.transform.SetParent(transform, false);
            // (audio filters can't be added when the device has no sound output, e.g. the CI tour: then no echo)
            var rv = w.AddComponent<AudioReverbFilter>();
            if (rv != null)
            {
                rv.reverbPreset = AudioReverbPreset.User;
                rv.dryLevel = 0f; rv.room = -1400f; rv.roomHF = -900f; rv.decayTime = 1.1f; rv.decayHFRatio = 0.5f;
                rv.reflectionsLevel = -1200f; rv.reflectionsDelay = 0.012f; rv.reverbLevel = -700f; rv.reverbDelay = 0.025f;
                rv.diffusion = 80f; rv.density = 80f;
            }
            for (int i = 0; i < 14; i++) world.Add(Voice(w));
            var u = new GameObject("UI");
            u.transform.SetParent(transform, false);
            for (int i = 0; i < 5; i++) ui.Add(Voice(u));

            foreach (var c in Resources.LoadAll<AudioClip>("Audio"))
            {
                if (c.name.StartsWith("music_")) continue;
                int us = c.name.LastIndexOf('_');
                string b = us > 0 ? c.name.Substring(0, us) : c.name;
                if (!banks.TryGetValue(b, out var l)) banks[b] = l = new List<AudioClip>();
                l.Add(c);
            }
            Synth();
            Define();

            music = gameObject.AddComponent<AudioSource>();
            musicB = gameObject.AddComponent<AudioSource>();
            foreach (var m in new[] { music, musicB }) { m.loop = true; m.playOnAwake = false; m.volume = 0f; m.priority = 0; }
            PlayMusic("music_crypt");
        }

        static AudioSource Voice(GameObject g)
        {
            var a = g.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.spatialBlend = 0f;
            return a;
        }

        // ---------------------------------------------------------------- the sound list
        static Layer L(string bank, float vol = 1f, float pitch = 1f, float jitter = 0.06f, float delay = 0f) => new Layer { bank = bank, vol = vol, pitch = pitch, jitter = jitter, delay = delay };
        void C(string name, bool isUi, params Layer[] ls) => cues[name] = new Cue { layers = ls, ui = isUi };

        void Define()
        {
            // interface
            C("click", true, L("click", 0.55f, 1f, 0.04f));
            C("select", true, L("select", 0.5f));
            C("error", true, L("error", 0.45f, 1f, 0.02f));
            C("confirm", true, L("confirm", 0.5f, 1f, 0.02f));
            C("toggle", true, L("toggle", 0.5f));
            // cards
            C("card", true, L("pick", 0.75f, 1.05f, 0.08f));
            C("pick", true, L("pick", 0.8f, 1.1f, 0.08f), L("cloth", 0.25f, 1.2f));
            C("place", false, L("drop", 0.9f, 0.95f, 0.06f), L("wood", 0.35f, 0.75f, 0.05f));
            C("swap", false, L("drop", 0.8f, 1.05f), L("pick", 0.6f, 1.15f, 0.06f, 0.07f));
            C("undo", true, L("pick", 0.6f, 0.9f), L("back", 0.35f, 1f, 0.03f));
            // walking (footsteps change with the act's floor)
            C("step", false, L("stepstone", 0.55f, 1f, 0.1f));
            C("step2", false, L("stepwet", 0.6f, 0.9f, 0.1f), L("slime", 0.08f, 1.3f, 0.15f));
            C("step3", false, L("stepsnow", 0.6f, 1f, 0.1f));
            // fights
            C("slash", false, L("swing", 0.55f, 1.05f, 0.1f));
            C("hit", false, L("punch", 0.8f, 1f, 0.09f), L("bone", 0.25f, 0.9f, 0.1f));
            C("crit", false, L("punchbig", 1f, 0.95f, 0.05f), L("swing", 0.5f, 1.2f, 0.05f), L("metal", 0.3f, 0.8f));
            C("block", false, L("block", 0.85f, 1f, 0.07f));
            C("hurt", false, L("punchbig", 0.75f, 0.85f, 0.08f), L("soft", 0.4f, 0.9f), L("s_hurt", 0.35f, 1f, 0.08f));
            C("die", false, L("soft", 0.9f, 0.75f, 0.06f), L("s_die", 0.5f, 1f, 0.1f), L("bone", 0.35f, 0.7f, 0.1f, 0.12f));
            C("roar", false, L("s_roar", 1f, 1f, 0.04f));
            C("magic", false, L("s_magic", 0.9f, 1f, 0.05f), L("glass", 0.2f, 1.4f, 0.1f));
            // rooms and loot
            C("coin", false, L("coin", 0.8f, 1f, 0.06f));
            C("gear", false, L("equip", 0.8f, 1f, 0.07f), L("latch", 0.3f, 1.1f, 0.05f, 0.05f));
            C("equip", true, L("equip", 0.8f, 1f, 0.07f));
            C("salvage", true, L("pot", 0.6f, 1f, 0.08f), L("heavy", 0.25f, 1.6f, 0.05f));
            C("upgrade", true, L("heavy", 0.6f, 1.45f, 0.04f), L("bell", 0.25f, 1.6f, 0.03f, 0.04f), L("heavy", 0.4f, 1.55f, 0.04f, 0.18f));
            C("chest", false, L("latch", 0.7f), L("creak", 0.55f, 1.1f, 0.06f, 0.08f));
            C("trap", false, L("heavy", 0.7f, 0.9f, 0.06f), L("chop", 0.5f, 1f, 0.08f, 0.03f));
            C("spikes", false, L("heavy", 0.75f, 1.2f, 0.05f), L("metal", 0.5f, 1.3f, 0.08f));
            C("bridge", false, L("plank", 0.8f, 0.9f, 0.08f), L("wood", 0.5f, 0.8f, 0.08f, 0.15f));
            C("door", false, L("dooropen", 0.6f, 0.95f, 0.05f), L("creak", 0.3f, 0.8f, 0.06f, 0.1f));
            C("heal", false, L("s_heal", 0.9f, 1f, 0.03f));
            C("level", true, L("s_level", 0.9f, 1f, 0f));
            C("win", true, L("s_win", 0.9f, 1f, 0f));
            C("lose", true, L("s_lose", 0.9f, 1f, 0f));
            C("boss", false, L("s_roar", 1f, 0.8f, 0.02f), L("bell", 0.45f, 0.5f, 0f, 0.05f), L("heavy", 0.5f, 0.6f, 0.03f));
        }

        // ---------------------------------------------------------------- playing
        /// <summary>Plays a sound. pan: -1 left … 1 right.</summary>
        public void Play(string name, float vol = 1f, float pitch = 1f, float pan = 0f)
        {
            if (!on || SfxVol <= 0.001f) return;
            if (name == "step" && act > 1) name = "step" + act;
            if (!cues.TryGetValue(name, out var cue)) return;
            // the same sound piling up in one moment (e.g. a pack of slimes) just gets louder and muddy
            float now = Time.unscaledTime;
            if (lastPlay.TryGetValue(name, out var lt) && now - lt < cue.gap) return;
            lastPlay[name] = now;
            foreach (var l in cue.layers)
            {
                if (!banks.TryGetValue(l.bank, out var list) || list.Count == 0) continue;
                var clip = list[Pick(l.bank, list.Count)];
                float p = pitch * l.pitch * (1f + Random.Range(-l.jitter, l.jitter));
                float v = vol * l.vol * SfxVol * Random.Range(0.92f, 1f);
                if (l.delay > 0f) StartCoroutine(Later(l.delay, clip, v, p, pan, cue.ui));
                else Emit(clip, v, p, pan, cue.ui);
            }
        }

        /// <summary>Plays a sound panned to where a world point shows on screen.</summary>
        public void PlayAt(string name, Vector3 world, float vol = 1f, float pitch = 1f)
        {
            float pan = 0f;
            var cam = Camera.main;
            if (cam != null) pan = Mathf.Clamp((cam.WorldToViewportPoint(world).x - 0.5f) * 1.3f, -0.6f, 0.6f);
            Play(name, vol, pitch, pan);
        }

        int Pick(string bank, int n)
        {
            if (n == 1) return 0;
            lastVariant.TryGetValue(bank, out int last);
            int i = Random.Range(0, n - 1);
            if (i >= last) i++;          // never the same variant twice in a row
            lastVariant[bank] = i;
            return i;
        }

        System.Collections.IEnumerator Later(float d, AudioClip c, float v, float p, float pan, bool isUi)
        {
            yield return new WaitForSecondsRealtime(d);
            Emit(c, v, p, pan, isUi);
        }

        void Emit(AudioClip clip, float vol, float pitch, float pan, bool isUi)
        {
            var pool = isUi ? ui : world;
            if (pool.Count == 0 || clip == null) return;
            AudioSource best = null; float bestT = -1f;
            foreach (var v in pool)
            {
                if (!v.isPlaying) { best = v; break; }
                // steal the voice that is furthest through its sound
                float k = v.clip != null && v.clip.length > 0f ? v.time / v.clip.length : 1f;
                if (k > bestT) { bestT = k; best = v; }
            }
            if (best == null) return;
            if (Game.VideoSfxLog != null)   // video recording (CI): note the sound so the trailer can play it at this frame
                Game.VideoSfxLog.WriteLine(Game.VideoFrame + " sfx " + clip.name + " " + vol.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                    + " " + pitch.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + " " + pan.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
            best.Stop();
            best.clip = clip;
            best.pitch = pitch;
            best.panStereo = pan;
            best.volume = Mathf.Clamp01(vol);
            best.Play();
        }

        // ---------------------------------------------------------------- music
        public void SetAct(int a)
        {
            act = Mathf.Clamp(a, 1, 3);
            if (inRun) PlayMusic(act == 2 ? "music_sewers" : act == 3 ? "music_ice" : "music_crypt");
        }

        /// <summary>Title and menus use the Crypt theme quieter; a run uses its act's theme.</summary>
        public void InRun(bool yes)
        {
            if (yes == inRun) return;
            inRun = yes;
            if (yes) SetAct(act); else PlayMusic("music_crypt");
        }

        void PlayMusic(string name)
        {
            if (name == musicName) return;
            var clip = Resources.Load<AudioClip>("Audio/" + name);
            if (clip == null) return;
            musicName = name;
            if (Game.VideoSfxLog != null) Game.VideoSfxLog.WriteLine(Game.VideoFrame + " music " + name);
            // crossfade: the new loop starts on the quiet source
            var tmp = music; music = musicB; musicB = tmp;
            music.clip = clip;
            music.volume = 0f;
            music.Play();
        }

        public void SetVolumes(float musicVol, float sfxVol)
        {
            MusicVol = Mathf.Clamp01(musicVol); SfxVol = Mathf.Clamp01(sfxVol);
            PlayerPrefs.SetFloat("dd_music", MusicVol); PlayerPrefs.SetFloat("dd_sfx", SfxVol);
        }

        void Update()
        {
            if (music == null || musicB == null) return;
            float target = on ? MusicVol * (inRun ? 0.55f : 0.42f) : 0f;
            float dt = Time.unscaledDeltaTime;
            music.volume = Mathf.MoveTowards(music.volume, target, dt * 0.35f);
            if (musicB.isPlaying)
            {
                musicB.volume = Mathf.MoveTowards(musicB.volume, 0f, dt * 0.35f);
                if (musicB.volume <= 0f)
                {
                    var old = musicB.clip;
                    musicB.Stop(); musicB.clip = null;
                    if (old != null && old != music.clip) Resources.UnloadAsset(old);
                }
            }
        }

        // ---------------------------------------------------------------- synthesised cues
        // Band-limited oscillators (no harsh aliasing), soft envelopes and a short built-in shimmer.
        void Synth()
        {
            Bank("s_level", Make(1.1f, (t, n) => Chime(t, new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.1f, 2.2f) * 0.32f));
            Bank("s_win", Make(2.2f, (t, n) => Chime(t, new[] { 392f, 523.25f, 659.25f, 783.99f, 1046.5f, 1318.5f }, 0.13f, 1.6f) * 0.3f + Pad(t, new[] { 261.6f, 392f, 523.25f }, 2.2f) * 0.12f));
            Bank("s_lose", Make(2.2f, (t, n) => Chime(t, new[] { 392f, 349.2f, 311.1f, 261.6f }, 0.32f, 1.4f) * 0.28f + Pad(t, new[] { 130.8f, 155.6f, 196f }, 2.2f) * 0.14f, lowpass: 0.25f));
            Bank("s_heal", Make(0.9f, (t, n) => (Tri(t * (520f + 260f * t)) + 0.5f * Mathf.Sin(t * 2f * Mathf.PI * (1040f + 520f * t))) * Env(t, 0.06f, 0.7f) * 0.22f + Chime(t, new[] { 1568f, 2093f }, 0.12f, 3f) * 0.08f));
            Bank("s_magic", Make(0.7f, (t, n) => (Mathf.Sin(t * 2f * Mathf.PI * (300f + 1400f * t * t)) * 0.6f + Mathf.Sin(t * 2f * Mathf.PI * (450f + 2100f * t * t)) * 0.3f) * Env(t, 0.015f, 0.55f) * 0.35f + n * Env(t, 0.005f, 0.2f) * 0.05f, lowpass: 0.6f));
            // creature roar: noisy growl through two moving formants
            Bank("s_roar", Make(1.3f, (t, n) => Growl(t, n), lowpass: 0.35f));
            Bank("s_hurt", Make(0.32f, (t, n) => (BlSaw(t, 150f - 140f * t) * 0.5f + n * 0.2f) * Env(t, 0.01f, 0.22f) * 0.5f, lowpass: 0.12f));
            Bank("s_die", Make(0.7f, (t, n) => (BlSaw(t, 120f - 90f * t) * 0.55f + n * 0.25f) * Env(t, 0.02f, 0.55f) * 0.5f, lowpass: 0.08f));
        }

        void Bank(string name, AudioClip c) { banks[name] = new List<AudioClip> { c }; }

        static float growlLp, growlBp1, growlBp2;
        static float Growl(float t, float n)
        {
            float f0 = 62f + 18f * Mathf.Sin(t * 9f) + 10f * t;
            float src = BlSaw(t, f0) * 0.7f + n * 0.5f;
            // crude resonant shaping: emphasise a band that sweeps down
            float fc = 700f - 350f * t;
            float a = Mathf.Clamp01(fc * 2f * Mathf.PI / Rate);
            growlBp1 += (src - growlBp1) * a;
            growlBp2 += (growlBp1 - growlBp2) * a;
            return (growlBp1 - growlBp2 * 0.6f) * Env(t, 0.08f, 1.0f) * 1.4f;
        }

        static float Env(float t, float attack, float decay)
        {
            if (t < attack) return t / attack;
            return Mathf.Exp(-(t - attack) / Mathf.Max(0.001f, decay) * 3f);
        }

        // band-limited sawtooth by a few harmonics (fine for the low pitches used here)
        static float BlSaw(float t, float f)
        {
            float s = 0f;
            for (int k = 1; k <= 12 && k * f < Rate * 0.45f; k++) s += Mathf.Sin(t * 2f * Mathf.PI * f * k) / k;
            return s * 0.6f;
        }

        static float Tri(float phase) { float p = phase - Mathf.Floor(phase); return 4f * Mathf.Abs(p - 0.5f) - 1f; }

        // bell-like notes in a row, each ringing on under the next
        static float Chime(float t, float[] notes, float step, float decay)
        {
            float s = 0f;
            for (int i = 0; i < notes.Length; i++)
            {
                float lt = t - i * step;
                if (lt < 0f) break;
                float e = Mathf.Exp(-lt * decay) * Mathf.Clamp01(lt / 0.004f);
                float f = notes[i];
                s += (Mathf.Sin(lt * 2f * Mathf.PI * f) + 0.35f * Mathf.Sin(lt * 2f * Mathf.PI * f * 2.01f) + 0.12f * Mathf.Sin(lt * 2f * Mathf.PI * f * 3.03f)) * e;
            }
            return s * 0.5f;
        }

        static float Pad(float t, float[] notes, float len)
        {
            float s = 0f;
            foreach (var f in notes) s += Mathf.Sin(t * 2f * Mathf.PI * f) + 0.3f * Mathf.Sin(t * 2f * Mathf.PI * f * 1.003f);
            float e = Mathf.Clamp01(t / 0.3f) * Mathf.Clamp01((len - t) / 0.8f);
            return s / notes.Length * e;
        }

        delegate float Gen(float t, float noise);

        static AudioClip Make(float seconds, Gen g, float lowpass = 1f)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            var rnd = new System.Random(n);
            float lp = 0f, peak = 0.0001f;
            growlLp = growlBp1 = growlBp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float s = g(t, (float)rnd.NextDouble() * 2f - 1f);
                lp += (s - lp) * lowpass;
                data[i] = lp;
                peak = Mathf.Max(peak, Mathf.Abs(lp));
            }
            // soft limit and a short fade at the end, so nothing clicks
            float k = peak > 0.9f ? 0.9f / peak : 1f;
            int fade = Mathf.Min(n / 4, Rate / 50);
            for (int i = 0; i < n; i++)
            {
                float v = data[i] * k;
                if (i > n - fade) v *= (n - i) / (float)fade;
                data[i] = v;
            }
            var clip = AudioClip.Create("synth", n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
