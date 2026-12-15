using UnityEngine;

namespace DungeonDraft
{
    /// <summary>Background life: bats circling under the ceiling, now and then swooping low over the board.</summary>
    public class Bat : MonoBehaviour
    {
        Transform wingL, wingR;
        float t, speed, radiusX, radiusZ, height, phase, swoop = -1f, nextSwoop;
        Vector3 centre;

        static Mesh body, wing;

        static void Meshes()
        {
            if (body != null) return;
            var dark = Pal.H("1A1420");
            var mb = new MB();
            mb.Box(Vector3.zero, new Vector3(0.025f, 0.022f, 0.045f), dark);
            mb.Box(new Vector3(0, 0.008f, 0.028f), new Vector3(0.02f, 0.018f, 0.018f), dark);
            mb.Box(new Vector3(0.006f, 0.022f, 0.03f), new Vector3(0.005f, 0.012f, 0.004f), dark);
            mb.Box(new Vector3(-0.006f, 0.022f, 0.03f), new Vector3(0.005f, 0.012f, 0.004f), dark);
            body = mb.ToMesh("bat");
            mb = new MB();
            var w = Pal.H("2A1E30");
            mb.Quad(new Vector3(0, 0, 0.02f), new Vector3(0.075f, 0.005f, 0.012f), new Vector3(0.06f, 0f, -0.03f), new Vector3(0, 0, -0.02f), w, Vector3.up);
            mb.Quad(new Vector3(0, 0, -0.02f), new Vector3(0.06f, 0f, -0.03f), new Vector3(0.075f, 0.005f, 0.012f), new Vector3(0, 0, 0.02f), w, Vector3.down);
            wing = mb.ToMesh("batwing");
        }

        public static void Spawn(Transform parent, Material mat, int count)
        {
            Meshes();
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("bat");
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = body;
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                var b = go.AddComponent<Bat>();
                b.wingL = Part(go.transform, mat, true);
                b.wingR = Part(go.transform, mat, false);
                b.centre = new Vector3(Random.Range(-0.4f, 0.4f), 0f, Random.Range(1.2f, 3f));
                b.radiusX = Random.Range(2.2f, 2.9f);
                b.radiusZ = Random.Range(2.4f, 3.4f);
                b.height = Random.Range(2.6f, 3.2f);
                b.speed = Random.Range(0.35f, 0.6f) * (Random.value < 0.5f ? -1f : 1f);
                b.phase = Random.Range(0f, 6.28f);
                b.nextSwoop = Random.Range(4f, 14f);
                go.transform.localScale = Vector3.one * 1.6f;
            }
        }

        static Transform Part(Transform parent, Material mat, bool left)
        {
            var go = new GameObject(left ? "wingL" : "wingR");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = wing;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (left) go.transform.localScale = new Vector3(-1, 1, 1);
            return go.transform;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            t += dt * speed;
            float a = t + phase;
            var p = centre + new Vector3(Mathf.Cos(a) * radiusX, height + Mathf.Sin(a * 3.1f) * 0.12f, Mathf.Sin(a) * radiusZ);
            // a swoop: dive low across the board for a moment
            nextSwoop -= dt;
            if (nextSwoop <= 0f && swoop < 0f) { swoop = 0f; nextSwoop = Random.Range(8f, 18f); }
            if (swoop >= 0f)
            {
                swoop += dt / 2.2f;
                p.y -= Mathf.Sin(Mathf.Clamp01(swoop) * Mathf.PI) * (height - 2.0f);
                p.x *= 1f - Mathf.Sin(Mathf.Clamp01(swoop) * Mathf.PI) * 0.3f;
                if (swoop >= 1f) swoop = -1f;
            }
            // never fly through the camera's view up close
            var cam = Camera.main;
            if (cam != null && (cam.transform.position - p).sqrMagnitude < 2.25f) p.y += 1.5f;
            var prev = transform.localPosition;
            transform.localPosition = p;
            var d = p - prev;
            if (d.sqrMagnitude > 1e-8f) transform.localRotation = Quaternion.LookRotation(d.normalized) * Quaternion.Euler(0, 0, Mathf.Sin(a * 2f) * 20f);
            float flap = Mathf.Sin(Time.time * 22f + phase) * 55f;
            wingL.localRotation = Quaternion.Euler(0, 0, -flap);
            wingR.localRotation = Quaternion.Euler(0, 0, flap);
        }
    }
}
