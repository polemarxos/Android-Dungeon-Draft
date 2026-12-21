using System.Collections.Generic;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>All 2D interface, drawn with IMGUI on top of the 3D dungeon. Units: U = 1% of the content width.</summary>
    public partial class Game
    {
        Font fTitle, fBody, fBold;
        Texture2D tWhite, tGradV, tVignette, tGlowDot;
        readonly Dictionary<long, GUIStyle> styles = new Dictionary<long, GUIStyle>();

        static readonly Color Ink = Pal.H("F3EBDD");
        static readonly Color Dim = Pal.H("C9C1D4");      // hints: bright enough to read on the dark panels
        static readonly Color GoldC = Pal.H("F2C14E");
        static readonly Color PanelC = new Color(0.07f, 0.06f, 0.09f, 0.92f);
        static readonly Color Edge = Pal.H("6A5A3A");
        static readonly Color Accent = Pal.H("E8A23A");
        static readonly Color Red = Pal.H("E04848");
        static readonly Color Green = Pal.H("4CC070");

        float U, X0, CW, Top, Bot;
        float listDrag; bool listDragging; float listScroll; Vector2 listPress;
        bool blockBase;   // true while a popup is open and the screen underneath is drawn: its buttons must not take taps

        bool Hit(Rect r)
        {
            if (blockBase || listDragging) return false;
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        void InitUI()
        {
            fTitle = Resources.Load<Font>("Fonts/Cinzel-Bold");
            fBody = Resources.Load<Font>("Fonts/AlegreyaSans-Medium");
            fBold = Resources.Load<Font>("Fonts/AlegreyaSans-Bold");
            tWhite = Texture2D.whiteTexture;
            tGradV = new Texture2D(1, 64) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++) tGradV.SetPixel(0, y, new Color(1, 1, 1, y / 63f));
            tGradV.Apply();
            tVignette = new Texture2D(64, 64) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float dx = (x - 31.5f) / 32f, dy = (y - 31.5f) / 32f;
                    float d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy);
                    tVignette.SetPixel(x, y, new Color(0, 0, 0, Mathf.Clamp01((d - 0.55f) * 1.4f) * 0.85f));
                }
            tVignette.Apply();
            tGlowDot = new Texture2D(32, 32) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float d = new Vector2(x - 15.5f, y - 15.5f).magnitude / 16f;
                    tGlowDot.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d)));
                }
            tGlowDot.Apply();
        }

        void Layout()
        {
            float w = Mathf.Min(Screen.width, Screen.height * 0.6f);
            U = w / 100f;
            CW = w;
            X0 = (Screen.width - w) * 0.5f;
            var sa = Screen.safeArea;
            Top = Screen.height - sa.yMax;
            Bot = sa.y;
        }

        /// <summary>GUI y where the 3D board area starts (below the HUD).</summary>
        float HudBottom()
        {
            Layout();
            switch (scr)
            {
                case Scr.Title: case Scr.Heroes: case Scr.Unlocks: case Scr.Book: case Scr.Lobby: case Scr.Room: return Top + 36f * U;
                case Scr.Build: return Top + (coop ? 34f : 25f) * U;
                case Scr.Walk: return Top + (coop ? 28f : 19f) * U;
                default: return Top + 19f * U;
            }
        }

        /// <summary>GUI y where the 3D board area ends.</summary>
        float BoardBottomGui()
        {
            Layout();
            switch (scr)
            {
                case Scr.Title: return Screen.height - Bot - 82f * U;
                case Scr.Heroes: case Scr.Unlocks: case Scr.Book: case Scr.Lobby: case Scr.Room: return Screen.height - Bot - 60f * U;
                case Scr.Build: return Screen.height - Bot - 60f * U;
                case Scr.Walk: case Scr.End: return Screen.height - Bot - 16f * U;
                default: return Top + 19f * U + CampSceneH();
            }
        }

        float BoardBottom() => Screen.height - BoardBottomGui();

        float CampSceneH()
        {
            float avail = (Screen.height - Top - Bot) / U - 19f;
            return Mathf.Clamp(avail - 178f, 0f, 30f) * U;
        }

        // ---------------------------------------------------------------- primitives
        GUIStyle St(Font f, float sizeU, TextAnchor a, bool wrap = true)
        {
            // readability: small text grows most (tiny labels were hard to read on phones), big titles barely change
            float k = sizeU < 2.4f ? 1.22f : sizeU < 3.2f ? 1.15f : sizeU < 4.5f ? 1.07f : 1.03f;
            int size = Mathf.Max(11, Mathf.RoundToInt(sizeU * k * U));
            long key = ((long)(f != null ? f.GetInstanceID() & 0xFFFF : 0) << 32) | ((long)size << 8) | ((long)a << 1) | (wrap ? 1L : 0L);
            if (!styles.TryGetValue(key, out var s))
            {
                s = new GUIStyle(GUI.skin.label) { font = f, fontSize = size, alignment = a, wordWrap = wrap, richText = false, clipping = TextClipping.Overflow, padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0) };
                styles[key] = s;
            }
            return s;
        }

        void Txt(Rect r, string s, float sizeU, Color c, TextAnchor a = TextAnchor.MiddleCenter, Font f = null, bool shadow = true, bool wrap = true)
        {
            var st = St(f ?? fBody, sizeU, a, wrap);
            if (shadow)
            {
                // a soft dark edge all round (not just one drop shadow), so text reads over the bright 3D board too
                st.normal.textColor = new Color(0, 0, 0, c.a * 0.55f);
                float o = Mathf.Max(1f, U * 0.18f);
                GUI.Label(new Rect(r.x - o, r.y, r.width, r.height), s, st);
                GUI.Label(new Rect(r.x + o, r.y, r.width, r.height), s, st);
                GUI.Label(new Rect(r.x, r.y - o, r.width, r.height), s, st);
                st.normal.textColor = new Color(0, 0, 0, c.a * 0.85f);
                GUI.Label(new Rect(r.x + U * 0.22f, r.y + U * 0.3f, r.width, r.height), s, st);
            }
            st.normal.textColor = c;
            GUI.Label(r, s, st);
        }

        float TextW(string s, float sizeU, Font f) => St(f, sizeU, TextAnchor.MiddleCenter, false).CalcSize(new GUIContent(s)).x;

        /// <summary>Single line that shrinks to fit; a long two-word name goes on two lines instead of getting tiny.</summary>
        void FitTxt(Rect r, string s, float maxU, Color c, Font f)
        {
            float w = TextW(s, maxU, f);
            float size = w > r.width ? maxU * r.width / w : maxU;
            size = Mathf.Min(size, r.height / U * 0.8f);
            int sp = s.IndexOf(' ');
            if (size < maxU * 0.8f && sp > 0)
            {
                // split at the space nearest the middle
                int best = sp;
                for (int i = 0; i < s.Length; i++) if (s[i] == ' ' && Mathf.Abs(i - s.Length / 2) < Mathf.Abs(best - s.Length / 2)) best = i;
                string a = s.Substring(0, best), b = s.Substring(best + 1);
                float lw = Mathf.Max(TextW(a, maxU, f), TextW(b, maxU, f));
                float s2 = Mathf.Min(maxU * 0.92f, maxU * r.width / lw, r.height / U * 0.44f);
                if (s2 > size)
                {
                    float lh = r.height * 0.5f;
                    Txt(new Rect(r.x, r.y + r.height * 0.04f, r.width, lh), a, s2, c, TextAnchor.MiddleCenter, f, true, false);
                    Txt(new Rect(r.x, r.y + lh - r.height * 0.04f, r.width, lh), b, s2, c, TextAnchor.MiddleCenter, f, true, false);
                    return;
                }
            }
            Txt(r, s, size, c, TextAnchor.MiddleCenter, f, true, false);
        }

        void RR(Rect r, Color c, float radU = 1.5f) => GUI.DrawTexture(r, tWhite, ScaleMode.StretchToFill, true, 0, c, 0, radU * U);
        void RRLine(Rect r, Color c, float widthPx, float radU = 1.5f) => GUI.DrawTexture(r, tWhite, ScaleMode.StretchToFill, true, 0, c, widthPx, radU * U);
        void Fill(Rect r, Color c) => GUI.DrawTexture(r, tWhite, ScaleMode.StretchToFill, true, 0, c, 0, 0);
        void Ico(Rect r, string name, Color c) => GUI.DrawTexture(r, Icons.Get(name), ScaleMode.ScaleToFit, true, 0, c, 0, 0);

        void Panel(Rect r, float alpha = 1f)
        {
            RR(new Rect(r.x + U * 0.4f, r.y + U * 0.6f, r.width, r.height), new Color(0, 0, 0, 0.45f * alpha), 2.2f);
            RR(r, new Color(PanelC.r, PanelC.g, PanelC.b, PanelC.a * alpha), 2.2f);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, Mathf.Min(r.height, 10f * U)), tGradV, ScaleMode.StretchToFill, true, 0, new Color(1, 0.85f, 0.6f, 0.05f * alpha), 0, 2.2f * U);
            RRLine(r, new Color(Edge.r, Edge.g, Edge.b, 0.8f * alpha), Mathf.Max(1f, U * 0.25f), 2.2f);
        }

        enum Btn { Normal, Primary, Danger, Ghost }

        int sliderId = -1;
        /// <summary>A volume slider: label on the left, a track with a knob, the percent on the right. Drag or tap the track.</summary>
        float Slider(int id, Rect r, string label, float v)
        {
            float lw = r.width * 0.3f, pw = r.width * 0.16f;
            Txt(new Rect(r.x, r.y, lw, r.height), label, 3.2f, Ink, TextAnchor.MiddleLeft, fBold);
            Rect tr = new Rect(r.x + lw, r.y, r.width - lw - pw, r.height);
            float th = 1.4f * U, cy = tr.center.y;
            RR(new Rect(tr.x, cy - th / 2f, tr.width, th), Pal.H("2E2838"), 0.7f);
            RR(new Rect(tr.x, cy - th / 2f, tr.width * v, th), Pal.H("B8741E"), 0.7f);
            float kr = 2.6f * U;
            Rect knob = new Rect(tr.x + tr.width * v - kr, cy - kr, kr * 2f, kr * 2f);
            RR(new Rect(knob.x, knob.y + U * 0.4f, knob.width, knob.height), new Color(0, 0, 0, 0.5f), 2.6f);
            RR(knob, sliderId == id ? Pal.H("FFE08A") : Pal.H("F2C14E"), 2.6f);
            Txt(new Rect(tr.xMax, r.y, pw, r.height), Mathf.RoundToInt(v * 100f) + "%", 3f, Dim, TextAnchor.MiddleRight, fBody);
            var e = Event.current;
            Rect grab = new Rect(tr.x - kr, r.y, tr.width + kr * 2f, r.height);
            if (e.type == EventType.MouseDown && grab.Contains(e.mousePosition)) { sliderId = id; }
            if (sliderId == id && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag))
            { v = Mathf.Clamp01((e.mousePosition.x - tr.x) / tr.width); v = Mathf.Round(v * 20f) / 20f; e.Use(); }
            if (sliderId == id && e.type == EventType.MouseUp) { sliderId = -1; e.Use(); sfx.Play("click", 0.8f); }
            return v;
        }

        bool Button(Rect r, string label, Btn kind = Btn.Normal, bool enabled = true, float sizeU = 3.6f)
        {
            bool hot = enabled && r.Contains(Event.current.mousePosition) && Input.GetMouseButton(0);
            Color bg, fg = Ink, line;
            switch (kind)
            {
                case Btn.Primary: bg = Pal.H("B8741E"); line = Pal.H("F2C14E"); fg = Pal.H("1A1206"); break;
                case Btn.Danger: bg = Pal.H("7A2626"); line = Pal.H("D05050"); break;
                case Btn.Ghost: bg = new Color(1, 1, 1, 0.06f); line = new Color(1, 1, 1, 0.2f); break;
                default: bg = Pal.H("2E2838"); line = Pal.H("6A5A7A"); break;
            }
            if (!enabled) { bg = Pal.H("26222C"); line = Pal.H("3A3444"); fg = Pal.H("6E6878"); }
            Rect d = hot ? new Rect(r.x, r.y + U * 0.3f, r.width, r.height) : r;
            if (!hot) RR(new Rect(r.x, r.y + U * 0.5f, r.width, r.height), new Color(0, 0, 0, 0.5f), 1.8f);
            RR(d, bg, 1.8f);
            if (kind == Btn.Primary && enabled) GUI.DrawTexture(new Rect(d.x, d.y, d.width, d.height * 0.55f), tGradV, ScaleMode.StretchToFill, true, 0, new Color(1, 0.9f, 0.6f, 0.35f), 0, 1.8f * U);
            RRLine(d, line, Mathf.Max(1f, U * 0.3f), 1.8f);
            Txt(d, label, sizeU, fg, TextAnchor.MiddleCenter, kind == Btn.Primary ? fTitle : fBold, kind != Btn.Primary);
            if (!enabled || listDragging) { Hit(r); return false; }
            if (Hit(r)) { sfx.Play("click", 0.7f); return true; }
            return false;
        }

        void Bar(Rect r, float frac, Color c, Color back)
        {
            RR(r, back, r.height / U * 0.5f);
            if (frac > 0.001f) RR(new Rect(r.x, r.y, Mathf.Max(r.height, r.width * Mathf.Clamp01(frac)), r.height), c, r.height / U * 0.5f);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, r.height * 0.5f), tGradV, ScaleMode.StretchToFill, true, 0, new Color(1, 1, 1, 0.15f), 0, r.height * 0.5f);
        }

        // ---------------------------------------------------------------- hold a card to zoom
        readonly List<(Rect r, string id)> zoomables = new List<(Rect, string)>();
        string zoomCard, zPressCard;
        Vector2 zPress;
        float zTime;
        bool zoomUsed;
        bool zoomPinned;                    // screenshot tour: keep a zoom open without a finger

        void ZoomUpdate()
        {
            Vector2 gui = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            if (Input.GetMouseButtonDown(0))
            {
                zoomUsed = false;
                zPress = gui; zTime = Time.unscaledTime; zPressCard = null;
                for (int i = zoomables.Count - 1; i >= 0; i--) if (zoomables[i].r.Contains(gui)) { zPressCard = zoomables[i].id; break; }
            }
            if (Input.GetMouseButton(0))
            {
                if (zPressCard != null && zoomCard == null && !dragging)
                {
                    if ((gui - zPress).magnitude > U * 2.5f) zPressCard = null;
                    else if (Time.unscaledTime - zTime > 0.42f) { zoomCard = zPressCard; zoomUsed = true; sfx.Play("card", 0.5f, 0.8f); }
                }
            }
            else if (!zoomPinned) { zoomCard = null; zPressCard = null; }
        }

        /// <summary>The held card, big, with everything about it.</summary>
        class RoomGhost { public string id; public Vector2 at; public bool ok, over; public string why; }
        RoomGhost pendingRoomGhost;

        /// <summary>The card of a placed room being dragged back to the hand, under the finger, with a short line about what happens.</summary>
        void DrawRoomGhost()
        {
            var g = pendingRoomGhost;
            if (g == null || !roomDragging || !Db.Cards.ContainsKey(g.id ?? "")) return;
            float w = 17f * U, h = w * 1.45f;
            Rect r = new Rect(g.at.x - w / 2f, g.at.y - h * 0.75f, w, h);
            GUI.color = new Color(1f, 1f, 1f, g.ok ? 0.95f : 0.6f);
            CardFace(r, Db.Cards[g.id], true);
            GUI.color = Color.white;
            string line = !g.ok ? (string.IsNullOrEmpty(g.why) ? "Can't take this back" : g.why) : g.over ? "Let go to take it back" : "Drop it in your hand to take it back";
            Rect lr = new Rect(Mathf.Clamp(g.at.x - 27f * U, X0, X0 + CW - 54f * U), r.y - 7.5f * U, 54f * U, 6f * U);
            Color edge = g.ok ? Pal.H("7FC4FF") : Pal.H("FF6A5C");
            RR(lr, g.ok ? new Color(0.05f, 0.14f, 0.26f, 0.92f) : new Color(0.28f, 0.06f, 0.05f, 0.92f), 1.4f);
            RRLine(lr, edge, Mathf.Max(1f, U * 0.3f), 1.4f);
            FitTxt(lr, line, 2.8f, g.ok ? Pal.H("BFE2FF") : Pal.H("FFB0A6"), fBold);
        }

        void DrawZoom()
        {
            if (zoomCard == null || !Db.Cards.TryGetValue(zoomCard, out var c)) return;
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.72f));
            float w = 52f * U, h = w * 1.55f;
            Rect r = new Rect(X0 + (CW - w) * 0.5f, Mathf.Max(Top + 6f * U, Screen.height * 0.5f - h * 0.75f), w, h);
            CardFace(r, c, false);
            float y = r.yMax + 2.5f * U;
            Rect p = new Rect(X0 + 6f * U, y, CW - 12f * U, 30f * U);
            Panel(p);
            float ty = p.y + 2f * U;
            Txt(new Rect(p.x + 3f * U, ty, p.width - 6f * U, 5f * U), Db.TypeName(c.type) + (c.cost > 0 ? "   ·   Danger " + c.cost : "") + (c.mon != null && c.mon.undead ? "   ·   Undead" : ""), 3f, GoldC, TextAnchor.MiddleLeft, fBold, false);
            ty += 6f * U;
            Txt(new Rect(p.x + 3f * U, ty, p.width - 6f * U, 9f * U), c.text, 3f, Ink, TextAnchor.UpperLeft, fBody);
            ty += 10f * U;
            string help = Board.ComboHelp(c);
            if (help != null) Txt(new Rect(p.x + 3f * U, ty, p.width - 6f * U, 9f * U), help, 2.7f, Pal.H("8FD0FF"), TextAnchor.UpperLeft, fBold);
            Txt(new Rect(X0, p.yMax + 1.5f * U, CW, 5f * U), "Let go to close", 2.4f, Dim, TextAnchor.MiddleCenter, fBody, false);
        }

        // ---------------------------------------------------------------- cards
        void CardFace(Rect r, CardDef c, bool selected, float alpha = 1f, bool details = false)
        {
            float k = r.width / (16f * U);
            Color type = Db.TypeColor(c.type);
            if (alpha > 0.5f) zoomables.Add((r, c.id));
            RR(new Rect(r.x + U * 0.5f * k, r.y + U * 0.9f * k, r.width, r.height), new Color(0, 0, 0, 0.55f * alpha), 1.6f * k);
            RR(r, new Color(0.11f, 0.09f, 0.13f, alpha), 1.6f * k);
            // header band in the type colour: the name on one line, the danger cost in the corner
            float headH = r.height * 0.19f;
            Rect head = new Rect(r.x, r.y, r.width, headH);
            RR(head, new Color(type.r * 0.6f, type.g * 0.6f, type.b * 0.6f, alpha), 1.6f * k);
            Fill(new Rect(head.x, head.yMax - head.height * 0.35f, head.width, head.height * 0.35f), new Color(type.r * 0.6f, type.g * 0.6f, type.b * 0.6f, alpha));
            float pad = 0.9f * U * k;
            FitTxt(new Rect(head.x + pad * 0.6f, head.y + headH * 0.05f, head.width - pad * 1.2f, headH * 0.92f), c.name.ToUpperInvariant(), 3.1f * k, new Color(1, 0.98f, 0.92f, alpha), fTitle);
            // the room picture, with the danger cost in its top-right corner (combo tags sit at its bottom)
            Rect art = new Rect(r.x + pad, head.yMax + pad * 0.5f, r.width - pad * 2f, r.height - headH - r.height * 0.2f - pad);
            if (dio.cardArt.TryGetValue(c.id, out var tex) && tex != null)
                GUI.DrawTexture(art, tex, ScaleMode.ScaleAndCrop, false, 0, new Color(1, 1, 1, alpha), 0, 1f * U * k);
            if (c.cost > 0)
            {
                float ds = 4.6f * U * k;
                Rect dr = new Rect(art.xMax - ds - U * 0.3f * k, art.y + U * 0.3f * k, ds, ds * 0.8f);
                RR(dr, new Color(0.12f, 0.02f, 0.02f, 0.9f * alpha), 1.4f * k);
                Ico(new Rect(dr.x + dr.width * 0.04f, dr.y + dr.height * 0.14f, dr.height * 0.72f, dr.height * 0.72f), "skull", new Color(1, 1, 1, alpha));
                Txt(new Rect(dr.x + dr.width * 0.48f, dr.y, dr.width * 0.5f, dr.height), c.cost.ToString(), 2.7f * k, new Color(1f, 0.62f, 0.56f, alpha), TextAnchor.MiddleCenter, fBold, false);
            }
            // footer: big numbers for monsters, the type for the rest
            Rect foot = new Rect(r.x + pad, art.yMax + U * 0.2f * k, r.width - pad * 2f, r.yMax - art.yMax - U * 0.5f * k);
            var light = new Color(type.r * 0.45f + 0.55f, type.g * 0.45f + 0.55f, type.b * 0.45f + 0.55f, alpha);
            if (c.mon != null)
            {
                float ih = foot.height * 0.72f, x = foot.x, cy = foot.center.y;
                string cnt = c.mon.count > 1 ? c.mon.count + "×" : "";
                if (cnt.Length > 0) { Txt(new Rect(x, foot.y, 4f * U * k, foot.height), cnt, 2.6f * k, light, TextAnchor.MiddleLeft, fBold, false); x += 3.6f * U * k; }
                float half = (foot.xMax - x) / 2f;
                Ico(new Rect(x, cy - ih / 2f, ih, ih), "heart", new Color(1, 1, 1, alpha));
                Txt(new Rect(x + ih * 1.05f, foot.y, half - ih, foot.height), c.mon.hp.ToString(), 2.8f * k, new Color(1, 0.97f, 0.92f, alpha), TextAnchor.MiddleLeft, fBold, false);
                Ico(new Rect(x + half, cy - ih / 2f, ih, ih), "atk", new Color(1, 1, 1, alpha));
                Txt(new Rect(x + half + ih * 1.05f, foot.y, half - ih, foot.height), c.mon.atk.ToString(), 2.8f * k, new Color(1, 0.97f, 0.92f, alpha), TextAnchor.MiddleLeft, fBold, false);
            }
            else Txt(foot, Db.TypeName(c.type), 2.6f * k, light, TextAnchor.MiddleCenter, fBold, false);
            if (details)
            {
                Rect dt = new Rect(r.x + pad, r.yMax + U * 1f, r.width - pad * 2f, 14f * U);
                Txt(dt, c.text, 2.6f, Dim, TextAnchor.UpperCenter, fBody, false);
            }
            CardFrame(r, type, selected, alpha, k);
        }

        /// <summary>The card's border in the chosen frame style (cosmetic). The type colour stays in the header band.</summary>
        void CardFrame(Rect r, Color type, bool selected, float alpha, float k)
        {
            float thin = Mathf.Max(1f, U * 0.45f);
            if (selected) { RRLine(r, GoldC, U * 0.7f, 1.6f * k); return; }
            var cos = Db.Cos(meta != null ? meta.frame : null);
            string id = cos != null ? cos.id : "frame_plain";
            if (id == "frame_plain") { RRLine(r, new Color(type.r, type.g, type.b, 0.85f * alpha), thin, 1.6f * k); return; }
            Color outer = cos.a, inner = cos.b;
            outer.a = alpha; inner.a = alpha * 0.9f;
            if (id == "frame_arcane" || id == "frame_infernal")
                GUI.DrawTexture(new Rect(r.x - r.width * 0.06f, r.y - r.width * 0.06f, r.width * 1.12f, r.height + r.width * 0.12f), tGlowDot, ScaleMode.StretchToFill, true, 0, new Color(outer.r, outer.g, outer.b, 0.22f * alpha), 0, 0);
            RRLine(r, outer, Mathf.Max(2f, U * 0.55f * k), 1.6f * k);
            float ins = U * 0.75f * k;
            RRLine(new Rect(r.x + ins, r.y + ins, r.width - ins * 2f, r.height - ins * 2f), inner, thin, 1.2f * k);
            // corner studs
            float st = U * 1.1f * k;
            foreach (var c in new[] { new Vector2(r.x, r.y), new Vector2(r.xMax, r.y), new Vector2(r.x, r.yMax), new Vector2(r.xMax, r.yMax) })
                RR(new Rect(c.x - st * 0.5f, c.y - st * 0.5f, st, st), outer, st * 0.5f / U);
        }

        void DrawFlash()
        {
            if (flashT <= 0f) return;
            flashT = Mathf.Max(0f, flashT - Time.unscaledDeltaTime * 3.5f);
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(flashCol.r, flashCol.g, flashCol.b, flashCol.a * flashT));
        }

        // ---------------------------------------------------------------- OnGUI
        void OnGUI()
        {
            if (soakFast) return;
            Layout();
            if (Event.current.type == EventType.Repaint) zoomables.Clear();
            // lifting the finger after a zoom is not a tap
            if ((zoomUsed || zoomCard != null) && (Event.current.type == EventType.MouseUp || Event.current.type == EventType.MouseDown && zoomCard != null)) Event.current.Use();
            GUI.depth = 0;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), tVignette, ScaleMode.StretchToFill, true);
            blockBase = OverlayOpen || shopPop >= 0 || shopCardPop >= 0 || newRunConfirm;

            switch (scr)
            {
                case Scr.Title: DrawTitle(); break;
                case Scr.Heroes: DrawHeroes(); break;
                case Scr.Unlocks: DrawUnlocks(); break;
                case Scr.Build: DrawWorldLabels(); DrawHud(); DrawBuild(); break;
                case Scr.Walk: DrawWorldLabels(); DrawFlash(); DrawHud(); DrawWalk(); break;
                case Scr.Reward: DrawHud(); DrawReward(); break;
                case Scr.Camp: DrawHud(); DrawCamp(); break;
                case Scr.End: DrawEnd(); break;
                case Scr.Book: DrawBook(); break;
                case Scr.Lobby: DrawLobby(); break;
                case Scr.Room: DrawRoom(); break;
            }
            if (coop && (scr == Scr.Build || scr == Scr.Walk)) DrawPartyStrip(scr == Scr.Build ? Top + 25.5f * U : Top + 19.5f * U);
            DrawVoiceButton();
            blockBase = false;
            DrawFloaters();
            DrawBanner();
            if (deckView) DrawDeck();
            if (gearPopPack >= 0 || gearPopSlot >= 0) DrawGearPop();
            if (confirmQuit) DrawMenu();
            if (updateOpen && scr == Scr.Title && !settings && !help) DrawUpdate();
            if (settings) { if (cloudOpen) DrawCloud(); else DrawSettings(); }
            if (help) DrawHelp();
            DrawRoomGhost();
            DrawZoom();
            if (toastT > 0f && !string.IsNullOrEmpty(toast))
            {
                float a = Mathf.Clamp01(toastT * 2f);
                var st = St(fBold, 3.2f, TextAnchor.MiddleCenter, false);
                float w = Mathf.Min(CW - 8f * U, st.CalcSize(new GUIContent(toast)).x + 8f * U);
                Rect r = new Rect(Screen.width * 0.5f - w * 0.5f, BoardBottomGui() - 9f * U, w, 7f * U);
                RR(r, new Color(0.05f, 0.04f, 0.06f, 0.92f * a), 3.5f);
                RRLine(r, new Color(GoldC.r, GoldC.g, GoldC.b, 0.6f * a), Mathf.Max(1f, U * 0.25f), 3.5f);
                Txt(r, toast, 3.2f, new Color(Ink.r, Ink.g, Ink.b, a), TextAnchor.MiddleCenter, fBold);
            }
        }

        void DrawFloaters()
        {
            foreach (var f in floaters)
            {
                var p = dio.WorldToGui(f.world, out bool vis);
                if (!vis) continue;
                float k = f.t / f.life;
                float a = k < 0.7f ? 1f : 1f - (k - 0.7f) / 0.3f;
                float rise = (1f - Mathf.Pow(1f - Mathf.Min(1f, k * 1.5f), 2f)) * 7f * U;
                float pop = f.t < 0.12f ? Mathf.Lerp(1.5f, 1f, f.t / 0.12f) : 1f;
                float size = (f.big ? 4.6f : 3.5f) * f.size * pop;
                // long texts (item names) shrink to fit and stay on screen
                float est = f.text.Length * size * U * (f.big ? 0.62f : 0.52f);
                float maxW = Screen.width - 8f * U;
                if (est > maxW) { size *= maxW / est; est = maxW; }
                float w = Mathf.Max(60f * U, est + 4f * U);
                float cx = Mathf.Clamp(p.x, w * 0.5f + 2f * U, Screen.width - w * 0.5f - 2f * U);
                Rect r = new Rect(cx - w * 0.5f, p.y - rise - 4f * U, w, 8f * U);
                Txt(r, f.text, size, new Color(f.col.r, f.col.g, f.col.b, a), TextAnchor.MiddleCenter, f.big ? fTitle : fBold, true, false);
            }
        }

        void DrawBanner()
        {
            if (bannerT <= 0f || string.IsNullOrEmpty(banner)) return;
            float t = 2.2f - bannerT;
            float a = Mathf.Clamp01(t * 4f) * Mathf.Clamp01(bannerT * 2f);
            float y = HudBottom() + (BoardBottomGui() - HudBottom()) * 0.32f;
            Rect band = new Rect(0, y - 6f * U, Screen.width, 15f * U);
            GUI.DrawTexture(band, tGlowDot, ScaleMode.StretchToFill, true, 0, new Color(0, 0, 0, 0.75f * a), 0, 0);
            Txt(new Rect(0, y - 5f * U, Screen.width, 8f * U), banner.ToUpperInvariant(), 6.5f, new Color(GoldC.r, GoldC.g, GoldC.b, a), TextAnchor.MiddleCenter, fTitle);
            if (!string.IsNullOrEmpty(bannerSub)) Txt(new Rect(0, y + 3f * U, Screen.width, 5f * U), bannerSub, 3.4f, new Color(Ink.r, Ink.g, Ink.b, a), TextAnchor.MiddleCenter, fBold);
        }

        // ---------------------------------------------------------------- HUD
        void DrawHud()
        {
            if (run == null) return;
            Rect p = new Rect(X0 + 2f * U, Top + 1.5f * U, CW - 4f * U, 16f * U);
            Panel(p);
            float x = p.x + 2.5f * U;
            // row 1: floor and hero
            string floorTxt = coop && cst != null && cst.Duel ? "ROUND " + cst.floor + " / " + CoopState.DuelFloors : run.mode == "endless" ? "ABYSS " + run.floor : run.mode == "daily" ? "DAILY " + run.ShownFloor + " / " + Daily.Floors : "FLOOR " + run.floor + " / " + run.MaxFloor;
            Txt(new Rect(x, p.y + 1.2f * U, 50f * U, 5f * U), floorTxt, 3.4f, GoldC, TextAnchor.MiddleLeft, fTitle);
            if (run.BossFloor) Txt(new Rect(x + 30f * U, p.y + 1.2f * U, 30f * U, 5f * U), "BOSS", 3f, Pal.H("FF7A4A"), TextAnchor.MiddleLeft, fTitle);
            if (run.asc > 0) Txt(new Rect(x + (run.BossFloor ? 41f : 30f) * U, p.y + 1.2f * U, 14f * U, 5f * U), "A" + run.asc, 3f, Pal.H("C08AFF"), TextAnchor.MiddleLeft, fTitle);
            Txt(new Rect(p.xMax - 62f * U, p.y + 1.2f * U, 50f * U, 5f * U), run.H.name + "  Lv " + (scr == Scr.Walk ? shownLevel : run.level), 3f, Dim, TextAnchor.MiddleRight, fBold, false);
            if (Button(new Rect(p.xMax - 10f * U, p.y + 1.2f * U, 8f * U, 6f * U), "≡", Btn.Ghost, true, 4.2f)) settings = true;

            // row 2: HP, gold
            int hp = scr == Scr.Walk ? shownHp : run.hp, max = scr == Scr.Walk ? shownMax : run.MaxHp;
            int gold = scr == Scr.Walk ? shownGold : run.gold;
            float y2 = p.y + 7.4f * U;
            Ico(new Rect(x, y2, 4.4f * U, 4.4f * U), "heart", Color.white);
            Rect hb = new Rect(x + 5.4f * U, y2 + 0.7f * U, 38f * U, 3.2f * U);
            float frac = max > 0 ? hp / (float)max : 0f;
            Bar(hb, frac, frac > 0.5f ? Pal.H("D23C3C") : frac > 0.25f ? Pal.H("E07A2A") : Pal.H("FF2A2A"), Pal.H("3A1A1E"));
            Txt(hb, hp + " / " + max, 2.5f, Color.white, TextAnchor.MiddleCenter, fBold);
            float gx = hb.xMax + 3f * U;
            Ico(new Rect(gx, y2, 4.4f * U, 4.4f * U), "gold", Color.white);
            Txt(new Rect(gx + 5f * U, y2, 14f * U, 4.4f * U), gold.ToString(), 3.2f, GoldC, TextAnchor.MiddleLeft, fBold);
            // stats
            float sx = gx + 15f * U;
            StatChip(new Rect(sx, y2, 10f * U, 4.4f * U), "atk", run.Atk);
            StatChip(new Rect(sx + 10.5f * U, y2, 10f * U, 4.4f * U), "def", run.Def);
            StatChip(new Rect(sx + 21f * U, y2, 10f * U, 4.4f * U), "spd", run.Spd);
            // xp thin bar
            if (scr != Scr.Walk) Bar(new Rect(p.x + 2.5f * U, p.yMax - 2.6f * U, p.width - 5f * U, 1.1f * U), run.xp / (float)run.XpNeed, Pal.H("9A6AF0"), Pal.H("241A36"));

            if (scr == Scr.Build)
            {
                // danger meter
                int danger = board.Danger, target = run.DangerTarget;
                Rect dm = new Rect(X0 + 14f * U, p.yMax + 1.6f * U, CW - 28f * U, 5.4f * U);
                RR(dm, new Color(0.06f, 0.05f, 0.07f, 0.85f), 2.7f);
                Ico(new Rect(dm.x + 1f * U, dm.y + 0.6f * U, 4.2f * U, 4.2f * U), "skull", Color.white);
                Rect bar = new Rect(dm.x + 6f * U, dm.y + 1.6f * U, dm.width * (danger > target ? 0.3f : 0.45f), 2.2f * U);
                float maxD = Mathf.Max(target * 1.6f, danger + 1);
                Bar(bar, danger / maxD, danger > target ? Pal.H("FF5A3A") : Pal.H("C08A3A"), Pal.H("2A2026"));
                float tx = bar.x + bar.width * (target / maxD);
                Fill(new Rect(tx - U * 0.2f, bar.y - U * 0.6f, U * 0.4f, bar.height + U * 1.2f), GoldC);
                string dl = "Danger " + danger + " / " + target + (danger > target ? "   +" + (danger - target) * 4 + " gold  +" + (danger - target) + " souls" : "");
                FitTxt(new Rect(bar.xMax + 1.5f * U, dm.y + dm.height * 0.1f, dm.xMax - bar.xMax - 2f * U, dm.height * 0.8f), dl, 2.3f, danger > target ? Pal.H("FFB08A") : Dim, fBold);
            }
        }

        void StatChip(Rect r, string icon, int v)
        {
            Ico(new Rect(r.x, r.y + r.height * 0.1f, r.height * 0.8f, r.height * 0.8f), icon, Color.white);
            Txt(new Rect(r.x + r.height * 0.85f, r.y, r.width - r.height * 0.85f, r.height), v.ToString(), 3.1f, Ink, TextAnchor.MiddleLeft, fBold);
        }

        void DrawWorldLabels()
        {
            if (scr == Scr.Build && route != null && !TutGuided)
            {
                // why the hero leaves the way out ("Rogue: smells gold"), and the rooms he will walk past
                string who = run.H.name.Split(' ')[1];
                if (coop && cst != null && cst.Leader != null) { var lh = Db.Heroes.Find(x => x.id == cst.Leader.hero); if (lh != null) who = lh.name.Split(' ')[1]; }
                foreach (var d in board.Detours)
                {
                    if (d.why == null) continue;
                    var gp = dio.WorldToGui(Diorama.Cell(d.cell) + new Vector3(0f, 0.15f, -0.32f), out bool vis);
                    if (!vis) continue;
                    string s = who + ": " + d.why;
                    var st = St(fBold, 2.2f, TextAnchor.MiddleCenter, false);
                    float w = st.CalcSize(new GUIContent(s)).x + 2.4f * U;
                    Rect r = new Rect(gp.x - w * 0.5f, gp.y - 1.9f * U, w, 3.8f * U);
                    RR(r, new Color(0.18f, 0.13f, 0.04f, 0.92f), 1.9f);
                    RRLine(r, new Color(1f, 0.82f, 0.35f, 0.9f), Mathf.Max(1f, U * 0.2f), 1.9f);
                    Txt(r, s, 2.2f, new Color(1f, 0.93f, 0.7f), TextAnchor.MiddleCenter, fBold, false);
                }
                foreach (var p in board.Skipped)
                {
                    var gp = dio.WorldToGui(Diorama.Cell(p) + new Vector3(0f, 0.15f, -0.32f), out bool vis);
                    if (!vis) continue;
                    string s = who + " skips";
                    var st = St(fBold, 2.1f, TextAnchor.MiddleCenter, false);
                    float w = st.CalcSize(new GUIContent(s)).x + 2.4f * U;
                    Rect r = new Rect(gp.x - w * 0.5f, gp.y - 1.8f * U, w, 3.6f * U);
                    RR(r, new Color(0.05f, 0.05f, 0.06f, 0.85f), 1.8f);
                    Txt(r, s, 2.1f, new Color(0.7f, 0.7f, 0.72f), TextAnchor.MiddleCenter, fBold, false);
                }
            }
            if (scr == Scr.Build && combos != null)
            {
                foreach (var c in combos)
                {
                    Vector3 mid = (Diorama.Cell(c.a) + Diorama.Cell(c.b)) * 0.5f + Vector3.up * 0.4f;
                    var gp = dio.WorldToGui(mid, out bool vis);
                    if (!vis) continue;
                    var st = St(fBold, 2.1f, TextAnchor.MiddleCenter, false);
                    string s = c.Label;
                    float w = st.CalcSize(new GUIContent(s)).x + 2.4f * U;
                    Rect r = new Rect(gp.x - w * 0.5f, gp.y - 1.9f * U, w, 3.8f * U);
                    var col = Diorama.ComboColor(c.kind);
                    RR(r, new Color(0.05f, 0.04f, 0.07f, 0.85f), 1.9f);
                    RRLine(r, new Color(col.r, col.g, col.b, 0.9f), Mathf.Max(1f, U * 0.2f), 1.9f);
                    Txt(r, s, 2.1f, new Color(col.r * 0.4f + 0.6f, col.g * 0.4f + 0.6f, col.b * 0.4f + 0.6f), TextAnchor.MiddleCenter, fBold, false);
                }
            }
            if (scr == Scr.Build && hints.Count > 0 && !TutGuided)
            {
                foreach (var kv in hints)
                {
                    var gp = dio.WorldToGui(Diorama.Cell(kv.Key) + Vector3.up * 0.1f, out bool vis);
                    if (!vis) continue;
                    var names = new List<string>();
                    foreach (var k in kv.Value) names.Add("+" + Combo.Short(k));
                    string s = string.Join(" ", names);
                    var st = St(fBold, 2.3f, TextAnchor.MiddleCenter, false);
                    float w = st.CalcSize(new GUIContent(s)).x + 2.4f * U;
                    Rect r = new Rect(gp.x - w * 0.5f, gp.y - 2f * U, w, 4f * U);
                    var col = Diorama.ComboColor(kv.Value[0]);
                    RR(r, new Color(col.r * 0.35f, col.g * 0.35f, col.b * 0.35f, 0.92f), 2f);
                    RRLine(r, new Color(col.r, col.g, col.b, 1f), Mathf.Max(1f, U * 0.25f), 2f);
                    Txt(r, s, 2.3f, Color.white, TextAnchor.MiddleCenter, fBold, false);
                }
            }
            if (scr == Scr.Walk && inFight)
            {
                for (int i = 0; i < foes.Count; i++)
                {
                    var a = foes[i];
                    if (a == null || !a.gameObject.activeSelf || a.Dead || i >= foeHp.Count) continue;
                    var gp = dio.WorldToGui(a.transform.position + Vector3.up * 0.42f * a.transform.localScale.y, out bool vis);
                    if (!vis) continue;
                    float w = 9f * U;
                    Rect r = new Rect(gp.x - w * 0.5f, gp.y - 2.4f * U, w, 1.4f * U);
                    Bar(r, foeHp[i] / (float)Mathf.Max(1, foeMax[i]), Pal.H("D84040"), new Color(0, 0, 0, 0.7f));
                }
            }
        }

        // ---------------------------------------------------------------- combo badges on hand cards
        // Each card in hand shows, without being selected, whether it makes a combo on the board right now
        // (coloured glow + "+Nest") or with another card in the hand (a pair marker). Holding a card lights up its partners.
        string handComboKey;
        readonly List<List<ComboKind>> handNow = new List<List<ComboKind>>();
        readonly List<List<int>> handPartners = new List<List<int>>();

        void RefreshHandCombos()
        {
            string key = string.Join(",", run.hand) + "|" + string.Join(",", run.placed) + "|" + board.Count;
            if (key == handComboKey) return;
            handComboKey = key;
            handNow.Clear(); handPartners.Clear();
            int n = run.hand.Count;
            for (int i = 0; i < n; i++)
            {
                var now = new List<ComboKind>();
                for (int x = 0; x < GameInfo.GridW; x++)
                    for (int y = 0; y < GameInfo.GridH; y++)
                    {
                        var p = new Vector2Int(x, y);
                        if (!board.CanPlace(p)) continue;
                        var b = board.Clone();
                        b.Place(p, run.hand[i]);
                        foreach (var c in b.Combos())
                            if ((c.a == p || c.b == p) && !now.Contains(c.kind)) now.Add(c.kind);
                    }
                handNow.Add(now);
                handPartners.Add(new List<int>());
            }
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    var b = new Board();
                    b.Place(new Vector2Int(1, 2), run.hand[i]);
                    b.Place(new Vector2Int(1, 3), run.hand[j]);
                    bool pair = false;
                    foreach (var c in b.Combos()) if (c.kind != ComboKind.Bonfire) pair = true;
                    if (pair) { handPartners[i].Add(j); handPartners[j].Add(i); }
                }
        }

        void DrawComboBadge(Rect card, int i, bool held)
        {
            if (i < 0 || i >= handNow.Count) return;
            float k = card.width / (16f * U);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4f + i);
            bool partnerOfHeld = sel >= 0 && sel != i && sel < handPartners.Count && handPartners[sel].Contains(i);
            var now = handNow[i];
            if (now.Count > 0)
            {
                var col = Diorama.ComboColor(now[0]);
                RRLine(card, new Color(col.r, col.g, col.b, 0.55f + 0.45f * pulse), U * (0.45f + 0.35f * pulse) * k, 1.6f * k);
                string s = "+" + Combo.Short(now[0]) + (now.Count > 1 ? " +" + (now.Count - 1) : "");
                Rect b = new Rect(card.x + 0.6f * U * k, card.y + card.height * 0.775f - 4.6f * U * k, Mathf.Min(card.width - 1.2f * U * k, 14f * U * k), 4.2f * U * k);
                RR(b, new Color(col.r * 0.3f, col.g * 0.3f, col.b * 0.3f, 0.95f), 1.6f * k);
                RRLine(b, col, Mathf.Max(1f, U * 0.22f), 1.6f * k);
                FitTxt(new Rect(b.x + 0.5f * U, b.y, b.width - 1f * U, b.height), s, 2.5f * k, Color.white, fBold);
            }
            else if (i < handPartners.Count && handPartners[i].Count > 0)
            {
                var col = partnerOfHeld ? new Color(1f, 0.85f, 0.35f) : new Color(0.85f, 0.85f, 0.95f);
                float a = partnerOfHeld ? 0.6f + 0.4f * pulse : 0.35f;
                RRLine(card, new Color(col.r, col.g, col.b, a), U * (partnerOfHeld ? 0.7f : 0.3f) * k, 1.6f * k);
                Rect b = new Rect(card.x + 0.6f * U * k, card.y + card.height * 0.775f - 4.6f * U * k, Mathf.Min(card.width - 1.2f * U * k, 14f * U * k), 4.2f * U * k);
                RR(b, new Color(0.08f, 0.07f, 0.1f, 0.92f), 1.6f * k);
                RRLine(b, new Color(col.r, col.g, col.b, 0.8f), Mathf.Max(1f, U * 0.2f), 1.6f * k);
                FitTxt(new Rect(b.x + 0.5f * U, b.y, b.width - 1f * U, b.height), partnerOfHeld ? "pairs with it" : "has a pair", 2.4f * k, col, fBold);
            }
            if (partnerOfHeld && now.Count > 0)
                RRLine(card, new Color(1f, 0.85f, 0.35f, 0.6f + 0.4f * pulse), U * 0.7f * k, 1.6f * k);
        }

        /// <summary>One line for the info strip: what the held card would combo with, in plain words.</summary>
        string HeldComboLine()
        {
            if (sel < 0 || sel >= handNow.Count) return null;
            var parts = new List<string>();
            if (handNow[sel].Count > 0)
            {
                var ks = new List<string>();
                foreach (var kk in handNow[sel]) ks.Add("+" + Combo.Short(kk));
                parts.Add("Combo on the glowing spots: " + string.Join(" ", ks));
            }
            if (handPartners[sel].Count > 0)
            {
                var names = new List<string>();
                foreach (int j in handPartners[sel]) { var nm = Db.Cards[run.hand[j]].name; if (!names.Contains(nm)) names.Add(nm); }
                parts.Add("Pairs with " + string.Join(", ", names) + " in your hand: place them side by side");
            }
            return parts.Count == 0 ? null : string.Join(".  ", parts) + ".";
        }

        // ---------------------------------------------------------------- build
        readonly List<Rect> cardRects = new List<Rect>();

        void DrawBuild()
        {
            float yButtons = Screen.height - Bot - 10.5f * U;
            float handH = 27.5f * U, cardW = 16f * U;
            float yHand = yButtons - handH - 1.5f * U;
            float yDetail = yHand - 15.5f * U;
            handZoneTop = yDetail;

            // detail / hint strip
            string heldLine = !TutGuided && sel >= 0 && sel < run.hand.Count ? HeldComboLine() : null;
            if (heldLine != null) yDetail -= 4f * U;           // room for the "pairs with ..." line
            Rect det = new Rect(X0 + 2f * U, yDetail, CW - 4f * U, heldLine != null ? 18f * U : 14f * U);
            Panel(det, 0.95f);
            if (TutGuided || (Tut && run.tutStep >= TutCard.Length))
            {
                RRLine(det, Pal.H("6CF08A"), U * 0.5f, 2.2f);
                Txt(new Rect(det.x + 2.5f * U, det.y + 0.6f * U, det.width - 26f * U, 4.5f * U), "GUIDE  " + Mathf.Min(run.tutStep + 1, TutText.Length) + " / " + TutText.Length, 2.8f, Pal.H("6CF08A"), TextAnchor.MiddleLeft, fTitle, false);
                Txt(new Rect(det.x + 2.5f * U, det.y + 5f * U, det.width - 5f * U, 8.5f * U), TutText[Mathf.Min(run.tutStep, TutText.Length - 1)], 2.7f, Ink, TextAnchor.UpperLeft, fBody, false);
                if (Button(new Rect(det.xMax - 22f * U, det.y + 0.8f * U, 20f * U, 4.6f * U), "Skip guide", Btn.Ghost, true, 2.4f)) SkipTutorial();
            }
            else if (roomInfo != null && board.Placed(roomInfo.Value) && sel < 0)
            {
                // a placed room: what it does, its monsters and its combos
                var rc = board.Card(roomInfo.Value);
                var tc = Db.TypeColor(rc.type);
                RRLine(det, new Color(tc.r, tc.g, tc.b, 0.9f), U * 0.4f, 2.2f);
                float bw2 = 21f * U;
                Txt(new Rect(det.x + 2.5f * U, det.y + 0.8f * U, det.width - bw2 - 5f * U, 4.5f * U), rc.name + "   ·   " + Db.TypeName(rc.type) + (rc.cost > 0 ? "   ·   Danger " + rc.cost : ""), 3f, new Color(tc.r * 0.5f + 0.5f, tc.g * 0.5f + 0.5f, tc.b * 0.5f + 0.5f), TextAnchor.MiddleLeft, fBold, false);
                string info = rc.text;
                if (rc.mon != null) info = (rc.mon.count > 1 ? rc.mon.count + "× " : "") + rc.mon.name + ": HP " + rc.mon.hp + ", ATK " + rc.mon.atk + (rc.mon.undead ? ", undead" : "") + ".  " + info;
                Txt(new Rect(det.x + 2.5f * U, det.y + 5.3f * U, det.width - bw2 - 5f * U, 5f * U), info, 2.5f, Ink, TextAnchor.UpperLeft, fBody, false);
                var inCombos = new List<string>();
                if (combos != null) foreach (var cb in combos) if ((cb.a == roomInfo.Value || cb.b == roomInfo.Value) && !inCombos.Contains(Combo.Short(cb.kind))) inCombos.Add(Combo.Short(cb.kind));
                string skipped = board.Skipped.Contains(roomInfo.Value) ? "  The hero walks past this room." : "";
                Txt(new Rect(det.x + 2.5f * U, det.y + 10f * U, det.width - bw2 - 5f * U, 4f * U), (inCombos.Count > 0 ? "Combos: " + string.Join(", ", inCombos) + "." : "No combo here.") + skipped, 2.4f, Pal.H("8FD0FF"), TextAnchor.UpperLeft, fBold, false);
                bool canBack = !coop && !TutGuided && board.CanRemove(roomInfo.Value);
                if (!coop && Button(new Rect(det.xMax - bw2 - 1.5f * U, det.y + 1.2f * U, bw2, 5.8f * U), "Take back", Btn.Normal, canBack, 2.6f)) { var cell = roomInfo.Value; roomInfo = null; TakeBack(cell); }
                if (Button(new Rect(det.xMax - bw2 - 1.5f * U, det.y + 7.6f * U, bw2, 5.2f * U), "Close", Btn.Ghost, true, 2.6f)) roomInfo = null;
            }
            else if (sel >= 0 && sel < run.hand.Count)
            {
                var c = Db.Cards[run.hand[sel]];
                var tc = Db.TypeColor(c.type);
                Txt(new Rect(det.x + 2.5f * U, det.y + 0.8f * U, det.width - 5f * U, 4.5f * U), c.name + "   ·   " + Db.TypeName(c.type) + (c.cost > 0 ? "   ·   Danger " + c.cost : ""), 3f, new Color(tc.r * 0.5f + 0.5f, tc.g * 0.5f + 0.5f, tc.b * 0.5f + 0.5f), TextAnchor.MiddleLeft, fBold, false);
                Txt(new Rect(det.x + 2.5f * U, det.y + 5f * U, det.width - 5f * U, 4.5f * U), c.text, 2.7f, Ink, TextAnchor.UpperLeft, fBody, false);
                string held = heldLine;
                string help = held ?? Board.ComboHelp(c);
                if (help != null) Txt(new Rect(det.x + 2.5f * U, det.y + (held != null ? 12.6f : 9.4f) * U, det.width - 5f * U, 5f * U), help, 2.45f, held != null ? Pal.H("FFD36A") : Pal.H("8FD0FF"), TextAnchor.UpperLeft, fBold, false);
            }
            else
            {
                string hint;
                if (CursesLeft()) hint = "Curses in your hand must be placed before you can go.";
                else if (!board.ReachesExit()) hint = "Drag a card onto a glowing spot. Build a path of rooms from the entrance to the exit. Drop a card on a placed room to swap them, or drag a room back into your hand.";
                else hint = "The ghost shows how " + run.H.name.Split(' ')[1] + " will walk. He only leaves the way out for rooms he loves. Tap a placed room for info, or press Go.";
                bool anyNow = false; foreach (var l in handNow) if (l.Count > 0) anyNow = true;
                if (!CursesLeft() && anyNow) hint += "  Glowing cards make a combo now: drag one to see where.";
                string cl = coop && cst != null ? (cst.Duel ? DuelLine() : CoopBuildLine()) : null;
                if (cl != null)
                {
                    Txt(new Rect(det.x + 2.5f * U, det.y + 0.8f * U, det.width - 5f * U, 5f * U), cl, 3f, MyTurn ? GoldC : Ink, TextAnchor.MiddleLeft, fBold, false);
                    Txt(new Rect(det.x + 2.5f * U, det.y + 6f * U, det.width - 5f * U, 7.5f * U), cst.Duel ? "The ghost shows how " + (cst.walker == MyIdx ? "your" : cst.players[cst.walker].name + "'s") + " hero will walk. Round " + cst.floor + " of " + CoopState.DuelFloors + "." : "The ghost shows how the party will walk (" + (cst.Leader != null ? cst.Leader.name : "?") + " leads this floor).", 2.5f, Dim, TextAnchor.UpperLeft, fBody, false);
                }
                else Txt(new Rect(det.x + 2.5f * U, det.y, det.width - 5f * U, det.height), hint, 2.7f, Dim, TextAnchor.MiddleLeft, fBody, false);
            }

            // hand
            int n = run.hand.Count;
            cardRects.Clear();
            float avail = CW - 4f * U;
            float step = n > 1 ? Mathf.Min(cardW + 0.8f * U, (avail - cardW) / (n - 1)) : 0f;
            float total = n > 0 ? cardW + step * (n - 1) : 0f;
            float hx = X0 + (CW - total) * 0.5f;
            for (int i = 0; i < n; i++)
            {
                float lift = i == sel ? (dragging ? 0f : 2.2f * U) : 0f;
                cardRects.Add(new Rect(hx + step * i, yHand - lift, cardW, handH));
            }
            // a placed room being dragged back: the hand glows as the drop zone, the room's card follows the finger
            if (roomDragging && roomPress != null && board.Placed(roomPress.Value))
            {
                bool ok = CanTakeBack(roomPress.Value, out string why);
                Vector2 fm = dragShotPos ?? Event.current.mousePosition;
                bool over = fm.y >= handZoneTop;
                Rect zone = new Rect(X0 + 1f * U, handZoneTop, CW - 2f * U, Screen.height - handZoneTop - 1f * U);
                if (ok)
                {
                    RR(zone, new Color(0.3f, 0.6f, 1f, over ? 0.22f : 0.1f), 2f);
                    RRLine(zone, new Color(0.5f, 0.8f, 1f, over ? 1f : 0.6f), Mathf.Max(1f, U * 0.35f), 2f);
                }
                if (Event.current.type == EventType.Repaint) pendingRoomGhost = new RoomGhost { id = board.At(roomPress.Value), at = fm, ok = ok, why = why, over = over };
            }
            else pendingRoomGhost = null;
            // input: press on the top-most card under the finger
            var ev = Event.current;
            if (ev.type == EventType.MouseDown && !OverlayOpen)
            {
                for (int i = n - 1; i >= 0; i--)
                {
                    if (i == sel) continue;
                    if (cardRects[i].Contains(ev.mousePosition)) { pressIdx = i; pressPos = ev.mousePosition; ev.Use(); break; }
                }
                if (sel >= 0 && sel < n && cardRects[sel].Contains(ev.mousePosition) && pressIdx < 0) { pressIdx = sel; pressPos = ev.mousePosition; ev.Use(); }
            }
            int tutCard = TutGuided && sel < 0 ? run.hand.IndexOf(TutCard[run.tutStep]) : -1;
            RefreshHandCombos();
            for (int i = 0; i < n; i++)
            {
                if (i == sel) continue;
                CardFace(cardRects[i], Db.Cards[run.hand[i]], false, dragging && i == pressIdx ? 0.3f : 1f);
                if (!TutGuided && !(dragging && i == pressIdx)) DrawComboBadge(cardRects[i], i, false);
                if (i == tutCard)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);
                    RRLine(cardRects[i], new Color(0.4f, 1f, 0.5f, 0.6f + 0.4f * pulse), U * (0.6f + 0.4f * pulse), 1.6f);
                }
            }
            if (sel >= 0 && sel < n)
            {
                Rect r = cardRects[sel];
                if (dragging)
                {
                    Vector2 m = dragShotPos ?? ev.mousePosition;
                    r = new Rect(m.x - cardW * 0.5f, m.y - handH * 0.8f, cardW, handH);
                }
                CardFace(r, Db.Cards[run.hand[sel]], true);
                if (!TutGuided) DrawComboBadge(r, sel, true);
                // over a placed room: say what the swap does
                if (dragging && hoverCell != null && !board.CanPlace(hoverCell.Value) && CanSwap(hoverCell.Value))
                {
                    string back = Db.Cards[board.At(hoverCell.Value)].name;
                    Rect lr = new Rect(Mathf.Clamp(r.center.x - 24f * U, X0, X0 + CW - 48f * U), r.y - 7.5f * U, 48f * U, 6f * U);
                    RR(lr, new Color(0.25f, 0.12f, 0.04f, 0.92f), 1.4f);
                    RRLine(lr, Pal.H("FF9A3C"), Mathf.Max(1f, U * 0.3f), 1.4f);
                    FitTxt(lr, "Swap: " + back + " back to hand", 2.8f, Pal.H("FFC27A"), fBold);
                }
            }
            if (n == 0) Txt(new Rect(X0, yHand, CW, handH), "No cards left in your hand", 3f, Dim, TextAnchor.MiddleCenter, fBody, false);

            // buttons
            float bw = (CW - 8f * U) / 4f;
            if (Button(new Rect(X0 + 2f * U, yButtons, bw, 8.5f * U), "Deck " + run.deck.Count, Btn.Normal)) { deckView = true; deckRemove = false; }
            if (coop && cst != null && cst.Duel)
            {
                if (Button(new Rect(X0 + 3f * U + bw, yButtons, bw, 8.5f * U), "Undo", Btn.Normal, DuelBuilder && cst.board.Count > 0)) SendUp(new CoopUp { t = "undo" });
                if (Button(new Rect(X0 + 4f * U + bw * 2f, yButtons, bw * 2f, 8.5f * U), DuelBuilder ? "Done" : "Watching…", Btn.Primary, DuelCanDone, 4f)) { SendUp(new CoopUp { t = "done" }); sfx.Play("door", 0.5f); }
            }
            else if (coop)
            {
                if (Button(new Rect(X0 + 3f * U + bw, yButtons, bw, 8.5f * U), "Leave", Btn.Normal)) { settings = false; confirmQuit = true; }
                bool doneAlready = cst != null && MyIdx >= 0 && cst.players[MyIdx].done;
                if (Button(new Rect(X0 + 4f * U + bw * 2f, yButtons, bw * 2f, 8.5f * U), doneAlready ? "Waiting…" : MyTurn ? "Done" : "Not your turn", Btn.Primary, CoopCanDone, 4f)) CoopDone();
            }
            else
            {
                if (Button(new Rect(X0 + 3f * U + bw, yButtons, bw, 8.5f * U), "Undo", Btn.Normal, board.Count > 0)) Undo();
                if (Button(new Rect(X0 + 4f * U + bw * 2f, yButtons, bw * 2f, 8.5f * U), "GO", Btn.Primary, CanGo, 4.6f)) Go();
            }
        }

        // ---------------------------------------------------------------- walk
        void DrawWalk()
        {
            float y = Screen.height - Bot - 12f * U;
            if (inFight && foes.Count > 0)
            {
                Rect fp = new Rect(X0 + 2f * U, y - 11f * U, CW - 4f * U, 9.5f * U);
                Panel(fp, 0.9f);
                Txt(new Rect(fp.x + 2.5f * U, fp.y + 0.5f * U, fp.width * 0.5f, 4f * U), (fightTitle ?? "Fight").ToUpperInvariant(), 2.8f, Pal.H("FF8A6A"), TextAnchor.MiddleLeft, fTitle);
                int alive = 0;
                for (int i = 0; i < foeHp.Count; i++) if (foeHp[i] > 0) alive++;
                Txt(new Rect(fp.x + fp.width * 0.5f, fp.y + 0.5f * U, fp.width * 0.5f - 2.5f * U, 4f * U), alive + " left", 2.6f, Dim, TextAnchor.MiddleRight, fBold, false);
                int shown = Mathf.Min(4, foeHp.Count);
                float w = (fp.width - 5f * U) / Mathf.Max(1, shown);
                for (int i = 0; i < shown; i++)
                {
                    Rect r = new Rect(fp.x + 2.5f * U + w * i, fp.y + 5f * U, w - 1.5f * U, 3f * U);
                    Bar(r, foeHp[i] / (float)Mathf.Max(1, foeMax[i]), foeHp[i] > 0 ? Pal.H("C83A3A") : Pal.H("3A2A2E"), Pal.H("2A1A1E"));
                    Txt(r, foeNames[i] + " " + foeHp[i], 2.1f, Color.white, TextAnchor.MiddleCenter, fBold);
                }
            }
            float bw = (CW - 6f * U) / 2f;
            string sp = walkSpeed >= 2f ? "Speed 2x" : "Speed 1x";
            if (Button(new Rect(X0 + 2f * U, y, bw, 9f * U), sp, Btn.Normal))
            {
                walkSpeed = walkSpeed >= 2f ? 1f : 2f;
                meta.fast = walkSpeed >= 2f;
                meta.Save();
            }
            if (Button(new Rect(X0 + 4f * U + bw, y, bw, 9f * U), skipping ? "Skipping..." : "Skip", Btn.Normal, !skipping)) skipping = true;
        }

        // ---------------------------------------------------------------- reward
        void DrawReward()
        {
            float y0 = BoardBottomGui() + 1f * U;
            Rect p = new Rect(X0 + 2f * U, y0, CW - 4f * U, Screen.height - Bot - y0 - 2f * U);
            Panel(p);
            float y = p.y + 2f * U;
            Txt(new Rect(p.x, y, p.width, 7f * U), (run.mode == "daily" ? "DAILY FLOOR " + run.ShownFloor : "FLOOR " + run.floor) + " CLEARED", 5f, GoldC, TextAnchor.MiddleCenter, fTitle);
            y += 8f * U;
            if (res != null)
            {
                string line = "+" + Mathf.Max(0, res.gold) + " gold    +" + res.xp + " XP    +" + res.souls + " souls";
                Txt(new Rect(p.x, y, p.width, 4.5f * U), line, 3f, Ink, TextAnchor.MiddleCenter, fBold);
                y += 5f * U;
                if (res.over > 0) { Txt(new Rect(p.x, y, p.width, 4f * U), "Danger bonus: +" + res.over * 4 + " gold, +" + res.over + " souls", 2.7f, Pal.H("FFB08A"), TextAnchor.MiddleCenter, fBold); y += 4.5f * U; }
                if (res.found.Count > 0)
                {
                    var names = new List<string>();
                    foreach (var g in res.found) names.Add(Items.Name(g));
                    Txt(new Rect(p.x + 3f * U, y, p.width - 6f * U, 4f * U), "Found: " + string.Join(", ", names) + "  (equip it at camp)", 2.7f, Pal.H("8FD0FF"), TextAnchor.MiddleCenter, fBold, false);
                    y += 4.5f * U;
                }
            }
            y += 2f * U;
            if (rewardStep == 0)
            {
                Txt(new Rect(p.x, y, p.width, 5f * U), "Add a room card to your deck", 3.6f, Ink, TextAnchor.MiddleCenter, fBold);
                y += 6.5f * U;
                int n = run.offer.Count;
                float cw = 27f * U, ch = 38f * U, gap = 3f * U;
                float x = p.x + (p.width - (cw * n + gap * (n - 1))) * 0.5f;
                for (int i = 0; i < n; i++)
                {
                    var c = Db.Cards[run.offer[i]];
                    Rect r = new Rect(x + i * (cw + gap), y, cw, ch);
                    CardFace(r, c, false, 1f, true);
                    if (Hit(new Rect(r.x, r.y, r.width, r.height + 14f * U))) { RewardPicked(c.id); return; }
                }
                float by = Mathf.Min(p.yMax - 11f * U, y + ch + 17f * U);
                if (run.rerolls > 0)
                {
                    if (Button(new Rect(p.x + p.width * 0.08f, by, p.width * 0.4f, 8f * U), "Reroll (" + run.rerolls + ")", Btn.Normal)) { run.Reroll(meta); run.Save(); sfx.Play("card"); }
                    if (Button(new Rect(p.x + p.width * 0.52f, by, p.width * 0.4f, 8f * U), "Skip", Btn.Ghost)) RewardPicked(null);
                }
                else if (Button(new Rect(p.x + p.width * 0.3f, by, p.width * 0.4f, 8f * U), "Skip", Btn.Ghost)) RewardPicked(null);
            }
            else
            {
                Txt(new Rect(p.x, y, p.width, 6f * U), "LEVEL UP! Choose a perk", 4.2f, Pal.H("FFE070"), TextAnchor.MiddleCenter, fTitle);
                y += 9f * U;
                foreach (var id in new List<string>(run.perkOffer))
                {
                    var pk = Db.Perk(id);
                    if (pk == null) continue;
                    Rect r = new Rect(p.x + 6f * U, y, p.width - 12f * U, 14f * U);
                    if (Button(r, "", Btn.Normal)) { PerkPicked(id); return; }
                    Txt(new Rect(r.x, r.y + 1.5f * U, r.width, 6f * U), pk.name.ToUpperInvariant(), 3.8f, GoldC, TextAnchor.MiddleCenter, fTitle);
                    Txt(new Rect(r.x, r.y + 7.5f * U, r.width, 5f * U), pk.text, 3.2f, Ink, TextAnchor.MiddleCenter, fBold);
                    y += 16f * U;
                }
                Txt(new Rect(p.x, y, p.width, 5f * U), "Levelling up already gave +3 Max HP and +1 ATK", 2.6f, Dim, TextAnchor.MiddleCenter, fBody, false);
            }
        }

        // ---------------------------------------------------------------- camp
        static readonly EqSlot[] DollOrder = { EqSlot.Head, EqSlot.Chest, EqSlot.Main, EqSlot.Off, EqSlot.Gloves, EqSlot.Boots, EqSlot.Ring1, EqSlot.Ring2 };

        string EmptyIcon(EqSlot s)
        {
            switch (s)
            {
                case EqSlot.Main:
                    switch (run.hero) { case "barbarian": return "slot_two"; case "cleric": return "slot_book"; case "wizard": return "slot_staff"; case "paladin": return "slot_sword"; }
                    return "slot_dagger";
                case EqSlot.Off:
                    if (!SlotUsed(s)) return "slot_none";
                    switch (run.hero) { case "barbarian": return "slot_sword"; case "cleric": case "wizard": return "slot_relic"; case "paladin": return "slot_shield"; }
                    return "slot_dagger";
                case EqSlot.Neck: return "slot_neck";
            }
            return "slot_" + s;
        }

        /// <summary>The off hand is taken while a two-hander or staff is held.</summary>
        bool SlotUsed(EqSlot s) => !(s == EqSlot.Off && run.Worn(EqSlot.Main) != null && Items.TwoHanded(run.Worn(EqSlot.Main).B));

        void DrawCamp()
        {
            float y0 = BoardBottomGui() + 1f * U;
            Rect p = new Rect(X0 + 2f * U, y0, CW - 4f * U, Screen.height - Bot - y0 - 2f * U);
            Panel(p);
            float x = p.x + 3f * U, w = p.width - 6f * U;
            float t = Mathf.Clamp((p.height - 62f * U) / 6.1f, 10f * U, 19f * U);   // tile height, fitted to the screen
            float y = p.y + 1.2f * U;
            Txt(new Rect(p.x, y, p.width, 5.5f * U), "CAMP", 4.4f, GoldC, TextAnchor.MiddleCenter, fTitle);
            Ico(new Rect(p.xMax - 15f * U, y + 0.6f * U, 4f * U, 4f * U), "shard", Color.white);
            Txt(new Rect(p.xMax - 10.5f * U, y, 8f * U, 5.5f * U), run.shards.ToString(), 3f, Pal.H("8AE0FF"), TextAnchor.MiddleLeft, fBold);
            y += 6.2f * U;

            // rest
            bool canRest = run.gold >= run.HealPrice && run.hp < run.MaxHp && !Daily.Has(run, "norest");
            if (Button(new Rect(x, y, w, 7.5f * U), "Rest: heal " + Mathf.CeilToInt(run.MaxHp * 0.25f) + " HP  (" + run.HealPrice + " gold)", Btn.Normal, canRest, 3f)) Rest();
            y += 8.8f * U;

            // ---- equipment around the hero ----
            Txt(new Rect(x, y, w, 4f * U), "EQUIPPED  (tap for details)", 2.5f, Dim, TextAnchor.MiddleLeft, fTitle, false);
            y += 4.5f * U;
            float g = 1f * U;
            float tw = Mathf.Min(t * 1.05f, (w - 3f * g) / 4f);
            float gx = x + (w - (tw * 4f + 3f * g)) * 0.5f;
            Rect Cell(int col, int row) => new Rect(gx + col * (tw + g), y + row * (t + g), tw, t);
            var at = new Dictionary<EqSlot, Rect>
            {
                { EqSlot.Neck, Cell(0, 0) }, { EqSlot.Head, Cell(1, 0) }, { EqSlot.Chest, Cell(2, 0) },
                { EqSlot.Main, Cell(0, 1) }, { EqSlot.Off, Cell(3, 1) },
                { EqSlot.Gloves, Cell(0, 2) }, { EqSlot.Boots, Cell(3, 2) },
                { EqSlot.Ring1, Cell(1, 3) }, { EqSlot.Ring2, Cell(2, 3) },
            };
            foreach (var kv in at)
            {
                var it = run.Worn(kv.Key);
                GearTile(kv.Value, it, EmptyIcon(kv.Key), false, null, SlotUsed(kv.Key) ? Items.SlotName(kv.Key) : "Two-hander");
                if (it != null && Hit(kv.Value)) { gearPopSlot = (int)kv.Key; gearPopPack = -1; sfx.Play("click"); }
            }
            // corners: set bonuses and the hero
            Rect info = new Rect(Cell(1, 1).x, Cell(1, 1).y, tw * 2f + g, t * 2f + g);
            RR(info, new Color(0.08f, 0.07f, 0.1f, 0.9f), 1.6f);
            HeroStatsBox(info);
            SetNotes(Cell(3, 0), Cell(0, 3), Cell(3, 3));
            y += 4f * t + 3f * g + 2f * U;

            // ---- backpack ----
            Txt(new Rect(x, y, w, 4f * U), "BACKPACK " + run.bag.Count + "/" + run.PackSize + "  (tap to equip or salvage)", 2.5f, Dim, TextAnchor.MiddleLeft, fTitle, false);
            y += 4.5f * U;
            int n = run.PackSize;
            float bw = Mathf.Min((w - (n - 1) * g) / n, t * 0.95f), bh = Mathf.Min(bw * 1.05f, t * 0.9f);
            float bx = x + (w - (bw * n + (n - 1) * g)) * 0.5f;
            for (int i = 0; i < n; i++)
            {
                Rect r = new Rect(bx + i * (bw + g), y, bw, bh);
                var it = i < run.bag.Count ? run.bag[i] : null;
                GearTile(r, it, null, false, null, null, it != null && Better(it));
                if (it != null && Hit(r)) { gearPopPack = i; gearPopSlot = -1; sfx.Play("click"); }
            }
            y += bh + 2f * U;

            // ---- trader ----
            Txt(new Rect(x, y, w, 4f * U), "TRADER", 2.5f, Dim, TextAnchor.MiddleLeft, fTitle, false);
            y += 4.5f * U;
            int nG = run.shopItems.Count, nC = 2 + (run.traderSlots >= 2 ? 1 : 0), nS = nG + nC;
            float sw = (w - (nS - 1) * 1.5f * U) / nS;
            float sh = Mathf.Min(sw * 1.4f, t * 1.25f);
            for (int i = 0; i < nG; i++)
            {
                Rect r = new Rect(x + i * (sw + 1.5f * U), y, sw, sh);
                var it = run.shopItems[i];
                if (!it.Empty)
                {
                    GearTile(r, it, null, false, run.GearPrice(it) + " gold", null, Better(it));
                    if (Hit(r)) { gearPopPack = -1; gearPopSlot = -1; shopPop = i; sfx.Play("click"); }
                }
                else { RR(r, new Color(1, 1, 1, 0.04f), 1.6f); Txt(r, "Sold", 2.6f, Dim, TextAnchor.MiddleCenter, fBody, false); }
            }
            for (int i = 0; i < nC; i++)
            {
                Rect r = new Rect(x + (nG + i) * (sw + 1.5f * U), y, sw, sh);
                if (i < run.shopCards.Count)
                {
                    var c = Db.Cards[run.shopCards[i]];
                    Rect cr = new Rect(r.x, r.y, r.width, r.height - 4f * U);
                    CardFace(cr, c, false);
                    Txt(new Rect(r.x, r.yMax - 3.6f * U, r.width, 3.6f * U), run.CardPrice(c) + " gold", 2.4f, GoldC, TextAnchor.MiddleCenter, fBold);
                    if (Hit(r)) { shopCardPop = i; sfx.Play("click"); }
                }
                else { RR(r, new Color(1, 1, 1, 0.04f), 1.6f); Txt(r, "Sold", 2.6f, Dim, TextAnchor.MiddleCenter, fBody, false); }
            }
            y += sh + 2f * U;

            float hw = (w - 1.5f * U) / 2f;
            bool canRemove = !run.removedCard && run.gold >= run.RemovePrice && run.deck.Count > 8;
            if (Button(new Rect(x, y, hw, 7.5f * U), run.removedCard ? "Card removed" : "Remove a card (" + run.RemovePrice + ")", Btn.Normal, canRemove, 2.7f)) { deckView = true; deckRemove = true; }
            if (Button(new Rect(x + hw + 1.5f * U, y, hw, 7.5f * U), "View deck (" + run.deck.Count + ")", Btn.Normal, true, 2.7f)) { deckView = true; deckRemove = false; }
            y += 8.8f * U;

            float dy = Mathf.Max(y, p.yMax - 10.5f * U);
            string next = run.mode == "daily" ? (Daily.Next(run) >= run.MaxFloor ? "Descend to the final floor" : "Descend to daily floor " + (run.ShownFloor + 1)) : run.floor + 1 == run.MaxFloor ? "Descend to the final floor" : run.ActFloor == GameInfo.FloorsPerAct ? "Descend to " + GameInfo.Acts[run.Act % 3] : "Descend to floor " + (run.floor + 1);
            if (coop)
            {
                int waitN = cst != null ? cst.campDone.Count : 0, allN = cst != null ? cst.Active : 1;
                if (Button(new Rect(x, dy, w, 9f * U), coopWaiting ? "Waiting for the party (" + waitN + "/" + allN + ")" : "Ready for the next floor", Btn.Primary, !coopWaiting, 3.4f)) CoopCampDone();
            }
            else if (Button(new Rect(x, dy, w, 9f * U), next, Btn.Primary, true, 3.6f)) Descend();

            bool keep = blockBase;
            blockBase = OverlayOpen;
            if (shopPop >= 0) DrawShopPop();
            if (shopCardPop >= 0) DrawShopCardPop();
            blockBase = keep;
        }

        /// <summary>True if wearing this would raise the hero's attack, defence and health overall.</summary>
        bool Better(Item it)
        {
            if (it == null || it.Empty || !run.CanWear(it)) return false;
            var cur = run.Worn(run.BestSlot(it));
            if (cur == null) return true;
            return Score(Items.StatsOf(it)) > Score(Items.StatsOf(cur)) + 0.5f;
        }

        static float Score(Stats s) => s.atk * 3f + s.def * 3f + s.hp * 0.6f + s.spd * 2f + s.crit * 0.35f + s.dodge * 0.4f + s.life * 0.35f + s.thorns * 1.5f
                                     + s.gold * 0.05f + s.undead * 0.06f + s.pres * 0.03f + s.tres * 0.04f + s.heal * 0.06f;

        void HeroStatsBox(Rect r)
        {
            // standing 3D portrait of the hero in their gear, stats beside it
            var tex = dio.Portrait();
            float pw = r.width * 0.46f;
            if (tex != null) GUI.DrawTexture(new Rect(r.x + 0.4f * U, r.y + 0.4f * U, pw, r.height - 0.8f * U), tex, ScaleMode.ScaleAndCrop, false);
            r = new Rect(r.x + pw + 0.6f * U, r.y, r.width - pw - 1f * U, r.height);
            float lh = r.height / 7.4f;
            float y = r.y + lh * 0.25f;
            Txt(new Rect(r.x, y, r.width, lh), run.H.name.Split(' ')[1], 2.6f, GoldC, TextAnchor.MiddleCenter, fTitle, false);
            y += lh;
            Txt(new Rect(r.x, y, r.width, lh), "HP " + run.MaxHp, 2.5f, Ink, TextAnchor.MiddleCenter, fBold);
            y += lh * 0.85f;
            Txt(new Rect(r.x, y, r.width, lh), "ATK " + run.Atk + "  DEF " + run.Def, 2.4f, Ink, TextAnchor.MiddleCenter, fBold);
            y += lh * 0.85f;
            Txt(new Rect(r.x, y, r.width, lh), "SPD " + run.Spd, 2.4f, Ink, TextAnchor.MiddleCenter, fBold);
            y += lh * 0.9f;
            var extra = new List<string>();
            if (run.Crit > 0) extra.Add("Crit " + run.Crit + "%");
            if (run.Dodge > 0) extra.Add("Dodge " + run.Dodge + "%");
            if (run.Lifesteal > 0) extra.Add("Leech " + run.Lifesteal + "%");
            if (run.Thorns > 0) extra.Add("Thorns " + run.Thorns);
            if (run.Gear.gold > 0) extra.Add("Gold +" + run.Gear.gold + "%");
            if (run.VsUndead > 0) extra.Add("Undead +" + run.VsUndead + "%");
            if (run.HealBonus > 0) extra.Add("Heal +" + run.HealBonus + "%");
            if (run.PoisonRes > 0) extra.Add("Poison res " + run.PoisonRes + "%");
            if (run.TrapRes > 0) extra.Add("Trap res " + run.TrapRes + "%");
            for (int i = 0; i < extra.Count && i < 4; i++)
            {
                Txt(new Rect(r.x, y, r.width, lh * 0.8f), extra[i], 2f, Pal.H("9FD8FF"), TextAnchor.MiddleCenter, fBody, false);
                y += lh * 0.72f;
            }
        }

        void SetNotes(params Rect[] corners)
        {
            int k = 0;
            foreach (var set in Items.Sets.Values)
            {
                int c = run.SetCount(set.id);
                if (c == 0 || k >= corners.Length) continue;
                var r = corners[k++];
                var col = Items.RarityColor(Rarity.Set);
                Txt(new Rect(r.x, r.y + r.height * 0.08f, r.width, r.height * 0.3f), set.name, 2.1f, col, TextAnchor.MiddleCenter, fBold);
                Txt(new Rect(r.x, r.y + r.height * 0.36f, r.width, r.height * 0.26f), c + "/4 pieces", 2f, Dim, TextAnchor.MiddleCenter, fBody, false);
                Txt(new Rect(r.x, r.y + r.height * 0.6f, r.width, r.height * 0.36f), c >= 4 ? "Full set!" : c >= 2 ? set.two : "2: " + set.two, 1.9f, c >= 2 ? col : Dim, TextAnchor.UpperCenter, fBody, true);
            }
        }

        void GearTile(Rect r, Item it, string emptyIcon, bool selected = false, string price = null, string emptyLabel = null, bool upgrade = false)
        {
            RR(r, new Color(0.12f, 0.1f, 0.15f, 0.95f), 1.6f);
            if (it == null || it.Empty)
            {
                RRLine(r, new Color(1, 1, 1, 0.12f), Mathf.Max(1f, U * 0.25f), 1.6f);
                float es = Mathf.Min(r.width, r.height) * 0.48f;
                if (emptyIcon != null) Ico(new Rect(r.x + (r.width - es) * 0.5f, r.y + r.height * 0.12f, es, es), emptyIcon, Color.white);
                if (emptyLabel != null) Txt(new Rect(r.x, r.y + r.height * 0.64f, r.width, r.height * 0.3f), emptyLabel, 1.9f, new Color(1, 1, 1, 0.3f), TextAnchor.MiddleCenter, fBody, false);
                return;
            }
            var rc = Items.RarityColor(it.R);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, r.height * 0.7f), tGlowDot, ScaleMode.StretchToFill, true, 0, new Color(rc.r, rc.g, rc.b, it.r > 0 ? 0.3f : 0.15f), 0, 0);
            float isz = Mathf.Min(r.width * 0.6f, r.height * (price != null ? 0.48f : 0.54f));
            GUI.DrawTexture(new Rect(r.x + (r.width - isz) * 0.5f, r.y + r.height * 0.05f, isz, isz), Icons.Item(it), ScaleMode.ScaleToFit, true);
            float nameH = r.height * 0.4f - (price != null ? 3.2f * U : 0f);
            Txt(new Rect(r.x + U * 0.4f, r.y + r.height * 0.58f - (price != null ? 1.2f * U : 0f), r.width - U * 0.8f, nameH), it.B.name + (it.up > 0 ? " +" + it.up : ""), r.width > 15f * U ? 2.1f : 1.8f, Ink, TextAnchor.MiddleCenter, fBold, true);
            if (price != null) Txt(new Rect(r.x, r.yMax - 3.6f * U, r.width, 3.2f * U), price, 2.3f, GoldC, TextAnchor.MiddleCenter, fBold);
            if (upgrade)
            {
                float a = 3f * U;
                Poly3(new Vector2(r.xMax - a * 1.1f, r.y + a * 1.05f), new Vector2(r.xMax - a * 0.15f, r.y + a * 1.05f), new Vector2(r.xMax - a * 0.62f, r.y + a * 0.2f), Pal.H("6FE08A"));
            }
            RRLine(r, selected ? GoldC : rc, selected ? U * 0.6f : Mathf.Max(1f, U * (it.r > 0 ? 0.45f : 0.3f)), 1.6f);
        }

        void Poly3(Vector2 a, Vector2 b, Vector2 c, Color col)
        {
            // small triangle from three thin quads (IMGUI has no polygons): a filled up-arrow marker
            float h = b.y - c.y;
            for (int i = 0; i < 6; i++)
            {
                float k = i / 6f;
                float yy = c.y + h * k;
                float half = (b.x - a.x) * 0.5f * k;
                Fill(new Rect(c.x - half, yy, half * 2f, h / 6f + 0.5f), col);
            }
        }

        int shopPop = -1, shopCardPop = -1;

        Rect Modal(float hU)
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.6f));
            Rect r = new Rect(X0 + 6f * U, Screen.height * 0.5f - hU * U * 0.5f, CW - 12f * U, hU * U);
            Panel(r);
            return r;
        }

        /// <summary>Item card: picture, name, kind, stats compared with what's worn, extras, special rule and set bonus.</summary>
        void GearInfo(Rect m, Item it, Item compare, ref float y, bool upgradePreview = false)
        {
            var rc = Items.RarityColor(it.R);
            var b = it.B;
            float ts = 17f * U;
            GearTile(new Rect(m.x + m.width * 0.5f - ts * 0.45f, y, ts * 0.9f, ts), it, null);
            y += ts + 1.5f * U;
            Txt(new Rect(m.x + 2f * U, y, m.width - 4f * U, 5f * U), Items.Name(it).ToUpperInvariant(), 3.5f, rc, TextAnchor.MiddleCenter, fTitle, true);
            y += 5.5f * U;
            string kind = Items.KindName(b);
            Txt(new Rect(m.x, y, m.width, 3.8f * U), Items.RarityName(it.R) + " " + kind + "  ·  item level " + it.lv, 2.5f, Dim, TextAnchor.MiddleCenter, fBold, false);
            y += 4.6f * U;
            if (!run.CanWear(it)) { Txt(new Rect(m.x, y, m.width, 3.8f * U), "Your hero can't use this", 2.6f, Pal.H("FF8A7A"), TextAnchor.MiddleCenter, fBold, false); y += 4.4f * U; }

            // stats with the difference from what's worn now
            var a = Items.StatsOf(it);
            var c = compare != null ? Items.StatsOf(compare) : new Stats();
            // worn items show what the next upgrade gives: "→ 7" in green
            Stats next = null;
            if (upgradePreview && it.up < Items.MaxUpgrade) { it.up++; next = Items.StatsOf(it); it.up--; }
            float lh = 3.9f * U;
            foreach (var k in Stats.Keys)
            {
                int va = a.Get(k), vc = c.Get(k);
                if (va == 0 && vc == 0) continue;
                Rect lr = new Rect(m.x + 6f * U, y, m.width - 12f * U, lh);
                Txt(new Rect(lr.x, lr.y, lr.width * 0.62f, lr.height), va == 0 ? "—  " + Stats.Short(k) : Stats.Label(k, va), 2.8f, va == 0 ? Dim : Ink, TextAnchor.MiddleLeft, fBold, false);
                if (next != null && next.Get(k) != va)
                    Txt(new Rect(lr.x + lr.width * 0.62f, lr.y, lr.width * 0.38f, lr.height), "→ " + Stats.Label(k, next.Get(k)).Split(' ')[0], 2.8f, Pal.H("6FE08A"), TextAnchor.MiddleRight, fBold, false);
                else if (compare != null && va != vc)
                {
                    int d = va - vc;
                    Txt(new Rect(lr.x + lr.width * 0.62f, lr.y, lr.width * 0.38f, lr.height), (d > 0 ? "+" : "") + d + (Stats.Percent(k) ? "%" : ""), 2.8f, d > 0 ? Pal.H("6FE08A") : Pal.H("FF7A6A"), TextAnchor.MiddleRight, fBold, false);
                }
                y += lh;
            }
            if (b.text != null) { y += 0.5f * U; Txt(new Rect(m.x + 4f * U, y, m.width - 8f * U, 6.5f * U), b.text, 2.6f, Pal.H("F0D080"), TextAnchor.UpperCenter, fBody, true); y += 6.5f * U; }
            if (b.set != null)
            {
                var set = Items.Sets[b.set];
                int have = run.SetCount(b.set);
                Txt(new Rect(m.x + 3f * U, y, m.width - 6f * U, 3.6f * U), set.name + " set (" + have + "/4 worn)", 2.5f, Items.RarityColor(Rarity.Set), TextAnchor.MiddleCenter, fBold, false);
                y += 3.9f * U;
                Txt(new Rect(m.x + 3f * U, y, m.width - 6f * U, 3.6f * U), "2: " + set.two + "    4: " + set.four, 2.2f, have >= 2 ? Ink : Dim, TextAnchor.MiddleCenter, fBody, true);
                y += 5f * U;
            }
            if (compare != null && compare != it) { Txt(new Rect(m.x + 3f * U, y, m.width - 6f * U, 3.6f * U), "Compared with: " + Items.Name(compare), 2.2f, Dim, TextAnchor.MiddleCenter, fBody, false); y += 4f * U; }
        }

        void DrawShopPop()
        {
            if (shopPop >= run.shopItems.Count || run.shopItems[shopPop].Empty) { shopPop = -1; return; }
            var it = run.shopItems[shopPop];
            Rect m = Modal(96f);
            float y = m.y + 3f * U;
            GearInfo(m, it, run.CanWear(it) ? run.Worn(run.BestSlot(it)) : null, ref y);
            float bw = (m.width - 7f * U) / 2f;
            float by = m.yMax - 11f * U;
            int price = run.GearPrice(it);
            if (Button(new Rect(m.x + 3f * U, by, bw, 8.5f * U), "Buy " + price, Btn.Primary, run.gold >= price && run.bag.Count < run.PackSize, 3.4f)) { BuyGear(shopPop); shopPop = -1; }
            if (Button(new Rect(m.x + 4f * U + bw, by, bw, 8.5f * U), "Close", Btn.Normal)) shopPop = -1;
            if (run.bag.Count >= run.PackSize) Txt(new Rect(m.x, by - 5f * U, m.width, 4f * U), "Backpack full: salvage something first", 2.6f, Pal.H("FF9A7A"), TextAnchor.MiddleCenter, fBold, false);
        }

        void DrawShopCardPop()
        {
            if (shopCardPop >= run.shopCards.Count) { shopCardPop = -1; return; }
            var c = Db.Cards[run.shopCards[shopCardPop]];
            Rect m = Modal(70f);
            float cw = 30f * U;
            CardFace(new Rect(m.x + (m.width - cw) * 0.5f, m.y + 3f * U, cw, 42f * U), c, false, 1f, true);
            int price = run.CardPrice(c);
            float bw = (m.width - 7f * U) / 2f;
            float by = m.yMax - 11f * U;
            if (Button(new Rect(m.x + 3f * U, by, bw, 8.5f * U), "Buy " + price, Btn.Primary, run.gold >= price, 3.4f)) { BuyCard(shopCardPop); shopCardPop = -1; }
            if (Button(new Rect(m.x + 4f * U + bw, by, bw, 8.5f * U), "Close", Btn.Normal)) shopCardPop = -1;
        }

        void DrawGearPop()
        {
            Item it = gearPopPack >= 0 && gearPopPack < run.bag.Count ? run.bag[gearPopPack] : gearPopSlot >= 0 ? run.Worn((EqSlot)gearPopSlot) : null;
            if (it == null || it.Empty) { gearPopPack = gearPopSlot = -1; return; }
            Rect m = Modal(104f);
            float y = m.y + 3f * U;
            bool inBag = gearPopPack >= 0;
            Item compare = inBag && run.CanWear(it) ? run.Worn(run.BestSlot(it)) : null;
            GearInfo(m, it, compare, ref y, !inBag);
            float by2 = m.yMax - 10.5f * U, by1 = by2 - 9.5f * U;
            float half = (m.width - 7f * U) / 2f;
            Rect L1 = new Rect(m.x + 3f * U, by1, half, 8f * U), R1 = new Rect(m.x + 4f * U + half, by1, half, 8f * U);
            Rect L2 = new Rect(m.x + 3f * U, by2, half, 8f * U), R2 = new Rect(m.x + 4f * U + half, by2, half, 8f * U);
            if (inBag)
            {
                var slots = Items.SlotsFor(it.B, run.hero);
                bool can = run.CanWear(it);
                if (slots.Length == 2 && run.Worn(slots[0]) != null && run.Worn(slots[1]) != null)
                {
                    string n0 = slots[0] == EqSlot.Main ? "Replace left" : "Replace ring 1", n1 = slots[1] == EqSlot.Off ? "Replace right" : "Replace ring 2";
                    if (Button(L1, n0, Btn.Primary, can, 2.9f)) { run.Equip(gearPopPack, slots[0]); Equipped(); }
                    if (Button(R1, n1, Btn.Primary, can, 2.9f)) { run.Equip(gearPopPack, slots[1]); Equipped(); }
                }
                else
                {
                    var slot = run.BestSlot(it);
                    bool room = !can || run.CanEquip(it, slot);
                    string lbl = !room ? "Backpack full (two-handed swap)" : Items.TwoHanded(it.B) && run.Worn(EqSlot.Off) != null ? "Equip (off hand goes to the pack)" : "Equip";
                    if (Button(new Rect(L1.x, L1.y, m.width - 6f * U, L1.height), lbl, Btn.Primary, can && room, 3f)) { run.Equip(gearPopPack, slot); Equipped(); }
                }
                if (Button(L2, "Salvage +" + Items.Shards(it), Btn.Normal, true, 2.9f)) { run.Salvage(gearPopPack); sfx.Play("salvage"); run.Save(); gearPopPack = -1; }
                if (Button(R2, "Close", Btn.Ghost)) gearPopPack = -1;
            }
            else
            {
                int ucost = Items.UpgradeCost(it);
                bool canUp = it.up < Items.MaxUpgrade && run.shards >= ucost;
                Rect UB = new Rect(L1.x, L1.y, m.width - 6f * U, L1.height);
                string ul = it.up >= Items.MaxUpgrade ? "Fully upgraded (+" + Items.MaxUpgrade + ")" : "Upgrade to +" + (it.up + 1) + "   ·   " + ucost + " shards" + (run.shards < ucost ? " (you have " + run.shards + ")" : "");
                if (Button(UB, ul, Btn.Primary, canUp, 2.8f)) { if (run.Upgrade(it)) { sfx.Play("upgrade"); Fx.Burst(dio.hero != null ? dio.hero.transform.position + Vector3.up * 0.3f : Vector3.zero, "hit"); RefreshHeroLook(); run.Save(); } }
                bool room = run.bag.Count < run.PackSize;
                if (Button(L2, "Unequip", Btn.Normal, room, 3f)) { run.Unequip((EqSlot)gearPopSlot); RefreshHeroLook(); run.Save(); gearPopSlot = -1; }
                if (Button(R2, "Close", Btn.Ghost)) gearPopSlot = -1;
            }
        }

        void Equipped()
        {
            sfx.Play("gear");
            RefreshHeroLook();
            run.Save();
            gearPopPack = -1;
        }

        // ---------------------------------------------------------------- deck
        void DrawDeck()
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.015f, 0.03f, 0.94f));
            var list = new List<string>(run.deck);
            float y = Top + 3f * U;
            Txt(new Rect(X0, y, CW, 7f * U), deckRemove ? "TAP A CARD TO REMOVE IT" : "YOUR DECK (" + list.Count + ")", 4.4f, GoldC, TextAnchor.MiddleCenter, fTitle);
            y += 8f * U;
            if (deckRemove) { Txt(new Rect(X0, y, CW, 4f * U), "Costs " + run.RemovePrice + " gold. Curses can be removed too.", 2.8f, Dim, TextAnchor.MiddleCenter, fBody, false); y += 5f * U; }
            int cols = 5;
            int rows = Mathf.CeilToInt(list.Count / (float)cols);
            float availH = Screen.height - Bot - 14f * U - y;
            float cw = (CW - 4f * U - (cols - 1) * 1.2f * U) / cols;
            float ch = Mathf.Min(cw * 1.5f, availH / Mathf.Max(1, rows) - 1.2f * U);
            cw = Mathf.Min(cw, ch / 1.5f);
            float x0 = X0 + (CW - (cw * cols + 1.2f * U * (cols - 1))) * 0.5f;
            for (int i = 0; i < list.Count; i++)
            {
                Rect r = new Rect(x0 + (i % cols) * (cw + 1.2f * U), y + (i / cols) * (ch + 1.2f * U), cw, ch);
                CardFace(r, Db.Cards[list[i]], false);
                if (deckRemove && Hit(r)) { RemoveCard(i); return; }
            }
            if (Button(new Rect(X0 + CW * 0.3f, Screen.height - Bot - 11f * U, CW * 0.4f, 8.5f * U), "Close", Btn.Normal)) { deckView = false; deckRemove = false; }
        }

        // ---------------------------------------------------------------- end
        void DrawEnd()
        {
            float y = Top + 8f * U;
            Txt(new Rect(X0, y, CW, 12f * U), duelResult != null ? (endWon ? "DUEL WON" : "DUEL LOST") : endWon ? "VICTORY" : "YOUR HERO HAS FALLEN", endWon ? 9f : 6f, endWon ? GoldC : Pal.H("E86A5A"), TextAnchor.MiddleCenter, fTitle);
            y += 13f * U;
            string where = endMode == "endless" ? "Abyss floor " + endFloor : "Floor " + endFloor;
            string sub = endWon ? "The Elder Dragon is slain. The deep is yours." : where + (string.IsNullOrEmpty(endKiller) ? "" : (endKiller == "Abandoned" ? "  ·  abandoned" : "  ·  slain by " + endKiller));
            if (duelResult != null) sub = duelResult;
            Txt(new Rect(X0, y, CW, 6f * U), sub, 3.4f, Ink, TextAnchor.MiddleCenter, fBold);
            y += 7f * U;
            if (endMode == "endless" && meta.endlessBest.Count > 0)
                Txt(new Rect(X0, y, CW, 5f * U), "Best Abyss floors: " + string.Join("  ·  ", meta.endlessBest), 2.8f, Pal.H("C08AFF"), TextAnchor.MiddleCenter, fBody, false);
            if (endMode == "daily")
                Txt(new Rect(X0, y, CW, 5f * U), "Daily Dungeon done. A new one opens tomorrow.", 2.8f, Pal.H("FFD36A"), TextAnchor.MiddleCenter, fBody, false);
            y += 7f * U;
            foreach (var f in endFeats)
            {
                if (y > Screen.height - Bot - 58f * U) break;
                Rect fr = new Rect(X0 + 10f * U, y, CW - 20f * U, 7f * U);
                Panel(fr, 0.9f);
                Ico(new Rect(fr.x + 1.5f * U, fr.y + 1f * U, 5f * U, 5f * U), "star", GoldC);
                Txt(new Rect(fr.x + 8f * U, fr.y, fr.width - 26f * U, fr.height), "Feat: " + f.name, 3f, GoldC, TextAnchor.MiddleLeft, fBold, false);
                Txt(new Rect(fr.xMax - 20f * U, fr.y, 18f * U, fr.height), "+" + f.souls + " souls", 2.8f, Pal.H("8AE0FF"), TextAnchor.MiddleRight, fBold, false);
                y += 8f * U;
            }
            float py = Screen.height - Bot - 50f * U;
            Rect p = new Rect(X0 + 6f * U, py, CW - 12f * U, 46f * U);
            Panel(p);
            Ico(new Rect(p.x + p.width * 0.5f - 5f * U, p.y + 2f * U, 10f * U, 10f * U), "soul", Color.white);
            Txt(new Rect(p.x, p.y + 12f * U, p.width, 6f * U), "+" + endSouls + " souls", 5f, Pal.H("8AE0FF"), TextAnchor.MiddleCenter, fTitle);
            Txt(new Rect(p.x, p.y + 18.5f * U, p.width, 4f * U), "You have " + meta.souls + " souls to spend in the Sanctum", 2.8f, Dim, TextAnchor.MiddleCenter, fBody, false);
            float bw = (p.width - 7f * U) / 2f;
            if (Button(new Rect(p.x + 3f * U, p.y + 25f * U, bw, 8.5f * U), "Sanctum", Btn.Normal)) { scr = Scr.Unlocks; ShowTitleScene(); }
            if (Button(new Rect(p.x + 4f * U + bw, p.y + 25f * U, bw, 8.5f * U), "Play again", Btn.Primary, true, 3.4f)) { ShowTitle(); scr = Scr.Heroes; }
            if (Button(new Rect(p.x + p.width * 0.25f, p.y + 35.5f * U, p.width * 0.5f, 7.5f * U), "Title screen", Btn.Ghost)) ShowTitle();
        }

        void ShowTitleScene() { if (board == null || run != null) { var s = scr; ShowTitle(); scr = s; } }

        // ---------------------------------------------------------------- title
        void DrawTitle()
        {
            float y = Top + 6f * U;
            Txt(new Rect(X0, y, CW, 12f * U), "DUNGEON", 10.5f, GoldC, TextAnchor.MiddleCenter, fTitle);
            Txt(new Rect(X0, y + 10f * U, CW, 12f * U), "DRAFT", 10.5f, GoldC, TextAnchor.MiddleCenter, fTitle);
            Txt(new Rect(X0 + 6f * U, y + 22f * U, CW - 12f * U, 5f * U), GameInfo.Tagline, 3.2f, Ink, TextAnchor.MiddleCenter, fBody);

            float by = Screen.height - Bot - 80f * U;
            float bx = X0 + 14f * U, bw = CW - 28f * U;
            bool has = RunState.Exists;
            if (has)
            {
                if (Button(new Rect(bx, by, bw, 10f * U), "Continue run", Btn.Primary, true, 4f)) ContinueRun();
                by += 12f * U;
                if (Button(new Rect(bx, by, bw, 9f * U), "New run", Btn.Normal, true, 3.8f)) { newRunConfirm = true; }
            }
            else
            {
                if (Button(new Rect(bx, by, bw, 10f * U), "New run", Btn.Primary, true, 4f)) scr = Scr.Heroes;
                by += 12f * U;
                if (Button(new Rect(bx, by, bw, 9f * U), "How to play", Btn.Normal, true, 3.8f)) { help = true; helpPage = 0; }
            }
            by += 11f * U;
            if (Button(new Rect(bx, by, bw, 9f * U), "Sanctum   ·   " + meta.souls + " souls", Btn.Normal, true, 3.6f)) { scr = Scr.Unlocks; listScroll = 0f; }
            by += 11f * U;
            if (Button(new Rect(bx, by, bw, 9f * U), "Combo book   ·   " + meta.discovered.Count + " / " + System.Enum.GetValues(typeof(ComboKind)).Length, Btn.Normal, true, 3.6f)) { scr = Scr.Book; listScroll = 0f; }
            by += 11f * U;
            if (Button(new Rect(bx, by, bw, 9f * U), UpdateRequired ? "Play together  ·  update first" : "Play together", Btn.Normal, true, UpdateRequired ? 3.2f : 3.6f)) { if (UpdateRequired) updateOpen = true; else OpenLobby(); }
            by += 11f * U;
            float hw = (bw - 2f * U) / 2f;
            if (Button(new Rect(bx, by, hw, 8f * U), "Settings", Btn.Ghost, true, 3f)) settings = true;
            if (has) { if (Button(new Rect(bx + hw + 2f * U, by, hw, 8f * U), "How to play", Btn.Ghost, true, 3f)) { help = true; helpPage = 0; } }
            else if (Button(new Rect(bx + hw + 2f * U, by, hw, 8f * U), meta.fast ? "Walk: fast" : "Walk: normal", Btn.Ghost, true, 3f)) { meta.fast = !meta.fast; walkSpeed = meta.fast ? 2f : 1f; meta.Save(); }
            by += 10f * U;
            string rec = meta.runs > 0 ? "Runs " + meta.runs + "   ·   Best floor " + meta.bestFloor + "   ·   Wins " + meta.wins : "Beta " + Application.version;
            Txt(new Rect(X0, by, CW, 4f * U), rec, 2.6f, Dim, TextAnchor.MiddleCenter, fBody, false);

            if (newRunConfirm)
            {
                blockBase = OverlayOpen;
                Rect m = Modal(40f);
                Txt(new Rect(m.x + 4f * U, m.y + 3f * U, m.width - 8f * U, 18f * U), "Start a new run? Your current run ends and you keep the souls it earned.", 3.4f, Ink, TextAnchor.MiddleCenter, fBold);
                float bw2 = (m.width - 7f * U) / 2f;
                if (Button(new Rect(m.x + 3f * U, m.yMax - 12f * U, bw2, 9f * U), "New run", Btn.Danger)) { var r = RunState.Load(); if (r != null) { meta.souls += r.souls; meta.totalSouls += r.souls; meta.Save(); } RunState.Clear(); newRunConfirm = false; scr = Scr.Heroes; }
                if (Button(new Rect(m.x + 4f * U + bw2, m.yMax - 12f * U, bw2, 9f * U), "Cancel", Btn.Normal)) newRunConfirm = false;
            }
        }

        bool newRunConfirm;

        // ---------------------------------------------------------------- heroes
        string heroMode = "normal";
        bool EndlessOpen => meta.wins > 0 || meta.maxFloor >= 11 || meta.bestFloor >= 11;

        void DrawHeroes()
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.55f));
            float y = Top + 4f * U;
            Txt(new Rect(X0, y, CW, 8f * U), "CHOOSE YOUR HERO", 5.4f, GoldC, TextAnchor.MiddleCenter, fTitle);
            y += 9.5f * U;
            // mode chips: Normal · Endless Abyss · Daily
            {
                string[] ids = { "normal", "endless", "daily" };
                string[] names = { "Normal", "Endless Abyss", "Daily" };
                float mw = (CW - 12f * U) / 3f;
                for (int i = 0; i < 3; i++)
                {
                    bool open = i != 1 || EndlessOpen;
                    if (Button(new Rect(X0 + 4f * U + i * (mw + 2f * U), y, mw, 7f * U), names[i], heroMode == ids[i] ? Btn.Primary : Btn.Ghost, open, 3f)) heroMode = ids[i];
                }
                if (!EndlessOpen && heroMode == "endless") heroMode = "normal";
                y += 8.5f * U;
                string info = heroMode == "endless" ? "No bottom: the acts repeat and get harder each lap." + (meta.endlessBest.Count > 0 ? "  Best: floor " + meta.endlessBest[0] : "")
                    : heroMode == "daily" ? "5 brutal floors a day, the same for everyone. Today's hero and rules, no Sanctum bonuses, one try."
                    : EndlessOpen ? "30 floors in three acts: the Crypt, the Sewers and the Ice Caves." : "30 floors in three acts.  Reach Act II to open the Endless Abyss.";
                Txt(new Rect(X0 + 4f * U, y, CW - 8f * U, 5f * U), info, 2.5f, Dim, TextAnchor.MiddleCenter, fBody, false);
                y += 6.5f * U;
            }
            if (heroMode == "daily") { DrawDaily(y); return; }
            if (meta.ascWon >= 0)
            {
                Rect ap = new Rect(X0 + 4f * U, y, CW - 8f * U, 19f * U);
                Panel(ap);
                meta.asc = Mathf.Clamp(meta.asc, 0, meta.MaxAscension);
                if (Button(new Rect(ap.x + 2f * U, ap.y + 2f * U, 9f * U, 7f * U), "-", Btn.Normal, meta.asc > 0, 4.4f)) { meta.asc--; meta.Save(); }
                if (Button(new Rect(ap.xMax - 11f * U, ap.y + 2f * U, 9f * U, 7f * U), "+", Btn.Normal, meta.asc < meta.MaxAscension, 4.4f)) { meta.asc++; meta.Save(); }
                string title = meta.asc == 0 ? "NORMAL" : "ASCENSION " + meta.asc;
                Txt(new Rect(ap.x, ap.y + 2f * U, ap.width, 7f * U), title, 4.2f, meta.asc == 0 ? Ink : Pal.H("C08AFF"), TextAnchor.MiddleCenter, fTitle);
                string sub = meta.asc == 0 ? "Win to unlock the next Ascension level" + (meta.MaxAscension > 0 ? " (up to " + meta.MaxAscension + " now)" : "")
                    : "+" + meta.asc * 10 + "% souls.  Adds: " + Db.AscensionText[meta.asc] + (meta.asc > 1 ? " (and all before)" : "");
                Txt(new Rect(ap.x + 3f * U, ap.y + 10f * U, ap.width - 6f * U, 8f * U), sub, 2.6f, Dim, TextAnchor.MiddleCenter, fBody, false);
                y += 21f * U;
            }
            float avail = Screen.height - Bot - 14f * U - y;
            float h = Mathf.Min(29f * U, avail / Db.Heroes.Count - 1.6f * U);
            y += Mathf.Max(0f, (avail - (h + 2f * U) * Db.Heroes.Count) * 0.35f);
            foreach (var hd in Db.Heroes)
            {
                bool ok = meta.HeroAvailable(hd);
                Rect r = new Rect(X0 + 4f * U, y, CW - 8f * U, h);
                Panel(r, ok ? 1f : 0.7f);
                // the hero in 3D on the right (a dark silhouette while locked)
                float ph = h - 1.2f * U, pw = ph * 0.82f;
                Rect pr = new Rect(r.xMax - pw - 1f * U, r.y + 0.6f * U, pw, ph);
                var shot = dio.HeroShot(hd, Db.Cos(meta.HeroLook(hd.id)));
                if (shot != null) GUI.DrawTexture(pr, shot, ScaleMode.ScaleToFit, true, 0, ok ? Color.white : new Color(0.3f, 0.26f, 0.38f, 0.9f), 0, 0);
                float x = r.x + 3f * U, tw = r.width - pw - 6f * U;
                Txt(new Rect(x, r.y + 1f * U, tw, 5.6f * U), hd.name.ToUpperInvariant(), 4.0f, ok ? GoldC : Dim, TextAnchor.MiddleLeft, fTitle);
                // description and passive each get two lines; the stats row sits at the bottom
                float sy = r.yMax - 6.2f * U;
                Txt(new Rect(x, r.y + 6.4f * U, tw, 5.6f * U), hd.text, 2.2f, ok ? Ink : Dim, TextAnchor.UpperLeft, fBody);
                if (hd.passive != null) Txt(new Rect(x, r.y + 6.4f * U + Mathf.Max(5.4f * U, (sy - r.y - 6.4f * U) * 0.48f), tw, 5.6f * U), hd.passive + ": " + hd.passiveText, 2.1f, ok ? Pal.H("C8A8FF") : Dim, TextAnchor.UpperLeft, fBold);
                StatChip(new Rect(x, sy, 12f * U, 5f * U), "heart", hd.hp + 2 * meta.Level("vitality"));
                StatChip(new Rect(x + 12.5f * U, sy, 10f * U, 5f * U), "atk", hd.atk);
                StatChip(new Rect(x + 23f * U, sy, 10f * U, 5f * U), "def", hd.def);
                StatChip(new Rect(x + 33.5f * U, sy, 10f * U, 5f * U), "spd", hd.spd);
                float gx = x + tw;
                foreach (var gid in Items.StartGear(hd.id))
                {
                    var gb = Items.Base(gid);
                    if (gb == null) continue;
                    gx -= 5.6f * U;
                    if (gx < x + 44f * U) break;
                    GUI.DrawTexture(new Rect(gx, sy, 5f * U, 5f * U), Icons.Get("it:" + gb.icon + ":" + gb.color), ScaleMode.ScaleToFit, true);
                }
                if (!ok)
                {
                    // the lock sits on the silhouette, never over the stats
                    Txt(new Rect(pr.x - 2f * U, pr.y + pr.height * 0.28f, pr.width + 4f * U, 6f * U), "LOCKED", 3.4f, Pal.H("FF9A7A"), TextAnchor.MiddleCenter, fTitle);
                    Txt(new Rect(pr.x - 2f * U, pr.y + pr.height * 0.28f + 6f * U, pr.width + 4f * U, 5f * U), hd.unlock + " souls", 2.8f, Pal.H("FFC9A8"), TextAnchor.MiddleCenter, fBold);
                    Txt(new Rect(pr.x - 2f * U, pr.y + pr.height * 0.28f + 10.5f * U, pr.width + 4f * U, 5f * U), "in the Sanctum", 2.3f, Dim, TextAnchor.MiddleCenter, fBody);
                }
                else if (Hit(r)) { sfx.Play("door"); StartRun(hd, heroMode); return; }
                y += h + 2f * U;
            }
            if (Button(new Rect(X0 + CW * 0.3f, Screen.height - Bot - 11f * U, CW * 0.4f, 8.5f * U), "Back", Btn.Normal)) scr = Scr.Title;
        }

        void DrawDaily(float y)
        {
            int day = Feats.Today;
            var hd = Feats.DailyHero(day);
            string done = Feats.DailyEntry(meta, day);
            Rect r = new Rect(X0 + 4f * U, y + 4f * U, CW - 8f * U, 58f * U);
            Panel(r);
            float x = r.x + 4f * U;
            {
                // rules of the day: act, length, modifiers
                float my = r.y + 27.5f * U;
                Txt(new Rect(x, my, r.width - 8f * U, 4.5f * U), "5 floors in " + GameInfo.Acts[Daily.ActFor(day) - 1] + "  ·  mini boss on 3, boss on 5  ·  start at level " + Daily.StartLevel(Daily.Depth(day, 1)) + " with " + Daily.GearCount + " rare items", 2.4f, Dim, TextAnchor.MiddleLeft, fBody, false);
                my += 5.5f * U;
                foreach (var m in Daily.ModsFor(day))
                {
                    Txt(new Rect(x, my, r.width - 8f * U, 4.5f * U), m.name.ToUpperInvariant() + ":  " + m.text, 2.7f, Pal.H("FF9A7A"), TextAnchor.MiddleLeft, fBold, false);
                    my += 5f * U;
                }
            }
            Txt(new Rect(x, r.y + 2f * U, r.width - 8f * U, 6f * U), "DAILY DUNGEON  ·  " + System.DateTime.Now.ToString("d MMM yyyy"), 3.4f, Pal.H("FFD36A"), TextAnchor.MiddleLeft, fTitle);
            Txt(new Rect(x, r.y + 9f * U, r.width - 8f * U, 6f * U), hd.name.ToUpperInvariant(), 4.4f, GoldC, TextAnchor.MiddleLeft, fTitle);
            Txt(new Rect(x, r.y + 15f * U, r.width - 8f * U, 5f * U), hd.text, 2.6f, Ink, TextAnchor.UpperLeft, fBody, false);
            StatChip(new Rect(x, r.y + 21f * U, 13f * U, 5f * U), "heart", hd.hp);
            StatChip(new Rect(x + 14f * U, r.y + 21f * U, 11f * U, 5f * U), "atk", hd.atk);
            StatChip(new Rect(x + 26f * U, r.y + 21f * U, 11f * U, 5f * U), "def", hd.def);
            StatChip(new Rect(x + 38f * U, r.y + 21f * U, 11f * U, 5f * U), "spd", hd.spd);
            Rect b = new Rect(r.x + r.width * 0.2f, r.yMax - 12f * U, r.width * 0.6f, 9f * U);
            if (done != null)
            {
                var p = done.Split(' ');
                string res = p.Length >= 4 ? (done.EndsWith(" won") ? "Won!" : "Reached floor " + p[2]) + "  ·  " + p[3] + " souls" : "Done";
                Txt(b, "Today: " + res, 3.4f, Green, TextAnchor.MiddleCenter, fBold);
            }
            else if (Button(b, "Enter the daily dungeon", Btn.Primary, true, 3.4f)) { sfx.Play("door"); StartRun(hd, "daily"); return; }
            float ly = r.yMax + 4f * U;
            // today's best, from everyone (online)
            WatchDaily(day);
            var top = DailyTop();
            Txt(new Rect(X0 + 4f * U, ly, CW - 8f * U, 5f * U), UpdateRequired ? "TODAY'S BEST   ·   update the game to see and join it" : "TODAY'S BEST   ·   every score replayed and checked" + (net == null || !net.Connected ? "   ·   offline" : ""), 2.8f, Dim, TextAnchor.MiddleLeft, fTitle, false);
            ly += 6f * U;
            if (top.Count == 0) { Txt(new Rect(X0 + 6f * U, ly, CW - 12f * U, 4.5f * U), "No scores yet today. Be the first.", 2.6f, Dim, TextAnchor.MiddleLeft, fBody, false); ly += 5f * U; }
            for (int i = 0; i < top.Count && i < 6; i++)
            {
                var t = top[i];
                bool me = t.pid == MyPid;
                string line = (i + 1) + ".  " + t.name + "   " + (t.won ? "cleared" : "floor " + t.floor + "/5") + "   " + t.souls + " souls";
                Txt(new Rect(X0 + 6f * U, ly, CW - 12f * U, 4.5f * U), line, 2.7f, me ? GoldC : i == 0 ? Pal.H("FFD36A") : Ink, TextAnchor.MiddleLeft, me ? fBold : fBody, false);
                ly += 5f * U;
            }
            ly += 3f * U;
            Txt(new Rect(X0 + 4f * U, ly, CW - 8f * U, 5f * U), "YOUR LAST DAILIES", 2.8f, Dim, TextAnchor.MiddleLeft, fTitle, false);
            ly += 6f * U;
            for (int i = meta.dailyLog.Count - 1; i >= 0 && ly < Screen.height - Bot - 18f * U; i--)
            {
                var p = meta.dailyLog[i].Split(' ');
                if (p.Length < 4) continue;
                var h = Db.Heroes.Find(x => x.id == p[1]);
                string ds = p[0].Length == 8 ? p[0].Substring(6, 2) + "/" + p[0].Substring(4, 2) : p[0];
                string line = ds + "   " + (h != null ? h.name : p[1]) + "   " + (meta.dailyLog[i].EndsWith(" won") ? "won" : "floor " + p[2]) + "   " + p[3] + " souls";
                Txt(new Rect(X0 + 6f * U, ly, CW - 12f * U, 4.5f * U), line, 2.7f, Ink, TextAnchor.MiddleLeft, fBody, false);
                ly += 5f * U;
            }
            if (Button(new Rect(X0 + CW * 0.3f, Screen.height - Bot - 11f * U, CW * 0.4f, 8.5f * U), "Back", Btn.Normal)) scr = Scr.Title;
        }

        // ---------------------------------------------------------------- unlocks
        int unlockTab;

        class Row
        {
            public string header, name, text, status;
            public int cost = -1;
            public System.Action buy, use;
            public Color[] swatch;
            public bool active;
        }

        List<Row> UnlockRows()
        {
            var rows = new List<Row>();
            if (unlockTab == 0)
            {
                foreach (var sd in Db.Sanctum)
                {
                    var d = sd;
                    int lv = meta.Level(d.id);
                    var row = new Row { name = d.name + "   " + lv + " / " + d.maxLevel, text = d.text };
                    if (lv >= d.maxLevel) row.status = "Max";
                    else
                    {
                        row.cost = d.Cost(lv);
                        row.buy = () => { meta.SetLevel(d.id, lv + 1); };
                    }
                    rows.Add(row);
                }
            }
            else if (unlockTab == 1)
            {
                foreach (var u in Db.Unlocks)
                {
                    var uu = u;
                    var row = new Row { name = u.name, text = u.text };
                    if (meta.Has(u.id)) row.status = "Unlocked";
                    else { row.cost = u.cost; row.buy = () => meta.unlocks.Add(uu.id); }
                    rows.Add(row);
                }
            }
            else if (unlockTab == 3)
            {
                rows.Add(new Row { header = "FEATS  ·  " + meta.feats.Count + " / " + Feats.All.Count + " earned" });
                foreach (var f in Feats.All)
                {
                    bool got = meta.feats.Contains(f.id);
                    rows.Add(new Row { name = f.name, text = f.text + "   ·   +" + f.souls + " souls", status = got ? "Earned" : "—" });
                }
            }
            else
            {
                AddCosRows(rows, "DUNGEON TILES", c => c.kind == CosKind.Tiles, c => meta.tiles == c.id, c => { meta.tiles = c.id; ApplyTiles(); });
                AddCosRows(rows, "CARD FRAMES", c => c.kind == CosKind.Frame, c => meta.frame == c.id, c => meta.frame = c.id);
                foreach (var h in Db.Heroes)
                {
                    var hh = h;
                    AddCosRows(rows, "HERO COLOURS: " + h.name.ToUpperInvariant(), c => c.kind == CosKind.Hero && c.hero == hh.id, c => meta.HeroLook(hh.id) == c.id,
                        c => { meta.SetHeroLook(hh.id, c.id); RefreshTitleHero(); });
                }
            }
            return rows;
        }

        void AddCosRows(List<Row> rows, string header, System.Func<CosmeticDef, bool> filter, System.Func<CosmeticDef, bool> inUse, System.Action<CosmeticDef> apply)
        {
            rows.Add(new Row { header = header });
            foreach (var c in Db.Cosmetics)
            {
                if (!filter(c)) continue;
                var cc = c;
                var row = new Row { name = c.name, swatch = new[] { c.a, c.b }, active = inUse(c) };
                if (row.active) row.status = "In use";
                else if (meta.OwnsCos(c)) row.use = () => apply(cc);
                else { row.cost = c.cost; row.buy = () => { meta.unlocks.Add("cos:" + cc.id); apply(cc); }; }
                rows.Add(row);
            }
        }

        void DrawUnlocks()
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.6f));
            float y = Top + 3f * U;
            Txt(new Rect(X0, y, CW, 8f * U), "SANCTUM", 5.4f, GoldC, TextAnchor.MiddleCenter, fTitle);
            y += 8f * U;
            Ico(new Rect(X0 + CW * 0.5f - 13f * U, y + 0.5f * U, 5f * U, 5f * U), "soul", Color.white);
            Txt(new Rect(X0 + CW * 0.5f - 7f * U, y, 30f * U, 6f * U), meta.souls + " souls", 3.8f, Pal.H("8AE0FF"), TextAnchor.MiddleLeft, fBold);
            y += 7.5f * U;
            string[] tabs = { "Upgrades", "Unlocks", "Style", "Feats" };
            float tw = (CW - 10f * U) / 4f;
            for (int t = 0; t < 4; t++)
                if (Button(new Rect(X0 + 2f * U + t * (tw + 2f * U), y, tw, 7.5f * U), tabs[t], unlockTab == t ? Btn.Primary : Btn.Ghost, true, 3.2f)) { unlockTab = t; listScroll = 0f; }
            y += 9.5f * U;

            var rows = UnlockRows();
            Rect list = new Rect(X0 + 3f * U, y, CW - 6f * U, Screen.height - Bot - 14f * U - y);
            float rowH = unlockTab == 2 ? 9f * U : 12.5f * U, headH = 6.5f * U;
            float content = 0f;
            foreach (var r in rows) content += (r.header != null ? headH : rowH) + 1.2f * U;
            float maxScroll = Mathf.Max(0f, content - list.height);
            HandleListDrag(list, maxScroll);
            GUI.BeginGroup(list);
            float ry = -listScroll;
            foreach (var row in rows)
            {
                float h = row.header != null ? headH : rowH;
                Rect r = new Rect(0, ry, list.width, h);
                ry += h + 1.2f * U;
                if (r.yMax < 0 || r.y > list.height) continue;
                if (row.header != null) { Txt(new Rect(r.x + 1f * U, r.y + 1.5f * U, r.width, h - 1.5f * U), row.header, 2.8f, Dim, TextAnchor.MiddleLeft, fTitle, false); continue; }
                bool done = row.status != null && !row.active;
                Panel(r, done ? 0.6f : 1f);
                float tx = r.x + 3f * U;
                if (row.swatch != null)
                {
                    float sz = h - 3f * U;
                    RR(new Rect(tx, r.y + 1.5f * U, sz, sz), row.swatch[0], 1.2f);
                    RR(new Rect(tx + sz * 0.5f, r.y + 1.5f * U + sz * 0.5f, sz * 0.5f, sz * 0.5f), row.swatch[1], 0.8f);
                    tx += sz + 2.5f * U;
                }
                if (row.text != null)
                {
                    Txt(new Rect(tx, r.y + 1f * U, r.width * 0.62f, 5f * U), row.name, 3.3f, done ? Dim : Ink, TextAnchor.MiddleLeft, fBold);
                    Txt(new Rect(tx, r.y + 6f * U, r.width * 0.64f, 5.5f * U), row.text, 2.6f, Dim, TextAnchor.UpperLeft, fBody, false);
                }
                else Txt(new Rect(tx, r.y, r.width * 0.6f, h), row.name, 3.3f, row.active ? GoldC : Ink, TextAnchor.MiddleLeft, fBold);
                Rect b = new Rect(r.xMax - 25f * U, r.y + 2f * U, 22f * U, h - 4f * U);
                if (row.status != null) Txt(b, row.status, 3f, row.active ? GoldC : Green, TextAnchor.MiddleCenter, fBold);
                else if (row.use != null) { if (Button(b, "Use", Btn.Normal, true, 3.2f)) { row.use(); meta.Save(); } }
                else if (row.cost >= 0 && Button(b, row.cost + " souls", meta.souls >= row.cost ? Btn.Primary : Btn.Normal, meta.souls >= row.cost, 3.0f))
                {
                    meta.souls -= row.cost;
                    row.buy();
                    meta.Save();
                    sfx.Play("level");
                    Toast(row.name.Split(new[] { "   " }, System.StringSplitOptions.None)[0] + (unlockTab == 0 ? " upgraded" : " unlocked"));
                }
            }
            GUI.EndGroup();
            if (Button(new Rect(X0 + CW * 0.3f, Screen.height - Bot - 11f * U, CW * 0.4f, 8.5f * U), "Back", Btn.Normal)) scr = Scr.Title;
        }

        void HandleListDrag(Rect area, float maxScroll)
        {
            var e = Event.current;
            if (e.type == EventType.MouseDown && area.Contains(e.mousePosition)) { listPress = e.mousePosition; listDrag = 0f; listDragging = false; }
            if (e.type == EventType.MouseDrag && area.Contains(listPress))
            {
                listDrag += Mathf.Abs(e.delta.y);
                if (listDrag > 2f * U) listDragging = true;
                if (listDragging) { listScroll = Mathf.Clamp(listScroll - e.delta.y, 0f, maxScroll); e.Use(); }
            }
            if (e.type == EventType.MouseUp) { if (listDragging) e.Use(); listDragging = false; listPress = new Vector2(-9999, -9999); }
            if (e.type == EventType.ScrollWheel) listScroll = Mathf.Clamp(listScroll + e.delta.y * 3f * U, 0f, maxScroll);
            listScroll = Mathf.Clamp(listScroll, 0f, maxScroll);
        }

        // ---------------------------------------------------------------- menus
        void DrawSettings()
        {
            // the box fits its rows: title, two sliders, the buttons, Close
            int rows = 5 + (run != null && scr != Scr.Walk ? 2 : 0);   // walk speed, graphics, camera, how to play, voice or cloud save
            Rect m = Modal(12f + 20f + rows * 10f + 13f);
            float y = m.y + 3f * U;
            Txt(new Rect(m.x, y, m.width, 7f * U), "MENU", 4.6f, GoldC, TextAnchor.MiddleCenter, fTitle);
            y += 9f * U;
            float x = m.x + 5f * U, w = m.width - 10f * U;
            float mv = Slider(1, new Rect(x, y, w, 8.5f * U), "Music", sfx.MusicVol);
            y += 10f * U;
            float ev = Slider(2, new Rect(x, y, w, 8.5f * U), "Effects", sfx.SfxVol);
            if (mv != sfx.MusicVol || ev != sfx.SfxVol) sfx.SetVolumes(mv, ev);
            y += 10f * U;
            if (Button(new Rect(x, y, w, 8.5f * U), meta.fast ? "Walk speed: fast" : "Walk speed: normal", Btn.Normal)) { meta.fast = !meta.fast; walkSpeed = meta.fast ? 2f : 1f; meta.Save(); }
            y += 10f * U;
            if (Button(new Rect(x, y, w, 8.5f * U), Fx.High ? "Graphics: high" : "Graphics: low (faster)", Btn.Normal)) SetGraphics(!Fx.High);
            y += 10f * U;
            if (coop) { if (Button(new Rect(x, y, w, 8.5f * U), VoiceModeName, Btn.Normal)) CycleVoice(); y += 10f * U; }
            if (Button(new Rect(x, y, w, 8.5f * U), meta.boardCam ? "Walk camera: board view" : "Walk camera: follow hero", Btn.Normal)) { meta.boardCam = !meta.boardCam; dio.cinematic = !meta.boardCam; if (meta.boardCam) dio.ToBoard(); else if (scr == Scr.Walk) dio.BeginFollow(); meta.Save(); }
            y += 10f * U;
            if (Button(new Rect(x, y, w, 8.5f * U), "How to play", Btn.Normal)) { settings = false; help = true; helpPage = 0; }
            y += 10f * U;
            if (!coop)
            {
                if (Button(new Rect(x, y, w, 8.5f * U), "Cloud save", Btn.Normal)) { cloudOpen = true; cloudStatus = null; cloudFound = null; meta.Save(); CloudUpload(false); }
                y += 10f * U;
            }
            if (run != null && scr != Scr.Walk)
            {
                if (Button(new Rect(x, y, w, 8.5f * U), "Save and exit to title", Btn.Normal)) { run.Save(); settings = false; ShowTitle(); return; }
                y += 10f * U;
                if (Button(new Rect(x, y, w, 8.5f * U), "Abandon run", Btn.Danger)) { settings = false; confirmQuit = true; }
                y += 10f * U;
            }
            if (Button(new Rect(x, m.yMax - 11f * U, w, 8.5f * U), "Close", Btn.Ghost)) settings = false;
        }

        void DrawMenu()
        {
            Rect m = Modal(44f);
            Txt(new Rect(m.x + 4f * U, m.y + 3f * U, m.width - 8f * U, 8f * U), "ABANDON THIS RUN?", 4.2f, Pal.H("FF8A6A"), TextAnchor.MiddleCenter, fTitle);
            Txt(new Rect(m.x + 4f * U, m.y + 12f * U, m.width - 8f * U, 12f * U), "You keep the souls earned so far. To keep playing later instead, use Save and exit in the menu.", 3f, Ink, TextAnchor.MiddleCenter, fBody);
            float bw = (m.width - 7f * U) / 2f;
            if (Button(new Rect(m.x + 3f * U, m.yMax - 12f * U, bw, 9f * U), "Abandon", Btn.Danger)) { AbandonRun(); return; }
            if (Button(new Rect(m.x + 4f * U + bw, m.yMax - 12f * U, bw, 9f * U), "Keep playing", Btn.Normal)) confirmQuit = false;
        }

        static readonly string[][] HelpPages =
        {
            new[] { "BUILD THE DUNGEON", "You don't control the hero. Each floor you get a hand of room cards. Drag a card from your hand onto a glowing spot on the grid. Every room must touch the entrance or another room. Drop a card on a room you already placed to swap them: the old room goes back to your hand. To take a room back, drag it from the board down into your hand.\n\nLink the entrance at the bottom to the exit at the top, then press GO." },
            new[] { "THE HERO WALKS ALONE", "The hero walks through your rooms on their own, taking the way to the exit. He only steps aside for rooms he loves: the Rogue for treasure and events, the Cleric for healing and shrines, the Barbarian for fights, the Paladin for evil and the undead, the Wizard for libraries and the unknown. Other side rooms he skips.\n\nBefore you press GO, a ghost of the hero walks the exact route, and tags show why he steps aside." },
            new[] { "COMBOS AND DANGER", "Rooms side by side can combo: spikes hurt the monsters next to them, a Library makes undead drop spell scrolls, two of the same monster make a Nest with a bigger fight and better loot.\n\nEvery card adds danger. Build past the floor's danger target for bonus gold and souls." },
            new[] { "GEAR, CAMP AND SOULS", "Armories, relics, mimics and bosses drop gear for 9 slots: head, chest, gloves, boots, necklace, two rings and two hands. Each class uses its own weapons and armour weight. At camp you can equip and salvage gear, and spend the shards from salvaging on upgrades that raise every stat, rest, trade and remove a card.\n\nBeat the Bone Warden on floor 5 and the Lich King on floor 10. Souls from every run unlock new heroes, rooms and gear." },
        };

        void DrawHelp()
        {
            Rect m = Modal(92f);
            var page = HelpPages[Mathf.Clamp(helpPage, 0, HelpPages.Length - 1)];
            Txt(new Rect(m.x, m.y + 3f * U, m.width, 8f * U), page[0], 4.4f, GoldC, TextAnchor.MiddleCenter, fTitle);
            Txt(new Rect(m.x + 5f * U, m.y + 14f * U, m.width - 10f * U, 60f * U), page[1], 3.3f, Ink, TextAnchor.UpperLeft, fBody);
            Txt(new Rect(m.x, m.yMax - 18f * U, m.width, 4f * U), (helpPage + 1) + " / " + HelpPages.Length, 2.8f, Dim, TextAnchor.MiddleCenter, fBold, false);
            float bw = (m.width - 7f * U) / 2f;
            bool last = helpPage >= HelpPages.Length - 1;
            if (Button(new Rect(m.x + 3f * U, m.yMax - 12f * U, bw, 9f * U), helpPage == 0 ? "Close" : "Back", Btn.Normal))
            {
                if (helpPage == 0) { help = false; meta.seenHelp = true; meta.Save(); }
                else helpPage--;
            }
            if (Button(new Rect(m.x + 4f * U + bw, m.yMax - 12f * U, bw, 9f * U), last ? "Let's go" : "Next", Btn.Primary))
            {
                if (last) { help = false; meta.seenHelp = true; meta.Save(); }
                else helpPage++;
            }
        }

        // ---------------------------------------------------------------- combo book
        void DrawBook()
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.6f));
            float y = Top + 3f * U;
            var kinds = (ComboKind[])System.Enum.GetValues(typeof(ComboKind));
            Txt(new Rect(X0, y, CW, 8f * U), "COMBO BOOK", 5.4f, GoldC, TextAnchor.MiddleCenter, fTitle);
            y += 8f * U;
            Txt(new Rect(X0, y, CW, 5f * U), meta.discovered.Count + " of " + kinds.Length + " found  ·  each new one gives +10 souls", 2.8f, Dim, TextAnchor.MiddleCenter, fBody, false);
            y += 7f * U;
            Rect list = new Rect(X0 + 3f * U, y, CW - 6f * U, Screen.height - Bot - 14f * U - y);
            float rowH = 25f * U;
            float maxScroll = Mathf.Max(0f, kinds.Length * (rowH + 1.5f * U) - list.height);
            HandleListDrag(list, maxScroll);
            GUI.BeginGroup(list);
            float ry = -listScroll;
            foreach (var k in kinds)
            {
                Rect r = new Rect(0, ry, list.width, rowH);
                ry += rowH + 1.5f * U;
                if (r.yMax < 0 || r.y > list.height) continue;
                bool found = meta.discovered.Contains(k.ToString());
                Panel(r, found ? 1f : 0.7f);
                var ex = Combo.Example(k);
                float cw = 14f * U, ch = 21f * U;
                Rect c1 = new Rect(r.x + 2f * U, r.y + 2f * U, cw, ch), c2 = new Rect(c1.xMax + 4f * U, c1.y, cw, ch);
                if (found)
                {
                    CardFace(c1, Db.Cards[ex[0]], false);
                    CardFace(c2, Db.Cards[ex[1]], false);
                }
                else
                {
                    foreach (var cr in new[] { c1, c2 }) { RR(cr, new Color(0.12f, 0.1f, 0.15f, 1f), 1.6f); Txt(cr, "?", 7f, new Color(1, 1, 1, 0.2f), TextAnchor.MiddleCenter, fTitle, false); }
                }
                var col = Diorama.ComboColor(k);
                Txt(new Rect(c1.xMax, c1.y, 4f * U, ch), "+", 4.5f, found ? new Color(col.r, col.g, col.b, 1f) : Dim, TextAnchor.MiddleCenter, fTitle, false);
                float tx = c2.xMax + 3f * U, tw = r.xMax - tx - 2.5f * U;
                Txt(new Rect(tx, r.y + 2f * U, tw, 5.5f * U), found ? Combo.Title(k).ToUpperInvariant() : "???", 3.4f, found ? new Color(col.r * 0.5f + 0.5f, col.g * 0.5f + 0.5f, col.b * 0.5f + 0.5f) : Dim, TextAnchor.MiddleLeft, fTitle, false);
                Txt(new Rect(tx, r.y + 8f * U, tw, 15f * U), found ? Combo.Explain(k) : "Not found yet. Try placing different rooms side by side: the glowing labels show when a spot makes a combo.", 2.6f, found ? Ink : Dim, TextAnchor.UpperLeft, fBody, false);
            }
            GUI.EndGroup();
            if (Button(new Rect(X0 + CW * 0.3f, Screen.height - Bot - 11f * U, CW * 0.4f, 8.5f * U), "Back", Btn.Normal)) scr = Scr.Title;
        }
    }
}
