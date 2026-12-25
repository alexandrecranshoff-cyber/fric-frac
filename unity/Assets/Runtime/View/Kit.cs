using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FricFrac.View
{
    /// Repère : le plan des règles a x vers l'est et y vers le sud, une case fait 1 m de large.
    /// Dans Unity, x reste vers l'est, z va vers le nord (z = -y) et y monte.
    public static class Geo
    {
        public static Vector2 Center(Cell c) { var p = Hex.Center(c); return new Vector2((float)p.x, (float)p.y); }
        public static Vector2 Corner(Cell c, string v) { var p = Hex.Corner(c, v); return new Vector2((float)p.x, (float)p.y); }
        public static Vector3 W(Vector2 p, float h = 0f) => new Vector3(p.x, h, -p.y);
        public static Vector3 World(Cell c, float h = 0f) => W(Center(c), h);
        public static Vector2 Plan(Vector3 w) => new Vector2(w.x, -w.z);

        /// Case la plus proche d'un point du plan.
        public static Cell CellAt(Vector2 p)
        {
            int row = Mathf.RoundToInt(p.y / (1.5f * (float)Hex.Radius));
            var guess = new Cell(Mathf.RoundToInt(p.x - (row % 2 != 0 ? 0.5f : 0f)), row);
            Cell best = guess; float bd = float.MaxValue;
            foreach (var c in new List<Cell>(Hex.Neighbors(guess)) { guess })
            {
                float d = (Center(c) - p).sqrMagnitude;
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }

        public static Vector2 Ortho(Vector2 v) => new Vector2(-v.y, v.x);

        public static Vector2[] Strip(Vector2 a, Vector2 b, float width)
        {
            var across = Ortho((b - a).normalized) * width * 0.5f;
            return new[] { a - across, b - across, b + across, a + across };
        }

        public static Vector2[] Box(Vector2 center, Vector2 half, float turn = 0f)
        {
            var r = new Vector2[4];
            var corners = new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };
            float c = Mathf.Cos(turn), s = Mathf.Sin(turn);
            for (int i = 0; i < 4; i++)
            {
                var q = Vector2.Scale(corners[i], half);
                r[i] = center + new Vector2(q.x * c - q.y * s, q.x * s + q.y * c);
            }
            return r;
        }

        public static Vector2[] Disc(Vector2 center, float radius, int count = 12)
        {
            var r = new Vector2[count];
            for (int i = 0; i < count; i++) { float a = Mathf.PI * 2 * i / count; r[i] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius; }
            return r;
        }

        public static Vector2[] HexShape(Cell c, float scale = 1f)
        {
            var ce = Center(c);
            var r = new Vector2[6];
            for (int i = 0; i < 6; i++) r[i] = ce + (Corner(c, Hex.Vertices[i]) - ce) * scale;
            return r;
        }

        public static Vector2 Rotate(Vector2 v, float a) { float c = Mathf.Cos(a), s = Mathf.Sin(a); return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c); }
    }

    /// Assemble beaucoup de petits volumes en un seul maillage (portage de mesh_builder.gd).
    public sealed class MeshKit
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector3> n = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<Color> col = new List<Color>();
        readonly List<int> tri = new List<int>();
        public bool Empty => v.Count == 0;

        void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Vector2 ua, Vector2 ub, Vector2 uc, Color color)
        {
            // Unity : une face est vue de devant quand ses sommets tournent dans le sens des aiguilles d'une montre.
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0) { (b, c) = (c, b); (ub, uc) = (uc, ub); }
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            n.Add(normal); n.Add(normal); n.Add(normal);
            uv.Add(ua); uv.Add(ub); uv.Add(uc);
            col.Add(color); col.Add(color); col.Add(color);
            tri.Add(i); tri.Add(i + 1); tri.Add(i + 2);
        }

        public void Top(Vector2[] pts, float h, float tile = 1f, float turn = 0f) => Top(pts, h, Color.white, tile, turn);

        public void Top(Vector2[] pts, float h, Color color, float tile = 1f, float turn = 0f)
        {
            for (int i = 1; i < pts.Length - 1; i++)
                Tri(Geo.W(pts[0], h), Geo.W(pts[i], h), Geo.W(pts[i + 1], h), Vector3.up,
                    Geo.Rotate(pts[0], turn) / tile, Geo.Rotate(pts[i], turn) / tile, Geo.Rotate(pts[i + 1], turn) / tile, color);
        }

        public void TopFitted(Vector2[] pts, float h, Vector2 center, Vector2 half, float turn = 0f)
        {
            Vector2 U(Vector2 p) { var l = Geo.Rotate(p - center, -turn); return new Vector2(l.x / half.x, l.y / half.y) * 0.5f + new Vector2(0.5f, 0.5f); }
            for (int i = 1; i < pts.Length - 1; i++)
                Tri(Geo.W(pts[0], h), Geo.W(pts[i], h), Geo.W(pts[i + 1], h), Vector3.up, U(pts[0]), U(pts[i]), U(pts[i + 1]), Color.white);
        }

        public void Sides(Vector2[] pts, float low, float high, float tile = 1f) => Sides(pts, low, high, Color.white, tile);

        public void Sides(Vector2[] pts, float low, float high, Color color, float tile = 1f)
        {
            var centroid = Vector2.zero;
            foreach (var p in pts) centroid += p;
            centroid /= pts.Length;
            float along = 0;
            for (int i = 0; i < pts.Length; i++)
            {
                var a = pts[i]; var b = pts[(i + 1) % pts.Length];
                float len = (b - a).magnitude;
                if (len < 1e-5f) continue;
                var edgeN = Geo.Ortho((b - a) / len);
                if (Vector2.Dot(edgeN, (a + b) * 0.5f - centroid) < 0) edgeN = -edgeN;
                var normal = Geo.W(edgeN, 0).normalized;
                Vector3 A0 = Geo.W(a, low), A1 = Geo.W(a, high), B0 = Geo.W(b, low), B1 = Geo.W(b, high);
                Vector2 ua0 = new Vector2(along, low) / tile, ua1 = new Vector2(along, high) / tile;
                Vector2 ub0 = new Vector2(along + len, low) / tile, ub1 = new Vector2(along + len, high) / tile;
                Tri(A0, A1, B1, normal, ua0, ua1, ub1, color);
                Tri(A0, B1, B0, normal, ua0, ub1, ub0, color);
                along += len;
            }
        }

        public void Prism(Vector2[] pts, float low, float high, float tile = 1f) { Sides(pts, low, high, tile); Top(pts, high, tile); }
        public void Prism(Vector2[] pts, float low, float high, Color color, float tile = 1f) { Sides(pts, low, high, color, tile); Top(pts, high, color, tile); }

        public Mesh Build(bool tangents = false)
        {
            var m = new Mesh { indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(col); m.SetTriangles(tri, 0);
            if (tangents) m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }
    }

    /// Matières du jeu (URP Lit), textures lues dans Resources.
    public static class Mats
    {
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        static Shader lit, unlit;
        public static Shader Lit => lit ??= Shader.Find("Universal Render Pipeline/Lit");
        public static Shader Unlit => unlit ??= Shader.Find("Universal Render Pipeline/Unlit");

        public static Texture2D Tex(string path) => Resources.Load<Texture2D>(path);

        /// Matières modèles rangées dans Resources/Mats par Setup : elles font entrer dans la version PC le
        /// shader Lit d'URP et les variantes dont le jeu se sert (normales, émission, transparence).
        static Material Template(string name)
        {
            var t = Resources.Load<Material>("Mats/" + name);
            return t != null ? new Material(t) : new Material(Lit);
        }

        public static Material Make(Color color, Texture2D tex = null, Texture2D normal = null, float smooth = 0.15f, float metal = 0f, string template = null)
        {
            var m = Template(template ?? (normal != null ? "lit_normal" : "lit"));
            m.SetColor("_BaseColor", color);
            if (tex != null) m.SetTexture("_BaseMap", tex);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); m.SetFloat("_BumpScale", 1f); }
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            m.enableInstancing = true;
            return m;
        }

        /// Matière nommée de la villa, teintée : « parquet », « herbe »… avec ses normales si elle en a.
        public static Material Surface(string name, Color tint)
        {
            var key = name + "#" + ColorUtility.ToHtmlStringRGBA(tint);
            if (cache.TryGetValue(key, out var m)) return m;
            var pbr = Tex("Textures/Villa/" + name);
            Material mat;
            if (pbr != null) mat = Make(tint, pbr, Tex("Textures/Villa/" + name + "_normales"), Smooth(name));
            else if (name.StartsWith("tapis_")) mat = Make(tint, Tex("Textures/Decor/" + name), null, 0.05f);
            else if (name == "verre") mat = Transparent(tint, 0.9f);
            else if (name == "uni") mat = Make(tint, null, null, 0.3f);
            else if (name == "metal") mat = Make(tint, null, null, 0.55f, 0.8f);
            else mat = Make(tint, Tex("Textures/" + name), null, Smooth(name));
            cache[key] = mat;
            return mat;
        }

        static float Smooth(string name)
        {
            switch (name)
            {
                case "carrelage": return 0.55f;
                case "parquet": return 0.42f;
                case "boiserie": return 0.35f;
                case "dallage": return 0.2f;
                default: return 0.1f;
            }
        }

        public static Material Transparent(Color c, float smooth = 0.5f)
        {
            var m = Make(c, null, null, smooth, 0f, "lit_transparent");
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            return m;
        }

        /// Matière sans éclairage, transparente, pour les calques de cases (portée, chemin, bruit, brouillard).
        public static Material Overlay(Color c, int queueOffset = 0)
        {
            var sh = Shader.Find("FricFrac/Overlay") ?? Unlit;
            var m = new Material(sh);
            m.SetColor("_BaseColor", c);
            m.SetColor("_Color", c);
            if (sh == Unlit)
            {
                m.SetFloat("_Surface", 1);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            m.renderQueue = (int)RenderQueue.Transparent + queueOffset;
            return m;
        }

        public static Material Emissive(Color c, float power)
        {
            var m = Make(c, null, null, 0.6f, 0f, "lit_emission");
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * power);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeIndirectEmission;
            return m;
        }

        static readonly Dictionary<Material, Material> adopted = new Dictionary<Material, Material>();

        /// Remplace les matières glTFast d'un modèle importé par des matières URP Lit équivalentes
        /// (couleur, texture, normales, rugosité, transparence). Les graphes de shaders de glTFast ne
        /// s'affichent pas dans la version PC ; le shader Lit, lui, y entre par les matières modèles.
        public static void Adopt(GameObject root)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var src = r.sharedMaterials;
                var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++) dst[i] = Convert(src[i]);
                r.sharedMaterials = dst;
            }
        }

        static Material Convert(Material m)
        {
            if (m == null) return null;
            if (m.shader != null && m.shader.name.StartsWith("Universal Render Pipeline")) return m;
            if (adopted.TryGetValue(m, out var done)) return done;
            Texture Tex(string p) => m.HasProperty(p) ? m.GetTexture(p) : null;
            Color Col(string p, Color d) => m.HasProperty(p) ? m.GetColor(p) : d;
            float F(string p, float d) => m.HasProperty(p) ? m.GetFloat(p) : d;
            var normal = Tex("normalTexture");
            bool blend = m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") || m.renderQueue >= 3000;
            bool clip = !blend && (m.IsKeywordEnabled("_ALPHATEST_ON") || F("_AlphaClip", 0) > 0.5f);
            string template = blend ? "lit_transparent" : clip ? "lit_cutout" : normal != null ? "lit_normal" : "lit";
            var n = Template(template);
            n.name = m.name + " (Lit)";
            var color = Col("baseColorFactor", Color.white);
            n.SetColor("_BaseColor", color);
            var tex = Tex("baseColorTexture");
            if (tex != null) n.SetTexture("_BaseMap", tex);
            if (normal != null) { n.SetTexture("_BumpMap", normal); n.EnableKeyword("_NORMALMAP"); n.SetFloat("_BumpScale", F("normalTexture_scale", 1f)); }
            n.SetFloat("_Metallic", Mathf.Clamp01(F("metallicFactor", 0f)) * 0.6f);
            n.SetFloat("_Smoothness", Mathf.Clamp(1f - F("roughnessFactor", 0.7f), 0.05f, 0.7f));
            var emissive = Col("emissiveFactor", Color.black);
            if (emissive.maxColorComponent > 0.01f)
            {
                n.EnableKeyword("_EMISSION");
                n.SetColor("_EmissionColor", emissive);
                var et = Tex("emissiveTexture");
                if (et != null) n.SetTexture("_EmissionMap", et);
            }
            if (clip) { n.SetFloat("_Cutoff", F("alphaCutoff", 0.5f)); n.SetFloat("_AlphaClip", 1); n.EnableKeyword("_ALPHATEST_ON"); }
            if (F("_Cull", 2) == 0 || F("_DoubleSidedEnable", 0) > 0.5f) n.SetFloat("_Cull", 0);
            adopted[m] = n;
            return n;
        }

        public static GameObject Node(string name, Transform parent, Mesh mesh, Material mat, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }
    }
}
