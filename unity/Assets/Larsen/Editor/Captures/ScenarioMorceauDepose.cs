using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Le morceau déposé (groupe « morceau-depose » : `-larsenScenario morceau-depose`), deux photos dans l'ordre de leur
    // nom ; la toile de la première reste dans la scène, la seconde y ajoute sa ligne.
    //   - « 1-releves » : le morceau d'essai et sa copie sans `voix.wav` s'écrivent dans un dossier temporaire hors du
    //     projet, se relèvent comme la commande d'éditeur les relève, puis le dossier est effacé. La photo met les deux
    //     relevés côte à côte : le premier est accepté, le second refusé.
    //   - « 2-anneau-sur-l-essai » : l'horloge de l'arène joue le morceau d'essai en mémoire, sur des sources muettes et
    //     une horloge audio que le scénario mène d'une part de temps par image. Le battement au sol affiché, l'anneau du
    //     temps bat sur ce morceau : le
    //     scénario arrête l'horloge juste après un temps, où l'anneau est plus grand que son repos, et la ligne de la
    //     toile dit le tempo et le temps lus sur l'horloge du morceau.
    // Le temps ne se lit que sur l'horloge du morceau ; les couleurs de la toile restent froides ou neutres, la couleur du
    // danger n'y paraît jamais.
    static class ScenarioMorceauDepose
    {
        // La toile : la taille de référence de la photo, et la place des deux colonnes (en pixels de référence).
        const float LARGEUR_DE_REFERENCE = 1600f;
        const float HAUTEUR_DE_REFERENCE = 900f;
        const float MARGE_PX = 24f;
        const float ECART_ENTRE_LES_COLONNES_PX = 16f;
        const float HAUTEUR_DES_COLONNES_PX = 420f;
        const float MARGE_DES_COLONNES_PX = 14f;
        const float HAUTEUR_DU_TITRE_PX = 44f;
        const float HAUTEUR_DE_LA_LIGNE_PX = 56f;
        const int TAILLE_DU_TITRE = 30;
        const int TAILLE_DU_CORPS = 20;
        const int TAILLE_DE_LA_LIGNE = 26;
        const float OPACITE_DU_FOND = 0.82f;

        // Les deux relevés : les noms des sous-dossiers du dossier temporaire, et les titres des colonnes.
        const string DOSSIER_DE_L_ESSAI = "essai";
        const string DOSSIER_DE_LA_COPIE = "essai-ampute";
        const string TITRE_DE_L_ESSAI = "le morceau d'essai";
        const string TITRE_DE_LA_COPIE = "sa copie sans voix.wav";
        const string PISTE_RETIREE = "voix";

        // Le nom du morceau d'essai en mémoire.
        const string NOM_DE_L_ESSAI = "essai";
        // L'horloge avance de cette part de temps à chaque image ; le morceau a franchi ces temps avant la photo.
        const int PARTS_DE_TEMPS_PAR_IMAGE = 4;
        const int TEMPS_FRANCHIS = 4;
        const int IMAGES_AU_PLUS = 600;
        // Le temps de la photo est le suivant, et l'horloge s'arrête cette part de temps après son début : le battement de
        // l'anneau est alors au plus haut de ce qu'il laisse voir.
        const double PART_DU_TEMPS_APRES_LE_DEBUT = 0.05;
        const double TOLERANCE_DU_TEMPO = 1e-6;
        const int IMAGES_DE_POSE = 10;

        // La caméra garde sa rotation de la scène et recule le long de son axe de visée, à cette distance de l'anneau ; elle
        // le descend ensuite sous les colonnes, à cette part de la hauteur de l'image depuis le bas, entre la ligne du bas
        // et les colonnes.
        const float DISTANCE_DE_L_ANNEAU_M = 6f;
        const float PART_DE_LA_HAUTEUR_DE_L_ANNEAU = 0.3f;
        // Les bords de l'anneau, pris à ce multiple de son rayon, doivent tenir entre la ligne du bas et les colonnes.
        const float MARGE_DU_RAYON = 1.3f;

        static readonly Color FOND = new Color(0.04f, 0.06f, 0.09f, OPACITE_DU_FOND);
        static readonly Color COULEUR_DU_TITRE = new Color(0.62f, 0.78f, 0.9f, 1f);
        static readonly Color COULEUR_DU_TEXTE = new Color(0.92f, 0.94f, 0.96f, 1f);

        // La toile du premier scénario, gardée pour le second.
        static GameObject toile;

        [ScenarioDeCapture("morceau-depose", "1-releves")]
        static IEnumerator Releves(Camera camera)
        {
            var (essai, copie) = ReleverLesDeuxMorceaux();
            if (!essai.Accepte) throw new InvalidOperationException("le morceau d'essai est refusé : " + essai.Raison);
            if (copie.Accepte) throw new InvalidOperationException("la copie sans « " + PISTE_RETIREE + " » est acceptée : elle devrait être refusée");
            if (!copie.Raison.Contains(PISTE_RETIREE))
                throw new InvalidOperationException("la copie sans « " + PISTE_RETIREE + " » est refusée pour une autre raison : " + copie.Raison);

            if (toile != null) Object.DestroyImmediate(toile);
            toile = new GameObject("Toile du morceau déposé", typeof(Canvas), typeof(CanvasScaler));
            toile.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var echelle = toile.GetComponent<CanvasScaler>();
            echelle.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            echelle.referenceResolution = new Vector2(LARGEUR_DE_REFERENCE, HAUTEUR_DE_REFERENCE);
            echelle.matchWidthOrHeight = 0.5f;

            PoserUneColonne(TITRE_DE_L_ESSAI, essai.Texte, true);
            PoserUneColonne(TITRE_DE_LA_COPIE, copie.Texte, false);
            foreach (var image in ScenarioAmbiance.Attendre(IMAGES_DE_POSE)) yield return null;
        }

        [ScenarioDeCapture("morceau-depose", "2-anneau-sur-l-essai")]
        static IEnumerator AnneauSurLEssai(Camera camera)
        {
            if (toile == null) throw new InvalidOperationException("« 1-releves » n'a pas posé la toile : « 2-anneau-sur-l-essai » se joue après lui");
            var horloge = Object.FindFirstObjectByType<HorlogeDuMorceau>();
            if (horloge == null) throw new InvalidOperationException("la scène n'a pas de HorlogeDuMorceau");
            var anneau = Object.FindFirstObjectByType<AnneauDuTemps>();
            if (anneau == null) throw new InvalidOperationException("la scène n'a pas d'AnneauDuTemps");
            if (!anneau.isActiveAndEnabled) throw new InvalidOperationException("l'anneau du temps n'est pas actif dans la scène");
            if (anneau.GetComponent<MeshRenderer>() == null) throw new InvalidOperationException("l'anneau du temps n'a pas de rendu");

            // Le battement au sol affiché, sur des préférences sans fichier : c'est le réglage sous lequel l'anneau bat sur
            // chaque temps, et le fichier du joueur n'y change rien.
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null) { BattementAuSol = true });

            // L'essai en mémoire : les sorties se règlent avant tout départ, puis l'horloge repart sur lui, sur une horloge
            // audio que le scénario mène.
            var source = new ScenarioAmbiance.SourceAudioFigee { TempsDsp = 1 };
            horloge.FabriqueDesSorties = (rang, audio) => new ScenarioAmbiance.SortieMuette();
            var clips = MorceauDEssai.Clips();
            var essai = ScriptableObject.CreateInstance<MorceauDepose>();
            essai.nom = NOM_DE_L_ESSAI;
            essai.premierTemps = 0;
            essai.mesures = MorceauDEssai.MESURES;
            essai.percussions = clips[0];
            essai.basse = clips[1];
            essai.reste = clips[2];
            essai.voix = clips[3];
            essai.carte = new TextAsset(MorceauDEssai.TexteDeLaCarte());
            bool accepte = horloge.ChoisirLeMorceauDesSalles(essai);
            // La boucle de l'horloge a coupé ses propres clips : ceux de l'essai ne servent plus.
            foreach (var clip in clips) Object.DestroyImmediate(clip);
            Object.DestroyImmediate(essai.carte);
            Object.DestroyImmediate(essai);
            if (!accepte) throw new InvalidOperationException("l'horloge refuse le morceau d'essai : le morceau déposé ne joue pas");
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau d'essai ne part pas");
            if (horloge.Boucle == null) throw new InvalidOperationException("l'horloge ne joue pas le morceau déposé : sa boucle est nulle");
            double tempo = horloge.Horloge.Carte.Tempo;
            if (Math.Abs(tempo - MorceauDEssai.TEMPO) > TOLERANCE_DU_TEMPO)
                throw new InvalidOperationException("l'horloge suit " + tempo + " battements par minute au lieu de " + MorceauDEssai.TEMPO);

            // Le morceau part et franchit quelques temps, l'horloge audio avançant d'une part de temps par image.
            double pas = 60.0 / tempo / PARTS_DE_TEMPS_PAR_IMAGE;
            for (int images = 0; !horloge.Commence || horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues) < TEMPS_FRANCHIS; images++)
            {
                if (images >= IMAGES_AU_PLUS)
                    throw new InvalidOperationException("le morceau d'essai n'a pas franchi " + TEMPS_FRANCHIS + " temps en " + IMAGES_AU_PLUS + " images");
                source.TempsDsp += pas;
                yield return null;
            }

            // L'horloge s'arrête peu après le temps suivant : l'anneau est au début de son battement.
            var carte = horloge.Horloge.Carte;
            long temps = horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues) + 1;
            source.TempsDsp = horloge.Depart + carte.InstantDuTemps(temps) + PART_DU_TEMPS_APRES_LE_DEBUT * 60.0 / tempo;
            long enCours = horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues);
            if (enCours != temps) throw new InvalidOperationException("l'horloge est au temps " + enCours + " au lieu de " + temps);

            anneau.Actualiser();
            PoserLaCamera(camera, anneau);
            PoserLaLigne("l'arène joue le morceau d'essai : " + tempo.ToString("0.###", CultureInfo.InvariantCulture)
                + " battements par minute, temps " + enCours.ToString(CultureInfo.InvariantCulture));
            foreach (var image in ScenarioAmbiance.Attendre(IMAGES_DE_POSE)) yield return null;

            if (horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues) != enCours)
                throw new InvalidOperationException("l'horloge a bougé pendant la pose");
            if (!anneau.Allume) throw new InvalidOperationException("l'anneau du temps, battement affiché, ne se dessine pas");
            if (!(anneau.Taille > 1f)) throw new InvalidOperationException("l'anneau ne bat pas sur le morceau d'essai : sa taille est " + anneau.Taille);
        }

        // ----- les relevés -----

        // Écrit l'essai et sa copie sans piste dans un dossier temporaire neuf, hors du projet, les relève avec les temps par
        // mesure des couches livrées, puis efface le dossier.
        static (MorceauxDeposes.Releve essai, MorceauxDeposes.Releve copie) ReleverLesDeuxMorceaux()
        {
            var couches = UnityEditor.AssetDatabase.LoadAssetAtPath<ReglagesDesCouches>(MorceauxDeposes.CHEMIN_DES_COUCHES);
            if (couches == null) throw new InvalidOperationException("les réglages des couches ne sont pas à " + MorceauxDeposes.CHEMIN_DES_COUCHES);
            string racine = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                string essai = Path.Combine(racine, DOSSIER_DE_L_ESSAI);
                string copie = Path.Combine(racine, DOSSIER_DE_LA_COPIE);
                MorceauDEssai.Ecrire(essai);
                MorceauDEssai.EcrireAvecFaute(copie, MorceauDEssai.Faute.PisteRetiree);
                return (MorceauxDeposes.ReleverLeDossier(essai, couches.tempsParMesure), MorceauxDeposes.ReleverLeDossier(copie, couches.tempsParMesure));
            }
            finally
            {
                if (Directory.Exists(racine)) Directory.Delete(racine, true);
            }
        }

        // ----- la toile -----

        // Une colonne sur la moitié gauche ou droite du haut de la toile : un fond sombre, un titre, le texte du relevé.
        static void PoserUneColonne(string titre, string texte, bool agauche)
        {
            var fond = Fond("Colonne : " + titre);
            var r = fond.rectTransform;
            if (agauche)
            {
                r.anchorMin = new Vector2(0f, 1f);
                r.anchorMax = new Vector2(0.5f, 1f);
                r.offsetMin = new Vector2(MARGE_PX, -MARGE_PX - HAUTEUR_DES_COLONNES_PX);
                r.offsetMax = new Vector2(-ECART_ENTRE_LES_COLONNES_PX / 2f, -MARGE_PX);
            }
            else
            {
                r.anchorMin = new Vector2(0.5f, 1f);
                r.anchorMax = new Vector2(1f, 1f);
                r.offsetMin = new Vector2(ECART_ENTRE_LES_COLONNES_PX / 2f, -MARGE_PX - HAUTEUR_DES_COLONNES_PX);
                r.offsetMax = new Vector2(-MARGE_PX, -MARGE_PX);
            }

            var t = Texte(fond.transform, "Titre", titre, TAILLE_DU_TITRE, COULEUR_DU_TITRE);
            t.rectTransform.anchorMin = new Vector2(0f, 1f);
            t.rectTransform.anchorMax = new Vector2(1f, 1f);
            t.rectTransform.offsetMin = new Vector2(MARGE_DES_COLONNES_PX, -MARGE_DES_COLONNES_PX - HAUTEUR_DU_TITRE_PX);
            t.rectTransform.offsetMax = new Vector2(-MARGE_DES_COLONNES_PX, -MARGE_DES_COLONNES_PX);

            var corps = Texte(fond.transform, "Relevé", texte, TAILLE_DU_CORPS, COULEUR_DU_TEXTE);
            corps.rectTransform.anchorMin = Vector2.zero;
            corps.rectTransform.anchorMax = Vector2.one;
            corps.rectTransform.offsetMin = new Vector2(MARGE_DES_COLONNES_PX, MARGE_DES_COLONNES_PX);
            corps.rectTransform.offsetMax = new Vector2(-MARGE_DES_COLONNES_PX, -MARGE_DES_COLONNES_PX - HAUTEUR_DU_TITRE_PX);
        }

        // La ligne du bas de la toile, sur un fond sombre qui la tient sur toute la largeur.
        static void PoserLaLigne(string texte)
        {
            var fond = Fond("Ligne du temps");
            var r = fond.rectTransform;
            r.anchorMin = new Vector2(0f, 0f);
            r.anchorMax = new Vector2(1f, 0f);
            r.offsetMin = new Vector2(MARGE_PX, MARGE_PX);
            r.offsetMax = new Vector2(-MARGE_PX, MARGE_PX + HAUTEUR_DE_LA_LIGNE_PX);

            var t = Texte(fond.transform, "Texte", texte, TAILLE_DE_LA_LIGNE, COULEUR_DU_TEXTE);
            t.rectTransform.anchorMin = Vector2.zero;
            t.rectTransform.anchorMax = Vector2.one;
            t.rectTransform.offsetMin = new Vector2(MARGE_DES_COLONNES_PX, 0f);
            t.rectTransform.offsetMax = new Vector2(-MARGE_DES_COLONNES_PX, 0f);
            t.alignment = TextAnchor.MiddleLeft;
        }

        static Image Fond(string nom)
        {
            var objet = new GameObject(nom, typeof(Image));
            objet.transform.SetParent(toile.transform, false);
            var image = objet.GetComponent<Image>();
            image.color = FOND;
            image.raycastTarget = false;
            return image;
        }

        static Text Texte(Transform parent, string nom, string contenu, int taille, Color couleur)
        {
            var t = new GameObject(nom, typeof(Text)).GetComponent<Text>();
            t.transform.SetParent(parent, false);
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = taille;
            t.alignment = TextAnchor.UpperLeft;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.color = couleur;
            t.text = contenu;
            t.raycastTarget = false;
            return t;
        }

        // ----- la vue -----

        // La caméra recule le long de son axe de visée jusqu'à l'anneau, puis monte pour que l'anneau se tienne à
        // `PART_DE_LA_HAUTEUR_DE_L_ANNEAU` de la hauteur de l'image : entre la ligne du bas et les colonnes. Les bords de
        // l'anneau doivent tenir dans cet intervalle.
        static void PoserLaCamera(Camera camera, AnneauDuTemps anneau)
        {
            var centre = anneau.transform.position;
            camera.transform.position = centre - camera.transform.forward * DISTANCE_DE_L_ANNEAU_M;
            var vu = ScenarioAmbiance.Ecran(camera, centre);
            if (!(vu.z > 0)) throw new InvalidOperationException("l'anneau est derrière la caméra");
            float hauteurVue = 2f * vu.z * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2f);
            camera.transform.position += camera.transform.up * ((vu.y - PART_DE_LA_HAUTEUR_DE_L_ANNEAU) * hauteurVue);

            float rayon = anneau.horloge.reglages.rayonDeLAnneau * MARGE_DU_RAYON;
            float haut = 1f - (MARGE_PX + HAUTEUR_DES_COLONNES_PX) / HAUTEUR_DE_REFERENCE;
            float bas = (MARGE_PX + HAUTEUR_DE_LA_LIGNE_PX) / HAUTEUR_DE_REFERENCE;
            foreach (var bord in new[] { Vector3.zero, Vector3.right * rayon, Vector3.left * rayon, Vector3.forward * rayon, Vector3.back * rayon })
            {
                var point = centre + bord;
                ScenarioAmbiance.VerifierQueCelaSeVoit(camera, "l'anneau du temps", point);
                float y = ScenarioAmbiance.Ecran(camera, point).y;
                if (y > haut || y < bas)
                    throw new InvalidOperationException("l'anneau du temps est en " + y.ToString("0.00", CultureInfo.InvariantCulture)
                        + " de la hauteur de l'image : il doit tenir entre " + bas.ToString("0.00", CultureInfo.InvariantCulture)
                        + " (la ligne du bas) et " + haut.ToString("0.00", CultureInfo.InvariantCulture) + " (les colonnes)");
            }
        }
    }
}
