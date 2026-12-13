using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Le butin sur le seuil (groupe « butin » : `-larsenScenario butin`), six photos dans l'ordre de leur nom ; ce que
    // l'une pose reste pour la suivante. La salle, la run, le seuil, l'équipement et les écrans sont ceux de la scène : rien
    // n'est fabriqué à la main, l'objet est celui que la run donne à sa première salle.
    //   - « a-seuil » : la première salle de la run, lancée depuis le cercle, est nettoyée, chaque ennemi tombant d'un coup
    //     qui lui retire toute sa vie : la porte est ouverte, et un seul objet attend sur le seuil, devant le milieu des
    //     deux portes, de la couleur de sa rareté. Rien n'était posé avant.
    //   - « b-carte » : le héros s'approche, à portée : la carte du coin bas droit dit le nom de l'objet, sa rareté, son
    //     emplacement et son effet, « à la place de : rien » et le bouton qui l'équipe.
    //   - « c-equipe » : le héros équipe l'objet, sans que l'intensité ni le plan des couches bougent, puis monte son combo de
    //     gestes pile sur le temps : la case de l'emplacement a pris la couleur de la rareté, le compteur dit le combo, et ni
    //     lui ni la carte ne nomment une couche. La carte dit ce qui reste au sol : rien.
    //   - « d-pause » : la pause ouverte écrit les trois emplacements et ce que le héros porte.
    //   - « e-effets » : la pause fermée, un objet est porté à l'emplacement du seuil et un autre est au sol : la carte dit
    //     l'effet de celui du sol, et sous « à la place de » l'effet de celui qu'il remplacerait. Le commun
    //     qui retire des crans d'ultime est porté : la jauge de l'ultime ne montre plus que le reste.
    //   - « f-legendaire » : le légendaire de l'emplacement du seuil est au sol, le commun du même emplacement est porté, le
    //     héros à portée : la carte dit le nom et la rareté du légendaire, puis son effet, le plafond de cet effet, avant
    //     « à la place de : » le commun et son effet. Porté un instant, le légendaire fait le coup, la distance du dash ou
    //     l'ultime que son effet dit, puis le commun est reposé.
    // L'horloge audio est figée et le temps du jeu arrêté : rien ne dépend de la cadence de la capture ; personne ne marche,
    // et aucun coup ne frappe.
    static class ScenarioButin
    {
        const int IMAGES_DE_POSE = 10;
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel le héros entre dans le cercle.
        const int TEMPS_DE_L_ENTREE = 2;
        // La caméra garde sa rotation de la scène et recule le long de son axe de visée, vers le seuil : à cette distance, la
        // porte ouverte et l'objet tiennent au milieu de l'image.
        const float DISTANCE_DU_SEUIL_M = 14f;
        // Le héros s'approche du seuil jusqu'à cette part du rayon du butin, de côté : il ne cache pas l'objet.
        const float PART_DU_RAYON = 0.6f;
        // Le pas que le scénario donne au héros entre deux gestes, le temps du jeu figé, et le plus de pas qu'un geste attend.
        const float PAS_DU_HEROS_S = 1f / 60f;
        const int PAS_MAX_ENTRE_DEUX_GESTES = 120;
        // Le combo que « c-equipe » monte avant sa photo : de quoi voir le compteur et les marques allumées.
        const int COMBO_MONTE = 6;

        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        static SourceAudioFigee source;
        static Vector3 ecartDeJeu;
        static float hauteurDuHeros;
        static int sorties;

        [ScenarioDeCapture("butin", "a-seuil")]
        static IEnumerator Seuil(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var seuil = Retrouver<ButinDuSeuil>();
            var porte = salle.porte;
            var seconde = salle.secondePorte;
            if (seuil.salle != salle || porte == null || seconde == null || seuil.heros != controle) throw new InvalidOperationException("le seuil ne suit pas la salle ou le héros de la scène, ou la salle n'a pas ses deux portes");
            if (Retrouver<ControleDeLaRun>().salle != salle) throw new InvalidOperationException("la run ne joue pas la salle de la scène : rien ne se poserait sur le seuil");
            if (seuil.equipement == null || seuil.equipement.Butin == null) throw new InvalidOperationException("le seuil n'a pas d'équipement au butin lu : " + (seuil.equipement != null ? seuil.equipement.Refus : "aucun"));

            // La porte franchie ne relance pas la salle sous les photos : la sortie compte ses appels.
            sorties = 0;
            salle.Sortir = () => sorties++;
            ecartDeJeu = camera.transform.position - controle.transform.position;
            hauteurDuHeros = controle.transform.position.y;

            Time.timeScale = 0f;
            source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            double duree = 60.0 / horloge.reglages.tempo;

            controle.Placer(salle.depart.position + Vector3.up * hauteurDuHeros);
            Physics.SyncTransforms();
            source.TempsDsp = horloge.Depart + (TEMPS_DE_L_ENTREE + 0.5) * duree;
            yield return null;
            if (salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la salle : " + salle.Etat);

            // Chaque vague entre sur son temps et tombe : la porte reste fermée et le seuil vide tant que la salle se bat.
            double temps = TEMPS_DE_L_ENTREE + 1;
            for (int tour = 0; tour < 4 * salle.NombreDeVagues + 64 && salle.Etat == EtatDeLaSalle.Combat; tour++)
            {
                if (seuil.Pose || seuil.FormeVisible) throw new InvalidOperationException("un objet est posé sur le seuil avant que la salle soit nettoyée");
                if (porte.Ouverte) throw new InvalidOperationException("la porte s'ouvre alors que la salle est en combat");
                foreach (var ennemi in salle.Ennemis.ToList()) ennemi.Encaisser(controle.reglages, ennemi.reglages.pointsDeVie);
                temps += 1;
                source.TempsDsp = horloge.Depart + temps * duree;
                yield return null;
            }
            if (salle.Etat != EtatDeLaSalle.Nettoyee) throw new InvalidOperationException("tous les ennemis tombés, la salle n'est pas nettoyée : " + salle.Etat);
            if (!porte.Ouverte) throw new InvalidOperationException("la salle nettoyée garde sa porte fermée");
            if (!seuil.Pose || seuil.AuSol == null || !seuil.FormeVisible) throw new InvalidOperationException("la salle nettoyée ne pose aucun objet sur le seuil");
            if (seuil.AuSol.Rarete == Rarete.Commun) throw new InvalidOperationException("le premier objet de la tentative est commun : " + seuil.AuSol.Nom);
            // L'objet sort de la neige en `TempsDApparitionDeLaRecompense` temps de l'horloge audio : ils passent, puis une image, avant
            // de cadrer et de vérifier la forme.
            temps += salle.reglages.TempsDApparitionDeLaRecompense;
            source.TempsDsp = horloge.Depart + temps * duree;
            yield return null;
            // Les objets qui se voient sur le seuil sont ses enfants actifs sans toile : la carte du butin et les cases de
            // l'équipement, posées sur le même objet que le seuil, y fabriquent chacune leur toile (`Canvas`), un écran et non un
            // objet au sol. Il en faut un seul, la forme de l'objet posé ; habillée, elle porte son modèle et son socle sous elle,
            // qui ne comptent pas pour d'autres objets.
            var formes = seuil.transform.Cast<Transform>().Where(t => t.gameObject.activeSelf && t.GetComponent<Canvas>() == null).ToList();
            if (formes.Count != 1) throw new InvalidOperationException(formes.Count + " objets se voient sur le seuil au lieu d'un");
            if (formes[0] != seuil.Forme.transform) throw new InvalidOperationException("« " + formes[0].name + " » se voit sur le seuil à la place de la forme de l'objet posé");

            // Le milieu des deux portes, au sol : l'objet attend entre elles.
            var milieu = (porte.transform.position + seconde.transform.position) / 2;
            var porteAuSol = new Vector3(milieu.x, seuil.Seuil.y, milieu.z);
            float distance = Vector3.Distance(porteAuSol, seuil.Seuil);
            if (Mathf.Abs(distance - seuil.reglages.distanceDuSeuil) > 1e-3f) throw new InvalidOperationException("l'objet est à " + distance + " m du milieu des portes au lieu de " + seuil.reglages.distanceDuSeuil);
            if (Vector3.Dot(porteAuSol - seuil.Seuil, porte.transform.forward) <= 0) throw new InvalidOperationException("l'objet est posé hors de la salle");

            camera.transform.position = Vector3.Lerp(seuil.Seuil, porteAuSol, 0.5f) - camera.transform.forward * DISTANCE_DU_SEUIL_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueCelaSeVoit(camera, salle, "l'objet du seuil", seuil.Forme.transform.position);
            VerifierQueCelaSeVoit(camera, salle, "la porte", porte.transform.position);
            if (sorties != 0) throw new InvalidOperationException("le héros est sorti de la salle sans franchir la porte");
        }

        [ScenarioDeCapture("butin", "b-carte")]
        static IEnumerator Carte(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var seuil = Retrouver<ButinDuSeuil>();
            var carte = Retrouver<CarteDuButin>();
            if (source == null || !seuil.Pose || seuil.AuSol == null) throw new InvalidOperationException("« a-seuil » n'a pas laissé d'objet sur le seuil : « b-carte » se joue après lui");
            if (carte.seuil != seuil) throw new InvalidOperationException("la carte ne lit pas le seuil de la scène");

            // Hors de portée, la carte se tait.
            carte.Actualiser();
            if (seuil.HerosAPortee() || carte.Visible) throw new InvalidOperationException("la carte se montre alors que le héros est loin du seuil");

            // Le héros s'approche, de côté, la caméra de jeu avec lui.
            controle.Placer(seuil.Seuil + Vector3.right * (seuil.reglages.rayonDuButin * PART_DU_RAYON) + Vector3.up * hauteurDuHeros);
            Physics.SyncTransforms();
            camera.transform.position = controle.transform.position + ecartDeJeu;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            carte.Actualiser();

            if (!seuil.HerosAPortee()) throw new InvalidOperationException("le héros placé près du seuil n'est pas à portée");
            if (!carte.Visible) throw new InvalidOperationException("la carte ne se montre pas, le héros à portée");
            var objet = seuil.AuSol;
            string touches = carte.Touches();
            string attendu = string.Join("\n", CarteDuButin.Lignes(objet, seuil.Emplacement, null, touches));
            if (carte.Texte != attendu) throw new InvalidOperationException("la carte dit « " + carte.Texte.Replace("\n", " / ") + " » au lieu de « " + attendu.Replace("\n", " / ") + " »");
            foreach (var ligne in new[] { TextesDuButin.NomEtRarete(objet), TextesDuButin.CeQuIlPorte(objet), "à la place de : rien", touches + " : équiper" })
                if (!carte.Texte.Split('\n').Contains(ligne)) throw new InvalidOperationException("la carte ne dit pas « " + ligne + " »");
            VerifierQueCelaSeVoit(camera, Retrouver<ControleDeLaSalle>(), "l'objet du seuil", seuil.Forme.transform.position);
            VerifierQueLeMannequinEviteLaCarte(carte);
        }

        [ScenarioDeCapture("butin", "c-equipe")]
        static IEnumerator Equipe(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var seuil = Retrouver<ButinDuSeuil>();
            var combo = Retrouver<ComboDuHeros>();
            var compteur = Retrouver<CompteurDuCombo>();
            var cases = Retrouver<EmplacementsDuHeros>();
            var carte = Retrouver<CarteDuButin>();
            if (source == null || !seuil.Pose || seuil.AuSol == null || !seuil.HerosAPortee()) throw new InvalidOperationException("« b-carte » n'a pas laissé le héros à portée de l'objet");
            if (cases.equipement != seuil.equipement) throw new InvalidOperationException("les cases ne suivent pas l'équipement du seuil");
            var equipement = seuil.equipement;
            var objet = seuil.AuSol;
            string emplacement = seuil.Emplacement;
            var plan = horloge.PlanDesCouches;
            if (plan == null) throw new InvalidOperationException("le morceau n'a pas de couches");
            int intensiteAvant = combo.Intensite.Valeur;
            var changementsAvant = plan.Changements.ToList();

            if (!seuil.Equiper()) throw new InvalidOperationException("le héros à portée n'équipe pas l'objet");
            if (equipement.Porte(emplacement) != objet) throw new InvalidOperationException("l'objet n'est pas porté à son emplacement");
            if (seuil.AuSol != null) throw new InvalidOperationException("l'emplacement était vide : rien ne doit rester au sol");
            if (seuil.NotesJouees != 1) throw new InvalidOperationException("l'équipement ne fait pas sonner sa note");
            // Ce que le héros porte ne fait rien entendre : ni l'intensité ni les changements datés du plan ne bougent.
            if (combo.Intensite.Valeur != intensiteAvant)
                throw new InvalidOperationException("l'équipement change l'intensité : " + intensiteAvant + " puis " + combo.Intensite.Valeur);
            if (!plan.Changements.SequenceEqual(changementsAvant))
                throw new InvalidOperationException("l'équipement fait dater un changement de couches : " + string.Join(", ", plan.Changements.Except(changementsAvant)));

            // Le combo monte, d'attaques pile sur le temps, jusqu'à un nombre que la photo montre.
            double duree = 60.0 / horloge.reglages.tempo;
            long premier = (long)Math.Floor((source.TempsDsp - horloge.Depart) / duree) + 1;
            bool surLeTemps = false;
            Action<GesteDuHeros> noter = geste => surLeTemps = geste.SurLeTemps;
            controle.UnGesteEstJuge += noter;
            try
            {
                for (int i = 0; combo.Valeur < COMBO_MONTE; i++)
                {
                    if (i > combo.reglages.comboMaximal) throw new InvalidOperationException("le combo ne monte pas jusqu'à " + COMBO_MONTE + " : il vaut " + combo.Valeur);
                    source.TempsDsp = horloge.Depart + (premier + i) * duree;
                    surLeTemps = false;
                    int pas = 0;
                    // Une pression refusée est gardée et part dans un pas du héros : l'attaque est partie dès que son numéro change.
                    int numero = controle.Automate.NumeroDAttaque;
                    while (controle.Automate.NumeroDAttaque == numero && !controle.Commander(ActionDuHeros.Attaque))
                    {
                        if (++pas > PAS_MAX_ENTRE_DEUX_GESTES) throw new InvalidOperationException("l'attaque " + (i + 1) + " ne part pas");
                        controle.Avancer(PAS_DU_HEROS_S);
                    }
                    if (!surLeTemps) throw new InvalidOperationException("l'attaque " + (i + 1) + ", pile sur un temps, n'est pas jugée sur le temps");
                    combo.Actualiser();
                    yield return null;
                }
            }
            finally
            {
                controle.UnGesteEstJuge -= noter;
            }
            // Un demi-temps après le dernier geste : l'érosion ne commence pas, la photo voit des marques allumées.
            source.TempsDsp += duree / 2;
            compteur.vue = camera;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            combo.Actualiser();
            compteur.Actualiser();
            cases.Actualiser();
            carte.Actualiser();

            if (combo.Valeur < COMBO_MONTE) throw new InvalidOperationException("le combo vaut " + combo.Valeur + " au lieu d'au moins " + COMBO_MONTE + " sur la photo");
            // Ni le compteur ni la carte ne nomment une couche : ce que le héros porte et son combo n'en ouvrent aucune.
            VerifierQueRienNeNommeUneCouche(compteur.Toile.GetComponentsInChildren<Text>(true).Select(t => t.text), "le compteur");
            VerifierQueRienNeNommeUneCouche(carte.Texte.Split('\n'), "la carte");
            int rang = equipement.Butin.IndiceDeLEmplacement(emplacement);
            if (cases.Cases.Count != equipement.Butin.Emplacements.Count) throw new InvalidOperationException("il n'y a pas une case par emplacement");
            var couleur = seuil.reglages.couleursDesRaretes[(int)objet.Rarete];
            for (int i = 0; i < cases.Cases.Count; i++)
            {
                var attendue = i == rang ? couleur : seuil.reglages.couleurDUneCaseVide;
                if (cases.Cases[i].color != attendue) throw new InvalidOperationException("la case " + equipement.Butin.Emplacements[i] + " a la couleur " + cases.Cases[i].color + " au lieu de " + attendue);
            }
            if (!carte.Visible || !carte.Texte.StartsWith(TextesDuButin.RIEN + "\n", StringComparison.Ordinal))
                throw new InvalidOperationException("la carte ne dit pas que rien reste au sol : « " + carte.Texte.Replace("\n", " / ") + " »");
            VerifierQueLeMannequinEviteLaCarte(carte);
        }

        [ScenarioDeCapture("butin", "d-pause")]
        static IEnumerator Pause(Camera camera)
        {
            var ecran = Retrouver<EcranDuTemps>();
            var seuil = Retrouver<ButinDuSeuil>();
            var carte = Retrouver<CarteDuButin>();
            var equipement = seuil.equipement;
            if (source == null || equipement == null || equipement.Equipement.Portes.Count == 0) throw new InvalidOperationException("« c-equipe » n'a rien laissé d'équipé : « d-pause » se joue après lui");
            if (ecran.equipement != equipement) throw new InvalidOperationException("la pause ne lit pas l'équipement de la scène");

            ecran.Ouvrir();
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            carte.Actualiser();

            if (!ecran.Ouvert) throw new InvalidOperationException("la pause ne s'ouvre pas");
            if (ecran.Emplacements == null || !ecran.Emplacements.enabled) throw new InvalidOperationException("la pause n'écrit pas les emplacements");
            var lignes = ecran.Emplacements.text.Split('\n');
            var emplacements = equipement.Butin.Emplacements;
            if (lignes.Length != emplacements.Count) throw new InvalidOperationException("la pause écrit " + lignes.Length + " emplacement(s) au lieu de " + emplacements.Count);
            for (int i = 0; i < emplacements.Count; i++)
            {
                var porte = equipement.Porte(emplacements[i]);
                string attendue = emplacements[i] + " : " + (porte != null ? TextesDuButin.NomALEcran(porte) : TextesDuButin.RIEN);
                if (lignes[i] != attendue) throw new InvalidOperationException("la pause dit « " + lignes[i] + " » au lieu de « " + attendue + " »");
            }
            if (!lignes.Any(l => !l.EndsWith(TextesDuButin.RIEN, StringComparison.Ordinal))) throw new InvalidOperationException("la pause ne dit aucun objet porté : la photo ne prouve rien");
            if (carte.Visible) throw new InvalidOperationException("la carte reste sous la pause");
        }

        [ScenarioDeCapture("butin", "e-effets")]
        static IEnumerator Effets(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var ecran = Retrouver<EcranDuTemps>();
            var seuil = Retrouver<ButinDuSeuil>();
            var carte = Retrouver<CarteDuButin>();
            var jauge = Retrouver<JaugeDeLUltime>();
            var equipement = seuil.equipement;
            if (source == null || equipement == null || !seuil.Pose || seuil.AuSol != null || !seuil.HerosAPortee())
                throw new InvalidOperationException("« c-equipe » n'a pas laissé l'objet porté et rien au sol, le héros à portée : « e-effets » se joue après lui");
            if (controle.equipement != equipement) throw new InvalidOperationException("les gestes du héros ne lisent pas l'équipement du seuil");
            if (jauge.heros != controle) throw new InvalidOperationException("la jauge de l'ultime ne suit pas le héros de la scène");
            ecran.Fermer();

            string emplacement = seuil.Emplacement;
            var tire = equipement.Porte(emplacement);
            var butin = equipement.Butin;
            var ultime = butin.Objets.FirstOrDefault(o => o.Rarete == Rarete.Commun && o.Effet == TypeDEffet.Ultime);
            if (ultime == null) throw new InvalidOperationException("le fichier du jeu n'a pas de commun qui retire des crans d'ultime");

            // L'objet tiré retourne au sol ; l'emplacement prend un autre objet, et le seuil garde de quoi échanger.
            if (!seuil.Equiper() || seuil.AuSol != tire) throw new InvalidOperationException("l'objet tiré ne retourne pas au sol");
            if (emplacement == ultime.Emplacement)
            {
                // Le commun d'ultime est porté à la place : le sol garde l'objet tiré.
                equipement.Echanger(emplacement, ultime);
            }
            else
            {
                // Le commun de l'emplacement est porté, puis échangé sur le seuil : l'objet tiré revient, le commun est au sol ;
                // le commun d'ultime se porte à son propre emplacement.
                var commun = butin.Objets.First(o => o.Emplacement == emplacement && o.Rarete == Rarete.Commun);
                equipement.Echanger(emplacement, commun);
                if (!seuil.Equiper() || seuil.AuSol != commun || equipement.Porte(emplacement) != tire)
                    throw new InvalidOperationException("l'échange sur le seuil ne remet pas l'objet tiré et ne pose pas le commun");
                equipement.Echanger(ultime.Emplacement, ultime);
            }
            var auSol = seuil.AuSol;
            var porte = equipement.Porte(emplacement);
            if (auSol == null || porte == null || auSol == porte) throw new InvalidOperationException("il faut un objet au sol et un autre porté à son emplacement");
            if (equipement.Porte(ultime.Emplacement) != ultime) throw new InvalidOperationException("le commun d'ultime n'est pas porté");

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            controle.Avancer(0);
            jauge.Actualiser();
            carte.Actualiser();

            if (!carte.Visible) throw new InvalidOperationException("la carte ne se montre pas, le héros à portée");
            string attendu = string.Join("\n", CarteDuButin.Lignes(auSol, emplacement, porte, carte.Touches()));
            if (carte.Texte != attendu) throw new InvalidOperationException("la carte dit « " + carte.Texte.Replace("\n", " / ") + " » au lieu de « " + attendu.Replace("\n", " / ") + " »");
            var lignes = carte.Texte.Split('\n');
            int place = Array.IndexOf(lignes, "à la place de : " + TextesDuButin.NomALEcran(porte));
            if (!lignes.Contains(TextesDuButin.CeQuIlPorte(auSol))) throw new InvalidOperationException("la carte ne dit pas l'effet de l'objet au sol : « " + TextesDuButin.CeQuIlPorte(auSol) + " »");
            if (place < 0 || place + 1 >= lignes.Length || lignes[place + 1] != TextesDuButin.CeQuIlPorte(porte))
                throw new InvalidOperationException("la carte ne dit pas, sous « à la place de », ce que porte l'objet remplacé : « " + TextesDuButin.CeQuIlPorte(porte) + " »");

            var r = controle.reglages;
            int crans = r.chargeMaximaleDeLUltime - (int)Math.Min(ultime.ValeurDEffet, butin.Plafond(TypeDEffet.Ultime));
            if (crans >= r.chargeMaximaleDeLUltime) throw new InvalidOperationException("le commun d'ultime ne retire aucun cran : la photo ne prouve rien");
            if (controle.Automate.ChargeQuIlFaut != crans) throw new InvalidOperationException("l'ultime demande " + controle.Automate.ChargeQuIlFaut + " crans au lieu de " + crans);
            if (jauge.Crans.Count != crans) throw new InvalidOperationException("la jauge de l'ultime montre " + jauge.Crans.Count + " crans au lieu de " + crans);
            VerifierQueLeMannequinEviteLaCarte(carte);
        }

        [ScenarioDeCapture("butin", "f-legendaire")]
        static IEnumerator Legendaire(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var seuil = Retrouver<ButinDuSeuil>();
            var carte = Retrouver<CarteDuButin>();
            var equipement = seuil.equipement;
            if (source == null || equipement == null || !seuil.Pose || !seuil.HerosAPortee())
                throw new InvalidOperationException("« e-effets » n'a pas laissé un objet au sol, le héros à portée : « f-legendaire » se joue après lui");
            if (controle.equipement != equipement) throw new InvalidOperationException("les gestes du héros ne lisent pas l'équipement du seuil");

            string emplacement = seuil.Emplacement;
            var butin = equipement.Butin;
            var legendaire = butin.Objets.FirstOrDefault(o => o.Emplacement == emplacement && o.Rarete == Rarete.Legendaire);
            var commun = butin.Objets.FirstOrDefault(o => o.Emplacement == emplacement && o.Rarete == Rarete.Commun);
            if (legendaire == null || commun == null) throw new InvalidOperationException("le fichier du jeu n'a pas de légendaire et de commun à l'emplacement « " + emplacement + " »");
            if (legendaire.Effet == null) throw new InvalidOperationException("le légendaire « " + legendaire.Nom + " » ne porte aucun effet : la carte n'aurait rien à dire");
            TypeDEffet effet = legendaire.Effet.Value;
            double plafond = butin.Plafond(effet);
            if (legendaire.ValeurDEffet != plafond) throw new InvalidOperationException("le légendaire « " + legendaire.Nom + " » ne porte pas le plafond de son effet : " + legendaire.ValeurDEffet + " pour " + plafond);
            if (commun.Effet == null || commun.ValeurDEffet >= legendaire.ValeurDEffet) throw new InvalidOperationException("le commun « " + commun.Nom + " » ne vaut pas moins que le légendaire : la photo ne prouve rien");

            // Le légendaire de l'emplacement est au sol et le commun est porté : le sol passe par la forme du seuil, que
            // `Equiper` rafraîchit ; le commun se porte ensuite directement.
            if (seuil.AuSol != legendaire)
            {
                if (equipement.Porte(emplacement) != legendaire) equipement.Echanger(emplacement, legendaire);
                if (!seuil.Equiper() || seuil.AuSol != legendaire) throw new InvalidOperationException("le légendaire ne passe pas au sol");
            }
            if (equipement.Porte(emplacement) != commun) equipement.Echanger(emplacement, commun);
            if (seuil.AuSol != legendaire || equipement.Porte(emplacement) != commun) throw new InvalidOperationException("il faut le légendaire au sol et le commun porté à l'emplacement « " + emplacement + " »");

            // Porté, le légendaire ajoute son plafond au geste : le coup, ou les crans de l'ultime, avant d'être reposé.
            var r = controle.reglages;
            equipement.Echanger(emplacement, legendaire);
            controle.Avancer(0);
            if (effet == TypeDEffet.Degats)
            {
                float attendu = AttaqueDuHeros.DeLaSuite(r, 0).degats + (float)plafond;
                float coup = controle.DegatsDe(ActionDuHeros.Attaque);
                if (controle.Genre != null) throw new InvalidOperationException("le héros porte un genre d'arme : le coup n'est pas celui du réglage");
                if (!Mathf.Approximately(coup, attendu)) throw new InvalidOperationException("le coup de « " + legendaire.Nom + " » vaut " + coup + " au lieu de " + attendu);
            }
            else if (effet == TypeDEffet.Dash)
            {
                float distance = controle.Automate.DistanceDuDash;
                float attendue = r.distanceDuDash + (float)plafond;
                if (!Mathf.Approximately(distance, attendue)) throw new InvalidOperationException("le dash de « " + legendaire.Nom + " » parcourt " + distance + " m au lieu de " + attendue);
            }
            else if (effet == TypeDEffet.Ultime)
            {
                int crans = r.chargeMaximaleDeLUltime - (int)plafond;
                if (controle.Automate.ChargeQuIlFaut != crans) throw new InvalidOperationException("l'ultime de « " + legendaire.Nom + " » demande " + controle.Automate.ChargeQuIlFaut + " crans au lieu de " + crans);
            }
            equipement.Echanger(emplacement, commun);
            controle.Avancer(0);

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            carte.Actualiser();

            if (!carte.Visible) throw new InvalidOperationException("la carte ne se montre pas, le héros à portée");
            string attenduDeLaCarte = string.Join("\n", CarteDuButin.Lignes(legendaire, emplacement, commun, carte.Touches()));
            if (carte.Texte != attenduDeLaCarte) throw new InvalidOperationException("la carte dit « " + carte.Texte.Replace("\n", " / ") + " » au lieu de « " + attenduDeLaCarte.Replace("\n", " / ") + " »");
            var lignes = carte.Texte.Split('\n');
            string effetDuLegendaire = TextesDuButin.Effet(effet, plafond);
            if (lignes.Length < 2 || lignes[0] != TextesDuButin.NomEtRarete(legendaire) || !lignes.Contains(effetDuLegendaire) || effetDuLegendaire == TextesDuButin.CeQuIlPorte(null))
                throw new InvalidOperationException("la carte ne dit pas le nom du légendaire puis son effet « " + effetDuLegendaire + " » : « " + carte.Texte.Replace("\n", " / ") + " »");
            int place = Array.IndexOf(lignes, "à la place de : " + TextesDuButin.NomALEcran(commun));
            if (place < 0 || place + 1 >= lignes.Length || lignes[place + 1] != TextesDuButin.CeQuIlPorte(commun))
                throw new InvalidOperationException("la carte ne dit pas, sous « à la place de », l'effet du commun « " + TextesDuButin.CeQuIlPorte(commun) + " »");
            if (Array.IndexOf(lignes, effetDuLegendaire) >= place) throw new InvalidOperationException("l'effet du légendaire n'est pas dit avant « à la place de »");
            VerifierQueRienNeNommeUneCouche(lignes, "la carte");
            VerifierQueCelaSeVoit(camera, Retrouver<ControleDeLaSalle>(), "l'objet du seuil", seuil.Forme.transform.position);
            VerifierQueLeMannequinEviteLaCarte(carte);
        }

        // `point` tient dans la photo, hors de l'interface : il n'a pas besoin de repère au bord.
        static void VerifierQueCelaSeVoit(Camera camera, ControleDeLaSalle salle, string nom, Vector3 point)
        {
            var heros = salle.heros;
            var interfaceDeLEcran = ReperesAuBord.RectanglesDeLInterface(heros.reglages, heros.horloge != null ? heros.horloge.couches : null,
                salle.ReglagesDuButin, salle.Emplacements, Capture.LARGEUR, Capture.HAUTEUR);
            var place = ReperesAuBord.Placer(camera, Capture.LARGEUR, Capture.HAUTEUR, point, salle.reglages.tailleDUnRepereAuBord, salle.reglages.margeDesReperesAuBord, interfaceDeLEcran);
            if (!place.Visible) throw new InvalidOperationException(nom + " ne se voit pas sur la photo : " + place.Position);
        }

        // Le texte du mannequin, quand il se voit, ne passe pas sous la carte montrée : il peut la toucher, jamais la couper.
        static void VerifierQueLeMannequinEviteLaCarte(CarteDuButin carte)
        {
            var mannequin = Retrouver<Mannequin>();
            var texte = mannequin.RectangleDuTexte;
            if (!carte.Visible || !texte.HasValue || mannequin.Texte == null || !mannequin.Texte.enabled) return;
            mannequin.Placer(Camera.main, Capture.LARGEUR, Capture.HAUTEUR);
            var r = mannequin.RectangleDuTexte.Value;
            var c = CarteDuButin.Rectangle(carte.reglages, Capture.LARGEUR, Capture.HAUTEUR);
            bool coupe = Mathf.Min(r.xMax, c.xMax) - Mathf.Max(r.xMin, c.xMin) > 1e-3f && Mathf.Min(r.yMax, c.yMax) - Mathf.Max(r.yMin, c.yMin) > 1e-3f;
            if (coupe) throw new InvalidOperationException("le texte du mannequin " + r + " passe sous la carte du butin " + c);
        }

        // Aucun des textes dits ne nomme une couche ni un seuil : ce que le héros porte et son combo n'en ouvrent aucune.
        static void VerifierQueRienNeNommeUneCouche(IEnumerable<string> textes, string de)
        {
            foreach (var texte in textes)
            {
                string dit = texte.ToLowerInvariant();
                if (dit.Contains("couche") || dit.Contains("seuil"))
                    throw new InvalidOperationException(de + " nomme une couche : « " + texte + " »");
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
