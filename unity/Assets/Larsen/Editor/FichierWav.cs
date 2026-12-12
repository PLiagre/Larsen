using System;
using System.IO;
using System.Text;

namespace Larsen
{
    // Ce qu'un en-tête dit d'un WAV lu.
    public sealed class EnTeteWav
    {
        public int Frequence { get; }
        public int Canaux { get; }
        // Le nombre de trames : une trame porte un échantillon par canal.
        public long Trames { get; }
        public int BitsParEchantillon { get; }
        public bool Flottant { get; }

        internal EnTeteWav(int frequence, int canaux, long trames, int bitsParEchantillon, bool flottant)
        {
            Frequence = frequence;
            Canaux = canaux;
            Trames = trames;
            BitsParEchantillon = bitsParEchantillon;
            Flottant = flottant;
        }
    }

    // Un WAV que cette lecture ne prend pas ; le message dit la raison et nomme le fichier.
    public sealed class FichierWavRefuse : Exception
    {
        public FichierWavRefuse(string message) : base(message) { }
    }

    // Lire et écrire un WAV sans Unity : `System.IO` seulement, pour que les outils d'éditeur et les tests relisent ce
    // que l'outil de découpe écrit. La lecture parcourt les morceaux du fichier : un morceau de taille impaire est suivi
    // d'un octet de bourrage, et les morceaux inconnus (`LIST`, `fact`…) se sautent. Le fichier doit porter `fmt ` et
    // `data`. Sont lus le PCM en 16 bits, le flottant en 32 bits, et l'en-tête étendu (WAVE_FORMAT_EXTENSIBLE) dont le
    // sous-format est l'un des deux. Tout le reste est refusé avec sa raison, le fichier nommé : un fichier absent, qui
    // n'est pas un WAV, sans `fmt ` ou sans `data`, d'un autre format ou d'une autre profondeur, sans fréquence ni canal,
    // tronqué (un `data` plus long que ce qui reste du fichier) ou dont le `data` ne tombe pas sur un nombre entier de
    // trames. L'écriture produit un PCM 16 bits à l'en-tête de 44 octets ; un échantillon se ramène à 16 bits par
    // `x × 32767`, que la lecture défait par la division inverse : l'aller-retour s'écarte d'au plus un demi-pas.
    public static class FichierWav
    {
        const int FORMAT_PCM = 1;
        const int FORMAT_FLOTTANT = 3;
        const int FORMAT_ETENDU = 0xFFFE;
        const int BITS_PCM = 16;
        const int BITS_FLOTTANT = 32;
        const int TAILLE_DE_L_ENTETE_RIFF = 12;
        const int TAILLE_D_UN_ENTETE_DE_MORCEAU = 8;
        const int TAILLE_MINIMALE_DE_FMT = 16;
        const int TAILLE_DE_FMT_ETENDU = 40;
        // Où commence le sous-format (un GUID dont les deux premiers octets disent le format) dans un `fmt ` étendu.
        const int DECALAGE_DU_SOUS_FORMAT = 24;
        const int TAILLE_DE_L_ENTETE_ECRIT = 44;
        const float PLEINE_ECHELLE_PCM16 = 32767f;

        static FichierWavRefuse Refus(string chemin, string raison) => new FichierWavRefuse(chemin + " : " + raison);

        static string Etiquette(BinaryReader lecteur) => Encoding.ASCII.GetString(lecteur.ReadBytes(4));

        // L'en-tête du WAV `chemin`, et l'octet où ses données commencent.
        static EnTeteWav Analyser(string chemin, out long debutDesDonnees)
        {
            debutDesDonnees = 0;
            if (!File.Exists(chemin)) throw Refus(chemin, "le fichier est introuvable");
            using (var flux = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var lecteur = new BinaryReader(flux))
            {
                long longueur = flux.Length;
                if (longueur < TAILLE_DE_L_ENTETE_RIFF) throw Refus(chemin, "ce n'est pas un fichier RIFF/WAVE : il est plus court qu'un en-tête");
                string riff = Etiquette(lecteur);
                lecteur.ReadUInt32();
                string wave = Etiquette(lecteur);
                if (riff != "RIFF" || wave != "WAVE") throw Refus(chemin, "ce n'est pas un fichier RIFF/WAVE");

                bool aFmt = false, aData = false, tronque = false;
                int format = 0, canaux = 0, bits = 0;
                long frequence = 0, tailleDesDonnees = 0;
                while (flux.Position + TAILLE_D_UN_ENTETE_DE_MORCEAU <= longueur)
                {
                    string id = Etiquette(lecteur);
                    long taille = lecteur.ReadUInt32();
                    long corps = flux.Position;
                    long reste = longueur - corps;
                    if (id == "fmt " && !aFmt)
                    {
                        if (taille < TAILLE_MINIMALE_DE_FMT || taille > reste) throw Refus(chemin, "le morceau « fmt » est tronqué ou trop court");
                        format = lecteur.ReadUInt16();
                        canaux = lecteur.ReadUInt16();
                        frequence = lecteur.ReadUInt32();
                        lecteur.ReadUInt32();
                        lecteur.ReadUInt16();
                        bits = lecteur.ReadUInt16();
                        if (format == FORMAT_ETENDU)
                        {
                            if (taille < TAILLE_DE_FMT_ETENDU) throw Refus(chemin, "le morceau « fmt » étendu est trop court pour porter son sous-format");
                            flux.Position = corps + DECALAGE_DU_SOUS_FORMAT;
                            format = lecteur.ReadUInt16();
                        }
                        aFmt = true;
                    }
                    else if (id == "data" && !aData)
                    {
                        aData = true;
                        debutDesDonnees = corps;
                        tailleDesDonnees = taille;
                        if (taille > reste)
                        {
                            tronque = true;
                            break;
                        }
                    }
                    flux.Position = corps + taille + (taille & 1);
                }

                if (!aFmt) throw Refus(chemin, "le morceau « fmt » manque");
                if (!aData) throw Refus(chemin, "le morceau « data » manque");
                bool pcm = format == FORMAT_PCM && bits == BITS_PCM;
                bool flottant = format == FORMAT_FLOTTANT && bits == BITS_FLOTTANT;
                if (!pcm && !flottant)
                    throw Refus(chemin, "le format " + format + " en " + bits + " bits n'est pas lu : seuls le PCM en 16 bits et le flottant en 32 bits le sont");
                if (frequence <= 0 || frequence > int.MaxValue) throw Refus(chemin, "la fréquence est nulle ou hors de portée : " + frequence);
                if (canaux <= 0) throw Refus(chemin, "le nombre de canaux est nul");
                if (tronque) throw Refus(chemin, "le fichier est tronqué : « data » annonce " + tailleDesDonnees + " octets, il n'en reste que " + (longueur - debutDesDonnees));
                long bloc = (long)canaux * (bits / 8);
                if (tailleDesDonnees % bloc != 0)
                    throw Refus(chemin, "« data » (" + tailleDesDonnees + " octets) n'est pas un multiple du bloc d'une trame (" + bloc + " octets)");
                return new EnTeteWav((int)frequence, canaux, tailleDesDonnees / bloc, bits, flottant);
            }
        }

        // L'en-tête du WAV `chemin` ; refusé, avec sa raison, s'il n'est pas lu par cette classe.
        public static EnTeteWav LireEnTete(string chemin) => Analyser(chemin, out _);

        // Les échantillons entrelacés du WAV `chemin`, en flottants : le PCM 16 bits divisé par 32767, le flottant tel quel.
        public static float[] Lire(string chemin, out EnTeteWav enTete)
        {
            enTete = Analyser(chemin, out long debut);
            long valeurs = enTete.Trames * enTete.Canaux;
            long octets = valeurs * (enTete.BitsParEchantillon / 8);
            if (octets > int.MaxValue) throw Refus(chemin, "les données (" + octets + " octets) sont trop grosses pour être lues d'un bloc");
            byte[] brut;
            using (var flux = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                flux.Position = debut;
                brut = new byte[octets];
                int lus = 0;
                while (lus < brut.Length)
                {
                    int n = flux.Read(brut, lus, brut.Length - lus);
                    if (n <= 0) throw Refus(chemin, "le fichier s'est raccourci pendant la lecture");
                    lus += n;
                }
            }
            var echantillons = new float[valeurs];
            if (enTete.Flottant)
                for (int i = 0; i < echantillons.Length; i++) echantillons[i] = BitConverter.ToSingle(brut, 4 * i);
            else
                for (int i = 0; i < echantillons.Length; i++) echantillons[i] = (short)(brut[2 * i] | (brut[2 * i + 1] << 8)) / PLEINE_ECHELLE_PCM16;
            return echantillons;
        }

        // Écrit `entrelaces` (les échantillons des `canaux` canaux, trame après trame) en PCM 16 bits à `frequence` Hz ; un
        // échantillon hors de [-1, 1] est borné. Le dossier du fichier est créé s'il manque.
        public static void Ecrire(string chemin, float[] entrelaces, int canaux, int frequence)
        {
            if (entrelaces == null) throw new ArgumentNullException(nameof(entrelaces));
            if (canaux <= 0 || canaux > ushort.MaxValue / 2) throw new ArgumentException("le nombre de canaux doit être positif et tenir dans un en-tête WAV : " + canaux, nameof(canaux));
            if (frequence <= 0) throw new ArgumentException("la fréquence doit être positive : " + frequence, nameof(frequence));
            if (entrelaces.Length % canaux != 0)
                throw new ArgumentException("les " + entrelaces.Length + " échantillons ne font pas un nombre entier de trames de " + canaux + " canaux", nameof(entrelaces));
            long octetsDeDonnees = (long)entrelaces.Length * 2;
            if (octetsDeDonnees > uint.MaxValue - (TAILLE_DE_L_ENTETE_ECRIT - 8))
                throw new ArgumentException("les données dépassent ce qu'un WAV peut porter", nameof(entrelaces));

            string dossier = Path.GetDirectoryName(Path.GetFullPath(chemin));
            if (!string.IsNullOrEmpty(dossier)) Directory.CreateDirectory(dossier);

            var contenu = new byte[TAILLE_DE_L_ENTETE_ECRIT + octetsDeDonnees];
            using (var memoire = new MemoryStream(contenu))
            using (var ecrivain = new BinaryWriter(memoire, Encoding.ASCII))
            {
                ecrivain.Write(Encoding.ASCII.GetBytes("RIFF"));
                ecrivain.Write((uint)(TAILLE_DE_L_ENTETE_ECRIT - 8 + octetsDeDonnees));
                ecrivain.Write(Encoding.ASCII.GetBytes("WAVE"));
                ecrivain.Write(Encoding.ASCII.GetBytes("fmt "));
                ecrivain.Write((uint)TAILLE_MINIMALE_DE_FMT);
                ecrivain.Write((ushort)FORMAT_PCM);
                ecrivain.Write((ushort)canaux);
                ecrivain.Write((uint)frequence);
                ecrivain.Write((uint)((long)frequence * canaux * 2));
                ecrivain.Write((ushort)(canaux * 2));
                ecrivain.Write((ushort)BITS_PCM);
                ecrivain.Write(Encoding.ASCII.GetBytes("data"));
                ecrivain.Write((uint)octetsDeDonnees);
                foreach (float x in entrelaces)
                    ecrivain.Write((short)Math.Round(Math.Clamp((double)x, -1.0, 1.0) * PLEINE_ECHELLE_PCM16));
            }
            File.WriteAllBytes(chemin, contenu);
        }
    }
}
