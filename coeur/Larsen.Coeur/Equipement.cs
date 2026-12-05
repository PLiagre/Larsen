using System;
using System.Collections.Generic;

namespace Larsen.Coeur
{
    /// <summary>
    /// Ce que le héros porte : un objet au plus par emplacement du butin. Équiper un objet remplace celui de son
    /// emplacement et rend l'ancien. L'équipement fixe le plafond des couches du morceau et la valeur de chaque
    /// effet, chacun borné : aucun bonus n'est sans plafond, et aucun n'est négatif.
    /// </summary>
    public sealed class Equipement
    {
        private readonly Objet?[] _portes;

        public Butin Butin { get; }

        public Equipement(Butin butin)
        {
            Butin = butin ?? throw new ArgumentNullException(nameof(butin));
            _portes = new Objet?[butin.Emplacements.Count];
        }

        /// <summary>Les objets portés, dans l'ordre des emplacements.</summary>
        public IReadOnlyList<Objet> Portes
        {
            get
            {
                var portes = new List<Objet>();
                foreach (Objet? objet in _portes)
                {
                    if (objet != null)
                    {
                        portes.Add(objet);
                    }
                }
                return portes;
            }
        }

        /// <summary>
        /// Porte <paramref name="objet"/> à son emplacement et rend celui qui s'y trouvait, <c>null</c> s'il était
        /// vide. Un objet qui ne vient pas de ce butin est refusé.
        /// </summary>
        public Objet? Equiper(Objet objet)
        {
            if (objet == null)
            {
                throw new ArgumentNullException(nameof(objet));
            }
            if (!Contient(Butin.Objets, objet))
            {
                throw new ArgumentException($"l'objet {objet.Nom} ne vient pas du butin de cet équipement", nameof(objet));
            }
            Objet? ancien = _portes[objet.IndiceDeLEmplacement];
            _portes[objet.IndiceDeLEmplacement] = objet;
            return ancien;
        }

        /// <summary>Vide l'emplacement <paramref name="emplacement"/> et rend ce qu'il portait, <c>null</c> s'il était vide. Un emplacement inconnu est refusé.</summary>
        public Objet? Retirer(string emplacement)
        {
            int indice = IndiceConnu(emplacement);
            Objet? ancien = _portes[indice];
            _portes[indice] = null;
            return ancien;
        }

        /// <summary>L'objet porté à l'emplacement <paramref name="emplacement"/> ; <c>null</c> s'il est vide. Un emplacement inconnu est refusé.</summary>
        public Objet? Porte(string emplacement) => _portes[IndiceConnu(emplacement)];

        private int IndiceConnu(string emplacement)
        {
            int indice = Butin.IndiceDeLEmplacement(emplacement);
            if (indice < 0)
            {
                throw new ArgumentException($"l'emplacement « {emplacement} » est inconnu : le butin nomme {string.Join(", ", Butin.Emplacements)}", nameof(emplacement));
            }
            return indice;
        }

        /// <summary>Le genre d'arme de l'objet porté qui en nomme un ; <c>null</c> si aucun objet porté n'en nomme.</summary>
        public GenreDArme? Genre
        {
            get
            {
                // Le butin ne laisse qu'un emplacement porter des genres : un objet porté au plus en nomme un.
                foreach (Objet? objet in _portes)
                {
                    if (objet?.Genre != null)
                    {
                        return objet.Genre;
                    }
                }
                return null;
            }
        }

        /// <summary>Vrai si <paramref name="objet"/> est porté.</summary>
        public bool Contient(Objet objet) => objet != null && Contient(_portes, objet);

        /// <summary>
        /// Les couches disponibles : <see cref="Butin.CouchesSansObjet"/> plus les couches des objets portés, borné
        /// au nombre de couches du morceau, <paramref name="couchesDuMorceau"/>.
        /// </summary>
        public int PlafondDesCouches(int couchesDuMorceau)
        {
            if (couchesDuMorceau < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(couchesDuMorceau), couchesDuMorceau, "le morceau a au moins une couche");
            }
            long somme = Butin.CouchesSansObjet;
            foreach (Objet? objet in _portes)
            {
                if (objet != null)
                {
                    somme += objet.Couches;
                }
            }
            return (int)Math.Min(couchesDuMorceau, somme);
        }

        /// <summary>La somme de l'effet <paramref name="effet"/> sur les objets portés, bornée par son plafond ; 0 sans objet qui le porte.</summary>
        public double Effet(TypeDEffet effet)
        {
            double somme = 0;
            foreach (Objet? objet in _portes)
            {
                if (objet != null && objet.Effet == effet)
                {
                    somme += objet.ValeurDEffet;
                }
            }
            return Math.Min(Butin.Plafond(effet), somme);
        }

        // Une recherche par identité : deux butins lus du même fichier ont des objets distincts.
        private static bool Contient(IEnumerable<Objet?> objets, Objet objet)
        {
            foreach (Objet? present in objets)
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
