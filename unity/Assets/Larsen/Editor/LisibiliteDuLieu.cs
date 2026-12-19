using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Ce que le joueur doit lire dans l'image : une zone du danger ou un corps (le héros, un ennemi).
    public enum GenreDeCible { Zone, Corps }

    // Une chose à lire : son nom, son genre et les rendus qui la dessinent.
    public sealed class CibleALire
    {
        public string nom;
        public GenreDeCible genre;
        public Renderer[] rendus;
    }

    // L'image d'un décor, prête à mesurer, toutes de `largeur` × `hauteur` pixels, la première ligne en bas :
    //   - `eclairee` : la photo telle que le joueur la voit (sRGB, neige, feux, brume et effets compris) ;
    //   - `visibles` : le code de ce qui se voit à chaque pixel, la scène entière dessinée en masques
    //     (`LisibiliteDuLieu.RIEN`, `SOL`, `DECOR`, `CHAMP`, ou `PREMIERE_CIBLE` + le rang de la cible) ;
    //   - `silhouettes` : le code de chaque pixel quand seules les cibles sont dessinées : ce que le décor pourrait cacher.
    public sealed class ImageDuLieu
    {
        public int largeur, hauteur;
        public Color32[] eclairee;
        public int[] visibles;
        public int[] silhouettes;
    }

    // La mesure d'une cible dans l'image : les pixels de son intérieur et de l'anneau de sol qui l'entoure, leur luminance
    // relative moyenne et leur contraste (-1 : non calculé, faute de pixels), et les pixels de sa silhouette qu'un décor
    // recouvre.
    public sealed class MesureDUneCible
    {
        public string nom;
        public GenreDeCible genre;
        public int pixels;
        public int pixelsDuSol;
        public double luminance = -1;
        public double luminanceDuSol = -1;
        public double contraste = -1;
        public int recouverts;
    }

    // La mesure d'un décor, à une place de ses cibles : chaque cible, les pixels hors des zones qui sont de la famille du
    // danger, et l'écart de clarté du sol de la salle sur le champ de neige : la luminance moyenne de chacun, leurs pixels
    // et leur contraste (-1 : non calculé, faute de pixels). `contrasteJuge` dit si le contraste de ses cibles compte :
    // faux, seuls leurs pixels, le recouvrement et la famille du danger sont jugés. `contrasteDuSolMinimal`, au-dessus de
    // 0, est l'écart de clarté que le sol doit tenir sur le champ (celui d'un enclos) ; à 0 ou en dessous, il n'est pas jugé.
    public sealed class MesureDUnDecor
    {
        public string decor;
        public string place;
        public bool contrasteJuge = true;
        public List<MesureDUneCible> cibles = new List<MesureDUneCible>();
        public int pixelsDeLaFamille;
        public int pixelsDuSolDeLaSalle;
        public int pixelsDuChamp;
        public double luminanceDuSolDeLaSalle = -1;
        public double luminanceDuChamp = -1;
        public double contrasteDuSol = -1;
        public float contrasteDuSolMinimal;

        public string Nom => string.IsNullOrEmpty(place) ? decor : decor + " (" + place + ")";
    }

    // La lisibilité mesurée sur l'image rendue (« La lisibilité du danger ») :
    //   - la luminance relative d'un pixel sRGB et le rapport de contraste à la manière de WCAG, (claire + 0,05) ÷ (sombre +
    //     0,05) ;
    //   - le contraste d'une cible : la luminance moyenne de son intérieur (ses pixels visibles à plus de
    //     `MARGE_DE_LA_CIBLE_PX` de son bord, pour sauter l'anticrénelage) contre celle de l'anneau de sol qui l'entoure (les
    //     pixels du sol à au plus `MARGE_DU_SOL_PX` + `LARGEUR_DE_L_ANNEAU_PX` d'elle, et à plus de `MARGE_DU_SOL_PX` de tout
    //     ce qui n'est pas du sol, pour sauter son contour, l'anticrénelage, une autre cible et le décor) ;
    //   - le recouvrement : les pixels de la silhouette d'une cible où l'image entière montre un décor ;
    //   - la famille du danger : les pixels de la photo, à plus de `MARGE_DU_SOL_PX` d'une zone, dont la couleur se lit
    //     comme le danger ;
    //   - l'écart de clarté du sol : la luminance moyenne des pixels du sol de la salle contre celle des pixels du champ de
    //     neige, chacun à plus de `MARGE_DU_SOL_PX` de ce qui n'est pas lui, au rapport de contraste ;
    //   - `Fautes` juge un échantillon de mesures contre les minimums de l'ambiance ; `FautesDuCorpsSousSaZone` juge un corps
    //     contre le minimum des corps et contre sa zone, qui doit se voir mieux que lui.
    // Les distances sont en échiquier, en pixels. La prise de vue (`Photographier`) rend la photo, puis la scène en masques :
    // chaque rendu y porte un aplat du shader `Hidden/Larsen/Masque`, sans lumière, brume, post-traitement ni anticrénelage,
    // et tout ce qui n'est ni un maillage ni une cible (la neige, les traînées, les particules) est éteint. Tout est rendu
    // tel quel à la fin, même sur une faute. Les toiles d'interface ne sont pas dans l'image : elles ont leur propre parcours.
    public static class LisibiliteDuLieu
    {
        public const string NOM_DU_SHADER = "Hidden/Larsen/Masque";
        static readonly int CODE = Shader.PropertyToID("_CodeDuMasque");
        static readonly int RECUL = Shader.PropertyToID("_Recul");

        // Les codes des masques : rien de lisible (le fond, les bords, tout maillage que l'appelant ne nomme pas), le sol, le
        // décor (les places et les murets que l'appelant y range), le champ de neige, puis une cible par code.
        public const int RIEN = 0, SOL = 1, DECOR = 2, CHAMP = 3, PREMIERE_CIBLE = 4;
        // Un code s'écrit sur trois canaux de six niveaux, espacés de 51 sur 255 : il se relit à l'arrondi près.
        const int NIVEAUX = 6;
        const int PAS = 51;
        public const int CODES = NIVEAUX * NIVEAUX * NIVEAUX;
        // Le recul des cibles vers la caméra, dans les masques : une zone posée au ras du sol passe devant lui.
        const float RECUL_DES_CIBLES = -1f;

        public const int MARGE_DE_LA_CIBLE_PX = 1;
        public const int MARGE_DU_SOL_PX = 3;
        public const int LARGEUR_DE_L_ANNEAU_PX = 6;
        // L'anticrénelage de la photo, comme celui de la capture.
        const int ANTICRENELAGE_DE_LA_PHOTO = 4;

        // Une couleur se lit comme le danger quand sa teinte est voisine de la sienne ET qu'elle est assez vive pour se
        // voir : un gris, un blanc, un vert-de-gris pâle ou un vert presque noir ne se lisent pas comme une menace, même près
        // de la teinte.
        // Environ 29° de part et d'autre de la teinte du danger.
        const float ECART_DE_TEINTE = 0.08f;
        // En dessous, la couleur est trop pâle pour porter une teinte.
        const float SATURATION_MIN = 0.45f;
        // En dessous, la couleur est trop sombre pour se lire.
        const float VALEUR_MIN = 0.25f;

        // Vrai quand `couleur` se lit comme `danger` : teinte voisine (distance circulaire), assez saturée, assez claire.
        // Une couleur d'alpha nul ne se voit pas.
        public static bool DansLaFamilleDuDanger(Color couleur, Color danger)
        {
            if (couleur.a <= 0) return false;
            Color.RGBToHSV(couleur, out float teinte, out float saturation, out float valeur);
            Color.RGBToHSV(danger, out float teinteDuDanger, out _, out _);
            float ecart = Mathf.Abs(teinte - teinteDuDanger);
            ecart = Mathf.Min(ecart, 1 - ecart);
            return ecart <= ECART_DE_TEINTE && saturation >= SATURATION_MIN && valeur >= VALEUR_MIN;
        }

        // ----- les pixels

        static readonly double[] LINEAIRE = Enumerable.Range(0, 256).Select(o =>
        {
            double c = o / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }).ToArray();

        // La luminance relative d'un pixel sRGB, de 0 (noir) à 1 (blanc).
        public static double Luminance(Color32 c) => 0.2126 * LINEAIRE[c.r] + 0.7152 * LINEAIRE[c.g] + 0.0722 * LINEAIRE[c.b];

        // Le rapport de contraste de deux luminances relatives : (la plus claire + 0,05) ÷ (la plus sombre + 0,05).
        public static double Contraste(double a, double b) => (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);

        // La couleur qui écrit `code` dans un masque, et le code qu'une couleur relue écrit.
        public static Color32 CouleurDuCode(int code) =>
            new Color32((byte)(code / (NIVEAUX * NIVEAUX) % NIVEAUX * PAS), (byte)(code / NIVEAUX % NIVEAUX * PAS), (byte)(code % NIVEAUX * PAS), 255);

        public static int CodeDeLaCouleur(Color32 c) => Niveau(c.r) * NIVEAUX * NIVEAUX + Niveau(c.g) * NIVEAUX + Niveau(c.b);

        static int Niveau(byte octet) => Mathf.Clamp(Mathf.RoundToInt(octet / (float)PAS), 0, NIVEAUX - 1);

        // La distance en échiquier de chaque pixel de la fenêtre au plus proche pixel de la fenêtre où `dedans` est vrai ;
        // `int.MaxValue / 2` s'il n'y en a aucun. Deux passes, une dans chaque sens.
        static int[] Distances(int largeur, RectInt fenetre, Func<int, bool> dedans)
        {
            int l = fenetre.width, h = fenetre.height;
            const int LOIN = int.MaxValue / 2;
            var d = new int[l * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < l; x++)
                    d[y * l + x] = dedans((fenetre.y + y) * largeur + fenetre.x + x) ? 0 : LOIN;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < l; x++)
                {
                    int i = y * l + x, v = d[i];
                    if (v == 0) continue;
                    if (x > 0) v = Math.Min(v, d[i - 1] + 1);
                    if (y > 0)
                    {
                        v = Math.Min(v, d[i - l] + 1);
                        if (x > 0) v = Math.Min(v, d[i - l - 1] + 1);
                        if (x < l - 1) v = Math.Min(v, d[i - l + 1] + 1);
                    }
                    d[i] = v;
                }
            for (int y = h - 1; y >= 0; y--)
                for (int x = l - 1; x >= 0; x--)
                {
                    int i = y * l + x, v = d[i];
                    if (v == 0) continue;
                    if (x < l - 1) v = Math.Min(v, d[i + 1] + 1);
                    if (y < h - 1)
                    {
                        v = Math.Min(v, d[i + l] + 1);
                        if (x < l - 1) v = Math.Min(v, d[i + l + 1] + 1);
                        if (x > 0) v = Math.Min(v, d[i + l - 1] + 1);
                    }
                    d[i] = v;
                }
            return d;
        }

        // Le plus petit rectangle de pixels de chaque code de `codes`, en une passe : xMin, yMin, xMax, yMax ; xMax à -1 pour
        // un code absent.
        static int[,] Boites(ImageDuLieu image, int[] codes)
        {
            var boites = new int[CODES, 4];
            for (int c = 0; c < CODES; c++)
            {
                boites[c, 0] = boites[c, 1] = int.MaxValue;
                boites[c, 2] = boites[c, 3] = -1;
            }
            for (int y = 0; y < image.hauteur; y++)
                for (int x = 0; x < image.largeur; x++)
                {
                    int c = codes[y * image.largeur + x];
                    if (c < 0 || c >= CODES) continue;
                    if (x < boites[c, 0]) boites[c, 0] = x;
                    if (y < boites[c, 1]) boites[c, 1] = y;
                    if (x > boites[c, 2]) boites[c, 2] = x;
                    if (y > boites[c, 3]) boites[c, 3] = y;
                }
            return boites;
        }

        // Le rectangle du code `code`, agrandi de `marge` et borné à l'image ; vide pour un code absent.
        static RectInt Boite(ImageDuLieu image, int[,] boites, int code, int marge)
        {
            if (boites[code, 2] < 0) return new RectInt(0, 0, 0, 0);
            int xMin = Math.Max(0, boites[code, 0] - marge);
            int yMin = Math.Max(0, boites[code, 1] - marge);
            int xMax = Math.Min(image.largeur - 1, boites[code, 2] + marge);
            int yMax = Math.Min(image.hauteur - 1, boites[code, 3] + marge);
            return new RectInt(xMin, yMin, xMax - xMin + 1, yMax - yMin + 1);
        }

        // Mesure l'image d'un décor. `cibles` donne, dans l'ordre de leurs codes, le nom et le genre de chaque cible ; `danger`
        // est la couleur de la matière du danger. Une fonction pure.
        public static MesureDUnDecor Mesurer(string decor, string place, ImageDuLieu image, IList<CibleALire> cibles, Color danger)
        {
            if (image == null) throw new ArgumentNullException(nameof(image));
            int n = image.largeur * image.hauteur;
            if (image.eclairee == null || image.visibles == null || image.silhouettes == null
                || image.eclairee.Length != n || image.visibles.Length != n || image.silhouettes.Length != n)
                throw new ArgumentException("la photo et les masques n'ont pas " + image.largeur + " × " + image.hauteur + " pixels");
            var mesure = new MesureDUnDecor { decor = decor, place = place };
            var tout = new RectInt(0, 0, image.largeur, image.hauteur);
            cibles = cibles ?? new CibleALire[0];

            var estZone = new bool[CODES];
            for (int k = 0; k < cibles.Count; k++)
                if (cibles[k] != null && cibles[k].genre == GenreDeCible.Zone && PREMIERE_CIBLE + k < CODES) estZone[PREMIERE_CIBLE + k] = true;
            var vis = image.visibles;
            var sil = image.silhouettes;
            bool Code(int c) => c >= 0 && c < CODES;

            // Ce qui n'est pas du sol, et les zones, vus de chaque pixel.
            var horsDuSol = Distances(image.largeur, tout, i => vis[i] != SOL);
            var versLesZones = Distances(image.largeur, tout, i => (Code(vis[i]) && estZone[vis[i]]) || (Code(sil[i]) && estZone[sil[i]]));

            var familles = new Dictionary<int, bool>();
            for (int i = 0; i < n; i++)
            {
                if (versLesZones[i] <= MARGE_DU_SOL_PX) continue;
                var c = image.eclairee[i];
                int cle = (c.r << 16) | (c.g << 8) | c.b;
                if (!familles.TryGetValue(cle, out bool dedans))
                {
                    dedans = DansLaFamilleDuDanger(new Color32(c.r, c.g, c.b, 255), danger);
                    familles[cle] = dedans;
                }
                if (dedans) mesure.pixelsDeLaFamille++;
            }

            // Le sol de la salle et le champ, chacun loin de ce qui n'est pas lui.
            var horsDuChamp = Distances(image.largeur, tout, i => vis[i] != CHAMP);
            double sommeDuSolDeLaSalle = 0, sommeDuChamp = 0;
            for (int i = 0; i < n; i++)
            {
                if (vis[i] == SOL && horsDuSol[i] > MARGE_DU_SOL_PX)
                {
                    sommeDuSolDeLaSalle += Luminance(image.eclairee[i]);
                    mesure.pixelsDuSolDeLaSalle++;
                }
                else if (vis[i] == CHAMP && horsDuChamp[i] > MARGE_DU_SOL_PX)
                {
                    sommeDuChamp += Luminance(image.eclairee[i]);
                    mesure.pixelsDuChamp++;
                }
            }
            if (mesure.pixelsDuSolDeLaSalle > 0) mesure.luminanceDuSolDeLaSalle = sommeDuSolDeLaSalle / mesure.pixelsDuSolDeLaSalle;
            if (mesure.pixelsDuChamp > 0) mesure.luminanceDuChamp = sommeDuChamp / mesure.pixelsDuChamp;
            if (mesure.pixelsDuSolDeLaSalle > 0 && mesure.pixelsDuChamp > 0) mesure.contrasteDuSol = Contraste(mesure.luminanceDuSolDeLaSalle, mesure.luminanceDuChamp);

            var recouverts = new int[CODES];
            for (int i = 0; i < n; i++)
                if (vis[i] == DECOR && Code(sil[i])) recouverts[sil[i]]++;
            var boites = Boites(image, vis);

            for (int k = 0; k < cibles.Count; k++)
            {
                var cible = cibles[k];
                if (cible == null) continue;
                int code = PREMIERE_CIBLE + k;
                var m = new MesureDUneCible { nom = cible.nom, genre = cible.genre };
                mesure.cibles.Add(m);
                if (code >= CODES) continue;
                m.recouverts = recouverts[code];

                // L'intérieur : les pixels de la cible à plus de la marge de tout ce qui n'est pas elle.
                var boite = Boite(image, boites, code, MARGE_DE_LA_CIBLE_PX + 1);
                if (boite.width == 0) continue;
                var horsDeLaCible = Distances(image.largeur, boite, i => vis[i] != code);
                double somme = 0;
                for (int y = 0; y < boite.height; y++)
                    for (int x = 0; x < boite.width; x++)
                    {
                        if (horsDeLaCible[y * boite.width + x] <= MARGE_DE_LA_CIBLE_PX) continue;
                        somme += Luminance(image.eclairee[(boite.y + y) * image.largeur + boite.x + x]);
                        m.pixels++;
                    }
                if (m.pixels > 0) m.luminance = somme / m.pixels;

                // L'anneau : le sol autour de la cible, loin de tout ce qui n'est pas du sol.
                int portee = MARGE_DU_SOL_PX + LARGEUR_DE_L_ANNEAU_PX;
                var autour = Boite(image, boites, code, portee);
                var versLaCible = Distances(image.largeur, autour, i => vis[i] == code);
                double sommeDuSol = 0;
                for (int y = 0; y < autour.height; y++)
                    for (int x = 0; x < autour.width; x++)
                    {
                        int i = (autour.y + y) * image.largeur + autour.x + x;
                        if (vis[i] != SOL || horsDuSol[i] <= MARGE_DU_SOL_PX || versLaCible[y * autour.width + x] > portee) continue;
                        sommeDuSol += Luminance(image.eclairee[i]);
                        m.pixelsDuSol++;
                    }
                if (m.pixelsDuSol > 0) m.luminanceDuSol = sommeDuSol / m.pixelsDuSol;
                if (m.pixels > 0 && m.pixelsDuSol > 0) m.contraste = Contraste(m.luminance, m.luminanceDuSol);
            }
            return mesure;
        }

        // Ce qui manque à un échantillon de mesures pour tenir la règle, une phrase par faute : aucun décor mesuré, un décor
        // attendu absent, un minimum non réglé, un décor sans zone ou sans corps, une cible sans pixel, un pixel de décor sur
        // une cible, un pixel de la famille du danger hors des zones ; et, quand le contraste du décor est jugé, une cible
        // sans sol autour d'elle ou un contraste sous son minimum (`minimumDuDanger` pour une zone, `minimumDesCorps` pour un
        // corps) ; et, quand l'écart de clarté du sol est jugé (`contrasteDuSolMinimal` au-dessus de 0), un sol ou un champ
        // sans pixel, ou un écart sous ce minimum. Une fonction pure.
        public static List<string> Fautes(IEnumerable<MesureDUnDecor> mesures, float minimumDuDanger, float minimumDesCorps, IEnumerable<string> decorsAttendus)
        {
            var lues = (mesures ?? new MesureDUnDecor[0]).Where(m => m != null).ToList();
            if (lues.Count == 0) return new List<string> { "aucun décor mesuré : l'échantillon ne prouve rien" };
            var fautes = new List<string>();
            if (!(minimumDuDanger > 1)) fautes.Add("le contraste minimal du danger (" + minimumDuDanger + ") n'est pas un rapport au-dessus de 1");
            if (!(minimumDesCorps > 1)) fautes.Add("le contraste minimal des corps (" + minimumDesCorps + ") n'est pas un rapport au-dessus de 1");
            foreach (string attendu in decorsAttendus ?? new string[0])
                if (!lues.Any(m => m.decor == attendu)) fautes.Add("le décor « " + attendu + " » n'a pas été mesuré");

            foreach (var m in lues)
            {
                if (!m.cibles.Any(c => c.genre == GenreDeCible.Zone)) fautes.Add(m.Nom + " : aucune zone posée, le contraste du danger n'est pas mesuré");
                if (!m.cibles.Any(c => c.genre == GenreDeCible.Corps)) fautes.Add(m.Nom + " : aucun corps posé, le contraste des corps n'est pas mesuré");
                foreach (var c in m.cibles)
                {
                    string quoi = c.genre == GenreDeCible.Zone ? "la zone « " + c.nom + " »" : "« " + c.nom + " »";
                    float minimum = c.genre == GenreDeCible.Zone ? minimumDuDanger : minimumDesCorps;
                    if (c.pixels == 0) fautes.Add(m.Nom + " : aucun pixel de " + quoi + " dans l'image");
                    else if (m.contrasteJuge && c.pixelsDuSol == 0) fautes.Add(m.Nom + " : aucun pixel de sol autour de " + quoi);
                    else if (m.contrasteJuge && !(c.contraste >= minimum))
                        fautes.Add(m.Nom + " : " + quoi + " a un contraste de " + Texte(c.contraste) + " sur le sol, sous " + Texte(minimum));
                    if (c.recouverts > 0) fautes.Add(m.Nom + " : " + c.recouverts + " pixel(s) de décor recouvrent " + quoi);
                }
                if (m.pixelsDeLaFamille > 0) fautes.Add(m.Nom + " : " + m.pixelsDeLaFamille + " pixel(s) hors des zones sont de la famille du danger");
                if (m.contrasteDuSolMinimal > 0)
                {
                    if (m.pixelsDuSolDeLaSalle == 0 || m.pixelsDuChamp == 0)
                        fautes.Add(m.Nom + " : " + m.pixelsDuSolDeLaSalle + " px de sol et " + m.pixelsDuChamp + " px de champ dans l'image, l'écart de clarté du sol n'est pas mesuré");
                    else if (!(m.contrasteDuSol >= m.contrasteDuSolMinimal))
                        fautes.Add(m.Nom + " : le sol de la salle a un écart de clarté de " + Texte(m.contrasteDuSol) + " sur le champ, sous " + Texte(m.contrasteDuSolMinimal));
                }
            }
            return fautes;
        }

        // Ce qui manque à un corps pour se détacher du sol sans passer devant sa zone, une phrase par faute : la cible
        // `corps` (un corps) ou `zone` (une zone) absente de la mesure ou sans contraste mesuré ; le corps sous
        // `minimumDesCorps` ; un contraste du corps qui n'est pas sous celui de sa zone, qui doit rester ce qui se voit le
        // mieux. Une fonction pure.
        public static List<string> FautesDuCorpsSousSaZone(MesureDUnDecor mesure, string corps, string zone, float minimumDesCorps)
        {
            var fautes = new List<string>();
            if (mesure == null) return new List<string> { "aucune mesure : le corps « " + corps + " » n'est pas jugé" };
            var c = mesure.cibles.FirstOrDefault(x => x.nom == corps && x.genre == GenreDeCible.Corps);
            var z = mesure.cibles.FirstOrDefault(x => x.nom == zone && x.genre == GenreDeCible.Zone);
            if (c == null || !(c.contraste >= 0)) fautes.Add(mesure.Nom + " : le corps « " + corps + " » n'est pas mesuré");
            if (z == null || !(z.contraste >= 0)) fautes.Add(mesure.Nom + " : la zone « " + zone + " » n'est pas mesurée");
            if (fautes.Count > 0) return fautes;
            if (!(c.contraste >= minimumDesCorps))
                fautes.Add(mesure.Nom + " : « " + corps + " » a un contraste de " + Texte(c.contraste) + " sur le sol, sous " + Texte(minimumDesCorps));
            if (!(c.contraste < z.contraste))
                fautes.Add(mesure.Nom + " : « " + corps + " » a un contraste de " + Texte(c.contraste) + ", pas sous celui de sa zone « " + zone + " » (" + Texte(z.contraste) + ")");
            return fautes;
        }

        // Une ligne de relevé : le décor, la zone et le corps au plus faible contraste, leur luminance et celle de leur sol, les
        // pixels mesurés, ceux du décor sur une cible et ceux de la famille hors des zones, et l'écart de clarté du sol sur le
        // champ quand il est mesuré.
        public static string Ligne(MesureDUnDecor m)
        {
            string Plus(GenreDeCible genre)
            {
                var c = m.cibles.Where(x => x.genre == genre && x.contraste >= 0).OrderBy(x => x.contraste).FirstOrDefault();
                return c == null ? "non mesuré" : Texte(c.contraste) + " (" + c.nom + " : luminance " + Texte(c.luminance) + " sur un sol de " + Texte(c.luminanceDuSol)
                    + ", " + c.pixels + " px sur " + c.pixelsDuSol + " px de sol)";
            }
            return m.Nom + " : zone la plus faible " + Plus(GenreDeCible.Zone) + " ; corps le plus faible " + Plus(GenreDeCible.Corps)
                + " ; décor sur une cible " + m.cibles.Sum(c => c.recouverts) + " px ; famille du danger hors des zones " + m.pixelsDeLaFamille + " px"
                + (m.contrasteDuSol >= 0
                    ? " ; sol sur le champ " + Texte(m.contrasteDuSol) + " (luminance " + Texte(m.luminanceDuSolDeLaSalle) + " sur " + Texte(m.luminanceDuChamp)
                      + ", " + m.pixelsDuSolDeLaSalle + " px sur " + m.pixelsDuChamp + " px)"
                    : "");
        }

        static string Texte(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        // ----- la prise de vue

        // Rend ce que voit `camera` en `largeur` × `hauteur` : la photo, puis la scène en masques, où `sol` porte le code du
        // sol, `decor` celui du décor, `champ` celui du champ de neige, chaque cible le sien, et tout autre maillage le code
        // `RIEN`, qui cache comme il cache
        // dans la photo ; puis les cibles seules. Une cible l'emporte sur le décor, et le décor sur le sol. Les rendus de
        // `seulementSurLaPhoto` (des traces transparentes, qui ne cachent rien) ne sont que dans la photo : éteints dans les
        // masques, ils ne retirent aucun pixel à une cible.
        public static ImageDuLieu Photographier(Camera camera, IEnumerable<Renderer> sol, IEnumerable<Renderer> decor, IList<CibleALire> cibles,
            int largeur = Capture.LARGEUR, int hauteur = Capture.HAUTEUR, IEnumerable<Renderer> seulementSurLaPhoto = null, IEnumerable<Renderer> champ = null)
        {
            var photo = new HashSet<Renderer>((seulementSurLaPhoto ?? new Renderer[0]).Where(r => r != null));
            if (camera == null) throw new ArgumentNullException(nameof(camera));
            cibles = cibles ?? new CibleALire[0];
            if (PREMIERE_CIBLE + cibles.Count > CODES) throw new ArgumentException(cibles.Count + " cibles : les masques n'en codent que " + (CODES - PREMIERE_CIBLE));
            var shader = Shader.Find(NOM_DU_SHADER);
            if (shader == null) throw new InvalidOperationException("le shader des masques « " + NOM_DU_SHADER + " » manque au projet");

            var codes = new Dictionary<Renderer, int>();
            foreach (var r in champ ?? new Renderer[0]) if (r != null) codes[r] = CHAMP;
            foreach (var r in sol ?? new Renderer[0]) if (r != null) codes[r] = SOL;
            foreach (var r in decor ?? new Renderer[0]) if (r != null) codes[r] = DECOR;
            for (int k = 0; k < cibles.Count; k++)
                foreach (var r in cibles[k]?.rendus ?? new Renderer[0])
                    if (r != null) codes[r] = PREMIERE_CIBLE + k;

            var image = new ImageDuLieu { largeur = largeur, hauteur = hauteur };
            image.eclairee = Rendre(camera, largeur, hauteur, false, ANTICRENELAGE_DE_LA_PHOTO);

            var rendus = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            var matieres = new Dictionary<int, Material>();
            var matieresDAvant = rendus.ToDictionary(r => r, r => r.sharedMaterials);
            var eteintsDAvant = rendus.ToDictionary(r => r, r => r.forceRenderingOff);
            var fondDAvant = (camera.clearFlags, camera.backgroundColor, camera.allowMSAA, camera.allowHDR);
            var donnees = camera.GetUniversalAdditionalCameraData();
            var postDAvant = (donnees.renderPostProcessing, donnees.antialiasing, donnees.dithering);
            try
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = CouleurDuCode(RIEN);
                camera.allowMSAA = false;
                camera.allowHDR = false;
                donnees.renderPostProcessing = false;
                donnees.antialiasing = AntialiasingMode.None;
                donnees.dithering = false;

                foreach (var r in rendus)
                {
                    bool aUnCode = codes.TryGetValue(r, out int code);
                    if (photo.Contains(r) || (!aUnCode && !(r is MeshRenderer) && !(r is SkinnedMeshRenderer)))
                    {
                        r.forceRenderingOff = true;
                        continue;
                    }
                    var deLaMatiere = Matiere(matieres, shader, aUnCode ? code : RIEN);
                    r.sharedMaterials = Enumerable.Repeat(deLaMatiere, r.sharedMaterials.Length).ToArray();
                }
                image.visibles = Codes(Rendre(camera, largeur, hauteur, true, 1));

                foreach (var r in rendus)
                    if (!codes.TryGetValue(r, out int code) || code < PREMIERE_CIBLE) r.forceRenderingOff = true;
                image.silhouettes = Codes(Rendre(camera, largeur, hauteur, true, 1));
            }
            finally
            {
                foreach (var r in rendus)
                {
                    if (r == null) continue;
                    r.sharedMaterials = matieresDAvant[r];
                    r.forceRenderingOff = eteintsDAvant[r];
                }
                (camera.clearFlags, camera.backgroundColor, camera.allowMSAA, camera.allowHDR) = fondDAvant;
                (donnees.renderPostProcessing, donnees.antialiasing, donnees.dithering) = postDAvant;
                foreach (var m in matieres.Values) Object.DestroyImmediate(m);
            }
            return image;
        }

        // Un pixel n'est sous les traces que si l'un de ses canaux change d'au moins ceci entre les deux photos : en deçà, la
        // queue presque transparente d'une traînée ne cache rien, et ne dit rien de l'ordre où la zone et les traces passent.
        const int CHANGE_MIN = 12;
        // La plus grande part des pixels de la zone sous les traces dont la teinte peut sortir de la famille du danger : le bord
        // anticrénelé d'un éclat prête une autre teinte à quelques pixels (vers 0,2 % sur la première salle), quand des traces
        // dessinées par-dessus la zone en tirent près d'un tiers.
        public const double PART_HORS_DE_LA_TEINTE_MAX = 0.01;

        // La zone de code `code` sous des traces : ses pixels intérieurs (à plus de la marge de son bord) que les traces
        // changent, d'une photo `sans` elles à la photo de `avec` ; leur contraste moyen sur `luminanceDuSol` (le sol autour
        // de la zone, mesuré par `Mesurer`), et l'écart moyen de leur teinte à celle du danger, en part d'un tour (-1 : non
        // calculés, faute de pixels), et ceux dont la teinte sort de la famille du danger (au-delà de l'écart de teinte qui la
        // définit). Une zone qui passe par-dessus les traces garde sa teinte en chaque pixel ; des traces qui passent par-dessus
        // la zone la tirent vers la leur là où elles sont le plus opaques. Une fonction pure.
        public static (int pixels, double contraste, double ecartDeTeinte, int horsDeLaTeinte) SousLesTraces(ImageDuLieu avec, Color32[] sans, int code, double luminanceDuSol, Color danger)
        {
            if (avec == null || sans == null || sans.Length != avec.eclairee.Length) throw new ArgumentException("les deux photos n'ont pas les mêmes pixels");
            var boites = Boites(avec, avec.visibles);
            var boite = Boite(avec, boites, code, MARGE_DE_LA_CIBLE_PX + 1);
            if (boite.width == 0) return (0, -1, -1, 0);
            var horsDeLaZone = Distances(avec.largeur, boite, i => avec.visibles[i] != code);
            Color.RGBToHSV(danger, out float teinteDuDanger, out _, out _);
            int pixels = 0, hors = 0;
            double luminance = 0, ecart = 0;
            for (int y = 0; y < boite.height; y++)
                for (int x = 0; x < boite.width; x++)
                {
                    if (horsDeLaZone[y * boite.width + x] <= MARGE_DE_LA_CIBLE_PX) continue;
                    int i = (boite.y + y) * avec.largeur + boite.x + x;
                    Color32 a = avec.eclairee[i], b = sans[i];
                    if (Math.Abs(a.r - b.r) < CHANGE_MIN && Math.Abs(a.g - b.g) < CHANGE_MIN && Math.Abs(a.b - b.b) < CHANGE_MIN) continue;
                    pixels++;
                    luminance += Luminance(a);
                    Color.RGBToHSV(new Color32(a.r, a.g, a.b, 255), out float teinte, out _, out _);
                    float d = Mathf.Abs(teinte - teinteDuDanger);
                    ecart += Mathf.Min(d, 1 - d);
                    if (Mathf.Min(d, 1 - d) > ECART_DE_TEINTE) hors++;
                }
            if (pixels == 0 || !(luminanceDuSol >= 0)) return (pixels, -1, pixels == 0 ? -1 : ecart / pixels, hors);
            return (pixels, Contraste(luminance / pixels, luminanceDuSol), ecart / pixels, hors);
        }

        // Les fautes de la zone sous les traces : aucun pixel sous les traces, un contraste sous `minimumDuDanger`, une teinte
        // tirée hors de la famille du danger (au-delà de l'écart de teinte qui la définit), en moyenne ou dans plus de
        // `PART_HORS_DE_LA_TEINTE_MAX` de ses pixels. Une fonction pure.
        public static List<string> FautesSousLesTraces((int pixels, double contraste, double ecartDeTeinte, int horsDeLaTeinte) mesure, float minimumDuDanger)
        {
            var fautes = new List<string>();
            if (mesure.pixels == 0)
            {
                fautes.Add("aucun pixel de la zone sous les traces : la mesure ne prouve rien");
                return fautes;
            }
            if (!(mesure.contraste >= minimumDuDanger)) fautes.Add("la zone sous les traces a un contraste de " + Texte(mesure.contraste) + " sur le sol, sous " + Texte(minimumDuDanger));
            if ((double)mesure.horsDeLaTeinte / mesure.pixels > PART_HORS_DE_LA_TEINTE_MAX) fautes.Add(mesure.horsDeLaTeinte + " pixel(s) de la zone sous les traces sur " + mesure.pixels + " sortent de la teinte du danger, au-delà de la part " + Texte(PART_HORS_DE_LA_TEINTE_MAX));
            if (!(mesure.ecartDeTeinte <= ECART_DE_TEINTE)) fautes.Add("la zone sous les traces s'écarte de " + Texte(mesure.ecartDeTeinte) + " tour de la teinte du danger, au-delà de " + Texte(ECART_DE_TEINTE));
            return fautes;
        }

        // Photographie la scène puis la mesure (`Photographier`, `Mesurer`).
        public static MesureDUnDecor Mesurer(string decor, string place, Camera camera, IEnumerable<Renderer> sol, IEnumerable<Renderer> rendusDuDecor,
            IList<CibleALire> cibles, Color danger, IEnumerable<Renderer> champ = null) =>
            Mesurer(decor, place, Photographier(camera, sol, rendusDuDecor, cibles, champ: champ), cibles, danger);

        static Material Matiere(Dictionary<int, Material> matieres, Shader shader, int code)
        {
            if (matieres.TryGetValue(code, out var matiere)) return matiere;
            var c = CouleurDuCode(code);
            matiere = new Material(shader) { name = "Masque " + code, hideFlags = HideFlags.HideAndDontSave };
            matiere.SetVector(CODE, new Vector4(c.r / 255f, c.g / 255f, c.b / 255f, 1));
            matiere.SetFloat(RECUL, code >= PREMIERE_CIBLE ? RECUL_DES_CIBLES : 0);
            matieres[code] = matiere;
            return matiere;
        }

        static int[] Codes(Color32[] pixels)
        {
            var codes = new int[pixels.Length];
            for (int i = 0; i < pixels.Length; i++) codes[i] = CodeDeLaCouleur(pixels[i]);
            return codes;
        }

        // Rend `camera` dans une cible de `largeur` × `hauteur` et rend ses pixels : en sRGB pour la photo, comme la capture,
        // ou en linéaire pour un masque, dont les codes se relisent alors à l'octet.
        static Color32[] Rendre(Camera camera, int largeur, int hauteur, bool lineaire, int anticrenelage)
        {
            var cible = new RenderTexture(largeur, hauteur, 24, RenderTextureFormat.ARGB32, lineaire ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB)
            {
                antiAliasing = anticrenelage,
            };
            cible.Create();
            var photo = new Texture2D(largeur, hauteur, TextureFormat.RGBA32, false, lineaire);
            var actifDAvant = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = cible });
                RenderTexture.active = cible;
                photo.ReadPixels(new Rect(0, 0, largeur, hauteur), 0, 0);
                photo.Apply();
                return photo.GetPixels32();
            }
            finally
            {
                RenderTexture.active = actifDAvant;
                Object.DestroyImmediate(photo);
                cible.Release();
                Object.DestroyImmediate(cible);
            }
        }
    }
}
