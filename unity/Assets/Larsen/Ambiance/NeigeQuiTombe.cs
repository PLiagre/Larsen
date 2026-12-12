using UnityEngine;
using UnityEngine.Rendering;

namespace Larsen
{
    // La neige légère qui tombe sur l'arène, fabriquée en jeu : un enfant « Flocons » qui porte un système de particules,
    // réglé tout entier par `reglages`.
    //   - Les flocons naissent sur un carré de `coteDuVolume` de côté, à `hauteurDeChute` au-dessus de la neige de la scène,
    //     et tombent droit à `vitesseDeChute` jusqu'au sol, où ils meurent : leur vie est la durée de leur chute.
    //   - La densité, la taille et l'opacité sont celles des réglages, qui refusent une valeur au-dessus de son plafond : des
    //     réglages en faute n'allument aucune neige.
    //   - Les flocons sont simulés dans le monde (le carré ne suit pas la caméra), sans collision ni ombre, et le système
    //     est préchauffé d'une chute entière : la neige est déjà là au lancement.
    //   - Ce n'est pas un signal du temps : elle ne lit pas l'horloge et ne bat pas.
    // Elle ne touche à rien d'autre : ni collision, ni lumière, ni matière partagée (la forme ronde d'un flocon passe par un
    // bloc de propriétés).
    public sealed class NeigeQuiTombe : MonoBehaviour
    {
        public const string NOM_DES_FLOCONS = "Flocons";
        static readonly int CARTE = Shader.PropertyToID("_BaseMap");
        // Le côté, en pixels, de la texture d'un flocon : un disque aux bords doux.
        const int COTE_DE_LA_TEXTURE = 16;
        static Texture2D disque;

        public ReglagesDeLaNeige reglages;
        [Tooltip("la matière des flocons : des particules non éclairées, transparentes, froides")]
        public Material matiere;

        public ParticleSystem Systeme { get; private set; }

        void Awake() => Appliquer();

        // Fabrique les flocons s'il le faut et leur applique les réglages ; en jeu, la neige part, préchauffée. Faux, et
        // aucune neige, si les réglages manquent ou sont en faute.
        public bool Appliquer()
        {
            if (reglages == null || matiere == null || reglages.Fautes().Count > 0)
            {
                Eteindre();
                return false;
            }
            if (Systeme == null) Fabriquer();
            Systeme.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            Systeme.transform.localPosition = Vector3.up * reglages.hauteurDeChute;
            Systeme.transform.localRotation = Quaternion.identity;

            float chute = reglages.DureeDeChute;
            var principal = Systeme.main;
            principal.duration = chute;
            principal.loop = true;
            principal.prewarm = true;
            principal.playOnAwake = false;
            principal.startLifetime = chute;
            principal.startSpeed = 0;
            principal.startSize = reglages.taille;
            principal.startColor = new Color(reglages.couleur.r, reglages.couleur.g, reglages.couleur.b, reglages.opacite);
            principal.gravityModifier = 0;
            principal.simulationSpace = ParticleSystemSimulationSpace.World;
            principal.maxParticles = Mathf.CeilToInt(reglages.densiteMaximale * chute) + 1;

            var emission = Systeme.emission;
            emission.enabled = true;
            emission.rateOverTime = reglages.densite;

            var forme = Systeme.shape;
            forme.enabled = true;
            forme.shapeType = ParticleSystemShapeType.Box;
            forme.position = Vector3.zero;
            forme.rotation = Vector3.zero;
            forme.scale = new Vector3(reglages.coteDuVolume, 0, reglages.coteDuVolume);

            var vitesse = Systeme.velocityOverLifetime;
            vitesse.enabled = true;
            vitesse.space = ParticleSystemSimulationSpace.World;
            vitesse.x = new ParticleSystem.MinMaxCurve(0);
            vitesse.y = new ParticleSystem.MinMaxCurve(-reglages.vitesseDeChute);
            vitesse.z = new ParticleSystem.MinMaxCurve(0);

            var collision = Systeme.collision;
            collision.enabled = false;

            var rendu = Systeme.GetComponent<ParticleSystemRenderer>();
            rendu.renderMode = ParticleSystemRenderMode.Billboard;
            rendu.sharedMaterial = matiere;
            rendu.shadowCastingMode = ShadowCastingMode.Off;
            rendu.receiveShadows = false;
            var bloc = new MaterialPropertyBlock();
            rendu.GetPropertyBlock(bloc);
            bloc.SetTexture(CARTE, Disque());
            rendu.SetPropertyBlock(bloc);

            if (Application.isPlaying) Systeme.Play(true);
            return true;
        }

        void Fabriquer()
        {
            var existant = transform.Find(NOM_DES_FLOCONS);
            var flocons = existant != null ? existant.gameObject : new GameObject(NOM_DES_FLOCONS);
            flocons.transform.SetParent(transform, false);
            Systeme = flocons.GetComponent<ParticleSystem>();
            if (Systeme == null) Systeme = flocons.AddComponent<ParticleSystem>();
        }

        void Eteindre()
        {
            if (Systeme == null) return;
            Systeme.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var emission = Systeme.emission;
            emission.enabled = false;
        }

        // Un disque blanc dont l'alpha décroît du centre au bord : la forme d'un flocon, que la couleur des particules teinte.
        static Texture2D Disque()
        {
            if (disque != null) return disque;
            disque = new Texture2D(COTE_DE_LA_TEXTURE, COTE_DE_LA_TEXTURE, TextureFormat.RGBA32, false)
            {
                name = "Flocon",
                hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp,
            };
            var pixels = new Color[COTE_DE_LA_TEXTURE * COTE_DE_LA_TEXTURE];
            float rayon = COTE_DE_LA_TEXTURE / 2f;
            for (int y = 0; y < COTE_DE_LA_TEXTURE; y++)
                for (int x = 0; x < COTE_DE_LA_TEXTURE; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(rayon, rayon)) / rayon;
                    pixels[y * COTE_DE_LA_TEXTURE + x] = new Color(1, 1, 1, Mathf.Clamp01(1 - d * d));
                }
            disque.SetPixels(pixels);
            disque.Apply();
            return disque;
        }
    }
}
