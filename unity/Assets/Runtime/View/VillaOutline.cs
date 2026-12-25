using System.Collections.Generic;
using UnityEngine;

namespace FricFrac.View
{
    /// Tracé de la villa pour l'affichage (portage de villa_outline.gd) : les murs en zigzag du plateau
    /// hexagonal sont redressés en lignes droites, comme sur le poster. Les règles ne changent pas.
    public sealed class VillaOutline
    {
        const float Tolerance = 0.3f;

        public sealed class Segment { public Vector2 a, b; public bool wall, outer; public string[] kinds; }
        sealed class Edge { public Vector2 a, b; public bool wall, outer, used; public string[] kinds; }

        readonly VillaPlan plan;
        public readonly List<Segment> Segments = new List<Segment>();
        readonly Dictionary<Vector2Int, Vector2> moved = new Dictionary<Vector2Int, Vector2>();
        readonly List<Edge> edges = new List<Edge>();
        readonly Dictionary<Vector2Int, List<int>> links = new Dictionary<Vector2Int, List<int>>();
        readonly HashSet<Vector2Int> fixedPts = new HashSet<Vector2Int>();

        public VillaOutline(VillaPlan p)
        {
            plan = p;
            CollectEdges();
            MarkFixed();
            Straighten();
        }

        public Vector2 Corner(Cell c, string vertex)
        {
            var at = Geo.Corner(c, vertex);
            return moved.TryGetValue(Key(at), out var m) ? m : at;
        }

        /// Nature du sol qu'une case présente vers une direction : lettre de pièce ou caractère du plan.
        public string Surface(Cell c, string direction)
        {
            char ch = plan.Char(c);
            if (ch == '=') return ",";
            if (ch == '#')
            {
                foreach (var n in Hex.Neighbors(c)) { char k = plan.Char(n); if ((k == ',' || k == '=')) return ","; }
                return ".";
            }
            if (!plan.IsOpening(c)) return ch.ToString();
            var zone = plan.SideZone(c, direction);
            if (zone != VillaPlan.Outside) return zone;
            int side = plan.OpeningSide(c, direction);
            foreach (var d in Hex.Directions)
            {
                var n = Hex.Step(c, d);
                if (plan.OpeningSide(c, d) == side && !plan.IsOpening(n) && plan.Zone(n) == VillaPlan.Outside) return plan.Char(n).ToString();
            }
            return ".";
        }

        void CollectEdges()
        {
            foreach (var c in plan.Cells())
                foreach (var d in new[] { "nord_est", "est", "sud_est" })
                {
                    var n = Hex.Step(c, d);
                    if (plan.Char(n) == ' ') continue;
                    var back = Hex.Opposite(d);
                    var kinds = new[] { Surface(c, d), Surface(n, back) };
                    bool wall = !plan.IsEnclosure(c) && !plan.IsEnclosure(n) && !plan.Passable(c, n);
                    if (!wall && kinds[0] == kinds[1]) continue;
                    bool outer = wall && (plan.SideZone(c, d) == VillaPlan.Outside || plan.SideZone(n, back) == VillaPlan.Outside);
                    var ends = Hex.EdgeVertices[d];
                    var e = new Edge { a = Geo.Corner(c, ends[0]), b = Geo.Corner(c, ends[1]), wall = wall, outer = outer, kinds = kinds };
                    foreach (var pt in new[] { e.a, e.b })
                    {
                        var k = Key(pt);
                        if (!links.TryGetValue(k, out var l)) links[k] = l = new List<int>();
                        l.Add(edges.Count);
                    }
                    edges.Add(e);
                }
        }

        void MarkFixed()
        {
            foreach (var kv in plan.Openings)
                foreach (var vtx in kv.Value.A("mur")) fixedPts.Add(Key(Geo.Corner(kv.Key, (string)vtx)));
            foreach (var kv in links)
                if (kv.Value.Count != 2 || Style(edges[kv.Value[0]]) != Style(edges[kv.Value[1]])) fixedPts.Add(kv.Key);
        }

        void Straighten()
        {
            foreach (var k in new List<Vector2Int>(fixedPts))
                if (links.TryGetValue(k, out var l))
                    foreach (var i in l) if (!edges[i].used) Follow(k, i);
            for (int i = 0; i < edges.Count; i++) if (!edges[i].used) Follow(Key(edges[i].a), i);
        }

        void Follow(Vector2Int start, int first)
        {
            var points = new List<Vector2>();
            var key = start; int index = first; var model = edges[first];
            while (true)
            {
                var e = edges[index];
                e.used = true;
                bool fromA = Key(e.a) == key;
                if (points.Count == 0) points.Add(fromA ? e.a : e.b);
                var next = fromA ? e.b : e.a;
                points.Add(next);
                key = Key(next);
                if (fixedPts.Contains(key) || key == start) break;
                index = -1;
                foreach (var o in links[key]) if (!edges[o].used) index = o;
                if (index < 0) break;
            }
            var kept = Simplify(points);
            for (int i = 0; i < kept.Count - 1; i++)
            {
                var a = points[kept[i]]; var b = points[kept[i + 1]];
                Segments.Add(new Segment { a = a, b = b, wall = model.wall, outer = model.outer, kinds = model.kinds });
                for (int k = kept[i] + 1; k < kept[i + 1]; k++) moved[Key(points[k])] = Closest(points[k], a, b);
            }
        }

        static Vector2 Closest(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a; float l = ab.sqrMagnitude;
            if (l < 1e-9f) return a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / l);
            return a + ab * t;
        }

        static List<int> Simplify(List<Vector2> pts)
        {
            var keep = new HashSet<int> { 0, pts.Count - 1 };
            var pending = new Stack<(int, int)>();
            pending.Push((0, pts.Count - 1));
            while (pending.Count > 0)
            {
                var (s, e) = pending.Pop();
                int worst = -1; float wd = Tolerance;
                for (int k = s + 1; k < e; k++)
                {
                    float d = (pts[k] - Closest(pts[k], pts[s], pts[e])).magnitude;
                    if (d > wd) { worst = k; wd = d; }
                }
                if (worst >= 0) { keep.Add(worst); pending.Push((s, worst)); pending.Push((worst, e)); }
            }
            var r = new List<int>();
            for (int k = 0; k < pts.Count; k++) if (keep.Contains(k)) r.Add(k);
            return r;
        }

        static int Style(Edge e) => !e.wall ? 0 : e.outer ? 2 : 1;
        static Vector2Int Key(Vector2 p) => new Vector2Int(Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f));
    }
}
