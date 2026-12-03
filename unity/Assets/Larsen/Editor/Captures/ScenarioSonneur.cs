using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Le sonneur, le boss des Orgues, en données (groupe « sonneur » : `-larsenScenario sonneur`), deux photos dans l'ordre de
    // leur nom. Il n'entre pas encore dans l'arène : le scénario le fabrique lui-même, par le catalogue des ennemis, depuis ses
    // réglages, et pose ses zones à la main, comme le contrôle du boss les poserait.
    //   - « a-silhouette » : le sonneur debout entre le premier boss et le lourd, tous trois tournés vers la caméra, le héros
    //     devant eux pour l'échelle ; de trois quarts, un peu de haut. On y voit le sonneur plus haut et bien plus étroit que le
    //     premier boss, et sans rien de commun avec le lourd.
    //   - « b-trois-coups » : le sonneur seul, face au héros à 5 m, ses trois zones au sol à la fois : le glas, un grand disque
    //     centré sur lui ; le battant, un disque loin devant lui, sur le héros ; la volée, un long couloir vers le côté, son
    //     trait à mi-course. Le glas et le battant sont à mi-annonce, la volée entre le départ de son trait et sa frappe.
    // Le héros reste à sa place de départ, loin du cercle du boss : rien n'engage le premier boss. Le temps du jeu est arrêté ;
    // les zones lisent une horloge du cœur figée au tempo du morceau du sonneur, chacune à son instant. Chaque scénario range
    // ce que le précédent a fabriqué, et échoue si un corps manque, si une zone ne se pose pas ou ne se voit pas, ou si ce
    // qu'il montre sort de l'image.
    static class ScenarioSonneur
    {
        const string CHEMIN_DU_CATALOGUE = "Assets/Larsen/Ennemis/CatalogueDesEnnemis.asset";
        const string CHEMIN_DES_REGLAGES = "Assets/Larsen/Boss/ReglagesDuSonneur.asset";
        const string CHEMIN_DU_FICHIER = "Assets/Larsen/Boss/BossDesOrgues.txt";
        const string CHEMIN_DU_MORCEAU = "Assets/Larsen/Musique/MorceauDuSonneur.asset";
        const int FREQUENCE = 48000;
        const int IMAGES_DE_POSE = 6;

        // « a-silhouette » : la rangée se tient à cette distance du héros, chacun à son écart de côté (le premier boss, le
        // sonneur, le lourd).
        const float DISTANCE_DE_LA_RANGEE_M = 7f;
        const float COTE_DU_PREMIER_BOSS_M = -6.5f;
        const float COTE_DU_SONNEUR_M = 0f;
        const float COTE_DU_LOURD_M = 4.5f;
        // « b-trois-coups » : le sonneur à cette distance du héros, et la part du couloir de la volée que le cadrage compte.
        const float DISTANCE_DU_SONNEUR_M = 5f;
        const float LONGUEUR_CADREE_M = 10f;
        // Les coups frappent sur ce temps de l'horloge figée ; chaque zone est lue à la moitié de ce qu'elle montre.
        const long TEMPS_DE_LA_FRAPPE = 8;
        const double MILIEU = 0.5;

        // La caméra : à `AZIMUT_DEG` de l'axe qui va du sujet au héros, `TANGAGE_DEG` au-dessus du sol, en `TOURS_DE_CADRAGE`
        // approches, ses points hors des marges de l'image (en parts de sa taille).
        const float AZIMUT_DEG = 25f;
        const float TANGAGE_DE_LA_RANGEE_DEG = 18f;
        const float TANGAGE_DES_COUPS_DEG = 48f;
        const int TOURS_DE_CADRAGE = 5;
        const float MARGE_DU_CADRAGE = 0.06f;
        const float MARGE_DE_LA_VERIFICATION = 0.02f;

        static readonly List<GameObject> fabriques = new List<GameObject>();

        [ScenarioDeCapture("sonneur", "a-silhouette")]
        static IEnumerator Silhouette(Camera camera)
        {
            var (catalogue, sonneur) = Preparer();
            var heros = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var ici = heros.transform.position;
            var loin = VersLaPlace(ici);
            var cote = Vector3.Cross(Vector3.up, loin).normalized;
            var centre = new Vector3(ici.x, 0, ici.z) + loin * DISTANCE_DE_LA_RANGEE_M;
            var versLeHeros = -loin;

            var premier = Garder(catalogue.FabriquerLeBoss(catalogue.boss, centre + cote * COTE_DU_PREMIER_BOSS_M, versLeHeros).gameObject);
            var leSonneur = Garder(catalogue.FabriquerLeBoss(sonneur, centre + cote * COTE_DU_SONNEUR_M, versLeHeros).gameObject);
            var lourd = catalogue.Fabriquer("lourd", centre + cote * COTE_DU_LOURD_M, heros, horloge, versLeHeros);
            Garder(lourd.gameObject);
            if (lourd.Zone != null) Garder(lourd.Zone.gameObject);
            heros.Relever(ici, Quaternion.LookRotation(loin, Vector3.up));
            Physics.SyncTransforms();
            yield return null;

            var corps = new List<(string quoi, Bounds enveloppe)>
            {
                ("le premier boss", Enveloppe(premier)),
                ("le sonneur", Enveloppe(leSonneur)),
                ("le lourd", Enveloppe(lourd.gameObject)),
                ("le héros", ScenarioCorps.Enveloppe(heros.Gestes.Habit)),
            };
            var sienne = corps[1].enveloppe;
            var celleDuPremier = corps[0].enveloppe;
            if (!(sienne.size.y > celleDuPremier.size.y)) throw new InvalidOperationException("le sonneur n'est pas plus haut que le premier boss : la photo ne le montrerait pas");
            if (!(sienne.size.x < celleDuPremier.size.x)) throw new InvalidOperationException("le sonneur n'est pas plus étroit que le premier boss : la photo ne le montrerait pas");

            Cadrer(camera, corps.SelectMany(c => Coins(c.enveloppe)).ToList(), Direction(versLeHeros, TANGAGE_DE_LA_RANGEE_DEG));
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            foreach (var (quoi, enveloppe) in corps)
                foreach (var coin in Coins(enveloppe))
                    VerifierQueCelaSeVoit(camera, quoi, coin);
        }

        [ScenarioDeCapture("sonneur", "b-trois-coups")]
        static IEnumerator TroisCoups(Camera camera)
        {
            var (catalogue, sonneur) = Preparer();
            var heros = Retrouver<ControleDuHeros>();
            var ici = heros.transform.position;
            var loin = VersLaPlace(ici);
            var auSol = new Vector3(ici.x, 0, ici.z) + loin * DISTANCE_DU_SONNEUR_M;
            var versLeHeros = -loin;
            var corps = catalogue.FabriquerLeBoss(sonneur, auSol, versLeHeros);
            Garder(corps.gameObject);
            heros.Relever(ici, Quaternion.LookRotation(loin, Vector3.up));
            Physics.SyncTransforms();

            var plan = PlanDuBoss.Lire(Texte(), SectionsDuMorceau(), sonneur.NomsDesAttaques());
            var morceau = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(CHEMIN_DU_MORCEAU);
            var horloge = new Horloge(CarteDesTemps.ATempoConstant(morceau.tempo, 0), FREQUENCE);

            // La volée part vers le côté qui a le plus de sol devant elle.
            var cote = Vector3.Cross(Vector3.up, loin).normalized;
            var sol = Sol();
            if (PlaceDevant(sol, auSol, -cote) > PlaceDevant(sol, auSol, cote)) cote = -cote;

            var ou = new Vector2(auSol.x, auSol.z);
            var versHeros = new Vector2(versLeHeros.x, versLeHeros.z).normalized;
            var deCote = new Vector2(cote.x, cote.z).normalized;
            var zones = new List<ZoneDuBoss>
            {
                Poser(sonneur, plan, "glas", horloge, ou, versHeros, catalogue.matiereDuDanger),
                Poser(sonneur, plan, "battant", horloge, ou, versHeros, catalogue.matiereDuDanger),
                Poser(sonneur, plan, "volee", horloge, ou, deCote, catalogue.matiereDuDanger),
            };
            yield return null;

            var points = new List<Vector3>();
            foreach (var zone in zones)
            {
                var a = zone.Attaque;
                if (a.Forme == FormeDeLaZone.Disque)
                {
                    if (!zone.Visible || !(zone.PartRemplie > 0) || !(zone.PartRemplie < 1))
                        throw new InvalidOperationException("la zone « " + zone.Nom + " » n'est pas à mi-annonce : visible " + zone.Visible + ", part " + zone.PartRemplie);
                    var centre = new Vector3(a.Centre.x, 0, a.Centre.y);
                    points.Add(centre + Vector3.right * a.Rayon);
                    points.Add(centre - Vector3.right * a.Rayon);
                    points.Add(centre + Vector3.forward * a.Rayon);
                    points.Add(centre - Vector3.forward * a.Rayon);
                }
                else
                {
                    if (!zone.Visible || !zone.TraitVisible || !(zone.PartRemplie > 0) || !(zone.PartRemplie < 1))
                        throw new InvalidOperationException("la zone « " + zone.Nom + " » ne montre pas son trait en course : visible " + zone.Visible + ", trait " + zone.TraitVisible + ", part " + zone.PartRemplie);
                    var depart = new Vector3(a.Centre.x, 0, a.Centre.y);
                    var direction = new Vector3(a.Direction.x, 0, a.Direction.y);
                    var travers = Vector3.Cross(Vector3.up, direction).normalized * a.DemiLargeur;
                    var bout = depart + direction * Mathf.Min(a.Longueur, LONGUEUR_CADREE_M);
                    points.AddRange(new[] { depart + travers, depart - travers, bout + travers, bout - travers });
                    var trait = zone.RenduDuTrait;
                    if (trait == null || !trait.enabled) throw new InvalidOperationException("le trait de la volée ne se voit pas");
                    if (zone.AvanceeDuTrait > LONGUEUR_CADREE_M) throw new InvalidOperationException("le trait de la volée est hors de la part cadrée du couloir");
                }
            }
            var enveloppeDuSonneur = Enveloppe(corps.gameObject);
            var enveloppeDuHeros = ScenarioCorps.Enveloppe(heros.Gestes.Habit);
            points.AddRange(Coins(enveloppeDuSonneur));
            points.AddRange(Coins(enveloppeDuHeros));

            Cadrer(camera, points, Direction(versLeHeros, TANGAGE_DES_COUPS_DEG));
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            foreach (var coin in Coins(enveloppeDuSonneur)) VerifierQueCelaSeVoit(camera, "le sonneur", coin);
            foreach (var coin in Coins(enveloppeDuHeros)) VerifierQueCelaSeVoit(camera, "le héros", coin);
            foreach (var zone in zones)
                VerifierQueCelaSeVoit(camera, "la zone « " + zone.Nom + " »", new Vector3(zone.Attaque.Centre.x, 0, zone.Attaque.Centre.y));
        }

        // Pose la zone de l'attaque `nom` du sonneur en `ou`, tournée vers `direction`, sur l'horloge figée : elle frappe au
        // temps `TEMPS_DE_LA_FRAPPE` et s'annonce les temps que dit son fichier. Elle est lue à mi-annonce ; un couloir, à
        // mi-course de son trait.
        static ZoneDuBoss Poser(ReglagesDuBoss reglages, PlanDuBoss plan, string nom, Horloge horloge, Vector2 ou,
            Vector2 direction, Material matiere)
        {
            if (!reglages.Attaque(nom, out var forme)) throw new InvalidOperationException("le sonneur ne sait pas dessiner « " + nom + " »");
            long debut = TEMPS_DE_LA_FRAPPE - plan.Attaque(nom).Annonce;
            var centre = ou + direction * forme.avanceeDeLaZone;
            if (!AttaqueDeLEnnemi.Poser(horloge, debut, TEMPS_DE_LA_FRAPPE, forme.avanceDuDepart, 0, forme.formeDeLaZone, centre, direction,
                    forme.rayonDeLaZone, forme.longueurDeLaZone, forme.largeurDeLaZone, out var attaque))
                throw new InvalidOperationException("l'attaque « " + nom + " » ne se pose pas sur l'horloge");
            var objet = Garder(new GameObject("Zone du sonneur " + nom));
            var zone = objet.AddComponent<ZoneDuBoss>();
            if (!zone.Poser(reglages, forme, attaque, matiere, 0))
                throw new InvalidOperationException("la zone « " + nom + " » ne se pose pas");
            double instant = attaque.EstUnTir
                ? attaque.InstantDuDepart + (attaque.InstantDeLaFrappe - attaque.InstantDuDepart) * MILIEU
                : attaque.InstantDuDebut + (attaque.InstantDeLaFrappe - attaque.InstantDuDebut) * MILIEU;
            zone.Actualiser(instant);
            return zone;
        }

        // Range ce que le scénario précédent a fabriqué, met de côté les ennemis de la scène et le mannequin, arrête le temps du
        // jeu, et rend le catalogue et les réglages du sonneur, tous deux sans faute.
        static (CatalogueDesEnnemis catalogue, ReglagesDuBoss sonneur) Preparer()
        {
            foreach (var objet in fabriques)
                if (objet != null) Object.Destroy(objet);
            fabriques.Clear();
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var mannequin = Object.FindFirstObjectByType<Mannequin>();
            if (mannequin != null)
            {
                if (mannequin.Toile != null) mannequin.Toile.gameObject.SetActive(false);
                mannequin.gameObject.SetActive(false);
            }
            Time.timeScale = 0f;

            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(CHEMIN_DU_CATALOGUE);
            if (catalogue == null) throw new InvalidOperationException("le catalogue des ennemis n'est pas à " + CHEMIN_DU_CATALOGUE);
            if (catalogue.boss == null) throw new InvalidOperationException("le catalogue des ennemis n'a pas de premier boss");
            var sonneur = AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(CHEMIN_DES_REGLAGES);
            if (sonneur == null) throw new InvalidOperationException("les réglages du sonneur ne sont pas à " + CHEMIN_DES_REGLAGES);
            var fautes = sonneur.Fautes();
            if (fautes.Count > 0) throw new InvalidOperationException("les réglages du sonneur sont incomplets :\n" + string.Join("\n", fautes));
            return (catalogue, sonneur);
        }

        static GameObject Garder(GameObject objet)
        {
            fabriques.Add(objet);
            return objet;
        }

        static string Texte()
        {
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(CHEMIN_DU_FICHIER);
            if (fichier == null) throw new InvalidOperationException("le fichier du sonneur n'est pas à " + CHEMIN_DU_FICHIER);
            return fichier.text;
        }

        static List<string> SectionsDuMorceau()
        {
            var morceau = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(CHEMIN_DU_MORCEAU);
            if (morceau == null || morceau.sections == null) throw new InvalidOperationException("le morceau du sonneur n'est pas à " + CHEMIN_DU_MORCEAU);
            return morceau.sections.Select(s => s.nom).ToList();
        }

        // L'étendue du sol de l'arène.
        static Bounds Sol()
        {
            var objet = GameObject.Find("Sol");
            var rendu = objet != null ? objet.GetComponent<Renderer>() : null;
            if (rendu == null) throw new InvalidOperationException("la scène n'a pas de sol avec un rendu : son étendue n'est pas connue");
            return rendu.bounds;
        }

        // La distance de `depuis` au bord du sol, droit dans la direction `direction` (dans le plan du sol, de longueur 1).
        static float PlaceDevant(Bounds sol, Vector3 depuis, Vector3 direction)
        {
            float x = direction.x > 0 ? (sol.max.x - depuis.x) / direction.x : direction.x < 0 ? (sol.min.x - depuis.x) / direction.x : float.PositiveInfinity;
            float z = direction.z > 0 ? (sol.max.z - depuis.z) / direction.z : direction.z < 0 ? (sol.min.z - depuis.z) / direction.z : float.PositiveInfinity;
            return Mathf.Min(x, z);
        }

        // Du héros vers là où le scénario pose ce qu'il montre : le nord ou le sud, celui qui a le plus de sol.
        static Vector3 VersLaPlace(Vector3 ici)
        {
            var sol = Sol();
            return PlaceDevant(sol, ici, Vector3.forward) >= PlaceDevant(sol, ici, Vector3.back) ? Vector3.forward : Vector3.back;
        }

        // L'enveloppe de toutes les formes visibles d'un corps.
        static Bounds Enveloppe(GameObject objet)
        {
            Bounds? boite = null;
            foreach (var rendu in objet.GetComponentsInChildren<Renderer>())
            {
                if (!rendu.enabled) continue;
                if (boite == null) boite = rendu.bounds;
                else
                {
                    var plus = boite.Value;
                    plus.Encapsulate(rendu.bounds);
                    boite = plus;
                }
            }
            if (boite == null) throw new InvalidOperationException(objet.name + " n'a aucune forme qui se voie : le corps manque");
            return boite.Value;
        }

        // Du sujet vers la caméra : vers le héros, tourné de `AZIMUT_DEG`, levé de `tangage` degrés.
        static Vector3 Direction(Vector3 versLeHeros, float tangage)
        {
            var aPlat = Quaternion.AngleAxis(AZIMUT_DEG, Vector3.up) * Vector3.ProjectOnPlane(versLeHeros, Vector3.up).normalized;
            float t = tangage * Mathf.Deg2Rad;
            return (aPlat * Mathf.Cos(t) + Vector3.up * Mathf.Sin(t)).normalized;
        }

        // La caméra regarde le milieu des points depuis `direction`, puis s'approche ou recule jusqu'à ce que le plus excentré
        // touche la marge de l'image.
        static void Cadrer(Camera camera, List<Vector3> points, Vector3 direction)
        {
            if (camera.orthographic) throw new InvalidOperationException("la caméra est orthographique : le cadrage attend une perspective");
            if (points.Count == 0) throw new InvalidOperationException("rien à cadrer");
            var boite = new Bounds(points[0], Vector3.zero);
            foreach (var p in points) boite.Encapsulate(p);
            float distance = Mathf.Max(boite.extents.magnitude, 1f) / Mathf.Sin(camera.fieldOfView * Mathf.Deg2Rad / 2) * 1.1f;
            camera.transform.rotation = Quaternion.LookRotation(-direction, Vector3.up);
            for (int tour = 0; tour < TOURS_DE_CADRAGE; tour++)
            {
                camera.transform.position = boite.center + direction * distance;
                float rapport = 0;
                foreach (var p in points)
                {
                    var e = Ecran(camera, p);
                    rapport = Mathf.Max(rapport, Mathf.Abs(e.x - 0.5f) / (0.5f - MARGE_DU_CADRAGE), Mathf.Abs(e.y - 0.5f) / (0.5f - MARGE_DU_CADRAGE));
                }
                if (!(rapport > 0)) throw new InvalidOperationException("les points à cadrer sont réduits à un point");
                distance *= rapport;
            }
            camera.transform.position = boite.center + direction * distance;
        }

        static IEnumerable<Vector3> Coins(Bounds boite)
        {
            for (int i = 0; i < 8; i++)
                yield return boite.center + Vector3.Scale(boite.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
        }

        // Le point d'écran de `point` sur l'image de la capture : x et y en parts de sa largeur et de sa hauteur depuis le coin
        // bas gauche. Un point derrière la caméra est une erreur.
        static Vector2 Ecran(Camera camera, Vector3 point)
        {
            var projection = Matrix4x4.Perspective(camera.fieldOfView, (float)Capture.LARGEUR / Capture.HAUTEUR, camera.nearClipPlane, camera.farClipPlane);
            var clip = projection * camera.worldToCameraMatrix * new Vector4(point.x, point.y, point.z, 1);
            if (!(clip.w > 0)) throw new InvalidOperationException("le point " + point + " est derrière la caméra");
            return new Vector2((clip.x / clip.w + 1) / 2, (clip.y / clip.w + 1) / 2);
        }

        static void VerifierQueCelaSeVoit(Camera camera, string quoi, Vector3 point)
        {
            var e = Ecran(camera, point);
            if (e.x < MARGE_DE_LA_VERIFICATION || e.x > 1 - MARGE_DE_LA_VERIFICATION || e.y < MARGE_DE_LA_VERIFICATION || e.y > 1 - MARGE_DE_LA_VERIFICATION)
                throw new InvalidOperationException(quoi + " sort du cadre : un point est en (" + e.x.ToString("0.00") + ", " + e.y.ToString("0.00") + ") de l'image");
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
