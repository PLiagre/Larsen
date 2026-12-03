using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La page « Répertoire » de la pause, sur la scène de la run montée loin de l'arène, avec le fichier de run du jeu, ses
    // quinze objets et un fichier du joueur à soi : la sixième ligne de la pause ouvre, à la place du panneau des lignes,
    // une rangée par emplacement du butin, une case par objet.
    //   - Un fichier qui connaît dix objets (les neuf de départ et un rare de plus) : trois rangées de cinq cases, dans
    //     l'ordre du butin et centrées ; chaque objet connu a la couleur de sa rareté et son nom dessous, chacun des cinq
    //     inconnus la couleur de l'inconnu et pas de nom ; le compte dit « 10 sur 15 » ; le retour nomme ses touches.
    //     Valider, cliquer, reprendre ou ouvrir la referment sur sa ligne, fermer la pause aussi ; monter ou descendre
    //     dessous ne change pas de ligne ; une seule page est ouverte à la fois.
    //   - Le compte suit la run : à la halte, un objet jamais vu qu'un étal dresse grandit le répertoire, et la page
    //     rouverte le dit, ses cases refaites.
    //   - Sans run, ou sans réglages du butin, la page ne s'ouvre pas et le journal le dit.
    //   - Au pire (les quinze objets connus, tous les noms montrés), la page tient de 1280 × 720 à 1920 × 1080 et sur le Steam
    //     Deck (1280 × 800). Une page sur une toile trop petite, une page trop étroite, une place trop étroite pour son nom,
    //     deux places qui se chevauchent, un compte posé sur une rangée, une page sans objet sont vus fautifs.
    //   - Au clavier, à la souris et à la manette, chaque pression traversant les vraies liaisons d'`EntreesDuTemps`.
    public class PageDuRepertoireTests : RunEnSceneEnEssai
    {
        const string FAUX_A_CABLE = "faux-a-cable";
        const string SEULE_LA_HACHE = "connu hache-du-grand-ampli\n";
        const string TITRE = "Répertoire";
        // Le nombre d'emplacements du butin livré, et d'objets par emplacement.
        const int EMPLACEMENTS = 3;
        const int OBJETS_PAR_EMPLACEMENT = 5;
        // L'écart toléré sur une mesure de la toile, en unités de la toile.
        const float JEU_DE_LA_TOILE = 0.5f;

        EcranDuTemps pause;
        Keyboard clavier;
        Mouse souris;
        Gamepad manette;
        int quittes;
        string materiel;

        public override void Setup()
        {
            base.Setup();
            clavier = InputSystem.AddDevice<Keyboard>();
            souris = InputSystem.AddDevice<Mouse>();
            manette = InputSystem.AddDevice<Gamepad>();

            quittes = 0;
            pause = Poser(new GameObject("Pause d'essai")).AddComponent<EcranDuTemps>();
            pause.horloge = horloge;
            pause.heros = controle;
            pause.combo = combo;
            pause.equipement = equipement;
            pause.reglagesDuButin = reglagesDuButin;
            pause.run = run;
            pause.Quitter = () => quittes++;

            // En EditMode, OnEnable n'est pas appelé : les entrées s'activent à la main.
            pause.Entrees.Activer();
            controle.Entrees.Activer();
        }

        // ------------------------------- ce que la page montre

        // Un fichier du joueur qui connaît les objets de départ du butin et un rare de plus : dix objets sur quinze.
        string DixObjets()
        {
            Assert.That(Butin.Depart, Has.Count.EqualTo(9), "le départ du butin livré n'a plus neuf objets : le test ne prouve rien");
            Assert.That(Butin.Depart.Select(o => o.Nom), Has.No.Member(FAUX_A_CABLE), "le rare ajouté est déjà de départ : le test ne prouve rien");
            Assert.That(Butin.Trouver(FAUX_A_CABLE), Is.Not.Null, "le fichier d'objets du jeu n'a pas « " + FAUX_A_CABLE + " »");
            return string.Concat(Butin.Depart.Select(o => "connu " + o.Nom + "\n")) + "connu " + FAUX_A_CABLE + "\n";
        }

        // Un fichier du joueur qui connaît tout le butin : tous les noms sont montrés.
        string TousLesObjets() => string.Concat(Butin.Objets.Select(o => "connu " + o.Nom + "\n"));

        // Ce que le butin range par emplacement, dans l'ordre : la page montre les objets de cet ordre.
        List<Objet> ObjetsRangesParEmplacement() =>
            Butin.Emplacements.SelectMany(e => Butin.Objets.Where(o => o.Emplacement == e)).ToList();

        // Ouvre la pause, choisit « Répertoire » et le valide.
        void OuvrirLaPage()
        {
            if (!pause.Ouvert) pause.Ouvrir();
            pause.Choisir(LigneDeLEcran.Repertoire);
            pause.Valider();
            Assert.That(pause.PageDuRepertoireOuverte, Is.True, "valider « Répertoire » n'ouvre pas sa page");
        }

        static float CentreX(RectTransform rect) => rect.anchoredPosition.x + rect.sizeDelta.x * 0.5f;

        // Le point d'écran au centre de `rect`, là où un clic le vise.
        static Vector2 Centre(RectTransform rect)
        {
            Assert.That(rect, Is.Not.Null, "le rectangle visé n'existe pas");
            return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        }

        void Cliquer(RectTransform rect) => pause.Traiter(new EntreesDuTemps.Image { clic = true, pointeur = Centre(rect) });

        // Rouge d'abord : sans la sixième ligne, valider « Répertoire » n'ouvre rien. Avec un fichier de dix objets connus, la
        // page prend la place du panneau des lignes : trois rangées de cinq cases dans l'ordre du butin, centrées, chacune
        // de la couleur de la rareté de son objet avec son nom, ou de l'inconnu sans nom ; puis le compte et le retour.
        [Test]
        public void LaPageMontreTroisRangeesDeCinqCasesAvecLeCompteEtLeRetour()
        {
            UtiliserUnFichierDuJoueur(DixObjets());
            Assert.That(run.Repertoire, Has.Count.EqualTo(10), "le fichier du joueur n'est pas lu : le test ne prouve rien");
            OuvrirLaPage();

            Assert.That(pause.PageOuverte, Is.False, "la page des commandes s'ouvre avec celle du répertoire");
            Assert.That(pause.PageDuRepertoire.gameObject.activeInHierarchy, Is.True, "la page ouverte ne se voit pas");
            Assert.That(pause.Panneau.gameObject.activeInHierarchy, Is.False, "le panneau des lignes reste sous la page");
            Assert.That(pause.Page.gameObject.activeInHierarchy, Is.False, "la page des commandes reste allumée sous celle du répertoire");
            Assert.That(pause.Ouvert, Is.True);
            Assert.That(pause.Ligne, Is.EqualTo(LigneDeLEcran.Repertoire));
            Assert.That(pause.TitreDuRepertoire.text, Is.EqualTo(TITRE));
            Assert.That(pause.NomDeLaLigne(LigneDeLEcran.Repertoire).text, Does.Contain(TITRE), "la sixième ligne ne se nomme pas « " + TITRE + " »");

            var attendus = ObjetsRangesParEmplacement();
            Assert.That(attendus, Has.Count.EqualTo(EMPLACEMENTS * OBJETS_PAR_EMPLACEMENT), "le butin livré n'a plus quinze objets : le test ne prouve rien");
            Assert.That(pause.ObjetsDuRepertoire.Select(o => o.Nom), Is.EqualTo(attendus.Select(o => o.Nom)), "la page ne montre pas les objets du butin dans son ordre");
            Assert.That(pause.CasesDuRepertoire, Has.Count.EqualTo(attendus.Count));
            Assert.That(pause.NomsDuRepertoire, Has.Count.EqualTo(attendus.Count));

            // Les rangées : une par emplacement, de haut en bas, chacune de cinq cases de gauche à droite, centrée.
            var cases = pause.CasesDuRepertoire;
            var rangees = Enumerable.Range(0, cases.Count)
                .GroupBy(i => Mathf.RoundToInt(cases[i].rectTransform.anchoredPosition.y))
                .OrderByDescending(g => g.Key).Select(g => g.OrderBy(i => cases[i].rectTransform.anchoredPosition.x).ToList()).ToList();
            Assert.That(rangees, Has.Count.EqualTo(Butin.Emplacements.Count), "la page n'a pas une rangée par emplacement");
            float largeurDeLaPage = pause.PageDuRepertoire.rectTransform.sizeDelta.x;
            for (int r = 0; r < rangees.Count; r++)
            {
                string emplacement = Butin.Emplacements[r];
                var rangee = rangees[r];
                Assert.That(rangee, Has.Count.EqualTo(OBJETS_PAR_EMPLACEMENT), "la rangée de « " + emplacement + " » n'a pas cinq cases");
                Assert.That(rangee.Select(i => pause.ObjetsDuRepertoire[i].Emplacement), Has.All.EqualTo(emplacement), "la rangée de « " + emplacement + " » mêle des emplacements");
                Assert.That(rangee, Is.Ordered, "la rangée de « " + emplacement + " » n'est pas dans l'ordre du butin");
                float milieu = (CentreX(cases[rangee.First()].rectTransform) + CentreX(cases[rangee.Last()].rectTransform)) * 0.5f;
                Assert.That(milieu, Is.EqualTo(largeurDeLaPage * 0.5f).Within(JEU_DE_LA_TOILE), "la rangée de « " + emplacement + " » n'est pas centrée dans la page");
            }

            // Chaque case a la couleur de sa rareté et son nom dessous, ou la couleur de l'inconnu et pas de nom.
            var connus = new HashSet<string>(run.Repertoire.Select(o => o.Nom));
            int connusMontres = 0, inconnusMontres = 0;
            for (int i = 0; i < cases.Count; i++)
            {
                var objet = pause.ObjetsDuRepertoire[i];
                var nom = pause.NomsDuRepertoire[i];
                string ou = "« " + objet.Nom + " »";
                if (connus.Contains(objet.Nom))
                {
                    connusMontres++;
                    Assert.That(cases[i].color, Is.EqualTo(reglagesDuButin.couleursDesRaretes[(int)objet.Rarete]), "la case de " + ou + " n'a pas la couleur de sa rareté");
                    Assert.That(nom.text, Is.EqualTo(TextesDuButin.NomALEcran(objet)), "le nom de " + ou + " n'est pas dit sous sa case");
                }
                else
                {
                    inconnusMontres++;
                    Assert.That(cases[i].color, Is.EqualTo(reglagesDuButin.couleurDUnObjetInconnu), "la case de " + ou + ", inconnu, n'a pas la couleur de l'inconnu");
                    Assert.That(nom.text, Is.Empty, "le nom de " + ou + ", inconnu, est dit");
                }
                Assert.That(CentreX(nom.rectTransform), Is.EqualTo(CentreX(cases[i].rectTransform)).Within(JEU_DE_LA_TOILE), "le nom de " + ou + " n'est pas centré sous sa case");
                Assert.That(-nom.rectTransform.anchoredPosition.y, Is.GreaterThanOrEqualTo(-cases[i].rectTransform.anchoredPosition.y + cases[i].rectTransform.sizeDelta.y - JEU_DE_LA_TOILE),
                    "le nom de " + ou + " n'est pas sous sa case");
            }
            Assert.That(connusMontres, Is.EqualTo(10), "la page ne montre pas dix objets connus");
            Assert.That(inconnusMontres, Is.EqualTo(5), "la page ne montre pas cinq objets inconnus");
            Assert.That(reglagesDuButin.couleurDUnObjetInconnu, Is.Not.EqualTo(reglagesDuButin.couleurDUneCaseVide), "la couleur de l'inconnu est celle d'une case vide");
            Assert.That(reglagesDuButin.couleurDUnObjetInconnu, Is.Not.EqualTo(temps.couleurDuPanneau), "la couleur de l'inconnu est celle du panneau : la case ne se voit pas");
            Assert.That(reglagesDuButin.couleursDesRaretes, Has.None.EqualTo(reglagesDuButin.couleurDUnObjetInconnu), "l'inconnu a la couleur d'une rareté");

            Assert.That(pause.CompteDuRepertoire.text, Is.EqualTo("10 sur 15"));
            var e = pause.Entrees;
            var touches = EntreesDuTemps.Noms(e.Valider, e.Clic, e.Ouvrir, e.Reprendre);
            Assert.That(touches, Is.Not.Empty, "aucune touche pour revenir : le test ne prouve rien");
            foreach (var touche in touches)
                Assert.That(pause.RetourDuRepertoire.text, Does.Contain(touche), "la ligne du retour ne nomme pas « " + touche + " »");
        }

        // ------------------------------- l'ouverture, la fermeture

        // Valider, cliquer, reprendre ou ouvrir referment la page sur sa ligne, la pause restée ouverte ; monter ou descendre
        // dessous ne change pas de ligne ; fermer la pause referme la page ; un clic sur la ligne l'ouvre aussi.
        [Test]
        public void LaPageSeRefermeSurSaLigneEtLaPauseFermeeLaReferme()
        {
            UtiliserUnFichierDuJoueur(DixObjets());
            OuvrirLaPage();

            // La page ouverte, choisir ne fait rien : la ligne reste.
            pause.Traiter(new EntreesDuTemps.Image { descendre = true });
            pause.Traiter(new EntreesDuTemps.Image { monter = true });
            Assert.That(pause.PageDuRepertoireOuverte, Is.True);
            Assert.That(pause.Ligne, Is.EqualTo(LigneDeLEcran.Repertoire), "monter ou descendre sous la page change de ligne");

            foreach (var (geste, image) in new[]
            {
                ("valider", new EntreesDuTemps.Image { valider = true }),
                ("cliquer", new EntreesDuTemps.Image { clic = true, pointeur = Vector2.zero }),
                ("reprendre", new EntreesDuTemps.Image { reprendre = true }),
                ("ouvrir", new EntreesDuTemps.Image { ouvrir = true }),
            })
            {
                if (!pause.PageDuRepertoireOuverte) pause.Valider();
                Assert.That(pause.PageDuRepertoireOuverte, Is.True, "la page ne se rouvre pas avant « " + geste + " »");
                pause.Traiter(image);
                Assert.That(pause.PageDuRepertoireOuverte, Is.False, "« " + geste + " » ne referme pas la page");
                Assert.That(pause.Ouvert, Is.True, "« " + geste + " » ferme la pause au lieu de la page");
                Assert.That(pause.Ligne, Is.EqualTo(LigneDeLEcran.Repertoire), "« " + geste + " » ne revient pas sur « " + TITRE + " »");
                Assert.That(pause.Panneau.gameObject.activeInHierarchy, Is.True, "le panneau ne revient pas après « " + geste + " »");
                Assert.That(pause.PageDuRepertoire.gameObject.activeInHierarchy, Is.False, "la page reste allumée après « " + geste + " »");
            }

            // Fermer la pause referme la page : la pause rouverte montre ses lignes, sur « Reprendre ».
            pause.Valider();
            Assert.That(pause.PageDuRepertoireOuverte, Is.True);
            pause.Fermer();
            Assert.That(pause.PageDuRepertoireOuverte, Is.False, "la pause fermée laisse la page ouverte");
            pause.Ouvrir();
            Assert.That(pause.PageDuRepertoireOuverte, Is.False);
            Assert.That(pause.Panneau.gameObject.activeInHierarchy, Is.True);
            Assert.That(pause.Ligne, Is.EqualTo(LigneDeLEcran.Reprendre));

            // Un clic sur la ligne l'ouvre aussi, et un clic sur la page la referme.
            Cliquer(pause.RectDeLaLigne(LigneDeLEcran.Repertoire));
            Assert.That(pause.PageDuRepertoireOuverte, Is.True, "un clic sur « " + TITRE + " » n'ouvre pas sa page");
            Cliquer(pause.TitreDuRepertoire.rectTransform);
            Assert.That(pause.PageDuRepertoireOuverte, Is.False, "un clic sur la page ne la referme pas");
            Assert.That(pause.Ouvert, Is.True);
        }

        // Une seule page à la fois : ouvrir l'une quand l'autre est ouverte la remplace, et le panneau des lignes ne revient
        // qu'avec la dernière fermée.
        [Test]
        public void UneSeulePageEstOuverteALaFois()
        {
            UtiliserUnFichierDuJoueur(DixObjets());
            OuvrirLaPage();

            pause.OuvrirLaPage();
            Assert.That(pause.PageOuverte, Is.True, "la page des commandes ne s'ouvre pas");
            Assert.That(pause.PageDuRepertoireOuverte, Is.False, "les deux pages sont ouvertes");
            Assert.That(pause.PageDuRepertoire.gameObject.activeInHierarchy, Is.False);
            Assert.That(pause.Page.gameObject.activeInHierarchy, Is.True);

            pause.OuvrirLaPageDuRepertoire();
            Assert.That(pause.PageDuRepertoireOuverte, Is.True, "la page du répertoire ne remplace pas celle des commandes");
            Assert.That(pause.PageOuverte, Is.False, "les deux pages sont ouvertes");
            Assert.That(pause.Page.gameObject.activeInHierarchy, Is.False);
            Assert.That(pause.PageDuRepertoire.gameObject.activeInHierarchy, Is.True);
            Assert.That(pause.Panneau.gameObject.activeInHierarchy, Is.False);

            pause.FermerLaPageDuRepertoire();
            Assert.That(pause.PageDuRepertoireOuverte, Is.False);
            Assert.That(pause.Panneau.gameObject.activeInHierarchy, Is.True, "le panneau des lignes ne revient pas");
            Assert.That(pause.Ligne, Is.EqualTo(LigneDeLEcran.Repertoire));
        }

        // ------------------------------- la page suit la run

        // Rouge d'abord : partie d'un répertoire qui ne connaît que la hache, la run arrive à sa première halte, dont l'étal dresse
        // des objets jamais vus. La page rouverte compte les objets de plus, ses cases refaites : aucune ne reste de l'ouverture
        // d'avant.
        [Test]
        public void LeCompteSuitLaRunALaHalte()
        {
            UtiliserUnFichierDuJoueur(SEULE_LA_HACHE);
            OuvrirLaPage();
            Assert.That(pause.CompteDuRepertoire.text, Is.EqualTo("1 sur " + Butin.Objets.Count), "le compte du départ n'est pas celui du fichier du joueur");
            int avant = run.Repertoire.Count;
            Assert.That(avant, Is.EqualTo(1));
            pause.FermerLaPageDuRepertoire();
            pause.Fermer();

            AllerJusquALaPorteDeLaHalte();
            Assert.That(run.Repertoire, Has.Count.EqualTo(avant), "le répertoire grandit avant la halte : le test ne prouve rien");
            EntrerDansLaHalte();
            Image(atteint + PAS);

            var dresses = marchand.Emplacements.Select(e => marchand.ObjetDe(e)).Where(o => o != null && !run.Run.EtatDeDepart.Connait(o)).ToList();
            Assert.That(dresses, Is.Not.Empty, "l'étal ne dresse aucun objet jamais vu : le test ne prouve rien");
            Assert.That(run.Repertoire, Has.Count.EqualTo(avant + dresses.Count), "le répertoire ne grandit pas d'un objet par place dressée");

            OuvrirLaPage();
            Assert.That(pause.CompteDuRepertoire.text, Is.EqualTo((avant + dresses.Count) + " sur " + Butin.Objets.Count), "le compte n'a pas grandi des objets de l'étal");
            Assert.That(pause.CasesDuRepertoire, Has.Count.EqualTo(Butin.Objets.Count));
            Assert.That(pause.PageDuRepertoire.transform.childCount, Is.EqualTo(3 + 2 * Butin.Objets.Count), "les cases de l'ouverture d'avant restent sous la page");
            foreach (var objet in dresses)
            {
                int rang = pause.ObjetsDuRepertoire.ToList().FindIndex(o => o.Nom == objet.Nom);
                Assert.That(rang, Is.GreaterThanOrEqualTo(0), "la page ne montre pas « " + objet.Nom + " »");
                Assert.That(pause.CasesDuRepertoire[rang].color, Is.EqualTo(reglagesDuButin.couleursDesRaretes[(int)objet.Rarete]), "la case de « " + objet.Nom + " », vu à l'étal, n'a pas la couleur de sa rareté");
                Assert.That(pause.NomsDuRepertoire[rang].text, Is.EqualTo(TextesDuButin.NomALEcran(objet)), "le nom de « " + objet.Nom + " », vu à l'étal, n'est pas dit");
            }
        }

        // ------------------------------- sans run, sans réglages

        // Sans run reliée la page n'a rien à dire : elle ne s'ouvre pas, le panneau reste, et le journal le dit.
        [Test]
        public void SansRunLaPageNeSOuvrePasEtLeJournalLeDit()
        {
            pause.run = null;
            pause.Ouvrir();
            pause.Choisir(LigneDeLEcran.Repertoire);
            LogAssert.Expect(LogType.Error, new Regex("PAUSE : sans run.*répertoire"));
            pause.Valider();
            Assert.That(pause.PageDuRepertoireOuverte, Is.False, "la page s'ouvre sans run");
            Assert.That(pause.PageDuRepertoire.gameObject.activeInHierarchy, Is.False);
            Assert.That(pause.Panneau.gameObject.activeInHierarchy, Is.True, "le panneau des lignes ne reste pas");
            Assert.That(pause.Ouvert, Is.True);
        }

        // Sans réglages du butin, ni cases ni couleurs : la page ne s'ouvre pas non plus, et le journal le dit.
        [Test]
        public void SansReglagesDuButinLaPageNeSOuvrePasEtLeJournalLeDit()
        {
            pause.reglagesDuButin = null;
            pause.Ouvrir();
            pause.Choisir(LigneDeLEcran.Repertoire);
            LogAssert.Expect(LogType.Error, new Regex("PAUSE : sans réglages du butin.*répertoire"));
            pause.Valider();
            Assert.That(pause.PageDuRepertoireOuverte, Is.False, "la page s'ouvre sans réglages du butin");
            Assert.That(pause.Panneau.gameObject.activeInHierarchy, Is.True);
        }

        // ------------------------------- la page tient à l'écran

        // Au pire (les quinze objets connus : tous les noms sont montrés), la page tient de 1280 × 720 à 1920 × 1080 et sur
        // le Steam Deck, sans nom qui revienne à la ligne ni place qui en touche une autre.
        [TestCase(1280, 720)]
        [TestCase(1600, 900)]
        [TestCase(1920, 1080)]
        [TestCase(1280, 800)]
        public void AuPireLaPageTientALEcran(int largeur, int hauteur) => VerifierLaPageAuPireALEcran(largeur, hauteur);

        // Public : le contrôle de la tranche en 1280 × 800 le rejoue.
        public void VerifierLaPageAuPireALEcran(int largeur, int hauteur)
        {
            UtiliserUnFichierDuJoueur(TousLesObjets());
            OuvrirLaPage();
            Assert.That(pause.CompteDuRepertoire.text, Is.EqualTo(Butin.Objets.Count + " sur " + Butin.Objets.Count));
            Assert.That(pause.NomsDuRepertoire.Select(n => n.text), Has.None.Empty, "un nom manque : le pire des noms n'est pas éprouvé");
            var plusLong = pause.NomsDuRepertoire.OrderByDescending(n => n.text.Length).First();
            Assert.That(plusLong.preferredWidth, Is.LessThanOrEqualTo(plusLong.rectTransform.sizeDelta.x), "le plus long des noms revient à la ligne : « " + plusLong.text + " »");

            var fautes = pause.FautesDeLaPageDuRepertoire(largeur, hauteur);
            Assert.That(fautes, Is.Empty, "la page du répertoire ne tient pas à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautes));
            Assert.That(pause.PageDuRepertoire.rectTransform.sizeDelta.y, Is.EqualTo(
                EcranDuTemps.HauteurDeLaPageDuRepertoire(temps, reglagesDuButin, Butin.Emplacements.Count)).Within(JEU_DE_LA_TOILE), "la hauteur de la page n'est pas celle des réglages");
        }

        // Le contrôle sait échouer : une page sur une toile trop petite, une page trop étroite, une place trop étroite pour son
        // nom, deux places qui se chevauchent, un compte ou un retour posé sur une rangée, et une page sans objet sont vus.
        [Test]
        public void LeControleDeLaPageVoitLesFautes()
        {
            // Une page sans objet (jamais remplie) ne prouve rien.
            var vide = pause.FautesDeLaPageDuRepertoire(1920, 1080);
            Assert.That(vide, Has.Some.Contain("aucun objet"), "une page sans objet n'est pas vue");

            UtiliserUnFichierDuJoueur(TousLesObjets());
            OuvrirLaPage();
            Assert.That(pause.FautesDeLaPageDuRepertoire(1920, 1080), Is.Empty, "la page livrée est fautive : le test ne prouve rien");

            // Une toile trop petite : un écran presque carré donne une toile plus étroite que la page.
            var etroite = pause.FautesDeLaPageDuRepertoire(800, 800);
            Assert.That(etroite, Has.Some.Contain("dépasse la toile"), "une page plus large que la toile n'est pas vue");

            // Un compte posé sur la première rangée, un retour posé sur la dernière.
            var compte = pause.CompteDuRepertoire.rectTransform;
            var retour = pause.RetourDuRepertoire.rectTransform;
            var avantCompte = compte.anchoredPosition;
            var avantRetour = retour.anchoredPosition;
            compte.anchoredPosition = new Vector2(CentreX(pause.CasesDuRepertoire[0].rectTransform) - compte.sizeDelta.x * 0.5f, pause.CasesDuRepertoire[0].rectTransform.anchoredPosition.y);
            Assert.That(pause.FautesDeLaPageDuRepertoire(1920, 1080), Has.Some.Contain("se chevauchent"), "un compte posé sur une rangée n'est pas vu");
            compte.anchoredPosition = avantCompte;
            retour.anchoredPosition = new Vector2(CentreX(pause.CasesDuRepertoire.Last().rectTransform) - retour.sizeDelta.x * 0.5f, pause.CasesDuRepertoire.Last().rectTransform.anchoredPosition.y);
            Assert.That(pause.FautesDeLaPageDuRepertoire(1920, 1080), Has.Some.Contain("se chevauchent"), "un retour posé sur une rangée n'est pas vu");
            retour.anchoredPosition = avantRetour;
            Assert.That(pause.FautesDeLaPageDuRepertoire(1920, 1080), Is.Empty, "la page rétablie reste fautive");
        }

        // Une page trop étroite pour ses cinq places sort d'elle-même : la première place est hors de la page.
        [Test]
        public void UnePageTropEtroiteEstVueFautive()
        {
            temps.largeurDeLaPage = 5 * reglagesDuButin.largeurDUnePlaceDuRepertoire;
            UtiliserUnFichierDuJoueur(TousLesObjets());
            OuvrirLaPage();
            var fautes = pause.FautesDeLaPageDuRepertoire(1920, 1080);
            Assert.That(fautes, Has.Some.Contain("sort de la page"), "une page trop étroite pour ses places n'est pas vue");
        }

        // Une place trop étroite pour son nom le fait revenir à la ligne : il déborde de sa rangée. Deux places à écart négatif se
        // chevauchent.
        [Test]
        public void UnNomQuiDebordeEtDeuxPlacesQuiSeChevauchentSontVus()
        {
            var etroite = Object.Instantiate(reglagesDuButin);
            aDetruire.Add(etroite);
            etroite.largeurDUnePlaceDuRepertoire = etroite.coteDUneCaseDuRepertoire;
            pause.reglagesDuButin = etroite;
            UtiliserUnFichierDuJoueur(TousLesObjets());
            OuvrirLaPage();
            Assert.That(pause.FautesDeLaPageDuRepertoire(1920, 1080), Has.Some.Contain("déborde"), "un nom qui revient à la ligne n'est pas vu");
            pause.FermerLaPageDuRepertoire();

            var serrees = Object.Instantiate(reglagesDuButin);
            aDetruire.Add(serrees);
            serrees.ecartEntreLesPlacesDuRepertoire = -serrees.largeurDUnePlaceDuRepertoire * 0.5f;
            pause.reglagesDuButin = serrees;
            pause.OuvrirLaPageDuRepertoire();
            Assert.That(pause.FautesDeLaPageDuRepertoire(1920, 1080), Has.Some.Contain("se chevauchent"), "deux places qui se chevauchent ne sont pas vues");
        }

        // ------------------------------- les trois matériels

        // Une image du jeu : la pause lit ses entrées, puis le héros les siennes.
        void UneImage()
        {
            pause.Traiter(pause.Entrees.Lire(temps.seuilDuStick));
            controle.JouerUneImage(IMAGE_S);
        }

        // Une pression qui n'a pas traversé fait échouer le cas en nommant le matériel et la touche.
        void Constater(string touche, Func<bool> effet, string attendu) =>
            Assert.That(effet(), Is.True, materiel + " : « " + touche + " » " + attendu);

        // Presse un bouton, regarde l'effet à l'image de la pression, puis relâche.
        void Presser(string touche, ButtonControl bouton, Func<bool> effet, string attendu)
        {
            Press(bouton);
            UneImage();
            Constater(touche, effet, attendu);
            Release(bouton);
            UneImage();
        }

        // Un clic au centre de `rect`, regardé à l'image du clic.
        void CliquerSurLaSouris(string touche, RectTransform rect, Func<bool> effet, string attendu)
        {
            Assert.That(rect, Is.Not.Null, materiel + " : le rectangle visé par « " + touche + " » n'existe pas");
            Move(souris.position, Centre(rect));
            Press(souris.leftButton);
            UneImage();
            Constater(touche, effet, attendu);
            Release(souris.leftButton);
            UneImage();
        }

        // Ouvre la pause avec `bouton` et vérifie qu'elle s'est ouverte sur « Reprendre », le héros arrêté.
        void OuvrirLaPause(string touche, ButtonControl bouton)
        {
            Assert.That(pause.Ouvert, Is.False, "la pause est ouverte avant la première pression : le test ne prouve rien");
            Presser(touche, bouton, () => pause.Ouvert, "n'ouvre pas la pause");
            Constater(touche, () => pause.Ligne == LigneDeLEcran.Reprendre, "n'ouvre pas la pause sur « Reprendre »");
            Constater(touche, () => controle.EntreesCoupees, "ouvre la pause sans couper les entrées du héros");
        }

        bool SurLaLigne(LigneDeLEcran ligne) => pause.Ligne == ligne;

        // La page est ouverte à la place du panneau, la pause restée ouverte, le héros toujours arrêté, des cases montrées.
        bool LaPageEstOuverte() => pause.Ouvert && pause.PageDuRepertoireOuverte && pause.CasesDuRepertoire.Count > 0 && controle.EntreesCoupees;

        // La page est refermée sur sa ligne, la pause restée ouverte.
        bool LaPageEstRefermee() => pause.Ouvert && !pause.PageDuRepertoireOuverte && SurLaLigne(LigneDeLEcran.Repertoire);

        // Au clavier : Z deux fois mène de « Reprendre » à « Répertoire », Entrée l'ouvre, Z n'y change rien, Entrée puis Échap
        // la referment sans fermer la pause.
        [Test]
        public void LaPageAuClavier()
        {
            materiel = "clavier";
            UtiliserUnFichierDuJoueur(DixObjets());
            OuvrirLaPause("Échap", clavier.escapeKey);
            Presser("Z", clavier.wKey, () => SurLaLigne(LigneDeLEcran.Quitter), "ne monte pas de « Reprendre » à « Quitter le jeu »");
            Presser("Z", clavier.wKey, () => SurLaLigne(LigneDeLEcran.Repertoire), "ne monte pas à « " + TITRE + " »");
            Presser("Entrée", clavier.enterKey, LaPageEstOuverte, "n'ouvre pas la page du répertoire");
            Presser("Z", clavier.wKey, () => LaPageEstOuverte() && SurLaLigne(LigneDeLEcran.Repertoire), "change de ligne sous la page");
            Presser("S", clavier.sKey, () => LaPageEstOuverte() && SurLaLigne(LigneDeLEcran.Repertoire), "change de ligne sous la page");
            Presser("Entrée", clavier.enterKey, LaPageEstRefermee, "ne referme pas la page, ou ferme la pause");
            Presser("Entrée", clavier.enterKey, LaPageEstOuverte, "ne rouvre pas la page");
            Presser("Échap", clavier.escapeKey, LaPageEstRefermee, "ne referme pas la page, ou ferme la pause");
            Presser("Échap", clavier.escapeKey, () => !pause.Ouvert, "ne reprend pas");
            Assert.That(controle.EntreesCoupees, Is.False, materiel + " : les entrées du héros restent coupées");
            Assert.That(quittes, Is.EqualTo(0), materiel + " : la page a quitté le jeu");
        }

        // À la souris : un clic sur la ligne l'ouvre, un clic sur la page la referme.
        [Test]
        public void LaPageALaSouris()
        {
            materiel = "souris";
            UtiliserUnFichierDuJoueur(DixObjets());
            OuvrirLaPause("Échap", clavier.escapeKey);
            var ligne = pause.RectDeLaLigne(LigneDeLEcran.Repertoire);
            CliquerSurLaSouris("clic sur « " + TITRE + " »", ligne, LaPageEstOuverte, "n'ouvre pas la page du répertoire");
            CliquerSurLaSouris("clic sur la page", pause.CasesDuRepertoire[0].rectTransform, LaPageEstRefermee, "ne referme pas la page, ou ferme la pause");
            CliquerSurLaSouris("clic sur « " + TITRE + " »", ligne, LaPageEstOuverte, "ne rouvre pas la page");
            CliquerSurLaSouris("clic sur le titre de la page", pause.TitreDuRepertoire.rectTransform, LaPageEstRefermee, "ne referme pas la page");
            CliquerSurLaSouris("clic sur « Reprendre »", pause.RectDeLaLigne(LigneDeLEcran.Reprendre), () => !pause.Ouvert, "ne reprend pas");
            Assert.That(quittes, Is.EqualTo(0), materiel + " : la page a quitté le jeu");
        }

        // À la manette : la croix haut mène de « Reprendre » à « Répertoire », le bouton du bas l'ouvre, le bouton de droite, Start
        // et le bouton du bas la referment.
        [Test]
        public void LaPageALaManette()
        {
            materiel = "manette";
            UtiliserUnFichierDuJoueur(DixObjets());
            OuvrirLaPause("Start", manette.startButton);
            Presser("croix haut", manette.dpad.up, () => SurLaLigne(LigneDeLEcran.Quitter), "ne monte pas à « Quitter le jeu »");
            Presser("croix haut", manette.dpad.up, () => SurLaLigne(LigneDeLEcran.Repertoire), "ne monte pas à « " + TITRE + " »");
            Presser("bouton du bas", manette.buttonSouth, LaPageEstOuverte, "n'ouvre pas la page du répertoire");
            Presser("croix haut", manette.dpad.up, () => LaPageEstOuverte() && SurLaLigne(LigneDeLEcran.Repertoire), "change de ligne sous la page");
            Presser("bouton de droite", manette.buttonEast, LaPageEstRefermee, "ne referme pas la page, ou ferme la pause");
            Presser("bouton du bas", manette.buttonSouth, LaPageEstOuverte, "ne rouvre pas la page");
            Presser("Start", manette.startButton, LaPageEstRefermee, "ne referme pas la page, ou ferme la pause");
            Presser("bouton du bas", manette.buttonSouth, LaPageEstOuverte, "ne rouvre pas la page");
            Presser("bouton du bas", manette.buttonSouth, LaPageEstRefermee, "ne referme pas la page");
            Presser("bouton de droite", manette.buttonEast, () => !pause.Ouvert, "ne reprend pas");
            Assert.That(controle.EntreesCoupees, Is.False, materiel + " : les entrées du héros restent coupées");
            Assert.That(quittes, Is.EqualTo(0), materiel + " : la page a quitté le jeu");
        }
    }
}
