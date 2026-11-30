using UnityEngine;
using UnityEngine.UI;

namespace Larsen
{
    // Un losange plein, la pointe vers la droite de son rectangle : sa longueur est la largeur du rectangle, son épaisseur
    // sa hauteur. Les repères au bord de l'écran en sont faits.
    public sealed class Losange : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            var c = r.center;
            vh.AddVert(new Vector3(r.xMax, c.y), color, Vector2.zero);
            vh.AddVert(new Vector3(c.x, r.yMax), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMin, c.y), color, Vector2.zero);
            vh.AddVert(new Vector3(c.x, r.yMin), color, Vector2.zero);
            vh.AddTriangle(0, 1, 2);
            vh.AddTriangle(2, 3, 0);
        }
    }
}
