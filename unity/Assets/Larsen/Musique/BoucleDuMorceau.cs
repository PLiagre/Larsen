using System;
using System.Collections.Generic;
using System.Globalization;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Un morceau déposé que le jeu refuse ; le message dit la raison.
    public sealed class MorceauDeposeRefuse : Exception
    {
        public MorceauDeposeRefuse(string raison) : base(raison) { }
    }

    // Ce que la vérification lit d'une piste déposée, sans en lire le son : un clip du projet ou l'en-tête d'un WAV.
    public readonly struct PisteDeposee
    {
        public string Nom { get; }
        public bool Presente { get; }
        // Le nombre de trames : une trame porte un échantillon par canal.
        public long Trames { get; }
        public int Frequence { get; }
        public int Canaux { get; }

        public PisteDeposee(string nom, bool presente, long trames, int frequence, int canaux)
        {
            Nom = nom;
            Presente = presente;
            Trames = trames;
            Frequence = frequence;
            Canaux = canaux;
        }

        public static PisteDeposee Absente(string nom) => new PisteDeposee(nom, false, 0, 0, 0);

        public static PisteDeposee DuClip(string nom, AudioClip clip) =>
            clip == null ? Absente(nom) : new PisteDeposee(nom, true, clip.samples, clip.frequency, clip.channels);
    }

    // La boucle d'un morceau déposé, vérifiée : où elle commence et combien elle dure dans les pistes, en trames à leur
    // fréquence, et la carte des temps qu'elle joue.
    public sealed class PlanDeLaBoucle
    {
        // Le tempo lu dans la carte, en battements par minute.
        public double Tempo { get; }
        // La carte de la boucle : ses temps se comptent depuis la première trame de la boucle, le temps 0 étant le premier
        // temps de la boucle.
        public CarteDesTemps Carte { get; }
        public int Frequence { get; }
        public int PremierTemps { get; }
        public int Mesures { get; }
        public int TempsParMesure { get; }
        // La première trame de la boucle dans les pistes, et sa longueur en trames.
        public long Debut { get; }
        public long Longueur { get; }
        // La longueur des pistes, en trames.
        public long Trames { get; }

        internal PlanDeLaBoucle(double tempo, CarteDesTemps carte, int frequence, int premierTemps, int mesures, int tempsParMesure, long debut, long longueur, long trames)
        {
            Tempo = tempo;
            Carte = carte;
            Frequence = frequence;
            PremierTemps = premierTemps;
            Mesures = mesures;
            TempsParMesure = tempsParMesure;
            Debut = debut;
            Longueur = longueur;
            Trames = trames;
        }

        public double DureeEnSecondes => (double)Longueur / Frequence;
    }

    // Le morceau déposé que les salles jouent : ses quatre pistes coupées à sa boucle, en clips à la fréquence et aux
    // canaux des pistes, et la carte de la boucle.
    //   - La vérification (`Verifier`) ne lit que les longueurs, les fréquences et la carte ; elle sert au jeu comme à la
    //     commande d'éditeur, qui la nourrit des en-têtes des WAV. Elle refuse, avec sa raison : une piste absente, des
    //     pistes de fréquences ou de longueurs différentes, une carte refusée par le cœur ou qui liste ses temps, une boucle
    //     sans mesure, un premier temps négatif, une boucle qui sort du morceau.
    //   - La boucle commence à la trame où tombe le premier temps de la boucle (arrondie vers le bas : la carte de la
    //     boucle garde un décalage positif, de moins d'une trame), et dure `mesures` × `tempsParMesure` temps de la carte,
    //     arrondis à la trame. Le tempo et le décalage ne viennent que de la carte.
    //   - Le découpage (`Decouper`) lit la boucle de chaque piste et en fait un clip neuf : les clips du projet ne bougent
    //     pas. Celui qui garde la boucle la détruit (`Detruire`).
    public sealed class BoucleDuMorceau
    {
        public string Nom { get; }
        public CarteDesTemps Carte { get; }
        // Les clips, dans l'ordre de `PistesDuMorceau.Noms`.
        public IReadOnlyList<AudioClip> Clips { get; }
        public int Frequence { get; }
        // La longueur de la boucle, en trames à `Frequence`.
        public long Longueur { get; }

        // Une boucle faite de `clips` déjà coupés, qui jouent `carte` depuis leur première trame. Les clips sont un par
        // piste, de même longueur et de même fréquence.
        public BoucleDuMorceau(string nom, CarteDesTemps carte, IReadOnlyList<AudioClip> clips)
        {
            if (carte == null) throw new ArgumentNullException(nameof(carte));
            if (clips == null) throw new ArgumentNullException(nameof(clips));
            if (clips.Count != PistesDuMorceau.Noms.Count)
                throw new ArgumentException("une boucle a " + PistesDuMorceau.Noms.Count + " clips, un par piste : " + clips.Count + " donnés", nameof(clips));
            for (int i = 0; i < clips.Count; i++)
            {
                if (clips[i] == null) throw new ArgumentException("le clip de « " + PistesDuMorceau.Noms[i] + " » manque", nameof(clips));
                if (clips[i].samples != clips[0].samples || clips[i].frequency != clips[0].frequency)
                    throw new ArgumentException("le clip de « " + PistesDuMorceau.Noms[i] + " » n'a pas la longueur ou la fréquence du premier", nameof(clips));
            }
            Nom = nom;
            Carte = carte;
            Clips = Array.AsReadOnly(new List<AudioClip>(clips).ToArray());
            Frequence = clips[0].frequency;
            Longueur = clips[0].samples;
        }

        // Vérifie un morceau déposé d'après ses pistes et le texte de sa carte, et rend sa boucle ; refusé, avec sa raison.
        public static PlanDeLaBoucle Verifier(IReadOnlyList<PisteDeposee> pistes, string texteDeLaCarte, int premierTemps, int mesures, int tempsParMesure)
        {
            if (pistes == null) throw new ArgumentNullException(nameof(pistes));
            var noms = PistesDuMorceau.Noms;
            for (int i = 0; i < noms.Count; i++)
                if (i >= pistes.Count || !pistes[i].Presente) throw new MorceauDeposeRefuse("la piste « " + noms[i] + " » est absente");
            var premiere = pistes[0];
            if (premiere.Frequence <= 0) throw new MorceauDeposeRefuse("la piste « " + noms[0] + " » n'a pas de fréquence");
            for (int i = 1; i < noms.Count; i++)
                if (pistes[i].Frequence != premiere.Frequence)
                    throw new MorceauDeposeRefuse("la piste « " + noms[i] + " » est à " + pistes[i].Frequence + " Hz, « " + noms[0] + " » à " + premiere.Frequence + " Hz : les pistes ont toutes la même fréquence");
            if (premiere.Trames <= 0) throw new MorceauDeposeRefuse("la piste « " + noms[0] + " » est vide");
            for (int i = 1; i < noms.Count; i++)
                if (pistes[i].Trames != premiere.Trames)
                    throw new MorceauDeposeRefuse("la piste « " + noms[i] + " » fait " + pistes[i].Trames + " trames, « " + noms[0] + " » " + premiere.Trames + " : les pistes ont toutes la même longueur");

            if (texteDeLaCarte == null) throw new MorceauDeposeRefuse("la carte des temps manque");
            CarteDesTemps carte;
            try
            {
                carte = CarteDesTemps.Lire(texteDeLaCarte);
            }
            catch (CarteRefusee e)
            {
                throw new MorceauDeposeRefuse("la carte est refusée : " + e.Message);
            }
            if (!carte.EstConstante) throw new MorceauDeposeRefuse("la carte liste ses temps : un morceau déposé est à tempo constant");

            if (tempsParMesure <= 0) throw new MorceauDeposeRefuse("les réglages des couches ne donnent aucun temps par mesure");
            if (mesures <= 0) throw new MorceauDeposeRefuse("la boucle doit faire au moins une mesure : " + mesures + " demandée(s)");
            if (premierTemps < 0) throw new MorceauDeposeRefuse("le premier temps de la boucle ne peut pas être négatif : " + premierTemps);

            int frequence = premiere.Frequence;
            long temps = (long)mesures * tempsParMesure;
            double debutS = carte.InstantDuTemps(premierTemps);
            double finS = carte.InstantDuTemps(premierTemps + temps);
            long debut = (long)Math.Floor(debutS * frequence);
            long longueur = (long)Math.Round((finS - debutS) * frequence);
            if (debut + longueur > premiere.Trames)
                throw new MorceauDeposeRefuse("la boucle de " + mesures + " mesures depuis le temps " + premierTemps + " finit à " + Secondes(finS)
                    + " s, après la fin du morceau (" + Secondes((double)premiere.Trames / frequence) + " s)");
            var carteDeLaBoucle = CarteDesTemps.ATempoConstant(carte.Tempo, Math.Max(0, debutS - (double)debut / frequence));
            return new PlanDeLaBoucle(carte.Tempo, carteDeLaBoucle, frequence, premierTemps, mesures, tempsParMesure, debut, longueur, premiere.Trames);
        }

        static string Secondes(double s) => s.ToString("F3", CultureInfo.InvariantCulture);

        // Vérifie le morceau déposé et coupe sa boucle dans chacune de ses pistes ; refusé, avec sa raison, sans qu'aucun
        // clip ne reste.
        public static BoucleDuMorceau Decouper(MorceauDepose morceau, int tempsParMesure)
        {
            if (morceau == null) throw new ArgumentNullException(nameof(morceau));
            var sources = morceau.Pistes();
            var noms = PistesDuMorceau.Noms;
            var pistes = new PisteDeposee[noms.Count];
            for (int i = 0; i < noms.Count; i++) pistes[i] = PisteDeposee.DuClip(noms[i], i < sources.Length ? sources[i] : null);
            var plan = Verifier(pistes, morceau.carte != null ? morceau.carte.text : null, morceau.premierTemps, morceau.mesures, tempsParMesure);

            var clips = new List<AudioClip>();
            try
            {
                for (int i = 0; i < noms.Count; i++)
                {
                    var source = sources[i];
                    if (source.loadState != AudioDataLoadState.Loaded) source.LoadAudioData();
                    var donnees = new float[plan.Longueur * source.channels];
                    if (!source.GetData(donnees, (int)plan.Debut))
                        throw new MorceauDeposeRefuse("la piste « " + noms[i] + " » ne se lit pas : elle doit être décompressée au chargement");
                    var clip = AudioClip.Create(morceau.Nom + " " + noms[i], (int)plan.Longueur, source.channels, plan.Frequence, false);
                    clips.Add(clip);
                    clip.SetData(donnees, 0);
                }
                return new BoucleDuMorceau(morceau.Nom, plan.Carte, clips);
            }
            catch
            {
                Detruire(clips);
                throw;
            }
        }

        // Détruit les clips de la boucle.
        public void Detruire() => Detruire(Clips);

        static void Detruire(IEnumerable<AudioClip> clips)
        {
            foreach (var clip in clips)
            {
                if (clip == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(clip);
                else UnityEngine.Object.DestroyImmediate(clip);
            }
        }
    }
}
