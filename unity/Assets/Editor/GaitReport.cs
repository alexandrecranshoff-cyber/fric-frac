using System.IO;
using System.Text;
using UnityEngine;

namespace FricFrac.EditorTools
{
    /// Mesure la foulée des marches de chaque personnage : taille du modèle et recul du pied
    /// d'appui par cycle, pour régler la vitesse d'animation sur le déplacement (pas de pieds qui glissent).
    public static class GaitReport
    {
        public static void Run()
        {
            var sb = new StringBuilder();
            foreach (var name in new[] { "chatte", "apache", "gros_bras", "garde" })
            {
                var prefab = Resources.Load<GameObject>("Models/" + name);
                if (prefab == null) { sb.AppendLine(name + " : absent"); continue; }
                var go = Object.Instantiate(prefab);
                float h = 0; foreach (var r in go.GetComponentsInChildren<Renderer>()) h = Mathf.Max(h, r.bounds.max.y);
                sb.AppendLine($"{name} : hauteur {h:0.00}");
                Transform foot = null, hips = null;
                foreach (var t in go.GetComponentsInChildren<Transform>()) { if (t.name == "LeftFoot") foot = t; if (t.name == "Hips") hips = t; }
                foreach (var clip in Resources.LoadAll<AnimationClip>("Models/" + name))
                {
                    if (foot == null) break;
                    float min = 1e9f, max = -1e9f; int n = 60;
                    for (int i = 0; i <= n; i++)
                    {
                        clip.SampleAnimation(go, clip.length * i / n);
                        var p = go.transform.InverseTransformPoint(foot.position);
                        var q = go.transform.InverseTransformPoint(hips.position);
                        float z = p.z - q.z; min = Mathf.Min(min, z); max = Mathf.Max(max, z);
                    }
                    float range = max - min;
                    if (clip.name == "ronde" || clip.name == "marche_accroupie")
                    {
                        var line = new StringBuilder("    z :");
                        for (float t = 0; t < clip.length; t += 0.1f)
                        {
                            clip.SampleAnimation(go, t);
                            var p = go.transform.InverseTransformPoint(foot.position); var q = go.transform.InverseTransformPoint(hips.position);
                            line.Append($" {(p.z - q.z) * 100:0}");
                        }
                        sb.AppendLine(line.ToString());
                    }
                    sb.AppendLine($"  {clip.name} : vitesse mesurée {FricFrac.View.Actor.MeasureGait(go, clip):0.00} /s");
                    sb.AppendLine($"  {clip.name} : {clip.length:0.00} s, débattement du pied {range:0.00}, foulée estimée {2 * range:0.00} par cycle, {2 * range / clip.length:0.00} /s");
                }
                Object.DestroyImmediate(go);
            }
            File.WriteAllText("Logs/foulee.txt", sb.ToString());
        }
    }
}
