using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Larsen.Coeur
{
    /// <summary>
    /// L'état d'un joueur entre deux runs : son répertoire, les objets que le seuil peut lui donner, et les
    /// objets qu'il garde, que la run suivante part en portant. Les gardés font partie du répertoire, au plus un
    /// par emplacement. Les deux listes suivent l'ordre des objets du butin. Il compte aussi les victoires du joueur
    /// et porte les contraintes qu'il a prises pour sa prochaine run, dans l'ordre où il les a prises, et le lieu qu'il a
    /// choisi pour elle. L'état s'écrit et se relit comme un texte, sans rien corriger en silence.
    /// </summary>
    /// <remarks>
    /// Le format est écrit dans docs/REGLES.md, section « Le butin », sous-section « Le répertoire ».
    /// </remarks>
    public sealed class EtatDuJoueur
    {
        public const string CleConnu = "connu";
        public const string CleGarde = "garde";
        public const string CleVictoires = "victoires";
        public const string CleContrainte = "contrainte";
        public const string CleLieu = "lieu";

        private readonly Objet[] _repertoire;
        private readonly Objet[] _gardes;
        private readonly string[] _contraintes;

        public Butin Butin { get; }

        /// <summary>Les objets connus, dans l'ordre du butin, jamais vide ; les objets gardés en font partie.</summary>
        public IReadOnlyList<Objet> Repertoire => _repertoire;

        /// <summary>Les objets gardés, dans l'ordre du butin, au plus un par emplacement, chacun connu.</summary>
        public IReadOnlyList<Objet> Gardes => _gardes;

        /// <summary>Le nombre de runs où le joueur a vaincu le boss, positif ou nul.</summary>
        public int Victoires { get; }

        /// <summary>Les noms des contraintes prises pour la prochaine run, dans l'ordre donné ; aucune sans victoire.</summary>
        public IReadOnlyList<string> Contraintes => _contraintes;

        /// <summary>
        /// Le nom du lieu choisi pour la prochaine run ; <c>null</c> quand aucun n'est choisi : la run part dans le premier
        /// lieu du fichier de run.
        /// </summary>
        public string? Lieu { get; }

        /// <summary>
        /// Un état du butin donné, sans victoire ni contrainte. Ce qui est faux est une faute de l'appelant : un objet
        /// nul ou d'un autre butin, un répertoire vide, un objet donné deux fois, un gardé hors du répertoire, deux
        /// gardés du même emplacement.
        /// </summary>
        public EtatDuJoueur(Butin butin, IEnumerable<Objet> repertoire, IEnumerable<Objet> gardes)
            : this(butin, repertoire, gardes, 0, new string[0])
        {
        }

        /// <summary>
        /// Un état du butin donné, avec ses victoires et les contraintes prises. En plus des fautes de l'autre
        /// constructeur : des victoires négatives, une liste de contraintes nulle, une contrainte nulle, mal écrite
        /// (un nom s'écrit en lettres, chiffres, tirets et tirets bas) ou donnée deux fois, une contrainte sans
        /// victoire (on ne prend une contrainte qu'après le premier boss vaincu). Aucun lieu n'est choisi.
        /// </summary>
        public EtatDuJoueur(Butin butin, IEnumerable<Objet> repertoire, IEnumerable<Objet> gardes, int victoires, IEnumerable<string> contraintes)
            : this(butin, repertoire, gardes, victoires, contraintes, null)
        {
        }

        /// <summary>
        /// Un état du butin donné, avec ses victoires, les contraintes prises et le lieu choisi (<c>null</c> : aucun). En plus
        /// des fautes de l'autre constructeur : un lieu mal écrit (un nom s'écrit en lettres, chiffres, tirets et tirets bas).
        /// </summary>
        public EtatDuJoueur(Butin butin, IEnumerable<Objet> repertoire, IEnumerable<Objet> gardes, int victoires, IEnumerable<string> contraintes, string? lieu)
        {
            if (lieu != null && !PlanDeRun.EstUnNom(lieu))
            {
                throw new ArgumentException($"le lieu « {lieu} » est mal écrit : {RegleDUnNom}", nameof(lieu));
            }
            Lieu = lieu;
            Butin = butin ?? throw new ArgumentNullException(nameof(butin));
            if (repertoire == null)
            {
                throw new ArgumentNullException(nameof(repertoire));
            }
            if (gardes == null)
            {
                throw new ArgumentNullException(nameof(gardes));
            }
            var connus = new List<Objet>();
            foreach (Objet objet in repertoire)
            {
                VerifierUnObjet(butin, objet, connus, nameof(repertoire), "le répertoire");
                connus.Add(objet);
            }
            if (connus.Count == 0)
            {
                throw new ArgumentException("le répertoire est vide : un joueur connaît au moins un objet", nameof(repertoire));
            }
            var gardesRecus = new List<Objet>();
            var emplacements = new Objet?[butin.Emplacements.Count];
            foreach (Objet objet in gardes)
            {
                VerifierUnObjet(butin, objet, gardesRecus, nameof(gardes), "les gardés");
                if (!Contient(connus, objet))
                {
                    throw new ArgumentException($"l'objet gardé {objet.Nom} n'est pas dans le répertoire : on ne garde que ce qu'on connaît", nameof(gardes));
                }
                Objet? deja = emplacements[objet.IndiceDeLEmplacement];
                if (deja != null)
                {
                    throw new ArgumentException($"deux objets gardés pour l'emplacement {objet.Emplacement} : {deja.Nom} et {objet.Nom}", nameof(gardes));
                }
                emplacements[objet.IndiceDeLEmplacement] = objet;
                gardesRecus.Add(objet);
            }
            _repertoire = DansLOrdreDuButin(butin, connus);
            _gardes = DansLOrdreDuButin(butin, gardesRecus);
            if (victoires < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(victoires), victoires, "les victoires sont positives ou nulles");
            }
            if (contraintes == null)
            {
                throw new ArgumentNullException(nameof(contraintes));
            }
            var prises = new List<string>();
            foreach (string nom in contraintes)
            {
                if (nom == null)
                {
                    throw new ArgumentNullException(nameof(contraintes), "les contraintes contiennent un nom nul");
                }
                if (!PlanDeRun.EstUnNom(nom))
                {
                    throw new ArgumentException($"la contrainte « {nom} » est mal écrite : {RegleDUnNom}", nameof(contraintes));
                }
                if (prises.Contains(nom))
                {
                    throw new ArgumentException($"la contrainte {nom} est donnée deux fois", nameof(contraintes));
                }
                prises.Add(nom);
            }
            if (prises.Count > 0 && victoires == 0)
            {
                throw new ArgumentException($"la contrainte {prises[0]} est prise sans victoire : {RegleDesVictoires}", nameof(contraintes));
            }
            Victoires = victoires;
            _contraintes = prises.ToArray();
        }

        /// <summary>L'état de la première run : le répertoire est le départ du butin, rien n'est gardé.</summary>
        public static EtatDuJoueur Depart(Butin butin)
        {
            if (butin == null)
            {
                throw new ArgumentNullException(nameof(butin));
            }
            return new EtatDuJoueur(butin, butin.Depart, new Objet[0]);
        }

        /// <summary>
        /// Un état neuf, du même répertoire, des mêmes gardés et des mêmes victoires, qui porte exactement ces
        /// contraintes ; une liste vide les retire toutes. Les refus sont ceux du constructeur.
        /// </summary>
        public EtatDuJoueur Prendre(IEnumerable<string> noms)
        {
            if (noms == null)
            {
                throw new ArgumentNullException(nameof(noms));
            }
            return new EtatDuJoueur(Butin, _repertoire, _gardes, Victoires, noms, Lieu);
        }

        /// <summary>
        /// Un état neuf, du même répertoire, des mêmes gardés, des mêmes victoires et des mêmes contraintes, qui a choisi le
        /// lieu <paramref name="nom"/> pour sa prochaine run ; <c>null</c> retire le choix. Un nom mal écrit est refusé ; la
        /// run juge s'il est déclaré par son fichier de run.
        /// </summary>
        public EtatDuJoueur ChoisirLeLieu(string? nom) => new EtatDuJoueur(Butin, _repertoire, _gardes, Victoires, _contraintes, nom);

        /// <summary>Vrai si l'objet est dans le répertoire ; la recherche se fait par identité.</summary>
        public bool Connait(Objet objet) => Contient(_repertoire, objet);

        /// <summary>
        /// Écrit l'état : une ligne par objet connu, dans l'ordre du butin, <c>garde &lt;nom&gt;</c> pour un objet
        /// gardé et <c>connu &lt;nom&gt;</c> pour un autre ; puis <c>victoires &lt;n&gt;</c> au-dessus de 0 victoire ;
        /// puis <c>contrainte &lt;nom&gt;</c> par contrainte prise, dans l'ordre ; puis <c>lieu &lt;nom&gt;</c> quand un lieu
        /// est choisi. Chaque ligne finit par un saut de ligne.
        /// </summary>
        public string Ecrire()
        {
            var texte = new StringBuilder();
            foreach (Objet objet in _repertoire)
            {
                texte.Append(Contient(_gardes, objet) ? CleGarde : CleConnu).Append(' ').Append(objet.Nom).Append('\n');
            }
            if (Victoires > 0)
            {
                texte.Append(CleVictoires).Append(' ').Append(Victoires.ToString(CultureInfo.InvariantCulture)).Append('\n');
            }
            foreach (string nom in _contraintes)
            {
                texte.Append(CleContrainte).Append(' ').Append(nom).Append('\n');
            }
            if (Lieu != null)
            {
                texte.Append(CleLieu).Append(' ').Append(Lieu).Append('\n');
            }
            return texte.ToString();
        }

        /// <summary>Relit un état écrit par <see cref="Ecrire"/> pour ce butin, ou le refuse avec sa raison et sa ligne.</summary>
        public static EtatDuJoueur Lire(string texte, Butin butin) => LireLEtat(texte, butin, null);

        /// <summary>
        /// Relit un état comme <see cref="Lire(string, Butin)"/>, et refuse en plus, avec sa ligne, une contrainte ou un lieu
        /// que <paramref name="plan"/> ne déclare pas.
        /// </summary>
        public static EtatDuJoueur Lire(string texte, Butin butin, PlanDeRun plan)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }
            return LireLEtat(texte, butin, plan);
        }

        // Le cœur de la lecture ; il retient la ligne de chaque contrainte et du lieu pour refuser avec elle, et ne juge les
        // noms de contrainte et de lieu contre un plan que s'il est donné.
        private static EtatDuJoueur LireLEtat(string texte, Butin butin, PlanDeRun? plan)
        {
            if (texte == null)
            {
                throw new ArgumentNullException(nameof(texte));
            }
            if (butin == null)
            {
                throw new ArgumentNullException(nameof(butin));
            }
            var connus = new List<Objet>();
            var gardes = new List<Objet>();
            var lignesDesNoms = new Dictionary<string, int>();
            var gardesParEmplacement = new Objet?[butin.Emplacements.Count];
            var lignesDesGardes = new int[butin.Emplacements.Count];
            int victoires = 0;
            int ligneDesVictoires = 0;
            var contraintes = new List<string>();
            var lignesDesContraintes = new List<int>();
            string? lieu = null;
            int ligneDuLieu = 0;
            bool utile = false;
            string[] lignes = texte.TrimStart('\uFEFF').Split('\n');
            for (int i = 0; i < lignes.Length; i++)
            {
                int numero = i + 1;
                string ligne = lignes[i].Trim();
                int diese = ligne.IndexOf('#');
                if (diese >= 0)
                {
                    ligne = ligne.Substring(0, diese);
                }
                string[] mots = ligne.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (mots.Length == 0)
                {
                    continue;
                }
                utile = true;
                string cle = mots[0];
                if (cle != CleConnu && cle != CleGarde && cle != CleVictoires && cle != CleContrainte && cle != CleLieu)
                {
                    throw new EtatRefuse($"la clé « {cle} » est inconnue : un état n'a que des lignes {CleConnu}, {CleGarde}, {CleVictoires}, {CleContrainte} et {CleLieu}", numero);
                }
                if (cle == CleVictoires)
                {
                    if (mots.Length < 2)
                    {
                        throw new EtatRefuse($"la ligne {cle} n'a pas de valeur : « {cle} <nombre> »", numero);
                    }
                    if (mots.Length > 2)
                    {
                        throw new EtatRefuse($"la ligne {cle} donne {mots.Length - 1} valeurs : une seule valeur par ligne", numero);
                    }
                    if (ligneDesVictoires > 0)
                    {
                        throw new EtatRefuse($"les victoires sont données deux fois, déjà à la ligne {ligneDesVictoires}", numero);
                    }
                    victoires = LesVictoires(mots[1], numero);
                    ligneDesVictoires = numero;
                    continue;
                }
                if (mots.Length < 2)
                {
                    throw new EtatRefuse($"la ligne {cle} n'a pas de nom : « {cle} <nom> »", numero);
                }
                if (mots.Length > 2)
                {
                    string choses = cle == CleContrainte ? "contraintes" : cle == CleLieu ? "lieux" : "objets";
                    throw new EtatRefuse($"la ligne {cle} nomme {mots.Length - 1} {choses} : un seul nom par ligne", numero);
                }
                string nom = mots[1];
                if (cle == CleLieu)
                {
                    if (!PlanDeRun.EstUnNom(nom))
                    {
                        throw new EtatRefuse($"le lieu « {nom} » est mal écrit : {RegleDUnNom}", numero);
                    }
                    if (ligneDuLieu > 0)
                    {
                        throw new EtatRefuse($"le lieu est donné deux fois, déjà à la ligne {ligneDuLieu}", numero);
                    }
                    lieu = nom;
                    ligneDuLieu = numero;
                    continue;
                }
                if (cle == CleContrainte)
                {
                    if (!PlanDeRun.EstUnNom(nom))
                    {
                        throw new EtatRefuse($"la contrainte « {nom} » est mal écrite : {RegleDUnNom}", numero);
                    }
                    int dejaVue = contraintes.IndexOf(nom);
                    if (dejaVue >= 0)
                    {
                        throw new EtatRefuse($"la contrainte « {nom} » est nommée deux fois, déjà à la ligne {lignesDesContraintes[dejaVue]}", numero);
                    }
                    contraintes.Add(nom);
                    lignesDesContraintes.Add(numero);
                    continue;
                }
                Objet? objet = butin.Trouver(nom);
                if (objet == null)
                {
                    throw new EtatRefuse($"l'objet « {nom} » est inconnu : le butin ne le porte pas", numero);
                }
                if (lignesDesNoms.TryGetValue(nom, out int premiere))
                {
                    throw new EtatRefuse($"l'objet « {nom} » est nommé deux fois, déjà à la ligne {premiere}", numero);
                }
                lignesDesNoms.Add(nom, numero);
                if (cle == CleGarde)
                {
                    Objet? deja = gardesParEmplacement[objet.IndiceDeLEmplacement];
                    if (deja != null)
                    {
                        throw new EtatRefuse($"deux objets gardés pour l'emplacement {objet.Emplacement} : {deja.Nom} (ligne {lignesDesGardes[objet.IndiceDeLEmplacement]}) et {nom}", numero);
                    }
                    gardesParEmplacement[objet.IndiceDeLEmplacement] = objet;
                    lignesDesGardes[objet.IndiceDeLEmplacement] = numero;
                    gardes.Add(objet);
                }
                connus.Add(objet);
            }
            if (!utile)
            {
                throw new EtatRefuse("l'état est vide : ni objet connu ni objet gardé");
            }
            if (connus.Count == 0)
            {
                throw new EtatRefuse($"aucun objet connu : un état a au moins une ligne {CleConnu} ou {CleGarde}");
            }
            if (contraintes.Count > 0 && victoires == 0)
            {
                throw new EtatRefuse($"la contrainte « {contraintes[0]} » est prise sans victoire : {RegleDesVictoires}", lignesDesContraintes[0]);
            }
            if (plan != null)
            {
                for (int i = 0; i < contraintes.Count; i++)
                {
                    if (plan.Trouver(contraintes[i]) == null)
                    {
                        throw new EtatRefuse($"la contrainte « {contraintes[i]} » n'est pas dans le fichier de run : il ne la déclare pas ({Declarees(plan)})", lignesDesContraintes[i]);
                    }
                }
                if (lieu != null && plan.TrouverLeLieu(lieu) == null)
                {
                    throw new EtatRefuse($"le lieu « {lieu} » n'est pas dans le fichier de run : il ne le déclare pas ({LieuxDeclares(plan)})", ligneDuLieu);
                }
            }
            return new EtatDuJoueur(butin, connus, gardes, victoires, contraintes, lieu);
        }

        private static string LieuxDeclares(PlanDeRun plan)
        {
            if (!plan.ALieux)
            {
                return "il n'en déclare aucun";
            }
            var noms = new List<string>();
            foreach (LieuDeRun lieu in plan.Lieux)
            {
                noms.Add(lieu.Nom!);
            }
            return "il déclare " + string.Join(", ", noms);
        }

        // Les victoires d'une ligne : un entier écrit en chiffres, que le signe moins rend négatif, donc refusé.
        private static int LesVictoires(string mot, int numero)
        {
            bool negatif = mot.Length > 0 && mot[0] == '-';
            string chiffres = negatif ? mot.Substring(1) : mot;
            bool lisible = chiffres.Length > 0;
            foreach (char c in chiffres)
            {
                lisible &= c >= '0' && c <= '9';
            }
            if (!lisible)
            {
                throw new EtatRefuse($"les victoires « {mot} » sont illisibles : un nombre entier écrit en chiffres, sans signe plus", numero);
            }
            if (negatif)
            {
                throw new EtatRefuse($"les victoires « {mot} » sont négatives : un nombre positif ou nul", numero);
            }
            if (!int.TryParse(chiffres, NumberStyles.None, CultureInfo.InvariantCulture, out int victoires))
            {
                throw new EtatRefuse($"les victoires « {mot} » sont illisibles : ce nombre est trop grand", numero);
            }
            return victoires;
        }

        private static string Declarees(PlanDeRun plan)
        {
            if (plan.Contraintes.Count == 0)
            {
                return "il n'en déclare aucune";
            }
            var noms = new List<string>();
            foreach (Contrainte contrainte in plan.Contraintes)
            {
                noms.Add(contrainte.Nom);
            }
            return "il déclare " + string.Join(", ", noms);
        }

        private const string RegleDUnNom = "un nom s'écrit en lettres, chiffres, tirets et tirets bas";

        private const string RegleDesVictoires = "on ne prend une contrainte qu'après le premier boss vaincu";

        // Un objet reçu doit exister, venir de ce butin et n'être pas déjà dans la liste en cours.
        private static void VerifierUnObjet(Butin butin, Objet objet, List<Objet> deja, string parametre, string liste)
        {
            if (objet == null)
            {
                throw new ArgumentNullException(parametre, $"{liste} contient un objet nul");
            }
            if (!Contient(butin.Objets, objet))
            {
                throw new ArgumentException($"l'objet {objet.Nom} de {liste} ne vient pas du butin de cet état", parametre);
            }
            if (Contient(deja, objet))
            {
                throw new ArgumentException($"l'objet {objet.Nom} est donné deux fois dans {liste}", parametre);
            }
        }

        // Les objets de la liste, dans l'ordre des objets du butin.
        private static Objet[] DansLOrdreDuButin(Butin butin, List<Objet> objets)
        {
            var rangees = new List<Objet>();
            foreach (Objet objet in butin.Objets)
            {
                if (Contient(objets, objet))
                {
                    rangees.Add(objet);
                }
            }
            return rangees.ToArray();
        }

        private static bool Contient(IReadOnlyList<Objet> objets, Objet objet)
        {
            foreach (Objet autre in objets)
            {
                if (ReferenceEquals(autre, objet))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
