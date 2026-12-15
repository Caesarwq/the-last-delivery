using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;

namespace TheLastDelivery.EditorTools
{
    /// <summary>
    /// Blokaj için basit mesh'ler üretir: kutu, beşik çatı (prizma) ve koni.
    /// UV'ler metre cinsindendir; böylece doku, nesne ne kadar büyük olursa olsun aynı ölçekte tekrar eder.
    /// Üretilen mesh'ler Assets/TheLastDelivery/Generated/Meshes içine kaydedilir ve aynı boyut tekrar kullanılır.
    /// </summary>
    public static class ProcMesh
    {
        const string Folder = "Assets/TheLastDelivery/Generated/Meshes";

        static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();

        /// <summary>Önbelleği temizler ve mesh klasörünü hazırlar. Toplu üretimden önce çağrılmalı.</summary>
        public static void Prepare()
        {
            Cache.Clear();
            EnsureFolder(Folder);
        }

        static string Key(string kind, params float[] values)
        {
            var parts = new List<string> { kind };
            foreach (float v in values) parts.Add(v.ToString("0.###", CultureInfo.InvariantCulture));
            return string.Join("_", parts);
        }

        static Mesh GetOrCreate(string key, System.Func<Mesh> build)
        {
            if (Cache.TryGetValue(key, out Mesh cached) && cached != null) return cached;

            string path = Folder + "/" + key + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                EnsureFolder(Folder);
                mesh = build();
                mesh.name = key;
                AssetDatabase.CreateAsset(mesh, path);
            }
            Cache[key] = mesh;
            return mesh;
        }

        // ---------- Kutu ----------

        public static Mesh Box(Vector3 size)
        {
            size = new Vector3(Round(size.x), Round(size.y), Round(size.z));
            return GetOrCreate(Key("Box", size.x, size.y, size.z), () => BuildBox(size));
        }

        static Mesh BuildBox(Vector3 size)
        {
            var b = new Builder();
            Vector3 h = size * 0.5f;
            // Her yüz: dışa bakan normal, "yukarı" yönü, yarı genişlik, yarı yükseklik.
            b.Face(new Vector3(h.x, 0, 0), Vector3.right, Vector3.up, h.z, h.y);
            b.Face(new Vector3(-h.x, 0, 0), Vector3.left, Vector3.up, h.z, h.y);
            b.Face(new Vector3(0, 0, h.z), Vector3.forward, Vector3.up, h.x, h.y);
            b.Face(new Vector3(0, 0, -h.z), Vector3.back, Vector3.up, h.x, h.y);
            b.Face(new Vector3(0, h.y, 0), Vector3.up, Vector3.forward, h.x, h.z);
            b.Face(new Vector3(0, -h.y, 0), Vector3.down, Vector3.forward, h.x, h.z);
            return b.ToMesh();
        }

        // ---------- Beşik çatı (sırt X ekseni boyunca) ----------

        public static Mesh GableRoof(float width, float depth, float height)
        {
            width = Round(width); depth = Round(depth); height = Round(height);
            return GetOrCreate(Key("Roof", width, depth, height), () => BuildRoof(width, depth, height));
        }

        static Mesh BuildRoof(float w, float d, float h)
        {
            var b = new Builder();
            float hw = w * 0.5f, hd = d * 0.5f;
            float slope = Mathf.Sqrt(hd * hd + h * h);

            // Ön eğim (-z tarafı).
            b.Quad(new Vector3(-hw, 0, -hd), new Vector3(-hw, h, 0), new Vector3(hw, h, 0), new Vector3(hw, 0, -hd),
                new Vector2(0, 0), new Vector2(0, slope), new Vector2(w, slope), new Vector2(w, 0));
            // Arka eğim (+z tarafı).
            b.Quad(new Vector3(hw, 0, hd), new Vector3(hw, h, 0), new Vector3(-hw, h, 0), new Vector3(-hw, 0, hd),
                new Vector2(0, 0), new Vector2(0, slope), new Vector2(w, slope), new Vector2(w, 0));
            // Üçgen alınlıklar.
            b.Tri(new Vector3(hw, 0, -hd), new Vector3(hw, h, 0), new Vector3(hw, 0, hd),
                new Vector2(0, 0), new Vector2(hd, h), new Vector2(d, 0));
            b.Tri(new Vector3(-hw, 0, hd), new Vector3(-hw, h, 0), new Vector3(-hw, 0, -hd),
                new Vector2(0, 0), new Vector2(hd, h), new Vector2(d, 0));
            // Alt yüz (saçak altı).
            b.Face(Vector3.zero, Vector3.down, Vector3.forward, hw, hd);
            return b.ToMesh();
        }

        // ---------- Koni (ağaç tepesi) ----------

        public static Mesh Cone(float radius, float height, int sides = 7)
        {
            radius = Round(radius); height = Round(height);
            return GetOrCreate(Key("Cone", radius, height, sides), () => BuildCone(radius, height, sides));
        }

        static Mesh BuildCone(float r, float h, int sides)
        {
            var b = new Builder();
            Vector3 apex = new Vector3(0, h, 0);
            float circumference = 2f * Mathf.PI * r;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * r, 0, Mathf.Sin(a0) * r);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * r, 0, Mathf.Sin(a1) * r);
                float u0 = circumference * i / sides, u1 = circumference * (i + 1) / sides;
                b.Tri(apex, p1, p0, new Vector2((u0 + u1) * 0.5f, h), new Vector2(u1, 0), new Vector2(u0, 0));
            }
            // Taban.
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * r, 0, Mathf.Sin(a0) * r);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * r, 0, Mathf.Sin(a1) * r);
                b.Tri(Vector3.zero, p0, p1, Vector2.zero, new Vector2(p0.x, p0.z), new Vector2(p1.x, p1.z));
            }
            return b.ToMesh();
        }

        // ---------- Yardımcılar ----------

        static float Round(float v) => Mathf.Round(v * 1000f) / 1000f;

        static void EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        class Builder
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Vector2> uvs = new List<Vector2>();
            readonly List<int> tris = new List<int>();

            /// <summary>Merkezi, dışa bakan normali ve "yukarı" yönü verilen dikdörtgen yüz.</summary>
            public void Face(Vector3 center, Vector3 normal, Vector3 up, float halfWidth, float halfHeight)
            {
                Vector3 right = Vector3.Cross(up, -normal).normalized;
                Vector3 bl = center - right * halfWidth - up * halfHeight;
                Vector3 tl = center - right * halfWidth + up * halfHeight;
                Vector3 tr = center + right * halfWidth + up * halfHeight;
                Vector3 br = center + right * halfWidth - up * halfHeight;
                float w = halfWidth * 2f, h = halfHeight * 2f;
                Quad(bl, tl, tr, br, new Vector2(0, 0), new Vector2(0, h), new Vector2(w, h), new Vector2(w, 0));
            }

            /// <summary>Dışarıdan bakınca saat yönünde verilmiş dört köşe: sol alt, sol üst, sağ üst, sağ alt.</summary>
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                uvs.Add(ua); uvs.Add(ub); uvs.Add(uc); uvs.Add(ud);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }

            /// <summary>Dışarıdan bakınca saat yönünde verilmiş üçgen.</summary>
            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                uvs.Add(ua); uvs.Add(ub); uvs.Add(uc);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            }

            public Mesh ToMesh()
            {
                var mesh = new Mesh();
                mesh.SetVertices(verts);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
