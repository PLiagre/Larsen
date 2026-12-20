using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Les gestes d'un ennemi : il lit son automate sur l'horloge audio, et pose son corps à chaque image, après que l'image a
    // joué.
    //   - Avec un corps à squelette pour son type (`corps`, et les réglages des modèles `modeles`), tous deux sans faute,
    //     l'automate mène et l'animation suit (`AnimationDeLEnnemi`) : au premier passage, le corps s'instancie sous la
    //     racine, sans collision, ramené à la hauteur du CharacterController, les pieds au bas du corps qui touche, éclairci
    //     comme les réglages des modèles le disent pour son type (`EclaircissementDuCorps`, la pièce tenue exceptée) ; les
    //     formes simples et le modèle du Studio se cachent. À chaque image, l'animation reçoit l'automate, l'horloge du
    //     morceau, et le déplacement horizontal de la racine ; le lecteur (`LecteurDuSquelette`) pose le squelette, et
    //     l'habit ne se pose plus. Un corps fautif est dit au journal, une fois, et l'habit garde ses poses. Un type sans
    //     corps garde son habit sans rien dire.
    //   - Sans corps à squelette, l'habit prend ses poses :
    //       - pendant l'annonce, la pose armée de son type va de rien au début de l'annonce à son plein à l'échantillon de
    //         la frappe, comme sa zone se remplit ; le recul du tir part en entier à l'échantillon du départ. Pendant la
    //         récupération, la pose se détend jusqu'au repos en `tempsDeDetente` temps comptés depuis la frappe ;
    //       - étourdi, il vacille, de la première image où il l'est, en une période de `tempsDuVacillement` temps ;
    //       - tombé ou à terre, il bascule vers le sens du dernier coup qui l'a touché, de la première image où il l'est,
    //         jusqu'à la pleine pose de chute (`chuteDeLEnnemi`) en `tempsDeLaChuteDeLEnnemi` temps, et y reste ; relevé,
    //         il reprend sa pose ;
    //       - attente, approche, ou sans morceau qui joue : il est au repos. Des images qui passent sans que l'horloge
    //         bouge ne changent pas sa pose.
    //   - Le corps ne fait que suivre : son CharacterController, sa zone et sa portée restent les siens, et le combat est le
    //     même avec et sans squelette.
    // Il ne pose rien que le jeu lancé, ou quand un test l'actualise. Tous les chiffres viennent de `reglages` (ceux du jeu
    // si vide), de `modeles` et du calage du corps ; un type sans gestes reste au repos.
    [DisallowMultipleComponent]
    public sealed class GestesDeLEnnemi : MonoBehaviour
    {
        public const string NOM_DU_CORPS = "Corps de l'ennemi";
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        [Tooltip("les réglages des corps ; ceux du jeu si vide")]
        public ReglagesDesCorps reglages;
        [Tooltip("les corps à squelette des types d'ennemis ; sans corps pour son type, ou s'il est fautif, l'habit joue ses poses")]
        public CorpsDesEnnemis corps;
        [Tooltip("les réglages des modèles : les fondus des ennemis sur leur squelette")]
        public ReglagesDesModeles modeles;

        ControleDeLEnnemi ennemi;
        HabitDuCorps habit;
        // L'instant du morceau où l'étourdissement en cours a été vu pour la première fois ; négatif hors de lui.
        double debutDuVacillement = -1;
        // L'instant du morceau où sa chute (tombé ou à terre) a été vue pour la première fois ; négatif hors d'elle.
        double debutDeLaChute = -1;

        // Le corps jugé, et s'il mène le squelette ; le corps posé, son lecteur, son animation, et la place de chaque os à la
        // première image du repos, dans le repère du corps posé.
        CorpsDesEnnemis corpsJuges;
        ReglagesDesModeles modelesJuges;
        string typeJuge;
        bool juge;
        bool squelette;
        CorpsDesEnnemis.CorpsDUnType corpsDuType;
        GameObject corpsPose;
        LecteurDuSquelette lecteur;
        AnimationDeLEnnemi animationDuCorps;
        Transform[] os;
        Vector3[] osAuRepos;
        Vector3 dernierePosition;

        // Le nombre de corps à squelette posés depuis le lancement, tous ennemis confondus : une mesure ou un test en lit la
        // différence entre deux instants.
        public static long CorpsPoses { get; private set; }

        public ControleDeLEnnemi Ennemi => ennemi != null ? ennemi : (ennemi = GetComponent<ControleDeLEnnemi>());
        public ReglagesDesCorps Reglages => reglages != null ? reglages : (reglages = ReglagesDesCorps.Livres());
        public HabitDuCorps Habit => habit ?? (habit = Ennemi != null ? new HabitDuCorps(transform, Ennemi.CorpsDeLEnnemi) : null);
        public PoseDuCorps Pose => Habit != null ? Habit.Pose : PoseDuCorps.Repos;
        // La part de l'annonce : de 0 au début à 1 à la frappe, puis la détente ; 0 hors de l'annonce et de la détente. Elle
        // se lit pareil avec et sans squelette.
        public float Part { get; private set; }
        // Ce que la pose déplace : le plus grand déplacement d'une partie de l'habit depuis son repos ; avec un squelette,
        // celui d'un os depuis sa place à la première image du repos, dans le repère du corps.
        public float Ecart => squelette && os != null ? EcartDesOs() : Habit != null ? PoseDuCorps.Ecart(Pose, Habit.Hauteur, Habit.Rayon) : 0;
        public float Debord => squelette ? 0 : Habit != null ? Habit.Debord : 0;

        // Vrai si le corps à squelette de son type mène : il est là avec les réglages des modèles, tous deux sans faute.
        public bool MeneUnSquelette
        {
            get
            {
                Juger();
                return squelette;
            }
        }
        // L'animation du squelette, son lecteur, le corps posé et son animateur ; nuls tant que le squelette n'a pas été posé.
        public AnimationDeLEnnemi Animation => animationDuCorps;
        public LecteurDuSquelette Lecteur => lecteur;
        public GameObject CorpsPose => corpsPose;
        public Animator Animateur => lecteur != null ? lecteur.Animateur : null;
        // Le corps du type qui mène, nul sans squelette.
        public CorpsDesEnnemis.CorpsDUnType CorpsDuType => MeneUnSquelette ? corpsDuType : null;

        void LateUpdate() => Actualiser(Time.deltaTime);

        void OnDestroy() => Liberer();

        // Détruit le graphe du lecteur : un composant détruit hors du jeu n'appelle pas `OnDestroy`, un test le rend à la
        // main.
        public void Liberer()
        {
            lecteur?.Dispose();
            lecteur = null;
        }

        // Pose tout de suite le corps à squelette de son type, s'il en mène un et ne l'a pas encore posé, sans le faire jouer :
        // une salle prépare ainsi ses ennemis avant le combat. Vrai si le corps est posé.
        public bool PreparerLeCorps()
        {
            var e = Ennemi;
            if (e == null || e.reglages == null || !MeneUnSquelette) return false;
            if (lecteur == null) PoserLeCorps(e, null, 0);
            return corpsPose != null;
        }

        // Le corps oublie d'où venait sa racine : l'ennemi qui entre depuis la réserve ne marche pas, à sa première image, de
        // la réserve à son entrée.
        public void OublierLeDeplacement() => dernierePosition = transform.position;

        // Une image : le corps prend la pose que l'automate tient à l'échantillon que l'horloge dit joué. `dt` n'y change
        // rien : le temps des ennemis se lit sur l'horloge audio.
        public void Actualiser(float dt)
        {
            var e = Ennemi;
            if (e == null || e.reglages == null) return;
            var morceau = e.horloge;
            var horloge = morceau != null && morceau.Commence ? morceau.Horloge : null;
            long echantillons = horloge != null ? morceau.EchantillonsJoues : 0;
            Part = LaPartDeLAnnonce(e, horloge, echantillons);
            if (MeneUnSquelette)
            {
                ActualiserLeSquelette(e, horloge, echantillons);
                return;
            }
            var corpsDesPoses = Reglages;
            if (Habit == null) return;
            var pose = PoseDuCorps.Repos;
            if (corpsDesPoses != null && horloge != null && corpsDesPoses.Trouver(e.reglages.type, out var gestes))
            {
                double instant = horloge.Instant(echantillons);
                var automate = e.Automate;
                var etat = automate.Etat;
                bool aTerre = etat == EtatDeLEnnemi.Tombe || etat == EtatDeLEnnemi.ATerre;
                if (etat != EtatDeLEnnemi.Etourdi) debutDuVacillement = -1;
                if (!aTerre) debutDeLaChute = -1;
                if (aTerre)
                {
                    if (debutDeLaChute < 0) debutDeLaChute = instant;
                    double duree = PoseDuCorps.DureeDesTemps(horloge.Carte, horloge.TempsEnCours(echantillons), corpsDesPoses.tempsDeLaChuteDeLEnnemi);
                    float part = duree > 0 ? (float)System.Math.Min(1, (instant - debutDeLaChute) / duree) : 1;
                    pose = PoseDuCorps.ChuteVers(corpsDesPoses.chuteDeLEnnemi, SensDuCoup(e), part);
                }
                else if (etat == EtatDeLEnnemi.Annonce || etat == EtatDeLEnnemi.Recuperation)
                {
                    var attaque = automate.Attaque;
                    double detente = PoseDuCorps.DureeDesTemps(horloge.Carte, attaque.Frappe, gestes.tempsDeDetente);
                    pose = PoseDuCorps.DeLAnnonce(attaque, instant, gestes, detente);
                }
                else if (etat == EtatDeLEnnemi.Etourdi)
                {
                    if (debutDuVacillement < 0) debutDuVacillement = instant;
                    double periode = PoseDuCorps.DureeDesTemps(horloge.Carte, horloge.TempsEnCours(echantillons), gestes.tempsDuVacillement);
                    pose = PoseDuCorps.Vaciller(gestes.vacillement, instant - debutDuVacillement, periode);
                }
            }
            else
            {
                debutDuVacillement = -1;
                debutDeLaChute = -1;
            }
            Habit.Poser(pose, corpsDesPoses);
        }

        // La part de l'annonce à l'échantillon joué : de 0 au début à 1 à la frappe, puis la détente en `tempsDeDetente`
        // temps ; 0 hors de l'annonce et de la récupération, sans morceau qui joue, ou pour un type sans gestes.
        float LaPartDeLAnnonce(ControleDeLEnnemi e, Horloge horloge, long echantillons)
        {
            var etat = e.Automate.Etat;
            if (horloge == null || (etat != EtatDeLEnnemi.Annonce && etat != EtatDeLEnnemi.Recuperation)) return 0;
            var corpsDesPoses = Reglages;
            if (corpsDesPoses == null || !corpsDesPoses.Trouver(e.reglages.type, out var gestes)) return 0;
            var attaque = e.Automate.Attaque;
            double detente = PoseDuCorps.DureeDesTemps(horloge.Carte, attaque.Frappe, gestes.tempsDeDetente);
            return PoseDuCorps.PartDeLAnnonce(attaque, horloge.Instant(echantillons), detente);
        }

        // Juge le corps de son type quand le corps, les réglages ou le type changent : il mène s'il est là avec les
        // réglages des modèles, tous deux sans faute. Un corps fautif est dit au journal.
        void Juger()
        {
            var e = Ennemi;
            string type = e != null && e.reglages != null ? e.reglages.type : null;
            if (juge && corpsJuges == corps && modelesJuges == modeles && typeJuge == type) return;
            juge = true;
            corpsJuges = corps;
            modelesJuges = modeles;
            typeJuge = type;
            squelette = false;
            corpsDuType = corps != null ? corps.Trouver(type) : null;
            if (corpsDuType == null) return;
            var fautes = new List<string>(corpsDuType.Fautes());
            if (modeles == null) fautes.Add("aucun réglage des modèles : les fondus ne sont pas dits");
            else fautes.AddRange(modeles.Fautes());
            if (fautes.Count > 0)
            {
                Debug.LogWarning("ENNEMI : le corps « " + corpsDuType.nom + " » du type « " + type + " » ne joue pas, l'habit garde ses poses :\n" + string.Join("\n", fautes));
                return;
            }
            squelette = true;
        }

        void ActualiserLeSquelette(ControleDeLEnnemi e, Horloge horloge, long echantillons)
        {
            if (lecteur == null) PoserLeCorps(e, horloge, echantillons);
            var ici = transform.position;
            var deplacement = ici - dernierePosition;
            deplacement.y = 0;
            dernierePosition = ici;
            animationDuCorps.Avancer(e.Automate, horloge, echantillons, deplacement.magnitude);
            lecteur.Poser(animationDuCorps);
        }

        // Le corps s'instancie sous la racine, sans collision, ramené à la hauteur du CharacterController, le bas de son
        // corps aux pieds du corps qui touche. Les formes simples et le modèle du Studio se cachent ; un ennemi caché (son
        // corps tombé retiré, ou sa marque seule au sol) garde son corps caché.
        void PoserLeCorps(ControleDeLEnnemi e, Horloge horloge, long echantillons)
        {
            CorpsPoses++;
            for (int i = 0; i < transform.childCount; i++)
            {
                var enfant = transform.GetChild(i);
                if (enfant.name.StartsWith(HabitDuCorps.PREFIXE_SILHOUETTE) || enfant.name == HabilleurStudio.NOM_MODELE) enfant.gameObject.SetActive(false);
            }
            var ancien = transform.Find(NOM_DU_CORPS);
            if (ancien != null) Detruire(ancien.gameObject);

            corpsPose = Instantiate(corpsDuType.corps);
            corpsPose.name = NOM_DU_CORPS;
            foreach (var collision in corpsPose.GetComponentsInChildren<Collider>(true))
            {
                collision.enabled = false;
                Detruire(collision);
            }
            var t = corpsPose.transform;
            t.position = Vector3.zero;
            t.rotation = Quaternion.identity;
            t.localScale = Vector3.one;
            float facteur = 1;
            float bas = 0;
            var controleur = e.CorpsDeLEnnemi;
            if (HabilleurStudio.Bornes(corpsPose, out var bornes) && bornes.size.y > 0 && controleur != null)
            {
                facteur = controleur.height / bornes.size.y;
                bas = bornes.min.y;
            }
            var pieds = controleur != null ? controleur.center - Vector3.up * (controleur.height * MOITIE) : Vector3.zero;
            t.SetParent(transform, false);
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one * facteur;
            t.localPosition = pieds - Vector3.up * (bas * facteur);
            // Les rendus du corps, hors de ce que porte sa main droite, reçoivent l'éclaircissement de son type (sa part et son
            // ton, par un bloc de propriétés) : une arme du modèle ou la pièce posée garde son ton, et l'éclair du coup reçu se
            // peint par-dessus.
            var duType = modeles != null ? modeles.DuType(e.reglages.type) : null;
            if (duType != null) EclaircissementDuCorps.Poser(corpsPose, duType.partDEclaircissement, duType.tonDEclaircissement, EclaircissementDuCorps.RendusDuCorps(corpsPose));
            // Un corps qui ne tient rien reçoit la pièce de son type dans la main droite, à la taille du corps déjà ramené :
            // elle suit la main, ne touche rien, et se cache ou reçoit l'éclair du coup reçu comme les autres rendus.
            if (corpsDuType.arme != null && duType != null) ArmeTenue.Tenir(corpsPose, corpsDuType.arme, duType.Tenue);
            // Les bornes des rendus suivent la pose : un corps couché ou projeté n'est pas retranché de l'image sur les bornes
            // de sa pose de liaison.
            // Un ennemi dont la marque seule se voit encore garde son corps caché, lui aussi.
            bool cache = (e.Automate.Etat == EtatDeLEnnemi.Tombe && !e.Automate.CorpsATerre(horloge != null ? horloge.Instant(echantillons) : double.PositiveInfinity))
                || e.Automate.EnMarque;
            foreach (var rendu in corpsPose.GetComponentsInChildren<Renderer>(true))
            {
                if (rendu is SkinnedMeshRenderer peau) peau.updateWhenOffscreen = true;
                if (cache) rendu.enabled = false;
            }

            var animateur = corpsPose.GetComponent<Animator>();
            NoterLeRepos(animateur);
            lecteur = new LecteurDuSquelette(animateur, corpsDuType.Animations());
            float detente = Reglages != null && Reglages.Trouver(e.reglages.type, out var gestes) ? gestes.tempsDeDetente : 0;
            animationDuCorps = new AnimationDeLEnnemi(modeles, corpsDuType, detente);
            dernierePosition = transform.position;
        }

        // La place de chaque os humain à la première image du repos, dans le repère du corps posé : ce dont l'écart se mesure.
        void NoterLeRepos(Animator animateur)
        {
            var liste = new List<Transform>();
            for (var unOs = HumanBodyBones.Hips; unOs < HumanBodyBones.LastBone; unOs++)
            {
                var b = animateur.GetBoneTransform(unOs);
                if (b != null) liste.Add(b);
            }
            os = liste.ToArray();
            osAuRepos = new Vector3[os.Length];
            var repos = corpsDuType.Animation(AnimationDeLEnnemi.REPOS);
            if (repos == null) return;
            using (var lecture = new LecteurDuModele(animateur, repos, true))
            {
                lecture.Poser(0);
                for (int i = 0; i < os.Length; i++) osAuRepos[i] = corpsPose.transform.InverseTransformPoint(os[i].position);
            }
        }

        // Le plus grand déplacement d'un os depuis sa place à la première image du repos, en mètres du monde.
        float EcartDesOs()
        {
            float plus = 0;
            var racine = corpsPose.transform;
            float echelle = racine.lossyScale.y;
            for (int i = 0; i < os.Length; i++)
                plus = Mathf.Max(plus, Vector3.Distance(racine.InverseTransformPoint(os[i].position), osAuRepos[i]) * echelle);
            return plus;
        }

        // Le sens du dernier coup qui l'a touché, dans le repère de son corps (x à sa droite, y devant lui) ; nul sans coup.
        Vector2 SensDuCoup(ControleDeLEnnemi e)
        {
            var sens = e.DernierSens;
            if (sens == Vector2.zero) return Vector2.zero;
            var local = transform.InverseTransformDirection(new Vector3(sens.x, 0, sens.y));
            return new Vector2(local.x, local.z);
        }

        static void Detruire(Object objet)
        {
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
