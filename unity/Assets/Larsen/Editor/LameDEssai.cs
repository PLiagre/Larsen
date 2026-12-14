using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen
{
    // La lame d'essai : la lame que le corps d'essai (`Modeles/heros-essai/heros-essai.fbx`) tient dans sa main droite,
    // sortie en modèle à part, pour qu'un héros qui ne tient rien la reçoive comme une pièce (`ArmeTenue`) tant que le
    // Studio n'a pas livré `arme:lame-de-brandr`.
    //   - `Extraire` lit les triangles de la matière « Lame » du corps d'essai, à sa pose de liaison, en mètres depuis l'os
    //     de sa main droite : la poignée est à l'origine, et la lame est tournée sur l'axe avant (+Z), sa pointe (le sommet
    //     le plus loin de la main) sur cet axe. Il rend aussi le ton de sa matière et l'angle qui, posé dans la main du
    //     corps d'essai, la remet où elle était.
    //   - `Fabriquer` écrit le maillage (`LameDEssai.asset`), sa matière (`LameDEssai.mat`, « Lame », sur le rendu à
    //     contours, au ton de celle du corps d'essai) et la pièce (`LameDEssai.prefab` : le maillage et sa matière, sans
    //     collision), à la racine de `Modeles/`, hors du dossier d'un personnage. Refaite, elle réécrit les mêmes fichiers,
    //     et les références à la pièce restent bonnes. Par le menu « Larsen/Fabriquer la lame d'essai », ou sans écran :
    //     Unity -batchmode -projectPath unity -executeMethod Larsen.LameDEssai.Commande -logFile <journal>
    public static class LameDEssai
    {
        public const string CORPS = ImportDesModeles.DOSSIER + "/heros-essai/heros-essai.fbx";
        public const string CHEMIN = ControleDesModeles.CHEMIN_DE_LA_LAME_D_ESSAI;
        public const string CHEMIN_DU_MAILLAGE = ImportDesModeles.DOSSIER + "/LameDEssai.asset";
        public const string CHEMIN_DE_LA_MATIERE = ImportDesModeles.DOSSIER + "/LameDEssai.mat";
        public const string MATIERE = "Lame";
        public const string NOM = "LameDEssai";
        static readonly int TON = Shader.PropertyToID("_BaseColor");

        // La lame lue : son maillage, le ton de sa matière, et l'angle (degrés, dans le repère de l'os de la main droite)
        // qui la remet dans la main du corps d'essai.
        public sealed class Lame
        {
            public Mesh maillage;
            public Color ton;
            public Vector3 angleDansLaMain;
        }

        // La lame du corps d'essai, lue à sa pose de liaison ; une exception si le corps, sa main droite ou sa lame manquent.
        public static Lame Extraire()
        {
            var modele = AssetDatabase.LoadAssetAtPath<GameObject>(CORPS);
            if (modele == null) throw new InvalidOperationException("le corps d'essai ne se charge pas : " + CORPS);
            var corps = Object.Instantiate(modele);
            try
            {
                corps.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                corps.transform.localScale = Vector3.one;
                var main = ArmeTenue.MainDroite(corps);
                if (main == null) throw new InvalidOperationException("le corps d'essai n'a pas de main droite");

                var sommets = new List<Vector3>();
                var normales = new List<Vector3>();
                var triangles = new List<int>();
                var ton = Color.white;
                bool trouvee = false;
                foreach (var rendu in corps.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var maillage = rendu.sharedMesh;
                    int os = Array.IndexOf(rendu.bones, main);
                    if (maillage == null || os < 0 || os >= maillage.bindposes.Length) continue;
                    var liaison = maillage.bindposes[os];
                    var vs = maillage.vertices;
                    var ns = maillage.normals;
                    var matieres = rendu.sharedMaterials;
                    for (int sous = 0; sous < maillage.subMeshCount && sous < matieres.Length; sous++)
                    {
                        var matiere = matieres[sous];
                        if (matiere == null || !matiere.name.StartsWith(MATIERE, StringComparison.Ordinal)) continue;
                        trouvee = true;
                        ton = matiere.GetColor(TON);
                        var places = new Dictionary<int, int>();
                        foreach (int i in maillage.GetTriangles(sous))
                        {
                            if (!places.TryGetValue(i, out int place))
                            {
                                place = sommets.Count;
                                places.Add(i, place);
                                sommets.Add(main.TransformPoint(liaison.MultiplyPoint3x4(vs[i])) - main.position);
                                normales.Add(i < ns.Length ? main.TransformDirection(liaison.MultiplyVector(ns[i])).normalized : Vector3.up);
                            }
                            triangles.Add(place);
                        }
                    }
                }
                if (!trouvee || triangles.Count == 0) throw new InvalidOperationException("le corps d'essai n'a pas de matière « " + MATIERE + " » sur sa main droite : aucune lame à sortir");

                // La pointe, le sommet le plus loin de la main, passe sur l'axe avant.
                var pointe = Vector3.zero;
                foreach (var p in sommets)
                    if (p.sqrMagnitude > pointe.sqrMagnitude) pointe = p;
                var versLAvant = Quaternion.FromToRotation(pointe.normalized, Vector3.forward);
                for (int i = 0; i < sommets.Count; i++)
                {
                    sommets[i] = versLAvant * sommets[i];
                    normales[i] = versLAvant * normales[i];
                }
                var lame = new Mesh { name = NOM };
                lame.SetVertices(sommets);
                lame.SetNormals(normales);
                lame.SetTriangles(triangles, 0);
                lame.RecalculateBounds();
                // Posée dans la main : rotation = main × angle ; la remettre où elle était, c'est défaire `versLAvant`.
                var angle = Quaternion.Inverse(main.rotation) * Quaternion.Inverse(versLAvant);
                return new Lame { maillage = lame, ton = ton, angleDansLaMain = angle.eulerAngles };
            }
            finally
            {
                Object.DestroyImmediate(corps);
            }
        }

        // Écrit le maillage, la matière et la pièce ; un fichier déjà là est réécrit en place.
        public static void Fabriquer()
        {
            var lame = Extraire();
            var maillage = AssetDatabase.LoadAssetAtPath<Mesh>(CHEMIN_DU_MAILLAGE);
            if (maillage == null) AssetDatabase.CreateAsset(maillage = lame.maillage, CHEMIN_DU_MAILLAGE);
            else
            {
                EditorUtility.CopySerialized(lame.maillage, maillage);
                maillage.name = NOM;
                EditorUtility.SetDirty(maillage);
            }

            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ImportDesModeles.CHEMIN_DU_SHADER);
            if (shader == null) throw new InvalidOperationException("le rendu à contours est introuvable : " + ImportDesModeles.CHEMIN_DU_SHADER);
            var matiere = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DE_LA_MATIERE);
            if (matiere == null) AssetDatabase.CreateAsset(matiere = new Material(shader), CHEMIN_DE_LA_MATIERE);
            matiere.shader = shader;
            matiere.SetColor(TON, lame.ton);
            EditorUtility.SetDirty(matiere);
            AssetDatabase.SaveAssets();

            var piece = new GameObject(NOM);
            try
            {
                piece.AddComponent<MeshFilter>().sharedMesh = maillage;
                piece.AddComponent<MeshRenderer>().sharedMaterial = matiere;
                PrefabUtility.SaveAsPrefabAsset(piece, CHEMIN);
            }
            finally
            {
                Object.DestroyImmediate(piece);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("MODELES : la lame d'essai est écrite (" + CHEMIN + "), " + maillage.vertexCount + " sommets, angle dans la main " + lame.angleDansLaMain);
        }

        [MenuItem("Larsen/Fabriquer la lame d'essai")]
        static void DepuisLeMenu() => Fabriquer();

        // La commande sans écran : fabrique la lame, sort 0, ou 1 avec la faute au journal.
        public static void Commande()
        {
            int code = 0;
            try
            {
                Fabriquer();
            }
            catch (Exception e)
            {
                Debug.LogError("MODELES : la lame d'essai ne s'écrit pas : " + e.Message);
                code = 1;
            }
            EditorApplication.Exit(code);
        }
    }
}
