using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les poses des corps, sans scène ni image : ce que l'habit fait de chaque geste, lu sur l'automate du héros ou sur
    // l'annonce d'un ennemi à l'horloge audio, et la borne qui l'empêche de déborder de son corps.
    //   - La pose nulle est le repos ; chaque geste livré, à son plein, s'en écarte, et tient sous le débord maximal.
    //   - L'annonce de chaque type du catalogue et de chaque boss va de 0 au début à son plein à l'échantillon même de la frappe,
    //     puis se détend ; le recul du tireur part à l'échantillon du départ de son tir. Le relevé compte ses annonces : un
    //     relevé vide échoue.
    //   - Une pose démesurée déborde (le rouge), et la borne la ramène sous le plafond sans la réduire au repos.
    public class PosesDuCorpsTests
    {
        public const string CHEMIN_DES_CORPS = "Assets/Larsen/Corps/Resources/ReglagesDesCorps.asset";
        const int FREQUENCE = 48000;
        const double TEMPO = 120;
        // Le corps du héros de l'arène : son CharacterController.
        const float HAUTEUR_DU_HEROS = 2f;
        const float RAYON_DU_HEROS = 0.5f;
        // Sous cet écart, un habit est au repos ; au-dessus de l'autre, il s'en est écarté.
        const float AU_REPOS_M = 1e-4f;
        const float ECARTE_M = 0.01f;
        // Deux poses sont les mêmes à ce millième de mètre ou de degré près.
        const float MEME_POSE = 1e-3f;
        // Le temps du morceau au milieu duquel chaque ennemi décide son attaque.
        const double TEMPS_DE_LA_DECISION = 8.3;

        readonly List<Object> aDetruire = new List<Object>();

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
        }

        public static ReglagesDesCorps CorpsLivres()
        {
            var corps = AssetDatabase.LoadAssetAtPath<ReglagesDesCorps>(CHEMIN_DES_CORPS);
            Assert.That(corps, Is.Not.Null, "les réglages des corps ne sont pas à " + CHEMIN_DES_CORPS);
            return corps;
        }

        // Une copie des réglages livrés : un test qui la change ne touche pas à l'asset.
        ReglagesDesCorps Copie()
        {
            var copie = Object.Instantiate(CorpsLivres());
            aDetruire.Add(copie);
            return copie;
        }

        static float Difference(PoseDuCorps a, PoseDuCorps b) => new[]
        {
            Mathf.Abs(a.avancee - b.avancee), Mathf.Abs(a.elevation - b.elevation), Mathf.Abs(a.inclinaison - b.inclinaison),
            Mathf.Abs(a.roulis - b.roulis), Mathf.Abs(a.rotation - b.rotation), Mathf.Abs(a.ecrasement - b.ecrasement),
        }.Max();

        static void EstLaMeme(PoseDuCorps vue, PoseDuCorps attendue, string quoi) =>
            Assert.That(Difference(vue, attendue), Is.LessThan(MEME_POSE), quoi);

        static void EstAuRepos(PoseDuCorps pose, float hauteur, float rayon, string quoi) =>
            Assert.That(PoseDuCorps.Ecart(pose, hauteur, rayon), Is.LessThan(AU_REPOS_M), quoi + " : l'habit n'est pas au repos");

        static void SEcarte(PoseDuCorps pose, float hauteur, float rayon, string quoi) =>
            Assert.That(PoseDuCorps.Ecart(pose, hauteur, rayon), Is.GreaterThan(ECARTE_M), quoi + " : l'habit ne quitte pas son repos");

        // Les corps des types du catalogue livré et de ses boss, par nom : leur hauteur et leur rayon.
        static Dictionary<string, (float hauteur, float rayon)> CorpsDuCatalogue()
        {
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            var corps = TroisEnnemisTests.TYPES.ToDictionary(t => t, t =>
            {
                var r = catalogue.Trouver(t);
                return (r.hauteurDuCorps, r.rayonDuCorps);
            });
            foreach (var b in catalogue.TousLesBoss()) corps.Add(b.type, (b.hauteurDuCorps, b.rayonDuCorps));
            return corps;
        }

        static GestesDUnEnnemi Gestes(ReglagesDesCorps corps, string type)
        {
            Assert.That(corps.Trouver(type, out var gestes), Is.True, "le type « " + type + " » n'a pas de gestes");
            return gestes;
        }

        [Test]
        public void LesReglagesLivresSontCompletsEtRangesOuLeJeuLesLit()
        {
            var corps = CorpsLivres();
            Assert.That(corps.Fautes(TroisEnnemisTests.CatalogueLivre()), Is.Empty);
            Assert.That(ReglagesDesCorps.Livres(), Is.SameAs(corps), "le jeu ne lit pas les réglages livrés dans Resources");
        }

        [Test]
        public void DesReglagesIncompletsSontDits()
        {
            var corps = Copie();
            corps.attaque.pleine = PoseDuCorps.Repos;
            corps.ennemis = corps.ennemis.Where(g => g.type != "tireur").ToArray();
            corps.debordMaximal = 0;
            var fautes = corps.Fautes(TroisEnnemisTests.CatalogueLivre());
            Assert.That(fautes, Has.Some.Contains("« attaque »"));
            Assert.That(fautes, Has.Some.Contains("« tireur » n'a pas de gestes"));
            Assert.That(fautes, Has.Some.Contains("débord maximal"));
        }

        [Test]
        public void LaPoseNulleEstLeRepos()
        {
            EstAuRepos(PoseDuCorps.Repos, HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "la pose nulle");
            Assert.That(PoseDuCorps.Debord(PoseDuCorps.Repos, HAUTEUR_DU_HEROS, RAYON_DU_HEROS), Is.LessThan(AU_REPOS_M));
            foreach (var (nom, geste) in CorpsLivres().GestesDuHeros())
                EstAuRepos(geste.pleine * 0, HAUTEUR_DU_HEROS, RAYON_DU_HEROS, nom + " à sa part nulle");
            var point = new Vector3(0.3f, 1.2f, -0.4f);
            Assert.That(Vector3.Distance(PoseDuCorps.Repos.Appliquer(point), point), Is.LessThan(AU_REPOS_M));
        }

        [Test]
        public void ChaqueGestePleinSEcarteDuReposEtTientSousLeDebordMaximal()
        {
            var corps = CorpsLivres();
            int gestes = 0;
            foreach (var (nom, geste) in corps.GestesDuHeros())
            {
                SEcarte(geste.pleine, HAUTEUR_DU_HEROS, RAYON_DU_HEROS, nom);
                Assert.That(PoseDuCorps.Debord(geste.pleine, HAUTEUR_DU_HEROS, RAYON_DU_HEROS), Is.LessThanOrEqualTo(corps.debordMaximal), nom + " déborde : la borne le rognerait");
                gestes++;
            }
            // La masse joue aussi l'opposé de son plein : le héros dressé pendant l'élan.
            Assert.That(PoseDuCorps.Debord(corps.masse.pleine * -1, HAUTEUR_DU_HEROS, RAYON_DU_HEROS), Is.LessThanOrEqualTo(corps.debordMaximal), "la masse dressée déborde : la borne la rognerait");
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            foreach (var paire in CorpsDuCatalogue())
            {
                var (h, r) = paire.Value;
                var g = Gestes(corps, paire.Key);
                SEcarte(g.armee, h, r, paire.Key + " armé");
                SEcarte(g.vacillement, h, r, paire.Key + " qui vacille");
                var reglages = catalogue.Trouver(paire.Key);
                bool tire = reglages != null && reglages.avanceDuDepart > 0;
                if (tire) SEcarte(g.recul, h, r, paire.Key + " au recul");
                var pleine = g.armee + (tire ? g.recul : PoseDuCorps.Repos);
                foreach (var (quoi, pose) in new[] { ("armé", pleine), ("qui vacille", g.vacillement), ("qui vacille de l'autre côté", g.vacillement * -1) })
                    Assert.That(PoseDuCorps.Debord(pose, h, r), Is.LessThanOrEqualTo(corps.debordMaximal), paire.Key + " " + quoi + " déborde : la borne le rognerait");
                gestes++;
            }
            Assert.That(catalogue.autresBoss, Is.Not.Null.And.Not.Empty, "aucun boss d'un autre lieu au catalogue : le contrôle ne prouve rien");
            Assert.That(gestes, Is.EqualTo(corps.GestesDuHeros().Count() + TroisEnnemisTests.TYPES.Length + catalogue.TousLesBoss().Count), "des gestes manquent au relevé");
        }

        // La chute d'un ennemi bascule vers le sens du coup, vu de son corps : droit devant, c'est la pose du réglage ; d'un
        // coup de face, en arrière ; d'un coup par sa gauche, sur sa droite. Elle tient sous le débord maximal pour chaque
        // type du catalogue, dans huit sens, et ne bouge pas à sa part nulle.
        [Test]
        public void LaChuteDUnEnnemiBasculeVersLeSensDuCoupEtTientSousLeDebordMaximal()
        {
            var corps = CorpsLivres();
            var chute = corps.chuteDeLEnnemi;
            Assert.That(chute.inclinaison, Is.GreaterThan(0), "la chute livrée ne penche pas en avant : le test ne prouve rien");
            Assert.That(corps.tempsDeLaChuteDeLEnnemi, Is.GreaterThan(0), "la chute livrée n'a pas de durée");
            EstLaMeme(PoseDuCorps.ChuteVers(chute, Vector2.up, 1), chute, "droit devant, la chute n'est pas celle du réglage");
            Assert.That(PoseDuCorps.ChuteVers(chute, Vector2.down, 1).inclinaison, Is.LessThan(0), "un coup de face ne le fait pas tomber en arrière");
            Assert.That(PoseDuCorps.ChuteVers(chute, Vector2.right, 1).roulis, Is.LessThan(0), "un coup par sa gauche ne le fait pas tomber sur sa droite");
            Assert.That(PoseDuCorps.ChuteVers(chute, Vector2.left, 1).roulis, Is.GreaterThan(0), "un coup par sa droite ne le fait pas tomber sur sa gauche");
            EstLaMeme(PoseDuCorps.ChuteVers(chute, Vector2.zero, 1), PoseDuCorps.ChuteVers(chute, Vector2.down, 1), "sans sens, il ne tombe pas en arrière");
            EstAuRepos(PoseDuCorps.ChuteVers(chute, Vector2.right, 0), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "la chute à sa part nulle");

            var catalogue = TroisEnnemisTests.CatalogueLivre();
            int vus = 0;
            foreach (var type in TroisEnnemisTests.TYPES)
            {
                var r = catalogue.Trouver(type);
                for (int i = 0; i < 8; i++)
                {
                    float angle = i * Mathf.PI / 4;
                    string quoi = type + " tombé vers " + (i * 45) + "°";
                    var pose = PoseDuCorps.ChuteVers(chute, new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)), 1);
                    SEcarte(pose, r.hauteurDuCorps, r.rayonDuCorps, quoi);
                    Assert.That(PoseDuCorps.Debord(pose, r.hauteurDuCorps, r.rayonDuCorps), Is.LessThanOrEqualTo(corps.debordMaximal), quoi + " déborde : la borne le rognerait");
                    vus++;
                }
            }
            Assert.That(vus, Is.EqualTo(8 * TroisEnnemisTests.TYPES.Length), "des sens manquent au relevé");
        }

        // L'attaque, la spéciale et l'ultime : la pose monte pendant l'élan, est pleine au coup, et revient au repos au bout
        // de la récupération.
        [Test]
        public void LesCoupsDuHerosMontentTiennentPuisRendentLeRepos()
        {
            var heros = HerosTests.ReglageLivre();
            aDetruire.Add(heros);
            var corps = CorpsLivres();
            var premier = AttaqueDuHeros.DeLaSuite(heros, 0);
            var coups = new[]
            {
                ("attaque", corps.attaque, EtatDuHeros.Elan, EtatDuHeros.Coup, EtatDuHeros.Recuperation, premier.elan, premier.coup, premier.recuperation),
                ("spéciale", corps.speciale, EtatDuHeros.ElanDeLaSpeciale, EtatDuHeros.CoupDeLaSpeciale, EtatDuHeros.RecuperationDeLaSpeciale, heros.dureeDeLElanDeLaSpeciale, heros.dureeDuCoupDeLaSpeciale, heros.dureeDeLaRecuperationDeLaSpeciale),
                ("ultime", corps.ultime, EtatDuHeros.ElanDeLUltime, EtatDuHeros.CoupDeLUltime, EtatDuHeros.RecuperationDeLUltime, heros.dureeDeLElanDeLUltime, heros.dureeDuCoupDeLUltime, heros.dureeDeLaRecuperationDeLUltime),
            };
            foreach (var (nom, geste, elan, coup, recuperation, dureeDeLElanDuGeste, dureeDuCoupDuGeste, dureeDeLaRecuperationDuGeste) in coups)
            {
                float auCoup = PoseDuCorps.Montee(dureeDeLElanDuGeste, geste.duree);
                SEcarte(PoseDuCorps.DuHeros(elan, dureeDeLElanDuGeste / 2, heros, corps), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, nom + " à mi-élan");
                EstLaMeme(PoseDuCorps.DuHeros(coup, 0, heros, corps), geste.pleine * auCoup, nom + " : la pose du coup n'est pas celle de la fin de l'élan");
                EstLaMeme(PoseDuCorps.DuHeros(recuperation, 0, heros, corps), geste.pleine * PoseDuCorps.Montee(dureeDeLElanDuGeste + dureeDuCoupDuGeste, geste.duree), nom + " : la récupération ne part pas de la pose du coup");
                SEcarte(PoseDuCorps.DuHeros(recuperation, dureeDeLaRecuperationDuGeste / 2, heros, corps), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, nom + " à mi-récupération");
                EstAuRepos(PoseDuCorps.DuHeros(recuperation, dureeDeLaRecuperationDuGeste, heros, corps), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, nom + " au bout de sa récupération");
            }
            EstAuRepos(PoseDuCorps.DuHeros(EtatDuHeros.Libre, 1, heros, corps), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "le héros libre");
        }

        // L'estoc suit la loi de l'attaque, aux durées de son genre : sa pose monte pendant l'élan, est pleine au coup, et
        // revient au repos au bout de la récupération. C'est le geste `estoc`, pas celui de l'attaque sans arme. L'estoc
        // est gelé hors du build : son genre se lit dans le fichier d'objets à genres gardé (`ObjetsAGenres.txt`).
        [Test]
        public void LEstocSeFendLoinMonteTientPuisRevient()
        {
            var heros = HerosTests.ReglageLivre();
            aDetruire.Add(heros);
            var corps = CorpsLivres();
            var a = AttaqueDuHeros.De(heros, ArmesDuHerosTests.GenreGarde("estoc"));
            var geste = corps.estoc;
            Assert.That(PoseDuCorps.GesteDeLEtat(EtatDuHeros.Elan, corps, a), Is.EqualTo(geste), "l'estoc ne prend pas son geste");
            Assert.That(geste.pleine.avancee, Is.GreaterThan(corps.attaque.pleine.avancee), "l'estoc ne se fend pas plus loin que l'attaque sans arme");
            SEcarte(PoseDuCorps.DuHeros(EtatDuHeros.Elan, a.elan / 2, heros, corps, a), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "l'estoc à mi-élan");
            float auCoup = PoseDuCorps.Montee(a.elan, geste.duree);
            Assert.That(auCoup, Is.EqualTo(1).Within(1e-4f), "l'estoc n'est pas plein quand son coup part : sa montée dure plus que son élan");
            EstLaMeme(PoseDuCorps.DuHeros(EtatDuHeros.Coup, a.coup / 2, heros, corps, a), geste.pleine, "l'estoc n'est pas plein pendant son coup");
            EstLaMeme(PoseDuCorps.DuHeros(EtatDuHeros.Recuperation, 0, heros, corps, a), geste.pleine, "la récupération de l'estoc ne part pas de son coup");
            SEcarte(PoseDuCorps.DuHeros(EtatDuHeros.Recuperation, a.recuperation / 2, heros, corps, a), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "l'estoc à mi-récupération");
            EstAuRepos(PoseDuCorps.DuHeros(EtatDuHeros.Recuperation, a.recuperation, heros, corps, a), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "l'estoc au bout de sa récupération");
            // Sa récupération dure la sienne, pas celle du réglage : à la fin de la récupération sans arme, il est déjà au repos.
            Assert.That(a.recuperation, Is.LessThan(AttaqueDuHeros.DeLaSuite(heros, 0).recuperation), "l'estoc récupère aussi longtemps que l'attaque sans arme : le contrôle ne prouve rien");
        }

        // La masse se dresse puis s'abat : à la fin de son élan, l'opposé de son plein (il recule, monte, se cambre et s'étire) ;
        // pendant son coup, il passe de là au plein (il s'abat) ; au bout de sa récupération, le repos. La masse est gelée
        // hors du build : son genre se lit dans le fichier d'objets à genres gardé (`ObjetsAGenres.txt`).
        [Test]
        public void LaMasseSeDresseALaFinDeSonElanPuisSAbatPendantSonCoup()
        {
            var heros = HerosTests.ReglageLivre();
            aDetruire.Add(heros);
            var corps = CorpsLivres();
            var a = AttaqueDuHeros.De(heros, ArmesDuHerosTests.GenreGarde("masse"));
            var geste = corps.masse;
            Assert.That(PoseDuCorps.GesteDeLEtat(EtatDuHeros.Coup, corps, a), Is.EqualTo(geste), "la masse ne prend pas son geste");

            var dresse = PoseDuCorps.DuHeros(EtatDuHeros.Elan, a.elan, heros, corps, a);
            var debutDuCoup = PoseDuCorps.DuHeros(EtatDuHeros.Coup, 0, heros, corps, a);
            var abattu = PoseDuCorps.DuHeros(EtatDuHeros.Recuperation, 0, heros, corps, a);
            float partDressee = PoseDuCorps.Montee(a.elan, geste.duree);
            Assert.That(partDressee, Is.EqualTo(1).Within(1e-4f), "la masse n'est pas dressée à la fin de son élan : sa montée dure plus que son élan");
            EstLaMeme(dresse, geste.pleine * -1, "la masse n'est pas à l'opposé de son plein à la fin de son élan");
            EstLaMeme(debutDuCoup, dresse, "le coup de la masse ne part pas de sa pose dressée");
            Assert.That(dresse.elevation, Is.GreaterThan(0), "la masse dressée ne monte pas");
            Assert.That(dresse.inclinaison, Is.LessThan(0), "la masse dressée ne se cambre pas en arrière");
            Assert.That(dresse.ecrasement, Is.LessThan(0), "la masse dressée ne s'étire pas");
            SEcarte(dresse, HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "la masse dressée");
            SEcarte(PoseDuCorps.DuHeros(EtatDuHeros.Elan, a.elan / 2, heros, corps, a), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "la masse à mi-élan");

            EstLaMeme(abattu, geste.pleine, "la masse n'est pas abattue à la fin de son coup");
            Assert.That(abattu.inclinaison, Is.GreaterThan(0), "la masse abattue ne penche pas en avant");
            EstAuRepos(PoseDuCorps.DuHeros(EtatDuHeros.Coup, a.coup / 2, heros, corps, a), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "la masse à mi-coup, entre dressé et abattu");
            SEcarte(PoseDuCorps.DuHeros(EtatDuHeros.Recuperation, a.recuperation / 2, heros, corps, a), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "la masse à mi-récupération");
            EstAuRepos(PoseDuCorps.DuHeros(EtatDuHeros.Recuperation, a.recuperation, heros, corps, a), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "la masse au bout de sa récupération");

            // Dressée comme abattue, elle passe la borne sans être rognée.
            foreach (var (quoi, pose) in new[] { ("dressée", dresse), ("abattue", abattu) })
                EstLaMeme(corps.Borner(pose, HAUTEUR_DU_HEROS, RAYON_DU_HEROS), pose, "la masse " + quoi + " est rognée par la borne");
        }

        // Un genre sans geste prend celui de l'attaque sans arme, et les réglages le disent en faute devant un butin qui le
        // déclare ; le fichier d'objets à genres gardé n'a aucun genre sans geste.
        [Test]
        public void UnGenreSansGesteJoueLAttaqueEtEstUneFaute()
        {
            var corps = CorpsLivres();
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            Assert.That(corps.Fautes(catalogue, Butin.Lire(ArmesDuHerosTests.TexteAGenres())), Is.Empty, "un genre du fichier d'objets à genres n'a pas de geste");
            var butin = Butin.Lire(ArmesDuHerosTests.TexteAGenres() + "\ngenre taille : elan 0.08 coup 0.1 recuperation 0.22 portee 1.8 demi-angle 60 degats 10 enchaine oui\n");
            var taille = butin.TrouverGenre("taille");
            Assert.That(taille, Is.Not.Null, "le genre d'essai n'est pas lu : le test ne prouve rien");
            Assert.That(corps.AUnGeste(taille), Is.False);
            Assert.That(corps.GesteDeLAttaque(taille), Is.EqualTo(corps.attaque), "un genre sans geste ne prend pas celui de l'attaque");
            Assert.That(corps.GesteDeLAttaque(null), Is.EqualTo(corps.attaque), "sans arme, l'attaque ne prend pas son geste");
            Assert.That(corps.Fautes(catalogue, butin), Has.Some.Contains("« taille »"), "un genre sans geste n'est pas vu");
        }

        [Test]
        public void LeDashPlongeEtRessortLaParadeSeCaleEtSeRelache()
        {
            var heros = HerosTests.ReglageLivre();
            aDetruire.Add(heros);
            var corps = CorpsLivres();
            Assert.That(corps.dash.duree + corps.dash.duree, Is.LessThan(heros.dureeDuDash), "le dash livré n'a pas le temps d'atteindre son plein");
            EstLaMeme(PoseDuCorps.DuHeros(EtatDuHeros.Dash, heros.dureeDuDash / 2, heros, corps), corps.dash.pleine, "le dash n'est pas plein à mi-course");
            EstAuRepos(PoseDuCorps.DuHeros(EtatDuHeros.Dash, heros.dureeDuDash, heros, corps), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "le dash à sa fin");

            Assert.That(corps.parade.duree, Is.LessThan(heros.dureeDeLaParade), "la parade livrée n'a pas le temps d'atteindre son plein");
            EstLaMeme(PoseDuCorps.DuHeros(EtatDuHeros.Parade, corps.parade.duree, heros, corps), corps.parade.pleine, "la parade n'est pas calée");
            EstLaMeme(PoseDuCorps.DuHeros(EtatDuHeros.RecuperationDeLaParade, 0, heros, corps), corps.parade.pleine, "la récupération ne part pas de la garde");
            EstAuRepos(PoseDuCorps.DuHeros(EtatDuHeros.RecuperationDeLaParade, heros.dureeDeLaRecuperationDeLaParade, heros, corps), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "la parade relâchée");
        }

        [Test]
        public void LeCoupRecuEstUneBosseEtLaChuteReste()
        {
            var corps = CorpsLivres();
            float recu = corps.coupRecu.duree;
            EstAuRepos(PoseDuCorps.CoupRecu(0, corps), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "le coup reçu à l'instant du coup");
            EstLaMeme(PoseDuCorps.CoupRecu(recu / 2, corps), corps.coupRecu.pleine, "le recul n'est pas plein à mi-chemin");
            EstAuRepos(PoseDuCorps.CoupRecu(recu, corps), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "le recul à sa fin");
            EstAuRepos(PoseDuCorps.CoupRecu(recu * 3, corps), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "le recul bien après");

            float chute = corps.chute.duree;
            EstAuRepos(PoseDuCorps.Chute(0, corps), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "la chute à son instant");
            SEcarte(PoseDuCorps.Chute(chute / 2, corps), HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "la chute à mi-chemin");
            EstLaMeme(PoseDuCorps.Chute(chute, corps), corps.chute.pleine, "le héros n'est pas effondré au bout de sa chute");
            EstLaMeme(PoseDuCorps.Chute(chute * 10, corps), corps.chute.pleine, "le héros tombé se relève tout seul");
        }

        // Le premier échantillon dont l'instant atteint `instant`.
        static long Echantillon(Horloge h, double instant)
        {
            long s = Math.Max(0, (long)Math.Floor(instant * h.Frequence) - 1);
            while (h.Instant(s) < instant) s++;
            return s;
        }

        // Les annonces du relevé : une par type du catalogue, décidée au milieu d'un temps, et une par boss, posée comme le
        // combat du boss la pose.
        static List<(string type, AttaqueDeLEnnemi attaque)> Annonces(Horloge h, IEnumerable<string> types)
        {
            var annonces = new List<(string, AttaqueDeLEnnemi)>();
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            long decision = Echantillon(h, h.Carte.InstantDuTemps(0) + TEMPS_DE_LA_DECISION * 60 / TEMPO);
            foreach (var type in types)
            {
                if (catalogue.TrouverLeBoss(type) != null)
                {
                    Assert.That(AttaqueDeLEnnemi.Poser(h, 10, 14, 0, 0, FormeDeLaZone.Disque, Vector2.zero, Vector2.up, 1, 0, 0, out var duBoss), Is.True);
                    annonces.Add((type, duBoss));
                    continue;
                }
                Assert.That(AttaqueDeLEnnemi.Preparer(h, decision, catalogue.Trouver(type), 0, Vector2.zero, Vector2.up, out var attaque), Is.True, type + " ne décide aucune attaque");
                annonces.Add((type, attaque));
            }
            return annonces;
        }

        static IEnumerable<string> TousLesTypes() => TroisEnnemisTests.TYPES.Concat(TroisEnnemisTests.CatalogueLivre().TousLesBoss().Select(b => b.type));

        // Juge le relevé : à mi-annonce, la pose s'écarte du repos ; à l'échantillon de la frappe, elle est pleine, et pas
        // à celui d'avant ; elle se détend ensuite jusqu'au repos. Un relevé vide échoue.
        static void JugerLesAnnonces(Horloge h, ReglagesDesCorps corps, List<(string type, AttaqueDeLEnnemi attaque)> annonces)
        {
            Assert.That(annonces, Is.Not.Empty, "aucune annonce relevée : le contrôle ne prouve rien");
            var dimensions = CorpsDuCatalogue();
            foreach (var (type, a) in annonces)
            {
                var g = Gestes(corps, type);
                var (hauteur, rayon) = dimensions[type];
                double detente = PoseDuCorps.DureeDesTemps(h.Carte, a.Frappe, g.tempsDeDetente);
                Assert.That(detente, Is.GreaterThan(0), type + " : sa détente ne dure rien");
                var pleine = g.armee + (a.EstUnTir ? g.recul : PoseDuCorps.Repos);

                long debut = Echantillon(h, a.InstantDuDebut);
                Assert.That(PoseDuCorps.PartDeLAnnonce(a, h.Instant(debut - 1), detente), Is.EqualTo(0), type + " : la pose part avant l'annonce");
                double milieu = (a.InstantDuDebut + a.InstantDeLaFrappe) / 2;
                Assert.That(PoseDuCorps.PartDeLAnnonce(a, milieu, detente), Is.EqualTo(0.5f).Within(1e-3f), type + " : la pose n'est pas à moitié à mi-annonce");
                SEcarte(PoseDuCorps.DeLAnnonce(a, milieu, g, detente), hauteur, rayon, type + " à mi-annonce");

                long frappe = Echantillon(h, a.InstantDeLaFrappe);
                Assert.That(PoseDuCorps.PartDeLAnnonce(a, h.Instant(frappe), detente), Is.EqualTo(1).Within(1e-3f), type + " : la pose n'est pas pleine à l'échantillon de la frappe");
                EstLaMeme(PoseDuCorps.DeLAnnonce(a, h.Instant(frappe), g, detente), pleine, type + " : la pose de la frappe n'est pas la pose pleine");
                Assert.That(PoseDuCorps.PartDeLAnnonce(a, h.Instant(frappe - 1), detente), Is.LessThan(1), type + " : la pose est pleine avant la frappe");

                Assert.That(PoseDuCorps.PartDeLAnnonce(a, a.InstantDeLaFrappe + detente / 2, detente), Is.EqualTo(0.5f).Within(1e-3f), type + " : la détente n'est pas à moitié");
                long fin = Echantillon(h, a.InstantDeLaFrappe + detente);
                EstAuRepos(PoseDuCorps.DeLAnnonce(a, h.Instant(fin), g, detente), hauteur, rayon, type + " au bout de sa détente");
            }
        }

        [Test]
        public void LAnnonceVaDeRienAuPleinALEchantillonDeLaFrappePuisSeDetend()
        {
            var h = new Horloge(CarteDesTemps.ATempoConstant(TEMPO, 0), FREQUENCE);
            var annonces = Annonces(h, TousLesTypes());
            Assert.That(annonces.Select(a => a.type), Is.EquivalentTo(TousLesTypes()), "un type manque au relevé");
            JugerLesAnnonces(h, CorpsLivres(), annonces);
        }

        [Test]
        public void UnReleveSansAnnonceEchoue()
        {
            var h = new Horloge(CarteDesTemps.ATempoConstant(TEMPO, 0), FREQUENCE);
            Assert.Throws<AssertionException>(() => JugerLesAnnonces(h, CorpsLivres(), Annonces(h, Enumerable.Empty<string>())));
        }

        [Test]
        public void LeReculDuTireurPartALEchantillonDuDepartDeSonTir()
        {
            var h = new Horloge(CarteDesTemps.ATempoConstant(TEMPO, 0), FREQUENCE);
            var corps = CorpsLivres();
            var (_, a) = Annonces(h, new[] { "tireur" }).Single();
            Assert.That(a.EstUnTir, Is.True, "le tireur livré ne tire pas");
            var g = Gestes(corps, "tireur");
            double detente = PoseDuCorps.DureeDesTemps(h.Carte, a.Frappe, g.tempsDeDetente);
            long depart = Echantillon(h, a.InstantDuDepart);
            Assert.That(a.InstantDuDepart, Is.LessThan(a.InstantDeLaFrappe));
            foreach (var (s, recul) in new[] { (depart - 1, PoseDuCorps.Repos), (depart, g.recul) })
            {
                double instant = h.Instant(s);
                var armee = g.armee * PoseDuCorps.PartDeLAnnonce(a, instant, detente);
                var reculVu = PoseDuCorps.DeLAnnonce(a, instant, g, detente) + armee * -1;
                EstLaMeme(reculVu, recul, s < depart ? "le tireur recule avant son tir" : "le tireur ne recule pas quand son tir part");
            }
        }

        [Test]
        public void UnePoseDemesureeEstRameneeSousLeDebordMaximal()
        {
            var corps = CorpsLivres();
            var demesuree = new PoseDuCorps { avancee = 10, inclinaison = 80, roulis = 40, rotation = 30, ecrasement = 3 };
            Assert.That(PoseDuCorps.Debord(demesuree, HAUTEUR_DU_HEROS, RAYON_DU_HEROS), Is.GreaterThan(corps.debordMaximal), "la pose démesurée tient sans la borne : le contrôle ne prouve rien");
            var bornee = corps.Borner(demesuree, HAUTEUR_DU_HEROS, RAYON_DU_HEROS);
            Assert.That(PoseDuCorps.Debord(bornee, HAUTEUR_DU_HEROS, RAYON_DU_HEROS), Is.LessThanOrEqualTo(corps.debordMaximal));
            SEcarte(bornee, HAUTEUR_DU_HEROS, RAYON_DU_HEROS, "la pose bornée");
            float part = bornee.avancee / demesuree.avancee;
            Assert.That(part, Is.GreaterThan(0).And.LessThan(1));
            EstLaMeme(bornee, demesuree * part, "la borne change la forme du geste au lieu de le réduire");
            EstLaMeme(corps.Borner(corps.attaque.pleine, HAUTEUR_DU_HEROS, RAYON_DU_HEROS), corps.attaque.pleine, "la borne rogne une pose qui tient");
        }

        [Test]
        public void LeVacillementVaEtVientSurSaPeriode()
        {
            const double PERIODE = 0.5;
            var boss = TroisEnnemisTests.CatalogueLivre().TousLesBoss();
            Assert.That(boss, Is.Not.Empty, "le catalogue n'a aucun boss : le contrôle ne prouve rien");
            foreach (var b in boss)
            {
                var vacillement = Gestes(CorpsLivres(), b.type).vacillement;
                EstLaMeme(PoseDuCorps.Vaciller(vacillement, 0, PERIODE), PoseDuCorps.Repos, b.type + " : l'étourdi vacille avant d'être étourdi");
                EstLaMeme(PoseDuCorps.Vaciller(vacillement, PERIODE / 4, PERIODE), vacillement, b.type + " : le vacillement n'est pas plein au quart de sa période");
                EstLaMeme(PoseDuCorps.Vaciller(vacillement, PERIODE / 2, PERIODE), PoseDuCorps.Repos, b.type + " : le vacillement ne repasse pas par le repos");
                EstLaMeme(PoseDuCorps.Vaciller(vacillement, PERIODE * 3 / 4, PERIODE), vacillement * -1, b.type + " : le vacillement ne va pas de l'autre côté");
                EstLaMeme(PoseDuCorps.Vaciller(vacillement, PERIODE / 4, 0), PoseDuCorps.Repos, b.type + " : un vacillement sans période bouge");
            }
        }

        [Test]
        public void LaDureeDesTempsSeLitSurLaCarte()
        {
            var constante = CarteDesTemps.ATempoConstant(TEMPO, 0);
            Assert.That(PoseDuCorps.DureeDesTemps(constante, 5, 2), Is.EqualTo(2 * 60 / TEMPO).Within(1e-9));
            var liste = CarteDesTemps.ATempoVariable(TEMPO, 0, new[] { 0.0, 0.5, 1.25 });
            double dernier = liste.InstantDuTemps(2) - liste.InstantDuTemps(1);
            Assert.That(PoseDuCorps.DureeDesTemps(liste, 2, 1), Is.EqualTo(dernier).Within(1e-9), "au dernier temps d'une liste, la durée n'est pas celle de son dernier temps");
            Assert.That(PoseDuCorps.DureeDesTemps(liste, 7, 1), Is.EqualTo(dernier).Within(1e-9), "au-delà d'une liste, la durée n'est pas celle de son dernier temps");
            Assert.That(PoseDuCorps.DureeDesTemps(CarteDesTemps.ATempoVariable(TEMPO, 0, new[] { 0.0 }), 0, 1), Is.EqualTo(0), "une liste d'un temps a une durée");
        }
    }
}
