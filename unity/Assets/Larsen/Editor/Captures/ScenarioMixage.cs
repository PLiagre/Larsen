using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Le mixage au milieu du combat (groupe « mixage » : `-larsenScenario mixage`), avec la caméra de jeu : la première salle
    // est en combat, sa première vague est entrée et ses ennemis sont autour du héros, l'intensité est au maximum et le
    // morceau joue ses quatre couches. Les trois se jouent dans l'ordre de leur nom, « b-coup-dans-le-vide-puis-porte » puis
    // « c-ultime » suivant « a-pleines-couches » sur la même scène, la même horloge audio figée et la même caméra. Le temps du
    // jeu est arrêté ; le scénario mène le héros d'un pas fixe, et aucun ennemi ne frappe : l'horloge audio, que lisent les
    // vagues et les ennemis, ne passe jamais le temps où le scénario la pose.
    //   - « a-pleines-couches » : le héros frappe un ennemi, hors du temps, au milieu de la vague. Le scénario échoue si le
    //     plan des couches ne veut pas toutes les couches du morceau, si le coup du héros ne touche aucun ennemi ou ne fait
    //     partir aucun son de la famille des coups depuis l'habilleur du Studio, s'il n'y a pas d'habilleur, si aucune
    //     source de la famille de la musique ou de celle des coups n'existe dans la scène (le contrôle ne prouverait rien), ou
    //     si une source de la scène, l'habilleur et ses enfants compris, joue sans famille ou à un autre volume que le niveau
    //     de sa famille (`Mixage.SourcesHorsDuMixage`) : le message liste ces fautes. Le nombre de sources par famille est écrit
    //     au journal.
    //   - « b-coup-dans-le-vide-puis-porte » : hors du temps, le héros frappe d'abord là où aucun ennemi n'est à portée, puis,
    //     au milieu des ennemis, le premier coup de la suite qui touche. Le scénario échoue si le coup dans le vide ne fait
    //     pas partir exactement un son, de la famille des coups, celui du sifflement de sa lame, ou s'il touche quelque chose
    //     ou fait partir un autre son en finissant ; si le coup porté ne fait pas partir exactement un sifflement et un
    //     claquement, sans autre son que celui de l'ennemi touché ou abattu ; ou si une source de la scène joue hors du
    //     mixage. Les sons partis de chaque coup s'écrivent sur la photo, sur une toile posée par-dessus l'écran, et au
    //     journal.
    //   - « c-ultime » : l'ultime chargé à plein part pile sur un temps au milieu des ennemis, et le héros avance jusqu'au coup
    //     de l'ultime, l'onde entière autour de lui. Le scénario échoue si la pression ne fait pas partir exactement les sons
    //     qu'un geste ne joue qu'une fois : sur le temps, un son de la banque `ultime` et un de `geste_juste`, rien d'autre ;
    //     hors du temps, le seul son de la banque `ultime` ; si le héros porte une source audio (un second son partirait de
    //     lui) ; si l'ultime ne touche aucun ennemi ou que son onde ne se voit pas ; ou si une source de la scène joue hors du
    //     mixage, comme au premier scénario.
    static class ScenarioMixage
    {
        const int IMAGES_DE_POSE = 10;
        // La fréquence de l'horloge audio figée.
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel le héros entre dans le cercle de départ : la salle s'ouvre sur le suivant.
        const int TEMPS_DE_L_ENTREE = 2;
        // Un demi-temps : à ce point d'un temps, un geste est hors de toute fenêtre du temps.
        const double DEMI_TEMPS = 0.5;
        // Le temps de l'ultime, en temps après l'entrée de la première vague : pile sur un temps, pour que la pression soit
        // jugée sur le temps.
        const double TEMPS_DE_L_ULTIME = 1;
        // Là où le héros se bat, dans l'arène.
        static readonly Vector3 PLACE_DU_COMBAT = new Vector3(2.5f, 0, -2.5f);
        // L'ennemi que le héros frappe se pose à cette part de la portée de son coup, du côté droit de l'écran ; les autres, à
        // cette part du rayon de l'ultime, de sorte que l'ultime les atteint.
        const float PART_DE_LA_PORTEE = 0.8f;
        const float PART_DU_RAYON_DE_L_ULTIME = 0.6f;
        // Les ennemis se répartissent sur un tour complet autour du héros, en degrés.
        const float TOUR_COMPLET_DEG = 360f;
        // Le pas que le scénario donne au héros pour mener un coup jusqu'à son impact, et pour finir un geste, en secondes ; le
        // nombre de pas au-delà duquel un coup ou un geste est dit ne pas finir.
        const float PAS_S = 0.005f;
        const float PAS_DE_FIN_S = 0.01f;
        const int PAS_MAXIMAL = 2000;
        // Le bord de l'image que le héros et les ennemis ne passent pas, en part de l'image.
        const float MARGE_DE_L_IMAGE = 0.02f;
        // Le pas de la grille où la recherche promène le héros sur le sol pour trouver une place sans cible à portée, et ce que
        // le coup dans le vide laisse en plus de sa portée et du rayon d'une cible : l'élan du héros ne l'en approche pas.
        const float PAS_DE_LA_RECHERCHE_M = 0.5f;
        const float MARGE_DU_VIDE_M = 1.5f;
        // L'écriteau des sons partis : la taille de référence de la photo, sa place en bas de l'image, son corps.
        const float LARGEUR_DE_REFERENCE = 1600f;
        const float HAUTEUR_DE_REFERENCE = 900f;
        const float MARGE_DE_L_ECRITEAU_PX = 24f;
        const float HAUTEUR_DE_L_ECRITEAU_PX = 100f;
        const float MARGE_DU_TEXTE_PX = 14f;
        const int TAILLE_DU_TEXTE = 26;
        const float OPACITE_DU_FOND = 0.82f;
        // La part gauche du bas de l'image que tient le panneau des commandes : l'écriteau commence à sa droite.
        const float PART_DU_PANNEAU_DES_COMMANDES = 0.27f;
        // Les débuts des deux lignes de l'écriteau, et ce qu'elles disent quand aucun son n'est parti.
        const string DEBUT_DU_COUP_DANS_LE_VIDE = "coup dans le vide :";
        const string DEBUT_DU_COUP_PORTE = "coup porté :";
        const string AUCUN_SON = "aucun son";
        const string SEPARATEUR_DES_SONS = ", ";
        const string FLECHE_DU_REPLI = " → joue ";

        static readonly Color FOND = new Color(0.04f, 0.06f, 0.09f, OPACITE_DU_FOND);
        static readonly Color COULEUR_DU_TEXTE = new Color(0.92f, 0.94f, 0.96f, 1f);

        // Une horloge audio arrêtée là où le scénario la pose : la salle, les ennemis et le jugement du temps ne dépendent pas
        // de la cadence de la capture.
        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        // Ce que « a-pleines-couches » pose et que les suivants reprennent : l'horloge figée, l'écart de la caméra au héros, la
        // hauteur du héros et le temps où la première vague est entrée, puis, une fois posé, celui où elle est sortie de la
        // neige.
        static SourceAudioFigee source;
        static Vector3 ecartDeJeu;
        static float hauteurDuHeros;
        static long tempsDeLaPremiere;
        // La toile de l'écriteau que « b-coup-dans-le-vide-puis-porte » pose et que « c-ultime » ôte avant sa photo.
        static GameObject toile;

        [ScenarioDeCapture("mixage", "a-pleines-couches")]
        static IEnumerator PleinesCouches(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var combo = Retrouver<ComboDuHeros>();
            var habilleur = RetrouverLHabilleur();
            if (controle.horloge != horloge || combo.heros != controle || combo.horloge != horloge)
                throw new InvalidOperationException("le héros ou son combo ne suivent pas le morceau de la scène");
            if (salle.heros != controle || salle.horloge != horloge) throw new InvalidOperationException("la salle ne suit pas le héros et le morceau de la scène");
            if (!salle.Preparer()) throw new InvalidOperationException("la salle du jeu est refusée : " + salle.Refus);
            if (salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la salle n'attend pas avant d'être lancée : " + salle.Etat);
            if (salle.Donnees.Vagues.Count == 0) throw new InvalidOperationException("la salle du jeu n'a aucune vague");

            // La salle se joue seule, sur son fichier : la run ne charge pas la sienne à l'entrée du cercle.
            salle.AvantDOuvrir = null;
            ecartDeJeu = camera.transform.position - controle.transform.position;
            hauteurDuHeros = controle.transform.position.y;

            // Le morceau repart sur une horloge audio figée, avec les préférences de départ : le fichier du joueur ne déplace
            // pas la fenêtre du temps. La musique se tait : l'horloge figée ne doit pas se recaler sur une source qui avancerait.
            Time.timeScale = 0f;
            source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            double duree = 60.0 / horloge.reglages.tempo;

            // Le héros entre dans le cercle au milieu d'un temps : la salle s'ouvre sur le suivant ; la première vague entre
            // sur son temps.
            controle.Placer(salle.depart.position + Vector3.up * hauteurDuHeros);
            Physics.SyncTransforms();
            camera.transform.position = controle.transform.position + ecartDeJeu;
            source.TempsDsp = horloge.Depart + (TEMPS_DE_L_ENTREE + DEMI_TEMPS) * duree;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            if (salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la salle : " + salle.Etat);
            tempsDeLaPremiere = salle.TempsDOuverture + salle.Donnees.Vagues[0].TempsApres;
            source.TempsDsp = horloge.Depart + tempsDeLaPremiere * duree;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            if (salle.VaguesParties < 1 || salle.EnnemisVivants == 0)
                throw new InvalidOperationException("la première vague n'est pas entrée sur son temps : " + salle.VaguesParties + " vague(s), " + salle.EnnemisVivants + " ennemi(s)");

            // Les ennemis de la vague sortent de la neige, et le coup du héros ne les touche qu'une fois sortis : l'horloge se
            // pose sur le premier temps où chacun l'est, et c'est de ce temps que partent les coups des scénarios du groupe.
            tempsDeLaPremiere += TempsDeLaSortie(salle);
            source.TempsDsp = horloge.Depart + tempsDeLaPremiere * duree;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            var enSortie = salle.Ennemis.Where(e => e.SortDuSol).Select(e => e.reglages.type).ToList();
            if (enSortie.Count > 0) throw new InvalidOperationException("des ennemis de la première vague sortent encore de la neige : " + string.Join(", ", enSortie));

            // L'intensité monte par le chemin du jeu : chaque cible touchée est signalée au combo, jusqu'au maximum.
            int maximum = combo.Intensite.Regles.Maximum;
            for (int i = 0; i <= maximum && combo.Intensite.Valeur < maximum; i++)
                combo.Signaler(EvenementDuCombat.CibleTouchee);
            if (combo.Intensite.Valeur < maximum)
                throw new InvalidOperationException("l'intensité reste à " + combo.Intensite.Valeur + " sur " + maximum + " après " + (maximum + 1) + " cibles touchées");
            VerifierQueToutesLesCouchesSontVoulues(horloge);

            // Le héros se bat dans l'arène, la caméra avec lui, au milieu des ennemis de la vague ; l'un d'eux est à portée.
            controle.Placer(PLACE_DU_COMBAT + Vector3.up * hauteurDuHeros);
            camera.transform.position = controle.transform.position + ecartDeJeu;
            var (ennemis, vise) = Encercler(camera, controle, salle, PART_DE_LA_PORTEE * AttaqueDuHeros.DeLaSuite(controle.reglages, 0).portee);
            source.TempsDsp = horloge.Depart + (tempsDeLaPremiere + DEMI_TEMPS) * duree;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueTousSeVoient(camera, controle, ennemis);

            // Le héros frappe l'ennemi à portée, hors du temps : seul le son de l'impact part de l'habilleur.
            int partisAvant = habilleur.SonsPartis.Count;
            int ennemisTouches = 0;
            Action<Cible> toucher = cible =>
            {
                if (cible is ControleDeLEnnemi) ennemisTouches++;
            };
            controle.UneCibleEstTouchee += toucher;
            bool part = controle.Commander(ActionDuHeros.Attaque, vise);
            if (part)
            {
                for (int pas = 0; pas < PAS_MAXIMAL && ennemisTouches == 0; pas++)
                    controle.Avancer(PAS_S);
            }
            controle.UneCibleEstTouchee -= toucher;
            if (!part) throw new InvalidOperationException("l'attaque du héros ne part pas");
            if (ennemisTouches == 0) throw new InvalidOperationException("le coup du héros ne touche aucun ennemi en " + PAS_MAXIMAL + " pas");
            int sonsDesCoups = 0;
            for (int i = partisAvant; i < habilleur.SonsPartis.Count; i++)
                if (habilleur.SonsPartis[i].famille == FamilleDuSon.Coups) sonsDesCoups++;
            if (sonsDesCoups == 0)
                throw new InvalidOperationException("le coup du héros sur un ennemi ne fait partir aucun son de la famille des coups depuis l'habilleur du Studio (banque du coup : « " + controle.LigneDe(CoupRendu.Attaque).banque + " »)");

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueToutesLesCouchesSontVoulues(horloge);
            VerifierLeMixage("après le coup du héros");
        }

        [ScenarioDeCapture("mixage", "b-coup-dans-le-vide-puis-porte")]
        static IEnumerator CoupDansLeVidePuisPorte(Camera camera)
        {
            if (source == null) throw new InvalidOperationException("« a-pleines-couches » n'a pas posé l'horloge audio figée : « b-coup-dans-le-vide-puis-porte » se joue après lui");
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var habilleur = RetrouverLHabilleur();
            if (salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("la salle n'est pas restée en combat : " + salle.Etat);
            double duree = 60.0 / horloge.reglages.tempo;
            float portee = AttaqueDuHeros.DeLaSuite(controle.reglages, 0).portee;

            // Le coup d'avant se finit ; l'horloge audio se pose au milieu d'un temps, pour que les deux coups soient hors du
            // temps : aucun geste juste ne part. Le héros se détourne des ennemis, à une place où aucune cible n'est à portée.
            FinirLeGeste(controle);
            source.TempsDsp = horloge.Depart + (tempsDeLaPremiere + DEMI_TEMPS) * duree;
            var (placeDuVide, viseeDuVide) = ChercherLaPlaceDuVide(controle, portee);
            controle.Placer(placeDuVide);
            Physics.SyncTransforms();
            camera.transform.position = controle.transform.position + ecartDeJeu;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            // Le coup dans le vide : un seul son part, le sifflement de sa lame ; le coup se finit sans rien toucher ni faire
            // partir d'autre son.
            int partisAvant = habilleur.SonsPartis.Count;
            int coupsAvant = controle.CoupsPortes;
            if (!controle.Commander(ActionDuHeros.Attaque, viseeDuVide)) throw new InvalidOperationException("l'attaque du héros ne part pas, là où rien n'est à portée");
            string sifflement = controle.Automate.AttaqueEnCours.sifflement.banque;
            var dansLeVide = SonsPartisDepuis(habilleur, partisAvant);
            if (dansLeVide.Count != 1 || dansLeVide[0].famille != FamilleDuSon.Coups || dansLeVide[0].banqueDeLaLigne != sifflement)
                throw new InvalidOperationException("le coup dans le vide ne fait pas partir exactement le sifflement de sa lame (banque « " + sifflement + " ») dans la famille des coups : " + Lister(dansLeVide));
            FinirLeGeste(controle);
            if (controle.CoupsPortes != coupsAvant) throw new InvalidOperationException("le coup dans le vide touche quelque chose : " + (controle.CoupsPortes - coupsAvant) + " coup(s) porté(s)");
            dansLeVide = SonsPartisDepuis(habilleur, partisAvant);
            if (dansLeVide.Count != 1)
                throw new InvalidOperationException("le coup dans le vide fait partir d'autres sons en finissant : " + Lister(dansLeVide));
            string phraseDuVide = Phrase(DEBUT_DU_COUP_DANS_LE_VIDE, dansLeVide);
            Debug.Log("CAPTURE : " + phraseDuVide);

            // Le héros revient au milieu des ennemis, et la suite se ferme : le coup qui suit est le premier de la suite.
            controle.Placer(PLACE_DU_COMBAT + Vector3.up * hauteurDuHeros);
            camera.transform.position = controle.transform.position + ecartDeJeu;
            var (ennemis, vise) = Encercler(camera, controle, salle, PART_DE_LA_PORTEE * portee);
            var ennemiVise = ennemis[0];
            for (float ecoule = 0; ecoule <= controle.reglages.delaiDeLaSuite; ecoule += PAS_DE_FIN_S)
                controle.Avancer(PAS_DE_FIN_S);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueTousSeVoient(camera, controle, ennemis);

            // Le coup porté : le héros frappe l'ennemi visé et avance jusqu'à l'impact ; un sifflement et un claquement partent,
            // et rien d'autre que le son de l'ennemi touché ou abattu.
            partisAvant = habilleur.SonsPartis.Count;
            int ennemisTouches = 0;
            Action<Cible> toucher = cible =>
            {
                if (cible is ControleDeLEnnemi) ennemisTouches++;
            };
            controle.UneCibleEstTouchee += toucher;
            bool part = controle.Commander(ActionDuHeros.Attaque, vise);
            string sifflementPorte = part ? controle.Automate.AttaqueEnCours.sifflement.banque : null;
            string claquement = part ? controle.LigneDe(CoupRendu.Attaque).banque : null;
            if (part)
            {
                for (int pas = 0; pas < PAS_MAXIMAL && ennemisTouches == 0; pas++)
                    controle.Avancer(PAS_S);
            }
            controle.UneCibleEstTouchee -= toucher;
            if (!part) throw new InvalidOperationException("l'attaque du héros ne part pas, au milieu des ennemis");
            if (ennemisTouches == 0) throw new InvalidOperationException("le coup du héros ne touche aucun ennemi en " + PAS_MAXIMAL + " pas");
            var porte = SonsPartisDepuis(habilleur, partisAvant);
            int sifflements = porte.Count(s => s.banqueDeLaLigne == sifflementPorte);
            int claquements = porte.Count(s => s.banqueDeLaLigne == claquement && s.banqueDeLaLigne != sifflementPorte);
            int autres = porte.Count(s => s.banqueDeLaLigne != sifflementPorte && s.banqueDeLaLigne != claquement
                && s.banqueDeLaLigne != HabilleurStudio.SON_ENNEMI_TOUCHE && s.banqueDeLaLigne != HabilleurStudio.SON_ENNEMI_TOMBE);
            if (sifflements != 1 || claquements != 1 || autres != 0)
                throw new InvalidOperationException("le coup porté fait partir " + sifflements + " sifflement(s) (banque « " + sifflementPorte + " ») et "
                    + claquements + " claquement(s) (banque « " + claquement + " ») au lieu d'un de chaque, et " + autres + " autre(s) son(s) : " + Lister(porte));
            string phraseDuCoup = Phrase(DEBUT_DU_COUP_PORTE, porte);
            Debug.Log("CAPTURE : " + phraseDuCoup);

            // L'écriteau dit les sons partis ; la caméra se tient sur le héros et l'ennemi frappé.
            PoserLEcriteau(phraseDuVide, phraseDuCoup);
            var milieu = ennemiVise != null ? (controle.transform.position + ennemiVise.transform.position) / 2f : controle.transform.position;
            camera.transform.position = milieu + ecartDeJeu;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueTousSeVoient(camera, controle, ennemiVise != null ? new[] { ennemiVise } : new ControleDeLEnnemi[0]);
            VerifierLeMixage("après le coup dans le vide puis porté");
        }

        [ScenarioDeCapture("mixage", "c-ultime")]
        static IEnumerator Ultime(Camera camera)
        {
            // L'écriteau du scénario d'avant n'est pas sur la photo de l'ultime.
            if (toile != null) Object.DestroyImmediate(toile);
            toile = null;
            if (source == null) throw new InvalidOperationException("« a-pleines-couches » n'a pas posé l'horloge audio figée : « c-ultime » se joue après lui");
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var effets = Retrouver<EffetsDuHeros>();
            var habilleur = RetrouverLHabilleur();
            var r = controle.reglages;
            if (salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("la salle n'est pas restée en combat : " + salle.Etat);
            double duree = 60.0 / horloge.reglages.tempo;

            // Le coup d'avant se finit, puis le héros revient au milieu des ennemis encore en vie, tous à portée de l'ultime ;
            // l'horloge audio se pose pile sur un temps.
            FinirLeGeste(controle);
            controle.Placer(PLACE_DU_COMBAT + Vector3.up * hauteurDuHeros);
            camera.transform.position = controle.transform.position + ecartDeJeu;
            var (ennemis, vise) = Encercler(camera, controle, salle, r.rayonDeLUltime * PART_DU_RAYON_DE_L_ULTIME);
            source.TempsDsp = horloge.Depart + (tempsDeLaPremiere + TEMPS_DE_L_ULTIME) * duree;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueTousSeVoient(camera, controle, ennemis);

            // L'ultime chargé à plein part : la pression fait partir ses sons, une fois chacun.
            for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) controle.Automate.Charger();
            if (!controle.Automate.UltimePret) throw new InvalidOperationException("l'ultime n'est pas prêt, sa jauge pleine");
            int partisAvant = habilleur.SonsPartis.Count;
            int touchesAvant = controle.CoupsPortes;
            bool juge = false;
            GesteDuHeros geste = default;
            Action<GesteDuHeros> noter = g =>
            {
                juge = true;
                geste = g;
            };
            controle.UnGesteEstJuge += noter;
            bool part = controle.Commander(ActionDuHeros.Ultime, vise);
            controle.UnGesteEstJuge -= noter;
            if (!part) throw new InvalidOperationException("l'ultime ne part pas, sa jauge pleine");
            if (!juge) throw new InvalidOperationException("la pression de l'ultime n'a rendu aucun geste jugé");

            var partis = new List<HabilleurStudio.SonParti>();
            for (int i = partisAvant; i < habilleur.SonsPartis.Count; i++) partis.Add(habilleur.SonsPartis[i]);
            var attendus = new List<string> { HabilleurStudio.SON_ULTIME };
            if (geste.SurLeTemps) attendus.Add(HabilleurStudio.SON_GESTE_JUSTE);
            var cles = partis.Select(s => s.cle).OrderBy(c => c, StringComparer.Ordinal).ToList();
            attendus.Sort(StringComparer.Ordinal);
            string quand = geste.SurLeTemps ? "sur le temps" : "hors du temps";
            Debug.Log("CAPTURE : la pression de l'ultime, " + quand + ", fait partir : " + (cles.Count > 0 ? string.Join(", ", cles) : "aucun son"));
            if (!cles.SequenceEqual(attendus))
                throw new InvalidOperationException("la pression de l'ultime, " + quand + ", fait partir « " + string.Join(", ", cles) + " » au lieu de « " + string.Join(", ", attendus) + " » : un geste ne sonne qu'une fois, par sa banque");
            if (partis.Any(s => s.famille != FamilleDuSon.Coups))
                throw new InvalidOperationException("la pression de l'ultime fait partir un son hors de la famille des coups");
            if (controle.GetComponentsInChildren<AudioSource>(true).Length > 0)
                throw new InvalidOperationException("le héros porte une source audio : un second son partirait de lui");

            // Le héros avance jusqu'au coup de l'ultime : l'onde entière est autour de lui, au milieu des ennemis.
            for (int pas = 0; pas < PAS_MAXIMAL && controle.Automate.Etat != EtatDuHeros.CoupDeLUltime; pas++)
                controle.Avancer(PAS_DE_FIN_S);
            if (controle.Automate.Etat != EtatDuHeros.CoupDeLUltime) throw new InvalidOperationException("le héros n'arrive pas au coup de son ultime : " + controle.Automate.Etat);
            controle.Avancer(r.dureeDuCoupDeLUltime / 2);
            if (controle.CoupsPortes == touchesAvant) throw new InvalidOperationException("l'ultime ne touche aucun ennemi, au milieu d'eux");
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            effets.Actualiser();
            if (controle.Automate.Etat != EtatDuHeros.CoupDeLUltime) throw new InvalidOperationException("le héros n'est pas dans le coup de son ultime : " + controle.Automate.Etat);
            if (!effets.OndeVisible) throw new InvalidOperationException("l'onde de l'ultime ne se voit pas pendant son coup");
            VerifierLeMixage("après l'ultime");
        }

        // Les sons que l'habilleur a fait partir depuis que sa liste comptait `depuis` sons.
        static List<HabilleurStudio.SonParti> SonsPartisDepuis(HabilleurStudio habilleur, int depuis)
        {
            var partis = new List<HabilleurStudio.SonParti>();
            for (int i = depuis; i < habilleur.SonsPartis.Count; i++) partis.Add(habilleur.SonsPartis[i]);
            return partis;
        }

        // Un son parti, tel qu'il s'écrit : la banque de sa ligne, et, quand son repli a joué, la banque qui a joué.
        static string Dire(HabilleurStudio.SonParti son) =>
            son.cle == son.banqueDeLaLigne ? son.banqueDeLaLigne : son.banqueDeLaLigne + FLECHE_DU_REPLI + son.cle;

        // Une ligne de l'écriteau : son début, puis chaque son parti ; « aucun son » quand rien n'est parti.
        static string Phrase(string debut, IEnumerable<HabilleurStudio.SonParti> sons)
        {
            var dits = sons.Select(Dire).ToList();
            return debut + " " + (dits.Count > 0 ? string.Join(SEPARATEUR_DES_SONS, dits) : AUCUN_SON);
        }

        // Les sons partis pour un message d'échec : la banque qui a joué, celle de la ligne et la famille de chacun.
        static string Lister(IEnumerable<HabilleurStudio.SonParti> sons)
        {
            var dits = sons.Select(s => "« " + s.cle + " » (ligne « " + s.banqueDeLaLigne + " », famille " + s.famille + ")").ToList();
            return dits.Count > 0 ? string.Join(", ", dits) : AUCUN_SON;
        }

        // La place du sol la plus proche de celle du combat d'où un coup du héros ne touche aucune cible : chaque cible
        // touchable est plus loin que la portée du coup, le rayon de la cible et `MARGE_DU_VIDE_M`. Rend cette place, à la
        // hauteur du héros, et une visée dans le plan du sol, à l'opposé de la cible la plus proche.
        static (Vector3 place, Vector2 visee) ChercherLaPlaceDuVide(ControleDuHeros controle, float portee)
        {
            var objetDuSol = GameObject.Find("Sol");
            var renduDuSol = objetDuSol != null ? objetDuSol.GetComponent<Renderer>() : null;
            if (renduDuSol == null) throw new InvalidOperationException("la scène n'a pas de sol avec un rendu : son étendue n'est pas connue");
            var sol = renduDuSol.bounds;
            float rayonDuHeros = controle.Corps.radius;
            var cibles = Cible.Toutes
                .Where(c => c != null && c.isActiveAndEnabled && c.Touchable)
                .Select(c => (position: c.transform.position, limite: portee + c.Rayon + MARGE_DU_VIDE_M))
                .ToList();
            if (cibles.Count == 0) throw new InvalidOperationException("aucune cible touchable dans la scène : le coup dans le vide ne prouverait rien");

            Vector3? meilleure = null;
            Vector2 visee = Vector2.right;
            float ecartAuCombat = float.MaxValue;
            for (float x = sol.min.x + rayonDuHeros; x <= sol.max.x - rayonDuHeros; x += PAS_DE_LA_RECHERCHE_M)
            {
                for (float z = sol.min.z + rayonDuHeros; z <= sol.max.z - rayonDuHeros; z += PAS_DE_LA_RECHERCHE_M)
                {
                    var place = new Vector3(x, hauteurDuHeros, z);
                    float ecart = Vector2.Distance(new Vector2(x, z), new Vector2(PLACE_DU_COMBAT.x, PLACE_DU_COMBAT.z));
                    if (!(ecart < ecartAuCombat)) continue;
                    bool libre = true;
                    float plusPres = float.MaxValue;
                    var versLePlusProche = Vector2.zero;
                    foreach (var (position, limite) in cibles)
                    {
                        var depuis = new Vector2(x - position.x, z - position.z);
                        if (depuis.magnitude <= limite)
                        {
                            libre = false;
                            break;
                        }
                        if (depuis.magnitude < plusPres)
                        {
                            plusPres = depuis.magnitude;
                            versLePlusProche = depuis;
                        }
                    }
                    if (!libre) continue;
                    ecartAuCombat = ecart;
                    meilleure = place;
                    visee = versLePlusProche.normalized;
                }
            }
            if (!meilleure.HasValue)
                throw new InvalidOperationException("aucune place du sol (" + sol.min + " à " + sol.max + ") n'est à plus de la portée du coup, du rayon d'une cible et de " + MARGE_DU_VIDE_M + " m de chacune des " + cibles.Count + " cibles touchables");
            return (meilleure.Value, visee);
        }

        // L'écriteau des sons partis : une toile posée par-dessus l'écran, une bande sombre en bas de l'image qui porte les deux
        // lignes. Celle qui reste d'un écriteau précédent est ôtée.
        static void PoserLEcriteau(string premiereLigne, string secondeLigne)
        {
            if (toile != null) Object.DestroyImmediate(toile);
            toile = new GameObject("Toile des sons partis", typeof(Canvas), typeof(CanvasScaler));
            toile.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var echelle = toile.GetComponent<CanvasScaler>();
            echelle.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            echelle.referenceResolution = new Vector2(LARGEUR_DE_REFERENCE, HAUTEUR_DE_REFERENCE);
            echelle.matchWidthOrHeight = 0.5f;

            var fond = new GameObject("Bande des sons partis", typeof(Image));
            fond.transform.SetParent(toile.transform, false);
            var image = fond.GetComponent<Image>();
            image.color = FOND;
            image.raycastTarget = false;
            var r = image.rectTransform;
            r.anchorMin = new Vector2(PART_DU_PANNEAU_DES_COMMANDES, 0f);
            r.anchorMax = new Vector2(1f, 0f);
            r.offsetMin = new Vector2(MARGE_DE_L_ECRITEAU_PX, MARGE_DE_L_ECRITEAU_PX);
            r.offsetMax = new Vector2(-MARGE_DE_L_ECRITEAU_PX, MARGE_DE_L_ECRITEAU_PX + HAUTEUR_DE_L_ECRITEAU_PX);

            var t = new GameObject("Texte", typeof(Text)).GetComponent<Text>();
            t.transform.SetParent(fond.transform, false);
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = TAILLE_DU_TEXTE;
            t.alignment = TextAnchor.MiddleLeft;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.color = COULEUR_DU_TEXTE;
            t.text = premiereLigne + "\n" + secondeLigne;
            t.raycastTarget = false;
            t.rectTransform.anchorMin = Vector2.zero;
            t.rectTransform.anchorMax = Vector2.one;
            t.rectTransform.offsetMin = new Vector2(MARGE_DU_TEXTE_PX, 0f);
            t.rectTransform.offsetMax = new Vector2(-MARGE_DU_TEXTE_PX, 0f);
        }

        // Le plan des couches veut toutes les couches du morceau, et le morceau en a autant que de pistes.
        static void VerifierQueToutesLesCouchesSontVoulues(HorlogeDuMorceau horloge)
        {
            var plan = horloge.PlanDesCouches;
            if (plan == null) throw new InvalidOperationException("le morceau n'a pas de plan des couches");
            int pistes = PistesDuMorceau.Noms.Count;
            if (plan.NombreDeCouches != pistes) throw new InvalidOperationException("le plan a " + plan.NombreDeCouches + " couches au lieu des " + pistes + " pistes du morceau");
            if (plan.CouchesVoulues != plan.NombreDeCouches)
                throw new InvalidOperationException("l'intensité au maximum, le plan veut " + plan.CouchesVoulues + " couches sur " + plan.NombreDeCouches);
        }

        // Toutes les sources audio de la scène, inactives et enfants de l'habilleur compris, jouent au niveau de leur famille.
        // Écrit au journal le nombre de sources par famille. Échoue aussi si la scène n'a aucune source de la musique ou des
        // coups : le contrôle ne prouverait rien.
        static void VerifierLeMixage(string quand)
        {
            var reglages = ReglagesDuMixage.Livres();
            if (reglages == null) throw new InvalidOperationException("les réglages du mixage manquent dans Resources (" + ReglagesDuMixage.NOM_RESSOURCE + ")");
            var sources = Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var familles = (FamilleDuSon[])Enum.GetValues(typeof(FamilleDuSon));
            var nombre = new int[familles.Length];
            int sansFamille = 0;
            foreach (var audio in sources)
            {
                var rangement = audio.GetComponent<SourceDuMixage>();
                if (rangement == null) sansFamille++;
                else nombre[(int)rangement.Famille]++;
            }
            var compte = new List<string>();
            foreach (var famille in familles) compte.Add(famille + " " + nombre[(int)famille]);
            compte.Add("sans famille " + sansFamille);
            Debug.Log("CAPTURE : les " + sources.Length + " sources audio de la scène " + quand + " : " + string.Join(", ", compte));

            var fautes = Mixage.SourcesHorsDuMixage(sources, reglages);
            if (fautes.Count > 0)
                throw new InvalidOperationException(fautes.Count + " source(s) jouent hors du mixage " + quand + " :\n" + string.Join("\n", fautes));
            foreach (var famille in new[] { FamilleDuSon.Musique, FamilleDuSon.Coups })
                if (nombre[(int)famille] == 0)
                    throw new InvalidOperationException("aucune source de la famille " + famille + " dans la scène " + quand + " : le contrôle du mixage ne prouverait rien");
        }

        // Les temps entiers que dure la sortie de la neige la plus longue des ennemis en vie de la salle, marque comprise ;
        // 0 si aucun n'en sort.
        static long TempsDeLaSortie(ControleDeLaSalle salle)
        {
            long plusLongue = 0;
            foreach (var ennemi in salle.Ennemis)
                if (ennemi != null && ennemi.reglages != null)
                    plusLongue = Math.Max(plusLongue, ennemi.reglages.tempsDeLaMarque + ennemi.reglages.tempsDeLaSortie);
            return plusLongue;
        }

        // Pose les ennemis en vie de la salle autour du héros, répartis sur un tour complet à partir de la droite de l'écran :
        // le premier à `distanceDuPremier`, les autres sur le cercle de l'ultime. Rend les ennemis posés et la visée du héros
        // vers le premier, dans le plan du sol.
        static (List<ControleDeLEnnemi> ennemis, Vector2 vise) Encercler(Camera camera, ControleDuHeros controle, ControleDeLaSalle salle, float distanceDuPremier)
        {
            var vivants = salle.Ennemis.ToList();
            if (vivants.Count == 0) throw new InvalidOperationException("aucun ennemi en vie autour du héros");
            var droite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            var ici = controle.transform.position;
            float anneau = controle.reglages.rayonDeLUltime * PART_DU_RAYON_DE_L_ULTIME;
            for (int i = 0; i < vivants.Count; i++)
            {
                var sens = Quaternion.AngleAxis(TOUR_COMPLET_DEG * i / vivants.Count, Vector3.up) * droite;
                Deplacer(vivants[i], ici + sens * (i == 0 ? distanceDuPremier : anneau));
            }
            Physics.SyncTransforms();
            return (vivants, new Vector2(droite.x, droite.z));
        }

        // Déplace l'ennemi au sol en `ou`, sans toucher à ce qu'il est : éveillé, il le reste.
        static void Deplacer(ControleDeLEnnemi ennemi, Vector3 ou)
        {
            ennemi.CorpsDeLEnnemi.enabled = false;
            ennemi.transform.position = new Vector3(ou.x, ennemi.transform.position.y, ou.z);
            ennemi.CorpsDeLEnnemi.enabled = true;
        }

        // Le héros et chaque ennemi posé tiennent dans l'image, hors de ses bords.
        static void VerifierQueTousSeVoient(Camera camera, ControleDuHeros controle, IReadOnlyList<ControleDeLEnnemi> ennemis)
        {
            var points = new List<(string nom, Vector3 point)> { ("le héros", controle.transform.position) };
            foreach (var ennemi in ennemis) points.Add(("l'ennemi " + ennemi.reglages.type, ennemi.transform.position));
            foreach (var (nom, point) in points)
            {
                var v = camera.WorldToViewportPoint(point);
                if (v.z <= 0 || v.x < MARGE_DE_L_IMAGE || v.x > 1 - MARGE_DE_L_IMAGE || v.y < MARGE_DE_L_IMAGE || v.y > 1 - MARGE_DE_L_IMAGE)
                    throw new InvalidOperationException(nom + " ne tient pas dans l'image : le point " + point + " tombe en " + v);
            }
        }

        // Le geste d'avant se finit, par petits pas, jusqu'au repos.
        static void FinirLeGeste(ControleDuHeros controle)
        {
            for (int pas = 0; pas < PAS_MAXIMAL && controle.Automate.Etat != EtatDuHeros.Libre; pas++)
                controle.Avancer(PAS_DE_FIN_S);
            if (controle.Automate.Etat != EtatDuHeros.Libre) throw new InvalidOperationException("le geste d'avant ne se finit pas : " + controle.Automate.Etat);
        }

        static HabilleurStudio RetrouverLHabilleur()
        {
            var habilleur = Object.FindFirstObjectByType<HabilleurStudio>();
            if (habilleur == null) throw new InvalidOperationException("la scène n'a pas d'habilleur du Studio : aucun son de coup ne part, le contrôle ne prouverait rien");
            return habilleur;
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
