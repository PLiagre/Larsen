using System;
using System.Collections;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // La suite des coups du héros et sa traînée de dash (groupe « suite » : `-larsenScenario suite`), cinq photos dans
    // l'ordre de leur nom ; ce que l'une pose reste pour la suivante. Le héros, le mannequin et les effets sont ceux de la
    // scène, la caméra est celle du jeu (au-dessus et en retrait, elle suit le héros). Le temps du jeu est arrêté : le
    // scénario donne à l'automate du héros de petits pas fixes, et chaque photo se prend à un instant que ses chiffres
    // fixent, pas à celui de la cadence de la capture. Le héros frappe d'un vrai coup, par ses commandes, hors du temps.
    //   - « a-coup-1 » : face au mannequin, à mi-chemin entre le contact et la portée du coup, le héros frappe le premier
    //     coup de la suite depuis le repos ; la photo est au milieu du coup, sa trace devant lui.
    //   - « b-coup-2 » : le héros, dans la récupération du premier coup, presse l'attaque ; la photo est au milieu du
    //     deuxième coup.
    //   - « c-coup-3 » : même geste, pressé dans la récupération du deuxième coup ; la photo est au milieu du troisième.
    //   - « d-coup-de-dash » : le héros, libre et dos au mannequin, dashe vers lui, puis presse l'attaque au milieu du dash :
    //     le coup de dash part, la photo est au milieu de son coup, la traînée du dash coupé derrière le héros.
    //   - « e-trainee » : un ennemi de contact annonce son coup, sa zone du danger au sol à moitié remplie, et le héros
    //     dashe vers lui : la photo est au milieu du dash, la traînée passant sous la zone.
    // Le cercle de départ de la salle lancerait le combat sous la photo si le héros s'y tenait : il se retire alors.
    static class ScenarioSuite
    {
        const string GROUPE = "suite";
        const int IMAGES_DE_POSE = 10;
        // Le pas que le scénario donne à l'automate du héros, le temps du jeu figé, et le plus de pas qu'une avance attend :
        // une avance qui n'arrive pas échoue au lieu de tourner.
        const float PAS_S = 1f / 240f;
        const int PAS_MAX = 2000;
        // Le dash est coupé par l'attaque à cette part de sa durée.
        const float PART_DU_DASH = 0.5f;
        // L'ennemi qui annonce se pose à cette part de sa portée de déclenchement ; le temps du morceau où son annonce
        // commence ; la fréquence de l'horloge audio figée.
        const float PART_DE_LA_PORTEE = 0.8f;
        const int TEMPS_DU_DEBUT = 8;
        const int FREQUENCE = 48000;
        // La moitié d'une distance ou d'une durée, et la moitié d'un temps du morceau.
        const float MOITIE = 0.5f;
        const double MI_TEMPS = 0.5;
        // Le bord de l'image que ce que la photo montre ne dépasse pas, en part de l'image.
        const float MARGE_DE_L_IMAGE = 0.02f;
        const float TOLERANCE_M = 1e-3f;

        // Une horloge audio arrêtée là où le scénario la pose.
        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        // Ce que « a-coup-1 » note de la scène : où le héros part, vers où il frappe (la droite de la caméra, dans le plan
        // du sol), et à quelle hauteur le mannequin se tient.
        static Vector3? depart;
        static Vector3 vers;
        static float hauteurDuMannequin;

        [ScenarioDeCapture(GROUPE, "a-coup-1")]
        static IEnumerator Coup1(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            Time.timeScale = 0f;
            var controle = Retrouver<ControleDuHeros>();
            var effets = Retrouver<EffetsDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            depart = controle.transform.position;
            vers = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            hauteurDuMannequin = mannequin.transform.position.y;
            if (controle.Genre != null) throw new InvalidOperationException("le héros porte une arme de genre « " + controle.Genre.Nom + " » : la suite des coups ne se joue que sans arme");
            if (controle.Automate.Etat != EtatDuHeros.Libre) throw new InvalidOperationException("le héros n'est pas libre avant le premier coup : " + controle.Automate.Etat);
            GarderLaSalleEnAttente();

            PlacerLeMannequin(controle, mannequin, AttaqueDuHeros.DeLaSuite(controle.reglages, 0));
            yield return null;

            Frapper(controle, mannequin, 0);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle, effets);
            VerifierLeCoup(camera, controle, effets, mannequin, 0);
        }

        [ScenarioDeCapture(GROUPE, "b-coup-2")]
        static IEnumerator Coup2(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var effets = Retrouver<EffetsDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            VerifierLaMiseEnPlace();

            // Le premier coup finit son coup et entre dans sa récupération : le deuxième s'y presse.
            EntrerDansLaRecuperation(controle);
            PlacerLeMannequin(controle, mannequin, AttaqueDuHeros.DeLaSuite(controle.reglages, 1));
            yield return null;

            Frapper(controle, mannequin, 1);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle, effets);
            VerifierLeCoup(camera, controle, effets, mannequin, 1);
        }

        [ScenarioDeCapture(GROUPE, "c-coup-3")]
        static IEnumerator Coup3(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var effets = Retrouver<EffetsDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            VerifierLaMiseEnPlace();

            EntrerDansLaRecuperation(controle);
            PlacerLeMannequin(controle, mannequin, AttaqueDuHeros.DeLaSuite(controle.reglages, 2));
            yield return null;

            Frapper(controle, mannequin, 2);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle, effets);
            VerifierLeCoup(camera, controle, effets, mannequin, 2);
        }

        [ScenarioDeCapture(GROUPE, "d-coup-de-dash")]
        static IEnumerator CoupDeDash(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var effets = Retrouver<EffetsDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            VerifierLaMiseEnPlace();
            var r = controle.reglages;
            var automate = controle.Automate;

            FinirLeGeste(controle);
            // Le héros repart de sa place de départ, dos au mannequin. Le mannequin se tient à ce que le héros parcourt avant
            // de frapper (la part du dash qu'il a faite, plus l'avancée du coup de dash) plus la distance du milieu du coup :
            // le coup le trouve à mi-chemin entre le contact et sa portée.
            var coup = AttaqueDuHeros.DuDash(r);
            float parcours = automate.DistanceDuDash * PART_DU_DASH + coup.avancee;
            controle.Placer(depart.Value);
            Physics.SyncTransforms();
            var ici = controle.transform.position;
            mannequin.transform.position = new Vector3(ici.x, hauteurDuMannequin, ici.z) + vers * (parcours + DistanceDuMilieu(controle, mannequin, coup));
            Physics.SyncTransforms();
            GarderLaSalleEnAttente();
            automate.Diriger(new Vector2(-vers.x, -vers.z));
            automate.Diriger(Vector2.zero);
            Pas(controle, 0f);
            yield return null;

            int avant = mannequin.CoupsRecus;
            automate.Diriger(new Vector2(vers.x, vers.z));
            if (!controle.Commander(ActionDuHeros.Dash)) throw new InvalidOperationException("le dash du héros ne part pas");
            automate.Diriger(Vector2.zero);
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Dash && automate.TempsDansLEtat >= r.dureeDuDash * PART_DU_DASH,
                () => automate.Etat != EtatDuHeros.Dash, "le milieu du dash");
            if (!controle.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z))) throw new InvalidOperationException("l'attaque ne part pas au milieu du dash");
            if (!automate.AttaqueEnCours.duDash) throw new InvalidOperationException("l'attaque pressée pendant le dash n'est pas le coup de dash");
            AvancerAuMilieuDuCoup(controle, automate.AttaqueEnCours);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle, effets);

            if (automate.Etat != EtatDuHeros.Coup) throw new InvalidOperationException("le héros n'est pas dans son coup : " + automate.Etat);
            if (!automate.AttaqueEnCours.duDash) throw new InvalidOperationException("le coup en cours n'est pas le coup de dash");
            if (!effets.TraceVisible) throw new InvalidOperationException("la trace du coup de dash ne se voit pas pendant son coup");
            if (!effets.TraineeVisible) throw new InvalidOperationException("la traînée du dash coupé ne se voit pas pendant le coup de dash");
            if (mannequin.CoupsRecus != avant + 1) throw new InvalidOperationException("le coup de dash a donné " + (mannequin.CoupsRecus - avant) + " coup(s) au mannequin au lieu d'un");
            VerifierQueCaSeVoit(camera, "le héros, la traînée et le mannequin", ici, controle.transform.position, mannequin.transform.position);
        }

        [ScenarioDeCapture(GROUPE, "e-trainee")]
        static IEnumerator Trainee(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var effets = Retrouver<EffetsDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var mannequin = Retrouver<Mannequin>();
            VerifierLaMiseEnPlace();
            var r = controle.reglages;
            var automate = controle.Automate;

            FinirLeGeste(controle);
            // Le mannequin se tait : seule la zone du danger reste devant le héros. Il s'éteint, donc la scène ne le retrouve
            // plus : cette photo est la dernière du groupe.
            mannequin.gameObject.SetActive(false);
            if (mannequin.Toile != null) mannequin.Toile.gameObject.SetActive(false);
            controle.Placer(depart.Value);
            Physics.SyncTransforms();
            automate.Diriger(new Vector2(vers.x, vers.z));
            automate.Diriger(Vector2.zero);
            Pas(controle, 0f);

            // Le morceau repart sur une horloge audio figée, avec les préférences de départ : l'annonce de l'ennemi, qui ne
            // lit que cette horloge, reste là où le scénario la pose quelle que soit la cadence de la capture.
            var source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            double duree = 60.0 / horloge.reglages.tempo;

            // L'ennemi, frais, devant le héros ; il décide son attaque au milieu du temps qui précède le début.
            var ennemi = ScenarioEnnemi.PoserUnContact(controle, horloge, vers, PART_DE_LA_PORTEE);
            var zone = ennemi.Zone;
            if (zone == null || zone.ennemi != ennemi) throw new InvalidOperationException("l'ennemi fabriqué n'a pas sa zone du danger");
            Physics.SyncTransforms();
            source.TempsDsp = horloge.Depart + (TEMPS_DU_DEBUT - MI_TEMPS) * duree;
            yield return null;
            if (ennemi.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("l'ennemi n'annonce pas son coup : " + ennemi.Automate.Etat);

            // Mi-annonce : la zone est à moitié remplie, et le héros dashe à travers, jusqu'au milieu de son dash.
            source.TempsDsp = horloge.Depart + (TEMPS_DU_DEBUT + ennemi.reglages.tempsDAnnonce * MI_TEMPS) * duree;
            var ici = controle.transform.position;
            automate.Diriger(new Vector2(vers.x, vers.z));
            if (!controle.Commander(ActionDuHeros.Dash)) throw new InvalidOperationException("le dash du héros ne part pas");
            automate.Diriger(Vector2.zero);
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Dash && automate.TempsDansLEtat >= r.dureeDuDash * PART_DU_DASH,
                () => automate.Etat != EtatDuHeros.Dash, "le milieu du dash");
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle, effets);

            if (automate.Etat != EtatDuHeros.Dash) throw new InvalidOperationException("le héros a quitté son dash avant la photo : " + automate.Etat);
            if (ennemi.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("l'ennemi a quitté son annonce : " + ennemi.Automate.Etat);
            if (ennemi.CoupsResolus != 0) throw new InvalidOperationException("le coup de l'ennemi a frappé pendant la pose");
            if (!zone.Visible) throw new InvalidOperationException("la zone du danger ne se voit pas à mi-annonce");
            if (!effets.TraineeVisible) throw new InvalidOperationException("la traînée du dash ne se voit pas pendant le dash");
            if (effets.LongueurDeLaTrainee < TOLERANCE_M) throw new InvalidOperationException("la traînée du dash n'a pas de longueur");
            VerifierQueCaSeVoit(camera, "le héros, la traînée et la zone du danger", ici, controle.transform.position, ennemi.transform.position);
        }

        // ----- la mise en scène -----

        // Les scénarios du groupe se jouent dans l'ordre de leur nom : « a-coup-1 » a posé la scène.
        static void VerifierLaMiseEnPlace()
        {
            if (depart == null) throw new InvalidOperationException("« a-coup-1 » n'a pas noté la scène du groupe : les scénarios se jouent dans l'ordre de leur nom");
        }

        // La distance de centre à centre où le mannequin se tient pour que `coup` le trouve à mi-chemin entre le contact des
        // deux corps et sa portée.
        static float DistanceDuMilieu(ControleDuHeros controle, Mannequin mannequin, AttaqueDuHeros coup)
        {
            float contact = controle.Corps.radius + mannequin.Rayon;
            if (!(coup.portee > contact)) throw new InvalidOperationException("la portée du coup (" + coup.portee + " m) ne dépasse pas le contact des deux corps (" + contact + " m)");
            return (contact + coup.portee) * MOITIE;
        }

        // Le mannequin face au héros, droit devant lui, à mi-chemin entre le contact et la portée de `coup`, à la hauteur où la
        // scène le tient.
        static void PlacerLeMannequin(ControleDuHeros controle, Mannequin mannequin, AttaqueDuHeros coup)
        {
            var ici = controle.transform.position;
            var place = new Vector3(ici.x, hauteurDuMannequin, ici.z) + vers * DistanceDuMilieu(controle, mannequin, coup);
            mannequin.transform.position = place;
            Physics.SyncTransforms();
        }

        // Presse l'attaque vers le mannequin, comme le bouton du joueur : elle part, et c'est le coup de rang `rang` de la
        // suite, pas le coup de dash. Puis le héros avance jusqu'au milieu du coup.
        static void Frapper(ControleDuHeros controle, Mannequin mannequin, int rang)
        {
            var automate = controle.Automate;
            int avant = mannequin.CoupsRecus;
            if (!controle.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z))) throw new InvalidOperationException("l'attaque du coup " + (rang + 1) + " ne part pas");
            var attaque = automate.AttaqueEnCours;
            if (attaque.duDash || attaque.rang != rang) throw new InvalidOperationException("l'attaque pressée n'est pas le coup " + (rang + 1) + " de la suite : rang " + attaque.rang + (attaque.duDash ? ", coup de dash" : ""));
            AvancerAuMilieuDuCoup(controle, attaque);
            if (mannequin.CoupsRecus != avant + 1) throw new InvalidOperationException("le coup " + (rang + 1) + " a donné " + (mannequin.CoupsRecus - avant) + " coup(s) au mannequin au lieu d'un");
        }

        // Avance jusqu'au milieu de la fenêtre du coup : l'état est le coup, et la moitié de sa durée est passée.
        static void AvancerAuMilieuDuCoup(ControleDuHeros controle, AttaqueDuHeros attaque)
        {
            var automate = controle.Automate;
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Coup && automate.TempsDansLEtat >= attaque.coup * MOITIE,
                () => automate.Etat != EtatDuHeros.Elan && automate.Etat != EtatDuHeros.Coup, "le milieu du coup");
        }

        // Le coup en cours finit son coup et entre dans sa récupération, où le coup suivant se presse.
        static void EntrerDansLaRecuperation(ControleDuHeros controle)
        {
            var automate = controle.Automate;
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Recuperation, () => automate.Etat == EtatDuHeros.Libre, "la récupération du coup");
        }

        // Le geste d'avant se finit jusqu'au repos ; l'arrêt sur image et l'éclat d'avant s'éteignent en route.
        static void FinirLeGeste(ControleDuHeros controle)
        {
            var automate = controle.Automate;
            AvancerJusqua(controle, () => automate.Etat == EtatDuHeros.Libre && !controle.Arret.EnCours && (controle.eclat == null || !controle.eclat.enabled),
                () => false, "la fin du geste d'avant");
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
                if (perdu()) throw new InvalidOperationException(quoi + " est passé : l'automate est dans l'état " + controle.Automate.Etat + " depuis " + controle.Automate.TempsDansLEtat + " s");
                if (pas >= PAS_MAX) throw new InvalidOperationException(quoi + " n'arrive pas en " + PAS_MAX + " pas : l'automate est dans l'état " + controle.Automate.Etat + " depuis " + controle.Automate.TempsDansLEtat + " s");
                Pas(controle, PAS_S);
            }
        }

        // Le cercle de départ de la salle lancerait le combat sous la photo si le héros s'y tenait : il se retire alors.
        static void GarderLaSalleEnAttente()
        {
            var salle = Object.FindFirstObjectByType<ControleDeLaSalle>();
            if (salle != null && salle.HerosDansLeCercle()) salle.RetirerLeCercle();
        }

        // Les effets et la pose du héros lisent l'automate tel qu'il est : la dernière image avant la photo le leur dit
        // encore, sans compter sur l'ordre des mises à jour.
        static void PoserLaPose(ControleDuHeros controle, EffetsDuHeros effets)
        {
            effets.Actualiser();
            controle.Gestes.Actualiser(0f);
        }

        // ----- ce que la photo doit montrer -----

        // Le héros est dans le coup de rang `rang` de la suite, sa trace se voit, et lui, sa trace et le mannequin tiennent
        // dans l'image.
        static void VerifierLeCoup(Camera camera, ControleDuHeros controle, EffetsDuHeros effets, Mannequin mannequin, int rang)
        {
            var automate = controle.Automate;
            if (automate.Etat != EtatDuHeros.Coup) throw new InvalidOperationException("le héros n'est pas dans son coup " + (rang + 1) + " : " + automate.Etat);
            var attaque = automate.AttaqueEnCours;
            if (attaque.duDash || attaque.rang != rang) throw new InvalidOperationException("le coup en cours n'est pas le coup " + (rang + 1) + " de la suite : rang " + attaque.rang);
            if (!effets.TraceVisible) throw new InvalidOperationException("la trace du coup " + (rang + 1) + " ne se voit pas pendant son coup");
            float entiere = EffetsDuHeros.RayonDessine(attaque.portee, controle.reglages);
            if (Mathf.Abs(effets.RayonDeLaTrace - entiere) > TOLERANCE_M)
                throw new InvalidOperationException("la trace du coup " + (rang + 1) + " est dessinée sur " + effets.RayonDeLaTrace + " m au lieu de " + entiere + " m");
            var ici = controle.transform.position;
            VerifierQueCaSeVoit(camera, "le héros, la trace du coup " + (rang + 1) + " et le mannequin", ici, ici + vers * entiere, mannequin.transform.position);
        }

        // Chaque point tient dans l'image de la caméra, hors de ses bords.
        static void VerifierQueCaSeVoit(Camera camera, string quoi, params Vector3[] points)
        {
            foreach (var point in points)
            {
                var v = camera.WorldToViewportPoint(point);
                if (v.z <= 0 || v.x < MARGE_DE_L_IMAGE || v.x > 1 - MARGE_DE_L_IMAGE || v.y < MARGE_DE_L_IMAGE || v.y > 1 - MARGE_DE_L_IMAGE)
                    throw new InvalidOperationException(quoi + " ne tiennent pas dans l'image : le point " + point + " tombe en " + v);
            }
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
