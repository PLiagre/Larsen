using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Larsen.Tests
{
    // Les douze salles des Orgues, `unity/Assets/Larsen/Salles/Orgues/` : trois séries de quatre fichiers, nommés par leur
    // série (`orgues-1-1.txt` à `orgues-3-4.txt`), jugées par les contrôles d'un dossier de douze salles (`DouzeSalles`).
    //   - Série 1, elle présente : 2 vagues, 4 à 6 ennemis ; le rôdeur seul, le mortier seul, les deux, puis les rôdeurs en
    //     nombre.
    //   - Série 2, elle mêle : 3 vagues, 6 à 8 ennemis ; chaque salle mêle au moins un type des Orgues à au moins un lourd
    //     ou un tireur.
    //   - Série 3, elle presse : 3 ou 4 vagues, 8 à 10 ennemis ; le rôdeur et le mortier y sont, et le plus long délai d'une
    //     vague après la première est plus court que le plus court de la série 2.
    //   - Partout, la première vague part 8 temps après l'ouverture, par le nord, et la dernière au plus tard au temps 64.
    //   - Le répit se joue au tempo du morceau des Orgues, lu dans son asset : le héros immobile, dans le cercle puis à sa
    //     place de départ, n'est touché qu'après `tempsAvantLePremierCoup` temps ; la même salle, sa première vague avancée
    //     au-delà de sa marge, tombe sous ce plancher.
    // Chaque contrôle a son cas qui échoue : une faute posée dans un fichier copié est vue.
    public class SallesDesOrguesTests
    {
        const string RODEUR = "rodeur";
        const string MORTIER = "mortier";
        static readonly string[] TYPES_DES_ORGUES = { RODEUR, MORTIER };
        static readonly string[] TYPES_CONNUS_A_MELER = { "lourd", "tireur" };
        // La règle : série 1, 2 vagues et 4 à 6 ennemis ; série 2, 3 vagues et 6 à 8 ; série 3, 3 ou 4 vagues et 8 à 10.
        static readonly (int vaguesMin, int vaguesMax, int ennemisMin, int ennemisMax)[] BORNES =
        {
            (2, 2, 4, 6),
            (3, 3, 6, 8),
            (3, 4, 8, 10),
        };
        // La règle de la série 1, salle par salle : les types qu'elle présente, et eux seuls.
        static readonly string[][] TYPES_DE_LA_SERIE_1 =
        {
            new[] { RODEUR },
            new[] { MORTIER },
            new[] { MORTIER, RODEUR },
            new[] { RODEUR },
        };
        static readonly string[] ENTREES = DouzeSalles.ENTREES;

        // Ce que chaque série veut des types de sa salle.
        static IEnumerable<string> FautesDesTypes(int serie, int rang, List<string> types)
        {
            string ont = string.Join(", ", types);
            if (serie == 1)
            {
                var voulus = TYPES_DE_LA_SERIE_1[rang - 1].OrderBy(t => t, StringComparer.Ordinal).ToList();
                if (!types.SequenceEqual(voulus))
                    yield return "la série 1 présente ici " + string.Join(", ", voulus) + " et eux seuls, la salle a " + ont;
            }
            else if (serie == 2)
            {
                if (!types.Any(t => TYPES_DES_ORGUES.Contains(t))) yield return "aucun type des Orgues (" + ont + ") : la série 2 les mêle aux types connus";
                if (!types.Any(t => TYPES_CONNUS_A_MELER.Contains(t))) yield return "ni lourd ni tireur (" + ont + ") : la série 2 mêle les types des Orgues à eux";
            }
            else
            {
                foreach (var type in TYPES_DES_ORGUES.Where(t => !types.Contains(t)))
                    yield return "la série 3 veut le " + type + ", la salle a " + ont;
            }
        }

        static double TempoDesOrgues()
        {
            var morceau = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(MorceauDesOrguesTests.CHEMIN);
            Assert.That(morceau, Is.Not.Null, "le morceau des Orgues n'est pas à " + MorceauDesOrguesTests.CHEMIN);
            Assert.That(morceau.tempo, Is.GreaterThan(0f), "le morceau des Orgues n'a pas de tempo");
            return morceau.tempo;
        }

        static DouzeSalles Orgues() => new DouzeSalles
        {
            Dossier = Path.Combine(Application.dataPath, "Larsen", "Salles", "Orgues"),
            Nommage = new Regex(@"^orgues-([1-3])-([1-4])\.txt$"),
            Nom = (serie, salle) => "orgues-" + serie + "-" + salle + ".txt",
            Bornes = BORNES,
            FautesDesTypes = FautesDesTypes,
            PremiereVagueParLeNord = true,
            TitreDuTableau = "### Les douze salles des Orgues",
            Tempo = TempoDesOrgues(),
        };

        static List<string> TypesDuCatalogue() => DouzeSalles.TypesDuCatalogue();

        // Les délais de la série 3 plus courts que ceux de la série 2 : le plus long délai d'une vague après la première, en
        // série 3, est sous le plus court de la série 2. Sans délai lu dans l'une ou l'autre, la règle ne prouve rien.
        static List<string> FautesDesDelais(DouzeSalles orgues, string dossier, IReadOnlyCollection<string> types)
        {
            var fautes = new List<string>();
            var lues = orgues.Lues(dossier, types, ENTREES);
            var delais = lues.Select(l => (l.nom, l.serie, apres: l.salle.Vagues.Skip(1).Select(v => v.TempsApres).Where(t => t >= 0).ToList())).ToList();
            var deLaSerie2 = delais.Where(d => d.serie == 2).SelectMany(d => d.apres).ToList();
            var deLaSerie3 = delais.Where(d => d.serie == 3).SelectMany(d => d.apres).ToList();
            if (deLaSerie2.Count == 0 || deLaSerie3.Count == 0)
            {
                fautes.Add("aucun délai lu en série 2 ou en série 3 : la règle des délais ne prouve rien");
                return fautes;
            }
            int plusCourt = deLaSerie2.Min();
            foreach (var (nom, serie, apres) in delais.Where(d => d.serie == 3))
                foreach (int t in apres.Where(t => t >= plusCourt))
                    fautes.Add(nom + " : un délai de " + t + " temps, pas plus court que le plus court de la série 2 (" + plusCourt + ") : la série 3 ne presse pas");
            return fautes;
        }

        // ------------------------------- le dossier et ses douze fichiers

        [Test]
        public void LesDouzeSallesSontAccepteesAvecLesTypesDuCatalogueEtLesEntreesDeLaScene()
        {
            var orgues = Orgues();
            var fautes = orgues.Fautes(orgues.Dossier, TypesDuCatalogue(), ENTREES);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        [Test]
        public void OnzeFichiersOuUnFichierMalNommeSontVus()
        {
            var orgues = Orgues();
            var types = TypesDuCatalogue();
            var onze = new Dictionary<string, string>(orgues.Livrees());
            onze.Remove(orgues.Nom(2, 3));
            var fautes = DouzeSalles.DansUnDossier(onze, d => orgues.Fautes(d, types, ENTREES));
            Assert.That(string.Join("\n", fautes), Does.Contain("11 fichiers").And.Contain(orgues.Nom(2, 3)));

            var mal = new Dictionary<string, string>(orgues.Livrees());
            mal["orgues-un.txt"] = mal[orgues.Nom(1, 1)];
            mal.Remove(orgues.Nom(1, 1));
            fautes = DouzeSalles.DansUnDossier(mal, d => orgues.Fautes(d, types, ENTREES));
            Assert.That(string.Join("\n", fautes), Does.Contain(orgues.Nom(1, 1) + " manque").And.Contain("orgues-un.txt"));
        }

        // Un type inconnu, une vague sans `apres` ou un ennemi sans entrée, posés dans un fichier copié, sont vus.
        [Test]
        public void UneSalleFausseDansLeDossierEstVue()
        {
            var orgues = Orgues();
            var types = TypesDuCatalogue();
            var cas = new (string libelle, Dictionary<string, string> salles, string[] dit)[]
            {
                ("un type inconnu", orgues.Changee(orgues.Nom(1, 1), DouzeSalles.Remplace("rodeur@nord-ouest", "orgue@nord-ouest")), new[] { orgues.Nom(1, 1), "orgue" }),
                ("une vague sans apres", orgues.Changee(orgues.Nom(2, 1), DouzeSalles.Remplace("apres 24 restants 1 : rodeur@sud-est", "restants 1 : rodeur@sud-est")), new[] { orgues.Nom(2, 1), "n'a pas d'apres" }),
                ("un ennemi sans entrée", orgues.Changee(orgues.Nom(1, 2), DouzeSalles.Remplace("mortier@nord-est", "mortier")), new[] { orgues.Nom(1, 2), "ne nomme pas son entrée" }),
            };
            foreach (var c in cas)
            {
                var fautes = DouzeSalles.DansUnDossier(c.salles, d => orgues.Fautes(d, types, ENTREES));
                Assert.That(fautes, Is.Not.Empty, c.libelle + " passe");
                foreach (var mot in c.dit)
                    Assert.That(string.Join("\n", fautes), Does.Contain(mot), c.libelle + " : la faute ne dit pas « " + mot + " »");
            }
        }

        // ------------------------------- les bornes de chaque série

        [Test]
        public void ChaqueSalleTientLesBornesDeSaSerie()
        {
            var orgues = Orgues();
            var types = TypesDuCatalogue();
            var fautes = orgues.FautesDesBornes(orgues.Dossier, types, ENTREES);
            fautes.AddRange(FautesDesDelais(orgues, orgues.Dossier, types));
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // Le relevé des bornes lues, pour la PR : une ligne par salle.
        [Test]
        public void LesBornesSontLuesDansChaqueFichier()
        {
            var orgues = Orgues();
            var types = TypesDuCatalogue();
            int lues = 0;
            foreach (var salle in orgues.Livrees().OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                var donnees = Salle.Lire(salle.Value, types, ENTREES);
                TestContext.WriteLine(salle.Key + " : " + donnees.Vagues.Count + " vagues, " + donnees.NombreDEnnemis + " ennemis, "
                    + string.Join(", ", DouzeSalles.TypesDe(donnees)) + ", départs au plus tard " + string.Join(", ", donnees.DepartsAuPlusTard()));
                lues++;
            }
            Assert.That(lues, Is.EqualTo(DouzeSalles.NOMBRE_DE_SALLES));
        }

        // Chaque borne dépassée dans un fichier copié est vue.
        [Test]
        public void UneBorneDepasseeEstVue()
        {
            var orgues = Orgues();
            var types = TypesDuCatalogue();
            var cas = new (string libelle, Dictionary<string, string> salles, string dit)[]
            {
                ("une vague de trop en série 1", orgues.Changee(orgues.Nom(1, 1), t => t + "vague apres 8 : rodeur@sud-est\n"), "vagues"),
                ("trop d'ennemis en série 1", orgues.Changee(orgues.Nom(1, 4), DouzeSalles.Remplace("rodeur@sud-est", "rodeur@sud-est rodeur@sud-est")), "ennemis"),
                ("la première vague à 9 temps", orgues.Changee(orgues.Nom(1, 1), DouzeSalles.Remplace("vague apres 8 :", "vague apres 9 :")), "première vague"),
                ("la première vague par le sud", orgues.Changee(orgues.Nom(1, 2), DouzeSalles.Remplace("mortier@nord-est", "mortier@sud-est")), "hors du nord"),
                ("la dernière vague après le temps 64", orgues.Changee(orgues.Nom(2, 2), DouzeSalles.Remplace("apres 28", "apres 40")), "au plus tard"),
                ("un mortier dans la salle du rôdeur seul", orgues.Changee(orgues.Nom(1, 1), DouzeSalles.Remplace("rodeur@sud-est", "mortier@sud-est")), "la série 1 présente ici rodeur"),
                ("un tireur parmi les rôdeurs en nombre", orgues.Changee(orgues.Nom(1, 4), DouzeSalles.Remplace("rodeur@sud-ouest", "tireur@sud-ouest")), "la série 1 présente ici rodeur"),
                ("la salle des deux sans rôdeur", orgues.Changee(orgues.Nom(1, 3), DouzeSalles.RemplaceTout("rodeur", "mortier")), "mortier, rodeur et eux seuls"),
                ("une salle de la série 2 sans lourd ni tireur", orgues.Changee(orgues.Nom(2, 1), DouzeSalles.RemplaceTout("lourd", "mortier")), "ni lourd ni tireur"),
                ("une salle de la série 2 sans type des Orgues", orgues.Changee(orgues.Nom(2, 3), DouzeSalles.RemplaceTout("mortier", "lourd")), "aucun type des Orgues"),
                ("une salle de la série 3 sans mortier", orgues.Changee(orgues.Nom(3, 1), DouzeSalles.RemplaceTout("mortier", "lourd")), "veut le mortier"),
            };
            foreach (var c in cas)
            {
                var fautes = DouzeSalles.DansUnDossier(c.salles, d => orgues.FautesDesBornes(d, types, ENTREES));
                Assert.That(fautes, Is.Not.Empty, c.libelle + " passe");
                Assert.That(string.Join("\n", fautes), Does.Contain(c.dit), c.libelle + " : la faute ne dit pas « " + c.dit + " »");
            }
        }

        // Une salle de la série 3 dont un délai n'est pas plus court que le plus court de la série 2 est vue ; un dossier sans
        // série 2 ne prouve rien.
        [Test]
        public void UneSerie3QuiNePressePasEstVue()
        {
            var orgues = Orgues();
            var types = TypesDuCatalogue();
            Assert.That(DouzeSalles.DansUnDossier(orgues.Livrees(), d => FautesDesDelais(orgues, d, types)), Is.Empty, "les délais livrés sont déjà fautifs : les cas qui suivent ne prouvent rien");
            var lente = orgues.Changee(orgues.Nom(3, 1), DouzeSalles.Remplace("apres 16", "apres 20"));
            var fautes = DouzeSalles.DansUnDossier(lente, d => FautesDesDelais(orgues, d, types));
            Assert.That(string.Join("\n", fautes), Does.Contain(orgues.Nom(3, 1)).And.Contain("ne presse pas"), "une série 3 aussi lente que la série 2 passe");
            var sansSerie2 = orgues.Livrees().Where(s => !s.Key.StartsWith("orgues-2-", StringComparison.Ordinal)).ToDictionary(s => s.Key, s => s.Value);
            Assert.That(DouzeSalles.DansUnDossier(sansSerie2, d => FautesDesDelais(orgues, d, types)), Is.Not.Empty, "sans série 2, la règle des délais passe");
        }

        // ------------------------------- le tableau de docs/REGLES.md

        [Test]
        public void LeTableauDesDouzeSallesEstEgalAuxFichiers() => Orgues().LeTableauEstEgalAuxFichiers();

        [Test]
        public void UnTableauSansLigneOuAltereEstVu()
        {
            var orgues = Orgues();
            orgues.UnTableauSansLigneOuAltereEstVu(orgues.Nom(1, 1), orgues.Nom(2, 1), orgues.Nom(3, 4));
        }

        // ------------------------------- le répit, au tempo des Orgues

        // Le répit se joue au tempo des Orgues, qui n'est pas celui des salles : sinon il ne changerait rien.
        [Test]
        public void LeRepitSeJoueAuTempoDesOrgues()
        {
            var livres = HorlogeDuMorceauTests.ReglagesLivres();
            try
            {
                Assert.That(Orgues().Tempo, Is.EqualTo(100).Within(1e-6), "le tempo des Orgues n'est plus celui que la règle dit");
                Assert.That(Orgues().Tempo, Is.Not.EqualTo(livres.tempo).Within(1e-6), "le tempo des Orgues est celui des salles : le répit ne se jouerait pas à son tempo");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(livres);
            }
        }

        // Rouge d'abord : chaque salle laisse au moins le plancher de la donnée entre l'ouverture et le premier coup, que le
        // héros reste dans le cercle ou soit à sa place de départ, au tempo des Orgues.
        [Test]
        public void ChaqueSalleLaisseLePlancherAvantLePremierCoupSurUnHerosImmobile() => Orgues().LePlancherTientSousLesChiffres(ChiffresDesContraintes.Aucune);

        // Rouge d'abord, salle par salle : la première vague avancée juste au-delà de sa marge fait tomber le premier coup
        // sous le plancher. Aucune salle des Orgues n'en est dispensée.
        [Test]
        public void ChaqueSalleAvanceeAuDelaDeSaMargeTombeSousLePlancher() => Orgues().ChaqueSalleAvanceeAuDelaDeSaMargeTombeSousLePlancher();
    }
}
