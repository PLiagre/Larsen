using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'horloge du morceau branchée sur l'horloge audio d'Unity. La preuve : sur cinq minutes de morceau, l'instant
    // que l'horloge du morceau annonce ne s'écarte jamais de plus de 10 ms de l'horloge audio (dsp moins l'instant du
    // départ). Elle se joue sur une horloge audio simulée, qui avance par tampons de mixage entiers et bat un peu
    // autrement que l'horloge du système, lue à des images irrégulières. Deux passerelles fautives (l'une compte à
    // une autre fréquence que la sortie, l'autre additionne les durées des images) dépassent le seuil : le contrôle
    // sait échouer. Un relevé sans lecture ne prouve rien : il lève.
    public class HorlogeDuMorceauTests
    {
        public const string CHEMIN_DES_REGLAGES = "Assets/Larsen/Musique/ReglagesDuTemps.asset";

        const double SEUIL_MS = 10;
        const double CINQ_MINUTES_S = 300;
        // Les durées des images, en millisecondes, jouées en boucle : de 7 à 33 ms, irrégulières.
        static readonly double[] IMAGES_MS = { 16.7, 7, 33, 11, 25, 16.7, 9, 31, 14, 20, 8.3 };
        // L'horloge de la carte son ne bat pas tout à fait comme celle du système : un dix-millième d'écart, soit
        // 30 ms sur cinq minutes.
        const double DERIVE_DE_LA_CARTE_SON = 1e-4;
        // L'horloge audio ne part pas de zéro quand le morceau démarre.
        const double ORIGINE_DSP_S = 12.345;

        // Une copie des réglages livrés : un test qui la change ne touche pas à l'asset.
        public static ReglagesDuTemps ReglagesLivres()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDuTemps>(CHEMIN_DES_REGLAGES);
            Assert.That(livre, Is.Not.Null, "les réglages du temps ne sont pas à " + CHEMIN_DES_REGLAGES);
            return Object.Instantiate(livre);
        }

        // Une horloge audio de carte son : le temps du système passe (`Avancer`), et le mixeur livre ses échantillons
        // par tampons entiers ; l'horloge audio est le compte des échantillons mixés divisé par la fréquence.
        public sealed class SourceAudioSimulee : ISourceAudio, ITamponDeMixage
        {
            readonly int tampon;
            readonly double derive;
            long mixes;
            double ecoule;

            public int Frequence { get; }
            public double TempsDsp => TempsDspA(mixes);
            public int Tampon => tampon;
            // Les échantillons mixés depuis le début de la simulation, tampon après tampon.
            public long Mixes => mixes;

            // L'horloge audio quand `mixes` échantillons sont mixés : celle du tampon qui commence là.
            public double TempsDspA(long mixes) => ORIGINE_DSP_S + (double)mixes / Frequence;

            public SourceAudioSimulee(int frequence, int tampon, double derive = DERIVE_DE_LA_CARTE_SON)
            {
                Frequence = frequence;
                this.tampon = tampon;
                this.derive = derive;
            }

            // Fait passer `secondes` à l'horloge du système.
            public void Avancer(double secondes)
            {
                ecoule += secondes * (1 + derive);
                long voulus = (long)Math.Floor(ecoule * Frequence);
                while (mixes + tampon <= voulus) mixes += tampon;
            }
        }

        // Ce que la mesure a vu : le plus grand écart (il lève sans lecture), le temps de la pire lecture, et les
        // temps du morceau atteints.
        sealed class Releve
        {
            double ecartMax;
            public int Lectures;
            public string Pire = "";
            public readonly HashSet<long> Temps = new HashSet<long>();

            public double EcartMaxMs
            {
                get
                {
                    if (Lectures == 0) throw new InvalidOperationException("le relevé ne porte aucune lecture : il ne prouve rien");
                    return ecartMax;
                }
            }

            public void Noter(double ecartMs, string ou)
            {
                Lectures++;
                if (ecartMs <= ecartMax) return;
                ecartMax = ecartMs;
                Pire = ou;
            }
        }

        // Une passerelle : les échantillons joués qu'elle annonce à une image, d'après la lecture du jeu et la somme
        // des durées des images depuis le départ prévu.
        delegate long Passerelle(LectureDuMorceau lecture, double imagesDepuisLeDepart);

        // Joue `duree` secondes de morceau, image après image, et compare à chaque image l'instant que l'horloge du
        // morceau annonce à l'horloge audio, depuis le départ.
        static Releve Mesurer(SourceAudioSimulee source, double duree, Passerelle passerelle)
        {
            var reglages = ReglagesLivres();
            try
            {
                var carte = reglages.Recette().Carte();
                double depart = source.TempsDsp + reglages.delaiDuDepart;
                var lecture = new LectureDuMorceau(source, carte, depart);
                var releve = new Releve();
                double images = -reglages.delaiDuDepart;
                long precedent = 0;
                for (int i = 0; ; i++)
                {
                    double dt = IMAGES_MS[i % IMAGES_MS.Length] / 1000;
                    source.Avancer(dt);
                    images += dt;
                    if (source.TempsDsp < depart) continue;
                    double audio = source.TempsDsp - depart;
                    if (audio > duree) break;
                    long joues = passerelle(lecture, images);
                    Assert.That(joues, Is.GreaterThanOrEqualTo(precedent), "le compte des échantillons joués recule à l'image " + i);
                    precedent = joues;
                    double ecart = Math.Abs(lecture.Horloge.Instant(joues) - audio) * 1000;
                    releve.Noter(ecart, "image " + i + ", " + audio.ToString("F3") + " s de morceau");
                    releve.Temps.Add(lecture.Horloge.TempsEnCours(joues));
                }
                return releve;
            }
            finally
            {
                Object.DestroyImmediate(reglages);
            }
        }

        static long LaPasserelleDuJeu(LectureDuMorceau lecture, double images) => lecture.EchantillonsJoues;

        [TestCase(48000, 256)]
        [TestCase(48000, 512)]
        [TestCase(48000, 1024)]
        [TestCase(44100, 256)]
        [TestCase(44100, 512)]
        [TestCase(44100, 1024)]
        public void SurCinqMinutesLHorlogeDuMorceauResteADixMillisecondesDeLHorlogeAudio(int frequence, int tampon)
        {
            var releve = Mesurer(new SourceAudioSimulee(frequence, tampon), CINQ_MINUTES_S, LaPasserelleDuJeu);

            Assert.That(releve.Lectures, Is.GreaterThan(0));
            TestContext.WriteLine("écart maximal " + releve.EcartMaxMs.ToString("R") + " ms sur " + releve.Lectures + " lectures et " + releve.Temps.Count + " temps");
            Assert.That(releve.EcartMaxMs, Is.LessThanOrEqualTo(SEUIL_MS), "pire lecture : " + releve.Pire);
            // À 120 battements par minute, cinq minutes portent les temps 0 à 599.
            Assert.That(releve.Temps.Count(k => k >= 0), Is.GreaterThanOrEqualTo(600), "les temps atteints en cinq minutes");
        }

        [Test]
        public void UnePasserelleQuiCompteAUneAutreFrequenceQueLaSortieDepasseLeSeuil()
        {
            var source = new SourceAudioSimulee(48000, 256);
            var releve = Mesurer(source, CINQ_MINUTES_S,
                (lecture, images) => (long)Math.Round((source.TempsDsp - lecture.Depart) * 44100));

            TestContext.WriteLine("écart maximal " + releve.EcartMaxMs.ToString("R") + " ms");
            Assert.That(releve.EcartMaxMs, Is.GreaterThan(SEUIL_MS));
        }

        [Test]
        public void UnePasserelleQuiAdditionneLesDureesDesImagesDepasseLeSeuil()
        {
            var source = new SourceAudioSimulee(48000, 256);
            var releve = Mesurer(source, CINQ_MINUTES_S,
                (lecture, images) => Math.Max(0, (long)Math.Round(images * source.Frequence)));

            TestContext.WriteLine("écart maximal " + releve.EcartMaxMs.ToString("R") + " ms");
            Assert.That(releve.EcartMaxMs, Is.GreaterThan(SEUIL_MS), "la carte son dérive de l'horloge du système : les images ne la suivent pas");
        }

        [Test]
        public void UnReleveSansLectureNeProuveRien()
        {
            var releve = Mesurer(new SourceAudioSimulee(48000, 256), 0, LaPasserelleDuJeu);

            Assert.That(releve.Lectures, Is.EqualTo(0));
            Assert.Throws<InvalidOperationException>(() => _ = releve.EcartMaxMs);
        }

        [Test]
        public void AvantLeDepartAucunEchantillonNEstJoue()
        {
            var source = new SourceAudioSimulee(48000, 256);
            var lecture = new LectureDuMorceau(source, CarteDesTemps.ATempoConstant(120, 0), source.TempsDsp + 1);

            Assert.That(lecture.EchantillonsJoues, Is.EqualTo(0));
            source.Avancer(0.5);
            Assert.That(lecture.EchantillonsJoues, Is.EqualTo(0), "une demi-seconde avant le départ");
            source.Avancer(1);
            Assert.That(lecture.EchantillonsJoues, Is.GreaterThan(0));
        }

        [Test]
        public void LaSourceDuJeuLitLHorlogeAudioDUnity()
        {
            var source = new SourceAudioDuJeu();
            double avant = AudioSettings.dspTime;
            double lu = source.TempsDsp;
            double apres = AudioSettings.dspTime;

            Assert.That(lu, Is.InRange(avant, apres));
            Assert.That(source.Frequence, Is.EqualTo(AudioSettings.outputSampleRate));
        }

        // ------------------------------- le morceau en scène

        GameObject objet;
        ReglagesDuTemps reglages;

        HorlogeDuMorceau PoserLeMorceau()
        {
            reglages = ReglagesLivres();
            objet = new GameObject("Morceau d'essai", typeof(AudioSource));
            var horloge = objet.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = reglages;
            return horloge;
        }

        [TearDown]
        public void Ranger()
        {
            if (objet != null) Object.DestroyImmediate(objet);
            if (reglages != null) Object.DestroyImmediate(reglages);
        }

        [TestCase(48000)]
        [TestCase(44100)]
        public void LeClipFaitUnNombreEntierDeTempsALaFrequenceDeLaSortie(int frequence)
        {
            var horloge = PoserLeMorceau();
            var source = new SourceAudioSimulee(frequence, 256);

            Assert.That(horloge.Demarrer(source), Is.True);
            Assert.That(horloge.Joue, Is.True);
            long parTemps = horloge.Morceau.EchantillonsParTemps;
            Assert.That(parTemps * reglages.tempo, Is.EqualTo(frequence * 60L), "un temps fait 60 / tempo secondes, en échantillons entiers");
            Assert.That(horloge.Clip.frequency, Is.EqualTo(frequence));
            Assert.That(horloge.Clip.channels, Is.EqualTo(1));
            Assert.That(horloge.Clip.samples, Is.EqualTo(parTemps * reglages.tempsDeLaBoucle));
            Assert.That(horloge.Clip.samples % parTemps, Is.EqualTo(0));
            Assert.That(objet.GetComponent<AudioSource>().loop, Is.True, "le morceau tourne en boucle");

            Assert.That(horloge.EchantillonsJoues, Is.EqualTo(0), "le morceau part après son délai");
            source.Avancer(reglages.delaiDuDepart + 1);
            Assert.That(horloge.EchantillonsJoues, Is.EqualTo(frequence).Within(256 + frequence * DERIVE_DE_LA_CARTE_SON * 2),
                "une seconde de morceau, au tampon près");
            Assert.That(horloge.Horloge.Frequence, Is.EqualTo(frequence));
            Assert.That(horloge.Juge.Horloge, Is.SameAs(horloge.Horloge));
        }

        [Test]
        public void SansFrequenceDeSortieLeMorceauNePartPas()
        {
            var horloge = PoserLeMorceau();
            LogAssert.Expect(LogType.Error, new Regex("MORCEAU"));

            Assert.That(horloge.Demarrer(new SourceAudioSimulee(0, 256)), Is.False);
            Assert.That(horloge.Joue, Is.False);
            Assert.That(horloge.Horloge, Is.Null);
            Assert.That(horloge.EchantillonsJoues, Is.EqualTo(0));
        }

        // ------------------------------- l'horloge suit la musique entendue

        // Une horloge audio que le test pose où il veut.
        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence { get; }
            public SourceAudioPosee(int frequence) { Frequence = frequence; }
        }

        // Le temps du morceau où la musique s'arrête : un temps entendu, pour juger un geste dessus.
        const int TEMPS_DE_LA_PAUSE = 5;

        // L'écart, en échantillons, entre deux positions d'une boucle de `longueur` échantillons, ramené dans une
        // demi-boucle de part et d'autre.
        static long EcartDansLaBoucle(long a, long b, long longueur)
        {
            long ecart = (a - b) % longueur;
            if (ecart > longueur - ecart) ecart -= longueur;
            else if (-ecart >= longueur + ecart) ecart += longueur;
            return Math.Abs(ecart);
        }

        // Le jeu se met en pause : la source s'arrête sur un temps entendu pendant que l'horloge audio avance. Sans
        // recalage, un geste sur le temps qu'on entend est jugé à côté ; recalée sur la position de la source, l'horloge
        // reprend sur la musique, et le geste est sur le temps. La musique repart ensuite, et l'horloge la suit sans
        // plus bouger. Une pause plus longue qu'une demi-boucle se rattrape aussi : décaler d'une boucle entière ne
        // change aucun temps.
        [TestCase(1.3)]
        [TestCase(3.7)]
        [TestCase(9.15)]
        public void UneMusiqueArreteePendantQueLHorlogeAudioAvanceEstRattrapee(double pause)
        {
            var horloge = PoserLeMorceau();
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(reglages, null));
            var source = new SourceAudioPosee(48000) { TempsDsp = ORIGINE_DSP_S };
            Assert.That(horloge.Demarrer(source), Is.True);
            long parTemps = horloge.Morceau.EchantillonsParTemps;
            long longueur = horloge.Clip.samples;
            long seuil = (long)Math.Round(reglages.ecartDeRecalage * source.Frequence);

            source.TempsDsp = horloge.Depart + TEMPS_DE_LA_PAUSE * 60.0 / reglages.tempo;
            long entendue = TEMPS_DE_LA_PAUSE * parTemps % longueur;
            Assert.That(horloge.Recaler(entendue), Is.EqualTo(0), "avant la pause, l'horloge suit la musique");

            source.TempsDsp += pause;
            Assert.That(EcartDansLaBoucle(horloge.EchantillonsJoues, entendue, longueur), Is.GreaterThan(seuil),
                "la pause ne décale pas l'horloge de la musique : le test ne prouve rien");
            Assert.That(horloge.Juger(out var avant), Is.True);
            Assert.That(avant.SurLeTemps, Is.False, "sans recalage, le geste sur le temps entendu est jugé à côté");

            Assert.That(horloge.Recaler(entendue), Is.Not.EqualTo(0), "l'horloge ne se recale pas sur la musique");
            Assert.That(EcartDansLaBoucle(horloge.EchantillonsJoues, entendue, longueur), Is.LessThanOrEqualTo(1));
            Assert.That(horloge.Juger(out var apres), Is.True);
            Assert.That(apres.SurLeTemps, Is.True, "recalé, le geste sur le temps entendu n'est pas sur le temps");
            Assert.That(apres.EcartCorrigeMs, Is.EqualTo(0).Within(0.05));

            // La musique repart : l'horloge audio et la source avancent ensemble, et l'horloge ne bouge plus.
            for (int i = 0; i < IMAGES_MS.Length * 20; i++)
            {
                double dt = IMAGES_MS[i % IMAGES_MS.Length] / 1000;
                source.TempsDsp += dt;
                entendue = (entendue + (long)Math.Round(dt * source.Frequence)) % longueur;
                horloge.Recaler(entendue);
                Assert.That(EcartDansLaBoucle(horloge.EchantillonsJoues, entendue, longueur), Is.LessThanOrEqualTo(seuil),
                    "l'horloge quitte la musique à l'image " + i);
            }
        }

        [Test]
        public void UnEcartSousLeSeuilNeDeplaceRien()
        {
            var horloge = PoserLeMorceau();
            var source = new SourceAudioPosee(48000) { TempsDsp = ORIGINE_DSP_S };
            Assert.That(horloge.Demarrer(source), Is.True);
            source.TempsDsp = horloge.Depart + TEMPS_DE_LA_PAUSE * 60.0 / reglages.tempo;
            double depart = horloge.Depart;
            long seuil = (long)Math.Round(reglages.ecartDeRecalage * source.Frequence);
            long annoncee = horloge.EchantillonsJoues % horloge.Clip.samples;

            // Deux tampons de mixage de retard : ce que la source annonce couramment, mesuré sur un build.
            Assert.That(horloge.Recaler(annoncee - 512), Is.EqualTo(0));
            Assert.That(horloge.Recaler(annoncee - seuil), Is.EqualTo(0));
            Assert.That(horloge.Depart, Is.EqualTo(depart));
            Assert.That(horloge.Recaler(annoncee - seuil - 1), Is.EqualTo(seuil + 1), "au-delà du seuil, l'horloge se recale");
        }

        [Test]
        public void AvantLePremierEchantillonRienNeSeRecaleNiNeSeJuge()
        {
            var horloge = PoserLeMorceau();
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(reglages, null));
            var source = new SourceAudioPosee(48000) { TempsDsp = ORIGINE_DSP_S };
            Assert.That(horloge.Demarrer(source), Is.True);
            double depart = horloge.Depart;

            Assert.That(horloge.Joue, Is.True);
            Assert.That(horloge.Commence, Is.False, "le morceau a commencé avant son délai de départ");
            Assert.That(horloge.Juger(out _), Is.False, "un geste avant le premier échantillon est jugé, sur le temps 0");
            Assert.That(horloge.Recaler(horloge.Clip.samples / 3), Is.EqualTo(0));
            Assert.That(horloge.Depart, Is.EqualTo(depart));

            source.TempsDsp = depart;
            Assert.That(horloge.Commence, Is.True);
            Assert.That(horloge.Juger(out _), Is.True);
        }

        // ------------------------------- les réglages du temps

        [Test]
        public void LAssetDuTempsEstEntierementRegle()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuTemps>(CHEMIN_DES_REGLAGES);
            Assert.That(asset, Is.Not.Null, "les réglages du temps ne sont pas à " + CHEMIN_DES_REGLAGES);
            // Le seul champ où 0 est une valeur : le retard du matériel du joueur, au départ.
            var peuventEtreNuls = new[] { nameof(ReglagesDuTemps.decalageDeDepart) };
            var champs = typeof(ReglagesDuTemps).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int)).ToList();
            Assert.That(champs, Is.Not.Empty, "aucun champ lu : le contrôle ne prouve rien");
            var nonRegles = champs
                .Where(f => !peuventEtreNuls.Contains(f.Name))
                .Where(f => !(Convert.ToDouble(f.GetValue(asset)) > 0))
                .Select(f => f.Name).ToList();
            Assert.That(nonRegles, Is.Empty, "champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));
        }

        [Test]
        public void LaDemiFenetreDeLAssetTientDansSesBornesEtSurSesCrans()
        {
            var r = AssetDatabase.LoadAssetAtPath<ReglagesDuTemps>(CHEMIN_DES_REGLAGES);
            Assert.That(r, Is.Not.Null);
            Assert.That(r.demiFenetreMin, Is.GreaterThan(0));
            Assert.That(r.demiFenetreMin, Is.LessThan(r.demiFenetreMax));
            Assert.That(r.demiFenetreDeDepart, Is.InRange(r.demiFenetreMin, r.demiFenetreMax));
            Assert.That(r.pasDeLaFenetre, Is.GreaterThan(0));
            Assert.That(Crans(r.demiFenetreMax - r.demiFenetreMin, r.pasDeLaFenetre), Is.True, "les bornes ne tombent pas sur un cran");
            Assert.That(Crans(r.demiFenetreDeDepart - r.demiFenetreMin, r.pasDeLaFenetre), Is.True, "la fenêtre de départ ne tombe pas sur un cran");
            Assert.That(Math.Abs(r.decalageDeDepart), Is.LessThanOrEqualTo(r.decalageMax));
        }

        static bool Crans(float ecart, float pas)
        {
            float n = ecart / pas;
            return Mathf.Abs(n - Mathf.Round(n)) < 1e-4f;
        }

        [TestCase(48000)]
        [TestCase(44100)]
        public void LeMorceauEtLeSonDeReussiteDeLAssetSeFabriquentAuxFrequencesCourantes(int frequence)
        {
            var r = AssetDatabase.LoadAssetAtPath<ReglagesDuTemps>(CHEMIN_DES_REGLAGES);
            Assert.That(r, Is.Not.Null);
            Assert.DoesNotThrow(() => MorceauDeSynthese.Fabriquer(r.Recette(), frequence));
            Assert.That(SonDeReussite.Fabriquer(r.RecetteDeLaReussite(), frequence), Is.Not.Empty);
        }

        [Test]
        public void LeTamponDeMixageDemandeTientEnCinqMillisecondes()
        {
            // L'horloge audio avance d'un tampon de mixage entier : au plus 256 échantillons, elle ne fait pas de
            // pas de plus de 5,3 ms à 48 kHz.
            string texte = File.ReadAllText(Path.Combine(Application.dataPath, "..", "ProjectSettings", "AudioManager.asset"));
            var demande = Regex.Match(texte, @"m_RequestedDSPBufferSize: (\d+)");
            Assert.That(demande.Success, Is.True, "AudioManager.asset ne demande aucun tampon");
            int taille = int.Parse(demande.Groups[1].Value);
            Assert.That(taille, Is.InRange(1, 256), "un tampon de " + taille + " échantillons fait avancer l'horloge audio par grands pas");
        }

        [Test]
        public void LeCodeDuMorceauNeLitNiLesImagesNiLHorlogeDuSysteme()
        {
            string dossier = Path.Combine(Application.dataPath, "Larsen", "Musique");
            var sources = Directory.EnumerateFiles(dossier, "*.cs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).ToArray();
            Assert.That(sources, Is.Not.Empty, "aucune source sous " + dossier + " : le contrôle ne prouve rien");
            var fautes = new List<string>();
            foreach (var source in sources)
                fautes.AddRange(LecturesDuTemps(File.ReadAllText(source)).Select(l => Path.GetFileName(source) + ":" + l));
            Assert.That(fautes, Is.Empty, "le morceau lit le temps ailleurs que sur l'horloge audio :\n" + string.Join("\n", fautes));
        }

        [TestCase("float t = Time.time;")]
        [TestCase("var dt = Time . deltaTime;")]
        [TestCase("double t = Time.realtimeSinceStartupAsDouble;")]
        [TestCase("var n = DateTime.Now;")]
        [TestCase("var c = System.Diagnostics.Stopwatch.StartNew();")]
        public void UneLectureDesImagesOuDuSystemeEstSignalee(string code)
        {
            Assert.That(LecturesDuTemps(code), Is.Not.Empty);
        }

        [TestCase("double t = AudioSettings.dspTime;")]
        [TestCase("// Time.time n'est pas lu ici")]
        [TestCase("string s = \"Time.time\";")]
        [TestCase("float tempsDansLEtat;")]
        public void CeQuiNeLitPasLeTempsNEstPasSignale(string code)
        {
            Assert.That(LecturesDuTemps(code), Is.Empty);
        }

        static readonly Regex LECTURE_DU_TEMPS = new Regex(@"\bTime\s*\.|\b(DateTime|DateTimeOffset|Stopwatch)\b|\bEnvironment\s*\.\s*TickCount");

        // Les lignes (de 1 en 1) du code, commentaires et chaînes ôtés, qui lisent les images ou l'horloge du système.
        static IEnumerable<int> LecturesDuTemps(string source)
        {
            var lignes = ReglagesDuHerosTests.Epurer(source).Split('\n');
            for (int i = 0; i < lignes.Length; i++)
                if (LECTURE_DU_TEMPS.IsMatch(lignes[i])) yield return i + 1;
        }
    }
}
