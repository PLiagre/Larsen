using UnityEngine;

namespace Larsen
{
    // Les chiffres de ce que `HabilleurStudio` pose au lancement : le socle plat sous un objet du butin qui a son modèle.
    // Vivant dans `Assets/Larsen/Studio/Resources/ReglagesDuDecor.asset` et chargé par `Resources.Load`, il est l'unique
    // endroit où ces chiffres s'écrivent ; `docs/REGLES.md` les redit dans un tableau qu'un test garde égal à l'asset. Le
    // décor autour du sol a sa donnée à lui (`DecorDesSalles`).
    [CreateAssetMenu(menuName = "Larsen/Réglages du décor", fileName = "ReglagesDuDecor")]
    public sealed class ReglagesDuDecor : ScriptableObject
    {
        public const string NOM_RESSOURCE = "ReglagesDuDecor";

        [Header("Socle d'un objet du butin")]
        [Tooltip("côté du socle carré posé sous un objet du butin qui a son modèle (m)")]
        public float coteDuSocle;

        [Tooltip("épaisseur du socle (m)")]
        public float epaisseurDuSocle;
    }
}
