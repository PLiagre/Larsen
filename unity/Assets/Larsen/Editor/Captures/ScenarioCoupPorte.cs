using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;
using E = Larsen.Captures.ScenarioEnnemisEncaissent;

namespace Larsen.Captures
{
    // Ce que chaque coup porté laisse à l'image (groupe « coup-porte » : `-larsenScenario coup-porte`), sept photos dans
    // l'ordre de leur nom ; chacune range ce que la précédente a fabriqué et relève le héros à sa place de départ. Le temps du
    // jeu est arrêté et l'horloge audio figée là où le scénario la pose : le scénario donne à l'automate du héros (et à
    // l'ennemi) de petits pas fixes, et chaque photo se prend à un instant que ses chiffres fixent, pas à celui de la cadence
    // de la capture. Le mannequin est retiré, l'ennemi de la scène mis de côté : sans cible, aucun arrêt sur image ne fige
    // la photo. Chaque photo échoue, en disant ce qui manque, si son sujet n'y est pas.
    //   - « a-trainee-coup-1 », « b-trainee-coup-2 », « c-trainee-coup-3 » : le héros presse l'attaque vers le haut de
    //     l'écran, sans rien à toucher ; pour le deuxième et le troisième coup, il enchaîne la suite en pressant dans la
    //     récupération du coup précédent. La photo est au milieu de la fenêtre du coup : la traînée de lame est à une part de
    //     son chemin, son ruban est dessiné et se voit avec le héros dans l'image.
    //   - « d-trainee-coup-de-dash » : même chose pour le coup de dash, pressé au milieu d'un dash vers la droite de l'écran :
    //     de côté, sa traînée droite ne se cache pas derrière le héros.
    //   - « e-eclats-sur-un-pillard » : un pillard (`contact`) est posé à portée, à droite du héros, qui le frappe du premier
    //     coup ; le jeu avance jusqu'à l'image qui le touche, puis d'un douzième de seconde : les éclats du coup sont en vol et
    //     dessinés, avec le pillard et le héros dans l'image.
    //   - « f-pillard-en-annonce-touche » : un pillard annonce son coup, sa zone du danger à mi-remplissage ; le premier coup
    //     du héros le touche. Il reste en annonce, sa zone reste où elle était et pleine à la part de l'horloge, et ni lui ni
    //     elle ne reculent ni ne glissent, même après le temps que le recul d'un coup et l'arrêt sur image demanderaient.
    //   - « g-pillard-qui-eclate » : un pillard est abattu d'un coup porté, du premier coup de la suite, avec la part du
    //     recul et l'arrêt de sa ligne sous leurs plafonds ; il glisse, puis éclate : son corps s'efface et ses éclats sont en
    //     vol, dessinés, au lieu de l'éclatement.
    // Le cercle de départ de la salle lancerait le combat sous la photo si le héros s'y tenait : il se retire alors.
    static class ScenarioCoupPorte
    {
        const string GROUPE = "coup-porte";
        const string TYPE_DU_PILLARD = "contact";
        // Les images que la photo attend avant d'être vérifiée : celles de la capture.
        const int IMAGES_DE_POSE = E.IMAGES_DE_POSE;
        // Le pas que le scénario donne à l'automate du héros, le temps du jeu figé, et le plus de pas qu'une avance attend :
        // une avance qui n'arrive pas échoue au lieu de tourner.
        const float PAS_S = 1f / 240f;
        const int PAS_MAX = 2000;
        // Le dash est coupé par l'attaque à cette part de sa durée.
        const float PART_DU_DASH = 0.5f;
        // La moitié d'une durée de coup, et d'un temps du morceau.
        const float MOITIE = 0.5f;
        const double MI_TEMPS = 0.5;
        // La part du chemin de la lame que la traînée a parcourue au milieu du coup : elle ne doit être ni à peine née ni
        // finie.
        const float PART_MINIMALE_DE_LA_TRAINEE = 0.3f;
        const float PART_MAXIMALE_DE_LA_TRAINEE = 0.8f;
        // Les pas du héros qui suivent l'image où son coup touche, ou l'éclatement du pillard : un douzième de seconde, pour
        // que les éclats, partis tous du même point, aient volé et se voient chacun.
        const int PAS_APRES_LE_TOUCHER = 20;
        // m : l'écart toléré sur une place, un centre ou une distance qui ne doit pas changer.
        const float TOLERANCE_M = 1e-3f;
        // L'écart toléré entre la part remplie de la zone de l'ennemi et celle que l'horloge dit.
        const float TOLERANCE_DE_LA_PART = 1e-3f;

        // Où le héros se tient au départ du groupe : chaque photo l'y relève.
        static Vector3? depart;

        [ScenarioDeCapture(GROUPE, "a-trainee-coup-1")]
        static IEnumerator TraineeDuCoup1(Camera camera) => TraineeDUnCoup(camera, 0);

        [ScenarioDeCapture(GROUPE, "b-trainee-coup-2")]
        static IEnumerator TraineeDuCoup2(Camera camera) => TraineeDUnCoup(camera, 1);

        [ScenarioDeCapture(GROUPE, "c-trainee-coup-3")]
        static IEnumerator TraineeDuCoup3(Camera camera) => TraineeDUnCoup(camera, 2);

        // Le héros enchaîne la suite jusqu'au coup de rang `rang` : le premier se presse libre, chacun des suivants dans la
        // récupération du précédent. La photo est au milieu du coup voulu.
        static IEnumerator TraineeDUnCoup(Camera camera, int rang)
        {
            var haut = E.HautDeLaCamera(camera);
            var controle = MettreEnPlace(haut);
            var automate = controle.Automate;
            var visee = new Vector2(haut.x, haut.z);

            for (int r = 0; r <= rang; r++)
            {
                Presser(controle, visee, r);
                if (r < rang)
                    AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Recuperation, () => automate.Etat == EtatDuHeros.Libre, "la récupération du coup " + (r + 1));
            }
            AvancerAuMilieuDuCoup(controle);

            CadrerLaTrainee(camera, controle);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle);
            VerifierLaTrainee(camera, controle, "le coup " + (rang + 1), rang, false);
        }

        [ScenarioDeCapture(GROUPE, "d-trainee-coup-de-dash")]
        static IEnumerator TraineeDuCoupDeDash(Camera camera)
        {
            // De côté : la traînée du coup de dash va droit devant le héros, qu'une caméra placée derrière lui cacherait.
            var droite = E.DroiteDeLaCamera(camera);
            var controle = MettreEnPlace(droite);
            var automate = controle.Automate;
            var visee = new Vector2(droite.x, droite.z);

            // Le dash part vers la droite de l'écran ; l'attaque le coupe en son milieu : c'est le coup de dash.
            automate.Diriger(visee);
            E.Exiger(controle.Commander(ActionDuHeros.Dash), "le dash du héros ne part pas");
            automate.Diriger(Vector2.zero);
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Dash && automate.TempsDansLEtat >= controle.reglages.dureeDuDash * PART_DU_DASH,
                () => automate.Etat != EtatDuHeros.Dash, "le milieu du dash");
            E.Exiger(controle.Commander(ActionDuHeros.Attaque, visee), "l'attaque ne part pas au milieu du dash : " + automate.Etat);
            E.Exiger(automate.AttaqueEnCours.duDash, "l'attaque pressée pendant le dash n'est pas le coup de dash");
            AvancerAuMilieuDuCoup(controle);
            float parcouru = E.Horizontal(controle.transform.position - depart.Value).magnitude;
            E.Exiger(parcouru > TOLERANCE_M, "le héros n'a pas avancé pendant son dash : un bord l'arrête peut-être");

            CadrerLaTrainee(camera, controle);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle);
            VerifierLaTrainee(camera, controle, "le coup de dash", 0, true);
        }

        [ScenarioDeCapture(GROUPE, "e-eclats-sur-un-pillard")]
        static IEnumerator EclatsSurUnPillard(Camera camera)
        {
            var droite = E.DroiteDeLaCamera(camera);
            var controle = MettreEnPlace(droite);
            var horloge = E.Retrouver<HorlogeDuMorceau>();
            var temps = new E.HorlogeFigee(horloge);
            var ennemi = E.PoserAPortee(E.Catalogue(), TYPE_DU_PILLARD, controle, horloge, droite);

            // Le pillard décide son attaque à la première image, puis plus rien ne bouge sur l'horloge : il reste planté.
            temps.Aller(E.TEMPS_DE_LA_DECISION + MI_TEMPS);
            yield return null;
            E.Exiger(controle.CoupsPortes == 0, "le héros a déjà porté un coup avant celui de la photo");

            // Le héros frappe du premier coup vers lui, jusqu'à l'image qui le touche, puis de quelques images encore.
            FrapperVers(controle, ennemi, droite);
            for (int i = 0; i < PAS_APRES_LE_TOUCHER; i++)
                Pas(controle, PAS_S);

            var heros = controle.transform.position;
            var pillard = ennemi.transform.position;
            VerifierLesEclats(controle, "le coup qui touche le pillard");
            var eclats = PositionsDesEclats(controle);
            E.Cadrer(camera, controle, (heros + pillard) / 2f, new[] { heros, pillard }, eclats);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle);

            VerifierLesEclats(controle, "le coup qui touche le pillard");
            E.Exiger(ennemi != null && ennemi.Automate.PointsDeVie < ennemi.Automate.VieDeDepart, "le coup du héros n'a pas blessé le pillard");
            E.VerifierLeCadre(camera, controle, new[] { controle.transform.position, ennemi.transform.position }, PositionsDesEclats(controle));
        }

        [ScenarioDeCapture(GROUPE, "f-pillard-en-annonce-touche")]
        static IEnumerator PillardEnAnnonceTouche(Camera camera)
        {
            var droite = E.DroiteDeLaCamera(camera);
            var haut = E.HautDeLaCamera(camera);
            var controle = MettreEnPlace(droite);
            var horloge = E.Retrouver<HorlogeDuMorceau>();
            var temps = new E.HorlogeFigee(horloge);
            var ennemi = E.PoserAPortee(E.Catalogue(), TYPE_DU_PILLARD, controle, horloge, droite);

            // Le pillard décide au milieu d'un temps ; l'horloge va ensuite à mi-annonce et n'en bouge plus.
            temps.Aller(E.TEMPS_DE_LA_DECISION + MI_TEMPS);
            yield return null;
            E.Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Annonce, "le pillard n'annonce pas son coup : " + ennemi.Automate.Etat);
            var attaque = ennemi.Automate.Attaque;
            temps.Aller((attaque.Debut + attaque.Frappe) / 2.0);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            E.Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Annonce, "le pillard n'est plus en annonce avant le coup : " + ennemi.Automate.Etat);
            E.Exiger(ennemi.Zone != null && ennemi.Zone.Visible, "la zone du pillard ne se voit pas avant le coup");
            E.Exiger(ennemi.CoupsResolus == 0, "le coup du pillard a frappé pendant l'annonce");
            var centre = ennemi.Automate.Attaque.Centre;
            var place = ennemi.transform.position;

            // Le héros le frappe du premier coup, puis l'ennemi fait passer le temps que le recul d'un coup et l'arrêt sur
            // image demanderaient : s'il devait reculer ou glisser, il l'aurait fait.
            FrapperVers(controle, ennemi, droite);
            int pasDeLEnnemi = Mathf.CeilToInt((ennemi.reglages.dureeDuRecul + controle.reglages.arretSurImageMaximal) / E.PAS_DU_JEU_S) + 1;
            for (int i = 0; i < pasDeLEnnemi; i++)
                ennemi.Avancer(E.PAS_DU_JEU_S);

            var rayon = ennemi.Automate.Attaque.Rayon;
            var centreAuSol = new Vector3(centre.x, 0, centre.y);
            var bordsDeLaZone = new[] { centreAuSol, centreAuSol + droite * rayon, centreAuSol - droite * rayon, centreAuSol + haut * rayon, centreAuSol - haut * rayon };
            var dansLaPhoto = bordsDeLaZone.Append(controle.transform.position).ToArray();
            E.Cadrer(camera, controle, (controle.transform.position + place) / 2f, new[] { place }, dansLaPhoto);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle);

            E.Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Annonce, "le coup du héros a fait quitter son annonce au pillard : " + ennemi.Automate.Etat);
            E.Exiger(ennemi.Zone.Visible, "la zone du pillard s'est effacée avec le coup");
            E.Exiger(ennemi.Zone.RenduDuRemplissage != null && ennemi.Zone.RenduDuRemplissage.enabled, "le remplissage de la zone du pillard n'est pas dessiné");
            float attendue = ennemi.Automate.Attaque.PartRemplie(temps.Instant);
            float part = ennemi.Automate.PartRemplie;
            E.Exiger(attendue > 0 && attendue < 1, "l'horloge n'est pas à mi-annonce : la zone devrait être remplie à " + attendue);
            E.Exiger(Mathf.Abs(part - attendue) <= TOLERANCE_DE_LA_PART, "la zone du pillard est remplie à " + part + " au lieu de " + attendue + ", la part de l'horloge");
            E.Exiger(Mathf.Abs(ennemi.Zone.RayonDuRemplissage - attendue * ennemi.reglages.rayonDeLaZone) <= TOLERANCE_M, "le remplissage dessiné n'est pas à la part de l'horloge : " + ennemi.Zone.RayonDuRemplissage + " m");
            E.Exiger(controle.CoupsPortes > 0 && ennemi.Automate.PointsDeVie < ennemi.Automate.VieDeDepart, "le coup du héros n'a pas touché le pillard");
            E.Exiger(!ennemi.Automate.Repousse, "le pillard en annonce est repoussé par le coup");
            E.Exiger(Vector2.Distance(ennemi.Automate.Attaque.Centre, centre) <= TOLERANCE_M, "le centre de la zone a bougé avec le coup : " + ennemi.Automate.Attaque.Centre + " pour " + centre);
            E.Exiger(Vector3.Distance(ennemi.transform.position, place) <= TOLERANCE_M, "le pillard en annonce a reculé ou glissé : " + ennemi.transform.position + " pour " + place);
            E.Exiger(ennemi.CoupsResolus == 0, "le coup du pillard a frappé pendant la pose");
            E.VerifierLeCadre(camera, controle, new[] { place }, dansLaPhoto);
        }

        [ScenarioDeCapture(GROUPE, "g-pillard-qui-eclate")]
        static IEnumerator PillardQuiEclate(Camera camera)
        {
            var droite = E.DroiteDeLaCamera(camera);
            var controle = MettreEnPlace(droite);
            var horloge = E.Retrouver<HorlogeDuMorceau>();
            var temps = new E.HorlogeFigee(horloge);
            var ennemi = E.PoserAPortee(E.Catalogue(), TYPE_DU_PILLARD, controle, horloge, droite);
            E.Exiger(ennemi.reglages.eclateEnTombant, "le pillard livré n'éclate pas en tombant");

            temps.Aller(E.TEMPS_DE_LA_DECISION + MI_TEMPS);
            yield return null;

            // Un coup porté lui retire toute sa vie, avec la part du recul et l'arrêt que le héros donne au premier coup de la
            // suite, sous leurs plafonds : le pillard tombe, glisse, puis éclate à la fin de sa glissade.
            var r = controle.reglages;
            var ligne = AttaqueDuHeros.DeLaSuite(r, 0).impact;
            float arret = ligne.sansArret ? 0 : Mathf.Min(ligne.arret, r.arretSurImageMaximal);
            var vers = E.Horizontal(ennemi.transform.position - controle.transform.position);
            E.Exiger(vers != Vector3.zero, "le héros et le pillard sont au même point : le coup n'a pas de sens");
            var sens = new Vector2(vers.normalized.x, vers.normalized.z);
            long emisAvant = controle.Eclats.Emis;
            ennemi.Encaisser(r, ennemi.Automate.PointsDeVie, null, new CoupPorte(ForceDuCoup.Coup, sens, r.PartDuReculBornee(ligne), arret));
            E.Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Tombe, "le coup n'abat pas le pillard : " + ennemi.Automate.Etat);
            for (int pas = 0; !ennemi.Automate.Eclate; pas++)
            {
                E.Exiger(pas < PAS_MAX, "le pillard n'éclate pas en " + PAS_MAX + " pas : il est " + ennemi.Automate.Etat);
                ennemi.Avancer(E.PAS_DU_JEU_S);
            }

            // Le jeu avance d'un douzième de seconde : les éclats de l'éclatement, partis du même point, s'écartent.
            for (int i = 0; i < PAS_APRES_LE_TOUCHER; i++)
                Pas(controle, PAS_S);

            var heros = controle.transform.position;
            var eclatement = ennemi.transform.position;
            E.Exiger(ennemi.GetComponentsInChildren<Renderer>(true).All(rendu => !rendu.enabled), "le corps du pillard éclaté se voit encore");
            E.Exiger(ennemi.EclatsDeSonEclatement > 0, "le pillard éclaté ne fait partir aucun éclat");
            E.Exiger(controle.Eclats.Emis - emisAvant == ennemi.EclatsDeSonEclatement, "les éclats émis ne sont pas ceux du pillard : " + (controle.Eclats.Emis - emisAvant) + " pour " + ennemi.EclatsDeSonEclatement);
            VerifierLesEclats(controle, "l'éclatement du pillard");
            E.Cadrer(camera, controle, (heros + eclatement) / 2f, new[] { heros, eclatement }, PositionsDesEclats(controle));
            // Le temps du jeu est arrêté : les éclats restent en vol pour la photo.
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle);

            E.Exiger(ennemi != null && ennemi.Automate.Eclate, "le pillard n'est plus éclaté à la photo");
            E.Exiger(ennemi.GetComponentsInChildren<Renderer>(true).All(rendu => !rendu.enabled), "le corps du pillard éclaté se voit encore à la photo");
            VerifierLesEclats(controle, "l'éclatement du pillard");
            E.VerifierLeCadre(camera, controle, new[] { controle.transform.position, ennemi.transform.position }, PositionsDesEclats(controle));
        }

        // ----- la mise en scène -----

        // Range ce que le scénario précédent a fabriqué, fige le temps du jeu, retire le mannequin, et relève le héros à sa
        // place de départ, tourné vers `vers`, avec le temps de lui donner son état de départ : sans cible dans la scène, ses
        // coups ne touchent rien.
        static ControleDuHeros MettreEnPlace(Vector3 vers)
        {
            E.Ranger();
            Time.timeScale = 0f;
            var controle = E.Retrouver<ControleDuHeros>();
            if (depart == null) depart = controle.transform.position;
            var mannequin = Object.FindFirstObjectByType<Mannequin>();
            if (mannequin != null) mannequin.Retirer();
            E.Exiger(controle.Genre == null, "le héros porte une arme de genre « " + (controle.Genre != null ? controle.Genre.Nom : "") + " » : la suite des coups ne se joue que sans arme");
            controle.Relever(depart.Value, Quaternion.LookRotation(vers, Vector3.up));
            Physics.SyncTransforms();
            GarderLaSalleEnAttente();
            E.Exiger(controle.Automate.Etat == EtatDuHeros.Libre, "le héros n'est pas libre au départ : " + controle.Automate.Etat);
            return controle;
        }

        // Presse l'attaque vers `visee`, comme le bouton du joueur : elle part, et c'est le coup de rang `rang` de la suite,
        // pas le coup de dash.
        static void Presser(ControleDuHeros controle, Vector2 visee, int rang)
        {
            E.Exiger(controle.Commander(ActionDuHeros.Attaque, visee), "l'attaque du coup " + (rang + 1) + " ne part pas : " + controle.Automate.Etat);
            var attaque = controle.Automate.AttaqueEnCours;
            E.Exiger(!attaque.duDash && attaque.rang == rang, "l'attaque pressée n'est pas le coup " + (rang + 1) + " de la suite : rang " + attaque.rang + (attaque.duDash ? ", coup de dash" : ""));
        }

        // Le héros, relevé, presse l'attaque vers `ennemi` (au sol, dans le sens `vers`), puis le jeu avance à la main
        // jusqu'à l'image où le coup le touche.
        static void FrapperVers(ControleDuHeros controle, ControleDeLEnnemi ennemi, Vector3 vers)
        {
            var automate = controle.Automate;
            Presser(controle, new Vector2(vers.x, vers.z), 0);
            AvancerJusqua(controle, () => controle.CoupsPortes > 0, () => automate.Etat != EtatDuHeros.Elan && automate.Etat != EtatDuHeros.Coup, "l'image où le coup touche le pillard");
            E.Exiger(ennemi.Automate.PointsDeVie < ennemi.Automate.VieDeDepart, "le coup du héros n'a pas blessé le pillard");
        }

        // Avance jusqu'au milieu de la fenêtre du coup : l'état est le coup, et la moitié de sa durée est passée.
        static void AvancerAuMilieuDuCoup(ControleDuHeros controle)
        {
            var automate = controle.Automate;
            var attaque = automate.AttaqueEnCours;
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Coup && automate.TempsDansLEtat >= attaque.coup * MOITIE,
                () => automate.Etat != EtatDuHeros.Elan && automate.Etat != EtatDuHeros.Coup, "le milieu du coup");
        }

        // Un pas de `dt` secondes : l'automate avance, et le corps à squelette lit le même pas, le temps du jeu étant figé.
        static void Pas(ControleDuHeros controle, float dt)
        {
            controle.Avancer(dt);
            if (controle.Gestes.MeneUnSquelette) controle.Gestes.Actualiser(dt);
            GarderLaSalleEnAttente();
        }

        // Donne à l'automate du héros des pas fixes jusqu'à `but`. Échoue si `perdu` dit que `but` ne viendra plus, ou si
        // `PAS_MAX` pas n'y suffisent.
        static void AvancerJusqua(ControleDuHeros controle, Func<bool> but, Func<bool> perdu, string quoi)
        {
            for (int pas = 0; !but(); pas++)
            {
                E.Exiger(!perdu(), quoi + " est passé : l'automate est dans l'état " + controle.Automate.Etat + " depuis " + controle.Automate.TempsDansLEtat + " s");
                E.Exiger(pas < PAS_MAX, quoi + " n'arrive pas en " + PAS_MAX + " pas : l'automate est dans l'état " + controle.Automate.Etat + " depuis " + controle.Automate.TempsDansLEtat + " s");
                Pas(controle, PAS_S);
            }
        }

        // Le cercle de départ de la salle lancerait le combat sous la photo si le héros s'y tenait : il se retire alors.
        static void GarderLaSalleEnAttente()
        {
            var salle = Object.FindFirstObjectByType<ControleDeLaSalle>();
            if (salle != null && salle.HerosDansLeCercle()) salle.RetirerLeCercle();
        }

        // Le rendu et la pose du héros lisent l'état tel qu'il est : la dernière image avant la photo le leur dit encore, sans
        // compter sur l'ordre des mises à jour.
        static void PoserLaPose(ControleDuHeros controle)
        {
            controle.Gestes.Actualiser(0f);
            controle.Traces.Dessiner();
        }

        // ----- le cadre -----

        // La caméra cadre le héros et tout le ruban de la traînée, à droite du panneau des commandes.
        static void CadrerLaTrainee(Camera camera, ControleDuHeros controle)
        {
            controle.Traces.Dessiner();
            var points = PointsDeLaTrainee(controle);
            var tout = new Bounds(points[0], Vector3.zero);
            foreach (var point in points) tout.Encapsulate(point);
            E.Cadrer(camera, controle, tout.center, points, new Vector3[0]);
        }

        // Le héros et les sommets du ruban de la traînée, tels que le dernier dessin les pose.
        static Vector3[] PointsDeLaTrainee(ControleDuHeros controle)
        {
            var maillage = controle.Traces.MaillageDuRuban;
            E.Exiger(maillage != null && maillage.vertexCount > 0, "le ruban de la traînée n'a pas de maillage : le rendu des traces n'est pas dessiné");
            return maillage.vertices.Append(controle.transform.position).ToArray();
        }

        // Les éclats vivants, là où ils sont.
        static Vector3[] PositionsDesEclats(ControleDuHeros controle)
        {
            var eclats = controle.Eclats;
            return Enumerable.Range(0, eclats.Capacite).Where(i => eclats.Vivant(i)).Select(i => eclats.Position(i)).ToArray();
        }

        // ----- ce que la photo doit montrer -----

        // Le héros est dans le coup demandé, sa lame est à mi-chemin, son ruban est dessiné, rien n'a été touché, et lui avec
        // son ruban tiennent dans l'image.
        static void VerifierLaTrainee(Camera camera, ControleDuHeros controle, string nom, int rang, bool duDash)
        {
            var automate = controle.Automate;
            E.Exiger(automate.Etat == EtatDuHeros.Coup, "le héros n'est pas dans son " + nom + " : " + automate.Etat);
            var attaque = automate.AttaqueEnCours;
            E.Exiger(attaque.duDash == duDash && automate.RangDansLaSuite == rang, "le coup en cours n'est pas le " + nom + " : rang " + automate.RangDansLaSuite + (attaque.duDash ? ", coup de dash" : ""));
            E.Exiger(controle.CoupsPortes == 0 && !controle.Arret.EnCours, "le " + nom + " a touché quelque chose : un arrêt sur image fige la photo");
            var lame = controle.Lame;
            E.Exiger(lame.Visible, "la traînée de lame ne se voit pas pendant le " + nom);
            E.Exiger(lame.Part >= PART_MINIMALE_DE_LA_TRAINEE && lame.Part <= PART_MAXIMALE_DE_LA_TRAINEE,
                "la traînée du " + nom + " est à la part " + lame.Part + " de son chemin, hors de " + PART_MINIMALE_DE_LA_TRAINEE + " à " + PART_MAXIMALE_DE_LA_TRAINEE);
            var traces = controle.Traces;
            E.Exiger(traces.RubanVisible, "le ruban de la traînée du " + nom + " n'est pas dessiné");
            E.Exiger(traces.RenduDuRuban != null && traces.RenduDuRuban.enabled, "le rendu du ruban de la traînée du " + nom + " est éteint");
            E.VerifierLeCadre(camera, controle, PointsDeLaTrainee(controle), new Vector3[0]);
        }

        // Des éclats sont vivants et dessinés : le rendu des éclats est allumé.
        static void VerifierLesEclats(ControleDuHeros controle, string quoi)
        {
            E.Exiger(controle.Eclats.Vivants > 0, "aucun éclat n'est en vol après " + quoi);
            var traces = controle.Traces;
            traces.Dessiner();
            E.Exiger(traces.EclatsDessines > 0, "les éclats de " + quoi + " ne sont pas dessinés");
            E.Exiger(traces.RenduDesEclats != null && traces.RenduDesEclats.enabled, "le rendu des éclats de " + quoi + " est éteint");
        }
    }
}
