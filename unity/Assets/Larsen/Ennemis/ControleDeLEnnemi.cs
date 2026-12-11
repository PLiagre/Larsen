using System;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Un ennemi en scène, de n'importe quel type : il donne à son automate (`Ennemi`) le temps de jeu, sa position, celle du héros et
    // l'horloge du morceau, déplace son corps (un CharacterController, qui ne traverse pas les bords) et applique
    // l'issue de chaque coup qui se résout (`Defense`).
    //   - Le coup se résout à la fin de la fenêtre du joueur sur le temps de la frappe : le temps de la frappe, plus le
    //     décalage calibré et la demi-fenêtre du joueur (jamais avant le temps).
    //   - Touché, le héros perd les dégâts du coup ; renvoyé, l'ennemi perd les dégâts du renvoi et reste étourdi ;
    //     bloqué, évité ou traversé, personne ne perd rien. Bloqué ou renvoyé, le coup s'annonce au héros
    //     (`ControleDuHeros.Defendre`), qui en rend l'impact.
    //   - Il fait entendre sa note quand son annonce commence, et quand son tir part : chaque type a la sienne.
    //   - Le coup du héros le blesse de ses dégâts, bonus du temps compris, et l'éclaire en blanc le temps de son éclair.
    //     Sa force le repousse ou le projette (`Ennemi`) : son corps fait le déplacement que l'automate rend, et s'arrête
    //     contre un bord comme pendant sa marche.
    //   - À zéro, il tombe : le coup du héros ne le touche plus, sa zone s'efface, et le héros traverse son corps, qui
    //     glisse dans le sens du coup puis ne touche plus rien. Le corps reste à terre son temps, sur l'horloge audio, puis
    //     disparaît ; sans morceau qui joue, il disparaît tout de suite. Il revient à sa place de départ, la vie pleine.
    //   - Sa vie de départ est celle du réglage ; la salle d'une run qui a pris la contrainte de vie l'endurcit à son
    //     entrée (`Endurcir`), fois le facteur de la run.
    //   - Au départ, il attend à sa place : il ne marche ni ne frappe tant que le héros n'est pas venu à moins de
    //     `porteeDEveil`, ou qu'un coup ne l'a pas touché. Éveillé, il le reste jusqu'à ce qu'on le repose (`Poser`).
    //   - Tant que le combat de son héros est suspendu (la pause ouverte, le héros tombé), il ne s'éveille pas, ne marche
    //     pas, ne décide rien, abandonne l'attaque annoncée (sa zone disparaît) et ne résout aucun coup ; à la reprise, il
    //     reprend son approche.
    // Il passe après le héros à chaque image : une pression de cette image est jugée avant que le coup se résolve.
    // Comme toute cible, il s'inscrit au registre dans l'éditeur aussi ; il n'avance que le jeu lancé, ou quand un test
    // le fait avancer. Tous les chiffres viennent de `reglages` et des préférences du joueur.
    [ExecuteAlways]
    [DefaultExecutionOrder(1)]
    [RequireComponent(typeof(CharacterController))]
    public sealed class ControleDeLEnnemi : Cible
    {
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");

        public ReglagesDeLEnnemi reglages;
        public ControleDuHeros heros;
        [Tooltip("le morceau sur lequel ses coups tombent ; sans lui, il approche mais ne frappe pas")]
        public HorlogeDuMorceau horloge;

        // Un coup vient de se résoudre, avec son issue.
        public event Action<IssueDuCoup> UnCoupEstResolu;
        // L'ennemi vient de tomber, ses points de vie à zéro : une salle le retire alors pour de bon.
        public event Action<ControleDeLEnnemi> EstTombe;

        Ennemi automate;
        CharacterController corps;
        AudioSource voix;
        AudioClip note;
        bool zoneVue;
        bool tirVu;
        MaterialPropertyBlock eclaire;
        float eclairRestant;
        Vector3 depart;
        bool departNote;
        // Ses rendus se voient.
        bool montre = true;

        public Ennemi Automate => automate ?? (automate = new Ennemi(reglages, FacteurDeVie));
        // Le facteur sur la vie de départ de son automate, 1 ou plus : celui des contraintes de la run qui le fait entrer.
        public decimal FacteurDeVie { get; private set; } = 1m;
        public CharacterController CorpsDeLEnnemi => corps != null ? corps : (corps = GetComponent<CharacterController>());
        public bool Eclaire => eclairRestant > 0;
        public int CoupsResolus { get; private set; }
        // Les notes que l'ennemi a fait entendre : une par annonce commencée, une de plus par tir parti.
        public int SonsJoues { get; private set; }
        // La zone qui dessine ses attaques, quand la fabrique la lui a donnée : elle part avec lui.
        public ZoneDuDanger Zone { get; set; }
        public IssueDuCoup DerniereIssue { get; private set; }
        // Le dernier coup du héros qui l'a touché : sa force, et son sens au sol du héros vers lui. Sans force et nul tant
        // qu'aucun coup du héros ne l'a touché.
        public ForceDuCoup DerniereForce { get; private set; } = ForceDuCoup.SansForce;
        public Vector2 DernierSens { get; private set; }
        public override bool Touchable => Automate.Etat != EtatDeLEnnemi.Tombe;
        // Faux tant qu'il attend à sa place que le héros approche.
        public bool Eveille => Automate.Eveille;

        void Update()
        {
            if (!Application.isPlaying) return;
            Avancer(Time.deltaTime);
        }

        // L'horloge du cœur, si le morceau joue et a commencé ; nulle sinon.
        Horloge HorlogeEnCours => horloge != null && horloge.Commence ? horloge.Horloge : null;
        long Echantillons => horloge != null ? horloge.EchantillonsJoues : 0;

        // De la frappe à la résolution, en secondes : le décalage calibré et la demi-fenêtre du joueur.
        public double RetardDeResolution => RetardDe(horloge);

        // Le même retard pour tout coup qui frappe sur `horloge` : celui du boss aussi.
        public static double RetardDe(HorlogeDuMorceau horloge)
        {
            var p = horloge != null ? horloge.Preferences : null;
            return p == null ? 0 : Math.Max(0, TimeSpan.FromMilliseconds(p.DecalageMs + p.DemiFenetreMs).TotalSeconds);
        }

        // Pose l'ennemi à `position`, frais : vie pleine, en attente, sans attaque, visible. Cette position devient sa
        // place de départ, celle où il revient après une chute.
        public void Poser(Vector3 position)
        {
            automate = null;
            zoneVue = false;
            tirVu = false;
            eclairRestant = 0;
            Peindre();
            CorpsDeLEnnemi.enabled = false;
            transform.position = position;
            depart = position;
            departNote = true;
            Montrer(true);
            Traverser(false);
        }

        // Endurcit l'ennemi frais, posé et pas encore éveillé : sa vie de départ, et celle de son retour, deviennent celle
        // du réglage fois `facteur` (1 ou plus). Son automate repart neuf, en attente, la vie pleine ; une pose suivante
        // garde le facteur.
        public void Endurcir(decimal facteur)
        {
            ChiffresDesContraintes.VieEndurcie(0, facteur);
            FacteurDeVie = facteur;
            automate = null;
        }

        // Fait passer `dt` secondes, comme une image du jeu.
        public void Avancer(float dt)
        {
            if (reglages == null || heros == null) return;
            if (!departNote)
            {
                depart = transform.position;
                departNote = true;
            }
            var ici = transform.position;
            var cible = heros.transform.position;
            var h = HorlogeEnCours;
            long echantillons = Echantillons;
            bool suspendu = heros.CombatSuspendu;
            bool approchait = Automate.Etat == EtatDeLEnnemi.Approche;
            bool attendait = !Automate.Eveille;
            var pas = Automate.Avancer(dt, new Vector2(ici.x, ici.z), new Vector2(cible.x, cible.z), h, echantillons, RetardDeResolution, suspendu);
            if (pas.Deplacement != Vector2.zero && CorpsDeLEnnemi.enabled) CorpsDeLEnnemi.Move(new Vector3(pas.Deplacement.x, 0, pas.Deplacement.y));
            if ((approchait || (attendait && Automate.Eveille)) && !suspendu) Orienter(cible);
            Annoncer();
            if (pas.Frappe && !suspendu) Resoudre(pas.Attaque, h, echantillons);
            if (Automate.Etat == EtatDeLEnnemi.Tombe) Coucher(h != null ? h.Instant(echantillons) : double.PositiveInfinity);
            if (pas.Revenu) Revenir();
            EteindreLEclair(dt);
        }

        // Tombé : pendant sa glissade, le héros le traverse (la physique oublie la paire quand l'un des corps s'éteint, elle
        // se repose à chaque pas) ; sa glissade finie, son corps ne touche plus rien ; son temps à terre passé, il disparaît.
        void Coucher(double instant)
        {
            if (CorpsDeLEnnemi.enabled)
            {
                if (Automate.Repousse) Traverser(true);
                else CorpsDeLEnnemi.enabled = false;
            }
            if (montre && !Automate.CorpsATerre(instant)) Montrer(false);
        }

        // La note de l'ennemi sonne à l'image où sa zone apparaît, puis à celle où son tir part.
        void Annoncer()
        {
            bool zone = Automate.ZoneVisible;
            bool tir = Automate.TirParti;
            if (zone && !zoneVue) Sonner();
            if (tir && !tirVu) Sonner();
            zoneVue = zone;
            tirVu = tir;
        }

        // Fait entendre la note de ce type, fabriquée une fois à la fréquence de la sortie audio. Sans morceau qui joue,
        // ou hors du jeu lancé, elle se compte sans s'entendre.
        void Sonner()
        {
            SonsJoues++;
            if (!Application.isPlaying || horloge == null || horloge.Horloge == null || !(reglages.dureeDuSon > 0)) return;
            if (note == null)
            {
                int frequence = horloge.Horloge.Frequence;
                var donnees = SonDeReussite.Fabriquer(reglages.RecetteDuSon(), frequence);
                note = AudioClip.Create("Note de l'ennemi " + reglages.type, donnees.Length, 1, frequence, false);
                note.SetData(donnees, 0);
            }
            if (voix == null)
            {
                voix = GetComponent<AudioSource>();
                if (voix == null) voix = gameObject.AddComponent<AudioSource>();
                voix.playOnAwake = false;
            }
            voix.PlayOneShot(note);
        }

        void OnDestroy()
        {
            if (note != null)
            {
                if (Application.isPlaying) Destroy(note);
                else DestroyImmediate(note);
            }
            note = null;
            if (Zone == null) return;
            if (Application.isPlaying) Destroy(Zone.gameObject);
            else DestroyImmediate(Zone.gameObject);
        }

        void Resoudre(AttaqueDeLEnnemi attaque, Horloge h, long echantillons)
        {
            var ou = heros.transform.position;
            bool dedans = attaque.Touche(new Vector2(ou.x, ou.z), heros.Corps.radius);
            var issue = Defense.Juger(attaque.Frappe, heros.TempsDeLaDerniereParade, heros.TempsDuDernierDash, heros.Automate.Bloque, dedans);
            if (issue == IssueDuCoup.Touche) heros.Recevoir(reglages.degatsDuCoup, string.IsNullOrEmpty(reglages.nomALEcran) ? reglages.type : reglages.nomALEcran);
            if (issue == IssueDuCoup.Renvoye)
            {
                // Le coup renvoyé n'a pas de force : il ne déplace pas, mais l'ennemi qu'il abat tombe à l'opposé du héros.
                var depuisLeHeros = transform.position - ou;
                DernierSens = new Vector2(depuisLeHeros.x, depuisLeHeros.z).normalized;
                Blesser(reglages.degatsDuRenvoi, h, echantillons);
                Automate.Etourdir(h, echantillons);
            }
            heros.Defendre(issue, this);
            CoupsResolus++;
            DerniereIssue = issue;
            UnCoupEstResolu?.Invoke(issue);
        }

        // Le coup du héros vient de le toucher : il retient sa force et son sens, perd ses points, et son automate encaisse
        // la force dans ce sens ; son corps fait le déplacement aux pas suivants, sans traverser un bord. Le jugement du
        // coup est ignoré : le bonus du temps est déjà dans les dégâts, et le tempo ne change pas ce qu'un coup fait à sa
        // place.
        public override void Encaisser(ReglagesDuHeros reglage, float degats, bool? surLeTemps = null, ForceDuCoup force = ForceDuCoup.SansForce, Vector2 sens = default)
        {
            if (!Touchable) return;
            DerniereForce = force;
            DernierSens = sens;
            Blesser(degats, HorlogeEnCours, Echantillons, force, sens);
            // Un coup fort qui le met à terre efface sa zone à l'image du coup.
            if (Zone != null) Zone.Actualiser();
        }

        void Blesser(float degats, Horloge h, long echantillons, ForceDuCoup force = ForceDuCoup.SansForce, Vector2 sens = default)
        {
            if (!Touchable) return;
            eclairRestant = reglages.dureeDeLEclair;
            Peindre();
            if (Automate.Encaisser(degats, h, echantillons, force, sens)) Tomber();
        }

        // À zéro : il n'est plus touchable, sa zone s'efface, et sa chute se signale à l'image du coup. Son corps reste à
        // terre, que le héros traverse ; sans morceau qui joue, il disparaît tout de suite.
        void Tomber()
        {
            eclairRestant = 0;
            Peindre();
            if (double.IsNegativeInfinity(Automate.InstantDuCorpsRetire)) Montrer(false);
            else Traverser(true);
            if (Zone != null) Zone.Actualiser();
            EstTombe?.Invoke(this);
        }

        void Revenir()
        {
            CorpsDeLEnnemi.enabled = false;
            transform.position = depart;
            Montrer(true);
            Traverser(false);
        }

        // Le héros traverse son corps, ou le heurte de nouveau. La physique refuse la paire si l'un des deux corps est éteint.
        void Traverser(bool traverse)
        {
            var corpsDuHeros = heros != null ? heros.Corps : null;
            if (corpsDuHeros == null || !corpsDuHeros.enabled || !CorpsDeLEnnemi.enabled) return;
            Physics.IgnoreCollision(corpsDuHeros, CorpsDeLEnnemi, traverse);
        }

        // Le corps et ses rendus se montrent, ou disparaissent : le corps tombé, son temps à terre passé.
        void Montrer(bool visible)
        {
            montre = visible;
            CorpsDeLEnnemi.enabled = visible;
            foreach (var rendu in GetComponentsInChildren<Renderer>(true))
                rendu.enabled = visible;
        }

        // L'ennemi se tourne vers le héros au pas où il s'éveille, tant qu'il approche, et au pas où il décide son attaque ;
        // en attente et pendant l'annonce, il garde son regard.
        void Orienter(Vector3 cible)
        {
            var vers = cible - transform.position;
            vers.y = 0;
            if (vers != Vector3.zero) transform.rotation = Quaternion.LookRotation(vers, Vector3.up);
        }

        // L'éclair vit en temps de l'image, comme celui du mannequin.
        void EteindreLEclair(float dt)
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
