using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les repères au bord de l'écran : la salle livrée se joue aux mesures de la scène (`SalleLivreeEnEssai`), le héros
    // immobile dans le cercle, la caméra de la scène qui le suit, aux quatre résolutions du jeu. Un point se voit s'il
    // tombe à l'écran hors des rectangles de l'interface, que la preuve tire elle-même de la fonction de chaque écran.
    // Chaque ennemi en vie et chaque entrée allumée qui ne se voit pas, hors de l'écran ou sous l'interface, a son repère
    // au premier bord rencontré, sans couvrir l'interface, du côté où il est ; rien de ce qui se voit, aucun ennemi
    // tombé, rien sous la pause ni sous l'écran de mort. De l'entrée de la première vague à son premier coup, chacun de
    // ses ennemis se voit ou est repéré, à chaque image ; un échantillon sans ennemi ne prouve rien. Les cases de
    // l'équipement sont un rectangle de l'interface quand la salle a son butin du seuil, et n'y sont pas sinon ; le
    // compteur de la bourse, à leur droite, l'est quand la salle porte les réglages de la run, et n'y est pas sinon.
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

        // Les rectangles de l'interface du héros de l'essai sur un écran de `largeur` × `hauteur`, tirés ici de la fonction
        // de chaque écran : la preuve ne relit pas la liste que les repères se donnent.
        List<Rect> Interface(int largeur, int hauteur)
        {
            var heros = essai.Heros.reglages;
            var couches = essai.Horloge.couches;
            Assert.That(couches, Is.Not.Null, "le morceau de l'essai n'a pas de couches : la rangée du combo manquerait à l'interface");
            return new List<Rect>
            {
                JaugeDeVie.Rectangle(heros, hauteur),
                JaugeDeLUltime.Rectangle(heros, hauteur),
                CompteurDuCombo.RectangleDeLaRangee(heros, couches, hauteur),
                BandeauDeLArene.Rectangle(heros, largeur, hauteur),
                PanneauDesCommandes.RectangleDuRappel(heros),
            };
        }

        static bool Pres(float a, float b) => Mathf.Abs(a - b) < TOLERANCE_PX;

        // Vrai si `p` est sur le pourtour de `r`, à la tolérance près.
        static bool SurLePourtour(Rect r, Vector2 p) =>
            ((Pres(p.x, r.xMin) || Pres(p.x, r.xMax)) && p.y >= r.yMin - TOLERANCE_PX && p.y <= r.yMax + TOLERANCE_PX)
            || ((Pres(p.y, r.yMin) || Pres(p.y, r.yMax)) && p.x >= r.xMin - TOLERANCE_PX && p.x <= r.xMax + TOLERANCE_PX);

        // Vrai si `p` est dans `r`, à plus de la tolérance de son pourtour.
        static bool BienDedans(Rect r, Vector2 p) =>
            p.x > r.xMin + TOLERANCE_PX && p.x < r.xMax - TOLERANCE_PX && p.y > r.yMin + TOLERANCE_PX && p.y < r.yMax - TOLERANCE_PX;

        // Les fautes d'un repère posé pour un point vu du milieu de l'écran dans le sens `sens` : il est sur le premier bord
        // que la droite du milieu vers le point rencontre, celui de l'écran ou celui d'un rectangle de l'interface, chacun
        // à la marge plus la moitié d'un repère ; il n'entre dans aucun rectangle ainsi élargi, et le chemin du milieu
        // jusqu'à lui n'en traverse aucun ; il est du côté du point, la pointe vers lui.
        List<string> FautesDuRepere(string quoi, PlaceAuBord repere, Vector2 sens, int largeur, int hauteur, IReadOnlyList<Rect> interfaceDeLEcran)
        {
            var fautes = new List<string>();
            var centre = new Vector2(largeur, hauteur) / 2;
            float retrait = reglages.margeDesReperesAuBord + reglages.tailleDUnRepereAuBord / 2;
            var bord = new Rect(retrait, retrait, largeur - 2 * retrait, hauteur - 2 * retrait);
            var elargis = interfaceDeLEcran.Select(r => Rect.MinMaxRect(r.xMin - retrait, r.yMin - retrait, r.xMax + retrait, r.yMax + retrait)).ToList();
            var place = repere.Position;
            bool dedans = place.x >= bord.xMin - TOLERANCE_PX && place.x <= bord.xMax + TOLERANCE_PX && place.y >= bord.yMin - TOLERANCE_PX && place.y <= bord.yMax + TOLERANCE_PX;
            bool surUnBord = SurLePourtour(bord, place) || elargis.Any(e => SurLePourtour(e, place));
            if (!dedans || !surUnBord) fautes.Add(quoi + " : le repère n'est collé ni au bord de l'écran ni à celui de l'interface, à sa marge : " + place + " (bord " + bord + ")");
            if (elargis.Any(e => BienDedans(e, place))) fautes.Add(quoi + " : le repère couvre l'interface, en " + place);
            const int PAS = 200;
            for (int k = 1; k < PAS; k++)
            {
                var q = Vector2.Lerp(centre, place, (float)k / PAS);
                if (!elargis.Any(e => BienDedans(e, q))) continue;
                fautes.Add(quoi + " : le chemin du milieu au repère traverse l'interface en " + q + " : le repère n'est pas au premier bord");
                break;
            }
            float ecart = Vector2.Angle(place - centre, sens);
            if (ecart > TOLERANCE_DEG) fautes.Add(quoi + " : le repère n'est pas du côté du point : " + ecart.ToString("0.#") + "° d'écart");
            float pointe = Mathf.DeltaAngle(repere.Angle, Mathf.Atan2(sens.y, sens.x) * Mathf.Rad2Deg);
            if (Mathf.Abs(pointe) > TOLERANCE_DEG) fautes.Add(quoi + " : le repère ne pointe pas vers le point : " + pointe.ToString("0.#") + "° d'écart");
            return fautes;
        }

        // Les fautes des repères sur un écran de `largeur` × `hauteur` : chaque point qui ne se voit pas (hors de l'écran,
        // ou à l'écran sous un rectangle de l'interface) a un repère, au premier bord, du bon côté ; aucun point visible
        // n'en a ; il n'y a pas de repère en trop. Rend aussi combien de points étaient hors de l'écran, combien se
        // voyaient, et combien étaient cachés sous l'interface.
        List<string> Fautes(IReadOnlyList<Vector3> points, int largeur, int hauteur, out int horsDeLEcran, out int visibles, out int sousLInterface)
        {
            var fautes = new List<string>();
            horsDeLEcran = 0;
            visibles = 0;
            sousLInterface = 0;
            Reperes.Actualiser(essai.Camera, largeur, hauteur);
            var montres = Reperes.Montres.ToList();
            var centre = new Vector2(largeur, hauteur) / 2;
            var interfaceDeLEcran = Interface(largeur, hauteur);
            // L'écran se juge ici par la caméra elle-même, à l'aspect de la résolution : sans la projection des repères.
            essai.Camera.aspect = (float)largeur / hauteur;
            foreach (var point in points)
            {
                var dansLaCamera = essai.Camera.worldToCameraMatrix.MultiplyPoint(point);
                var vue = essai.Camera.WorldToViewportPoint(point);
                bool devant = vue.z > essai.Camera.nearClipPlane;
                var ecran = new Vector2(vue.x * largeur, vue.y * hauteur);
                bool dansLEcran = devant && vue.x >= 0 && vue.x <= 1 && vue.y >= 0 && vue.y <= 1;
                bool cache = dansLEcran && interfaceDeLEcran.Any(r => r.Contains(ecran));
                var siens = montres.Where(m => Vector3.Distance(m.point, point) < 1e-4f).ToList();
                if (dansLEcran && !cache)
                {
                    visibles++;
                    if (siens.Count > 0) fautes.Add("le point " + point + " se voit en " + ecran + " et a pourtant un repère");
                    continue;
                }
                if (cache) sousLInterface++;
                else horsDeLEcran++;
                string ou = cache ? "sous l'interface (" + ecran + ")" : "hors de l'écran (" + (devant ? ecran.ToString() : "derrière la caméra") + ")";
                if (siens.Count != 1)
                {
                    fautes.Add("le point " + point + " est " + ou + " et a " + siens.Count + " repère(s)");
                    continue;
                }
                var sens = devant ? ecran - centre : new Vector2(dansLaCamera.x, dansLaCamera.y);
                fautes.AddRange(FautesDuRepere("le point " + point + ", " + ou, siens[0].place, sens, largeur, hauteur, interfaceDeLEcran));
            }
            essai.Camera.ResetAspect();
            if (montres.Count != horsDeLEcran + sousLInterface) fautes.Add(montres.Count + " repère(s) pour " + (horsDeLEcran + sousLInterface) + " point(s) qui ne se voient pas");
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
                var interfaceDeLEcran = Interface(largeur, hauteur);
                var devant = camera.transform.position + camera.transform.forward * 20;
                var milieu = ReperesAuBord.Placer(camera, largeur, hauteur, devant, reglages.tailleDUnRepereAuBord, reglages.margeDesReperesAuBord, interfaceDeLEcran);
                Assert.That(milieu.Visible, Is.True, Ecran(largeur, hauteur) + ", le point au milieu de l'écran ne se voit pas");

                var adroite = devant + camera.transform.right * 200;
                var place = ReperesAuBord.Placer(camera, largeur, hauteur, adroite, reglages.tailleDUnRepereAuBord, reglages.margeDesReperesAuBord, interfaceDeLEcran);
                Assert.That(place.Visible, Is.False, Ecran(largeur, hauteur) + ", le point loin à droite se voit");
                float bordDroit = largeur - reglages.margeDesReperesAuBord - reglages.tailleDUnRepereAuBord / 2;
                Assert.That(place.Position.x, Is.EqualTo(bordDroit).Within(TOLERANCE_PX), Ecran(largeur, hauteur) + ", le repère n'est pas au bord droit");
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(place.Angle, 0)), Is.LessThan(TOLERANCE_DEG * 5), "le repère d'un point à droite ne pointe pas à droite");

                var derriere = camera.transform.position - camera.transform.forward * 20 - camera.transform.right * 5;
                var dos = ReperesAuBord.Placer(camera, largeur, hauteur, derriere, reglages.tailleDUnRepereAuBord, reglages.margeDesReperesAuBord, interfaceDeLEcran);
                Assert.That(dos.Visible, Is.False, Ecran(largeur, hauteur) + ", un point derrière la caméra se voit");
                Assert.That(dos.Position.x, Is.LessThan(largeur / 2f), Ecran(largeur, hauteur) + ", un point derrière la caméra, à gauche, se repère à droite");
            }
        }

        // ------------------------------- l'interface

        // Le point du sol que la caméra de l'essai voit au point d'écran `ecran`, sur un écran de `largeur` × `hauteur` :
        // la projection des repères dépliée, à l'aspect de cet écran. Le sol est à la hauteur de `surLePlanDe`, celle de
        // la salle sinon.
        Vector3 AuSol(int largeur, int hauteur, Vector2 ecran, Vector3? surLePlanDe = null)
        {
            var camera = essai.Camera;
            camera.aspect = (float)largeur / hauteur;
            var rayon = camera.ViewportPointToRay(new Vector3(ecran.x / largeur, ecran.y / hauteur, 0));
            camera.ResetAspect();
            var sol = new Plane(Vector3.up, surLePlanDe ?? AILLEURS);
            Assert.That(sol.Raycast(rayon, out float distance), Is.True, Ecran(largeur, hauteur) + ", la caméra ne voit pas le sol en " + ecran);
            return rayon.GetPoint(distance);
        }

        // Les rectangles que les repères se donnent sont ceux de la fonction de chaque écran : les deux jauges, la rangée du
        // combo, le bandeau, le rappel. Sans couches, la rangée manque ; sans réglages du héros, il n'y en a aucun.
        [Test]
        public void LesRectanglesDeLInterfaceSontCeuxDeChaqueEcran()
        {
            var heros = essai.Heros.reglages;
            foreach (var (largeur, hauteur) in RESOLUTIONS)
            {
                var attendus = Interface(largeur, hauteur);
                Assert.That(ReperesAuBord.RectanglesDeLInterface(heros, essai.Horloge.couches, null, 0, largeur, hauteur), Is.EqualTo(attendus), Ecran(largeur, hauteur));
                Assert.That(attendus.All(r => r.width > 0 && r.height > 0), Is.True, Ecran(largeur, hauteur) + ", un rectangle de l'interface est vide");
                var sansCouches = ReperesAuBord.RectanglesDeLInterface(heros, null, null, 0, largeur, hauteur);
                Assert.That(sansCouches, Is.EqualTo(attendus.Where((r, i) => i != 2).ToList()), "sans couches, l'interface n'est pas privée de la seule rangée du combo");
            }
            Assert.That(ReperesAuBord.RectanglesDeLInterface(null, essai.Horloge.couches, null, 0, 1600, 900), Is.Empty);
        }

        static ReglagesDuButin ReglagesDuButinLivres()
        {
            var butin = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            Assert.That(butin, Is.Not.Null, "les réglages du butin ne sont pas à " + ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            return butin;
        }

        // Le nombre d'emplacements du fichier d'objets du jeu.
        static int EmplacementsDuJeu()
        {
            var texte = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(texte, Is.Not.Null, "le fichier d'objets du jeu n'est pas à " + ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            return Butin.Lire(texte.text).Emplacements.Count;
        }

        // Les cases de l'équipement sont un rectangle de l'interface quand les réglages du butin et les emplacements sont
        // donnés, à la place que la fonction des cases leur donne, sous la rangée du combo ; sans réglages du butin, sans
        // emplacement ou sans couches, il n'y en a pas.
        [Test]
        public void LesCasesDeLEquipementSontUnRectangleDeLInterfaceQuandLeButinEstDonne()
        {
            var heros = essai.Heros.reglages;
            var couches = essai.Horloge.couches;
            var butin = ReglagesDuButinLivres();
            int emplacements = EmplacementsDuJeu();
            Assert.That(emplacements, Is.GreaterThan(1), "le jeu n'a qu'un emplacement : le rectangle des cases ne prouve rien");
            foreach (var (largeur, hauteur) in RESOLUTIONS)
            {
                var sans = ReperesAuBord.RectanglesDeLInterface(heros, couches, null, 0, largeur, hauteur);
                var avec = ReperesAuBord.RectanglesDeLInterface(heros, couches, butin, emplacements, largeur, hauteur);
                var cases = EmplacementsDuHeros.Rectangle(butin, heros, couches, emplacements, hauteur);
                Assert.That(cases.width, Is.GreaterThan(0), Ecran(largeur, hauteur) + ", le rectangle des cases est vide");
                Assert.That(avec, Has.Count.EqualTo(sans.Count + 1), Ecran(largeur, hauteur) + ", les cases ne s'ajoutent pas à l'interface");
                Assert.That(avec, Has.Member(cases), Ecran(largeur, hauteur) + ", le rectangle des cases n'est pas dans l'interface");
                Assert.That(sans, Has.No.Member(cases), Ecran(largeur, hauteur) + ", sans réglages du butin, les cases sont dans l'interface");
                Assert.That(avec.Where(r => !r.Equals(cases)).ToList(), Is.EqualTo(sans), Ecran(largeur, hauteur) + ", les cases changent les autres rectangles");
                Assert.That(ReperesAuBord.RectanglesDeLInterface(heros, couches, butin, 0, largeur, hauteur), Is.EqualTo(sans), "sans emplacement, il y a des cases");
                Assert.That(ReperesAuBord.RectanglesDeLInterface(heros, null, butin, emplacements, largeur, hauteur), Has.No.Member(cases), "sans couches, il y a des cases");
            }
        }

        // Rouge d'abord : une salle sans butin du seuil ne laisse pas de place aux cases (un point sous elles se voit) ; reliée
        // à un butin du seuil, les cases sont sous l'interface des repères : le même point est repéré, et son repère ne
        // couvre pas les cases.
        [Test]
        public void UnPointSousLesCasesNEstRepereQueQuandLaSalleALeButinDuSeuil()
        {
            Lancer();
            const int LARGEUR = 1600, HAUTEUR = 900;
            var camera = essai.Camera;
            var butin = ReglagesDuButinLivres();
            var cases = EmplacementsDuHeros.Rectangle(butin, essai.Heros.reglages, essai.Horloge.couches, EmplacementsDuJeu(), HAUTEUR);
            var point = AuSol(LARGEUR, HAUTEUR, cases.center);
            var points = new[] { point };

            Reperes.Montrer(camera, LARGEUR, HAUTEUR, points);
            Assert.That(Reperes.Montres, Is.Empty, "sans butin du seuil, un point sous les cases est repéré : le test ne prouve rien");

            var objets = new GameObject("Butin d'essai");
            try
            {
                var equipement = objets.AddComponent<EquipementDuHeros>();
                equipement.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
                var seuil = objets.AddComponent<ButinDuSeuil>();
                seuil.reglages = butin;
                seuil.equipement = equipement;
                Salle.seuil = seuil;

                Reperes.Montrer(camera, LARGEUR, HAUTEUR, points);
                Assert.That(Reperes.Montres, Has.Count.EqualTo(1), "avec le butin du seuil, un point sous les cases n'est pas repéré");
                var place = Reperes.Montres[0].place;
                Assert.That(place.Visible, Is.False);
                var retrait = reglages.margeDesReperesAuBord + reglages.tailleDUnRepereAuBord / 2;
                var elargi = Rect.MinMaxRect(cases.xMin - retrait, cases.yMin - retrait, cases.xMax + retrait, cases.yMax + retrait);
                Assert.That(BienDedans(elargi, place.Position), Is.False, "le repère couvre les cases, en " + place.Position);
            }
            finally
            {
                Salle.seuil = null;
                Object.DestroyImmediate(objets);
            }
        }

        static ReglagesDeLaRun ReglagesDeLaRunLivres()
        {
            var run = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            Assert.That(run, Is.Not.Null, "les réglages de la run ne sont pas à " + RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            return run;
        }

        // Le compteur de la bourse est un rectangle de l'interface quand les réglages de la run, ceux du butin, les
        // emplacements et les couches sont donnés : il est juste après les cases, à la place que sa fonction lui donne. Sans
        // réglages de la run, sans réglages du butin, sans emplacement ou sans couches, il n'y est pas.
        [Test]
        public void LeCompteurDeLaBourseEstUnRectangleDeLInterfaceQuandLaRunEstDonnee()
        {
            var heros = essai.Heros.reglages;
            var couches = essai.Horloge.couches;
            var butin = ReglagesDuButinLivres();
            var run = ReglagesDeLaRunLivres();
            int emplacements = EmplacementsDuJeu();
            foreach (var (largeur, hauteur) in RESOLUTIONS)
            {
                var sans = ReperesAuBord.RectanglesDeLInterface(heros, couches, butin, emplacements, largeur, hauteur);
                var avec = ReperesAuBord.RectanglesDeLInterface(heros, couches, butin, emplacements, largeur, hauteur, run);
                var cases = EmplacementsDuHeros.Rectangle(butin, heros, couches, emplacements, hauteur);
                var bourse = BourseDuHeros.Rectangle(run, butin, heros, couches, emplacements, hauteur);
                Assert.That(bourse.width, Is.GreaterThan(0), Ecran(largeur, hauteur) + ", le rectangle du compteur est vide");
                Assert.That(bourse.height, Is.GreaterThan(0), Ecran(largeur, hauteur) + ", le rectangle du compteur est plat");
                Assert.That(avec, Has.Count.EqualTo(sans.Count + 1), Ecran(largeur, hauteur) + ", le compteur ne s'ajoute pas à l'interface");
                Assert.That(avec, Has.Member(bourse), Ecran(largeur, hauteur) + ", le rectangle du compteur n'est pas dans l'interface");
                Assert.That(sans, Has.No.Member(bourse), Ecran(largeur, hauteur) + ", sans réglages de la run, le compteur est dans l'interface");
                Assert.That(avec.IndexOf(bourse), Is.EqualTo(avec.IndexOf(cases) + 1), Ecran(largeur, hauteur) + ", le compteur ne suit pas les cases");
                Assert.That(avec.Where(r => !r.Equals(bourse)).ToList(), Is.EqualTo(sans), Ecran(largeur, hauteur) + ", le compteur change les autres rectangles");
                Assert.That(ReperesAuBord.RectanglesDeLInterface(heros, couches, butin, emplacements, largeur, hauteur, null), Is.EqualTo(sans), "sans réglages de la run, il y a un compteur");
                Assert.That(ReperesAuBord.RectanglesDeLInterface(heros, couches, null, emplacements, largeur, hauteur, run), Has.No.Member(bourse), "sans réglages du butin, il y a un compteur");
                Assert.That(ReperesAuBord.RectanglesDeLInterface(heros, couches, butin, 0, largeur, hauteur, run), Has.No.Member(bourse), "sans emplacement, il y a un compteur");
                Assert.That(ReperesAuBord.RectanglesDeLInterface(heros, null, butin, emplacements, largeur, hauteur, run), Has.No.Member(bourse), "sans couches, il y a un compteur");
            }
            Assert.That(BourseDuHeros.Rectangle(null, butin, heros, couches, emplacements, 900), Is.EqualTo(Rect.zero), "sans réglages de la run, le compteur a une place");
            Assert.That(BourseDuHeros.Rectangle(run, butin, heros, couches, 0, 900), Is.EqualTo(Rect.zero), "sans emplacement, le compteur a une place");
        }

        // Rouge d'abord : une salle reliée au butin du seuil mais sans réglages de la run ne laisse pas de place au compteur
        // de la bourse (un point sous lui se voit) ; avec les réglages de la run, le même point est repéré, et son repère
        // ne couvre pas le compteur.
        [Test]
        public void UnPointSousLeCompteurDeLaBourseNEstRepereQueQuandLaSalleALesReglagesDeLaRun()
        {
            Lancer();
            const int LARGEUR = 1600, HAUTEUR = 900;
            var camera = essai.Camera;
            var butin = ReglagesDuButinLivres();
            var run = ReglagesDeLaRunLivres();
            var bourse = BourseDuHeros.Rectangle(run, butin, essai.Heros.reglages, essai.Horloge.couches, EmplacementsDuJeu(), HAUTEUR);
            Assert.That(bourse.width, Is.GreaterThan(0), "le compteur n'a pas de place : le test ne prouve rien");
            var point = AuSol(LARGEUR, HAUTEUR, bourse.center);
            var points = new[] { point };

            var objets = new GameObject("Butin d'essai");
            try
            {
                var equipement = objets.AddComponent<EquipementDuHeros>();
                equipement.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
                var seuil = objets.AddComponent<ButinDuSeuil>();
                seuil.reglages = butin;
                seuil.equipement = equipement;
                Salle.seuil = seuil;

                Reperes.Montrer(camera, LARGEUR, HAUTEUR, points);
                Assert.That(Reperes.Montres, Is.Empty, "sans réglages de la run, un point sous le compteur est repéré : le test ne prouve rien");

                Salle.ReglagesDeLaRun = run;
                Reperes.Montrer(camera, LARGEUR, HAUTEUR, points);
                Assert.That(Reperes.Montres, Has.Count.EqualTo(1), "avec les réglages de la run, un point sous le compteur n'est pas repéré");
                var place = Reperes.Montres[0].place;
                Assert.That(place.Visible, Is.False);
                var retrait = reglages.margeDesReperesAuBord + reglages.tailleDUnRepereAuBord / 2;
                var elargi = Rect.MinMaxRect(bourse.xMin - retrait, bourse.yMin - retrait, bourse.xMax + retrait, bourse.yMax + retrait);
                Assert.That(BienDedans(elargi, place.Position), Is.False, "le repère couvre le compteur, en " + place.Position);
            }
            finally
            {
                Salle.seuil = null;
                Salle.ReglagesDeLaRun = null;
                Object.DestroyImmediate(objets);
            }
        }

        // Le rectangle de chaque jauge borde exactement ce qu'elle fabrique : chacun de ses graphiques y tient, et leur
        // réunion le remplit. Un rectangle trop petit laisserait un repère sur la jauge ; trop grand, il cacherait le jeu.
        [Test]
        public void LeRectangleDeChaqueJaugeBordeCeQuElleFabrique()
        {
            const int LARGEUR = 1600, HAUTEUR = 900;
            var objet = new GameObject("Jauges d'essai");
            try
            {
                var vie = objet.AddComponent<JaugeDeVie>();
                vie.heros = essai.Heros;
                vie.Fabriquer();
                var ultime = objet.AddComponent<JaugeDeLUltime>();
                ultime.heros = essai.Heros;
                ultime.Fabriquer();
                var jauges = new[]
                {
                    ("la jauge de vie", vie.Toile, JaugeDeVie.Rectangle(essai.Heros.reglages, HAUTEUR)),
                    ("la jauge de l'ultime", ultime.Toile, JaugeDeLUltime.Rectangle(essai.Heros.reglages, HAUTEUR)),
                };
                foreach (var (nom, toile, rectangle) in jauges)
                {
                    Assert.That(toile, Is.Not.Null, nom + " n'a pas de toile");
                    var graphiques = toile.GetComponentsInChildren<Graphic>(true);
                    Assert.That(graphiques, Is.Not.Empty, nom + " ne fabrique aucun graphique : le contrôle ne prouve rien");
                    Rect? reunion = null;
                    foreach (var graphique in graphiques)
                    {
                        var sien = RectALEcran(graphique.rectTransform, LARGEUR, HAUTEUR);
                        bool tient = sien.xMin >= rectangle.xMin - TOLERANCE_PX && sien.xMax <= rectangle.xMax + TOLERANCE_PX
                            && sien.yMin >= rectangle.yMin - TOLERANCE_PX && sien.yMax <= rectangle.yMax + TOLERANCE_PX;
                        Assert.That(tient, Is.True, nom + " : " + graphique.name + " (" + sien + ") déborde son rectangle " + rectangle);
                        reunion = reunion.HasValue
                            ? Rect.MinMaxRect(Mathf.Min(reunion.Value.xMin, sien.xMin), Mathf.Min(reunion.Value.yMin, sien.yMin), Mathf.Max(reunion.Value.xMax, sien.xMax), Mathf.Max(reunion.Value.yMax, sien.yMax))
                            : sien;
                    }
                    var r = reunion.Value;
                    bool remplit = Pres(r.xMin, rectangle.xMin) && Pres(r.xMax, rectangle.xMax) && Pres(r.yMin, rectangle.yMin) && Pres(r.yMax, rectangle.yMax);
                    Assert.That(remplit, Is.True, nom + " : son rectangle " + rectangle + " déborde ce qu'elle fabrique " + r);
                }
            }
            finally
            {
                Object.DestroyImmediate(objet);
            }
        }

        // Le rectangle d'un élément de toile ancré en un seul point, en pixels d'écran depuis le coin bas gauche, sur une
        // toile de `largeur` × `hauteur` pixels.
        static Rect RectALEcran(RectTransform rect, float largeur, float hauteur)
        {
            Assert.That(rect.anchorMin, Is.EqualTo(rect.anchorMax), rect.name + " n'est pas ancré en un seul point");
            var ancre = new Vector2(rect.anchorMin.x * largeur, rect.anchorMin.y * hauteur);
            var coin = ancre + rect.anchoredPosition - Vector2.Scale(rect.pivot, rect.sizeDelta);
            return new Rect(coin, rect.sizeDelta);
        }

        // Rouge d'abord : aux quatre résolutions, un point du sol que la caméra voit au milieu de chaque rectangle de
        // l'interface ne se voit pas, et son repère est au premier bord rencontré, sans couvrir l'interface, la pointe vers
        // lui ; un point de l'écran libre n'en a pas.
        [Test]
        public void UnPointSousChaqueRectangleDeLInterfaceEstRepereEtUnPointLibreNeLEstPas()
        {
            essai.PlacerLeHerosDansLeCercle();
            var camera = essai.Camera;
            foreach (var (largeur, hauteur) in RESOLUTIONS)
            {
                var interfaceDeLEcran = Interface(largeur, hauteur);
                var donnee = ReperesAuBord.RectanglesDeLInterface(essai.Heros.reglages, essai.Horloge.couches, null, 0, largeur, hauteur);
                var centre = new Vector2(largeur, hauteur) / 2;
                foreach (var rectangle in interfaceDeLEcran)
                {
                    var point = AuSol(largeur, hauteur, rectangle.center);
                    var ecran = PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, point);
                    Assert.That(Vector2.Distance(ecran, rectangle.center), Is.LessThan(TOLERANCE_PX), Ecran(largeur, hauteur) + ", le point du sol ne se projette pas au milieu de " + rectangle);
                    var place = ReperesAuBord.Placer(camera, largeur, hauteur, point, reglages.tailleDUnRepereAuBord, reglages.margeDesReperesAuBord, donnee);
                    Assert.That(place.Visible, Is.False, Ecran(largeur, hauteur) + ", un point sous " + rectangle + " se voit");
                    var fautes = FautesDuRepere(Ecran(largeur, hauteur) + ", sous " + rectangle, place, ecran - centre, largeur, hauteur, interfaceDeLEcran);
                    Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
                }
                foreach (var libre in new[] { centre, new Vector2(largeur * 0.8f, hauteur * 0.3f) })
                {
                    Assert.That(interfaceDeLEcran.Any(r => r.Contains(libre)), Is.False, Ecran(largeur, hauteur) + ", le point libre " + libre + " est sous l'interface : le test ne prouve rien");
                    var place = ReperesAuBord.Placer(camera, largeur, hauteur, AuSol(largeur, hauteur, libre), reglages.tailleDUnRepereAuBord, reglages.margeDesReperesAuBord, donnee);
                    Assert.That(place.Visible, Is.True, Ecran(largeur, hauteur) + ", le point libre " + libre + " a un repère");
                }
            }
        }

        // La salle livrée, le héros immobile dans le cercle, à chaque image du compte de la première vague et aux quatre
        // résolutions : chaque entrée allumée se voit hors de l'interface ou a son repère au premier bord. L'échantillon
        // doit montrer une entrée vue et une entrée repérée. Depuis le cercle, l'entrée nord-est se voit tout près des
        // jauges sans passer dessous : le cas caché se joue en se plaçant, dans le test qui suit.
        [Test]
        public void PendantLeCompteChaqueEntreeAllumeeSeVoitHorsDeLInterfaceOuEstReperee()
        {
            long ouverture = Lancer();
            var visibles = new int[RESOLUTIONS.Length];
            var horsDeLEcran = new int[RESOLUTIONS.Length];
            var sousLInterface = new int[RESOLUTIONS.Length];
            int images = 0;
            while (Salle.VaguesParties == 0)
            {
                var points = Salle.EntreesAllumees.Select(e => e.position).ToList();
                Assert.That(points, Is.Not.Empty, "au temps " + essai.Maintenant.ToString("0.###") + ", aucune entrée n'est allumée pendant le compte");
                images++;
                for (int r = 0; r < RESOLUTIONS.Length; r++)
                {
                    var (largeur, hauteur) = RESOLUTIONS[r];
                    var fautes = Fautes(points, largeur, hauteur, out int hors, out int vus, out int sous);
                    Assert.That(fautes, Is.Empty, Ecran(largeur, hauteur) + ", au temps " + essai.Maintenant.ToString("0.###") + " :\n" + string.Join("\n", fautes));
                    visibles[r] += vus;
                    horsDeLEcran[r] += hors;
                    sousLInterface[r] += sous;
                }
                if (!JouerJusquA(ouverture, () => true)) break;
            }
            Assert.That(Salle.VaguesParties, Is.EqualTo(1), "la première vague n'entre pas : le compte ne finit pas");
            Assert.That(images, Is.GreaterThanOrEqualTo(Salle.Donnees.Vagues[0].TempsApres * SalleLivreeEnEssai.IMAGES_PAR_TEMPS), "le relevé n'a pas un temps d'images par temps du compte");
            for (int r = 0; r < RESOLUTIONS.Length; r++)
                TestContext.WriteLine(Ecran(RESOLUTIONS[r].largeur, RESOLUTIONS[r].hauteur) + " : " + visibles[r] + " vue(s), " + horsDeLEcran[r] + " hors de l'écran, " + sousLInterface[r] + " sous l'interface");
            Assert.That(visibles.Sum(), Is.GreaterThan(0), "aucune entrée allumée ne se voit : l'absence de repère n'est pas éprouvée");
            Assert.That(horsDeLEcran.Sum() + sousLInterface.Sum(), Is.GreaterThan(0), "toutes les entrées allumées se voient : les repères ne sont pas éprouvés");
        }

        // La place du héros, à la hauteur où il se tient, d'où la caméra qui le suit voit `point` au point d'écran `ecran`,
        // sur un écran de `largeur` × `hauteur` : la caméra garde sa rotation, et se déplace avec lui.
        Vector3 PlaceDOuLeHerosVoit(Vector3 point, Vector2 ecran, int largeur, int hauteur)
        {
            var vu = AuSol(largeur, hauteur, ecran, point);
            var ecart = point - vu;
            ecart.y = 0;
            return essai.Heros.transform.position + ecart;
        }

        // Rouge d'abord : la salle livrée lancée, le héros se place pour que l'entrée allumée que le cercle montre passe sous
        // la jauge de vie ; à chaque image d'un temps du compte et aux quatre résolutions, elle ne se voit pas, et son repère
        // est au premier bord rencontré, au bord de l'interface, la pointe vers elle.
        [Test]
        public void UneEntreeAllumeeQuiPasseSousLesJaugesEstRepereeAuBordDeLInterface()
        {
            long ouverture = Lancer();
            var montree = Salle.EntreesAllumees.Where(e => ReperesAuBord.Placer(essai.Camera, 1600, 900, e.position, reglages.tailleDUnRepereAuBord,
                reglages.margeDesReperesAuBord, Interface(1600, 900)).Visible).ToList();
            Assert.That(montree, Has.Count.EqualTo(1), "le cercle ne montre pas une seule des entrées allumées : le test ne sait laquelle cacher");
            var entree = montree[0];
            var dansLeCercle = essai.Heros.transform.position;
            foreach (var (largeur, hauteur) in RESOLUTIONS)
            {
                essai.Heros.Placer(dansLeCercle);
                essai.Suivre();
                var jauge = JaugeDeVie.Rectangle(essai.Heros.reglages, hauteur);
                essai.Heros.Placer(PlaceDOuLeHerosVoit(entree.position, jauge.center, largeur, hauteur));
                essai.Suivre();
                int cachees = 0;
                for (int image = 0; image < SalleLivreeEnEssai.IMAGES_PAR_TEMPS; image++)
                {
                    Assert.That(JouerJusquA(ouverture, () => true), Is.True);
                    Assert.That(Salle.VaguesParties, Is.EqualTo(0), "la première vague entre pendant l'essai : le compte est trop court pour lui");
                    Assert.That(Salle.EntreesAllumees, Has.Member(entree), "l'entrée ne reste pas allumée pendant le compte");
                    var points = Salle.EntreesAllumees.Select(e => e.position).ToList();
                    var fautes = Fautes(points, largeur, hauteur, out _, out _, out int sous);
                    Assert.That(fautes, Is.Empty, Ecran(largeur, hauteur) + ", au temps " + essai.Maintenant.ToString("0.###") + " :\n" + string.Join("\n", fautes));
                    cachees += sous;
                }
                Assert.That(cachees, Is.GreaterThanOrEqualTo(SalleLivreeEnEssai.IMAGES_PAR_TEMPS), Ecran(largeur, hauteur) + ", l'entrée " + entree.name + " ne passe pas sous la jauge à chaque image : le test ne prouve rien");
            }
        }

        // ------------------------------- la salle livrée, depuis le cercle

        // Rouge d'abord : pendant le compte, les deux entrées de la première vague sont allumées ; celle que l'écran ne
        // montre pas depuis le cercle (le nord-ouest, hors du bord gauche) a son repère, du bon côté, aux quatre
        // résolutions, comme celle qui passe sous l'interface ; celle qui se voit n'en a pas.
        [Test]
        public void LesEntreesAllumeesQuiNeSeVoientPasOntLeurRepereAuxQuatreResolutions()
        {
            long ouverture = Lancer();
            Assert.That(Salle.EntreesAllumees.Count > 0 || JouerJusquA(ouverture, () => Salle.EntreesAllumees.Count > 0), Is.True, "aucune entrée ne s'allume avant la première vague");
            Assert.That(Salle.VaguesParties, Is.EqualTo(0));
            var points = Salle.PointsAReperer.Select(p => p.position).ToList();
            Assert.That(points, Has.Count.EqualTo(2), "les deux entrées de la première vague ne sont pas à repérer");
            foreach (var (largeur, hauteur) in RESOLUTIONS)
            {
                var fautes = Fautes(points, largeur, hauteur, out int horsDeLEcran, out _, out int sousLInterface);
                Assert.That(fautes, Is.Empty, Ecran(largeur, hauteur) + " :\n" + string.Join("\n", fautes));
                Assert.That(horsDeLEcran + sousLInterface, Is.GreaterThan(0), Ecran(largeur, hauteur) + ", toutes les entrées allumées se voient : le test ne prouve pas leurs repères");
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
                    var fautes = Fautes(points, largeur, hauteur, out int hors, out int vus, out int sous);
                    Assert.That(fautes, Is.Empty, Ecran(largeur, hauteur) + ", au temps " + essai.Maintenant.ToString("0.###") + " :\n" + string.Join("\n", fautes));
                    horsDeLEcran[r] += hors + sous;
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
            Assert.That(Fautes(new List<Vector3>(), 1600, 900, out int hors, out int vus, out int sous), Is.Empty);
            Assert.That(sous, Is.EqualTo(0));
            Assert.That(FautesDeLEchantillon(hors, vus), Is.Not.Empty, "un relevé sans point prouve les repères");
            Assert.That(Reperes.Montres, Is.Empty, "des repères sans point");
        }

        // Un ennemi tombé n'a plus de repère, même hors de l'écran. Il est frappé à la première image où toute sa vague est
        // sortie de la neige : avant, il ne se touche pas.
        [Test]
        public void UnEnnemiTombeNAPasDeRepere()
        {
            long ouverture = Lancer();
            Assert.That(JouerJusquA(ouverture, () => Salle.VaguesParties > 0), Is.True);
            Assert.That(Salle.Ennemis.Count == 0 || Salle.Ennemis.All(e => !e.SortDuSol) || JouerJusquA(ouverture, () => Salle.Ennemis.All(e => !e.SortDuSol)), Is.True, "la première vague ne sort pas de la neige");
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
