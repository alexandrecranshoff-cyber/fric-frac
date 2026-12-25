using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using FricFrac.View;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FricFrac.Ui
{
    /// Scène unique du jeu : la villa de nuit (construite une fois), le menu, puis les parties.
    /// Lancement direct pour les essais, après « -- » :
    ///   partie [solo|jour|tour_de_role] joueurs=N graine=N ouvert reprendre   lance une partie
    ///   auto=N        joue N tours de voleur tout seul (graine=… pour la fixer)
    ///   capture=dossier  images de contrôle (une par tour joué avec auto, sinon une seule après attente=s)
    ///   vitrine=dossier  plateau ouvert, meubles découverts : gros plans des pièces, puis quitte
    ///   fps           mesure des images par seconde dans le journal
    public sealed class Main : MonoBehaviour
    {
        public static string[] Args = new string[0];
        public static string Arg(string key, string fallback = "")
        {
            foreach (var a in Args) if (a.StartsWith(key + "=")) return a.Substring(key.Length + 1);
            return fallback;
        }
        public static bool Has(string flag) => Args.Contains(flag);

        public GameData Data;
        public VillaView Villa;
        public Overlay Overlay;
        public CameraRig Camera;
        public Hud Hud;
        public Light Moon;
        public Vignette Vignette;
        Volume volume;
        GameView game;
        Menu menu;
        GameObject optionsHost;

        public static string SaveFolder => Path.Combine(Application.persistentDataPath, "casses");
        public static string AutosavePath => Path.Combine(Application.persistentDataPath, "casse_en_cours.json");

        void Awake()
        {
            var all = Environment.GetCommandLineArgs();
            int dash = Array.IndexOf(all, "--");
            Args = dash >= 0 ? all.Skip(dash + 1).ToArray() : new string[0];
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            Application.targetFrameRate = 120;
            QualitySettings.vSyncCount = 1;
            GameData.Reader = name => Resources.Load<TextAsset>("Data/" + Path.GetFileNameWithoutExtension(name))?.text;
            Data = GameData.Load();
            Settings.Changed = ApplyQuality;
        }

        void Start()
        {
            Film.StartIfAsked(gameObject);
            BuildNight();
            Villa = VillaView.Create(transform, new VillaPlan(Data.Villa));
            Overlay = Overlay.Create(transform, Villa.Outline);
            Camera = CameraRig.Create(transform);
            var size = Villa.Plan.Size;
            float maxY = Geo.Center(new Cell(0, size.h - 1)).y;
            Camera.Limits = new Rect(-2, -(maxY + 8), size.w + 4, maxY + 10);
            var mid = Villa.Middle();
            Camera.SetHome(Geo.W(mid), 0f, 1.1f, 27f);
            Hud = Hud.Create(transform);
            Hud.Cam = Camera.Cam;
            Hud.ShowGame(false);
            optionsHost = new GameObject("Options");
            optionsHost.transform.SetParent(transform, false);
            var optRoot = Ui.Document(optionsHost, 40);
            OptionsPanel.AmbienceChanged = ApplyAmbience;
            var opts = OptionsPanel.Build(() => optionsHost.SetActive(false));
            optRoot.Add(opts);
            optionsHost.SetActive(false);
            Hud.OpenOptions = () => { optionsHost.SetActive(true); var r = optionsHost.GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement; r.Clear(); Ui.Fill(r); r.Add(OptionsPanel.Build(() => optionsHost.SetActive(false))); };
            ApplyQuality();
            if (Arg("capture") == "" && Arg("auto") == "" && Arg("vitrine") == "") Settings.ApplyWindow();
            if (Arg("capture") != "" && Arg("auto") == "" && Arg("vitrine") == "") StartCoroutine(CaptureLater(Arg("capture")));
            if (Has("fps")) StartCoroutine(MeasureFps());
            if (Arg("auto") != "" || Has("partie") || Arg("vitrine") != "")
            {
                var mode = Has("jour") ? "jour" : Has("tour_de_role") ? "tour_de_role" : "solo";
                StartGame(new StartChoice
                {
                    Mode = mode, Players = int.Parse(Arg("joueurs", mode == "tour_de_role" ? "2" : "1")),
                    Open = Has("ouvert") || Arg("vitrine") != "", Resume = Has("reprendre"),
                }, Arg("graine") != "" ? long.Parse(Arg("graine")) : -1);
            }
            else ShowMenu();
        }

        public void ShowMenu()
        {
            if (game != null) { Destroy(game.gameObject); game = null; }
            Hud.ShowGame(false); Hud.HideEnd(); Hud.ShowPause(false); Hud.HidePass(); Hud.ShowHelp(false);
            Overlay.ClearAll();
            Time.timeScale = 1f;
            Sound.Ambience(false);
            Sound.Music("menu");
            Sound.StopAllSteps();
            bool canResume = File.Exists(AutosavePath);
            string note = "";
            if (canResume)
            {
                try { var o = Json.ParseObj(File.ReadAllText(AutosavePath)); note = o.ContainsKey("resume") ? o.S("resume") : ""; }
                catch { canResume = false; }
            }
            menu = Menu.Create(transform, canResume, note);
            menu.Start = c => StartGame(c, -1);
            menu.Quit = QuitGame;
        }

        public void StartGame(StartChoice choice, long seed)
        {
            if (menu != null) { Destroy(menu.gameObject); menu = null; }
            if (game != null) Destroy(game.gameObject);
            game = GameView.Create(this, choice, seed);
        }

        public void QuitGame()
        {
            Sound.StopAllSteps();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // --- Lumière de nuit ---

        void BuildNight()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.16f, 0.2f, 0.34f);
            RenderSettings.ambientEquatorColor = new Color(0.09f, 0.1f, 0.16f);
            RenderSettings.ambientGroundColor = new Color(0.05f, 0.045f, 0.04f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.043f, 0.063f, 0.125f);
            RenderSettings.fogStartDistance = 70f;
            RenderSettings.fogEndDistance = 170f;
            var moonGo = new GameObject("Lune");
            moonGo.transform.SetParent(transform, false);
            moonGo.transform.rotation = Quaternion.Euler(52f, 35f, 0f);
            Moon = moonGo.AddComponent<Light>();
            Moon.type = LightType.Directional;
            Moon.color = new Color(0.62f, 0.72f, 1f);
            Moon.intensity = 0.42f;
            Moon.shadows = LightShadows.Soft;
            Moon.shadowStrength = 0.75f;
            var vgo = new GameObject("Effets d'image");
            vgo.transform.SetParent(transform, false);
            volume = vgo.AddComponent<Volume>();
            volume.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tone = profile.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true); bloom.intensity.Override(0.9f); bloom.threshold.Override(0.95f); bloom.scatter.Override(0.68f);
            bloom.tint.Override(new Color(1f, 0.85f, 0.65f));
            var vig = Vignette = profile.Add<Vignette>(true); vig.intensity.Override(0.34f); vig.smoothness.Override(0.45f); vig.color.Override(new Color(0.01f, 0.01f, 0.03f));
            var col = profile.Add<ColorAdjustments>(true); col.postExposure.Override(0.45f); col.contrast.Override(12f); col.saturation.Override(-6f);
            var wb = profile.Add<WhiteBalance>(true); wb.temperature.Override(-8f);
            var grain = profile.Add<FilmGrain>(true); grain.intensity.Override(0.16f); grain.type.Override(FilmGrainLookup.Thin1);
            volume.profile = profile;
            colorAdj = col; whiteBal = wb;
            ApplyAmbience(Arg("ambiance") != "" ? Arg("ambiance") : Settings.Ambience);
        }

        ColorAdjustments colorAdj; WhiteBalance whiteBal;

        /// Trois ambiances pour les pièces, sans toucher aux matières : la lune, le ciel, les lampes et
        /// l'étalonnage de l'image changent. « nuit » est le réglage d'origine.
        public void ApplyAmbience(string name)
        {
            if (Moon == null || colorAdj == null) return;
            switch (name)
            {
                case "lune":
                    RenderSettings.ambientSkyColor = new Color(0.2f, 0.26f, 0.42f);
                    RenderSettings.ambientEquatorColor = new Color(0.11f, 0.13f, 0.2f);
                    Moon.color = new Color(0.66f, 0.78f, 1f); Moon.intensity = 0.7f;
                    colorAdj.postExposure.Override(0.5f); colorAdj.saturation.Override(-18f); colorAdj.contrast.Override(16f);
                    whiteBal.temperature.Override(-18f);
                    Flicker.Ambience = 0.8f;
                    break;
                case "lampes":
                    RenderSettings.ambientSkyColor = new Color(0.1f, 0.12f, 0.2f);
                    RenderSettings.ambientEquatorColor = new Color(0.06f, 0.065f, 0.1f);
                    Moon.color = new Color(0.55f, 0.64f, 0.95f); Moon.intensity = 0.24f;
                    colorAdj.postExposure.Override(0.6f); colorAdj.saturation.Override(4f); colorAdj.contrast.Override(14f);
                    whiteBal.temperature.Override(4f);
                    Flicker.Ambience = 1.7f;
                    break;
                default:
                    RenderSettings.ambientSkyColor = new Color(0.16f, 0.2f, 0.34f);
                    RenderSettings.ambientEquatorColor = new Color(0.09f, 0.1f, 0.16f);
                    Moon.color = new Color(0.62f, 0.72f, 1f); Moon.intensity = 0.42f;
                    colorAdj.postExposure.Override(0.45f); colorAdj.saturation.Override(-6f); colorAdj.contrast.Override(12f);
                    whiteBal.temperature.Override(-8f);
                    Flicker.Ambience = 1f;
                    break;
            }
        }

        /// Niveaux de qualité : définition du rendu, lissage, ombres, effets d'image.
        void ApplyQuality()
        {
            int q = Settings.Quality;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.renderScale = q == 0 ? 0.75f : 1f;
                urp.msaaSampleCount = q <= 0 ? 1 : q == 1 ? 2 : 4;
                urp.shadowDistance = q == 0 ? 45f : 70f;
            }
            if (Moon != null) Moon.shadows = q == 0 ? LightShadows.Hard : LightShadows.Soft;
            if (volume != null)
                foreach (var c in volume.profile.components)
                    if (c is FilmGrain || c is Bloom) c.active = q >= 2 || c is Bloom && q >= 1;
        }

        // --- Contrôles ---

        IEnumerator CaptureLater(string file)
        {
            float wait = float.Parse(Arg("attente", "6"), CultureInfo.InvariantCulture);
            yield return new WaitForSecondsRealtime(wait);
            // ecran=pause ou ecran=options : photographie aussi ces panneaux.
            var screen = Arg("ecran");
            if (screen == "pause" || screen == "options") { Hud.ShowPause(true); yield return new WaitForSecondsRealtime(0.5f); }
            if (screen == "options") { Hud.OpenOptions?.Invoke(); yield return new WaitForSecondsRealtime(0.5f); }
            yield return Capture(file);
            QuitGame();
        }

        public static IEnumerator Capture(string file)
        {
            yield return new WaitForEndOfFrame();
            var dir = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            // Deux captures dans la même image (film et photo) : la seconde revient vide, on réessaie.
            for (int i = 0; i < 5 && tex == null; i++) { yield return null; yield return new WaitForEndOfFrame(); tex = ScreenCapture.CaptureScreenshotAsTexture(); }
            if (tex == null) { Debug.LogWarning("FRICFRAC capture impossible " + file); yield break; }
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Destroy(tex);
            Debug.Log("FRICFRAC capture " + file);
        }

        IEnumerator MeasureFps()
        {
            while (true)
            {
                int frames = 0; float worst = 0, t0 = Time.realtimeSinceStartup;
                double cpu = 0, gpu = 0; int timed = 0;
                var timings = new FrameTiming[1];
                while (Time.realtimeSinceStartup - t0 < 5f)
                {
                    worst = Mathf.Max(worst, Time.unscaledDeltaTime); frames++;
                    FrameTimingManager.CaptureFrameTimings();
                    if (FrameTimingManager.GetLatestTimings(1, timings) > 0) { cpu += timings[0].cpuMainThreadFrameTime; gpu += timings[0].gpuFrameTime; timed++; }
                    yield return null;
                }
                // Le temps de calcul compte seul quand l'écran est verrouillé (Windows freine alors l'affichage).
                long priv = System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64;
                Debug.Log($"FRICFRAC images : {frames / 5f:F0} par seconde, pire image {worst * 1000f:F0} ms, calcul {cpu / Mathf.Max(timed, 1):F1} ms, carte graphique {gpu / Mathf.Max(timed, 1):F1} ms, mémoire {priv / 1048576} Mo (C# {System.GC.GetTotalMemory(false) / 1048576} Mo)");
            }
        }
    }
}
