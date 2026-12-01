using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les repères au bord de l'écran : la salle livrée se joue aux mesures de la scène (`SalleLivreeEnEssai`), le héros
    // immobile dans le cercle, la caméra de la scène qui le suit, aux quatre résolutions du jeu. Chaque ennemi en vie et
    // chaque entrée allumée que l'écran ne montre pas a son repère, au bord, du côté où il est ; rien de ce qui se voit,
    // aucun ennemi tombé, rien sous la pause ni sous l'écran de mort. De l'entrée de la première vague à son premier
    // coup, chacun de ses ennemis se voit ou est repéré, à chaque image ; un échantillon sans ennemi ne prouve rien.
    public class ReperesAuBordTests
    {
        static readonly Vector3 AILLEURS = new Vector3(600, 0, -600);
        const double TEMPS_DE_L_ENTREE = 8.5;
        // Les temps joués après l'ouverture, au plus : la première vague entre et frappe bien avant.
        const int TEMPS_JOUES = 48;
        const float TOLERANCE_PX = 0.5f;
        // L'écart d'angle, en degrés, entre le sens du repère et celui du point, vus du milieu de l'écran.
        const float TOLERANCE_DEG = 1f;

        static readonly (int largeur, int hauteur)[] RESOLUTIONS = { (1280, 720), (1600, 900), (1920, 1080), (1280, 800) };

        ReglagesDeLaSalle reglages;
        SalleLivreeEnEssai essai;

        [SetUp]
        public void Preparer()
        {
            reglages = Object.Instantiate(PremierCoupTests.ReglagesLivres());
            essai = new SalleLivreeEnEssai(PremierCoupTests.TexteLivre(), reglages, AILLEURS);
        }

        [TearDown]
        public void Ranger()
        {
            essai?.Dispose();
            essai = null;
            if (reglages != null) Object.DestroyImmediate(reglages);
        }

        ControleDeLaSalle Salle => essai.Salle;
        ReperesAuBord Reperes => essai.Salle.Reperes;

        // Le héros entre dans le cercle et lance la salle ; rend le temps d'ouverture.
        long Lancer()
        {
            essai.PlacerLeHerosDansLeCercle();
            essai.Image(TEMPS_DE_L_ENTREE);
            Assert.That(Salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "le héros dans le cercle ne lance pas la salle");
            Assert.That(Reperes, Is.Not.Null, "la salle n'a pas ajouté ses repères au bord");
            return Salle.TempsDOuverture;
        }

        // Joue image après image, depuis la dernière jouée, jusqu'à la première où `condition` est vraie ; faux si elle ne
        // l'est jamais avant la borne.
        bool JouerJusquA(long ouverture, Func<bool> condition)
        {
            for (double t = essai.Maintenant + 1.0 / SalleLivreeEnEssai.IMAGES_PAR_TEMPS; t <= ouverture + TEMPS_JOUES; t += 1.0 / SalleLivreeEnEssai.IMAGES_PAR_TEMPS)
            {
                essai.Image(t);
                if (condition()) return true;
            }
            return false;
        }

        // Les fautes des repères sur un écran de `largeur` × `hauteur` : chaque point hors de l'écran a un repère, du bon
        // côté, au bord ; aucun point visible n'en a ; il n'y a pas de repère en trop. Rend aussi combien de points
        // étaient hors de l'écran et combien se voyaient.
        List<string> Fautes(IReadOnlyList<Vector3> points, int largeur, int hauteur, out int horsDeLEcran, out int visibles)
        {
            var fautes = new List<string>();
            horsDeLEcran = 0;
            visibles = 0;
            Reperes.Actualiser(essai.Camera, largeur, hauteur);
            var montres = Reperes.Montres.ToList();
            var centre = new Vector2(largeur, hauteur) / 2;
            float retrait = reglages.margeDesReperesAuBord + reglages.tailleDUnRepereAuBord / 2;
            var bord = new Rect(retrait, retrait, largeur - 2 * retrait, hauteur - 2 * retrait);
            // L'écran se juge ici par la caméra elle-même, à l'aspect de la résolution : sans la projection des repères.
            essai.Camera.aspect = (float)largeur / hauteur;
            foreach (var point in points)
            {
                var dansLaCamera = essai.Camera.worldToCameraMatrix.MultiplyPoint(point);
                var vue = essai.Camera.WorldToViewportPoint(point);
                bool devant = vue.z > essai.Camera.nearClipPlane;
                var ecran = new Vector2(vue.x * largeur, vue.y * hauteur);
                bool voit = devant && vue.x >= 0 && vue.x <= 1 && vue.y >= 0 && vue.y <= 1;
                var siens = montres.Where(m => Vector3.Distance(m.point, point) < 1e-4f).ToList();
                if (voit)
                {
                    visibles++;
                    if (siens.Count > 0) fautes.Add("le point " + point + " se voit en " + ecran + " et a pourtant un repère");
                    continue;
                }
                horsDeLEcran++;
                if (siens.Count != 1)
                {
                    fautes.Add("le point " + point + " est hors de l'écran (" + (devant ? ecran.ToString() : "derrière la caméra") + ") et a " + siens.Count + " repère(s)");
                    continue;
                }
                var place = siens[0].place.Position;
                bool surLeBord = Mathf.Abs(place.x - bord.xMin) < TOLERANCE_PX || Mathf.Abs(place.x - bord.xMax) < TOLERANCE_PX
                    || Mathf.Abs(place.y - bord.yMin) < TOLERANCE_PX || Mathf.Abs(place.y - bord.yMax) < TOLERANCE_PX;
                bool dedans = place.x >= bord.xMin - TOLERANCE_PX && place.x <= bord.xMax + TOLERANCE_PX && place.y >= bord.yMin - TOLERANCE_PX && place.y <= bord.yMax + TOLERANCE_PX;
                if (!surLeBord || !dedans) fautes.Add("le repère de " + point + " n'est pas collé au bord, à sa marge : " + place + " (bord " + bord + ")");
                var sens = devant ? ecran - centre : new Vector2(dansLaCamera.x, dansLaCamera.y);
                float ecart = Vector2.Angle(place - centre, sens);
                if (ecart > TOLERANCE_DEG) fautes.Add("le repère de " + point + " n'est pas du côté du point : " + ecart.ToString("0.#") + "° d'écart");
                float pointe = Mathf.DeltaAngle(siens[0].place.Angle, Mathf.Atan2(sens.y, sens.x) * Mathf.Rad2Deg);
                if (Mathf.Abs(pointe) > TOLERANCE_DEG) fautes.Add("le repère de " + point + " ne pointe pas vers lui : " + pointe.ToString("0.#") + "° d'écart");
            }
            essai.Camera.ResetAspect();
            if (montres.Count != horsDeLEcran) fautes.Add(montres.Count + " repère(s) pour " + horsDeLEcran + " point(s) hors de l'écran");
            int actifs = Reperes.Losanges.Count(l => l.gameObject.activeSelf);
            if (actifs != montres.Count) fautes.Add(actifs + " losange(s) montré(s) pour " + montres.Count + " repère(s)");
            for (int i = 0; i < montres.Count && i < Reperes.Losanges.Count; i++)
            {
                var rect = Reperes.Losanges[i].rectTransform;
                if (Vector2.Distance(rect.anchoredPosition, montres[i].place.Position) > TOLERANCE_PX) fautes.Add("le losange " + i + " n'est pas à la place de son repère");
            }
            return fautes;
        }

        static string Ecran(int largeur, int hauteur) => "à " + largeur + " × " + hauteur;

        // ------------------------------- la place d'un repère

        [Test]
        public void UnPointAuMilieuSeVoitEtUnPointLoinADroiteSeRepereAuBordDroit()
        {
            var camera = essai.Camera;
            foreach (var (largeur, hauteur) in RESOLUTIONS)
            {
                var devant = camera.transform.position + camera.transform.forward * 20;
                var milieu = ReperesAuBord.Placer(camera, largeur, hauteur, devant, reglages.tailleDUnRepereAuBord, reglages.margeDesReperesAuBord);
                Assert.That(milieu.Visible, Is.True, Ecran(largeur, hauteur) + ", le point au milieu de l'écran ne se voit pas");

                var adroite = devant + camera.transform.right * 200;
                var place = ReperesAuBord.Placer(camera, largeur, hauteur, adroite, reglages.tailleDUnRepereAuBord, reglages.margeDesReperesAuBord);
                Assert.That(place.Visible, Is.False, Ecran(largeur, hauteur) + ", le point loin à droite se voit");
                float bordDroit = largeur - reglages.margeDesReperesAuBord - reglages.tailleDUnRepereAuBord / 2;
                Assert.That(place.Position.x, Is.EqualTo(bordDroit).Within(TOLERANCE_PX), Ecran(largeur, hauteur) + ", le repère n'est pas au bord droit");
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(place.Angle, 0)), Is.LessThan(TOLERANCE_DEG * 5), "le repère d'un point à droite ne pointe pas à droite");

                var derriere = camera.transform.position - camera.transform.forward * 20 - camera.transform.right * 5;
                var dos = ReperesAuBord.Placer(camera, largeur, hauteur, derriere, reglages.tailleDUnRepereAuBord, reglages.margeDesReperesAuBord);
                Assert.That(dos.Visible, Is.False, Ecran(largeur, hauteur) + ", un point derrière la caméra se voit");
                Assert.That(dos.Position.x, Is.LessThan(largeur / 2f), Ecran(largeur, hauteur) + ", un point derrière la caméra, à gauche, se repère à droite");
            }
        }

        // ------------------------------- la salle livrée, depuis le cercle

        // Rouge d'abord : pendant les derniers temps du compte, les deux entrées de la première vague sont allumées ; celle
        // que l'écran ne montre pas depuis le cercle (le nord-ouest, hors du bord gauche) a son repère, du bon côté, aux
        // quatre résolutions, et celle qui se voit n'en a pas.
        [Test]
        public void LesEntreesAllumeesHorsDeLEcranOntLeurRepereAuxQuatreResolutions()
        {
            long ouverture = Lancer();
            Assert.That(JouerJusquA(ouverture, () => Salle.EntreesAllumees.Count > 0), Is.True, "aucune entrée ne s'allume avant la première vague");
            Assert.That(Salle.VaguesParties, Is.EqualTo(0));
            var points = Salle.PointsAReperer.Select(p => p.position).ToList();
            Assert.That(points, Has.Count.EqualTo(2), "les deux entrées de la première vague ne sont pas à repérer");
            foreach (var (largeur, hauteur) in RESOLUTIONS)
            {
                var fautes = Fautes(points, largeur, hauteur, out int horsDeLEcran, out _);
                Assert.That(fautes, Is.Empty, Ecran(largeur, hauteur) + " :\n" + string.Join("\n", fautes));
                Assert.That(horsDeLEcran, Is.GreaterThan(0), Ecran(largeur, hauteur) + ", aucune entrée allumée n'est hors de l'écran : le test ne prouve pas leurs repères");
            }
        }

        // Rouge d'abord : de l'entrée de la première vague à son premier coup, chaque ennemi se voit ou a son repère, à
        // chaque image et aux quatre résolutions ; on voit à la fois des ennemis repérés et des ennemis visibles.
        [Test]
        public void DeLEntreeAuPremierCoupChaqueEnnemiSeVoitOuEstRepere()
        {
            long ouverture = Lancer();
            Assert.That(JouerJusquA(ouverture, () => Salle.VaguesParties > 0), Is.True, "la première vague n'entre pas");
            bool frappe = false;
            foreach (var ennemi in Salle.Ennemis) ennemi.UnCoupEstResolu += _ => frappe = true;
            var horsDeLEcran = new int[RESOLUTIONS.Length];
            var visibles = new int[RESOLUTIONS.Length];
            int images = 0;
            do
            {
                images++;
                var points = Salle.Ennemis.Select(e => e.transform.position).ToList();
                Assert.That(points, Is.Not.Empty, "plus aucun ennemi : l'échantillon ne prouve rien");
                for (int r = 0; r < RESOLUTIONS.Length; r++)
                {
                    var (largeur, hauteur) = RESOLUTIONS[r];
                    var fautes = Fautes(points, largeur, hauteur, out int hors, out int vus);
                    Assert.That(fautes, Is.Empty, Ecran(largeur, hauteur) + ", au temps " + essai.Maintenant.ToString("0.###") + " :\n" + string.Join("\n", fautes));
                    horsDeLEcran[r] += hors;
                    visibles[r] += vus;
                }
            }
            while (!frappe && JouerJusquA(ouverture, () => true));
            Assert.That(frappe, Is.True, "la première vague ne frappe pas : l'échantillon ne va pas jusqu'à son premier coup");
            Assert.That(images, Is.GreaterThan(SalleLivreeEnEssai.IMAGES_PAR_TEMPS), "l'échantillon n'a pas un temps d'images");
            for (int r = 0; r < RESOLUTIONS.Length; r++)
            {
                var fautes = FautesDeLEchantillon(horsDeLEcran[r], visibles[r]);
                Assert.That(fautes, Is.Empty, Ecran(RESOLUTIONS[r].largeur, RESOLUTIONS[r].hauteur) + " : " + string.Join(" ; ", fautes));
            }
        }

        // Ce qu'un échantillon doit avoir montré pour prouver les repères : des points hors de l'écran, qui éprouvent les
        // repères, et des points qui se voient, qui éprouvent leur absence. Sinon, une faute.
        static List<string> FautesDeLEchantillon(int horsDeLEcran, int visibles)
        {
            var fautes = new List<string>();
            if (horsDeLEcran <= 0) fautes.Add("aucun point hors de l'écran : les repères ne sont pas éprouvés");
            if (visibles <= 0) fautes.Add("aucun point visible : l'absence de repère n'est pas éprouvée");
            return fautes;
        }

        // Un échantillon sans point, ou qui n'a vu qu'un des deux cas, est une faute ; et les repères d'un échantillon vide
        // ne comptent aucun point.
        [Test]
        public void UnEchantillonSansPointEstUneFaute()
        {
            Assert.That(FautesDeLEchantillon(0, 0), Has.Count.EqualTo(2), "un échantillon sans point passe");
            Assert.That(FautesDeLEchantillon(3, 0), Has.Count.EqualTo(1), "un échantillon sans point visible passe");
            Assert.That(FautesDeLEchantillon(0, 3), Has.Count.EqualTo(1), "un échantillon sans point hors de l'écran passe");
            Assert.That(FautesDeLEchantillon(1, 1), Is.Empty);

            // La salle attend, hors du cercle : rien n'est à repérer, pas même une entrée allumée.
            essai.Image(TEMPS_DE_L_ENTREE);
            Assert.That(Salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la salle se lance sans que le héros soit dans le cercle");
            Assert.That(Reperes, Is.Not.Null, "la salle n'a pas ajouté ses repères au bord");
            Assert.That(Fautes(new List<Vector3>(), 1600, 900, out int hors, out int vus), Is.Empty);
            Assert.That(FautesDeLEchantillon(hors, vus), Is.Not.Empty, "un relevé sans point prouve les repères");
            Assert.That(Reperes.Montres, Is.Empty, "des repères sans point");
        }

        // Un ennemi tombé n'a plus de repère, même hors de l'écran.
        [Test]
        public void UnEnnemiTombeNAPasDeRepere()
        {
            long ouverture = Lancer();
            Assert.That(JouerJusquA(ouverture, () => Salle.VaguesParties > 0), Is.True);
            Reperes.Actualiser(essai.Camera, 1600, 900);
            var repere = Salle.Ennemis.FirstOrDefault(e => Reperes.Montres.Any(m => Vector3.Distance(m.point, e.transform.position) < 1e-4f));
            Assert.That(repere, Is.Not.Null, "aucun ennemi repéré à l'entrée de la vague : le test ne prouve rien");
            var ou = repere.transform.position;
            repere.Encaisser(essai.Heros.reglages, repere.reglages.pointsDeVie);
            Reperes.Actualiser(essai.Camera, 1600, 900);
            Assert.That(Reperes.Montres.Any(m => Vector3.Distance(m.point, ou) < 1e-4f), Is.False, "l'ennemi tombé garde son repère");
        }

        // Sous la pause et sous l'écran de mort, aucun repère ; la pause refermée, ils reviennent.
        [Test]
        public void AucunRepereSousLaPauseNiSousLEcranDeMort()
        {
            long ouverture = Lancer();
            Assert.That(JouerJusquA(ouverture, () => Salle.EntreesAllumees.Count > 0), Is.True);
            Reperes.Actualiser(essai.Camera, 1600, 900);
            Assert.That(Reperes.Montres, Is.Not.Empty, "aucun repère avant la pause : le test ne prouve rien");
            essai.Heros.CouperLesEntrees(true);
            Reperes.Actualiser(essai.Camera, 1600, 900);
            Assert.That(Reperes.Montres, Is.Empty, "des repères restent sous la pause");
            Assert.That(Reperes.Toile.enabled, Is.False, "la toile des repères reste sous la pause");
            essai.Heros.CouperLesEntrees(false);
            Reperes.Actualiser(essai.Camera, 1600, 900);
            Assert.That(Reperes.Montres, Is.Not.Empty, "la pause refermée, les repères ne reviennent pas");
            essai.Heros.Recevoir(essai.Heros.reglages.pointsDeVie);
            Assert.That(essai.Heros.Tombe, Is.True);
            Reperes.Actualiser(essai.Camera, 1600, 900);
            Assert.That(Reperes.Montres, Is.Empty, "des repères restent sous l'écran de mort");
        }

        // ------------------------------- la toile

        [Test]
        public void LaToileEstSousLaPauseSansEntreeEtDeLaCouleurDesReglages()
        {
            long ouverture = Lancer();
            Assert.That(JouerJusquA(ouverture, () => Salle.EntreesAllumees.Count > 0), Is.True);
            Reperes.Actualiser(essai.Camera, 1600, 900);
            var toile = Reperes.Toile;
            Assert.That(toile, Is.Not.Null, "les repères n'ont pas de toile");
            Assert.That(toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(toile.sortingOrder, Is.LessThan(EcranDuTemps.ORDRE_DE_LA_TOILE - 1), "la toile des repères passe sur la pause ou l'écran de mort");
            Assert.That(toile.GetComponent<GraphicRaycaster>(), Is.Null, "la toile des repères reçoit des clics");
            Assert.That(Reperes.GetComponentsInChildren<EventSystem>(true), Is.Empty);
            var losanges = toile.GetComponentsInChildren<Graphic>(true);
            Assert.That(losanges, Is.Not.Empty);
            Assert.That(losanges, Has.All.Matches<Graphic>(g => !g.raycastTarget && g.color == reglages.couleurDesReperesAuBord));
            Assert.That(losanges.Select(g => g.rectTransform.sizeDelta), Has.All.EqualTo(new Vector2(reglages.tailleDUnRepereAuBord, reglages.largeurDUnRepereAuBord)));
        }
    }
}
