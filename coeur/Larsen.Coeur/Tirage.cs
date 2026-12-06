using System;
using System.Collections.Generic;

namespace Larsen.Coeur
{
    /// <summary>
    /// Le tirage du butin, à graine donnée. Un tirage choisit une rareté selon les poids du tirage (ceux du fichier
    /// d'objets, ou ceux qu'une run tient de ses contraintes), puis
    /// un objet de cette rareté qui n'est pas porté, chacun aussi probable ; s'il n'en reste aucun, il prend la
    /// rareté d'en dessous. Le premier tirage d'une tentative est au moins rare : une rareté tirée plus basse
    /// monte à rare, et il ne descend pas sous rare. Quand aucun objet ne convient, il ne rend rien
    /// (<c>null</c>) : l'absence est déclarée, jamais remplacée par un autre objet. Le tirage d'un emplacement,
    /// celui d'une porte ou d'un étal, n'a pas ce repli : il tire selon les poids des seules raretés qui y ont encore
    /// un objet libre (<see cref="TirerDansLEmplacement"/>). Chaque tirage peut recevoir un répertoire : seuls ses
    /// objets comptent alors, comme si les autres n'existaient pas ; sans répertoire, tout le butin compte. Tout le hasard sort du
    /// <see cref="GenerateurAGraine"/> : même graine, même suite d'objets pour la même suite d'équipements.
    /// </summary>
    public sealed class Tirage
    {
        private readonly GenerateurAGraine _generateur;
        private readonly int[] _poids;
        private readonly long _sommeDesPoids;

        public Butin Butin { get; }

        /// <summary>Vrai tant que la tentative n'a pas fait son premier tirage, qui est au moins rare.</summary>
        public bool PremierTirage { get; private set; } = true;

        public Tirage(Butin butin, ulong graine) : this(butin, graine, true)
        {
        }

        /// <summary>
        /// Un tirage à graine donnée qui reprend une tentative déjà commencée : avec
        /// <paramref name="premierTirage"/> faux, son premier objet suit les poids bruts, sans plancher. Le jeu tire
        /// ainsi chaque objet sur une graine neuve sans redonner le plancher « au moins rare » à un tirage qui n'est
        /// pas le premier de la tentative.
        /// </summary>
        public Tirage(Butin butin, ulong graine, bool premierTirage) : this(butin, new GenerateurAGraine(graine), premierTirage)
        {
        }

        /// <summary>
        /// Un tirage qui puise dans <paramref name="generateur"/>, partagé avec le reste d'une run : tout le hasard
        /// de la run sort d'un seul générateur, dans l'ordre où elle le demande.
        /// </summary>
        internal Tirage(Butin butin, GenerateurAGraine generateur, bool premierTirage) : this(butin, generateur, premierTirage, PoidsDuFichier(butin))
        {
        }

        /// <summary>
        /// Un tirage à graine donnée qui tire les raretés selon <paramref name="poids"/>, rangés par <see cref="Rarete"/>,
        /// au lieu des poids du fichier d'objets : ce sont ceux d'une run qui a pris des contraintes. Avec les poids du
        /// fichier, il tire objet pour objet comme <see cref="Tirage(Butin, ulong, bool)"/>.
        /// </summary>
        public Tirage(Butin butin, ulong graine, bool premierTirage, IReadOnlyList<int> poids) : this(butin, new GenerateurAGraine(graine), premierTirage, poids)
        {
        }

        /// <summary>
        /// Un tirage qui puise dans <paramref name="generateur"/>, partagé avec le reste d'une run, et tire les raretés
        /// selon <paramref name="poids"/> : trois entiers positifs ou nuls, de somme non nulle.
        /// </summary>
        internal Tirage(Butin butin, GenerateurAGraine generateur, bool premierTirage, IReadOnlyList<int> poids)
        {
            Butin = butin ?? throw new ArgumentNullException(nameof(butin));
            PremierTirage = premierTirage;
            _generateur = generateur ?? throw new ArgumentNullException(nameof(generateur));
            if (poids == null)
            {
                throw new ArgumentNullException(nameof(poids));
            }
            if (poids.Count != (int)Rarete.Legendaire + 1)
            {
                throw new ArgumentException($"{poids.Count} poids donnés : un par rareté, trois", nameof(poids));
            }
            _poids = new int[poids.Count];
            for (int r = 0; r < _poids.Length; r++)
            {
                if (poids[r] < 0)
                {
                    throw new ArgumentException($"le poids {Butin.Nom((Rarete)r)} vaut {poids[r]} : il est positif ou nul", nameof(poids));
                }
                _poids[r] = poids[r];
                _sommeDesPoids += poids[r];
            }
            if (_sommeDesPoids == 0)
            {
                throw new ArgumentException("les poids sont tous nuls : aucun objet ne pourrait être tiré", nameof(poids));
            }
        }

        /// <summary>Le poids de la rareté à ce tirage, positif ou nul.</summary>
        public int Poids(Rarete rarete) => _poids[(int)rarete];

        private static int[] PoidsDuFichier(Butin butin)
        {
            if (butin == null)
            {
                throw new ArgumentNullException(nameof(butin));
            }
            return new[] { butin.Poids(Rarete.Commun), butin.Poids(Rarete.Rare), butin.Poids(Rarete.Legendaire) };
        }

        /// <summary>Une tentative commence : son premier tirage sera au moins rare.</summary>
        public void NouvelleTentative()
        {
            PremierTirage = true;
        }

        /// <summary>
        /// Tire un objet qui n'est pas dans <paramref name="equipement"/>, ou rend <c>null</c> si aucun objet libre
        /// n'a la rareté tirée ni une rareté d'en dessous permise. L'équipement porte des objets de ce butin. Avec
        /// <paramref name="repertoire"/>, seuls ses objets sont libres.
        /// </summary>
        public Objet? Tirer(Equipement equipement, IReadOnlyCollection<Objet>? repertoire = null)
        {
            if (equipement == null)
            {
                throw new ArgumentNullException(nameof(equipement));
            }
            if (!ReferenceEquals(equipement.Butin, Butin))
            {
                throw new ArgumentException("l'équipement porte les objets d'un autre butin", nameof(equipement));
            }
            Rarete plancher = PremierTirage ? Rarete.Rare : Rarete.Commun;
            PremierTirage = false;

            Rarete tiree = TirerUneRarete();
            if (tiree < plancher)
            {
                tiree = plancher;
            }
            var libres = new List<Objet>();
            for (int r = (int)tiree; r >= (int)plancher; r--)
            {
                foreach (Objet objet in Butin.Objets)
                {
                    if ((int)objet.Rarete == r && !equipement.Contient(objet) && DansLeRepertoire(repertoire, objet))
                    {
                        libres.Add(objet);
                    }
                }
                if (libres.Count > 0)
                {
                    return libres[(int)_generateur.Entier(libres.Count)];
                }
            }
            return null;
        }

        /// <summary>
        /// Tire un objet de l'emplacement <paramref name="emplacement"/> qui n'est ni dans
        /// <paramref name="equipement"/> ni dans <paramref name="reserves"/> (l'objet posé sur le seuil, ceux de
        /// l'étal). La rareté suit les poids des seules raretés qui ont encore un tel objet : une rareté épuisée
        /// laisse sa part aux autres selon leurs poids, sans repli vers celle d'en dessous, et une rareté de poids
        /// nul ne sort jamais. Sans plancher : ce tirage compte comme un tirage de la tentative, et le premier qui le
        /// suit n'est plus « au moins rare ». Rend <c>null</c> quand <see cref="PeutTirerDansLEmplacement"/> est
        /// faux : l'absence est déclarée, jamais remplacée par un autre objet. Avec <paramref name="repertoire"/>, seuls
        /// ses objets sont libres, et seules les raretés qui y ont un objet libre ont une part.
        /// </summary>
        public Objet? TirerDansLEmplacement(Equipement equipement, string emplacement, IReadOnlyCollection<Objet>? reserves = null,
            IReadOnlyCollection<Objet>? repertoire = null)
        {
            List<Objet>[] libres = LibresDeLEmplacement(equipement, emplacement, reserves, repertoire, out long somme);
            PremierTirage = false;
            if (somme == 0)
            {
                return null;
            }
            long tire = _generateur.Entier(somme);
            for (int r = 0; r < libres.Length; r++)
            {
                if (libres[r].Count == 0)
                {
                    continue;
                }
                tire -= _poids[r];
                if (tire < 0)
                {
                    return libres[r][(int)_generateur.Entier(libres[r].Count)];
                }
            }
            throw new InvalidOperationException("inatteignable : l'entier tiré tombe sous la somme des poids des raretés libres");
        }

        /// <summary>
        /// Vrai si <see cref="TirerDansLEmplacement"/> peut rendre un objet : l'emplacement a un objet ni porté ni
        /// réservé, d'une rareté de poids non nul, et dans <paramref name="repertoire"/> s'il est donné. Ne consomme pas
        /// le hasard.
        /// </summary>
        public bool PeutTirerDansLEmplacement(Equipement equipement, string emplacement, IReadOnlyCollection<Objet>? reserves = null,
            IReadOnlyCollection<Objet>? repertoire = null)
        {
            LibresDeLEmplacement(equipement, emplacement, reserves, repertoire, out long somme);
            return somme > 0;
        }

        // Les objets de l'emplacement ni portés ni réservés, et du répertoire s'il est donné, par rareté, et la somme des
        // poids des raretés qui en ont.
        private List<Objet>[] LibresDeLEmplacement(Equipement equipement, string emplacement, IReadOnlyCollection<Objet>? reserves,
            IReadOnlyCollection<Objet>? repertoire, out long somme)
        {
            if (equipement == null)
            {
                throw new ArgumentNullException(nameof(equipement));
            }
            if (!ReferenceEquals(equipement.Butin, Butin))
            {
                throw new ArgumentException("l'équipement porte les objets d'un autre butin", nameof(equipement));
            }
            if (Butin.IndiceDeLEmplacement(emplacement) < 0)
            {
                throw new ArgumentException($"l'emplacement « {emplacement} » est inconnu : le butin nomme {string.Join(", ", Butin.Emplacements)}", nameof(emplacement));
            }
            var libres = new List<Objet>[(int)Rarete.Legendaire + 1];
            for (int r = 0; r < libres.Length; r++)
            {
                libres[r] = new List<Objet>();
            }
            foreach (Objet objet in Butin.Objets)
            {
                if (objet.Emplacement == emplacement && !equipement.Contient(objet) && !Parmi(reserves, objet) && DansLeRepertoire(repertoire, objet))
                {
                    libres[(int)objet.Rarete].Add(objet);
                }
            }
            somme = 0;
            for (int r = 0; r < libres.Length; r++)
            {
                if (libres[r].Count > 0)
                {
                    somme += _poids[r];
                }
            }
            return libres;
        }

        // Une recherche par identité : deux butins lus du même fichier ont des objets distincts.
        private static bool Parmi(IReadOnlyCollection<Objet>? objets, Objet objet)
        {
            if (objets != null)
            {
                foreach (Objet present in objets)
                {
                    if (ReferenceEquals(present, objet))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        // Sans répertoire, tout objet du butin en est ; avec lui, seuls ses objets, cherchés par identité.
        private static bool DansLeRepertoire(IReadOnlyCollection<Objet>? repertoire, Objet objet) => repertoire == null || Parmi(repertoire, objet);

        // Une rareté selon les poids entiers du fichier : un entier sous leur somme, puis la rareté dont la tranche
        // le contient. Une rareté de poids nul n'a pas de tranche.
        private Rarete TirerUneRarete()
        {
            long tire = _generateur.Entier(_sommeDesPoids);
            for (int r = 0; r < (int)Rarete.Legendaire; r++)
            {
                tire -= _poids[r];
                if (tire < 0)
                {
                    return (Rarete)r;
                }
            }
            return Rarete.Legendaire;
        }
    }
}
