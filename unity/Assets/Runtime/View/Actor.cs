using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

namespace FricFrac.View
{
    /// Personnage riggé (GLB Higgsfield importé par glTFast) et ses animations, mêlées par un graphe de
    /// Playables : chaque clip reste branché, et son poids glisse vers 1 quand on le joue. Les boucles
    /// (attente, marches, ronde, course) tournent sur elles-mêmes ; les gestes s'arrêtent sur leur fin.
    public sealed class Actor : MonoBehaviour
    {
        const float Blend = 0.2f;
        static readonly HashSet<string> Loops = new HashSet<string> { "attente", "aux_aguets", "marche_furtive", "marche_accroupie", "ronde", "course" };

        public GameObject Model;
        public string Current = "";
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        readonly Dictionary<string, int> index = new Dictionary<string, int>();
        readonly List<AnimationClipPlayable> clips = new List<AnimationClipPlayable>();
        readonly List<float> weights = new List<float>();
        bool frozen;

        /// Crée le personnage sous un parent. Null si le modèle manque.
        public static Actor Create(string model, Transform parent)
        {
            var prefab = Resources.Load<GameObject>("Models/" + model);
            if (prefab == null) return null;
            var root = new GameObject(model);
            root.transform.SetParent(parent, false);
            var a = root.AddComponent<Actor>();
            a.Model = Instantiate(prefab, root.transform);
            a.Model.name = "modele";
            Mats.Adopt(a.Model);
            foreach (var r in a.Model.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = ShadowCastingMode.On;
                if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true;
            }
            a.Setup(Resources.LoadAll<AnimationClip>("Models/" + model));
            return a;
        }

        readonly Dictionary<string, float> gait = new Dictionary<string, float>();

        /// Vitesse d'avance naturelle d'une marche jouée à 1 (unités par seconde), mesurée sur le pied
        /// gauche : son recul pendant l'appui, fois le nombre de cycles du clip. 0 pour un clip sur place.
        public float NaturalSpeed(string clip) => gait.TryGetValue(clip, out var v) ? v : 0f;

        public static float MeasureGait(GameObject model, AnimationClip clip)
        {
            Transform foot = null, hips = null;
            foreach (var t in model.GetComponentsInChildren<Transform>()) { if (t.name == "LeftFoot") foot = t; if (t.name == "Hips") hips = t; }
            if (foot == null || hips == null || clip.length <= 0f) return 0f;
            int n = Mathf.Max(60, Mathf.CeilToInt(clip.length * 40f));
            var z = new float[n + 1];
            float min = 1e9f, max = -1e9f, mean = 0f;
            for (int i = 0; i <= n; i++)
            {
                clip.SampleAnimation(model, clip.length * i / n);
                z[i] = model.transform.InverseTransformPoint(foot.position).z - model.transform.InverseTransformPoint(hips.position).z;
                min = Mathf.Min(min, z[i]); max = Mathf.Max(max, z[i]); mean += z[i];
            }
            mean /= n + 1;
            float range = max - min;
            if (range < 0.2f) return 0f;
            int changes = 0;
            for (int i = 1; i <= n; i++) if ((z[i] - mean) * (z[i - 1] - mean) < 0f) changes++;
            float cycles = Mathf.Max(1f, changes * 0.5f);
            return cycles * 2f * range / clip.length;
        }

        void Setup(AnimationClip[] all)
        {
            // Foulée des boucles qui avancent, mesurée avant que le graphe ne prenne la main sur la pose.
            foreach (var c in all)
                if (c != null && Loops.Contains(c.name) && !gait.ContainsKey(c.name)) gait[c.name] = MeasureGait(Model, c);
            var animator = Model.GetComponent<Animator>() ?? Model.AddComponent<Animator>();
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create("anim_" + name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(graph, "sortie", animator);
            var list = new List<AnimationClip>();
            foreach (var c in all) if (c != null && !index.ContainsKey(c.name)) { index[c.name] = list.Count; list.Add(c); }
            mixer = AnimationMixerPlayable.Create(graph, list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                var p = AnimationClipPlayable.Create(graph, list[i]);
                p.SetApplyFootIK(false);
                graph.Connect(p, 0, mixer, i);
                mixer.SetInputWeight(i, 0f);
                clips.Add(p);
                weights.Add(0f);
            }
            output.SetSourcePlayable(mixer);
            graph.Play();
            Play("attente", 1f, true);
            // Chacun respire à son rythme : ils ne bougent pas tous ensemble.
            if (index.TryGetValue("attente", out var k)) clips[k].SetTime(Random.value * 3f);
        }

        public bool Has(string clip) => index.ContainsKey(clip);

        public float Length(string clip) => index.TryGetValue(clip, out var i) ? clips[i].GetAnimationClip().length : 0f;

        /// Joue un clip en fondu ; instant : sans fondu. Reprend du début si ce n'est pas le clip en cours.
        public void Play(string clip, float speed = 1f, bool instant = false)
        {
            if (!index.TryGetValue(clip, out var i)) return;
            frozen = false;
            if (Current != clip) clips[i].SetTime(0);
            clips[i].SetSpeed(speed);
            Current = clip;
            if (instant)
                for (int j = 0; j < weights.Count; j++) { weights[j] = j == i ? 1f : 0f; mixer.SetInputWeight(j, weights[j]); }
        }

        /// Change la vitesse du clip en cours sans le reprendre.
        public void SetSpeed(float speed)
        {
            if (index.TryGetValue(Current, out var i)) clips[i].SetSpeed(speed);
        }

        /// Revient à l'attente, sauf s'il guette déjà.
        public void Idle()
        {
            if (Current != "attente" && Current != "aux_aguets") Play("attente");
        }

        /// Fige la pose (pion couché, silhouette).
        public void Freeze(bool on)
        {
            frozen = on;
            foreach (var c in clips) c.SetSpeed(on ? 0 : 1);
        }

        void Update()
        {
            if (!graph.IsValid() || frozen) return;
            float step = Time.deltaTime / Blend;
            int cur = index.TryGetValue(Current, out var k) ? k : -1;
            for (int i = 0; i < weights.Count; i++)
            {
                float w = Mathf.MoveTowards(weights[i], i == cur ? 1f : 0f, step);
                if (w != weights[i]) { weights[i] = w; mixer.SetInputWeight(i, w); }
                var clip = clips[i].GetAnimationClip();
                double t = clips[i].GetTime();
                if (Loops.Contains(clip.name)) { if (t > clip.length) clips[i].SetTime(t % clip.length); }
                else if (t > clip.length) clips[i].SetTime(clip.length);
            }
        }

        /// Os du squelette par son nom (RightHand…), ou null.
        public Transform Bone(string bone)
        {
            foreach (var t in Model.GetComponentsInChildren<Transform>()) if (t.name == bone) return t;
            return null;
        }

        void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }
    }
}
