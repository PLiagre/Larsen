using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;
using ImageDuPassage = Larsen.Tests.PassageDUnePorteTests.ImageDuPassage;

namespace Larsen.Tests
{
    // La run jouée par ses portes, de la première salle jusqu'au pied de la porte du boss, sans la passer, sur la scène
    // d'essai de la run reliée à ses vingt-quatre salles livrées et au poseur du décor :
    //   - dans chaque salle, le décor posé est celui du fichier chargé, ses places dans l'ordre de la donnée ;
    //   - dans chaque salle, le héros reste immobile à sa place d'arrivée, sans aucune entrée, et n'est pas touché avant
    //     `tempsAvantLePremierCoup` temps après l'ouverture (`tempsAvantLePremierCoupDeLaPremiereSalle` pour la première salle de la
    //     run, celle que son lieu déclare), ce nombre étant lu dans les réglages de la salle ; ensuite la
    //     salle est nettoyée ;
    //   - chaque passage de porte (vers une salle, vers la halte, de la halte vers la salle suivante) est relevé image par
    //     image et jugé par `PassageDUnePorteTests.FautesDuPassage` ;
    //   - la veilleuse ne se voit qu'à la halte, et à chaque halte ;
    //   - au pied de la porte du boss, la run a traversé autant de salles que `NombreDeSalles` et autant de haltes que
    //     `Plan.Haltes`.
    // Les contrôles sont des fonctions qui rendent leurs fautes. Rouge d'abord : une traversée vide, un poseur à qui l'on
    // impose une autre salle, et chaque faute posée dans une copie de la traversée jouée sont vus.
    public class TraverseeDuLieuTests : RunEnSceneEnEssai
    {
        // Les images jouées par temps pendant le répit : assez fines pour que les ennemis avancent comme dans le jeu.
        const int IMAGES_PAR_TEMPS = 16;
        // L'écart toléré sur la place du héros immobile, en mètres.
        const float TOLERANCE_M = 1e-3f;
        // Une borne au nombre d'images d'un passage.
        const int IMAGES_MAX = 4000;

        // Ce que la traversée relève d'une salle : son décor, son répit et la veilleuse.
        public sealed class SalleTraversee
        {
            // Le fichier de la salle que la run a chargée.
            public string fichier;
            // La salle dont le poseur dit poser le décor, et les places qu'il a posées.
            public string decorPose;
            public PlaceDuDecor[] placesPosees = new PlaceDuDecor[0];
            // Les places que la donnée du décor veut pour `fichier` ; nul quand la donnée n'a pas cette salle.
            public PlaceDuDecor[] placesVoulues;
            // Le répit lu dans les réglages de la salle, les temps de combat joués depuis l'ouverture, l'écart de l'ouverture
            // au premier point de vie perdu (-1 sans coup), et le plus loin que le héros se soit écarté de sa place.
            public int plancher;
            public double repitJoue;
            public double premierCoup = -1;
            public float deplacement;
            // La veilleuse s'est vue dans la salle.
            public bool veilleuseVue;

            // Une copie que l'on peut fausser sans toucher au relevé : ses places posées sont à elle.
            public SalleTraversee Copie()
            {
                var copie = (SalleTraversee)MemberwiseClone();
                copie.placesPosees = placesPosees.ToArray();
                return copie;
            }
        }

        // Ce que la traversée relève d'une halte : son décor et la veilleuse.
        public sealed class HalteTraversee
        {
            public string decorPose;
            public bool veilleuseVue;
        }

        // Un passage de porte : où il a lieu, et son relevé image par image.
        public sealed class PassageTraverse
        {
            public string ou;
            public List<ImageDuPassage> releve = new List<ImageDuPassage>();
        }

        public sealed class Traversee
        {
            public readonly List<SalleTraversee> salles = new List<SalleTraversee>();
            public readonly List<HalteTraversee> haltes = new List<HalteTraversee>();
            public readonly List<PassageTraverse> passages = new List<PassageTraverse>();
        }

        PoseurDuDecor poseur;

        public override void Setup()
        {
            base.Setup();
            poseur = Poser(new GameObject("Poseur d'essai")).AddComponent<PoseurDuDecor>();
            poseur.decor = DecorDesSallesTests.DecorLivre();
            poseur.salle = salle;
            poseur.run = run;
            poseur.boss = boss;
            poseur.Actualiser();
        }

        // ------------------------------- les contrôles

        static bool MemePlace(PlaceDuDecor a, PlaceDuDecor b) =>
            a != null && b != null && a.cle == b.cle && a.x == b.x && a.z == b.z && a.angle == b.angle && a.taille == b.taille;

        // Les fautes du décor d'une salle : celui du fichier chargé, et ses places dans l'ordre de la donnée.
        public static List<string> FautesDuDecor(SalleTraversee s)
        {
            var fautes = new List<string>();
            if (s.decorPose != s.fichier)
                fautes.Add("le décor posé est celui de « " + s.decorPose + " », et non celui du fichier chargé « " + s.fichier + " »");
            if (s.placesVoulues == null)
            {
                fautes.Add("la donnée n'a pas de décor pour « " + s.fichier + " »");
                return fautes;
            }
            if (s.placesVoulues.Length == 0) fautes.Add("le décor de « " + s.fichier + " » n'a aucune place : le contrôle ne prouve rien");
            if (s.placesPosees.Length != s.placesVoulues.Length)
                fautes.Add(s.placesPosees.Length + " places posées, la donnée de « " + s.fichier + " » en veut " + s.placesVoulues.Length);
            else
                for (int i = 0; i < s.placesVoulues.Length; i++)
                    if (!MemePlace(s.placesPosees[i], s.placesVoulues[i]))
                        fautes.Add("la place " + i + " posée n'est pas celle de la donnée de « " + s.fichier + " »");
            return fautes;
        }

        // Les fautes d'une salle : son décor, son répit, la veilleuse.
        public static List<string> FautesDeLaSalle(SalleTraversee s)
        {
            var fautes = FautesDuDecor(s);
            if (s.plancher <= 0) fautes.Add("le répit n'est pas réglé : " + s.plancher);
            if (s.repitJoue < s.plancher)
                fautes.Add("le répit n'est joué que sur " + s.repitJoue.ToString("0.###") + " temps de " + s.plancher + " : le contrôle ne prouve rien");
            if (s.premierCoup >= 0 && s.premierCoup < s.plancher)
                fautes.Add("le héros est touché " + s.premierCoup.ToString("0.###") + " temps après l'ouverture, sous le plancher de " + s.plancher);
            if (s.deplacement > TOLERANCE_M)
                fautes.Add("le héros immobile a quitté sa place d'arrivée de " + s.deplacement.ToString("0.###") + " m");
            if (s.veilleuseVue) fautes.Add("la veilleuse se voit dans la salle");
            return fautes;
        }

        public static List<string> FautesDeLaHalte(HalteTraversee h)
        {
            var fautes = new List<string>();
            if (h.decorPose != DecorDesSalles.HALTE)
                fautes.Add("le décor posé à la halte est celui de « " + h.decorPose + " »");
            if (!h.veilleuseVue) fautes.Add("la veilleuse ne se voit pas à la halte");
            return fautes;
        }

        // Les fautes de la traversée : aucune salle relevée en est une ; le nombre de salles et de haltes est celui de la
        // run ; chaque salle, chaque halte et chaque passage est juste. `fermeture` et `ouverture` sont en secondes de
        // combat, `image` la durée d'une image du relevé des passages.
        public static List<string> FautesDeLaTraversee(Traversee t, double fermeture, double ouverture, double image, int sallesAttendues, int haltesAttendues)
        {
            var fautes = new List<string>();
            if (t.salles.Count == 0)
            {
                fautes.Add("aucune salle relevée : la traversée ne prouve rien");
                return fautes;
            }
            if (sallesAttendues <= 0) fautes.Add("la run ne compte aucune salle : le contrôle ne prouve rien");
            if (t.salles.Count != sallesAttendues)
                fautes.Add(t.salles.Count + " salles traversées, la run en compte " + sallesAttendues);
            if (t.haltes.Count != haltesAttendues)
                fautes.Add(t.haltes.Count + " haltes traversées, le plan en compte " + haltesAttendues);
            if (t.passages.Count != t.salles.Count + t.haltes.Count - 1)
                fautes.Add(t.passages.Count + " passages relevés pour " + t.salles.Count + " salles et " + t.haltes.Count + " haltes");
            for (int i = 0; i < t.salles.Count; i++)
                fautes.AddRange(FautesDeLaSalle(t.salles[i]).Select(f => "salle " + (i + 1) + " (" + t.salles[i].fichier + ") : " + f));
            for (int i = 0; i < t.haltes.Count; i++)
                fautes.AddRange(FautesDeLaHalte(t.haltes[i]).Select(f => "halte " + (i + 1) + " : " + f));
            foreach (var passage in t.passages)
                fautes.AddRange(PassageDUnePorteTests.FautesDuPassage(passage.releve, fermeture, ouverture, image).Select(f => "passage " + passage.ou + " : " + f));
            return fautes;
        }

        // ------------------------------- le relevé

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
        // jusqu'au voile levé. Rend le relevé, l'image de la porte en premier.
        List<ImageDuPassage> Passer(int indice, double image)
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
                Image(atteint + image / DureeDUnTempsEnCours);
                releve.Add(Relever());
            }
            return releve;
        }

        // Le décor que le poseur dit poser pour la salle chargée, et celui que la donnée veut.
        SalleTraversee ReleverLeDecor()
        {
            var voulu = poseur.decor.DecorDe(salle.fichier.name);
            return new SalleTraversee
            {
                fichier = salle.fichier.name,
                decorPose = poseur.SalleEnCours,
                placesPosees = poseur.Places.ToArray(),
                placesVoulues = voulu != null ? voulu.places : null,
            };
        }

        // La salle ouverte est jouée sans entrée : le héros reste à sa place `arrivee`, les ennemis avancent image par
        // image, jusqu'au répit de la salle, en temps de combat après l'ouverture ; puis la salle est nettoyée et son
        // objet équipé. Rend ce que la salle a relevé.
        SalleTraversee JouerLaSalle(Vector3 arrivee)
        {
            var releve = ReleverLeDecor();
            // La première salle de la run, celle que son lieu déclare, a son propre répit ; les autres, celui des salles.
            releve.plancher = releve.fichier == run.Run.Lieu.PremiereSalle
                ? reglagesDeLaSalle.tempsAvantLePremierCoupDeLaPremiereSalle
                : reglagesDeLaSalle.tempsAvantLePremierCoup;
            long ouverture = salle.TempsDOuverture;
            Assert.That(ouverture, Is.GreaterThanOrEqualTo(0), "la salle " + releve.fichier + " n'est pas ouverte");
            int vie = controle.PointsDeVie;
            float image = (float)(DureeDUnTempsEnCours / IMAGES_PAR_TEMPS);
            for (int i = 0; ; i++)
            {
                Assert.That(i, Is.LessThan(TEMPS_MAX_PAR_SALLE * IMAGES_PAR_TEMPS), "le répit de la salle " + releve.fichier + " ne finit pas");
                Image(atteint + 1.0 / IMAGES_PAR_TEMPS);
                foreach (var ennemi in salle.Ennemis.ToList()) ennemi.Avancer(image);
                double ecart = atteint - salle.TempsSuspendus - ouverture;
                if (controle.PointsDeVie < vie && releve.premierCoup < 0) releve.premierCoup = ecart;
                releve.deplacement = Math.Max(releve.deplacement, Vector3.Distance(controle.transform.position, arrivee));
                releve.veilleuseVue |= marchand.VeilleuseVisible;
                releve.repitJoue = ecart;
                if (ecart >= releve.plancher) break;
            }
            Nettoyer();
            if (seuil.AuSol != null) EquiperAuSeuil();
            releve.veilleuseVue |= marchand.VeilleuseVisible;
            return releve;
        }

        // La place de départ du héros dans la première scène du build, portée dans la salle d'essai. La run d'essai pose le
        // héros au centre de sa salle, deux mètres plus au nord que la scène, donc plus près des entrées du nord où la
        // première vague arrive : le répit se juge à la place où le jeu pose le héros.
        Vector3 PlaceDeDepartDeLaScene()
        {
            using (var essai = new SalleLivreeEnEssai(PremierCoupTests.TexteLivre(), reglagesDeLaSalle, Vector3.zero))
                return AILLEURS + essai.DepartDuHeros;
        }

        // Joue la run partie, depuis le cercle, par ses portes, jusqu'à la halte du boss : sa porte n'est pas passée. La
        // première salle se joue dans le cercle où le héros entre ; les suivantes à la place de départ de la scène.
        Traversee Traverser()
        {
            var departDeLaScene = PlaceDeDepartDeLaScene();
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            var traversee = new Traversee();
            double image = IMAGE_S;
            Vector3 arrivee = controle.transform.position;
            int choix = 0;
            for (int etapes = 0; ; etapes++)
            {
                Assert.That(etapes, Is.LessThan(run.NombreDeSalles + run.Plan.Haltes), "la run n'arrive pas à la halte du boss");
                poseur.Actualiser();
                string ou;
                if (run.Run.Etat == EtatDeRun.EnSalle)
                {
                    ou = "salle " + run.NumeroDeLaSalle;
                    if (etapes > 0)
                    {
                        arrivee = departDeLaScene;
                        controle.Placer(arrivee);
                        Physics.SyncTransforms();
                    }
                    traversee.salles.Add(JouerLaSalle(arrivee));
                }
                else
                {
                    Assert.That(run.EnHalte, Is.True, "la run n'est ni dans une salle ni à la halte");
                    ou = "halte après la salle " + run.NumeroDeLaSalle;
                    Jouer(atteint + PAS, atteint + TEMPS_A_LA_HALTE);
                    traversee.haltes.Add(new HalteTraversee { decorPose = poseur.SalleEnCours, veilleuseVue = marchand.VeilleuseVisible });
                    if (run.Run.Portes[0].Destination == DestinationDePorte.Boss) return traversee;
                }
                traversee.passages.Add(new PassageTraverse { ou = ou, releve = Passer(Choisir(run.Run.Portes, choix++), image) });
            }
        }

        // ------------------------------- les essais

        // Rouge d'abord, plus bas : la run jouée par ses portes jusqu'au pied de la porte du boss a, dans chaque salle, son
        // décor, son répit et pas de veilleuse ; à chaque halte la veilleuse ; chaque passage est juste ; elle a traversé
        // toutes ses salles et toutes ses haltes. Chaque faute posée dans une copie de ce relevé est vue.
        [Test]
        public void LaRunTraverseeParSesPortesPoseLeDecorLaisseLeRepitEtNeMontreLaVeilleuseQuALaHalte()
        {
            double fermeture = reglagesDeLaRun.tempsDeFermeture * DureeDUnTempsEnCours;
            double ouverture = reglagesDeLaRun.tempsDOuverture * DureeDUnTempsEnCours;
            int salles = run.NombreDeSalles, haltes = run.Plan.Haltes;
            Assert.That(salles, Is.GreaterThan(1), "la run n'a pas deux salles : le test ne prouve rien");
            Assert.That(haltes, Is.GreaterThan(0), "la run n'a pas de halte : le test ne prouve rien");
            Assert.That(reglagesDeLaSalle.tempsAvantLePremierCoup, Is.GreaterThan(0), "la salle n'a pas de répit : le test ne prouve rien");

            var traversee = Traverser();
            Assert.That(run.AuBoss || run.Finie, Is.False, "la porte du boss est passée");
            Assert.That(run.EnHalte, Is.True, "la traversée ne finit pas à la halte du boss");
            TestContext.WriteLine(traversee.salles.Count + " salles, " + traversee.haltes.Count + " haltes, " + traversee.passages.Count + " passages ; répit " + reglagesDeLaSalle.tempsAvantLePremierCoup + " temps");
            foreach (var s in traversee.salles)
                TestContext.WriteLine(s.fichier + " : " + s.placesPosees.Length + " places, répit joué " + s.repitJoue.ToString("0.###") + " temps, premier coup " + (s.premierCoup < 0 ? "jamais" : s.premierCoup.ToString("0.###")));
            var fautes = FautesDeLaTraversee(traversee, fermeture, ouverture, IMAGE_S, salles, haltes);
            Assert.That(fautes, Is.Empty, "la traversée est fausse :\n" + string.Join("\n", fautes));
            Assert.That(traversee.salles.Count, Is.EqualTo(salles));
            Assert.That(traversee.haltes.Count, Is.EqualTo(haltes));
            Assert.That(traversee.salles.Select(s => s.fichier).Distinct().Count(), Is.GreaterThan(1), "la run n'a traversé qu'une salle : le test ne prouve rien");

            // Rouge d'abord : chaque faute posée dans une copie du relevé est vue.
            List<string> Juger(Traversee t) => FautesDeLaTraversee(t, fermeture, ouverture, IMAGE_S, salles, haltes);
            Traversee Copie(Action<Traversee> change)
            {
                var copie = new Traversee();
                copie.salles.AddRange(traversee.salles.Select(s => s.Copie()));
                copie.haltes.AddRange(traversee.haltes.Select(h => new HalteTraversee { decorPose = h.decorPose, veilleuseVue = h.veilleuseVue }));
                copie.passages.AddRange(traversee.passages);
                change(copie);
                return copie;
            }
            Assert.That(Juger(Copie(c => c.salles.RemoveAt(c.salles.Count - 1))), Has.Some.Contains("salles traversées"), "une salle de moins n'est pas vue");
            Assert.That(Juger(Copie(c => c.haltes.RemoveAt(0))), Has.Some.Contains("haltes traversées"), "une halte de moins n'est pas vue");
            Assert.That(Juger(Copie(c => c.salles[1].decorPose = c.salles[0].fichier)), Has.Some.Contains("décor posé"), "un décor d'une autre salle n'est pas vu");
            Assert.That(Juger(Copie(c => c.salles[1].placesPosees = c.salles[1].placesPosees.Reverse().ToArray())), Has.Some.Contains("place"), "des places dans un autre ordre ne sont pas vues");
            Assert.That(Juger(Copie(c => c.salles[2].premierCoup = c.salles[2].plancher - 1)), Has.Some.Contains("touché"), "un héros touché avant le plancher n'est pas vu");
            Assert.That(Juger(Copie(c => c.salles[2].deplacement = 1)), Has.Some.Contains("quitté sa place"), "un héros qui bouge n'est pas vu");
            Assert.That(Juger(Copie(c => c.salles[3].repitJoue = c.salles[3].plancher - 1)), Has.Some.Contains("répit n'est joué"), "un répit joué trop court n'est pas vu");
            Assert.That(Juger(Copie(c => c.salles[3].veilleuseVue = true)), Has.Some.Contains("veilleuse se voit dans la salle"), "une veilleuse dans une salle n'est pas vue");
            Assert.That(Juger(Copie(c => c.haltes[0].veilleuseVue = false)), Has.Some.Contains("veilleuse ne se voit pas à la halte"), "une halte sans veilleuse n'est pas vue");
            Assert.That(Juger(Copie(c => c.passages[0] = new PassageTraverse { ou = "sans voile", releve = traversee.passages[0].releve.Select(i => { i.opacite = 0; return i; }).ToList() })),
                Has.Some.Contains("aucun passage"), "un passage sans voile n'est pas vu");
            Assert.That(Juger(Copie(c => c.passages.RemoveAt(0))), Has.Some.Contains("passages relevés"), "un passage de moins n'est pas vu");
        }

        // Rouge d'abord : une traversée sans aucune salle relevée est une faute, et la seule.
        [Test]
        public void UneTraverseeVideEstUneFaute()
        {
            double fermeture = reglagesDeLaRun.tempsDeFermeture * DureeDUnTempsEnCours;
            double ouverture = reglagesDeLaRun.tempsDOuverture * DureeDUnTempsEnCours;
            var fautes = FautesDeLaTraversee(new Traversee(), fermeture, ouverture, IMAGE_S, run.NombreDeSalles, run.Plan.Haltes);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("aucune salle relevée"));
        }

        // Rouge d'abord : le décor de la salle chargée passe le contrôle ; quand on impose au poseur une autre salle de la
        // run, il pose le décor de celle-là, et c'est vu.
        [Test]
        public void UnPoseurAQuiOnImposeUneAutreSalleEstVu()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            poseur.Actualiser();
            var juste = ReleverLeDecor();
            Assert.That(FautesDuDecor(juste), Is.Empty, "le décor de la première salle est faux : le test ne prouve rien :\n" + string.Join("\n", FautesDuDecor(juste)));
            Assert.That(juste.placesPosees, Is.Not.Empty, "la première salle n'a aucune place posée : le test ne prouve rien");

            string autre = run.salles.Select(f => f.name).First(n => n != salle.fichier.name);
            poseur.SalleImposee = autre;
            poseur.Actualiser();
            var fautes = FautesDuDecor(ReleverLeDecor());
            Assert.That(fautes, Is.Not.Empty, "un poseur à qui l'on impose « " + autre + " » passe le contrôle");
            Assert.That(fautes, Has.Some.Contains(autre));
        }
    }
}
