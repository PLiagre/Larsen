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
    // La première salle de la run, celle que le fichier de run du jeu déclare : la salle des pillards. Lue dans son fichier,
    // puis jouée aux mesures de l'arène (`SalleLivreeEnEssai`), sur l'horloge audio posée par le test, seize images par
    // temps ; tous les chiffres viennent des données livrées.
    //   - Elle compte trois vagues et dix pillards (3, 3, 4), lus dans son fichier ; chaque vague après la première part dès
    //     qu'il reste un pillard.
    //   - Sa première vague est dehors au plus tard 2 s après l'ouverture : son délai, la marque et la sortie du pillard,
    //     calculés du tempo livré, puis relevés en la jouant.
    //   - Jouée en entier, le héros immobile dans le cercle et soigné à chaque image, un pillard sorti de la neige abattu
    //     tous les deux temps : chaque vague après la première part par les ennemis restants, quand il n'en reste qu'un ;
    //     pendant sa marque et sa sortie, aucun pillard ne marche, ne frappe ni n'est touché ; sa marque n'a jamais la
    //     matière ni la couleur du danger.
    //   - Le répit : un héros immobile, dans le cercle comme à sa place de départ, n'est pas touché avant
    //     `tempsAvantLePremierCoupDeLaPremiereSalle` temps après l'ouverture ; la même salle, sa première vague par le sud et
    //     partie un temps plus tôt, frappe sous ce plancher : la preuve sait échouer.
    public class PremiereSalleTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-900, 0, 900);
        const string TYPE = "contact";
        // Le temps du morceau au milieu duquel le héros entre dans le cercle : la salle s'ouvre au temps suivant.
        const double TEMPS_DE_L_ENTREE = 8.5;
        // Les temps joués après l'ouverture, au plus.
        const int TEMPS_MAX = 300;
        // La règle : 3 vagues, de 3, 3 et 4 pillards ; la première dehors au plus tard 2 s après l'ouverture ; les suivantes
        // partent dès qu'il reste un pillard.
        static readonly int[] PILLARDS_PAR_VAGUE = { 3, 3, 4 };
        const double DEHORS_AU_PLUS_TARD_S = 2;
        const int RESTANTS = 1;
        // Un pillard sorti de la neige tombe tous les tant de temps, dans la salle jouée en entier.
        const int TEMPS_ENTRE_DEUX_CHUTES = 2;

        internal static string TexteLivre()
        {
            string nom = SallesDeLaRunTests.NomDeLaPremiereSalle();
            string chemin = Path.Combine(Application.dataPath, "Larsen", "Salles", "Run", nom);
            Assert.That(File.Exists(chemin), Is.True, "la première salle n'est pas à " + chemin);
            return File.ReadAllText(chemin, System.Text.Encoding.UTF8);
        }

        static Salle Lue(string texte) => Salle.Lire(texte, DouzeSalles.TypesDuCatalogue(), DouzeSalles.ENTREES);

        static ReglagesDeLEnnemi Pillard() => TroisEnnemisTests.CatalogueLivre().Trouver(TYPE);

        static Vector2 AuSol(Vector3 p) => new Vector2(p.x, p.z);

        // ------------------------------- le fichier

        // Rouge d'abord : trois vagues, dix pillards, de 3, 3 et 4 ; chaque vague après la première part dès qu'il reste un
        // pillard, et la première n'entre que par le nord.
        [Test]
        public void LaSalleLivreeCompteTroisVaguesEtDixPillards()
        {
            var salle = Lue(TexteLivre());
            Assert.That(salle.Vagues.Select(v => v.Ennemis.Count), Is.EqualTo(PILLARDS_PAR_VAGUE), "les vagues de la première salle n'ont pas 3, 3 et 4 pillards");
            Assert.That(salle.NombreDEnnemis, Is.EqualTo(PILLARDS_PAR_VAGUE.Sum()));
            Assert.That(salle.Vagues.SelectMany(v => v.Ennemis).Select(e => e.Type), Has.All.EqualTo(TYPE), "la première salle a un autre ennemi que le pillard");
            for (int i = 1; i < salle.Vagues.Count; i++)
            {
                Assert.That(salle.Vagues[i].EnnemisRestants, Is.EqualTo(RESTANTS), "la vague " + (i + 1) + " ne part pas dès qu'il reste un pillard");
                Assert.That(salle.Vagues[i].TempsApres, Is.GreaterThanOrEqualTo(0), "la vague " + (i + 1) + " n'a pas de délai : la salle s'arrêterait sur un joueur qui fuit");
            }
            Assert.That(salle.Vagues[0].Ennemis.Select(e => e.Entree), Has.All.StartsWith("nord-"), "la première vague n'entre pas que par le nord");
        }

        // Rouge d'abord : son délai, la marque et la sortie du pillard, au tempo livré, font au plus 2 s.
        [Test]
        public void LaPremiereVagueEstDehorsAuPlusTardDeuxSecondesApresLOuvertureCalculeDuTempoLivre()
        {
            var salle = Lue(TexteLivre());
            var pillard = Pillard();
            Assert.That(pillard.tempsDeLaMarque, Is.GreaterThan(0), "le pillard livré ne sort pas de la neige : le calcul ne prouve rien");
            double tempo = HorlogeDuMorceauTests.ReglagesLivres().tempo;
            double dehors = (salle.Vagues[0].TempsApres + pillard.tempsDeLaMarque + pillard.tempsDeLaSortie) * 60.0 / tempo;
            TestContext.WriteLine("première vague dehors " + dehors.ToString("0.###") + " s après l'ouverture, à " + tempo + " battements par minute");
            Assert.That(dehors, Is.LessThanOrEqualTo(DEHORS_AU_PLUS_TARD_S + 1e-9), "la première vague est dehors " + dehors.ToString("0.###") + " s après l'ouverture");
        }

        // ------------------------------- la salle jouée en entier

        // Ce que la salle jouée en entier a montré.
        sealed class Releve
        {
            public double PremiereVagueDehors = -1;
            // La durée d'une image, en secondes : la première vague se voit dehors au plus une image après son temps.
            public double UneImageS;
            public readonly List<DepartDeVague> Departs = new List<DepartDeVague>();
            public readonly List<int> VivantsAvantLeDepart = new List<int>();
            public int ImagesDansLaNeige;
            public int MarquesVues;
            public bool Nettoyee;
            public readonly List<string> Fautes = new List<string>();
        }

        static Releve JouerEnEntier()
        {
            var releve = new Releve();
            var danger = CouleurDuDangerTests.CouleurDuDanger();
            using (var essai = new SalleLivreeEnEssai(TexteLivre(), PremierCoupTests.ReglagesLivres(), AILLEURS))
            {
                var salle = essai.Salle;
                releve.UneImageS = essai.DureeDUnTemps / SalleLivreeEnEssai.IMAGES_PAR_TEMPS;
                var matiereDuDanger = salle.catalogue.matiereDuDanger;
                // Pour chaque pillard : sa place au sol et ses coups à son entrée.
                var entres = new Dictionary<ControleDeLEnnemi, Vector2>();
                int vivantsAvant = 0;
                salle.UneVagueEstPartie += depart =>
                {
                    releve.Departs.Add(depart);
                    releve.VivantsAvantLeDepart.Add(vivantsAvant);
                    foreach (var ennemi in salle.Ennemis)
                        if (!entres.ContainsKey(ennemi)) entres[ennemi] = AuSol(ennemi.transform.position);
                };

                essai.PlacerLeHerosDansLeCercle();
                long ouverture = -1;
                double derniereChute = double.NegativeInfinity;
                for (int i = 0; ; i++)
                {
                    double t = TEMPS_DE_L_ENTREE + (double)i / SalleLivreeEnEssai.IMAGES_PAR_TEMPS;
                    if (ouverture >= 0 && t > ouverture + TEMPS_MAX) break;
                    vivantsAvant = salle.EnnemisVivants;
                    essai.Image(t);
                    essai.Heros.Soigner();
                    if (ouverture < 0)
                    {
                        ouverture = salle.TempsDOuverture;
                        Assert.That(ouverture, Is.GreaterThanOrEqualTo(0), "le héros dans le cercle ne lance pas la salle");
                    }
                    if (salle.Etat == EtatDeLaSalle.Nettoyee)
                    {
                        releve.Nettoyee = true;
                        break;
                    }
                    string quand = "au temps " + t.ToString("0.###");
                    if (releve.PremiereVagueDehors < 0 && salle.VaguesParties > 0 && salle.Ennemis.All(e => !e.SortDuSol))
                        releve.PremiereVagueDehors = (t - ouverture) * essai.DureeDUnTemps;

                    foreach (var ennemi in salle.Ennemis.ToList())
                    {
                        if (!ennemi.SortDuSol) continue;
                        releve.ImagesDansLaNeige++;
                        if (Vector2.Distance(AuSol(ennemi.transform.position), entres[ennemi]) > 1e-4f)
                            releve.Fautes.Add(quand + " : un pillard marche pendant sa sortie de la neige");
                        if (ennemi.CoupsResolus > 0 || ennemi.Automate.AttaquesLancees > 0)
                            releve.Fautes.Add(quand + " : un pillard frappe ou annonce pendant sa sortie de la neige");
                        float vie = ennemi.Automate.PointsDeVie;
                        ennemi.Encaisser(essai.Heros.reglages, vie);
                        if (ennemi.Automate.PointsDeVie != vie || ennemi.Automate.Etat == EtatDeLEnnemi.Tombe)
                            releve.Fautes.Add(quand + " : un pillard est touché pendant sa sortie de la neige");
                        if (ennemi.Marque != null)
                        {
                            releve.MarquesVues++;
                            var matiere = ennemi.Marque.sharedMaterial;
                            if (matiere == null || matiere == matiereDuDanger)
                                releve.Fautes.Add(quand + " : la marque a la matière du danger, ou aucune");
                            else if (matiere.HasProperty("_BaseColor") && CouleurDuDangerTests.DansLaFamilleDuDanger(matiere.GetColor("_BaseColor"), danger))
                                releve.Fautes.Add(quand + " : la marque a la couleur du danger");
                        }
                    }

                    if (t - derniereChute >= TEMPS_ENTRE_DEUX_CHUTES)
                    {
                        var touchable = salle.Ennemis.FirstOrDefault(e => e != null && e.Touchable);
                        if (touchable != null)
                        {
                            touchable.Encaisser(essai.Heros.reglages, touchable.Automate.PointsDeVie);
                            derniereChute = t;
                        }
                    }
                }
            }
            return releve;
        }

        // Rouge d'abord : jouée en entier, chaque vague après la première part par les ennemis restants, quand il n'en reste
        // qu'un ; la première est dehors au plus tard 2 s après l'ouverture ; aucun pillard ne marche, ne frappe ni n'est
        // touché dans la neige ; la marque n'a jamais la couleur du danger.
        [Test]
        public void JoueeEnEntierLesVaguesSEnchainentEtLesPillardsSortentDeLaNeigeSansRienFaire()
        {
            var releve = JouerEnEntier();
            TestContext.WriteLine("première vague dehors à " + releve.PremiereVagueDehors.ToString("0.###") + " s ; départs " +
                string.Join(", ", releve.Departs.Select((d, i) => d.Cause + " au temps " + d.Temps + " (" + releve.VivantsAvantLeDepart[i] + " en vie avant)")) +
                " ; " + releve.ImagesDansLaNeige + " images dans la neige, " + releve.MarquesVues + " marques vues");
            Assert.That(releve.Nettoyee, Is.True, "la salle ne va pas au bout");
            Assert.That(releve.Departs, Has.Count.EqualTo(PILLARDS_PAR_VAGUE.Length), "toutes les vagues ne sont pas parties");
            for (int i = 1; i < releve.Departs.Count; i++)
            {
                Assert.That(releve.Departs[i].Cause, Is.EqualTo(CauseDuDepart.EnnemisRestants), "la vague " + (i + 1) + " ne part pas par les ennemis restants");
                Assert.That(releve.VivantsAvantLeDepart[i], Is.LessThanOrEqualTo(RESTANTS), "la vague " + (i + 1) + " part alors qu'il reste plus d'un pillard");
            }
            Assert.That(releve.PremiereVagueDehors, Is.GreaterThan(0), "la première vague n'est jamais toute dehors");
            Assert.That(releve.PremiereVagueDehors, Is.LessThanOrEqualTo(DEHORS_AU_PLUS_TARD_S + releve.UneImageS + 1e-6),
                "la première vague est dehors " + releve.PremiereVagueDehors.ToString("0.###") + " s après l'ouverture");
            Assert.That(releve.ImagesDansLaNeige, Is.GreaterThan(0), "aucun pillard vu dans la neige : le relevé ne prouve rien");
            Assert.That(releve.MarquesVues, Is.GreaterThan(0), "aucune marque vue : sa couleur n'est pas éprouvée");
            Assert.That(releve.Fautes, Is.Empty, string.Join("\n", releve.Fautes.Take(20)));
        }

        // ------------------------------- le répit

        // Joue la salle de texte `texte`, le héros immobile dans le cercle, puis, avec `auDepart`, posé à sa place de départ
        // dès l'ouverture, jusqu'au premier coup résolu ou `TEMPS_MAX` temps après l'ouverture.
        static PremierCoupTests.Releve JouerLeRepit(string texte, bool auDepart)
        {
            using (var essai = new SalleLivreeEnEssai(texte, PremierCoupTests.ReglagesLivres(), AILLEURS))
            {
                var salle = essai.Salle;
                long ouverture = -1;
                double premier = -1;
                string auteur = null;
                var suivis = new HashSet<ControleDeLEnnemi>();
                salle.UneVagueEstPartie += _ =>
                {
                    foreach (var ennemi in salle.Ennemis)
                    {
                        if (!suivis.Add(ennemi)) continue;
                        var lui = ennemi;
                        lui.UnCoupEstResolu += issue =>
                        {
                            if (premier >= 0) return;
                            premier = essai.Maintenant;
                            auteur = lui.reglages.type + " (" + issue + ")";
                        };
                    }
                };
                essai.PlacerLeHerosDansLeCercle();
                for (int i = 0; premier < 0; i++)
                {
                    double t = TEMPS_DE_L_ENTREE + (double)i / SalleLivreeEnEssai.IMAGES_PAR_TEMPS;
                    if (ouverture >= 0 && t > ouverture + TEMPS_MAX) break;
                    essai.Image(t);
                    if (ouverture < 0)
                    {
                        ouverture = salle.TempsDOuverture;
                        Assert.That(ouverture, Is.GreaterThanOrEqualTo(0), "le héros dans le cercle ne lance pas la salle");
                        if (auDepart) essai.PlacerLeHerosAuDepart();
                    }
                }
                var place = auDepart ? essai.DepartDuHeros : essai.DansLeCercle;
                Assert.That(Vector3.Distance(essai.Heros.transform.position, place), Is.LessThan(1e-3f), "le héros a bougé : il n'est plus immobile à sa place");
                return new PremierCoupTests.Releve(ouverture, premier, auteur);
            }
        }

        // Le texte livré, sa première vague partie un temps plus tôt et entrée par le sud : chaque entrée du nord de sa ligne
        // devient celle du sud du même côté.
        static string ParLeSudUnTempsPlusTot(string texte)
        {
            var premiere = new Regex(@"^(\s*vague\b[^:\n]*\bapres\s+)(\d+)([^\n]*)$", RegexOptions.Multiline);
            var trouvee = premiere.Match(texte);
            Assert.That(trouvee.Success, Is.True, "la première vague n'a pas de délai « apres » à changer");
            int apres = int.Parse(trouvee.Groups[2].Value);
            Assert.That(apres, Is.GreaterThan(0), "la première vague part à l'ouverture : elle ne peut partir plus tôt");
            string ligne = trouvee.Groups[1].Value + (apres - 1) + trouvee.Groups[3].Value.Replace("@nord-", "@sud-");
            return texte.Substring(0, trouvee.Index) + ligne + texte.Substring(trouvee.Index + trouvee.Length);
        }

        // Rouge d'abord : le héros immobile, dans le cercle comme à sa place de départ, n'est pas touché avant le répit de la
        // première salle.
        [Test]
        public void UnHerosImmobileNEstPasToucheAvantLeRepitDeLaPremiereSalle()
        {
            var reglages = PremierCoupTests.ReglagesLivres();
            int plancher = reglages.tempsAvantLePremierCoupDeLaPremiereSalle;
            Assert.That(plancher, Is.GreaterThan(0), "le répit de la première salle n'est pas réglé");
            Assert.That(plancher, Is.LessThan(reglages.tempsAvantLePremierCoup), "la première salle n'a pas un répit plus court que les autres");
            var fautes = new List<string>();
            foreach (bool auDepart in new[] { false, true })
            {
                var releve = JouerLeRepit(TexteLivre(), auDepart);
                string lieu = auDepart ? "héros à sa place de départ" : "héros dans le cercle";
                TestContext.WriteLine("première salle (" + lieu + ") : " + releve + " ; plancher " + plancher + " temps");
                fautes.AddRange(PremierCoupTests.Fautes(releve, plancher).Select(f => lieu + " : " + f));
            }
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // La même salle, sa première vague par le sud et partie un temps plus tôt, frappe sous le plancher : la preuve du
        // répit sait échouer.
        [Test]
        public void ParLeSudEtUnTempsPlusTotLaPremiereVagueFrappeSousLePlancher()
        {
            var reglages = PremierCoupTests.ReglagesLivres();
            string fausse = ParLeSudUnTempsPlusTot(TexteLivre());
            Assert.That(Lue(fausse).Vagues[0].Ennemis.Select(e => e.Entree), Has.All.StartsWith("sud-"), "la première vague faussée n'entre pas par le sud");
            var releve = JouerLeRepit(fausse, false);
            TestContext.WriteLine("première vague par le sud, un temps plus tôt : " + releve);
            Assert.That(releve.Ecart, Is.GreaterThanOrEqualTo(0), "aucun coup résolu : le relevé ne prouve rien");
            Assert.That(PremierCoupTests.Fautes(releve, reglages.tempsAvantLePremierCoupDeLaPremiereSalle), Is.Not.Empty,
                "par le sud et un temps plus tôt, le premier coup tombe " + releve.Ecart.ToString("0.###") + " temps après l'ouverture : la preuve ne sait pas échouer");
        }
    }
}
