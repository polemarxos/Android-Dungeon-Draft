using System.Collections.Generic;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>
    /// Voice chat for Play together: push to talk (default) or open mic.
    /// Microphone -> 8 kHz mono -> IMA ADPCM (4 bit) frames of 80 ms -> r/CODE/v/PID ("seq|base64").
    /// Incoming frames go to a small jitter buffer per speaker and are mixed into one streaming AudioClip.
    /// Open mic only sends while you speak, and holds back while someone else is talking (no speaker echo).
    /// </summary>
    public partial class Game
    {
        public enum VoiceMode { Off, PushToTalk, Open }
        const int VRate = 8000, VFrame = 640;          // 80 ms frames

        VoiceMode voiceMode
        {
            get => (VoiceMode)PlayerPrefs.GetInt("dd_voice", (int)VoiceMode.PushToTalk);
            set { PlayerPrefs.SetInt("dd_voice", (int)value); PlayerPrefs.Save(); }
        }

        bool pttHeld, micOn;
        string micDevice;
        int micRate, micPos, voiceSeq;
        AudioClip micClip;
        readonly List<float> micBuf = new List<float>();
        float openHang, lastHeard, micStopAt = -1f;
        string voiceTopicSub;
        readonly Dictionary<string, float> speakingUntil = new Dictionary<string, float>();
        bool micAsked;

        // playback
        AudioSource voiceOut;
        readonly object vLock = new object();
        readonly Dictionary<string, Queue<float>> vIn = new Dictionary<string, Queue<float>>();
        readonly HashSet<string> vPrimed = new HashSet<string>();

        bool VoiceActive => (coop || coopLoop) && coopCode != null && cst != null && voiceMode != VoiceMode.Off;

        public bool Speaking(string pid) => speakingUntil.TryGetValue(pid, out float t) && Time.unscaledTime < t;
        bool MeTalking => micOn && (voiceMode == VoiceMode.PushToTalk ? pttHeld : Time.unscaledTime < openHang);

        void VoiceUpdate()
        {
            // the voice topic follows the room
            string want = VoiceActive && net != null ? CoopNet.Root + "r/" + coopCode + "/v/+" : null;
            if (want != voiceTopicSub && net != null)
            {
                if (voiceTopicSub != null) net.Unsubscribe(voiceTopicSub);
                if (want != null) net.Subscribe(want);
                voiceTopicSub = want;
            }
            if (!VoiceActive) { StopMic(); pttHeld = false; return; }
            AskMic();
            bool wantMic = voiceMode == VoiceMode.Open || pttHeld;
            if (wantMic) { micStopAt = -1f; StartMic(); }
            else if (micOn)
            {
                // keep the mic a moment after letting go, so the last word gets out
                if (micStopAt < 0f) micStopAt = Time.unscaledTime + 0.3f;
                else if (Time.unscaledTime > micStopAt) StopMic();
            }
            ReadMic();
        }

        void AskMic()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!micAsked && !UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
            {
                micAsked = true;
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
            }
#endif
        }

        void StartMic()
        {
            if (micOn) return;
            if (Microphone.devices == null || Microphone.devices.Length == 0) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone)) return;
#endif
            micDevice = Microphone.devices[0];
            Microphone.GetDeviceCaps(micDevice, out int minF, out int maxF);
            micRate = 16000;
            if (maxF > 0 && maxF < micRate) micRate = maxF;
            if (minF > micRate) micRate = minF;
            micClip = Microphone.Start(micDevice, true, 1, micRate);
            micPos = 0;
            micBuf.Clear();
            micOn = micClip != null;
        }

        void StopMic()
        {
            if (!micOn) return;
            try { Microphone.End(micDevice); } catch { }
            micOn = false;
            micClip = null;
        }

        float[] micTmp = new float[0];

        void ReadMic()
        {
            if (!micOn || micClip == null) return;
            int pos = Microphone.GetPosition(micDevice);
            if (pos < 0 || pos == micPos) return;
            int len = micClip.samples;
            int n = pos > micPos ? pos - micPos : len - micPos + pos;
            if (micTmp.Length < n) micTmp = new float[n];
            // read in up to two parts (the clip loops)
            int first = Mathf.Min(n, len - micPos);
            var a = new float[first];
            micClip.GetData(a, micPos);
            System.Array.Copy(a, 0, micTmp, 0, first);
            if (n > first) { var b = new float[n - first]; micClip.GetData(b, 0); System.Array.Copy(b, 0, micTmp, first, n - first); }
            micPos = pos;
            // down to 8 kHz by averaging
            float step = micRate / (float)VRate;
            for (float i = 0; i + step <= n; i += step)
            {
                int i0 = (int)i, i1 = Mathf.Min(n, (int)(i + step));
                float s = 0f; for (int k = i0; k < i1; k++) s += micTmp[k];
                micBuf.Add(s / Mathf.Max(1, i1 - i0));
            }
            while (micBuf.Count >= VFrame)
            {
                var frame = micBuf.GetRange(0, VFrame);
                micBuf.RemoveRange(0, VFrame);
                SendFrame(frame);
            }
        }

        void SendFrame(List<float> f)
        {
            float rms = 0f; foreach (var v in f) rms += v * v; rms = Mathf.Sqrt(rms / f.Count);
            float now = Time.unscaledTime;
            if (voiceMode == VoiceMode.Open)
            {
                bool othersTalking = now - lastHeard < 0.35f;          // half duplex: no echo through the speaker
                if (rms > 0.025f && !othersTalking) openHang = now + 0.5f;
                if (now > openHang) return;
            }
            else if (!pttHeld && micStopAt < 0f) return;
            // a little gain for quiet phone mics, soft clipped
            var pcm = new short[f.Count];
            for (int i = 0; i < f.Count; i++) { float v = f[i] * 2.2f; v = v / (1f + Mathf.Abs(v) * 0.4f); pcm[i] = (short)Mathf.Clamp(v * 32767f, -32767f, 32767f); }
            var bytes = Adpcm.Encode(pcm);
            speakingUntil[MyPid] = now + 0.25f;
            if (coopLoop || net == null || !net.Connected) return;
            net.Publish(CoopNet.Root + "r/" + coopCode + "/v/" + MyPid, (voiceSeq++) + "|" + System.Convert.ToBase64String(bytes));
        }

        /// <summary>A voice frame arrived (main thread).</summary>
        void OnVoice(string pid, string payload)
        {
            if (pid == MyPid || voiceMode == VoiceMode.Off) return;
            int bar = payload.IndexOf('|');
            if (bar < 0) return;
            byte[] data;
            try { data = System.Convert.FromBase64String(payload.Substring(bar + 1)); } catch { return; }
            var pcm = Adpcm.Decode(data);
            EnsureVoiceOut();
            lock (vLock)
            {
                if (!vIn.TryGetValue(pid, out var q)) { q = new Queue<float>(); vIn[pid] = q; }
                foreach (var s in pcm) q.Enqueue(s / 32768f);
                while (q.Count > VRate * 1.2f) q.Dequeue();               // never fall more than ~1 s behind
            }
            speakingUntil[pid] = Time.unscaledTime + 0.3f;
            lastHeard = Time.unscaledTime;
        }

        /// <summary>On quit: stop the microphone and the streamed voice output (its callback runs on the audio thread).</summary>
        void VoiceShutdown()
        {
            StopMic();
            if (voiceOut != null)
            {
                voiceOut.Stop();
                var c = voiceOut.clip;
                voiceOut.clip = null;
                if (c != null) Destroy(c);
            }
        }

        void EnsureVoiceOut()
        {
            if (voiceOut != null) return;
            var go = new GameObject("Voice");
            go.transform.SetParent(transform, false);
            voiceOut = go.AddComponent<AudioSource>();
            voiceOut.clip = AudioClip.Create("voice", VRate * 2, 1, VRate, true, OnVoicePcm);
            voiceOut.loop = true;
            voiceOut.spatialBlend = 0f;
            voiceOut.volume = 1f;
            voiceOut.Play();
        }

        /// <summary>Audio thread: mixes every speaker's buffered voice (each starts after 160 ms of buffer).</summary>
        void OnVoicePcm(float[] data)
        {
            lock (vLock)
            {
                for (int i = 0; i < data.Length; i++)
                {
                    float s = 0f;
                    foreach (var kv in vIn)
                    {
                        var q = kv.Value;
                        if (!vPrimed.Contains(kv.Key)) { if (q.Count >= VRate * 0.16f) vPrimed.Add(kv.Key); else continue; }
                        if (q.Count > 0) s += q.Dequeue(); else vPrimed.Remove(kv.Key);
                    }
                    data[i] = Mathf.Clamp(s, -1f, 1f);
                }
            }
        }

        // ---------------------------------------------------------------- UI
        Rect VoiceButtonRect => new Rect(1.5f * U, Screen.height * 0.5f - 6f * U, 12f * U, 12f * U);

        bool OverVoiceButton(Vector2 gui) => VoiceActive && (scr == Scr.Build || scr == Scr.Walk || scr == Scr.Reward || scr == Scr.Camp || scr == Scr.Room) && VoiceButtonRect.Contains(gui);

        /// <summary>The mic button: low-key at the left edge, halfway up; lights up while you're heard.</summary>
        void DrawVoiceButton()
        {
            if (!VoiceActive || !(scr == Scr.Build || scr == Scr.Walk || scr == Scr.Reward || scr == Scr.Camp || scr == Scr.Room)) return;
            Rect r = VoiceButtonRect;
            var e = Event.current;
            if (voiceMode == VoiceMode.PushToTalk)
            {
                if (e.type == EventType.MouseDown && r.Contains(e.mousePosition)) { pttHeld = true; e.Use(); }
                if (e.type == EventType.MouseUp && pttHeld) { pttHeld = false; e.Use(); }
                if (!Input.GetMouseButton(0) && Input.touchCount == 0) pttHeld = false;
            }
            else if (e.type == EventType.MouseUp && r.Contains(e.mousePosition))
            {
                // open mic: a tap mutes / unmutes
                voiceMode = VoiceMode.PushToTalk;
                Toast("Voice: push to talk");
                e.Use();
            }
            bool live = MeTalking;
            float a = live ? 0.95f : pttHeld ? 0.8f : 0.32f;
            var col = live ? new Color(0.35f, 1f, 0.55f, a) : new Color(1f, 1f, 1f, a);
            RR(r, new Color(0.05f, 0.05f, 0.07f, a * 0.8f), 6f);
            RRLine(r, col, Mathf.Max(1f, U * 0.3f), 6f);
            // a simple microphone: capsule, stand, base
            float cx = r.center.x, cy = r.center.y, s = r.width / 12f;
            RR(new Rect(cx - 1.4f * s, cy - 3.6f * s, 2.8f * s, 4.6f * s), col, 1.4f * s / U);
            Fill(new Rect(cx - 2.6f * s, cy + 0.6f * s, 0.5f * s, 1.3f * s), col);
            Fill(new Rect(cx + 2.1f * s, cy + 0.6f * s, 0.5f * s, 1.3f * s), col);
            Fill(new Rect(cx - 2.6f * s, cy + 1.9f * s, 5.2f * s, 0.5f * s), col);
            Fill(new Rect(cx - 0.25f * s, cy + 2.4f * s, 0.5f * s, 1.2f * s), col);
            Fill(new Rect(cx - 1.4f * s, cy + 3.5f * s, 2.8f * s, 0.5f * s), col);
            if (voiceMode == VoiceMode.Open) Txt(new Rect(r.x, r.yMax + 0.3f * U, r.width, 3.5f * U), "open", 2f, new Color(1, 1, 1, a), TextAnchor.UpperCenter, fBold, false);
        }

        string VoiceModeName => voiceMode == VoiceMode.Off ? "Voice: off" : voiceMode == VoiceMode.Open ? "Voice: open mic" : "Voice: push to talk";
        void CycleVoice() { voiceMode = voiceMode == VoiceMode.PushToTalk ? VoiceMode.Open : voiceMode == VoiceMode.Open ? VoiceMode.Off : VoiceMode.PushToTalk; pttHeld = false; }
    }

    /// <summary>IMA ADPCM, 4 bits a sample. Frame = [predictor lo, hi, index] + packed nibbles.</summary>
    public static class Adpcm
    {
        static readonly int[] Steps = {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143,
            157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552,
            1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487,
            12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767 };
        static readonly int[] Index = { -1, -1, -1, -1, 2, 4, 6, 8, -1, -1, -1, -1, 2, 4, 6, 8 };

        public static byte[] Encode(short[] pcm)
        {
            var o = new byte[3 + (pcm.Length + 1) / 2];
            int pred = pcm.Length > 0 ? pcm[0] : 0, idx = 0;
            o[0] = (byte)(pred & 0xFF); o[1] = (byte)((pred >> 8) & 0xFF); o[2] = 0;
            for (int i = 0; i < pcm.Length; i++)
            {
                int step = Steps[idx], diff = pcm[i] - pred, code = 0;
                if (diff < 0) { code = 8; diff = -diff; }
                int delta = step >> 3;
                if (diff >= step) { code |= 4; diff -= step; delta += step; }
                step >>= 1; if (diff >= step) { code |= 2; diff -= step; delta += step; }
                step >>= 1; if (diff >= step) { code |= 1; delta += step; }
                pred += (code & 8) != 0 ? -delta : delta;
                pred = Mathf.Clamp(pred, -32768, 32767);
                idx = Mathf.Clamp(idx + Index[code], 0, 88);
                if ((i & 1) == 0) o[3 + i / 2] = (byte)code; else o[3 + i / 2] |= (byte)(code << 4);
            }
            return o;
        }

        public static short[] Decode(byte[] d)
        {
            if (d == null || d.Length < 3) return new short[0];
            int n = (d.Length - 3) * 2;
            var o = new short[n];
            int pred = (short)(d[0] | (d[1] << 8)), idx = Mathf.Clamp(d[2], 0, 88);
            for (int i = 0; i < n; i++)
            {
                int code = (i & 1) == 0 ? d[3 + i / 2] & 0xF : d[3 + i / 2] >> 4;
                int step = Steps[idx], delta = step >> 3;
                if ((code & 4) != 0) delta += step;
                if ((code & 2) != 0) delta += step >> 1;
                if ((code & 1) != 0) delta += step >> 2;
                pred += (code & 8) != 0 ? -delta : delta;
                pred = Mathf.Clamp(pred, -32768, 32767);
                idx = Mathf.Clamp(idx + Index[code], 0, 88);
                o[i] = (short)pred;
            }
            return o;
        }
    }
}
