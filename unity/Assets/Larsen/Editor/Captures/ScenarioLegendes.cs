using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Larsen.Captures
{
    // Les légendes de l'arène (groupe « legendes » : `-larsenScenario legendes`), deux photos prises avec la caméra de jeu,
    // à sa distance de jeu : c'est ce que le joueur voit, et le rapport du panneau au héros et à la zone est le sien.
    //   - « arene-au-depart » : l'arène au départ, l'ennemi et sa zone mis de côté. Le panneau des commandes dit ses cinq
    //     lignes et ses trois phrases, le mot « Vie » précède les marques, le compteur du combo est caché.
    //   - « ennemi-a-portee » : l'ennemi remis à portée du héros, sa zone à moitié pleine, le combo monté. Le compteur dit
    //     son nombre et son mot. L'horloge audio est figée à mi-annonce : la zone, qui ne lit que l'horloge audio, reste à
    //     moitié quelle que soit la cadence de la capture, et le coup ne frappe pas.
    // Chaque scénario échoue si le panneau n'est pas fabriqué ou n'a pas toutes ses lignes, ou si le héros, le disque de
    // danger autour de lui (et la zone dessinée, pour le second) ne tiennent pas à l'écran hors du panneau.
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
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var controle = Retrouver<ControleDuHeros>();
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

            var ennemi = Retrouver<ControleDeLEnnemi>(true);
            VerifierLeDegagement(camera, panneau, controle, new[] { ("disque du danger", controle.transform.position, PanneauDesCommandes.BorneDuSol(ennemi.reglages, controle.Corps.radius)) });
        }

        [ScenarioDeCapture("legendes", "ennemi-a-portee")]
        static IEnumerator EnnemiAPortee(Camera camera)
        {
            RemettreLEnnemi();
            var controle = Retrouver<ControleDuHeros>();
            var ennemi = Retrouver<ControleDeLEnnemi>();
            var zone = Retrouver<ZoneDuDanger>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var combo = Retrouver<ComboDuHeros>();
            var compteur = Retrouver<CompteurDuCombo>();
            var panneau = Retrouver<PanneauDesCommandes>();
            if (ennemi.horloge != horloge) throw new InvalidOperationException("l'ennemi ne frappe pas sur le morceau de la scène");
            if (zone.ennemi != ennemi) throw new InvalidOperationException("la zone ne suit pas l'ennemi de la scène");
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

            // L'ennemi, frais, à portée du héros, sur le côté droit de l'écran ; il décide son attaque au milieu du temps
            // qui précède le début.
            var versLaCamera = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            ennemi.Poser(controle.transform.position + versLaCamera * (ennemi.reglages.porteeDeDeclenchement * PART_DE_LA_PORTEE));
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

            VerifierLePanneau(panneau, controle);
            var attaque = ennemi.Automate.Attaque;
            var centre = new Vector3(attaque.Centre.x, controle.transform.position.y, attaque.Centre.y);
            VerifierLeDegagement(camera, panneau, controle, new[]
            {
                ("zone dessinée", centre, attaque.Rayon),
                ("disque du danger", controle.transform.position, PanneauDesCommandes.BorneDuSol(ennemi.reglages, controle.Corps.radius)),
            });
            if (panneau.RectangleALEcran.Contains(compteur.PositionALEcran))
                throw new InvalidOperationException("le compteur du combo passe sous le panneau, en " + compteur.PositionALEcran);
        }

        // Le panneau est fabriqué, a une ligne pour chaque action (les légendes, relues des liaisons du héros) et un texte
        // non vide par ligne et par phrase.
        static void VerifierLePanneau(PanneauDesCommandes panneau, ControleDuHeros controle)
        {
            if (panneau.Toile == null) throw new InvalidOperationException("le panneau des commandes n'est pas fabriqué");
            using (var entreesDuTemps = new EntreesDuTemps())
            {
                var attendues = LegendesDesCommandes.Lignes(controle.Entrees, entreesDuTemps, controle.horloge.reglages, panneau.NomDeLaTouche);
                if (panneau.Lignes.Count != attendues.Count)
                    throw new InvalidOperationException("le panneau a " + panneau.Lignes.Count + " lignes au lieu de " + attendues.Count);
            }
            if (panneau.Textes.Count <= panneau.Lignes.Count) throw new InvalidOperationException("le panneau n'a aucune phrase");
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
        }

        static Vector2 Ecran(Camera camera, Vector3 point) => PanneauDesCommandes.PointALEcran(camera, Capture.LARGEUR, Capture.HAUTEUR, point);

        // Remet l'ennemi et sa zone, que le scénario précédent a mis de côté.
        static void RemettreLEnnemi()
        {
            foreach (var ennemi in UnityEngine.Object.FindObjectsByType<ControleDeLEnnemi>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                ennemi.gameObject.SetActive(true);
            foreach (var zone in UnityEngine.Object.FindObjectsByType<ZoneDuDanger>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                zone.gameObject.SetActive(true);
        }

        static T Retrouver<T>(bool memeCache = false) where T : UnityEngine.Object
        {
            var trouve = UnityEngine.Object.FindObjectsByType<T>(memeCache ? FindObjectsInactive.Include : FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
