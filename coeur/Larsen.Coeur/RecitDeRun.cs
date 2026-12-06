using System;
using System.Collections.Generic;
using System.Globalization;

namespace Larsen.Coeur
{
    /// <summary>
    /// Ce qu'une salle donne : l'objet de tout emplacement, au moins rare, de la première salle de la run ; l'objet
    /// d'un emplacement nommé ; ou du cuivre.
    /// </summary>
    public enum NatureDeRecompense
    {
        PremierObjet,
        Objet,
        Cuivre,
    }

    /// <summary>La récompense qu'une porte promet pour la salle qu'elle ouvre.</summary>
    public readonly struct RecompenseDePorte : IEquatable<RecompenseDePorte>
    {
        public NatureDeRecompense Nature { get; }

        /// <summary>L'emplacement de l'objet promis ; <c>null</c> pour le cuivre et le premier objet.</summary>
        public string? Emplacement { get; }

        private RecompenseDePorte(NatureDeRecompense nature, string? emplacement)
        {
            Nature = nature;
            Emplacement = emplacement;
        }

        public static RecompenseDePorte Cuivre => new RecompenseDePorte(NatureDeRecompense.Cuivre, null);

        public static RecompenseDePorte PremierObjet => new RecompenseDePorte(NatureDeRecompense.PremierObjet, null);

        public static RecompenseDePorte Objet(string emplacement) =>
            new RecompenseDePorte(NatureDeRecompense.Objet, emplacement ?? throw new ArgumentNullException(nameof(emplacement)));

        public bool Equals(RecompenseDePorte autre) => Nature == autre.Nature && Emplacement == autre.Emplacement;

        public override bool Equals(object? obj) => obj is RecompenseDePorte autre && Equals(autre);

        public override int GetHashCode() => ((int)Nature * 397) ^ (Emplacement?.GetHashCode() ?? 0);

        public static bool operator ==(RecompenseDePorte a, RecompenseDePorte b) => a.Equals(b);

        public static bool operator !=(RecompenseDePorte a, RecompenseDePorte b) => !a.Equals(b);

        public override string ToString()
        {
            switch (Nature)
            {
                case NatureDeRecompense.Cuivre:
                    return "cuivre";
                case NatureDeRecompense.Objet:
                    return "objet " + Emplacement;
                default:
                    return "objet de tout emplacement, au moins rare";
            }
        }
    }

    /// <summary>Où une porte mène : à la salle suivante, à la halte, à la fin de la run, ou au boss.</summary>
    public enum DestinationDePorte
    {
        Salle,
        Halte,
        Fin,
        Boss,
    }

    /// <summary>Une porte : où elle mène, et pour une salle, la récompense qu'elle promet.</summary>
    public sealed class PorteDeRun
    {
        public DestinationDePorte Destination { get; }

        /// <summary>La récompense promise ; <c>null</c> pour une porte vers la halte, vers la fin ou vers le boss.</summary>
        public RecompenseDePorte? Recompense { get; }

        private PorteDeRun(DestinationDePorte destination, RecompenseDePorte? recompense)
        {
            Destination = destination;
            Recompense = recompense;
        }

        public static PorteDeRun VersUneSalle(RecompenseDePorte recompense) => new PorteDeRun(DestinationDePorte.Salle, recompense);

        public static PorteDeRun VersLaHalte { get; } = new PorteDeRun(DestinationDePorte.Halte, null);

        public static PorteDeRun VersLaFin { get; } = new PorteDeRun(DestinationDePorte.Fin, null);

        /// <summary>La seule porte de la halte d'avant le boss : elle ne promet rien.</summary>
        public static PorteDeRun VersLeBoss { get; } = new PorteDeRun(DestinationDePorte.Boss, null);

        public override string ToString()
        {
            switch (Destination)
            {
                case DestinationDePorte.Halte:
                    return "vers la halte";
                case DestinationDePorte.Fin:
                    return "vers la fin";
                case DestinationDePorte.Boss:
                    return "vers le boss";
                default:
                    return Recompense.ToString()!;
            }
        }
    }

    /// <summary>
    /// Une salle nettoyée : sa série et son rang (comptés à partir de 0), son nom, ce que sa porte promettait, ce que
    /// le héros portait en y entrant, ce qu'elle a posé sur le seuil, le cuivre gagné, la bourse après elle, les
    /// portes proposées et celle qui a été prise.
    /// </summary>
    public sealed class SalleJouee
    {
        public int Serie { get; }

        public int Rang { get; }

        public string Nom { get; }

        public RecompenseDePorte Promesse { get; }

        /// <summary>Les objets portés quand la salle est nettoyée, avant que son objet soit posé.</summary>
        public IReadOnlyList<Objet> EquipementAvant { get; }

        /// <summary>L'objet posé sur le seuil ; <c>null</c> derrière une porte « cuivre », ou quand le tirage n'a rien rendu.</summary>
        public Objet? Donne { get; }

        /// <summary>Vrai si le héros porte l'objet posé quand il passe la porte.</summary>
        public bool Equipe { get; }

        public int CuivreGagne { get; }

        public int BourseApres { get; }

        public IReadOnlyList<PorteDeRun> Portes { get; }

        /// <summary>Le rang de la porte prise dans <see cref="Portes"/>.</summary>
        public int PorteChoisie { get; }

        public SalleJouee(int serie, int rang, string nom, RecompenseDePorte promesse, IReadOnlyList<Objet> equipementAvant, Objet? donne, bool equipe,
            int cuivreGagne, int bourseApres, IReadOnlyList<PorteDeRun> portes, int porteChoisie)
        {
            Serie = serie;
            Rang = rang;
            Nom = nom ?? throw new ArgumentNullException(nameof(nom));
            Promesse = promesse;
            EquipementAvant = equipementAvant ?? throw new ArgumentNullException(nameof(equipementAvant));
            Donne = donne;
            Equipe = equipe;
            CuivreGagne = cuivreGagne;
            BourseApres = bourseApres;
            Portes = portes ?? throw new ArgumentNullException(nameof(portes));
            PorteChoisie = porteChoisie;
        }
    }

    /// <summary>Un objet de l'étal et son prix.</summary>
    public readonly struct ObjetDEtal
    {
        public Objet Objet { get; }

        public int Prix { get; }

        public ObjetDEtal(Objet objet, int prix)
        {
            Objet = objet ?? throw new ArgumentNullException(nameof(objet));
            Prix = prix;
        }
    }

    /// <summary>Un geste accepté à l'étal : un achat, ou la reprise d'un achat.</summary>
    public enum NatureDOperation
    {
        Achat,
        Reprise,
    }

    /// <summary>Un achat ou une reprise : l'objet acheté ou rendu à l'étal, et le cuivre payé ou rendu.</summary>
    public readonly struct OperationDEtal
    {
        public NatureDOperation Nature { get; }

        public Objet Objet { get; }

        public int Prix { get; }

        public OperationDEtal(NatureDOperation nature, Objet objet, int prix)
        {
            Nature = nature;
            Objet = objet ?? throw new ArgumentNullException(nameof(objet));
            Prix = prix;
        }
    }

    /// <summary>
    /// Une halte : la série qu'elle suit (comptée à partir de 0), ce que le héros portait en y arrivant, l'étal tel
    /// qu'il a été dressé, les achats et les reprises acceptés dans l'ordre, la bourse au départ, les portes
    /// proposées et celle qui a été prise.
    /// </summary>
    public sealed class HalteJouee
    {
        public int ApresSerie { get; }

        public IReadOnlyList<Objet> EquipementEnArrivant { get; }

        public IReadOnlyList<ObjetDEtal> Etal { get; }

        public IReadOnlyList<OperationDEtal> Operations { get; }

        public int BourseEnPartant { get; }

        public IReadOnlyList<PorteDeRun> Portes { get; }

        public int PorteChoisie { get; }

        public HalteJouee(int apresSerie, IReadOnlyList<Objet> equipementEnArrivant, IReadOnlyList<ObjetDEtal> etal, IReadOnlyList<OperationDEtal> operations,
            int bourseEnPartant, IReadOnlyList<PorteDeRun> portes, int porteChoisie)
        {
            ApresSerie = apresSerie;
            EquipementEnArrivant = equipementEnArrivant ?? throw new ArgumentNullException(nameof(equipementEnArrivant));
            Etal = etal ?? throw new ArgumentNullException(nameof(etal));
            Operations = operations ?? throw new ArgumentNullException(nameof(operations));
            BourseEnPartant = bourseEnPartant;
            Portes = portes ?? throw new ArgumentNullException(nameof(portes));
            PorteChoisie = porteChoisie;
        }
    }

    /// <summary>
    /// Où en est une run racontée : en cours (au boss compris), finie (la porte de la fin passée, ou le boss vaincu),
    /// ou morte.
    /// </summary>
    public enum FinDeRun
    {
        EnCours,
        Finie,
        Morte,
    }

    /// <summary>
    /// Le récit d'une run : sa graine, ses salles nettoyées dans l'ordre, ses haltes, le boss dont la porte a été
    /// passée, comment elle s'est terminée, et ce qui restait au héros (bourse et équipement) à la fin ; puis l'état du
    /// joueur au départ (son répertoire, ce qu'il gardait), ce que la run a rencontré, ce que le héros portait à la fin
    /// et ce qu'il en garde ; enfin les victoires du joueur au départ, les contraintes que la run a prises et les poids
    /// des raretés qu'elle en tient, et le lieu où elle s'est jouée. <see cref="EpreuveDeLaRun"/> le juge contre le plan.
    /// </summary>
    public sealed class RecitDeRun
    {
        private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

        public ulong Graine { get; }

        public IReadOnlyList<SalleJouee> Salles { get; }

        public IReadOnlyList<HalteJouee> Haltes { get; }

        public FinDeRun Fin { get; }

        /// <summary>La série de la salle où le héros est tombé ; -1 s'il n'est pas tombé, ou s'il est tombé au boss.</summary>
        public int SerieDeLaMort { get; }

        /// <summary>Le nom de la salle où le héros est tombé ; <c>null</c> s'il n'est pas tombé, ou s'il est tombé au boss.</summary>
        public string? SalleDeLaMort { get; }

        public int BourseFinale { get; }

        public IReadOnlyList<Objet> EquipementFinal { get; }

        /// <summary>Le boss dont la porte a été passée ; <c>null</c> tant que la run n'est pas allée au boss.</summary>
        public string? Boss { get; }

        /// <summary>Le répertoire au départ de la run ; <c>null</c> quand le récit ne le dit pas : tout le butin est alors connu.</summary>
        public IReadOnlyList<Objet>? Repertoire { get; }

        /// <summary>Les objets gardés de la run d'avant, que le héros porte au départ.</summary>
        public IReadOnlyList<Objet> GardesAuDepart { get; }

        /// <summary>Les objets dressés à un étal hors du répertoire du départ.</summary>
        public IReadOnlyList<Objet> Rencontres { get; }

        /// <summary>Ce que le héros portait à la fin, avant que la mort le vide ; rien pour une run en cours.</summary>
        public IReadOnlyList<Objet> PorteALaFin { get; }

        /// <summary>Les objets que le héros garde de cette run.</summary>
        public IReadOnlyList<Objet> Gardes { get; }

        /// <summary>Les victoires du joueur au départ de la run.</summary>
        public int VictoiresAuDepart { get; }

        /// <summary>Les noms des contraintes que la run a prises à son départ, dans l'ordre de l'état du joueur.</summary>
        public IReadOnlyList<string> Contraintes { get; }

        /// <summary>
        /// Les poids des raretés de la run, rangés par <see cref="Rarete"/> ; <c>null</c> quand le récit ne les dit pas :
        /// ce sont alors ceux du fichier d'objets.
        /// </summary>
        public IReadOnlyList<int>? Poids { get; }

        /// <summary>Le nom du lieu où la run s'est jouée ; <c>null</c> quand le récit ne le dit pas, pour un plan sans lieu.</summary>
        public string? Lieu { get; }

        /// <summary>Vrai quand la run a vaincu son boss : elle est finie après avoir passé sa porte.</summary>
        public bool BossVaincu => Fin == FinDeRun.Finie && Boss != null;

        /// <summary>Le récit d'une run sans victoire au départ, sans contrainte, aux poids du fichier d'objets.</summary>
        public RecitDeRun(ulong graine, IReadOnlyList<SalleJouee> salles, IReadOnlyList<HalteJouee> haltes, FinDeRun fin, int serieDeLaMort, string? salleDeLaMort,
            int bourseFinale, IReadOnlyList<Objet> equipementFinal, string? boss = null, IReadOnlyList<Objet>? repertoire = null,
            IReadOnlyList<Objet>? gardesAuDepart = null, IReadOnlyList<Objet>? rencontres = null, IReadOnlyList<Objet>? porteALaFin = null,
            IReadOnlyList<Objet>? gardes = null)
            : this(graine, salles, haltes, fin, serieDeLaMort, salleDeLaMort, bourseFinale, equipementFinal, boss, repertoire, gardesAuDepart, rencontres, porteALaFin,
                gardes, 0, new string[0], null)
        {
        }

        /// <summary>
        /// Le récit d'une run, avec les victoires du joueur au départ, les contraintes prises et les poids des raretés, sans
        /// lieu nommé.
        /// </summary>
        public RecitDeRun(ulong graine, IReadOnlyList<SalleJouee> salles, IReadOnlyList<HalteJouee> haltes, FinDeRun fin, int serieDeLaMort, string? salleDeLaMort,
            int bourseFinale, IReadOnlyList<Objet> equipementFinal, string? boss, IReadOnlyList<Objet>? repertoire, IReadOnlyList<Objet>? gardesAuDepart,
            IReadOnlyList<Objet>? rencontres, IReadOnlyList<Objet>? porteALaFin, IReadOnlyList<Objet>? gardes, int victoiresAuDepart, IReadOnlyList<string> contraintes,
            IReadOnlyList<int>? poids)
            : this(graine, salles, haltes, fin, serieDeLaMort, salleDeLaMort, bourseFinale, equipementFinal, boss, repertoire, gardesAuDepart, rencontres, porteALaFin,
                gardes, victoiresAuDepart, contraintes, poids, null)
        {
        }

        /// <summary>Le récit d'une run, avec en plus le nom du lieu où elle s'est jouée ; <c>null</c> pour un plan sans lieu.</summary>
        public RecitDeRun(ulong graine, IReadOnlyList<SalleJouee> salles, IReadOnlyList<HalteJouee> haltes, FinDeRun fin, int serieDeLaMort, string? salleDeLaMort,
            int bourseFinale, IReadOnlyList<Objet> equipementFinal, string? boss, IReadOnlyList<Objet>? repertoire, IReadOnlyList<Objet>? gardesAuDepart,
            IReadOnlyList<Objet>? rencontres, IReadOnlyList<Objet>? porteALaFin, IReadOnlyList<Objet>? gardes, int victoiresAuDepart, IReadOnlyList<string> contraintes,
            IReadOnlyList<int>? poids, string? lieu)
        {
            Lieu = lieu;
            VictoiresAuDepart = victoiresAuDepart;
            Contraintes = contraintes ?? throw new ArgumentNullException(nameof(contraintes));
            Poids = poids;
            Graine = graine;
            Salles = salles ?? throw new ArgumentNullException(nameof(salles));
            Haltes = haltes ?? throw new ArgumentNullException(nameof(haltes));
            Fin = fin;
            SerieDeLaMort = serieDeLaMort;
            SalleDeLaMort = salleDeLaMort;
            BourseFinale = bourseFinale;
            EquipementFinal = equipementFinal ?? throw new ArgumentNullException(nameof(equipementFinal));
            Boss = boss;
            Repertoire = repertoire;
            GardesAuDepart = gardesAuDepart ?? new Objet[0];
            Rencontres = rencontres ?? new Objet[0];
            PorteALaFin = porteALaFin ?? new Objet[0];
            Gardes = gardes ?? new Objet[0];
        }

        /// <summary>
        /// Le récit en lignes de texte, dans l'ordre où la run s'est jouée : série par série, chaque salle avec sa
        /// promesse, ce qu'elle a donné, le cuivre et la bourse, puis ses portes et celle qui a été prise ; chaque
        /// halte avec son étal et ses prix, les achats et les reprises, puis ses portes ; le boss après la dernière
        /// halte, et son issue. Un objet d'étal hors du répertoire du départ est dit « nouveau » ; les objets gardés de la
        /// run d'avant ouvrent le récit et ceux que la run garde le ferment, seulement quand il y en a. Le lieu de la run
        /// ouvre le récit quand il a un nom. Deux récits égaux donnent les mêmes lignes.
        /// </summary>
        public IReadOnlyList<string> Lignes()
        {
            var lignes = new List<string>();
            if (Lieu != null)
            {
                lignes.Add($"lieu : {Lieu}");
            }
            if (GardesAuDepart.Count > 0)
            {
                lignes.Add($"porté au départ, gardé de la run d'avant : {Noms(GardesAuDepart)}");
            }
            int halte = 0;
            int serie = -1;
            foreach (SalleJouee salle in Salles)
            {
                if (salle.Serie != serie)
                {
                    if (serie >= 0)
                    {
                        while (halte < Haltes.Count && Haltes[halte].ApresSerie < salle.Serie)
                        {
                            AjouterLaHalte(lignes, Haltes[halte++], Repertoire);
                        }
                    }
                    serie = salle.Serie;
                    lignes.Add($"série {(serie + 1).ToString(Invariante)}");
                }
                AjouterLaSalle(lignes, salle);
            }
            while (halte < Haltes.Count)
            {
                AjouterLaHalte(lignes, Haltes[halte++], Repertoire);
            }
            if (Boss != null)
            {
                lignes.Add($"boss : {Boss}");
            }
            switch (Fin)
            {
                case FinDeRun.Finie:
                    if (Boss != null)
                    {
                        lignes.Add("boss : vaincu");
                    }
                    lignes.Add($"fin : la run est finie ; bourse {BourseFinale.ToString(Invariante)} ; porté : {Noms(EquipementFinal)}");
                    break;
                case FinDeRun.Morte when SalleDeLaMort == null && Boss != null:
                    lignes.Add($"mort face au boss {Boss} ; bourse {BourseFinale.ToString(Invariante)} ; porté : {Noms(EquipementFinal)}");
                    break;
                case FinDeRun.Morte:
                    lignes.Add($"mort dans {SalleDeLaMort} (série {(SerieDeLaMort + 1).ToString(Invariante)}) ; bourse {BourseFinale.ToString(Invariante)} ; porté : {Noms(EquipementFinal)}");
                    break;
                default:
                    lignes.Add(Boss != null ? "la run est au boss" : "la run est en cours");
                    break;
            }
            if (Gardes.Count > 0)
            {
                lignes.Add($"gardé pour la run suivante : {Noms(Gardes)}");
            }
            return lignes;
        }

        private static void AjouterLaSalle(List<string> lignes, SalleJouee salle)
        {
            string donne = salle.Donne == null ? "rien" : Decrire(salle.Donne) + (salle.Equipe ? ", équipé" : ", laissé");
            lignes.Add(
                $"  salle {(salle.Rang + 1).ToString(Invariante)} : {salle.Nom} ; promesse : {salle.Promesse} ; donné : {donne} ; " +
                $"+{salle.CuivreGagne.ToString(Invariante)} cuivre ; bourse {salle.BourseApres.ToString(Invariante)}");
            lignes.Add("    portes : " + Portes(salle.Portes, salle.PorteChoisie));
        }

        private static void AjouterLaHalte(List<string> lignes, HalteJouee halte, IReadOnlyList<Objet>? repertoire)
        {
            lignes.Add($"halte après la série {(halte.ApresSerie + 1).ToString(Invariante)}");
            var etal = new List<string>();
            foreach (ObjetDEtal objet in halte.Etal)
            {
                string nouveau = repertoire != null && !NomParmi(repertoire, objet.Objet.Nom) ? " (nouveau)" : "";
                etal.Add($"{Decrire(objet.Objet)} à {objet.Prix.ToString(Invariante)}{nouveau}");
            }
            lignes.Add("  étal : " + (etal.Count == 0 ? "rien" : string.Join(" ; ", etal)));
            foreach (OperationDEtal operation in halte.Operations)
            {
                string geste = operation.Nature == NatureDOperation.Achat ? "achat" : "reprise";
                string signe = operation.Nature == NatureDOperation.Achat ? "-" : "+";
                lignes.Add($"  {geste} : {operation.Objet.Nom} ({signe}{operation.Prix.ToString(Invariante)} cuivre)");
            }
            lignes.Add($"  bourse en partant : {halte.BourseEnPartant.ToString(Invariante)}");
            lignes.Add("  portes : " + Portes(halte.Portes, halte.PorteChoisie));
        }

        private static string Portes(IReadOnlyList<PorteDeRun> portes, int choisie)
        {
            var textes = new List<string>();
            for (int i = 0; i < portes.Count; i++)
            {
                textes.Add($"[{(i + 1).ToString(Invariante)}] {portes[i]}");
            }
            return string.Join("  ", textes) + $"  → prise : {(choisie + 1).ToString(Invariante)}";
        }

        private static bool NomParmi(IReadOnlyList<Objet> objets, string nom)
        {
            foreach (Objet objet in objets)
            {
                if (objet.Nom == nom)
                {
                    return true;
                }
            }
            return false;
        }

        private static string Decrire(Objet objet) => $"{objet.Nom} ({objet.Emplacement}, {Butin.Nom(objet.Rarete)})";

        private static string Noms(IReadOnlyList<Objet> objets)
        {
            if (objets.Count == 0)
            {
                return "rien";
            }
            var noms = new string[objets.Count];
            for (int i = 0; i < objets.Count; i++)
            {
                noms[i] = objets[i].Nom;
            }
            return string.Join(", ", noms);
        }
    }
}
