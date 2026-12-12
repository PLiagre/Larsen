using System;
using System.Globalization;
using System.IO;
using System.Text;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Un morceau fabriqué par le calcul, au format d'un dossier découpé par `outils/decouper.py` : quatre pistes
    // (`percussions.wav`, `basse.wav`, `reste.wav`, `voix.wav`, dans l'ordre de `PistesDuMorceau.Noms`) de même longueur et
    // de même fréquence, et une carte des temps (`carte.txt`, deux clés : `tempo` et `decalage`). Il sert d'essai à tout ce
    // qui lit un morceau déposé, sans qu'aucun morceau du propriétaire n'entre en jeu.
    // Sa durée est celle d'une boucle de `MESURES` mesures, entre un temps de silence avant et un après : la carte place le
    // premier temps (`Decalage`) à la première trame de la boucle. Hors de la boucle, les quatre pistes sont nulles. Dans la
    // boucle, chaque son part sur une trame entière et tient dans son temps, sans rien laisser au temps suivant : la boucle
    // tourne sans couture. Le clic des percussions part à pleine force sur la première trame de son temps, la trame d'avant
    // étant nulle ; la basse, l'accord et la nappe montent depuis zéro et retombent à zéro. Les pistes sont stéréo, le canal
    // droit atténué et déphasé : une piste lue sur un seul canal n'est pas celle lue sur l'autre.
    // Le tempo et les longueurs ne sont pas des réglages du jeu : ils définissent l'essai, d'où les constantes publiques.
    // Les chiffres de la synthèse (hauteurs, durées, amplitudes) restent privés.
    public static class MorceauDEssai
    {
        public const double TEMPO = 100.0;
        public const int FREQUENCE = 44100;
        public const int CANAUX = 2;
        public const int TEMPS_PAR_MESURE = 4;
        public const int MESURES = 16;
        // Les temps de silence avant la boucle, et autant après.
        public const int TEMPS_DE_SILENCE = 1;
        public const string NOM_DE_LA_CARTE = "carte.txt";
        public const string EXTENSION = ".wav";

        const string FORMAT_DES_NOMBRES = "0.#########";
        // Les amplitudes restent sous 0,5 : trois sons ne s'additionnent jamais en une crête qui sature.
        const double AMPLITUDE_DU_CLIC = 0.45;
        const double AMPLITUDE_DE_LA_BASSE = 0.35;
        const double AMPLITUDE_DU_RESTE = 0.12;
        const double AMPLITUDE_DE_LA_VOIX = 0.3;
        // Le canal droit : atténué, et déphasé d'autant de radians.
        const double GAIN_DU_CANAL_DROIT = 0.8;
        const double PHASE_DU_CANAL_DROIT = 0.6;
        // Le clic : une sinusoïde amortie, plus aiguë sur le premier temps de la mesure, coupée au bout de sa durée.
        const double CLIC_DUREE_S = 0.02;
        const double CLIC_AMORTISSEMENT_S = 0.004;
        const double CLIC_HZ_SUR_LE_PREMIER_TEMPS = 1600.0;
        const double CLIC_HZ = 1000.0;
        // La basse : une note par temps de la mesure, avec son octave à demi force.
        static readonly double[] BASSE_HZ = { 55.0, 55.0, 82.41, 73.42 };
        const double BASSE_PART_DE_L_OCTAVE = 0.5;
        // Le reste : un accord tenu à chaque temps.
        static readonly double[] ACCORD_HZ = { 220.0, 277.18, 329.63 };
        // La voix : une nappe à la quinte de l'accord, enflée et retombée sur la durée du temps.
        static readonly double[] NAPPE_HZ = { 392.0, 784.0 };
        const double NAPPE_PART_DE_L_OCTAVE = 0.4;
        // Un son tenu monte et retombe en cette durée : il est nul sur sa première et sur sa dernière trame.
        const double TENUE_MONTEE_S = 0.01;
        const double TENUE_DESCENTE_S = 0.03;

        static readonly int RANG_DES_PERCUSSIONS = Rang("percussions");
        static readonly int RANG_DE_LA_BASSE = Rang("basse");
        static readonly int RANG_DU_RESTE = Rang("reste");
        static readonly int RANG_DE_LA_VOIX = Rang("voix");

        // Les trames d'un temps : la fréquence fois la durée d'un temps ; refusée si le tempo ne la fait pas entière, car
        // un son qui commence sur une trame entière ne serait plus sur le temps.
        public static long TramesParTemps { get; } = CalculerLesTramesParTemps();
        // L'instant du premier temps, et du début de la boucle, en secondes.
        public static double Decalage { get; } = TEMPS_DE_SILENCE * 60.0 / TEMPO;
        public static long PremiereTrameDeLaBoucle { get; } = TEMPS_DE_SILENCE * TramesParTemps;
        public static long TramesDeLaBoucle { get; } = (long)MESURES * TEMPS_PAR_MESURE * TramesParTemps;
        // La longueur de chaque piste : la boucle entre un temps de silence de chaque côté.
        public static long Trames { get; } = TramesDeLaBoucle + 2 * PremiereTrameDeLaBoucle;

        // Les copies fautives d'un morceau que le chargement doit refuser.
        public enum Faute
        {
            // `voix.wav` manque.
            PisteRetiree,
            // `basse.wav` est plus courte que les autres d'un temps.
            PisteCourte,
            // la carte n'a pas de ligne `tempo`.
            CarteSansTempo,
        }

        static long CalculerLesTramesParTemps()
        {
            double exact = FREQUENCE * 60.0 / TEMPO;
            long arrondi = (long)Math.Round(exact);
            if (Math.Abs(exact - arrondi) > 1e-9)
                throw new InvalidOperationException("un temps de " + TEMPO + " battements par minute dure " + exact + " trames à " + FREQUENCE + " Hz : le morceau d'essai veut un nombre entier");
            return arrondi;
        }

        static int Rang(string nom)
        {
            for (int i = 0; i < PistesDuMorceau.Noms.Count; i++)
                if (PistesDuMorceau.Noms[i] == nom) return i;
            throw new InvalidOperationException("la piste « " + nom + " » n'est pas dans PistesDuMorceau.Noms");
        }

        // Le nom du fichier de la piste de rang `piste`, dans l'ordre de `PistesDuMorceau.Noms`.
        public static string NomDuFichier(int piste) => PistesDuMorceau.Noms[piste] + EXTENSION;

        static string Nombre(double x) => x.ToString(FORMAT_DES_NOMBRES, CultureInfo.InvariantCulture);

        // Le texte de la carte : le tempo (faussable pour un test) et le décalage, sans exposant, en culture invariante.
        public static string TexteDeLaCarte(double tempo = TEMPO) => "tempo " + Nombre(tempo) + "\n" + TexteDuDecalage();

        // La carte sans sa ligne `tempo` : une carte que la lecture refuse.
        public static string TexteDeLaCarteSansTempo() => TexteDuDecalage();

        static string TexteDuDecalage() => "decalage " + Nombre(Decalage) + "\n";

        // L'enveloppe d'un son tenu sur la trame `i` d'un temps de `n` trames : nulle aux deux bouts, à 1 entre les deux.
        static double Tenue(int i, int n)
        {
            double montee = i / (TENUE_MONTEE_S * FREQUENCE);
            double descente = (n - 1 - i) / (TENUE_DESCENTE_S * FREQUENCE);
            return Math.Min(1.0, Math.Min(montee, descente));
        }

        // Un échantillon du canal gauche et du droit, entrelacés dans `temps` à la trame `i`.
        static void Poser(float[] temps, int i, double gauche, double droite)
        {
            temps[i * CANAUX] = (float)gauche;
            temps[i * CANAUX + 1] = (float)(droite * GAIN_DU_CANAL_DROIT);
        }

        // Le son de la piste `piste` pour le temps `numero` de la mesure, entrelacé en stéréo : `TramesParTemps` trames.
        static float[] UnTemps(int piste, int numero)
        {
            int n = (int)TramesParTemps;
            var temps = new float[n * CANAUX];
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)FREQUENCE;
                if (piste == RANG_DES_PERCUSSIONS)
                {
                    if (t >= CLIC_DUREE_S) break;
                    double hz = numero == 0 ? CLIC_HZ_SUR_LE_PREMIER_TEMPS : CLIC_HZ;
                    double amorti = AMPLITUDE_DU_CLIC * Math.Exp(-t / CLIC_AMORTISSEMENT_S);
                    double angle = 2 * Math.PI * hz * t;
                    Poser(temps, i, amorti * Math.Cos(angle), amorti * Math.Cos(angle + PHASE_DU_CANAL_DROIT));
                }
                else if (piste == RANG_DE_LA_BASSE)
                {
                    double hz = BASSE_HZ[numero % BASSE_HZ.Length];
                    double angle = 2 * Math.PI * hz * t;
                    double tenue = AMPLITUDE_DE_LA_BASSE * Tenue(i, n);
                    Poser(temps, i,
                        tenue * (Math.Sin(angle) + BASSE_PART_DE_L_OCTAVE * Math.Sin(2 * angle)) / (1 + BASSE_PART_DE_L_OCTAVE),
                        tenue * (Math.Sin(angle + PHASE_DU_CANAL_DROIT) + BASSE_PART_DE_L_OCTAVE * Math.Sin(2 * angle + PHASE_DU_CANAL_DROIT)) / (1 + BASSE_PART_DE_L_OCTAVE));
                }
                else if (piste == RANG_DU_RESTE)
                {
                    double gauche = 0, droite = 0;
                    foreach (double hz in ACCORD_HZ)
                    {
                        double angle = 2 * Math.PI * hz * t;
                        gauche += Math.Sin(angle);
                        droite += Math.Sin(angle + PHASE_DU_CANAL_DROIT);
                    }
                    double tenue = AMPLITUDE_DU_RESTE * Tenue(i, n);
                    Poser(temps, i, tenue * gauche, tenue * droite);
                }
                else if (piste == RANG_DE_LA_VOIX)
                {
                    // Une cloche de sinus carré : nulle (à un arrondi près) au début et à la fin du temps, sans angle vif.
                    double cloche = Math.Sin(Math.PI * i / (n - 1));
                    cloche *= cloche;
                    double gauche = Math.Sin(2 * Math.PI * NAPPE_HZ[0] * t) + NAPPE_PART_DE_L_OCTAVE * Math.Sin(2 * Math.PI * NAPPE_HZ[1] * t);
                    double droite = Math.Sin(2 * Math.PI * NAPPE_HZ[0] * t + PHASE_DU_CANAL_DROIT) + NAPPE_PART_DE_L_OCTAVE * Math.Sin(2 * Math.PI * NAPPE_HZ[1] * t + PHASE_DU_CANAL_DROIT);
                    double amplitude = AMPLITUDE_DE_LA_VOIX * cloche / (1 + NAPPE_PART_DE_L_OCTAVE);
                    Poser(temps, i, amplitude * gauche, amplitude * droite);
                }
            }
            return temps;
        }

        // Les quatre pistes entrelacées en stéréo, dans l'ordre de `PistesDuMorceau.Noms` ; refabriquées à chaque appel.
        public static float[][] Pistes()
        {
            int parTemps = (int)TramesParTemps;
            int temps = MESURES * TEMPS_PAR_MESURE;
            var pistes = new float[PistesDuMorceau.Noms.Count][];
            for (int p = 0; p < pistes.Length; p++)
            {
                pistes[p] = new float[Trames * CANAUX];
                var gabarits = new float[TEMPS_PAR_MESURE][];
                for (int k = 0; k < TEMPS_PAR_MESURE; k++) gabarits[k] = UnTemps(p, k);
                for (int k = 0; k < temps; k++)
                    Array.Copy(gabarits[k % TEMPS_PAR_MESURE], 0, pistes[p], (PremiereTrameDeLaBoucle + (long)k * parTemps) * CANAUX, (long)parTemps * CANAUX);
            }
            return pistes;
        }

        // Un clip par piste, de `Trames` trames stéréo à `FREQUENCE`, nommé comme sa piste. Celui qui les prend les détruit.
        public static AudioClip[] Clips()
        {
            var pistes = Pistes();
            var clips = new AudioClip[pistes.Length];
            for (int p = 0; p < pistes.Length; p++)
            {
                clips[p] = AudioClip.Create(PistesDuMorceau.Noms[p], checked((int)Trames), CANAUX, FREQUENCE, false);
                clips[p].SetData(pistes[p], 0);
            }
            return clips;
        }

        static void EcrireLesPistes(string dossier, float[][] pistes)
        {
            for (int p = 0; p < pistes.Length; p++)
                FichierWav.Ecrire(Path.Combine(dossier, NomDuFichier(p)), pistes[p], CANAUX, FREQUENCE);
        }

        static void EcrireLaCarte(string dossier, string texte) =>
            File.WriteAllText(Path.Combine(dossier, NOM_DE_LA_CARTE), texte, new UTF8Encoding(false));

        // Écrit le morceau dans `dossier`, créé s'il manque : les quatre pistes en WAV, et la carte en UTF-8 sans marque
        // d'ordre des octets, aux fins de ligne `\n`.
        public static void Ecrire(string dossier)
        {
            Directory.CreateDirectory(dossier);
            EcrireLesPistes(dossier, Pistes());
            EcrireLaCarte(dossier, TexteDeLaCarte());
        }

        // Écrit le morceau sain, puis y met la faute demandée.
        public static void EcrireAvecFaute(string dossier, Faute faute)
        {
            Ecrire(dossier);
            switch (faute)
            {
                case Faute.PisteRetiree:
                    File.Delete(Path.Combine(dossier, NomDuFichier(RANG_DE_LA_VOIX)));
                    break;
                case Faute.PisteCourte:
                    var pistes = Pistes();
                    var courte = new float[(Trames - TramesParTemps) * CANAUX];
                    Array.Copy(pistes[RANG_DE_LA_BASSE], courte, courte.Length);
                    FichierWav.Ecrire(Path.Combine(dossier, NomDuFichier(RANG_DE_LA_BASSE)), courte, CANAUX, FREQUENCE);
                    break;
                case Faute.CarteSansTempo:
                    EcrireLaCarte(dossier, TexteDeLaCarteSansTempo());
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(faute), faute, "faute inconnue");
            }
        }
    }
}
