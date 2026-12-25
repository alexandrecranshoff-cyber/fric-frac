// Moteur de règles de Fric-Frac, portage fidèle de scripts/rules/*.gd (version Godot). Aucune dépendance
// à Unity : le même code est compilé par Tests/Rules pour comparer les parties aux témoins de Godot.
using System;
using System.Collections.Generic;
using System.Linq;

namespace FricFrac
{
    /// Une case de la grille : (colonne, ligne), comme Vector2i chez Godot.
    public readonly struct Cell : IEquatable<Cell>
    {
        public readonly int X, Y;
        public Cell(int x, int y) { X = x; Y = y; }
        public static readonly Cell None = new Cell(-1, -1);
        public bool Equals(Cell o) => X == o.X && Y == o.Y;
        public override bool Equals(object o) => o is Cell c && Equals(c);
        public override int GetHashCode() => X * 1000 + Y;
        public static bool operator ==(Cell a, Cell b) => a.Equals(b);
        public static bool operator !=(Cell a, Cell b) => !a.Equals(b);
        public static Cell operator +(Cell a, Cell b) => new Cell(a.X + b.X, a.Y + b.Y);
        public override string ToString() => $"[{X},{Y}]";
        public static Cell Of(object pair)
        {
            if (pair is Cell c) return c;
            var l = (List<object>)pair;
            return new Cell(Json.ToInt(l[0]), Json.ToInt(l[1]));
        }
    }

    /// Grille d'hexagones « pointe en haut », lignes impaires décalées d'une demi-case vers la droite.
    public static class Hex
    {
        public static readonly string[] Directions = { "nord_ouest", "nord_est", "est", "sud_est", "sud_ouest", "ouest" };
        public static readonly string[] Vertices = { "nord", "nord_est", "sud_est", "sud", "sud_ouest", "nord_ouest" };
        public static readonly Dictionary<string, string[]> EdgeVertices = new Dictionary<string, string[]>
        {
            { "nord_est", new[] { "nord", "nord_est" } }, { "est", new[] { "nord_est", "sud_est" } }, { "sud_est", new[] { "sud_est", "sud" } },
            { "sud_ouest", new[] { "sud", "sud_ouest" } }, { "ouest", new[] { "sud_ouest", "nord_ouest" } }, { "nord_ouest", new[] { "nord_ouest", "nord" } },
        };
        public const double Radius = 0.5773502691896258;

        static readonly Dictionary<string, Cell> Even = new Dictionary<string, Cell>
        {
            { "nord_ouest", new Cell(-1, -1) }, { "nord_est", new Cell(0, -1) }, { "est", new Cell(1, 0) },
            { "sud_est", new Cell(0, 1) }, { "sud_ouest", new Cell(-1, 1) }, { "ouest", new Cell(-1, 0) },
        };
        static readonly Dictionary<string, Cell> Odd = new Dictionary<string, Cell>
        {
            { "nord_ouest", new Cell(0, -1) }, { "nord_est", new Cell(1, -1) }, { "est", new Cell(1, 0) },
            { "sud_est", new Cell(1, 1) }, { "sud_ouest", new Cell(0, 1) }, { "ouest", new Cell(-1, 0) },
        };

        public static Cell Step(Cell c, string d) => c + ((c.Y % 2 != 0) ? Odd[d] : Even[d]);
        public static string Opposite(string d) => Directions[(Array.IndexOf(Directions, d) + 3) % 6];

        public static string DirectionTo(Cell from, Cell to)
        {
            foreach (var d in Directions) if (Step(from, d) == to) return d;
            return "";
        }

        public static Cell[] Neighbors(Cell c)
        {
            var r = new Cell[6];
            for (int i = 0; i < 6; i++) r[i] = Step(c, Directions[i]);
            return r;
        }

        public static int Distance(Cell a, Cell b)
        {
            int qa = a.X - (a.Y - (a.Y & 1)) / 2, ra = a.Y;
            int qb = b.X - (b.Y - (b.Y & 1)) / 2, rb = b.Y;
            int dq = Math.Abs(qa - qb), dr = Math.Abs(ra - rb), ds = Math.Abs((-qa - ra) - (-qb - rb));
            return Math.Max(Math.Max(dq, dr), ds);
        }

        /// Centre d'une case sur le plan : x vers l'est, y vers le sud, largeur d'une case = 1.
        public static (double x, double y) Center(Cell c) => (c.X + (c.Y % 2 != 0 ? 0.5 : 0.0), c.Y * 1.5 * Radius);

        public static (double x, double y) Corner(Cell c, string vertex)
        {
            double a = Math.PI / 180.0 * 60.0 * Array.IndexOf(Vertices, vertex);
            var ce = Center(c);
            return (ce.x + Math.Sin(a) * Radius, ce.y - Math.Cos(a) * Radius);
        }
    }

    /// Un lancer de dés, gardé pour l'affichage : libellé, faces, bonus, total.
    public sealed class Roll
    {
        public string Label; public List<int> Faces = new List<int>(); public int Bonus, Total;
    }

    /// Dés à graine : tout tirage du jeu passe par ici (portage de dice_roller.gd).
    public sealed class Dice
    {
        readonly GodotRng rng;
        readonly Queue<int> forced = new Queue<int>();
        public readonly List<Roll> History = new List<Roll>();

        public Dice(long seed) { rng = new GodotRng((ulong)seed); }
        public long Seed => (long)rng.Seed;
        public ulong State => rng.State;
        public void Restore(long seed, ulong state) { rng.SetSeed((ulong)seed); rng.State = state; forced.Clear(); }
        public void Force(params int[] values) { foreach (var v in values) forced.Enqueue(v); }

        public int D6() => forced.Count > 0 ? forced.Dequeue() : rng.RandiRange(1, 6);
        public int Pick(int count) => rng.RandiRange(0, count - 1);

        public void Shuffle<T>(IList<T> items)
        {
            for (int i = items.Count - 1; i > 0; i--)
            {
                int j = Pick(i + 1);
                var kept = items[i]; items[i] = items[j]; items[j] = kept;
            }
        }

        public Roll RollDice(int count, int bonus = 0, string label = "")
        {
            var r = new Roll { Label = label, Bonus = bonus, Total = bonus };
            for (int i = 0; i < count; i++) { int f = D6(); r.Faces.Add(f); r.Total += f; }
            History.Add(r);
            return r;
        }

        public Roll D66(string label = "")
        {
            int tens = D6(), units = D6();
            var r = new Roll { Label = label, Total = tens * 10 + units };
            r.Faces.Add(tens); r.Faces.Add(units);
            History.Add(r);
            return r;
        }
    }

    /// Valeurs chiffrées lues dans data/*.json (portage de game_data.gd).
    public sealed class GameData
    {
        public JObj Effraction, Combat, Butin, Equipement, Mobilier, Villa, Regles;

        /// Lecture d'un fichier de data/ par son nom ; Unity et les tests branchent chacun la leur.
        public static Func<string, string> Reader;

        public static GameData Load()
        {
            return new GameData
            {
                Effraction = Read("effraction.json"), Combat = Read("combat.json"), Butin = Read("butin.json"),
                Equipement = Read("equipement.json"), Mobilier = Read("mobilier.json"), Villa = Read("villa.json"),
                Regles = Read("regles_video.json"),
            };
        }

        public static JObj Read(string name) => Json.ParseObj(Reader(name));

        public int BreakInNoise(string kind, int turns)
        {
            var row = Effraction.O("portee_bruit").A(kind);
            return Json.ToInt(row[Math.Clamp(turns, 1, row.Count) - 1]);
        }

        public string CombatResult(string kind, int die)
        {
            var col = Combat.O("resultats").A(kind);
            return (string)col[Math.Clamp(die, 1, col.Count) - 1];
        }

        public JObj LootEntry(int roll) => Butin.O("table").O(roll.ToString());
        public int Cost(string action) => Regles.O("cout").I(action);
        public JObj Item(string key) => Equipement.O("objets").O(key);
        public bool HasItem(string key) => Equipement.O("objets").ContainsKey(key);

        public int EquipmentCost(IEnumerable<string> items) => items.Sum(i => Item(i).I("cout"));

        public bool ValidEquipment(List<string> items)
        {
            var seen = new HashSet<string>();
            foreach (var i in items) if (!HasItem(i) || !seen.Add(i)) return false;
            return EquipmentCost(items) <= Equipement.I("points");
        }
    }

    /// Le plan de la villa (portage de villa_plan.gd).
    public sealed class VillaPlan
    {
        public const string Outside = "dehors";
        const string OutsideChars = ".,~_/", EnclosureChars = "#=", RaisedChars = "~_", GroundChars = ".,";

        public readonly List<string> Rows = new List<string>();
        public readonly JObj Rooms;
        public readonly Dictionary<Cell, JObj> Openings = new Dictionary<Cell, JObj>();
        public readonly HashSet<Cell> Trees = new HashSet<Cell>();
        public readonly JObj Guards;
        readonly Dictionary<Cell, string[]> halfCache = new Dictionary<Cell, string[]>();
        List<Cell> cellList;

        public VillaPlan(JObj data)
        {
            foreach (var r in data.A("lignes")) Rows.Add((string)r);
            Rooms = data.O("pieces");
            Guards = data.O("gardes");
            foreach (JObj o in data.A("ouvertures")) Openings[Cell.Of(o["case"])] = o;
            foreach (var t in data.A("arbres")) Trees.Add(Cell.Of(t));
        }

        public (int w, int h) Size => (Rows[0].Length, Rows.Count);

        public char Char(Cell c)
        {
            if (c.Y < 0 || c.Y >= Rows.Count) return ' ';
            var row = Rows[c.Y];
            if (c.X < 0 || c.X >= row.Length) return ' ';
            return row[c.X];
        }

        public List<Cell> Cells()
        {
            if (cellList != null) return cellList;
            cellList = new List<Cell>();
            for (int y = 0; y < Rows.Count; y++)
                for (int x = 0; x < Rows[y].Length; x++)
                    if (Rows[y][x] != ' ') cellList.Add(new Cell(x, y));
            return cellList;
        }

        public string Zone(Cell c)
        {
            char ch = Char(c);
            if (OutsideChars.IndexOf(ch) >= 0) return Outside;
            var s = ch.ToString();
            return Rooms.ContainsKey(s) ? s : "";
        }

        public bool IsRoom(Cell c) => Rooms.ContainsKey(Char(c).ToString());
        public bool IsOpening(Cell c) => Openings.ContainsKey(c);
        public bool IsEnclosure(Cell c) => EnclosureChars.IndexOf(Char(c)) >= 0 && Char(c) != ' ';
        public bool IsWall(Cell c) => Char(c) == '#';
        public bool IsGate(Cell c) => Char(c) == '=';
        public string OpeningType(Cell c) => Openings.TryGetValue(c, out var o) ? (string)o["type"] : "";
        public string HalfZone(Cell c, int side) => Halves(c)[side];

        public bool NearTree(Cell c)
        {
            foreach (var n in Hex.Neighbors(c)) if (Trees.Contains(n)) return true;
            return false;
        }

        public bool IsBalustrade(Cell a, Cell b)
        {
            char ca = Char(a), cb = Char(b);
            return (RaisedChars.IndexOf(ca) >= 0 && GroundChars.IndexOf(cb) >= 0) || (RaisedChars.IndexOf(cb) >= 0 && GroundChars.IndexOf(ca) >= 0);
        }

        public string SideZone(Cell c, string direction) => !IsOpening(c) ? Zone(c) : Halves(c)[HalfIndex(c, direction)];
        public int OpeningSide(Cell c, string direction) => HalfIndex(c, direction);

        public bool Passable(Cell a, Cell b)
        {
            foreach (var d in Hex.Directions)
                if (Hex.Step(a, d) == b)
                {
                    var side = SideZone(a, d);
                    return side != "" && side == SideZone(b, Hex.Opposite(d));
                }
            return false;
        }

        /// Côtés de case qui portent un mur, chacun une fois : (case, direction de la voisine).
        public List<(Cell cell, string dir)> WallEdges()
        {
            var r = new List<(Cell, string)>();
            foreach (var c in Cells())
            {
                if (IsEnclosure(c)) continue;
                foreach (var d in new[] { "nord_est", "est", "sud_est" })
                {
                    var n = Hex.Step(c, d);
                    if (Char(n) == ' ' || IsEnclosure(n) || Passable(c, n)) continue;
                    r.Add((c, d));
                }
            }
            return r;
        }

        int HalfIndex(Cell c, string direction)
        {
            var wall = Openings[c].A("mur");
            int a = Array.IndexOf(Hex.Vertices, (string)wall[0]), b = Array.IndexOf(Hex.Vertices, (string)wall[1]);
            int first = Math.Min(a, b), second = Math.Max(a, b);
            int start = Array.IndexOf(Hex.Vertices, Hex.EdgeVertices[direction][0]);
            return start >= first && start < second ? 0 : 1;
        }

        string[] Halves(Cell c)
        {
            if (halfCache.TryGetValue(c, out var h)) return h;
            var linked = Openings[c].A("relie").Select(x => (string)x).ToList();
            var halves = new[] { "", "" };
            foreach (var d in Hex.Directions)
            {
                var n = Hex.Step(c, d);
                if (!IsOpening(n) && linked.Contains(Zone(n))) halves[HalfIndex(c, d)] = Zone(n);
            }
            for (int i = 0; i < 2; i++)
                if (halves[i] == "") halves[i] = halves[1 - i] == linked[0] ? linked[1] : linked[0];
            halfCache[c] = halves;
            return halves;
        }
    }

    public enum Kind { Thief, Guard, Sleeper }
    public enum Status { Outside, Active, Ko, Dead, Arrested, Escaped }

    /// Un pion : voleur, garde ou dormeur (portage de pawn.gd).
    public sealed class Pawn
    {
        public int Id; public Kind Kind; public string Name = ""; public Status Status = Status.Active;
        public Cell Pos = Cell.None; public int Side = -1;
        // Voleur
        public int Player; public int Ap; public List<string> Equipment = new List<string>(); public List<string> Loot = new List<string>();
        public string Outfit = "";
        public int Moved; public bool HasAttacked; public int StunnedTurns; public bool SkipsTurn;
        public string WorkTarget = ""; public int WorkPoints; public bool Crossed; public bool Seen;
        public bool HasKnockedOut, HasKilled; public List<int> SecretPassages = new List<int>();
        // Assommé
        public int KoBy = -1, KoTurns; public bool Found;
        // Garde
        public JObj Directions = new JObj(); public string Heading = ""; public bool Alerted;
        public Cell Target = Cell.None; public int ChaseId = -1; public bool MovedLastPhase;
        // Dormeur
        public int FurnitureId = -1; public bool Awake;

        public bool IsThief => Kind == Kind.Thief;
        public bool IsGuard => Kind == Kind.Guard;
        public bool IsSleeper => Kind == Kind.Sleeper;
        public bool OnBoard => Status == Status.Active || Status == Status.Ko || Status == Status.Dead;
        public bool InPlay => Status == Status.Outside || Status == Status.Active || Status == Status.Ko;
        public bool HasItem(string item) => Equipment.Contains(item);
    }

    /// Un pion mobilier (portage de furniture.gd).
    public sealed class Furniture
    {
        public int Id; public string Type = ""; public List<Cell> Cells = new List<Cell>();
        public bool Revealed; public int DiscoveredBy = -1; public bool Forced; public bool Emptied;
        public Cell Head => Cells[0];
        public bool Touches(Cell c) { foreach (var x in Cells) if (Hex.Distance(x, c) == 1) return true; return false; }
    }

    /// Un événement des règles, que la vue rejoue : un type et ses champs (ordre gardé).
    public sealed class Ev : Dictionary<string, object>
    {
        public string Type => (string)this["type"];
        public Ev(string type) { this["type"] = type; }
        public int Int(string k) => Convert.ToInt32(this[k]);
        public Cell CellAt(string k) => (Cell)this[k];
        public string Str(string k) => (string)this[k];
        public Roll RollAt(string k) => (Roll)this[k];
        public bool Has(string k) => ContainsKey(k);
    }

    /// Une cible de serrure : la case où se tient le voleur, ou un meuble.
    public readonly struct Target
    {
        public readonly Cell Cell; public readonly int Furniture;
        Target(Cell c, int f) { Cell = c; Furniture = f; }
        public static Target AtCell(Cell c) => new Target(c, -1);
        public static Target OfFurniture(int id) => new Target(Cell.None, id);
        public bool IsFurniture => Furniture >= 0;
        public string Key => IsFurniture ? $"meuble:{Furniture}" : $"case:{Cell.X},{Cell.Y}";
    }

    /// État complet d'une partie (portage de game_state.gd).
    public sealed class GameState
    {
        public readonly VillaPlan Plan; public readonly GameData Data; public readonly Dice Dice;
        public List<Pawn> Pawns = new List<Pawn>();
        public readonly List<Furniture> Furniture = new List<Furniture>();
        public readonly Dictionary<Cell, Furniture> FurnitureAt = new Dictionary<Cell, Furniture>();
        public int TableRound = 1; public readonly List<int> Order = new List<int>(); public int TurnIndex;
        public int RoundPlayers = 1, TurnsDone, GuardStepsDone;
        public bool RondeStarted, Alarm, Over; public int MaxRounds;
        /// Grille d'entrée forcée : elle reste ouverte pour toute la bande (choix d'Alexandre du
        /// 25 décembre 2026 ; config « grille » = « livret » pour que chaque voleur la force lui-même).
        public bool GateOpen;
        public bool GateStaysOpen => !(Config != null && Config.ContainsKey("grille") && Config.S("grille") == "livret");
        public JObj Config = new JObj(); public readonly List<Command> Commands = new List<Command>();
        int nextId = 1;

        public GameState(GameData data, Dice dice) { Data = data; Dice = dice; Plan = new VillaPlan(data.Villa); }

        public Pawn AddPawn(Kind kind, string name, Cell pos)
        {
            var p = new Pawn { Id = nextId++, Kind = kind, Name = name, Pos = pos };
            Pawns.Add(p);
            return p;
        }

        public Furniture AddFurniture(string type, List<Cell> cells)
        {
            var f = new Furniture { Id = Furniture.Count + 1, Type = type };
            foreach (var c in cells) { f.Cells.Add(c); FurnitureAt[c] = f; }
            Furniture.Add(f);
            return f;
        }

        public Pawn GetPawn(int id) { foreach (var p in Pawns) if (p.Id == id) return p; return null; }
        public Furniture GetFurniture(int id) { foreach (var f in Furniture) if (f.Id == id) return f; return null; }
        public List<Pawn> Thieves() => Pawns.Where(p => p.Kind == Kind.Thief).ToList();
        public List<Pawn> Guards() => Pawns.Where(p => p.Kind == Kind.Guard).ToList();
        public List<Pawn> Sleepers() => Pawns.Where(p => p.Kind == Kind.Sleeper).ToList();

        public Pawn CurrentThief => Over || Order.Count == 0 ? null : GetPawn(Order[TurnIndex]);

        public Pawn PawnAt(Cell c)
        {
            foreach (var p in Pawns)
                if (p.Pos == c && !p.IsSleeper && (p.Status == Status.Active || p.Status == Status.Ko)) return p;
            return null;
        }

        public List<string> ZonesOf(Pawn p)
        {
            var r = new List<string>();
            if (!p.OnBoard) return r;
            if (Plan.IsOpening(p.Pos))
            {
                if (p.IsThief && p.Side >= 0) { r.Add(Plan.HalfZone(p.Pos, p.Side)); return r; }
                r.Add(Plan.HalfZone(p.Pos, 0)); r.Add(Plan.HalfZone(p.Pos, 1));
                return r;
            }
            var z = Plan.Zone(p.Pos);
            if (z != "") r.Add(z);
            return r;
        }

        public bool SameRoom(Pawn a, Pawn b)
        {
            var zb = ZonesOf(b);
            foreach (var z in ZonesOf(a)) if (zb.Contains(z)) return true;
            return false;
        }

        public bool Touches(Cell cell, int side, Cell other)
        {
            var d = Hex.DirectionTo(cell, other);
            if (d == "" || !Plan.Passable(cell, other)) return false;
            return !Plan.IsOpening(cell) || Plan.OpeningSide(cell, d) == side;
        }

        public bool TouchesFurniture(Pawn thief, Furniture f)
        {
            foreach (var c in f.Cells) if (Touches(thief.Pos, thief.Side, c)) return true;
            return false;
        }

        public bool IsInside(Pawn thief)
        {
            foreach (var z in ZonesOf(thief)) if (z != VillaPlan.Outside) return true;
            return false;
        }

        public bool HasLoot(string type) => Data.Butin.O("tirages_par_meuble").ContainsKey(type);
    }
}
