using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'attaque sans genre est une suite de coups, lue dans `ReglagesDuHeros.asset` :
    //   - sur l'automate, sans scène : les coups partent dans l'ordre, chacun à ses durées, sa portée, son demi-angle, ses
    //     dégâts, son avancée et sa force ; après le dernier, la suite repart du premier. Pendant l'élan, le héros avance
    //     de l'avancée du coup, ramenée sous son plafond ; pendant le coup, il est planté. Le coup suivant part de la
    //     récupération ou du délai qui la suit ; passé le délai, après un dash, une parade, une spéciale ou un ultime, la
    //     suite repart du premier coup. Un genre gelé garde son seul coup, sans avancée.
    //   - en scène, avec un vrai CharacterController : l'avancée s'arrête contre le corps d'un mannequin et contre un bord ;
    //     une suite entière hors du temps abat un pillard, deux coups ne l'abattent pas, ses dégâts lus dans l'asset du
    //     héros et sa vie dans `ReglagesDeLEnnemi.asset`.
    //   - une suite vide ou un coup non réglé sont refusés par les réglages, par l'automate et par le héros en scène.
    // Tous les chiffres de jeu viennent des réglages livrés ; les pas et les tolérances sont ceux du test.
    public class SuiteDeTroisCoupsTests
    {
        static readonly Vector3 AILLEURS = new Vector3(520, 1, 520);
        // Les pas d'un élan, assez fins pour qu'un pas ne saute pas un corps.
        const int PAS_PAR_ELAN = 12;
        const float TOLERANCE = 1e-4f;

        ReglagesDuHeros r;
        readonly List<Object> aDetruire = new List<Object>();

        [SetUp]
        public void Preparer() => r = HerosTests.ReglageLivre();

        [TearDown]
        public void Ranger()
        {
            for (int i = aDetruire.Count - 1; i >= 0; i--)
                if (aDetruire[i] != null) Object.DestroyImmediate(aDetruire[i]);
            aDetruire.Clear();
            Object.DestroyImmediate(r);
        }

        int Coups => r.suiteDeLAttaque.Length;

        // ------------------------------- l'automate

        // Le coup parti a, un à un, les chiffres du coup de rang `rang` de la donnée.
        static void EstLeCoup(AttaqueDuHeros a, ReglagesDuHeros r, int rang)
        {
            var c = r.suiteDeLAttaque[rang];
            string nom = "le coup " + (rang + 1);
            Assert.That(a.duDash, Is.False, nom + " est le coup de dash");
            Assert.That(a.genre, Is.Null, nom + " porte un genre");
            Assert.That(a.rang, Is.EqualTo(rang), "le coup parti n'est pas " + nom);
            Assert.That(a.elan, Is.EqualTo(c.elan), nom + " : l'élan");
            Assert.That(a.coup, Is.EqualTo(c.coup), nom + " : le coup");
            Assert.That(a.recuperation, Is.EqualTo(c.recuperation), nom + " : la récupération");
            Assert.That(a.portee, Is.EqualTo(c.portee), nom + " : la portée");
            Assert.That(a.demiAngle, Is.EqualTo(c.demiAngle), nom + " : le demi-angle");
            Assert.That(a.degats, Is.EqualTo(c.degats), nom + " : les dégâts");
            Assert.That(a.avancee, Is.EqualTo(r.AvanceeBornee(c.avancee)), nom + " : l'avancée");
            Assert.That(a.impact.force, Is.EqualTo(c.impact.force), nom + " : la force");
            Assert.That(a.enchaine, Is.True, nom + " n'enchaîne pas");
        }

        // Mène le coup en cours de `h` à travers son élan et son coup, en vérifiant leurs durées et le chemin de l'élan
        // (l'avancée dans `regard`), puis jusqu'au milieu de sa récupération.
        static void JouerLeCoup(Heros h, Vector2 regard, string nom)
        {
            var a = h.AttaqueEnCours;
            Vector2 elan = Vector2.zero;
            for (int i = 0; i < PAS_PAR_ELAN - 1; i++) elan += h.Avancer(a.elan / PAS_PAR_ELAN);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Elan), nom + " : l'élan finit avant sa durée");
            elan += h.Avancer(a.elan / PAS_PAR_ELAN * (1 + 0.01f));
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Coup), nom + " : l'élan dure plus que sa durée");
            Assert.That(Vector2.Dot(elan, regard), Is.EqualTo(a.avancee).Within(TOLERANCE), nom + " : le héros n'avance pas de l'avancée du coup pendant l'élan");
            Assert.That(Mathf.Abs(Vector2.Dot(elan, new Vector2(-regard.y, regard.x))), Is.LessThan(TOLERANCE), nom + " : l'avancée sort du regard");
            Assert.That(h.Avancer(a.coup * 0.97f), Is.EqualTo(Vector2.zero), nom + " : le héros bouge pendant le coup");
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Coup), nom + " : le coup finit avant sa durée");
            h.Avancer(a.coup * 0.04f + a.recuperation / 2);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Recuperation), nom + " : le coup ou la récupération n'ont pas leur durée");
        }

        // Rouge d'abord : les coups partent dans l'ordre de la donnée, chacun à ses chiffres, et après le dernier la suite
        // repart du premier. Une attaque qui rejouerait le même coup échoue dès le deuxième.
        [Test]
        public void LesCoupsPartentDansLOrdreChacunASesChiffres()
        {
            Assert.That(Coups, Is.EqualTo(3), "la suite livrée n'a pas trois coups");
            Assert.That(r.suiteDeLAttaque[Coups - 1].impact.force, Is.EqualTo(ForceDuCoup.CoupFort), "le dernier coup ne projette pas");
            for (int i = 0; i < Coups - 1; i++)
                Assert.That(r.suiteDeLAttaque[i].impact.force, Is.EqualTo(ForceDuCoup.Coup), "le coup " + (i + 1) + " ne repousse pas");

            var h = new Heros(r);
            int numero = h.NumeroDAttaque;
            for (int tour = 0; tour <= Coups; tour++)
            {
                int rang = tour % Coups;
                Assert.That(h.Arme.rang, Is.EqualTo(rang), "la pression suivante ne lancerait pas le coup " + (rang + 1));
                Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True, "le coup " + (rang + 1) + " est refusé");
                Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Elan), "le coup " + (rang + 1) + " ne part pas à la pression");
                Assert.That(h.NumeroDAttaque, Is.EqualTo(++numero), "le coup " + (rang + 1) + " n'est pas un nouveau coup");
                EstLeCoup(h.AttaqueEnCours, r, rang);
                Assert.That(h.RangDansLaSuite, Is.EqualTo(rang));
                JouerLeCoup(h, h.Regard, "le coup " + (rang + 1));
            }
        }

        // Une avancée réglée au-delà de son plafond est ramenée au plafond : le héros n'avance jamais plus.
        [Test]
        public void LAvanceeEstRameneeAuPlafond()
        {
            float plafond = r.avanceeMaximale;
            Assert.That(plafond, Is.GreaterThan(0));
            r.suiteDeLAttaque[0].avancee = plafond * 3;
            var h = new Heros(r);
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            Assert.That(h.AttaqueEnCours.avancee, Is.EqualTo(plafond), "l'avancée n'est pas ramenée au plafond");
            Vector2 elan = h.Avancer(h.AttaqueEnCours.elan);
            Assert.That(elan.magnitude, Is.EqualTo(plafond).Within(TOLERANCE), "le héros avance au-delà du plafond");
        }

        // Le héros libre après un coup de la suite : la récupération finie (ou abrégée par le stick, avec `stick`).
        Heros LibreApresLePremierCoup(bool stick)
        {
            var h = new Heros(r);
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            if (stick) h.Diriger(Vector2.right);
            var a = h.AttaqueEnCours;
            h.Avancer(a.elan + a.coup + (stick ? 0 : a.recuperation) + TOLERANCE);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros n'est pas libre après son coup");
            if (stick) h.Diriger(Vector2.zero);
            return h;
        }

        // Rouge d'abord : dans le délai qui suit la récupération (finie ou abrégée), l'attaque lance le coup suivant ;
        // passé le délai, le premier.
        [TestCase(false)]
        [TestCase(true)]
        public void LeCoupSuivantPartDansLeDelaiPuisLaSuiteRepartDuPremier(bool abregee)
        {
            Assert.That(r.delaiDeLaSuite, Is.GreaterThan(0), "la suite n'a pas de délai : le test ne prouve rien");
            var dedans = LibreApresLePremierCoup(abregee);
            dedans.Avancer(r.delaiDeLaSuite * 0.9f);
            Assert.That(dedans.Presser(ActionDuHeros.Attaque), Is.True);
            Assert.That(dedans.AttaqueEnCours.rang, Is.EqualTo(1), "dans le délai, l'attaque ne lance pas le deuxième coup");

            var dehors = LibreApresLePremierCoup(abregee);
            dehors.Avancer(r.delaiDeLaSuite * 1.1f);
            Assert.That(dehors.Presser(ActionDuHeros.Attaque), Is.True);
            Assert.That(dehors.AttaqueEnCours.rang, Is.EqualTo(0), "passé le délai, la suite ne repart pas du premier coup");
        }

        // Un dash, une parade, une spéciale ou un ultime pressés le héros libre, la suite ouverte, la referment : l'attaque
        // suivante est le premier coup, même quand le geste est fini avant le délai.
        [TestCase(ActionDuHeros.Dash)]
        [TestCase(ActionDuHeros.Parade)]
        [TestCase(ActionDuHeros.Speciale)]
        [TestCase(ActionDuHeros.Ultime)]
        public void UnAutreGesteRemetLaSuiteAuPremierCoup(ActionDuHeros geste)
        {
            var h = LibreApresLePremierCoup(false);
            Assert.That(h.Arme.rang, Is.EqualTo(1), "la suite n'est pas ouverte : le test ne prouve rien");
            if (geste == ActionDuHeros.Ultime)
                for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) h.Charger();
            Assert.That(h.Presser(geste), Is.True, geste + " est refusé");
            for (int i = 0; i < 1000 && h.Etat != EtatDuHeros.Libre; i++) h.Avancer(TOLERANCE * 10);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre), geste + " ne rend pas la main");
            // La fenêtre du coup de dash passe : seule la suite est jugée ici.
            h.Avancer(r.fenetreDuCoupDeDash + TOLERANCE);
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            Assert.That(h.AttaqueEnCours.duDash, Is.False);
            Assert.That(h.AttaqueEnCours.rang, Is.EqualTo(0), "après " + geste + ", la suite ne repart pas du premier coup");
        }

        // Un dash ou une parade qui coupe un coup de la suite la referment aussi.
        [TestCase(ActionDuHeros.Dash)]
        [TestCase(ActionDuHeros.Parade)]
        public void UnDashOuUneParadeQuiCoupeUnCoupRefermeLaSuite(ActionDuHeros coupure)
        {
            var h = new Heros(r);
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            h.Avancer(h.AttaqueEnCours.elan / 2);
            Assert.That(h.Presser(coupure), Is.True);
            for (int i = 0; i < 1000 && h.Etat != EtatDuHeros.Libre; i++) h.Avancer(TOLERANCE * 10);
            h.Avancer(r.fenetreDuCoupDeDash + TOLERANCE);
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            Assert.That(h.AttaqueEnCours.rang, Is.EqualTo(0), "après un coup coupé par " + coupure + ", la suite ne repart pas du premier coup");
        }

        // Un genre gelé garde son seul coup, sans avancée : chaque pression le rejoue, même pendant le dash.
        [Test]
        public void UnGenreGeleGardeSonSeulCoup()
        {
            var estoc = ArmesDuHerosTests.GenreGarde("estoc");
            var h = new Heros(r) { Genre = estoc };
            for (int tour = 0; tour < Coups + 1; tour++)
            {
                Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
                var a = h.AttaqueEnCours;
                Assert.That(a.genre, Is.SameAs(estoc), "le coup " + (tour + 1) + " n'est pas celui du genre");
                Assert.That(a.avancee, Is.EqualTo(0), "le coup du genre avance");
                Assert.That(h.Avancer(a.elan), Is.EqualTo(Vector2.zero), "le héros bouge pendant l'élan du genre");
                h.Avancer(a.coup + a.recuperation / 2);
            }
            Assert.That(h.Presser(ActionDuHeros.Dash), Is.True);
            h.Avancer(r.dureeDuDash / 2);
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            Assert.That(h.AttaqueEnCours.duDash, Is.False, "le genre devient un coup de dash");
            Assert.That(h.AttaqueEnCours.genre, Is.SameAs(estoc));
        }

        // ------------------------------- les réglages refusés

        // Rouge d'abord : une suite vide, un coup non réglé ou un coup de dash non réglé sont des fautes nommées ; l'automate
        // et le héros en scène les refusent. Les réglages livrés n'en ont aucune.
        [Test]
        public void UneSuiteVideOuUnCoupNonRegleEstRefuse()
        {
            Assert.That(r.Fautes(), Is.Empty, "les réglages livrés ont des fautes : le contrôle ne prouve rien");
            Assert.That(() => new Heros(r), Throws.Nothing);

            var vide = HerosTests.ReglageLivre();
            aDetruire.Add(vide);
            vide.suiteDeLAttaque = new CoupDeLaSuite[0];
            Assert.That(vide.Fautes(), Has.Some.Contain("vide"), "une suite vide n'est pas une faute");
            Assert.That(() => new Heros(vide), Throws.ArgumentException, "l'automate accepte une suite vide");
            var objet = new GameObject("Héros à la suite vide");
            aDetruire.Add(objet);
            var controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = vide;
            Assert.That(() => controle.Automate, Throws.ArgumentException, "le héros en scène accepte une suite vide");

            var sansDegats = HerosTests.ReglageLivre();
            aDetruire.Add(sansDegats);
            sansDegats.suiteDeLAttaque[1].degats = 0;
            Assert.That(sansDegats.Fautes(), Has.Some.Contain("coup 2"), "un coup sans dégâts n'est pas une faute nommée");

            var sansForce = HerosTests.ReglageLivre();
            aDetruire.Add(sansForce);
            sansForce.coupDeDash.impact.force = ForceDuCoup.SansForce;
            Assert.That(sansForce.Fautes(), Has.Some.Contain("coup de dash"), "un coup de dash sans force n'est pas une faute");

            var sansEclats = HerosTests.ReglageLivre();
            aDetruire.Add(sansEclats);
            sansEclats.suiteDeLAttaque[2].eclatsParCible = 0;
            Assert.That(sansEclats.Fautes(), Has.Some.Contain("coup 3"), "un coup sans éclats n'est pas une faute nommée");

            var sansLame = HerosTests.ReglageLivre();
            aDetruire.Add(sansLame);
            sansLame.suiteDeLAttaque[0].rayonDArriveeDeLaLame = 0;
            Assert.That(sansLame.Fautes(), Has.Some.Contain("coup 1"), "un coup sans traînée de lame n'est pas une faute nommée");

            var lameDeTrop = HerosTests.ReglageLivre();
            aDetruire.Add(lameDeTrop);
            lameDeTrop.coupDeDash.angleDeDepartDeLaLame += lameDeTrop.suiteDeLAttaque[2].angleDArriveeDeLaLame;
            Assert.That(lameDeTrop.coupDeDash.angleDeDepartDeLaLame, Is.GreaterThan(Mathf.PI * Mathf.Rad2Deg), "l'angle forgé reste dans le demi-tour : le test ne prouve rien");
            Assert.That(lameDeTrop.Fautes(), Has.Some.Contain("coup de dash"), "une traînée qui passe derrière le héros n'est pas une faute");
        }

        // ------------------------------- en scène

        ControleDuHeros PoserLeHeros()
        {
            var objet = new GameObject("Héros de la suite");
            aDetruire.Add(objet);
            var controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = r;
            controle.Placer(AILLEURS);
            Physics.SyncTransforms();
            return controle;
        }

        // Un mannequin dont le centre est à `devant` mètres du héros, vers +x.
        Mannequin PoserUnMannequin(ControleDuHeros controle, float devant)
        {
            var objet = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            aDetruire.Add(objet);
            objet.transform.position = controle.transform.position + Vector3.right * devant;
            var mannequin = objet.AddComponent<Mannequin>();
            Physics.SyncTransforms();
            return mannequin;
        }

        // Un bord haut et large dont la face tournée vers le héros est à `devant` mètres de son centre, vers +x.
        Collider PoserUnBord(ControleDuHeros controle, float devant)
        {
            var objet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            aDetruire.Add(objet);
            objet.transform.localScale = new Vector3(1, 2, 6);
            objet.transform.position = controle.transform.position + Vector3.right * (devant + objet.transform.localScale.x / 2);
            Physics.SyncTransforms();
            return objet.GetComponent<Collider>();
        }

        // Lance le premier coup vers +x et mène son élan par petits pas ; rend le plus grand pas fait.
        static float FrapperVersLaDroite(ControleDuHeros controle)
        {
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.right), Is.True);
            var a = controle.Automate.AttaqueEnCours;
            float plusGrand = 0;
            for (int i = 0; i < PAS_PAR_ELAN + 1 && controle.Automate.Etat == EtatDuHeros.Elan; i++)
            {
                float avant = controle.transform.position.x;
                controle.Avancer(a.elan / PAS_PAR_ELAN);
                plusGrand = Mathf.Max(plusGrand, controle.transform.position.x - avant);
            }
            Assert.That(controle.Automate.Etat, Is.Not.EqualTo(EtatDuHeros.Elan), "l'élan ne finit pas");
            return plusGrand;
        }

        // Rouge d'abord : sans rien devant, le héros fait toute l'avancée ; un mannequin plus près que l'avancée l'arrête
        // contre son corps.
        [Test]
        public void LAvanceeSArreteContreLeCorpsDUnMannequin()
        {
            var libre = PoserLeHeros();
            float depart = libre.transform.position.x;
            float avancee = AttaqueDuHeros.DeLaSuite(r, 0).avancee;
            Assert.That(FrapperVersLaDroite(libre), Is.GreaterThan(1e-3f), "le CharacterController n'a pas bougé : la preuve ne porte sur rien");
            Assert.That(libre.transform.position.x - depart, Is.EqualTo(avancee).Within(libre.Corps.skinWidth), "sans obstacle, le héros ne fait pas toute l'avancée");
            Object.DestroyImmediate(libre.gameObject);

            var controle = PoserLeHeros();
            float contact = controle.Corps.radius;
            var mannequin = PoserUnMannequin(controle, 0);
            contact += mannequin.Rayon;
            mannequin.transform.position = controle.transform.position + Vector3.right * (contact + avancee / 2);
            Physics.SyncTransforms();
            float pas = FrapperVersLaDroite(controle);
            float x = controle.transform.position.x;
            float peau = controle.Corps.skinWidth;
            float auContact = mannequin.transform.position.x - contact;
            Assert.That(x, Is.LessThanOrEqualTo(auContact + peau), "l'avancée a traversé le mannequin");
            Assert.That(x, Is.GreaterThanOrEqualTo(auContact - peau - pas), "l'avancée s'est arrêtée loin du mannequin");
        }

        // Un bord plus près que l'avancée l'arrête contre sa face.
        [Test]
        public void LAvanceeSArreteContreUnBord()
        {
            var controle = PoserLeHeros();
            float avancee = AttaqueDuHeros.DeLaSuite(r, 0).avancee;
            var bord = PoserUnBord(controle, controle.Corps.radius + avancee / 2);
            float face = bord.bounds.min.x;
            float pas = FrapperVersLaDroite(controle);
            float x = controle.transform.position.x;
            float peau = controle.Corps.skinWidth;
            Assert.That(x, Is.LessThanOrEqualTo(face - controle.Corps.radius + peau), "l'avancée a traversé le bord");
            Assert.That(x, Is.GreaterThanOrEqualTo(face - controle.Corps.radius - peau - pas), "l'avancée s'est arrêtée loin du bord");
        }

        // Rouge d'abord : une suite entière hors du temps abat un pillard, deux coups ne l'abattent pas. Ses dégâts sont
        // ceux de `ReglagesDuHeros.asset`, sa vie celle de `ReglagesDeLEnnemi.asset`, sans morceau qui juge les coups.
        [Test]
        public void UneSuiteEntiereHorsDuTempsAbatUnPillardDeuxCoupsNon()
        {
            var pillard = EnnemiTests.ReglageLivre();
            aDetruire.Add(pillard);
            Assert.That(pillard.nomALEcran, Is.EqualTo("le pillard"), "l'asset de l'ennemi n'est pas celui du pillard");
            float deux = 0;
            for (int i = 0; i < Coups - 1; i++) deux += r.suiteDeLAttaque[i].degats;
            float suite = deux + r.suiteDeLAttaque[Coups - 1].degats;
            Assert.That(deux, Is.LessThan(pillard.pointsDeVie), "les coups avant le dernier abattent déjà un pillard");
            Assert.That(suite, Is.GreaterThanOrEqualTo(pillard.pointsDeVie), "la suite entière n'abat pas un pillard");

            var controle = PoserLeHeros();
            var corps = new GameObject("Pillard d'essai");
            aDetruire.Add(corps);
            corps.AddComponent<MeshFilter>();
            corps.AddComponent<MeshRenderer>();
            var cible = corps.AddComponent<ControleDeLEnnemi>();
            cible.reglages = pillard;
            cible.heros = controle;
            cible.CorpsDeLEnnemi.enabled = false;
            cible.transform.position = controle.transform.position + Vector3.right * (AttaqueDuHeros.DeLaSuite(r, 0).portee * 0.8f);
            cible.CorpsDeLEnnemi.enabled = true;
            Physics.SyncTransforms();

            for (int rang = 0; rang < Coups; rang++)
            {
                Assert.That(cible.Touchable, Is.True, "le pillard est abattu avant le coup " + (rang + 1));
                int portes = controle.CoupsPortes;
                var vers = cible.transform.position - controle.transform.position;
                Assert.That(controle.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z)), Is.True, "le coup " + (rang + 1) + " est refusé");
                Assert.That(controle.Automate.AttaqueEnCours.rang, Is.EqualTo(rang), "la pression ne lance pas le coup " + (rang + 1));
                for (int i = 0; i < 1000 && controle.Automate.Etat != EtatDuHeros.Recuperation; i++) controle.Avancer(TOLERANCE * 10);
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Recuperation), "le coup " + (rang + 1) + " n'arrive pas à sa récupération");
                Assert.That(controle.CoupsPortes, Is.EqualTo(portes + 1), "le coup " + (rang + 1) + " ne touche pas le pillard");
                if (rang < Coups - 1) Assert.That(cible.Touchable, Is.True, (rang + 1) + " coups abattent le pillard");
            }
            Assert.That(cible.Touchable, Is.False, "la suite entière n'a pas abattu le pillard");
        }
    }
}
