using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// Contrôle du son par la mesure (personne ne l'écoute la nuit) : pour chaque son du jeu, durée, crête,
/// niveau moyen (RMS) en dB, saturation, et pour les boucles le saut au raccord fin → début.
/// Lancer : Unity -batchmode -executeMethod AudioReport.Run ; résultat dans Logs/son.txt.
public static class AudioReport
{
    public static void Run()
    {
        var sb = new StringBuilder();
        sb.AppendLine("son ; durée s ; crête dBFS ; RMS dBFS ; échantillons saturés ; raccord (saut / pas moyen) ; silence début/fin ms");
        foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Resources/Audio" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip.loadType != AudioClipLoadType.DecompressOnLoad) { }
            clip.LoadAudioData();
            var data = new float[clip.samples * clip.channels];
            if (!clip.GetData(data, 0)) { sb.AppendLine($"{clip.name} ; lecture impossible ({clip.loadType})"); continue; }
            double sum = 0; float peak = 0; int clipped = 0;
            foreach (var v in data) { float a = Mathf.Abs(v); sum += v * v; if (a > peak) peak = a; if (a >= 0.999f) clipped++; }
            double rms = System.Math.Sqrt(sum / Mathf.Max(data.Length, 1));
            int ch = clip.channels;
            // Raccord : écart entre la dernière et la première trame, comparé au pas moyen entre trames voisines.
            double jump = 0, step = 0;
            for (int c = 0; c < ch; c++) jump += Mathf.Abs(data[data.Length - ch + c] - data[c]);
            for (int i = ch; i < data.Length; i += ch * 7) step += Mathf.Abs(data[i] - data[i - ch]);
            step /= Mathf.Max(1, data.Length / (ch * 7));
            int lead = 0; while (lead < data.Length && Mathf.Abs(data[lead]) < 0.003f) lead++;
            int tail = 0; while (tail < data.Length && Mathf.Abs(data[data.Length - 1 - tail]) < 0.003f) tail++;
            float msPer = 1000f / (clip.frequency * ch);
            sb.AppendLine($"{clip.name} ; {clip.length:F1} ; {20 * Mathf.Log10(Mathf.Max(peak, 1e-6f)):F1} ; {20 * System.Math.Log10(System.Math.Max(rms, 1e-9)):F1} ; {clipped} ; {jump / ch:F3} / {step:F3} ; {lead * msPer:F0}/{tail * msPer:F0}");
        }
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/son.txt", sb.ToString());
        Debug.Log("FRICFRAC son :\n" + sb);
    }
}
