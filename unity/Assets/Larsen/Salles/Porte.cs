using UnityEngine;

namespace Larsen
{
    // La porte d'une salle : un pan de mur, fermé tant que la salle n'est pas nettoyée. Ouverte, elle ne se voit plus et
    // n'arrête plus personne ; la salle remise à son départ la referme. Son axe z va vers l'extérieur de la salle : le
    // héros l'a franchie quand il est passé au-delà de sa face extérieure, dans sa largeur.
    public sealed class Porte : MonoBehaviour
    {
        // La moitié du cube de la porte, dans son propre repère : ses faces sont à cette distance de son milieu.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        public bool Ouverte { get; private set; }

        // Vrai quand un modèle posé sous la porte la montre à la place de son pan de mur : fermée, son propre rendu reste
        // éteint et seuls ceux de ses enfants reviennent. Son corps ne change pas.
        public bool FormeSimpleCachee { get; set; }

        // Ouvre la porte : son corps et tous ses rendus, ceux de ses enfants compris, s'éteignent. Déjà ouverte, rien ne
        // change.
        public void Ouvrir()
        {
            Ouverte = true;
            foreach (var corps in GetComponents<Collider>()) corps.enabled = false;
            foreach (var rendu in GetComponentsInChildren<Renderer>(true)) rendu.enabled = false;
        }

        // Referme la porte : son corps et ses rendus reviennent, sauf son propre rendu quand sa forme simple est cachée.
        // Déjà fermée, rien ne change.
        public void Fermer()
        {
            Ouverte = false;
            foreach (var corps in GetComponents<Collider>()) corps.enabled = true;
            foreach (var rendu in GetComponentsInChildren<Renderer>(true))
                rendu.enabled = !(FormeSimpleCachee && rendu.gameObject == gameObject);
        }

        // Vrai si la porte est ouverte et que `position` est passée au-delà de sa face extérieure, dans sa largeur.
        public bool Franchie(Vector3 position)
        {
            if (!Ouverte) return false;
            var ici = transform.InverseTransformPoint(position);
            return ici.z > MOITIE && Mathf.Abs(ici.x) <= MOITIE;
        }
    }
}
