using System;
using System.Collections.Generic;

namespace Larsen.Coeur
{
    /// <summary>
    /// L'étal d'une halte : au plus un objet à vendre par emplacement, au prix de sa rareté lu dans le plan de
    /// run. Acheter échange comme sur le seuil : l'objet s'équipe et l'ancien reste à l'étal. Un achat se reprend
    /// tant que la halte dure : l'ancien revient au héros et la bourse rend le prix payé. Un achat refusé ne
    /// change ni la bourse, ni l'équipement, ni l'étal.
    /// </summary>
    public sealed class Etal
    {
        private readonly PlanDeRun _plan;
        private readonly Objet?[] _aVendre;
        private readonly Objet?[] _achetes;
        private readonly Objet?[] _laisses;
        private readonly int[] _prixPayes;

        /// <summary>Le butin dont viennent les objets de l'étal.</summary>
        public Butin Butin { get; }

        /// <summary>
        /// Dresse l'étal de <paramref name="objets"/>, au plus un par emplacement. Un objet d'un autre butin, ou
        /// deux objets du même emplacement, sont refusés ; un emplacement peut n'avoir rien à vendre.
        /// </summary>
        public Etal(PlanDeRun plan, Butin butin, IEnumerable<Objet> objets)
        {
            _plan = plan ?? throw new ArgumentNullException(nameof(plan));
            Butin = butin ?? throw new ArgumentNullException(nameof(butin));
            if (objets == null)
            {
                throw new ArgumentNullException(nameof(objets));
            }
            int emplacements = butin.Emplacements.Count;
            _aVendre = new Objet?[emplacements];
            _achetes = new Objet?[emplacements];
            _laisses = new Objet?[emplacements];
            _prixPayes = new int[emplacements];
            foreach (Objet objet in objets)
            {
                if (objet == null)
                {
                    throw new ArgumentNullException(nameof(objets), "l'étal ne vend pas d'objet nul");
                }
                if (!DuButin(objet))
                {
                    throw new ArgumentException($"l'objet {objet.Nom} ne vient pas du butin de cet étal", nameof(objets));
                }
                int indice = objet.IndiceDeLEmplacement;
                Objet? deja = _aVendre[indice];
                if (deja != null)
                {
                    throw new ArgumentException($"l'étal a deux objets pour l'emplacement « {objet.Emplacement} » : {deja.Nom} et {objet.Nom}", nameof(objets));
                }
                _aVendre[indice] = objet;
            }
        }

        /// <summary>
        /// Les objets que l'étal tient, dans l'ordre des emplacements : ceux à vendre et ceux qu'un achat a
        /// laissés, que le héros peut reprendre. Aucun ne se promet ailleurs dans la run.
        /// </summary>
        public IReadOnlyList<Objet> Reserves
        {
            get
            {
                var reserves = new List<Objet>();
                for (int i = 0; i < _aVendre.Length; i++)
                {
                    Objet? aVendre = _aVendre[i];
                    if (aVendre != null)
                    {
                        reserves.Add(aVendre);
                    }
                    Objet? laisse = _laisses[i];
                    if (laisse != null)
                    {
                        reserves.Add(laisse);
                    }
                }
                return reserves;
            }
        }

        /// <summary>L'objet à vendre à cet emplacement ; <c>null</c> sans objet proposé ou une fois acheté. Un emplacement inconnu est refusé.</summary>
        public Objet? AVendre(string emplacement) => _aVendre[IndiceConnu(emplacement)];

        /// <summary>Le prix de l'objet à vendre à cet emplacement, lu dans le plan selon sa rareté ; -1 sans objet à vendre. Un emplacement inconnu est refusé.</summary>
        public int Prix(string emplacement)
        {
            Objet? objet = _aVendre[IndiceConnu(emplacement)];
            return objet == null ? -1 : _plan.Prix(objet.Rarete);
        }

        /// <summary>L'objet que le héros a laissé à l'étal en achetant à cet emplacement ; <c>null</c> sans achat, ou s'il ne portait rien. Un emplacement inconnu est refusé.</summary>
        public Objet? Laisse(string emplacement) => _laisses[IndiceConnu(emplacement)];

        /// <summary>L'objet acheté à cet emplacement et pas repris ; <c>null</c> sans achat. Un emplacement inconnu est refusé.</summary>
        public Objet? Achat(string emplacement) => _achetes[IndiceConnu(emplacement)];

        /// <summary>Le prix payé pour l'achat de cet emplacement ; -1 sans achat. Un emplacement inconnu est refusé.</summary>
        public int PrixPaye(string emplacement)
        {
            int indice = IndiceConnu(emplacement);
            return _achetes[indice] == null ? -1 : _prixPayes[indice];
        }

        /// <summary>Vrai si un achat de cet emplacement peut être repris. Un emplacement inconnu est refusé.</summary>
        public bool Achete(string emplacement) => _achetes[IndiceConnu(emplacement)] != null;

        /// <summary>
        /// Achète l'objet de cet emplacement : la bourse paie son prix, l'objet s'équipe et l'ancien devient
        /// l'objet laissé à l'étal (rien si l'emplacement était vide). Rend faux et ne change rien sans objet à
        /// vendre ou sans assez de cuivre. Un emplacement inconnu, un équipement nul ou d'un autre butin sont
        /// refusés.
        /// </summary>
        public bool Acheter(string emplacement, Bourse bourse, Equipement equipement)
        {
            int indice = IndiceConnu(emplacement);
            VerifierLesMains(bourse, equipement);
            Objet? objet = _aVendre[indice];
            if (objet == null)
            {
                return false;
            }
            int prix = _plan.Prix(objet.Rarete);
            if (!bourse.Depenser(prix))
            {
                return false;
            }
            _laisses[indice] = equipement.Equiper(objet);
            _achetes[indice] = objet;
            _prixPayes[indice] = prix;
            _aVendre[indice] = null;
            return true;
        }

        /// <summary>
        /// Reprend l'achat de cet emplacement : l'ancien est rééquipé (ou l'emplacement vidé s'il n'y en avait
        /// pas), l'objet acheté redevient à vendre au même prix et la bourse reçoit le prix payé. Rend faux et
        /// ne change rien sans achat à reprendre. Un équipement qui ne porte plus l'objet acheté est une faute du
        /// code appelant.
        /// </summary>
        public bool Reprendre(string emplacement, Bourse bourse, Equipement equipement)
        {
            int indice = IndiceConnu(emplacement);
            VerifierLesMains(bourse, equipement);
            Objet? achete = _achetes[indice];
            if (achete == null)
            {
                return false;
            }
            if (!ReferenceEquals(equipement.Porte(emplacement), achete))
            {
                throw new InvalidOperationException($"l'équipement ne porte plus {achete.Nom} à l'emplacement « {emplacement} » : l'achat ne peut pas se reprendre");
            }
            // La bourse d'abord : si le total déborde, rien d'autre n'a changé.
            bourse.Ajouter(_prixPayes[indice]);
            Objet? laisse = _laisses[indice];
            if (laisse != null)
            {
                equipement.Equiper(laisse);
            }
            else
            {
                equipement.Retirer(emplacement);
            }
            _aVendre[indice] = achete;
            _achetes[indice] = null;
            _laisses[indice] = null;
            _prixPayes[indice] = 0;
            return true;
        }

        private void VerifierLesMains(Bourse bourse, Equipement equipement)
        {
            if (bourse == null)
            {
                throw new ArgumentNullException(nameof(bourse));
            }
            if (equipement == null)
            {
                throw new ArgumentNullException(nameof(equipement));
            }
            if (!ReferenceEquals(equipement.Butin, Butin))
            {
                throw new ArgumentException("l'équipement ne vient pas du butin de cet étal", nameof(equipement));
            }
        }

        private int IndiceConnu(string emplacement)
        {
            int indice = Butin.IndiceDeLEmplacement(emplacement);
            if (indice < 0)
            {
                throw new ArgumentException($"l'emplacement « {emplacement} » est inconnu : le butin nomme {string.Join(", ", Butin.Emplacements)}", nameof(emplacement));
            }
            return indice;
        }

        // Une recherche par identité : deux butins lus du même fichier ont des objets distincts.
        private bool DuButin(Objet objet)
        {
            foreach (Objet present in Butin.Objets)
            {
                if (ReferenceEquals(present, objet))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
