using System.Collections.Generic;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>All sound is synthesised at start-up: no audio files. One-shots plus a looping dungeon drone.</summary>
    public class Sfx : MonoBehaviour
    {
        public static Sfx I;
        const int Rate = 44100;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        readonly List<AudioSource> voices = new List<AudioSource>();
        AudioSource drone;
        public bool on = true;
        float droneTarget = 0.22f;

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
            for (int i = 0; i < 10; i++)
            {
                var a = gameObject.AddComponent<AudioSource>();
                a.playOnAwake = false;
                voices.Add(a);
            }
            clips["click"] = Make(0.05f, (t, n) => Mathf.Sin(t * 2f * Mathf.PI * 1400f) * Env(t, 0.002f, 0.04f) * 0.35f);
            clips["card"] = Make(0.16f, (t, n) => n * Env(t, 0.005f, 0.12f) * 0.35f * Mathf.Clamp01(1f - t * 4f) + Mathf.Sin(t * 2f * Mathf.PI * (300f + 900f * t)) * Env(t, 0.003f, 0.08f) * 0.12f, lowpass: 0.35f);
            clips["place"] = Make(0.3f, (t, n) => (Mathf.Sin(t * 2f * Mathf.PI * 90f) * 0.8f + n * 0.4f) * Env(t, 0.002f, 0.22f) * 0.6f, lowpass: 0.15f);
            clips["undo"] = Make(0.15f, (t, n) => Mathf.Sin(t * 2f * Mathf.PI * (700f - 2000f * t)) * Env(t, 0.003f, 0.12f) * 0.25f);
            clips["step"] = Make(0.09f, (t, n) => n * Env(t, 0.001f, 0.06f) * 0.35f, lowpass: 0.12f);
            clips["hit"] = Make(0.22f, (t, n) => (n * 0.7f + Mathf.Sin(t * 2f * Mathf.PI * (180f - 300f * t)) * 0.8f) * Env(t, 0.001f, 0.16f) * 0.6f, lowpass: 0.3f);
            clips["slash"] = Make(0.18f, (t, n) => n * Env(t, 0.01f, 0.14f) * 0.5f, highpass: 0.6f);
            clips["hurt"] = Make(0.3f, (t, n) => (Saw(t * (140f - 120f * t)) * 0.5f + n * 0.3f) * Env(t, 0.002f, 0.25f) * 0.45f, lowpass: 0.25f);
            clips["die"] = Make(0.5f, (t, n) => (Saw(t * (110f - 150f * t)) * 0.6f + n * 0.3f) * Env(t, 0.005f, 0.45f) * 0.45f, lowpass: 0.2f);
            clips["coin"] = Make(0.35f, (t, n) => (Mathf.Sin(t * 2f * Mathf.PI * 1568f) * (t < 0.07f ? 1f : 0f) + Mathf.Sin(t * 2f * Mathf.PI * 2093f) * (t >= 0.07f ? 1f : 0f)) * Env(t, 0.002f, 0.3f) * 0.22f);
            clips["heal"] = Make(0.6f, (t, n) => (Mathf.Sin(t * 2f * Mathf.PI * (520f + 400f * t)) + Mathf.Sin(t * 2f * Mathf.PI * (780f + 600f * t)) * 0.5f) * Env(t, 0.05f, 0.5f) * 0.16f);
            clips["level"] = Make(0.9f, (t, n) => Arp(t, new[] { 523f, 659f, 784f, 1047f }, 0.12f) * Env(t, 0.005f, 0.85f) * 0.22f);
            clips["gear"] = Make(0.5f, (t, n) => (Mathf.Sin(t * 2f * Mathf.PI * 880f) + Mathf.Sin(t * 2f * Mathf.PI * 1320f) * 0.6f + Mathf.Sin(t * 2f * Mathf.PI * 1760f) * 0.3f) * Env(t, 0.002f, 0.45f) * 0.15f);
            clips["trap"] = Make(0.3f, (t, n) => (n * 0.6f + Saw(t * 60f) * 0.4f) * Env(t, 0.001f, 0.25f) * 0.5f, lowpass: 0.4f);
            clips["roar"] = Make(1.2f, (t, n) => (Saw(t * (70f + 20f * Mathf.Sin(t * 30f))) * 0.6f + n * 0.4f) * Env(t, 0.08f, 1.0f) * 0.5f, lowpass: 0.12f);
            clips["win"] = Make(1.6f, (t, n) => Arp(t, new[] { 392f, 523f, 659f, 784f, 1047f, 1319f }, 0.14f) * Env(t, 0.01f, 1.5f) * 0.22f);
            clips["lose"] = Make(1.6f, (t, n) => Arp(t, new[] { 392f, 349f, 311f, 262f }, 0.3f) * Env(t, 0.01f, 1.5f) * 0.22f, lowpass: 0.4f);
            clips["magic"] = Make(0.5f, (t, n) => Mathf.Sin(t * 2f * Mathf.PI * (300f + 1500f * t * t)) * Env(t, 0.01f, 0.45f) * 0.2f);
            clips["door"] = Make(0.7f, (t, n) => (n * 0.5f + Saw(t * 55f) * 0.3f) * Env(t, 0.02f, 0.6f) * 0.4f, lowpass: 0.08f);

            // drone: two detuned low saws and wind noise, looped
            drone = gameObject.AddComponent<AudioSource>();
            drone.clip = Make(6f, (t, n) =>
            {
                float s = Saw(t * 55f) * 0.25f + Saw(t * 55.4f) * 0.25f + Mathf.Sin(t * 2f * Mathf.PI * 82.4f) * 0.2f;
                float w = n * (0.25f + 0.2f * Mathf.Sin(t * 2f * Mathf.PI / 3f));
                return (s + w) * 0.5f;
            }, lowpass: 0.05f, loopFade: true);
            drone.loop = true;
            drone.volume = 0f;
            drone.Play();
        }

        void Update()
        {
            float target = on ? droneTarget : 0f;
            drone.volume = Mathf.MoveTowards(drone.volume, target, Time.unscaledDeltaTime * 0.3f);
        }

        public void Play(string name, float vol = 1f, float pitch = 1f)
        {
            if (!on || !clips.TryGetValue(name, out var clip)) return;
            foreach (var v in voices)
            {
                if (v.isPlaying) continue;
                v.pitch = pitch;
                v.PlayOneShot(clip, vol);
                return;
            }
            voices[0].Stop();
            voices[0].pitch = pitch;
            voices[0].PlayOneShot(clip, vol);
        }

        static float Env(float t, float attack, float decay)
        {
            if (t < attack) return t / attack;
            return Mathf.Exp(-(t - attack) / Mathf.Max(0.001f, decay) * 3f);
        }

        static float Saw(float phase) => 2f * (phase - Mathf.Floor(phase + 0.5f));

        static float Arp(float t, float[] notes, float step)
        {
            int i = Mathf.Min(notes.Length - 1, (int)(t / step));
            float lt = t - i * step;
            return (Mathf.Sin(t * 2f * Mathf.PI * notes[i]) + 0.3f * Mathf.Sin(t * 4f * Mathf.PI * notes[i])) * Mathf.Exp(-lt * 3f);
        }

        delegate float Gen(float t, float noise);

        static AudioClip Make(float seconds, Gen g, float lowpass = 1f, float highpass = 0f, bool loopFade = false)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            var rnd = new System.Random(n);
            float lp = 0f, hpPrev = 0f, hpOut = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float noise = (float)rnd.NextDouble() * 2f - 1f;
                float s = g(t, noise);
                // one-pole low pass, then optional high pass
                lp += (s - lp) * lowpass;
                float o = lp;
                if (highpass > 0f)
                {
                    hpOut = highpass * (hpOut + o - hpPrev);
                    hpPrev = o;
                    o = hpOut;
                }
                data[i] = Mathf.Clamp(o, -1f, 1f);
            }
            if (loopFade)
            {
                // crossfade the ends so the loop is seamless
                int f = Rate / 2;
                for (int i = 0; i < f; i++)
                {
                    float k = i / (float)f;
                    data[i] = data[i] * k + data[n - f + i] * (1f - k);
                }
                System.Array.Resize(ref data, n - f);
                n -= f;
            }
            var clip = AudioClip.Create("sfx", n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
