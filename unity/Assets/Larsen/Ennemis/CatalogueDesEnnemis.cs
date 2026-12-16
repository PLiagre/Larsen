using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Les types d'ennemis que le jeu connaît, et de quoi en fabriquer un : les réglages de chaque type, la matière de
    // leur corps, et la matière du danger de leurs zones. Une salle demande ses ennemis par leur nom (`type`).
    //   - `Fabriquer` pose un ennemi neuf : son corps (un CharacterController aux mesures du type), sa silhouette faite
    //     des formes simples de ses réglages, son contrôle relié au héros et au morceau, et sa zone du danger, posée à
    //     part au sol, qui part avec lui. Il attend à sa place comme tout ennemi : à qui le pose de l'éveiller.
    //   - `Preparer` en fabrique un d'avance, son corps à squelette posé et le disque de sa marque fait, et le met en réserve,
    //     éteint : il entre plus tard sans que rien ne soit fabriqué à son entrée.
    //   - Les parties de la silhouette n'ont pas de collision : seul le corps arrête et se touche.
    //   - Chaque ennemi et le boss portent leurs gestes (`GestesDeLEnnemi`, `GestesDuBoss`), lus à l'horloge audio, sans
    //     jamais bouger le corps. Un ennemi reçoit les corps à squelette (`corpsDesEnnemis`) et les réglages des modèles :
    //     le type qui a un corps le mène, les autres posent leur habit.
    //   - `Fautes` dit ce qui manque au catalogue : un type sans nom, deux types du même nom, un motif faux, un corps sans
    //     mesure, une silhouette vide, une matière absente, un boss absent ou incomplet, une sortie de la neige incomplète
    //     ou sans la matière de sa marque, une marque à la matière du danger, une approche à plusieurs incomplète.
    //   - Un ennemi fabriqué reçoit la matière de la marque (`matiereDeLaMarque`), froide : celle de sa sortie de la neige.
    //   - Les boss sont des types du catalogue, à part des autres : le premier (`boss`), puis un par lieu de plus
    //     (`autresBoss`). Une salle ne les demande jamais, et `Noms` ne les dit pas. Aucun type n'est porté deux fois, ni
    //     par un ennemi, ni par un autre boss. `FabriquerLeBoss` pose le corps et la silhouette d'un boss, à la matière du
    //     corps ; le contrôle du boss fait le reste.
    [CreateAssetMenu(menuName = "Larsen/Catalogue des ennemis", fileName = "CatalogueDesEnnemis")]
    public sealed class CatalogueDesEnnemis : ScriptableObject
    {
        [Tooltip("les réglages de chaque type d'ennemi, dans l'ordre où le jeu les présente")]
        public ReglagesDeLEnnemi[] types;
        [Tooltip("les réglages du boss : un type à part, qu'aucune salle ne demande")]
        public ReglagesDuBoss boss;
        [Tooltip("les réglages des boss des autres lieux, un par lieu : des types à part, qu'aucune salle ne demande")]
        public ReglagesDuBoss[] autresBoss;
        [Tooltip("la matière du corps de tous les ennemis : froide, jamais celle du danger")]
        public Material matiereDuCorps;
        [Tooltip("la matière du danger : la seule couleur des attaques ennemies")]
        public Material matiereDuDanger;
        [Tooltip("la matière de la marque au sol d'un ennemi qui sort de la neige : froide, jamais celle du danger")]
        public Material matiereDeLaMarque;
        [Tooltip("les corps à squelette des types qui en mènent un ; un type sans corps garde son habit")]
        public CorpsDesEnnemis corpsDesEnnemis;
        [Tooltip("les réglages des modèles : les fondus des ennemis sur leur squelette")]
        public ReglagesDesModeles modeles;

        // Les noms des types, dans l'ordre du catalogue.
        public List<string> Noms()
        {
            var noms = new List<string>();
            foreach (var reglages in types ?? Array.Empty<ReglagesDeLEnnemi>())
                if (reglages != null) noms.Add(reglages.type);
            return noms;
        }

        // Les réglages du type `nom` ; nul si le catalogue ne le connaît pas.
        public ReglagesDeLEnnemi Trouver(string nom)
        {
            foreach (var reglages in types ?? Array.Empty<ReglagesDeLEnnemi>())
                if (reglages != null && reglages.type == nom) return reglages;
            return null;
        }

        // Tous les boss du catalogue : le premier, puis ceux des autres lieux, dans l'ordre ; les absents sont sautés.
        public List<ReglagesDuBoss> TousLesBoss()
        {
            var tous = new List<ReglagesDuBoss>();
            if (boss != null) tous.Add(boss);
            foreach (var autre in autresBoss ?? Array.Empty<ReglagesDuBoss>())
                if (autre != null) tous.Add(autre);
            return tous;
        }

        // Les réglages du boss de type `type` ; nuls si le catalogue n'en a pas.
        public ReglagesDuBoss TrouverLeBoss(string type)
        {
            if (string.IsNullOrEmpty(type)) return null;
            foreach (var b in TousLesBoss())
                if (b.type == type) return b;
            return null;
        }

        // Ce qui manque au catalogue pour fabriquer chacun de ses types ; vide s'il est complet.
        public List<string> Fautes()
        {
            var fautes = new List<string>();
            if (matiereDuCorps == null) fautes.Add("la matière du corps manque");
            if (matiereDuDanger == null) fautes.Add("la matière du danger manque");
            if (boss == null) fautes.Add("le boss manque");
            var autres = autresBoss ?? Array.Empty<ReglagesDuBoss>();
            for (int i = 0; i < autres.Length; i++)
                if (autres[i] == null) fautes.Add("le boss d'un autre lieu de rang " + i + " n'a pas de réglages");
            var typesDesBoss = new HashSet<string>();
            foreach (var b in TousLesBoss())
            {
                foreach (var faute in b.Fautes()) fautes.Add((b == boss ? "" : b.type + " : ") + faute);
                if (types != null && Array.Exists(types, r => r != null && r.type == b.type)) fautes.Add("le boss porte le nom du type « " + b.type + " »");
                if (!string.IsNullOrEmpty(b.type) && !typesDesBoss.Add(b.type)) fautes.Add("deux boss s'appellent « " + b.type + " »");
            }
            if (types == null || types.Length == 0)
            {
                fautes.Add("le catalogue n'a aucun type d'ennemi");
                return fautes;
            }
            var vus = new HashSet<string>();
            for (int i = 0; i < types.Length; i++)
            {
                var r = types[i];
                if (r == null)
                {
                    fautes.Add("le type " + i + " n'a pas de réglages");
                    continue;
                }
                string nom = string.IsNullOrEmpty(r.type) ? "(sans nom, rang " + i + ")" : r.type;
                if (string.IsNullOrEmpty(r.type)) fautes.Add("le type de rang " + i + " n'a pas de nom");
                else if (!vus.Add(r.type)) fautes.Add("deux types s'appellent « " + r.type + " »");
                if (string.IsNullOrEmpty(r.nomALEcran)) fautes.Add("le type " + nom + " n'a pas de nom à l'écran");
                string motif = MotifDeLEnnemi.Faute(r.periodeDuMotif, r.tempsDuMotif);
                if (motif != null) fautes.Add(nom + " : " + motif);
                if (r.tempsDAnnonce < 1) fautes.Add(nom + " : son annonce dure moins d'un temps");
                if (!(r.rayonDuCorps > 0) || r.hauteurDuCorps < r.rayonDuCorps + r.rayonDuCorps) fautes.Add(nom + " : son corps n'a pas de mesures (un rayon, et une hauteur d'au moins deux rayons)");
                if (r.silhouette == null || r.silhouette.Length == 0) fautes.Add(nom + " : sa silhouette est vide");
                bool disque = r.formeDeLaZone == FormeDeLaZone.Disque;
                if (disque && !(r.rayonDeLaZone > 0)) fautes.Add(nom + " : sa zone en disque n'a pas de rayon");
                if (!disque && (!(r.longueurDeLaZone > 0) || !(r.largeurDeLaZone > 0))) fautes.Add(nom + " : sa zone en couloir n'a pas de longueur ou de largeur");
                if ((r.ecartAutourDuHeros > 0 || r.annoncesEnsemble > 0 || r.vitesseEnTournant > 0)
                    && (!(r.ecartAutourDuHeros > 0) || r.annoncesEnsemble < 1 || !(r.vitesseEnTournant > 0)))
                    fautes.Add(nom + " : il va à plusieurs sans son écart autour du héros, ses annonces ensemble et sa vitesse en tournant");
                if (r.tempsDeLaMarque > 0 || r.tempsDeLaSortie > 0)
                {
                    if (r.tempsDeLaMarque < 1 || r.tempsDeLaSortie < 1 || !(r.rayonDeLaMarque > 0)) fautes.Add(nom + " : sa sortie de la neige n'a pas sa marque, sa sortie et le rayon de sa marque");
                    if (matiereDeLaMarque == null) fautes.Add(nom + " : il sort de la neige et la matière de la marque manque");
                }
            }
            if (matiereDeLaMarque != null && matiereDeLaMarque == matiereDuDanger) fautes.Add("la matière de la marque est celle du danger");
            return fautes;
        }

        // Fabrique un ennemi du type `nom`, les pieds en `auSol`, tourné vers `regard` (dans le plan du sol ; devant lui si
        // nul), qui vise `heros` et frappe sur `horloge`. Un type inconnu est une erreur : une salle ne demande que ce que
        // le catalogue connaît.
        public ControleDeLEnnemi Fabriquer(string nom, Vector3 auSol, ControleDuHeros heros, HorlogeDuMorceau horloge, Vector3 regard = default, Transform parent = null)
        {
            var reglages = Trouver(nom);
            if (reglages == null) throw new InvalidOperationException("CATALOGUE DES ENNEMIS : le type « " + nom + " » est inconnu ; le catalogue connaît " + string.Join(", ", Noms()));
            return Fabriquer(reglages, auSol, heros, horloge, regard, parent);
        }

        // Le nombre d'ennemis fabriqués depuis le lancement, tous catalogues confondus : une mesure ou un test en lit la
        // différence entre deux instants.
        public static long EnnemisFabriques { get; private set; }

        public ControleDeLEnnemi Fabriquer(ReglagesDeLEnnemi reglages, Vector3 auSol, ControleDuHeros heros, HorlogeDuMorceau horloge, Vector3 regard = default, Transform parent = null)
        {
            if (reglages == null) throw new ArgumentNullException(nameof(reglages));
            EnnemisFabriques++;
            var objet = new GameObject("Ennemi " + reglages.type);
            objet.transform.SetParent(parent, false);
            regard.y = 0;
            if (regard != Vector3.zero) objet.transform.rotation = Quaternion.LookRotation(regard, Vector3.up);

            var corps = objet.AddComponent<CharacterController>();
            corps.radius = reglages.rayonDuCorps;
            corps.height = reglages.hauteurDuCorps;
            corps.center = Vector3.zero;

            foreach (var partie in reglages.silhouette ?? Array.Empty<PartieDeSilhouette>())
                PoserUnePartie(objet.transform, partie);

            var controle = objet.AddComponent<ControleDeLEnnemi>();
            controle.reglages = reglages;
            controle.matiereDeLaMarque = matiereDeLaMarque;
            var gestes = objet.AddComponent<GestesDeLEnnemi>();
            gestes.corps = corpsDesEnnemis;
            gestes.modeles = modeles;
            controle.heros = heros;
            controle.horloge = horloge;
            // Le milieu du corps est à mi-hauteur au-dessus du sol.
            controle.Poser(auSol + Vector3.up * (reglages.hauteurDuCorps * MOITIE));

            // La zone s'éveille une fois reliée : éteinte le temps de lui donner son ennemi et sa matière, elle ne se
            // désactive pas d'elle-même en les cherchant trop tôt.
            var plan = new GameObject("Zone du danger " + reglages.type);
            plan.SetActive(false);
            plan.transform.SetParent(parent, false);
            plan.transform.position = new Vector3(0, auSol.y, 0);
            var zone = plan.AddComponent<ZoneDuDanger>();
            zone.ennemi = controle;
            zone.matiere = matiereDuDanger;
            plan.SetActive(true);
            controle.Zone = zone;
            return controle;
        }

        // Prépare un ennemi du type `nom` pour plus tard : fabriqué à `auSol` sous `parent`, son corps à squelette posé et le
        // disque de sa marque fait, puis mis en réserve, éteint avec sa zone (`ControleDeLEnnemi.Reserver`). Il entrera par
        // `ControleDeLEnnemi.Entrer` sans rien fabriquer. Un type inconnu est une erreur, comme pour `Fabriquer`.
        public ControleDeLEnnemi Preparer(string nom, Vector3 auSol, ControleDuHeros heros, HorlogeDuMorceau horloge, Transform parent = null)
        {
            var ennemi = Fabriquer(nom, auSol, heros, horloge, default, parent);
            var gestes = ennemi.GetComponent<GestesDeLEnnemi>();
            if (gestes != null) gestes.PreparerLeCorps();
            ennemi.Reserver();
            return ennemi;
        }

        // Fabrique le corps du boss de réglages `reglages`, les pieds en `auSol`, tourné vers `regard` (dans le plan du sol ;
        // devant lui si nul) : un CharacterController à ses mesures, et sa silhouette faite des formes simples de ses
        // réglages, à la matière du corps, sans collision. Il ne marche ni ne frappe : le contrôle du boss le mène.
        public CorpsDuBoss FabriquerLeBoss(ReglagesDuBoss reglages, Vector3 auSol, Vector3 regard = default, Transform parent = null)
        {
            if (reglages == null) throw new ArgumentNullException(nameof(reglages));
            var objet = new GameObject("Boss " + reglages.type);
            objet.transform.SetParent(parent, false);
            regard.y = 0;
            if (regard != Vector3.zero) objet.transform.rotation = Quaternion.LookRotation(regard, Vector3.up);

            var controleur = objet.AddComponent<CharacterController>();
            controleur.radius = reglages.rayonDuCorps;
            controleur.height = reglages.hauteurDuCorps;
            controleur.center = Vector3.zero;

            foreach (var partie in reglages.silhouette ?? Array.Empty<PartieDeSilhouette>())
                PoserUnePartie(objet.transform, partie);

            var corps = objet.AddComponent<CorpsDuBoss>();
            corps.reglages = reglages;
            objet.AddComponent<GestesDuBoss>();
            // Le milieu du corps est à mi-hauteur au-dessus du sol.
            corps.Poser(auSol + Vector3.up * (reglages.hauteurDuCorps * MOITIE));
            return corps;
        }

        // Le boss du catalogue, fabriqué ; un catalogue sans boss est une erreur.
        public CorpsDuBoss FabriquerLeBoss(Vector3 auSol, Vector3 regard = default, Transform parent = null)
        {
            if (boss == null) throw new InvalidOperationException("CATALOGUE DES ENNEMIS : le catalogue n'a pas de boss");
            return FabriquerLeBoss(boss, auSol, regard, parent);
        }

        // La moitié : d'une hauteur à sa mi-hauteur.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        // Une forme simple, enfant du corps, à la matière du corps et sans collision.
        void PoserUnePartie(Transform corps, PartieDeSilhouette partie)
        {
            var forme = GameObject.CreatePrimitive(partie.forme);
            forme.name = "Silhouette " + partie.forme;
            var collision = forme.GetComponent<Collider>();
            if (collision != null)
            {
                collision.enabled = false;
                if (Application.isPlaying) Destroy(collision);
                else DestroyImmediate(collision);
            }
            forme.transform.SetParent(corps, false);
            forme.transform.localPosition = partie.position;
            forme.transform.localRotation = Quaternion.Euler(partie.rotation);
            forme.transform.localScale = partie.taille;
            var rendu = forme.GetComponent<Renderer>();
            if (rendu != null && matiereDuCorps != null) rendu.sharedMaterial = matiereDuCorps;
        }
    }
}
