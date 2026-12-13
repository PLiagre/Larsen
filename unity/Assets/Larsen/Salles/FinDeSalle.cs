using System;
using UnityEngine;

namespace Larsen
{
    // La fin d'une salle nettoyée : à l'image où son dernier ennemi tombe, le temps du jeu ralentit un instant et la caméra
    // s'approche du héros, puis tout repart. La salle la fabrique en jeu, sur son objet, comme ses repères au bord.
    //   - `Partir` : la salle vient d'être nettoyée par la chute d'un ennemi. Le temps du jeu (`Time.timeScale`) passe au
    //     facteur du ralenti (`ReglagesDeLaSalle.FacteurDuRalenti`, borné) pendant la durée du ralenti (bornée), puis
    //     revient à 1 en ligne droite pendant le retour, compris dans la durée. Rien ne part sans morceau qui joue, ni quand
    //     le temps du jeu n'est pas entier : un autre le tient (une capture qui fige l'image), et ni le temps ni la caméra
    //     ne sont touchés.
    //   - La durée se lit sur l'horloge audio, en échantillons joués du morceau depuis le nettoyage, jamais sur les images
    //     ni sur l'horloge du système : le ralenti ralentit l'image, pas le morceau, ni les temps de combat, ni le jugement
    //     d'un geste. Une lecture qui recule ne le fait pas revenir en arrière.
    //   - La caméra qui suit le héros (`CameraDuHeros`, sur la vue du héros) s'approche : son écart au héros passe en ligne
    //     droite de 1 à l'approche (`ApprocheDeLaCamera`, bornée) pendant un retour, tient, puis revient à 1 pendant le
    //     retour de la fin. Elle est posée avant que `CameraDuHeros` la suive (`Cadrer`, au `LateUpdate`, plus tôt que le
    //     sien) : la caméra lit ce nouvel écart là où on la pose, et le tremblement d'un coup s'y ajoute comme d'habitude.
    //   - `Lever` rend tout de suite le temps entier, si le ralenti le tient encore, et l'écart de la caméra à son prochain
    //     cadrage. Le dash le lève dans l'appel où il part ; la salle le lève quand elle est remise (la relance, « rejouer »,
    //     une autre salle chargée, la halte) et quand le héros franchit sa porte ; il se lève seul à l'image où le combat est
    //     suspendu (la pause, le héros tombé), où le morceau change, et quand le composant s'éteint ou disparaît (le
    //     rechargement de la scène). Toute autre action pressée part à son image sans le lever.
    //   - À l'image du nettoyage, l'intensité du combo du héros retombe à 0 (`ComboDuHeros.Retomber`), même quand le ralenti
    //     ne part pas.
    // Les chiffres viennent des réglages de la salle.
    [DefaultExecutionOrder(-1)]
    public sealed class FinDeSalle : MonoBehaviour
    {
        public ControleDeLaSalle salle;

        // Le combo du héros de la salle, dont l'intensité retombe au nettoyage. Un test le pose ; en jeu, il est cherché une
        // fois parmi les `ComboDuHeros` de la scène dont le `heros` est celui de la salle. Sans lui, rien ne retombe.
        public ComboDuHeros Combo { get; set; }

        bool comboCherche;
        bool enCours;
        // L'échelle du temps du jeu que le ralenti a posée en dernier : un temps qui ne la vaut plus est tenu par un autre.
        float echellePosee = 1;
        float facteur;
        float duree;
        float retour;
        float approche;
        // L'échantillon joué du morceau au nettoyage, le numéro de ce morceau et sa fréquence.
        long depart;
        int morceau;
        int frequence;
        double ecoule;
        CameraDuHeros suiveuse;
        // L'écart de la caméra au héros au nettoyage, hors tremblement.
        Vector3 ecart;
        bool ecartARendre;
        ControleDuHeros herosBranche;

        // Vrai tant que le ralenti court.
        public bool EnCours => enCours;
        // Les secondes réelles passées depuis le nettoyage, lues sur l'horloge audio ; 0 hors du ralenti.
        public double Ecoule => enCours ? ecoule : 0;
        // La part de son écart où la caméra est posée : 1 hors du ralenti.
        public float FacteurDeLaCamera => enCours ? Mathf.Lerp(1f, approche, PartDeLApproche(ecoule)) : 1f;

        // La salle vient d'être nettoyée par la chute d'un ennemi : le ralenti part, si rien ne l'en empêche.
        public void Partir()
        {
            if (enCours || salle == null || salle.reglages == null || salle.heros == null) return;
            var combo = ComboDeLaSalle();
            if (combo != null) combo.Retomber();
            var horloge = salle.horloge;
            if (horloge == null || !horloge.Commence || horloge.Horloge == null) return;
            if (Time.timeScale != 1f) return;
            var reglages = salle.reglages;
            facteur = reglages.FacteurDuRalenti;
            duree = reglages.DureeDuRalenti;
            retour = reglages.DureeDuRetourDuRalenti;
            approche = reglages.ApprocheDeLaCamera;
            if (!(duree > 0)) return;
            depart = horloge.EchantillonsJoues;
            morceau = horloge.NumeroDuMorceau;
            frequence = horloge.Horloge.Frequence;
            ecoule = 0;
            var heros = salle.heros;
            suiveuse = heros.vue != null ? heros.vue.GetComponent<CameraDuHeros>() : null;
            if (suiveuse != null) ecart = EcartDe(suiveuse, heros);
            ecartARendre = false;
            herosBranche = heros;
            herosBranche.UnGesteEstJuge += Geste;
            enCours = true;
            Poser(Echelle(0));
        }

        // Le combo du héros de la salle : celui qu'un test a posé, sinon le premier de la scène dont le héros est celui de la
        // salle, cherché une seule fois.
        ComboDuHeros ComboDeLaSalle()
        {
            if (Combo != null || comboCherche) return Combo;
            comboCherche = true;
            foreach (var candidat in UnityEngine.Object.FindObjectsByType<ComboDuHeros>(FindObjectsSortMode.None))
            {
                if (candidat.heros != salle.heros) continue;
                Combo = candidat;
                break;
            }
            return Combo;
        }

        // Une image : le ralenti suit l'horloge audio, et se lève de lui-même quand il doit.
        public void Avancer()
        {
            if (!enCours) return;
            if (Time.timeScale != echellePosee)
            {
                Lever();
                return;
            }
            var horloge = salle != null ? salle.horloge : null;
            if (horloge == null || !horloge.Commence || horloge.NumeroDuMorceau != morceau || salle.heros == null || salle.heros.CombatSuspendu)
            {
                Lever();
                return;
            }
            ecoule = Math.Max(ecoule, (double)(horloge.EchantillonsJoues - depart) / frequence);
            if (ecoule >= duree)
            {
                Lever();
                return;
            }
            Poser(Echelle(ecoule));
        }

        // Lève le ralenti : le temps du jeu redevient entier s'il tient encore son échelle, et la caméra retrouve son écart
        // au prochain cadrage. Sans ralenti, rien ne change.
        public void Lever()
        {
            if (!enCours) return;
            enCours = false;
            if (Time.timeScale == echellePosee) Time.timeScale = 1f;
            echellePosee = 1f;
            if (herosBranche != null) herosBranche.UnGesteEstJuge -= Geste;
            herosBranche = null;
            ecartARendre = suiveuse != null;
        }

        void LateUpdate() => Cadrer();

        void OnDisable()
        {
            Lever();
            Cadrer();
        }

        void OnDestroy() => Lever();

        // Pose la caméra à son écart du ralenti, ou le lui rend une fois levé : le héros, plus l'écart multiplié par la part
        // de l'approche, plus le tremblement en cours, comme `CameraDuHeros` le lit.
        public void Cadrer()
        {
            if (suiveuse == null || (!enCours && !ecartARendre)) return;
            if (salle == null || salle.heros == null) return;
            var heros = salle.heros;
            var vue = suiveuse.transform;
            var tremble = heros.Tremblement.Decalage;
            vue.position = heros.transform.position + ecart * FacteurDeLaCamera + vue.right * tremble.x + vue.up * tremble.y;
            if (enCours) return;
            ecartARendre = false;
            suiveuse = null;
        }

        void Geste(GesteDuHeros geste)
        {
            if (geste.Action == ActionDuHeros.Dash) Lever();
        }

        void Poser(float echelle)
        {
            Time.timeScale = echelle;
            echellePosee = Time.timeScale;
        }

        // L'échelle du temps du jeu `t` secondes après le nettoyage : le facteur, puis le retour à 1 en ligne droite pendant
        // les `retour` dernières secondes de la durée.
        float Echelle(double t)
        {
            if (t >= duree) return 1f;
            float part = retour > 0 ? Mathf.Clamp01((float)((duree - t) / retour)) : 1f;
            return Mathf.Lerp(1f, facteur, part);
        }

        // La part de l'approche de la caméra `t` secondes après le nettoyage : elle monte de 0 à 1 pendant le premier retour,
        // tient, et redescend à 0 pendant le dernier.
        float PartDeLApproche(double t)
        {
            if (t >= duree) return 0f;
            if (!(retour > 0)) return 1f;
            return Mathf.Clamp01(Mathf.Min((float)(t / retour), (float)((duree - t) / retour)));
        }

        // L'écart que la caméra tient au héros : celui qu'elle a lu, ou, tant qu'elle n'a rien lu, celui de sa position, hors
        // tremblement.
        static Vector3 EcartDe(CameraDuHeros suiveuse, ControleDuHeros heros)
        {
            if (suiveuse.Ecart != Vector3.zero) return suiveuse.Ecart;
            var vue = suiveuse.transform;
            var tremble = heros.Tremblement.Decalage;
            return vue.position - vue.right * tremble.x - vue.up * tremble.y - heros.transform.position;
        }
    }
}
