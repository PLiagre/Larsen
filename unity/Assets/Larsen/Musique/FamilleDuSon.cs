namespace Larsen
{
    // Les familles du mixage : chaque son du jeu appartient à l'une d'elles, et chacune a son niveau dans
    // `ReglagesDuMixage`.
    //   - la musique : les sources du morceau qui joue ;
    //   - les coups : les banques `impact`, `parade`, `dash`, `coup_recu`, `ultime`, `geste_juste`, et les notes d'annonce
    //     des ennemis et du boss ;
    //   - l'interface : le clic, les notes du butin, de la bourse, des pierres et de la borne.
    public enum FamilleDuSon
    {
        Musique,
        Coups,
        Interface,
    }
}
