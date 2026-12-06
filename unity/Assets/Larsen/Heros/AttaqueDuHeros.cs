using Larsen.Coeur;

namespace Larsen
{
    // L'attaque d'une arme, telle que le héros la frappe : son genre, ses trois durées, sa portée, son demi-angle, ses
    // dégâts et s'il enchaîne. Sans arme, ou avec une arme qui ne nomme aucun genre, c'est l'attaque des réglages du héros
    // (`ReglagesDuHeros`), qui enchaîne : la taille, un coup par temps. Avec un genre, ce sont les sept données que le
    // fichier d'objets déclare pour lui, lues en décimal exact par le cœur et rendues en secondes, mètres, degrés et points.
    // Le temps n'y est pas : le jugement, son bonus et l'absence de malus restent ceux du « Jugement du temps ».
    public readonly struct AttaqueDuHeros
    {
        // Le genre d'arme porté ; nul sans arme, ou avec une arme sans genre.
        public readonly GenreDArme genre;
        // Les secondes de jeu de l'élan, du coup et de la récupération.
        public readonly float elan;
        public readonly float coup;
        public readonly float recuperation;
        // Les mètres jusqu'où le coup touche, devant le héros.
        public readonly float portee;
        // Les degrés de part et d'autre du regard du héros.
        public readonly float demiAngle;
        // Les points d'un coup, hors effet de l'équipement et hors bonus du temps.
        public readonly float degats;
        // Vrai si une attaque ou une spéciale coupe sa récupération, et si un mouvement l'abrège ; faux si le héros y reste
        // planté jusqu'à sa fin.
        public readonly bool enchaine;

        AttaqueDuHeros(GenreDArme genre, float elan, float coup, float recuperation, float portee, float demiAngle, float degats, bool enchaine)
        {
            this.genre = genre;
            this.elan = elan;
            this.coup = coup;
            this.recuperation = recuperation;
            this.portee = portee;
            this.demiAngle = demiAngle;
            this.degats = degats;
            this.enchaine = enchaine;
        }

        // Le coup entier : l'élan, le coup et la récupération.
        public float Duree => elan + coup + recuperation;

        // L'attaque des réglages du héros, sans genre : elle enchaîne.
        public static AttaqueDuHeros De(ReglagesDuHeros r) =>
            new AttaqueDuHeros(null, r.dureeDeLElan, r.dureeDuCoup, r.dureeDeLaRecuperation, r.porteeDuCoup, r.demiAngleDuCoup, r.degatsDuCoup, true);

        // L'attaque du genre `genre`, ses nombres décimaux rendus en flottants.
        public static AttaqueDuHeros De(GenreDArme genre) =>
            new AttaqueDuHeros(genre, (float)genre.Elan, (float)genre.Coup, (float)genre.Recuperation, (float)genre.Portee, (float)genre.DemiAngle, (float)genre.Degats, genre.Enchaine);

        // L'attaque du genre `genre` s'il y en a un, celle des réglages `r` sinon.
        public static AttaqueDuHeros De(ReglagesDuHeros r, GenreDArme genre) => genre != null ? De(genre) : De(r);
    }
}
