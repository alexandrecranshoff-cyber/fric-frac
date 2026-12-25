using System.Collections;
using System.IO;
using UnityEngine;

namespace FricFrac.Ui
{
    /// Essai : « film=dossier » enregistre l'écran en images JPEG (12 par seconde, 960 × 540),
    /// à assembler ensuite en petite vidéo. « film_max=N » arrête après N images.
    public sealed class Film : MonoBehaviour
    {
        string folder; int max, count;
        RenderTexture small; Texture2D read;

        public static void StartIfAsked(GameObject host)
        {
            var dir = Main.Arg("film");
            if (dir == "") return;
            var f = host.AddComponent<Film>();
            f.folder = dir; f.max = int.Parse(Main.Arg("film_max", "900"));
            Directory.CreateDirectory(dir);
        }

        IEnumerator Start()
        {
            small = new RenderTexture(960, 540, 0);
            read = new Texture2D(960, 540, TextureFormat.RGB24, false);
            var wait = new WaitForEndOfFrame();
            // Temps du jeu fixé à 1/12 s par image : le film reste fluide même si l'écran est verrouillé
            // et que Windows ralentit l'affichage.
            Time.captureFramerate = 12;
            while (count < max)
            {
                yield return wait;
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                if (shot == null) continue;
                Graphics.Blit(shot, small);
                Destroy(shot);
                var prev = RenderTexture.active; RenderTexture.active = small;
                read.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); read.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(folder, $"f{count++:D4}.jpg"), read.EncodeToJPG(88));
            }
            Debug.Log($"FRICFRAC film : {count} images dans {folder}");
        }
    }
}
