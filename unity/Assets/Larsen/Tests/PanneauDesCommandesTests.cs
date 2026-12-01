using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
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
    // Le panneau des commandes : une toile posée par-dessus l'écran, sous celle de la pause, fabriquée une seule fois,
    // avec un fond opaque, un texte par ligne de `LegendesDesCommandes` et un texte par phrase. Chaque texte a une hauteur
    // fixe tirée des réglages, et son texte tient dedans : le test mesure le texte et peut échouer. Le rectangle du panneau
    // se calcule des réglages et du nombre de lignes, jamais de l'écran.
    // Sa géométrie se prouve avec la caméra de la scène : à plusieurs résolutions, ni le héros ni aucun point du sol à
    // moins de 2 × `rayonDeLaZone` + rayon du héros de lui (là où une zone encore capable de le toucher peut se dessiner) ne
    // passe sous le panneau. Un panneau agrandi, ou un rayon doublé dans la donnée, est vu fautif.
    public class PanneauDesCommandesTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, 300);
        const float TOLERANCE = 1e-3f;
        const int POINTS_DU_CERCLE = 32;

        // Le nom que donne un clavier AZERTY à la touche `w` : le Z.
        static string Azerty(string touche) => touche == "w" ? "Z" : touche == "a" ? "Q" : touche.ToUpperInvariant();

        ReglagesDuHeros reglages;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        PanneauDesCommandes panneau;
        readonly List<GameObject> poses = new List<GameObject>();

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
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            Object.DestroyImmediate(reglages);
            Object.DestroyImmediate(temps);
            Object.DestroyImmediate(couches);
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        // Les phrases que le panneau doit porter, avec les rangées que les réglages leur réservent : l'anneau, la zone, le
        // hors-temps, la vie, le combo, dont les chiffres viennent des réglages des couches, puis l'ultime. Sans combo
        // relié au panneau, le plafond que dit la phrase du combo est celui des couches disponibles.
        (string texte, int rangees)[] Phrases => new[]
        {
            (LegendesDesCommandes.PHRASE_DE_L_ANNEAU, reglages.rangeesDeLaPhraseDeLAnneau),
            (LegendesDesCommandes.PHRASE_DE_LA_ZONE, reglages.rangeesDeLaPhraseDeLaZone),
            (LegendesDesCommandes.PHRASE_HORS_DU_TEMPS, reglages.rangeesDeLaPhraseHorsDuTemps),
            (LegendesDesCommandes.PHRASE_DE_LA_VIE, reglages.rangeesDeLaPhraseDeLaVie),
            (LegendesDesCommandes.PhraseDuCombo(couches, couches.couchesDisponibles), reglages.rangeesDeLaPhraseDuCombo),
            (LegendesDesCommandes.PhraseDeLUltime(reglages), reglages.rangeesDeLaPhraseDeLUltime),
        };

        // ------------------------------- la toile

        [Test]
        public void AvantFabriquerLePanneauNAAucuneToile()
        {
            Assert.That(panneau.Toile, Is.Null, "le panneau a une toile avant d'être fabriqué");
            Assert.That(panneau.GetComponentInChildren<Canvas>(true), Is.Null, "l'objet porte un Canvas avant Fabriquer()");
            Assert.That(panneau.Lignes, Is.Empty);
            Assert.That(panneau.Textes, Is.Empty);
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
            int textes = panneau.Textes.Count;
            panneau.Fabriquer();
            Assert.That(panneau.Toile, Is.SameAs(toile), "la deuxième fabrication a remplacé la toile");
            Assert.That(panneau.GetComponentsInChildren<Canvas>(true).Length, Is.EqualTo(1), "il y a plus d'une toile sous le panneau");
            Assert.That(panneau.Textes.Count, Is.EqualTo(textes), "la deuxième fabrication a ajouté des textes");
        }

        // ------------------------------- les lignes

        [Test]
        public void IlYAUnTextePourChaqueLigneDesLegendesPuisUnParPhrase()
        {
            panneau.Fabriquer();
            using (var entreesDuTemps = new EntreesDuTemps())
            {
                var attendues = LegendesDesCommandes.Lignes(controle.Entrees, entreesDuTemps, temps, Azerty);
                Assert.That(attendues, Is.Not.Empty);
                Assert.That(panneau.Lignes.Select(l => l.Texte), Is.EqualTo(attendues.Select(l => l.Texte)), "le panneau ne dit pas les lignes des légendes");
                Assert.That(panneau.Textes.Count, Is.EqualTo(attendues.Count + Phrases.Length), "il n'y a pas un texte par ligne, plus un par phrase");
                for (int i = 0; i < attendues.Count; i++)
                    Assert.That(panneau.Textes[i].text, Is.EqualTo(attendues[i].Rangees), "le texte " + i + " n'est pas celui de la ligne « " + attendues[i].verbe + " »");
                for (int i = 0; i < Phrases.Length; i++)
                    Assert.That(panneau.Textes[attendues.Count + i].text, Is.EqualTo(Phrases[i].texte));
                Assert.That(panneau.Phrases.Select(f => (f.texte, f.rangees)), Is.EqualTo(Phrases), "les phrases du panneau ne sont pas celles attendues, avec leurs rangées");
            }
        }

        [Test]
        public void LaPhraseDuComboDitLesChiffresDesReglagesDesCouches()
        {
            panneau.Fabriquer();
            string combo = panneau.Textes.Select(t => t.text).FirstOrDefault(t => t.StartsWith("Combo"));
            Assert.That(combo, Is.Not.Null, "le panneau n'a pas de phrase du combo");
            Assert.That(combo, Does.Contain("+1 par geste sur le temps"), "la phrase ne dit pas ce qui fait monter le combo");
            Assert.That(combo, Does.Contain("−" + couches.chuteSurUnCoup + " par coup reçu."), "la phrase ne dit pas ce qu'un coup reçu retire");
            Assert.That(combo, Does.Contain("Sans geste juste, les carrés à côté du combo s'éteignent, un par temps"), "la phrase ne nomme pas les carrés du combo");
            Assert.That(combo, Does.Contain("les " + couches.tempsAvantLErosion + " éteints, −" + couches.erosionParTemps + " par temps."),
                "la phrase ne dit pas le nombre de carrés et l'érosion");
            Assert.That(combo, Does.Contain("le morceau gagne une couche"), "la phrase ne dit pas que le combo fait monter le morceau");
            foreach (int seuil in couches.seuils.Skip(1))
                Assert.That(combo, Does.Contain(seuil.ToString()), "la phrase ne dit pas le seuil " + seuil);
        }

        [Test]
        public void UnChiffreDuComboChangeDansLaDonneeChangeLaPhrase()
        {
            string avant = LegendesDesCommandes.PhraseDuCombo(couches, couches.couchesDisponibles);
            couches.chuteSurUnCoup += 3;
            couches.tempsAvantLErosion += 2;
            couches.erosionParTemps += 2;
            couches.seuils[1] += 1;
            string apres = LegendesDesCommandes.PhraseDuCombo(couches, couches.couchesDisponibles);
            Assert.That(apres, Is.Not.EqualTo(avant));
            Assert.That(apres, Does.Contain("−" + couches.chuteSurUnCoup + " par coup reçu."));
            Assert.That(apres, Does.Contain("les " + couches.tempsAvantLErosion + " éteints, −" + couches.erosionParTemps + " par temps."));
            Assert.That(apres, Does.Contain("À " + couches.seuils[1] + ","), "le premier seuil dit n'est pas celui de la donnée");
        }

        [Test]
        public void LaPhraseDuComboNeDitQueLesCouchesDuPlafond()
        {
            Assert.That(couches.couchesDisponibles, Is.EqualTo(4), "les réglages livrés n'ont pas quatre couches disponibles");
            string phrase = LegendesDesCommandes.PhraseDuCombo(couches, 2);
            Assert.That(phrase, Does.Contain(PhraseDesSeuils(couches.seuils[1])));
            Assert.That(phrase, Does.Not.Contain(" et "), "la phrase annonce une couche que le plafond n'ouvre pas");
            Assert.That(LegendesDesCommandes.PhraseDuCombo(couches, 3), Does.Contain(PhraseDesSeuils(couches.seuils[1], couches.seuils[2])), "un plafond de trois couches ne cite pas deux seuils");

            // Un plafond plus haut que les couches disponibles est borné par elles.
            couches.couchesDisponibles = 2;
            couches.comboMaximal = couches.seuils[1] + couches.chuteSurUnCoup;
            phrase = LegendesDesCommandes.PhraseDuCombo(couches, 3);
            Assert.That(phrase, Does.Contain(PhraseDesSeuils(couches.seuils[1])));
            Assert.That(phrase, Does.Not.Contain(" et "), "la phrase annonce une couche que les couches disponibles n'ont pas");

            // Sans couche à gagner, la phrase ne parle pas du morceau.
            Assert.That(LegendesDesCommandes.PhraseDuCombo(couches, 1), Does.Not.Contain("couche"), "avec un plafond d'une couche, la phrase parle encore du morceau");
            couches.couchesDisponibles = 1;
            Assert.That(LegendesDesCommandes.PhraseDuCombo(couches, 3), Does.Not.Contain("couche"), "avec une couche disponible, la phrase parle encore du morceau");
        }

        // La sous-phrase qui cite `seuils` : « À 4 de combo, … » pour un seuil, « À 4 et 10 de combo, … » pour deux.
        static string PhraseDesSeuils(params int[] seuils) => "À " + string.Join(" et ", seuils) + " de combo, le morceau gagne une couche.";

        // Le panneau relié au combo du héros cite les seuils des couches que le plafond porté ouvre, et refait sa phrase
        // quand l'équipement change, sans bouger d'un pixel : sans objet deux couches, un rare en ouvre une troisième, et
        // l'équipement vidé les referme.
        [Test]
        public void LaPhraseDuComboDuPanneauSuitLePlafondDeLEquipement()
        {
            var equipement = Poser(new GameObject("Équipement d'essai")).AddComponent<EquipementDuHeros>();
            equipement.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(equipement.Preparer(), Is.True, "le fichier d'objets du jeu est refusé : " + equipement.Refus);
            var combo = Poser(new GameObject("Combo d'essai")).AddComponent<ComboDuHeros>();
            combo.heros = controle;
            combo.horloge = horloge;
            combo.reglages = couches;
            combo.equipement = equipement;
            combo.Brancher();
            panneau.combo = combo;
            panneau.Fabriquer();
            Assert.That(combo.Plafond, Is.EqualTo(2), "sans objet, le plafond n'est pas de deux couches : le test ne prouve rien");

            string Phrase() => panneau.Textes.Select(t => t.text).Single(t => t.StartsWith("Combo :"));
            var rectangle = panneau.RectangleALEcran;
            var tailles = panneau.Textes.Select(t => t.rectTransform.sizeDelta).ToList();
            var positions = panneau.Textes.Select(t => t.rectTransform.anchoredPosition).ToList();
            string un = PhraseDesSeuils(couches.seuils[1]);
            string deux = PhraseDesSeuils(couches.seuils[1], couches.seuils[2]);

            Assert.That(Phrase(), Does.Contain(un), "sans objet, la phrase ne cite pas le seul seuil du plafond");
            Assert.That(Phrase(), Does.Not.Contain(deux).And.Not.Contain(" et "), "sans objet, la phrase cite une couche que le plafond n'ouvre pas");

            var rare = equipement.Butin.Objets.First(o => o.Rarete == Larsen.Coeur.Rarete.Rare);
            equipement.Echanger(rare.Emplacement, rare);
            Assert.That(combo.Plafond, Is.EqualTo(3), "un rare porté n'ouvre pas une troisième couche : le test ne prouve rien");
            panneau.Actualiser();
            Assert.That(Phrase(), Does.Contain(deux), "un rare porté, la phrase ne cite pas deux seuils");
            Assert.That(Phrase(), Does.Not.Contain(un), "un rare porté, la phrase garde l'ancien seuil seul");
            Assert.That(panneau.Phrases.Select(f => f.texte), Has.Member(Phrase()), "la liste des phrases du panneau ne suit pas son texte");
            Assert.That(panneau.RectangleALEcran, Is.EqualTo(rectangle), "la phrase refaite a bougé le panneau");
            Assert.That(panneau.Textes.Select(t => t.rectTransform.sizeDelta), Is.EqualTo(tailles), "la phrase refaite a changé la hauteur d'un texte");
            Assert.That(panneau.Textes.Select(t => t.rectTransform.anchoredPosition), Is.EqualTo(positions), "la phrase refaite a déplacé un texte");

            equipement.Vider();
            panneau.Actualiser();
            Assert.That(combo.Plafond, Is.EqualTo(2), "l'équipement vidé, le plafond ne revient pas à deux couches");
            Assert.That(Phrase(), Does.Contain(un), "l'équipement vidé, la phrase ne cite plus que le premier seuil");
            Assert.That(Phrase(), Does.Not.Contain(deux).And.Not.Contain(" et "));
        }

        [Test]
        public void SansLesReglagesDesCouchesLaPhraseDuComboEchoueEtLePanneauNeLaPortePas()
        {
            Assert.That(() => LegendesDesCommandes.PhraseDuCombo(null, 2), Throws.InvalidOperationException.With.Message.Contains("couches"));
            horloge.couches = null;
            panneau.Fabriquer();
            Assert.That(panneau.Phrases.Count, Is.EqualTo(Phrases.Length - 1), "sans couches, le panneau porte encore une phrase du combo");
            Assert.That(panneau.Textes.Select(t => t.text), Has.None.StartsWith("Combo"));
        }

        [Test]
        public void LaPhraseDeLaVieDitCeQuUnCarreCompteEtCeQuiArriveAuDernier()
        {
            Assert.That(LegendesDesCommandes.PHRASE_DE_LA_VIE, Does.StartWith("Vie").And.Contain("coup reçu").And.Contain("carré").And.Contain("tombe").And.Contain("relance"));
            panneau.Fabriquer();
            Assert.That(panneau.Textes.Select(t => t.text), Has.Member(LegendesDesCommandes.PHRASE_DE_LA_VIE));
        }

        [Test]
        public void LePanneauPorteLaPhraseDeLUltimeEtSesDeuxLignes()
        {
            panneau.Fabriquer();
            Assert.That(panneau.Textes.Select(t => t.text), Has.Member(LegendesDesCommandes.PhraseDeLUltime(reglages)));
            Assert.That(panneau.Lignes.Select(l => l.verbe), Is.EqualTo(new[] { "marcher", "frapper", "dasher", "parer", "spéciale", "ultime", "équiper", "pause" }));
        }

        [Test]
        public void LePanneauSeCacheTantQuUnEcranAPrisLaMain()
        {
            panneau.Fabriquer();
            Assert.That(panneau.Visible, Is.True, "le panneau fabriqué ne se voit pas");
            Assert.That(panneau.RappelVisible, Is.False, "hors du combat, le rappel se voit avec le panneau");
            controle.CouperLesEntrees(true);
            panneau.Actualiser();
            Assert.That(panneau.Visible, Is.False, "la pause ouverte, le panneau reste affiché sous elle");
            Assert.That(panneau.RappelVisible, Is.False, "la pause ouverte, le rappel reste affiché sous elle");
            Assert.That(panneau.Toile.enabled, Is.False, "la pause ouverte, la toile reste allumée");
            controle.CouperLesEntrees(false);
            panneau.Actualiser();
            Assert.That(panneau.Visible, Is.True, "la pause refermée, le panneau ne revient pas");
            Assert.That(panneau.RappelVisible, Is.False);
        }

        // ------------------------------- ce qui se voit, et le rappel de la pause

        [TestCase(true, true, false, false, false, TestName = "CeQuiSeVoit_EcranOuvertEnCombat")]
        [TestCase(true, false, false, false, false, TestName = "CeQuiSeVoit_EcranOuvertHorsCombat")]
        [TestCase(false, true, true, false, true, TestName = "CeQuiSeVoit_EnCombat")]
        [TestCase(false, false, true, true, false, TestName = "CeQuiSeVoit_HorsCombat")]
        public void CeQuiSeVoitDependDeLEcranEtDuCombat(bool ecranOuvert, bool enCombat, bool toile, bool panneauMontre, bool rappelMontre)
        {
            var vu = PanneauDesCommandes.CeQuiSeVoit(ecranOuvert, enCombat);
            Assert.That(vu, Is.EqualTo((toile, panneauMontre, rappelMontre)));
        }

        // Le texte attendu du rappel, lu dans la ligne `Ouvrir` du panneau.
        string RappelAttendu()
        {
            var ouvrir = panneau.Lignes.Single(l => l.action == "Ouvrir");
            return PanneauDesCommandes.RAPPEL + ouvrir.manette + " | " + ouvrir.clavier;
        }

        [Test]
        public void AvantFabriquerLeRappelNExistePas()
        {
            Assert.That(panneau.Rappel, Is.Null);
            Assert.That(panneau.FondDuRappel, Is.Null);
            Assert.That(panneau.RappelVisible, Is.False);
            Assert.That(panneau.RectangleDuRappelALEcran, Is.EqualTo(Rect.zero));
        }

        [Test]
        public void LeRappelDitLaPauseAvecLaManetteEtLeClavierDeLaLigneOuvrir()
        {
            panneau.Fabriquer();
            Assert.That(panneau.Rappel, Is.Not.Null, "le panneau n'a pas de rappel");
            Assert.That(panneau.Rappel.text, Is.EqualTo(RappelAttendu()));
            Assert.That(panneau.Rappel.text, Is.EqualTo("Pause, commandes et règles : Start | Échap"), "avec les liaisons livrées, le rappel ne dit pas Start | Échap");
            Assert.That(panneau.Textes, Has.None.SameAs(panneau.Rappel), "le rappel est dans les textes du panneau");
            Assert.That(panneau.Rappel.transform.parent, Is.EqualTo(panneau.Toile.transform));
            Assert.That(panneau.FondDuRappel.transform.parent, Is.EqualTo(panneau.Toile.transform));
            Assert.That(panneau.Rappel.raycastTarget, Is.False, "le rappel reçoit des clics");
            Assert.That(panneau.FondDuRappel.raycastTarget, Is.False, "le fond du rappel reçoit des clics");
        }

        [Test]
        public void LeRappelALesCouleursEtLaTailleDesReglagesEtTientSurSaRangee()
        {
            panneau.Fabriquer();
            var rappel = panneau.Rappel;
            Assert.That(rappel.color, Is.EqualTo(reglages.couleurDuTexteDuPanneau));
            Assert.That(rappel.fontSize, Is.EqualTo(reglages.tailleDuTexteDuPanneau));
            Assert.That(panneau.FondDuRappel.color, Is.EqualTo(reglages.couleurDuFondDuPanneau));
            Assert.That(panneau.FondDuRappel.color.a, Is.EqualTo(1f), "le fond du rappel n'est pas opaque");
            Assert.That(rappel.rectTransform.sizeDelta.y, Is.EqualTo(reglages.hauteurDUneRangeeDuPanneau).Within(TOLERANCE), "le rappel n'a pas une rangée de hauteur");
            Assert.That(rappel.preferredHeight, Is.LessThanOrEqualTo(rappel.rectTransform.sizeDelta.y + TOLERANCE), "le rappel déborde sa rangée");
            Assert.That(rappel.preferredWidth, Is.LessThanOrEqualTo(rappel.rectTransform.sizeDelta.x + TOLERANCE), "le rappel ne tient pas sur une ligne");
        }

        [Test]
        public void LeFondDuRappelEstEnBasAGaucheALaMargeSurUneRangee()
        {
            panneau.Fabriquer();
            var attendu = PanneauDesCommandes.RectangleDuRappel(reglages);
            Assert.That(attendu.x, Is.EqualTo(reglages.margeDuPanneau));
            Assert.That(attendu.y, Is.EqualTo(reglages.margeDuPanneau));
            Assert.That(attendu.width, Is.EqualTo(reglages.largeurDuPanneau));
            Assert.That(attendu.height, Is.EqualTo(reglages.rembourrageDuPanneau * 2 + reglages.hauteurDUneRangeeDuPanneau));
            var fond = panneau.FondDuRappel.rectTransform;
            Assert.That(fond.anchoredPosition, Is.EqualTo(attendu.position));
            Assert.That(fond.sizeDelta, Is.EqualTo(attendu.size));
            Assert.That(fond.anchorMin, Is.EqualTo(Vector2.zero), "le fond du rappel n'est pas ancré au coin bas gauche");
            var texte = panneau.Rappel.rectTransform;
            Assert.That(texte.anchoredPosition.x, Is.EqualTo(attendu.x + reglages.rembourrageDuPanneau).Within(TOLERANCE), "le rappel n'est pas au rembourrage du bord gauche de son fond");
            Assert.That(texte.anchoredPosition.y, Is.EqualTo(attendu.yMax - reglages.rembourrageDuPanneau).Within(TOLERANCE), "le rappel n'est pas au rembourrage du haut de son fond");
            Assert.That(texte.sizeDelta.x, Is.EqualTo(attendu.width - reglages.rembourrageDuPanneau * 2).Within(TOLERANCE));
            float echelle = panneau.Toile.scaleFactor > 0 ? panneau.Toile.scaleFactor : 1;
            var ecran = panneau.RectangleDuRappelALEcran;
            Assert.That(ecran.x, Is.EqualTo(attendu.x * echelle).Within(TOLERANCE));
            Assert.That(ecran.height, Is.EqualTo(attendu.height * echelle).Within(TOLERANCE));
        }

        [Test]
        public void UneLiaisonDeLaPauseChangeeChangeLeRappelEtLaLignePause()
        {
            var ouvrir = panneau.EntreesDeLaPause.Ouvrir;
            int echap = ouvrir.bindings.ToList().FindIndex(l => l.path == "<Keyboard>/escape");
            Assert.That(echap, Is.GreaterThanOrEqualTo(0), "la liaison Échap de la pause n'est pas trouvée");
            ouvrir.ApplyBindingOverride(echap, "<Keyboard>/tab");
            panneau.Fabriquer();
            Assert.That(panneau.Rappel.text, Is.EqualTo("Pause, commandes et règles : Start | Tab"));
            Assert.That(panneau.Rappel.text, Does.Not.Contain("Échap"));
            Assert.That(panneau.Rappel.text, Is.EqualTo(RappelAttendu()));
            var pause = panneau.Textes.Single(t => t.text.StartsWith("pause"));
            Assert.That(pause.text, Does.Contain("Tab").And.Not.Contain("Échap"), "la ligne pause ne suit pas la liaison changée");
        }

        [Test]
        public void EntreesDeLaPauseSeCreeUneSeuleFoisEtSertAFabriquer()
        {
            var entrees = panneau.EntreesDeLaPause;
            Assert.That(panneau.EntreesDeLaPause, Is.SameAs(entrees));
            panneau.Fabriquer();
            Assert.That(panneau.EntreesDeLaPause, Is.SameAs(entrees), "Fabriquer() a remplacé les entrées de la pause");
        }

        [Test]
        public void LesLignesVontDesActionsDuHerosALaPause()
        {
            panneau.Fabriquer();
            Assert.That(panneau.Lignes.Select(l => l.verbe), Is.EqualTo(new[] { "marcher", "frapper", "dasher", "parer", "spéciale", "ultime", "équiper", "pause" }));
        }

        [Test]
        public void LaMarcheDitLesTouchesDeLaDispositionDuJoueur()
        {
            panneau.Fabriquer();
            Assert.That(panneau.Textes[0].text, Does.Contain("ZQSD"), "sur un AZERTY, la ligne marcher dit ZQSD");
        }

        [Test]
        public void UneLiaisonChangeeSurLeHerosChangeLeTexteDuPanneau()
        {
            controle.Entrees.Couper();
            controle.Entrees.Parade.ChangeBinding(controle.Entrees.Parade.bindings.ToList().FindIndex(l => l.path == "<Gamepad>/leftShoulder")).WithPath("<Gamepad>/rightShoulder");
            panneau.Fabriquer();
            var parade = panneau.Textes.Single(t => t.text.StartsWith("parer"));
            Assert.That(parade.text, Does.Contain("RB (bouton de tranche droit)").And.Not.Contain("LB"));
        }

        [Test]
        public void LeBonusDuTempsDuTextedeFrapperVientDesReglagesDuTempsDuMorceau()
        {
            temps.bonusDeDegats = 0.25f;
            panneau.Fabriquer();
            Assert.That(panneau.Textes.Single(t => t.text.StartsWith("frapper")).text, Does.Contain("+25 %"));
        }

        // ------------------------------- le fond, les couleurs, les tailles

        [Test]
        public void LeFondEstOpaqueEtDeLaCouleurDuReglage()
        {
            panneau.Fabriquer();
            Assert.That(panneau.Fond, Is.Not.Null, "le panneau n'a pas de fond");
            Assert.That(reglages.couleurDuFondDuPanneau.a, Is.EqualTo(1f), "la couleur du fond n'est pas opaque : le jeu se verrait à travers");
            Assert.That(panneau.Fond.color, Is.EqualTo(reglages.couleurDuFondDuPanneau));
            Assert.That(panneau.Fond.transform.parent, Is.EqualTo(panneau.Toile.transform));
        }

        [Test]
        public void LesTextesOntLaCouleurEtLaTailleDuReglage()
        {
            panneau.Fabriquer();
            Assert.That(reglages.tailleDuTexteDuPanneau, Is.GreaterThan(0), "la taille du texte n'est pas réglée");
            foreach (var texte in panneau.Textes)
            {
                Assert.That(texte.color, Is.EqualTo(reglages.couleurDuTexteDuPanneau), "la couleur d'un texte ne vient pas du réglage");
                Assert.That(texte.fontSize, Is.EqualTo(reglages.tailleDuTexteDuPanneau), "la taille d'un texte ne vient pas du réglage");
            }
        }

        [Test]
        public void LesCouleursDuReglageLivreSontFroidesLeFondEstSombre()
        {
            var fond = reglages.couleurDuFondDuPanneau;
            var texte = reglages.couleurDuTexteDuPanneau;
            Assert.That(fond.a, Is.EqualTo(1f), "le fond n'est pas opaque");
            foreach (var couleur in new[] { fond, texte })
            {
                Assert.That(couleur.b, Is.GreaterThan(couleur.r), "la couleur n'est pas froide : " + couleur);
                Assert.That(couleur.r, Is.LessThan(Mathf.Max(couleur.g, couleur.b)), "le rouge domine la couleur, qui est celle du danger : " + couleur);
            }
            Color.RGBToHSV(fond, out _, out _, out float valeurDuFond);
            Color.RGBToHSV(texte, out _, out _, out float valeurDuTexte);
            Assert.That(valeurDuFond, Is.LessThan(valeurDuTexte), "le fond n'est pas plus sombre que le texte : il ne se lirait pas");
        }

        // ------------------------------- la disposition, calculée des réglages

        // Le rectangle que le panneau doit avoir, recalculé ici de la façon la plus plate : la marge au coin, la largeur du
        // réglage, et une hauteur faite du rembourrage, des rangées de chaque ligne et de chaque phrase, et des espaces.
        Rect Attendu()
        {
            int rangees = panneau.Lignes.Sum(l => l.NombreDeRangees) + Phrases.Sum(f => f.rangees);
            int lignes = panneau.Lignes.Count + Phrases.Length;
            float hauteur = reglages.rembourrageDuPanneau * 2 + rangees * reglages.hauteurDUneRangeeDuPanneau + (lignes - 1) * reglages.espaceEntreLesLignesDuPanneau;
            return new Rect(reglages.margeDuPanneau, reglages.margeDuPanneau, reglages.largeurDuPanneau, hauteur);
        }

        [Test]
        public void LeRectangleSeCalculeDesReglagesEtDuNombreDeLignes()
        {
            foreach (var champ in new[] { reglages.margeDuPanneau, reglages.largeurDuPanneau, reglages.rembourrageDuPanneau, reglages.hauteurDUneRangeeDuPanneau, reglages.espaceEntreLesLignesDuPanneau,
                reglages.rangeesDeLaPhraseDeLAnneau, reglages.rangeesDeLaPhraseDeLaZone, reglages.rangeesDeLaPhraseHorsDuTemps, reglages.rangeesDeLaPhraseDeLaVie, reglages.rangeesDeLaPhraseDuCombo, reglages.rangeesDeLaPhraseDeLUltime })
                Assert.That(champ, Is.GreaterThan(0), "un réglage du panneau n'est pas réglé");
            panneau.Fabriquer();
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
            reglages.hauteurDUneRangeeDuPanneau += 4;
            reglages.margeDuPanneau += 5;
            reglages.largeurDuPanneau += 20;
            panneau.Fabriquer();
            var attendu = Attendu();
            var rect = panneau.RectangleALEcran;
            float echelle = panneau.Toile.scaleFactor > 0 ? panneau.Toile.scaleFactor : 1;
            Assert.That(rect.height, Is.EqualTo(attendu.height * echelle).Within(TOLERANCE));
            Assert.That(rect.x, Is.EqualTo(attendu.x * echelle).Within(TOLERANCE));
            Assert.That(rect.width, Is.EqualTo(attendu.width * echelle).Within(TOLERANCE));
        }

        [Test]
        public void LesTextesSontEmpilesDeHautEnBasDansLePanneauSansSeChevaucher()
        {
            panneau.Fabriquer();
            var attendu = Attendu();
            float haut = attendu.yMax - reglages.rembourrageDuPanneau;
            for (int i = 0; i < panneau.Textes.Count; i++)
            {
                var rect = panneau.Textes[i].rectTransform;
                Assert.That(rect.anchoredPosition.x, Is.EqualTo(attendu.x + reglages.rembourrageDuPanneau).Within(TOLERANCE), "le texte " + i + " n'est pas au rembourrage du bord gauche");
                Assert.That(rect.anchoredPosition.y, Is.EqualTo(haut).Within(TOLERANCE), "le texte " + i + " n'est pas sous le précédent, à l'espace près");
                Assert.That(rect.sizeDelta.x, Is.EqualTo(attendu.width - reglages.rembourrageDuPanneau * 2).Within(TOLERANCE), "le texte " + i + " n'a pas la largeur du panneau moins son rembourrage");
                int rangees = i < panneau.Lignes.Count ? panneau.Lignes[i].NombreDeRangees : Phrases[i - panneau.Lignes.Count].rangees;
                Assert.That(rect.sizeDelta.y, Is.EqualTo(rangees * reglages.hauteurDUneRangeeDuPanneau).Within(TOLERANCE), "le texte " + i + " n'a pas la hauteur de ses rangées");
                haut -= rect.sizeDelta.y + reglages.espaceEntreLesLignesDuPanneau;
            }
            Assert.That(haut + reglages.espaceEntreLesLignesDuPanneau, Is.EqualTo(attendu.y + reglages.rembourrageDuPanneau).Within(TOLERANCE), "le dernier texte ne finit pas au rembourrage du bord bas");
        }

        [Test]
        public void ChaqueTexteTientDansSaHauteur()
        {
            panneau.Fabriquer();
            Assert.That(panneau.Textes, Is.Not.Empty);
            foreach (var texte in panneau.Textes)
                Assert.That(texte.preferredHeight, Is.LessThanOrEqualTo(texte.rectTransform.sizeDelta.y + TOLERANCE),
                    "le texte « " + texte.text.Replace("\n", " / ") + " » déborde sa hauteur : il se poserait sur le suivant");
        }

        // Une rangée réservée et laissée vide fait un blanc dans le panneau, où l'on croit qu'une ligne manque.
        [Test]
        public void AucunTexteNeLaisseUneRangeeVide()
        {
            panneau.Fabriquer();
            Assert.That(panneau.Textes, Is.Not.Empty);
            foreach (var texte in panneau.Textes)
                Assert.That(texte.preferredHeight, Is.GreaterThan(texte.rectTransform.sizeDelta.y - reglages.hauteurDUneRangeeDuPanneau),
                    "le texte « " + texte.text.Replace("\n", " / ") + " » laisse vide une rangée entière de sa hauteur");
        }

        [Test]
        public void UnePhraseQuiSeReserveUneRangeeDeTropEstVue()
        {
            reglages.rangeesDeLaPhraseDeLAnneau += 1;
            panneau.Fabriquer();
            Assert.That(panneau.Textes.Any(t => t.preferredHeight <= t.rectTransform.sizeDelta.y - reglages.hauteurDUneRangeeDuPanneau), Is.True,
                "une rangée de trop n'est pas vue : la preuve du blanc ne sait pas échouer");
        }

        [Test]
        public void UnPanneauTropEtroitFaitDeborderUnTexteEtLeControleLeVoit()
        {
            reglages.largeurDuPanneau /= 2;
            panneau.Fabriquer();
            Assert.That(panneau.Textes.Any(t => t.preferredHeight > t.rectTransform.sizeDelta.y + TOLERANCE), Is.True,
                "un panneau deux fois plus étroit ne fait déborder aucun texte : la preuve de hauteur ne sait pas échouer");
        }

        // ------------------------------- ce qui ne marche pas

        [Test]
        public void SansHerosOuSansReglageOuSansMorceauLePanneauSeDesactiveEtNeFaitRien()
        {
            var vide = Poser(new GameObject("Panneau sans héros")).AddComponent<PanneauDesCommandes>();
            Verifier(vide);

            var sansReglage = Poser(new GameObject("Héros sans réglage")).AddComponent<ControleDuHeros>();
            var panneauSansReglage = Poser(new GameObject("Panneau sans réglage")).AddComponent<PanneauDesCommandes>();
            panneauSansReglage.heros = sansReglage;
            Verifier(panneauSansReglage);

            controle.horloge = null;
            var sansMorceau = Poser(new GameObject("Panneau sans morceau")).AddComponent<PanneauDesCommandes>();
            sansMorceau.heros = controle;
            Verifier(sansMorceau);

            controle.horloge = horloge;
            horloge.reglages = null;
            var sansTemps = Poser(new GameObject("Panneau sans réglage du temps")).AddComponent<PanneauDesCommandes>();
            sansTemps.heros = controle;
            Verifier(sansTemps);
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
