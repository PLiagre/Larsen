using System;
using Larsen.Coeur;

namespace Larsen
{
    // Un coup de l'attaque, tel que le héros le frappe : son genre, ses trois durées, sa portée, son demi-angle, ses dégâts,
    // s'il enchaîne, son avancée, sa ligne d'impact, son rang dans la suite, s'il est le coup de dash, ses éclats, sa
    // traînée de lame, le style du chiffre de ses dégâts et le sifflement de sa lame.
    //   - Sans arme, ou avec une arme qui ne nomme aucun genre, c'est un coup de la suite des réglages du héros
    //     (`ReglagesDuHeros.suiteDeLAttaque`), ou leur coup de dash (`coupDeDash`) : chacun enchaîne, et son avancée est
    //     ramenée sous l'avancée maximale.
    //   - Avec un genre, ce sont les sept données que le fichier d'objets déclare pour lui, lues en décimal exact par le
    //     cœur et rendues en secondes, mètres, degrés et points : un seul coup, sans avancée, qui rend la ligne d'impact et
    //     le style de chiffre du premier coup de la suite.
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
        // Les mètres que le héros avance pendant l'élan, déjà sous l'avancée maximale ; 0 pour un genre.
        public readonly float avancee;
        // La ligne d'impact du coup qui touche, avec sa force.
        public readonly ImpactDUnCoup impact;
        // Le rang du coup dans la suite, de 0 au dernier ; 0 pour un genre et pour le coup de dash.
        public readonly int rang;
        // Vrai pour le coup de dash.
        public readonly bool duDash;
        // Les éclats qui partent de chaque cible touchée ; ceux du premier coup de la suite pour un genre.
        public readonly int eclatsParCible;
        // La traînée de lame : l'angle (degrés depuis la droite du héros) et le rayon (mètres) de sa pointe au début et à la
        // fin de la fenêtre du coup ; ceux du premier coup de la suite pour un genre.
        public readonly float angleDeDepartDeLaLame;
        public readonly float angleDArriveeDeLaLame;
        public readonly float rayonDeDepartDeLaLame;
        public readonly float rayonDArriveeDeLaLame;
        // Le chiffre de ses dégâts : son échelle, en part de la taille d'un chiffre, et s'il prend l'or ; ceux du premier coup
        // de la suite pour un genre.
        public readonly float echelleDuChiffre;
        public readonly bool chiffreDore;
        // Le sifflement de sa lame, qui part à l'image où le coup part ; celui du premier coup de la suite pour un genre.
        public readonly LigneDeSon sifflement;

        AttaqueDuHeros(GenreDArme genre, float elan, float coup, float recuperation, float portee, float demiAngle, float degats, bool enchaine,
            float avancee, ImpactDUnCoup impact, int rang, bool duDash, CoupDeLaSuite lame)
        {
            eclatsParCible = lame.eclatsParCible;
            angleDeDepartDeLaLame = lame.angleDeDepartDeLaLame;
            angleDArriveeDeLaLame = lame.angleDArriveeDeLaLame;
            rayonDeDepartDeLaLame = lame.rayonDeDepartDeLaLame;
            rayonDArriveeDeLaLame = lame.rayonDArriveeDeLaLame;
            echelleDuChiffre = lame.echelleDuChiffre;
            chiffreDore = lame.chiffreDore;
            sifflement = lame.sifflement;
            this.genre = genre;
            this.elan = elan;
            this.coup = coup;
            this.recuperation = recuperation;
            this.portee = portee;
            this.demiAngle = demiAngle;
            this.degats = degats;
            this.enchaine = enchaine;
            this.avancee = avancee;
            this.impact = impact;
            this.rang = rang;
            this.duDash = duDash;
        }

        // Le coup entier : l'élan, le coup et la récupération.
        public float Duree => elan + coup + recuperation;

        // Le coup `c` des réglages `r`, de rang `rang`.
        static AttaqueDuHeros DuCoup(ReglagesDuHeros r, CoupDeLaSuite c, int rang, bool duDash) =>
            new AttaqueDuHeros(null, c.elan, c.coup, c.recuperation, c.portee, c.demiAngle, c.degats, true, r.AvanceeBornee(c.avancee), c.impact, rang, duDash, c);

        // Le nombre de coups de la suite des réglages `r` ; 0 si elle n'est pas déclarée.
        public static int CoupsDeLaSuite(ReglagesDuHeros r) => r.suiteDeLAttaque != null ? r.suiteDeLAttaque.Length : 0;

        // Le coup de rang `rang` de la suite des réglages `r`. Une suite vide, ou un rang hors de la suite, est une faute.
        public static AttaqueDuHeros DeLaSuite(ReglagesDuHeros r, int rang)
        {
            if (rang < 0 || rang >= CoupsDeLaSuite(r))
                throw new InvalidOperationException("la suite de l'attaque n'a pas de coup de rang " + rang + " : elle en a " + CoupsDeLaSuite(r));
            return DuCoup(r, r.suiteDeLAttaque[rang], rang, false);
        }

        // Le coup de dash des réglages `r`.
        public static AttaqueDuHeros DuDash(ReglagesDuHeros r) => DuCoup(r, r.coupDeDash, 0, true);

        // L'attaque du genre `genre` : un seul coup, sans avancée, avec la ligne d'impact, les éclats et la traînée de lame du
        // premier coup de la suite des réglages `r`, ses nombres décimaux rendus en flottants.
        static AttaqueDuHeros Du(ReglagesDuHeros r, GenreDArme genre)
        {
            var premier = DeLaSuite(r, 0);
            return new AttaqueDuHeros(genre, (float)genre.Elan, (float)genre.Coup, (float)genre.Recuperation, (float)genre.Portee, (float)genre.DemiAngle, (float)genre.Degats, genre.Enchaine,
                0, premier.impact, 0, false, r.suiteDeLAttaque[0]);
        }

        // La première attaque d'une pression fraîche : celle du genre `genre` s'il y en a un, le premier coup de la suite
        // des réglages `r` sinon.
        public static AttaqueDuHeros De(ReglagesDuHeros r, GenreDArme genre) => genre != null ? Du(r, genre) : DeLaSuite(r, 0);
    }
}
