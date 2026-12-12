using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Larsen.Captures
{
    // Les légendes de l'arène (groupe « legendes » : `-larsenScenario legendes`), trois photos prises avec la caméra de
    // jeu, à sa distance de jeu : c'est ce que le joueur voit, et le rapport du panneau au héros et à la zone est le sien.
    // Les trois se jouent dans l'ordre de leur nom ; ce que l'un pose reste pour le suivant.
    //   - « arene-au-depart » : l'arène au départ. La salle attend, sans ennemi ; son cercle de départ se voit, le
    //     bandeau dit « Salle 1 sur 12 », la run n'étant pas partie ; le mannequin porte son nom. Le panneau des commandes ne dit que ses lignes de commandes et s'arrête
    //     sous les trois cases de l'équipement, qui se voient sous le combo ; le mot « Vie » précède les marques. Le nombre flottant du combo et son mot sont cachés, mais la rangée
    //     fixe sous la jauge de l'ultime se voit : « Combo 0 », aucune marque allumée, et aucun texte ne nomme une couche.
    //   - « ennemi-a-portee » : la salle vient d'être lancée, sa première vague n'est pas encore entrée ; un ennemi de
    //     contact, fabriqué à portée du héros, s'éveille, sa zone à moitié pleine, le combo monté. Le bandeau annonce la
    //     première vague de la salle 1, la run étant partie, le panneau des commandes a laissé l'écran au combat, le cercle a disparu. Le compteur dit son
    //     nombre et son mot, et la rangée fixe dit « Combo n » avec des marques allumées. L'horloge audio est figée à
    //     mi-annonce : la zone, qui ne lit que l'horloge audio, reste à moitié quelle que soit la cadence de la capture,
    //     et le coup ne frappe pas.
    //   - « salle-en-combat » : la salle de la scène en combat, l'ennemi du scénario d'avant rangé. Le panneau des
    //     commandes ne laisse que sa ligne de rappel de la pause, au coin bas gauche, sans couvrir le héros.
    // Chaque scénario échoue si le panneau n'est pas fabriqué ou n'a pas toutes ses lignes, ou si le héros, le disque de
    // danger autour de lui (le cercle de départ pour le premier, la zone dessinée pour le deuxième) ne tiennent pas à
    // l'écran hors du panneau et du bandeau ; le troisième, si le héros ou le rappel sortent de la photo.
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

        // Une horloge audio arrêtée là où le scénario la pose.
        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        [ScenarioDeCapture("legendes", "arene-au-depart")]
        static IEnumerator AreneAuDepart(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var bandeau = Retrouver<BandeauDeLArene>();
            var salle = Retrouver<ControleDeLaSalle>();
            var panneau = Retrouver<PanneauDesCommandes>();
            var jauge = Retrouver<JaugeDeVie>();
            var compteur = Retrouver<CompteurDuCombo>();
            var combo = Retrouver<ComboDuHeros>();
            if (panneau.heros != controle) throw new InvalidOperationException("le panneau ne dit pas les commandes du héros de la scène");
            if (combo.Valeur != 0) throw new InvalidOperationException("le combo ne part pas de zéro : il vaut " + combo.Valeur);

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            VerifierLePanneau(panneau, controle);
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
            if (UnityEngine.Object.FindObjectsByType<ControleDeLEnnemi>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length != 0)
                throw new InvalidOperationException("un ennemi est dans l'arène avant que la salle soit lancée");
            if (salle.Cercle == null || !salle.Cercle.enabled) throw new InvalidOperationException("le cercle de départ ne se voit pas alors que la salle attend");
            if (controle.PointsDeVie != controle.reglages.pointsDeVie) throw new InvalidOperationException("le héros a perdu de la vie pendant la lecture");
            if (!panneau.Visible) throw new InvalidOperationException("le panneau des commandes ne se montre pas alors que la salle attend");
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
            // l'horloge audio.
            Time.timeScale = 0f;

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

            // Le combat a l'écran : le panneau des commandes s'est caché, le cercle aussi, et aucune vague n'est entrée.
            if (panneau.Visible) throw new InvalidOperationException("le panneau des commandes reste sur le combat");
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

        [ScenarioDeCapture("legendes", "salle-en-combat")]
        static IEnumerator SalleEnCombat(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var panneau = Retrouver<PanneauDesCommandes>();
            if (panneau.salle != salle) throw new InvalidOperationException("le panneau des commandes ne suit pas la salle de la scène");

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
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            panneau.Actualiser();

            var manque = new List<string>();
            if (!salle.EnCombat) manque.Add("la salle n'est pas en combat : " + salle.Etat);
            if (panneau.Visible) manque.Add("le panneau entier reste sur le combat");
            if (!panneau.RappelVisible) manque.Add("le rappel de la pause ne se voit pas");
            if (panneau.Rappel == null || !panneau.Rappel.text.StartsWith(PanneauDesCommandes.RAPPEL, StringComparison.Ordinal))
                manque.Add("le rappel ne commence pas par « " + PanneauDesCommandes.RAPPEL + " » : « " + (panneau.Rappel != null ? panneau.Rappel.text : "") + " »");
            if (manque.Count > 0) throw new InvalidOperationException("la salle en combat ne montre pas son rappel :\n" + string.Join("\n", manque));

            // Le héros, ses pieds et sa tête sont dans la photo, et le rappel, au coin bas gauche, y tient sans les couvrir.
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
                throw new InvalidOperationException("le rappel " + rect + " ne tient pas dans la photo de " + Capture.LARGEUR + " × " + Capture.HAUTEUR);
            var fautes = PanneauDesCommandes.Fautes(rect, Ecran(camera, pivot), new[] { Ecran(camera, pieds), Ecran(camera, tete) });
            if (fautes.Count > 0) throw new InvalidOperationException("le rappel couvre le héros :\n" + string.Join("\n", fautes));
        }

        // Le panneau est fabriqué, a une ligne pour chaque action (les légendes, relues des liaisons du héros) et un texte
        // non vide par ligne, et aucun autre.
        static void VerifierLePanneau(PanneauDesCommandes panneau, ControleDuHeros controle)
        {
            if (panneau.Toile == null) throw new InvalidOperationException("le panneau des commandes n'est pas fabriqué");
            using (var entreesDuTemps = new EntreesDuTemps())
            {
                var attendues = LegendesDesCommandes.Lignes(controle.Entrees, entreesDuTemps, controle.horloge.reglages, panneau.NomDeLaTouche);
                if (panneau.Lignes.Count != attendues.Count)
                    throw new InvalidOperationException("le panneau a " + panneau.Lignes.Count + " lignes au lieu de " + attendues.Count);
            }
            if (panneau.Textes.Count != panneau.Lignes.Count)
                throw new InvalidOperationException("le panneau a " + panneau.Textes.Count + " textes pour " + panneau.Lignes.Count + " lignes");
            foreach (var texte in panneau.Textes)
                if (string.IsNullOrWhiteSpace(texte.text)) throw new InvalidOperationException("un texte du panneau est vide : " + texte.name);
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
