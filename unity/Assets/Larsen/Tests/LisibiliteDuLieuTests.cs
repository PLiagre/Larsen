using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Lieu = Larsen.AmbianceDeLArene.Lieu;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La lisibilité mesurée sur l'image rendue (`LisibiliteDuLieu`) :
    //   - sur des images forgées, dont les luminances et les masques sont connus : le contraste d'une zone et d'un corps est
    //     celui qu'on calcule à la main ; une zone sans pixel n'a pas de contraste (-1) et sa faute la nomme ; un pixel de
    //     décor sur une silhouette, un pixel de la famille du danger hors d'une zone, un contraste sous son minimum et un
    //     échantillon vide ou sans un décor attendu sont vus ;
    //   - sur la première scène (`SurLaScene`), chaque décor du lieu est mesuré tel que le joueur le voit.
    public class LisibiliteDuLieuTests
    {
        const int LARGEUR = 60, HAUTEUR = 40;
        const double TOLERANCE = 1e-9;
        static readonly Color32 NEIGE = new Color32(60, 70, 95, 255);
        static readonly Color32 ZONE = new Color32(80, 230, 140, 255);
        static readonly Color32 CORPS = new Color32(200, 180, 150, 255);

        static readonly CibleALire[] CIBLES =
        {
            new CibleALire { nom = "contact", genre = GenreDeCible.Zone },
            new CibleALire { nom = "héros", genre = GenreDeCible.Corps },
        };

        // Une image toute de sol, une zone carrée de 12 × 12 pixels (code de la première cible) et un corps de 8 × 14
        // (code de la seconde), loin l'un de l'autre et des bords ; les silhouettes sont les cibles seules.
        static ImageDuLieu ImageForgee()
        {
            int n = LARGEUR * HAUTEUR;
            var image = new ImageDuLieu { largeur = LARGEUR, hauteur = HAUTEUR, eclairee = new Color32[n], visibles = new int[n], silhouettes = new int[n] };
            for (int i = 0; i < n; i++)
            {
                image.eclairee[i] = NEIGE;
                image.visibles[i] = LisibiliteDuLieu.SOL;
                image.silhouettes[i] = LisibiliteDuLieu.RIEN;
            }
            Remplir(image, 10, 14, 12, 12, LisibiliteDuLieu.PREMIERE_CIBLE, ZONE);
            Remplir(image, 40, 13, 8, 14, LisibiliteDuLieu.PREMIERE_CIBLE + 1, CORPS);
            return image;
        }

        static void Remplir(ImageDuLieu image, int x0, int y0, int l, int h, int code, Color32 couleur)
        {
            for (int y = y0; y < y0 + h; y++)
                for (int x = x0; x < x0 + l; x++)
                {
                    int i = y * image.largeur + x;
                    image.visibles[i] = code;
                    image.silhouettes[i] = code;
                    image.eclairee[i] = couleur;
                }
        }

        static MesureDUnDecor Mesurer(ImageDuLieu image) => LisibiliteDuLieu.Mesurer("salle forgée", null, image, CIBLES, CouleurDuDangerTests.CouleurDuDanger());

        static List<string> Fautes(params MesureDUnDecor[] mesures) => LisibiliteDuLieu.Fautes(mesures, 3, 2, new[] { "salle forgée" });

        [Test]
        public void LaLuminanceEtLeRapportSontCeuxDeWcag()
        {
            Assert.That(LisibiliteDuLieu.Luminance(new Color32(0, 0, 0, 255)), Is.EqualTo(0).Within(TOLERANCE));
            Assert.That(LisibiliteDuLieu.Luminance(new Color32(255, 255, 255, 255)), Is.EqualTo(1).Within(TOLERANCE));
            // Un gris sRGB de 128 vaut 0,2158 en lumière linéaire.
            Assert.That(LisibiliteDuLieu.Luminance(new Color32(128, 128, 128, 255)), Is.EqualTo(0.2158605).Within(1e-6));
            Assert.That(LisibiliteDuLieu.Contraste(1, 0), Is.EqualTo(21).Within(TOLERANCE), "le blanc sur le noir ne vaut pas 21");
            Assert.That(LisibiliteDuLieu.Contraste(0.2, 0.5), Is.EqualTo(LisibiliteDuLieu.Contraste(0.5, 0.2)).Within(TOLERANCE), "le rapport dépend de l'ordre");
        }

        // Chaque code d'un masque se relit, même à 20 pas d'octet de sa couleur.
        [Test]
        public void ChaqueCodeDUnMasqueSeRelit()
        {
            for (int code = 0; code < LisibiliteDuLieu.CODES; code++)
            {
                var c = LisibiliteDuLieu.CouleurDuCode(code);
                Assert.That(LisibiliteDuLieu.CodeDeLaCouleur(c), Is.EqualTo(code), "le code " + code + " ne se relit pas");
                var bruitee = new Color32((byte)Mathf.Clamp(c.r + 20, 0, 255), (byte)Mathf.Clamp(c.g - 20, 0, 255), (byte)Mathf.Clamp(c.b + 20, 0, 255), 255);
                Assert.That(LisibiliteDuLieu.CodeDeLaCouleur(bruitee), Is.EqualTo(code), "le code " + code + " ne se relit pas à 20 pas d'octet");
            }
        }

        // Le contraste de la zone et du corps forgés est celui de leur couleur contre celle du sol, calculé à la main ; leur
        // intérieur et leur anneau ont exactement les pixels que les marges leur laissent.
        [Test]
        public void UneImageForgeeDonneLeRapportCalculeALaMain()
        {
            var mesure = Mesurer(ImageForgee());
            double sol = LisibiliteDuLieu.Luminance(NEIGE);
            var zone = mesure.cibles[0];
            var corps = mesure.cibles[1];
            Assert.That(zone.contraste, Is.EqualTo(LisibiliteDuLieu.Contraste(LisibiliteDuLieu.Luminance(ZONE), sol)).Within(TOLERANCE), "le contraste de la zone");
            Assert.That(corps.contraste, Is.EqualTo(LisibiliteDuLieu.Contraste(LisibiliteDuLieu.Luminance(CORPS), sol)).Within(TOLERANCE), "le contraste du corps");
            int m = LisibiliteDuLieu.MARGE_DE_LA_CIBLE_PX;
            Assert.That(zone.pixels, Is.EqualTo((12 - 2 * m) * (12 - 2 * m)), "l'intérieur de la zone n'a pas les pixels que la marge laisse");
            Assert.That(corps.pixels, Is.EqualTo((8 - 2 * m) * (14 - 2 * m)), "l'intérieur du corps n'a pas les pixels que la marge laisse");
            int s = LisibiliteDuLieu.MARGE_DU_SOL_PX, p = s + LisibiliteDuLieu.LARGEUR_DE_L_ANNEAU_PX;
            Assert.That(zone.pixelsDuSol, Is.EqualTo((12 + 2 * p) * (12 + 2 * p) - (12 + 2 * s) * (12 + 2 * s)), "l'anneau de la zone n'a pas les pixels de sa largeur");
            Assert.That(zone.recouverts + corps.recouverts, Is.EqualTo(0));
            Assert.That(mesure.pixelsDeLaFamille, Is.EqualTo(0), "la zone verte est comptée hors des zones");
            Assert.That(Fautes(mesure), Is.Empty, string.Join("\n", Fautes(mesure)));
        }

        // Une zone sans pixel dans l'image n'a ni pixel ni contraste, et sa faute le dit ; un corps sans sol autour de lui
        // n'a pas de contraste non plus.
        [Test]
        public void UneZoneSansPixelDonneMoinsUnEtLaFauteAucunPixelDeZone()
        {
            var image = ImageForgee();
            for (int i = 0; i < image.visibles.Length; i++)
                if (image.visibles[i] == LisibiliteDuLieu.PREMIERE_CIBLE)
                {
                    image.visibles[i] = LisibiliteDuLieu.SOL;
                    image.silhouettes[i] = LisibiliteDuLieu.RIEN;
                    image.eclairee[i] = NEIGE;
                }
            var mesure = Mesurer(image);
            Assert.That(mesure.cibles[0].pixels, Is.EqualTo(0));
            Assert.That(mesure.cibles[0].contraste, Is.EqualTo(-1), "une zone absente a un contraste");
            Assert.That(Fautes(mesure), Has.Some.Contains("aucun pixel de la zone « contact »"), string.Join("\n", Fautes(mesure)));

            var sansSol = ImageForgee();
            for (int i = 0; i < sansSol.visibles.Length; i++)
                if (sansSol.visibles[i] == LisibiliteDuLieu.SOL) sansSol.visibles[i] = LisibiliteDuLieu.RIEN;
            var mesureSansSol = Mesurer(sansSol);
            Assert.That(mesureSansSol.cibles[1].contraste, Is.EqualTo(-1), "un corps sans sol autour de lui a un contraste");
            Assert.That(Fautes(mesureSansSol), Has.Some.Contains("aucun pixel de sol autour de « héros »"));
        }

        // Rouge d'abord : un corps aussi sombre que le sol, des pixels de décor sur la silhouette du corps et un pixel vert
        // loin de la zone sont vus, chacun par sa faute ; sans contraste jugé, seul le contraste n'est plus une faute.
        [Test]
        public void UnCorpsTerneUnDecorDevantEtUnPixelVertSontVus()
        {
            var image = ImageForgee();
            for (int i = 0; i < image.visibles.Length; i++)
                if (image.visibles[i] == LisibiliteDuLieu.PREMIERE_CIBLE + 1) image.eclairee[i] = new Color32(70, 80, 105, 255);
            // Un décor couvre trois colonnes du corps : sa silhouette reste, ce qui se voit est le décor.
            for (int y = 13; y < 27; y++)
                for (int x = 40; x < 43; x++)
                    image.visibles[y * LARGEUR + x] = LisibiliteDuLieu.DECOR;
            image.eclairee[3 * LARGEUR + 55] = CouleurDuDangerTests.UneCouleurDeLaFamille();

            var mesure = Mesurer(image);
            var fautes = Fautes(mesure);
            Assert.That(mesure.cibles[1].recouverts, Is.EqualTo(3 * 14));
            Assert.That(mesure.pixelsDeLaFamille, Is.EqualTo(1));
            Assert.That(fautes, Has.Some.Contains("« héros » a un contraste de"), string.Join("\n", fautes));
            Assert.That(fautes, Has.Some.Contains("42 pixel(s) de décor recouvrent « héros »"), string.Join("\n", fautes));
            Assert.That(fautes, Has.Some.Contains("1 pixel(s) hors des zones sont de la famille du danger"), string.Join("\n", fautes));

            mesure.contrasteJuge = false;
            var sansContraste = Fautes(mesure);
            Assert.That(sansContraste, Has.None.Contains("contraste de"), "un contraste non jugé est une faute");
            Assert.That(sansContraste, Has.Count.EqualTo(2), string.Join("\n", sansContraste));
        }

        // Un échantillon vide échoue ; un échantillon où manque un décor attendu le nomme ; un décor sans zone ou sans corps
        // ne prouve rien ; un minimum qui n'est pas un rapport est une faute.
        [Test]
        public void UnEchantillonSansSalleEchoue()
        {
            Assert.That(LisibiliteDuLieu.Fautes(new MesureDUnDecor[0], 3, 2, new[] { "serie-1-salle-1" }), Has.Some.Contains("aucun décor mesuré"));
            Assert.That(LisibiliteDuLieu.Fautes(null, 3, 2, null), Has.Some.Contains("aucun décor mesuré"));
            var mesure = Mesurer(ImageForgee());
            Assert.That(LisibiliteDuLieu.Fautes(new[] { mesure }, 3, 2, new[] { "salle forgée", "halte" }), Has.Some.Contains("le décor « halte » n'a pas été mesuré"));
            var vide = new MesureDUnDecor { decor = "salle forgée" };
            var fautes = LisibiliteDuLieu.Fautes(new[] { vide }, 3, 2, null);
            Assert.That(fautes, Has.Some.Contains("aucune zone posée"));
            Assert.That(fautes, Has.Some.Contains("aucun corps posé"));
            Assert.That(LisibiliteDuLieu.Fautes(new[] { mesure }, 1, 2, null), Has.Some.Contains("contraste minimal du danger"));
            Assert.That(LisibiliteDuLieu.Fautes(new[] { mesure }, 3, float.NaN, null), Has.Some.Contains("contraste minimal des corps"));
        }

        // Chaque décor du lieu, sur la première scène, tel que le joueur le voit :
        //   - le décor de la salle posé par le poseur de la scène, l'ambiance de son lieu figée au plafond du battement (le
        //     boss à chacune de ses teintes de section), la neige appliquée et simulée d'une chute entière ;
        //   - le héros de la scène sur son squelette, et un ennemi de chaque type que les douze fichiers de la run font
        //     entrer, fabriqué par le catalogue de la salle, sur son squelette, à mi-annonce de son coup, avec sa zone. Les
        //     ennemis se placent autour du héros, sur le sol, dans l'image, leurs zones sans se toucher ni toucher un corps ;
        //   - la caméra du jeu à son écart au héros, en 1600 × 900. Le héros au centre du sol, avec tous les types, le
        //     contraste de chaque zone et de chaque corps est jugé, avec le recouvrement par le décor et la famille du danger ;
        //     aux quatre coins, où la caméra voit peu de sol, un type à la fois, sa zone pouvant couvrir le héros et déborder
        //     d'un mètre sur les bords, ces deux derniers seulement.
        // La scène que le lanceur des tests tient ouverte est éteinte le temps de la mesure : sa lumière n'est pas celle du jeu.
        // Rouge d'abord : un tertre forgé haut entre la caméra et le héros, un feu forgé vert et une neige forgée opaque sont
        // vus, chacun par sa faute.
        public class SurLaScene
        {
            const string NOM_DU_HEROS = "héros";
            const string CENTRE = "centre";
            // Ce que les zones et les corps laissent entre eux, et le rayon que la place d'un ennemi laisse au héros.
            const float ECART_M = 0.3f;
            const float RAYON_DU_HEROS_M = 0.8f;
            const float ECART_DES_CORPS_M = 2.5f;
            // Dans un coin, le sol vu est petit : une zone peut y déborder du sol de cette distance, sur les bords.
            const float DEBORD_DANS_UN_COIN_M = 1f;
            // Ce qu'un point visé laisse au bord de l'image.
            const float MARGE_DE_L_IMAGE = 0.05f;
            // L'ennemi décide son coup vers un point à cette part de sa portée (ou de celle de son éveil, si elle est plus
            // courte) : il frappe sans approcher.
            const float PART_DE_LA_PORTEE = 0.8f;
            // Le temps du morceau où les ennemis décident.
            const double TEMPS_DE_LA_DECISION = 8.5;
            // Les places d'un ennemi essayées autour du héros : à ces distances, dans ces directions, frappant dans ces
            // directions.
            const float DISTANCE_MIN_M = 2.5f, DISTANCE_MAX_M = 9f, PAS_DE_DISTANCE_M = 0.5f;
            const int DIRECTIONS = 48;
            // Le tertre forgé : haut, entre la caméra et le héros, à cette distance de lui.
            const float HAUTEUR_DU_TERTRE_FORGE_M = 6f;
            const float TERTRE_DEVANT_LE_HEROS_M = 2.5f;
            // La neige forgée : opaque, dense et large.
            const float DENSITE_OPAQUE = 4000f;
            const float TAILLE_OPAQUE_M = 0.6f;

            sealed class SourcePosee : ISourceAudio
            {
                public double TempsDsp { get; set; }
                public int Frequence => 48000;
            }

            sealed class SortieMuette : ISortieDuMorceau
            {
                public long Position => 0;
                public bool Joue => false;
                public void Programmer(AudioClip clip, double depart) { }
                public void Arreter() { }
            }

            // Un cercle du plan du sol : de quoi juger qu'une zone, un corps ou le héros n'en touche pas un autre.
            struct Rond
            {
                public Vector2 c;
                public float r;
            }

            // La première scène ouverte, prête à mesurer : le poseur, l'ambiance, la neige, le héros et sa caméra, le morceau
            // démarré sur une horloge posée à la main, les types d'ennemis de la run.
            sealed class Banc : IDisposable
            {
                public readonly Scene scene;
                readonly Scene activeDAvant;
                public readonly PoseurDuDecor poseur;
                public readonly AmbianceDeLArene ambiance;
                public readonly NeigeQuiTombe neige;
                public readonly ControleDuHeros heros;
                readonly GestesDuHeros gestes;
                readonly HorlogeDuMorceau horloge;
                readonly ControleDeLaSalle salle;
                public readonly Camera camera;
                readonly Vector3 ecart;
                public readonly Bounds sol;
                readonly Renderer[] rendusDuSol;
                readonly SourcePosee source = new SourcePosee();
                readonly float hauteurDuHeros;
                readonly List<ControleDeLEnnemi> ennemis = new List<ControleDeLEnnemi>();
                readonly List<Object> eteintes = new List<Object>();
                public readonly ReglagesDeLEnnemi[] types;
                public readonly Color danger = CouleurDuDangerTests.CouleurDuDanger();

                public Banc()
                {
                    var chemin = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).FirstOrDefault();
                    Assert.That(chemin, Is.Not.Null, "aucune scène au build");
                    if (SceneManager.GetSceneByPath(chemin).isLoaded) Assert.Inconclusive("la scène " + chemin + " est ouverte dans l'éditeur : le test y poserait le décor");
                    activeDAvant = SceneManager.GetActiveScene();
                    scene = EditorSceneManager.OpenScene(chemin, OpenSceneMode.Additive);
                    // La lumière ambiante, la brume et le fond sont ceux de la scène active : la scène du jeu l'est le temps
                    // de la mesure.
                    SceneManager.SetActiveScene(scene);
                    // Les autres scènes ouvertes (celle du lanceur des tests porte sa propre lumière) n'éclairent ni ne se
                    // voient le temps de la mesure : seule la scène du jeu et ce que le test y pose sont dans l'image.
                    for (int i = 0; i < SceneManager.sceneCount; i++)
                    {
                        var autre = SceneManager.GetSceneAt(i);
                        if (autre == scene || !autre.isLoaded) continue;
                        foreach (var racine in autre.GetRootGameObjects())
                        {
                            eteintes.AddRange(racine.GetComponentsInChildren<Light>().Where(l => l.enabled));
                            eteintes.AddRange(racine.GetComponentsInChildren<Renderer>().Where(r => r.enabled).Select(r => (Object)r));
                        }
                    }
                    foreach (var objet in eteintes) Allumer(objet, false);
                    try
                    {
                        Preparer(out poseur, out ambiance, out neige, out heros, out gestes, out horloge, out salle, out camera, out ecart, out hauteurDuHeros,
                            out rendusDuSol, out sol, out types);
                    }
                    catch
                    {
                        Fermer();
                        throw;
                    }
                }

                void Preparer(out PoseurDuDecor poseur, out AmbianceDeLArene ambiance, out NeigeQuiTombe neige, out ControleDuHeros heros, out GestesDuHeros gestes,
                    out HorlogeDuMorceau horloge, out ControleDeLaSalle salle, out Camera camera, out Vector3 ecart, out float hauteurDuHeros,
                    out Renderer[] rendusDuSol, out Bounds sol, out ReglagesDeLEnnemi[] types)
                {
                    poseur = Unique<PoseurDuDecor>();
                    ambiance = Unique<AmbianceDeLArene>();
                    neige = Unique<NeigeQuiTombe>();
                    heros = Unique<ControleDuHeros>();
                    gestes = Unique<GestesDuHeros>();
                    horloge = Unique<HorlogeDuMorceau>();
                    salle = Unique<ControleDeLaSalle>();
                    var suiveuse = Unique<CameraDuHeros>();
                    Assert.That(suiveuse.heros, Is.SameAs(heros), "la caméra ne suit pas le héros de la scène");
                    camera = suiveuse.GetComponent<Camera>();
                    ecart = camera.transform.position - heros.transform.position;
                    hauteurDuHeros = heros.transform.position.y;
                    Assert.That(ambiance.decorDesSalles, Is.SameAs(poseur), "l'ambiance ne fait pas luire les feux du poseur de la scène");

                    var racineDuSol = scene.GetRootGameObjects().FirstOrDefault(o => o.name == "Sol");
                    Assert.That(racineDuSol, Is.Not.Null, "la scène n'a pas de « Sol »");
                    rendusDuSol = racineDuSol.GetComponentsInChildren<Renderer>(true);
                    Assert.That(rendusDuSol, Is.Not.Empty, "le sol n'a aucun rendu");
                    sol = rendusDuSol[0].bounds;

                    Assert.That(salle.catalogue, Is.Not.Null, "la salle de la scène n'a pas de catalogue des ennemis");
                    var noms = MesureDeLaCadence.SallesDeLaRun().SelectMany(s => s.Vagues).SelectMany(v => v.Ennemis).Select(e => e.Type).Distinct().OrderBy(t => t, StringComparer.Ordinal).ToList();
                    Assert.That(noms, Is.Not.Empty, "les salles de la run ne font entrer aucun ennemi : la mesure ne prouve rien");
                    var catalogue = salle.catalogue;
                    types = noms.Select(t =>
                    {
                        var r = catalogue.Trouver(t);
                        Assert.That(r, Is.Not.Null, "le catalogue ne connaît pas le type « " + t + " » de la run");
                        return r;
                    }).OrderByDescending(r => r.formeDeLaZone == FormeDeLaZone.Couloir ? float.MaxValue : r.rayonDeLaZone).ToArray();

                    horloge.FabriqueDesSorties = (rang, audio) => new SortieMuette();
                    horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
                    source.TempsDsp = 10;
                    Assert.That(horloge.Demarrer(source), Is.True, "le morceau de la scène ne démarre pas");

                    Assert.That(neige.Appliquer(), Is.True, "la neige livrée ne s'allume pas");
                    Simuler(neige);
                    camera.aspect = (float)Capture.LARGEUR / Capture.HAUTEUR;
                }

                public static void Simuler(NeigeQuiTombe neige) => neige.Systeme.Simulate(neige.reglages.DureeDeChute, true, true);

                T Unique<T>() where T : Component
                {
                    var trouves = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<T>(true)).ToArray();
                    Assert.That(trouves, Has.Length.EqualTo(1), "la scène n'a pas un seul " + typeof(T).Name);
                    return trouves[0];
                }

                double DureeDUnTemps => 60.0 / horloge.Horloge.Carte.Tempo;

                void PoserLeTemps(double temps) => source.TempsDsp = horloge.Depart + temps * DureeDUnTemps;

                void PlacerLeHeros(Vector2 ou)
                {
                    heros.Placer(new Vector3(ou.x, hauteurDuHeros, ou.y));
                    Physics.SyncTransforms();
                }

                // Les places du héros : le centre du sol, puis ses quatre coins.
                public (string nom, Vector2 ou)[] Places() => new[]
                {
                    (CENTRE, new Vector2(sol.center.x, sol.center.z)),
                    ("coin sud-ouest", new Vector2(sol.min.x, sol.min.z)),
                    ("coin nord-ouest", new Vector2(sol.min.x, sol.max.z)),
                    ("coin sud-est", new Vector2(sol.max.x, sol.min.z)),
                    ("coin nord-est", new Vector2(sol.max.x, sol.max.z)),
                };

                // Le héros en `ou`, la caméra à son écart, et un ennemi de chacun de `lesTypes` autour de lui, à mi-annonce : les
                // cibles de la photo, dans l'ordre de leurs codes. Les ennemis d'avant sont retirés.
                public List<CibleALire> PoserLesCibles(Vector2 ou, IEnumerable<ReglagesDeLEnnemi> lesTypes, bool zonesLoinDuHeros)
                {
                    RetirerLesEnnemis();
                    PlacerLeHeros(ou);
                    camera.transform.position = heros.transform.position + ecart;

                    var places = new List<(ReglagesDeLEnnemi r, Vector2 corps, Vector2 sens)>();
                    var occupes = zonesLoinDuHeros ? new List<Rond> { new Rond { c = ou, r = RAYON_DU_HEROS_M } } : new List<Rond>();
                    var corps = new List<Rond> { new Rond { c = ou, r = RAYON_DU_HEROS_M } };
                    foreach (var r in lesTypes)
                    {
                        var refus = new Dictionary<string, int>();
                        var place = Placer(r, ou, occupes, corps, zonesLoinDuHeros, refus);
                        Assert.That(place.HasValue, Is.True, "aucune place autour du héros en " + ou + " pour un ennemi « " + r.type + " » et sa zone, sur le sol et dans l'image ; places refusées : "
                            + string.Join(", ", refus.Select(x => x.Key + " " + x.Value)));
                        var (centre, sens) = place.Value;
                        places.Add((r, centre, sens));
                        occupes.AddRange(Ronds(r, centre, sens));
                        occupes.Add(new Rond { c = centre, r = r.rayonDuCorps });
                        corps.Add(new Rond { c = centre, r = r.rayonDuCorps });
                    }

                    // Chaque ennemi décide son coup vers un point devant lui, le héros posé là le temps de sa décision.
                    PoserLeTemps(TEMPS_DE_LA_DECISION);
                    foreach (var (r, centre, sens) in places)
                    {
                        float portee = PART_DE_LA_PORTEE * Mathf.Min(r.porteeDeDeclenchement, r.porteeDEveil);
                        PlacerLeHeros(centre + sens * portee);
                        var ennemi = salle.catalogue.Fabriquer(r, new Vector3(centre.x, sol.max.y, centre.y), heros, horloge, new Vector3(sens.x, 0, sens.y));
                        ennemis.Add(ennemi);
                        ennemi.Avancer(0);
                        Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "l'ennemi « " + r.type + " » ne décide pas son coup");
                    }
                    // Puis chacun est mené au milieu de son annonce : sa zone et son corps en gardent la pose.
                    foreach (var ennemi in ennemis)
                    {
                        PoserLeTemps(ennemi.Automate.Attaque.Debut + ennemi.reglages.tempsDAnnonce / 2.0);
                        ennemi.Avancer(0);
                        Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "l'ennemi « " + ennemi.reglages.type + " » n'annonce plus à mi-annonce");
                        ennemi.Zone.Actualiser();
                        Assert.That(ennemi.Zone.Visible, Is.True, "la zone de « " + ennemi.reglages.type + " » ne se voit pas à mi-annonce");
                        var gestesDeLEnnemi = ennemi.GetComponent<GestesDeLEnnemi>();
                        gestesDeLEnnemi.Actualiser(0);
                        Assert.That(gestesDeLEnnemi.CorpsPose, Is.Not.Null, "l'ennemi « " + ennemi.reglages.type + " » n'est pas sur son squelette");
                    }
                    PlacerLeHeros(ou);
                    gestes.Actualiser(0);
                    Assert.That(gestes.CorpsPose, Is.Not.Null, "le héros n'est pas sur son squelette");

                    var cibles = new List<CibleALire> { new CibleALire { nom = NOM_DU_HEROS, genre = GenreDeCible.Corps, rendus = Rendus(gestes.CorpsPose) } };
                    foreach (var ennemi in ennemis)
                    {
                        string type = ennemi.reglages.type;
                        cibles.Add(new CibleALire { nom = type, genre = GenreDeCible.Corps, rendus = Rendus(ennemi.GetComponent<GestesDeLEnnemi>().CorpsPose) });
                        var zone = ennemi.Zone;
                        cibles.Add(new CibleALire
                        {
                            nom = "de " + type,
                            genre = GenreDeCible.Zone,
                            rendus = new Renderer[] { zone.RenduDuContour, zone.RenduDuRemplissage, zone.RenduDuTrait }.Where(x => x != null && x.enabled).ToArray(),
                        });
                    }
                    return cibles;
                }

                static Renderer[] Rendus(GameObject objet) =>
                    objet.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy && (r is MeshRenderer || r is SkinnedMeshRenderer)).ToArray();

                // La première place essayée d'un ennemi de réglages `r` autour du héros en `ou` : son corps et sa zone sur le
                // sol, loin du héros, des autres corps et des autres zones, son corps et le centre (ou le départ) de sa zone dans l'image ;
                // nulle s'il n'y en a aucune ; `refus` compte les places refusées, par raison.
                (Vector2 corps, Vector2 sens)? Placer(ReglagesDeLEnnemi r, Vector2 ou, List<Rond> occupes, List<Rond> corps, bool zonesLoinDuHeros, Dictionary<string, int> refus)
                {
                    bool Refuser(string pourquoi)
                    {
                        refus[pourquoi] = refus.TryGetValue(pourquoi, out int n) ? n + 1 : 1;
                        return true;
                    }
                    for (float distance = DISTANCE_MIN_M; distance <= DISTANCE_MAX_M; distance += PAS_DE_DISTANCE_M)
                        for (int a = 0; a < DIRECTIONS; a++)
                        {
                            var ici = ou + Direction(a) * distance;
                            if (!SurLeSol(new Rond { c = ici, r = r.rayonDuCorps }) && Refuser("corps hors du sol")) continue;
                            if (corps.Any(c => Vector2.Distance(c.c, ici) < ECART_DES_CORPS_M) && Refuser("corps trop près d'un autre")) continue;
                            if (occupes.Any(o => Touche(o, new Rond { c = ici, r = r.rayonDuCorps })) && Refuser("corps dans une zone")) continue;
                            if (!DansLImage(ici, r.hauteurDuCorps / 2) && Refuser("corps hors de l'image")) continue;
                            for (int b = 0; b < DIRECTIONS; b++)
                            {
                                var sens = Direction(b);
                                var ronds = Ronds(r, ici, sens);
                                if (!ronds.All(z => SurLeSol(z, zonesLoinDuHeros ? 0 : DEBORD_DANS_UN_COIN_M)) && Refuser("zone hors du sol")) continue;
                                if (ronds.Any(z => occupes.Any(o => Touche(o, z)) || corps.Skip(zonesLoinDuHeros ? 0 : 1).Any(c => Touche(c, z))) && Refuser("zone sur une autre ou sur un corps")) continue;
                                if (!DansLImage(ronds[0].c, 0) && Refuser("zone hors de l'image")) continue;
                                return (ici, sens);
                            }
                        }
                    return null;
                }

                static Vector2 Direction(int i)
                {
                    float angle = i * Mathf.PI * 2 / DIRECTIONS;
                    return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                }

                // La zone d'un coup de réglages `r`, frappé de `ici` vers `sens`, en cercles : un disque, ou un couloir en
                // cercles de sa demi-largeur, espacés d'un quart de sa largeur.
                static List<Rond> Ronds(ReglagesDeLEnnemi r, Vector2 ici, Vector2 sens)
                {
                    var centre = ici + sens * r.avanceeDeLaZone;
                    if (r.formeDeLaZone != FormeDeLaZone.Couloir) return new List<Rond> { new Rond { c = centre, r = r.rayonDeLaZone } };
                    float demi = r.largeurDeLaZone / 2;
                    var ronds = new List<Rond>();
                    for (float s = 0; s <= r.longueurDeLaZone; s += demi / 2) ronds.Add(new Rond { c = centre + sens * s, r = demi });
                    return ronds;
                }

                static bool Touche(Rond a, Rond b) => Vector2.Distance(a.c, b.c) < a.r + b.r + ECART_M;

                // Le cercle est sur le sol, à `debord` près.
                bool SurLeSol(Rond o, float debord = 0) =>
                    o.c.x - o.r >= sol.min.x - debord && o.c.x + o.r <= sol.max.x + debord && o.c.y - o.r >= sol.min.z - debord && o.c.y + o.r <= sol.max.z + debord;

                bool DansLImage(Vector2 ou, float hauteur)
                {
                    var v = camera.WorldToViewportPoint(new Vector3(ou.x, sol.max.y + hauteur, ou.y));
                    return v.z > 0 && v.x >= MARGE_DE_L_IMAGE && v.x <= 1 - MARGE_DE_L_IMAGE && v.y >= MARGE_DE_L_IMAGE && v.y <= 1 - MARGE_DE_L_IMAGE;
                }

                // Les ambiances sous lesquelles un décor se mesure : son lieu au plafond du battement, et au boss chacune de
                // ses teintes de section.
                public (Lieu lieu, int section)[] Ambiances(string decor)
                {
                    if (decor == DecorDesSalles.BOSS) return Enumerable.Range(0, ambiance.reglages.teintesDesSections.Length).Select(i => (Lieu.Boss, i)).ToArray();
                    return new[] { (decor == DecorDesSalles.HALTE ? Lieu.Halte : Lieu.Salle, -1) };
                }

                // Pose le décor `decor`, fige l'ambiance au plafond du battement et mesure ce que voit la caméra.
                public MesureDUnDecor Mesurer(string decor, Lieu lieu, int section, string place, bool contrasteJuge, IList<CibleALire> cibles)
                {
                    if (poseur.SalleEnCours != decor || poseur.Racine == null)
                        Assert.That(poseur.Poser(decor), Is.True, "le décor de « " + decor + " » ne se pose pas");
                    ambiance.Figer(lieu, section, ambiance.reglages.amplitudeMaximale);
                    var rendusDuDecor = poseur.Racine.GetComponentsInChildren<Renderer>(true);
                    var mesure = LisibiliteDuLieu.Mesurer(decor, place, camera, rendusDuSol, rendusDuDecor, cibles, danger);
                    mesure.contrasteJuge = contrasteJuge;
                    return mesure;
                }

                void RetirerLesEnnemis()
                {
                    foreach (var ennemi in ennemis)
                    {
                        if (ennemi == null) continue;
                        var gestesDeLEnnemi = ennemi.GetComponent<GestesDeLEnnemi>();
                        if (gestesDeLEnnemi != null) gestesDeLEnnemi.Liberer();
                        if (ennemi.Zone != null) Object.DestroyImmediate(ennemi.Zone.gameObject);
                        Object.DestroyImmediate(ennemi.gameObject);
                    }
                    ennemis.Clear();
                }

                public void Dispose()
                {
                    RetirerLesEnnemis();
                    if (gestes != null) gestes.Liberer();
                    Fermer();
                }

                static void Allumer(Object objet, bool allume)
                {
                    if (objet is Behaviour comportement && comportement != null) comportement.enabled = allume;
                    else if (objet is Renderer rendu && rendu != null) rendu.enabled = allume;
                }

                void Fermer()
                {
                    foreach (var objet in eteintes) Allumer(objet, true);
                    if (activeDAvant.IsValid() && activeDAvant.isLoaded) SceneManager.SetActiveScene(activeDAvant);
                    EditorSceneManager.CloseScene(scene, true);
                }
            }

            static List<string> Fautes(IEnumerable<MesureDUnDecor> mesures, ReglagesDeLAmbiance r, IEnumerable<string> attendus) =>
                LisibiliteDuLieu.Fautes(mesures, r.contrasteMinimalDuDanger, r.contrasteMinimalDesCorps, attendus);

            // Chaque décor de la donnée (les douze salles de la run, le départ, la halte et le boss) tient la règle : au centre,
            // sous chaque ambiance de son lieu, le contraste de chaque zone et de chaque corps ; aux quatre coins, aucun pixel
            // de décor sur une cible et aucun pixel de la famille du danger hors des zones.
            [Test]
            public void ChaqueDecorDuLieuSeLitDUnCoupDOeil()
            {
                var mesures = new List<MesureDUnDecor>();
                ReglagesDeLAmbiance reglages;
                using (var banc = new Banc())
                {
                    reglages = banc.ambiance.reglages;
                    Assert.That(reglages, Is.SameAs(ReglagesDeLAmbianceTests.ReglagesLivres()), "l'ambiance de la scène n'a pas les réglages livrés");
                    Assert.That(banc.poseur.decor, Is.SameAs(DecorDesSallesTests.DecorLivre()), "le poseur de la scène n'a pas le décor livré");
                    var decors = banc.poseur.decor.salles.Select(s => s.salle).ToList();
                    foreach (var (place, ou) in banc.Places())
                    {
                        // Au centre, tous les types ensemble, sous chaque ambiance ; dans un coin, où le sol vu est petit, un type
                        // à la fois, sous la première ambiance de chaque décor.
                        bool auCentre = place == CENTRE;
                        var groupes = auCentre ? new[] { banc.types } : banc.types.Select(t => new[] { t }).ToArray();
                        foreach (var groupe in groupes)
                        {
                            var cibles = banc.PoserLesCibles(ou, groupe, auCentre);
                            string ici = auCentre ? place : place + ", " + groupe[0].type;
                            foreach (string decor in decors)
                                foreach (var (lieu, section) in banc.Ambiances(decor))
                                {
                                    if (!auCentre && section > 0) continue;
                                    string nom = section >= 0 ? ici + ", teinte " + section : ici;
                                    mesures.Add(banc.Mesurer(decor, lieu, section, nom, auCentre, cibles));
                                }
                        }
                    }
                }
                var attendus = DecorDesSallesTests.FichiersDesSalles().Concat(DecorDesSalles.SALLES_HORS_DE_LA_RUN).ToList();
                var fautes = Fautes(mesures, reglages, attendus);
                TestContext.WriteLine(string.Join("\n", mesures.Select(LisibiliteDuLieu.Ligne)));
                Assert.That(fautes, Is.Empty, "un décor du lieu gêne la lecture :\n" + string.Join("\n", fautes)
                    + "\n\nles mesures :\n" + string.Join("\n", mesures.Select(LisibiliteDuLieu.Ligne)));
            }

            // Rouge d'abord : un tertre forgé haut entre la caméra et le héros recouvre le héros, et c'est vu.
            [Test]
            public void UnTertreForgeDevantLeHerosEstVu()
            {
                var forge = Object.Instantiate(DecorDesSallesTests.DecorLivre());
                try
                {
                    forge.GabaritDe(FormesDuDecor.CLE_TERTRE).hauteur = HAUTEUR_DU_TERTRE_FORGE_M;
                    using (var banc = new Banc())
                    {
                        banc.poseur.decor = forge;
                        var ou = banc.Places()[0].ou;
                        var cibles = banc.PoserLesCibles(ou, banc.types, true);
                        var versLaCamera = banc.camera.transform.position - banc.heros.transform.position;
                        var aPlat = new Vector2(versLaCamera.x, versLaCamera.z).normalized;
                        var pivot = banc.poseur.salle.transform.position;
                        var tertre = ou + aPlat * TERTRE_DEVANT_LE_HEROS_M;
                        forge.salles = forge.salles.Concat(new[]
                        {
                            new DecorDUneSalle
                            {
                                salle = "tertre devant le héros",
                                places = new[] { new PlaceDuDecor { cle = FormesDuDecor.CLE_TERTRE, x = tertre.x - pivot.x, z = tertre.y - pivot.z, angle = 0, taille = 1 } },
                            },
                        }).ToArray();
                        var mesure = banc.Mesurer("tertre devant le héros", Lieu.Salle, -1, CENTRE, true, cibles);
                        var fautes = Fautes(new[] { mesure }, banc.ambiance.reglages, null);
                        Assert.That(fautes, Has.Some.Contains("de décor recouvrent « " + NOM_DU_HEROS + " »"), "un tertre haut devant le héros n'est pas vu :\n" + string.Join("\n", fautes));
                    }
                }
                finally
                {
                    Object.DestroyImmediate(forge);
                }
            }

            // Rouge d'abord : un feu forgé vert, sa matière et sa lumière de la couleur du danger, posé près du héros, met des
            // pixels de la famille du danger hors des zones, et c'est vu.
            [Test]
            public void UnFeuForgeVertEstVu()
            {
                var forge = Object.Instantiate(DecorDesSallesTests.DecorLivre());
                var gabarit = forge.GabaritDe(FormesDuDecor.CLE_FEU);
                var verte = Object.Instantiate(gabarit.matiere);
                ReglagesDeLAmbiance ambianceVerte = null;
                try
                {
                    var vert = CouleurDuDangerTests.UneCouleurDeLaFamille();
                    verte.SetColor("_BaseColor", vert);
                    if (verte.HasProperty("_EmissionColor")) verte.SetColor("_EmissionColor", vert);
                    gabarit.matiere = verte;
                    using (var banc = new Banc())
                    {
                        banc.poseur.decor = forge;
                        // La lueur des feux vient de l'ambiance : elle est forgée verte, la lumière des feux avec elle.
                        ambianceVerte = Object.Instantiate(banc.ambiance.reglages);
                        ambianceVerte.salle.lueurDuDecor = vert;
                        banc.ambiance.reglages = ambianceVerte;
                        var ou = banc.Places()[0].ou;
                        var cibles = banc.PoserLesCibles(ou, banc.types, true);
                        var pivot = banc.poseur.salle.transform.position;
                        var versLaCamera = banc.camera.transform.position - banc.heros.transform.position;
                        var aPlat = new Vector2(versLaCamera.x, versLaCamera.z).normalized;
                        // Le feu se tient de l'autre côté du héros que la caméra, à côté de lui.
                        var feu = ou - aPlat * 1.5f + new Vector2(aPlat.y, -aPlat.x) * 1.5f;
                        forge.salles = forge.salles.Concat(new[]
                        {
                            new DecorDUneSalle
                            {
                                salle = "feu vert",
                                places = new[] { new PlaceDuDecor { cle = FormesDuDecor.CLE_FEU, x = feu.x - pivot.x, z = feu.y - pivot.z, angle = 0, taille = 1 } },
                            },
                        }).ToArray();
                        var mesure = banc.Mesurer("feu vert", Lieu.Salle, -1, CENTRE, true, cibles);
                        var fautes = Fautes(new[] { mesure }, banc.ambiance.reglages, null);
                        Assert.That(fautes, Has.Some.Contains("famille du danger"), "un feu vert n'est pas vu :\n" + string.Join("\n", fautes));
                    }
                }
                finally
                {
                    Object.DestroyImmediate(forge);
                    Object.DestroyImmediate(verte);
                    if (ambianceVerte != null) Object.DestroyImmediate(ambianceVerte);
                }
            }

            // Rouge d'abord : une neige forgée opaque, dense et large, plafonds levés sur une copie des réglages, noie le
            // contraste des zones et des corps, et c'est vu.
            [Test]
            public void UneNeigeForgeeOpaqueEstVue()
            {
                var opaque = Object.Instantiate(AssetDatabase.LoadAssetAtPath<ReglagesDeLaNeige>(NeigeQuiTombeTests.CHEMIN_DES_REGLAGES));
                try
                {
                    opaque.densiteMaximale = opaque.densite = DENSITE_OPAQUE;
                    opaque.tailleMaximale = opaque.taille = TAILLE_OPAQUE_M;
                    opaque.opaciteMaximale = opaque.opacite = 1;
                    Assert.That(opaque.Fautes(), Is.Empty, "la neige forgée est refusée : l'essai ne prouve rien\n" + string.Join("\n", opaque.Fautes()));
                    using (var banc = new Banc())
                    {
                        banc.neige.reglages = opaque;
                        Assert.That(banc.neige.Appliquer(), Is.True);
                        Banc.Simuler(banc.neige);
                        string decor = DecorDesSallesTests.FichiersDesSalles()[0];
                        var cibles = banc.PoserLesCibles(banc.Places()[0].ou, banc.types, true);
                        var mesure = banc.Mesurer(decor, Lieu.Salle, -1, CENTRE, true, cibles);
                        var fautes = Fautes(new[] { mesure }, banc.ambiance.reglages, null);
                        Assert.That(fautes, Has.Some.Contains("a un contraste de"), "une neige opaque n'est pas vue :\n" + string.Join("\n", fautes)
                            + "\n" + LisibiliteDuLieu.Ligne(mesure));
                    }
                }
                finally
                {
                    Object.DestroyImmediate(opaque);
                }
            }
        }
    }
}
