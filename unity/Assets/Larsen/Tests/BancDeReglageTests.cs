using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le banc de réglage, ses chiffres et son fichier, sans scène : une liste de lignes sur des copies des réglages livrés du
    // héros et du pillard, aux bornes tirées des chiffres livrés. Chaque ligne nomme un champ qui existe, avec un pas et des
    // bornes sous le plafond de sa donnée ; un chiffre poussé au-delà de sa borne y reste ; le fichier écrit puis relu rend
    // les mêmes chiffres, ne porte que ceux qui diffèrent du livré, et ce qu'il porte d'illisible est dit et ignoré. Une
    // liste vide, un champ inconnu et un plafond dépassé sont vus. La liste livrée, elle, se charge sans faute, nomme chacun
    // de ses 59 champs dans l'ordre de l'écran, sur l'un des trois réglages livrés (le héros, le pillard, la salle), ne
    // montre ni dégâts ni vie, et son tableau de docs/REGLES.md dit ce que l'asset dit.
    public class BancDeReglageTests
    {
        const string CHEMIN_DU_BANC = "Assets/Larsen/Ecrans/ReglagesDuBanc.asset";
        const string CHEMIN_DES_REGLES = "docs/REGLES.md";
        const string NOM_DU_HEROS = "ReglagesDuHeros";
        const string NOM_DE_L_ENNEMI = "ReglagesDeLEnnemi";
        const string NOM_DE_LA_SALLE = "ReglagesDeLaSalle";
        // Le chiffre entier de la salle que le banc ne montre pas : un champ entier n'est pas un chiffre du banc.
        const string CHAMP_ENTIER_DE_LA_SALLE = "tempsDApparitionDeLaRecompense";
        // Les lignes que la liste livrée porte après les quarante-six du héros et du pillard : le recul des coups, la perte
        // d'élan, la traînée et les éclats, le ralenti et la caméra, puis la durée, la montée et la taille des chiffres des
        // dégâts.
        const int LIGNES_DU_COUP_ET_DE_LA_SALLE = 10;
        const int LIGNES_DES_CHIFFRES = 3;
        const int LIGNES_APRES_LE_HEROS_ET_LE_PILLARD = LIGNES_DU_COUP_ET_DE_LA_SALLE + LIGNES_DES_CHIFFRES;
        // Les bornes des lignes d'essai, en part du chiffre livré.
        const float PART_DU_MINIMUM = 0.5f;
        const float PART_DU_MAXIMUM = 2f;
        // Le pas des lignes d'essai, en part du chiffre livré.
        const float PART_DU_PAS = 0.1f;
        // Assez de crans pour sortir de n'importe quelle borne.
        const int TROP_DE_CRANS = 1000;

        ReglagesDuHeros heros;
        ReglagesDeLEnnemi ennemi;
        ReglagesDeLaSalle salle;
        ReglagesDuBanc banc;
        string fichier;

        [SetUp]
        public void Preparer()
        {
            heros = HerosTests.ReglageLivre();
            heros.name = NOM_DU_HEROS;
            salle = SalleEnSceneTests.ReglagesLivres();
            salle.name = NOM_DE_LA_SALLE;
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE);
            Assert.That(livre, Is.Not.Null, "le réglage du pillard n'est pas à " + EnnemiTests.CHEMIN_DU_REGLAGE);
            ennemi = Object.Instantiate(livre);
            ennemi.name = NOM_DE_L_ENNEMI;
            banc = ScriptableObject.CreateInstance<ReglagesDuBanc>();
            banc.allume = true;
            banc.lignes = new[]
            {
                Ligne(heros, "dureeDuDash"),
                Ligne(heros, "suiteDeLAttaque[2].elan"),
                Ligne(heros, "coupDeDash.impact.arret", "arretSurImageMaximal"),
                Ligne(heros, "fenetreDeLAppuiGarde", "fenetreMaximaleDeLAppuiGarde"),
                Ligne(ennemi, "distanceDuRecul"),
            };
            fichier = Path.Combine(Path.GetTempPath(), "larsen-banc-" + Guid.NewGuid().ToString("N") + ".txt");
        }

        [TearDown]
        public void Ranger()
        {
            Object.DestroyImmediate(heros);
            Object.DestroyImmediate(ennemi);
            Object.DestroyImmediate(salle);
            Object.DestroyImmediate(banc);
            if (File.Exists(fichier)) File.Delete(fichier);
        }

        // Une ligne sur le champ `champ` de `asset`, son pas et ses bornes tirés du chiffre livré, son maximum ramené sous le
        // plafond `plafond` s'il y en a un.
        static LigneDuBanc Ligne(ScriptableObject asset, string champ, string plafond = "")
        {
            var resolu = ChampDuBanc.Resoudre(asset, champ, out string faute);
            Assert.That(resolu, Is.Not.Null, faute);
            float livre = resolu.Lire();
            Assert.That(livre, Is.GreaterThan(0f), champ + " n'est pas réglé dans la donnée livrée");
            float maximum = livre * PART_DU_MAXIMUM;
            if (plafond.Length > 0) maximum = Mathf.Min(maximum, ChampDuBanc.Resoudre(asset, plafond, out _).Lire());
            return new LigneDuBanc
            {
                nom = champ,
                asset = asset,
                champ = champ,
                pas = livre * PART_DU_PAS,
                minimum = livre * PART_DU_MINIMUM,
                maximum = maximum,
                plafond = plafond,
            };
        }

        int Indice(string champ) => Array.FindIndex(banc.lignes, l => l.champ == champ);

        [Test]
        public void LaListeDEssaiEstSansFaute()
        {
            var chiffres = new ChiffresDuBanc(banc);
            Assert.That(chiffres.Fautes(), Is.Empty);
            Assert.That(chiffres.Nombre, Is.EqualTo(banc.lignes.Length));
            for (int i = 0; i < chiffres.Nombre; i++) Assert.That(chiffres.Resolue(i), Is.True, chiffres.Cle(i));
        }

        [Test]
        public void UneListeVideEchoue()
        {
            banc.lignes = new LigneDuBanc[0];
            Assert.That(new ChiffresDuBanc(banc).Fautes(), Has.Some.Contains("vide"));
            banc.lignes = null;
            Assert.That(new ChiffresDuBanc(banc).Fautes(), Has.Some.Contains("vide"));
        }

        [TestCase("dureeDuDsah", TestName = "UnChampAbsentEstVu")]
        [TestCase("suiteDeLAttaque[9].elan", TestName = "UnIndiceHorsDuTableauEstVu")]
        [TestCase("coupDeDash.impact.inconnu", TestName = "UnSousChampAbsentEstVu")]
        [TestCase("pointsDeVie", TestName = "UnChampEntierEstVu")]
        [TestCase("coupDeDash", TestName = "UneStructureEstVue")]
        [TestCase("dureeDuDash..elan", TestName = "UnCheminMalFormeEstVu")]
        public void UnChampInconnuEstVu(string champ)
        {
            var ligne = banc.lignes[0];
            ligne.champ = champ;
            banc.lignes = banc.lignes.Concat(new[] { ligne }).ToArray();
            var chiffres = new ChiffresDuBanc(banc);
            Assert.That(chiffres.Fautes(), Has.Some.Contains(champ), "le champ « " + champ + " » n'est pas vu");
            Assert.That(chiffres.Resolue(banc.lignes.Length - 1), Is.False);
            Assert.That(chiffres.Changer(banc.lignes.Length - 1, 1), Is.False, "une ligne non résolue se change");
        }

        [Test]
        public void UnPlafondInconnuEstVu()
        {
            banc.lignes[3].plafond = "fenetreMaximaleDeLAppuiGardee";
            Assert.That(new ChiffresDuBanc(banc).Fautes(), Has.Some.Contains("fenetreMaximaleDeLAppuiGardee"));
        }

        [Test]
        public void UnMaximumAuDessusDuPlafondEstVu()
        {
            int i = Indice("fenetreDeLAppuiGarde");
            banc.lignes[i].maximum = heros.fenetreMaximaleDeLAppuiGarde + banc.lignes[i].pas;
            Assert.That(new ChiffresDuBanc(banc).Fautes(), Has.Some.Contains("plafond"));
        }

        [Test]
        public void UnPasOuUnMinimumNonRegleEstVu()
        {
            banc.lignes[0].pas = 0;
            banc.lignes[1].minimum = 0;
            var fautes = new ChiffresDuBanc(banc).Fautes();
            Assert.That(fautes, Has.Some.Contains("le pas de « " + NOM_DU_HEROS + ".dureeDuDash »"));
            Assert.That(fautes, Has.Some.Contains("le minimum de « " + NOM_DU_HEROS + ".suiteDeLAttaque[2].elan »"));
        }

        [Test]
        public void UnLivreHorsDeSesBornesEstVu()
        {
            banc.lignes[0].maximum = heros.dureeDuDash / PART_DU_MAXIMUM;
            banc.lignes[0].minimum = banc.lignes[0].maximum * PART_DU_MINIMUM;
            Assert.That(new ChiffresDuBanc(banc).Fautes(), Has.Some.Contains("hors de ses bornes"));
        }

        [Test]
        public void UnCranChangeLeChiffreDeSonPasDansLaDonneeMeme()
        {
            var chiffres = new ChiffresDuBanc(banc);
            float avant = heros.dureeDuDash;
            Assert.That(chiffres.Changer(Indice("dureeDuDash"), 1), Is.True);
            Assert.That(heros.dureeDuDash, Is.EqualTo(avant + banc.lignes[0].pas).Within(1e-5f), "le cran n'est pas écrit dans la donnée");
            Assert.That(chiffres.Change(0), Is.True);
            Assert.That(chiffres.Changer(Indice("dureeDuDash"), -1), Is.True);
            Assert.That(heros.dureeDuDash, Is.EqualTo(avant), "revenu d'un cran, le chiffre n'est pas le livré");
            Assert.That(chiffres.Change(0), Is.False);
        }

        // Un chiffre au bout d'un chemin passe par des structures copiées : il est réécrit à sa place, et ses voisins ne
        // bougent pas.
        [Test]
        public void UnChiffreDansUneStructureEstReecritASaPlace()
        {
            var chiffres = new ChiffresDuBanc(banc);
            var suite = heros.suiteDeLAttaque.ToArray();
            var coupDeDash = heros.coupDeDash;
            chiffres.Changer(Indice("suiteDeLAttaque[2].elan"), 1);
            chiffres.Changer(Indice("coupDeDash.impact.arret"), -1);
            Assert.That(heros.suiteDeLAttaque[2].elan, Is.Not.EqualTo(suite[2].elan), "l'élan du troisième coup n'a pas changé");
            Assert.That(heros.suiteDeLAttaque[2].coup, Is.EqualTo(suite[2].coup));
            Assert.That(heros.suiteDeLAttaque[0].elan, Is.EqualTo(suite[0].elan));
            Assert.That(heros.suiteDeLAttaque[1].elan, Is.EqualTo(suite[1].elan));
            Assert.That(heros.coupDeDash.impact.arret, Is.Not.EqualTo(coupDeDash.impact.arret), "l'arrêt du coup de dash n'a pas changé");
            Assert.That(heros.coupDeDash.impact.amplitudeDeLaSecousse, Is.EqualTo(coupDeDash.impact.amplitudeDeLaSecousse));
            Assert.That(heros.coupDeDash.elan, Is.EqualTo(coupDeDash.elan));
        }

        [Test]
        public void UnChiffrePousseAuDelaDeSaBorneYReste()
        {
            var chiffres = new ChiffresDuBanc(banc);
            for (int i = 0; i < chiffres.Nombre; i++)
            {
                chiffres.Changer(i, TROP_DE_CRANS);
                Assert.That(chiffres.Valeur(i), Is.EqualTo(banc.lignes[i].maximum), chiffres.Cle(i) + " sort de son maximum");
                Assert.That(chiffres.Changer(i, 1), Is.False, chiffres.Cle(i) + " bouge encore au maximum");
                chiffres.Changer(i, -TROP_DE_CRANS);
                Assert.That(chiffres.Valeur(i), Is.EqualTo(banc.lignes[i].minimum), chiffres.Cle(i) + " sort de son minimum");
                Assert.That(chiffres.Changer(i, -1), Is.False, chiffres.Cle(i) + " bouge encore au minimum");
            }
            Assert.That(heros.dureeDuDash, Is.EqualTo(banc.lignes[0].minimum), "la borne n'est pas celle de la donnée");
        }

        // Même avec un maximum de ligne au-dessus du plafond de la donnée (une faute que la liste dit), le chiffre ne dépasse
        // pas le plafond.
        [Test]
        public void UnChiffrePousseAuDelaDuPlafondDeSaDonneeYReste()
        {
            int i = Indice("fenetreDeLAppuiGarde");
            banc.lignes[i].maximum = heros.fenetreMaximaleDeLAppuiGarde * PART_DU_MAXIMUM;
            var chiffres = new ChiffresDuBanc(banc);
            chiffres.Changer(i, TROP_DE_CRANS);
            Assert.That(heros.fenetreDeLAppuiGarde, Is.EqualTo(heros.fenetreMaximaleDeLAppuiGarde), "la fenêtre dépasse son plafond");
            int j = Indice("coupDeDash.impact.arret");
            chiffres.Changer(j, TROP_DE_CRANS);
            Assert.That(heros.coupDeDash.impact.arret, Is.LessThanOrEqualTo(heros.arretSurImageMaximal), "l'arrêt dépasse son plafond");
        }

        [Test]
        public void EcrirePuisRelireRendLesMemesChiffres()
        {
            var chiffres = new ChiffresDuBanc(banc);
            chiffres.Changer(Indice("dureeDuDash"), -2);
            chiffres.Changer(Indice("suiteDeLAttaque[2].elan"), 3);
            chiffres.Changer(Indice("fenetreDeLAppuiGarde"), 1);
            chiffres.Changer(Indice("distanceDuRecul"), -1);
            var ecrits = Enumerable.Range(0, chiffres.Nombre).Select(chiffres.Valeur).ToArray();
            chiffres.EcrireLeFichier(fichier);
            Assert.That(File.Exists(fichier), Is.True, "le fichier n'est pas écrit");

            chiffres.RendreLesLivres();
            var relus = new ChiffresDuBanc(banc);
            Assert.That(relus.RelireLeFichier(fichier), Is.True);
            for (int i = 0; i < relus.Nombre; i++) Assert.That(relus.Valeur(i), Is.EqualTo(ecrits[i]), relus.Cle(i) + " ne se relit pas à l'identique");
        }

        [Test]
        public void SeulsLesChiffresQuiDifferentDuLivreSontEcrits()
        {
            var chiffres = new ChiffresDuBanc(banc);
            Assert.That(chiffres.Texte(), Is.Empty, "rien n'a changé, et le texte n'est pas vide");
            chiffres.Changer(Indice("dureeDuDash"), 2);
            chiffres.Changer(Indice("distanceDuRecul"), 1);
            chiffres.Changer(Indice("distanceDuRecul"), -1);
            var rangees = chiffres.Texte().Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            Assert.That(rangees, Is.EqualTo(new[] { NOM_DU_HEROS + ".dureeDuDash = " + ChiffresDuBanc.Ecrire(heros.dureeDuDash) }));
        }

        [Test]
        public void UneLigneIllisibleInconnueOuHorsBornesEstIgnoreeEtDiteAuJournal()
        {
            var chiffres = new ChiffresDuBanc(banc);
            float dash = heros.dureeDuDash;
            float voulu = chiffres.Livre(Indice("distanceDuRecul")) + banc.lignes[Indice("distanceDuRecul")].pas;
            string texte = string.Join("\n",
                "n'importe quoi",
                NOM_DU_HEROS + ".dureeDuDash = abc",
                NOM_DU_HEROS + ".inconnu = 0.1",
                NOM_DU_HEROS + ".dureeDuDash = " + ChiffresDuBanc.Ecrire(banc.lignes[0].maximum * PART_DU_MAXIMUM),
                NOM_DU_HEROS + ".dureeDuDash = NaN",
                "",
                NOM_DE_L_ENNEMI + ".distanceDuRecul = " + ChiffresDuBanc.Ecrire(voulu));
            LogAssert.Expect(LogType.Warning, new Regex("BANC : .*illisible"));
            LogAssert.Expect(LogType.Warning, new Regex("BANC : .*illisible"));
            LogAssert.Expect(LogType.Warning, new Regex("BANC : .*inconnu"));
            LogAssert.Expect(LogType.Warning, new Regex("BANC : .*hors de ses bornes"));
            LogAssert.Expect(LogType.Warning, new Regex("BANC : .*illisible"));
            Assert.That(chiffres.Relire(texte), Is.EqualTo(1), "la ligne lisible n'est pas la seule posée");
            Assert.That(heros.dureeDuDash, Is.EqualTo(dash), "une ligne ignorée a changé la durée du dash");
            Assert.That(ennemi.distanceDuRecul, Is.EqualTo(voulu), "la ligne lisible n'est pas posée");
            LogAssert.NoUnexpectedReceived();
        }

        // Les clés de la liste livrée, dans l'ordre de l'écran.
        static readonly string[] CLES_ATTENDUES =
        {
            "ReglagesDuHeros.vitesseDeMarche",
            "ReglagesDuHeros.dureeDeLaMontee",
            "ReglagesDuHeros.dureeDeLArret",
            "ReglagesDuHeros.distanceDuDash",
            "ReglagesDuHeros.dureeDuDash",
            "ReglagesDuHeros.fenetreDeLAppuiGarde",
            "ReglagesDuHeros.suiteDeLAttaque[0].elan",
            "ReglagesDuHeros.suiteDeLAttaque[0].coup",
            "ReglagesDuHeros.suiteDeLAttaque[0].recuperation",
            "ReglagesDuHeros.suiteDeLAttaque[0].avancee",
            "ReglagesDuHeros.suiteDeLAttaque[1].elan",
            "ReglagesDuHeros.suiteDeLAttaque[1].coup",
            "ReglagesDuHeros.suiteDeLAttaque[1].recuperation",
            "ReglagesDuHeros.suiteDeLAttaque[1].avancee",
            "ReglagesDuHeros.suiteDeLAttaque[2].elan",
            "ReglagesDuHeros.suiteDeLAttaque[2].coup",
            "ReglagesDuHeros.suiteDeLAttaque[2].recuperation",
            "ReglagesDuHeros.suiteDeLAttaque[2].avancee",
            "ReglagesDuHeros.coupDeDash.elan",
            "ReglagesDuHeros.coupDeDash.coup",
            "ReglagesDuHeros.coupDeDash.recuperation",
            "ReglagesDuHeros.coupDeDash.avancee",
            "ReglagesDuHeros.delaiDeLaSuite",
            "ReglagesDuHeros.suiteDeLAttaque[0].impact.arret",
            "ReglagesDuHeros.suiteDeLAttaque[0].impact.amplitudeDeLaSecousse",
            "ReglagesDuHeros.suiteDeLAttaque[1].impact.arret",
            "ReglagesDuHeros.suiteDeLAttaque[1].impact.amplitudeDeLaSecousse",
            "ReglagesDuHeros.suiteDeLAttaque[2].impact.arret",
            "ReglagesDuHeros.suiteDeLAttaque[2].impact.amplitudeDeLaSecousse",
            "ReglagesDuHeros.coupDeDash.impact.arret",
            "ReglagesDuHeros.coupDeDash.impact.amplitudeDeLaSecousse",
            "ReglagesDuHeros.impactDeLaSpeciale.arret",
            "ReglagesDuHeros.impactDeLaSpeciale.amplitudeDeLaSecousse",
            "ReglagesDuHeros.impactDeLUltime.arret",
            "ReglagesDuHeros.impactDeLUltime.amplitudeDeLaSecousse",
            "ReglagesDuHeros.impactDuCoupBloque.arret",
            "ReglagesDuHeros.impactDuCoupBloque.amplitudeDeLaSecousse",
            "ReglagesDuHeros.impactDuCoupRenvoye.arret",
            "ReglagesDuHeros.impactDuCoupRenvoye.amplitudeDeLaSecousse",
            "ReglagesDuHeros.impactDuCoupRecu.amplitudeDeLaSecousse",
            "ReglagesDuHeros.porteeDeLAimantation",
            "ReglagesDuHeros.angleDAimantation",
            "ReglagesDeLEnnemi.distanceDuRecul",
            "ReglagesDeLEnnemi.dureeDuRecul",
            "ReglagesDeLEnnemi.distanceDuCoupFort",
            "ReglagesDeLEnnemi.dureeDuCoupFort",
            "ReglagesDuHeros.suiteDeLAttaque[0].impact.partDuRecul",
            "ReglagesDuHeros.suiteDeLAttaque[1].impact.partDuRecul",
            "ReglagesDuHeros.coupDeDash.impact.partDuRecul",
            "ReglagesDeLEnnemi.dureeDeLaPerteDElan",
            "ReglagesDuHeros.dureeDeLaTraineeDeLame",
            "ReglagesDuHeros.dureeDesEclats",
            "ReglagesDeLEnnemi.dureeDesEclatsDeLEclatement",
            "ReglagesDeLaSalle.facteurDuRalenti",
            "ReglagesDeLaSalle.dureeDuRalenti",
            "ReglagesDeLaSalle.approcheDeLaCamera",
            "ReglagesDuHeros.dureeDuChiffre",
            "ReglagesDuHeros.monteeDuChiffre",
            "ReglagesDuHeros.tailleDuChiffre",
        };

        // Les trois données que la liste livrée peut montrer.
        static readonly string[] CHEMINS_DES_DONNEES =
        {
            HerosTests.CHEMIN_DU_REGLAGE,
            EnnemiTests.CHEMIN_DU_REGLAGE,
            SalleEnSceneTests.CHEMIN_DES_REGLAGES,
        };

        static ReglagesDuBanc BancLivre()
        {
            var livree = AssetDatabase.LoadAssetAtPath<ReglagesDuBanc>(CHEMIN_DU_BANC);
            Assert.That(livree, Is.Not.Null, "les réglages du banc ne sont pas à " + CHEMIN_DU_BANC);
            return livree;
        }

        [Test]
        public void ChaqueLigneLivreeNommeUnChampQuiExisteSousLePlafondDeSaDonnee()
        {
            var livree = BancLivre();
            Assert.That(livree.allume, Is.True, "le banc livré est éteint");
            Assert.That(livree.nomDuFichier, Is.Not.Null.And.Not.Empty, "le banc livré n'a pas de fichier");
            var chiffres = new ChiffresDuBanc(livree);
            Assert.That(chiffres.Fautes(), Is.Empty);
            Assert.That(chiffres.Nombre, Is.EqualTo(CLES_ATTENDUES.Length));
            var cles = new string[chiffres.Nombre];
            for (int i = 0; i < chiffres.Nombre; i++)
            {
                var ligne = chiffres.Ligne(i);
                Assert.That(ligne.nom, Is.Not.Null.And.Not.Empty, "la ligne " + (i + 1) + " n'a pas de nom");
                string chemin = AssetDatabase.GetAssetPath(ligne.asset);
                Assert.That(CHEMINS_DES_DONNEES, Does.Contain(chemin), "la ligne " + (i + 1) + " ne porte sur aucun des trois réglages livrés");
                cles[i] = chiffres.Cle(i);
            }
            Assert.That(cles, Is.EqualTo(CLES_ATTENDUES));
        }

        // Les clés des lignes de `reglages`, dans l'ordre de la liste.
        static string[] Cles(ReglagesDuBanc reglages)
        {
            var chiffres = new ChiffresDuBanc(reglages);
            return Enumerable.Range(0, chiffres.Nombre).Select(chiffres.Cle).ToArray();
        }

        // Les dix lignes du coup et de la salle et les trois des chiffres des dégâts sont des chiffres décimaux réglés, que le
        // banc résout, et chacune tient sous le plafond de sa donnée quand elle en a un ; le chiffre entier de la salle n'est
        // pas dans la liste, et le banc le refuse.
        [Test]
        public void LesLignesDuCoupDeLaSalleEtDesChiffresSontDecimalesReglesEtSousLeurPlafond()
        {
            var livree = BancLivre();
            var chiffres = new ChiffresDuBanc(livree);
            Assert.That(chiffres.Nombre, Is.EqualTo(CLES_ATTENDUES.Length), "la liste n'a pas ses " + CLES_ATTENDUES.Length + " lignes");
            int premiere = CLES_ATTENDUES.Length - LIGNES_APRES_LE_HEROS_ET_LE_PILLARD;
            for (int i = premiere; i < chiffres.Nombre; i++)
            {
                var ligne = chiffres.Ligne(i);
                string cle = CLES_ATTENDUES[i];
                var champ = ChampDuBanc.Resoudre(ligne.asset, ligne.champ, out string faute);
                Assert.That(champ, Is.Not.Null, cle + " n'est pas un nombre décimal que le banc résout : " + faute);
                Assert.That(chiffres.Resolue(i), Is.True, cle);
                Assert.That(champ.Lire(), Is.GreaterThan(0f), cle + " n'est pas réglé dans la donnée livrée");
                Assert.That(chiffres.Livre(i), Is.EqualTo(champ.Lire()), cle + " : le livré n'est pas le chiffre de la donnée");
                Assert.That(chiffres.Minimum(i), Is.GreaterThan(0f), cle + " a un minimum qui veut dire « non réglé »");
                if (string.IsNullOrEmpty(ligne.plafond)) continue;
                var plafond = ChampDuBanc.Resoudre(ligne.asset, ligne.plafond, out string fautePlafond);
                Assert.That(plafond, Is.Not.Null, cle + " : plafond inconnu : " + fautePlafond);
                Assert.That(ligne.maximum, Is.LessThanOrEqualTo(plafond.Lire()), cle + " : le maximum dépasse le plafond de sa donnée");
                Assert.That(chiffres.Maximum(i), Is.LessThanOrEqualTo(plafond.Lire()), cle);
            }
            Assert.That(chiffres.Fautes(), Is.Empty);

            Assert.That(CLES_ATTENDUES, Has.None.Contains(CHAMP_ENTIER_DE_LA_SALLE), "un chiffre entier est attendu dans la liste");
            Assert.That(Cles(livree), Has.None.Contains(CHAMP_ENTIER_DE_LA_SALLE), "la liste livrée montre un chiffre entier de la salle");
            var salleLivree = AssetDatabase.LoadAssetAtPath<ReglagesDeLaSalle>(SalleEnSceneTests.CHEMIN_DES_REGLAGES);
            Assert.That(ChampDuBanc.Resoudre(salleLivree, CHAMP_ENTIER_DE_LA_SALLE, out string refus), Is.Null, "le banc résout un champ entier");
            Assert.That(refus, Does.Contain("nombre décimal"));
        }

        // Rouge si la liste oublie une ligne : chaque clé attendue est dans l'asset, et la liste privée de l'une d'elles ne vaut
        // plus la liste attendue.
        [Test]
        public void UneLigneRetireeDeLaListeEstVue()
        {
            var livrees = Cles(BancLivre());
            Assert.That(livrees, Is.EqualTo(CLES_ATTENDUES));
            for (int k = CLES_ATTENDUES.Length - LIGNES_APRES_LE_HEROS_ET_LE_PILLARD; k < CLES_ATTENDUES.Length; k++)
            {
                Assert.That(livrees, Does.Contain(CLES_ATTENDUES[k]), "la liste livrée n'a pas " + CLES_ATTENDUES[k]);
                var sans = Object.Instantiate(BancLivre());
                try
                {
                    sans.lignes = BancLivre().lignes.Where((l, i) => i != k).ToArray();
                    Assert.That(Cles(sans), Is.Not.EqualTo(CLES_ATTENDUES), "la liste privée de " + CLES_ATTENDUES[k] + " passe pour la liste livrée");
                    Assert.That(Cles(sans), Does.Not.Contain(CLES_ATTENDUES[k]));
                }
                finally
                {
                    Object.DestroyImmediate(sans);
                }
            }
        }

        // Le tableau de « La liste du banc » de docs/REGLES.md dit, ligne par ligne et dans l'ordre, ce que l'asset dit : le nom,
        // le champ, le livré, le pas, les bornes et le plafond avec sa valeur livrée, la virgule pour décimale.
        [Test]
        public void LeTableauDeReglesEstEgalALAsset()
        {
            string chemin = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", CHEMIN_DES_REGLES));
            Assert.That(File.Exists(chemin), Is.True, "REGLES.md n'est pas à " + chemin);
            var texte = File.ReadAllText(chemin);
            int debut = texte.IndexOf("### La liste du banc", StringComparison.Ordinal);
            int fin = texte.IndexOf("### La mise en page", debut, StringComparison.Ordinal);
            Assert.That(debut, Is.GreaterThanOrEqualTo(0), "REGLES.md n'a pas « La liste du banc »");
            Assert.That(fin, Is.GreaterThan(debut), "REGLES.md n'a pas « La mise en page » après la liste");
            var section = texte.Substring(debut, fin - debut);
            var rangees = section.Split('\n').Select(r => r.TrimEnd('\r')).Where(r => r.StartsWith("| ", StringComparison.Ordinal))
                .Select(r => r.Trim('|').Split('|').Select(c => c.Trim()).ToArray())
                .Where(c => c.Length == 6 && c[0] != "nom à l'écran" && !c[0].StartsWith("---", StringComparison.Ordinal)).ToArray();

            var chiffres = new ChiffresDuBanc(BancLivre());
            Assert.That(rangees, Has.Length.EqualTo(CLES_ATTENDUES.Length), "le tableau n'a pas les " + CLES_ATTENDUES.Length + " lignes de la liste attendue");
            Assert.That(section, Does.Contain("Les " + chiffres.Nombre + " lignes"), "le texte ne compte pas les lignes de l'asset");
            Assert.That(rangees, Has.Length.EqualTo(chiffres.Nombre), "le tableau n'a pas autant de lignes que l'asset");
            for (int i = 0; i < chiffres.Nombre; i++)
            {
                var ligne = chiffres.Ligne(i);
                string plafond = "—";
                if (!string.IsNullOrEmpty(ligne.plafond))
                    plafond = "`" + ligne.plafond + "` (" + Dit(ChampDuBanc.Resoudre(ligne.asset, ligne.plafond, out _).Lire()) + ")";
                var attendue = new[]
                {
                    ligne.nom, "`" + chiffres.Cle(i) + "`", Dit(chiffres.Livre(i)), Dit(ligne.pas), Dit(ligne.minimum) + " à " + Dit(ligne.maximum), plafond,
                };
                Assert.That(rangees[i], Is.EqualTo(attendue), "la ligne " + (i + 1) + " du tableau n'est pas celle de l'asset");
            }
        }

        // Un chiffre comme REGLES.md l'écrit : la virgule pour décimale.
        static string Dit(float valeur) => ChiffresDuBanc.Ecrire(valeur).Replace('.', ',');

        // Les champs de `lignes` qui disent des dégâts ou de la vie : le dernier morceau de leur chemin, en minuscules.
        static string[] ChampsInterdits(LigneDuBanc[] lignes) => lignes
            .Select(l => l.champ ?? "")
            .Where(c =>
            {
                string dernier = c.Substring(c.LastIndexOf('.') + 1).ToLowerInvariant();
                return dernier.Contains("degats") || dernier.Contains("vie");
            })
            .ToArray();

        [Test]
        public void LaListeLivreeNeMontreNiDegatsNiVie()
        {
            var livrees = BancLivre().lignes;
            var degats = livrees.Concat(new[] { new LigneDuBanc { champ = "suiteDeLAttaque[0].degats" } }).ToArray();
            Assert.That(ChampsInterdits(degats), Is.EqualTo(new[] { "suiteDeLAttaque[0].degats" }), "un champ de dégâts n'est pas vu");
            var vie = livrees.Concat(new[] { new LigneDuBanc { champ = "pointsDeVie" } }).ToArray();
            Assert.That(ChampsInterdits(vie), Is.EqualTo(new[] { "pointsDeVie" }), "un champ de vie n'est pas vu");
            Assert.That(ChampsInterdits(livrees), Is.Empty, "la liste livrée montre des dégâts ou de la vie");
        }

        [Test]
        public void SansFichierLesChiffresSontLesLivres()
        {
            string avant = JsonUtility.ToJson(heros) + JsonUtility.ToJson(ennemi);
            var chiffres = new ChiffresDuBanc(banc);
            Assert.That(chiffres.RelireLeFichier(fichier), Is.False, "un fichier absent est lu");
            for (int i = 0; i < chiffres.Nombre; i++) Assert.That(chiffres.Valeur(i), Is.EqualTo(chiffres.Livre(i)), chiffres.Cle(i));
            Assert.That(JsonUtility.ToJson(heros) + JsonUtility.ToJson(ennemi), Is.EqualTo(avant), "sans fichier, une donnée a changé");
        }

        [Test]
        public void RendreLesLivresRemetLesDonneesTellesQuElLesEtaient()
        {
            string avant = JsonUtility.ToJson(heros) + JsonUtility.ToJson(ennemi);
            var chiffres = new ChiffresDuBanc(banc);
            for (int i = 0; i < chiffres.Nombre; i++) chiffres.Changer(i, i % 2 == 0 ? 2 : -2);
            Assert.That(JsonUtility.ToJson(heros) + JsonUtility.ToJson(ennemi), Is.Not.EqualTo(avant), "aucun chiffre n'a changé : l'essai ne prouve rien");
            chiffres.RendreLesLivres();
            Assert.That(JsonUtility.ToJson(heros) + JsonUtility.ToJson(ennemi), Is.EqualTo(avant), "les données ne sont pas revenues au livré");
        }

        // La liste livrée du banc, ses lignes posées sur `copieDuHeros`, `copieDeLEnnemi` et `copieDeLaSalle` au lieu des
        // réglages livrés : un essai change les copies, jamais les données du jeu.
        static ReglagesDuBanc BancSurLesCopies(ReglagesDuHeros copieDuHeros, ReglagesDeLEnnemi copieDeLEnnemi, ReglagesDeLaSalle copieDeLaSalle)
        {
            var copie = Object.Instantiate(BancLivre());
            copie.lignes = copie.lignes.Select(l =>
            {
                string chemin = AssetDatabase.GetAssetPath(l.asset);
                Assert.That(CHEMINS_DES_DONNEES, Does.Contain(chemin), "une ligne du banc porte sur une autre donnée");
                if (chemin == HerosTests.CHEMIN_DU_REGLAGE) l.asset = copieDuHeros;
                else if (chemin == EnnemiTests.CHEMIN_DU_REGLAGE) l.asset = copieDeLEnnemi;
                else l.asset = copieDeLaSalle;
                return l;
            }).ToArray();
            return copie;
        }

        // La liste livrée sur des copies : un cran sur le recul du deuxième coup, le facteur et la durée du ralenti ; le fichier
        // écrit porte la salle comme les deux autres, et relu sur la liste revenue au livré rend les mêmes chiffres.
        [Test]
        public void EcrirePuisRelireRendLesMemesChiffresDeLaListeLivreeLaSalleComprise()
        {
            var copie = BancSurLesCopies(heros, ennemi, salle);
            try
            {
                var chiffres = new ChiffresDuBanc(copie);
                Assert.That(chiffres.Fautes(), Is.Empty);
                int recul = Array.IndexOf(CLES_ATTENDUES, NOM_DU_HEROS + ".suiteDeLAttaque[1].impact.partDuRecul");
                int facteur = Array.IndexOf(CLES_ATTENDUES, NOM_DE_LA_SALLE + ".facteurDuRalenti");
                int duree = Array.IndexOf(CLES_ATTENDUES, NOM_DE_LA_SALLE + ".dureeDuRalenti");
                Assert.That(new[] { recul, facteur, duree }, Has.All.GreaterThanOrEqualTo(0), "la liste attendue n'a pas ces lignes");
                Assert.That(chiffres.Changer(recul, -2), Is.True);
                Assert.That(chiffres.Changer(facteur, 1), Is.True);
                Assert.That(chiffres.Changer(duree, 3), Is.True);
                var ecrits = Enumerable.Range(0, chiffres.Nombre).Select(chiffres.Valeur).ToArray();
                chiffres.EcrireLeFichier(fichier);
                var rangees = File.ReadAllText(fichier).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                Assert.That(rangees, Has.Length.EqualTo(3), "le fichier ne porte pas les trois chiffres changés, et eux seuls");
                Assert.That(rangees, Has.Exactly(1).StartsWith(NOM_DE_LA_SALLE + ".dureeDuRalenti = "), "le fichier ne porte pas la durée du ralenti");
                Assert.That(rangees, Has.Exactly(1).StartsWith(NOM_DE_LA_SALLE + ".facteurDuRalenti = "));
                Assert.That(rangees, Has.Exactly(1).StartsWith(NOM_DU_HEROS + ".suiteDeLAttaque[1].impact.partDuRecul = "));

                chiffres.RendreLesLivres();
                Assert.That(salle.dureeDuRalenti, Is.EqualTo(chiffres.Livre(duree)), "rendre les livrés n'a pas remis la salle");
                var relus = new ChiffresDuBanc(copie);
                Assert.That(relus.RelireLeFichier(fichier), Is.True);
                for (int i = 0; i < relus.Nombre; i++) Assert.That(relus.Valeur(i), Is.EqualTo(ecrits[i]), relus.Cle(i) + " ne se relit pas à l'identique");
                Assert.That(salle.dureeDuRalenti, Is.EqualTo(ecrits[duree]), "la salle ne reprend pas la durée du ralenti du fichier");
            }
            finally
            {
                Object.DestroyImmediate(copie);
            }
        }

        // Le banc à l'écran, avec un vrai héros posé loin de l'arène, sans morceau : la liste livrée sur des copies des
        // réglages livrés, la manette et le clavier simulés par le paquet Input System. À chaque image, le banc passe avant
        // le héros.
        //   - Éteint dans sa donnée, la touche ne crée aucune toile, n'active aucune entrée et le fichier n'est pas lu ;
        //     allumé, la même touche ouvre le panneau et le fichier est lu.
        //   - Banc ouvert, les cinq actions partent dans l'image de leur pression, le combat n'est pas suspendu et les
        //     entrées du héros ne sont pas coupées.
        //   - La croix choisit une ligne et change son chiffre dans la donnée ; un coup déjà parti garde le sien, le coup
        //     suivant lit le nouveau ; la rangée montre le livré à côté du mien, dans la couleur d'un chiffre changé.
        //   - Le recul suivant du pillard lit le chiffre changé.
        //   - Combat suspendu, le banc ne lit rien.
        //   - Écrire, panneau ouvert, pose le fichier ; panneau fermé, le clic du stick n'écrit rien.
        //   - Le rectangle du panneau tient dans l'écran, sous le bandeau, sans le couper, en 1600 × 900 et en 1280 × 800.
        //   - Le banc détruit rend les chiffres livrés.
        public class Ecran : InputTestFixture
        {
            static readonly Vector3 AILLEURS = new Vector3(-600, 1, 600);
            const float IMAGE_S = 1f / 60;
            // Plus d'images qu'aucune attente n'en demande : un héros qui n'y arrive pas échoue au lieu de tourner.
            const int IMAGES_MAX = 2000;
            const double TEMPO = 120;
            const int FREQUENCE = 48000;
            const float TOLERANCE = 1e-5f;
            const string CHAMP_DE_L_ELAN = "suiteDeLAttaque[0].elan";
            const string CHAMP_DU_RECUL = "distanceDuRecul";

            ReglagesDuHeros heros;
            ReglagesDeLEnnemi ennemi;
            ReglagesDeLaSalle salle;
            ReglagesDuBanc reglages;
            ControleDuHeros controle;
            BancDeReglage banc;
            Gamepad manette;
            Keyboard clavier;
            string fichier;
            readonly List<GameObject> poses = new List<GameObject>();

            public override void Setup()
            {
                base.Setup();
                manette = InputSystem.AddDevice<Gamepad>();
                clavier = InputSystem.AddDevice<Keyboard>();
                heros = HerosTests.ReglageLivre();
                heros.name = NOM_DU_HEROS;
                ennemi = EnnemiTests.ReglageLivre();
                ennemi.name = NOM_DE_L_ENNEMI;
                salle = SalleEnSceneTests.ReglagesLivres();
                salle.name = NOM_DE_LA_SALLE;
                reglages = BancSurLesCopies(heros, ennemi, salle);

                var objet = new GameObject("Héros d'essai");
                poses.Add(objet);
                controle = objet.AddComponent<ControleDuHeros>();
                controle.reglages = heros;
                controle.Placer(AILLEURS);
                controle.Entrees.Activer();

                var porteur = new GameObject("Banc d'essai");
                poses.Add(porteur);
                banc = porteur.AddComponent<BancDeReglage>();
                banc.heros = controle;
                banc.reglages = reglages;
                fichier = Path.Combine(Path.GetTempPath(), "larsen-banc-" + Guid.NewGuid().ToString("N") + ".txt");
                banc.UtiliserLeFichier(fichier);
            }

            public override void TearDown()
            {
                banc.Liberer();
                controle.Entrees.Dispose();
                foreach (var objet in poses)
                    if (objet != null) Object.DestroyImmediate(objet);
                poses.Clear();
                Object.DestroyImmediate(heros);
                Object.DestroyImmediate(ennemi);
                Object.DestroyImmediate(salle);
                Object.DestroyImmediate(reglages);
                if (File.Exists(fichier)) File.Delete(fichier);
                base.TearDown();
            }

            // Une image du jeu : le banc, puis le héros.
            void Image()
            {
                banc.Actualiser();
                controle.JouerUneImage(IMAGE_S);
            }

            // Presse `bouton` pour une image, puis le relâche. Le banc est branché avant, comme le jeu le branche à son
            // démarrage : une entrée activée après la pression ne la verrait pas.
            void Appuyer(ButtonControl bouton)
            {
                banc.Brancher();
                Press(bouton);
                Image();
                Release(bouton);
            }

            int Indice(string champ)
            {
                int i = Array.FindIndex(reglages.lignes, l => l.champ == champ);
                Assert.That(i, Is.GreaterThanOrEqualTo(0), "la liste livrée n'a pas " + champ);
                return i;
            }

            // Ouvre le banc et descend la croix jusqu'à la ligne `cible`.
            void OuvrirSur(int cible)
            {
                Appuyer(manette.selectButton);
                Assert.That(banc.Ouvert, Is.True, "le bouton select n'ouvre pas le banc");
                while (banc.Choisie != cible)
                {
                    Assert.That(banc.Choisie, Is.LessThan(reglages.lignes.Length - 1), "la croix ne descend pas jusqu'à la ligne " + cible);
                    int avant = banc.Choisie;
                    Appuyer(manette.dpad.down);
                    Assert.That(banc.Choisie, Is.EqualTo(avant + 1), "la croix en bas ne choisit pas la ligne suivante");
                }
            }

            static string Lisible(float valeur) => ChiffresDuBanc.Ecrire(valeur).Replace('.', ',');

            [Test]
            public void EteintLaToucheNeCreeAucuneToileEtLeFichierNEstPasLu()
            {
                float livre = heros.dureeDuDash;
                float voulu = livre + reglages.lignes[Indice("dureeDuDash")].pas;
                File.WriteAllText(fichier, NOM_DU_HEROS + ".dureeDuDash = " + ChiffresDuBanc.Ecrire(voulu) + "\n");

                reglages.allume = false;
                banc.Brancher();
                Appuyer(manette.selectButton);
                Appuyer(clavier.f1Key);
                Assert.That(banc.Toile, Is.Null, "éteint, le banc a fabriqué sa toile");
                Assert.That(banc.GetComponentsInChildren<Canvas>(true), Is.Empty, "éteint, le banc porte une toile");
                Assert.That(banc.Ouvert, Is.False);
                Assert.That(banc.Chiffres, Is.Null, "éteint, le banc a noté ses chiffres");
                Assert.That(banc.Entrees.Actives, Is.False, "éteint, le banc a activé ses entrées");
                Assert.That(heros.dureeDuDash, Is.EqualTo(livre), "éteint, le banc a lu son fichier");

                reglages.allume = true;
                Appuyer(manette.selectButton);
                Assert.That(banc.Ouvert, Is.True, "allumé, le bouton select n'ouvre pas le banc : l'essai éteint ne prouve rien");
                Assert.That(banc.Toile, Is.Not.Null);
                Assert.That(banc.Toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
                Assert.That(banc.Toile.sortingOrder, Is.LessThan(EcranDuTemps.ORDRE_DE_LA_TOILE - 1), "la toile du banc ne passe pas sous la pause et l'écran de mort");
                Assert.That(heros.dureeDuDash, Is.EqualTo(voulu), "allumé, le banc n'a pas relu son fichier");
                Appuyer(clavier.f1Key);
                Assert.That(banc.Ouvert, Is.False, "F1 ne ferme pas le banc");
                Assert.That(banc.Toile.gameObject.activeSelf, Is.False, "fermé, le panneau se voit encore");
            }

            [Test]
            public void OuvertLesCinqActionsPartentDansLImageEtLeCombatNEstPasSuspendu()
            {
                Appuyer(manette.selectButton);
                Assert.That(banc.Ouvert, Is.True);
                Assert.That(banc.Toile.gameObject.activeSelf, Is.True, "ouvert, le panneau ne se voit pas");
                for (int i = 0; i < controle.Automate.ChargeQuIlFaut; i++) controle.Automate.Charger();
                Assert.That(controle.Automate.UltimePret, Is.True, "l'ultime n'est pas chargé : l'essai ne prouve rien");

                // Chaque pression coupe la précédente : l'attaque part de libre, la parade la coupe, le dash coupe la parade,
                // la spéciale coupe le dash, l'ultime coupe la spéciale.
                var suite = new (ButtonControl bouton, EtatDuHeros etat, string nom)[]
                {
                    (manette.buttonWest, EtatDuHeros.Elan, "l'attaque"),
                    (manette.leftShoulder, EtatDuHeros.Parade, "la parade"),
                    (manette.buttonSouth, EtatDuHeros.Dash, "le dash"),
                    (manette.buttonNorth, EtatDuHeros.ElanDeLaSpeciale, "la spéciale"),
                    (manette.rightShoulder, EtatDuHeros.ElanDeLUltime, "l'ultime"),
                };
                foreach (var (bouton, etat, nom) in suite)
                {
                    Press(bouton);
                    banc.Actualiser();
                    controle.JouerUneImage(IMAGE_S);
                    Assert.That(controle.Automate.Etat, Is.EqualTo(etat), "banc ouvert, " + nom + " ne part pas dans l'image");
                    Assert.That(controle.Automate.TempsDansLEtat, Is.EqualTo(IMAGE_S).Within(TOLERANCE), nom + " n'est pas partie à l'image de sa pression");
                    Assert.That(controle.CombatSuspendu, Is.False, "le banc ouvert suspend le combat");
                    Assert.That(controle.EntreesCoupees, Is.False, "le banc ouvert coupe les entrées du héros");
                    Assert.That(banc.Ouvert, Is.True, nom + " a fermé le banc");
                    Release(bouton);
                }
            }

            [Test]
            public void LaCroixChangeLeChiffreChoisiEtSeulLeCoupSuivantLeLit()
            {
                int cible = Indice(CHAMP_DE_L_ELAN);
                OuvrirSur(cible);
                float livre = heros.suiteDeLAttaque[0].elan;
                float pas = reglages.lignes[cible].pas;

                Appuyer(manette.buttonWest);
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Elan), "l'attaque ne part pas");
                Assert.That(controle.Automate.RangDansLaSuite, Is.EqualTo(0));
                Assert.That(controle.Automate.AttaqueEnCours.elan, Is.EqualTo(livre));

                Appuyer(manette.dpad.right);
                Assert.That(heros.suiteDeLAttaque[0].elan, Is.EqualTo(livre + pas).Within(TOLERANCE), "la croix à droite n'ajoute pas un cran à l'élan du premier coup");
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Elan), "le coup est fini avant la fin de l'essai : l'essai ne prouve rien");
                Assert.That(controle.Automate.AttaqueEnCours.elan, Is.EqualTo(livre), "le coup déjà parti a pris le chiffre changé");

                var rangee = banc.Rangees.FirstOrDefault(t => t.text.Contains(reglages.lignes[cible].nom + " :"));
                Assert.That(rangee, Is.Not.Null, "la ligne choisie n'est pas montrée");
                Assert.That(rangee.text, Does.Contain(Lisible(livre) + " → " + Lisible(heros.suiteDeLAttaque[0].elan)), "la rangée ne montre pas le livré à côté du mien");
                Assert.That(rangee.color, Is.EqualTo(reglages.couleurDuChiffreChange), "le chiffre changé n'a pas sa couleur");
                Assert.That(rangee.fontStyle, Is.EqualTo(FontStyle.Bold), "la ligne choisie n'est pas en gras");

                for (int i = 0; !(controle.Automate.Etat == EtatDuHeros.Libre && controle.Automate.RangDansLaSuite == 0); i++)
                {
                    Assert.That(i, Is.LessThan(IMAGES_MAX), "la suite ne se referme jamais");
                    Image();
                }
                Appuyer(manette.buttonWest);
                Assert.That(controle.Automate.RangDansLaSuite, Is.EqualTo(0), "le coup suivant n'est pas le premier de la suite");
                Assert.That(controle.Automate.AttaqueEnCours.elan, Is.EqualTo(heros.suiteDeLAttaque[0].elan), "le coup suivant ne lit pas le chiffre changé");

                Appuyer(manette.dpad.left);
                Assert.That(heros.suiteDeLAttaque[0].elan, Is.EqualTo(livre), "la croix à gauche ne retire pas le cran");
                Assert.That(banc.Chiffres.Change(cible), Is.False);
            }

            // Les pas d'un recul de l'automate `pillard`, frappé d'un coup dans `sens` qui lui donne `part` de son recul, image
            // par image tant qu'il recule.
            static EnnemisEncaissentTests.ReleveDuRecul Repousser(Ennemi pillard, Horloge horloge, ref long echantillons, ref Vector2 ici, Vector2 versLeHeros, Vector2 sens, float part = 1)
            {
                pillard.Encaisser(0.001f, horloge, echantillons, ForceDuCoup.Coup, sens, part);
                var releve = new EnnemisEncaissentTests.ReleveDuRecul();
                for (int i = 0; i < IMAGES_MAX && pillard.Repousse; i++)
                {
                    echantillons += (long)Math.Round(IMAGE_S * (double)FREQUENCE);
                    var pas = pillard.Avancer(IMAGE_S, ici, versLeHeros, horloge, echantillons, 0);
                    ici += pas.Deplacement;
                    releve.Pas.Add((IMAGE_S, pas.Deplacement));
                }
                Assert.That(pillard.Repousse, Is.False, "le coup déplace le pillard sans fin");
                return releve;
            }

            [Test]
            public void LeReculSuivantDuPillardLitLeChiffreChange()
            {
                banc.Brancher();
                int cible = Indice(CHAMP_DU_RECUL);
                var horloge = new Horloge(CarteDesTemps.ATempoConstant(TEMPO, 0), FREQUENCE);
                var pillard = new Ennemi(ennemi);
                var ici = Vector2.zero;
                var versLeHeros = Vector2.right * (ennemi.porteeDeDeclenchement + 20);
                long echantillons = FREQUENCE;
                pillard.Eveiller();
                ici += pillard.Avancer(IMAGE_S, ici, versLeHeros, horloge, echantillons, 0).Deplacement;
                Assert.That(pillard.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "le pillard n'approche pas : l'essai ne prouve rien");
                var sens = (ici - versLeHeros).normalized;

                float livre = ennemi.distanceDuRecul;
                var premier = Repousser(pillard, horloge, ref echantillons, ref ici, versLeHeros, sens);
                Assert.That(EnnemisEncaissentTests.FautesDuRecul(premier, sens, livre, ennemi.dureeDuRecul), Is.Empty, "le premier recul n'est pas le livré");

                banc.Choisir(cible - banc.Choisie);
                banc.Changer(3);
                float change = ennemi.distanceDuRecul;
                Assert.That(change, Is.EqualTo(livre + 3 * reglages.lignes[cible].pas).Within(TOLERANCE), "le banc n'a pas changé le recul du pillard");
                var suivant = Repousser(pillard, horloge, ref echantillons, ref ici, versLeHeros, sens);
                Assert.That(EnnemisEncaissentTests.FautesDuRecul(suivant, sens, change, ennemi.dureeDuRecul), Is.Empty, "le recul suivant ne lit pas le chiffre changé");
            }

            // Un cran sur la part du recul du deuxième coup change le recul suivant du pillard que ce coup frappe : la distance
            // est la part, ramenée sous son plafond, fois le recul du pillard.
            [Test]
            public void UnCranSurLeReculDuDeuxiemeCoupChangeLeReculSuivantDuPillard()
            {
                banc.Brancher();
                int cible = Indice("suiteDeLAttaque[1].impact.partDuRecul");
                var horloge = new Horloge(CarteDesTemps.ATempoConstant(TEMPO, 0), FREQUENCE);
                var pillard = new Ennemi(ennemi);
                var ici = Vector2.zero;
                var versLeHeros = Vector2.right * (ennemi.porteeDeDeclenchement + 20);
                long echantillons = FREQUENCE;
                pillard.Eveiller();
                ici += pillard.Avancer(IMAGE_S, ici, versLeHeros, horloge, echantillons, 0).Deplacement;
                Assert.That(pillard.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "le pillard n'approche pas : l'essai ne prouve rien");
                var sens = (ici - versLeHeros).normalized;

                float partLivree = heros.PartDuReculBornee(heros.suiteDeLAttaque[1].impact);
                var premier = Repousser(pillard, horloge, ref echantillons, ref ici, versLeHeros, sens, partLivree);
                Assert.That(EnnemisEncaissentTests.FautesDuRecul(premier, sens, partLivree * ennemi.distanceDuRecul, ennemi.dureeDuRecul), Is.Empty,
                    "le premier recul du deuxième coup n'est pas le livré");

                float partDuPremier = heros.suiteDeLAttaque[0].impact.partDuRecul;
                banc.Choisir(cible - banc.Choisie);
                banc.Changer(-2);
                float part =heros.PartDuReculBornee(heros.suiteDeLAttaque[1].impact);
                Assert.That(part, Is.EqualTo(partLivree - 2 * reglages.lignes[cible].pas).Within(TOLERANCE), "le banc n'a pas réduit le recul du deuxième coup");
                Assert.That(heros.suiteDeLAttaque[0].impact.partDuRecul, Is.EqualTo(partDuPremier), "le recul du premier coup a bougé");
                var suivant = Repousser(pillard, horloge, ref echantillons, ref ici, versLeHeros, sens, part);
                Assert.That(EnnemisEncaissentTests.FautesDuRecul(suivant, sens, part * ennemi.distanceDuRecul, ennemi.dureeDuRecul), Is.Empty,
                    "le recul suivant ne lit pas la part changée");
                Assert.That(EnnemisEncaissentTests.FautesDuRecul(suivant, sens, partLivree * ennemi.distanceDuRecul, ennemi.dureeDuRecul), Is.Not.Empty,
                    "le recul suivant est encore celui du livré : l'essai ne prouve rien");
            }

            [Test]
            public void CombatSuspenduLeBancNeLitRien()
            {
                controle.SuspendreLeCombat(true);
                Appuyer(manette.selectButton);
                Assert.That(banc.Ouvert, Is.False, "combat suspendu, le bouton select ouvre le banc");
                controle.SuspendreLeCombat(false);
                Appuyer(manette.selectButton);
                Assert.That(banc.Ouvert, Is.True, "le combat repris, le bouton select n'ouvre pas le banc : l'essai ne prouve rien");
                float avant = heros.vitesseDeMarche;
                controle.SuspendreLeCombat(true);
                Appuyer(manette.dpad.right);
                Assert.That(heros.vitesseDeMarche, Is.EqualTo(avant), "combat suspendu, la croix change un chiffre");
                Assert.That(banc.Ouvert, Is.True);
            }

            [Test]
            public void EcrireDepuisLeBancOuvertPoseLeFichierEtFermeIlNEcritRien()
            {
                banc.Brancher();
                banc.Changer(1);
                Appuyer(manette.leftStickButton);
                Assert.That(File.Exists(fichier), Is.False, "panneau fermé, le clic du stick gauche écrit le fichier");
                Appuyer(manette.selectButton);
                Appuyer(manette.leftStickButton);
                Assert.That(File.Exists(fichier), Is.True, "panneau ouvert, le clic du stick gauche n'écrit pas le fichier");
                Assert.That(File.ReadAllText(fichier), Is.EqualTo(banc.Chiffres.Texte()));
                Assert.That(banc.Ecrit, Is.True);
                Assert.That(banc.Titre.text, Does.EndWith(BancDeReglage.MOT_ECRIT));
            }

            // Ce qui ne va pas avec le rectangle `banc` sur un écran de `largeur` × `hauteur` où le bandeau est à `bandeau`.
            static List<string> FautesDuRectangle(Rect banc, Rect bandeau, float largeur, float hauteur)
            {
                var fautes = new List<string>();
                if (banc.xMin < 0 || banc.yMin < 0 || banc.xMax > largeur || banc.yMax > hauteur) fautes.Add("le panneau sort de l'écran : " + banc);
                if (banc.Overlaps(bandeau)) fautes.Add("le panneau coupe le bandeau : " + banc + " contre " + bandeau);
                if (banc.yMax > bandeau.yMin) fautes.Add("le panneau n'est pas sous le bandeau");
                if (banc.width > bandeau.width) fautes.Add("le panneau est plus large que le bandeau");
                return fautes;
            }

            [TestCase(1600, 900)]
            [TestCase(1280, 800)]
            public void LeRectangleTientDansLEcranSousLeBandeau(int largeur, int hauteur)
            {
                var livreDuHeros = HerosTests.ReglageLivre();
                try
                {
                    var bandeau = BandeauDeLArene.Rectangle(livreDuHeros, largeur, hauteur);
                    var rectangle = BancDeReglage.Rectangle(BancLivre(), livreDuHeros, largeur, hauteur);
                    Assert.That(FautesDuRectangle(rectangle, bandeau, largeur, hauteur), Is.Empty);
                    reglages.ecartSousLeBandeau = -BandeauDeLArene.Taille(livreDuHeros).y;
                    Assert.That(FautesDuRectangle(BancDeReglage.Rectangle(reglages, livreDuHeros, largeur, hauteur), bandeau, largeur, hauteur), Is.Not.Empty,
                        "un panneau remonté sur le bandeau n'est pas vu");
                }
                finally
                {
                    Object.DestroyImmediate(livreDuHeros);
                }

                Appuyer(manette.selectButton);
                Assert.That(banc.Fond.rectTransform.sizeDelta, Is.EqualTo(BancDeReglage.Taille(reglages)), "le fond n'a pas la taille du rectangle");
            }

            [Test]
            public void LeBancDetruitRendLesChiffresLivresAuxTroisDonnees()
            {
                string avantDuHeros = JsonUtility.ToJson(heros), avantDeLEnnemi = JsonUtility.ToJson(ennemi), avantDeLaSalle = JsonUtility.ToJson(salle);
                Appuyer(manette.selectButton);
                for (int i = 0; i < reglages.lignes.Length; i++)
                {
                    banc.Changer(i % 2 == 0 ? 1 : -1);
                    Appuyer(manette.dpad.down);
                }
                Assert.That(JsonUtility.ToJson(heros), Is.Not.EqualTo(avantDuHeros), "aucun chiffre du héros n'a changé : l'essai ne prouve rien");
                Assert.That(JsonUtility.ToJson(ennemi), Is.Not.EqualTo(avantDeLEnnemi), "aucun chiffre du pillard n'a changé : l'essai ne prouve rien");
                Assert.That(JsonUtility.ToJson(salle), Is.Not.EqualTo(avantDeLaSalle), "aucun chiffre de la salle n'a changé : l'essai ne prouve rien");
                banc.Liberer();
                Assert.That(JsonUtility.ToJson(heros), Is.EqualTo(avantDuHeros), "le banc détruit n'a pas rendu les chiffres livrés au héros");
                Assert.That(JsonUtility.ToJson(ennemi), Is.EqualTo(avantDeLEnnemi), "le banc détruit n'a pas rendu les chiffres livrés au pillard");
                Assert.That(JsonUtility.ToJson(salle), Is.EqualTo(avantDeLaSalle), "le banc détruit n'a pas rendu les chiffres livrés à la salle");
                Assert.That(banc.Toile, Is.Null, "le banc détruit garde sa toile");
            }
        }

        // Le banc ouvert sur la durée du ralenti, devant la première salle jouée jusqu'à son dernier pillard : un cran change
        // la durée de la fin de salle qui suit (celle que le nettoyage lit), lue sur l'horloge audio, et la fin de salle d'avant
        // le cran n'a pas la même durée.
        public class FinDeSalleChangee : InputTestFixture
        {
            static readonly Vector3 AILLEURS = new Vector3(-1300, 0, 900);
            const double PAS = 1.0 / SalleLivreeEnEssai.IMAGES_PAR_TEMPS;
            const string CHAMP_DE_LA_DUREE = "dureeDuRalenti";
            // L'écart toléré entre une durée du ralenti et l'instant où il finit : l'horloge audio compte en échantillons entiers.
            const double TOLERANCE_DE_LA_DUREE = 1e-3;
            // Les images jouées après le nettoyage, au plus : un ralenti qui ne finit pas échoue au lieu de tourner.
            const int IMAGES_MAX = 1000;

            ReglagesDuHeros heros;
            ReglagesDeLEnnemi ennemi;
            ReglagesDeLaSalle salle;
            ReglagesDuBanc reglages;
            GameObject porteur;
            string fichier;

            public override void Setup()
            {
                base.Setup();
                Time.timeScale = 1f;
                heros = HerosTests.ReglageLivre();
                heros.name = NOM_DU_HEROS;
                ennemi = EnnemiTests.ReglageLivre();
                ennemi.name = NOM_DE_L_ENNEMI;
                salle = SalleEnSceneTests.ReglagesLivres();
                salle.name = NOM_DE_LA_SALLE;
                reglages = BancSurLesCopies(heros, ennemi, salle);
                fichier = Path.Combine(Path.GetTempPath(), "larsen-banc-" + Guid.NewGuid().ToString("N") + ".txt");
            }

            public override void TearDown()
            {
                Time.timeScale = 1f;
                if (porteur != null) Object.DestroyImmediate(porteur);
                Object.DestroyImmediate(heros);
                Object.DestroyImmediate(ennemi);
                Object.DestroyImmediate(salle);
                Object.DestroyImmediate(reglages);
                if (File.Exists(fichier)) File.Delete(fichier);
                base.TearDown();
            }

            // Joue la salle jusqu'à son nettoyage, le héros immobile dans le cercle, puis les images qui suivent : rend les secondes
            // réelles, sur l'horloge audio, entre le nettoyage et la première image où la fin de salle est finie.
            static double DureeDeLaFinDeSalle(SalleLivreeEnEssai essai)
            {
                var releve = FinDeSalleTests.JouerJusquAuDernier(essai);
                Assert.That(releve.Fautes, Is.Empty, string.Join("\n", releve.Fautes.Take(20)));
                FinDeSalleTests.Abattre(essai, essai.Salle.Ennemis[0]);
                double nettoyage = releve.Temps + PAS;
                FinDeSalleTests.Image(essai, nettoyage);
                Assert.That(essai.Salle.Etat, Is.EqualTo(EtatDeLaSalle.Nettoyee), "le dernier pillard abattu, la salle n'est pas nettoyée");
                Assert.That(essai.Salle.Fin.EnCours, Is.True, "le nettoyage ne fait pas partir la fin de salle : l'essai ne prouve rien");
                double t = nettoyage;
                for (int i = 0; essai.Salle.Fin.EnCours; i++)
                {
                    Assert.That(i, Is.LessThan(IMAGES_MAX), "le ralenti ne finit jamais");
                    t += PAS;
                    FinDeSalleTests.Image(essai, t);
                }
                return (t - nettoyage) * essai.DureeDUnTemps;
            }

            [Test]
            public void UnCranSurLaDureeDuRalentiChangeLaFinDeSalleSuivante()
            {
                double avant, image;
                using (var essai = new SalleLivreeEnEssai(PremiereSalleTests.TexteLivre(), salle, AILLEURS))
                {
                    avant = DureeDeLaFinDeSalle(essai);
                    // Une image du jeu, en secondes réelles : la durée se mesure à une image près.
                    image = essai.DureeDUnTemps * PAS;
                }
                Time.timeScale = 1f;
                Assert.That(avant, Is.EqualTo(salle.DureeDuRalenti).Within(TOLERANCE_DE_LA_DUREE + image),
                    "la fin de salle livrée ne dure pas la durée du ralenti livrée : l'essai ne prouve rien");

                using (var essai = new SalleLivreeEnEssai(PremiereSalleTests.TexteLivre(), salle, AILLEURS))
                {
                    porteur = new GameObject("Banc d'essai");
                    var banc = porteur.AddComponent<BancDeReglage>();
                    banc.heros = essai.Heros;
                    banc.reglages = reglages;
                    banc.UtiliserLeFichier(fichier);
                    banc.Brancher();
                    int cible = Array.FindIndex(reglages.lignes, l => l.champ == CHAMP_DE_LA_DUREE);
                    Assert.That(cible, Is.GreaterThanOrEqualTo(0), "la liste livrée n'a pas " + CHAMP_DE_LA_DUREE);
                    float livree = salle.DureeDuRalenti;
                    banc.Choisir(cible - banc.Choisie);
                    banc.Changer(2);
                    float voulue = livree + 2 * reglages.lignes[cible].pas;
                    Assert.That(salle.DureeDuRalenti, Is.EqualTo(voulue).Within(1e-5f), "le banc n'a pas allongé le ralenti");
                    Assert.That(banc.Chiffres.Change(cible), Is.True);

                    double apres = DureeDeLaFinDeSalle(essai);
                    Assert.That(apres, Is.EqualTo(voulue).Within(TOLERANCE_DE_LA_DUREE + image),
                        "la fin de salle suivante ne lit pas la durée du ralenti changée");
                    Assert.That(apres, Is.GreaterThan(avant + TOLERANCE_DE_LA_DUREE), "la fin de salle suivante n'est pas plus longue que la livrée");
                    banc.Liberer();
                }
            }
        }

        // Rejouer la première salle depuis le banc, dans la scène de la run montée loin de l'arène, horloge audio posée par le
        // test, clavier simulé par le paquet Input System. En plein combat de la première salle, le héros blessé, déplacé et en
        // plein coup, un chiffre changé au banc : F5, panneau fermé, ne fait rien ; panneau ouvert, le héros est à sa place
        // de départ, la vie pleine, libre ; une run neuve est partie ; la salle est en combat, ouverte au temps qui suit celui
        // de la pression, sans que le héros ait touché le cercle, et ses vagues entrent de nouveau ; le chiffre changé est
        // resté.
        public class RejouerLaSalle : RunEnSceneEnEssai
        {
            const string CHAMP_DU_DASH = "dureeDuDash";
            const int CRANS = 2;

            ReglagesDeLEnnemi ennemi;
            ReglagesDuBanc reglagesDuBanc;
            BancDeReglage banc;
            Keyboard clavier;
            string fichier;

            public override void Setup()
            {
                base.Setup();
                clavier = InputSystem.AddDevice<Keyboard>();
                ennemi = EnnemiTests.ReglageLivre();
                reglagesDuBanc = BancSurLesCopies(reglages, ennemi, reglagesDeLaSalle);
                aDetruire.Add(ennemi);
                aDetruire.Add(reglagesDuBanc);
                banc = Poser(new GameObject("Banc d'essai")).AddComponent<BancDeReglage>();
                banc.heros = controle;
                banc.relance = relance;
                banc.reglages = reglagesDuBanc;
                fichier = Path.Combine(Path.GetTempPath(), "larsen-banc-" + Guid.NewGuid().ToString("N") + ".txt");
                banc.UtiliserLeFichier(fichier);
                banc.Brancher();
                controle.Entrees.Activer();
            }

            public override void TearDown()
            {
                banc.Liberer();
                controle.Entrees.Dispose();
                if (File.Exists(fichier)) File.Delete(fichier);
                base.TearDown();
            }

            // Presse `touche` pour une image du banc, puis la relâche.
            void Appuyer(ButtonControl touche)
            {
                Press(touche);
                banc.Actualiser();
                Release(touche);
            }

            [Test]
            public void RejouerRemetLeHerosEtRouvreLaPremiereSalleSansLeCercleEtGardeLesChiffres()
            {
                UtiliserUnFichierDuJoueur(null);
                double entree = TEMPS_DE_L_ENTREE + 0.5;
                EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
                long premiereOuverture = salle.TempsDOuverture;
                int departs = run.Departs;
                for (int i = 0; salle.Ennemis.Count == 0; i++)
                {
                    Assert.That(i, Is.LessThan(TEMPS_MAX_PAR_SALLE / PAS), "aucun ennemi n'entre dans la première salle");
                    Image(atteint + PAS);
                }

                // Le héros quitte sa place, perd un point et frappe ; un chiffre change au banc.
                controle.Placer(relance.PlaceDeDepart + new Vector3(2, 0, 2));
                Physics.SyncTransforms();
                controle.Recevoir(1);
                Assert.That(controle.PointsDeVie, Is.LessThan(reglages.pointsDeVie));
                Assert.That(controle.Commander(ActionDuHeros.Attaque), Is.True);
                int cible = Array.FindIndex(reglagesDuBanc.lignes, l => l.champ == CHAMP_DU_DASH);
                Assert.That(cible, Is.GreaterThanOrEqualTo(0), "la liste livrée n'a pas " + CHAMP_DU_DASH);
                float livre = reglages.dureeDuDash;
                banc.Choisir(cible - banc.Choisie);
                banc.Changer(CRANS);
                float change = reglages.dureeDuDash;
                Assert.That(change, Is.Not.EqualTo(livre), "le banc n'a pas changé la durée du dash : l'essai ne prouve rien");

                // Panneau fermé, F5 ne relance rien.
                int relances = relance.Relances;
                Appuyer(clavier.f5Key);
                Assert.That(relance.Relances, Is.EqualTo(relances), "panneau fermé, F5 relance la salle");
                Assert.That(salle.Ennemis.Count, Is.GreaterThan(0));

                // Au milieu d'un temps, F5 panneau ouvert.
                double pression = Math.Floor(atteint) + 1.5;
                Image(pression);
                Appuyer(clavier.f1Key);
                Assert.That(banc.Ouvert, Is.True, "F1 n'ouvre pas le banc");
                Appuyer(clavier.f5Key);

                Assert.That(relance.Relances, Is.EqualTo(relances + 1), "F5 ne relance pas la salle");
                Assert.That(Vector3.Distance(controle.transform.position, relance.PlaceDeDepart), Is.LessThan(1e-3f), "le héros n'est pas à sa place de départ");
                Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie), "le héros n'a pas sa vie pleine");
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros n'est pas libre");
                Assert.That(salle.HerosDansLeCercle(), Is.False, "le héros est dans le cercle : l'essai ne prouve pas qu'il n'y passe pas");
                Assert.That(run.Departs, Is.EqualTo(departs + 1), "aucune run neuve n'est partie");
                Assert.That(run.Partie, Is.True);
                Assert.That(run.NumeroDeLaSalle, Is.EqualTo(1), "la run neuve n'est pas dans sa première salle");
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "la première salle ne s'est pas rouverte");
                Assert.That(salle.Ennemis.Count, Is.EqualTo(0), "la salle rejouée garde des ennemis");
                long attendue = premiereOuverture + (long)Math.Floor(pression) - (long)Math.Floor(entree);
                Assert.That(salle.TempsDOuverture, Is.EqualTo(attendue), "la salle ne s'ouvre pas sur le temps qui suit la pression");
                Assert.That(reglages.dureeDuDash, Is.EqualTo(change), "rejouer a rendu le chiffre livré");
                Assert.That(banc.Chiffres.Change(cible), Is.True);

                for (int i = 0; salle.VaguesParties == 0; i++)
                {
                    Assert.That(i, Is.LessThan(TEMPS_MAX_PAR_SALLE / PAS), "la salle rejouée ne fait entrer aucune vague");
                    Image(atteint + PAS);
                    Assert.That(salle.HerosDansLeCercle(), Is.False);
                }
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat));
            }
        }
    }
}
