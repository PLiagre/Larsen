using UnityEngine;

namespace Larsen
{
    // Le mannequin d'entraînement : il encaisse sans riposter, compte les coups reçus, et s'éclaire en blanc le
    // temps de son éclair (`dureeDeLEclairDuMannequin`). L'éclair ne s'arrête pas avec l'image : il se voit pendant
    // l'arrêt sur image. Il s'inscrit au registre des cibles dans l'éditeur aussi, comme toute cible.
    [ExecuteAlways]
    public sealed class Mannequin : Cible
    {
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");

        MaterialPropertyBlock eclaire;
        float eclair;

        public int CoupsRecus { get; private set; }
        public bool Eclaire => eclair > 0;

        public override void Encaisser(ReglagesDuHeros reglage)
        {
            CoupsRecus++;
            eclair = reglage.dureeDeLEclairDuMannequin;
            Peindre();
        }

        void Update()
        {
            if (eclair <= 0) return;
            eclair -= Time.deltaTime;
            Peindre();
        }

        void Peindre()
        {
            var rendu = GetComponentInChildren<Renderer>();
            if (rendu == null) return;
            if (!Eclaire)
            {
                rendu.SetPropertyBlock(null);
                return;
            }
            if (eclaire == null)
            {
                eclaire = new MaterialPropertyBlock();
                eclaire.SetColor(COULEUR, Color.white);
            }
            rendu.SetPropertyBlock(eclaire);
        }
    }
}
