using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les cinq actions du héros : l'attaque, le dash, la parade, la spéciale et l'ultime.
    //   - L'automate, sans scène : pour chaque arme (sans arme, l'estoc, la masse), chaque état et chaque action, si elle
    //     part ou si elle est refusée, tel que le tableau de docs/REGLES.md le dit, case par case, la ligne de la masse
    //     comprise ; ce que chacune interrompt, ce qui l'interrompt ; la masse plantée pendant sa récupération ; les phases
    //     et les durées de la spéciale et de l'ultime ; la charge de l'ultime, plafonnée, qui se vide à l'usage.
    //   - En scène, sur une horloge audio posée par le test : la spéciale et l'ultime partent à la pression, touchent
    //     plus large et plus loin, portent le même bonus sur le temps ; la charge monte d'un cran par geste sur le temps
    //     et ne bouge pas sur un geste hors du temps. Chacun se joue sur le héros sans corps et sur le héros à squelette,
    //     dont les gestes posent le corps livré à chaque pas : les règles sont les mêmes.
    // Tous les chiffres viennent des réglages livrés. L'estoc et la masse sont gelés hors du build : leurs genres se lisent
    // dans le fichier d'objets à genres gardé (`ObjetsAGenres.txt`).
    public class CinqActionsTests
    {
        static readonly Vector3 AILLEURS = new Vector3(300, 0, 300);
        const int TEMPS_VISE = 8;

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => 48000;
        }

        ReglagesDuHeros r;
        ReglagesDuTemps temps;
        readonly List<Object> aDetruire = new List<Object>();

        [SetUp]
        public void Preparer()
        {
            r = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
        }

        [TearDown]
        public void Ranger()
        {
            corps?.Liberer();
            corps = null;
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
            Object.DestroyImmediate(r);
            Object.DestroyImmediate(temps);
        }

        // ------------------------------- l'automate : d'où part chaque action

        // Les armes jouées : sans arme (la taille, l'attaque des réglages), et les deux genres du fichier du jeu.
        const string TAILLE = "taille";
        const string ESTOC = "estoc";
        const string MASSE = "masse";
        static readonly string[] ARMES = { TAILLE, ESTOC, MASSE };

        static Larsen.Coeur.GenreDArme GenreDe(string arme) => arme == TAILLE ? null : ArmesDuHerosTests.GenreGarde(arme);

        // Un héros qui porte `arme`, l'ultime chargé à plein.
        Heros Charge(string arme = TAILLE)
        {
            var h = new Heros(r) { Genre = GenreDe(arme) };
            for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) h.Charger();
            Assert.That(h.UltimePret, Is.True, "l'ultime n'est pas prêt après " + r.chargeMaximaleDeLUltime + " crans");
            return h;
        }

        // Mène un héros qui porte `arme`, l'ultime chargé, jusqu'au milieu de l'état voulu. L'ultime reste chargé, sauf dans
        // les états de l'ultime lui-même, où il vient de se vider.
        Heros Dans(EtatDuHeros etat, string arme = TAILLE)
        {
            var h = Charge(arme);
            switch (etat)
            {
                case EtatDuHeros.Libre:
                    break;
                case EtatDuHeros.Elan:
                case EtatDuHeros.Coup:
                case EtatDuHeros.Recuperation:
                    var a = h.Arme;
                    Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
                    h.Avancer(etat == EtatDuHeros.Elan ? a.elan / 2
                        : etat == EtatDuHeros.Coup ? a.elan + a.coup / 2
                        : a.elan + a.coup + a.recuperation / 2);
                    break;
                case EtatDuHeros.Dash:
                    Assert.That(h.Presser(ActionDuHeros.Dash), Is.True);
                    h.Avancer(r.dureeDuDash / 2);
                    break;
                case EtatDuHeros.Parade:
                case EtatDuHeros.RecuperationDeLaParade:
                    Assert.That(h.Presser(ActionDuHeros.Parade), Is.True);
                    h.Avancer(etat == EtatDuHeros.Parade ? r.dureeDeLaParade / 2 : r.dureeDeLaParade + r.dureeDeLaRecuperationDeLaParade / 2);
                    break;
                case EtatDuHeros.ElanDeLaSpeciale:
                case EtatDuHeros.CoupDeLaSpeciale:
                case EtatDuHeros.RecuperationDeLaSpeciale:
                    Assert.That(h.Presser(ActionDuHeros.Speciale), Is.True);
                    h.Avancer(etat == EtatDuHeros.ElanDeLaSpeciale ? r.dureeDeLElanDeLaSpeciale / 2
                        : etat == EtatDuHeros.CoupDeLaSpeciale ? r.dureeDeLElanDeLaSpeciale + r.dureeDuCoupDeLaSpeciale / 2
                        : r.dureeDeLElanDeLaSpeciale + r.dureeDuCoupDeLaSpeciale + r.dureeDeLaRecuperationDeLaSpeciale / 2);
                    break;
                default:
                    Assert.That(h.Presser(ActionDuHeros.Ultime), Is.True);
                    h.Avancer(etat == EtatDuHeros.ElanDeLUltime ? r.dureeDeLElanDeLUltime / 2
                        : etat == EtatDuHeros.CoupDeLUltime ? r.dureeDeLElanDeLUltime + r.dureeDuCoupDeLUltime / 2
                        : r.dureeDeLElanDeLUltime + r.dureeDuCoupDeLUltime + r.dureeDeLaRecuperationDeLUltime / 2);
                    break;
            }
            Assert.That(h.Etat, Is.EqualTo(etat), "le héros n'est pas dans l'état voulu : le test ne prouve rien");
            return h;
        }

        // Le tableau de « Le héros » : pour chaque état, les actions qui partent. L'ultime n'y est compté que chargé à
        // plein ; dans les états de l'ultime, il vient de se vider et ne peut pas repartir. Le dash et la parade coupent
        // toute attaque, l'élan et le coup de l'ultime compris.
        internal static readonly Dictionary<EtatDuHeros, ActionDuHeros[]> CE_QUI_PART =new Dictionary<EtatDuHeros, ActionDuHeros[]>
        {
            { EtatDuHeros.Libre, new[] { ActionDuHeros.Attaque, ActionDuHeros.Speciale, ActionDuHeros.Dash, ActionDuHeros.Parade, ActionDuHeros.Ultime } },
            { EtatDuHeros.Elan, new[] { ActionDuHeros.Dash, ActionDuHeros.Parade, ActionDuHeros.Ultime } },
            { EtatDuHeros.Coup, new[] { ActionDuHeros.Dash, ActionDuHeros.Parade, ActionDuHeros.Ultime } },
            { EtatDuHeros.Recuperation, new[] { ActionDuHeros.Attaque, ActionDuHeros.Speciale, ActionDuHeros.Dash, ActionDuHeros.Parade, ActionDuHeros.Ultime } },
            { EtatDuHeros.Dash, new[] { ActionDuHeros.Attaque, ActionDuHeros.Speciale, ActionDuHeros.Ultime } },
            { EtatDuHeros.Parade, new[] { ActionDuHeros.Dash, ActionDuHeros.Ultime } },
            { EtatDuHeros.RecuperationDeLaParade, new[] { ActionDuHeros.Dash, ActionDuHeros.Ultime } },
            { EtatDuHeros.ElanDeLaSpeciale, new[] { ActionDuHeros.Dash, ActionDuHeros.Parade, ActionDuHeros.Ultime } },
            { EtatDuHeros.CoupDeLaSpeciale, new[] { ActionDuHeros.Dash, ActionDuHeros.Parade, ActionDuHeros.Ultime } },
            { EtatDuHeros.RecuperationDeLaSpeciale, new[] { ActionDuHeros.Attaque, ActionDuHeros.Dash, ActionDuHeros.Parade, ActionDuHeros.Ultime } },
            { EtatDuHeros.ElanDeLUltime, new[] { ActionDuHeros.Dash, ActionDuHeros.Parade } },
            { EtatDuHeros.CoupDeLUltime, new[] { ActionDuHeros.Dash, ActionDuHeros.Parade } },
            { EtatDuHeros.RecuperationDeLUltime, new[] { ActionDuHeros.Attaque, ActionDuHeros.Speciale, ActionDuHeros.Dash, ActionDuHeros.Parade } },
        };

        // La ligne de la masse : sa récupération ne se coupe ni par une attaque ni par une spéciale ; le dash, la parade et
        // l'ultime en sortent.
        static readonly ActionDuHeros[] CE_QUI_PART_DE_LA_RECUPERATION_DE_LA_MASSE = { ActionDuHeros.Dash, ActionDuHeros.Parade, ActionDuHeros.Ultime };

        // Ce qui part de l'état `etat` pour le héros qui porte `arme`.
        static ActionDuHeros[] CeQuiPart(EtatDuHeros etat, string arme) =>
            arme == MASSE && etat == EtatDuHeros.Recuperation ? CE_QUI_PART_DE_LA_RECUPERATION_DE_LA_MASSE : CE_QUI_PART[etat];

        static IEnumerable<TestCaseData> ChaqueArmeChaqueEtatEtChaqueAction()
        {
            foreach (string arme in ARMES)
                foreach (EtatDuHeros etat in Enum.GetValues(typeof(EtatDuHeros)))
                    foreach (ActionDuHeros action in Enum.GetValues(typeof(ActionDuHeros)))
                        yield return new TestCaseData(arme, etat, action).SetName("Avec" + arme + "_Depuis" + etat + "_" + action);
        }

        [Test]
        public void LeTableauCouvreChaqueEtatDuHeros()
        {
            var etats = Enum.GetValues(typeof(EtatDuHeros)).Cast<EtatDuHeros>().ToList();
            Assert.That(etats, Has.Count.GreaterThan(10), "le héros n'a pas ses états : le tableau ne prouve rien");
            Assert.That(CE_QUI_PART.Keys, Is.EquivalentTo(etats), "le tableau de ce qui part n'a pas une ligne par état du héros");
            Assert.That(Enum.GetValues(typeof(ActionDuHeros)).Length, Is.EqualTo(5), "le héros n'a pas cinq actions");
        }

        [TestCaseSource(nameof(ChaqueArmeChaqueEtatEtChaqueAction))]
        public void UneActionPartOuEstRefuseeCommeLeTableauLeDit(string arme, EtatDuHeros etat, ActionDuHeros action)
        {
            var h = Dans(etat, arme);
            float temps = h.TempsDansLEtat;
            int attaques = h.NumeroDAttaque;
            bool attendu = CeQuiPart(etat, arme).Contains(action);

            Assert.That(h.Presser(action), Is.EqualTo(attendu), action + " depuis " + etat + " avec " + arme + (attendu ? " devrait partir" : " devrait être refusée"));
            if (attendu)
            {
                Assert.That(h.Etat, Is.Not.EqualTo(etat).Or.EqualTo(PremierEtat(action)), "l'action acceptée ne change pas l'état");
                Assert.That(h.Etat, Is.EqualTo(PremierEtat(action)), "l'action ne part pas à la pression même");
                Assert.That(h.TempsDansLEtat, Is.EqualTo(0));
            }
            else
            {
                Assert.That(h.Etat, Is.EqualTo(etat), "une pression refusée change l'état");
                Assert.That(h.TempsDansLEtat, Is.EqualTo(temps), "une pression refusée relance l'état");
                Assert.That(h.NumeroDAttaque, Is.EqualTo(attaques));
            }
        }

        // Les coups de l'attaque après le premier : le deuxième et le troisième coup de la suite, et le coup de dash.
        static IEnumerable<TestCaseData> ChaqueCoupDeLaSuiteChaquePhaseEtChaqueAction()
        {
            foreach (int coup in new[] { 1, 2, -1 })
                foreach (var phase in new[] { EtatDuHeros.Elan, EtatDuHeros.Coup, EtatDuHeros.Recuperation })
                    foreach (ActionDuHeros action in Enum.GetValues(typeof(ActionDuHeros)))
                        yield return new TestCaseData(coup, phase, action).SetName((coup < 0 ? "CoupDeDash" : "Coup" + (coup + 1)) + "_Depuis" + phase + "_" + action);
        }

        // Le tableau tient avec la suite : chaque coup de la suite et le coup de dash suivent les lignes de l'attaque, à
        // chacune de leurs phases. `coup` est le rang dans la suite, ou -1 pour le coup de dash.
        [TestCaseSource(nameof(ChaqueCoupDeLaSuiteChaquePhaseEtChaqueAction))]
        public void ChaqueCoupDeLaSuiteSuitLesLignesDeLAttaque(int coup, EtatDuHeros phase, ActionDuHeros action)
        {
            var h = Charge();
            if (coup < 0)
            {
                Assert.That(h.Presser(ActionDuHeros.Dash), Is.True);
                Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
                Assert.That(h.AttaqueEnCours.duDash, Is.True, "l'attaque pressée pendant le dash n'est pas le coup de dash : le cas ne prouve rien");
            }
            else
            {
                Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
                for (int i = 0; i < coup; i++)
                {
                    var avant = h.AttaqueEnCours;
                    h.Avancer(avant.elan + avant.coup + avant.recuperation / 2);
                    Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Recuperation));
                    Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
                }
                Assert.That(h.AttaqueEnCours.rang, Is.EqualTo(coup), "l'attaque n'est pas le coup voulu de la suite : le cas ne prouve rien");
            }
            var a = h.AttaqueEnCours;
            h.Avancer(phase == EtatDuHeros.Elan ? a.elan / 2 : phase == EtatDuHeros.Coup ? a.elan + a.coup / 2 : a.elan + a.coup + a.recuperation / 2);
            Assert.That(h.Etat, Is.EqualTo(phase), "le héros n'est pas dans la phase voulue : le cas ne prouve rien");

            bool attendu = CE_QUI_PART[phase].Contains(action);
            float temps = h.TempsDansLEtat;
            Assert.That(h.Presser(action), Is.EqualTo(attendu), action + " depuis " + phase + (attendu ? " devrait partir" : " devrait être refusée"));
            if (attendu)
            {
                Assert.That(h.Etat, Is.EqualTo(PremierEtat(action)), "l'action ne part pas à la pression même");
                Assert.That(h.TempsDansLEtat, Is.EqualTo(0));
            }
            else
            {
                Assert.That(h.Etat, Is.EqualTo(phase), "une pression refusée change l'état");
                Assert.That(h.TempsDansLEtat, Is.EqualTo(temps), "une pression refusée relance l'état");
            }
        }

        internal static EtatDuHeros PremierEtat(ActionDuHeros action)
        {
            switch (action)
            {
                case ActionDuHeros.Attaque: return EtatDuHeros.Elan;
                case ActionDuHeros.Speciale: return EtatDuHeros.ElanDeLaSpeciale;
                case ActionDuHeros.Dash: return EtatDuHeros.Dash;
                case ActionDuHeros.Parade: return EtatDuHeros.Parade;
                default: return EtatDuHeros.ElanDeLUltime;
            }
        }

        // ------------------------------- le tableau de docs/REGLES.md

        const string ETAT_DU_HEROS = "état du héros";
        const string RECUPERATION_QUI_ENCHAINE = "récupération de l'attaque (taille ou estoc)";
        const string RECUPERATION_DE_LA_MASSE = "récupération de la masse";

        // Les lignes du tableau des cinq actions : le libellé de chaque ligne, les états qu'elle dit et les armes pour
        // lesquelles elle vaut.
        static readonly (string ligne, EtatDuHeros[] etats, string[] armes)[] LIGNES_DU_TABLEAU =
        {
            ("libre", new[] { EtatDuHeros.Libre }, ARMES),
            ("élan ou coup de l'attaque", new[] { EtatDuHeros.Elan, EtatDuHeros.Coup }, ARMES),
            (RECUPERATION_QUI_ENCHAINE, new[] { EtatDuHeros.Recuperation }, new[] { TAILLE, ESTOC }),
            (RECUPERATION_DE_LA_MASSE, new[] { EtatDuHeros.Recuperation }, new[] { MASSE }),
            ("dash", new[] { EtatDuHeros.Dash }, ARMES),
            ("parade, ou sa récupération", new[] { EtatDuHeros.Parade, EtatDuHeros.RecuperationDeLaParade }, ARMES),
            ("élan ou coup de la spéciale", new[] { EtatDuHeros.ElanDeLaSpeciale, EtatDuHeros.CoupDeLaSpeciale }, ARMES),
            ("récupération de la spéciale", new[] { EtatDuHeros.RecuperationDeLaSpeciale }, ARMES),
            ("élan ou coup de l'ultime", new[] { EtatDuHeros.ElanDeLUltime, EtatDuHeros.CoupDeLUltime }, ARMES),
            ("récupération de l'ultime", new[] { EtatDuHeros.RecuperationDeLUltime }, ARMES),
        };

        // Les colonnes du tableau, dans l'ordre : attaque, spéciale, dash, parade, ultime.
        static readonly ActionDuHeros[] COLONNES = { ActionDuHeros.Attaque, ActionDuHeros.Speciale, ActionDuHeros.Dash, ActionDuHeros.Parade, ActionDuHeros.Ultime };

        // Le tableau des cinq actions de la section « Le héros » : libellé de la ligne → ses cinq cases.
        static Dictionary<string, string[]> TableauDesCinqActions(string section)
        {
            var tableau = new Dictionary<string, string[]>();
            bool dedans = false;
            foreach (var brute in section.Split('\n'))
            {
                string ligne = brute.Trim();
                if (!ligne.StartsWith("|"))
                {
                    if (dedans) break;
                    continue;
                }
                var colonnes = ligne.Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                if (colonnes[0] == ETAT_DU_HEROS)
                {
                    dedans = true;
                    continue;
                }
                if (!dedans || colonnes[0].StartsWith("---")) continue;
                tableau[colonnes[0]] = colonnes.Skip(1).ToArray();
            }
            return tableau;
        }

        // Les fautes entre le tableau lu et ce que l'automate doit faire : une ligne qui manque, une ligne en trop, une case
        // qui manque, ou une case qui dit « oui » où l'action est refusée (ou l'inverse), pour chaque arme et chaque état
        // de la ligne. Une case qui commence par « oui » dit que l'action part.
        static List<string> FautesDuTableau(Dictionary<string, string[]> tableau)
        {
            var fautes = new List<string>();
            foreach (var (libelle, etats, armes) in LIGNES_DU_TABLEAU)
            {
                if (!tableau.TryGetValue(libelle, out var cases))
                {
                    fautes.Add("la ligne « " + libelle + " » manque");
                    continue;
                }
                if (cases.Length != COLONNES.Length)
                {
                    fautes.Add("la ligne « " + libelle + " » n'a pas " + COLONNES.Length + " cases");
                    continue;
                }
                for (int c = 0; c < COLONNES.Length; c++)
                {
                    bool dit = cases[c].StartsWith("oui");
                    foreach (string arme in armes)
                        foreach (var etat in etats)
                            if (CeQuiPart(etat, arme).Contains(COLONNES[c]) != dit)
                                fautes.Add("« " + libelle + " », " + COLONNES[c] + " avec " + arme + " : le tableau dit « " + cases[c] + " »");
                }
            }
            foreach (var libelle in tableau.Keys)
                if (!LIGNES_DU_TABLEAU.Any(l => l.ligne == libelle)) fautes.Add("la ligne « " + libelle + " » n'est pas un état connu");
            return fautes;
        }

        static string SectionDuHeros()
        {
            string chemin = System.IO.Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");
            Assert.That(System.IO.File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(System.IO.File.ReadAllText(chemin));
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « Le héros »");
            return section;
        }

        // Chaque arme et chaque état du héros sont dits par une ligne du tableau, et une seule.
        [Test]
        public void LesLignesDuTableauCouvrentChaqueArmeEtChaqueEtat()
        {
            foreach (string arme in ARMES)
                foreach (EtatDuHeros etat in Enum.GetValues(typeof(EtatDuHeros)))
                    Assert.That(LIGNES_DU_TABLEAU.Count(l => l.armes.Contains(arme) && l.etats.Contains(etat)), Is.EqualTo(1),
                        "l'état " + etat + " avec " + arme + " n'est pas dit par exactement une ligne du tableau");
        }

        // Le tableau des cinq actions de docs/REGLES.md dit, case par case et pour chaque arme, ce que l'automate fait.
        [Test]
        public void LeTableauDeReglesEstCeluiDeLAutomate()
        {
            var tableau = TableauDesCinqActions(SectionDuHeros());
            Assert.That(tableau, Has.Count.EqualTo(LIGNES_DU_TABLEAU.Length), "le tableau des cinq actions n'a pas ses lignes : " + string.Join(" / ", tableau.Keys));
            var fautes = FautesDuTableau(tableau);
            Assert.That(fautes, Is.Empty, "le tableau des cinq actions de docs/REGLES.md dit autre chose que l'automate :\n" + string.Join("\n", fautes));
        }

        // Rouge d'abord : la ligne de la masse qui laisserait partir l'attaque est vue, et la faute la nomme ; sans elle,
        // la ligne manque.
        [Test]
        public void UnTableauFausseEstVu()
        {
            var tableau = TableauDesCinqActions(SectionDuHeros());
            Assert.That(tableau.ContainsKey(RECUPERATION_DE_LA_MASSE), Is.True, "le tableau n'a pas la ligne de la masse : le contrôle ne prouve rien");
            var faux = new Dictionary<string, string[]>(tableau);
            faux[RECUPERATION_DE_LA_MASSE] = new[] { "oui" }.Concat(tableau[RECUPERATION_DE_LA_MASSE].Skip(1)).ToArray();
            Assert.That(FautesDuTableau(faux), Has.Some.Contain(RECUPERATION_DE_LA_MASSE), "la masse qui enchaîne dans le tableau n'est pas vue");
            faux.Remove(RECUPERATION_DE_LA_MASSE);
            Assert.That(FautesDuTableau(faux), Has.Some.Contain("manque"), "un tableau sans la ligne de la masse n'est pas vu");
        }

        // ------------------------------- la masse plantée

        // Pendant la récupération de la masse, le héros reste planté : un mouvement ne l'abrège pas, il ne marche pas, et
        // elle dure ce que le genre dit. À l'estoc, comme sans arme, un mouvement la rend aussitôt.
        [Test]
        public void LaMasseRestePlanteePendantSaRecuperation()
        {
            var h = new Heros(r) { Genre = GenreDe(MASSE) };
            var a = h.Arme;
            Assert.That(a.enchaine, Is.False, "la masse du fichier du jeu enchaîne : le test ne prouve rien");
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            h.Avancer(a.elan + a.coup + a.recuperation / 10);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Recuperation));
            h.Diriger(Vector2.right);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Recuperation), "un mouvement abrège la récupération de la masse");
            Assert.That(h.Avancer(a.recuperation * 0.8f), Is.EqualTo(Vector2.zero), "le héros marche pendant la récupération de la masse");
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Recuperation), "la récupération de la masse ne dure pas ce que dit le genre");
            h.Avancer(a.recuperation * 0.2f);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre), "la récupération de la masse dure plus que ce que dit le genre");
            Assert.That(h.Avancer(0.1f), Is.Not.EqualTo(Vector2.zero), "le héros libre ne marche pas");

            // Une masse lancée en marchant reste plantée au bout de son coup.
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            h.Avancer(a.elan + a.coup + a.recuperation / 10);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Recuperation), "le mouvement tenu rend la main au bout du coup de la masse");

            var estoc = new Heros(r) { Genre = GenreDe(ESTOC) };
            Assert.That(estoc.Presser(ActionDuHeros.Attaque), Is.True);
            estoc.Avancer(estoc.AttaqueEnCours.elan + estoc.AttaqueEnCours.coup + estoc.AttaqueEnCours.recuperation / 10);
            Assert.That(estoc.Etat, Is.EqualTo(EtatDuHeros.Recuperation));
            estoc.Diriger(Vector2.right);
            Assert.That(estoc.Etat, Is.EqualTo(EtatDuHeros.Libre), "un mouvement n'abrège pas la récupération de l'estoc");
        }

        // ------------------------------- ce qui est coupé ne touche plus personne

        [TestCase(EtatDuHeros.ElanDeLaSpeciale, ActionDuHeros.Dash)]
        [TestCase(EtatDuHeros.CoupDeLaSpeciale, ActionDuHeros.Dash)]
        [TestCase(EtatDuHeros.ElanDeLaSpeciale, ActionDuHeros.Parade)]
        [TestCase(EtatDuHeros.CoupDeLaSpeciale, ActionDuHeros.Parade)]
        public void LaSpecialeCoupeeNeTouchePlusPersonne(EtatDuHeros phase, ActionDuHeros coupure)
        {
            var h = Dans(phase);
            Assert.That(h.Presser(coupure), Is.True);
            var cible = new object();
            h.Avancer(r.dureeDeLElanDeLaSpeciale + r.dureeDuCoupDeLaSpeciale);
            Assert.That(h.CoupOuvert, Is.Null, "le coup de la spéciale coupée s'ouvre quand même");
            Assert.That(h.Toucher(cible), Is.False, "la spéciale coupée touche encore");
        }

        // L'ultime coupe ce qu'il interrompt. Pendant son élan et son coup, l'attaque, la spéciale et un second ultime,
        // même rechargé à plein, sont refusés sans rien relancer : seuls le dash et la parade le coupent, ce que
        // `LUltimeCoupeNeTouchePlusPersonneEtResteDepense` prouve.
        [TestCase(EtatDuHeros.Elan)]
        [TestCase(EtatDuHeros.CoupDeLaSpeciale)]
        [TestCase(EtatDuHeros.Parade)]
        [TestCase(EtatDuHeros.Dash)]
        public void LUltimeCoupeCeQuIlInterromptEtSeulsLeDashEtLaParadeLeCoupent(EtatDuHeros etat)
        {
            var h = Dans(etat);
            Assert.That(h.Presser(ActionDuHeros.Ultime), Is.True);
            Assert.That(h.Bloque, Is.False, "la parade coupée par l'ultime bloque encore");
            Assert.That(h.TraverseLesCorps, Is.False, "le dash coupé par l'ultime traverse encore les corps");
            for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) h.Charger();
            Assert.That(h.UltimePret, Is.True, "l'ultime rechargé n'est pas prêt : le refus d'un second ultime ne prouve rien");
            RefuseCeQuiNeLeCoupePas(h, EtatDuHeros.ElanDeLUltime);
            h.Avancer(r.dureeDeLElanDeLUltime + r.dureeDuCoupDeLUltime / 2);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.CoupDeLUltime), "l'ultime n'arrive pas à son coup");
            RefuseCeQuiNeLeCoupePas(h, EtatDuHeros.CoupDeLUltime);
        }

        // L'attaque, la spéciale et l'ultime pressés dans la phase `phase` de l'ultime sont refusés : l'état et son temps
        // ne changent pas, aucun coup ne repart.
        static void RefuseCeQuiNeLeCoupePas(Heros h, EtatDuHeros phase)
        {
            float temps = h.TempsDansLEtat;
            int attaques = h.NumeroDAttaque;
            foreach (var action in new[] { ActionDuHeros.Attaque, ActionDuHeros.Speciale, ActionDuHeros.Ultime })
            {
                Assert.That(h.Presser(action), Is.False, action + " part pendant " + phase);
                Assert.That(h.Etat, Is.EqualTo(phase), action + " refusée change l'état");
                Assert.That(h.TempsDansLEtat, Is.EqualTo(temps), action + " refusée relance " + phase);
                Assert.That(h.NumeroDAttaque, Is.EqualTo(attaques), action + " refusée lance un coup");
            }
        }

        // Le dash et la parade pressés pendant l'élan ou le coup de l'ultime partent dans l'appel. L'ultime coupé ne touche
        // plus personne, ni à l'image de la pression ni ensuite, et sa charge reste dépensée : il s'est vidé en partant.
        [TestCase(EtatDuHeros.ElanDeLUltime, ActionDuHeros.Dash)]
        [TestCase(EtatDuHeros.CoupDeLUltime, ActionDuHeros.Dash)]
        [TestCase(EtatDuHeros.ElanDeLUltime, ActionDuHeros.Parade)]
        [TestCase(EtatDuHeros.CoupDeLUltime, ActionDuHeros.Parade)]
        public void LUltimeCoupeNeTouchePlusPersonneEtResteDepense(EtatDuHeros phase, ActionDuHeros coupure)
        {
            var h = Dans(phase);
            Assert.That(h.ChargeDeLUltime, Is.EqualTo(0), "l'ultime parti ne s'est pas vidé : le test ne prouve rien");
            Assert.That(h.Presser(coupure), Is.True, coupure + " ne coupe pas " + phase);
            Assert.That(h.Etat, Is.EqualTo(PremierEtat(coupure)), coupure + " ne part pas à la pression même");
            Assert.That(h.TempsDansLEtat, Is.EqualTo(0));
            Assert.That(h.CoupOuvert, Is.Null, "l'ultime coupé touche encore à l'image de la pression");
            Assert.That(h.Toucher(new object()), Is.False, "l'ultime coupé touche encore à l'image de la pression");

            // Toute la durée que l'ultime aurait duré, et plus : son coup ne s'ouvre jamais.
            float duree = r.dureeDeLElanDeLUltime + r.dureeDuCoupDeLUltime + r.dureeDeLaRecuperationDeLUltime;
            float pas = duree / 50;
            for (float passe = 0; passe <= duree; passe += pas)
            {
                h.Avancer(pas);
                Assert.That(h.CoupOuvert, Is.Not.EqualTo(ActionDuHeros.Ultime), "le coup de l'ultime coupé s'ouvre quand même");
                Assert.That(h.Toucher(new object()), Is.False, "l'ultime coupé touche encore");
            }
            Assert.That(h.ChargeDeLUltime, Is.EqualTo(0), "l'ultime coupé a rendu sa charge");
            Assert.That(h.UltimePret, Is.False, "l'ultime coupé est de nouveau prêt");
        }

        // ------------------------------- les phases de la spéciale et de l'ultime

        [Test]
        public void LaSpecialePasseParSonElanSonCoupSaRecuperationPuisRendLaMain()
        {
            var h = new Heros(r);
            Assert.That(h.Presser(ActionDuHeros.Speciale), Is.True);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.ElanDeLaSpeciale));
            h.Avancer(r.dureeDeLElanDeLaSpeciale * 0.99f);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.ElanDeLaSpeciale));
            Assert.That(h.CoupOuvert, Is.Null, "la spéciale touche pendant son élan");
            h.Avancer(r.dureeDeLElanDeLaSpeciale * 0.02f);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.CoupDeLaSpeciale));
            Assert.That(h.CoupOuvert, Is.EqualTo(ActionDuHeros.Speciale));
            h.Avancer(r.dureeDuCoupDeLaSpeciale);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.RecuperationDeLaSpeciale));
            Assert.That(h.CoupOuvert, Is.Null);
            h.Avancer(r.dureeDeLaRecuperationDeLaSpeciale);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
        }

        // La spéciale se compare à chaque coup de la suite et au coup de dash pour l'élan, la durée totale, la portée et le
        // demi-angle. Pour les dégâts, elle se compare aux coups qui précèdent le dernier de la suite et au coup de dash : le
        // dernier coup de la suite, le coup lourd, peut dépasser la spéciale.
        [Test]
        public void LaSpecialeEstPlusLenteEtPlusLargeQueLAttaque()
        {
            int dernier = r.suiteDeLAttaque.Length - 1;
            Assert.That(dernier, Is.GreaterThan(0), "la suite n'a pas de coup lourd après d'autres coups : le test ne prouve rien");
            var coups = new List<(string nom, CoupDeLaSuite coup, bool lourd)>();
            for (int i = 0; i <= dernier; i++) coups.Add(("le coup " + (i + 1) + " de la suite", r.suiteDeLAttaque[i], i == dernier));
            coups.Add(("le coup de dash", r.coupDeDash, false));
            float dureeDeLaSpeciale = r.dureeDeLElanDeLaSpeciale + r.dureeDuCoupDeLaSpeciale + r.dureeDeLaRecuperationDeLaSpeciale;
            foreach (var (nom, c, lourd) in coups)
            {
                Assert.That(r.dureeDeLElanDeLaSpeciale, Is.GreaterThan(c.elan), "l'élan de la spéciale n'est pas plus long que celui de " + nom + " : il ne se lit pas mieux");
                Assert.That(dureeDeLaSpeciale, Is.GreaterThan(c.elan + c.coup + c.recuperation), "la spéciale n'est pas plus lente que " + nom);
                Assert.That(r.porteeDeLaSpeciale, Is.GreaterThan(c.portee), "la spéciale ne porte pas plus loin que " + nom);
                Assert.That(r.demiAngleDeLaSpeciale, Is.GreaterThan(c.demiAngle), "la spéciale n'est pas plus large que " + nom);
                if (!lourd) Assert.That(r.degatsDeLaSpeciale, Is.GreaterThan(c.degats), "la spéciale ne fait pas plus mal que " + nom);
            }
            Assert.That(r.degatsDeLUltime, Is.GreaterThan(r.degatsDeLaSpeciale));
        }

        [Test]
        public void LeHerosRestePlantePendantLaSpecialeEtSaRecuperation()
        {
            var h = new Heros(r);
            h.Diriger(Vector2.right);
            Assert.That(h.Presser(ActionDuHeros.Speciale), Is.True);
            float duree = r.dureeDeLElanDeLaSpeciale + r.dureeDuCoupDeLaSpeciale + r.dureeDeLaRecuperationDeLaSpeciale;
            Assert.That(h.Avancer(duree * 0.99f), Is.EqualTo(Vector2.zero), "le héros marche pendant la spéciale");
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.RecuperationDeLaSpeciale), "un mouvement abrège la récupération de la spéciale");
            h.Avancer(duree * 0.02f);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
        }

        [Test]
        public void LUltimePasseParSonElanSonCoupSaRecuperationEtUnMouvementLAbrege()
        {
            var h = Charge();
            Assert.That(h.Presser(ActionDuHeros.Ultime), Is.True);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.ElanDeLUltime));
            h.Avancer(r.dureeDeLElanDeLUltime + r.dureeDuCoupDeLUltime / 2);
            Assert.That(h.CoupOuvert, Is.EqualTo(ActionDuHeros.Ultime));
            h.Avancer(r.dureeDuCoupDeLUltime);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.RecuperationDeLUltime));
            h.Diriger(Vector2.up);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre), "un mouvement n'abrège pas la récupération de l'ultime");
        }

        [Test]
        public void UnLongPasTraverseLaSpecialeEtLUltimeSansLesAllonger()
        {
            var h = new Heros(r);
            h.Presser(ActionDuHeros.Speciale);
            h.Avancer(r.dureeDeLElanDeLaSpeciale + r.dureeDuCoupDeLaSpeciale + r.dureeDeLaRecuperationDeLaSpeciale + 1);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
            Assert.That(h.TempsDansLEtat, Is.EqualTo(1).Within(1e-4));

            h = Charge();
            h.Presser(ActionDuHeros.Ultime);
            h.Avancer(r.dureeDeLElanDeLUltime + r.dureeDuCoupDeLUltime + r.dureeDeLaRecuperationDeLUltime + 1);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
            Assert.That(h.TempsDansLEtat, Is.EqualTo(1).Within(1e-4));
        }

        [Test]
        public void ChaqueCoupToucheUneCibleUneFois()
        {
            foreach (var (action, etat) in new[] { (ActionDuHeros.Speciale, EtatDuHeros.CoupDeLaSpeciale), (ActionDuHeros.Ultime, EtatDuHeros.CoupDeLUltime) })
            {
                var h = Dans(etat);
                var cible = new object();
                Assert.That(h.Toucher(cible), Is.True, action + " ne touche pas pendant son coup");
                Assert.That(h.Toucher(cible), Is.False, action + " touche deux fois la même cible");
                Assert.That(h.Toucher(new object()), Is.True, action + " ne touche qu'une cible");
            }
        }

        // ------------------------------- la charge de l'ultime, dans l'automate

        [Test]
        public void LUltimeNePartQueChargeAPleinEtSeVideEnPartant()
        {
            Assert.That(r.chargeMaximaleDeLUltime, Is.GreaterThan(1), "une charge d'un seul cran ne prouve rien");
            var h = new Heros(r);
            Assert.That(h.ChargeDeLUltime, Is.EqualTo(0), "le héros commence l'ultime chargé");
            Assert.That(h.Presser(ActionDuHeros.Ultime), Is.False, "l'ultime part sans charge");
            for (int i = 1; i < r.chargeMaximaleDeLUltime; i++)
            {
                h.Charger();
                Assert.That(h.ChargeDeLUltime, Is.EqualTo(i * r.chargeParGesteJuste));
                Assert.That(h.UltimePret, Is.False);
                Assert.That(h.Presser(ActionDuHeros.Ultime), Is.False, "l'ultime part à " + i + " crans sur " + r.chargeMaximaleDeLUltime);
                Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
            }
            h.Charger();
            Assert.That(h.UltimePret, Is.True);
            Assert.That(h.Presser(ActionDuHeros.Ultime), Is.True);
            Assert.That(h.ChargeDeLUltime, Is.EqualTo(0), "l'ultime ne se vide pas à l'usage");
            Assert.That(h.UltimePret, Is.False);
        }

        [Test]
        public void LaChargeEstPlafonnee()
        {
            var h = new Heros(r);
            for (int i = 0; i < r.chargeMaximaleDeLUltime * 5; i++) h.Charger();
            Assert.That(h.ChargeDeLUltime, Is.EqualTo(r.chargeMaximaleDeLUltime), "la charge dépasse son maximum : un bonus sans plafond");
        }

        [Test]
        public void LaChargeMaximaleVientDeLaDonnee()
        {
            r.chargeMaximaleDeLUltime = 3;
            var h = new Heros(r);
            h.Charger();
            h.Charger();
            Assert.That(h.UltimePret, Is.False);
            h.Charger();
            Assert.That(h.UltimePret, Is.True, "la charge maximale ne suit pas la donnée");
        }

        // ------------------------------- en scène : les coups, le bonus, la charge

        ControleDuHeros controle;
        // Les gestes du héros à squelette ; nuls pour le héros sans corps.
        GestesDuHeros corps;
        HorlogeDuMorceau horloge;
        SourceAudioPosee source;
        readonly List<GesteDuHeros> gestes = new List<GesteDuHeros>();

        double DureeDUnTemps => 60.0 / temps.tempo;

        void PoserLaScene(bool squelette)
        {
            var objet = new GameObject("Héros d'essai");
            aDetruire.Add(objet);
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = r;
            controle.Placer(AILLEURS + Vector3.up);
            // Le héros à squelette porte le corps livré : ses gestes le posent à chaque pas, sans rien changer aux règles.
            if (squelette)
            {
                corps = controle.Gestes;
                corps.corps = BancDuHeros.CorpsLivre();
                corps.modeles = BancDuHeros.ModelesLivres();
                corps.Actualiser(0);
                Assert.That(corps.MeneUnSquelette, Is.True, "le héros ne mène pas son squelette : le cas ne prouve rien");
            }
            gestes.Clear();
            controle.UnGesteEstJuge += gestes.Add;

            var morceau = new GameObject("Morceau d'essai", typeof(AudioSource));
            aDetruire.Add(morceau);
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;
            Physics.SyncTransforms();
        }

        // Pose l'horloge audio à `ecartMs` du temps `temps` du morceau.
        void PoserLHorloge(int temps, double ecartMs = 0) => source.TempsDsp = horloge.Depart + temps * DureeDUnTemps + ecartMs / 1000;

        // Un mannequin à `distance` du héros (ou de `depuis`) et à `angle` degrés de son regard (vers +z).
        Mannequin PoserUnMannequin(float distance, float angle, Vector3? depuis = null)
        {
            var corps = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            aDetruire.Add(corps);
            var mannequin = corps.AddComponent<Mannequin>();
            corps.transform.position = (depuis ?? controle.transform.position) + new Vector3(Mathf.Sin(angle * Mathf.Deg2Rad), 0, Mathf.Cos(angle * Mathf.Deg2Rad)) * distance;
            Physics.SyncTransforms();
            return mannequin;
        }

        // Fait passer le temps du jeu par petits pas jusqu'à ce que le héros soit libre.
        void FinirLeGeste()
        {
            for (int i = 0; i < 2000 && controle.Automate.Etat != EtatDuHeros.Libre; i++)
            {
                controle.Avancer(0.01f);
                if (corps != null) corps.Actualiser(0.01f);
            }
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros ne redevient pas libre");
        }

        // `n` parades pressées chacune pile sur un temps, à partir du temps `premier` : le héros ne quitte pas sa place.
        void GestesJustes(int n, int premier = TEMPS_VISE)
        {
            for (int i = 0; i < n; i++)
            {
                PoserLHorloge(premier + i);
                Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True);
                FinirLeGeste();
            }
        }

        [Test]
        public void LaSpecialeTouchePlusLoinEtPlusLargeQueLAttaque([Values] bool squelette)
        {
            PoserLaScene(squelette);
            // Le premier coup fait avancer le héros de son avancée, vers +z : les mannequins se posent autour du point
            // d'où il frappe, et d'où la spéciale part ensuite. Trop loin et trop de côté pour l'attaque, à portée de la
            // spéciale.
            var premier = AttaqueDuHeros.DeLaSuite(r, 0);
            var frappe = controle.transform.position + Vector3.forward * premier.avancee;
            float distance = (premier.portee + r.porteeDeLaSpeciale) / 2 + 0.5f;
            float angle = r.demiAngleDeLaSpeciale - 5;
            var loin = PoserUnMannequin(distance, 0, frappe);
            var deCote = PoserUnMannequin(premier.portee * 0.9f, angle, frappe);
            var derriere = PoserUnMannequin(premier.portee * 0.9f, 180, frappe);

            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            FinirLeGeste();
            Assert.That(Vector3.Distance(controle.transform.position, frappe), Is.LessThan(controle.Corps.skinWidth + 1e-3f), "le premier coup n'a pas mené le héros au point d'où il frappe : le test ne prouve rien");
            Assert.That(loin.CoupsRecus + deCote.CoupsRecus, Is.EqualTo(0), "l'attaque touche ce qui devait être hors de sa portée : le test ne prouve rien");

            Assert.That(controle.Commander(ActionDuHeros.Speciale, Vector2.up), Is.True);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.ElanDeLaSpeciale), "la spéciale ne part pas à la pression");
            FinirLeGeste();
            Assert.That(loin.CoupsRecus, Is.EqualTo(1), "la spéciale ne touche pas plus loin que l'attaque");
            Assert.That(deCote.CoupsRecus, Is.EqualTo(1), "la spéciale ne touche pas plus large que l'attaque");
            Assert.That(derriere.CoupsRecus, Is.EqualTo(0), "la spéciale touche derrière le héros");
            Assert.That(loin.DerniersDegats, Is.EqualTo(r.degatsDeLaSpeciale), "la spéciale ne porte pas ses dégâts");
        }

        [Test]
        public void LUltimeToucheToutAutourDansSonRayonEtPasAuDela([Values] bool squelette)
        {
            PoserLaScene(squelette);
            var devant = PoserUnMannequin(r.rayonDeLUltime * 0.9f, 0);
            var derriere = PoserUnMannequin(r.rayonDeLUltime * 0.5f, 180);
            var deCote = PoserUnMannequin(r.rayonDeLUltime * 0.7f, 90);
            var tropLoin = PoserUnMannequin(r.rayonDeLUltime + 2, 45);

            GestesJustes(r.chargeMaximaleDeLUltime);
            Assert.That(controle.Automate.UltimePret, Is.True, "huit gestes justes ne chargent pas l'ultime");
            PoserLHorloge(TEMPS_VISE + r.chargeMaximaleDeLUltime, DureeDUnTemps * 500);
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.True);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.ElanDeLUltime), "l'ultime ne part pas à la pression");
            FinirLeGeste();

            foreach (var touche in new[] { devant, derriere, deCote })
            {
                Assert.That(touche.CoupsRecus, Is.EqualTo(1), "l'ultime ne touche pas tout autour du héros, une fois");
                Assert.That(touche.DerniersDegats, Is.EqualTo(r.degatsDeLUltime), "hors du temps, l'ultime ne porte pas ses dégâts entiers");
            }
            Assert.That(tropLoin.CoupsRecus, Is.EqualTo(0), "l'ultime touche au-delà de son rayon");
        }

        [Test]
        public void SurLeTempsLaSpecialeEtLUltimePortentLeMemeBonusQueLAttaque([Values] bool squelette)
        {
            PoserLaScene(squelette);
            var mannequin = PoserUnMannequin(r.suiteDeLAttaque[0].portee * 0.8f, 0);
            float facteur = 1 + temps.bonusDeDegats;

            PoserLHorloge(TEMPS_VISE);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            FinirLeGeste();
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(r.suiteDeLAttaque[0].degats * facteur).Within(1e-3), "l'attaque sur le temps n'a pas son bonus : le test ne prouve rien");

            PoserLHorloge(TEMPS_VISE + 1);
            Assert.That(controle.Commander(ActionDuHeros.Speciale, Vector2.up), Is.True);
            FinirLeGeste();
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(r.degatsDeLaSpeciale * facteur).Within(1e-3), "la spéciale sur le temps n'a pas le bonus de l'attaque");

            // Hors du temps, au demi-temps : ses dégâts entiers, sans malus.
            PoserLHorloge(TEMPS_VISE + 2, DureeDUnTemps * 500);
            Assert.That(controle.Commander(ActionDuHeros.Speciale, Vector2.up), Is.True);
            FinirLeGeste();
            Assert.That(gestes[gestes.Count - 1].SurLeTemps, Is.False, "le geste au demi-temps est jugé sur le temps : le test ne prouve rien");
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(r.degatsDeLaSpeciale), "la spéciale hors du temps ne porte pas ses dégâts entiers");

            GestesJustes(r.chargeMaximaleDeLUltime, TEMPS_VISE + 4);
            PoserLHorloge(TEMPS_VISE + 4 + r.chargeMaximaleDeLUltime);
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.True);
            FinirLeGeste();
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(r.degatsDeLUltime * facteur).Within(1e-3), "l'ultime sur le temps n'a pas le bonus de l'attaque");
        }

        [Test]
        public void ChaqueGesteSurLeTempsChargeLUltimeDUnCran([Values] bool squelette)
        {
            PoserLaScene(squelette);
            var actions = new[] { ActionDuHeros.Attaque, ActionDuHeros.Dash, ActionDuHeros.Parade, ActionDuHeros.Speciale };
            for (int i = 0; i < actions.Length; i++)
            {
                PoserLHorloge(TEMPS_VISE + i * 2);
                Assert.That(controle.Commander(actions[i]), Is.True, actions[i] + " est refusée");
                Assert.That(gestes[gestes.Count - 1].SurLeTemps, Is.True, "le geste n'est pas sur le temps : le test ne prouve rien");
                Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo((i + 1) * r.chargeParGesteJuste), actions[i] + " sur le temps ne charge pas l'ultime d'un cran");
                FinirLeGeste();
            }
        }

        // Rouge d'abord : la charge ne bouge pas sur un geste hors du temps, quelle que soit l'action.
        [Test]
        public void LaChargeNeBougePasSurUnGesteHorsDuTemps([Values] bool squelette)
        {
            PoserLaScene(squelette);
            GestesJustes(3);
            int charge = controle.Automate.ChargeDeLUltime;
            Assert.That(charge, Is.EqualTo(3 * r.chargeParGesteJuste), "trois gestes justes ne chargent pas trois crans : le test ne prouve rien");

            var actions = new[] { ActionDuHeros.Attaque, ActionDuHeros.Dash, ActionDuHeros.Parade, ActionDuHeros.Speciale };
            int juges = 0;
            for (int i = 0; i < actions.Length; i++)
            {
                PoserLHorloge(TEMPS_VISE + 4 + i * 2, DureeDUnTemps * 500);
                Assert.That(controle.Commander(actions[i]), Is.True, actions[i] + " est refusée");
                var geste = gestes[gestes.Count - 1];
                Assert.That(geste.Juge, Is.True, "le geste n'a pas été jugé : le test ne prouve rien");
                Assert.That(geste.SurLeTemps, Is.False, "le geste au demi-temps est sur le temps : le test ne prouve rien");
                juges++;
                Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(charge), actions[i] + " hors du temps change la charge de l'ultime");
                FinirLeGeste();
            }
            Assert.That(juges, Is.EqualTo(actions.Length), "aucun geste hors du temps n'a été joué : le test ne prouve rien");
        }

        [Test]
        public void UnCoupRecuNeVidePasLaChargeEtSansMorceauRienNeLaCharge([Values] bool squelette)
        {
            PoserLaScene(squelette);
            GestesJustes(3);
            controle.Recevoir(1);
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(3 * r.chargeParGesteJuste), "un coup reçu vide la charge de l'ultime : le hors-temps n'est pas le seul à ne rien coûter");

            controle.horloge = null;
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True);
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(3 * r.chargeParGesteJuste), "sans morceau, un geste charge l'ultime");
        }

        // L'ultime sur le temps ne se recharge pas lui-même : il se vide, et repart de zéro.
        [Test]
        public void LUltimeSurLeTempsSeVideSansSeRecharger([Values] bool squelette)
        {
            PoserLaScene(squelette);
            GestesJustes(r.chargeMaximaleDeLUltime);
            PoserLHorloge(TEMPS_VISE + r.chargeMaximaleDeLUltime);
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.True);
            Assert.That(gestes[gestes.Count - 1].SurLeTemps, Is.True);
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(0));
        }

        // Tombé, le héros ne lance ni spéciale ni ultime.
        [Test]
        public void TombeLeHerosNeLanceNiSpecialeNiUltime([Values] bool squelette)
        {
            PoserLaScene(squelette);
            GestesJustes(r.chargeMaximaleDeLUltime);
            controle.Recevoir(r.pointsDeVie);
            Assert.That(controle.Commander(ActionDuHeros.Speciale), Is.False);
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.False);
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(r.chargeMaximaleDeLUltime), "l'ultime refusé s'est vidé");
        }
    }
}
