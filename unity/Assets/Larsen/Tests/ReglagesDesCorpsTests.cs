using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Garde la sous-section « Les réglages des corps » de la section « Les corps » de docs/REGLES.md : ses tableaux disent,
    // pour chaque valeur de l'asset des corps, ce qu'il dit.
    //   - Un tableau a une ligne par geste ou par pose (`attaque`, `contact.armee`…) et une colonne par champ ; son
    //     en-tête nomme les champs. Un tableau à une seule colonne « valeur » a une ligne par champ (`debordMaximal`,
    //     `contact.tempsDeDetente`…). Une valeur s'écrit à la française, avec son unité derrière (« 0,25 m »).
    //   - L'asset se lit par réflexion : chaque champ chiffré de `ReglagesDesCorps`, de chaque geste, de chaque pose y
    //     a sa valeur. Un champ de l'asset sans ligne ni colonne dans le tableau est une faute, comme une ligne qui parle
    //     d'un champ qui n'existe pas et une valeur qui diffère ; un champ d'un type que la lecture ne connaît pas fait
    //     échouer le test au lieu d'être ignoré.
    //   - Aucun champ qui doit être positif n'est à 0 : le plafond du débord et ses dichotomies, la durée de chaque geste
    //     du héros, la détente et la période du vacillement de chaque type, la durée de la chute d'un ennemi. Dans une
    //     pose (celle d'un geste, d'un type, ou la chute d'un ennemi), 0 est une valeur réglée.
    // La lecture du tableau, celle de l'asset et la comparaison sont des fonctions pures, prouvées sur de petits textes, sur
    // le vrai tableau dont une valeur est changée, et sur une copie de l'asset dont une valeur est changée : le contrôle sait
    // échouer.
    public class ReglagesDesCorpsTests
    {
        const string TITRE_DE_LA_SECTION = "## Les corps";
        const string TITRE_DES_REGLAGES = "### Les réglages des corps";
        // L'en-tête d'un tableau à une seule valeur par ligne : la ligne porte déjà le champ en entier.
        const string COLONNE_UNIQUE = "valeur";

        static readonly Regex SEPARATEUR = new Regex(@"^:?-+:?$");

        // Les champs d'une pose : les autres champs chiffrés de l'asset sont ceux qui doivent être positifs.
        static readonly HashSet<string> CHAMPS_DE_POSE = new HashSet<string>(Champs(typeof(PoseDuCorps)).Select(f => f.Name));

        readonly List<Object> aDetruire = new List<Object>();

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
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
            Assert.That(sousSection, Is.Not.Null, "la section « Les corps » n'a pas de sous-section « " + TITRE_DES_REGLAGES + " »");
            return sousSection;
        }

        ReglagesDesCorps Copie()
        {
            var copie = Object.Instantiate(PosesDuCorpsTests.CorpsLivres());
            aDetruire.Add(copie);
            return copie;
        }

        [Test]
        public void LeTableauDesReglagesDesCorpsEstEgalALAsset()
        {
            var tableau = LignesDuTableau(SousSectionLivree());
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la sous-section « Les réglages des corps » : le contrôle ne prouve rien");

            var lignes = LignesDeLAsset(PosesDuCorpsTests.CorpsLivres());
            Assert.That(lignes, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");

            var fautes = ReglesDuHerosTests.Fautes(tableau, lignes);
            Assert.That(fautes, Is.Empty, "le tableau des corps de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        [Test]
        public void LAssetDesCorpsEstEntierementRegle()
        {
            var corps = PosesDuCorpsTests.CorpsLivres();
            var lignes = LignesDeLAsset(corps);
            Assert.That(lignes, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");

            // Les champs qui doivent être positifs sont tous là, un par geste et par type.
            var positifs = lignes.Where(l => !CHAMPS_DE_POSE.Contains(Dernier(l.champ))).Select(l => l.champ).ToList();
            Assert.That(positifs, Has.Member("debordMaximal"));
            Assert.That(positifs, Has.Member("iterationsDeLaBorne"));
            Assert.That(positifs.Count(c => c.EndsWith(".duree")), Is.EqualTo(corps.GestesDuHeros().Count()), "la durée d'un geste du héros n'est pas relevée");
            Assert.That(corps.ennemis, Is.Not.Null.And.Not.Empty, "aucun type n'a de gestes : le contrôle ne prouve rien");
            Assert.That(corps.autresBoss, Is.Not.Null.And.Not.Empty, "aucun boss d'un autre lieu n'a de gestes : le contrôle ne prouve rien");
            int types = corps.ennemis.Length + 1 + corps.autresBoss.Length;
            Assert.That(positifs.Count(c => c.EndsWith(".tempsDeDetente")), Is.EqualTo(types), "la détente d'un type n'est pas relevée");
            Assert.That(positifs.Count(c => c.EndsWith(".tempsDuVacillement")), Is.EqualTo(types), "la période d'un vacillement n'est pas relevée");

            var nonRegles = NonRegles(lignes);
            Assert.That(nonRegles, Is.Empty, "champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));
            Assert.That(corps.Fautes(TroisEnnemisTests.CatalogueLivre(), Larsen.Coeur.Butin.Lire(ArmesDuHerosTests.TexteAGenres())), Is.Empty,
                "les réglages des corps ont une faute devant le catalogue et le fichier d'objets à genres");

            // Dans une pose, 0 se règle : l'asset livré en porte, et le contrôle ne les prend pas pour des oublis.
            Assert.That(lignes.Any(l => CHAMPS_DE_POSE.Contains(Dernier(l.champ)) && l.valeur == 0), Is.True, "aucune pose n'a de champ à 0 : le contrôle ne prouve rien");
        }

        // ----- le contrôle sait échouer -----

        [Test]
        public void UnChampPositifANulEstVu()
        {
            var corps = Copie();
            corps.chute.duree = 0;
            corps.debordMaximal = 0;
            corps.iterationsDeLaBorne = 0;
            corps.ennemis[1].tempsDuVacillement = 0;
            corps.boss.tempsDeDetente = 0;
            corps.tempsDeLaChuteDeLEnnemi = 0;
            var nonRegles = NonRegles(LignesDeLAsset(corps));
            Assert.That(nonRegles, Is.EquivalentTo(new[] { "chute.duree", "debordMaximal", "iterationsDeLaBorne", corps.ennemis[1].type + ".tempsDuVacillement", corps.boss.type + ".tempsDeDetente", "tempsDeLaChuteDeLEnnemi" }));
        }

        [Test]
        public void UnZeroDansUnePoseEstUneValeurReglee()
        {
            var corps = Copie();
            corps.attaque.pleine = PoseDuCorps.Repos;
            corps.ennemis[0].armee = PoseDuCorps.Repos;
            Assert.That(NonRegles(LignesDeLAsset(corps)), Is.Empty, "un 0 dans une pose est pris pour un champ non réglé");
        }

        [Test]
        public void UneValeurDeLAssetChangeeEstVueDansLeTableau()
        {
            var tableau = LignesDuTableau(SousSectionLivree());
            var corps = Copie();
            corps.chute.pleine.ecrasement += 0.1f;
            corps.ennemis[1].recul.avancee -= 0.1f;
            corps.iterationsDeLaBorne += 1;
            var fautes = ReglesDuHerosTests.Fautes(tableau, LignesDeLAsset(corps));
            Assert.That(fautes, Has.Count.EqualTo(3), string.Join("\n", fautes));
            Assert.That(fautes, Has.Some.StartWith("chute.ecrasement :"));
            Assert.That(fautes, Has.Some.StartWith(corps.ennemis[1].type + ".recul.avancee :"));
            Assert.That(fautes, Has.Some.StartWith("iterationsDeLaBorne :"));
        }

        [TestCase("attaque", 0, "0,26 m", "attaque.avancee", TestName = "UneValeurFausseDUnGesteDuHerosEstVue")]
        [TestCase("attaque", 6, "0,09 s", "attaque.duree", TestName = "UneDureeFausseDUnGesteDuHerosEstVue")]
        [TestCase("tireur.recul", 2, "-9 °", "tireur.recul.inclinaison", TestName = "UneValeurFausseDUnePoseDEnnemiEstVue")]
        [TestCase("boss.tempsDeDetente", 0, "2 temps", "boss.tempsDeDetente", TestName = "UneValeurFausseDUneDureeEstVue")]
        [TestCase("debordMaximal", 0, "0,9 m", "debordMaximal", TestName = "UneValeurFausseDuPlafondEstVue")]
        [TestCase("lourd.vacillement", 3, "beaucoup", "lourd.vacillement.roulis", TestName = "UneValeurSansNombreEstVue")]
        public void UneValeurFausseDuTableauEstVue(string ligne, int cellule, string valeur, string champEnFaute)
        {
            string faux = AvecLaCellule(SousSectionLivree(), ligne, cellule, valeur);
            var fautes = ReglesDuHerosTests.Fautes(LignesDuTableau(faux), LignesDeLAsset(PosesDuCorpsTests.CorpsLivres()));
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith(champEnFaute + " :"));
        }

        [Test]
        public void UnTableauSansUneLigneOuSansUneCaseEstVu()
        {
            var tableau = LignesDuTableau(SousSectionLivree());
            var lignes = LignesDeLAsset(PosesDuCorpsTests.CorpsLivres());

            var sansLaChute = tableau.Where(l => !l.Key.StartsWith("chute.")).ToDictionary(l => l.Key, l => l.Value);
            var fautes = ReglesDuHerosTests.Fautes(sansLaChute, lignes);
            Assert.That(fautes, Is.Not.Empty, "un geste sans ligne passe le tableau");
            Assert.That(fautes, Has.All.StartWith("chute."));

            // Une colonne que l'asset a et que le tableau n'a pas : un champ ajouté à l'asset sans case.
            var sansLeRoulis = tableau.Where(l => Dernier(l.Key) != "roulis").ToDictionary(l => l.Key, l => l.Value);
            fautes = ReglesDuHerosTests.Fautes(sansLeRoulis, lignes);
            Assert.That(fautes, Is.Not.Empty, "un champ sans case passe le tableau");
            Assert.That(fautes, Has.All.Contains(".roulis :"));

            var sansLePlafond = tableau.Where(l => l.Key != "debordMaximal").ToDictionary(l => l.Key, l => l.Value);
            Assert.That(ReglesDuHerosTests.Fautes(sansLePlafond, lignes), Has.Count.EqualTo(1));
        }

        [Test]
        public void UneLigneQueLAssetNAPasEstVue()
        {
            var tableau = LignesDuTableau(SousSectionLivree());
            tableau.Add("esquive.avancee", "0,1 m");
            var fautes = ReglesDuHerosTests.Fautes(tableau, LignesDeLAsset(PosesDuCorpsTests.CorpsLivres()));
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("esquive.avancee :"));
        }

        [Test]
        public void UnTableauVideSignaleTousLesChamps()
        {
            var lignes = LignesDeLAsset(PosesDuCorpsTests.CorpsLivres());
            Assert.That(LignesDuTableau(""), Is.Empty);
            Assert.That(ReglesDuHerosTests.Fautes(LignesDuTableau(""), lignes), Has.Count.EqualTo(lignes.Count));
        }

        [Test]
        public void LeTableauLuDonneUneEntreeParCaseEtLaColonneUniqueParLigne()
        {
            var tableau = LignesDuTableau(PETIT_TABLEAU);
            Assert.That(tableau.Keys, Is.EquivalentTo(new[] { "un.avancee", "un.duree", "deux" }));
            Assert.That(tableau["un.avancee"], Is.EqualTo("1 m"));
            Assert.That(tableau["un.duree"], Is.EqualTo("2 s"));
            Assert.That(tableau["deux"], Is.EqualTo("3"));
        }

        [Test]
        public void UnTableauMalFormeEstRefuse()
        {
            Assert.Throws<FormatException>(() => LignesDuTableau(PETIT_TABLEAU + "| a | `un` | 1 m | 2 s |\n"), "une ligne en double passe");
            Assert.Throws<FormatException>(() => LignesDuTableau("| geste | champ | `avancee` | `duree` |\n|---|---|---|---|\n| a | `un` | 1 m |\n"), "une ligne trop courte passe");
            Assert.Throws<FormatException>(() => LignesDuTableau("| geste | champ | `avancee` |\n|---|---|---|\n| a | `un` | 1 m | 2 s |\n"), "une ligne trop longue passe");
            Assert.Throws<FormatException>(() => LignesDuTableau("| a | `un` | 1 m |\n"), "une ligne sans en-tête passe");
            Assert.Throws<FormatException>(() => LignesDuTableau("| geste | champ | `avancee` |\n|---|---|---|\n\n| a | `un` | 1 m |\n"), "l'en-tête d'un tableau vaut pour le suivant");
            Assert.Throws<FormatException>(() => LignesDuTableau("| a | b |\n"), "une ligne sans champ passe");
        }

        [Test]
        public void LAssetLuDonneUneLigneParGesteEtParPose()
        {
            var lignes = LignesDeLAsset(PosesDuCorpsTests.CorpsLivres()).Select(l => l.champ).ToList();
            Assert.That(lignes, Has.Member("attaque.avancee"));
            Assert.That(lignes, Has.Member("estoc.duree"));
            Assert.That(lignes, Has.Member("masse.ecrasement"));
            Assert.That(lignes, Has.Member("coupRecu.duree"));
            Assert.That(lignes, Has.Member("tireur.recul.avancee"));
            Assert.That(lignes, Has.Member("boss.vacillement.roulis"));
            Assert.That(lignes, Has.Member("boss.tempsDuVacillement"));
            Assert.That(lignes, Has.Member("chuteDeLEnnemi.inclinaison"));
            Assert.That(lignes, Has.Member("tempsDeLaChuteDeLEnnemi"));
            Assert.That(lignes, Has.Member("debordMaximal"));
            Assert.That(lignes, Is.Unique, "deux lignes portent le même champ");
        }

        const string PETIT_TABLEAU = "| geste | champ | `avancee` | `duree` |\n|---|---|---|---|\n| a | `un` | 1 m | 2 s |\n\n" +
            "| réglage | champ | valeur |\n|---|---|---|\n| b | `deux` | 3 |\n";

        // ----- la lecture -----

        static IEnumerable<FieldInfo> Champs(Type type) => type.GetFields(BindingFlags.Public | BindingFlags.Instance);

        static bool EstUnNombre(Type type) => type == typeof(float) || type == typeof(int);

        static string Dernier(string champ) => champ.Substring(champ.LastIndexOf('.') + 1);

        static string[] Cellules(string ligne)
        {
            string brute = ligne.Trim();
            return brute.StartsWith("|") ? brute.Trim('|').Split('|').Select(c => c.Trim()).ToArray() : null;
        }

        static bool EstUnChamp(string cellule) => cellule.Length >= 3 && cellule.StartsWith("`") && cellule.EndsWith("`");

        // Les lignes des tableaux de `sousSection` : chemin du champ → texte de la valeur. Une ligne dont la deuxième
        // cellule est un champ entre backticks est une ligne de valeurs ; les autres lignes de tableau, hors la
        // séparation, sont des en-têtes, qui nomment les colonnes de ce qui les suit. Le chemin est celui de la ligne
        // suivi du champ de la colonne (`attaque.avancee`), ou la ligne seule sous une colonne « valeur ». Un tableau qui
        // n'a pas son en-tête, une ligne dont le nombre de cases n'est pas celui de l'en-tête, un chemin écrit deux fois
        // sont refusés : une valeur serait lue de travers ou ignorée sans que personne le voie.
        public static Dictionary<string, string> LignesDuTableau(string sousSection)
        {
            var lignes = new Dictionary<string, string>();
            string[] entete = null;
            foreach (var texte in sousSection.Split('\n'))
            {
                var cellules = Cellules(texte);
                if (cellules == null)
                {
                    entete = null;
                    continue;
                }
                if (cellules.Length < 3) throw new FormatException("la ligne de tableau « " + texte.Trim() + " » n'a pas de champ ni de valeur");
                if (cellules.All(c => SEPARATEUR.IsMatch(c))) continue;
                if (!EstUnChamp(cellules[1]))
                {
                    entete = cellules.Skip(2).Select(c => c.Replace("`", "")).ToArray();
                    continue;
                }
                string ligne = cellules[1].Trim('`');
                if (entete == null) throw new FormatException("la ligne `" + ligne + "` n'a pas d'en-tête");
                var valeurs = cellules.Skip(2).ToArray();
                if (valeurs.Length != entete.Length)
                    throw new FormatException("la ligne `" + ligne + "` a " + valeurs.Length + " cases ; son en-tête en compte " + entete.Length);
                for (int i = 0; i < valeurs.Length; i++)
                {
                    string chemin = entete[i] == COLONNE_UNIQUE ? ligne : ligne + "." + entete[i];
                    if (lignes.ContainsKey(chemin)) throw new FormatException("le champ `" + chemin + "` est écrit deux fois dans le tableau");
                    lignes.Add(chemin, valeurs[i]);
                }
            }
            return lignes;
        }

        // Chaque champ chiffré des réglages des corps, avec son chemin : un champ de l'asset tel quel (`debordMaximal`),
        // un geste du héros (`attaque.avancee`, `attaque.duree`), une pose ou une durée d'un type (`contact.armee.avancee`,
        // `contact.tempsDeDetente`). Un champ d'un type inconnu est une erreur : le tableau ne le dirait pas.
        public static List<(string champ, float valeur)> LignesDeLAsset(ReglagesDesCorps asset)
        {
            var lignes = new List<(string champ, float valeur)>();
            foreach (var f in Champs(typeof(ReglagesDesCorps)))
            {
                object valeur = f.GetValue(asset);
                if (EstUnNombre(f.FieldType)) lignes.Add((f.Name, Convert.ToSingle(valeur)));
                else if (f.FieldType == typeof(GesteDuCorps)) AjouterUnGeste(lignes, f.Name, (GesteDuCorps)valeur);
                else if (f.FieldType == typeof(PoseDuCorps)) AjouterUnePose(lignes, f.Name, (PoseDuCorps)valeur);
                else if (f.FieldType == typeof(GestesDUnEnnemi)) AjouterUnType(lignes, (GestesDUnEnnemi)valeur);
                else if (f.FieldType == typeof(GestesDUnEnnemi[]))
                {
                    foreach (var gestes in (GestesDUnEnnemi[])valeur ?? new GestesDUnEnnemi[0]) AjouterUnType(lignes, gestes);
                }
                else throw new InvalidOperationException("le champ « " + f.Name + " » des réglages des corps est d'un type (" + f.FieldType.Name + ") que le tableau ne sait pas lire");
            }
            return lignes;
        }

        static void AjouterUnGeste(List<(string champ, float valeur)> lignes, string nom, GesteDuCorps geste)
        {
            foreach (var f in Champs(typeof(GesteDuCorps)))
            {
                object valeur = f.GetValue(geste);
                if (EstUnNombre(f.FieldType)) lignes.Add((nom + "." + f.Name, Convert.ToSingle(valeur)));
                else if (f.FieldType == typeof(PoseDuCorps)) AjouterUnePose(lignes, nom, (PoseDuCorps)valeur);
                else throw new InvalidOperationException("le champ « " + f.Name + " » d'un geste est d'un type (" + f.FieldType.Name + ") que le tableau ne sait pas lire");
            }
        }

        static void AjouterUnType(List<(string champ, float valeur)> lignes, GestesDUnEnnemi gestes)
        {
            if (string.IsNullOrEmpty(gestes.type)) throw new InvalidOperationException("des gestes d'ennemi n'ont pas de type");
            foreach (var f in Champs(typeof(GestesDUnEnnemi)))
            {
                object valeur = f.GetValue(gestes);
                if (f.FieldType == typeof(string)) continue;
                if (EstUnNombre(f.FieldType)) lignes.Add((gestes.type + "." + f.Name, Convert.ToSingle(valeur)));
                else if (f.FieldType == typeof(PoseDuCorps)) AjouterUnePose(lignes, gestes.type + "." + f.Name, (PoseDuCorps)valeur);
                else throw new InvalidOperationException("le champ « " + f.Name + " » des gestes d'un type est d'un type (" + f.FieldType.Name + ") que le tableau ne sait pas lire");
            }
        }

        static void AjouterUnePose(List<(string champ, float valeur)> lignes, string prefixe, PoseDuCorps pose)
        {
            foreach (var f in Champs(typeof(PoseDuCorps)))
            {
                if (!EstUnNombre(f.FieldType)) throw new InvalidOperationException("le champ « " + f.Name + " » d'une pose est d'un type (" + f.FieldType.Name + ") que le tableau ne sait pas lire");
                lignes.Add((prefixe + "." + f.Name, Convert.ToSingle(f.GetValue(pose))));
            }
        }

        // Les champs qui doivent être positifs et ne le sont pas : tout champ chiffré qui n'est pas un champ de pose.
        static List<string> NonRegles(IEnumerable<(string champ, float valeur)> lignes) =>
            lignes.Where(l => !CHAMPS_DE_POSE.Contains(Dernier(l.champ)) && !(l.valeur > 0)).Select(l => l.champ).ToList();

        // `texte`, dont la case `cellule` (0 pour la première valeur) de la ligne `ligne` dit `valeur`.
        static string AvecLaCellule(string texte, string ligne, int cellule, string valeur)
        {
            var lignes = texte.Split('\n').ToList();
            int rang = lignes.FindIndex(l => Cellules(l) is string[] c && c.Length > 1 && c[1] == "`" + ligne + "`");
            Assert.That(rang, Is.GreaterThanOrEqualTo(0), "la ligne `" + ligne + "` manque au tableau : le test ne prouve rien");
            var cellules = Cellules(lignes[rang]);
            Assert.That(cellules.Length, Is.GreaterThan(2 + cellule), "la ligne `" + ligne + "` n'a pas de case " + cellule + " : le test ne prouve rien");
            cellules[2 + cellule] = valeur;
            lignes[rang] = "| " + string.Join(" | ", cellules) + " |";
            return string.Join("\n", lignes);
        }
    }
}
