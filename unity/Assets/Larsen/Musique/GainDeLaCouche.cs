using System;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Le gain d'une couche du morceau, appliqué par le fil audio à la source de son objet (`OnAudioFilterRead`) : chaque
    // tampon est multiplié, trame par trame, par le gain que le plan des couches donne à cette couche.
    //   - Le premier échantillon d'un tampon se lit sur l'horloge audio du tampon (`AudioSettings.dspTime`, lu dans le fil
    //     audio) : arrondi((dsp − départ) × fréquence), comme l'horloge du morceau compte les échantillons joués. La
    //     source ne s'arrête jamais pour fermer sa couche : le gain seul la ferme.
    //   - Le plan, la couche et le départ forment un branchement, remplacé d'un seul coup quand le morceau part ou que
    //     son horloge se recale : le fil audio lit l'un ou l'autre, jamais un mélange des deux.
    //   - Débranché, le filtre laisse passer le son tel quel.
    public sealed class GainDeLaCouche : MonoBehaviour
    {
        sealed class Branchement
        {
            public readonly CouchesDuMorceau Plan;
            public readonly int Couche;
            public readonly double Depart;
            public readonly int Frequence;

            public Branchement(CouchesDuMorceau plan, int couche, double depart)
            {
                Plan = plan;
                Couche = couche;
                Depart = depart;
                Frequence = plan.Horloge.Frequence;
            }
        }

        volatile Branchement branchement;

        public bool Branche => branchement != null;
        public int Couche => branchement != null ? branchement.Couche : -1;
        public CouchesDuMorceau Plan => branchement?.Plan;
        public double Depart => branchement != null ? branchement.Depart : -1;

        // Branche le filtre sur la couche `couche` du plan, pour un morceau parti à l'instant `depart` de l'horloge audio.
        public void Brancher(CouchesDuMorceau plan, int couche, double depart)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (couche < 0 || couche >= plan.NombreDeCouches)
                throw new ArgumentOutOfRangeException(nameof(couche), couche, "le plan a " + plan.NombreDeCouches + " couches");
            branchement = new Branchement(plan, couche, depart);
        }

        public void Debrancher() => branchement = null;

        // L'échantillon du morceau que joue la source à l'instant `tempsDsp` de l'horloge audio ; négatif avant le départ.
        // -1 débranché.
        public long Echantillon(double tempsDsp)
        {
            var b = branchement;
            return b == null ? -1 : Echantillon(b, tempsDsp);
        }

        // Applique le gain de la couche à un tampon de `canaux` canaux entrelacés, dont la première trame joue à l'instant
        // `tempsDsp` de l'horloge audio.
        public void Filtrer(float[] donnees, int canaux, double tempsDsp)
        {
            var b = branchement;
            if (b == null) return;
            b.Plan.Appliquer(donnees, canaux, Echantillon(b, tempsDsp), b.Couche);
        }

        static long Echantillon(Branchement b, double tempsDsp) => (long)Math.Round((tempsDsp - b.Depart) * b.Frequence);

        void OnAudioFilterRead(float[] donnees, int canaux) => Filtrer(donnees, canaux, AudioSettings.dspTime);
    }
}
