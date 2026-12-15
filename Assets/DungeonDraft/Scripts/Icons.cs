using System.Collections.Generic;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>Small painted icons (gear, stats) drawn in code at start-up, anti-aliased by supersampling.</summary>
    public static class Icons
    {
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();
        const int S = 96;      // final size
        const int SS = 3;      // supersampling
        const int W = S * SS;

        static Color[] px;

        public static Texture2D Get(string name)
        {
            if (cache.TryGetValue(name, out var t)) return t;
            px = new Color[W * W];
            Paint(name);
            t = Down();
            t.name = name;
            cache[name] = t;
            return t;
        }

        static Texture2D Down()
        {
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var o = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    Color acc = new Color(0, 0, 0, 0);
                    for (int j = 0; j < SS; j++)
                        for (int i = 0; i < SS; i++)
                        {
                            var c = px[(y * SS + j) * W + x * SS + i];
                            acc.r += c.r * c.a; acc.g += c.g * c.a; acc.b += c.b * c.a; acc.a += c.a;
                        }
                    if (acc.a > 0.0001f) { acc.r /= acc.a; acc.g /= acc.a; acc.b /= acc.a; }
                    acc.a /= SS * SS;
                    o[y * S + x] = acc;
                }
            tex.SetPixels(o);
            tex.Apply();
            return tex;
        }

        // ---- drawing in a 0..1 space, y up ----
        static void Plot(int x, int y, Color c)
        {
            if (x < 0 || y < 0 || x >= W || y >= W) return;
            int i = y * W + x;
            var d = px[i];
            float a = c.a + d.a * (1f - c.a);
            if (a < 0.0001f) return;
            px[i] = new Color((c.r * c.a + d.r * d.a * (1f - c.a)) / a, (c.g * c.a + d.g * d.a * (1f - c.a)) / a, (c.b * c.a + d.b * d.a * (1f - c.a)) / a, a);
        }

        static void Circle(float cx, float cy, float r, Color c)
        {
            int x0 = (int)((cx - r) * W), x1 = (int)((cx + r) * W) + 1, y0 = (int)((cy - r) * W), y1 = (int)((cy + r) * W) + 1;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + 0.5f) / W - cx, dy = (y + 0.5f) / W - cy;
                    if (dx * dx + dy * dy <= r * r) Plot(x, y, c);
                }
        }

        static void Ring(float cx, float cy, float r, float w, Color c)
        {
            int x0 = (int)((cx - r - w) * W), x1 = (int)((cx + r + w) * W) + 1, y0 = (int)((cy - r - w) * W), y1 = (int)((cy + r + w) * W) + 1;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + 0.5f) / W - cx, dy = (y + 0.5f) / W - cy;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (Mathf.Abs(d - r) <= w * 0.5f) Plot(x, y, c);
                }
        }

        static void Line(float ax, float ay, float bx, float by, float w, Color c)
        {
            float minx = Mathf.Min(ax, bx) - w, maxx = Mathf.Max(ax, bx) + w, miny = Mathf.Min(ay, by) - w, maxy = Mathf.Max(ay, by) + w;
            var a = new Vector2(ax, ay); var b = new Vector2(bx, by);
            Vector2 ab = b - a;
            float len2 = Mathf.Max(1e-6f, ab.sqrMagnitude);
            for (int y = (int)(miny * W); y <= (int)(maxy * W) + 1; y++)
                for (int x = (int)(minx * W); x <= (int)(maxx * W) + 1; x++)
                {
                    var p = new Vector2((x + 0.5f) / W, (y + 0.5f) / W);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                    if ((a + ab * t - p).magnitude <= w * 0.5f) Plot(x, y, c);
                }
        }

        static void Poly(Color c, params float[] xy)
        {
            int n = xy.Length / 2;
            float miny = 1, maxy = 0;
            for (int i = 0; i < n; i++) { miny = Mathf.Min(miny, xy[i * 2 + 1]); maxy = Mathf.Max(maxy, xy[i * 2 + 1]); }
            var xs = new List<float>();
            for (int y = (int)(miny * W); y <= (int)(maxy * W) + 1; y++)
            {
                float fy = (y + 0.5f) / W;
                xs.Clear();
                for (int i = 0; i < n; i++)
                {
                    float x0 = xy[i * 2], y0 = xy[i * 2 + 1], x1 = xy[(i + 1) % n * 2], y1 = xy[(i + 1) % n * 2 + 1];
                    if ((y0 <= fy && y1 > fy) || (y1 <= fy && y0 > fy)) xs.Add(x0 + (fy - y0) / (y1 - y0) * (x1 - x0));
                }
                xs.Sort();
                for (int k = 0; k + 1 < xs.Count; k += 2)
                    for (int x = (int)(xs[k] * W); x <= (int)(xs[k + 1] * W); x++)
                        if ((x + 0.5f) / W >= xs[k] && (x + 0.5f) / W <= xs[k + 1]) Plot(x, y, c);
            }
        }

        static readonly Color Steel = Pal.H("D6DAE2"), SteelD = Pal.H("8A92A0"), GoldC = Pal.H("F2C14E"), WoodC = Pal.H("8A5A34"),
            Leather = Pal.H("9A6A40"), Red = Pal.H("E04848"), White = Color.white;

        static void Sword(float tilt, Color blade)
        {
            Line(0.28f, 0.22f, 0.78f, 0.78f, 0.1f, blade);
            Line(0.3f, 0.24f, 0.74f, 0.74f, 0.03f, SteelD);
            Line(0.2f, 0.36f, 0.38f, 0.16f, 0.07f, GoldC);
            Line(0.14f, 0.1f, 0.28f, 0.24f, 0.07f, Leather);
            Circle(0.12f, 0.08f, 0.05f, GoldC);
        }

        static void Paint(string name)
        {
            switch (name)
            {
                case "rusty_sword": Sword(0, Pal.H("C08A60")); break;
                case "twin_daggers":
                    Line(0.25f, 0.25f, 0.62f, 0.72f, 0.08f, Steel); Line(0.2f, 0.32f, 0.33f, 0.18f, 0.06f, GoldC); Line(0.15f, 0.15f, 0.25f, 0.25f, 0.06f, Leather);
                    Line(0.75f, 0.25f, 0.38f, 0.72f, 0.08f, Steel); Line(0.8f, 0.32f, 0.67f, 0.18f, 0.06f, GoldC); Line(0.85f, 0.15f, 0.75f, 0.25f, 0.06f, Leather);
                    break;
                case "holy_mace":
                    Line(0.22f, 0.15f, 0.6f, 0.6f, 0.07f, WoodC);
                    Circle(0.66f, 0.66f, 0.17f, Steel); Circle(0.66f, 0.66f, 0.08f, GoldC);
                    for (int i = 0; i < 8; i++) { float a = i * 0.785f; Circle(0.66f + Mathf.Cos(a) * 0.17f, 0.66f + Mathf.Sin(a) * 0.17f, 0.04f, SteelD); }
                    break;
                case "greataxe":
                    Line(0.2f, 0.1f, 0.7f, 0.86f, 0.07f, WoodC);
                    Poly(Steel, 0.55f, 0.62f, 0.86f, 0.5f, 0.9f, 0.78f, 0.7f, 0.9f);
                    Poly(Steel, 0.55f, 0.62f, 0.38f, 0.82f, 0.48f, 0.94f, 0.66f, 0.82f);
                    break;
                case "leather_vest":
                    Poly(Leather, 0.25f, 0.15f, 0.75f, 0.15f, 0.78f, 0.7f, 0.62f, 0.85f, 0.5f, 0.7f, 0.38f, 0.85f, 0.22f, 0.7f);
                    Line(0.5f, 0.2f, 0.5f, 0.68f, 0.02f, Pal.H("5A3A20"));
                    for (int i = 0; i < 4; i++) Circle(0.46f, 0.28f + i * 0.11f, 0.018f, GoldC);
                    break;
                case "chainmail":
                    Poly(SteelD, 0.22f, 0.15f, 0.78f, 0.15f, 0.82f, 0.7f, 0.64f, 0.86f, 0.36f, 0.86f, 0.18f, 0.7f);
                    for (int y = 0; y < 6; y++) for (int x = 0; x < 6; x++) Ring(0.3f + x * 0.08f + (y % 2) * 0.04f, 0.22f + y * 0.1f, 0.03f, 0.015f, Steel);
                    break;
                case "silk_cloak":
                    Poly(Pal.H("C8C4E0"), 0.5f, 0.88f, 0.85f, 0.12f, 0.15f, 0.12f);
                    for (int i = 0; i < 5; i++) Line(0.5f, 0.86f, 0.2f + i * 0.15f, 0.14f, 0.012f, Pal.H("8A86A8"));
                    Circle(0.5f, 0.84f, 0.05f, Pal.H("6A5AA0"));
                    break;
                case "warden_crown":
                    Poly(GoldC, 0.15f, 0.25f, 0.85f, 0.25f, 0.85f, 0.72f, 0.7f, 0.5f, 0.5f, 0.8f, 0.3f, 0.5f, 0.15f, 0.72f);
                    Circle(0.5f, 0.38f, 0.07f, Pal.H("7FE0FF")); Circle(0.28f, 0.36f, 0.04f, Red); Circle(0.72f, 0.36f, 0.04f, Red);
                    break;
                case "lockpick":
                    Ring(0.32f, 0.66f, 0.13f, 0.06f, Steel);
                    Line(0.42f, 0.56f, 0.8f, 0.18f, 0.06f, Steel);
                    Line(0.7f, 0.28f, 0.78f, 0.36f, 0.05f, Steel); Line(0.62f, 0.36f, 0.68f, 0.42f, 0.05f, Steel);
                    break;
                case "lucky_coin":
                    Circle(0.5f, 0.5f, 0.34f, GoldC); Ring(0.5f, 0.5f, 0.26f, 0.03f, Pal.H("B8862A"));
                    Poly(Pal.H("B8862A"), 0.5f, 0.66f, 0.56f, 0.52f, 0.7f, 0.52f, 0.59f, 0.43f, 0.63f, 0.3f, 0.5f, 0.38f, 0.37f, 0.3f, 0.41f, 0.43f, 0.3f, 0.52f, 0.44f, 0.52f);
                    break;
                case "bloodstone":
                    Poly(Pal.H("B01830"), 0.5f, 0.88f, 0.8f, 0.55f, 0.5f, 0.12f, 0.2f, 0.55f);
                    Poly(Pal.H("E84860"), 0.5f, 0.88f, 0.62f, 0.55f, 0.5f, 0.3f, 0.38f, 0.55f);
                    break;
                case "feather_boots":
                    Poly(Leather, 0.3f, 0.85f, 0.55f, 0.85f, 0.55f, 0.35f, 0.85f, 0.25f, 0.85f, 0.12f, 0.3f, 0.12f);
                    Poly(White, 0.56f, 0.8f, 0.9f, 0.95f, 0.75f, 0.62f);
                    Line(0.56f, 0.8f, 0.85f, 0.9f, 0.015f, Pal.H("A0A0A0"));
                    break;
                case "lantern":
                    Ring(0.5f, 0.82f, 0.08f, 0.04f, SteelD);
                    Poly(SteelD, 0.3f, 0.72f, 0.7f, 0.72f, 0.66f, 0.66f, 0.34f, 0.66f);
                    Poly(Pal.H("FFD86A"), 0.34f, 0.66f, 0.66f, 0.66f, 0.66f, 0.24f, 0.34f, 0.24f);
                    Circle(0.5f, 0.45f, 0.09f, White);
                    Poly(SteelD, 0.28f, 0.24f, 0.72f, 0.24f, 0.72f, 0.16f, 0.28f, 0.16f);
                    break;
                case "greedy_ring":
                    Ring(0.5f, 0.42f, 0.24f, 0.09f, GoldC);
                    Poly(Pal.H("40E080"), 0.5f, 0.86f, 0.64f, 0.7f, 0.5f, 0.58f, 0.36f, 0.7f);
                    break;
                case "vampire_fang":
                    Poly(White, 0.3f, 0.85f, 0.7f, 0.85f, 0.5f, 0.12f);
                    Poly(Red, 0.45f, 0.3f, 0.55f, 0.3f, 0.5f, 0.12f);
                    Circle(0.5f, 0.1f, 0.035f, Red);
                    break;
                // ---- UI icons ----
                case "heart":
                    Circle(0.34f, 0.62f, 0.2f, Red); Circle(0.66f, 0.62f, 0.2f, Red);
                    Poly(Red, 0.15f, 0.56f, 0.85f, 0.56f, 0.5f, 0.12f);
                    Circle(0.3f, 0.68f, 0.06f, Pal.H("FF9A9A"));
                    break;
                case "atk": Sword(0, Steel); break;
                case "def":
                    Poly(Pal.H("4A7AC0"), 0.18f, 0.85f, 0.82f, 0.85f, 0.82f, 0.45f, 0.5f, 0.1f, 0.18f, 0.45f);
                    Poly(Pal.H("7AA8E8"), 0.26f, 0.77f, 0.5f, 0.77f, 0.5f, 0.2f, 0.26f, 0.45f);
                    break;
                case "spd":
                    Poly(Pal.H("E8C04A"), 0.55f, 0.92f, 0.2f, 0.45f, 0.45f, 0.45f, 0.35f, 0.08f, 0.8f, 0.58f, 0.52f, 0.58f);
                    break;
                case "gold":
                    Circle(0.4f, 0.4f, 0.26f, Pal.H("B8862A")); Circle(0.4f, 0.44f, 0.26f, GoldC);
                    Circle(0.62f, 0.6f, 0.24f, Pal.H("B8862A")); Circle(0.62f, 0.64f, 0.24f, GoldC);
                    Ring(0.62f, 0.64f, 0.16f, 0.03f, Pal.H("D8A23A"));
                    break;
                case "skull":
                    Circle(0.5f, 0.58f, 0.3f, Pal.H("ECE6D6"));
                    Poly(Pal.H("ECE6D6"), 0.32f, 0.38f, 0.68f, 0.38f, 0.64f, 0.14f, 0.36f, 0.14f);
                    Circle(0.39f, 0.55f, 0.09f, Pal.H("1A1418")); Circle(0.61f, 0.55f, 0.09f, Pal.H("1A1418"));
                    Poly(Pal.H("1A1418"), 0.5f, 0.42f, 0.54f, 0.34f, 0.46f, 0.34f);
                    break;
                case "soul":
                    Poly(Pal.H("8AE0FF"), 0.5f, 0.92f, 0.72f, 0.5f, 0.66f, 0.22f, 0.5f, 0.1f, 0.34f, 0.22f, 0.28f, 0.5f);
                    Poly(White, 0.5f, 0.7f, 0.6f, 0.42f, 0.5f, 0.2f, 0.4f, 0.42f);
                    break;
                case "xp":
                    Poly(Pal.H("A070F0"), 0.5f, 0.92f, 0.62f, 0.62f, 0.92f, 0.6f, 0.68f, 0.4f, 0.78f, 0.1f, 0.5f, 0.28f, 0.22f, 0.1f, 0.32f, 0.4f, 0.08f, 0.6f, 0.38f, 0.62f);
                    break;
                case "slot_weapon": Line(0.28f, 0.22f, 0.78f, 0.78f, 0.08f, new Color(1, 1, 1, 0.25f)); Line(0.2f, 0.36f, 0.38f, 0.16f, 0.06f, new Color(1, 1, 1, 0.25f)); break;
                case "slot_armor": Poly(new Color(1, 1, 1, 0.25f), 0.25f, 0.15f, 0.75f, 0.15f, 0.78f, 0.7f, 0.62f, 0.85f, 0.5f, 0.7f, 0.38f, 0.85f, 0.22f, 0.7f); break;
                case "slot_trinket": Ring(0.5f, 0.45f, 0.22f, 0.08f, new Color(1, 1, 1, 0.25f)); break;
                default: Circle(0.5f, 0.5f, 0.3f, Steel); break;
            }
        }
    }
}
