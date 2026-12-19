using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using E = Larsen.Captures.ScenarioEnnemisEncaissent;

namespace Larsen.Captures
{
    // Les ennemis sur leur squelette (groupe « ennemis-animes » : `-larsenScenario ennemis-animes`), onze photos dans
    // l'ordre de leur nom, vues sous l'angle de la caméra du jeu, les ennemis à droite du panneau des commandes. Chacune
    // range ce que la précédente a fabriqué et remet le héros où la première l'a trouvé :
    //   - « a-pillard-fin-d-annonce », « b-archer-fin-d-annonce », « c-porte-bouclier-fin-d-annonce » : l'ennemi, éveillé à
    //     portée du héros, annonce son coup ; l'horloge est à `PART_DE_LA_FIN` du chemin entre le début de l'annonce et le
    //     départ du coup (la frappe, ou, pour l'archer, le départ de son tir) : sa zone est presque pleine, son corps joue
    //     `annonce` dans la plage de sa montée (de son « depuis » à son repère), près du repère, et rien n'est parti.
    //   - « a2-pillard-coup-abattu » : comme la hache du porte-bouclier plus bas, le coup du pillard abattu dans le vide.
    //   - « d-archer-tir-parti » : l'horloge est entre le départ du tir et la frappe : le tir est parti, le corps joue le
    //     reste de son annonce, la main au carquois, et aucun coup n'est résolu.
    //   - « e-porte-bouclier-hache-tombee » : le héros sort de la zone, l'horloge passe la frappe : le coup se résout dans
    //     le vide, le porte-bouclier récupère, et son corps tient la dernière pose de son annonce.
    //   - « f-pillard-projete » : un coup fort met le pillard à terre ; il glisse, et l'horloge est à mi-chemin de son
    //     relevé : son corps joue `projection`.
    //   - « g-pillard-etourdi » : le pillard, étourdi en pleine annonce, joue `etourdi`, à mi-étourdissement.
    //   - « h-corps-a-terre » : l'archer abattu, réglé « non » pour l'éclatement, a glissé, sa chute jouée en entier : son
    //     corps à terre tient la dernière pose de `chute`, avant d'être retiré. Le pillard, lui, éclate en tombant
    //     (groupe « coup-porte »).
    //   - « i-vague-autour-du-heros » : deux ennemis de chacun des trois types, posés en arc hors de leur portée,
    //     marchent vers le héros, chacun d'une autre distance : chacun est à un autre moment de sa marche.
    //   - « j-pillards-en-marche » : quatre pillards de même, la marche de leur corps telle que leur vitesse la joue.
    // Chaque photo exige que chaque ennemi mène son squelette, que son corps se voie, et qu'il joue le geste attendu. Le
    // temps du jeu est arrêté, l'horloge audio figée là où le scénario la pose (`ScenarioEnnemisEncaissent`) : un
    // déplacement se fait à la main, par pas de jeu, sans que le morceau avance.
    static class ScenarioEnnemisAnimes
    {
        const string PILLARD = "contact";
        const string ARCHER = "tireur";
        const string PORTE_BOUCLIER = "lourd";
        // La part du chemin entre le début de l'annonce et le départ du coup où se prend la photo de fin d'annonce, et la
        // part du repère où l'animation doit au moins être alors.
        const double PART_DE_LA_FIN = 0.9;
        const double PART_DU_REPERE = 0.8;
        // La part du chemin entre le départ du tir et la frappe où se prend la photo du tir parti.
        const double PART_APRES_LE_DEPART = 0.8;
        // La part de la récupération, de l'étourdissement et du temps à terre où se prend la photo.
        internal const double MILIEU = 0.5;
        // s : la chute est jouée en entier quand l'horloge a passé sa durée de cela.
        const double APRES_LA_CHUTE_S = 0.1;
        // m : le héros sort de la zone du porte-bouclier de cela au-delà de son bord.
        const float HORS_DE_LA_ZONE_M = 1.5f;
        // La vague : chaque ennemi se pose à sa portée de déclenchement plus `HORS_DE_PORTEE_M`, sur un arc de
        // `ARC_DE_LA_VAGUE_DEG` degrés à droite du héros ; il marche `PAS_DE_MARCHE_MIN` pas de jeu, plus
        // `PAS_DE_MARCHE_EN_PLUS` par rang, pour qu'aucun ne soit au même moment de sa marche.
        const float HORS_DE_PORTEE_M = 2f;
        const float ARC_DE_LA_VAGUE_DEG = 140f;
        const int PAS_DE_MARCHE_MIN = 4;
        const int PAS_DE_MARCHE_EN_PLUS = 3;
        static readonly string[] VAGUE = { PILLARD, ARCHER, PORTE_BOUCLIER, PILLARD, ARCHER, PORTE_BOUCLIER };
        static readonly string[] PILLARDS_EN_MARCHE = { PILLARD, PILLARD, PILLARD, PILLARD };

        // Où se tenait le héros quand la première photo a commencé.
        static Vector3? depart;

        internal sealed class Scene
        {
            public CatalogueDesEnnemis catalogue;
            public ControleDuHeros controle;
            public HorlogeDuMorceau horloge;
            public E.HorlogeFigee temps;
        }

        // Range la photo d'avant, arrête le temps du jeu, remet le héros à sa place et fige l'horloge.
        internal static Scene Commencer()
        {
            E.Ranger();
            Time.timeScale = 0f;
            var scene = new Scene
            {
                catalogue = E.Catalogue(),
                controle = E.Retrouver<ControleDuHeros>(),
                horloge = E.Retrouver<HorlogeDuMorceau>(),
            };
            if (depart == null) depart = scene.controle.transform.position;
            scene.controle.Relever(depart.Value, scene.controle.transform.rotation);
            Physics.SyncTransforms();
            scene.temps = new E.HorlogeFigee(scene.horloge);
            return scene;
        }

        [ScenarioDeCapture("ennemis-animes", "a-pillard-fin-d-annonce")]
        static IEnumerator PillardFinDAnnonce(Camera camera) => FinDAnnonce(camera, PILLARD, "le pillard");

        [ScenarioDeCapture("ennemis-animes", "b-archer-fin-d-annonce")]
        static IEnumerator ArcherFinDAnnonce(Camera camera) => FinDAnnonce(camera, ARCHER, "l'archer");

        [ScenarioDeCapture("ennemis-animes", "c-porte-bouclier-fin-d-annonce")]
        static IEnumerator PorteBouclierFinDAnnonce(Camera camera) => FinDAnnonce(camera, PORTE_BOUCLIER, "le porte-bouclier");

        static IEnumerator FinDAnnonce(Camera camera, string type, string nom)
        {
            var s = Commencer();
            var ennemi = E.PoserAPortee(s.catalogue, type, s.controle, s.horloge, E.DroiteDeLaCamera(camera));
            var pasDeLAnnonce = Annoncer(s, ennemi, nom);
            while (pasDeLAnnonce.MoveNext()) yield return pasDeLAnnonce.Current;
            var attaque = ennemi.Automate.Attaque;
            double departDuCoup = TempsDuDepart(ennemi);
            s.temps.Aller(attaque.Debut + (departDuCoup - attaque.Debut) * PART_DE_LA_FIN);
            var pasDeLaPhoto = Photographier(camera, s, ennemi, ZoneDe(ennemi));
            while (pasDeLaPhoto.MoveNext()) yield return pasDeLaPhoto.Current;

            ExigerLeGeste(ennemi, EtatDeLEnnemi.Annonce, AnimationDeLEnnemi.ANNONCE, nom);
            var animation = GestesDe(ennemi).Animation;
            // Dans la plage de sa montée, de son départ à son repère, et à `PART_DU_REPERE` de cette montée au moins.
            double depuis = animation.DepartDeLAnnonce;
            E.Exiger(animation.Instant >= depuis + (animation.RepereDeLAnnonce - depuis) * PART_DU_REPERE && animation.Instant <= animation.RepereDeLAnnonce,
                nom + " n'est pas près du repère de son annonce : " + animation.Instant + " s pour une montée de " + depuis + " s à " + animation.RepereDeLAnnonce + " s");
            E.Exiger(ennemi.Zone != null && ennemi.Zone.Visible, "la zone de " + nom + " ne se voit pas");
            E.Exiger(!ennemi.Automate.TirParti && ennemi.CoupsResolus == 0, "le coup de " + nom + " est parti avant la photo");
            VerifierLaPhoto(camera, s, ennemi, ZoneDe(ennemi));
        }

        [ScenarioDeCapture("ennemis-animes", "d-archer-tir-parti")]
        static IEnumerator ArcherTirParti(Camera camera)
        {
            const string nom = "l'archer";
            var s = Commencer();
            var ennemi = E.PoserAPortee(s.catalogue, ARCHER, s.controle, s.horloge, E.DroiteDeLaCamera(camera));
            var pasDeLAnnonce = Annoncer(s, ennemi, nom);
            while (pasDeLAnnonce.MoveNext()) yield return pasDeLAnnonce.Current;
            var attaque = ennemi.Automate.Attaque;
            double departDuTir = TempsDuDepart(ennemi);
            E.Exiger(departDuTir < attaque.Frappe, nom + " ne tire pas : son coup part à sa frappe");
            s.temps.Aller(departDuTir + (attaque.Frappe - departDuTir) * PART_APRES_LE_DEPART);
            var pasDeLaPhoto = Photographier(camera, s, ennemi, ZoneDe(ennemi));
            while (pasDeLaPhoto.MoveNext()) yield return pasDeLaPhoto.Current;

            ExigerLeGeste(ennemi, EtatDeLEnnemi.Annonce, AnimationDeLEnnemi.ANNONCE, nom);
            var animation = GestesDe(ennemi).Animation;
            E.Exiger(ennemi.Automate.TirParti, "le tir de " + nom + " n'est pas parti");
            E.Exiger(animation.Instant > animation.RepereDeLAnnonce, nom + " n'a pas passé le repère de son annonce après le départ : " + animation.Instant + " s pour un repère à " + animation.RepereDeLAnnonce + " s");
            E.Exiger(ennemi.CoupsResolus == 0, "le tir de " + nom + " a frappé avant la photo");
            VerifierLaPhoto(camera, s, ennemi, ZoneDe(ennemi));
        }

        [ScenarioDeCapture("ennemis-animes", "a2-pillard-coup-abattu")]
        static IEnumerator PillardCoupAbattu(Camera camera) => CoupAbattu(camera, PILLARD, "le pillard");

        [ScenarioDeCapture("ennemis-animes", "e-porte-bouclier-hache-tombee")]
        static IEnumerator PorteBouclierHacheTombee(Camera camera) => CoupAbattu(camera, PORTE_BOUCLIER, "le porte-bouclier");

        // Le héros sort de la zone, l'horloge passe la frappe : le coup se résout dans le vide, l'ennemi récupère, et son
        // corps a passé le repère de son annonce, l'arme abattue.
        static IEnumerator CoupAbattu(Camera camera, string type, string nom)
        {
            var s = Commencer();
            var ennemi = E.PoserAPortee(s.catalogue, type, s.controle, s.horloge, E.DroiteDeLaCamera(camera));
            var pasDeLAnnonce = Annoncer(s, ennemi, nom);
            while (pasDeLAnnonce.MoveNext()) yield return pasDeLAnnonce.Current;
            var attaque = ennemi.Automate.Attaque;

            // Le héros sort de la zone, vers le haut de la photo, avant que l'horloge passe la frappe.
            var centre = new Vector3(attaque.Centre.x, 0, attaque.Centre.y);
            var hors = centre + E.HautDeLaCamera(camera) * (attaque.Rayon + s.controle.Corps.radius + HORS_DE_LA_ZONE_M);
            s.controle.Relever(new Vector3(hors.x, s.controle.transform.position.y, hors.z), s.controle.transform.rotation);
            Physics.SyncTransforms();
            int vies = s.controle.PointsDeVie;
            s.temps.Aller(attaque.Frappe + ennemi.reglages.tempsDeRecuperation * MILIEU);
            var pasDeLaPhoto = Photographier(camera, s, ennemi, new Vector3[0]);
            while (pasDeLaPhoto.MoveNext()) yield return pasDeLaPhoto.Current;

            ExigerLeGeste(ennemi, EtatDeLEnnemi.Recuperation, AnimationDeLEnnemi.ANNONCE, nom);
            var animation = GestesDe(ennemi).Animation;
            var duree = GestesDe(ennemi).CorpsDuType.Durees()[AnimationDeLEnnemi.ANNONCE];
            E.Exiger(animation.Instant >= animation.RepereDeLAnnonce, nom + " n'est pas au bout de son annonce en récupération : " + animation.Instant + " s, pour un repère à " + animation.RepereDeLAnnonce + " s et une animation de " + duree + " s");
            E.Exiger(ennemi.CoupsResolus == 1, "le coup de " + nom + " n'est pas résolu une fois : " + ennemi.CoupsResolus);
            E.Exiger(s.controle.PointsDeVie == vies, "le coup de " + nom + " a touché le héros sorti de sa zone");
            VerifierLaPhoto(camera, s, ennemi, new Vector3[0]);
        }

        [ScenarioDeCapture("ennemis-animes", "f-pillard-projete")]
        static IEnumerator PillardProjete(Camera camera)
        {
            const string nom = "le pillard";
            var s = Commencer();
            var ennemi = E.PoserAPortee(s.catalogue, PILLARD, s.controle, s.horloge, E.DroiteDeLaCamera(camera));
            var pasDeLAnnonce = Annoncer(s, ennemi, nom);
            while (pasDeLAnnonce.MoveNext()) yield return pasDeLAnnonce.Current;
            var attaque = ennemi.Automate.Attaque;
            s.temps.Aller((attaque.Debut + attaque.Frappe) / 2.0);
            yield return null;

            var depuis = ennemi.transform.position;
            var sens = E.Frapper(s.controle, ennemi, E.DEGATS_D_UN_COUP);
            yield return null;
            E.Glisser(ennemi, depuis, sens, ennemi.reglages.distanceDuCoupFort, nom);
            double coup = s.temps.Instant;
            E.Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.ATerre, nom + " n'est pas à terre après le coup fort : " + ennemi.Automate.Etat);
            s.temps.Aller(TempsDeLInstant(s, coup + (ennemi.Automate.InstantDuRelever - coup) * MILIEU));
            var pasDeLaPhoto = Photographier(camera, s, ennemi, new[] { depuis });
            while (pasDeLaPhoto.MoveNext()) yield return pasDeLaPhoto.Current;

            ExigerLeGeste(ennemi, EtatDeLEnnemi.ATerre, AnimationDeLEnnemi.PROJECTION, nom);
            E.Exiger(GestesDe(ennemi).Ecart > E.ECART_MINIMAL_DE_LA_POSE_M, "la projection de " + nom + " n'a pas quitté le repos : écart de " + GestesDe(ennemi).Ecart + " m");
            E.Exiger(ennemi.CoupsResolus == 0, nom + " a résolu un coup malgré sa projection");
            VerifierLaPhoto(camera, s, ennemi, new[] { depuis });
        }

        [ScenarioDeCapture("ennemis-animes", "g-pillard-etourdi")]
        static IEnumerator PillardEtourdi(Camera camera)
        {
            const string nom = "le pillard";
            var s = Commencer();
            var ennemi = E.PoserAPortee(s.catalogue, PILLARD, s.controle, s.horloge, E.DroiteDeLaCamera(camera));
            var pasDeLAnnonce = Annoncer(s, ennemi, nom);
            while (pasDeLAnnonce.MoveNext()) yield return pasDeLAnnonce.Current;
            var attaque = ennemi.Automate.Attaque;
            double miAnnonce = (attaque.Debut + attaque.Frappe) / 2.0;
            s.temps.Aller(miAnnonce);
            yield return null;

            // Son coup lui est renvoyé : il reste étourdi `tempsDEtourdissement` temps après le dernier temps atteint.
            var h = s.horloge.Horloge;
            long echantillons = s.horloge.EchantillonsJoues;
            long fin = h.TempsEnCours(echantillons) + ennemi.reglages.tempsDEtourdissement;
            ennemi.Automate.Etourdir(h, echantillons);
            yield return null;
            s.temps.Aller(miAnnonce + (fin - miAnnonce) * MILIEU);
            var pasDeLaPhoto = Photographier(camera, s, ennemi, new Vector3[0]);
            while (pasDeLaPhoto.MoveNext()) yield return pasDeLaPhoto.Current;

            ExigerLeGeste(ennemi, EtatDeLEnnemi.Etourdi, AnimationDeLEnnemi.ETOURDI, nom);
            E.Exiger(!ennemi.Zone.Visible, "la zone de " + nom + " se voit encore pendant son étourdissement");
            E.Exiger(ennemi.CoupsResolus == 0, nom + " a résolu un coup malgré son étourdissement");
            VerifierLaPhoto(camera, s, ennemi, new Vector3[0]);
        }

        [ScenarioDeCapture("ennemis-animes", "h-corps-a-terre")]
        static IEnumerator CorpsATerre(Camera camera)
        {
            const string nom = "l'archer";
            var s = Commencer();
            var ennemi = E.PoserAPortee(s.catalogue, ARCHER, s.controle, s.horloge, E.DroiteDeLaCamera(camera));
            var pasDeLAnnonce = Annoncer(s, ennemi, nom);
            while (pasDeLAnnonce.MoveNext()) yield return pasDeLAnnonce.Current;
            var attaque = ennemi.Automate.Attaque;
            s.temps.Aller((attaque.Debut + attaque.Frappe) / 2.0);
            yield return null;

            var depuis = ennemi.transform.position;
            var sens = E.Frapper(s.controle, ennemi, ennemi.reglages.pointsDeVie);
            E.Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Tombe, "le coup fort n'abat pas " + nom + " : " + ennemi.Automate.Etat);
            yield return null;
            E.Glisser(ennemi, depuis, sens, ennemi.reglages.distanceDuCoupFort, nom);
            double coup = s.temps.Instant;
            double chuteJouee = coup + GestesDe(ennemi).CorpsDuType.Durees()[AnimationDeLEnnemi.CHUTE] + APRES_LA_CHUTE_S;
            E.Exiger(chuteJouee < ennemi.Automate.InstantDuCorpsRetire, "le corps de " + nom + " est retiré avant la fin de sa chute : à " + ennemi.Automate.InstantDuCorpsRetire + " s, la chute jouée à " + chuteJouee + " s");
            s.temps.Aller(TempsDeLInstant(s, chuteJouee));
            var pasDeLaPhoto = Photographier(camera, s, ennemi, new[] { depuis });
            while (pasDeLaPhoto.MoveNext()) yield return pasDeLaPhoto.Current;

            ExigerLeGeste(ennemi, EtatDeLEnnemi.Tombe, AnimationDeLEnnemi.CHUTE, nom);
            E.Exiger(ennemi.Automate.CorpsATerre(s.temps.Instant), "le corps de " + nom + " n'est plus à terre à la photo");
            E.Exiger(!ennemi.Touchable, "le corps de " + nom + " se laisse encore toucher");
            var animation = GestesDe(ennemi).Animation;
            E.Exiger(animation.Instant >= GestesDe(ennemi).CorpsDuType.Durees()[AnimationDeLEnnemi.CHUTE] - APRES_LA_CHUTE_S,
                "la chute de " + nom + " n'est pas jouée en entier : " + animation.Instant + " s");
            VerifierLaPhoto(camera, s, ennemi, new[] { depuis });
        }

        [ScenarioDeCapture("ennemis-animes", "i-vague-autour-du-heros")]
        static IEnumerator VagueAutourDuHeros(Camera camera) => Vague(camera, VAGUE);

        // La marche des pillards : quatre, chacun à un autre moment de sa marche, qui court au pas que la vitesse
        // d'approche du type lui donne.
        [ScenarioDeCapture("ennemis-animes", "j-pillards-en-marche")]
        static IEnumerator PillardsEnMarche(Camera camera) => Vague(camera, PILLARDS_EN_MARCHE);

        // Les ennemis des types `types`, posés en arc hors de leur portée, marchent vers le héros, chacun d'une autre
        // distance : deux ennemis d'un même type sont à deux moments différents de leur marche.
        static IEnumerator Vague(Camera camera, string[] types)
        {
            var s = Commencer();
            s.temps.Aller(E.TEMPS_DE_LA_DECISION + MILIEU);
            var droite = E.DroiteDeLaCamera(camera);
            var ici = E.Horizontal(s.controle.transform.position);
            var vague = new List<ControleDeLEnnemi>();
            for (int i = 0; i < types.Length; i++)
            {
                var reglages = s.catalogue.Trouver(types[i]);
                E.Exiger(reglages != null, "le catalogue ne connaît pas le type « " + types[i] + " »");
                float angle = -ARC_DE_LA_VAGUE_DEG / 2f + ARC_DE_LA_VAGUE_DEG * i / (types.Length - 1);
                var direction = Quaternion.AngleAxis(angle, Vector3.up) * droite;
                var auSol = ici + direction * (reglages.porteeDeDeclenchement + HORS_DE_PORTEE_M);
                var ennemi = s.catalogue.Fabriquer(reglages, auSol, s.controle, s.horloge, -direction);
                E.AjouterAuxFabriques(ennemi);
                ennemi.Automate.Eveiller();
                vague.Add(ennemi);
            }
            Physics.SyncTransforms();
            yield return null;

            // Chacun marche vers le héros, d'un autre nombre de pas : l'horloge ne bouge pas, la marche suit la distance.
            for (int i = 0; i < vague.Count; i++)
                for (int pas = 0; pas < PAS_DE_MARCHE_MIN + PAS_DE_MARCHE_EN_PLUS * i; pas++)
                    vague[i].Avancer(E.PAS_DU_JEU_S);
            Physics.SyncTransforms();
            for (int i = 0; i < E.IMAGES_DE_POSE; i++)
                yield return null;
            var places = vague.Select(e => e.transform.position).ToArray();
            var coins = vague.SelectMany(CoinsDuCorps).ToArray();
            E.Cadrer(camera, s.controle, (ici + places.Aggregate(Vector3.zero, (a, b) => a + b) / places.Length) / 2f, coins, new[] { s.controle.transform.position });
            for (int i = 0; i < E.IMAGES_DE_POSE; i++)
                yield return null;

            var instants = new List<double>();
            foreach (var ennemi in vague)
            {
                string nom = "le " + ennemi.reglages.type;
                ExigerLeGeste(ennemi, EtatDeLEnnemi.Approche, AnimationDeLEnnemi.MARCHE, nom);
                instants.Add(GestesDe(ennemi).Animation.Instant);
            }
            foreach (var type in types.Distinct())
            {
                var duType = vague.Select((e, i) => (e, i)).Where(p => p.e.reglages.type == type).Select(p => instants[p.i]).ToArray();
                E.Exiger(duType.Length >= 2 && duType.Distinct().Count() == duType.Length, "des « " + type + " » de la vague sont au même moment de leur marche : " + string.Join(", ", duType));
            }
            E.VerifierLeCadre(camera, s.controle, vague.SelectMany(CoinsDuCorps).ToArray(), new[] { s.controle.transform.position });
        }

        // La capture mène un scénario image par image, sans déplier un énumérateur qu'il rend : chaque sous-pas
        // (`Annoncer`, `Photographier`) se déroule dans le scénario, image après image.

        // L'ennemi décide son attaque au milieu du temps de la décision : il doit annoncer.
        internal static IEnumerator Annoncer(Scene s, ControleDeLEnnemi ennemi, string nom)
        {
            s.temps.Aller(E.TEMPS_DE_LA_DECISION + MILIEU);
            yield return null;
            E.Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Annonce, nom + " n'annonce pas son coup : " + ennemi.Automate.Etat);
            E.Exiger(GestesDe(ennemi).MeneUnSquelette, nom + " ne mène pas son squelette : la photo ne montrerait que son habit");
        }

        // Le temps du départ du coup : la frappe, ou, pour un tir, `avanceDuDepart` temps plus tôt.
        static double TempsDuDepart(ControleDeLEnnemi ennemi) => ennemi.Automate.Attaque.Frappe - ennemi.reglages.avanceDuDepart;

        // Le temps du morceau, avec sa part, où tombe `instant` : entre les deux temps de la carte qui l'encadrent.
        internal static double TempsDeLInstant(Scene s, double instant)
        {
            var carte = s.horloge.Horloge.Carte;
            long temps = carte.DernierTempsAtteint(instant);
            double debut = carte.InstantDuTemps(temps);
            double fin = carte.InstantDuTemps(temps + 1);
            return temps + (instant - debut) / (fin - debut);
        }

        // Les bords de la zone de l'ennemi au sol, pour que la photo la montre avec lui ; aucun pour un tir, dont le trait
        // va de lui au héros.
        internal static Vector3[] ZoneDe(ControleDeLEnnemi ennemi)
        {
            var attaque = ennemi.Automate.Attaque;
            var centre = new Vector3(attaque.Centre.x, 0, attaque.Centre.y);
            if (attaque.EstUnTir || attaque.Rayon <= 0) return new[] { centre };
            return new[] { centre, centre + Vector3.right * attaque.Rayon, centre - Vector3.right * attaque.Rayon, centre + Vector3.forward * attaque.Rayon, centre - Vector3.forward * attaque.Rayon };
        }

        // Laisse le corps prendre sa pose, cadre l'ennemi (les coins de son corps à droite du panneau des commandes), le
        // héros et les points `autour`, puis laisse les gestes se poser de nouveau.
        internal static IEnumerator Photographier(Camera camera, Scene s, ControleDeLEnnemi ennemi, Vector3[] autour)
        {
            for (int i = 0; i < E.IMAGES_DE_POSE; i++)
                yield return null;
            var ou = ennemi.transform.position;
            E.Cadrer(camera, s.controle, (ou + s.controle.transform.position) / 2f, CoinsDuCorps(ennemi), autour.Append(s.controle.transform.position).ToArray());
            for (int i = 0; i < E.IMAGES_DE_POSE; i++)
                yield return null;
        }

        // Le corps posé a des rendus allumés, et chaque coin de son enveloppe est à droite du panneau des commandes, dans
        // la photo, avec le héros et les points `autour`.
        internal static void VerifierLaPhoto(Camera camera, Scene s, ControleDeLEnnemi ennemi, Vector3[] autour) =>
            E.VerifierLeCadre(camera, s.controle, CoinsDuCorps(ennemi), autour.Append(s.controle.transform.position).ToArray());

        // Les huit coins de l'enveloppe du corps posé de l'ennemi ; refusé s'il n'a aucun rendu allumé.
        internal static Vector3[] CoinsDuCorps(ControleDeLEnnemi ennemi)
        {
            var b = ScenarioCorps.EnveloppeDeLEnnemi(GestesDe(ennemi));
            var coins = new List<Vector3>();
            foreach (var x in new[] { b.min.x, b.max.x })
                foreach (var y in new[] { b.min.y, b.max.y })
                    foreach (var z in new[] { b.min.z, b.max.z })
                        coins.Add(new Vector3(x, y, z));
            return coins.ToArray();
        }

        internal static GestesDeLEnnemi GestesDe(ControleDeLEnnemi ennemi) => E.GestesDe(ennemi);

        internal static void ExigerLeGeste(ControleDeLEnnemi ennemi, EtatDeLEnnemi etat, string geste, string nom)
        {
            var gestes = GestesDe(ennemi);
            E.Exiger(gestes.MeneUnSquelette && gestes.Animation != null && gestes.CorpsPose != null, nom + " ne mène pas son squelette");
            E.Exiger(ennemi.Automate.Etat == etat, nom + " n'est pas dans l'état attendu : " + ennemi.Automate.Etat + " pour " + etat);
            E.Exiger(gestes.Animation.Geste == geste, nom + " ne joue pas « " + geste + " » : il joue « " + gestes.Animation.Geste + " »");
            E.Exiger(!gestes.Animation.EnFondu, nom + " est encore dans un fondu à la photo : " + string.Join(", ", gestes.Animation.Places.Select(p => p.geste + " à " + p.instant + " s, poids " + p.poids)) + " ; horloge à " + ennemi.horloge.Horloge.Instant(ennemi.horloge.EchantillonsJoues) + " s");
        }
    }
}
