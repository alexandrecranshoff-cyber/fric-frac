// Contrôle du moteur de règles C# hors d'Unity : tests repris de la version Godot (tests/*.gd), parties
// jouées au hasard par milliers (aucune exception, toutes finissent), sauvegarde et reprise à l'identique.
// Lancement : dotnet run (depuis unity/Tests/Rules), avec le SDK fourni par Unity (Editor/Data/DotNetSdk).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using FricFrac;

static partial class Program
{
    public static string Root;

    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        Console.OutputEncoding = Encoding.UTF8;
        Root = FindRoot();
        GameData.Reader = p => File.ReadAllText(Path.Combine(Root, "data", p), Encoding.UTF8);
        int r = 0;
        r |= Tests.RunAll();
        r |= Simulate(args.Length > 0 ? int.Parse(args[0]) : 300);
        r |= SaveRoundTrip();
        Console.WriteLine(r == 0 ? "TOUT EST BON" : "ÉCHECS");
        return r;
    }

    static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "project.godot"))) d = d.Parent;
        if (d == null) throw new Exception("Dépôt introuvable (project.godot)");
        return d.FullName;
    }

    /// Un pilote au hasard joue des parties entières : solo et tour de rôle à quatre.
    static int Simulate(int games)
    {
        var data = GameData.Load();
        int errors = 0, escaped = 0, arrested = 0, alarms = 0, forced = 0, items = 0, richEscapes = 0; long commands = 0; long loot = 0;
        var outcomes = new Dictionary<string, int>();
        for (int g = 0; g < games; g++)
        {
            try
            {
                Invariants.Reset();
                var state = Pilot.Play(data, 5000 + g, g % 2 == 0 ? "solo" : "tour", out int n, null);
                commands += n;
                if (!state.Over) { errors++; Console.WriteLine($"partie {5000 + g} non finie"); }
                foreach (var t in state.Thieves())
                {
                    if (t.Status == Status.Escaped) escaped++;
                    if (t.Status == Status.Arrested) arrested++;
                    loot += Fence.Of(state, t).Total;
                    items += t.Loot.Count; if (t.Status == Status.Escaped && t.Loot.Count > 0) richEscapes++;
                }
                if (state.Alarm) alarms++;
                forced += state.Furniture.Count(f => f.Forced);
            }
            catch (Exception e) { errors++; Console.WriteLine($"partie {5000 + g} : {e}"); if (errors > 3) break; }
        }
        Console.WriteLine($"Parties au hasard : {games}, {errors} erreurs, {commands} gestes, voleurs sortis {escaped}, pris {arrested}, alarme dans {alarms} parties, butin moyen {loot / Math.Max(games, 1)} F, meubles forcés {forced}, objets pris {items}, sortis avec butin {richEscapes}, incohérences {Invariants.Problems}");
        {
            int ge = 0, gesc = 0, garr = 0, gforced = 0, gitems = 0, grich = 0, gkills = 0, gko = 0; long gloot = 0; long gcmd = 0; int over = 0;
            for (int g = 0; g < games; g++)
            {
                try
                {
                    Invariants.Reset();
                    var st = Pilot.PlayGreedy(data, 9000 + g, out int n); gcmd += n;
                    if (st.Over) over++; else { ge++; Console.WriteLine($"partie gloutonne {9000 + g} non finie"); }
                    foreach (var t in st.Thieves())
                    {
                        if (t.Status == Status.Escaped) gesc++; if (t.Status == Status.Arrested) garr++;
                        gitems += t.Loot.Count; if (t.Status == Status.Escaped && t.Loot.Count > 0) grich++;
                        if (t.HasKilled) gkills++; if (t.HasKnockedOut) gko++;
                    }
                    gforced += st.Furniture.Count(f => f.Forced);
                    gloot += Fence.BandScore(st).total;
                }
                catch (Exception e) { ge++; Console.WriteLine($"partie gloutonne {9000 + g} : {e}"); if (ge > 3) break; }
            }
            Console.WriteLine($"Parties gloutonnes : {games}, {ge} erreurs, {gcmd} gestes, sortis {gesc} (dont {grich} avec butin), pris {garr}, meubles forcés {gforced}, butin moyen de la bande {gloot / Math.Max(games, 1)} F, assommés {gko}, tués {gkills}, pris par un garde {Invariants.ByGuard}, à l'aube {Invariants.AtDawn}, incohérences {Invariants.Problems}"); Invariants.ByGuard = Invariants.AtDawn = 0;
            errors += ge;
        }
        foreach (var pace in new[] { "jeu", "livret", "vive", "livret+talents" })
        {
            Pilot.Pace = pace.Replace("+talents", "");
            Pilot.Talents = pace.EndsWith("+talents");
        {
            Pilot.Careful = true;
            int ge = 0, gesc = 0, garr = 0, gforced = 0, gitems = 0, grich = 0, gkills = 0, gko = 0; long gloot = 0; long gcmd = 0; int over = 0;
            for (int g = 0; g < games; g++)
            {
                try
                {
                    Invariants.Reset();
                    var st = Pilot.PlayGreedy(data, 9000 + g, out int n); gcmd += n;
                    if (st.Over) over++; else { ge++; Console.WriteLine($"partie gloutonne {9000 + g} non finie"); }
                    foreach (var t in st.Thieves())
                    {
                        if (t.Status == Status.Escaped) gesc++; if (t.Status == Status.Arrested) garr++;
                        gitems += t.Loot.Count; if (t.Status == Status.Escaped && t.Loot.Count > 0) grich++;
                        if (t.HasKilled) gkills++; if (t.HasKnockedOut) gko++;
                    }
                    gforced += st.Furniture.Count(f => f.Forced);
                    gloot += Fence.BandScore(st).total;
                }
                catch (Exception e) { ge++; Console.WriteLine($"partie gloutonne {9000 + g} : {e}"); if (ge > 3) break; }
            }
            Console.WriteLine($"Parties prudentes, allure {pace} : {games}, {ge} erreurs, {gcmd} gestes, sortis {gesc} (dont {grich} avec butin), pris {garr}, meubles forcés {gforced}, butin moyen de la bande {gloot / Math.Max(games, 1)} F, assommés {gko}, tués {gkills}, pris par un garde {Invariants.ByGuard}, à l'aube {Invariants.AtDawn}, incohérences {Invariants.Problems}"); Invariants.ByGuard = Invariants.AtDawn = 0;
            errors += ge; Pilot.Careful = false;
        }
        }
        Pilot.Pace = ""; Pilot.Talents = false;
        return errors == 0 ? 0 : 1;
    }

    static int SaveRoundTrip()
    {
        var data = GameData.Load();
        int bad = 0;
        foreach (var seed in new long[] { 77, 1982, 31415 })
        {
            var state = Pilot.Play(data, seed, "solo", out _, 60);
            var text = SaveGame.ToJson(state);
            var again = SaveGame.FromJson(data, text);
            if (Digest(state) != Digest(again)) { bad++; Console.WriteLine($"ÉCART sauvegarde graine {seed}"); }
        }
        Console.WriteLine(bad == 0 ? "Sauvegardes : 3 parties reprises à l'identique." : $"Sauvegardes : {bad} écarts.");
        return bad == 0 ? 0 : 1;
    }

    public static string Digest(GameState s)
    {
        var sb = new StringBuilder();
        sb.Append($"{s.TableRound}/{s.TurnIndex}/{s.Alarm}/{s.Over}/{s.Dice.State}|");
        foreach (var p in s.Pawns) sb.Append($"{p.Id}:{p.Status}:{p.Pos}:{p.Side}:{p.Ap}:{string.Join(",", p.Loot)}:{p.Heading}:{p.ChaseId};");
        foreach (var f in s.Furniture) sb.Append($"{f.Id}{f.Revealed}{f.Emptied}");
        return sb.ToString();
    }
}

/// Le pilote des contrôles : choisit au hasard parmi les gestes possibles, triés.
public static class Pilot
{
    public static GameState Play(GameData data, long seed, string mode, out int commands, int? stopAfter)
    {
        var config = mode == "solo" ? GameSetup.SoloConfig(data) : GameSetup.HotSeatConfig(data, new List<string> { "apache", "chatte", "gros_bras", "serrurier" });
        var state = GameSetup.NewGame(data, seed, config);
        var rng = new GodotRng((ulong)(seed * 7 + 1));
        Invariants.Reset();
        TurnFlow.StartGame(state);
        int actions = 0; commands = 0;
        while (!state.Over && commands < 3000 && (stopAfter == null || commands < stopAfter))
        {
            var options = Options(state);
            Command c;
            if (options.Count == 0 || actions >= 5 || rng.RandiRange(0, 9) == 0) { c = Command.EndTurn(); actions = 0; }
            else { c = options[rng.RandiRange(0, options.Count - 1)]; actions++; }
            var evs = GameActions.Apply(state, c);
            commands++;
            Invariants.Check(state, evs);
        }
        return state;
    }

    /// Pilote glouton : force ce qui se présente, va vers les meubles pleins, sort avec le butin.
    public static bool Careful;
    public static string Pace = "";
    public static bool Talents;
    static bool Chased(GameState s, Pawn t) => s.Guards().Any(g => g.Status == Status.Active && g.ChaseId == t.Id);
    static Cell NearestWall(GameState s, Cell from)
    {
        Cell best = new Cell(13, 21); int d = 999;
        for (int x = 0; x < 30; x++) for (int y = 0; y < 26; y++)
        {
            var c = new Cell(x, y);
            if ((s.Plan.IsWall(c) || s.Plan.IsGate(c)) && Hex.Distance(c, from) < d) { d = Hex.Distance(c, from); best = c; }
        }
        return best;
    }
    public static GameState PlayGreedy(GameData data, long seed, out int commands)
    {
        var config = GameSetup.SoloConfig(data);
        if (Pace != "") config["allure"] = Pace;
        if (Talents) config["talents"] = true;
        var state = GameSetup.NewGame(data, seed, config);
        var rng = new GodotRng((ulong)(seed * 13 + 5));
        TurnFlow.StartGame(state);
        commands = 0; int actions = 0;
        var tried = new HashSet<string>();
        while (!state.Over && commands < 4000)
        {
            var t = state.CurrentThief;
            Command c = null;
            if (!t.SkipsTurn && actions < 8)
            {
                if (TurnOptions.CanLeave(state, t) && (t.Loot.Count > 0 || state.TableRound > 20)) c = Command.Leave();
                var attacks = TurnOptions.Attacks(state, t);
                if (c == null && attacks.Count > 0 && rng.RandiRange(0, 2) == 0) c = Command.Attack(attacks[0].id, attacks[0].modes[rng.RandiRange(0, attacks[0].modes.Count - 1)]);
                if (c == null)
                    foreach (var l in TurnOptions.Locks(state, t))
                    {
                        var key = $"{t.Id}:{l.Target.Key}:{state.TableRound}";
                        if (l.Worked > 0) { c = Command.Open(l.Target); break; }
                        if (t.Ap > 0 && tried.Add(key)) { c = Command.Work(l.Target, Math.Min(t.Ap, rng.RandiRange(1, 4))); break; }
                    }
                if (c == null)
                {
                    var gates = TurnOptions.GateCells(state, t); var climbs = TurnOptions.ClimbCells(state, t); var jumps = TurnOptions.JumpCells(state, t);
                    if (jumps.Count > 0) c = Command.Jump(jumps[rng.RandiRange(0, jumps.Count - 1)]);
                    else if ((t.Status == Status.Outside || t.Loot.Count > 0 || state.TableRound > 18 || (Careful && Chased(state, t))) && climbs.Count + gates.Count > 0)
                        c = rng.RandiRange(0, 1) == 0 && gates.Count > 0 ? Command.Gate(gates[0]) : climbs.Count > 0 ? Command.Climb(climbs[rng.RandiRange(0, climbs.Count - 1)]) : Command.Gate(gates[0]);
                }
                if (c == null)
                {
                    var reach = TurnOptions.Reachable(state, t);
                    if (reach.Count > 0)
                    {
                        Cell goal = t.Loot.Count > 0 || state.TableRound > 18 || (Careful && Chased(state, t)) ? NearestWall(state, t.Pos) : state.Furniture.Where(f => !f.Emptied).Select(f => f.Head).OrderBy(h => Hex.Distance(h, t.Pos)).DefaultIfEmpty(new Cell(13, 10)).First();
                        var guards = state.Guards().Where(g => g.Status == Status.Active).Select(g => g.Pos).ToList();
                        double Danger(Cell c) => Careful ? guards.Sum(gp => Math.Max(0, 4 - Hex.Distance(gp, c)) * 3.0) : 0;
                        var best = reach.OrderBy(kv => Hex.Distance(kv.Key, goal) + Danger(kv.Key) + rng.Randf() * 1.5).First();
                        c = Command.Move(best.Value.Path);
                    }
                }
            }
            if (c == null) { c = Command.EndTurn(); actions = 0; } else actions++;
            var evs = GameActions.Apply(state, c);
            if (evs.Count == 0 && c.Type != "end_turn") { evs = GameActions.Apply(state, Command.EndTurn()); actions = 0; }
            commands++;
            Invariants.Check(state, evs);
        }
        return state;
    }

    public static List<Command> Options(GameState state)
    {
        var thief = state.CurrentThief;
        var r = new List<Command>();
        if (thief.SkipsTurn) return r;
        foreach (var c in TurnOptions.GateCells(state, thief)) r.Add(Command.Gate(c));
        foreach (var c in TurnOptions.ClimbCells(state, thief)) r.Add(Command.Climb(c));
        foreach (var c in TurnOptions.JumpCells(state, thief)) r.Add(Command.Jump(c));
        if (TurnOptions.CanLeave(state, thief)) r.Add(Command.Leave());
        foreach (var l in TurnOptions.Locks(state, thief))
        {
            if (thief.Ap > 0) r.Add(Command.Work(l.Target, Math.Min(thief.Ap, 3)));
            if (l.Worked > 0) r.Add(Command.Open(l.Target));
        }
        foreach (var (id, modes) in TurnOptions.Attacks(state, thief)) foreach (var m in modes) r.Add(Command.Attack(id, m));
        foreach (var kv in TurnOptions.Reachable(state, thief)) r.Add(Command.Move(kv.Value.Path));
        return r;
    }
}

/// Contrôles de cohérence après chaque geste des parties au hasard.
public static class Invariants
{
    static readonly HashSet<string> turns = new HashSet<string>();
    public static int Problems, ByGuard, AtDawn;
    public static void Reset() => turns.Clear();

    static void Report(string what) { if (Problems++ < 12) Console.WriteLine("  INCOHÉRENCE : " + what); }

    public static void Check(GameState s, List<Ev> evs)
    {
        foreach (var e in evs)
            if (e.Type == "arrest") { if (e.Int("guard") >= 0) ByGuard++; else AtDawn++; }
        foreach (var e in evs)
            if (e.Type == "turn" && !turns.Add($"{e.Int("round")}:{e.Int("id")}"))
                Report($"le voleur {e.Int("id")} joue deux fois au tour {e.Int("round")}");
        var seen = new Dictionary<Cell, Pawn>();
        foreach (var p in s.Pawns)
        {
            if (p.Status != Status.Active && p.Status != Status.Ko) continue;
            if (p.Pos == Cell.None) { Report($"{p.Name} actif sans case"); continue; }
            char ch = s.Plan.Char(p.Pos); if (ch == ' ' || ch == '\0') Report($"{p.Name} hors du plan en {p.Pos} (« {ch} »)");
            if (p.IsThief && p.Ap < 0) Report($"{p.Name} a {p.Ap} points");
            if (seen.TryGetValue(p.Pos, out var other) && p.Status == Status.Active && other.Status == Status.Active && !(p.IsSleeper || other.IsSleeper))
                Report($"{p.Name} et {other.Name} sur la même case {p.Pos}");
            seen[p.Pos] = p;
        }
        if (s.MaxRounds > 0 && s.TableRound > s.MaxRounds + 1) Report($"tour {s.TableRound} après l'aube");
    }
}
