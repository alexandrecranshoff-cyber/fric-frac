using System.Collections.Generic;
using UnityEngine;

namespace FricFrac.View
{
    /// Calques de cases posés sur le sol (portage de board_overlay.gd) : pièce où un garde voit, cases
    /// atteignables, onde de bruit, chemin visé, survol ; et le brouillard, voile sombre posé à hauteur
    /// des murs sur les pièces que les voleurs ne voient pas. Chaque calque est un maillage refait à la
    /// demande, une tuile hexagonale par case. Aucune règle ici.
    public sealed class Overlay : MonoBehaviour
    {
        public const string Marks = "marques", Fog = "brouillard", Guard = "piece", Reach = "portee", Noise = "bruit", Path = "chemin", Hover = "survol";
        static readonly Dictionary<string, (float h, float inset, int queue)> Layers = new Dictionary<string, (float, float, int)>
        {
            { Guard, (0.036f, 1f, 1) }, { Reach, (0.04f, 0.86f, 2) }, { Noise, (0.046f, 0.92f, 3) },
            { Path, (0.052f, 0.7f, 4) }, { Marks, (VillaView.EnclosureHeight + 0.12f, 0.46f, 6) }, { Hover, (0.058f, 0.94f, 5) }, { Fog, (VillaView.WallHeight + 0.06f, 1.0f, 20) },
        };

        VillaOutline outline;
        readonly Dictionary<string, MeshFilter> meshes = new Dictionary<string, MeshFilter>();
        readonly Dictionary<string, Dictionary<Cell, Color>> painted = new Dictionary<string, Dictionary<Cell, Color>>();

        /// Les marques du mur battent doucement, pour qu'on voie tout de suite où cliquer.
        void Update()
        {
            if (!meshes.TryGetValue(Marks, out var mf)) return;
            var mat = mf.GetComponent<MeshRenderer>().sharedMaterial;
            float a = 0.6f + 0.2f * Mathf.Sin(Time.unscaledTime * 2.6f);
            mat.SetColor("_Color", new Color(1f, 1f, 1f, a));
        }

        public static Overlay Create(Transform parent, VillaOutline outline)
        {
            var go = new GameObject("Calques");
            go.transform.SetParent(parent, false);
            var o = go.AddComponent<Overlay>();
            o.outline = outline;
            foreach (var kv in Layers)
            {
                Material mat;
                if (kv.Key == Fog)
                {
                    mat = new Material(Shader.Find("FricFrac/Fog") ?? Shader.Find("FricFrac/Overlay"));
                    mat.SetColor("_Color", new Color(0.02f, 0.03f, 0.07f, 0.8f));
                }
                else mat = Mats.Overlay(Color.white, kv.Value.queue);
                var node = Mats.Node(kv.Key, go.transform, null, mat, false);
                o.meshes[kv.Key] = node.GetComponent<MeshFilter>();
            }
            return o;
        }

        /// Peint un calque : case → couleur. Vide : efface le calque.
        public void Paint(string layer, Dictionary<Cell, Color> cells)
        {
            var mf = meshes[layer];
            if (cells == null || cells.Count == 0) { mf.sharedMesh = null; painted.Remove(layer); return; }
            if (painted.TryGetValue(layer, out var was) && Same(was, cells)) return;
            painted[layer] = new Dictionary<Cell, Color>(cells);
            var (h, inset, _) = Layers[layer];
            var kit = new MeshKit();
            foreach (var kv in cells) kit.Top(Tile(kv.Key, inset), h, kv.Value);
            var old = mf.sharedMesh;
            mf.sharedMesh = kit.Build();
            if (old != null) Destroy(old);
        }

        static bool Same(Dictionary<Cell, Color> a, Dictionary<Cell, Color> b)
        {
            if (a.Count != b.Count) return false;
            foreach (var kv in a) if (!b.TryGetValue(kv.Key, out var c) || c != kv.Value) return false;
            return true;
        }

        public void Clear(string layer) => Paint(layer, null);

        public void ClearAll() { foreach (var k in Layers.Keys) Clear(k); }

        /// Contour d'une case, rétréci vers son centre selon inset.
        public Vector2[] Tile(Cell c, float inset = 1f)
        {
            var pts = new Vector2[6];
            var mid = Vector2.zero;
            for (int i = 0; i < 6; i++) { pts[i] = outline.Corner(c, Hex.Vertices[i]); mid += pts[i]; }
            mid /= 6f;
            for (int i = 0; i < 6; i++) pts[i] = mid + (pts[i] - mid) * inset;
            return pts;
        }
    }
}
