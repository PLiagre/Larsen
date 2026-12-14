using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // La run habillée de bout en bout (groupe « tranche » : `-larsenScenario tranche`), sept photos dans l'ordre de leur nom ;
    // ce que l'une laisse dans la scène, la suivante le reprend. La scène, la pause du premier lancement, la run, la salle, le
    // seuil, sa carte, le marchand, le boss et son écran de fin sont ceux du jeu : rien n'est fabriqué à la main, ni le décor,
    // ni l'ambiance, ni les corps, que les scénarios montrent sans y toucher. Le fichier de préférences du son vit dans un
    // dossier temporaire neuf, que la dernière photo supprime ; les salles et les portes viennent de la graine de la run, tirée
    // sur l'horloge audio figée : aucun scénario ne suppose leur ordre. Chaque salle est nettoyée de la même façon que dans
    // le groupe « run » : chaque ennemi qui entre tombe d'un coup qui lui retire toute sa vie, l'horloge avance d'un temps par
    // image, et chaque porte est franchie en posant le héros au-delà d'elle.
    //   - « a-premier-lancement » : sans fichier de préférences, la pause s'ouvre d'elle-même sur la ligne « Retard du son »,
    //     les entrées du héros coupées ; le fichier n'existe pas encore. La caméra est celle du jeu.
    //   - « b-arene » : la pause est reprise, le fichier est écrit et se relit ; un second lancement le lit et ne rouvre
    //     pas la pause. L'arène habillée attend : la salle montre son cercle de départ, le boss le sien, et les deux se voient
    //     sur la photo, le héros à sa place de départ, la caméra du jeu.
    //   - « c-combat » : le héros entre dans le cercle, la run part, la première salle est en combat, et l'horloge est menée
    //     jusqu'à ce qu'un ennemi de la salle, posé face au héros, soit à mi-annonce de son coup : son corps entier est cadré
    //     de trois quarts, sans que le coup frappe, et le panneau des commandes n'est plus que sa rangée repliée d'icônes.
    //   - « d-seuil » : la salle est nettoyée, l'objet attend sur le seuil, au moins rare, et le héros se tient à côté de lui,
    //     à portée : la carte du butin se montre, dit l'objet et ce qu'il remplace (rien), sans cacher la forme ; le bandeau dit
    //     « Salle 1 sur 12 · nettoyée ».
    //   - « e-halte » : la première série est jouée, la première porte à chaque fois : à la halte, aucun ennemi n'entre, le
    //     héros est à sa place de départ, la vie pleine, le bandeau dit « Halte », l'étal est posé et chaque place montre son
    //     objet ; la carte est cachée.
    //   - « f-boss » : de la halte, la première porte à chaque fois, jusqu'à la troisième halte, dont l'unique porte mène au
    //     boss ; le héros la passe, garde sa vie, sa bourse et ce qu'il porte, le morceau du boss part, et le héros, posé face au
    //     boss, voit entrer sa première phase : le bandeau dit « Boss », la barre a ses quatre parts, la première seule
    //     allumée, et la caméra cadre le héros et le boss.
    //   - « g-fin » : chaque part du boss est vidée d'un coup à l'image où sa phase entre, avant qu'aucun coup ait pu frapper :
    //     le boss tombe, et l'écran de fin dit « Run finie », « Salles jouées : 12 », « Boss vaincu », la durée de la run et le
    //     meilleur combo ; le bandeau, la barre et les mots se taisent. La caméra est celle du jeu.
    // L'horloge audio est figée sur une sortie muette et le temps du jeu arrêté : rien ne dépend de la cadence de la capture.
    // Personne ne marche ; seuls l'ennemi photographié et le boss annoncent, et le boss ne frappe que quand le scénario mène
    // l'horloge pour lui.
    static class ScenarioTranche
    {
        // La pose du héros et de la caméra, à une image près, entre deux lectures.
        const float TOLERANCE_M = 1e-3f;
        // Le plus de temps qu'attendent l'arrivée d'un ennemi puis sa décision d'attaque, avant que le scénario les dise bloquées.
        const int TEMPS_MAX_POUR_UN_ENNEMI = 80;
        const int TEMPS_MAX_POUR_DECIDER = 8;
        // Le nom que la pause donne à la ligne du retard du son.
        const string NOM_DE_LA_LIGNE = "Retard du son";

        // Le dossier temporaire du fichier de préférences, son chemin, et la place où le héros se tenait au départ de la scène.
        static string dossier;
        static string chemin;
        static Vector3 placeDeDepart;
        // Le regard de la caméra du jeu et celui du héros au départ de la scène : le cadrage d'un corps les change, et les photos
        // suivantes les reprennent.
        static Quaternion regardDeLaCamera;
        static Quaternion regardDuHeros;

        [ScenarioDeCapture("tranche", "a-premier-lancement")]
        static IEnumerator PremierLancement(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var s = ScenarioRun.Retrouver();
            ScenarioRun.VerifierLeCablage(s);
            var pause = Retrouver<EcranDuTemps>();
            if (pause.heros != s.heros || pause.horloge != s.horloge) throw new InvalidOperationException("la pause ne suspend pas le héros ou le morceau de la scène");
            if (!s.run.Preparer()) throw new InvalidOperationException("la run ne peut pas se jouer : " + s.run.Refus);
            if (s.run.Partie || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la run est déjà partie : « a-premier-lancement » se joue depuis le départ de la scène");
            if (pause.Ouvert) throw new InvalidOperationException("la pause est déjà ouverte avant le premier lancement");

            // Un dossier neuf : aucun fichier de préférences n'y est écrit.
            dossier = Path.Combine(Path.GetTempPath(), "larsen-tranche-" + Guid.NewGuid().ToString("N"));
            chemin = Path.Combine(dossier, "temps.json");
            if (File.Exists(chemin)) throw new InvalidOperationException("le fichier de préférences existe déjà : " + chemin);

            ScenarioRun.ecartDeJeu = camera.transform.position - s.heros.transform.position;
            ScenarioRun.hauteurDuHeros = s.heros.transform.position.y;
            ScenarioRun.sallesNettoyees = 0;
            placeDeDepart = s.heros.transform.position;
            regardDeLaCamera = camera.transform.rotation;
            regardDuHeros = s.heros.transform.rotation;

            Time.timeScale = 0f;
            ScenarioRun.source = new ScenarioRun.SourceAudioFigee { TempsDsp = 1 };
            s.horloge.FabriqueDesSorties = (rang, audio) => new ScenarioRun.SortieMuette();
            s.horloge.UtiliserLesPreferences(PreferencesDuTemps.Lire(s.horloge.reglages, chemin));
            if (s.horloge.Preferences.FichierLu) throw new InvalidOperationException("les préférences lisent un fichier qui n'existe pas");
            if (!s.horloge.Demarrer(ScenarioRun.source)) throw new InvalidOperationException("le morceau ne part pas");
            s.horloge.Taire();

            if (!pause.OuvrirAuLancement()) throw new InvalidOperationException("sans fichier de préférences, la pause ne s'ouvre pas au lancement");
            for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;

            if (!pause.Ouvert || !pause.OuverteAuLancement) throw new InvalidOperationException("la pause n'est pas ouverte par le premier lancement");
            if (pause.Ligne != LigneDeLEcran.RetardDuSon) throw new InvalidOperationException("la pause du premier lancement n'est pas sur « " + NOM_DE_LA_LIGNE + " » : " + pause.Ligne);
            if (File.Exists(chemin)) throw new InvalidOperationException("le fichier de préférences est écrit avant la reprise de la pause");
            if (!s.heros.CombatSuspendu) throw new InvalidOperationException("le combat n'est pas suspendu sous la pause du premier lancement");
            if (pause.Toile == null || !pause.Toile.enabled || !pause.Toile.gameObject.activeInHierarchy) throw new InvalidOperationException("la toile de la pause n'est pas à l'écran");
            var nom = pause.NomDeLaLigne(LigneDeLEcran.RetardDuSon);
            if (nom == null || !nom.gameObject.activeInHierarchy || !nom.text.Contains(NOM_DE_LA_LIGNE)) throw new InvalidOperationException("la pause ne montre pas la ligne « " + NOM_DE_LA_LIGNE + " » : « " + (nom != null ? nom.text : "aucune") + " »");
            if (pause.PageOuverte || !pause.Panneau.gameObject.activeInHierarchy) throw new InvalidOperationException("le panneau des lignes n'est pas à l'écran");
        }

        [ScenarioDeCapture("tranche", "b-arene")]
        static IEnumerator Arene(Camera camera)
        {
            var s = ScenarioRun.Retrouver();
            var pause = Retrouver<EcranDuTemps>();
            if (ScenarioRun.source == null || chemin == null || !pause.Ouvert || !pause.OuverteAuLancement)
                throw new InvalidOperationException("« a-premier-lancement » n'a pas laissé la pause du premier lancement ouverte : « b-arene » se joue après lui");

            // Reprendre la pause enregistre le fichier, avec les valeurs en cours.
            pause.Traiter(new EntreesDuTemps.Image { reprendre = true });
            if (pause.Ouvert || pause.OuverteAuLancement) throw new InvalidOperationException("reprendre ne ferme pas la pause du premier lancement");
            if (!File.Exists(chemin)) throw new InvalidOperationException("la pause reprise n'a pas écrit le fichier de préférences : " + chemin);
            if (s.heros.CombatSuspendu) throw new InvalidOperationException("le combat reste suspendu après la reprise de la pause");

            // Le second lancement lit le fichier : la pause reste fermée.
            s.horloge.UtiliserLesPreferences(PreferencesDuTemps.Lire(s.horloge.reglages, chemin));
            if (!s.horloge.Preferences.FichierLu) throw new InvalidOperationException("le fichier écrit par la pause ne se relit pas : " + chemin);
            if (pause.OuvrirAuLancement()) throw new InvalidOperationException("la pause s'ouvre au second lancement, fichier lu");
            if (pause.Ouvert) throw new InvalidOperationException("la pause est ouverte au second lancement, fichier lu");
            for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;

            // L'arène habillée attend : les deux cercles au sol, le héros à sa place, la caméra à son écart de jeu.
            if (pause.Ouvert) throw new InvalidOperationException("la pause se rouvre sur l'arène");
            if (s.run.Partie || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("l'arène n'attend pas : " + s.salle.Etat);
            if (s.salle.CercleRetire || s.salle.Cercle == null || !s.salle.Cercle.enabled) throw new InvalidOperationException("le cercle de la run ne se voit pas");
            if (!s.boss.CercleOuvert || s.boss.RenduDuCercle == null || !s.boss.RenduDuCercle.enabled) throw new InvalidOperationException("le cercle du boss ne se voit pas");
            if (Vector3.Distance(s.heros.transform.position, placeDeDepart) > TOLERANCE_M) throw new InvalidOperationException("le héros a quitté sa place de départ : " + s.heros.transform.position + " au lieu de " + placeDeDepart);
            if (Vector3.Distance(camera.transform.position - s.heros.transform.position, ScenarioRun.ecartDeJeu) > TOLERANCE_M) throw new InvalidOperationException("la caméra n'est pas à son écart de jeu du héros");
            ScenarioRun.VerifierQueCelaSeVoit(camera, s, "le cercle de la run", s.salle.depart.position);
            ScenarioRun.VerifierQueCelaSeVoit(camera, s, "le cercle du boss", s.boss.cercle.position);
            ScenarioRun.VerifierQueCelaSeVoit(camera, s, "le héros", s.heros.transform.position);
            if (s.seuil.Pose || s.seuil.FormeVisible || s.marchand.Pose) throw new InvalidOperationException("un objet est posé sur le seuil ou l'étal avant le départ de la run");
        }

        [ScenarioDeCapture("tranche", "c-combat")]
        static IEnumerator Combat(Camera camera)
        {
            var s = ScenarioRun.Retrouver();
            var panneau = Retrouver<PanneauDesCommandes>();
            if (ScenarioRun.source == null || s.run.Partie || s.salle.Etat != EtatDeLaSalle.Attente || Retrouver<EcranDuTemps>().Ouvert)
                throw new InvalidOperationException("« b-arene » n'a pas laissé l'arène en attente, la pause fermée : « c-combat » se joue après lui");
            var source = ScenarioRun.source;
            double duree = 60.0 / s.horloge.reglages.tempo;

            // Le héros entre dans le cercle au milieu d'un temps : la run part, et sa première salle s'ouvre sur le suivant.
            s.heros.Placer(s.salle.depart.position + Vector3.up * ScenarioRun.hauteurDuHeros);
            Physics.SyncTransforms();
            source.TempsDsp = s.horloge.Depart + (ScenarioRun.TEMPS_DE_L_ENTREE + 0.5) * duree;
            yield return null;
            if (!s.run.Partie) throw new InvalidOperationException("le héros dans le cercle ne fait pas partir la run");
            if (s.salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la première salle : " + s.salle.Etat);

            // L'horloge avance d'un temps par image jusqu'à ce qu'un ennemi de la salle soit entré.
            double temps = Math.Floor((source.TempsDsp - s.horloge.Depart) / duree);
            ControleDeLEnnemi ennemi = null;
            for (int tour = 0; ennemi == null; tour++)
            {
                if (tour > TEMPS_MAX_POUR_UN_ENNEMI) throw new InvalidOperationException("aucun ennemi n'entre dans la première salle en " + TEMPS_MAX_POUR_UN_ENNEMI + " temps : " + s.salle.VaguesParties + " vague(s) sur " + s.salle.NombreDeVagues);
                ennemi = s.salle.Ennemis.FirstOrDefault(e => e != null && e.Touchable);
                if (ennemi != null) break;
                temps += 1;
                source.TempsDsp = s.horloge.Depart + temps * duree;
                yield return null;
            }

            // Il est posé face au héros, à la distance où son coup le couvre, puis décide son attaque sur le temps qui vient.
            var reglages = ennemi.reglages;
            float distance = reglages.avanceDuDepart > 0 ? ScenarioCorps.DISTANCE_DU_TIREUR_M : reglages.porteeDeDeclenchement * ScenarioCorps.PART_DE_LA_PORTEE;
            var ici = s.heros.transform.position;
            var versLEnnemi = Vector3.right;
            s.heros.transform.rotation = Quaternion.LookRotation(versLEnnemi, Vector3.up);
            ennemi.Poser(new Vector3(ici.x, ennemi.transform.position.y, ici.z) + versLEnnemi * distance);
            ennemi.transform.rotation = Quaternion.LookRotation(-versLEnnemi, Vector3.up);
            ennemi.Automate.Eveiller();
            Physics.SyncTransforms();
            temps = Math.Floor((source.TempsDsp - s.horloge.Depart) / duree);
            for (int tour = 0; ennemi.Automate.Etat != EtatDeLEnnemi.Annonce; tour++)
            {
                if (tour > TEMPS_MAX_POUR_DECIDER) throw new InvalidOperationException("l'ennemi « " + reglages.type + " » n'annonce pas son coup en " + TEMPS_MAX_POUR_DECIDER + " temps : " + ennemi.Automate.Etat);
                source.TempsDsp = s.horloge.Depart + (temps + tour + 0.5) * duree;
                yield return null;
            }

            // L'horloge est menée à mi-annonce de son coup, et le corps est cadré.
            var attaque = ennemi.Automate.Attaque;
            double instant = attaque.Debut + (attaque.Frappe - attaque.Debut) * (double)ScenarioCorps.MILIEU_DE_L_ANNONCE;
            source.TempsDsp = s.horloge.Depart + instant * duree;
            for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;
            var gestes = ennemi.GetComponent<GestesDeLEnnemi>();
            if (gestes == null) throw new InvalidOperationException("l'ennemi « " + reglages.type + " » n'a pas ses gestes");
            ScenarioCorps.CadrerLeCorps(camera, ennemi.transform, ScenarioCorps.EnveloppeDeLEnnemi(gestes));
            for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;

            if (ennemi.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("l'ennemi « " + reglages.type + " » a quitté son annonce : " + ennemi.Automate.Etat);
            if (ennemi.CoupsResolus != 0 || s.heros.Tombe) throw new InvalidOperationException("un coup a frappé pendant la pose de l'ennemi « " + reglages.type + " »");
            if (Mathf.Abs(gestes.Part - ScenarioCorps.MILIEU_DE_L_ANNONCE) > ScenarioCorps.TOLERANCE_DE_LA_PART)
                throw new InvalidOperationException("l'ennemi « " + reglages.type + " » n'est pas à mi-annonce : sa part est " + gestes.Part);
            if (!(gestes.Ecart > ScenarioCorps.ECART_MINIMAL_M)) throw new InvalidOperationException("la pose de l'ennemi « " + reglages.type + " » ne déplace pas son corps : écart " + gestes.Ecart + " m");
            if (ennemi.Zone == null || !ennemi.Zone.Visible) throw new InvalidOperationException("la zone du coup de l'ennemi « " + reglages.type + " » ne se voit pas");
            ScenarioCorps.VerifierQueLeCorpsSeVoit(camera, "l'ennemi « " + reglages.type + " »", ScenarioCorps.EnveloppeDeLEnnemi(gestes));
            if (s.salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("la salle ne combat plus : " + s.salle.Etat);
            if (panneau.Visible || !panneau.RappelVisible) throw new InvalidOperationException("le panneau des commandes n'est pas replié en sa rangée d'icônes pendant le combat");
        }

        [ScenarioDeCapture("tranche", "d-seuil")]
        static IEnumerator Seuil(Camera camera)
        {
            var s = ScenarioRun.Retrouver();
            if (ScenarioRun.source == null || !s.run.Partie || s.salle.Etat != EtatDeLaSalle.Combat || s.run.NumeroDeLaSalle != 1)
                throw new InvalidOperationException("« c-combat » n'a pas laissé la première salle en combat : « d-seuil » se joue après lui");

            foreach (var image in ScenarioRun.NettoyerLaSalle()) yield return null;

            // La caméra reprend le regard du jeu, que le cadrage du corps a changé ; le héros aussi.
            camera.transform.rotation = regardDeLaCamera;
            s.heros.transform.rotation = regardDuHeros;
            foreach (var image in ScenarioRun.PoserLaPhoto(camera)) yield return null;

            var h = ScenarioHalte.Retrouver();
            h.carte.Actualiser();
            var objet = s.seuil.AuSol;
            if (!s.seuil.Pose || objet == null || !s.seuil.FormeVisible) throw new InvalidOperationException("la première salle nettoyée ne pose aucun objet sur le seuil");
            if (objet.Rarete < Rarete.Rare) throw new InvalidOperationException("le premier objet de la run n'est pas au moins rare : " + objet.Nom + " (" + objet.Rarete + ")");
            ScenarioRun.VerifierLesPortes(s);
            ScenarioRun.VerifierLesMots(s);
            ScenarioRun.VerifierLeBandeau(s, string.Format(BandeauDeLArene.PHRASE_DE_LA_SALLE, 1, s.run.NombreDeSalles) + BandeauDeLArene.SEPARATEUR + BandeauDeLArene.PHRASE_DE_LA_FIN);
            ScenarioRun.VerifierQueCelaSeVoit(camera, s, "l'objet du seuil", s.seuil.Forme.transform.position);
            ScenarioRun.VerifierQueLesPortesSeVoient(camera, s);

            // Le héros est à portée, à côté de l'objet : sa carte dit l'objet et ce qu'il remplace, sans le cacher.
            if (!s.seuil.HerosAPortee()) throw new InvalidOperationException("le héros posé près du seuil n'est pas à portée de l'objet");
            if (!h.carte.Visible || h.carte.DevantLEtal) throw new InvalidOperationException("la carte du butin ne se montre pas pour l'objet du seuil");
            string attendu = string.Join("\n", CarteDuButin.Lignes(objet, s.seuil.Emplacement, s.seuil.equipement.Porte(s.seuil.Emplacement), h.carte.Touches()));
            if (h.carte.Texte != attendu) throw new InvalidOperationException("la carte dit « " + h.carte.Texte.Replace("\n", " / ") + " » au lieu de « " + attendu.Replace("\n", " / ") + " »");
            if (!h.carte.Texte.Split('\n').Contains(TextesDuButin.NomEtRarete(objet))) throw new InvalidOperationException("la carte ne dit pas le nom et la rareté de l'objet : « " + h.carte.Texte.Replace("\n", " / ") + " »");
            ScenarioHalte.VerifierQueLaCarteSeVoit(camera, h, s.seuil.Forme);
            var herosAEcran = ScenarioRun.RectangleAEcran(camera, s.heros.Corps.bounds);
            var objetAEcran = ScenarioRun.RectangleAEcran(camera, ScenarioHalte.BornesDeLaForme(s.seuil.Forme, "l'objet du seuil"));
            if (herosAEcran.Overlaps(objetAEcran)) throw new InvalidOperationException("le héros " + herosAEcran + " cache l'objet du seuil " + objetAEcran);
        }

        [ScenarioDeCapture("tranche", "e-halte")]
        static IEnumerator Halte(Camera camera)
        {
            var s = ScenarioRun.Retrouver();
            if (ScenarioRun.source == null || !s.run.Partie || s.run.Run.Etat != EtatDeRun.SurLeSeuil || s.run.NumeroDeLaSalle != 1)
                throw new InvalidOperationException("« d-seuil » n'a pas laissé la première salle nettoyée : « e-halte » se joue après lui");

            foreach (var image in ScenarioRun.ALaHalte()) yield return null;
            foreach (var image in ScenarioRun.ResterALaHalte(s)) yield return null;
            camera.transform.position = s.heros.transform.position + ScenarioRun.ecartDeJeu;
            for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;

            var h = ScenarioHalte.Retrouver();
            h.carte.Actualiser();
            if (!s.run.EnHalte || !s.salle.EnHalte || s.salle.Etat != EtatDeLaSalle.Nettoyee) throw new InvalidOperationException("la run n'est pas à la halte : " + s.run.Run.Etat + ", " + s.salle.Etat);
            if (s.salle.EnnemisVivants != 0 || s.salle.VaguesParties != 0) throw new InvalidOperationException("un ennemi est dans la halte");
            if (s.seuil.Pose || s.seuil.FormeVisible || s.seuil.AuSol != null) throw new InvalidOperationException("un objet est posé sur le seuil de la halte");
            ScenarioRun.VerifierLeBandeau(s, BandeauDeLArene.PHRASE_DE_LA_HALTE);
            if (s.heros.PointsDeVie != s.heros.reglages.pointsDeVie) throw new InvalidOperationException("le héros n'a pas la vie pleine à la halte : " + s.heros.PointsDeVie + " sur " + s.heros.reglages.pointsDeVie);
            if (Vector3.Distance(s.heros.transform.position, s.run.PlaceDeDepart) > TOLERANCE_M) throw new InvalidOperationException("le héros n'est pas à sa place de départ : " + s.heros.transform.position + " au lieu de " + s.run.PlaceDeDepart);
            if (Vector3.Distance(camera.transform.position - s.heros.transform.position, ScenarioRun.ecartDeJeu) > TOLERANCE_M) throw new InvalidOperationException("la caméra n'est pas à son écart de jeu du héros");
            if (!h.marchand.Pose || h.marchand.Emplacements.Count == 0) throw new InvalidOperationException("la halte ne pose aucune place de l'étal : " + (h.marchand.Pose ? "étal vide" : "étal non posé"));
            if (!h.marchand.PlateauVisible) throw new InvalidOperationException("le plateau de l'étal ne se voit pas");
            ScenarioHalte.VerifierLesFormes(camera, h);
            ScenarioRun.VerifierLesPortes(s);
            ScenarioRun.VerifierLesMots(s);
            if (h.carte.Visible) throw new InvalidOperationException("la carte se montre alors que le héros est à sa place de départ : « " + h.carte.Texte.Replace("\n", " / ") + " »");
        }

        [ScenarioDeCapture("tranche", "f-boss")]
        static IEnumerator Boss(Camera camera)
        {
            var s = ScenarioRun.Retrouver();
            if (ScenarioRun.source == null || !s.run.EnHalte) throw new InvalidOperationException("« e-halte » n'a pas laissé la run à la halte : « f-boss » se joue après lui");

            // De la halte, la première porte à chaque fois, jusqu'à la troisième halte : la porte « boss » ne s'ouvre pas avant.
            int derniere = s.run.Plan.Series.Count - 1;
            for (int portes = 0; !(s.run.EnHalte && s.run.Run.Serie == derniere); portes++)
            {
                if (portes > s.run.NombreDeSalles + s.run.Plan.Haltes) throw new InvalidOperationException("la run n'arrive pas à sa troisième halte après " + portes + " porte(s)");
                if (s.run.Finie || !s.run.Partie) throw new InvalidOperationException("la run finit avant le boss : " + s.run.Run?.Etat);
                if (s.run.Run.Portes.Any(p => p.Destination == DestinationDePorte.Boss)) throw new InvalidOperationException("une porte « boss » s'ouvre avant la troisième halte : " + ScenarioRun.DirePortes(s));
                foreach (var image in ScenarioRun.PasserLaPorte(0)) yield return null;
                if (s.run.Run.Etat == EtatDeRun.EnSalle)
                    foreach (var image in ScenarioRun.NettoyerLaSalle()) yield return null;
            }
            foreach (var image in ScenarioRun.ResterALaHalte(s)) yield return null;
            if (s.run.Run.Portes.Count != 1 || s.run.Run.Portes[0].Destination != DestinationDePorte.Boss) throw new InvalidOperationException("la troisième halte n'a pas une seule porte, vers le boss : " + ScenarioRun.DirePortes(s));

            // Le héros passe la porte du boss : il garde sa vie, sa bourse et ce qu'il porte, et le morceau du boss part.
            int vie = s.heros.PointsDeVie;
            int cuivre = s.run.Cuivre;
            var porte = s.cases.equipement.Equipement.Portes.ToList();
            int numero = s.horloge.NumeroDuMorceau;
            foreach (var image in ScenarioRun.PasserLaPorte(0)) yield return null;
            if (s.horloge.NumeroDuMorceau != numero + 1 || s.horloge.ReglagesEnSections != s.boss.morceau) throw new InvalidOperationException("la porte du boss ne fait pas partir le morceau du boss");
            if (s.heros.PointsDeVie != vie || s.run.Cuivre != cuivre || !s.cases.equipement.Equipement.Portes.SequenceEqual(porte))
                throw new InvalidOperationException("la porte du boss ne laisse pas au héros sa vie, sa bourse et ce qu'il porte");
            if (s.salle.porte.Ouverte || s.salle.secondePorte.Ouverte) throw new InvalidOperationException("une porte reste ouverte face au boss");
            if (s.marchand.Pose) throw new InvalidOperationException("l'étal reste face au boss");

            // Le héros face au boss, au sud de son arrivée ; la première phase entre.
            s.heros.Placer(new Vector3(s.boss.arrivee.position.x, ScenarioRun.hauteurDuHeros, s.boss.arrivee.position.z - ScenarioRun.DISTANCE_DU_BOSS_M));
            Physics.SyncTransforms();
            for (int pas = 0; s.boss.Combat == null || s.boss.Combat.Phase < 0; pas++)
            {
                if (pas > ScenarioRun.PAS_MAX) throw new InvalidOperationException("le boss n'entre pas dans sa première phase");
                foreach (var image in ScenarioRun.UnPas(s, true)) yield return null;
            }
            ScenarioBoss.Cadrer(camera, ScenarioRun.PointsDuBossEtDuHeros(s));
            for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;

            ScenarioRun.VerifierLeBandeau(s, BandeauDeLArene.PHRASE_DU_BOSS);
            s.barre.Actualiser();
            if (!s.barre.Visible) throw new InvalidOperationException("la barre du boss ne se voit pas");
            if (s.barre.Fonds.Count != s.boss.Plan.Phases.Count || s.barre.Fonds.Count != 4) throw new InvalidOperationException("la barre du boss a " + s.barre.Fonds.Count + " part(s) au lieu de quatre");
            for (int i = 0; i < s.barre.Fonds.Count; i++)
                if (s.barre.Allumee(i) != (i == 0)) throw new InvalidOperationException("la part " + i + " de la barre est " + (s.barre.Allumee(i) ? "allumée" : "éteinte") + " pendant la première phase");
            if (s.boss.Corps == null || !s.boss.Corps.Visible) throw new InvalidOperationException("le corps du boss ne se voit pas");
            ScenarioRun.VerifierQueCelaSeVoit(camera, s, "le boss", s.boss.Corps.transform.position);
            ScenarioRun.VerifierQueCelaSeVoit(camera, s, "le héros", s.heros.transform.position);
            if (s.mots.Mots.Count != 0) throw new InvalidOperationException("un mot de porte se montre face au boss : " + string.Join(", ", s.mots.Mots));
        }

        [ScenarioDeCapture("tranche", "g-fin")]
        static IEnumerator Fin(Camera camera)
        {
            try
            {
                var s = ScenarioRun.Retrouver();
                if (ScenarioRun.source == null || !s.run.AuBoss || !s.boss.Engage || s.boss.Combat.Phase < 0) throw new InvalidOperationException("« f-boss » n'a pas laissé le boss engagé : « g-fin » se joue après lui");

                // Chaque part du boss est vidée d'un coup à l'image où sa phase entre, avant qu'aucun coup n'ait pu frapper.
                int videes = 0;
                for (int pas = 0; !s.boss.Vaincu; pas++)
                {
                    if (pas > ScenarioRun.PAS_MAX) throw new InvalidOperationException("le boss ne tombe pas : " + videes + " part(s) vidée(s)");
                    if (s.fin.Ouvert) throw new InvalidOperationException("l'écran de fin s'ouvre avant la chute du boss");
                    foreach (var image in ScenarioRun.UnPas(s, true)) yield return null;
                    var combat = s.boss.Combat;
                    if (s.boss.Vaincu || combat == null || combat.Phase != videes || combat.Chancelle) continue;
                    s.boss.Corps.Encaisser(s.heros.reglages, ScenarioRun.COUP_QUI_VIDE, true);
                    videes++;
                }
                if (videes != s.boss.Plan.Phases.Count) throw new InvalidOperationException("le boss tombe après " + videes + " part(s) au lieu de " + s.boss.Plan.Phases.Count);
                if (!s.run.Finie) throw new InvalidOperationException("le boss tombé ne finit pas la run");

                // La caméra reste celle du jeu : le héros, et elle à son écart.
                camera.transform.position = s.heros.transform.position + ScenarioRun.ecartDeJeu;
                for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;
                s.fin.Actualiser();
                s.bandeau.Actualiser();
                s.barre.Actualiser();

                if (!s.fin.Ouvert) throw new InvalidOperationException("le boss de la run tombé, l'écran de fin ne s'ouvre pas");
                if (s.fin.AuBoss) throw new InvalidOperationException("l'écran de fin s'ouvre comme celui du boss seul");
                if (s.fin.Titre == null || s.fin.Titre.text != EcranDeFin.TITRE) throw new InvalidOperationException("le titre de l'écran de fin est « " + (s.fin.Titre != null ? s.fin.Titre.text : "aucun") + " » au lieu de « " + EcranDeFin.TITRE + " »");
                string salles = string.Format(CultureInfo.InvariantCulture, EcranDeFin.PHRASE_DES_SALLES, s.run.NombreDeSalles);
                if (ScenarioRun.sallesNettoyees != s.run.NombreDeSalles) throw new InvalidOperationException(ScenarioRun.sallesNettoyees + " salle(s) nettoyée(s) sur " + s.run.NombreDeSalles);
                if (s.fin.Salles.text != salles || s.fin.Salles.text != "Salles jouées : 12") throw new InvalidOperationException("l'écran de fin dit « " + s.fin.Salles.text + " » au lieu de « Salles jouées : 12 »");
                if (s.fin.LigneDuBoss == null || s.fin.LigneDuBoss.text != EcranDeFin.TITRE_DU_BOSS || !s.fin.LigneDuBoss.gameObject.activeInHierarchy)
                    throw new InvalidOperationException("l'écran de fin ne dit pas « " + EcranDeFin.TITRE_DU_BOSS + " »");
                if (!Regex.IsMatch(s.fin.Duree.text, @"^Durée : \d+ min \d\d s$") || s.fin.SecondesJouees <= 0) throw new InvalidOperationException("l'écran de fin ne dit pas une durée : « " + s.fin.Duree.text + " »");
                if (!Regex.IsMatch(s.fin.Meilleur.text, @"^Meilleur combo : \d+$")) throw new InvalidOperationException("l'écran de fin ne dit pas un meilleur combo : « " + s.fin.Meilleur.text + " »");
                if (s.fin.Toile == null || !s.fin.Toile.enabled || !s.fin.Toile.gameObject.activeInHierarchy) throw new InvalidOperationException("la toile de l'écran de fin n'est pas à l'écran");
                if (s.bandeau.Visible) throw new InvalidOperationException("le bandeau parle sous l'écran de fin : « " + s.bandeau.Phrase + " »");
                if (s.barre.Visible) throw new InvalidOperationException("la barre du boss se voit sous l'écran de fin");
                if (s.mots.Mots.Count != 0 || (s.mots.Toile != null && s.mots.Toile.enabled)) throw new InvalidOperationException("les mots des portes se montrent sous l'écran de fin : " + string.Join(", ", s.mots.Mots));
            }
            finally
            {
                // Le fichier de préférences n'est pas celui du joueur : il ne survit pas à la dernière photo, ni à un échec.
                if (dossier != null && Directory.Exists(dossier)) Directory.Delete(dossier, true);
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
