using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.Rendering;

namespace Larsen
{
    // Les effets du héros, dessinés à plat sous lui : la trace de l'attaque, l'éventail de la spéciale, l'onde de l'ultime
    // et la traînée du dash.
    //   - La trace est la part de disque que l'attaque va toucher, devant le héros, à la portée et au demi-angle de l'arme
    //     figée à la pression (`AttaqueEnCours`) : un éventail court sans arme, un trait fin et long à l'estoc, un large
    //     éventail à la masse. Elle s'ouvre pendant l'élan, du héros jusqu'à la portée, reste entière pendant le coup, et
    //     s'éteint à la récupération ou quand le coup est coupé. Son maillage se refait quand la portée ou le demi-angle
    //     changent.
    //   - L'éventail est la part de disque que la spéciale va toucher, devant le héros. Il s'ouvre pendant l'élan, du
    //     héros jusqu'à la portée, et reste entier pendant le coup : l'élan se lit.
    //   - L'onde est le bord du disque que l'ultime va toucher, autour du héros : un anneau large de `epaisseurDeLOnde`,
    //     qui grandit pendant l'élan jusqu'à son rayon et y reste pendant le coup.
    //   - La traînée est une bande plate de `largeurDeLaTraineeDuDash`, du point d'où le dash est parti jusqu'au héros
    //     pendant le dash, puis jusqu'où il s'est arrêté (`ControleDuHeros.DepartDuDash`, `FinDuDash`), y compris quand
    //     une attaque coupe le dash. Pleine pendant le dash, elle s'éteint en `dureeDeLaTraineeDuDash` après sa fin
    //     (`DepuisLaFinDuDash`, en temps de l'image). Elle a son propre rendu et sa propre teinte : ni `Opacite`, ni
    //     `TraceVisible`, `EventailVisible` ou `OndeVisible` ne la comptent.
    //   - Ils sont plafonnés : aucun ne se dessine au-delà de `tailleMaximaleDesEffets` (la longueur de la traînée est
    //     celle du dash, que le cœur borne), aucun n'est plus opaque que `opaciteMaximaleDesEffets`. Leur couleur est
    //     froide, jamais celle du danger.
    //   - Ils ne masquent jamais une attaque ennemie : dessinés à `hauteurDesEffets`, plus bas que les zones du danger,
    //     avec une matière qui passe avant la leur.
    // Ils lisent l'automate du héros (son état, le temps passé dedans) et ce que le contrôle retient du dash, jamais
    // l'horloge ni les entrées. Leurs maillages sont fabriqués une fois et détruits avec eux. Tous les chiffres viennent
    // des réglages du héros.
    public sealed class EffetsDuHeros : MonoBehaviour
    {
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");

        public ControleDuHeros heros;
        [Tooltip("la matière des effets du héros : transparente, froide, dessinée avant celle du danger")]
        public Material matiere;

        Mesh maillageDeLEventail;
        Mesh maillageDeLOnde;
        Mesh maillageDeLaTrace;
        Mesh maillageDeLaTrainee;
        MeshRenderer renduDeLEventail;
        MeshRenderer renduDeLOnde;
        MeshRenderer renduDeLaTrace;
        MeshRenderer renduDeLaTrainee;
        // La portée et le demi-angle de l'attaque dont la trace a son maillage.
        float porteeDeLaTrace;
        float angleDeLaTrace;
        MaterialPropertyBlock teinte;
        MaterialPropertyBlock teinteDeLaTrainee;

        public bool TraceVisible { get; private set; }
        public bool EventailVisible { get; private set; }
        public bool OndeVisible { get; private set; }
        // Le rayon dessiné de la trace, de l'éventail et de l'onde, en mètres ; 0 quand ils sont cachés.
        public float RayonDeLaTrace { get; private set; }
        public float RayonDeLEventail { get; private set; }
        public float RayonDeLOnde { get; private set; }
        // L'opacité des effets dessinés ; 0 quand ils sont cachés.
        public float Opacite { get; private set; }
        // La traînée du dash : visible pendant le dash et `dureeDeLaTraineeDuDash` après sa fin ; son opacité (0 quand elle
        // est cachée) est celle des effets, réduite jusqu'à 0 le long de son extinction ; sa longueur, en mètres, va du
        // départ du dash au héros ou à où il s'est arrêté.
        public bool TraineeVisible { get; private set; }
        public float OpaciteDeLaTrainee { get; private set; }
        public float LongueurDeLaTrainee { get; private set; }
        public MeshRenderer RenduDeLaTrainee => renduDeLaTrainee;
        public Mesh MaillageDeLaTrainee => maillageDeLaTrainee;
        public MeshRenderer RenduDeLaTrace => renduDeLaTrace;
        public MeshRenderer RenduDeLEventail => renduDeLEventail;
        public MeshRenderer RenduDeLOnde => renduDeLOnde;
        public Mesh MaillageDeLaTrace => maillageDeLaTrace;
        public Mesh MaillageDeLEventail => maillageDeLEventail;
        public Mesh MaillageDeLOnde => maillageDeLOnde;

        bool Pret => heros != null && heros.reglages != null && matiere != null;

        void Awake()
        {
            if (Pret) return;
            Debug.LogError("EFFETS DU HÉROS : il manque le héros, ses réglages ou la matière sur " + name);
            enabled = false;
        }

        void OnDestroy()
        {
            Detruire(maillageDeLEventail);
            maillageDeLEventail = null;
            Detruire(maillageDeLOnde);
            maillageDeLOnde = null;
            Detruire(maillageDeLaTrace);
            maillageDeLaTrace = null;
            Detruire(maillageDeLaTrainee);
            maillageDeLaTrainee = null;
        }

        // Après le héros, qui a fait avancer son automate dans son `Update`.
        void LateUpdate() => Actualiser();

        // Le rayon qu'un effet dessine pour un coup qui porte à `portee` : jamais au-delà du plafond.
        public static float RayonDessine(float portee, ReglagesDuHeros r) => Mathf.Min(portee, r.tailleMaximaleDesEffets);

        // L'opacité qu'un effet prend : celle de sa couleur, jamais au-delà du plafond.
        public static float OpaciteDessinee(ReglagesDuHeros r) => Mathf.Clamp01(Mathf.Min(r.couleurDesEffets.a, r.opaciteMaximaleDesEffets));

        // Pose les effets sous le héros et les montre selon son état.
        public void Actualiser()
        {
            if (!Pret) return;
            Preparer();
            if (renduDeLEventail == null || renduDeLOnde == null) return;
            var r = heros.reglages;
            var automate = heros.Automate;

            var ici = heros.transform.position;
            transform.position = new Vector3(ici.x, heros.Corps.bounds.min.y + r.hauteurDesEffets, ici.z);
            transform.rotation = Quaternion.LookRotation(new Vector3(automate.Regard.x, 0, automate.Regard.y), Vector3.up);

            var attaque = automate.AttaqueEnCours;
            float trace = Part(automate, EtatDuHeros.Elan, attaque.elan, EtatDuHeros.Coup);
            if (trace > 0 && !BatirLaTrace(attaque, r)) trace = 0;
            float eventail = Part(automate, EtatDuHeros.ElanDeLaSpeciale, r.dureeDeLElanDeLaSpeciale, EtatDuHeros.CoupDeLaSpeciale);
            float onde = Part(automate, EtatDuHeros.ElanDeLUltime, r.dureeDeLElanDeLUltime, EtatDuHeros.CoupDeLUltime);
            TraceVisible = trace > 0;
            EventailVisible = eventail > 0;
            OndeVisible = onde > 0;
            RayonDeLaTrace = trace * RayonDessine(porteeDeLaTrace, r);
            RayonDeLEventail = eventail * RayonDessine(r.porteeDeLaSpeciale, r);
            RayonDeLOnde = onde * RayonDessine(r.rayonDeLUltime, r);
            Opacite = TraceVisible || EventailVisible || OndeVisible ? OpaciteDessinee(r) : 0;

            if (renduDeLaTrace != null)
            {
                renduDeLaTrace.enabled = TraceVisible;
                renduDeLaTrace.transform.localScale = new Vector3(trace, 1, trace);
            }
            renduDeLEventail.enabled = EventailVisible;
            renduDeLOnde.enabled = OndeVisible;
            renduDeLEventail.transform.localScale = new Vector3(eventail, 1, eventail);
            renduDeLOnde.transform.localScale = new Vector3(onde, 1, onde);
            if (Opacite > 0) Teinter(r);
            DessinerLaTrainee(r);
        }

        // La traînée du dash, entre le départ du dash et le héros (pendant le dash) ou là où il s'est arrêté (après), tant
        // qu'elle n'est pas éteinte : visible de la pression du dash jusqu'à `dureeDeLaTraineeDuDash` après sa fin, pleine
        // d'abord, puis réduite en ligne droite jusqu'à 0. Le rendu est un quad unité de 2 de large (de -1 à 1) sur 1 de
        // long ; son échelle locale (demi-largeur, 1, longueur) en fait la bande. Le parent tourne avec le regard du
        // héros, pas la bande : sa position et sa rotation monde sont posées d'un coup, puis son échelle (le parent n'en a
        // pas : l'échelle locale est l'échelle monde). Une traînée sans longueur, sans largeur ou sans durée reste éteinte.
        void DessinerLaTrainee(ReglagesDuHeros r)
        {
            TraineeVisible = false;
            OpaciteDeLaTrainee = 0;
            LongueurDeLaTrainee = 0;
            if (renduDeLaTrainee == null) return;
            var depart = heros.DepartDuDash;
            var fin = heros.Automate.Etat == EtatDuHeros.Dash ? heros.transform.position : heros.FinDuDash;
            var trait = new Vector3(fin.x - depart.x, 0, fin.z - depart.z);
            float longueur = trait.magnitude;
            float depuis = heros.DepuisLaFinDuDash;
            bool visible = depuis >= 0 && depuis < r.dureeDeLaTraineeDuDash && longueur > 0 && r.largeurDeLaTraineeDuDash > 0;
            renduDeLaTrainee.enabled = visible;
            if (!visible) return;

            TraineeVisible = true;
            LongueurDeLaTrainee = longueur;
            OpaciteDeLaTrainee = OpaciteDessinee(r) * Mathf.Clamp01(1 - depuis / r.dureeDeLaTraineeDuDash);
            var objet = renduDeLaTrainee.transform;
            objet.SetPositionAndRotation(new Vector3(depart.x, transform.position.y, depart.z), Quaternion.LookRotation(trait / longueur, Vector3.up));
            objet.localScale = new Vector3(r.largeurDeLaTraineeDuDash / (1f + 1f), 1, longueur);
            if (teinteDeLaTrainee == null) teinteDeLaTrainee = new MaterialPropertyBlock();
            var couleur = r.couleurDesEffets;
            couleur.a = OpaciteDeLaTrainee;
            teinteDeLaTrainee.SetColor(COULEUR, couleur);
            renduDeLaTrainee.SetPropertyBlock(teinteDeLaTrainee);
        }

        // La part ouverte d'un effet : de 0 à 1 le long de l'élan, 1 pendant le coup, 0 sinon. Un élan sans durée s'ouvre
        // d'un coup.
        static float Part(Heros automate, EtatDuHeros elan, float dureeDeLElan, EtatDuHeros coup)
        {
            if (automate.Etat == coup) return 1;
            if (automate.Etat != elan) return 0;
            return dureeDeLElan > 0 ? Mathf.Clamp01(automate.TempsDansLEtat / dureeDeLElan) : 1;
        }

        void Teinter(ReglagesDuHeros r)
        {
            if (teinte == null) teinte = new MaterialPropertyBlock();
            var couleur = r.couleurDesEffets;
            couleur.a = Opacite;
            teinte.SetColor(COULEUR, couleur);
            if (renduDeLaTrace != null) renduDeLaTrace.SetPropertyBlock(teinte);
            renduDeLEventail.SetPropertyBlock(teinte);
            renduDeLOnde.SetPropertyBlock(teinte);
        }

        // Fabrique les enfants une seule fois : l'éventail de la spéciale, l'onde de l'ultime, puis la trace de l'attaque à
        // l'arme portée, dont le maillage suit ensuite l'attaque en cours.
        void Preparer()
        {
            if (renduDeLEventail != null && renduDeLOnde != null) return;
            var r = heros.reglages;
            float eventail = RayonDessine(r.porteeDeLaSpeciale, r);
            float onde = RayonDessine(r.rayonDeLUltime, r);
            if (r.segmentsDesEffets <= 0 || eventail <= 0 || onde <= 0 || r.demiAngleDeLaSpeciale <= 0 || r.epaisseurDeLOnde <= 0 || r.epaisseurDeLOnde >= onde)
            {
                Debug.LogError("EFFETS DU HÉROS : réglages d'effets incohérents (segments, portée, rayon, angle, épaisseur de l'onde) sur " + name);
                return;
            }
            maillageDeLEventail = FabriquerUnSecteur("Éventail de la spéciale", r.segmentsDesEffets, eventail, Mathf.Min(r.demiAngleDeLaSpeciale, DEMI_TOUR));
            maillageDeLOnde = FabriquerUnAnneau("Onde de l'ultime", r.segmentsDesEffets, onde, onde - r.epaisseurDeLOnde);
            renduDeLEventail = Poser("Éventail", maillageDeLEventail);
            renduDeLOnde = Poser("Onde", maillageDeLOnde);
            maillageDeLaTrainee = FabriquerUneBande("Traînée du dash");
            renduDeLaTrainee = Poser("Traînée", maillageDeLaTrainee);
            BatirLaTrace(heros.Automate.Arme, r);
        }

        // Donne à la trace le maillage de l'attaque `attaque` : la part de disque de sa portée, bornée par le plafond, et de
        // son demi-angle, refaite seulement quand l'une ou l'autre change. Faux si l'attaque n'a ni portée ni angle à
        // dessiner : la trace reste éteinte.
        bool BatirLaTrace(AttaqueDuHeros attaque, ReglagesDuHeros r)
        {
            if (!(attaque.portee > 0) || !(attaque.demiAngle > 0) || r.segmentsDesEffets <= 0) return false;
            if (renduDeLaTrace != null && attaque.portee == porteeDeLaTrace && attaque.demiAngle == angleDeLaTrace) return true;
            Detruire(maillageDeLaTrace);
            maillageDeLaTrace = FabriquerUnSecteur("Trace de l'attaque", r.segmentsDesEffets, RayonDessine(attaque.portee, r), Mathf.Min(attaque.demiAngle, DEMI_TOUR));
            if (renduDeLaTrace == null) renduDeLaTrace = Poser("Trace", maillageDeLaTrace);
            else renduDeLaTrace.GetComponent<MeshFilter>().sharedMesh = maillageDeLaTrace;
            porteeDeLaTrace = attaque.portee;
            angleDeLaTrace = attaque.demiAngle;
            return true;
        }

        // Un demi-tour, en degrés : le demi-angle d'un disque entier.
        static readonly float DEMI_TOUR = Mathf.PI * Mathf.Rad2Deg;

        MeshRenderer Poser(string nom, Mesh maillage)
        {
            var objet = new GameObject(nom, typeof(MeshFilter), typeof(MeshRenderer));
            objet.transform.SetParent(transform, false);
            objet.GetComponent<MeshFilter>().sharedMesh = maillage;
            var rendu = objet.GetComponent<MeshRenderer>();
            rendu.sharedMaterial = matiere;
            rendu.shadowCastingMode = ShadowCastingMode.Off;
            rendu.receiveShadows = false;
            rendu.enabled = false;
            return rendu;
        }

        // Une part de disque plate dans le plan XZ, normales vers le haut, de `demiAngle` degrés de part et d'autre de
        // l'axe z (devant le héros) : le centre, puis un sommet par pan sur l'arc.
        static Mesh FabriquerUnSecteur(string nom, int segments, float rayon, float demiAngle)
        {
            var sommets = new List<Vector3> { Vector3.zero };
            var normales = new List<Vector3> { Vector3.up };
            var triangles = new List<int>();
            float debut = -demiAngle * Mathf.Deg2Rad;
            float pas = (demiAngle + demiAngle) * Mathf.Deg2Rad / segments;
            for (int i = 0; i <= segments; i++)
            {
                float angle = debut + i * pas;
                sommets.Add(new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle)) * rayon);
                normales.Add(Vector3.up);
                if (i == 0) continue;
                // L'arc tourne dans le sens des aiguilles d'une montre vu d'en haut : la face est vers le haut.
                triangles.Add(0);
                triangles.Add(i);
                triangles.Add(i + 1);
            }
            var maillage = new Mesh { name = nom };
            maillage.SetVertices(sommets);
            maillage.SetNormals(normales);
            maillage.SetTriangles(triangles, 0);
            maillage.RecalculateBounds();
            return maillage;
        }

        // Un quad plat dans le plan XZ, de -1 à 1 en x et de 0 à 1 en z, normales vers le haut : deux triangles dans le sens
        // des aiguilles d'une montre vu d'en haut, la face est vers le haut. Une échelle (demi-largeur, 1, longueur) en fait
        // une bande qui part de l'origine et s'allonge devant elle.
        static Mesh FabriquerUneBande(string nom)
        {
            // Les coins, dans l'ordre : bas gauche, haut gauche, haut droit, bas droit.
            const int basGauche = 0;
            const int hautGauche = basGauche + 1;
            const int hautDroit = hautGauche + 1;
            const int basDroit = hautDroit + 1;
            var maillage = new Mesh { name = nom };
            maillage.SetVertices(new List<Vector3> { new Vector3(-1, 0, 0), new Vector3(-1, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, 0) });
            maillage.SetNormals(new List<Vector3> { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            maillage.SetTriangles(new List<int> { basGauche, hautGauche, hautDroit, basGauche, hautDroit, basDroit }, 0);
            maillage.RecalculateBounds();
            return maillage;
        }

        // Un anneau plat dans le plan XZ, normales vers le haut : deux sommets par pan (le bord extérieur et le bord
        // intérieur), deux triangles par pan, dans le sens des aiguilles d'une montre vu d'en haut.
        static Mesh FabriquerUnAnneau(string nom, int segments, float exterieur, float interieur)
        {
            var sommets = new List<Vector3>();
            var normales = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < segments; i++)
            {
                float angle = i * (Mathf.PI + Mathf.PI) / segments;
                var sens = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                sommets.Add(sens * exterieur);
                sommets.Add(sens * interieur);
                normales.Add(Vector3.up);
                normales.Add(Vector3.up);

                int e0 = i + i;
                int i0 = e0 + 1;
                int suivant = (i + 1) % segments;
                int e1 = suivant + suivant;
                int i1 = e1 + 1;
                triangles.Add(e0);
                triangles.Add(i0);
                triangles.Add(e1);
                triangles.Add(e1);
                triangles.Add(i0);
                triangles.Add(i1);
            }
            var maillage = new Mesh { name = nom };
            maillage.SetVertices(sommets);
            maillage.SetNormals(normales);
            maillage.SetTriangles(triangles, 0);
            maillage.RecalculateBounds();
            return maillage;
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
