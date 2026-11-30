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
            // La pointe, le haut, la queue, le bas : un quadrilatère que le tampon coupe en deux triangles.
            vh.AddUIVertexQuad(new[]
            {
                Sommet(new Vector2(r.xMax, c.y)),
                Sommet(new Vector2(c.x, r.yMax)),
                Sommet(new Vector2(r.xMin, c.y)),
                Sommet(new Vector2(c.x, r.yMin)),
            });
        }

        UIVertex Sommet(Vector2 position)
        {
            var sommet = UIVertex.simpleVert;
            sommet.position = position;
            sommet.color = color;
            return sommet;
        }
    }
}
