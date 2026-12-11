using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Intégration automatique d'un asset produit par la chaîne secondaire (Studio) dans le projet Unity :
    //   Unity -batchmode -quit -projectPath unity -executeMethod Larsen.IntegrationStudio.Integrer
    //         -larsenSlot <slot> -larsenChemins "<chemin1>;<chemin2>"
    //
    // Étapes déterministes :
    //   1. rafraîchit AssetDatabase pour importer les nouveaux fichiers et générer leurs `.meta` ;
    //   2. règle les `ModelImporter` (.fbx : sans caméra ni lumière ; les textures qu'il embarque sont écrites dans
    //      `Textures/`, et chaque matière du FBX devient un `.mat` de `Materiaux/`, à côté de lui, bâti sur le rendu à
    //      contours des personnages de `Modeles/`, et passe ainsi par `CouleurDuDangerTests`) et les `AudioImporter`
    //      (.wav : DecompressOnLoad pour SFX) ;
    //   3. relie les assets importés dans `Assets/Larsen/Studio/Resources/CatalogueDesAssetsStudio.asset`.
    // Sans le shader à contours, l'intégration échoue : un modèle du Studio n'entre jamais avec un autre rendu.
    // Un fichier FBX du dossier d'un personnage (`ImportDesModeles.EstUnModele`) garde l'import des modèles : ni réglage
    // d'import ni matière bâtie ici, sa matière est celle que l'import des modèles bâtit sur le rendu à contours. Un
    // personnage entier se livre sous le slot `modele:<nom>` : ses fichiers sont importés dans `Modeles/<nom>/`, les
    // textures de son corps en sont extraites, son calage est mesuré s'il n'en a pas (`MesureDuCalage`), et il n'entre
    // pas au catalogue : le jeu le prend quand `ReglagesDesModeles` nomme son dossier.
    public static class IntegrationStudio
    {
        public const string PREFIXE_MODELE = "modele:";
        // Ce que le journal dit d'une intégration réussie : le PC le lit (`atelier/pc.py`).
        public const string REUSSIE = "réussie, ";
        // Le sous-dossier, à côté d'un FBX, où les textures qu'il embarque sont écrites.
        public const string DOSSIER_DES_TEXTURES = "Textures";
        static readonly int TON = Shader.PropertyToID("_BaseColor");
        static readonly int TEXTURE = Shader.PropertyToID("_BaseMap");
        // Les noms qu'une matière importée donne à son ton et à sa texture : ceux d'URP, puis ceux de l'import ancien.
        static readonly string[] TONS_DE_LA_SOURCE = { "_BaseColor", "_Color" };
        static readonly string[] TEXTURES_DE_LA_SOURCE = { "_BaseMap", "_MainTex" };
        // Les extensions des images qu'Unity importe comme textures.
        static readonly HashSet<string> EXTENSIONS_D_IMAGE = new HashSet<string>
            { ".png", ".jpg", ".jpeg", ".tga", ".bmp", ".tif", ".tiff", ".psd", ".exr", ".hdr", ".gif" };

        static string Argument(string nom)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, nom);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        public static void Integrer()
        {
            string slot = Argument("-larsenSlot") ?? string.Empty;
            string brut = Argument("-larsenChemins") ?? string.Empty;
            var chemins = brut
                .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(c => c.Trim())
                .Where(c => !string.IsNullOrEmpty(c))
                .ToArray();

            bool ok = IntegrerDansCatalogue(slot, chemins, out string message);
            if (ok)
            {
                Debug.Log("INTEGRATION STUDIO : " + message);
                EditorApplication.Exit(0);
            }
            else
            {
                Debug.LogError("INTEGRATION STUDIO : " + message);
                EditorApplication.Exit(1);
            }
        }

        public static bool IntegrerDansCatalogue(string slot, string[] cheminsBruts, out string message,
            string cheminCatalogue = CatalogueDesAssetsStudio.CHEMIN_ASSET)
        {
            if (string.IsNullOrWhiteSpace(slot))
            {
                message = "argument -larsenSlot manquant ou vide";
                return false;
            }
            if (cheminsBruts == null || cheminsBruts.Length == 0)
            {
                message = "argument -larsenChemins manquant ou vide";
                return false;
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var cheminsAssets = new List<string>();
            foreach (string brut in cheminsBruts)
            {
                string normalise = VersCheminAsset(brut);
                if (string.IsNullOrEmpty(normalise)) continue;
                string ext = Path.GetExtension(normalise).ToLowerInvariant();
                if (ext == ".blend") continue;
                if (!File.Exists(VersCheminDisque(normalise))) continue;
                cheminsAssets.Add(normalise);
            }

            if (cheminsAssets.Count == 0)
            {
                message = "aucun fichier importable trouvé sous unity/Assets pour " + string.Join(", ", cheminsBruts);
                return false;
            }

            if (slot.StartsWith(PREFIXE_MODELE, StringComparison.Ordinal))
                return IntegrerUnPersonnage(slot.Substring(PREFIXE_MODELE.Length), cheminsAssets, out message);

            var charges = new List<Object>();
            foreach (string chemin in cheminsAssets)
            {
                AssetDatabase.ImportAsset(chemin, ImportAssetOptions.ForceSynchronousImport);
                string faute = ConfigurerImporteur(chemin);
                if (faute != null)
                {
                    message = faute;
                    return false;
                }
                var principal = AssetDatabase.LoadMainAssetAtPath(chemin);
                if (principal != null) charges.Add(principal);
            }

            var catalogue = ChargerOuCreerCatalogue(cheminCatalogue);
            if (!catalogue.Assigner(slot, charges.ToArray(), out string erreur))
            {
                message = "échec d'assignation : " + erreur;
                return false;
            }

            EditorUtility.SetDirty(catalogue);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            message = REUSSIE + "slot `" + slot + "` relié à " + charges.Count + " asset(s) dans " + cheminCatalogue;
            return true;
        }

        // Le personnage `nom` livré dans `Modeles/<nom>/` : chacun de ses fichiers doit y être, et son corps aussi ; ils
        // sont importés par l'import des modèles, les textures de son corps sont extraites (`ExtraireLesTextures`), puis
        // son calage est mesuré s'il n'en a pas. Les gestes ne prêtent que leur squelette : leurs textures ne sont pas
        // extraites. Le catalogue n'est pas touché.
        static bool IntegrerUnPersonnage(string nom, List<string> chemins, out string message)
        {
            string dossier = ImportDesModeles.DOSSIER + "/" + nom;
            if (string.IsNullOrWhiteSpace(nom) || nom.Contains("/"))
            {
                message = "slot `" + PREFIXE_MODELE + nom + "` : un personnage se nomme par son dossier de Modeles/";
                return false;
            }
            var ailleurs = chemins.Where(c => !c.StartsWith(dossier + "/", StringComparison.Ordinal)).ToList();
            if (ailleurs.Count > 0)
            {
                message = "le personnage `" + nom + "` doit être livré dans " + dossier + "/, pas : " + string.Join(", ", ailleurs);
                return false;
            }
            string corps = dossier + "/" + nom + ".fbx";
            if (!File.Exists(VersCheminDisque(corps)))
            {
                message = "le personnage `" + nom + "` n'a pas de corps (" + corps + ")";
                return false;
            }
            // Le corps d'abord : chaque geste reprend son avatar.
            AssetDatabase.ImportAsset(corps, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(corps) is ModelImporter importeur)
            {
                string faute = ExtraireLesTextures(corps, importeur);
                if (faute != null)
                {
                    message = faute;
                    return false;
                }
            }
            string dossierDesTextures = dossier + "/" + DOSSIER_DES_TEXTURES;
            int textures = AssetDatabase.IsValidFolder(dossierDesTextures)
                ? AssetDatabase.FindAssets("t:Texture", new[] { dossierDesTextures }).Length
                : 0;
            foreach (string chemin in chemins.Where(c => c != corps))
                AssetDatabase.ImportAsset(chemin, ImportAssetOptions.ForceSynchronousImport);
            string calage = MesureDuCalage.EcrireLeCalage(dossier);
            message = REUSSIE + "personnage `" + nom + "` importé dans " + dossier + " (" + chemins.Count + " fichier(s), "
                + textures + " texture(s) extraite(s) de son corps), sans entrer au catalogue ; " + calage;
            return true;
        }

        public static string VersCheminAsset(string chemin)
        {
            if (string.IsNullOrWhiteSpace(chemin)) return string.Empty;
            string propre = chemin.Replace('\\', '/').Trim();
            if (propre.StartsWith("unity/", StringComparison.OrdinalIgnoreCase))
                propre = propre.Substring("unity/".Length);
            int indexAssets = propre.IndexOf("Assets/", StringComparison.OrdinalIgnoreCase);
            if (indexAssets >= 0)
                return "Assets/" + propre.Substring(indexAssets + "Assets/".Length).TrimStart('/');
            return string.Empty;
        }

        static string VersCheminDisque(string cheminAsset)
        {
            string relatif = cheminAsset.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
                ? cheminAsset.Substring("Assets/".Length)
                : cheminAsset;
            return Path.Combine(Application.dataPath, relatif);
        }

        // Règle l'import du fichier ; rend la faute qui arrête l'intégration, ou nul.
        static string ConfigurerImporteur(string cheminAsset)
        {
            string ext = Path.GetExtension(cheminAsset).ToLowerInvariant();
            // Le dossier d'un personnage a son propre import (avatar, rendu à contours) : rien ne le règle ici.
            if (ext == ".fbx" && ImportDesModeles.EstUnModele(cheminAsset)) return null;
            if (ext == ".fbx")
            {
                var importeur = AssetImporter.GetAtPath(cheminAsset) as ModelImporter;
                if (importeur == null) return null;
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(ImportDesModeles.CHEMIN_DU_SHADER);
                if (shader == null)
                    return "le shader « " + RenduAContours.NOM_DU_SHADER + " » ne se charge pas à " + ImportDesModeles.CHEMIN_DU_SHADER
                        + " : les matières de " + cheminAsset + " n'auraient pas de contours";
                importeur.importCameras = false;
                importeur.importLights = false;
                importeur.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                // Les matières déjà reliées à un `.mat` reviennent au FBX : il les rebâtit de ce qu'il porte, et un FBX
                // remplacé apporte son ton et sa texture.
                foreach (var source in importeur.GetExternalObjectMap().Keys.Where(c => c.type == typeof(Material)).ToList())
                    importeur.RemoveRemap(source);
                importeur.SaveAndReimport();
                string faute = ExtraireLesTextures(cheminAsset, importeur);
                if (faute != null) return faute;
                PeindreAContours(cheminAsset, importeur, shader);
            }
            else if (ext == ".wav" || ext == ".ogg" || ext == ".mp3")
            {
                var importeur = AssetImporter.GetAtPath(cheminAsset) as AudioImporter;
                if (importeur == null) return null;
                importeur.loadInBackground = false;
                var reglages = importeur.defaultSampleSettings;
                reglages.loadType = AudioClipLoadType.DecompressOnLoad;
                reglages.compressionFormat = AudioCompressionFormat.PCM;
                importeur.defaultSampleSettings = reglages;
                importeur.SaveAndReimport();
            }
            return null;
        }

        static string DossierDe(string cheminAsset) => Path.GetDirectoryName(cheminAsset)?.Replace('\\', '/') ?? "Assets";

        // Les textures que le FBX embarque (celle que Meshy peint) ne sortent pas seules de l'import : elles sont écrites
        // dans `Textures/`, à côté de lui, où ses matières les retrouvent par leur nom. Une texture déjà écrite est
        // remplacée par celle du FBX ; un FBX qui n'en embarque aucune ne laisse pas de dossier.
        // Unity reconnaît une image à son extension : un fichier écrit sans elle (le nom nu qu'un GLB donne à son image)
        // n'est pas une texture, et le modèle n'aurait pas son ton. Les textures passent donc d'abord par un dossier
        // qu'Unity n'importe pas (`Textures~`) : un fichier qu'il ne lirait pas n'entre jamais dans le projet, où il se
        // réimporterait sans fin avec le FBX qui le cherche. La faute rendue le nomme.
        static string ExtraireLesTextures(string cheminFbx, ModelImporter importeur)
        {
            string dossier = DossierDe(cheminFbx) + "/" + DOSSIER_DES_TEXTURES;
            string attente = VersCheminDisque(dossier + "~");
            if (Directory.Exists(attente)) Directory.Delete(attente, true);
            Directory.CreateDirectory(attente);
            try
            {
                importeur.ExtractTextures(dossier + "~");
                var ecrits = Directory.GetFiles(attente);
                if (ecrits.Length == 0) return null;
                var illisibles = ecrits.Where(f => !EXTENSIONS_D_IMAGE.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .Select(Path.GetFileName).ToList();
                if (illisibles.Count > 0)
                    return "la texture embarquée dans " + cheminFbx + " sous le nom « " + string.Join(" », « ", illisibles)
                        + " » n'a pas d'extension d'image : Unity ne la lit pas, et le modèle n'aurait pas son ton. Le FBX doit"
                        + " nommer chaque image avec l'extension de son format (`outils/assets/blender_pipeline.py` le fait à l'export).";
                AssurerDossierAsset(dossier);
                string disque = VersCheminDisque(dossier);
                foreach (string ecrit in ecrits) File.Copy(ecrit, Path.Combine(disque, Path.GetFileName(ecrit)), true);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                importeur.SaveAndReimport();
                return null;
            }
            finally
            {
                Directory.Delete(attente, true);
            }
        }

        // Bâtit chaque matière que le FBX porte en un `.mat` de `Materiaux/`, à côté de lui, sur le rendu à contours, et
        // relie le FBX à ces fichiers. Une matière déjà rangée garde son fichier, rebâti : ce qui la désigne la retrouve.
        static void PeindreAContours(string cheminFbx, ModelImporter importeur, Shader shader)
        {
            var sources = AssetDatabase.LoadAllAssetsAtPath(cheminFbx).OfType<Material>().ToArray();
            if (sources.Length == 0) return;

            string dossierMat = DossierDe(cheminFbx) + "/Materiaux";
            AssurerDossierAsset(dossierMat);

            bool remappe = false;
            foreach (var source in sources)
            {
                if (source == null || string.IsNullOrEmpty(source.name)) continue;
                string nomSain = NettoyerNomFichier(source.name);
                string cheminMat = dossierMat + "/" + nomSain + ".mat";

                var batie = MatiereAContours(source, shader);
                batie.name = nomSain;
                var rangee = AssetDatabase.LoadAssetAtPath<Material>(cheminMat);
                if (rangee == null)
                {
                    AssetDatabase.CreateAsset(batie, cheminMat);
                    rangee = batie;
                }
                else
                {
                    EditorUtility.CopySerialized(batie, rangee);
                    EditorUtility.SetDirty(rangee);
                    Object.DestroyImmediate(batie);
                }

                importeur.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), source.name), rangee);
                remappe = true;
            }

            if (remappe)
            {
                AssetDatabase.SaveAssets();
                importeur.SaveAndReimport();
            }
        }

        // La matière à contours bâtie d'après `source`, une matière importée d'un FBX. Comme pour les personnages de
        // `Modeles/` : une texture porte le ton, que la matière ne teinte pas ; sans texture, le ton est celui de la
        // source, tel qu'Unity l'a lu du FBX.
        public static Material MatiereAContours(Material source, Shader shader)
        {
            var cible = new Material(shader);
            if (source == null) return cible;
            string nomDeLaTexture = TEXTURES_DE_LA_SOURCE.FirstOrDefault(n => source.HasProperty(n) && source.GetTexture(n) != null);
            if (nomDeLaTexture != null)
            {
                cible.SetColor(TON, Color.white);
                cible.SetTexture(TEXTURE, source.GetTexture(nomDeLaTexture));
                cible.SetTextureOffset(TEXTURE, source.GetTextureOffset(nomDeLaTexture));
                cible.SetTextureScale(TEXTURE, source.GetTextureScale(nomDeLaTexture));
            }
            else
            {
                string nomDuTon = TONS_DE_LA_SOURCE.FirstOrDefault(n => source.HasProperty(n));
                cible.SetColor(TON, nomDuTon != null ? source.GetColor(nomDuTon) : Color.white);
            }
            return cible;
        }

        static CatalogueDesAssetsStudio ChargerOuCreerCatalogue(string cheminAsset)
        {
            var existant = AssetDatabase.LoadAssetAtPath<CatalogueDesAssetsStudio>(cheminAsset);
            if (existant != null) return existant;

            string dossier = Path.GetDirectoryName(cheminAsset)?.Replace('\\', '/') ?? "Assets/Larsen/Studio/Resources";
            AssurerDossierAsset(dossier);

            var nouveau = ScriptableObject.CreateInstance<CatalogueDesAssetsStudio>();
            AssetDatabase.CreateAsset(nouveau, cheminAsset);
            AssetDatabase.SaveAssets();
            return nouveau;
        }

        static void AssurerDossierAsset(string cheminDossier)
        {
            string propre = cheminDossier.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(propre)) return;
            var segments = propre.Split('/');
            string courant = segments[0];
            for (int i = 1; i < segments.Length; i++)
            {
                string suivant = courant + "/" + segments[i];
                if (!AssetDatabase.IsValidFolder(suivant))
                    AssetDatabase.CreateFolder(courant, segments[i]);
                courant = suivant;
            }
        }

        static string NettoyerNomFichier(string nom)
        {
            var invalides = Path.GetInvalidFileNameChars();
            var chars = nom.Select(c => invalides.Contains(c) || c == '/' || c == '\\' ? '_' : c).ToArray();
            string resultat = new string(chars).Trim();
            return string.IsNullOrEmpty(resultat) ? "MatiereStudio" : resultat;
        }
    }
}
