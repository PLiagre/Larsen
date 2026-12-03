using System;
using System.Collections.Generic;

namespace Larsen.Coeur
{
    /// <summary>Un coup annoncé : l'attaque, le temps où son annonce a commencé, et celui où elle frappera.</summary>
    public readonly struct CoupAnnonce
    {
        public string Attaque { get; }

        public long DebutDeLAnnonce { get; }

        public long Frappe { get; }

        public CoupAnnonce(string attaque, long debutDeLAnnonce, long frappe)
        {
            Attaque = attaque;
            DebutDeLAnnonce = debutDeLAnnonce;
            Frappe = frappe;
        }
    }

    /// <summary>
    /// Le combat du boss, mené temps par temps. Le jeu lit sur l'horloge audio le temps en cours, la section que le
    /// morceau fait entendre et le premier temps de la mesure où elle a commencé, et les donne à <see cref="Avancer"/> ;
    /// jamais une image ni l'horloge du système. Le combat traite dans l'ordre chaque temps entier depuis le dernier
    /// appel : il ne dépend pas de la cadence des images.
    ///   - La phase est la section entendue. Le boss entre dans la première quand sa section s'entend, puis dans la
    ///     suivante seulement quand il l'a demandée et qu'elle s'entend : aucune phase n'est sautée. Le cycle d'une
    ///     phase se compte depuis le premier temps de la mesure où sa section a commencé ; une section qui tourne ne
    ///     le remet pas à zéro.
    ///   - Un coup <c>attaque@c</c> frappe aux temps du cycle égaux à c et commence son annonce <c>annonce</c> temps
    ///     plus tôt. Une annonce ne commence qu'au plus tôt au temps où la phase est entrée, où l'étourdissement
    ///     finit, ou au temps qui suit une reprise ; jamais pendant la suspension, le chancellement ou après la
    ///     chute. Aucun coup ne frappe donc moins de <c>annonce</c> temps après l'une de ces bornes.
    ///   - Les dégâts ne mordent que sur la part de la phase entendue, jamais au-delà. La part vidée, ses coups
    ///     annoncés sont abandonnés ; hors du final il chancelle (il ne lance plus rien, ne perd plus rien) et la
    ///     section suivante est demandée une seule fois ; au final, il tombe.
    ///   - Chaque phase part avec la vie de son plan fois <see cref="FacteurDeVie"/> (1 sans contrainte), arrondie
    ///     au point supérieur : la vie restante, la part et le récit disent cette vie endurcie.
    ///   - Un renvoi retire <see cref="PlanDuBoss.Renvoi"/> points, abandonne les coups annoncés et l'étourdit
    ///     <see cref="PlanDuBoss.Etourdissement"/> temps.
    ///   - Suspendu (la pause, le héros tombé), il abandonne ses coups annoncés et n'en lance aucun.
    /// Une attaque n'a qu'un nom et une annonce : rien ne retire son effet à un geste hors du temps.
    /// </summary>
    public sealed class CombatDuBoss
    {
        // Le prochain temps à traiter ; long.MinValue tant que le boss n'est entré dans aucune phase.
        private long _prochain = long.MinValue;
        private long _dernierVu = long.MinValue;
        // Le temps 0 du cycle de la phase en cours.
        private long _debutDuCycle;
        // Le premier temps où une annonce peut commencer.
        private long _borne;
        private readonly int[] _vies;
        private readonly List<CoupAnnonce> _annonces = new List<CoupAnnonce>();

        public PlanDuBoss Plan { get; }

        public RecitDuBoss Recit { get; } = new RecitDuBoss();

        /// <summary>Le rang de la phase en cours, à partir de 0 ; -1 tant que la section de la première ne s'entend pas.</summary>
        public int Phase { get; private set; } = -1;

        /// <summary>Ce qui reste de la part de la phase en cours ; la vie de la première avant qu'elle s'entende.</summary>
        public int VieDeLaPart => _vies[Math.Max(Phase, 0)];

        /// <summary>Ce qui reste de toutes les parts réunies.</summary>
        public int VieRestante
        {
            get
            {
                int vie = 0;
                foreach (int part in _vies)
                {
                    vie += part;
                }
                return vie;
            }
        }

        /// <summary>Vrai quand une part est vidée hors du final et que la section suivante ne s'entend pas encore.</summary>
        public bool Chancelle { get; private set; }

        public bool Tombe { get; private set; }

        public bool Suspendu { get; private set; }

        /// <summary>La section demandée au morceau quand le boss chancelle ; <c>null</c> sinon.</summary>
        public string? SectionDemandee => Chancelle ? Plan.Phases[Phase + 1].Section : null;

        /// <summary>Le premier temps où le boss étourdi peut de nouveau commencer une annonce ; -1 s'il n'a jamais été étourdi.</summary>
        public long FinDeLEtourdissement { get; private set; } = -1;

        /// <summary>Les coups annoncés qui n'ont pas encore frappé, dans l'ordre de leur annonce.</summary>
        public IReadOnlyList<CoupAnnonce> CoupsAnnonces => _annonces;

        /// <summary>Le facteur qui endurcit la vie de chaque phase ; 1 sans contrainte.</summary>
        public decimal FacteurDeVie { get; }

        // La vie de chaque phase au départ, endurcie par le facteur.
        private readonly int[] _viesAuDepart;

        public CombatDuBoss(PlanDuBoss plan) : this(plan, 1m)
        {
        }

        /// <summary>
        /// Un combat où chaque phase part avec sa vie fois <paramref name="facteurDeVie"/> (1 ou plus), arrondie au
        /// point supérieur ; un facteur sous 1 est refusé. Le renvoi, l'étourdissement, les annonces et le cycle
        /// restent ceux du plan.
        /// </summary>
        public CombatDuBoss(PlanDuBoss plan, decimal facteurDeVie)
        {
            Plan = plan ?? throw new ArgumentNullException(nameof(plan));
            FacteurDeVie = facteurDeVie;
            _vies = new int[plan.Phases.Count];
            for (int i = 0; i < _vies.Length; i++)
            {
                _vies[i] = ChiffresDesContraintes.VieEndurcie(plan.Phases[i].Vie, facteurDeVie);
            }
            _viesAuDepart = (int[])_vies.Clone();
        }

        /// <summary>La vie de la phase de rang <paramref name="rang"/> (à partir de 0) au départ du combat, endurcie par le facteur.</summary>
        public int VieDeLaPhase(int rang)
        {
            if (rang < 0 || rang >= _viesAuDepart.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(rang), rang, $"le boss a {_viesAuDepart.Length} phases, de 0 à {_viesAuDepart.Length - 1}");
            }
            return _viesAuDepart[rang];
        }

        /// <summary>
        /// Mène le combat jusqu'au temps <paramref name="temps"/> compris : le morceau y fait entendre
        /// <paramref name="section"/>, commencée au premier temps de la mesure <paramref name="debutDeLaMesure"/>.
        /// Un temps déjà traité ne se rejoue pas ; un temps qui recule est une erreur.
        /// </summary>
        public void Avancer(long temps, string section, long debutDeLaMesure)
        {
            if (section == null)
            {
                throw new ArgumentNullException(nameof(section));
            }
            if (debutDeLaMesure > temps)
            {
                throw new ArgumentOutOfRangeException(nameof(debutDeLaMesure), debutDeLaMesure, $"la section entendue commence après le temps en cours {temps}");
            }
            VerifierLeTemps(temps);
            _dernierVu = temps;
            if (Tombe)
            {
                return;
            }

            // La phase où le boss peut entrer : la première, tant qu'il n'en a aucune ; la suivante, quand il l'a demandée.
            bool entre = Phase < 0 ? section == Plan.Phases[0].Section : Chancelle && section == SectionDemandee;
            if (Phase < 0 && !entre)
            {
                return;
            }
            if (_prochain == long.MinValue)
            {
                _prochain = debutDeLaMesure;
            }
            long entree = entre ? Math.Max(debutDeLaMesure, _prochain) : long.MaxValue;
            for (long t = _prochain; t <= temps; t++)
            {
                if (t == entree)
                {
                    Entrer(t, debutDeLaMesure);
                }
                TraiterLeTemps(t);
            }
            _prochain = Math.Max(_prochain, temps + 1);
        }

        /// <summary>Un coup du héros retire <paramref name="points"/> à la part de la phase entendue, au plus ce qu'il en reste.</summary>
        public void Blesser(long temps, int points)
        {
            if (points < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(points), points, "des dégâts sont positifs ou nuls");
            }
            AvancerSansChangement(temps);
            Mordre(temps, points);
        }

        /// <summary>Un coup du boss lui est renvoyé : il perd le renvoi, ses coups annoncés, et reste étourdi.</summary>
        public void Renvoyer(long temps)
        {
            AvancerSansChangement(temps);
            if (!EstEngage)
            {
                return;
            }
            Recit.Ajouter(EvenementDuBoss.Renvoi(temps, Phase));
            if (Mordre(temps, Plan.Renvoi))
            {
                return;
            }
            Abandonner(temps);
            long fin = temps + Plan.Etourdissement;
            FinDeLEtourdissement = Math.Max(FinDeLEtourdissement, fin);
            _borne = Math.Max(_borne, fin);
            Recit.Ajouter(EvenementDuBoss.Etourdi(temps, Phase, fin));
        }

        /// <summary>Le combat est suspendu (la pause, le héros tombé) : les coups annoncés sont abandonnés, aucun ne s'annonce.</summary>
        public void Suspendre(long temps)
        {
            AvancerSansChangement(temps);
            if (Suspendu || Tombe)
            {
                return;
            }
            Suspendu = true;
            Recit.Ajouter(EvenementDuBoss.Suspendu(temps, Phase));
            Abandonner(temps);
        }

        /// <summary>Le combat reprend : la prochaine annonce commence au plus tôt au temps qui suit.</summary>
        public void Reprendre(long temps)
        {
            AvancerSansChangement(temps);
            if (!Suspendu || Tombe)
            {
                return;
            }
            Suspendu = false;
            _borne = Math.Max(_borne, temps + 1);
            Recit.Ajouter(EvenementDuBoss.Repris(temps, Phase));
        }

        // Le boss peut lancer, recevoir et perdre : entré dans une phase, ni chancelant, ni tombé.
        private bool EstEngage => Phase >= 0 && !Chancelle && !Tombe;

        private void VerifierLeTemps(long temps)
        {
            if (temps < _dernierVu)
            {
                throw new ArgumentOutOfRangeException(nameof(temps), temps, $"le temps recule : déjà au temps {_dernierVu}");
            }
        }

        // Les temps jusqu'à celui d'un geste, sans changement de section.
        private void AvancerSansChangement(long temps)
        {
            VerifierLeTemps(temps);
            _dernierVu = temps;
            if (Phase < 0 || Tombe)
            {
                return;
            }
            for (long t = _prochain; t <= temps; t++)
            {
                TraiterLeTemps(t);
            }
            _prochain = Math.Max(_prochain, temps + 1);
        }

        private void Entrer(long temps, long debutDeLaMesure)
        {
            Phase++;
            Chancelle = false;
            _debutDuCycle = debutDeLaMesure;
            _borne = Math.Max(_borne, temps);
            PhaseDuBoss phase = Plan.Phases[Phase];
            Recit.Ajouter(EvenementDuBoss.PhaseEntree(temps, Phase, phase.Section, debutDeLaMesure, _vies[Phase]));
        }

        // Un temps : les coups qui y frappent, puis les annonces qui y commencent.
        private void TraiterLeTemps(long temps)
        {
            for (int i = 0; i < _annonces.Count;)
            {
                if (_annonces[i].Frappe == temps)
                {
                    Recit.Ajouter(EvenementDuBoss.CoupFrappe(temps, Phase, _annonces[i].Attaque, _annonces[i].DebutDeLAnnonce));
                    _annonces.RemoveAt(i);
                }
                else
                {
                    i++;
                }
            }
            if (!EstEngage || Suspendu || temps < _borne)
            {
                return;
            }
            PhaseDuBoss phase = Plan.Phases[Phase];
            foreach (CoupDuBoss coup in phase.Coups)
            {
                long frappe = temps + Plan.Attaque(coup.Attaque).Annonce;
                if ((frappe - _debutDuCycle) % phase.Cycle == coup.Temps)
                {
                    _annonces.Add(new CoupAnnonce(coup.Attaque, temps, frappe));
                    Recit.Ajouter(EvenementDuBoss.CoupAnnonce(temps, Phase, coup.Attaque, frappe));
                }
            }
        }

        // Retire des points à la part entendue ; vrai si la part vient d'être vidée.
        private bool Mordre(long temps, int points)
        {
            if (!EstEngage || points == 0)
            {
                return false;
            }
            int retire = Math.Min(points, _vies[Phase]);
            _vies[Phase] -= retire;
            Recit.Ajouter(EvenementDuBoss.Degats(temps, Phase, retire, _vies[Phase]));
            if (_vies[Phase] > 0)
            {
                return false;
            }
            PhaseDuBoss phase = Plan.Phases[Phase];
            Recit.Ajouter(EvenementDuBoss.PartVidee(temps, Phase, phase.Section));
            Abandonner(temps);
            if (Phase == Plan.Phases.Count - 1)
            {
                Tombe = true;
                Recit.Ajouter(EvenementDuBoss.Tombe(temps, Phase));
            }
            else
            {
                Chancelle = true;
                Recit.Ajouter(EvenementDuBoss.SectionDemandee(temps, Phase, Plan.Phases[Phase + 1].Section));
            }
            return true;
        }

        private void Abandonner(long temps)
        {
            foreach (CoupAnnonce coup in _annonces)
            {
                Recit.Ajouter(EvenementDuBoss.CoupAbandonne(temps, Phase, coup.Attaque, coup.DebutDeLAnnonce, coup.Frappe));
            }
            _annonces.Clear();
        }
    }
}
