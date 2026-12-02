using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Garde la section « Le décor du Studio » de docs/REGLES.md et l'asset des réglages du décor
    // (`ReglagesDuDecor.asset`, lu par l'habilleur du Studio au lancement).
    //   - La sous-section « Les réglages du décor » a une ligne par champ chiffré de l'asset, `placesDesPiliers` case
    //     par case (`placesDesPiliers[0].x`, `placesDesPiliers[0].y`). Un champ de l'asset sans ligne, une ligne qui
    //     parle d'un champ qui n'existe pas et une valeur qui diffère sont des fautes.
    //   - Le côté et l'épaisseur du socle, le côté et la hauteur d'un pilier sont tous réglés : aucun n'est à 0. Les
    //     coordonnées des piliers sont des points du sol, que 0 ou une valeur négative règle aussi.
    //   - La liste des piliers existe et a au moins une place : sans elle, le décor n'aurait rien à poser.
    // La comparaison, le contrôle des champs positifs et celui de la liste sont des fonctions prouvées sur le vrai
    // tableau dont une valeur est changée ou une ligne retirée, et sur une copie de l'asset altérée : le contrôle sait
    // échouer.
    public class ReglagesDuDecorTests
    {
        public const string CHEMIN_DES_REGLAGES = "Assets/Larsen/Studio/Resources/ReglagesDuDecor.asset";

        const string TITRE_DE_LA_SECTION = "## Le décor du Studio";
        const string TITRE_DES_REGLAGES = "### Les réglages du décor";

        // Les champs qui règlent une taille : chacun doit être strictement positif.
        static readonly string[] CHAMPS_POSITIFS = { "coteDuSocle", "epaisseurDuSocle", "coteDUnPilier", "hauteurDUnPilier" };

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
        static string SousSectionLivree()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DE_LA_SECTION);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DE_LA_SECTION + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, TITRE_DES_REGLAGES);
            Assert.That(sousSection, Is.Not.Null, "la section « Le décor du Studio » n'a pas de sous-section « " + TITRE_DES_REGLAGES + " »");
            return sousSection;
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
        [TestCase("placesDesPiliers[2].x", "6 m", TestName = "UneCoordonneeFausseDUnPilierEstVue")]
        [TestCase("placesDesPiliers[0].y", "beaucoup", TestName = "UneValeurSansNombreEstVue")]
        public void UneValeurFausseDuTableauEstVue(string champ, string valeur)
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionLivree());
            Assert.That(tableau.ContainsKey(champ), Is.True, "la ligne `" + champ + "` manque au tableau : le test ne prouve rien");
            tableau[champ] = valeur;
            var fautes = ReglesDuHerosTests.Fautes(tableau, Champs(ReglagesLivres()));
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith(champ + " :"));
        }

        [TestCase("hauteurDUnPilier")]
        [TestCase("placesDesPiliers[3].x")]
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
            tableau.Add("placesDesPiliers[9].x", "1 m");
            var fautes = ReglesDuHerosTests.Fautes(tableau, Champs(ReglagesLivres()));
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("placesDesPiliers[9].x :"));
        }

        [Test]
        public void UneValeurDeLAssetChangeeEstVue()
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionLivree());
            var reglages = Copie();
            reglages.epaisseurDuSocle += 0.1f;
            reglages.placesDesPiliers[1].y += 1f;
            var fautes = ReglesDuHerosTests.Fautes(tableau, Champs(reglages));
            Assert.That(fautes, Has.Count.EqualTo(2), string.Join("\n", fautes));
            Assert.That(fautes, Has.Some.StartWith("epaisseurDuSocle :"));
            Assert.That(fautes, Has.Some.StartWith("placesDesPiliers[1].y :"));
        }

        [Test]
        public void UnePlaceDeTropDansLAssetEstVue()
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionLivree());
            var reglages = Copie();
            reglages.placesDesPiliers = reglages.placesDesPiliers.Append(new Vector2(0f, 12f)).ToArray();
            var fautes = ReglesDuHerosTests.Fautes(tableau, Champs(reglages));
            Assert.That(fautes, Has.Count.EqualTo(2), string.Join("\n", fautes));
            Assert.That(fautes, Has.All.Contains("placesDesPiliers[" + (reglages.placesDesPiliers.Length - 1) + "]"));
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
            reglages.hauteurDUnPilier = -1f;
            Assert.That(NonRegles(reglages), Is.EquivalentTo(new[] { "coteDuSocle", "hauteurDUnPilier" }));
        }

        [Test]
        public void LaListeDesPiliersNEstPasVide()
        {
            var faute = FauteDesPiliers(ReglagesLivres());
            Assert.That(faute, Is.Null, faute);
        }

        [Test]
        public void UneListeDePiliersVideOuAbsenteEstVue()
        {
            var reglages = Copie();
            reglages.placesDesPiliers = new Vector2[0];
            Assert.That(FauteDesPiliers(reglages), Is.Not.Null, "une liste vide passe le contrôle");
            reglages.placesDesPiliers = null;
            Assert.That(FauteDesPiliers(reglages), Is.Not.Null, "une liste absente passe le contrôle");
        }

        // ----- la lecture -----

        // Les champs chiffrés de l'asset : ceux que la lecture générale connaît, plus chaque place de pilier en `.x`
        // et `.y` (un tableau de `Vector2` n'est pas lu par `ChampsChiffres`).
        static List<(string champ, float valeur)> Champs(ReglagesDuDecor reglages)
        {
            var champs = ReglesDuHerosTests.ChampsChiffres(reglages);
            var places = reglages.placesDesPiliers ?? new Vector2[0];
            for (int i = 0; i < places.Length; i++)
            {
                champs.Add(("placesDesPiliers[" + i + "].x", places[i].x));
                champs.Add(("placesDesPiliers[" + i + "].y", places[i].y));
            }
            return champs;
        }

        // Les champs de taille qui ne sont pas strictement positifs.
        static List<string> NonRegles(ReglagesDuDecor reglages) =>
            Champs(reglages).Where(c => CHAMPS_POSITIFS.Contains(c.champ) && !(c.valeur > 0)).Select(c => c.champ).ToList();

        // La faute de la liste des piliers, ou null si elle a au moins une place.
        static string FauteDesPiliers(ReglagesDuDecor reglages) =>
            reglages.placesDesPiliers == null || reglages.placesDesPiliers.Length == 0
                ? "la liste `placesDesPiliers` est vide ou absente : le décor n'aurait aucun pilier à poser"
                : null;
    }
}
