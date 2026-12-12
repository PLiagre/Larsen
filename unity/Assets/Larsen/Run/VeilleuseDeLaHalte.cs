using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen
{
    // La veilleuse de la halte : le corps que porte `CorpsDeLaVeilleuse`, debout près de son feu, que le marchand pose avec
    // l'étal et retire avec lui.
    //   - Le feu est à `reculDuFeu` derrière le milieu de l'étal, du côté des portes ; la veilleuse à `ecartDeLaVeilleuse` du
    //     feu, à gauche pour qui regarde les portes, à l'opposé de la borne des lieux. Deux fonctions pures (`PlaceDuFeu`,
    //     `PlaceDeLaVeilleuse`) le disent, partagées par le marchand et les tests.
    //   - Posée, elle regarde son feu. À chaque avance, elle se tourne autour de la verticale, d'au plus `vitesseDuRegard`
    //     degrés par seconde, vers le héros quand il est à moins de `distanceDuRegard` d'elle, à plat, et sinon vers son
    //     feu. Elle ne fait rien d'autre : ni parole, ni geste, ni effet sur un prix ou un tirage.
    //   - Elle joue son repos en boucle (`LecteurDuModele`) à l'instant de ses secondes écoulées depuis la pose.
    //   - Les secondes viennent de celui qui la fait avancer : les échantillons de l'horloge audio sur sa fréquence, et
    //     aucune tant que le combat est suspendu. Elle ne lit ni les images ni l'horloge du système.
    //   - Ni son corps ni rien de ce qu'elle porte n'a de collision.
    public sealed class VeilleuseDeLaHalte : MonoBehaviour
    {
        public const string NOM = "Veilleuse de la halte";
        public const string NOM_DU_CORPS = "Corps de la veilleuse";

        ReglagesDeLaRun reglages;
        Animator animateur;
        AnimationClip repos;
        LecteurDuModele lecteur;
        Vector3 feu;

        // Le corps posé, avec son squelette ; nul tant qu'elle n'est pas fabriquée.
        public GameObject Corps { get; private set; }
        // L'angle de son regard autour de la verticale, en degrés : 0 vers +z, 90 vers +x.
        public float Regard { get; private set; }
        // Les secondes d'horloge audio écoulées depuis la pose, sans celles du combat suspendu.
        public double Temps { get; private set; }
        // Vrai si, à la dernière avance, elle se tournait vers le héros ; faux vers son feu.
        public bool RegardeLeHeros { get; private set; }
        // Le point du sol de son feu.
        public Vector3 Feu => feu;

        // Le milieu de l'étal posé devant `depart`, vers `portes`, à la hauteur `sol` (`MarchandDeLaHalte.Places`).
        static Vector3 MilieuDeLEtal(ReglagesDeLaRun r, Vector3 depart, Vector3 portes, float sol)
        {
            var milieu = depart + MarchandDeLaHalte.VersLesPortes(depart, portes) * r.distanceDeLEtal;
            milieu.y = sol;
            return milieu;
        }

        // Le point du sol du feu : `reculDuFeu` derrière le milieu de l'étal, vers les portes.
        public static Vector3 PlaceDuFeu(ReglagesDeLaRun r, Vector3 depart, Vector3 portes, float sol) =>
            MilieuDeLEtal(r, depart, portes, sol) + MarchandDeLaHalte.VersLesPortes(depart, portes) * r.reculDuFeu;

        // Le point du sol de la veilleuse : `ecartDeLaVeilleuse` à gauche du feu, pour qui regarde les portes.
        public static Vector3 PlaceDeLaVeilleuse(ReglagesDeLaRun r, Vector3 depart, Vector3 portes, float sol)
        {
            var aDroite = Vector3.Cross(Vector3.up, MarchandDeLaHalte.VersLesPortes(depart, portes));
            return PlaceDuFeu(r, depart, portes, sol) - aDroite * r.ecartDeLaVeilleuse;
        }

        // L'angle, autour de la verticale, du regard qui va de `depuis` vers `vers`, à plat ; `actuel` s'ils sont l'un sur
        // l'autre.
        public static float AngleVers(Vector3 depuis, Vector3 vers, float actuel)
        {
            var ecart = vers - depuis;
            ecart.y = 0;
            return ecart.sqrMagnitude > 0 ? Mathf.Atan2(ecart.x, ecart.z) * Mathf.Rad2Deg : actuel;
        }

        // Le regard `regard` tourné vers `cible` d'au plus `vitesse` degrés par seconde pendant `secondes`, par le plus court.
        public static float Tourner(float regard, float cible, float vitesse, double secondes) =>
            Mathf.MoveTowardsAngle(regard, cible, vitesse * (float)Math.Max(0, secondes));

        // Vrai si `heros` est à moins de `distanceDuRegard` de `veilleuse`, à plat.
        public static bool APortee(ReglagesDeLaRun r, Vector3 veilleuse, Vector3 heros)
        {
            var ecart = heros - veilleuse;
            ecart.y = 0;
            return ecart.magnitude < r.distanceDuRegard;
        }

        // Fabrique sous `parent` la veilleuse cachée, du corps livré `corps` ; nulle si le corps n'a pas de modèle ou de repos,
        // ou si son modèle n'a pas d'Animator.
        public static VeilleuseDeLaHalte Fabriquer(Transform parent, CorpsDeLaVeilleuse corps, ReglagesDeLaRun reglages)
        {
            if (corps == null || corps.corps == null || corps.repos == null || reglages == null) return null;
            var racine = new GameObject(NOM);
            racine.SetActive(false);
            racine.transform.SetParent(parent, false);
            var instance = Object.Instantiate(corps.corps, racine.transform, false);
            instance.name = NOM_DU_CORPS;
            foreach (var collision in instance.GetComponentsInChildren<Collider>(true))
            {
                collision.enabled = false;
                Detruire(collision);
            }
            var animateur = instance.GetComponent<Animator>();
            if (animateur == null)
            {
                Detruire(racine);
                return null;
            }
            var veilleuse = racine.AddComponent<VeilleuseDeLaHalte>();
            veilleuse.reglages = reglages;
            veilleuse.Corps = instance;
            veilleuse.animateur = animateur;
            veilleuse.repos = corps.repos;
            return veilleuse;
        }

        // La pose en `place`, tournée vers son feu `placeDuFeu`, au début de son repos, et la montre.
        public void Poser(Vector3 place, Vector3 placeDuFeu)
        {
            feu = placeDuFeu;
            transform.position = place;
            Regard = AngleVers(place, placeDuFeu, Regard);
            Temps = 0;
            RegardeLeHeros = false;
            gameObject.SetActive(true);
            Appliquer();
        }

        // Avance de `secondes` d'horloge audio, le héros en `heros` : elle se tourne vers lui s'il est à portée, sinon vers
        // son feu, et son repos avance d'autant.
        public void Avancer(double secondes, Vector3 heros)
        {
            if (reglages == null) return;
            Temps += Math.Max(0, secondes);
            RegardeLeHeros = APortee(reglages, transform.position, heros);
            float cible = AngleVers(transform.position, RegardeLeHeros ? heros : feu, Regard);
            Regard = Tourner(Regard, cible, reglages.vitesseDuRegard, secondes);
            Appliquer();
        }

        // Tourne le corps à son regard et le pose à l'instant de son repos. Le lecteur se branche à la première pose où elle
        // est montrée : un Animator caché à sa création ne prendrait pas la pose.
        void Appliquer()
        {
            transform.rotation = Quaternion.Euler(0, Regard, 0);
            if (lecteur == null && animateur != null && repos != null && gameObject.activeInHierarchy)
                lecteur = new LecteurDuModele(animateur, repos, true);
            lecteur?.Poser(Temps);
        }

        void OnDestroy()
        {
            lecteur?.Dispose();
            lecteur = null;
        }

        static void Detruire(Object objet)
        {
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
