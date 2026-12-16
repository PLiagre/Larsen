using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // La salle qui se joue (groupe « salle » : `-larsenScenario salle`), sept photos dans l'ordre de leur nom ; ce que
    // l'une pose reste pour la suivante. La salle est celle de la scène, avec son fichier, la salle du jeu, la run
    // débranchée, comme le bandeau et le panneau des commandes : la salle se joue seule, et ils la disent seule, sans rang de
    // salle. Rien n'est fabriqué à la main, les ennemis entrent par ses vagues. Un point se voit s'il tombe dans la photo hors de l'interface ; sinon il a son
    // repère au bord.
    //   - « a-depart » : toute l'arène, de loin. La salle attend : son cercle de départ, ses quatre entrées, sa porte
    //     fermée dans le bord nord, le mannequin qui porte son nom, et aucun ennemi. Le bandeau, sans run, n'a rien à dire
    //     tant que la salle attend : il est caché.
    //   - « a-mannequin » : avec la caméra de jeu. Le héros a frappé le mannequin d'un vrai coup hors du temps : son nom se
    //     tait et le chiffre du coup s'écrit au-dessus de lui (`ScenarioMannequin`). La salle attend
    //     toujours ; la photo suivante remet le mannequin et le combo à zéro avant de la lancer.
    //   - « b-compte » : avec la caméra de jeu, depuis le cercle, au milieu du premier temps du compte. Le bandeau dit
    //     « Vague 1 dans 8 temps », les deux entrées de la vague sont déjà allumées, et
    //     celle que l'écran ne montre pas (la nord-ouest) a son repère au bord gauche.
    //   - « b-compte-sous-les-jauges » : le même instant, le héros déplacé dans l'arène, et la caméra avec lui, pour que
    //     l'entrée nord-est allumée passe sous les jauges du coin haut gauche : elle a son repère au bord de l'interface,
    //     la pointe vers elle, et aucun losange ne couvre l'interface.
    //   - « c-premiere-vague » : la première vague vient d'entrer. Un de ses ennemis, rapproché, se voit et n'a pas de
    //     repère ; l'autre, encore à son entrée hors de l'écran, a le sien au bord. Le bandeau dit « Vague 1 sur 3 ».
    //   - « d-deuxieme-vague » : avec la caméra de jeu. Un ennemi de la première vague est tombé, et la deuxième est
    //     entrée aussitôt, avant la fin de la première. Un ennemi de contact annonce son coup sur le héros, le tireur
    //     annonce son tir depuis son entrée, le troisième approche. Le bandeau dit « Vague 2 sur 3 ».
    //   - « e-nettoyee » : toute l'arène, de loin. Le dernier ennemi de la troisième vague est tombé : la porte est
    //     ouverte, le bandeau dit « Nettoyée ».
    // L'horloge audio est figée et le temps du jeu arrêté : les vagues, les zones et les tirs, qui ne lisent que l'horloge
    // audio, ne dépendent pas de la cadence de la capture ; personne ne marche, et aucun coup ne frappe.
    static class ScenarioSalle
    {
        const int IMAGES_DE_POSE = 10;
        const int FREQUENCE = 48000;
        // La caméra garde sa rotation de la scène et recule le long de son axe de visée, vers le milieu de l'arène : à
        // cette distance, les quatre coins du sol tiennent dans l'image.
        const float DISTANCE_DE_L_ARENE_M = 56f;
        // Le temps du morceau au milieu duquel le héros entre dans le cercle.
        const int TEMPS_DE_L_ENTREE = 2;
        // Là où le héros se bat pour la photo, dans l'arène ; l'ennemi qui annonce se pose à cette part de sa portée de
        // déclenchement, celui qui approche à cette distance.
        static readonly Vector3 PLACE_DU_COMBAT = new Vector3(2.5f, 0, -2.5f);
        const float PART_DE_LA_PORTEE = 0.8f;
        const float DISTANCE_DE_L_APPROCHE_M = 5.5f;
        // L'instant de la photo, en part d'un temps avant la première frappe.
        const double AVANT_LA_FRAPPE = 0.25;
        // L'entrée que le cercle montre tout contre les jauges : en se déplaçant, le héros la fait passer dessous.
        const string ENTREE_SOUS_LES_JAUGES = "nord-est";
        // Les écarts tolérés sur la place d'un repère, en pixels, et sur son sens, en degrés.
        const float TOLERANCE_PX = 0.5f;
        const float TOLERANCE_DEG = 1f;

        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        static SourceAudioFigee source;
        static Vector3 ecartDeJeu;
        static int sorties;
        static float hauteurDuHeros;
        static long tempsDeLaPremiere;

        [ScenarioDeCapture("salle", "a-depart")]
        static IEnumerator Depart(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var bandeau = Retrouver<BandeauDeLArene>();
            var porte = salle.porte;
            if (salle.heros != controle || porte == null) throw new InvalidOperationException("la salle ne suit pas le héros, ou n'a pas de porte");

            // La porte franchie ne recharge pas la scène sous les photos : la sortie compte ses appels. La run est
            // débranchée : la salle joue son propre fichier, la salle du jeu, d'un bout à l'autre.
            sorties = 0;
            salle.Sortir = () => sorties++;
            salle.AvantDOuvrir = null;
            bandeau.run = null;
            Retrouver<PanneauDesCommandes>().run = null;
            ecartDeJeu = camera.transform.position - controle.transform.position;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (salle.Refus != null) throw new InvalidOperationException("la salle du jeu est refusée : " + salle.Refus);
            if (salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la salle n'attend pas au départ : " + salle.Etat);
            if (Object.FindObjectsByType<ControleDeLEnnemi>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(e => !e.EnReserve))
                throw new InvalidOperationException("un ennemi est dans l'arène avant que la salle soit lancée");
            if (salle.Cercle == null || !salle.Cercle.enabled) throw new InvalidOperationException("le cercle de départ ne se voit pas");
            foreach (var entree in salle.entrees)
                if (entree.GetComponentsInChildren<Renderer>().Length != 1) throw new InvalidOperationException("l'entrée " + entree.name + " n'a pas son repère");
            if (porte.Ouverte || !SeVoitFermee(porte)) throw new InvalidOperationException("la porte n'est pas fermée au départ");
            var mannequin = Retrouver<Mannequin>();
            if (mannequin.Ecrit != Mannequin.NOM || mannequin.Toile == null || !mannequin.Toile.enabled)
                throw new InvalidOperationException("le mannequin ne porte pas son nom au départ : « " + mannequin.Ecrit + " »");
            bandeau.Actualiser();
            if (bandeau.Visible || bandeau.Phrase.Length != 0) throw new InvalidOperationException("sans run, le bandeau parle alors que la salle attend : « " + bandeau.Phrase + " »");

            camera.transform.position = -camera.transform.forward * DISTANCE_DE_L_ARENE_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueToutSeVoit(camera, salle, porte);
        }

        [ScenarioDeCapture("salle", "a-mannequin")]
        static IEnumerator ApresUnCoupSurLeMannequin(Camera camera)
        {
            var salle = Retrouver<ControleDeLaSalle>();
            var coup = ScenarioMannequin.Frapper(camera, ecartDeJeu);
            while (coup.MoveNext()) yield return coup.Current;
            if (salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("frapper le mannequin a lancé la salle : " + salle.Etat);
        }

        [ScenarioDeCapture("salle", "b-compte")]
        static IEnumerator Compte(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var bandeau = Retrouver<BandeauDeLArene>();
            if (salle.horloge != horloge) throw new InvalidOperationException("la salle ne joue pas sur le morceau de la scène");
            if (salle.Donnees == null || salle.Donnees.Vagues.Count < 2) throw new InvalidOperationException("la salle du jeu n'a pas deux vagues");
            if (salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la salle n'attend plus avant d'être lancée : " + salle.Etat);
            // Le coup de la photo d'avant ne suit pas la salle : le mannequin et le combo repartent de zéro.
            Retrouver<Mannequin>().Remettre();
            Retrouver<ComboDuHeros>().Remettre();

            Time.timeScale = 0f;
            source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            double duree = 60.0 / horloge.reglages.tempo;
            hauteurDuHeros = controle.transform.position.y;

            // Le héros entre dans le cercle au milieu d'un temps : la salle s'ouvre sur le suivant. La caméra de jeu le suit
            // depuis là.
            controle.Placer(salle.depart.position + Vector3.up * hauteurDuHeros);
            Physics.SyncTransforms();
            camera.transform.position = controle.transform.position + ecartDeJeu;
            source.TempsDsp = horloge.Depart + (TEMPS_DE_L_ENTREE + 0.5) * duree;
            yield return null;
            if (salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la salle : " + salle.Etat);
            if (salle.TempsDOuverture != TEMPS_DE_L_ENTREE + 1) throw new InvalidOperationException("la salle ne s'ouvre pas sur le temps suivant : " + salle.TempsDOuverture);
            if (salle.EnnemisVivants != 0) throw new InvalidOperationException("des ennemis entrent à l'ouverture");
            var premiere = salle.Donnees.Vagues[0];
            tempsDeLaPremiere = salle.TempsDOuverture + premiere.TempsApres;
            if (salle.TempsAvantLaProchaineVague != premiere.TempsApres) throw new InvalidOperationException("à l'ouverture, le compte ne part pas du délai de la première vague : " + salle.TempsAvantLaProchaineVague);

            // Au milieu du premier temps du compte : les entrées de la vague sont déjà allumées.
            long reste = premiere.TempsApres;
            source.TempsDsp = horloge.Depart + (tempsDeLaPremiere - reste + 0.5) * duree;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (salle.VaguesParties != 0) throw new InvalidOperationException("la première vague est entrée pendant le compte");
            if (salle.TempsAvantLaProchaineVague != reste) throw new InvalidOperationException("le compte dit " + salle.TempsAvantLaProchaineVague + " au lieu de " + reste);
            bandeau.Actualiser();
            string compte = PhraseDuBandeau(null, string.Format(BandeauDeLArene.PHRASE_DU_COMPTE, reste));
            if (bandeau.Phrase != compte) throw new InvalidOperationException("le bandeau ne dit pas « " + compte + " » : « " + bandeau.Phrase + " »");
            var attendues = premiere.Ennemis.Select(e => e.Entree).Distinct().ToList();
            var allumees = salle.EntreesAllumees.Select(e => e.name).ToList();
            if (allumees.Count != attendues.Count || attendues.Any(n => !allumees.Contains(n)))
                throw new InvalidOperationException("les entrées allumées sont " + string.Join(", ", allumees) + " au lieu de " + string.Join(", ", attendues));
            foreach (var entree in salle.EntreesAllumees)
                if (entree.GetComponentInChildren<Renderer>().sharedMaterial != salle.matiereDuCercle) throw new InvalidOperationException("l'entrée allumée " + entree.name + " n'a pas la matière du cercle");
            int reperees = VerifierLesReperes(camera, salle, salle.EntreesAllumees.Select(e => (e.name, e.position)));
            if (reperees == 0) throw new InvalidOperationException("aucune entrée allumée n'est hors de l'écran : la photo ne montre pas de repère au bord");
        }

        [ScenarioDeCapture("salle", "b-compte-sous-les-jauges")]
        static IEnumerator CompteSousLesJauges(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var bandeau = Retrouver<BandeauDeLArene>();
            if (source == null || salle.Etat != EtatDeLaSalle.Combat || salle.VaguesParties != 0) throw new InvalidOperationException("la salle n'est pas restée dans son compte");
            var entree = salle.EntreesAllumees.FirstOrDefault(e => e.name == ENTREE_SOUS_LES_JAUGES);
            if (entree == null) throw new InvalidOperationException("l'entrée " + ENTREE_SOUS_LES_JAUGES + " n'est pas allumée pendant le compte");
            var interfaceDeLaPhoto = Interface(salle);
            var sol = RetrouverLObjet("Sol").GetComponent<Renderer>().bounds;
            float rayon = controle.Corps.radius;
            var ouElleEst = PanneauDesCommandes.PointALEcran(camera, Capture.LARGEUR, Capture.HAUTEUR, entree.position);

            // Le héros se déplace de l'écart entre l'entrée et le point du sol que la caméra voit sous une jauge : la caméra,
            // qui le suit sans tourner, voit alors l'entrée là. Le point visé est celui de la jauge le plus proche de l'entrée,
            // sur la ligne du milieu de la jauge, à une demi-hauteur de ses bouts. Les jauges sont essayées dans l'ordre (la
            // vie, l'ultime, la rangée du combo) : la première que le héros atteint sans quitter le sol est prise.
            var jauges = new[]
            {
                JaugeDeVie.Rectangle(controle.reglages, Capture.HAUTEUR),
                JaugeDeLUltime.Rectangle(controle.reglages, Capture.HAUTEUR),
                CompteurDuCombo.RectangleDeLaRangee(controle.reglages, Retrouver<ComboDuHeros>().reglages, Capture.HAUTEUR),
            };
            Rect jauge = default;
            Vector3 place = default;
            bool trouvee = false;
            foreach (var candidate in jauges)
            {
                float demiHauteur = candidate.height / 2f;
                var vise = new Vector2(Mathf.Clamp(ouElleEst.x, candidate.xMin + demiHauteur, candidate.xMax - demiHauteur), candidate.center.y);
                var ecart = entree.position - AuSol(camera, vise, entree.position.y);
                ecart.y = 0;
                var essai = controle.transform.position + ecart;
                if (essai.x - rayon < sol.min.x || essai.x + rayon > sol.max.x || essai.z - rayon < sol.min.z || essai.z + rayon > sol.max.z) continue;
                jauge = candidate;
                place = essai;
                trouvee = true;
                break;
            }
            if (!trouvee) throw new InvalidOperationException("pour cacher l'entrée sous une jauge, le héros sortirait de l'arène");
            controle.Placer(place);
            Physics.SyncTransforms();
            camera.transform.position = controle.transform.position + ecartDeJeu;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (salle.VaguesParties != 0) throw new InvalidOperationException("la première vague est entrée pendant la pose");
            var ecran = PanneauDesCommandes.PointALEcran(camera, Capture.LARGEUR, Capture.HAUTEUR, entree.position);
            if (!jauge.Contains(ecran)) throw new InvalidOperationException("l'entrée " + entree.name + " ne passe pas sous la jauge visée : " + ecran + " (jauge " + jauge + ")");
            VerifierLesReperes(camera, salle, salle.EntreesAllumees.Select(e => (e.name, e.position)));
            var siens = salle.Reperes.Montres.Where(m => Vector3.Distance(m.point, entree.position) < 1e-3f).ToList();
            if (siens.Count != 1) throw new InvalidOperationException("l'entrée cachée sous la jauge a " + siens.Count + " repère(s)");
            var repere = siens[0].place;
            var reglages = salle.reglages;
            float retrait = reglages.margeDesReperesAuBord + reglages.tailleDUnRepereAuBord / 2f;
            bool auBord = interfaceDeLaPhoto.Any(r => SurLePourtour(Rect.MinMaxRect(r.xMin - retrait, r.yMin - retrait, r.xMax + retrait, r.yMax + retrait), repere.Position));
            if (!auBord) throw new InvalidOperationException("le repère de l'entrée cachée n'est pas au bord de l'interface : " + repere.Position);
            var sens = ecran - new Vector2(Capture.LARGEUR, Capture.HAUTEUR) / 2f;
            float pointe = Mathf.DeltaAngle(repere.Angle, Mathf.Atan2(sens.y, sens.x) * Mathf.Rad2Deg);
            if (Mathf.Abs(pointe) > TOLERANCE_DEG) throw new InvalidOperationException("le repère de l'entrée cachée ne pointe pas vers elle : " + pointe + "° d'écart");
            bandeau.Actualiser();
            string compte = PhraseDuBandeau(null, string.Format(BandeauDeLArene.PHRASE_DU_COMPTE, salle.TempsAvantLaProchaineVague));
            if (bandeau.Phrase != compte) throw new InvalidOperationException("le bandeau ne dit pas « " + compte + " » : « " + bandeau.Phrase + " »");
        }

        [ScenarioDeCapture("salle", "c-premiere-vague")]
        static IEnumerator PremiereVague(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var bandeau = Retrouver<BandeauDeLArene>();
            if (source == null || salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("la salle n'est pas restée lancée");
            double duree = 60.0 / horloge.reglages.tempo;
            // Le héros revient dans le cercle, la caméra avec lui : la vague entre comme pour celui qui l'a lancée sans bouger.
            controle.Placer(salle.depart.position + Vector3.up * hauteurDuHeros);
            Physics.SyncTransforms();
            camera.transform.position = controle.transform.position + ecartDeJeu;

            // La première vague entre sur son temps, pas avant.
            var premiere = salle.Donnees.Vagues[0];
            source.TempsDsp = horloge.Depart + (tempsDeLaPremiere - 0.5) * duree;
            yield return null;
            if (salle.VaguesParties != 0) throw new InvalidOperationException("la première vague entre avant son temps");
            source.TempsDsp = horloge.Depart + tempsDeLaPremiere * duree;
            yield return null;
            if (salle.VaguesParties != 1 || salle.EnnemisVivants != premiere.Ennemis.Count)
                throw new InvalidOperationException("la première vague n'est pas entrée sur son temps : " + salle.VaguesParties + " vague(s), " + salle.EnnemisVivants + " ennemi(s)");
            if (salle.EntreesAllumees.Count != 0) throw new InvalidOperationException("la vague entrée, ses entrées restent allumées");

            // Celui qui entre à l'écran se rapproche du héros ; celui qui entre hors de l'écran reste à son entrée. Le temps
            // du jeu figé, personne ne marche ni ne décide.
            var visibles = salle.Ennemis.Where(e => Placer(camera, e.transform.position).Visible).ToList();
            var caches = salle.Ennemis.Where(e => !Placer(camera, e.transform.position).Visible).ToList();
            if (visibles.Count == 0 || caches.Count == 0)
                throw new InvalidOperationException("la vague entre avec " + visibles.Count + " ennemi(s) à l'écran et " + caches.Count + " hors de l'écran : la photo ne montre pas les deux");
            var proche = visibles[0];
            var versLui = Vector3.ProjectOnPlane(proche.transform.position - controle.transform.position, Vector3.up).normalized;
            Deplacer(proche, controle.transform.position + versLui * DISTANCE_DE_L_APPROCHE_M);
            Physics.SyncTransforms();
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (salle.Ennemis.Any(e => e.Automate.Etat != EtatDeLEnnemi.Approche)) throw new InvalidOperationException("un ennemi de la première vague n'approche plus pendant la pose");
            if (salle.Ennemis.Any(e => e.CoupsResolus != 0)) throw new InvalidOperationException("un coup a frappé pendant la pose");
            int reperes = VerifierLesReperes(camera, salle, salle.Ennemis.Select(e => (e.reglages.type, e.transform.position)));
            if (reperes != caches.Count) throw new InvalidOperationException(reperes + " ennemi(s) repéré(s) au lieu des " + caches.Count + " hors de l'écran");
            if (!Placer(camera, proche.transform.position).Visible) throw new InvalidOperationException("l'ennemi rapproché ne se voit pas");
            bandeau.Actualiser();
            string attendue = PhraseDuBandeau(null, string.Format(BandeauDeLArene.PHRASE_DE_LA_VAGUE, 1, salle.NombreDeVagues));
            if (bandeau.Phrase != attendue) throw new InvalidOperationException("le bandeau ne dit pas « " + attendue + " » : « " + bandeau.Phrase + " »");
        }

        [ScenarioDeCapture("salle", "d-deuxieme-vague")]
        static IEnumerator DeuxiemeVague(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var bandeau = Retrouver<BandeauDeLArene>();
            var panneau = Retrouver<PanneauDesCommandes>();
            if (source == null || salle.VaguesParties != 1) throw new InvalidOperationException("la première vague n'est pas restée entrée");
            double duree = 60.0 / horloge.reglages.tempo;

            // Des ennemis de la première tombent jusqu'à ce qu'il en reste assez peu : la deuxième entre aussitôt.
            var deuxieme = salle.Donnees.Vagues[1];
            while (salle.EnnemisVivants > deuxieme.EnnemisRestants)
            {
                // Un ennemi encore dans la neige ne se touche pas : seuls ceux qui en sont sortis tombent.
                var cible = salle.Ennemis.FirstOrDefault(e => e.Touchable);
                if (cible == null) throw new InvalidOperationException("aucun ennemi de la première vague ne se touche : elle est encore dans la neige");
                Abattre(cible, controle);
            }
            int restes = salle.EnnemisVivants;
            source.TempsDsp = horloge.Depart + (tempsDeLaPremiere + 1) * duree;
            yield return null;
            if (salle.VaguesParties != 2) throw new InvalidOperationException("la deuxième vague n'entre pas quand il reste " + restes + " ennemi(s)");
            if (restes == 0) throw new InvalidOperationException("la deuxième vague attend que la première soit finie : la photo ne montre pas l'enchaînement");
            if (salle.EnnemisVivants != restes + deuxieme.Ennemis.Count) throw new InvalidOperationException("la deuxième vague n'a pas tous ses ennemis");

            // Le combat se pose pour la photo : le héros dans l'arène, un ennemi de mêlée à portée, les autres de mêlée en
            // approche, le tireur à son entrée.
            controle.Placer(PLACE_DU_COMBAT + Vector3.up * hauteurDuHeros);
            camera.transform.position = controle.transform.position + ecartDeJeu;
            var droite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            var haut = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            var melee = salle.Ennemis.Where(e => !(e.reglages.avanceDuDepart > 0)).ToList();
            var tireurs = salle.Ennemis.Where(e => e.reglages.avanceDuDepart > 0).ToList();
            if (melee.Count < 2 || tireurs.Count < 1) throw new InvalidOperationException("la deuxième vague ne mêle pas la mêlée et le tir : " + melee.Count + " de mêlée, " + tireurs.Count + " tireur(s)");
            var proche = melee[0];
            Deplacer(proche, PLACE_DU_COMBAT + (haut - droite).normalized * (proche.reglages.porteeDeDeclenchement * PART_DE_LA_PORTEE));
            for (int i = 1; i < melee.Count; i++)
                Deplacer(melee[i], PLACE_DU_COMBAT - (droite + haut * (i - 1)).normalized * DISTANCE_DE_L_APPROCHE_M);
            Physics.SyncTransforms();

            // Chacun décide au milieu d'un temps ; la photo se prend un quart de temps avant la première frappe.
            long decision = tempsDeLaPremiere + 2;
            source.TempsDsp = horloge.Depart + (decision + 0.5) * duree;
            yield return null;
            var tireur = tireurs[0];
            if (proche.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("l'ennemi à portée n'annonce pas son coup : " + proche.Automate.Etat);
            if (tireur.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("le tireur n'annonce pas son tir depuis son entrée : " + tireur.Automate.Etat);
            double instant = Math.Min(proche.Automate.Attaque.Frappe, tireur.Automate.Attaque.Frappe) - AVANT_LA_FRAPPE;
            source.TempsDsp = horloge.Depart + instant * duree;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (proche.Zone == null || !proche.Zone.Visible) throw new InvalidOperationException("la zone de l'ennemi à portée ne se voit pas");
            if (tireur.Zone == null || !tireur.Zone.Visible) throw new InvalidOperationException("le couloir du tireur ne se voit pas");
            var ou = controle.transform.position;
            if (!proche.Automate.Attaque.Touche(new Vector2(ou.x, ou.z), controle.Corps.radius)) throw new InvalidOperationException("le héros n'est pas dans la zone de l'ennemi à portée");
            if (!tireur.Automate.Attaque.Touche(new Vector2(ou.x, ou.z), controle.Corps.radius)) throw new InvalidOperationException("le héros n'est pas dans le couloir du tireur");
            if (salle.Ennemis.Any(e => e.CoupsResolus != 0)) throw new InvalidOperationException("un coup a frappé pendant la pose");
            if (controle.PointsDeVie != controle.reglages.pointsDeVie) throw new InvalidOperationException("le héros a perdu de la vie pendant la pose");
            foreach (var ennemi in salle.Ennemis)
            {
                if (!DansLaPhoto(camera, ennemi.transform.position, out var vu)) throw new InvalidOperationException("l'ennemi " + ennemi.reglages.type + " ne se voit pas, hors de la photo ou sous l'interface : " + vu);
            }
            // Tous se voient, aucun sous l'interface : aucun repère au bord.
            if (VerifierLesReperes(camera, salle, salle.Ennemis.Select(e => (e.reglages.type, e.transform.position))) != 0)
                throw new InvalidOperationException("un ennemi de la deuxième vague est repéré alors qu'il devait se voir");
            if (salle.Reperes.Montres.Count != 0) throw new InvalidOperationException("un repère reste au bord alors que tout se voit");
            if (salle.VaguesParties != 2) throw new InvalidOperationException("une troisième vague est entrée pendant la pose");
            if (salle.Cercle.enabled) throw new InvalidOperationException("le cercle de départ reste pendant le combat");
            if (panneau.Visible) throw new InvalidOperationException("le panneau des commandes reste sur le combat");
            if (salle.porte.Ouverte) throw new InvalidOperationException("la porte est ouverte alors que des ennemis vivent");
            bandeau.Actualiser();
            string attendue = PhraseDuBandeau(null, string.Format(BandeauDeLArene.PHRASE_DE_LA_VAGUE, 2, salle.NombreDeVagues));
            if (bandeau.Phrase != attendue) throw new InvalidOperationException("le bandeau ne dit pas « " + attendue + " » : « " + bandeau.Phrase + " »");
        }

        [ScenarioDeCapture("salle", "e-nettoyee")]
        static IEnumerator Nettoyee(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var bandeau = Retrouver<BandeauDeLArene>();
            var porte = salle.porte;
            if (source == null || salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("la salle n'est pas restée en combat");
            double duree = 60.0 / horloge.reglages.tempo;
            double temps = (source.TempsDsp - horloge.Depart) / duree;

            // Tout ce qui vit tombe, image après image : les vagues qui restent entrent, puis tombent à leur tour. La porte
            // reste fermée tant qu'un ennemi vit ou qu'une vague n'est pas partie.
            // Un ennemi encore dans la neige ne se touche pas : chaque vague peut demander, en plus de son temps, ceux de sa
            // sortie.
            int neige = salle.catalogue.types.Max(t => t.tempsDeLaMarque + t.tempsDeLaSortie);
            for (int tour = 0; tour < salle.NombreDeVagues * (1 + neige) + 2 && salle.Etat == EtatDeLaSalle.Combat; tour++)
            {
                if (porte.Ouverte) throw new InvalidOperationException("la porte s'ouvre alors que la salle est en combat");
                foreach (var ennemi in salle.Ennemis.ToList()) Abattre(ennemi, controle);
                temps = Math.Floor(temps) + 1;
                source.TempsDsp = horloge.Depart + temps * duree;
                yield return null;
            }

            if (salle.Etat != EtatDeLaSalle.Nettoyee) throw new InvalidOperationException("tous les ennemis tombés, la salle n'est pas nettoyée : " + salle.Etat);
            if (salle.VaguesParties != salle.NombreDeVagues) throw new InvalidOperationException("la salle est nettoyée sans que toutes ses vagues soient parties");
            // Son corps s'ouvre à l'image du nettoyage ; elle, elle s'efface ensuite, sur l'horloge audio.
            if (!porte.Ouverte || porte.GetComponent<Collider>().enabled) throw new InvalidOperationException("la porte ne s'est pas ouverte : son corps arrête encore le héros");
            if (!porte.EnEffacement) throw new InvalidOperationException("la porte ouverte ne s'efface pas en un temps");
            // Les corps des derniers tombés restent à terre leur temps, sur l'horloge audio : elle avance jusqu'à leur départ,
            // et au moins jusqu'à la fin de l'effacement de la porte.
            double apresLEffacement = temps + salle.reglages.tempsDOuvertureDeLaPorte + 1;
            temps = Math.Max(Math.Floor(temps) + salle.catalogue.types.Max(t => t.tempsDuCorpsATerre) + 1, apresLEffacement);
            source.TempsDsp = horloge.Depart + temps * duree;
            camera.transform.position = -camera.transform.forward * DISTANCE_DE_L_ARENE_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (porte.EnEffacement || porte.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled))
                throw new InvalidOperationException("la porte ne s'est pas effacée : un rendu de la porte, son modèle compris, est encore allumé après son temps");

            if (Object.FindObjectsByType<ControleDeLEnnemi>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(e => !e.EnReserve))
                throw new InvalidOperationException("un ennemi tombé reste dans la salle nettoyée");
            if (Object.FindObjectsByType<ZoneDuDanger>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(z => z.ennemi == null || !z.ennemi.EnReserve))
                throw new InvalidOperationException("une zone du danger reste dans la salle nettoyée");
            if (sorties != 0) throw new InvalidOperationException("le héros est sorti de la salle sans franchir la porte");
            bandeau.Actualiser();
            string fin = PhraseDuBandeau(null, BandeauDeLArene.PHRASE_DE_LA_FIN);
            if (bandeau.Phrase != fin) throw new InvalidOperationException("le bandeau ne dit pas « " + fin + " » : « " + bandeau.Phrase + " »");
            if (!Retrouver<PanneauDesCommandes>().Visible) throw new InvalidOperationException("la salle nettoyée, le panneau des commandes ne revient pas");
        }

        // Ce que le bandeau dit de l'état `etat` (le texte des constantes, minuscule) : précédé du rang de la salle dans `run`
        // quand le bandeau lui est relié, sans run l'état seul ; la première lettre en majuscule. Rien tant que `etat` est
        // vide sans run : le bandeau est caché.
        internal static string PhraseDuBandeau(ControleDeLaRun run, string etat)
        {
            string phrase = etat;
            if (run != null)
            {
                phrase = string.Format(BandeauDeLArene.PHRASE_DE_LA_SALLE, run.NumeroDeLaSalle, run.NombreDeSalles);
                if (etat.Length > 0) phrase += BandeauDeLArene.SEPARATEUR + etat;
            }
            return phrase.Length > 0 ? char.ToUpperInvariant(phrase[0]) + phrase.Substring(1) : phrase;
        }

        // Fait tomber l'ennemi, comme un coup du héros qui lui retire toute sa vie.
        static void Abattre(ControleDeLEnnemi ennemi, ControleDuHeros controle) => ennemi.Encaisser(controle.reglages, ennemi.reglages.pointsDeVie);

        // Déplace l'ennemi au sol en `ou`, sans toucher à ce qu'il est : éveillé, il le reste.
        static void Deplacer(ControleDeLEnnemi ennemi, Vector3 ou)
        {
            ennemi.CorpsDeLEnnemi.enabled = false;
            ennemi.transform.position = new Vector3(ou.x, ennemi.transform.position.y, ou.z);
            ennemi.CorpsDeLEnnemi.enabled = true;
        }

        // Le cercle de départ, les quatre entrées et la porte tiennent dans la photo.
        static void VerifierQueToutSeVoit(Camera camera, ControleDeLaSalle salle, Porte porte)
        {
            var points = salle.entrees.Select(e => (e.name, e.position)).ToList();
            points.Add(("cercle de départ", salle.depart.position));
            points.Add(("porte", porte.transform.position));
            foreach (var (nom, point) in points)
            {
                if (!DansLaPhoto(camera, point, out var vu)) throw new InvalidOperationException(nom + " est hors de la photo : " + vu);
            }
        }

        // Vrai si `point` se voit dans la photo, à sa taille : l'aspect est celui de la photo, pas celui de la fenêtre. Un
        // point au-delà d'un bord, sous l'interface, ou derrière la caméra, ne se voit pas.
        static bool DansLaPhoto(Camera camera, Vector3 point, out Vector2 vu)
        {
            var place = Placer(camera, point);
            vu = place.Position;
            return place.Visible;
        }

        // Là où se montre `point` dans la photo : à l'écran hors de l'interface du héros de la salle, ou par son repère au
        // bord.
        static PlaceAuBord Placer(Camera camera, Vector3 point)
        {
            var salle = Retrouver<ControleDeLaSalle>();
            var reglages = salle.reglages;
            return ReperesAuBord.Placer(camera, Capture.LARGEUR, Capture.HAUTEUR, point, reglages.tailleDUnRepereAuBord, reglages.margeDesReperesAuBord,
                Interface(salle));
        }

        // Les rectangles de l'interface du héros de la salle, à la taille de la photo.
        static System.Collections.Generic.List<Rect> Interface(ControleDeLaSalle salle)
        {
            var heros = salle.heros;
            return ReperesAuBord.RectanglesDeLInterface(heros.reglages, heros.horloge != null ? heros.horloge.couches : null, salle.ReglagesDuButin, salle.Emplacements, Capture.LARGEUR, Capture.HAUTEUR);
        }

        // Les repères de la salle sur la photo : chaque point nommé qui ne se voit pas (hors de la photo, ou sous
        // l'interface) a son losange montré, au bord, et ce qui se voit n'en a pas ; aucun losange ne couvre l'interface.
        // Rend le nombre de points repérés.
        static int VerifierLesReperes(Camera camera, ControleDeLaSalle salle, System.Collections.Generic.IEnumerable<(string nom, Vector3 point)> points)
        {
            var reperes = salle.Reperes;
            if (reperes == null) throw new InvalidOperationException("la salle n'a pas ses repères au bord");
            if (Camera.main != camera) throw new InvalidOperationException("les repères suivent la caméra principale, pas celle de la photo");
            reperes.Actualiser(camera, Capture.LARGEUR, Capture.HAUTEUR);
            int reperees = 0;
            foreach (var (nom, point) in points)
            {
                bool montre = reperes.Montres.Any(m => Vector3.Distance(m.point, point) < 1e-3f);
                bool visible = Placer(camera, point).Visible;
                if (visible && montre) throw new InvalidOperationException(nom + " se voit et a pourtant un repère");
                if (!visible && !montre) throw new InvalidOperationException(nom + " ne se voit pas et n'a pas de repère");
                if (!visible) reperees++;
            }
            int actifs = reperes.Losanges.Count(l => l.gameObject.activeInHierarchy);
            if (actifs != reperes.Montres.Count) throw new InvalidOperationException(actifs + " losange(s) montré(s) pour " + reperes.Montres.Count + " repère(s)");
            if (reperees > 0 && (reperes.Toile == null || !reperes.Toile.enabled)) throw new InvalidOperationException("la toile des repères est cachée");
            // Le losange s'étend d'une demi-longueur autour de sa place, quel que soit son sens.
            float demi = salle.reglages.tailleDUnRepereAuBord / 2f;
            foreach (var rectangle in Interface(salle))
            {
                var couvert = Rect.MinMaxRect(rectangle.xMin - demi, rectangle.yMin - demi, rectangle.xMax + demi, rectangle.yMax + demi);
                foreach (var montre in reperes.Montres)
                    if (couvert.Contains(montre.place.Position)) throw new InvalidOperationException("un losange en " + montre.place.Position + " couvre l'interface " + rectangle);
            }
            return reperees;
        }

        // Le point à la hauteur `hauteur` que la caméra voit au point `ecran` de la photo : la projection des repères
        // dépliée, à l'aspect de la photo.
        static Vector3 AuSol(Camera camera, Vector2 ecran, float hauteur)
        {
            float tanY = Mathf.Tan(camera.fieldOfView / 2f * Mathf.Deg2Rad);
            float tanX = tanY * Capture.LARGEUR / Capture.HAUTEUR;
            float x = ecran.x / Capture.LARGEUR * 2f - 1f;
            float y = ecran.y / Capture.HAUTEUR * 2f - 1f;
            // La caméra regarde vers ses z négatifs.
            var sens = camera.cameraToWorldMatrix.MultiplyVector(new Vector3(x * tanX, y * tanY, -1f));
            var depart = camera.transform.position;
            if (!(sens.y < 0)) throw new InvalidOperationException("la caméra ne voit pas le sol en " + ecran);
            return depart + sens * ((hauteur - depart.y) / sens.y);
        }

        // Vrai si `p` est sur le pourtour de `r`, à la tolérance près.
        static bool SurLePourtour(Rect r, Vector2 p)
        {
            bool surUnCote = (Mathf.Abs(p.x - r.xMin) < TOLERANCE_PX || Mathf.Abs(p.x - r.xMax) < TOLERANCE_PX) && p.y >= r.yMin - TOLERANCE_PX && p.y <= r.yMax + TOLERANCE_PX;
            bool surLeHautOuLeBas = (Mathf.Abs(p.y - r.yMin) < TOLERANCE_PX || Mathf.Abs(p.y - r.yMax) < TOLERANCE_PX) && p.x >= r.xMin - TOLERANCE_PX && p.x <= r.xMax + TOLERANCE_PX;
            return surUnCote || surLeHautOuLeBas;
        }

        // Fermée, la porte se voit par son rendu propre, ou, quand un modèle la montre à la place de son pan de mur
        // (`FormeSimpleCachee`), par un rendu allumé sous ce modèle.
        static bool SeVoitFermee(Porte porte)
        {
            if (porte.TryGetComponent<Renderer>(out var propre) && propre.enabled) return true;
            if (!porte.FormeSimpleCachee) return false;
            var modele = porte.transform.Find(HabilleurStudio.NOM_MODELE);
            return modele != null && modele.GetComponentsInChildren<Renderer>().Any(r => r.enabled);
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }

        // L'objet de la scène nommé `nom`.
        static Transform RetrouverLObjet(string nom)
        {
            var trouve = GameObject.Find(nom);
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas d'objet " + nom);
            return trouve.transform;
        }
    }
}
