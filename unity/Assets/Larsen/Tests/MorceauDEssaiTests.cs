using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Larsen.Coeur;
using NUnit.Framework;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le morceau d'essai et le WAV qui le porte. La preuve : un morceau écrit par `MorceauDEssai.Ecrire` se relit par
    // `FichierWav.Lire` à un pas de 16 bits près, avec l'en-tête qu'il doit avoir ; un WAV flottant de 32 bits, nu ou à
    // l'en-tête étendu, se relit à l'identique ; un fichier tronqué, qui n'est pas un RIFF, absent ou en 24 bits est
    // refusé, avec sa raison. Le morceau a quatre pistes de même longueur, nulles hors de la boucle, différentes l'une de
    // l'autre et d'un canal à l'autre, et un clic qui part sur la première trame de chaque temps, la trame d'avant étant
    // nulle. Sa carte se lit au tempo et au décalage attendus. Les trois copies fautives (une piste retirée, une piste
    // plus courte d'un temps, une carte sans tempo) sont fautives comme elles le disent, et la carte saine se lit : le
    // contrôle sait échouer. Chaque cas écrit dans un dossier neuf hors du projet, effacé ensuite.
    public class MorceauDEssaiTests
    {
        readonly List<string> dossiers = new List<string>();

        [TearDown]
        public void Effacer()
        {
            foreach (var dossier in dossiers)
                if (Directory.Exists(dossier)) Directory.Delete(dossier, true);
            dossiers.Clear();
        }

        // Un dossier neuf, hors du projet, que le cas crée s'il en a besoin.
        string Neuf()
        {
            string dossier = Path.Combine(Path.GetTempPath(), "larsen-essai-" + Guid.NewGuid().ToString("N"));
            dossiers.Add(dossier);
            return dossier;
        }

        static string Piste(string dossier, int piste) => Path.Combine(dossier, MorceauDEssai.NomDuFichier(piste));

        // L'en-tête d'un WAV fait à la main, suivi de `donnees`. `etendu` : l'en-tête WAVE_FORMAT_EXTENSIBLE, dont le
        // sous-format est `format`.
        static void EcrireAMain(string chemin, int format, int bits, int canaux, int frequence, byte[] donnees, bool etendu = false)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(chemin));
            int tailleDeFmt = etendu ? 40 : 16;
            using (var ecrivain = new BinaryWriter(File.Create(chemin)))
            {
                ecrivain.Write(Encoding.ASCII.GetBytes("RIFF"));
                ecrivain.Write(4 + 8 + tailleDeFmt + 8 + donnees.Length);
                ecrivain.Write(Encoding.ASCII.GetBytes("WAVE"));
                ecrivain.Write(Encoding.ASCII.GetBytes("fmt "));
                ecrivain.Write(tailleDeFmt);
                ecrivain.Write((ushort)(etendu ? 0xFFFE : format));
                ecrivain.Write((ushort)canaux);
                ecrivain.Write(frequence);
                ecrivain.Write(frequence * canaux * bits / 8);
                ecrivain.Write((ushort)(canaux * bits / 8));
                ecrivain.Write((ushort)bits);
                if (etendu)
                {
                    ecrivain.Write((ushort)22);
                    ecrivain.Write((ushort)bits);
                    ecrivain.Write(3);
                    ecrivain.Write((ushort)format);
                    ecrivain.Write(new byte[] { 0, 0, 0, 0, 0x10, 0, 0x80, 0, 0, 0xAA, 0, 0x38, 0x9B, 0x71 });
                }
                ecrivain.Write(Encoding.ASCII.GetBytes("data"));
                ecrivain.Write(donnees.Length);
                ecrivain.Write(donnees);
            }
        }

        static byte[] OctetsDesFlottants(float[] valeurs)
        {
            var octets = new byte[valeurs.Length * 4];
            for (int i = 0; i < valeurs.Length; i++) BitConverter.GetBytes(valeurs[i]).CopyTo(octets, 4 * i);
            return octets;
        }

        // Le premier échantillon non nul d'une plage de `piste`, ou -1 si elle est nulle d'un bout à l'autre.
        static long PremierNonNul(float[] piste, long debutTrame, long finTrame)
        {
            for (long i = debutTrame * MorceauDEssai.CANAUX; i < finTrame * MorceauDEssai.CANAUX; i++)
                if (piste[i] != 0f) return i;
            return -1;
        }

        [Test]
        public void LesPistesEcritesSeRelisentAUnPasDeSeizeBitsPres()
        {
            string dossier = Neuf();
            MorceauDEssai.Ecrire(dossier);
            var attendues = MorceauDEssai.Pistes();
            Assert.That(attendues.Length, Is.EqualTo(PistesDuMorceau.Noms.Count), "le morceau n'a pas une piste par nom de PistesDuMorceau.Noms");
            for (int p = 0; p < attendues.Length; p++)
            {
                string nom = PistesDuMorceau.Noms[p];
                var enTete = FichierWav.LireEnTete(Piste(dossier, p));
                Assert.That(enTete.Frequence, Is.EqualTo(44100), "la fréquence de " + nom + " a changé à l'écriture");
                Assert.That(enTete.Canaux, Is.EqualTo(2), "les canaux de " + nom + " ont changé à l'écriture");
                Assert.That(enTete.Trames, Is.EqualTo(MorceauDEssai.Trames), "la longueur de " + nom + " a changé à l'écriture");
                Assert.That(enTete.BitsParEchantillon, Is.EqualTo(16), "« " + nom + " » n'est pas en 16 bits");
                Assert.That(enTete.Flottant, Is.False, "« " + nom + " » est en flottant au lieu du PCM");

                var relue = FichierWav.Lire(Piste(dossier, p), out var enTeteLu);
                Assert.That(relue.Length, Is.EqualTo(attendues[p].Length), "« " + nom + " » relue n'a pas la longueur écrite");
                Assert.That(enTeteLu.Trames, Is.EqualTo(MorceauDEssai.Trames), "l'en-tête rendu avec les échantillons de " + nom + " ment sur la longueur");
                float ecartMax = 0;
                for (int i = 0; i < relue.Length; i++) ecartMax = Math.Max(ecartMax, Math.Abs(relue[i] - attendues[p][i]));
                Assert.That(ecartMax, Is.LessThanOrEqualTo(1f / 32767f), "« " + nom + " » relue s'écarte de plus d'un pas de 16 bits de ce qui a été écrit");
                Assert.That(PremierNonNul(relue, 0, enTeteLu.Trames), Is.GreaterThanOrEqualTo(0), "« " + nom + " » relue est muette : l'aller-retour ne prouve rien");
            }
        }

        [Test]
        public void UnWavFlottantDeTrenteDeuxBitsSeRelitALIdentique()
        {
            string dossier = Neuf();
            var valeurs = new[] { 0.25f, -0.5f, 1.5f, 0f, 0.125f, -1f };
            string chemin = Path.Combine(dossier, "flottant.wav");
            EcrireAMain(chemin, 3, 32, 2, 48000, OctetsDesFlottants(valeurs));
            var relues = FichierWav.Lire(chemin, out var enTete);
            Assert.That(enTete.Flottant, Is.True, "un WAV de format 3 doit se lire flottant");
            Assert.That(enTete.BitsParEchantillon, Is.EqualTo(32), "la profondeur du flottant est de 32 bits");
            Assert.That(enTete.Canaux, Is.EqualTo(2), "les canaux du WAV flottant ont changé à la lecture");
            Assert.That(enTete.Frequence, Is.EqualTo(48000), "la fréquence du WAV flottant a changé à la lecture");
            Assert.That(enTete.Trames, Is.EqualTo(3), "le WAV flottant a trois trames de deux canaux");
            Assert.That(relues, Is.EqualTo(valeurs), "le flottant doit se lire tel quel, sans division");
        }

        [Test]
        public void UnWavFlottantAEnTeteEtenduSeRelitALIdentique()
        {
            string dossier = Neuf();
            var valeurs = new[] { 0.25f, -0.5f, 1.5f, 0f, 0.125f, -1f };
            string chemin = Path.Combine(dossier, "etendu.wav");
            EcrireAMain(chemin, 3, 32, 2, 48000, OctetsDesFlottants(valeurs), etendu: true);
            var relues = FichierWav.Lire(chemin, out var enTete);
            Assert.That(enTete.Flottant, Is.True, "un sous-format 3 sous l'en-tête étendu doit se lire flottant");
            Assert.That(enTete.Trames, Is.EqualTo(3), "le WAV étendu a trois trames de deux canaux");
            Assert.That(relues, Is.EqualTo(valeurs), "le flottant sous l'en-tête étendu doit se lire tel quel");
        }

        [Test]
        public void UnWavTronqueEstRefuse()
        {
            string dossier = Neuf();
            MorceauDEssai.Ecrire(dossier);
            string chemin = Piste(dossier, 0);
            var octets = File.ReadAllBytes(chemin);
            Assert.That(octets.Length, Is.GreaterThan(1000), "la piste d'essai est trop courte pour qu'on en coupe 1 000 octets");
            Array.Resize(ref octets, octets.Length - 1000);
            File.WriteAllBytes(chemin, octets);
            var refus = Assert.Throws<FichierWavRefuse>(() => FichierWav.LireEnTete(chemin), "un fichier tronqué doit être refusé");
            Assert.That(refus.Message, Does.Contain("tronqué"), "le refus doit dire que le fichier est tronqué");
            Assert.That(refus.Message, Does.Contain(chemin), "le refus doit nommer le fichier");
        }

        [Test]
        public void UnFichierQuiNEstPasUnRiffEstRefuse()
        {
            string dossier = Neuf();
            Directory.CreateDirectory(dossier);
            string chemin = Path.Combine(dossier, "texte.wav");
            File.WriteAllText(chemin, "Ceci n'est pas un WAV : c'est du texte, assez long pour avoir un en-tête.");
            var refus = Assert.Throws<FichierWavRefuse>(() => FichierWav.LireEnTete(chemin), "un texte n'est pas un RIFF");
            Assert.That(refus.Message, Does.Contain("RIFF"), "le refus doit dire que ce n'est pas un RIFF");
        }

        [Test]
        public void UnFichierAbsentEstRefuse()
        {
            string chemin = Path.Combine(Neuf(), "absent.wav");
            var refus = Assert.Throws<FichierWavRefuse>(() => FichierWav.LireEnTete(chemin), "un fichier absent doit être refusé");
            Assert.That(refus.Message, Does.Contain("introuvable"), "le refus doit dire que le fichier est introuvable");
            Assert.Throws<FichierWavRefuse>(() => FichierWav.Lire(chemin, out _), "la lecture d'un fichier absent doit aussi être refusée");
        }

        [Test]
        public void UnWavPcmDeVingtQuatreBitsEstRefuse()
        {
            string chemin = Path.Combine(Neuf(), "vingt-quatre.wav");
            EcrireAMain(chemin, 1, 24, 1, 44100, new byte[6]);
            var refus = Assert.Throws<FichierWavRefuse>(() => FichierWav.LireEnTete(chemin), "le PCM en 24 bits n'est pas lu");
            Assert.That(refus.Message, Does.Contain("24"), "le refus doit nommer la profondeur refusée");
        }

        [Test]
        public void LeMorceauADesPistesDeMemeLongueurNullesHorsDeLaBoucle()
        {
            Assert.That(MorceauDEssai.TramesParTemps, Is.EqualTo(26460), "un temps de 100 battements par minute à 44 100 Hz fait 26 460 trames");
            Assert.That(MorceauDEssai.Trames, Is.EqualTo(MorceauDEssai.TramesDeLaBoucle + 2 * MorceauDEssai.TramesParTemps), "le morceau est la boucle entre un temps de silence de chaque côté");
            Assert.That(MorceauDEssai.PremiereTrameDeLaBoucle, Is.EqualTo(MorceauDEssai.TramesParTemps), "la boucle commence après un temps de silence");
            Assert.That(MorceauDEssai.TramesDeLaBoucle, Is.EqualTo(16L * 4 * 26460), "la boucle fait seize mesures de quatre temps");
            var pistes = MorceauDEssai.Pistes();
            Assert.That(pistes.Length, Is.EqualTo(4), "un morceau découpé a quatre pistes");
            long finDeLaBoucle = MorceauDEssai.PremiereTrameDeLaBoucle + MorceauDEssai.TramesDeLaBoucle;
            for (int p = 0; p < pistes.Length; p++)
            {
                string nom = PistesDuMorceau.Noms[p];
                Assert.That(pistes[p].LongLength, Is.EqualTo(MorceauDEssai.Trames * MorceauDEssai.CANAUX), "« " + nom + " » n'a pas la longueur du morceau");
                Assert.That(PremierNonNul(pistes[p], 0, MorceauDEssai.PremiereTrameDeLaBoucle), Is.EqualTo(-1), "« " + nom + " » sonne avant la boucle");
                Assert.That(PremierNonNul(pistes[p], finDeLaBoucle, MorceauDEssai.Trames), Is.EqualTo(-1), "« " + nom + " » sonne après la boucle");
                Assert.That(PremierNonNul(pistes[p], MorceauDEssai.PremiereTrameDeLaBoucle, finDeLaBoucle), Is.GreaterThanOrEqualTo(0), "« " + nom + " » est muette dans la boucle");
                float crete = 0;
                foreach (float x in pistes[p]) crete = Math.Max(crete, Math.Abs(x));
                Assert.That(crete, Is.GreaterThan(0.01f), "« " + nom + " » est trop faible pour s'entendre");
                Assert.That(crete, Is.LessThan(1f), "« " + nom + " » sature");
            }
        }

        [Test]
        public void LesPistesSontDifferentesEtStereo()
        {
            var pistes = MorceauDEssai.Pistes();
            for (int a = 0; a < pistes.Length; a++)
            {
                for (int b = a + 1; b < pistes.Length; b++)
                    Assert.That(pistes[a], Is.Not.EqualTo(pistes[b]), "« " + PistesDuMorceau.Noms[a] + " » et « " + PistesDuMorceau.Noms[b] + " » sont identiques");
                bool droiteDifferente = false;
                for (long i = 0; i + 1 < pistes[a].LongLength && !droiteDifferente; i += MorceauDEssai.CANAUX)
                    droiteDifferente = Math.Abs(pistes[a][i] - pistes[a][i + 1]) > 1e-6f;
                Assert.That(droiteDifferente, Is.True, "« " + PistesDuMorceau.Noms[a] + " » a un canal droit identique au gauche : ce n'est pas un vrai stéréo");
            }
        }

        [Test]
        public void LeClicPartSurLaPremiereTrameDeChaqueTemps()
        {
            var percussions = MorceauDEssai.Pistes()[0];
            Assert.That(PistesDuMorceau.Noms[0], Is.EqualTo("percussions"), "la première piste n'est plus les percussions");
            int temps = MorceauDEssai.MESURES * MorceauDEssai.TEMPS_PAR_MESURE;
            for (int k = 0; k < temps; k++)
            {
                long debut = MorceauDEssai.PremiereTrameDeLaBoucle + k * MorceauDEssai.TramesParTemps;
                long i = debut * MorceauDEssai.CANAUX;
                Assert.That(percussions[i], Is.Not.EqualTo(0f), "le temps " + k + " n'a pas de clic à gauche sur sa première trame");
                Assert.That(percussions[i + 1], Is.Not.EqualTo(0f), "le temps " + k + " n'a pas de clic à droite sur sa première trame");
                Assert.That(percussions[i - 2], Is.EqualTo(0f), "la trame avant le temps " + k + " n'est pas nulle à gauche");
                Assert.That(percussions[i - 1], Is.EqualTo(0f), "la trame avant le temps " + k + " n'est pas nulle à droite");
            }
        }

        [Test]
        public void LaCarteSaineSeLitAuTempoEtAuDecalageDeLEssai()
        {
            var carte = CarteDesTemps.Lire(MorceauDEssai.TexteDeLaCarte());
            Assert.That(carte.Tempo, Is.EqualTo(100.0).Within(1e-9), "le tempo de la carte n'est pas celui de l'essai");
            Assert.That(carte.Decalage, Is.EqualTo(0.6).Within(1e-9), "le décalage de la carte n'est pas celui d'un temps de silence");
            Assert.That(carte.Decalage, Is.EqualTo(MorceauDEssai.PremiereTrameDeLaBoucle / (double)MorceauDEssai.FREQUENCE).Within(1e-9), "le décalage ne tombe pas sur la première trame de la boucle");
            Assert.That(CarteDesTemps.Lire(MorceauDEssai.TexteDeLaCarte(100.5)).Tempo, Is.EqualTo(100.5).Within(1e-9), "un tempo faussé doit s'écrire tel quel");
            Assert.That(MorceauDEssai.TexteDeLaCarte(), Does.Not.Contain("E").And.Not.Contain(","), "la carte doit écrire ses nombres sans exposant, avec un point");
        }

        [Test]
        public void LesClipsPortentLesQuatrePistes()
        {
            var clips = MorceauDEssai.Clips();
            try
            {
                Assert.That(clips.Length, Is.EqualTo(PistesDuMorceau.Noms.Count), "il faut un clip par piste");
                for (int p = 0; p < clips.Length; p++)
                {
                    Assert.That(clips[p].name, Is.EqualTo(PistesDuMorceau.Noms[p]), "le clip " + p + " n'est pas nommé d'après sa piste");
                    Assert.That(clips[p].frequency, Is.EqualTo(44100), "la fréquence de " + clips[p].name);
                    Assert.That(clips[p].channels, Is.EqualTo(2), "« " + clips[p].name + " » n'est pas en stéréo");
                    Assert.That(clips[p].samples, Is.EqualTo(MorceauDEssai.Trames), "la longueur de « " + clips[p].name + " » en trames");
                }
            }
            finally
            {
                foreach (var clip in clips)
                    if (clip != null) Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public void UnePisteRetireeLaisseLesAutresEtLaCarte()
        {
            string dossier = Neuf();
            MorceauDEssai.EcrireAvecFaute(dossier, MorceauDEssai.Faute.PisteRetiree);
            Assert.That(File.Exists(Path.Combine(dossier, "voix.wav")), Is.False, "voix.wav devait être retirée");
            foreach (var nom in new[] { "percussions.wav", "basse.wav", "reste.wav", MorceauDEssai.NOM_DE_LA_CARTE })
                Assert.That(File.Exists(Path.Combine(dossier, nom)), Is.True, nom + " devait rester");
        }

        [Test]
        public void UnePisteCourteEstPlusCourteDUnTemps()
        {
            string dossier = Neuf();
            MorceauDEssai.EcrireAvecFaute(dossier, MorceauDEssai.Faute.PisteCourte);
            for (int p = 0; p < PistesDuMorceau.Noms.Count; p++)
            {
                long attendu = PistesDuMorceau.Noms[p] == "basse" ? MorceauDEssai.Trames - MorceauDEssai.TramesParTemps : MorceauDEssai.Trames;
                Assert.That(FichierWav.LireEnTete(Piste(dossier, p)).Trames, Is.EqualTo(attendu), "la longueur de " + PistesDuMorceau.Noms[p] + " n'est pas celle de la copie fautive");
            }
        }

        [Test]
        public void UneCarteSansTempoEstRefuseeEtLaSaineSeLit()
        {
            string fautif = Neuf();
            string sain = Neuf();
            MorceauDEssai.EcrireAvecFaute(fautif, MorceauDEssai.Faute.CarteSansTempo);
            MorceauDEssai.Ecrire(sain);
            Assert.DoesNotThrow(() => CarteDesTemps.LireFichier(Path.Combine(sain, MorceauDEssai.NOM_DE_LA_CARTE)), "la carte saine doit se lire");
            Assert.Throws<CarteRefusee>(() => CarteDesTemps.LireFichier(Path.Combine(fautif, MorceauDEssai.NOM_DE_LA_CARTE)), "une carte sans tempo doit être refusée");
            Assert.That(File.ReadAllText(Path.Combine(fautif, MorceauDEssai.NOM_DE_LA_CARTE)), Does.Contain("decalage"), "la carte fautive ne doit perdre que son tempo");
        }
    }
}
