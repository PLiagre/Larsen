using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Larsen.Coeur.Releve
{
    /// <summary>
    /// Le relevé des contraintes : un fichier de run, un fichier d'objets, une salle et un boss lus, puis une ligne par
    /// contrainte, ce qu'elle change dans la salle et face au boss, et le butin d'une run pour chaque nombre de
    /// contraintes prises, de zéro à toutes, avec la part de chaque rareté mesurée sur des tirages faits avec ces poids.
    /// Le relevé ne calcule rien : les chiffres, les départs de la salle, la vie du boss, les poids et la mesure viennent
    /// du cœur (<see cref="ChiffresDesContraintes"/>, <see cref="Salle.DepartsAuPlusTard(decimal)"/>,
    /// <see cref="CombatDuBoss"/>, <see cref="Run"/>, <see cref="MesureDuTirage"/>).
    ///
    /// Usage : dotnet run --project coeur/Larsen.Coeur.Releve -- contraintes [run [objets [salle [boss [graine]]]]]
    ///   run      un fichier de run ; par défaut runs/essai.txt du dossier coeur/
    ///   objets   un fichier d'objets ; par défaut objets/essai.txt du dossier coeur/
    ///   salle    un fichier de salle ; par défaut salles/essai.txt du dossier coeur/
    ///   boss     un fichier de boss ; par défaut boss/essai.txt du dossier coeur/
    ///   graine   un entier sans signe sur 64 bits, la graine des tirages ; par défaut 1
    ///
    /// Codes de sortie :
    ///   0  chaque contrainte change quelque chose, la part des rares et légendaires monte strictement jusqu'au plafond
    ///      puis ne bouge plus, et chaque part mesurée tient dans la tolérance
    ///   1  une de ces mesures échoue (dite), ou le fichier de run ne déclare aucune contrainte
    ///   2  un fichier est refusé (avec sa raison et sa ligne), un argument est illisible ou de trop
    /// </summary>
    public static class ReleveDesContraintes
    {
        public const string Commande = "contraintes";

        /// <summary>Les tirages mesurés pour chaque nombre de contraintes prises.</summary>
        public const int Tirages = 10000;

        private const string RunParDefaut = "runs/essai.txt";
        private const string ObjetsParDefaut = "objets/essai.txt";
        private const string SalleParDefaut = "salles/essai.txt";
        private const string BossParDefaut = "boss/essai.txt";
        private const ulong GraineParDefaut = 1;

        public const string Usage =
            "usage : dotnet run --project coeur/Larsen.Coeur.Releve -- contraintes [run [objets [salle [boss [graine]]]]]\n" +
            "  run      fichier de run (par défaut " + RunParDefaut + " du dossier coeur/)\n" +
            "  objets   fichier d'objets (par défaut " + ObjetsParDefaut + " du dossier coeur/)\n" +
            "  salle    fichier de salle (par défaut " + SalleParDefaut + " du dossier coeur/)\n" +
            "  boss     fichier de boss (par défaut " + BossParDefaut + " du dossier coeur/)\n" +
            "  graine   entier sans signe sur 64 bits, graine des tirages (par défaut 1)";

        private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

        private static readonly Rarete[] Raretes = { Rarete.Commun, Rarete.Rare, Rarete.Legendaire };

        /// <summary>Imprime le relevé que désignent <paramref name="args"/> (sans le mot « contraintes ») ; <paramref name="dossierDuCoeur"/> donne les fichiers par défaut.</summary>
        public static int Executer(IReadOnlyList<string> args, string? dossierDuCoeur, TextWriter sortie, TextWriter erreurs)
        {
            if (args.Count > 5)
            {
                return Refuser(erreurs, $"trop d'arguments : {args.Count} donnés, cinq au plus");
            }
            ulong graine = GraineParDefaut;
            if (args.Count > 4 && !ulong.TryParse(args[4], NumberStyles.None, Invariante, out graine))
            {
                return Refuser(erreurs, $"graine illisible : « {args[4]} » n'est pas un entier sans signe sur 64 bits");
            }
            if (args.Count < 4 && dossierDuCoeur == null)
            {
                erreurs.WriteLine("fichier par défaut introuvable : le dossier coeur/ n'a pas été retrouvé");
                return 2;
            }
            string cheminDeLaRun = args.Count > 0 ? args[0] : Path.Combine(dossierDuCoeur!, RunParDefaut);
            string cheminDesObjets = args.Count > 1 ? args[1] : Path.Combine(dossierDuCoeur!, ObjetsParDefaut);
            string cheminDeLaSalle = args.Count > 2 ? args[2] : Path.Combine(dossierDuCoeur!, SalleParDefaut);
            string cheminDuBoss = args.Count > 3 ? args[3] : Path.Combine(dossierDuCoeur!, BossParDefaut);

            PlanDeRun plan;
            Butin butin;
            Salle salle;
            PlanDuBoss boss;
            try
            {
                plan = PlanDeRun.LireFichier(cheminDeLaRun);
                butin = Butin.LireFichier(cheminDesObjets);
                salle = Salle.LireFichier(cheminDeLaSalle);
                boss = PlanDuBoss.LireFichier(cheminDuBoss);
                plan.VerifierLeButin(butin);
            }
            catch (Exception e) when (e is RunRefusee || e is ButinRefuse || e is SalleRefusee || e is BossRefuse)
            {
                erreurs.WriteLine(e.Message);
                return 2;
            }

            sortie.WriteLine($"run : {cheminDeLaRun}");
            sortie.WriteLine($"objets : {cheminDesObjets}");
            sortie.WriteLine($"salle : {cheminDeLaSalle}");
            sortie.WriteLine($"boss : {cheminDuBoss}");
            sortie.WriteLine($"contraintes déclarées : {plan.Contraintes.Count.ToString(Invariante)}");
            sortie.WriteLine();

            var fautes = new List<string>();
            if (plan.Contraintes.Count == 0)
            {
                sortie.WriteLine("aucune contrainte : un relevé vide ne prouve rien");
                return 1;
            }

            string nomDeLaSalle = Nom("salle", cheminDeLaSalle);
            foreach (Contrainte contrainte in plan.Contraintes)
            {
                sortie.WriteLine($"{contrainte.Nom} : {CeQuElleChange(contrainte, salle, nomDeLaSalle, boss, fautes)}");
            }
            sortie.WriteLine();

            MesurerLeButin(sortie, plan, butin, graine, fautes);
            sortie.WriteLine();

            if (fautes.Count == 0)
            {
                sortie.WriteLine("aucune faute");
                return 0;
            }
            sortie.WriteLine($"{fautes.Count.ToString(Invariante)} faute(s) :");
            foreach (string faute in fautes)
            {
                sortie.WriteLine(faute);
            }
            return 1;
        }

        private static int Refuser(TextWriter erreurs, string message)
        {
            erreurs.WriteLine(message);
            erreurs.WriteLine(Usage);
            return 2;
        }

        // Ce que la contrainte change, dit par le cœur ; une contrainte qui ne change rien à la salle ou au boss du relevé
        // est une faute.
        private static string CeQuElleChange(Contrainte contrainte, Salle salle, string nomDeLaSalle, PlanDuBoss boss, List<string> fautes)
        {
            var chiffres = new ChiffresDesContraintes(new[] { contrainte });
            switch (contrainte.Effet)
            {
                case EffetDeContrainte.VieDesEnnemis:
                {
                    int avant = new CombatDuBoss(boss).VieRestante;
                    int apres = new CombatDuBoss(boss, chiffres.FacteurDeVie).VieRestante;
                    if (apres == avant)
                    {
                        fautes.Add($"{contrainte.Nom} ne change pas la vie du boss : {avant.ToString(Invariante)} points");
                    }
                    return $"vie des ennemis ×{Facteur(chiffres.FacteurDeVie)} ; boss {avant.ToString(Invariante)} → {apres.ToString(Invariante)} points";
                }
                case EffetDeContrainte.DegatsRecus:
                    if (chiffres.DegatsRecus(1) == 1)
                    {
                        fautes.Add($"{contrainte.Nom} n'ajoute rien à un coup reçu");
                    }
                    return $"+{Points(chiffres.DegatsEnPlus)} par coup reçu";
                case EffetDeContrainte.SoinDeLaHalte:
                    if (chiffres.SoinDeLaHalte == null)
                    {
                        fautes.Add($"{contrainte.Nom} laisse la halte rendre la vie pleine");
                        return "la halte rend la vie pleine";
                    }
                    return $"la halte rend {Points(chiffres.SoinDeLaHalte.Value)}";
                default:
                {
                    IReadOnlyList<long> avant = salle.DepartsAuPlusTard();
                    IReadOnlyList<long> apres = salle.DepartsAuPlusTard(chiffres.FacteurDeDelai);
                    if (avant.SequenceEqual(apres))
                    {
                        fautes.Add($"{contrainte.Nom} ne change aucun départ de la {nomDeLaSalle}");
                    }
                    return $"délais ×{Facteur(chiffres.FacteurDeDelai)} ; {nomDeLaSalle}, départs au plus tard {Departs(avant)} → {Departs(apres)}";
                }
            }
        }

        // Le butin d'une vraie run pour chaque nombre de contraintes prises, de zéro à toutes, et la part mesurée de chaque
        // rareté. La part des rares et légendaires monte strictement jusqu'au plafond, puis ne bouge plus, jusqu'à une
        // contrainte au-delà de celles que le fichier déclare.
        private static void MesurerLeButin(TextWriter sortie, PlanDeRun plan, Butin butin, ulong graine, List<string> fautes)
        {
            sortie.WriteLine($"butin, commun / rare / légendaire, mesuré sur {Tirages.ToString(Invariante)} tirages de la graine {graine.ToString(Invariante)} :");
            // Le plafond est la dernière ligne que les contraintes déclarées atteignent ; sans ligne de butin, la première
            // contrainte doit déjà payer mieux, et la mesure le voit.
            int plafond = Math.Max(1, Math.Min(plan.LignesDuButin.Count, plan.Contraintes.Count));
            IReadOnlyList<int>? precedents = null;
            for (int prises = 0; prises <= plan.Contraintes.Count + 1; prises++)
            {
                IReadOnlyList<int> poids = prises <= plan.Contraintes.Count ? PoidsDUneRun(plan, butin, prises) : plan.PoidsDuButin(prises, butin);
                if (prises <= plan.Contraintes.Count)
                {
                    MesureDuTirage mesure = MesureDuTirage.Mesurer(butin, poids, graine, Tirages);
                    string titre = prises == 0 ? "0 contrainte" : prises.ToString(Invariante);
                    string auPlafond = prises > 0 && prises > plan.LignesDuButin.Count ? " (plafond)" : "";
                    string mesurees = string.Join(" / ", Raretes.Select(r => mesure.Part(r).ToString("F2", Invariante)));
                    sortie.WriteLine($"{titre} : {Lister(poids)}{auPlafond} ; mesuré {mesurees} (écart maximal {mesure.EcartMax.ToString("F2", Invariante)} points)");
                    if (!mesure.Accepte)
                    {
                        fautes.Add($"à {prises.ToString(Invariante)} contrainte(s), une part mesurée s'écarte de {mesure.EcartMax.ToString("F2", Invariante)} points de son poids : la tolérance est {MesureDuTirage.EcartTolere.ToString("F2", Invariante)}");
                    }
                }
                if (precedents != null)
                {
                    int comparaison = ComparerLesRaresEtLegendaires(precedents, poids);
                    if (prises <= plafond && comparaison <= 0)
                    {
                        fautes.Add($"de {(prises - 1).ToString(Invariante)} à {prises.ToString(Invariante)} contrainte(s), la part des rares et légendaires ne monte pas : {Lister(precedents)} → {Lister(poids)}");
                    }
                    if (prises > plafond && comparaison != 0)
                    {
                        fautes.Add($"de {(prises - 1).ToString(Invariante)} à {prises.ToString(Invariante)} contrainte(s), au-delà du plafond, la part des rares et légendaires bouge : {Lister(precedents)} → {Lister(poids)}");
                    }
                }
                precedents = poids;
            }
        }

        // Les poids d'une vraie run, partie d'un état qui a vaincu le boss et pris les `prises` premières contraintes.
        private static IReadOnlyList<int> PoidsDUneRun(PlanDeRun plan, Butin butin, int prises)
        {
            var etat = new EtatDuJoueur(butin, butin.Depart, new Objet[0], prises, plan.Contraintes.Take(prises).Select(c => c.Nom));
            var run = new Run(plan, butin, 1, etat);
            return Raretes.Select(run.Poids).ToArray();
        }

        // Le signe de la part des rares et légendaires d'après moins celle d'avant, en produits croisés d'entiers, sans arrondi.
        private static int ComparerLesRaresEtLegendaires(IReadOnlyList<int> avant, IReadOnlyList<int> apres)
        {
            long sommeAvant = avant.Sum(p => (long)p);
            long sommeApres = apres.Sum(p => (long)p);
            long hautAvant = (long)avant[(int)Rarete.Rare] + avant[(int)Rarete.Legendaire];
            long hautApres = (long)apres[(int)Rarete.Rare] + apres[(int)Rarete.Legendaire];
            return (hautApres * sommeAvant).CompareTo(hautAvant * sommeApres);
        }

        private static string Lister(IReadOnlyList<int> poids) => string.Join(" / ", poids.Select(p => p.ToString(Invariante)));

        private static string Departs(IReadOnlyList<long> departs) => string.Join(", ", departs.Select(t => t < 0 ? "jamais" : t.ToString(Invariante)));

        // Un facteur écrit à la française, sans zéro inutile : 1,5 et 0,5.
        private static string Facteur(decimal valeur) => valeur.ToString("0.############", Invariante).Replace('.', ',');

        private static string Points(int points) => points.ToString(Invariante) + (points > 1 ? " points" : " point");

        // « la salle d'essai » pour le fichier essai.txt, sinon la salle nommée par son fichier.
        private static string Nom(string quoi, string chemin)
        {
            string nom = Path.GetFileNameWithoutExtension(chemin);
            return nom == "essai" ? $"{quoi} d'essai" : $"{quoi} {nom}";
        }
    }
}
