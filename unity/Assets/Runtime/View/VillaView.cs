using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace FricFrac.View
{
    /// Maquette 3D de la villa, construite depuis le plan (portage de villa_view.gd) : sols en vraies
    /// matières, murs à hauteur d'appui, portes qui s'ouvrent, fenêtres, tapis, tableaux et lampes à pétrole,
    /// mur d'enceinte et grille, trottoir, réverbères et arbres. Aucune règle ici.
    public sealed class VillaView : MonoBehaviour
    {
        public const float WallHeight = 0.85f, OuterThick = 0.24f, InnerThick = 0.15f, SillHeight = 0.38f;
        public const float EnclosureHeight = 1.05f, EnclosureThick = 0.26f, PillarSpacing = 3.5f;
        const float SidewalkWidth = 1.8f, SidewalkHeight = 0.045f, RoadWidth = 7f;
        const float GridWidth = 0.02f, GridHeight = 0.012f, RugHeight = 0.006f;
        const float PaintingHeight = 0.42f, PaintingBottom = 0.33f, ShelfHeight = 0.42f;
        static readonly string[] EdgeDirections = { "nord_est", "est", "sud_est", "sud_ouest", "ouest", "nord_ouest" };
        static readonly string[] Paintings = { "tableau_monsieur", "tableau_paysage", "tableau_dame", "tableau_nature_morte" };

        static Color H(string hex) { ColorUtility.TryParseHtmlString("#" + hex, out var c); return c; }
        static readonly Color CutColor = H("8c847a"), StoneColor = H("efe9da"), BaseboardColor = H("8a6a48"), FrameColor = H("6f4a2a");
        static readonly Color DoorColor = H("c08a4a"), OuterDoorColor = H("8c2f25"), BrassColor = H("c9a24a"), WindowFrame = H("f4f2ec");
        static readonly Color Glass = new Color(0.62f, 0.8f, 0.9f, 0.35f), Iron = H("1c2622"), SidewalkColor = H("b3afa6");
        static readonly Color Surroundings = H("6d6c63"), GridColor = new Color(0.1f, 0.08f, 0.05f, 0.22f);
        public static readonly Color LampColor = new Color(1f, 0.72f, 0.42f);
        static readonly Dictionary<string, Color> CarpetColors = new Dictionary<string, Color>
        { { "bleu", H("b3cccd") }, { "rose", H("e2bca6") }, { "blanc", H("e9e5d9") }, { "creme", H("e8d8ac") } };
        static readonly Dictionary<string, float> RugTurn = new Dictionary<string, float> { { "rouge", 0 }, { "jaune", 24 }, { "brun", 0 }, { "rond", 0 } };

        public VillaPlan Plan;
        public VillaOutline Outline;
        readonly Dictionary<string, MeshKit> kits = new Dictionary<string, MeshKit>();
        readonly Dictionary<Vector2Int, (Vector2 at, bool outer)> posts = new Dictionary<Vector2Int, (Vector2, bool)>();
        /// Vantaux des portes et de la grille, par case : ils pivotent quand un voleur force la serrure.
        public readonly Dictionary<Cell, List<(Transform hinge, float sign)>> Leaves = new Dictionary<Cell, List<(Transform, float)>>();
        public readonly List<Light> RoomLamps = new List<Light>();
        public Rect EnclosureRect;

        public static VillaView Create(Transform parent, VillaPlan plan)
        {
            var go = new GameObject("Villa");
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<VillaView>();
            v.Build(plan);
            return v;
        }

        void Build(VillaPlan plan)
        {
            Plan = plan;
            Outline = new VillaOutline(plan);
            var size = plan.Size;
            EnclosureRect = new Rect(0.75f, 0f, size.w - 1.5f, Geo.Center(new Cell(0, size.h - 1)).y);
            BuildSurroundings();
            BuildFloors();
            BuildGrid();
            foreach (var s in Outline.Segments)
            {
                if (s.wall) { BuildWall(s.a, s.b, s.outer); NotePost(s.a, s.outer); NotePost(s.b, s.outer); }
                else BuildEdging(s);
            }
            foreach (var c in plan.Openings.Keys) BuildOpening(c);
            foreach (var p in posts.Values) BuildPost(p.at, p.outer);
            BuildEnclosure();
            BuildRugs();
            BuildPaintings();
            foreach (var kv in kits)
            {
                if (kv.Value.Empty) continue;
                var parts = kv.Key.Split('#');
                bool pbr = Mats.Tex("Textures/Villa/" + parts[0]) != null;
                var mat = Mats.Surface(parts[0], parts.Length > 1 && ColorUtility.TryParseHtmlString("#" + parts[1], out var c) ? c : Color.white);
                bool shadow = parts[0] != "lignes" && parts[0] != "verre";
                if (parts[0] == "lignes") mat = Mats.Overlay(GridColor, -5);
                var node = Mats.Node(parts[0], transform, kv.Value.Build(pbr), mat, shadow);
                if (parts[0] == "herbe" || parts[0] == "gravier" || parts[0] == "dallage" || parts[0] == "parquet" || parts[0] == "carrelage" || parts[0] == "moquette")
                    node.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
            BuildTrees();
            BuildStreetLamps();
        }

        MeshKit Kit(string name) => Kit(name, Color.white);
        MeshKit Kit(string name, Color tint)
        {
            var key = name + "#" + ColorUtility.ToHtmlStringRGBA(tint);
            if (!kits.TryGetValue(key, out var k)) kits[key] = k = new MeshKit();
            return k;
        }

        public Vector2 Middle()
        {
            var s = Plan.Size;
            var last = Geo.Center(new Cell(s.w - 1, s.h - 1));
            return new Vector2((last.x + 0.5f) * 0.5f, last.y * 0.5f);
        }

        // --- Sols ---

        void BuildFloors()
        {
            foreach (var c in Plan.Cells())
            {
                if (!Plan.IsOpening(c)) { LayFloor(Corners(c, 0, 5), Outline.Surface(c, "est")); continue; }
                var wall = Plan.Openings[c].A("mur");
                int a = System.Array.IndexOf(Hex.Vertices, (string)wall[0]), b = System.Array.IndexOf(Hex.Vertices, (string)wall[1]);
                int first = Mathf.Min(a, b), second = Mathf.Max(a, b);
                LayFloor(Corners(c, first, second), Outline.Surface(c, EdgeDirections[first]));
                LayFloor(Corners(c, second, first + 6), Outline.Surface(c, EdgeDirections[second % 6]));
            }
        }

        Vector2[] Corners(Cell c, int from, int to)
        {
            var r = new List<Vector2>();
            for (int i = from; i <= to; i++) r.Add(Outline.Corner(c, Hex.Vertices[i % 6]));
            return r.ToArray();
        }

        void LayFloor(Vector2[] pts, string kind)
        {
            switch (kind)
            {
                case ".": Kit("herbe").Top(pts, 0f, 4f); return;
                case ",": Kit("gravier").Top(pts, 0f, 2.5f); return;
                case "~": case "_": Kit("dallage").Top(pts, 0f, 2.4f); return;
                case "/": Kit("dallage", new Color(0.84f, 0.81f, 0.76f)).Top(pts, 0f, 2.4f); return;
            }
            if (!Plan.Rooms.ContainsKey(kind)) { Kit("herbe").Top(pts, 0f, 4f); return; }
            var floor = Plan.Rooms.O(kind).S("sol");
            if (floor == "parquet") Kit("parquet").Top(pts, 0f, 2.4f, "ci".Contains(kind) ? Mathf.PI / 2 : 0f);
            else if (floor == "carrelage") Kit("carrelage").Top(pts, 0f, 1.8f);
            else Kit("moquette", CarpetColors.TryGetValue(floor, out var cc) ? cc : Color.white).Top(pts, 0f, 1.5f);
        }

        void BuildGrid()
        {
            var lines = Kit("lignes");
            foreach (var c in Plan.Cells())
            {
                if (Plan.IsEnclosure(c)) continue;
                for (int i = 0; i < 6; i++)
                {
                    var nb = Hex.Step(c, EdgeDirections[i]);
                    if (i >= 3 && Plan.Char(nb) != ' ' && !Plan.IsEnclosure(nb)) continue;
                    var a = Outline.Corner(c, Hex.Vertices[i]); var b = Outline.Corner(c, Hex.Vertices[(i + 1) % 6]);
                    if ((a - b).magnitude > 0.02f) lines.Top(Geo.Strip(a, b, GridWidth), GridHeight);
                }
            }
        }

        void BuildEdging(VillaOutline.Segment s)
        {
            bool paved = "~_/".Contains(s.kinds[0]) || "~_/".Contains(s.kinds[1]);
            if (paved) Kit("pierre", StoneColor).Prism(Geo.Strip(s.a, s.b, 0.14f), 0f, 0.06f, 1.5f);
            else if (s.kinds.Contains(",")) Kit("pierre", SidewalkColor).Prism(Geo.Strip(s.a, s.b, 0.08f), 0f, 0.03f, 1.5f);
        }

        void BuildRugs()
        {
            foreach (var room in Plan.Rooms.Keys)
            {
                var r = Plan.Rooms.O(room);
                var rug = r.ContainsKey("tapis") ? r.S("tapis") : "";
                if (!RugTurn.ContainsKey(rug)) continue;
                var cells = Plan.Cells().Where(c => Plan.Zone(c) == room).ToList();
                var center = Vector2.zero; foreach (var c in cells) center += Geo.Center(c); center /= cells.Count;
                float free = 100f;
                foreach (var c in Plan.Cells()) if (Plan.Zone(c) != room && !Plan.IsEnclosure(c)) free = Mathf.Min(free, (Geo.Center(c) - center).magnitude);
                free -= 0.75f;
                float turn = RugTurn[rug] * Mathf.Deg2Rad;
                var woven = Kit("tapis_" + rug);
                if (rug == "rond") { float rad = free * 0.95f; woven.TopFitted(Geo.Disc(center, rad, 48), RugHeight, center, Vector2.one * rad); }
                else { var half = new Vector2(free * 1.05f, free * 0.7f); woven.TopFitted(Geo.Box(center, half, turn), RugHeight, center, half, turn); }
            }
        }

        // --- Murs ---

        void BuildWall(Vector2 a, Vector2 b, bool outer, float high = WallHeight, bool cut = true)
        {
            if ((a - b).magnitude < 0.001f) return;
            float thick = outer ? OuterThick : InnerThick;
            var shape = Geo.Strip(a, b, thick);
            if (cut) Kit("uni", CutColor).Top(shape, high);
            if (!outer)
            {
                Kit("boiserie").Sides(shape, 0f, high, WallHeight);
                Kit("bois", BaseboardColor).Prism(Geo.Strip(a, b, thick + 0.05f), 0f, 0.08f);
                return;
            }
            var inward = Inward(a, b);
            float half = thick * 0.5f;
            var inside = inward * half * 0.5f;
            Kit("boiserie").Sides(Geo.Strip(a + inside, b + inside, half), 0f, high, WallHeight);
            Kit("facade").Sides(Geo.Strip(a - inside, b - inside, half), 0f, high, 2f);
            var skirt = inward * (half * 0.5f + 0.0125f);
            Kit("pierre", StoneColor).Prism(Geo.Strip(a - skirt, b - skirt, half + 0.025f), 0f, 0.16f, 1.5f);
            Kit("bois", BaseboardColor).Prism(Geo.Strip(a + skirt, b + skirt, half + 0.025f), 0f, 0.08f);
        }

        Vector2 Inward(Vector2 a, Vector2 b)
        {
            var normal = Geo.Ortho((b - a).normalized);
            var mid = (a + b) * 0.5f;
            return Plan.Rooms.ContainsKey(ZoneAt(mid + normal * 0.6f)) ? normal : -normal;
        }

        public string ZoneAt(Vector2 p)
        {
            int row = Mathf.RoundToInt(p.y / (1.5f * (float)Hex.Radius));
            var guess = new Cell(Mathf.RoundToInt(p.x - (row % 2 != 0 ? 0.5f : 0f)), row);
            string best = ""; float bd = float.MaxValue;
            foreach (var c in new List<Cell>(Hex.Neighbors(guess)) { guess })
            {
                if (Plan.Char(c) == ' ' || Plan.IsOpening(c)) continue;
                float d = (Geo.Center(c) - p).magnitude;
                if (d < bd) { bd = d; best = Plan.Zone(c); }
            }
            return best;
        }

        void NotePost(Vector2 at, bool outer)
        {
            var k = new Vector2Int(Mathf.RoundToInt(at.x * 1000), Mathf.RoundToInt(at.y * 1000));
            if (!posts.ContainsKey(k) || outer) posts[k] = (at, outer);
        }

        void BuildPost(Vector2 at, bool outer)
        {
            float radius = (outer ? OuterThick : InnerThick) * 0.5f;
            var shape = Geo.Disc(at, radius);
            Kit(outer ? "facade" : "boiserie").Sides(shape, 0f, WallHeight, outer ? 2f : WallHeight);
            Kit("uni", CutColor).Top(shape, WallHeight);
            var skirt = Geo.Disc(at, radius + 0.025f);
            if (outer) Kit("pierre", StoneColor).Prism(skirt, 0f, 0.16f, 1.5f);
            else Kit("bois", BaseboardColor).Prism(skirt, 0f, 0.08f);
        }

        void BuildOpening(Cell c)
        {
            var o = Plan.Openings[c];
            var wall = o.A("mur");
            var a = Geo.Corner(c, (string)wall[0]); var b = Geo.Corner(c, (string)wall[1]);
            bool outer = o.A("relie").Contains(VillaPlan.Outside);
            var kind = o.S("type");
            float width = Mathf.Min(kind != "porte_interieure" ? 0.86f : 0.78f, (a - b).magnitude - 0.18f);
            var along = (b - a).normalized;
            var left = (a + b) * 0.5f - along * width * 0.5f;
            var right = (a + b) * 0.5f + along * width * 0.5f;
            BuildWall(a, left, outer); BuildWall(right, b, outer);
            NotePost(a, outer); NotePost(b, outer);
            if (kind == "fenetre") BuildWindow(c, left, right, outer);
            else BuildDoor(c, left, right, kind == "porte_exterieure", outer);
        }

        void BuildDoor(Cell c, Vector2 left, Vector2 right, bool exterior, bool outer)
        {
            var along = (right - left).normalized;
            float depth = (outer ? OuterThick : InnerThick) + 0.05f;
            var wood = Kit("bois", FrameColor);
            wood.Prism(Geo.Strip(left, left + along * 0.05f, depth), 0f, WallHeight);
            wood.Prism(Geo.Strip(right - along * 0.05f, right, depth), 0f, WallHeight);
            if (exterior) Kit("pierre", StoneColor).Prism(Geo.Strip(left, right, depth + 0.26f), 0f, 0.04f, 1.5f);
            // Le vantail, objet à part monté sur sa charnière (côté gauche) pour pouvoir s'ouvrir.
            float leafT = exterior ? 0.07f : 0.045f;
            var hingeAt = left + along * 0.05f;
            float len = (right - left).magnitude - 0.1f;
            var leaf = new MeshKit();
            leaf.Prism(Geo.Strip(Vector2.zero, new Vector2(len, 0), leafT), 0f, WallHeight - 0.03f);
            var knob = new MeshKit();
            knob.Prism(Geo.Strip(new Vector2(len - 0.14f, 0), new Vector2(len - 0.09f, 0), leafT + 0.08f), 0.42f, 0.46f);
            var hinge = new GameObject("porte " + c).transform;
            hinge.SetParent(transform, false);
            hinge.localPosition = Geo.W(hingeAt);
            hinge.localRotation = Quaternion.Euler(0, -Mathf.Atan2(-along.y, along.x) * Mathf.Rad2Deg, 0);
            Mats.Node("vantail", hinge, leaf.Build(), Mats.Make(exterior ? OuterDoorColor : DoorColor, Mats.Tex("Textures/bois"), null, 0.35f));
            Mats.Node("poignee", hinge, knob.Build(), Mats.Make(BrassColor, null, null, 0.7f, 0.9f));
            Leaves[c] = new List<(Transform, float)> { (hinge, 1f) };
        }

        void BuildWindow(Cell c, Vector2 left, Vector2 right, bool outer)
        {
            var along = (right - left).normalized;
            float thick = outer ? OuterThick : InnerThick;
            BuildWall(left, right, outer, SillHeight, false);
            Kit("pierre", StoneColor).Prism(Geo.Strip(left - along * 0.03f, right + along * 0.03f, thick + 0.14f), SillHeight, SillHeight + 0.05f, 1.5f);
            var frame = Kit("uni", WindowFrame);
            float bottom = SillHeight + 0.05f;
            frame.Prism(Geo.Strip(left, right, 0.07f), bottom, bottom + 0.045f);
            var mid = (left + right) * 0.5f;
            foreach (var (p, q) in new[] { (left, left + along * 0.045f), (mid - along * 0.02f, mid + along * 0.02f), (right - along * 0.045f, right) })
                frame.Prism(Geo.Strip(p, q, 0.07f), bottom, WallHeight);
            Kit("verre", Glass).Prism(Geo.Strip(left + along * 0.045f, right - along * 0.045f, 0.02f), bottom + 0.045f, WallHeight - 0.02f);
        }

        // --- Enceinte, grille, abords ---

        void BuildEnclosure()
        {
            var rect = EnclosureRect;
            float gFrom = 1000f, gTo = -1000f;
            foreach (var c in Plan.Cells())
                if (Plan.IsGate(c)) { gFrom = Mathf.Min(gFrom, Geo.Center(c).x - 0.5f); gTo = Mathf.Max(gTo, Geo.Center(c).x + 0.5f); }
            var nw = rect.position; var ne = new Vector2(rect.xMax, rect.yMin); var sw = new Vector2(rect.xMin, rect.yMax); var se = new Vector2(rect.xMax, rect.yMax);
            var runs = new List<(Vector2, Vector2)> { (nw, ne), (ne, se), (nw, sw) };
            if (gFrom < gTo)
            {
                runs.Add((sw, new Vector2(gFrom, rect.yMax))); runs.Add((new Vector2(gTo, rect.yMax), se));
                BuildGate(new Vector2(gFrom, rect.yMax), new Vector2(gTo, rect.yMax));
            }
            else runs.Add((sw, se));
            foreach (var (a, b) in runs)
            {
                Kit("brique").Sides(Geo.Strip(a, b, EnclosureThick), 0f, EnclosureHeight, 1f);
                Kit("pierre", StoneColor).Prism(Geo.Strip(a, b, EnclosureThick + 0.1f), EnclosureHeight, EnclosureHeight + 0.07f, 1.5f);
                int count = Mathf.Max(1, Mathf.RoundToInt((a - b).magnitude / PillarSpacing));
                for (int i = 0; i <= count; i++) BuildPillar(Vector2.Lerp(a, b, (float)i / count), 0.4f, EnclosureHeight + 0.2f);
            }
        }

        void BuildPillar(Vector2 at, float width, float height)
        {
            var half = Vector2.one * width * 0.5f;
            Kit("brique").Sides(Geo.Box(at, half), 0f, height, 1f);
            Kit("pierre", StoneColor).Prism(Geo.Box(at, half + Vector2.one * 0.05f), height, height + 0.08f, 1.5f);
            Kit("pierre", StoneColor).Prism(Geo.Box(at, half * 0.6f), height + 0.08f, height + 0.16f, 1.5f);
        }

        void BuildGate(Vector2 a, Vector2 b)
        {
            BuildPillar(a - new Vector2(0.12f, 0), 0.56f, 1.55f);
            BuildPillar(b + new Vector2(0.12f, 0), 0.56f, 1.55f);
            var from = a + new Vector2(0.18f, 0); var to = b - new Vector2(0.18f, 0);
            var mid = (from + to) * 0.5f;
            var ironMat = Mats.Make(Iron, null, null, 0.45f, 0.6f);
            var gateCells = Plan.Cells().Where(Plan.IsGate).ToList();
            var leaves = new List<(Transform, float)>();
            foreach (var (start, end, sign) in new[] { (from, mid - new Vector2(0.015f, 0), 1f), (to, mid + new Vector2(0.015f, 0), -1f) })
            {
                var hinge = new GameObject("grille").transform;
                hinge.SetParent(transform, false);
                hinge.localPosition = Geo.W(start);
                var k = new MeshKit();
                float len = (end - start).magnitude, dir = Mathf.Sign(end.x - start.x);
                k.Prism(Geo.Strip(Vector2.zero, new Vector2(len * dir, 0), 0.045f), 0.1f, 0.15f);
                k.Prism(Geo.Strip(Vector2.zero, new Vector2(len * dir, 0), 0.045f), 1.08f, 1.13f);
                int bars = 9;
                for (int i = 0; i <= bars; i++)
                {
                    float x = len * dir * i / bars;
                    float rise = 1f - Mathf.Abs((start.x + x) - mid.x) / (mid.x - from.x);
                    k.Prism(Geo.Box(new Vector2(x, 0), Vector2.one * 0.016f), 0.05f, 1.2f + 0.28f * rise);
                }
                Mats.Node("vantail", hinge, k.Build(), ironMat);
                leaves.Add((hinge, sign));
            }
            foreach (var c in gateCells) Leaves[c] = leaves;
        }

        void BuildSurroundings()
        {
            var rect = EnclosureRect;
            var outside = new Rect(rect.x - SidewalkWidth, rect.y - SidewalkWidth, rect.width + 2 * SidewalkWidth, rect.height + 2 * SidewalkWidth);
            var far = new Rect(rect.x - 170, rect.y - 170, rect.width + 340, rect.height + 340);
            // Les jardins voisins : pelouse sombre tout autour, la rue passe au sud.
            Kit("uni", Surroundings).Top(Geo.Box(far.center, far.size * 0.5f), -0.06f);
            var road = new Rect(far.x, outside.yMax, far.width, RoadWidth);
            Kit("asphalte").Top(Geo.Box(road.center, road.size * 0.5f), -0.04f, 3f);
            foreach (var band in new[] {
                new Rect(outside.x, outside.y, outside.width, SidewalkWidth), new Rect(outside.x, rect.yMax, outside.width, SidewalkWidth),
                new Rect(outside.x, rect.y, SidewalkWidth, rect.height), new Rect(rect.xMax, rect.y, SidewalkWidth, rect.height) })
                Kit("pierre", SidewalkColor).Prism(Geo.Box(band.center, band.size * 0.5f), -0.06f, SidewalkHeight, 1.3f);
            // Au-delà du trottoir d'en face, une rangée de façades sombres ferme la rue.
            var front = new Rect(far.x, road.yMax + SidewalkWidth, far.width, 6f);
            Kit("pierre", SidewalkColor).Prism(Geo.Box(new Vector2(road.center.x, road.yMax + SidewalkWidth * 0.5f), new Vector2(far.width * 0.5f, SidewalkWidth * 0.5f)), -0.06f, SidewalkHeight, 1.3f);
            var rnd = new System.Random(1982);
            for (float x = rect.x - 12; x < rect.xMax + 12; x += 4.2f)
            {
                float h = 3.2f + (float)rnd.NextDouble() * 2.2f, w = 3.9f;
                Kit("facade", new Color(0.55f, 0.52f, 0.5f)).Prism(Geo.Box(new Vector2(x + w * 0.5f, front.y + 3f), new Vector2(w * 0.5f, 3f)), 0f, h, 2f);
            }
        }

        // --- Arbres, décor ---

        public readonly List<Transform> TreeNodes = new List<Transform>();
        readonly HashSet<Transform> cleared = new HashSet<Transform>();

        /// Les arbres qui cachent un pion (à moins de deux mètres de lui) ne gardent que leur ombre.
        public void ClearTrees(IEnumerable<Vector3> around)
        {
            var now = new HashSet<Transform>();
            foreach (var t in TreeNodes)
                foreach (var p in around)
                {
                    var d = t.position - p; d.y = 0;
                    if (d.sqrMagnitude < 2.2f * 2.2f) { now.Add(t); break; }
                }
            foreach (var t in TreeNodes)
            {
                bool hide = now.Contains(t);
                if (hide == cleared.Contains(t)) continue;
                foreach (var r in t.GetComponentsInChildren<Renderer>())
                    r.shadowCastingMode = hide ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                if (hide) cleared.Add(t); else cleared.Remove(t);
            }
        }

        void BuildTrees()
        {
            var model = Resources.Load<GameObject>("Models/arbre");
            if (model == null) return;
            // Arbres des propriétés voisines, à l'ouest, à l'est et au nord (jamais sur la rue).
            var rect = EnclosureRect;
            var near = new Rect(rect.x - SidewalkWidth - 1.5f, rect.y - SidewalkWidth - 1.5f, rect.width + 2 * SidewalkWidth + 3f, rect.height + SidewalkWidth + 1.5f);
            var rng = new System.Random(1906);
            int placed = 0;
            for (int i = 0; i < 400 && placed < 0; i++)
            {
                var p = new Vector2(rect.x - 16 + (float)rng.NextDouble() * (rect.width + 32), rect.y - 14 + (float)rng.NextDouble() * (rect.height + 14));
                if (near.Contains(p)) continue;
                var o = Instantiate(model, transform);
                Mats.Adopt(o);
                o.name = "arbre_voisin";
                o.transform.localPosition = Geo.W(p);
                o.transform.localRotation = Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0);
                o.transform.localScale = Vector3.one * (0.9f + (float)rng.NextDouble() * 0.5f);
                placed++;
            }
            foreach (var c in Plan.Trees)
            {
                var rnd = new System.Random(c.X * 7919 + c.Y * 104729);
                var t = Instantiate(model, transform);
                Mats.Adopt(t);
                t.name = "arbre";
                TreeNodes.Add(t.transform);
                t.transform.localPosition = Geo.World(c) + new Vector3((float)rnd.NextDouble() * 0.3f - 0.15f, 0, (float)rnd.NextDouble() * 0.3f - 0.15f);
                t.transform.localRotation = Quaternion.Euler(0, (float)rnd.NextDouble() * 360f, 0);
                t.transform.localScale = Vector3.one * (0.85f + (float)rnd.NextDouble() * 0.3f);
            }
        }

        void BuildPaintings()
        {
            var best = new Dictionary<string, (Vector2 a, Vector2 b, float len, Vector2 inward, bool outer)>();
            foreach (var s in Outline.Segments)
            {
                if (!s.wall) continue;
                float len = (s.b - s.a).magnitude;
                var normal = Geo.Ortho((s.b - s.a).normalized);
                foreach (var side in new[] { 1f, -1f })
                {
                    var room = ZoneAt((s.a + s.b) * 0.5f + normal * side * 0.6f);
                    if (Plan.Rooms.ContainsKey(room) && (!best.ContainsKey(room) || len > best[room].len))
                        best[room] = (s.a, s.b, len, normal * side, s.outer);
                }
            }
            var lamp = Resources.Load<GameObject>("Models/lampe_petrole");
            var rooms = best.Keys.OrderBy(k => k, System.StringComparer.Ordinal).ToList();
            for (int i = 0; i < rooms.Count; i++)
            {
                var w = best[rooms[i]];
                if (w.len < 1.1f) continue;
                float thick = w.outer ? OuterThick * 0.5f : InnerThick * 0.5f;
                var along = (w.b - w.a).normalized;
                var face = (w.a + w.b) * 0.5f + w.inward * (thick + 0.006f);
                HangPainting(Paintings[i % Paintings.Length], face, w.inward);
                if (w.len >= 1.5f) BuildLampShelf(face + along * 0.5f, w.inward, lamp);
            }
        }

        void HangPainting(string name, Vector2 at, Vector2 inward)
        {
            var tex = Mats.Tex("Textures/Decor/" + name);
            if (tex == null) return;
            float ratio = (float)tex.width / tex.height;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = name;
            q.transform.SetParent(transform, false);
            q.transform.localScale = new Vector3(PaintingHeight * ratio, PaintingHeight, 1);
            q.transform.localPosition = Geo.W(at, PaintingBottom + PaintingHeight * 0.5f);
            // Un quad regarde vers -z : on tourne sa face visible vers l'intérieur de la pièce.
            var dir = Geo.W(inward, 0);
            q.transform.localRotation = Quaternion.LookRotation(-dir, Vector3.up);
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = Mats.Make(Color.white, tex, null, 0.4f);
            r.shadowCastingMode = ShadowCastingMode.Off;
            // Cadre doré.
            var frame = new MeshKit();
            var c = at + inward * 0.004f; var al = Geo.Ortho(inward);
            float hw = PaintingHeight * ratio * 0.5f + 0.03f;
            frame.Prism(Geo.Strip(c - al * hw, c + al * hw, 0.02f), PaintingBottom - 0.03f, PaintingBottom);
            frame.Prism(Geo.Strip(c - al * hw, c + al * hw, 0.02f), PaintingBottom + PaintingHeight, PaintingBottom + PaintingHeight + 0.03f);
            frame.Prism(Geo.Strip(c - al * hw, c - al * (hw - 0.03f), 0.02f), PaintingBottom, PaintingBottom + PaintingHeight);
            frame.Prism(Geo.Strip(c + al * (hw - 0.03f), c + al * hw, 0.02f), PaintingBottom, PaintingBottom + PaintingHeight);
            Mats.Node("cadre", transform, frame.Build(), Mats.Make(BrassColor, null, null, 0.6f, 0.8f), false);
        }

        void BuildLampShelf(Vector2 at, Vector2 inward, GameObject lamp)
        {
            var along = Geo.Ortho(inward);
            var center = at + inward * 0.07f;
            Kit("bois", FrameColor).Prism(Geo.Box(center, new Vector2(0.11f, 0.07f), Mathf.Atan2(along.y, along.x)), ShelfHeight - 0.03f, ShelfHeight);
            var top = Geo.W(center, ShelfHeight);
            if (lamp != null)
            {
                var l = Instantiate(lamp, transform);
                Mats.Adopt(l);
                l.transform.localPosition = top;
                var flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(flame.GetComponent<Collider>());
                flame.transform.SetParent(transform, false);
                flame.transform.localPosition = top + new Vector3(0, 0.16f, 0);
                flame.transform.localScale = Vector3.one * 0.06f;
                var fr = flame.GetComponent<MeshRenderer>();
                fr.sharedMaterial = Mats.Emissive(new Color(1f, 0.85f, 0.6f), 6f);
                fr.shadowCastingMode = ShadowCastingMode.Off;
            }
            var light = new GameObject("lampe").AddComponent<Light>();
            light.transform.SetParent(transform, false);
            light.transform.localPosition = top + new Vector3(0, 0.25f, 0) + Geo.W(inward, 0) * 0.15f;
            light.type = LightType.Point;
            light.color = LampColor;
            light.intensity = 1.6f;
            light.range = 3.2f;
            light.shadows = LightShadows.None;
            light.gameObject.AddComponent<Flicker>();
            RoomLamps.Add(light);
        }

        void BuildStreetLamps()
        {
            var model = Resources.Load<GameObject>("Models/reverbere");
            var rect = EnclosureRect;
            float y = rect.yMax + SidewalkWidth - 0.3f, mid = rect.center.x, off = 3f;
            int n = 0;
            while (mid + off < rect.xMax)
            {
                foreach (var x in new[] { mid - off, mid + off })
                {
                    if (model != null) { var p = Instantiate(model, transform); Mats.Adopt(p); p.transform.localPosition = Geo.W(new Vector2(x, y)); }
                    var light = new GameObject("reverbere").AddComponent<Light>();
                    light.transform.SetParent(transform, false);
                    light.transform.localPosition = Geo.W(new Vector2(x, y), 2.55f);
                    light.type = LightType.Point;
                    light.color = new Color(1f, 0.8f, 0.52f);
                    light.intensity = 5f;
                    light.range = 7.5f;
                    light.shadows = n < 2 ? LightShadows.Soft : LightShadows.None;
                    n++;
                }
                off += 6f;
            }
        }

        /// Ouvre puis referme une porte ou la grille (la serrure est à refaire à chaque passage).
        /// stayOpen : la grille forcée reste grande ouverte pour la bande.
        public System.Collections.IEnumerator Swing(Cell c, float hold = 0.9f, bool stayOpen = false)
        {
            if (!Leaves.TryGetValue(c, out var leaves)) yield break;
            if (stayOpen && opened.Contains(c)) yield break;
            var start = leaves.Select(l => l.hinge.localRotation).ToList();
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.45f)
            {
                for (int i = 0; i < leaves.Count; i++) leaves[i].hinge.localRotation = start[i] * Quaternion.Euler(0, -75f * leaves[i].sign * Smooth(t), 0);
                yield return null;
            }
            if (stayOpen) { foreach (var kv in Leaves) if (kv.Value == leaves) opened.Add(kv.Key); yield break; }
            yield return new WaitForSeconds(hold);
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.6f)
            {
                for (int i = 0; i < leaves.Count; i++) leaves[i].hinge.localRotation = start[i] * Quaternion.Euler(0, -75f * leaves[i].sign * (1 - Smooth(t)), 0);
                yield return null;
            }
            for (int i = 0; i < leaves.Count; i++) leaves[i].hinge.localRotation = start[i];
        }

        readonly HashSet<Cell> opened = new HashSet<Cell>();

        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }
    }

    /// Flamme de lampe à pétrole : la lumière vacille doucement.
    public sealed class Flicker : MonoBehaviour
    {
        Light l; float baseI, seed;
        /// Multiplie l'éclat (lampes montées pendant l'alerte) ; Nervous : flamme plus agitée.
        public float Gain = 1f, Nervous = 0f;
        /// Éclat commun à toutes les lampes, réglé par l'ambiance choisie (1 : réglage d'origine).
        public static float Ambience = 1f;
        void Start() { l = GetComponent<Light>(); baseI = l.intensity; seed = Random.value * 100f; }
        void Update()
        {
            float calm = 0.88f + 0.12f * Mathf.PerlinNoise(seed, Time.time * 2.3f);
            float jump = 0.75f + 0.25f * Mathf.PerlinNoise(seed, Time.time * 9f);
            l.intensity = baseI * Gain * Ambience * Mathf.Lerp(calm, jump, Nervous);
        }
    }
}
