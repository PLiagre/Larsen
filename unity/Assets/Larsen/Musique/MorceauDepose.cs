using UnityEngine;

namespace Larsen
{
    // Un morceau déposé par le propriétaire, entré dans le projet par la commande d'éditeur : ses quatre pistes telles
    // que la découpe les a écrites, sa carte des temps, et sa boucle. La boucle part au temps `premierTemps` de la carte
    // (0 : le premier temps mesuré) et dure `mesures` mesures ; le nombre de temps d'une mesure vient des réglages des
    // couches. Le tempo et le décalage ne se lisent que dans la carte : rien ici ne les recopie.
    public sealed class MorceauDepose : ScriptableObject
    {
        [Tooltip("le nom du morceau, celui de son dossier découpé")]
        public string nom;
        [Tooltip("le temps de la carte où la boucle commence ; 0 : le premier temps mesuré")]
        public int premierTemps;
        [Tooltip("le nombre de mesures de la boucle")]
        public int mesures;
        public AudioClip percussions;
        public AudioClip basse;
        public AudioClip reste;
        public AudioClip voix;
        [Tooltip("la carte des temps écrite par la découpe (carte.txt)")]
        public TextAsset carte;

        // Le nom du morceau ; celui de la donnée quand il n'est pas écrit.
        public string Nom => string.IsNullOrEmpty(nom) ? name : nom;

        // Les quatre pistes, dans l'ordre de `PistesDuMorceau.Noms` : percussions, basse, reste, voix.
        public AudioClip[] Pistes() => new[] { percussions, basse, reste, voix };
    }
}
