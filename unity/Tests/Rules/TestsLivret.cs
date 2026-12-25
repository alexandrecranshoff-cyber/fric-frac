// Tests de la version Godot (tests/test_*.gd), repris un à un : mêmes positions, mêmes dés, mêmes attentes.
using System.Collections.Generic;
using System.Linq;
using FricFrac;

static partial class Tests
{
    static Target AtC(int x, int y) => Target.AtCell(C(x, y));
    static Target Meuble(int id) => Target.OfFurniture(id);
    static List<Cell> P(params Cell[] c) => c.ToList();

    // --- test_gardes.gd ---
    static GameState Ronde(int die) { var s = Game(); s.Dice.Force(die); Guards.StartRonde(s, new List<Ev>()); return s; }

    static void T_gardes_ronde_en_ligne_droite()
    {
        var s = Ronde(3); var a = Guard(s, "A");
        Eq(a.Heading, "est");
        var ev = new List<Ev>();
        for (int i = 0; i < 3; i++) Guards.Step(s, a, ev);
        Eq(a.Pos, C(16, 12));
        True(Of(ev, "guard_turn").Count == 0);
        s.Dice.Force(6); Guards.Step(s, a, ev);
        Eq(a.Heading, "ouest"); Eq(a.Pos, C(15, 12));
    }

    static void T_gardes_on_relance_jusqu_a_une_direction_libre()
    {
        var s = Ronde(3); var a = Guard(s, "A");
        for (int i = 0; i < 3; i++) Guards.Step(s, a, new List<Ev>());
        s.Dice.Force(3, 2, 1);
        var ev = new List<Ev>(); Guards.Step(s, a, ev);
        Eq(Of(ev, "guard_turn").Count, 3); Eq(a.Heading, "nord_ouest"); Eq(a.Pos, C(15, 11));
    }

    static void T_gardes_ni_fenetre_ni_porte_exterieure_en_ronde()
    {
        var s = Game();
        True(Guards.CanWalk(s, C(12, 11), C(12, 10), false, Cell.None));
        False(Guards.CanWalk(s, C(12, 19), C(12, 20), false, Cell.None));
        True(Guards.CanWalk(s, C(12, 19), C(12, 20), true, Cell.None));
        False(Guards.CanWalk(s, C(15, 6), C(14, 5), true, Cell.None));
    }

    static void T_gardes_alarme_double_le_pas()
    {
        var s = Game(); var a = Guard(s, "A");
        NoiseRules.Alarm(s, C(13, 15), new List<Ev>());
        Guards.HousePhase(s, 1, new List<Ev>());
        Eq(Hex.Distance(a.Pos, C(13, 15)), 1);
    }

    static void T_gardes_arrive_sur_les_lieux_reprend_sa_ronde()
    {
        var s = Game(); var a = Guard(s, "A");
        NoiseRules.Alarm(s, C(14, 12), new List<Ev>());
        s.Dice.Force(6); Guards.Step(s, a, new List<Ev>());
        Eq(a.Pos, C(14, 12)); Eq(a.Target, Cell.None); True(a.Alerted);
    }

    static void T_gardes_nouvelle_alarme_le_detourne()
    {
        var s = Game(); var a = Guard(s, "A");
        NoiseRules.Alarm(s, C(13, 15), new List<Ev>()); NoiseRules.Alarm(s, C(16, 12), new List<Ev>());
        Eq(a.Target, C(16, 12));
    }

    static void T_gardes_poursuite_puis_arrestation()
    {
        var s = Game(); var t = Put(Thief(s), C(16, 12)); t.Loot = new List<string> { "bague" };
        var a = Guard(s, "A");
        Guards.UpdateSight(s, new List<Ev>());
        True(t.Seen); Eq(a.ChaseId, t.Id);
        var ev = new List<Ev>(); Guards.HousePhase(s, 2, ev);
        Eq(t.Status, Status.Arrested); Eq(t.Loot.Count, 0);
        Eq(Of(ev, "arrest")[0].Int("guard"), a.Id);
    }

    /// Défaut de la version Godot : le voleur suivant pris pendant la marche des gardes faisait rejouer
    /// le premier voleur dans le même tour de table.
    static void T_tour_de_table_quand_le_suivant_est_pris()
    {
        var s = Game(Eqp(new string[0], new string[0]));
        var t2 = Put(Thief(s, 1), C(16, 12));
        Guards.UpdateSight(s, new List<Ev>());
        Eq(s.CurrentThief.Id, Thief(s, 0).Id);
        var ev = TurnFlow.EndTurn(s);
        Eq(t2.Status, Status.Arrested, "le garde A prend le second voleur pendant sa marche");
        Eq(s.CurrentThief.Id, Thief(s, 0).Id);
        Eq(s.TableRound, 2, "le premier voleur rejoue au tour de table suivant");
        Eq(Of(ev, "turn").Last().Int("round"), 2);
    }

    /// Allure des gardes : six cases par tour de table (jeu), une par voleur (livret), huit (vive).
    static void T_gardes_allure()
    {
        var s = Game(Eqp(new string[0], new string[0], new string[0]));
        Eq(TurnFlow.GuardBudget(s), 6);
        s.Config["allure"] = "livret"; Eq(TurnFlow.GuardBudget(s), 3, "une case par voleur qui joue");
        s.Config["allure"] = "vive"; Eq(TurnFlow.GuardBudget(s), 8);
    }

    static void T_talents_en_option()
    {
        var s = Game(Eqp(new string[0], new string[0], new string[0]));
        var t = Thief(s); t.Outfit = "gros_bras";
        Eq(Talents.Noise(s, t, 3), 3, "désactivés par défaut : règle du livret");
        s.Config["talents"] = true;
        Eq(Talents.Noise(s, t, 3), 2, "le Gros bras force avec une case de bruit en moins");
        Eq(Talents.Noise(s, t, 0), 0);
        Eq(Talents.StrikeBonus(s, t), 0);
        t.Outfit = "apache"; Eq(Talents.StrikeBonus(s, t), 1, "l'Apache frappe avec +1");
        t.Outfit = "chatte"; True(Talents.Has(s, t, "chatte"));
    }

    static void T_grille_forcee_reste_ouverte()
    {
        var s = Game(Eqp(new string[0], new string[0], new string[0]));
        Cell gate = default; foreach (var c in s.Plan.Cells()) if (s.Plan.IsGate(c)) { gate = c; break; }
        var a = s.Thieves()[0]; a.Status = Status.Outside; a.Ap = 6;
        Movement.ApproachGate(s, a, gate);
        Eq(a.Side, 0, "le premier voleur se présente devant la grille fermée");
        Eq(BreakIn.KindOf(s, a, Target.AtCell(gate)), "grille");
        s.GateOpen = true; // forcée par le premier voleur
        a.Pos = Cell.None; a.Status = Status.Active;
        var b = s.Thieves()[1]; b.Status = Status.Outside; b.Ap = 6;
        Movement.ApproachGate(s, b, gate);
        Eq(b.Side, 1, "grille déjà forcée : le suivant passe sans la forcer");
        Eq(BreakIn.KindOf(s, b, Target.AtCell(gate)), "", "rien à forcer");
        s.Config["grille"] = "livret";
        var c2 = s.Thieves()[2]; c2.Status = Status.Outside; c2.Ap = 6; b.Pos = Cell.None;
        Movement.ApproachGate(s, c2, gate);
        Eq(c2.Side, 0, "règle du livret en option : chacun force la grille");
    }

    static void T_gardes_pas_vu_derriere_un_mur()
    {
        var s = Game(); var t = Put(Thief(s), C(17, 12)); Guards.UpdateSight(s, new List<Ev>()); False(t.Seen);
    }

    static void T_gardes_vingt_deux()
    {
        var s = Ronde(3); Guards.Advance(s, 3, new List<Ev>()); Eq(Guard(s, "A").Pos, C(16, 12));
    }

    static void T_gardes_un_cadavre_donne_l_alarme()
    {
        var s = Game(); var body = Put(Thief(s), C(15, 13)); body.Status = Status.Dead;
        Guards.UpdateSight(s, new List<Ev>()); True(s.Alarm); True(body.Found);
    }

    // --- test_deplacement.gd ---
    static void T_dep_six_points()
    {
        var s = NoGuards(Game()); var t = Put(Thief(s), C(5, 2));
        Eq(t.Ap, 6);
        var ev = Movement.Move(s, t, P(C(6, 2), C(7, 2), C(8, 2)));
        Eq(t.Pos, C(8, 2)); Eq(t.Ap, 3); Eq(((List<Cell>)ev[0]["path"]).Count, 3);
        Movement.Move(s, t, P(C(9, 2), C(10, 2), C(11, 2), C(12, 2)));
        Eq(t.Pos, C(11, 2)); Eq(t.Ap, 0);
    }

    static void T_dep_bruit_des_pas()
    {
        var s = Game(); var t = Put(Thief(s), C(5, 2));
        var ev = Movement.Move(s, t, P(C(6, 2), C(7, 2)));
        var noise = Of(ev, "noise");
        Eq(noise.Count, 1); Eq(noise[0].Int("radius"), 2); Eq(noise[0].CellAt("cell"), C(7, 2));
        ev = Movement.Move(s, t, P(C(8, 2)));
        Eq(Of(ev, "noise")[0].Int("radius"), 3);
    }

    static void T_dep_chaussures_silencieuses()
    {
        var s = Game(Eqp(new[] { "chaussures_silencieuses" })); var t = Put(Thief(s), C(5, 2));
        True(Of(Movement.Move(s, t, P(C(6, 2), C(7, 2))), "noise").Count == 0);
    }

    static void T_dep_ni_mur_ni_meuble()
    {
        var s = Game(null, Mb(("fauteuil", new[] { C(16, 7) }))); var t = Put(Thief(s), C(15, 7));
        Eq(Movement.StepCost(s, t.Pos, t.Side, C(16, 7)), -1);
        Eq(Movement.StepCost(s, C(7, 6), -1, C(8, 6)), -1);
        Eq(Movement.StepCost(s, C(5, 2), -1, C(7, 2)), -1);
    }

    static void T_dep_fenetre_avec_ou_sans_arbre()
    {
        var s = Game();
        True(s.Plan.NearTree(C(3, 6))); Eq(Movement.StepCost(s, C(2, 6), -1, C(3, 6)), 1);
        False(s.Plan.NearTree(C(14, 5))); Eq(Movement.StepCost(s, C(14, 4), -1, C(14, 5)), 2);
    }

    static void T_dep_balustrade_et_escalier()
    {
        var s = Game();
        Eq(Movement.StepCost(s, C(12, 22), -1, C(12, 21)), 2);
        Eq(Movement.StepCost(s, C(12, 22), -1, C(11, 21)), 1);
        Eq(Movement.StepCost(s, C(11, 21), -1, C(12, 21)), 1);
    }

    static void T_dep_monter_sur_le_mur_puis_sauter()
    {
        var s = Game(); var t = Thief(s);
        var ev = Movement.Climb(s, t, C(0, 1));
        Eq(ev[0].Type, "climb"); Eq(t.Pos, C(0, 1)); Eq(t.Ap, 0);
        TurnFlow.EndTurn(s);
        s.Dice.Force(3);
        ev = Movement.Jump(s, t, C(1, 1));
        Eq(t.Pos, C(1, 1)); Eq(Of(ev, "landing")[0].Str("result"), "ok"); Eq(t.StunnedTurns, 0);
    }

    static void T_dep_saut_manque()
    {
        var s = Game(); var t = Thief(s);
        Movement.Climb(s, t, C(0, 1)); TurnFlow.EndTurn(s);
        s.Dice.Force(4); Movement.Jump(s, t, C(1, 1));
        Eq(t.Ap, 0);
        TurnFlow.EndTurn(s); True(t.SkipsTurn);
        TurnFlow.EndTurn(s); True(t.SkipsTurn);
        TurnFlow.EndTurn(s); False(t.SkipsTurn); Eq(t.Ap, 6);
    }

    static void T_dep_fenetre_sans_arbre_oblige_a_sauter()
    {
        var s = NoGuards(Game());
        var t = Put(Thief(s), C(14, 5), s.Plan.OpeningSide(C(14, 5), "nord_ouest")); t.Crossed = true;
        Eq(s.Plan.HalfZone(t.Pos, t.Side), VillaPlan.Outside);
        s.Dice.Force(5);
        var ev = Movement.Move(s, t, P(C(14, 4), C(13, 4)));
        var landing = Of(ev, "landing");
        Eq(landing.Count, 1);
        if (landing.Count == 1) Eq(landing[0].Str("result"), "ko");
        Eq(t.Pos, C(14, 4)); Eq(t.StunnedTurns, 2);
    }

    static void T_dep_sortie_par_le_mur()
    {
        var s = Game(Eqp(new string[0], new string[0])); var t = Put(Thief(s), C(1, 1)); t.Loot = new List<string> { "lingot_d_or" };
        Eq(Movement.ExitWay(s, t), "");
        Movement.Climb(s, t, C(0, 1)); TurnFlow.EndTurn(s); TurnFlow.EndTurn(s);
        Eq(Movement.ExitWay(s, t), "mur");
        var ev = Movement.Leave(s, t);
        Eq(ev[0].Type, "leave"); Eq(t.Status, Status.Escaped); Eq(Fence.Of(s, t).Total, 5000);
    }

    // --- test_effraction.gd ---
    static void T_eff_grille_d_un_coup()
    {
        var s = Game(); var t = Thief(s);
        Movement.ApproachGate(s, t, C(13, 24)); BreakIn.Work(s, t, AtC(13, 24), 1);
        var ev = BreakIn.Open(s, t, AtC(13, 24));
        Eq(ev[0].Int("noise"), 6); Eq(Hex.Distance(C(13, 24), Guard(s, "B").Pos), 6);
        True(s.Alarm); True(Guard(s, "B").Alerted); Eq(t.Side, 1);
    }

    static void T_eff_les_points_s_ajoutent()
    {
        var s = Game(); var t = Thief(s);
        Movement.ApproachGate(s, t, C(13, 24)); BreakIn.Work(s, t, AtC(13, 24), 5);
        Eq(BreakIn.NoisePreview(s, t, AtC(13, 24)), 2);
        TurnFlow.EndTurn(s);
        BreakIn.Work(s, t, AtC(13, 24), 2); Eq(t.WorkPoints, 7);
        var ev = BreakIn.Open(s, t, AtC(13, 24));
        Eq(ev[0].Int("column"), 7); Eq(ev[0].Int("noise"), 0); False(s.Alarm);
        Movement.Move(s, t, P(C(13, 23))); Eq(t.Pos, C(13, 23));
    }

    static void T_eff_passe_partout()
    {
        var s = Game(Eqp(new[] { "passe_partout_2" })); var t = Thief(s);
        Movement.ApproachGate(s, t, C(13, 24));
        Eq(BreakIn.NoisePreview(s, t, AtC(13, 24), 1), 4); Eq(BreakIn.NoisePreview(s, t, AtC(13, 24), 4), 1);
    }

    static void T_eff_porte_d_entree_et_ronde()
    {
        var s = Game(); var t = Put(Thief(s), C(12, 21));
        Movement.Move(s, t, P(C(12, 20)));
        Eq(t.Pos, C(12, 20)); Eq(s.Plan.HalfZone(t.Pos, t.Side), VillaPlan.Outside); False(s.RondeStarted);
        BreakIn.Work(s, t, AtC(12, 20), 4); s.Dice.Force(2);
        var ev = BreakIn.Open(s, t, AtC(12, 20));
        Eq(ev[0].Int("noise"), 1); Eq(s.Plan.HalfZone(t.Pos, t.Side), "h"); True(s.RondeStarted);
        Eq(Guard(s, "A").Heading, "nord_est"); Eq(Guard(s, "B").Heading, "sud_ouest");
        True(t.Seen); Eq(Guard(s, "B").ChaseId, t.Id);
    }

    static void T_eff_on_ne_force_que_sa_porte()
    {
        var s = Game(); var t = Put(Thief(s), C(12, 21));
        True(BreakIn.Work(s, t, AtC(12, 20), 1).Count == 0); True(BreakIn.Work(s, t, AtC(12, 21), 1).Count == 0);
    }

    static void T_eff_a_refaire()
    {
        var s = NoGuards(Game()); var t = Put(Thief(s), C(12, 21));
        Movement.Move(s, t, P(C(12, 20))); BreakIn.Work(s, t, AtC(12, 20), 3); BreakIn.Open(s, t, AtC(12, 20));
        Movement.Move(s, t, P(C(12, 19))); Eq(t.Pos, C(12, 19));
        TurnFlow.EndTurn(s); Movement.Move(s, t, P(C(12, 20)));
        Eq(Movement.StepCost(s, t.Pos, t.Side, C(12, 21)), -1);
    }

    // --- test_butin.gd ---
    static GameState Salon(string type) { var s = NoGuards(Game(null, Mb((type, new[] { C(17, 7) })))); Put(Thief(s), C(15, 7)); return s; }

    static void T_butin_devoile()
    {
        var s = Salon("secretaire"); var t = Thief(s); var f = s.Furniture[0];
        False(f.Revealed);
        var ev = Movement.Move(s, t, P(C(16, 7), C(16, 8)));
        True(f.Revealed); Eq(t.Pos, C(16, 7)); Eq(Of(ev, "reveal")[0].Str("kind"), "secretaire");
    }

    static void T_butin_s_eloigner_vide()
    {
        var s = Salon("coffre_fort"); var t = Thief(s); var f = s.Furniture[0];
        Movement.Move(s, t, P(C(16, 7))); False(f.Emptied);
        Movement.Move(s, t, P(C(15, 7))); True(f.Emptied);
        True(BreakIn.Work(s, t, Meuble(f.Id), 1).Count == 0);
    }

    static void T_butin_coffre_trois_tirages()
    {
        var s = Salon("coffre_fort"); var t = Thief(s); var f = s.Furniture[0];
        Movement.Move(s, t, P(C(16, 7))); BreakIn.Work(s, t, Meuble(f.Id), 5);
        s.Dice.Force(6, 6, 3, 4, 1, 2);
        var ev = BreakIn.Open(s, t, Meuble(f.Id));
        Eq(ev[0].Int("noise"), 3); Eq(Of(ev, "loot").Count, 3);
        SeqEq(t.Loot, new[] { "riviere_de_diamants", "portefeuille" }); True(f.Emptied);
    }

    static void T_butin_un_ou_deux_tirages()
    {
        foreach (var (type, n) in new[] { ("secretaire", 1), ("armoire", 2) })
        {
            var s = Salon(type); var t = Thief(s);
            Movement.Move(s, t, P(C(16, 7))); BreakIn.Work(s, t, Meuble(1), 5);
            s.Dice.Force(4, 1, 4, 2);
            Eq(Of(BreakIn.Open(s, t, Meuble(1)), "loot").Count, n, type);
        }
    }

    static void T_butin_rien_dans_un_fauteuil()
    {
        var s = Salon("fauteuil"); var t = Thief(s);
        Movement.Move(s, t, P(C(16, 7))); True(s.Furniture[0].Revealed); True(BreakIn.Work(s, t, Meuble(1), 1).Count == 0);
    }

    static void T_butin_gaz()
    {
        var s = Salon("secretaire"); var t = Thief(s);
        Movement.Move(s, t, P(C(16, 7))); BreakIn.Work(s, t, Meuble(1), 3);
        s.Dice.Force(1, 3); BreakIn.Open(s, t, Meuble(1));
        Eq(t.Ap, 0);
        TurnFlow.EndTurn(s); True(t.SkipsTurn); TurnFlow.EndTurn(s); True(t.SkipsTurn); TurnFlow.EndTurn(s); False(t.SkipsTurn);
    }

    static void T_butin_signal_d_alarme()
    {
        var s = Game(null, Mb(("secretaire", new[] { C(17, 7) }))); var t = Put(Thief(s), C(15, 7));
        Movement.Move(s, t, P(C(16, 7))); BreakIn.Work(s, t, Meuble(1), 4);
        s.Dice.Force(3, 3, 5, 5, 6);
        var ev = BreakIn.Open(s, t, Meuble(1));
        Eq(Of(ev, "alarm_bell")[0].RollAt("roll").Total, 16); True(s.Alarm); Eq(Guard(s, "A").Target, C(17, 7));
    }

    static void T_butin_passage_secret()
    {
        var s = Salon("secretaire"); var t = Thief(s);
        Movement.Move(s, t, P(C(16, 7))); BreakIn.Work(s, t, Meuble(1), 3);
        s.Dice.Force(3, 2); BreakIn.Open(s, t, Meuble(1));
        SeqEq(t.SecretPassages, new[] { 1 });
        TurnFlow.EndTurn(s);
        Eq(Movement.ExitWay(s, t), "passage"); Movement.Leave(s, t); Eq(t.Status, Status.Escaped);
    }

    // --- test_combat.gd ---
    static GameState FaceAFace(params string[] eq) { var s = Game(Eqp(eq)); Put(Thief(s), C(14, 12)); return s; }

    static void T_combat_matraque()
    {
        var s = FaceAFace("matraque"); var t = Thief(s); var a = Guard(s, "A");
        s.Dice.Force(4);
        var ev = Combat.Attack(s, t, a, "matraque");
        Eq(Of(ev, "strike")[0].Str("result"), "ko"); Eq(a.Status, Status.Ko); True(t.HasKnockedOut); Eq(t.Ap, 4);
        True(Combat.Attack(s, t, a, "matraque").Count == 0);
    }

    static void T_combat_garde_se_releve()
    {
        var s = NoGuards(FaceAFace("matraque"), "B"); var t = Thief(s); var a = Guard(s, "A");
        s.Dice.Force(4); Combat.Attack(s, t, a, "matraque");
        TurnFlow.EndTurn(s); Eq(a.Status, Status.Ko);
        TurnFlow.EndTurn(s); Eq(a.Status, Status.Ko);
        var ev = TurnFlow.EndTurn(s);
        Eq(a.Status, Status.Active); True(Of(ev, "recovers").Count > 0); True(s.Alarm);
    }

    static void T_combat_riposte_au_revolver()
    {
        var s = FaceAFace(); var t = Thief(s); var a = Guard(s, "A");
        s.Dice.Force(2, 4);
        var strikes = Of(Combat.Attack(s, t, a, "main_nue"), "strike");
        Eq(strikes.Count, 2); Eq(strikes[1].Str("mode"), "revolver"); Eq(t.Status, Status.Dead); True(s.Alarm);
    }

    static void T_combat_pare_balles()
    {
        var s = FaceAFace("pare_balles_2"); var t = Thief(s); var a = Guard(s, "A");
        s.Dice.Force(1, 6); Combat.Attack(s, t, a, "main_nue"); Eq(t.Status, Status.Dead);
        var s2 = FaceAFace("pare_balles_2"); var t2 = Thief(s2);
        s2.Dice.Force(1, 3);
        var ev = Combat.Attack(s2, t2, Guard(s2, "A"), "main_nue");
        Eq(Of(ev, "strike")[1].Int("value"), 1); Eq(t2.Status, Status.Ko);
    }

    static void T_combat_couteau_lance()
    {
        var s = Game(Eqp(new[] { "couteau" })); var t = Put(Thief(s), C(16, 12)); var a = Guard(s, "A");
        False(Combat.CanStrike(s, t, a, "couteau")); True(Combat.CanStrike(s, t, a, "couteau_lance"));
        s.Dice.Force(6, 1);
        var st = Of(Combat.Attack(s, t, a, "couteau_lance"), "strike")[0];
        Eq(st.Int("gap"), 2); Eq(st.Int("value"), 4); Eq(st.Str("result"), "ko");
    }

    static void T_combat_pas_a_travers_un_mur()
    {
        var s = Game(Eqp(new[] { "revolver" })); var t = Put(Thief(s), C(17, 12));
        False(Combat.CanStrike(s, t, Guard(s, "A"), "revolver"));
    }

    static void T_combat_entre_voleurs()
    {
        var s = NoGuards(Game(Eqp(new[] { "matraque" }, new string[0])));
        var t1 = Put(Thief(s, 0), C(5, 2)); var t2 = Put(Thief(s, 1), C(6, 2));
        t2.Loot = new List<string> { "bague", "portefeuille" };
        s.Dice.Force(1, 2, 5);
        Combat.Attack(s, t1, t2, "matraque");
        Eq(t2.Status, Status.Ko); SeqEq(t1.Loot, new[] { "bague", "portefeuille" }); Eq(t2.Loot.Count, 0); False(t1.HasKnockedOut);
    }

    static void T_combat_dormeur_ok_alarme()
    {
        var s = Game(Eqp(new[] { "matraque" }), Mb(("lit", new[] { C(17, 7), C(18, 7) }))); var t = Put(Thief(s), C(15, 7));
        Movement.Move(s, t, P(C(16, 7)));
        var sl = s.Sleepers()[0];
        s.Dice.Force(1); Combat.Attack(s, t, sl, "matraque");
        True(s.Alarm); True(sl.Awake);
    }

    static void T_combat_dormeur_reveille_par_le_bruit()
    {
        var s = NoGuards(Game(null, Mb(("lit", new[] { C(17, 7), C(18, 7) })))); var t = Put(Thief(s), C(14, 7));
        Movement.Move(s, t, P(C(15, 7), C(16, 7)));
        True(s.Sleepers()[0].Awake); True(s.Alarm);
    }

    static void T_combat_lit_cache()
    {
        var s = NoGuards(Game(null, Mb(("lit", new[] { C(19, 7), C(19, 8) })))); var t = Put(Thief(s), C(13, 7));
        Movement.Move(s, t, P(C(14, 7), C(15, 7), C(16, 7)));
        False(s.GetFurniture(1).Revealed); False(s.Alarm);
    }

    // --- test_partie.gd ---
    static void T_partie_receleur()
    {
        var s = Game(Eqp(new string[0], new string[0], new string[0]));
        foreach (var t in s.Thieves()) { t.Loot = new List<string> { "riviere_de_diamants", "lingot_d_or", "portefeuille" }; t.Status = Status.Escaped; }
        s.Thieves()[1].HasKnockedOut = true; s.Thieves()[2].HasKnockedOut = true; s.Thieves()[2].HasKilled = true;
        Eq(Fence.Of(s, s.Thieves()[0]).Total, 506000); Eq(Fence.Of(s, s.Thieves()[1]).Total, 106000); Eq(Fence.Of(s, s.Thieves()[2]).Total, 56000);
        Eq(Fence.Ranking(s)[0].Id, s.Thieves()[0].Id);
    }

    static void T_partie_arrete_ne_touche_rien()
    {
        var s = Game(); var t = Thief(s); t.Loot = new List<string> { "bague" }; t.Status = Status.Arrested; Eq(Fence.Of(s, t).Total, 0);
    }

    static void T_partie_six_cases_par_tour_de_table()
    {
        var s = Game(Eqp(new string[0], new string[0], new string[0]));
        s.Dice.Force(3); Guards.StartRonde(s, new List<Ev>());
        var a = Guard(s, "A");
        TurnFlow.EndTurn(s); Eq(a.Pos, C(15, 12));
        s.Dice.Force(6); TurnFlow.EndTurn(s); Eq(a.Pos, C(15, 12));
        var s2 = Game(Eqp(new string[0], new string[0], new string[0]));
        NoiseRules.Alarm(s2, C(16, 14), new List<Ev>()); TurnFlow.EndTurn(s2);
        Eq(Guard(s2, "A").Pos, C(16, 14));
    }

    static void T_partie_tour_de_role()
    {
        var s = Game(Eqp(new string[0], new string[0])); var first = s.CurrentThief;
        TurnFlow.EndTurn(s); True(s.CurrentThief != first);
        TurnFlow.EndTurn(s); Eq(s.CurrentThief, first); Eq(s.TableRound, 2);
    }

    static void T_partie_lever_du_jour()
    {
        var s = Game(Eqp(new string[0], new string[0]), null, 2);
        var inside = Put(Thief(s, 0), C(2, 2)); var street = Thief(s, 1);
        for (int i = 0; i < 4; i++) TurnFlow.EndTurn(s);
        True(s.Over); Eq(inside.Status, Status.Arrested); Eq(street.Status, Status.Escaped);
    }

    static void T_partie_brouillard()
    {
        var s = Game(); var t = Put(Thief(s), C(17, 12));
        False(Visibility.PawnsSeen(s, new[] { t }).Contains(Guard(s, "A")));
        Put(t, C(14, 17), 0);
        True(Visibility.PawnsSeen(s, new[] { t }).Contains(Guard(s, "B")));
    }

    static void T_partie_on_entend_un_garde()
    {
        var s = Game(); var t = Put(Thief(s), C(17, 12)); var a = Guard(s, "A"); a.MovedLastPhase = true;
        var heard = Visibility.GuardsHeard(s, new List<Pawn> { t });
        Eq(heard.Count, 1); Eq(heard[0].Id, a.Id);
        Put(t, C(22, 2)); True(Visibility.GuardsHeard(s, new List<Pawn> { t }).Count == 0);
    }

    static void T_partie_rejouer_a_l_identique()
    {
        var data = GameData.Load();
        var config = GameSetup.SoloConfig(data);
        config["voleurs"] = config.A("voleurs").Take(2).ToList();
        var state = GameSetup.NewGame(data, 2026, config);
        TurnFlow.StartGame(state);
        var cmds = new[]
        {
            Command.Gate(C(13, 24)), Command.Work(AtC(13, 24), 5), Command.EndTurn(), Command.Climb(C(0, 5)), Command.EndTurn(),
            Command.Work(AtC(13, 24), 3), Command.Open(AtC(13, 24)), Command.Move(P(C(13, 23), C(13, 22))), Command.EndTurn(),
            Command.Jump(C(1, 5)), Command.Move(P(C(2, 5), C(2, 6))), Command.EndTurn(),
        };
        foreach (var c in cmds) GameActions.Apply(state, c);
        True(state.Commands.Count >= 10, state.Commands.Count + " gestes");
        Eq(state.Thieves()[0].Pos, C(13, 22));
        var saved = SaveGame.ToJson(state);
        Eq(Program.Digest(SaveGame.FromJson(data, saved)), Program.Digest(state));
        Eq(SaveGame.FromJson(data, saved, 5).Commands.Count, 5);
    }

    static void T_partie_casse_en_solo()
    {
        var data = GameData.Load();
        var state = GameSetup.NewGame(data, 9, GameSetup.SoloConfig(data));
        Eq(state.Thieves().Count, 3); Eq(state.MaxRounds, 24);
        TurnFlow.StartGame(state);
        for (int i = 0; i < 72; i++) GameActions.Apply(state, Command.EndTurn());
        True(state.Over); Eq(Fence.BandScore(state).total, 0);
    }

    // --- test_options.gd ---
    static void T_opt_atteignables()
    {
        var s = NoGuards(Game()); var t = Put(Thief(s), C(5, 2));
        var reach = TurnOptions.Reachable(s, t);
        Eq(reach[C(6, 2)].Cost, 1); Eq(reach[C(11, 2)].Cost, 6); False(reach.ContainsKey(C(12, 2))); False(reach.ContainsKey(t.Pos));
        foreach (var kv in reach) { True(kv.Value.Path.Count <= kv.Value.Cost); Eq(kv.Value.Path.Last(), kv.Key); }
    }

    static void T_opt_chemin_joue()
    {
        var s = NoGuards(Game()); var t = Put(Thief(s), C(5, 2));
        var o = TurnOptions.Reachable(s, t)[C(8, 4)];
        GameActions.Apply(s, Command.Move(o.Path));
        Eq(t.Pos, C(8, 4)); Eq(t.Ap, 6 - o.Cost);
    }

    static void T_opt_porte_fermee()
    {
        var s = NoGuards(Game()); var door = C(13, 6); var t = Thief(s);
        Put(t, door, s.Plan.OpeningSide(door, "ouest"));
        var reach = TurnOptions.Reachable(s, t);
        True(reach.ContainsKey(C(12, 6))); False(reach.ContainsKey(C(14, 6)));
        var locks = TurnOptions.Locks(s, t);
        Eq(locks.Count, 1); Eq(locks[0].Kind, "porte_interieure"); Eq(locks[0].Target.Cell, door);
    }

    static void T_opt_depuis_la_rue()
    {
        var s = Game(); var t = Thief(s);
        Eq(t.Status, Status.Outside);
        SeqEq(TurnOptions.GateCells(s, t), new[] { C(13, 24), C(14, 24) });
        var walls = TurnOptions.ClimbCells(s, t);
        True(walls.Count > 40); foreach (var c in walls) True(s.Plan.IsWall(c));
        True(TurnOptions.Reachable(s, t).Count == 0);
        GameActions.Apply(s, Command.Climb(C(5, 0)));
        Eq(TurnOptions.JumpCells(s, t).Count, 0);
    }

    static void T_opt_adversaires()
    {
        var s = Game(Eqp(new[] { "matraque" })); var t = Put(Thief(s), C(12, 12));
        var att = TurnOptions.Attacks(s, t);
        Eq(att.Count, 1); Eq(att[0].id, Guard(s, "A").Id); True(att[0].modes.Contains("main_nue")); True(att[0].modes.Contains("matraque"));
        t.HasAttacked = true; True(TurnOptions.Attacks(s, t).Count == 0);
    }

    static void T_opt_sortie_par_le_mur()
    {
        var s = NoGuards(Game()); var t = Put(Thief(s), C(5, 0));
        True(TurnOptions.CanLeave(s, t));
        Put(t, C(5, 2)); False(TurnOptions.CanLeave(s, t)); True(TurnOptions.ClimbCells(s, t).Count == 0);
        Put(t, C(5, 1)); True(TurnOptions.ClimbCells(s, t).Contains(C(5, 0)));
    }

    // --- test_mise_en_place.gd ---
    static GameState Solo(long seed) { var d = GameData.Load(); return GameSetup.NewGame(d, seed, GameSetup.SoloConfig(d)); }

    static void T_mep_trente_six_meubles()
    {
        var s = Solo(3);
        Eq(s.Furniture.Count, 36);
        var count = new Dictionary<string, int>();
        foreach (var f in s.Furniture)
        {
            count[f.Type] = count.TryGetValue(f.Type, out var n) ? n + 1 : 1;
            int size = s.Data.Mobilier.O("types").O(f.Type).I("cases");
            Eq(f.Cells.Count, size, f.Type);
            foreach (var c in f.Cells) { True(s.Plan.IsRoom(c)); False(s.Plan.IsOpening(c)); }
            if (size == 2) { Eq(Hex.Distance(f.Cells[0], f.Cells[1]), 1); Eq(s.Plan.Char(f.Cells[0]), s.Plan.Char(f.Cells[1])); }
        }
        foreach (var type in s.Data.Mobilier.O("types").Keys) Eq(count.TryGetValue(type, out var n) ? n : 0, 6, type);
    }

    static void T_mep_meubles_jamais_voisins()
    {
        foreach (var seed in new[] { 1, 2, 3, 4 })
        {
            var s = Solo(seed);
            foreach (var f in s.Furniture) foreach (var g in s.Furniture)
                    if (f != g) foreach (var a in f.Cells) foreach (var b in g.Cells) True(Hex.Distance(a, b) > 1);
        }
    }

    static void T_mep_aucune_porte_obstruee()
    {
        var s = Solo(7);
        foreach (var c in s.Plan.Openings.Keys)
        {
            var free = new bool[2];
            foreach (var d in Hex.Directions) { var n = Hex.Step(c, d); if (s.Plan.Passable(c, n) && !s.FurnitureAt.ContainsKey(n)) free[s.Plan.OpeningSide(c, d)] = true; }
            True(free[0] && free[1], c.ToString());
        }
    }

    static void T_mep_meme_graine_meme_villa()
    {
        var a = Solo(11); var b = Solo(11); var c = Solo(12);
        bool same = true, differs = false;
        for (int i = 0; i < a.Furniture.Count; i++)
        {
            same &= a.Furniture[i].Type == b.Furniture[i].Type && a.Furniture[i].Cells.SequenceEqual(b.Furniture[i].Cells);
            differs |= !a.Furniture[i].Cells.SequenceEqual(c.Furniture[i].Cells);
        }
        True(same); True(differs);
    }

    static void T_mep_dormeurs_et_gardes()
    {
        var s = Solo(5);
        Eq(s.Sleepers().Count, 6);
        foreach (var sl in s.Sleepers()) { var bed = s.GetFurniture(sl.FurnitureId); Eq(bed.Type, "lit"); Eq(sl.Pos, bed.Head); }
        Eq(Guard(s, "A").Pos, C(13, 12)); Eq(Guard(s, "B").Pos, C(13, 18));
        foreach (var t in s.Thieves()) Eq(t.Status, Status.Outside);
    }

    static void T_mep_trois_points()
    {
        var d = GameData.Load();
        Eq(GameSetup.NewGame(d, 1, new JObj { ["voleurs"] = new List<object> { new JObj { ["equipement"] = new List<object> { "revolver", "matraque" } } } }), null);
        False(d.ValidEquipment(new List<string> { "pare_balles_1", "pare_balles_1" }));
        True(d.ValidEquipment(new List<string> { "chaussures_silencieuses", "pare_balles_1", "matraque" }));
        foreach (var k in d.Regles.O("tenues").Keys) True(d.ValidEquipment(d.Regles.O("tenues").O(k).A("equipement").Select(x => (string)x).ToList()), k);
    }

    static void T_mep_bande_et_tour_de_role()
    {
        var d = GameData.Load();
        var solo = GameSetup.SoloConfig(d);
        Eq(solo.A("voleurs").Count, d.Regles.O("solo").I("voleurs")); Eq(solo.I("tours"), d.Regles.O("solo").I("tours"));
        var hot = GameSetup.HotSeatConfig(d, new List<string> { "apache", "chatte", "apache" });
        Eq(hot.I("tours"), 0); Eq(((JObj)hot.A("voleurs")[2]).I("joueur"), 3); Eq(((JObj)hot.A("voleurs")[2]).S("nom"), "l'Apache 2");
    }
}
