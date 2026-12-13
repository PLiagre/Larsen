using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'ambiance du second lieu, les Orgues, existe en données : `AmbianceDesOrgues.asset`, du type des réglages de l'arène.
    // Le test garde ce que la règle en dit : l'asset est entièrement réglé et a ses quatre teintes de section ; toutes ses
    // couleurs sont froides ou de cuivre pâle et aucune ne se lit comme le danger, au repos comme au sommet du battement ;
    // la zone du danger tranche sur le sol éclairé dans chaque ambiance et chaque teinte, au creux et au sommet ; et le
    // tableau « L'ambiance des Orgues » de docs/REGLES.md dit, valeur par valeur, ce que dit l'asset. Le calcul du contraste, la
    // famille du danger et la comparaison du tableau sont ceux de l'arène, appelés sur cet asset.
    public class AmbianceDesOrguesTests
    {
        public const string CHEMIN = "Assets/Larsen/Ambiance/AmbianceDesOrgues.asset";

        const string TITRE_DE_LA_SECTION = "## L'ambiance";
        const string TITRE_DES_ORGUES = "### L'ambiance des Orgues";

        // Une teinte par section du morceau du sonneur : le compte se lit dans l'asset du morceau, jamais dans le test. Un
        // morceau sans section ne prouve rien : le contrôle échoue.
        static int TeintesAttendues()
        {
            var morceau = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(MorceauDuSonneurTests.CHEMIN_DU_MORCEAU);
            Assert.That(morceau, Is.Not.Null, "le morceau du sonneur n'est pas à " + MorceauDuSonneurTests.CHEMIN_DU_MORCEAU);
            Assert.That(morceau.sections, Is.Not.Null.And.Not.Empty, "le morceau du sonneur n'a aucune section : le contrôle ne prouve rien");
            return morceau.sections.Length;
        }

        static ReglagesDeLAmbiance Livree()
        {
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDeLAmbiance>(CHEMIN);
            Assert.That(reglages, Is.Not.Null, "l'ambiance des Orgues n'est pas à " + CHEMIN);
            return reglages;
        }

        // Toutes les couleurs que l'asset peut montrer : les trois de chaque ambiance, puis chaque teinte de section.
        static List<(string ou, Color couleur)> Couleurs(ReglagesDeLAmbiance reglages)
        {
            var lues = new List<(string ou, Color couleur)>();
            foreach (var (nom, ambiance) in new[] { ("salle", reglages.salle), ("halte", reglages.halte), ("boss", reglages.boss) })
            {
                lues.Add((nom + " couleurDeLaLumiere", ambiance.couleurDeLaLumiere));
                lues.Add((nom + " couleurAmbiante", ambiance.couleurAmbiante));
                lues.Add((nom + " lueurDuDecor", ambiance.lueurDuDecor));
            }
            for (int i = 0; i < reglages.teintesDesSections.Length; i++)
                lues.Add(("teintesDesSections[" + i + "]", reglages.teintesDesSections[i]));
            return lues;
        }

        // Les couleurs qui montent avec le battement (l'éclairage ambiant et la lueur du décor), au plafond du battement.
        static List<(string ou, Color couleur)> AuSommet(IEnumerable<(string ou, Color couleur)> lues, float amplitudeMaximale)
        {
            float sommet = 1 + amplitudeMaximale;
            return lues.Where(l => l.ou.EndsWith("couleurAmbiante") || l.ou.EndsWith("lueurDuDecor"))
                .Select(l => (l.ou + " au sommet du battement", couleur: new Color(l.couleur.r * sommet, l.couleur.g * sommet, l.couleur.b * sommet, l.couleur.a)))
                .ToList();
        }

        [Test]
        public void LAmbianceDesOrguesSeChargeEtEstEntierementReglee()
        {
            var reglages = Livree();
            var fautes = reglages.Fautes();
            Assert.That(fautes, Is.Empty, "l'ambiance des Orgues a des fautes :\n" + string.Join("\n", fautes));
            Assert.That(reglages.teintesDesSections, Has.Length.EqualTo(TeintesAttendues()), "l'ambiance des Orgues n'a pas une teinte par section du morceau du sonneur");
        }

        // Aucune couleur ne se lit comme le danger, au repos et au sommet du battement ; un vert-de-gris vif et une lumière
        // verte le seraient, et un relevé vide échoue.
        [Test]
        public void AucuneCouleurDesOrguesNEstDeLaFamilleDuDanger()
        {
            var reglages = Livree();
            var lues = Couleurs(reglages);
            Assert.That(lues, Has.Count.EqualTo(3 * 3 + TeintesAttendues()), "le parcours ne lit pas toutes les couleurs de l'asset : il ne prouve rien");
            Assert.That(lues.Select(c => c.couleur.a), Is.All.GreaterThan(0f), "une couleur des Orgues est transparente : le contrôle ne prouve rien");
            var auSommet = AuSommet(lues, reglages.amplitudeMaximale);
            Assert.That(auSommet, Has.Count.EqualTo(6), "le sommet du battement ne juge pas les six couleurs qui montent avec lui");
            var danger = CouleurDuDangerTests.CouleurDuDanger();
            var fautes = CouleurDuDangerTests.Fautes(lues.Concat(auSommet), danger);
            Assert.That(fautes, Is.Empty, "des couleurs des Orgues se lisent comme le danger :\n" + string.Join("\n", fautes));

            var forgees = new List<(string ou, Color couleur)>
            {
                ("vert-de-gris vif", new Color(0.2f, 0.7f, 0.55f)),
                ("lumière verte", new Color(0.3f, 1, 0.5f)),
            };
            Assert.That(CouleurDuDangerTests.Fautes(forgees, danger), Has.Count.EqualTo(2), "un vert-de-gris vif ou une lumière verte n'est pas vu");
            Assert.That(CouleurDuDangerTests.Fautes(new List<(string ou, Color couleur)>(), danger), Has.Count.EqualTo(1), "un relevé vide passe");
        }

        [Test]
        public void DansChaqueAmbianceDesOrguesLaZoneDuDangerTrancheSurLeSol()
        {
            var scene = ContrasteDuDangerTests.LireLaScene();
            var danger = ContrasteDuDangerTests.LeDanger();
            var r = Livree();
            Assert.That(scene.cosinus, Is.GreaterThan(0), "la lumière de l'ambiance n'éclaire pas le sol : le contrôle ne prouve rien");

            var cas = ContrasteDuDangerTests.Cas(r, scene.sol, danger, scene.cosinus);
            TestContext.WriteLine(string.Join("\n", cas.Select(c => c.ou + " : " + c.contraste.ToString("0.00"))));
            Assert.That(cas, Has.Count.EqualTo(2 * (2 + r.teintesDesSections.Length)), "tous les lieux et toutes les teintes ne sont pas jugés");
            var fautes = ContrasteDuDangerTests.Fautes(r, scene.sol, danger, scene.cosinus);
            Assert.That(fautes, Is.Empty, "la zone du danger ne tranche plus assez sur le sol :\n" + string.Join("\n", fautes));

            // Le battement éclaire le sol : au sommet, le contraste est plus dur à tenir qu'au creux.
            var salle = cas.Where(c => c.ou.StartsWith("salle")).Select(c => c.contraste).ToList();
            Assert.That(salle, Has.Count.EqualTo(2));
            Assert.That(salle[1], Is.LessThan(salle[0]), "le sommet du battement ne change pas le contraste : il n'est pas jugé");
        }

        // Une salle forgée dont la lumière et l'éclairage ambiant ont la couleur du danger, assez forts pour que le sol s'en
        // approche : le contrôle la refuse, et ne refuse qu'elle.
        [Test]
        public void UneAmbianceDesOrguesForgeeTropProcheDuDangerEchoue()
        {
            var scene = ContrasteDuDangerTests.LireLaScene();
            var danger = ContrasteDuDangerTests.LeDanger();
            var r = Object.Instantiate(Livree());
            try
            {
                var couleur = danger.GetColor("_BaseColor");
                couleur.a = 1;
                r.salle.couleurDeLaLumiere = couleur;
                r.salle.intensiteDeLaLumiere = 30;
                r.salle.couleurAmbiante = couleur;
                var fautes = ContrasteDuDangerTests.Fautes(r, scene.sol, danger, scene.cosinus);
                Assert.That(fautes, Has.Count.EqualTo(2), "la salle forgée n'est pas refusée au creux et au sommet :\n" + string.Join("\n", fautes));
                Assert.That(fautes, Has.All.StartsWith("salle"), "une autre ambiance que la salle forgée est refusée");
            }
            finally
            {
                Object.DestroyImmediate(r);
            }
        }

        // Le tableau des Orgues, lu dans docs/REGLES.md : le texte de la sous-section, qui échoue si la section ou la
        // sous-section manque.
        static string TexteDesOrgues()
        {
            string chemin = ReglesDuHerosTests.CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DE_LA_SECTION);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DE_LA_SECTION + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, TITRE_DES_ORGUES);
            Assert.That(sousSection, Is.Not.Null, "la section « L'ambiance » n'a pas de sous-section « " + TITRE_DES_ORGUES + " »");
            return sousSection;
        }

        [Test]
        public void LeTableauDesOrguesEstEgalALAsset()
        {
            var tableau = ReglesDuHerosTests.Tableau(TexteDesOrgues());
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau (| réglage | `champ` | valeur |) dans la sous-section « L'ambiance des Orgues » : le contrôle ne prouve rien");

            var champs = ReglesDeLAmbianceTests.ChampsDeLAmbiance(Livree());
            Assert.That(champs, Is.Not.Empty, "aucun champ lu dans l'asset : le contrôle ne prouve rien");
            Assert.That(tableau, Has.Count.EqualTo(champs.Count), "le tableau n'a pas une ligne par valeur de l'asset");

            var fautes = ReglesDeLAmbianceTests.Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau de docs/REGLES.md dit autre chose que l'asset des Orgues :\n" + string.Join("\n", fautes));
        }

        // Le contrôle sait échouer : le tableau des Orgues n'est pas celui de l'arène.
        [Test]
        public void LeTableauDesOrguesNEstPasCeluiDeLArene()
        {
            var tableau = ReglesDuHerosTests.Tableau(TexteDesOrgues());
            var arene = ReglagesDeLAmbianceTests.ReglagesLivres();
            var fautes = ReglesDeLAmbianceTests.Fautes(tableau, ReglesDeLAmbianceTests.ChampsDeLAmbiance(arene));
            Assert.That(fautes, Is.Not.Empty, "le tableau des Orgues est égal à l'asset de l'arène : la comparaison ne voit rien");
        }
    }
}
