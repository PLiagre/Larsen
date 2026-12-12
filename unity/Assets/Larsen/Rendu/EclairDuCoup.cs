using UnityEngine;

namespace Larsen
{
    // L'éclair d'un coup reçu sur les rendus d'un corps : ce que le héros, un ennemi, le boss et le mannequin touchés posent
    // le temps de leur éclair, et retirent après.
    //   - Sur la matière à contours, le bloc pose `_Eclair` à 1 : le shader mêle au ton, texture comprise, la couleur de
    //     l'éclair pour la part de l'éclair (`ReglagesDuRendu`). Le ton de la matière n'est pas touché : un modèle texturé,
    //     dont la matière est blanche, s'éclaire comme un modèle uni.
    //   - Sur un rendu dont une matière ignore `_Eclair` (les formes d'attente, en Lit), le bloc pose aussi `_BaseColor` :
    //     le ton de cette matière mêlé de la même façon, dans l'espace de couleur où le shader mêle. Sans réglages du rendu,
    //     il ne le pose pas, et le journal l'a dit.
    //   - Retiré, le rendu n'a plus de bloc : il reprend sa matière seule.
    public static class EclairDuCoup
    {
        public static readonly int ECLAIR = Shader.PropertyToID("_Eclair");
        static readonly int TON = Shader.PropertyToID("_BaseColor");

        // Pose l'éclair sur `rendu` quand `eclaire`, l'en retire sinon. `bloc` est le bloc de travail de l'appelant, vidé
        // puis rempli pour ce rendu : un seul bloc sert à tous les rendus d'un corps.
        public static void Peindre(Renderer rendu, bool eclaire, MaterialPropertyBlock bloc)
        {
            if (!eclaire)
            {
                rendu.SetPropertyBlock(null);
                return;
            }
            bloc.Clear();
            bloc.SetFloat(ECLAIR, 1f);
            if (IgnoreLEclair(rendu, out var matiere))
            {
                var reglages = Reglages();
                if (reglages != null) bloc.SetColor(TON, Meler(TonDe(matiere), reglages.couleurDeLEclair, reglages.partDeLEclair));
            }
            rendu.SetPropertyBlock(bloc);
        }

        // Vrai quand `rendu` porte l'éclair.
        public static bool Porte(Renderer rendu)
        {
            if (rendu == null || !rendu.HasPropertyBlock()) return false;
            var bloc = new MaterialPropertyBlock();
            rendu.GetPropertyBlock(bloc);
            return bloc.GetFloat(ECLAIR) >= 1f;
        }

        // `ton` dont l'éclair de `couleur` remplace la part `part`, mêlé comme le shader mêle : en linéaire quand le projet
        // rend en linéaire. La couleur rendue est de l'espace d'une couleur de matière.
        public static Color Meler(Color ton, Color couleur, float part)
        {
            if (QualitySettings.activeColorSpace != ColorSpace.Linear) return Color.Lerp(ton, couleur, part);
            return Color.Lerp(ton.linear, couleur.linear, part).gamma;
        }

        // Vrai quand une matière de `rendu` ne connaît pas `_Eclair`, ou qu'il n'en a aucune ; `matiere` est la première
        // qui l'ignore, nulle pour une case vide.
        static bool IgnoreLEclair(Renderer rendu, out Material matiere)
        {
            var matieres = rendu.sharedMaterials;
            foreach (var m in matieres)
                if (m == null || !m.HasProperty(ECLAIR))
                {
                    matiere = m;
                    return true;
                }
            matiere = null;
            return matieres.Length == 0;
        }

        static Color TonDe(Material matiere) => matiere != null && matiere.HasProperty(TON) ? matiere.GetColor(TON) : Color.white;

        // Les réglages posés ; les livrés, posés d'abord, si rien ne l'est encore.
        static ReglagesDuRendu Reglages()
        {
            if (RenduAContours.ReglagesPoses == null) RenduAContours.AppliquerLesReglagesLivres();
            return RenduAContours.ReglagesPoses;
        }
    }
}
