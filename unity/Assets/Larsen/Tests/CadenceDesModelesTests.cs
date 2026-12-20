using System.Collections.Generic;
using System.IO;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Larsen.Tests
{
    // Garde ce que juge la mesure de la cadence (`MesureDeLaCadence`), en fonctions pures :
    //   - le nombre de corps se lit dans les douze fichiers de salle de la run : le plus grand nombre d'ennemis qu'une
    //     salle peut avoir en vie ensemble, plus le héros. Aucune salle de la run n'a de vague qui ne parte que par
    //     `restants` : la plus chargée met donc tous ses ennemis en vie ensemble, ce que le test dérive des fichiers ;
    //   - une vague qui ne part que par `restants` est bornée par ce nombre ;
    //   - la plus grande vague de la run se lit dans ses fichiers : la mesure fait entrer ses remplaçants par vagues de
    //     cette taille ;
    //   - le jugement des durées d'images : un échantillon vide, un seuil de 10 000 images par seconde et une part tenue
    //     sous le seuil échouent ; des images tenues passent ;
    //   - le jugement des gestes que le héros joue pendant la mesure : aucun geste, un seul nom distinct, ou le repos seul
    //     échouent ; le nombre exigé de noms distincts passe.
    //   - les types qui ont un corps à squelette sont ceux du catalogue livré, et les gestes des ennemis se jugent
    //     comme ceux du héros : la marche seule échoue, la marche et l'annonce passent ;
    //   - les ennemis de la mesure sont ceux que fait entrer la salle dont le décor est posé : les types de la première salle,
    //     lus dans son fichier et le catalogue livrés, sont dix pillards (contact) ; une salle forgée rend ses types dans
    //     l'ordre du fichier, sans ceux qui n'ont pas de corps à squelette ; une salle sans aucun de ces types est refusée,
    //     une salle qui en a un ne l'est pas ; la ligne du relevé dit les types fabriqués, leur dossier et la salle ;
    //   - le jugement des éclats : un relevé sans éclat émis, ou sans éclatement, échoue en nommant ce qui manque ; un
    //     relevé qui a les deux passe ;
    //   - la ligne du héros du relevé : le dossier qu'il porte et sa lame (« héros : brandr, lame tenue »), ou son arme ; un
    //     corps qui ne porte pas le dossier nommé, ou dont un nom est vide, n'a pas de ligne et sa faute nomme les deux
    //     dossiers ; le corps et les réglages livrés donnent « héros : brandr, lame tenue » ;
    //   - la première salle de la run met ses dix pillards en vie ensemble, lus dans son fichier ;
    //   - le jugement des images longues : une image au-delà du seuil sans cause relevée est dite « cause inconnue », une
    //     image tenue (la borne comprise) n'est pas listée, deux causes d'une même image sont dites toutes les deux, chaque
    //     événement relevé est une cause, un relevé vide ou un seuil de 0 échoue ; les causes se comptent dans les images
    //     longues et dans toutes, et la durée des images de chaque cause se lit.
    public class CadenceDesModelesTests
    {
        const int SALLES_DE_LA_RUN = 12;
        // La première salle de la run : son fichier, le type de ses ennemis et leur nombre, tous en vie ensemble.
        const string PREMIERE_SALLE = "serie-1-salle-1.txt";
        const string TYPE_DU_PILLARD = "contact";
        const int PILLARDS_DE_LA_PREMIERE_SALLE = 10;

        static ReglagesDeLAffichage ReglagesLivres()
        {
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDeLAffichage>(MesureDeLaCadence.REGLAGES_LIVRES);
            Assert.That(reglages, Is.Not.Null, "les réglages de l'affichage ne sont pas à " + MesureDeLaCadence.REGLAGES_LIVRES);
            return reglages;
        }

        [Test]
        public void LesDouzeSallesDeLaRunDonnentLeNombreDeCorps()
        {
            var salles = MesureDeLaCadence.SallesDeLaRun();
            Assert.That(salles, Has.Count.EqualTo(SALLES_DE_LA_RUN), "la run n'a pas douze salles dans " + MesureDeLaCadence.DOSSIER_DES_SALLES);
            // Chaque vague de la run part par ses temps (docs/REGLES.md, « Les douze salles de la run ») : tous les ennemis
            // d'une salle peuvent être en vie ensemble.
            Assert.That(salles.SelectMany(s => s.Vagues).All(v => v.TempsApres >= 0), Is.True, "une vague de la run ne part que par restants : le compte attendu ne se dérive plus ainsi");
            int attendu = salles.Max(s => s.NombreDEnnemis) + 1;
            Assert.That(attendu, Is.GreaterThan(1), "aucun ennemi dans la run : le contrôle ne prouve rien");
            Assert.That(MesureDeLaCadence.CorpsDeLaRun(), Is.EqualTo(attendu));
            TestContext.Out.WriteLine("corps de la mesure : " + attendu);
        }

        [Test]
        public void LaPremiereSalleDeLaRunMetDixPillardsEnVieEnsemble()
        {
            string fichier = Path.Combine(MesureDeLaCadence.DOSSIER_DES_SALLES, PREMIERE_SALLE);
            Assert.That(File.Exists(fichier), Is.True, "la première salle de la run n'est pas à " + fichier);
            var premiere = Salle.LireFichier(fichier);
            // Le compte se lit dans le fichier : ses vagues partent par leurs temps, les dix pillards sont en vie ensemble.
            int pillards = premiere.Vagues.SelectMany(v => v.Ennemis).Count(e => e.Type == TYPE_DU_PILLARD);
            Assert.That(pillards, Is.EqualTo(premiere.NombreDEnnemis), "la première salle de la run ne met pas que des pillards");
            Assert.That(pillards, Is.EqualTo(PILLARDS_DE_LA_PREMIERE_SALLE), "la première salle de la run n'a plus dix pillards");
            Assert.That(MesureDeLaCadence.EnnemisEnVieEnsemble(premiere), Is.EqualTo(pillards));
        }

        // La mesure fait entrer ses remplaçants par vagues de la plus grande vague de la run, dérivée des fichiers.
        [Test]
        public void LaPlusGrandeVagueSeLitDansLesSalles()
        {
            var salles = MesureDeLaCadence.SallesDeLaRun();
            int attendue = salles.SelectMany(s => s.Vagues).Max(v => v.Ennemis.Count);
            Assert.That(attendue, Is.GreaterThan(1), "aucune vague de plus d'un ennemi dans la run : les vagues de la mesure ne prouvent rien");
            Assert.That(MesureDeLaCadence.PlusGrandeVague(salles), Is.EqualTo(attendue));
            var forgee = Salle.Lire("vague apres 2 : contact contact\nvague apres 4 : contact contact contact lourd tireur\n");
            Assert.That(MesureDeLaCadence.PlusGrandeVague(new[] { forgee }), Is.EqualTo(5));
            Assert.That(MesureDeLaCadence.PlusGrandeVague(new Salle[0]), Is.EqualTo(-1));
        }

        [Test]
        public void UneVagueQuiNePartQueParRestantsEstBornee()
        {
            // 5 ennemis, puis 3 quand il en reste au plus 1 : jamais plus de 4 ensemble.
            var bornee = Salle.Lire("vague apres 4 : contact contact contact contact contact\nvague restants 1 : lourd lourd tireur\n");
            Assert.That(MesureDeLaCadence.EnnemisEnVieEnsemble(bornee), Is.EqualTo(5));
            var montee = Salle.Lire("vague apres 4 : contact contact\nvague restants 1 : lourd lourd tireur\n");
            Assert.That(MesureDeLaCadence.EnnemisEnVieEnsemble(montee), Is.EqualTo(4));
            // Avec ses temps en plus, elle peut partir sur tous les vivants.
            var parSesTemps = Salle.Lire("vague apres 4 : contact contact\nvague apres 8 restants 1 : lourd lourd tireur\n");
            Assert.That(MesureDeLaCadence.EnnemisEnVieEnsemble(parSesTemps), Is.EqualTo(5));
            // Une vague à restants 0 sur une première vague de 3 : 3, puis 2 seuls.
            var vide = Salle.Lire("vague apres 2 : contact contact contact\nvague restants 0 : lourd tireur\n");
            Assert.That(MesureDeLaCadence.EnnemisEnVieEnsemble(vide), Is.EqualTo(3));
            Assert.That(MesureDeLaCadence.EnnemisDeLaSalleLaPlusChargee(new[] { bornee, montee, vide }), Is.EqualTo(5));
            Assert.That(MesureDeLaCadence.EnnemisDeLaSalleLaPlusChargee(new Salle[0]), Is.EqualTo(-1));
        }

        [Test]
        public void LeHerosQuiNeJoueQuUnGesteDistinctOuAucunEchoue()
        {
            Assert.That(MesureDeLaCadence.GESTES_DISTINCTS_MIN, Is.GreaterThanOrEqualTo(2), "un seul geste distinct suffirait : la garde ne prouve rien");
            Assert.That(MesureDeLaCadence.JugerLesGestes(new string[0]), Has.Some.Contains("ne prouve rien"), "aucun geste passe");
            Assert.That(MesureDeLaCadence.JugerLesGestes(null), Is.Not.Empty, "un échantillon absent passe");
            Assert.That(MesureDeLaCadence.JugerLesGestes(new[] { AnimationDuHeros.ATTAQUE }), Is.Not.Empty, "un seul geste passe");
            Assert.That(MesureDeLaCadence.JugerLesGestes(Enumerable.Repeat(AnimationDuHeros.ATTAQUE, 50)), Is.Not.Empty, "le même geste joué cinquante fois passe");
            // Le repos n'est pas un geste : le héros immobile puis un seul geste ne passe pas.
            Assert.That(MesureDeLaCadence.JugerLesGestes(new[] { AnimationDuHeros.REPOS, AnimationDuHeros.ATTAQUE }), Is.Not.Empty, "le repos compte pour un geste");
            Assert.That(MesureDeLaCadence.JugerLesGestes(new[] { AnimationDuHeros.REPOS, "", null }), Is.Not.Empty);
        }

        [Test]
        public void LeHerosQuiJoueAssezDeGestesDistinctsPasse()
        {
            var assez = new[] { AnimationDuHeros.REPOS, AnimationDuHeros.ATTAQUE, AnimationDuHeros.SPECIALE, AnimationDuHeros.DASH, AnimationDuHeros.PARADE, AnimationDuHeros.ULTIME }
                .Take(MesureDeLaCadence.GESTES_DISTINCTS_MIN + 1).ToList();
            Assert.That(MesureDeLaCadence.JugerLesGestes(assez), Is.Empty, string.Join("\n", MesureDeLaCadence.JugerLesGestes(assez)));
            var justeAssez = new[] { AnimationDuHeros.ATTAQUE, AnimationDuHeros.SPECIALE, AnimationDuHeros.DASH, AnimationDuHeros.PARADE, AnimationDuHeros.ULTIME }
                .Take(MesureDeLaCadence.GESTES_DISTINCTS_MIN).ToList();
            Assert.That(MesureDeLaCadence.JugerLesGestes(justeAssez), Is.Empty, "le nombre exigé de gestes ne passe pas : la borne est comprise");
        }

        [Test]
        public void UnReleveSansEclatEmisEchoue()
        {
            var fautes = MesureDeLaCadence.JugerLesEclats(0, 0, 3);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("aucun éclat émis").And.Contain("ne prouve rien"), "la faute ne nomme pas les éclats émis");
            Assert.That(MesureDeLaCadence.JugerLesEclats(-1, 5, 3), Is.Not.Empty, "un compte d'éclats émis négatif passe");
        }

        [Test]
        public void UnReleveSansEclatementEchoue()
        {
            var fautes = MesureDeLaCadence.JugerLesEclats(120, 40, 0);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("aucun ennemi n'a éclaté").And.Contain("ne prouve rien"), "la faute ne nomme pas les éclatements");
            // Un relevé qui n'a rien du tout nomme les deux manques.
            Assert.That(MesureDeLaCadence.JugerLesEclats(0, 0, 0), Has.Count.EqualTo(2));
        }

        [Test]
        public void UnReleveAvecDesEclatsEmisEtDesEclatementsPasse()
        {
            var fautes = MesureDeLaCadence.JugerLesEclats(1, 0, 1);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            Assert.That(MesureDeLaCadence.JugerLesEclats(120, 40, 3), Is.Empty);
        }

        [Test]
        public void UnReleveSansChiffreEcritEchoue()
        {
            var fautes = MesureDeLaCadence.JugerLesChiffres(0);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("aucun chiffre des dégâts écrit").And.Contain("ne prouve rien"), "la faute ne nomme pas les chiffres");
            Assert.That(MesureDeLaCadence.JugerLesChiffres(-1), Is.Not.Empty, "un compte de chiffres écrits négatif passe");
            Assert.That(MesureDeLaCadence.JugerLesChiffres(1), Is.Empty, "un chiffre écrit ne passe pas");
        }

        [Test]
        public void LaLigneDuHerosDitSonDossierEtSaLame()
        {
            Assert.That(MesureDeLaCadence.LigneDuHeros("brandr", "brandr", true), Is.EqualTo("héros : brandr, lame tenue"));
            // Un corps qui tient la sienne le dit : aucune lame n'est posée dans sa main.
            Assert.That(MesureDeLaCadence.LigneDuHeros("guerrier", "guerrier", false), Is.EqualTo("héros : guerrier, son arme"));
            Assert.That(MesureDeLaCadence.FauteDuHeros("brandr", "brandr"), Is.Null);
        }

        [Test]
        public void UnCorpsQuiNePortePasLeDossierNommeNAPasDeLigneEtSaFauteDitLesDeuxNoms()
        {
            Assert.That(MesureDeLaCadence.LigneDuHeros("brandr", "guerrier", true), Is.Null, "un autre dossier passe pour celui qui est nommé");
            var faute = MesureDeLaCadence.FauteDuHeros("brandr", "guerrier");
            Assert.That(faute, Does.Contain("« guerrier »").And.Contain("« brandr »"), "la faute ne nomme pas les deux dossiers");
            // La casse compte : un nom n'est pas son homonyme.
            Assert.That(MesureDeLaCadence.LigneDuHeros("brandr", "Brandr", false), Is.Null);
        }

        [Test]
        public void UnNomVideNAPasDeLigneEtSaFauteLeDit()
        {
            Assert.That(MesureDeLaCadence.LigneDuHeros("brandr", "", true), Is.Null, "un corps sans nom passe pour celui qui est nommé");
            Assert.That(MesureDeLaCadence.LigneDuHeros("brandr", null, true), Is.Null);
            Assert.That(MesureDeLaCadence.FauteDuHeros("brandr", "  "), Does.Contain("ne porte aucun dossier"));
            // Des réglages qui ne nomment personne ne s'accordent avec aucun corps, même sans nom.
            Assert.That(MesureDeLaCadence.LigneDuHeros("", "", true), Is.Null);
            Assert.That(MesureDeLaCadence.LigneDuHeros(null, "brandr", true), Is.Null);
            Assert.That(MesureDeLaCadence.FauteDuHeros(null, "brandr"), Does.Contain("ne nomment pas"));
        }

        // Le temps du jeu va à sa vitesse pour la mesure : une autre échelle est refusée, et la faute la nomme.
        [Test]
        public void UnTempsDuJeuQuiNeVaPasASaVitesseEstRefuseEtNomme()
        {
            Assert.That(MesureDeLaCadence.FauteDuTempsDuJeu(1f), Is.Null);
            Assert.That(MesureDeLaCadence.FauteDuTempsDuJeu(0.3f), Does.Contain("0,3").And.Contain("Time.timeScale"));
            Assert.That(MesureDeLaCadence.FauteDuTempsDuJeu(2f), Is.Not.Null, "un temps accéléré passe");
            Assert.That(MesureDeLaCadence.FauteDuTempsDuJeu(0f), Is.Not.Null, "un temps arrêté passe");
        }

        // Le temps du jeu livré va à sa vitesse : le réglage du projet (`ProjectSettings/TimeManager.asset`), lu sur le
        // disque, vaut 1. `Time.timeScale` ne le dit pas : les tests le remettent à 1 avant de jouer, quoi que dise le fichier.
        [Test]
        public void LeTempsDuJeuLivreVaASaVitesse()
        {
            string chemin = Path.Combine(Application.dataPath, "..", "ProjectSettings", "TimeManager.asset");
            Assert.That(File.Exists(chemin), Is.True, "ProjectSettings/TimeManager.asset est introuvable");
            var ligne = File.ReadAllLines(chemin).Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("m_TimeScale:"));
            Assert.That(ligne, Is.Not.Null, "ProjectSettings/TimeManager.asset ne dit pas m_TimeScale");
            float echelle = float.Parse(ligne.Substring("m_TimeScale:".Length).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Assert.That(MesureDeLaCadence.FauteDuTempsDuJeu(echelle), Is.Null, "le projet livre un temps du jeu qui ne va pas à sa vitesse : " + ligne);
        }

        [Test]
        public void LaLigneDuHerosLivreEstBrandrEtSaLame()
        {
            var reglages = ControleDesModeles.Reglages();
            Assert.That(reglages, Is.Not.Null, "les réglages des modèles ne sont pas à " + ControleDesModeles.CHEMIN_DES_REGLAGES);
            var corps = AssetDatabase.LoadAssetAtPath<CorpsDuHeros>(CorpsDuHerosAuBuild.CHEMIN);
            Assert.That(corps, Is.Not.Null, "le corps du héros n'est pas à " + CorpsDuHerosAuBuild.CHEMIN);
            // Le corps livré tient la lame que le jeu lui pose : il a une arme à poser.
            string ligne = MesureDeLaCadence.LigneDuHeros(reglages.heros, corps.nom, corps.arme != null);
            Assert.That(ligne, Is.EqualTo("héros : brandr, lame tenue"), MesureDeLaCadence.FauteDuHeros(reglages.heros, corps.nom));
        }

        static List<double> Images(int nombre, double duree) => Enumerable.Repeat(duree, nombre).ToList();

        [Test]
        public void DesImagesTenuesPassent()
        {
            var r = ReglagesLivres();
            Assert.That(r.imagesParSecondeAuMoins, Is.EqualTo(60));
            var jugement = MesureDeLaCadence.Juger(Images(1000, 1.0 / 120), r.imagesParSecondeAuMoins, r.partDesImagesTenues);
            Assert.That(jugement.fautes, Is.Empty, string.Join("\n", jugement.fautes));
            Assert.That(jugement.part, Is.EqualTo(1));

            // Une image de 1/60 s tient 60 images par seconde : la borne est comprise.
            Assert.That(MesureDeLaCadence.Juger(Images(10, 1.0 / 60), 60, 0.99f).Tenu, Is.True);
        }

        [Test]
        public void UnEchantillonVideEchoue()
        {
            var r = ReglagesLivres();
            Assert.That(MesureDeLaCadence.Juger(new List<double>(), r.imagesParSecondeAuMoins, r.partDesImagesTenues).fautes, Has.Some.Contains("aucune image"));
            Assert.That(MesureDeLaCadence.Juger(null, r.imagesParSecondeAuMoins, r.partDesImagesTenues).Tenu, Is.False);
            Assert.That(MesureDeLaCadence.Juger(Images(10, 0.001), 0, r.partDesImagesTenues).Tenu, Is.False, "un seuil de 0 passe");
        }

        [Test]
        public void UnSeuilDeDixMilleImagesParSecondeEchoue()
        {
            var faux = Object.Instantiate(ReglagesLivres());
            try
            {
                faux.imagesParSecondeAuMoins = 10000;
                // Des images à 1000 par seconde, bien au-dessus de 60, ne tiennent pas 10 000.
                var jugement = MesureDeLaCadence.Juger(Images(1000, 0.001), faux.imagesParSecondeAuMoins, faux.partDesImagesTenues);
                Assert.That(jugement.Tenu, Is.False);
                Assert.That(jugement.part, Is.EqualTo(0));
            }
            finally
            {
                Object.DestroyImmediate(faux);
            }
        }

        [Test]
        public void UnePartTenueSousLeSeuilEchoue()
        {
            var r = ReglagesLivres();
            // 98 images tenues sur 100, quand il en faut 99.
            var durees = Images(98, 1.0 / 90).Concat(Images(2, 1.0 / 30)).ToList();
            var jugement = MesureDeLaCadence.Juger(durees, r.imagesParSecondeAuMoins, r.partDesImagesTenues);
            Assert.That(jugement.Tenu, Is.False, "98 images sur 100 passent un seuil de " + r.partDesImagesTenues);
            Assert.That(jugement.tenues, Is.EqualTo(98));
            Assert.That(jugement.fautes, Has.Count.EqualTo(1).And.Some.Contains("98 %"));

            var tenu = Images(99, 1.0 / 90).Concat(Images(1, 1.0 / 30)).ToList();
            Assert.That(MesureDeLaCadence.Juger(tenu, r.imagesParSecondeAuMoins, r.partDesImagesTenues).Tenu, Is.True, "99 images sur 100 ne passent pas");
        }

        // Une image de la durée `duree` sans aucun événement relevé.
        static MesureDeLaCadence.ImageMesuree Image(double duree) => new MesureDeLaCadence.ImageMesuree { duree = duree };

        [Test]
        public void UneImageLongueSansCauseReleveeEstDiteCauseInconnue()
        {
            var images = new[] { Image(1.0 / 120), Image(0.03), Image(1.0 / 120) };
            var jugees = MesureDeLaCadence.JugerLesImagesLongues(images, 60);
            Assert.That(jugees.fautes, Is.Empty, string.Join("\n", jugees.fautes));
            Assert.That(jugees.longues, Has.Count.EqualTo(1), "l'image de 30 ms n'est pas dite longue, ou une image tenue l'est");
            Assert.That(jugees.longues[0].rang, Is.EqualTo(1));
            Assert.That(jugees.longues[0].causes, Is.EqualTo(new[] { MesureDeLaCadence.CAUSE_INCONNUE }), "une image longue sans cause relevée est passée sous silence");
        }

        [Test]
        public void UneImageSousLeSeuilNEstPasListee()
        {
            // Une image de 1/60 s tient 60 images par seconde, même chargée d'événements : la borne est comprise.
            var chargee = Image(1.0 / 60);
            chargee.chiffresEcrits = 3;
            chargee.ramassages = 1;
            var jugees = MesureDeLaCadence.JugerLesImagesLongues(new[] { chargee, Image(0.001) }, 60);
            Assert.That(jugees.fautes, Is.Empty);
            Assert.That(jugees.longues, Is.Empty, "une image tenue est dite longue");
        }

        [Test]
        public void DeuxCausesDansUneMemeImageSontDitesToutes()
        {
            var image = Image(0.025);
            image.chiffresEcrits = 1;
            image.ramassages = 1;
            image.actions = 1;
            image.action = ActionDuHeros.Attaque;
            var jugees = MesureDeLaCadence.JugerLesImagesLongues(new[] { image }, 60);
            Assert.That(jugees.longues, Has.Count.EqualTo(1));
            Assert.That(jugees.longues[0].causes, Is.EquivalentTo(new[] { MesureDeLaCadence.CAUSE_CHIFFRE_ECRIT, MesureDeLaCadence.CAUSE_RAMASSAGE, MesureDeLaCadence.PREFIXE_CAUSE_ACTION + "attaque" }));
            Assert.That(jugees.longues[0].causes, Has.None.EqualTo(MesureDeLaCadence.CAUSE_INCONNUE), "une image qui a ses causes est dite inconnue");

            // Chaque événement relevé est une cause.
            var toutes = new MesureDeLaCadence.ImageMesuree
            {
                duree = 0.025, ramassages = 1, ennemisFabriques = 1, corpsPoses = 1, marquesFabriquees = 1, eclatements = 1,
                textesFabriques = 1, chiffresEcrits = 1, maillagesRefaits = 1, actions = 1, action = ActionDuHeros.Dash,
            };
            var causes = MesureDeLaCadence.CausesDe(toutes);
            Assert.That(causes, Has.Count.EqualTo(9), string.Join(", ", causes));
            Assert.That(causes, Has.None.EqualTo(MesureDeLaCadence.CAUSE_INCONNUE));
        }

        [Test]
        public void UnReleveDImagesVideEchoue()
        {
            Assert.That(MesureDeLaCadence.JugerLesImagesLongues(new MesureDeLaCadence.ImageMesuree[0], 60).fautes, Has.Some.Contains("aucune image relevée"));
            Assert.That(MesureDeLaCadence.JugerLesImagesLongues(null, 60).fautes, Is.Not.Empty, "un relevé absent passe");
            Assert.That(MesureDeLaCadence.JugerLesImagesLongues(new[] { Image(0.03) }, 0).fautes, Is.Not.Empty, "un seuil de 0 passe");
        }

        [Test]
        public void LesCausesSeComptentDansLesLonguesEtDansToutes()
        {
            var ecrit = Image(1.0 / 120);
            ecrit.chiffresEcrits = 1;
            var longueEcrite = Image(0.03);
            longueEcrite.chiffresEcrits = 1;
            var images = new[] { ecrit, ecrit, longueEcrite, Image(0.03), Image(1.0 / 120) };
            var jugees = MesureDeLaCadence.JugerLesImagesLongues(images, 60);
            var comptes = MesureDeLaCadence.CompterLesCauses(images, jugees);
            Assert.That(comptes, Is.EquivalentTo(new[] { (MesureDeLaCadence.CAUSE_CHIFFRE_ECRIT, 1, 3), (MesureDeLaCadence.CAUSE_INCONNUE, 1, 2) }));
            // La durée par cause : trois images écrites, de 1/120, 1/120 et 30 ms.
            var durees = MesureDeLaCadence.DureesParCause(images);
            var ecrites = durees.Single(d => d.cause == MesureDeLaCadence.CAUSE_CHIFFRE_ECRIT);
            Assert.That(ecrites.images, Is.EqualTo(3));
            Assert.That(ecrites.plusLongueMs, Is.EqualTo(30).Within(1e-6));
            Assert.That(ecrites.moyenneMs, Is.EqualTo((1000.0 / 120 * 2 + 30) / 3).Within(1e-6));
        }

        [Test]
        public void LesEnnemisDeLaMesureOntUnCorpsASquelette()
        {
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(MesureDeLaCadence.CATALOGUE_LIVRE);
            Assert.That(catalogue, Is.Not.Null, "le catalogue des ennemis n'est pas à " + MesureDeLaCadence.CATALOGUE_LIVRE);
            var types = MesureDeLaCadence.TypesASquelette(catalogue);
            Assert.That(types, Is.EqualTo(catalogue.corpsDesEnnemis.types.Select(t => t.type)), "la mesure ne fabrique pas les types qui ont un corps à squelette");
            Assert.That(types, Is.Not.Empty, "aucun type à squelette : la mesure ne prouverait rien");
            Assert.That(MesureDeLaCadence.TypesASquelette(null), Is.Empty);
        }

        static CatalogueDesEnnemis CatalogueLivre()
        {
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(MesureDeLaCadence.CATALOGUE_LIVRE);
            Assert.That(catalogue, Is.Not.Null, "le catalogue des ennemis n'est pas à " + MesureDeLaCadence.CATALOGUE_LIVRE);
            return catalogue;
        }

        [Test]
        public void LesTypesDeLaPremiereSalleSontDixPillards()
        {
            string fichier = Path.Combine(MesureDeLaCadence.DOSSIER_DES_SALLES, PREMIERE_SALLE);
            Assert.That(File.Exists(fichier), Is.True, "la première salle de la run n'est pas à " + fichier);
            var premiere = Salle.LireFichier(fichier);
            var types = MesureDeLaCadence.TypesDeLaSalle(premiere, CatalogueLivre());
            Assert.That(premiere.NombreDEnnemis, Is.EqualTo(PILLARDS_DE_LA_PREMIERE_SALLE), "la première salle de la run n'a plus dix ennemis");
            Assert.That(types, Is.EqualTo(Enumerable.Repeat(TYPE_DU_PILLARD, premiere.NombreDEnnemis)),
                "la mesure ne fabrique pas un pillard par ennemi de la première salle");
            Assert.That(MesureDeLaCadence.FauteDesTypesDeLaSalle("serie-1-salle-1", types), Is.Null);
        }

        [Test]
        public void UneSalleForgeeRendSesTypesDansLOrdreDuFichier()
        {
            var catalogue = CatalogueLivre();
            var deuxVagues = Salle.Lire("vague apres 2 : contact contact\nvague apres 4 : lourd contact\n");
            Assert.That(MesureDeLaCadence.TypesDeLaSalle(deuxVagues, catalogue), Is.EqualTo(new[] { "contact", "contact", "lourd", "contact" }));
            var uneVague = Salle.Lire("vague apres 2 : lourd contact lourd\n");
            Assert.That(MesureDeLaCadence.TypesDeLaSalle(uneVague, catalogue), Is.EqualTo(new[] { "lourd", "contact", "lourd" }));
            // Un type sans corps à squelette ne se fabrique pas : il disparaît, les autres gardent leur ordre.
            Assert.That(MesureDeLaCadence.TypesASquelette(catalogue), Does.Not.Contain("rodeur"), "le rodeur a maintenant un corps à squelette : le contrôle ne prouve plus rien");
            var avecUnRodeur = Salle.Lire("vague apres 2 : contact rodeur lourd\n");
            Assert.That(MesureDeLaCadence.TypesDeLaSalle(avecUnRodeur, catalogue), Is.EqualTo(new[] { "contact", "lourd" }));
        }

        [Test]
        public void UneSalleSansTypeASqueletteEstRefusee()
        {
            var catalogue = CatalogueLivre();
            Assert.That(MesureDeLaCadence.TypesASquelette(catalogue), Does.Not.Contain("rodeur"), "le rodeur a maintenant un corps à squelette : le contrôle ne prouve plus rien");
            var sansSquelette = Salle.Lire("vague apres 2 : rodeur rodeur\n");
            var types = MesureDeLaCadence.TypesDeLaSalle(sansSquelette, catalogue);
            Assert.That(types, Is.Empty);
            Assert.That(MesureDeLaCadence.FauteDesTypesDeLaSalle("forgee", types),
                Is.EqualTo("la salle « forgee » ne fait entrer aucun type à corps à squelette : la mesure ne prouve rien"));
            Assert.That(MesureDeLaCadence.FauteDesTypesDeLaSalle("forgee", null), Is.Not.Null);
            Assert.That(MesureDeLaCadence.FauteDesTypesDeLaSalle("forgee", new[] { "contact" }), Is.Null);
            Assert.That(MesureDeLaCadence.TypesDeLaSalle(null, catalogue), Is.Empty);
        }

        [Test]
        public void LeReleveDitLesEnnemisFabriquesLeurDossierEtLeurSalle()
        {
            var dossiers = new Dictionary<string, string> { { "contact", "pillard" }, { "lourd", "porte-bouclier" } };
            Assert.That(MesureDeLaCadence.LigneDesEnnemisFabriques(Enumerable.Repeat("contact", 10), dossiers, "serie-1-salle-1"),
                Is.EqualTo("ennemis fabriqués : 10 × contact (pillard), d'après serie-1-salle-1"));
            Assert.That(MesureDeLaCadence.LigneDesEnnemisFabriques(new[] { "lourd", "contact", "lourd" }, dossiers, "x"),
                Is.EqualTo("ennemis fabriqués : 2 × lourd (porte-bouclier), 1 × contact (pillard), d'après x"));
            Assert.That(MesureDeLaCadence.LigneDesEnnemisFabriques(new[] { "inconnu" }, dossiers, "x"), Does.Contain("inconnu (sans corps)"));
        }

        [Test]
        public void LesGestesDesEnnemisSeJugentCommeCeuxDuHeros()
        {
            Assert.That(MesureDeLaCadence.JugerLesGestes(new[] { AnimationDeLEnnemi.REPOS, AnimationDeLEnnemi.MARCHE }, "les ennemis"), Has.Some.StartsWith("les ennemis : seulement 1 geste"));
            Assert.That(MesureDeLaCadence.JugerLesGestes(new[] { AnimationDeLEnnemi.MARCHE, AnimationDeLEnnemi.ANNONCE }, "les ennemis"), Is.Empty);
        }
    }
}
