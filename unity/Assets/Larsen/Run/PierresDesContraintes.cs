using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Les pierres des contraintes : une pierre dressée devant le cercle par contrainte du fichier de run, et le bouton qui
    // la prend ou la laisse.
    //   - Elles se dressent tant que le joueur peut choisir ses contraintes (`ControleDeLaRun.PeutChoisirDesContraintes` :
    //     l'état compte au moins une victoire, et la run n'est pas partie) et que le boss n'est pas engagé par son cercle,
    //     comme le cercle du boss se montre. Elles se retirent à l'image où la run part (`UneRunEstPartie`), et reviennent
    //     à la relance, allumées comme l'état le dit. Sans victoire, aucune pierre.
    //   - Une pierre par contrainte, dans l'ordre du fichier, de gauche à droite : en rang, `distanceDesPierres` derrière
    //     la place de départ du héros, à l'opposé des portes, à `ecartEntreLesPierres` l'une de l'autre, posées au sol du
    //     cercle de départ. Chaque pierre est une forme simple, sans collision ni ombre portée, de `largeurDUnePierre` le
    //     long du rang, `hauteurDUnePierre` de haut et `epaisseurDUnePierre` en travers ; allumée quand sa contrainte est
    //     prise, éteinte sinon, dans deux couleurs froides, jamais celle du danger.
    //   - La pierre la plus proche du héros, à plat, à `rayonDuButin` au plus (le rayon du seuil), est à portée. Le bouton
    //     d'équipement pressé à cette image prend sa contrainte ou la laisse, par la run (`Basculer`), qui l'enregistre tout
    //     de suite ; une note sonne, celle de la prise ou celle de l'abandon. Hors de portée, entrées coupées, combat
    //     suspendu ou héros tombé, le bouton ne fait rien. Il n'est ni un geste, ni jugé sur le temps : il ne nourrit ni le
    //     combo ni l'ultime.
    // Les distances, les tailles, les couleurs et les notes viennent de `reglages` ; le rayon, des réglages du butin du
    // seuil ; le sol et le côté des portes, de la salle.
    public sealed class PierresDesContraintes : MonoBehaviour
    {
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");
        // La moitié : le milieu d'un rang, la mi-hauteur d'une pierre.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        public ReglagesDeLaRun reglages;
        public ControleDeLaRun run;
        public ControleDuHeros heros;
        [Tooltip("le butin du seuil : ses réglages donnent le rayon où une pierre est à portée")]
        public ButinDuSeuil seuil;
        [Tooltip("la salle : ses portes disent de quel côté les pierres ne se posent pas, son départ la hauteur du sol")]
        public ControleDeLaSalle salle;
        [Tooltip("le boss : engagé par son cercle, les pierres se retirent")]
        public ControleDuBoss boss;
        [Tooltip("le morceau : sa fréquence est celle des notes")]
        public HorlogeDuMorceau horloge;
        [Tooltip("la matière des pierres, teinte par pierre : froide, jamais celle du danger")]
        public Material matiere;

        readonly List<string> noms = new List<string>();
        readonly List<Vector3> positions = new List<Vector3>();
        readonly List<GameObject> formes = new List<GameObject>();
        MaterialPropertyBlock teinte;
        AudioSource voix;
        AudioClip notePrise;
        AudioClip noteLaissee;
        ControleDeLaRun runBranchee;

        // Vrai tant que les pierres sont dressées.
        public bool Dressees { get; private set; }
        // Les noms des contraintes des pierres dressées, de gauche à droite ; aucun quand elles sont retirées.
        public IReadOnlyList<string> Noms => noms;
        // Les contraintes prises ou laissées par le bouton depuis le début.
        public int Basculements { get; private set; }
        // Les notes jouées depuis le début, et si la dernière était celle de la prise.
        public int NotesJouees { get; private set; }
        public bool DerniereNotePrise { get; private set; }

        bool Pret => reglages != null && run != null && heros != null && seuil != null && seuil.reglages != null && salle != null;

        // Les pierres doivent se dresser : le joueur peut choisir ses contraintes, et le boss n'est pas engagé.
        public bool DoiventSeDresser => Pret && run.PeutChoisirDesContraintes && (boss == null || boss.Combat == null);

        void Awake()
        {
            if (Pret) return;
            Debug.LogError("PIERRES : il manque les réglages de la run, la run, le héros, le seuil et ses réglages, ou la salle sur " + name);
            enabled = false;
        }

        void OnEnable() => Brancher();

        void OnDisable() => Debrancher();

        void OnDestroy()
        {
            Debrancher();
            foreach (var forme in formes)
                if (forme != null) Detruire(forme);
            formes.Clear();
            if (notePrise != null) Detruire(notePrise);
            if (noteLaissee != null) Detruire(noteLaissee);
        }

        void Update() => Actualiser();

        // Suit le départ de la run, une seule fois même si on l'appelle deux fois : les pierres se retirent à l'image où
        // elle part.
        public void Brancher()
        {
            Debrancher();
            if (run == null) return;
            runBranchee = run;
            runBranchee.UneRunEstPartie += Suivre;
        }

        void Debrancher()
        {
            if (runBranchee == null) return;
            runBranchee.UneRunEstPartie -= Suivre;
            runBranchee = null;
        }

        // Une image des pierres : elles se dressent, se retirent ou se teignent selon l'état, puis le bouton d'équipement
        // pressé à cette image, à portée, prend ou laisse la contrainte de la pierre.
        public void Actualiser()
        {
            if (!Pret) return;
            Suivre();
            if (!Dressees || heros.EntreesCoupees || heros.CombatSuspendu || heros.Tombe) return;
            if (!heros.Entrees.Equiper.WasPressedThisFrame()) return;
            Basculer();
        }

        // Le seul geste des pierres, pour le contrôle de la manette : prendre ou laisser une contrainte, par l'action que
        // `Actualiser` lit. Aucun sans héros.
        public GesteDuJoueur[] Gestes => heros != null
            ? new[] { new GesteDuJoueur("prendre ou laisser une contrainte", heros.Entrees.Equiper) }
            : new GesteDuJoueur[0];

        // Dresse les pierres quand elles doivent l'être, les retire sinon, et teint chacune selon sa contrainte.
        void Suivre()
        {
            if (!Pret) return;
            bool voulues = DoiventSeDresser;
            if (voulues && !Dressees) Dresser();
            else if (!voulues && Dressees) Retirer();
            if (Dressees) Montrer();
        }

        // Une place par contrainte du fichier de run, dans son ordre, en rang derrière la place de départ.
        void Dresser()
        {
            Dressees = true;
            foreach (var contrainte in run.Plan.Contraintes) noms.Add(contrainte.Nom);
            var depart = run.PlaceDeDepart;
            positions.AddRange(Places(reglages, depart, MarchandDeLaHalte.MilieuDesPortes(salle, depart), MarchandDeLaHalte.SolDe(salle), noms.Count));
        }

        // Les points du sol des `nombre` pierres, de gauche à droite pour qui regarde les portes depuis la place de départ : en
        // rang, `distanceDesPierres` derrière `depart`, à l'opposé de `portes`, à `ecartEntreLesPierres` l'une de l'autre, à
        // la hauteur `sol`. Une fonction pure : la scène et les tests de place la partagent.
        public static List<Vector3> Places(ReglagesDeLaRun reglages, Vector3 depart, Vector3 portes, float sol, int nombre)
        {
            var places = new List<Vector3>();
            var versLesPortes = MarchandDeLaHalte.VersLesPortes(depart, portes);
            var aDroite = Vector3.Cross(Vector3.up, versLesPortes);
            var milieu = depart - versLesPortes * reglages.distanceDesPierres;
            milieu.y = sol;
            float premier = -(nombre - 1) * MOITIE;
            for (int i = 0; i < nombre; i++)
                places.Add(milieu + aDroite * ((premier + i) * reglages.ecartEntreLesPierres));
            return places;
        }

        // Retire les pierres : leurs formes se cachent.
        public void Retirer()
        {
            Dressees = false;
            noms.Clear();
            positions.Clear();
            foreach (var forme in formes)
                if (forme != null) forme.SetActive(false);
        }

        // Le point du sol de la pierre de la contrainte `nom` ; le zéro sans pierre.
        public Vector3 PositionDe(string nom)
        {
            int i = noms.IndexOf(nom);
            return i < 0 ? Vector3.zero : positions[i];
        }

        // La forme de la pierre de la contrainte `nom` ; nulle sans pierre, ou tant qu'elle n'a pas été montrée.
        public GameObject FormeDe(string nom)
        {
            int i = noms.IndexOf(nom);
            return i < 0 || i >= formes.Count ? null : formes[i];
        }

        public bool FormeVisible(string nom)
        {
            var forme = FormeDe(nom);
            return forme != null && forme.activeSelf;
        }

        // La couleur que porte la pierre de la contrainte `nom`, lue sur son rendu ; transparente sans pierre.
        public Color CouleurDe(string nom)
        {
            var forme = FormeDe(nom);
            if (forme == null) return Color.clear;
            var lue = new MaterialPropertyBlock();
            forme.GetComponent<MeshRenderer>().GetPropertyBlock(lue);
            return lue.GetColor(COULEUR);
        }

        // Le nom de la contrainte de la pierre la plus proche du héros, à plat, à `rayonDuButin` au plus ; nul sans pierre à
        // portée.
        public string NomAPortee()
        {
            if (!Dressees || heros == null) return null;
            string plusProche = null;
            float meilleure = float.MaxValue;
            for (int i = 0; i < noms.Count; i++)
            {
                var ecart = heros.transform.position - positions[i];
                ecart.y = 0;
                float distance = ecart.magnitude;
                if (distance > seuil.reglages.rayonDuButin || distance >= meilleure) continue;
                meilleure = distance;
                plusProche = noms[i];
            }
            return plusProche;
        }

        // Prend ou laisse la contrainte de la pierre à portée, par la run, et fait sonner sa note. Vrai si l'état a changé ;
        // faux sans pierre à portée, ou si la run refuse : rien ne change alors.
        public bool Basculer()
        {
            if (!Pret || !Dressees) return false;
            string nom = NomAPortee();
            if (nom == null || !run.Basculer(nom)) return false;
            Basculements++;
            Sonner(run.EstPrise(nom));
            Montrer();
            return true;
        }

        // Montre chaque pierre à sa place, debout, tournée le long du rang, teinte selon sa contrainte.
        void Montrer()
        {
            var depart = run.PlaceDeDepart;
            var versLesPortes = MarchandDeLaHalte.VersLesPortes(depart, MarchandDeLaHalte.MilieuDesPortes(salle, depart));
            for (int i = 0; i < noms.Count; i++)
            {
                var forme = Forme(i);
                forme.transform.rotation = Quaternion.LookRotation(versLesPortes, Vector3.up);
                forme.transform.position = positions[i] + Vector3.up * (reglages.hauteurDUnePierre * MOITIE);
                forme.SetActive(true);
                if (teinte == null) teinte = new MaterialPropertyBlock();
                teinte.SetColor(COULEUR, run.EstPrise(noms[i]) ? reglages.couleurDUnePierreAllumee : reglages.couleurDUnePierreEteinte);
                forme.GetComponent<MeshRenderer>().SetPropertyBlock(teinte);
            }
        }

        // La forme de la pierre `i`, fabriquée une seule fois : un cube aux mesures d'une pierre, sans collision ni ombre
        // portée, de la matière des pierres.
        GameObject Forme(int i)
        {
            while (formes.Count <= i)
            {
                var forme = GameObject.CreatePrimitive(PrimitiveType.Cube);
                forme.name = "Pierre " + (formes.Count + 1);
                var collision = forme.GetComponent<Collider>();
                if (collision != null)
                {
                    collision.enabled = false;
                    Detruire(collision);
                }
                forme.transform.SetParent(transform, true);
                forme.transform.localScale = new Vector3(reglages.largeurDUnePierre, reglages.hauteurDUnePierre, reglages.epaisseurDUnePierre);
                var rendu = forme.GetComponent<MeshRenderer>();
                if (matiere != null) rendu.sharedMaterial = matiere;
                rendu.shadowCastingMode = ShadowCastingMode.Off;
                formes.Add(forme);
            }
            return formes[i];
        }

        // La note de la prise ou de l'abandon, fabriquée une fois à la fréquence de la sortie audio. Sans morceau qui joue, ou
        // hors du jeu lancé, elle se compte sans s'entendre.
        void Sonner(bool prise)
        {
            NotesJouees++;
            DerniereNotePrise = prise;
            if (!Application.isPlaying || horloge == null || horloge.Horloge == null || !(reglages.dureeDeLaNoteDesPierres > 0)) return;
            var note = prise ? notePrise : noteLaissee;
            if (note == null)
            {
                int sortie = horloge.Horloge.Frequence;
                var donnees = SonDeReussite.Fabriquer(new RecetteDuSonDeReussite
                {
                    Frequence = prise ? reglages.frequenceDeLaNotePrise : reglages.frequenceDeLaNoteLaissee,
                    RapportDuPartiel = reglages.rapportDuPartielDesPierres,
                    Duree = reglages.dureeDeLaNoteDesPierres,
                    Volume = reglages.volumeDeLaNoteDesPierres,
                }, sortie);
                note = AudioClip.Create(prise ? "Note de la prise" : "Note de l'abandon", donnees.Length, 1, sortie, false);
                note.SetData(donnees, 0);
                if (prise) notePrise = note;
                else noteLaissee = note;
            }
            if (voix == null)
            {
                voix = GetComponent<AudioSource>();
                if (voix == null) voix = gameObject.AddComponent<AudioSource>();
                voix.playOnAwake = false;
            }
            voix.PlayOneShot(note);
        }

        static void Detruire(Object objet)
        {
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
