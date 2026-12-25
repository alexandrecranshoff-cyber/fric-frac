using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace FricFrac.Ui
{
    /// Fiche d'un voleur dans le bandeau du haut.
    public sealed class CardInfo
    {
        public int Id; public string Name = "", Status = "", Equipment = "", Loot = ""; public int Ap, ApMax; public bool Current; public Color Color = Color.white;
    }

    /// Un geste proposé en bas de l'écran.
    public sealed class ActionInfo
    {
        public string Label = "", Kind = "", Mode = "", Hint = ""; public int Index = -1, Id = -1;
    }

    /// Étiquette posée sur la maquette (nom d'un meuble découvert, garde entendu).
    public struct Tag { public Vector3 World; public string Text; public Color Color; }

    /// L'interface de la partie (portage de game_hud.gd) : bandeau des voleurs, horloge, gestes possibles,
    /// curseur d'effraction, dés, carnet du casse, écran « passez la main », pause, aide et bilan chez le
    /// receleur. Elle ne connaît pas les règles : l'écran de jeu lui dit quoi montrer et écoute ses appels.
    public sealed class Hud : MonoBehaviour
    {
        public Action EndTurn, BreakCancel, Leave, Ready, Replay, ToMenu, Resume, Quit, OpenOptions;
        public Action<ActionInfo> ActionPressed, ActionHovered;
        public Action<int> BreakChanged, CardPressed;
        public Action<int, bool> BreakConfirm;

        VisualElement root, game, cards, actions, log, logLines, dicePanel, breakPanel, passVeil, endVeil, pauseVeil, helpPanel, tagLayer, endSheet;
        Label clock, alarm, hint, banner, diceTitle, diceResult, breakTitle, breakText, passText, fps, toast, speedHint;
        DiceStrip dice;
        Notches notches;
        Button breakOpen, breakWork;
        readonly List<Button> actionButtons = new List<Button>();
        readonly List<Label> tagLabels = new List<Label>();
        Coroutine bannerRun, toastRun;
        public Camera Cam;
        public bool DiceSkip;

        public static Hud Create(Transform parent)
        {
            var go = new GameObject("Interface");
            go.transform.SetParent(parent, false);
            var h = go.AddComponent<Hud>();
            h.Build();
            return h;
        }

        public bool BreakInOpen => Ui.Shown(breakPanel);
        public bool PassOpen => Ui.Shown(passVeil);
        public bool PauseOpen => Ui.Shown(pauseVeil);
        public bool EndOpen => Ui.Shown(endVeil);
        public bool HelpOpen => Ui.Shown(helpPanel);

        /// La souris est-elle sur un élément de l'interface (et pas sur la maquette) ?
        public bool PointerOver(Vector2 mouse)
        {
            var panel = root.panel;
            if (panel == null) return false;
            var p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(mouse.x, Screen.height - mouse.y));
            var picked = panel.Pick(p);
            return picked != null && picked != root;
        }

        void Build()
        {
            root = Ui.Document(gameObject, 10);
            game = Ui.Column(); Ui.Fill(game); root.Add(game);
            game.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("opacity") };
            game.style.transitionDuration = new List<TimeValue> { new TimeValue(0.6f, TimeUnit.Second) };
            tagLayer = new VisualElement { pickingMode = PickingMode.Ignore }; Ui.Fill(tagLayer); game.Add(tagLayer);
            BuildTop();
            BuildLog();
            BuildBottom();
            BuildBanner();
            BuildDice();
            BuildBreakIn();
            BuildHelp();
            BuildPass();
            BuildEnd();
            BuildPause();
            fps = Ui.Text("", 16, Ui.Dim);
            fps.style.position = Position.Absolute; fps.style.left = 16; fps.style.bottom = 8;
            root.Add(fps);
        }

        // --- Haut : fiches et horloge ---

        void BuildTop()
        {
            cards = Ui.Row(10);
            cards.style.position = Position.Absolute; cards.style.left = 16; cards.style.top = 14;
            cards.style.alignItems = Align.FlexStart;
            game.Add(cards);
            var right = Ui.WoodPanel(18);
            right.AddToClassList("ff-panneau");
            right.style.position = Position.Absolute; right.style.right = 16; right.style.top = 14;
            right.style.width = 380; right.style.alignItems = Align.FlexEnd;
            game.Add(right);
            clock = right.Put(Ui.Text("", 28, Ui.Ink, true, true));
            clock.style.unityTextAlign = TextAnchor.MiddleRight;
            alarm = right.Put(Ui.Text("ALERTE : les gardes courent", 20, Ui.Danger, false, true));
            Ui.Show(alarm, false);
        }

        public void SetClock(string text, bool alarmOn)
        {
            clock.text = Ui.Fr(text);
            Ui.Show(alarm, alarmOn);
        }

        public void SetCards(List<CardInfo> list)
        {
            cards.Clear();
            foreach (var c in list)
            {
                var card = Ui.WoodPanel(16, c.Current ? 1f : 0.82f);
                card.style.width = c.Current ? 268 : 236;
                if (c.Current) { card.style.borderBottomWidth = 4; card.style.borderBottomColor = c.Color; }
                var top = card.Put(Ui.Row(8));
                top.style.alignItems = Align.Center;
                var dot = top.Put(new VisualElement());
                dot.style.width = dot.style.height = 12; Ui.Border(dot, 0, Color.clear, 6); dot.style.backgroundColor = c.Color;
                top.Put(Ui.Text(c.Name, c.Current ? 25 : 22, c.Current ? Ui.Accent : Ui.Ink, true, true));
                if (c.Status != "") card.Put(Ui.Text(c.Status, 18, Ui.Danger, false, true));
                if (c.ApMax > 0 && c.Status == "")
                {
                    var pips = card.Put(Ui.Row(5));
                    pips.style.marginTop = 4; pips.style.marginBottom = 4;
                    for (int i = 0; i < c.ApMax; i++)
                    {
                        var p = pips.Put(new VisualElement());
                        p.style.width = 18; p.style.height = 18;
                        Ui.Border(p, 2, Ui.Accent, 9);
                        p.style.backgroundColor = i < c.Ap ? Ui.Accent : new Color(0, 0, 0, 0.3f);
                    }
                    pips.Put(Ui.Text($"{c.Ap} PA", 17, Ui.Dim)).style.marginLeft = 6;
                }
                if (c.Equipment != "") card.Put(Ui.Text(c.Equipment, 16, Ui.Dim));
                card.Put(Ui.Text(c.Loot, 17, c.Loot.StartsWith("Sans") ? Ui.Dim : Ui.Accent));
                int id = c.Id;
                card.RegisterCallback<ClickEvent>(_ => CardPressed?.Invoke(id));
                cards.Add(card);
            }
        }

        // --- Carnet du casse ---

        void BuildLog()
        {
            log = Ui.WoodPanel(20, 0.9f);
            log.style.position = Position.Absolute; log.style.right = 16; log.style.top = 120; log.style.maxHeight = 400;
            log.style.width = 380;
            game.Add(log);
            var head = log.Put(Ui.Row());
            head.style.justifyContent = Justify.SpaceBetween;
            head.Put(Ui.Text("Carnet du casse", 24, Ui.Accent, true, true));
            logFold = head.Put(Ui.Text("▾", 22, Ui.Dim));
            head.style.flexShrink = 0; head.style.marginBottom = 6;
            // Un clic sur le titre (ou la touche L) replie le carnet : la maquette reprend toute la place.
            head.RegisterCallback<ClickEvent>(_ => ToggleLog());
            logLines = log.Put(Ui.Column(4));
            logLines.style.flexShrink = 1; logLines.style.minHeight = 0;
            logLines.style.justifyContent = Justify.FlexEnd;
            logLines.style.overflow = Overflow.Hidden;
        }

        Label logFold;
        public bool LogFolded { get; private set; }

        public void ToggleLog()
        {
            LogFolded = !LogFolded;
            Ui.Show(logLines, !LogFolded);
            logFold.text = LogFolded ? "▸" : "▾";
            log.style.opacity = LogFolded ? 0.85f : 1f;
        }

        public void AddLog(string rich)
        {
            var l = Ui.Text(rich, 17, Ui.Ink);
            l.style.flexShrink = 0;
            logLines.Add(l);
            while (logLines.childCount > 40) logLines.RemoveAt(0);
            // Les lignes anciennes pâlissent.
            int n = logLines.childCount;
            for (int i = 0; i < n; i++) logLines[i].style.opacity = Mathf.Lerp(0.45f, 1f, Mathf.Clamp01((i - (n - 12)) / 12f + 1f));
        }

        public void ClearLog() => logLines.Clear();

        // --- Bas : conseil et gestes ---

        void BuildBottom()
        {
            var bottom = Ui.Column(10);
            bottom.style.position = Position.Absolute; bottom.style.left = 0; bottom.style.right = 0; bottom.style.bottom = 18;
            bottom.style.alignItems = Align.Center;
            game.Add(bottom);
            hint = bottom.Put(Ui.Text("", 22, Ui.Ink));
            hint.style.unityTextAlign = TextAnchor.MiddleCenter;
            hint.style.maxWidth = 1100;
            Ui.Outline(hint, 0.15f);
            actions = bottom.Put(Ui.Row(10));
            actions.style.justifyContent = Justify.Center;
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.maxWidth = 1300;
            // Les gestes s'effacent pendant que la partie joue (marche, gardes, dés) et reviennent ensuite.
            actions.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("opacity") };
            actions.style.transitionDuration = new List<TimeValue> { new TimeValue(0.25f, TimeUnit.Second) };
            speedHint = Ui.Text("Espace enfoncée : accélérer · F1 : aide", 15, Ui.Dim);
            speedHint.style.position = Position.Absolute; speedHint.style.right = 20; speedHint.style.bottom = 8;
            game.Add(speedHint);
        }

        public void SetHint(string text) { hint.text = Ui.Fr(text); }

        public void SetActions(List<ActionInfo> list)
        {
            actions.Clear(); actionButtons.Clear();
            int key = 0;
            actionKeys.Clear();
            foreach (var a in list)
            {
                var info = a;
                // « Fin du tour » garde Entrée ; les autres gestes prennent 1, 2, 3…
                if (a.Kind != "end") { key++; actionKeys.Add(info); }
                // Chaque geste porte sa touche (1 à 9), rappelée en petit devant son nom.
                string label = a.Label;
                var b = Ui.BrassButton(label, () => ActionPressed?.Invoke(info), 20);
                b.RegisterCallback<PointerEnterEvent>(_ => ActionHovered?.Invoke(info));
                b.RegisterCallback<PointerLeaveEvent>(_ => ActionHovered?.Invoke(null));
                actionButtons.Add(b);
                // Le bouton est posé dans un cadre : la touche gravée flotte par-dessus sans déranger son texte.
                var holder = new VisualElement { pickingMode = PickingMode.Position };
                holder.style.position = Position.Relative;
                holder.Add(b);
                actions.Add(holder);
                if (a.Kind != "end" && key <= 9)
                {
                    // Petite touche de clavier gravée à gauche du nom.
                    var cap = Ui.Text(key.ToString(), 15, new Color(1f, 0.94f, 0.8f), false, true);
                    cap.style.position = Position.Absolute; cap.style.left = 9; cap.style.top = new Length(50, LengthUnit.Percent);
                    cap.style.translate = new Translate(0, new Length(-50, LengthUnit.Percent));
                    cap.style.backgroundColor = new Color(0.12f, 0.08f, 0.04f, 0.75f);
                    Ui.Pad(cap, 5, 0, 5, 1);
                    Ui.Border(cap, 1, new Color(0.85f, 0.7f, 0.42f, 0.8f), 3);
                    cap.pickingMode = PickingMode.Ignore;
                    cap.style.left = 10;
                    holder.Add(cap);
                    b.style.paddingLeft = 40;
                }
            }
        }

        /// Geste choisi au clavier (1 à 9).
        public void PressAction(int i)
        {
            if (i < 0 || i >= actionKeys.Count || actionButtons.Count == 0 || !actionButtons[0].enabledSelf) return;
            ActionPressed?.Invoke(actionKeys[i]);
        }
        readonly List<ActionInfo> actionKeys = new List<ActionInfo>();

        public void SetActionsEnabled(bool on)
        {
            foreach (var b in actionButtons) b.SetEnabled(on);
            actions.style.opacity = on ? 1f : 0.12f;
        }

        // --- Bandeau, message bref ---

        void BuildBanner()
        {
            banner = Ui.Text("", 46, Ui.Ink, true, true);
            banner.style.position = Position.Absolute; banner.style.left = 0; banner.style.right = 0; banner.style.top = 170;
            banner.style.unityTextAlign = TextAnchor.MiddleCenter;
            Ui.Outline(banner, 0.25f);
            banner.style.opacity = 0;
            game.Add(banner);
            toast = Ui.Text("", 22, Ui.Danger, false, true);
            toast.style.position = Position.Absolute; toast.style.left = 0; toast.style.right = 0; toast.style.bottom = 150;
            toast.style.unityTextAlign = TextAnchor.MiddleCenter;
            Ui.Outline(toast, 0.2f);
            toast.style.opacity = 0;
            game.Add(toast);
        }

        // --- Mise en scène d'ouverture : bandes noires de cinéma et légendes ---

        VisualElement barTop, barBottom; Label caption;
        public bool CinemaOn { get; private set; }

        /// Bandes noires en haut et en bas ; l'interface de jeu s'efface pendant ce temps.
        public void Cinema(bool on)
        {
            if (barTop == null)
            {
                barTop = Bar(true); barBottom = Bar(false);
                caption = Ui.Text("", 30, new Color(0.93f, 0.86f, 0.72f), true, false);
                caption.style.unityFontStyleAndWeight = FontStyle.Italic;
                caption.style.position = Position.Absolute; caption.style.left = 0; caption.style.right = 0; caption.style.bottom = 34;
                caption.style.unityTextAlign = TextAnchor.MiddleCenter;
                caption.style.opacity = 0;
                caption.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("opacity") };
                caption.style.transitionDuration = new List<TimeValue> { new TimeValue(0.6f, TimeUnit.Second) };
                caption.pickingMode = PickingMode.Ignore;
                root.Add(caption);
            }
            CinemaOn = on;
            barTop.style.height = on ? 120 : 0;
            barBottom.style.height = on ? 120 : 0;
            if (!on) caption.style.opacity = 0;
            game.style.opacity = on ? 0f : 1f;
        }

        VisualElement Bar(bool top)
        {
            var b = new VisualElement { pickingMode = PickingMode.Ignore };
            b.style.position = Position.Absolute; b.style.left = 0; b.style.right = 0;
            if (top) b.style.top = 0; else b.style.bottom = 0;
            b.style.height = 0;
            b.style.backgroundColor = new Color(0.005f, 0.005f, 0.01f, 1f);
            b.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("height") };
            b.style.transitionDuration = new List<TimeValue> { new TimeValue(0.7f, TimeUnit.Second) };
            root.Add(b);
            return b;
        }

        public void Caption(string text)
        {
            if (caption == null) return;
            caption.text = Ui.Fr(text);
            caption.style.opacity = text == "" ? 0f : 1f;
        }

        public void Banner(string text, Color color, float seconds = 1.8f)
        {
            banner.text = Ui.Fr(text);
            banner.style.color = color;
            if (bannerRun != null) StopCoroutine(bannerRun);
            bannerRun = StartCoroutine(Fade(banner, seconds, 1.12f));
        }

        public void Toast(string text)
        {
            toast.text = Ui.Fr(text);
            if (toastRun != null) StopCoroutine(toastRun);
            toastRun = StartCoroutine(Fade(toast, 1.2f, 1f));
        }

        IEnumerator Fade(VisualElement e, float seconds, float pop)
        {
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime / 0.25f)
            {
                e.style.opacity = t;
                float s = Mathf.Lerp(pop, 1f, t);
                e.style.scale = new Scale(new Vector3(s, s, 1));
                yield return null;
            }
            e.style.opacity = 1; e.style.scale = new Scale(Vector3.one);
            yield return new WaitForSecondsRealtime(seconds);
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime / 0.4f) { e.style.opacity = 1 - t; yield return null; }
            e.style.opacity = 0;
        }

        // --- Dés ---

        void BuildDice()
        {
            dicePanel = Ui.WoodPanel(26);
            dicePanel.pickingMode = PickingMode.Ignore;
            dicePanel.style.position = Position.Absolute; dicePanel.style.width = 520;
            dicePanel.style.left = new Length(50, LengthUnit.Percent); dicePanel.style.marginLeft = -260;
            dicePanel.style.top = 250;
            dicePanel.style.alignItems = Align.Center;
            game.Add(dicePanel);
            diceTitle = dicePanel.Put(Ui.Text("", 28, Ui.Accent, true, true));
            diceTitle.style.unityTextAlign = TextAnchor.MiddleCenter;
            dice = dicePanel.Put(new DiceStrip());
            diceResult = dicePanel.Put(Ui.Text("", 24, Ui.Ink));
            diceResult.style.unityTextAlign = TextAnchor.MiddleCenter;
            diceResult.style.minHeight = 56;
            Ui.Show(dicePanel, false);
        }

        /// Lance les dés à l'écran jusqu'aux faces tirées par les règles, montre le résultat, attend.
        public IEnumerator ShowDice(List<int> faces, string title, string result, float seconds = 1.3f)
        {
            Ui.Show(dicePanel, true);
            diceTitle.text = Ui.Fr(title);
            diceResult.text = "";
            View.Sound.Play("des");
            int n = Mathf.Max(faces.Count, 1);
            var shown = new int[n]; var angles = new float[n];
            DiceSkip = false;
            for (float t = 0; t < 0.7f && !DiceSkip; t += 0.06f)
            {
                for (int i = 0; i < n; i++) { shown[i] = UnityEngine.Random.Range(1, 7); angles[i] = UnityEngine.Random.Range(-40f, 40f) * (1 - t); }
                dice.Show(shown, angles);
                yield return new WaitForSeconds(0.06f);
            }
            for (int i = 0; i < n; i++) { shown[i] = i < faces.Count ? faces[i] : 1; angles[i] = UnityEngine.Random.Range(-6f, 6f); }
            dice.Show(shown, angles);
            diceResult.text = Ui.Fr(result);
            DiceSkip = false;
            for (float t = 0; t < seconds && !DiceSkip; t += Time.deltaTime) yield return null;
            Ui.Show(dicePanel, false);
        }

        // --- Effraction ---

        void BuildBreakIn()
        {
            breakPanel = Ui.WoodPanel(26);
            breakPanel.style.position = Position.Absolute; breakPanel.style.width = 700;
            breakPanel.style.left = new Length(50, LengthUnit.Percent); breakPanel.style.marginLeft = -350;
            breakPanel.style.bottom = 150;
            game.Add(breakPanel);
            var col = breakPanel.Put(Ui.Column(10));
            breakTitle = col.Put(Ui.Text("", 28, Ui.Accent, true, true));
            var row = col.Put(Ui.Row(12));
            row.style.alignItems = Align.Center;
            row.Put(Ui.Text("Points :", 20, Ui.Dim));
            notches = row.Put(new Notches());
            notches.Changed = v => BreakChanged?.Invoke(v);
            breakText = col.Put(Ui.Text("", 20, Ui.Ink));
            breakText.style.minHeight = 60;
            var buttons = col.Put(Ui.Row(12));
            buttons.style.justifyContent = Justify.Center;
            breakOpen = buttons.Put(Ui.BrassButton("Forcer maintenant", () => BreakConfirm?.Invoke(notches.Value, true), 20));
            breakWork = buttons.Put(Ui.BrassButton("Travailler sans ouvrir", () => BreakConfirm?.Invoke(notches.Value, false), 20));
            buttons.Put(Ui.BrassButton("Annuler", () => BreakCancel?.Invoke(), 20));
            Ui.Show(breakPanel, false);
        }

        public void OpenBreakIn(string title, int max, int start, bool worked)
        {
            breakTitle.text = Ui.Fr(title);
            notches.Min = worked ? 0 : 1;
            notches.Max = Mathf.Max(max, notches.Min);
            notches.Value = -1;
            Ui.Show(breakPanel, true);
            notches.Set(Mathf.Clamp(start, notches.Min, notches.Max));
        }

        public void SetBreakText(string text, bool canOpen, bool canWork)
        {
            breakText.text = Ui.Fr(text);
            breakOpen.SetEnabled(canOpen);
            breakWork.SetEnabled(canWork);
        }

        public void NudgeBreak(int by) { if (BreakInOpen) notches.Set(notches.Value + by); }

        public void CloseBreakIn() => Ui.Show(breakPanel, false);

        // --- Point d'exclamation au-dessus d'un garde qui repère un voleur ---

        public void Exclaim(System.Func<Vector3> where, float seconds = 1.6f, string mark = "!") => StartCoroutine(ExclaimRun(where, seconds, mark));

        IEnumerator ExclaimRun(System.Func<Vector3> where, float seconds, string mark)
        {
            var l = Ui.Text(mark, 88, mark == "!" ? Ui.Danger : Ui.Accent, true, true);
            l.style.position = Position.Absolute;
            l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.textShadow = new TextShadow { offset = new Vector2(0, 3), blurRadius = 6, color = new Color(0, 0, 0, 0.9f) };
            l.pickingMode = PickingMode.Ignore;
            tagLayer.Add(l);
            for (float t = 0; t < seconds; t += Time.unscaledDeltaTime)
            {
                var panel = root.panel;
                if (Cam != null && panel != null)
                {
                    var sp = Cam.WorldToScreenPoint(where() + Vector3.up * 2.3f);
                    var p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(sp.x, Screen.height - sp.y));
                    // Petit bond à l'apparition, puis fondu à la fin.
                    float pop = t < 0.18f ? Mathf.Lerp(0.3f, 1.25f, t / 0.18f) : Mathf.Lerp(1.25f, 1f, Mathf.Clamp01((t - 0.18f) / 0.15f));
                    l.style.left = p.x; l.style.top = p.y - 10f * Mathf.Sin(Mathf.Min(t, 0.3f) / 0.3f * Mathf.PI);
                    l.style.scale = new Scale(Vector3.one * pop);
                    l.style.opacity = Mathf.Clamp01((seconds - t) / 0.3f);
                    l.style.translate = new Translate(new Length(-50, LengthUnit.Percent), new Length(-100, LengthUnit.Percent));
                    Ui.Show(l, sp.z > 0);
                }
                yield return null;
            }
            l.RemoveFromHierarchy();
        }

        /// Texte qui monte et s'efface au-dessus d'un pion (butin gagné, par exemple).
        public void FloatText(Vector3 world, string text, Color color) => StartCoroutine(FloatRun(world, text, color));

        IEnumerator FloatRun(Vector3 world, string text, Color color)
        {
            var l = Ui.Text(text, 38, color, true, true);
            l.style.position = Position.Absolute;
            l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.backgroundColor = new Color(0.06f, 0.04f, 0.02f, 0.82f);
            Ui.Pad(l, 14, 4, 14, 6);
            Ui.Border(l, 2, color, 8);
            l.style.textShadow = new TextShadow { offset = new Vector2(0, 2), blurRadius = 5, color = new Color(0, 0, 0, 0.95f) };
            l.style.whiteSpace = WhiteSpace.NoWrap;
            l.pickingMode = PickingMode.Ignore;
            tagLayer.Add(l);
            const float seconds = 2.2f;
            for (float t = 0; t < seconds; t += Time.unscaledDeltaTime)
            {
                var panel = root.panel;
                if (Cam != null && panel != null)
                {
                    l.BringToFront();
                    var sp = Cam.WorldToScreenPoint(world + Vector3.up * (2.8f + 0.9f * t / seconds));
                    var p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(sp.x, Screen.height - sp.y));
                    l.style.left = p.x; l.style.top = p.y;
                    l.style.opacity = t < 0.2f ? t / 0.2f : Mathf.Clamp01((seconds - t) / 0.6f);
                    l.style.translate = new Translate(new Length(-50, LengthUnit.Percent), new Length(-100, LengthUnit.Percent));
                }
                yield return null;
            }
            l.RemoveFromHierarchy();
        }

        // --- Étiquettes sur la maquette ---

        public void SetTags(List<Tag> tags)
        {
            while (tagLabels.Count < tags.Count)
            {
                var l = Ui.Text("", 17, Ui.Ink, false, true);
                l.style.position = Position.Absolute;
                l.style.backgroundColor = new Color(0.08f, 0.06f, 0.04f, 0.72f);
                Ui.Pad(l, 8, 2, 8, 3);
                Ui.Border(l, 1, new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.6f), 4);
                tagLayer.Add(l); tagLabels.Add(l);
            }
            var panel = root.panel;
            // Les étiquettes ne passent jamais sous un panneau de l'interface (fiches, horloge, carnet, aide).
            var covers = new List<Rect>();
            var panels = new List<VisualElement> { log, dicePanel, breakPanel, helpPanel, actions };
            foreach (var card in cards.Children()) panels.Add(card);
            foreach (var child in game.Children()) if (child.ClassListContains("ff-panneau")) panels.Add(child);
            foreach (var child in panels)
            {
                if (child == null || child.resolvedStyle.display == DisplayStyle.None || child.resolvedStyle.opacity < 0.05f) continue;
                var r = child.worldBound;
                covers.Add(new Rect(r.x - 12, r.y - 34, r.width + 24, r.height + 40));
            }
            for (int i = 0; i < tagLabels.Count; i++)
            {
                var l = tagLabels[i];
                if (i >= tags.Count || Cam == null || panel == null) { Ui.Show(l, false); continue; }
                var sp = Cam.WorldToScreenPoint(tags[i].World);
                if (sp.z <= 0) { Ui.Show(l, false); continue; }
                var p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(sp.x, Screen.height - sp.y));
                if (HelpOpen || covers.Exists(r => r.Contains(p))) { Ui.Show(l, false); continue; }
                Ui.Show(l, true);
                l.text = Ui.Fr(tags[i].Text);
                l.style.color = tags[i].Color;
                // Un meuble déjà vidé s'efface à demi : l'œil va aux meubles encore à fouiller.
                bool faint = tags[i].Color == Ui.Dim;
                l.style.opacity = faint ? 0.55f : 1f;
                l.style.fontSize = faint ? 14 : 17;
                l.style.left = p.x; l.style.top = p.y;
                l.style.translate = new Translate(new Length(-50, LengthUnit.Percent), new Length(-100, LengthUnit.Percent));
            }
        }

        // --- Aide ---

        // --- Conseils de la première partie ---

        VisualElement advice; Label adviceText; Coroutine adviceRun;

        void BuildAdvice()
        {
            advice = Ui.WoodPanel(18, 0.96f);
            advice.style.position = Position.Absolute; advice.style.left = 16; advice.style.bottom = 120; advice.style.width = 430;
            game.Add(advice);
            advice.AddToClassList("ff-panneau");
            var head = advice.Put(Ui.Row(8));
            head.Put(Ui.Text("Conseil", 22, Ui.Accent, true, true));
            adviceText = advice.Put(Ui.Text("", 18, Ui.Ink));
            adviceText.style.whiteSpace = WhiteSpace.Normal;
            var hint = advice.Put(Ui.Text("clic pour fermer", 14, Ui.Dim));
            hint.style.alignSelf = Align.FlexEnd;
            advice.RegisterCallback<PointerDownEvent>(_ => Ui.Show(advice, false));
            Ui.Show(advice, false);
        }

        /// Montre un conseil quelques secondes (ou jusqu'au clic).
        public void Advice(string text, float seconds = 11f)
        {
            if (advice == null) BuildAdvice();
            adviceText.text = Ui.Fr(text);
            Ui.Show(advice, true);
            if (adviceRun != null) StopCoroutine(adviceRun);
            adviceRun = StartCoroutine(AdviceRun(seconds));
        }

        IEnumerator AdviceRun(float seconds)
        {
            for (float t = 0; t < 0.3f; t += Time.unscaledDeltaTime) { advice.style.opacity = t / 0.3f; advice.style.translate = new Translate(-30 * (1 - t / 0.3f), 0); yield return null; }
            advice.style.opacity = 1; advice.style.translate = new Translate(0, 0);
            yield return new WaitForSecondsRealtime(seconds);
            for (float t = 0; t < 0.4f; t += Time.unscaledDeltaTime) { advice.style.opacity = 1 - t / 0.4f; yield return null; }
            Ui.Show(advice, false);
        }

        void BuildHelp()
        {
            helpPanel = Ui.WoodPanel(30, 1f);
            helpPanel.style.position = Position.Absolute; helpPanel.style.width = 760;
            helpPanel.style.left = new Length(50, LengthUnit.Percent); helpPanel.style.marginLeft = -380; helpPanel.style.top = 140;
            game.Add(helpPanel);
            var col = helpPanel.Put(Ui.Column(8));
            col.Put(Ui.Text("Comment jouer", 34, Ui.Accent, true, true));
            foreach (var line in new[]
            {
                "<b>But</b> : entrer dans la villa, forcer les meubles, ressortir avec le butin avant l'aube (24 tours), sans se faire prendre.",
                "<b>Clic gauche</b> sur une case éclairée : y marcher (chaque case coûte un point d'action). Cases dorées : grille, mur à escalader, saut.",
                "<b>Serrures</b> (portes, fenêtres, meubles en bleu) : plus vous y passez de points, moins l'effraction fait de bruit. Vous pouvez travailler sur plusieurs tours.",
                "<b>Bruit</b> : l'onde orange montre sa portée en cases, à travers les murs. Un garde qui l'entend donne l'alerte ; ils courent alors deux fois plus vite.",
                "<b>Gardes</b> : un garde qui entre dans la pièce d'un voleur le voit et le poursuit jusqu'à l'arrêter. Le mur d'enceinte est le seul refuge ; on peut aussi l'attaquer quand il arrive.",
                "<b>Brouillard</b> : vous ne voyez que les pièces où se tiennent vos voleurs. Un garde hors de vue s'entend à 6 cases (12 en alerte) : sa silhouette bleue marque sa dernière place connue.",
                "<b>Caméra</b> : clic droit glissé pour tourner, molette pour le zoom, flèches ou ZQSD pour se déplacer, A et E pour un sixième de tour, Début pour la vue de départ.",
                "<b>Entrée</b> : fin du tour · <b>1 à 9</b> : gestes · <b>Tab</b> : voleur suivant · <b>L</b> : carnet · <b>Espace</b> enfoncée : accélérer le film · <b>Échap</b> : pause · <b>F1</b> : cette aide.",
            })
                col.Put(Ui.Text(line, 19, Ui.Ink));
            var close = col.Put(Ui.BrassButton("Compris", () => Ui.Show(helpPanel, false), 20));
            close.style.alignSelf = Align.Center; close.style.marginTop = 10;
            Ui.Show(helpPanel, false);
        }

        public void ToggleHelp() => Ui.Show(helpPanel, !HelpOpen);
        public void ShowHelp(bool on) => Ui.Show(helpPanel, on);

        // --- Passez la main ---

        void BuildPass()
        {
            passVeil = Ui.Veil(new Color(0.04f, 0.035f, 0.03f, 0.97f));
            root.Add(passVeil);
            var col = passVeil.Put(Ui.Column(30));
            col.style.alignItems = Align.Center;
            passText = col.Put(Ui.Text("", 38, Ui.Ink, true, true));
            passText.style.unityTextAlign = TextAnchor.MiddleCenter;
            col.Put(Ui.BrassButton("Je suis prêt", () => Ready?.Invoke(), 26, 280));
            Ui.Show(passVeil, false);
        }

        public void ShowPass(string text) { passText.text = Ui.Fr(text); Ui.Show(passVeil, true); }
        public void HidePass() => Ui.Show(passVeil, false);

        // --- Fin ---

        void BuildEnd()
        {
            endVeil = Ui.Veil(new Color(0.03f, 0.025f, 0.02f, 0.86f));
            root.Add(endVeil);
            endSheet = Ui.PaperPanel(80);
            endSheet.style.width = 980;
            endVeil.Add(endSheet);
            Ui.Show(endVeil, false);
        }

        /// Le rapport du casse, imprimé sur papier : une ligne par élément (titre, voleurs, bilan).
        public void ShowEnd(List<(string text, float size, bool title)> lines)
        {
            if (bannerRun != null) StopCoroutine(bannerRun);
            banner.style.opacity = 0;
            endSheet.Clear();
            var col = endSheet.Put(Ui.Column(10));
            col.style.alignItems = Align.Stretch;
            foreach (var (text, size, title) in lines)
            {
                var l = col.Put(Ui.Text(text, size, Ui.Sepia, title, title));
                if (title) l.style.unityTextAlign = TextAnchor.MiddleCenter;
            }
            var row = col.Put(Ui.Row(18));
            row.style.justifyContent = Justify.Center; row.style.marginTop = 24;
            row.Put(Ui.BrassButton("Rejouer", () => Replay?.Invoke(), 24, 220));
            row.Put(Ui.BrassButton("Menu", () => ToMenu?.Invoke(), 24, 220));
            Ui.Show(endVeil, true);
            endSheet.style.opacity = 0;
            StartCoroutine(Appear(endSheet));
        }

        IEnumerator Appear(VisualElement e)
        {
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime / 0.5f)
            {
                e.style.opacity = t;
                e.style.translate = new Translate(0, (1 - t) * 40);
                yield return null;
            }
            e.style.opacity = 1; e.style.translate = new Translate(0, 0);
        }

        public void HideEnd() => Ui.Show(endVeil, false);

        // --- Pause ---

        void BuildPause()
        {
            pauseVeil = Ui.Veil(new Color(0.03f, 0.03f, 0.05f, 0.72f));
            root.Add(pauseVeil);
            var panel = pauseVeil.Put(Ui.WoodPanel(40));
            panel.style.width = 460; panel.style.alignItems = Align.Stretch;
            var col = panel.Put(Ui.Column(14));
            var t = col.Put(Ui.Text("Pause", 44, Ui.Accent, true, true));
            t.style.unityTextAlign = TextAnchor.MiddleCenter;
            col.Put(Ui.BrassButton("Reprendre", () => Resume?.Invoke(), 24));
            col.Put(Ui.BrassButton("Aide", () => { Resume?.Invoke(); ShowHelp(true); }, 24));
            col.Put(Ui.BrassButton("Options", () => OpenOptions?.Invoke(), 24));
            col.Put(Ui.BrassButton("Abandonner le casse", () => ToMenu?.Invoke(), 24));
            col.Put(Ui.BrassButton("Quitter le jeu", () => Quit?.Invoke(), 24));
            var note = col.Put(Ui.Text("La partie est enregistrée à chaque tour : « Reprendre le casse » au menu.", 16, Ui.Dim));
            note.style.unityTextAlign = TextAnchor.MiddleCenter;
            Ui.Show(pauseVeil, false);
        }

        public void ShowPause(bool on) => Ui.Show(pauseVeil, on);

        public void ShowGame(bool on) => Ui.Show(game, on);

        float fpsTime; int fpsFrames;
        void Update()
        {
            // Carnet : une ligne qui ne tient plus en entier sous le titre sort du carnet (au lieu d'être
            // coupée ou de laisser un blanc), les suivantes remontent.
            if (logLines != null && logLines.childCount > 0 && !LogFolded)
                foreach (var line in logLines.Children())
                    if (line.resolvedStyle.display == DisplayStyle.Flex && line.layout.y < -0.5f) line.style.display = DisplayStyle.None;
            if (!View.Settings.ShowFps) { if (fps.text != "") fps.text = ""; return; }
            fpsTime += Time.unscaledDeltaTime; fpsFrames++;
            if (fpsTime >= 0.5f) { fps.text = $"{fpsFrames / fpsTime:F0} images/s"; fpsTime = 0; fpsFrames = 0; }
        }
    }
}
