using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Larsen.Tests
{
    // Le passage d'une porte, sur la scène d'essai de la run : le héros franchit une porte ouverte, le voile se ferme en
    // `tempsDeFermeture`, la salle change au plus noir, et le voile se lève en `tempsDOuverture`.
    //   - Un relevé par image note l'instant de l'horloge audio (les échantillons joués sur tous les morceaux), si le combat
    //     est suspendu, l'opacité du voile et le lieu de la run (son état, son rang, le fichier de la salle). Le juge du
    //     relevé est écrit à part du jeu : il compte les instants de combat sans ceux des images suspendues, et veut la
    //     salle changée à l'image du plus noir, la fermeture passée à une image près, puis le voile levé, l'ouverture passée
    //     à une image près. Il voit une salle qui change avant le noir, et un relevé sans passage échoue.
    //   - Rouge d'abord, à 30, 60 et 144 images par seconde sur l'horloge simulée.
    //   - La pause en plein passage le fige ; le héros dashe pendant la fermeture et pendant l'ouverture ; il garde tout.
    //   - La porte de la halte (le soin au plus noir), la sortie de la halte et la porte du boss (engagé au plus noir, le
    //     voile levé sur les temps de son morceau) passent par le voile.
    //   - La relance en plein passage lève le voile à l'image même ; le passage compte dans la durée de la run.
    public class PassageDUnePorteTests : RunEnSceneEnEssai
    {
        // Une image du relevé d'un passage.
        public struct ImageDuPassage
        {
            // Le temps du morceau posé à cette image.
            public double temps;
            // L'instant de l'horloge audio : les échantillons joués sur tous les morceaux, en secondes.
            public double instant;
            public bool suspendu;
            // Le morceau qui joue a fait entendre son premier échantillon.
            public bool commence;
            public float opacite;
            // L'état de la run, son rang et le fichier de la salle.
            public string lieu;
            public int vie;
            public bool bossEngage;
        }

        // L'écart toléré sur un instant : deux échantillons, l'arrondi de l'horloge audio de part et d'autre.
        const double ECART_S = 2.0 / FREQUENCE;
        // Une borne au nombre d'images d'un passage : bien au-delà de ce que dure un passage à 144 images par seconde.
        const int IMAGES_MAX = 4000;

        // Les fautes du relevé d'un passage. `fermeture` et `ouverture` sont en secondes de combat, `image` la durée d'une
        // image. Les instants de combat sont ceux de l'horloge audio, sans l'écart qui mène à une image suspendue.
        public static List<string> FautesDuPassage(IReadOnlyList<ImageDuPassage> releve, double fermeture, double ouverture, double image)
        {
            var fautes = new List<string>();
            if (releve == null || releve.Count == 0)
            {
                fautes.Add("le relevé est vide : il ne prouve rien");
                return fautes;
            }
            if (!releve.Any(i => i.opacite > 0)) fautes.Add("aucun passage : le voile ne tombe à aucune image");
            var combat = new double[releve.Count];
            for (int i = 1; i < releve.Count; i++)
                combat[i] = combat[i - 1] + (releve[i].suspendu ? 0 : releve[i].instant - releve[i - 1].instant);

            int change = -1;
            for (int i = 1; i < releve.Count && change < 0; i++)
                if (releve[i].lieu != releve[0].lieu) change = i;
            if (change < 0)
            {
                fautes.Add("la salle ne change pas : « " + releve[0].lieu + " » du début à la fin");
                return fautes;
            }
            if (releve[change].opacite < 1 - 1e-4f)
                fautes.Add("la salle change avant le plus noir, le voile à " + releve[change].opacite.ToString("F3") + " (image " + change + ")");
            double fermee = combat[change] - combat[0];
            if (fermee < fermeture - ECART_S || fermee > fermeture + image + ECART_S)
                fautes.Add("la salle change " + fermee.ToString("F4") + " s de combat après la porte, et non " + fermeture.ToString("F4") + " s à une image près");
            for (int i = 1; i < change; i++)
            {
                if (releve[i].opacite < releve[i - 1].opacite - 1e-4f) fautes.Add("le voile remonte pendant la fermeture (image " + i + ")");
                if (releve[i].opacite >= 1 - 1e-4f) fautes.Add("le voile est entier avant que la salle change (image " + i + ")");
            }

            int leve = -1;
            for (int i = change + 1; i < releve.Count && leve < 0; i++)
                if (releve[i].opacite <= 0) leve = i;
            if (leve < 0)
            {
                fautes.Add("le voile ne se lève pas après le plus noir");
                return fautes;
            }
            double ouvert = combat[leve] - combat[change];
            if (ouvert < ouverture - ECART_S || ouvert > ouverture + image + ECART_S)
                fautes.Add("le voile se lève " + ouvert.ToString("F4") + " s de combat après le plus noir, et non " + ouverture.ToString("F4") + " s à une image près");
            for (int i = change + 1; i < leve; i++)
                if (releve[i].opacite > releve[i - 1].opacite + 1e-4f) fautes.Add("le voile retombe pendant l'ouverture (image " + i + ")");
            for (int i = change + 1; i < releve.Count; i++)
                if (releve[i].lieu != releve[change].lieu) fautes.Add("la salle change une seconde fois (image " + i + ")");
            return fautes;
        }

        string Lieu() => run.Partie ? run.Run.Etat + " " + run.NumeroDeLaSalle + " " + salle.fichier.name : "aucune run";

        ImageDuPassage Relever() => new ImageDuPassage
        {
            temps = atteint,
            instant = horloge.EchantillonsDeTousLesMorceaux / (double)FREQUENCE,
            suspendu = controle.CombatSuspendu,
            commence = horloge.Commence,
            opacite = run.OpaciteDuVoile,
            lieu = Lieu(),
            vie = controle.PointsDeVie,
            bossEngage = boss.Engage,
        };

        // Pose le héros au-delà de la porte `indice`, puis joue une image toutes les `image` secondes du morceau qui joue,
        // jusqu'au voile levé ; `avant(i)` se fait avant l'image `i`. Rend le relevé, l'image de la porte en premier.
        List<ImageDuPassage> Passer(int indice, double image, Action<int> avant = null)
        {
            var cible = indice == 0 ? porte : secondePorte;
            Assert.That(cible.Ouverte, Is.True, "la porte " + indice + " est fermée : le héros ne peut pas la passer");
            controle.Placer(cible.transform.position + Vector3.forward * 1.5f);
            Physics.SyncTransforms();
            Image(atteint + image / DureeDUnTempsEnCours);
            Assert.That(run.EnPassage, Is.True, "le héros au-delà de la porte ne lance pas le passage");
            var releve = new List<ImageDuPassage> { Relever() };
            for (int i = 1; run.EnPassage; i++)
            {
                Assert.That(i, Is.LessThan(IMAGES_MAX), "le passage ne finit pas");
                avant?.Invoke(i);
                Image(atteint + image / DureeDUnTempsEnCours);
                releve.Add(Relever());
            }
            return releve;
        }

        double Fermeture => reglagesDeLaRun.tempsDeFermeture * DureeDUnTempsEnCours;
        double Ouverture => reglagesDeLaRun.tempsDOuverture * DureeDUnTempsEnCours;

        static int Changement(IReadOnlyList<ImageDuPassage> releve)
        {
            for (int i = 1; i < releve.Count; i++)
                if (releve[i].lieu != releve[0].lieu) return i;
            return -1;
        }

        // ------------------------------- la salle change au plus noir

        // Rouge d'abord : à 30, 60 et 144 images par seconde, la salle nettoyée passée, la salle suivante est chargée à
        // l'image du plus noir, un demi-temps de combat après la porte à une image près, et s'ouvre sur le temps qui suit ;
        // le voile est levé un demi-temps plus tard. Le juge voit le même relevé faussé : la salle changée une image avant le
        // noir, ou trois images trop tard ; un relevé sans voile, ou vide, échoue.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void LaSalleChangeAuPlusNoirUnDemiTempsApresLaPorteEtLeVoileSeLeveUnDemiTempsPlusTard(int imagesParSeconde)
        {
            double image = 1.0 / imagesParSeconde;
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Nettoyer();
            string avant = salle.fichier.name;
            double fermeture = Fermeture, ouverture = Ouverture;
            Assert.That(fermeture, Is.GreaterThan(image * 3), "la fermeture tient en trois images : le test ne prouve rien");

            var releve = Passer(0, image);
            var fautes = FautesDuPassage(releve, fermeture, ouverture, image);
            Assert.That(fautes, Is.Empty, "le passage à " + imagesParSeconde + " images par seconde est faux :\n" + string.Join("\n", fautes));
            int change = Changement(releve);
            Assert.That(salle.fichier.name, Is.Not.EqualTo(avant).And.EqualTo(run.Run.Salle), "la salle suivante n'est pas chargée");
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "la salle suivante n'est pas ouverte");
            Assert.That(salle.TempsDOuverture, Is.EqualTo(OuvertureApres(releve[change].temps)), "la salle suivante ne s'ouvre pas sur le temps qui suit le plus noir");
            Assert.That(controle.EntreesCoupees, Is.False, "le passage coupe les entrées");

            var tot = releve.ToList();
            var deplacee = tot[change - 1];
            deplacee.lieu = tot[change].lieu;
            tot[change - 1] = deplacee;
            Assert.That(FautesDuPassage(tot, fermeture, ouverture, image).Any(f => f.Contains("avant le plus noir")), Is.True, "une salle changée une image avant le noir n'est pas vue");

            var tard = releve.ToList();
            for (int i = change; i < change + 3 && i < tard.Count; i++)
            {
                var retardee = tard[i];
                retardee.lieu = tard[0].lieu;
                tard[i] = retardee;
            }
            Assert.That(FautesDuPassage(tard, fermeture, ouverture, image), Is.Not.Empty, "une salle changée trois images trop tard n'est pas vue");

            var sansVoile = releve.Select(i => { i.opacite = 0; return i; }).ToList();
            Assert.That(FautesDuPassage(sansVoile, fermeture, ouverture, image).Any(f => f.Contains("aucun passage")), Is.True, "un relevé sans passage n'échoue pas");
            Assert.That(FautesDuPassage(new List<ImageDuPassage>(), fermeture, ouverture, image), Is.Not.Empty, "un relevé vide n'échoue pas");
        }

        // ------------------------------- la pause, le dash

        // La pause ouverte en pleine fermeture fige le passage : ni l'opacité ni la salle ne bougent pendant deux temps ;
        // fermée, le passage reprend où il en était, et la salle change au plus noir, la fermeture comptée sans la pause.
        [Test]
        public void LaPauseOuverteEnPleinPassageLeFige()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Nettoyer();
            int imagesDePause = (int)(2 / PAS);
            float figee = -1;
            string lieuFige = null;
            bool repris = false;
            var releve = Passer(0, PAS * DureeDUnTempsEnCours, i =>
            {
                if (i == 2)
                {
                    figee = run.OpaciteDuVoile;
                    lieuFige = Lieu();
                    Assert.That(figee, Is.GreaterThan(0f).And.LessThan(1f), "la pause ne s'ouvre pas en pleine fermeture : le test ne prouve rien");
                    controle.SuspendreLeCombat(true);
                }
                else if (i > 2 && i <= 2 + imagesDePause)
                {
                    Assert.That(run.OpaciteDuVoile, Is.EqualTo(figee), "le voile bouge sous la pause");
                    Assert.That(Lieu(), Is.EqualTo(lieuFige), "la salle change sous la pause");
                    if (i == 2 + imagesDePause)
                    {
                        controle.SuspendreLeCombat(false);
                        repris = true;
                    }
                }
            });
            Assert.That(repris, Is.True, "la pause ne s'est pas refermée en plein passage : le test ne prouve rien");
            var fautes = FautesDuPassage(releve, Fermeture, Ouverture, PAS * DureeDUnTemps);
            Assert.That(fautes, Is.Empty, "le passage sous la pause est faux :\n" + string.Join("\n", fautes));
            Assert.That(releve.Count(i => i.suspendu), Is.EqualTo(imagesDePause), "le relevé n'a pas vu la pause : le test ne prouve rien");
        }

        // Le héros dashe pendant la fermeture et pendant l'ouverture : la pression du bouton le fait dasher dans l'image ;
        // les entrées ne sont jamais coupées.
        [Test]
        public void LeHerosDashePendantLaFermetureEtPendantLOuverture()
        {
            var manette = InputSystem.AddDevice<Gamepad>();
            // Hors du jeu lancé, le héros n'active pas ses entrées de lui-même.
            controle.Entrees.Activer();
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Nettoyer();
            bool pendantLaFermeture = false, pendantLOuverture = false;
            Passer(0, IMAGE_S, i =>
            {
                Assert.That(controle.EntreesCoupees, Is.False, "le passage coupe les entrées, image " + i);
                var phase = run.PhaseDuPassage;
                bool aFaire = (phase == PhaseDuPassage.Fermeture && !pendantLaFermeture && run.OpaciteDuVoile > 0)
                              || (phase == PhaseDuPassage.Ouverture && !pendantLOuverture && run.OpaciteDuVoile < 1);
                if (!aFaire) return;
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros n'est pas libre avant de dasher : le test ne prouve rien");
                Press(manette.buttonSouth);
                controle.JouerUneImage(IMAGE_S);
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Dash), "le dash ne part pas dans l'image où il est pressé, pendant le passage (" + phase + ")");
                Release(manette.buttonSouth);
                for (int pas = 0; pas < 2000 && controle.Automate.Etat != EtatDuHeros.Libre; pas++) controle.Avancer(0.01f);
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros ne redevient pas libre après le dash");
                if (phase == PhaseDuPassage.Fermeture) pendantLaFermeture = true;
                else pendantLOuverture = true;
            });
            Assert.That(pendantLaFermeture, Is.True, "le héros n'a pas dashé pendant la fermeture");
            Assert.That(pendantLOuverture, Is.True, "le héros n'a pas dashé pendant l'ouverture");
        }

        // ------------------------------- le héros garde tout

        // Le voile levé, le héros a gardé sa vie, la charge de son ultime, la valeur de son combo, son équipement et sa
        // bourse, et rien n'en a bougé à aucune image du passage.
        [Test]
        public void LeHerosGardeSaVieSonUltimeSonComboSonEquipementEtSaBourse()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Nettoyer();
            var objet = seuil.AuSol;
            Assert.That(objet, Is.Not.Null, "la première salle ne donne pas d'objet : le test ne prouve rien");
            EquiperAuSeuil();
            controle.Recevoir(1);
            long premier = (long)Math.Ceiling(atteint) + 1;
            GestesJustes(GESTES, premier);
            Image(premier + GESTES - 0.5);

            int vie = controle.PointsDeVie;
            int ultime = controle.Automate.ChargeDeLUltime;
            int valeur = combo.Valeur;
            int cuivre = run.Cuivre;
            Assert.That(vie, Is.LessThan(reglages.pointsDeVie), "le héros a toute sa vie : le test ne prouve rien");
            Assert.That(ultime, Is.GreaterThan(0), "l'ultime est vide : le test ne prouve rien");
            Assert.That(valeur, Is.GreaterThan(0), "le combo est nul : le test ne prouve rien");
            Assert.That(cuivre, Is.GreaterThan(0), "la bourse est vide : le test ne prouve rien");

            void RienNeBouge(string ou)
            {
                Assert.That(controle.PointsDeVie, Is.EqualTo(vie), "la vie change, " + ou);
                Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(ultime), "l'ultime change, " + ou);
                Assert.That(combo.Valeur, Is.EqualTo(valeur), "le combo change, " + ou);
                Assert.That(equipement.Porte(objet.Emplacement), Is.SameAs(objet), "l'objet porté est perdu, " + ou);
                Assert.That(run.Cuivre, Is.EqualTo(cuivre), "la bourse change, " + ou);
            }
            var releve = Passer(0, IMAGE_S, i => RienNeBouge("à l'image " + i + " du passage"));
            Assert.That(Changement(releve), Is.GreaterThan(0), "la salle ne change pas : le test ne prouve rien");
            Assert.That(run.EnPassage, Is.False);
            RienNeBouge("le voile levé");
        }

        // ------------------------------- la halte et le boss

        // La porte de la halte passe par le voile : la run entre à la halte au plus noir, et le soin s'y donne, pas à la
        // porte. Le héros, entamé, garde ses points de vie pendant toute la fermeture.
        [Test]
        public void LaPorteDeLaHaltePasseParLeVoileEtLeSoinTombeAuPlusNoir()
        {
            AllerJusquALaPorteDeLaHalte();
            controle.Recevoir(1);
            int entame = controle.PointsDeVie;
            Assert.That(entame, Is.LessThan(reglages.pointsDeVie), "le héros n'est pas entamé : le test ne prouve rien");

            var releve = Passer(0, IMAGE_S);
            var fautes = FautesDuPassage(releve, Fermeture, Ouverture, IMAGE_S);
            Assert.That(fautes, Is.Empty, "le passage vers la halte est faux :\n" + string.Join("\n", fautes));
            int change = Changement(releve);
            for (int i = 0; i < change; i++)
            {
                Assert.That(releve[i].lieu, Does.Not.StartWith(EtatDeRun.ALaHalte.ToString()), "la run est à la halte avant le plus noir, image " + i);
                Assert.That(releve[i].vie, Is.EqualTo(entame), "la halte soigne avant le plus noir, image " + i);
            }
            Assert.That(releve[change].lieu, Does.StartWith(EtatDeRun.ALaHalte.ToString()), "la run n'entre pas à la halte au plus noir");
            Assert.That(releve[change].vie, Is.EqualTo(reglages.pointsDeVie), "la halte ne soigne pas au plus noir");
            Assert.That(salle.EnHalte, Is.True);
        }

        // La sortie de la halte passe par le voile : la run reste à la halte jusqu'au plus noir, puis la salle suivante
        // s'ouvre sur le temps qui suit.
        [Test]
        public void LaSortieDeLaHaltePasseParLeVoile()
        {
            AllerJusquALaPorteDeLaHalte();
            EntrerDansLaHalte();
            Jouer(atteint + PAS, atteint + TEMPS_A_LA_HALTE);
            Assert.That(run.EnHalte, Is.True);

            var releve = Passer(0, IMAGE_S);
            var fautes = FautesDuPassage(releve, Fermeture, Ouverture, IMAGE_S);
            Assert.That(fautes, Is.Empty, "le passage qui quitte la halte est faux :\n" + string.Join("\n", fautes));
            int change = Changement(releve);
            Assert.That(releve[change - 1].lieu, Does.StartWith(EtatDeRun.ALaHalte.ToString()), "la run quitte la halte avant le plus noir");
            Assert.That(releve[change].lieu, Does.StartWith(EtatDeRun.EnSalle.ToString()), "la run n'est pas dans une salle au plus noir");
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat));
            Assert.That(salle.TempsDOuverture, Is.EqualTo(OuvertureApres(releve[change].temps)), "la salle d'après la halte ne s'ouvre pas sur le temps qui suit le plus noir");
        }

        // Une porte de la halte franchie pendant que le voile de l'entrée se lève relance le passage depuis l'opacité où il en
        // est : le voile ne saute pas à zéro, il se referme, la salle suivante est chargée au plus noir, puis il se lève.
        // Sans cette reprise, la porte franchie ne mènerait nulle part : la salle a déjà noté sa sortie.
        [Test]
        public void UnePorteDeLaHalteFranchiePendantQueLeVoileSeLeveRelanceLePassageSansSaut()
        {
            AllerJusquALaPorteDeLaHalte();
            EntrerDansLaHalte();
            Image(atteint + PAS);
            Assert.That(run.PhaseDuPassage, Is.EqualTo(PhaseDuPassage.Ouverture), "le voile de l'entrée à la halte ne se lève pas : le test ne prouve rien");
            float avant = run.OpaciteDuVoile;
            Assert.That(avant, Is.GreaterThan(0f).And.LessThan(1f), "le voile n'est pas à mi-chemin : le test ne prouve rien");

            var releve = Passer(0, PAS * DureeDUnTempsEnCours);
            int change = Changement(releve);
            Assert.That(change, Is.GreaterThan(0), "la porte de la halte franchie pendant que le voile se lève ne mène nulle part");
            for (int i = 0; i < change; i++)
            {
                Assert.That(releve[i].opacite, Is.GreaterThanOrEqualTo(avant - 1e-4f), "le voile saute en arrière quand le passage repart, image " + i);
                Assert.That(releve[i].lieu, Does.StartWith(EtatDeRun.ALaHalte.ToString()), "la run quitte la halte avant le plus noir, image " + i);
            }
            Assert.That(releve[change].opacite, Is.EqualTo(1f), "la salle change avant le plus noir");
            Assert.That(releve[change].lieu, Does.StartWith(EtatDeRun.EnSalle.ToString()), "la run n'est pas dans une salle au plus noir");
            Assert.That(releve[releve.Count - 1].opacite, Is.EqualTo(0f), "le voile ne se lève pas après le plus noir");
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat));
        }

        // La porte du boss passe par le voile : le boss est engagé au plus noir, pas avant ; le voile reste entier tant que
        // le morceau du boss n'a pas fait entendre son premier échantillon, puis se lève en `tempsDOuverture` temps de ce
        // morceau.
        [Test]
        public void LaPorteDuBossPasseParLeVoileEtLeBossEstEngageAuPlusNoir()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            JouerJusquALaHalteDuBoss();
            int numero = horloge.NumeroDuMorceau;
            double fermeture = Fermeture;

            var releve = Passer(0, IMAGE_S);
            Assert.That(run.AuBoss && boss.Engage, Is.True, "la porte du boss n'engage pas le boss");
            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(numero + 1), "le morceau ne change pas à la porte du boss");
            double ouverture = reglagesDeLaRun.tempsDOuverture * DureeDUnTempsEnCours;
            var fautes = FautesDuPassage(releve, fermeture, ouverture, IMAGE_S);
            Assert.That(fautes, Is.Empty, "le passage vers le boss est faux :\n" + string.Join("\n", fautes));
            int change = Changement(releve);
            for (int i = 0; i < change; i++) Assert.That(releve[i].bossEngage, Is.False, "le boss est engagé avant le plus noir, image " + i);
            Assert.That(releve[change].bossEngage, Is.True, "le boss n'est pas engagé au plus noir");
            int attente = 0;
            for (int i = change; i < releve.Count && !releve[i].commence; i++)
            {
                Assert.That(releve[i].opacite, Is.EqualTo(1f), "le voile se lève avant le premier échantillon du morceau du boss, image " + i);
                attente++;
            }
            Assert.That(attente, Is.GreaterThan(1), "aucune image n'a vu le délai du départ du morceau du boss : le test ne prouve rien");
        }

        // ------------------------------- la relance, la durée

        // Le héros tombé en pleine fermeture fige le passage ; la relance le lève à l'image même, sans fondu : le voile ne se
        // voit plus, et la run close ne prend plus la porte.
        [Test]
        public void LaRelanceEnPleinPassageLeveLeVoileALImageMeme()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Nettoyer();
            controle.Placer(porte.transform.position + Vector3.forward * 1.5f);
            Physics.SyncTransforms();
            Image(atteint + PAS);
            Image(atteint + PAS);
            float avant = run.OpaciteDuVoile;
            Assert.That(avant, Is.GreaterThan(0f).And.LessThan(1f), "le voile n'est pas en pleine fermeture : le test ne prouve rien");
            run.Voile.Actualiser();
            Assert.That(run.Voile.Visible, Is.True, "le voile ne se voit pas pendant le passage : le test ne prouve rien");

            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            Image(atteint + PAS);
            Assert.That(run.OpaciteDuVoile, Is.EqualTo(avant), "le passage avance le héros tombé");

            relance.Relancer();
            Assert.That(run.OpaciteDuVoile, Is.EqualTo(0f), "la relance laisse le voile");
            Assert.That(run.EnPassage, Is.False, "la relance laisse le passage");
            run.Voile.Actualiser();
            Assert.That(run.Voile.Visible, Is.False, "le voile se voit encore après la relance");
            Jouer(atteint + PAS, atteint + 2);
            Assert.That(run.Partie, Is.False, "la run close repart");
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la salle ne reste pas en attente après la relance");
            Assert.That(run.OpaciteDuVoile, Is.EqualTo(0f), "le voile revient après la relance");
        }

        // Le passage compte dans la durée de la run : de la salle nettoyée au voile levé, elle avance de tout le temps de
        // l'horloge audio.
        [Test]
        public void LePassageCompteDansLaDureeDeLaRun()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Nettoyer();
            double duree = run.Duree;
            double depuis = atteint;
            var releve = Passer(0, IMAGE_S);
            Assert.That(Changement(releve), Is.GreaterThan(0), "la salle ne change pas : le test ne prouve rien");
            Assert.That(atteint - depuis, Is.GreaterThan(reglagesDeLaRun.tempsDeFermeture + reglagesDeLaRun.tempsDOuverture - 1e-6), "le relevé ne couvre pas le passage : le test ne prouve rien");
            Assert.That(run.Duree - duree, Is.EqualTo((atteint - depuis) * DureeDUnTemps).Within(1e-3), "le passage ne compte pas dans la durée de la run");
        }
    }
}
