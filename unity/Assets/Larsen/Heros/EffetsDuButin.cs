using Larsen.Coeur;

namespace Larsen
{
    // Ce que l'équipement ajoute aux gestes du héros : des points au coup de l'attaque, des mètres à la distance du dash, des
    // crans en moins sur la charge qu'il faut à l'ultime. Chaque valeur est la somme que le cœur calcule sur les objets
    // portés (`Equipement.Effet`), donc déjà bornée par son plafond du fichier d'objets, et jamais négative : aucun malus.
    // Sans équipement, ou sans butin lu, rien ne s'ajoute (`Aucun`) : le héros joue avec ses seuls réglages.
    public readonly struct EffetsDuButin
    {
        public static readonly EffetsDuButin Aucun = default;

        // Les points ajoutés aux dégâts du coup de l'attaque, avant le bonus du temps.
        public readonly float degats;
        // Les mètres ajoutés à la distance du dash, parcourue dans la même durée.
        public readonly float dash;
        // Les crans retirés à la charge qu'il faut à l'ultime.
        public readonly int crans;

        public EffetsDuButin(float degats, float dash, int crans)
        {
            this.degats = degats;
            this.dash = dash;
            this.crans = crans;
        }

        // Les effets que porte `equipement` ; `Aucun` s'il est nul.
        public static EffetsDuButin De(Equipement equipement)
        {
            if (equipement == null) return Aucun;
            return new EffetsDuButin(
                (float)equipement.Effet(TypeDEffet.Degats),
                (float)equipement.Effet(TypeDEffet.Dash),
                (int)equipement.Effet(TypeDEffet.Ultime));
        }

        // Les effets de ce que porte le héros en scène ; `Aucun` sans équipement ou sans butin lu.
        public static EffetsDuButin De(EquipementDuHeros equipement) => equipement != null ? De(equipement.Equipement) : Aucun;
    }
}
