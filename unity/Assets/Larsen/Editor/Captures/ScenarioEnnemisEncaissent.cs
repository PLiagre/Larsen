using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Ce que le coup du héros fait aux ennemis (groupe « ennemis-encaissent » : `-larsenScenario ennemis-encaissent`),
    // trois photos dans l'ordre de leur nom ; chacune range ce que la précédente a fabriqué :
    //   - « 1-pillard-projete » : le pillard (`contact`), éveillé, annonce son coup à portée du héros, sa zone à moitié
    //     remplie ; le héros le frappe d'un coup fort. Il est à terre, projeté de sa distance de coup fort dans le sens du
    //     coup, sa zone effacée, aucun coup résolu, et sa pose de chute a quitté le repos.
    //   - « 2-porte-bouclier-recule » : le porte-bouclier (`lourd`) annonce son coup à portée ; un coup fort le fait
    //     reculer de sa distance de coup fort sans le mettre à terre : il reste en annonce, sa zone reste où elle était et
    //     continue de se remplir, aucun coup n'est résolu.
    //   - « 3-corps-et-vague-suivante » : la salle de la scène joue un fichier de deux vagues écrit ici. Le seul ennemi de
    //     la première vague est abattu d'un coup fort : son corps glisse puis reste à terre, visible, intouchable, sa pose
    //     de chute prise (sur son squelette, sa chute jouée en entier) ; la seconde vague est entrée, ses ennemis restants
    //     à zéro, et se voit avec le corps.
    // L'horloge audio est figée là où le scénario la pose, et le temps du jeu est arrêté : les zones et les poses, qui ne
    // lisent que l'horloge, ne dépendent pas de la cadence de la capture. Le déplacement d'un coup se compte en secondes de
    // jeu : le scénario fait avancer l'ennemi à la main, par pas fixes, sans toucher à l'horloge audio, pour que la
    // projection se fasse sans que le temps du morceau passe. Chaque photo cadre ses ennemis à droite du panneau des
    // commandes, qui occupe le bas gauche de l'écran.
    static class ScenarioEnnemisEncaissent
    {
        const string CHEMIN_DU_CATALOGUE = "Assets/Larsen/Ennemis/CatalogueDesEnnemis.asset";
        const string TYPE_DU_PILLARD = "contact";
        const string TYPE_DU_PORTE_BOUCLIER = "lourd";
        internal const int IMAGES_DE_POSE = 10;
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel l'ennemi décide son attaque.
        internal const int TEMPS_DE_LA_DECISION = 8;
        // Un ennemi de mêlée se pose à cette part de sa portée de déclenchement.
        internal const float PART_DE_LA_PORTEE = 0.8f;
        // Les points de vie que le coup du héros retire quand il ne doit pas abattre l'ennemi.
        internal const float DEGATS_D_UN_COUP = 1f;
        // Le pas, en secondes de jeu, dont le scénario fait avancer un ennemi qui glisse, et le nombre de pas au-delà duquel
        // le déplacement est tenu pour sans fin.
        internal const float PAS_DU_JEU_S = 0.02f;
        const int PAS_MAXIMAL = 200;
        // m : l'écart toléré entre le déplacement fait et celui que les réglages promettent.
        const float TOLERANCE_DU_DEPLACEMENT_M = 0.05f;
        // m : la pose de chute a quitté le repos quand le point de l'enveloppe qui bouge le plus s'est éloigné de cela.
        internal const float ECART_MINIMAL_DE_LA_POSE_M = 0.05f;
        // temps : l'horloge va jusqu'à la fin de la chute, plus cette marge ; elle ne doit pas atteindre le relevé ni le
        // retrait du corps.
        internal const double MARGE_DE_LA_CHUTE = 0.25;
        // Le porte-bouclier recule en annonce : avant le coup, la zone est à cette part de son remplissage, et après le
        // recul à celle-ci.
        const double PART_AVANT_LE_COUP = 0.3;
        const double PART_APRES_LE_RECUL = 0.6;
        // Où le second ennemi de la vague se pose, par rapport au héros : à droite et vers le haut de la photo, hors de sa
        // portée de déclenchement pour qu'il n'annonce rien.
        const float SECOND_A_DROITE_M = 3f;
        const float SECOND_EN_HAUT_M = 3.5f;
        // La salle jouée : le premier ennemi entre à l'ouverture, le second dès qu'il n'en reste aucun.
        const string FICHIER_DE_LA_SALLE = "vague apres 0 : contact\nvague apres 64 restants 0 : lourd\n";
        // Le cadrage : la caméra recule le long de son axe de visée à partir du minimum, d'un pas à la fois, jusqu'à ce que
        // tout se voie ; le centre de la scène tombe à cette part de la largeur de la photo, pour laisser le bas gauche au
        // panneau des commandes.
        const float RECUL_MINIMAL_M = 10f;
        const float RECUL_MAXIMAL_M = 40f;
        const float PAS_DU_RECUL_M = 1f;
        const float X_DU_CENTRE = 0.6f;
        // Part de la photo laissée libre au bord, et au-delà du panneau des commandes.
        const float MARGE_DE_LA_PHOTO = 0.05f;
        const float TOLERANCE_DE_LA_ZONE_M = 0.01f;

        // L'horloge audio que le scénario pose où il veut : le morceau part dessus, muet, et le temps `temps` du morceau
        // est l'instant où elle le met.
        internal sealed class HorlogeFigee : ISourceAudio
        {
            readonly HorlogeDuMorceau horloge;
            readonly double duree;

            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;

            // La durée d'un temps du morceau, en secondes.
            public double DureeDUnTemps => duree;

            public HorlogeFigee(HorlogeDuMorceau horloge)
            {
                this.horloge = horloge;
                TempsDsp = 1;
                horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
                if (!horloge.Demarrer(this)) throw new InvalidOperationException("le morceau ne part pas");
                horloge.Taire();
                duree = 60.0 / horloge.reglages.tempo;
            }

            // Pose l'horloge sur le temps `temps` du morceau (un temps entier est le début de ce temps).
            public void Aller(double temps) => TempsDsp = horloge.Depart + temps * duree;

            // L'instant du morceau, en secondes, que l'horloge dit joué.
            public double Instant => horloge.Horloge.Instant(horloge.EchantillonsJoues);
        }

        static readonly List<ControleDeLEnnemi> fabriques = new List<ControleDeLEnnemi>();

        internal static CatalogueDesEnnemis Catalogue()
        {
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(CHEMIN_DU_CATALOGUE);
            if (catalogue == null) throw new InvalidOperationException("le catalogue des ennemis n'est pas à " + CHEMIN_DU_CATALOGUE);
            var fautes = catalogue.Fautes();
            if (fautes.Count > 0) throw new InvalidOperationException("le catalogue des ennemis est incomplet :\n" + string.Join("\n", fautes));
            return catalogue;
        }

        // Compte `ennemi` parmi ceux que le prochain rangement retire.
        internal static void AjouterAuxFabriques(ControleDeLEnnemi ennemi) => fabriques.Add(ennemi);

        // Range les ennemis qu'un scénario précédent a fabriqués.
        internal static void Ranger()
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            foreach (var ennemi in fabriques)
                if (ennemi != null) Object.Destroy(ennemi.gameObject);
            fabriques.Clear();
        }

        [ScenarioDeCapture("ennemis-encaissent", "1-pillard-projete")]
        static IEnumerator PillardProjete(Camera camera)
        {
            Ranger();
            Time.timeScale = 0f;
            var catalogue = Catalogue();
            var controle = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var temps = new HorlogeFigee(horloge);
            var ennemi = PoserAPortee(catalogue, TYPE_DU_PILLARD, controle, horloge, DroiteDeLaCamera(camera));

            // Le pillard décide au milieu d'un temps, puis la photo se prend à mi-annonce : sa zone est à moitié remplie
            // quand le coup tombe.
            temps.Aller(TEMPS_DE_LA_DECISION + 0.5);
            yield return null;
            Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Annonce, "le pillard n'annonce pas son coup : " + ennemi.Automate.Etat);
            var attaque = ennemi.Automate.Attaque;
            double miAnnonce = (attaque.Debut + attaque.Frappe) / 2.0;
            temps.Aller(miAnnonce);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Annonce, "le pillard n'est plus en annonce avant le coup : " + ennemi.Automate.Etat);
            Exiger(ennemi.Zone != null && ennemi.Zone.Visible, "la zone du pillard ne se voit pas avant le coup");
            Exiger(ennemi.CoupsResolus == 0, "le coup du pillard a frappé pendant l'annonce");

            var depuis = ennemi.transform.position;
            var sens = Frapper(controle, ennemi, DEGATS_D_UN_COUP);
            // L'image du coup passe l'horloge où elle est : la pose de chute note là son premier instant.
            yield return null;
            Glisser(ennemi, depuis, sens, ennemi.reglages.distanceDuCoupFort, "le pillard");
            var jusqua = ennemi.transform.position;

            var gestes = GestesDe(ennemi);
            Cadrer(camera, controle, (depuis + jusqua) / 2f, new[] { depuis, jusqua }, new[] { controle.transform.position });
            // L'horloge avance de la chute entière, et reste avant le relevé de l'ennemi.
            temps.Aller(miAnnonce + gestes.Reglages.tempsDeLaChuteDeLEnnemi + MARGE_DE_LA_CHUTE);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.ATerre, "le pillard n'est pas à terre : " + ennemi.Automate.Etat);
            Exiger(temps.Instant < ennemi.Automate.InstantDuRelever, "le pillard s'est relevé avant la photo : l'horloge est à " + temps.Instant + " s, le relevé à " + ennemi.Automate.InstantDuRelever + " s");
            Exiger(!ennemi.Zone.Visible, "la zone du pillard se voit encore à terre");
            Exiger(ennemi.CoupsResolus == 0, "le pillard a résolu un coup malgré sa chute");
            Exiger(gestes.Ecart > ECART_MINIMAL_DE_LA_POSE_M, "la pose de chute du pillard n'a pas quitté le repos : écart de " + gestes.Ecart + " m");
            VerifierLeCadre(camera, controle, new[] { depuis, jusqua }, new[] { controle.transform.position });
        }

        [ScenarioDeCapture("ennemis-encaissent", "2-porte-bouclier-recule")]
        static IEnumerator PorteBouclierRecule(Camera camera)
        {
            Ranger();
            Time.timeScale = 0f;
            var catalogue = Catalogue();
            var controle = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var temps = new HorlogeFigee(horloge);
            var ennemi = PoserAPortee(catalogue, TYPE_DU_PORTE_BOUCLIER, controle, horloge, DroiteDeLaCamera(camera));

            temps.Aller(TEMPS_DE_LA_DECISION + 0.5);
            yield return null;
            Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Annonce, "le porte-bouclier n'annonce pas son coup : " + ennemi.Automate.Etat);
            var attaque = ennemi.Automate.Attaque;
            double longueur = attaque.Frappe - attaque.Debut;
            double avantLeCoup = attaque.Debut + PART_AVANT_LE_COUP * longueur;
            double apresLeRecul = attaque.Debut + PART_APRES_LE_RECUL * longueur;
            temps.Aller(avantLeCoup);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Annonce, "le porte-bouclier n'est plus en annonce avant le coup : " + ennemi.Automate.Etat);
            Exiger(ennemi.Zone != null && ennemi.Zone.Visible, "la zone du porte-bouclier ne se voit pas avant le coup");
            float partAvant = ennemi.Automate.PartRemplie;
            Exiger(partAvant > 0 && partAvant < 1, "la zone du porte-bouclier est remplie à " + partAvant + " avant le coup, pas entre son début et sa frappe");
            var centre = attaque.Centre;

            var depuis = ennemi.transform.position;
            var sens = Frapper(controle, ennemi, DEGATS_D_UN_COUP);
            Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Annonce, "le coup fort a mis le porte-bouclier à terre ou l'a changé d'état : " + ennemi.Automate.Etat);
            yield return null;
            Glisser(ennemi, depuis, sens, ennemi.reglages.distanceDuCoupFort, "le porte-bouclier");
            var jusqua = ennemi.transform.position;

            // La zone, sa part remplie et ses bords se voient avec lui : le cadre les compte, et le héros qu'elle couvre.
            var droite = DroiteDeLaCamera(camera);
            var haut = HautDeLaCamera(camera);
            float rayon = attaque.Rayon;
            var centreAuSol = new Vector3(centre.x, 0, centre.y);
            var bordsDeLaZone = new[] { centreAuSol, centreAuSol + droite * rayon, centreAuSol - droite * rayon, centreAuSol + haut * rayon, centreAuSol - haut * rayon };
            var dansLaPhoto = bordsDeLaZone.Append(controle.transform.position).ToArray();
            Cadrer(camera, controle, (controle.transform.position + jusqua) / 2f, new[] { depuis, jusqua }, dansLaPhoto);
            temps.Aller(apresLeRecul);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Annonce, "le porte-bouclier n'est plus en annonce après son recul : " + ennemi.Automate.Etat);
            Exiger(ennemi.Zone.Visible, "la zone du porte-bouclier s'est effacée avec son recul");
            Exiger(temps.Instant < ennemi.Automate.Attaque.InstantDeLaFrappe, "l'horloge a passé la frappe du porte-bouclier : la photo ne montre pas l'annonce");
            Exiger(ennemi.Automate.PartRemplie > partAvant, "la zone du porte-bouclier ne se remplit plus après le recul : " + ennemi.Automate.PartRemplie + " pour " + partAvant + " avant");
            Exiger(Vector2.Distance(ennemi.Automate.Attaque.Centre, centre) < TOLERANCE_DE_LA_ZONE_M, "le centre de la zone a bougé avec le porte-bouclier : " + ennemi.Automate.Attaque.Centre + " pour " + centre);
            var zone = ennemi.Zone.transform.position;
            Exiger(Vector2.Distance(new Vector2(zone.x, zone.z), centre) < TOLERANCE_DE_LA_ZONE_M, "la zone dessinée a bougé avec le porte-bouclier : " + zone);
            Exiger(ennemi.CoupsResolus == 0, "le coup du porte-bouclier a frappé pendant la pose");
            VerifierLeCadre(camera, controle, new[] { depuis, jusqua }, dansLaPhoto);
        }

        [ScenarioDeCapture("ennemis-encaissent", "3-corps-et-vague-suivante")]
        static IEnumerator CorpsEtVagueSuivante(Camera camera)
        {
            Ranger();
            Time.timeScale = 0f;
            var controle = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var salle = Retrouver<ControleDeLaSalle>();
            var temps = new HorlogeFigee(horloge);

            // La salle de la scène joue le fichier du scénario, sans cercle : elle s'ouvre sur le temps qui suit le dernier
            // qu'elle a lu.
            var fichier = new TextAsset(FICHIER_DE_LA_SALLE) { name = "ennemis-encaissent" };
            bool lue = salle.Charger(fichier);
            Exiger(lue, "la salle du scénario est refusée : " + salle.Refus);
            Exiger(salle.NombreDeVagues == 2, "la salle du scénario n'a pas deux vagues : " + salle.NombreDeVagues);
            var departs = new List<Larsen.Coeur.DepartDeVague>();
            salle.UneVagueEstPartie += departs.Add;
            salle.Lancer();
            if (salle.TempsDOuverture < 0)
            {
                temps.Aller(0.5);
                yield return null;
            }
            Exiger(salle.Etat == EtatDeLaSalle.Combat && salle.TempsDOuverture >= 0, "la salle ne s'ouvre pas : " + salle.Etat);
            long ouverture = salle.TempsDOuverture;

            // La première vague entre sur le temps de l'ouverture : un seul ennemi, le pillard.
            temps.Aller(ouverture + 0.5);
            yield return null;
            Exiger(salle.VaguesParties == 1 && salle.EnnemisVivants == 1, "la première vague n'est pas entrée seule : " + salle.VaguesParties + " vague(s), " + salle.EnnemisVivants + " ennemi(s)");
            var premier = salle.Ennemis[0];
            Exiger(premier.reglages.type == TYPE_DU_PILLARD, "l'ennemi de la première vague est un « " + premier.reglages.type + " »");

            // Il se pose à portée du héros, à droite de la photo, et le héros l'abat d'un coup fort.
            var droite = DroiteDeLaCamera(camera);
            var haut = HautDeLaCamera(camera);
            var ici = controle.transform.position;
            Deplacer(premier, Horizontal(ici) + droite * (premier.reglages.porteeDeDeclenchement * PART_DE_LA_PORTEE));
            Physics.SyncTransforms();
            var depuis = premier.transform.position;
            var sens = Frapper(controle, premier, premier.reglages.pointsDeVie);
            Exiger(premier.Automate.Etat == EtatDeLEnnemi.Tombe, "le coup fort n'abat pas le pillard : " + premier.Automate.Etat);
            Exiger(salle.EnnemisVivants == 0, "le pillard abattu compte encore parmi les ennemis de la salle");

            // L'image suivante : la salle ne compte plus aucun ennemi, la seconde vague entre. La pose de chute note son
            // premier instant à l'image du coup.
            yield return null;
            Exiger(salle.VaguesParties == 2, "la seconde vague n'entre pas à l'image qui suit la chute : " + salle.VaguesParties + " vague(s)");
            Exiger(departs.Count == 2 && departs[1].Cause == Larsen.Coeur.CauseDuDepart.EnnemisRestants, "la seconde vague n'est pas partie sur les ennemis restants");
            Exiger(salle.EnnemisVivants == 1, "la seconde vague n'a pas son ennemi : " + salle.EnnemisVivants);
            var second = salle.Ennemis[0];
            Exiger(second.reglages.type == TYPE_DU_PORTE_BOUCLIER, "l'ennemi de la seconde vague est un « " + second.reglages.type + " »");
            salle.UneVagueEstPartie -= departs.Add;

            // Le corps glisse dans le sens du coup ; le porte-bouclier de la seconde vague se pose à côté, sans rien annoncer.
            Glisser(premier, depuis, sens, premier.reglages.distanceDuCoupFort, "le corps du pillard");
            var corps = premier.transform.position;
            var placeDuSecond = Horizontal(ici) + droite * SECOND_A_DROITE_M + haut * SECOND_EN_HAUT_M;
            Exiger(Vector3.Distance(placeDuSecond, Horizontal(ici)) > second.reglages.porteeDeDeclenchement, "le porte-bouclier posé à côté du corps est à portée du héros : il annoncerait son coup");
            Deplacer(second, placeDuSecond);
            Physics.SyncTransforms();
            var chezLeSecond = second.transform.position;

            var gestes = GestesDe(premier);
            var aDroite = new[] { corps, chezLeSecond };
            var dansLaPhoto = new[] { controle.transform.position };
            Cadrer(camera, controle, (corps + chezLeSecond) / 2f, aDroite, dansLaPhoto);
            // L'horloge avance de la chute entière (celle de son animation sur son squelette, celle de sa pose sinon), et
            // reste avant le retrait du corps.
            double dureeDeLaChute = gestes.MeneUnSquelette ? gestes.CorpsDuType.Durees()[AnimationDeLEnnemi.CHUTE] : 0;
            double chute = gestes.MeneUnSquelette ? dureeDeLaChute / temps.DureeDUnTemps : gestes.Reglages.tempsDeLaChuteDeLEnnemi;
            temps.Aller(ouverture + 0.5 + chute + MARGE_DE_LA_CHUTE);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            Exiger(premier != null, "le corps du pillard a disparu avant la photo");
            Exiger(premier.Automate.Etat == EtatDeLEnnemi.Tombe, "le pillard n'est plus tombé : " + premier.Automate.Etat);
            Exiger(temps.Instant < premier.Automate.InstantDuCorpsRetire, "le corps du pillard est retiré avant la photo : l'horloge est à " + temps.Instant + " s, le retrait à " + premier.Automate.InstantDuCorpsRetire + " s");
            Exiger(premier.Automate.CorpsATerre(temps.Instant), "le corps du pillard n'est pas à terre");
            Exiger(!premier.Touchable, "le corps du pillard se laisse encore toucher");
            var rendus = premier.GetComponentsInChildren<Renderer>();
            Exiger(rendus.Length > 0 && rendus.All(r => r.enabled), "le corps du pillard ne se voit pas : " + rendus.Count(r => r.enabled) + " rendu(s) allumé(s) sur " + rendus.Length);
            Exiger(!premier.Zone.Visible, "la zone du pillard tombé se voit");
            Exiger(gestes.Ecart > ECART_MINIMAL_DE_LA_POSE_M, "la pose de chute du corps n'a pas quitté le repos : écart de " + gestes.Ecart + " m");
            if (gestes.MeneUnSquelette)
                Exiger(gestes.Animation.Geste == AnimationDeLEnnemi.CHUTE && gestes.Animation.Instant >= dureeDeLaChute,
                    "le corps du pillard n'a pas joué sa chute en entier : « " + gestes.Animation.Geste + " » à " + gestes.Animation.Instant + " s, pour " + dureeDeLaChute + " s");
            Exiger(salle.VaguesParties == 2 && salle.EnnemisVivants == 1 && salle.Ennemis[0] == second, "la seconde vague n'est pas restée seule en vie");
            Exiger(second.Automate.Etat == EtatDeLEnnemi.Approche, "le porte-bouclier de la seconde vague n'approche pas : " + second.Automate.Etat);
            Exiger(second.CoupsResolus == 0 && premier.CoupsResolus == 0, "un coup a frappé pendant la pose");
            VerifierLeCadre(camera, controle, aDroite, dansLaPhoto);
        }

        // Fabrique un ennemi du type `type`, éveillé, à sa portée de déclenchement du héros : à `droite` de lui, tourné vers
        // lui.
        internal static ControleDeLEnnemi PoserAPortee(CatalogueDesEnnemis catalogue, string type, ControleDuHeros controle, HorlogeDuMorceau horloge, Vector3 droite)
        {
            var reglages = catalogue.Trouver(type);
            Exiger(reglages != null, "le catalogue ne connaît pas le type « " + type + " »");
            var auSol = Horizontal(controle.transform.position) + droite * (reglages.porteeDeDeclenchement * PART_DE_LA_PORTEE);
            var ennemi = catalogue.Fabriquer(reglages, auSol, controle, horloge, -droite);
            fabriques.Add(ennemi);
            ennemi.Automate.Eveiller();
            Physics.SyncTransforms();
            return ennemi;
        }

        // Le héros frappe `ennemi` d'un coup fort de `degats` points ; rend le sens du coup, au sol, du héros vers lui. Le
        // coup doit le mettre en mouvement.
        internal static Vector2 Frapper(ControleDuHeros controle, ControleDeLEnnemi ennemi, float degats)
        {
            var vers = Horizontal(ennemi.transform.position - controle.transform.position);
            Exiger(vers != Vector3.zero, "le héros et l'ennemi sont au même point : le coup n'a pas de sens");
            vers.Normalize();
            var sens = new Vector2(vers.x, vers.z);
            ennemi.Encaisser(controle.reglages, degats, null, ForceDuCoup.CoupFort, sens);
            Exiger(ennemi.Automate.Repousse, "le coup fort ne déplace pas " + ennemi.reglages.type);
            return sens;
        }

        // Fait avancer `ennemi` à la main, par pas fixes de jeu, jusqu'à la fin du déplacement que le coup lui a donné ; l'horloge
        // audio ne bouge pas. Il doit s'être déplacé de `attendu` mètres, dans le sens du coup, à partir de `depuis`.
        internal static void Glisser(ControleDeLEnnemi ennemi, Vector3 depuis, Vector2 sens, float attendu, string nom)
        {
            for (int pas = 0; ennemi.Automate.Repousse; pas++)
            {
                Exiger(pas < PAS_MAXIMAL, nom + " glisse encore après " + PAS_MAXIMAL + " pas");
                ennemi.Avancer(PAS_DU_JEU_S);
            }
            var fait = Horizontal(ennemi.transform.position - depuis);
            Exiger(Mathf.Abs(fait.magnitude - attendu) <= TOLERANCE_DU_DEPLACEMENT_M, nom + " s'est déplacé de " + fait.magnitude + " m au lieu de " + attendu + " m");
            Exiger(Vector3.Dot(fait.normalized, new Vector3(sens.x, 0, sens.y)) > 0.99f, nom + " ne s'est pas déplacé dans le sens du coup : " + fait);
        }

        internal static GestesDeLEnnemi GestesDe(ControleDeLEnnemi ennemi)
        {
            var gestes = ennemi.GetComponent<GestesDeLEnnemi>();
            Exiger(gestes != null && gestes.Reglages != null, "l'ennemi " + ennemi.reglages.type + " n'a pas de gestes, ou les réglages des corps manquent");
            return gestes;
        }

        // Déplace l'ennemi au sol en `ou`, sans toucher à ce qu'il est : éveillé, il le reste.
        internal static void Deplacer(ControleDeLEnnemi ennemi, Vector3 ou)
        {
            ennemi.CorpsDeLEnnemi.enabled = false;
            ennemi.transform.position = new Vector3(ou.x, ennemi.transform.position.y, ou.z);
            ennemi.CorpsDeLEnnemi.enabled = true;
        }

        // Place la caméra, qui garde sa rotation de la scène, pour que le milieu de `centre` tombe à `X_DU_CENTRE` de la
        // photo et que tout se voie : chaque point de `adroite` à droite du panneau des commandes, chaque point de
        // `dansLaPhoto` dans la photo. Elle recule d'un pas à la fois jusqu'à y arriver.
        internal static void Cadrer(Camera camera, ControleDuHeros controle, Vector3 centre, Vector3[] adroite, Vector3[] dansLaPhoto)
        {
            var droite = DroiteDeLaCamera(camera);
            string faute = "aucun recul essayé";
            for (float recul = RECUL_MINIMAL_M; recul <= RECUL_MAXIMAL_M; recul += PAS_DU_RECUL_M)
            {
                camera.transform.position = centre - camera.transform.forward * recul;
                float profondeur = -camera.worldToCameraMatrix.MultiplyPoint(centre).z;
                float largeurDeLaVue = 2f * profondeur * Mathf.Tan(camera.fieldOfView / 2f * Mathf.Deg2Rad) * Capture.LARGEUR / Capture.HAUTEUR;
                camera.transform.position += droite * ((Vue(camera, centre).x - X_DU_CENTRE) * largeurDeLaVue);
                faute = FauteDuCadre(camera, controle, adroite, dansLaPhoto);
                if (faute == null) return;
            }
            throw new InvalidOperationException("aucun recul de la caméra ne cadre la scène : " + faute);
        }

        internal static void VerifierLeCadre(Camera camera, ControleDuHeros controle, Vector3[] adroite, Vector3[] dansLaPhoto)
        {
            var faute = FauteDuCadre(camera, controle, adroite, dansLaPhoto);
            Exiger(faute == null, "la photo ne cadre plus la scène : " + faute);
        }

        // Ce qui manque au cadrage de la caméra ; nul s'il est bon.
        static string FauteDuCadre(Camera camera, ControleDuHeros controle, Vector3[] adroite, Vector3[] dansLaPhoto)
        {
            float bordDuPanneau = (controle.reglages.margeDuPanneau + controle.reglages.largeurDuPanneau) / Capture.LARGEUR + MARGE_DE_LA_PHOTO;
            foreach (var point in adroite)
            {
                var vu = Vue(camera, point);
                if (vu.x < bordDuPanneau || vu.x > 1 - MARGE_DE_LA_PHOTO || vu.y < MARGE_DE_LA_PHOTO || vu.y > 1 - MARGE_DE_LA_PHOTO)
                    return "le point " + point + " n'est pas à droite du panneau des commandes (bord à " + bordDuPanneau + ") : " + vu;
            }
            foreach (var point in dansLaPhoto)
            {
                var vu = Vue(camera, point);
                if (vu.x < MARGE_DE_LA_PHOTO || vu.x > 1 - MARGE_DE_LA_PHOTO || vu.y < MARGE_DE_LA_PHOTO || vu.y > 1 - MARGE_DE_LA_PHOTO)
                    return "le point " + point + " est hors de la photo : " + vu;
            }
            return null;
        }

        // Où la photo montre `point`, en part de sa largeur et de sa hauteur depuis le coin bas gauche.
        static Vector2 Vue(Camera camera, Vector3 point)
        {
            var pixels = PanneauDesCommandes.PointALEcran(camera, Capture.LARGEUR, Capture.HAUTEUR, point);
            return new Vector2(pixels.x / Capture.LARGEUR, pixels.y / Capture.HAUTEUR);
        }

        // La droite et le haut de la photo, posés au sol : les axes de la caméra, de longueur 1.
        internal static Vector3 DroiteDeLaCamera(Camera camera) => Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;

        internal static Vector3 HautDeLaCamera(Camera camera) => Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;

        internal static Vector3 Horizontal(Vector3 v) => new Vector3(v.x, 0, v.z);

        internal static void Exiger(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
