using System;
using UnityEngine;

namespace Larsen
{
    // Le corps du boss : ce que le coup du héros touche, et que les bords arrêtent (un CharacterController aux mesures de
    // ses réglages). Il ne décide rien : le coup reçu passe à qui l'écoute (`UnCoupEstRecu`), le contrôle du boss, qui le
    // donne au cœur. Il s'éclaire en blanc le temps de l'éclair, en temps de l'image comme tout éclair, et ne se touche
    // plus quand on le cache (`Montrer(false)`) : tombé, le héros passe à travers.
    //   - Comme toute cible, il s'inscrit au registre dans l'éditeur aussi.
    //   - Ses formes (« Silhouette … ») n'ont pas de collision : la fabrique du catalogue les pose.
    [ExecuteAlways]
    [RequireComponent(typeof(CharacterController))]
    public sealed class CorpsDuBoss : Cible
    {
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");

        public ReglagesDuBoss reglages;

        // Le coup du héros vient de toucher le corps, pour tant de points : ceux du coup, bonus du temps compris.
        public event Action<float> UnCoupEstRecu;

        CharacterController corps;
        MaterialPropertyBlock eclaire;
        float eclairRestant;
        bool visible = true;

        public CharacterController CorpsDuControleur => corps != null ? corps : (corps = GetComponent<CharacterController>());
        public bool Eclaire => eclairRestant > 0;
        public bool Visible => visible;
        public override bool Touchable => visible;

        void Update()
        {
            if (!Application.isPlaying) return;
            EteindreLEclair(Time.deltaTime);
        }

        // Le coup du héros : le corps s'éclaire et passe les points à qui l'écoute. Caché, il ne reçoit rien.
        public override void Encaisser(ReglagesDuHeros reglage, float degats, bool? surLeTemps = null, ForceDuCoup force = ForceDuCoup.SansForce, Vector2 sens = default)
        {
            if (!Touchable) return;
            Eclairer();
            UnCoupEstRecu?.Invoke(degats);
        }

        // Le corps s'éclaire en blanc le temps de l'éclair : un coup du héros, ou un coup renvoyé.
        public void Eclairer()
        {
            if (!Touchable) return;
            eclairRestant = reglages != null ? reglages.dureeDeLEclair : 0;
            Peindre();
        }

        // Le corps et ses rendus se montrent, ou disparaissent : caché, il ne se touche plus et n'arrête plus personne.
        public void Montrer(bool montre)
        {
            visible = montre;
            CorpsDuControleur.enabled = montre;
            if (!montre) eclairRestant = 0;
            Peindre();
            foreach (var rendu in GetComponentsInChildren<Renderer>(true))
                rendu.enabled = montre;
        }

        // Pose le milieu du corps en `position`, sans le faire marcher.
        public void Poser(Vector3 position)
        {
            bool actif = CorpsDuControleur.enabled;
            CorpsDuControleur.enabled = false;
            transform.position = position;
            CorpsDuControleur.enabled = actif;
        }

        // Fait passer `dt` secondes à l'éclair, comme une image du jeu.
        public void EteindreLEclair(float dt)
        {
            if (eclairRestant <= 0) return;
            eclairRestant -= dt;
            if (eclairRestant <= 0) Peindre();
        }

        void Peindre()
        {
            if (eclaire == null)
            {
                eclaire = new MaterialPropertyBlock();
                eclaire.SetColor(COULEUR, Color.white);
            }
            foreach (var rendu in GetComponentsInChildren<Renderer>(true))
                rendu.SetPropertyBlock(Eclaire ? eclaire : null);
        }
    }
}
