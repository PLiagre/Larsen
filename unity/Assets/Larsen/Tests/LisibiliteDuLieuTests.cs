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
    //     échantillon vide ou sans un décor attendu sont vus ; l'écart de clarté du sol sur le champ est celui qu'on calcule à
    //     la main, et jugé, un écart sous son minimum, un sol de la clarté du champ et une image sans champ sont vus ;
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

        // Un corps se juge contre le minimum des corps et contre sa zone : sur l'image forgée, le corps clair tient sous la zone
        // verte. Forgés, un corps sous le minimum, un corps qui se voit autant ou mieux que sa zone, un corps ou une zone non
        // mesurés sont vus, chacun par sa faute.
        [Test]
        public void UnCorpsSeJugeContreLeMinimumEtContreSaZone()
        {
            var forgee = Mesurer(ImageForgee());
            Assert.That(LisibiliteDuLieu.FautesDuCorpsSousSaZone(forgee, "héros", "contact", 2), Is.Empty, string.Join("\n", LisibiliteDuLieu.FautesDuCorpsSousSaZone(forgee, "héros", "contact", 2)));

            MesureDUnDecor Forger(double corps, double zone) => new MesureDUnDecor
            {
                decor = "salle forgée",
                cibles = new List<MesureDUneCible>
                {
                    new MesureDUneCible { nom = "contact", genre = GenreDeCible.Corps, contraste = corps },
                    new MesureDUneCible { nom = "de contact", genre = GenreDeCible.Zone, contraste = zone },
                },
            };
            List<string> Juger(MesureDUnDecor m) => LisibiliteDuLieu.FautesDuCorpsSousSaZone(m, "contact", "de contact", 2);

            Assert.That(Juger(Forger(2.5, 4)), Is.Empty);
            Assert.That(Juger(Forger(2, 4)), Is.Empty, "un corps au minimum est refusé");
            var sombre = Juger(Forger(1.2, 4));
            Assert.That(sombre, Has.Count.EqualTo(1).And.Some.Contains("« contact » a un contraste de 1.20 sur le sol, sous 2.00"), string.Join("\n", sombre));
            var autant = Juger(Forger(4, 4));
            Assert.That(autant, Has.Count.EqualTo(1).And.Some.Contains("pas sous celui de sa zone"), string.Join("\n", autant));
            Assert.That(Juger(Forger(4.5, 4)), Has.Count.EqualTo(1).And.Some.Contains("pas sous celui de sa zone"));
            Assert.That(Juger(Forger(-1, 4)), Has.Count.EqualTo(1).And.Some.Contains("le corps « contact » n'est pas mesuré"));
            Assert.That(Juger(Forger(2.5, -1)), Has.Count.EqualTo(1).And.Some.Contains("la zone « de contact » n'est pas mesurée"));
            Assert.That(LisibiliteDuLieu.FautesDuCorpsSousSaZone(Forger(2.5, 4), "archer", "de contact", 2), Has.Some.Contains("le corps « archer » n'est pas mesuré"));
            Assert.That(LisibiliteDuLieu.FautesDuCorpsSousSaZone(null, "contact", "de contact", 2), Has.Count.EqualTo(1));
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

        static readonly Color32 OR = new Color32(255, 204, 89, 255);

        // La zone forgée, une bande de six colonnes de son intérieur tirée vers l'or de la part `part` : peu, la zone mêlée
        // par-dessus des traces ; beaucoup, des traces mêlées par-dessus la zone.
        static ImageDuLieu SousUneBandeDOr(float part)
        {
            var image = ImageForgee();
            for (int y = 14; y < 26; y++)
                for (int x = 13; x < 19; x++)
                    image.eclairee[y * LARGEUR + x] = Color32.Lerp(ZONE, OR, part);
            return image;
        }

        // La zone sous des traces garde sa teinte quand elle passe par-dessus elles, et la perd quand elles passent par-dessus
        // elle, même si son contraste tient : la mesure des pixels sous les traces le voit. Sans pixel changé, elle ne prouve
        // rien.
        [Test]
        public void LaZoneSousLesTracesGardeSaTeinteSeulementQuandElleLesRecouvre()
        {
            var sans = ImageForgee();
            var danger = CouleurDuDangerTests.CouleurDuDanger();
            double sol = Mesurer(sans).cibles[0].luminanceDuSol;
            int code = LisibiliteDuLieu.PREMIERE_CIBLE;

            var recouvertes = LisibiliteDuLieu.SousLesTraces(SousUneBandeDOr(0.15f), sans.eclairee, code, sol, danger);
            int m = LisibiliteDuLieu.MARGE_DE_LA_CIBLE_PX;
            Assert.That(recouvertes.pixels, Is.EqualTo(6 * (12 - 2 * m)), "les pixels changés de l'intérieur de la zone ne sont pas ceux de la bande");
            Assert.That(LisibiliteDuLieu.FautesSousLesTraces(recouvertes, 3), Is.Empty, string.Join("\n", LisibiliteDuLieu.FautesSousLesTraces(recouvertes, 3)));

            var recouvrantes = LisibiliteDuLieu.SousLesTraces(SousUneBandeDOr(0.6f), sans.eclairee, code, sol, danger);
            Assert.That(recouvrantes.contraste, Is.GreaterThanOrEqualTo(3), "la bande d'or éteint le contraste : l'essai ne montre pas ce que le contraste ne voit pas");
            Assert.That(LisibiliteDuLieu.FautesSousLesTraces(recouvrantes, 3), Has.Some.Contains("teinte du danger"), "des traces par-dessus la zone ne sont pas vues");

            var rien = LisibiliteDuLieu.SousLesTraces(ImageForgee(), sans.eclairee, code, sol, danger);
            Assert.That(LisibiliteDuLieu.FautesSousLesTraces(rien, 3), Has.Some.Contains("ne prouve rien"), "une mesure sans trace passe");
        }

        static readonly Color32 NEIGE_DU_CHAMP = new Color32(108, 122, 153, 255);

        // L'image forgée, ses huit lignes du haut faites de champ de neige de la couleur `champ`, loin des cibles.
        static ImageDuLieu AvecUnChamp(Color32 champ)
        {
            var image = ImageForgee();
            for (int y = HAUTEUR - 8; y < HAUTEUR; y++)
                for (int x = 0; x < LARGEUR; x++)
                {
                    int i = y * LARGEUR + x;
                    image.visibles[i] = LisibiliteDuLieu.CHAMP;
                    image.eclairee[i] = champ;
                }
            return image;
        }

        // Rouge d'abord : l'écart de clarté du sol sur le champ est le rapport de leurs luminances, calculé à la main ; le champ
        // compte les pixels à plus de la marge de sa frontière. Jugé, un écart sous son minimum est vu, un sol de la clarté du
        // champ aussi, et une image sans champ n'a pas d'écart et sa faute le dit ; non jugé, aucun n'est une faute.
        [Test]
        public void LEcartDeClarteDuSolSurLeChampSeCalculeALaMain()
        {
            var mesure = Mesurer(AvecUnChamp(NEIGE_DU_CHAMP));
            double attendu = LisibiliteDuLieu.Contraste(LisibiliteDuLieu.Luminance(NEIGE_DU_CHAMP), LisibiliteDuLieu.Luminance(NEIGE));
            Assert.That(attendu, Is.GreaterThan(1.2), "le champ forgé n'est pas plus clair que le sol : l'essai ne prouve rien");
            Assert.That(mesure.contrasteDuSol, Is.EqualTo(attendu).Within(TOLERANCE), "l'écart de clarté du sol");
            Assert.That(mesure.luminanceDuChamp, Is.EqualTo(LisibiliteDuLieu.Luminance(NEIGE_DU_CHAMP)).Within(TOLERANCE));
            Assert.That(mesure.luminanceDuSolDeLaSalle, Is.EqualTo(LisibiliteDuLieu.Luminance(NEIGE)).Within(TOLERANCE));
            Assert.That(mesure.pixelsDuChamp, Is.EqualTo((8 - LisibiliteDuLieu.MARGE_DU_SOL_PX) * LARGEUR), "le champ n'a pas les pixels que la marge lui laisse");
            Assert.That(Fautes(mesure), Is.Empty, "un écart non jugé est une faute :\n" + string.Join("\n", Fautes(mesure)));
            Assert.That(LisibiliteDuLieu.Ligne(mesure), Does.Contain("sol sur le champ"), "la ligne du relevé ne dit pas l'écart de clarté du sol");

            mesure.contrasteDuSolMinimal = (float)attendu - 0.01f;
            Assert.That(Fautes(mesure), Is.Empty, "un écart au-dessus de son minimum est une faute :\n" + string.Join("\n", Fautes(mesure)));
            mesure.contrasteDuSolMinimal = (float)attendu + 0.01f;
            Assert.That(Fautes(mesure), Has.Some.Contains("écart de clarté de"), "un écart sous son minimum n'est pas vu");

            var deLaClarteDuChamp = Mesurer(AvecUnChamp(NEIGE));
            Assert.That(deLaClarteDuChamp.contrasteDuSol, Is.EqualTo(1).Within(TOLERANCE));
            deLaClarteDuChamp.contrasteDuSolMinimal = 1.25f;
            Assert.That(Fautes(deLaClarteDuChamp), Has.Some.Contains("écart de clarté de 1.00"), "un sol de la clarté du champ n'est pas vu");

            var sansChamp = Mesurer(ImageForgee());
            Assert.That(sansChamp.contrasteDuSol, Is.EqualTo(-1), "une image sans champ a un écart de clarté");
            sansChamp.contrasteDuSolMinimal = 1.25f;
            Assert.That(Fautes(sansChamp), Has.Some.Contains("l'écart de clarté du sol n'est pas mesuré"), "une image sans champ passe le jugement de l'écart");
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
        // Au centre, les murets d'une salle à enclos sont du décor : aucun ne recouvre une cible. Rouge d'abord : un tertre
        // forgé haut entre la caméra et le héros, un muret sud forgé haut devant le héros, un feu forgé vert et une neige
        // forgée opaque sont vus, chacun par sa faute.
        public class SurLaScene
        {
            const string NOM_DU_HEROS = CiblesDuLieu.NOM_DU_HEROS;
            const string CENTRE = "centre";
            const string NOM_DU_CHAMP = "Champ de neige";
            // Dans un coin, le sol vu est petit : une zone peut y déborder du sol de cette distance, sur les bords.
            const float DEBORD_DANS_UN_COIN_M = 1f;
            // Le temps du morceau où les ennemis décident.
            const double TEMPS_DE_LA_DECISION = 8.5;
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
                readonly CatalogueDesEnnemis catalogueDAvant;
                public readonly Camera camera;
                readonly Vector3 ecart;
                public readonly Bounds sol;
                readonly Renderer[] rendusDuSol;
                public readonly Renderer[] rendusDuChamp;
                readonly SourcePosee source = new SourcePosee();
                readonly float hauteurDuHeros;
                CiblesDuLieu poses;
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
                        catalogueDAvant = salle.catalogue;
                        var racineDuChamp = scene.GetRootGameObjects().FirstOrDefault(o => o.name == NOM_DU_CHAMP);
                        Assert.That(racineDuChamp, Is.Not.Null, "la scène n'a pas de « " + NOM_DU_CHAMP + " »");
                        rendusDuChamp = racineDuChamp.GetComponentsInChildren<Renderer>(true);
                        Assert.That(rendusDuChamp, Is.Not.Empty, "le champ de neige n'a aucun rendu");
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
                    types = CiblesDuLieu.TypesDeLaRun(salle.catalogue);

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

                // Le catalogue des ennemis dont la salle de la scène fabrique les cibles ; le livré est rendu à la fermeture.
                public CatalogueDesEnnemis Catalogue
                {
                    get => salle.catalogue;
                    set => salle.catalogue = value;
                }

                void PoserLeTemps(double temps) => source.TempsDsp = horloge.Depart + temps * DureeDUnTemps;

                // Les places du héros : le centre du sol, puis ses quatre coins.
                public (string nom, Vector2 ou)[] Places() => new[]
                {
                    (CENTRE, new Vector2(sol.center.x, sol.center.z)),
                    ("coin sud-ouest", new Vector2(sol.min.x, sol.min.z)),
                    ("coin nord-ouest", new Vector2(sol.min.x, sol.max.z)),
                    ("coin sud-est", new Vector2(sol.max.x, sol.min.z)),
                    ("coin nord-est", new Vector2(sol.max.x, sol.max.z)),
                };

                // Le héros en `ou`, la caméra à son écart, et un ennemi de chacun de `lesTypes` autour de lui, à mi-annonce
                // (`CiblesDuLieu`) : les cibles de la photo, dans l'ordre de leurs codes. Les ennemis d'avant sont retirés. Dans
                // un coin, où la caméra voit peu de sol, une zone peut couvrir le héros et déborder d'un mètre sur les bords.
                public List<CibleALire> PoserLesCibles(Vector2 ou, IEnumerable<ReglagesDeLEnnemi> lesTypes, bool zonesLoinDuHeros)
                {
                    RetirerLesEnnemis();
                    heros.Placer(new Vector3(ou.x, hauteurDuHeros, ou.y));
                    Physics.SyncTransforms();
                    camera.transform.position = heros.transform.position + ecart;
                    var lieu = new CiblesDuLieu.Lieu
                    {
                        heros = heros,
                        gestes = gestes,
                        horloge = horloge,
                        catalogue = salle.catalogue,
                        camera = camera,
                        sol = sol,
                        hauteurDuHeros = hauteurDuHeros,
                        poserLeTemps = PoserLeTemps,
                    };
                    poses = CiblesDuLieu.Poser(lieu, ou, lesTypes, zonesLoinDuHeros, zonesLoinDuHeros ? 0 : DEBORD_DANS_UN_COIN_M, TEMPS_DE_LA_DECISION);
                    return poses.Cibles;
                }
                // Les ambiances sous lesquelles un décor se mesure : son lieu au plafond du battement, et au boss chacune de
                // ses teintes de section.
                public (Lieu lieu, int section)[] Ambiances(string decor)
                {
                    if (decor == DecorDesSalles.BOSS) return Enumerable.Range(0, ambiance.reglages.teintesDesSections.Length).Select(i => (Lieu.Boss, i)).ToArray();
                    return new[] { (decor == DecorDesSalles.HALTE ? Lieu.Halte : Lieu.Salle, -1) };
                }

                // Les rendus du décor que la mesure juge : ceux des places et, quand `avecLesMurets`, ceux des murets d'un
                // enclos posé. Aux coins, le héros se tient sur le bord et une zone peut déborder dessus : les murets y sont
                // ce que le bord était, rien de lisible, et leur géométrie se juge à part (`DecorDesSallesSurLaSceneTests` :
                // du côté de la caméra, un muret ne sort pas de la boîte du corps qu'il habille).
                Renderer[] RendusDuDecor(bool avecLesMurets)
                {
                    var rendus = poseur.Racine.GetComponentsInChildren<Renderer>(true).ToList();
                    if (avecLesMurets && poseur.RacineDesMurets != null) rendus.AddRange(poseur.RacineDesMurets.GetComponentsInChildren<Renderer>(true));
                    return rendus.ToArray();
                }

                // Pose le décor `decor`, fige l'ambiance au plafond du battement et mesure ce que voit la caméra. Quand le
                // contraste est jugé (au centre), les murets d'un enclos sont du décor qui ne doit recouvrir aucune cible, et
                // son sol doit tenir `contrasteDuSol` sur le champ.
                public MesureDUnDecor Mesurer(string decor, Lieu lieu, int section, string place, bool contrasteJuge, IList<CibleALire> cibles) =>
                    Mesurer(decor, lieu, section, place, contrasteJuge, cibles, ambiance.reglages.amplitudeMaximale);

                // La même mesure, l'ambiance figée au battement `battement` : 0 au creux, `amplitudeMaximale` au sommet.
                public MesureDUnDecor Mesurer(string decor, Lieu lieu, int section, string place, bool contrasteJuge, IList<CibleALire> cibles, float battement)
                {
                    if (poseur.SalleEnCours != decor || poseur.Racine == null)
                        Assert.That(poseur.Poser(decor), Is.True, "le décor de « " + decor + " » ne se pose pas");
                    ambiance.Figer(lieu, section, battement);
                    var rendusDuDecor = RendusDuDecor(contrasteJuge);
                    var mesure = LisibiliteDuLieu.Mesurer(decor, place, camera, rendusDuSol, rendusDuDecor, cibles, danger, rendusDuChamp);
                    mesure.contrasteJuge = contrasteJuge;
                    if (contrasteJuge && poseur.EnclosPose != null) mesure.contrasteDuSolMinimal = poseur.decor.contrasteDuSol;
                    return mesure;
                }

                // Pose le décor `decor` sous l'ambiance de sa salle et photographie ce que voit la caméra, les rendus de
                // `seulementSurLaPhoto` dans la photo seule ; rend la photo et sa mesure.
                public (ImageDuLieu image, MesureDUnDecor mesure) Photographier(string decor, string place, IList<CibleALire> cibles, IEnumerable<Renderer> seulementSurLaPhoto)
                {
                    if (poseur.SalleEnCours != decor || poseur.Racine == null)
                        Assert.That(poseur.Poser(decor), Is.True, "le décor de « " + decor + " » ne se pose pas");
                    ambiance.Figer(Lieu.Salle, -1, ambiance.reglages.amplitudeMaximale);
                    var rendusDuDecor = RendusDuDecor(true);
                    var image = LisibiliteDuLieu.Photographier(camera, rendusDuSol, rendusDuDecor, cibles, Capture.LARGEUR, Capture.HAUTEUR, seulementSurLaPhoto, rendusDuChamp);
                    return (image, LisibiliteDuLieu.Mesurer(decor, place, image, cibles, danger));
                }

                // Mène l'horloge audio au temps de la frappe de l'ennemi `ennemi` : sa zone est pleine, son coup pas encore résolu.
                public void AuTempsDeLaFrappe(ControleDeLEnnemi ennemi)
                {
                    PoserLeTemps(ennemi.Automate.Attaque.Frappe);
                    ennemi.Avancer(0);
                    if (ennemi.Zone != null) ennemi.Zone.Actualiser();
                }

                void RetirerLesEnnemis()
                {
                    poses?.Retirer();
                    poses = null;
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
                    if (salle != null && catalogueDAvant != null) salle.catalogue = catalogueDAvant;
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
                // La salle du départ a un enclos : son sol est jugé sur le champ, au centre.
                string depart = DecorDesSallesTests.DecorLivre().salleDuDepart;
                var deLEnclos = mesures.Where(m => m.decor == depart && m.contrasteDuSolMinimal > 0).ToList();
                Assert.That(deLEnclos, Is.Not.Empty, "l'écart de clarté du sol de la salle du départ n'est pas jugé");
                Assert.That(mesures.Where(m => m.decor != depart && m.contrasteDuSolMinimal > 0), Is.Empty, "l'écart de clarté est jugé dans une salle sans enclos");
                var fautes = Fautes(mesures, reglages, attendus);
                TestContext.WriteLine(string.Join("\n", mesures.Select(LisibiliteDuLieu.Ligne)));
                Assert.That(fautes, Is.Empty, "un décor du lieu gêne la lecture :\n" + string.Join("\n", fautes)
                    + "\n\nles mesures :\n" + string.Join("\n", mesures.Select(LisibiliteDuLieu.Ligne)));
            }

            // Rouge d'abord : la salle du départ, au centre, sous son ambiance figée au plafond du battement : son sol tient
            // `contrasteDuSol` sur le champ de neige ; le même sol forgé dans la matière du champ, de sa clarté, est vu.
            [Test]
            public void UnSolDEnclosDeLaClarteDuChampEstVu()
            {
                using (var banc = new Banc())
                {
                    var decor = banc.poseur.decor;
                    string depart = decor.salleDuDepart;
                    var (place, ou) = banc.Places()[0];
                    Assert.That(place, Is.EqualTo(CENTRE));
                    var cibles = banc.PoserLesCibles(ou, banc.types, true);
                    var juste = banc.Mesurer(depart, Lieu.Salle, -1, place, true, cibles);
                    Assert.That(juste.contrasteDuSolMinimal, Is.EqualTo(decor.contrasteDuSol), "l'écart de clarté du sol de la salle du départ n'est pas jugé");
                    TestContext.WriteLine(LisibiliteDuLieu.Ligne(juste));
                    Assert.That(juste.contrasteDuSol, Is.GreaterThanOrEqualTo(decor.contrasteDuSol), "le sol de l'enclos livré ne se distingue pas du champ : " + LisibiliteDuLieu.Ligne(juste));

                    Assert.That(banc.poseur.sol, Is.Not.Null, "le poseur de la scène n'a pas de sol");
                    banc.poseur.sol.sharedMaterial = banc.rendusDuChamp[0].sharedMaterial;
                    var forge = banc.Mesurer(depart, Lieu.Salle, -1, place, true, cibles);
                    var fautes = Fautes(new[] { forge }, banc.ambiance.reglages, new[] { depart });
                    Assert.That(fautes, Has.Some.Contains("écart de clarté de"), "un sol de la clarté du champ passe :\n" + string.Join("\n", fautes) + "\n" + LisibiliteDuLieu.Ligne(forge));
                }
            }

            const string CONTACT = "contact";

            // Le pillard, au centre de la salle du départ, mesuré au creux et au sommet du battement, décor et feux posés, avec
            // les cibles de la run : une mesure par battement.
            static List<(string battement, MesureDUnDecor mesure)> MesurerLePillard(Banc banc)
            {
                string depart = banc.poseur.decor.salleDuDepart;
                var (place, ou) = banc.Places()[0];
                Assert.That(place, Is.EqualTo(CENTRE));
                Assert.That(banc.types.Select(t => t.type), Does.Contain(CONTACT), "la run ne fait pas entrer de pillard : le test ne prouve rien");
                var cibles = banc.PoserLesCibles(ou, banc.types, true);
                var mesures = new List<(string, MesureDUnDecor)>();
                foreach (var (battement, valeur) in new[] { ("au creux", 0f), ("au sommet", banc.ambiance.reglages.amplitudeMaximale) })
                    mesures.Add((battement, banc.Mesurer(depart, Lieu.Salle, -1, place + ", " + battement, true, cibles, valeur)));
                return mesures;
            }

            static string LigneDuPillard(MesureDUnDecor m, string battement)
            {
                var corps = m.cibles.FirstOrDefault(c => c.nom == CONTACT && c.genre == GenreDeCible.Corps);
                var zone = m.cibles.FirstOrDefault(c => c.nom == "de " + CONTACT && c.genre == GenreDeCible.Zone);
                return battement + " : pillard " + (corps != null ? corps.contraste.ToString("0.00") + " (luminance " + corps.luminance.ToString("0.000") + " sur " + corps.luminanceDuSol.ToString("0.000") + ")" : "absent")
                    + ", sa zone " + (zone != null ? zone.contraste.ToString("0.00") : "absente");
            }

            // Rouge d'abord : au centre de la salle du départ, au creux comme au sommet du battement, le pillard de Meshy,
            // éclairci comme les réglages des modèles le livrent, a avec le sol au moins `contrasteMinimalDesCorps`, et reste
            // sous le contraste de sa zone, qui se voit mieux que lui. Le même pillard, monté par une copie en mémoire du
            // catalogue dont les réglages des modèles mettent la part du contact à 0, sur sa texture livrée, est vu sous le
            // minimum, au creux comme au sommet. Le journal du test dit les contrastes du corps et de sa zone.
            [Test]
            public void LePillardEclairciSeDetacheDeLaNeigeSansPasserDevantSaZone()
            {
                using (var banc = new Banc())
                {
                    float minimum = banc.ambiance.reglages.contrasteMinimalDesCorps;
                    var livre = banc.Catalogue;
                    Assert.That(livre.modeles, Is.Not.Null, "le catalogue de la salle n'a pas les réglages des modèles");
                    var duContact = livre.modeles.DuType(CONTACT);
                    Assert.That(duContact, Is.Not.Null, "les réglages des modèles ne disent rien du contact");
                    Assert.That(duContact.dossier, Is.EqualTo(GestesDesEnnemisTests.NOM_DU_PILLARD_DE_MESHY), "le contact ne porte pas le pillard de Meshy : le test ne prouve rien");
                    Assert.That(duContact.partDEclaircissement, Is.GreaterThan(0), "le pillard livré n'est pas éclairci");

                    var eclairci = MesurerLePillard(banc);
                    TestContext.WriteLine("part livrée " + duContact.partDEclaircissement + ", ton " + duContact.tonDEclaircissement);
                    foreach (var (battement, m) in eclairci) TestContext.WriteLine(LigneDuPillard(m, battement));
                    var fautes = eclairci.SelectMany(e => LisibiliteDuLieu.FautesDuCorpsSousSaZone(e.mesure, CONTACT, "de " + CONTACT, minimum)).ToList();
                    Assert.That(fautes, Is.Empty, "le pillard livré ne se lit pas sur la neige :\n" + string.Join("\n", fautes));

                    var modeles = Object.Instantiate(livre.modeles);
                    var catalogue = Object.Instantiate(livre);
                    try
                    {
                        modeles.DuType(CONTACT).partDEclaircissement = 0;
                        catalogue.modeles = modeles;
                        banc.Catalogue = catalogue;
                        var sombre = MesurerLePillard(banc);
                        TestContext.WriteLine("part 0, la texture livrée seule :");
                        foreach (var (battement, m) in sombre) TestContext.WriteLine(LigneDuPillard(m, battement));
                        foreach (var (battement, m) in sombre)
                            Assert.That(LisibiliteDuLieu.FautesDuCorpsSousSaZone(m, CONTACT, "de " + CONTACT, minimum), Has.Some.Contains("« " + CONTACT + " » a un contraste de").And.Some.Contains("sur le sol, sous"),
                                "le pillard sans éclaircissement passe " + battement + " : le contrôle ne prouve rien");
                    }
                    finally
                    {
                        banc.Catalogue = livre;
                        Object.DestroyImmediate(catalogue);
                        Object.DestroyImmediate(modeles);
                    }
                }
            }

            // La zone pleine d'un pillard, sous la traînée de lame et les éclats du premier coup à la fin de sa fenêtre, au plus
            // fort, dans la première salle de la donnée : son contraste tient le seuil de l'ambiance, et ses pixels sous les
            // traces gardent leur contraste et la teinte du danger. Rouge d'abord : la matière des traces passée après celle du
            // danger (une copie à la file 3010), les mêmes pixels perdent la teinte du danger, et c'est vu.
            [Test]
            public void LaZoneDUnPillardSousLaTraineeEtLesEclatsResteLisible()
            {
                var danger = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DU_DANGER);
                Assert.That(danger, Is.Not.Null, "la matière du danger n'est pas à " + CHEMIN_DU_DANGER);
                using (var banc = new Banc())
                {
                    var reglages = banc.ambiance.reglages;
                    var pillard = banc.types.FirstOrDefault(t => t.type == "contact");
                    Assert.That(pillard, Is.Not.Null, "la run ne fait pas entrer de pillard : le test ne prouve rien");
                    var (place, ou) = banc.Places()[0];
                    var cibles = banc.PoserLesCibles(ou, new[] { pillard }, true);
                    int rang = cibles.FindIndex(c => c.genre == GenreDeCible.Zone);
                    Assert.That(rang, Is.GreaterThanOrEqualTo(0), "le pillard posé n'a pas de zone à lire");
                    int code = LisibiliteDuLieu.PREMIERE_CIBLE + rang;
                    var ennemi = Object.FindObjectsByType<ControleDeLEnnemi>(FindObjectsSortMode.None).Single(e => e.gameObject.scene == banc.scene);
                    banc.AuTempsDeLaFrappe(ennemi);
                    Assert.That(ennemi.Automate.PartRemplie, Is.EqualTo(1).Within(1e-3f), "la zone du pillard n'est pas pleine");

                    // Le héros, à un coup du pillard, frappe vers lui : à la fin de la fenêtre du premier coup, la traînée est
                    // au plus long, sa pointe à sa plus forte opacité sur la zone, et les éclats viennent de partir.
                    var heros = banc.heros;
                    var vers = ennemi.transform.position - heros.transform.position;
                    vers.y = 0;
                    heros.Placer(ennemi.transform.position - vers.normalized * (heros.reglages.suiteDeLAttaque[0].portee * 0.7f) + Vector3.up * (heros.transform.position.y - ennemi.transform.position.y));
                    Physics.SyncTransforms();
                    // Les ennemis posés pour la photo ont leur contrôle éteint (`CiblesDuLieu`) : le coup ne toucherait pas une
                    // cible éteinte. Il se rallume le temps du coup, puis s'éteint de nouveau pour la photo.
                    ennemi.enabled = true;
                    Assert.That(heros.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z)), Is.True, "l'attaque est refusée");
                    const float pas = 1f / 240;
                    for (int i = 0; i < 2000 && !(heros.Automate.Etat == EtatDuHeros.Coup && heros.Automate.TempsDansLEtat >= heros.Automate.AttaqueEnCours.coup * FIN_DE_LA_FENETRE); i++)
                        heros.Avancer(pas);
                    ennemi.enabled = false;
                    Assert.That(heros.CoupsPortes, Is.GreaterThan(0), "le coup ne touche pas le pillard : le test ne prouve rien");
                    var traces = heros.Traces;
                    traces.Dessiner();
                    Assert.That(traces.RubanVisible && traces.EclatsDessines > 0, Is.True, "la traînée et les éclats ne se voient pas : le test ne prouve rien");
                    var rendus = new Renderer[] { traces.RenduDuRuban, traces.RenduDesEclats };

                    string decor = banc.poseur.decor.salles[0].salle;
                    var (avec, mesure) = banc.Photographier(decor, place, cibles, rendus);
                    foreach (var r in rendus) r.enabled = false;
                    var (sans, _) = banc.Photographier(decor, place, cibles, rendus);
                    foreach (var r in rendus) r.enabled = true;
                    var zone = mesure.cibles[rang];
                    var sous = LisibiliteDuLieu.SousLesTraces(avec, sans.eclairee, code, zone.luminanceDuSol, banc.danger);
                    TestContext.WriteLine(LisibiliteDuLieu.Ligne(mesure) + "\nsous les traces : " + sous.pixels + " px, contraste " + sous.contraste + ", écart de teinte " + sous.ecartDeTeinte + ", hors de la teinte " + sous.horsDeLaTeinte + " px");
                    // La zone seule est jugée : pleine, elle entoure le corps du pillard, qui n'a plus de sol autour de lui
                    // pour mesurer son propre contraste ; celui des corps a sa mesure, « ChaqueDecorDuLieuSeLitDUnCoupDOeil ».
                    var fautes = LisibiliteDuLieu.FautesSousLesTraces(sous, reglages.contrasteMinimalDuDanger);
                    if (zone.pixels == 0) fautes.Add("aucun pixel de la zone du pillard dans l'image");
                    else if (!(zone.contraste >= reglages.contrasteMinimalDuDanger)) fautes.Add("la zone du pillard a un contraste de " + zone.contraste + " sur le sol, sous " + reglages.contrasteMinimalDuDanger);
                    if (zone.recouverts > 0) fautes.Add(zone.recouverts + " pixel(s) de décor recouvrent la zone du pillard");
                    if (mesure.pixelsDeLaFamille > 0) fautes.Add(mesure.pixelsDeLaFamille + " pixel(s) hors des zones sont de la famille du danger : une trace se lit comme le danger");
                    // Rouge d'abord : les mêmes traces, leur matière passée après celle du danger, sur la même photo.
                    var apres = Object.Instantiate(heros.reglages.matiereDesTraces);
                    (int pixels, double contraste, double ecartDeTeinte, int horsDeLaTeinte) sousDessus;
                    try
                    {
                        apres.SetFloat("_QueueOffset", 10);
                        apres.renderQueue = danger.renderQueue + 10;
                        foreach (var r in rendus) r.sharedMaterial = apres;
                        var (dessus, _) = banc.Photographier(decor, place, cibles, rendus);
                        sousDessus = LisibiliteDuLieu.SousLesTraces(dessus, sans.eclairee, code, zone.luminanceDuSol, banc.danger);
                        TestContext.WriteLine("traces après le danger : " + sousDessus.pixels + " px, contraste " + sousDessus.contraste + ", écart de teinte " + sousDessus.ecartDeTeinte + ", hors de la teinte " + sousDessus.horsDeLaTeinte + " px");
                    }
                    finally
                    {
                        foreach (var r in rendus) r.sharedMaterial = heros.reglages.matiereDesTraces;
                        Object.DestroyImmediate(apres);
                    }
                    Assert.That(fautes, Is.Empty, "la zone du pillard ne se lit plus sous les traces :\n" + string.Join("\n", fautes));
                    Assert.That(LisibiliteDuLieu.FautesSousLesTraces(sousDessus, reglages.contrasteMinimalDuDanger), Is.Not.Empty, "des traces dessinées après le danger passent la mesure : elle ne sait pas échouer");
                }
            }

            const string CHEMIN_DU_DANGER = "Assets/Larsen/Rendu/Danger.mat";
            // La part de la fenêtre du coup où la photo se prend : la traînée y est au plus long, sa pointe au plus opaque.
            const float FIN_DE_LA_FENETRE = 0.9f;

            // Rouge d'abord : un tertre forgé haut entre la caméra et le héros recouvre le héros, et c'est vu. Il est posé sans
            // modèle au catalogue, en forme simple qui monte au haut de sa boîte, et sa hauteur rendue est mesurée avant l'image.
            [Test]
            public void UnTertreForgeDevantLeHerosEstVu()
            {
                var forge = Object.Instantiate(DecorDesSallesTests.DecorLivre());
                CatalogueDesAssetsStudio sansTertre = null;
                try
                {
                    forge.GabaritDe(FormesDuDecor.CLE_TERTRE).hauteur = HAUTEUR_DU_TERTRE_FORGE_M;
                    using (var banc = new Banc())
                    {
                        banc.poseur.decor = forge;
                        sansTertre = DecorDesSallesSurLaSceneTests.CatalogueSansModele(banc.poseur.catalogue, FormesDuDecor.CLE_TERTRE);
                        banc.poseur.catalogue = sansTertre;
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
                        Assert.That(banc.poseur.Poser("tertre devant le héros"), Is.True);
                        float haut = DecorDesSallesSurLaSceneTests.HautDeLaPlace(banc.poseur, 0, MarchandDeLaHalte.SolDe(banc.poseur.salle));
                        Assert.That(haut, Is.GreaterThanOrEqualTo(HAUTEUR_DU_TERTRE_FORGE_M - 1e-3f),
                            "le tertre forgé ne monte qu'à " + haut.ToString("0.00") + " m au lieu de " + HAUTEUR_DU_TERTRE_FORGE_M.ToString("0.00") + " m : l'essai ne prouve rien");
                        var mesure = banc.Mesurer("tertre devant le héros", Lieu.Salle, -1, CENTRE, true, cibles);
                        var fautes = Fautes(new[] { mesure }, banc.ambiance.reglages, null);
                        Assert.That(fautes, Has.Some.Contains("de décor recouvrent « " + NOM_DU_HEROS + " »"), "un tertre haut devant le héros n'est pas vu :\n" + string.Join("\n", fautes));
                    }
                }
                finally
                {
                    Object.DestroyImmediate(forge);
                    if (sansTertre != null) Object.DestroyImmediate(sansTertre);
                }
            }

            // La hauteur d'un muret forgé du sud, et la distance du héros à la face intérieure du bord sud : la caméra le voit
            // par-dessus ce bord, et un muret de cette hauteur le cache.
            const float HAUTEUR_DU_MURET_FORGE_M = 6f;
            const float HEROS_DEVANT_LE_MURET_M = 2.5f;

            // Rouge d'abord : le héros à `HEROS_DEVANT_LE_MURET_M` de la face intérieure du bord sud, du côté de la caméra. Les
            // murets livrés de la salle du départ, mesurés avec le catalogue de la scène, ne recouvrent aucun de ses pixels.
            // Le muret forgé à `HAUTEUR_DU_MURET_FORGE_M` est posé sans modèle au catalogue, en pavé qui remplit sa boîte, et sa
            // hauteur rendue est mesurée avant l'image : il recouvre alors le héros, et la mesure sur l'image le voit comme
            // du décor.
            [Test]
            public void UnMuretForgeHautDuCoteDeLaCameraEstVuSurLImage()
            {
                var forge = Object.Instantiate(DecorDesSallesTests.DecorLivre());
                CatalogueDesAssetsStudio sansMuret = null;
                try
                {
                    string depart = forge.salleDuDepart;
                    var enclos = forge.EnclosDe(depart);
                    Assert.That(enclos, Is.Not.Null, "la salle du départ n'a pas d'enclos : le test ne prouve rien");
                    using (var banc = new Banc())
                    {
                        var pivot = banc.poseur.salle.transform.position;
                        var faces = DecorDesSallesSurLaSceneTests.CorpsDesBords(banc.poseur.bords)
                            .Where(c => DecorDesSallesSurLaSceneTests.BordDuCorps(c.boite, pivot) == BordDeLEnclos.Sud).Select(c => c.boite.max.z).ToList();
                        Assert.That(faces, Is.Not.Empty, "la scène n'a pas de bord sud : le test ne prouve rien");
                        var ou = new Vector2(banc.sol.center.x, faces.Max() + HEROS_DEVANT_LE_MURET_M);
                        var cibles = banc.PoserLesCibles(ou, banc.types, true);
                        int heros = cibles.FindIndex(c => c.nom == NOM_DU_HEROS);
                        Assert.That(heros, Is.GreaterThanOrEqualTo(0), "le héros n'est pas une cible : le test ne prouve rien");

                        var livree = banc.Mesurer(depart, Lieu.Salle, -1, "devant le muret sud", true, cibles);
                        Assert.That(banc.poseur.Murets.Where(m => m.bord == BordDeLEnclos.Sud), Is.Not.Empty, "aucun muret au sud : le test ne prouve rien");
                        Assert.That(livree.cibles[heros].pixels, Is.GreaterThan(0), "le héros n'est pas dans l'image : le test ne prouve rien");
                        Assert.That(livree.cibles[heros].recouverts, Is.EqualTo(0), "un muret livré recouvre le héros : " + LisibiliteDuLieu.Ligne(livree));

                        sansMuret = DecorDesSallesSurLaSceneTests.CatalogueSansModele(banc.poseur.catalogue, FormesDuDecor.CLE_MURET);
                        banc.poseur.catalogue = sansMuret;
                        enclos.tailleSud = HAUTEUR_DU_MURET_FORGE_M / forge.GabaritDe(FormesDuDecor.CLE_MURET).hauteur;
                        banc.poseur.decor = forge;
                        Assert.That(banc.poseur.Poser(depart), Is.True);
                        float haut = DecorDesSallesSurLaSceneTests.HautDesMurets(banc.poseur, BordDeLEnclos.Sud, MarchandDeLaHalte.SolDe(banc.poseur.salle));
                        Assert.That(haut, Is.GreaterThanOrEqualTo(HAUTEUR_DU_MURET_FORGE_M - 1e-3f),
                            "le muret sud forgé ne monte qu'à " + haut.ToString("0.00") + " m au lieu de " + HAUTEUR_DU_MURET_FORGE_M.ToString("0.00") + " m : l'essai ne prouve rien");
                        var forgee = banc.Mesurer(depart, Lieu.Salle, -1, "devant le muret sud forgé", true, cibles);
                        var fautes = Fautes(new[] { forgee }, banc.ambiance.reglages, null);
                        Assert.That(fautes, Has.Some.Contains("de décor recouvrent « " + NOM_DU_HEROS + " »"), "un muret haut devant le héros n'est pas vu sur l'image :\n" + string.Join("\n", fautes));
                    }
                }
                finally
                {
                    Object.DestroyImmediate(forge);
                    if (sansMuret != null) Object.DestroyImmediate(sansMuret);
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
