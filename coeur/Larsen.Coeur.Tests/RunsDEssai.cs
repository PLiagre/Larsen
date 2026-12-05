using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Ce que les preuves du répertoire et de l'objet gardé partagent : les fichiers d'essai, une run jouée par le
    /// joueur simulé en gardant la run en main (pour lire son état suivant), et la copie d'un récit dont un test
    /// change un champ pour le fausser.
    /// </summary>
    internal static class RunsDEssai
    {
        internal static string CheminDesObjets => Path.Combine(DossierDuCoeur.Racine(), "objets", "essai.txt");

        internal static string CheminDeLaRun => Path.Combine(DossierDuCoeur.Racine(), "runs", "essai.txt");

        internal static PlanDeRun Plan() => PlanDeRun.LireFichier(CheminDeLaRun);

        internal static Butin Butin() => Larsen.Coeur.Butin.LireFichier(CheminDesObjets);

        // Le texte d'un fichier d'essai sans ses lignes qui s'ouvrent par `cle`.
        internal static string TexteSans(string chemin, string cle) =>
            string.Join("\n", File.ReadAllLines(chemin).Where(l => !Regex.IsMatch(l, @"^\s*" + cle + @"(\s|#|$)")));

        // Le texte d'un fichier d'objets sans aucun genre : chaque ligne `genre` devient une ligne vide, pour garder les
        // numéros de ligne, et le couple « genre <nom> » est retiré des lignes d'objet, avant leur commentaire.
        internal static string TexteSansGenre(string chemin) =>
            string.Join("\n", File.ReadAllLines(chemin).Select(ligne =>
            {
                if (Regex.IsMatch(ligne, @"^\s*genre(\s|#|$)"))
                {
                    return "";
                }
                int diese = ligne.IndexOf('#');
                string code = diese < 0 ? ligne : ligne.Substring(0, diese);
                string commentaire = diese < 0 ? "" : ligne.Substring(diese);
                return Regex.Replace(code, @"\s+genre\s+\S+", "") + commentaire;
            }));

        /// <summary>Joue jusqu'à sa fin, avec le joueur simulé de graine complémentaire, la run d'un joueur dans cet état.</summary>
        internal static Run Jouer(PlanDeRun plan, Butin butin, ulong graine, EtatDuJoueur etat)
        {
            var run = new Run(plan, butin, graine, etat);
            new JoueurDeRun(~graine).Jouer(run);
            return run;
        }

        internal static Objet Trouve(Butin butin, string nom) => butin.Trouver(nom) ?? throw new NUnit.Framework.AssertionException($"le butin n'a pas l'objet {nom}");

        /// <summary>
        /// Le récit <paramref name="r"/>, un ou plusieurs de ses champs changés. Le lieu et le boss se recopient ; <paramref name="lieu"/>
        /// et <paramref name="boss"/> les changent, et <paramref name="sansLieu"/> retire le lieu.
        /// </summary>
        internal static RecitDeRun Copie(RecitDeRun r, IEnumerable<SalleJouee>? salles = null, IEnumerable<HalteJouee>? haltes = null,
            IReadOnlyList<Objet>? repertoire = null, IReadOnlyList<Objet>? gardesAuDepart = null, IReadOnlyList<Objet>? rencontres = null,
            IReadOnlyList<Objet>? porteALaFin = null, IReadOnlyList<Objet>? gardes = null, int? victoiresAuDepart = null, IReadOnlyList<string>? contraintes = null,
            IReadOnlyList<int>? poids = null, string? lieu = null, bool sansLieu = false, string? boss = null) =>
            new RecitDeRun(r.Graine, (salles ?? r.Salles).ToArray(), (haltes ?? r.Haltes).ToArray(), r.Fin, r.SerieDeLaMort, r.SalleDeLaMort, r.BourseFinale,
                r.EquipementFinal, boss ?? r.Boss, repertoire ?? r.Repertoire, gardesAuDepart ?? r.GardesAuDepart, rencontres ?? r.Rencontres, porteALaFin ?? r.PorteALaFin,
                gardes ?? r.Gardes, victoiresAuDepart ?? r.VictoiresAuDepart, contraintes ?? r.Contraintes, poids ?? r.Poids, sansLieu ? null : lieu ?? r.Lieu);

        /// <summary>La salle <paramref name="s"/>, sous un autre nom.</summary>
        internal static SalleJouee Renommee(SalleJouee s, string nom) =>
            new SalleJouee(s.Serie, s.Rang, nom, s.Promesse, s.EquipementAvant, s.Donne, s.Equipe, s.CuivreGagne, s.BourseApres, s.Portes, s.PorteChoisie);

        internal static string CheminDeLaRunALieux => Path.Combine(DossierDuCoeur.Racine(), "runs", "essai-lieux.txt");

        internal static PlanDeRun PlanALieux() => PlanDeRun.LireFichier(CheminDeLaRunALieux);

        /// <summary>La salle <paramref name="s"/>, ce qu'elle donne ou ses portes changés.</summary>
        internal static SalleJouee CopieDeLaSalle(SalleJouee s, Objet? donne = null, IReadOnlyList<PorteDeRun>? portes = null) =>
            new SalleJouee(s.Serie, s.Rang, s.Nom, s.Promesse, s.EquipementAvant, donne ?? s.Donne, s.Equipe, s.CuivreGagne, s.BourseApres, portes ?? s.Portes, s.PorteChoisie);
    }
}
