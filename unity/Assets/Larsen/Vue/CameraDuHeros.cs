using UnityEngine;

namespace Larsen
{
    // La caméra suit le héros à l'écart où la scène l'a posée, et y ajoute le tremblement d'un coup, dans le plan de
    // l'écran : sur sa droite et son haut, le décalage que le tremblement rend (dirigé dans le sens d'un coup porté). Quelqu'un d'autre qui la déplace (un scénario de capture, un réglage à la main) fixe un
    // nouvel écart : elle suit dès lors depuis là.
    [RequireComponent(typeof(Camera))]
    public sealed class CameraDuHeros : MonoBehaviour
    {
        public ControleDuHeros heros;

        Vector3 ecart;
        Vector3 posee;
        bool pret;

        public Vector3 Ecart => ecart;

        void LateUpdate() => Suivre(Time.deltaTime);

        // Un pas de suivi : la caméra se pose à son écart du héros, plus le décalage du tremblement au début du pas, sur sa
        // droite et son haut ; puis `dt` secondes passent pour le tremblement.
        public void Suivre(float dt)
        {
            if (heros == null) return;
            if (!pret || transform.position != posee) Recaler();
            var tremble = heros.Tremblement.Avancer(dt);
            posee = heros.transform.position + ecart + transform.right * tremble.x + transform.up * tremble.y;
            transform.position = posee;
        }

        // L'écart se lit là où la caméra est maintenant, hors tremblement.
        void Recaler()
        {
            var tremble = heros.Tremblement.Decalage;
            ecart = transform.position - transform.right * tremble.x - transform.up * tremble.y - heros.transform.position;
            pret = true;
        }
    }
}
