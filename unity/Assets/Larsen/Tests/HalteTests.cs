using System;
using Larsen.Coeur;
using NUnit.Framework;

namespace Larsen.Tests
{
    // La halte de la run en scène, sur la scène d'essai de la run : le héros joue la première série jusqu'à la porte de la
    // halte, puis y passe trente-deux temps d'horloge.
    //   - Entrer dans la halte rend tous les points de vie, à l'image de la porte : c'est le seul soin du jeu. L'ultime et
    //     les compteurs du héros n'y changent pas.
    //   - Le combo ne perd rien pendant les trente-deux temps de la halte, ses temps avant l'érosion ne bougent pas, et un
    //     geste sur le temps n'y monte pas : les temps de la halte ne comptent pas. À la porte, l'érosion reprend sur le
    //     délai qui restait, au temps près.
    //   - Aucune vague, aucun ennemi n'entre dans la halte, et ses temps comptent dans la durée de la run : elle n'est pas
    //     une pause.
    public class HalteTests : RunEnSceneEnEssai
    {
        // Les temps que le héros passe à la halte.
        const int TEMPS_DANS_LA_HALTE = 32;

        // Joue la première série depuis le cercle, chaque salle nettoyée et son objet équipé, jusqu'à la dernière salle de
        // la série nettoyée : sa seule porte mène à la halte, et le héros ne l'a pas encore passée.
        void AllerJusquALaPorteDeLaHalte()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            int choix = 0;
            for (int salles = 0; salles <= run.Plan.Series[0].SallesJouees; salles++)
            {
                Assert.That(run.Run.Etat, Is.EqualTo(EtatDeRun.EnSalle), "la run n'est pas dans une salle de la première série");
                Nettoyer();
                if (seuil.AuSol != null) EquiperAuSeuil();
                if (run.Run.Portes[0].Destination == DestinationDePorte.Halte) return;
                Franchir(Choisir(run.Run.Portes, choix++));
            }
            Assert.Fail("la première série ne mène pas à la halte");
        }

        // Le héros passe la seule porte de la dernière salle de la série : la run est à la halte.
        void EntrerDansLaHalte()
        {
            Assert.That(run.Run.Portes, Has.Count.EqualTo(1), "la dernière salle de la série n'a pas une seule porte");
            Franchir(0);
            Assert.That(run.EnHalte, Is.True, "la porte de la dernière salle de la série ne mène pas à la halte");
            Assert.That(salle.EnHalte, Is.True);
        }

        // Rouge d'abord : touché dans la dernière salle de la série, le héros entre dans la halte la vie pleine, à l'image
        // de la porte ; ni l'ultime ni ses compteurs ne changent.
        [Test]
        public void EntrerDansLaHalteRendTousLesPointsDeVie()
        {
            AllerJusquALaPorteDeLaHalte();
            controle.Recevoir(1);
            long premier = (long)Math.Ceiling(atteint) + 1;
            GestesJustes(GESTES, premier);
            int vie = controle.PointsDeVie;
            int ultime = controle.Automate.ChargeDeLUltime;
            int coupsRecus = controle.CoupsRecus;
            Assert.That(vie, Is.LessThan(reglages.pointsDeVie), "le héros a toute sa vie avant la halte : le test ne prouve rien");
            Assert.That(vie, Is.GreaterThan(0), "le héros est tombé : le test ne prouve rien");
            Assert.That(ultime, Is.GreaterThan(0), "l'ultime est vide : le test ne prouve rien");

            EntrerDansLaHalte();
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie), "entrer dans la halte ne rend pas tous les points de vie");
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(ultime), "entrer dans la halte change la charge de l'ultime");
            Assert.That(controle.CoupsRecus, Is.EqualTo(coupsRecus), "entrer dans la halte remet le compte des coups reçus");
            Assert.That(relance.Relances, Is.EqualTo(0), "entrer dans la halte relance");

            Jouer(atteint + PAS, atteint + TEMPS_A_LA_HALTE);
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie), "la vie rendue par la halte ne tient pas");
        }

        // Rouge d'abord : le combo monté avant la halte ne perd rien pendant ses trente-deux temps, ses temps avant
        // l'érosion ne bougent pas, et un geste sur le temps n'y monte pas. La porte passée, l'érosion reprend sur le délai
        // qui restait : le combo tient tant qu'il reste des temps avant l'érosion, puis perd son premier pas au temps suivant.
        [Test]
        public void LeComboNeFondPasALaHalteEtSonErosionReprendALaPorte()
        {
            AllerJusquALaPorteDeLaHalte();
            long premier = (long)Math.Ceiling(atteint) + 1;
            GestesJustes(GESTES, premier);
            Image(premier + GESTES - 0.5);
            EntrerDansLaHalte();
            Image(atteint + PAS);

            int valeur = combo.Valeur;
            int restants = combo.TempsAvantLErosion;
            Assert.That(valeur, Is.GreaterThan(0), "le combo est nul en entrant dans la halte : le test ne prouve rien");
            Assert.That(restants, Is.GreaterThan(0), "le délai de l'érosion est écoulé en entrant dans la halte : le test ne prouve rien");
            Assert.That(TEMPS_DANS_LA_HALTE, Is.GreaterThan(restants + valeur / Math.Max(1, couches.erosionParTemps)),
                "la halte est trop courte pour que le combo y fonde sans la règle : le test ne prouve rien");

            double entree = atteint;
            for (double t = entree + PAS; t <= entree + TEMPS_DANS_LA_HALTE; t += PAS)
            {
                Image(t);
                Assert.That(combo.Valeur, Is.EqualTo(valeur), "le combo fond à la halte, au temps " + t.ToString("F2"));
                Assert.That(combo.TempsAvantLErosion, Is.EqualTo(restants), "le délai de l'érosion court à la halte, au temps " + t.ToString("F2"));
            }

            // Un geste sur le temps, à la halte : ses temps ne comptent pas, le combo ne monte pas.
            GestesJustes(1, (long)Math.Ceiling(atteint) + 1);
            Image(atteint + PAS);
            Assert.That(combo.Valeur, Is.EqualTo(valeur), "un geste sur le temps fait monter le combo à la halte");
            Assert.That(combo.TempsAvantLErosion, Is.EqualTo(restants), "un geste sur le temps relance le délai de l'érosion à la halte");
            Assert.That(run.EnHalte, Is.True);

            // La porte : l'image qui la passe lit encore la halte ; l'érosion reprend au temps de l'image suivante.
            Franchir(0);
            Assert.That(run.Run.Etat, Is.EqualTo(EtatDeRun.EnSalle), "la porte de la halte ne mène pas à la série suivante");
            long reprise = (long)Math.Floor(atteint + PAS);
            int erosion = couches.erosionParTemps;
            Assert.That(erosion, Is.GreaterThan(0), "l'érosion des réglages est nulle : le test ne prouve rien");
            bool erode = false;
            for (double t = atteint + PAS; Math.Floor(t) <= reprise + restants + 1; t += PAS)
            {
                Image(t);
                Assert.That(salle.EnnemisVivants, Is.EqualTo(0), "un ennemi est entré avant que l'érosion reprenne : le test ne prouve rien");
                long ecoules = (long)Math.Floor(t) - reprise;
                if (ecoules <= restants)
                {
                    Assert.That(combo.Valeur, Is.EqualTo(valeur), "après la halte, le combo fond avant la fin du délai qui restait, au temps " + t.ToString("F2"));
                    Assert.That(combo.TempsAvantLErosion, Is.EqualTo(restants - ecoules), "après la halte, le délai de l'érosion ne reprend pas où il en était, au temps " + t.ToString("F2"));
                }
                else
                {
                    Assert.That(combo.Valeur, Is.EqualTo(Math.Max(0, valeur - erosion)), "après la halte, l'érosion ne reprend pas au temps qui suit le délai, au temps " + t.ToString("F2"));
                    erode = true;
                }
            }
            Assert.That(erode, Is.True, "aucune image n'a lu le temps de la reprise de l'érosion : le test ne prouve rien");
        }

        // Pendant trente-deux temps, aucune vague ni aucun ennemi n'entre dans la halte, le combat n'y est pas suspendu, et
        // ses temps comptent dans la durée de la run, lue sur l'horloge audio.
        [Test]
        public void AucuneVagueNEntreDansLaHalteEtSesTempsComptentDansLaDuree()
        {
            AllerJusquALaPorteDeLaHalte();
            EntrerDansLaHalte();
            double entree = atteint;
            double duree = run.Duree;
            for (double t = entree + PAS; t <= entree + TEMPS_DANS_LA_HALTE; t += PAS)
            {
                Image(t);
                Assert.That(salle.EnnemisVivants, Is.EqualTo(0), "un ennemi entre dans la halte, au temps " + t.ToString("F2"));
                Assert.That(salle.VaguesParties, Is.EqualTo(0), "une vague part dans la halte, au temps " + t.ToString("F2"));
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Nettoyee), "la halte n'est plus ouverte, au temps " + t.ToString("F2"));
            }
            Assert.That(run.EnHalte, Is.True);
            Assert.That(controle.CombatSuspendu, Is.False, "la halte suspend le combat du héros : elle n'est pas une pause");
            Assert.That(run.Duree - duree, Is.EqualTo((atteint - entree) * DureeDUnTemps).Within(1e-3),
                "les temps de la halte ne comptent pas dans la durée de la run");
        }
    }
}
