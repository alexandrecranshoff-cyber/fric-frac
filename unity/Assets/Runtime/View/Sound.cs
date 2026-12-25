using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FricFrac.View
{
    /// Réglages du joueur, gardés d'une partie à l'autre (PlayerPrefs) : volumes, qualité, écran.
    public static class Settings
    {
        public static readonly string[] Qualities = { "Basse", "Moyenne", "Haute", "Maximale" };
        public static float Music { get => PlayerPrefs.GetFloat("musique", 0.8f); set { PlayerPrefs.SetFloat("musique", value); Sound.Refresh(); } }
        public static float Effects { get => PlayerPrefs.GetFloat("bruitages", 1f); set { PlayerPrefs.SetFloat("bruitages", value); Sound.Refresh(); } }
        public static int Quality { get => PlayerPrefs.GetInt("qualite", 3); set { PlayerPrefs.SetInt("qualite", value); Changed?.Invoke(); } }
        public static bool Fullscreen { get => PlayerPrefs.GetInt("plein_ecran", 1) == 1; set { PlayerPrefs.SetInt("plein_ecran", value ? 1 : 0); ApplyWindow(); } }
        public static bool ShowFps { get => PlayerPrefs.GetInt("fps", 0) == 1; set => PlayerPrefs.SetInt("fps", value ? 1 : 0); }
        /// Vitesse du film des gestes : 1 normal, 2 rapide.
        public static float Speed { get => PlayerPrefs.GetFloat("vitesse", 1f); set => PlayerPrefs.SetFloat("vitesse", value); }
        /// Allure des gardes pour les nouvelles parties : « jeu » (six cases par tour de table, défaut),
        /// « livret » (une case par voleur, comme le livret) ou « vive » (huit cases).
        /// Gros plans de la caméra pendant les effractions et les combats (option, activée par défaut).
        public static bool CloseUps { get => PlayerPrefs.GetInt("gros_plans", 1) == 1; set => PlayerPrefs.SetInt("gros_plans", value ? 1 : 0); }
        /// Ouverture mise en scène au début de chaque casse (option, activée par défaut).
        public static bool Intro { get => PlayerPrefs.GetInt("ouverture", 1) == 1; set => PlayerPrefs.SetInt("ouverture", value ? 1 : 0); }
        /// Talents des voleurs (hors livret, activés par défaut depuis le choix d'Alexandre du 25 décembre).
        public static bool Talents { get => PlayerPrefs.GetInt("talents", 1) == 1; set => PlayerPrefs.SetInt("talents", value ? 1 : 0); }
        /// Ambiance lumineuse : nuit (réglage d'origine), lune (froide et claire), lampes (chaude, intime).
        public static readonly string[] Ambiences = { "nuit", "lune", "lampes" };
        public static readonly string[] AmbienceNames = { "nuit bleue (d'origine)", "clair de lune", "lampes à pétrole" };
        public static string Ambience { get => PlayerPrefs.GetString("ambiance", "nuit"); set => PlayerPrefs.SetString("ambiance", value); }
        public static string Pace { get => PlayerPrefs.GetString("allure", "livret"); set => PlayerPrefs.SetString("allure", value); }
        public static System.Action Changed;

        public static void ApplyWindow()
        {
            if (Application.isEditor) return;
            if (Fullscreen) Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
            else Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
        }
    }

    /// Sons de la partie (portage de game_audio.gd) : musique (menu, nuit, alerte) en fondu enchaîné,
    /// ambiance du jardin, bruitages ponctuels et pas en boucle pendant une marche. Aucun effet sur les règles.
    public sealed class Sound : MonoBehaviour
    {
        const float Fade = 2f;
        static Sound instance;
        readonly AudioSource[] music = new AudioSource[2];
        int musicIndex;
        string musicName = "";
        AudioSource ambience;
        readonly List<AudioSource> voices = new List<AudioSource>();
        int nextVoice;
        readonly Dictionary<int, AudioSource> steps = new Dictionary<int, AudioSource>();
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        readonly float[] musicLevel = new float[2];

        static Sound Get()
        {
            if (instance != null) return instance;
            var go = new GameObject("Sons");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<Sound>();
            for (int i = 0; i < 2; i++) { instance.music[i] = instance.Source(true); }
            instance.ambience = instance.Source(true);
            for (int i = 0; i < 10; i++) instance.voices.Add(instance.Source(false));
            return instance;
        }

        AudioSource Source(bool loop)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.spatialBlend = 0f;
            return s;
        }

        /// Sons joués en boucle : leur raccord est fondu à la première lecture.
        static readonly HashSet<string> Loops = new HashSet<string> { "menu", "nuit", "alerte", "ambiance_nuit", "pas_garde", "pas_voleur" };

        AudioClip Clip(string name)
        {
            if (!clips.TryGetValue(name, out var c))
            {
                c = Resources.Load<AudioClip>("Audio/" + name);
                if (c != null && Loops.Contains(name)) c = Seamless(c);
                clips[name] = c;
            }
            return c;
        }

        /// Mesure de la nuit (Editor/AudioReport) : « menu », « alerte » et « pas_garde » sautent au raccord
        /// fin → début, ce qui s'entend comme un clic à chaque tour de boucle. On fond les 40 dernières
        /// millisecondes dans le début : la boucle devient continue. Sans effet si le son ne se lit pas.
        static AudioClip Seamless(AudioClip clip)
        {
            try
            {
                int ch = clip.channels, frames = clip.samples;
                int fade = Mathf.Min(frames / 4, clip.frequency * 40 / 1000);
                if (fade < 16 || !clip.LoadAudioData()) return clip;
                var data = new float[frames * ch];
                if (!clip.GetData(data, 0)) return clip;
                int keep = frames - fade;
                var outData = new float[keep * ch];
                System.Array.Copy(data, outData, keep * ch);
                for (int i = 0; i < fade; i++)
                {
                    float w = (float)i / fade;
                    for (int c = 0; c < ch; c++)
                        outData[i * ch + c] = data[i * ch + c] * w + data[(keep + i) * ch + c] * (1 - w);
                }
                var made = AudioClip.Create(clip.name, keep, ch, clip.frequency, false);
                made.SetData(outData, 0);
                Debug.Log($"FRICFRAC boucle fondue : {clip.name} ({fade} trames)");
                return made;
            }
            catch (System.Exception e) { Debug.LogWarning("FRICFRAC boucle non fondue " + clip.name + " : " + e.Message); return clip; }
        }

        static float Db(float db) => Mathf.Pow(10f, db / 20f);

        /// Joue un bruitage une fois, avec une hauteur un peu variée pour qu'un son répété ne lasse pas.
        public static void Play(string name, float db = 0f, float spread = 0.06f)
        {
            var s = Get();
            var clip = s.Clip(name);
            if (clip == null) return;
            var v = s.voices[s.nextVoice];
            s.nextVoice = (s.nextVoice + 1) % s.voices.Count;
            v.clip = clip;
            v.volume = Db(db) * Settings.Effects;
            v.pitch = 1f + Random.Range(-spread, spread);
            v.Play();
        }

        /// Pas en boucle tant que le pion marche ; key distingue les marcheurs.
        public static void StartSteps(int key, string name, float db = 0f)
        {
            var s = Get();
            if (!s.steps.TryGetValue(key, out var p)) s.steps[key] = p = s.Source(true);
            var clip = s.Clip(name);
            if (clip == null) return;
            p.volume = Db(db) * Settings.Effects;
            if (p.isPlaying && p.clip == clip) return;
            p.clip = clip;
            // Chaque marche reprend la boucle ailleurs : deux pas de suite ne sonnent pas pareil.
            p.time = Random.value * clip.length * 0.9f;
            p.Play();
        }

        public static void StopSteps(int key)
        {
            var s = Get();
            if (s.steps.TryGetValue(key, out var p) && p.isPlaying) s.StartCoroutine(s.FadeOut(p, 0.15f));
        }

        public static void StopAllSteps() { foreach (var p in Get().steps.Values) p.Stop(); }

        IEnumerator FadeOut(AudioSource p, float time)
        {
            float v0 = p.volume;
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime / time) { p.volume = v0 * (1 - t); yield return null; }
            p.Stop();
            p.volume = v0;
        }

        /// Passe à la musique donnée (menu, nuit, alerte ; vide pour le silence) en fondu enchaîné.
        public static void Music(string name)
        {
            var s = Get();
            if (name == s.musicName) return;
            s.musicName = name;
            int old = s.musicIndex;
            s.musicIndex = 1 - s.musicIndex;
            s.StopCoroutine(nameof(Crossfade));
            s.StartCoroutine(s.Crossfade(old, name));
        }

        IEnumerator Crossfade(int old, string name)
        {
            var a = music[old]; var b = music[musicIndex];
            if (name != "") { b.clip = Clip(name); b.volume = 0; if (b.clip != null) b.Play(); }
            float la = musicLevel[old];
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime / Fade)
            {
                musicLevel[old] = la * (1 - t);
                musicLevel[musicIndex] = name != "" ? Mathf.Sqrt(t) : 0f;
                ApplyMusic();
                yield return null;
            }
            musicLevel[old] = 0; musicLevel[musicIndex] = name != "" ? 1f : 0f;
            ApplyMusic();
            a.Stop();
        }

        void ApplyMusic()
        {
            for (int i = 0; i < 2; i++) music[i].volume = musicLevel[i] * Db(-6f) * Settings.Music;
        }

        public static void Ambience(bool on)
        {
            var s = Get();
            if (on && !s.ambience.isPlaying) { s.ambience.clip = s.Clip("ambiance_nuit"); s.ambience.volume = Db(-4f) * Settings.Effects; if (s.ambience.clip != null) s.ambience.Play(); }
            else if (!on) s.ambience.Stop();
        }

        public static void Refresh()
        {
            var s = Get();
            s.ApplyMusic();
            s.ambience.volume = Db(-4f) * Settings.Effects;
        }
    }
}
