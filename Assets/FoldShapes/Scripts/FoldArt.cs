using System.Collections.Generic;
using UnityEngine;

namespace FoldShapes
{
    /// <summary>Colours from the Shapes theme, materials and code-built meshes.</summary>
    public static class FoldArt
    {
        public static readonly Color Paper = Hex(0xF3EEE4);
        public static readonly Color Ink = Hex(0x141414);
        public static readonly Color White = Hex(0xFFFDF8);
        public static readonly Color Cobalt = Hex(0x2140FF);
        public static readonly Color Tomato = Hex(0xFF4B2B);
        public static readonly Color Sunflower = Hex(0xFFC21A);
        public static readonly Color Mint = Hex(0x00B386);
        public static readonly Color Pink = Hex(0xFF9EC4);

        public static Color Hex(int rgb)
        {
            return new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);
        }

        public static Color Tint(Color c, float towardPaper)
        {
            return Color.Lerp(c, Paper, towardPaper);
        }

        static Shader toon, ghost, xray;
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

        static Shader ToonShader
        {
            get
            {
                if (toon == null) toon = Resources.Load<Shader>("FoldShapes/FoldToon");
                if (toon == null) toon = Shader.Find("FoldShapes/Toon");
                return toon;
            }
        }

        static Shader GhostShader
        {
            get
            {
                if (ghost == null) ghost = Resources.Load<Shader>("FoldShapes/FoldGhost");
                if (ghost == null) ghost = Shader.Find("FoldShapes/Ghost");
                return ghost;
            }
        }

        /// <summary>Opaque toon material. outline=true gives the ink hull (front faces culled).</summary>
        public static Material Solid(Color c, bool tones = true, bool outline = false)
        {
            string key = "s" + ColorUtility.ToHtmlStringRGBA(c) + tones + outline;
            if (mats.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(ToonShader) { name = "Fold " + key };
            m.SetColor("_Color", c);
            m.SetFloat("_Toon", tones ? 1f : 0f);
            m.SetFloat("_Cull", outline ? 1f : 2f);
            m.SetFloat("_Shade", 0.76f);
            m.SetFloat("_Hi", 0.9f);
            mats[key] = m;
            return m;
        }

        /// <summary>The same opaque toon material, drawn after the x-ray pass so hidden pieces show through blocks.</summary>
        public static Material SolidLate(Color c, bool tones = true, bool outline = false)
        {
            string key = "l" + ColorUtility.ToHtmlStringRGBA(c) + tones + outline;
            if (mats.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(Solid(c, tones, outline)) { name = "Fold late " + key };
            m.renderQueue = 2002;
            mats[key] = m;
            return m;
        }

        static Shader XRayShader
        {
            get
            {
                if (xray == null) xray = Resources.Load<Shader>("FoldShapes/FoldXRay");
                if (xray == null) xray = Shader.Find("FoldShapes/XRay");
                return xray;
            }
        }

        /// <summary>Shared striped silhouette shown only where a piece is behind a block.</summary>
        public static Material XRay(Color c, float alpha)
        {
            c.a = alpha;
            string key = "x" + ColorUtility.ToHtmlStringRGBA(c);
            if (mats.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(XRayShader) { name = "Fold xray " + key };
            m.SetColor("_Color", c);
            m.renderQueue = 2001;
            mats[key] = m;
            return m;
        }

        /// <summary>A fresh see-through material (one per object so it can fade on its own).</summary>
        public static Material Ghost(Color c, float alpha)
        {
            var m = new Material(GhostShader) { name = "Fold ghost" };
            c.a = alpha;
            m.SetColor("_Color", c);
            return m;
        }

        // ------------------------------------------------------------------ meshes
        static Mesh cube, wire, sphere, torus, squareFrame, disc, halfDisc;

        public static Mesh Cube
        {
            get
            {
                if (cube != null) return cube;
                var v = new List<Vector3>();
                var n = new List<Vector3>();
                var t = new List<int>();
                AddBox(v, n, t, Vector3.zero, Vector3.one);
                cube = Build("FoldCube", v, n, t);
                return cube;
            }
        }

        /// <summary>The 12 edges of a unit cube as thin bars, for see-through blocks.</summary>
        public static Mesh Wire
        {
            get
            {
                if (wire != null) return wire;
                var v = new List<Vector3>();
                var n = new List<Vector3>();
                var t = new List<int>();
                // dashed edges: a corner piece at each end and one dash in the middle of every edge
                const float k = 0.1f;
                for (int a = 0; a < 3; a++)
                    for (int s1 = -1; s1 <= 1; s1 += 2)
                        for (int s2 = -1; s2 <= 1; s2 += 2)
                        {
                            int b1 = (a + 1) % 3, b2 = (a + 2) % 3;
                            float[] centres = { -0.5f + 0.105f, 0f, 0.5f - 0.105f };
                            float[] lengths = { 0.31f, 0.24f, 0.31f };
                            for (int d = 0; d < 3; d++)
                            {
                                var c = Vector3.zero;
                                var size = Vector3.one * k;
                                size[a] = lengths[d];
                                c[a] = centres[d];
                                c[b1] = 0.5f * s1;
                                c[b2] = 0.5f * s2;
                                AddBox(v, n, t, c, size);
                            }
                        }
                wire = Build("FoldWire", v, n, t);
                return wire;
            }
        }

        public static Mesh Sphere
        {
            get
            {
                if (sphere != null) return sphere;
                var v = new List<Vector3>();
                var n = new List<Vector3>();
                var t = new List<int>();
                const int lat = 18, lon = 28;
                for (int i = 0; i <= lat; i++)
                {
                    float a = Mathf.PI * i / lat;
                    for (int j = 0; j <= lon; j++)
                    {
                        float b = 2f * Mathf.PI * j / lon;
                        var p = new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Cos(a), Mathf.Sin(a) * Mathf.Sin(b));
                        v.Add(p * 0.5f);
                        n.Add(p);
                    }
                }
                for (int i = 0; i < lat; i++)
                    for (int j = 0; j < lon; j++)
                    {
                        int a0 = i * (lon + 1) + j, a1 = a0 + 1, b0 = a0 + lon + 1, b1 = b0 + 1;
                        t.Add(a0); t.Add(a1); t.Add(b0);
                        t.Add(a1); t.Add(b1); t.Add(b0);
                    }
                sphere = Build("FoldSphere", v, n, t);
                return sphere;
            }
        }

        public static Mesh Torus
        {
            get
            {
                if (torus != null) return torus;
                var v = new List<Vector3>();
                var n = new List<Vector3>();
                var t = new List<int>();
                const int segs = 36, ring = 12;
                const float R = 0.34f, r = 0.075f;
                for (int i = 0; i <= segs; i++)
                {
                    float a = 2f * Mathf.PI * i / segs;
                    var center = new Vector3(Mathf.Cos(a) * R, Mathf.Sin(a) * R, 0f);
                    var outDir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    for (int j = 0; j <= ring; j++)
                    {
                        float b = 2f * Mathf.PI * j / ring;
                        var dir = outDir * Mathf.Cos(b) + Vector3.forward * Mathf.Sin(b);
                        v.Add(center + dir * r);
                        n.Add(dir);
                    }
                }
                for (int i = 0; i < segs; i++)
                    for (int j = 0; j < ring; j++)
                    {
                        int a0 = i * (ring + 1) + j, a1 = a0 + 1, b0 = a0 + ring + 1, b1 = b0 + 1;
                        t.Add(a0); t.Add(b0); t.Add(a1);
                        t.Add(a1); t.Add(b0); t.Add(b1);
                    }
                torus = Build("FoldTorus", v, n, t);
                return torus;
            }
        }

        public static Mesh SquareFrame
        {
            get
            {
                if (squareFrame != null) return squareFrame;
                var v = new List<Vector3>();
                var n = new List<Vector3>();
                var t = new List<int>();
                const float s = 0.62f, k = 0.13f;
                AddBox(v, n, t, new Vector3(0, s / 2, 0), new Vector3(s + k, k, k));
                AddBox(v, n, t, new Vector3(0, -s / 2, 0), new Vector3(s + k, k, k));
                AddBox(v, n, t, new Vector3(s / 2, 0, 0), new Vector3(k, s - k, k));
                AddBox(v, n, t, new Vector3(-s / 2, 0, 0), new Vector3(k, s - k, k));
                squareFrame = Build("FoldSquareFrame", v, n, t);
                return squareFrame;
            }
        }

        /// <summary>A flat disc facing -z (towards the camera).</summary>
        public static Mesh Disc
        {
            get
            {
                if (disc != null) return disc;
                disc = BuildFan("FoldDisc", 0f, 2f * Mathf.PI, 48);
                return disc;
            }
        }

        public static Mesh HalfDisc
        {
            get
            {
                if (halfDisc != null) return halfDisc;
                halfDisc = BuildFan("FoldHalfDisc", 0f, Mathf.PI, 32);
                return halfDisc;
            }
        }

        static Mesh BuildFan(string name, float a0, float a1, int segs)
        {
            var v = new List<Vector3> { Vector3.zero };
            var n = new List<Vector3> { Vector3.back };
            var t = new List<int>();
            for (int i = 0; i <= segs; i++)
            {
                float a = Mathf.Lerp(a0, a1, i / (float)segs);
                v.Add(new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * 0.5f);
                n.Add(Vector3.back);
            }
            for (int i = 1; i <= segs; i++)
            {
                t.Add(0); t.Add(i + 1); t.Add(i);
            }
            return Build(name, v, n, t);
        }

        static void AddBox(List<Vector3> v, List<Vector3> n, List<int> t, Vector3 c, Vector3 size)
        {
            var h = size * 0.5f;
            Vector3[] normals = { Vector3.up, Vector3.down, Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
            foreach (var nn in normals)
            {
                Vector3 a, b;
                if (Mathf.Abs(nn.y) > 0.5f) { a = Vector3.right; b = Vector3.forward; }
                else if (Mathf.Abs(nn.x) > 0.5f) { a = Vector3.up; b = Vector3.forward; }
                else { a = Vector3.right; b = Vector3.up; }
                int start = v.Count;
                var fc = c + Vector3.Scale(nn, h);
                var ha = Vector3.Scale(a, h);
                var hb = Vector3.Scale(b, h);
                v.Add(fc - ha - hb); v.Add(fc + ha - hb); v.Add(fc + ha + hb); v.Add(fc - ha + hb);
                for (int k = 0; k < 4; k++) n.Add(nn);
                // Unity treats cross(v1 - v0, v2 - v0) as the front of a triangle; make it match nn.
                if (Vector3.Dot(Vector3.Cross(a, b), nn) > 0)
                {
                    t.Add(start); t.Add(start + 1); t.Add(start + 2);
                    t.Add(start); t.Add(start + 2); t.Add(start + 3);
                }
                else
                {
                    t.Add(start); t.Add(start + 2); t.Add(start + 1);
                    t.Add(start); t.Add(start + 3); t.Add(start + 2);
                }
            }
        }

        static Mesh Build(string name, List<Vector3> v, List<Vector3> n, List<int> t)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ objects
        public static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        /// <summary>A shape with a thick ink outline drawn as a slightly larger hull behind it.</summary>
        public static GameObject Outlined(string name, Transform parent, Mesh mesh, Color c, float outline = 0.12f, bool tones = true)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            MeshObject("fill", root.transform, mesh, Solid(c, tones));
            var hull = MeshObject("ink", root.transform, mesh, Solid(Ink, false, true));
            hull.transform.localScale = Vector3.one * (1f + outline);
            return root;
        }
    }
}
