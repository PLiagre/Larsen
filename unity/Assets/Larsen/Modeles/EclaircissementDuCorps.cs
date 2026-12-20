using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Larsen
{
    // L'éclaircissement d'un corps posé : la part (de 0 à 1) dont le ton de ses rendus est tiré vers un ton froid, pour
    // qu'un corps à la texture sombre se détache du sol. Il se pose sur la racine du corps instancié, avec la liste des
    // rendus qu'il éclaircit (ceux du corps, jamais la pièce qu'il tient), et pose sur chacun un bloc de propriétés
    // (`EclairDuCoup.Eclaircir`) : aucune matière n'est dupliquée, et l'éclair d'un coup reçu reste au-dessus. À une part
    // de 0, les rendus n'ont plus d'éclaircissement. La part et le ton viennent des réglages des modèles ; aucun chiffre ne
    // vit ici.
    [DisallowMultipleComponent]
    public sealed class EclaircissementDuCorps : MonoBehaviour
    {
        [Tooltip("la part du ton tirée vers le ton de l'éclaircissement, de 0 (le ton de la matière) à 1")]
        public float part;
        [Tooltip("le ton froid vers lequel le ton des rendus est tiré")]
        public Color ton = Color.white;
        [Tooltip("les rendus du corps qu'il éclaircit, sans la pièce tenue")]
        public Renderer[] rendus = new Renderer[0];

        MaterialPropertyBlock bloc;

        // Pose sur `corps` l'éclaircissement de part `part` vers `ton` sur `rendusDuCorps`, et l'applique ; le composant
        // déjà posé est repris.
        public static EclaircissementDuCorps Poser(GameObject corps, float part, Color ton, IEnumerable<Renderer> rendusDuCorps)
        {
            var e = corps.GetComponent<EclaircissementDuCorps>();
            if (e == null) e = corps.AddComponent<EclaircissementDuCorps>();
            e.part = part;
            e.ton = ton;
            e.rendus = (rendusDuCorps ?? new Renderer[0]).Where(r => r != null).Distinct().ToArray();
            e.Appliquer();
            return e;
        }

        // Les rendus que l'éclaircissement d'un corps posé prend : tous ceux du corps, sauf ceux que porte l'os de sa main
        // droite (la pièce posée à part, ou une arme que le modèle accroche déjà à sa main) : ce que la main tient garde son
        // ton.
        public static Renderer[] RendusDuCorps(GameObject corps)
        {
            if (corps == null) return new Renderer[0];
            var main = ArmeTenue.MainDroite(corps);
            return corps.GetComponentsInChildren<Renderer>(true).Where(r => main == null || !r.transform.IsChildOf(main)).ToArray();
        }

        // Pose la part et le ton sur chaque rendu, en gardant l'éclair en cours.
        public void Appliquer()
        {
            if (bloc == null) bloc = new MaterialPropertyBlock();
            foreach (var rendu in rendus ?? new Renderer[0])
                if (rendu != null) EclairDuCoup.Eclaircir(rendu, part, ton, bloc);
        }
    }
}
