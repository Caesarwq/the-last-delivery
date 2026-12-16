using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Ödev kalemi için gerçek kalem modeli: altıgen sarı gövde, açılmış ahşap uç, grafit, metal bilezik ve pembe silgi.
    /// Builder'daki ince kutunun (0.008 x 0.008 x 0.15) içine kurulur; kutunun görüntüsü gizlenir. Uç +Z ucundadır.
    /// </summary>
    public static class PencilModel
    {
        public static void Ensure(Transform pencil)
        {
            if (pencil == null || pencil.Find("PencilModel") != null) return;
            var r = pencil.GetComponent<Renderer>();
            if (r != null) r.enabled = false;
            Vector3 s = pencil.localScale;
            var holder = new GameObject("PencilModel").transform;
            holder.SetParent(pencil, false);
            // Kutunun ölçeği geri alınır: modelin içi metre cinsinden kurulur.
            holder.localScale = new Vector3(1f / Mathf.Max(s.x, 1e-4f), 1f / Mathf.Max(s.y, 1e-4f), 1f / Mathf.Max(s.z, 1e-4f));
            float half = 0.075f;
            Part(holder, "Eraser", 12, 0.0037f, 0.0037f, -half, -half + 0.009f, new Color(0.86f, 0.52f, 0.55f), 0.1f, 0f);
            Part(holder, "Ferrule", 12, 0.0044f, 0.0044f, -half + 0.009f, -half + 0.019f, new Color(0.7f, 0.7f, 0.66f), 0.6f, 0.8f);
            Part(holder, "Body", 6, 0.0042f, 0.0042f, -half + 0.019f, half - 0.023f, new Color(0.93f, 0.72f, 0.12f), 0.35f, 0f);
            Part(holder, "Wood", 6, 0.0042f, 0.0013f, half - 0.023f, half - 0.006f, new Color(0.85f, 0.68f, 0.48f), 0.05f, 0f);
            Part(holder, "Graphite", 6, 0.0013f, 0.0002f, half - 0.006f, half, new Color(0.13f, 0.13f, 0.14f), 0.5f, 0.3f);
        }

        static void Part(Transform parent, string name, int sides, float r0, float r1, float z0, float z1, Color color, float smooth, float metal)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = Frustum(sides, r0, r1, z0, z1);
            var mr = go.AddComponent<MeshRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return;
            var m = new Material(shader);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        /// <summary>Z ekseni boyunca, düz yüzlü (köşeli) kesik koni; iki ucu kapalı.</summary>
        static Mesh Frustum(int sides, float r0, float r1, float z0, float z1)
        {
            var v = new System.Collections.Generic.List<Vector3>();
            var n = new System.Collections.Generic.List<Vector3>();
            var tri = new System.Collections.Generic.List<int>();
            float off = Mathf.PI / sides; // altıgenin düz yüzü üstte dursun
            for (int i = 0; i < sides; i++)
            {
                float a0 = off + i * Mathf.PI * 2f / sides, a1 = off + (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f), d1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f);
                Vector3 p0 = d0 * r0 + Vector3.forward * z0, p1 = d1 * r0 + Vector3.forward * z0;
                Vector3 p2 = d1 * r1 + Vector3.forward * z1, p3 = d0 * r1 + Vector3.forward * z1;
                Vector3 normal = Vector3.Cross(p1 - p0, p3 - p0).normalized;
                if (Vector3.Dot(normal, d0 + d1) < 0f) normal = -normal;
                int b = v.Count;
                v.Add(p0); v.Add(p1); v.Add(p2); v.Add(p3);
                for (int k = 0; k < 4; k++) n.Add(normal);
                // Dışa bakan yüz (Unity: ön yüzün normali Cross(b - a, c - a)).
                tri.Add(b); tri.Add(b + 1); tri.Add(b + 3);
                tri.Add(b + 1); tri.Add(b + 2); tri.Add(b + 3);
                // Kapaklar.
                Cap(v, n, tri, Vector3.forward * z0, p0, p1, Vector3.back);
                if (r1 > 0.0003f) Cap(v, n, tri, Vector3.forward * z1, p3, p2, Vector3.forward);
            }
            var mesh = new Mesh { name = "PencilPart" };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static void Cap(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<Vector3> n, System.Collections.Generic.List<int> tri,
            Vector3 c, Vector3 a, Vector3 b, Vector3 normal)
        {
            int i = v.Count;
            v.Add(c); v.Add(a); v.Add(b);
            n.Add(normal); n.Add(normal); n.Add(normal);
            // Ön yüzün normali Cross(a - c, b - c) olacak şekilde sıralanır.
            if (Vector3.Dot(Vector3.Cross(a - c, b - c), normal) > 0f) { tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); }
            else { tri.Add(i); tri.Add(i + 2); tri.Add(i + 1); }
        }
    }
}
