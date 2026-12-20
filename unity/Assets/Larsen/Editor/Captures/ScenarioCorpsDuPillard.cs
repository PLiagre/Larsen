using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using UnityEngine;
using A = Larsen.Captures.ScenarioEnnemisAnimes;
using E = Larsen.Captures.ScenarioEnnemisEncaissent;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Le corps du pillard de Meshy (dossier « pillard » de Modeles/), que le type `contact` porte dans le catalogue livré, à
    // chaque geste de sa vie (groupe « corps-du-pillard » : `-larsenScenario corps-du-pillard`), sept photos dans l'ordre de
    // leur nom, vues sous l'angle de la caméra du jeu, le pillard à droite du panneau des commandes, le héros dans l'image.
    // Le corps est celui que le jeu livre, éclairci comme les réglages des modèles le disent pour le contact.
    //   - « a-court » : le pillard, posé hors de portée du héros, marche vers lui quelques pas de jeu : son corps joue
    //     `marche`, à une vitesse sous le plafond de l'élan, que le scénario écrit au journal.
    //   - « b-mi-annonce » : l'horloge est à mi-chemin entre le début de l'annonce et le départ du coup : le corps joue
    //     `annonce` au milieu de sa montée, de son « depuis » à son repère ; la zone se voit, et rien n'est parti.
    //   - « c-frappe » : l'horloge est à l'instant du départ du coup : le corps joue `annonce` à son repère, à une image près.
    //   - « c0-touche-pendant-l-annonce » : un coup, qui ne l'abat pas, touche le pillard dans la montée de son annonce,
    //     `AVANT_LE_DEPART_S` avant le départ du coup : à lui seul, le coup reçu durerait encore au départ, mais il finit au
    //     plus tard à cet échantillon. À l'échantillon du départ, le poids du coup reçu est 0, le corps joue `annonce` à son
    //     repère, ses points de vie ont baissé, et sa lame levée et sa zone pleine se voient (l'éclair blanc est passé).
    //   - « d-touche » : un coup, qui ne l'abat pas, touche le pillard en annonce, avant le départ du coup : la couche du coup
    //     reçu pèse sur son corps, et l'éclair blanc du coup reçu se peint par-dessus son éclaircissement, qui reste en place
    //     sous lui.
    //   - « e-renverse » : un coup fort le met à terre : son corps joue `projection`, à l'instant de son temps à terre où
    //     son bassin est le plus bas, avant qu'il se relève ; le journal dit cette hauteur et celle du bassin debout.
    //   - « f-debut-de-chute » : un coup l'abat : son corps joue le début de `chute`, avant la fin de sa glissade, donc avant
    //     qu'il éclate.
    // Chaque photo exige que le type contact du catalogue livré porte le dossier « pillard », que le corps posé soit le sien,
    // qu'il mène son squelette, que les rendus de son corps portent la part et le ton d'éclaircissement livrés (la lame
    // jamais), que son corps et la lame de sa main droite se voient, et qu'il joue le geste attendu. Le temps du jeu est arrêté, l'horloge audio figée là où le scénario la pose :
    // un déplacement se fait à la main, par pas de jeu, sans que le morceau avance.
    static class ScenarioCorpsDuPillard
    {
        const string GROUPE = "corps-du-pillard";
        const string PILLARD = "contact";
        const string DOSSIER_DU_CORPS = "pillard";
        const string PREFIXE = "CAPTURE : ";
        // m : le pillard se pose à sa portée de déclenchement plus cela, et marche `PAS_DE_MARCHE` pas de jeu vers le héros.
        const float HORS_DE_PORTEE_M = 2f;
        const int PAS_DE_MARCHE = 10;
        // La part de la montée de l'annonce, depuis son départ, où le corps doit être à mi-annonce, et l'écart toléré.
        const double MILIEU_DE_LA_MONTEE = 0.5;
        const double ECART_TOLERE_DU_MILIEU = 0.1;
        // s : une image de la photo, l'écart toléré entre l'instant joué et le repère.
        const double IMAGE_S = 1.0 / 60.0;
        // s : le temps de `chute` que le corps a joué à la photo, après le fondu qui l'amène. En jeu, le pillard éclate à la
        // fin de son arrêt sur image et de son recul, au plus tard 0,37 s après le début de sa chute : la photo se prend
        // avant, à un instant que le joueur voit. Au-delà
        // de `PART_MAXIMALE_DU_DEBUT` de sa durée, ce n'est plus son début.
        const double DEBUT_DE_LA_CHUTE_S = 0.1;
        // La photo du pillard renversé se prend à l'instant de son temps à terre, du coup fort au relever, où son bassin est
        // le plus bas, cherché en ce nombre de parts ; `PART_DU_TEMPS_A_TERRE` si aucune n'est lue.
        const int ECHANTILLONS_DU_TEMPS_A_TERRE = 20;
        const double PART_DU_TEMPS_A_TERRE = 0.25;
        const double PART_MAXIMALE_DU_DEBUT = 0.5;
        // s : le coup qui touche le pillard en pleine annonce le touche aussi longtemps avant le départ du coup.
        const double AVANT_LE_DEPART_S = 0.15;

        // Range la photo d'avant et fige le temps, avec le catalogue livré : son type contact doit porter le corps du dossier
        // « pillard », et ses réglages des modèles l'éclaircir.
        static A.Scene Commencer()
        {
            var s = A.Commencer();
            E.Exiger(s.catalogue.corpsDesEnnemis != null && s.catalogue.corpsDesEnnemis.Trouver(PILLARD) != null
                && s.catalogue.corpsDesEnnemis.Trouver(PILLARD).nom == DOSSIER_DU_CORPS,
                "le catalogue livré ne donne pas le corps du dossier « " + DOSSIER_DU_CORPS + " » au type « " + PILLARD + " »");
            var duType = s.catalogue.modeles != null ? s.catalogue.modeles.DuType(PILLARD) : null;
            E.Exiger(duType != null && duType.partDEclaircissement > 0, "les réglages des modèles livrés n'éclaircissent pas le pillard");
            return s;
        }

        // Le pillard, éveillé, à portée du héros, à sa droite ; son corps se pose à la première image.
        static ControleDeLEnnemi PoserLePillard(A.Scene s, Camera camera)
        {
            return E.PoserAPortee(s.catalogue, PILLARD, s.controle, s.horloge, E.DroiteDeLaCamera(camera));
        }

        // Le corps posé est celui du dossier « pillard » : il mène son squelette, et ses rendus sont allumés.
        static void ExigerLeCorpsDuPillard(ControleDeLEnnemi ennemi)
        {
            var gestes = A.GestesDe(ennemi);
            E.Exiger(gestes.MeneUnSquelette, "le pillard ne mène pas son squelette : la photo ne montrerait que son habit");
            E.Exiger(gestes.CorpsDuType != null && gestes.CorpsDuType.nom == DOSSIER_DU_CORPS,
                "le pillard ne porte pas le corps du dossier « " + DOSSIER_DU_CORPS + " » : " + (gestes.CorpsDuType != null ? gestes.CorpsDuType.nom : "aucun corps"));
            E.Exiger(gestes.CorpsPose != null && gestes.CorpsPose.GetComponentsInChildren<Renderer>().Any(r => r.enabled), "le corps du pillard ne se voit pas");
            var lame = ArmeTenue.PieceDe(ArmeTenue.MainDroite(gestes.CorpsPose));
            E.Exiger(lame != null && lame.GetComponentsInChildren<Renderer>().Any(r => r.enabled), "le pillard ne tient pas sa lame dans sa main droite, ou elle ne se voit pas");

            // L'éclaircissement livré : chaque rendu du corps porte sa part et son ton, la lame jamais.
            var duType = gestes.modeles.DuType(PILLARD);
            var rendusDeLaLame = lame.GetComponentsInChildren<Renderer>(true);
            var rendusDuCorps = RendusDuCorps(gestes, rendusDeLaLame);
            E.Exiger(rendusDuCorps.Length > 0, "le corps du pillard n'a aucun rendu");
            var tonLivre = QualitySettings.activeColorSpace == ColorSpace.Linear ? duType.tonDEclaircissement.linear : duType.tonDEclaircissement;
            foreach (var rendu in rendusDuCorps)
            {
                float part = EclairDuCoup.LireLEclaircissement(rendu, null, out var ton);
                E.Exiger(Mathf.Abs(part - duType.partDEclaircissement) < 1e-5f, "le rendu « " + rendu.name + " » du pillard est éclairci à " + part + " au lieu de " + duType.partDEclaircissement);
                E.Exiger(Mathf.Abs(ton.x - tonLivre.r) < 1e-3f && Mathf.Abs(ton.y - tonLivre.g) < 1e-3f && Mathf.Abs(ton.z - tonLivre.b) < 1e-3f,
                    "le rendu « " + rendu.name + " » du pillard n'est pas éclairci vers le ton livré " + duType.tonDEclaircissement);
            }
            foreach (var rendu in rendusDeLaLame)
                E.Exiger(EclairDuCoup.LireLEclaircissement(rendu, null, out _) == 0, "la lame « " + rendu.name + " » du pillard est éclaircie");
        }

        // Les rendus du corps posé, sans ceux de la pièce que sa main tient.
        static Renderer[] RendusDuCorps(GestesDeLEnnemi gestes, Renderer[] rendusDeLaLame) =>
            gestes.CorpsPose.GetComponentsInChildren<Renderer>(true).Except(rendusDeLaLame).ToArray();

        [ScenarioDeCapture(GROUPE, "a-court")]
        static IEnumerator Court(Camera camera)
        {
            const string nom = "le pillard";
            var s = Commencer();
            s.temps.Aller(E.TEMPS_DE_LA_DECISION + A.MILIEU);
            var droite = E.DroiteDeLaCamera(camera);
            var reglages = s.catalogue.Trouver(PILLARD);
            E.Exiger(reglages != null, "le catalogue ne connaît pas le type « " + PILLARD + " »");
            var auSol = E.Horizontal(s.controle.transform.position) + droite * (reglages.porteeDeDeclenchement + HORS_DE_PORTEE_M);
            var ennemi = s.catalogue.Fabriquer(reglages, auSol, s.controle, s.horloge, -droite);
            E.AjouterAuxFabriques(ennemi);
            ennemi.Automate.Eveiller();
            Physics.SyncTransforms();
            yield return null;

            // Il marche vers le héros sans atteindre sa portée : l'horloge ne bouge pas, la marche suit la distance.
            for (int pas = 0; pas < PAS_DE_MARCHE; pas++)
                ennemi.Avancer(E.PAS_DU_JEU_S);
            Physics.SyncTransforms();
            var pasDeLaPhoto = A.Photographier(camera, s, ennemi, new Vector3[0]);
            while (pasDeLaPhoto.MoveNext()) yield return pasDeLaPhoto.Current;

            ExigerLeCorpsDuPillard(ennemi);
            A.ExigerLeGeste(ennemi, EtatDeLEnnemi.Approche, AnimationDeLEnnemi.MARCHE, nom);
            var gestes = A.GestesDe(ennemi);
            var calage = gestes.CorpsDuType.Calage;
            var cale = default(CalageDesGestes.CalageDUnGeste);
            E.Exiger(calage != null && calage.gestes.TryGetValue(AnimationDeLEnnemi.MARCHE, out cale), "le calage du pillard ne dit pas sa marche");
            float duree = gestes.CorpsDuType.Durees()[AnimationDeLEnnemi.MARCHE];
            double vitesse = CalageDesGestes.VitesseDeLaMarche(ennemi.reglages.vitesseDApproche, cale.cycle, duree);
            double plafond = gestes.modeles.vitesseMaximaleDeLElan;
            Debug.Log(PREFIXE + "la marche du pillard joue à " + vitesse.ToString("0.###", CultureInfo.InvariantCulture) + " fois sa vitesse ("
                + ennemi.reglages.vitesseDApproche.ToString("0.##", CultureInfo.InvariantCulture) + " m/s, " + cale.cycle.ToString("0.###", CultureInfo.InvariantCulture)
                + " m par cycle de " + duree.ToString("0.###", CultureInfo.InvariantCulture) + " s), sous un plafond de " + plafond.ToString("0.##", CultureInfo.InvariantCulture));
            E.Exiger(vitesse <= plafond, "la marche du pillard joue à " + vitesse + " fois sa vitesse, au-delà du plafond de " + plafond);
            A.VerifierLaPhoto(camera, s, ennemi, new Vector3[0]);
        }

        [ScenarioDeCapture(GROUPE, "b-mi-annonce")]
        static IEnumerator MiAnnonce(Camera camera)
        {
            const string nom = "le pillard";
            var s = Commencer();
            var ennemi = PoserLePillard(s, camera);
            var pasDeLAnnonce = A.Annoncer(s, ennemi, nom);
            while (pasDeLAnnonce.MoveNext()) yield return pasDeLAnnonce.Current;
            var attaque = ennemi.Automate.Attaque;
            double depart = ennemi.Automate.Attaque.Frappe - ennemi.reglages.avanceDuDepart;
            s.temps.Aller(attaque.Debut + (depart - attaque.Debut) * A.MILIEU);
            var pasDeLaPhoto = A.Photographier(camera, s, ennemi, A.ZoneDe(ennemi));
            while (pasDeLaPhoto.MoveNext()) yield return pasDeLaPhoto.Current;

            ExigerLeCorpsDuPillard(ennemi);
            A.ExigerLeGeste(ennemi, EtatDeLEnnemi.Annonce, AnimationDeLEnnemi.ANNONCE, nom);
            var animation = A.GestesDe(ennemi).Animation;
            double depuis = animation.DepartDeLAnnonce;
            double repere = animation.RepereDeLAnnonce;
            E.Exiger(repere > depuis, nom + " n'a pas de montée à son annonce : de " + depuis + " s à " + repere + " s");
            double milieu = depuis + (repere - depuis) * MILIEU_DE_LA_MONTEE;
            E.Exiger(Math.Abs(animation.Instant - milieu) <= (repere - depuis) * ECART_TOLERE_DU_MILIEU,
                nom + " n'est pas à mi-annonce : " + animation.Instant + " s pour une montée de " + depuis + " s à " + repere + " s");
            E.Exiger(ennemi.Zone != null && ennemi.Zone.Visible, "la zone de " + nom + " ne se voit pas");
            E.Exiger(!ennemi.Automate.TirParti && ennemi.CoupsResolus == 0, "le coup de " + nom + " est parti avant la photo");
            A.VerifierLaPhoto(camera, s, ennemi, A.ZoneDe(ennemi));
        }

        [ScenarioDeCapture(GROUPE, "c-frappe")]
        static IEnumerator Frappe(Camera camera)
        {
            const string nom = "le pillard";
            var s = Commencer();
            var ennemi = PoserLePillard(s, camera);
            var pasDeLAnnonce = A.Annoncer(s, ennemi, nom);
            while (pasDeLAnnonce.MoveNext()) yield return pasDeLAnnonce.Current;
            s.temps.Aller(ennemi.Automate.Attaque.Frappe - ennemi.reglages.avanceDuDepart);
            var pasDeLaPhoto = A.Photographier(camera, s, ennemi, A.ZoneDe(ennemi));
            while (pasDeLaPhoto.MoveNext()) yield return pasDeLaPhoto.Current;

            ExigerLeCorpsDuPillard(ennemi);
            A.ExigerLeGeste(ennemi, EtatDeLEnnemi.Annonce, AnimationDeLEnnemi.ANNONCE, nom);
            var animation = A.GestesDe(ennemi).Animation;
            E.Exiger(Math.Abs(animation.Instant - animation.RepereDeLAnnonce) <= IMAGE_S,
                nom + " n'est pas au repère de son annonce au départ du coup : " + animation.Instant + " s pour un repère à " + animation.RepereDeLAnnonce + " s");
            A.VerifierLaPhoto(camera, s, ennemi, A.ZoneDe(ennemi));
        }

        // Un coup touche le pillard pendant la montée de son annonce, `AVANT_LE_DEPART_S` avant le départ du coup (au milieu
        // de la montée si elle est plus courte) : à lui seul le coup reçu durerait encore au départ, mais il finit au plus
        // tard à cet échantillon. La photo est à l'échantillon du départ.
        [ScenarioDeCapture(GROUPE, "c0-touche-pendant-l-annonce")]
        static IEnumerator ToucheAvantLeDepart(Camera camera)
        {
            const string nom = "le pillard";
            var s = Commencer();
            var ennemi = PoserLePillard(s, camera);
            var pasDeLAnnonce = A.Annoncer(s, ennemi, nom);
            while (pasDeLAnnonce.MoveNext()) yield return pasDeLAnnonce.Current;
            var attaque = ennemi.Automate.Attaque;
            var gestes = A.GestesDe(ennemi);
            double depart = attaque.InstantDuDepart;
            double montee = depart - attaque.InstantDuDebut;
            E.Exiger(montee > 0, nom + " n'a pas de montée à son annonce");
            double avant = Math.Min(AVANT_LE_DEPART_S, montee / 2.0);
            double duree = gestes.modeles.dureeDuCoupRecuDUnEnnemi;
            E.Exiger(avant < duree, "le coup reçu de " + nom + " finirait seul avant le départ : " + avant + " s avant lui pour " + duree + " s de coup reçu");
            var animation = gestes.Animation;

            // Le coup touche en pleine montée, qui ne l'abat pas : il reste en annonce.
            s.temps.Aller(A.TempsDeLInstant(s, depart - avant));
            yield return null;
            E.Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Annonce, nom + " n'annonce plus son coup : " + ennemi.Automate.Etat);
            E.Exiger(animation.PoidsDuCoupRecu == 0, nom + " porte déjà un coup reçu avant d'être touché");
            var vies = ennemi.Automate.PointsDeVie;
            var vers = E.Horizontal(ennemi.transform.position - s.controle.transform.position).normalized;
            ennemi.Encaisser(s.controle.reglages, E.DEGATS_D_UN_COUP, null, ForceDuCoup.Coup, new Vector2(vers.x, vers.z));
            E.Exiger(ennemi.Automate.PointsDeVie < vies, "le coup n'a pas retiré de points de vie à " + nom);
            E.Exiger(ennemi.Automate.PointsDeVie > 0 && ennemi.Automate.Etat == EtatDeLEnnemi.Annonce, "le coup a changé l'état de " + nom + " : " + ennemi.Automate.Etat);
            yield return null;
            // La moitié du chemin jusqu'au départ : le coup reçu pèse.
            s.temps.Aller(A.TempsDeLInstant(s, depart - avant / 2.0));
            yield return null;
            E.Exiger(animation.PoidsDuCoupRecu > 0, "le coup reçu de " + nom + " ne pèse pas avant le départ du coup");

            // À l'échantillon du départ, le coup reçu est fini : le poids est 0, et le corps joue l'annonce à son repère. L'éclair
            // blanc vit en temps de l'image, que la capture arrête : il passe pour que la lame se voie.
            s.temps.Aller(attaque.Frappe - ennemi.reglages.avanceDuDepart);
            ennemi.Avancer(ennemi.reglages.dureeDeLEclair);
            var pasDeLaPhoto = A.Photographier(camera, s, ennemi, A.ZoneDe(ennemi));
            while (pasDeLaPhoto.MoveNext()) yield return pasDeLaPhoto.Current;

            ExigerLeCorpsDuPillard(ennemi);
            A.ExigerLeGeste(ennemi, EtatDeLEnnemi.Annonce, AnimationDeLEnnemi.ANNONCE, nom);
            animation = A.GestesDe(ennemi).Animation;
            Debug.Log(PREFIXE + "le pillard touché " + avant.ToString("0.###", CultureInfo.InvariantCulture) + " s avant le départ du coup ("
                + duree.ToString("0.###", CultureInfo.InvariantCulture) + " s de coup reçu) a un coup reçu de poids "
                + animation.PoidsDuCoupRecu.ToString("0.#######", CultureInfo.InvariantCulture) + " au départ, son annonce à "
                + animation.Instant.ToString("0.###", CultureInfo.InvariantCulture) + " s pour un repère à "
                + animation.RepereDeLAnnonce.ToString("0.###", CultureInfo.InvariantCulture) + " s");
            E.Exiger(animation.PoidsDuCoupRecu == 0, "le coup reçu de " + nom + " pèse encore " + animation.PoidsDuCoupRecu + " au départ du coup");
            E.Exiger(Math.Abs(animation.Instant - animation.RepereDeLAnnonce) <= IMAGE_S,
                nom + " n'est pas au repère de son annonce au départ du coup : " + animation.Instant + " s pour un repère à " + animation.RepereDeLAnnonce + " s");
            E.Exiger(ennemi.Automate.PointsDeVie < vies, "les points de vie de " + nom + " n'ont pas baissé au coup");
            E.Exiger(!ennemi.Eclaire, "l'éclair du coup reçu de " + nom + " recouvre encore sa lame");
            E.Exiger(ennemi.Zone != null && ennemi.Zone.Visible, "la zone de " + nom + " ne se voit pas");
            A.VerifierLaPhoto(camera, s, ennemi, A.ZoneDe(ennemi));
        }

        [ScenarioDeCapture(GROUPE, "d-touche")]
        static IEnumerator Touche(Camera camera)
        {
            const string nom = "le pillard";
            var s = Commencer();
            var ennemi = PoserLePillard(s, camera);
            var pasDeLAnnonce = A.Annoncer(s, ennemi, nom);
            while (pasDeLAnnonce.MoveNext()) yield return pasDeLAnnonce.Current;
            var attaque = ennemi.Automate.Attaque;
            s.temps.Aller((attaque.Debut + attaque.Frappe) / 2.0);
            yield return null;
            var animation = A.GestesDe(ennemi).Animation;
            E.Exiger(animation.PoidsDuCoupRecu == 0, nom + " porte déjà un coup reçu avant d'être touché");

            // Un coup qui ne l'abat pas : il reste en annonce, et la couche du coup reçu se lève sur son corps. Elle avance
            // sur l'horloge : l'horloge passe la moitié du coup reçu, sans atteindre la frappe.
            var ou = ennemi.transform.position;
            var vers = E.Horizontal(ou - s.controle.transform.position).normalized;
            ennemi.Encaisser(s.controle.reglages, E.DEGATS_D_UN_COUP, null, ForceDuCoup.Coup, new Vector2(vers.x, vers.z));
            E.Exiger(ennemi.Automate.PointsDeVie > 0 && ennemi.Automate.Etat == EtatDeLEnnemi.Annonce, "le coup a changé l'état de " + nom + " : " + ennemi.Automate.Etat);
            yield return null;
            double maintenant = s.temps.Instant;
            double duree = A.GestesDe(ennemi).CorpsDuType.Durees()[AnimationDeLEnnemi.COUP_RECU];
            double avance = Math.Min(duree, (ennemi.Automate.Attaque.InstantDeLaFrappe - maintenant) / 2.0) * A.MILIEU;
            s.temps.Aller(A.TempsDeLInstant(s, maintenant + avance));
            // L'éclair blanc du coup vit en temps de l'image, que la capture arrête : il reste posé pour la photo, par-dessus
            // l'éclaircissement du corps.
            var pasDeLaPhoto = A.Photographier(camera, s, ennemi, A.ZoneDe(ennemi));
            while (pasDeLaPhoto.MoveNext()) yield return pasDeLaPhoto.Current;

            ExigerLeCorpsDuPillard(ennemi);
            A.ExigerLeGeste(ennemi, EtatDeLEnnemi.Annonce, AnimationDeLEnnemi.ANNONCE, nom);
            E.Exiger(ennemi.Eclaire, "l'éclair du coup reçu de " + nom + " s'est éteint avant la photo");
            var gestesTouches = A.GestesDe(ennemi);
            foreach (var rendu in RendusDuCorps(gestesTouches, ArmeTenue.PieceDe(ArmeTenue.MainDroite(gestesTouches.CorpsPose)).GetComponentsInChildren<Renderer>(true)))
                E.Exiger(EclairDuCoup.Porte(rendu), "le rendu « " + rendu.name + " » de " + nom + " touché ne porte pas l'éclair par-dessus son éclaircissement");
            animation = A.GestesDe(ennemi).Animation;
            E.Exiger(animation.PoidsDuCoupRecu > 0, "la couche du coup reçu ne pèse pas sur le corps de " + nom);
            E.Exiger(animation.InstantDuCoupRecu > 0 && animation.InstantDuCoupRecu < duree, "le coup reçu de " + nom + " n'est pas en cours : " + animation.InstantDuCoupRecu + " s pour " + duree + " s");
            E.Exiger(ennemi.CoupsResolus == 0, nom + " a résolu son coup pendant la pose");
            A.VerifierLaPhoto(camera, s, ennemi, A.ZoneDe(ennemi));
        }

        [ScenarioDeCapture(GROUPE, "e-renverse")]
        static IEnumerator Renverse(Camera camera)
        {
            const string nom = "le pillard";
            var s = Commencer();
            var ennemi = PoserLePillard(s, camera);
            var pasDeLAnnonce = A.Annoncer(s, ennemi, nom);
            while (pasDeLAnnonce.MoveNext()) yield return pasDeLAnnonce.Current;
            var attaque = ennemi.Automate.Attaque;
            s.temps.Aller((attaque.Debut + attaque.Frappe) / 2.0);
            yield return null;

            var depuis = ennemi.transform.position;
            var sens = E.Frapper(s.controle, ennemi, E.DEGATS_D_UN_COUP);
            yield return null;
            E.Glisser(ennemi, depuis, sens, ennemi.reglages.distanceDuCoupFort, nom);
            double coup = s.temps.Instant;
            double relever = ennemi.Automate.InstantDuRelever;
            E.Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.ATerre, nom + " n'est pas à terre après le coup fort : " + ennemi.Automate.Etat);
            // L'instant du temps à terre où son bassin est le plus bas : le corps renversé, avant qu'il se relève.
            var bassin = A.GestesDe(ennemi).CorpsPose.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Hips);
            float debout = bassin.position.y - ennemi.transform.position.y;
            double auPlusBas = PART_DU_TEMPS_A_TERRE;
            float plusBas = float.MaxValue;
            for (int i = 1; i < ECHANTILLONS_DU_TEMPS_A_TERRE; i++)
            {
                double part = (double)i / ECHANTILLONS_DU_TEMPS_A_TERRE;
                s.temps.Aller(A.TempsDeLInstant(s, coup + (relever - coup) * part));
                yield return null;
                yield return null;
                float hauteur = bassin.position.y - ennemi.transform.position.y;
                if (hauteur < plusBas)
                {
                    plusBas = hauteur;
                    auPlusBas = part;
                }
            }
            Debug.Log(PREFIXE + "le bassin du pillard renversé est au plus bas à " + plusBas.ToString("0.##", CultureInfo.InvariantCulture) + " m du sol, à "
                + auPlusBas.ToString("0.##", CultureInfo.InvariantCulture) + " de son temps à terre ; debout, à " + debout.ToString("0.##", CultureInfo.InvariantCulture) + " m");
            s.temps.Aller(A.TempsDeLInstant(s, coup + (relever - coup) * auPlusBas));
            var pasDeLaPhoto = A.Photographier(camera, s, ennemi, new[] { depuis });
            while (pasDeLaPhoto.MoveNext()) yield return pasDeLaPhoto.Current;

            ExigerLeCorpsDuPillard(ennemi);
            A.ExigerLeGeste(ennemi, EtatDeLEnnemi.ATerre, AnimationDeLEnnemi.PROJECTION, nom);
            E.Exiger(A.GestesDe(ennemi).Ecart > E.ECART_MINIMAL_DE_LA_POSE_M, "la projection de " + nom + " n'a pas quitté le repos : écart de " + A.GestesDe(ennemi).Ecart + " m");
            E.Exiger(ennemi.CoupsResolus == 0, nom + " a résolu un coup malgré sa projection");
            A.VerifierLaPhoto(camera, s, ennemi, new[] { depuis });
        }

        [ScenarioDeCapture(GROUPE, "f-debut-de-chute")]
        static IEnumerator DebutDeChute(Camera camera)
        {
            const string nom = "le pillard";
            var s = Commencer();
            var ennemi = PoserLePillard(s, camera);
            var pasDeLAnnonce = A.Annoncer(s, ennemi, nom);
            while (pasDeLAnnonce.MoveNext()) yield return pasDeLAnnonce.Current;
            var attaque = ennemi.Automate.Attaque;
            s.temps.Aller((attaque.Debut + attaque.Frappe) / 2.0);
            yield return null;

            // Un coup l'abat : l'horloge passe le fondu qui l'amène à `chute` et le tout début de sa chute, avant l'instant
            // où le jeu le fait éclater ; son corps ne glisse pas, donc n'éclate pas.
            var depuis = ennemi.transform.position;
            E.Frapper(s.controle, ennemi, ennemi.reglages.pointsDeVie);
            E.Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Tombe, "le coup fort n'abat pas " + nom + " : " + ennemi.Automate.Etat);
            yield return null;
            var gestes = A.GestesDe(ennemi);
            double duree = gestes.CorpsDuType.Durees()[AnimationDeLEnnemi.CHUTE];
            double coup = s.temps.Instant;
            double apres = coup + gestes.modeles.fonduDUnEnnemiVersUnGeste + DEBUT_DE_LA_CHUTE_S;
            E.Exiger(apres < ennemi.Automate.InstantDuCorpsRetire, "le corps de " + nom + " est retiré avant le début de sa chute : à " + ennemi.Automate.InstantDuCorpsRetire + " s, la photo à " + apres + " s");
            s.temps.Aller(A.TempsDeLInstant(s, apres));
            var pasDeLaPhoto = A.Photographier(camera, s, ennemi, new[] { depuis });
            while (pasDeLaPhoto.MoveNext()) yield return pasDeLaPhoto.Current;

            ExigerLeCorpsDuPillard(ennemi);
            A.ExigerLeGeste(ennemi, EtatDeLEnnemi.Tombe, AnimationDeLEnnemi.CHUTE, nom);
            var animation = gestes.Animation;
            E.Exiger(animation.Instant > 0 && animation.Instant <= duree * PART_MAXIMALE_DU_DEBUT,
                "la chute de " + nom + " n'est pas à son début : " + animation.Instant + " s sur " + duree + " s");
            E.Exiger(!ennemi.Automate.Eclate, nom + " a déjà éclaté au début de sa chute");
            E.Exiger(ennemi.Automate.CorpsATerre(s.temps.Instant), "le corps de " + nom + " n'est plus à terre à la photo");
            A.VerifierLaPhoto(camera, s, ennemi, new[] { depuis });
        }
    }
}
