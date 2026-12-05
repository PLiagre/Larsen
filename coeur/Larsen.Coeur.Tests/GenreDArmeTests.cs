using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Les genres d'arme du fichier d'objets : une ligne <c>genre</c> déclare les sept données d'une attaque, dans
    /// l'ordre qu'on veut, et un objet peut nommer un genre. L'équipement rend le genre de l'objet porté qui en
    /// nomme un, ou aucun. Un fichier sans genre n'en a aucun.
    /// Le tableau « Les genres d'arme » de docs/REGLES.md dit, pour chaque genre du fichier d'essai, ses sept données et
    /// les objets qui le portent ; chaque genre est porté par un objet de départ.
    /// </summary>
    public class GenreDArmeTests
    {
        internal const string LigneDeLaTaille = "genre taille : elan 0.08 coup 0.10 recuperation 0.22 portee 1.8 demi-angle 60 degats 10 enchaine oui";
        internal const string LigneDeLaMasse = "genre masse : elan 0.26 coup 0.12 recuperation 0.38 portee 2.2 demi-angle 80 degats 22 enchaine non";

        // Deux genres et quatre objets : deux armes qui nomment chacune un genre, une arme sans genre, un talisman.
        private static readonly string Texte =
            ButinTests.TexteMinimal +
            LigneDeLaTaille + "\n" +
            LigneDeLaMasse + "\n" +
            "objet hache : arme commun couches 0 genre taille\n" +
            "objet marteau : arme rare couches 1 genre masse degats 3\n" +
            "objet baton : arme commun couches 0\n" +
            "objet jeton : talisman commun couches 0 dash 0.5\n";

        private static Objet Trouve(Butin butin, string nom) => butin.Trouver(nom) ?? throw new AssertionException($"le butin n'a pas l'objet {nom}");

        private static GenreDArme Genre(Butin butin, string nom) => butin.TrouverGenre(nom) ?? throw new AssertionException($"le butin n'a pas le genre {nom}");

        // ------------------------------- la lecture

        [Test]
        public void UnGenreSeLitAvecSesSeptDonnees()
        {
            Butin butin = Butin.Lire(Texte);

            GenreDArme taille = Genre(butin, "taille");
            Assert.That(taille.Nom, Is.EqualTo("taille"));
            Assert.That(taille.Elan, Is.EqualTo(0.08m));
            Assert.That(taille.Coup, Is.EqualTo(0.10m));
            Assert.That(taille.Recuperation, Is.EqualTo(0.22m));
            Assert.That(taille.Portee, Is.EqualTo(1.8m));
            Assert.That(taille.DemiAngle, Is.EqualTo(60m));
            Assert.That(taille.Degats, Is.EqualTo(10m));
            Assert.That(taille.Enchaine, Is.True);
            Assert.That(taille.Duree, Is.EqualTo(0.40m), "le coup entier se compte en décimal, sans arrondi");
            Assert.That(taille.Ligne, Is.EqualTo(10));

            GenreDArme masse = Genre(butin, "masse");
            Assert.That(masse.Enchaine, Is.False);
            Assert.That(masse.Duree, Is.EqualTo(0.76m));
            Assert.That(masse.Ligne, Is.EqualTo(11));

            Assert.That(butin.Genres, Is.EqualTo(new[] { taille, masse }), "les genres suivent l'ordre du fichier");
            Assert.That(butin.TrouverGenre("estoc"), Is.Null, "un genre non déclaré n'existe pas");
        }

        [Test]
        public void UnObjetNommeSonGenreAvantOuApresSonEffet()
        {
            Butin butin = Butin.Lire(Texte.Replace("genre masse degats 3", "degats 3 genre masse"));

            Objet marteau = Trouve(butin, "marteau");
            Assert.That(marteau.Genre, Is.SameAs(Genre(butin, "masse")));
            Assert.That(marteau.Effet, Is.EqualTo(TypeDEffet.Degats), "le genre ne prend pas la place de l'effet");
            Assert.That(marteau.ValeurDEffet, Is.EqualTo(3));
            Assert.That(Trouve(Butin.Lire(Texte), "marteau").Genre!.Nom, Is.EqualTo("masse"));

            Assert.That(Trouve(butin, "hache").Genre, Is.SameAs(Genre(butin, "taille")));
            Assert.That(Trouve(butin, "baton").Genre, Is.Null, "une arme peut ne nommer aucun genre");
            Assert.That(Trouve(butin, "jeton").Genre, Is.Null);
            Assert.That(butin.EmplacementDesGenres, Is.EqualTo("arme"));
        }

        [Test]
        public void LesDonneesEtLesLignesSeDonnentDansLOrdreQuOnVeut()
        {
            string melange = "genre taille : enchaine oui degats 10 demi-angle 60 portee 1.8 recuperation 0.22 coup 0.10 elan 0.08";
            string[] lignes = Texte.Replace(LigneDeLaTaille, melange).Split('\n');

            Butin butin = Butin.Lire(string.Join("\n", lignes.Reverse()));

            GenreDArme taille = Genre(butin, "taille");
            Assert.That(new[] { taille.Elan, taille.Coup, taille.Recuperation, taille.Portee, taille.DemiAngle, taille.Degats },
                Is.EqualTo(new[] { 0.08m, 0.10m, 0.22m, 1.8m, 60m, 10m }));
            Assert.That(taille.Enchaine, Is.True);
            Assert.That(Trouve(butin, "hache").Genre, Is.SameAs(taille), "un objet peut précéder le genre qu'il nomme");
            Assert.That(butin.Genres.Select(g => g.Nom), Is.EqualTo(new[] { "masse", "taille" }));
        }

        [Test]
        public void LeFormatAccepteLaMarqueDOrdreLesFinsDeLigneWindowsEtLesCommentaires()
        {
            string texte = "﻿# en tête\r\n" + Texte.Replace("\n", "   # un commentaire\r\n") + "\r\n";

            Butin butin = Butin.Lire(texte);

            Assert.That(Genre(butin, "masse").Enchaine, Is.False, "« non » se lit avant le commentaire et la fin de ligne");
            Assert.That(Genre(butin, "taille").Enchaine, Is.True);
            Assert.That(Genre(butin, "taille").Degats, Is.EqualTo(10m));
            Assert.That(Trouve(butin, "hache").Genre!.Nom, Is.EqualTo("taille"));
        }

        [Test]
        public void LesNombresSeLisentAvecUnPointQuelleQueSoitLaLangue()
        {
            CultureInfo avant = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("fr-FR");
                GenreDArme taille = Genre(Butin.Lire(Texte), "taille");
                Assert.That(taille.Portee, Is.EqualTo(1.8m));
                Assert.That(taille.Duree, Is.EqualTo(0.40m));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = avant;
            }
        }

        [Test]
        public void UnDemiAngleDeCentQuatreVingtsEstAccepte()
        {
            Butin butin = Butin.Lire(Texte.Replace("demi-angle 80", "demi-angle 180"));

            Assert.That(Genre(butin, "masse").DemiAngle, Is.EqualTo(180m), "la borne haute est comprise");
        }

        [Test]
        public void UnFichierSansGenreNEnAAucun()
        {
            Butin butin = Butin.Lire(ButinTests.TexteMinimal + "objet hache : arme commun couches 0 degats 1\n");

            Assert.That(butin.Genres, Is.Empty);
            Assert.That(butin.EmplacementDesGenres, Is.Null);
            Assert.That(Trouve(butin, "hache").Genre, Is.Null);
            Assert.That(new Equipement(butin).Genre, Is.Null);
        }

        [Test]
        public void UnGenreQuAucunObjetNeNommeEstDeclareSansEmplacement()
        {
            Butin butin = Butin.Lire(ButinTests.TexteMinimal + LigneDeLaTaille + "\nobjet hache : arme commun couches 0\n");

            Assert.That(butin.Genres.Select(g => g.Nom), Is.EqualTo(new[] { "taille" }));
            Assert.That(butin.EmplacementDesGenres, Is.Null, "aucun objet ne nomme de genre : aucun emplacement n'en porte");
        }

        // ------------------------------- l'équipement

        [Test]
        public void LEquipementRendLeGenrePorteOuAucun()
        {
            Butin butin = Butin.Lire(Texte);
            var equipement = new Equipement(butin);
            Assert.That(equipement.Genre, Is.Null, "rien porté : aucun genre");

            equipement.Equiper(Trouve(butin, "jeton"));
            Assert.That(equipement.Genre, Is.Null, "un objet d'un autre emplacement ne porte pas de genre");

            equipement.Equiper(Trouve(butin, "hache"));
            Assert.That(equipement.Genre, Is.SameAs(Genre(butin, "taille")));

            equipement.Equiper(Trouve(butin, "marteau"));
            Assert.That(equipement.Genre, Is.SameAs(Genre(butin, "masse")), "l'arme qui remplace apporte son genre");

            equipement.Equiper(Trouve(butin, "baton"));
            Assert.That(equipement.Genre, Is.Null, "une arme sans genre n'en porte aucun");

            equipement.Equiper(Trouve(butin, "hache"));
            equipement.Retirer("arme");
            Assert.That(equipement.Genre, Is.Null, "l'arme retirée emporte son genre");
        }

        // ------------------------------- le tableau des règles et le fichier d'essai

        // Une ligne du tableau des genres : le genre, ses six nombres, s'il enchaîne, et les objets qui le portent.
        private sealed class LigneDuGenre
        {
            public LigneDuGenre(string nom, decimal[] nombres, bool enchaine, IReadOnlyList<string> objets)
            {
                Nom = nom;
                Elan = nombres[0];
                Coup = nombres[1];
                Recuperation = nombres[2];
                Portee = nombres[3];
                DemiAngle = nombres[4];
                Degats = nombres[5];
                Enchaine = enchaine;
                Objets = objets;
            }

            public string Nom { get; }

            public decimal Elan { get; }

            public decimal Coup { get; }

            public decimal Recuperation { get; }

            public decimal Portee { get; }

            public decimal DemiAngle { get; }

            public decimal Degats { get; }

            public bool Enchaine { get; }

            public IReadOnlyList<string> Objets { get; }
        }

        private static Butin ButinDEssai() => Butin.LireFichier(Path.Combine(DossierDuCoeur.Racine(), "objets", "essai.txt"));

        // Le tableau de la sous-section « Les genres d'arme » de la section « Le butin », jusqu'au titre suivant. Cette
        // sous-section a deux tableaux dont la première colonne est un nom entre accents graves : celui des sept données
        // (trois colonnes) et celui des genres (neuf colonnes). Seules les lignes à neuf colonnes sont des genres.
        private static List<LigneDuGenre> TableauDesGenres(string regles)
        {
            List<string> lignes = regles.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            int section = lignes.FindIndex(l => l.TrimEnd() == "## Le butin");
            Assert.That(section, Is.GreaterThanOrEqualTo(0), "docs/REGLES.md n'a pas de section « Le butin »");
            int debut = lignes.FindIndex(section, l => l.TrimEnd() == "### Les genres d'arme");
            Assert.That(debut, Is.GreaterThan(section), "la section « Le butin » n'a pas de « Les genres d'arme »");
            int fin = lignes.FindIndex(debut + 1, l => l.StartsWith("#"));
            var tableau = new List<LigneDuGenre>();
            foreach (string ligne in lignes.Skip(debut).Take((fin < 0 ? lignes.Count : fin) - debut))
            {
                string[] colonnes = ligne.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                if (!ligne.TrimStart().StartsWith("|") || colonnes.Length != 9 || !Regex.IsMatch(colonnes[0], "^`[^`]+`$"))
                {
                    continue;
                }
                string nom = colonnes[0].Trim('`');
                var nombres = new decimal[6];
                for (int i = 0; i < nombres.Length; i++)
                {
                    Match nombre = Regex.Match(colonnes[i + 1], @"^[0-9]+([,.][0-9]+)?");
                    Assert.That(nombre.Success, $"la valeur « {colonnes[i + 1]} » de {nom} ne commence pas par un nombre");
                    nombres[i] = decimal.Parse(nombre.Value.Replace(',', '.'), CultureInfo.InvariantCulture);
                }
                Assert.That(colonnes[7], Is.EqualTo("oui").Or.EqualTo("non"), $"« {colonnes[7]} » : la colonne « enchaîne » de {nom} dit « oui » ou « non »");
                var objets = new List<string>();
                foreach (string objet in colonnes[8].Split(',').Select(o => o.Trim()))
                {
                    Assert.That(objet, Does.Match("^`[^`]+`$"), $"« {objet} » : la colonne « portée par » de {nom} liste des objets entre accents graves");
                    objets.Add(objet.Trim('`'));
                }
                tableau.Add(new LigneDuGenre(nom, nombres, colonnes[7] == "oui", objets));
            }
            return tableau;
        }

        // Les écarts entre le tableau et le butin : un genre écrit deux fois, inconnu du fichier ou absent du tableau, une
        // des sept données qui diffère, un objet porteur qui manque ou qui est en trop.
        private static List<string> Ecarts(List<LigneDuGenre> tableau, Butin butin)
        {
            var ecarts = new List<string>();
            foreach (IGrouping<string, LigneDuGenre> groupe in tableau.GroupBy(l => l.Nom).Where(g => g.Count() > 1))
            {
                ecarts.Add($"{groupe.Key} est écrit {groupe.Count()} fois dans le tableau");
            }
            foreach (LigneDuGenre ligne in tableau)
            {
                GenreDArme? genre = butin.TrouverGenre(ligne.Nom);
                if (genre == null)
                {
                    ecarts.Add($"{ligne.Nom} est dans le tableau et pas dans le fichier");
                    continue;
                }
                var donnees = new (string Nom, decimal Tableau, decimal Fichier)[]
                {
                    ("élan", ligne.Elan, genre.Elan),
                    ("coup", ligne.Coup, genre.Coup),
                    ("récupération", ligne.Recuperation, genre.Recuperation),
                    ("portée", ligne.Portee, genre.Portee),
                    ("demi-angle", ligne.DemiAngle, genre.DemiAngle),
                    ("dégâts", ligne.Degats, genre.Degats),
                };
                foreach ((string nom, decimal dansLeTableau, decimal dansLeFichier) in donnees.Where(d => d.Tableau != d.Fichier))
                {
                    ecarts.Add($"{ligne.Nom} : {nom} vaut {dansLeTableau} dans le tableau, {dansLeFichier} dans le fichier");
                }
                if (ligne.Enchaine != genre.Enchaine)
                {
                    ecarts.Add($"{ligne.Nom} : enchaîne vaut « {(ligne.Enchaine ? "oui" : "non")} » dans le tableau, « {(genre.Enchaine ? "oui" : "non")} » dans le fichier");
                }
                List<string> porteurs = butin.Objets.Where(o => o.Genre == genre).Select(o => o.Nom).ToList();
                foreach (string manquant in porteurs.Except(ligne.Objets))
                {
                    ecarts.Add($"{ligne.Nom} : {manquant} nomme ce genre dans le fichier et manque au tableau");
                }
                foreach (string enTrop in ligne.Objets.Except(porteurs))
                {
                    ecarts.Add($"{ligne.Nom} : {enTrop} est porteur dans le tableau et ne nomme pas ce genre dans le fichier");
                }
            }
            foreach (GenreDArme genre in butin.Genres.Where(g => tableau.All(l => l.Nom != g.Nom)))
            {
                ecarts.Add($"{genre.Nom} est dans le fichier et pas dans le tableau");
            }
            return ecarts;
        }

        [Test]
        public void LeTableauDesGenresEstLeFichierDEssai()
        {
            string chemin = Path.Combine(DossierDuCoeur.Racine(), "..", "docs", "REGLES.md");
            Assert.That(File.Exists(chemin), $"docs/REGLES.md est introuvable à {chemin}");

            List<LigneDuGenre> tableau = TableauDesGenres(File.ReadAllText(chemin));

            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau : le contrôle ne prouve rien");
            Assert.That(Ecarts(tableau, ButinDEssai()), Is.Empty, "le tableau de docs/REGLES.md dit autre chose que coeur/objets/essai.txt");
        }

        [Test]
        public void UnTableauDesGenresQuiDitAutreChoseQueLeFichierEstVu()
        {
            const string regles =
                "## Le butin\n\n### Les genres d'arme\n\n| donnée | unité | sens |\n|---|---|---|\n| `elan` | secondes | l'élan |\n\n" +
                "| genre | élan | coup | récupération | portée | demi-angle | dégâts | enchaîne | portée par |\n|---|---|---|---|---|---|---|---|---|\n" +
                "| `estoc` | 0,04 s | 0,06 s | 0,09 s | 3 m | 12° | 7 points | oui | `fendoir-hurlant` |\n" +
                "| `taille` | 0,08 s | 0,10 s | 0,22 s | 1,8 m | 60° | 10 points | non | `hache-rouillee`, `tambour-de-poing` |\n\n" +
                "### Le tirage\n\n| `masse` | 0,26 s | 0,12 s | 0,38 s | 2,2 m | 80° | 22 points | non | `marteau-ampli` |\n";
            Butin butin = ButinDEssai();

            List<LigneDuGenre> tableau = TableauDesGenres(regles);
            List<string> ecarts = Ecarts(tableau, butin);

            Assert.That(tableau.Select(l => l.Nom), Is.EqualTo(new[] { "estoc", "taille" }), "le tableau des données est ignoré et la lecture s'arrête au titre suivant");
            Assert.That(tableau[1].Objets, Is.EqualTo(new[] { "hache-rouillee", "tambour-de-poing" }));
            Assert.That(tableau[0].Elan, Is.EqualTo(0.04m));
            Assert.That(ecarts, Has.Some.Contain("estoc").And.Contain("dégâts").And.Contain("7"), "une donnée changée est vue");
            Assert.That(ecarts, Has.Some.Contain("estoc").And.Contain("lame-de-cable").And.Contain("manque au tableau"), "un objet porteur manquant est vu");
            Assert.That(ecarts, Has.Some.Contain("taille").And.Contain("enchaîne"), "un oui changé en non est vu");
            Assert.That(ecarts, Has.Some.Contain("tambour-de-poing").And.Contain("ne nomme pas ce genre"), "un objet en trop est vu");
            Assert.That(ecarts, Has.Some.Contain("masse").And.Contain("pas dans le tableau"), "un genre du fichier absent du tableau est vu");
            Assert.That(ecarts, Has.None.Contain("hache-rouillee"), "un objet bien placé ne produit aucun écart");
        }

        [Test]
        public void ChaqueGenreDuFichierDEssaiEstPorteParUnObjetDeDepart()
        {
            Butin butin = ButinDEssai();

            Assert.That(butin.Genres, Has.Count.GreaterThanOrEqualTo(3), "moins de trois genres : le test ne prouve rien");
            Assert.That(butin.EmplacementDesGenres, Is.EqualTo("arme"));
            foreach (GenreDArme genre in butin.Genres)
            {
                Assert.That(butin.Depart.Any(o => o.Genre == genre), $"aucun objet de départ ne nomme le genre {genre.Nom}");
            }
        }
    }
}
