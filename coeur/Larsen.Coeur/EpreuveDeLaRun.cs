using System;
using System.Collections.Generic;
using System.Globalization;

namespace Larsen.Coeur
{
    /// <summary>
    /// L'épreuve de la run : le joueur simulé joue une run par graine, et chaque récit est jugé contre le plan,
    /// qui seul donne la référence (les séries, leurs tailles, les haltes, le boss, les gains et les prix). Un récit
    /// est faux quand une salle revient ou sort de la liste de sa série, quand la run ne s'ouvre pas sur la première salle
    /// que le lieu déclare, quand une série n'a pas sa taille, quand une
    /// halte manque ou s'ajoute, quand deux portes promettent la même récompense, quand une porte promet ce qu'elle ne
    /// peut pas tenir, quand ce qu'une porte promettait n'est pas donné, quand l'étal n'a pas un objet à son prix par
    /// emplacement qui en a encore un de libre, quand la bourse passe sous zéro ou ne suit pas les gains, les achats
    /// et les reprises, quand une porte mène au boss ailleurs qu'à la dernière halte, quand une run à boss finit sans
    /// l'avoir passé, quand le récit passe un boss que le plan n'a pas, ou quand le boss paie du cuivre ou un objet.
    /// Le répertoire du départ borne ce que le seuil donne et ce que les portes promettent : un objet donné hors de lui,
    /// ou un objet gardé posé sur un seuil ou un étal, est une faute ; les rencontres sont les objets d'étal hors du
    /// répertoire ; la run part en portant ses gardés, et garde à la fin au plus ce que le plan permet, parmi ce que le
    /// héros portait. Les contraintes de la run sont déclarées par le plan, et ses poids sont ceux que le plan donne pour
    /// leur nombre : un emplacement n'est tirable que s'il a un objet libre d'une rareté de poids non nul à ces poids. Un
    /// échantillon de zéro graine n'est jamais accepté.
    /// </summary>
    /// <remarks>
    /// Une run se juge contre son lieu : ses séries et son boss, avec les réglages communs du plan. Un récit est faux, en
    /// plus, quand il ne dit pas son lieu alors que le fichier en déclare, quand il se dit dans un lieu que le fichier ne
    /// déclare pas (il est alors jugé contre le premier lieu), quand il joue une salle ou passe un boss d'un autre lieu.
    /// </remarks>
    public sealed class EpreuveDeLaRun
    {
        private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

        /// <summary>Les graines jouées.</summary>
        public int Graines { get; }

        /// <summary>Les fautes trouvées, chacune précédée de sa graine.</summary>
        public IReadOnlyList<string> Fautes { get; }

        /// <summary>Vrai si au moins une graine a été jouée et qu'aucun récit n'a de faute.</summary>
        public bool Accepte => Graines > 0 && Fautes.Count == 0;

        private EpreuveDeLaRun(int graines, IReadOnlyList<string> fautes)
        {
            Graines = graines;
            Fautes = fautes;
        }

        /// <summary>
        /// Joue <paramref name="graines"/> runs, de la graine <paramref name="premiereGraine"/> aux suivantes, chacune
        /// par <see cref="JoueurDeRun.Jouer(PlanDeRun, Butin, ulong)"/>, et juge chaque récit.
        /// </summary>
        public static EpreuveDeLaRun Jouer(PlanDeRun plan, Butin butin, ulong premiereGraine, int graines) => Jouer(plan, butin, premiereGraine, graines, null);

        /// <summary>
        /// Joue de même <paramref name="graines"/> runs dans le lieu <paramref name="lieu"/>, chacune partie du départ du
        /// butin, ce lieu choisi ; <c>null</c> : le premier lieu. Un lieu que le plan ne déclare pas est refusé.
        /// </summary>
        public static EpreuveDeLaRun Jouer(PlanDeRun plan, Butin butin, ulong premiereGraine, int graines, string? lieu)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }
            if (butin == null)
            {
                throw new ArgumentNullException(nameof(butin));
            }
            if (graines < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(graines), graines, "un nombre de graines est positif ou nul");
            }
            if (plan.TrouverLeLieu(lieu) == null)
            {
                throw new ArgumentException($"le lieu {lieu} n'est pas déclaré par le plan", nameof(lieu));
            }
            EtatDuJoueur depart = EtatDuJoueur.Depart(butin).ChoisirLeLieu(lieu);
            var fautes = new List<string>();
            for (int i = 0; i < graines; i++)
            {
                ulong graine = unchecked(premiereGraine + (ulong)i);
                foreach (string faute in Verifier(plan, butin, JoueurDeRun.Jouer(plan, butin, graine, depart)))
                {
                    fautes.Add($"graine {graine.ToString(Invariante)} : {faute}");
                }
            }
            return new EpreuveDeLaRun(graines, fautes);
        }

        /// <summary>Les fautes du récit <paramref name="recit"/> contre le plan ; aucune pour un récit juste.</summary>
        public static IReadOnlyList<string> Verifier(PlanDeRun plan, Butin butin, RecitDeRun recit)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }
            if (butin == null)
            {
                throw new ArgumentNullException(nameof(butin));
            }
            if (recit == null)
            {
                throw new ArgumentNullException(nameof(recit));
            }
            var fautes = new List<string>();
            LieuDeRun lieu = LeLieuDuRecit(plan, recit, fautes);
            VerifierLesAutresLieux(plan, lieu, recit, fautes);
            PlanDeRun duLieu = plan.DuLieu(lieu);
            VerifierLesSeriesEtLesHaltes(duLieu, recit, fautes);
            VerifierLesPortesEtLesPromesses(duLieu, butin, recit, fautes);
            VerifierLesEtals(duLieu, butin, recit, fautes);
            VerifierLaBourse(duLieu, recit, fautes);
            VerifierLeBoss(duLieu, recit, fautes);
            VerifierLeRepertoireEtLesGardes(duLieu, butin, recit, fautes);
            VerifierLesContraintes(duLieu, butin, recit, fautes);
            return fautes;
        }

        // Le lieu où le récit dit s'être joué. Un récit d'un fichier à lieux qui ne dit pas le sien, ou qui nomme un lieu
        // que le fichier ne déclare pas, est fautif, et se juge contre le premier lieu.
        private static LieuDeRun LeLieuDuRecit(PlanDeRun plan, RecitDeRun recit, List<string> fautes)
        {
            if (recit.Lieu == null)
            {
                if (plan.ALieux)
                {
                    fautes.Add($"la run ne dit pas son lieu : le fichier en déclare ({NomsDesLieux(plan)})");
                }
                return plan.Lieux[0];
            }
            LieuDeRun? lieu = plan.TrouverLeLieu(recit.Lieu);
            if (lieu == null)
            {
                fautes.Add(plan.ALieux
                    ? $"la run se dit dans le lieu « {recit.Lieu} », que le fichier ne déclare pas ({NomsDesLieux(plan)})"
                    : $"la run se dit dans le lieu « {recit.Lieu} », alors que le fichier ne déclare aucun lieu");
                return plan.Lieux[0];
            }
            return lieu;
        }

        // Une salle jouée ou un boss passé qui appartient à un autre lieu que celui de la run.
        private static void VerifierLesAutresLieux(PlanDeRun plan, LieuDeRun lieu, RecitDeRun recit, List<string> fautes)
        {
            foreach (LieuDeRun autre in plan.Lieux)
            {
                if (ReferenceEquals(autre, lieu))
                {
                    continue;
                }
                for (int k = 0; k < recit.Salles.Count; k++)
                {
                    foreach (SerieDeRun serie in autre.Series)
                    {
                        if (Contient(serie.Salles, recit.Salles[k].Nom))
                        {
                            fautes.Add($"la salle {Rang(k)} ({recit.Salles[k].Nom}) est du lieu « {autre.Nom} » : la run se joue dans le lieu « {lieu.Nom} »");
                        }
                    }
                }
                if (recit.Boss != null && recit.Boss != lieu.Boss && recit.Boss == autre.Boss)
                {
                    fautes.Add($"la run passe le boss « {recit.Boss} » du lieu « {autre.Nom} » : la run se joue dans le lieu « {lieu.Nom} »");
                }
            }
        }

        private static string NomsDesLieux(PlanDeRun plan)
        {
            var noms = new List<string>();
            foreach (LieuDeRun lieu in plan.Lieux)
            {
                noms.Add(lieu.Nom ?? "sans nom");
            }
            return string.Join(", ", noms);
        }

        // Les salles dans l'ordre du plan, série par série, chacune prise dans la liste de sa série et jamais deux
        // fois, la première étant celle que le lieu déclare, s'il en déclare une ; une halte entre deux séries entamées, et une avant le boss ; une run finie, ou passée au boss, joue
        // toutes ses salles et toutes ses haltes.
        private static void VerifierLesSeriesEtLesHaltes(PlanDeRun plan, RecitDeRun recit, List<string> fautes)
        {
            if (recit.Fin == FinDeRun.EnCours)
            {
                fautes.Add("la run est en cours : elle n'est ni finie ni morte");
            }
            var vues = new Dictionary<string, int>();
            int serie = 0;
            int rang = 0;
            for (int k = 0; k < recit.Salles.Count; k++)
            {
                SalleJouee salle = recit.Salles[k];
                while (serie < plan.Series.Count && rang >= plan.Series[serie].SallesJouees)
                {
                    serie++;
                    rang = 0;
                }
                string nom = $"la salle {Rang(k)} ({salle.Nom})";
                if (serie >= plan.Series.Count)
                {
                    fautes.Add($"{nom} est de trop : le plan joue {plan.NombreDeSalles.ToString(Invariante)} salles");
                }
                else if (salle.Serie != serie || salle.Rang != rang)
                {
                    fautes.Add($"{nom} se dit série {Rang(salle.Serie)}, rang {Rang(salle.Rang)}, à la place de la série {Rang(serie)}, rang {Rang(rang)} : la série {Rang(serie)} joue {plan.Series[serie].SallesJouees.ToString(Invariante)} salles");
                    serie = Math.Max(serie, salle.Serie);
                    rang = salle.Serie == serie ? salle.Rang : rang;
                }
                if (salle.Serie >= 0 && salle.Serie < plan.Series.Count && !Contient(plan.Series[salle.Serie].Salles, salle.Nom))
                {
                    fautes.Add($"{nom} n'est pas dans la liste de la série {Rang(salle.Serie)}");
                }
                if (vues.TryGetValue(salle.Nom, out int premiere))
                {
                    fautes.Add($"{nom} revient : déjà jouée en salle {Rang(premiere)}");
                }
                else
                {
                    vues.Add(salle.Nom, k);
                }
                rang++;
            }
            if (plan.PremiereSalle != null && recit.Salles.Count > 0 && recit.Salles[0].Nom != plan.PremiereSalle)
            {
                fautes.Add($"la salle 1 ({recit.Salles[0].Nom}) ouvre la run : le plan la fait ouvrir par {plan.PremiereSalle}");
            }
            bool auBout = recit.Fin == FinDeRun.Finie || recit.Boss != null;
            if (auBout && recit.Salles.Count != plan.NombreDeSalles)
            {
                fautes.Add($"la run {(recit.Fin == FinDeRun.Finie ? "finie" : "passée au boss")} joue {recit.Salles.Count.ToString(Invariante)} salles : le plan en demande {plan.NombreDeSalles.ToString(Invariante)}");
            }
            for (int s = 0; s < plan.Series.Count; s++)
            {
                int jouees = 0;
                foreach (SalleJouee salle in recit.Salles)
                {
                    jouees += salle.Serie == s ? 1 : 0;
                }
                bool close = auBout || SerieEntamee(recit) > s;
                if (close && jouees != plan.Series[s].SallesJouees)
                {
                    fautes.Add($"la série {Rang(s)} joue {jouees.ToString(Invariante)} salles : le plan en demande {plan.Series[s].SallesJouees.ToString(Invariante)}");
                }
            }

            int attendues = auBout ? plan.Haltes : Math.Max(0, SerieEntamee(recit));
            if (recit.Haltes.Count != attendues)
            {
                string pourquoi = plan.Boss == null ? "une entre deux séries" : "une entre deux séries et une avant le boss";
                fautes.Add($"la run passe {recit.Haltes.Count.ToString(Invariante)} halte(s) : il en faut {attendues.ToString(Invariante)}, {pourquoi}");
            }
            for (int h = 0; h < recit.Haltes.Count; h++)
            {
                if (recit.Haltes[h].ApresSerie != h)
                {
                    fautes.Add($"la halte {Rang(h)} suit la série {Rang(recit.Haltes[h].ApresSerie)} : elle doit suivre la série {Rang(h)}");
                }
            }
        }

        // Après chaque salle sauf la dernière de sa série, et à chaque halte, une ou deux portes vers une salle, aux
        // récompenses différentes, une seule n'étant permise que pour le cuivre ; la dernière salle d'une série mène
        // à la halte, la dernière de la run à la fin, ou à la halte d'avant le boss quand le plan en a un ; cette halte
        // n'ouvre qu'une porte, vers le boss, qui ne promet rien. Aucune autre porte ne mène au boss. Chaque salle
        // reçoit ce que la porte prise promettait, et le donne : un objet de l'emplacement promis qui n'était pas
        // porté, au moins rare pour la première salle.
        private static void VerifierLesPortesEtLesPromesses(PlanDeRun plan, Butin butin, RecitDeRun recit, List<string> fautes)
        {
            HashSet<string> tirables = Tirables(butin, recit);
            HashSet<string> gardes = NomsDe(recit.GardesAuDepart);
            IReadOnlyList<int> poids = PoidsDuRecit(butin, recit);
            RecompenseDePorte? attendue = RecompenseDePorte.PremierObjet;
            for (int k = 0; k < recit.Salles.Count; k++)
            {
                SalleJouee salle = recit.Salles[k];
                string nom = $"la salle {Rang(k)} ({salle.Nom})";

                if (salle.Rang == 0 && salle.Serie > 0)
                {
                    HalteJouee? halte = HalteApres(recit, salle.Serie - 1);
                    attendue = halte == null ? (RecompenseDePorte?)null : PromesseDeLaPorte(halte.Portes, halte.PorteChoisie);
                }
                if (attendue != null && salle.Promesse != attendue.Value)
                {
                    fautes.Add($"{nom} promet {salle.Promesse} : la porte prise promettait {attendue.Value}");
                }
                VerifierLaPromesse(nom, salle, fautes);
                if (salle.Donne != null && gardes.Contains(salle.Donne.Nom))
                {
                    fautes.Add($"{nom} pose {salle.Donne.Nom} sur le seuil : c'est un objet gardé, il ne se tire jamais de la run");
                }
                else if (salle.Donne != null && !tirables.Contains(salle.Donne.Nom))
                {
                    fautes.Add($"{nom} donne {salle.Donne.Nom}, hors du répertoire du départ de la run");
                }

                bool derniereDeLaSerie = salle.Serie >= 0 && salle.Serie < plan.Series.Count && salle.Rang == plan.Series[salle.Serie].SallesJouees - 1;
                bool derniereDeLaRun = derniereDeLaSerie && salle.Serie == plan.Series.Count - 1;
                if (derniereDeLaRun && plan.Boss == null)
                {
                    VerifierUneSeulePorte(nom, salle.Portes, DestinationDePorte.Fin, "vers la fin", fautes);
                }
                else if (derniereDeLaSerie)
                {
                    VerifierUneSeulePorte(nom, salle.Portes, DestinationDePorte.Halte, "vers la halte", fautes);
                }
                else
                {
                    var reserves = new List<Objet>();
                    if (salle.Donne != null)
                    {
                        reserves.Add(salle.Donne);
                    }
                    VerifierDesPortesVersDesSalles(nom, salle.Portes, butin, poids, salle.EquipementAvant, reserves, tirables, fautes);
                }
                VerifierLaPorteChoisie(nom, salle.Portes, salle.PorteChoisie, fautes);
                attendue = PromesseDeLaPorte(salle.Portes, salle.PorteChoisie);
            }
            for (int h = 0; h < recit.Haltes.Count; h++)
            {
                HalteJouee halte = recit.Haltes[h];
                string nom = $"la halte {Rang(h)}";
                if (plan.Boss != null && halte.ApresSerie == plan.Series.Count - 1)
                {
                    VerifierUneSeulePorte(nom, halte.Portes, DestinationDePorte.Boss, "vers le boss", fautes);
                    VerifierLaPorteChoisie(nom, halte.Portes, halte.PorteChoisie, fautes);
                    continue;
                }
                var reserves = new List<Objet>();
                foreach (ObjetDEtal objet in halte.Etal)
                {
                    reserves.Add(objet.Objet);
                }
                VerifierDesPortesVersDesSalles(nom, halte.Portes, butin, poids, halte.EquipementEnArrivant, reserves, tirables, fautes);
                VerifierLaPorteChoisie(nom, halte.Portes, halte.PorteChoisie, fautes);
            }
        }

        private static void VerifierLaPromesse(string nom, SalleJouee salle, List<string> fautes)
        {
            Objet? donne = salle.Donne;
            switch (salle.Promesse.Nature)
            {
                case NatureDeRecompense.Cuivre:
                    if (donne != null)
                    {
                        fautes.Add($"{nom} promettait du cuivre et pose {donne.Nom} sur le seuil");
                    }
                    return;
                case NatureDeRecompense.PremierObjet:
                    if (donne == null)
                    {
                        fautes.Add($"{nom} : la promesse {salle.Promesse} n'est pas tenue, rien n'est posé");
                        return;
                    }
                    if (donne.Rarete < Rarete.Rare)
                    {
                        fautes.Add($"{nom} : la promesse {salle.Promesse} n'est pas tenue, {donne.Nom} est {Butin.Nom(donne.Rarete)}");
                    }
                    break;
                default:
                    if (donne == null)
                    {
                        fautes.Add($"{nom} : la promesse {salle.Promesse} n'est pas tenue, rien n'est posé");
                        return;
                    }
                    if (donne.Emplacement != salle.Promesse.Emplacement)
                    {
                        fautes.Add($"{nom} : la promesse {salle.Promesse} n'est pas tenue, {donne.Nom} est un objet {donne.Emplacement}");
                    }
                    break;
            }
            if (Contient(salle.EquipementAvant, donne))
            {
                fautes.Add($"{nom} donne {donne.Nom}, déjà porté");
            }
        }

        private static void VerifierUneSeulePorte(string nom, IReadOnlyList<PorteDeRun> portes, DestinationDePorte destination, string texte, List<string> fautes)
        {
            if (portes.Count != 1 || portes[0].Destination != destination)
            {
                fautes.Add($"{nom} doit n'ouvrir qu'une porte, {texte} ; elle ouvre : {Lister(portes)}");
            }
        }

        // Une porte ne promet que ce qu'elle peut tenir : l'emplacement qu'elle promet a, quand elle est tirée, un objet
        // du répertoire, ni gardé, ni porté, ni réservé, d'une rareté de poids non nul. Une porte seule n'est permise que
        // si aucun n'en a.
        private static void VerifierDesPortesVersDesSalles(string nom, IReadOnlyList<PorteDeRun> portes, Butin butin, IReadOnlyList<int> poids, IReadOnlyList<Objet> equipement, IReadOnlyList<Objet> reserves,
            HashSet<string> tirables, List<string> fautes)
        {
            if (portes.Count < 1 || portes.Count > 2)
            {
                fautes.Add($"{nom} ouvre {portes.Count.ToString(Invariante)} porte(s) : il en faut deux, une seule quand il ne reste que le cuivre");
                return;
            }
            foreach (PorteDeRun porte in portes)
            {
                if (porte.Destination != DestinationDePorte.Salle || porte.Recompense == null)
                {
                    fautes.Add($"{nom} ouvre une porte {porte} : ses portes mènent à une salle");
                    return;
                }
                RecompenseDePorte recompense = porte.Recompense.Value;
                if (recompense.Nature == NatureDeRecompense.PremierObjet
                    || (recompense.Nature == NatureDeRecompense.Objet && butin.IndiceDeLEmplacement(recompense.Emplacement!) < 0))
                {
                    fautes.Add($"{nom} ouvre une porte qui promet {recompense} : une porte promet un objet d'un emplacement du butin, ou du cuivre");
                }
                else if (recompense.Nature == NatureDeRecompense.Objet && !Tirable(butin, poids, recompense.Emplacement!, equipement, reserves, tirables))
                {
                    fautes.Add($"{nom} ouvre une porte qui promet {recompense} : l'emplacement n'a plus d'objet du répertoire ni porté ni réservé, elle ne peut pas tenir");
                }
            }
            if (portes.Count == 1)
            {
                if (portes[0].Recompense != RecompenseDePorte.Cuivre)
                {
                    fautes.Add($"{nom} n'ouvre qu'une porte, qui promet {portes[0]} : une seule porte ne se propose que quand il ne reste que le cuivre");
                }
                foreach (string emplacement in butin.Emplacements)
                {
                    if (Tirable(butin, poids, emplacement, equipement, reserves, tirables))
                    {
                        fautes.Add($"{nom} n'ouvre qu'une porte alors que l'emplacement {emplacement} peut encore donner un objet");
                        break;
                    }
                }
            }
            if (portes.Count == 2 && portes[0].Recompense == portes[1].Recompense)
            {
                fautes.Add($"{nom} ouvre deux portes qui promettent la même récompense : {portes[0]}");
            }
        }

        private static void VerifierLaPorteChoisie(string nom, IReadOnlyList<PorteDeRun> portes, int choisie, List<string> fautes)
        {
            if (choisie < 0 || choisie >= portes.Count)
            {
                fautes.Add($"{nom} prend la porte {Rang(choisie)} : elle n'en ouvre que {portes.Count.ToString(Invariante)}");
            }
        }

        // Un objet par emplacement qui a encore un objet libre en arrivant, aucun pour les autres ; chacun au prix de sa
        // rareté, ni déjà porté ni gardé. L'étal tire dans tout le butin, répertoire ou non, sans les objets gardés.
        private static void VerifierLesEtals(PlanDeRun plan, Butin butin, RecitDeRun recit, List<string> fautes)
        {
            HashSet<string> gardes = NomsDe(recit.GardesAuDepart);
            IReadOnlyList<int> poids = PoidsDuRecit(butin, recit);
            var vendables = new HashSet<string>();
            foreach (Objet objet in butin.Objets)
            {
                if (!gardes.Contains(objet.Nom))
                {
                    vendables.Add(objet.Nom);
                }
            }
            for (int h = 0; h < recit.Haltes.Count; h++)
            {
                HalteJouee halte = recit.Haltes[h];
                string nom = $"l'étal de la halte {Rang(h)}";
                foreach (string emplacement in butin.Emplacements)
                {
                    int nombre = 0;
                    foreach (ObjetDEtal objet in halte.Etal)
                    {
                        nombre += objet.Objet.Emplacement == emplacement ? 1 : 0;
                    }
                    int attendu = Tirable(butin, poids, emplacement, halte.EquipementEnArrivant, new Objet[0], vendables) ? 1 : 0;
                    if (nombre != attendu)
                    {
                        fautes.Add($"{nom} a {nombre.ToString(Invariante)} objet(s) pour l'emplacement {emplacement} : il en faut {attendu.ToString(Invariante)}");
                    }
                }
                foreach (ObjetDEtal objet in halte.Etal)
                {
                    int prix = plan.Prix(objet.Objet.Rarete);
                    if (objet.Prix != prix)
                    {
                        fautes.Add($"{nom} vend {objet.Objet.Nom} à {objet.Prix.ToString(Invariante)} : le prix d'un {Butin.Nom(objet.Objet.Rarete)} est {prix.ToString(Invariante)}");
                    }
                    if (Contient(halte.EquipementEnArrivant, objet.Objet))
                    {
                        fautes.Add($"{nom} vend {objet.Objet.Nom}, déjà porté");
                    }
                    if (gardes.Contains(objet.Objet.Nom))
                    {
                        fautes.Add($"{nom} vend {objet.Objet.Nom} : c'est un objet gardé, il ne se tire jamais de la run");
                    }
                }
            }
        }

        // La bourse part de zéro ; chaque salle ajoute son gain, plus celui du cuivre derrière une porte « cuivre » ;
        // chaque achat retire le prix de l'étal, chaque reprise rend le prix payé ; elle ne passe jamais sous zéro.
        // La mort la vide.
        private static void VerifierLaBourse(PlanDeRun plan, RecitDeRun recit, List<string> fautes)
        {
            long bourse = 0;
            int halte = 0;
            for (int k = 0; k < recit.Salles.Count; k++)
            {
                SalleJouee salle = recit.Salles[k];
                while (halte < recit.Haltes.Count && recit.Haltes[halte].ApresSerie < salle.Serie)
                {
                    bourse = AppliquerLaHalte(plan, recit.Haltes[halte], halte, bourse, fautes);
                    halte++;
                }
                string nom = $"la salle {Rang(k)} ({salle.Nom})";
                int gain = plan.GainParSalle + (salle.Promesse.Nature == NatureDeRecompense.Cuivre ? plan.GainDuCuivre : 0);
                if (salle.CuivreGagne != gain)
                {
                    fautes.Add($"{nom} rapporte {salle.CuivreGagne.ToString(Invariante)} cuivre : le plan en donne {gain.ToString(Invariante)}");
                }
                bourse += gain;
                if (salle.BourseApres < 0)
                {
                    fautes.Add($"après {nom}, la bourse passe sous zéro : {salle.BourseApres.ToString(Invariante)}");
                }
                if (salle.BourseApres != bourse)
                {
                    fautes.Add($"après {nom}, la bourse vaut {salle.BourseApres.ToString(Invariante)} : le compte des gains, des achats et des reprises donne {bourse.ToString(Invariante)}");
                    bourse = salle.BourseApres;
                }
            }
            while (halte < recit.Haltes.Count)
            {
                bourse = AppliquerLaHalte(plan, recit.Haltes[halte], halte, bourse, fautes);
                halte++;
            }
            if (recit.Fin == FinDeRun.Morte)
            {
                if (recit.BourseFinale != 0 || recit.EquipementFinal.Count != 0)
                {
                    fautes.Add($"après la mort, la bourse vaut {recit.BourseFinale.ToString(Invariante)} et le héros porte {recit.EquipementFinal.Count.ToString(Invariante)} objet(s) : la mort vide les deux");
                }
            }
            else if (recit.BourseFinale != bourse)
            {
                fautes.Add($"la bourse finale vaut {recit.BourseFinale.ToString(Invariante)} : le compte donne {bourse.ToString(Invariante)}");
            }
        }

        // Les achats et les reprises d'une halte, dans l'ordre : un achat paie le prix de l'objet à l'étal, une
        // reprise rend le prix payé pour un achat de la même halte qui n'a pas encore été repris.
        private static long AppliquerLaHalte(PlanDeRun plan, HalteJouee halte, int indice, long bourse, List<string> fautes)
        {
            string nom = $"à la halte {Rang(indice)}";
            var payes = new Dictionary<string, OperationDEtal>();
            foreach (OperationDEtal operation in halte.Operations)
            {
                string emplacement = operation.Objet.Emplacement;
                if (operation.Nature == NatureDOperation.Achat)
                {
                    int prix = plan.Prix(operation.Objet.Rarete);
                    if (operation.Prix != prix)
                    {
                        fautes.Add($"{nom}, {operation.Objet.Nom} est acheté {operation.Prix.ToString(Invariante)} : le prix d'un {Butin.Nom(operation.Objet.Rarete)} est {prix.ToString(Invariante)}");
                    }
                    if (!ALEtal(halte, operation.Objet))
                    {
                        fautes.Add($"{nom}, {operation.Objet.Nom} est acheté sans être à l'étal");
                    }
                    if (payes.ContainsKey(emplacement))
                    {
                        fautes.Add($"{nom}, l'emplacement {emplacement} est acheté deux fois sans reprise");
                    }
                    payes[emplacement] = operation;
                    bourse -= operation.Prix;
                    if (bourse < 0)
                    {
                        fautes.Add($"{nom}, l'achat de {operation.Objet.Nom} fait passer la bourse sous zéro : {bourse.ToString(Invariante)}");
                    }
                }
                else
                {
                    if (!payes.TryGetValue(emplacement, out OperationDEtal achat) || !ReferenceEquals(achat.Objet, operation.Objet) || achat.Prix != operation.Prix)
                    {
                        fautes.Add($"{nom}, la reprise de {operation.Objet.Nom} à {operation.Prix.ToString(Invariante)} ne rend pas un achat de la halte");
                    }
                    payes.Remove(emplacement);
                    bourse += operation.Prix;
                }
            }
            if (halte.BourseEnPartant < 0)
            {
                fautes.Add($"{nom}, la bourse passe sous zéro : {halte.BourseEnPartant.ToString(Invariante)}");
            }
            if (halte.BourseEnPartant != bourse)
            {
                fautes.Add($"{nom}, la bourse en partant vaut {halte.BourseEnPartant.ToString(Invariante)} : le compte des achats et des reprises donne {bourse.ToString(Invariante)}");
                bourse = halte.BourseEnPartant;
            }
            return bourse;
        }

        // Le boss du récit est celui du plan ; une run à boss finie l'a passé. Le boss vaincu ne paie rien : la bourse
        // finale est celle du départ de la dernière halte, et le héros porte ce qu'il portait en la quittant (ce qu'il
        // portait en y arrivant, changé par ses achats et ses reprises).
        private static void VerifierLeBoss(PlanDeRun plan, RecitDeRun recit, List<string> fautes)
        {
            if (recit.Boss != null && plan.Boss == null)
            {
                fautes.Add($"la run passe le boss « {recit.Boss} » : le plan n'a pas de boss");
            }
            else if (recit.Boss != null && recit.Boss != plan.Boss)
            {
                fautes.Add($"la run passe le boss « {recit.Boss} » : le boss du plan est « {plan.Boss} »");
            }
            if (plan.Boss != null && recit.Fin == FinDeRun.Finie && recit.Boss == null)
            {
                fautes.Add($"la run est finie sans avoir passé le boss « {plan.Boss} »");
            }
            if (recit.Boss == null || recit.Fin != FinDeRun.Finie || recit.Haltes.Count == 0)
            {
                return;
            }
            HalteJouee halte = recit.Haltes[recit.Haltes.Count - 1];
            if (recit.BourseFinale != halte.BourseEnPartant)
            {
                fautes.Add($"le boss paie : la bourse finale vaut {recit.BourseFinale.ToString(Invariante)}, elle valait {halte.BourseEnPartant.ToString(Invariante)} en quittant la dernière halte");
            }
            var porte = new Dictionary<string, Objet?>();
            foreach (Objet objet in halte.EquipementEnArrivant)
            {
                porte[objet.Emplacement] = objet;
            }
            var avantLAchat = new Dictionary<string, Objet?>();
            foreach (OperationDEtal operation in halte.Operations)
            {
                string emplacement = operation.Objet.Emplacement;
                if (operation.Nature == NatureDOperation.Achat)
                {
                    avantLAchat[emplacement] = porte.TryGetValue(emplacement, out Objet? ancien) ? ancien : null;
                    porte[emplacement] = operation.Objet;
                }
                else
                {
                    porte[emplacement] = avantLAchat.TryGetValue(emplacement, out Objet? ancien) ? ancien : null;
                }
            }
            var attendu = new List<string>();
            foreach (Objet? objet in porte.Values)
            {
                if (objet != null)
                {
                    attendu.Add(objet.Nom);
                }
            }
            var final = new List<string>();
            foreach (Objet objet in recit.EquipementFinal)
            {
                final.Add(objet.Nom);
            }
            attendu.Sort(StringComparer.Ordinal);
            final.Sort(StringComparer.Ordinal);
            if (string.Join(", ", attendu) != string.Join(", ", final))
            {
                fautes.Add($"le boss change l'équipement : le héros finit avec {Lister(final)}, il quittait la dernière halte avec {Lister(attendu)}");
            }
        }

        // Les rencontres sont les objets d'étal hors du répertoire du départ, chacun une fois. La run part en portant ses
        // gardés, au plus ce que le plan permet ; elle garde à la fin au plus ce que le plan permet, chacun une fois et
        // parmi ce que le héros portait. Ce qu'il portait à la fin se déduit du récit : ce qu'il portait en quittant la
        // dernière salle ou la dernière halte jouée, ou ses gardés s'il est tombé avant d'en quitter une ; c'est aussi
        // ce qu'il garde en main quand la run est finie. Une run en cours ne garde rien.
        private static void VerifierLeRepertoireEtLesGardes(PlanDeRun plan, Butin butin, RecitDeRun recit, List<string> fautes)
        {
            HashSet<string> connus = recit.Repertoire == null ? NomsDe(butin.Objets) : NomsDe(recit.Repertoire);
            var attendues = new List<string>();
            foreach (HalteJouee halte in recit.Haltes)
            {
                foreach (ObjetDEtal objet in halte.Etal)
                {
                    if (!connus.Contains(objet.Objet.Nom) && !attendues.Contains(objet.Objet.Nom))
                    {
                        attendues.Add(objet.Objet.Nom);
                    }
                }
            }
            var rencontres = new List<string>();
            foreach (Objet objet in recit.Rencontres)
            {
                rencontres.Add(objet.Nom);
            }
            attendues.Sort(StringComparer.Ordinal);
            rencontres.Sort(StringComparer.Ordinal);
            if (string.Join(", ", attendues) != string.Join(", ", rencontres))
            {
                fautes.Add($"la run dit avoir rencontré {Lister(rencontres)} : ses étals ont dressé hors du répertoire {Lister(attendues)}");
            }

            if (recit.GardesAuDepart.Count > plan.Garde)
            {
                fautes.Add($"la run part en portant {recit.GardesAuDepart.Count.ToString(Invariante)} objet(s) gardé(s) : le plan n'en laisse garder que {plan.Garde.ToString(Invariante)}");
            }
            IReadOnlyList<Objet>? auDepart = recit.Salles.Count > 0 ? recit.Salles[0].EquipementAvant : recit.Fin != FinDeRun.EnCours ? recit.PorteALaFin : null;
            if (auDepart != null)
            {
                HashSet<string> portes = NomsDe(auDepart);
                foreach (Objet garde in recit.GardesAuDepart)
                {
                    if (!portes.Contains(garde.Nom))
                    {
                        fautes.Add($"la run ne part pas en portant {garde.Nom}, gardé de la run d'avant");
                    }
                }
            }

            if (recit.Fin == FinDeRun.EnCours && recit.Gardes.Count > 0)
            {
                fautes.Add("la run en cours garde déjà des objets : on garde à la fin");
            }
            if (recit.Gardes.Count > plan.Garde)
            {
                fautes.Add($"la run garde {recit.Gardes.Count.ToString(Invariante)} objet(s) : le plan n'en laisse garder que {plan.Garde.ToString(Invariante)}");
            }
            HashSet<string> porteALaFin = NomsDe(recit.PorteALaFin);
            var vus = new HashSet<string>();
            foreach (Objet garde in recit.Gardes)
            {
                if (!vus.Add(garde.Nom))
                {
                    fautes.Add($"la run garde {garde.Nom} deux fois");
                }
                if (!porteALaFin.Contains(garde.Nom))
                {
                    fautes.Add($"la run garde {garde.Nom}, que le héros ne portait pas à la fin");
                }
            }
            if (recit.Fin != FinDeRun.EnCours)
            {
                List<string> deduit = PorteEnQuittantLeDernierLieu(recit);
                var dit = new List<string>(porteALaFin);
                deduit.Sort(StringComparer.Ordinal);
                dit.Sort(StringComparer.Ordinal);
                if (string.Join(", ", deduit) != string.Join(", ", dit))
                {
                    fautes.Add($"la run dit que le héros portait {Lister(dit)} à la fin : ses salles et ses haltes donnent {Lister(deduit)}");
                }
            }
            if (recit.Fin == FinDeRun.Finie)
            {
                var final = new List<string>();
                foreach (Objet objet in recit.EquipementFinal)
                {
                    final.Add(objet.Nom);
                }
                var porte = new List<string>(porteALaFin);
                final.Sort(StringComparer.Ordinal);
                porte.Sort(StringComparer.Ordinal);
                if (string.Join(", ", final) != string.Join(", ", porte))
                {
                    fautes.Add($"la run finie dit que le héros portait {Lister(porte)} à la fin : il finit avec {Lister(final)}");
                }
            }
        }

        // Les noms de ce que le héros porte en quittant le dernier lieu joué du récit. Après une salle : ce qu'il portait
        // en la nettoyant, l'emplacement de l'objet du seuil changé s'il l'a équipé (le seuil n'échange que cet
        // emplacement). Après une halte : ce qu'il portait en arrivant, changé par ses achats et ses reprises. Sans lieu
        // quitté : ses gardés du départ.
        private static List<string> PorteEnQuittantLeDernierLieu(RecitDeRun recit)
        {
            var porte = new Dictionary<string, string>();
            SalleJouee? salle = recit.Salles.Count > 0 ? recit.Salles[recit.Salles.Count - 1] : null;
            HalteJouee? halte = recit.Haltes.Count > 0 ? recit.Haltes[recit.Haltes.Count - 1] : null;
            if (halte != null && (salle == null || halte.ApresSerie >= salle.Serie))
            {
                foreach (Objet objet in halte.EquipementEnArrivant)
                {
                    porte[objet.Emplacement] = objet.Nom;
                }
                var avantLAchat = new Dictionary<string, string?>();
                foreach (OperationDEtal operation in halte.Operations)
                {
                    string emplacement = operation.Objet.Emplacement;
                    if (operation.Nature == NatureDOperation.Achat)
                    {
                        avantLAchat[emplacement] = porte.TryGetValue(emplacement, out string? ancien) ? ancien : null;
                        porte[emplacement] = operation.Objet.Nom;
                    }
                    else if (avantLAchat.TryGetValue(emplacement, out string? ancien) && ancien != null)
                    {
                        porte[emplacement] = ancien;
                    }
                    else
                    {
                        porte.Remove(emplacement);
                    }
                }
            }
            else if (salle != null)
            {
                foreach (Objet objet in salle.EquipementAvant)
                {
                    porte[objet.Emplacement] = objet.Nom;
                }
                if (salle.Donne != null && salle.Equipe)
                {
                    porte[salle.Donne.Emplacement] = salle.Donne.Nom;
                }
            }
            else
            {
                foreach (Objet objet in recit.GardesAuDepart)
                {
                    porte[objet.Emplacement] = objet.Nom;
                }
            }
            return new List<string>(porte.Values);
        }

        // Les noms des objets que le seuil et les portes peuvent tirer : le répertoire du départ, ou tout le butin quand le
        // récit ne le dit pas, sans les objets gardés.
        private static HashSet<string> Tirables(Butin butin, RecitDeRun recit)
        {
            HashSet<string> tirables = recit.Repertoire == null ? NomsDe(butin.Objets) : NomsDe(recit.Repertoire);
            foreach (Objet garde in recit.GardesAuDepart)
            {
                tirables.Remove(garde.Nom);
            }
            return tirables;
        }

        private static HashSet<string> NomsDe(IReadOnlyList<Objet> objets)
        {
            var noms = new HashSet<string>();
            foreach (Objet objet in objets)
            {
                noms.Add(objet.Nom);
            }
            return noms;
        }

        private static string Lister(List<string> noms) => noms.Count == 0 ? "rien" : string.Join(", ", noms);

        // La série la plus avancée que la run a entamée : celle de sa dernière salle, ou celle où le héros est tombé.
        private static int SerieEntamee(RecitDeRun recit)
        {
            int serie = recit.SerieDeLaMort;
            foreach (SalleJouee salle in recit.Salles)
            {
                serie = Math.Max(serie, salle.Serie);
            }
            return serie;
        }

        // Vrai si l'emplacement a un objet parmi les noms admis, ni porté ni réservé, d'une rareté de poids non nul aux
        // poids de la run. Les objets se comparent par leur nom, unique dans un butin : le récit peut venir d'une autre
        // lecture du même fichier.
        private static bool Tirable(Butin butin, IReadOnlyList<int> poids, string emplacement, IReadOnlyList<Objet> equipement, IReadOnlyList<Objet> reserves, HashSet<string> admis)
        {
            foreach (Objet objet in butin.Objets)
            {
                if (objet.Emplacement == emplacement && admis.Contains(objet.Nom) && poids[(int)objet.Rarete] > 0 && !NomParmi(equipement, objet.Nom) && !NomParmi(reserves, objet.Nom))
                {
                    return true;
                }
            }
            return false;
        }

        // Les poids des raretés de la run : ceux que dit le récit, ou ceux du fichier d'objets quand il ne les dit pas.
        private static IReadOnlyList<int> PoidsDuRecit(Butin butin, RecitDeRun recit) =>
            recit.Poids ?? new[] { butin.Poids(Rarete.Commun), butin.Poids(Rarete.Rare), butin.Poids(Rarete.Legendaire) };

        // Chaque contrainte prise est déclarée par le plan, une seule fois ; la run tire avec les poids que le plan donne
        // pour leur nombre, et un récit qui ne dit pas ses poids n'a pas de contrainte.
        private static void VerifierLesContraintes(PlanDeRun plan, Butin butin, RecitDeRun recit, List<string> fautes)
        {
            var vues = new HashSet<string>();
            foreach (string nom in recit.Contraintes)
            {
                if (plan.Trouver(nom) == null)
                {
                    fautes.Add($"la run porte la contrainte {nom}, que le plan ne déclare pas");
                }
                if (!vues.Add(nom))
                {
                    fautes.Add($"la run porte la contrainte {nom} deux fois");
                }
            }
            if (recit.Poids == null)
            {
                if (recit.Contraintes.Count > 0)
                {
                    fautes.Add($"la run porte {recit.Contraintes.Count.ToString(Invariante)} contrainte(s) et ne dit pas ses poids");
                }
                return;
            }
            IReadOnlyList<int> attendus = plan.PoidsDuButin(recit.Contraintes.Count, butin);
            bool egaux = recit.Poids.Count == attendus.Count;
            for (int r = 0; egaux && r < attendus.Count; r++)
            {
                egaux = recit.Poids[r] == attendus[r];
            }
            if (!egaux)
            {
                fautes.Add($"la run tire avec les poids {string.Join(" / ", recit.Poids)} : ses {recit.Contraintes.Count.ToString(Invariante)} contrainte(s) lui donnent {string.Join(" / ", attendus)}");
            }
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

        private static HalteJouee? HalteApres(RecitDeRun recit, int serie)
        {
            foreach (HalteJouee halte in recit.Haltes)
            {
                if (halte.ApresSerie == serie)
                {
                    return halte;
                }
            }
            return null;
        }

        private static RecompenseDePorte? PromesseDeLaPorte(IReadOnlyList<PorteDeRun> portes, int choisie) =>
            choisie >= 0 && choisie < portes.Count ? portes[choisie].Recompense : null;

        private static bool ALEtal(HalteJouee halte, Objet objet)
        {
            foreach (ObjetDEtal present in halte.Etal)
            {
                if (ReferenceEquals(present.Objet, objet))
                {
                    return true;
                }
            }
            return false;
        }

        // Une recherche par identité : deux butins lus du même fichier ont des objets distincts.
        private static bool Contient(IReadOnlyList<Objet> objets, Objet objet)
        {
            foreach (Objet present in objets)
            {
                if (ReferenceEquals(present, objet))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool Contient(IReadOnlyList<string> noms, string nom)
        {
            foreach (string present in noms)
            {
                if (present == nom)
                {
                    return true;
                }
            }
            return false;
        }

        private static string Lister(IReadOnlyList<PorteDeRun> portes)
        {
            var textes = new string[portes.Count];
            for (int i = 0; i < portes.Count; i++)
            {
                textes[i] = portes[i].ToString();
            }
            return textes.Length == 0 ? "aucune" : string.Join(", ", textes);
        }

        private static string Rang(int indice) => (indice + 1).ToString(Invariante);
    }
}
