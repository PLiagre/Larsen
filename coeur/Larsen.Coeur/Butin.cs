using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Larsen.Coeur
{
    /// <summary>La rareté d'un objet, de la plus courante à la plus rare.</summary>
    public enum Rarete
    {
        Commun,
        Rare,
        Legendaire,
    }

    /// <summary>
    /// Ce qu'un objet ajoute à un geste : des points au coup de l'attaque (<see cref="Degats"/>), des mètres à la
    /// distance du dash (<see cref="Dash"/>), des crans de charge en moins pour l'ultime (<see cref="Ultime"/>).
    /// </summary>
    public enum TypeDEffet
    {
        Degats,
        Dash,
        Ultime,
    }

    /// <summary>
    /// Un objet du butin : son emplacement, sa rareté, les couches du morceau qu'il rend disponibles, et au plus
    /// un effet, positif ou nul, avec sa valeur.
    /// </summary>
    public sealed class Objet
    {
        public string Nom { get; }

        public string Emplacement { get; }

        public Rarete Rarete { get; }

        /// <summary>Les couches qu'il ajoute au plafond, 0 ou plus : une donnée de l'objet, pas de sa rareté.</summary>
        public int Couches { get; }

        /// <summary>Son effet ; <c>null</c> s'il n'en porte pas.</summary>
        public TypeDEffet? Effet { get; }

        /// <summary>La valeur de son effet, positive ou nulle ; 0 sans effet. Un nombre entier de crans pour l'ultime.</summary>
        public double ValeurDEffet { get; }

        /// <summary>Le genre d'arme qu'il nomme ; <c>null</c> s'il n'en nomme pas.</summary>
        public GenreDArme? Genre { get; }

        /// <summary>La ligne du texte qui le décrit, comptée à partir de 1.</summary>
        public int Ligne { get; }

        internal int IndiceDeLEmplacement { get; }

        internal Objet(string nom, string emplacement, int indiceDeLEmplacement, Rarete rarete, int couches, TypeDEffet? effet, double valeurDEffet, GenreDArme? genre, int ligne)
        {
            Nom = nom;
            Emplacement = emplacement;
            IndiceDeLEmplacement = indiceDeLEmplacement;
            Rarete = rarete;
            Couches = couches;
            Effet = effet;
            ValeurDEffet = valeurDEffet;
            Genre = genre;
            Ligne = ligne;
        }

        public override string ToString() => Nom;
    }

    /// <summary>
    /// Le butin : les emplacements, les réglages (couches sans objet, mesures d'aperçu, poids des raretés,
    /// plafonds des effets), les genres d'arme, les objets et, facultatif, ceux que la première run connaît déjà,
    /// tels que le fichier d'objets les donne. Un butin lu est valide : tout ce qui le rendrait faux est refusé à
    /// la lecture, avec sa raison et sa ligne.
    /// </summary>
    /// <remarks>
    /// Le format, un texte UTF-8 d'un réglage ou d'un objet par ligne, est écrit dans docs/REGLES.md, section
    /// « Le butin ».
    /// </remarks>
    public sealed class Butin
    {
        public const string CleEmplacements = "emplacements";
        public const string CleCouchesSansObjet = "couches-sans-objet";
        public const string CleApercu = "apercu";
        public const string ClePoids = "poids";
        public const string ClePlafond = "plafond";
        public const string CleObjet = "objet";
        public const string CleGenre = "genre";
        public const string CleDepart = "depart";
        public const string MotCouches = "couches";
        public const char Separateur = ':';

        private static readonly string[] NomsDesRaretes = { "commun", "rare", "legendaire" };
        private static readonly string[] NomsDesEffets = { "degats", "dash", "ultime" };

        // Les sept données d'un genre d'arme : six nombres plus que 0, puis « enchaine », oui ou non.
        private const string DonneeDemiAngle = "demi-angle";
        private const string DonneeEnchaine = "enchaine";
        private static readonly string[] DonneesDUnGenre = { "elan", "coup", "recuperation", "portee", DonneeDemiAngle, "degats", DonneeEnchaine };
        private const decimal DemiAngleMaximal = 180m;

        // Des chiffres, un signe moins facultatif lu pour dire « négatif » plutôt que « illisible », et pour un
        // décimal un point suivi d'au moins un chiffre.
        private static readonly Regex Entier = new Regex(@"^-?[0-9]+$", RegexOptions.CultureInvariant);
        private static readonly Regex Decimal = new Regex(@"^-?[0-9]+(\.[0-9]+)?$", RegexOptions.CultureInvariant);

        private readonly string[] _emplacements;
        private readonly int[] _poids;
        private readonly double[] _plafonds;
        private readonly Objet[] _objets;
        private readonly Objet[] _depart;
        private readonly GenreDArme[] _genres;

        public IReadOnlyList<string> Emplacements => _emplacements;

        /// <summary>Les couches disponibles quand on ne porte rien, au moins 1.</summary>
        public int CouchesSansObjet { get; }

        /// <summary>Les mesures pendant lesquelles le morceau joue tout le nouveau plafond après un changement d'équipement, au moins 1.</summary>
        public int MesuresDApercu { get; }

        public IReadOnlyList<Objet> Objets => _objets;

        /// <summary>Les genres d'arme que le fichier déclare, dans son ordre ; aucun dans un fichier sans ligne <c>genre</c>.</summary>
        public IReadOnlyList<GenreDArme> Genres => _genres;

        /// <summary>L'emplacement des objets qui nomment un genre ; <c>null</c> si aucun objet n'en nomme.</summary>
        public string? EmplacementDesGenres { get; }

        /// <summary>
        /// Les objets connus dès la première run, dans l'ordre des objets du butin ; tout le butin sans ligne
        /// <c>depart</c>.
        /// </summary>
        public IReadOnlyList<Objet> Depart => _depart;

        private Butin(string[] emplacements, int couchesSansObjet, int mesuresDApercu, int[] poids, double[] plafonds, GenreDArme[] genres, string? emplacementDesGenres, Objet[] objets, Objet[] depart)
        {
            _genres = genres;
            EmplacementDesGenres = emplacementDesGenres;
            _emplacements = emplacements;
            CouchesSansObjet = couchesSansObjet;
            MesuresDApercu = mesuresDApercu;
            _poids = poids;
            _plafonds = plafonds;
            _objets = objets;
            _depart = depart;
        }

        /// <summary>Le poids de la rareté au tirage, positif ou nul ; leur somme n'est jamais nulle.</summary>
        public int Poids(Rarete rarete) => _poids[(int)rarete];

        /// <summary>Le plafond de la somme d'un effet sur les objets portés, positif ou nul.</summary>
        public double Plafond(TypeDEffet effet) => _plafonds[(int)effet];

        /// <summary>L'objet de ce nom ; <c>null</c> s'il n'existe pas.</summary>
        public Objet? Trouver(string nom)
        {
            foreach (Objet objet in _objets)
            {
                if (objet.Nom == nom)
                {
                    return objet;
                }
            }
            return null;
        }

        /// <summary>Le genre d'arme de ce nom ; <c>null</c> s'il n'est pas déclaré.</summary>
        public GenreDArme? TrouverGenre(string nom) => TrouverGenre(_genres, nom);

        private static GenreDArme? TrouverGenre(GenreDArme[] genres, string nom)
        {
            foreach (GenreDArme genre in genres)
            {
                if (genre.Nom == nom)
                {
                    return genre;
                }
            }
            return null;
        }

        /// <summary>Le rang de l'emplacement de ce nom ; -1 s'il n'existe pas.</summary>
        public int IndiceDeLEmplacement(string emplacement) => Array.IndexOf(_emplacements, emplacement);

        /// <summary>Le nom d'une rareté tel que le fichier l'écrit.</summary>
        public static string Nom(Rarete rarete) => NomsDesRaretes[(int)rarete];

        /// <summary>Le nom d'un effet tel que le fichier l'écrit.</summary>
        public static string Nom(TypeDEffet effet) => NomsDesEffets[(int)effet];

        /// <summary>Lit un fichier d'objets, en UTF-8 ; un fichier absent est refusé.</summary>
        public static Butin LireFichier(string chemin)
        {
            if (!File.Exists(chemin))
            {
                throw new ButinRefuse($"le fichier {chemin} est introuvable");
            }
            return Lire(File.ReadAllText(chemin, Encoding.UTF8));
        }

        /// <summary>Lit le texte d'un fichier d'objets, ou le refuse avec sa raison et sa ligne.</summary>
        public static Butin Lire(string texte)
        {
            if (texte == null)
            {
                throw new ArgumentNullException(nameof(texte));
            }
            // Les lignes utiles, sans commentaire : les réglages et les genres se lisent d'abord, quel que soit leur
            // ordre, pour que les objets se jugent sur des emplacements et des genres connus.
            var reglages = new List<(int Numero, string[] Mots)>();
            var lignesDesGenres = new List<(int Numero, string Texte)>();
            var objets = new List<(int Numero, string Texte)>();
            string[] lignes = texte.TrimStart('﻿').Split('\n');
            for (int i = 0; i < lignes.Length; i++)
            {
                string ligne = lignes[i];
                int diese = ligne.IndexOf('#');
                if (diese >= 0)
                {
                    ligne = ligne.Substring(0, diese);
                }
                if (ligne.Trim().Length == 0)
                {
                    continue;
                }
                int deuxPoints = ligne.IndexOf(Separateur);
                string[] gauche = Mots(deuxPoints >= 0 ? ligne.Substring(0, deuxPoints) : ligne);
                if (gauche.Length == 0)
                {
                    throw new ButinRefuse($"la ligne commence par « {Separateur} » : il manque sa clé", i + 1);
                }
                if (gauche[0] == CleObjet)
                {
                    objets.Add((i + 1, ligne));
                }
                else if (gauche[0] == CleGenre)
                {
                    lignesDesGenres.Add((i + 1, ligne));
                }
                else
                {
                    reglages.Add((i + 1, Mots(ligne)));
                }
            }
            if (reglages.Count == 0 && objets.Count == 0)
            {
                throw new ButinRefuse("le fichier d'objets est vide : ni réglage ni objet");
            }

            string[]? emplacements = null;
            int couchesSansObjet = -1;
            int apercu = -1;
            var poids = new[] { -1, -1, -1 };
            var plafonds = new[] { -1.0, -1.0, -1.0 };
            var lignesDesReglages = new Dictionary<string, int>();
            string[]? motsDuDepart = null;
            int ligneDuDepart = 0;
            foreach ((int numero, string[] mots) in reglages)
            {
                string cle = mots[0];
                switch (cle)
                {
                    case CleEmplacements:
                        PasDeuxFois(lignesDesReglages, cle, cle, numero);
                        emplacements = LireEmplacements(mots, numero);
                        break;
                    case CleCouchesSansObjet:
                        PasDeuxFois(lignesDesReglages, cle, cle, numero);
                        couchesSansObjet = LireAuMoinsUn(mots, numero, "au moins 1 : une couche au moins joue sans objet");
                        break;
                    case CleApercu:
                        PasDeuxFois(lignesDesReglages, cle, cle, numero);
                        apercu = LireAuMoinsUn(mots, numero, "au moins 1 : l'aperçu dure au moins une mesure");
                        break;
                    case ClePoids:
                    {
                        Rarete rarete = LireRaretePourUnReglage(mots, numero);
                        PasDeuxFois(lignesDesReglages, cle + " " + mots[1], $"le poids de la rareté {mots[1]}", numero);
                        poids[(int)rarete] = LirePoids(mots[2], mots[1], numero);
                        break;
                    }
                    case ClePlafond:
                    {
                        TypeDEffet effet = LireEffetPourUnReglage(mots, numero);
                        PasDeuxFois(lignesDesReglages, cle + " " + mots[1], $"le plafond de l'effet {mots[1]}", numero);
                        double valeur = LireDecimal(mots[2], $"le plafond de l'effet {mots[1]}", numero);
                        if (valeur < 0)
                        {
                            throw new ButinRefuse($"le plafond de l'effet {mots[1]} vaut {mots[2]} : il est positif ou nul, jamais négatif", numero);
                        }
                        VerifierLesCrans(effet, valeur, $"le plafond de l'effet {mots[1]}", mots[2], numero);
                        plafonds[(int)effet] = valeur;
                        break;
                    }
                    case CleDepart:
                        // Les noms se jugent après les objets, qui peuvent venir après la ligne.
                        PasDeuxFois(lignesDesReglages, cle, cle, numero);
                        motsDuDepart = mots;
                        ligneDuDepart = numero;
                        break;
                    default:
                        throw new ButinRefuse($"la clé « {cle} » est inconnue : un fichier d'objets n'a que des lignes {CleEmplacements}, {CleCouchesSansObjet}, {CleApercu}, {ClePoids}, {ClePlafond}, {CleDepart}, {CleGenre} et {CleObjet}", numero);
                }
            }

            if (emplacements == null)
            {
                throw new ButinRefuse($"la ligne {CleEmplacements} manque : elle nomme les emplacements des objets");
            }
            if (couchesSansObjet < 0)
            {
                throw new ButinRefuse($"le réglage {CleCouchesSansObjet} manque : les couches disponibles quand on ne porte rien");
            }
            if (apercu < 0)
            {
                throw new ButinRefuse($"le réglage {CleApercu} manque : les mesures de l'aperçu des couches");
            }
            for (int r = 0; r < poids.Length; r++)
            {
                if (poids[r] < 0)
                {
                    throw new ButinRefuse($"le {ClePoids} de la rareté {NomsDesRaretes[r]} manque : chaque rareté a le sien");
                }
            }
            for (int e = 0; e < plafonds.Length; e++)
            {
                if (plafonds[e] < 0)
                {
                    throw new ButinRefuse($"le {ClePlafond} de l'effet {NomsDesEffets[e]} manque : chaque effet a le sien");
                }
            }
            if (poids[0] + poids[1] + poids[2] == 0)
            {
                throw new ButinRefuse("les poids des raretés sont tous nuls : aucun objet ne pourrait être tiré");
            }

            var genres = new List<GenreDArme>();
            var lignesDesNomsDeGenre = new Dictionary<string, int>();
            foreach ((int numero, string ligne) in lignesDesGenres)
            {
                GenreDArme genre = LireGenre(ligne, numero);
                if (lignesDesNomsDeGenre.TryGetValue(genre.Nom, out int premiere))
                {
                    throw new ButinRefuse($"le genre « {genre.Nom} » est déclaré deux fois, déjà à la ligne {premiere} : chaque genre a le sien", numero);
                }
                lignesDesNomsDeGenre.Add(genre.Nom, numero);
                genres.Add(genre);
            }
            GenreDArme[] genresLus = genres.ToArray();

            // Un seul emplacement porte des genres : le héros n'en porte jamais deux.
            var lus = new List<Objet>();
            var lignesDesNoms = new Dictionary<string, int>();
            Objet? premierAGenre = null;
            foreach ((int numero, string ligne) in objets)
            {
                Objet objet = LireObjet(ligne, numero, emplacements, genresLus);
                if (lignesDesNoms.TryGetValue(objet.Nom, out int premiere))
                {
                    throw new ButinRefuse($"le nom « {objet.Nom} » est donné deux fois, déjà à la ligne {premiere} : chaque objet a le sien", numero);
                }
                if (objet.Genre != null)
                {
                    if (premierAGenre == null)
                    {
                        premierAGenre = objet;
                    }
                    else if (objet.Emplacement != premierAGenre.Emplacement)
                    {
                        throw new ButinRefuse(
                            $"l'objet {objet.Nom}, de l'emplacement {objet.Emplacement}, nomme un genre, comme l'objet {premierAGenre.Nom}, de l'emplacement " +
                            $"{premierAGenre.Emplacement}, à la ligne {premierAGenre.Ligne} : un seul emplacement porte des genres, le héros n'en porte jamais deux", numero);
                    }
                }
                lignesDesNoms.Add(objet.Nom, numero);
                lus.Add(objet);
            }
            if (lus.Count == 0)
            {
                throw new ButinRefuse("aucun objet : le butin n'a rien à tirer");
            }
            Objet[] tous = lus.ToArray();
            Objet[] depart = motsDuDepart == null ? tous : LireDepart(motsDuDepart, ligneDuDepart, tous);
            return new Butin(emplacements, couchesSansObjet, apercu, poids, plafonds, genresLus, premierAGenre?.Emplacement, tous, depart);
        }

        // « depart <nom> … » : des objets du fichier, chacun une fois ; le résultat suit l'ordre des objets.
        private static Objet[] LireDepart(string[] mots, int numero, Objet[] objets)
        {
            if (mots.Length < 2)
            {
                throw new ButinRefuse($"la ligne {CleDepart} ne nomme aucun objet", numero);
            }
            var nommes = new HashSet<string>();
            for (int i = 1; i < mots.Length; i++)
            {
                string nom = mots[i];
                bool connu = false;
                foreach (Objet objet in objets)
                {
                    if (objet.Nom == nom)
                    {
                        connu = true;
                        break;
                    }
                }
                if (!connu)
                {
                    throw new ButinRefuse($"l'objet « {nom} » de la ligne {CleDepart} est inconnu : le fichier ne le porte pas", numero);
                }
                if (!nommes.Add(nom))
                {
                    throw new ButinRefuse($"l'objet « {nom} » est nommé deux fois sur la ligne {CleDepart}", numero);
                }
            }
            var depart = new List<Objet>();
            foreach (Objet objet in objets)
            {
                if (nommes.Contains(objet.Nom))
                {
                    depart.Add(objet);
                }
            }
            return depart.ToArray();
        }

        // « genre <nom> : <donnée> <valeur> … » : les sept données, chacune une fois, dans l'ordre qu'on veut.
        private static GenreDArme LireGenre(string ligne, int numero)
        {
            int deuxPoints = ligne.IndexOf(Separateur);
            if (deuxPoints < 0)
            {
                throw new ButinRefuse($"la ligne {CleGenre} n'a pas de « {Separateur} » entre le nom du genre et ses données", numero);
            }
            string[] gauche = Mots(ligne.Substring(0, deuxPoints));
            if (gauche.Length != 2)
            {
                throw new ButinRefuse(gauche.Length < 2
                    ? $"le {CleGenre} n'a pas de nom : « {CleGenre} <nom> : … »"
                    : $"le nom du genre tient en un mot, sans espace : « {string.Join(" ", gauche, 1, gauche.Length - 1)} »", numero);
            }
            string nom = gauche[1];
            if (!EstUnNom(nom))
            {
                throw new ButinRefuse($"le nom de genre « {nom} » est mal écrit : des lettres, des chiffres, des tirets et des tirets bas", numero);
            }

            string[] mots = Mots(ligne.Substring(deuxPoints + 1));
            var nombres = new decimal[DonneesDUnGenre.Length - 1];
            var lues = new bool[DonneesDUnGenre.Length];
            bool enchaine = false;
            for (int m = 0; m < mots.Length; m += 2)
            {
                string donnee = mots[m];
                int indice = Array.IndexOf(DonneesDUnGenre, donnee);
                if (indice < 0)
                {
                    throw new ButinRefuse($"la donnée « {donnee} » du genre {nom} est inconnue : un genre a {string.Join(", ", DonneesDUnGenre)}", numero);
                }
                if (lues[indice])
                {
                    throw new ButinRefuse($"la donnée {donnee} du genre {nom} est donnée deux fois", numero);
                }
                if (m + 1 >= mots.Length)
                {
                    throw new ButinRefuse($"la donnée {donnee} du genre {nom} est sans valeur", numero);
                }
                string ecrit = mots[m + 1];
                if (donnee == DonneeEnchaine)
                {
                    if (ecrit != "oui" && ecrit != "non")
                    {
                        throw new ButinRefuse($"la donnée {donnee} du genre {nom} vaut « {ecrit} » : elle vaut oui ou non", numero);
                    }
                    enchaine = ecrit == "oui";
                }
                else
                {
                    decimal valeur = LireDecimalExact(ecrit, $"la donnée {donnee} du genre {nom}", numero);
                    if (valeur <= 0)
                    {
                        throw new ButinRefuse($"la donnée {donnee} du genre {nom} vaut {ecrit} : elle vaut plus que 0", numero);
                    }
                    if (donnee == DonneeDemiAngle && valeur > DemiAngleMaximal)
                    {
                        throw new ButinRefuse($"la donnée {donnee} du genre {nom} vaut {ecrit} : un demi-angle va de 0 exclu à 180 compris", numero);
                    }
                    nombres[indice] = valeur;
                }
                lues[indice] = true;
            }
            for (int d = 0; d < DonneesDUnGenre.Length; d++)
            {
                if (!lues[d])
                {
                    throw new ButinRefuse($"la donnée {DonneesDUnGenre[d]} du genre {nom} manque : un genre a ses sept données", numero);
                }
            }
            return new GenreDArme(nom, nombres[0], nombres[1], nombres[2], nombres[3], nombres[4], nombres[5], enchaine, numero);
        }

        // « objet <nom> : <emplacement> <rareté> couches <n> [<effet> <valeur>] [genre <nom>] », le genre avant ou
        // après l'effet.
        private static Objet LireObjet(string ligne, int numero, string[] emplacements, GenreDArme[] genres)
        {
            int deuxPoints = ligne.IndexOf(Separateur);
            if (deuxPoints < 0)
            {
                throw new ButinRefuse($"l'objet n'a pas de « {Separateur} » entre son nom et ce qu'il est", numero);
            }
            string[] gauche = Mots(ligne.Substring(0, deuxPoints));
            if (gauche.Length != 2)
            {
                throw new ButinRefuse(gauche.Length < 2
                    ? "l'objet n'a pas de nom : « objet <nom> : … »"
                    : $"le nom de l'objet tient en un mot, sans espace : « {string.Join(" ", gauche, 1, gauche.Length - 1)} »", numero);
            }
            string nom = gauche[1];
            if (!EstUnNom(nom))
            {
                throw new ButinRefuse($"le nom « {nom} » est mal écrit : des lettres, des chiffres, des tirets et des tirets bas", numero);
            }

            string[] mots = Mots(ligne.Substring(deuxPoints + 1));
            if (mots.Length < 2)
            {
                throw new ButinRefuse($"l'objet {nom} ne dit pas son emplacement et sa rareté : « objet {nom} : <emplacement> <rareté> {MotCouches} <n> »", numero);
            }
            int indice = Array.IndexOf(emplacements, mots[0]);
            if (indice < 0)
            {
                throw new ButinRefuse($"l'emplacement « {mots[0]} » de l'objet {nom} est inconnu : le fichier nomme {string.Join(", ", emplacements)}", numero);
            }
            Rarete rarete = LireRarete(mots[1], $"de l'objet {nom}", numero);
            if (mots.Length < 3 || mots[2] != MotCouches)
            {
                throw new ButinRefuse($"l'objet {nom} ne dit pas ses couches : « {MotCouches} <n> » suit sa rareté", numero);
            }
            if (mots.Length < 4)
            {
                throw new ButinRefuse($"les {MotCouches} de l'objet {nom} sont sans valeur", numero);
            }
            int couches = LireEntier(mots[3], $"les {MotCouches} de l'objet {nom}", numero);
            if (couches < 0)
            {
                throw new ButinRefuse($"les {MotCouches} de l'objet {nom} valent {couches} : un objet rend 0 couche ou plus, jamais négatif", numero);
            }

            TypeDEffet? effet = null;
            double valeur = 0;
            GenreDArme? genre = null;
            for (int m = 4; m < mots.Length; m += 2)
            {
                if (mots[m] == CleGenre)
                {
                    if (m + 1 >= mots.Length)
                    {
                        throw new ButinRefuse($"le {CleGenre} de l'objet {nom} est sans nom : « {CleGenre} <nom> »", numero);
                    }
                    string nomme = mots[m + 1];
                    GenreDArme? trouve = TrouverGenre(genres, nomme);
                    if (trouve == null)
                    {
                        string declares = genres.Length == 0 ? "le fichier n'en déclare aucun" : "le fichier déclare " + string.Join(", ", Array.ConvertAll(genres, g => g.Nom));
                        throw new ButinRefuse($"le genre « {nomme} » de l'objet {nom} est inconnu : {declares}", numero);
                    }
                    if (genre != null)
                    {
                        throw new ButinRefuse($"l'objet {nom} nomme deux genres ({genre.Nom} et {nomme}) : un objet en nomme au plus un", numero);
                    }
                    genre = trouve;
                    continue;
                }
                TypeDEffet lu = LireEffet(mots[m], $"de l'objet {nom}", numero);
                if (effet != null)
                {
                    throw new ButinRefuse($"l'objet {nom} porte deux effets ({Nom(effet.Value)} et {mots[m]}) : un objet en porte au plus un", numero);
                }
                if (m + 1 >= mots.Length)
                {
                    throw new ButinRefuse($"l'effet {mots[m]} de l'objet {nom} est sans valeur", numero);
                }
                string ecrit = mots[m + 1];
                valeur = LireDecimal(ecrit, $"la valeur de l'effet {mots[m]} de l'objet {nom}", numero);
                if (valeur < 0)
                {
                    throw new ButinRefuse($"l'effet {mots[m]} de l'objet {nom} vaut {ecrit} : un effet ajoute, il ne retire jamais (aucun malus)", numero);
                }
                VerifierLesCrans(lu, valeur, $"l'effet {mots[m]} de l'objet {nom}", ecrit, numero);
                effet = lu;
            }
            return new Objet(nom, mots[0], indice, rarete, couches, effet, valeur, genre, numero);
        }

        private static string[] LireEmplacements(string[] mots, int numero)
        {
            if (mots.Length < 2)
            {
                throw new ButinRefuse($"la ligne {CleEmplacements} ne nomme aucun emplacement", numero);
            }
            var noms = new string[mots.Length - 1];
            for (int i = 1; i < mots.Length; i++)
            {
                string nom = mots[i];
                if (!EstUnNom(nom))
                {
                    throw new ButinRefuse($"l'emplacement « {nom} » est mal écrit : des lettres, des chiffres, des tirets et des tirets bas", numero);
                }
                if (Array.IndexOf(noms, nom, 0, i - 1) >= 0)
                {
                    throw new ButinRefuse($"l'emplacement « {nom} » est nommé deux fois", numero);
                }
                noms[i - 1] = nom;
            }
            return noms;
        }

        // Un réglage d'un seul nombre entier, au moins 1.
        private static int LireAuMoinsUn(string[] mots, int numero, string domaine)
        {
            if (mots.Length != 2)
            {
                throw new ButinRefuse($"{mots[0]} attend un seul nombre", numero);
            }
            int valeur = LireEntier(mots[1], mots[0], numero);
            if (valeur < 1)
            {
                throw new ButinRefuse($"{mots[0]} vaut {valeur} : {domaine}", numero);
            }
            return valeur;
        }

        private static Rarete LireRaretePourUnReglage(string[] mots, int numero)
        {
            if (mots.Length != 3)
            {
                throw new ButinRefuse($"{ClePoids} attend une rareté et un seul nombre : « {ClePoids} <rareté> <n> »", numero);
            }
            return LireRarete(mots[1], $"de la ligne {ClePoids}", numero);
        }

        private static TypeDEffet LireEffetPourUnReglage(string[] mots, int numero)
        {
            if (mots.Length != 3)
            {
                throw new ButinRefuse($"{ClePlafond} attend un effet et un seul nombre : « {ClePlafond} <effet> <valeur> »", numero);
            }
            return LireEffet(mots[1], $"de la ligne {ClePlafond}", numero);
        }

        private static int LirePoids(string mot, string rarete, int numero)
        {
            int valeur = LireEntier(mot, $"le poids de la rareté {rarete}", numero);
            if (valeur < 0)
            {
                throw new ButinRefuse($"le poids de la rareté {rarete} vaut {valeur} : il est positif ou nul, jamais négatif", numero);
            }
            return valeur;
        }

        private static Rarete LireRarete(string mot, string dequoi, int numero)
        {
            int indice = Array.IndexOf(NomsDesRaretes, mot);
            if (indice < 0)
            {
                throw new ButinRefuse($"la rareté « {mot} » {dequoi} est inconnue : {string.Join(", ", NomsDesRaretes)}", numero);
            }
            return (Rarete)indice;
        }

        private static TypeDEffet LireEffet(string mot, string dequoi, int numero)
        {
            int indice = Array.IndexOf(NomsDesEffets, mot);
            if (indice < 0)
            {
                throw new ButinRefuse($"l'effet « {mot} » {dequoi} est inconnu : {string.Join(", ", NomsDesEffets)}", numero);
            }
            return (TypeDEffet)indice;
        }

        // Un nombre entier, signe moins compris : le domaine se juge ensuite, pour que le refus dise « négatif ».
        private static int LireEntier(string mot, string dequoi, int numero)
        {
            if (!Entier.IsMatch(mot) || !int.TryParse(mot, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int valeur))
            {
                throw new ButinRefuse($"{dequoi} : « {mot} » n'est pas un nombre entier", numero);
            }
            return valeur;
        }

        // Un nombre décimal écrit avec un point, quelle que soit la langue de la machine.
        private static double LireDecimal(string mot, string dequoi, int numero)
        {
            if (!Decimal.IsMatch(mot)
                || !double.TryParse(mot, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double valeur)
                || double.IsInfinity(valeur))
            {
                throw new ButinRefuse($"{dequoi} : « {mot} » n'est pas un nombre, écrit en chiffres avec un point décimal", numero);
            }
            return valeur;
        }

        // Un nombre décimal exact, écrit avec un point : une durée lue garde ses chiffres, sans arrondi binaire.
        private static decimal LireDecimalExact(string mot, string dequoi, int numero)
        {
            if (!Decimal.IsMatch(mot)
                || !decimal.TryParse(mot, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal valeur))
            {
                throw new ButinRefuse($"{dequoi} : « {mot} » n'est pas un nombre, écrit en chiffres avec un point décimal", numero);
            }
            return valeur;
        }

        // La charge de l'ultime se compte en crans entiers.
        private static void VerifierLesCrans(TypeDEffet effet, double valeur, string dequoi, string ecrit, int numero)
        {
            if (effet == TypeDEffet.Ultime && Math.Floor(valeur) != valeur)
            {
                throw new ButinRefuse($"{dequoi} vaut {ecrit} : l'ultime se compte en nombre entier de crans", numero);
            }
        }

        private static void PasDeuxFois(Dictionary<string, int> lignes, string cle, string nom, int numero)
        {
            if (lignes.TryGetValue(cle, out int premiere))
            {
                throw new ButinRefuse($"{nom} est donné deux fois, déjà à la ligne {premiere}", numero);
            }
            lignes.Add(cle, numero);
        }

        private static string[] Mots(string texte) => texte.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        private static bool EstUnNom(string mot)
        {
            if (mot.Length == 0)
            {
                return false;
            }
            foreach (char c in mot)
            {
                if (!char.IsLetterOrDigit(c) && c != '-' && c != '_')
                {
                    return false;
                }
            }
            return true;
        }
    }
}
