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
    //     disparaît ; sans morceau qui joue, il disparaît tout de suite. Un type qui éclate en tombant éclate à la fin de sa
    //     glissade : son corps s'efface, ses éclats froids partent dans la réserve du héros, dans le sens du coup, et le
    //     héros annonce l'éclatement (`ControleDuHeros.AnnoncerLEclatement`). Il
    //     revient à sa place de départ, la vie pleine.
    //   - Sa vie de départ est celle du réglage ; la salle d'une run qui a pris la contrainte de vie l'endurcit à son
    //     entrée (`Endurcir`), fois le facteur de la run.
    //   - Au départ, il attend à sa place : il ne marche ni ne frappe tant que le héros n'est pas venu à moins de
    //     `porteeDEveil`, ou qu'un coup ne l'a pas touché. Éveillé, il le reste jusqu'à ce qu'on le repose (`Poser`).
    //   - Une salle le prépare d'avance (`Reserver`) : fabriqué, son corps posé et le disque de sa marque fait, il attend
    //     éteint, avec sa zone, et entre ensuite (`Entrer`) comme un ennemi qu'on vient de fabriquer à son entrée.
    //   - Un type qui a une marque sort de la neige quand on le fait entrer (`SortirDeLaNeige`) : pendant sa marque, son
    //     corps est caché et un disque plat de la matière de la marque, froide, se montre au sol sous lui (fabriqué une
    //     fois et gardé, caché hors de sa sortie) ; pendant sa
    //     sortie, son corps monte du sol, sa racine allant d'une hauteur de corps sous sa place jusqu'à elle. Tout ce temps,
    //     son corps n'arrête rien et le coup du héros ne le touche pas. Sortie finie, il est à sa place, la marque
    //     s'efface et il approche. Un type sans marque s'éveille tout de suite, comme avant.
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
        // La moitié : du corps à sa mi-hauteur.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        public ReglagesDeLEnnemi reglages;
        public ControleDuHeros heros;
        [Tooltip("le morceau sur lequel ses coups tombent ; sans lui, il approche mais ne frappe pas")]
        public HorlogeDuMorceau horloge;
        [Tooltip("la matière de sa marque au sol quand il sort de la neige : froide, jamais celle du danger ; sans elle, la marque ne se dessine pas")]
        public Material matiereDeLaMarque;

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
        // Il est dans sa sortie de la neige, telle que la dernière image l'a habillée ; le disque de sa marque, fabriqué une
        // fois et gardé, et ce disque quand il se montre.
        bool enSortie;
        Renderer disque;
        Renderer marque;

        public Ennemi Automate => automate ?? (automate = new Ennemi(reglages, FacteurDeVie) { Meute = meute });
        // Les ennemis de son type avec qui il va à plusieurs autour du héros, que la salle lui donne à son entrée ; nulle, il
        // va seul droit sur le héros. Son automate la garde, même neuf.
        public MeuteDesEnnemis Meute
        {
            get => meute;
            set
            {
                meute = value;
                if (automate != null) automate.Meute = value;
            }
        }
        MeuteDesEnnemis meute;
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
        public override bool Touchable => Automate.Etat != EtatDeLEnnemi.Tombe && Automate.Etat != EtatDeLEnnemi.Sortie;
        // Faux tant qu'il attend à sa place que le héros approche.
        public bool Eveille => Automate.Eveille;
        // Vrai pendant sa sortie de la neige, marque comprise.
        public bool SortDuSol => Automate.Etat == EtatDeLEnnemi.Sortie;
        // La part de sa sortie : 0 pendant la marque, de 0 à 1 pendant la sortie, 1 hors d'elle.
        public float PartDeLaSortie => Automate.PartDeLaSortie;
        // Le disque de sa marque, nul hors de sa sortie ou sans matière de la marque.
        public Renderer Marque => marque;
        // Le nombre de disques de marque fabriqués depuis le lancement, tous ennemis confondus : une mesure ou un test en lit
        // la différence entre deux instants.
        public static long MarquesFabriquees { get; private set; }
        // Vrai tant qu'il attend, préparé et éteint, dans la réserve de sa salle : il n'est pas encore entré.
        public bool EnReserve { get; private set; }

        // Le met en réserve, prêt à entrer sans rien fabriquer : le disque de sa marque est fabriqué caché, et sa note, puis
        // l'ennemi et sa zone s'éteignent. Éteints, ils ne sont ni une cible (`Cible.Toutes`) ni dans les recherches de la
        // scène.
        public void Reserver()
        {
            if (reglages != null)
            {
                FabriquerLaMarque();
                FabriquerLaNote();
            }
            EnReserve = true;
            if (Zone != null) Zone.gameObject.SetActive(false);
            gameObject.SetActive(false);
        }

        // Le fait entrer depuis la réserve, comme un ennemi qu'on vient de fabriquer là : il s'allume avec sa zone, posée au
        // sol de `auSol`, se tourne vers `regard` (dans le plan du sol ; sans regard, il garde le sien) et se pose frais, le
        // milieu du corps à mi-hauteur au-dessus de `auSol`. Son corps à squelette, posé à la préparation, oublie le
        // déplacement de la réserve à l'entrée.
        public void Entrer(Vector3 auSol, Vector3 regard)
        {
            EnReserve = false;
            gameObject.SetActive(true);
            if (Zone != null)
            {
                Zone.transform.position = new Vector3(0, auSol.y, 0);
                Zone.gameObject.SetActive(true);
            }
            regard.y = 0;
            if (regard != Vector3.zero) transform.rotation = Quaternion.LookRotation(regard, Vector3.up);
            Poser(auSol + Vector3.up * (reglages.hauteurDuCorps * MOITIE));
            var gestes = GetComponent<GestesDeLEnnemi>();
            if (gestes != null) gestes.OublierLeDeplacement();
        }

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
            // L'ancien automate rend sa place autour du héros : le neuf la reprendra en approchant.
            if (automate != null) automate.Meute?.Quitter(automate);
            automate = null;
            enSortie = false;
            eclatEmis = false;
            RetirerLaMarque();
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
            if (automate != null) automate.Meute?.Quitter(automate);
            automate = null;
        }

        // Le fait entrer : un type qui a une marque sort de la neige, du temps en cours de son morceau ; un autre, ou sans
        // morceau qui joue, s'éveille tout de suite. Son corps prend à cette image ce que sa sortie montre.
        public void SortirDeLaNeige()
        {
            if (reglages == null) return;
            if (!departNote)
            {
                depart = transform.position;
                departNote = true;
            }
            Automate.SortirDeLaNeige(HorlogeEnCours, Echantillons);
            Habiller();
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
            Habiller();
            if ((approchait || (attendait && Automate.Eveille)) && !suspendu) Orienter(cible);
            Annoncer();
            if (pas.Frappe && !suspendu) Resoudre(pas.Attaque, h, echantillons);
            if (Automate.Eclate && !eclatEmis) Eclater();
            if (Automate.Etat == EtatDeLEnnemi.Tombe) Coucher(h != null ? h.Instant(echantillons) : double.PositiveInfinity);
            if (pas.Revenu) Revenir();
            EteindreLEclair(dt);
        }

        // Habille sa sortie de la neige telle que son automate l'a lue : pendant la marque, le corps caché et le disque posé ;
        // pendant la sortie, le corps visible, sa racine sous sa place de la part qui reste à sortir ; la sortie finie, le
        // corps à sa place, rendu à la physique, et la marque retirée. Son corps physique reste éteint toute la sortie.
        // `Avancer` l'appelle à chaque image ; ce qui mène l'automate sans lui (un ennemi sans héros) l'appelle après son pas.
        public void Habiller()
        {
            if (Automate.Etat == EtatDeLEnnemi.Sortie)
            {
                if (!enSortie)
                {
                    enSortie = true;
                    CorpsDeLEnnemi.enabled = false;
                    PoserLaMarque();
                }
                MontrerLesRendus(!Automate.EnMarque);
                var ici = transform.position;
                transform.position = new Vector3(ici.x, depart.y - reglages.hauteurDuCorps * (1 - Automate.PartDeLaSortie), ici.z);
                return;
            }
            if (!enSortie) return;
            enSortie = false;
            var la = transform.position;
            transform.position = new Vector3(la.x, depart.y, la.z);
            RetirerLaMarque();
            Montrer(true);
            Traverser(false);
        }

        // Le disque plat de la marque, au sol sous sa place, posé à part comme sa zone pour ne pas descendre avec son corps,
        // et montré.
        void PoserLaMarque()
        {
            RetirerLaMarque();
            if (!FabriquerLaMarque()) return;
            float sol = depart.y - reglages.hauteurDuCorps * MOITIE;
            disque.transform.position = new Vector3(transform.position.x, sol + reglages.hauteurDeLaZone * MOITIE, transform.position.z);
            disque.gameObject.SetActive(true);
            marque = disque;
        }

        // Fabrique une seule fois le disque de la marque, caché, sous le parent de l'ennemi, sans collision. Faux, rien de
        // fabriqué, sans matière de la marque, sans rayon de la marque ou sans hauteur de la zone : il n'a pas de marque.
        bool FabriquerLaMarque()
        {
            if (matiereDeLaMarque == null || !(reglages.rayonDeLaMarque > 0) || !(reglages.hauteurDeLaZone > 0)) return false;
            if (disque != null) return true;
            var objet = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            MarquesFabriquees++;
            objet.name = "Marque de la sortie " + reglages.type;
            var collision = objet.GetComponent<Collider>();
            if (collision != null)
            {
                collision.enabled = false;
                Detruire(collision);
            }
            objet.transform.SetParent(transform.parent, false);
            // Un cylindre de base fait deux mètres de haut et un de large : son échelle le ramène au rayon de la marque, et
            // à la hauteur de la zone au-dessus du sol.
            objet.transform.localScale = new Vector3(reglages.rayonDeLaMarque + reglages.rayonDeLaMarque, reglages.hauteurDeLaZone * MOITIE, reglages.rayonDeLaMarque + reglages.rayonDeLaMarque);
            disque = objet.GetComponent<Renderer>();
            disque.sharedMaterial = matiereDeLaMarque;
            disque.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            disque.receiveShadows = false;
            objet.SetActive(false);
            return true;
        }

        // Cache la marque : son disque reste, éteint, pour la sortie suivante.
        void RetirerLaMarque()
        {
            if (disque != null) disque.gameObject.SetActive(false);
            marque = null;
        }

        // Ses rendus se montrent ou se cachent, sans toucher à son corps physique.
        void MontrerLesRendus(bool visible)
        {
            montre = visible;
            foreach (var rendu in GetComponentsInChildren<Renderer>(true))
                rendu.enabled = visible;
        }

        static void Detruire(UnityEngine.Object objet)
        {
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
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

        // Ses éclats d'éclatement sont partis.
        bool eclatEmis;
        // Les éclats d'éclatement émis par son dernier éclatement ; 0 avant.
        public int EclatsDeSonEclatement { get; private set; }

        // Il vient d'éclater : son corps et ses rendus s'éteignent, et ses éclats d'éclatement partent dans la réserve de son
        // héros, qui annonce l'éclatement.
        void Eclater()
        {
            eclatEmis = true;
            Montrer(false);
            EclatsDeSonEclatement = EmettreSonEclatement(heros);
            if (heros != null) heros.AnnoncerLEclatement(this);
        }

        // Fait partir ses éclats d'éclatement (sous leur plafond) dans la réserve de `dans`, du milieu de son corps, dans le
        // sens du coup qui l'a abattu, à la taille et à l'opacité sous les plafonds des traces de ce héros. Rend le nombre
        // émis : aucun pour un type qui n'éclate pas, ou sans héros.
        public int EmettreSonEclatement(ControleDuHeros dans)
        {
            int nombre = reglages.EclatsDeLEclatement;
            if (nombre <= 0 || dans == null || dans.reglages == null) return 0;
            var r = dans.reglages;
            var couleur = reglages.couleurDesEclatsDeLEclatement;
            couleur.a = Mathf.Min(couleur.a, r.opaciteMaximaleDesTraces);
            return dans.Eclats.Emettre(transform.position, DernierSens, nombre, reglages.vitesseDesEclatsDeLEclatement, reglages.ouvertureDesEclatsDeLEclatement,
                r.TailleDUnEclatBornee(reglages.tailleDesEclatsDeLEclatement), reglages.dureeDesEclatsDeLEclatement, couleur);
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

        // Fait entendre la note de ce type (`FabriquerLaNote`). Sans morceau qui joue, ou hors du jeu lancé, elle se compte
        // sans s'entendre. Sa source est rangée dans les coups dès la première note.
        void Sonner()
        {
            SonsJoues++;
            if (voix == null) voix = SourceDuMixage.Ranger(gameObject, FamilleDuSon.Coups);
            if (horloge == null || horloge.Horloge == null || !FabriquerLaNote()) return;
            voix.PlayOneShot(note);
        }

        // Fabrique une seule fois la note de ce type, à la fréquence de la sortie du morceau, celle de la sortie audio tant
        // que le morceau ne joue pas : à la mise en réserve, sa première annonce en combat ne synthétise rien. Faux, sans
        // note, hors du jeu lancé ou sans durée du son.
        bool FabriquerLaNote()
        {
            if (note != null) return true;
            if (!Application.isPlaying || reglages == null || !(reglages.dureeDuSon > 0)) return false;
            int frequence = horloge != null && horloge.Horloge != null ? horloge.Horloge.Frequence : AudioSettings.outputSampleRate;
            var donnees = SonDeReussite.Fabriquer(reglages.RecetteDuSon(), frequence);
            note = AudioClip.Create("Note de l'ennemi " + reglages.type, donnees.Length, 1, frequence, false);
            note.SetData(donnees, 0);
            return true;
        }

        void OnDestroy()
        {
            if (note != null)
            {
                if (Application.isPlaying) Destroy(note);
                else DestroyImmediate(note);
            }
            note = null;
            if (disque != null) Detruire(disque.gameObject);
            disque = null;
            marque = null;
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
                Blesser(reglages.degatsDuRenvoi, h, echantillons, new CoupPorte(ForceDuCoup.SansForce, Vector2.zero, 1, 0));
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
        public override void Encaisser(ReglagesDuHeros reglage, float degats, bool? surLeTemps = null, ForceDuCoup force = ForceDuCoup.SansForce, Vector2 sens = default) =>
            Encaisser(reglage, degats, surLeTemps, new CoupPorte(force, sens, 1, 0));

        // Le coup du héros avec ce qu'il fait à son corps : son automate le fige le temps de l'arrêt de la ligne et le
        // repousse de la part du recul de la ligne (« Repoussé »).
        public override void Encaisser(ReglagesDuHeros reglage, float degats, bool? surLeTemps, CoupPorte coup)
        {
            if (!Touchable) return;
            DerniereForce = coup.force;
            DernierSens = coup.sens;
            Blesser(degats, HorlogeEnCours, Echantillons, coup);
            // Un coup fort qui le met à terre efface sa zone à l'image du coup.
            if (Zone != null) Zone.Actualiser();
        }

        void Blesser(float degats, Horloge h, long echantillons, CoupPorte coup)
        {
            if (!Touchable) return;
            eclairRestant = reglages.dureeDeLEclair;
            Peindre();
            if (Automate.Encaisser(degats, h, echantillons, coup.force, coup.sens, coup.partDuRecul, coup.arret)) Tomber();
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
            eclatEmis = false;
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
            if (eclaire == null) eclaire = new MaterialPropertyBlock();
            foreach (var rendu in GetComponentsInChildren<Renderer>(true))
                EclairDuCoup.Peindre(rendu, Eclaire, eclaire);
        }
    }
}
