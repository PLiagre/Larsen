using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le panneau des commandes en icônes : une toile posée par-dessus l'écran, sous celle de la pause, fabriquée une seule
    // fois, avec un fond opaque et les rangées de `LegendesDesCommandes` posées en icônes, sans aucune phrase ; replié, une
    // seule rangée sur son fond. Ses boutons se dérivent de nouveau quand il se montre ; le pictogramme du coup lancé, et lui
    // seul, s'allume le temps de l'allumage. Son rectangle se calcule des réglages et du nombre de ses lignes, jamais de
    // l'écran, et tient ses bornes.
    // Sa géométrie se prouve avec la caméra de la scène : à plusieurs résolutions, ni le héros ni aucun point du sol à
    // moins de 2 × `rayonDeLaZone` + rayon du héros de lui (là où une zone encore capable de le toucher peut se dessiner) ne
    // passe sous le panneau. Un panneau agrandi, ou un rayon doublé dans la donnée, est vu fautif.
    public class PanneauDesCommandesTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, 300);
        const float TOLERANCE = 1e-3f;
        const int POINTS_DU_CERCLE = 32;
        const int PAS_MAX = 400;

        // Le nom que donne un clavier AZERTY à la touche `w` : le Z.
        static string Azerty(string touche) => touche == "w" ? "Z" : touche == "a" ? "Q" : touche.ToUpperInvariant();

        ReglagesDuHeros reglages;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        PanneauDesCommandes panneau;
        readonly List<GameObject> poses = new List<GameObject>();
        readonly List<Object> aDetruire = new List<Object>();

        [SetUp]
        public void Preparer()
        {
            reglages = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();

            controle = Poser(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(AILLEURS + Vector3.up);
            horloge = Poser(new GameObject("Morceau d'essai", typeof(AudioSource))).AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            controle.horloge = horloge;

            panneau = Poser(new GameObject("Panneau d'essai")).AddComponent<PanneauDesCommandes>();
            panneau.heros = controle;
            panneau.NomDeLaTouche = Azerty;
            panneau.FamilleImposee = FamilleDAppareil.Lettres;
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
            Object.DestroyImmediate(reglages);
            Object.DestroyImmediate(temps);
            Object.DestroyImmediate(couches);
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        // Un fichier texte nommé `nom`, détruit avec le reste.
        TextAsset Texte(string nom, string texte)
        {
            var fichier = new TextAsset(texte) { name = nom };
            aDetruire.Add(fichier);
            return fichier;
        }

        // Les rangées que le panneau doit avoir, relues des liaisons du héros et de la pause pour la famille `famille`.
        List<RangeeDuPanneau> RangeesAttendues(FamilleDAppareil famille)
        {
            using (var pause = new EntreesDuTemps())
                return LegendesDesCommandes.Rangees(controle.Entrees, pause, reglages.suiteDeLAttaque.Length, famille, Azerty);
        }

        // Une rangée dite par ses dessins et ses signes, pour la comparer.
        static string Dit(RangeeDuPanneau rangee) =>
            rangee.nom + " : " + string.Join(" ", rangee.boutons.Select(Dit)) + " → " + string.Join(" ", rangee.coups.Select(Dit));

        static string Dit(IconeDuPanneau icone) => icone.dessin + (icone.allume != null ? "@" + icone.allume : "") + (icone.signe != null ? "[" + icone.signe + "]" : "")
            + (icone.forme != null ? "{" + icone.forme + "}" : "");

        // Les cinq phrases de règles : elles se disent à la page de la pause, le panneau n'en porte aucune.
        string[] PhrasesDeRegles => new[]
        {
            LegendesDesCommandes.PHRASE_DE_LA_ZONE,
            LegendesDesCommandes.PHRASE_HORS_DU_TEMPS,
            LegendesDesCommandes.PHRASE_DE_LA_VIE,
            LegendesDesCommandes.PhraseDuCombo(couches),
            LegendesDesCommandes.PhraseDeLUltime(reglages),
        };

        // ------------------------------- la toile

        [Test]
        public void AvantFabriquerLePanneauNAAucuneToile()
        {
            Assert.That(panneau.Toile, Is.Null, "le panneau a une toile avant d'être fabriqué");
            Assert.That(panneau.GetComponentInChildren<Canvas>(true), Is.Null, "l'objet porte un Canvas avant Fabriquer()");
            Assert.That(panneau.Rangees, Is.Empty);
            Assert.That(panneau.Icones, Is.Empty);
            Assert.That(panneau.IconesDuRappel, Is.Empty);
        }

        [Test]
        public void LaToileEstPoseeParDessusLEcranSousCelleDeLaPauseEtNeRecoitAucuneEntree()
        {
            panneau.Fabriquer();
            Assert.That(panneau.Toile, Is.Not.Null, "Fabriquer() ne crée pas de toile");
            Assert.That(panneau.Toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay), "la toile n'est pas posée par-dessus l'écran");
            Assert.That(panneau.Toile.transform.parent, Is.EqualTo(panneau.transform), "la toile n'est pas l'enfant du panneau");
            // Les autres toiles (la pause, la jauge, le compteur) gardent l'ordre 0 : celle du panneau passe dessous.
            Assert.That(panneau.Toile.sortingOrder, Is.LessThan(0), "la toile du panneau n'est pas sous celle de la pause");
            Assert.That(panneau.Toile.GetComponent<GraphicRaycaster>(), Is.Null, "la toile reçoit des clics");
            Assert.That(panneau.GetComponentsInChildren<EventSystem>(true), Is.Empty, "le panneau pose un EventSystem");
            Assert.That(panneau.Toile.GetComponentsInChildren<Graphic>(true), Is.Not.Empty);
            Assert.That(panneau.Toile.GetComponentsInChildren<Graphic>(true), Has.All.Matches<Graphic>(g => !g.raycastTarget), "un élément du panneau reçoit des clics");
        }

        [Test]
        public void FabriquerDeuxFoisNeFaitQuUneToile()
        {
            panneau.Fabriquer();
            var toile = panneau.Toile;
            int icones = panneau.Icones.Count;
            panneau.Fabriquer();
            Assert.That(panneau.Toile, Is.SameAs(toile), "la deuxième fabrication a remplacé la toile");
            Assert.That(panneau.GetComponentsInChildren<Canvas>(true).Length, Is.EqualTo(1), "il y a plus d'une toile sous le panneau");
            Assert.That(panneau.Icones.Count, Is.EqualTo(icones), "la deuxième fabrication a ajouté des icônes");
        }

        // ------------------------------- les rangées et leurs icônes

        // Rouge d'abord : le panneau porte les rangées des légendes, chacune posée en icônes (ses boutons, une pointe, ses
        // coups), et la rangée repliée ses icônes ; chaque icône a sa texture.
        [TestCase(FamilleDAppareil.Lettres)]
        [TestCase(FamilleDAppareil.PlayStation)]
        [TestCase(FamilleDAppareil.Clavier)]
        public void LesRangeesSontCellesDesLegendesEtChaqueIconeEstPosee(FamilleDAppareil famille)
        {
            panneau.FamilleImposee = famille;
            panneau.Fabriquer();
            var attendues = RangeesAttendues(famille);
            Assert.That(attendues, Is.Not.Empty);
            Assert.That(panneau.FamilleDerivee, Is.EqualTo(famille));
            Assert.That(panneau.Rangees.Select(Dit), Is.EqualTo(attendues.Select(Dit)), "le panneau ne porte pas les rangées des légendes");
            int icones = attendues.Sum(r => r.boutons.Count + 1 + r.coups.Count);
            Assert.That(panneau.Icones, Has.Count.EqualTo(icones), "il n'y a pas une icône par bouton, par pointe et par coup");
            Assert.That(panneau.Icones.Where(i => i.donnee.dessin == LegendesDesCommandes.PUIS).Count(), Is.EqualTo(attendues.Count), "chaque rangée n'a pas sa pointe");
            Assert.That(panneau.IconesDuRappel.Select(i => Dit(i.donnee)), Is.EqualTo(panneau.RangeeRepliee.Select(Dit)));
            Assert.That(panneau.IconesDuRappel, Is.Not.Empty);
            foreach (var icone in panneau.Icones.Concat(panneau.IconesDuRappel))
            {
                Assert.That(icone.image.texture, Is.Not.Null, "l'icône « " + icone.donnee.dessin + " » n'a pas de texture");
                Assert.That(icone.image.texture.width, Is.EqualTo(reglages.resolutionDesIcones), "l'icône « " + icone.donnee.dessin + " » n'est pas tracée à la résolution du réglage");
                Assert.That(icone.signe != null, Is.EqualTo(icone.donnee.signe != null), "l'icône « " + icone.donnee.dessin + " » n'a pas le signe que sa donnée dit");
                Assert.That(icone.forme != null, Is.EqualTo(icone.donnee.forme != null), "l'icône « " + icone.donnee.dessin + " » n'a pas la forme que sa donnée dit");
                if (icone.signe != null) Assert.That(icone.signe.text, Is.EqualTo(icone.donnee.signe));
            }
        }

        // Les rangées, dans l'ordre : trois appuis d'attaque puis les trois coups, le dash et l'attaque puis le coup de dash,
        // la parade, la spéciale, l'ultime, puis marcher, dasher, équiper, la pause ; la rangée repliée : les coups, le coup de
        // dash, la parade, la spéciale, l'ultime, puis le bouton de la pause.
        [Test]
        public void LesRangeesVontDeLaSuiteALaPause()
        {
            panneau.Fabriquer();
            Assert.That(panneau.Rangees.Select(r => r.nom), Is.EqualTo(new[] { "suite", "coup-de-dash", "parade", "speciale", "ultime", "marcher", "dasher", "equiper", "pause" }));
            var suite = panneau.Rangees[0];
            Assert.That(suite.boutons.Select(b => b.action), Is.EqualTo(Enumerable.Repeat("Attaque", reglages.suiteDeLAttaque.Length)), "la suite n'a pas un appui d'attaque par coup");
            Assert.That(suite.coups.Select(c => c.coup), Is.EqualTo(new[] { "coup-1", "coup-2", "coup-3" }));
            Assert.That(panneau.Rangees[1].boutons.Select(b => b.action), Is.EqualTo(new[] { "Dash", "Attaque" }), "le coup de dash n'est pas le dash puis l'attaque");
            Assert.That(panneau.RangeeRepliee.Select(i => i.coup), Is.EqualTo(new[] { "coup-1", "coup-2", "coup-3", "coup-de-dash", "parade", "speciale", "ultime", null }));
            Assert.That(panneau.RangeeRepliee.Last().action, Is.EqualTo("Ouvrir"), "la rangée repliée ne finit pas sur le bouton de la pause");
        }

        // Une suite de deux coups montre deux appuis et deux coups, entier comme replié : le panneau suit l'arme.
        [Test]
        public void UneSuiteDeDeuxCoupsMontreDeuxAppuis()
        {
            reglages.suiteDeLAttaque = reglages.suiteDeLAttaque.Take(2).ToArray();
            panneau.Fabriquer();
            Assert.That(panneau.Rangees[0].boutons, Has.Count.EqualTo(2));
            Assert.That(panneau.Rangees[0].coups.Select(c => c.coup), Is.EqualTo(new[] { "coup-1", "coup-2" }));
            Assert.That(panneau.RangeeRepliee.Count(i => i.coup != null && i.coup.StartsWith("coup-", StringComparison.Ordinal) && i.coup != "coup-de-dash"), Is.EqualTo(2));
        }

        // Rouge d'abord : une arme qui n'enchaîne pas (la masse de ferraille, du fichier à genres) montre un seul appui et un
        // seul coup, entier comme replié, dès que le panneau montré voit l'arme portée ; sans elle, la suite revient.
        [Test]
        public void UneArmeQuiNEnchainePasMontreUnSeulCoup()
        {
            var porteur = Poser(new GameObject("Équipement d'essai")).AddComponent<EquipementDuHeros>();
            var fichier = new TextAsset(ArmesDuHerosTests.TexteAGenres());
            aDetruire.Add(fichier);
            porteur.fichier = fichier;
            Assert.That(porteur.Preparer(), Is.True, "le fichier d'objets à genres est refusé : " + porteur.Refus);
            controle.equipement = porteur;
            panneau.Fabriquer();
            Assert.That(panneau.Rangees[0].boutons, Has.Count.EqualTo(reglages.suiteDeLAttaque.Length), "sans arme, la suite n'a pas ses appuis : le test ne prouve rien");

            var masse = porteur.Butin.Trouver("masse-de-ferraille");
            Assert.That(masse, Is.Not.Null, "le fichier à genres n'a pas la masse de ferraille : le test ne prouve rien");
            Assert.That(masse.Genre, Is.Not.Null);
            Assert.That(masse.Genre.Enchaine, Is.False, "la masse enchaîne : le test ne prouve rien");
            porteur.Echanger(masse.Emplacement, masse);
            panneau.Actualiser();
            Assert.That(panneau.Rangees[0].boutons, Has.Count.EqualTo(1), "une arme qui n'enchaîne pas montre plusieurs appuis");
            Assert.That(panneau.Rangees[0].coups.Select(c => c.coup), Is.EqualTo(new[] { "coup-1" }));
            Assert.That(panneau.RangeeRepliee.Where(i => i.coup != null).Select(i => i.coup), Is.EqualTo(new[] { "coup-1", "coup-de-dash", "parade", "speciale", "ultime" }));
        }

        // Le panneau ne porte aucune phrase : ses seuls textes sont les signes des boutons, d'un mot chacun, et aucune des cinq
        // phrases de règles ; ce que le temps donne n'y est plus.
        [TestCase(FamilleDAppareil.Lettres)]
        [TestCase(FamilleDAppareil.Clavier)]
        public void LePanneauNePorteAucunePhrase(FamilleDAppareil famille)
        {
            panneau.FamilleImposee = famille;
            panneau.Fabriquer();
            var textes = panneau.Toile.GetComponentsInChildren<Text>(true).Select(t => t.text).ToList();
            Assert.That(textes, Is.Not.Empty, "le panneau n'a aucun signe : la preuve ne porte sur rien");
            var signes = panneau.Icones.Concat(panneau.IconesDuRappel).Where(i => i.signe != null).Select(i => i.signe.text).ToList();
            Assert.That(textes, Is.EquivalentTo(signes), "le panneau porte un texte qui n'est pas le signe d'un bouton");
            foreach (var texte in textes)
            {
                Assert.That(texte, Does.Not.Contain(" "), "le panneau porte une phrase : « " + texte + " »");
                Assert.That(texte, Does.Not.Contain("temps"), "le panneau dit ce que le temps donne : « " + texte + " »");
            }
            foreach (var phrase in PhrasesDeRegles) Assert.That(textes, Has.None.EqualTo(phrase), "le panneau dit encore une règle");
        }

        // Le contrôle des phrases sait échouer : un signe de deux mots en est une.
        [Test]
        public void UnSigneDeDeuxMotsSeraitUnePhrase()
        {
            Assert.That("bouton du bas", Does.Contain(" "));
            Assert.That(LegendesDesCommandes.Lignes(controle.Entrees, panneau.EntreesDeLaPause, temps, Azerty).Select(l => l.Texte), Has.Some.Contains(" "),
                "les anciennes lignes en texte n'étaient pas des phrases : le contrôle ne sait pas échouer");
        }

        // Sur une manette à lettres, la lettre du bouton pressé ; sur une PlayStation, sa forme, et aucune lettre ; au clavier,
        // la touche et son nom, et la souris pour frapper.
        [Test]
        public void LesBoutonsSontCeuxDeLaFamille()
        {
            panneau.Fabriquer();
            var attaque = panneau.Icones.First(i => i.donnee.action == "Attaque");
            Assert.That(attaque.donnee.dessin, Is.EqualTo("losange"));
            Assert.That(attaque.donnee.allume, Is.EqualTo("ouest"));
            Assert.That(attaque.signe.text, Is.EqualTo("X"));

            panneau.FamilleImposee = FamilleDAppareil.PlayStation;
            panneau.Actualiser();
            attaque = panneau.Icones.First(i => i.donnee.action == "Attaque");
            Assert.That(attaque.signe, Is.Null, "une manette PlayStation porte une lettre");
            Assert.That(attaque.forme, Is.Not.Null, "une manette PlayStation n'a pas sa forme");
            Assert.That(attaque.donnee.forme, Is.EqualTo("forme-carre"));

            panneau.FamilleImposee = FamilleDAppareil.Clavier;
            panneau.Actualiser();
            Assert.That(panneau.Icones.First(i => i.donnee.action == "Attaque").donnee.dessin, Is.EqualTo("souris"), "au clavier, frapper n'est pas la souris");
            Assert.That(panneau.Icones.First(i => i.donnee.action == "Attaque").donnee.allume, Is.EqualTo("gauche"));
            Assert.That(panneau.Icones.First(i => i.donnee.action == "Dash").signe.text, Is.EqualTo("Espace"));
            Assert.That(panneau.Icones.First(i => i.donnee.action == "Marche").signe.text, Is.EqualTo("ZQSD"), "sur un AZERTY, marcher n'est pas ZQSD");
        }

        // Rouge d'abord : les boutons se dérivent de nouveau quand le panneau se montre. Une liaison changée sous la pause
        // n'y paraît qu'à la réouverture ; un autre appareil pendant qu'il se montre change ses boutons tout de suite.
        [Test]
        public void LesBoutonsSeDeriventDeNouveauQuandLePanneauSeMontre()
        {
            panneau.Fabriquer();
            Assert.That(panneau.Icones.First(i => i.donnee.action == "Parade").signe.text, Is.EqualTo("LB"));
            controle.CouperLesEntrees(true);
            panneau.Actualiser();
            var parade = controle.Entrees.Parade;
            parade.ApplyBindingOverride(parade.bindings.ToList().FindIndex(l => l.path == "<Gamepad>/leftShoulder"), "<Gamepad>/rightShoulder");
            panneau.Actualiser();
            Assert.That(panneau.Icones.First(i => i.donnee.action == "Parade").signe.text, Is.EqualTo("LB"), "caché, le panneau se dérive déjà");
            controle.CouperLesEntrees(false);
            panneau.Actualiser();
            Assert.That(panneau.Icones.First(i => i.donnee.action == "Parade").signe.text, Is.EqualTo("RB"), "remontré, le panneau ne suit pas la liaison changée");

            panneau.FamilleImposee = FamilleDAppareil.Clavier;
            panneau.Actualiser();
            Assert.That(panneau.FamilleDerivee, Is.EqualTo(FamilleDAppareil.Clavier), "l'appareil changé ne change pas les boutons du panneau montré");
            Assert.That(panneau.Icones.First(i => i.donnee.action == "Parade").donnee.dessin, Is.EqualTo("souris"));
        }

        // Une liaison de la pause changée change le bouton de la rangée repliée.
        [Test]
        public void UneLiaisonDeLaPauseChangeeChangeLaRangeeRepliee()
        {
            var ouvrir = panneau.EntreesDeLaPause.Ouvrir;
            panneau.Fabriquer();
            Assert.That(panneau.IconesDuRappel.Last().signe.text, Is.EqualTo("Start"));
            ouvrir.ApplyBindingOverride(ouvrir.bindings.ToList().FindIndex(l => l.path == "<Gamepad>/start"), "<Gamepad>/select");
            panneau.Deriver(FamilleDAppareil.Lettres);
            Assert.That(panneau.IconesDuRappel.Last().signe.text, Is.EqualTo("Select"), "la rangée repliée ne suit pas la liaison de la pause");
        }

        // Un signe trop long pour sa boîte élargit son bouton, jamais ne rapetisse : chaque signe garde la taille du texte du
        // panneau, et son icône est assez large pour lui.
        [Test]
        public void UnSigneTropLongElargitSonBoutonSansRapetisser()
        {
            panneau.FamilleImposee = FamilleDAppareil.Clavier;
            panneau.Fabriquer();
            var signes = panneau.Icones.Concat(panneau.IconesDuRappel).Where(i => i.signe != null).ToList();
            Assert.That(signes, Is.Not.Empty);
            foreach (var icone in signes)
            {
                Assert.That(icone.signe.fontSize, Is.EqualTo(reglages.tailleDuTexteDuPanneau), "le signe « " + icone.signe.text + " » n'a pas la taille du réglage");
                Assert.That(icone.signe.resizeTextForBestFit, Is.False, "le signe « " + icone.signe.text + " » se resserre");
                var boite = panneau.Dessins.Boite(icone.donnee.dessin, icone.donnee.allume) ?? panneau.Dessins.Boite(icone.donnee.dessin, "signe");
                Assert.That(icone.image.rectTransform.sizeDelta.x * boite.Value.width, Is.GreaterThanOrEqualTo(icone.signe.preferredWidth - TOLERANCE),
                    "le signe « " + icone.signe.text + " » déborde de son bouton");
            }
            var espace = signes.First(i => i.signe.text == "Espace");
            Assert.That(espace.image.rectTransform.sizeDelta.x, Is.GreaterThan(reglages.tailleDUneIcone), "« Espace » n'élargit pas sa touche : la preuve ne porte sur rien");
        }

        // ------------------------------- l'allumage

        // Le héros redevient libre.
        void Liberer()
        {
            for (int pas = 0; pas < PAS_MAX && controle.Automate.Etat != EtatDuHeros.Libre; pas++) controle.Avancer(reglages.suiteDeLAttaque[0].coup);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros ne redevient pas libre");
        }

        // Les pictogrammes allumés, entier et replié : ceux de la couleur de l'allumage.
        List<PanneauDesCommandes.IconeALEcran> Allumes() =>
            panneau.Icones.Concat(panneau.IconesDuRappel).Where(i => !i.donnee.EstUnBouton && i.image.color == reglages.couleurDeLAllumage).ToList();

        // L'icône du coup `coup` est allumée, et elle seule, entier comme replié.
        void VoirAllume(string coup, string quand)
        {
            Assert.That(panneau.CoupAllume, Is.EqualTo(coup), quand);
            var allumes = Allumes();
            Assert.That(allumes, Is.Not.Empty, quand + " : aucun pictogramme allumé");
            Assert.That(allumes.Select(i => i.donnee.coup), Has.All.EqualTo(coup), quand + " : un autre pictogramme est allumé");
            Assert.That(allumes, Has.Count.EqualTo(2), quand + " : le pictogramme n'est pas allumé entier et replié");
            foreach (var icone in panneau.Icones.Concat(panneau.IconesDuRappel).Where(i => !i.donnee.EstUnBouton && i.donnee.coup != coup))
                Assert.That(icone.image.color, Is.EqualTo(reglages.couleurDesPictogrammes), quand + " : « " + icone.donnee.dessin + " » n'a pas la couleur des pictogrammes");
        }

        // Rouge d'abord : rien n'est allumé avant le premier coup ; chaque coup lancé (la suite, le coup de dash, la parade, la
        // spéciale, l'ultime) allume son pictogramme, lui seul, pendant la durée de l'allumage ; à sa fin, plus rien.
        [Test]
        public void LIconeDuCoupLanceSAllumeElleSeulePendantSaDuree()
        {
            panneau.Fabriquer();
            Assert.That(panneau.CoupAllume, Is.Null);
            Assert.That(Allumes(), Is.Empty, "un pictogramme est allumé avant le premier coup");

            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.right), Is.True);
            VoirAllume("coup-1", "le premier coup");
            float duree = reglages.DureeDeLAllumage;
            panneau.Avancer(duree * 0.9f);
            VoirAllume("coup-1", "avant la fin de l'allumage");
            panneau.Avancer(duree * 0.2f);
            Assert.That(panneau.CoupAllume, Is.Null, "l'allumage passé, le coup reste allumé");
            Assert.That(Allumes(), Is.Empty, "l'allumage passé, un pictogramme reste allumé");

            Liberer();
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.right), Is.True);
            Assert.That(controle.Automate.AttaqueEnCours.rang, Is.EqualTo(1), "l'attaque pressée libre n'enchaîne pas le deuxième coup : le test ne prouve rien");
            VoirAllume("coup-2", "le deuxième coup");
            Liberer();
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.right), Is.True);
            VoirAllume("coup-3", "le troisième coup");
            Liberer();

            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.right), Is.True);
            VoirAllume("coup-de-dash", "le coup de dash");
            Liberer();
            Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True);
            VoirAllume("parade", "la parade");
            Liberer();
            Assert.That(controle.Commander(ActionDuHeros.Speciale, Vector2.right), Is.True);
            VoirAllume("speciale", "la spéciale");
            Liberer();
            for (int i = 0; i < PAS_MAX && !controle.Automate.UltimePret; i++) controle.Automate.Charger();
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.True);
            VoirAllume("ultime", "l'ultime");
            Liberer();
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True);
            Assert.That(panneau.CoupAllume, Is.EqualTo("ultime"), "un dash, qui n'est pas un coup, change l'allumage");
            Assert.That(reglages.DureeDeLAllumage, Is.LessThanOrEqualTo(reglages.dureeMaximaleDeLAllumage));
        }

        [Test]
        public void LePanneauSeCacheTantQuUnEcranAPrisLaMain()
        {
            panneau.Fabriquer();
            Assert.That(panneau.Visible, Is.True, "le panneau fabriqué ne se voit pas");
            Assert.That(panneau.RappelVisible, Is.False, "avant le départ de la run, la rangée repliée se voit avec le panneau");
            controle.CouperLesEntrees(true);
            panneau.Actualiser();
            Assert.That(panneau.Visible, Is.False, "la pause ouverte, le panneau reste affiché sous elle");
            Assert.That(panneau.RappelVisible, Is.False, "la pause ouverte, la rangée repliée reste affichée sous elle");
            Assert.That(panneau.Toile.enabled, Is.False, "la pause ouverte, la toile reste allumée");
            controle.CouperLesEntrees(false);
            panneau.Actualiser();
            Assert.That(panneau.Visible, Is.True, "la pause refermée, le panneau ne revient pas");
            Assert.That(panneau.RappelVisible, Is.False);
        }

        // ------------------------------- ce qui se voit

        [TestCase(true, true, false, false, false, TestName = "CeQuiSeVoit_EcranOuvertRunPartie")]
        [TestCase(true, false, false, false, false, TestName = "CeQuiSeVoit_EcranOuvertAvantLeDepart")]
        [TestCase(false, true, true, false, true, TestName = "CeQuiSeVoit_RunPartie")]
        [TestCase(false, false, true, true, false, TestName = "CeQuiSeVoit_AvantLeDepart")]
        public void CeQuiSeVoitDependDeLEcranEtDeLaRun(bool ecranOuvert, bool runPartie, bool toile, bool panneauMontre, bool rappelMontre)
        {
            var vu = PanneauDesCommandes.CeQuiSeVoit(ecranOuvert, runPartie);
            Assert.That(vu, Is.EqualTo((toile, panneauMontre, rappelMontre)));
        }

        // ------------------------------- le fond, les couleurs

        [Test]
        public void LeFondEstOpaqueEtDeLaCouleurDuReglage()
        {
            panneau.Fabriquer();
            Assert.That(panneau.Fond, Is.Not.Null, "le panneau n'a pas de fond");
            Assert.That(reglages.couleurDuFondDuPanneau.a, Is.EqualTo(1f), "la couleur du fond n'est pas opaque : le jeu se verrait à travers");
            Assert.That(panneau.Fond.color, Is.EqualTo(reglages.couleurDuFondDuPanneau));
            Assert.That(panneau.FondDuRappel.color, Is.EqualTo(reglages.couleurDuFondDuPanneau));
            Assert.That(panneau.Fond.transform.parent, Is.EqualTo(panneau.Toile.transform));
        }

        // Un pictogramme a la couleur des pictogrammes ; un bouton est tracé de la couleur des boutons, sa partie pressée de
        // celle du bouton allumé ; un signe a la couleur des signes, ou celle du fond sur une partie allumée.
        [Test]
        public void LesIconesOntLesCouleursDuReglage()
        {
            panneau.Fabriquer();
            foreach (var icone in panneau.Icones.Concat(panneau.IconesDuRappel))
            {
                if (!icone.donnee.EstUnBouton)
                {
                    Assert.That(icone.image.color, Is.EqualTo(reglages.couleurDesPictogrammes), "« " + icone.donnee.dessin + " » n'a pas la couleur des pictogrammes");
                    continue;
                }
                Assert.That(icone.image.color, Is.EqualTo(Color.white), "un bouton est teinté par-dessus sa texture");
                var couleurs = ((Texture2D)icone.image.texture).GetPixels().Where(p => p.a > 0.99f).Select(p => new Color(p.r, p.g, p.b, 1)).ToList();
                Assert.That(couleurs, Is.Not.Empty, "le bouton « " + icone.donnee.dessin + " » n'a aucun pixel plein");
                var boutons = new Color(reglages.couleurDesBoutons.r, reglages.couleurDesBoutons.g, reglages.couleurDesBoutons.b, 1);
                var allume = new Color(reglages.couleurDuBoutonAllume.r, reglages.couleurDuBoutonAllume.g, reglages.couleurDuBoutonAllume.b, 1);
                Assert.That(couleurs, Has.All.Matches<Color>(c => EntreLesDeux(c, boutons, allume)), "le bouton « " + icone.donnee.dessin + " » a une couleur qui n'est pas du réglage");
                if (icone.donnee.allume != null && icone.donnee.dessin != "touche")
                    Assert.That(couleurs.Any(c => Proche(c, allume)), Is.True, "le bouton « " + icone.donnee.dessin + " » n'allume pas sa partie pressée");
                if (icone.signe != null)
                    Assert.That(icone.signe.color, Is.EqualTo(icone.donnee.allume != null ? reglages.couleurDuFondDuPanneau : reglages.couleurDesSignes), "le signe « " + icone.signe.text + " » n'a pas sa couleur");
            }
        }

        static bool Proche(Color a, Color b) => Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f;

        // Vrai si `c` est l'une des deux couleurs, ou un mélange des deux : le bord adouci d'une partie allumée sur le corps.
        static bool EntreLesDeux(Color c, Color a, Color b)
        {
            float t = Mathf.Clamp01(Mathf.Abs(b.r - a.r) > Mathf.Abs(b.b - a.b) ? (c.r - a.r) / (b.r - a.r) : (c.b - a.b) / (b.b - a.b));
            return Proche(c, Color.Lerp(a, b, t));
        }

        [Test]
        public void LesCouleursDuReglageLivreSontFroidesLeFondEstSombre()
        {
            var fond = reglages.couleurDuFondDuPanneau;
            Assert.That(fond.a, Is.EqualTo(1f), "le fond n'est pas opaque");
            foreach (var couleur in new[] { fond, reglages.couleurDuTexteDuPanneau, reglages.couleurDesPictogrammes, reglages.couleurDesBoutons, reglages.couleurDuBoutonAllume, reglages.couleurDesSignes })
            {
                Assert.That(couleur.b, Is.GreaterThan(couleur.r), "la couleur n'est pas froide : " + couleur);
                Assert.That(couleur.r, Is.LessThan(Mathf.Max(couleur.g, couleur.b)), "le rouge domine la couleur, qui n'est pas froide : " + couleur);
            }
            Color.RGBToHSV(fond, out _, out _, out float valeurDuFond);
            Color.RGBToHSV(reglages.couleurDesPictogrammes, out _, out _, out float valeurDesPictogrammes);
            Color.RGBToHSV(reglages.couleurDesSignes, out _, out _, out float valeurDesSignes);
            Assert.That(valeurDuFond, Is.LessThan(valeurDesPictogrammes), "le fond n'est pas plus sombre que les pictogrammes : ils ne se liraient pas");
            Assert.That(valeurDuFond, Is.LessThan(valeurDesSignes), "le fond n'est pas plus sombre que les signes : ils ne se liraient pas");
        }

        // ------------------------------- la disposition, calculée des réglages

        // Le nombre de lignes du panneau entier, recompté ici : un enchaînement par ligne, sauf ceux qui ne donnent pas de
        // coup (un bouton et un pictogramme sans coup), deux par ligne.
        static int Lignes(IReadOnlyList<RangeeDuPanneau> rangees)
        {
            int simples = rangees.Count(r => r.boutons.Count == 1 && r.coups.Count == 1 && r.coups[0].coup == null);
            return rangees.Count - simples + (simples + 1) / 2;
        }

        // Le rectangle que le panneau doit avoir, recalculé ici de la façon la plus plate : la marge au coin, la largeur du
        // réglage, et une hauteur faite du rembourrage, d'une icône par ligne et des espaces.
        Rect Attendu()
        {
            int lignes = Lignes(panneau.Rangees);
            float hauteur = reglages.rembourrageDuPanneau * 2 + lignes * reglages.tailleDUneIcone + (lignes - 1) * reglages.espaceEntreLesRangeesDIcones;
            return new Rect(reglages.margeDuPanneau, reglages.margeDuPanneau, reglages.largeurDuPanneau, hauteur);
        }

        [Test]
        public void LeRectangleSeCalculeDesReglagesEtDuNombreDeLignes()
        {
            foreach (var champ in new[] { reglages.margeDuPanneau, reglages.largeurDuPanneau, reglages.rembourrageDuPanneau, reglages.tailleDUneIcone, reglages.espaceEntreLesRangeesDIcones })
                Assert.That(champ, Is.GreaterThan(0), "un réglage du panneau n'est pas réglé");
            panneau.Fabriquer();
            Assert.That(Lignes(panneau.Rangees), Is.EqualTo(7), "les neuf enchaînements ne tiennent pas sur sept lignes");
            float echelle = panneau.Toile.scaleFactor > 0 ? panneau.Toile.scaleFactor : 1;
            var attendu = Attendu();
            var rect = panneau.RectangleALEcran;
            Assert.That(rect.x, Is.EqualTo(attendu.x * echelle).Within(TOLERANCE), "le panneau n'est pas à la marge du bord gauche");
            Assert.That(rect.y, Is.EqualTo(attendu.y * echelle).Within(TOLERANCE), "le panneau n'est pas à la marge du bord bas");
            Assert.That(rect.width, Is.EqualTo(attendu.width * echelle).Within(TOLERANCE), "la largeur du panneau ne vient pas du réglage");
            Assert.That(rect.height, Is.EqualTo(attendu.height * echelle).Within(TOLERANCE), "la hauteur du panneau n'est pas celle des réglages et des lignes");
            var fond = panneau.Fond.rectTransform;
            Assert.That(fond.anchoredPosition, Is.EqualTo(attendu.position), "le fond n'est pas posé au rectangle du panneau");
            Assert.That(fond.sizeDelta, Is.EqualTo(attendu.size), "le fond n'a pas la taille du rectangle du panneau");
        }

        [Test]
        public void UnReglageChangeChangeLeRectangle()
        {
            panneau.Fabriquer();
            float avant = panneau.RectangleALEcran.height;
            int lignes = Lignes(panneau.Rangees);
            reglages.tailleDUneIcone += 4;
            Assert.That(PanneauDesCommandes.Rectangle(reglages, panneau.Rangees).height, Is.EqualTo(avant + 4 * lignes).Within(TOLERANCE), "la hauteur ne suit pas la taille des icônes");
        }

        // Le rectangle de la rangée repliée : la marge au coin, la largeur du panneau, le rembourrage replié autour d'une icône
        // repliée ; son fond y est posé.
        [Test]
        public void LaRangeeReplieeEstEnBasAGaucheALaMargeSurUneIcone()
        {
            panneau.Fabriquer();
            var attendu = new Rect(reglages.margeDuPanneau, reglages.margeDuPanneau, reglages.largeurDuPanneau,
                reglages.rembourrageDuPanneauReplie * 2 + reglages.tailleDUneIconeRepliee);
            Assert.That(PanneauDesCommandes.RectangleDuRappel(reglages), Is.EqualTo(attendu));
            Assert.That(panneau.FondDuRappel.rectTransform.anchoredPosition, Is.EqualTo(attendu.position));
            Assert.That(panneau.FondDuRappel.rectTransform.sizeDelta, Is.EqualTo(attendu.size));
            foreach (var icone in panneau.IconesDuRappel)
                Assert.That(icone.image.rectTransform.sizeDelta.y, Is.EqualTo(reglages.tailleDUneIconeRepliee).Within(TOLERANCE), "une icône repliée n'a pas la taille du réglage");
        }

        // Les fautes de bornes d'un panneau : plus haut que sa hauteur maximale, ou une icône qui sort de son rectangle. Un
        // panneau sans icône ne prouve rien.
        static List<string> FautesDeBornes(Rect rect, float hauteurMaximale, IEnumerable<PanneauDesCommandes.IconeALEcran> icones)
        {
            var fautes = new List<string>();
            if (rect.height > hauteurMaximale + TOLERANCE) fautes.Add("le panneau " + rect + " passe sa hauteur maximale " + hauteurMaximale);
            var liste = icones.ToList();
            if (liste.Count == 0) fautes.Add("aucune icône : le contrôle ne prouve rien");
            foreach (var icone in liste)
            {
                var r = icone.image.rectTransform;
                var ou = new Rect(r.anchoredPosition.x, r.anchoredPosition.y - r.sizeDelta.y, r.sizeDelta.x, r.sizeDelta.y);
                if (ou.xMin < rect.xMin - TOLERANCE || ou.xMax > rect.xMax + TOLERANCE || ou.yMin < rect.yMin - TOLERANCE || ou.yMax > rect.yMax + TOLERANCE)
                    fautes.Add("l'icône « " + icone.donnee.dessin + " » " + ou + " sort du panneau " + rect);
            }
            return fautes;
        }

        // Rouge d'abord : dans chaque famille, le panneau entier tient dans 380 × 312 et la rangée repliée dans 380 × 44, leurs
        // icônes dedans ; un panneau trop haut et une icône hors du panneau sont vus.
        [TestCase(FamilleDAppareil.Lettres)]
        [TestCase(FamilleDAppareil.PlayStation)]
        [TestCase(FamilleDAppareil.Clavier)]
        public void LesRectanglesEntierEtReplieTiennentLeursBornes(FamilleDAppareil famille)
        {
            Assert.That(reglages.largeurDuPanneau, Is.LessThanOrEqualTo(380));
            Assert.That(reglages.hauteurMaximaleDuPanneau, Is.LessThanOrEqualTo(312));
            Assert.That(reglages.hauteurMaximaleDuPanneauReplie, Is.LessThanOrEqualTo(44));
            panneau.FamilleImposee = famille;
            panneau.Fabriquer();
            var entier = PanneauDesCommandes.Rectangle(reglages, panneau.Rangees);
            var replie = PanneauDesCommandes.RectangleDuRappel(reglages);
            var fautes = FautesDeBornes(entier, reglages.hauteurMaximaleDuPanneau, panneau.Icones)
                .Concat(FautesDeBornes(replie, reglages.hauteurMaximaleDuPanneauReplie, panneau.IconesDuRappel)).ToList();
            Assert.That(fautes, Is.Empty, famille + " :\n" + string.Join("\n", fautes));

            var trop = new Rect(entier.x, entier.y, entier.width, reglages.hauteurMaximaleDuPanneau + 1);
            Assert.That(FautesDeBornes(trop, reglages.hauteurMaximaleDuPanneau, panneau.Icones), Is.Not.Empty, "un panneau trop haut n'est pas vu");
            var etroit = new Rect(entier.x, entier.y, reglages.tailleDUneIcone, entier.height);
            Assert.That(FautesDeBornes(etroit, reglages.hauteurMaximaleDuPanneau, panneau.Icones), Is.Not.Empty, "une icône hors d'un panneau étroit n'est pas vue");
            Assert.That(FautesDeBornes(entier, reglages.hauteurMaximaleDuPanneau, new PanneauDesCommandes.IconeALEcran[0]), Is.Not.Empty, "un panneau sans icône passe");
        }

        // Le panneau, fait de ses seules icônes, s'arrête sous les cases à 720 de haut ; rallongé d'un pixel au-delà du bas
        // des cases, il les couvre : la preuve sait échouer.
        [Test]
        public void LePanneauSArreteSousLesCasesAuxSeptCentVingtEtRallongeIlLesCouvrirait()
        {
            panneau.Fabriquer();
            DansLaScene(scene =>
            {
                var cases = ZonesSousLePanneau(scene, reglages, couches, 720).First(z => z.nom == "les cases").zone;
                var attendu = Attendu();
                var rect = panneau.RectangleALEcran;
                Assert.That(rect.yMax, Is.EqualTo(attendu.yMax).Within(TOLERANCE), "le haut du panneau n'est pas celui de ses lignes");
                Assert.That(rect.yMax, Is.LessThanOrEqualTo(cases.yMin + TOLERANCE), "le panneau monte jusqu'aux cases");
                var rallonge = new Rect(rect.x, rect.y, rect.width, cases.yMin - rect.y + 1);
                Assert.That(rallonge.Overlaps(cases), Is.True, "rallongé jusque dans les cases, le panneau ne les couvre pas : la preuve ne sait pas échouer");
            });
        }

        [Test]
        public void SansHerosOuSansReglageOuSansDessinsLePanneauSeDesactiveEtNeFaitRien()
        {
            var vide = Poser(new GameObject("Panneau sans héros")).AddComponent<PanneauDesCommandes>();
            Verifier(vide);

            var sansReglage = Poser(new GameObject("Héros sans réglage")).AddComponent<ControleDuHeros>();
            var panneauSansReglage = Poser(new GameObject("Panneau sans réglage")).AddComponent<PanneauDesCommandes>();
            panneauSansReglage.heros = sansReglage;
            Verifier(panneauSansReglage);

            reglages.dessinsDesIcones = null;
            var sansDessins = Poser(new GameObject("Panneau sans dessins")).AddComponent<PanneauDesCommandes>();
            sansDessins.heros = controle;
            Verifier(sansDessins);
        }

        static void Verifier(PanneauDesCommandes seul)
        {
            // Hors du mode Jeu, Unity n'appelle pas Awake : le test l'appelle comme il le ferait au démarrage.
            LogAssert.Expect(LogType.Error, new Regex("PANNEAU DES COMMANDES"));
            typeof(PanneauDesCommandes).GetMethod("Awake", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(seul, null);
            Assert.That(seul.enabled, Is.False, "le panneau incomplet reste actif : " + seul.name);
            seul.Fabriquer();
            Assert.That(seul.Toile, Is.Null, "le panneau incomplet fabrique une toile : " + seul.name);
        }

        // ------------------------------- le panneau et la run

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => 48000;
        }

        // Une source qui ne joue rien : l'horloge ne se recale pas sur elle.
        sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        // Une run de deux salles qui jouent la même salle d'une vague, sur l'horloge audio posée par le test.
        // Une vague d'un seul tireur, qui se touche dès son entrée : il ne sort pas de la neige.
        const string SALLE_DE_LA_RUN = "vague apres 2 : tireur@nord-est\n";
        const string RUN_DE_DEUX_SALLES = "serie 2 : premiere seconde\ngain salle 10\ngain cuivre 30\nprix commun 20\nprix rare 45\nprix legendaire 90\n";
        const int TEMPS_DE_L_ENTREE = 8;
        const double PAS = 0.25;

        // Rouge d'abord : relié à une run, le panneau est entier avant son départ ; une fois partie, il ne laisse que le
        // rappel, pendant le combat comme salle nettoyée ; la pause ouverte cache tout, et la run finie aussi (l'écran de fin
        // a la parole) ; la mort et la relance le rendent entier.
        [Test]
        public void LePanneauSeCacheDesLeDepartDeLaRunNeLaisseQueLeRappelEtRevientEntierApresLaMort()
        {
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            horloge.FabriqueDesSorties = (c, audio) => new SortieMuette();
            var source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            double dureeDUnTemps = 60.0 / temps.tempo;

            var reglagesDeLaSalle = SalleEnSceneTests.ReglagesLivres();
            aDetruire.Add(reglagesDeLaSalle);
            var objetDeLaSalle = Poser(new GameObject("Salle d'essai"));
            objetDeLaSalle.transform.position = AILLEURS + new Vector3(30, 0, 0);
            var salle = objetDeLaSalle.AddComponent<ControleDeLaSalle>();
            salle.reglages = reglagesDeLaSalle;
            salle.fichier = Texte("salle", SALLE_DE_LA_RUN);
            salle.catalogue = TroisEnnemisTests.CatalogueLivre();
            salle.heros = controle;
            salle.horloge = horloge;
            var depart = new GameObject("Départ");
            depart.transform.SetParent(objetDeLaSalle.transform, false);
            salle.depart = depart.transform;
            var entree = new GameObject("nord-est");
            entree.transform.SetParent(objetDeLaSalle.transform, false);
            entree.transform.localPosition = new Vector3(7, 0, 7);
            salle.entrees = new[] { entree.transform };

            var equipement = Poser(new GameObject("Équipement d'essai")).AddComponent<EquipementDuHeros>();
            equipement.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            var run = Poser(new GameObject("Run d'essai")).AddComponent<ControleDeLaRun>();
            run.fichier = Texte("run", RUN_DE_DEUX_SALLES);
            run.salles = new[] { Texte("premiere", SALLE_DE_LA_RUN), Texte("seconde", SALLE_DE_LA_RUN) };
            run.salle = salle;
            run.heros = controle;
            run.horloge = horloge;
            run.equipement = equipement;
            run.Brancher();
            var relance = Poser(new GameObject("Relance d'essai")).AddComponent<Relance>();
            relance.heros = controle;
            relance.salle = salle;
            relance.equipement = equipement;
            relance.run = run;
            relance.Brancher();

            void Image(double t)
            {
                source.TempsDsp = horloge.Depart + t * dureeDUnTemps;
                salle.Actualiser();
                run.Actualiser();
                panneau.Actualiser();
            }
            void VoirLePanneauEntier(string quand)
            {
                Assert.That(panneau.Visible, Is.True, "le panneau entier ne se voit pas, " + quand);
                Assert.That(panneau.RappelVisible, Is.False, "le rappel se voit avec le panneau, " + quand);
                Assert.That(panneau.Icones.Select(i => i.image.enabled), Has.All.True, "une icône du panneau est cachée, " + quand);
            }
            void VoirLeRappelSeul(string quand)
            {
                Assert.That(panneau.Toile.enabled, Is.True, "la toile est éteinte, " + quand);
                Assert.That(panneau.RappelVisible, Is.True, "le rappel ne se voit pas, " + quand);
                Assert.That(panneau.Visible, Is.False, "le panneau entier se voit, " + quand);
                Assert.That(panneau.Icones.Select(i => i.image.enabled), Has.All.False, "une icône du panneau entier se voit, " + quand);
                Assert.That(panneau.IconesDuRappel.Select(i => i.image.enabled), Has.All.True, "une icône de la rangée repliée est cachée, " + quand);
            }

            panneau.run = run;
            panneau.salle = salle;
            panneau.Fabriquer();
            Image(TEMPS_DE_L_ENTREE - 1);
            Assert.That(run.Partie, Is.False, "la run est partie avant le cercle : le test ne prouve rien");
            VoirLePanneauEntier("avant le départ de la run");

            controle.Placer(salle.depart.position + Vector3.up);
            Physics.SyncTransforms();
            Image(TEMPS_DE_L_ENTREE + 0.5);
            Assert.That(run.Partie, Is.True, "le héros dans le cercle ne fait pas partir la run : le test ne prouve rien");
            VoirLeRappelSeul("la run partie");

            controle.CouperLesEntrees(true);
            panneau.Actualiser();
            Assert.That(panneau.Toile.enabled, Is.False, "la pause ouverte, la toile reste allumée");
            Assert.That(panneau.Visible || panneau.RappelVisible, Is.False, "la pause ouverte, le panneau ou le rappel reste affiché");
            controle.CouperLesEntrees(false);
            panneau.Actualiser();
            VoirLeRappelSeul("la pause refermée");

            for (double t = TEMPS_DE_L_ENTREE + 1; salle.EnnemisVivants == 0; t += PAS)
            {
                Assert.That(t, Is.LessThan(TEMPS_DE_L_ENTREE + 20), "aucun ennemi n'entre : le test ne prouve rien");
                Image(t);
            }
            VoirLeRappelSeul("le combat");
            foreach (var ennemi in salle.Ennemis.ToList()) ennemi.Encaisser(reglages, ennemi.reglages.pointsDeVie);
            Image(TEMPS_DE_L_ENTREE + 20);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Nettoyee), "la salle n'est pas nettoyée : le test ne prouve rien");
            Assert.That(run.Partie, Is.True);
            VoirLeRappelSeul("la salle nettoyée");

            // La run du cœur menée à sa fin, salle après salle : l'écran de fin ouvre, le panneau et le rappel se taisent.
            while (run.Run.Etat != EtatDeRun.Finie)
            {
                if (run.Run.Etat == EtatDeRun.EnSalle) run.Run.Nettoyer();
                run.Run.Prendre(run.Run.Portes.Count - 1);
            }
            Assert.That(run.Finie, Is.True, "la run n'est pas finie : le test ne prouve rien");
            panneau.Actualiser();
            Assert.That(panneau.Toile.enabled, Is.False, "la run finie, la toile reste allumée sous l'écran de fin");
            Assert.That(panneau.Visible || panneau.RappelVisible, Is.False, "la run finie, le panneau ou le rappel reste affiché sous l'écran de fin");

            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            relance.Relancer();
            panneau.Actualiser();
            Assert.That(run.Partie, Is.False, "la relance garde la run : le test ne prouve rien");
            VoirLePanneauEntier("après la mort et la relance");
        }

        // Le panneau face au boss, dans l'arène du boss montée loin de l'arène : entier avant l'entrée, réduit à son rappel
        // pendant le combat comme pendant une run partie, caché le boss tombé, entier de nouveau une fois le boss remis.
        public class FaceAuBoss : BossEnSceneEnEssai
        {
            PanneauDesCommandes panneauDuBoss;

            // Monte l'arène et pose le panneau, relié au héros, à la salle, à la run et au boss, puis le fabrique.
            void Preparer()
            {
                Monter();
                panneauDuBoss = Poser(new GameObject("Panneau d'essai")).AddComponent<PanneauDesCommandes>();
                panneauDuBoss.heros = controle;
                panneauDuBoss.salle = salle;
                panneauDuBoss.run = run;
                panneauDuBoss.boss = boss;
                panneauDuBoss.NomDeLaTouche = Azerty;
                panneauDuBoss.FamilleImposee = FamilleDAppareil.Lettres;
                panneauDuBoss.Fabriquer();
                panneauDuBoss.Actualiser();
            }

            // Une image du jeu, puis celle du panneau.
            void ImageEtPanneau()
            {
                Image(ProchaineImage);
                panneauDuBoss.Actualiser();
            }

            void VoirLePanneauEntier(string quand)
            {
                Assert.That(panneauDuBoss.Visible, Is.True, "le panneau entier ne se voit pas, " + quand);
                Assert.That(panneauDuBoss.RappelVisible, Is.False, "le rappel se voit avec le panneau, " + quand);
                Assert.That(panneauDuBoss.Icones.Select(i => i.image.enabled), Has.All.True, "une icône du panneau est cachée, " + quand);
            }

            void VoirLeRappelSeul(string quand)
            {
                Assert.That(panneauDuBoss.Toile.enabled, Is.True, "la toile est éteinte, " + quand);
                Assert.That(panneauDuBoss.RappelVisible, Is.True, "le rappel ne se voit pas, " + quand);
                Assert.That(panneauDuBoss.Visible, Is.False, "le panneau entier se voit, " + quand);
                Assert.That(panneauDuBoss.Icones.Select(i => i.image.enabled), Has.All.False, "une icône du panneau entier se voit, " + quand);
                Assert.That(panneauDuBoss.IconesDuRappel.Select(i => i.image.enabled), Has.All.True, "une icône de la rangée repliée est cachée, " + quand);
            }

            // Vide la part en cours ; joue jusqu'à la phase suivante, ou jusqu'à la chute si c'était le final.
            void PasserALaPhaseSuivanteOuTomber()
            {
                int phase = Combat.Phase;
                ViderLaPart();
                JouerJusqua(() => boss.Vaincu || Combat.Phase > phase, 10, "la phase " + (phase + 1) + " n'arrive pas, et le boss ne tombe pas");
            }

            [Test]
            public void LePanneauEstEntierAvantLEntreeEtNeLaisseQueLeRappelPendantLeCombat()
            {
                Preparer();
                Assert.That(run.Partie, Is.False, "la run est partie : le test ne prouve rien");
                Assert.That(boss.Engage, Is.False, "le boss est engagé avant l'entrée : le test ne prouve rien");
                VoirLePanneauEntier("avant l'entrée du boss");

                Entrer();
                ImageEtPanneau();
                Assert.That(boss.Engage, Is.True, "le boss n'est pas engagé : le test ne prouve rien");
                Assert.That(run.Partie, Is.False, "la run est partie : le panneau serait réduit sans le boss, le test ne prouve rien");
                VoirLeRappelSeul("pendant le combat du boss");
                AttendreLaPremierePhase();
                panneauDuBoss.Actualiser();
                VoirLeRappelSeul("en pleine phase");
            }

            [Test]
            public void LeBossTombeLePanneauEtLeRappelSeCachent()
            {
                Preparer();
                Entrer();
                AttendreLaPremierePhase();
                panneauDuBoss.Actualiser();
                VoirLeRappelSeul("avant la chute du boss");
                while (!boss.Vaincu)
                {
                    PasserALaPhaseSuivanteOuTomber();
                    panneauDuBoss.Actualiser();
                }
                Assert.That(panneauDuBoss.Toile.enabled, Is.False, "le boss tombé, la toile reste allumée sous l'écran de sa défaite");
                Assert.That(panneauDuBoss.Visible || panneauDuBoss.RappelVisible, Is.False, "le boss tombé, le panneau ou le rappel reste affiché");
            }

            [Test]
            public void ApresLaRemiseLePanneauRevientEntier()
            {
                Preparer();
                Entrer();
                AttendreLaPremierePhase();
                panneauDuBoss.Actualiser();
                VoirLeRappelSeul("pendant le combat du boss");
                boss.Remettre();
                salle.Remettre();
                ImageEtPanneau();
                Assert.That(boss.Engage, Is.False);
                Assert.That(run.Partie, Is.False, "la run est partie : le test ne prouve rien");
                VoirLePanneauEntier("après la remise du boss");
            }
        }

        // ------------------------------- la géométrie, avec la caméra de la scène

        static string PremiereScene()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Assert.That(scenes, Is.Not.Empty, "aucune scène au build");
            return scenes[0];
        }

        // Joue `verifier` sur la première scène du build. Une scène que l'éditeur tient déjà ouverte n'est ni rouverte ni
        // refermée : le test ne touche pas au travail en cours de celui qui le lance.
        static void DansLaScene(Action<Scene> verifier)
        {
            string chemin = PremiereScene();
            bool dejaOuverte = SceneManager.GetSceneByPath(chemin).isLoaded;
            var scene = dejaOuverte ? SceneManager.GetSceneByPath(chemin) : EditorSceneManager.OpenScene(chemin, OpenSceneMode.Additive);
            try
            {
                verifier(scene);
            }
            finally
            {
                if (!dejaOuverte) EditorSceneManager.CloseScene(scene, true);
            }
        }

        static T Premier<T>(Scene scene) where T : Component
        {
            var trouves = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<T>(true)).ToArray();
            Assert.That(trouves, Is.Not.Empty, "la scène n'a pas de " + typeof(T).Name);
            return trouves[0];
        }

        static ReglagesDeLEnnemi EnnemiLivre()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE);
            Assert.That(livre, Is.Not.Null, "le réglage de l'ennemi n'est pas à " + EnnemiTests.CHEMIN_DU_REGLAGE);
            return livre;
        }

        // Le héros de la scène, ses pieds, et les points d'écran à surveiller autour de lui : le pivot, les pieds, la tête, puis
        // le cercle de `rayon` mètres sur le sol autour de ses pieds.
        static (Vector2 pivot, List<Vector2> autour) PointsAutourDuHeros(Camera camera, ControleDuHeros herosDeLaScene, float rayon, int largeur, int hauteur)
        {
            var corps = herosDeLaScene.Corps;
            var pivot = herosDeLaScene.transform.position;
            var pieds = pivot + Vector3.up * (corps.center.y - corps.height / 2);
            var tete = pivot + Vector3.up * (corps.center.y + corps.height / 2);
            var autour = new List<Vector2>
            {
                PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, pieds),
                PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, tete),
            };
            for (int i = 0; i < POINTS_DU_CERCLE; i++)
            {
                float angle = i * 2 * Mathf.PI / POINTS_DU_CERCLE;
                autour.Add(PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, pieds + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * rayon));
            }
            return (PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, pivot), autour);
        }

        [TestCase(1280, 720, TestName = "LeHerosEtLeDisqueDuDangerSontHorsDuPanneau_1280x720")]
        [TestCase(1600, 900, TestName = "LeHerosEtLeDisqueDuDangerSontHorsDuPanneau_1600x900")]
        [TestCase(1920, 1080, TestName = "LeHerosEtLeDisqueDuDangerSontHorsDuPanneau_1920x1080")]
        [TestCase(1280, 800, TestName = "LeHerosEtLeDisqueDuDangerSontHorsDuPanneau_1280x800_SteamDeck")]
        public void LeHerosEtLeDisqueDuDangerSontHorsDuPanneau(int largeur, int hauteur)
        {
            panneau.Fabriquer();
            var ennemi = EnnemiLivre();
            DansLaScene(scene =>
            {
                var camera = Premier<Camera>(scene);
                var herosDeLaScene = Premier<ControleDuHeros>(scene);
                float borne = PanneauDesCommandes.BorneDuSol(ennemi, herosDeLaScene.Corps.radius);
                var (pivot, autour) = PointsAutourDuHeros(camera, herosDeLaScene, borne, largeur, hauteur);

                // La projection est celle de la caméra de la scène : le héros se voit dans la partie centrale de l'écran. Un
                // héros ailleurs voudrait dire que la projection est fausse, et la preuve ne prouverait rien.
                Assert.That(pivot.x, Is.InRange(largeur / 3f, largeur * 2 / 3f), "le héros n'est pas au tiers central de la largeur : " + pivot);
                Assert.That(pivot.y, Is.InRange(hauteur / 3f, hauteur * 2 / 3f), "le héros n'est pas au tiers central de la hauteur : " + pivot);

                var rect = panneau.RectangleALEcran;
                Assert.That(rect.width, Is.GreaterThan(0), "le panneau n'a pas de largeur : la preuve ne prouve rien");
                var fautes = PanneauDesCommandes.Fautes(rect, pivot, autour);
                Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + ", le panneau " + rect + " couvre :\n" + string.Join("\n", fautes));
            });
        }

        [TestCase(1280, 720, TestName = "LeRappelEstHorsDuDisqueDeSol_1280x720")]
        [TestCase(1600, 900, TestName = "LeRappelEstHorsDuDisqueDeSol_1600x900")]
        [TestCase(1920, 1080, TestName = "LeRappelEstHorsDuDisqueDeSol_1920x1080")]
        [TestCase(1280, 800, TestName = "LeRappelEstHorsDuDisqueDeSol_1280x800_SteamDeck")]
        public void LeRappelEstHorsDuDisqueDeSol(int largeur, int hauteur)
        {
            panneau.Fabriquer();
            var ennemi = EnnemiLivre();
            DansLaScene(scene =>
            {
                var camera = Premier<Camera>(scene);
                var herosDeLaScene = Premier<ControleDuHeros>(scene);
                float borne = PanneauDesCommandes.BorneDuSol(ennemi, herosDeLaScene.Corps.radius);
                var (pivot, autour) = PointsAutourDuHeros(camera, herosDeLaScene, borne, largeur, hauteur);

                var rect = panneau.RectangleDuRappelALEcran;
                Assert.That(rect.width, Is.GreaterThan(0), "le rappel n'a pas de largeur : la preuve ne prouve rien");
                var fautes = PanneauDesCommandes.Fautes(rect, pivot, autour);
                Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + ", le rappel " + rect + " couvre :\n" + string.Join("\n", fautes));
            });
        }

        [Test]
        public void UnRappelElargiJusquAuCentreEstVuFautif()
        {
            panneau.Fabriquer();
            var ennemi = EnnemiLivre();
            DansLaScene(scene =>
            {
                var camera = Premier<Camera>(scene);
                var herosDeLaScene = Premier<ControleDuHeros>(scene);
                var (pivot, autour) = PointsAutourDuHeros(camera, herosDeLaScene, PanneauDesCommandes.BorneDuSol(ennemi, herosDeLaScene.Corps.radius), 1280, 720);
                var rappel = panneau.RectangleDuRappelALEcran;
                var elargi = new Rect(rappel.x, rappel.y, 640 - rappel.x, 360 - rappel.y);
                var fautes = PanneauDesCommandes.Fautes(elargi, pivot, autour);
                Assert.That(fautes, Is.Not.Empty, "un rappel qui va jusqu'au centre de l'écran n'est pas vu fautif");
                Assert.That(fautes.Count, Is.GreaterThan(1), "un rappel qui va jusqu'au centre de l'écran ne couvre qu'un point");
            });
        }

        [Test]
        public void UnPanneauAgrandiJusquAuCentreEstVuFautif()
        {
            panneau.Fabriquer();
            var ennemi = EnnemiLivre();
            DansLaScene(scene =>
            {
                var camera = Premier<Camera>(scene);
                var herosDeLaScene = Premier<ControleDuHeros>(scene);
                var (pivot, autour) = PointsAutourDuHeros(camera, herosDeLaScene, PanneauDesCommandes.BorneDuSol(ennemi, herosDeLaScene.Corps.radius), 1280, 720);
                var agrandi = new Rect(0, 0, 640, 360);
                var fautes = PanneauDesCommandes.Fautes(agrandi, pivot, autour);
                Assert.That(fautes, Is.Not.Empty, "un panneau qui va jusqu'au centre de l'écran n'est pas vu fautif");
                Assert.That(fautes.Count, Is.GreaterThan(1), "un panneau qui va jusqu'au centre de l'écran ne couvre qu'un point");
            });
        }

        // Ce que le panneau couvre : une zone de l'interface du haut et de la gauche qu'il chevauche. Un panneau vide, ou une
        // zone vide, est une faute : le contrôle ne prouverait rien. Se toucher n'est pas se chevaucher.
        static List<string> FautesContreLInterface(Rect panneau, IEnumerable<(string nom, Rect zone)> zones)
        {
            var fautes = new List<string>();
            if (!(panneau.width > 0 && panneau.height > 0)) fautes.Add("le panneau est vide : " + panneau);
            foreach (var (nom, zone) in zones)
            {
                if (!(zone.width > 0 && zone.height > 0)) fautes.Add(nom + " est vide : " + zone + ", le contrôle ne prouve rien");
                else if (panneau.Overlaps(zone)) fautes.Add("le panneau " + panneau + " passe sur " + nom + " " + zone);
            }
            return fautes;
        }

        // Les zones que le panneau ne couvre jamais, de la fonction de chaque écran et des réglages livrés, sur un écran de
        // `hauteur` pixels : les trois cases de l'équipement de la scène, la rangée du combo, la Vie et l'Ultime.
        static List<(string nom, Rect zone)> ZonesSousLePanneau(Scene scene, ReglagesDuHeros heros, ReglagesDesCouches couches, int hauteur)
        {
            var casesDeLaScene = Premier<EmplacementsDuHeros>(scene);
            Assert.That(casesDeLaScene.reglages, Is.Not.Null, "les cases de la scène n'ont pas de réglages du butin");
            var texte = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(texte, Is.Not.Null, "le fichier d'objets du jeu n'est pas à " + ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            int emplacements = Butin.Lire(texte.text).Emplacements.Count;
            Assert.That(emplacements, Is.GreaterThan(0), "le butin n'a aucun emplacement : les cases ne prouvent rien");
            return new List<(string nom, Rect zone)>
            {
                ("les cases", EmplacementsDuHeros.Rectangle(casesDeLaScene.reglages, heros, couches, emplacements, hauteur)),
                ("la rangée du combo", CompteurDuCombo.RectangleDeLaRangee(heros, couches, hauteur)),
                ("la Vie", JaugeDeVie.Rectangle(heros, hauteur)),
                ("l'Ultime", JaugeDeLUltime.Rectangle(heros, hauteur)),
            };
        }

        [TestCase(1280, 720, TestName = "LePanneauNeCoupeNiLesCasesNiLeComboNiLesJauges_1280x720")]
        [TestCase(1600, 900, TestName = "LePanneauNeCoupeNiLesCasesNiLeComboNiLesJauges_1600x900")]
        [TestCase(1920, 1080, TestName = "LePanneauNeCoupeNiLesCasesNiLeComboNiLesJauges_1920x1080")]
        [TestCase(1280, 800, TestName = "LePanneauNeCoupeNiLesCasesNiLeComboNiLesJauges_1280x800_SteamDeck")]
        public void LePanneauNeCoupeNiLesCasesNiLeComboNiLesJauges(int largeur, int hauteur)
        {
            panneau.Fabriquer();
            DansLaScene(scene =>
            {
                var zones = ZonesSousLePanneau(scene, reglages, couches, hauteur);
                var fautes = FautesContreLInterface(panneau.RectangleALEcran, zones);
                Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautes));
            });
        }

        [Test]
        public void UnPanneauRallongeJusquAuxCasesEstVuFautif()
        {
            panneau.Fabriquer();
            DansLaScene(scene =>
            {
                var zones = ZonesSousLePanneau(scene, reglages, couches, 720);
                var cases = zones.First(z => z.nom == "les cases").zone;
                var rect = panneau.RectangleALEcran;
                var rallonge = Rect.MinMaxRect(rect.xMin, rect.yMin, rect.xMax, cases.yMax);
                var fautes = FautesContreLInterface(rallonge, zones);
                Assert.That(fautes.Any(f => f.Contains("les cases")), Is.True, "un panneau rallongé jusqu'aux cases n'est pas vu fautif : " + string.Join("\n", fautes));
                Assert.That(FautesContreLInterface(Rect.zero, zones), Is.Not.Empty, "un panneau vide passe : le contrôle ne prouve rien");
            });
        }

        [Test]
        public void UnRayonDeZoneDoubleDansLaDonneeDeplaceLaBorneEtFaitCouvrirLeDisque()
        {
            panneau.Fabriquer();
            var livre = EnnemiLivre();
            var large = Object.Instantiate(livre);
            try
            {
                large.rayonDeLaZone *= 2;
                DansLaScene(scene =>
                {
                    var camera = Premier<Camera>(scene);
                    var herosDeLaScene = Premier<ControleDuHeros>(scene);
                    float rayonDuHeros = herosDeLaScene.Corps.radius;
                    float avant = PanneauDesCommandes.BorneDuSol(livre, rayonDuHeros);
                    float apres = PanneauDesCommandes.BorneDuSol(large, rayonDuHeros);
                    Assert.That(apres, Is.EqualTo(large.rayonDeLaZone * 2 + rayonDuHeros).Within(TOLERANCE), "la borne ne suit pas le rayon de la zone");
                    Assert.That(apres, Is.GreaterThan(avant + livre.rayonDeLaZone), "doubler le rayon de la zone ne déplace pas la borne");

                    var (pivot, autour) = PointsAutourDuHeros(camera, herosDeLaScene, apres, 1280, 720);
                    var fautes = PanneauDesCommandes.Fautes(panneau.RectangleALEcran, pivot, autour);
                    Assert.That(fautes, Is.Not.Empty, "avec un rayon de zone doublé, le disque du danger passe sous le panneau et le test ne le voit pas : la borne est écrite en dur");
                });
            }
            finally
            {
                Object.DestroyImmediate(large);
            }
        }

        // ------------------------------- la borne, la projection, le contrôle

        [Test]
        public void LaBorneEstDeuxRayonsDeZonePlusLeRayonDuHeros()
        {
            var ennemi = EnnemiLivre();
            const float rayonDuHeros = 0.5f;
            Assert.That(PanneauDesCommandes.BorneDuSol(ennemi, rayonDuHeros), Is.EqualTo(ennemi.rayonDeLaZone * 2 + rayonDuHeros).Within(TOLERANCE));
            Assert.That(PanneauDesCommandes.BorneDuSol(ennemi, rayonDuHeros + 1), Is.EqualTo(PanneauDesCommandes.BorneDuSol(ennemi, rayonDuHeros) + 1).Within(TOLERANCE),
                "la borne ne suit pas le rayon du héros");
        }

        [Test]
        public void LaBorneDuReglageLivreFaitTroisMetresSeptAvecUnHerosDeCinqDixiemes()
        {
            Assert.That(PanneauDesCommandes.BorneDuSol(EnnemiLivre(), 0.5f), Is.EqualTo(3.7f).Within(TOLERANCE),
                "la fiche annonce 3,7 m avec les réglages d'aujourd'hui : si elle change, la fiche aussi");
        }

        [Test]
        public void UnRayonDeZoneNonRegleEchoue()
        {
            var nul = Object.Instantiate(EnnemiLivre());
            try
            {
                nul.rayonDeLaZone = 0;
                Assert.Throws<InvalidOperationException>(() => PanneauDesCommandes.BorneDuSol(nul, 0.5f), "un rayon de zone à 0 est « non réglé » : il ne donne pas une borne");
            }
            finally
            {
                Object.DestroyImmediate(nul);
            }
        }

        [Test]
        public void LaProjectionEstCelleDeLaCameraALaResolutionDemandee()
        {
            var vue = Poser(new GameObject("Caméra d'essai")).AddComponent<Camera>();
            vue.fieldOfView = 30;
            vue.transform.position = AILLEURS + new Vector3(-9, 17, -10);
            vue.transform.LookAt(AILLEURS + Vector3.up);
            foreach (var (largeur, hauteur) in new[] { (1280, 720), (1920, 1080), (1280, 800) })
            {
                vue.aspect = (float)largeur / hauteur;
                foreach (var decalage in new[] { Vector3.zero, new Vector3(3, 0, 0), new Vector3(0, 0, -4), new Vector3(-2, 0, 3) })
                {
                    var monde = AILLEURS + decalage;
                    var attendu = vue.WorldToViewportPoint(monde);
                    var lu = PanneauDesCommandes.PointALEcran(vue, largeur, hauteur, monde);
                    Assert.That(lu.x, Is.EqualTo(attendu.x * largeur).Within(0.5f), "x à " + largeur + " × " + hauteur + " pour " + decalage);
                    Assert.That(lu.y, Is.EqualTo(attendu.y * hauteur).Within(0.5f), "y à " + largeur + " × " + hauteur + " pour " + decalage);
                }
            }
        }

        [Test]
        public void LeControleListeLesPointsSousLePanneau()
        {
            var rect = new Rect(0, 0, 100, 100);
            var fautes = PanneauDesCommandes.Fautes(rect, new Vector2(50, 50), new[] { new Vector2(10, 10), new Vector2(150, 150), new Vector2(99.9f, 0) });
            Assert.That(fautes, Has.Count.EqualTo(3), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("héros"));
            Assert.That(fautes[1], Does.Contain("10").And.Contain("point 0"));
        }

        [Test]
        public void LeControleNeDitRienQuandToutEstHorsDuPanneau()
        {
            Assert.That(PanneauDesCommandes.Fautes(new Rect(0, 0, 100, 100), new Vector2(500, 500), new[] { new Vector2(150, 150), new Vector2(101, 0) }), Is.Empty);
        }

        [Test]
        public void UnCercleVideEchoueCarIlNeProuveRien()
        {
            var fautes = PanneauDesCommandes.Fautes(new Rect(0, 0, 100, 100), new Vector2(500, 500), new Vector2[0]);
            Assert.That(fautes, Has.Count.EqualTo(1));
            Assert.That(fautes[0], Does.Contain("aucun point"));
        }
    }
}
