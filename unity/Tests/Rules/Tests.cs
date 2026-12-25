using System;
using System.Collections.Generic;
using System.Linq;
using FricFrac;

static partial class Tests
{
    static int total, failed;
    static string current = "";

    public static int RunAll()
    {
        foreach (var m in typeof(Tests).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
                     .Where(m => m.Name.StartsWith("T_")).OrderBy(m => m.Name))
        {
            current = m.Name.Substring(2); total++;
            int before = failed;
            try { m.Invoke(null, null); }
            catch (Exception e) { Fail("exception " + (e.InnerException ?? e).Message + "\n" + (e.InnerException ?? e).StackTrace); }
            if (failed == before) { } 
        }
        Console.WriteLine($"Tests : {total}, {failed} échec(s).");
        return failed == 0 ? 0 : 1;
    }

    static void Fail(string msg) { failed++; Console.WriteLine($"  ÉCHEC {current} : {msg}"); }
    static void True(bool c, string msg = "") { if (!c) Fail("attendu vrai. " + msg); }
    static void False(bool c, string msg = "") { if (c) Fail("attendu faux. " + msg); }
    static void Eq<T>(T a, T e, string msg = "") { if (!EqualityComparer<T>.Default.Equals(a, e)) Fail($"obtenu {a}, attendu {e}. {msg}"); }
    static void SeqEq<T>(IEnumerable<T> a, IEnumerable<T> e, string msg = "") { if (!a.SequenceEqual(e)) Fail($"obtenu [{string.Join(",", a)}], attendu [{string.Join(",", e)}]. {msg}"); }

    static Cell C(int x, int y) => new Cell(x, y);

    // --- Fixture (rules_fixture.gd) ---
    static GameState Game(List<List<string>> equipments = null, List<(string type, Cell[] cells)> meubles = null, int tours = 0)
    {
        equipments ??= new List<List<string>> { new List<string>() };
        var thieves = new List<object>();
        for (int i = 0; i < equipments.Count; i++)
            thieves.Add(new JObj { ["nom"] = $"voleur {i + 1}", ["joueur"] = (double)i, ["equipement"] = equipments[i].Cast<object>().ToList() });
        var m = new List<object>();
        foreach (var (type, cells) in meubles ?? new List<(string, Cell[])>())
            m.Add(new JObj { ["type"] = type, ["cases"] = cells.Select(c => (object)new List<object> { (double)c.X, (double)c.Y }).ToList() });
        var s = GameSetup.NewGame(GameData.Load(), 1, new JObj { ["voleurs"] = thieves, ["meubles"] = m, ["tours"] = (double)tours });
        TurnFlow.StartGame(s);
        return s;
    }
    static List<List<string>> Eqp(params string[][] e) => e.Select(x => x.ToList()).ToList();
    static List<(string, Cell[])> Mb(params (string, Cell[])[] m) => m.ToList();
    static Pawn Put(Pawn t, Cell c, int side = -1) { t.Status = Status.Active; t.Pos = c; t.Side = side; return t; }
    static Pawn Thief(GameState s, int i = 0) => s.Thieves()[i];
    static Pawn Guard(GameState s, string key) => s.Guards().First(g => g.Name == key);
    static GameState NoGuards(GameState s, params string[] names) { s.Pawns = s.Pawns.Where(p => !p.IsGuard || (names.Length > 0 && !names.Contains(p.Name))).ToList(); return s; }
    static List<Ev> Of(List<Ev> ev, string type) => ev.Where(e => e.Type == type).ToList();
}
