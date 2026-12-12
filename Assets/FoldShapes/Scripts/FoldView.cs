using System.Collections.Generic;
using UnityEngine;

namespace FoldShapes
{
    /// <summary>Builds and animates the shapes for one level. The whole world sits under one root that
    /// squashes along the camera's depth axis when the player folds.</summary>
    public sealed class FoldView : MonoBehaviour
    {
        sealed class BlockVis
        {
            public Vector3Int p;
            public Cell cell;
            public GameObject solid, ghost;
            public float delay;
            public Transform t;
        }

        sealed class Path
        {
            public Transform t;
            public Vector3[] pts;
            public float[] at; // where each point sits along the path, 0 to 1
            public float start, dur;
        }

        public Transform Root { get; private set; }
        public Vector3 Pivot { get; private set; }
        public float Busy => Mathf.Max(0f, pathEnd - Time.time);

        FoldLevel L;
        readonly List<BlockVis> blocks = new List<BlockVis>();
        readonly List<Transform> boxVis = new List<Transform>();
        readonly List<Vector3Int> boxPos = new List<Vector3Int>();
        Transform[] bodyT;
        Transform[] goalT;
        Renderer[] goalR;
        Renderer[] padR;
        GameObject[] bodyShadow;
        // each piece's parts and their resting heights, kept so the idle bob reads no names every frame
        Transform[][] bodyParts;
        float[][] partBaseY;
        readonly List<Renderer> lockBars = new List<Renderer>();
        readonly List<GameObject> pictureCells = new List<GameObject>();
        readonly GameObject[] windowFrames = new GameObject[4];
        GameObject lockFrame;
        readonly List<Path> paths = new List<Path>();
        float pathEnd;
        float builtAt;
        bool lockWasOpen;
        public float depthScale = 1f;
        public int squashSide;
        Vector3Int[] lastBodies3;

        readonly List<Material> ownMats = new List<Material>();

        Material Own(Material m) { ownMats.Add(m); return m; }

        public void Clear()
        {
            foreach (var m in ownMats) if (m != null) Destroy(m);
            ownMats.Clear();
            if (Root != null) Destroy(Root.gameObject);
            Root = null;
            blocks.Clear();
            boxVis.Clear();
            boxPos.Clear();
            paths.Clear();
            lockBars.Clear();
            pictureCells.Clear();
            for (int i = 0; i < 4; i++) windowFrames[i] = null;
            lockFrame = null;
        }

        Vector3 Local(Vector3 world) { return world - Pivot; }

        public void Build(FoldLevel level, FoldState st)
        {
            Clear();
            L = level;
            Pivot = new Vector3((L.W - 1) * 0.5f, (L.H - 1) * 0.5f, (L.D - 1) * 0.5f);
            var rootGo = new GameObject("Fold World");
            Root = rootGo.transform;
            Root.SetParent(transform, false);
            Root.position = Pivot;
            builtAt = Time.time;

            for (int x = 0; x < L.W; x++)
                for (int y = 0; y < L.H; y++)
                    for (int z = 0; z < L.D; z++)
                    {
                        var c = L.cells[x, y, z];
                        if (c == Cell.Empty) continue;
                        var p = new Vector3Int(x, y, z);
                        var holder = new GameObject("cell " + x + "," + y + "," + z).transform;
                        holder.SetParent(Root, false);
                        holder.localPosition = Local(p);
                        var bv = new BlockVis { p = p, cell = c, t = holder, delay = 0.025f * (x + z) + 0.05f * y };
                        Color col = c == Cell.Block ? FoldArt.White : c == Cell.Blue ? FoldArt.Cobalt : c == Cell.Red ? FoldArt.Tomato : FoldArt.Pink;
                        bv.solid = FoldArt.Outlined("solid", holder, FoldArt.Cube, col, 0.1f);
                        bv.solid.transform.localScale = Vector3.one * 0.98f;
                        if (c != Cell.Block)
                        {
                            var g = new GameObject("ghost");
                            g.transform.SetParent(holder, false);
                            FoldArt.MeshObject("fill", g.transform, FoldArt.Cube, Own(FoldArt.Ghost(col, c == Cell.Pink ? 0.12f : 0.18f))).transform.localScale = Vector3.one * 0.9f;
                            var edge = c == Cell.Pink ? new Color(0.85f, 0.38f, 0.58f) : col * 0.7f;
                            edge.a = 1f;
                            FoldArt.MeshObject("edges", g.transform, FoldArt.Wire, FoldArt.Solid(edge, false)).transform.localScale = Vector3.one * 0.94f;
                            bv.ghost = g;
                        }
                        holder.localScale = Vector3.zero;
                        blocks.Add(bv);
                    }

            for (int i = 0; i < st.boxes.Count; i++)
            {
                var b = FoldArt.Outlined("cube", Root, FoldArt.Cube, FoldArt.Sunflower, 0.12f).transform;
                b.localScale = Vector3.one * 0.86f;
                b.localPosition = Local(st.boxes[i]);
                // an ink square on each face, like a printed crate mark
                var mark = FoldArt.MeshObject("mark", b, FoldArt.Cube, FoldArt.Solid(FoldArt.Tint(FoldArt.Sunflower, -0.0f) * 0.82f, false));
                mark.transform.localScale = new Vector3(1.02f, 0.36f, 1.02f);
                boxVis.Add(b);
                boxPos.Add(st.boxes[i]);
            }

            int nb = L.bodies.Count;
            bodyT = new Transform[nb];
            landAt = new float[nb];
            landBig = new bool[nb];
            for (int i = 0; i < nb; i++) landAt[i] = -10f;
            bodyShadow = new GameObject[nb];
            for (int i = 0; i < nb; i++)
            {
                var holder = new GameObject(i == 0 ? "ball" : "twin cube").transform;
                holder.SetParent(Root, false);
                // pieces draw after their x-ray silhouette, which shows them wherever a block is in front
                if (i == 0)
                {
                    var s = FoldArt.MeshObject("ink", holder, FoldArt.Sphere, FoldArt.SolidLate(FoldArt.Ink, false));
                    s.transform.localScale = Vector3.one * 0.74f;
                    var rim = FoldArt.MeshObject("rim", holder, FoldArt.Sphere, FoldArt.SolidLate(FoldArt.White, false, true));
                    rim.transform.localScale = Vector3.one * 0.84f;
                    var hl = FoldArt.MeshObject("shine", holder, FoldArt.Sphere, FoldArt.SolidLate(FoldArt.White, false));
                    hl.transform.localScale = Vector3.one * 0.17f;
                    hl.transform.localPosition = new Vector3(-0.13f, 0.17f, -0.25f);
                    var xr = FoldArt.MeshObject("xray", holder, FoldArt.Sphere, FoldArt.XRay(FoldArt.Ink, 0.55f));
                    xr.transform.localScale = Vector3.one * 0.72f;
                }
                else
                {
                    var c = FoldArt.MeshObject("ink", holder, FoldArt.Cube, FoldArt.SolidLate(FoldArt.Ink, false));
                    c.transform.localScale = Vector3.one * 0.68f;
                    var rim = FoldArt.MeshObject("rim", holder, FoldArt.Cube, FoldArt.SolidLate(FoldArt.White, false, true));
                    rim.transform.localScale = Vector3.one * 0.78f;
                    var hl = FoldArt.MeshObject("shine", holder, FoldArt.Cube, FoldArt.SolidLate(FoldArt.White, false));
                    hl.transform.localScale = new Vector3(0.2f, 0.06f, 0.2f);
                    hl.transform.localPosition = new Vector3(-0.15f, 0.35f, -0.15f);
                    var xr = FoldArt.MeshObject("xray", holder, FoldArt.Cube, FoldArt.XRay(FoldArt.Ink, 0.55f));
                    xr.transform.localScale = Vector3.one * 0.66f;
                }
                holder.localPosition = Local(st.bodies3[i]);
                bodyT[i] = holder;
                // a hard, flat shadow like the cards in the HUD: one solid shape, no soft edge
                var sh = FoldArt.MeshObject("shadow", Root, FoldArt.Disc, FoldArt.Solid(FoldArt.Tint(FoldArt.Ink, 0.72f), false));
                sh.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                sh.transform.localScale = Vector3.one * 0.7f;
                bodyShadow[i] = sh;
            }
            bodyParts = new Transform[nb][];
            partBaseY = new float[nb][];
            for (int i = 0; i < nb; i++)
            {
                int n = bodyT[i].childCount;
                bodyParts[i] = new Transform[n];
                partBaseY[i] = new float[n];
                for (int c = 0; c < n; c++)
                {
                    bodyParts[i][c] = bodyT[i].GetChild(c);
                    partBaseY[i][c] = bodyParts[i][c].localPosition.y;
                }
            }
            lastBodies3 = (Vector3Int[])st.bodies3.Clone();

            goalT = new Transform[nb];
            goalR = new Renderer[nb];
            padR = new Renderer[nb];
            for (int i = 0; i < nb; i++)
            {
                var g = FoldArt.MeshObject(i == 0 ? "ball target" : "cube target", Root, i == 0 ? FoldArt.Torus : FoldArt.SquareFrame, FoldArt.SolidLate(FoldArt.Mint));
                g.transform.localPosition = Local(L.goals[i]);
                var gx = FoldArt.MeshObject("xray", g.transform, i == 0 ? FoldArt.Torus : FoldArt.SquareFrame, FoldArt.XRay(FoldArt.Mint, 0.75f));
                gx.transform.localScale = Vector3.one * 1.08f;
                goalT[i] = g.transform;
                goalR[i] = g.GetComponent<Renderer>();
                // Flat painted spot under the target: opaque, no transparency, so it never reads as a glow.
                var pad = FoldArt.MeshObject("pad", Root, FoldArt.Disc, FoldArt.Solid(FoldArt.Mint, false)); // shared cached material: not Own()
                pad.transform.localPosition = Local(L.goals[i]) + new Vector3(0f, -0.475f, 0f);
                pad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                pad.transform.localScale = Vector3.one * 0.56f;
                padR[i] = pad.GetComponent<Renderer>();
            }

            if (L.lockInfo != null) BuildLockFrame();
            BuildWindowFrames();
            lockWasOpen = FoldRules.LockOpen(L, st.boxes);
            UpdateLockLook(lockWasOpen, true);
            depthScale = 1f;
            ApplySquash();
            SetFlatLook(false, st.side);
        }

        void BuildLockFrame()
        {
            var lk = L.lockInfo;
            int s = lk.side;
            var f = (Vector3)FoldRules.F[s];
            var r = (Vector3)FoldRules.R[s];
            int minDepth = int.MaxValue;
            for (int x = 0; x < L.W; x++)
                for (int z = 0; z < L.D; z++)
                    minDepth = Mathf.Min(minDepth, FoldLevel.Dot(new Vector3Int(x, 0, z), FoldRules.F[s]));
            float d = minDepth - 0.75f;
            float u0 = lk.u0 - 0.5f, u1 = lk.u0 + lk.w - 0.5f;
            float y0 = lk.y0 - 0.5f, y1 = lk.y0 + lk.h - 0.5f;
            const float k = 0.11f;
            System.Func<float, float, Vector3> P = (u, y) => r * u + Vector3.up * y + f * d;
            var frame = new GameObject("picture frame").transform;
            frame.SetParent(Root, false);
            lockFrame = frame.gameObject;
            void Bar(Vector3 a, Vector3 b)
            {
                var go = FoldArt.MeshObject("bar", frame, FoldArt.Cube, FoldArt.Solid(FoldArt.Ink, false));
                var mid = (a + b) * 0.5f;
                go.transform.localPosition = Local(mid);
                var size = new Vector3(k, k, k);
                var dv = b - a;
                size += new Vector3(Mathf.Abs(dv.x), Mathf.Abs(dv.y), Mathf.Abs(dv.z));
                go.transform.localScale = size;
                lockBars.Add(go.GetComponent<Renderer>());
            }
            Bar(P(u0, y0), P(u1, y0));
            Bar(P(u0, y1), P(u1, y1));
            Bar(P(u0, y0), P(u0, y1));
            Bar(P(u1, y0), P(u1, y1));
            foreach (var c in lk.target)
            {
                // a mint outline square where the picture wants a filled cell
                var go = new GameObject("picture cell");
                go.transform.SetParent(frame, false);
                go.transform.localPosition = Local(P(c.x, c.y));
                const float e = 0.39f, t = 0.08f;
                Vector3[] mids = { r * 0f + Vector3.up * e, r * 0f - Vector3.up * e, r * e, -r * e };
                Vector3[] sizes = { r * (2 * e + t) + Vector3.up * t, r * (2 * e + t) + Vector3.up * t, r * t + Vector3.up * (2 * e + t), r * t + Vector3.up * (2 * e + t) };
                for (int j = 0; j < 4; j++)
                {
                    var bar = FoldArt.MeshObject("edge", go.transform, FoldArt.Cube, FoldArt.Solid(FoldArt.Mint, false));
                    bar.transform.localPosition = mids[j];
                    var sz = sizes[j] + f * 0.04f;
                    bar.transform.localScale = new Vector3(Mathf.Abs(sz.x), Mathf.Abs(sz.y), Mathf.Abs(sz.z));
                }
                pictureCells.Add(go);
            }
        }

        int TopY()
        {
            int top = 0;
            for (int x = 0; x < L.W; x++)
                for (int y = 0; y < L.H; y++)
                    for (int z = 0; z < L.D; z++)
                        if (L.cells[x, y, z] != Cell.Empty) top = Mathf.Max(top, y);
            return top;
        }

        /// <summary>A coloured frame round each side that has a window, so the window is visible in the world.</summary>
        void BuildWindowFrames()
        {
            for (int s = 0; s < 4; s++)
            {
                if (L.window[s] == Cell.Empty) continue;
                var f = (Vector3)FoldRules.F[s];
                var r = (Vector3)FoldRules.R[s];
                int minDepth = int.MaxValue;
                for (int x = 0; x < L.W; x++)
                    for (int z = 0; z < L.D; z++)
                        minDepth = Mathf.Min(minDepth, FoldLevel.Dot(new Vector3Int(x, 0, z), FoldRules.F[s]));
                float d = minDepth - 0.62f;
                float u0 = L.uMin[s] - 0.5f, u1 = L.uMax[s] + 0.5f, y0 = -0.5f, y1 = TopY() + 0.5f;
                var colr = L.window[s] == Cell.Blue ? FoldArt.Cobalt : FoldArt.Tomato;
                var frame = new GameObject("window frame " + s).transform;
                frame.SetParent(Root, false);
                windowFrames[s] = frame.gameObject;
                Vector3 P(float u, float y) { return r * u + Vector3.up * y + f * d; }
                void Bar(Vector3 a, Vector3 b)
                {
                    // coloured bar inside a slightly larger ink hull, both stretched on their own (no uniform hull scale)
                    var dv = b - a;
                    const float k = 0.14f;
                    var size = new Vector3(Mathf.Abs(dv.x) + k, Mathf.Abs(dv.y) + k, Mathf.Abs(dv.z) + k);
                    var fill = FoldArt.MeshObject("bar", frame, FoldArt.Cube, FoldArt.Solid(colr, false));
                    fill.transform.localPosition = Local((a + b) * 0.5f);
                    fill.transform.localScale = size;
                    var hull = FoldArt.MeshObject("bar ink", frame, FoldArt.Cube, FoldArt.Solid(FoldArt.Ink, false, true));
                    hull.transform.localPosition = Local((a + b) * 0.5f);
                    hull.transform.localScale = size + Vector3.one * 0.08f;
                }
                Bar(P(u0, y0), P(u1, y0));
                Bar(P(u0, y0), P(u0, y1));
                Bar(P(u1, y0), P(u1, y1));
            }
        }

        void UpdateLockLook(bool open, bool force = false)
        {
            if (L == null) return;
            for (int i = 0; i < goalR.Length; i++)
            {
                goalR[i].sharedMaterial = FoldArt.SolidLate(open ? FoldArt.Mint : FoldArt.Tint(FoldArt.Ink, 0.55f));
                // the spot under the target greys out with it, so a locked target never looks open
                if (padR != null && i < padR.Length && padR[i] != null)
                    padR[i].sharedMaterial = FoldArt.Solid(open ? FoldArt.Mint : FoldArt.Tint(FoldArt.Ink, 0.7f), false);
            }
            foreach (var b in lockBars) b.sharedMaterial = FoldArt.Solid(open ? FoldArt.Mint : FoldArt.Ink, false);
        }

        /// <summary>Which blocks look real: pink only when flat, tinted ones flat only through a matching window.</summary>
        static readonly int FlatId = Shader.PropertyToID("_FoldFlat");

        public void SetFlatLook(bool flat, int side)
        {
            foreach (var b in blocks)
            {
                if (b.ghost == null) continue;
                bool real;
                if (b.cell == Cell.Pink) real = flat;
                else real = !flat || L.window[side] == b.cell;
                b.solid.SetActive(real);
                b.ghost.SetActive(!real);
            }
            if (bodyShadow != null) foreach (var s in bodyShadow) s.SetActive(!flat);
            bool showPicture = flat && L.lockInfo != null && side == L.lockInfo.side;
            foreach (var p in pictureCells) p.SetActive(showPicture);
            if (lockFrame != null) lockFrame.SetActive(showPicture);
            for (int i = 0; i < 4; i++)
                if (windowFrames[i] != null) windowFrames[i].SetActive(!flat || i == side);
            Shader.SetGlobalFloat(FlatId, flat ? 1f : 0f);
        }

        float[] landAt;
        bool[] landBig;

        /// <summary>World position of a shape (ball or twin cube), for screen effects.</summary>
        public Vector3 BodyPos(int i) { return bodyT != null && i < bodyT.Length ? bodyT[i].position : Vector3.zero; }

        /// <summary>World position of a target ring.</summary>
        public Vector3 GoalPos(int i) { return goalT != null && i < goalT.Length ? goalT[i].position : Vector3.zero; }

        float punchAt = -10f;

        /// <summary>Bounce the whole picture once.</summary>
        public void Punch() { punchAt = Time.time; }

        /// <summary>Make the shapes squash as if they had just landed (after a fold or unfold).</summary>
        public void Thump() { if (landAt != null) for (int i = 0; i < landAt.Length; i++) { landAt[i] = Time.time; landBig[i] = true; } }

        public void ApplySquash()
        {
            if (Root == null) return;
            var f = FoldRules.F[squashSide];
            float k = Mathf.Max(0.02f, depthScale);
            // a short bounce of the whole picture when a fold or unfold lands
            float px = (Time.time - punchAt) / 0.3f;
            float q = px >= 0f && px < 1f ? 1f + 0.035f * Mathf.Sin(px * Mathf.PI) * (1f - px) : 1f;
            Root.localScale = f.x != 0 ? new Vector3(k, q, q) : new Vector3(q, q, k);
        }

        // ------------------------------------------------------------------ motion
        public Vector3 BodyWorld(FoldState st, int i)
        {
            if (!st.flat) return st.bodies3[i];
            var c = st.bodies2[i];
            int s = st.side;
            var keep = st.bodies3[i];
            int depth = FoldLevel.Dot(keep, FoldRules.F[s]);
            return (Vector3)FoldRules.R[s] * c.x + Vector3.up * c.y + (Vector3)FoldRules.F[s] * depth;
        }

        void AddPath(Transform t, float dur, params Vector3[] pts)
        {
            for (int k = paths.Count - 1; k >= 0; k--) if (paths[k].t == t) paths.RemoveAt(k);
            var at = new float[pts.Length];
            float total = 0f;
            for (int k = 1; k < pts.Length; k++) { total += Vector3.Distance(pts[k - 1], pts[k]); at[k] = total; }
            for (int k = 1; k < pts.Length; k++) at[k] = total > 0f ? at[k] / total : 1f;
            paths.Add(new Path { t = t, pts = pts, at = at, start = Time.time, dur = dur });
            pathEnd = Mathf.Max(pathEnd, Time.time + dur);
        }

        static Vector3[] Route(Vector3 a, Vector3 b)
        {
            if (Mathf.Abs(a.y - b.y) < 0.01f) return new[] { a, b };
            if (b.y > a.y) return new[] { a, new Vector3(a.x, b.y + 0.12f, a.z), b };
            return new[] { a, new Vector3(b.x, a.y, b.z), b };
        }

        /// <summary>Animate shapes and cubes from one state to the next. Returns the time it takes.</summary>
        public float Animate(FoldState from, FoldState to, float stepTime)
        {
            float longest = 0f;
            for (int i = 0; i < bodyT.Length; i++)
            {
                var a = Local(BodyWorld(from, i));
                var b = Local(BodyWorld(to, i));
                if ((a - b).sqrMagnitude < 0.0001f) continue;
                var pts = Route(a, b);
                float dur = stepTime * (pts.Length == 2 ? 1f : 1.55f) + Mathf.Max(0f, (a.y - b.y) - 1f) * 0.05f;
                AddPath(bodyT[i], dur, pts);
                longest = Mathf.Max(longest, dur);
            }
            // cubes: find which one moved
            var oldSet = new List<Vector3Int>(from.boxes);
            var newSet = new List<Vector3Int>(to.boxes);
            var removed = new List<Vector3Int>();
            var added = new List<Vector3Int>();
            foreach (var p in oldSet) if (!newSet.Contains(p)) removed.Add(p);
            foreach (var p in newSet) if (!oldSet.Contains(p)) added.Add(p);
            // the direction the shapes moved; a pushed cube moves the same way (then may fall)
            var dir = Vector3Int.zero;
            if (!from.flat && !to.flat)
                for (int i = 0; i < from.bodies3.Length; i++)
                {
                    var dv = to.bodies3[i] - from.bodies3[i];
                    if (dv.x != 0 || dv.z != 0) { dir = new Vector3Int(dv.x, 0, dv.z); break; }
                }
            var usedAdded = new List<Vector3Int>();
            for (int k = 0; k < removed.Count; k++)
            {
                var src = removed[k];
                Vector3Int dst = src;
                bool found = false;
                foreach (var a in added)
                {
                    if (usedAdded.Contains(a)) continue;
                    if (a.x == src.x + dir.x && a.z == src.z + dir.z) { dst = a; found = true; break; }
                }
                if (!found)
                    foreach (var a in added)
                        if (!usedAdded.Contains(a)) { dst = a; found = true; break; }
                if (!found) continue;
                usedAdded.Add(dst);
                int idx = boxPos.IndexOf(src);
                if (idx < 0) continue;
                boxPos[idx] = dst;
                var pts = Route(Local(src), Local(dst));
                float dur = stepTime * (pts.Length == 2 ? 1f : 1.6f);
                AddPath(boxVis[idx], dur, pts);
                longest = Mathf.Max(longest, dur);
            }
            if (!to.flat) lastBodies3 = (Vector3Int[])to.bodies3.Clone();
            return longest;
        }

        /// <summary>Jump straight to a state (undo, restart).</summary>
        public void Snap(FoldState st)
        {
            paths.Clear();
            for (int i = 0; i < bodyT.Length; i++) bodyT[i].localPosition = Local(BodyWorld(st, i));
            for (int i = 0; i < boxVis.Count && i < st.boxes.Count; i++)
            {
                boxPos[i] = st.boxes[i];
                boxVis[i].localPosition = Local(st.boxes[i]);
            }
            lastBodies3 = (Vector3Int[])st.bodies3.Clone();
        }

        public void PlaceBodiesAtDepth(FoldState st)
        {
            for (int i = 0; i < bodyT.Length; i++) bodyT[i].localPosition = Local(BodyWorld(st, i));
        }

        static float EaseOutBack(float x)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
        }

        static float EaseOutCubic(float x)
        {
            float q = 1f - x;
            return 1f - q * q * q;
        }

        static float EaseInOut(float x)
        {
            return x < 0.5f ? 2f * x * x : 1f - Mathf.Pow(-2f * x + 2f, 2f) / 2f;
        }

        public void Tick(FoldState st, bool won)
        {
            if (Root == null) return;
            float now = Time.time;
            // pop-in of blocks
            foreach (var b in blocks)
            {
                float x = Mathf.Clamp01((now - builtAt - b.delay) / 0.38f);
                float s = x >= 1f ? 1f : Mathf.Max(0f, EaseOutBack(x));
                b.t.localScale = Vector3.one * s;
            }
            // paths
            for (int k = paths.Count - 1; k >= 0; k--)
            {
                var p = paths[k];
                float x = Mathf.Clamp01((now - p.start) / p.dur);
                int segs = p.pts.Length - 1;
                float e = segs == 1 ? EaseOutCubic(x) : EaseInOut(x);
                int si = 0;
                while (si < segs - 1 && e > p.at[si + 1]) si++;
                float span = p.at[si + 1] - p.at[si];
                float sx = span > 1e-5f ? Mathf.Clamp01((e - p.at[si]) / span) : 1f;
                p.t.localPosition = Vector3.Lerp(p.pts[si], p.pts[si + 1], sx);
                if (x >= 1f)
                {
                    p.t.localPosition = p.pts[p.pts.Length - 1];
                    int bi = System.Array.IndexOf(bodyT, p.t);
                    if (bi >= 0 && landAt != null) { landAt[bi] = now; landBig[bi] = false; }
                    paths.RemoveAt(k);
                }
            }
            // idle motion
            for (int i = 0; i < bodyT.Length; i++)
            {
                float bob = won ? Mathf.Abs(Mathf.Sin(now * 9f)) * 0.25f : Mathf.Sin(now * 2.4f + i) * 0.025f;
                // squash and stretch: a short damped wobble after each landing, kept on the floor
                float lx = landAt != null ? (now - landAt[i]) / 0.32f : 1f;
                float amt = lx >= 0f && lx < 1f ? (landBig[i] ? 0.2f : 0.12f) * Mathf.Exp(-lx * 4f) * Mathf.Cos(lx * 11f) : 0f;
                float keepDown = -0.48f * amt / (1f - amt);
                var parts = bodyParts[i];
                for (int c = 0; c < parts.Length; c++)
                {
                    var lp = parts[c].localPosition;
                    parts[c].localPosition = new Vector3(lp.x, partBaseY[i][c] + bob - 0.06f + keepDown, lp.z);
                }
                bodyT[i].localScale = new Vector3(1f + amt * 0.6f, 1f - amt, 1f + amt * 0.6f);
                if (bodyShadow[i] != null && bodyShadow[i].activeSelf)
                {
                    var bp = bodyT[i].localPosition;
                    // the shadow sits on the top of whatever is below the piece, and shrinks a little as it falls
                    var cell = new Vector3Int(Mathf.RoundToInt(bp.x + Pivot.x), Mathf.FloorToInt(bp.y + Pivot.y + 0.5f), Mathf.RoundToInt(bp.z + Pivot.z));
                    int fy = FloorBelow(cell);
                    float gap = Mathf.Max(0f, (bp.y + Pivot.y) - (fy + 1));
                    bodyShadow[i].transform.localPosition = new Vector3(bp.x + 0.08f, fy + 0.535f - Pivot.y, bp.z - 0.08f);
                    bodyShadow[i].transform.localScale = fy < 0 ? Vector3.zero : Vector3.one * (0.7f * Mathf.Clamp(1f - gap * 0.12f, 0.55f, 1f));
                }
            }
            for (int i = 0; i < goalT.Length; i++)
            {
                goalT[i].localRotation = Quaternion.Euler(0f, now * 70f + i * 45f, 0f);
                float pulse = 1f + Mathf.Sin(now * 3f + i) * 0.05f + (won ? Mathf.Abs(Mathf.Sin(now * 8f)) * 0.3f : 0f);
                goalT[i].localScale = Vector3.one * pulse;
                var gp = Local(L.goals[i]);
                goalT[i].localPosition = gp + Vector3.up * (Mathf.Sin(now * 2f + i) * 0.06f);
            }
            bool open = FoldRules.LockOpen(L, st.boxes);
            if (open != lockWasOpen) { UpdateLockLook(open); lockWasOpen = open; }
            ApplySquash();
        }

        /// <summary>The y of the highest solid cell (block or crate) under a cell, or -1 when there is none.</summary>
        int FloorBelow(Vector3Int c)
        {
            if (c.x < 0 || c.z < 0 || c.x >= L.W || c.z >= L.D) return -1;
            for (int y = Mathf.Min(c.y - 1, L.H - 1); y >= 0; y--)
            {
                var p = new Vector3Int(c.x, y, c.z);
                var k = L.At(p);
                if (k == Cell.Block || k == Cell.Blue || k == Cell.Red) return y;
                for (int b = 0; b < boxPos.Count; b++) if (boxPos[b] == p) return y;
            }
            return -1;
        }

        public bool LockJustChanged(FoldState st, ref bool known)
        {
            bool open = FoldRules.LockOpen(L, st.boxes);
            bool changed = open != known;
            known = open;
            return changed;
        }

        public float PopInDone => builtAt + 0.9f;
    }
}
