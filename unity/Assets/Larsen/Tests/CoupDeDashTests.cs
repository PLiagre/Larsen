using NUnit.Framework;
using UnityEngine;

namespace Larsen.Tests
{
    // Le coup de dash, sur l'automate sans scène : l'attaque pressée pendant le dash (qu'elle coupe) ou dans la fenêtre qui
    // suit sa fin devient le coup de dash, avec les chiffres de `coupDeDash` ; passé la fenêtre, c'est le premier coup de
    // la suite ; après le coup de dash, la suite repart du premier coup. Le coup de dash part dans le regard du dash quand
    // le stick est lâché, et y avance de son avancée. Tous les chiffres de jeu viennent des réglages livrés.
    public class CoupDeDashTests
    {
        const float TOLERANCE = 1e-4f;

        ReglagesDuHeros r;

        [SetUp]
        public void Preparer() => r = HerosTests.ReglageLivre();

        [TearDown]
        public void Ranger() => Object.DestroyImmediate(r);

        // Le coup parti est le coup de dash, avec chacun de ses chiffres.
        void EstLeCoupDeDash(AttaqueDuHeros a, string quand)
        {
            var c = r.coupDeDash;
            Assert.That(a.duDash, Is.True, quand + ", l'attaque n'est pas le coup de dash");
            Assert.That(a.genre, Is.Null);
            Assert.That(a.elan, Is.EqualTo(c.elan), quand + " : l'élan");
            Assert.That(a.coup, Is.EqualTo(c.coup), quand + " : le coup");
            Assert.That(a.recuperation, Is.EqualTo(c.recuperation), quand + " : la récupération");
            Assert.That(a.portee, Is.EqualTo(c.portee), quand + " : la portée");
            Assert.That(a.demiAngle, Is.EqualTo(c.demiAngle), quand + " : le demi-angle");
            Assert.That(a.degats, Is.EqualTo(c.degats), quand + " : les dégâts");
            Assert.That(a.avancee, Is.EqualTo(r.AvanceeBornee(c.avancee)), quand + " : l'avancée");
            Assert.That(a.impact.force, Is.EqualTo(c.impact.force), quand + " : la force");
        }

        // Un héros dont le dash vers +x vient de finir : il est libre, la fenêtre du coup de dash s'ouvre.
        Heros ApresUnDash()
        {
            var h = new Heros(r);
            h.Diriger(Vector2.right);
            Assert.That(h.Presser(ActionDuHeros.Dash), Is.True);
            h.Diriger(Vector2.zero);
            h.Avancer(r.dureeDuDash);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre), "le dash ne finit pas dans sa durée");
            return h;
        }

        // Rouge d'abord : l'attaque pressée au milieu du dash le coupe et devient le coup de dash.
        [Test]
        public void UneAttaquePendantLeDashDevientLeCoupDeDash()
        {
            Assert.That(r.coupDeDash.degats, Is.Not.EqualTo(r.suiteDeLAttaque[0].degats), "le coup de dash a les dégâts du premier coup : le test ne les distingue pas");
            var h = new Heros(r);
            h.Diriger(Vector2.right);
            Assert.That(h.Presser(ActionDuHeros.Dash), Is.True);
            h.Avancer(r.dureeDuDash / 2);
            Assert.That(h.Arme.duDash, Is.True, "pendant le dash, la pression suivante ne lancerait pas le coup de dash");
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Elan), "le coup de dash ne part pas à la pression");
            EstLeCoupDeDash(h.AttaqueEnCours, "pendant le dash");
        }

        // Rouge d'abord : dans la fenêtre qui suit la fin du dash, l'attaque devient encore le coup de dash ; passé la
        // fenêtre, c'est le premier coup de la suite.
        [Test]
        public void DansLaFenetreApresLeDashLAttaqueDevientLeCoupDeDashPuisLePremierCoup()
        {
            Assert.That(r.fenetreDuCoupDeDash, Is.GreaterThan(0), "le coup de dash n'a pas de fenêtre : le test ne prouve rien");
            var dedans = ApresUnDash();
            dedans.Avancer(r.fenetreDuCoupDeDash * 0.9f);
            Assert.That(dedans.Presser(ActionDuHeros.Attaque), Is.True);
            EstLeCoupDeDash(dedans.AttaqueEnCours, "dans la fenêtre après le dash");

            var dehors = ApresUnDash();
            dehors.Avancer(r.fenetreDuCoupDeDash * 1.1f);
            Assert.That(dehors.Presser(ActionDuHeros.Attaque), Is.True);
            Assert.That(dehors.AttaqueEnCours.duDash, Is.False, "passé la fenêtre, l'attaque est encore le coup de dash");
            Assert.That(dehors.AttaqueEnCours.rang, Is.EqualTo(0), "passé la fenêtre, l'attaque n'est pas le premier coup");
        }

        // Après le coup de dash, la suite repart du premier coup : pendant sa récupération comme après elle.
        [Test]
        public void ApresLeCoupDeDashLaSuiteRepartDuPremierCoup()
        {
            var h = ApresUnDash();
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            var c = h.AttaqueEnCours;
            Assert.That(c.duDash, Is.True);
            h.Avancer(c.elan + c.coup + c.recuperation / 2);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Recuperation));
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True, "l'attaque ne part pas de la récupération du coup de dash");
            Assert.That(h.AttaqueEnCours.duDash, Is.False, "le coup de dash s'enchaîne sur lui-même");
            Assert.That(h.AttaqueEnCours.rang, Is.EqualTo(0), "après le coup de dash, la suite ne repart pas du premier coup");

            var apres = ApresUnDash();
            Assert.That(apres.Presser(ActionDuHeros.Attaque), Is.True);
            var d = apres.AttaqueEnCours;
            apres.Avancer(d.elan + d.coup + d.recuperation + TOLERANCE);
            Assert.That(apres.Etat, Is.EqualTo(EtatDuHeros.Libre));
            Assert.That(apres.Presser(ActionDuHeros.Attaque), Is.True);
            Assert.That(apres.AttaqueEnCours.duDash, Is.False);
            Assert.That(apres.AttaqueEnCours.rang, Is.EqualTo(0), "après la fin du coup de dash, la suite ne repart pas du premier coup");
        }

        // Le stick lâché, le coup de dash part dans le regard du dash, y avance de son avancée pendant son élan, et passe
        // par son coup et sa récupération à ses durées.
        [Test]
        public void LeCoupDeDashAvanceDansLeRegardDuDashASesDurees()
        {
            var h = ApresUnDash();
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            var c = h.AttaqueEnCours;
            Assert.That(h.Regard, Is.EqualTo(Vector2.right), "le coup de dash ne part pas dans le regard du dash");
            Vector2 elan = h.Avancer(c.elan * 0.99f);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Elan));
            elan += h.Avancer(c.elan * 0.02f);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Coup));
            Assert.That(elan.x, Is.EqualTo(c.avancee).Within(TOLERANCE), "le coup de dash n'avance pas de son avancée");
            Assert.That(elan.y, Is.EqualTo(0).Within(1e-6));
            h.Avancer(c.coup);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Recuperation));
            h.Avancer(c.recuperation);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
        }

        // Une parade ou une spéciale pressée dans la fenêtre la ferme : l'attaque qui suit leur fin n'est pas un coup de
        // dash.
        [TestCase(ActionDuHeros.Parade)]
        [TestCase(ActionDuHeros.Speciale)]
        public void UnAutreGesteFermeLaFenetreDuCoupDeDash(ActionDuHeros geste)
        {
            var h = ApresUnDash();
            Assert.That(h.Presser(geste), Is.True);
            for (int i = 0; i < 1000 && h.Etat != EtatDuHeros.Libre; i++) h.Avancer(TOLERANCE * 10);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre), geste + " ne rend pas la main");
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            Assert.That(h.AttaqueEnCours.duDash, Is.False, "après " + geste + ", l'attaque est encore le coup de dash");
        }
    }
}
