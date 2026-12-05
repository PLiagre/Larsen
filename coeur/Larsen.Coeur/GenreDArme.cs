namespace Larsen.Coeur
{
    /// <summary>
    /// Un genre d'arme : les sept données de l'attaque d'une arme qui le nomme. L'élan, le coup et la récupération
    /// sont des secondes de jeu ; la portée des mètres ; le demi-angle des degrés, de 0 exclu à 180 ; les dégâts
    /// des points par coup. Un genre qui enchaîne laisse une attaque couper sa récupération ; sinon elle attend sa
    /// fin. Les nombres restent décimaux, tels que le fichier les écrit : une durée pile sur une borne de rythme
    /// y reste.
    /// </summary>
    public sealed class GenreDArme
    {
        public string Nom { get; }

        /// <summary>L'élan, en secondes de jeu, positif.</summary>
        public decimal Elan { get; }

        /// <summary>Le coup, en secondes de jeu, positif.</summary>
        public decimal Coup { get; }

        /// <summary>La récupération, en secondes de jeu, positive.</summary>
        public decimal Recuperation { get; }

        /// <summary>La portée, en mètres, positive.</summary>
        public decimal Portee { get; }

        /// <summary>Le demi-angle du coup, en degrés, de 0 exclu à 180 compris.</summary>
        public decimal DemiAngle { get; }

        /// <summary>Les dégâts d'un coup, en points, positifs.</summary>
        public decimal Degats { get; }

        /// <summary>Vrai si une attaque coupe la récupération de la précédente ; faux si elle attend sa fin.</summary>
        public bool Enchaine { get; }

        /// <summary>La ligne du texte qui le déclare, comptée à partir de 1.</summary>
        public int Ligne { get; }

        /// <summary>Le coup entier : l'élan, le coup et la récupération.</summary>
        public decimal Duree => Elan + Coup + Recuperation;

        internal GenreDArme(string nom, decimal elan, decimal coup, decimal recuperation, decimal portee, decimal demiAngle, decimal degats, bool enchaine, int ligne)
        {
            Nom = nom;
            Elan = elan;
            Coup = coup;
            Recuperation = recuperation;
            Portee = portee;
            DemiAngle = demiAngle;
            Degats = degats;
            Enchaine = enchaine;
            Ligne = ligne;
        }

        public override string ToString() => Nom;
    }
}
