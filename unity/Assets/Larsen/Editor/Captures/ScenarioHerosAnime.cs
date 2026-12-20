using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Le héros qui joue ses gestes sur son corps à squelette (groupe « heros-anime » : `-larsenScenario heros-anime`),
    // dix-sept photos dans l'ordre de leur nom (comparaison ordinale : « a-course » passe avant « a0-lame-en-main », et aucun
    // des deux ne compte sur l'autre). Le héros est celui de la scène, avec le corps que son composant de gestes pose
    // sous sa racine ; le scénario le mène par ses vraies commandes (`Commander`, `Recevoir`, la charge de l'ultime, le
    // stick) et ne retient rien du jeu : il pose la scène et attend des images. Chaque photo échoue si le héros ne mène pas
    // son squelette, si le lecteur ne joue pas le geste annoncé, ou si l'enveloppe des rendus du corps sort de l'image.
    //   - « a-course » : le héros court, la course tenue hors de son fondu ; caméra cadrée sur lui.
    //   - « a0-lame-en-main » : le héros au repos, relevé à sa place de départ, cadré de près de trois quarts : le corps
    //     entier et l'arme de sa main droite se voient. Elle échoue si cette main ne tient rien : la pièce que le corps lui
    //     pose (`ArmeTenue`), active et rendue, ou, pour un corps qui tient la sienne, une pointe d'arme dans la main.
    //   - « b-lame-au-coup » : face au mannequin, au milieu du coup de l'attaque, la lame qui balaie le mannequin (dès la
    //     première image du coup, elle est déjà devant le héros, vers le mannequin) ; caméra cadrée sur le héros et le
    //     mannequin.
    //   - « c-speciale » : le héros au milieu du coup de la spéciale ; caméra cadrée sur lui, de face.
    //   - « d-ultime » : l'ultime chargé à plein puis lancé, au milieu de son coup ; caméra cadrée sur le héros.
    //   - « e-dash-coupe-l-attaque » : l'attaque pressée, puis le dash pressé au milieu de l'élan : dès l'image suivante, le
    //     lecteur joue le dash, l'attaque coupée encore mêlée à lui ; la photo, une image plus tard, le montre lancé ;
    //     caméra cadrée sur le héros.
    //   - « f-garde-devant-un-coup-annonce » : un ennemi de contact à mi-annonce de son coup, sa zone au sol à moitié
    //     remplie et le héros dedans, en parade ; caméra du jeu, qui garde l'ennemi, le héros et toute la zone dans l'image.
    //   - « g-coup-recu » : le héros reçoit un coup qui ne le tue pas : il est éclairé en blanc et la couche du coup reçu
    //     pèse sur son geste ; caméra cadrée sur lui.
    //   - « h-chute » : le héros reçoit tout son reste de vie et tombe ; la chute est jouée jusqu'au bout et tenue ; caméra
    //     cadrée sur lui, l'écran de mort éteint pour que le corps tombé se voie.
    //   - « i-parmi-les-pillards » : le héros relevé de sa chute, au repos, au milieu de quatre pillards fabriqués par le
    //     catalogue des ennemis de la salle, sur leur vrai corps à squelette, à quelques mètres de lui, en attente, sans
    //     attaquer ; caméra du jeu, reculée pour tout garder dans l'image : le héros se distingue des pillards d'un coup
    //     d'œil. Elle échoue si l'un des corps sort de l'image ou si un pillard ne mène pas son squelette.
    //   - « j-essai-coup-1 », « k-essai-coup-2 », « l-essai-coup-3 », « m-essai-coup-de-dash » : le héros de la scène porte
    //     le corps d'essai (`CorpsDuHerosAuBuild.CorpsDuDossier("heros-essai")`), qui a ses trois gestes facultatifs ; face
    //     au mannequin, à la première image du coup 1, du coup 2, du coup 3 de la suite et du coup de dash, cadré de trois
    //     quarts avec le mannequin. Chacune échoue si le lecteur ne joue pas le geste de ce coup (`attaque`, `attaque-2`,
    //     `attaque-3`, `coup-de-dash`) : quatre poses qui se distinguent à l'œil. Tout autre scénario, les trois qui
    //     suivent compris, rend d'abord au héros son corps livré.
    //   - « n-dash-au-milieu » : le héros, sur son corps livré, dashe ; la photo est au milieu du dash (`dureeDuDash` / 2),
    //     cadrée de trois quarts sur le corps entier. Elle échoue si le lecteur ne joue pas `dash`, ou si l'instant de
    //     l'animation sort de la portion du calage (le bond) ; le journal dit l'instant et la portion.
    //   - « o-coup-recu-a-0-1-s » : le héros court, la course tenue, puis reçoit un coup qui ne le tue pas ; la photo est
    //     0,1 s de jeu après le coup, en pleine course, de trois quarts sur le corps entier. Elle échoue si la couche du coup
    //     reçu ne pèse pas.
    //   - « p-coup-recu-a-0-3-s » : le même héros, sans nouveau coup, `dureeDuCoupRecu` (lue dans les réglages des modèles)
    //     après le coup, de trois quarts sur le corps entier. Elle échoue si la couche du coup reçu pèse encore, ou si le
    //     lecteur ne joue pas `course` : la course a repris.
    // Le temps du jeu est arrêté dès le premier scénario : le scénario fait avancer l'automate du héros par petits pas, et
    // donne à son corps le même pas, car un corps à squelette ne lit que le pas de jeu qu'on lui donne. Chaque scénario range
    // ce que le précédent a posé (les ennemis fabriqués) et relève le héros à sa place de départ, au repos. Le mannequin ne
    // se montre que pour sa photo : ailleurs il se tait, éteint.
    static class ScenarioHerosAnime
    {
        const string GROUPE = "heros-anime";
        const int FREQUENCE = 48000;
        // Le pas que le scénario donne à l'automate et au corps du héros : assez fin pour qu'un élan de quelques centièmes
        // de seconde s'arrête là où on veut ; et le pas d'une image à soixante par seconde, pour « une image après ».
        const float PAS_S = 1f / 240f;
        const float PAS_D_UNE_IMAGE_S = 1f / 60f;
        const int PAS_MAX = 2000;
        const int IMAGES_DE_POSE = 6;
        // Le héros court au moins ce temps, et jusqu'à ce que sa course ne soit plus mêlée au repos.
        const float DUREE_DE_LA_COURSE_S = 0.4f;
        // La caméra du jeu part du milieu héros-ennemi, reculée de cette distance le long de son axe de visée, avant de se
        // cadrer sur la zone, le héros et l'ennemi.
        const float DISTANCE_DE_LA_GARDE_M = 9f;
        // Le regard de la caméra sur le héros, en degrés de son regard (trois quarts), et la marge de l'image laissée autour
        // de ce qu'elle cadre, en nombre d'approches.
        const float AZIMUT_DEG = 65f;
        // La spéciale se voit de face, plus près du regard du héros : sa lame y balaie l'image au lieu de pointer vers la caméra.
        const float AZIMUT_DE_LA_SPECIALE_DEG = 30f;
        // Les images, d'un pas de jeu chacune, entre la pression du dash et sa photo : la première rend le dash au lecteur,
        // la suivante le laisse peser presque seul.
        const int IMAGES_APRES_LE_DASH = 2;
        const float MARGE_DU_CADRAGE = 0.1f;
        const int TOURS_DE_CADRAGE = 4;
        // Le temps du morceau où l'annonce de l'ennemi commence ; l'ennemi se pose à cette part de sa portée de déclenchement.
        const int TEMPS_DU_DEBUT = 8;
        const float PART_DE_LA_PORTEE = 0.8f;
        // Le héros tient dans son geste de coup, face au mannequin, à cet écart de visée près.
        const float ECART_DE_VISEE_DEG = 5f;
        // Les points de vie que le coup reçu retire sans tuer le héros.
        const int DEGATS_QUI_NE_TUENT_PAS = 1;
        const float TOLERANCE = 0.01f;
        // Les images de plus que la fin de la chute : le geste est tenu, il ne bouge plus.
        const int PAS_DE_TENUE = 12;
        // Le héros reste au repos au moins ce temps, et jusqu'à ce que son repos ne soit plus mêlé au geste d'avant.
        const float DUREE_DU_REPOS_S = 0.4f;
        // Les pillards du groupe : leur type au catalogue des ennemis, leur nombre, et leur distance au héros, posés en carré
        // autour de lui sur les diagonales de l'écran (aucun n'est entre la caméra et le héros).
        const string TYPE_DU_PILLARD = "contact";
        const int NOMBRE_DE_PILLARDS = 4;
        const float DISTANCE_DES_PILLARDS_M = 2.2f;
        const string PREFIXE = "CAPTURE : ";
        // s : l'écart toléré entre l'instant joué du dash et sa portion ; part de la portion dont l'instant de la photo peut
        // s'écarter de son milieu (le pas du scénario s'arrête un peu après la moitié du dash).
        const double ECART_DE_LA_PORTION_S = 1e-4;
        const double ECART_DU_MILIEU_DE_LA_PORTION = 0.1;
        // s de jeu : le temps après le coup reçu où se prend la première photo du coup reçu en course.
        const float INSTANT_DU_COUP_RECU_S = 0.1f;

        // Une horloge audio arrêtée là où le scénario la pose.
        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        static readonly List<ControleDeLEnnemi> fabriques = new List<ControleDeLEnnemi>();
        // La place du héros et la rotation de la caméra du jeu avant le premier scénario, et le mannequin de la scène (il
        // s'éteint, donc la scène ne le retrouve plus).
        static Vector3? depart;
        static Quaternion? rotationDeJeu;
        static Mannequin mannequin;
        // Le corps d'essai que portent les photos des gestes facultatifs, et le corps livré qu'il remplace le temps de ces
        // photos.
        const string CORPS_D_ESSAI = "heros-essai";
        static CorpsDuHeros corpsDEssai;
        static CorpsDuHeros corpsLivre;
        // Les secondes de jeu écoulées depuis le coup reçu de la photo « o » (négatif tant qu'il n'est pas porté) : la photo
        // « p » reprend le même héros là où elle s'est arrêtée.
        static float tempsDepuisLeCoupRecu = -1f;

        // ----- les scénarios -----

        [ScenarioDeCapture(GROUPE, "a-course")]
        static IEnumerator Course(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            NoterLaScene(camera, controle);
            var droite = VersLaDroite();
            Repartir(controle, droite);
            MontrerLeMannequin(false);

            var animation = controle.Gestes.Animation;
            var stick = new Vector2(droite.x, droite.z);
            float couru = 0;
            for (int pas = 0; couru < DUREE_DE_LA_COURSE_S || animation.Geste != AnimationDuHeros.COURSE || animation.EnFondu; pas++)
            {
                if (pas >= PAS_MAX)
                    throw new InvalidOperationException("le héros ne court pas, hors de son fondu, en " + PAS_MAX + " pas : le lecteur joue « " + animation.Geste + " »");
                controle.Automate.Diriger(stick);
                Pas(controle, PAS_S);
                couru += PAS_S;
            }
            controle.Automate.Diriger(Vector2.zero);

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            Cadrer(camera, controle);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            Verifier(camera, controle, AnimationDuHeros.COURSE, "la course");
            if (animation.EnFondu) throw new InvalidOperationException("la course est encore mêlée à un geste d'avant : elle n'est pas lisible");
        }

        [ScenarioDeCapture(GROUPE, "a0-lame-en-main")]
        static IEnumerator LameEnMain(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            NoterLaScene(camera, controle);
            Repartir(controle, VersLaDroite());
            MontrerLeMannequin(false);
            AttendreLeRepos(controle);

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            Cadrer(camera, controle);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueLaMainTientUneArme(controle);
            Verifier(camera, controle, AnimationDuHeros.REPOS, "la lame en main");
        }

        [ScenarioDeCapture(GROUPE, "b-lame-au-coup")]
        static IEnumerator LameAuCoup(Camera camera)
        {
            var cible = LeMannequin();
            Ranger();
            MontrerLeMannequin(true);
            return LaLameSurLeMannequin(camera, cible, false);
        }

        // Le héros de la scène face au mannequin `cible`, l'attaque lancée vers lui, photographiée à la première image de son
        // coup (`aLaPremiereImage`, celle où le coup peut toucher) ou au milieu du coup ; caméra cadrée sur le héros et le
        // mannequin. Le temps du jeu est arrêté : l'automate et le corps avancent par petits pas. Échoue si le héros quitte son
        // coup ou ne regarde pas le mannequin, si le lecteur ne joue pas l'attaque, ou si le héros ou le mannequin sort de
        // l'image. Un autre groupe de photos s'en sert pour montrer la lame sur le mannequin au coup.
        internal static IEnumerator LaLameSurLeMannequin(Camera camera, Mannequin cible, bool aLaPremiereImage)
        {
            var controle = Retrouver<ControleDuHeros>();
            RendreLeCorpsLivre(controle);
            Time.timeScale = 0f;
            if (cible.CoupsRecus != 0) cible.Remettre();

            var vers = ScenarioCorps.PlacerFaceAuMannequin(controle, cible);
            controle.Gestes.Actualiser(0);
            GarderLaSalleEnAttente();
            var automate = controle.Automate;
            if (!controle.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z)))
                throw new InvalidOperationException("l'attaque du héros ne part pas");
            float coup = automate.AttaqueEnCours.coup;
            float instantVise = aLaPremiereImage ? 0f : coup / 2f;
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Coup && automate.TempsDansLEtat >= instantVise,
                () => automate.Etat != EtatDuHeros.Elan && automate.Etat != EtatDuHeros.Coup,
                aLaPremiereImage ? "la première image du coup de l'attaque" : "le milieu du coup de l'attaque", PAS_S);
            if (aLaPremiereImage && !(automate.TempsDansLEtat <= PAS_S + TOLERANCE * PAS_S))
                throw new InvalidOperationException("le héros est dans son coup depuis " + automate.TempsDansLEtat + " s : ce n'est plus la première image du coup");

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            var enveloppe = ScenarioCorps.Enveloppe(ScenarioCorps.CorpsDuSquelette(controle.Gestes));
            var duMannequin = EnveloppeDuMannequin(cible);
            enveloppe.Encapsulate(duMannequin);
            ScenarioCorps.CadrerLeCorps(camera, controle.transform, enveloppe);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (automate.Etat != EtatDuHeros.Coup) throw new InvalidOperationException("le héros a quitté son coup avant la photo : " + automate.Etat);
            if (Vector3.Angle(controle.transform.forward, vers) > ECART_DE_VISEE_DEG)
                throw new InvalidOperationException("le héros ne regarde pas le mannequin : il s'en écarte de " + Vector3.Angle(controle.transform.forward, vers).ToString("0.0") + "°");
            Verifier(camera, controle, AnimationDuHeros.ATTAQUE, "le coup de l'attaque");
            ScenarioCorps.VerifierQueLeCorpsSeVoit(camera, "le mannequin", EnveloppeDuMannequin(cible));
        }

        [ScenarioDeCapture(GROUPE, "c-speciale")]
        static IEnumerator Speciale(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var droite = VersLaDroite();
            Repartir(controle, droite);
            MontrerLeMannequin(false);

            var r = controle.reglages;
            var automate = controle.Automate;
            if (!controle.Commander(ActionDuHeros.Speciale, new Vector2(droite.x, droite.z)))
                throw new InvalidOperationException("la spéciale du héros ne part pas");
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.CoupDeLaSpeciale && automate.TempsDansLEtat >= r.dureeDuCoupDeLaSpeciale / 2f,
                () => automate.Etat != EtatDuHeros.ElanDeLaSpeciale && automate.Etat != EtatDuHeros.CoupDeLaSpeciale, "le milieu du coup de la spéciale", PAS_S);

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            Cadrer(camera, controle, AZIMUT_DE_LA_SPECIALE_DEG);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            if (automate.Etat != EtatDuHeros.CoupDeLaSpeciale) throw new InvalidOperationException("le héros a quitté le coup de sa spéciale avant la photo : " + automate.Etat);
            Verifier(camera, controle, AnimationDuHeros.SPECIALE, "le coup de la spéciale");
        }

        [ScenarioDeCapture(GROUPE, "d-ultime")]
        static IEnumerator Ultime(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var droite = VersLaDroite();
            Repartir(controle, droite);
            MontrerLeMannequin(false);

            var r = controle.reglages;
            var automate = controle.Automate;
            for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) automate.Charger();
            if (!automate.UltimePret) throw new InvalidOperationException("l'ultime n'est pas prêt, sa jauge pleine");
            if (!controle.Commander(ActionDuHeros.Ultime, new Vector2(droite.x, droite.z)))
                throw new InvalidOperationException("l'ultime du héros ne part pas, sa jauge pleine");
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.CoupDeLUltime && automate.TempsDansLEtat >= r.dureeDuCoupDeLUltime / 2f,
                () => automate.Etat != EtatDuHeros.ElanDeLUltime && automate.Etat != EtatDuHeros.CoupDeLUltime, "le milieu du coup de l'ultime", PAS_S);

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            Cadrer(camera, controle);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            if (automate.Etat != EtatDuHeros.CoupDeLUltime) throw new InvalidOperationException("le héros a quitté le coup de son ultime avant la photo : " + automate.Etat);
            Verifier(camera, controle, AnimationDuHeros.ULTIME, "le coup de l'ultime");
        }

        [ScenarioDeCapture(GROUPE, "e-dash-coupe-l-attaque")]
        static IEnumerator DashCoupeLAttaque(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var droite = VersLaDroite();
            Repartir(controle, droite);
            MontrerLeMannequin(false);

            var automate = controle.Automate;
            if (!controle.Commander(ActionDuHeros.Attaque, new Vector2(droite.x, droite.z)))
                throw new InvalidOperationException("l'attaque du héros ne part pas");
            float elan = automate.AttaqueEnCours.elan;
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Elan && automate.TempsDansLEtat >= elan / 2f,
                () => automate.Etat != EtatDuHeros.Elan, "le milieu de l'élan de l'attaque", PAS_S);
            if (!controle.Commander(ActionDuHeros.Dash)) throw new InvalidOperationException("le dash du héros ne part pas au milieu de l'élan");
            // Dès l'image qui suit la pression, le lecteur joue le dash et l'attaque coupée s'y mêle encore.
            var animation = controle.Gestes.Animation;
            Pas(controle, PAS_D_UNE_IMAGE_S);
            if (automate.Etat != EtatDuHeros.Dash) throw new InvalidOperationException("le héros n'est pas dans son dash une image après sa pression : " + automate.Etat);
            if (animation.Geste != AnimationDuHeros.DASH)
                throw new InvalidOperationException("le lecteur joue « " + animation.Geste + " » une image après la pression du dash, pas « " + AnimationDuHeros.DASH + " »");
            if (!animation.Places.Any(p => p.geste == AnimationDuHeros.ATTAQUE && p.poids > 0))
                throw new InvalidOperationException("l'attaque coupée ne se mêle plus au dash : le scénario ne montre pas une coupe");
            // La photo se prend une image plus tard : le dash pèse alors presque tout le mélange, sa pose se lit.
            for (int i = 1; i < IMAGES_APRES_LE_DASH; i++) Pas(controle, PAS_D_UNE_IMAGE_S);

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            Cadrer(camera, controle);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            if (automate.Etat != EtatDuHeros.Dash) throw new InvalidOperationException("le héros a quitté son dash avant la photo : " + automate.Etat);
            Verifier(camera, controle, AnimationDuHeros.DASH, "le dash qui coupe l'attaque");
        }

        [ScenarioDeCapture(GROUPE, "f-garde-devant-un-coup-annonce")]
        static IEnumerator GardeDevantUnCoupAnnonce(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            if (rotationDeJeu == null) throw new InvalidOperationException("« a-course » n'a pas noté la caméra du jeu : les scénarios se jouent dans l'ordre de leur nom");
            var vers = VersLaDroite();
            Repartir(controle, vers);
            MontrerLeMannequin(false);
            camera.transform.rotation = rotationDeJeu.Value;

            // Le morceau repart sur une horloge audio figée, avec les préférences de départ ; la musique se tait pour que
            // l'horloge ne se recale pas sur une source qui avancerait.
            var source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            double duree = 60.0 / horloge.reglages.tempo;

            var ennemi = ScenarioEnnemi.PoserUnContact(controle, horloge, vers, PART_DE_LA_PORTEE);
            fabriques.Add(ennemi);
            var zone = ennemi.Zone;
            if (zone == null || zone.ennemi != ennemi) throw new InvalidOperationException("l'ennemi fabriqué n'a pas sa zone du danger");
            Physics.SyncTransforms();
            source.TempsDsp = horloge.Depart + (TEMPS_DU_DEBUT - 0.5) * duree;
            yield return null;
            if (ennemi.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("l'ennemi n'annonce pas son coup : " + ennemi.Automate.Etat);

            // Le héros pare, planté, à mi-chemin de sa parade ; l'annonce de l'ennemi est à moitié.
            var automate = controle.Automate;
            automate.Diriger(new Vector2(vers.x, vers.z));
            if (!controle.Commander(ActionDuHeros.Parade)) throw new InvalidOperationException("la parade du héros ne part pas");
            automate.Diriger(Vector2.zero);
            float parade = controle.reglages.dureeDeLaParade;
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Parade && automate.TempsDansLEtat >= parade / 2f,
                () => automate.Etat != EtatDuHeros.Parade, "le milieu de la parade", PAS_S);
            source.TempsDsp = horloge.Depart + (TEMPS_DU_DEBUT + ennemi.reglages.tempsDAnnonce / 2.0) * duree;
            camera.transform.position = (controle.transform.position + ennemi.transform.position) / 2f - camera.transform.forward * DISTANCE_DE_LA_GARDE_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            // La zone est posée : la caméra du jeu recule ou avance le long de son axe jusqu'à ce que la zone, le héros et
            // l'ennemi tiennent dans l'image.
            if (zone.RenduDuContour == null) throw new InvalidOperationException("la zone du danger n'a pas de contour");
            var duDanger = zone.RenduDuContour.bounds;
            var enveloppe = duDanger;
            enveloppe.Encapsulate(ScenarioCorps.Enveloppe(ScenarioCorps.CorpsDuSquelette(controle.Gestes)));
            foreach (var rendu in ennemi.GetComponentsInChildren<Renderer>())
                if (rendu.enabled) enveloppe.Encapsulate(rendu.bounds);
            CadrerSansTourner(camera, enveloppe);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (ennemi.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("l'ennemi a quitté son annonce : " + ennemi.Automate.Etat);
            if (ennemi.CoupsResolus != 0) throw new InvalidOperationException("le coup de l'ennemi a frappé pendant la pose");
            if (!zone.Visible) throw new InvalidOperationException("la zone du danger ne se voit pas à mi-annonce");
            float moitie = ennemi.reglages.rayonDeLaZone / 2f;
            if (Mathf.Abs(zone.RayonDuRemplissage - moitie) > TOLERANCE)
                throw new InvalidOperationException("la zone n'est pas à moitié remplie : " + zone.RayonDuRemplissage + " m au lieu de " + moitie);
            var ou = controle.transform.position;
            if (!ennemi.Automate.Attaque.Touche(new Vector2(ou.x, ou.z), controle.Corps.radius))
                throw new InvalidOperationException("le héros n'est pas dans la zone du danger");
            if (automate.Etat != EtatDuHeros.Parade) throw new InvalidOperationException("le héros a quitté sa parade avant la photo : " + automate.Etat);
            Verifier(camera, controle, AnimationDuHeros.PARADE, "la parade");
            ScenarioCorps.VerifierQueLeCorpsSeVoit(camera, "la zone du danger", zone.RenduDuContour.bounds);
        }

        [ScenarioDeCapture(GROUPE, "g-coup-recu")]
        static IEnumerator CoupRecu(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var droite = VersLaDroite();
            Repartir(controle, droite);
            MontrerLeMannequin(false);

            var animation = controle.Gestes.Animation;
            controle.Recevoir(DEGATS_QUI_NE_TUENT_PAS);
            if (controle.Tombe) throw new InvalidOperationException("le coup reçu a tué le héros : il n'en reste pas de quoi le montrer");
            if (!controle.Eclaire) throw new InvalidOperationException("le héros n'est pas éclairé en blanc après son coup reçu");
            // L'arrêt sur image du coup reçu retient le temps du corps : il est levé, et le corps seul avance, sans que
            // l'automate fasse passer l'éclair.
            controle.Arret.Lever();
            for (int pas = 0; !(animation.PoidsDuCoupRecu >= 1f); pas++)
            {
                if (pas >= PAS_MAX) throw new InvalidOperationException("la couche du coup reçu ne pèse pas en " + PAS_MAX + " pas : " + animation.PoidsDuCoupRecu);
                controle.Gestes.Actualiser(PAS_S);
            }

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            Cadrer(camera, controle);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (!controle.Eclaire) throw new InvalidOperationException("l'éclair blanc du héros s'est éteint avant la photo");
            if (!(animation.PoidsDuCoupRecu > 0)) throw new InvalidOperationException("le coup reçu ne pèse pas sur le geste du héros");
            Verifier(camera, controle, AnimationDuHeros.REPOS, "le coup reçu");
        }

        [ScenarioDeCapture(GROUPE, "h-chute")]
        static IEnumerator Chute(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var droite = VersLaDroite();
            Repartir(controle, droite);
            MontrerLeMannequin(false);

            var gestes = controle.Gestes;
            var animation = gestes.Animation;
            if (!gestes.corps.Durees().TryGetValue(AnimationDuHeros.CHUTE, out float duree))
                throw new InvalidOperationException("le corps du héros n'a pas d'animation de chute");
            controle.Recevoir(controle.PointsDeVie);
            if (!controle.Tombe) throw new InvalidOperationException("le héros n'est pas tombé");

            // Le corps joue la chute jusqu'à sa dernière pose, puis la tient encore quelques pas.
            AvancerJusqua(controle, () => animation.Geste == AnimationDuHeros.CHUTE && animation.Instant >= duree - TOLERANCE,
                () => false, "la fin de la chute", PAS_S);
            for (int i = 0; i < PAS_DE_TENUE; i++) Pas(controle, PAS_S);

            // L'écran de mort s'ouvre à l'image qui suit la chute, par-dessus le jeu : il se tait pour que le corps tombé se
            // voie sur la photo.
            var ecran = Retrouver<EcranDeMort>();
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            if (!ecran.Ouvert) throw new InvalidOperationException("l'écran de mort ne s'ouvre pas à la chute du héros");
            if (ecran.Toile != null) ecran.Toile.gameObject.SetActive(false);
            Cadrer(camera, controle);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (!controle.Tombe) throw new InvalidOperationException("le héros s'est relevé avant la photo");
            if (animation.Instant < duree - TOLERANCE)
                throw new InvalidOperationException("la chute n'est pas tenue : son instant est " + animation.Instant + " s sur " + duree + " s");
            Verifier(camera, controle, AnimationDuHeros.CHUTE, "la chute");
        }

        [ScenarioDeCapture(GROUPE, "i-parmi-les-pillards")]
        static IEnumerator ParmiLesPillards(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            NoterLaScene(camera, controle);
            var droite = VersLaDroite();
            // Le héros tombé par le scénario d'avant est relevé : sa vie pleine, au repos, son corps à squelette avec lui.
            Repartir(controle, droite);
            MontrerLeMannequin(false);
            AttendreLeRepos(controle);
            if (controle.Tombe) throw new InvalidOperationException("le héros est encore tombé : il ne se tient pas parmi les pillards");

            var salle = Retrouver<ControleDeLaSalle>();
            if (salle.catalogue == null) throw new InvalidOperationException("la salle de la scène n'a pas de catalogue des ennemis");
            var avant = Vector3.ProjectOnPlane(rotationDeJeu.Value * Vector3.forward, Vector3.up).normalized;
            var centre = controle.transform.position;
            centre.y = 0;
            // Les pillards se posent sans morceau (aucun coup ne s'annonce) et leur contrôle est éteint : ils restent en
            // attente à leur place, au repos, tournés vers le héros, et ne se réveillent pas à son approche.
            var pillards = new List<ControleDeLEnnemi>();
            var gestesDesPillards = new List<GestesDeLEnnemi>();
            for (int i = 0; i < NOMBRE_DE_PILLARDS; i++)
            {
                float angle = (45f + 360f / NOMBRE_DE_PILLARDS * i) * Mathf.Deg2Rad;
                var autour = (droite * Mathf.Cos(angle) + avant * Mathf.Sin(angle)) * DISTANCE_DES_PILLARDS_M;
                var pillard = salle.catalogue.Fabriquer(TYPE_DU_PILLARD, centre + autour, controle, null, -autour);
                fabriques.Add(pillard);
                pillard.enabled = false;
                var gestes = pillard.GetComponent<GestesDeLEnnemi>();
                if (gestes == null) throw new InvalidOperationException("le pillard " + (i + 1) + " n'a pas ses gestes");
                if (!gestes.MeneUnSquelette) throw new InvalidOperationException("le pillard " + (i + 1) + " ne mène pas son squelette : la photo ne montrerait que son habit");
                pillards.Add(pillard);
                gestesDesPillards.Add(gestes);
            }
            Physics.SyncTransforms();
            camera.transform.rotation = rotationDeJeu.Value;

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            // Chaque pillard a posé son corps à squelette ; la caméra du jeu recule le long de son axe jusqu'à ce que le
            // héros et les pillards tiennent dans l'image.
            var enveloppe = ScenarioCorps.Enveloppe(ScenarioCorps.CorpsDuSquelette(controle.Gestes));
            for (int i = 0; i < pillards.Count; i++)
            {
                if (gestesDesPillards[i].CorpsPose == null || gestesDesPillards[i].Animation == null)
                    throw new InvalidOperationException("le pillard " + (i + 1) + " n'a pas posé son corps à squelette");
                enveloppe.Encapsulate(ScenarioCorps.EnveloppeDeLEnnemi(gestesDesPillards[i]));
            }
            CadrerSansTourner(camera, enveloppe);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            for (int i = 0; i < pillards.Count; i++)
            {
                if (pillards[i].Automate.Etat != EtatDeLEnnemi.Attente)
                    throw new InvalidOperationException("le pillard " + (i + 1) + " n'est pas en attente : " + pillards[i].Automate.Etat);
                if (pillards[i].CoupsResolus != 0) throw new InvalidOperationException("le pillard " + (i + 1) + " a frappé pendant la pose");
                ScenarioCorps.VerifierQueLeCorpsSeVoit(camera, "le pillard " + (i + 1), ScenarioCorps.EnveloppeDeLEnnemi(gestesDesPillards[i]));
            }
            if (controle.Tombe) throw new InvalidOperationException("le héros est tombé avant la photo");
            Verifier(camera, controle, AnimationDuHeros.REPOS, "le héros parmi les pillards");
        }

        [ScenarioDeCapture(GROUPE, "j-essai-coup-1")]
        static IEnumerator EssaiCoup1(Camera camera) => LeCoupDuCorpsDEssai(camera, 0, false, "le coup 1");

        [ScenarioDeCapture(GROUPE, "k-essai-coup-2")]
        static IEnumerator EssaiCoup2(Camera camera) => LeCoupDuCorpsDEssai(camera, 1, false, "le coup 2");

        [ScenarioDeCapture(GROUPE, "l-essai-coup-3")]
        static IEnumerator EssaiCoup3(Camera camera) => LeCoupDuCorpsDEssai(camera, 2, false, "le coup 3");

        [ScenarioDeCapture(GROUPE, "m-essai-coup-de-dash")]
        static IEnumerator EssaiCoupDeDash(Camera camera) => LeCoupDuCorpsDEssai(camera, 0, true, "le coup de dash");

        // Le héros, sur son corps livré, relevé et au repos, dashe : la photo se prend au milieu du dash. Le lecteur joue
        // `dash`, à un instant de son animation qui tient dans la portion du calage (le bond), à mi-chemin d'elle ; le
        // journal dit l'instant et la portion.
        [ScenarioDeCapture(GROUPE, "n-dash-au-milieu")]
        static IEnumerator DashAuMilieu(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var droite = VersLaDroite();
            Repartir(controle, droite);
            MontrerLeMannequin(false);
            AttendreLeRepos(controle);

            var automate = controle.Automate;
            float duree = controle.reglages.dureeDuDash;
            if (!controle.Commander(ActionDuHeros.Dash)) throw new InvalidOperationException("le dash du héros ne part pas");
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Dash && automate.TempsDansLEtat >= duree / 2f,
                () => automate.Etat != EtatDuHeros.Dash, "le milieu du dash", PAS_S);

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            Cadrer(camera, controle);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (automate.Etat != EtatDuHeros.Dash) throw new InvalidOperationException("le héros a quitté son dash avant la photo : " + automate.Etat);
            Verifier(camera, controle, AnimationDuHeros.DASH, "le dash");
            var corps = controle.Gestes.corps;
            if (!corps.Durees().TryGetValue(AnimationDuHeros.DASH, out float clip))
                throw new InvalidOperationException("le corps du héros n'a pas d'animation de dash");
            var (debut, fin) = CalageDesGestes.PortionDe(corps.Calage, AnimationDuHeros.DASH, clip);
            double instant = controle.Gestes.Animation.Instant;
            Debug.Log(PREFIXE + "le dash est photographié à " + instant.ToString("0.###", CultureInfo.InvariantCulture) + " s de son animation de "
                + clip.ToString("0.###", CultureInfo.InvariantCulture) + " s, dans la portion de " + debut.ToString("0.###", CultureInfo.InvariantCulture)
                + " à " + fin.ToString("0.###", CultureInfo.InvariantCulture) + " s, " + automate.TempsDansLEtat.ToString("0.###", CultureInfo.InvariantCulture)
                + " s après son départ, pour un dash de " + duree.ToString("0.###", CultureInfo.InvariantCulture) + " s");
            if (!(fin > debut)) throw new InvalidOperationException("la portion du dash est vide : de " + debut + " s à " + fin + " s");
            if (instant < debut - ECART_DE_LA_PORTION_S || instant > fin + ECART_DE_LA_PORTION_S)
                throw new InvalidOperationException("le dash joue l'instant " + instant + " s de son animation, hors de sa portion de " + debut + " s à " + fin + " s");
            double milieu = (debut + fin) / 2.0;
            if (Math.Abs(instant - milieu) > (fin - debut) * ECART_DU_MILIEU_DE_LA_PORTION)
                throw new InvalidOperationException("le dash n'est pas au milieu de sa portion : " + instant + " s pour un milieu à " + milieu + " s");
        }

        // Le héros court, la course tenue, puis reçoit un coup qui ne le tue pas : la photo se prend 0,1 s de jeu après le
        // coup, en pleine course. La couche du coup reçu pèse sur le geste ; le héros garde sa course.
        [ScenarioDeCapture(GROUPE, "o-coup-recu-a-0-1-s")]
        static IEnumerator CoupRecuADixiemeDeSeconde(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var droite = VersLaDroite();
            Repartir(controle, droite);
            MontrerLeMannequin(false);

            var animation = controle.Gestes.Animation;
            var stick = new Vector2(droite.x, droite.z);
            float couru = 0;
            for (int pas = 0; couru < DUREE_DE_LA_COURSE_S || animation.Geste != AnimationDuHeros.COURSE || animation.EnFondu; pas++)
            {
                if (pas >= PAS_MAX)
                    throw new InvalidOperationException("le héros ne court pas, hors de son fondu, en " + PAS_MAX + " pas : le lecteur joue « " + animation.Geste + " »");
                PasDeCourse(controle, stick, PAS_S);
                couru += PAS_S;
            }

            // L'arrêt sur image du coup reçu retient le temps de l'automate : il est levé, pour que le héros continue de courir
            // et que le coup reçu se lise sur son temps.
            int coupsAvant = controle.CoupsRecus;
            controle.Recevoir(DEGATS_QUI_NE_TUENT_PAS);
            if (controle.Tombe) throw new InvalidOperationException("le coup reçu a tué le héros : il n'en reste pas de quoi le montrer");
            if (controle.CoupsRecus != coupsAvant + 1) throw new InvalidOperationException("le héros n'a pas reçu son coup");
            controle.Arret.Lever();
            int pasDuCoup = Mathf.RoundToInt(INSTANT_DU_COUP_RECU_S / PAS_S);
            for (int pas = 0; pas < pasDuCoup; pas++)
                PasDeCourse(controle, stick, PAS_S);
            tempsDepuisLeCoupRecu = pasDuCoup * PAS_S;

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            Cadrer(camera, controle);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            Debug.Log(PREFIXE + "le coup reçu pèse " + animation.PoidsDuCoupRecu.ToString("0.###", CultureInfo.InvariantCulture) + " à "
                + tempsDepuisLeCoupRecu.ToString("0.###", CultureInfo.InvariantCulture) + " s du coup, à l'instant "
                + animation.InstantDuCoupRecu.ToString("0.###", CultureInfo.InvariantCulture) + " s de son animation");
            if (!(animation.PoidsDuCoupRecu > 0)) throw new InvalidOperationException("le coup reçu ne pèse pas sur le geste du héros, " + tempsDepuisLeCoupRecu + " s après le coup");
            Verifier(camera, controle, AnimationDuHeros.COURSE, "la course sous le coup reçu");
        }

        // Le même héros, sans nouveau coup, `dureeDuCoupRecu` secondes de jeu après le coup : la couche du coup reçu est
        // retombée à 0 et le héros court toujours, sa course reprise. Une image de plus si l'arrondi des pas laisse un reste.
        [ScenarioDeCapture(GROUPE, "p-coup-recu-a-0-3-s")]
        static IEnumerator CoupRecuADureeDuCoup(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            if (controle.CoupsRecus != 1 || tempsDepuisLeCoupRecu < 0)
                throw new InvalidOperationException("« o-coup-recu-a-0-1-s » n'a pas porté le coup du héros : les scénarios se jouent dans l'ordre de leur nom");
            var modeles = controle.Gestes.modeles;
            if (modeles == null) throw new InvalidOperationException("le héros n'a pas les réglages des modèles");
            float duree = modeles.dureeDuCoupRecu;
            var droite = VersLaDroite();
            var stick = new Vector2(droite.x, droite.z);
            var animation = controle.Gestes.Animation;

            while (tempsDepuisLeCoupRecu < duree - PAS_S / 2f)
            {
                PasDeCourse(controle, stick, PAS_S);
                tempsDepuisLeCoupRecu += PAS_S;
            }
            int imagesEnPlus = 0;
            if (animation.PoidsDuCoupRecu > 0)
            {
                PasDeCourse(controle, stick, PAS_D_UNE_IMAGE_S);
                tempsDepuisLeCoupRecu += PAS_D_UNE_IMAGE_S;
                imagesEnPlus++;
            }

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            Cadrer(camera, controle);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            Debug.Log(PREFIXE + "le coup reçu pèse " + animation.PoidsDuCoupRecu.ToString("0.###", CultureInfo.InvariantCulture) + " à "
                + tempsDepuisLeCoupRecu.ToString("0.###", CultureInfo.InvariantCulture) + " s du coup (" + duree.ToString("0.###", CultureInfo.InvariantCulture)
                + " s de coup reçu, " + imagesEnPlus + " image de plus) ; le lecteur joue « " + animation.Geste + " »");
            if (controle.CoupsRecus != 1) throw new InvalidOperationException("le héros a reçu un autre coup : " + controle.CoupsRecus);
            if (animation.PoidsDuCoupRecu != 0) throw new InvalidOperationException("le coup reçu pèse encore " + animation.PoidsDuCoupRecu + ", " + tempsDepuisLeCoupRecu + " s après le coup de " + duree + " s");
            if (animation.Geste != AnimationDuHeros.COURSE) throw new InvalidOperationException("la course n'a pas repris : le lecteur joue « " + animation.Geste + " »");
            Verifier(camera, controle, AnimationDuHeros.COURSE, "la course reprise après le coup reçu");
        }

        // Un pas de `dt` secondes, le stick poussé vers `stick` : le héros court.
        static void PasDeCourse(ControleDuHeros controle, Vector2 stick, float dt)
        {
            controle.Automate.Diriger(stick);
            Pas(controle, dt);
        }

        // Le héros, portant le corps d'essai, face au mannequin, à la première image du coup de rang `rang` de la suite
        // (chaque coup pressé dans la récupération du précédent) ou du coup de dash (`duDash` : l'attaque pressée un pas
        // après le dash) ; caméra de trois quarts sur le héros et le mannequin. Échoue si le héros n'arrive pas à ce coup, s'il
        // n'est plus à sa première image, s'il ne regarde pas le mannequin, ou si le lecteur ne joue pas le geste du coup.
        static IEnumerator LeCoupDuCorpsDEssai(Camera camera, int rang, bool duDash, string quoi)
        {
            var controle = Retrouver<ControleDuHeros>();
            var cible = LeMannequin();
            Ranger();
            MontrerLeMannequin(true);
            if (cible.CoupsRecus != 0) cible.Remettre();
            PorterLeCorpsDEssai(controle);

            var vers = ScenarioCorps.PlacerFaceAuMannequin(controle, cible);
            var stick = new Vector2(vers.x, vers.z);
            controle.Gestes.Actualiser(0);
            if (controle.Gestes.corps != corpsDEssai || controle.Gestes.Animation == null)
                throw new InvalidOperationException("le héros ne porte pas le corps d'essai : la photo ne montrerait pas ses gestes");
            GarderLaSalleEnAttente();
            var automate = controle.Automate;
            if (duDash)
            {
                if (!controle.Commander(ActionDuHeros.Dash, stick)) throw new InvalidOperationException("le dash du héros ne part pas");
                Pas(controle, PAS_S);
                if (!controle.Commander(ActionDuHeros.Attaque, stick)) throw new InvalidOperationException("le coup de dash ne part pas pendant le dash");
            }
            else
            {
                if (!controle.Commander(ActionDuHeros.Attaque, stick)) throw new InvalidOperationException("l'attaque du héros ne part pas");
                for (int r = 1; r <= rang; r++)
                {
                    AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Recuperation, () => automate.Etat == EtatDuHeros.Libre,
                        "la récupération du coup " + r, PAS_S);
                    if (!controle.Commander(ActionDuHeros.Attaque, stick)) throw new InvalidOperationException("le coup " + (r + 1) + " ne part pas dans la récupération du coup " + r);
                }
            }
            Func<bool> auCoup = () => automate.AttaqueEnCours.duDash == duDash && (duDash || automate.AttaqueEnCours.rang == rang);
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Coup && auCoup(),
                () => !auCoup() || (automate.Etat != EtatDuHeros.Elan && automate.Etat != EtatDuHeros.Coup), "la première image de " + quoi, PAS_S);
            if (!(automate.TempsDansLEtat <= PAS_S + TOLERANCE * PAS_S))
                throw new InvalidOperationException("le héros est dans " + quoi + " depuis " + automate.TempsDansLEtat + " s : ce n'est plus la première image du coup");

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            var enveloppe = ScenarioCorps.Enveloppe(ScenarioCorps.CorpsDuSquelette(controle.Gestes));
            enveloppe.Encapsulate(EnveloppeDuMannequin(cible));
            ScenarioCorps.CadrerLeCorps(camera, controle.transform, enveloppe, AZIMUT_DEG);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (automate.Etat != EtatDuHeros.Coup || !auCoup()) throw new InvalidOperationException("le héros a quitté " + quoi + " avant la photo : " + automate.Etat);
            if (Vector3.Angle(controle.transform.forward, vers) > ECART_DE_VISEE_DEG)
                throw new InvalidOperationException("le héros ne regarde pas le mannequin : il s'en écarte de " + Vector3.Angle(controle.transform.forward, vers).ToString("0.0") + "°");
            string geste = CalageDesGestes.GesteDuCoup(rang, duDash, CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS);
            Verifier(camera, controle, geste, quoi + " du corps d'essai");
            ScenarioCorps.VerifierQueLeCorpsSeVoit(camera, "le mannequin", EnveloppeDuMannequin(cible));
        }

        // Le héros porte le corps d'essai, composé de son dossier une fois, sans faute ; son corps livré est gardé.
        static void PorterLeCorpsDEssai(ControleDuHeros controle)
        {
            var gestes = controle.Gestes;
            if (gestes == null) throw new InvalidOperationException("le héros n'a pas ses gestes");
            if (corpsDEssai == null)
            {
                var ecartes = new List<string>();
                corpsDEssai = CorpsDuHerosAuBuild.CorpsDuDossier(CORPS_D_ESSAI, ecartes);
                var fautes = ecartes.Concat(corpsDEssai.Fautes()).ToList();
                if (fautes.Count > 0) throw new InvalidOperationException("le corps d'essai ne joue pas ses gestes :\n" + string.Join("\n", fautes));
            }
            if (gestes.corps != corpsDEssai) corpsLivre = gestes.corps;
            gestes.corps = corpsDEssai;
        }

        // Le héros reprend son corps livré s'il porte le corps d'essai.
        static void RendreLeCorpsLivre(ControleDuHeros controle)
        {
            var gestes = controle.Gestes;
            if (gestes != null && corpsDEssai != null && gestes.corps == corpsDEssai) gestes.corps = corpsLivre;
        }

        // ----- la scène -----

        // Une fois, au premier scénario : la place du héros, la caméra du jeu, le mannequin ; et le temps du jeu s'arrête.
        static void NoterLaScene(Camera camera, ControleDuHeros controle)
        {
            if (depart != null) return;
            depart = controle.transform.position;
            rotationDeJeu = camera.transform.rotation;
            mannequin = Retrouver<Mannequin>();
        }

        static Mannequin LeMannequin()
        {
            if (mannequin == null) throw new InvalidOperationException("« a-course » n'a pas noté le mannequin : les scénarios se jouent dans l'ordre de leur nom");
            return mannequin;
        }

        // Le sens de la droite de l'écran, dans le plan du sol, pour la caméra du jeu.
        static Vector3 VersLaDroite()
        {
            if (rotationDeJeu == null) throw new InvalidOperationException("« a-course » n'a pas noté la caméra du jeu : les scénarios se jouent dans l'ordre de leur nom");
            var droite = Vector3.ProjectOnPlane(rotationDeJeu.Value * Vector3.right, Vector3.up);
            if (droite.sqrMagnitude < 1e-6f) throw new InvalidOperationException("la caméra du jeu regarde à la verticale : sa droite n'est pas dans le plan du sol");
            return droite.normalized;
        }

        // Range ce que le scénario précédent a posé (les ennemis et leurs zones) et arrête le temps du jeu.
        static void Ranger()
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            foreach (var ennemi in fabriques)
                if (ennemi != null) Object.Destroy(ennemi.gameObject);
            fabriques.Clear();
            Time.timeScale = 0f;
        }

        // Le héros relevé à sa place de départ, tourné vers `cap`, au repos : il repart d'un état connu, son corps à
        // squelette avec lui.
        static void Repartir(ControleDuHeros controle, Vector3 cap)
        {
            if (depart == null) throw new InvalidOperationException("« a-course » n'a pas noté la place du héros : les scénarios se jouent dans l'ordre de leur nom");
            Ranger();
            RendreLeCorpsLivre(controle);
            controle.Relever(depart.Value, Quaternion.LookRotation(cap, Vector3.up));
            Physics.SyncTransforms();
            var gestes = controle.Gestes;
            if (gestes == null) throw new InvalidOperationException("le héros n'a pas ses gestes");
            if (!gestes.MeneUnSquelette) throw new InvalidOperationException("le héros ne mène pas son squelette : la photo ne montrerait que son habit");
            gestes.Actualiser(0);
            if (gestes.Animation == null) throw new InvalidOperationException("le héros mène son squelette, mais n'a pas d'animation");
            // Les bornes des rendus du corps suivent sa pose dès maintenant : les images d'attente les mettent à jour.
            ScenarioCorps.CorpsDuSquelette(gestes);
            GarderLaSalleEnAttente();
        }

        // Le mannequin se tient là où les autres scénarios posent le héros et l'ennemi : il ne se montre que pour sa photo, et
        // le texte de ses coups ne se montre jamais.
        static void MontrerLeMannequin(bool montre)
        {
            var cible = LeMannequin();
            cible.gameObject.SetActive(montre);
            if (cible.Toile != null) cible.Toile.gameObject.SetActive(false);
        }

        // Le cercle de départ de la salle lancerait le combat sous la photo si le héros s'y tenait : il se retire alors.
        static void GarderLaSalleEnAttente()
        {
            var salle = Object.FindFirstObjectByType<ControleDeLaSalle>();
            if (salle == null) return;
            if (salle.HerosDansLeCercle()) salle.RetirerLeCercle();
        }

        static Bounds EnveloppeDuMannequin(Mannequin cible)
        {
            var rendus = cible.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            if (rendus.Length == 0) throw new InvalidOperationException("le mannequin n'a aucun rendu allumé : rien à photographier");
            var boite = rendus[0].bounds;
            foreach (var rendu in rendus.Skip(1)) boite.Encapsulate(rendu.bounds);
            return boite;
        }

        // ----- le héros -----

        // Un pas de `dt` secondes : l'automate avance, et le corps à squelette lit le même pas, le temps du jeu étant figé.
        static void Pas(ControleDuHeros controle, float dt)
        {
            controle.Avancer(dt);
            controle.Gestes.Actualiser(dt);
            GarderLaSalleEnAttente();
        }

        // Le héros relevé reste au repos, sans stick : des pas donnent à l'automate et au corps au moins `DUREE_DU_REPOS_S`, et
        // jusqu'à ce que le lecteur joue le repos hors de son fondu. Échoue si le repos n'arrive pas en `PAS_MAX` pas.
        static void AttendreLeRepos(ControleDuHeros controle)
        {
            var animation = controle.Gestes.Animation;
            float ecoule = 0;
            for (int pas = 0; ecoule < DUREE_DU_REPOS_S || animation.Geste != AnimationDuHeros.REPOS || animation.EnFondu; pas++)
            {
                if (pas >= PAS_MAX)
                    throw new InvalidOperationException("le héros n'est pas au repos, hors de son fondu, en " + PAS_MAX + " pas : le lecteur joue « " + animation.Geste + " »");
                controle.Automate.Diriger(Vector2.zero);
                Pas(controle, PAS_S);
                ecoule += PAS_S;
            }
        }

        // La main droite du corps posé tient une arme : la pièce que le corps lui donne (`ArmeTenue`), active et rendue, ou,
        // pour un corps qui tient la sienne, une pointe d'arme dans cette main. Échoue sinon, en disant ce qui manque.
        static void VerifierQueLaMainTientUneArme(ControleDuHeros controle)
        {
            var gestes = controle.Gestes;
            if (gestes == null) throw new InvalidOperationException("le héros n'a pas ses gestes");
            if (!gestes.MeneUnSquelette) throw new InvalidOperationException("le héros ne mène pas son squelette : aucune lame ne se tient dans sa main");
            var corpsPose = gestes.CorpsPose;
            if (corpsPose == null) throw new InvalidOperationException("le héros mène son squelette, mais n'a pas posé son corps : aucune lame ne se tient dans sa main");
            var main = ArmeTenue.MainDroite(corpsPose);
            if (main == null) throw new InvalidOperationException("le corps du héros n'a pas de main droite (squelette humanoïde) : aucune lame ne s'y tient");
            if (gestes.corps != null && gestes.corps.arme != null)
            {
                var piece = ArmeTenue.PieceDe(main);
                if (piece == null)
                    throw new InvalidOperationException("la main droite du héros ne tient pas la pièce « " + ArmeTenue.NOM + " » que son corps lui donne (" + gestes.corps.arme.name + ")");
                if (!piece.gameObject.activeInHierarchy) throw new InvalidOperationException("la pièce « " + ArmeTenue.NOM + " » de la main droite du héros est éteinte");
                if (!piece.GetComponentsInChildren<Renderer>().Any(r => r.enabled))
                    throw new InvalidOperationException("la pièce « " + ArmeTenue.NOM + " » de la main droite du héros n'a aucun rendu allumé");
                return;
            }
            if (!ControleDesModeles.PointeDeLArme(corpsPose, main, out _))
                throw new InvalidOperationException("la main droite du héros ne tient aucune arme : le corps n'en pose aucune et n'a aucun sommet pesé sur cette main");
        }

        // Donne des pas de `pas` secondes jusqu'à `but`. Échoue si `perdu` dit que `but` ne viendra plus, ou si `PAS_MAX` pas
        // n'y suffisent.
        static void AvancerJusqua(ControleDuHeros controle, Func<bool> but, Func<bool> perdu, string quoi, float pas)
        {
            for (int n = 0; !but(); n++)
            {
                if (perdu()) throw new InvalidOperationException(quoi + " est passé : l'automate est dans l'état " + controle.Automate.Etat + " depuis " + controle.Automate.TempsDansLEtat + " s");
                if (n >= PAS_MAX) throw new InvalidOperationException(quoi + " n'arrive pas en " + PAS_MAX + " pas : l'automate est dans l'état " + controle.Automate.Etat + " depuis " + controle.Automate.TempsDansLEtat + " s");
                Pas(controle, pas);
            }
        }

        // La caméra se cadre sur l'enveloppe des rendus du corps à squelette, vue à `azimut` degrés de son regard.
        static void Cadrer(Camera camera, ControleDuHeros controle, float azimut = AZIMUT_DEG)
        {
            var corps = ScenarioCorps.CorpsDuSquelette(controle.Gestes);
            ScenarioCorps.CadrerLeCorps(camera, controle.transform, ScenarioCorps.Enveloppe(corps), azimut);
        }

        // La caméra garde sa rotation et recule le long de son axe de visée, d'une distance où les coins de `enveloppe` laissent
        // `MARGE_DU_CADRAGE` de l'image autour d'eux, en `TOURS_DE_CADRAGE` approches.
        static void CadrerSansTourner(Camera camera, Bounds enveloppe)
        {
            if (camera.orthographic) throw new InvalidOperationException("la caméra est orthographique : le cadrage attend une perspective");
            var regard = camera.transform.forward;
            float distance = enveloppe.extents.magnitude / Mathf.Sin(camera.fieldOfView * Mathf.Deg2Rad / 2) * 1.1f;
            for (int tour = 0; tour < TOURS_DE_CADRAGE; tour++)
            {
                camera.transform.position = enveloppe.center - regard * distance;
                float rapport = 0;
                foreach (var coin in ScenarioCorps.Coins(enveloppe))
                {
                    var e = ScenarioCorps.Ecran(camera, coin);
                    rapport = Mathf.Max(rapport, Mathf.Abs(e.x - 0.5f) / (0.5f - MARGE_DU_CADRAGE), Mathf.Abs(e.y - 0.5f) / (0.5f - MARGE_DU_CADRAGE));
                }
                if (!(rapport > 0)) throw new InvalidOperationException("l'enveloppe est réduite à un point : rien à cadrer");
                distance *= rapport;
            }
            camera.transform.position = enveloppe.center - regard * distance;
        }

        // Le héros mène son squelette, le lecteur joue le geste, la salle attend, et l'enveloppe des rendus du corps est dans
        // l'image.
        static void Verifier(Camera camera, ControleDuHeros controle, string geste, string quoi)
        {
            var gestes = controle.Gestes;
            if (gestes == null) throw new InvalidOperationException("le héros n'a pas ses gestes");
            if (!gestes.MeneUnSquelette) throw new InvalidOperationException("le héros ne mène pas son squelette : " + quoi + " ne montrerait que son habit");
            var animation = gestes.Animation;
            if (animation == null) throw new InvalidOperationException("le héros n'a pas d'animation : " + quoi);
            if (animation.Geste != geste)
                throw new InvalidOperationException("le lecteur du héros joue « " + animation.Geste + " » au lieu de « " + geste + " » (" + quoi + ")");
            var salle = Object.FindFirstObjectByType<ControleDeLaSalle>();
            if (salle != null && salle.Etat != EtatDeLaSalle.Attente)
                throw new InvalidOperationException("la salle s'est lancée sous la photo (" + quoi + ") : " + salle.Etat);
            ScenarioCorps.VerifierQueLeCorpsSeVoit(camera, "le corps du héros (" + quoi + ")", ScenarioCorps.Enveloppe(ScenarioCorps.CorpsDuSquelette(gestes)));
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
