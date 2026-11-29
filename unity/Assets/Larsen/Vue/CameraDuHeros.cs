using UnityEngine;

namespace Larsen
{
    // La caméra suit le héros à l'écart où la scène l'a posée, et y ajoute le tremblement d'un coup porté, dans le
    // plan de l'écran. Quelqu'un d'autre qui la déplace (un scénario de capture, un réglage à la main) fixe un
    // nouvel écart : elle suit dès lors depuis là.
    [RequireComponent(typeof(Camera))]
    public sealed class CameraDuHeros : MonoBehaviour
    {
        public ControleDuHeros heros;

        Vector3 ecart;
        Vector3 posee;
        bool pret;

        public Vector3 Ecart => ecart;

        void LateUpdate()
        {
            if (heros == null) return;
            if (!pret || transform.position != posee) Recaler();
            var tremble = heros.Tremblement.Avancer(Time.deltaTime);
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
