using System;
using System.Collections.Generic;
using UnityEngine;

namespace FoldShapes
{
    public enum Cell : byte { Empty, Block, Pink, Blue, Red }

    public sealed class FoldLock
    {
        public int side, u0, y0, w, h;
        public readonly HashSet<Vector2Int> target = new HashSet<Vector2Int>();
    }

    /// <summary>One puzzle, parsed from Resources/FoldShapes/Levels.txt.
    /// x right, y up, z depth (z = 0 is the front, nearest the side-0 camera).</summary>
    public sealed class FoldLevel
    {
        public string name = "", hint = "", chapter = "";
        public int W, H, D;
        public Cell[,,] cells;
        public readonly List<int> sides = new List<int> { 0, 1, 2, 3 };
        public int startSide;
        public readonly Cell[] window = new Cell[4];
        public FoldLock lockInfo;
        public readonly List<Vector3Int> boxes = new List<Vector3Int>();
        public readonly List<Vector3Int> bodies = new List<Vector3Int>();
        public readonly List<Vector3Int> goals = new List<Vector3Int>();

        // Derived per side: cells sorted front to back for each flat spot, static flat solids, u range.
        public readonly Dictionary<Vector2Int, List<Vector3Int>>[] cols = new Dictionary<Vector2Int, List<Vector3Int>>[4];
        public readonly HashSet<Vector2Int>[] static2 = new HashSet<Vector2Int>[4];
        public readonly int[] uMin = new int[4];
        public readonly int[] uMax = new int[4];

        internal readonly List<string[]> rawLayers = new List<string[]>();

        public bool InBounds(Vector3Int p)
        {
            return p.x >= 0 && p.x < W && p.y >= 0 && p.y < H && p.z >= 0 && p.z < D;
        }

        public Cell At(Vector3Int p)
        {
            return InBounds(p) ? cells[p.x, p.y, p.z] : Cell.Empty;
        }

        public bool HasCube => bodies.Count > 1;

        internal void Finish()
        {
            H = rawLayers.Count;
            D = rawLayers[0].Length;
            W = 0;
            foreach (var layer in rawLayers)
            {
                if (layer.Length != D) throw new Exception(name + ": every layer needs " + D + " rows");
                foreach (var row in layer) W = Math.Max(W, row.Length);
            }
            cells = new Cell[W, H, D];
            Vector3Int? ball = null, cube = null, gBall = null, gCube = null;
            for (int y = 0; y < H; y++)
            {
                var layer = rawLayers[y];
                for (int ri = 0; ri < D; ri++)
                {
                    int z = D - 1 - ri;
                    string row = layer[ri];
                    for (int x = 0; x < row.Length; x++)
                    {
                        var p = new Vector3Int(x, y, z);
                        switch (row[x])
                        {
                            case '#': cells[x, y, z] = Cell.Block; break;
                            case 'p': cells[x, y, z] = Cell.Pink; break;
                            case 'c': cells[x, y, z] = Cell.Blue; break;
                            case 't': cells[x, y, z] = Cell.Red; break;
                            case 'X': boxes.Add(p); break;
                            case '@': ball = p; break;
                            case '&': cube = p; break;
                            case 'o': gBall = p; break;
                            case 'q': gCube = p; break;
                            case '.': break;
                            default: throw new Exception(name + ": unknown character '" + row[x] + "'");
                        }
                    }
                }
            }
            if (ball == null || gBall == null) throw new Exception(name + ": needs @ and o");
            bodies.Add(ball.Value);
            goals.Add(gBall.Value);
            if (cube != null)
            {
                if (gCube == null) throw new Exception(name + ": the cube needs a q target");
                bodies.Add(cube.Value);
                goals.Add(gCube.Value);
            }

            for (int s = 0; s < 4; s++)
            {
                var f = FoldRules.F[s];
                var r = FoldRules.R[s];
                var dict = new Dictionary<Vector2Int, List<Vector3Int>>();
                int lo = int.MaxValue, hi = int.MinValue;
                for (int x = 0; x < W; x++)
                    for (int y = 0; y < H; y++)
                        for (int z = 0; z < D; z++)
                        {
                            var p = new Vector3Int(x, y, z);
                            int u = Dot(p, r);
                            var key = new Vector2Int(u, y);
                            if (!dict.TryGetValue(key, out var list)) { list = new List<Vector3Int>(); dict[key] = list; }
                            list.Add(p);
                            lo = Math.Min(lo, u);
                            hi = Math.Max(hi, u);
                        }
                foreach (var list in dict.Values)
                    list.Sort((a, b) => Dot(a, f).CompareTo(Dot(b, f)));
                cols[s] = dict;
                uMin[s] = lo;
                uMax[s] = hi;
                var st = new HashSet<Vector2Int>();
                for (int x = 0; x < W; x++)
                    for (int y = 0; y < H; y++)
                        for (int z = 0; z < D; z++)
                        {
                            var c = cells[x, y, z];
                            bool flatSolid = c == Cell.Block || c == Cell.Pink ||
                                             ((c == Cell.Blue || c == Cell.Red) && window[s] == c);
                            if (flatSolid) st.Add(new Vector2Int(Dot(new Vector3Int(x, y, z), r), y));
                        }
                static2[s] = st;
            }
        }

        public static int Dot(Vector3Int a, Vector3Int b)
        {
            return a.x * b.x + a.y * b.y + a.z * b.z;
        }

        public Vector2Int Proj(Vector3Int p, int side)
        {
            return new Vector2Int(Dot(p, FoldRules.R[side]), p.y);
        }

        public int Depth(Vector3Int p, int side)
        {
            return Dot(p, FoldRules.F[side]);
        }

        // ------------------------------------------------------------------ parsing
        public static List<FoldLevel> Parse(string text)
        {
            var levels = new List<FoldLevel>();
            FoldLevel cur = null;
            List<string> layer = null;
            List<string> lockRows = null;
            int lockSide = 0, lockU = 0, lockY = 0;
            string chapter = "";
            var lines = text.Replace("\r", "").Split('\n');
            foreach (var raw in lines)
            {
                string st = raw.Trim();
                if (lockRows != null)
                {
                    if (st == "endlock")
                    {
                        var lk = new FoldLock { side = lockSide, u0 = lockU, y0 = lockY, h = lockRows.Count };
                        foreach (var r in lockRows) lk.w = Math.Max(lk.w, r.Length);
                        for (int ri = 0; ri < lockRows.Count; ri++)
                        {
                            int yy = lockY + lockRows.Count - 1 - ri;
                            for (int k = 0; k < lockRows[ri].Length; k++)
                                if (lockRows[ri][k] == '#') lk.target.Add(new Vector2Int(lockU + k, yy));
                        }
                        cur.lockInfo = lk;
                        lockRows = null;
                    }
                    else lockRows.Add(st);
                    continue;
                }
                if (st.Length == 0 || st.StartsWith("//")) continue;
                if (st.StartsWith("chapter ")) { chapter = st.Substring(8).Trim(); continue; }
                if (st.StartsWith("level "))
                {
                    cur = new FoldLevel { name = st.Substring(6).Trim(), chapter = chapter };
                    layer = null;
                    continue;
                }
                if (cur == null) continue;
                if (st.StartsWith("hint ")) { cur.hint = st.Substring(5).Trim(); continue; }
                if (st.StartsWith("sides "))
                {
                    cur.sides.Clear();
                    foreach (char ch in st.Substring(6).Trim()) cur.sides.Add(ch - '0');
                    cur.startSide = cur.sides[0];
                    continue;
                }
                if (st.StartsWith("start ")) { cur.startSide = int.Parse(st.Substring(6).Trim()); continue; }
                if (st.StartsWith("par ")) continue;
                if (st.StartsWith("window "))
                {
                    var parts = st.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    int s = int.Parse(parts[1]);
                    cur.window[s] = parts[2] == "c" ? Cell.Blue : parts[2] == "t" ? Cell.Red : Cell.Empty;
                    continue;
                }
                if (st.StartsWith("lock "))
                {
                    var parts = st.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    lockSide = int.Parse(parts[1]);
                    lockU = int.Parse(parts[2]);
                    lockY = int.Parse(parts[3]);
                    lockRows = new List<string>();
                    continue;
                }
                if (st == "layer")
                {
                    layer = new List<string>();
                    cur.rawLayers.Add(null);
                    continue;
                }
                if (st == "end")
                {
                    if (layer != null) cur.rawLayers[cur.rawLayers.Count - 1] = layer.ToArray();
                    cur.Finish();
                    levels.Add(cur);
                    cur = null;
                    layer = null;
                    continue;
                }
                if (layer != null)
                {
                    layer.Add(st);
                    cur.rawLayers[cur.rawLayers.Count - 1] = layer.ToArray();
                }
            }
            return levels;
        }

        public static List<FoldLevel> LoadAll()
        {
            var asset = Resources.Load<TextAsset>("FoldShapes/Levels");
            if (asset == null)
            {
                Debug.LogError("Fold Shapes: Resources/FoldShapes/Levels.txt is missing.");
                return new List<FoldLevel>();
            }
            return Parse(asset.text);
        }
    }
}
