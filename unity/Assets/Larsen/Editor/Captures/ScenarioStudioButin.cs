using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Le butin habillé par le catalogue du Studio (groupe « studio-butin » : `-larsenScenario studio-butin`), deux photos
    // dans l'ordre de leur nom ; ce que la première laisse, la seconde le reprend. La scène, la run, le seuil, l'étal et
    // l'habilleur sont ceux du jeu : l'habilleur n'existe que si le catalogue livré n'est pas vide, et le gilet de cuir brut
    // est l'objet dont il porte le modèle. L'horloge audio est figée et le temps du jeu arrêté : rien ne dépend de la cadence
    // de la capture ; personne ne marche, les ennemis tombent d'un coup. La caméra garde sa rotation de la scène et recule
    // le long de son axe de visée vers ce qu'elle montre.
    //   - « a-seuil » : la run part du cercle, la première salle est nettoyée, et le gilet est posé sur le seuil à la place de
    //     l'objet que la run y avait mis : il se montre par son modèle sur son socle teint de la couleur du commun, le cube
    //     de la forme éteint. Elle échoue si la scène n'a pas d'habilleur, si le fichier d'objets n'a pas le gilet, si la forme
    //     n'a pas de modèle actif dont un rendu est allumé, si le socle manque ou n'est pas teint de la couleur du commun, si
    //     le cube est encore allumé, ou si l'objet est hors du champ de la caméra.
    //   - « b-etal » : le héros équipe le gilet sur le seuil, joue la première série jusqu'à la halte en n'équipant que les
    //     objets d'un autre emplacement que lui, pose sa bourse au prix de la place du gilet, se place devant elle et
    //     l'achète ; le gilet est alors sur l'étal, à sa place, par son modèle sur son socle teint du commun, et le héros
    //     revient à son départ. Un autre objet de l'étal reste un cube teint. Elle échoue si l'étal n'a pas de place à
    //     l'emplacement du gilet, si l'achat est refusé, si le gilet n'est pas sur la place, si sa forme n'est pas habillée
    //     comme au seuil, si aucune autre place ne montre un cube teint sans modèle, ou si une place est hors du champ.
    static class ScenarioStudioButin
    {
        const string NOM_DU_GILET = "gilet-de-cuir-brut";
        const int IMAGES_DE_POSE = 10;
        // La distance de la caméra à l'objet du seuil : un objet de quelques dizaines de centimètres se voit bien, avec son
        // socle.
        const float DISTANCE_DU_SEUIL_M = 6.5f;
        // La distance de la caméra au milieu de l'étal : toutes les places tiennent dans la photo.
        const float DISTANCE_DE_L_ETAL_M = 9.5f;

        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");

        [ScenarioDeCapture("studio-butin", "a-seuil")]
        static IEnumerator Seuil(Camera camera)
        {
            foreach (var image in ScenarioHalte.DemarrerLaRun(camera)) yield return null;
            var s = ScenarioHalte.Retrouver();
            foreach (var image in ScenarioHalte.NettoyerLaSalle()) yield return null;

            var habilleur = Object.FindFirstObjectByType<HabilleurStudio>();
            if (habilleur == null) throw new InvalidOperationException("le catalogue du Studio n'a pas habillé la scène");
            var butin = s.seuil.equipement.Butin;
            var gilet = butin.Trouver(NOM_DU_GILET);
            if (gilet == null) throw new InvalidOperationException("le fichier d'objets n'a pas « " + NOM_DU_GILET + " »");
            if (gilet.Rarete != Rarete.Commun) throw new InvalidOperationException("le gilet n'est pas commun : " + gilet.Rarete);

            s.seuil.Poser(gilet);
            if (!s.seuil.Pose || s.seuil.AuSol != gilet || !s.seuil.FormeVisible) throw new InvalidOperationException("le gilet posé ne se montre pas sur le seuil");
            // Le gilet sort de la neige en `TempsDApparitionDeLaRecompense` temps de l'horloge audio : ils passent, puis une image,
            // avant d'habiller la forme et de cadrer sur elle.
            ScenarioHalte.source.TempsDsp += s.salle.reglages.TempsDApparitionDeLaRecompense * 60.0 / s.horloge.reglages.tempo;
            yield return null;
            habilleur.AppliquerAuButin();

            var forme = s.seuil.Forme;
            camera.transform.position = forme.transform.position - camera.transform.forward * DISTANCE_DU_SEUIL_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            VerifierQueLaFormeEstHabillee(s.seuil, forme, "l'objet du seuil");
            var bornes = ScenarioHalte.BornesDeLaForme(forme, "l'objet du seuil");
            ScenarioHalte.VerifierQueCelaSeVoit(camera, s.salle, "l'objet du seuil", forme.transform.position);
            ScenarioHalte.VerifierQueCelaSeVoit(camera, s.salle, "le modèle de l'objet du seuil", bornes.center);
        }

        [ScenarioDeCapture("studio-butin", "b-etal")]
        static IEnumerator Etal(Camera camera)
        {
            var s = ScenarioHalte.Retrouver();
            if (ScenarioHalte.source == null || !s.seuil.Pose || s.seuil.AuSol == null || s.seuil.AuSol.Nom != NOM_DU_GILET)
                throw new InvalidOperationException("« a-seuil » n'a pas laissé le gilet sur le seuil : « b-etal » se joue après lui");
            var habilleur = Object.FindFirstObjectByType<HabilleurStudio>();
            if (habilleur == null) throw new InvalidOperationException("le catalogue du Studio n'a pas habillé la scène");
            var gilet = s.seuil.AuSol;
            string emplacement = gilet.Emplacement;

            // Le héros va sur le seuil et équipe le gilet.
            s.heros.Placer(new Vector3(s.seuil.Seuil.x, ScenarioHalte.hauteurDuHeros, s.seuil.Seuil.z));
            Physics.SyncTransforms();
            if (!s.seuil.Equiper() || s.seuil.equipement.Porte(emplacement) != gilet) throw new InvalidOperationException("le héros sur le seuil n'équipe pas le gilet");

            // La première série jusqu'à la halte : il équipe les objets des autres emplacements, et garde le gilet.
            Action<ScenarioHalte.Scene> auSeuil = scene =>
            {
                var objet = scene.seuil.AuSol;
                if (objet != null && objet.Emplacement != emplacement) ScenarioHalte.EquiperAuSeuil(scene);
            };
            var prises = new List<string>();
            foreach (var image in ScenarioHalte.PremiereSerie(s, true, auSeuil, prises)) yield return null;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            if (s.salle.EnnemisVivants != 0 || s.salle.VaguesParties != 0) throw new InvalidOperationException("un ennemi est dans la halte");
            if (!s.marchand.Pose || s.marchand.Emplacements.Count == 0) throw new InvalidOperationException("la halte ne pose aucune place de l'étal : " + (s.marchand.Pose ? "étal vide" : "étal non posé"));
            if (!s.marchand.Emplacements.Contains(emplacement))
                throw new InvalidOperationException("l'étal n'a pas d'armure à vendre : pas de place à l'emplacement « " + emplacement + " » du gilet, places [" + string.Join(", ", s.marchand.Emplacements) + "]");
            if (s.marchand.equipement.Porte(emplacement) != gilet) throw new InvalidOperationException("le héros ne porte plus le gilet à la halte (portes prises : [" + string.Join(", ", prises) + "])");

            // La bourse paie juste la place du gilet ; le héros se place devant elle et l'achète : le gilet reste sur l'étal.
            var aVendre = s.marchand.ObjetDe(emplacement);
            int prix = s.marchand.PrixDe(emplacement);
            if (aVendre == null || s.marchand.Achete(emplacement) || prix < 0) throw new InvalidOperationException("l'étal n'a rien à vendre à l'emplacement « " + emplacement + " » du gilet");
            s.run.Run.Bourse.Vider();
            s.run.Run.Bourse.Ajouter(prix);
            foreach (var image in ScenarioHalte.PoserLeHerosDevant(camera, s, emplacement)) yield return null;
            if (!s.marchand.Echanger()) throw new InvalidOperationException("le bouton devant la place du gilet n'achète pas (" + prix + " cuivre pour une bourse de " + s.run.Cuivre + ")");
            if (s.marchand.equipement.Porte(emplacement) != aVendre) throw new InvalidOperationException("l'emplacement « " + emplacement + " » ne porte pas l'objet acheté");
            if (s.marchand.ObjetDe(emplacement) != gilet) throw new InvalidOperationException("l'étal ne montre pas le gilet à la place de « " + emplacement + " »");

            // Le héros retourne à son départ : la photo montre l'étal, sans lui ni la carte.
            s.heros.Placer(s.salle.depart.position + Vector3.up * ScenarioHalte.hauteurDuHeros);
            Physics.SyncTransforms();
            habilleur.AppliquerAuButin();

            var milieu = Vector3.zero;
            foreach (string place in s.marchand.Emplacements) milieu += s.marchand.PositionDe(place);
            milieu /= s.marchand.Emplacements.Count;
            float hauteur = s.seuil.reglages.hauteurDeLObjet;
            camera.transform.position = milieu + Vector3.up * hauteur - camera.transform.forward * DISTANCE_DE_L_ETAL_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            s.carte.Actualiser();

            if (!s.marchand.FormeVisible(emplacement)) throw new InvalidOperationException("la forme du gilet ne se voit pas sur l'étal");
            if (s.marchand.ObjetDe(emplacement) != gilet) throw new InvalidOperationException("l'étal ne montre pas le gilet à la place de « " + emplacement + " »");
            VerifierQueLaFormeEstHabillee(s.seuil, s.marchand.FormeDe(emplacement), "le gilet de l'étal");

            int cubes = s.marchand.Emplacements.Count(place => place != emplacement && EstUnCubeTeint(s, place));
            if (cubes == 0) throw new InvalidOperationException("aucune autre place de l'étal ne montre un cube teint sans modèle : la photo ne prouve pas que le reste du butin garde sa forme simple");

            foreach (string place in s.marchand.Emplacements)
                ScenarioHalte.VerifierQueCelaSeVoit(camera, s.salle, "la place de « " + place + " »", s.marchand.PositionDe(place) + Vector3.up * hauteur);
            var bornes = ScenarioHalte.BornesDeLaForme(s.marchand.FormeDe(emplacement), "le gilet de l'étal");
            ScenarioHalte.VerifierQueCelaSeVoit(camera, s.salle, "le modèle du gilet de l'étal", bornes.center);
        }

        // La forme montre un objet commun par son modèle : un enfant actif dont un rendu est allumé, posé sur un socle teint
        // de la couleur du commun, le cube propre de la forme éteint.
        static void VerifierQueLaFormeEstHabillee(ButinDuSeuil teintes, GameObject forme, string nom)
        {
            var attendue = teintes.CouleurDe(Rarete.Commun);
            if (attendue.a <= 0) throw new InvalidOperationException("les réglages du butin ne donnent aucune couleur au commun");
            if (forme == null || !forme.activeInHierarchy) throw new InvalidOperationException(nom + " n'est pas montré");
            var modele = forme.transform.Find(HabilleurStudio.NOM_MODELE);
            if (modele == null || !modele.gameObject.activeInHierarchy || !modele.GetComponentsInChildren<Renderer>().Any(r => r.enabled))
                throw new InvalidOperationException(nom + " n'a pas de modèle « " + HabilleurStudio.NOM_MODELE + " » actif dont un rendu est allumé");
            var socle = forme.transform.Find(HabilleurStudio.NOM_SOCLE);
            var renduDuSocle = socle != null ? socle.GetComponent<MeshRenderer>() : null;
            if (renduDuSocle == null || !renduDuSocle.enabled) throw new InvalidOperationException(nom + " n'a pas son socle « " + HabilleurStudio.NOM_SOCLE + " » allumé");
            var bloc = new MaterialPropertyBlock();
            renduDuSocle.GetPropertyBlock(bloc);
            if (bloc.isEmpty) throw new InvalidOperationException("le socle de " + nom + " n'est pas teint");
            var couleur = bloc.GetColor(COULEUR);
            if (couleur != attendue) throw new InvalidOperationException("le socle de " + nom + " a la couleur " + couleur + " au lieu de " + attendue + ", celle du commun");
            var propre = forme.GetComponent<MeshRenderer>();
            if (propre != null && propre.enabled) throw new InvalidOperationException("le cube de " + nom + " est encore allumé sous son modèle");
        }

        // La place montre un objet par son cube : allumé, sans modèle ni socle, teint de la couleur de sa rareté.
        static bool EstUnCubeTeint(ScenarioHalte.Scene s, string place)
        {
            var objet = s.marchand.ObjetDe(place);
            var forme = s.marchand.FormeDe(place);
            if (objet == null || forme == null || !s.marchand.FormeVisible(place)) return false;
            if (forme.transform.Find(HabilleurStudio.NOM_MODELE) != null || forme.transform.Find(HabilleurStudio.NOM_SOCLE) != null) return false;
            var rendu = forme.GetComponent<MeshRenderer>();
            if (rendu == null || !rendu.enabled) return false;
            var attendue = s.seuil.CouleurDe(objet.Rarete);
            var bloc = new MaterialPropertyBlock();
            rendu.GetPropertyBlock(bloc);
            return attendue.a > 0 && !bloc.isEmpty && bloc.GetColor(COULEUR) == attendue;
        }
    }
}
