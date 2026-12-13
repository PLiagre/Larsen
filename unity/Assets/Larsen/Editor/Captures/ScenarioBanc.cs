using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Le banc de réglage ouvert sur le combat de la première salle (groupe « banc » : `-larsenScenario banc`), deux photos dans
    // l'ordre de leur nom ; ce que l'une pose reste pour la suivante. Le banc est celui de la scène, ouvert par son geste
    // (`Basculer`) : sa toile est posée par-dessus l'écran, la capture la confie à la caméra le temps de la photo.
    //   - « a-ouvert » : le cadre de la dernière photo de la première salle (« c-a-plusieurs » du groupe « premiere-salle »),
    //     rejoué tel quel, avec la caméra de jeu depuis le cercle : quatre pillards sont à leur place autour du héros, deux
    //     annoncent leur coup, leur zone du danger au sol. Le banc est ouvert au bord droit, sous le bandeau : son titre et
    //     ses rangées ont leur texte. Chaque pillard et le centre de chaque zone du danger tombent dans la photo, hors du
    //     rectangle du banc : le combat se lit à côté du panneau.
    //   - « b-ligne-changee » : le même cadre. La ligne « dash, durée » est choisie, puis raccourcie d'un cran : le chiffre de
    //     la donnée a baissé d'un pas, et la rangée de la ligne dit « livré → mien » dans la couleur du chiffre changé.
    // Le temps du jeu est arrêté et l'horloge audio figée par la mise en place de la première salle : rien ne bouge entre les
    // deux photos. Le chiffre changé est rendu à sa donnée par le banc quand le jeu s'arrête ; aucun asset n'est enregistré.
    static class ScenarioBanc
    {
        const int IMAGES_DE_POSE = 10;
        // La ligne que la photo change : son champ dans les réglages du héros.
        const string CHAMP_CHANGE = "dureeDuDash";
        // Un cran vers le bas : le chiffre se raccourcit d'un pas.
        const int CRAN_VERS_LE_BAS = -1;
        // L'écart toléré entre le chiffre lu et le chiffre voulu : la moitié d'un millième, bien sous le plus petit pas du banc.
        const float TOLERANCE_DU_CHIFFRE = 0.0005f;
        // Un repère au bord n'est pas montré ici : seule compte la place du point, sans taille ni marge de repère.
        const float SANS_REPERE = 0f;

        // Ce que le banc ouvert montre : le combat de la première salle tel que sa dernière photo le pose, puis le banc.
        [ScenarioDeCapture("banc", "a-ouvert")]
        static IEnumerator Ouvert(Camera camera)
        {
            // Les trois scénarios de la première salle se jouent à la suite, chacun repartant de ce que le précédent a posé : la
            // capture ne suit pas un scénario rendu par un autre, on le fait avancer ici image par image.
            foreach (Func<Camera, IEnumerator> etape in new Func<Camera, IEnumerator>[]
                { ScenarioPremiereSalle.Marques, ScenarioPremiereSalle.MiSortie, ScenarioPremiereSalle.APlusieurs })
            {
                var pas = etape(camera);
                while (pas.MoveNext()) yield return pas.Current;
            }

            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var banc = Retrouver<BancDeReglage>();
            Exiger(banc.Allume, "le banc de la scène est éteint : sa touche ne ferait rien");
            Exiger(banc.heros == controle, "le banc ne règle pas le héros de la scène");
            Exiger(!banc.Ouvert, "le banc est déjà ouvert avant son geste");
            banc.Basculer();
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            Exiger(banc.Ouvert, "le banc ne s'ouvre pas à son geste");
            Exiger(banc.Toile != null && banc.Toile.gameObject.activeInHierarchy, "la toile du banc n'est pas allumée");
            Exiger(banc.Chiffres != null && banc.Chiffres.Nombre > 0, "le banc n'a aucune ligne");
            Exiger(banc.Titre != null && !string.IsNullOrEmpty(banc.Titre.text), "le titre du banc est vide");
            Exiger(banc.Rangees.Any(r => !string.IsNullOrEmpty(r.text)), "aucune rangée du banc n'a de texte");

            // Le combat se lit à côté du panneau : chaque pillard et le centre de chaque zone du danger sont dans la photo, hors
            // du rectangle du banc.
            var pillards = salle.Ennemis.ToList();
            Exiger(pillards.Count > 0, "aucun pillard dans la salle");
            var annoncent = pillards.Where(e => e.Zone != null && e.Zone.Visible).ToList();
            var pillard = salle.catalogue.Trouver(pillards[0].reglages.type);
            Exiger(annoncent.Count == pillard.annoncesEnsemble,
                annoncent.Count + " zone(s) du danger se voient au lieu de " + pillard.annoncesEnsemble + " : la photo ne montre pas le danger");
            Exiger(annoncent.Count < pillards.Count, "tous les pillards annoncent leur coup : aucun ne tourne autour du héros");
            var sousLeBanc = new List<Rect> { BancDeReglage.Rectangle(banc.reglages, controle.reglages, Capture.LARGEUR, Capture.HAUTEUR) };
            for (int i = 0; i < pillards.Count; i++)
                ExigerHorsDuBanc(camera, pillards[i].transform.position, sousLeBanc, "le pillard " + i);
            for (int i = 0; i < annoncent.Count; i++)
                ExigerHorsDuBanc(camera, annoncent[i].Zone.transform.position, sousLeBanc, "le centre de la zone du danger " + i);
        }

        // Ce que le banc montre d'un chiffre changé : la ligne « dash, durée » choisie et raccourcie d'un cran.
        [ScenarioDeCapture("banc", "b-ligne-changee")]
        static IEnumerator LigneChangee(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var banc = Retrouver<BancDeReglage>();
            Exiger(banc.Ouvert && banc.Chiffres != null, "le banc n'est pas resté ouvert");
            var chiffres = banc.Chiffres;
            int indice = -1;
            for (int i = 0; i < chiffres.Nombre; i++)
                if (chiffres.Ligne(i).champ == CHAMP_CHANGE) indice = i;
            Exiger(indice >= 0, "le banc n'a pas de ligne « " + CHAMP_CHANGE + " »");
            var ligne = chiffres.Ligne(indice);
            Exiger(ligne.asset == controle.reglages, "la ligne « " + CHAMP_CHANGE + " » ne règle pas les réglages du héros de la scène");

            // La ligne se choisit par la croix, puis se raccourcit d'un cran : le chiffre est lu dans la donnée même.
            float avant = controle.reglages.dureeDuDash;
            Exiger(!chiffres.Change(indice), "le chiffre « " + CHAMP_CHANGE + " » a déjà changé avant la photo : " + Texte(avant));
            Exiger(avant - ligne.pas >= ligne.minimum, "le chiffre « " + CHAMP_CHANGE + " » (" + Texte(avant) + ") ne peut pas baisser d'un pas de " + Texte(ligne.pas));
            banc.Choisir(indice - banc.Choisie);
            Exiger(banc.Choisie == indice, "le banc n'a pas choisi la ligne " + (indice + 1) + " : il est à la ligne " + (banc.Choisie + 1));
            banc.Changer(CRAN_VERS_LE_BAS);
            banc.Actualiser();
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            float apres = controle.reglages.dureeDuDash;
            Exiger(Mathf.Abs(apres - (avant - ligne.pas)) <= TOLERANCE_DU_CHIFFRE,
                "le chiffre « " + CHAMP_CHANGE + " » vaut " + Texte(apres) + " au lieu de " + Texte(avant - ligne.pas) + " : il n'a pas baissé d'un pas");
            Exiger(apres < avant, "le chiffre « " + CHAMP_CHANGE + " » n'a pas baissé : " + Texte(avant) + " puis " + Texte(apres));
            Exiger(chiffres.Change(indice), "le banc ne tient pas la ligne « " + CHAMP_CHANGE + " » pour changée");
            Exiger(banc.Titre.text == string.Format(BancDeReglage.TITRE, indice + 1, chiffres.Nombre),
                "le titre du banc ne dit pas la ligne choisie : « " + banc.Titre.text + " »");

            // La rangée dit « nom : livré → mien », la virgule pour décimale, dans la couleur du chiffre changé.
            string dit = ligne.nom + " : " + Lisible(chiffres.Livre(indice)) + " → " + Lisible(apres);
            var rangee = banc.Rangees.FirstOrDefault(r => r.text.Contains(dit));
            Exiger(rangee != null, "aucune rangée du banc ne dit « " + dit + " » : " + string.Join(" | ", banc.Rangees.Select(r => r.text)));
            var changee = banc.reglages.couleurDuChiffreChange;
            Exiger(banc.reglages.couleurDuTexte != changee && banc.reglages.couleurDeLaLigneChoisie != changee,
                "la couleur du chiffre changé est celle du texte : la photo ne la distinguerait pas");
            Exiger(rangee.color == changee, "la rangée de la ligne changée n'a pas la couleur du chiffre changé : " + rangee.color);
        }

        // Le point `point` du monde se voit dans la photo, hors du rectangle du banc.
        static void ExigerHorsDuBanc(Camera camera, Vector3 point, List<Rect> banc, string nom)
        {
            var place = ReperesAuBord.Placer(camera, Capture.LARGEUR, Capture.HAUTEUR, point, SANS_REPERE, SANS_REPERE, banc);
            Exiger(place.Visible, nom + " est hors de la photo ou sous le banc : le panneau occupe de x " + Texte(banc[0].xMin) + " à " + Texte(banc[0].xMax)
                + " et de y " + Texte(banc[0].yMin) + " à " + Texte(banc[0].yMax) + " (pixels depuis le coin bas gauche)");
        }

        // Un chiffre du banc comme la rangée le dit : la virgule pour décimale.
        static string Lisible(float valeur) => ChiffresDuBanc.Ecrire(valeur).Replace('.', ',');

        static string Texte(float valeur) => valeur.ToString("0.###", CultureInfo.InvariantCulture);

        static void Exiger(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
