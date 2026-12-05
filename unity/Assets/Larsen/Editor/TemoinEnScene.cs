using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Le corps témoin du chemin des modèles posé dans la scène ouverte, pour l'éditeur seul (la mesure de la cadence, les
    // scénarios de capture) : le témoin n'entre jamais dans une scène du build. Chaque témoin posé garde son lecteur, sa
    // marche en boucle, et `Poser` le mène à l'instant qu'on lui donne. Un témoin se retrouve par son nom.
    public static class TemoinEnScene
    {
        public const string CORPS = ImportDesModeles.DOSSIER + "/temoin/temoin.fbx";
        public const string MARCHE = ImportDesModeles.DOSSIER + "/temoin/temoin@marche.fbx";
        public const string PREFIXE = "Témoin du chemin des modèles";

        public sealed class Temoin
        {
            public GameObject corps;
            public LecteurDuModele lecteur;
            // Les secondes ajoutées à l'instant donné : deux témoins ne marchent pas du même pas.
            public double decalage;

            public void Poser(double instant) => lecteur.Poser(instant + decalage);
            public Renderer[] Rendus => corps.GetComponentsInChildren<Renderer>(true);
            public Bounds Enveloppe
            {
                get
                {
                    var rendus = Rendus;
                    var enveloppe = rendus[0].bounds;
                    foreach (var rendu in rendus.Skip(1)) enveloppe.Encapsulate(rendu.bounds);
                    return enveloppe;
                }
            }
        }

        static readonly List<Temoin> poses = new List<Temoin>();

        // Les témoins posés et encore dans la scène.
        public static IReadOnlyList<Temoin> Poses
        {
            get
            {
                poses.RemoveAll(t => t.corps == null);
                return poses;
            }
        }

        // Pose un témoin nommé `PREFIXE` suivi de `suffixe`, debout à `position`, tourné de `cap` degrés autour de la
        // verticale (0 : il regarde vers +Z), posé à l'instant 0 de sa marche décalée de `decalage` secondes.
        public static Temoin Poser(string suffixe, Vector3 position, float cap, double decalage = 0)
        {
            var modele = AssetDatabase.LoadAssetAtPath<GameObject>(CORPS);
            if (modele == null) throw new InvalidOperationException("le corps du témoin n'est pas à " + CORPS);
            var marche = AssetDatabase.LoadAllAssetsAtPath(MARCHE).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            if (marche == null) throw new InvalidOperationException("la marche du témoin n'est pas à " + MARCHE);
            var corps = Object.Instantiate(modele, position, Quaternion.Euler(0, cap, 0));
            corps.name = PREFIXE + suffixe;
            var animateur = corps.GetComponent<Animator>();
            if (animateur == null) throw new InvalidOperationException("le corps du témoin n'a pas d'Animator");
            var temoin = new Temoin { corps = corps, lecteur = new LecteurDuModele(animateur, marche, true), decalage = decalage };
            temoin.Poser(0);
            poses.Add(temoin);
            return temoin;
        }

        // Le témoin posé sous le nom `PREFIXE` suivi de `suffixe` ; une exception s'il n'est plus là.
        public static Temoin Trouver(string suffixe)
        {
            var temoin = Poses.FirstOrDefault(t => t.corps.name == PREFIXE + suffixe);
            if (temoin == null) throw new InvalidOperationException("le témoin « " + PREFIXE + suffixe + " » n'est pas dans la scène");
            if (temoin.lecteur == null) throw new InvalidOperationException("le témoin « " + PREFIXE + suffixe + " » n'a pas de lecteur");
            return temoin;
        }

        // Retire tous les témoins posés, et détruit leurs lecteurs.
        public static void Retirer()
        {
            foreach (var temoin in poses)
            {
                temoin.lecteur?.Dispose();
                if (temoin.corps == null) continue;
                if (Application.isPlaying) Object.Destroy(temoin.corps);
                else Object.DestroyImmediate(temoin.corps);
            }
            poses.Clear();
        }
    }
}
