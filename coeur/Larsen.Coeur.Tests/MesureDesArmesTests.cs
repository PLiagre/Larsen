using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// La mesure des armes : le rythme de chaque genre, en croches, aux tempos des salles et du boss, et ce qui ferait
    /// de deux armes une seule (le même rythme, un rythme qui change d'un tempo à l'autre, un genre qui en domine un
    /// autre). Les genres viennent du fichier d'essai ou d'un texte au même format ; les rythmes attendus se dérivent
    /// de leurs données.
    /// </summary>
    public class MesureDesArmesTests
    {
        private static readonly decimal[] TemposDuJeu = { 120m, 150m };

        private static string CheminDuButinDEssai => Path.Combine(DossierDuCoeur.Racine(), "objets", "essai.txt");

        private static Butin ButinDEssai() => Butin.LireFichier(CheminDuButinDEssai);

        // Une ligne `genre` aux données données, écrites avec un point décimal.
        private static string Ligne(string nom, decimal elan, decimal coup, decimal recuperation, decimal portee, decimal demiAngle, decimal degats, bool enchaine) =>
            string.Format(CultureInfo.InvariantCulture, "genre {0} : elan {1} coup {2} recuperation {3} portee {4} demi-angle {5} degats {6} enchaine {7}",
                nom, elan, coup, recuperation, portee, demiAngle, degats, enchaine ? "oui" : "non");

        // Les genres que déclarent ces lignes, lus par le butin comme ceux d'un fichier d'objets.
        private static IReadOnlyList<GenreDArme> Genres(params string[] lignes) =>
            Butin.Lire(ButinTests.TexteMinimal + string.Join("\n", lignes) + "\nobjet a : arme commun couches 0\n").Genres;

        private static GenreDArme Genre(IEnumerable<GenreDArme> genres, string nom) =>
            genres.FirstOrDefault(g => g.Nom == nom) ?? throw new AssertionException($"aucun genre {nom}");

        // La référence, indépendante du calcul du cœur : on essaie n = 1, 2, … jusqu'à ce que n demi-temps tiennent la durée.
        private static int CrochesParEssais(decimal duree, decimal tempo)
        {
            int n = 1;
            while (n * 30m < duree * tempo)
            {
                n++;
            }
            return n;
        }

        // L'essai, la ligne du genre `nom` remplacée par `ligne`.
        private static IReadOnlyList<GenreDArme> EssaiAvec(string nom, string ligne)
        {
            string[] lignes = File.ReadAllLines(CheminDuButinDEssai);
            int i = Array.FindIndex(lignes, l => l.StartsWith("genre " + nom + " ", StringComparison.Ordinal));
            Assert.That(i, Is.GreaterThanOrEqualTo(0), $"le fichier d'essai n'a pas de ligne pour le genre {nom}");
            lignes[i] = ligne;
            return Butin.Lire(string.Join("\n", lignes)).Genres;
        }

        // ------------------------------- le rythme

        [Test]
        public void LeRythmeDeChaqueGenreDuFichierDEssaiSeDeriveDeSesDonnees()
        {
            Butin butin = ButinDEssai();
            Assert.That(butin.Genres, Has.Count.EqualTo(3), "le fichier d'essai déclare trois genres");

            MesureDesArmes mesure = MesureDesArmes.Mesurer(butin.Genres, TemposDuJeu);

            foreach (GenreDArme genre in butin.Genres)
            {
                foreach (decimal tempo in TemposDuJeu)
                {
                    Assert.That(mesure.Rythme(genre, tempo), Is.EqualTo(CrochesParEssais(genre.Duree, tempo)), $"{genre.Nom} à {tempo}");
                }
            }
            var attendus = new Dictionary<string, int> { ["estoc"] = 1, ["taille"] = 2, ["masse"] = 4 };
            foreach (decimal tempo in TemposDuJeu)
            {
                Assert.That(butin.Genres.ToDictionary(g => g.Nom, g => mesure.Rythme(g, tempo)), Is.EquivalentTo(attendus),
                    $"à {tempo} : une croche, un temps, deux temps");
            }
            Assert.That(mesure.Accepte, Is.True, "trois rythmes différents, aucune arme ne domine");
            Assert.That(mesure.Vide, Is.False);
            Assert.That(mesure.MemesRythmes, Is.Empty);
            Assert.That(mesure.RythmesChangeants, Is.Empty);
            Assert.That(mesure.Dominations, Is.Empty);
        }

        [Test]
        public void UneDureePileSurLaBorneGardeSonRythme()
        {
            Assert.That(MesureDesArmes.Croches(0.40m, 150m), Is.EqualTo(2), "0,40 s à 150 : pile deux demi-temps, la borne est comprise");
            Assert.That(MesureDesArmes.Croches(0.4001m, 150m), Is.EqualTo(3), "un dix-millième de seconde de plus passe à la croche suivante");
            Assert.That(MesureDesArmes.Croches(0.25m, 120m), Is.EqualTo(1));
            Assert.That(MesureDesArmes.Croches(0.2501m, 120m), Is.EqualTo(2));
            Assert.That(MesureDesArmes.Croches(0.0001m, 150m), Is.EqualTo(1), "un coup, si court soit-il, tient au moins une croche");

            GenreDArme taille = Genre(ButinDEssai().Genres, "taille");
            Assert.That(taille.Duree, Is.EqualTo(0.40m), "la taille d'essai tient pile dans un temps à 150");
            Assert.That(MesureDesArmes.Mesurer(new[] { taille }, new[] { 150m }).Rythme(taille, 150m), Is.EqualTo(2));

            GenreDArme plusLongue = Genre(EssaiAvec("taille", Ligne("taille", 0.08m, 0.10m, 0.2201m, 1.8m, 60m, 10m, true)), "taille");
            Assert.That(MesureDesArmes.Mesurer(new[] { plusLongue }, new[] { 150m }).Rythme(plusLongue, 150m), Is.EqualTo(3));
        }

        [Test]
        public void LeRythmeSeCalculeAussiAUnTempoQuiNeDivisePasLaMinute()
        {
            foreach (decimal tempo in new[] { 7m, 97m, 128.5m, 133.333m })
            {
                foreach (decimal duree in new[] { 0.19m, 0.40m, 0.76m, 1.234567m })
                {
                    Assert.That(MesureDesArmes.Croches(duree, tempo), Is.EqualTo(CrochesParEssais(duree, tempo)), $"{duree} s à {tempo}");
                }
            }
        }

        [Test]
        public void LaCadenceEstLElanEtLeCoupSIlEnchaineLeCoupEntierSinon()
        {
            IReadOnlyList<GenreDArme> genres = ButinDEssai().Genres;

            Assert.That(MesureDesArmes.Cadence(Genre(genres, "estoc")), Is.EqualTo(0.10m));
            Assert.That(MesureDesArmes.Cadence(Genre(genres, "taille")), Is.EqualTo(0.18m));
            Assert.That(MesureDesArmes.Cadence(Genre(genres, "masse")), Is.EqualTo(0.76m), "la masse n'enchaîne pas : elle attend sa récupération");
        }

        // ------------------------------- ce qui fait échouer la mesure

        [Test]
        public void UneMasseRegleeAussiViteQueLaTailleEchoue()
        {
            IReadOnlyList<GenreDArme> genres = EssaiAvec("masse", Ligne("masse", 0.08m, 0.10m, 0.22m, 2.2m, 80m, 22m, false));

            MesureDesArmes mesure = MesureDesArmes.Mesurer(genres, TemposDuJeu);

            Assert.That(mesure.Accepte, Is.False);
            Assert.That(mesure.MemesRythmes.Select(m => (m.Premier.Nom, m.Second.Nom, m.Tempo, m.Croches)),
                Is.EqualTo(new[] { ("taille", "masse", 120m, 2), ("taille", "masse", 150m, 2) }), "la paire est nommée, tempo par tempo");
            Assert.That(mesure.RythmesChangeants, Is.Empty);
            Assert.That(mesure.Dominations, Is.Empty, "la taille reste plus rapide : seule la paire au même rythme fait échouer");
        }

        [Test]
        public void UnGenreQuiEnDomineUnAutreEchoue()
        {
            // Aussi rapide que l'estoc, qui enchaîne, et au moins aussi bon partout ailleurs ; son coup entier tient deux temps.
            IReadOnlyList<GenreDArme> genres = Genres(
                Ligne("estoc", 0.04m, 0.06m, 0.09m, 3m, 12m, 6m, true),
                Ligne("taille", 0.08m, 0.10m, 0.22m, 1.8m, 60m, 10m, true),
                Ligne("fleau", 0.04m, 0.06m, 0.66m, 3m, 80m, 22m, true));

            MesureDesArmes mesure = MesureDesArmes.Mesurer(genres, TemposDuJeu);

            Assert.That(mesure.MemesRythmes, Is.Empty, "une croche, un temps, deux temps : seule la domination fait échouer");
            Assert.That(mesure.RythmesChangeants, Is.Empty);
            Assert.That(mesure.Dominations.Select(d => (d.Dominant.Nom, d.Domine.Nom)), Is.EqualTo(new[] { ("fleau", "estoc"), ("fleau", "taille") }));
            Assert.That(mesure.Accepte, Is.False);
        }

        [Test]
        public void MieuxSurUnSeulCritereSuffitADominer()
        {
            GenreDArme estoc = Genre(ButinDEssai().Genres, "estoc");
            var variantes = new Dictionary<string, string>
            {
                ["des dégâts"] = Ligne("v", 0.04m, 0.06m, 0.09m, 3m, 12m, 6.5m, true),
                ["une cadence plus courte"] = Ligne("v", 0.04m, 0.05m, 0.09m, 3m, 12m, 6m, true),
                ["une portée"] = Ligne("v", 0.04m, 0.06m, 0.09m, 3.1m, 12m, 6m, true),
                ["un demi-angle"] = Ligne("v", 0.04m, 0.06m, 0.09m, 3m, 13m, 6m, true),
            };
            foreach (KeyValuePair<string, string> variante in variantes)
            {
                GenreDArme v = Genres(variante.Value)[0];
                Assert.That(MesureDesArmes.Domine(v, estoc), Is.True, $"mieux sur {variante.Key}, aussi bon ailleurs : il domine");
                Assert.That(MesureDesArmes.Domine(estoc, v), Is.False, $"moins bon sur {variante.Key} : il ne domine pas");
            }

            GenreDArme pire = Genres(Ligne("v", 0.04m, 0.06m, 0.09m, 3.5m, 30m, 5.9m, true))[0];
            Assert.That(MesureDesArmes.Domine(pire, estoc), Is.False, "moins de dégâts : il ne domine pas, même mieux ailleurs");
        }

        [Test]
        public void ADonneesEgalesAucunGenreNeDomine()
        {
            // Mêmes dégâts, même cadence (ils enchaînent), même portée, même demi-angle : seule la récupération diffère.
            IReadOnlyList<GenreDArme> genres = Genres(
                Ligne("court", 0.04m, 0.06m, 0.09m, 3m, 12m, 6m, true),
                Ligne("long", 0.04m, 0.06m, 0.30m, 3m, 12m, 6m, true));

            MesureDesArmes mesure = MesureDesArmes.Mesurer(genres, TemposDuJeu);

            Assert.That(mesure.Dominations, Is.Empty, "dominer, c'est être meilleur sur un critère au moins");
            Assert.That(mesure.Accepte, Is.True);
        }

        [Test]
        public void UnRythmeQuiChangeDUnTempoALAutreEchoue()
        {
            // 0,24 s : une croche à 120 (0,25 s), deux à 150 (0,20 s la croche).
            IReadOnlyList<GenreDArme> genres = Genres(Ligne("hesitant", 0.04m, 0.06m, 0.14m, 2m, 30m, 8m, true));

            MesureDesArmes mesure = MesureDesArmes.Mesurer(genres, TemposDuJeu);

            Assert.That(mesure.Rythme(genres[0], 120m), Is.EqualTo(1));
            Assert.That(mesure.Rythme(genres[0], 150m), Is.EqualTo(2));
            Assert.That(mesure.RythmesChangeants.Select(g => g.Nom), Is.EqualTo(new[] { "hesitant" }));
            Assert.That(mesure.Accepte, Is.False);
            Assert.That(MesureDesArmes.Mesurer(genres, new[] { 150m }).Accepte, Is.True, "à un seul tempo, le rythme ne peut pas changer");
        }

        [Test]
        public void UneListeDeGenresVideEchoue()
        {
            MesureDesArmes mesure = MesureDesArmes.Mesurer(new GenreDArme[0], TemposDuJeu);

            Assert.That(mesure.Vide, Is.True);
            Assert.That(mesure.Accepte, Is.False, "un relevé vide ne prouve rien");
            Assert.That(mesure.MemesRythmes, Is.Empty);
            Assert.That(mesure.Dominations, Is.Empty);
        }

        [Test]
        public void DesTemposFauxSontRefuses()
        {
            IReadOnlyList<GenreDArme> genres = ButinDEssai().Genres;

            Assert.Throws<ArgumentException>(() => MesureDesArmes.Mesurer(genres, new decimal[0]), "aucun tempo");
            Assert.Throws<ArgumentException>(() => MesureDesArmes.Mesurer(genres, new[] { 120m, 0m }), "un tempo nul");
            Assert.Throws<ArgumentException>(() => MesureDesArmes.Mesurer(genres, new[] { -150m }), "un tempo négatif");
            Assert.Throws<ArgumentException>(() => MesureDesArmes.Mesurer(genres, new[] { 120m, 150m, 120m }), "un tempo donné deux fois");
            Assert.Throws<ArgumentNullException>(() => MesureDesArmes.Mesurer(null!, TemposDuJeu));
            Assert.Throws<ArgumentNullException>(() => MesureDesArmes.Mesurer(genres, null!));
            Assert.Throws<ArgumentException>(() => MesureDesArmes.Croches(0.4m, 0m));
            Assert.Throws<ArgumentException>(() => MesureDesArmes.Croches(0m, 120m));

            MesureDesArmes mesure = MesureDesArmes.Mesurer(genres, TemposDuJeu);
            Assert.Throws<ArgumentException>(() => mesure.Rythme(genres[0], 140m), "un tempo non mesuré");
            Assert.Throws<ArgumentException>(() => mesure.Rythme(Genres(Ligne("autre", 0.1m, 0.1m, 0.1m, 1m, 1m, 1m, true))[0], 120m), "un genre non mesuré");
        }
    }
}
