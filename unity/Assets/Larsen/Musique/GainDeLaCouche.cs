using System;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Le gain d'une source du morceau, appliqué par le fil audio à la source de son objet (`OnAudioFilterRead`) : chaque
    // tampon est multiplié, trame par trame, par le gain que le plan des couches donne à sa couche, et, dans un morceau en
    // sections, par celui que le plan des sections donne à sa section. La source s'entend quand sa couche est ouverte et
    // que sa section est celle du plan.
    //   - Le premier échantillon d'un tampon se lit sur l'horloge audio du tampon (`AudioSettings.dspTime`, lu dans le fil
    //     audio) : arrondi((dsp − départ) × fréquence), comme l'horloge du morceau compte les échantillons joués. La
    //     source ne s'arrête jamais pour fermer sa couche ni pour taire sa section : le gain seul les ferme.
    //   - Les plans, la couche, la section et le départ forment un branchement, remplacé d'un seul coup quand le morceau
    //     part ou que son horloge se recale : le fil audio lit l'un ou l'autre, jamais un mélange des deux.
    //   - Débranché, le filtre laisse passer le son tel quel.
    public sealed class GainDeLaCouche : MonoBehaviour
    {
        sealed class Branchement
        {
            public readonly CouchesDuMorceau Plan;
            public readonly int Couche;
            public readonly SectionsDuMorceau Sections;
            public readonly int Section;
            public readonly double Depart;
            public readonly int Frequence;

            public Branchement(CouchesDuMorceau plan, int couche, SectionsDuMorceau sections, int section, double depart)
            {
                Plan = plan;
                Couche = couche;
                Sections = sections;
                Section = section;
                Depart = depart;
                Frequence = plan.Horloge.Frequence;
            }
        }

        volatile Branchement branchement;

        public bool Branche => branchement != null;
        public int Couche => branchement != null ? branchement.Couche : -1;
        public CouchesDuMorceau Plan => branchement?.Plan;
        // Le plan des sections du morceau en sections ; nul hors d'un morceau en sections.
        public SectionsDuMorceau Sections => branchement?.Sections;
        // La section de la source ; -1 hors d'un morceau en sections, ou débranché.
        public int Section => branchement != null && branchement.Sections != null ? branchement.Section : -1;
        public double Depart => branchement != null ? branchement.Depart : -1;

        // Branche le filtre sur la couche `couche` du plan, pour un morceau parti à l'instant `depart` de l'horloge audio.
        public void Brancher(CouchesDuMorceau plan, int couche, double depart) => Brancher(plan, couche, null, -1, depart);

        // Branche le filtre sur la couche `couche` du plan des couches et, si `sections` est donné, sur la section `section`
        // de ce plan, pour un morceau parti à l'instant `depart` de l'horloge audio.
        public void Brancher(CouchesDuMorceau plan, int couche, SectionsDuMorceau sections, int section, double depart)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (couche < 0 || couche >= plan.NombreDeCouches)
                throw new ArgumentOutOfRangeException(nameof(couche), couche, "le plan a " + plan.NombreDeCouches + " couches");
            if (sections != null && (section < 0 || section >= sections.NombreDeSections))
                throw new ArgumentOutOfRangeException(nameof(section), section, "le morceau a " + sections.NombreDeSections + " sections");
            branchement = new Branchement(plan, couche, sections, section, depart);
        }

        public void Debrancher() => branchement = null;

        // L'échantillon du morceau que joue la source à l'instant `tempsDsp` de l'horloge audio ; négatif avant le départ.
        // -1 débranché.
        public long Echantillon(double tempsDsp)
        {
            var b = branchement;
            return b == null ? -1 : Echantillon(b, tempsDsp);
        }

        // Le gain de la source à l'échantillon `echantillon` du morceau, rampes comprises : celui de sa couche, fois celui de
        // sa section. 1 débranché.
        public float Gain(long echantillon)
        {
            var b = branchement;
            if (b == null) return 1f;
            float gain = b.Plan.Gain(b.Couche, echantillon);
            return b.Sections != null ? gain * b.Sections.Gain(b.Section, echantillon) : gain;
        }

        // Applique le gain de la source à un tampon de `canaux` canaux entrelacés, dont la première trame joue à l'instant
        // `tempsDsp` de l'horloge audio.
        public void Filtrer(float[] donnees, int canaux, double tempsDsp)
        {
            var b = branchement;
            if (b == null) return;
            long premier = Echantillon(b, tempsDsp);
            b.Plan.Appliquer(donnees, canaux, premier, b.Couche);
            if (b.Sections != null) b.Sections.Appliquer(donnees, canaux, premier, b.Section);
        }

        static long Echantillon(Branchement b, double tempsDsp) => (long)Math.Round((tempsDsp - b.Depart) * b.Frequence);

        void OnAudioFilterRead(float[] donnees, int canaux) => Filtrer(donnees, canaux, AudioSettings.dspTime);
    }
}
