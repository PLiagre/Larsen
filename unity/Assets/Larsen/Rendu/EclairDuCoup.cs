using UnityEngine;

namespace Larsen
{
    // L'éclair d'un coup reçu sur les rendus d'un corps : ce que le héros, un ennemi, le boss et le mannequin touchés posent
    // le temps de leur éclair, et retirent après ; et l'éclaircissement d'un corps, que son corps pose une fois
    // (`EclaircissementDuCorps`). Les deux vivent dans le même bloc de propriétés du rendu, et aucun n'efface l'autre.
    //   - Sur la matière à contours, le bloc pose `_Eclair` à 1 : le shader mêle au ton, texture et éclaircissement compris,
    //     la couleur de l'éclair pour la part de l'éclair (`ReglagesDuRendu`). Le ton de la matière n'est pas touché : un
    //     modèle texturé, dont la matière est blanche, s'éclaire comme un modèle uni, et un corps éclairci aussi.
    //   - Sur un rendu dont une matière ignore `_Eclair` (les formes d'attente, en Lit), le bloc pose aussi `_BaseColor` :
    //     le ton de cette matière mêlé de la même façon, dans l'espace de couleur où le shader mêle. Sans réglages du rendu,
    //     il ne le pose pas, et le journal l'a dit.
    //   - L'éclaircissement pose `_Eclaircissement` (sa part, au-dessus de 0) et `_TonDEclaircissement` (son ton, écrit
    //     dans l'espace où le shader mêle, pour se relire tel quel). Le poser ou le retirer garde l'éclair en cours ; poser
    //     ou retirer l'éclair garde l'éclaircissement, lu dans le bloc du rendu.
    //   - Un rendu qui ne porte ni l'éclair ni un éclaircissement n'a plus de bloc : il reprend sa matière seule.
    public static class EclairDuCoup
    {
        public static readonly int ECLAIR = Shader.PropertyToID("_Eclair");
        public static readonly int ECLAIRCISSEMENT = Shader.PropertyToID("_Eclaircissement");
        public static readonly int TON_D_ECLAIRCISSEMENT = Shader.PropertyToID("_TonDEclaircissement");
        static readonly int TON = Shader.PropertyToID("_BaseColor");

        // Pose l'éclair sur `rendu` quand `eclaire`, l'en retire sinon ; l'éclaircissement du rendu reste. `bloc` est le
        // bloc de travail de l'appelant, vidé puis rempli pour ce rendu : un seul bloc sert à tous les rendus d'un corps.
        public static void Peindre(Renderer rendu, bool eclaire, MaterialPropertyBlock bloc)
        {
            float part = LireLEclaircissement(rendu, bloc, out var ton);
            Ecrire(rendu, eclaire, part, ton, bloc);
        }

        // Pose sur `rendu` l'éclaircissement de part `part` vers `ton` (une couleur de matière), ou le retire pour une part
        // de 0 ou moins ; l'éclair en cours reste. `bloc` est le bloc de travail de l'appelant.
        public static void Eclaircir(Renderer rendu, float part, Color ton, MaterialPropertyBlock bloc)
        {
            Ecrire(rendu, Porte(rendu), part, Lineaire(ton), bloc);
        }

        // Vrai quand `rendu` porte l'éclair.
        public static bool Porte(Renderer rendu)
        {
            if (rendu == null || !rendu.HasPropertyBlock()) return false;
            var bloc = new MaterialPropertyBlock();
            rendu.GetPropertyBlock(bloc);
            return bloc.GetFloat(ECLAIR) >= 1f;
        }

        // La part de l'éclaircissement que `rendu` porte, et son ton dans l'espace où le shader mêle ; 0 sans éclaircissement.
        // `bloc` est le bloc de travail de l'appelant ; nul, un bloc est pris pour la lecture.
        public static float LireLEclaircissement(Renderer rendu, MaterialPropertyBlock bloc, out Vector4 ton)
        {
            ton = Vector4.one;
            if (rendu == null || !rendu.HasPropertyBlock()) return 0;
            if (bloc == null) bloc = new MaterialPropertyBlock();
            rendu.GetPropertyBlock(bloc);
            if (!bloc.HasFloat(ECLAIRCISSEMENT)) return 0;
            float part = bloc.GetFloat(ECLAIRCISSEMENT);
            if (!(part > 0)) return 0;
            ton = bloc.GetVector(TON_D_ECLAIRCISSEMENT);
            return part;
        }

        // `ton` dont l'éclair de `couleur` remplace la part `part`, mêlé comme le shader mêle : en linéaire quand le projet
        // rend en linéaire. La couleur rendue est de l'espace d'une couleur de matière.
        public static Color Meler(Color ton, Color couleur, float part)
        {
            if (QualitySettings.activeColorSpace != ColorSpace.Linear) return Color.Lerp(ton, couleur, part);
            return Color.Lerp(ton.linear, couleur.linear, part).gamma;
        }

        // Le bloc de `rendu` : l'éclair quand `eclaire`, l'éclaircissement quand `part` est au-dessus de 0 (`ton` dans
        // l'espace où le shader mêle) ; aucun bloc sans l'un ni l'autre.
        static void Ecrire(Renderer rendu, bool eclaire, float part, Vector4 ton, MaterialPropertyBlock bloc)
        {
            bool eclairci = part > 0;
            if (!eclaire && !eclairci)
            {
                rendu.SetPropertyBlock(null);
                return;
            }
            bloc.Clear();
            if (eclairci)
            {
                bloc.SetFloat(ECLAIRCISSEMENT, part);
                bloc.SetVector(TON_D_ECLAIRCISSEMENT, ton);
            }
            if (eclaire)
            {
                bloc.SetFloat(ECLAIR, 1f);
                if (IgnoreLEclair(rendu, out var matiere))
                {
                    var reglages = Reglages();
                    if (reglages != null) bloc.SetColor(TON, Meler(TonDe(matiere), reglages.couleurDeLEclair, reglages.partDeLEclair));
                }
            }
            rendu.SetPropertyBlock(bloc);
        }

        // Une couleur de matière dans l'espace où le shader mêle : linéaire quand le projet rend en linéaire. Écrite ainsi
        // par `SetVector`, elle se relit et se réécrit sans conversion.
        static Vector4 Lineaire(Color c)
        {
            var l = QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
            return new Vector4(l.r, l.g, l.b, 1f);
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
