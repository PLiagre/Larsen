using System;
using System.Collections.Generic;

namespace Larsen.Coeur
{
    /// <summary>Où en est une run : dans une salle, sur son seuil nettoyé, à une halte, finie, morte, ou au boss.</summary>
    public enum EtatDeRun
    {
        EnSalle,
        SurLeSeuil,
        ALaHalte,
        Finie,
        Morte,
        AuBoss,
    }

    /// <summary>
    /// Une run, d'après un plan et un butin, à graine donnée. Elle va de salle en salle : <see cref="Nettoyer"/> paie
    /// la salle et pose sur le seuil l'objet que sa porte promettait, puis propose les portes suivantes ;
    /// <see cref="Prendre"/> passe une porte. La dernière salle d'une série n'ouvre qu'une porte, vers la halte ; la
    /// dernière de la run, vers la fin, ou vers une halte de plus quand le plan a un boss. À la halte, un étal vend un
    /// objet par emplacement, puis deux portes ouvrent la série suivante ; après la dernière série, une seule porte
    /// mène au boss, qui ne promet rien. <see cref="VaincreLeBoss"/> finit la run sans rien payer ;
    /// <see cref="Mourir"/>, en salle ou au boss, vide la bourse et l'équipement et clôt la run.
    /// </summary>
    /// <remarks>
    /// Une run part de l'état d'un joueur (<see cref="EtatDuJoueur"/>) : elle porte dès le départ les objets qu'il
    /// garde, et son répertoire, figé au départ, borne ce que le seuil donne et ce que les portes promettent ; l'étal
    /// tire dans tout le butin, et ce qu'il dresse hors du répertoire est rencontré. Un objet gardé ne se tire jamais
    /// de la run, même reposé sur un seuil. À la fin, la run retient ce que le héros portait et en garde au plus
    /// <see cref="PlanDeRun.Garde"/> objets (<see cref="Garder"/>) ; <see cref="EtatSuivant"/> donne l'état de la run
    /// d'après.
    /// </remarks>
    /// <remarks>
    /// La run prend à son départ les contraintes de l'état, qui ne changent plus jusqu'à sa fin : elles lui donnent ses
    /// quatre chiffres (<see cref="Chiffres"/>) et les poids des raretés de tous ses tirages, le premier objet, les portes
    /// et les étals (<see cref="PlanDeRun.PoidsDuButin"/>). Sans contrainte, ce sont les poids du fichier d'objets, et la
    /// run se joue graine pour graine comme avant. Le boss vaincu ajoute une victoire à l'état suivant ; les contraintes
    /// prises y restent.
    /// </remarks>
    /// <remarks>
    /// La run se joue dans un lieu du plan (<see cref="Lieu"/>), celui que l'état a choisi ou le premier : ses salles se
    /// tirent dans les séries de ce lieu seulement, et elle mène à son boss. Les gains, les prix, la garde, les contraintes
    /// et le butin sont ceux de tout le plan. Le lieu reste dans l'état suivant. Dans le premier lieu, la run est, graine
    /// pour graine, celle du même fichier sans lieu.
    /// </remarks>
    /// <remarks>
    /// Tout le hasard sort d'un seul <see cref="GenerateurAGraine"/>, dans l'ordre où la run le demande : les salles
    /// de chaque série, tirées sans remise au départ, puis les objets, les portes et les étals. Quand le lieu déclare sa
    /// première salle (<see cref="LieuDeRun.PremiereSalle"/>), elle est placée en tête de la première série une fois les
    /// salles tirées, sans rien demander de plus au hasard. Une porte ne promet
    /// que ce qu'elle peut tenir : un emplacement n'est proposé que s'il a un objet ni porté ni réservé (l'objet du
    /// seuil, ceux de l'étal), et ce que le héros échange ensuite ne fait que libérer des objets. Si l'objet promis
    /// ne se tire pas, rien n'est posé et le récit le dit : jamais un autre objet. Le boss ne déplace pas le hasard :
    /// la dernière salle n'ouvre qu'une porte, sans tirage, avec ou sans lui, et l'étal de la halte d'avant le boss se
    /// tire après la dernière salle.
    /// </remarks>
    public sealed class Run
    {
        private readonly GenerateurAGraine _hasard;
        private readonly Tirage _tirage;
        private readonly string[][] _salles;
        private readonly List<SalleJouee> _sallesJouees = new List<SalleJouee>();
        private readonly List<HalteJouee> _haltes = new List<HalteJouee>();
        private IReadOnlyList<PorteDeRun> _portes = new PorteDeRun[0];

        // La salle nettoyée en cours.
        private IReadOnlyList<Objet> _equipementAvant = new Objet[0];
        private Objet? _donne;
        private string? _emplacementDuSeuil;
        private int _cuivreGagne;

        // La halte en cours.
        private IReadOnlyList<Objet> _equipementALaHalte = new Objet[0];
        private List<ObjetDEtal> _etalDresse = new List<ObjetDEtal>();
        private List<OperationDEtal> _operations = new List<OperationDEtal>();

        private int _serieDeLaMort = -1;
        private string? _salleDeLaMort;
        private bool _bossAtteint;

        // Ce que le seuil et les portes peuvent tirer (le répertoire du départ sans les gardés), ce que l'étal peut
        // tirer (tout le butin sans les gardés), ce que la run a rencontré, puis à la fin ce que le héros portait et ce
        // qu'il en garde.
        private readonly Objet[] _tirables;
        private readonly Objet[] _vendables;
        private readonly List<Objet> _rencontres = new List<Objet>();
        private IReadOnlyList<Objet> _porteALaFin = new Objet[0];
        private Objet[] _gardes = new Objet[0];

        // Les contraintes prises au départ et les poids des raretés qu'elles donnent.
        private readonly Contrainte[] _contraintes;
        private readonly int[] _poids;

        public PlanDeRun Plan { get; }

        /// <summary>
        /// Le lieu de la run, celui que l'état du départ a choisi, ou le premier du plan ; il ne change pas jusqu'à sa fin.
        /// Ses séries donnent les salles de la run, et son boss celui qu'elle affronte.
        /// </summary>
        public LieuDeRun Lieu { get; }

        public Butin Butin { get; }

        public ulong Graine { get; }

        public Bourse Bourse { get; } = new Bourse();

        public Equipement Equipement { get; }

        public EtatDeRun Etat { get; private set; } = EtatDeRun.EnSalle;

        /// <summary>La série en cours, comptée à partir de 0 ; à la halte, celle qu'elle suit ; au boss, la dernière.</summary>
        public int Serie { get; private set; }

        /// <summary>Le rang de la salle en cours dans sa série, compté à partir de 0.</summary>
        public int Rang { get; private set; }

        /// <summary>Le nom de la salle en cours, ou de la dernière nettoyée.</summary>
        public string Salle => _salles[Serie][Rang];

        /// <summary>Ce que la porte de la salle en cours promettait.</summary>
        public RecompenseDePorte Promesse { get; private set; } = RecompenseDePorte.PremierObjet;

        /// <summary>L'objet posé sur le seuil ; <c>null</c> hors du seuil ou quand rien n'y est posé.</summary>
        public Objet? AuSeuil { get; private set; }

        /// <summary>Les portes proposées sur le seuil ou à la halte ; aucune ailleurs.</summary>
        public IReadOnlyList<PorteDeRun> Portes => _portes;

        /// <summary>L'étal de la halte ; <c>null</c> hors de la halte.</summary>
        public Etal? Etal { get; private set; }

        /// <summary>Les salles de chaque série, dans l'ordre où elles se jouent.</summary>
        public IReadOnlyList<IReadOnlyList<string>> SallesTirees => _salles;

        /// <summary>L'état du joueur au départ de la run : son répertoire, figé pour toute la run, et ce qu'il garde.</summary>
        public EtatDuJoueur EtatDeDepart { get; }

        /// <summary>Les objets dressés à un étal hors du répertoire du départ, dans l'ordre où ils l'ont été.</summary>
        public IReadOnlyList<Objet> Rencontres => _rencontres;

        /// <summary>Ce que le héros portait à la fin de la run, avant que la mort le vide ; rien tant qu'elle n'est pas finie.</summary>
        public IReadOnlyList<Objet> PorteALaFin => _porteALaFin;

        /// <summary>Les objets que le héros garde de cette run, dans l'ordre des emplacements ; rien tant qu'elle n'est pas finie.</summary>
        public IReadOnlyList<Objet> Gardes => _gardes;

        /// <summary>Les contraintes prises au départ, dans l'ordre de l'état du joueur ; elles ne changent plus.</summary>
        public IReadOnlyList<Contrainte> Contraintes => _contraintes;

        /// <summary>Les quatre chiffres de la run, d'après ses contraintes ; sans contrainte, ils ne changent rien.</summary>
        public ChiffresDesContraintes Chiffres { get; }

        /// <summary>Le poids de la rareté dans tous les tirages de la run.</summary>
        public int Poids(Rarete rarete) => _poids[(int)rarete];

        /// <summary>La run d'un joueur qui part de rien : le répertoire est le départ du butin, rien n'est gardé.</summary>
        public Run(PlanDeRun plan, Butin butin, ulong graine) : this(plan, butin, graine, EtatDuJoueur.Depart(butin ?? throw new ArgumentNullException(nameof(butin))))
        {
        }

        /// <summary>
        /// La run d'un joueur dans l'état <paramref name="etat"/> : il part en portant ses objets gardés, et sous les
        /// contraintes qu'il a prises. Un état d'une autre lecture du butin, qui garde plus d'objets que
        /// <see cref="PlanDeRun.Garde"/>, qui porte une contrainte ou qui a choisi un lieu que le plan ne déclare pas, est
        /// refusé ; une première ligne de butin qui n'est pas meilleure que les poids du fichier d'objets aussi
        /// (<see cref="PlanDeRun.VerifierLeButin"/>). Sans lieu choisi, la run part dans le premier lieu du plan.
        /// </summary>
        public Run(PlanDeRun plan, Butin butin, ulong graine, EtatDuJoueur etat)
        {
            Plan = plan ?? throw new ArgumentNullException(nameof(plan));
            Butin = butin ?? throw new ArgumentNullException(nameof(butin));
            EtatDeDepart = etat ?? throw new ArgumentNullException(nameof(etat));
            if (!ReferenceEquals(etat.Butin, butin))
            {
                throw new ArgumentException("l'état du joueur vient d'une autre lecture du butin", nameof(etat));
            }
            if (etat.Gardes.Count > plan.Garde)
            {
                throw new ArgumentException($"l'état garde {etat.Gardes.Count} objet(s) : le plan n'en laisse garder que {plan.Garde}", nameof(etat));
            }
            Lieu = plan.TrouverLeLieu(etat.Lieu)
                ?? throw new ArgumentException($"l'état a choisi le lieu {etat.Lieu}, que le plan ne déclare pas", nameof(etat));
            plan.VerifierLeButin(butin);
            var contraintes = new List<Contrainte>();
            foreach (string nom in etat.Contraintes)
            {
                contraintes.Add(plan.Trouver(nom) ?? throw new ArgumentException($"l'état porte la contrainte {nom}, que le plan ne déclare pas", nameof(etat)));
            }
            _contraintes = contraintes.ToArray();
            Chiffres = new ChiffresDesContraintes(_contraintes);
            var poids = plan.PoidsDuButin(_contraintes.Length, butin);
            _poids = new[] { poids[0], poids[1], poids[2] };
            Graine = graine;
            Equipement = new Equipement(butin);
            var tirables = new List<Objet>();
            var vendables = new List<Objet>();
            foreach (Objet objet in butin.Objets)
            {
                if (Parmi(etat.Gardes, objet))
                {
                    Equipement.Equiper(objet);
                    continue;
                }
                vendables.Add(objet);
                if (etat.Connait(objet))
                {
                    tirables.Add(objet);
                }
            }
            _tirables = tirables.ToArray();
            _vendables = vendables.ToArray();
            _hasard = new GenerateurAGraine(graine);
            _tirage = new Tirage(butin, _hasard, true, _poids);
            _salles = new string[Lieu.Series.Count][];
            for (int s = 0; s < Lieu.Series.Count; s++)
            {
                SerieDeRun serie = Lieu.Series[s];
                var liste = new List<string>(serie.Salles);
                var tirees = new string[serie.SallesJouees];
                for (int i = 0; i < tirees.Length; i++)
                {
                    int choisie = i + (int)_hasard.Entier(liste.Count - i);
                    (liste[i], liste[choisie]) = (liste[choisie], liste[i]);
                    tirees[i] = liste[i];
                }
                _salles[s] = tirees;
            }
            PlacerLaPremiereSalle();
        }

        // La salle que le lieu déclare ouvre la run. La première série est tirée comme sans déclaration, le hasard
        // consommé de même : la salle déclarée change de place avec celle qui était en tête, ou la remplace si elle
        // n'avait pas été tirée. Le reste de la run ne bouge pas.
        private void PlacerLaPremiereSalle()
        {
            string? premiere = Lieu.PremiereSalle;
            if (premiere == null)
            {
                return;
            }
            string[] serie = _salles[0];
            int place = Array.IndexOf(serie, premiere);
            if (place > 0)
            {
                serie[place] = serie[0];
            }
            serie[0] = premiere;
        }

        /// <summary>
        /// La salle en cours est nettoyée : la bourse gagne le cuivre de la salle, et celui de la porte si elle
        /// promettait du cuivre ; l'objet promis est tiré et posé sur le seuil ; les portes suivantes sont proposées.
        /// </summary>
        public void Nettoyer()
        {
            Exiger(EtatDeRun.EnSalle, "nettoyer une salle");
            _equipementAvant = Equipement.Portes;
            _cuivreGagne = Plan.GainParSalle + (Promesse.Nature == NatureDeRecompense.Cuivre ? Plan.GainDuCuivre : 0);
            Bourse.Ajouter(_cuivreGagne);
            switch (Promesse.Nature)
            {
                case NatureDeRecompense.PremierObjet:
                    _donne = _tirage.Tirer(Equipement, _tirables);
                    break;
                case NatureDeRecompense.Objet:
                    _donne = _tirage.TirerDansLEmplacement(Equipement, Promesse.Emplacement!, null, _tirables);
                    break;
                default:
                    _donne = null;
                    break;
            }
            AuSeuil = _donne;
            _emplacementDuSeuil = _donne?.Emplacement;

            bool derniereDeLaSerie = Rang == _salles[Serie].Length - 1;
            bool derniereDeLaRun = derniereDeLaSerie && Serie == _salles.Length - 1;
            if (derniereDeLaRun && Lieu.Boss == null)
            {
                _portes = new[] { PorteDeRun.VersLaFin };
            }
            else if (derniereDeLaSerie)
            {
                _portes = new[] { PorteDeRun.VersLaHalte };
            }
            else
            {
                _portes = TirerDesPortes(AuSeuil == null ? new Objet[0] : new[] { AuSeuil });
            }
            Etat = EtatDeRun.SurLeSeuil;
        }

        /// <summary>
        /// Sur le seuil, échange ce qui y est posé avec ce que porte son emplacement, comme le bouton d'équipement :
        /// l'objet s'équipe et l'ancien prend sa place (rien si l'emplacement était vide) ; échanger de nouveau
        /// reprend l'ancien. Rend faux quand rien ne s'échange.
        /// </summary>
        public bool EchangerSurLeSeuil()
        {
            Exiger(EtatDeRun.SurLeSeuil, "échanger sur le seuil");
            if (_emplacementDuSeuil == null)
            {
                return false;
            }
            if (AuSeuil != null)
            {
                AuSeuil = Equipement.Equiper(AuSeuil);
                return true;
            }
            AuSeuil = Equipement.Retirer(_emplacementDuSeuil);
            return AuSeuil != null;
        }

        /// <summary>À la halte, achète l'objet de l'étal à cet emplacement (<see cref="Etal.Acheter"/>).</summary>
        public bool Acheter(string emplacement)
        {
            Exiger(EtatDeRun.ALaHalte, "acheter à l'étal");
            Objet? objet = Etal!.AVendre(emplacement);
            int prix = Etal.Prix(emplacement);
            if (objet == null || !Etal.Acheter(emplacement, Bourse, Equipement))
            {
                return false;
            }
            _operations.Add(new OperationDEtal(NatureDOperation.Achat, objet, prix));
            return true;
        }

        /// <summary>À la halte, reprend l'achat de cet emplacement (<see cref="Etal.Reprendre"/>).</summary>
        public bool Reprendre(string emplacement)
        {
            Exiger(EtatDeRun.ALaHalte, "reprendre un achat");
            Objet? objet = Etal!.Achat(emplacement);
            int prix = Etal.PrixPaye(emplacement);
            if (objet == null || !Etal.Reprendre(emplacement, Bourse, Equipement))
            {
                return false;
            }
            _operations.Add(new OperationDEtal(NatureDOperation.Reprise, objet, prix));
            return true;
        }

        /// <summary>
        /// Passe la porte <paramref name="indice"/> des <see cref="Portes"/>, depuis le seuil ou la halte : l'objet
        /// laissé sur le seuil disparaît, l'étal se ferme, et la run entre dans la salle, la halte, la fin ou au boss.
        /// </summary>
        public void Prendre(int indice)
        {
            if (Etat != EtatDeRun.SurLeSeuil && Etat != EtatDeRun.ALaHalte)
            {
                throw new InvalidOperationException($"prendre une porte se fait sur le seuil ou à la halte, pas dans l'état {Etat}");
            }
            if (indice < 0 || indice >= _portes.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(indice), indice, $"la run propose {_portes.Count} porte(s)");
            }
            PorteDeRun porte = _portes[indice];
            bool depuisLaHalte = Etat == EtatDeRun.ALaHalte;
            if (depuisLaHalte)
            {
                _haltes.Add(new HalteJouee(Serie, _equipementALaHalte, _etalDresse, _operations, Bourse.Cuivre, _portes, indice));
                Etal = null;
            }
            else
            {
                bool equipe = _donne != null && Equipement.Contient(_donne);
                _sallesJouees.Add(new SalleJouee(Serie, Rang, Salle, Promesse, _equipementAvant, _donne, equipe, _cuivreGagne, Bourse.Cuivre, _portes, indice));
                AuSeuil = null;
                _donne = null;
                _emplacementDuSeuil = null;
            }

            switch (porte.Destination)
            {
                case DestinationDePorte.Fin:
                    _portes = new PorteDeRun[0];
                    Etat = EtatDeRun.Finie;
                    RetenirLaFin();
                    break;
                case DestinationDePorte.Halte:
                    OuvrirLaHalte();
                    break;
                case DestinationDePorte.Boss:
                    _portes = new PorteDeRun[0];
                    _bossAtteint = true;
                    Etat = EtatDeRun.AuBoss;
                    break;
                default:
                    if (depuisLaHalte)
                    {
                        Serie++;
                        Rang = 0;
                    }
                    else
                    {
                        Rang++;
                    }
                    Promesse = porte.Recompense!.Value;
                    _portes = new PorteDeRun[0];
                    Etat = EtatDeRun.EnSalle;
                    break;
            }
        }

        /// <summary>Le boss est vaincu : la run est finie. Il ne paie rien, ni cuivre ni objet.</summary>
        public void VaincreLeBoss()
        {
            Exiger(EtatDeRun.AuBoss, "vaincre le boss");
            Etat = EtatDeRun.Finie;
            RetenirLaFin();
        }

        /// <summary>
        /// Le héros tombe dans la salle en cours, ou face au boss : la bourse et l'équipement se vident, et la run est
        /// close. Le seuil et la halte n'ont pas de combat.
        /// </summary>
        public void Mourir()
        {
            if (Etat != EtatDeRun.EnSalle && Etat != EtatDeRun.AuBoss)
            {
                throw new InvalidOperationException($"mourir se fait dans l'état {EtatDeRun.EnSalle} ou {EtatDeRun.AuBoss}, pas dans l'état {Etat}");
            }
            RetenirLaFin();
            Bourse.Vider();
            foreach (string emplacement in Butin.Emplacements)
            {
                Equipement.Retirer(emplacement);
            }
            if (Etat == EtatDeRun.EnSalle)
            {
                _serieDeLaMort = Serie;
                _salleDeLaMort = Salle;
            }
            Etat = EtatDeRun.Morte;
        }

        /// <summary>
        /// La run finie ou morte, garde <paramref name="choix"/> : au plus <see cref="PlanDeRun.Garde"/> objets
        /// distincts, parmi ceux que le héros portait à la fin. Un choix vide ne garde rien. Un objet qu'il ne portait
        /// pas, un objet donné deux fois ou un objet de trop rendent faux et ne changent rien.
        /// </summary>
        public bool Garder(IEnumerable<Objet> choix)
        {
            if (choix == null)
            {
                throw new ArgumentNullException(nameof(choix));
            }
            if (Etat != EtatDeRun.Finie && Etat != EtatDeRun.Morte)
            {
                throw new InvalidOperationException($"garder un objet se fait à la fin de la run, pas dans l'état {Etat}");
            }
            var gardes = new List<Objet>();
            foreach (Objet objet in choix)
            {
                if (objet == null || !Parmi(_porteALaFin, objet) || Parmi(gardes, objet))
                {
                    return false;
                }
                gardes.Add(objet);
            }
            if (gardes.Count > Plan.Garde)
            {
                return false;
            }
            _gardes = DansLOrdreDuButin(gardes);
            return true;
        }

        /// <summary>
        /// L'état du joueur pour la run suivante, la run finie ou morte : le répertoire du départ plus ce qu'elle a
        /// rencontré, jamais moins, et les objets gardés ; une victoire de plus quand elle a vaincu son boss, aucune à la
        /// mort ni à une fin sans boss, quel que soit le lieu ; les contraintes prises et le lieu choisi, que le choix garde
        /// jusqu'à ce qu'on le change.
        /// </summary>
        public EtatDuJoueur EtatSuivant
        {
            get
            {
                if (Etat != EtatDeRun.Finie && Etat != EtatDeRun.Morte)
                {
                    throw new InvalidOperationException($"l'état suivant se lit à la fin de la run, pas dans l'état {Etat}");
                }
                var repertoire = new List<Objet>(EtatDeDepart.Repertoire);
                repertoire.AddRange(_rencontres);
                int victoires = EtatDeDepart.Victoires + (Etat == EtatDeRun.Finie && _bossAtteint ? 1 : 0);
                return new EtatDuJoueur(Butin, repertoire, _gardes, victoires, EtatDeDepart.Contraintes, EtatDeDepart.Lieu);
            }
        }

        /// <summary>Le récit de la run jusqu'ici.</summary>
        public RecitDeRun Recit
        {
            get
            {
                FinDeRun fin = Etat == EtatDeRun.Finie ? FinDeRun.Finie : Etat == EtatDeRun.Morte ? FinDeRun.Morte : FinDeRun.EnCours;
                return new RecitDeRun(Graine, _sallesJouees.ToArray(), _haltes.ToArray(), fin, _serieDeLaMort, _salleDeLaMort, Bourse.Cuivre, Equipement.Portes,
                    _bossAtteint ? Lieu.Boss : null, EtatDeDepart.Repertoire, EtatDeDepart.Gardes, _rencontres.ToArray(), _porteALaFin, _gardes,
                    EtatDeDepart.Victoires, EtatDeDepart.Contraintes, _poids, Lieu.Nom);
            }
        }

        // La fin de la run : ce que le héros porte, puis ce qu'il garde sans choix, les plus rares d'abord, et à rareté
        // égale ceux des premiers emplacements, au plus le nombre du plan.
        private void RetenirLaFin()
        {
            _porteALaFin = Equipement.Portes;
            var parRarete = new List<Objet>();
            for (int r = (int)Rarete.Legendaire; r >= (int)Rarete.Commun; r--)
            {
                foreach (Objet objet in _porteALaFin)
                {
                    if ((int)objet.Rarete == r && parRarete.Count < Plan.Garde)
                    {
                        parRarete.Add(objet);
                    }
                }
            }
            _gardes = DansLOrdreDuButin(parRarete);
        }

        private Objet[] DansLOrdreDuButin(List<Objet> objets)
        {
            var ranges = new List<Objet>();
            foreach (Objet objet in Butin.Objets)
            {
                if (Parmi(objets, objet))
                {
                    ranges.Add(objet);
                }
            }
            return ranges.ToArray();
        }

        // Une recherche par identité : deux butins lus du même fichier ont des objets distincts.
        private static bool Parmi(IReadOnlyList<Objet> objets, Objet objet)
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

        // L'étal tire un objet par emplacement qui en a un de libre, puis deux portes sont tirées, ses objets réservés ;
        // après la dernière série, seule la porte du boss s'ouvre, sans tirage.
        private void OuvrirLaHalte()
        {
            _equipementALaHalte = Equipement.Portes;
            var objets = new List<Objet>();
            foreach (string emplacement in Butin.Emplacements)
            {
                if (_tirage.PeutTirerDansLEmplacement(Equipement, emplacement, objets, _vendables))
                {
                    objets.Add(_tirage.TirerDansLEmplacement(Equipement, emplacement, objets, _vendables)!);
                }
            }
            foreach (Objet objet in objets)
            {
                if (!EtatDeDepart.Connait(objet) && !Parmi(_rencontres, objet))
                {
                    _rencontres.Add(objet);
                }
            }
            Etal = new Etal(Plan, Butin, objets);
            _etalDresse = new List<ObjetDEtal>();
            foreach (Objet objet in objets)
            {
                _etalDresse.Add(new ObjetDEtal(objet, Etal.Prix(objet.Emplacement)));
            }
            _operations = new List<OperationDEtal>();
            _portes = Serie == _salles.Length - 1 ? new[] { PorteDeRun.VersLeBoss } : TirerDesPortes(Etal.Reserves);
            Etat = EtatDeRun.ALaHalte;
        }

        // Deux récompenses différentes, chacune aussi probable, parmi le cuivre et les emplacements qui ont un objet du
        // répertoire, ni gardé, ni porté, ni réservé. Quand il ne reste que le cuivre, une seule porte.
        private IReadOnlyList<PorteDeRun> TirerDesPortes(IReadOnlyCollection<Objet> reserves)
        {
            var possibles = new List<RecompenseDePorte> { RecompenseDePorte.Cuivre };
            foreach (string emplacement in Butin.Emplacements)
            {
                if (_tirage.PeutTirerDansLEmplacement(Equipement, emplacement, reserves, _tirables))
                {
                    possibles.Add(RecompenseDePorte.Objet(emplacement));
                }
            }
            if (possibles.Count == 1)
            {
                return new[] { PorteDeRun.VersUneSalle(possibles[0]) };
            }
            int premiere = (int)_hasard.Entier(possibles.Count);
            int seconde = (int)_hasard.Entier(possibles.Count - 1);
            if (seconde >= premiere)
            {
                seconde++;
            }
            return new[] { PorteDeRun.VersUneSalle(possibles[premiere]), PorteDeRun.VersUneSalle(possibles[seconde]) };
        }

        private void Exiger(EtatDeRun etat, string geste)
        {
            if (Etat != etat)
            {
                throw new InvalidOperationException($"{geste} se fait dans l'état {etat}, pas dans l'état {Etat}");
            }
        }
    }
}
