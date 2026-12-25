using System;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using TextElement = UnityEngine.UIElements.TextElement;

namespace FricFrac.Ui
{
    /// Charte de l'interface (portage du thème de game_hud.gd) : bois verni à filets de laiton, papier
    /// vergé, plaques de laiton, Garamond pour le texte et Cormorant pour les titres. Tout est construit
    /// en code avec UI Toolkit, sans feuille de style.
    public static class Ui
    {
        public static readonly Color Ink = Hex("f3ead6"), Dim = Hex("b9ad96"), Accent = Hex("d9a441"), Danger = Hex("d8553f");
        public static readonly Color Sepia = Hex("2e2013"), Good = Hex("8fc27a"), Shade = new Color(0.03f, 0.03f, 0.05f, 0.72f);

        public static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }
        public static string Html(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

        static FontAsset body, title;
        static Texture2D wood, paper, brass;
        public static FontAsset Body => body ??= MakeFont("Fonts/eb_garamond");
        public static FontAsset Title => title ??= MakeFont("Fonts/cormorant_garamond");
        public static Texture2D Wood => wood ??= Resources.Load<Texture2D>("Ui/panneau_bois");
        public static Texture2D Paper => paper ??= Resources.Load<Texture2D>("Ui/panneau_papier");
        public static Texture2D Brass => brass ??= Resources.Load<Texture2D>("Ui/bouton_laiton");

        static FontAsset MakeFont(string path)
        {
            var f = Resources.Load<Font>(path);
            if (f == null) return null;
            var a = FontAsset.CreateFontAsset(f);
            if (a != null) a.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            return a;
        }

        static PanelSettings settings;
        /// L'interface est dessinée pour 1920 × 1080 et suit la taille de la fenêtre.
        public static VisualElement Document(GameObject host, int order)
        {
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PanelSettings>();
                settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                settings.referenceResolution = new Vector2Int(1920, 1080);
                settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
                settings.match = 0.5f;
                settings.clearColor = false;
            }
            var doc = host.AddComponent<UIDocument>();
            var ps = UnityEngine.Object.Instantiate(settings);
            ps.sortingOrder = order;
            doc.panelSettings = ps;
            var root = doc.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.style.flexGrow = 1;
            return root;
        }

        public static T Put<T>(this VisualElement parent, T child) where T : VisualElement { parent.Add(child); return child; }

        public static VisualElement Box(FlexDirection dir, float gap = 0, bool pick = false)
        {
            var e = new VisualElement { pickingMode = pick ? PickingMode.Position : PickingMode.Ignore };
            e.style.flexDirection = dir;
            if (gap > 0) e.Gap(gap);
            return e;
        }
        public static VisualElement Row(float gap = 0) => Box(FlexDirection.Row, gap);
        public static VisualElement Column(float gap = 0) => Box(FlexDirection.Column, gap);

        /// Espace entre les enfants.
        public static void Gap(this VisualElement e, float gap)
        {
            e.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                bool row = e.resolvedStyle.flexDirection == FlexDirection.Row;
                int i = 0;
                foreach (var c in e.Children())
                {
                    if (c.resolvedStyle.display == DisplayStyle.None) continue;
                    if (row) c.style.marginLeft = i == 0 ? 0 : gap; else c.style.marginTop = i == 0 ? 0 : gap;
                    i++;
                }
            });
        }

        /// Espaces insécables devant la ponctuation double, à la française.
        public static string Fr(string t) => t?.Replace(" :", "\u00a0:").Replace(" !", "\u00a0!").Replace(" ?", "\u00a0?").Replace(" ;", "\u00a0;").Replace("« ", "«\u00a0").Replace(" »", "\u00a0»");

        public static Label Text(string text, float size, Color? color = null, bool titleFont = false, bool bold = false)
        {
            var l = new Label(Fr(text)) { pickingMode = PickingMode.Ignore, enableRichText = true };
            Style(l, size, color ?? Ink, titleFont);
            if (bold) l.style.unityFontStyleAndWeight = FontStyle.Bold;
            return l;
        }

        public static void Style(TextElement l, float size, Color color, bool titleFont)
        {
            var f = titleFont ? Title : Body;
            if (f != null) l.style.unityFontDefinition = FontDefinition.FromSDFFont(f);
            l.style.fontSize = size;
            l.style.color = color;
            Pad(l, 0);
            l.style.marginLeft = l.style.marginRight = l.style.marginTop = l.style.marginBottom = 0;
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            l.style.whiteSpace = WhiteSpace.Normal;
        }

        public static void Outline(TextElement l, float width, Color? color = null)
        {
            l.style.unityTextOutlineWidth = width;
            l.style.unityTextOutlineColor = color ?? new Color(0, 0, 0, 0.85f);
            l.style.textShadow = new TextShadow { offset = new Vector2(1, 2), blurRadius = 3, color = new Color(0, 0, 0, 0.7f) };
        }

        public static void Pad(VisualElement e, float all) => Pad(e, all, all, all, all);
        public static void Pad(VisualElement e, float l, float t, float r, float b)
        {
            e.style.paddingLeft = l; e.style.paddingTop = t; e.style.paddingRight = r; e.style.paddingBottom = b;
        }

        public static void Border(VisualElement e, float width, Color color, float radius)
        {
            e.style.borderLeftWidth = e.style.borderRightWidth = e.style.borderTopWidth = e.style.borderBottomWidth = width;
            e.style.borderLeftColor = e.style.borderRightColor = e.style.borderTopColor = e.style.borderBottomColor = color;
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = radius;
        }

        static void Slice(VisualElement e, Texture2D tex, int lr, int tb, Color tint)
        {
            if (tex == null) return;
            e.style.backgroundImage = tex;
            e.style.unitySliceLeft = lr; e.style.unitySliceRight = lr;
            e.style.unitySliceTop = tb; e.style.unitySliceBottom = tb;
            e.style.unityBackgroundImageTintColor = tint;
        }

        /// Panneau de bois verni à filets de laiton ; il retient la souris.
        public static VisualElement WoodPanel(float pad = 22, float alpha = 0.95f)
        {
            var e = new VisualElement { pickingMode = PickingMode.Position };
            if (Wood != null) Slice(e, Wood, 30, 30, new Color(1, 1, 1, alpha));
            else { e.style.backgroundColor = new Color(0.16f, 0.1f, 0.06f, alpha); Border(e, 2, Accent, 6); }
            Pad(e, pad);
            return e;
        }

        /// Feuille de papier vergé (rapport de fin, notice).
        public static VisualElement PaperPanel(float pad = 70)
        {
            var e = new VisualElement { pickingMode = PickingMode.Position };
            if (Paper != null) Slice(e, Paper, 80, 80, Color.white);
            else e.style.backgroundColor = Hex("e9dcc0");
            Pad(e, pad);
            return e;
        }

        /// Plaque de laiton : s'éclaire au survol, s'enfonce au clic, ternit quand elle est inactive.
        public static Button BrassButton(string text, Action clicked, float size = 22, float minWidth = 0)
        {
            var b = new Button { text = Fr(text), focusable = false };
            b.ClearClassList();
            Style(b, size, Sepia, true);
            b.style.unityFontStyleAndWeight = FontStyle.Bold;
            b.style.unityTextAlign = TextAnchor.MiddleCenter;
            b.style.whiteSpace = WhiteSpace.NoWrap;
            if (Brass != null) Slice(b, Brass, 26, 22, Color.white);
            else { b.style.backgroundColor = Hex("c9a24a"); Border(b, 2, Sepia, 6); }
            Pad(b, 26, 10, 26, 12);
            if (minWidth > 0) b.style.minWidth = minWidth;
            bool over = false, down = false;
            void Paint()
            {
                // Laiton bruni et lettres crème : le texte se lit d'un coup d'œil sur le motif du bouton.
                var c = new Color(0.62f, 0.58f, 0.52f);
                if (!b.enabledSelf) c = new Color(0.36f, 0.34f, 0.32f, 0.85f);
                else if (down) c = new Color(0.5f, 0.46f, 0.4f);
                else if (over) c = new Color(0.82f, 0.77f, 0.68f);
                b.style.unityBackgroundImageTintColor = c;
                b.style.translate = new Translate(0, down ? 2 : 0);
                b.style.color = b.enabledSelf ? new Color(1f, 0.94f, 0.8f) : new Color(0.7f, 0.66f, 0.6f, 0.7f);
                b.style.textShadow = new TextShadow { offset = new Vector2(0, 2), blurRadius = 3, color = new Color(0.05f, 0.03f, 0.01f, 0.95f) };
            }
            b.RegisterCallback<PointerEnterEvent>(_ => { over = true; Paint(); if (b.enabledSelf) View.Sound.Play("tiroir", -26f, 0.2f); });
            b.RegisterCallback<PointerLeaveEvent>(_ => { over = false; down = false; Paint(); });
            b.RegisterCallback<PointerDownEvent>(_ => { down = true; Paint(); }, TrickleDown.TrickleDown);
            b.RegisterCallback<PointerUpEvent>(_ => { down = false; Paint(); }, TrickleDown.TrickleDown);
            b.RegisterCallback<AttachToPanelEvent>(_ => Paint());
            b.schedule.Execute(Paint).Every(200);
            if (clicked != null) b.clicked += () => { View.Sound.Play("porte", -20f, 0.1f); clicked(); };
            return b;
        }

        /// Bouton discret, texte seul (liens du menu, fermer).
        public static Button TextButton(string text, Action clicked, float size = 22, Color? color = null)
        {
            var b = new Button { text = Fr(text), focusable = false };
            b.ClearClassList();
            var c0 = color ?? Ink;
            Style(b, size, c0, false);
            b.style.unityTextAlign = TextAnchor.MiddleCenter;
            b.style.backgroundColor = Color.clear;
            Pad(b, 8, 4, 8, 4);
            b.RegisterCallback<PointerEnterEvent>(_ => b.style.color = Accent);
            b.RegisterCallback<PointerLeaveEvent>(_ => b.style.color = c0);
            if (clicked != null) b.clicked += clicked;
            return b;
        }

        public static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        public static bool Shown(VisualElement e) => e.resolvedStyle.display != DisplayStyle.None && e.style.display != DisplayStyle.None;

        public static void Fill(VisualElement e)
        {
            e.style.position = Position.Absolute;
            e.style.left = e.style.top = e.style.right = e.style.bottom = 0;
        }

        public static VisualElement Veil(Color color)
        {
            var e = new VisualElement { pickingMode = PickingMode.Position };
            Fill(e);
            e.style.backgroundColor = color;
            e.style.alignItems = Align.Center;
            e.style.justifyContent = Justify.Center;
            return e;
        }

        public static string Money(int n)
        {
            var d = n.ToString();
            var s = new System.Text.StringBuilder();
            for (int i = 0; i < d.Length; i++) { if (i > 0 && (d.Length - i) % 3 == 0) s.Append('\u202f'); s.Append(d[i]); }
            return s.ToString();
        }

        public static string Cells(int n) => $"{n} case{(n == 1 ? "" : "s")}";
        public static string Points(int n) => $"{n} point{(n == 1 ? "" : "s")}";
    }

    /// Curseur à crans dessiné en code (points d'effraction) : rail de laiton, bouton rond, graduations.
    public sealed class Notches : VisualElement
    {
        public int Min, Max = 6, Value;
        public Action<int> Changed;
        bool dragging;

        public Notches()
        {
            style.height = 46;
            style.flexGrow = 1;
            pickingMode = PickingMode.Position;
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(e => { dragging = true; this.CapturePointer(e.pointerId); Pick(e.localPosition.x); });
            RegisterCallback<PointerMoveEvent>(e => { if (dragging) Pick(e.localPosition.x); });
            RegisterCallback<PointerUpEvent>(e => { dragging = false; this.ReleasePointer(e.pointerId); });
        }

        float X(int v) { float w = contentRect.width - 40; return 20 + (Max > Min ? (v - Min) / (float)(Max - Min) : 0) * w; }

        void Pick(float x)
        {
            float w = contentRect.width - 40;
            int v = Mathf.Clamp(Mathf.RoundToInt(Min + (x - 20) / Mathf.Max(w, 1) * (Max - Min)), Min, Max);
            Set(v);
        }

        public void Set(int v)
        {
            v = Mathf.Clamp(v, Min, Max);
            if (v == Value) { MarkDirtyRepaint(); return; }
            Value = v;
            MarkDirtyRepaint();
            View.Sound.Play("crochetage", -18f, 0.15f);
            Changed?.Invoke(v);
        }

        void Draw(MeshGenerationContext ctx)
        {
            var p = ctx.painter2D;
            float y = contentRect.height * 0.5f;
            p.lineWidth = 6; p.strokeColor = new Color(0.12f, 0.08f, 0.05f, 0.9f); p.lineCap = LineCap.Round;
            p.BeginPath(); p.MoveTo(new Vector2(X(Min), y)); p.LineTo(new Vector2(X(Max), y)); p.Stroke();
            p.lineWidth = 6; p.strokeColor = Ui.Accent;
            p.BeginPath(); p.MoveTo(new Vector2(X(Min), y)); p.LineTo(new Vector2(X(Value), y)); p.Stroke();
            for (int v = Min; v <= Max; v++)
            {
                p.fillColor = v <= Value ? Ui.Accent : new Color(0.5f, 0.42f, 0.3f);
                p.BeginPath(); p.Arc(new Vector2(X(v), y), 5, 0, 360); p.Fill();
            }
            p.fillColor = Ui.Hex("f0d58a"); p.strokeColor = Ui.Sepia; p.lineWidth = 2;
            p.BeginPath(); p.Arc(new Vector2(X(Value), y), 13, 0, 360); p.Fill(); p.Stroke();
        }
    }

    /// Dés d'os à points noirs (le 1 en rouge), qui roulent puis s'arrêtent sur les faces tirées.
    public sealed class DiceStrip : VisualElement
    {
        int[] faces = new int[0];
        float[] spin = new float[0];
        public bool Rolling;

        public DiceStrip()
        {
            style.height = 110;
            style.alignSelf = Align.Stretch;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public void Show(int[] shown, float[] angles) { faces = shown; spin = angles; MarkDirtyRepaint(); }

        void Draw(MeshGenerationContext ctx)
        {
            var p = ctx.painter2D;
            float size = 78, gap = 26;
            float total = faces.Length * size + (faces.Length - 1) * gap;
            float x0 = (contentRect.width - total) * 0.5f, y = contentRect.height * 0.5f;
            for (int i = 0; i < faces.Length; i++)
            {
                var c = new Vector2(x0 + i * (size + gap) + size * 0.5f, y);
                float a = i < spin.Length ? spin[i] : 0f;
                // Ombre, puis le dé.
                Square(p, c + new Vector2(4, 6), size, a, new Color(0, 0, 0, 0.4f));
                Square(p, c, size, a, Ui.Hex("efe6cf"));
                foreach (var pip in Pips(faces[i]))
                {
                    var q = Rotate(pip * size * 0.27f, a) + c;
                    p.fillColor = faces[i] == 1 ? Ui.Hex("a8261b") : Ui.Hex("1d1510");
                    p.BeginPath(); p.Arc(q, size * (faces[i] == 1 ? 0.11f : 0.085f), 0, 360); p.Fill();
                }
            }
        }

        static Vector2 Rotate(Vector2 v, float deg) { float r = deg * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r); return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c); }

        static void Square(Painter2D p, Vector2 c, float size, float a, Color color)
        {
            float h = size * 0.5f, r = size * 0.16f;
            p.fillColor = color;
            p.BeginPath();
            int n = 0;
            for (int k = 0; k < 4; k++)
            {
                var corner = new Vector2(k == 0 || k == 3 ? -h : h, k < 2 ? -h : h);
                var inA = corner + (k == 0 ? new Vector2(0, r) : k == 1 ? new Vector2(-r, 0) : k == 2 ? new Vector2(0, -r) : new Vector2(r, 0));
                var outB = corner + (k == 0 ? new Vector2(r, 0) : k == 1 ? new Vector2(0, r) : k == 2 ? new Vector2(-r, 0) : new Vector2(0, -r));
                if (n++ == 0) p.MoveTo(Rotate(inA, a) + c); else p.LineTo(Rotate(inA, a) + c);
                p.ArcTo(Rotate(corner, a) + c, Rotate(outB, a) + c, r);
            }
            p.ClosePath();
            p.Fill();
        }

        static Vector2[] Pips(int f)
        {
            Vector2 C = Vector2.zero, TL = new Vector2(-1, -1), TR = new Vector2(1, -1), BL = new Vector2(-1, 1), BR = new Vector2(1, 1), L = new Vector2(-1, 0), R = new Vector2(1, 0);
            switch (f)
            {
                case 1: return new[] { C };
                case 2: return new[] { TL, BR };
                case 3: return new[] { TL, C, BR };
                case 4: return new[] { TL, TR, BL, BR };
                case 5: return new[] { TL, TR, C, BL, BR };
                default: return new[] { TL, TR, L, R, BL, BR };
            }
        }
    }
}
