using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// L'état d'un joueur entre deux runs : un répertoire et des objets gardés, écrits et relus comme un texte.
    /// Un texte faux est refusé avec sa raison et sa ligne, un appel faux du code est refusé par le constructeur ;
    /// rien n'est corrigé en silence. Le butin vient du fichier d'essai, jamais du code.
    /// </summary>
    public class EtatDuJoueurTests
    {
        private static string CheminDuButinDEssai => Path.Combine(DossierDuCoeur.Racine(), "objets", "essai.txt");

        private static Butin ButinDEssai() => Butin.LireFichier(CheminDuButinDEssai);

        private static Objet Trouve(Butin butin, string nom) => butin.Trouver(nom) ?? throw new AssertionException($"le fichier d'essai n'a pas l'objet {nom}");

        private static Objet[] Trouves(Butin butin, params string[] noms) => noms.Select(nom => Trouve(butin, nom)).ToArray();

        private static string[] Noms(IEnumerable<Objet> objets) => objets.Select(o => o.Nom).ToArray();

        private static EtatRefuse Refus(string texte, Butin butin) => Assert.Throws<EtatRefuse>(() => EtatDuJoueur.Lire(texte, butin))!;

        private static IEnumerable<TestCaseData> EtatsAEcrire()
        {
            yield return new TestCaseData(new string[0], new string[0]).SetName("LeDepart");
            yield return new TestCaseData(new[] { "tambour-de-poing", "os-grave" }, new string[0]).SetName("UnEtatGrandi");
            yield return new TestCaseData(new string[0], new[] { "marteau-ampli" }).SetName("UnEtatAvecUnGarde");
            yield return new TestCaseData(new[] { "os-grave", "lame-de-cable" }, new[] { "hache-rouillee", "os-grave", "cotte-de-fil" }).SetName("UnEtatGrandiEtGarde");
        }

        // Le départ du butin, plus les objets `en_plus`, avec ces `gardes`.
        private static EtatDuJoueur Etat(Butin butin, string[] enPlus, string[] gardes)
        {
            var connus = new List<Objet>(butin.Depart);
            connus.AddRange(Trouves(butin, enPlus));
            return new EtatDuJoueur(butin, connus, Trouves(butin, gardes));
        }

        // ------------------------------- écrire puis relire

        [TestCaseSource(nameof(EtatsAEcrire))]
        public void EcrirePuisRelireDonneLeMemeEtat(string[] enPlus, string[] gardes)
        {
            Butin butin = ButinDEssai();
            EtatDuJoueur etat = Etat(butin, enPlus, gardes);

            string texte = etat.Ecrire();
            EtatDuJoueur relu = EtatDuJoueur.Lire(texte, butin);

            Assert.That(Noms(relu.Repertoire), Is.EqualTo(Noms(etat.Repertoire)));
            Assert.That(Noms(relu.Gardes), Is.EqualTo(Noms(etat.Gardes)));
            Assert.That(relu.Ecrire(), Is.EqualTo(texte));
            Assert.That(relu.Repertoire.Count, Is.EqualTo(9 + enPlus.Length), "le répertoire relu n'a pas la taille de l'état écrit");
            Assert.That(relu.Gardes.Count, Is.EqualTo(gardes.Length));
        }

        [Test]
        public void SeRelitAvecUneSecondeLectureDuFichierDObjets()
        {
            Butin butin = ButinDEssai();
            Butin autre = ButinDEssai();
            EtatDuJoueur etat = Etat(butin, new[] { "tambour-de-poing", "os-grave" }, new[] { "marteau-ampli" });

            EtatDuJoueur relu = EtatDuJoueur.Lire(etat.Ecrire(), autre);

            Assert.That(Noms(relu.Repertoire), Is.EqualTo(Noms(etat.Repertoire)));
            Assert.That(Noms(relu.Gardes), Is.EqualTo(Noms(etat.Gardes)));
            Assert.That(relu.Butin, Is.SameAs(autre));
            Assert.That(relu.Repertoire[0], Is.SameAs(autre.Trouver(relu.Repertoire[0].Nom)), "les objets relus viennent du butin donné");
        }

        [Test]
        public void LeDepartSEcritUneLigneConnuParObjetDeDepart()
        {
            Butin butin = ButinDEssai();

            string texte = EtatDuJoueur.Depart(butin).Ecrire();

            Assert.That(texte, Is.EqualTo(string.Concat(butin.Depart.Select(o => $"connu {o.Nom}\n"))));
            Assert.That(texte, Does.EndWith("\n"));
            Assert.That(texte, Does.Not.Contain("garde"));
        }

        [Test]
        public void UnObjetGardeSEcritGardeEtLesAutresConnu()
        {
            Butin butin = ButinDEssai();
            EtatDuJoueur etat = Etat(butin, new[] { "os-grave" }, new[] { "marteau-ampli" });

            string[] lignes = etat.Ecrire().Split('\n');

            Assert.That(lignes, Does.Contain("garde marteau-ampli"));
            Assert.That(lignes, Does.Contain("connu os-grave"));
            Assert.That(lignes, Does.Contain("connu hache-rouillee"));
            Assert.That(lignes, Does.Not.Contain("connu marteau-ampli"), "un gardé n'est écrit qu'une fois");
            Assert.That(lignes.Count(l => l.StartsWith("garde ")), Is.EqualTo(1));
            Assert.That(lignes, Has.Length.EqualTo(11), "dix objets connus, une ligne chacun, puis le saut de ligne final");
        }

        [Test]
        public void LEcritureSuitLOrdreDuButin()
        {
            Butin butin = ButinDEssai();
            var hasard = Trouves(butin, "os-grave", "tambour-de-poing").Concat(butin.Depart.Reverse());
            EtatDuJoueur etat = new EtatDuJoueur(butin, hasard, Trouves(butin, "cuirasse-a-rivets", "hache-rouillee"));

            Assert.That(Noms(etat.Repertoire), Is.EqualTo(Noms(butin.Objets.Where(o => hasard.Contains(o)))));
            Assert.That(Noms(etat.Gardes), Is.EqualTo(new[] { "hache-rouillee", "cuirasse-a-rivets" }));
        }

        // ------------------------------- le départ

        [Test]
        public void LeDepartVautLeDepartDuButinSansGarde()
        {
            Butin butin = ButinDEssai();

            EtatDuJoueur etat = EtatDuJoueur.Depart(butin);

            Assert.That(etat.Repertoire, Has.Count.EqualTo(9));
            Assert.That(Noms(etat.Repertoire), Is.EqualTo(Noms(butin.Depart)));
            Assert.That(etat.Gardes, Is.Empty);
            Assert.That(etat.Butin, Is.SameAs(butin));
        }

        [Test]
        public void LeDepartSansLigneDepartVautToutLeButin()
        {
            Butin butin = Butin.Lire(ButinTests.TexteMinimal + "objet a : arme commun couches 0\nobjet b : armure rare couches 1\n");

            EtatDuJoueur etat = EtatDuJoueur.Depart(butin);

            Assert.That(Noms(etat.Repertoire), Is.EqualTo(new[] { "a", "b" }));
            Assert.That(etat.Gardes, Is.Empty);
        }

        [Test]
        public void ConnaitSeJugeParIdentite()
        {
            Butin butin = ButinDEssai();
            Butin autre = ButinDEssai();
            EtatDuJoueur etat = EtatDuJoueur.Depart(butin);

            Assert.That(etat.Connait(Trouve(butin, "hache-rouillee")), Is.True);
            Assert.That(etat.Connait(Trouve(butin, "os-grave")), Is.False);
            Assert.That(etat.Connait(Trouve(autre, "hache-rouillee")), Is.False, "un objet du même nom, d'une autre lecture, n'est pas le même objet");
        }

        // ------------------------------- le format

        [Test]
        public void LeFormatAccepteLaMarqueDOrdreLesFinsDeLigneWindowsLesCommentairesEtLesLignesVides()
        {
            Butin butin = ButinDEssai();
            string texte = "﻿# en tête\r\nconnu os-grave   # un commentaire\r\n\r\n   \r\ngarde hache-rouillee\r\n# la fin";

            EtatDuJoueur etat = EtatDuJoueur.Lire(texte, butin);

            Assert.That(Noms(etat.Repertoire), Is.EqualTo(new[] { "hache-rouillee", "os-grave" }));
            Assert.That(Noms(etat.Gardes), Is.EqualTo(new[] { "hache-rouillee" }));
        }

        [Test]
        public void LOrdreDesLignesEstLibreEtLeResultatSuitLOrdreDuButin()
        {
            Butin butin = ButinDEssai();

            EtatDuJoueur etat = EtatDuJoueur.Lire("connu os-grave\ngarde marteau-ampli\nconnu hache-rouillee\ngarde cotte-de-fil\n", butin);

            Assert.That(Noms(etat.Repertoire), Is.EqualTo(new[] { "hache-rouillee", "marteau-ampli", "cotte-de-fil", "os-grave" }));
            Assert.That(Noms(etat.Gardes), Is.EqualTo(new[] { "marteau-ampli", "cotte-de-fil" }));
        }

        [Test]
        public void UnGardeSansConnuRendLObjetConnu()
        {
            Butin butin = ButinDEssai();

            EtatDuJoueur etat = EtatDuJoueur.Lire("garde os-grave\n", butin);

            Assert.That(etat.Connait(Trouve(butin, "os-grave")), Is.True);
            Assert.That(Noms(etat.Repertoire), Is.EqualTo(new[] { "os-grave" }));
            Assert.That(Noms(etat.Gardes), Is.EqualTo(new[] { "os-grave" }));
        }

        [Test]
        public void UnTexteNulEstUneFauteDeLAppelant()
        {
            Assert.Throws<ArgumentNullException>(() => EtatDuJoueur.Lire(null!, ButinDEssai()));
        }

        // ------------------------------- les refus de texte

        private static TestCaseData Cas(string texte, int ligne, params string[] mots) => new TestCaseData(texte, ligne, mots);

        private static IEnumerable<TestCaseData> TextesFaux()
        {
            yield return Cas("", -1, "vide").SetName("UnTexteVideEstRefuse");
            yield return Cas("  \r\n\n   \n", -1, "vide").SetName("UnTexteDeBlancsEstRefuse");
            yield return Cas("# rien que des commentaires\n# et encore\n", -1, "vide").SetName("UnTexteDeCommentairesEstRefuse");

            yield return Cas("connu hache-rouillee\nfaux os-grave\n", 2, "« faux »", "inconnue", "connu", "garde").SetName("UneCleInconnueEstRefusee");
            yield return Cas("# en tête\n\nConnu hache-rouillee\n", 3, "« Connu »", "inconnue", "connu", "garde").SetName("UneCleEnMajusculeEstRefusee");

            yield return Cas("connu hache-rouillee\nconnu\n", 2, "connu", "nom").SetName("UneLigneConnuSansNomEstRefusee");
            yield return Cas("garde   # rien\n", 1, "garde", "nom").SetName("UneLigneGardeSansNomEstRefusee");

            yield return Cas("connu hache-rouillee os-grave\n", 1, "connu", "un seul nom").SetName("UneLigneConnuAvecDeuxNomsEstRefusee");
            yield return Cas("connu hache-rouillee\ngarde os-grave marteau-ampli lame-de-cable\n", 2, "garde", "un seul nom").SetName("UneLigneGardeAvecPlusieursNomsEstRefusee");

            yield return Cas("connu hache-rouillee\nconnu epee-fantome\n", 2, "« epee-fantome »", "inconnu").SetName("UnNomConnuInconnuDuButinEstRefuse");
            yield return Cas("garde epee-fantome\n", 1, "« epee-fantome »", "inconnu").SetName("UnNomGardeInconnuDuButinEstRefuse");
            yield return Cas("connu Hache-Rouillee\n", 1, "« Hache-Rouillee »", "inconnu").SetName("UnNomEnMajusculeEstInconnu");

            yield return Cas("connu hache-rouillee\nconnu os-grave\nconnu hache-rouillee\n", 3, "« hache-rouillee »", "deux fois", "ligne 1").SetName("UnNomDonneDeuxFoisParDeuxConnuEstRefuse");
            yield return Cas("garde hache-rouillee\nconnu os-grave\ngarde hache-rouillee\n", 3, "« hache-rouillee »", "deux fois", "ligne 1").SetName("UnNomDonneDeuxFoisParDeuxGardeEstRefuse");
            yield return Cas("connu os-grave\n\ngarde os-grave\n", 3, "« os-grave »", "deux fois", "ligne 1").SetName("UnNomDonneParConnuPuisGardeEstRefuse");
            yield return Cas("garde os-grave\nconnu os-grave\n", 2, "« os-grave »", "deux fois", "ligne 1").SetName("UnNomDonneParGardePuisConnuEstRefuse");

            yield return Cas("connu os-grave\ngarde hache-rouillee\n# deux gardes\ngarde fendoir-hurlant\n", 4, "arme", "hache-rouillee", "fendoir-hurlant", "ligne 2").SetName("DeuxGardesDuMemeEmplacementSontRefuses");
            yield return Cas("garde os-grave\ngarde marteau-ampli\ngarde lame-de-cable\n", 3, "arme", "marteau-ampli", "lame-de-cable", "ligne 2").SetName("DeuxGardesDuMemeEmplacementApresUnAutreSontRefuses");
        }

        [TestCaseSource(nameof(TextesFaux))]
        public void UnTexteFauxEstRefuseAvecSaRaisonEtSaLigne(string texte, int ligne, string[] mots)
        {
            EtatRefuse refus = Refus(texte, ButinDEssai());

            foreach (string mot in mots)
            {
                Assert.That(refus.Raison, Does.Contain(mot), $"la raison « {refus.Raison} » ne dit pas « {mot} »");
            }
            Assert.That(refus.Ligne, Is.EqualTo(ligne), refus.Raison);
        }

        [Test]
        public void LeMessageDitLaLigneEtLaRaison()
        {
            EtatRefuse refus = Refus("connu hache-rouillee\nconnu epee-fantome\n", ButinDEssai());

            Assert.That(refus.Message, Does.Contain("état refusé, ligne 2").And.Contain(refus.Raison));
            Assert.That(Refus("", ButinDEssai()).Message, Does.StartWith("état refusé : "));
        }

        // ------------------------------- les refus du constructeur

        [Test]
        public void LeConstructeurRefuseUnNul()
        {
            Butin butin = ButinDEssai();

            Assert.Throws<ArgumentNullException>(() => new EtatDuJoueur(null!, butin.Depart, new Objet[0]));
            Assert.Throws<ArgumentNullException>(() => new EtatDuJoueur(butin, null!, new Objet[0]));
            Assert.Throws<ArgumentNullException>(() => new EtatDuJoueur(butin, butin.Depart, null!));
            Assert.Throws<ArgumentNullException>(() => new EtatDuJoueur(butin, new Objet[] { null! }, new Objet[0]));
            Assert.Throws<ArgumentNullException>(() => new EtatDuJoueur(butin, butin.Depart, new Objet[] { null! }));
        }

        [Test]
        public void LeConstructeurRefuseUnObjetDUnAutreButin()
        {
            Butin butin = ButinDEssai();
            Butin autre = ButinDEssai();

            ArgumentException refus = Assert.Throws<ArgumentException>(() => new EtatDuJoueur(butin, new[] { Trouve(autre, "hache-rouillee") }, new Objet[0]))!;
            Assert.That(refus.Message, Does.Contain("hache-rouillee").And.Contain("ne vient pas du butin"));

            Assert.Throws<ArgumentException>(() => new EtatDuJoueur(butin, butin.Depart, new[] { Trouve(autre, "hache-rouillee") }));
        }

        [Test]
        public void LeConstructeurRefuseUnRepertoireVide()
        {
            Butin butin = ButinDEssai();

            ArgumentException refus = Assert.Throws<ArgumentException>(() => new EtatDuJoueur(butin, new Objet[0], new Objet[0]))!;

            Assert.That(refus.Message, Does.Contain("répertoire").And.Contain("vide"));
        }

        [Test]
        public void LeConstructeurRefuseUnGardeInconnu()
        {
            Butin butin = ButinDEssai();

            ArgumentException refus = Assert.Throws<ArgumentException>(() => new EtatDuJoueur(butin, butin.Depart, Trouves(butin, "os-grave")))!;

            Assert.That(refus.Message, Does.Contain("os-grave").And.Contain("répertoire"));
        }

        [Test]
        public void LeConstructeurRefuseDeuxGardesDuMemeEmplacement()
        {
            Butin butin = ButinDEssai();

            ArgumentException refus = Assert.Throws<ArgumentException>(() => new EtatDuJoueur(butin, butin.Depart, Trouves(butin, "hache-rouillee", "marteau-ampli")))!;

            Assert.That(refus.Message, Does.Contain("arme").And.Contain("hache-rouillee").And.Contain("marteau-ampli"));
        }

        [Test]
        public void LeConstructeurRefuseUnObjetEnDouble()
        {
            Butin butin = ButinDEssai();
            Objet hache = Trouve(butin, "hache-rouillee");

            ArgumentException dansLeRepertoire = Assert.Throws<ArgumentException>(() => new EtatDuJoueur(butin, new[] { hache, hache }, new Objet[0]))!;
            ArgumentException dansLesGardes = Assert.Throws<ArgumentException>(() => new EtatDuJoueur(butin, butin.Depart, new[] { hache, hache }))!;

            Assert.That(dansLeRepertoire.Message, Does.Contain("hache-rouillee").And.Contain("deux fois"));
            Assert.That(dansLesGardes.Message, Does.Contain("hache-rouillee").And.Contain("deux fois"));
        }

        [Test]
        public void LeConstructeurRangeLesListesDansLOrdreDuButin()
        {
            Butin butin = ButinDEssai();
            Objet[] renverse = butin.Depart.Reverse().ToArray();

            var etat = new EtatDuJoueur(butin, renverse, Trouves(butin, "crane-a-lampes", "hache-rouillee"));

            Assert.That(Noms(etat.Repertoire), Is.EqualTo(Noms(butin.Depart)));
            Assert.That(Noms(etat.Gardes), Is.EqualTo(new[] { "hache-rouillee", "crane-a-lampes" }));
        }
    }
}
