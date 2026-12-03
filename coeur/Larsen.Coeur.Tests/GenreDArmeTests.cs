using System.Globalization;
using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Les genres d'arme du fichier d'objets : une ligne <c>genre</c> déclare les sept données d'une attaque, dans
    /// l'ordre qu'on veut, et un objet peut nommer un genre. L'équipement rend le genre de l'objet porté qui en
    /// nomme un, ou aucun. Un fichier sans genre n'en a aucun.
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
    }
}
