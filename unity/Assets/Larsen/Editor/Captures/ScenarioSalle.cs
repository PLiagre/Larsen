using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // La salle qui se joue (groupe « salle » : `-larsenScenario salle`), trois photos dans l'ordre de leur nom ; ce que
    // l'une pose reste pour la suivante. La salle est celle de la scène, avec son fichier : rien n'est fabriqué à la main,
    // les ennemis entrent par ses vagues.
    //   - « a-depart » : toute l'arène, de loin. La salle attend : son cercle de départ, ses quatre entrées, sa porte
    //     fermée dans le bord nord, le mannequin, et aucun ennemi. Le bandeau dit comment la lancer.
    //   - « b-deuxieme-vague » : avec la caméra de jeu. Le héros est entré dans le cercle, la première vague est entrée à
    //     son temps, un de ses ennemis est tombé, et la deuxième est entrée aussitôt, avant la fin de la première. Un
    //     ennemi de contact annonce son coup sur le héros, le tireur annonce son tir depuis son entrée, le troisième
    //     approche. Le bandeau dit « Vague 2 sur 3 ».
    //   - « c-nettoyee » : toute l'arène, de loin. Le dernier ennemi de la troisième vague est tombé : la porte est
    //     ouverte, le bandeau le dit.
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

        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        static SourceAudioFigee source;
        static Vector3 ecartDeJeu;
        static int sorties;

        [ScenarioDeCapture("salle", "a-depart")]
        static IEnumerator Depart(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var bandeau = Retrouver<BandeauDeLArene>();
            var porte = Retrouver<Porte>();
            if (salle.heros != controle || salle.porte != porte) throw new InvalidOperationException("la salle ne suit pas le héros ou la porte de la scène");

            // La porte franchie ne recharge pas la scène sous les photos : la sortie compte ses appels.
            sorties = 0;
            salle.Sortir = () => sorties++;
            ecartDeJeu = camera.transform.position - controle.transform.position;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (salle.Refus != null) throw new InvalidOperationException("la salle du jeu est refusée : " + salle.Refus);
            if (salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la salle n'attend pas au départ : " + salle.Etat);
            if (Object.FindObjectsByType<ControleDeLEnnemi>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length != 0)
                throw new InvalidOperationException("un ennemi est dans l'arène avant que la salle soit lancée");
            if (salle.Cercle == null || !salle.Cercle.enabled) throw new InvalidOperationException("le cercle de départ ne se voit pas");
            foreach (var entree in salle.entrees)
                if (entree.GetComponentsInChildren<Renderer>().Length != 1) throw new InvalidOperationException("l'entrée " + entree.name + " n'a pas son repère");
            if (porte.Ouverte || !porte.GetComponent<Renderer>().enabled) throw new InvalidOperationException("la porte n'est pas fermée au départ");
            bandeau.Actualiser();
            if (bandeau.Phrase != BandeauDeLArene.PHRASE_DE_L_ATTENTE) throw new InvalidOperationException("le bandeau ne dit pas comment lancer la salle : « " + bandeau.Phrase + " »");

            camera.transform.position = -camera.transform.forward * DISTANCE_DE_L_ARENE_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueToutSeVoit(camera, salle, porte);
        }

        [ScenarioDeCapture("salle", "b-deuxieme-vague")]
        static IEnumerator DeuxiemeVague(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var bandeau = Retrouver<BandeauDeLArene>();
            var panneau = Retrouver<PanneauDesCommandes>();
            if (salle.horloge != horloge) throw new InvalidOperationException("la salle ne joue pas sur le morceau de la scène");
            if (salle.Donnees == null || salle.Donnees.Vagues.Count < 2) throw new InvalidOperationException("la salle du jeu n'a pas deux vagues");

            Time.timeScale = 0f;
            source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            double duree = 60.0 / horloge.reglages.tempo;
            float hauteurDuHeros = controle.transform.position.y;

            // Le héros entre dans le cercle au milieu d'un temps : la salle s'ouvre sur le suivant.
            controle.Placer(salle.depart.position + Vector3.up * hauteurDuHeros);
            Physics.SyncTransforms();
            source.TempsDsp = horloge.Depart + (TEMPS_DE_L_ENTREE + 0.5) * duree;
            yield return null;
            if (salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la salle : " + salle.Etat);
            if (salle.TempsDOuverture != TEMPS_DE_L_ENTREE + 1) throw new InvalidOperationException("la salle ne s'ouvre pas sur le temps suivant : " + salle.TempsDOuverture);
            if (salle.EnnemisVivants != 0) throw new InvalidOperationException("des ennemis entrent à l'ouverture");

            // La première vague entre sur son temps, pas avant.
            var premiere = salle.Donnees.Vagues[0];
            long tempsDeLaPremiere = salle.TempsDOuverture + premiere.TempsApres;
            source.TempsDsp = horloge.Depart + (tempsDeLaPremiere - 0.5) * duree;
            yield return null;
            if (salle.VaguesParties != 0) throw new InvalidOperationException("la première vague entre avant son temps");
            source.TempsDsp = horloge.Depart + tempsDeLaPremiere * duree;
            yield return null;
            if (salle.VaguesParties != 1 || salle.EnnemisVivants != premiere.Ennemis.Count)
                throw new InvalidOperationException("la première vague n'est pas entrée sur son temps : " + salle.VaguesParties + " vague(s), " + salle.EnnemisVivants + " ennemi(s)");

            // Des ennemis de la première tombent jusqu'à ce qu'il en reste assez peu : la deuxième entre aussitôt.
            var deuxieme = salle.Donnees.Vagues[1];
            while (salle.EnnemisVivants > deuxieme.EnnemisRestants) Abattre(salle.Ennemis[0], controle);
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
                if (!DansLaPhoto(camera, ennemi.transform.position, out var vu)) throw new InvalidOperationException("l'ennemi " + ennemi.reglages.type + " est hors de la photo : " + vu);
            }
            if (salle.VaguesParties != 2) throw new InvalidOperationException("une troisième vague est entrée pendant la pose");
            if (salle.Cercle.enabled) throw new InvalidOperationException("le cercle de départ reste pendant le combat");
            if (panneau.Visible) throw new InvalidOperationException("le panneau des commandes reste sur le combat");
            if (salle.porte.Ouverte) throw new InvalidOperationException("la porte est ouverte alors que des ennemis vivent");
            bandeau.Actualiser();
            string attendue = string.Format(BandeauDeLArene.PHRASE_DE_LA_VAGUE, 2, salle.NombreDeVagues);
            if (bandeau.Phrase != attendue) throw new InvalidOperationException("le bandeau ne dit pas « " + attendue + " » : « " + bandeau.Phrase + " »");
        }

        [ScenarioDeCapture("salle", "c-nettoyee")]
        static IEnumerator Nettoyee(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var bandeau = Retrouver<BandeauDeLArene>();
            var porte = Retrouver<Porte>();
            if (source == null || salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("la salle n'est pas restée en combat");
            double duree = 60.0 / horloge.reglages.tempo;
            double temps = (source.TempsDsp - horloge.Depart) / duree;

            // Tout ce qui vit tombe, image après image : les vagues qui restent entrent, puis tombent à leur tour. La porte
            // reste fermée tant qu'un ennemi vit ou qu'une vague n'est pas partie.
            for (int tour = 0; tour < salle.NombreDeVagues + 2 && salle.Etat == EtatDeLaSalle.Combat; tour++)
            {
                if (porte.Ouverte) throw new InvalidOperationException("la porte s'ouvre alors que la salle est en combat");
                foreach (var ennemi in salle.Ennemis.ToList()) Abattre(ennemi, controle);
                temps = Math.Floor(temps) + 1;
                source.TempsDsp = horloge.Depart + temps * duree;
                yield return null;
            }

            if (salle.Etat != EtatDeLaSalle.Nettoyee) throw new InvalidOperationException("tous les ennemis tombés, la salle n'est pas nettoyée : " + salle.Etat);
            if (salle.VaguesParties != salle.NombreDeVagues) throw new InvalidOperationException("la salle est nettoyée sans que toutes ses vagues soient parties");
            if (!porte.Ouverte || porte.GetComponent<Renderer>().enabled || porte.GetComponent<Collider>().enabled) throw new InvalidOperationException("la porte ne s'est pas ouverte");
            camera.transform.position = -camera.transform.forward * DISTANCE_DE_L_ARENE_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (Object.FindObjectsByType<ControleDeLEnnemi>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length != 0)
                throw new InvalidOperationException("un ennemi tombé reste dans la salle nettoyée");
            if (Object.FindObjectsByType<ZoneDuDanger>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length != 0)
                throw new InvalidOperationException("une zone du danger reste dans la salle nettoyée");
            if (sorties != 0) throw new InvalidOperationException("le héros est sorti de la salle sans franchir la porte");
            bandeau.Actualiser();
            if (bandeau.Phrase != BandeauDeLArene.PHRASE_DE_LA_FIN) throw new InvalidOperationException("le bandeau ne dit pas que la porte est ouverte : « " + bandeau.Phrase + " »");
            if (!Retrouver<PanneauDesCommandes>().Visible) throw new InvalidOperationException("la salle nettoyée, le panneau des commandes ne revient pas");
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

        // Vrai si `point` se voit dans la photo, à sa taille : l'aspect est celui de la photo, pas celui de la fenêtre.
        static bool DansLaPhoto(Camera camera, Vector3 point, out Vector2 vu)
        {
            vu = PanneauDesCommandes.PointALEcran(camera, Capture.LARGEUR, Capture.HAUTEUR, point);
            return new Rect(0, 0, Capture.LARGEUR, Capture.HAUTEUR).Contains(vu);
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
