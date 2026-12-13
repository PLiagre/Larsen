using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le butin sur le seuil.
    //   - Les données que le jeu livre : le fichier d'objets, lu par le cœur, porte les quinze objets, cinq par
    //     emplacement (deux communs, deux rares, un légendaire), dont neuf de départ, un de chaque rareté par emplacement,
    //     un effet léger sur chaque commun, un effet net sur chaque rare, le plafond de son effet sur chaque légendaire, la
    //     valeur d'un effet montant avec la rareté ; le tableau de
    //     docs/REGLES.md, avec ses colonnes « au départ » et « genre », lui est égal, ainsi que le tableau des deux genres
    //     d'arme du fichier, et l'asset des réglages n'a aucun champ laissé à 0, un élément par rareté dans ses tableaux.
    //   - Le morceau : un vrai héros, son combo et ce qu'il porte, sur une horloge audio posée par le test, loin de
    //     l'arène. Le butin ne touche pas la musique : équiper, rendre ou vider ne change ni l'intensité, ni les couches
    //     voulues, ni ce que le plan a daté, l'intensité montée comme nulle.
    //   - La salle : une salle d'une vague jouée par le même héros, sa porte, la relance, le butin du seuil et la pause ; le
    //     clavier et la manette sont simulés par le paquet Input System. Aucun objet avant le nettoyage, un seul après, sur
    //     le seuil ; le bouton d'équipement échange à portée et ne fait rien hors de portée ni en fermant la pause ; la
    //     porte garde l'équipement, la mort le vide. La carte du coin bas droit dit l'objet au sol et son effet seul, ce
    //     qu'il remplace et son effet, le genre d'arme au bout de la ligne d'emplacement, et le bouton, seulement à portée,
    //     hors de la pause et le héros debout ; aucune ligne ne nomme une couche. Les cases sous le combo portent la
    //     couleur de la rareté de ce que le héros porte, et sont vides après la mort. Leurs textes viennent de
    //     `TextesDuButin`.
    public class ButinSurLeSeuilTests : InputTestFixture
    {
        public const string CHEMIN_DES_REGLAGES = "Assets/Larsen/Butin/ReglagesDuButin.asset";
        public const string CHEMIN_DES_OBJETS = "Assets/Larsen/Butin/ObjetsDuJeu.txt";
        // Le fichier d'objets à genres (l'estoc et la masse), gardé hors du build : les tests du code gelé des genres se
        // jouent sur lui.
        public const string CHEMIN_DES_OBJETS_A_GENRES = "Assets/Larsen/Butin/ObjetsAGenres.txt";

        static Butin LireLeFichierDuJeu() => LireLeFichier(CHEMIN_DES_OBJETS, "le fichier d'objets du jeu");

        static Butin LireLeFichierAGenres() => LireLeFichier(CHEMIN_DES_OBJETS_A_GENRES, "le fichier d'objets à genres");

        static Butin LireLeFichier(string chemin, string quoi)
        {
            var texte = AssetDatabase.LoadAssetAtPath<TextAsset>(chemin);
            Assert.That(texte, Is.Not.Null, quoi + " n'est pas à " + chemin);
            Butin butin = null;
            Assert.DoesNotThrow(() => butin = Butin.Lire(texte.text), "le cœur refuse " + quoi);
            return butin;
        }

        // La valeur d'effet d'un commun et celle d'un rare, par effet, écrites ici : les valeurs que le fichier du jeu doit
        // porter, et que le tableau de docs/REGLES.md redit. Un légendaire porte le plafond de son effet.
        static readonly Dictionary<TypeDEffet, double> VALEURS_DES_COMMUNS = new Dictionary<TypeDEffet, double>
        {
            { TypeDEffet.Degats, 2 }, { TypeDEffet.Dash, 0.5 }, { TypeDEffet.Ultime, 1 },
        };
        static readonly Dictionary<TypeDEffet, double> VALEURS_DES_RARES = new Dictionary<TypeDEffet, double>
        {
            { TypeDEffet.Degats, 4 }, { TypeDEffet.Dash, 1 }, { TypeDEffet.Ultime, 2 },
        };
        static readonly Dictionary<TypeDEffet, double> PLAFONDS = new Dictionary<TypeDEffet, double>
        {
            { TypeDEffet.Degats, 5 }, { TypeDEffet.Dash, 1.5 }, { TypeDEffet.Ultime, 3 },
        };

        // Les quinze objets du fichier du jeu, dont neuf de départ : cinq par emplacement (deux communs, deux rares, un
        // légendaire), et un de chaque rareté par emplacement dans le départ ; un effet léger sur chaque commun, un effet
        // net sur chaque rare, le plafond de son effet sur chaque légendaire ; chaque effet porté par deux communs et
        // deux rares, dont un commun et un rare du départ, jamais deux fois dans un emplacement à la même rareté, et chaque
        // objet à rencontrer avec un effet que les objets de départ de son emplacement n'ont pas ; les plafonds du fichier.
        [Test]
        public void LeFichierDuJeuPorteQuinzeObjetsNeufDeDepartEtLeursEffets()
        {
            Butin butin = LireLeFichierDuJeu();
            var raretes = Enum.GetValues(typeof(Rarete)).Cast<Rarete>().ToList();
            var attendusParRarete = new Dictionary<Rarete, int> { { Rarete.Commun, 2 }, { Rarete.Rare, 2 }, { Rarete.Legendaire, 1 } };

            Assert.That(butin.Emplacements.Count, Is.EqualTo(3), "le fichier du jeu n'a pas trois emplacements : " + string.Join(", ", butin.Emplacements));
            Assert.That(butin.Objets.Count, Is.EqualTo(15), "le fichier du jeu n'a pas quinze objets : " + string.Join(", ", butin.Objets.Select(o => o.Nom)));
            Assert.That(butin.Depart.Count, Is.EqualTo(9), "le fichier du jeu n'a pas neuf objets de départ : " + string.Join(", ", butin.Depart.Select(o => o.Nom)));

            foreach (string emplacement in butin.Emplacements)
            {
                Assert.That(butin.Objets.Count(o => o.Emplacement == emplacement), Is.EqualTo(5),
                    "l'emplacement « " + emplacement + " » n'a pas cinq objets");
                foreach (Rarete rarete in raretes)
                {
                    int combien = butin.Objets.Count(o => o.Emplacement == emplacement && o.Rarete == rarete);
                    Assert.That(combien, Is.EqualTo(attendusParRarete[rarete]),
                        "l'emplacement « " + emplacement + " » n'a pas exactement " + attendusParRarete[rarete] + " objet(s) « " + Butin.Nom(rarete) + " »");
                    int auDepart = butin.Depart.Count(o => o.Emplacement == emplacement && o.Rarete == rarete);
                    Assert.That(auDepart, Is.EqualTo(1),
                        "l'emplacement « " + emplacement + " » n'a pas exactement un objet « " + Butin.Nom(rarete) + " » de départ");
                }
                foreach (Rarete rarete in raretes)
                {
                    var effets = butin.Objets.Where(o => o.Emplacement == emplacement && o.Rarete == rarete && o.Effet != null).Select(o => o.Effet.Value).ToList();
                    Assert.That(effets, Is.Unique, "l'emplacement « " + emplacement + " » porte deux fois le même effet en « " + Butin.Nom(rarete) + " » : " + string.Join(", ", effets.Select(e => Butin.Nom(e))));
                }
                // Un objet à rencontrer apporte à son emplacement un effet que ses objets de départ n'avaient pas.
                var effetsDuDepart = butin.Depart.Where(o => o.Emplacement == emplacement && o.Effet != null).Select(o => o.Effet.Value).ToList();
                foreach (Objet objet in butin.Objets.Where(o => o.Emplacement == emplacement && o.Effet != null && !EstDeDepart(o, butin)))
                    Assert.That(effetsDuDepart, Has.No.Member(objet.Effet.Value),
                        "« " + objet.Nom + " », à rencontrer, porte un effet (" + Butin.Nom(objet.Effet.Value) + ") qu'un objet de départ de « " + emplacement + " » a déjà");
            }
            foreach (Objet objet in butin.Objets)
            {
                Assert.That(objet.Effet, Is.Not.Null, "« " + objet.Nom + " » (" + Butin.Nom(objet.Rarete) + ") ne porte aucun effet");
                TypeDEffet effet = objet.Effet.Value;
                double attendue = objet.Rarete == Rarete.Legendaire ? butin.Plafond(effet)
                    : objet.Rarete == Rarete.Commun ? VALEURS_DES_COMMUNS[effet] : VALEURS_DES_RARES[effet];
                Assert.That(objet.ValeurDEffet, Is.EqualTo(attendue).Within(1e-9),
                    "« " + objet.Nom + " » (" + Butin.Nom(objet.Rarete) + ") : l'effet " + Butin.Nom(effet) + " n'a pas la valeur " + attendue.ToString(CultureInfo.InvariantCulture) + " de sa rareté");
            }
            Assert.That(butin.Objets.Where(o => o.Rarete == Rarete.Legendaire).Select(o => o.Effet).Distinct().Count(), Is.EqualTo(3),
                "les trois légendaires ne portent pas chacun un effet différent");
            foreach (Rarete rarete in new[] { Rarete.Commun, Rarete.Rare })
            {
                foreach (TypeDEffet effet in Enum.GetValues(typeof(TypeDEffet)))
                {
                    var porteurs = butin.Objets.Where(o => o.Rarete == rarete && o.Effet == effet).Select(o => o.Nom).ToList();
                    Assert.That(porteurs, Has.Count.EqualTo(2),
                        "l'effet " + Butin.Nom(effet) + " n'est pas porté par exactement deux objets « " + Butin.Nom(rarete) + " » : " + string.Join(", ", porteurs));
                    var duDepart = butin.Depart.Where(o => o.Rarete == rarete && o.Effet == effet).Select(o => o.Nom).ToList();
                    Assert.That(duDepart, Has.Count.EqualTo(1),
                        "l'effet " + Butin.Nom(effet) + " n'est pas porté par exactement un objet « " + Butin.Nom(rarete) + " » du départ : " + string.Join(", ", duDepart));
                }
            }

            foreach (TypeDEffet effet in Enum.GetValues(typeof(TypeDEffet)))
                Assert.That(butin.Plafond(effet), Is.EqualTo(PLAFONDS[effet]).Within(1e-9), "le plafond de l'effet " + Butin.Nom(effet) + " n'est pas celui du fichier du jeu");
        }

        // ------------------------------- la valeur monte avec la rareté

        // Les fautes d'un butin sur ce que vaut sa rareté : un légendaire sans effet, ou dont l'effet n'égale pas son
        // plafond ; pour chaque effet, un commun qui ne vaut pas strictement moins qu'un rare, ou un rare qui ne vaut pas
        // strictement moins que le légendaire (chaque faute nomme les deux objets) ; un effet qui n'a aucun objet à une
        // rareté, ou un butin sans aucune paire comparée, est une faute : l'échantillon ne prouve rien.
        static List<string> FautesDeLaProgressionDesRaretes(Butin butin)
        {
            var fautes = new List<string>();
            foreach (Objet legendaire in butin.Objets.Where(o => o.Rarete == Rarete.Legendaire))
            {
                if (legendaire.Effet == null)
                    fautes.Add("« " + legendaire.Nom + " » : légendaire sans effet");
                else if (Math.Abs(legendaire.ValeurDEffet - butin.Plafond(legendaire.Effet.Value)) > 1e-9)
                    fautes.Add("« " + legendaire.Nom + " » : légendaire à " + legendaire.ValeurDEffet.ToString(CultureInfo.InvariantCulture)
                        + " quand le plafond de " + Butin.Nom(legendaire.Effet.Value) + " est " + butin.Plafond(legendaire.Effet.Value).ToString(CultureInfo.InvariantCulture));
            }
            int paires = 0;
            var echelle = new[] { Rarete.Commun, Rarete.Rare, Rarete.Legendaire };
            foreach (TypeDEffet effet in Enum.GetValues(typeof(TypeDEffet)))
            {
                for (int i = 0; i + 1 < echelle.Length; i++)
                {
                    var bas = butin.Objets.Where(o => o.Rarete == echelle[i] && o.Effet == effet).ToList();
                    var haut = butin.Objets.Where(o => o.Rarete == echelle[i + 1] && o.Effet == effet).ToList();
                    if (bas.Count == 0 || haut.Count == 0)
                    {
                        fautes.Add("l'effet " + Butin.Nom(effet) + " n'a aucun objet « " + Butin.Nom(bas.Count == 0 ? echelle[i] : echelle[i + 1]) + " » : l'échantillon est vide");
                        continue;
                    }
                    foreach (Objet b in bas)
                        foreach (Objet h in haut)
                        {
                            paires++;
                            if (h.ValeurDEffet <= b.ValeurDEffet)
                                fautes.Add("« " + h.Nom + " » (" + Butin.Nom(h.Rarete) + ", " + Butin.Nom(effet) + " " + h.ValeurDEffet.ToString(CultureInfo.InvariantCulture)
                                    + ") ne vaut pas plus que « " + b.Nom + " » (" + Butin.Nom(b.Rarete) + ", " + b.ValeurDEffet.ToString(CultureInfo.InvariantCulture) + ")");
                        }
                }
            }
            if (paires == 0) fautes.Add("aucune paire d'objets comparée : l'échantillon est vide");
            return fautes;
        }

        // Le texte du fichier du jeu où la ligne de l'objet `nom` garde son emplacement et sa rareté, et prend `effetEcrit`
        // (« degats 1 », ou rien) à la place de son effet. Échoue si l'objet n'a pas de ligne.
        static string AvecLEffetDe(string texte, string nom, string effetEcrit)
        {
            var motif = new Regex("^(objet " + nom + " : \\S+ \\S+)[^\r\n]*", RegexOptions.Multiline);
            Assert.That(motif.IsMatch(texte), Is.True, "le fichier du jeu n'a pas de ligne pour « " + nom + " » : le contrôle ne prouve rien");
            return motif.Replace(texte, "$1" + (effetEcrit.Length > 0 ? " " + effetEcrit : ""));
        }

        static string TexteDuFichierDuJeu() => AssetDatabase.LoadAssetAtPath<TextAsset>(CHEMIN_DES_OBJETS).text;

        // Rouge d'abord : sur le fichier du jeu, pour chaque effet, un commun vaut moins qu'un rare, qui vaut moins que le
        // légendaire, lequel porte le plafond ; le contrôle a de quoi comparer.
        [Test]
        public void LaValeurDUnEffetMonteAvecLaRareteDansLeFichierDuJeu()
        {
            var butin = LireLeFichierDuJeu();
            var fautes = FautesDeLaProgressionDesRaretes(butin);
            Assert.That(fautes, Is.Empty, "la valeur d'un effet ne monte pas avec la rareté :\n" + string.Join("\n", fautes));
            Assert.That(butin.Objets.Count(o => o.Rarete == Rarete.Legendaire && o.Effet != null), Is.EqualTo(3), "le fichier du jeu n'a pas ses trois légendaires avec un effet : le contrôle ne prouve rien");
        }

        // Rouge d'abord : le même fichier où la lance à bobine, rare, ne vaut plus que 1 point de dégâts, sous la masse de
        // ferraille, commun, est vu fautif, et la faute nomme la lance.
        [Test]
        public void UnRareSousUnCommunEstVuFautif()
        {
            var fautes = FautesDeLaProgressionDesRaretes(Butin.Lire(AvecLEffetDe(TexteDuFichierDuJeu(), "lance-a-bobine", "degats 1")));
            Assert.That(fautes, Is.Not.Empty, "un rare qui vaut moins qu'un commun n'est pas vu");
            Assert.That(fautes, Has.Some.Contain("lance-a-bobine"), "la faute ne nomme pas le rare : " + string.Join("\n", fautes));
        }

        // Rouge d'abord : le même fichier où la hache du grand ampli, légendaire, ne vaut que 4 points, sous le plafond de 5,
        // est vu fautif et nommé ; sans aucun effet, elle l'est aussi.
        [Test]
        public void UnLegendaireSousSonPlafondOuSansEffetEstVuFautif()
        {
            var sousLePlafond = FautesDeLaProgressionDesRaretes(Butin.Lire(AvecLEffetDe(TexteDuFichierDuJeu(), "hache-du-grand-ampli", "degats 4")));
            Assert.That(sousLePlafond, Has.Some.Contain("hache-du-grand-ampli"), "un légendaire sous son plafond n'est pas vu : " + string.Join("\n", sousLePlafond));
            var sansEffet = FautesDeLaProgressionDesRaretes(Butin.Lire(AvecLEffetDe(TexteDuFichierDuJeu(), "hache-du-grand-ampli", "")));
            Assert.That(sansEffet, Has.Some.Contain("hache-du-grand-ampli").And.Contain("sans effet"), "un légendaire sans effet n'est pas vu : " + string.Join("\n", sansEffet));
        }

        // Rouge d'abord : un fichier sans aucun légendaire à effet n'a rien à comparer au-dessus des rares : chaque effet est
        // une faute d'échantillon vide, plutôt qu'un contrôle qui passe sans rien lire.
        [Test]
        public void UnEchantillonSansLegendaireEstVu()
        {
            string texte = TexteDuFichierDuJeu();
            foreach (string nom in new[] { "hache-du-grand-ampli", "harnois-des-tempetes", "oeil-du-haut-parleur" })
                texte = AvecLEffetDe(texte, nom, "");
            var fautes = FautesDeLaProgressionDesRaretes(Butin.Lire(texte));
            Assert.That(fautes.Count(f => f.Contains("l'échantillon est vide")), Is.EqualTo(3), "un effet sans légendaire n'est pas vu comme un échantillon vide : " + string.Join("\n", fautes));
        }

        // ------------------------------- le tableau du fichier du jeu

        const string TITRE_DU_BUTIN = "## Le butin";
        const string TITRE_DU_FICHIER_DU_JEU = "### Le fichier du jeu";
        static string CheminDesRegles => Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");

        static readonly Dictionary<Rarete, string> RARETES_DU_DOCUMENT = new Dictionary<Rarete, string>
        {
            { Rarete.Commun, "commun" }, { Rarete.Rare, "rare" }, { Rarete.Legendaire, "légendaire" },
        };
        const string AUCUN_EFFET = "aucun";
        const string AUCUN_GENRE = "aucun";

        // Le texte de la sous-section « Le fichier du jeu » de docs/REGLES.md.
        static string SousSectionDuFichierDuJeu()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DU_BUTIN);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DU_BUTIN + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, TITRE_DU_FICHIER_DU_JEU);
            Assert.That(sousSection, Is.Not.Null, "la section « Le butin » n'a pas de sous-section « " + TITRE_DU_FICHIER_DU_JEU + " »");
            return sousSection;
        }

        // Les lignes du tableau d'un texte dont l'en-tête commence par la colonne donnée (« objet » ou « genre ») : du
        // premier « | » après l'en-tête jusqu'à la première ligne qui ne commence pas par « | », sans la ligne « |---| ».
        // Vide si le texte n'a pas ce tableau.
        static List<string> LignesDuTableau(string texte, string premiereColonne)
        {
            var lignes = texte.Split('\n').Select(l => l.Trim()).ToList();
            int entete = lignes.FindIndex(l => l.StartsWith("| " + premiereColonne + " |"));
            var corps = new List<string>();
            if (entete < 0) return corps;
            foreach (string ligne in lignes.Skip(entete + 1))
            {
                if (!ligne.StartsWith("|")) break;
                if (ligne.StartsWith("|---")) continue;
                corps.Add(ligne);
            }
            return corps;
        }

        // Les lignes du tableau des objets d'un texte, celui dont l'en-tête commence par « objet ».
        static List<string> LignesDObjets(string texte) => LignesDuTableau(texte, "objet");

        // Les lignes du tableau des genres d'arme d'un texte, celui dont l'en-tête commence par « genre ».
        static List<string> LignesDesGenres(string texte) => LignesDuTableau(texte, "genre");

        // L'effet d'un objet du fichier, écrit comme dans le tableau mais avec le point décimal : « `degats` 4 » ou « aucun ».
        static string DireLEffet(Objet objet) =>
            objet.Effet == null ? AUCUN_EFFET : "`" + Butin.Nom(objet.Effet.Value) + "` " + objet.ValeurDEffet.ToString(CultureInfo.InvariantCulture);

        // L'effet écrit dans une case du tableau, remis au point décimal ; null si la case est illisible.
        static string LireLEffetDuTableau(string case_)
        {
            if (case_ == AUCUN_EFFET) return AUCUN_EFFET;
            if (!case_.StartsWith("`")) return null;
            int fin = case_.IndexOf('`', 1);
            if (fin < 0) return null;
            string valeur = case_.Substring(fin + 1).Trim().Replace(',', '.');
            if (!double.TryParse(valeur, NumberStyles.Float, CultureInfo.InvariantCulture, out double nombre)) return null;
            return case_.Substring(0, fin + 1) + " " + nombre.ToString(CultureInfo.InvariantCulture);
        }

        const string OUI = "oui";
        const string NON = "non";

        // Vrai si l'objet est dans le départ du butin, cherché par identité ou par nom.
        static bool EstDeDepart(Objet objet, Butin butin) =>
            butin.Depart.Any(o => ReferenceEquals(o, objet) || o.Nom == objet.Nom);

        // Le genre d'un objet du fichier, écrit comme dans le tableau : « `estoc` », ou « aucun » sans genre.
        static string DireLeGenre(Objet objet) => objet.Genre != null ? "`" + objet.Genre.Nom + "`" : AUCUN_GENRE;

        // Les fautes entre des lignes de tableau « | objet | emplacement | rareté | effet | au départ | genre | » et le
        // butin : un objet du fichier que le tableau ne dit pas, un objet du tableau que le fichier n'a pas, une ligne qui
        // n'a pas six colonnes (une colonne « couches » revenue), ou un emplacement, une rareté, un effet, un départ ou un
        // genre qui diffèrent ; une case de départ qui n'est ni « oui » ni « non » est une faute. Chaque faute nomme l'objet.
        static List<string> FautesDuTableauDesObjets(IEnumerable<string> lignes, Butin butin)
        {
            var fautes = new List<string>();
            var vus = new HashSet<string>();
            foreach (string ligne in lignes)
            {
                var colonnes = ligne.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                string nom = colonnes[0].Trim('`');
                if (colonnes.Length != 6)
                {
                    fautes.Add("« " + nom + " » : la ligne n'a pas six colonnes (" + colonnes.Length + ")");
                    continue;
                }
                if (!vus.Add(nom))
                {
                    fautes.Add("« " + nom + " » : écrit deux fois dans le tableau");
                    continue;
                }
                var objet = butin.Trouver(nom);
                if (objet == null)
                {
                    fautes.Add("« " + nom + " » : dans le tableau, mais le fichier du jeu n'a pas cet objet");
                    continue;
                }
                if (colonnes[1] != objet.Emplacement)
                    fautes.Add("« " + nom + " » : emplacement « " + colonnes[1] + " » dans le tableau, « " + objet.Emplacement + " » dans le fichier");
                if (colonnes[2] != RARETES_DU_DOCUMENT[objet.Rarete])
                    fautes.Add("« " + nom + " » : rareté « " + colonnes[2] + " » dans le tableau, « " + RARETES_DU_DOCUMENT[objet.Rarete] + " » dans le fichier");
                string effetDuTableau = LireLEffetDuTableau(colonnes[3]);
                if (effetDuTableau != DireLEffet(objet))
                    fautes.Add("« " + nom + " » : effet « " + colonnes[3] + " » dans le tableau, « " + DireLEffet(objet) + " » dans le fichier");
                string departDuFichier = EstDeDepart(objet, butin) ? OUI : NON;
                if (colonnes[4] != OUI && colonnes[4] != NON)
                    fautes.Add("« " + nom + " » : la case « au départ » (« " + colonnes[4] + " ») n'est ni « oui » ni « non »");
                else if (colonnes[4] != departDuFichier)
                    fautes.Add("« " + nom + " » : au départ « " + colonnes[4] + " » dans le tableau, « " + departDuFichier + " » dans le fichier");
                if (colonnes[5] != DireLeGenre(objet))
                    fautes.Add("« " + nom + " » : genre « " + colonnes[5] + " » dans le tableau, « " + DireLeGenre(objet) + " » dans le fichier");
            }
            foreach (Objet objet in butin.Objets)
                if (!vus.Contains(objet.Nom))
                    fautes.Add("« " + objet.Nom + " » : dans le fichier du jeu, mais le tableau ne le dit pas");
            return fautes;
        }

        // Les fautes entre des lignes de tableau « | genre | élan | coup | récupération | portée | demi-angle | dégâts |
        // enchaîne | » et les genres du butin : un genre du tableau que le fichier n'a pas, un genre du fichier que le
        // tableau ne dit pas, un genre écrit deux fois, une ligne qui n'a pas huit colonnes, ou une valeur qui diffère
        // (les nombres se lisent en tête de case, virgule ou point décimal ; « enchaîne » vaut « oui » ou « non »).
        // Chaque faute nomme le genre.
        static List<string> FautesDuTableauDesGenres(IEnumerable<string> lignes, Butin butin)
        {
            var fautes = new List<string>();
            var vus = new HashSet<string>();
            foreach (string ligne in lignes)
            {
                var colonnes = ligne.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                string nom = colonnes[0].Trim('`');
                if (colonnes.Length != 8)
                {
                    fautes.Add("« " + nom + " » : la ligne n'a pas huit colonnes (" + colonnes.Length + ")");
                    continue;
                }
                if (!vus.Add(nom))
                {
                    fautes.Add("« " + nom + " » : écrit deux fois dans le tableau des genres");
                    continue;
                }
                var genre = butin.TrouverGenre(nom);
                if (genre == null)
                {
                    fautes.Add("« " + nom + " » : dans le tableau des genres, mais le fichier du jeu n'a pas ce genre");
                    continue;
                }
                var attendus = new (string champ, decimal valeur)[]
                {
                    ("élan", genre.Elan), ("coup", genre.Coup), ("récupération", genre.Recuperation), ("portée", genre.Portee),
                    ("demi-angle", genre.DemiAngle), ("dégâts", genre.Degats),
                };
                for (int i = 0; i < attendus.Length; i++)
                {
                    string case_ = colonnes[i + 1];
                    float lu;
                    try { lu = ReglesDuHerosTests.Nombre(case_); }
                    catch (FormatException)
                    {
                        fautes.Add("« " + nom + " » : " + attendus[i].champ + " « " + case_ + " » n'est pas un nombre");
                        continue;
                    }
                    if (Math.Abs(lu - (float)attendus[i].valeur) > 1e-4f)
                        fautes.Add("« " + nom + " » : " + attendus[i].champ + " « " + case_ + " » dans le tableau, "
                            + attendus[i].valeur.ToString(CultureInfo.InvariantCulture) + " dans le fichier");
                }
                string enchaineDuFichier = genre.Enchaine ? OUI : NON;
                if (colonnes[7] != OUI && colonnes[7] != NON)
                    fautes.Add("« " + nom + " » : la case « enchaîne » (« " + colonnes[7] + " ») n'est ni « oui » ni « non »");
                else if (colonnes[7] != enchaineDuFichier)
                    fautes.Add("« " + nom + " » : enchaîne « " + colonnes[7] + " » dans le tableau, « " + enchaineDuFichier + " » dans le fichier");
            }
            foreach (GenreDArme genre in butin.Genres)
                if (!vus.Contains(genre.Nom))
                    fautes.Add("« " + genre.Nom + " » : dans le fichier du jeu, mais le tableau des genres ne le dit pas");
            return fautes;
        }

        // Le tableau de docs/REGLES.md, sous « Le fichier du jeu », dit exactement le fichier du jeu : quinze lignes, aucune
        // faute. Un tableau vide échoue.
        [Test]
        public void LeTableauDuFichierDuJeuEstEgalAuFichier()
        {
            var lignes = LignesDObjets(SousSectionDuFichierDuJeu());
            Assert.That(lignes, Has.Count.EqualTo(15), "le tableau du fichier du jeu de docs/REGLES.md n'a pas quinze lignes d'objet");

            var fautes = FautesDuTableauDesObjets(lignes, LireLeFichierDuJeu());
            Assert.That(fautes, Is.Empty, "le tableau du fichier du jeu de docs/REGLES.md dit autre chose que le fichier :\n" + string.Join("\n", fautes));
        }

        // La ligne du tableau d'un objet, celle qui commence par son nom entre backticks ; échoue si le tableau ne l'a pas.
        static string LigneDe(string texte, string nom)
        {
            string ligne = texte.Split('\n').FirstOrDefault(l => l.TrimStart().StartsWith("| `" + nom + "`"));
            Assert.That(ligne, Is.Not.Null, "le tableau n'a pas de ligne pour « " + nom + " » : le contrôle ne prouve rien");
            return ligne;
        }

        // Rouge d'abord : le même tableau où l'effet de la masse de ferraille passe de 2 à 3 points est fautif, et la faute
        // nomme la masse. Seule la ligne de la masse change : le croc de fonte porte le même effet.
        [Test]
        public void UnEffetChangeDansLeTableauEstVuFautif()
        {
            string texte = SousSectionDuFichierDuJeu();
            string ligne = LigneDe(texte, "masse-de-ferraille");
            string change = texte.Replace(ligne, ligne.Replace("`degats` 2", "`degats` 3"));
            Assert.That(change, Is.Not.EqualTo(texte), "le remplacement n'a rien changé : la ligne de la masse n'a pas « `degats` 2 », le contrôle ne prouve rien");

            var lignes = LignesDObjets(change);
            Assert.That(lignes, Has.Count.EqualTo(15));
            var fautes = FautesDuTableauDesObjets(lignes, LireLeFichierDuJeu());
            Assert.That(fautes, Is.Not.Empty, "un effet changé dans le tableau n'est pas vu");
            Assert.That(fautes, Has.Some.Contain("masse-de-ferraille"), "la faute ne nomme pas l'objet dont l'effet a changé : " + string.Join("\n", fautes));
        }

        // Rouge d'abord : le même tableau sans la ligne de l'aile de tôle est fautif, et la faute nomme l'aile.
        [Test]
        public void UnObjetRetireDuTableauEstVuFautif()
        {
            string texte = SousSectionDuFichierDuJeu();
            string ligne = LigneDe(texte, "aile-de-tole");
            string change = texte.Replace(ligne + "\n", "");
            Assert.That(change, Is.Not.EqualTo(texte), "le retrait n'a rien changé : le contrôle ne prouve rien");

            var lignes = LignesDObjets(change);
            Assert.That(lignes, Has.Count.EqualTo(14));
            var fautes = FautesDuTableauDesObjets(lignes, LireLeFichierDuJeu());
            Assert.That(fautes, Is.Not.Empty, "un objet retiré du tableau n'est pas vu");
            Assert.That(fautes, Has.Some.Contain("aile-de-tole"), "la faute ne nomme pas l'objet retiré : " + string.Join("\n", fautes));
        }

        // Rouge d'abord : le même tableau où la lance à bobine retrouve une case de couches après sa rareté est fautif, et
        // la faute nomme la lance : le butin ne touche plus la musique.
        [Test]
        public void UneCaseDeCouchesRevenueDansLeTableauEstVueFautive()
        {
            string texte = SousSectionDuFichierDuJeu();
            string ligne = LigneDe(texte, "lance-a-bobine");
            Assert.That(ligne, Does.Contain("| rare |"), "la lance à bobine n'est pas « rare » dans le tableau : le contrôle ne prouve rien");
            string change = texte.Replace(ligne, ligne.Replace("| rare |", "| rare | 1 |"));
            Assert.That(change, Is.Not.EqualTo(texte), "le remplacement n'a rien changé : le contrôle ne prouve rien");

            var fautes = FautesDuTableauDesObjets(LignesDObjets(change), LireLeFichierDuJeu());
            Assert.That(fautes, Has.Some.Contain("lance-a-bobine").And.Contain("six colonnes"), "une case de couches revenue n'est pas vue : " + string.Join("\n", fautes));
        }

        // Rouge d'abord : le même tableau où la lance à bobine passe de « oui » à « non » au départ est fautif, et la faute
        // nomme la lance.
        [Test]
        public void UnDepartChangeDansLeTableauEstVuFautif()
        {
            string texte = SousSectionDuFichierDuJeu();
            string ligne = LigneDe(texte, "lance-a-bobine");
            Assert.That(ligne, Does.Contain("| oui |"), "la lance à bobine n'est pas « oui » au départ dans le tableau : le contrôle ne prouve rien");
            string change = texte.Replace(ligne, ligne.Replace("| oui |", "| non |"));
            Assert.That(change, Is.Not.EqualTo(texte), "le remplacement n'a rien changé : le contrôle ne prouve rien");

            var lignes = LignesDObjets(change);
            Assert.That(lignes, Has.Count.EqualTo(15));
            var fautes = FautesDuTableauDesObjets(lignes, LireLeFichierDuJeu());
            Assert.That(fautes, Is.Not.Empty, "un départ changé dans le tableau n'est pas vu");
            Assert.That(fautes, Has.Some.Contain("lance-a-bobine"), "la faute ne nomme pas l'objet dont le départ a changé : " + string.Join("\n", fautes));
        }

        // Rouge d'abord : le même tableau où la lance à bobine passe de « aucun » genre à « `estoc` » est fautif, et la faute
        // nomme la lance : le fichier du jeu ne déclare plus de genre.
        [Test]
        public void UnGenreChangeDansLeTableauEstVuFautif()
        {
            string texte = SousSectionDuFichierDuJeu();
            string ligne = LigneDe(texte, "lance-a-bobine");
            Assert.That(ligne.TrimEnd(), Does.EndWith("| aucun |"), "la lance à bobine n'a pas « aucun » genre dans le tableau : le contrôle ne prouve rien");
            string change = texte.Replace(ligne, ligne.TrimEnd().Substring(0, ligne.TrimEnd().Length - "aucun |".Length) + "`estoc` |");
            Assert.That(change, Is.Not.EqualTo(texte), "le remplacement n'a rien changé : le contrôle ne prouve rien");

            var lignes = LignesDObjets(change);
            Assert.That(lignes, Has.Count.EqualTo(15));
            var fautes = FautesDuTableauDesObjets(lignes, LireLeFichierDuJeu());
            Assert.That(fautes, Is.Not.Empty, "un genre changé dans le tableau n'est pas vu");
            Assert.That(fautes, Has.Some.Contain("lance-a-bobine"), "la faute ne nomme pas l'objet dont le genre a changé : " + string.Join("\n", fautes));
        }

        // Le tableau des genres de docs/REGLES.md, sous « Le fichier du jeu », dit exactement les genres du fichier d'objets à
        // genres, gardé hors du build : deux lignes, aucune faute. Un tableau vide échoue. Le fichier du jeu n'en déclare
        // aucun.
        [Test]
        public void LeTableauDesGenresEstEgalAuFichierAGenres()
        {
            var lignes = LignesDesGenres(SousSectionDuFichierDuJeu());
            Assert.That(lignes, Has.Count.EqualTo(2), "le tableau des genres de docs/REGLES.md n'a pas deux lignes");

            var fautes = FautesDuTableauDesGenres(lignes, LireLeFichierAGenres());
            Assert.That(fautes, Is.Empty, "le tableau des genres de docs/REGLES.md dit autre chose que le fichier à genres :\n" + string.Join("\n", fautes));
            Assert.That(LireLeFichierDuJeu().Genres, Is.Empty, "le fichier d'objets du jeu déclare des genres");
        }

        // Rouge d'abord : le même tableau des genres où les dégâts de la masse passent de 22 à 23 points est fautif, et la
        // faute nomme la masse.
        [Test]
        public void UnChiffreDeGenreChangeDansLeTableauEstVuFautif()
        {
            string texte = SousSectionDuFichierDuJeu();
            string ligne = LignesDesGenres(texte).FirstOrDefault(l => l.StartsWith("| `masse`"));
            Assert.That(ligne, Is.Not.Null, "le tableau des genres n'a pas de ligne pour « masse » : le contrôle ne prouve rien");
            string change = texte.Replace(ligne, ligne.Replace("22 points", "23 points"));
            Assert.That(change, Is.Not.EqualTo(texte), "le remplacement n'a rien changé : la ligne de la masse n'a pas « 22 points », le contrôle ne prouve rien");

            var lignes = LignesDesGenres(change);
            Assert.That(lignes, Has.Count.EqualTo(2));
            var fautes = FautesDuTableauDesGenres(lignes, LireLeFichierAGenres());
            Assert.That(fautes, Is.Not.Empty, "un chiffre de genre changé dans le tableau n'est pas vu");
            Assert.That(fautes, Has.Some.Contain("masse"), "la faute ne nomme pas le genre dont un chiffre a changé : " + string.Join("\n", fautes));
        }

        [Test]
        public void LAssetDuButinEstEntierementRegle()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(CHEMIN_DES_REGLAGES);
            Assert.That(asset, Is.Not.Null, "les réglages du butin ne sont pas à " + CHEMIN_DES_REGLAGES);
            var champs = typeof(ReglagesDuButin).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int)).ToList();
            Assert.That(champs, Is.Not.Empty, "aucun champ lu : le contrôle ne prouve rien");
            var nonRegles = champs.Where(f => !(Convert.ToDouble(f.GetValue(asset)) > 0)).Select(f => f.Name).ToList();
            Assert.That(nonRegles, Is.Empty, "champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));

            int raretes = Enum.GetValues(typeof(Rarete)).Length;
            Assert.That(asset.couleursDesRaretes, Has.Length.EqualTo(raretes), "une couleur par rareté");
            Assert.That(asset.frequencesDesRaretes, Has.Length.EqualTo(raretes), "une fréquence par rareté");
            Assert.That(asset.frequencesDesRaretes, Is.All.GreaterThan(0f), "une rareté n'a pas de note");
            Assert.That(asset.couleursDesRaretes.Select(c => c.a), Is.All.GreaterThan(0f), "la couleur d'une rareté est transparente");

            Assert.That(asset.couleurDuFondDeLaCarte.a, Is.GreaterThan(0f), "le fond de la carte est transparent");
            Assert.That(asset.couleurDuTexteDeLaCarte.a, Is.GreaterThan(0f), "le texte de la carte est transparent");
            Assert.That(asset.couleurDUneCaseVide.a, Is.GreaterThan(0f), "une case vide est transparente");
        }

        // ------------------------------- les mots du butin

        // Le nom d'un objet à l'écran est celui de son fichier sans ses tirets ; sa rareté s'écrit en français, accent
        // compris ; l'effet s'écrit « +4 dégâts », « +0,5 m de dash », « −2 crans d'ultime » (le moins est U+2212),
        // « aucun effet » sans effet ; ce qu'un objet porte est son effet seul, sans aucune couche.
        [Test]
        public void LesMotsDuButinSontCeuxDeLEcran()
        {
            Butin butin = LireLeFichierDuJeu();
            var lance = butin.Trouver("lance-a-bobine");
            Assert.That(lance, Is.Not.Null, "le fichier du jeu n'a plus la lance à bobine : le test ne prouve rien");
            Assert.That(TextesDuButin.NomALEcran(lance), Is.EqualTo("lance a bobine"));
            Assert.That(butin.Objets.Select(TextesDuButin.NomALEcran), Has.None.Contain("-"), "un nom à l'écran garde un tiret");
            Assert.That(TextesDuButin.NomDeLaRarete(Rarete.Commun), Is.EqualTo("commun"));
            Assert.That(TextesDuButin.NomDeLaRarete(Rarete.Rare), Is.EqualTo("rare"));
            Assert.That(TextesDuButin.NomDeLaRarete(Rarete.Legendaire), Is.EqualTo("légendaire"));
            Assert.That(TextesDuButin.CeQuIlPorte(lance), Is.EqualTo("+4 dégâts"), "la carte ne dit pas l'effet seul de la lance");
            Assert.That(TextesDuButin.CeQuIlPorte(null), Is.EqualTo("aucun effet"), "rien porté ne dit pas « aucun effet »");
            Assert.That(butin.Objets.Select(o => TextesDuButin.CeQuIlPorte(o)), Has.None.Contain("couche"), "un objet dit encore ses couches à l'écran");

            var effets = new Dictionary<string, string>
            {
                { "masse-de-ferraille", "+2 dégâts" },
                { "lance-a-bobine", "+4 dégâts" },
                { "gilet-de-cuir-brut", "+0,5 m de dash" },
                { "broigne-a-fusibles", "+1 m de dash" },
                { "perle-de-verre", "−1 cran d'ultime" },
                { "amulette-a-diode", "−2 crans d'ultime" },
                { "hache-du-grand-ampli", "+5 dégâts" },
                { "harnois-des-tempetes", "+1,5 m de dash" },
                { "oeil-du-haut-parleur", "−3 crans d'ultime" },
            };
            foreach (var attendu in effets)
            {
                var objet = butin.Trouver(attendu.Key);
                Assert.That(objet, Is.Not.Null, "le fichier du jeu n'a plus « " + attendu.Key + " » : le test ne prouve rien");
                Assert.That(TextesDuButin.Effet(objet), Is.EqualTo(attendu.Value), "l'effet de « " + attendu.Key + " » ne se lit pas comme l'écran le dit");
            }
            Assert.That(butin.Objets.Select(o => TextesDuButin.Effet(o)), Has.None.Contain("."), "un texte d'effet garde un point décimal");
            Assert.That(butin.Objets.Select(o => TextesDuButin.Effet(o)), Has.None.Contain("-"), "un texte d'effet garde un trait d'union : le moins est U+2212");
            Assert.That(TextesDuButin.Effet(null, 0), Is.EqualTo("aucun effet"));
            Assert.That(TextesDuButin.Effet(TypeDEffet.Degats, 2.5), Is.EqualTo("+2,5 dégâts"));
            Assert.That(TextesDuButin.CeQuIlPorte(butin.Trouver("masse-de-ferraille")), Is.EqualTo("+2 dégâts"));
            Assert.That(TextesDuButin.CeQuIlPorte(butin.Trouver("hache-du-grand-ampli")), Is.EqualTo("+5 dégâts"), "un légendaire ne dit pas l'effet qu'il porte, le plafond de ses dégâts");
            Assert.That(TextesDuButin.NomEtRarete(lance), Is.EqualTo("lance a bobine · rare"));
            Assert.That(TextesDuButin.NomEtRarete(butin.Trouver("hache-du-grand-ampli")), Is.EqualTo("hache du grand ampli · légendaire"));
        }

        // L'emplacement dit le genre d'arme au bout quand l'objet en a un, et seul sinon. Les genres sont gelés hors du
        // build : le mot se juge sur le fichier d'objets à genres gardé.
        [Test]
        public void LEmplacementDitLeGenreDeLArmeAuBout()
        {
            Butin butin = LireLeFichierAGenres();
            var emplacements = new Dictionary<string, string>
            {
                { "lance-a-bobine", "arme · estoc" },
                { "pic-a-ressort", "arme · estoc" },
                { "masse-de-ferraille", "arme · masse" },
                { "hache-du-grand-ampli", "arme" },
                { "faux-a-cable", "arme" },
                { "gilet-de-cuir-brut", "armure" },
            };
            foreach (var attendu in emplacements)
            {
                var objet = butin.Trouver(attendu.Key);
                Assert.That(objet, Is.Not.Null, "le fichier d'objets à genres n'a plus « " + attendu.Key + " » : le test ne prouve rien");
                Assert.That(TextesDuButin.Emplacement(objet), Is.EqualTo(attendu.Value), "l'emplacement de « " + attendu.Key + " » ne se lit pas comme l'écran le dit");
            }
        }

        // ------------------------------- le morceau

        static readonly Vector3 AILLEURS = new Vector3(-300, 0, -300);
        // Le temps du morceau où les gestes commencent : assez loin du départ pour que rien ne tombe avant.
        const int PREMIER_TEMPS = 8;
        // Les images lues par temps quand le test fait passer le morceau.
        const int IMAGES_PAR_TEMPS = 4;
        // Les cibles touchées qui montent l'intensité avant l'échange : assez pour ouvrir une couche au-delà de la première.
        const int CIBLES_TOUCHEES = 12;
        // Les mesures jouées après un échange : assez pour qu'un changement de couches daté par l'échange s'entende et se
        // voie.
        const int MESURES_APRES_L_ECHANGE = 4;

        // Une horloge audio arrêtée, que le test pose où il veut.
        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence { get; }
            public SourceAudioPosee(int frequence) { Frequence = frequence; }
        }

        // Une source qui ne joue rien : l'horloge ne se recale pas sur elle.
        sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        Keyboard clavier;
        Gamepad manette;
        ReglagesDuHeros reglagesDuHeros;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        ComboDuHeros combo;
        EquipementDuHeros equipement;
        SourceAudioPosee source;
        readonly List<GameObject> poses = new List<GameObject>();
        int gestes;

        double DureeDUnTemps => 60.0 / temps.tempo;
        CouchesDuMorceau Plan => horloge.PlanDesCouches;
        Butin Butin => equipement.Butin;

        void Poser()
        {
            reglagesDuHeros = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();

            var heros = Poser(new GameObject("Héros d'essai"));
            controle = heros.AddComponent<ControleDuHeros>();
            controle.reglages = reglagesDuHeros;
            controle.Placer(AILLEURS + Vector3.up);
            controle.UnGesteEstJuge += _ => gestes++;

            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            // L'horloge audio est posée par le test, sans musique entendue : des sources qui ne jouent pas, pour que le
            // recalage ne la ramène pas sur la position d'une vraie source.
            horloge.FabriqueDesSorties = (c, audio) => new SortieMuette();
            source = new SourceAudioPosee(48000) { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            Assert.That(Plan, Is.Not.Null, "le morceau n'a pas de plan des couches : le test ne prouve rien");
            controle.horloge = horloge;

            equipement = Poser(new GameObject("Équipement d'essai")).AddComponent<EquipementDuHeros>();
            equipement.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(CHEMIN_DES_OBJETS);
            Assert.That(equipement.Preparer(), Is.True, "le fichier d'objets du jeu est refusé : " + equipement.Refus);

            combo = Poser(new GameObject("Combo d'essai")).AddComponent<ComboDuHeros>();
            combo.heros = controle;
            combo.horloge = horloge;
            combo.reglages = couches;
            combo.Brancher();
        }

        public override void Setup()
        {
            base.Setup();
            clavier = InputSystem.AddDevice<Keyboard>();
            manette = InputSystem.AddDevice<Gamepad>();
        }

        public override void TearDown()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            gestes = 0;
            foreach (var reglage in new Object[] { reglagesDuHeros, temps, couches, reglagesDeLaSalle, fichierDeLaSalle }.Concat(textes))
                if (reglage != null) Object.DestroyImmediate(reglage);
            textes.Clear();
            Time.timeScale = 1f;
            base.TearDown();
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        // Pose l'horloge audio au temps `t` du morceau, qui peut tomber entre deux temps.
        void PoserLHorloge(double t) => source.TempsDsp = horloge.Depart + t * DureeDUnTemps;

        // Fait passer le morceau de `depuis` à `jusqua`, en temps, image par image : le combo lit chaque image.
        void Jouer(double depuis, double jusqua)
        {
            for (double t = depuis; t < jusqua; t += 1.0 / IMAGES_PAR_TEMPS)
            {
                PoserLHorloge(t);
                combo.Actualiser();
            }
            PoserLHorloge(jusqua);
            combo.Actualiser();
        }

        Objet UnRare() => Butin.Objets.First(o => o.Rarete == Rarete.Rare);

        Objet UnLegendaire() => Butin.Objets.First(o => o.Rarete == Rarete.Legendaire);

        // L'intensité montée de `n` cibles touchées, une par temps à partir du temps `premier` : rend le temps de la
        // dernière.
        long Toucher(int n, long premier = PREMIER_TEMPS)
        {
            for (int i = 0; i < n; i++)
            {
                PoserLHorloge(premier + i);
                combo.Signaler(EvenementDuCombat.CibleTouchee);
            }
            return premier + n - 1;
        }

        // Les changements que le plan a datés après l'échantillon `pression`.
        List<ChangementDeCouches> ChangementsApres(long pression) => Plan.Changements.Where(c => c.Echantillon > pression).ToList();

        // Rouge d'abord : l'intensité montée au-delà du deuxième seuil, un légendaire puis un rare équipés en milieu de
        // mesure ne changent ni l'intensité, ni les couches voulues, ni ce que le plan a daté : le butin ne touche plus la
        // musique. Ni le combo, ni ses temps avant l'érosion, ni l'ultime ne bougent, et aucun geste n'est jugé.
        [Test]
        public void EquiperNeChangeNiLePlanNiLIntensite()
        {
            Poser();
            long derniere = Toucher(CIBLES_TOUCHEES);
            PoserLHorloge(derniere + 1.0 / 3);
            combo.Actualiser();
            int intensite = combo.Intensite.Valeur;
            int voulues = Plan.CouchesVoulues;
            Assert.That(voulues, Is.GreaterThan(1).And.LessThan(Plan.NombreDeCouches),
                "l'intensité n'ouvre pas une couche sans les ouvrir toutes : un changement de plafond ne se verrait pas");
            int valeur = combo.Valeur;
            int avantLErosion = combo.TempsAvantLErosion;
            int charge = controle.Automate.ChargeDeLUltime;
            int juges = gestes;
            var dates = Plan.Changements.ToList();

            foreach (var objet in new[] { UnLegendaire(), UnRare() })
            {
                equipement.Echanger(objet.Emplacement, objet);
                Assert.That(equipement.Porte(objet.Emplacement), Is.SameAs(objet), "« " + objet.Nom + " » n'est pas porté : le test ne prouve rien");
                Assert.That(combo.Intensite.Valeur, Is.EqualTo(intensite), "équiper « " + objet.Nom + " » change l'intensité");
                Assert.That(Plan.CouchesVoulues, Is.EqualTo(voulues), "équiper « " + objet.Nom + " » change les couches voulues");
                Assert.That(Plan.Changements, Is.EqualTo(dates), "équiper « " + objet.Nom + " » fait dater un changement de couches");
            }

            Assert.That(combo.Valeur, Is.EqualTo(valeur), "équiper change le combo");
            Assert.That(combo.TempsAvantLErosion, Is.EqualTo(avantLErosion), "équiper repousse ou avance l'érosion");
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(charge), "équiper charge l'ultime");
            Assert.That(gestes, Is.EqualTo(juges), "équiper est jugé comme un geste");
        }

        // Rouge d'abord : à intensité nulle, un rare équipé en milieu de mesure, puis l'équipement vidé, ne font rien
        // entendre : sur les mesures qui suivent, le plan ne date aucun changement et ne veut que la première couche.
        [Test]
        public void AIntensiteNulleEquiperNiViderNeFontRienEntendre()
        {
            Poser();
            Jouer(0, PREMIER_TEMPS + 0.6);
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(0));
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(1), "à intensité nulle, le morceau ne joue pas sa seule première couche");

            var rare = UnRare();
            equipement.Echanger(rare.Emplacement, rare);
            Assert.That(equipement.Porte(rare.Emplacement), Is.SameAs(rare), "le rare n'est pas porté : le test ne prouve rien");
            long s = horloge.EchantillonsJoues;
            double fin = PREMIER_TEMPS + 0.6 + MESURES_APRES_L_ECHANGE * couches.tempsParMesure;
            Jouer(PREMIER_TEMPS + 0.6, fin);
            Assert.That(ChangementsApres(s), Is.Empty, "l'échange fait dater des couches : " + string.Join(" ; ", ChangementsApres(s)));
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(1), "l'échange ouvre une couche");

            equipement.Vider();
            long vide = horloge.EchantillonsJoues;
            Jouer(fin, fin + MESURES_APRES_L_ECHANGE * couches.tempsParMesure);
            Assert.That(ChangementsApres(vide), Is.Empty, "l'équipement vidé fait dater des couches");
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(1));
            Assert.That(equipement.Porte(rare.Emplacement), Is.Null);
        }

        // ------------------------------- la salle

        static readonly string[] ENTREES = { "nord-est", "nord-ouest", "sud-est", "sud-ouest" };
        // Une salle d'une vague d'un seul ennemi : il suffit de l'abattre pour la nettoyer. Le tireur se touche dès son
        // entrée : il ne sort pas de la neige.
        const string SALLE = "vague apres 2 : tireur@nord-est\n";
        // Une run d'une série de deux salles, `premiere` et `seconde`, qui jouent toutes deux `SALLE` : la première donne
        // un objet au moins rare, puis deux portes mènent à la seconde.
        const string RUN = "serie 2 : premiere seconde\ngain salle 10\ngain cuivre 30\nprix commun 20\nprix rare 45\nprix legendaire 90\n";
        // Le temps au milieu duquel le héros entre dans le cercle : la salle s'ouvre au temps suivant, sa vague deux temps
        // plus tard.
        const int TEMPS_DE_L_ENTREE = 8;
        const int OUVERTURE = TEMPS_DE_L_ENTREE + 1;
        // Le temps de l'image qui voit la salle nettoyée, une fois le dernier ennemi abattu.
        const double IMAGE_DU_NETTOYAGE = OUVERTURE + 3.5;
        const float IMAGE_S = 1f / 60f;
        // Les images où un bouton reste tenu.
        const int IMAGES_TENUES = 30;
        // De combien le héros se place en deçà ou au-delà du rayon du butin.
        const float PRES_DU_BORD = 0.1f;

        ReglagesDeLaSalle reglagesDeLaSalle;
        TextAsset fichierDeLaSalle;
        ReglagesDuButin reglagesDuButin;
        ControleDeLaSalle salle;
        Porte porte;
        Relance relance;
        ButinDuSeuil seuil;
        ControleDeLaRun run;
        EcranDuTemps pause;
        CarteDuButin carte;
        EmplacementsDuHeros cases;
        double atteint;
        readonly List<Object> textes = new List<Object>();

        // Un fichier texte nommé `nom`, détruit avec le reste.
        TextAsset Texte(string nom, string texte)
        {
            var fichier = new TextAsset(texte) { name = nom };
            textes.Add(fichier);
            return fichier;
        }

        // Le héros, son morceau, son combo et ce qu'il porte, puis la salle, sa porte, le butin du seuil, la run qui joue la
        // salle, la relance et la pause ; les entrées du héros et de la pause sont actives.
        void PoserLaSalle()
        {
            Poser();
            reglagesDeLaSalle = SalleEnSceneTests.ReglagesLivres();
            reglagesDuButin = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(CHEMIN_DES_REGLAGES);
            Assert.That(reglagesDuButin, Is.Not.Null, "les réglages du butin ne sont pas à " + CHEMIN_DES_REGLAGES);
            controle.Placer(AILLEURS + Vector3.up);

            var objet = Poser(new GameObject("Salle d'essai"));
            objet.transform.position = AILLEURS;
            salle = objet.AddComponent<ControleDeLaSalle>();
            salle.reglages = reglagesDeLaSalle;
            fichierDeLaSalle = new TextAsset(SALLE);
            salle.fichier = fichierDeLaSalle;
            salle.catalogue = TroisEnnemisTests.CatalogueLivre();
            salle.heros = controle;
            salle.horloge = horloge;
            salle.matiereDuCercle = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Anneau.mat");
            salle.matiereDesEntrees = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Repere.mat");

            var depart = new GameObject("Départ");
            depart.transform.SetParent(objet.transform, false);
            depart.transform.localPosition = new Vector3(3.5f, 0, -3.5f);
            salle.depart = depart.transform;
            var coins = new[] { new Vector3(7, 0, 7), new Vector3(-7, 0, 7), new Vector3(7, 0, -7), new Vector3(-7, 0, -7) };
            salle.entrees = new Transform[ENTREES.Length];
            for (int i = 0; i < ENTREES.Length; i++)
            {
                var entree = new GameObject(ENTREES[i]);
                entree.transform.SetParent(objet.transform, false);
                entree.transform.localPosition = coins[i];
                salle.entrees[i] = entree.transform;
            }

            var battant = Poser(GameObject.CreatePrimitive(PrimitiveType.Cube));
            battant.name = "Porte d'essai";
            battant.transform.position = AILLEURS + new Vector3(0, 0.5f, 10);
            battant.transform.localScale = new Vector3(3, 1, 0.5f);
            porte = battant.AddComponent<Porte>();
            salle.porte = porte;

            seuil = Poser(new GameObject("Seuil d'essai")).AddComponent<ButinDuSeuil>();
            seuil.reglages = reglagesDuButin;
            seuil.equipement = equipement;
            seuil.salle = salle;
            seuil.heros = controle;
            seuil.horloge = horloge;
            seuil.matiere = salle.matiereDuCercle;

            run = Poser(new GameObject("Run d'essai")).AddComponent<ControleDeLaRun>();
            run.fichier = Texte("run", RUN);
            run.salles = new[] { Texte("premiere", SALLE), Texte("seconde", SALLE) };
            run.salle = salle;
            run.heros = controle;
            run.horloge = horloge;
            run.equipement = equipement;
            run.seuil = seuil;
            run.reglages = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            Assert.That(run.reglages, Is.Not.Null, "les réglages de la run ne sont pas à " + RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            run.Brancher();

            relance = Poser(new GameObject("Relance d'essai")).AddComponent<Relance>();
            relance.heros = controle;
            relance.salle = salle;
            relance.combo = combo;
            relance.equipement = equipement;
            relance.seuil = seuil;
            relance.run = run;
            relance.Brancher();

            pause = Poser(new GameObject("Pause d'essai")).AddComponent<EcranDuTemps>();
            pause.horloge = horloge;
            pause.heros = controle;
            pause.Quitter = () => { };

            carte = Poser(new GameObject("Carte d'essai")).AddComponent<CarteDuButin>();
            carte.seuil = seuil;
            carte.reglages = reglagesDuButin;
            carte.NomDeLaTouche = touche => touche.ToUpperInvariant();

            cases = Poser(new GameObject("Cases d'essai")).AddComponent<EmplacementsDuHeros>();
            cases.equipement = equipement;
            cases.reglages = reglagesDuButin;
            cases.combo = combo;

            controle.Entrees.Activer();
            pause.Entrees.Activer();
            Physics.SyncTransforms();
            Image(TEMPS_DE_L_ENTREE - 1);
            gestes = 0;
        }

        // Pose l'horloge audio au temps `t` du morceau, puis joue une image de la salle : le combo, la salle, la run, le
        // seuil.
        void Image(double t)
        {
            atteint = t;
            PoserLHorloge(t);
            combo.Actualiser();
            salle.Actualiser();
            run.Actualiser();
            seuil.Actualiser();
            carte.Actualiser();
            cases.Actualiser();
        }

        // Une image du jeu par les vraies entrées, dans l'ordre du jeu : la pause, puis le héros, puis le seuil.
        void ImageJouee()
        {
            pause.Traiter(pause.Entrees.Lire(temps.seuilDuStick));
            controle.JouerUneImage(IMAGE_S);
            seuil.Actualiser();
            carte.Actualiser();
            cases.Actualiser();
        }

        // Le héros lance la salle, puis abat le seul ennemi de sa vague : la salle est nettoyée à l'image rendue.
        void Nettoyer()
        {
            controle.Placer(salle.depart.position + Vector3.up);
            Image(TEMPS_DE_L_ENTREE + 0.5);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "le héros dans le cercle ne lance pas la salle");
            for (double t = OUVERTURE; t <= OUVERTURE + 3; t += 0.25)
            {
                Image(t);
                Assert.That(seuil.Pose, Is.False, "un objet est posé avant que la salle soit nettoyée");
                Assert.That(seuil.FormeVisible, Is.False, "une forme se voit sur le seuil avant que la salle soit nettoyée");
            }
            Assert.That(salle.EnnemisVivants, Is.EqualTo(1), "la vague n'est pas entrée : le test ne prouve rien");
            salle.Ennemis[0].Encaisser(reglagesDuHeros, salle.Ennemis[0].reglages.pointsDeVie);
            Image(IMAGE_DU_NETTOYAGE);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Nettoyee), "la salle n'est pas nettoyée");
        }

        // Joue l'image qui suit de `temps` temps le temps `depuis`, plus deux échantillons : la sortie de la neige se lit sur
        // un compte d'échantillons entiers, et une image pile à la fin d'une durée peut la voir de peu inachevée.
        void ImageApres(double depuis, double temps)
        {
            Image(depuis + temps + 2.0 / (source.Frequence * DureeDUnTemps));
        }

        // La hauteur de la forme du seuil au-dessus du seuil.
        float HauteurDeLaForme() => seuil.Forme.transform.position.y - seuil.Seuil.y;

        // Place le héros à `distance` du seuil, à plat, du côté de la salle.
        void PlacerAuSeuil(float distance)
        {
            controle.Placer(seuil.Seuil + new Vector3(distance, 0, 0) + Vector3.up);
            Physics.SyncTransforms();
        }

        // Presse `bouton` pour une image, puis le tient `IMAGES_TENUES` images, puis le relâche.
        void PresserEtTenir(UnityEngine.InputSystem.Controls.ButtonControl bouton)
        {
            Press(bouton);
            ImageJouee();
            for (int i = 0; i < IMAGES_TENUES; i++)
            {
                InputSystem.Update();
                ImageJouee();
            }
            Release(bouton);
            ImageJouee();
        }

        // Rouge d'abord : pendant tout le combat, rien sur le seuil ; à l'image du nettoyage, un seul objet, celui que la
        // run du cœur donne à sa première salle pour la graine lue à l'entrée dans le cercle, posé au sol à
        // `distanceDuSeuil` devant la porte, dans la salle, repéré au bord de l'écran. Le premier objet de la run est au
        // moins rare. Sa forme part sous le sol à cette image ; `tempsDApparitionDeLaRecompense` temps plus tard, son centre
        // est à `hauteurDeLObjet`.
        [Test]
        public void AucunObjetAvantLeNettoyageUnSeulApresADeuxMetresDevantLaPorte()
        {
            PoserLaSalle();
            int apparition = reglagesDeLaSalle.TempsDApparitionDeLaRecompense;
            Assert.That(apparition, Is.GreaterThan(0), "l'objet sort sans attendre : le test ne prouve rien");
            Nettoyer();

            Assert.That(seuil.Pose, Is.True, "aucun objet n'est posé sur le seuil de la salle nettoyée");
            Assert.That(seuil.AuSol, Is.Not.Null);
            Assert.That(seuil.FormeVisible, Is.True, "l'objet du seuil ne se voit pas");
            Assert.That(seuil.GetComponentsInChildren<MeshRenderer>().Count(r => r.enabled && r.gameObject.activeInHierarchy), Is.EqualTo(1), "il n'y a pas un seul objet sur le seuil");

            var reference = new Run(PlanDeRun.Lire(RUN), Butin, run.Run.Graine);
            reference.Nettoyer();
            Assert.That(seuil.AuSol, Is.SameAs(reference.AuSeuil), "l'objet n'est pas celui que la run du cœur donne à sa première salle");
            Assert.That(seuil.AuSol.Rarete, Is.Not.EqualTo(Rarete.Commun), "le premier objet de la run est commun");

            var porteAuSol = porte.transform.position;
            porteAuSol.y = salle.depart.position.y;
            Assert.That(Vector3.Distance(seuil.Seuil, porteAuSol), Is.EqualTo(reglagesDuButin.distanceDuSeuil).Within(1e-4f), "l'objet n'est pas à la distance du seuil de la porte");
            Assert.That(Vector3.Dot(porteAuSol - seuil.Seuil, porte.transform.forward), Is.GreaterThan(0), "l'objet est posé hors de la salle");
            Assert.That(seuil.Seuil.y, Is.EqualTo(salle.depart.position.y).Within(1e-4f), "le seuil n'est pas au sol");
            Assert.That(HauteurDeLaForme(), Is.EqualTo(-reglagesDuButin.tailleDeLObjet / 2).Within(1e-4f), "à l'image du nettoyage, la forme n'est pas entièrement sous le sol, son sommet au seuil");
            Assert.That(salle.PointsAReperer.Contains(seuil.Forme.transform), Is.True, "l'objet du seuil n'est pas repéré au bord de l'écran");

            // Sa sortie finie, elle est à son centre, et la salle nettoyée ne pose rien de plus aux images suivantes.
            ImageApres(IMAGE_DU_NETTOYAGE, apparition);
            Assert.That(HauteurDeLaForme(), Is.EqualTo(reglagesDuButin.hauteurDeLObjet).Within(1e-4f), "l'objet n'est pas à sa hauteur une fois sorti");
            Image(atteint + 1);
            Image(atteint + 1);
            Assert.That(seuil.GetComponentsInChildren<MeshRenderer>().Count(r => r.enabled && r.gameObject.activeInHierarchy), Is.EqualTo(1));
            Assert.That(seuil.AuSol, Is.SameAs(reference.AuSeuil));
        }

        // Rouge d'abord : à l'image du nettoyage, l'objet est posé, au sol, repéré, la porte ouverte, et sa forme se voit
        // entièrement sous le sol ; elle monte en ligne droite, à mi-chemin à la moitié de `tempsDApparitionDeLaRecompense`,
        // sortie à `hauteurDeLObjet` à son terme, puis ne bouge plus. La sortie suit l'horloge audio : le temps du jeu
        // ralenti par la fin de salle, ou tenu par un autre pour que la fin de salle ne parte pas, ne la change pas.
        [Test]
        public void LObjetDuSeuilSortDeLaNeigeEnSonTempsRalentiOuNon([Values] bool ralenti)
        {
            PoserLaSalle();
            int apparition = reglagesDeLaSalle.TempsDApparitionDeLaRecompense;
            Assert.That(apparition, Is.GreaterThan(0), "l'objet sort sans attendre : le test ne prouve rien");
            // Le temps du jeu tenu par un autre : la fin de salle ne part pas.
            if (!ralenti) Time.timeScale = 0.5f;
            Nettoyer();

            if (ralenti)
            {
                Assert.That(salle.Fin.EnCours, Is.True, "la fin de salle ne part pas à la chute du dernier ennemi : le test ne prouve rien");
                Assert.That(Time.timeScale, Is.LessThan(1f), "le temps du jeu n'est pas ralenti : le test ne prouve rien");
            }
            else Assert.That(salle.Fin.EnCours, Is.False, "la fin de salle part alors que le temps du jeu est tenu");

            float bas = -reglagesDuButin.tailleDeLObjet / 2;
            float haut = reglagesDuButin.hauteurDeLObjet;
            Assert.That(haut, Is.GreaterThan(bas), "l'objet n'a rien à monter : le test ne prouve rien");
            Assert.That(seuil.Pose, Is.True, "aucun objet n'est posé à l'image du nettoyage");
            Assert.That(seuil.AuSol, Is.Not.Null, "rien n'est au sol à l'image du nettoyage");
            Assert.That(porte.Ouverte, Is.True, "la porte n'est pas ouverte à l'image du nettoyage");
            Assert.That(seuil.FormeVisible, Is.True, "la forme ne se voit pas à l'image du nettoyage");
            Assert.That(salle.PointsAReperer.Contains(seuil.Forme.transform), Is.True, "la forme n'est pas repérée à l'image du nettoyage");
            Assert.That(HauteurDeLaForme(), Is.EqualTo(bas).Within(1e-4f), "à l'image du nettoyage, la forme n'est pas entièrement sous le sol, son sommet au seuil");
            Assert.That(seuil.PartDeLaSortie, Is.EqualTo(0f).Within(1e-4f));

            Image(IMAGE_DU_NETTOYAGE + apparition / 2.0);
            Assert.That(HauteurDeLaForme(), Is.EqualTo((bas + haut) / 2).Within(1e-3f), "à la moitié de sa sortie, la forme n'est pas à mi-chemin");
            Assert.That(seuil.PartDeLaSortie, Is.EqualTo(0.5f).Within(1e-3f));

            ImageApres(IMAGE_DU_NETTOYAGE, apparition);
            Assert.That(HauteurDeLaForme(), Is.EqualTo(haut).Within(1e-4f), "au terme de sa sortie, la forme n'est pas à hauteurDeLObjet");
            Assert.That(seuil.PartDeLaSortie, Is.EqualTo(1f));
            var sortie = seuil.Forme.transform.position;

            Image(atteint + 0.5);
            Image(atteint + 1);
            Assert.That(seuil.Forme.transform.position, Is.EqualTo(sortie), "la forme bouge après sa sortie");
            Assert.That(seuil.PartDeLaSortie, Is.EqualTo(1f));
        }

        // Hors de portée, le bouton ne fait rien ; juste en deçà du rayon, le même bouton équipe.
        [Test]
        public void HorsDePorteeLeBoutonNeFaitRien()
        {
            PoserLaSalle();
            Nettoyer();
            var auSol = seuil.AuSol;

            PlacerAuSeuil(reglagesDuButin.rayonDuButin + PRES_DU_BORD);
            Assert.That(seuil.HerosAPortee(), Is.False);
            PresserEtTenir(clavier.fKey);
            PresserEtTenir(manette.buttonEast);
            Assert.That(seuil.Echanges, Is.EqualTo(0), "le bouton hors de portée échange l'objet");
            Assert.That(seuil.AuSol, Is.SameAs(auSol));
            Assert.That(equipement.Porte(auSol.Emplacement), Is.Null, "le bouton hors de portée équipe l'objet");
            Assert.That(seuil.NotesJouees, Is.EqualTo(0), "le bouton hors de portée fait sonner une note");

            PlacerAuSeuil(reglagesDuButin.rayonDuButin - PRES_DU_BORD);
            Assert.That(seuil.HerosAPortee(), Is.True);
            PresserEtTenir(clavier.fKey);
            Assert.That(equipement.Porte(auSol.Emplacement), Is.SameAs(auSol), "à portée, le bouton n'équipe pas : le test ne prouve rien");
        }

        // À portée, le bouton (B puis F) échange ce qui est au sol avec ce que porte l'emplacement : l'ancien prend la
        // place au sol, et une seconde pression échange de nouveau. Chaque pression, à son image, fait sonner une note, ne
        // change ni l'intensité ni ce que le plan a daté, et n'est jugée comme aucun geste ; un bouton tenu n'échange
        // qu'une fois.
        [Test]
        public void APorteeLeBoutonEquipeEtLAncienPrendLaPlaceAuSol()
        {
            PoserLaSalle();
            Nettoyer();
            var nouveau = seuil.AuSol;
            var ancien = Butin.Objets.First(o => o.Emplacement == nouveau.Emplacement && !ReferenceEquals(o, nouveau));
            equipement.Echanger(ancien.Emplacement, ancien);
            int intensite = combo.Intensite.Valeur;
            var dates = Plan.Changements.ToList();
            int combo0 = combo.Valeur;
            int charge = controle.Automate.ChargeDeLUltime;
            PlacerAuSeuil(reglagesDuButin.rayonDuButin - PRES_DU_BORD);
            gestes = 0;

            Press(manette.buttonEast);
            ImageJouee();
            Assert.That(equipement.Porte(nouveau.Emplacement), Is.SameAs(nouveau), "le bouton de droite n'équipe pas l'objet du seuil");
            Assert.That(seuil.AuSol, Is.SameAs(ancien), "l'ancien objet ne prend pas la place du nouveau au sol");
            Assert.That(seuil.FormeVisible, Is.True);
            Assert.That(seuil.NotesJouees, Is.EqualTo(1), "aucune note ne sonne à la pression");
            Assert.That(seuil.DerniereNote, Is.EqualTo(nouveau.Rarete));
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(intensite), "équiper change l'intensité");
            Assert.That(Plan.Changements, Is.EqualTo(dates), "équiper fait dater un changement de couches");
            for (int i = 0; i < IMAGES_TENUES; i++)
            {
                InputSystem.Update();
                ImageJouee();
            }
            Release(manette.buttonEast);
            ImageJouee();
            Assert.That(seuil.Echanges, Is.EqualTo(1), "le bouton tenu échange encore");

            Press(clavier.fKey);
            ImageJouee();
            Release(clavier.fKey);
            ImageJouee();
            Assert.That(equipement.Porte(nouveau.Emplacement), Is.SameAs(ancien), "une seconde pression ne rend pas l'ancien");
            Assert.That(seuil.AuSol, Is.SameAs(nouveau), "une seconde pression ne repose pas le nouveau au sol");
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(intensite), "rendre l'ancien change l'intensité");
            Assert.That(Plan.Changements, Is.EqualTo(dates), "rendre l'ancien fait dater un changement de couches");
            Assert.That(seuil.NotesJouees, Is.EqualTo(2));

            Assert.That(gestes, Is.EqualTo(0), "équiper est jugé comme un geste");
            Assert.That(combo.Valeur, Is.EqualTo(combo0), "équiper change le combo");
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(charge), "équiper charge l'ultime");
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le bouton d'équipement lance une action du héros");
        }

        // Un emplacement vide : l'objet s'équipe et rien reste au sol, la forme se cache ; la seconde pression le reprend,
        // l'emplacement est de nouveau vide et la forme revient.
        [Test]
        public void SurUnEmplacementVideLaSecondePressionReprendLObjet()
        {
            PoserLaSalle();
            Nettoyer();
            var objet = seuil.AuSol;
            PlacerAuSeuil(reglagesDuButin.rayonDuButin - PRES_DU_BORD);
            var dates = Plan.Changements.ToList();

            PresserEtTenir(manette.buttonEast);
            Assert.That(equipement.Porte(objet.Emplacement), Is.SameAs(objet));
            Assert.That(seuil.AuSol, Is.Null, "l'emplacement vide ne laisse pas rien au sol");
            Assert.That(seuil.FormeVisible, Is.False, "la forme se voit alors que rien n'est au sol");
            // Une transformée sans enfant se compare à une autre comme une collection vide : on cherche celle-là, et pas une autre.
            Assert.That(salle.PointsAReperer.Contains(seuil.Forme.transform), Is.False, "rien au sol est encore repéré");
            Assert.That(Plan.Changements, Is.EqualTo(dates), "équiper fait dater un changement de couches");

            PresserEtTenir(clavier.fKey);
            Assert.That(equipement.Porte(objet.Emplacement), Is.Null, "la seconde pression ne reprend pas l'objet");
            Assert.That(seuil.AuSol, Is.SameAs(objet));
            Assert.That(seuil.FormeVisible, Is.True);
            Assert.That(Plan.Changements, Is.EqualTo(dates), "reprendre l'objet fait dater un changement de couches");
            Assert.That(seuil.NotesJouees, Is.EqualTo(2));
        }

        // Le bouton de droite est aussi celui qui ferme la pause : la pression qui la ferme n'équipe pas, ni tant qu'elle
        // reste tenue. Relâché puis repressé, il équipe.
        [Test]
        public void LaPressionDeBQuiFermeLaPauseNEquipePas()
        {
            PoserLaSalle();
            Nettoyer();
            PlacerAuSeuil(reglagesDuButin.rayonDuButin - PRES_DU_BORD);

            Press(clavier.escapeKey);
            ImageJouee();
            Release(clavier.escapeKey);
            ImageJouee();
            Assert.That(pause.Ouvert, Is.True, "Échap n'ouvre pas la pause");

            Press(manette.buttonEast);
            ImageJouee();
            Assert.That(pause.Ouvert, Is.False, "le bouton de droite ne reprend pas");
            for (int i = 0; i < IMAGES_TENUES; i++)
            {
                InputSystem.Update();
                ImageJouee();
            }
            Release(manette.buttonEast);
            ImageJouee();
            Assert.That(seuil.Echanges, Is.EqualTo(0), "la pression qui ferme la pause équipe l'objet");
            Assert.That(seuil.NotesJouees, Is.EqualTo(0));

            PresserEtTenir(manette.buttonEast);
            Assert.That(seuil.Echanges, Is.EqualTo(1), "la pause fermée, le bouton de droite n'équipe pas : le test ne prouve rien");
        }

        // La porte franchie mène à la salle suivante, sans relance, et le héros garde ce qu'il porte ; l'objet laissé
        // disparaît et n'est plus repéré.
        [Test]
        public void LaPorteFranchieMeneALaSalleSuivanteEtGardeLEquipement()
        {
            PoserLaSalle();
            Nettoyer();
            var porte0 = seuil.AuSol;
            PlacerAuSeuil(reglagesDuButin.rayonDuButin - PRES_DU_BORD);
            PresserEtTenir(manette.buttonEast);
            Assert.That(equipement.Porte(porte0.Emplacement), Is.SameAs(porte0), "l'objet du seuil n'est pas équipé : le test ne prouve rien");
            int valeur = combo.Valeur;
            string avant = salle.fichier.name;

            // La porte franchie lance le passage ; la salle change au plus noir, la fermeture du voile passée.
            controle.Placer(porte.transform.position + Vector3.forward * 1.5f);
            Physics.SyncTransforms();
            Image(OUVERTURE + 6);
            Assert.That(run.EnPassage, Is.True, "franchir la porte ne lance pas le passage");
            Assert.That(salle.fichier.name, Is.EqualTo(avant), "la salle change avant le plus noir");
            Image(OUVERTURE + 6 + run.reglages.tempsDeFermeture);
            Assert.That(relance.Relances, Is.EqualTo(0), "franchir la porte relance la salle");
            Assert.That(salle.fichier.name, Is.Not.EqualTo(avant).And.EqualTo(run.Run.Salle), "franchir la porte ne mène pas à la salle suivante");
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "la salle suivante ne s'ouvre pas au plus noir");
            Assert.That(equipement.Porte(porte0.Emplacement), Is.SameAs(porte0), "la porte franchie fait perdre l'équipement");
            Assert.That(combo.Valeur, Is.EqualTo(valeur), "la porte franchie change le combo");
            Assert.That(seuil.Pose, Is.False, "l'objet laissé reste sur le seuil");
            Assert.That(seuil.FormeVisible, Is.False);
            Assert.That(salle.PointsAReperer.Contains(seuil.Forme.transform), Is.False, "l'objet laissé est encore repéré");
        }

        // La mort puis la relance vident l'équipement, et le morceau ne veut plus que sa première couche ; l'objet laissé
        // disparaît, et la run est close : la suivante repartira de sa première salle.
        [Test]
        public void LaMortPuisLaRelanceVidentLEquipement()
        {
            PoserLaSalle();
            Nettoyer();
            var objet = seuil.AuSol;
            PlacerAuSeuil(reglagesDuButin.rayonDuButin - PRES_DU_BORD);
            PresserEtTenir(manette.buttonEast);
            Assert.That(equipement.Porte(objet.Emplacement), Is.SameAs(objet));

            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            relance.Relancer();
            Assert.That(equipement.Porte(objet.Emplacement), Is.Null, "la relance après la mort garde l'équipement");
            Assert.That(equipement.Equipement.Portes, Is.Empty);
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(0), "la relance ne remet pas l'intensité à zéro");
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(1), "après la relance, le morceau veut plus que sa première couche");
            Assert.That(seuil.Pose, Is.False, "l'objet laissé reste sur le seuil");
            Assert.That(seuil.FormeVisible, Is.False);
            Assert.That(run.Partie, Is.False, "la mort ne clôt pas la run");
        }

        // ------------------------------- la carte et les cases

        const string TOUCHES_ATTENDUES = "B | F";

        // Les lignes que la carte dit, telles qu'elles s'écrivent : une par rangée.
        string[] LignesDeLaCarte() => carte.Texte.Split('\n');

        // Le texte d'effet d'un objet, écrit ici sans passer par les mots du butin : « +4 dégâts », « +0,5 m de dash »,
        // « −2 crans d'ultime » (le moins est U+2212), « aucun effet » ; la valeur sans décimale inutile, virgule décimale.
        static string EffetAttendu(Objet objet)
        {
            if (objet.Effet == null) return "aucun effet";
            string n = objet.ValeurDEffet.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',');
            switch (objet.Effet.Value)
            {
                case TypeDEffet.Degats: return "+" + n + " dégâts";
                case TypeDEffet.Dash: return "+" + n + " m de dash";
                default: return "−" + n + " cran" + (objet.ValeurDEffet >= 2 ? "s" : "") + " d'ultime";
            }
        }

        // Ce qu'un objet porte, écrit ici sans passer par les mots du butin : son effet seul, « +2 dégâts », et « aucun
        // effet » pour rien. Aucune couche : le butin ne touche plus la musique.
        static string CeQuIlPorteAttendu(Objet o) => o != null ? EffetAttendu(o) : "aucun effet";

        // Les lignes d'une carte dont l'objet au sol est `auSol` (nul : rien), écrites ici sans passer par les mots du butin :
        // le nom sans tirets et la rareté en français sur une ligne, l'emplacement suivi du nom du genre d'arme de l'objet au
        // sol quand il en a un (« arme · estoc »), l'effet (le moins est U+2212, la virgule est décimale) sur une ligne, ce
        // que l'emplacement porte : son nom, puis son effet, absent devant un emplacement vide ; les touches. Six lignes au
        // plus.
        static string[] LignesAttendues(Objet auSol, string emplacement, Objet porte)
        {
            string Nom(Objet o) => o.Nom.Replace('-', ' ');
            var raretes = new Dictionary<Rarete, string> { { Rarete.Commun, "commun" }, { Rarete.Rare, "rare" }, { Rarete.Legendaire, "légendaire" } };
            var lignes = new List<string>();
            lignes.Add(auSol != null ? Nom(auSol) + " · " + raretes[auSol.Rarete] : "rien");
            lignes.Add("emplacement : " + emplacement + (auSol != null && auSol.Genre != null ? " · " + auSol.Genre.Nom : ""));
            lignes.Add(CeQuIlPorteAttendu(auSol));
            lignes.Add("à la place de : " + (porte != null ? Nom(porte) : "rien"));
            if (porte != null) lignes.Add(CeQuIlPorteAttendu(porte));
            lignes.Add(TOUCHES_ATTENDUES + " : équiper");
            return lignes.ToArray();
        }

        // Rouge d'abord : sans place posée, ou hors de portée, la carte est cachée ; à portée elle se montre et dit
        // exactement les cinq lignes de l'objet au sol, l'emplacement vide : son effet seul, « à la place de : rien » sans
        // ligne de ce qu'il porte, les touches du bouton. Aucune ligne ne nomme une couche.
        [Test]
        public void LaCarteSeMontreSeulementAPorteeEtDitSesLignes()
        {
            PoserLaSalle();
            carte.Actualiser();
            Assert.That(carte.Visible, Is.False, "la carte se voit avant le nettoyage de la salle");
            Nettoyer();
            var auSol = seuil.AuSol;

            PlacerAuSeuil(reglagesDuButin.rayonDuButin + PRES_DU_BORD);
            ImageJouee();
            Assert.That(seuil.Pose, Is.True);
            Assert.That(seuil.HerosAPortee(), Is.False);
            Assert.That(carte.Visible, Is.False, "la carte se voit hors de portée");
            Assert.That(carte.Texte, Is.Empty);

            PlacerAuSeuil(reglagesDuButin.rayonDuButin - PRES_DU_BORD);
            ImageJouee();
            Assert.That(carte.Visible, Is.True, "la carte ne se voit pas à portée");
            var lignes = LignesDeLaCarte();
            Assert.That(lignes, Has.Length.EqualTo(5));
            Assert.That(lignes, Is.EqualTo(LignesAttendues(auSol, auSol.Emplacement, null)));
            Assert.That(lignes[2], Is.EqualTo(EffetAttendu(auSol)), "la carte ne dit pas l'effet seul de l'objet au sol");
            Assert.That(lignes, Has.None.Contain("couche"), "la carte nomme encore une couche");
            Assert.That(lignes[3], Is.EqualTo("à la place de : rien"));
            Assert.That(lignes[4], Is.EqualTo("B | F : équiper"));
            Assert.That(carte.Affichage.enabled, Is.True);

            PlacerAuSeuil(reglagesDuButin.rayonDuButin + PRES_DU_BORD);
            ImageJouee();
            Assert.That(carte.Visible, Is.False, "la carte reste visible quand le héros s'éloigne");
        }

        // Ce que la carte dit suit ce qui est porté : après l'équipement sur un emplacement vide, le sol ne porte rien, la
        // carte dit « rien », « aucun effet », le nom de l'objet qu'elle remplacerait et la ligne de ce qu'il porte ; une
        // seconde pression remet l'objet au sol, et la carte redit ses lignes. Un objet déjà porté se lit dans « à la place
        // de », suivi de son effet.
        [Test]
        public void LaCarteSuitCeQuiEstAuSolEtCeQuiEstPorte()
        {
            PoserLaSalle();
            Nettoyer();
            var objet = seuil.AuSol;
            PlacerAuSeuil(reglagesDuButin.rayonDuButin - PRES_DU_BORD);

            PresserEtTenir(manette.buttonEast);
            Assert.That(seuil.AuSol, Is.Null, "l'emplacement vide laisse un objet au sol : le test ne prouve rien");
            Assert.That(carte.Visible, Is.True, "la carte se cache quand le sol ne porte rien");
            var lignes = LignesDeLaCarte();
            Assert.That(lignes, Is.EqualTo(LignesAttendues(null, objet.Emplacement, objet)));
            Assert.That(lignes[0], Is.EqualTo("rien"));
            Assert.That(lignes, Has.Length.EqualTo(6));
            Assert.That(lignes[2], Is.EqualTo("aucun effet"), "rien au sol ne dit pas « aucun effet »");
            Assert.That(lignes[3], Is.EqualTo("à la place de : " + objet.Nom.Replace('-', ' ')));
            Assert.That(lignes[4], Is.EqualTo(CeQuIlPorteAttendu(objet)), "la carte ne dit pas ce que porte l'emplacement");

            PresserEtTenir(clavier.fKey);
            Assert.That(seuil.AuSol, Is.SameAs(objet));
            Assert.That(LignesDeLaCarte(), Is.EqualTo(LignesAttendues(objet, objet.Emplacement, null)));

            // Un autre objet du même emplacement, porté : il se lit dans « à la place de », puis son effet.
            var porte = Butin.Objets.First(o => o.Emplacement == objet.Emplacement && !ReferenceEquals(o, objet));
            equipement.Echanger(porte.Emplacement, porte);
            ImageJouee();
            var avecPorte = LignesDeLaCarte();
            Assert.That(avecPorte, Is.EqualTo(LignesAttendues(objet, objet.Emplacement, porte)));
            int indiceDeLaPlace = Array.IndexOf(avecPorte, "à la place de : " + porte.Nom.Replace('-', ' '));
            Assert.That(indiceDeLaPlace, Is.GreaterThanOrEqualTo(0), "la carte ne dit pas ce que l'objet remplace");
            Assert.That(avecPorte[indiceDeLaPlace + 1], Is.EqualTo(EffetAttendu(porte)),
                "la ligne qui suit « à la place de : » ne dit pas l'effet seul de l'objet porté");
        }

        // Sous la pause, la carte est cachée, et elle revient quand la pause se ferme ; le héros tombé, elle est cachée aussi,
        // alors que l'objet est posé et à portée.
        [Test]
        public void SousLaPauseEtLeHerosTombeLaCarteEstCachee()
        {
            PoserLaSalle();
            Nettoyer();
            PlacerAuSeuil(reglagesDuButin.rayonDuButin - PRES_DU_BORD);
            ImageJouee();
            Assert.That(carte.Visible, Is.True, "la carte ne se voit pas à portée : le test ne prouve rien");

            pause.Ouvrir();
            carte.Actualiser();
            Assert.That(seuil.HerosAPortee(), Is.True);
            Assert.That(carte.Visible, Is.False, "la carte se voit sous la pause");
            pause.Fermer();
            carte.Actualiser();
            Assert.That(carte.Visible, Is.True, "la carte ne revient pas à la fermeture de la pause");

            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            carte.Actualiser();
            Assert.That(seuil.Pose && seuil.HerosAPortee(), Is.True, "le héros tombé n'est plus à portée : le test ne prouve rien");
            Assert.That(carte.Visible, Is.False, "la carte se voit quand le héros est tombé");
        }

        // La carte et les cases ne reçoivent aucune entrée, sont des toiles posées par-dessus l'écran sous celles de la pause
        // et de l'écran de mort, et ne sont fabriquées qu'une fois.
        [Test]
        public void LaCarteEtLesCasesSontDesToilesSansEntreeSousLaPause()
        {
            PoserLaSalle();
            carte.Actualiser();
            cases.Actualiser();
            var toileDeLaCarte = carte.Toile;
            var toileDesCases = cases.Toile;
            foreach (var toile in new[] { toileDeLaCarte, toileDesCases })
            {
                Assert.That(toile, Is.Not.Null);
                Assert.That(toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
                Assert.That(toile.sortingOrder, Is.LessThan(EcranDuTemps.ORDRE_DE_LA_TOILE - 1), "la toile passe au-dessus de la pause ou de l'écran de mort");
                var graphiques = toile.GetComponentsInChildren<UnityEngine.UI.Graphic>(true);
                Assert.That(graphiques, Is.Not.Empty, "la toile n'a aucun graphique : le contrôle ne prouve rien");
                Assert.That(graphiques.Where(g => g.raycastTarget), Is.Empty, "un graphique reçoit les entrées");
            }
            Assert.That(carte.GetComponentsInChildren<UnityEngine.EventSystems.EventSystem>(true), Is.Empty, "la carte pose un EventSystem");
            Assert.That(cases.GetComponentsInChildren<UnityEngine.EventSystems.EventSystem>(true), Is.Empty, "les cases posent un EventSystem");
            carte.Actualiser();
            cases.Actualiser();
            Assert.That(carte.Toile, Is.SameAs(toileDeLaCarte), "la toile de la carte est refabriquée");
            Assert.That(cases.Toile, Is.SameAs(toileDesCases), "la toile des cases est refabriquée");
            Assert.That(cases.Cases, Has.Count.EqualTo(Butin.Emplacements.Count), "il n'y a pas une case par emplacement");
        }

        // Le texte de la carte tient dans la carte : pour chaque objet du jeu au sol, devant chaque objet du même emplacement
        // et devant rien, et pour rien au sol, sa hauteur et sa largeur voulues tiennent dans la place intérieure, de la
        // taille des réglages moins le rembourrage.
        [Test]
        public void LeTexteDeLaCarteTientDansLaCarteAuPireDesNoms()
        {
            PoserLaSalle();
            carte.Fabriquer();
            var texte = carte.Affichage;
            Assert.That(texte, Is.Not.Null, "la carte n'a pas de texte");
            float largeur = reglagesDuButin.largeurDeLaCarte - 2 * reglagesDuButin.margeDeLaCarte;
            float hauteur = reglagesDuButin.hauteurDeLaCarte - 2 * reglagesDuButin.margeDeLaCarte;
            Assert.That(texte.rectTransform.rect.width, Is.EqualTo(largeur).Within(0.5f), "le texte n'est pas à la marge de la carte en largeur");
            Assert.That(texte.rectTransform.rect.height, Is.EqualTo(hauteur).Within(0.5f), "le texte n'est pas à la marge de la carte en hauteur");

            var plan = PlanDeRun.Lire(AssetDatabase.LoadAssetAtPath<TextAsset>(RunEnSceneEnEssai.CHEMIN_DE_LA_RUN).text);
            int pire = Enum.GetValues(typeof(Rarete)).Cast<Rarete>().Max(r => plan.Prix(r));
            Assert.That(pire, Is.GreaterThan(0), "le plus grand prix du fichier de run est nul : la ligne de prix au pire ne prouve rien");

            int verifies = 0;
            int avecPrix = 0;
            int nouveaux = 0;
            void Tient(Objet auSol, string emplacement, Objet porte)
            {
                string quoi = (auSol != null ? auSol.Nom : "rien") + " devant " + (porte != null ? porte.Nom : "rien");
                // Sans prix (le seuil), puis avec le plus grand prix du fichier, à vendre et rendu ; à vendre et marqué
                // « nouveau » pour un objet qui n'est pas du départ, le seul que l'étal puisse montrer jamais vu.
                bool peutEtreNouveau = auSol != null && !Butin.Depart.Contains(auSol);
                var formes = new List<(int prix, bool rendu, bool nouveau)> { (-1, false, false), (pire, false, false), (pire, true, false) };
                if (peutEtreNouveau) formes.Add((pire, false, true));
                foreach (var (prix, rendu, nouveau) in formes)
                {
                    var lignes = CarteDuButin.Lignes(auSol, emplacement, porte, TOUCHES_ATTENDUES, prix, rendu, nouveau);
                    Assert.That(lignes, Has.Count.LessThanOrEqualTo(7), quoi + " : la carte a plus de sept lignes");
                    texte.text = string.Join("\n", lignes);
                    string cas = quoi + (prix >= 0 ? (rendu ? ", prix rendu " : ", prix ") + prix : "") + (nouveau ? ", nouveau" : "");
                    if (nouveau)
                    {
                        Assert.That(lignes[0], Does.EndWith(TextesDuButin.MARQUE_NOUVEAU), cas + " : la première ligne ne finit pas par « nouveau »");
                        nouveaux++;
                    }
                    Assert.That(texte.preferredHeight, Is.LessThanOrEqualTo(hauteur), cas + " : le texte est plus haut que la carte :\n" + texte.text);
                    Assert.That(texte.preferredWidth, Is.LessThanOrEqualTo(largeur), cas + " : le texte est plus large que la carte :\n" + texte.text);
                    verifies++;
                    if (prix < 0) continue;
                    Assert.That(texte.text, Does.Contain((rendu ? "rend " : "") + pire + " cuivre"), cas + " : la ligne de prix n'est pas dans le texte :\n" + texte.text);
                    avecPrix++;
                }
            }
            foreach (var objet in Butin.Objets)
            {
                Tient(objet, objet.Emplacement, null);
                foreach (var autre in Butin.Objets.Where(o => o.Emplacement == objet.Emplacement && !ReferenceEquals(o, objet)))
                    Tient(objet, objet.Emplacement, autre);
            }
            foreach (var emplacement in Butin.Emplacements)
                foreach (var porte in Butin.Objets.Where(o => o.Emplacement == emplacement))
                    Tient(null, emplacement, porte);
            Assert.That(verifies, Is.GreaterThan(Butin.Objets.Count), "peu de cas vérifiés : le contrôle ne prouve rien");
            Assert.That(avecPrix, Is.GreaterThan(Butin.Objets.Count), "peu de cas vérifiés avec la ligne de prix : le contrôle ne prouve rien");
            Assert.That(nouveaux, Is.GreaterThanOrEqualTo(Butin.Objets.Count - Butin.Depart.Count), "peu de cas vérifiés avec « nouveau » : le contrôle ne prouve rien");
        }

        // Rouge d'abord : la carte d'une arme à genre dit le genre au bout de sa ligne d'emplacement, « emplacement : arme ·
        // estoc », sans ligne de plus que celle d'une arme sans genre ; rien au sol dit l'emplacement nu. Les genres sont
        // gelés hors du build : la carte se juge sur le fichier d'objets à genres gardé.
        [Test]
        public void LaCarteDitLeGenreDeLArmeAuBoutDeLEmplacementSansLigneDePlus()
        {
            Butin butin = LireLeFichierAGenres();
            var lance = butin.Trouver("lance-a-bobine");
            var hache = butin.Trouver("hache-du-grand-ampli");
            Assert.That(lance, Is.Not.Null, "le fichier d'objets à genres n'a plus la lance à bobine : le test ne prouve rien");
            Assert.That(hache, Is.Not.Null, "le fichier d'objets à genres n'a plus la hache du grand ampli : le test ne prouve rien");
            Assert.That(lance.Genre, Is.Not.Null, "la lance à bobine n'a plus de genre : le test ne prouve rien");
            Assert.That(hache.Genre, Is.Null, "la hache du grand ampli a un genre : le test ne prouve rien");

            var avecGenre = CarteDuButin.Lignes(lance, "arme", null, TOUCHES_ATTENDUES);
            var sansGenre = CarteDuButin.Lignes(hache, "arme", null, TOUCHES_ATTENDUES);
            Assert.That(avecGenre, Has.Count.EqualTo(sansGenre.Count), "le genre ajoute une ligne à la carte");
            Assert.That(avecGenre[1], Is.EqualTo("emplacement : arme · estoc"));
            Assert.That(sansGenre[1], Is.EqualTo("emplacement : arme"), "une arme sans genre dit un genre");

            var rien = CarteDuButin.Lignes(null, "arme", lance, TOUCHES_ATTENDUES);
            Assert.That(rien[1], Is.EqualTo("emplacement : arme"), "rien au sol dit un genre");
        }

        // Sans prix, les lignes sont exactement celles du seuil, comme avec quatre arguments ; avec un prix, une ligne de plus
        // s'insère en deuxième position : « 45 cuivre », ou « rend 45 cuivre » quand le prix est rendu. Sept lignes au plus.
        [Test]
        public void LaLigneDePrixSInsereEnDeuxiemePositionEtSansPrixLesLignesNeChangentPas()
        {
            var objets = Butin.Objets.ToList();
            var auSol = objets.First(o => o.Rarete == Rarete.Rare);
            var porte = objets.First(o => o.Emplacement == auSol.Emplacement && !ReferenceEquals(o, auSol));
            var cas = new (Objet, Objet)[] { (auSol, porte), (auSol, null), (null, porte) };
            foreach (var (a, p) in cas)
            {
                var sansPrix = CarteDuButin.Lignes(a, auSol.Emplacement, p, TOUCHES_ATTENDUES);
                Assert.That(CarteDuButin.Lignes(a, auSol.Emplacement, p, TOUCHES_ATTENDUES, -1), Is.EqualTo(sansPrix), "un prix négatif change les lignes");
                Assert.That(CarteDuButin.Lignes(a, auSol.Emplacement, p, TOUCHES_ATTENDUES, -1, true), Is.EqualTo(sansPrix), "un prix négatif rendu change les lignes");
                Assert.That(sansPrix, Is.EqualTo(LignesAttendues(a, auSol.Emplacement, p)), "les lignes sans prix ne sont pas celles du seuil");

                var aVendre = CarteDuButin.Lignes(a, auSol.Emplacement, p, TOUCHES_ATTENDUES, 45);
                var rendu = CarteDuButin.Lignes(a, auSol.Emplacement, p, TOUCHES_ATTENDUES, 45, true);
                Assert.That(aVendre, Has.Count.EqualTo(sansPrix.Count + 1), "le prix n'ajoute pas une ligne");
                Assert.That(rendu, Has.Count.EqualTo(sansPrix.Count + 1), "le prix rendu n'ajoute pas une ligne");
                Assert.That(aVendre[1], Is.EqualTo("45 cuivre"));
                Assert.That(rendu[1], Is.EqualTo("rend 45 cuivre"));
                Assert.That(aVendre.Where((l, i) => i != 1), Is.EqualTo(sansPrix), "le prix change les autres lignes");
                Assert.That(rendu.Where((l, i) => i != 1), Is.EqualTo(sansPrix), "le prix rendu change les autres lignes");
                Assert.That(rendu, Has.Count.LessThanOrEqualTo(7), "la carte a plus de sept lignes");
            }
            var zero = CarteDuButin.Lignes(auSol, auSol.Emplacement, porte, TOUCHES_ATTENDUES, 0);
            Assert.That(zero[1], Is.EqualTo("0 cuivre"), "un prix de zéro n'a pas sa ligne");
            Assert.That(CarteDuButin.Lignes(auSol, auSol.Emplacement, porte, TOUCHES_ATTENDUES, 45, true), Has.Count.EqualTo(7), "devant un emplacement porté, la carte n'a pas ses sept lignes");
        }

        // La carte est dans le coin bas droit et les cases sous la rangée du combo, là où les fonctions de leurs rectangles les
        // posent, sur un écran de `hauteur` pixels : ce que la fonction calcule est ce que la toile fabrique.
        [Test]
        public void LaCarteEtLesCasesSontOuLeursFonctionsLesPosent()
        {
            PoserLaSalle();
            carte.Actualiser();
            cases.Actualiser();
            const float LARGEUR = 1600, HAUTEUR = 900;

            var cadre = carte.Fond.rectTransform;
            Assert.That(cadre.anchorMin, Is.EqualTo(cadre.anchorMax), "la carte n'est pas ancrée en un seul point");
            var ancreDeLaCarte = new Vector2(cadre.anchorMin.x * LARGEUR, cadre.anchorMin.y * HAUTEUR);
            var coin = ancreDeLaCarte + cadre.anchoredPosition - Vector2.Scale(cadre.pivot, cadre.sizeDelta);
            var attendue = CarteDuButin.Rectangle(reglagesDuButin, LARGEUR, HAUTEUR);
            Assert.That(RectsPres(new Rect(coin, cadre.sizeDelta), attendue), Is.True, "la carte " + new Rect(coin, cadre.sizeDelta) + " n'est pas où sa fonction la pose : " + attendue);
            Assert.That(attendue.xMax, Is.EqualTo(LARGEUR - reglagesDuButin.margeDeLaCarte).Within(0.01f), "la carte n'est pas à la marge du bord droit");
            Assert.That(attendue.yMin, Is.EqualTo(reglagesDuButin.margeDeLaCarte).Within(0.01f), "la carte n'est pas à la marge du bas");

            Assert.That(cases.Cases, Is.Not.Empty);
            var unies = new List<Rect>();
            for (int i = 0; i < cases.Cases.Count; i++)
            {
                var rect = cases.Cases[i].rectTransform;
                Assert.That(rect.anchorMin, Is.EqualTo(rect.anchorMax), "une case n'est pas ancrée en un seul point");
                var ancre = new Vector2(rect.anchorMin.x * LARGEUR, rect.anchorMin.y * HAUTEUR);
                var vue = new Rect(ancre + rect.anchoredPosition - Vector2.Scale(rect.pivot, rect.sizeDelta), rect.sizeDelta);
                unies.Add(vue);
                var voulue = EmplacementsDuHeros.RectangleDUneCase(reglagesDuButin, reglagesDuHeros, couches, i, HAUTEUR);
                Assert.That(RectsPres(vue, voulue), Is.True, "la case " + i + " " + vue + " n'est pas où sa fonction la pose : " + voulue);
                Assert.That(vue.width, Is.EqualTo(reglagesDuButin.coteDUneCase).Within(0.01f));
                Assert.That(vue.height, Is.EqualTo(reglagesDuButin.coteDUneCase).Within(0.01f));
                if (i > 0) Assert.That(vue.xMin - unies[i - 1].xMax, Is.EqualTo(reglagesDuButin.ecartEntreLesCases).Within(0.01f), "l'écart entre deux cases n'est pas celui des réglages");
            }
            var rangee = CompteurDuCombo.RectangleDeLaRangee(reglagesDuHeros, couches, HAUTEUR);
            Assert.That(rangee.yMin - unies[0].yMax, Is.EqualTo(reglagesDuButin.ecartSousLaRangee).Within(0.01f), "les cases ne sont pas à l'écart sous la rangée du combo");
            Assert.That(unies[0].xMin, Is.EqualTo(reglagesDuHeros.margeDeLaJauge).Within(0.01f), "les cases ne commencent pas à la marge de la jauge");
            var enTout = EmplacementsDuHeros.Rectangle(reglagesDuButin, reglagesDuHeros, couches, cases.Cases.Count, HAUTEUR);
            var reunion = Rect.MinMaxRect(unies.Min(r => r.xMin), unies.Min(r => r.yMin), unies.Max(r => r.xMax), unies.Max(r => r.yMax));
            Assert.That(RectsPres(enTout, reunion), Is.True, "le rectangle des cases " + enTout + " ne borde pas les cases " + reunion);
        }

        static bool RectsPres(Rect a, Rect b) =>
            Mathf.Abs(a.xMin - b.xMin) < 0.01f && Mathf.Abs(a.yMin - b.yMin) < 0.01f && Mathf.Abs(a.xMax - b.xMax) < 0.01f && Mathf.Abs(a.yMax - b.yMax) < 0.01f;

        // Les cases sont toujours là : vides de la couleur d'une case vide au départ, même avant le nettoyage de la salle ;
        // après l'équipement, la case de l'emplacement a la couleur de la rareté de l'objet et les autres restent vides ; un
        // objet commun d'un autre emplacement colore sa case de la couleur du commun ; après la mort et la relance, toutes
        // sont vides.
        [Test]
        public void LesCasesPortentLaCouleurDeLaRareteEtSeVidentALaMort()
        {
            PoserLaSalle();
            cases.Actualiser();
            var vide = reglagesDuButin.couleurDUneCaseVide;
            Assert.That(cases.Cases, Has.Count.EqualTo(Butin.Emplacements.Count));
            Assert.That(cases.Cases.Select(c => c.color), Is.All.EqualTo(vide), "une case du départ n'est pas vide");
            Assert.That(cases.Cases.Select(c => c.enabled), Is.All.True, "une case vide ne se voit pas");

            Nettoyer();
            var objet = seuil.AuSol;
            int rang = Butin.IndiceDeLEmplacement(objet.Emplacement);
            Assert.That(cases.Cases.Select(c => c.color), Is.All.EqualTo(vide), "une case est pleine avant l'équipement");
            PlacerAuSeuil(reglagesDuButin.rayonDuButin - PRES_DU_BORD);
            PresserEtTenir(manette.buttonEast);
            Assert.That(equipement.Porte(objet.Emplacement), Is.SameAs(objet));
            Assert.That(cases.Cases[rang].color, Is.EqualTo(reglagesDuButin.couleursDesRaretes[(int)objet.Rarete]), "la case n'a pas la couleur de la rareté de l'objet");
            Assert.That(cases.Cases[rang].color, Is.Not.EqualTo(vide), "la case équipée reste vide");
            for (int i = 0; i < cases.Cases.Count; i++)
                if (i != rang) Assert.That(cases.Cases[i].color, Is.EqualTo(vide), "la case " + i + " n'est pas vide");

            var commun = Butin.Objets.First(o => o.Rarete == Rarete.Commun && o.Emplacement != objet.Emplacement);
            equipement.Echanger(commun.Emplacement, commun);
            cases.Actualiser();
            int rangDuCommun = Butin.IndiceDeLEmplacement(commun.Emplacement);
            Assert.That(cases.Cases[rangDuCommun].color, Is.EqualTo(reglagesDuButin.couleursDesRaretes[(int)Rarete.Commun]));
            Assert.That(cases.Cases.Count(c => c.color != vide), Is.EqualTo(2));

            controle.Recevoir(controle.PointsDeVie);
            relance.Relancer();
            cases.Actualiser();
            Assert.That(cases.Cases.Select(c => c.color), Is.All.EqualTo(vide), "une case reste pleine après la mort et la relance");
        }
    }
}
