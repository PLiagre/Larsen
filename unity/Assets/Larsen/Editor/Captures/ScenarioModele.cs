using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Le corps témoin du chemin des modèles, posé en jeu pour la photo (groupe « modele » : `-larsenScenario modele`), cinq
    // photos dans l'ordre de leur nom ; ce que l'une laisse dans la scène, la suivante le reprend. Le témoin est un corps à
    // squelette, peint à contours, qui joue sa marche ; il n'est jamais dans la scène du build, seul le scénario le pose. La
    // caméra du jeu garde la place où la scène l'a mise, sauf pour la photo de près.
    //   - « a-a-cote-du-mannequin » : le témoin debout au sol, à côté du mannequin de l'arène, de profil (il regarde vers la
    //     droite de l'image : sa marche se lit dans sa silhouette), au début de sa marche, les deux pieds au sol : le corps entier
    //     se voit, avec ses contours et son ombre.
    //   - « b-second-instant » : le même témoin aux trois quarts de sa marche, la jambe du côté de la caméra levée : la pose
    //     a changé.
    //   - « c-de-pres » : la caméra s'approche, le témoin remplit à peu près la moitié de la hauteur de l'image : on lit le
    //     trait du contour et les deux tons du corps.
    //   - « d-eclaire-en-blanc » : la caméra revient à sa place d'origine, le témoin est éclairé en blanc comme tout corps
    //     touché : chacun de ses rendus porte le bloc de couleur blanche.
    //   - « e-a-cote-d-une-zone-du-danger » : l'éclair est éteint, un disque de la zone du danger est dessiné au sol à côté du
    //     témoin, vers la caméra et sur sa droite : le corps ne se confond pas avec la couleur du danger.
    static class ScenarioModele
    {
        const string SUFFIXE = " modele";
        const string TYPE_DU_CONTACT = "contact";
        const string NOM_DU_DISQUE = "Disque de danger du témoin";
        const float ECART_AU_MANNEQUIN_M = 1.5f;
        const float ECART_A_LA_ZONE_M = 1.5f;
        const float DEVANT_LA_DROITE = 0.5f;
        const float PART_DE_LA_MARCHE_A = 0f;
        const float PART_DE_LA_MARCHE_B = 0.75f;
        const float PART_DE_LA_HAUTEUR_DE_PRES = 0.5f;
        const float TOURNE_AU_MOINS_DEG = 5f;
        const int IMAGES_DE_POSE = 10;

        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");

        static bool placeRetenue;
        static Vector3 positionDeLaCamera;
        static Quaternion rotationDeLaCamera;

        // Le témoin à côté du mannequin, vu par la caméra du jeu, au début de sa marche.
        [ScenarioDeCapture("modele", "a-a-cote-du-mannequin")]
        static IEnumerator ACoteDuMannequin(Camera camera)
        {
            if (camera == null) throw new InvalidOperationException("la caméra manque");
            positionDeLaCamera = camera.transform.position;
            rotationDeLaCamera = camera.transform.rotation;
            placeRetenue = true;

            var mannequin = Retrouver<Mannequin>();
            var regard = RegardHorizontal(camera);
            var droite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            var sol = mannequin.Corps != null ? mannequin.Corps.bounds.min.y : mannequin.transform.position.y;
            var position = mannequin.transform.position + droite * ECART_AU_MANNEQUIN_M;
            position.y = sol;
            // De profil : il regarde vers la droite de l'image, et sa marche se lit dans sa silhouette.
            float cap = Quaternion.LookRotation(droite, Vector3.up).eulerAngles.y;

            var temoin = TemoinEnScene.Poser(SUFFIXE, position, cap);
            temoin.Poser(PART_DE_LA_MARCHE_A * temoin.lecteur.Duree);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            VerifierLaVue(camera, temoin, mannequin);
        }

        // Le même témoin aux trois quarts de sa marche : la jambe du côté de la caméra est levée.
        [ScenarioDeCapture("modele", "b-second-instant")]
        static IEnumerator SecondInstant(Camera camera)
        {
            if (camera == null) throw new InvalidOperationException("la caméra manque");
            var temoin = TemoinEnScene.Trouver(SUFFIXE);
            var animateur = temoin.corps.GetComponent<Animator>();
            var gauche = animateur.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            var droite = animateur.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            if (gauche == null || droite == null) throw new InvalidOperationException("le témoin n'a pas ses deux cuisses dans son squelette");
            var avantGauche = gauche.localRotation;
            var avantDroite = droite.localRotation;

            temoin.Poser(PART_DE_LA_MARCHE_B * temoin.lecteur.Duree);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            float tourneGauche = Quaternion.Angle(avantGauche, gauche.localRotation);
            float tourneDroite = Quaternion.Angle(avantDroite, droite.localRotation);
            if (Mathf.Max(tourneGauche, tourneDroite) <= TOURNE_AU_MOINS_DEG)
                throw new InvalidOperationException("la pose n'a pas changé : les cuisses ont tourné de " + tourneGauche.ToString("0.0") + "° et " + tourneDroite.ToString("0.0") + "°");
            VerifierLaVue(camera, temoin, Retrouver<Mannequin>());
        }

        // La caméra s'approche : le témoin remplit à peu près la moitié de la hauteur de l'image.
        [ScenarioDeCapture("modele", "c-de-pres")]
        static IEnumerator DePres(Camera camera)
        {
            if (camera == null) throw new InvalidOperationException("la caméra manque");
            var temoin = TemoinEnScene.Trouver(SUFFIXE);
            var enveloppe = temoin.Enveloppe;
            var regard = camera.transform.forward;
            float demiChamp = Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2f);
            float distance = enveloppe.size.y / PART_DE_LA_HAUTEUR_DE_PRES / (2f * demiChamp);
            camera.transform.SetPositionAndRotation(enveloppe.center - regard * distance, camera.transform.rotation);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            VerifierQueLeCorpsSeVoit(camera, temoin);
        }

        // La caméra revient à sa place ; le témoin s'éclaire en blanc, comme les autres corps touchés.
        [ScenarioDeCapture("modele", "d-eclaire-en-blanc")]
        static IEnumerator EclaireEnBlanc(Camera camera)
        {
            if (camera == null) throw new InvalidOperationException("la caméra manque");
            var temoin = TemoinEnScene.Trouver(SUFFIXE);
            RendreLaCamera(camera);

            var eclair = new MaterialPropertyBlock();
            eclair.SetColor(COULEUR, Color.white);
            var rendus = temoin.Rendus;
            if (rendus.Length == 0) throw new InvalidOperationException("le témoin n'a aucun rendu");
            foreach (var rendu in rendus)
                rendu.SetPropertyBlock(eclair);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            var lu = new MaterialPropertyBlock();
            foreach (var rendu in rendus)
            {
                rendu.GetPropertyBlock(lu);
                if (lu.GetColor(COULEUR) != Color.white)
                    throw new InvalidOperationException("le rendu « " + rendu.name + " » du témoin ne porte pas la couleur blanche de l'éclair");
            }
            VerifierLaVue(camera, temoin, Retrouver<Mannequin>());
        }

        // L'éclair s'éteint ; un disque de la zone du danger est dessiné au sol, devant le témoin, sur sa droite.
        [ScenarioDeCapture("modele", "e-a-cote-d-une-zone-du-danger")]
        static IEnumerator ACoteDUneZoneDuDanger(Camera camera)
        {
            if (camera == null) throw new InvalidOperationException("la caméra manque");
            var temoin = TemoinEnScene.Trouver(SUFFIXE);
            RendreLaCamera(camera);
            foreach (var rendu in temoin.Rendus)
                rendu.SetPropertyBlock(null);

            var mannequin = Retrouver<Mannequin>();
            // Devant le témoin, vers la caméra et sur sa droite : le disque ne recouvre ni le mannequin ni le témoin.
            var droite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            var direction = (droite + -RegardHorizontal(camera) * DEVANT_LA_DROITE).normalized;
            float rayon;
            var disque = PoserLeDisque(temoin.corps.transform.position, direction, out rayon);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            var centre = disque.transform.position;
            VerifierQueCelaSeVoit(camera, "le centre du disque", centre);
            VerifierQueCelaSeVoit(camera, "le bord est du disque", centre + Vector3.right * rayon);
            VerifierQueCelaSeVoit(camera, "le bord ouest du disque", centre + Vector3.left * rayon);
            VerifierQueCelaSeVoit(camera, "le bord nord du disque", centre + Vector3.forward * rayon);
            VerifierQueCelaSeVoit(camera, "le bord sud du disque", centre + Vector3.back * rayon);
            VerifierLaVue(camera, temoin, mannequin);
        }

        // ----- la caméra et ce qui se voit -----

        static Vector3 RegardHorizontal(Camera camera)
        {
            var regard = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up);
            if (regard.sqrMagnitude < 1e-6f) throw new InvalidOperationException("la caméra regarde à la verticale : le cap du témoin n'est pas défini");
            return regard.normalized;
        }

        static void RendreLaCamera(Camera camera)
        {
            if (!placeRetenue) throw new InvalidOperationException("la place de la caméra n'a pas été retenue : le premier scénario du groupe n'a pas passé");
            camera.transform.SetPositionAndRotation(positionDeLaCamera, rotationDeLaCamera);
        }

        // Le témoin, son corps entier et le mannequin sont dans l'image.
        static void VerifierLaVue(Camera camera, TemoinEnScene.Temoin temoin, Mannequin mannequin)
        {
            VerifierQueLeCorpsSeVoit(camera, temoin);
            if (mannequin == null) throw new InvalidOperationException("le mannequin n'est plus dans la scène");
            VerifierQueCelaSeVoit(camera, "le mannequin", mannequin.transform.position);
        }

        static void VerifierQueLeCorpsSeVoit(Camera camera, TemoinEnScene.Temoin temoin)
        {
            if (temoin.corps == null || !temoin.corps.activeInHierarchy) throw new InvalidOperationException("le témoin n'est plus dans la scène");
            VerifierQueCelaSeVoit(camera, "le témoin", temoin.corps.transform.position);
            var enveloppe = temoin.Enveloppe;
            for (int i = 0; i < 8; i++)
            {
                var coin = enveloppe.center + Vector3.Scale(enveloppe.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                VerifierQueCelaSeVoit(camera, "un coin du corps du témoin", coin);
            }
        }

        // Le point est devant la caméra et dans l'image.
        static void VerifierQueCelaSeVoit(Camera camera, string quoi, Vector3 point)
        {
            var e = ScenarioAmbiance.Ecran(camera, point);
            if (e.z > 0 && e.x >= 0 && e.x <= 1 && e.y >= 0 && e.y <= 1) return;
            throw new InvalidOperationException(quoi + " ne se voit pas : il est en (" + e.x.ToString("0.00") + ", " + e.y.ToString("0.00") + ") de l'image, à " + e.z.ToString("0.0") + " m de la caméra");
        }

        // ----- le disque de la zone du danger -----

        // Dessine au sol, à `ecart` mètres du pied du témoin vers `direction` (au-delà du rayon du disque pour qu'il ne le
        // recouvre pas), un disque comme la zone d'un ennemi de contact : le contour et le remplissage de ses maillages, avec la
        // matière du danger du catalogue.
        static GameObject PoserLeDisque(Vector3 piedDuTemoin, Vector3 direction, out float rayon)
        {
            var catalogue = Retrouver<ControleDeLaSalle>().catalogue;
            var reglages = catalogue.Trouver(TYPE_DU_CONTACT);
            if (reglages == null) throw new InvalidOperationException("le catalogue ne connaît pas le type « " + TYPE_DU_CONTACT + " »");
            if (catalogue.matiereDuDanger == null) throw new InvalidOperationException("le catalogue n'a pas de matière du danger");
            if (reglages.formeDeLaZone != FormeDeLaZone.Disque) throw new InvalidOperationException("la zone de l'ennemi de contact n'est pas un disque");
            float exterieur = reglages.rayonDeLaZone;
            float interieur = exterieur - reglages.epaisseurDuContour;
            if (reglages.segmentsDeLaZone <= 0 || !(interieur > 0) || !(reglages.epaisseurDuContour > 0)) throw new InvalidOperationException("les réglages de la zone de l'ennemi de contact sont incohérents (segments, rayon, épaisseur)");

            var ancien = GameObject.Find(NOM_DU_DISQUE);
            if (ancien != null) Object.DestroyImmediate(ancien);
            var disque = new GameObject(NOM_DU_DISQUE);
            disque.transform.position = piedDuTemoin + direction * (ECART_A_LA_ZONE_M + exterieur);
            rayon = exterieur;
            Dessiner(disque.transform, "Contour", Maillage("FabriquerLeContour", reglages.segmentsDeLaZone, exterieur, interieur), reglages.hauteurDeLaZone, catalogue.matiereDuDanger);
            Dessiner(disque.transform, "Remplissage", Maillage("FabriquerLeRemplissage", reglages.segmentsDeLaZone, exterieur), reglages.hauteurDeLaZone, catalogue.matiereDuDanger);
            return disque;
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

        // Les maillages de la zone du danger, fabriqués par ses méthodes statiques (internes à l'assembly du jeu) : le disque
        // est donc dessiné comme une vraie zone.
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
