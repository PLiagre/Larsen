using System;
using System.Collections;
using System.Linq;
using Larsen.Coeur;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // L'arme portée change l'attaque (groupe « armes » : `-larsenScenario armes`), cinq photos dans l'ordre de leur nom ; ce
    // que l'une pose reste pour la suivante. Le héros, le mannequin, les effets et l'équipement sont ceux de la scène : le
    // héros frappe d'un vrai coup, hors du temps, le mannequin droit devant lui, et la caméra, rapprochée, garde la rotation
    // de la scène : le sol et la trace du coup se voient. L'estoc et la masse sont gelés hors du build : « a-taille » reprend
    // d'abord le fichier d'objets à genres et le fichier de run complet (« FichiersComplets »).
    //   - « a-taille » : rien n'est porté à l'emplacement de l'arme. Au milieu du coup, la trace est l'éventail court des
    //     réglages du héros, à sa portée.
    //   - « b-estoc » : la lance à bobine est portée, le mannequin à 2,8 m de centre à centre. Au milieu du coup, la trace est
    //     le trait fin de 3 m, qui atteint le mannequin : il est touché.
    //   - « c-masse-dressee » : la masse de ferraille est portée, le mannequin au contact. À la fin de l'élan, la trace est
    //     presque ouverte à sa portée, large, et le héros est dressé, avant de s'abattre.
    //   - « d-masse » : le coup de la masse, à son milieu : la trace entière, le héros abattu, le mannequin touché de 26
    //     points (les 22 de la masse et les 4 de son effet).
    //   - « e-carte-estoc » : la lance est au sol, sur le seuil, la masse est portée, le héros près du seuil : la carte du
    //     butin dit « emplacement : arme · estoc », le genre de l'arme au bout de l'emplacement.
    // L'horloge audio est figée au milieu d'un temps et le temps du jeu arrêté : chaque coup est hors du temps quelle que
    // soit la cadence de la capture, et l'automate du héros ne bouge que par les pas que le scénario lui donne.
    static class ScenarioArmes
    {
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel les coups partent : à un demi-temps de chaque temps, hors de toute fenêtre.
        const double TEMPS_DU_COUP = 4.5;
        const int IMAGES_DE_POSE = 10;
        // Le pas que le scénario donne à l'automate du héros, le temps du jeu figé, et le plus de pas qu'une avance attend :
        // une avance qui n'arrive pas échoue au lieu de tourner.
        const float PAS_DU_HEROS_S = 1f / 240f;
        const int PAS_MAX = 2000;
        // La caméra garde sa rotation de la scène et recule le long de son axe de visée, depuis le milieu de la ligne du coup :
        // à cette distance, le héros, la trace et le mannequin tiennent dans l'image, assez gros pour que le sol se lise.
        const float DISTANCE_DE_LA_CAMERA_M = 8f;
        // La ligne du coup, du héros à sa pointe : le plus loin que le mannequin se tient (2,8 m de centre à centre) et sa marge.
        const float LONGUEUR_DE_LA_LIGNE_M = 3.2f;
        // Le mannequin se tient à cet écart de plus que le contact des deux corps pour les coups courts.
        const float ECART_AU_CONTACT_M = 0.3f;
        // La distance de centre à centre du mannequin devant l'estoc : plus près que la portée de la lance (3 m).
        const float DISTANCE_DE_L_ESTOC_M = 2.8f;
        // Le héros se tient hors du cercle de départ de la salle, qui la lancerait, de cet écart de plus que son rayon.
        const float MARGE_DU_CERCLE_M = 0.5f;
        // Le héros s'approche du seuil jusqu'à cette part du rayon du butin, de côté : il ne cache pas l'objet.
        const float PART_DU_RAYON = 0.6f;
        // Le bord de l'image que la ligne du coup ne dépasse pas, en part de l'image.
        const float MARGE_DE_L_IMAGE = 0.02f;
        const float TOLERANCE_M = 1e-3f;

        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        static SourceAudioFigee source;
        // Où le héros regarde dans le plan du sol, de longueur 1, et le point où il se tient.
        static Vector3 direction;
        static Vector3 positionDuHeros;
        static float hauteurDuHeros;
        static float hauteurDuMannequin;
        static Vector3 ecartDeJeu;
        // Le compte des coups reçus par le mannequin avant le coup que le scénario joue.
        static int coupsAvant;

        [ScenarioDeCapture("armes", "a-taille")]
        static IEnumerator Taille(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            FichiersComplets.Reprendre();
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            var effets = Retrouver<EffetsDuHeros>();
            var equipement = EquipementDe(controle);
            var lance = Arme(equipement, "lance-a-bobine", "estoc");
            Arme(equipement, "masse-de-ferraille", "masse");
            MettreEnPlace(camera, controle, mannequin);

            equipement.Echanger(lance.Emplacement, null);
            if (controle.Genre != null) throw new InvalidOperationException("le héros porte encore une arme de genre « " + controle.Genre.Nom + " » : « a-taille » le montre sans arme");
            PoserLeMannequin(mannequin, controle.Corps.radius + mannequin.Rayon + ECART_AU_CONTACT_M);
            yield return null;

            var r = controle.reglages;
            Commander(controle);
            var attaque = controle.Automate.AttaqueEnCours;
            AvancerAuMilieuDuCoup(controle, attaque);
            PoserLaPose(controle, effets);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle, effets);

            if (attaque.genre != null) throw new InvalidOperationException("l'attaque sans arme porte le genre « " + attaque.genre.Nom + " »");
            float portee = AttaqueDuHeros.DeLaSuite(r, 0).portee;
            if (Mathf.Abs(attaque.portee - portee) > TOLERANCE_M) throw new InvalidOperationException("l'attaque sans arme porte à " + attaque.portee + " m au lieu de " + portee + ", celle du premier coup de la suite");
            VerifierLaTrace(effets, r, attaque, "sans arme");
        }

        [ScenarioDeCapture("armes", "b-estoc")]
        static IEnumerator Estoc(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            var effets = Retrouver<EffetsDuHeros>();
            var equipement = EquipementDe(controle);
            VerifierLaMiseEnPlace();
            var lance = Arme(equipement, "lance-a-bobine", "estoc");

            FinirLeCoup(controle);
            equipement.Echanger(lance.Emplacement, lance);
            if (controle.Genre != lance.Genre) throw new InvalidOperationException("la lance portée ne donne pas son genre au héros : « " + (controle.Genre != null ? controle.Genre.Nom : "aucun") + " »");
            PoserLeMannequin(mannequin, DISTANCE_DE_L_ESTOC_M);
            yield return null;

            var r = controle.reglages;
            coupsAvant = mannequin.CoupsRecus;
            Commander(controle);
            var attaque = controle.Automate.AttaqueEnCours;
            AvancerAuMilieuDuCoup(controle, attaque);
            PoserLaPose(controle, effets);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle, effets);

            VerifierLeGenre(attaque, lance.Genre);
            VerifierLaTrace(effets, r, attaque, "à l'estoc");
            // Le trait fin dessiné atteint le corps du mannequin, qui est touché.
            float jusqua = DISTANCE_DE_L_ESTOC_M - mannequin.Rayon;
            if (effets.RayonDeLaTrace < jusqua) throw new InvalidOperationException("le trait de l'estoc, dessiné sur " + effets.RayonDeLaTrace + " m, n'atteint pas le mannequin à " + jusqua + " m");
            VerifierLeCoupPorte(mannequin, 1);
        }

        [ScenarioDeCapture("armes", "c-masse-dressee")]
        static IEnumerator MasseDressee(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            var effets = Retrouver<EffetsDuHeros>();
            var equipement = EquipementDe(controle);
            VerifierLaMiseEnPlace();
            var masse = Arme(equipement, "masse-de-ferraille", "masse");

            FinirLeCoup(controle);
            equipement.Echanger(masse.Emplacement, masse);
            if (controle.Genre != masse.Genre) throw new InvalidOperationException("la masse portée ne donne pas son genre au héros : « " + (controle.Genre != null ? controle.Genre.Nom : "aucun") + " »");
            PoserLeMannequin(mannequin, controle.Corps.radius + mannequin.Rayon + ECART_AU_CONTACT_M);
            yield return null;

            var r = controle.reglages;
            coupsAvant = mannequin.CoupsRecus;
            Commander(controle);
            var automate = controle.Automate;
            var attaque = automate.AttaqueEnCours;
            // Jusqu'à la fin de l'élan, un pas avant le coup : le héros est dressé, il ne frappe pas encore.
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Elan && automate.TempsDansLEtat >= attaque.elan - PAS_DU_HEROS_S,
                () => automate.Etat != EtatDuHeros.Elan, "la fin de l'élan de la masse");
            PoserLaPose(controle, effets);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle, effets);

            VerifierLeGenre(attaque, masse.Genre);
            if (automate.Etat != EtatDuHeros.Elan) throw new InvalidOperationException("le héros n'est pas dans son élan : " + automate.Etat);
            if (!effets.TraceVisible) throw new InvalidOperationException("la trace de la masse ne se voit pas pendant l'élan");
            float entiere = EffetsDuHeros.RayonDessine(attaque.portee, r);
            if (effets.RayonDeLaTrace < 0.9f * entiere || effets.RayonDeLaTrace > entiere + TOLERANCE_M)
                throw new InvalidOperationException("la trace de la masse est ouverte sur " + effets.RayonDeLaTrace + " m : entre 90 % et 100 % de " + entiere + " m à la fin de l'élan");
            var gestes = controle.Gestes;
            if (gestes.MeneUnSquelette)
            {
                // Le corps à squelette joue l'animation de l'attaque aux durées du genre : l'élan se lit à son instant.
                string joue = gestes.Animation != null ? gestes.Animation.Geste : null;
                if (joue != AnimationDuHeros.ATTAQUE)
                    throw new InvalidOperationException("le lecteur du héros joue « " + joue + " » au lieu de « " + AnimationDuHeros.ATTAQUE + " » à la fin de l'élan de la masse");
            }
            else
            {
                var pose = gestes.Pose;
                if (!(pose.inclinaison < 0 && pose.elevation > 0 && pose.ecrasement < 0))
                    throw new InvalidOperationException("le héros n'est pas dressé à la fin de l'élan : inclinaison " + pose.inclinaison + ", élévation " + pose.elevation + ", écrasement " + pose.ecrasement);
            }
            if (mannequin.CoupsRecus != coupsAvant) throw new InvalidOperationException("le mannequin est touché avant le coup de la masse");
        }

        [ScenarioDeCapture("armes", "d-masse")]
        static IEnumerator Masse(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            var effets = Retrouver<EffetsDuHeros>();
            var equipement = EquipementDe(controle);
            VerifierLaMiseEnPlace();
            var masse = Arme(equipement, "masse-de-ferraille", "masse");
            var automate = controle.Automate;
            if (automate.Etat != EtatDuHeros.Elan || controle.Genre != masse.Genre) throw new InvalidOperationException("« c-masse-dressee » n'a pas laissé le héros dans l'élan de la masse : « d-masse » se joue après lui");

            var r = controle.reglages;
            var attaque = automate.AttaqueEnCours;
            AvancerAuMilieuDuCoup(controle, attaque);
            PoserLaPose(controle, effets);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle, effets);

            VerifierLeGenre(attaque, masse.Genre);
            VerifierLaTrace(effets, r, attaque, "à la masse");
            VerifierLeCoupPorte(mannequin, 1);
            // Les points de la masse et ceux de l'effet de dégâts porté, lus des données ; le coup est hors du temps : aucun
            // bonus du temps ne s'y ajoute.
            float attendu = attaque.degats + (float)equipement.Equipement.Effet(TypeDEffet.Degats);
            if (Mathf.Abs(mannequin.DerniersDegats - attendu) > TOLERANCE_M) throw new InvalidOperationException("le coup de la masse vaut " + mannequin.DerniersDegats + " au lieu de " + attendu + " (" + attaque.degats + " + l'effet de dégâts porté)");
        }

        [ScenarioDeCapture("armes", "e-carte-estoc")]
        static IEnumerator CarteEstoc(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var seuil = Retrouver<ButinDuSeuil>();
            var carte = Retrouver<CarteDuButin>();
            var salle = Retrouver<ControleDeLaSalle>();
            var equipement = EquipementDe(controle);
            VerifierLaMiseEnPlace();
            var lance = Arme(equipement, "lance-a-bobine", "estoc");
            var masse = Arme(equipement, "masse-de-ferraille", "masse");
            if (seuil.salle != salle || salle.porte == null || seuil.heros != controle) throw new InvalidOperationException("le seuil ne suit pas la salle ou le héros de la scène, ou la salle n'a pas sa porte");
            if (carte.seuil != seuil) throw new InvalidOperationException("la carte ne lit pas le seuil de la scène");

            // La masse reste portée et la lance est au sol : la carte montre deux objets différents, l'un posé, l'autre porté.
            FinirLeCoup(controle);
            equipement.Echanger(masse.Emplacement, masse);
            seuil.Poser(lance);
            if (!seuil.Pose || seuil.AuSol != lance) throw new InvalidOperationException("la lance n'est pas posée sur le seuil");
            // La lance sort de la neige en `TempsDApparitionDeLaRecompense` temps de l'horloge audio : des temps entiers passent, le
            // coup restant à un demi-temps de chaque temps, et la photo les voit passés.
            source.TempsDsp += salle.reglages.TempsDApparitionDeLaRecompense * 60.0 / Retrouver<HorlogeDuMorceau>().reglages.tempo;

            // Le héros s'approche, de côté, la caméra de jeu avec lui.
            controle.Placer(new Vector3(seuil.Seuil.x, hauteurDuHeros, seuil.Seuil.z) + Vector3.right * (seuil.reglages.rayonDuButin * PART_DU_RAYON));
            // Le cercle de départ lancerait la salle sous la photo : il se retire si le seuil est dedans.
            if (salle.HerosDansLeCercle()) salle.RetirerLeCercle();
            Physics.SyncTransforms();
            camera.transform.position = controle.transform.position + ecartDeJeu;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            carte.Actualiser();

            if (salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("le héros près du seuil a lancé la salle : " + salle.Etat);
            if (!seuil.HerosAPortee()) throw new InvalidOperationException("le héros placé près du seuil n'est pas à portée");
            if (!carte.Visible) throw new InvalidOperationException("la carte ne se montre pas, le héros à portée");
            var porte = equipement.Porte(lance.Emplacement);
            if (porte != masse) throw new InvalidOperationException("la masse n'est pas portée à l'emplacement de la lance");
            string attendu = string.Join("\n", CarteDuButin.Lignes(lance, lance.Emplacement, porte, carte.Touches()));
            if (carte.Texte != attendu) throw new InvalidOperationException("la carte dit « " + carte.Texte.Replace("\n", " / ") + " » au lieu de « " + attendu.Replace("\n", " / ") + " »");
            const string LIGNE = "emplacement : arme · estoc";
            if (carte.Texte.Split('\n').Count(l => l == LIGNE) != 1) throw new InvalidOperationException("la carte ne dit pas, une fois, « " + LIGNE + " » : « " + carte.Texte.Replace("\n", " / ") + " »");
        }

        // Pose la scène du groupe, une fois : l'horloge figée au milieu d'un temps, le temps du jeu arrêté, le héros face au
        // mannequin, hors du cercle de départ, et la caméra rapprochée.
        static void MettreEnPlace(Camera camera, ControleDuHeros controle, Mannequin mannequin)
        {
            var horloge = Retrouver<HorlogeDuMorceau>();
            var salle = Retrouver<ControleDeLaSalle>();
            ecartDeJeu = camera.transform.position - controle.transform.position;
            hauteurDuHeros = controle.transform.position.y;
            hauteurDuMannequin = mannequin.transform.position.y;

            Time.timeScale = 0f;
            source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            source.TempsDsp = horloge.Depart + TEMPS_DU_COUP * (60.0 / horloge.reglages.tempo);

            // La ligne du coup est centrée sur le mannequin de la scène, le long d'un axe de la caméra, au sens où le héros
            // se tient hors du cercle de départ.
            var milieu = new Vector3(mannequin.transform.position.x, hauteurDuHeros, mannequin.transform.position.z);
            var cercle = new Vector3(salle.depart.position.x, hauteurDuHeros, salle.depart.position.z);
            float horsDuCercle = salle.reglages.rayonDuDepart + controle.Corps.radius + MARGE_DU_CERCLE_M;
            var axes = new[] { camera.transform.right, -camera.transform.right, camera.transform.forward, -camera.transform.forward };
            bool trouve = false;
            foreach (var axe in axes)
            {
                var plat = Vector3.ProjectOnPlane(axe, Vector3.up).normalized;
                var depart = milieu - plat * (LONGUEUR_DE_LA_LIGNE_M / 2f);
                if (Vector3.Distance(depart, cercle) < horsDuCercle) continue;
                direction = plat;
                positionDuHeros = depart;
                trouve = true;
                break;
            }
            if (!trouve) throw new InvalidOperationException("aucun axe ne met le héros hors du cercle de départ : il lancerait la salle sous la photo");

            controle.Placer(positionDuHeros);
            var pivot = positionDuHeros + direction * (LONGUEUR_DE_LA_LIGNE_M / 2f);
            camera.transform.position = pivot - camera.transform.forward * DISTANCE_DE_LA_CAMERA_M;
            Physics.SyncTransforms();
            VerifierQueLaLigneSeVoit(camera);
        }

        // Le héros, le morceau et la scène sont ceux que « a-taille » a posés.
        static void VerifierLaMiseEnPlace()
        {
            if (source == null) throw new InvalidOperationException("« a-taille » n'a pas posé la scène du groupe : les scénarios se jouent dans l'ordre de leur nom");
        }

        // Le mannequin se tient droit devant le héros, à `distance` mètres de centre à centre, à sa hauteur de la scène.
        static void PoserLeMannequin(Mannequin mannequin, float distance)
        {
            var position = positionDuHeros + direction * distance;
            position.y = hauteurDuMannequin;
            mannequin.transform.position = position;
            Physics.SyncTransforms();
        }

        // Le héros et le bout de la ligne du coup tiennent dans l'image, hors de ses bords.
        static void VerifierQueLaLigneSeVoit(Camera camera)
        {
            foreach (var point in new[] { positionDuHeros, positionDuHeros + direction * LONGUEUR_DE_LA_LIGNE_M })
            {
                var v = camera.WorldToViewportPoint(point);
                if (v.z <= 0 || v.x < MARGE_DE_L_IMAGE || v.x > 1 - MARGE_DE_L_IMAGE || v.y < MARGE_DE_L_IMAGE || v.y > 1 - MARGE_DE_L_IMAGE)
                    throw new InvalidOperationException("la ligne du coup ne tient pas dans l'image : le point " + point + " tombe en " + v);
            }
        }

        // Presse l'attaque vers le mannequin, comme le bouton du joueur : le coup se fige sur l'arme portée à cet instant.
        static void Commander(ControleDuHeros controle)
        {
            if (controle.Automate.Etat != EtatDuHeros.Libre) throw new InvalidOperationException("le héros n'est pas libre avant le coup : " + controle.Automate.Etat);
            if (!controle.Commander(ActionDuHeros.Attaque, new Vector2(direction.x, direction.z))) throw new InvalidOperationException("l'attaque du héros ne part pas");
        }

        // Avance jusqu'au milieu de la fenêtre du coup : l'état est le coup, et la moitié de sa durée est passée.
        static void AvancerAuMilieuDuCoup(ControleDuHeros controle, AttaqueDuHeros attaque)
        {
            var automate = controle.Automate;
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Coup && automate.TempsDansLEtat >= attaque.coup / 2f,
                () => automate.Etat != EtatDuHeros.Elan && automate.Etat != EtatDuHeros.Coup, "le milieu du coup");
        }

        // Le coup en cours s'achève : le héros redevient libre, prêt pour le suivant.
        static void FinirLeCoup(ControleDuHeros controle)
        {
            var automate = controle.Automate;
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Libre, () => false, "la fin du coup");
        }

        // Donne à l'automate du héros des pas fixes jusqu'à `but`. Échoue si `perdu` dit que `but` ne viendra plus, ou si
        // `PAS_MAX` pas n'y suffisent.
        static void AvancerJusqua(ControleDuHeros controle, Func<bool> but, Func<bool> perdu, string quoi)
        {
            for (int pas = 0; !but(); pas++)
            {
                if (perdu()) throw new InvalidOperationException(quoi + " est passé : l'automate est dans l'état " + controle.Automate.Etat + " depuis " + controle.Automate.TempsDansLEtat + " s");
                if (pas >= PAS_MAX) throw new InvalidOperationException(quoi + " n'arrive pas en " + PAS_MAX + " pas : l'automate est dans l'état " + controle.Automate.Etat + " depuis " + controle.Automate.TempsDansLEtat + " s");
                controle.Avancer(PAS_DU_HEROS_S);
                // Le temps du jeu est figé : un corps à squelette ne lit que le pas que le scénario lui donne.
                if (controle.Gestes.MeneUnSquelette) controle.Gestes.Actualiser(PAS_DU_HEROS_S);
            }
        }

        // Les effets et la pose du héros lisent l'automate tel qu'il est : la dernière image avant la photo le leur dit
        // encore, sans compter sur l'ordre des mises à jour.
        static void PoserLaPose(ControleDuHeros controle, EffetsDuHeros effets)
        {
            effets.Actualiser();
            controle.Gestes.Actualiser(0);
        }

        static void VerifierLeGenre(AttaqueDuHeros attaque, GenreDArme attendu)
        {
            if (attaque.genre == null || attaque.genre.Nom != attendu.Nom)
                throw new InvalidOperationException("l'attaque porte le genre « " + (attaque.genre != null ? attaque.genre.Nom : "aucun") + " » au lieu de « " + attendu.Nom + " »");
            if (Mathf.Abs(attaque.portee - (float)attendu.Portee) > TOLERANCE_M)
                throw new InvalidOperationException("l'attaque porte à " + attaque.portee + " m au lieu de " + attendu.Portee + " m, ceux du fichier");
        }

        // La trace du coup se voit, et son rayon est entier : celui de la portée de l'attaque en cours, plafonné.
        static void VerifierLaTrace(EffetsDuHeros effets, ReglagesDuHeros r, AttaqueDuHeros attaque, string quoi)
        {
            if (!effets.TraceVisible) throw new InvalidOperationException("la trace du coup " + quoi + " ne se voit pas");
            if (effets.RenduDeLaTrace == null || !effets.RenduDeLaTrace.enabled || effets.MaillageDeLaTrace == null || effets.MaillageDeLaTrace.vertexCount == 0)
                throw new InvalidOperationException("la trace du coup " + quoi + " n'a ni rendu ni maillage");
            float entiere = EffetsDuHeros.RayonDessine(attaque.portee, r);
            if (Mathf.Abs(effets.RayonDeLaTrace - entiere) > TOLERANCE_M)
                throw new InvalidOperationException("la trace du coup " + quoi + " est dessinée sur " + effets.RayonDeLaTrace + " m au lieu de " + entiere + " m");
        }

        // Le coup que le scénario a joué a touché le mannequin : `coups` de plus que le compte d'avant.
        static void VerifierLeCoupPorte(Mannequin mannequin, int coups)
        {
            if (mannequin.CoupsRecus != coupsAvant + coups)
                throw new InvalidOperationException("le mannequin a reçu " + (mannequin.CoupsRecus - coupsAvant) + " coup(s) pendant celui-ci au lieu de " + coups);
        }

        static EquipementDuHeros EquipementDe(ControleDuHeros controle)
        {
            var equipement = controle.equipement;
            if (equipement == null) throw new InvalidOperationException("le héros de la scène n'a pas d'équipement");
            if (equipement.Butin == null) throw new InvalidOperationException("l'équipement du héros n'a pas de butin lu : " + equipement.Refus);
            return equipement;
        }

        // L'objet du fichier d'objets repris, qui doit nommer le genre `genre`.
        static Objet Arme(EquipementDuHeros equipement, string nom, string genre)
        {
            var objet = equipement.Butin.Trouver(nom);
            if (objet == null) throw new InvalidOperationException("le fichier du jeu n'a pas d'objet « " + nom + " »");
            if (objet.Genre == null || objet.Genre.Nom != genre)
                throw new InvalidOperationException("l'objet « " + nom + " » a le genre « " + (objet.Genre != null ? objet.Genre.Nom : "aucun") + " » au lieu de « " + genre + " »");
            return objet;
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
