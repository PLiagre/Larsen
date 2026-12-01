using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Larsen.Coeur.Releve
{
    /// <summary>
    /// Le relevé du butin : les réglages et les objets d'un fichier, la part de chaque rareté sur des tirages
    /// d'une graine contre la part de son poids, et le plafond des couches de trois équipements pris dans le
    /// fichier (rien, un rare, ce rare et un légendaire d'un autre emplacement). Les parts, les écarts et le
    /// plafond viennent du cœur ; seule la somme non bornée, affichée à côté du plafond, est faite ici.
    ///
    /// Usage : dotnet run --project coeur/Larsen.Coeur.Releve -- butin [objets [graine [tirages]]]
    ///   objets   un fichier d'objets ; par défaut objets/essai.txt du dossier coeur/
    ///   graine   un entier sans signe sur 64 bits ; par défaut 1
    ///   tirages  un entier positif ou nul ; par défaut 10000
    /// Les nombres s'écrivent avec un point décimal, quelle que soit la langue de la machine.
    ///
    /// Codes de sortie :
    ///   0  aucune part ne s'écarte de plus de la tolérance de la part de son poids
    ///   1  le relevé est vide (0 tirage), ou une part s'écarte de plus de la tolérance (les raretés sont dites)
    ///   2  le fichier est refusé, un argument est illisible ou de trop
    /// </summary>
    public static class ReleveDuButin
    {
        public const string Commande = "butin";

        /// <summary>Les quatre pistes du morceau (percussions, basse, reste, voix) : le plafond des couches ne les dépasse jamais.</summary>
        public const int CouchesDuMorceau = 4;

        private const string ObjetsParDefaut = "objets/essai.txt";
        private const ulong GraineParDefaut = 1;
        private const int TiragesParDefaut = 10000;

        public const string Usage =
            "usage : dotnet run --project coeur/Larsen.Coeur.Releve -- butin [objets [graine [tirages]]]\n" +
            "  objets   fichier d'objets (par défaut " + ObjetsParDefaut + " du dossier coeur/)\n" +
            "  graine   entier sans signe sur 64 bits (par défaut 1)\n" +
            "  tirages  entier positif ou nul (par défaut 10000)";

        private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

        private static readonly Rarete[] Raretes = { Rarete.Commun, Rarete.Rare, Rarete.Legendaire };
        private static readonly TypeDEffet[] Effets = { TypeDEffet.Degats, TypeDEffet.Dash, TypeDEffet.Ultime };

        /// <summary>Imprime le relevé du butin que désignent <paramref name="args"/> (sans le mot « butin ») ; <paramref name="dossierDuCoeur"/> donne le fichier par défaut.</summary>
        public static int Executer(IReadOnlyList<string> args, string? dossierDuCoeur, TextWriter sortie, TextWriter erreurs)
        {
            if (args.Count > 3)
            {
                return Refuser(erreurs, $"trop d'arguments : {args.Count} donnés, trois au plus");
            }

            ulong graine = GraineParDefaut;
            if (args.Count > 1 && !ulong.TryParse(args[1], NumberStyles.None, Invariante, out graine))
            {
                return Refuser(erreurs, $"graine illisible : « {args[1]} » n'est pas un entier sans signe sur 64 bits");
            }

            int tirages = TiragesParDefaut;
            if (args.Count > 2 &&
                (!int.TryParse(args[2], NumberStyles.None, Invariante, out tirages) || tirages < 0))
            {
                return Refuser(erreurs, $"tirages illisibles : « {args[2]} » n'est pas un entier positif ou nul");
            }

            if (args.Count < 1 && dossierDuCoeur == null)
            {
                erreurs.WriteLine("fichier par défaut introuvable : le dossier coeur/ n'a pas été retrouvé");
                return 2;
            }
            string chemin = args.Count > 0 ? args[0] : Path.Combine(dossierDuCoeur!, ObjetsParDefaut);

            Butin butin;
            try
            {
                butin = Butin.LireFichier(chemin);
            }
            catch (ButinRefuse refus)
            {
                erreurs.WriteLine(refus.Message);
                return 2;
            }

            ImprimerLesReglages(sortie, chemin, butin);
            sortie.WriteLine();
            ImprimerLesObjets(sortie, butin);
            sortie.WriteLine();
            MesureDuTirage mesure = MesureDuTirage.Mesurer(butin, graine, tirages);
            ImprimerLaMesure(sortie, graine, mesure);
            sortie.WriteLine();
            ImprimerLesEquipements(sortie, butin);

            if (mesure.Tirages == 0)
            {
                sortie.WriteLine();
                sortie.WriteLine("aucun tirage : un relevé vide ne prouve rien");
                return 1;
            }
            if (mesure.Accepte)
            {
                return 0;
            }
            sortie.WriteLine();
            sortie.WriteLine("des parts s'écartent de plus de la tolérance de la part de leur poids : " +
                string.Join(", ", Raretes.Where(r => Math.Abs(mesure.Ecart(r)) > MesureDuTirage.EcartTolere).Select(Butin.Nom)));
            return 1;
        }

        private static int Refuser(TextWriter erreurs, string message)
        {
            erreurs.WriteLine(message);
            erreurs.WriteLine(Usage);
            return 2;
        }

        private static void ImprimerLesReglages(TextWriter sortie, string chemin, Butin butin)
        {
            sortie.WriteLine($"objets : {chemin}");
            sortie.WriteLine($"emplacements : {string.Join(", ", butin.Emplacements)}");
            sortie.WriteLine($"couches sans objet : {butin.CouchesSansObjet.ToString(Invariante)}");
            sortie.WriteLine($"mesures d'aperçu : {butin.MesuresDApercu.ToString(Invariante)}");
            sortie.WriteLine("poids : " + string.Join(", ", Raretes.Select(r => $"{Butin.Nom(r)} {butin.Poids(r).ToString(Invariante)}")));
            sortie.WriteLine("plafonds : " + string.Join(", ", Effets.Select(e => $"{Butin.Nom(e)} {butin.Plafond(e).ToString("0.######", Invariante)}")));
        }

        private static void ImprimerLesObjets(TextWriter sortie, Butin butin)
        {
            sortie.WriteLine($"objets lus : {butin.Objets.Count.ToString(Invariante)}");
            sortie.WriteLine($"{"objet",-22} {"emplacement",-12} {"rareté",-10} {"couches",7}  effet et valeur");
            foreach (Objet objet in butin.Objets)
            {
                string effet = objet.Effet == null
                    ? "—"
                    : $"{Butin.Nom(objet.Effet.Value)} {objet.ValeurDEffet.ToString("0.######", Invariante)}";
                sortie.WriteLine(
                    $"{objet.Nom,-22} {objet.Emplacement,-12} {Butin.Nom(objet.Rarete),-10} " +
                    $"{objet.Couches.ToString(Invariante),7}  {effet}");
            }
        }

        private static void ImprimerLaMesure(TextWriter sortie, ulong graine, MesureDuTirage mesure)
        {
            sortie.WriteLine($"graine : {graine.ToString(Invariante)}");
            sortie.WriteLine($"tirages : {mesure.Tirages.ToString(Invariante)}");
            if (mesure.Tirages == 0)
            {
                return;
            }
            sortie.WriteLine($"{"rareté",-10} {"compte",8} {"part (%)",10} {"poids (%)",10} {"écart (points)",15}");
            foreach (Rarete rarete in Raretes)
            {
                sortie.WriteLine(
                    $"{Butin.Nom(rarete),-10} " +
                    $"{mesure.Compte(rarete).ToString(Invariante),8} " +
                    $"{mesure.Part(rarete).ToString("F2", Invariante),10} " +
                    $"{mesure.PartAttendue(rarete).ToString("F2", Invariante),10} " +
                    $"{mesure.Ecart(rarete).ToString("+0.00;-0.00;+0.00", Invariante),15}");
            }
            sortie.WriteLine($"écart maximal : {mesure.EcartMax.ToString("F2", Invariante)} points (tolérance {MesureDuTirage.EcartTolere.ToString("F2", Invariante)} points)");
        }

        // Trois équipements pris dans le fichier : rien, le premier rare, puis ce rare et le premier légendaire
        // d'un autre emplacement. Ce que le fichier ne donne pas est dit, et l'équipement sauté.
        private static void ImprimerLesEquipements(TextWriter sortie, Butin butin)
        {
            sortie.WriteLine($"plafond des couches, sur {CouchesDuMorceau.ToString(Invariante)} couches au morceau :");
            ImprimerUnEquipement(sortie, butin, "rien porté", new Objet[0]);

            Objet? rare = butin.Objets.FirstOrDefault(o => o.Rarete == Rarete.Rare);
            if (rare == null)
            {
                sortie.WriteLine("  un rare : le fichier n'a aucun objet rare, équipement sauté");
                sortie.WriteLine("  un rare et un légendaire : le fichier n'a aucun objet rare, équipement sauté");
                return;
            }
            ImprimerUnEquipement(sortie, butin, "un rare", new[] { rare });

            Objet? legendaire = butin.Objets.FirstOrDefault(o => o.Rarete == Rarete.Legendaire && o.Emplacement != rare.Emplacement);
            if (legendaire == null)
            {
                sortie.WriteLine($"  un rare et un légendaire : le fichier n'a aucun objet légendaire hors de l'emplacement {rare.Emplacement}, équipement sauté");
                return;
            }
            ImprimerUnEquipement(sortie, butin, "un rare et un légendaire", new[] { rare, legendaire });
        }

        private static void ImprimerUnEquipement(TextWriter sortie, Butin butin, string titre, IReadOnlyList<Objet> objets)
        {
            var equipement = new Equipement(butin);
            foreach (Objet objet in objets)
            {
                equipement.Equiper(objet);
            }
            int plafond = equipement.PlafondDesCouches(CouchesDuMorceau);
            long somme = butin.CouchesSansObjet + equipement.Portes.Sum(o => (long)o.Couches);

            string portes = equipement.Portes.Count == 0 ? "aucun" : string.Join(", ", equipement.Portes.Select(o => o.Nom));
            string ce = somme > plafond
                ? $"{plafond.ToString(Invariante)}, et pas {somme.ToString(Invariante)}"
                : plafond.ToString(Invariante);
            sortie.WriteLine($"  {titre} : objets portés : {portes} ; plafond : {ce}");
        }
    }
}
