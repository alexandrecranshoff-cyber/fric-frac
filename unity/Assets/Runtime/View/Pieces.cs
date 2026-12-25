using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace FricFrac.View
{
    /// Ce que l'écran montre d'un pion : sa case, son côté d'une ouverture, son état. Tenu à part de
    /// l'état des règles et avancé événement par événement pendant le film d'un geste : le brouillard
    /// et les pions visibles se décident sur ce qui est montré, jamais sur la fin du geste. C'est ce
    /// qui faisait disparaître un voleur poursuivi dans la version Godot : il était déjà « pris »
    /// dans l'état alors que le garde courait encore vers lui à l'écran.
    public sealed class Shown
    {
        public Cell Pos = Cell.None; public int Side = -1; public Status Status;
        public bool OnBoard => Status == Status.Active || Status == Status.Ko || Status == Status.Dead;
    }

    /// Les pions sur la maquette (portage de pieces_view.gd) : voleurs et gardes riggés et animés,
    /// dormeurs dans leur lit, meubles sous leur housse tant qu'ils ne sont pas découverts, silhouettes
    /// des gardes perdus de vue. Ne lit l'état que pour le montrer.
    public sealed class Pieces : MonoBehaviour
    {
        public const float WalkSeconds = 0.5f, GuardStepSeconds = 0.42f, BedTop = 0.5f, StretchMax = 1.45f;
        static readonly Dictionary<string, (float h, Vector2 size)> Look = new Dictionary<string, (float, Vector2)>
        {
            { "secretaire", (1.15f, new Vector2(0.82f, 0.55f)) }, { "coffre_fort", (0.85f, new Vector2(0.66f, 0.62f)) },
            { "armoire", (1.4f, new Vector2(0.62f, 0.5f)) }, { "gueridon", (1.0f, new Vector2(0.55f, 0.55f)) },
            { "fauteuil", (0.95f, new Vector2(0.66f, 0.62f)) }, { "lit", (1.0f, new Vector2(0.9f, 0.95f)) },
            { "housse", (0.9f, new Vector2(0.8f, 0.72f)) },
        };
        static readonly Vector3 SleeperSize = new Vector3(1.7f, 0.45f, 0.85f);
        public static readonly Color[] PlayerColors =
        {
            new Color(0.96f, 0.74f, 0.3f), new Color(0.45f, 0.75f, 1f), new Color(0.55f, 0.9f, 0.5f),
            new Color(0.95f, 0.45f, 0.75f), new Color(0.7f, 0.55f, 1f), new Color(0.95f, 0.55f, 0.35f),
        };

        GameState state;
        VillaPlan plan;
        public readonly Dictionary<int, Shown> Display = new Dictionary<int, Shown>();
        public readonly Dictionary<int, Transform> Nodes = new Dictionary<int, Transform>();
        public readonly Dictionary<int, Actor> Actors = new Dictionary<int, Actor>();
        public readonly Dictionary<int, Transform> FurnitureNodes = new Dictionary<int, Transform>();
        readonly Dictionary<int, string> dressed = new Dictionary<int, string>();
        readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        readonly Dictionary<int, Renderer> rings = new Dictionary<int, Renderer>();
        readonly Dictionary<int, int> streetRank = new Dictionary<int, int>();
        readonly Dictionary<int, float> lastStep = new Dictionary<int, float>();
        readonly HashSet<int> hidden = new HashSet<int>();
        Vector3 gateMiddle;
        public int Current = -1;

        public static Pieces Create(Transform parent, GameState s)
        {
            var go = new GameObject("Pions");
            go.transform.SetParent(parent, false);
            var p = go.AddComponent<Pieces>();
            p.Setup(s);
            return p;
        }

        void Setup(GameState s)
        {
            state = s; plan = s.Plan;
            var gates = plan.Cells().Where(plan.IsGate).ToList();
            foreach (var c in gates) gateMiddle += Geo.World(c);
            gateMiddle /= Mathf.Max(gates.Count, 1);
            foreach (var p in s.Pawns)
            {
                Transform node;
                switch (p.Kind)
                {
                    case Kind.Thief: node = ThiefNode(p); streetRank[p.Id] = streetRank.Count; break;
                    case Kind.Guard: node = GuardNode(p); break;
                    default: node = SleeperNode(); break;
                }
                node.name = "pion_" + p.Id;
                node.SetParent(transform, false);
                Nodes[p.Id] = node;
                Display[p.Id] = new Shown();
                if (!p.IsSleeper) AddRing(p, node);
            }
            foreach (var f in s.Furniture)
            {
                var node = new GameObject("meuble_" + f.Id).transform;
                node.SetParent(transform, false);
                FurnitureNodes[f.Id] = node;
            }
            foreach (var g in s.Guards())
            {
                var ghost = GuardGhost();
                ghost.transform.SetParent(transform, false);
                ghost.SetActive(false);
                ghosts[g.Id] = ghost;
            }
            SyncAll();
        }

        // --- Ce qui est montré ---

        /// Recopie l'état des règles dans ce qui est montré et remet chaque pion et meuble à sa place.
        public void SyncAll()
        {
            foreach (var p in state.Pawns) { Note(p); Place(p); }
            foreach (var f in state.Furniture) Dress(f);
        }

        public void Note(Pawn p)
        {
            var d = Display[p.Id];
            d.Pos = p.Pos; d.Side = p.Side; d.Status = p.Status;
        }

        public void SetShown(int id, Cell pos, int side) { var d = Display[id]; d.Pos = pos; d.Side = side; }
        public void SetStatus(int id, Status s) { Display[id].Status = s; }

        /// Pose un pion sur sa case montrée, couché s'il est assommé ou mort, caché s'il a quitté le plateau.
        public void Place(Pawn p)
        {
            var node = Nodes[p.Id];
            var d = Display[p.Id];
            if (p.IsSleeper)
            {
                var f = state.GetFurniture(p.FurnitureId);
                node.position = FurnitureCenter(f) + Vector3.up * BedTop;
                node.rotation = Quaternion.Euler(0, FurnitureTurn(f), 0);
                return;
            }
            bool gone = d.Status == Status.Escaped || d.Status == Status.Arrested;
            if (gone) { node.gameObject.SetActive(false); return; }
            node.position = PositionOf(p.Id);
            bool down = d.Status == Status.Ko || d.Status == Status.Dead;
            var yaw = Quaternion.Euler(0, node.eulerAngles.y, 0);
            if (d.Status == Status.Outside) yaw = Quaternion.LookRotation(Vector3.forward); // face à la villa
            node.rotation = down ? yaw * Quaternion.Euler(-90, 0, 0) : yaw;
            if (down) node.position += Vector3.up * 0.15f;
            if (Actors.TryGetValue(p.Id, out var a)) { a.Freeze(down); if (!down) a.Idle(); }
            ApplyVisible(p);
        }

        /// Montre ou cache un pion (brouillard). Un dormeur ne se voit que sur un lit découvert.
        public void SetVisible(Pawn p, bool shown)
        {
            if (shown) hidden.Remove(p.Id); else hidden.Add(p.Id);
            ApplyVisible(p);
        }

        void ApplyVisible(Pawn p)
        {
            var d = Display[p.Id];
            bool on = !hidden.Contains(p.Id) && d.Status != Status.Escaped && d.Status != Status.Arrested;
            if (p.IsSleeper) on = on && state.GetFurniture(p.FurnitureId).Revealed && d.Status != Status.Dead;
            Nodes[p.Id].gameObject.SetActive(on);
            if (rings.TryGetValue(p.Id, out var r))
            {
                bool ring = on && d.Status != Status.Ko && d.Status != Status.Dead && (p.IsThief ? d.Status != Status.Outside || p.Id == Current : d.Status == Status.Active);
                r.gameObject.SetActive(ring);
                if (ring)
                {
                    Color c = p.IsThief ? ColorOf(p) : (p.Alerted ? new Color(0.95f, 0.25f, 0.15f) : new Color(0.55f, 0.62f, 0.85f));
                    float a = p.IsThief ? (p.Id == Current ? 0.95f : 0.4f) : 0.45f;
                    r.sharedMaterial.SetColor("_Color", new Color(c.r, c.g, c.b, a));
                    r.sharedMaterial.SetColor("_BaseColor", new Color(c.r, c.g, c.b, a));
                    r.transform.localScale = Vector3.one * (p.Id == Current ? 1.15f : 1f);
                }
            }
        }

        /// Couleur d'un voleur : celle de son joueur au tour de rôle, la sienne en solo.
        public Color ColorOf(Pawn p) => PlayerColors[(p.Player > 0 ? p.Player - 1 : Mathf.Max(state.Order.IndexOf(p.Id), 0)) % PlayerColors.Length];

        public bool IsVisible(int id) => Nodes[id].gameObject.activeSelf;

        public Vector3 PositionOf(int id)
        {
            var d = Display[id];
            if (d.Status == Status.Outside) return StreetSpot(streetRank.TryGetValue(id, out var r) ? r : 0);
            return CellSpot(d.Pos, d.Side);
        }

        public Vector3 CellSpot(Cell c, int side = -1)
        {
            if (c == Cell.None) return gateMiddle;
            if (plan.IsWall(c)) return Geo.World(c, VillaView.EnclosureHeight);
            var at = Geo.World(c);
            if (plan.IsOpening(c) && side >= 0)
            {
                // Du côté du mur où il se tient : vers les cases voisines de ce côté.
                var lean = Vector3.zero;
                foreach (var d in Hex.Directions)
                    if (plan.OpeningSide(c, d) == side) lean += Geo.World(Hex.Step(c, d)) - at;
                if (lean.sqrMagnitude > 0.0001f) at += lean.normalized * 0.27f;
            }
            return at;
        }

        Vector3 StreetSpot(int rank) =>
            gateMiddle + new Vector3((rank - 1) * 0.9f - 0.4f * (rank % 2), 0, -(1.7f + 0.5f * (rank / 3)));

        public void ShowGhost(int guard, Cell c, bool on)
        {
            if (!ghosts.TryGetValue(guard, out var g)) return;
            g.SetActive(on && c != Cell.None);
            if (on && c != Cell.None) g.transform.position = CellSpot(c);
        }

        // --- Animations (coroutines) ---

        /// Fait marcher un voleur le long d'un chemin de cases ; la case montrée suit chaque pas. Le pion suit
        /// une courbe lisse (Catmull-Rom) passant par les cases, à vitesse constante, et se tourne peu à peu
        /// dans le sens de la marche ; l'animation est jouée à la vitesse qui colle les pieds au sol.
        public IEnumerator Walk(Pawn p, Cell from, List<Cell> path, System.Action<Cell> stepped = null)
        {
            var node = Nodes[p.Id];
            hidden.Remove(p.Id);
            ApplyVisible(p);
            Actors.TryGetValue(p.Id, out var a);
            var pts = new List<Vector3> { node.position };
            var sides = new List<int>();
            var previous = from;
            foreach (var cell in path)
            {
                int side = Movement.SideAfter(state, previous, cell);
                pts.Add(CellSpot(cell, side)); sides.Add(side);
                previous = cell;
            }
            if (a != null)
            {
                string clip = a.Has("marche_accroupie") ? "marche_accroupie" : a.Has("marche_furtive") ? "marche_furtive" : "attente";
                a.Play(clip, GaitSpeed(a, clip, 1f / WalkSeconds));
            }
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector3 p0 = pts[Mathf.Max(i - 1, 0)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Mathf.Min(i + 2, pts.Count - 1)];
                float seg = WalkSeconds * Mathf.Max(0.35f, Vector3.Distance(p1, p2));
                for (float t = 0; t < 1f; t += Time.deltaTime / seg)
                {
                    var pos = CatmullRom(p0, p1, p2, p3, t);
                    var ahead = CatmullRom(p0, p1, p2, p3, Mathf.Min(1f, t + 0.08f)) - pos; ahead.y = 0;
                    if (ahead.sqrMagnitude < 1e-6f) { ahead = p2 - p1; ahead.y = 0; }
                    if (ahead.sqrMagnitude > 1e-6f)
                        node.rotation = Quaternion.Slerp(node.rotation, Quaternion.LookRotation(ahead), 1f - Mathf.Exp(-14f * Time.deltaTime));
                    node.position = pos;
                    yield return null;
                }
                node.position = p2;
                SetShown(p.Id, path[i], sides[i]);
                stepped?.Invoke(path[i]);
            }
            a?.Idle();
        }

        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
        }

        /// Vitesse de lecture d'une marche pour qu'elle avance de « speed » unités par seconde, bornée
        /// pour rester naturelle (un pas trop vif ou trop lent se voit plus qu'un léger glissement).
        static float GaitSpeed(Actor a, string clip, float speed)
        {
            float natural = a.NaturalSpeed(clip);
            return natural > 0.05f ? Mathf.Clamp(speed / natural, 0.6f, 3.2f) : 1f;
        }

        /// Saut ou escalade : un bond vers l'arrivée.
        public IEnumerator Hop(Pawn p, Vector3 to, float height = 0.6f)
        {
            var node = Nodes[p.Id];
            hidden.Remove(p.Id);
            ApplyVisible(p);
            // Un bond, ramassé sur lui-même : plutôt que de flotter debout en pose d'attente.
            Actors.TryGetValue(p.Id, out var a);
            if (a != null && a.Has("marche_accroupie")) a.Play("marche_accroupie", 1.6f);
            yield return Glide(node, to, 0.55f, height);
            a?.Idle();
        }

        IEnumerator Glide(Transform node, Vector3 goal, float time, float height)
        {
            var start = node.position;
            var flat = goal - start; flat.y = 0;
            if (flat.sqrMagnitude > 0.0001f) StartCoroutine(Turn(node, Quaternion.LookRotation(flat)));
            for (float t = 0; t < 1f; t += Time.deltaTime / time)
            {
                node.position = Vector3.Lerp(start, goal, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * height;
                yield return null;
            }
            node.position = goal;
        }

        IEnumerator Turn(Transform node, Quaternion goal)
        {
            var from = node.rotation;
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.15f) { node.rotation = Quaternion.Slerp(from, goal, t); yield return null; }
            node.rotation = goal;
        }

        /// Un pas de garde : la ronde au pas, la course dès l'alerte.
        public IEnumerator GuardStep(Pawn g, Cell to, bool run, bool animate)
        {
            var node = Nodes[g.Id];
            var goal = CellSpot(to);
            SetShown(g.Id, to, -1);
            if (!animate) { node.position = goal; yield break; }
            if (Actors.TryGetValue(g.Id, out var a))
            {
                var clip = run ? "course" : "ronde";
                float rate = GaitSpeed(a, clip, 1f / (GuardStepSeconds * (run ? 0.7f : 1f)));
                if (a.Current != clip) a.Play(clip, rate); else a.SetSpeed(rate);
            }
            yield return Glide(node, goal, GuardStepSeconds * (run ? 0.7f : 1f), 0f);
            StartCoroutine(GuardRest(g.Id));
        }

        IEnumerator GuardRest(int id)
        {
            float stamp = Time.time;
            lastStep[id] = stamp;
            yield return new WaitForSeconds(0.25f);
            if (lastStep[id] == stamp && Actors.TryGetValue(id, out var a)) a.Idle();
        }

        /// Un geste (ouvrir une porte, ramasser, guetter), puis retour à l'attente.
        public IEnumerator Gesture(Pawn p, string clip, float seconds = 1.4f)
        {
            if (!Actors.TryGetValue(p.Id, out var a) || !a.Has(clip)) { yield return new WaitForSeconds(seconds * 0.5f); yield break; }
            a.Play(clip, 1.6f);
            yield return new WaitForSeconds(seconds);
            a.Idle();
        }

        public void Face(int id, Vector3 at)
        {
            var node = Nodes[id];
            var d = at - node.position; d.y = 0;
            if (d.sqrMagnitude > 0.0001f) StartCoroutine(Turn(node, Quaternion.LookRotation(d)));
        }

        /// Chute d'un pion assommé ou tué : il bascule en arrière.
        public IEnumerator Fall(Pawn p)
        {
            var node = Nodes[p.Id];
            if (Actors.TryGetValue(p.Id, out var a)) a.Freeze(true);
            var from = node.rotation;
            var to = Quaternion.Euler(0, node.eulerAngles.y, 0) * Quaternion.Euler(-90, 0, 0);
            var start = node.position;
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.35f)
            {
                node.rotation = Quaternion.Slerp(from, to, t * t);
                node.position = start + Vector3.up * 0.15f * t;
                yield return null;
            }
            node.rotation = to;
        }

        // --- Meubles ---

        public void SetFurnitureVisible(Furniture f, bool on) => FurnitureNodes[f.Id].gameObject.SetActive(on);

        /// Habille un meuble selon ce qu'on sait de lui : housse, découvert, forcé ou vidé.
        public void Dress(Furniture f)
        {
            var key = f.Revealed ? f.Type : "housse";
            var look = key + (f.Revealed && (f.Emptied || f.Forced) ? ":vide" : "");
            if (dressed.TryGetValue(f.Id, out var was) && was == look) return;
            dressed[f.Id] = look;
            var node = FurnitureNodes[f.Id];
            foreach (Transform child in node) Destroy(child.gameObject);
            var (h, size) = Look.TryGetValue(key, out var l) ? l : Look["gueridon"];
            node.position = FurnitureCenter(f);
            node.rotation = Quaternion.Euler(0, FurnitureTurn(f), 0);
            float span = f.Cells.Count > 1 ? Vector3.Distance(Geo.World(f.Cells[0]), Geo.World(f.Cells[1])) : 0f;
            var prefab = Resources.Load<GameObject>("Models/" + key);
            if (prefab == null) return;
            var model = Instantiate(prefab, node);
            Mats.Adopt(model);
            model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.identity;
            Fit(model.transform, new Vector3(size.x + span, h, size.y), span > 0f);
            bool empty = f.Revealed && (f.Emptied || f.Forced);
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = ShadowCastingMode.On;
                if (!empty) continue;
                var mats = r.materials;
                foreach (var m in mats)
                {
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", m.GetColor("_BaseColor") * new Color(0.42f, 0.4f, 0.38f, 1f));
                    if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", m.GetColor("baseColorFactor") * new Color(0.42f, 0.4f, 0.38f, 1f));
                }
                r.materials = mats;
            }
        }

        /// Met un modèle à l'échelle de son encombrement, posé au sol et centré. Même échelle sur les
        /// trois axes, sauf la longueur d'un meuble de deux cases, qui peut s'étirer un peu.
        public static void Fit(Transform model, Vector3 room, bool longer)
        {
            var parent = model.parent;
            model.localScale = Vector3.one;
            var rs = model.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            // Encombrement dans le repère du parent.
            var inv = parent.worldToLocalMatrix;
            Bounds box = default; bool first = true;
            foreach (var r in rs)
            {
                var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var lp = inv.MultiplyPoint3x4(corner);
                    if (first) { box = new Bounds(lp, Vector3.zero); first = false; } else box.Encapsulate(lp);
                }
            }
            if (box.size.y <= 0f) return;
            float k = Mathf.Min(room.y / box.size.y, Mathf.Min(room.x / Mathf.Max(box.size.x, 0.01f), room.z / Mathf.Max(box.size.z, 0.01f)));
            float stretch = longer ? Mathf.Clamp(room.x / Mathf.Max(box.size.x * k, 0.01f), 1f, StretchMax) : 1f;
            model.localScale = new Vector3(k * stretch, k, k);
            var mid = box.center - model.localPosition;
            model.localPosition = -new Vector3(mid.x * k * stretch, (box.min.y - model.localPosition.y) * k, mid.z * k);
        }

        Vector3 FurnitureCenter(Furniture f)
        {
            var sum = Vector3.zero;
            foreach (var c in f.Cells) sum += Geo.World(c);
            return sum / f.Cells.Count;
        }

        /// Orientation d'un meuble : sa longueur le long de ses cases, sa face tournée vers le milieu de la pièce.
        float FurnitureTurn(Furniture f)
        {
            var center = FurnitureCenter(f);
            var zone = plan.Zone(f.Head);
            var mid = Vector3.zero; int n = 0;
            foreach (var c in plan.Cells()) if (plan.Zone(c) == zone && !plan.IsOpening(c)) { mid += Geo.World(c); n++; }
            var inward = n > 0 ? mid / n - center : Vector3.back;
            inward.y = 0;
            if (f.Cells.Count < 2)
            {
                if (inward.sqrMagnitude < 0.01f) return 180f;
                // Face (+z du modèle) vers le milieu, ramenée à un sixième de tour.
                float a = Mathf.Atan2(inward.x, inward.z) * Mathf.Rad2Deg;
                return Mathf.Round(a / 60f) * 60f;
            }
            var along = Geo.World(f.Cells[1]) - Geo.World(f.Cells[0]);
            float turn = Mathf.Atan2(-along.z, along.x) * Mathf.Rad2Deg;
            var front = Quaternion.Euler(0, turn, 0) * Vector3.forward;
            if (Vector3.Dot(front, inward) < 0) turn += 180f;
            return turn;
        }

        // --- Construction ---

        Transform ThiefNode(Pawn p)
        {
            var key = p.Outfit;
            string model = key != "" && state.Data.Regles.O("tenues").ContainsKey(key) ? state.Data.Regles.O("tenues").O(key).S("modele") : "";
            var root = new GameObject().transform;
            var a = model != "" ? Actor.Create(model, root) : null;
            if (a != null) Actors[p.Id] = a;
            else
            {
                // Pion simple, en attendant un modèle 3D : silhouette en capsule, à la couleur du joueur.
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Destroy(body.GetComponent<Collider>());
                body.transform.SetParent(root, false);
                body.transform.localScale = new Vector3(0.4f, 0.82f, 0.4f);
                body.transform.localPosition = Vector3.up * 0.83f;
                body.GetComponent<Renderer>().sharedMaterial = Mats.Make(Color.Lerp(new Color(0.35f, 0.31f, 0.28f), ColorOf(p), 0.35f), null, null, 0.3f);
            }
            return root;
        }

        Transform GuardNode(Pawn p)
        {
            var root = new GameObject().transform;
            var a = Actor.Create("garde", root);
            var lantern = Lantern();
            if (a == null) { lantern.SetParent(root, false); lantern.localPosition = new Vector3(0.28f, 0.85f, 0.12f); return root; }
            Actors[p.Id] = a;
            var hand = a.Bone("RightHand");
            if (hand != null)
            {
                lantern.SetParent(hand, false);
                var s = hand.lossyScale;
                lantern.localScale = new Vector3(1f / Mathf.Max(s.x, 0.0001f), 1f / Mathf.Max(s.y, 0.0001f), 1f / Mathf.Max(s.z, 0.0001f));
                lantern.position = hand.position + Vector3.down * 0.12f;
            }
            else { lantern.SetParent(root, false); lantern.localPosition = new Vector3(0.28f, 0.85f, 0.12f); }
            return root;
        }

        static Transform Lantern()
        {
            var t = new GameObject("lanterne").transform;
            var glass = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(glass.GetComponent<Collider>());
            glass.transform.SetParent(t, false);
            glass.transform.localScale = new Vector3(0.1f, 0.16f, 0.1f);
            glass.GetComponent<Renderer>().sharedMaterial = Mats.Emissive(new Color(1f, 0.85f, 0.54f), 4f);
            glass.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var light = new GameObject("lumiere").AddComponent<Light>();
            light.transform.SetParent(t, false);
            // La source est posée un peu au-dessus du verre : sans cela, la lanterne tenue bas brûlait le
            // carrelage clair à ses pieds en tache blanche.
            light.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.76f, 0.48f);
            light.intensity = 1.7f;
            light.range = 5f;
            light.shadows = LightShadows.None;
            light.gameObject.AddComponent<Flicker>();
            return t;
        }

        GameObject GuardGhost()
        {
            var root = new GameObject("silhouette");
            var prefab = Resources.Load<GameObject>("Models/garde");
            if (prefab == null) return root;
            var m = Instantiate(prefab, root.transform);
            var clip = Resources.LoadAll<AnimationClip>("Models/garde").FirstOrDefault(c => c.name == "attente");
            if (clip != null) clip.SampleAnimation(m, 0f);
            var anim = m.GetComponent<Animator>();
            if (anim != null) anim.enabled = false;
            var ghostly = Mats.Make(new Color(0.45f, 0.55f, 0.85f, 0.25f), null, null, 0.2f, 0f, "lit_transparent_emission");
            ghostly.EnableKeyword("_EMISSION");
            ghostly.SetColor("_EmissionColor", new Color(0.12f, 0.16f, 0.3f));
            foreach (var r in m.GetComponentsInChildren<Renderer>())
            {
                r.sharedMaterials = Enumerable.Repeat(ghostly, r.sharedMaterials.Length).ToArray();
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            return root;
        }

        Transform SleeperNode()
        {
            var root = new GameObject().transform;
            var prefab = Resources.Load<GameObject>("Models/dormeur");
            if (prefab != null)
            {
                var m = Instantiate(prefab, root);
                Mats.Adopt(m);
                Fit(m.transform, SleeperSize, true);
            }
            return root;
        }

        Light glow;

        /// Une lueur douce suit le voleur dont c'est le tour : on le lit d'un coup d'œil même sur la
        /// pelouse sombre ou dans une pièce sans lampe, sans éclairer la pièce entière.
        void LateUpdate()
        {
            if (glow == null)
            {
                var go = new GameObject("lueur_du_voleur");
                go.transform.SetParent(transform, false);
                glow = go.AddComponent<Light>();
                glow.type = LightType.Point; glow.range = 2.6f; glow.intensity = 0f;
                glow.color = new Color(1f, 0.86f, 0.62f); glow.shadows = LightShadows.None;
            }
            bool on = Current >= 0 && Nodes.TryGetValue(Current, out var node) && node.gameObject.activeInHierarchy && !hidden.Contains(Current);
            if (on) glow.transform.position = Nodes[Current].position + new Vector3(0f, 1.9f, -0.35f);
            glow.intensity = Mathf.MoveTowards(glow.intensity, on ? 1.6f : 0f, Time.unscaledDeltaTime * 4f);
        }

        void AddRing(Pawn p, Transform node)
        {
            var kit = new MeshKit();
            var outer = Geo.Disc(Vector2.zero, 0.36f, 28);
            var inner = Geo.Disc(Vector2.zero, 0.29f, 28);
            var mesh = new Mesh();
            var v = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i < outer.Length; i++) { v.Add(Geo.W(outer[i], 0.025f)); v.Add(Geo.W(inner[i], 0.025f)); }
            for (int i = 0; i < outer.Length; i++)
            {
                int a = i * 2, b = i * 2 + 1, c = (i * 2 + 2) % v.Count, d = (i * 2 + 3) % v.Count;
                t.AddRange(new[] { a, c, b, b, c, d, a, b, c, b, d, c });
            }
            mesh.SetVertices(v); mesh.SetTriangles(t, 0);
            mesh.SetColors(Enumerable.Repeat(Color.white, v.Count).ToList());
            mesh.RecalculateBounds();
            var go = Mats.Node("anneau", node, mesh, Mats.Overlay(Color.white, 2), false);
            rings[p.Id] = go.GetComponent<Renderer>();
        }
    }
}
