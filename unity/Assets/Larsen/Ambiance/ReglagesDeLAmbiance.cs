using System;
using System.Collections.Generic;
using UnityEngine;

namespace Larsen
{
    // L'ambiance d'un lieu en scène : la lumière principale, l'éclairage ambiant et la lueur de la matière du décor au
    // repos. Une couleur d'alpha 0 (la valeur par défaut) veut dire « non réglée » ; une intensité à 0 aussi.
    [Serializable]
    public sealed class AmbianceEnScene
    {
        [Tooltip("la couleur de la lumière principale : froide, jamais celle du danger")]
        public Color couleurDeLaLumiere;
        [Tooltip("l'intensité de la lumière principale, positive")]
        public float intensiteDeLaLumiere;
        [Tooltip("la couleur de l'éclairage ambiant : sombre et froide")]
        public Color couleurAmbiante;
        [Tooltip("l'émission de la matière du décor au repos : sombre ou terne, jamais dans la famille du danger")]
        public Color lueurDuDecor;
    }

    // Les chiffres de l'ambiance de l'arène : la couleur et la lumière de la salle, de la halte et du boss, la teinte de
    // la lumière du boss à chaque section de son morceau, la durée des fondus, et le battement qui fait monter la lumière
    // et la lueur du décor au sommet d'un temps. Aucun n'a de valeur dans le code : ils vivent dans
    // `ReglagesDeLAmbiance.asset`. Un nombre à 0 veut dire « non réglé », sauf l'accent de la mesure, où 0 est une
    // valeur (aucun accent) ; une couleur d'alpha 0 veut dire « non réglée ». Les durées sont en secondes ; les parts
    // et les amplitudes sont des parts de la valeur au repos.
    [CreateAssetMenu(menuName = "Larsen/Réglages de l'ambiance", fileName = "ReglagesDeLAmbiance")]
    public sealed class ReglagesDeLAmbiance : ScriptableObject
    {
        [Header("Les ambiances")]
        [Tooltip("l'arène en combat, hors du boss")]
        public AmbianceEnScene salle;
        [Tooltip("la halte : plus calme et plus douce que la salle")]
        public AmbianceEnScene halte;
        [Tooltip("l'arène du boss : plus dense")]
        public AmbianceEnScene boss;

        [Header("Les sections du boss")]
        [Tooltip("la couleur de la lumière principale au boss pour chaque section de son morceau, dans l'ordre couplet, refrain, pont, final ; autant que le morceau a de sections")]
        public Color[] teintesDesSections;
        [Tooltip("s : le temps du passage d'une ambiance ou d'une teinte à l'autre")]
        public float dureeDuFondu;

        [Header("Le battement")]
        [Tooltip("part dont la lumière et la lueur du décor montent au sommet d'un temps : 0,1 pour +10 %")]
        public float amplitudeDuBattement;
        [Tooltip("part d'un temps que met le battement pour revenir au repos : au-dessus de 0, au plus 1")]
        public float dureeDuBattement;
        [Tooltip("part ajoutée au premier temps de la mesure : l'amplitude y vaut l'amplitude du battement × (1 + cette part) ; 0 est une valeur (aucun accent)")]
        public float accentDeLaMesure;
        [Tooltip("part : le plafond de l'amplitude, accent compris, jamais dépassé")]
        public float amplitudeMaximale;

        [Header("Le danger")]
        [Tooltip("rapport de luminance relative (à la manière de WCAG, (L1 + 0,05) / (L2 + 0,05)) : le contraste minimal entre la zone du danger et le sol éclairé, au-dessus de 1")]
        public float contrasteMinimalDuDanger;
        [Tooltip("rapport de luminance relative, mesuré sur l'image rendue : le contraste minimal entre le héros ou un ennemi et le sol qui l'entoure, au-dessus de 1")]
        public float contrasteMinimalDesCorps;

        // Une couleur d'alpha 0 n'est pas réglée ; une valeur qui n'est pas un nombre non plus.
        static bool NonReglee(Color c) => !(c.a > 0);

        // Ce qui manque à une ambiance pour être posée ; une phrase par faute, qui nomme le champ.
        static void FautesDeLAmbiance(string nom, AmbianceEnScene ambiance, List<string> fautes)
        {
            if (ambiance == null)
            {
                fautes.Add("l'ambiance « " + nom + " » est absente");
                return;
            }
            if (NonReglee(ambiance.couleurDeLaLumiere)) fautes.Add("l'ambiance « " + nom + " » n'a pas de couleurDeLaLumiere (alpha 0 : non réglée)");
            if (!(ambiance.intensiteDeLaLumiere > 0)) fautes.Add("l'ambiance « " + nom + " » n'a pas d'intensiteDeLaLumiere positive");
            if (NonReglee(ambiance.couleurAmbiante)) fautes.Add("l'ambiance « " + nom + " » n'a pas de couleurAmbiante (alpha 0 : non réglée)");
            if (NonReglee(ambiance.lueurDuDecor)) fautes.Add("l'ambiance « " + nom + " » n'a pas de lueurDuDecor (alpha 0 : non réglée)");
        }

        // Ce qui manque à l'ambiance pour être jouée ; vide si tout est réglé.
        public List<string> Fautes()
        {
            var fautes = new List<string>();
            FautesDeLAmbiance("salle", salle, fautes);
            FautesDeLAmbiance("halte", halte, fautes);
            FautesDeLAmbiance("boss", boss, fautes);
            if (teintesDesSections == null || teintesDesSections.Length == 0) fautes.Add("teintesDesSections est vide : le boss n'a aucune teinte par section");
            else
                for (int i = 0; i < teintesDesSections.Length; i++)
                    if (NonReglee(teintesDesSections[i])) fautes.Add("la teinte de rang " + i + " de teintesDesSections n'est pas réglée (alpha 0)");
            if (!(dureeDuFondu > 0)) fautes.Add("dureeDuFondu n'est pas réglée : le passage d'une ambiance à l'autre n'a pas de durée");
            if (!(amplitudeDuBattement > 0)) fautes.Add("amplitudeDuBattement n'est pas réglée : la lumière ne bat pas");
            if (!(dureeDuBattement > 0) || dureeDuBattement > 1) fautes.Add("dureeDuBattement (" + dureeDuBattement + ") doit être au-dessus de 0 et au plus 1 : une part d'un temps");
            if (!(accentDeLaMesure >= 0)) fautes.Add("accentDeLaMesure (" + accentDeLaMesure + ") ne peut pas être négatif");
            if (!(amplitudeMaximale > 0)) fautes.Add("amplitudeMaximale n'est pas réglée : l'amplitude n'a pas de plafond");
            else if (amplitudeDuBattement > 0 && accentDeLaMesure >= 0 && amplitudeDuBattement * (1 + accentDeLaMesure) > amplitudeMaximale)
                fautes.Add("l'amplitude accentuée (amplitudeDuBattement × (1 + accentDeLaMesure) = " + amplitudeDuBattement * (1 + accentDeLaMesure)
                    + ") dépasse amplitudeMaximale (" + amplitudeMaximale + ")");
            if (!(contrasteMinimalDuDanger > 1)) fautes.Add("contrasteMinimalDuDanger (" + contrasteMinimalDuDanger + ") doit être au-dessus de 1 : un rapport de luminance");
            if (!(contrasteMinimalDesCorps > 1)) fautes.Add("contrasteMinimalDesCorps (" + contrasteMinimalDesCorps + ") doit être au-dessus de 1 : un rapport de luminance");
            return fautes;
        }
    }
}
