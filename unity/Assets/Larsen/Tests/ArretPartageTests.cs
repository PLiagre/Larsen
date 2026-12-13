using System;
using System.Collections.Generic;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'arrêt sur image est partagé (« Un coup porté ») : le corps de chaque cible touchée se fige l'arrêt de la ligne du
    // coup, jamais l'horloge de ses attaques.
    //   - En scène, le héros frappe un pillard : pendant l'arrêt du pillard, sa position est la même à chaque image, à 30, 60
    //     et 144 images par seconde ; son recul ne commence qu'après, et il a bien lieu.
    //   - Une pression acceptée lève l'arrêt du héros à son image, pas celui du pillard.
    //   - Deux coups de suite ne s'additionnent pas : l'arrêt repart sans dépasser le plus long des deux.
    //   - Un pillard touché en annonce frappe au même échantillon que son jumeau non touché, sa zone remplie de même à chaque
    //     image ; un pillard projeté par un coup fort, qui abandonne son annonce, est vu différent : la comparaison sait
    //     échouer.
    public class ArretPartageTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, 300);
        const double TEMPO = 120;
        const int FREQUENCE = 48000;
        // Le retard de résolution d'un joueur sans décalage, à la demi-fenêtre de départ : 90 ms.
        const double RETARD_S = 0.09;
        const int IMAGES_MAX = 100000;

        readonly List<Object> aDetruire = new List<Object>();
        ReglagesDuHeros r;
        ReglagesDeLEnnemi pillard;
        ControleDuHeros heros;
        ControleDeLEnnemi ennemi;

        [SetUp]
        public void Preparer()
        {
            r = HerosTests.ReglageLivre();
            pillard = EnnemiTests.ReglageLivre();
            aDetruire.Add(r);
            aDetruire.Add(pillard);
        }

        [TearDown]
        public void Ranger()
        {
            for (int i = aDetruire.Count - 1; i >= 0; i--)
                if (aDetruire[i] != null) Object.DestroyImmediate(aDetruire[i]);
            aDetruire.Clear();
        }

        static Horloge HorlogeDEssai() => new Horloge(CarteDesTemps.ATempoConstant(TEMPO, 0), FREQUENCE);

        static long Echantillons(double temps) => (long)Math.Round(temps * 60 / TEMPO * FREQUENCE);

        static long EchantillonsDe(double secondes) => (long)Math.Round(secondes * FREQUENCE);

        // Le héros, et un pillard sans morceau devant lui, à portée du premier coup de la suite : sans horloge, il approche
        // sans jamais décider d'attaque, et il est déjà à sa portée de déclenchement.
        void PoserLeHerosEtLePillard()
        {
            var objet = new GameObject("Héros d'essai");
            aDetruire.Add(objet);
            heros = objet.AddComponent<ControleDuHeros>();
            heros.reglages = r;
            heros.Placer(AILLEURS + Vector3.up);

            var corps = new GameObject("Pillard d'essai");
            aDetruire.Add(corps);
            corps.AddComponent<MeshFilter>();
            corps.AddComponent<MeshRenderer>();
            ennemi = corps.AddComponent<ControleDeLEnnemi>();
            ennemi.reglages = pillard;
            ennemi.heros = heros;
            ennemi.CorpsDeLEnnemi.enabled = false;
            ennemi.transform.position = heros.transform.position + Vector3.forward * (r.suiteDeLAttaque[0].portee * 0.7f);
            ennemi.CorpsDeLEnnemi.enabled = true;
            Physics.SyncTransforms();
            Assert.That(r.suiteDeLAttaque[0].portee * 0.7f, Is.LessThan(pillard.porteeDeDeclenchement), "le pillard posé n'est pas à sa portée : il marcherait, le test ne prouverait rien");
        }

        // Une image : le héros, puis le pillard, comme en jeu.
        void Image(float dt)
        {
            heros.Avancer(dt);
            ennemi.Avancer(dt);
        }

        // Lance le premier coup de la suite vers le pillard et joue des images de `dt` jusqu'à celle qui le touche, pillard
        // compris.
        void JusquALaTouche(float dt)
        {
            Assert.That(heros.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "l'attaque est refusée");
            for (int i = 0; i < IMAGES_MAX && heros.CoupsPortes == 0; i++) Image(dt);
            Assert.That(heros.CoupsPortes, Is.GreaterThan(0), "le coup ne touche pas le pillard : le test ne prouve rien");
        }

        static Vector2 AuSol(Vector3 v) => new Vector2(v.x, v.z);

        // Rouge d'abord : sans arrêt partagé, le pillard recule dès l'image du coup. Pendant son arrêt, il reste où le coup l'a
        // trouvé, à chaque image ; l'arrêt fini, il recule, dans le sens du coup.
        [Test]
        public void PendantLArretLaCibleNeBougePasPuisRecule([Values(30, 60, 144)] int images)
        {
            PoserLeHerosEtLePillard();
            float dt = 1f / images;
            float arret = Mathf.Min(r.suiteDeLAttaque[0].impact.arret, r.arretSurImageMaximal);
            Assert.That(r.suiteDeLAttaque[0].impact.sansArret, Is.False, "le premier coup n'arrête pas l'image : le test ne prouve rien");
            JusquALaTouche(dt);
            var auCoup = AuSol(ennemi.transform.position);
            Assert.That(heros.DernierCoupPorte.arret, Is.EqualTo(arret).Within(1e-6f), "le pillard ne reçoit pas l'arrêt de la ligne");
            Assert.That(ennemi.Automate.Repousse, Is.True, "le coup ne repousse pas le pillard : le test ne prouve rien");

            int figees = ennemi.Automate.Arret.EnCours ? 1 : 0;
            Assert.That(figees, Is.EqualTo(1), "l'arrêt du pillard est fini à l'image même du coup, à " + images + " images/s : il ne prouve rien");
            for (int i = 0; i < IMAGES_MAX && ennemi.Automate.Arret.EnCours; i++)
            {
                Image(dt);
                if (!ennemi.Automate.Arret.EnCours) break;
                figees++;
                Assert.That(AuSol(ennemi.transform.position), Is.EqualTo(auCoup), "le pillard bouge pendant son arrêt, à " + images + " images/s, image " + figees);
            }
            Assert.That(ennemi.Automate.Arret.EnCours, Is.False, "l'arrêt du pillard ne finit pas");
            Assert.That(figees * dt, Is.LessThanOrEqualTo(arret + 1e-4f), "le pillard reste figé plus longtemps que l'arrêt de la ligne");

            for (int i = 0; i < IMAGES_MAX && ennemi.Automate.Repousse; i++) Image(dt);
            var recul = AuSol(ennemi.transform.position) - auCoup;
            Assert.That(recul.magnitude, Is.GreaterThan(pillard.distanceDuRecul * 0.5f), "le pillard ne recule pas après son arrêt");
            Assert.That(Vector2.Dot(recul.normalized, Vector2.up), Is.GreaterThan(0.99f), "le pillard ne recule pas dans le sens du coup");
        }

        // Une pression acceptée lève l'arrêt du héros à l'image de la pression, pas celui du pillard touché.
        [Test]
        public void UnePressionAccepteeLeveLArretDuHerosPasCeluiDeLaCible()
        {
            PoserLeHerosEtLePillard();
            JusquALaTouche(1f / 144);
            Assert.That(heros.Arret.EnCours, Is.True, "le héros n'est pas arrêté : le test ne prouve rien");
            Assert.That(ennemi.Automate.Arret.EnCours, Is.True, "le pillard n'est pas arrêté : le test ne prouve rien");
            float restant = ennemi.Automate.Arret.Restant;
            Assert.That(heros.Commander(ActionDuHeros.Dash), Is.True, "le dash est refusé");
            Assert.That(heros.Arret.EnCours, Is.False, "la pression acceptée ne lève pas l'arrêt du héros à son image");
            Assert.That(ennemi.Automate.Arret.EnCours, Is.True, "la pression du joueur lève l'arrêt du pillard");
            Assert.That(ennemi.Automate.Arret.Restant, Is.EqualTo(restant), "la pression du joueur change l'arrêt du pillard");
        }

        // Deux coups de suite ne s'additionnent pas : le second relance l'arrêt du corps sans dépasser le plus long des deux ;
        // le même coup deux fois à la même image ne double pas l'arrêt.
        [Test]
        public void DeuxCoupsDeSuiteNeSAdditionnentPas()
        {
            float a = Mathf.Min(r.suiteDeLAttaque[0].impact.arret, r.arretSurImageMaximal);
            float b = Mathf.Min(r.suiteDeLAttaque[2].impact.arret, r.arretSurImageMaximal);
            Assert.That(b, Is.GreaterThan(a), "le troisième coup n'arrête pas plus longtemps que le premier : le test ne prouve rien");
            var h = HorlogeDEssai();
            var corps = new Ennemi(pillard);
            corps.Eveiller();
            corps.Encaisser(1, h, Echantillons(2.1), ForceDuCoup.Coup, Vector2.left, 1, a);
            Assert.That(corps.Arret.Restant, Is.EqualTo(a).Within(1e-6f), "le corps ne prend pas l'arrêt du coup");
            corps.Avancer(a / 2, Vector2.zero, Vector2.right * 50, h, Echantillons(2.1) + EchantillonsDe(a / 2), RETARD_S);
            corps.Encaisser(1, h, Echantillons(2.1), ForceDuCoup.Coup, Vector2.left, 1, b);
            Assert.That(corps.Arret.Restant, Is.LessThanOrEqualTo(Mathf.Max(a, b) + 1e-6f), "deux coups de suite s'additionnent");
            Assert.That(corps.Arret.Restant, Is.EqualTo(b).Within(1e-6f), "le second coup ne relance pas l'arrêt");

            var deux = new Ennemi(pillard);
            deux.Eveiller();
            deux.Encaisser(1, h, Echantillons(2.1), ForceDuCoup.Coup, Vector2.left, 1, a);
            deux.Encaisser(1, h, Echantillons(2.1), ForceDuCoup.Coup, Vector2.left, 1, a);
            Assert.That(deux.Arret.Restant, Is.EqualTo(a).Within(1e-6f), "le même coup deux fois double l'arrêt");
        }

        // Ce qu'un pillard montre à une image : la frappe de son coup, sa zone, la part remplie, son pas.
        struct VueDUnPas
        {
            public bool frappe;
            public bool zone;
            public float part;
            public Vector2 pas;
        }

        // Rouge d'abord pour le contrôle : le pillard touché en annonce, figé l'arrêt du coup, frappe à l'échantillon même où
        // frappe son jumeau non touché, et sa zone est la même à chaque image ; il ne bouge pas. Un pillard projeté d'un coup
        // fort, qui abandonne son annonce, ne frappe pas : la comparaison voit la différence.
        [Test]
        public void UnPillardToucheEnAnnonceFrappeAuMemeEchantillonQueSonJumeau([Values(30, 60, 144)] int images)
        {
            var h = HorlogeDEssai();
            var versLeHeros = Vector2.right;
            var touche = new Ennemi(pillard);
            var jumeau = new Ennemi(pillard);
            var projete = new Ennemi(pillard);
            long echantillons = Echantillons(2.5);
            foreach (var e in new[] { touche, jumeau, projete })
            {
                e.Avancer(0.01f, Vector2.zero, versLeHeros, h, echantillons, RETARD_S);
                Assert.That(e.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "le pillard n'annonce pas : le test ne prouve rien");
            }
            float arret = Mathf.Min(r.suiteDeLAttaque[1].impact.arret, r.arretSurImageMaximal);
            touche.Encaisser(1, h, echantillons, ForceDuCoup.Coup, Vector2.left, r.PartDuReculBornee(r.suiteDeLAttaque[1].impact), arret);
            projete.Encaisser(1, h, echantillons, ForceDuCoup.CoupFort, Vector2.left, 0, Mathf.Min(r.suiteDeLAttaque[2].impact.arret, r.arretSurImageMaximal));
            Assert.That(touche.Arret.EnCours, Is.True, "le pillard touché en annonce n'est pas figé : le test ne prouve rien");

            float dt = 1f / images;
            long frappeDuTouche = -1, frappeDuJumeau = -1;
            bool projeteFrappe = false, differenceVue = false;
            for (int i = 0; i < IMAGES_MAX && (frappeDuTouche < 0 || frappeDuJumeau < 0); i++)
            {
                echantillons += EchantillonsDe(dt);
                var a = Lire(touche, touche.Avancer(dt, Vector2.zero, versLeHeros, h, echantillons, RETARD_S));
                var b = Lire(jumeau, jumeau.Avancer(dt, Vector2.zero, versLeHeros, h, echantillons, RETARD_S));
                var c = Lire(projete, projete.Avancer(dt, Vector2.zero, versLeHeros, h, echantillons, RETARD_S));
                if (a.frappe && frappeDuTouche < 0) frappeDuTouche = echantillons;
                if (b.frappe && frappeDuJumeau < 0) frappeDuJumeau = echantillons;
                projeteFrappe |= c.frappe;
                differenceVue |= c.zone != b.zone || c.part != b.part;
                if (frappeDuTouche >= 0 && frappeDuJumeau >= 0) break;
                Assert.That(a.zone, Is.EqualTo(b.zone), "la zone du pillard touché ne se voit pas comme celle de son jumeau, à " + images + " images/s");
                Assert.That(a.part, Is.EqualTo(b.part), "la zone du pillard touché ne se remplit pas comme celle de son jumeau, à " + images + " images/s");
                Assert.That(a.pas, Is.EqualTo(Vector2.zero), "le pillard touché bouge pendant son annonce");
            }
            Assert.That(frappeDuJumeau, Is.GreaterThanOrEqualTo(0), "le jumeau ne frappe pas : le test ne prouve rien");
            Assert.That(frappeDuTouche, Is.EqualTo(frappeDuJumeau), "le pillard touché en annonce ne frappe pas à l'échantillon de son jumeau, à " + images + " images/s");
            Assert.That(projeteFrappe, Is.False, "le pillard projeté frappe malgré son annonce abandonnée");
            Assert.That(differenceVue, Is.True, "le pillard projeté se voit comme le jumeau : la comparaison ne sait pas échouer");
        }

        static VueDUnPas Lire(Ennemi e, PasDeLEnnemi pas) => new VueDUnPas { frappe = pas.Frappe, zone = e.ZoneVisible, part = e.PartRemplie, pas = pas.Deplacement };
    }
}
