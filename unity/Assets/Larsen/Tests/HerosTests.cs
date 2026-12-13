using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Larsen.Tests
{
    // L'automate du héros, joué sans scène ni image : d'où part chaque action, ce qui l'interrompt, ce que le
    // dash traverse. Les durées viennent du réglage livré, jamais d'un chiffre écrit ici : le test juge le héros
    // que le joueur a en main.
    public class HerosTests
    {
        public const string CHEMIN_DU_REGLAGE = "Assets/Larsen/Heros/ReglagesDuHeros.asset";

        ReglagesDuHeros r;

        // Une copie du réglage livré : un test qui la change ne touche pas à l'asset.
        public static ReglagesDuHeros ReglageLivre()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(CHEMIN_DU_REGLAGE);
            Assert.That(livre, Is.Not.Null, "le réglage du héros n'est pas à " + CHEMIN_DU_REGLAGE);
            return Object.Instantiate(livre);
        }

        [SetUp]
        public void Preparer() => r = ReglageLivre();

        [TearDown]
        public void Ranger() => Object.DestroyImmediate(r);

        // Le premier coup de la suite : celui que lance chaque pression d'attaque fraîche.
        AttaqueDuHeros Premier => AttaqueDuHeros.DeLaSuite(r, 0);

        // Le héros mené jusqu'au milieu de la phase voulue de son attaque.
        Heros EnAttaque(EtatDuHeros phase)
        {
            var h = new Heros(r);
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            if (phase == EtatDuHeros.Elan) h.Avancer(Premier.elan / 2);
            if (phase == EtatDuHeros.Coup) h.Avancer(Premier.elan + Premier.coup / 2);
            if (phase == EtatDuHeros.Recuperation) h.Avancer(Premier.elan + Premier.coup + Premier.recuperation / 2);
            Assert.That(h.Etat, Is.EqualTo(phase));
            return h;
        }

        [Test]
        public void LeHerosCommenceLibre()
        {
            var h = new Heros(r);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
            Assert.That(h.TraverseLesCorps, Is.False);
            Assert.That(h.FenetreDuCoupOuverte, Is.False);
        }

        // La course part de l'arrêt : sa vitesse monte en ligne droite jusqu'à celle du stick en la durée de la montée, le
        // premier pas parcourt l'aire sous cette montée, puis le héros tient la vitesse de marche.
        [Test]
        public void LeStickDeplaceLeHerosALaVitesseDeMarche()
        {
            var h = new Heros(r);
            h.Diriger(Vector2.right);
            float montee = r.DureeDeLaMontee;
            Assert.That(montee, Is.GreaterThan(0), "la course n'a pas de montée : le test ne prouve rien");
            float premier = montee + Premier.coup;
            Vector2 depart = h.Avancer(premier);
            Assert.That(depart.x, Is.EqualTo(r.vitesseDeMarche * (premier - montee / 2)).Within(1e-5), "le premier pas ne suit pas la montée");
            Vector2 pas = h.Avancer(Premier.coup);
            Assert.That(pas.x, Is.EqualTo(r.vitesseDeMarche * Premier.coup).Within(1e-5));
            Assert.That(pas.y, Is.EqualTo(0).Within(1e-6));
            Assert.That(h.Regard, Is.EqualTo(Vector2.right));
        }

        [Test]
        public void UnStickPousseAuDelaDuCercleNeVaPasPlusVite()
        {
            var h = new Heros(r);
            h.Diriger(new Vector2(3, 4));
            h.Avancer(r.DureeDeLaMontee);
            Assert.That(h.Avancer(Premier.coup).magnitude, Is.EqualTo(r.vitesseDeMarche * Premier.coup).Within(1e-5));
        }

        // À mi-montée, la vitesse est à mi-chemin et le chemin parcouru est l'aire du triangle ; à 30, 60 et 144 images par
        // seconde, le chemin est le même à chaque instant : la montée ne dépend pas de la cadence.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void LaCourseMonteEnSaDureeQuelleQueSoitLaCadence(int images)
        {
            float montee = r.DureeDeLaMontee;
            float v = r.vitesseDeMarche;
            var h = new Heros(r);
            h.Diriger(Vector2.right);
            float dt = 1f / images;
            float temps = 0;
            float parcouru = 0;
            int pas = 0;
            while (temps < montee * 4)
            {
                parcouru += h.Avancer(dt).x;
                temps += dt;
                pas++;
                float attendu = temps < montee ? v / montee * temps * temps / 2 : v * (temps - montee / 2);
                Assert.That(parcouru, Is.EqualTo(attendu).Within(1e-4), "à " + images + " images/s, le chemin s'écarte de la montée au pas " + pas);
            }
            Assert.That(h.Vitesse.x, Is.EqualTo(v).Within(1e-5), "la course n'atteint pas la vitesse de marche");

            var demi = new Heros(r);
            demi.Diriger(Vector2.right);
            demi.Avancer(montee / 2);
            Assert.That(demi.Vitesse.x, Is.EqualTo(v / 2).Within(1e-4), "à mi-montée, la vitesse n'est pas à mi-chemin : la course part d'un coup");
        }

        // Le stick lâché en pleine course, le héros glisse l'aire de l'arrêt, puis plus rien : il s'arrête en la durée de
        // l'arrêt, à 30, 60 et 144 images par seconde.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void LeStickLacheLaCourseSArreteEnSaDuree(int images)
        {
            float arret = r.DureeDeLArret;
            Assert.That(arret, Is.GreaterThan(0), "la course n'a pas d'arrêt : le test ne prouve rien");
            var h = new Heros(r);
            h.Diriger(Vector2.right);
            h.Avancer(r.DureeDeLaMontee * 2);
            Assert.That(h.Vitesse.x, Is.EqualTo(r.vitesseDeMarche).Within(1e-5));

            h.Diriger(Vector2.zero);
            float dt = 1f / images;
            float glisse = 0;
            for (float t = 0; t < arret + dt; t += dt) glisse += h.Avancer(dt).x;
            Assert.That(glisse, Is.EqualTo(r.vitesseDeMarche * arret / 2).Within(1e-4), "le héros ne glisse pas l'aire de l'arrêt à " + images + " images/s");
            Assert.That(h.Vitesse, Is.EqualTo(Vector2.zero), "le héros n'est pas arrêté au bout de la durée de l'arrêt");
            Assert.That(h.Avancer(dt), Is.EqualTo(Vector2.zero), "le héros glisse encore après l'arrêt");
        }

        // Une montée et un arrêt réglés au-delà de leur plafond sont ramenés au plafond : le héros est à pleine vitesse au
        // bout du plafond, et arrêté au bout du plafond.
        [Test]
        public void LaMonteeEtLArretSontRamenesALeurPlafond()
        {
            var lent = ReglageLivre();
            try
            {
                float plafond = lent.dureeMaximaleDeLaMonteeEtDeLArret;
                lent.dureeDeLaMontee = plafond * 10;
                lent.dureeDeLArret = plafond * 10;
                Assert.That(lent.DureeDeLaMontee, Is.EqualTo(plafond));
                Assert.That(lent.DureeDeLArret, Is.EqualTo(plafond));
                var h = new Heros(lent);
                h.Diriger(Vector2.right);
                h.Avancer(plafond);
                Assert.That(h.Vitesse.x, Is.EqualTo(lent.vitesseDeMarche).Within(1e-4), "la montée passe son plafond");
                h.Diriger(Vector2.zero);
                h.Avancer(plafond);
                Assert.That(h.Vitesse.magnitude, Is.EqualTo(0).Within(1e-4), "l'arrêt passe son plafond");
            }
            finally
            {
                Object.DestroyImmediate(lent);
            }
        }

        [Test]
        public void SansStickLeHerosNeBougePas()
        {
            var h = new Heros(r);
            Assert.That(h.Avancer(Premier.coup), Is.EqualTo(Vector2.zero));
        }

        // La pression change l'état dans l'appel même : l'action part à l'image où le bouton est pressé, sans
        // attendre un pas de temps ni la musique.
        [Test]
        public void LAttaquePartALaPressionMeme()
        {
            var h = new Heros(r);
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Elan));
        }

        [Test]
        public void LeDashPartALaPressionMemeEtBougeDesLePremierPas()
        {
            var h = new Heros(r);
            h.Diriger(Vector2.left);
            Assert.That(h.Presser(ActionDuHeros.Dash), Is.True);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Dash));
            float pas = r.dureeDuDash / 4;
            Vector2 d = h.Avancer(pas);
            Assert.That(d.x, Is.EqualTo(-r.distanceDuDash / r.dureeDuDash * pas).Within(1e-5));
        }

        [Test]
        public void LAttaquePasseParLElanLeCoupLaRecuperationPuisRendLaMain()
        {
            var h = new Heros(r);
            h.Presser(ActionDuHeros.Attaque);
            h.Avancer(Premier.elan / 2);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Elan));
            Assert.That(h.FenetreDuCoupOuverte, Is.False);
            h.Avancer(Premier.elan / 2 + Premier.coup / 2);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Coup));
            Assert.That(h.FenetreDuCoupOuverte, Is.True);
            h.Avancer(Premier.coup / 2 + Premier.recuperation / 2);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Recuperation));
            Assert.That(h.FenetreDuCoupOuverte, Is.False);
            h.Avancer(Premier.recuperation);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
        }

        // Un pas de temps plus long qu'une phase ne la fait pas durer : ce qui dépasse passe à la suivante.
        [Test]
        public void UnLongPasTraverseLesPhasesSansLesAllonger()
        {
            var h = new Heros(r);
            h.Presser(ActionDuHeros.Attaque);
            h.Avancer(Premier.elan + Premier.coup + Premier.recuperation / 2);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Recuperation));
        }

        // Pendant l'élan, le héros avance de l'avancée du coup, dans la direction de la pression, quoi que fasse le stick
        // ensuite ; pendant le coup, il est planté.
        [Test]
        public void LeHerosAvanceDeLAvanceePendantLElanPuisResteVissePendantLeCoup()
        {
            var h = new Heros(r);
            h.Diriger(Vector2.up);
            h.Presser(ActionDuHeros.Attaque);
            h.Diriger(Vector2.right);
            Assert.That(Premier.avancee, Is.GreaterThan(0), "le premier coup n'avance pas : le test ne prouve rien");
            Vector2 elan = h.Avancer(Premier.elan / 2);
            Assert.That(elan.y, Is.EqualTo(Premier.avancee / 2).Within(1e-5), "à mi-élan, le héros n'a pas fait la moitié de l'avancée");
            elan += h.Avancer(Premier.elan / 2);
            Assert.That(elan.y, Is.EqualTo(Premier.avancee).Within(1e-5), "l'élan ne fait pas avancer le héros de l'avancée du coup");
            Assert.That(elan.x, Is.EqualTo(0).Within(1e-6), "le stick tourné après la pression détourne l'avancée");
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Coup));
            Assert.That(h.Avancer(Premier.coup / 2), Is.EqualTo(Vector2.zero), "le héros bouge pendant le coup");
            Assert.That(h.Regard, Is.EqualTo(Vector2.up), "le coup part dans la direction de la pression");
        }

        [Test]
        public void LAttaqueViseLeStickSinonLeRegardSinonLaVisee()
        {
            var h = new Heros(r);
            h.Diriger(Vector2.left);
            h.Avancer(Premier.coup);
            h.Diriger(Vector2.zero);
            h.Presser(ActionDuHeros.Attaque);
            Assert.That(h.Regard, Is.EqualTo(Vector2.left), "sans stick, le coup part où le héros regarde");

            var vise = new Heros(r);
            vise.Presser(ActionDuHeros.Attaque, new Vector2(0, -5));
            Assert.That(vise.Regard, Is.EqualTo(Vector2.down), "la visée de la souris l'emporte");
        }

        [Test]
        public void UnMouvementPendantLaRecuperationRendLaMainAussitot()
        {
            var h = EnAttaque(EtatDuHeros.Recuperation);
            h.Diriger(Vector2.right);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
            Assert.That(h.Avancer(Premier.coup).x, Is.GreaterThan(0));
        }

        [Test]
        public void UnStickTenuDepuisLElanRendLaMainDesLaRecuperation()
        {
            var h = new Heros(r);
            h.Presser(ActionDuHeros.Attaque);
            h.Diriger(Vector2.right);
            float libre = Premier.recuperation / 2;
            Assert.That(libre, Is.GreaterThanOrEqualTo(r.DureeDeLaMontee), "la demi-récupération est plus courte que la montée : le calcul ci-dessous ne vaut pas");
            Vector2 d = h.Avancer(Premier.elan + Premier.coup + libre);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
            // L'avancée de l'élan dans le regard de la pression (vers le haut), puis la course qui monte depuis l'arrêt.
            Assert.That(d.y, Is.EqualTo(Premier.avancee).Within(1e-4));
            Assert.That(d.x, Is.EqualTo(r.vitesseDeMarche * (libre - r.DureeDeLaMontee / 2)).Within(1e-4));
        }

        [TestCase(EtatDuHeros.Elan)]
        [TestCase(EtatDuHeros.Coup)]
        public void UneAttaquePendantLElanOuLeCoupEstRefuseeSansRedemarrer(EtatDuHeros phase)
        {
            var h = EnAttaque(phase);
            int numero = h.NumeroDAttaque;
            float temps = h.TempsDansLEtat;
            Assert.That(temps, Is.GreaterThan(0));
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.False);
            Assert.That(h.Etat, Is.EqualTo(phase));
            Assert.That(h.TempsDansLEtat, Is.EqualTo(temps), "la pression refusée ne relance pas la phase");
            Assert.That(h.NumeroDAttaque, Is.EqualTo(numero));
            // La première attaque finit à son heure : la pression refusée ne l'a pas relancée.
            h.Avancer(Premier.elan + Premier.coup + Premier.recuperation);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
        }

        [Test]
        public void UneAttaquePendantLaRecuperationEnchaineUnNouveauCoup()
        {
            var h = EnAttaque(EtatDuHeros.Recuperation);
            int numero = h.NumeroDAttaque;
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Elan));
            Assert.That(h.NumeroDAttaque, Is.EqualTo(numero + 1));
        }

        [TestCase(EtatDuHeros.Elan)]
        [TestCase(EtatDuHeros.Coup)]
        [TestCase(EtatDuHeros.Recuperation)]
        public void LeDashCoupeLAttaqueAToutesSesPhases(EtatDuHeros phase)
        {
            var h = EnAttaque(phase);
            Assert.That(h.Presser(ActionDuHeros.Dash), Is.True);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Dash));
            Assert.That(h.FenetreDuCoupOuverte, Is.False);
        }

        [Test]
        public void LAttaqueCoupeeParLeDashNeTouchePlusPersonne()
        {
            var cible = new object();
            var h = EnAttaque(EtatDuHeros.Elan);
            h.Presser(ActionDuHeros.Dash);
            Assert.That(h.Toucher(cible), Is.False);
            // Le dash fini, l'attaque coupée ne reprend pas : le héros est libre, sans coup.
            h.Avancer(r.dureeDuDash);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
            Assert.That(h.Toucher(cible), Is.False);

            var auCoup = EnAttaque(EtatDuHeros.Coup);
            auCoup.Presser(ActionDuHeros.Dash);
            Assert.That(auCoup.Toucher(cible), Is.False);
        }

        [Test]
        public void UneAttaquePendantLeDashLeCoupe()
        {
            var h = new Heros(r);
            h.Presser(ActionDuHeros.Dash);
            h.Avancer(r.dureeDuDash / 2);
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.True);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Elan));
            Assert.That(h.TraverseLesCorps, Is.False);
            // L'attaque qui coupe le dash est le coup de dash : le héros n'avance plus que de son avancée, à la vitesse de
            // son élan, plus jamais à celle du dash.
            var coupDeDash = h.AttaqueEnCours;
            Assert.That(coupDeDash.duDash, Is.True, "l'attaque pressée pendant le dash n'est pas le coup de dash");
            float t = coupDeDash.elan / 2;
            Vector2 d = h.Avancer(t);
            Assert.That(d.magnitude, Is.EqualTo(coupDeDash.avancee / coupDeDash.elan * t).Within(1e-5), "le héros n'avance pas de l'avancée du coup de dash");
            Assert.That(d.magnitude, Is.Not.EqualTo(r.distanceDuDash / r.dureeDuDash * t).Within(1e-5), "le dash coupé pousse encore");
        }

        [Test]
        public void UnDashPendantUnDashEstRefuseLeSuivantPartALaFin()
        {
            var h = new Heros(r);
            h.Diriger(Vector2.right);
            h.Presser(ActionDuHeros.Dash);
            h.Avancer(r.dureeDuDash / 2);
            Assert.That(h.Presser(ActionDuHeros.Dash), Is.False);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Dash));
            // Le dash refusé ne l'a pas relancé : il finit à son heure, puis le suivant part tout de suite.
            h.Avancer(r.dureeDuDash / 2);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
            Assert.That(h.Presser(ActionDuHeros.Dash), Is.True);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Dash));
        }

        [Test]
        public void LeDashParcourtSaDistanceEnSaDureeSansPlus()
        {
            var h = new Heros(r);
            h.Diriger(Vector2.up);
            h.Presser(ActionDuHeros.Dash);
            h.Diriger(Vector2.zero);
            Vector2 total = Vector2.zero;
            for (int i = 0; i < 10; i++) total += h.Avancer(r.dureeDuDash / 10);
            total += h.Avancer(r.dureeDuDash);
            Assert.That(total.y, Is.EqualTo(r.distanceDuDash).Within(1e-4));
            Assert.That(total.x, Is.EqualTo(0).Within(1e-6));
        }

        [Test]
        public void LaDirectionDuDashSeFigeALaPression()
        {
            var h = new Heros(r);
            h.Diriger(Vector2.right);
            h.Presser(ActionDuHeros.Dash);
            h.Diriger(Vector2.up);
            Vector2 d = h.Avancer(r.dureeDuDash / 2);
            Assert.That(d.x, Is.GreaterThan(0));
            Assert.That(d.y, Is.EqualTo(0).Within(1e-6));
        }

        [Test]
        public void SansStickLeDashPartOuLeHerosRegarde()
        {
            var h = new Heros(r);
            h.Diriger(Vector2.left);
            h.Avancer(Premier.coup);
            h.Diriger(Vector2.zero);
            h.Presser(ActionDuHeros.Dash);
            Assert.That(h.Avancer(r.dureeDuDash / 2).x, Is.LessThan(0));
        }

        [Test]
        public void LeHerosNeTraverseLesCorpsQuePendantLeDash()
        {
            var h = new Heros(r);
            Assert.That(h.TraverseLesCorps, Is.False);
            h.Presser(ActionDuHeros.Dash);
            Assert.That(h.TraverseLesCorps, Is.True);
            h.Avancer(r.dureeDuDash / 2);
            Assert.That(h.TraverseLesCorps, Is.True);
            h.Avancer(r.dureeDuDash / 2);
            Assert.That(h.TraverseLesCorps, Is.False);
            foreach (var phase in new[] { EtatDuHeros.Elan, EtatDuHeros.Coup, EtatDuHeros.Recuperation })
                Assert.That(EnAttaque(phase).TraverseLesCorps, Is.False, phase.ToString());
        }

        [Test]
        public void UnCoupToucheChaqueCibleUneFoisParAttaque()
        {
            var a = new object();
            var b = new object();
            var h = new Heros(r);
            h.Presser(ActionDuHeros.Attaque);
            Assert.That(h.Toucher(a), Is.False, "pendant l'élan, le coup ne touche pas encore");
            h.Avancer(Premier.elan);
            Assert.That(h.Toucher(a), Is.True);
            Assert.That(h.Toucher(a), Is.False, "la même cible n'est touchée qu'une fois par attaque");
            Assert.That(h.Toucher(b), Is.True);
            Assert.That(h.ADejaTouche(a), Is.True);
            h.Avancer(Premier.coup);
            Assert.That(h.Toucher(b), Is.False, "pendant la récupération, le coup ne touche plus");
            h.Presser(ActionDuHeros.Attaque);
            Assert.That(h.ADejaTouche(a), Is.False, "une nouvelle attaque oublie les cibles de la précédente");
            h.Avancer(h.AttaqueEnCours.elan);
            Assert.That(h.Toucher(a), Is.True);
        }

        // Le héros mené jusqu'au milieu de la parade ou de sa récupération.
        Heros EnParade(EtatDuHeros phase)
        {
            var h = new Heros(r);
            Assert.That(h.Presser(ActionDuHeros.Parade), Is.True);
            if (phase == EtatDuHeros.Parade) h.Avancer(r.dureeDeLaParade / 2);
            if (phase == EtatDuHeros.RecuperationDeLaParade) h.Avancer(r.dureeDeLaParade + r.dureeDeLaRecuperationDeLaParade / 2);
            Assert.That(h.Etat, Is.EqualTo(phase));
            return h;
        }

        [Test]
        public void LaParadePartALaPressionMemeEtBloqueAussitot()
        {
            var h = new Heros(r);
            Assert.That(h.Bloque, Is.False);
            Assert.That(h.Presser(ActionDuHeros.Parade), Is.True);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Parade));
            Assert.That(h.Bloque, Is.True, "la parade ne bloque pas dès sa pression");
        }

        [Test]
        public void LaParadeBloqueSaDureePuisRecupereSansBloquerPuisRendLaMain()
        {
            var h = new Heros(r);
            h.Presser(ActionDuHeros.Parade);
            h.Avancer(r.dureeDeLaParade * 0.99f);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Parade));
            Assert.That(h.Bloque, Is.True);
            h.Avancer(r.dureeDeLaParade * 0.02f);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.RecuperationDeLaParade));
            Assert.That(h.Bloque, Is.False, "la récupération de la parade bloque encore");
            h.Avancer(r.dureeDeLaRecuperationDeLaParade);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
            Assert.That(h.Bloque, Is.False);
        }

        [Test]
        public void LeHerosResteVissePendantLaParadeEtMarchePendantSaRecuperation()
        {
            var h = new Heros(r);
            h.Diriger(Vector2.right);
            h.Presser(ActionDuHeros.Parade);
            Assert.That(h.Avancer(r.dureeDeLaParade / 2), Is.EqualTo(Vector2.zero), "le héros bouge pendant la parade");
            float marche = r.dureeDeLaRecuperationDeLaParade / 2;
            Assert.That(marche, Is.GreaterThanOrEqualTo(r.DureeDeLaMontee), "la demi-récupération est plus courte que la montée : le calcul ci-dessous ne vaut pas");
            Vector2 d = h.Avancer(r.dureeDeLaParade / 2 + marche);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.RecuperationDeLaParade), "un mouvement abrège la récupération de la parade");
            // La parade part arrêtée : la marche de sa récupération monte depuis zéro.
            Assert.That(d.x, Is.EqualTo(r.vitesseDeMarche * (marche - r.DureeDeLaMontee / 2)).Within(1e-4), "le héros ne marche pas pendant la récupération");
        }

        [TestCase(EtatDuHeros.Parade)]
        [TestCase(EtatDuHeros.RecuperationDeLaParade)]
        public void UneParadePendantLaParadeOuSaRecuperationEstRefuseeSansRedemarrer(EtatDuHeros phase)
        {
            var h = EnParade(phase);
            float temps = h.TempsDansLEtat;
            Assert.That(temps, Is.GreaterThan(0));
            Assert.That(h.Presser(ActionDuHeros.Parade), Is.False);
            Assert.That(h.Etat, Is.EqualTo(phase));
            Assert.That(h.TempsDansLEtat, Is.EqualTo(temps), "la pression refusée relance la phase");
        }

        [Test]
        public void UneParadePendantLeDashEstRefusee()
        {
            var h = new Heros(r);
            h.Presser(ActionDuHeros.Dash);
            h.Avancer(r.dureeDuDash / 2);
            Assert.That(h.Presser(ActionDuHeros.Parade), Is.False);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Dash));
            Assert.That(h.Bloque, Is.False);
        }

        [TestCase(EtatDuHeros.Parade)]
        [TestCase(EtatDuHeros.RecuperationDeLaParade)]
        public void UneAttaquePendantLaParadeOuSaRecuperationEstRefusee(EtatDuHeros phase)
        {
            var h = EnParade(phase);
            int numero = h.NumeroDAttaque;
            Assert.That(h.Presser(ActionDuHeros.Attaque), Is.False);
            Assert.That(h.Etat, Is.EqualTo(phase));
            Assert.That(h.NumeroDAttaque, Is.EqualTo(numero));
        }

        [TestCase(EtatDuHeros.Elan)]
        [TestCase(EtatDuHeros.Coup)]
        [TestCase(EtatDuHeros.Recuperation)]
        public void LaParadeCoupeLAttaqueAToutesSesPhases(EtatDuHeros phase)
        {
            var h = EnAttaque(phase);
            Assert.That(h.Presser(ActionDuHeros.Parade), Is.True);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Parade));
            Assert.That(h.FenetreDuCoupOuverte, Is.False);
            Assert.That(h.Toucher(new object()), Is.False, "l'attaque coupée par la parade touche encore");
        }

        [TestCase(EtatDuHeros.Parade)]
        [TestCase(EtatDuHeros.RecuperationDeLaParade)]
        public void LeDashCoupeLaParadeEtSaRecuperation(EtatDuHeros phase)
        {
            var h = EnParade(phase);
            Assert.That(h.Presser(ActionDuHeros.Dash), Is.True);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Dash));
            Assert.That(h.Bloque, Is.False);
            Assert.That(h.Avancer(r.dureeDuDash / 2), Is.Not.EqualTo(Vector2.zero), "le dash ne part pas de la parade");
        }

        [Test]
        public void UnLongPasTraverseLaParadeSansLAllonger()
        {
            var h = new Heros(r);
            h.Presser(ActionDuHeros.Parade);
            h.Avancer(r.dureeDeLaParade + r.dureeDeLaRecuperationDeLaParade + r.dureeDeLaParade);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
            Assert.That(h.Presser(ActionDuHeros.Parade), Is.True, "la parade suivante ne part pas une fois la récupération finie");
        }

        // Le même automate sur un réglage aux durées doublées : ses phases durent deux fois plus. Une durée écrite
        // dans le code ne suivrait pas.
        [Test]
        public void LesDureesViennentDuReglage()
        {
            var lent = ReglageLivre();
            try
            {
                for (int i = 0; i < lent.suiteDeLAttaque.Length; i++) lent.suiteDeLAttaque[i].elan *= 2;
                lent.dureeDuDash *= 2;
                lent.dureeDeLaParade *= 2;
                lent.dureeDeLaRecuperationDeLaParade *= 2;
                var p = new Heros(lent);
                p.Presser(ActionDuHeros.Parade);
                p.Avancer(r.dureeDeLaParade * 1.5f);
                Assert.That(p.Etat, Is.EqualTo(EtatDuHeros.Parade), "la parade ne suit pas son réglage");
                p.Avancer(lent.dureeDeLaParade - r.dureeDeLaParade * 1.5f + r.dureeDeLaRecuperationDeLaParade * 1.5f);
                Assert.That(p.Etat, Is.EqualTo(EtatDuHeros.RecuperationDeLaParade), "la récupération de la parade ne suit pas son réglage");
                var h = new Heros(lent);
                h.Presser(ActionDuHeros.Attaque);
                h.Avancer(Premier.elan * 1.5f);
                Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Elan));
                var d = new Heros(lent);
                d.Presser(ActionDuHeros.Dash);
                d.Avancer(r.dureeDuDash * 1.5f);
                Assert.That(d.Etat, Is.EqualTo(EtatDuHeros.Dash));
            }
            finally
            {
                Object.DestroyImmediate(lent);
            }
        }
    }
}
