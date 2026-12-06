using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Le corps d'essai du héros posé en jeu pour la photo de ses neuf gestes (groupe « gestes » : `-larsenScenario gestes`),
    // neuf photos dans l'ordre de leur nom ; ce que l'une laisse dans la scène, la suivante le reprend. Le corps est celui
    // du dossier que les réglages des modèles nomment pour le héros ; il est peint à contours, debout au sol à côté du
    // mannequin de l'arène, vu de trois quarts (il regarde vers la caméra et vers la droite de l'image). Il n'est jamais
    // dans la scène du build, seul le scénario le pose. La caméra du jeu garde la place où la scène l'a mise. Chaque
    // instant se tire du calage du geste et de la durée de son animation, jamais d'un chiffre écrit ici ; chaque photo
    // vérifie que le corps entier, le mannequin et la pointe de la lame sont dans l'image, et que la pose a changé depuis
    // la photo d'avant.
    //   - « a-repos » : le corps au premier instant de son repos, debout, la lame basse devant lui.
    //   - « b-course » : la course au quart de son cycle, une jambe levée.
    //   - « c-attaque » : l'attaque à la fin de son coup, le bras et la lame au bout de leur course.
    //   - « d-speciale » : la spéciale au milieu de son coup, la lame en plein mouvement.
    //   - « e-ultime » : l'ultime au début de son coup, la lame levée.
    //   - « f-dash » : le dash à la moitié de sa durée, le corps lancé.
    //   - « g-parade » : la parade au milieu de sa garde.
    //   - « h-coup-recu » : le coup reçu à la fin de son animation, le buste encore renversé en arrière.
    //   - « i-chute » : la chute à la fin de son animation, le corps au sol.
    static class ScenarioGestes
    {
        const string NOM_DU_CORPS = "Corps d'essai du héros (gestes)";
        const float ECART_AU_MANNEQUIN_M = 1.5f;
        const float TOURNE_AU_MOINS_DEG = 5f;
        const float POIDS_DE_LA_MAIN = 0.99f;
        const int IMAGES_DE_POSE = 10;

        static GameObject corps;
        static Animator animateur;
        static LecteurDuModele lecteur;
        static ControleDesModeles.Calage calage;
        static string dossier;
        static string nom;
        static Quaternion[] poseDuPrecedent;
        // La pointe de la lame : le sommet du maillage pesé sur la main droite le plus loin de l'os au repos.
        static SkinnedMeshRenderer renduDeLaLame;
        static int osDeLaLame = -1;
        static int sommetDeLaPointe = -1;

        // Pose le corps à côté du mannequin et le joue à son repos.
        [ScenarioDeCapture("gestes", "a-repos")]
        static IEnumerator Repos(Camera camera)
        {
            if (camera == null) throw new InvalidOperationException("la caméra manque");
            PoserLeCorps(camera);
            return Jouer(camera, "repos", (geste, duree) => 0);
        }

        // La course au quart de son cycle.
        [ScenarioDeCapture("gestes", "b-course")]
        static IEnumerator Course(Camera camera) =>
            Jouer(camera, "course", (geste, duree) => duree / 4);

        // L'attaque à la fin de son coup.
        [ScenarioDeCapture("gestes", "c-attaque")]
        static IEnumerator Attaque(Camera camera) =>
            Jouer(camera, "attaque", (geste, duree) => Repere(geste).fin);

        // La spéciale au milieu de son coup.
        [ScenarioDeCapture("gestes", "d-speciale")]
        static IEnumerator Speciale(Camera camera) =>
            Jouer(camera, "speciale", (geste, duree) => (Repere(geste).debut + Repere(geste).fin) / 2);

        // L'ultime au début de son coup : la lame est levée.
        [ScenarioDeCapture("gestes", "e-ultime")]
        static IEnumerator Ultime(Camera camera) =>
            Jouer(camera, "ultime", (geste, duree) => Repere(geste).debut);

        // Le dash à la moitié de sa durée.
        [ScenarioDeCapture("gestes", "f-dash")]
        static IEnumerator Dash(Camera camera) =>
            Jouer(camera, "dash", (geste, duree) => duree / 2);

        // La parade au milieu de sa garde.
        [ScenarioDeCapture("gestes", "g-parade")]
        static IEnumerator Parade(Camera camera) =>
            Jouer(camera, "parade", (geste, duree) => (Repere(geste).debut + Repere(geste).fin) / 2);

        // Le coup reçu à la fin de son animation.
        [ScenarioDeCapture("gestes", "h-coup-recu")]
        static IEnumerator CoupRecu(Camera camera) =>
            Jouer(camera, "coup-recu", (geste, duree) => duree);

        // La chute à la fin de son animation : le corps est couché.
        [ScenarioDeCapture("gestes", "i-chute")]
        static IEnumerator Chute(Camera camera) =>
            Jouer(camera, "chute", (geste, duree) => duree);

        // ----- le corps -----

        // Instancie le corps du héros à côté du mannequin, vu de trois quarts, et retient ce qu'il faut aux gestes.
        static void PoserLeCorps(Camera camera)
        {
            nom = ControleDesModeles.NomDuHeros();
            if (string.IsNullOrWhiteSpace(nom)) throw new InvalidOperationException("les réglages des modèles ne nomment pas le dossier du héros");
            dossier = ImportDesModeles.DOSSIER + "/" + nom;

            var modele = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(dossier + "/" + nom + ".fbx");
            if (modele == null) throw new InvalidOperationException("le corps du héros ne se charge pas : " + dossier + "/" + nom + ".fbx");
            string fichierDeCalage = Path.Combine(Application.dataPath, "..", dossier, ControleDesModeles.FICHIER_DE_CALAGE);
            if (!File.Exists(fichierDeCalage)) throw new InvalidOperationException("le calage du héros manque : " + dossier + "/" + ControleDesModeles.FICHIER_DE_CALAGE);
            calage = ControleDesModeles.LireLeCalage(File.ReadAllText(fichierDeCalage));
            if (calage.fautes.Count > 0)
                throw new InvalidOperationException("le calage du héros a des fautes de forme : " + string.Join(" ; ", calage.fautes));

            // Un corps d'un passage précédent et son lecteur s'en vont.
            lecteur?.Dispose();
            lecteur = null;
            var ancien = GameObject.Find(NOM_DU_CORPS);
            if (ancien != null) Object.DestroyImmediate(ancien);
            poseDuPrecedent = null;

            var mannequin = Retrouver<Mannequin>();
            var regard = RegardHorizontal(camera);
            var droite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            var sol = mannequin.Corps != null ? mannequin.Corps.bounds.min.y : mannequin.transform.position.y;
            var position = mannequin.transform.position + droite * ECART_AU_MANNEQUIN_M;
            position.y = sol;
            // De trois quarts : il regarde vers la caméra et vers la droite de l'image.
            var devant = (-regard + droite).normalized;
            float cap = Quaternion.LookRotation(devant, Vector3.up).eulerAngles.y;

            corps = Object.Instantiate(modele, position, Quaternion.Euler(0, cap, 0));
            corps.name = NOM_DU_CORPS;
            animateur = corps.GetComponent<Animator>();
            if (animateur == null) throw new InvalidOperationException("le corps du héros n'a pas d'Animator");
            // Les bornes suivent la pose : une chute couchée ne garde pas celles d'un corps debout.
            foreach (var rendu in corps.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                rendu.updateWhenOffscreen = true;
            TrouverLaPointe();
        }

        // Le sommet de la lame le plus loin de la main au repos : parmi les sommets pesés tout entiers sur l'os de la main
        // droite, celui dont la position dans l'espace de l'os est la plus éloignée de l'origine de l'os.
        static void TrouverLaPointe()
        {
            var main = animateur.GetBoneTransform(HumanBodyBones.RightHand);
            if (main == null) throw new InvalidOperationException("le corps du héros n'a pas de main droite dans son squelette");
            renduDeLaLame = null;
            osDeLaLame = -1;
            sommetDeLaPointe = -1;
            float plusLoin = -1f;
            foreach (var rendu in corps.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var maillage = rendu.sharedMesh;
                if (maillage == null) continue;
                int os = Array.IndexOf(rendu.bones, main);
                if (os < 0) continue;
                var parSommet = maillage.GetBonesPerVertex();
                var poids = maillage.GetAllBoneWeights();
                if (parSommet.Length == 0 || poids.Length == 0)
                    throw new InvalidOperationException("le maillage « " + maillage.name + " » n'a pas de poids d'os lisibles : la lame ne se trouve pas");
                var sommets = maillage.vertices;
                if (sommets.Length != maillage.vertexCount)
                    throw new InvalidOperationException("le maillage « " + maillage.name + " » n'a pas de sommets lisibles : la pointe de la lame ne se trouve pas");
                var reposDesOs = maillage.bindposes;
                if (os >= reposDesOs.Length) throw new InvalidOperationException("le maillage « " + maillage.name + " » n'a pas de pose de repos pour la main droite");

                int decalage = 0;
                for (int v = 0; v < parSommet.Length; v++)
                {
                    if (parSommet[v] > 0)
                    {
                        var principal = poids[decalage];
                        if (principal.boneIndex == os && principal.weight > POIDS_DE_LA_MAIN)
                        {
                            float loin = reposDesOs[os].MultiplyPoint3x4(sommets[v]).magnitude;
                            if (loin > plusLoin)
                            {
                                plusLoin = loin;
                                renduDeLaLame = rendu;
                                osDeLaLame = os;
                                sommetDeLaPointe = v;
                            }
                        }
                    }
                    decalage += parSommet[v];
                }
            }
            if (sommetDeLaPointe < 0) throw new InvalidOperationException("aucun sommet du corps du héros n'est pesé sur sa main droite : la lame ne se trouve pas");
        }

        // La pointe de la lame dans le monde, pour la pose courante.
        static Vector3 PointeDeLaLame()
        {
            var maillage = renduDeLaLame.sharedMesh;
            var repos = maillage.bindposes[osDeLaLame].MultiplyPoint3x4(maillage.vertices[sommetDeLaPointe]);
            return renduDeLaLame.bones[osDeLaLame].localToWorldMatrix.MultiplyPoint3x4(repos);
        }

        // ----- un geste -----

        // Le repère du geste, coup ou garde ; une exception s'il manque.
        static ControleDesModeles.CalageDUnGeste Repere(ControleDesModeles.CalageDUnGeste geste)
        {
            if (string.IsNullOrEmpty(geste.repere) || !(geste.fin > geste.debut))
                throw new InvalidOperationException("le calage de « " + geste.geste + " » n'a pas de repère : l'instant le plus fort ne se calcule pas");
            return geste;
        }

        // Joue `nomDuGeste` sur le corps à l'instant que `instant` tire de son calage et de sa durée, attend des images,
        // puis vérifie la vue et la pose.
        static IEnumerator Jouer(Camera camera, string nomDuGeste, Func<ControleDesModeles.CalageDUnGeste, double, double> instant)
        {
            if (camera == null) throw new InvalidOperationException("la caméra manque");
            if (corps == null || !corps.activeInHierarchy || animateur == null)
                throw new InvalidOperationException("le corps d'essai du héros n'est plus dans la scène : le premier scénario du groupe n'a pas passé");
            if (calage == null || !calage.gestes.TryGetValue(nomDuGeste, out var geste))
                throw new InvalidOperationException("le calage du héros ne dit rien de « " + nomDuGeste + " »");

            string chemin = dossier + "/" + nom + "@" + nomDuGeste + ".fbx";
            var clip = ControleDesModeles.AnimationDe(chemin);
            if (clip == null) throw new InvalidOperationException("le geste « " + nomDuGeste + " » n'a pas d'animation : " + chemin);

            lecteur?.Dispose();
            lecteur = new LecteurDuModele(animateur, clip, geste.boucle);
            double quand = instant(geste, lecteur.Duree);
            lecteur.Poser(quand);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
            {
                lecteur.Poser(quand);
                yield return null;
            }
            lecteur.Poser(quand);

            Verifier(camera, nomDuGeste);
        }

        // ----- ce qui se voit -----

        static void Verifier(Camera camera, string nomDuGeste)
        {
            if (corps == null || !corps.activeInHierarchy) throw new InvalidOperationException("le corps d'essai du héros n'est plus dans la scène");
            VerifierQueCelaSeVoit(camera, "le corps du héros", corps.transform.position);
            var rendus = corps.GetComponentsInChildren<Renderer>(true);
            if (rendus.Length == 0) throw new InvalidOperationException("le corps du héros n'a aucun rendu");
            var enveloppe = rendus[0].bounds;
            foreach (var rendu in rendus.Skip(1)) enveloppe.Encapsulate(rendu.bounds);
            for (int i = 0; i < 8; i++)
            {
                var coin = enveloppe.center + Vector3.Scale(enveloppe.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                VerifierQueCelaSeVoit(camera, "un coin du corps du héros (« " + nomDuGeste + " »)", coin);
            }

            var mannequin = Retrouver<Mannequin>();
            VerifierQueCelaSeVoit(camera, "le mannequin", mannequin.transform.position);
            VerifierQueCelaSeVoit(camera, "la pointe de la lame (« " + nomDuGeste + " »)", PointeDeLaLame());

            var pose = SautDePose.LirePose(animateur);
            if (pose.Length == 0) throw new InvalidOperationException("le corps du héros n'a aucun os humain : sa pose ne se lit pas");
            if (poseDuPrecedent != null)
            {
                float ecart = SautDePose.Ecart(poseDuPrecedent, pose);
                if (ecart <= TOURNE_AU_MOINS_DEG)
                    throw new InvalidOperationException("la pose de « " + nomDuGeste + " » n'a pas changé depuis la photo d'avant : le plus grand os a tourné de " + ecart.ToString("0.0") + "°");
            }
            poseDuPrecedent = pose;
        }

        static Vector3 RegardHorizontal(Camera camera)
        {
            var regard = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up);
            if (regard.sqrMagnitude < 1e-6f) throw new InvalidOperationException("la caméra regarde à la verticale : le cap du corps n'est pas défini");
            return regard.normalized;
        }

        // Le point est devant la caméra et dans l'image.
        static void VerifierQueCelaSeVoit(Camera camera, string quoi, Vector3 point)
        {
            var e = ScenarioAmbiance.Ecran(camera, point);
            if (e.z > 0 && e.x >= 0 && e.x <= 1 && e.y >= 0 && e.y <= 1) return;
            throw new InvalidOperationException(quoi + " ne se voit pas : il est en (" + e.x.ToString("0.00") + ", " + e.y.ToString("0.00") + ") de l'image, à " + e.z.ToString("0.0") + " m de la caméra");
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
