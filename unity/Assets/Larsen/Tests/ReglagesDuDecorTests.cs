using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Garde la section « Le décor du Studio » de docs/REGLES.md et les deux assets qui la règlent : les réglages du décor
    // (`ReglagesDuDecor.asset`, lu par l'habilleur du Studio au lancement) et le décor des salles
    // (`DecorDesSalles.asset`, lu par le poseur du décor).
    //   - La sous-section « Les réglages du décor » a une ligne par champ chiffré de l'asset. Un champ de l'asset sans
    //     ligne, une ligne qui parle d'un champ qui n'existe pas et une valeur qui diffère sont des fautes.
    //   - Le côté et l'épaisseur du socle sont réglés : aucun n'est à 0.
    //   - La sous-section « Le décor des salles » a une ligne par champ chiffré du décor des salles : les plafonds (décors,
    //     feux, murets et hauteurs d'un muret), l'écart de clarté du sol d'un enclos, la lumière d'un feu, et le côté, la
    //     hauteur et l'épaisseur de chaque gabarit (`gabarits[<clé>].cote`, `.hauteur`, `.epaisseur`). Les places et les
    //     enclos ne sont pas dans le tableau. Mêmes fautes ; aucun plafond, aucune lumière ni aucune dimension de gabarit
    //     n'est à 0.
    // La comparaison et le contrôle des champs positifs sont des fonctions prouvées sur le vrai tableau dont une valeur
    // est changée ou une ligne retirée, et sur une copie de l'asset altérée : le contrôle sait échouer.
    public class ReglagesDuDecorTests
    {
        public const string CHEMIN_DES_REGLAGES = "Assets/Larsen/Studio/Resources/ReglagesDuDecor.asset";

        const string TITRE_DE_LA_SECTION = "## Le décor du Studio";
        const string TITRE_DES_REGLAGES = "### Les réglages du décor";
        const string TITRE_DU_DECOR_DES_SALLES = "### Le décor des salles";

        // Les champs qui règlent une taille : chacun doit être strictement positif.
        static readonly string[] CHAMPS_POSITIFS = { "coteDuSocle", "epaisseurDuSocle" };

        // Les champs chiffrés du décor des salles que le tableau doit porter : chacun est strictement positif.
        static readonly string[] CHAMPS_DU_DECOR_DES_SALLES =
        {
            "decorsParSalleAuPlus", "feuxParSalleAuPlus", "muretsAuPlus", "hauteurDUnMuretCoteCameraAuPlus", "hauteurDUnMuretAuPlus",
            "contrasteDuSol", "porteeDUnFeu", "intensiteDUnFeu", "hauteurDeLaLumiereDUnFeu",
            "gabarits[decor:tertre].cote", "gabarits[decor:tertre].hauteur", "gabarits[decor:tertre].epaisseur",
            "gabarits[decor:feu-funeraire].cote", "gabarits[decor:feu-funeraire].hauteur", "gabarits[decor:feu-funeraire].epaisseur",
            "gabarits[decor:pilier-ampli].cote", "gabarits[decor:pilier-ampli].hauteur", "gabarits[decor:pilier-ampli].epaisseur",
            "gabarits[decor:muret].cote", "gabarits[decor:muret].hauteur", "gabarits[decor:muret].epaisseur",
        };

        readonly List<Object> aDetruire = new List<Object>();

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
        }

        // Les réglages livrés : l'asset du dossier Resources, tel que le jeu le charge.
        public static ReglagesDuDecor ReglagesLivres()
        {
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDuDecor>(CHEMIN_DES_REGLAGES);
            Assert.That(reglages, Is.Not.Null, "les réglages du décor ne sont pas à " + CHEMIN_DES_REGLAGES);
            return reglages;
        }

        static string CheminDesRegles => Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");

        // Le texte de la sous-section des réglages, lue dans docs/REGLES.md.
        static string SousSectionLivree() => SousSectionLivree(TITRE_DES_REGLAGES);

        // Le texte de la sous-section de titre `titre` de la section du décor, lue dans docs/REGLES.md.
        static string SousSectionLivree(string titre)
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DE_LA_SECTION);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DE_LA_SECTION + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, titre);
            Assert.That(sousSection, Is.Not.Null, "la section « Le décor du Studio » n'a pas de sous-section « " + titre + " »");
            return sousSection;
        }

        DecorDesSalles CopieDuDecorDesSalles()
        {
            var copie = Object.Instantiate(DecorDesSallesTests.DecorLivre());
            aDetruire.Add(copie);
            return copie;
        }

        ReglagesDuDecor Copie()
        {
            var copie = Object.Instantiate(ReglagesLivres());
            aDetruire.Add(copie);
            return copie;
        }

        [Test]
        public void LeTableauDesReglagesDuDecorEstEgalALAsset()
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionLivree());
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la sous-section « Les réglages du décor » : le contrôle ne prouve rien");

            var champs = Champs(ReglagesLivres());
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");

            var fautes = ReglesDuHerosTests.Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau du décor de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        [TestCase("coteDuSocle", "9 m", TestName = "UneValeurFausseDuSocleEstVue")]
        [TestCase("epaisseurDuSocle", "0,8 m", TestName = "UneEpaisseurFausseDuSocleEstVue")]
        [TestCase("coteDuSocle", "beaucoup", TestName = "UneValeurSansNombreEstVue")]
        public void UneValeurFausseDuTableauEstVue(string champ, string valeur)
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionLivree());
            Assert.That(tableau.ContainsKey(champ), Is.True, "la ligne `" + champ + "` manque au tableau : le test ne prouve rien");
            tableau[champ] = valeur;
            var fautes = ReglesDuHerosTests.Fautes(tableau, Champs(ReglagesLivres()));
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith(champ + " :"));
        }

        [TestCase("coteDuSocle")]
        [TestCase("epaisseurDuSocle")]
        public void UneLigneRetireeDuTableauEstVue(string champ)
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionLivree());
            Assert.That(tableau.Remove(champ), Is.True, "la ligne `" + champ + "` manque au tableau : le test ne prouve rien");
            var fautes = ReglesDuHerosTests.Fautes(tableau, Champs(ReglagesLivres()));
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith(champ + " :"));
        }

        [Test]
        public void UneLigneQueLAssetNAPasEstVue()
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionLivree());
            tableau.Add("hauteurDuSocle", "1 m");
            var fautes = ReglesDuHerosTests.Fautes(tableau, Champs(ReglagesLivres()));
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("hauteurDuSocle :"));
        }

        [Test]
        public void UneValeurDeLAssetChangeeEstVue()
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionLivree());
            var reglages = Copie();
            reglages.epaisseurDuSocle += 0.1f;
            reglages.coteDuSocle += 1f;
            var fautes = ReglesDuHerosTests.Fautes(tableau, Champs(reglages));
            Assert.That(fautes, Has.Count.EqualTo(2), string.Join("\n", fautes));
            Assert.That(fautes, Has.Some.StartWith("epaisseurDuSocle :"));
            Assert.That(fautes, Has.Some.StartWith("coteDuSocle :"));
        }

        [Test]
        public void AucunChampNEstLaisseAZero()
        {
            var reglages = ReglagesLivres();
            var champs = Champs(reglages);
            Assert.That(champs.Select(c => c.champ), Is.SupersetOf(CHAMPS_POSITIFS), "un champ de taille n'est pas relevé : le contrôle ne prouve rien");

            var nonRegles = NonRegles(reglages);
            Assert.That(nonRegles, Is.Empty, "champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));
        }

        [Test]
        public void UnChampDeTailleANulEstVu()
        {
            var reglages = Copie();
            reglages.coteDuSocle = 0f;
            reglages.epaisseurDuSocle = -1f;
            Assert.That(NonRegles(reglages), Is.EquivalentTo(new[] { "coteDuSocle", "epaisseurDuSocle" }));
        }

        // ----- le décor des salles -----

        // Rouge d'abord : le tableau du décor des salles est égal à l'asset, et chaque champ attendu y est lu.
        [Test]
        public void LeTableauDuDecorDesSallesEstEgalALAsset()
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionLivree(TITRE_DU_DECOR_DES_SALLES));
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la sous-section « Le décor des salles » : le contrôle ne prouve rien");

            var champs = ChampsDuDecorDesSalles(DecorDesSallesTests.DecorLivre());
            Assert.That(champs.Select(c => c.champ), Is.SupersetOf(CHAMPS_DU_DECOR_DES_SALLES), "un champ du décor des salles n'est pas relevé : le contrôle ne prouve rien");

            var fautes = ReglesDuHerosTests.Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau du décor des salles de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        // Les champs chiffrés ne sont comptés qu'une fois : la lecture générale ignore les tableaux de classes, et chaque
        // gabarit n'est lu que par `ChampsDuDecorDesSalles`.
        [Test]
        public void ChaqueChampDuDecorDesSallesEstLuUneSeuleFois()
        {
            var noms = ChampsDuDecorDesSalles(DecorDesSallesTests.DecorLivre()).Select(c => c.champ).ToList();
            Assert.That(noms, Is.Unique);
            Assert.That(noms, Is.EquivalentTo(CHAMPS_DU_DECOR_DES_SALLES));
        }

        [TestCase("decorsParSalleAuPlus", "20", TestName = "UnPlafondFauxDuDecorDesSallesEstVu")]
        [TestCase("gabarits[decor:tertre].cote", "9 m", TestName = "UneCoteFausseDeGabaritEstVue")]
        [TestCase("gabarits[decor:muret].epaisseur", "2 m", TestName = "UneEpaisseurFausseDuMuretEstVue")]
        [TestCase("muretsAuPlus", "12", TestName = "UnPlafondDeMuretsFauxEstVu")]
        [TestCase("porteeDUnFeu", "beaucoup", TestName = "UneValeurSansNombreDuDecorDesSallesEstVue")]
        public void UneValeurFausseDuTableauDuDecorDesSallesEstVue(string champ, string valeur)
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionLivree(TITRE_DU_DECOR_DES_SALLES));
            Assert.That(tableau.ContainsKey(champ), Is.True, "la ligne `" + champ + "` manque au tableau : le test ne prouve rien");
            tableau[champ] = valeur;
            var fautes = ReglesDuHerosTests.Fautes(tableau, ChampsDuDecorDesSalles(DecorDesSallesTests.DecorLivre()));
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith(champ + " :"));
        }

        [TestCase("gabarits[decor:feu-funeraire].hauteur")]
        [TestCase("intensiteDUnFeu")]
        [TestCase("hauteurDUnMuretCoteCameraAuPlus")]
        [TestCase("contrasteDuSol")]
        public void UneLigneRetireeDuTableauDuDecorDesSallesEstVue(string champ)
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionLivree(TITRE_DU_DECOR_DES_SALLES));
            Assert.That(tableau.Remove(champ), Is.True, "la ligne `" + champ + "` manque au tableau : le test ne prouve rien");
            var fautes = ReglesDuHerosTests.Fautes(tableau, ChampsDuDecorDesSalles(DecorDesSallesTests.DecorLivre()));
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith(champ + " :"));
        }

        [Test]
        public void UneLigneQueLeDecorDesSallesNAPasEstVue()
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionLivree(TITRE_DU_DECOR_DES_SALLES));
            tableau.Add("gabarits[decor:torche].cote", "1 m");
            var fautes = ReglesDuHerosTests.Fautes(tableau, ChampsDuDecorDesSalles(DecorDesSallesTests.DecorLivre()));
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("gabarits[decor:torche].cote :"));
        }

        [Test]
        public void UneValeurDeLAssetDuDecorDesSallesChangeeEstVue()
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionLivree(TITRE_DU_DECOR_DES_SALLES));
            var decor = CopieDuDecorDesSalles();
            decor.intensiteDUnFeu += 1f;
            decor.GabaritDe("decor:pilier-ampli").hauteur += 1f;
            var fautes = ReglesDuHerosTests.Fautes(tableau, ChampsDuDecorDesSalles(decor));
            Assert.That(fautes, Has.Count.EqualTo(2), string.Join("\n", fautes));
            Assert.That(fautes, Has.Some.StartWith("intensiteDUnFeu :"));
            Assert.That(fautes, Has.Some.StartWith("gabarits[decor:pilier-ampli].hauteur :"));
        }

        [Test]
        public void AucunChampDuDecorDesSallesNEstLaisseAZero()
        {
            var decor = DecorDesSallesTests.DecorLivre();
            Assert.That(ChampsDuDecorDesSalles(decor).Select(c => c.champ), Is.SupersetOf(CHAMPS_DU_DECOR_DES_SALLES), "un champ du décor des salles n'est pas relevé : le contrôle ne prouve rien");
            var nonRegles = NonReglesDuDecorDesSalles(decor);
            Assert.That(nonRegles, Is.Empty, "champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));
        }

        [Test]
        public void UnChampDuDecorDesSallesANulEstVu()
        {
            var decor = CopieDuDecorDesSalles();
            decor.GabaritDe("decor:tertre").cote = 0f;
            decor.GabaritDe("decor:pilier-ampli").hauteur = 0f;
            decor.feuxParSalleAuPlus = 0;
            Assert.That(NonReglesDuDecorDesSalles(decor), Is.EquivalentTo(new[] { "gabarits[decor:tertre].cote", "gabarits[decor:pilier-ampli].hauteur", "feuxParSalleAuPlus" }));
        }

        // Une épaisseur de gabarit ou un plafond de murets à 0 est vu.
        [Test]
        public void UneEpaisseurOuUnPlafondDeMuretsANulEstVu()
        {
            var decor = CopieDuDecorDesSalles();
            decor.GabaritDe("decor:muret").epaisseur = 0f;
            decor.muretsAuPlus = 0;
            Assert.That(NonReglesDuDecorDesSalles(decor), Is.EquivalentTo(new[] { "gabarits[decor:muret].epaisseur", "muretsAuPlus" }));
        }

        // ----- la lecture -----

        // Les champs chiffrés de l'asset, tels que la lecture générale les connaît.
        static List<(string champ, float valeur)> Champs(ReglagesDuDecor reglages) => ReglesDuHerosTests.ChampsChiffres(reglages);

        // Les champs de taille qui ne sont pas strictement positifs.
        static List<string> NonRegles(ReglagesDuDecor reglages) =>
            Champs(reglages).Where(c => CHAMPS_POSITIFS.Contains(c.champ) && !(c.valeur > 0)).Select(c => c.champ).ToList();

        // Les champs chiffrés du décor des salles : ceux que la lecture générale connaît (les plafonds, l'écart de clarté du
        // sol et la lumière d'un feu ; elle ignore les textes et les tableaux de classes, `salles`, `enclos` et `gabarits`),
        // puis le côté, la hauteur et l'épaisseur de chaque gabarit, nommés `gabarits[<clé>].cote`, `.hauteur` et
        // `.epaisseur`.
        static List<(string champ, float valeur)> ChampsDuDecorDesSalles(DecorDesSalles decor)
        {
            var champs = ReglesDuHerosTests.ChampsChiffres(decor);
            foreach (var gabarit in decor.gabarits ?? new GabaritDUneCle[0])
            {
                if (gabarit == null) continue;
                champs.Add(("gabarits[" + gabarit.cle + "].cote", gabarit.cote));
                champs.Add(("gabarits[" + gabarit.cle + "].hauteur", gabarit.hauteur));
                champs.Add(("gabarits[" + gabarit.cle + "].epaisseur", gabarit.epaisseur));
            }
            return champs;
        }

        // Les champs du décor des salles qui ne sont pas strictement positifs.
        static List<string> NonReglesDuDecorDesSalles(DecorDesSalles decor) =>
            ChampsDuDecorDesSalles(decor).Where(c => !(c.valeur > 0)).Select(c => c.champ).ToList();
    }
}
