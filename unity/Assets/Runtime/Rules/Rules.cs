// Règles de Fric-Frac : mise en place, déplacement, effraction, bruit, combat, gardes, tours.
// Portage ligne à ligne des scripts GDScript ; les commentaires citent le livret comme l'original.
using System;
using System.Collections.Generic;
using System.Linq;

namespace FricFrac
{
    /// Un geste du joueur (portage des commandes de game_actions.gd).
    public sealed class Command
    {
        public string Type = "";
        public Cell Cell = Cell.None;
        public List<Cell> Path;
        public Target Target;
        public int Points;
        public int Pawn = -1;
        public string Mode = "";

        public static Command EndTurn() => new Command { Type = "end_turn" };
        public static Command Climb(Cell c) => new Command { Type = "climb", Cell = c };
        public static Command Jump(Cell c) => new Command { Type = "jump", Cell = c };
        public static Command Gate(Cell c) => new Command { Type = "gate", Cell = c };
        public static Command Move(List<Cell> path) => new Command { Type = "move", Path = path };
        public static Command Work(Target t, int points) => new Command { Type = "work", Target = t, Points = points };
        public static Command Open(Target t) => new Command { Type = "open", Target = t };
        public static Command Attack(int pawn, string mode) => new Command { Type = "attack", Pawn = pawn, Mode = mode };
        public static Command Leave() => new Command { Type = "leave" };

        public JObj ToJson()
        {
            var o = new JObj { ["type"] = Type };
            switch (Type)
            {
                case "climb": case "jump": case "gate": o["cell"] = Pair(Cell); break;
                case "move": o["path"] = Path.Select(c => (object)Pair(c)).ToList(); break;
                case "work": o["target"] = TargetJson(); o["points"] = (double)Points; break;
                case "open": o["target"] = TargetJson(); break;
                case "attack": o["target"] = (double)Pawn; o["mode"] = Mode; break;
            }
            return o;
        }

        JObj TargetJson() => Target.IsFurniture ? new JObj { ["furniture"] = (double)Target.Furniture } : new JObj { ["cell"] = Pair(Target.Cell) };
        static List<object> Pair(Cell c) => new List<object> { (double)c.X, (double)c.Y };

        public static Command FromJson(JObj o)
        {
            var c = new Command { Type = o.S("type") };
            if (o.ContainsKey("cell")) c.Cell = Cell.Of(o["cell"]);
            if (o.ContainsKey("path")) c.Path = o.A("path").Select(Cell.Of).ToList();
            if (o.ContainsKey("points")) c.Points = o.I("points");
            if (o.ContainsKey("mode")) c.Mode = o.S("mode");
            if (o.ContainsKey("target"))
            {
                if (o["target"] is JObj t) c.Target = t.ContainsKey("furniture") ? Target.OfFurniture(t.I("furniture")) : Target.AtCell(Cell.Of(t["cell"]));
                else c.Pawn = Json.ToInt(o["target"]);
            }
            return c;
        }
    }

    public static class GameSetup
    {
        const int PlacementTries = 200;

        /// Crée une partie. Renvoie null si un équipement dépasse les trois points du livret.
        public static GameState NewGame(GameData data, long seed, JObj config)
        {
            var thieves = config.ContainsKey("voleurs") ? config.A("voleurs").Cast<JObj>().ToList() : new List<JObj>();
            foreach (var t in thieves) if (!data.ValidEquipment(Equip(t))) return null;
            var state = new GameState(data, new Dice(seed)) { Config = config, MaxRounds = config.ContainsKey("tours") ? config.I("tours") : 0 };
            foreach (var key in state.Plan.Guards.Keys)
            {
                var g = state.Plan.Guards.O(key);
                var guard = state.AddPawn(Kind.Guard, key, Cell.Of(g["case"]));
                guard.Directions = g.O("directions");
            }
            if (config.ContainsKey("meubles"))
                foreach (JObj m in config.A("meubles")) state.AddFurniture(m.S("type"), m.A("cases").Select(Cell.Of).ToList());
            else PlaceFurniture(state);
            foreach (var f in state.Furniture)
                if (data.Mobilier.O("types").O(f.Type).Get("dormeur", false) is bool b && b)
                    state.AddPawn(Kind.Sleeper, "dormeur", f.Head).FurnitureId = f.Id;
            foreach (var t in thieves)
            {
                var thief = state.AddPawn(Kind.Thief, t.ContainsKey("nom") ? t.S("nom") : "voleur", Cell.None);
                thief.Status = Status.Outside;
                thief.Player = t.ContainsKey("joueur") ? t.I("joueur") : 0;
                thief.Equipment = Equip(t);
                thief.Outfit = t.ContainsKey("tenue") ? t.S("tenue") : "";
                state.Order.Add(thief.Id);
            }
            return state;
        }

        static List<string> Equip(JObj t) => t.ContainsKey("equipement") ? t.A("equipement").Select(x => (string)x).ToList() : new List<string>();

        public static JObj SoloConfig(GameData data)
        {
            var thieves = new List<object>();
            foreach (var key in data.Regles.O("solo").A("bande")) thieves.Add(OutfitThief(data, (string)key, 0));
            return new JObj { ["voleurs"] = thieves, ["tours"] = (double)data.Regles.O("solo").I("tours") };
        }

        public static JObj HotSeatConfig(GameData data, List<string> outfits)
        {
            var thieves = new List<object>();
            for (int i = 0; i < outfits.Count; i++)
            {
                var thief = OutfitThief(data, outfits[i], i + 1);
                int same = outfits.Take(i).Count(o => o == outfits[i]);
                if (same > 0) thief["nom"] = thief.S("nom") + " " + (same + 1);
                thieves.Add(thief);
            }
            return new JObj { ["voleurs"] = thieves, ["tours"] = 0.0 };
        }

        public static JObj OutfitThief(GameData data, string key, int player)
        {
            var outfit = data.Regles.O("tenues").O(key);
            return new JObj { ["nom"] = outfit.S("nom"), ["joueur"] = (double)player, ["tenue"] = key, ["equipement"] = new List<object>(outfit.A("equipement")) };
        }

        static void PlaceFurniture(GameState state)
        {
            var types = state.Data.Mobilier.O("types");
            var pieces = new List<string>();
            foreach (var type in types.Keys) for (int i = 0; i < types.O(type).I("nombre"); i++) pieces.Add(type);
            var posts = new HashSet<Cell>(state.Guards().Select(g => g.Pos));
            var candidates = state.Plan.Cells().Where(c => state.Plan.IsRoom(c) && !posts.Contains(c)).ToList();
            for (int attempt = 0; attempt < PlacementTries; attempt++)
            {
                state.Furniture.Clear(); state.FurnitureAt.Clear();
                state.Dice.Shuffle(candidates);
                if (PlaceAll(state, pieces, candidates) && AllReachable(state)) return;
            }
            throw new InvalidOperationException("Impossible de placer les meubles");
        }

        static bool PlaceAll(GameState state, List<string> pieces, List<Cell> candidates)
        {
            var types = state.Data.Mobilier.O("types");
            var roomCells = new HashSet<Cell>(candidates);
            var ordered = pieces.Where(t => types.O(t).I("cases") == 2).Concat(pieces.Where(t => types.O(t).I("cases") != 2)).ToList();
            foreach (var type in ordered)
            {
                bool placed = false;
                foreach (var c in candidates)
                {
                    if (!IsFreeSpot(state, c)) continue;
                    var cells = new List<Cell> { c };
                    if (types.O(type).I("cases") == 2)
                    {
                        var second = SecondCell(state, c, roomCells);
                        if (second == Cell.None) continue;
                        cells.Add(second);
                    }
                    state.AddFurniture(type, cells);
                    placed = true;
                    break;
                }
                if (!placed) return false;
            }
            return true;
        }

        static bool IsFreeSpot(GameState state, Cell c)
        {
            if (state.FurnitureAt.ContainsKey(c)) return false;
            foreach (var n in Hex.Neighbors(c)) if (state.FurnitureAt.ContainsKey(n)) return false;
            return true;
        }

        static Cell SecondCell(GameState state, Cell c, HashSet<Cell> roomCells)
        {
            var dirs = Hex.Directions.ToList();
            state.Dice.Shuffle(dirs);
            foreach (var d in dirs)
            {
                var n = Hex.Step(c, d);
                if (roomCells.Contains(n) && state.Plan.Char(n) == state.Plan.Char(c) && IsFreeSpot(state, n)) return n;
            }
            return Cell.None;
        }

        static bool AllReachable(GameState state)
        {
            var start = state.Guards()[0].Pos;
            var seen = new HashSet<Cell> { start };
            var queue = new Queue<Cell>(); queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                foreach (var n in Hex.Neighbors(c))
                {
                    if (seen.Contains(n) || state.FurnitureAt.ContainsKey(n) || !state.Plan.Passable(c, n)) continue;
                    seen.Add(n); queue.Enqueue(n);
                }
            }
            foreach (var c in state.Plan.Cells())
                if (!state.Plan.IsEnclosure(c) && !state.FurnitureAt.ContainsKey(c) && !seen.Contains(c)) return false;
            foreach (var c in state.Plan.Openings.Keys)
            {
                var free = new bool[2];
                foreach (var d in Hex.Directions)
                {
                    var n = Hex.Step(c, d);
                    if (state.Plan.Passable(c, n) && !state.FurnitureAt.ContainsKey(n)) free[state.Plan.OpeningSide(c, d)] = true;
                }
                if (!(free[0] && free[1])) return false;
            }
            return true;
        }
    }

    public static class Movement
    {
        public static int StepCost(GameState state, Cell from, int side, Cell to)
        {
            var plan = state.Plan;
            var d = Hex.DirectionTo(from, to);
            if (d == "" || state.FurnitureAt.ContainsKey(to) || state.PawnAt(to) != null) return -1;
            int cost = state.Data.Cost("case");
            if (plan.IsGate(from)) return side == 1 && plan.Zone(to) == VillaPlan.Outside ? cost : -1;
            if (plan.IsGate(to)) return plan.Zone(from) == VillaPlan.Outside ? cost : -1;
            if (plan.IsEnclosure(from) || plan.IsEnclosure(to)) return -1;
            if (plan.IsOpening(from) && plan.OpeningSide(from, d) != side) return -1;
            if (!plan.Passable(from, to)) return -1;
            if (plan.IsBalustrade(from, to)) return state.Data.Cost("balustrade");
            if (plan.OpeningType(to) == "fenetre" && !plan.NearTree(to) && plan.SideZone(to, Hex.Opposite(d)) == VillaPlan.Outside)
                return state.Data.Cost("fenetre_sans_arbre");
            return cost;
        }

        public static int SideAfter(GameState state, Cell from, Cell to)
        {
            if (state.Plan.IsGate(to)) return 1;
            if (state.Plan.IsOpening(to)) return state.Plan.OpeningSide(to, Hex.Opposite(Hex.DirectionTo(from, to)));
            return -1;
        }

        public static List<Ev> Move(GameState state, Pawn thief, List<Cell> path)
        {
            var events = new List<Ev>();
            if (thief.Status != Status.Active || state.Plan.IsWall(thief.Pos)) return events;
            var steps = new List<Cell>();
            var from = thief.Pos; int fromSide = thief.Side;
            foreach (var cell in path)
            {
                int cost = StepCost(state, thief.Pos, thief.Side, cell);
                if (cost < 0 || cost > thief.Ap) break;
                bool jumps = LeavesByWindow(state, thief, cell);
                var previous = thief.Pos;
                thief.Side = SideAfter(state, previous, cell);
                thief.Pos = cell;
                thief.Ap -= cost;
                thief.Moved += 1;
                thief.Crossed = false;
                DropWork(thief);
                steps.Add(cell);
                bool found = LookAround(state, thief, events);
                Guards.UpdateSight(state, events);
                if (jumps && !Land(state, thief, events)) break;
                if (found) break;
            }
            if (steps.Count == 0) return new List<Ev>();
            var mv = new Ev("move") { ["id"] = thief.Id, ["from"] = from, ["path"] = steps, ["from_side"] = fromSide, ["side"] = thief.Side };
            events.Insert(0, mv);
            Footsteps(state, thief, events);
            return events;
        }

        public static List<Ev> Climb(GameState state, Pawn thief, Cell wall)
        {
            var none = new List<Ev>();
            if (!state.Plan.IsWall(wall) || state.PawnAt(wall) != null || thief.Ap <= 0) return none;
            var from = thief.Pos;
            if (thief.Status == Status.Outside)
            {
                if (LandingCells(state, wall).Count == 0) return none;
                thief.Status = Status.Active;
            }
            else if (thief.Status != Status.Active || state.Plan.IsOpening(thief.Pos) || state.Plan.Zone(thief.Pos) != VillaPlan.Outside || Hex.DirectionTo(thief.Pos, wall) == "")
                return none;
            thief.Pos = wall; thief.Side = -1; thief.Ap = 0;
            DropWork(thief);
            var events = new List<Ev> { new Ev("climb") { ["id"] = thief.Id, ["from"] = from, ["to"] = wall } };
            LeaveFurniture(state, thief, events);
            Guards.UpdateSight(state, events);
            return events;
        }

        public static List<Cell> LandingCells(GameState state, Cell wall)
        {
            var r = new List<Cell>();
            foreach (var n in Hex.Neighbors(wall))
                if (state.Plan.Zone(n) == VillaPlan.Outside && !state.Plan.IsOpening(n) && state.PawnAt(n) == null) r.Add(n);
            return r;
        }

        public static List<Ev> Jump(GameState state, Pawn thief, Cell dest)
        {
            int cost = state.Data.Cost("saut");
            if (thief.Status != Status.Active || !state.Plan.IsWall(thief.Pos) || thief.Ap < cost) return new List<Ev>();
            if (!LandingCells(state, thief.Pos).Contains(dest)) return new List<Ev>();
            var from = thief.Pos;
            thief.Pos = dest; thief.Ap -= cost; thief.Moved += 1;
            var events = new List<Ev> { new Ev("jump") { ["id"] = thief.Id, ["from"] = from, ["to"] = dest } };
            Land(state, thief, events);
            Footsteps(state, thief, events);
            Guards.UpdateSight(state, events);
            return events;
        }

        public static List<Ev> ApproachGate(GameState state, Pawn thief, Cell gate)
        {
            int cost = state.Data.Cost("grille");
            if (thief.Status != Status.Outside || !state.Plan.IsGate(gate) || state.PawnAt(gate) != null || thief.Ap < cost) return new List<Ev>();
            thief.Status = Status.Active; thief.Pos = gate; thief.Side = 0; thief.Ap -= cost;
            // Grille déjà forcée : le voleur passe sans la forcer à nouveau.
            bool open = state.GateOpen && state.GateStaysOpen;
            if (open) { thief.Side = 1; thief.Crossed = true; }
            return new List<Ev> { new Ev("gate") { ["id"] = thief.Id, ["to"] = gate, ["open"] = open, ["side"] = thief.Side } };
        }

        public static string ExitWay(GameState state, Pawn thief)
        {
            if (thief.Status != Status.Active) return "";
            if (state.Plan.IsWall(thief.Pos)) return "mur";
            if (state.Plan.IsGate(thief.Pos) && (thief.Side == 0 || state.GateOpen && state.GateStaysOpen)) return "grille";
            foreach (var id in thief.SecretPassages)
                if (state.TouchesFurniture(thief, state.GetFurniture(id))) return "passage";
            return "";
        }

        public static List<Ev> Leave(GameState state, Pawn thief)
        {
            var way = ExitWay(state, thief);
            int cost = state.Data.Cost("sortie");
            if (way == "" || thief.Ap < cost) return new List<Ev>();
            var from = thief.Pos;
            thief.Ap = 0; thief.Status = Status.Escaped; thief.Pos = Cell.None; thief.Side = -1;
            DropWork(thief);
            var events = new List<Ev> { new Ev("leave") { ["id"] = thief.Id, ["from"] = from, ["way"] = way } };
            LeaveFurniture(state, thief, events);
            return events;
        }

        public static void AbandonFurniture(GameState state, Pawn thief, List<Ev> events) => LeaveFurniture(state, thief, events);

        static bool LookAround(GameState state, Pawn thief, List<Ev> events)
        {
            bool found = false;
            foreach (var f in state.Furniture)
            {
                if (f.Revealed || !state.TouchesFurniture(thief, f)) continue;
                f.Revealed = true; f.DiscoveredBy = thief.Id; found = true;
                events.Add(new Ev("reveal") { ["id"] = thief.Id, ["furniture"] = f.Id, ["kind"] = f.Type });
            }
            LeaveFurniture(state, thief, events);
            return found;
        }

        static void LeaveFurniture(GameState state, Pawn thief, List<Ev> events)
        {
            foreach (var f in state.Furniture)
            {
                if (f.DiscoveredBy != thief.Id || f.Emptied) continue;
                if (thief.OnBoard && state.TouchesFurniture(thief, f)) continue;
                f.Emptied = true;
                events.Add(new Ev("emptied") { ["furniture"] = f.Id });
            }
        }

        static bool LeavesByWindow(GameState state, Pawn thief, Cell to)
        {
            var plan = state.Plan;
            return thief.Crossed && plan.OpeningType(thief.Pos) == "fenetre" && !plan.NearTree(thief.Pos)
                && plan.HalfZone(thief.Pos, thief.Side) == VillaPlan.Outside && plan.Zone(to) == VillaPlan.Outside;
        }

        static bool Land(GameState state, Pawn thief, List<Ev> events)
        {
            var roll = state.Dice.RollDice(1, 0, "saut");
            var result = state.Data.CombatResult("saut", roll.Total);
            // Talent (option hors livret) : la Chatte retombe toujours sur ses pattes.
            bool talent = result != "ok" && Talents.Has(state, thief, "chatte");
            if (talent) result = "ok";
            events.Add(new Ev("landing") { ["id"] = thief.Id, ["roll"] = roll, ["result"] = result, ["talent"] = talent });
            if (result == "ok") return true;
            thief.StunnedTurns = state.Data.Combat.I("tours_ko");
            thief.Ap = 0;
            return false;
        }

        public static bool IsSilent(GameState state, Pawn thief) =>
            thief.Equipment.Any(i => state.Data.Item(i).Get("deplacement_silencieux", false) is bool b && b);

        static void Footsteps(GameState state, Pawn thief, List<Ev> events)
        {
            if (IsSilent(state, thief)) return;
            NoiseRules.Emit(state, thief.Pos, thief.Moved, "pas", events);
        }

        public static void DropWork(Pawn thief) { thief.WorkTarget = ""; thief.WorkPoints = 0; }
    }

    public static class BreakIn
    {
        public static string KindOf(GameState state, Pawn thief, Target target)
        {
            if (thief.Status != Status.Active) return "";
            if (target.IsFurniture)
            {
                var f = state.GetFurniture(target.Furniture);
                if (f == null || !f.Revealed || f.Emptied || !state.HasLoot(f.Type) || !state.TouchesFurniture(thief, f)) return "";
                return f.Type;
            }
            if (target.Cell != thief.Pos) return "";
            if (state.Plan.IsGate(thief.Pos)) return state.GateOpen && state.GateStaysOpen ? "" : "grille";
            return state.Plan.OpeningType(thief.Pos);
        }

        public static int ColumnFor(GameState state, Pawn thief, int points)
        {
            int bonus = 0;
            foreach (var item in thief.Equipment) bonus = Math.Max(bonus, state.Data.Item(item).ContainsKey("tours_gagnes") ? state.Data.Item(item).I("tours_gagnes") : 0);
            return Math.Min(points + bonus, state.Data.Effraction.I("tours_max"));
        }

        public static int Column(GameState state, Pawn thief) => ColumnFor(state, thief, thief.WorkPoints);

        public static int NoisePreview(GameState state, Pawn thief, Target target, int extra = 0)
        {
            var kind = KindOf(state, thief, target);
            if (kind == "") return -1;
            int points = (thief.WorkTarget == target.Key ? thief.WorkPoints : 0) + extra;
            return Talents.Noise(state, thief, state.Data.BreakInNoise(kind, ColumnFor(state, thief, Math.Max(points, 1))));
        }

        public static List<Ev> Work(GameState state, Pawn thief, Target target, int points)
        {
            if (KindOf(state, thief, target) == "" || points < 1 || points > thief.Ap) return new List<Ev>();
            if (thief.WorkTarget != target.Key) { thief.WorkTarget = target.Key; thief.WorkPoints = 0; }
            thief.Ap -= points;
            thief.WorkPoints += points;
            return new List<Ev> { new Ev("work") { ["id"] = thief.Id, ["target"] = target, ["points"] = points, ["total"] = thief.WorkPoints, ["column"] = Column(state, thief) } };
        }

        public static List<Ev> Open(GameState state, Pawn thief, Target target)
        {
            var kind = KindOf(state, thief, target);
            if (kind == "" || thief.WorkTarget != target.Key || thief.WorkPoints < 1) return new List<Ev>();
            int col = Column(state, thief);
            int noise = Talents.Noise(state, thief, state.Data.BreakInNoise(kind, col));
            thief.WorkTarget = ""; thief.WorkPoints = 0;
            var events = new List<Ev> { new Ev("break_in") { ["id"] = thief.Id, ["kind"] = kind, ["target"] = target, ["column"] = col, ["noise"] = noise } };
            if (target.IsFurniture)
            {
                var f = state.GetFurniture(target.Furniture);
                NoiseRules.Emit(state, f.Head, noise, "effraction", events);
                f.Forced = true;
                Search(state, thief, f, events);
                f.Emptied = true;
            }
            else
            {
                NoiseRules.Emit(state, thief.Pos, noise, "effraction", events);
                if (kind == "grille") state.GateOpen = true;
                thief.Side = 1 - thief.Side;
                thief.Crossed = true;
                events[0]["side"] = thief.Side;
            }
            Guards.UpdateSight(state, events);
            return events;
        }

        static void Search(GameState state, Pawn thief, Furniture f, List<Ev> events)
        {
            int draws = state.Data.Butin.O("tirages_par_meuble").I(f.Type);
            for (int i = 0; i < draws; i++)
            {
                var roll = state.Dice.D66("butin");
                var entry = state.Data.LootEntry(roll.Total);
                var effect = entry.S("effet");
                events.Add(new Ev("loot") { ["id"] = thief.Id, ["furniture"] = f.Id, ["roll"] = roll, ["effect"] = effect, ["entry"] = entry });
                switch (effect)
                {
                    case "butin": thief.Loot.Add(entry.S("objet")); break;
                    case "bruit": NoiseRules.Emit(state, f.Head, entry.I("portee"), "butin", events); break;
                    case "alarme":
                        var reach = state.Dice.RollDice(entry.I("des"), 0, "signal d'alarme");
                        events.Add(new Ev("alarm_bell") { ["roll"] = reach });
                        NoiseRules.Emit(state, f.Head, reach.Total, "signal d'alarme", events);
                        break;
                    case "gaz": thief.StunnedTurns = Math.Max(thief.StunnedTurns, entry.I("tours")); thief.Ap = 0; break;
                    case "gardes": Guards.Advance(state, entry.I("cases"), events); break;
                    case "passage_secret": thief.SecretPassages.Add(f.Id); break;
                }
            }
        }
    }

    public static class NoiseRules
    {
        public static bool Emit(GameState state, Cell cell, int radius, string cause, List<Ev> events)
        {
            if (radius <= 0) return false;
            var heard = new List<int>();
            foreach (var g in state.Guards())
                if (g.Status == Status.Active && Hex.Distance(g.Pos, cell) <= radius) heard.Add(g.Id);
            foreach (var s in state.Sleepers())
            {
                if (s.Status != Status.Active || !state.GetFurniture(s.FurnitureId).Revealed) continue;
                if (Hex.Distance(s.Pos, cell) <= radius) { heard.Add(s.Id); s.Awake = true; }
            }
            events.Add(new Ev("noise") { ["cell"] = cell, ["radius"] = radius, ["cause"] = cause, ["heard_by"] = heard });
            if (heard.Count == 0) return false;
            Alarm(state, cell, events);
            return true;
        }

        public static void Alarm(GameState state, Cell cell, List<Ev> events)
        {
            state.Alarm = true;
            foreach (var g in state.Guards())
            {
                if (g.Status != Status.Active) continue;
                g.Alerted = true; g.Target = cell;
            }
            events.Add(new Ev("alarm") { ["cell"] = cell });
        }
    }

    public static class Combat
    {
        public static List<string> ModesOf(GameState state, Pawn p)
        {
            var r = new List<string>();
            var modes = state.Data.Combat.O("modes");
            var weapons = Weapons(state, p);
            foreach (var key in modes.Keys)
            {
                if (key.StartsWith("_")) continue;
                var item = modes.O(key).ContainsKey("objet") ? modes.O(key).S("objet") : "";
                if (item == "" || weapons.Contains(item)) r.Add(key);
            }
            return r;
        }

        public static bool CanStrike(GameState state, Pawn attacker, Pawn target, string mode)
        {
            if (attacker.Status != Status.Active || target.Status != Status.Active || attacker == target) return false;
            if (!ModesOf(state, attacker).Contains(mode) || !state.SameRoom(attacker, target)) return false;
            if (target.IsSleeper && !state.GetFurniture(target.FurnitureId).Revealed) return false;
            return (bool)state.Data.Combat.O("modes").O(mode)["distance"] || Reach(state, attacker, target) == 1;
        }

        public static int Reach(GameState state, Pawn a, Pawn b)
        {
            int best = Hex.Distance(a.Pos, b.Pos);
            foreach (var p in new[] { a, b })
                if (p.IsSleeper)
                {
                    var other = p == a ? b : a;
                    foreach (var c in state.GetFurniture(p.FurnitureId).Cells) best = Math.Min(best, Hex.Distance(c, other.Pos));
                }
            return best;
        }

        public static List<Ev> Attack(GameState state, Pawn thief, Pawn target, string mode)
        {
            int cost = state.Data.Cost("attaque");
            if (!thief.IsThief || thief.HasAttacked || thief.Ap < cost || !CanStrike(state, thief, target, mode)) return new List<Ev>();
            thief.Ap -= cost;
            thief.HasAttacked = true;
            var events = new List<Ev> { new Ev("attack") { ["id"] = thief.Id, ["target"] = target.Id, ["mode"] = mode } };
            int max = state.Data.Regles.O("combat").I("echanges_max");
            for (int i = 0; i < max; i++)
            {
                if (Strike(state, thief, target, mode, events) != "ok") break;
                if (target.IsSleeper)
                {
                    target.Awake = true;
                    NoiseRules.Alarm(state, target.Pos, events);
                    break;
                }
                var reply = ReplyMode(state, target, thief);
                if (reply == "" || Strike(state, target, thief, reply, events) != "ok") break;
            }
            TakeLoot(thief, target, events);
            TakeLoot(target, thief, events);
            Guards.UpdateSight(state, events);
            return events;
        }

        static string Strike(GameState state, Pawn attacker, Pawn target, string mode, List<Ev> events)
        {
            var rules = state.Data.Combat;
            var def = rules.O("modes").O(mode);
            var roll = state.Dice.RollDice(1, 0, "combat");
            int gap = 0;
            if ((bool)def["distance"]) gap = (Reach(state, attacker, target) - 1) * rules.I("malus_par_case_d_ecart");
            int armor = 0;
            foreach (var item in target.Equipment)
                armor = Math.Max(armor, state.Data.Item(item).ContainsKey("malus_de_adverse") ? state.Data.Item(item).I("malus_de_adverse") : 0);
            int value = Math.Max(1, roll.Total + Talents.StrikeBonus(state, attacker) - gap - armor);
            var result = state.Data.CombatResult(def.S("colonne"), value);
            events.Add(new Ev("strike") { ["id"] = attacker.Id, ["target"] = target.Id, ["mode"] = mode, ["roll"] = roll, ["gap"] = gap, ["armor"] = armor, ["value"] = value, ["result"] = result });
            if (def.Get("alarme", false) is bool al && al && (bool)rules["revolver_donne_l_alarme"]) NoiseRules.Alarm(state, attacker.Pos, events);
            if (result == "ok") return result;
            bool violent = attacker.IsThief && !target.IsThief;
            if (result == "ko")
            {
                target.Status = Status.Ko; target.KoBy = attacker.Id; target.KoTurns = rules.I("tours_ko") + 1; target.Ap = 0;
                if (violent) attacker.HasKnockedOut = true;
            }
            else
            {
                target.Status = Status.Dead; target.Ap = 0;
                if (violent) attacker.HasKilled = true;
            }
            target.ChaseId = -1;
            target.Target = Cell.None;
            return result;
        }

        static string ReplyMode(GameState state, Pawn defender, Pawn attacker)
        {
            if (defender.Status != Status.Active) return "";
            string best = ""; int bestRank = -1;
            foreach (var mode in ModesOf(state, defender))
            {
                if (!CanStrike(state, defender, attacker, mode)) continue;
                var def = state.Data.Combat.O("modes").O(mode);
                var column = state.Data.Combat.O("resultats").A(def.S("colonne"));
                int rank = 0;
                foreach (var face in column) rank += (string)face == "ok" ? 0 : 10;
                if (def.Get("alarme", false) is bool al && al && !defender.IsGuard) rank = 1;
                if (rank > bestRank) { best = mode; bestRank = rank; }
            }
            return best;
        }

        static void TakeLoot(Pawn winner, Pawn loser, List<Ev> events)
        {
            if (!winner.IsThief || !loser.IsThief || winner.Status != Status.Active) return;
            if (loser.Status != Status.Ko && loser.Status != Status.Dead) return;
            if (loser.Loot.Count == 0) return;
            events.Add(new Ev("loot_taken") { ["id"] = winner.Id, ["from"] = loser.Id, ["loot"] = new List<string>(loser.Loot) });
            winner.Loot.AddRange(loser.Loot);
            loser.Loot.Clear();
        }

        static List<string> Weapons(GameState state, Pawn p)
        {
            if (p.IsGuard) return new List<string> { state.Data.Combat.S("arme_des_gardes") };
            var r = new List<string>();
            foreach (var item in p.Equipment)
            {
                var w = state.Data.Item(item).ContainsKey("arme") ? state.Data.Item(item).S("arme") : "";
                if (w != "") r.Add(w);
            }
            return r;
        }
    }

    public static class Guards
    {
        const int MaxRerolls = 60;

        public static void HousePhase(GameState state, int steps, List<Ev> events)
        {
            int factor = state.Data.Regles.O("gardes").I("facteur_alerte");
            foreach (var g in state.Guards()) g.MovedLastPhase = false;
            for (int i = 0; i < steps; i++)
                foreach (var g in state.Guards())
                    for (int j = 0; j < (g.Alerted ? factor : 1); j++) Step(state, g, events);
        }

        public static void Advance(GameState state, int cells, List<Ev> events)
        {
            for (int i = 0; i < cells; i++) foreach (var g in state.Guards()) Step(state, g, events);
        }

        public static void StartRonde(GameState state, List<Ev> events)
        {
            state.RondeStarted = true;
            var roll = state.Dice.RollDice(1, 0, "ronde");
            foreach (var g in state.Guards()) g.Heading = g.Directions.S(roll.Total.ToString());
            events.Add(new Ev("ronde") { ["roll"] = roll });
        }

        public static void Step(GameState state, Pawn g, List<Ev> events)
        {
            if (g.Status != Status.Active) return;
            var prey = Prey(state, g);
            if (prey != null)
            {
                var path = FindPath(state, g, prey.Pos);
                if (path.Count > 0) MoveTo(state, g, path[0], events);
                return;
            }
            if (g.Target != Cell.None)
            {
                var path = FindPath(state, g, g.Target);
                if (path.Count > 0)
                {
                    MoveTo(state, g, path[0], events);
                    if (path.Count > 1) return;
                }
                g.Target = Cell.None;
                g.Heading = "";
                if (path.Count > 0) return;
            }
            if (!state.RondeStarted && !g.Alerted) return;
            RondeStep(state, g, events);
        }

        public static void UpdateSight(GameState state, List<Ev> events)
        {
            if (!state.RondeStarted)
                foreach (var t in state.Thieves())
                    if (t.OnBoard && state.IsInside(t)) { StartRonde(state, events); break; }
            foreach (var g in state.Guards())
            {
                if (g.Status != Status.Active) continue;
                foreach (var p in state.Pawns)
                    if (p.Status == Status.Dead && !p.Found && state.SameRoom(g, p))
                    {
                        p.Found = true;
                        events.Add(new Ev("corpse_found") { ["guard"] = g.Id, ["id"] = p.Id });
                        NoiseRules.Alarm(state, p.Pos, events);
                    }
                Pawn nearest = null;
                foreach (var t in state.Thieves())
                {
                    if (t.Status != Status.Active && t.Status != Status.Ko) continue;
                    if (!state.SameRoom(g, t)) continue;
                    if (!t.Seen) { t.Seen = true; events.Add(new Ev("seen") { ["id"] = t.Id, ["guard"] = g.Id }); }
                    if (nearest == null || Hex.Distance(g.Pos, t.Pos) < Hex.Distance(g.Pos, nearest.Pos)) nearest = t;
                }
                if (nearest != null)
                {
                    g.Alerted = true;
                    if (g.ChaseId < 0)
                    {
                        g.ChaseId = nearest.Id;
                        events.Add(new Ev("chase") { ["guard"] = g.Id, ["id"] = nearest.Id });
                    }
                }
            }
        }

        public static bool CanWalk(GameState state, Cell from, Cell to, bool pursuit, Cell goal)
        {
            var plan = state.Plan;
            if (!plan.Passable(from, to) || state.FurnitureAt.ContainsKey(to)) return false;
            var other = state.PawnAt(to);
            if (other != null && !other.IsThief) return false;
            if (to == goal) return true;
            var type = plan.OpeningType(to);
            if (type == "fenetre" || (type == "porte_exterieure" && !pursuit)) return false;
            return pursuit || !plan.IsBalustrade(from, to);
        }

        public static List<Cell> FindPath(GameState state, Pawn g, Cell goal)
        {
            var came = new Dictionary<Cell, Cell> { [g.Pos] = g.Pos };
            var dist = new Dictionary<Cell, int> { [g.Pos] = 0 };
            var queue = new Queue<Cell>(); queue.Enqueue(g.Pos);
            var best = g.Pos;
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                if (c == goal) { best = c; break; }
                int dc = Hex.Distance(c, goal), db = Hex.Distance(best, goal);
                if (dc < db || (dc == db && dist[c] < dist[best])) best = c;
                foreach (var n in Hex.Neighbors(c))
                {
                    if (came.ContainsKey(n) || !CanWalk(state, c, n, true, goal)) continue;
                    came[n] = c; dist[n] = dist[c] + 1; queue.Enqueue(n);
                }
            }
            var path = new List<Cell>();
            var k = best;
            while (k != g.Pos) { path.Insert(0, k); k = came[k]; }
            return path;
        }

        static Pawn Prey(GameState state, Pawn g)
        {
            if (g.ChaseId < 0) return null;
            var t = state.GetPawn(g.ChaseId);
            if (t == null || (t.Status != Status.Active && t.Status != Status.Ko) || state.Plan.IsEnclosure(t.Pos))
            {
                g.ChaseId = -1; g.Heading = "";
                return null;
            }
            return t;
        }

        static void RondeStep(GameState state, Pawn g, List<Ev> events)
        {
            bool free = false;
            foreach (var d in Hex.Directions)
                if (CanWalk(state, g.Pos, Hex.Step(g.Pos, d), false, Cell.None)) { free = true; break; }
            if (!free) return;
            int rerolls = 0;
            while (g.Heading == "" || !CanWalk(state, g.Pos, Hex.Step(g.Pos, g.Heading), false, Cell.None))
            {
                var roll = state.Dice.RollDice(1, 0, "garde " + g.Name);
                g.Heading = g.Directions.S(roll.Total.ToString());
                events.Add(new Ev("guard_turn") { ["id"] = g.Id, ["roll"] = roll, ["heading"] = g.Heading });
                if (++rerolls >= MaxRerolls) return;
            }
            MoveTo(state, g, Hex.Step(g.Pos, g.Heading), events);
        }

        static void MoveTo(GameState state, Pawn g, Cell cell, List<Ev> events)
        {
            var from = g.Pos;
            var thief = state.PawnAt(cell);
            g.Pos = cell;
            g.MovedLastPhase = true;
            events.Add(new Ev("guard_move") { ["id"] = g.Id, ["from"] = from, ["to"] = cell, ["run"] = g.Alerted });
            if (thief != null && thief.IsThief)
            {
                Arrest(state, thief, events, g.Id);
                g.ChaseId = -1; g.Target = Cell.None; g.Heading = "";
            }
            UpdateSight(state, events);
        }

        public static void Arrest(GameState state, Pawn thief, List<Ev> events, int guardId = -1)
        {
            var at = thief.Pos;
            thief.Status = Status.Arrested;
            thief.Loot.Clear();
            thief.Ap = 0;
            events.Add(new Ev("arrest") { ["id"] = thief.Id, ["guard"] = guardId, ["cell"] = at });
            Movement.AbandonFurniture(state, thief, events);
        }
    }

    public static class Fence
    {
        public sealed class Payout { public int Id, Cash, Goods, Divisor, Total; public string Conduct; }

        public static Payout Of(GameState state, Pawn thief)
        {
            int cash = 0, goods = 0;
            if (thief.Status == Status.Escaped)
                foreach (var item in thief.Loot)
                {
                    var o = state.Data.Butin.O("objets").O(item);
                    if ((bool)o["argent"]) cash += o.I("valeur"); else goods += o.I("valeur");
                }
            var conduct = thief.HasKilled ? "a_tue" : thief.HasKnockedOut ? "a_assomme" : "pas_vu";
            int divisor = state.Data.Butin.O("receleur").O("diviseur").I(conduct);
            return new Payout { Id = thief.Id, Cash = cash, Goods = goods, Conduct = conduct, Divisor = divisor, Total = cash + goods / divisor };
        }

        public static List<Payout> Ranking(GameState state)
        {
            var r = state.Thieves().Select(t => Of(state, t)).ToList();
            // Tri stable du plus riche au plus pauvre (sort_custom de Godot n'est pas stable : seul l'ordre des totaux compte).
            return r.OrderByDescending(p => p.Total).ToList();
        }

        public static (int total, int tiers) BandScore(GameState state)
        {
            int total = state.Thieves().Sum(t => Of(state, t).Total);
            int tiers = state.Data.Regles.O("solo").A("paliers").Count(th => total >= Json.ToInt(th));
            return (total, tiers);
        }
    }

    public static class TurnFlow
    {
        public static List<Ev> StartGame(GameState state)
        {
            state.TableRound = 1; state.TurnIndex = 0; state.Over = state.Order.Count == 0;
            var events = new List<Ev>();
            if (!state.Over) { BeginRound(state); BeginTurn(state, events); }
            return events;
        }

        public static List<Ev> EndTurn(GameState state)
        {
            var events = new List<Ev>();
            var thief = state.CurrentThief;
            if (thief == null) return events;
            Recover(state, events, thief.Id);
            state.TurnsDone += 1;
            int next = NextIndex(state);
            bool wraps = next <= state.TurnIndex;
            events.Add(new Ev("house") { ["steps"] = 0 });
            Guards.HousePhase(state, GuardSteps(state, wraps), events);
            if (wraps)
            {
                Recover(state, events, -1);
                state.TableRound += 1;
                BeginRound(state);
                if (state.MaxRounds > 0 && state.TableRound > state.MaxRounds) Dawn(state, events);
            }
            state.TurnIndex = next;
            if (!AnyonePlaying(state))
            {
                state.Over = true;
                events.Add(new Ev("game_over"));
                return events;
            }
            // Défaut de la version Godot corrigé : si les gardes ont pris le voleur suivant pendant leur
            // marche, on ne saute pas simplement au suivant. Quand ce saut fait le tour de la table, le
            // tour de table se termine vraiment (fin de la marche des gardes, tour suivant, aube) ; sinon
            // un voleur rejouait dans le même tour de table et l'horloge prenait du retard.
            if (!state.GetPawn(state.Order[state.TurnIndex]).InPlay)
            {
                int after = NextIndex(state);
                if (!wraps && after <= state.TurnIndex)
                {
                    events.Add(new Ev("house") { ["steps"] = 0 });
                    Guards.HousePhase(state, GuardSteps(state, true), events);
                    Recover(state, events, -1);
                    state.TableRound += 1;
                    BeginRound(state);
                    if (state.MaxRounds > 0 && state.TableRound > state.MaxRounds) Dawn(state, events);
                    if (!AnyonePlaying(state))
                    {
                        state.Over = true;
                        events.Add(new Ev("game_over"));
                        return events;
                    }
                    if (!state.GetPawn(state.Order[after]).InPlay) after = NextIndex(state);
                }
                state.TurnIndex = after;
            }
            BeginTurn(state, events);
            return events;
        }

        static void BeginRound(GameState state)
        {
            state.TurnsDone = 0; state.GuardStepsDone = 0;
            state.RoundPlayers = state.Order.Count(id => state.GetPawn(id).InPlay);
        }

        static void BeginTurn(GameState state, List<Ev> events)
        {
            var thief = state.CurrentThief;
            thief.Moved = 0; thief.HasAttacked = false; thief.SkipsTurn = false;
            thief.Ap = state.Data.Regles.I("points_action");
            if (thief.Status == Status.Ko) thief.SkipsTurn = true;
            else if (thief.StunnedTurns > 0) { thief.StunnedTurns -= 1; thief.SkipsTurn = true; }
            if (thief.SkipsTurn) thief.Ap = 0;
            events.Add(new Ev("turn") { ["id"] = thief.Id, ["round"] = state.TableRound, ["skipped"] = thief.SkipsTurn });
        }

        static int NextIndex(GameState state)
        {
            int i = state.TurnIndex;
            for (int n = 0; n < state.Order.Count; n++)
            {
                i = (i + 1) % state.Order.Count;
                if (state.GetPawn(state.Order[i]).InPlay) return i;
            }
            return state.TurnIndex;
        }

        static bool AnyonePlaying(GameState state) => state.Thieves().Any(t => t.InPlay);

        /// Allure des gardes, réglée au lancement de la partie (« allure » dans la configuration) :
        /// « jeu » (défaut) : six cases par tour de table, réglage du jeu vidéo ;
        /// « livret » : une case par voleur qui joue, comme le dit le livret (trois cases en solo) ;
        /// « vive » : huit cases par tour de table.
        public static int GuardBudget(GameState state)
        {
            int standard = state.Data.Regles.O("gardes").I("cases_par_tour_de_table");
            var pace = state.Config != null && state.Config.ContainsKey("allure") ? state.Config.S("allure") : "jeu";
            if (pace == "livret") return Math.Max(state.RoundPlayers, 1);
            if (pace == "vive") return standard + 2;
            return standard;
        }

        static int GuardSteps(GameState state, bool last)
        {
            int budget = GuardBudget(state);
            int due = budget;
            if (!last) due = Math.Min(budget, state.TurnsDone * budget / Math.Max(state.RoundPlayers, 1));
            int steps = Math.Max(due - state.GuardStepsDone, 0);
            state.GuardStepsDone += steps;
            return steps;
        }

        static void Recover(GameState state, List<Ev> events, int by)
        {
            foreach (var p in state.Pawns)
            {
                if (p.Status != Status.Ko) continue;
                var attacker = state.GetPawn(p.KoBy);
                bool counts = p.KoBy == by;
                if (by < 0) counts = attacker == null || !attacker.IsThief || !attacker.InPlay;
                if (!counts) continue;
                p.KoTurns -= 1;
                if (p.KoTurns > 0) continue;
                p.Status = Status.Active; p.KoBy = -1;
                events.Add(new Ev("recovers") { ["id"] = p.Id });
                if (!p.IsThief) { p.Awake = true; NoiseRules.Alarm(state, p.Pos, events); }
            }
        }

        static void Dawn(GameState state, List<Ev> events)
        {
            events.Add(new Ev("dawn"));
            foreach (var t in state.Thieves())
            {
                if (t.Status == Status.Active || t.Status == Status.Ko) Guards.Arrest(state, t, events);
                else if (t.Status == Status.Outside) t.Status = Status.Escaped;
            }
        }
    }

    public static class Visibility
    {
        public static HashSet<string> ZonesSeen(GameState state, IEnumerable<Pawn> thieves)
        {
            var zones = new HashSet<string>();
            foreach (var t in thieves)
            {
                if (t.Status != Status.Active) continue;
                if (state.Plan.IsOpening(t.Pos)) { zones.Add(state.Plan.HalfZone(t.Pos, 0)); zones.Add(state.Plan.HalfZone(t.Pos, 1)); }
                else if (state.Plan.IsEnclosure(t.Pos)) zones.Add(VillaPlan.Outside);
                else zones.Add(state.Plan.Zone(t.Pos));
            }
            return zones;
        }

        /// Pions que ces voleurs voient. Un dormeur ne se voit que si son lit a été découvert.
        public static List<Pawn> PawnsSeen(GameState state, IEnumerable<Pawn> thieves)
        {
            var zones = ZonesSeen(state, thieves);
            var r = new List<Pawn>();
            foreach (var p in state.Pawns)
            {
                if (!p.OnBoard) continue;
                if (p.IsSleeper && !state.GetFurniture(p.FurnitureId).Revealed) continue;
                if (state.ZonesOf(p).Any(zones.Contains)) r.Add(p);
            }
            return r;
        }

        public static List<Furniture> FurnitureSeen(GameState state, IEnumerable<Pawn> thieves)
        {
            var zones = ZonesSeen(state, thieves);
            return state.Furniture.Where(f => zones.Contains(state.Plan.Zone(f.Head))).ToList();
        }

        /// Gardes hors de vue que ces voleurs entendent marcher : à 6 cases, 12 s'ils courent.
        public static List<Pawn> GuardsHeard(GameState state, List<Pawn> thieves)
        {
            var seen = PawnsSeen(state, thieves);
            var rules = state.Data.Regles.O("gardes");
            var r = new List<Pawn>();
            foreach (var g in state.Guards())
            {
                if (g.Status != Status.Active || !g.MovedLastPhase || seen.Contains(g)) continue;
                int reach = g.Alerted ? rules.I("ecoute_voleurs_alerte") : rules.I("ecoute_voleurs");
                if (thieves.Any(t => t.Status == Status.Active && Hex.Distance(t.Pos, g.Pos) <= reach)) r.Add(g);
            }
            return r;
        }
    }

    public sealed class Reach { public int Cost; public List<Cell> Path; public int Side; }

    /// Ce que peut faire le voleur dont c'est le tour (portage de turn_options.gd).
    public static class TurnOptions
    {
        public static Dictionary<Cell, Reach> Reachable(GameState state, Pawn thief)
        {
            var result = new Dictionary<Cell, Reach>();
            if (thief.Status != Status.Active || thief.SkipsTurn || state.Plan.IsWall(thief.Pos)) return result;
            var start = (thief.Pos, thief.Side);
            var best = new Dictionary<(Cell, int), int> { [start] = 0 };
            var came = new Dictionary<(Cell, int), (Cell, int)>();
            var open = new List<(Cell, int)> { start };
            while (open.Count > 0)
            {
                int index = 0;
                for (int i = 0; i < open.Count; i++) if (best[open[i]] < best[open[index]]) index = i;
                var current = open[index]; open.RemoveAt(index);
                var here = current.Item1;
                int cost = best[current];
                foreach (var n in Hex.Neighbors(here))
                {
                    int step = Movement.StepCost(state, here, current.Item2, n);
                    if (step < 0 || cost + step > thief.Ap) continue;
                    var next = (n, Movement.SideAfter(state, here, n));
                    if (best.TryGetValue(next, out var b) && b <= cost + step) continue;
                    best[next] = cost + step; came[next] = current; open.Add(next);
                }
            }
            foreach (var kv in best)
            {
                var cell = kv.Key.Item1;
                if (cell == thief.Pos) continue;
                if (result.TryGetValue(cell, out var r) && r.Cost <= kv.Value) continue;
                var path = new List<Cell>();
                var k = kv.Key;
                while (!k.Equals(start)) { path.Insert(0, k.Item1); k = came[k]; }
                result[cell] = new Reach { Cost = kv.Value, Path = path, Side = kv.Key.Item2 };
            }
            return result;
        }

        public static List<Cell> ClimbCells(GameState state, Pawn thief)
        {
            var r = new List<Cell>();
            if (thief.SkipsTurn || thief.Ap <= 0) return r;
            if (thief.Status == Status.Outside)
            {
                foreach (var c in state.Plan.Cells())
                    if (state.Plan.IsWall(c) && state.PawnAt(c) == null && Movement.LandingCells(state, c).Count > 0) r.Add(c);
            }
            else if (thief.Status == Status.Active && !state.Plan.IsOpening(thief.Pos) && state.Plan.Zone(thief.Pos) == VillaPlan.Outside && !state.Plan.IsEnclosure(thief.Pos))
            {
                foreach (var n in Hex.Neighbors(thief.Pos)) if (state.Plan.IsWall(n) && state.PawnAt(n) == null) r.Add(n);
            }
            return r;
        }

        public static List<Cell> JumpCells(GameState state, Pawn thief)
        {
            if (thief.Status != Status.Active || thief.SkipsTurn || !state.Plan.IsWall(thief.Pos) || thief.Ap < state.Data.Cost("saut")) return new List<Cell>();
            return Movement.LandingCells(state, thief.Pos);
        }

        public static List<Cell> GateCells(GameState state, Pawn thief)
        {
            var r = new List<Cell>();
            if (thief.Status != Status.Outside || thief.SkipsTurn || thief.Ap < state.Data.Cost("grille")) return r;
            foreach (var c in state.Plan.Cells()) if (state.Plan.IsGate(c) && state.PawnAt(c) == null) r.Add(c);
            return r;
        }

        public sealed class Lock { public Target Target; public string Kind; public int Worked; }

        public static List<Lock> Locks(GameState state, Pawn thief)
        {
            var r = new List<Lock>();
            if (thief.Status != Status.Active || thief.SkipsTurn) return r;
            var targets = new List<Target> { Target.AtCell(thief.Pos) };
            foreach (var f in state.Furniture) targets.Add(Target.OfFurniture(f.Id));
            foreach (var t in targets)
            {
                var kind = BreakIn.KindOf(state, thief, t);
                if (kind == "") continue;
                r.Add(new Lock { Target = t, Kind = kind, Worked = thief.WorkTarget == t.Key ? thief.WorkPoints : 0 });
            }
            return r;
        }

        public static List<(int id, List<string> modes)> Attacks(GameState state, Pawn thief)
        {
            var r = new List<(int, List<string>)>();
            if (thief.Status != Status.Active || thief.SkipsTurn || thief.HasAttacked || thief.Ap < state.Data.Cost("attaque")) return r;
            foreach (var p in state.Pawns)
            {
                if (p == thief) continue;
                var modes = Combat.ModesOf(state, thief).Where(m => Combat.CanStrike(state, thief, p, m)).ToList();
                if (modes.Count > 0) r.Add((p.Id, modes));
            }
            return r;
        }

        public static bool CanLeave(GameState state, Pawn thief) =>
            !thief.SkipsTurn && Movement.ExitWay(state, thief) != "" && thief.Ap >= state.Data.Cost("sortie");
    }

    public static class GameActions
    {
        public static List<Ev> Apply(GameState state, Command command)
        {
            var thief = state.CurrentThief;
            var events = new List<Ev>();
            if (thief == null) return events;
            if (command.Type == "end_turn") events = TurnFlow.EndTurn(state);
            else if (thief.SkipsTurn) return events;
            else
                switch (command.Type)
                {
                    case "climb": events = Movement.Climb(state, thief, command.Cell); break;
                    case "jump": events = Movement.Jump(state, thief, command.Cell); break;
                    case "gate": events = Movement.ApproachGate(state, thief, command.Cell); break;
                    case "move": events = Movement.Move(state, thief, command.Path); break;
                    case "work": events = BreakIn.Work(state, thief, command.Target, command.Points); break;
                    case "open": events = BreakIn.Open(state, thief, command.Target); break;
                    case "attack":
                        var target = state.GetPawn(command.Pawn);
                        if (target != null) events = Combat.Attack(state, thief, target, command.Mode);
                        break;
                    case "leave": events = Movement.Leave(state, thief); break;
                }
            if (events.Count > 0 || command.Type == "end_turn") state.Commands.Add(command);
            return events;
        }
    }

    public static class SaveGame
    {
        public const int Version = 1;

        public static string ToJson(GameState state)
        {
            var o = new JObj
            {
                ["version"] = (double)Version, ["graine"] = (double)state.Dice.Seed, ["config"] = state.Config,
                ["gestes"] = state.Commands.Select(c => (object)c.ToJson()).ToList(),
            };
            return Json.Write(o);
        }

        public static GameState FromJson(GameData data, string text, int upto = -1)
        {
            var saved = Json.ParseObj(text);
            if (saved.I("version") != Version) return null;
            var state = GameSetup.NewGame(data, (long)saved.D("graine"), saved.O("config"));
            if (state == null) return null;
            TurnFlow.StartGame(state);
            var gestes = saved.A("gestes");
            int count = upto < 0 ? gestes.Count : Math.Min(upto, gestes.Count);
            for (int i = 0; i < count; i++) GameActions.Apply(state, Command.FromJson((JObj)gestes[i]));
            return state;
        }
    }

    /// Talents des voleurs : option hors règles du livret (config « talents »), désactivée par défaut.
    /// La Chatte ne se blesse jamais en sautant du mur, l'Apache frappe avec +1, le Gros bras force
    /// portes et meubles avec un bruit réduit d'une case.
    public static class Talents
    {
        public static bool On(GameState state) => state.Config != null && state.Config.ContainsKey("talents") && state.Config["talents"] is bool b && b;
        public static bool Has(GameState state, Pawn thief, string outfit) => On(state) && thief.Outfit == outfit;
        public static int StrikeBonus(GameState state, Pawn attacker) => Has(state, attacker, "apache") ? 1 : 0;
        public static int Noise(GameState state, Pawn thief, int noise) => Has(state, thief, "gros_bras") && noise > 0 ? noise - 1 : noise;
    }
}
