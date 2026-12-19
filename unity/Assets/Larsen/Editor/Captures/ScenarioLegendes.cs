using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Larsen.Captures
{
    // Les légendes de l'arène (groupe « legendes » : `-larsenScenario legendes`), cinq photos prises avec la caméra de
    // jeu, à sa distance de jeu : c'est ce que le joueur voit, et le rapport du panneau au héros et à la zone est le sien.
    // Les cinq se jouent dans l'ordre de leur nom ; ce que l'un pose reste pour le suivant. Le panneau n'a aucune phrase :
    // des icônes, les boutons de l'appareil du joueur, les pictogrammes de ce que chaque enchaînement donne.
    //   - « arene-au-depart-a-la-manette » : l'arène au départ, l'appareil du joueur une manette à lettres (une vraie si la
    //     machine en a une, sinon la famille est imposée au panneau). La salle attend, sans ennemi ; son cercle de départ se
    //     voit, le bandeau dit « Salle 1 sur 12 », la run n'étant pas partie ; le mannequin porte son nom. Le panneau entier
    //     montre toutes ses rangées en icônes (une par bouton, par pointe et par coup), les boutons de la manette, aucun
    //     pictogramme allumé ; il s'arrête sous les trois cases de l'équipement, hors du disque de danger et du cercle de
    //     départ ; le mot « Vie » précède les marques. Le nombre flottant du combo et son mot sont cachés, mais la rangée
    //     fixe sous la jauge de l'ultime se voit : « Combo 0 », aucune marque allumée, et aucun texte ne nomme une couche.
    //   - « arene-au-depart-au-clavier » : la même arène après une touche du clavier : les boutons du panneau sont devenus
    //     les touches et la souris, les mêmes rangées, au même endroit.
    //   - « arene-au-depart-mannequin » (`ScenarioMannequin`) : le héros a frappé le mannequin d'un vrai coup hors du temps.
    //   - « ennemi-a-portee » : la salle vient d'être lancée, sa première vague n'est pas encore entrée ; un ennemi de
    //     contact, fabriqué à portée du héros, s'éveille, sa zone à moitié pleine, le combo monté. Le bandeau annonce la
    //     première vague de la salle 1, la run étant partie, le panneau des commandes a laissé l'écran au combat, le cercle a
    //     disparu. Le compteur dit son nombre et son mot, et la rangée fixe dit « Combo n » avec des marques allumées.
    //     L'horloge audio est figée à mi-annonce : la zone, qui ne lit que l'horloge audio, reste à moitié quelle que soit la
    //     cadence de la capture, et le coup ne frappe pas.
    //   - « salle-en-combat-coup-allume » : la salle de la scène en combat, l'ennemi du scénario d'avant rangé. Le panneau
    //     des commandes est replié en une rangée d'icônes au coin bas gauche, sans couvrir le héros ; le héros lance un vrai
    //     coup, le temps du jeu arrêté, et le pictogramme de ce coup, lui seul, est allumé.
    // Chaque scénario échoue si le panneau n'est pas fabriqué ou n'a pas toutes ses icônes, si les boutons ne sont pas ceux de
    // la famille voulue, ou si le héros, le disque de danger autour de lui (le cercle de départ pour les deux premiers, la
    // zone dessinée pour le quatrième) ne tiennent pas à l'écran hors du panneau et du bandeau ; le dernier, si la rangée
    // repliée n'a pas toutes ses icônes, si le héros ou la rangée sortent de la photo, ou si l'icône allumée n'est pas celle,
    // seule, du coup lancé.
    static class ScenarioLegendes
    {
        const int IMAGES_DE_POSE = 10;
        // Le temps du morceau où l'annonce commence, et la fréquence de l'horloge audio figée.
        const int TEMPS_DU_DEBUT = 8;
        const int FREQUENCE = 48000;
        // L'ennemi se pose à cette part de sa portée de déclenchement : il frappe sans approcher, et sa zone couvre le héros.
        const float PART_DE_LA_PORTEE = 0.8f;
        const float TOLERANCE = 0.01f;
        // Les gestes justes qui montent le combo, le dernier sur le temps où l'annonce commence : l'érosion n'a rien
        // retiré quand la photo se prend.
        const int GESTES = 6;
        const int POINTS_DU_CERCLE = 32;
        // Les dessins de boutons de chaque famille : ceux d'une manette (lettres ou formes), ceux du clavier et de la souris.
        static readonly string[] DESSINS_DE_MANETTE = { "losange", "tranche", "gachette", "stick", "menu" };
        static readonly string[] DESSINS_DU_CLAVIER = { "touche", "souris" };

        // Une horloge audio arrêtée là où le scénario la pose.
        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        [ScenarioDeCapture("legendes", "arene-au-depart-a-la-manette")]
        static IEnumerator AreneAuDepartALaManette(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var bandeau = Retrouver<BandeauDeLArene>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var panneau = Retrouver<PanneauDesCommandes>();
            var jauge = Retrouver<JaugeDeVie>();
            var compteur = Retrouver<CompteurDuCombo>();
            var combo = Retrouver<ComboDuHeros>();
            if (panneau.heros != controle) throw new InvalidOperationException("le panneau ne dit pas les commandes du héros de la scène");
            if (combo.Valeur != 0) throw new InvalidOperationException("le combo ne part pas de zéro : il vaut " + combo.Valeur);

            ImposerLaFamille(panneau, FamilleDAppareil.Lettres);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            VerifierLePanneauEntier(camera, panneau, controle, salle, horloge, FamilleDAppareil.Lettres);
            if (jauge.MotVie == null || jauge.MotVie.text != "Vie") throw new InvalidOperationException("le mot « Vie » n'est pas fabriqué");
            if (jauge.Marques.Count != controle.reglages.pointsDeVie || jauge.MarquesAllumees != controle.reglages.pointsDeVie)
                throw new InvalidOperationException("la jauge ne montre pas " + controle.reglages.pointsDeVie + " marques allumées : " + jauge.MarquesAllumees + " sur " + jauge.Marques.Count);
            compteur.vue = camera;
            compteur.Actualiser();
            if (compteur.Visible || compteur.MotVisible) throw new InvalidOperationException("le compteur est montré à combo nul");
            if (!compteur.RangeeVisible) throw new InvalidOperationException("la rangée fixe du combo ne se voit pas à combo nul");
            if (compteur.TexteFixe.text != "Combo 0") throw new InvalidOperationException("la rangée fixe ne dit pas « Combo 0 » : « " + compteur.TexteFixe.text + " »");
            if (compteur.MarquesAllumees != 0) throw new InvalidOperationException("des marques sont allumées à combo nul : " + compteur.MarquesAllumees);
            // Le combo n'ouvre aucune couche : aucun texte de la toile du compteur, caché ou visible, n'en nomme une.
            foreach (var texte in compteur.Toile.GetComponentsInChildren<UnityEngine.UI.Text>(true))
            {
                string dit = texte.text.ToLowerInvariant();
                if (dit.Contains("couche") || dit.Contains("seuil"))
                    throw new InvalidOperationException("un texte du compteur nomme une couche : « " + texte.text + " » (" + texte.name + ")");
            }

            // La salle attend : aucun ennemi dans l'arène, son cercle de départ se voit, et le héros a toute sa vie.
            if (salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la salle n'attend pas au départ : " + salle.Etat);
            if (UnityEngine.Object.FindObjectsByType<ControleDeLEnnemi>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(e => !e.EnReserve))
                throw new InvalidOperationException("un ennemi est dans l'arène avant que la salle soit lancée");
            if (salle.Cercle == null || !salle.Cercle.enabled) throw new InvalidOperationException("le cercle de départ ne se voit pas alors que la salle attend");
            if (controle.PointsDeVie != controle.reglages.pointsDeVie) throw new InvalidOperationException("le héros a perdu de la vie pendant la lecture");
            bandeau.Actualiser();
            if (bandeau.run != Retrouver<ControleDeLaRun>()) throw new InvalidOperationException("le bandeau ne dit pas la run de la scène");
            string attente = ScenarioSalle.PhraseDuBandeau(bandeau.run, "");
            if (bandeau.Phrase != attente) throw new InvalidOperationException("le bandeau ne dit pas « " + attente + " » : « " + bandeau.Phrase + " »");
            var mannequin = Retrouver<Mannequin>();
            if (mannequin.Ecrit != Mannequin.NOM || mannequin.Toile == null || !mannequin.Toile.enabled)
                throw new InvalidOperationException("le mannequin ne porte pas son nom au départ : « " + mannequin.Ecrit + " »");

            VerifierLeDegagement(camera, panneau, controle, new[]
            {
                ("disque du danger", controle.transform.position, PanneauDesCommandes.BorneDuSol(Contact(salle), controle.Corps.radius)),
                ("cercle de départ", salle.depart.position, salle.reglages.rayonDuDepart),
            });
        }

        [ScenarioDeCapture("legendes", "arene-au-depart-au-clavier")]
        static IEnumerator AreneAuDepartAuClavier(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var panneau = Retrouver<PanneauDesCommandes>();
            if (salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la salle n'attend plus : « arene-au-depart-a-la-manette » se joue avant");
            if (panneau.FamilleDerivee != FamilleDAppareil.Lettres)
                throw new InvalidOperationException("le panneau n'est pas resté sur les boutons de la manette : le clavier ne changerait rien à la photo (" + panneau.FamilleDerivee + ")");

            // Une touche du clavier : le panneau remplace les boutons de la manette par les touches et la souris.
            ImposerLaFamille(panneau, FamilleDAppareil.Clavier);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            VerifierLePanneauEntier(camera, panneau, controle, salle, horloge, FamilleDAppareil.Clavier);
            if (!panneau.Icones.Any(i => i.donnee.EstUnBouton && i.donnee.dessin == "souris"))
                throw new InvalidOperationException("aucun bouton de la souris dans le panneau au clavier : l'attaque et la parade se jouent aussi à la souris");
            VerifierLeDegagement(camera, panneau, controle, new[]
            {
                ("disque du danger", controle.transform.position, PanneauDesCommandes.BorneDuSol(Contact(salle), controle.Corps.radius)),
                ("cercle de départ", salle.depart.position, salle.reglages.rayonDuDepart),
            });
        }

        [ScenarioDeCapture("legendes", "ennemi-a-portee")]
        static IEnumerator EnnemiAPortee(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var combo = Retrouver<ComboDuHeros>();
            var compteur = Retrouver<CompteurDuCombo>();
            var panneau = Retrouver<PanneauDesCommandes>();
            if (salle.horloge != horloge) throw new InvalidOperationException("la salle ne joue pas sur le morceau de la scène");
            if (combo.horloge != horloge || combo.heros != controle) throw new InvalidOperationException("le combo ne suit pas le héros et le morceau de la scène");

            // Le temps du jeu se fige : le héros ne bouge plus, et l'ennemi, planté pendant son annonce, ne lit que
            // l'horloge audio. Le temps figé garderait pleins le chiffre et le pictogramme allumé du coup porté au mannequin
            // par le scénario d'avant : ils s'effacent.
            Time.timeScale = 0f;
            controle.ChiffresFabriques?.Vider();
            panneau.Avancer(controle.reglages.DureeDeLAllumage);

            // Le morceau repart sur une horloge audio figée, avec les préférences de départ : le fichier du joueur ne
            // déplace pas la fenêtre de la photo. La musique se tait : l'horloge figée ne doit pas se recaler sur une
            // source qui, elle, avancerait.
            var source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            double duree = 60.0 / horloge.reglages.tempo;

            // La salle se lance : son cercle de départ passe un instant sous le héros, deux temps avant le début de
            // l'annonce, puis reprend sa place. Sa première vague n'entre qu'après la photo.
            var placeDuCercle = salle.depart.position;
            salle.depart.position = new Vector3(controle.transform.position.x, placeDuCercle.y, controle.transform.position.z);
            source.TempsDsp = horloge.Depart + (TEMPS_DU_DEBUT - 1.5) * duree;
            yield return null;
            salle.depart.position = placeDuCercle;
            if (salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la salle : " + salle.Etat);

            // L'ennemi, frais, à portée du héros, sur le côté droit de l'écran ; il décide son attaque au milieu du temps
            // qui précède le début.
            var versLaCamera = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            var ennemi = ScenarioEnnemi.PoserUnContact(controle, horloge, versLaCamera, PART_DE_LA_PORTEE);
            var zone = ennemi.Zone;
            if (zone == null) throw new InvalidOperationException("l'ennemi fabriqué n'a pas sa zone du danger");
            Physics.SyncTransforms();
            source.TempsDsp = horloge.Depart + (TEMPS_DU_DEBUT - 0.5) * duree;
            yield return null;
            if (ennemi.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("l'ennemi n'annonce pas son coup : " + ennemi.Automate.Etat);
            if (ennemi.Automate.Attaque.Debut != TEMPS_DU_DEBUT) throw new InvalidOperationException("l'annonce ne commence pas au temps " + TEMPS_DU_DEBUT);

            // Mi-annonce : la zone est à moitié remplie. Le combo monte de gestes justes, chacun sur son temps, le dernier
            // sur le temps où l'annonce commence.
            source.TempsDsp = horloge.Depart + (TEMPS_DU_DEBUT + ennemi.reglages.tempsDAnnonce / 2.0) * duree;
            for (int i = 0; i < GESTES; i++)
            {
                long temps = TEMPS_DU_DEBUT - GESTES + 1 + i;
                combo.Combo.GesteJuste(temps, temps);
            }
            compteur.vue = camera;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            combo.Actualiser();
            compteur.Actualiser();

            if (!zone.Visible) throw new InvalidOperationException("la zone ne se voit pas à mi-annonce");
            float moitie = ennemi.reglages.rayonDeLaZone / 2f;
            if (Mathf.Abs(zone.RayonDuRemplissage - moitie) > TOLERANCE)
                throw new InvalidOperationException("la zone n'est pas à moitié remplie : " + zone.RayonDuRemplissage + " m au lieu de " + moitie);
            var ou = controle.transform.position;
            if (!ennemi.Automate.Attaque.Touche(new Vector2(ou.x, ou.z), controle.Corps.radius)) throw new InvalidOperationException("le héros n'est pas dans la zone");
            if (ennemi.CoupsResolus != 0) throw new InvalidOperationException("le coup a frappé pendant la pose");

            if (combo.Valeur != GESTES) throw new InvalidOperationException("le combo vaut " + combo.Valeur + " au lieu de " + GESTES + " : l'érosion a retiré des points");
            if (!compteur.Visible || compteur.Texte != GESTES.ToString()) throw new InvalidOperationException("le compteur ne dit pas " + GESTES + " : « " + compteur.Texte + " »");
            if (!compteur.MotVisible || compteur.Mot.text != "combo") throw new InvalidOperationException("le mot « combo » ne se montre pas avec le nombre");
            if (!compteur.RangeeVisible || compteur.TexteFixe.text != "Combo " + GESTES)
                throw new InvalidOperationException("la rangée fixe ne dit pas « Combo " + GESTES + " » : « " + compteur.TexteFixe.text + " »");
            if (compteur.MarquesAllumees == 0 || compteur.MarquesAllumees != combo.TempsAvantLErosion)
                throw new InvalidOperationException("la rangée allume " + compteur.MarquesAllumees + " marque(s) au lieu des " + combo.TempsAvantLErosion + " temps avant l'érosion");

            // Le combat a l'écran : le panneau entier s'est replié, le cercle a disparu, et aucune vague n'est entrée.
            if (panneau.Visible) throw new InvalidOperationException("le panneau des commandes reste entier sur le combat");
            if (salle.Cercle == null || salle.Cercle.enabled) throw new InvalidOperationException("le cercle de départ reste alors que la salle est lancée");
            if (salle.VaguesParties != 0) throw new InvalidOperationException("une vague est entrée avant la photo : " + salle.VaguesParties);
            var attaque = ennemi.Automate.Attaque;
            var centre = new Vector3(attaque.Centre.x, controle.transform.position.y, attaque.Centre.y);
            VerifierLeDegagement(camera, panneau, controle, new[]
            {
                ("zone dessinée", centre, attaque.Rayon),
                ("disque du danger", controle.transform.position, PanneauDesCommandes.BorneDuSol(ennemi.reglages, controle.Corps.radius)),
            });

            var bandeau = Retrouver<BandeauDeLArene>();
            bandeau.Actualiser();
            var compte = ScenarioSalle.PhraseDuBandeau(bandeau.run, string.Format(BandeauDeLArene.PHRASE_DU_COMPTE, salle.TempsAvantLaProchaineVague));
            if (bandeau.Phrase != compte) throw new InvalidOperationException("la salle lancée, le bandeau dit : « " + bandeau.Phrase + " » au lieu de « " + compte + " »");
        }

        [ScenarioDeCapture("legendes", "salle-en-combat-coup-allume")]
        static IEnumerator SalleEnCombatCoupAllume(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var panneau = Retrouver<PanneauDesCommandes>();
            var reglages = controle.reglages;
            if (panneau.salle != salle) throw new InvalidOperationException("le panneau des commandes ne suit pas la salle de la scène");
            if (reglages.couleurDeLAllumage == reglages.couleurDesPictogrammes)
                throw new InvalidOperationException("l'allumage a la couleur des pictogrammes : la photo ne distinguerait pas l'icône allumée");

            // L'ennemi et la zone posés par le scénario d'avant ne sont pas la salle : ils sont rangés, la photo montre le
            // combat de la salle et rien d'autre.
            ScenarioEnnemi.MettreLEnnemiDeCote();
            Time.timeScale = 0f;

            // La salle est déjà lancée par le scénario d'avant. Si elle attend encore, le héros entre dans son cercle sur une
            // horloge audio figée, et elle s'ouvre : ses vagues n'entrent qu'à leur temps, que la photo n'atteint pas.
            if (salle.Etat == EtatDeLaSalle.Attente)
            {
                var source = new SourceAudioFigee { TempsDsp = 1 };
                horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
                if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
                horloge.Taire();
                var placeDuCercle = salle.depart.position;
                salle.depart.position = new Vector3(controle.transform.position.x, placeDuCercle.y, controle.transform.position.z);
                source.TempsDsp = horloge.Depart + (TEMPS_DU_DEBUT - 1.5) * (60.0 / horloge.reglages.tempo);
                yield return null;
                salle.depart.position = placeDuCercle;
            }
            // Les boutons de la rangée repliée sont ceux de la manette : le clavier a eu sa photo.
            ImposerLaFamille(panneau, FamilleDAppareil.Lettres);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            panneau.Actualiser();

            var manque = new List<string>();
            if (!salle.EnCombat) manque.Add("la salle n'est pas en combat : " + salle.Etat);
            if (panneau.Visible) manque.Add("le panneau entier reste sur le combat");
            if (!panneau.RappelVisible) manque.Add("la rangée repliée du panneau ne se voit pas");
            if (panneau.FamilleDerivee != FamilleDAppareil.Lettres) manque.Add("la rangée repliée n'a pas les boutons de la manette : " + panneau.FamilleDerivee);
            if (panneau.IconesDuRappel.Count == 0 || panneau.IconesDuRappel.Count != panneau.RangeeRepliee.Count || panneau.IconesDuRappel.Any(i => !i.image.enabled))
                manque.Add("la rangée repliée n'a pas toutes ses icônes allumées : " + panneau.IconesDuRappel.Count + " sur " + panneau.RangeeRepliee.Count);
            if (panneau.IconesDuRappel.Any(i => i.signe != null && i.signe.text.Contains(" ")))
                manque.Add("la rangée repliée porte une phrase");
            if (manque.Count > 0) throw new InvalidOperationException("la salle en combat ne montre pas sa rangée repliée :\n" + string.Join("\n", manque));

            // Le héros, ses pieds et sa tête sont dans la photo, et la rangée, au coin bas gauche, y tient sans les couvrir.
            var corps = controle.Corps;
            var pivot = controle.transform.position;
            var pieds = pivot + Vector3.up * (corps.center.y - corps.height / 2);
            var tete = pivot + Vector3.up * (corps.center.y + corps.height / 2);
            var photo = new Rect(0, 0, Capture.LARGEUR, Capture.HAUTEUR);
            foreach (var (nom, point) in new[] { ("pivot", pivot), ("pieds", pieds), ("tête", tete) })
            {
                var vu = Ecran(camera, point);
                if (!photo.Contains(vu)) throw new InvalidOperationException("le héros (" + nom + ") sort de la photo : " + vu);
            }
            var rect = panneau.RectangleDuRappelALEcran;
            if (rect.width <= 0 || rect.xMin < 0 || rect.yMin < 0 || rect.xMax > Capture.LARGEUR || rect.yMax > Capture.HAUTEUR)
                throw new InvalidOperationException("la rangée repliée " + rect + " ne tient pas dans la photo de " + Capture.LARGEUR + " × " + Capture.HAUTEUR);
            var fautes = PanneauDesCommandes.Fautes(rect, Ecran(camera, pivot), new[] { Ecran(camera, pieds), Ecran(camera, tete) });
            if (fautes.Count > 0) throw new InvalidOperationException("la rangée repliée couvre le héros :\n" + string.Join("\n", fautes));
            Canvas.ForceUpdateCanvases();
            foreach (var icone in panneau.IconesDuRappel)
            {
                var dans = RectangleDeLIcone(icone);
                if (dans.xMin < rect.xMin - ScenarioMannequin.TOLERANCE_PX || dans.xMax > rect.xMax + ScenarioMannequin.TOLERANCE_PX
                    || dans.yMin < rect.yMin - ScenarioMannequin.TOLERANCE_PX || dans.yMax > rect.yMax + ScenarioMannequin.TOLERANCE_PX)
                    throw new InvalidOperationException("l'icône « " + icone.donnee.dessin + " » de la rangée repliée, " + dans + ", sort de la rangée " + rect);
            }

            // Aucun pictogramme n'est allumé tant que le héros n'a rien lancé : l'allumage du coup d'un scénario d'avant
            // s'éteint d'abord.
            panneau.Avancer(reglages.DureeDeLAllumage);
            if (panneau.CoupAllume != null) throw new InvalidOperationException("un coup reste allumé après sa durée : « " + panneau.CoupAllume + " »");
            if (AllumeesDeLaRangee(panneau).Count != 0) throw new InvalidOperationException("un pictogramme reste allumé avant tout coup");

            // Le héros lance un vrai coup, le temps du jeu arrêté : le pictogramme de ce coup s'allume, lui seul.
            if (controle.Automate.Etat != EtatDuHeros.Libre) throw new InvalidOperationException("le héros n'est pas libre pour lancer son coup : " + controle.Automate.Etat);
            if (!controle.Commander(ActionDuHeros.Attaque)) throw new InvalidOperationException("l'attaque du héros ne part pas");
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            string coup = LegendesDesCommandes.CoupDeLaSuite(controle.Automate.AttaqueEnCours.rang);
            if (panneau.CoupAllume != coup) throw new InvalidOperationException("le coup allumé est « " + panneau.CoupAllume + " » au lieu de « " + coup + " »");
            var allumees = AllumeesDeLaRangee(panneau);
            if (allumees.Count != 1) throw new InvalidOperationException(allumees.Count + " icônes sont allumées dans la rangée repliée au lieu d'une seule : "
                + string.Join(", ", allumees.Select(i => i.donnee.coup)));
            if (allumees[0].donnee.coup != coup || !allumees[0].image.enabled)
                throw new InvalidOperationException("l'icône allumée est « " + allumees[0].donnee.coup + " » au lieu de « " + coup + " »");
            foreach (var icone in panneau.IconesDuRappel.Where(i => !i.donnee.EstUnBouton && i.donnee.coup != coup))
                if (icone.image.color != reglages.couleurDesPictogrammes)
                    throw new InvalidOperationException("l'icône « " + icone.donnee.dessin + " » n'est pas de la couleur des pictogrammes alors que « " + coup + " » est le coup lancé");
        }

        // Les pictogrammes de la rangée repliée qui portent la couleur de l'allumage.
        static List<PanneauDesCommandes.IconeALEcran> AllumeesDeLaRangee(PanneauDesCommandes panneau)
        {
            var couleur = Retrouver<ControleDuHeros>().reglages.couleurDeLAllumage;
            return panneau.IconesDuRappel.Where(i => !i.donnee.EstUnBouton && i.image.color == couleur).ToList();
        }

        // Le panneau montre les boutons de `famille` : l'appareil du joueur est une vraie entrée de cette famille si la
        // machine en a une, retenue comme si elle venait de servir ; sinon la famille est imposée au panneau.
        static void ImposerLaFamille(PanneauDesCommandes panneau, FamilleDAppareil famille)
        {
            InputDevice appareil = famille == FamilleDAppareil.Clavier ? (InputDevice)Keyboard.current : Gamepad.current;
            if (appareil != null && AppareilDuJoueur.FamilleDe(appareil) == famille)
            {
                panneau.FamilleImposee = null;
                AppareilDuJoueur.Retenir(appareil);
                if (AppareilDuJoueur.Famille != famille) throw new InvalidOperationException("l'appareil retenu n'est pas de la famille " + famille + " : " + AppareilDuJoueur.Famille);
            }
            else panneau.FamilleImposee = famille;
            panneau.Actualiser();
        }

        // Le panneau entier est fabriqué, se voit, a toutes ses rangées en icônes de la famille voulue, aucune allumée et
        // aucune phrase, et tient sous les cases de l'équipement, hors du reste de l'interface.
        static void VerifierLePanneauEntier(Camera camera, PanneauDesCommandes panneau, ControleDuHeros controle, ControleDeLaSalle salle, HorlogeDuMorceau horloge,
            FamilleDAppareil famille)
        {
            VerifierLePanneau(panneau);
            if (!panneau.Visible) throw new InvalidOperationException("le panneau des commandes ne se montre pas alors que la salle attend");
            if (panneau.RappelVisible) throw new InvalidOperationException("la rangée repliée se montre avec le panneau entier");
            if (panneau.FamilleDerivee != famille) throw new InvalidOperationException("le panneau montre les boutons de la famille " + panneau.FamilleDerivee + " au lieu de " + famille);
            if (panneau.CoupAllume != null) throw new InvalidOperationException("un pictogramme est allumé avant tout coup : « " + panneau.CoupAllume + " »");
            if (panneau.Icones.Any(i => !i.image.enabled || (i.signe != null && !i.signe.enabled)))
                throw new InvalidOperationException("une icône du panneau entier est cachée");
            if (panneau.Icones.Any(i => !i.donnee.EstUnBouton && i.image.color != controle.reglages.couleurDesPictogrammes))
                throw new InvalidOperationException("un pictogramme n'a pas la couleur des pictogrammes alors qu'aucun coup n'est parti");

            // Les boutons sont ceux de la famille : une manette n'a que ses dessins, le clavier que ses touches et sa souris ;
            // des lettres sur la manette à lettres, jamais les formes d'une PlayStation.
            var boutons = panneau.Icones.Where(i => i.donnee.EstUnBouton).ToList();
            if (boutons.Count != panneau.Rangees.Sum(r => r.boutons.Count)) throw new InvalidOperationException("le panneau n'a pas un bouton posé pour chaque bouton de ses rangées");
            var permis = famille == FamilleDAppareil.Clavier ? DESSINS_DU_CLAVIER : DESSINS_DE_MANETTE;
            foreach (var bouton in boutons)
                if (!permis.Contains(bouton.donnee.dessin))
                    throw new InvalidOperationException("le bouton de l'action « " + bouton.donnee.action + " » est dessiné « " + bouton.donnee.dessin + " » : il n'est pas de la famille " + famille);
            if (famille == FamilleDAppareil.Lettres)
            {
                if (boutons.Any(b => b.donnee.forme != null)) throw new InvalidOperationException("un bouton porte une forme de manette PlayStation sur la manette à lettres");
                var lettres = boutons.Where(b => b.donnee.dessin == "losange").ToList();
                if (lettres.Count == 0 || lettres.Any(b => b.donnee.signe == null || b.donnee.signe.Length != 1))
                    throw new InvalidOperationException("les boutons en losange de la manette à lettres ne portent pas chacun une lettre");
            }
            else if (!boutons.Any(b => b.donnee.dessin == "touche")) throw new InvalidOperationException("aucune touche dans le panneau au clavier");

            // Chaque icône tient dans le rectangle du panneau.
            Canvas.ForceUpdateCanvases();
            var rect = panneau.RectangleALEcran;
            foreach (var icone in panneau.Icones)
            {
                var dans = RectangleDeLIcone(icone);
                if (dans.xMin < rect.xMin - ScenarioMannequin.TOLERANCE_PX || dans.xMax > rect.xMax + ScenarioMannequin.TOLERANCE_PX
                    || dans.yMin < rect.yMin - ScenarioMannequin.TOLERANCE_PX || dans.yMax > rect.yMax + ScenarioMannequin.TOLERANCE_PX)
                    throw new InvalidOperationException("l'icône « " + icone.donnee.dessin + " » du panneau, " + dans + ", sort du panneau " + rect);
            }

            // Le panneau s'arrête sous les cases de l'équipement et ne coupe aucun autre rectangle de l'interface.
            var reglages = controle.reglages;
            var couches = horloge.couches;
            if (couches == null || salle.ReglagesDuButin == null || salle.Emplacements <= 0)
                throw new InvalidOperationException("la scène n'a pas de cases d'équipement : le panneau ne peut pas être prouvé sous elles");
            var cases = EmplacementsDuHeros.Rectangle(salle.ReglagesDuButin, reglages, couches, salle.Emplacements, Capture.HAUTEUR);
            if (rect.yMax > cases.yMin + ScenarioMannequin.TOLERANCE_PX)
                throw new InvalidOperationException("le panneau " + rect + " monte jusqu'aux cases de l'équipement " + cases);
            var interfaceDeLEcran = ReperesAuBord.RectanglesDeLInterface(reglages, couches, salle.ReglagesDuButin, salle.Emplacements, Capture.LARGEUR, Capture.HAUTEUR,
                salle.ReglagesDeLaRun, salle.BarreDuBoss);
            interfaceDeLEcran.Remove(PanneauDesCommandes.RectangleDuRappel(reglages));
            if (interfaceDeLEcran.Count == 0) throw new InvalidOperationException("l'interface n'a aucun rectangle : le contrôle ne prouve rien");
            foreach (var autre in interfaceDeLEcran)
                if (ScenarioMannequin.Recouvrement(rect, autre) > ScenarioMannequin.TOLERANCE_PX)
                    throw new InvalidOperationException("le panneau " + rect + " coupe un rectangle de l'interface " + autre);
        }

        // Le panneau est fabriqué, a ses rangées en icônes (les légendes, relues des liaisons du héros) et une icône posée par
        // bouton, par pointe et par coup, et aucune phrase.
        static void VerifierLePanneau(PanneauDesCommandes panneau)
        {
            if (panneau.Toile == null) throw new InvalidOperationException("le panneau des commandes n'est pas fabriqué");
            if (panneau.Rangees.Count == 0) throw new InvalidOperationException("le panneau n'a aucune rangée");
            int attendues = panneau.Rangees.Sum(r => r.boutons.Count + 1 + r.coups.Count);
            if (panneau.Icones.Count != attendues)
                throw new InvalidOperationException("le panneau a " + panneau.Icones.Count + " icônes au lieu de " + attendues);
            foreach (var texte in panneau.Toile.GetComponentsInChildren<UnityEngine.UI.Text>(true))
                if (texte.text.Contains(" ")) throw new InvalidOperationException("le panneau porte une phrase : « " + texte.text + " »");
        }

        // Le rectangle d'une icône à l'écran, en pixels depuis le coin bas gauche.
        static Rect RectangleDeLIcone(PanneauDesCommandes.IconeALEcran icone)
        {
            var coins = new Vector3[4];
            icone.image.rectTransform.GetWorldCorners(coins);
            return Rect.MinMaxRect(coins[0].x, coins[0].y, coins[2].x, coins[2].y);
        }

        // Ni le héros (pivot, pieds, tête) ni aucun point de chaque cercle ne sort de l'écran ou ne tombe sous le panneau.
        static void VerifierLeDegagement(Camera camera, PanneauDesCommandes panneau, ControleDuHeros controle, IEnumerable<(string nom, Vector3 centre, float rayon)> cercles)
        {
            var rect = panneau.RectangleALEcran;
            if (rect.width <= 0 || rect.xMax > Capture.LARGEUR || rect.yMax > Capture.HAUTEUR)
                throw new InvalidOperationException("le panneau " + rect + " ne tient pas dans la photo de " + Capture.LARGEUR + " × " + Capture.HAUTEUR);
            var corps = controle.Corps;
            var pivot = controle.transform.position;
            var pieds = pivot + Vector3.up * (corps.center.y - corps.height / 2);
            var tete = pivot + Vector3.up * (corps.center.y + corps.height / 2);
            var autour = new List<Vector2>
            {
                Ecran(camera, pieds),
                Ecran(camera, tete),
            };
            foreach (var (nom, centre, rayon) in cercles)
            {
                for (int i = 0; i < POINTS_DU_CERCLE; i++)
                {
                    float angle = i * 2 * Mathf.PI / POINTS_DU_CERCLE;
                    var point = Ecran(camera, new Vector3(centre.x, pieds.y, centre.z) + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * rayon);
                    if (point.x < 0 || point.y < 0 || point.x > Capture.LARGEUR || point.y > Capture.HAUTEUR)
                        throw new InvalidOperationException("le " + nom + " sort de la photo : son point " + i + " est en " + point);
                    autour.Add(point);
                }
            }
            var fautes = PanneauDesCommandes.Fautes(rect, Ecran(camera, pivot), autour);
            if (fautes.Count > 0) throw new InvalidOperationException("le panneau couvre ce qui doit rester visible :\n" + string.Join("\n", fautes));
            var bandeau = BandeauDeLArene.Rectangle(controle.reglages, Capture.LARGEUR, Capture.HAUTEUR);
            fautes = PanneauDesCommandes.Fautes(bandeau, Ecran(camera, pivot), autour);
            if (fautes.Count > 0) throw new InvalidOperationException("le bandeau couvre ce qui doit rester visible :\n" + string.Join("\n", fautes));
        }

        static Vector2 Ecran(Camera camera, Vector3 point) => PanneauDesCommandes.PointALEcran(camera, Capture.LARGEUR, Capture.HAUTEUR, point);

        // Les réglages de l'ennemi de contact, lus au catalogue de la salle.
        static ReglagesDeLEnnemi Contact(ControleDeLaSalle salle)
        {
            var reglages = salle.catalogue != null ? salle.catalogue.Trouver("contact") : null;
            if (reglages == null) throw new InvalidOperationException("le catalogue de la salle ne connaît pas l'ennemi de contact");
            return reglages;
        }

        static T Retrouver<T>(bool memeCache = false) where T : UnityEngine.Object
        {
            var trouve = UnityEngine.Object.FindObjectsByType<T>(memeCache ? FindObjectsInactive.Include : FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
