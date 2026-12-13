using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les pillards à plusieurs, sur la première salle de la run, celle que le fichier de run du jeu déclare, jouée en entier
    // aux mesures de l'arène (`SalleLivreeEnEssai`) : le héros immobile dans le cercle, puis en fuite par bonds sur un cercle
    // autour du milieu de l'arène, plus lent que les pillards : un temps de course, deux d'arrêt, comme un joueur qui
    // court et se retourne. Le héros est soigné à chaque image : il ne tombe pas, et la salle va
    // au bout. Un pillard sorti de la neige est abattu tous les `TEMPS_ENTRE_DEUX_CHUTES` temps : les vagues entrent par
    // les ennemis restants, et plusieurs pillards sont autour du héros ensemble.
    //   - À chaque image, jamais plus de pillards en annonce ensemble que `annoncesEnsemble`, lu dans leur donnée ; deux
    //     pillards à leur place autour du héros (à `TOLERANCE_EN_PLACE` près) sont écartés d'au moins
    //     `ecartAutourDuHeros`, à 1e-3 m près.
    //   - Chaque coup résolu frappe sur un temps du motif de son type, et se résout à sa frappe ou après.
    //   - La même salle, la limite levée dans une copie de la donnée, voit trois pillards en annonce ensemble : la limite
    //     est bien ce qui les retient.
    //   - Un relevé sans annonce, sans paire en place, ou sans trois pillards en vie ensemble ne prouve rien : c'est une
    //     faute.
    public class PillardsAPlusieursTests
    {
        static readonly Vector3 AILLEURS = new Vector3(900, 0, -900);
        const string TYPE = "contact";
        // Le temps du morceau au milieu duquel le héros entre dans le cercle : la salle s'ouvre au temps suivant.
        const double TEMPS_DE_L_ENTREE = 8.5;
        // La borne de la salle jouée, en temps après l'ouverture.
        const int TEMPS_MAX = 300;
        // Un pillard sorti de la neige tombe tous les tant de temps.
        const int TEMPS_ENTRE_DEUX_CHUTES = 4;
        // Un pillard est à sa place à ceci près, en mètres.
        const float TOLERANCE_EN_PLACE = 0.05f;
        // L'écart toléré sous l'écart de la donnée, en mètres.
        const float TOLERANCE_DE_L_ECART = 1e-3f;
        // La fuite : un cercle de ce rayon autour du milieu de l'arène, à cette vitesse, plus lente que celle des pillards,
        // par bonds d'un temps de course puis de deux d'arrêt : à l'arrêt, ils le rejoignent à leurs places.
        const float RAYON_DE_FUITE = 4f;
        const float VITESSE_DE_FUITE = 3f;
        const int TEMPS_DE_COURSE = 1;
        const int TEMPS_D_ARRET = 2;

        // Ce que la salle jouée a montré.
        public sealed class Releve
        {
            public int Images;
            public int AnnoncesEnsembleAuPlus;
            public int ImagesAvecAnnonce;
            public int PairesEnPlace;
            public float EcartLePlusCourt = float.PositiveInfinity;
            public int VivantsEnsembleAuPlus;
            public int Coups;
            public bool Nettoyee;
            public readonly List<string> Fautes = new List<string>();

            public override string ToString() =>
                Images + " images, au plus " + AnnoncesEnsembleAuPlus + " annonces ensemble (" + ImagesAvecAnnonce + " images avec annonce), " + PairesEnPlace +
                " paires en place, écart le plus court " + (float.IsInfinity(EcartLePlusCourt) ? "aucun" : EcartLePlusCourt.ToString("0.###") + " m") +
                ", au plus " + VivantsEnsembleAuPlus + " pillards en vie ensemble, " + Coups + " coups, " + (Nettoyee ? "nettoyée" : "pas nettoyée");
        }

        // Les fautes d'une image : plus d'annonces que la limite, ou deux pillards en place plus proches que l'écart. Les
        // places sont les positions au sol des pillards à leur place.
        public static List<string> FautesDUneImage(int annonces, int limite, IList<Vector2> enPlace, float ecart, string quand)
        {
            var fautes = new List<string>();
            if (annonces > limite) fautes.Add(quand + " : " + annonces + " pillards annoncent ensemble, la donnée en permet " + limite);
            for (int i = 0; i < enPlace.Count; i++)
                for (int j = i + 1; j < enPlace.Count; j++)
                {
                    float d = Vector2.Distance(enPlace[i], enPlace[j]);
                    if (d < ecart - TOLERANCE_DE_L_ECART) fautes.Add(quand + " : deux pillards en place sont à " + d.ToString("0.###") + " m l'un de l'autre, sous l'écart de " + ecart + " m");
                }
            return fautes;
        }

        // Les fautes d'un relevé entier : celles de ses images, et ce qui le rend vide.
        public static List<string> FautesDuReleve(Releve r)
        {
            var fautes = new List<string>(r.Fautes);
            if (r.ImagesAvecAnnonce == 0) fautes.Add("aucune annonce : le relevé ne prouve rien");
            if (r.PairesEnPlace == 0) fautes.Add("aucune paire de pillards en place : l'écart n'est pas éprouvé");
            if (r.VivantsEnsembleAuPlus < 3) fautes.Add("au plus " + r.VivantsEnsembleAuPlus + " pillards en vie ensemble : la limite des annonces n'est pas éprouvée");
            if (r.Coups == 0) fautes.Add("aucun coup résolu : le motif n'est pas éprouvé");
            if (!r.Nettoyee) fautes.Add("la salle n'est pas allée au bout");
            return fautes;
        }

        // Le texte de la première salle de la run : celle que le fichier de run du jeu déclare.
        static string TexteDeLaPremiereSalle()
        {
            var plan = PlanDeRun.LireFichier(Path.Combine(Application.dataPath, "Larsen", "Run", "RunDuJeu.txt"));
            Assert.That(plan.PremiereSalle, Is.Not.Null, "le fichier de run du jeu ne déclare pas sa première salle");
            string chemin = Path.Combine(Application.dataPath, "Larsen", "Salles", "Run", plan.PremiereSalle + ".txt");
            Assert.That(File.Exists(chemin), Is.True, "la première salle n'est pas à " + chemin);
            return File.ReadAllText(chemin, System.Text.Encoding.UTF8);
        }

        static Vector2 AuSol(Vector3 p) => new Vector2(p.x, p.z);

        // Joue la première salle jusqu'à son nettoyage, le héros immobile ou en fuite ; avec `pillard`, les pillards ont ce
        // réglage à la place du livré.
        static Releve Jouer(bool fuite, ReglagesDeLEnnemi pillard = null)
        {
            var releve = new Releve();
            var aDetruire = new List<Object>();
            try
            {
                using (var essai = new SalleLivreeEnEssai(TexteDeLaPremiereSalle(), PremierCoupTests.ReglagesLivres(), AILLEURS))
                {
                    var salle = essai.Salle;
                    if (pillard != null)
                    {
                        var catalogue = Object.Instantiate(salle.catalogue);
                        aDetruire.Add(catalogue);
                        catalogue.types = catalogue.types.Select(t => t != null && t.type == TYPE ? pillard : t).ToArray();
                        salle.catalogue = catalogue;
                    }
                    var reglage = salle.catalogue.Trouver(TYPE);
                    Assert.That(MeuteDesEnnemis.VaAPlusieurs(reglage), Is.True, "le pillard ne va pas à plusieurs : le test ne prouve rien");

                    var suivis = new HashSet<ControleDeLEnnemi>();
                    salle.UneVagueEstPartie += _ =>
                    {
                        foreach (var ennemi in salle.Ennemis)
                        {
                            if (!suivis.Add(ennemi)) continue;
                            var lui = ennemi;
                            lui.UnCoupEstResolu += issue =>
                            {
                                releve.Coups++;
                                var a = lui.Automate.Attaque;
                                var r = lui.reglages;
                                if (!MotifDeLEnnemi.Contient(a.Frappe, r.periodeDuMotif, r.tempsDuMotif))
                                    releve.Fautes.Add("au temps " + essai.Maintenant.ToString("0.###") + " : un " + r.type + " frappe au temps " + a.Frappe + ", hors de son motif");
                                if (essai.Maintenant < a.Frappe)
                                    releve.Fautes.Add("au temps " + essai.Maintenant.ToString("0.###") + " : un coup se résout avant sa frappe, au temps " + a.Frappe);
                            };
                        }
                    };

                    essai.PlacerLeHerosDansLeCercle();
                    long ouverture = -1;
                    double derniereChute = double.NegativeInfinity;
                    float hauteur = essai.Heros.transform.position.y;
                    for (int i = 0; ; i++)
                    {
                        double t = TEMPS_DE_L_ENTREE + (double)i / SalleLivreeEnEssai.IMAGES_PAR_TEMPS;
                        if (ouverture >= 0 && t > ouverture + TEMPS_MAX) break;
                        if (fuite && ouverture >= 0)
                        {
                            // Les temps de course seuls font avancer le héros : un bond, puis un arrêt.
                            double depuis = t - ouverture;
                            int bond = TEMPS_DE_COURSE + TEMPS_D_ARRET;
                            double course = Math.Floor(depuis / bond) * TEMPS_DE_COURSE + Math.Min(depuis % bond, TEMPS_DE_COURSE);
                            double secondes = course * essai.DureeDUnTemps;
                            float angle = (float)(secondes * VITESSE_DE_FUITE / RAYON_DE_FUITE);
                            essai.Heros.Placer(AILLEURS + new Vector3(Mathf.Cos(angle) * RAYON_DE_FUITE, hauteur, Mathf.Sin(angle) * RAYON_DE_FUITE));
                            Physics.SyncTransforms();
                        }
                        essai.Image(t);
                        essai.Heros.Soigner();
                        if (ouverture < 0)
                        {
                            ouverture = salle.TempsDOuverture;
                            Assert.That(ouverture, Is.GreaterThanOrEqualTo(0), "le héros dans le cercle ne lance pas la salle");
                        }
                        if (salle.Etat == EtatDeLaSalle.Nettoyee)
                        {
                            releve.Nettoyee = true;
                            break;
                        }
                        releve.Images++;

                        var pillards = salle.Ennemis.Where(e => e != null && e.reglages.type == TYPE).ToList();
                        releve.VivantsEnsembleAuPlus = Math.Max(releve.VivantsEnsembleAuPlus, pillards.Count);
                        int annonces = pillards.Count(e => e.Automate.Etat == EtatDeLEnnemi.Annonce);
                        releve.AnnoncesEnsembleAuPlus = Math.Max(releve.AnnoncesEnsembleAuPlus, annonces);
                        if (annonces > 0) releve.ImagesAvecAnnonce++;
                        var meute = salle.Meute(TYPE);
                        var heros = AuSol(essai.Heros.transform.position);
                        var enPlace = meute == null
                            ? new List<Vector2>()
                            : pillards.Where(e => meute.EnPlace(e.Automate, AuSol(e.transform.position), heros, TOLERANCE_EN_PLACE)).Select(e => AuSol(e.transform.position)).ToList();
                        for (int a = 0; a < enPlace.Count; a++)
                            for (int b = a + 1; b < enPlace.Count; b++)
                            {
                                releve.PairesEnPlace++;
                                releve.EcartLePlusCourt = Mathf.Min(releve.EcartLePlusCourt, Vector2.Distance(enPlace[a], enPlace[b]));
                            }
                        releve.Fautes.AddRange(FautesDUneImage(annonces, reglage.annoncesEnsemble, enPlace, reglage.ecartAutourDuHeros, "au temps " + t.ToString("0.###")));

                        // Un pillard sorti de la neige tombe tous les `TEMPS_ENTRE_DEUX_CHUTES` temps.
                        if (t - derniereChute >= TEMPS_ENTRE_DEUX_CHUTES)
                        {
                            var touchable = salle.Ennemis.FirstOrDefault(e => e != null && e.Touchable);
                            if (touchable != null)
                            {
                                touchable.Encaisser(essai.Heros.reglages, touchable.Automate.PointsDeVie);
                                derniereChute = t;
                            }
                        }
                    }
                }
            }
            finally
            {
                foreach (var objet in aDetruire)
                    if (objet != null) Object.DestroyImmediate(objet);
            }
            TestContext.WriteLine((fuite ? "héros en fuite" : "héros immobile") + (pillard != null ? ", réglage changé" : "") + " : " + releve);
            return releve;
        }

        // Rouge d'abord : le héros immobile dans le cercle, jamais plus d'annonces ensemble que la donnée, et deux pillards
        // en place écartés de l'écart de la donnée ; chaque coup sur son motif.
        [Test]
        public void HerosImmobileLesPillardsGardentLeurLimiteEtLeurEcart()
        {
            var releve = Jouer(false);
            var fautes = FautesDuReleve(releve);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes.Take(20)));
        }

        // Rouge d'abord : le héros en fuite, la même limite et le même écart.
        [Test]
        public void HerosEnFuiteLesPillardsGardentLeurLimiteEtLeurEcart()
        {
            var releve = Jouer(true);
            var fautes = FautesDuReleve(releve);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes.Take(20)));
        }

        // La limite levée dans une copie de la donnée, la même salle voit trois pillards en annonce ensemble : la preuve
        // de la limite sait échouer.
        [Test]
        public void AvecLaLimiteLeveeTroisPillardsAnnoncentEnsemble()
        {
            var pillard = EnnemiTests.ReglageLivre();
            try
            {
                Assert.That(pillard.annoncesEnsemble, Is.LessThan(3), "le pillard livré annonce déjà à trois : le test ne prouve rien");
                pillard.annoncesEnsemble = 99;
                var releve = Jouer(false, pillard);
                Assert.That(releve.AnnoncesEnsembleAuPlus, Is.GreaterThanOrEqualTo(3), "la limite levée, jamais trois pillards n'annoncent ensemble : la limite n'est pas éprouvée (" + releve + ")");
                Assert.That(FautesDUneImage(releve.AnnoncesEnsembleAuPlus, 2, new List<Vector2>(), pillard.ecartAutourDuHeros, "relevé"), Is.Not.Empty, "trois annonces passent sous une limite de deux");
            }
            finally
            {
                Object.DestroyImmediate(pillard);
            }
        }

        // Un relevé vide est une faute, et chaque faute d'une image est vue.
        [Test]
        public void UnReleveVideOuFauxEstVu()
        {
            var vide = FautesDuReleve(new Releve());
            Assert.That(vide, Has.Some.Contains("aucune annonce"));
            Assert.That(vide, Has.Some.Contains("aucune paire"));
            Assert.That(vide, Has.Some.Contains("aucun coup"));
            Assert.That(FautesDUneImage(2, 2, new[] { Vector2.zero, Vector2.right * 1.8f }, 1.8f, "image"), Is.Empty, "une image juste est vue fautive");
            Assert.That(FautesDUneImage(3, 2, new Vector2[0], 1.8f, "image"), Has.Count.EqualTo(1), "trois annonces sous une limite de deux passent");
            Assert.That(FautesDUneImage(1, 2, new[] { Vector2.zero, Vector2.right * 1.7f }, 1.8f, "image"), Has.Count.EqualTo(1), "deux pillards trop proches passent");
        }

        // Le nombre de places garde l'écart entre deux places voisines, et une de plus ne le garderait pas.
        [Test]
        public void LeNombreDePlacesGardeLEcartEtUnDePlusNeLeGarderaitPas()
        {
            var pillard = TroisEnnemisTests.CatalogueLivre().Trouver(TYPE);
            float r = pillard.porteeDeDeclenchement;
            float ecart = pillard.ecartAutourDuHeros;
            int k = MeuteDesEnnemis.NombreDePlaces(r, ecart);
            TestContext.WriteLine(k + " places à " + r + " m du héros, écart " + ecart + " m");
            Assert.That(k, Is.GreaterThanOrEqualTo(3), "moins de trois places autour du héros : la meute ne prouve rien");
            Assert.That(2 * r * Math.Sin(Math.PI / k), Is.GreaterThanOrEqualTo(ecart - 1e-6), "deux places voisines sont plus proches que l'écart");
            Assert.That(2 * r * Math.Sin(Math.PI / (k + 1)), Is.LessThan(ecart), "une place de plus garderait encore l'écart : il y en a trop peu");
            var meute = new MeuteDesEnnemis(pillard);
            var heros = new Vector2(3, -4);
            for (int i = 0; i < k; i++)
            {
                Assert.That(Vector2.Distance(meute.Point(i, heros), heros), Is.EqualTo(r).Within(1e-4), "la place " + i + " n'est pas à la portée du héros");
                Assert.That(Vector2.Distance(meute.Point(i, heros), meute.Point((i + 1) % k, heros)), Is.GreaterThanOrEqualTo(ecart - TOLERANCE_DE_L_ECART), "les places " + i + " et " + (i + 1) + " sont trop proches");
            }
        }

        // Le pas autour du héros ne le traverse pas : d'un côté à l'autre, il reste à la distance du but ou du départ au
        // moins, et il arrive au but exactement.
        [Test]
        public void LePasAutourDuHerosNeLeTraversePas()
        {
            var heros = Vector2.zero;
            var ici = new Vector2(0, 6);
            var but = new Vector2(0, -2.5f);
            float plusPres = float.PositiveInfinity;
            bool arrive = false;
            for (int i = 0; i < 2000 && !arrive; i++)
            {
                ici += MeuteDesEnnemis.PasAutourDuHeros(ici, heros, but, 0.05f, out arrive);
                plusPres = Mathf.Min(plusPres, ici.magnitude);
            }
            Assert.That(arrive, Is.True, "le pas n'arrive jamais au but");
            Assert.That(Vector2.Distance(ici, but), Is.LessThan(1e-5f));
            Assert.That(plusPres, Is.GreaterThanOrEqualTo(2.5f - 0.01f), "le pas passe plus près du héros que le but : il le traverse");
        }
    }
}
