using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Larsen.Coeur;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Le répertoire et l'objet gardé, d'une run à l'autre (groupe « repertoire » : `-larsenScenario repertoire`), quatre photos
    // dans l'ordre de leur nom ; ce que l'une laisse dans la scène, la suivante le reprend. La scène, la run, la salle, le seuil,
    // le marchand, sa carte, l'écran de mort, les cases, la bourse et la pause sont ceux du jeu : rien n'est fabriqué à la main.
    // Le fichier du joueur vit dans un dossier temporaire neuf, que la dernière photo supprime : le joueur part de rien, son
    // répertoire est celui du départ du butin et rien n'est gardé.
    // La graine de la run est le nombre d'échantillons joués à l'image où le héros entre dans le cercle, sur l'horloge audio
    // figée. Avant d'entrer, le scénario la cherche : il avance l'horloge temps après temps, le héros hors du cercle, et joue à
    // chaque temps la première série avec une run du cœur menée à côté, qui fait exactement ce que le scénario fera ensuite en
    // scène (la salle nettoyée, l'objet du seuil équipé, la porte de `RegleDeLaPorte`, l'achat de l'objet nouveau). La graine est
    // bonne quand l'étal de la première halte dresse un seul objet hors du répertoire du départ, que la bourse le paie, et que le
    // héros en porte au moins deux une fois acheté. La scène joue les mêmes gestes sur la même graine : le cœur est le même, elle
    // dresse le même étal, et le scénario échoue si l'étal ou ce que le héros porte diffèrent de ce que le cœur a joué.
    //   - « a-etal-nouveau » : la première série jouée jusqu'à la halte, le héros devant l'objet nouveau de l'étal : la carte dit
    //     « nouveau » au bout de sa première ligne, la forme et la carte se voient, et le répertoire compte l'objet (« 10 sur 15 »).
    //     Les deux autres places de l'étal ne sont pas nouvelles. Elle échoue sans objet nouveau, sans la marque, ou si la forme ou
    //     la carte ne se voient pas.
    //   - « b-mort-je-garde » : le héros achète l'objet nouveau, passe la porte de la halte et tombe dans la salle suivante d'un
    //     coup donné à la main. L'écran de mort montre la rangée des objets portés (au moins deux), le plus rare entouré ; puis
    //     droite : le suivant est entouré. La ligne du répertoire dit « Répertoire : 10 sur 15 », et le délai de l'écran n'est pas
    //     passé : le choix change avant que le geste puisse valider. L'écran est tenu à l'arrêt, pour que le délai ne passe pas
    //     pendant la pose.
    //   - « c-depart-case-pleine » : le délai passé, le héros valide et se retrouve devant le cercle. Seule la case de l'objet
    //     choisi est pleine, à la couleur de sa rareté, les deux autres ont celle d'une case vide ; le compteur dit « 0 cuivre » ;
    //     la salle attend dans son cercle ; le fichier du joueur garde l'objet choisi. Les cases et la bourse sont à l'écran.
    //   - « d-pause-repertoire » : la pause ouverte, la ligne « Répertoire » validée : dix objets nommés, cinq cases de la couleur
    //     de l'inconnu sans nom, et le compte « 10 sur 15 ». La toile de la pause est à l'écran. Le dossier du fichier du joueur
    //     est supprimé après cette photo.
    // L'horloge audio est figée sur une sortie muette et le temps du jeu arrêté : rien ne dépend de la cadence de la capture.
    // Personne ne marche ; aucun coup ne frappe, sauf celui, à la main, qui fait tomber le héros.
    static class ScenarioRepertoire
    {
        // Les entrées dans le cercle essayées, un temps après l'autre, avant que le scénario dise qu'aucune graine ne convient.
        const int ESSAIS_DE_GRAINE = 400;
        // Le héros se tient à cette part du rayon du butin de la place de l'étal, à sa droite vue de la caméra : de là, il ne
        // cache pas l'objet sur la photo, et aucune autre place n'est plus proche.
        const float PART_DU_RAYON = 0.8f;
        // Le compte du répertoire que disent l'écran de mort et la pause : les neuf objets du départ et l'objet nouveau, sur les
        // quinze du butin.
        const string REPERTOIRE_ATTENDU = "Répertoire : 10 sur 15";
        const string COMPTE_ATTENDU = "10 sur 15";
        const string TYPE_QUI_FRAPPE = "contact";

        // Ce que le cœur a joué à côté sur la graine retenue.
        sealed class Essai
        {
            public ulong graine;
            // L'objet de chaque emplacement de l'étal à l'arrivée à la halte, dans l'ordre des emplacements ; nul sans objet.
            public Objet[] aVendre;
            // L'unique objet de l'étal hors du répertoire du départ, son prix, la bourse et ce que le héros porte avant et après
            // l'achat.
            public Objet nouveau;
            public int prix;
            public int bourseAvantAchat, bourseApresAchat;
            public Objet[] portesAvantAchat, portesApresAchat;
        }

        // La porte que le scénario prend, au cœur comme en scène : celle du cuivre la première fois qu'elle est proposée, puis celle
        // d'un objet quand il y en a une, sinon la première.
        sealed class RegleDeLaPorte
        {
            bool cuivrePris;

            public int Choisir(IReadOnlyList<PorteDeRun> portes)
            {
                int porte = cuivrePris ? -1 : Indice(portes, NatureDeRecompense.Cuivre);
                if (porte >= 0)
                {
                    cuivrePris = true;
                    return porte;
                }
                porte = Indice(portes, NatureDeRecompense.Objet);
                return porte >= 0 ? porte : 0;
            }

            // L'indice de la première porte vers une salle qui promet cette récompense ; -1 sans elle.
            static int Indice(IReadOnlyList<PorteDeRun> portes, NatureDeRecompense nature)
            {
                for (int i = 0; i < portes.Count; i++)
                    if (portes[i].Destination == DestinationDePorte.Salle && portes[i].Recompense.HasValue && portes[i].Recompense.Value.Nature == nature) return i;
                return -1;
            }
        }

        // Le dossier temporaire du fichier du joueur et son chemin.
        static string dossier;
        static string chemin;
        // Ce que le cœur a joué sur la graine retenue, et la place de l'objet nouveau à l'étal.
        static Essai essai;
        static string emplacementNouveau;
        // Ce que le héros portait à sa chute, dans l'ordre des emplacements, et l'objet que la run garde ensuite.
        static List<Objet> portesALaChute;
        static Objet garde;

        [ScenarioDeCapture("repertoire", "a-etal-nouveau")]
        static IEnumerator EtalNouveau(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var s = ScenarioRun.Retrouver();
            var carte = Retrouver<CarteDuButin>();
            VerifierLeCablage(s, carte, Retrouver<EcranDuTemps>());
            if (!s.run.Preparer()) throw new InvalidOperationException("la run ne peut pas se jouer : " + s.run.Refus);
            if (s.run.Plan.Garde < 1) throw new InvalidOperationException("le fichier de run ne laisse rien garder : le scénario ne prouve rien");
            if (s.run.Partie || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la run est déjà partie : « a-etal-nouveau » se joue depuis le départ de la scène");

            // Le fichier du joueur est neuf : il n'existe pas, le répertoire est celui du départ, rien n'est gardé ni porté.
            dossier = Path.Combine(Path.GetTempPath(), "larsen-repertoire-" + Guid.NewGuid().ToString("N"));
            chemin = Path.Combine(dossier, FichierDuJoueur.NOM_DU_FICHIER);
            if (File.Exists(chemin)) throw new InvalidOperationException("le fichier du joueur existe déjà : " + chemin);
            s.run.UtiliserLeFichierDuJoueur(chemin);
            var butin = s.run.equipement.Butin;
            var etat = s.run.EtatDuJoueur;
            if (s.run.FichierDuJoueurLu || File.Exists(chemin)) throw new InvalidOperationException("le fichier du joueur est lu alors qu'il n'existe pas");
            if (etat == null || etat.Repertoire.Count != butin.Depart.Count || !butin.Depart.All(etat.Connait) || etat.Gardes.Count != 0)
                throw new InvalidOperationException("le joueur neuf ne part pas du répertoire du départ du butin, rien de gardé : " + string.Join(", ", etat != null ? etat.Repertoire.Select(o => o.Nom) : new string[0]));
            if (s.run.equipement.Equipement.Portes.Count != 0) throw new InvalidOperationException("le héros porte un objet avant la run, sans objet gardé");

            ScenarioRun.ecartDeJeu = camera.transform.position - s.heros.transform.position;
            ScenarioRun.hauteurDuHeros = s.heros.transform.position.y;
            ScenarioRun.sallesNettoyees = 0;

            Time.timeScale = 0f;
            ScenarioRun.source = new ScenarioRun.SourceAudioFigee { TempsDsp = 1 };
            s.horloge.FabriqueDesSorties = (rang, audio) => new ScenarioRun.SortieMuette();
            s.horloge.UtiliserLesPreferences(new PreferencesDuTemps(s.horloge.reglages, null));
            if (!s.horloge.Demarrer(ScenarioRun.source)) throw new InvalidOperationException("le morceau ne part pas");
            s.horloge.Taire();
            if (s.seuil.Pose || s.seuil.FormeVisible || s.marchand.Pose) throw new InvalidOperationException("un objet est posé sur le seuil ou l'étal avant le départ de la run");

            // La graine : le héros attend hors du cercle pendant que l'horloge avance, le cœur joue la série de chaque candidate.
            essai = ChercherLaGraine(s);
            emplacementNouveau = essai.nouveau.Emplacement;
            if (s.run.Partie) throw new InvalidOperationException("la run part sans que le héros entre dans le cercle");

            // Le héros entre dans le cercle à l'instant de la graine : la run part sur elle.
            s.heros.Placer(s.salle.depart.position + Vector3.up * ScenarioRun.hauteurDuHeros);
            Physics.SyncTransforms();
            yield return null;
            if (!s.run.Partie) throw new InvalidOperationException("le héros dans le cercle ne fait pas partir la run");
            if (s.salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la première salle : " + s.salle.Etat);
            if (s.run.Run.Graine != essai.graine) throw new InvalidOperationException("la run part sur la graine " + s.run.Run.Graine + " au lieu de " + essai.graine + ", celle que le cœur a jouée");

            // La première série, jusqu'à la halte : chaque salle nettoyée, l'objet du seuil équipé, puis la porte de la règle.
            var regle = new RegleDeLaPorte();
            int sallesDeLaSerie = s.run.Plan.Series[0].SallesJouees;
            for (int salles = 1; ; salles++)
            {
                if (salles > sallesDeLaSerie) throw new InvalidOperationException("la première série ne mène pas à la halte après " + sallesDeLaSerie + " salle(s) : " + ScenarioRun.DirePortes(s));
                foreach (var image in ScenarioRun.NettoyerLaSalle()) yield return null;
                if (s.seuil.AuSol != null) EquiperAuSeuil(s);
                int porte = regle.Choisir(s.run.Run.Portes);
                bool versLaHalte = s.run.Run.Portes[porte].Destination == DestinationDePorte.Halte;
                foreach (var image in ScenarioRun.PasserLaPorte(porte)) yield return null;
                if (versLaHalte) break;
            }
            if (!s.run.EnHalte || !s.salle.EnHalte || s.salle.Etat != EtatDeLaSalle.Nettoyee) throw new InvalidOperationException("la porte de la dernière salle de la série ne mène pas à la halte : " + s.run.Run.Etat + ", " + s.salle.Etat);
            foreach (var image in ScenarioRun.ResterALaHalte(s)) yield return null;

            // L'étal et ce que le héros porte sont ceux que le cœur a joués à côté.
            if (!s.marchand.Pose || s.marchand.Emplacements.Count != butin.Emplacements.Count) throw new InvalidOperationException("la halte ne dresse pas une place par emplacement : " + DireLEtal(s));
            for (int i = 0; i < butin.Emplacements.Count; i++)
                if (!ReferenceEquals(s.marchand.ObjetDe(butin.Emplacements[i]), essai.aVendre[i]))
                    throw new InvalidOperationException("l'étal de la scène n'est pas celui du cœur sur la graine " + essai.graine + " : " + DireLEtal(s));
            if (!s.run.equipement.Equipement.Portes.SequenceEqual(essai.portesAvantAchat))
                throw new InvalidOperationException("le héros ne porte pas ce que le cœur lui a fait porter à la halte : " + string.Join(", ", s.run.equipement.Equipement.Portes.Select(o => o.Nom)));
            if (s.run.Cuivre != essai.bourseAvantAchat) throw new InvalidOperationException("la bourse dit " + s.run.Cuivre + " cuivre à la halte au lieu de " + essai.bourseAvantAchat + ", celle du cœur");
            ScenarioRun.VerifierLeBandeau(s, BandeauDeLArene.PHRASE_DE_LA_HALTE);
            if (!s.marchand.PlateauVisible) throw new InvalidOperationException("le plateau de l'étal ne se voit pas");

            // Le héros devant l'objet nouveau, la carte à l'écran.
            foreach (var image in PoserLeHerosDevant(camera, s, carte, emplacementNouveau)) yield return null;
            var objet = s.marchand.ObjetDe(emplacementNouveau);
            if (!ReferenceEquals(objet, essai.nouveau)) throw new InvalidOperationException("l'étal ne montre pas l'objet nouveau « " + essai.nouveau.Nom + " » à « " + emplacementNouveau + " » : " + DireLEtal(s));
            var nouveaux = s.marchand.Emplacements.Where(e => s.marchand.EstNouveau(e)).ToList();
            if (nouveaux.Count != 1 || nouveaux[0] != emplacementNouveau) throw new InvalidOperationException("l'étal dit nouveaux [" + string.Join(", ", nouveaux) + "] au lieu du seul « " + emplacementNouveau + " » : " + DireLEtal(s));
            if (!s.run.EstNouveau(objet) || etat.Connait(objet)) throw new InvalidOperationException("l'objet « " + objet.Nom + " » n'est pas nouveau pour la run");

            // La carte dit « nouveau » au bout de sa première ligne, teinte de la couleur de la marque.
            if (!carte.DevantLEtal) throw new InvalidOperationException("la carte ne décrit pas la place de l'étal devant laquelle le héros se tient");
            if (!carte.MarqueNouveau) throw new InvalidOperationException("la carte devant l'objet nouveau ne dit pas « " + TextesDuButin.NOUVEAU + " » : « " + carte.Texte.Replace("\n", " / ") + " »");
            string premiere = carte.Texte.Split('\n')[0];
            string attendue = TextesDuButin.NomEtRarete(objet, true);
            if (premiere != attendue) throw new InvalidOperationException("la première ligne de la carte est « " + premiere + " » au lieu de « " + attendue + " »");
            string marque = "<color=#" + ColorUtility.ToHtmlStringRGBA(carte.reglages.couleurDeLaMarqueNouveau) + ">" + TextesDuButin.NOUVEAU + "</color>";
            if (!carte.Affichage.text.Contains(marque)) throw new InvalidOperationException("« " + TextesDuButin.NOUVEAU + " » n'a pas la couleur de la marque : « " + carte.Affichage.text.Replace("\n", " / ") + " »");
            if (carte.Texte.Split('\n').Skip(1).Any(l => l.Contains(TextesDuButin.NOUVEAU))) throw new InvalidOperationException("« " + TextesDuButin.NOUVEAU + " » est écrit hors de la première ligne de la carte");

            // La forme et la carte se voient, le héros ne cache pas la forme.
            if (!s.marchand.FormeVisible(emplacementNouveau)) throw new InvalidOperationException("la forme de l'objet nouveau de « " + emplacementNouveau + " » ne se voit pas");
            var forme = s.marchand.FormeDe(emplacementNouveau);
            ScenarioHalte.VerifierQueCelaSeVoit(camera, s.salle, "l'objet nouveau de « " + emplacementNouveau + " »", forme.transform.position);
            ScenarioHalte.VerifierQueLaCarteSeVoit(camera, ScenarioHalte.Retrouver(), forme);
            var herosAEcran = ScenarioRun.RectangleAEcran(camera, s.heros.Corps.bounds);
            var formeAEcran = ScenarioRun.RectangleAEcran(camera, ScenarioHalte.BornesDeLaForme(forme, "l'objet nouveau de « " + emplacementNouveau + " »"));
            if (herosAEcran.Overlaps(formeAEcran)) throw new InvalidOperationException("le héros " + herosAEcran + " cache l'objet nouveau " + formeAEcran);
            if (s.run.Cuivre < essai.prix) throw new InvalidOperationException("la bourse (" + s.run.Cuivre + ") ne paie pas l'objet nouveau (" + essai.prix + ")");

            // Le répertoire de la run compte l'objet : le départ du butin, plus lui.
            int connus = butin.Depart.Count + 1;
            if (s.run.Repertoire.Count != connus || !s.run.Repertoire.Contains(objet)) throw new InvalidOperationException("le répertoire compte " + s.run.Repertoire.Count + " objet(s) au lieu de " + connus + " : l'objet nouveau n'y est pas à l'image de l'étal");
            if (connus != 10 || s.run.ObjetsDuButin.Count != 15) throw new InvalidOperationException("le compte du répertoire est « " + connus + " sur " + s.run.ObjetsDuButin.Count + " » au lieu de « 10 sur 15 »");
        }

        [ScenarioDeCapture("repertoire", "b-mort-je-garde")]
        static IEnumerator MortJeGarde(Camera camera)
        {
            var s = ScenarioRun.Retrouver();
            if (ScenarioRun.source == null || essai == null || !s.run.EnHalte || !s.marchand.Pose || s.marchand.EmplacementAPortee() != emplacementNouveau)
                throw new InvalidOperationException("« a-etal-nouveau » n'a pas laissé le héros devant l'objet nouveau de l'étal : « b-mort-je-garde » se joue après lui");

            // Le héros achète l'objet nouveau : le même achat que le cœur a joué à côté.
            if (!s.marchand.Echanger()) throw new InvalidOperationException("le bouton devant l'objet nouveau n'achète pas (" + essai.prix + " cuivre pour une bourse de " + s.run.Cuivre + ") : " + DireLEtal(s));
            var equipement = s.run.equipement.Equipement;
            if (s.run.Cuivre != essai.bourseApresAchat) throw new InvalidOperationException("la bourse dit " + s.run.Cuivre + " cuivre après l'achat au lieu de " + essai.bourseApresAchat);
            if (equipement.Porte(emplacementNouveau) != essai.nouveau) throw new InvalidOperationException("l'emplacement « " + emplacementNouveau + " » ne porte pas l'objet acheté");
            if (!equipement.Portes.SequenceEqual(essai.portesApresAchat)) throw new InvalidOperationException("le héros ne porte pas ce que le cœur lui a fait porter après l'achat : " + string.Join(", ", equipement.Portes.Select(o => o.Nom)));
            portesALaChute = equipement.Portes.ToList();
            if (portesALaChute.Count < 2) throw new InvalidOperationException("le héros ne porte que " + portesALaChute.Count + " objet : la rangée de l'écran de mort ne prouve rien");

            // Il passe la porte de la halte, et tombe dans la salle suivante d'un coup donné à la main.
            foreach (var image in ScenarioRun.PasserLaPorte(0)) yield return null;
            if (s.run.Run.Etat != EtatDeRun.EnSalle || s.salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("la porte de la halte ne mène pas à une salle en combat : " + s.run.Run.Etat + ", " + s.salle.Etat);
            if (!s.run.equipement.Equipement.Portes.SequenceEqual(portesALaChute)) throw new InvalidOperationException("le héros ne garde pas ce qu'il porte en passant la porte de la halte");

            // L'écran de mort lit le temps réel de la machine : tenu à l'arrêt, il n'avance que de ce que le scénario lui donne, et
            // son délai ne passe pas pendant la pose.
            s.mort.enabled = false;
            string auteur = s.salle.catalogue.Trouver(TYPE_QUI_FRAPPE).nomALEcran;
            s.heros.Recevoir(s.heros.PointsDeVie, auteur);
            if (!s.heros.Tombe) throw new InvalidOperationException("le héros n'est pas tombé");
            s.mort.Avancer(0, false, false);
            camera.transform.position = s.heros.transform.position + ScenarioRun.ecartDeJeu;
            for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;

            // La rangée montre les objets portés, le plus rare entouré.
            var mort = s.mort;
            if (!mort.Ouvert) throw new InvalidOperationException("le héros tombé, l'écran de mort ne s'ouvre pas");
            if (mort.Salle.text != string.Format(BandeauDeLArene.PHRASE_DE_LA_SALLE, s.run.NumeroDeLaSalle, s.run.NombreDeSalles))
                throw new InvalidOperationException("l'écran de mort ne dit pas la salle de la chute : « " + mort.Salle.text + " »");
            var rangee = mort.Rangee;
            if (rangee == null || !rangee.Visible) throw new InvalidOperationException("l'écran de mort ne montre pas la rangée des objets portés");
            if (!s.run.ObjetsDeLaFin.SequenceEqual(portesALaChute)) throw new InvalidOperationException("la run ne retient pas ce que le héros portait à sa chute : " + string.Join(", ", s.run.ObjetsDeLaFin.Select(o => o.Nom)));
            if (!rangee.Objets.SequenceEqual(portesALaChute)) throw new InvalidOperationException("la rangée montre [" + string.Join(", ", rangee.Objets.Select(o => o.Nom)) + "] au lieu de [" + string.Join(", ", portesALaChute.Select(o => o.Nom)) + "]");
            int plusRare = IndiceDuPlusRare(portesALaChute);
            VerifierLaRangee(s, rangee, portesALaChute, plusRare, "à l'ouverture");

            // Droite : le suivant est entouré, sans attendre le délai.
            mort.Avancer(0, false, false, 1);
            int suivant = (plusRare + 1) % portesALaChute.Count;
            VerifierLaRangee(s, rangee, portesALaChute, suivant, "après droite");
            VerifierLeFichierGarde(s, portesALaChute[suivant]);

            // La ligne du répertoire, celle des touches, et le délai pas encore passé : le geste ne valide pas encore.
            string deriveeDuCompte = string.Format(RangeeDesObjetsGardes.PHRASE_DU_REPERTOIRE, s.run.equipement.Butin.Depart.Count + 1, s.run.ObjetsDuButin.Count);
            if (rangee.Repertoire.text != REPERTOIRE_ATTENDU || rangee.Repertoire.text != deriveeDuCompte || !rangee.Repertoire.gameObject.activeInHierarchy)
                throw new InvalidOperationException("la ligne du répertoire dit « " + rangee.Repertoire.text + " » au lieu de « " + REPERTOIRE_ATTENDU + " »");
            string touches = string.Format(RangeeDesObjetsGardes.PHRASE_DU_CHOIX, EcranDeMort.LigneDuChoix(mort.Entrees));
            if (rangee.Touches.text != touches || !rangee.Touches.gameObject.activeInHierarchy) throw new InvalidOperationException("la ligne des touches du choix dit « " + rangee.Touches.text + " » au lieu de « " + touches + " »");
            if (mort.RelancePossible || mort.Ecoule >= s.heros.reglages.delaiAvantLaRelance) throw new InvalidOperationException("le délai de l'écran de mort est déjà passé : le choix ne change pas avant le geste qui valide");
            if (mort.Bouton.color != s.horloge.reglages.couleurDeLaFlecheEteinte) throw new InvalidOperationException("le bouton de relance est allumé avant la fin du délai");
            if (mort.Toile == null || !mort.Toile.enabled || !mort.Toile.gameObject.activeInHierarchy) throw new InvalidOperationException("la toile de l'écran de mort n'est pas à l'écran");
            if (mort.Panneau.rectTransform.rect.height > s.horloge.reglages.hauteurDeReference) throw new InvalidOperationException("le panneau de l'écran de mort, haut de " + mort.Panneau.rectTransform.rect.height + ", dépasse la toile, haute de " + s.horloge.reglages.hauteurDeReference);
        }

        [ScenarioDeCapture("repertoire", "c-depart-case-pleine")]
        static IEnumerator DepartCasePleine(Camera camera)
        {
            var s = ScenarioRun.Retrouver();
            var mort = s.mort;
            if (ScenarioRun.source == null || portesALaChute == null || !mort.Ouvert || mort.RelancePossible || !s.heros.Tombe || !s.run.FinNotee)
                throw new InvalidOperationException("« b-mort-je-garde » n'a pas laissé l'écran de mort ouvert, le délai pas passé : « c-depart-case-pleine » se joue après lui");
            garde = s.run.Choix;
            if (garde == null || !portesALaChute.Contains(garde)) throw new InvalidOperationException("la run n'a choisi aucun des objets que le héros portait à sa chute");
            var butin = s.run.equipement.Butin;

            // Le délai passe sans pression, puis un geste valide : le héros est relancé devant le cercle.
            mort.Avancer(s.heros.reglages.delaiAvantLaRelance, false, false);
            if (!mort.RelancePossible) throw new InvalidOperationException("le délai passé, le geste qui relance n'est pas lu");
            mort.Avancer(0, true, true);
            mort.enabled = true;
            if (s.heros.Tombe || mort.Ouvert) throw new InvalidOperationException("le geste qui valide ne relance pas le héros");
            camera.transform.position = s.heros.transform.position + ScenarioRun.ecartDeJeu;
            for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;
            s.bourse.Actualiser();
            s.cases.Actualiser();

            // La salle attend dans son cercle, le héros devant lui, la run n'est pas partie.
            if (s.run.Partie || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la relance ne ramène pas la première salle en attente : " + s.salle.Etat);
            if (s.salle.CercleRetire || s.salle.Cercle == null || !s.salle.Cercle.enabled) throw new InvalidOperationException("la salle ne montre pas son cercle après la relance");
            if (Vector3.Distance(s.heros.transform.position, s.run.PlaceDeDepart) > 1e-3f) throw new InvalidOperationException("le héros n'est pas à sa place de départ : " + s.heros.transform.position + " au lieu de " + s.run.PlaceDeDepart);
            ScenarioRun.VerifierQueCelaSeVoit(camera, s, "le cercle de la salle", s.salle.depart.position);
            ScenarioRun.VerifierQueCelaSeVoit(camera, s, "le héros", s.heros.transform.position);

            // Le héros ne porte que l'objet choisi : sa case est pleine, à la couleur de sa rareté, les autres sont vides.
            if (!s.run.equipement.Equipement.Portes.SequenceEqual(new[] { garde })) throw new InvalidOperationException("le héros relancé ne porte pas seulement l'objet choisi « " + garde.Nom + " » : " + string.Join(", ", s.run.equipement.Equipement.Portes.Select(o => o.Nom)));
            var pleine = s.seuil.CouleurDe(garde.Rarete);
            var vide = s.cases.reglages.couleurDUneCaseVide;
            if (pleine == vide) throw new InvalidOperationException("la couleur de la rareté de l'objet choisi est celle d'une case vide : la photo ne prouve rien");
            if (s.cases.Cases.Count != butin.Emplacements.Count) throw new InvalidOperationException("il n'y a pas une case par emplacement");
            int rang = butin.IndiceDeLEmplacement(garde.Emplacement);
            for (int i = 0; i < butin.Emplacements.Count; i++)
            {
                var attendue = i == rang ? pleine : vide;
                if (s.cases.Cases[i].color != attendue) throw new InvalidOperationException("la case « " + butin.Emplacements[i] + " » a la couleur " + s.cases.Cases[i].color + " au lieu de " + attendue + (i == rang ? ", celle de la rareté de « " + garde.Nom + " »" : ", celle d'une case vide"));
            }
            VerifierQueLesCasesSeVoient(s);

            // La bourse est vide, et se voit.
            if (s.bourse.Ecrit != "0 cuivre") throw new InvalidOperationException("le compteur dit « " + s.bourse.Ecrit + " » au lieu de « 0 cuivre »");
            ScenarioRun.VerifierQueLeCompteurSeVoit(s);

            // Le fichier du joueur garde l'objet choisi.
            VerifierLeFichierGarde(s, garde);
        }

        [ScenarioDeCapture("repertoire", "d-pause-repertoire")]
        static IEnumerator PauseRepertoire(Camera camera)
        {
            try
            {
                var s = ScenarioRun.Retrouver();
                var pause = Retrouver<EcranDuTemps>();
                if (ScenarioRun.source == null || garde == null || s.run.Partie || s.heros.Tombe || pause.Ouvert)
                    throw new InvalidOperationException("« c-depart-case-pleine » n'a pas laissé le héros devant son cercle, la pause fermée : « d-pause-repertoire » se joue après lui");
                var butin = s.run.equipement.Butin;

                pause.Ouvrir();
                if (!pause.Ouvert) throw new InvalidOperationException("la pause ne s'ouvre pas");
                pause.Choisir(LigneDeLEcran.Repertoire);
                if (pause.Ligne != LigneDeLEcran.Repertoire) throw new InvalidOperationException("la pause n'est pas sur la ligne « " + EcranDuTemps.TITRE_DU_REPERTOIRE + " » : " + pause.Ligne);
                pause.Valider();
                camera.transform.position = s.heros.transform.position + ScenarioRun.ecartDeJeu;
                for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;

                if (!pause.PageDuRepertoireOuverte) throw new InvalidOperationException("valider « " + EcranDuTemps.TITRE_DU_REPERTOIRE + " » n'ouvre pas la page du répertoire");
                if (pause.Toile == null || !pause.Toile.enabled || !pause.Toile.gameObject.activeInHierarchy) throw new InvalidOperationException("la toile de la pause n'est pas à l'écran");
                if (pause.PageDuRepertoire == null || !pause.PageDuRepertoire.gameObject.activeInHierarchy || pause.Panneau.gameObject.activeSelf) throw new InvalidOperationException("la page du répertoire n'est pas à l'écran à la place du panneau des lignes");
                if (pause.TitreDuRepertoire.text != EcranDuTemps.TITRE_DU_REPERTOIRE) throw new InvalidOperationException("le titre de la page dit « " + pause.TitreDuRepertoire.text + " » au lieu de « " + EcranDuTemps.TITRE_DU_REPERTOIRE + " »");

                // Dix objets connus, nommés, à la couleur de leur rareté ; cinq inconnus, à la couleur de l'inconnu, sans nom.
                var attendus = butin.Depart.Concat(new[] { essai.nouveau }).ToList();
                var objets = pause.ObjetsDuRepertoire;
                if (objets.Count != butin.Objets.Count || pause.CasesDuRepertoire.Count != objets.Count || pause.NomsDuRepertoire.Count != objets.Count)
                    throw new InvalidOperationException("la page montre " + objets.Count + " objet(s), " + pause.CasesDuRepertoire.Count + " case(s) et " + pause.NomsDuRepertoire.Count + " nom(s) pour " + butin.Objets.Count + " objet(s) au butin");
                var reglages = pause.reglagesDuButin;
                int nommes = 0, inconnus = 0;
                for (int i = 0; i < objets.Count; i++)
                {
                    bool connu = attendus.Contains(objets[i]);
                    var caseDeLObjet = pause.CasesDuRepertoire[i];
                    var nom = pause.NomsDuRepertoire[i];
                    if (!caseDeLObjet.gameObject.activeInHierarchy || !nom.gameObject.activeInHierarchy) throw new InvalidOperationException("la place de « " + objets[i].Nom + " » n'est pas à l'écran");
                    if (connu)
                    {
                        var couleur = reglages.couleursDesRaretes[(int)objets[i].Rarete];
                        if (couleur == reglages.couleurDUnObjetInconnu) throw new InvalidOperationException("la couleur de la rareté de « " + objets[i].Nom + " » est celle de l'inconnu : la photo ne prouve rien");
                        if (caseDeLObjet.color != couleur) throw new InvalidOperationException("la case de « " + objets[i].Nom + " » a la couleur " + caseDeLObjet.color + " au lieu de " + couleur + ", celle de sa rareté");
                        if (nom.text != TextesDuButin.NomALEcran(objets[i])) throw new InvalidOperationException("le nom sous la case de « " + objets[i].Nom + " » est « " + nom.text + " »");
                        nommes++;
                    }
                    else
                    {
                        if (caseDeLObjet.color != reglages.couleurDUnObjetInconnu) throw new InvalidOperationException("la case de l'objet inconnu « " + objets[i].Nom + " » a la couleur " + caseDeLObjet.color + " au lieu de celle de l'inconnu " + reglages.couleurDUnObjetInconnu);
                        if (nom.text.Length != 0) throw new InvalidOperationException("l'objet inconnu « " + objets[i].Nom + " » est nommé : « " + nom.text + " »");
                        inconnus++;
                    }
                }
                if (nommes != 10 || inconnus != 5) throw new InvalidOperationException("la page montre " + nommes + " objet(s) nommé(s) et " + inconnus + " inconnu(s) au lieu de 10 et 5");
                if (pause.CompteDuRepertoire.text != COMPTE_ATTENDU) throw new InvalidOperationException("le compte du répertoire dit « " + pause.CompteDuRepertoire.text + " » au lieu de « " + COMPTE_ATTENDU + " »");
                var fautes = pause.FautesDeLaPageDuRepertoire(Capture.LARGEUR, Capture.HAUTEUR);
                if (fautes.Count > 0) throw new InvalidOperationException("la page du répertoire ne tient pas sur la photo : " + string.Join(" ; ", fautes));
            }
            finally
            {
                // Le fichier du joueur n'est pas celui de la machine : il ne survit pas à la dernière photo, ni à un échec.
                if (dossier != null && Directory.Exists(dossier)) Directory.Delete(dossier, true);
            }
        }

        // ----- la graine -----

        // Avance l'horloge temps après temps, le héros hors du cercle, jusqu'à une graine que le cœur juge bonne. Laisse l'horloge à
        // l'instant de cette graine. Échoue avec le compte des refus si aucune des candidates ne convient.
        static Essai ChercherLaGraine(ScenarioRun.Scene s)
        {
            var plan = s.run.Plan;
            var butin = s.run.equipement.Butin;
            var etat = s.run.EtatDuJoueur;
            double duree = 60.0 / s.horloge.reglages.tempo;
            var refus = new Dictionary<string, int>();
            for (int candidate = 0; candidate < ESSAIS_DE_GRAINE; candidate++)
            {
                int temps = ScenarioRun.TEMPS_DE_L_ENTREE + candidate;
                ScenarioRun.source.TempsDsp = s.horloge.Depart + (temps + 0.5) * duree;
                ulong graine = (ulong)s.horloge.EchantillonsDeTousLesMorceaux;
                var jouee = JouerLaPremiereSerie(plan, butin, etat, graine, out string raison);
                if (jouee != null) return jouee;
                refus[raison] = refus.TryGetValue(raison, out int deja) ? deja + 1 : 1;
            }
            throw new InvalidOperationException("aucune des " + ESSAIS_DE_GRAINE + " graines essayées ne convient (un seul objet nouveau à l'étal de la première halte, que la bourse paie, et deux objets portés après l'achat) : "
                + string.Join(" ; ", refus.Select(r => r.Value + " × " + r.Key)));
        }

        // Joue à côté, avec le cœur, ce que le scénario jouera en scène sur `graine` : chaque salle de la première série nettoyée,
        // l'objet du seuil équipé, la porte de `RegleDeLaPorte`, puis, à la halte, l'achat de l'objet nouveau. Rend nul, et dit
        // pourquoi, si la graine ne convient pas.
        static Essai JouerLaPremiereSerie(PlanDeRun plan, Butin butin, EtatDuJoueur etat, ulong graine, out string raison)
        {
            var reference = new Run(plan, butin, graine, etat);
            var regle = new RegleDeLaPorte();
            int sallesDeLaSerie = plan.Series[0].SallesJouees;
            for (int salles = 1; ; salles++)
            {
                if (salles > sallesDeLaSerie)
                {
                    raison = "la première série ne mène pas à la halte";
                    return null;
                }
                reference.Nettoyer();
                if (reference.AuSeuil != null) reference.EchangerSurLeSeuil();
                int porte = regle.Choisir(reference.Portes);
                bool versLaHalte = reference.Portes[porte].Destination == DestinationDePorte.Halte;
                reference.Prendre(porte);
                if (versLaHalte) break;
            }

            var aVendre = butin.Emplacements.Select(e => reference.Etal.AVendre(e)).ToArray();
            var nouveaux = aVendre.Where(o => o != null && !etat.Connait(o)).ToList();
            if (nouveaux.Count != 1)
            {
                raison = nouveaux.Count + " objet(s) nouveau(x) à l'étal de la première halte au lieu d'un";
                return null;
            }
            var nouveau = nouveaux[0];
            int prix = reference.Etal.Prix(nouveau.Emplacement);
            var jouee = new Essai
            {
                graine = graine,
                aVendre = aVendre,
                nouveau = nouveau,
                prix = prix,
                bourseAvantAchat = reference.Bourse.Cuivre,
                portesAvantAchat = reference.Equipement.Portes.ToArray(),
            };
            if (jouee.bourseAvantAchat < prix)
            {
                raison = "la bourse ne paie pas l'objet nouveau";
                return null;
            }
            if (!reference.Acheter(nouveau.Emplacement))
            {
                raison = "l'achat de l'objet nouveau est refusé";
                return null;
            }
            jouee.bourseApresAchat = reference.Bourse.Cuivre;
            jouee.portesApresAchat = reference.Equipement.Portes.ToArray();
            if (jouee.portesApresAchat.Length < 2)
            {
                raison = "le héros porte moins de deux objets après l'achat";
                return null;
            }
            raison = null;
            return jouee;
        }

        // ----- les gestes -----

        // Le héros va sur le seuil et équipe l'objet posé.
        static void EquiperAuSeuil(ScenarioRun.Scene s)
        {
            var objet = s.seuil.AuSol;
            s.heros.Placer(new Vector3(s.seuil.Seuil.x, ScenarioRun.hauteurDuHeros, s.seuil.Seuil.z));
            Physics.SyncTransforms();
            if (!s.seuil.Equiper() || s.seuil.equipement.Porte(objet.Emplacement) != objet) throw new InvalidOperationException("le héros sur le seuil n'équipe pas l'objet « " + objet.Nom + " »");
        }

        // Pose le héros à côté de la place de `emplacement`, à portée, à sa droite vue de la caméra (à plat), et la caméra à son
        // écart de jeu ; des images passent, puis la carte se refait.
        static IEnumerable PoserLeHerosDevant(Camera camera, ScenarioRun.Scene s, CarteDuButin carte, string emplacement)
        {
            if (!s.marchand.Emplacements.Contains(emplacement)) throw new InvalidOperationException("l'étal n'a pas de place pour « " + emplacement + " » : " + DireLEtal(s));
            var place = s.marchand.PositionDe(emplacement);
            var aDroite = camera.transform.right;
            aDroite.y = 0;
            if (!(aDroite.sqrMagnitude > 0)) throw new InvalidOperationException("la caméra regarde à la verticale : sa droite n'a pas de direction au sol");
            var au = place + aDroite.normalized * (s.seuil.reglages.rayonDuButin * PART_DU_RAYON);
            au.y = ScenarioRun.hauteurDuHeros;
            s.heros.Placer(au);
            Physics.SyncTransforms();
            camera.transform.position = au + ScenarioRun.ecartDeJeu;
            for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;
            carte.Actualiser();
            if (s.marchand.EmplacementAPortee() != emplacement) throw new InvalidOperationException("le héros posé devant « " + emplacement + " » n'a pas cette place à portée, mais « " + s.marchand.EmplacementAPortee() + " »");
        }

        // ----- ce qui se vérifie -----

        // Le rang du plus rare des objets, à rareté égale celui du premier : écrit à part de `ControleDeLaRun.NoterLaFin`.
        static int IndiceDuPlusRare(IReadOnlyList<Objet> objets)
        {
            int choisi = -1;
            for (int i = 0; i < objets.Count; i++)
                if (choisi < 0 || (int)objets[i].Rarete > (int)objets[choisi].Rarete) choisi = i;
            return choisi;
        }

        // La rangée montre `objets` : une case par objet à la couleur de sa rareté, son nom dessous, et seul le cadre de l'objet de
        // rang `choisi` allumé ; la run a choisi le même objet.
        static void VerifierLaRangee(ScenarioRun.Scene s, RangeeDesObjetsGardes rangee, IReadOnlyList<Objet> objets, int choisi, string quand)
        {
            if (rangee.IndiceDuChoix != choisi) throw new InvalidOperationException("la rangée entoure l'objet de rang " + rangee.IndiceDuChoix + " au lieu de " + choisi + " (« " + objets[choisi].Nom + " »), " + quand);
            if (!ReferenceEquals(s.run.Choix, objets[choisi])) throw new InvalidOperationException("la run a choisi « " + (s.run.Choix != null ? s.run.Choix.Nom : "rien") + " » au lieu de « " + objets[choisi].Nom + " », " + quand);
            if (rangee.Cases.Count != objets.Count || rangee.Cadres.Count != objets.Count || rangee.Noms.Count != objets.Count) throw new InvalidOperationException("la rangée n'a pas une case, un cadre et un nom par objet, " + quand);
            for (int i = 0; i < objets.Count; i++)
            {
                var couleur = s.seuil.CouleurDe(objets[i].Rarete);
                if (rangee.Cases[i].color != couleur || !rangee.Cases[i].gameObject.activeInHierarchy) throw new InvalidOperationException("la case de « " + objets[i].Nom + " » a la couleur " + rangee.Cases[i].color + " au lieu de " + couleur + ", " + quand);
                if (rangee.Noms[i].text != TextesDuButin.NomALEcran(objets[i])) throw new InvalidOperationException("le nom sous la case de « " + objets[i].Nom + " » est « " + rangee.Noms[i].text + " », " + quand);
                if (rangee.Cadres[i].enabled != (i == choisi)) throw new InvalidOperationException("le cadre de « " + objets[i].Nom + " » est " + (rangee.Cadres[i].enabled ? "allumé" : "éteint") + ", " + quand);
            }
        }

        // Le fichier du joueur existe, se relit, garde `attendu` seul et connaît le répertoire du départ plus l'objet nouveau.
        static void VerifierLeFichierGarde(ScenarioRun.Scene s, Objet attendu)
        {
            if (!File.Exists(chemin)) throw new InvalidOperationException("le fichier du joueur n'est pas écrit : " + chemin);
            var relu = new FichierDuJoueur(chemin).Lire(s.run.equipement.Butin, s.run.Plan, out bool lu);
            if (!lu) throw new InvalidOperationException("le fichier du joueur ne se relit pas : " + chemin);
            if (relu.Gardes.Count != 1 || !ReferenceEquals(relu.Gardes[0], attendu)) throw new InvalidOperationException("le fichier du joueur garde [" + string.Join(", ", relu.Gardes.Select(o => o.Nom)) + "] au lieu de « " + attendu.Nom + " »");
            if (relu.Repertoire.Count != s.run.equipement.Butin.Depart.Count + 1 || !relu.Connait(essai.nouveau)) throw new InvalidOperationException("le fichier du joueur ne connaît pas le répertoire du départ et l'objet nouveau : " + relu.Repertoire.Count + " objet(s)");
        }

        // Les cases de l'équipement sont à l'écran : leur toile, chacune d'elles, et leur rectangle dans la photo.
        static void VerifierQueLesCasesSeVoient(ScenarioRun.Scene s)
        {
            if (s.cases.Toile == null || !s.cases.Toile.enabled || !s.cases.Toile.gameObject.activeInHierarchy) throw new InvalidOperationException("la toile des cases n'est pas à l'écran");
            foreach (var c in s.cases.Cases)
                if (!c.enabled || !c.gameObject.activeInHierarchy || c.color.a <= 0) throw new InvalidOperationException("une case de l'équipement n'est pas à l'écran");
            var rectangle = EmplacementsDuHeros.Rectangle(s.cases.reglages, s.heros.reglages, s.cases.combo.reglages, s.cases.Nombre, Capture.HAUTEUR);
            if (!(rectangle.width > 0) || !(rectangle.height > 0) || rectangle.xMin < 0 || rectangle.yMin < 0 || rectangle.xMax > Capture.LARGEUR || rectangle.yMax > Capture.HAUTEUR)
                throw new InvalidOperationException("les cases " + rectangle + " ne tiennent pas dans la photo");
        }

        static string DireLEtal(ScenarioRun.Scene s) =>
            "étal : [" + string.Join(", ", s.marchand.Emplacements.Select(e => e + " " + (s.marchand.ObjetDe(e) != null ? s.marchand.ObjetDe(e).Nom : TextesDuButin.RIEN) + " " + s.marchand.PrixDe(e) + " cuivre"))
            + "], bourse " + s.run.Cuivre + " cuivre";

        // La scène relie ses écrans à la run, au marchand, à l'écran de mort et à la pause que les scénarios jouent.
        static void VerifierLeCablage(ScenarioRun.Scene s, CarteDuButin carte, EcranDuTemps pause)
        {
            ScenarioRun.VerifierLeCablage(s);
            if (s.marchand.heros != s.heros || s.marchand.salle != s.salle || s.marchand.seuil != s.seuil) throw new InvalidOperationException("le marchand ne suit pas le héros, la salle ou le seuil de la scène");
            if (s.marchand.equipement != s.seuil.equipement || s.run.equipement != s.seuil.equipement || s.cases.equipement != s.seuil.equipement) throw new InvalidOperationException("le marchand, la run et les cases ne lisent pas l'équipement du seuil");
            if (carte.marchand != s.marchand || carte.seuil != s.seuil) throw new InvalidOperationException("la carte du butin ne lit pas le marchand et le seuil de la scène");
            if (s.mort.heros != s.heros || s.mort.run != s.run || s.mort.reglagesDuButin == null) throw new InvalidOperationException("l'écran de mort ne suit pas le héros et la run de la scène, ou n'a pas les réglages du butin");
            if (pause.run != s.run || pause.heros != s.heros || pause.horloge != s.horloge || pause.reglagesDuButin == null) throw new InvalidOperationException("la pause ne lit pas la run, le héros et le morceau de la scène, ou n'a pas les réglages du butin");
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
