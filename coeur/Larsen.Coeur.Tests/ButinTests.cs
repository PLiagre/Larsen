using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Le butin : le fichier d'objets se lit, équiper remplace l'objet d'un emplacement et rend l'ancien,
    /// le plafond des couches vaut les couches sans objet plus celles des objets portés, borné au nombre de
    /// couches du morceau, et chaque effet porté est borné par son plafond. Les chiffres viennent du fichier
    /// d'essai, jamais du code.
    /// </summary>
    public class ButinTests
    {
        // Le morceau a quatre couches : ses quatre pistes (percussions, basse, reste, voix).
        private const int CouchesDuMorceau = 4;

        private static string CheminDuButinDEssai => Path.Combine(DossierDuCoeur.Racine(), "objets", "essai.txt");

        private static Butin ButinDEssai() => Butin.LireFichier(CheminDuButinDEssai);

        private static Objet Trouve(Butin butin, string nom) => butin.Trouver(nom) ?? throw new AssertionException($"le fichier d'essai n'a pas l'objet {nom}");

        private static Equipement Portant(Butin butin, params string[] noms)
        {
            var equipement = new Equipement(butin);
            foreach (string nom in noms)
            {
                equipement.Equiper(Trouve(butin, nom));
            }
            return equipement;
        }

        // ------------------------------- la lecture

        [Test]
        public void LeFichierDEssaiSeLit()
        {
            Butin butin = ButinDEssai();

            Assert.That(butin.Emplacements, Is.EqualTo(new[] { "arme", "armure", "talisman" }));
            Assert.That(butin.CouchesSansObjet, Is.EqualTo(2));
            Assert.That(butin.MesuresDApercu, Is.EqualTo(2));
            Assert.That(butin.Poids(Rarete.Commun), Is.EqualTo(60));
            Assert.That(butin.Poids(Rarete.Rare), Is.EqualTo(30));
            Assert.That(butin.Poids(Rarete.Legendaire), Is.EqualTo(10));
            Assert.That(butin.Plafond(TypeDEffet.Degats), Is.EqualTo(5));
            Assert.That(butin.Plafond(TypeDEffet.Dash), Is.EqualTo(1.5));
            Assert.That(butin.Plafond(TypeDEffet.Ultime), Is.EqualTo(3));
            Assert.That(butin.Objets, Has.Count.EqualTo(15));
            Assert.That(butin.Objets.Select(o => o.Nom).Distinct().Count(), Is.EqualTo(15), "deux objets portent le même nom");
            Assert.That(
                butin.Depart.Select(o => o.Nom),
                Is.EqualTo(new[] { "hache-rouillee", "marteau-ampli", "fendoir-hurlant", "cotte-de-fil", "cuirasse-a-rivets", "armure-des-choeurs", "jeton-de-cuivre", "corne-de-signal", "crane-a-lampes" }),
                "le départ : neuf objets, dans l'ordre du fichier");
            foreach (string emplacement in butin.Emplacements)
            {
                foreach (Rarete rarete in new[] { Rarete.Commun, Rarete.Rare, Rarete.Legendaire })
                {
                    Assert.That(butin.Objets.Any(o => o.Emplacement == emplacement && o.Rarete == rarete), $"aucun objet {rarete} pour l'emplacement {emplacement}");
                    Assert.That(butin.Depart.Count(o => o.Emplacement == emplacement && o.Rarete == rarete), Is.EqualTo(1), $"le départ n'a pas un seul objet {rarete} pour l'emplacement {emplacement}");
                }
            }
        }

        [Test]
        public void UnObjetDitSonEmplacementSaRareteSesCouchesEtSonEffet()
        {
            Butin butin = ButinDEssai();

            Objet marteau = Trouve(butin, "marteau-ampli");
            Assert.That(marteau.Emplacement, Is.EqualTo("arme"));
            Assert.That(marteau.Rarete, Is.EqualTo(Rarete.Rare));
            Assert.That(marteau.Couches, Is.EqualTo(1));
            Assert.That(marteau.Effet, Is.EqualTo(TypeDEffet.Degats));
            Assert.That(marteau.ValeurDEffet, Is.EqualTo(3));
            Assert.That(marteau.Ligne, Is.GreaterThan(0));

            Objet cotte = Trouve(butin, "cotte-de-fil");
            Assert.That(cotte.Effet, Is.Null, "un objet sans effet n'en porte pas");
            Assert.That(cotte.ValeurDEffet, Is.EqualTo(0));

            Assert.That(Trouve(butin, "plastron-de-tole").ValeurDEffet, Is.EqualTo(0.5), "un nombre décimal s'écrit avec un point");
        }

        // Les couches d'essai suivent la rareté (0, 1, 2), mais c'est une donnée de l'objet : un rare peut en rendre deux.
        [Test]
        public void LesCouchesSontUneDonneeDeLObjetPasDeSaRarete()
        {
            Butin butin = ButinDEssai();
            foreach (Objet objet in butin.Objets)
            {
                Assert.That(objet.Couches, Is.EqualTo((int)objet.Rarete), $"{objet.Nom} : le fichier d'essai rend 0, 1 ou 2 couches selon la rareté");
            }

            Butin autre = Butin.Lire(TexteMinimal + "objet bizarre : arme rare couches 2\n");
            Assert.That(autre.Trouver("bizarre")!.Couches, Is.EqualTo(2));
            Assert.That(Portant(autre, "bizarre").PlafondDesCouches(CouchesDuMorceau), Is.EqualTo(4));
        }

        [Test]
        public void LeFormatAccepteLaMarqueDOrdreLesFinsDeLigneWindowsEtLesCommentaires()
        {
            string texte = "﻿# en tête\r\n" + TexteMinimal.Replace("\n", "   # un commentaire\r\n") + "\r\n\r\nobjet a : arme commun couches 0 dash 0.25\r\n";

            Butin butin = Butin.Lire(texte);

            Assert.That(butin.Emplacements, Is.EqualTo(new[] { "arme", "armure", "talisman" }));
            Assert.That(butin.Trouver("a")!.ValeurDEffet, Is.EqualTo(0.25));
        }

        [Test]
        public void LesNombresSeLisentAvecUnPointQuelleQueSoitLaLangue()
        {
            CultureInfo avant = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("fr-FR");
                Assert.That(ButinDEssai().Plafond(TypeDEffet.Dash), Is.EqualTo(1.5));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = avant;
            }
        }

        [Test]
        public void LesReglagesSeDonnentDansLOrdreQuOnVeut()
        {
            string[] lignes = (TexteMinimal + "objet a : arme commun couches 0\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Butin butin = Butin.Lire(string.Join("\n", lignes.Reverse()));

            Assert.That(butin.Objets, Has.Count.EqualTo(1));
            Assert.That(butin.CouchesSansObjet, Is.EqualTo(2));
        }

        [Test]
        public void SansLigneDepartToutLeButinEstConnuDesLaPremiereRun()
        {
            Butin butin = Butin.Lire(TexteMinimal + "objet b : armure rare couches 1\nobjet a : arme commun couches 0\n");

            Assert.That(butin.Depart, Is.Not.Empty);
            Assert.That(butin.Depart, Is.EqualTo(butin.Objets));
        }

        // Le plus petit texte valide sans objet : les tests y ajoutent les leurs.
        internal const string TexteMinimal =
            "emplacements arme armure talisman\n" +
            "couches-sans-objet 2\n" +
            "apercu 2\n" +
            "poids commun 60\n" +
            "poids rare 30\n" +
            "poids legendaire 10\n" +
            "plafond degats 5\n" +
            "plafond dash 1.5\n" +
            "plafond ultime 3\n";

        // ------------------------------- l'équipement

        [Test]
        public void UnEquipementNeufNePorteRien()
        {
            Butin butin = ButinDEssai();
            var equipement = new Equipement(butin);

            foreach (string emplacement in butin.Emplacements)
            {
                Assert.That(equipement.Porte(emplacement), Is.Null, emplacement);
            }
            Assert.That(equipement.Portes, Is.Empty);
        }

        [Test]
        public void EquiperRemplaceLObjetDeLEmplacementEtRendLAncien()
        {
            Butin butin = ButinDEssai();
            var equipement = new Equipement(butin);
            Objet hache = Trouve(butin, "hache-rouillee");
            Objet marteau = Trouve(butin, "marteau-ampli");
            Objet os = Trouve(butin, "os-grave");

            Assert.That(equipement.Equiper(hache), Is.Null, "l'emplacement était vide : rien n'est rendu");
            Assert.That(equipement.Equiper(os), Is.Null, "un autre emplacement ne rend pas la hache");
            Assert.That(equipement.Equiper(marteau), Is.SameAs(hache), "le marteau rend la hache");

            Assert.That(equipement.Porte("arme"), Is.SameAs(marteau));
            Assert.That(equipement.Porte("talisman"), Is.SameAs(os));
            Assert.That(equipement.Porte("armure"), Is.Null);
            Assert.That(equipement.Contient(marteau), Is.True);
            Assert.That(equipement.Contient(hache), Is.False, "l'ancien objet n'est plus porté");
            Assert.That(equipement.Portes, Is.EquivalentTo(new[] { marteau, os }));
        }

        [Test]
        public void EquiperLeMemeObjetLeRend()
        {
            Butin butin = ButinDEssai();
            var equipement = new Equipement(butin);
            Objet hache = Trouve(butin, "hache-rouillee");
            equipement.Equiper(hache);

            Assert.That(equipement.Equiper(hache), Is.SameAs(hache));
            Assert.That(equipement.Porte("arme"), Is.SameAs(hache));
        }

        [Test]
        public void UnObjetDUnAutreButinEstRefuse()
        {
            Butin butin = ButinDEssai();
            Butin autre = ButinDEssai();
            var equipement = new Equipement(butin);

            Assert.Throws<ArgumentException>(() => equipement.Equiper(Trouve(autre, "hache-rouillee")));
            Assert.Throws<ArgumentNullException>(() => equipement.Equiper(null!));
            Assert.Throws<ArgumentException>(() => equipement.Porte("bouclier"));
            Assert.That(equipement.Portes, Is.Empty, "un refus n'équipe rien");
        }

        [Test]
        public void RetirerVideLEmplacementEtRendCeQuIlPortait()
        {
            Butin butin = ButinDEssai();
            Equipement equipement = Portant(butin, "marteau-ampli", "os-grave");

            Assert.That(equipement.Retirer("arme"), Is.SameAs(Trouve(butin, "marteau-ampli")));
            Assert.That(equipement.Porte("arme"), Is.Null);
            Assert.That(equipement.Portes.Select(o => o.Nom), Is.EqualTo(new[] { "os-grave" }), "les autres emplacements gardent leur objet");
            Assert.That(equipement.PlafondDesCouches(CouchesDuMorceau), Is.EqualTo(butin.CouchesSansObjet + 1), "le plafond ne compte plus le marteau");
            Assert.That(equipement.Effet(TypeDEffet.Degats), Is.EqualTo(0), "l'effet du marteau ne compte plus");
            Assert.That(equipement.Retirer("arme"), Is.Null, "un emplacement vide ne rend rien");
            Assert.Throws<ArgumentException>(() => equipement.Retirer("bouclier"));
        }

        // ------------------------------- le plafond des couches

        [Test]
        public void SansObjetLePlafondVautLesCouchesSansObjet()
        {
            Assert.That(new Equipement(ButinDEssai()).PlafondDesCouches(CouchesDuMorceau), Is.EqualTo(2));
        }

        [Test]
        public void UnRareOuvreUneCoucheDePlus()
        {
            Assert.That(Portant(ButinDEssai(), "marteau-ampli").PlafondDesCouches(CouchesDuMorceau), Is.EqualTo(3));
        }

        [Test]
        public void UnRareEtUnLegendaireDonnentQuatreEtPasCinq()
        {
            Equipement equipement = Portant(ButinDEssai(), "marteau-ampli", "armure-des-choeurs");

            Assert.That(equipement.Portes.Sum(o => o.Couches) + 2, Is.EqualTo(5), "sans borne, la somme ferait 5");
            Assert.That(equipement.PlafondDesCouches(CouchesDuMorceau), Is.EqualTo(4));
        }

        // Toutes les combinaisons d'un objet ou rien par emplacement : la référence se dérive des couches lues.
        [Test]
        public void PourChaqueEquipementDuFichierDEssaiLePlafondNeDepassePasLesCouchesDuMorceau()
        {
            Butin butin = ButinDEssai();
            var choix = butin.Emplacements
                .Select(e => new Objet?[] { null }.Concat(butin.Objets.Where(o => o.Emplacement == e)).ToArray())
                .ToArray();

            var vus = new HashSet<int>();
            int equipements = 0;
            int bornes = 0;
            foreach (Objet? a in choix[0])
            {
                foreach (Objet? b in choix[1])
                {
                    foreach (Objet? c in choix[2])
                    {
                        var equipement = new Equipement(butin);
                        var portes = new[] { a, b, c }.Where(o => o != null).Select(o => o!).ToArray();
                        foreach (Objet objet in portes)
                        {
                            equipement.Equiper(objet);
                        }
                        int somme = butin.CouchesSansObjet + portes.Sum(o => o.Couches);
                        int plafond = equipement.PlafondDesCouches(CouchesDuMorceau);

                        Assert.That(plafond, Is.EqualTo(Math.Min(CouchesDuMorceau, somme)), string.Join(", ", portes.Select(o => o.Nom)));
                        Assert.That(plafond, Is.InRange(1, CouchesDuMorceau));
                        vus.Add(plafond);
                        equipements++;
                        if (somme > CouchesDuMorceau)
                        {
                            bornes++;
                        }
                    }
                }
            }

            Assert.That(equipements, Is.EqualTo(choix.Aggregate(1, (n, c) => n * c.Length)));
            Assert.That(equipements, Is.GreaterThan(1), "un seul équipement ne prouve rien");
            Assert.That(vus, Is.EquivalentTo(new[] { 2, 3, 4 }));
            Assert.That(bornes, Is.GreaterThan(0), "aucun équipement ne dépasse les couches du morceau : la borne n'est pas éprouvée");
        }

        [Test]
        public void LePlafondSeBorneAuxCouchesDuMorceauDonnees()
        {
            Equipement equipement = Portant(ButinDEssai(), "fendoir-hurlant");

            Assert.That(equipement.PlafondDesCouches(3), Is.EqualTo(3));
            Assert.That(equipement.PlafondDesCouches(6), Is.EqualTo(4));
            Assert.Throws<ArgumentOutOfRangeException>(() => equipement.PlafondDesCouches(0));
        }

        // ------------------------------- les effets

        [Test]
        public void UnEquipementVideDonneZeroAChaqueEffet()
        {
            var equipement = new Equipement(ButinDEssai());

            foreach (TypeDEffet effet in new[] { TypeDEffet.Degats, TypeDEffet.Dash, TypeDEffet.Ultime })
            {
                Assert.That(equipement.Effet(effet), Is.EqualTo(0), effet.ToString());
            }
        }

        [Test]
        public void TroisObjetsDontLesDegatsFontNeufNEnDonnentQueCinq()
        {
            Butin butin = ButinDEssai();
            Equipement equipement = Portant(butin, "marteau-ampli", "cuirasse-a-rivets", "crane-a-lampes");

            Assert.That(equipement.Portes, Has.Count.EqualTo(3));
            Assert.That(equipement.Portes.Where(o => o.Effet == TypeDEffet.Degats).Sum(o => o.ValeurDEffet), Is.EqualTo(9));
            Assert.That(equipement.Effet(TypeDEffet.Degats), Is.EqualTo(butin.Plafond(TypeDEffet.Degats)));
            Assert.That(equipement.Effet(TypeDEffet.Degats), Is.EqualTo(5));
            Assert.That(equipement.Effet(TypeDEffet.Dash), Is.EqualTo(0), "aucun objet porté n'a d'effet sur le dash");
        }

        [Test]
        public void LeDashEtLUltimeSontBornesParLeurPlafond()
        {
            Butin butin = ButinDEssai();

            Equipement dash = Portant(butin, "lame-de-cable", "plastron-de-tole", "corne-de-signal");
            Assert.That(dash.Portes.Sum(o => o.ValeurDEffet), Is.EqualTo(2));
            Assert.That(dash.Effet(TypeDEffet.Dash), Is.EqualTo(1.5));

            Equipement ultime = Portant(butin, "tambour-de-poing", "armure-des-choeurs", "os-grave");
            Assert.That(ultime.Portes.Sum(o => o.ValeurDEffet), Is.EqualTo(4));
            Assert.That(ultime.Effet(TypeDEffet.Ultime), Is.EqualTo(3));
        }

        [Test]
        public void SousLePlafondLEffetEstLaSommeDesObjetsPortes()
        {
            Equipement equipement = Portant(ButinDEssai(), "hache-rouillee", "dent-de-loup", "plastron-de-tole");

            Assert.That(equipement.Effet(TypeDEffet.Degats), Is.EqualTo(2));
            Assert.That(equipement.Effet(TypeDEffet.Dash), Is.EqualTo(0.5));
            Assert.That(equipement.Effet(TypeDEffet.Ultime), Is.EqualTo(0));
        }

        // ------------------------------- les règles écrites

        // Le tableau « Les réglages du butin » de docs/REGLES.md, clé → nombre en tête de la valeur (« 1,5 m » donne
        // 1,5) : les lignes dont la deuxième colonne est une clé entre accents graves.
        private static Dictionary<string, double> TableauDesReglages(string regles)
        {
            List<string> lignes = regles.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            int section = lignes.FindIndex(l => l.TrimEnd() == "## Le butin");
            Assert.That(section, Is.GreaterThanOrEqualTo(0), "docs/REGLES.md n'a pas de section « Le butin »");
            int debut = lignes.FindIndex(section, l => l.TrimEnd() == "### Les réglages du butin");
            Assert.That(debut, Is.GreaterThan(section), "la section « Le butin » n'a pas de « Les réglages du butin »");
            int fin = lignes.FindIndex(debut + 1, l => l.StartsWith("#"));
            var tableau = new Dictionary<string, double>();
            foreach (string ligne in lignes.Skip(debut).Take((fin < 0 ? lignes.Count : fin) - debut))
            {
                string[] colonnes = ligne.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                if (!ligne.TrimStart().StartsWith("|") || colonnes.Length < 3 || !Regex.IsMatch(colonnes[1], "^`[^`]+`$"))
                {
                    continue;
                }
                Match nombre = Regex.Match(colonnes[2], @"^[0-9]+([,.][0-9]+)?");
                Assert.That(nombre.Success, $"la valeur « {colonnes[2]} » de {colonnes[1]} ne commence pas par un nombre");
                string cle = colonnes[1].Trim('`');
                Assert.That(tableau.ContainsKey(cle), Is.False, $"{cle} est écrit deux fois dans le tableau");
                tableau.Add(cle, double.Parse(nombre.Value.Replace(',', '.'), CultureInfo.InvariantCulture));
            }
            return tableau;
        }

        [Test]
        public void LeTableauDesReglagesDuButinEstLeFichierDEssai()
        {
            Butin butin = ButinDEssai();
            var attendu = new Dictionary<string, double>
            {
                [Butin.CleCouchesSansObjet] = butin.CouchesSansObjet,
                [Butin.CleApercu] = butin.MesuresDApercu,
            };
            foreach (Rarete rarete in new[] { Rarete.Commun, Rarete.Rare, Rarete.Legendaire })
            {
                attendu[Butin.ClePoids + " " + Butin.Nom(rarete)] = butin.Poids(rarete);
            }
            foreach (TypeDEffet effet in new[] { TypeDEffet.Degats, TypeDEffet.Dash, TypeDEffet.Ultime })
            {
                attendu[Butin.ClePlafond + " " + Butin.Nom(effet)] = butin.Plafond(effet);
            }
            string chemin = Path.Combine(DossierDuCoeur.Racine(), "..", "docs", "REGLES.md");
            Assert.That(File.Exists(chemin), $"docs/REGLES.md est introuvable à {chemin}");

            Dictionary<string, double> tableau = TableauDesReglages(File.ReadAllText(chemin));

            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau : le contrôle ne prouve rien");
            Assert.That(tableau, Is.EquivalentTo(attendu), "le tableau de docs/REGLES.md dit autre chose que coeur/objets/essai.txt");
        }

        [Test]
        public void UnTableauQuiDitAutreChoseQueLeFichierEstVu()
        {
            const string regles =
                "## Le butin\n\n### Les réglages du butin\n\n| réglage | clé | valeur |\n|---|---|---|\n" +
                "| durée de l'aperçu | `apercu` | 3 mesures |\n| plafond du dash | `plafond dash` | 1,5 m |\n\n### Ses preuves\n\n| a | `b` | 9 |\n";

            Dictionary<string, double> tableau = TableauDesReglages(regles);

            Assert.That(tableau, Is.EquivalentTo(new Dictionary<string, double> { ["apercu"] = 3, ["plafond dash"] = 1.5 }), "le tableau s'arrête à la sous-section suivante");
            Assert.That(tableau["apercu"], Is.Not.EqualTo(ButinDEssai().MesuresDApercu));
        }

        // Rouge d'abord : le fichier d'essai lu sans une seule de ses lignes ou mots `genre` donne les mêmes objets, un à un,
        // le même départ, et sur deux cents graines les mêmes tirages, en équipant chaque objet tiré. Un échantillon où
        // rien n'est tiré ne prouve rien.
        [Test]
        public void UnFichierSansGenreDonneLesMemesObjetsEtLesMemesTirages()
        {
            Butin avec = ButinDEssai();
            Butin sans = Butin.Lire(RunsDEssai.TexteSansGenre(CheminDuButinDEssai));

            Assert.That(avec.Genres, Is.Not.Empty, "le fichier d'essai n'a aucun genre : le test ne prouve rien");
            Assert.That(sans.Genres, Is.Empty);
            Assert.That(sans.EmplacementDesGenres, Is.Null);
            Assert.That(sans.Objets.Select(o => o.Genre), Is.All.Null);
            Assert.That(sans.Objets, Has.Count.EqualTo(avec.Objets.Count));
            for (int i = 0; i < avec.Objets.Count; i++)
            {
                Objet a = avec.Objets[i], s = sans.Objets[i];
                Assert.That(s.Nom, Is.EqualTo(a.Nom));
                Assert.That(s.Emplacement, Is.EqualTo(a.Emplacement), a.Nom);
                Assert.That(s.Rarete, Is.EqualTo(a.Rarete), a.Nom);
                Assert.That(s.Couches, Is.EqualTo(a.Couches), a.Nom);
                Assert.That(s.Effet, Is.EqualTo(a.Effet), a.Nom);
                Assert.That(s.ValeurDEffet, Is.EqualTo(a.ValeurDEffet), a.Nom);
                Assert.That(s.Ligne, Is.EqualTo(a.Ligne), a.Nom);
            }
            Assert.That(sans.Depart.Select(o => o.Nom), Is.EqualTo(avec.Depart.Select(o => o.Nom)));

            int tires = 0;
            for (ulong graine = 1; graine <= 200; graine++)
            {
                var tirageAvec = new Tirage(avec, graine);
                var tirageSans = new Tirage(sans, graine);
                var equipementAvec = new Equipement(avec);
                var equipementSans = new Equipement(sans);
                for (int i = 0; i < 10; i++)
                {
                    Objet? a = tirageAvec.Tirer(equipementAvec);
                    Objet? s = tirageSans.Tirer(equipementSans);
                    Assert.That(s?.Nom, Is.EqualTo(a?.Nom), $"graine {graine}, tirage {i}");
                    Objet? dansLArme = tirageAvec.TirerDansLEmplacement(equipementAvec, "arme");
                    Assert.That(tirageSans.TirerDansLEmplacement(equipementSans, "arme")?.Nom, Is.EqualTo(dansLArme?.Nom), $"graine {graine}, tirage d'arme {i}");
                    foreach (Objet? tire in new[] { a, dansLArme })
                    {
                        if (tire != null)
                        {
                            tires++;
                            equipementAvec.Equiper(tire);
                            equipementSans.Equiper(Trouve(sans, tire.Nom));
                        }
                    }
                }
            }
            Assert.That(tires, Is.GreaterThan(0), "aucun objet tiré : le test ne prouve rien");
        }
    }
}
