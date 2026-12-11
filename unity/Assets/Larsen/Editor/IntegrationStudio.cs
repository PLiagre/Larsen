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
    //   2. règle les `ModelImporter` (.fbx : sans caméra ni lumière, matières extraites et converties en
    //      `Universal Render Pipeline/Lit` dans `Materiaux/` afin d'éviter le rendu rose et de soumettre chaque
    //      matière à `CouleurDuDangerTests`) et les `AudioImporter` (.wav : DecompressOnLoad pour SFX) ;
    //   3. relie les assets importés dans `Assets/Larsen/Studio/Resources/CatalogueDesAssetsStudio.asset`.
    // Un fichier FBX du dossier d'un personnage (`ImportDesModeles.EstUnModele`) garde l'import des modèles : ni réglage
    // d'import ni matière convertie, sa matière reste celle du rendu à contours. Un personnage entier se livre sous le slot
    // `modele:<nom>` : ses fichiers sont importés dans `Modeles/<nom>/`, les textures de son corps en sont
    // extraites, son calage est mesuré s'il n'en a pas (`MesureDuCalage`), et il n'entre pas au catalogue : le jeu le prend
    // quand `ReglagesDesModeles` nomme son dossier.
    public static class IntegrationStudio
    {
        const string SHADER_URP_LIT = "Universal Render Pipeline/Lit";
        const string MOT_CLE_EMISSION = "_EMISSION";
        public const string PREFIXE_MODELE = "modele:";
        // Ce que le journal dit d'une intégration réussie : le PC le lit (`atelier/pc.py`).
        public const string REUSSIE = "réussie, ";
        // Le sous-dossier du personnage où les textures de son corps sont écrites.
        public const string DOSSIER_DES_TEXTURES = "Textures";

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
                ConfigurerImporteur(chemin);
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
        // sont importés par l'import des modèles, puis son calage est mesuré s'il n'en a pas. Le catalogue n'est pas touché.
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
            int textures = ExtraireLesTexturesDuCorps(dossier, corps);
            foreach (string chemin in chemins.Where(c => c != corps))
                AssetDatabase.ImportAsset(chemin, ImportAssetOptions.ForceSynchronousImport);
            string calage = MesureDuCalage.EcrireLeCalage(dossier);
            message = REUSSIE + "personnage `" + nom + "` importé dans " + dossier + " (" + chemins.Count + " fichier(s), "
                + textures + " texture(s) extraite(s) de son corps), sans entrer au catalogue ; " + calage;
            return true;
        }

        // Les textures que le corps embarque (celle que Meshy peint) ne sortent pas seules de l'import : sans elles, sa
        // matière reste blanche. Elles sont écrites dans `<dossier>/Textures/`, où la matière les retrouve par leur nom, et
        // le corps se réimporte sur elles. Les gestes ne prêtent que leur squelette : leurs textures ne sont pas extraites.
        // Un corps qui n'en embarque aucune ne laisse pas de dossier. Rend le nombre de textures du dossier.
        static int ExtraireLesTexturesDuCorps(string dossier, string corps)
        {
            if (!(AssetImporter.GetAtPath(corps) is ModelImporter importeur)) return 0;
            string dossierDesTextures = dossier + "/" + DOSSIER_DES_TEXTURES;
            bool existait = AssetDatabase.IsValidFolder(dossierDesTextures);
            if (!existait) AssetDatabase.CreateFolder(dossier, DOSSIER_DES_TEXTURES);
            importeur.ExtractTextures(dossierDesTextures);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            int nombre = AssetDatabase.FindAssets("t:Texture", new[] { dossierDesTextures }).Length;
            if (nombre == 0 && !existait)
            {
                AssetDatabase.DeleteAsset(dossierDesTextures);
                return 0;
            }
            AssetDatabase.ImportAsset(corps, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            return nombre;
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

        static void ConfigurerImporteur(string cheminAsset)
        {
            string ext = Path.GetExtension(cheminAsset).ToLowerInvariant();
            // Le dossier d'un personnage a son propre import (avatar, rendu à contours) : rien ne le règle ici.
            if (ext == ".fbx" && ImportDesModeles.EstUnModele(cheminAsset)) return;
            if (ext == ".fbx")
            {
                var importeur = AssetImporter.GetAtPath(cheminAsset) as ModelImporter;
                if (importeur == null) return;
                importeur.importCameras = false;
                importeur.importLights = false;
                importeur.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                importeur.SaveAndReimport();
                ConvertirMateriauxUrp(cheminAsset, importeur);
            }
            else if (ext == ".wav" || ext == ".ogg" || ext == ".mp3")
            {
                var importeur = AssetImporter.GetAtPath(cheminAsset) as AudioImporter;
                if (importeur == null) return;
                importeur.loadInBackground = false;
                var reglages = importeur.defaultSampleSettings;
                reglages.loadType = AudioClipLoadType.DecompressOnLoad;
                reglages.compressionFormat = AudioCompressionFormat.PCM;
                importeur.defaultSampleSettings = reglages;
                importeur.SaveAndReimport();
            }
        }

        // Extrait les matières embarquées dans le FBX vers des assets `.mat` en `Universal Render Pipeline/Lit`
        // pour éviter tout rendu rose en URP et soumettre chaque matière au contrôle `CouleurDuDangerTests`.
        static void ConvertirMateriauxUrp(string cheminFbx, ModelImporter importeur)
        {
            var shaderUrp = Shader.Find(SHADER_URP_LIT);
            if (shaderUrp == null) return;

            var sources = AssetDatabase.LoadAllAssetsAtPath(cheminFbx).OfType<Material>().ToArray();
            if (sources.Length == 0) return;

            string dossierFbx = Path.GetDirectoryName(cheminFbx)?.Replace('\\', '/') ?? "Assets";
            string dossierMat = dossierFbx + "/Materiaux";
            AssurerDossierAsset(dossierMat);

            bool remappe = false;
            foreach (var source in sources)
            {
                if (source == null || string.IsNullOrEmpty(source.name)) continue;
                string nomSain = NettoyerNomFichier(source.name);
                string cheminMat = dossierMat + "/" + nomSain + ".mat";

                var matUrp = AssetDatabase.LoadAssetAtPath<Material>(cheminMat);
                if (matUrp == null)
                {
                    matUrp = new Material(shaderUrp);
                    CopierProprietesVersUrp(source, matUrp);
                    AssetDatabase.CreateAsset(matUrp, cheminMat);
                }
                else
                {
                    matUrp.shader = shaderUrp;
                    CopierProprietesVersUrp(source, matUrp);
                    EditorUtility.SetDirty(matUrp);
                }

                importeur.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), source.name), matUrp);
                remappe = true;
            }

            if (remappe)
            {
                AssetDatabase.SaveAssets();
                importeur.SaveAndReimport();
            }
        }

        public static void CopierProprietesVersUrp(Material source, Material cible)
        {
            if (source == null || cible == null) return;

            Color couleur = Color.white;
            if (source.HasProperty("_BaseColor")) couleur = source.GetColor("_BaseColor");
            else if (source.HasProperty("_Color")) couleur = source.GetColor("_Color");
            if (cible.HasProperty("_BaseColor")) cible.SetColor("_BaseColor", couleur);

            if (cible.HasProperty("_Metallic") && source.HasProperty("_Metallic"))
                cible.SetFloat("_Metallic", source.GetFloat("_Metallic"));

            if (cible.HasProperty("_Smoothness"))
            {
                float lisse = source.HasProperty("_Smoothness")
                    ? source.GetFloat("_Smoothness")
                    : (source.HasProperty("_Glossiness") ? source.GetFloat("_Glossiness") : 0.35f);
                cible.SetFloat("_Smoothness", lisse);
            }

            if (cible.HasProperty("_EmissionColor"))
            {
                Color emission = source.HasProperty("_EmissionColor") ? source.GetColor("_EmissionColor") : Color.black;
                if (emission.maxColorComponent > 0.001f)
                {
                    cible.EnableKeyword(MOT_CLE_EMISSION);
                    cible.SetColor("_EmissionColor", emission);
                }
                else
                {
                    cible.DisableKeyword(MOT_CLE_EMISSION);
                    cible.SetColor("_EmissionColor", Color.black);
                }
            }

            if (cible.HasProperty("_BaseMap"))
            {
                var tex = source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap")
                    : (source.HasProperty("_MainTex") ? source.GetTexture("_MainTex") : null);
                if (tex != null) cible.SetTexture("_BaseMap", tex);
            }
            if (cible.HasProperty("_BumpMap") && source.HasProperty("_BumpMap") && source.GetTexture("_BumpMap") != null)
                cible.SetTexture("_BumpMap", source.GetTexture("_BumpMap"));
            if (cible.HasProperty("_MetallicGlossMap") && source.HasProperty("_MetallicGlossMap") && source.GetTexture("_MetallicGlossMap") != null)
                cible.SetTexture("_MetallicGlossMap", source.GetTexture("_MetallicGlossMap"));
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
