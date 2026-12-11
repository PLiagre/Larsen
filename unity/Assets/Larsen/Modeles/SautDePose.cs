using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Larsen
{
    // Le saut de pose d'une boucle, sur une suite de poses lues à cadence fixe de son début jusqu'avant sa fin. Une pose
    // est la rotation locale de chaque os humain du modèle ; l'écart entre deux poses est le plus grand angle, en degrés,
    // dont un os a tourné de l'une à l'autre.
    //   - La référence est le plus grand écart entre deux poses voisines : elle vient de l'animation elle-même.
    //   - Le saut est l'écart entre la dernière pose et la première : ce que la boucle fait en repartant.
    // La suite est refusée si elle a moins de deux poses ou des poses sans os, si sa référence est nulle (une animation
    // immobile ne prouve rien), ou si son saut dépasse la marge fois sa référence. Une animation qui ne boucle pas n'a que
    // son mouvement à prouver : `MesurerLeMouvement` ne juge pas le saut. Un passage d'un geste à un autre se juge sur la
    // référence des deux animations (`MesurerLePassage`).
    public static class SautDePose
    {
        public sealed class Mesure
        {
            public float reference;
            public float saut;
            public List<string> fautes = new List<string>();
        }

        // La rotation locale de chaque os humain que l'animateur relie, dans l'ordre de `HumanBodyBones`.
        public static Quaternion[] LirePose(Animator animateur)
        {
            var pose = new List<Quaternion>();
            if (animateur == null || !animateur.isHuman) return pose.ToArray();
            for (var os = HumanBodyBones.Hips; os < HumanBodyBones.LastBone; os++)
            {
                var transform = animateur.GetBoneTransform(os);
                if (transform != null) pose.Add(transform.localRotation);
            }
            return pose.ToArray();
        }

        // Le plus grand angle, en degrés, dont un os a tourné de `a` à `b`.
        public static float Ecart(Quaternion[] a, Quaternion[] b)
        {
            float plus = 0;
            int n = Mathf.Min(a.Length, b.Length);
            for (int i = 0; i < n; i++) plus = Mathf.Max(plus, Quaternion.Angle(a[i], b[i]));
            return plus;
        }

        // Le mouvement seul d'une animation qui ne boucle pas : la même suite et la même référence, sans saut à juger. Elle
        // est refusée si elle a moins de deux poses ou des poses sans os, ou si sa référence est nulle.
        public static Mesure MesurerLeMouvement(IReadOnlyList<Quaternion[]> poses)
        {
            var mesure = new Mesure();
            if (!Lisible(poses, mesure)) return mesure;
            mesure.reference = Reference(poses);
            if (mesure.reference <= 0)
                mesure.fautes.Add("l'animation est immobile : aucun os ne tourne d'une pose à la suivante");
            return mesure;
        }

        public static Mesure Mesurer(IReadOnlyList<Quaternion[]> poses, float marge)
        {
            var mesure = new Mesure();
            if (!Lisible(poses, mesure)) return mesure;
            mesure.reference = Reference(poses);
            mesure.saut = Ecart(poses[poses.Count - 1], poses[0]);
            if (mesure.reference <= 0)
                mesure.fautes.Add("l'animation est immobile : aucun os ne tourne d'une pose à la suivante, le saut ne prouve rien");
            else if (mesure.saut > marge * mesure.reference)
                mesure.fautes.Add("le saut de la dernière pose à la première est de " + Degres(mesure.saut) + ", plus de " + Degres(marge * mesure.reference)
                    + " (" + marge.ToString(CultureInfo.InvariantCulture) + " fois la référence, " + Degres(mesure.reference) + ")");
            return mesure;
        }

        // Un passage d'un geste à un autre : la suite des poses lues image par image pendant le passage, et la référence des
        // deux animations (le plus grand écart entre deux de leurs images voisines). Le saut est le plus grand écart entre
        // deux poses voisines du passage. Il est refusé si la suite a moins de deux poses ou des poses sans os, si la
        // référence est nulle, ou si son saut dépasse la marge fois la référence.
        public static Mesure MesurerLePassage(IReadOnlyList<Quaternion[]> poses, float reference, float marge)
        {
            var mesure = new Mesure();
            if (!Lisible(poses, mesure)) return mesure;
            mesure.reference = reference;
            mesure.saut = Reference(poses);
            if (!(reference > 0))
                mesure.fautes.Add("la référence des deux animations est nulle : le passage ne se juge pas");
            else if (mesure.saut > marge * reference)
                mesure.fautes.Add("un os tourne de " + Degres(mesure.saut) + " en une image, plus de " + Degres(marge * reference)
                    + " (" + marge.ToString(CultureInfo.InvariantCulture) + " fois la référence, " + Degres(reference) + ")");
            return mesure;
        }

        // Le plus grand écart entre deux poses voisines de la suite ; 0 pour moins de deux poses.
        public static float PlusGrandEcartVoisin(IReadOnlyList<Quaternion[]> poses) => poses == null ? 0 : Reference(poses);

        // Vrai si la suite a au moins deux poses, toutes du même nombre d'os, non nul ; sinon la faute est dans `mesure`.
        static bool Lisible(IReadOnlyList<Quaternion[]> poses, Mesure mesure)
        {
            if (poses == null || poses.Count < 2)
            {
                mesure.fautes.Add("la suite a moins de deux poses : le saut ne se mesure pas");
                return false;
            }
            int os = poses[0].Length;
            for (int i = 0; i < poses.Count; i++)
                if (poses[i].Length == 0 || poses[i].Length != os)
                {
                    mesure.fautes.Add("la pose " + i + " a " + poses[i].Length + " os, la première " + os + " : le saut ne se mesure pas");
                    return false;
                }
            return true;
        }

        // Le plus grand écart entre deux poses voisines.
        static float Reference(IReadOnlyList<Quaternion[]> poses)
        {
            float reference = 0;
            for (int i = 1; i < poses.Count; i++) reference = Mathf.Max(reference, Ecart(poses[i - 1], poses[i]));
            return reference;
        }

        static string Degres(float angle) => angle.ToString("0.##", CultureInfo.InvariantCulture) + "°";
    }
}
