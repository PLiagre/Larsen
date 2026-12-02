using System;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Les chiffres d'un morceau de synthèse en sections, celui du boss : le tempo, la grille (les temps d'une mesure, les
    // mesures d'une section), le timbre des tambours et des quatre instruments, partagé par toutes les sections, et les
    // sections, chacune avec ses motifs de tambours et ses fondamentales. Aucun n'a de valeur dans le code : ils vivent
    // dans l'asset du morceau (`MorceauDuBoss.asset`). Les durées sont en secondes, les fréquences en hertz, les rapports
    // en multiples de la fondamentale, les volumes en part de la pleine échelle. Un motif est une mesure écrite en
    // croches : « x » une frappe, « . » un silence.
    [CreateAssetMenu(menuName = "Larsen/Morceau en sections", fileName = "MorceauEnSections")]
    public sealed class ReglagesDuMorceauEnSections : ScriptableObject
    {
        [Serializable]
        public sealed class Section
        {
            [Tooltip("le nom de la section, que le jeu montre et que les sources portent")]
            public string nom;
            [Tooltip("une mesure en croches : « x » une frappe, « . » un silence ; reprise à chaque mesure")]
            public string grosseCaisse;
            [Tooltip("une mesure en croches : « x » une frappe, « . » un silence ; reprise à chaque mesure")]
            public string caisseClaire;
            [Tooltip("une mesure en croches : « x » une frappe, « . » un silence ; reprise à chaque mesure")]
            public string charleston;
            [Tooltip("Hz : une fondamentale par mesure, reprises en boucle ; leur nombre divise celui des mesures de la section")]
            public float[] fondamentales;
        }

        [Header("Le tempo et la grille")]
        [Tooltip("battements par minute ; un temps doit faire un nombre pair d'échantillons à chaque fréquence de sortie")]
        public float tempo;
        [Tooltip("temps : une section change au premier échantillon d'une mesure")]
        public int tempsParMesure;
        [Tooltip("mesures : la boucle de chaque section")]
        public int mesuresParSection;
        [Tooltip("la graine du bruit de la caisse claire et du charleston, positive")]
        public int graineDuBruit;

        [Header("Les tambours")]
        [Tooltip("s : au plus l'écart le plus court entre deux frappes de la grosse caisse")]
        public float dureeDeLaGrosseCaisse;
        [Tooltip("Hz : la grosse caisse part de là…")]
        public float frequenceDeDepartDeLaGrosseCaisse;
        [Tooltip("Hz : … et descend jusque-là")]
        public float frequenceDArriveeDeLaGrosseCaisse;
        public float volumeDeLaGrosseCaisse;
        [Tooltip("s : au plus l'écart le plus court entre deux frappes de la caisse claire")]
        public float dureeDeLaCaisseClaire;
        public float volumeDeLaCaisseClaire;
        [Tooltip("s : au plus l'écart le plus court entre deux frappes du charleston")]
        public float dureeDuCharleston;
        public float volumeDuCharleston;

        [Header("Les instruments")]
        [Tooltip("le chant grave, sur le premier temps de chaque mesure : multiple de la fondamentale")]
        public float rapportDuChant;
        [Tooltip("s : au plus une mesure")]
        public float dureeDuChant;
        public float volumeDuChant;
        [Tooltip("la basse, sur chaque croche : multiple de la fondamentale")]
        public float rapportDeLaBasse;
        [Tooltip("s : au plus une croche")]
        public float dureeDeLaBasse;
        public float volumeDeLaBasse;
        [Tooltip("les guitares, un accord sur chaque temps : multiple de la fondamentale")]
        public float rapportDesGuitares;
        [Tooltip("les notes de l'accord, en multiples de celle des guitares")]
        public float[] rapportsDeLAccord;
        [Tooltip("s : au plus un temps")]
        public float dureeDesGuitares;
        [Tooltip("le gain de l'accord avant l'écrêtage, au moins 1")]
        public float saturationDesGuitares;
        public float volumeDesGuitares;
        [Tooltip("les chœurs, une nappe par mesure : multiples de la fondamentale")]
        public float[] rapportsDesChoeurs;
        [Tooltip("s : au plus une mesure")]
        public float dureeDesChoeurs;
        public float volumeDesChoeurs;

        [Header("Les sections")]
        [Tooltip("dans l'ordre où le jeu les nomme par leur rang ; deux sections n'ont jamais les mêmes tambours")]
        public Section[] sections;

        // La recette que le cœur fabrique en morceau.
        public RecetteDuMorceauEnSections Recette() => new RecetteDuMorceauEnSections
        {
            Tempo = tempo,
            TempsParMesure = tempsParMesure,
            MesuresParSection = mesuresParSection,
            Graine = (uint)Mathf.Max(0, graineDuBruit),
            DureeDeLaGrosseCaisse = dureeDeLaGrosseCaisse,
            FrequenceDeDepartDeLaGrosseCaisse = frequenceDeDepartDeLaGrosseCaisse,
            FrequenceDArriveeDeLaGrosseCaisse = frequenceDArriveeDeLaGrosseCaisse,
            VolumeDeLaGrosseCaisse = volumeDeLaGrosseCaisse,
            DureeDeLaCaisseClaire = dureeDeLaCaisseClaire,
            VolumeDeLaCaisseClaire = volumeDeLaCaisseClaire,
            DureeDuCharleston = dureeDuCharleston,
            VolumeDuCharleston = volumeDuCharleston,
            RapportDuChant = rapportDuChant,
            DureeDuChant = dureeDuChant,
            VolumeDuChant = volumeDuChant,
            RapportDeLaBasse = rapportDeLaBasse,
            DureeDeLaBasse = dureeDeLaBasse,
            VolumeDeLaBasse = volumeDeLaBasse,
            RapportDesGuitares = rapportDesGuitares,
            RapportsDeLAccord = EnDoubles(rapportsDeLAccord),
            DureeDesGuitares = dureeDesGuitares,
            SaturationDesGuitares = saturationDesGuitares,
            VolumeDesGuitares = volumeDesGuitares,
            RapportsDesChoeurs = EnDoubles(rapportsDesChoeurs),
            DureeDesChoeurs = dureeDesChoeurs,
            VolumeDesChoeurs = volumeDesChoeurs,
            Sections = sections == null ? null : Array.ConvertAll(sections, s => s == null ? null : new RecetteDUneSection
            {
                Nom = s.nom,
                GrosseCaisse = s.grosseCaisse,
                CaisseClaire = s.caisseClaire,
                Charleston = s.charleston,
                Fondamentales = EnDoubles(s.fondamentales),
            }),
        };

        static double[] EnDoubles(float[] valeurs) => valeurs == null ? null : Array.ConvertAll(valeurs, v => (double)v);
    }
}
