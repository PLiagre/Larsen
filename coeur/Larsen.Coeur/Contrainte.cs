using System;
using System.Collections.Generic;

namespace Larsen.Coeur
{
    /// <summary>Ce qu'une contrainte durcit : un seul effet chiffré, parmi quatre.</summary>
    public enum EffetDeContrainte
    {
        /// <summary>Un facteur plus grand que 1 sur la vie des ennemis des salles et de chaque phase du boss.</summary>
        VieDesEnnemis,

        /// <summary>Des points entiers, au moins 1, ajoutés à chaque coup qui retire de la vie au héros.</summary>
        DegatsRecus,

        /// <summary>Les points, un entier positif ou nul, que la halte rend au lieu de la vie pleine.</summary>
        SoinDeLaHalte,

        /// <summary>Un facteur entre 0 et 1 exclus sur le délai de chaque vague sauf la première.</summary>
        DelaiDesVagues,
    }

    /// <summary>
    /// Une contrainte du fichier de run : son nom, son effet, sa valeur et la ligne du texte qui la déclare, comptée à
    /// partir de 1. Une contrainte lue est valide : sa valeur change quelque chose et tient dans les bornes de son effet.
    /// </summary>
    public sealed class Contrainte
    {
        private static readonly string[] NomsDesEffets = { "vie-des-ennemis", "degats-recus", "soin-de-la-halte", "delai-des-vagues" };

        public string Nom { get; }

        public EffetDeContrainte Effet { get; }

        /// <summary>Un facteur pour la vie et les délais ; des points entiers pour les dégâts et le soin.</summary>
        public decimal Valeur { get; }

        public int Ligne { get; }

        internal Contrainte(string nom, EffetDeContrainte effet, decimal valeur, int ligne)
        {
            Nom = nom;
            Effet = effet;
            Valeur = valeur;
            Ligne = ligne;
        }

        /// <summary>Le nom d'un effet tel que le fichier de run l'écrit.</summary>
        public static string NomDeLEffet(EffetDeContrainte effet) => NomsDesEffets[(int)effet];

        /// <summary>Les noms des quatre effets, dans l'ordre de l'énumération.</summary>
        public static IReadOnlyList<string> Effets => NomsDesEffets;

        /// <summary>L'effet que ce mot nomme ; faux s'il n'en nomme aucun.</summary>
        public static bool LireLEffet(string mot, out EffetDeContrainte effet)
        {
            int indice = Array.IndexOf(NomsDesEffets, mot);
            effet = (EffetDeContrainte)Math.Max(indice, 0);
            return indice >= 0;
        }

        /// <summary>Vrai si l'effet se chiffre par un facteur ; faux s'il se chiffre en points entiers.</summary>
        public static bool EstUnFacteur(EffetDeContrainte effet) => effet == EffetDeContrainte.VieDesEnnemis || effet == EffetDeContrainte.DelaiDesVagues;
    }

    /// <summary>
    /// Les quatre chiffres d'une run, d'après les contraintes qu'elle a prises, et le seul endroit où ils s'appliquent :
    /// le facteur de vie des ennemis, les points ajoutés à un coup reçu, le soin de la halte et le facteur de délai des
    /// vagues. Sans contrainte : facteur 1, 0 point, la vie pleine (<c>null</c>), facteur 1, et rien ne change. Les
    /// facteurs sont des décimaux exacts : 250 points fois 1,5 font 375, sans erreur d'arrondi binaire.
    /// </summary>
    public sealed class ChiffresDesContraintes
    {
        /// <summary>Les chiffres d'une run sans contrainte.</summary>
        public static ChiffresDesContraintes Aucune { get; } = new ChiffresDesContraintes(new Contrainte[0]);

        /// <summary>Le facteur sur la vie des ennemis, 1 ou plus.</summary>
        public decimal FacteurDeVie { get; } = 1m;

        /// <summary>Les points ajoutés à chaque coup qui retire de la vie au héros, 0 ou plus.</summary>
        public int DegatsEnPlus { get; }

        /// <summary>Les points que la halte rend ; <c>null</c> quand elle rend la vie pleine.</summary>
        public int? SoinDeLaHalte { get; }

        /// <summary>Le facteur sur le délai des vagues, plus grand que 0 et au plus 1.</summary>
        public decimal FacteurDeDelai { get; } = 1m;

        /// <summary>Les chiffres des contraintes <paramref name="prises"/> ; deux contraintes du même effet sont refusées.</summary>
        public ChiffresDesContraintes(IEnumerable<Contrainte> prises)
        {
            if (prises == null)
            {
                throw new ArgumentNullException(nameof(prises));
            }
            var vus = new Contrainte?[Contrainte.Effets.Count];
            foreach (Contrainte contrainte in prises)
            {
                if (contrainte == null)
                {
                    throw new ArgumentNullException(nameof(prises), "une contrainte prise est nulle");
                }
                Contrainte? deja = vus[(int)contrainte.Effet];
                if (deja != null)
                {
                    throw new ArgumentException($"{deja.Nom} et {contrainte.Nom} portent toutes deux l'effet {Contrainte.NomDeLEffet(contrainte.Effet)}", nameof(prises));
                }
                vus[(int)contrainte.Effet] = contrainte;
                switch (contrainte.Effet)
                {
                    case EffetDeContrainte.VieDesEnnemis:
                        FacteurDeVie = contrainte.Valeur;
                        break;
                    case EffetDeContrainte.DegatsRecus:
                        DegatsEnPlus = (int)contrainte.Valeur;
                        break;
                    case EffetDeContrainte.SoinDeLaHalte:
                        SoinDeLaHalte = (int)contrainte.Valeur;
                        break;
                    default:
                        FacteurDeDelai = contrainte.Valeur;
                        break;
                }
            }
        }

        /// <summary>La vie <paramref name="vie"/> d'un ennemi ou d'une phase du boss, durcie par le facteur de vie.</summary>
        public int VieEndurcie(int vie) => VieEndurcie(vie, FacteurDeVie);

        /// <summary>Le délai <paramref name="apres"/> d'une vague qui n'est pas la première, pressé par le facteur de délai.</summary>
        public int DelaiPresse(int apres) => DelaiPresse(apres, FacteurDeDelai);

        /// <summary>
        /// Ce que coûte au héros un coup de <paramref name="points"/> : les points en plus s'ajoutent à un coup qui retire
        /// de la vie, jamais à un coup qui ne coûte rien (paré, renvoyé, traversé).
        /// </summary>
        public int DegatsRecus(int points)
        {
            if (points < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(points), points, "un coup coûte des points positifs ou nuls");
            }
            return points == 0 ? 0 : points + DegatsEnPlus;
        }

        /// <summary>La vie <paramref name="vie"/> fois le facteur <paramref name="facteur"/> (1 ou plus), arrondie au point supérieur.</summary>
        public static int VieEndurcie(int vie, decimal facteur)
        {
            if (vie < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(vie), vie, "une vie est positive ou nulle");
            }
            if (facteur < 1m)
            {
                throw new ArgumentOutOfRangeException(nameof(facteur), facteur, "le facteur de vie vaut 1 ou plus : une contrainte ne rend jamais un ennemi plus fragile");
            }
            return (int)decimal.Ceiling(vie * facteur);
        }

        /// <summary>
        /// Le délai <paramref name="apres"/> fois le facteur <paramref name="facteur"/> (plus grand que 0, au plus 1),
        /// arrondi au temps entier supérieur et jamais sous 1. Un délai nul reste nul, une contrainte ne rallongeant jamais
        /// une attente ; -1, une vague sans délai, reste -1.
        /// </summary>
        public static int DelaiPresse(int apres, decimal facteur)
        {
            if (apres < -1)
            {
                throw new ArgumentOutOfRangeException(nameof(apres), apres, "un délai est positif ou nul, ou -1 sans délai");
            }
            if (facteur <= 0m || facteur > 1m)
            {
                throw new ArgumentOutOfRangeException(nameof(facteur), facteur, "le facteur de délai est plus grand que 0 et vaut au plus 1");
            }
            if (apres <= 0)
            {
                return apres;
            }
            return Math.Max(1, (int)decimal.Ceiling(apres * facteur));
        }
    }
}
