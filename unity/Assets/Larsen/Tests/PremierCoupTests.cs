using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Larsen.Tests
{
    // Le répit de la salle livrée : un héros qui lance la salle et reste immobile dans le cercle n'est pas touché avant
    // `tempsAvantLePremierCoup` temps du morceau après l'ouverture. La salle se joue loin de l'arène, mais à ses
    // mesures (`SalleLivreeEnEssai`) : le cercle de départ, les entrées et le mannequin, qui se dresse sur le chemin, sont
    // posés là où la première scène du build les met. Le fichier est celui que le build embarque, le catalogue et les
    // réglages sont les livrés. L'horloge audio est posée par le test, seize images par temps ; à chaque image, la salle
    // puis chaque ennemi avancent d'une image. La mesure va du temps d'ouverture au premier coup résolu ; un relevé sans
    // coup est une faute, et le même fichier avec quatre temps avant la première vague tombe sous le plancher : la preuve
    // sait échouer.
    public class PremierCoupTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-600, 0, 600);
        // Le temps du morceau au milieu duquel le héros entre dans le cercle : la salle s'ouvre au temps suivant.
        const double TEMPS_DE_L_ENTREE = 8.5;
        // Les temps joués après l'ouverture : bien plus que ce qu'il faut à la première vague pour entrer et frapper.
        const int TEMPS_JOUES = 48;
        // La première vague de la salle d'avant, qui frappait trop tôt.
        const int APRES_D_AVANT = 4;

        // Le premier coup d'une salle jouée : le temps d'ouverture, et le temps du morceau, fractions comprises, de l'image
        // où le premier coup s'est résolu (-1 sans coup).
        public readonly struct Releve
        {
            public long Ouverture { get; }
            public double PremierCoup { get; }
            public string Auteur { get; }

            public Releve(long ouverture, double premierCoup, string auteur)
            {
                Ouverture = ouverture;
                PremierCoup = premierCoup;
                Auteur = auteur;
            }

            // De l'ouverture au premier coup, en temps du morceau ; -1 sans coup.
            public double Ecart => PremierCoup < 0 || Ouverture < 0 ? -1 : PremierCoup - Ouverture;

            public override string ToString() => "ouverture au temps " + Ouverture + ", premier coup " + (PremierCoup < 0 ? "jamais" : "au temps " + PremierCoup.ToString("0.###") + " par " + Auteur);
        }

        // Les fautes d'un relevé jugé contre `plancher` temps : aucune quand le premier coup tombe au plus tôt au plancher.
        public static List<string> Fautes(Releve releve, int plancher)
        {
            var fautes = new List<string>();
            if (plancher <= 0) fautes.Add("le plancher n'est pas réglé : " + plancher);
            if (releve.Ecart < 0) fautes.Add("aucun coup résolu : le relevé ne prouve rien (" + releve + ")");
            else if (releve.Ecart < plancher) fautes.Add("le premier coup tombe " + releve.Ecart.ToString("0.###") + " temps après l'ouverture, sous le plancher de " + plancher + " (" + releve + ")");
            return fautes;
        }

        public static ReglagesDeLaSalle ReglagesLivres()
        {
            var livres = AssetDatabase.LoadAssetAtPath<ReglagesDeLaSalle>(SalleEnSceneTests.CHEMIN_DES_REGLAGES);
            Assert.That(livres, Is.Not.Null, "les réglages de la salle ne sont pas à " + SalleEnSceneTests.CHEMIN_DES_REGLAGES);
            return livres;
        }

        public static string TexteLivre()
        {
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(SalleEnSceneTests.CHEMIN_DE_LA_SALLE_DU_JEU);
            Assert.That(fichier, Is.Not.Null, "la salle du jeu n'est pas à " + SalleEnSceneTests.CHEMIN_DE_LA_SALLE_DU_JEU);
            return fichier.text;
        }

        // Le texte livré, la première vague partant `apres` temps après l'ouverture : seul son délai change.
        static string AvecLaPremiereApres(string texte, int apres)
        {
            var premiere = new Regex(@"^(\s*vague\b[^:\n]*\bapres\s+)\d+", RegexOptions.Multiline);
            Assert.That(premiere.IsMatch(texte), Is.True, "la première vague de la salle du jeu n'a pas de délai « apres » à changer");
            return premiere.Replace(texte, "${1}" + apres, 1);
        }

        // Joue la salle de fichier `texte` aux mesures de la scène, le héros immobile dans le cercle dès l'image où il y
        // entre, jusqu'au premier coup résolu ou `TEMPS_JOUES` temps après l'ouverture.
        static Releve Jouer(string texte, ReglagesDeLaSalle reglages)
        {
            using (var essai = new SalleLivreeEnEssai(texte, reglages, AILLEURS))
            {
                var salle = essai.Salle;
                long ouverture = -1;
                double premier = -1;
                string auteur = null;
                var suivis = new HashSet<ControleDeLEnnemi>();
                salle.UneVagueEstPartie += _ =>
                {
                    foreach (var ennemi in salle.Ennemis)
                    {
                        if (!suivis.Add(ennemi)) continue;
                        var lui = ennemi;
                        lui.UnCoupEstResolu += issue =>
                        {
                            if (premier >= 0) return;
                            premier = essai.Maintenant;
                            auteur = lui.reglages.type + " (" + issue + ")";
                        };
                    }
                };

                essai.PlacerLeHerosDansLeCercle();
                Assert.That(salle.HerosDansLeCercle(), Is.True, "le héros n'est pas dans le cercle : il ne lance pas la salle");
                for (int i = 0; premier < 0; i++)
                {
                    double t = TEMPS_DE_L_ENTREE + (double)i / SalleLivreeEnEssai.IMAGES_PAR_TEMPS;
                    if (ouverture >= 0 && t > ouverture + TEMPS_JOUES) break;
                    essai.Image(t);
                    if (ouverture < 0) ouverture = salle.TempsDOuverture;
                    Assert.That(ouverture, Is.GreaterThanOrEqualTo(0), "le héros dans le cercle ne lance pas la salle");
                }
                Assert.That(salle.VaguesParties, Is.GreaterThan(0), "aucune vague n'est entrée : le relevé ne prouve rien");
                Assert.That(Vector3.Distance(essai.Heros.transform.position, essai.DansLeCercle), Is.LessThan(1e-3f), "le héros a bougé : il n'est plus immobile dans le cercle");
                return new Releve(ouverture, premier, auteur);
            }
        }

        // Rouge d'abord : la salle livrée laisse au moins le plancher de la donnée entre l'ouverture et le premier coup.
        [Test]
        public void LaSalleLivreeLaissePasserLePlancherAvantLePremierCoup()
        {
            var reglages = ReglagesLivres();
            var releve = Jouer(TexteLivre(), reglages);
            TestContext.WriteLine("salle livrée : " + releve + " ; plancher " + reglages.tempsAvantLePremierCoup + " temps");
            var fautes = Fautes(releve, reglages.tempsAvantLePremierCoup);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            // Le même relevé jugé contre un plancher juste au-dessus de lui est fautif : le contrôle lit la mesure.
            Assert.That(Fautes(releve, (int)Math.Floor(releve.Ecart) + 1), Is.Not.Empty, "un plancher au-dessus de la mesure ne la voit pas trop tôt");
        }

        // La salle d'avant, sa première vague quatre temps après l'ouverture : le premier coup tombe sous le plancher.
        [Test]
        public void AvecQuatreTempsAvantLaPremiereVagueLePremierCoupTombeSousLePlancher()
        {
            var reglages = ReglagesLivres();
            var releve = Jouer(AvecLaPremiereApres(TexteLivre(), APRES_D_AVANT), reglages);
            TestContext.WriteLine("première vague après " + APRES_D_AVANT + " : " + releve);
            Assert.That(releve.Ecart, Is.GreaterThanOrEqualTo(0), "aucun coup résolu : le relevé ne prouve rien");
            Assert.That(Fautes(releve, reglages.tempsAvantLePremierCoup), Is.Not.Empty, "la salle d'avant, qui frappait " + releve.Ecart.ToString("0.###") + " temps après l'ouverture, passe le plancher : la preuve ne sait pas échouer");
        }

        // Rouge d'abord : quand le tas a grossi, l'éditeur décharge à l'ouverture d'une scène les assets que rien n'atteint
        // dans la hiérarchie ni dans les statiques ; une variable locale n'en est pas, et un ScriptableObject déchargé vaut
        // nul sans revenir. Les réglages qu'un test tient le temps de plusieurs essais passent par là à chaque essai, qui
        // rouvre la première scène. Un déchargement forcé à cette ouverture ne les tue pas, et la salle se joue.
        [Test]
        public void UnDechargementDesAssetsALOuvertureDeLaSceneLaisseLaSalleSeJouer()
        {
            var reglages = ReglagesLivres();
            int dechargements = 0;
            EditorSceneManager.SceneOpeningCallback decharger = (chemin, mode) =>
            {
                dechargements++;
                EditorUtility.UnloadUnusedAssetsImmediate(true);
            };
            EditorSceneManager.sceneOpening += decharger;
            Releve releve;
            try
            {
                releve = Jouer(TexteLivre(), reglages);
            }
            finally
            {
                EditorSceneManager.sceneOpening -= decharger;
            }
            Assert.That(dechargements, Is.GreaterThan(0), "aucune scène ouverte pendant l'essai : rien n'a été déchargé, le cas ne prouve rien");
            Assert.That(reglages == null, Is.False, "les réglages tenus par le test sont déchargés à l'ouverture de la scène");
            TestContext.WriteLine("salle livrée, assets déchargés à l'ouverture de la scène : " + releve);
            var fautes = Fautes(releve, reglages.tempsAvantLePremierCoup);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        [Test]
        public void UnReleveSansCoupEstUneFaute()
        {
            var fautes = Fautes(new Releve(9, -1, null), 12);
            Assert.That(fautes, Has.Count.EqualTo(1));
            Assert.That(fautes[0], Does.Contain("aucun coup"));
            Assert.That(Fautes(new Releve(-1, 20, "contact"), 12), Is.Not.Empty, "un relevé sans ouverture passe");
            Assert.That(Fautes(new Releve(9, 21, "contact"), 12), Is.Empty, "un coup au plancher pile est vu trop tôt");
            Assert.That(Fautes(new Releve(9, 20.9, "contact"), 12), Is.Not.Empty, "un coup juste sous le plancher passe");
        }
    }
}
