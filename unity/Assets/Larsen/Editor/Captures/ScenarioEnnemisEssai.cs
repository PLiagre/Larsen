using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Les trois corps d'essai des guerriers morts (groupe « ennemis-essai » : `-larsenScenario ennemis-essai`), cinq photos
    // dans l'ordre de leur nom, puis la lame du héros sur le mannequin ; ce qu'une photo pose reste pour la suivante. Les corps n'entrent pas dans le jeu : le
    // scénario les pose lui-même, un par type d'ennemi que les réglages des modèles nomment (contact, tireur, lourd), et
    // les mène par leur lecteur, à l'instant voulu. La caméra reste celle du jeu : on ne la déplace pas, les corps se
    // placent dans son champ, avec le héros et le mannequin de l'arène. Une zone du danger est dessinée au sol à côté
    // d'eux, comme celle d'un ennemi de contact : c'est elle qui doit se voir le mieux.
    //   - « a-trois-au-repos » : les trois corps côte à côte, au repos, tournés de trois quarts vers la caméra, leurs
    //     silhouettes écartées pour qu'aucune ne chevauche sa voisine ;
    //   - « b-arme-levee » : à la fin de l'annonce, l'arme levée (la corde de l'archer tendue) ;
    //   - « c-coup-abattu » : à la fin de l'annonce, le coup abattu, ou la flèche partie ;
    //   - « d-corps-renverse » : en pleine projection, le corps renversé en l'air ;
    //   - « e-corps-a-terre » : à la dernière pose de la chute, le corps couché au sol ;
    //   - « f-lame-au-coup » : le héros face au mannequin, à la première image du coup de son attaque, la lame déjà sur le
    //     mannequin ; caméra cadrée sur le héros et le mannequin (`ScenarioHerosAnime.LaLameSurLeMannequin`).
    // Chaque photo échoue si un corps n'est pas dans l'image, si les silhouettes se chevauchent à la première, si la pose
    // ne dit pas ce que la photo annonce (la main levée, le coup parti, le corps penché, le corps couché), ou si la zone
    // du danger sort de l'image. Un lecteur ne pose qu'une fois : il est détruit juste après, et la pose doit rester.
    static class ScenarioEnnemisEssai
    {
        const string GROUPE = "ennemis-essai";
        static readonly string[] TYPES = { "contact", "tireur", "lourd" };
        const string NOM_DE_LA_ZONE = "Zone du danger des guerriers d'essai";
        const string PREFIXE_DU_CORPS = "Guerrier d'essai ";
        const string TYPE_DE_LA_ZONE = "contact";
        // Le banc du pillard : le corps d'essai du contact, chargé par son dossier, hors des réglages des modèles.
        const string TYPE_DU_BANC = "contact";
        const string DOSSIER_DU_BANC = "pillard-essai";
        const int IMAGES_DE_POSE = 6;
        // Le tour de la zone du danger se lit en ce nombre de points, à cette marge de l'image.
        const int POINTS_DU_TOUR = 24;
        const float MARGE_DE_LA_ZONE = 0.03f;

        // Les gestes d'un ennemi que les photos lisent, et leurs instants en secondes de l'animation : l'arme levée à la fin
        // de l'annonce (pillard, archer, porte-bouclier), le renversé en plein vol de la projection ; le coup abattu et le
        // corps à terre sont la dernière pose de leur geste.
        const string REPOS = "repos";
        const string ANNONCE = "annonce";
        const string PROJECTION = "projection";
        const string CHUTE = "chute";
        static readonly double[] ARME_LEVEE_S = { 0.75, 0.73, 1.57 };
        const double RENVERSE_S = 0.34;

        // Où se posent les corps, dans le plan du sol vu de la caméra : à droite (r) et vers le fond (a), en mètres, à partir
        // du héros ; l'écart entre deux corps du rang ; la zone du danger ; et le regard des corps, de trois quarts : à mi-chemin
        // entre la caméra et la droite de l'écran, pour que le corps couché ne se lise pas à plat vu de face.
        const float RANG_A_M = 5.0f;
        const float RANG_R_M = -0.5f;
        const float ECART_DU_RANG_M = 4.0f;
        const float ZONE_A_M = -1.5f;
        const float ZONE_R_M = -4.5f;
        const float PART_VERS_LA_DROITE = 0.5f;

        // Les mesures des poses : la main levée dépasse sa hauteur de repos d'au moins ceci, une main bouge d'au moins ceci du
        // levé à l'abattu, un corps renversé penche d'au moins ceci de la verticale, un corps à terre d'au moins ceci et
        // tient sous cette part de sa hauteur.
        const float MAIN_LEVEE_AU_MOINS_M = 0.1f;
        const float MAIN_QUI_BOUGE_AU_MOINS_M = 0.2f;
        const float RENVERSE_AU_MOINS_DEG = 40f;
        const float A_TERRE_AU_MOINS_DEG = 70f;
        const float PART_DE_LA_HAUTEUR_A_TERRE = 0.5f;
        // Une pose qui reste après la mort de son lecteur ne bouge pas de plus que ceci.
        const float TOLERANCE_M = 0.001f;

        // Un corps posé : son type, son dossier, son objet, son squelette, ses gestes, et ce que les photos ont retenu de lui.
        sealed class Guerrier
        {
            public string type, dossier;
            public float hauteur;
            public GameObject corps;
            public Animator animateur;
            public readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
            public Vector3? mainDroiteLevee, mainGaucheLevee;
            public float? hauteurDesMainsAuRepos;
        }

        static readonly List<Guerrier> guerriers = new List<Guerrier>();
        static float rayonDeLaZone;

        // ----- les scénarios -----

        [ScenarioDeCapture(GROUPE, "a-trois-au-repos")]
        static IEnumerator TroisAuRepos(Camera camera)
        {
            var heros = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            ScenarioEnnemi.MettreLEnnemiDeCote();
            Time.timeScale = 0f;
            if (mannequin.Toile != null) mannequin.Toile.gameObject.SetActive(false);
            Retirer();

            var depart = new Vector3(heros.transform.position.x, 0, heros.transform.position.z);
            var droite = VersLaDroite(camera);
            var fond = VersLeFond(camera);
            var versLaCamera = -fond;
            var reglages = ControleDesModeles.Reglages();
            if (reglages == null) throw new InvalidOperationException("les réglages des modèles manquent : " + ControleDesModeles.CHEMIN_DES_REGLAGES);
            var catalogue = Retrouver<ControleDeLaSalle>().catalogue;
            if (catalogue == null) throw new InvalidOperationException("la salle de la scène n'a pas de catalogue des ennemis");

            for (int i = 0; i < TYPES.Length; i++)
            {
                var type = TYPES[i];
                // Le contact porte le banc du pillard, que les réglages ne nomment plus : le pillard de Meshy a ses photos
                // dans « ennemis-animes ».
                string dossier = type == TYPE_DU_BANC ? DOSSIER_DU_BANC : reglages.DossierDuType(type);
                if (string.IsNullOrWhiteSpace(dossier)) throw new InvalidOperationException("les réglages des modèles ne nomment aucun dossier pour le type « " + type + " »");
                var enn = catalogue.Trouver(type);
                if (enn == null) throw new InvalidOperationException("le catalogue ne connaît pas le type « " + type + " »");

                var auSol = depart + droite * (RANG_R_M + (i - (TYPES.Length - 1) / 2f) * ECART_DU_RANG_M) + fond * RANG_A_M;
                var regard = Vector3.Slerp(versLaCamera, droite, PART_VERS_LA_DROITE);
                guerriers.Add(Poser(type, dossier, enn.hauteurDuCorps, auSol, regard));
            }
            PoserLaZone(depart + droite * ZONE_R_M + fond * ZONE_A_M, catalogue);

            foreach (var g in guerriers) Jouer(g, REPOS, 0, true);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            foreach (var g in guerriers)
            {
                g.hauteurDesMainsAuRepos = Main(g, HumanBodyBones.RightHand).position.y - Main(g, HumanBodyBones.Hips).position.y;
            }
            Verifier(camera, "les trois au repos", true);
        }

        [ScenarioDeCapture(GROUPE, "b-arme-levee")]
        static IEnumerator ArmeLevee(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            for (int i = 0; i < guerriers.Count; i++)
                Jouer(guerriers[i], ANNONCE, ARME_LEVEE_S[i], false);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            foreach (var g in guerriers)
            {
                var main = Main(g, HumanBodyBones.RightHand);
                var bassin = Main(g, HumanBodyBones.Hips);
                float haut = main.position.y - bassin.position.y;
                if (!(haut > g.hauteurDesMainsAuRepos + MAIN_LEVEE_AU_MOINS_M))
                    throw new InvalidOperationException("l'arme du " + g.type + " n'est pas levée : sa main est à " + haut.ToString("0.00") + " m au-dessus du bassin, au repos à " + g.hauteurDesMainsAuRepos.Value.ToString("0.00") + " m");
                g.mainDroiteLevee = main.position;
                g.mainGaucheLevee = Main(g, HumanBodyBones.LeftHand).position;
            }
            Verifier(camera, "l'arme levée", false);
        }

        [ScenarioDeCapture(GROUPE, "c-coup-abattu")]
        static IEnumerator CoupAbattu(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            foreach (var g in guerriers)
                Jouer(g, ANNONCE, g.clips[ANNONCE].length, false);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            foreach (var g in guerriers)
            {
                var droite = Main(g, HumanBodyBones.RightHand).position;
                var gauche = Main(g, HumanBodyBones.LeftHand).position;
                float bouge = Mathf.Max(Vector3.Distance(droite, g.mainDroiteLevee.Value), Vector3.Distance(gauche, g.mainGaucheLevee.Value));
                if (!(bouge >= MAIN_QUI_BOUGE_AU_MOINS_M))
                    throw new InvalidOperationException("le " + g.type + " n'a pas abattu son coup : ses mains ont bougé de " + bouge.ToString("0.00") + " m depuis l'arme levée");
                var pointe = PointeDeLArme(g);
                var bassin = Main(g, HumanBodyBones.Hips);
                float devant = Vector3.Dot(pointe - bassin.position, g.corps.transform.forward);
                if (!(devant > 0))
                    throw new InvalidOperationException("l'arme du " + g.type + " n'est pas devant lui après son coup : sa pointe est à " + (-devant).ToString("0.00") + " m derrière le bassin");
            }
            Verifier(camera, "le coup abattu", false);
        }

        [ScenarioDeCapture(GROUPE, "d-corps-renverse")]
        static IEnumerator CorpsRenverse(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            foreach (var g in guerriers)
                Jouer(g, PROJECTION, RENVERSE_S, false);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            foreach (var g in guerriers)
            {
                float penche = Penche(g);
                if (!(penche >= RENVERSE_AU_MOINS_DEG))
                    throw new InvalidOperationException("le " + g.type + " n'est pas renversé : son corps penche de " + penche.ToString("0") + "° de la verticale");
            }
            Verifier(camera, "le corps renversé", false);
        }

        [ScenarioDeCapture(GROUPE, "e-corps-a-terre")]
        static IEnumerator CorpsATerre(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            foreach (var g in guerriers)
                Jouer(g, CHUTE, g.clips[CHUTE].length, false);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            foreach (var g in guerriers)
            {
                float penche = Penche(g);
                if (!(penche >= A_TERRE_AU_MOINS_DEG))
                    throw new InvalidOperationException("le " + g.type + " n'est pas couché : son corps penche de " + penche.ToString("0") + "° de la verticale");
                float haut = Enveloppe(g).max.y - g.corps.transform.position.y;
                if (!(haut <= g.hauteur * PART_DE_LA_HAUTEUR_A_TERRE))
                    throw new InvalidOperationException("le " + g.type + " n'est pas à terre : il monte à " + haut.ToString("0.00") + " m sur " + g.hauteur.ToString("0.0") + " m");
            }
            Verifier(camera, "le corps à terre", false);
        }

        // La lame du héros sur le mannequin à la première image du coup de l'attaque, celle où le coup peut toucher : le
        // héros de l'arène, tourné vers le mannequin, mené par le même chemin que la photo du groupe « heros-anime ».
        [ScenarioDeCapture(GROUPE, "f-lame-au-coup")]
        static IEnumerator LameAuCoup(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            return ScenarioHerosAnime.LaLameSurLeMannequin(camera, Retrouver<Mannequin>(), true);
        }

        // ----- les corps -----

        // Le corps du dossier `dossier`, ses sept gestes, posé au sol à `auSol`, tourné vers `regard`.
        static Guerrier Poser(string type, string dossier, float hauteur, Vector3 auSol, Vector3 regard)
        {
            string racine = ImportDesModeles.DOSSIER + "/" + dossier + "/" + dossier;
            var modele = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(racine + ".fbx");
            if (modele == null) throw new InvalidOperationException("le corps du " + type + " n'est pas à " + racine + ".fbx");
            var g = new Guerrier { type = type, dossier = dossier, hauteur = hauteur };
            foreach (var geste in CalageDesGestes.GESTES_D_UN_ENNEMI)
            {
                var clip = ControleDesModeles.AnimationDe(racine + "@" + geste + ".fbx");
                if (clip == null) throw new InvalidOperationException("le geste « " + geste + " » du " + type + " n'a pas d'animation : " + racine + "@" + geste + ".fbx");
                g.clips[geste] = clip;
            }
            g.corps = Object.Instantiate(modele, auSol, Quaternion.LookRotation(regard, Vector3.up));
            g.corps.name = PREFIXE_DU_CORPS + dossier;
            g.animateur = g.corps.GetComponent<Animator>();
            if (g.animateur == null) throw new InvalidOperationException("le corps du " + type + " n'a pas d'Animator");
            // Les bornes d'un rendu pesé suivent sa pose : l'enveloppe lue est celle de la pose, pas celle d'un corps debout.
            foreach (var peau in g.corps.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                peau.updateWhenOffscreen = true;
            return g;
        }

        // Pose le corps à `instant` de son geste, puis détruit le lecteur : la pose doit rester sans lui.
        static void Jouer(Guerrier g, string geste, double instant, bool boucle)
        {
            Vector3[] avant;
            using (var lecteur = new LecteurDuModele(g.animateur, g.clips[geste], boucle))
            {
                lecteur.Poser(instant);
                avant = Os(g);
            }
            var apres = Os(g);
            for (int i = 0; i < avant.Length; i++)
                if (Vector3.Distance(avant[i], apres[i]) > TOLERANCE_M)
                    throw new InvalidOperationException("la pose du " + g.type + " (« " + geste + " » à " + instant.ToString("0.00") + " s) ne tient pas sans son lecteur");
        }

        static Vector3[] Os(Guerrier g) =>
            g.corps.GetComponentsInChildren<Transform>().Select(t => t.position).ToArray();

        static Transform Main(Guerrier g, HumanBodyBones os)
        {
            var t = g.animateur.GetBoneTransform(os);
            if (t == null) throw new InvalidOperationException("le " + g.type + " n'a pas l'os " + os);
            return t;
        }

        // La pointe de l'arme que tient sa main droite, dans le monde.
        static Vector3 PointeDeLArme(Guerrier g)
        {
            var main = Main(g, HumanBodyBones.RightHand);
            if (!ControleDesModeles.PointeDeLArme(g.corps, main, out var pointe))
                throw new InvalidOperationException("le " + g.type + " ne tient aucune arme dans sa main droite");
            return main.TransformPoint(pointe);
        }

        // L'angle, en degrés, de la verticale au corps : du bassin à la tête.
        static float Penche(Guerrier g) =>
            Vector3.Angle(Vector3.up, Main(g, HumanBodyBones.Head).position - Main(g, HumanBodyBones.Hips).position);

        static Bounds Enveloppe(Guerrier g) => ScenarioCorps.Enveloppe(g.corps);

        static void Retirer()
        {
            foreach (var g in guerriers)
                if (g.corps != null) Object.Destroy(g.corps);
            guerriers.Clear();
            foreach (var reste in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name.StartsWith(PREFIXE_DU_CORPS) || t.name == NOM_DE_LA_ZONE).ToArray())
                Object.DestroyImmediate(reste.gameObject);
        }

        // ----- la scène -----

        // Le sens de la droite de l'écran, dans le plan du sol.
        static Vector3 VersLaDroite(Camera camera)
        {
            var droite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up);
            if (droite.sqrMagnitude < 1e-6f) throw new InvalidOperationException("la caméra regarde à la verticale : sa droite n'est pas dans le plan du sol");
            return droite.normalized;
        }

        // Le sens du fond de l'écran (loin de la caméra), dans le plan du sol.
        static Vector3 VersLeFond(Camera camera)
        {
            var fond = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up);
            if (fond.sqrMagnitude < 1e-6f) throw new InvalidOperationException("la caméra regarde à la verticale : son fond n'est pas dans le plan du sol");
            return fond.normalized;
        }

        // Chaque corps est dans l'image ; à la première photo, leurs silhouettes ne se chevauchent pas ; la zone du danger
        // est entière dans l'image ; le héros, lui, n'a pas bougé.
        static void Verifier(Camera camera, string quoi, bool separes)
        {
            var rectangles = new List<Rect>();
            foreach (var g in guerriers)
            {
                if (g.corps == null || !g.corps.activeInHierarchy) throw new InvalidOperationException("le " + g.type + " n'est plus dans la scène (" + quoi + ")");
                var enveloppe = Enveloppe(g);
                ScenarioCorps.VerifierQueLeCorpsSeVoit(camera, "le " + g.type + " (" + quoi + ")", enveloppe);
                float xMin = 1, xMax = 0, yMin = 1, yMax = 0;
                foreach (var coin in ScenarioCorps.Coins(enveloppe))
                {
                    var e = ScenarioCorps.Ecran(camera, coin);
                    xMin = Mathf.Min(xMin, e.x); xMax = Mathf.Max(xMax, e.x);
                    yMin = Mathf.Min(yMin, e.y); yMax = Mathf.Max(yMax, e.y);
                }
                rectangles.Add(Rect.MinMaxRect(xMin, yMin, xMax, yMax));
                Debug.Log("ENNEMIS-ESSAI : " + quoi + ", " + g.type + " : de " + xMin.ToString("0.00") + " à " + xMax.ToString("0.00") + " en largeur, de " + yMin.ToString("0.00") + " à " + yMax.ToString("0.00") + " en hauteur, " + Enveloppe(g).size.y.ToString("0.00") + " m de haut");
            }
            if (separes)
                for (int i = 0; i < rectangles.Count; i++)
                    for (int j = i + 1; j < rectangles.Count; j++)
                        if (rectangles[i].xMin < rectangles[j].xMax && rectangles[j].xMin < rectangles[i].xMax)
                            throw new InvalidOperationException("les silhouettes du " + guerriers[i].type + " et du " + guerriers[j].type + " se chevauchent à l'image (" + quoi + ")");
            var zone = GameObject.Find(NOM_DE_LA_ZONE);
            if (zone == null) throw new InvalidOperationException("la zone du danger n'est plus dans la scène (" + quoi + ")");
            // Le tour de la zone, point par point : sa boîte alignée sur le monde déborderait de l'image sans que la zone en sorte.
            for (int k = 0; k < POINTS_DU_TOUR; k++)
            {
                float angle = 2 * Mathf.PI * k / POINTS_DU_TOUR;
                var point = zone.transform.position + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * rayonDeLaZone;
                var e = ScenarioCorps.Ecran(camera, point);
                if (e.x < MARGE_DE_LA_ZONE || e.x > 1 - MARGE_DE_LA_ZONE || e.y < MARGE_DE_LA_ZONE || e.y > 1 - MARGE_DE_LA_ZONE)
                    throw new InvalidOperationException("la zone du danger sort de l'image (" + quoi + ") : un point de son tour est en (" + e.x.ToString("0.00") + ", " + e.y.ToString("0.00") + ")");
            }
            var salle = Object.FindFirstObjectByType<ControleDeLaSalle>();
            if (salle != null && salle.Etat != EtatDeLaSalle.Attente)
                throw new InvalidOperationException("la salle s'est lancée sous la photo (" + quoi + ") : " + salle.Etat);
        }

        // ----- la zone du danger -----

        // Dessine au sol, en `centre`, une zone comme celle d'un ennemi de contact : le contour et le remplissage de ses
        // maillages (ceux de `ZoneDuDanger`, internes à l'assembly du jeu), avec la matière du danger du catalogue.
        static void PoserLaZone(Vector3 centre, CatalogueDesEnnemis catalogue)
        {
            var r = catalogue.Trouver(TYPE_DE_LA_ZONE);
            if (r == null) throw new InvalidOperationException("le catalogue ne connaît pas le type « " + TYPE_DE_LA_ZONE + " »");
            if (catalogue.matiereDuDanger == null) throw new InvalidOperationException("le catalogue n'a pas de matière du danger");
            if (r.formeDeLaZone != FormeDeLaZone.Disque) throw new InvalidOperationException("la zone de l'ennemi de contact n'est pas un disque");
            float exterieur = r.rayonDeLaZone;
            rayonDeLaZone = exterieur;
            float interieur = exterieur - r.epaisseurDuContour;
            if (r.segmentsDeLaZone <= 0 || !(interieur > 0) || !(r.epaisseurDuContour > 0))
                throw new InvalidOperationException("les réglages de la zone de l'ennemi de contact sont incohérents (segments, rayon, épaisseur)");

            var zone = new GameObject(NOM_DE_LA_ZONE);
            zone.transform.position = centre;
            Dessiner(zone.transform, "Contour", Maillage("FabriquerLeContour", r.segmentsDeLaZone, exterieur, interieur), r.hauteurDeLaZone, catalogue.matiereDuDanger);
            Dessiner(zone.transform, "Remplissage", Maillage("FabriquerLeRemplissage", r.segmentsDeLaZone, exterieur), r.hauteurDeLaZone, catalogue.matiereDuDanger);
        }

        // Un enfant à la hauteur de la zone, avec son maillage et la matière du danger, sans ombre.
        static void Dessiner(Transform parent, string nom, Mesh maillage, float hauteur, Material matiere)
        {
            var objet = new GameObject(nom, typeof(MeshFilter), typeof(MeshRenderer));
            objet.transform.SetParent(parent, false);
            objet.transform.localPosition = new Vector3(0, hauteur, 0);
            objet.GetComponent<MeshFilter>().sharedMesh = maillage;
            var rendu = objet.GetComponent<MeshRenderer>();
            rendu.sharedMaterial = matiere;
            rendu.shadowCastingMode = ShadowCastingMode.Off;
            rendu.receiveShadows = false;
        }

        static Mesh Maillage(string methode, params object[] arguments)
        {
            var fabrique = typeof(ZoneDuDanger).GetMethod(methode, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (fabrique == null) throw new InvalidOperationException("ZoneDuDanger n'a plus de méthode « " + methode + " »");
            var maillage = fabrique.Invoke(null, arguments) as Mesh;
            if (maillage == null || maillage.vertexCount == 0) throw new InvalidOperationException("ZoneDuDanger." + methode + " ne fabrique aucun maillage");
            return maillage;
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
