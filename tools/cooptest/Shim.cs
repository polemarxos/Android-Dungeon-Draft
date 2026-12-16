using System;
namespace UnityEngine
{
    public struct Vector2Int : IEquatable<Vector2Int>
    {
        public int x, y;
        public Vector2Int(int x, int y) { this.x = x; this.y = y; }
        public static Vector2Int up => new Vector2Int(0, 1);
        public static Vector2Int down => new Vector2Int(0, -1);
        public static Vector2Int left => new Vector2Int(-1, 0);
        public static Vector2Int right => new Vector2Int(1, 0);
        public static Vector2Int operator +(Vector2Int a, Vector2Int b) => new Vector2Int(a.x + b.x, a.y + b.y);
        public static bool operator ==(Vector2Int a, Vector2Int b) => a.x == b.x && a.y == b.y;
        public static bool operator !=(Vector2Int a, Vector2Int b) => !(a == b);
        public bool Equals(Vector2Int o) => this == o;
        public override bool Equals(object o) => o is Vector2Int v && this == v;
        public override int GetHashCode() => x * 73856093 ^ y * 19349663;
        public override string ToString() => $"({x},{y})";
    }
    public struct Color { public float r, g, b, a; public Color(float r, float g, float b, float a = 1) { this.r = r; this.g = g; this.b = b; this.a = a; } }
    public static class Mathf
    {
        public static float Sqrt(float f) => (float)Math.Sqrt(f);
        public static int Max(int a, int b) => Math.Max(a, b); public static float Max(float a, float b) => Math.Max(a, b);
        public static int Min(int a, int b) => Math.Min(a, b); public static float Min(float a, float b) => Math.Min(a, b);
        public static int Clamp(int v, int a, int b) => Math.Clamp(v, a, b); public static float Clamp(float v, float a, float b) => Math.Clamp(v, a, b);
        public static float Clamp01(float v) => Math.Clamp(v, 0f, 1f);
        public static int RoundToInt(float v) => (int)Math.Round(v); public static int CeilToInt(float v) => (int)Math.Ceiling(v); public static int FloorToInt(float v) => (int)Math.Floor(v);
        public static float Pow(float a, float b) => (float)Math.Pow(a, b); public static float Abs(float v) => Math.Abs(v);
    }
    public static class Debug { public static void LogWarning(object o) { } public static void Log(object o) { } }
    public static class PlayerPrefs { public static string GetString(string k, string d) => d; public static void SetString(string k, string v) { } public static bool HasKey(string k) => false; public static void DeleteKey(string k) { } public static void Save() { } }
    public static class JsonUtility
    {
        // like Unity: public fields only, no properties
        static readonly System.Text.Json.JsonSerializerOptions O = new System.Text.Json.JsonSerializerOptions
        {
            IncludeFields = true,
            TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver
            {
                Modifiers = { ti => { if (ti.Kind != System.Text.Json.Serialization.Metadata.JsonTypeInfoKind.Object) return;
                    for (int i = ti.Properties.Count - 1; i >= 0; i--) if (ti.Properties[i].AttributeProvider is System.Reflection.PropertyInfo) ti.Properties.RemoveAt(i); } }
            }
        };
        public static T FromJson<T>(string s) => System.Text.Json.JsonSerializer.Deserialize<T>(s, O);
        public static string ToJson(object o) => System.Text.Json.JsonSerializer.Serialize(o, o.GetType(), O);
    }
    public static class Random { static System.Random r = new System.Random(); public static int Range(int a, int b) => r.Next(a, b); }
}
