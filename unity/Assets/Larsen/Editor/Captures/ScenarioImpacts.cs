using System;
using System.Collections;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Les impacts des coups du héros (groupe « impacts » : `-larsenScenario impacts`), avec la caméra de jeu. La salle
    // attend, sans ennemi, le mannequin à portée du héros ; le temps du jeu est figé, et le scénario fait avancer le héros
    // à la main, par petits pas : la photo s'arrête sur la première image où le coup touche.
    //   - « a-attaque » : l'attaque vient de toucher le mannequin ; l'éclat de sa ligne est allumé entre eux, à sa taille,
    //     et l'arrêt sur image est en cours.
    //   - « b-speciale » : le geste d'avant est fini ; la spéciale vient de toucher, son éclat plus grand que le précédent.
    //   - « c-ultime » : l'ultime chargé à plein vient de toucher, son éclat le plus grand des trois, d'après les lignes.
    //   - « d-ultime-coupe » : un dash coupe l'ultime à mi-élan ; le héros est en plein dash, l'onde éteinte, la jauge
    //     vide, et l'ultime coupé n'a touché personne.
    static class ScenarioImpacts
    {
        const int IMAGES_DE_POSE = 10;
        const int PAS_MAXIMAL = 2000;
        const float PAS_S = 0.005f;
        const float PAS_DE_FIN_S = 0.01f;
        const float TOLERANCE = 0.01f;
        // Le mannequin est posé à cette part de la portée de l'attaque : près du héros, dans la part de disque de chaque coup.
        const float PART_DE_LA_PORTEE = 0.8f;

        [ScenarioDeCapture("impacts", "a-attaque")]
        static IEnumerator Attaque(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            Time.timeScale = 0f;
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            var vers = PlacerLeMannequin(camera, controle, mannequin);

            if (!controle.Commander(ActionDuHeros.Attaque, vers)) throw new InvalidOperationException("l'attaque ne part pas");
            PorterLeCoup(controle, CoupRendu.Attaque, controle.LigneDe(CoupRendu.Attaque), "l'attaque");
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueLEclatReste(controle, "l'attaque");
        }

        [ScenarioDeCapture("impacts", "b-speciale")]
        static IEnumerator Speciale(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            FinirLeGeste(controle);
            var vers = PlacerLeMannequin(camera, controle, mannequin);

            if (!controle.Commander(ActionDuHeros.Speciale, vers)) throw new InvalidOperationException("la spéciale ne part pas");
            PorterLeCoup(controle, CoupRendu.Speciale, controle.reglages.impactDeLaSpeciale, "la spéciale");
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueLEclatReste(controle, "la spéciale");
        }

        [ScenarioDeCapture("impacts", "c-ultime")]
        static IEnumerator Ultime(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            var r = controle.reglages;
            FinirLeGeste(controle);
            var vers = PlacerLeMannequin(camera, controle, mannequin);

            // Les trois éclats grandissent de l'attaque (son premier coup, celui de la photo) à l'ultime : sinon la photo ne
            // prouve rien.
            float attaque = TailleDeLEclat(r, AttaqueDuHeros.DeLaSuite(r, 0).impact);
            float speciale = TailleDeLEclat(r, r.impactDeLaSpeciale);
            float ultime = TailleDeLEclat(r, r.impactDeLUltime);
            if (!(ultime > speciale && speciale > attaque))
                throw new InvalidOperationException("les éclats ne grandissent pas de l'attaque (" + attaque + " m) à la spéciale (" + speciale + " m) puis à l'ultime (" + ultime + " m) : la photo ne prouve rien");

            Recharger(controle);
            if (!controle.Commander(ActionDuHeros.Ultime, vers)) throw new InvalidOperationException("l'ultime ne part pas, sa jauge pleine");
            PorterLeCoup(controle, CoupRendu.Ultime, r.impactDeLUltime, "l'ultime");
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueLEclatReste(controle, "l'ultime");
        }

        [ScenarioDeCapture("impacts", "d-ultime-coupe")]
        static IEnumerator UltimeCoupe(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var effets = Retrouver<EffetsDuHeros>();
            var jauge = Retrouver<JaugeDeLUltime>();
            var mannequin = Retrouver<Mannequin>();
            var r = controle.reglages;
            FinirLeGeste(controle);
            var vers = PlacerLeMannequin(camera, controle, mannequin);
            Recharger(controle);
            int coupsAvant = mannequin.CoupsRecus;

            if (!controle.Commander(ActionDuHeros.Ultime, vers)) throw new InvalidOperationException("l'ultime ne part pas, sa jauge pleine");
            controle.Avancer(r.dureeDeLElanDeLUltime / 2);
            effets.Actualiser();
            if (controle.Automate.Etat != EtatDuHeros.ElanDeLUltime) throw new InvalidOperationException("le héros n'est pas dans l'élan de son ultime : " + controle.Automate.Etat);
            if (!effets.OndeVisible) throw new InvalidOperationException("l'onde de l'ultime ne se voit pas pendant son élan");

            // Le dash coupe l'ultime : l'onde s'éteint et la charge reste vide.
            // Le morceau est mis de côté le temps de la pression : un dash sur le temps charge l'ultime d'un cran, et la
            // charge qu'on vérifie est celle que l'ultime coupé laisse, pas celle du geste.
            var horloge = controle.horloge;
            controle.horloge = null;
            bool part = controle.Commander(ActionDuHeros.Dash, vers);
            controle.horloge = horloge;
            if (!part) throw new InvalidOperationException("le dash ne part pas pendant l'élan de l'ultime");
            VerifierQueLUltimeEstCoupe(controle, effets, jauge, "juste après le dash");

            // Le dash dure plus que le reste de l'élan : sans la coupe, le coup de l'ultime se serait ouvert.
            float duree = 0.8f * r.dureeDuDash;
            float resteDeLElan = r.dureeDeLElanDeLUltime / 2;
            if (duree <= resteDeLElan)
                throw new InvalidOperationException("le scénario ne prouve rien : le dash joué (" + duree + " s) ne dépasse pas le reste de l'élan de l'ultime (" + resteDeLElan + " s)");
            for (float ecoule = 0; ecoule < duree - 1e-4f; ecoule += PAS_S)
            {
                controle.Avancer(Mathf.Min(PAS_S, duree - ecoule));
                if (controle.Automate.Etat != EtatDuHeros.Dash) throw new InvalidOperationException("le héros a quitté son dash avant la fin du temps joué : " + controle.Automate.Etat);
            }
            VerifierQueLUltimeEstCoupe(controle, effets, jauge, "à la fin du temps joué");
            if (mannequin.CoupsRecus != coupsAvant)
                throw new InvalidOperationException("l'ultime coupé a touché le mannequin : " + (mannequin.CoupsRecus - coupsAvant) + " coup(s) de plus");

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
        }

        // Le mannequin à 0,8 de la portée de l'attaque, à droite du héros à l'écran, à la même hauteur : l'éclat, posé au
        // bord du mannequin du côté du héros, se voit entre eux sans que le corps du mannequin le cache. Rend la visée du
        // héros vers lui.
        static Vector2 PlacerLeMannequin(Camera camera, ControleDuHeros controle, Mannequin mannequin)
        {
            var vers = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            mannequin.transform.position = controle.transform.position + vers * (PART_DE_LA_PORTEE * AttaqueDuHeros.DeLaSuite(controle.reglages, 0).portee);
            Physics.SyncTransforms();
            return new Vector2(vers.x, vers.z);
        }

        // Avance à la main, par petits pas, jusqu'à l'image où un coup touche, puis vérifie la ligne d'impact qu'il rend :
        // le dernier impact, l'éclat allumé à sa taille et l'arrêt sur image en cours à sa durée.
        static void PorterLeCoup(ControleDuHeros controle, CoupRendu coup, ImpactDUnCoup ligne, string nom)
        {
            var r = controle.reglages;
            int avant = controle.CoupsPortes;
            for (int i = 0; i < PAS_MAXIMAL && controle.CoupsPortes == avant; i++) controle.Avancer(PAS_S);
            if (controle.CoupsPortes == avant) throw new InvalidOperationException(nom + " ne touche pas le mannequin");

            if (controle.DernierImpact != coup) throw new InvalidOperationException("le dernier impact n'est pas celui de " + nom + " : " + controle.DernierImpact);
            if (controle.eclat == null || !controle.eclat.enabled) throw new InvalidOperationException("l'éclat de " + nom + " n'est pas allumé");
            float taille = controle.eclat.transform.localScale.x;
            float tailleAttendue = TailleDeLEclat(r, ligne);
            if (Mathf.Abs(taille - tailleAttendue) > TOLERANCE)
                throw new InvalidOperationException("l'éclat de " + nom + " n'a pas sa taille : " + taille + " m au lieu de " + tailleAttendue);
            float arretAttendu = Mathf.Min(ligne.arret, r.arretSurImageMaximal);
            if (!controle.Arret.EnCours) throw new InvalidOperationException("l'arrêt sur image de " + nom + " n'est pas en cours");
            if (Mathf.Abs(controle.Arret.Restant - arretAttendu) > TOLERANCE)
                throw new InvalidOperationException("l'arrêt sur image de " + nom + " dure " + controle.Arret.Restant + " s au lieu de " + arretAttendu);
        }

        static void VerifierQueLEclatReste(ControleDuHeros controle, string nom)
        {
            if (controle.eclat == null || !controle.eclat.enabled) throw new InvalidOperationException("l'éclat de " + nom + " s'est éteint avant la photo");
        }

        // Le héros est dans son dash, l'onde éteinte, la jauge et la charge de l'ultime vides. La jauge se redessine à
        // la demande : le temps du jeu est figé, sa mise à jour d'image ne rattrape rien entre deux pas.
        static void VerifierQueLUltimeEstCoupe(ControleDuHeros controle, EffetsDuHeros effets, JaugeDeLUltime jauge, string quand)
        {
            effets.Actualiser();
            jauge.Actualiser();
            if (controle.Automate.Etat != EtatDuHeros.Dash) throw new InvalidOperationException("le héros n'est pas dans son dash " + quand + " : " + controle.Automate.Etat);
            if (effets.OndeVisible) throw new InvalidOperationException("l'onde de l'ultime se voit encore " + quand);
            if (jauge.CransAllumes != 0) throw new InvalidOperationException("la jauge n'est pas vide " + quand + " : " + jauge.CransAllumes + " crans allumés");
            if (controle.Automate.ChargeDeLUltime != 0) throw new InvalidOperationException("la charge de l'ultime n'est pas vide " + quand + " : " + controle.Automate.ChargeDeLUltime);
        }

        // La taille de l'éclat d'une ligne, sous la taille maximale des effets.
        static float TailleDeLEclat(ReglagesDuHeros r, ImpactDUnCoup ligne) => Mathf.Min(ligne.tailleDeLEclat, r.tailleMaximaleDesEffets);

        // Le geste d'avant se finit, par petits pas, jusqu'au repos ; l'arrêt sur image et l'éclat d'avant s'éteignent en route.
        static void FinirLeGeste(ControleDuHeros controle)
        {
            for (int i = 0; i < PAS_MAXIMAL && controle.Automate.Etat != EtatDuHeros.Libre; i++) controle.Avancer(PAS_DE_FIN_S);
            if (controle.Automate.Etat != EtatDuHeros.Libre) throw new InvalidOperationException("le geste d'avant ne se finit pas : " + controle.Automate.Etat);
            for (int i = 0; i < PAS_MAXIMAL && controle.eclat != null && controle.eclat.enabled; i++) controle.Avancer(PAS_DE_FIN_S);
            if (controle.eclat != null && controle.eclat.enabled) throw new InvalidOperationException("l'éclat d'avant ne s'éteint pas");
        }

        // L'ultime chargé à plein.
        static void Recharger(ControleDuHeros controle)
        {
            for (int i = 0; i < controle.reglages.chargeMaximaleDeLUltime; i++) controle.Automate.Charger();
            if (!controle.Automate.UltimePret) throw new InvalidOperationException("l'ultime n'est pas prêt, sa jauge pleine");
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
