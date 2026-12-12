using System;
using System.Collections.Generic;
using UnityEngine;

namespace FoldShapes
{
    /// <summary>A snapshot of a puzzle. In 3D, bodies3 holds the shapes. When flat, bodies2 holds
    /// each shape's flat spot (u, y) for the side it was folded from, and bodies3 keeps the last depth.</summary>
    public sealed class FoldState
    {
        public bool flat;
        public int side;
        public Vector3Int[] bodies3;
        public Vector2Int[] bodies2;
        public List<Vector3Int> boxes;

        public FoldState Clone()
        {
            return new FoldState
            {
                flat = flat,
                side = side,
                bodies3 = (Vector3Int[])bodies3.Clone(),
                bodies2 = bodies2 == null ? null : (Vector2Int[])bodies2.Clone(),
                boxes = new List<Vector3Int>(boxes)
            };
        }
    }

    public enum Blocked { None, NoMove, Sight, Overlap, Fall, NoLanding, SideLocked }

    /// <summary>The rules. Mirrors tools/fold_engine.py, which checks every level is solvable.</summary>
    public static class FoldRules
    {
        public static readonly Vector3Int[] F =
        {
            new Vector3Int(0, 0, 1), new Vector3Int(-1, 0, 0), new Vector3Int(0, 0, -1), new Vector3Int(1, 0, 0)
        };
        public static readonly Vector3Int[] R =
        {
            new Vector3Int(1, 0, 0), new Vector3Int(0, 0, 1), new Vector3Int(-1, 0, 0), new Vector3Int(0, 0, -1)
        };

        static readonly Vector3Int Down = new Vector3Int(0, -1, 0);

        public static FoldState Start(FoldLevel L)
        {
            return new FoldState
            {
                flat = false,
                side = L.startSide,
                bodies3 = L.bodies.ToArray(),
                bodies2 = null,
                boxes = new List<Vector3Int>(L.boxes)
            };
        }

        static bool GridSolid3(FoldLevel L, Vector3Int p)
        {
            var c = L.At(p);
            return c == Cell.Block || c == Cell.Blue || c == Cell.Red;
        }

        static bool Solid3(FoldLevel L, Vector3Int p, List<Vector3Int> boxes)
        {
            return GridSolid3(L, p) || boxes.Contains(p);
        }

        public static bool Solid2(FoldLevel L, int s, Vector2Int c, List<Vector3Int> boxes)
        {
            if (L.static2[s].Contains(c)) return true;
            foreach (var b in boxes)
                if (L.Proj(b, s) == c) return true;
            return false;
        }

        static bool Contains(Vector3Int[] arr, Vector3Int p, int except = -1)
        {
            for (int i = 0; i < arr.Length; i++) if (i != except && arr[i] == p) return true;
            return false;
        }

        static bool Contains(Vector2Int[] arr, Vector2Int p, int except = -1)
        {
            for (int i = 0; i < arr.Length; i++) if (i != except && arr[i] == p) return true;
            return false;
        }

        // ------------------------------------------------------------------ 3D
        static bool Gravity3(FoldLevel L, Vector3Int[] bodies, List<Vector3Int> boxes)
        {
            var order = new List<int>();
            for (int i = 0; i < bodies.Length; i++) order.Add(i);
            order.Sort((a, b) => bodies[a].y.CompareTo(bodies[b].y));
            foreach (int i in order)
            {
                var p = bodies[i];
                while (true)
                {
                    var below = p + Down;
                    if (p.y - 1 < 0) return false;
                    if (Solid3(L, below, boxes) || Contains(bodies, below, i)) break;
                    p = below;
                    bodies[i] = p;
                }
            }
            return true;
        }

        public static FoldState Move3(FoldLevel L, FoldState st, Vector3Int d, out bool pushed)
        {
            pushed = false;
            var bodies = (Vector3Int[])st.bodies3.Clone();
            var boxes = new List<Vector3Int>(st.boxes);
            var order = new List<int>();
            for (int i = 0; i < bodies.Length; i++) order.Add(i);
            order.Sort((a, b) => FoldLevel.Dot(bodies[b], d).CompareTo(FoldLevel.Dot(bodies[a], d)));
            bool moved = false;
            foreach (int i in order)
            {
                var p = bodies[i];
                var t = p + d;
                if (!L.InBounds(t) || GridSolid3(L, t) || Contains(bodies, t)) continue;
                if (boxes.Contains(t))
                {
                    var b = t + d;
                    if (!L.InBounds(b) || GridSolid3(L, b) || boxes.Contains(b) || Contains(bodies, b)) continue;
                    var without = new List<Vector3Int>(boxes);
                    without.Remove(t);
                    bool ok = true;
                    while (true)
                    {
                        if (b.y - 1 < 0) { ok = false; break; }
                        var below = b + Down;
                        if (Solid3(L, below, without) || Contains(bodies, below)) break;
                        b = below;
                    }
                    if (!ok) continue;
                    var boxes2 = new List<Vector3Int>(without) { b };
                    if (t.y - 1 < 0 || !Solid3(L, t + Down, boxes2)) continue;
                    boxes = boxes2;
                    bodies[i] = t;
                    moved = true;
                    pushed = true;
                    continue;
                }
                if (t.y - 1 < 0 || !Solid3(L, t + Down, boxes)) continue;
                bodies[i] = t;
                moved = true;
            }
            if (!moved) return null;
            if (!Gravity3(L, bodies, boxes)) return null;
            return new FoldState { flat = false, side = st.side, bodies3 = bodies, bodies2 = null, boxes = boxes };
        }

        // ------------------------------------------------------------------ flat
        static bool Gravity2(FoldLevel L, int s, Vector2Int[] bodies, List<Vector3Int> boxes)
        {
            for (int pass = 0; pass <= bodies.Length; pass++)
            {
                var order = new List<int>();
                for (int i = 0; i < bodies.Length; i++) order.Add(i);
                order.Sort((a, b) => bodies[a].y.CompareTo(bodies[b].y));
                foreach (int i in order)
                {
                    var c = bodies[i];
                    while (true)
                    {
                        var below = new Vector2Int(c.x, c.y - 1);
                        if (c.y - 1 >= 0 && (Solid2(L, s, below, boxes) || Contains(bodies, below, i))) break;
                        if (c.y - 1 < 0) return false;
                        c = below;
                        bodies[i] = c;
                    }
                }
            }
            return true;
        }

        public static FoldState Fold(FoldLevel L, FoldState st, int s, out Blocked why)
        {
            why = Blocked.None;
            if (!L.sides.Contains(s)) { why = Blocked.SideLocked; return null; }
            var pr = new Vector2Int[st.bodies3.Length];
            for (int i = 0; i < pr.Length; i++)
            {
                pr[i] = L.Proj(st.bodies3[i], s);
                if (Solid2(L, s, pr[i], st.boxes)) { why = Blocked.Sight; return null; }
            }
            for (int i = 0; i < pr.Length; i++)
                if (Contains(pr, pr[i], i)) { why = Blocked.Overlap; return null; }
            if (!Gravity2(L, s, pr, st.boxes)) { why = Blocked.Fall; return null; }
            return new FoldState
            {
                flat = true,
                side = s,
                bodies3 = (Vector3Int[])st.bodies3.Clone(),
                bodies2 = pr,
                boxes = new List<Vector3Int>(st.boxes)
            };
        }

        public static FoldState Move2(FoldLevel L, FoldState st, int dx, out Blocked why)
        {
            why = Blocked.None;
            int s = st.side;
            var bodies = (Vector2Int[])st.bodies2.Clone();
            var order = new List<int>();
            for (int i = 0; i < bodies.Length; i++) order.Add(i);
            order.Sort((a, b) => (bodies[b].x * dx).CompareTo(bodies[a].x * dx));
            bool moved = false;
            foreach (int i in order)
            {
                var c = bodies[i];
                var t = new Vector2Int(c.x + dx, c.y);
                if (t.x < L.uMin[s] || t.x > L.uMax[s]) continue;
                if (!Solid2(L, s, t, st.boxes) && !Contains(bodies, t, i))
                {
                    bodies[i] = t;
                    moved = true;
                    continue;
                }
                var up = new Vector2Int(c.x + dx, c.y + 1);
                var head = new Vector2Int(c.x, c.y + 1);
                if (c.y + 1 < L.H && !Solid2(L, s, up, st.boxes) && !Contains(bodies, up, i)
                    && !Solid2(L, s, head, st.boxes) && !Contains(bodies, head, i))
                {
                    bodies[i] = up;
                    moved = true;
                }
            }
            if (!moved) { why = Blocked.NoMove; return null; }
            if (!Gravity2(L, s, bodies, st.boxes)) { why = Blocked.Fall; return null; }
            return new FoldState
            {
                flat = true,
                side = s,
                bodies3 = (Vector3Int[])st.bodies3.Clone(),
                bodies2 = bodies,
                boxes = new List<Vector3Int>(st.boxes)
            };
        }

        public static FoldState Unfold(FoldLevel L, FoldState st, out Blocked why)
        {
            why = Blocked.None;
            int s = st.side;
            var b2 = st.bodies2;
            var order = new List<int>();
            for (int i = 0; i < b2.Length; i++) order.Add(i);
            order.Sort((a, b) => b2[a].y.CompareTo(b2[b].y));
            var outp = new Vector3Int[b2.Length];
            var chosen = new List<Vector3Int>();
            foreach (int i in order)
            {
                bool found = false;
                if (L.cols[s].TryGetValue(b2[i], out var list))
                {
                    foreach (var p in list)
                    {
                        if (GridSolid3(L, p) || st.boxes.Contains(p) || chosen.Contains(p)) continue;
                        if (p.y - 1 >= 0 && Solid3(L, p + Down, st.boxes))
                        {
                            outp[i] = p;
                            chosen.Add(p);
                            found = true;
                            break;
                        }
                    }
                }
                if (!found) { why = Blocked.NoLanding; return null; }
            }
            return new FoldState { flat = false, side = s, bodies3 = outp, bodies2 = null, boxes = new List<Vector3Int>(st.boxes) };
        }

        // ------------------------------------------------------------------ goals
        public static bool LockOpen(FoldLevel L, List<Vector3Int> boxes)
        {
            var lk = L.lockInfo;
            if (lk == null) return true;
            for (int du = 0; du < lk.w; du++)
                for (int dy = 0; dy < lk.h; dy++)
                {
                    var c = new Vector2Int(lk.u0 + du, lk.y0 + dy);
                    if (Solid2(L, lk.side, c, boxes) != lk.target.Contains(c)) return false;
                }
            return true;
        }

        public static bool Won(FoldLevel L, FoldState st)
        {
            if (st.flat) return false;
            for (int i = 0; i < st.bodies3.Length; i++)
                if (st.bodies3[i] != L.goals[i]) return false;
            return LockOpen(L, st.boxes);
        }

        public static string Message(Blocked b)
        {
            switch (b)
            {
                case Blocked.Sight: return "SOMETHING SHARES YOUR SPOT IN THE FLAT VIEW";
                case Blocked.Overlap: return "THE TWO SHAPES WOULD SHARE ONE SPOT";
                case Blocked.Fall: return "NOTHING BELOW: YOU WOULD FALL";
                case Blocked.NoLanding: return "NOTHING TO LAND ON HERE";
                case Blocked.SideLocked: return "THIS SIDE IS LOCKED";
                default: return "";
            }
        }
    }
}
