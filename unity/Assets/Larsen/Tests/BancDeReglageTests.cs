using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le banc de réglage, ses chiffres et son fichier, sans scène : une liste de lignes sur des copies des réglages livrés du
    // héros et du pillard, aux bornes tirées des chiffres livrés. Chaque ligne nomme un champ qui existe, avec un pas et des
    // bornes sous le plafond de sa donnée ; un chiffre poussé au-delà de sa borne y reste ; le fichier écrit puis relu rend
    // les mêmes chiffres, ne porte que ceux qui diffèrent du livré, et ce qu'il porte d'illisible est dit et ignoré. Une
    // liste vide, un champ inconnu et un plafond dépassé sont vus. La liste livrée, elle, se charge sans faute, nomme chacun
    // de ses 46 champs dans l'ordre de l'écran, sur l'un des deux réglages livrés, et ne montre ni dégâts ni vie.
    public class BancDeReglageTests
    {
        const string CHEMIN_DU_BANC = "Assets/Larsen/Ecrans/ReglagesDuBanc.asset";
        const string NOM_DU_HEROS = "ReglagesDuHeros";
        const string NOM_DE_L_ENNEMI = "ReglagesDeLEnnemi";
        // Les bornes des lignes d'essai, en part du chiffre livré.
        const float PART_DU_MINIMUM = 0.5f;
        const float PART_DU_MAXIMUM = 2f;
        // Le pas des lignes d'essai, en part du chiffre livré.
        const float PART_DU_PAS = 0.1f;
        // Assez de crans pour sortir de n'importe quelle borne.
        const int TROP_DE_CRANS = 1000;

        ReglagesDuHeros heros;
        ReglagesDeLEnnemi ennemi;
        ReglagesDuBanc banc;
        string fichier;

        [SetUp]
        public void Preparer()
        {
            heros = HerosTests.ReglageLivre();
            heros.name = NOM_DU_HEROS;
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
                Assert.That(chemin, Is.EqualTo(HerosTests.CHEMIN_DU_REGLAGE).Or.EqualTo(EnnemiTests.CHEMIN_DU_REGLAGE),
                    "la ligne " + (i + 1) + " ne porte sur aucun des deux réglages livrés");
                cles[i] = chiffres.Cle(i);
            }
            Assert.That(cles, Is.EqualTo(CLES_ATTENDUES));
        }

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
    }
}
