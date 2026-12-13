using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;

namespace Larsen.Tests
{
    // Les douze salles de la run, `unity/Assets/Larsen/Salles/Run/` : trois séries de quatre fichiers, nommés par leur
    // série (`serie-1-salle-1.txt` à `serie-3-salle-4.txt`). Les contrôles sont ceux d'un dossier de douze salles
    // (`DouzeSalles`) :
    //   - Le dossier est jugé en entier : douze fichiers aux noms attendus, chacun accepté par le cœur avec les types du
    //     catalogue et les entrées de la scène, chaque vague avec ses temps (`apres`), chaque ennemi avec son entrée.
    //   - Les bornes de chaque série sont lues dans les fichiers : le nombre de vagues et d'ennemis, les types, la première
    //     vague au temps de la règle, la dernière au plus tard au temps de la règle. La première salle de la run, celle que
    //     le fichier de run du jeu déclare, a les siennes : 3 vagues, 10 pillards, la première vague à 2 temps, par le nord.
    //   - Le répit : chaque salle jouée aux mesures de l'arène (`SalleLivreeEnEssai`) laisse un héros immobile sans coup
    //     pendant `tempsAvantLePremierCoup` temps (la première salle, pendant `tempsAvantLePremierCoupDeLaPremiereSalle`),
    //     lus dans les réglages de la salle, sans contrainte comme sous celle qui presse les vagues, lue dans le fichier de
    //     run du jeu.
    // Chaque contrôle a son cas qui échoue : une faute posée dans un fichier copié est vue.
    public class SallesDeLaRunTests
    {
        // La règle : série 1, 2 vagues et 3 à 5 ennemis, un seul type par salle ; série 2, 3 vagues et 5 à 7 ennemis, deux
        // types mêlés ; série 3, 3 ou 4 vagues et 7 à 9 ennemis, les trois types. Série 1 : le contact d'abord, le tireur
        // puis le lourd présentés seuls (salles 1 à 3).
        static readonly (int vaguesMin, int vaguesMax, int ennemisMin, int ennemisMax)[] BORNES =
        {
            (2, 2, 3, 5),
            (3, 3, 5, 7),
            (3, 4, 7, 9),
        };
        // La règle : la première salle de la run, à part de sa série, a 3 vagues et 10 ennemis, sa première vague 2 temps
        // après l'ouverture, toujours par le nord.
        static readonly (int vagues, int ennemis, int premiereVagueApres) BORNES_DE_LA_PREMIERE = (3, 10, 2);
        static readonly int[] TYPES_PAR_SERIE = { 1, 2, 3 };

        // Le fichier de la première salle de la run : celle que le fichier de run du jeu déclare.
        public static string NomDeLaPremiereSalle()
        {
            var plan = PlanDeRun.LireFichier(Path.Combine(Application.dataPath, "Larsen", "Run", "RunDuJeu.txt"));
            Assert.That(plan.PremiereSalle, Is.Not.Null, "le fichier de run du jeu ne déclare pas sa première salle");
            return plan.PremiereSalle + ".txt";
        }
        static readonly string[] TYPES_SEULS_DE_LA_SERIE_1 = { "contact", "tireur", "lourd" };
        static readonly string[] ENTREES = DouzeSalles.ENTREES;

        // Ce que chaque série veut des types de sa salle : leur nombre, et en série 1 le type présenté seul.
        static IEnumerable<string> FautesDesTypes(int serie, int rang, List<string> types)
        {
            int voulus = TYPES_PAR_SERIE[serie - 1];
            if (types.Count != voulus)
                yield return types.Count + " types (" + string.Join(", ", types) + "), la série " + serie + " en veut " + voulus;
            if (serie == 1 && rang <= TYPES_SEULS_DE_LA_SERIE_1.Length && !(types.Count == 1 && types[0] == TYPES_SEULS_DE_LA_SERIE_1[rang - 1]))
                yield return "la salle présente le type " + TYPES_SEULS_DE_LA_SERIE_1[rang - 1] + " seul, elle a " + string.Join(", ", types);
        }

        // Le dossier de la run, lu à la demande : son chemin vient de `Application.dataPath`.
        static DouzeSalles RUN => new DouzeSalles
        {
            Dossier = Path.Combine(Application.dataPath, "Larsen", "Salles", "Run"),
            Nommage = new Regex(@"^serie-([1-3])-salle-([1-4])\.txt$"),
            Nom = (serie, salle) => "serie-" + serie + "-salle-" + salle + ".txt",
            Bornes = BORNES,
            FautesDesTypes = FautesDesTypes,
            PremiereVagueParLeNord = false,
            TitreDuTableau = "### Les douze salles de la run",
            Tempo = 0,
            // Les lourds sont lents : une première vague qui n'a qu'eux ne frappe pas si tôt.
            PremiereVagueTropLente = types => types.All(t => t == "lourd"),
            NomDeLaPremiere = NomDeLaPremiereSalle(),
            BornesDeLaPremiere = BORNES_DE_LA_PREMIERE,
        };

        static string DossierDesSalles => RUN.Dossier;

        static string NomDeLaSalle(int serie, int salle) => RUN.Nom(serie, salle);

        static List<string> TypesDuCatalogue() => DouzeSalles.TypesDuCatalogue();

        static Dictionary<string, string> Livrees() => RUN.Livrees();

        static List<string> Fautes(string dossier, IReadOnlyCollection<string> types, IReadOnlyCollection<string> entrees) => RUN.Fautes(dossier, types, entrees);

        static List<string> FautesDesBornes(string dossier, IReadOnlyCollection<string> types, IReadOnlyCollection<string> entrees) => RUN.FautesDesBornes(dossier, types, entrees);

        static T DansUnDossier<T>(Dictionary<string, string> salles, Func<string, T> jugement) => DouzeSalles.DansUnDossier(salles, jugement);

        static Dictionary<string, string> Changee(string nom, Func<string, string> change) => RUN.Changee(nom, change);

        static Func<string, string> Remplace(string ancien, string nouveau) => DouzeSalles.Remplace(ancien, nouveau);

        static Func<string, string> RemplaceTout(string ancien, string nouveau) => DouzeSalles.RemplaceTout(ancien, nouveau);

        // ------------------------------- le dossier et ses douze fichiers

        [Test]
        public void LesDouzeSallesSontAccepteesAvecLesTypesDuCatalogueEtLesEntreesDeLaScene()
        {
            var fautes = Fautes(DossierDesSalles, TypesDuCatalogue(), ENTREES);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        [Test]
        public void UnDossierVideOuAbsentEstUneFaute()
        {
            var types = TypesDuCatalogue();
            var vide = DansUnDossier(new Dictionary<string, string>(), d => Fautes(d, types, ENTREES));
            Assert.That(vide, Is.Not.Empty, "un dossier vide passe");
            Assert.That(string.Join("\n", vide), Does.Contain("0 fichiers"));
            var absent = Fautes(Path.Combine(Path.GetTempPath(), "larsen-salles-absent-" + Guid.NewGuid().ToString("N")), types, ENTREES);
            Assert.That(absent, Is.Not.Empty, "un dossier absent passe");
            Assert.That(FautesDesBornes(Path.Combine(Path.GetTempPath(), "larsen-salles-absent-" + Guid.NewGuid().ToString("N")), types, ENTREES), Is.Not.Empty, "des bornes sans salle passent");
            Assert.That(DansUnDossier(new Dictionary<string, string>(), d => FautesDesBornes(d, types, ENTREES)), Is.Not.Empty, "des bornes sans salle passent");
        }

        [Test]
        public void UnDossierSansDouzeFichiersEstUneFaute()
        {
            var types = TypesDuCatalogue();
            var onze = new Dictionary<string, string>(Livrees());
            onze.Remove(NomDeLaSalle(2, 3));
            var fautes = DansUnDossier(onze, d => Fautes(d, types, ENTREES));
            Assert.That(string.Join("\n", fautes), Does.Contain("11 fichiers").And.Contain(NomDeLaSalle(2, 3)));

            var treize = new Dictionary<string, string>(Livrees()) { ["serie-4-salle-1.txt"] = Livrees()[NomDeLaSalle(1, 1)] };
            fautes = DansUnDossier(treize, d => Fautes(d, types, ENTREES));
            Assert.That(string.Join("\n", fautes), Does.Contain("13 fichiers").And.Contain("serie-4-salle-1.txt"));

            var mal = new Dictionary<string, string>(Livrees());
            mal["salle-un.txt"] = mal[NomDeLaSalle(1, 1)];
            mal.Remove(NomDeLaSalle(1, 1));
            fautes = DansUnDossier(mal, d => Fautes(d, types, ENTREES));
            Assert.That(string.Join("\n", fautes), Does.Contain(NomDeLaSalle(1, 1) + " manque").And.Contain("salle-un.txt"));
        }

        // Chaque faute posée dans un fichier copié est vue, avec son nom et sa raison.
        [Test]
        public void UneSalleFausseDansLeDossierEstVue()
        {
            var types = TypesDuCatalogue();
            var cas = new (string libelle, Dictionary<string, string> salles, string[] dit)[]
            {
                ("un type inconnu", Changee(NomDeLaSalle(1, 1), Remplace("contact@nord-est", "dragon@nord-est")), new[] { NomDeLaSalle(1, 1), "dragon" }),
                ("une entrée inconnue", Changee(NomDeLaSalle(2, 2), Remplace("@nord-est", "@centre")), new[] { NomDeLaSalle(2, 2), "centre" }),
                ("une vague sans apres, seulement restants", Changee(NomDeLaSalle(2, 1), Remplace("apres 24 restants 1 : tireur@sud-est", "restants 1 : tireur@sud-est")), new[] { NomDeLaSalle(2, 1), "n'a pas d'apres" }),
                ("une vague qui ne part jamais", Changee(NomDeLaSalle(3, 4), Remplace("apres 12 restants 2 : lourd@nord-ouest", "restants 2 : lourd@nord-ouest")), new[] { NomDeLaSalle(3, 4), "n'a pas d'apres" }),
                ("un ennemi sans entrée", Changee(NomDeLaSalle(1, 1), Remplace("contact@nord-est contact@nord-ouest", "contact contact@nord-ouest")), new[] { NomDeLaSalle(1, 1), "ne nomme pas son entrée" }),
                ("une salle vide", Changee(NomDeLaSalle(3, 3), _ => "# rien\n"), new[] { NomDeLaSalle(3, 3), "vide" }),
            };
            foreach (var c in cas)
            {
                var fautes = DansUnDossier(c.salles, d => Fautes(d, types, ENTREES));
                Assert.That(fautes, Is.Not.Empty, c.libelle + " passe");
                foreach (var mot in c.dit)
                    Assert.That(string.Join("\n", fautes), Does.Contain(mot), c.libelle + " : la faute ne dit pas « " + mot + " »");
            }
        }

        // ------------------------------- les bornes de chaque série

        [Test]
        public void ChaqueSalleTientLesBornesDeSaSerie()
        {
            var fautes = FautesDesBornes(DossierDesSalles, TypesDuCatalogue(), ENTREES);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // Le relevé des bornes lues, pour la PR : une ligne par salle.
        [Test]
        public void LesBornesSontLuesDansChaqueFichier()
        {
            var types = TypesDuCatalogue();
            int lues = 0;
            foreach (var salle in Livrees().OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                var donnees = Salle.Lire(salle.Value, types, ENTREES);
                var auPlusTard = donnees.DepartsAuPlusTard();
                TestContext.WriteLine(salle.Key + " : " + donnees.Vagues.Count + " vagues, " + donnees.NombreDEnnemis + " ennemis, départs au plus tard " + string.Join(", ", auPlusTard));
                lues++;
            }
            Assert.That(lues, Is.EqualTo(DouzeSalles.NOMBRE_DE_SALLES));
        }

        // Chaque borne dépassée dans un fichier copié est vue.
        [Test]
        public void UneBorneDepasseeEstVue()
        {
            var types = TypesDuCatalogue();
            var cas = new (string libelle, Dictionary<string, string> salles, string dit)[]
            {
                ("une vague de trop en série 1", Changee(NomDeLaSalle(1, 4), t => t + "vague apres 8 : contact@sud-est\n"), "vagues"),
                ("une vague de moins en série 2", Changee(NomDeLaSalle(2, 1), Remplace("vague apres 24 restants 1 : tireur@nord-est contact@nord-ouest", "")), "vagues"),
                ("trop d'ennemis en série 1", Changee(NomDeLaSalle(1, 4), Remplace("contact@sud-est", "contact@sud-est contact@sud-est contact@sud-ouest contact@sud-ouest")), "ennemis"),
                ("la première vague à 9 temps", Changee(NomDeLaSalle(1, 4), Remplace("vague apres 8 :", "vague apres 9 :")), "première vague"),
                ("la dernière vague après le temps 64", Changee(NomDeLaSalle(1, 4), Remplace("apres 24", "apres 60")), "au plus tard"),
                ("une vague qui ne part jamais seule", Changee(NomDeLaSalle(3, 4), Remplace("apres 12 restants 2 : lourd@nord-ouest", "restants 2 : lourd@nord-ouest")), "ne part jamais seule"),
                ("deux types en série 1", Changee(NomDeLaSalle(1, 4), Remplace("contact@sud-est", "tireur@sud-est")), "types"),
                // La première salle de la run, gardée par ses propres bornes.
                ("la première salle à onze pillards", Changee(NomDeLaSalle(1, 1), Remplace("contact@sud-est contact@sud-ouest", "contact@sud-est contact@sud-est contact@sud-ouest")), "ennemis"),
                ("la première salle à deux vagues", Changee(NomDeLaSalle(1, 1), Remplace("vague apres 16 restants 1 : contact@sud-est contact@sud-ouest contact@nord-ouest\n", "")), "vagues"),
                ("la première vague de la première salle à 3 temps", Changee(NomDeLaSalle(1, 1), Remplace("vague apres 2 :", "vague apres 3 :")), "première vague"),
                ("la première vague de la première salle par le sud", Changee(NomDeLaSalle(1, 1), Remplace("vague apres 2 : contact@nord-est", "vague apres 2 : contact@sud-est")), "hors du nord"),
                ("un tireur dans la première salle", Changee(NomDeLaSalle(1, 1), Remplace("contact@sud-ouest contact@nord-ouest", "tireur@sud-ouest contact@nord-ouest")), "types"),
                ("un autre type que le tireur en salle 2 de la série 1", Changee(NomDeLaSalle(1, 2), RemplaceTout("tireur", "contact")), "tireur seul"),
                ("un seul type en série 2", Changee(NomDeLaSalle(2, 1), RemplaceTout("tireur", "contact")), "types"),
                ("sans lourd en série 3", Changee(NomDeLaSalle(3, 1), Remplace("lourd@nord-ouest", "contact@nord-ouest")), "types"),
            };
            foreach (var c in cas)
            {
                var fautes = DansUnDossier(c.salles, d => FautesDesBornes(d, types, ENTREES));
                Assert.That(fautes, Is.Not.Empty, c.libelle + " passe");
                Assert.That(string.Join("\n", fautes), Does.Contain(c.dit), c.libelle + " : la faute ne dit pas « " + c.dit + " »");
            }
        }

        // ------------------------------- le tableau de docs/REGLES.md

        // Rouge d'abord : le tableau de docs/REGLES.md dit ce que le cœur lit dans chacun des douze fichiers.
        [Test]
        public void LeTableauDesDouzeSallesEstEgalAuxFichiers() => RUN.LeTableauEstEgalAuxFichiers();

        // Un tableau sans ligne, sans une ligne, avec une ligne en double, ou dont une cellule est fausse d'un seul chiffre est
        // vu : la comparaison lit chaque cellule.
        [Test]
        public void UnTableauSansLigneOuAltereEstVu() =>
            RUN.UnTableauSansLigneOuAltereEstVu(NomDeLaSalle(1, 1), NomDeLaSalle(2, 1), NomDeLaSalle(3, 4));

        // ------------------------------- le répit, aux mesures de l'arène

        // Rouge d'abord : chaque salle laisse au moins le plancher de la donnée entre l'ouverture et le premier coup, que le
        // héros reste dans le cercle ou soit à sa place de départ.
        [Test]
        public void ChaqueSalleLaisseLePlancherAvantLePremierCoupSurUnHerosImmobile() => RUN.LePlancherTientSousLesChiffres(ChiffresDesContraintes.Aucune);

        // Le même répit sous la contrainte qui presse les vagues, telle que le fichier de run du jeu la déclare : chaque
        // salle laisse encore le plancher entre l'ouverture et le premier coup. Le facteur lu presse vraiment, sinon le
        // contrôle ne prouve rien.
        [Test]
        public void ChaqueSalleLaisseLePlancherAvecLesVaguesPressees()
        {
            var plan = PlanDeRun.LireFichier(Path.Combine(Application.dataPath, "Larsen", "Run", "RunDuJeu.txt"));
            var pressees = plan.Contraintes.Where(c => c.Effet == EffetDeContrainte.DelaiDesVagues).ToList();
            Assert.That(pressees, Has.Count.EqualTo(1), "le fichier de run du jeu ne déclare pas une contrainte qui presse les vagues");
            var chiffres = new ChiffresDesContraintes(pressees);
            Assert.That(chiffres.FacteurDeDelai, Is.LessThan(1m), "la contrainte ne presse pas les vagues : le contrôle ne prouve rien");
            RUN.LePlancherTientSousLesChiffres(chiffres);
        }

        // Rouge d'abord, salle par salle : la première vague avancée juste au-delà de sa marge fait tomber le premier coup
        // sous le plancher (« DouzeSalles »). Une salle dont la première vague n'a que des lourds (ils sont lents) ne frappe
        // pas si tôt : elle n'est pas essayée.
        [Test]
        public void ChaqueSalleAvanceeAuDelaDeSaMargeTombeSousLePlancher() => RUN.ChaqueSalleAvanceeAuDelaDeSaMargeTombeSousLePlancher();
    }
}
