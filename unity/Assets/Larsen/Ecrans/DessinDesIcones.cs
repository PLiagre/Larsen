using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Les icônes du panneau des commandes, dessinées par le jeu : les boutons de la manette, la touche du clavier, la
    // souris, les formes d'une manette PlayStation et les pictogrammes des coups. Leurs formes sont une donnée
    // (`ReglagesDuHeros.dessinsDesIcones`, dont l'en-tête dit la syntaxe) : des disques, des anneaux, des traits, des pavés
    // arrondis et des polygones, en coordonnées de 0 à 1, dont certains creusent ce qui est peint avant eux et dont
    // certains portent une étiquette.
    //   - `Lire` refuse un texte qui ne se lit pas, en nommant sa ligne : une forme inconnue, un nombre illisible ou en
    //     trop, une forme hors d'un dessin, un dessin en double, un polygone sans surface, un dessin vide.
    //   - `Texture` trace un dessin une seule fois par couleur et par étiquette allumée, à la résolution qu'on lui donne,
    //     les bords adoucis sur un pixel : chaque forme peinte de la couleur, celles de l'étiquette allumée de la couleur
    //     allumée. Les textures vivent jusqu'à `Detruire`.
    //   - `Boite` dit où se trouvent les formes d'une étiquette, pour y poser un signe.
    public sealed class DessinDesIcones
    {
        // Le milieu d'un pixel, d'une épaisseur.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;
        const string DESSIN = "dessin";
        const string CREUSE = "-";
        const char ETIQUETTE = '@';
        const char COMMENTAIRE = '#';

        abstract class Forme
        {
            public bool creuse;
            public string etiquette;
            // La distance signée du point `p` au bord : positive dedans.
            public abstract float Distance(Vector2 p);
            public abstract Rect Boite { get; }
        }

        sealed class Disque : Forme
        {
            public Vector2 centre;
            public float rayon;
            public override float Distance(Vector2 p) => rayon - Vector2.Distance(p, centre);
            public override Rect Boite => new Rect(centre - Vector2.one * rayon, Vector2.one * (rayon + rayon));
        }

        sealed class Anneau : Forme
        {
            public Vector2 centre;
            public float rayon;
            public float epaisseur;
            public override float Distance(Vector2 p) => epaisseur * MOITIE - Mathf.Abs(Vector2.Distance(p, centre) - rayon);
            public override Rect Boite
            {
                get
                {
                    float r = rayon + epaisseur * MOITIE;
                    return new Rect(centre - Vector2.one * r, Vector2.one * (r + r));
                }
            }
        }

        sealed class Trait : Forme
        {
            public Vector2 depart;
            public Vector2 arrivee;
            public float epaisseur;
            public override float Distance(Vector2 p) => epaisseur * MOITIE - DistanceAuSegment(p, depart, arrivee);
            public override Rect Boite
            {
                get
                {
                    var marge = Vector2.one * (epaisseur * MOITIE);
                    var min = Vector2.Min(depart, arrivee) - marge;
                    return new Rect(min, Vector2.Max(depart, arrivee) + marge - min);
                }
            }
        }

        sealed class Pave : Forme
        {
            public Vector2 coin;
            public Vector2 taille;
            public float arrondi;
            public override float Distance(Vector2 p)
            {
                var demi = taille * MOITIE;
                var q = new Vector2(Mathf.Abs(p.x - coin.x - demi.x), Mathf.Abs(p.y - coin.y - demi.y)) - demi + Vector2.one * arrondi;
                float dehors = Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - arrondi;
                return -dehors;
            }
            public override Rect Boite => new Rect(coin, taille);
        }

        sealed class Polygone : Forme
        {
            public readonly List<Vector2> sommets = new List<Vector2>();
            public override float Distance(Vector2 p)
            {
                float plusPres = float.PositiveInfinity;
                bool dedans = false;
                for (int i = 0, j = sommets.Count - 1; i < sommets.Count; j = i++)
                {
                    var a = sommets[i];
                    var b = sommets[j];
                    plusPres = Mathf.Min(plusPres, DistanceAuSegment(p, a, b));
                    if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) dedans = !dedans;
                }
                return dedans ? plusPres : -plusPres;
            }
            public override Rect Boite
            {
                get
                {
                    var min = Vector2.positiveInfinity;
                    var max = Vector2.negativeInfinity;
                    foreach (var s in sommets)
                    {
                        min = Vector2.Min(min, s);
                        max = Vector2.Max(max, s);
                    }
                    return new Rect(min, max - min);
                }
            }
            // L'aire du polygone, au signe près : nulle s'il n'a pas de surface.
            public float Aire
            {
                get
                {
                    float aire = 0;
                    for (int i = 0, j = sommets.Count - 1; i < sommets.Count; j = i++)
                        aire += sommets[j].x * sommets[i].y - sommets[i].x * sommets[j].y;
                    return aire * MOITIE;
                }
            }
        }

        // Ce que chaque forme lit, dans l'ordre : le nombre de mots dit le nombre de nombres.
        static readonly Dictionary<string, string> ARGUMENTS = new Dictionary<string, string>
        {
            { "disque", "x y rayon" },
            { "anneau", "x y rayon épaisseur" },
            { "trait", "x1 y1 x2 y2 épaisseur" },
            { "pave", "x y largeur hauteur arrondi" },
        };
        const string POLYGONE = "forme";

        readonly Dictionary<string, List<Forme>> dessins = new Dictionary<string, List<Forme>>();
        readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();

        DessinDesIcones() { }

        // Les noms des dessins, dans l'ordre du texte.
        public IEnumerable<string> Noms => dessins.Keys;

        public bool Connait(string nom) => nom != null && dessins.ContainsKey(nom);

        // Les dessins du texte `texte`. Un texte qui ne se lit pas lève une erreur qui nomme sa ligne.
        public static DessinDesIcones Lire(string texte)
        {
            if (string.IsNullOrEmpty(texte)) throw new FormatException("DESSINS DES ICÔNES : le texte est vide");
            var lus = new DessinDesIcones();
            List<Forme> courant = null;
            string nomCourant = null;
            var lignes = texte.Split('\n');
            for (int n = 0; n < lignes.Length; n++)
            {
                string ligne = lignes[n].Trim();
                int commentaire = ligne.IndexOf(COMMENTAIRE);
                if (commentaire >= 0) ligne = ligne.Substring(0, commentaire).Trim();
                if (ligne.Length == 0) continue;
                string ou = "DESSINS DES ICÔNES, ligne " + (n + 1) + " : ";
                var mots = new List<string>(ligne.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
                if (mots[0] == DESSIN)
                {
                    if (mots.Count != 1 + 1) throw new FormatException(ou + "« dessin » attend un seul nom");
                    if (courant != null && courant.Count == 0) throw new FormatException(ou + "le dessin « " + nomCourant + " » est vide");
                    nomCourant = mots[1];
                    if (lus.dessins.ContainsKey(nomCourant)) throw new FormatException(ou + "le dessin « " + nomCourant + " » est déjà écrit");
                    courant = new List<Forme>();
                    lus.dessins.Add(nomCourant, courant);
                    continue;
                }
                if (courant == null) throw new FormatException(ou + "une forme hors d'un dessin");
                bool creuse = false;
                if (mots[0] == CREUSE)
                {
                    creuse = true;
                    mots.RemoveAt(0);
                    if (mots.Count == 0) throw new FormatException(ou + "« - » sans forme");
                }
                string etiquette = null;
                if (mots[mots.Count - 1][0] == ETIQUETTE)
                {
                    etiquette = mots[mots.Count - 1].Substring(1);
                    mots.RemoveAt(mots.Count - 1);
                    if (mots.Count == 0) throw new FormatException(ou + "une étiquette sans forme");
                }
                var forme = Construire(mots, ou);
                forme.creuse = creuse;
                forme.etiquette = etiquette;
                courant.Add(forme);
            }
            if (lus.dessins.Count == 0) throw new FormatException("DESSINS DES ICÔNES : aucun dessin");
            if (courant != null && courant.Count == 0) throw new FormatException("DESSINS DES ICÔNES : le dessin « " + nomCourant + " » est vide");
            return lus;
        }

        // La forme que disent `mots` : son nom, puis ses nombres.
        static Forme Construire(List<string> mots, string ou)
        {
            string genre = mots[0];
            var nombres = new List<float>();
            for (int i = 1; i < mots.Count; i++)
            {
                if (!float.TryParse(mots[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float nombre) || float.IsNaN(nombre) || float.IsInfinity(nombre))
                    throw new FormatException(ou + "« " + mots[i] + " » n'est pas un nombre");
                nombres.Add(nombre);
            }
            int lu = 0;
            float Suivant() => nombres[lu++];
            Vector2 Point() => new Vector2(Suivant(), Suivant());
            if (genre == POLYGONE)
            {
                if ((nombres.Count & 1) == 1) throw new FormatException(ou + "un polygone a un nombre de coordonnées impair");
                var polygone = new Polygone();
                while (lu < nombres.Count) polygone.sommets.Add(Point());
                if (Mathf.Approximately(polygone.Aire, 0)) throw new FormatException(ou + "un polygone sans surface");
                return polygone;
            }
            if (!ARGUMENTS.TryGetValue(genre, out string attendus)) throw new FormatException(ou + "la forme « " + genre + " » est inconnue");
            int attendu = attendus.Split(' ').Length;
            if (nombres.Count != attendu) throw new FormatException(ou + "« " + genre + " » attend " + attendu + " nombres (" + attendus + "), pas " + nombres.Count);
            switch (genre)
            {
                case "disque": return new Disque { centre = Point(), rayon = Suivant() };
                case "anneau": return new Anneau { centre = Point(), rayon = Suivant(), epaisseur = Suivant() };
                case "trait": return new Trait { depart = Point(), arrivee = Point(), epaisseur = Suivant() };
                default: return new Pave { coin = Point(), taille = Point(), arrondi = Suivant() };
            }
        }

        static float DistanceAuSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float longueur = ab.sqrMagnitude;
            float t = longueur > 0 ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / longueur) : 0;
            return Vector2.Distance(p, a + ab * t);
        }

        // La boîte, de 0 à 1 dans le carré de l'icône, des formes du dessin `nom` qui portent l'étiquette `etiquette` ; nulle
        // s'il n'y en a aucune.
        public Rect? Boite(string nom, string etiquette)
        {
            if (!Connait(nom) || etiquette == null) return null;
            Rect? boite = null;
            foreach (var forme in dessins[nom])
            {
                if (forme.etiquette != etiquette || forme.creuse) continue;
                var b = forme.Boite;
                boite = boite.HasValue ? Rect.MinMaxRect(Mathf.Min(boite.Value.xMin, b.xMin), Mathf.Min(boite.Value.yMin, b.yMin),
                    Mathf.Max(boite.Value.xMax, b.xMax), Mathf.Max(boite.Value.yMax, b.yMax)) : b;
            }
            return boite;
        }

        // Le dessin `nom` tracé sur `resolution` × `resolution` pixels : chaque forme de `couleur`, celles de l'étiquette
        // `allume` de `couleurAllumee`. Tracé une fois par jeu de couleurs ; un dessin inconnu lève une erreur.
        public Texture2D Texture(string nom, int resolution, Color couleur, string allume = null, Color couleurAllumee = default)
        {
            if (!Connait(nom)) throw new InvalidOperationException("DESSINS DES ICÔNES : aucun dessin « " + nom + " »");
            if (resolution <= 0) throw new InvalidOperationException("DESSINS DES ICÔNES : la résolution des icônes n'est pas réglée");
            string cle = nom + "|" + resolution + "|" + ColorUtility.ToHtmlStringRGBA(couleur) + "|" + allume + "|" + ColorUtility.ToHtmlStringRGBA(couleurAllumee);
            if (textures.TryGetValue(cle, out var deja) && deja != null) return deja;
            var formes = dessins[nom];
            var pixels = new Color[resolution * resolution];
            for (int y = 0; y < resolution; y++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    var p = new Vector2((x + MOITIE) / resolution, (y + MOITIE) / resolution);
                    var fond = new Color(couleur.r, couleur.g, couleur.b, 0);
                    foreach (var forme in formes)
                    {
                        float part = Mathf.Clamp01(forme.Distance(p) * resolution + MOITIE);
                        if (part <= 0) continue;
                        if (forme.creuse)
                        {
                            fond.a *= 1 - part;
                            continue;
                        }
                        var c = allume != null && forme.etiquette == allume ? couleurAllumee : couleur;
                        float a = part * c.a;
                        float total = a + fond.a * (1 - a);
                        if (total > 0)
                        {
                            float r = (c.r * a + fond.r * fond.a * (1 - a)) / total;
                            float g = (c.g * a + fond.g * fond.a * (1 - a)) / total;
                            float b = (c.b * a + fond.b * fond.a * (1 - a)) / total;
                            fond = new Color(r, g, b, total);
                        }
                    }
                    pixels[y * resolution + x] = fond;
                }
            }
            var texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false)
            {
                name = "Icône " + nom,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            texture.SetPixels(pixels);
            texture.Apply(false, false);
            textures[cle] = texture;
            return texture;
        }

        // Détruit les textures tracées.
        public void Detruire()
        {
            foreach (var texture in textures.Values)
            {
                if (texture == null) continue;
                if (Application.isPlaying) Object.Destroy(texture);
                else Object.DestroyImmediate(texture);
            }
            textures.Clear();
        }
    }
}
