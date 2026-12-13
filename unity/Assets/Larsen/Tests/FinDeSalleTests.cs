using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La fin de salle (docs/REGLES.md, « Les salles », « La salle en scène ») : la première salle livrée, jouée aux mesures
    // de l'arène (`SalleLivreeEnEssai`), sur l'horloge audio posée par le test, seize images par temps ; tous les chiffres
    // viennent des données livrées, ou d'une copie des réglages de la salle quand un essai pousse un chiffre hors de sa borne.
    //   - Jouée en entier, le héros immobile dans le cercle et soigné à chaque image, un pillard sorti de la neige abattu
    //     tous les deux temps, et tout ce qui est dehors quand la dernière vague entre : le temps du jeu reste entier tant
    //     qu'un pillard vit ou qu'une vague reste à partir, la dernière vague encore dans la neige comprise ; il ralentit à
    //     l'image où le dernier tombe, qu'il tombe d'un coup porté ou d'un coup renvoyé. Un ultime qui vide la première vague
    //     ne ralentit rien, et la deuxième arrive. La halte ne ralentit jamais.
    //   - Le ralenti suit sa durée sur l'horloge audio : le facteur, puis le retour à 1 en ligne droite, puis le temps entier.
    //     Un facteur, une durée ou une approche réglés au-delà de leur borne y sont ramenés.
    //   - Le dash le lève à son image ; une attaque pressée part à son image sans le lever. La pause, la chute, la relance,
    //     « rejouer », la porte franchie, la remise, la halte et la disparition du composant rendent le temps entier, et il le
    //     reste aux images suivantes.
    //   - Pendant le ralenti, l'horloge du morceau, les temps de combat de la salle et le jugement d'un geste sont ceux du
    //     même essai sans ralenti.
    //   - La caméra qui suit le héros s'approche sans passer sous son approche, dans l'axe de son écart, puis le retrouve.
    // Le temps du jeu est rendu entier avant et après chaque test.
    public class FinDeSalleTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-1300, 0, 900);
        // Le temps du morceau au milieu duquel le héros entre dans le cercle : la salle s'ouvre au temps suivant.
        const double TEMPS_DE_L_ENTREE = 8.5;
        // Les temps joués après l'ouverture, au plus.
        const int TEMPS_MAX = 300;
        // Un pillard sorti de la neige tombe tous les tant de temps.
        const int TEMPS_ENTRE_DEUX_CHUTES = 2;
        // Les pillards de la première salle, moins le dernier.
        const int CHUTES_AVANT_LE_DERNIER = 9;
        const double PAS = 1.0 / SalleLivreeEnEssai.IMAGES_PAR_TEMPS;
        // L'écart toléré sur une échelle du temps : l'horloge audio compte en échantillons entiers.
        const float TOLERANCE_DE_L_ECHELLE = 1e-3f;
        // L'écart toléré sur un rapport d'écarts de la caméra, et sur une distance en mètres.
        const float TOLERANCE_DE_LA_CAMERA = 1e-3f;

        static readonly MethodInfo SUIVRE = typeof(CameraDuHeros).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly MethodInfo DISPARAITRE = typeof(FinDeSalle).GetMethod("OnDestroy", BindingFlags.NonPublic | BindingFlags.Instance);

        readonly List<Object> aDetruire = new List<Object>();

        [SetUp]
        public void Preparer() => Time.timeScale = 1f;

        [TearDown]
        public void Ranger()
        {
            Time.timeScale = 1f;
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
        }

        SalleLivreeEnEssai Essai(ReglagesDeLaSalle reglages = null) =>
            new SalleLivreeEnEssai(PremiereSalleTests.TexteLivre(), reglages ?? PremierCoupTests.ReglagesLivres(), AILLEURS);

        // Une copie des réglages livrés, que l'essai change sans toucher l'asset.
        ReglagesDeLaSalle Copie()
        {
            var copie = Object.Instantiate(PremierCoupTests.ReglagesLivres());
            aDetruire.Add(copie);
            return copie;
        }

        // Une image de l'essai au temps `t`, le héros soigné ; avec `suiveuse`, la fin de salle cadre la caméra, puis la caméra
        // suit le héros, dans l'ordre du jeu.
        internal static void Image(SalleLivreeEnEssai essai, double t, CameraDuHeros suiveuse = null)
        {
            essai.Image(t);
            essai.Heros.Soigner();
            if (suiveuse == null) return;
            essai.Salle.Fin.Cadrer();
            SUIVRE.Invoke(suiveuse, null);
        }

        // Une caméra qui suit le héros, posée à l'écart de la caméra de la scène, la vue du héros : la fin de salle la trouve.
        CameraDuHeros PoserLaCamera(SalleLivreeEnEssai essai)
        {
            Assert.That(SUIVRE, Is.Not.Null, "CameraDuHeros n'a plus de LateUpdate : le test ne la fait pas suivre");
            var objet = new GameObject("Vue d'essai");
            aDetruire.Add(objet);
            var vue = objet.AddComponent<Camera>();
            vue.enabled = false;
            vue.transform.SetPositionAndRotation(essai.Camera.transform.position, essai.Camera.transform.rotation);
            var suiveuse = objet.AddComponent<CameraDuHeros>();
            suiveuse.heros = essai.Heros;
            essai.Heros.vue = vue;
            SUIVRE.Invoke(suiveuse, null);
            Assert.That(suiveuse.Ecart.magnitude, Is.GreaterThan(0), "la caméra n'a aucun écart au héros : le test ne prouve rien");
            return suiveuse;
        }

        internal static void Abattre(SalleLivreeEnEssai essai, ControleDeLEnnemi ennemi) => ennemi.Encaisser(essai.Heros.reglages, ennemi.Automate.PointsDeVie);

        static float Echelle => Time.timeScale;

        // ------------------------------- la salle jouée jusqu'à son dernier pillard

        internal sealed class JusquAuDernier
        {
            // Le temps de la dernière image jouée.
            public double Temps;
            // Une image a vu la dernière vague entière encore dans la neige, et rien d'autre en vie.
            public bool NeigeEprouvee;
            public int Chutes;
            public readonly List<string> Fautes = new List<string>();
        }

        // Joue la salle, le héros immobile dans le cercle et soigné à chaque image : un pillard sorti de la neige tombe tous
        // les deux temps, et tout ce qui est dehors tombe à l'image où la dernière vague entre. S'arrête à l'image où il ne
        // reste qu'un pillard, sorti de la neige, toutes les vagues parties. Chaque image avant doit laisser le temps entier.
        internal static JusquAuDernier JouerJusquAuDernier(SalleLivreeEnEssai essai, CameraDuHeros suiveuse = null)
        {
            var releve = new JusquAuDernier();
            var salle = essai.Salle;
            essai.PlacerLeHerosDansLeCercle();
            long ouverture = -1;
            double derniereChute = double.NegativeInfinity;
            bool derniereVagueVue = false;
            for (int i = 0; ; i++)
            {
                double t = TEMPS_DE_L_ENTREE + i * PAS;
                releve.Temps = t;
                if (ouverture >= 0 && t > ouverture + TEMPS_MAX)
                {
                    releve.Fautes.Add("la salle n'arrive pas à son dernier pillard en " + TEMPS_MAX + " temps");
                    return releve;
                }
                Image(essai, t, suiveuse);
                if (ouverture < 0)
                {
                    ouverture = salle.TempsDOuverture;
                    Assert.That(ouverture, Is.GreaterThanOrEqualTo(0), "le héros dans le cercle ne lance pas la salle");
                }
                string quand = "au temps " + t.ToString("0.###");
                if (Echelle != 1f || salle.Fin.EnCours)
                    releve.Fautes.Add(quand + " : le temps du jeu vaut " + Echelle + " alors que " + salle.EnnemisVivants + " pillard(s) vivent et " +
                        (salle.NombreDeVagues - salle.VaguesParties) + " vague(s) restent à partir");
                if (salle.Etat == EtatDeLaSalle.Nettoyee)
                {
                    releve.Fautes.Add(quand + " : la salle est nettoyée avant son dernier pillard");
                    return releve;
                }
                bool toutesParties = salle.VaguesParties == salle.NombreDeVagues;
                if (toutesParties && salle.EnnemisVivants > 0 && salle.Ennemis.All(e => e.SortDuSol)) releve.NeigeEprouvee = true;
                if (toutesParties && salle.EnnemisVivants == 1 && salle.Ennemis[0].Touchable) return releve;
                if (toutesParties && !derniereVagueVue)
                {
                    // La dernière vague vient d'entrer, dans la neige : tout ce qui est dehors tombe, elle seule reste en vie.
                    derniereVagueVue = true;
                    foreach (var dehors in salle.Ennemis.Where(e => e != null && e.Touchable).ToList())
                    {
                        Abattre(essai, dehors);
                        releve.Chutes++;
                    }
                    derniereChute = t;
                    continue;
                }
                if (t - derniereChute < TEMPS_ENTRE_DEUX_CHUTES || (toutesParties && salle.EnnemisVivants <= 1)) continue;
                var touchable = salle.Ennemis.FirstOrDefault(e => e != null && e.Touchable);
                if (touchable == null) continue;
                Abattre(essai, touchable);
                releve.Chutes++;
                derniereChute = t;
            }
        }

        // Joue la salle jusqu'à son dernier pillard, l'abat, et joue l'image qui suit : celle du nettoyage. Rend son temps.
        static double Nettoyer(SalleLivreeEnEssai essai, CameraDuHeros suiveuse = null)
        {
            var releve = JouerJusquAuDernier(essai, suiveuse);
            Assert.That(releve.Fautes, Is.Empty, string.Join("\n", releve.Fautes.Take(20)));
            Abattre(essai, essai.Salle.Ennemis[0]);
            double t = releve.Temps + PAS;
            Image(essai, t, suiveuse);
            Assert.That(essai.Salle.Etat, Is.EqualTo(EtatDeLaSalle.Nettoyee), "le dernier pillard abattu, la salle n'est pas nettoyée");
            return t;
        }

        // L'échelle que la règle donne `e` secondes réelles après le nettoyage, recalculée des réglages bornés : le facteur,
        // puis le retour à 1 en ligne droite pendant les dernières secondes de la durée, puis 1.
        static float EchelleAttendue(ReglagesDeLaSalle r, double e)
        {
            float d = r.DureeDuRalenti;
            float retour = r.DureeDuRetourDuRalenti;
            if (e >= d) return 1f;
            if (e <= d - retour) return r.FacteurDuRalenti;
            return r.FacteurDuRalenti + (1f - r.FacteurDuRalenti) * (float)((e - (d - retour)) / retour);
        }

        // ------------------------------- quand la fin part

        // Rouge d'abord : le temps reste entier à chaque pillard abattu sauf le dernier, et pendant que la dernière vague est
        // encore dans la neige ; il ralentit au facteur à l'image du dernier.
        [Test]
        public void LeTempsResteEntierTantQuUnPillardVitEtRalentitALImageDuDernier()
        {
            using (var essai = Essai())
            {
                var releve = JouerJusquAuDernier(essai);
                Assert.That(releve.Fautes, Is.Empty, string.Join("\n", releve.Fautes.Take(20)));
                Assert.That(releve.Chutes, Is.EqualTo(CHUTES_AVANT_LE_DERNIER), "tous les pillards sauf un ne sont pas tombés : le test ne prouve rien");
                Assert.That(releve.NeigeEprouvee, Is.True, "aucune image n'a vu la dernière vague seule dans la neige : le test ne prouve rien");

                Abattre(essai, essai.Salle.Ennemis[0]);
                Image(essai, releve.Temps + PAS);
                Assert.That(essai.Salle.Etat, Is.EqualTo(EtatDeLaSalle.Nettoyee));
                Assert.That(essai.Salle.Fin.EnCours, Is.True, "le dernier pillard abattu ne fait pas partir la fin de salle");
                Assert.That(Echelle, Is.EqualTo(essai.Salle.reglages.FacteurDuRalenti).Within(1e-6f), "à l'image du dernier, le temps du jeu n'est pas au facteur du ralenti");
                Assert.That(Echelle, Is.LessThan(1f), "le facteur livré ne ralentit rien : le test ne prouve rien");
            }
        }

        // Le dernier pillard abattu par un coup renvoyé, la parade pressée sur le temps de sa frappe : la fin part de même.
        [Test]
        public void LeDernierPillardAbattuParUnRenvoiFinitAussiLaSalle()
        {
            using (var essai = Essai())
            {
                var releve = JouerJusquAuDernier(essai);
                Assert.That(releve.Fautes, Is.Empty, string.Join("\n", releve.Fautes.Take(20)));
                var dernier = essai.Salle.Ennemis[0];
                float renvoi = dernier.reglages.degatsDuRenvoi;
                Assert.That(renvoi, Is.GreaterThan(0), "le renvoi ne retire rien au pillard : le test ne prouve rien");
                float vie = dernier.Automate.PointsDeVie;
                if (vie > renvoi / 2) dernier.Encaisser(essai.Heros.reglages, vie - renvoi / 2);
                Assert.That(dernier.Automate.PointsDeVie, Is.GreaterThan(0).And.LessThanOrEqualTo(renvoi), "le pillard ne tombe pas d'un renvoi : le test ne prouve rien");

                IssueDuCoup? issue = null;
                dernier.UnCoupEstResolu += i => issue = i;
                double t = releve.Temps;
                long frappe = -1;
                for (int i = 0; i < TEMPS_MAX * SalleLivreeEnEssai.IMAGES_PAR_TEMPS && frappe < 0; i++)
                {
                    // L'attaque annoncée ne vaut que dans l'état Annonce.
                    if (dernier.Automate.Etat == EtatDeLEnnemi.Annonce && dernier.Automate.Attaque.Frappe > t + PAS) frappe = dernier.Automate.Attaque.Frappe;
                    else Image(essai, t += PAS);
                }
                Assert.That(frappe, Is.GreaterThan(0), "le dernier pillard n'annonce aucun coup");
                while (t + PAS < frappe - 1e-9) Image(essai, t += PAS);
                Assert.That(issue, Is.Null, "le coup s'est résolu avant sa frappe");

                essai.PoserLHorloge(frappe);
                Assert.That(essai.Heros.Commander(ActionDuHeros.Parade), Is.True, "la parade est refusée");
                Assert.That(essai.Heros.TempsDeLaDerniereParade, Is.EqualTo(frappe), "la parade n'est pas sur le temps de la frappe : le test ne prouve rien");
                t = frappe;
                for (int i = 0; i < 4 * SalleLivreeEnEssai.IMAGES_PAR_TEMPS && essai.Salle.Etat != EtatDeLaSalle.Nettoyee; i++, t += PAS) Image(essai, t);

                Assert.That(issue, Is.EqualTo(IssueDuCoup.Renvoye), "le coup du dernier pillard n'est pas renvoyé : le test ne prouve rien");
                Assert.That(dernier.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Tombe), "le renvoi n'abat pas le dernier pillard");
                Assert.That(essai.Salle.Etat, Is.EqualTo(EtatDeLaSalle.Nettoyee), "le dernier pillard renvoyé à terre, la salle n'est pas nettoyée");
                Assert.That(essai.Salle.Fin.EnCours, Is.True, "le dernier pillard abattu d'un renvoi ne fait pas partir la fin de salle");
                Assert.That(Echelle, Is.EqualTo(essai.Salle.reglages.FacteurDuRalenti).Within(TOLERANCE_DE_L_ECHELLE));
            }
        }

        // Un ultime qui vide la première vague d'un coup : une vague reste à partir, rien ne ralentit, et la deuxième arrive.
        [Test]
        public void UnUltimeQuiVideLaPremiereVagueNeRalentitRienEtLaDeuxiemeArrive()
        {
            using (var essai = Essai())
            {
                var salle = essai.Salle;
                var heros = essai.Heros;
                var r = heros.reglages;
                essai.PlacerLeHerosDansLeCercle();
                double t = TEMPS_DE_L_ENTREE;
                for (int i = 0; ; i++, t += PAS)
                {
                    Assert.That(i, Is.LessThan(TEMPS_MAX * SalleLivreeEnEssai.IMAGES_PAR_TEMPS), "la première vague ne sort jamais de la neige");
                    Image(essai, t);
                    Assert.That(salle.VaguesParties, Is.LessThanOrEqualTo(1), "la deuxième vague part avant que la première soit dehors : le test ne prouve rien");
                    if (salle.VaguesParties == 1 && salle.Ennemis.All(e => e.Touchable)) break;
                }
                var vague = salle.Ennemis.ToList();
                Assert.That(vague, Has.Count.GreaterThan(1), "la première vague n'a qu'un pillard : l'ultime ne la vide pas d'un coup");

                for (int k = 0; k < r.chargeMaximaleDeLUltime && !heros.Automate.UltimePret; k++) heros.Automate.Charger();
                Assert.That(heros.Automate.UltimePret, Is.True, "l'ultime ne se charge pas");
                float degats = heros.DegatsDe(ActionDuHeros.Ultime);
                var ici = heros.transform.position;
                for (int k = 0; k < vague.Count; k++)
                {
                    var ennemi = vague[k];
                    var sens = Quaternion.Euler(0, 360f * k / vague.Count, 0) * Vector3.forward;
                    var place = ici + sens * (r.rayonDeLUltime * 0.5f);
                    ennemi.Poser(new Vector3(place.x, ennemi.transform.position.y, place.z));
                    float vie = ennemi.Automate.PointsDeVie;
                    if (vie > degats / 2) ennemi.Encaisser(r, vie - degats / 2);
                }
                Physics.SyncTransforms();
                Assert.That(vague.All(e => e.Touchable), Is.True, "un pillard est tombé avant l'ultime : le test ne prouve rien");

                Assert.That(heros.Commander(ActionDuHeros.Ultime), Is.True, "l'ultime chargé est refusé");
                float pas = (float)(essai.DureeDUnTemps * PAS);
                for (int k = 0; k < TEMPS_MAX && vague.Any(e => e.Automate.Etat != EtatDeLEnnemi.Tombe); k++) heros.Avancer(pas);
                Assert.That(vague.All(e => e.Automate.Etat == EtatDeLEnnemi.Tombe), Is.True, "l'ultime ne vide pas la première vague : le test ne prouve rien");
                Assert.That(salle.EnnemisVivants, Is.EqualTo(0));

                Image(essai, t += PAS);
                Assert.That(Echelle, Is.EqualTo(1f), "la première vague vidée d'un ultime, le temps du jeu ralentit alors qu'une vague reste à partir");
                Assert.That(salle.Fin.EnCours, Is.False);
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "la salle se croit nettoyée alors qu'une vague reste");
                Assert.That(salle.VaguesParties, Is.EqualTo(2), "la deuxième vague n'arrive pas");
                Assert.That(salle.EnnemisVivants, Is.GreaterThan(0));
                for (int k = 0; k < SalleLivreeEnEssai.IMAGES_PAR_TEMPS; k++)
                {
                    Image(essai, t += PAS);
                    Assert.That(Echelle, Is.EqualTo(1f), "la deuxième vague en jeu, le temps du jeu ralentit");
                }
            }
        }

        // La halte est nettoyée d'avance, sans qu'aucun ennemi tombe : rien n'y ralentit.
        [Test]
        public void LaHalteNeRalentitJamais()
        {
            using (var essai = Essai())
            {
                essai.PlacerLeHerosDansLeCercle();
                double t = TEMPS_DE_L_ENTREE;
                Image(essai, t);
                essai.Salle.OuvrirLaHalte(1);
                for (int k = 0; k < 4 * SalleLivreeEnEssai.IMAGES_PAR_TEMPS; k++)
                {
                    Image(essai, t += PAS);
                    Assert.That(essai.Salle.Etat, Is.EqualTo(EtatDeLaSalle.Nettoyee), "la halte n'est pas nettoyée : le test ne prouve rien");
                    Assert.That(Echelle, Is.EqualTo(1f), "la halte ralentit le temps du jeu");
                    Assert.That(essai.Salle.Fin.EnCours, Is.False);
                }
            }
        }

        // ------------------------------- la durée et les bornes

        // Le ralenti suit la règle image après image, lue sur l'horloge audio : le facteur, le retour, puis le temps entier
        // dès que sa durée est passée, et jamais avant.
        [Test]
        public void LeRalentiDureAuPlusSaDureeSurLHorlogeAudioPuisRendLeTempsEntier()
        {
            using (var essai = Essai())
            {
                var r = essai.Salle.reglages;
                double nettoyage = Nettoyer(essai);
                Assert.That(r.DureeDuRetourDuRalenti, Is.GreaterThan(0).And.LessThan(r.DureeDuRalenti), "le retour livré ne laisse pas voir le facteur puis le retour : le test ne prouve rien");
                var fautes = new List<string>();
                int auFacteur = 0, auRetour = 0;
                bool fini = false;
                for (double t = nettoyage; !fini; t += PAS)
                {
                    if (t > nettoyage) Image(essai, t);
                    double e = (t - nettoyage) * essai.DureeDUnTemps;
                    string quand = e.ToString("0.####") + " s après le nettoyage";
                    if (e < r.DureeDuRalenti - 1e-4)
                    {
                        if (!essai.Salle.Fin.EnCours) fautes.Add(quand + " : le ralenti est fini avant sa durée");
                        float attendue = EchelleAttendue(r, e);
                        if (Mathf.Abs(Echelle - attendue) > TOLERANCE_DE_L_ECHELLE) fautes.Add(quand + " : le temps du jeu vaut " + Echelle + ", pas " + attendue);
                        if (Mathf.Abs(Echelle - r.FacteurDuRalenti) <= TOLERANCE_DE_L_ECHELLE) auFacteur++;
                        else if (Echelle > r.FacteurDuRalenti && Echelle < 1f) auRetour++;
                    }
                    else if (e > r.DureeDuRalenti + 1e-4)
                    {
                        if (essai.Salle.Fin.EnCours || Echelle != 1f) fautes.Add(quand + " : le temps du jeu vaut " + Echelle + " après la durée du ralenti");
                        fini = e > r.DureeDuRalenti + essai.DureeDUnTemps;
                    }
                }
                Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
                Assert.That(auFacteur, Is.GreaterThan(1), "aucune image au facteur du ralenti : le test ne prouve rien");
                Assert.That(auRetour, Is.GreaterThan(1), "aucune image dans le retour : le test ne prouve rien");
            }
        }

        // Un facteur, une durée, un retour, une approche et une sortie de la récompense réglés au-delà de leur borne y sont
        // ramenés ; joué, le ralenti tombe au plancher du facteur, finit au plafond de la durée, et la caméra ne passe pas sous
        // le plancher de l'approche.
        [Test]
        public void UnReglageAuDelaDeSaBorneYEstRamene()
        {
            var hors = Copie();
            hors.dureeDuRetourDuRalenti = 10;
            hors.tempsDApparitionDeLaRecompense = 9;
            hors.facteurDuRalenti = 0.01f;
            hors.dureeDuRalenti = 5;
            hors.approcheDeLaCamera = 0.1f;
            Assert.That(hors.FacteurDuRalenti, Is.EqualTo(hors.facteurMinimalDuRalenti), "un facteur sous son plancher n'y est pas ramené");
            Assert.That(hors.DureeDuRalenti, Is.EqualTo(hors.dureeMaximaleDuRalenti), "une durée au-delà de son plafond n'y est pas ramenée");
            Assert.That(hors.DureeDuRetourDuRalenti, Is.EqualTo(hors.DureeDuRalenti), "un retour plus long que la durée n'y est pas ramené");
            Assert.That(hors.ApprocheDeLaCamera, Is.EqualTo(hors.approcheMinimaleDeLaCamera), "une approche sous son plancher n'y est pas ramenée");
            Assert.That(hors.TempsDApparitionDeLaRecompense, Is.EqualTo(hors.tempsMaximalDApparitionDeLaRecompense), "une sortie au-delà de son plafond n'y est pas ramenée");
            Assert.That(hors.facteurMinimalDuRalenti, Is.GreaterThan(0).And.LessThan(1), "le plancher livré du facteur n'est pas un ralenti");

            var reglages = Copie();
            reglages.facteurDuRalenti = 0.01f;
            reglages.dureeDuRalenti = 5;
            reglages.approcheDeLaCamera = 0.1f;
            using (var essai = Essai(reglages))
            {
                var suiveuse = PoserLaCamera(essai);
                var ecart = suiveuse.Ecart;
                double nettoyage = Nettoyer(essai, suiveuse);
                Assert.That(Echelle, Is.EqualTo(reglages.facteurMinimalDuRalenti).Within(1e-6f), "le facteur réglé sous son plancher n'y est pas ramené en jeu");
                float plusPres = 1f;
                double derniere = -1;
                double t = nettoyage;
                for (int k = 0; essai.Salle.Fin.EnCours; k++)
                {
                    Assert.That(k, Is.LessThan(TEMPS_MAX * SalleLivreeEnEssai.IMAGES_PAR_TEMPS), "le ralenti ne finit pas");
                    derniere = (t - nettoyage) * essai.DureeDUnTemps;
                    Image(essai, t += PAS, suiveuse);
                    plusPres = Mathf.Min(plusPres, suiveuse.Ecart.magnitude / ecart.magnitude);
                }
                Assert.That(derniere, Is.LessThan(reglages.dureeMaximaleDuRalenti), "le ralenti court au-delà du plafond de sa durée");
                Assert.That(derniere, Is.GreaterThan(reglages.dureeMaximaleDuRalenti - essai.DureeDUnTemps * PAS - 1e-4), "le ralenti finit avant le plafond de sa durée : la durée réglée n'y est pas ramenée");
                Assert.That(Echelle, Is.EqualTo(1f));
                Assert.That(plusPres, Is.GreaterThanOrEqualTo(reglages.approcheMinimaleDeLaCamera - TOLERANCE_DE_LA_CAMERA), "la caméra passe sous le plancher de son approche");
                Assert.That(plusPres, Is.LessThanOrEqualTo(reglages.approcheMinimaleDeLaCamera + TOLERANCE_DE_LA_CAMERA), "la caméra ne s'approche pas jusqu'au plancher : le test ne prouve rien");
            }
        }

        // ------------------------------- ce qui le lève

        // Pendant le ralenti, une attaque pressée part à son image sans le lever ; le dash pressé ensuite part, et lève le
        // ralenti dans l'appel même.
        [Test]
        public void UneAttaquePartASonImageEtLeDashLeveLeRalentiASonImage()
        {
            using (var essai = Essai())
            {
                double t = Nettoyer(essai);
                Image(essai, t += PAS);
                Assert.That(essai.Salle.Fin.EnCours, Is.True, "le ralenti ne court plus : le test ne prouve rien");
                Assert.That(essai.Heros.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros n'est pas libre : le test ne prouve rien");

                Assert.That(essai.Heros.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "l'attaque pressée pendant le ralenti ne part pas");
                Assert.That(essai.Heros.Automate.Etat, Is.Not.EqualTo(EtatDuHeros.Libre), "l'attaque ne part pas à l'image où elle est pressée");
                Assert.That(essai.Salle.Fin.EnCours, Is.True, "l'attaque lève le ralenti");
                Assert.That(Echelle, Is.LessThan(1f));

                Assert.That(essai.Heros.Commander(ActionDuHeros.Dash), Is.True, "le dash pressé pendant le ralenti ne part pas");
                Assert.That(essai.Heros.Automate.Etat, Is.EqualTo(EtatDuHeros.Dash), "le dash ne part pas à l'image où il est pressé");
                Assert.That(Echelle, Is.EqualTo(1f), "le dash ne lève pas le ralenti à son image");
                Assert.That(essai.Salle.Fin.EnCours, Is.False);
                for (int k = 0; k < 2; k++)
                {
                    Image(essai, t += PAS);
                    Assert.That(Echelle, Is.EqualTo(1f), "le temps du jeu ralentit de nouveau après le dash");
                }
            }
        }

        public enum Levee { Pause, Chute, Relance, Rejouer, Porte, Remise, Halte, Disparition }

        // Chacun rend le temps entier pendant le ralenti, et il le reste aux images suivantes : un temps resté ralenti échoue.
        [TestCase(Levee.Pause)]
        [TestCase(Levee.Chute)]
        [TestCase(Levee.Relance)]
        [TestCase(Levee.Rejouer)]
        [TestCase(Levee.Porte)]
        [TestCase(Levee.Remise)]
        [TestCase(Levee.Halte)]
        [TestCase(Levee.Disparition)]
        public void CeQuiRendLeTempsEntier(Levee levee)
        {
            using (var essai = Essai())
            {
                var salle = essai.Salle;
                var heros = essai.Heros;
                essai.PlacerLeHerosDansLeCercle();

                var relance = new GameObject("Relance d'essai").AddComponent<Relance>();
                aDetruire.Add(relance.gameObject);
                relance.heros = heros;
                relance.salle = salle;
                relance.Brancher();

                // La porte d'essai tourne le dos au cercle : le héros n'y passe que si on l'y pose.
                var porte = new GameObject("Porte d'essai").AddComponent<Porte>();
                aDetruire.Add(porte.gameObject);
                porte.transform.SetPositionAndRotation(essai.DansLeCercle + Vector3.back * 12, Quaternion.Euler(0, 180, 0));
                if (levee == Levee.Porte) salle.porte = porte;
                float echelleALaSortie = -1;
                salle.Sortir = () => echelleALaSortie = Echelle;

                double t = Nettoyer(essai);
                Assert.That(salle.Fin.EnCours, Is.True, "le ralenti ne court pas : le test ne prouve rien");
                Assert.That(Echelle, Is.LessThan(1f));

                t += PAS;
                switch (levee)
                {
                    case Levee.Pause:
                        heros.SuspendreLeCombat(true);
                        essai.Image(t);
                        break;
                    case Levee.Chute:
                        heros.Recevoir(heros.PointsDeVie);
                        Assert.That(heros.Tombe, Is.True, "le héros ne tombe pas : le test ne prouve rien");
                        essai.Image(t);
                        break;
                    case Levee.Relance:
                        relance.Relancer();
                        break;
                    case Levee.Rejouer:
                        Assert.That(relance.Rejouer(), Is.True, "« rejouer » ne rouvre pas la salle");
                        break;
                    case Levee.Porte:
                        Assert.That(porte.Ouverte, Is.True, "la porte de la salle nettoyée n'est pas ouverte : le test ne prouve rien");
                        heros.Placer(porte.transform.position + porte.transform.forward * 1.5f);
                        Physics.SyncTransforms();
                        essai.Image(t);
                        Assert.That(salle.PorteFranchie, Is.EqualTo(0), "le héros posé au-delà de la porte ne la franchit pas : le test ne prouve rien");
                        Assert.That(echelleALaSortie, Is.EqualTo(1f), "la porte franchie sort de la salle sur un temps ralenti");
                        break;
                    case Levee.Remise:
                        salle.Remettre();
                        break;
                    case Levee.Halte:
                        salle.OuvrirLaHalte(1);
                        break;
                    case Levee.Disparition:
                        Assert.That(DISPARAITRE, Is.Not.Null, "la fin de salle n'a plus d'OnDestroy : le test ne la fait pas disparaître");
                        DISPARAITRE.Invoke(salle.Fin, null);
                        break;
                }
                Assert.That(Echelle, Is.EqualTo(1f), levee + " ne rend pas le temps du jeu entier");
                Assert.That(salle.Fin.EnCours, Is.False, levee + " ne lève pas le ralenti");
                for (int k = 0; k < 2; k++)
                {
                    essai.Image(t += PAS);
                    Assert.That(Echelle, Is.EqualTo(1f), "après " + levee + ", le temps du jeu ralentit de nouveau");
                }
                heros.SuspendreLeCombat(false);
            }
        }

        // ------------------------------- l'horloge et la caméra

        // Ce qu'une image de l'essai lit sur l'horloge audio : ses échantillons, son temps, et les temps suspendus de la salle.
        static (long, long, long, EtatDeLaSalle) Lu(SalleLivreeEnEssai essai) =>
            (essai.Horloge.EchantillonsJoues, essai.Horloge.Horloge.TempsEnCours(essai.Horloge.EchantillonsJoues), essai.Salle.TempsSuspendus, essai.Salle.Etat);

        sealed class Lecture
        {
            public double Nettoyage;
            public readonly List<(long, long, long, EtatDeLaSalle)> Images = new List<(long, long, long, EtatDeLaSalle)>();
            public readonly List<(long, double, double, bool)> Jugements = new List<(long, double, double, bool)>();
            public readonly List<float> Echelles = new List<float>();
        }

        // Nettoie la salle avec `reglages`, puis joue la durée du ralenti livré et un temps de plus : chaque image relève ce
        // qu'elle lit, et une parade est pressée entre deux images, à un tiers d'image du temps de la quatrième.
        Lecture Lire(ReglagesDeLaSalle reglages)
        {
            Time.timeScale = 1f;
            var lecture = new Lecture();
            using (var essai = Essai(reglages))
            {
                essai.Heros.UnGesteEstJuge += g => lecture.Jugements.Add((g.Jugement.Indice, g.Jugement.EcartBrutMs, g.Jugement.EcartCorrigeMs, g.SurLeTemps));
                double t = Nettoyer(essai);
                lecture.Nettoyage = t;
                int images = (int)Math.Ceiling(PremierCoupTests.ReglagesLivres().dureeMaximaleDuRalenti / (essai.DureeDUnTemps * PAS)) + SalleLivreeEnEssai.IMAGES_PAR_TEMPS;
                for (int k = 0; k < images; k++)
                {
                    if (k > 0) Image(essai, t += PAS);
                    lecture.Images.Add(Lu(essai));
                    lecture.Echelles.Add(Echelle);
                    if (k != 3) continue;
                    essai.PoserLHorloge(t + PAS / 3);
                    Assert.That(essai.Heros.Commander(ActionDuHeros.Parade), Is.True, "la parade pressée pendant le ralenti ne part pas");
                    Assert.That(essai.Heros.Automate.Etat, Is.EqualTo(EtatDuHeros.Parade), "la parade ne part pas à l'image où elle est pressée");
                }
            }
            return lecture;
        }

        // Pendant le ralenti, l'horloge du morceau, les temps de combat de la salle et le jugement d'un geste sont ceux du même
        // essai dont le ralenti ne ralentit rien (son facteur et son plancher à 1).
        [Test]
        public void LeRalentiNeChangeNiLHorlogeNiLesTempsDeCombatNiLeJugement()
        {
            var entier = Copie();
            entier.facteurDuRalenti = 1;
            entier.facteurMinimalDuRalenti = 1;
            var ralenti = Lire(PremierCoupTests.ReglagesLivres());
            var sans = Lire(entier);
            Assert.That(ralenti.Echelles.Take(4), Has.All.LessThan(1f), "l'essai livré ne ralentit pas : le test ne prouve rien");
            Assert.That(sans.Echelles, Has.All.EqualTo(1f), "l'essai sans ralenti ralentit : le test ne prouve rien");
            Assert.That(sans.Nettoyage, Is.EqualTo(ralenti.Nettoyage), "les deux essais ne sont pas nettoyés au même temps : ils ne se comparent pas");
            Assert.That(ralenti.Jugements, Has.Count.EqualTo(1), "aucune parade jugée : le test ne prouve rien");
            Assert.That(ralenti.Images, Is.EqualTo(sans.Images), "le ralenti change ce que la salle lit sur l'horloge audio");
            Assert.That(ralenti.Jugements, Is.EqualTo(sans.Jugements), "le ralenti change le jugement d'un geste");
        }

        // La caméra s'approche dans l'axe de son écart, sans passer sous son approche, l'atteint, puis retrouve son écart et
        // sa place à la fin du ralenti.
        [Test]
        public void LaCameraSApprocheSansPasserSousSaBorneEtRetrouveSonEcart()
        {
            using (var essai = Essai())
            {
                var r = essai.Salle.reglages;
                var suiveuse = PoserLaCamera(essai);
                var releve = JouerJusquAuDernier(essai, suiveuse);
                Assert.That(releve.Fautes, Is.Empty, string.Join("\n", releve.Fautes.Take(20)));
                var ecart = suiveuse.Ecart;
                Assert.That(r.ApprocheDeLaCamera, Is.LessThan(1f), "l'approche livrée ne rapproche rien : le test ne prouve rien");

                Abattre(essai, essai.Salle.Ennemis[0]);
                double t = releve.Temps;
                float plusPres = 1f;
                var fautes = new List<string>();
                for (int k = 0; k == 0 || essai.Salle.Fin.EnCours; k++)
                {
                    Assert.That(k, Is.LessThan(TEMPS_MAX * SalleLivreeEnEssai.IMAGES_PAR_TEMPS), "le ralenti ne finit pas");
                    Image(essai, t += PAS, suiveuse);
                    float part = suiveuse.Ecart.magnitude / ecart.magnitude;
                    plusPres = Mathf.Min(plusPres, part);
                    string quand = "au temps " + t.ToString("0.###");
                    if (part < r.ApprocheDeLaCamera - TOLERANCE_DE_LA_CAMERA) fautes.Add(quand + " : la caméra est à " + part + " de son écart, sous son approche");
                    if (part > 1f + TOLERANCE_DE_LA_CAMERA) fautes.Add(quand + " : la caméra s'éloigne, à " + part + " de son écart");
                    if (Vector3.Cross(suiveuse.Ecart.normalized, ecart.normalized).magnitude > TOLERANCE_DE_LA_CAMERA) fautes.Add(quand + " : la caméra quitte l'axe de son écart");
                }
                Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
                Assert.That(plusPres, Is.LessThanOrEqualTo(r.ApprocheDeLaCamera + TOLERANCE_DE_LA_CAMERA), "la caméra ne s'approche pas jusqu'à son approche");

                Image(essai, t += PAS, suiveuse);
                Assert.That(Vector3.Distance(suiveuse.Ecart, ecart), Is.LessThan(TOLERANCE_DE_LA_CAMERA), "la caméra ne retrouve pas son écart après le ralenti");
                Assert.That(Vector3.Distance(suiveuse.transform.position, essai.Heros.transform.position + ecart), Is.LessThan(TOLERANCE_DE_LA_CAMERA), "la caméra ne retrouve pas sa place");
            }
        }
    }
}
