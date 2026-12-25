using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FricFrac.View;
using UnityEngine;

namespace FricFrac.Ui
{
    /// L'écran de partie (portage de game_screen.gd) : il transforme clics et boutons en commandes
    /// GameActions, puis rejoue leurs événements (pas, dés, bruit, gardes) avant de redessiner ce que
    /// savent les voleurs du joueur. Aucune règle ici : ce qui est proposé vient de TurnOptions.
    ///
    /// Le brouillard et les pions visibles se décident sur ce qui est montré (Pieces.Display), avancé
    /// événement par événement, et non sur l'état final : un voleur poursuivi reste à l'écran tant que
    /// le garde n'est pas arrivé jusqu'à lui.
    public sealed class GameView : MonoBehaviour
    {
        static readonly Color FogColor = new Color(1, 1, 1, 1f);
        static readonly Color ReachColor = new Color(0.42f, 0.8f, 0.5f, 0.22f), EntryColor = new Color(0.98f, 0.76f, 0.3f, 0.5f);
        static readonly Color LockColor = new Color(0.45f, 0.66f, 1f, 0.5f), PathColor = new Color(1f, 0.92f, 0.66f, 0.55f);
        static readonly Color HoverColor = new Color(1, 1, 1, 0.24f), NoiseColor = new Color(1f, 0.55f, 0.2f);
        static readonly Color GuardRoomColor = new Color(0.9f, 0.18f, 0.12f, 0.13f), GuardLineColor = new Color(0.95f, 0.25f, 0.15f, 0.42f);
        static readonly Dictionary<string, string> OpeningNames = new Dictionary<string, string>
        { { "porte_interieure", "la porte" }, { "porte_exterieure", "la porte extérieure" }, { "fenetre", "la fenêtre" }, { "grille", "la grille" } };
        static readonly Dictionary<Status, string> StatusNames = new Dictionary<Status, string>
        { { Status.Ko, "assommé" }, { Status.Dead, "mort" }, { Status.Arrested, "pris" }, { Status.Escaped, "sorti" } };

        /// Accorde un participe ou un adjectif au voleur (la Chatte : prise, sortie, assommée…).
        static string Agree(Pawn p, string word) => p != null && p.Name.StartsWith("la ") && word != "" && !word.EndsWith("e") ? word + "e" : word;

        Main main;
        GameData data;
        public GameState State;
        Pieces pieces;
        Hud hud;
        CameraRig cam;
        Overlay overlay;
        VillaView villa;
        string mode = "solo";
        int players = 1;
        bool openBoard;
        long seed;
        int viewer;
        sealed class Memory { public HashSet<int> Furniture = new HashSet<int>(); public Dictionary<int, Cell> Ghosts = new Dictionary<int, Cell>(); }
        readonly Dictionary<int, Memory> memory = new Dictionary<int, Memory>();
        Dictionary<Cell, Reach> reach = new Dictionary<Cell, Reach>();
        readonly Dictionary<Cell, (string type, string hint)> entries = new Dictionary<Cell, (string, string)>();
        List<TurnOptions.Lock> locks = new List<TurnOptions.Lock>();
        readonly Dictionary<Cell, int> lockCells = new Dictionary<Cell, int>();
        Cell hovered = Cell.None;
        bool busy, paused;
        int breakLock = -1;
        int round;
        Vector3 pressAt;
        readonly List<Tag> tags = new List<Tag>();
        // Partie automatique (contrôles).
        int autoTurns, autoShots, autoActions;
        string autoFolder = "";
        System.Random autoRng = new System.Random(7);
        readonly HashSet<string> autoVisited = new HashSet<string>();

        public static GameView Create(Main main, StartChoice choice, long seed)
        {
            var go = new GameObject("Partie");
            go.transform.SetParent(main.transform, false);
            var g = go.AddComponent<GameView>();
            g.main = main;
            g.Begin(choice, seed);
            return g;
        }

        void Begin(StartChoice choice, long forcedSeed)
        {
            data = main.Data; hud = main.Hud; cam = main.Camera; overlay = main.Overlay; villa = main.Villa;
            autoTurns = int.TryParse(Main.Arg("auto"), out var n) ? n : 0;
            autoFolder = autoTurns > 0 ? Main.Arg("capture") : "";
            WireHud();
            hud.ShowGame(true); hud.HideEnd(); hud.ShowPause(false); hud.HidePass(); hud.ClearLog();
            if (choice.Resume && Resume()) { }
            else
            {
                mode = choice.Mode; players = Mathf.Clamp(choice.Players, 1, 6); openBoard = choice.Open;
                seed = forcedSeed >= 0 ? forcedSeed : mode == "jour" ? long.Parse(DateTime.Now.ToString("yyyyMMdd")) : UnityEngine.Random.Range(1, int.MaxValue);
                JObj config;
                if (mode == "tour_de_role")
                {
                    var keys = data.Regles.O("tenues").Keys.Where(k => !k.StartsWith("_")).ToList();
                    config = GameSetup.HotSeatConfig(data, Enumerable.Range(0, players).Select(i => keys[i % keys.Count]).ToList());
                }
                else config = GameSetup.SoloConfig(data);
                config["allure"] = Main.Arg("allure") != "" ? Main.Arg("allure") : View.Settings.Pace;
                if (Main.Has("talents") || View.Settings.Talents && autoTurns == 0) config["talents"] = true;
                // Essai : tours=N raccourcit la nuit (pour voir l'aube sans jouer 24 tours).
                if (Main.Arg("tours") != "") config["tours"] = double.Parse(Main.Arg("tours"));
                State = GameSetup.NewGame(data, seed, config);
                Setup();
                var title = mode == "solo" ? "Le casse, en solo" : mode == "jour" ? "Le casse du jour" : "Tour de rôle";
                var pace = State.Config.ContainsKey("allure") ? State.Config.S("allure") : "jeu";
                hud.AddLog($"<b>{title}</b> · graine {seed}" + (pace == "livret" ? " · gardes au pas du livret" : pace == "vive" ? " · gardes vifs" : "") + (Talents.On(State) ? " · talents" : ""));
                if (Talents.On(State)) hud.AddLog("<color=#c9a24a>Talents : la Chatte retombe toujours sur ses pattes, l'Apache frappe avec +1, le Gros bras force avec une case de bruit en moins.</color>");
                if (State.MaxRounds > 0) hud.AddLog($"Le jour se lève dans {State.MaxRounds} tours. Entrez par la grille ou par le mur.");
                StartCoroutine(Opening(TurnFlow.StartGame(State)));
            }
            if (Main.Arg("vitrine") != "") StartCoroutine(Showcase(Main.Arg("vitrine")));
        }

        void Setup()
        {
            pieces = Pieces.Create(transform, State);
            viewer = State.Thieves()[0].Player;
            round = 0;
            Sound.Music(State.Alarm ? "alerte" : "nuit");
            Sound.Ambience(true);
            SetMood(State.Alarm ? 1f : 0f);
            if (autoTurns > 0) Time.timeScale = AutoSpeed;
            if (autoTurns > 0 && Main.Has("chahut") && chaos == null) chaos = StartCoroutine(Chaos());
        }

        float AutoSpeed => Main.Arg("vitesse") != "" ? float.Parse(Main.Arg("vitesse"), System.Globalization.CultureInfo.InvariantCulture) : Main.Has("lent") ? 2f : 8f;

        Coroutine chaos;

        /// Essai de solidité (`chahut`) : pendant que le joueur automatique joue, un faux joueur impatient
        /// met en pause et reprend en pleine animation, saute les dés, ouvre l'aide, replie le carnet et
        /// fait tourner la caméra d'un voleur à l'autre. Chaque geste est noté dans le journal.
        IEnumerator Chaos()
        {
            var rng = new System.Random(1906);
            int count = 0;
            while (State != null)
            {
                yield return new WaitForSecondsRealtime(0.4f + (float)rng.NextDouble() * 1.1f);
                if (State == null || State.Over || hud.EndOpen) continue;
                int pick = rng.Next(6);
                count++;
                switch (pick)
                {
                    case 0:
                        SetPaused(true);
                        yield return new WaitForSecondsRealtime(0.3f + (float)rng.NextDouble() * 0.8f);
                        SetPaused(false);
                        Time.timeScale = AutoSpeed;
                        break;
                    case 1: hud.DiceSkip = true; break;
                    case 2: hud.ToggleHelp(); yield return new WaitForSecondsRealtime(0.5f); hud.ShowHelp(false); break;
                    case 3: hud.ToggleLog(); break;
                    case 4: FocusNextThief(); break;
                    case 5: if (pieces != null) cam.Shake(0.05f); break;
                }
                if (count % 50 == 0) Debug.Log($"FRICFRAC chahut : {count} gestes, occupé {busy}, en pause {paused}");
            }
        }

        IEnumerator Opening(List<Ev> events)
        {
            // Vue d'ensemble de la villa, puis la caméra descend vers la grille.
            cam.Snap(Geo.W(villa.Middle()), -18f, 1.6f, 34f);
            Refresh();
            busy = true;
            bool interactive = autoTurns == 0 && !Main.Has("vite") && Main.Arg("vitrine") == "" && Main.Arg("capture") == "";
            cam.SetHome(Geo.World(new Cell(13, 17)), 0f, 1.0f, 17f);
            if (interactive && View.Settings.Intro || Main.Has("intro"))
                yield return Intro();
            else
            {
                cam.Snap(Geo.W(villa.Middle()), -18f, 1.6f, 34f);
                yield return SweepHome(1.6f);
            }
            if (interactive && !PlayerPrefs.HasKey("aide_vue")) { PlayerPrefs.SetInt("aide_vue", 1); hud.ShowHelp(true); }
            yield return Play(events);
            AfterPlay();
        }

        /// Ouverture mise en scène : bandes de cinéma, la caméra tourne autour de la villa endormie, puis
        /// descend vers la grille où attend la bande. Un clic, Espace, Entrée ou Échap la passe.
        IEnumerator Intro()
        {
            hud.Cinema(true);
            var mid = Geo.W(villa.Middle());
            var gate = Geo.World(new Cell(13, 20));
            bool skip = false;
            float clock = 0f;
            int said = 0;
            string[] lines = {
                "Neuilly, une heure du matin.",
                "Une villa endormie, deux gardes en ronde, des coffres pleins.",
                "À la grille, trois voleurs attendent leur heure.",
            };
            float[] at = { 0.5f, 3.2f, 6.0f };
            const float orbit = 5.6f, descent = 2.6f, hold = 1.4f;
            yield return null;
            while (clock < orbit + descent + hold)
            {
                if (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Escape)) { skip = true; break; }
                clock += Mathf.Min(Time.unscaledDeltaTime, 0.05f) * Mathf.Max(Time.timeScale, 1f);
                if (said < lines.Length && clock >= at[said]) hud.Caption(lines[said++]);
                if (clock < orbit)
                {
                    float s = clock / orbit; float e = s * s * (3 - 2 * s);
                    cam.Snap(mid, Mathf.Lerp(-120f, -14f, e), Mathf.Lerp(1.45f, 1.25f, e), Mathf.Lerp(38f, 30f, e));
                }
                else
                {
                    float s = Mathf.Clamp01((clock - orbit) / descent); float e = s * s * (3 - 2 * s);
                    cam.Snap(Vector3.Lerp(mid, gate, e), Mathf.Lerp(-14f, 0f, e), Mathf.Lerp(1.25f, 0.85f, e), Mathf.Lerp(30f, 10f, e));
                }
                yield return null;
            }
            hud.Caption("");
            hud.Cinema(false);
            if (skip) { yield return null; cam.GoHome(); yield break; }
            yield return SweepHome(1.1f);
        }

        IEnumerator SweepHome(float time)
        {
            float a0 = cam.Angle, t0 = cam.Tilt, z0 = cam.Zoom; var p0 = cam.Target;
            var goal = Geo.World(new Cell(13, 20));
            for (float t = 0; t <= 1f; t += Mathf.Min(Time.unscaledDeltaTime, 0.05f) / time)
            {
                float s = t * t * (3 - 2 * t);
                cam.Snap(Vector3.Lerp(p0, goal, s), Mathf.Lerp(a0, 0f, s), Mathf.Lerp(t0, 1.0f, s), Mathf.Lerp(z0, 17f, s));
                yield return null;
            }
            cam.GoHome();
        }

        void WireHud()
        {
            hud.EndTurn = EndTurn;
            hud.ActionPressed = OnAction;
            hud.ActionHovered = a => { if (a != null && a.Hint != "") hud.SetHint(a.Hint); else hud.SetHint(DefaultHint()); };
            hud.BreakChanged = OnBreakChanged;
            hud.BreakConfirm = (p, open) => StartCoroutine(BreakConfirmed(p, open));
            hud.BreakCancel = CancelBreak;
            hud.Ready = () => { hud.HidePass(); };
            hud.Replay = () => main.StartGame(new StartChoice { Mode = mode, Players = players, Open = openBoard }, mode == "jour" ? seed : -1);
            hud.ToMenu = () => { SetPaused(false); main.ShowMenu(); };
            hud.Resume = () => SetPaused(false);
            hud.Quit = main.QuitGame;
            hud.CardPressed = id => Focus(State.GetPawn(id));
        }

        // --- Gestes du joueur ---

        void Update()
        {
            if (State == null) return;
            if (pieces != null) villa.ClearTrees(pieces.Nodes.Values.Where(n => n.gameObject.activeSelf).Select(n => n.position));
            if (Input.GetKeyDown(KeyCode.Escape)) Escape();
            if (Input.GetKeyDown(KeyCode.F1)) hud.ToggleHelp();
            if (Input.GetKeyDown(KeyCode.L) && !paused) hud.ToggleLog();
            bool fast = Input.GetKey(KeyCode.Space) && !paused;
            if (autoTurns == 0) Time.timeScale = paused ? 0f : fast && busy ? 3f : 1f;
            if (busy && (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space))) hud.DiceSkip = true;
            var mouse = Input.mousePosition;
            bool onUi = hud.PointerOver(mouse);
            cam.PointerOnUi = onUi;
            cam.InputOn = !paused && !hud.PassOpen && !hud.EndOpen;
            UpdateTags();
            if (State.Over || busy || paused || hud.PassOpen || autoTurns > 0) return;
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) { EndTurn(); return; }
            for (int k = 0; k < 9; k++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + k) || Input.GetKeyDown(KeyCode.Keypad1 + k)) { hud.PressAction(k); return; }
            if (Input.GetKeyDown(KeyCode.Tab)) FocusNextThief();
            if (breakLock >= 0)
            {
                if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) hud.NudgeBreak(-1);
                if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) hud.NudgeBreak(1);
            }
            Hover(onUi ? Cell.None : CellUnder(mouse));
            if (onUi) return;
            if (Input.GetMouseButtonDown(0)) pressAt = mouse;
            if (Input.GetMouseButtonUp(0) && (mouse - pressAt).magnitude < 6f) Click(CellUnder(mouse));
            if (Input.GetMouseButtonUp(1) && breakLock >= 0) CancelBreak();
        }

        int tabCursor = -1;

        /// Tab : la caméra passe d'un voleur encore dans la partie au suivant (le voleur actif d'abord).
        void FocusNextThief()
        {
            var list = State.Thieves().Where(p => p.Status != Status.Arrested && p.Status != Status.Escaped && p.Status != Status.Dead).ToList();
            if (list.Count == 0) return;
            tabCursor = (tabCursor + 1) % list.Count;
            Focus(list[tabCursor]);
        }

        void Escape()
        {
            if (hud.HelpOpen) { hud.ShowHelp(false); return; }
            if (breakLock >= 0) { CancelBreak(); return; }
            if (!State.Over && !hud.PassOpen) SetPaused(!paused);
        }

        void SetPaused(bool on)
        {
            paused = on;
            Time.timeScale = on ? 0f : 1f;
            hud.ShowPause(on);
        }

        Cell CellUnder(Vector3 screen)
        {
            // Le mur d'enceinte et la grille se visent à leur hauteur : leur marque dorée est sur le faîte,
            // et le sol derrière tomberait sur la case du jardin.
            if (cam.Ground(screen, VillaView.EnclosureHeight, out var top))
            {
                var pt = Geo.Plan(top); var ct = Geo.CellAt(pt);
                var (tw, th) = State.Plan.Size;
                if (ct.X >= 0 && ct.Y >= 0 && ct.X < tw && ct.Y < th && (Geo.Center(ct) - pt).magnitude <= 0.62f
                    && (State.Plan.IsWall(ct) || State.Plan.IsGate(ct))) return ct;
            }
            if (!cam.Ground(screen, 0f, out var hit)) return Cell.None;
            var p = Geo.Plan(hit);
            var c = Geo.CellAt(p);
            var (w, h) = State.Plan.Size;
            if (c.X < 0 || c.Y < 0 || c.X >= w || c.Y >= h || (Geo.Center(c) - p).magnitude > 0.62f) return Cell.None;
            return c;
        }

        void Hover(Cell c)
        {
            if (c == hovered) return;
            hovered = c;
            var thief = State.CurrentThief;
            overlay.Clear(Overlay.Path); overlay.Clear(Overlay.Noise);
            if (c == Cell.None || thief == null) { overlay.Clear(Overlay.Hover); hud.SetHint(DefaultHint()); return; }
            overlay.Paint(Overlay.Hover, new Dictionary<Cell, Color> { { c, HoverColor } });
            if (reach.TryGetValue(c, out var option))
            {
                overlay.Paint(Overlay.Path, option.Path.ToDictionary(p => p, _ => PathColor));
                int radius = Movement.IsSilent(State, thief) ? 0 : thief.Moved + option.Path.Count;
                PaintNoise(c, radius);
                var text = $"Marcher : {Ui.Points(option.Cost)}";
                text += radius == 0 ? " · sans bruit (chaussures silencieuses)" : $" · bruit des pas à {Ui.Cells(radius)}";
                hud.SetHint(text + HeardWarning(c, radius));
            }
            else if (entries.TryGetValue(c, out var e)) hud.SetHint(e.hint);
            else if (lockCells.TryGetValue(c, out var i)) hud.SetHint($"Forcer {LockName(locks[i])} : choisir les points à y passer");
            else hud.SetHint(DefaultHint());
        }

        void Click(Cell c)
        {
            if (c == Cell.None || breakLock >= 0) return;
            if (reach.TryGetValue(c, out var option)) Send(Command.Move(new List<Cell>(option.Path)));
            else if (entries.TryGetValue(c, out var e))
                Send(e.type == "gate" ? Command.Gate(c) : e.type == "climb" ? Command.Climb(c) : Command.Jump(c));
            else if (lockCells.TryGetValue(c, out var i)) OpenLock(i);
            else Sound.Play("tiroir", -24f, 0.3f);
        }

        void OnAction(ActionInfo a)
        {
            if (busy) return;
            switch (a.Kind)
            {
                case "lock": OpenLock(a.Index); break;
                case "attack": CancelBreak(); Send(Command.Attack(a.Id, a.Mode)); break;
                case "leave": CancelBreak(); Send(Command.Leave()); break;
                case "end": EndTurn(); break;
                case "focus": Focus(State.CurrentThief); break;
            }
        }

        void EndTurn()
        {
            if (State == null || State.Over || busy) return;
            CancelBreak();
            Send(Command.EndTurn());
        }

        /// Envoie une commande au moteur et rejoue ce qu'elle a produit.
        void Send(Command command)
        {
            if (busy || State == null || State.Over) return;
            var events = GameActions.Apply(State, command);
            if (events.Count == 0 && command.Type != "end_turn")
            {
                if (autoTurns > 0) Debug.Log($"FRICFRAC geste refusé : {command.Type} par {State.CurrentThief?.Name} en {State.CurrentThief?.Pos} ({State.CurrentThief?.Ap} PA)");
                hud.Toast("Geste impossible"); AutoNext(); return;
            }
            StartCoroutine(PlayThenRefresh(events));
        }

        IEnumerator PlayThenRefresh(List<Ev> events)
        {
            yield return Play(events);
            AfterPlay();
        }

        void AfterPlay()
        {
            Refresh();
            Autosave();
            AutoNext();
        }

        // --- Effraction ---

        void OpenLock(int index)
        {
            if (busy || index < 0 || index >= locks.Count) return;
            var thief = State.CurrentThief;
            var l = locks[index];
            breakLock = index;
            var title = $"Forcer {LockName(l)}";
            if (l.Worked > 0) title += $" ({Ui.Points(l.Worked)} déjà)";
            hud.OpenBreakIn(title, thief.Ap, Mathf.Min(thief.Ap, 3), l.Worked > 0);
            OnBreakChanged(Mathf.Min(thief.Ap, 3));
        }

        void OnBreakChanged(int points)
        {
            if (breakLock < 0) return;
            var thief = State.CurrentThief;
            var l = locks[breakLock];
            int total = l.Worked + points;
            if (total <= 0) { hud.SetBreakText("Passez au moins un point sur la serrure.", false, false); return; }
            int noise = BreakIn.NoisePreview(State, thief, l.Target, points);
            int column = BreakIn.ColumnFor(State, thief, total);
            var text = $"{Ui.Points(points)} · colonne {column} du tableau · " + (noise == 0 ? "sans bruit" : $"bruit à {Ui.Cells(noise)}");
            text += column >= data.Effraction.I("tours_max") ? "\nAu-delà, plus rien ne change." : "\nPlus vous y passez de temps, moins vous faites de bruit.";
            var cell = LockCenter(l);
            PaintNoise(cell, noise);
            hud.SetBreakText(text + HeardWarning(cell, noise), true, points > 0);
        }

        IEnumerator BreakConfirmed(int points, bool openNow)
        {
            if (breakLock < 0 || busy) yield break;
            var l = locks[breakLock];
            hud.CloseBreakIn();
            breakLock = -1;
            overlay.Clear(Overlay.Noise);
            var events = new List<Ev>();
            if (points > 0) events.AddRange(GameActions.Apply(State, Command.Work(l.Target, points)));
            if (openNow) events.AddRange(GameActions.Apply(State, Command.Open(l.Target)));
            yield return Play(events);
            AfterPlay();
        }

        void CancelBreak()
        {
            if (breakLock < 0) return;
            hud.CloseBreakIn();
            breakLock = -1;
            overlay.Clear(Overlay.Noise);
        }

        string LockName(TurnOptions.Lock l) =>
            l.Target.IsFurniture ? The(FurnitureName(State.GetFurniture(l.Target.Furniture))) : OpeningNames.TryGetValue(l.Kind, out var n) ? n : "la serrure";

        Cell LockCenter(TurnOptions.Lock l) => l.Target.IsFurniture ? State.GetFurniture(l.Target.Furniture).Head : l.Target.Cell;

        // --- Ce que voit le joueur ---

        /// Redessine tout d'après l'état : pions, brouillard, options du tour, fiches, horloge.
        void Refresh()
        {
            if (State == null) return;
            pieces.Current = State.CurrentThief?.Id ?? -1;
            pieces.SyncAll();
            UpdateFog();
            UpdateOptions();
            UpdateCards();
            UpdateClock();
            hovered = Cell.None;
        }

        List<Pawn> ViewerThieves() => State.Thieves().Where(t => t.Player == viewer).ToList();

        Memory MemoryOf(int player)
        {
            if (!memory.TryGetValue(player, out var m)) memory[player] = m = new Memory();
            return m;
        }

        /// Pièces que voient les voleurs du joueur, d'après leur place montrée.
        HashSet<string> Zones()
        {
            var zones = new HashSet<string>();
            var plan = State.Plan;
            foreach (var t in ViewerThieves())
            {
                var d = pieces.Display[t.Id];
                if (d.Status != Status.Active) continue;
                if (plan.IsOpening(d.Pos)) { zones.Add(plan.HalfZone(d.Pos, 0)); zones.Add(plan.HalfZone(d.Pos, 1)); }
                else if (plan.IsEnclosure(d.Pos)) zones.Add(VillaPlan.Outside);
                else zones.Add(plan.Zone(d.Pos));
            }
            return zones;
        }

        bool CellSeen(Cell c, HashSet<string> zones)
        {
            if (openBoard) return true;
            var plan = State.Plan;
            if (plan.IsOpening(c)) return zones.Contains(plan.HalfZone(c, 0)) || zones.Contains(plan.HalfZone(c, 1));
            if (plan.IsEnclosure(c)) return zones.Contains(VillaPlan.Outside);
            return zones.Contains(plan.Zone(c));
        }

        /// Pièces où se tient un pion montré (un voleur dans une ouverture : son côté seulement).
        List<string> ShownZones(Pawn p)
        {
            var d = pieces.Display[p.Id];
            var plan = State.Plan;
            var r = new List<string>();
            if (!d.OnBoard || d.Pos == Cell.None) return r;
            if (plan.IsOpening(d.Pos))
            {
                if (p.IsThief && d.Side >= 0) { r.Add(plan.HalfZone(d.Pos, d.Side)); return r; }
                r.Add(plan.HalfZone(d.Pos, 0)); r.Add(plan.HalfZone(d.Pos, 1));
                return r;
            }
            var z = plan.Zone(d.Pos);
            if (z != "") r.Add(z);
            return r;
        }

        bool PawnSeen(Pawn p, HashSet<string> zones)
        {
            if (p.IsSleeper && !State.GetFurniture(p.FurnitureId).Revealed) return false;
            return ShownZones(p).Any(zones.Contains);
        }

        /// Brouillard, pions vus ou entendus, silhouettes des gardes perdus de vue, pièce où un garde voit.
        void UpdateFog()
        {
            var zones = Zones();
            var mem = MemoryOf(viewer);
            var fog = new Dictionary<Cell, Color>();
            if (!openBoard)
                foreach (var c in State.Plan.Cells()) if (!CellSeen(c, zones)) fog[c] = FogColor;
            overlay.Paint(Overlay.Fog, fog);
            foreach (var f in State.Furniture)
            {
                if (zones.Contains(State.Plan.Zone(f.Head))) mem.Furniture.Add(f.Id);
                pieces.SetFurnitureVisible(f, openBoard || mem.Furniture.Contains(f.Id));
            }
            var rules = data.Regles.O("gardes");
            var guardCells = new Dictionary<Cell, Color>();
            foreach (var p in State.Pawns)
            {
                var d = pieces.Display[p.Id];
                bool shown = openBoard || PawnSeen(p, zones) || (p.IsThief && (p.Player == viewer || d.Status == Status.Outside));
                pieces.SetVisible(p, shown);
                if (!p.IsGuard) continue;
                if (shown && d.OnBoard)
                {
                    mem.Ghosts[p.Id] = d.Pos;
                    pieces.ShowGhost(p.Id, d.Pos, false);
                    if (d.Status == Status.Active) GuardWatch(p, guardCells);
                }
                else
                {
                    // Entendu marcher : à 6 cases, 12 s'il court.
                    int heard = p.Alerted ? rules.I("ecoute_voleurs_alerte") : rules.I("ecoute_voleurs");
                    bool hears = d.Status == Status.Active && p.MovedLastPhase && ViewerThieves().Any(t =>
                        pieces.Display[t.Id].Status == Status.Active && Hex.Distance(pieces.Display[t.Id].Pos, d.Pos) <= heard);
                    if (hears) mem.Ghosts[p.Id] = d.Pos;
                    var known = mem.Ghosts.TryGetValue(p.Id, out var k) ? k : Cell.None;
                    pieces.ShowGhost(p.Id, known, known != Cell.None && d.Status == Status.Active);
                }
            }
            overlay.Paint(Overlay.Guard, guardCells);
        }

        /// Pièce que voit un garde, et la ligne droite de sa ronde jusqu'au prochain obstacle.
        void GuardWatch(Pawn g, Dictionary<Cell, Color> cells)
        {
            var zones = ShownZones(g);
            foreach (var c in State.Plan.Cells()) if (zones.Contains(State.Plan.Zone(c)) && !cells.ContainsKey(c)) cells[c] = GuardRoomColor;
            if (g.Heading == "" || g.Alerted) return;
            var at = pieces.Display[g.Id].Pos;
            for (int i = 0; i < 14; i++)
            {
                var next = Hex.Step(at, g.Heading);
                if (!Guards.CanWalk(State, at, next, false, Cell.None)) break;
                cells[next] = GuardLineColor;
                at = next;
            }
        }

        void UpdateOptions()
        {
            reach = new Dictionary<Cell, Reach>(); entries.Clear(); locks = new List<TurnOptions.Lock>(); lockCells.Clear();
            var thief = State.CurrentThief;
            var list = new List<ActionInfo>();
            if (thief == null || State.Over) { overlay.Clear(Overlay.Reach); overlay.Clear(Overlay.Marks); hud.SetActions(list); return; }
            reach = TurnOptions.Reachable(State, thief);
            foreach (var c in TurnOptions.GateCells(State, thief)) entries[c] = ("gate", State.GateOpen && State.GateStaysOpen ? $"Passer la grille déjà forcée : {Ui.Points(data.Cost("grille"))}" : $"Se présenter devant la grille : {Ui.Points(data.Cost("grille"))}, puis la forcer (elle restera ouverte pour la bande)");
            foreach (var c in TurnOptions.ClimbCells(State, thief)) entries[c] = ("climb", "Monter sur le mur d'enceinte : le tour s'achève là-haut");
            foreach (var c in TurnOptions.JumpCells(State, thief)) entries[c] = ("jump", $"Sauter dans le jardin : {Ui.Points(data.Cost("saut"))}, un dé pour la réception");
            locks = TurnOptions.Locks(State, thief);
            var cells = new Dictionary<Cell, Color>();
            foreach (var c in reach.Keys) cells[c] = ReachColor;
            var marks = new Dictionary<Cell, Color>();
            // Le mur d'enceinte : une marque dorée sur son faîte plutôt qu'une case au sol, cachée par le mur.
            foreach (var c in entries.Keys) if (State.Plan.IsWall(c)) marks[c] = new Color(1f, 0.8f, 0.35f, 0.85f); else cells[c] = EntryColor;
            overlay.Paint(Overlay.Marks, marks);
            for (int i = 0; i < locks.Count; i++)
            {
                var l = locks[i];
                if (l.Target.IsFurniture) foreach (var c in State.GetFurniture(l.Target.Furniture).Cells) { lockCells[c] = i; cells[c] = LockColor; }
                else { lockCells[l.Target.Cell] = i; cells[l.Target.Cell] = LockColor; }
                list.Add(new ActionInfo { Label = $"Forcer {LockName(l)}", Kind = "lock", Index = i, Hint = "Choisir les points à passer sur la serrure : plus on y passe de temps, moins on fait de bruit." });
            }
            foreach (var (id, modes) in TurnOptions.Attacks(State, thief))
            {
                var target = State.GetPawn(id);
                if (target.IsThief && target.Player == thief.Player) continue;
                if (!openBoard && !pieces.IsVisible(id)) continue;
                foreach (var m in modes)
                    list.Add(new ActionInfo { Label = $"Attaquer {PawnName(target)} ({data.Combat.O("modes").O(m).S("nom")})", Kind = "attack", Id = id, Mode = m, Hint = AttackHint(m) });
            }
            if (TurnOptions.CanLeave(State, thief))
                list.Add(new ActionInfo { Label = "Quitter la propriété", Kind = "leave", Hint = $"Sortir avec le butin ({Ui.Points(data.Cost("sortie"))}) : ce voleur a fini son casse." });
            list.Add(new ActionInfo { Label = "Fin du tour", Kind = "end", Hint = "Passer la main : les gardes avancent pendant ce temps." });
            overlay.Paint(Overlay.Reach, cells);
            hud.SetActions(list);
            hud.SetActionsEnabled(!busy);
            hud.SetHint(DefaultHint());
        }

        string AttackHint(string mode)
        {
            var col = data.Combat.O("resultats").A(data.Combat.O("modes").O(mode).S("colonne"));
            int ko = col.Count(x => (string)x == "ko"), kill = col.Count(x => (string)x == "tue");
            var t = $"Un dé : {ko} chance{(ko > 1 ? "s" : "")} sur 6 d'assommer";
            if (kill > 0) t += $", {kill} de tuer (la police vous le fera payer)";
            return t + ". La cible riposte si elle tient debout.";
        }

        /// Nombre d'objets que chaque voleur portait au dernier affichage des fiches (les règles vident
        /// le butin au moment de l'arrestation, avant que l'écran ne la montre).
        readonly Dictionary<int, int> carried = new Dictionary<int, int>();

        void UpdateCards()
        {
            var list = new List<CardInfo>();
            var current = State.CurrentThief;
            foreach (var t in State.Thieves())
            {
                carried[t.Id] = t.Loot.Count;
                if (mode == "tour_de_role" && t.Player != viewer && t != current) { }
                var gear = string.Join(", ", t.Equipment.Select(i => data.Item(i).S("nom")));
                var status = Agree(t, StatusNames.TryGetValue(t.Status, out var s) ? s : "");
                if (status == "" && t.SkipsTurn) status = "passe son tour";
                if (status == "" && t.Status == Status.Outside) status = "";
                list.Add(new CardInfo
                {
                    Id = t.Id, Name = mode == "tour_de_role" ? $"J{t.Player} · {t.Name}" : t.Name, Status = status, Ap = t.Ap,
                    ApMax = t == current ? data.Regles.I("points_action") : 0, Equipment = gear, Loot = LootText(t), Current = t == current, Color = pieces.ColorOf(t),
                });
            }
            hud.SetCards(list);
        }

        void UpdateClock()
        {
            var text = $"Tour {State.TableRound}";
            if (State.MaxRounds > 0)
            {
                int r = Mathf.Min(State.TableRound, State.MaxRounds);
                int minutes = 60 + (r - 1) * 10;
                text = $"Tour {r} / {State.MaxRounds} · {minutes / 60} h {minutes % 60:00}";
            }
            hud.SetClock(text, State.Alarm);
        }

        string DefaultHint()
        {
            var thief = State?.CurrentThief;
            if (thief == null) return "";
            if (thief.SkipsTurn) return $"{Cap(thief.Name)} passe son tour.";
            if (thief.Status == Status.Outside) return $"{Cap(thief.Name)} attend dans la rue : cliquez la grille ou une case du mur d'enceinte.";
            if (thief.Ap <= 0) return $"{Cap(thief.Name)} n'a plus de points · Entrée : fin du tour.";
            return $"{Cap(thief.Name)} : {Ui.Points(thief.Ap)}. Cliquez une case éclairée · Entrée : fin du tour.";
        }

        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);

        void PaintNoise(Cell center, int radius, float strength = 1f)
        {
            if (radius <= 0) { overlay.Clear(Overlay.Noise); return; }
            var cells = new Dictionary<Cell, Color>();
            foreach (var c in State.Plan.Cells())
            {
                int d = Hex.Distance(c, center);
                if (d > radius) continue;
                var col = NoiseColor;
                col.a = (0.4f - 0.22f * d / Mathf.Max(radius, 1)) * strength;
                cells[c] = col;
            }
            overlay.Paint(Overlay.Noise, cells);
        }

        /// Un garde visible du joueur entendrait-il ce bruit ? On ne prévient que pour ce que l'on voit.
        string HeardWarning(Cell center, int radius)
        {
            if (radius <= 0) return "";
            foreach (var g in State.Guards())
                if (g.Status == Status.Active && (openBoard || pieces.IsVisible(g.Id)) && Hex.Distance(g.Pos, center) <= radius)
                    return "\n<color=#e0644c>Un garde l'entendrait : alerte !</color>";
            return "";
        }

        void Focus(Pawn p, float time = 0.5f)
        {
            if (p == null || pieces == null) return;
            var goal = p.Status != Status.Escaped && p.Status != Status.Arrested ? pieces.PositionOf(p.Id) : Geo.W(villa.Middle());
            // Voleur dans la rue ou sur le mur : on cadre aussi la villa, plutôt que la chaussée d'en face.
            if (p.Status == Status.Outside) goal = Vector3.Lerp(goal, Geo.World(new Cell(13, 13)), 0.4f);
            cam.Focus(goal, time);
        }

        void UpdateTags()
        {
            tags.Clear();
            if (pieces != null && !paused && !hud.EndOpen)
            {
                foreach (var f in State.Furniture)
                {
                    if (!f.Revealed || !pieces.FurnitureNodes[f.Id].gameObject.activeSelf) continue;
                    var at = pieces.FurnitureNodes[f.Id].position + Vector3.up * 1.55f;
                    bool empty = f.Emptied || f.Forced;
                    if (empty && !State.HasLoot(f.Type) && false) continue;
                    tags.Add(new Tag { World = at, Text = FurnitureName(f) + (empty ? " (vide)" : ""), Color = empty ? Ui.Dim : State.HasLoot(f.Type) ? Ui.Accent : Ui.Ink });
                }
            }
            hud.SetTags(tags);
        }

        // --- Le film des événements ---

        /// Rejoue les événements d'un geste, dans l'ordre, en les attendant un à un.
        IEnumerator Play(List<Ev> events)
        {
            busy = true;
            hud.SetActionsEnabled(false);
            overlay.Clear(Overlay.Path); overlay.Clear(Overlay.Hover); overlay.Clear(Overlay.Noise);
            overlay.Clear(Overlay.Reach); overlay.Clear(Overlay.Marks);
            int stepping = -1;
            foreach (var e in events)
            {
                int guardId = e.Type == "guard_move" ? e.Int("id") : -1;
                if (stepping >= 0 && guardId != stepping) Sound.StopSteps(1000 + stepping);
                stepping = guardId;
                if (closeUp && (e.Type == "guard_move" || e.Type == "turn" || e.Type == "ronde" || e.Type == "house")) EndCloseUp();
                yield return PlayEvent(e);
            }
            EndCloseUp();
            Sound.StopAllSteps();
            busy = false;
        }

        // --- Gros plans : la caméra s'approche pendant une effraction ou un combat, puis revient ---

        bool closeUp; Vector3 closeUpTarget; float closeUpZoom;

        void CloseUp(Vector3 at)
        {
            if (Main.Has("sans_gros_plans") || !Main.Has("gros_plans") && !View.Settings.CloseUps) return;
            if (!closeUp) { closeUp = true; closeUpTarget = cam.Target; closeUpZoom = cam.Zoom; }
            cam.Focus(at, 0.45f, Mathf.Min(closeUpZoom, 9f));
        }

        void EndCloseUp()
        {
            if (!closeUp) return;
            closeUp = false;
            cam.Focus(closeUpTarget, 0.55f, closeUpZoom);
        }

        Pawn PawnOf(Ev e) => e.Has("id") ? State.GetPawn(e.Int("id")) : null;

        IEnumerator PlayEvent(Ev e)
        {
            var p = PawnOf(e);
            switch (e.Type)
            {
                case "turn": yield return OnTurn(p, e); break;
                case "move":
                {
                    Sound.StartSteps(p.Id, "pas_voleur", Movement.IsSilent(State, p) ? -10f : -2f);
                    var path = (List<Cell>)e["path"];
                    yield return pieces.Walk(p, e.CellAt("from"), path, _ => UpdateFog());
                    Sound.StopSteps(p.Id);
                    pieces.SetShown(p.Id, path[path.Count - 1], e.Int("side"));
                    UpdateFog();
                    break;
                }
                case "climb":
                    hud.AddLog($"{Cap(p.Name)} grimpe sur le mur.");
                    Sound.Play("escalade");
                    pieces.SetStatus(p.Id, Status.Active);
                    yield return pieces.Hop(p, pieces.CellSpot(e.CellAt("to")), 0.4f);
                    pieces.SetShown(p.Id, e.CellAt("to"), -1);
                    UpdateFog();
                    break;
                case "jump":
                    Sound.Play("saut");
                    yield return pieces.Hop(p, pieces.CellSpot(e.CellAt("to")), 0.5f);
                    pieces.SetShown(p.Id, e.CellAt("to"), -1);
                    UpdateFog();
                    break;
                case "landing":
                {
                    bool ok = e.Str("result") == "ok";
                    bool cat = e.Has("talent") && e["talent"] is bool tb && tb;
                    yield return hud.ShowDice(e.RollAt("roll").Faces, $"{Cap(p.Name)} saute", cat ? "Elle retombe sur ses pattes (talent)" : ok ? "Réception sans mal" : "Mauvaise chute : sonné deux tours");
                    hud.AddLog($"{Cap(p.Name)} saute dans le jardin{(ok ? "" : " et se fait mal")}.");
                    Advise("jardin", "Les cases éclairées sont à votre portée : une case, un point d'action. Approchez-vous d'une porte ou d'une fenêtre de la villa pour la forcer.");
                    break;
                }
                case "gate":
                {
                    bool through = e.Has("open") && e["open"] is bool ob && ob;
                    hud.AddLog(through ? $"{Cap(p.Name)} passe la grille, déjà forcée." : $"{Cap(p.Name)} se présente devant la grille.");
                    Sound.Play("grille", -6f);
                    pieces.SetStatus(p.Id, Status.Active);
                    int gside = through ? 1 : 0;
                    yield return pieces.Hop(p, pieces.CellSpot(e.CellAt("to"), gside), 0.15f);
                    pieces.SetShown(p.Id, e.CellAt("to"), gside);
                    UpdateFog();
                    break;
                }
                case "leave":
                    hud.AddLog($"<color=#d9a441>{Cap(p.Name)} quitte la propriété avec son butin.</color>");
                    hud.Banner($"{Cap(p.Name)} est {Agree(p, "sorti")}", Ui.Accent);
                    Sound.Play("butin", -4f);
                    yield return new WaitForSeconds(0.6f);
                    pieces.SetStatus(p.Id, Status.Escaped);
                    pieces.Place(p);
                    UpdateFog();
                    break;
                case "reveal":
                {
                    var f = State.GetFurniture(e.Int("furniture"));
                    MemoryOf(viewer).Furniture.Add(f.Id);
                    pieces.Dress(f);
                    pieces.SetFurnitureVisible(f, true);
                    hud.AddLog($"{Cap(p.Name)} découvre {A(FurnitureName(f))}.");
                    Sound.Play("tiroir", -10f);
                    yield return new WaitForSeconds(0.3f);
                    break;
                }
                case "emptied": pieces.Dress(State.GetFurniture(e.Int("furniture"))); break;
                case "work":
                    if (openBoard || pieces.IsVisible(p.Id)) CloseUp(pieces.PositionOf(p.Id));
                    hud.AddLog($"{Cap(p.Name)} travaille la serrure : {Ui.Points(e.Int("total"))} (colonne {e.Int("column")}).");
                    Sound.Play("crochetage");
                    yield return pieces.Gesture(p, "aux_aguets", 0.8f);
                    break;
                case "break_in":
                {
                    var kind = e.Str("kind");
                    var target = (Target)e["target"];
                    var what = OpeningNames.TryGetValue(kind, out var n) ? n : The(data.Mobilier.O("types").O(kind).S("nom"));
                    int noise = e.Int("noise");
                    hud.AddLog($"{Cap(p.Name)} force {what}{(noise == 0 ? " sans bruit" : $" (bruit à {Ui.Cells(noise)})")}.");
                    Sound.Play(BreakInSound(kind));
                    if (target.IsFurniture) pieces.Face(p.Id, pieces.FurnitureNodes[target.Furniture].position);
                    else
                    {
                        // Il se tourne vers la porte ou la fenêtre qu'il force, au lieu de la forcer de dos.
                        if (target.Cell != Cell.None) pieces.Face(p.Id, Geo.World(target.Cell));
                        StartCoroutine(villa.Swing(pieces.Display[p.Id].Pos, 0.9f, kind == "grille" && State.GateStaysOpen));
                    }
                    yield return pieces.Gesture(p, target.IsFurniture ? "ramasser" : "ouvrir_porte", 1.3f);
                    if (e.Has("side")) pieces.SetShown(p.Id, pieces.Display[p.Id].Pos, e.Int("side"));
                    yield return Shift(p);
                    UpdateFog();
                    break;
                }
                case "loot":
                {
                    var entry = (JObj)e["entry"];
                    var text = LootEntryText(entry);
                    bool gain = entry.S("effet") == "butin";
                    if (gain) { Sound.Play("butin"); Advise("butin", "Butin en poche ! Ressortez par le mur ou la grille avant l'aube pour le garder : un voleur pris perd tout ce qu'il porte."); }
                    var roll = e.RollAt("roll");
                    if (autoFolder != "" && autoVisited.Add("des")) StartCoroutine(SnapLater("des", 0.85f));
                    yield return hud.ShowDice(roll.Faces, $"Butin : {roll.Total}", gain ? $"<color=#d9a441>{text}</color>" : text);
                    hud.AddLog($"Butin ({roll.Total}) : {(gain ? $"<color=#d9a441>{text}</color>" : text)}");
                    if (gain && (openBoard || pieces.IsVisible(p.Id)))
                    {
                        var o = data.Butin.O("objets").O(entry.S("objet"));
                        hud.FloatText(pieces.PositionOf(p.Id), $"+ {Ui.Money(o.I("valeur"))} F", Ui.Accent);
                        if (autoFolder != "" && autoVisited.Add("gain")) StartCoroutine(SnapLater("gain", 0.5f));
                    }
                    break;
                }
                case "alarm_bell":
                    Sound.Play("sonnerie_alarme", 0f, 0f);
                    yield return hud.ShowDice(e.RollAt("roll").Faces, "Signal d'alarme", $"entendu à {Ui.Cells(e.RollAt("roll").Total)}");
                    break;
                case "noise": yield return NoiseWave(e); break;
                case "alarm":
                    hud.Banner("ALERTE !", Ui.Danger, 2f);
                    // Les gardes que l'on voit dressent l'oreille.
                    foreach (var g in State.Guards())
                        if (g.Status == Status.Active && (openBoard || pieces.IsVisible(g.Id))) { int gid = g.Id; hud.Exclaim(() => pieces.PositionOf(gid), 1.8f, "?"); }
                    if (autoFolder != "" && autoVisited.Add("alerte")) StartCoroutine(SnapLater("alerte", 0.35f));
                    Sound.Play("sifflet", 0f, 0f);
                    Sound.Music("alerte");
                    StartCoroutine(AlertMood());
                    cam.Shake(0.12f);
                    hud.AddLog("<color=#d8553f>Alerte : les gardes courent vers le bruit.</color>");
                    UpdateClock();
                    yield return new WaitForSeconds(0.6f);
                    break;
                case "ronde":
                    yield return hud.ShowDice(e.RollAt("roll").Faces, "La ronde commence", "Les gardes partent chacun dans sa direction");
                    hud.AddLog("Un voleur est entré : les gardes commencent leur ronde.");
                    Advise("ronde", "Les gardes font leur ronde. S'ils entrent dans la pièce d'un voleur, ils le voient et le poursuivent jusqu'à l'arrêter. Écoutez leurs pas : leur silhouette bleue marque leur dernière place connue.");
                    break;
                case "guard_turn":
                    if (openBoard || pieces.IsVisible(p.Id)) hud.AddLog($"Le garde {p.Name} change de direction (dé {e.RollAt("roll").Total}).");
                    break;
                case "guard_move": yield return GuardMove(p, e.CellAt("from"), e.CellAt("to"), e.Has("run") && (bool)e["run"]); break;
                case "seen":
                {
                    var g = State.GetPawn(e.Int("guard"));
                    // On montre la scène : le voleur repéré et le garde qui l'a vu.
                    cam.Focus(Vector3.Lerp(pieces.PositionOf(p.Id), pieces.PositionOf(g.Id), 0.5f), 0.35f);
                    pieces.Face(g.Id, pieces.PositionOf(p.Id));
                    int gid = g.Id;
                    hud.Exclaim(() => pieces.PositionOf(gid));
                    Advise("repere", "Repéré ! Fuyez vers le mur d'enceinte, le seul refuge, ou attaquez le garde quand il vous rejoint.");
                    if (autoFolder != "" && autoVisited.Add("repere")) StartCoroutine(SnapLater("repere", 0.3f));
                    hud.Banner($"{Cap(p.Name)} est {Agree(p, "repéré")} !", Ui.Danger);
                    Sound.Play("sifflet", -3f);
                    hud.AddLog($"<color=#d8553f>Le garde {g.Name} a vu {p.Name}.</color>");
                    yield return new WaitForSeconds(0.6f);
                    break;
                }
                case "chase": hud.AddLog($"Le garde {State.GetPawn(e.Int("guard")).Name} poursuit {p.Name}."); break;
                case "corpse_found": hud.AddLog($"<color=#d8553f>Le garde {State.GetPawn(e.Int("guard")).Name} a trouvé un corps.</color>"); break;
                case "arrest": yield return Arrest(p, e); break;
                case "attack":
                    if (openBoard || pieces.IsVisible(p.Id)) CloseUp(Vector3.Lerp(pieces.PositionOf(p.Id), pieces.PositionOf(e.Int("target")), 0.5f));
                    hud.AddLog($"{Cap(p.Name)} attaque {PawnName(State.GetPawn(e.Int("target")))} {data.Combat.O("modes").O(e.Str("mode")).S("nom")}.");
                    pieces.Face(p.Id, pieces.PositionOf(e.Int("target")));
                    pieces.Face(e.Int("target"), pieces.PositionOf(p.Id));
                    break;
                case "strike":
                {
                    var target = State.GetPawn(e.Int("target"));
                    var res = e.Str("result");
                    var result = res == "ok" ? "manqué" : Agree(target, res == "ko" ? "assommé" : "tué");
                    var detail = e.Int("gap") + e.Int("armor") > 0 ? $" ({e.RollAt("roll").Total} − {e.Int("gap") + e.Int("armor")})" : "";
                    StartCoroutine(pieces.Gesture(p, "ouvrir_porte", 0.8f));
                    yield return hud.ShowDice(e.RollAt("roll").Faces, $"{Cap(PawnName(p))} frappe {PawnName(target)}", Cap(result) + detail);
                    hud.AddLog($"{Cap(PawnName(p))} → {PawnName(target)} : {result}.");
                    if (res != "ok")
                    {
                        Sound.Play("coup");
                        cam.Shake(0.08f);
                        pieces.SetStatus(target.Id, res == "ko" ? Status.Ko : Status.Dead);
                        yield return pieces.Fall(target);
                        UpdateFog();
                    }
                    break;
                }
                case "loot_taken": hud.AddLog($"{Cap(p.Name)} prend le butin de {PawnName(State.GetPawn(e.Int("from")))}."); break;
                case "recovers":
                    hud.AddLog($"{Cap(PawnName(p))} revient à lui.");
                    pieces.SetStatus(p.Id, Status.Active);
                    pieces.Place(p);
                    UpdateFog();
                    break;
                case "dawn":
                    hud.Banner("Le jour se lève", Ui.Accent, 2.5f);
                    Sound.Music("");
                    Sound.Ambience(false);
                    Sound.Play("aube", 0f, 0f);
                    hud.AddLog("<b>5 h : le jour se lève. Qui est encore dans la propriété est pris.</b>");
                    StartCoroutine(Dawn());
                    yield return new WaitForSeconds(1.2f);
                    break;
                case "house":
                    if (State.Guards().Any(g => g.Status == Status.Active) && State.RondeStarted) hud.SetHint("Les gardes font leur ronde…");
                    break;
                case "game_over": GameOver(); break;
            }
        }

        /// Un voleur qui vient de franchir une porte passe de l'autre côté du mur.
        IEnumerator Shift(Pawn p)
        {
            var node = pieces.Nodes[p.Id];
            var goal = pieces.PositionOf(p.Id);
            var start = node.position;
            if ((goal - start).sqrMagnitude < 0.0004f) yield break;
            pieces.Face(p.Id, goal);
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.35f) { node.position = Vector3.Lerp(start, goal, t); yield return null; }
            node.position = goal;
        }

        /// Conseil de la première partie : chacun n'est montré qu'une fois (gardé dans les réglages du joueur).
        void Advise(string key, string text)
        {
            if (Main.Arg("vitrine") != "" || (Main.Arg("capture") != "" && autoFolder == "")) return;
            if (autoFolder == "")
            {
                if (PlayerPrefs.HasKey("conseil_" + key)) return;
                PlayerPrefs.SetInt("conseil_" + key, 1);
            }
            hud.Advice(text);
        }

        IEnumerator OnTurn(Pawn p, Ev e)
        {
            if (p.Status == Status.Outside && !p.SkipsTurn)
                Advise("entree", "Cliquez une case dorée du mur pour y grimper, ou la grille pour la forcer. Au tour suivant, sautez dans le jardin.");
            UpdateClock();
            pieces.Current = p.Id;
            // L'horloge du hall sonne chaque nouveau tour de table.
            if (e.Int("round") != round) { round = e.Int("round"); Sound.Play("horloge", -4f, 0f); }
            if (mode == "tour_de_role" && p.Player != viewer)
            {
                viewer = p.Player;
                UpdateFog();
                hud.ShowPass($"Joueur {p.Player}, à vous : {p.Name}.\nLes autres, détournez les yeux.");
                if (autoTurns > 0) hud.HidePass();
                while (hud.PassOpen) yield return null;
                UpdateFog();
            }
            Focus(p);
            if ((bool)e["skipped"])
            {
                hud.AddLog($"{Cap(p.Name)} passe son tour.");
                hud.Banner($"{Cap(p.Name)} passe son tour", Ui.Dim, 1.4f);
            }
            else
            {
                hud.AddLog($"<color=#d9a441>— {Cap(p.Name)}, tour {e.Int("round")} —</color>");
                hud.Banner(To(p.Name), Ui.Accent, 1.2f);
            }
            pieces.Place(p);
        }

        IEnumerator GuardMove(Pawn g, Cell from, Cell to, bool run)
        {
            var zones = Zones();
            bool shown = openBoard || CellSeen(from, zones) || CellSeen(to, zones);
            pieces.ShowGhost(g.Id, to, false);
            if (shown)
            {
                // Un garde visible qui sort du cadre : la caméra le suit, pour qu'on ne perde pas sa ronde.
                var view = UnityEngine.Camera.main != null ? UnityEngine.Camera.main.WorldToViewportPoint(Geo.World(to)) : new Vector3(0.5f, 0.5f, 1f);
                if (view.z > 0 && (view.x < 0.12f || view.x > 0.78f || view.y < 0.12f || view.y > 0.85f)) cam.Focus(Geo.World(to), 0.4f);
                pieces.SetVisible(g, true);
                Sound.StartSteps(1000 + g.Id, "pas_garde", run ? 0f : -5f);
                yield return pieces.GuardStep(g, to, run, true);
            }
            else yield return pieces.GuardStep(g, to, run, false);
            UpdateFog();
        }

        /// Le garde rejoint le voleur : arrestation à l'écran, puis le voleur quitte la maquette.
        IEnumerator Arrest(Pawn p, Ev e)
        {
            var guard = e.Int("guard") >= 0 ? State.GetPawn(e.Int("guard")) : null;
            bool seen = openBoard || pieces.IsVisible(p.Id);
            // Contrôle du défaut de la version Godot : un voleur vu ne doit pas avoir disparu avant d'être pris.
            Debug.Log($"FRICFRAC arrestation ({p.Name}) : montré {pieces.IsVisible(p.Id)}, case montrée {pieces.Display[p.Id].Pos}, garde {(guard != null ? pieces.Display[guard.Id].Pos.ToString() : "-")}");
            if (seen) Focus(p, 0.35f);
            if (guard != null)
            {
                pieces.Face(guard.Id, pieces.PositionOf(p.Id));
                pieces.Face(p.Id, pieces.PositionOf(guard.Id));
            }
            hud.Banner($"{Cap(p.Name)} est {Agree(p, "pris")} !", Ui.Danger, 2.2f);
            Sound.Play("coup", -4f);
            Sound.Play("sifflet", -6f);
            cam.Shake(0.1f);
            hud.AddLog($"<color=#d8553f>{Cap(p.Name)} est {Agree(p, "arrêté")}{(carried.TryGetValue(p.Id, out var had) && had > 0 ? ", son butin est perdu" : "")}.</color>");
            if (pieces.Actors.TryGetValue(p.Id, out var a) && a.Has("aux_aguets")) a.Play("aux_aguets");
            yield return new WaitForSeconds(1.1f);
            pieces.SetStatus(p.Id, Status.Arrested);
            pieces.Place(p);
            UpdateFog();
        }

        // --- Ambiance d'alerte : les lampes montent et s'agitent, le bord de l'image rougit ---

        void SetMood(float k, float flash = 0f)
        {
            if (villa != null)
                foreach (var l in villa.RoomLamps)
                {
                    if (l == null) continue;
                    var f = l.GetComponent<Flicker>();
                    if (f != null) { f.Gain = 1f + 0.6f * k; f.Nervous = k; }
                    l.color = Color.Lerp(VillaView.LampColor, new Color(1f, 0.62f, 0.42f), k);
                }
            var v = main.Vignette;
            if (v != null)
            {
                v.color.Override(Color.Lerp(Color.Lerp(new Color(0.01f, 0.01f, 0.03f), new Color(0.16f, 0.01f, 0.01f), k), new Color(0.45f, 0.02f, 0.01f), flash));
                v.intensity.Override(0.34f + 0.06f * k + 0.12f * flash);
            }
        }

        IEnumerator AlertMood()
        {
            for (float t = 0; t < 1f; t += Time.deltaTime / 1.6f)
            {
                // Un éclair rouge au bord de l'image, puis l'alerte reste en fond, plus sourde.
                SetMood(t, Mathf.Sin(t * Mathf.PI));
                yield return null;
            }
            SetMood(1f);
        }

        IEnumerator Dawn()
        {
            var moon = main.Moon;
            Color c0 = moon.color; float i0 = moon.intensity;
            var sky0 = RenderSettings.ambientSkyColor;
            for (float t = 0; t < 1f; t += Time.deltaTime / 3f)
            {
                moon.color = Color.Lerp(c0, new Color(1f, 0.78f, 0.6f), t);
                moon.intensity = Mathf.Lerp(i0, 1.1f, t);
                RenderSettings.ambientSkyColor = Color.Lerp(sky0, new Color(0.55f, 0.5f, 0.55f), t);
                yield return null;
            }
        }

        /// Onde de bruit : les cases à portée s'allument de proche en proche, puis s'éteignent.
        IEnumerator NoiseWave(Ev e)
        {
            int radius = e.Int("radius");
            var center = e.CellAt("cell");
            var heard = e["heard_by"] as System.Collections.IList;
            var cause = e.Str("cause");
            if (radius <= 0) yield break;
            // Les pas ne font qu'une onde brève : ils sont déjà prévus au survol.
            float step = cause == "pas" ? 0.025f : 0.05f;
            for (int r = 1; r <= radius; r++) { PaintNoise(center, r); yield return new WaitForSeconds(step); }
            if (heard != null && heard.Count > 0) hud.AddLog($"<color=#d8553f>Bruit ({cause}, {Ui.Cells(radius)}) : entendu !</color>");
            else if (cause != "pas") hud.AddLog($"Bruit ({cause}, {Ui.Cells(radius)}) : personne n'a entendu.");
            yield return new WaitForSeconds(cause == "pas" ? 0.15f : 0.45f);
            for (int i = 0; i < 4; i++) { PaintNoise(center, radius, 1f - 0.25f * (i + 1)); yield return new WaitForSeconds(0.05f); }
            overlay.Clear(Overlay.Noise);
        }

        // --- Fin de partie ---

        void GameOver()
        {
            overlay.Clear(Overlay.Reach);
            Sound.Ambience(false);
            Sound.Music("menu");
            hud.SetActions(new List<ActionInfo>()); hud.SetHint("");
            var lines = new List<(string, float, bool)> { ("Fin du casse", 52, true) };
            var ranking = Fence.Ranking(State);
            // Une phrase d'épilogue, comme la dernière ligne d'un fait divers.
            var thieves = State.Thieves();
            int free = thieves.Count(t => t.Status == Status.Escaped), rich = ranking.Count(r => r.Total > 0);
            string epilogue = free == 0 ? (State.TableRound > State.MaxRounds && State.MaxRounds > 0 ? "Le jour s'est levé sur la villa : toute la bande dort au dépôt." : "Avant l'aube, toute la bande a fini au dépôt.")
                : rich == 0 ? "Ils ont filé dans la nuit… les poches vides."
                : free == thieves.Count ? "Personne n'a rien vu : le casse fera la une des journaux."
                : "Une partie de la bande a filé avec le magot ; les autres causeront au commissariat.";
            lines.Add(($"<i>{epilogue}</i>", 24, true));
            foreach (var r in ranking)
            {
                var t = State.GetPawn(r.Id);
                var fate = Agree(t, StatusNames.TryGetValue(t.Status, out var f) ? f : "");
                var line = $"<b>{Cap(t.Name)}</b> ({fate}) : {Ui.Money(r.Total)} F";
                if (t.Status == Status.Escaped && r.Goods > 0)
                    line += $"   <color=#6e5c45>argent {Ui.Money(r.Cash)} F, objets {Ui.Money(r.Goods)} F divisés par {r.Divisor}</color>";
                lines.Add((line, 26, false));
                if (t.Status == Status.Escaped && r.Goods > 0)
                {
                    var why = r.Conduct == "a_tue" ? "a tué : le receleur se méfie" : r.Conduct == "a_assomme" ? "a assommé quelqu'un : le receleur rogne" : "passé inaperçu : bon prix chez le receleur";
                    lines.Add(($"<color=#6e5c45>      {why}</color>", 19, false));
                }
            }
            if (mode == "tour_de_role")
            {
                var best = ranking.FirstOrDefault();
                if (best != null) lines.Add(($"Le plus riche : {Cap(State.GetPawn(best.Id).Name)}", 34, true));
            }
            else
            {
                var (total, tiers) = Fence.BandScore(State);
                int count = data.Regles.O("solo").A("paliers").Count;
                var stars = new string('★', tiers) + new string('☆', count - tiers);
                lines.Add(($"Butin de la bande : {Ui.Money(total)} F   {stars}", 34, true));
                var paliers = data.Regles.O("solo").A("paliers").Select(x => Ui.Money(Json.ToInt(x)) + " F");
                lines.Add(($"<color=#6e5c45>Paliers : {string.Join(" · ", paliers)}</color>", 19, true));
                // Record de la bande, par mode et par allure des gardes (pas gardé pendant les essais).
                var pace = State.Config.ContainsKey("allure") ? State.Config.S("allure") : "jeu";
                var key = $"record_{mode}_{pace}";
                int record = PlayerPrefs.GetInt(key, 0);
                if (autoTurns == 0 && autoFolder == "" && Main.Arg("capture") == "" && total > record) { PlayerPrefs.SetInt(key, total); }
                if (total > record && total > 0) lines.Add(("<color=#a8431f>Nouveau record de la bande !</color>", 26, true));
                else if (record > 0) lines.Add(($"<color=#6e5c45>Record de la bande : {Ui.Money(record)} F</color>", 19, true));
            }
            // Les parties d'essai (auto, capture) ne remplissent pas le dossier des casses du joueur.
            var path = autoTurns == 0 && autoFolder == "" && Main.Arg("capture") == "" || Main.Has("sauver") ? SaveFilm() : "";
            if (path != "") lines.Add(($"<color=#6e5c45>Casse enregistré dans le dossier des casses (graine {seed}), rejouable à l'identique.</color>", 15, true));
            if (File.Exists(Main.AutosavePath)) File.Delete(Main.AutosavePath);
            hud.ShowEnd(lines);
        }

        /// Enregistre la graine et les gestes : de quoi rejouer le casse à l'identique.
        string SaveFilm()
        {
            try
            {
                Directory.CreateDirectory(Main.SaveFolder);
                var path = Path.Combine(Main.SaveFolder, $"casse_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.json");
                File.WriteAllText(path, SaveGame.ToJson(State));
                return path;
            }
            catch { return ""; }
        }

        // --- Sauvegarde automatique ---

        void Autosave()
        {
            if (State == null || State.Over || autoTurns > 0 && !Main.Has("sauver")) return;
            try
            {
                var o = new JObj
                {
                    ["film"] = SaveGame.ToJson(State), ["mode"] = mode, ["joueurs"] = (double)players, ["ouvert"] = openBoard, ["graine"] = (double)seed,
                    ["resume"] = $"{(mode == "solo" ? "Solo" : mode == "jour" ? "Casse du jour" : $"Tour de rôle, {players} joueurs")} · tour {State.TableRound}" + (State.MaxRounds > 0 ? $" / {State.MaxRounds}" : ""),
                };
                File.WriteAllText(Main.AutosavePath, Json.Write(o));
            }
            catch (Exception ex) { Debug.LogWarning("FRICFRAC sauvegarde : " + ex.Message); }
        }

        bool Resume()
        {
            try
            {
                var o = Json.ParseObj(File.ReadAllText(Main.AutosavePath));
                var s = SaveGame.FromJson(data, o.S("film"));
                if (s == null) return false;
                State = s;
                mode = o.S("mode"); players = o.I("joueurs"); openBoard = o.Get("ouvert", false) is bool b && b; seed = (long)o.D("graine");
                Setup();
                hud.AddLog($"<b>Casse repris</b> · graine {seed} · tour {State.TableRound}");
                round = State.TableRound;
                var t = State.CurrentThief;
                if (t != null) viewer = t.Player;
                cam.SetHome(Geo.World(new Cell(13, 17)), 0f, 1.0f, 17f);
                Refresh();
                Focus(t);
                if (mode == "tour_de_role" && t != null) hud.ShowPass($"Joueur {t.Player}, à vous : {t.Name}.");
                return true;
            }
            catch (Exception ex) { Debug.LogWarning("FRICFRAC reprise : " + ex.Message); return false; }
        }

        // --- Textes ---

        static string To(string name) => name.StartsWith("le ") ? "Au " + name.Substring(3) : "À " + name;

        static string BreakInSound(string kind)
        {
            switch (kind)
            {
                case "porte_interieure": case "porte_exterieure": return "porte";
                case "fenetre": case "grille": case "coffre_fort": return kind;
                default: return "tiroir";
            }
        }

        string PawnName(Pawn p)
        {
            if (p == null) return "?";
            if (p.IsGuard) return "le garde " + p.Name;
            if (p.IsSleeper) return "le dormeur";
            return p.Name;
        }

        static readonly HashSet<string> FeminineNames = new HashSet<string> { "armoire", "commode", "table", "malle", "bibliothèque" };
        /// « l'armoire », « le lit » ; « une armoire », « un lit ».
        static string The(string name) => "aeiouéèêhAEIOUÉ".IndexOf(name[0]) >= 0 ? "l'" + name : (FeminineNames.Contains(name) ? "la " : "le ") + name;
        static string A(string name) => (FeminineNames.Contains(name) ? "une " : "un ") + name;

        string FurnitureName(Furniture f) => f.Revealed ? data.Mobilier.O("types").O(f.Type).S("nom") : "meuble";

        string LootText(Pawn t)
        {
            if (t.Loot.Count == 0) return "Sans butin";
            int value = t.Loot.Sum(i => data.Butin.O("objets").O(i).I("valeur"));
            return $"Butin : {t.Loot.Count} objet{(t.Loot.Count == 1 ? "" : "s")}, {Ui.Money(value)} F";
        }

        string LootEntryText(JObj entry)
        {
            switch (entry.S("effet"))
            {
                case "rien": return "rien";
                case "butin":
                    var o = data.Butin.O("objets").O(entry.S("objet"));
                    return $"{o.S("nom")} ({Ui.Money(o.I("valeur"))} F)";
                case "passage_secret": return "un passage secret vers l'extérieur";
            }
            return entry.ContainsKey("texte") ? entry.S("texte") : entry.S("effet");
        }

        // --- Partie automatique et vitrine (contrôles sans joueur) ---

        void AutoNext()
        {
            if (autoTurns <= 0 || State == null) return;
            StartCoroutine(AutoStep());
        }

        IEnumerator Snap(string name)
        {
            if (autoFolder == "") yield break;
            yield return null;
            yield return Main.Capture(Path.Combine(autoFolder, name + ".png"));
        }

        IEnumerator SnapLater(string name, float delay)
        {
            yield return new WaitForSeconds(delay);
            yield return Main.Capture(Path.Combine(autoFolder, name + ".png"));
        }

        IEnumerator AutoStep()
        {
            yield return null;
            if (State.Over)
            {
                yield return new WaitForSeconds(2f);
                yield return Snap("fin");
                main.QuitGame();
                yield break;
            }
            while (busy) yield return null;
            var thief = State.CurrentThief;
            if (thief == null) yield break;
            if (autoActions == 0)
            {
                yield return Snap($"tour_{autoShots + 1:00}");
                autoShots++;
                if (autoShots > autoTurns) { main.QuitGame(); yield break; }
            }
            autoActions++;
            Debug.Log($"FRICFRAC bot : {thief.Name} {thief.Status} en {thief.Pos}, {thief.Ap} PA, serrures {locks.Count}, portée {reach.Count}, entrées {entries.Count}, essai {autoActions}");
            if (thief.SkipsTurn || autoActions > 5) { autoActions = 0; Send(Command.EndTurn()); yield break; }
            int lockIndex = -1;
            for (int i = 0; i < locks.Count; i++)
                if (!autoVisited.Contains($"{thief.Id}:{LockCenter(locks[i])}") || locks[i].Target.IsFurniture) { lockIndex = i; break; }
            if (lockIndex >= 0 && thief.Ap > 0)
            {
                var l = locks[lockIndex];
                OpenLock(lockIndex);
                if (autoVisited.Add("effraction")) yield return Snap("effraction");
                autoVisited.Add($"{thief.Id}:{LockCenter(l)}");
                yield return BreakConfirmed(Mathf.Min(thief.Ap, 4), true);
                yield break;
            }
            bool onBoard = thief.Status == Status.Active && !State.Plan.IsWall(thief.Pos);
            // Chaque voleur vise une aile différente : ouest, centre, est.
            var goals = new[] { new Cell(5, 11), new Cell(13, 9), new Cell(21, 11) };
            var goal = goals[State.Thieves().IndexOf(thief) % goals.Length];
            if (entries.Count > 0 && !(onBoard && reach.Count > 0))
            {
                var best = entries.Keys.OrderBy(c => Hex.Distance(c, goal)).First();
                var type = entries[best].type;
                Send(type == "gate" ? Command.Gate(best) : type == "climb" ? Command.Climb(best) : Command.Jump(best));
                yield break;
            }
            if (reach.Count > 0 && thief.Ap > 0)
            {
                Cell best = Cell.None; double bestScore = -1000;
                foreach (var kv in reach)
                {
                    var c = kv.Key;
                    double score = autoRng.NextDouble() * 2 - kv.Value.Cost * 0.1;
                    if (State.Plan.IsOpening(c) && !autoVisited.Contains($"{thief.Id}:{c}")) score += 6;
                    if (autoVisited.Contains($"pas{thief.Id}:{c}")) score -= 2;
                    foreach (var f in State.Furniture) if (!f.Emptied && f.Cells.Any(fc => Hex.Distance(fc, c) == 1)) score += 3;
                    score -= Hex.Distance(c, goal) * 0.15;
                    if (score > bestScore) { bestScore = score; best = c; }
                }
                if (autoShots == 1) { hovered = Cell.None; Hover(best); yield return Snap("chemin"); }
                autoVisited.Add($"pas{thief.Id}:{best}");
                Send(Command.Move(new List<Cell>(reach[best].Path)));
                yield break;
            }
            autoActions = 0;
            Send(Command.EndTurn());
        }

        /// Plateau ouvert, meubles découverts un sur deux : gros plans des pièces, puis quitte.
        IEnumerator Showcase(string folder)
        {
            yield return new WaitForSeconds(1f);
            while (busy) yield return null;
            yield return new WaitForSeconds(1f);
            int k = 0;
            foreach (var f in State.Furniture) { f.Revealed = k % 2 == 0 || f.Type == "lit"; if (k % 5 == 0) f.Emptied = true; k++; }
            Refresh();
            var rooms = State.Plan.Rooms.Keys.ToList();
            int shot = 0;
            foreach (var key in rooms)
            {
                var cells = State.Plan.Cells().Where(c => State.Plan.Char(c).ToString() == key).ToList();
                if (cells.Count == 0) continue;
                var mid = cells.Aggregate(Vector3.zero, (a, c) => a + Geo.World(c)) / cells.Count;
                cam.Snap(mid, 25f * (shot % 3 - 1), 1.2f, 11f);
                Debug.Log($"FRICFRAC vitrine {key} : zoom {cam.Zoom}, cible {mid}, caméra {cam.transform.position}");
                yield return new WaitForSeconds(1.2f);
                Debug.Log($"FRICFRAC vitrine {key} après : zoom {cam.Zoom}, cible {cam.Target}, caméra {cam.transform.position}");
                yield return Main.Capture(Path.Combine(folder, $"piece_{shot++:00}_{key}.png"));
            }
            cam.Snap(Geo.W(villa.Middle()), 0f, 1.1f, 30f);
            yield return new WaitForSeconds(1f);
            yield return Main.Capture(Path.Combine(folder, "ensemble.png"));
            main.QuitGame();
        }
    }
}
