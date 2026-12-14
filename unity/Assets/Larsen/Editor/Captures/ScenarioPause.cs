using System;
using System.Collections;
using UnityEngine;

namespace Larsen.Captures
{
    // La pause (groupe « pause » : `-larsenScenario pause`) : la pause ouverte pendant que l'ennemi annonçait un coup sur
    // le héros, le combo à trois gardé et dit dans sa phrase avec les temps qui restent avant qu'il commence à retomber ;
    // la ligne « Battement au sol » passée sur « affiché » ; la mesure du retard du son en cours, ses touches nommées
    // et le témoin au repos ; la mesure refusée, ses chiffres et la voie à la main ; la page « Commandes et règles »
    // ouverte à la place des lignes, le panneau des commandes en icônes et ses cinq phrases de règles ; la confirmation de « Quitter le jeu » ; puis le retard
    // réglé à la main, choisi par le pointeur et seul désigné, sa phrase disant dans quel sens le régler. Les sept se jouent
    // dans l'ordre de leur nom : « annonce » fabrique l'ennemi, monte le combo, pose l'horloge audio figée et des
    // préférences sans fichier, ouvre la pause et vérifie que la zone a disparu ; « calibrage » laisse une mesure en cours
    // que « mesure-refusee » finit, sans rien entre eux ; « quitter » referme d'abord la page que « page-des-commandes » a
    // laissée ouverte. Ce que l'un pose reste pour le suivant.
    static class ScenarioPause
    {
        // La caméra garde sa rotation de la scène et recule le long de son axe de visée, vers le milieu héros-ennemi.
        const float DISTANCE_M = 11f;
        const int IMAGES_DE_POSE = 10;
        // Les images laissées à l'ennemi et à sa zone pour lire la pause ouverte.
        const int IMAGES_APRES_L_OUVERTURE = 2;
        // Le temps du morceau où l'annonce commence, et la fréquence de l'horloge audio figée.
        const int TEMPS_DU_DEBUT = 8;
        const int FREQUENCE = 48000;
        // L'ennemi se pose à cette part de sa portée de déclenchement : il frappe sans approcher, et sa zone couvre le héros.
        const float PART_DE_LA_PORTEE = 0.8f;
        // Les tapes déjà faites quand le calibrage est photographié.
        const int TAPES_PHOTOGRAPHIEES = 3;
        // Le temps du morceau du premier appui de la mesure, et les écarts, en part d'un temps, des appuis dispersés.
        const int TEMPS_DE_LA_MESURE = 16;
        static readonly double[] ECARTS_DISPERSES = { 0.3, -0.25, 0.4, -0.1, 0.2, -0.4, 0.15, -0.3 };
        // Les crans du retard réglé à la main pour la dernière photo.
        const int CRANS_A_LA_MAIN = 7;
        const float TOLERANCE = 0.01f;
        const string CONFIRMATION = "Valider encore pour quitter";
        // Les phrases de règles de la page, l'arène ayant ses réglages des couches : la zone, le hors-temps, la vie, le
        // combo, l'ultime.
        const int PHRASES_DE_LA_PAGE = 5;
        // Le combo que la pause annonce gardé, et les temps passés depuis ses gestes quand elle s'ouvre.
        const int COMBO_ANNONCE = 3;
        const int TEMPS_DEPUIS_LES_GESTES = 2;

        // Une horloge audio arrêtée là où le scénario la pose : la zone et le calibrage, comptés en temps audio, ne
        // dépendent pas de la cadence de la capture.
        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        static SourceAudioFigee source;

        // L'ennemi annonce son coup, la zone à moitié remplie sur le héros ; la pause s'ouvre : la zone disparaît, et
        // l'ennemi n'annonce plus rien.
        [ScenarioDeCapture("pause", "annonce")]
        static IEnumerator Annonce(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var ecran = Retrouver<EcranDuTemps>();
            if (ecran.heros != controle) throw new InvalidOperationException("la pause ne suspend pas le héros de la scène");

            // Le temps du jeu se fige : le héros ne bouge plus, et l'ennemi, planté pendant son annonce, ne lit que
            // l'horloge audio.
            Time.timeScale = 0f;

            // Le morceau repart sur une horloge audio figée, avec les préférences de départ : le fichier du joueur ne
            // déplace pas la fenêtre de la photo.
            source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            // La musique se tait : l'horloge figée ne doit pas se recaler sur une source qui, elle, avancerait.
            horloge.Taire();
            double duree = 60.0 / horloge.reglages.tempo;

            // L'ennemi, frais, à portée du héros ; il décide son attaque au milieu du temps qui précède le début.
            var versLaCamera = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            var ennemi = ScenarioEnnemi.PoserUnContact(controle, horloge, versLaCamera, PART_DE_LA_PORTEE);
            var zone = ennemi.Zone;
            if (zone == null) throw new InvalidOperationException("l'ennemi fabriqué n'a pas sa zone du danger");
            Physics.SyncTransforms();
            source.TempsDsp = horloge.Depart + (TEMPS_DU_DEBUT - 0.5) * duree;
            yield return null;
            if (ennemi.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("l'ennemi n'annonce pas son coup : " + ennemi.Automate.Etat);

            // Mi-annonce : la zone se voit sur le héros.
            source.TempsDsp = horloge.Depart + (TEMPS_DU_DEBUT + ennemi.reglages.tempsDAnnonce / 2.0) * duree;
            camera.transform.position = (controle.transform.position + ennemi.transform.position) / 2f - camera.transform.forward * DISTANCE_M;
            for (int i = 0; i < IMAGES_APRES_L_OUVERTURE; i++)
                yield return null;
            if (!zone.Visible) throw new InvalidOperationException("la zone ne se voit pas à mi-annonce");
            var ou = controle.transform.position;
            if (!ennemi.Automate.Attaque.Touche(new Vector2(ou.x, ou.z), controle.Corps.radius)) throw new InvalidOperationException("le héros n'est pas dans la zone");

            // Le combo du héros monte à trois de gestes justes, rapportés `TEMPS_DEPUIS_LES_GESTES` temps avant le temps de
            // combat lu : l'érosion n'a rien retiré quand la pause l'annonce gardé, et son délai a commencé à passer. Le
            // combo lit le temps avant que la pause s'ouvre, comme à chaque image.
            var combo = Retrouver<ComboDuHeros>();
            if (ecran.combo != combo) throw new InvalidOperationException("la pause ne dit pas le combo du héros de la scène");
            combo.Remettre();
            long temps = horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues);
            for (int i = 0; i < COMBO_ANNONCE; i++)
                combo.Combo.GesteJuste(temps - TEMPS_DEPUIS_LES_GESTES, temps);
            combo.Actualiser();
            int delai = combo.reglages.tempsAvantLErosion - TEMPS_DEPUIS_LES_GESTES;
            if (delai <= 0) throw new InvalidOperationException("le délai de l'érosion (" + combo.reglages.tempsAvantLErosion + " temps) est fini avant que la pause s'ouvre");

            // La pause s'ouvre : l'ennemi abandonne son annonce, et la zone disparaît à l'image suivante.
            ecran.Ouvrir();
            for (int i = 0; i < IMAGES_APRES_L_OUVERTURE; i++)
                yield return null;

            if (!ecran.Ouvert) throw new InvalidOperationException("la pause n'est pas ouverte");
            if (combo.Valeur != COMBO_ANNONCE) throw new InvalidOperationException("le combo vaut " + combo.Valeur + " au lieu de " + COMBO_ANNONCE + ", la pause ouverte");
            string phraseDuCombat = ecran.PhraseDuCombat.text;
            string annonce = "Combo : " + COMBO_ANNONCE + ", qui commence à retomber dans " + delai + " temps.";
            if (!phraseDuCombat.EndsWith(annonce, StringComparison.Ordinal))
                throw new InvalidOperationException("la pause ne dit pas le combo gardé et son délai, « " + annonce + " » : « " + phraseDuCombat + " »");
            if (ennemi.Automate.Etat == EtatDeLEnnemi.Annonce) throw new InvalidOperationException("l'ennemi annonce encore son coup, la pause ouverte");
            if (zone.Visible || zone.RenduDuContour.enabled || zone.RenduDuRemplissage.enabled)
                throw new InvalidOperationException("la zone se voit encore, la pause ouverte");
            if (ennemi.CoupsResolus != 0) throw new InvalidOperationException("un coup s'est résolu, la pause ouverte");
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
        }

        // La pause, toujours ouverte, sur la ligne « Battement au sol », passée sur « affiché » par la droite : le nom de la
        // ligne le dit, et l'état s'écrit dans les préférences sans fichier que « annonce » a posées.
        [ScenarioDeCapture("pause", "battement-au-sol")]
        static IEnumerator BattementAuSol(Camera camera)
        {
            var ecran = Retrouver<EcranDuTemps>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            if (!ecran.Ouvert) throw new InvalidOperationException("la pause n'est pas restée ouverte");
            var preferences = horloge.Preferences;
            if (preferences == null || preferences.Chemin != null) throw new InvalidOperationException("les préférences de la capture ne sont pas celles, sans fichier, que « annonce » a posées");
            string cache = "Battement au sol : " + EcranDuTemps.BATTEMENT_CACHE;
            if (!ecran.NomDeLaLigne(LigneDeLEcran.BattementAuSol).text.Contains(cache))
                throw new InvalidOperationException("la ligne ne dit pas « " + cache + " » au départ : " + ecran.NomDeLaLigne(LigneDeLEcran.BattementAuSol).text);

            ecran.Choisir(LigneDeLEcran.BattementAuSol);
            if (ecran.Ligne != LigneDeLEcran.BattementAuSol) throw new InvalidOperationException("la pause n'est pas sur « Battement au sol » : " + ecran.Ligne);
            ecran.Droite();
            if (!preferences.BattementAuSol) throw new InvalidOperationException("la droite n'affiche pas le battement au sol");
            string affiche = "Battement au sol : " + EcranDuTemps.BATTEMENT_AFFICHE;
            string nom = ecran.NomDeLaLigne(LigneDeLEcran.BattementAuSol).text;
            if (!nom.Contains(affiche)) throw new InvalidOperationException("la ligne ne dit pas « " + affiche + " » : " + nom);
            if (ecran.PhraseDeLaLigne(LigneDeLEcran.BattementAuSol) != null) throw new InvalidOperationException("la ligne du battement porte une phrase");
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
        }

        // La pause, toujours ouverte, sur la ligne du retard du son, mesure en cours : trois appuis faits, chacun pile sur
        // un temps, et l'horloge arrêtée sur le dernier. Le témoin reste pourtant au repos : la mesure ne montre aucun temps
        // à l'image, elle mesure ce que le joueur entend.
        [ScenarioDeCapture("pause", "calibrage")]
        static IEnumerator Calibrage(Camera camera)
        {
            var ecran = Retrouver<EcranDuTemps>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            if (!ecran.Ouvert) throw new InvalidOperationException("la pause n'est pas restée ouverte");
            if (source == null) throw new InvalidOperationException("l'horloge audio figée n'est pas posée");

            ecran.Choisir(LigneDeLEcran.RetardDuSon);
            if (ecran.Ligne != LigneDeLEcran.RetardDuSon) throw new InvalidOperationException("la pause n'est pas sur la ligne du retard du son : " + ecran.Ligne);
            ecran.Valider();
            double duree = 60.0 / horloge.reglages.tempo;
            for (int i = 0; i < TAPES_PHOTOGRAPHIEES; i++)
            {
                source.TempsDsp = horloge.Depart + (TEMPS_DE_LA_MESURE + i) * duree;
                ecran.Valider();
            }
            if (!ecran.CalibrageEnCours || ecran.TapesFaites != TAPES_PHOTOGRAPHIEES)
                throw new InvalidOperationException("le calibrage n'est pas en cours : " + ecran.Texte);
            string phrase = ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text;
            string touches = ecran.TouchesDeLaMesure();
            if (touches.Length == 0 || !phrase.Contains(touches)) throw new InvalidOperationException("la phrase de la mesure ne nomme pas ses touches (« " + touches + " ») : " + phrase);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            if (ecran.BattementDuTemoin > TOLERANCE) throw new InvalidOperationException("le témoin bat pendant la mesure : " + ecran.BattementDuTemoin);
        }

        // La mesure finit sur des appuis dispersés : elle est refusée, la phrase dit de combien ils s'écartent et combien il
        // faut au plus, et qu'on peut régler à la main. L'horloge s'arrête entre deux temps : le témoin est éteint.
        [ScenarioDeCapture("pause", "mesure-refusee")]
        static IEnumerator MesureRefusee(Camera camera)
        {
            var ecran = Retrouver<EcranDuTemps>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            if (!ecran.CalibrageEnCours) throw new InvalidOperationException("la mesure n'est pas restée en cours");
            double duree = 60.0 / horloge.reglages.tempo;
            for (int i = ecran.TapesFaites; i < horloge.reglages.tapesDuCalibrage; i++)
            {
                source.TempsDsp = horloge.Depart + (TEMPS_DE_LA_MESURE + i + ECARTS_DISPERSES[i % ECARTS_DISPERSES.Length]) * duree;
                ecran.Valider();
            }
            if (!ecran.CalibrageRefuse) throw new InvalidOperationException("des appuis dispersés ne sont pas refusés : " + ecran.Texte);
            string phrase = ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text;
            if (!phrase.Contains("à la main") || !phrase.Contains("ms au plus")) throw new InvalidOperationException("le refus ne dit ni ses chiffres ni la voie à la main : " + phrase);
            source.TempsDsp = horloge.Depart + (TEMPS_DE_LA_MESURE + horloge.reglages.tapesDuCalibrage + 0.5) * duree;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            if (ecran.BattementDuTemoin > TOLERANCE) throw new InvalidOperationException("le témoin bat entre deux temps : " + ecran.BattementDuTemoin);
        }

        // « Commandes et règles » validée : la page prend la place du panneau des lignes, avec les icônes du panneau des
        // commandes et une phrase par règle ; elle reste ouverte pour sa photo.
        [ScenarioDeCapture("pause", "page-des-commandes")]
        static IEnumerator PageDesCommandes(Camera camera)
        {
            var ecran = Retrouver<EcranDuTemps>();
            if (!ecran.Ouvert) throw new InvalidOperationException("la pause n'est pas restée ouverte");

            ecran.Choisir(LigneDeLEcran.CommandesEtRegles);
            if (ecran.Ligne != LigneDeLEcran.CommandesEtRegles) throw new InvalidOperationException("la pause n'est pas sur « " + EcranDuTemps.TITRE_DE_LA_PAGE + " » : " + ecran.Ligne);
            ecran.Valider();
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (!ecran.PageOuverte) throw new InvalidOperationException("la validation n'ouvre pas la page des commandes");
            if (ecran.Page == null || !ecran.Page.gameObject.activeInHierarchy) throw new InvalidOperationException("la page des commandes n'est pas active");
            if (ecran.Panneau.gameObject.activeSelf) throw new InvalidOperationException("le panneau des lignes reste allumé sous la page");
            int textes = ecran.TextesDeLaPage.Count;
            if (textes == 0 || textes != ecran.PhrasesDeLaPage.Count)
                throw new InvalidOperationException("la page a " + textes + " textes pour " + ecran.PhrasesDeLaPage.Count + " phrases");
            int attendues = 0;
            foreach (var rangee in ecran.RangeesDeLaPage) attendues += rangee.boutons.Count + 1 + rangee.coups.Count;
            if (attendues == 0 || ecran.IconesDeLaPage.Count != attendues)
                throw new InvalidOperationException("la page a " + ecran.IconesDeLaPage.Count + " icônes pour " + ecran.RangeesDeLaPage.Count + " rangées de " + attendues + " icônes");
            if (ecran.PhrasesDeLaPage.Count != PHRASES_DE_LA_PAGE)
                throw new InvalidOperationException("la page a " + ecran.PhrasesDeLaPage.Count + " phrases de règles au lieu de " + PHRASES_DE_LA_PAGE);
            foreach (var phrase in ecran.PhrasesDeLaPage)
                if (phrase.texte.IndexOf("anneau", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new InvalidOperationException("une phrase de la page parle de l'anneau : " + phrase.texte);
            if (ecran.TitreDeLaPage.text != EcranDuTemps.TITRE_DE_LA_PAGE)
                throw new InvalidOperationException("le titre de la page est « " + ecran.TitreDeLaPage.text + " »");
            bool signe = false;
            foreach (var icone in ecran.IconesDeLaPage)
                if (icone.signe != null || icone.forme != null) signe = true;
            if (!signe) throw new InvalidOperationException("aucun bouton de la page ne porte son signe");
        }

        // « Quitter le jeu » validé une fois : la ligne demande de valider encore, et le jeu ne se ferme pas. L'action de
        // quitter est remplacée le temps du scénario : elle compte ses appels sans fermer l'éditeur. La page des commandes,
        // laissée ouverte par le scénario d'avant, se referme d'abord.
        [ScenarioDeCapture("pause", "quitter")]
        static IEnumerator Quitter(Camera camera)
        {
            var ecran = Retrouver<EcranDuTemps>();
            if (!ecran.Ouvert) throw new InvalidOperationException("la pause n'est pas restée ouverte");
            if (ecran.PageOuverte) ecran.FermerLaPage();

            int appels = 0;
            var original = ecran.Quitter;
            ecran.Quitter = () => appels++;
            ecran.Choisir(LigneDeLEcran.Quitter);
            if (ecran.Ligne != LigneDeLEcran.Quitter) throw new InvalidOperationException("la pause n'est pas sur « Quitter le jeu » : " + ecran.Ligne);
            ecran.Valider();
            ecran.Quitter = original;

            if (!ecran.ConfirmationDeQuitter) throw new InvalidOperationException("la première validation n'attend pas de confirmation");
            string ligne = ecran.NomDeLaLigne(LigneDeLEcran.Quitter).text;
            if (!ligne.Contains(CONFIRMATION)) throw new InvalidOperationException("la ligne ne demande pas de valider encore : " + ligne);
            if (appels != 0) throw new InvalidOperationException("le jeu a été quitté dès la première validation");
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
        }

        // Le retard réglé à la main, cran par cran ; le témoin, retardé d'autant, bat pile à l'instant où le son est entendu.
        // Le pointeur s'est posé sur la ligne de la tolérance, qu'il a choisie, puis est revenu sur celle du retard : elle
        // seule est désignée, par sa marque et son fond.
        [ScenarioDeCapture("pause", "retard-a-la-main")]
        static IEnumerator RetardALaMain(Camera camera)
        {
            var ecran = Retrouver<EcranDuTemps>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            if (!ecran.Ouvert) throw new InvalidOperationException("la pause n'est pas restée ouverte");
            ecran.Choisir(LigneDeLEcran.RetardDuSon);
            for (int i = 0; i < CRANS_A_LA_MAIN; i++) ecran.Droite();
            float attendu = horloge.reglages.decalageDeDepart + CRANS_A_LA_MAIN * horloge.reglages.pasDuDecalage;
            if (Mathf.Abs(horloge.Preferences.DecalageMs - attendu) > TOLERANCE)
                throw new InvalidOperationException("le retard réglé à la main vaut " + horloge.Preferences.DecalageMs + " ms au lieu de " + attendu);

            var tolerance = ecran.RectDeLaLigne(LigneDeLEcran.Tolerance);
            ecran.Survoler(RectTransformUtility.WorldToScreenPoint(null, tolerance.TransformPoint(tolerance.rect.center)));
            if (ecran.Ligne != LigneDeLEcran.Tolerance) throw new InvalidOperationException("le pointeur posé sur la tolérance ne la choisit pas : " + ecran.Ligne);
            var retard = ecran.RectDeLaLigne(LigneDeLEcran.RetardDuSon);
            ecran.Survoler(RectTransformUtility.WorldToScreenPoint(null, retard.TransformPoint(retard.rect.center)));
            if (ecran.Ligne != LigneDeLEcran.RetardDuSon || ecran.LigneSurvolee != LigneDeLEcran.RetardDuSon)
                throw new InvalidOperationException("le pointeur revenu sur le retard ne le choisit pas : " + ecran.Ligne);
            if (ecran.FondDeLaLigne(LigneDeLEcran.Tolerance).color.a > 0) throw new InvalidOperationException("la tolérance reste éclairée : deux lignes sont désignées");
            string sens = ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text;
            if (!sens.Contains("Le témoin bat avant le son : aller vers") || !sens.Contains("Après le son : aller vers"))
                throw new InvalidOperationException("la phrase du retard ne dit pas dans quel sens le régler : " + sens);

            double duree = 60.0 / horloge.reglages.tempo;
            source.TempsDsp = horloge.Depart + (TEMPS_DE_LA_MESURE * 2) * duree + attendu / 1000.0;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            if (ecran.BattementDuTemoin < 1 - TOLERANCE) throw new InvalidOperationException("le témoin ne bat pas à l'instant du temps entendu : " + ecran.BattementDuTemoin);
        }

        static T Retrouver<T>() where T : UnityEngine.Object
        {
            var trouve = UnityEngine.Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
