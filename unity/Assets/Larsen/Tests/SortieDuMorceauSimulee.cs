using System;
using UnityEngine;
using SourceAudioSimulee = Larsen.Tests.HorlogeDuMorceauTests.SourceAudioSimulee;

namespace Larsen.Tests
{
    // Une source du morceau simulée, pour les tests du changement de morceau et des sections : elle joue son clip en boucle
    // depuis son départ sur l'horloge audio simulée ; suspendue (la pause du jeu), elle reste sur son échantillon et reprend
    // de là. Elle avance à la fréquence de son clip, comme une source d'Unity qui rééchantillonne un clip d'une autre
    // fréquence que la sortie. Elle compte ses programmations et ses arrêts : une source qu'on arrête ou qu'on reprogramme
    // se voit.
    public sealed class SortieDuMorceauSimulee : ISortieDuMorceau
    {
        readonly SourceAudioSimulee source;
        double depart;
        long longueur;
        int frequence;
        bool programmee;
        bool suspendue;
        double debutDeLaSuspension;

        // Le rang de la source parmi celles du morceau, tel que l'horloge le donne à sa fabrique.
        public readonly int Rang;
        public int Programmations;
        public int Arrets;
        public double DepartProgramme = -1;
        public AudioClip Clip;

        public SortieDuMorceauSimulee(SourceAudioSimulee source, int rang)
        {
            this.source = source;
            Rang = rang;
        }

        public void Programmer(AudioClip clip, double depart)
        {
            Programmations++;
            DepartProgramme = depart;
            Clip = clip;
            this.depart = depart;
            longueur = clip.samples;
            frequence = clip.frequency;
            programmee = true;
            suspendue = false;
        }

        public void Arreter()
        {
            if (programmee) Arrets++;
            programmee = false;
        }

        public bool Joue => programmee && !suspendue;

        public long Position
        {
            get
            {
                double t = suspendue ? debutDeLaSuspension : source.TempsDsp;
                long joues = (long)Math.Round((t - depart) * frequence);
                return joues <= 0 ? 0 : joues % longueur;
            }
        }

        public void Suspendre()
        {
            if (suspendue || !programmee) return;
            suspendue = true;
            debutDeLaSuspension = source.TempsDsp;
        }

        public void Reprendre()
        {
            if (!suspendue) return;
            depart += source.TempsDsp - debutDeLaSuspension;
            suspendue = false;
        }
    }
}
