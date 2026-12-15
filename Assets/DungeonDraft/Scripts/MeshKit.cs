using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DungeonDraft
{
    /// <summary>
    /// Builds flat-shaded, vertex-coloured low-poly meshes. Every triangle gets its own vertices so
    /// faces stay crisp. Triangle winding is fixed from the shape's centre, so convex primitives are
    /// never inside-out. A matrix stack places parts; UV1 carries the material (smooth, metal, stone).
    /// </summary>
    public class MB
    {
        readonly List<Vector3> v = new List<Vector3>(1024);
        readonly List<Vector3> n = new List<Vector3>(1024);
        readonly List<Color> c = new List<Color>(1024);
        readonly List<Vector4> m = new List<Vector4>(1024);
        readonly List<int> t = new List<int>(1024);
        readonly Stack<Matrix4x4> stack = new Stack<Matrix4x4>();

        public Matrix4x4 X = Matrix4x4.identity;
        public Vector4 M = new Vector4(0.1f, 0f, 0f, 0f);

        public int Count => v.Count;
        public void Mat(float smooth, float metal = 0f, float stone = 0f) => M = new Vector4(smooth, metal, stone, 0f);

        public void Push(Vector3 pos, Vector3 euler, Vector3 scale)
        {
            stack.Push(X);
            X = X * Matrix4x4.TRS(pos, Quaternion.Euler(euler), scale);
        }
        public void Push(Vector3 pos, float yaw = 0f, float s = 1f) => Push(pos, new Vector3(0, yaw, 0), Vector3.one * s);
        public void Pop() { if (stack.Count > 0) X = stack.Pop(); }

        /// <summary>Triangle in local space; winding flipped so the face points away from 'inside'.</summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 d, Color col, Vector3 inside)
        {
            Vector3 nn = Vector3.Cross(b - a, d - a);
            if (Vector3.Dot(nn, (a + b + d) / 3f - inside) < 0f) { var tmp = b; b = d; d = tmp; }
            a = X.MultiplyPoint3x4(a); b = X.MultiplyPoint3x4(b); d = X.MultiplyPoint3x4(d);
            nn = Vector3.Cross(b - a, d - a).normalized;
            Add(a, nn, col); Add(b, nn, col); Add(d, nn, col);
        }

        /// <summary>Double-sided-free quad facing 'normalHint' (local space).</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Color col, Vector3 normalHint)
        {
            Vector3 ctr = (a + b + d + e) * 0.25f - normalHint;
            Tri(a, b, d, col, ctr);
            Tri(a, d, e, col, ctr);
        }

        /// <summary>A quad with its own colour at each corner (for soft fades on glow meshes). Winding doesn't matter (glow is unculled).</summary>
        public void QuadC(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Color ca, Color cb, Color cd, Color ce)
        {
            a = X.MultiplyPoint3x4(a); b = X.MultiplyPoint3x4(b); d = X.MultiplyPoint3x4(d); e = X.MultiplyPoint3x4(e);
            var nn = Vector3.Cross(b - a, d - a).normalized;
            Add(a, nn, ca); Add(b, nn, cb); Add(d, nn, cd);
            Add(a, nn, ca); Add(d, nn, cd); Add(e, nn, ce);
        }

        void Add(Vector3 p, Vector3 nn, Color col)
        {
            t.Add(v.Count);
            v.Add(p); n.Add(nn); c.Add(col); m.Add(M);
        }

        public void Box(Vector3 ctr, Vector3 size, Color col)
        {
            Vector3 h = size * 0.5f;
            Vector3[] p =
            {
                ctr + new Vector3(-h.x, -h.y, -h.z), ctr + new Vector3(h.x, -h.y, -h.z),
                ctr + new Vector3(h.x, -h.y, h.z), ctr + new Vector3(-h.x, -h.y, h.z),
                ctr + new Vector3(-h.x, h.y, -h.z), ctr + new Vector3(h.x, h.y, -h.z),
                ctr + new Vector3(h.x, h.y, h.z), ctr + new Vector3(-h.x, h.y, h.z),
            };
            int[][] f = { new[] { 0, 1, 2, 3 }, new[] { 4, 5, 6, 7 }, new[] { 0, 1, 5, 4 }, new[] { 2, 3, 7, 6 }, new[] { 1, 2, 6, 5 }, new[] { 3, 0, 4, 7 } };
            foreach (var q in f)
            {
                Tri(p[q[0]], p[q[1]], p[q[2]], col, ctr);
                Tri(p[q[0]], p[q[2]], p[q[3]], col, ctr);
            }
        }

        /// <summary>Box with only its top and four sides (sits on a floor).</summary>
        public void Slab(Vector3 ctr, Vector3 size, Color top, Color side)
        {
            Vector3 h = size * 0.5f;
            Vector3 a = ctr + new Vector3(-h.x, h.y, -h.z), b = ctr + new Vector3(h.x, h.y, -h.z),
                    d = ctr + new Vector3(h.x, h.y, h.z), e = ctr + new Vector3(-h.x, h.y, h.z);
            Vector3 a0 = a - Vector3.up * size.y, b0 = b - Vector3.up * size.y, d0 = d - Vector3.up * size.y, e0 = e - Vector3.up * size.y;
            Tri(a, b, d, top, ctr); Tri(a, d, e, top, ctr);
            Tri(a0, b0, b, side, ctr); Tri(a0, b, a, side, ctr);
            Tri(b0, d0, d, side, ctr); Tri(b0, d, b, side, ctr);
            Tri(d0, e0, e, side, ctr); Tri(d0, e, d, side, ctr);
            Tri(e0, a0, a, side, ctr); Tri(e0, a, e, side, ctr);
        }

        /// <summary>Frustum from the base centre upwards. rTop = 0 makes a cone.</summary>
        public void Cyl(Vector3 b, float r, float h, int seg, Color col, float rTop = -1f, bool caps = true)
        {
            if (rTop < 0f) rTop = r;
            Vector3 ctr = b + Vector3.up * h * 0.5f;
            Vector3 top = b + Vector3.up * h;
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                Vector3 p0 = b + d0 * r, p1 = b + d1 * r, q0 = top + d0 * rTop, q1 = top + d1 * rTop;
                if (rTop > 0.0001f) { Tri(p0, p1, q1, col, ctr); Tri(p0, q1, q0, col, ctr); }
                else Tri(p0, p1, top, col, ctr);
                if (caps)
                {
                    Tri(b, p1, p0, col, ctr);
                    if (rTop > 0.0001f) Tri(top, q0, q1, col, ctr);
                }
            }
        }

        public void Cone(Vector3 b, float r, float h, int seg, Color col) => Cyl(b, r, h, seg, col, 0f);

        /// <summary>Low-poly UV sphere; scale stretches it into an ellipsoid.</summary>
        public void Sphere(Vector3 ctr, Vector3 scale, Color col, int seg = 8, int rings = 5)
        {
            for (int r = 0; r < rings; r++)
            {
                float t0 = Mathf.PI * r / rings, t1 = Mathf.PI * (r + 1) / rings;
                for (int s = 0; s < seg; s++)
                {
                    float p0 = Mathf.PI * 2f * s / seg, p1 = Mathf.PI * 2f * (s + 1) / seg;
                    Vector3 a = Pt(t0, p0), b = Pt(t0, p1), d = Pt(t1, p1), e = Pt(t1, p0);
                    a = ctr + Vector3.Scale(a, scale); b = ctr + Vector3.Scale(b, scale);
                    d = ctr + Vector3.Scale(d, scale); e = ctr + Vector3.Scale(e, scale);
                    if (r != 0) Tri(a, b, d, col, ctr);
                    if (r != rings - 1) Tri(a, d, e, col, ctr);
                }
            }
        }
        public void Sphere(Vector3 ctr, float rad, Color col, int seg = 8, int rings = 5) => Sphere(ctr, Vector3.one * rad, col, seg, rings);

        static Vector3 Pt(float theta, float phi) => new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi));

        /// <summary>Flat disc lying on the XZ plane facing up.</summary>
        public void Disc(Vector3 ctr, float r, int seg, Color col)
        {
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
                Tri(ctr, ctr + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * r, ctr + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * r, col, ctr - Vector3.up);
            }
        }

        /// <summary>Thin box between two points (bones, legs, sticks).</summary>
        public void Stick(Vector3 a, Vector3 b, float w, Color col)
        {
            Vector3 dir = b - a;
            float len = dir.magnitude;
            if (len < 0.0001f) return;
            Push((a + b) * 0.5f, Quaternion.LookRotation(dir).eulerAngles, Vector3.one);
            Box(Vector3.zero, new Vector3(w, w, len), col);
            Pop();
        }

        public Mesh ToMesh(string name = "mesh")
        {
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetColors(c);
            mesh.SetUVs(1, m);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
