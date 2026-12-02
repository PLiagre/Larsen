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
    /// Tout le hasard sort d'un seul <see cref="GenerateurAGraine"/>, dans l'ordre où la run le demande : les salles
    /// de chaque série, tirées sans remise au départ, puis les objets, les portes et les étals. Une porte ne promet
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

        public PlanDeRun Plan { get; }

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

        public Run(PlanDeRun plan, Butin butin, ulong graine)
        {
            Plan = plan ?? throw new ArgumentNullException(nameof(plan));
            Butin = butin ?? throw new ArgumentNullException(nameof(butin));
            Graine = graine;
            Equipement = new Equipement(butin);
            _hasard = new GenerateurAGraine(graine);
            _tirage = new Tirage(butin, _hasard, true);
            _salles = new string[plan.Series.Count][];
            for (int s = 0; s < plan.Series.Count; s++)
            {
                SerieDeRun serie = plan.Series[s];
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
                    _donne = _tirage.Tirer(Equipement);
                    break;
                case NatureDeRecompense.Objet:
                    _donne = _tirage.TirerDansLEmplacement(Equipement, Promesse.Emplacement!);
                    break;
                default:
                    _donne = null;
                    break;
            }
            AuSeuil = _donne;
            _emplacementDuSeuil = _donne?.Emplacement;

            bool derniereDeLaSerie = Rang == _salles[Serie].Length - 1;
            bool derniereDeLaRun = derniereDeLaSerie && Serie == _salles.Length - 1;
            if (derniereDeLaRun && Plan.Boss == null)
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

        /// <summary>Le récit de la run jusqu'ici.</summary>
        public RecitDeRun Recit
        {
            get
            {
                FinDeRun fin = Etat == EtatDeRun.Finie ? FinDeRun.Finie : Etat == EtatDeRun.Morte ? FinDeRun.Morte : FinDeRun.EnCours;
                return new RecitDeRun(Graine, _sallesJouees.ToArray(), _haltes.ToArray(), fin, _serieDeLaMort, _salleDeLaMort, Bourse.Cuivre, Equipement.Portes,
                    _bossAtteint ? Plan.Boss : null);
            }
        }

        // L'étal tire un objet par emplacement qui en a un de libre, puis deux portes sont tirées, ses objets réservés ;
        // après la dernière série, seule la porte du boss s'ouvre, sans tirage.
        private void OuvrirLaHalte()
        {
            _equipementALaHalte = Equipement.Portes;
            var objets = new List<Objet>();
            foreach (string emplacement in Butin.Emplacements)
            {
                if (_tirage.PeutTirerDansLEmplacement(Equipement, emplacement, objets))
                {
                    objets.Add(_tirage.TirerDansLEmplacement(Equipement, emplacement, objets)!);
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

        // Deux récompenses différentes, chacune aussi probable, parmi le cuivre et les emplacements qui ont un objet ni
        // porté ni réservé. Quand il ne reste que le cuivre, une seule porte.
        private IReadOnlyList<PorteDeRun> TirerDesPortes(IReadOnlyCollection<Objet> reserves)
        {
            var possibles = new List<RecompenseDePorte> { RecompenseDePorte.Cuivre };
            foreach (string emplacement in Butin.Emplacements)
            {
                if (_tirage.PeutTirerDansLEmplacement(Equipement, emplacement, reserves))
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
