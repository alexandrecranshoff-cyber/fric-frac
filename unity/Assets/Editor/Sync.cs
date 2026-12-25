using System.IO;
using UnityEditor;
using UnityEngine;

/// Copie dans le projet Unity les assets et les données du dépôt (../assets, ../data), qui restent la seule
/// source, partagée avec la version Godot. Les copies ne sont pas suivies par Git.
public static class Sync
{
    static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));

    static readonly (string from, string to, string pattern)[] Plan =
    {
        ("data", "Assets/Resources/Data", "*.json"),
        ("assets/models/personnages/apache", "Assets/Resources/Models", "apache.glb"),
        ("assets/models/personnages/chatte", "Assets/Resources/Models", "chatte.glb"),
        ("assets/models/personnages/gros_bras", "Assets/Resources/Models", "gros_bras.glb"),
        ("assets/models/personnages/garde", "Assets/Resources/Models", "garde.glb"),
        ("assets/models/meubles/armoire", "Assets/Resources/Models", "*.glb"),
        ("assets/models/meubles/coffre_fort", "Assets/Resources/Models", "*.glb"),
        ("assets/models/meubles/dormeur", "Assets/Resources/Models", "*.glb"),
        ("assets/models/meubles/fauteuil", "Assets/Resources/Models", "*.glb"),
        ("assets/models/meubles/gueridon", "Assets/Resources/Models", "*.glb"),
        ("assets/models/meubles/housse", "Assets/Resources/Models", "*.glb"),
        ("assets/models/meubles/lit", "Assets/Resources/Models", "*.glb"),
        ("assets/models/meubles/secretaire", "Assets/Resources/Models", "*.glb"),
        ("assets/models/decor/arbre", "Assets/Resources/Models", "*.glb"),
        ("assets/models/decor/lampe_petrole", "Assets/Resources/Models", "*.glb"),
        ("assets/models/decor/reverbere", "Assets/Resources/Models", "*.glb"),
        ("assets/textures", "Assets/Resources/Textures", "*.png"),
        ("assets/textures/villa", "Assets/Resources/Textures/Villa", "*.jpg"),
        ("assets/textures/villa/decor", "Assets/Resources/Textures/Decor", "*.jpg"),
        ("assets/audio/bruitages", "Assets/Resources/Audio", "*.ogg"),
        ("assets/audio/musiques", "Assets/Resources/Audio", "*.ogg"),
        ("assets/fonts", "Assets/Resources/Fonts", "*.ttf"),
        ("assets/ui", "Assets/Resources/Ui", "*.png"),
        ("assets/ui", "Assets/Resources/Ui", "*.jpg"),
        ("docs/plan_villa.svg", null, null),
    };

    [MenuItem("FricFrac/Copier les assets du dépôt")]
    public static void Run()
    {
        int copied = 0;
        foreach (var (from, to, pattern) in Plan)
        {
            if (to == null) continue;
            var src = Path.Combine(Repo, from);
            if (!Directory.Exists(src)) { Debug.LogWarning("FRICFRAC dossier absent : " + src); continue; }
            var dst = Path.GetFullPath(Path.Combine(Application.dataPath, "..", to));
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src, pattern))
            {
                var d = Path.Combine(dst, Path.GetFileName(f));
                if (File.Exists(d) && new FileInfo(d).Length == new FileInfo(f).Length) continue;
                File.Copy(f, d, true);
                copied++;
            }
        }
        AssetDatabase.Refresh();
        Debug.Log("FRICFRAC copie : " + copied + " fichiers mis à jour");
    }
}
