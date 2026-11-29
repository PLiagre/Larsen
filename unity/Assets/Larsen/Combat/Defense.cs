namespace Larsen
{
    // Ce qu'un coup ennemi fait au héros.
    public enum IssueDuCoup
    {
        // La parade sur le temps de la frappe le renvoie à l'ennemi.
        Renvoye,
        // Le dash sur le temps de la frappe le traverse.
        Traverse,
        // La parade en cours, hors du temps, le bloque.
        Bloque,
        // Le corps du héros est hors de la zone.
        Evite,
        // Le héros est touché.
        Touche,
    }

    // L'issue d'un coup ennemi qui frappe sur le temps `tempsDeLaFrappe`, lue à l'instant où il se résout. Dans cet
    // ordre : une parade pressée sur ce temps le renvoie ; un dash pressé sur ce temps le traverse ; la parade en cours
    // le bloque ; un corps hors de la zone l'évite ; sinon le héros est touché. Les temps de la parade et du dash sont
    // ceux de leur dernière pression jugée sur le temps, -1 sinon : un geste hors du temps garde son effet entier (la
    // parade bloque, le dash emporte le corps), il ne gagne simplement ni le renvoi ni la traversée. La règle est la même
    // pour chaque type d'ennemi : aucun coup ne retire son effet à un geste hors du temps.
    public static class Defense
    {
        public static IssueDuCoup Juger(long tempsDeLaFrappe, long tempsDeLaParade, long tempsDuDash, bool bloque, bool dansLaZone)
        {
            if (tempsDeLaFrappe >= 0 && tempsDeLaParade == tempsDeLaFrappe) return IssueDuCoup.Renvoye;
            if (tempsDeLaFrappe >= 0 && tempsDuDash == tempsDeLaFrappe) return IssueDuCoup.Traverse;
            if (bloque) return IssueDuCoup.Bloque;
            if (!dansLaZone) return IssueDuCoup.Evite;
            return IssueDuCoup.Touche;
        }
    }
}
