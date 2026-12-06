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

            yield return Cas("connu hache-rouillee\nvaleur 2\n", 2, "« valeur »", "inconnue", "connu", "garde", "victoires", "contrainte", "lieu").SetName("LeMessageDUneCleInconnueNommeLesCinqCles");
            yield return Cas("connu hache-rouillee\nLieu orgues\n", 2, "« Lieu »", "inconnue").SetName("UneCleLieuEnMajusculeEstRefusee");

            yield return Cas("connu hache-rouillee\nlieu\n", 2, "lieu", "nom").SetName("UneLigneLieuSansNomEstRefusee");
            yield return Cas("connu hache-rouillee\nlieu   # rien\n", 2, "lieu", "nom").SetName("UneLigneLieuSansNomAvantUnCommentaireEstRefusee");
            yield return Cas("connu hache-rouillee\nlieu orgues fonderie\n", 2, "lieu", "2 lieux", "un seul nom").SetName("UneLigneLieuAvecDeuxNomsEstRefusee");
            yield return Cas("connu hache-rouillee\nlieu orgues!\n", 2, "« orgues! »", "mal écrit").SetName("UnLieuMalEcritEstRefuse");
            yield return Cas("lieu orgues\nconnu hache-rouillee\n\nlieu fonderie\n", 4, "lieu", "deux fois", "ligne 1").SetName("UnLieuDonneDeuxFoisEstRefuse");
            yield return Cas("lieu orgues\nconnu hache-rouillee\nlieu orgues\n", 3, "lieu", "deux fois", "ligne 1").SetName("LeMemeLieuDonneDeuxFoisEstRefuse");
            yield return Cas("lieu orgues\n", -1, "aucun objet connu").SetName("UnLieuSansObjetEstRefuse");

            yield return Cas("connu hache-rouillee\nvictoires\n", 2, "victoires", "valeur").SetName("UneLigneVictoiresSansValeurEstRefusee");
            yield return Cas("victoires 1 2\nconnu hache-rouillee\n", 1, "victoires", "une seule valeur").SetName("UneLigneVictoiresAvecDeuxValeursEstRefusee");
            yield return Cas("connu hache-rouillee\nvictoires deux\n", 2, "« deux »", "illisible", "victoires").SetName("DesVictoiresEnLettresSontRefusees");
            yield return Cas("connu hache-rouillee\nvictoires 1,5\n", 2, "« 1,5 »", "illisible").SetName("DesVictoiresDecimalesSontRefusees");
            yield return Cas("connu hache-rouillee\nvictoires 1.5\n", 2, "« 1.5 »", "illisible").SetName("DesVictoiresAvecUnPointSontRefusees");
            yield return Cas("connu hache-rouillee\nvictoires +2\n", 2, "« +2 »", "illisible").SetName("DesVictoiresAvecUnPlusSontRefusees");
            yield return Cas("connu hache-rouillee\nvictoires 99999999999999999999\n", 2, "illisible").SetName("DesVictoiresTropGrandesSontRefusees");
            yield return Cas("connu hache-rouillee\nvictoires -1\n", 2, "victoires", "négative").SetName("DesVictoiresNegativesSontRefusees");
            yield return Cas("connu hache-rouillee\nvictoires -99999999999999999999\n", 2, "négative").SetName("DesVictoiresTresNegativesSontRefusees");
            yield return Cas("victoires 1\nconnu hache-rouillee\n\nvictoires 2\n", 4, "victoires", "deux fois", "ligne 1").SetName("DesVictoiresDonneesDeuxFoisSontRefusees");

            yield return Cas("connu hache-rouillee\nvictoires 1\ncontrainte\n", 3, "contrainte", "nom").SetName("UneLigneContrainteSansNomEstRefusee");
            yield return Cas("connu hache-rouillee\nvictoires 1\ncontrainte coups-lourds halte-seche\n", 3, "contrainte", "un seul nom").SetName("UneLigneContrainteAvecDeuxNomsEstRefusee");
            yield return Cas("connu hache-rouillee\nvictoires 1\ncontrainte coups!lourds\n", 3, "« coups!lourds »", "mal écrite").SetName("UneContrainteMalEcriteEstRefusee");
            yield return Cas("connu hache-rouillee\nvictoires 2\ncontrainte coups-lourds\ncontrainte halte-seche\ncontrainte coups-lourds\n", 5, "« coups-lourds »", "deux fois", "ligne 3").SetName("UneContrainteDonneeDeuxFoisEstRefusee");
            yield return Cas("connu hache-rouillee\n\ncontrainte coups-lourds\ncontrainte halte-seche\n", 3, "contrainte", "victoire").SetName("UneContrainteSansVictoireEstRefusee");
            yield return Cas("connu hache-rouillee\nvictoires 0\ncontrainte coups-lourds\n", 3, "contrainte", "victoire").SetName("UneContrainteAvecZeroVictoireEstRefusee");

            yield return Cas("victoires 2\n", -1, "aucun objet connu").SetName("DesVictoiresSansObjetSontRefusees");
            yield return Cas("victoires 1\ncontrainte coups-lourds\n", -1, "aucun objet connu").SetName("UneContrainteSansObjetEstRefusee");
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

        // ------------------------------- les victoires et les contraintes

        private static readonly string[] Contraintes = { "coups-lourds", "halte-seche" };

        private static EtatDuJoueur AvecVictoires(Butin butin, int victoires, params string[] contraintes) =>
            new EtatDuJoueur(butin, butin.Depart, new Objet[0], victoires, contraintes);

        [Test]
        public void UnEtatDAvantSeRelitTelQuelSansVictoireNiContrainte()
        {
            Butin butin = ButinDEssai();
            const string avant = "connu hache-rouillee\nconnu marteau-ampli\nconnu cotte-de-fil\ngarde os-grave\n";

            EtatDuJoueur relu = EtatDuJoueur.Lire(avant, butin);

            Assert.That(relu.Victoires, Is.EqualTo(0));
            Assert.That(relu.Contraintes, Is.Empty);
            Assert.That(relu.Ecrire(), Is.EqualTo(avant));
        }

        [TestCaseSource(nameof(EtatsAEcrire))]
        public void UnEtatSansVictoireNiContrainteSEcritCommeAvant(string[] enPlus, string[] gardes)
        {
            Butin butin = ButinDEssai();
            EtatDuJoueur ancien = Etat(butin, enPlus, gardes);
            var connus = new List<Objet>(butin.Depart);
            connus.AddRange(Trouves(butin, enPlus));
            var neuf = new EtatDuJoueur(butin, connus, Trouves(butin, gardes), 0, new string[0]);

            string texte = ancien.Ecrire();

            Assert.That(neuf.Ecrire(), Is.EqualTo(texte));
            Assert.That(texte, Does.Not.Contain("victoires").And.Not.Contain("contrainte").And.Not.Contain("lieu"));
            Assert.That(EtatDuJoueur.Lire(texte, butin).Ecrire(), Is.EqualTo(texte), "un état écrit avant se relit tel quel");
            Assert.That(ancien.Victoires, Is.EqualTo(0));
            Assert.That(ancien.Contraintes, Is.Empty);
            Assert.That(ancien.Lieu, Is.Null);
            Assert.That(EtatDuJoueur.Lire(texte, butin).Lieu, Is.Null, "un état écrit avant n'a choisi aucun lieu");
            Assert.That(Noms(neuf.Repertoire), Is.EqualTo(Noms(ancien.Repertoire)));
            Assert.That(Noms(neuf.Gardes), Is.EqualTo(Noms(ancien.Gardes)));
        }

        [Test]
        public void LesClesNeuvesPortentLeurNom()
        {
            Assert.That(EtatDuJoueur.CleVictoires, Is.EqualTo("victoires"));
            Assert.That(EtatDuJoueur.CleContrainte, Is.EqualTo("contrainte"));
            Assert.That(EtatDuJoueur.CleLieu, Is.EqualTo("lieu"));
        }

        [Test]
        public void LesVictoiresEtLesContraintesSEcriventApresLesObjetsDansLOrdre()
        {
            Butin butin = ButinDEssai();
            EtatDuJoueur etat = AvecVictoires(butin, 3, "halte-seche", "coups-lourds");

            string texte = etat.Ecrire();

            string objets = EtatDuJoueur.Depart(butin).Ecrire();
            Assert.That(texte, Is.EqualTo(objets + "victoires 3\ncontrainte halte-seche\ncontrainte coups-lourds\n"));
            Assert.That(texte, Does.EndWith("\n"));
        }

        [Test]
        public void UneVictoireSansContrainteSEcritSeule()
        {
            Butin butin = ButinDEssai();

            string texte = AvecVictoires(butin, 1).Ecrire();

            Assert.That(texte, Is.EqualTo(EtatDuJoueur.Depart(butin).Ecrire() + "victoires 1\n"));
        }

        [Test]
        public void LesVictoiresEtLesContraintesSeRelisentEnAllerRetour()
        {
            Butin butin = ButinDEssai();
            EtatDuJoueur etat = Etat(butin, new[] { "os-grave" }, new[] { "marteau-ampli" });
            EtatDuJoueur avecVictoires = new EtatDuJoueur(butin, etat.Repertoire, etat.Gardes, 4, new[] { "halte-seche", "coups-lourds" });

            string texte = avecVictoires.Ecrire();
            EtatDuJoueur relu = EtatDuJoueur.Lire(texte, butin);

            Assert.That(relu.Victoires, Is.EqualTo(4));
            Assert.That(relu.Contraintes, Is.EqualTo(new[] { "halte-seche", "coups-lourds" }));
            Assert.That(Noms(relu.Repertoire), Is.EqualTo(Noms(avecVictoires.Repertoire)));
            Assert.That(Noms(relu.Gardes), Is.EqualTo(Noms(avecVictoires.Gardes)));
            Assert.That(relu.Ecrire(), Is.EqualTo(texte));
        }

        [Test]
        public void LOrdreDesLignesNeuvesEstLibreALaLectureEtLaContrainteGardeSonOrdre()
        {
            Butin butin = ButinDEssai();

            EtatDuJoueur etat = EtatDuJoueur.Lire("contrainte halte-seche\ncontrainte coups-lourds\nvictoires 2 # deux\nconnu hache-rouillee\n", butin);

            Assert.That(etat.Victoires, Is.EqualTo(2));
            Assert.That(etat.Contraintes, Is.EqualTo(new[] { "halte-seche", "coups-lourds" }));
            Assert.That(etat.Ecrire(), Is.EqualTo("connu hache-rouillee\nvictoires 2\ncontrainte halte-seche\ncontrainte coups-lourds\n"));
        }

        [Test]
        public void ZeroVictoireLueExplicitementVautZeroEtNeSeReecritPas()
        {
            Butin butin = ButinDEssai();

            EtatDuJoueur etat = EtatDuJoueur.Lire("connu hache-rouillee\nvictoires 0\n", butin);

            Assert.That(etat.Victoires, Is.EqualTo(0));
            Assert.That(etat.Ecrire(), Is.EqualTo("connu hache-rouillee\n"));
        }

        [Test]
        public void LaLectureNeJugePasLesNomsDeContrainteContreUnFichierDeRun()
        {
            Butin butin = ButinDEssai();

            EtatDuJoueur etat = EtatDuJoueur.Lire("connu hache-rouillee\nvictoires 1\ncontrainte inconnue-du-plan\n", butin);

            Assert.That(etat.Contraintes, Is.EqualTo(new[] { "inconnue-du-plan" }));
        }

        [Test]
        public void LaLectureAvecLePlanAccepteLesContraintesQuIlDeclare()
        {
            Butin butin = ButinDEssai();
            PlanDeRun plan = RunsDEssai.Plan();
            const string texte = "connu hache-rouillee\nvictoires 2\ncontrainte ennemis-endurcis\ncontrainte coups-lourds\ncontrainte halte-seche\ncontrainte vagues-pressees\n";

            EtatDuJoueur etat = EtatDuJoueur.Lire(texte, butin, plan);

            Assert.That(etat.Contraintes, Is.EqualTo(new[] { "ennemis-endurcis", "coups-lourds", "halte-seche", "vagues-pressees" }));
            Assert.That(etat.Victoires, Is.EqualTo(2));
            Assert.That(etat.Ecrire(), Is.EqualTo(EtatDuJoueur.Lire(texte, butin).Ecrire()), "le plan ne change pas ce qui est lu");
        }

        [Test]
        public void LaLectureAvecLePlanRefuseUneContrainteQuIlNeDeclarePas()
        {
            Butin butin = ButinDEssai();
            PlanDeRun plan = RunsDEssai.Plan();

            EtatRefuse refus = Assert.Throws<EtatRefuse>(() => EtatDuJoueur.Lire("connu hache-rouillee\nvictoires 1\n# la suite\ncontrainte coups-lourds\ncontrainte pluie-de-feu\n", butin, plan))!;

            Assert.That(refus.Ligne, Is.EqualTo(5), refus.Raison);
            Assert.That(refus.Raison, Does.Contain("« pluie-de-feu »").And.Contain("ne la déclare pas"));
            foreach (Contrainte declaree in plan.Contraintes)
            {
                Assert.That(refus.Raison, Does.Contain(declaree.Nom), "la raison nomme les contraintes que le plan déclare");
            }
        }

        [Test]
        public void LaLectureAvecLePlanGardeLesRefusDeLaLecture()
        {
            Butin butin = ButinDEssai();
            PlanDeRun plan = RunsDEssai.Plan();

            EtatRefuse sansVictoire = Assert.Throws<EtatRefuse>(() => EtatDuJoueur.Lire("connu hache-rouillee\ncontrainte coups-lourds\n", butin, plan))!;
            EtatRefuse faux = Assert.Throws<EtatRefuse>(() => EtatDuJoueur.Lire("connu hache-rouillee\nvictoires -1\n", butin, plan))!;

            Assert.That(sansVictoire.Ligne, Is.EqualTo(2));
            Assert.That(faux.Ligne, Is.EqualTo(2));
            Assert.Throws<ArgumentNullException>(() => EtatDuJoueur.Lire("connu hache-rouillee\n", butin, null!));
            Assert.Throws<ArgumentNullException>(() => EtatDuJoueur.Lire(null!, butin, plan));
        }

        [Test]
        public void LeConstructeurRefuseDesVictoiresNegatives()
        {
            Butin butin = ButinDEssai();

            Assert.Throws<ArgumentOutOfRangeException>(() => AvecVictoires(butin, -1));
        }

        [Test]
        public void LeConstructeurRefuseUneListeDeContraintesNulle()
        {
            Butin butin = ButinDEssai();

            Assert.Throws<ArgumentNullException>(() => new EtatDuJoueur(butin, butin.Depart, new Objet[0], 1, null!));
        }

        [Test]
        public void LeConstructeurRefuseUneContrainteNulleOuMalEcriteOuEnDouble()
        {
            Butin butin = ButinDEssai();

            Assert.Throws<ArgumentNullException>(() => AvecVictoires(butin, 1, new string[] { null! }));
            Assert.Throws<ArgumentException>(() => AvecVictoires(butin, 1, ""));
            Assert.Throws<ArgumentException>(() => AvecVictoires(butin, 1, "coups lourds"));
            Assert.Throws<ArgumentException>(() => AvecVictoires(butin, 1, "coups!lourds"));
            ArgumentException doublon = Assert.Throws<ArgumentException>(() => AvecVictoires(butin, 2, "coups-lourds", "halte-seche", "coups-lourds"))!;
            Assert.That(doublon.Message, Does.Contain("coups-lourds").And.Contain("deux fois"));
        }

        [Test]
        public void LeConstructeurRefuseUneContrainteSansVictoire()
        {
            Butin butin = ButinDEssai();

            ArgumentException refus = Assert.Throws<ArgumentException>(() => AvecVictoires(butin, 0, "coups-lourds"))!;

            Assert.That(refus.Message, Does.Contain("victoire"));
        }

        [Test]
        public void LeConstructeurAccepteDesNomsEnLettresChiffresTiretsEtTiretsBas()
        {
            Butin butin = ButinDEssai();

            EtatDuJoueur etat = AvecVictoires(butin, 1, "a", "B_2", "x-9");

            Assert.That(etat.Contraintes, Is.EqualTo(new[] { "a", "B_2", "x-9" }));
        }

        [Test]
        public void PrendreGardeRepertoireGardesEtVictoiresEtPorteLesContraintes()
        {
            Butin butin = ButinDEssai();
            var connus = new List<Objet>(butin.Depart);
            connus.AddRange(Trouves(butin, "os-grave"));
            var etat = new EtatDuJoueur(butin, connus, Trouves(butin, "marteau-ampli"), 3, new[] { "coups-lourds" });

            EtatDuJoueur pris = etat.Prendre(Contraintes);

            Assert.That(pris, Is.Not.SameAs(etat));
            Assert.That(pris.Contraintes, Is.EqualTo(Contraintes));
            Assert.That(pris.Victoires, Is.EqualTo(3));
            Assert.That(Noms(pris.Repertoire), Is.EqualTo(Noms(etat.Repertoire)));
            Assert.That(Noms(pris.Gardes), Is.EqualTo(Noms(etat.Gardes)));
            Assert.That(pris.Butin, Is.SameAs(butin));
            Assert.That(etat.Contraintes, Is.EqualTo(new[] { "coups-lourds" }), "l'état d'origine ne change pas");
        }

        [Test]
        public void PrendreUneListeVideRetireToutesLesContraintes()
        {
            Butin butin = ButinDEssai();
            EtatDuJoueur etat = AvecVictoires(butin, 2, Contraintes);

            EtatDuJoueur pris = etat.Prendre(new string[0]);

            Assert.That(pris.Contraintes, Is.Empty);
            Assert.That(pris.Victoires, Is.EqualTo(2));
            Assert.That(pris.Ecrire(), Is.EqualTo(EtatDuJoueur.Depart(butin).Ecrire() + "victoires 2\n"));
        }

        [Test]
        public void PrendreRefuseCommeLeConstructeur()
        {
            Butin butin = ButinDEssai();
            EtatDuJoueur avecVictoires = AvecVictoires(butin, 1);
            EtatDuJoueur sansVictoire = EtatDuJoueur.Depart(butin);

            Assert.Throws<ArgumentNullException>(() => avecVictoires.Prendre(null!));
            Assert.Throws<ArgumentNullException>(() => avecVictoires.Prendre(new string[] { null! }));
            Assert.Throws<ArgumentException>(() => avecVictoires.Prendre(new[] { "coups lourds" }));
            Assert.Throws<ArgumentException>(() => avecVictoires.Prendre(new[] { "" }));
            Assert.Throws<ArgumentException>(() => avecVictoires.Prendre(new[] { "coups-lourds", "coups-lourds" }));
            ArgumentException sans = Assert.Throws<ArgumentException>(() => sansVictoire.Prendre(new[] { "coups-lourds" }))!;
            Assert.That(sans.Message, Does.Contain("victoire"));
            Assert.That(sansVictoire.Prendre(new string[0]).Contraintes, Is.Empty, "sans victoire, une liste vide passe");
        }

        // ------------------------------- le lieu choisi

        private static string CheminDeLaRunALieux => Path.Combine(DossierDuCoeur.Racine(), "runs", "essai-lieux.txt");

        [Test]
        public void LeLieuChoisiSEcritApresLesContraintesEtSeRelitALIdentique()
        {
            Butin butin = ButinDEssai();
            EtatDuJoueur etat = AvecVictoires(butin, 2, "halte-seche").ChoisirLeLieu("orgues");

            string texte = etat.Ecrire();
            EtatDuJoueur relu = EtatDuJoueur.Lire(texte, butin);

            Assert.That(texte, Is.EqualTo(EtatDuJoueur.Depart(butin).Ecrire() + "victoires 2\ncontrainte halte-seche\nlieu orgues\n"));
            Assert.That(relu.Lieu, Is.EqualTo("orgues"));
            Assert.That(relu.Victoires, Is.EqualTo(2));
            Assert.That(relu.Contraintes, Is.EqualTo(new[] { "halte-seche" }));
            Assert.That(relu.Ecrire(), Is.EqualTo(texte), "l'état se réécrit à l'identique");
        }

        [Test]
        public void UnLieuSansVictoireNiContrainteSEcritSeulApresLesObjets()
        {
            Butin butin = ButinDEssai();

            EtatDuJoueur etat = EtatDuJoueur.Depart(butin).ChoisirLeLieu("fonderie");

            Assert.That(etat.Ecrire(), Is.EqualTo(EtatDuJoueur.Depart(butin).Ecrire() + "lieu fonderie\n"), "choisir un lieu ne demande aucune victoire");
            Assert.That(EtatDuJoueur.Lire("lieu orgues\n# en tête\nconnu hache-rouillee\n", butin).Ecrire(), Is.EqualTo("connu hache-rouillee\nlieu orgues\n"),
                "la ligne lieu se lit à n'importe quelle place et s'écrit à la fin");
        }

        [Test]
        public void ChoisirLeLieuGardeToutLeResteEtNullRetireLeChoix()
        {
            Butin butin = ButinDEssai();
            var connus = new List<Objet>(butin.Depart);
            connus.AddRange(Trouves(butin, "os-grave"));
            var etat = new EtatDuJoueur(butin, connus, Trouves(butin, "marteau-ampli"), 3, new[] { "coups-lourds" });

            EtatDuJoueur choisi = etat.ChoisirLeLieu("orgues");

            Assert.That(choisi, Is.Not.SameAs(etat));
            Assert.That(choisi.Lieu, Is.EqualTo("orgues"));
            Assert.That(choisi.Victoires, Is.EqualTo(3));
            Assert.That(choisi.Contraintes, Is.EqualTo(new[] { "coups-lourds" }));
            Assert.That(Noms(choisi.Repertoire), Is.EqualTo(Noms(etat.Repertoire)));
            Assert.That(Noms(choisi.Gardes), Is.EqualTo(Noms(etat.Gardes)));
            Assert.That(etat.Lieu, Is.Null, "l'état d'origine ne change pas");
            Assert.That(choisi.ChoisirLeLieu(null).Lieu, Is.Null);
            Assert.That(choisi.ChoisirLeLieu(null).Ecrire(), Is.EqualTo(etat.Ecrire()), "sans lieu, l'état s'écrit comme avant");
        }

        [Test]
        public void PrendreGardeLeLieuChoisi()
        {
            Butin butin = ButinDEssai();
            EtatDuJoueur etat = AvecVictoires(butin, 2).ChoisirLeLieu("orgues");

            Assert.That(etat.Prendre(Contraintes).Lieu, Is.EqualTo("orgues"));
            Assert.That(etat.Prendre(new string[0]).Lieu, Is.EqualTo("orgues"));
        }

        [Test]
        public void LeConstructeurRefuseUnLieuMalEcrit()
        {
            Butin butin = ButinDEssai();

            Assert.Throws<ArgumentException>(() => new EtatDuJoueur(butin, butin.Depart, new Objet[0], 0, new string[0], ""));
            Assert.Throws<ArgumentException>(() => new EtatDuJoueur(butin, butin.Depart, new Objet[0], 0, new string[0], "les orgues"));
            Assert.Throws<ArgumentException>(() => EtatDuJoueur.Depart(butin).ChoisirLeLieu("orgues!"));
            Assert.That(new EtatDuJoueur(butin, butin.Depart, new Objet[0], 0, new string[0], null).Lieu, Is.Null);
        }

        [Test]
        public void LaLectureSansPlanNeJugePasLeLieu()
        {
            Butin butin = ButinDEssai();

            Assert.That(EtatDuJoueur.Lire("connu hache-rouillee\nlieu nulle-part\n", butin).Lieu, Is.EqualTo("nulle-part"));
        }

        [Test]
        public void LaLectureAvecLePlanAccepteSesLieux()
        {
            Butin butin = ButinDEssai();
            PlanDeRun plan = PlanDeRun.LireFichier(CheminDeLaRunALieux);

            foreach (LieuDeRun lieu in plan.Lieux)
            {
                string texte = $"connu hache-rouillee\nlieu {lieu.Nom}\n";
                EtatDuJoueur etat = EtatDuJoueur.Lire(texte, butin, plan);
                Assert.That(etat.Lieu, Is.EqualTo(lieu.Nom));
                Assert.That(etat.Ecrire(), Is.EqualTo(texte));
            }
            Assert.That(plan.Lieux, Has.Count.EqualTo(2), "deux lieux lus : le contrôle a porté");
        }

        [Test]
        public void LaLectureAvecLePlanRefuseUnLieuQuIlNeDeclarePas()
        {
            Butin butin = ButinDEssai();
            PlanDeRun plan = PlanDeRun.LireFichier(CheminDeLaRunALieux);

            EtatRefuse refus = Assert.Throws<EtatRefuse>(() => EtatDuJoueur.Lire("connu hache-rouillee\n# le lieu\nlieu cathedrale\n", butin, plan))!;

            Assert.That(refus.Ligne, Is.EqualTo(3), refus.Raison);
            Assert.That(refus.Raison, Does.Contain("« cathedrale »").And.Contain("ne le déclare pas").And.Contain("fonderie").And.Contain("orgues"));
        }

        [Test]
        public void LaLectureAvecUnPlanSansLieuRefuseToutLieu()
        {
            Butin butin = ButinDEssai();
            PlanDeRun plan = RunsDEssai.Plan();

            EtatRefuse refus = Assert.Throws<EtatRefuse>(() => EtatDuJoueur.Lire("connu hache-rouillee\nlieu fonderie\n", butin, plan))!;

            Assert.That(refus.Ligne, Is.EqualTo(2), refus.Raison);
            Assert.That(refus.Raison, Does.Contain("« fonderie »").And.Contain("n'en déclare aucun"));
            Assert.That(EtatDuJoueur.Lire("connu hache-rouillee\n", butin, plan).Lieu, Is.Null, "sans ligne lieu, l'état se lit avec un plan sans lieu");
        }

        // ------------------------------- l'état que laisse une run

        // Le fichier de run d'essai sans sa ligne `boss` : la run finit après sa dernière série.
        private static PlanDeRun PlanSansBoss() => PlanDeRun.Lire(RunsDEssai.TexteSans(RunsDEssai.CheminDeLaRun, PlanDeRun.CleBoss));

        [Test]
        public void LeBossVaincuAjouteUneVictoireEtLesContraintesPrisesPassentALEtatSuivant()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            int vaincus = 0;
            for (ulong graine = 1; graine <= 5; graine++)
            {
                EtatDuJoueur depart = AvecVictoires(butin, 2, Contraintes);
                Run run = RunsDEssai.Jouer(plan, butin, graine, depart);
                Assert.That(run.Recit.BossVaincu, Is.True, $"graine {graine} : le joueur simulé sans chute bat toujours le boss");
                EtatDuJoueur suivant = run.EtatSuivant;
                Assert.That(suivant.Victoires, Is.EqualTo(3), $"graine {graine}");
                Assert.That(suivant.Contraintes, Is.EqualTo(Contraintes), $"graine {graine} : les contraintes prises ne restent pas");
                vaincus++;

                // Sans victoire au départ, le premier boss vaincu donne la première.
                Run premiere = RunsDEssai.Jouer(plan, butin, graine, EtatDuJoueur.Depart(butin));
                Assert.That(premiere.EtatSuivant.Victoires, Is.EqualTo(1), $"graine {graine}");
                Assert.That(premiere.EtatSuivant.Contraintes, Is.Empty, $"graine {graine}");
            }
            Assert.That(vaincus, Is.EqualTo(5));
        }

        [Test]
        public void LaMortNAjouteAucuneVictoireNiUneFinSansBoss()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            EtatDuJoueur depart = AvecVictoires(butin, 2, Contraintes);

            var enSalle = new Run(plan, butin, 1, depart);
            enSalle.Mourir();
            Assert.That(enSalle.EtatSuivant.Victoires, Is.EqualTo(2), "la mort en salle ajoute une victoire");
            Assert.That(enSalle.EtatSuivant.Contraintes, Is.EqualTo(Contraintes), "la mort fait perdre les contraintes prises");

            // Au boss : chaque salle nettoyée, la première porte prise, puis le héros tombe face au boss.
            var auBoss = new Run(plan, butin, 1, depart);
            while (auBoss.Etat != EtatDeRun.AuBoss)
            {
                if (auBoss.Etat == EtatDeRun.EnSalle)
                {
                    auBoss.Nettoyer();
                }
                else
                {
                    auBoss.Prendre(0);
                }
            }
            auBoss.Mourir();
            Assert.That(auBoss.Recit.BossVaincu, Is.False);
            Assert.That(auBoss.EtatSuivant.Victoires, Is.EqualTo(2), "la mort au boss ajoute une victoire");

            PlanDeRun sansBoss = PlanSansBoss();
            Run finie = RunsDEssai.Jouer(sansBoss, butin, 1, depart);
            Assert.That(finie.Etat, Is.EqualTo(EtatDeRun.Finie));
            Assert.That(finie.EtatSuivant.Victoires, Is.EqualTo(2), "une fin sans boss ajoute une victoire");
            Assert.That(finie.EtatSuivant.Contraintes, Is.EqualTo(Contraintes));
        }
}
}
