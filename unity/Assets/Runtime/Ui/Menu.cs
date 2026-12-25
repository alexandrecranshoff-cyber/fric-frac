using System;
using UnityEngine;
using UnityEngine.UIElements;
using FricFrac.View;

namespace FricFrac.Ui
{
    /// Choix de partie lancé du menu.
    public sealed class StartChoice { public string Mode = "solo"; public int Players = 1; public bool Open; public bool Resume; }

    /// Écran titre (portage du menu de game_hud.gd) : la villa la nuit, le titre en Cormorant, les modes
    /// de jeu sur plaques de laiton, les options.
    public sealed class Menu : MonoBehaviour
    {
        public Action<StartChoice> Start;
        public Action Quit;
        VisualElement root, options;
        int players = 2;
        bool open;

        public static Menu Create(Transform parent, bool canResume, string resumeText)
        {
            var go = new GameObject("Menu");
            go.transform.SetParent(parent, false);
            var m = go.AddComponent<Menu>();
            m.Build(canResume, resumeText);
            return m;
        }

        static Texture2D Ramp()
        {
            var t = new Texture2D(256, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 256; x++)
            {
                float a = Mathf.Lerp(0.9f, 0f, Mathf.SmoothStep(0, 1, x / 255f));
                t.SetPixel(x, 0, new Color(0.03f, 0.03f, 0.05f, a));
            }
            t.Apply();
            return t;
        }

        void Build(bool canResume, string resumeText)
        {
            root = Ui.Document(gameObject, 20);
            var bg = new VisualElement { pickingMode = PickingMode.Position };
            Ui.Fill(bg);
            var pic = Resources.Load<Texture2D>("Ui/menu_fond");
            if (pic != null) { bg.style.backgroundImage = pic; bg.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover); }
            else bg.style.backgroundColor = Ui.Hex("0b1020");
            root.Add(bg);
            var shade = new VisualElement { pickingMode = PickingMode.Ignore };
            shade.style.position = Position.Absolute; shade.style.left = 0; shade.style.top = 0; shade.style.bottom = 0; shade.style.width = 1000;
            shade.style.backgroundImage = Ramp();
            root.Add(shade);
            var box = Ui.Column(14);
            box.style.position = Position.Absolute; box.style.left = 120; box.style.width = 520;
            box.style.top = 0; box.style.bottom = 0; box.style.justifyContent = Justify.Center;
            root.Add(box);
            var title = box.Put(Ui.Text("Fric-Frac", 118, Ui.Accent, true, true));
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            Ui.Outline(title, 0.12f);
            var sub = box.Put(Ui.Text("Un cambriolage à Neuilly, la nuit", 32, Ui.Ink, true));
            sub.style.unityTextAlign = TextAnchor.MiddleCenter; sub.style.unityFontStyleAndWeight = FontStyle.Italic;
            sub.style.marginBottom = 28;
            if (canResume)
            {
                var r = box.Put(Ui.BrassButton("Reprendre le casse", () => Start?.Invoke(new StartChoice { Resume = true }), 26));
                var note = box.Put(Ui.Text(resumeText, 17, Ui.Dim));
                note.style.unityTextAlign = TextAnchor.MiddleCenter; note.style.marginTop = -8;
            }
            box.Put(Ui.BrassButton("Le casse, en solo", () => Start?.Invoke(new StartChoice { Mode = "solo", Open = open }), 26));
            box.Put(Ui.BrassButton("Le casse du jour", () => Start?.Invoke(new StartChoice { Mode = "jour", Open = open }), 26));
            var row = box.Put(Ui.Row(12));
            row.style.alignItems = Align.Center;
            var turns = row.Put(Ui.BrassButton("Tour de rôle", () => Start?.Invoke(new StartChoice { Mode = "tour_de_role", Players = players, Open = open }), 26));
            turns.style.flexGrow = 1;
            var count = Ui.Text($"{players} joueurs", 22, Ui.Ink, false, true);
            row.Put(Ui.TextButton("−", () => { players = Mathf.Max(2, players - 1); count.text = $"{players} joueurs"; }, 30));
            row.Put(count);
            row.Put(Ui.TextButton("+", () => { players = Mathf.Min(6, players + 1); count.text = $"{players} joueurs"; }, 30));
            var openBox = box.Put(Ui.TextButton("", null, 21));
            void Paint() => openBox.text = Ui.Fr("Plateau ouvert (tout est visible) : " + (open ? "oui" : "non"));
            Paint();
            openBox.clicked += () => { open = !open; Paint(); };
            openBox.style.alignSelf = Align.Center;
            // Talents des voleurs : option hors règles du livret, gardée dans les réglages.
            var talentBox = box.Put(Ui.TextButton("", null, 21));
            void PaintT() => talentBox.text = Ui.Fr("Talents des voleurs (hors livret) : " + (View.Settings.Talents ? "oui" : "non"));
            PaintT();
            talentBox.clicked += () => { View.Settings.Talents = !View.Settings.Talents; PaintT(); };
            talentBox.style.alignSelf = Align.Center;
            // Allure des gardes : le réglage du jeu vidéo par défaut, celle du livret pour une nuit plus clémente en solo.
            var paceBox = box.Put(Ui.TextButton("", null, 21));
            string[] paces = { "livret", "jeu", "vive" };
            string[] paceNames = { "Gardes au pas du livret (règle d'origine)", "Gardes au pas du jeu (plus dur)", "Gardes vifs (difficile)" };
            void PaintPace() => paceBox.text = Ui.Fr("‹  " + paceNames[System.Array.IndexOf(paces, View.Settings.Pace) < 0 ? 0 : System.Array.IndexOf(paces, View.Settings.Pace)] + "  ›");
            PaintPace();
            paceBox.clicked += () => { int i = System.Array.IndexOf(paces, View.Settings.Pace); View.Settings.Pace = paces[(i + 1 + paces.Length) % paces.Length]; PaintPace(); };
            paceBox.style.alignSelf = Align.Center; paceBox.style.marginTop = -6;
            var bottom = box.Put(Ui.Row(12));
            bottom.Put(Ui.BrassButton("Options", () => Ui.Show(options, true), 24)).style.flexGrow = 1;
            bottom.Put(Ui.BrassButton("Quitter", () => Quit?.Invoke(), 24)).style.flexGrow = 1;
            var credits = Ui.Text("D'après « Fric-Frac », jeu de plateau paru dans Jeux & Stratégie n° 16 (1982). Version Unity.", 15, Ui.Dim);
            credits.style.position = Position.Absolute; credits.style.left = 24; credits.style.bottom = 14;
            root.Add(credits);
            options = OptionsPanel.Build(() => Ui.Show(options, false));
            root.Add(options);
            Ui.Show(options, false);
        }
    }

    /// Panneau des options, ouvert du menu ou de la pause : volumes, qualité graphique, écran.
    public static class OptionsPanel
    {
        /// Prévenu quand le joueur change d'ambiance, pour l'appliquer tout de suite.
        public static Action<string> AmbienceChanged;
        public static VisualElement Build(Action close)
        {
            var veil = Ui.Veil(new Color(0.03f, 0.03f, 0.05f, 0.6f));
            var panel = veil.Put(Ui.WoodPanel(40));
            panel.style.width = 620;
            var col = panel.Put(Ui.Column(16));
            var t = col.Put(Ui.Text("Options", 44, Ui.Accent, true, true));
            t.style.unityTextAlign = TextAnchor.MiddleCenter;
            Slider(col, "Musique", Settings.Music, v => Settings.Music = v);
            Slider(col, "Bruitages", Settings.Effects, v => { Settings.Effects = v; Sound.Play("butin", -6f); });
            var q = col.Put(Ui.BrassButton("", null, 22));
            void PaintQ() => q.text = Ui.Fr("Qualité graphique : " + Settings.Qualities[Settings.Quality]);
            PaintQ();
            q.clicked += () => { Settings.Quality = (Settings.Quality + 1) % Settings.Qualities.Length; PaintQ(); };
            var fs = col.Put(Ui.BrassButton("", null, 22));
            void PaintF() => fs.text = Ui.Fr("Affichage : " + (Settings.Fullscreen ? "plein écran" : "fenêtre"));
            PaintF();
            fs.clicked += () => { Settings.Fullscreen = !Settings.Fullscreen; PaintF(); };
            var fp = col.Put(Ui.BrassButton("", null, 22));
            void PaintP() => fp.text = Ui.Fr("Images par seconde : " + (Settings.ShowFps ? "affichées" : "cachées"));
            PaintP();
            fp.clicked += () => { Settings.ShowFps = !Settings.ShowFps; PaintP(); };
            var cu = col.Put(Ui.BrassButton("", null, 22));
            void PaintC() => cu.text = Ui.Fr("Gros plans : " + (Settings.CloseUps ? "oui" : "non"));
            PaintC();
            cu.clicked += () => { Settings.CloseUps = !Settings.CloseUps; PaintC(); };
            var am = col.Put(Ui.BrassButton("", null, 22));
            void PaintA() => am.text = Ui.Fr("Ambiance : " + Settings.AmbienceNames[Mathf.Max(0, Array.IndexOf(Settings.Ambiences, Settings.Ambience))]);
            PaintA();
            am.clicked += () =>
            {
                int i = Array.IndexOf(Settings.Ambiences, Settings.Ambience);
                Settings.Ambience = Settings.Ambiences[(i + 1 + Settings.Ambiences.Length) % Settings.Ambiences.Length];
                PaintA();
                AmbienceChanged?.Invoke(Settings.Ambience);
            };
            var op = col.Put(Ui.BrassButton("", null, 22));
            void PaintO() => op.text = Ui.Fr("Ouverture mise en scène : " + (Settings.Intro ? "oui" : "non"));
            PaintO();
            op.clicked += () => { Settings.Intro = !Settings.Intro; PaintO(); };
            var back = col.Put(Ui.BrassButton("Fermer", close, 24));
            back.style.marginTop = 10;
            return veil;
        }

        static void Slider(VisualElement col, string name, float value, Action<float> changed)
        {
            var row = col.Put(Ui.Row(12));
            row.style.alignItems = Align.Center;
            var l = row.Put(Ui.Text(name, 22, Ui.Ink));
            l.style.width = 140;
            var n = row.Put(new Notches { Min = 0, Max = 10 });
            n.Value = Mathf.RoundToInt(value * 10);
            n.Changed = v => changed(v / 10f);
        }
    }
}
