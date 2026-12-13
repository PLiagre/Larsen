using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    public enum EtatDeLEnnemi { Attente, Approche, Annonce, Recuperation, Etourdi, Tombe, ATerre, Sortie }

    // Ce qu'un pas de l'ennemi rend : son déplacement dans le plan du sol (x, z), et le coup qui se résout à ce pas.
    public readonly struct PasDeLEnnemi
    {
        public Vector2 Deplacement { get; }
        // Le coup de `Attaque` se résout à ce pas : la défense du héros se juge maintenant.
        public bool Frappe { get; }
        public AttaqueDeLEnnemi Attaque { get; }
        // L'ennemi tombé vient de revenir, sa vie pleine : il reprend sa place.
        public bool Revenu { get; }

        public PasDeLEnnemi(Vector2 deplacement, bool frappe, AttaqueDeLEnnemi attaque, bool revenu)
        {
            Deplacement = deplacement;
            Frappe = frappe;
            Attaque = attaque;
            Revenu = revenu;
        }
    }

    // L'automate d'un ennemi, sans scène ni image : le même pour chaque type, que ses réglages distinguent. Il reçoit, à chaque pas, le temps de jeu passé, sa
    // position et celle du héros, et l'horloge du morceau avec les échantillons joués ; il rend son déplacement et le
    // coup qui se résout. Le temps de ses coups se lit sur l'horloge audio seule ; seule sa marche compte en temps de jeu.
    //   - Attente, son état de départ : il reste à sa place, ne marche pas, ne décide aucune attaque et n'a pas de zone.
    //     Il s'éveille quand le héros est à moins de `porteeDEveil` de lui, quand un coup le touche, ou quand on le lui
    //     demande (`Eveiller`), et approche au même pas. Éveillé, il ne se rendort pas, même après sa chute et son retour.
    //   - Sortie (`SortirDeLaNeige`, pour un type qui a une marque) : sa marque se voit au sol du temps en cours jusqu'à
    //     `tempsDeLaMarque` temps plus loin, puis il sort du sol pendant `tempsDeLaSortie` temps ; les deux bornes sont des
    //     temps de l'horloge audio. Pendant ce temps, il est éveillé mais ne marche pas, ne décide rien, n'a pas de zone et
    //     ne se laisse pas toucher. La pause n'arrête pas sa sortie, qui s'écoule sur l'horloge audio comme une
    //     récupération. Sortie finie, il approche au pas suivant.
    //   - Approche : il marche droit sur le héros jusqu'à la portée de déclenchement, et décide son attaque au pas qui l'y
    //     amène. Elle
    //     frappe sur le premier temps de son motif qui laisse à l'annonce ses `tempsDAnnonce` temps, et commence ce
    //     nombre de temps avant (`AttaqueDeLEnnemi`, `MotifDeLEnnemi`). Sans morceau qui joue (horloge absente), ou avec
    //     un motif faux, il approche mais ne frappe pas.
    //   - À plusieurs (`Meute`, que la salle donne aux types qui le règlent) : l'approche vise sa place autour du héros, ou
    //     l'anneau d'attente, par un pas qui ne traverse pas le héros (`MeuteDesEnnemis`) ; il ne décide son attaque
    //     qu'arrivé à sa place, si la meute le laisse annoncer, et tourne sinon. Sans meute, rien ne change.
    //   - Annonce : il reste planté. Sa zone se voit à partir du temps du début et se remplit jusqu'au temps de la frappe.
    //     Un tir part de lui une part de temps avant la frappe (`avanceDuDepart`), et court jusqu'à elle. Le coup se
    //     résout à l'instant de résolution de l'attaque, puis l'ennemi récupère.
    //   - Récupération : jusqu'au temps de la frappe plus `tempsDeRecuperation`, puis il approche de nouveau.
    //   - Étourdi (`Etourdir`, quand son coup lui est renvoyé) : son attaque est perdue, il reste planté
    //     `tempsDEtourdissement` temps après le dernier temps atteint.
    //   - Tombé (`Encaisser` jusqu'à zéro) : il ne marche ni ne frappe, et glisse dans le sens du coup qui l'a abattu
    //     (de sa distance de coup fort, ou de son recul), après l'arrêt du coup ; son corps reste à terre `tempsDuCorpsATerre`
    //     temps après le dernier temps atteint (`CorpsATerre`). Un type qui éclate en tombant (`eclateEnTombant`) éclate
    //     (`Eclate`) au pas où sa glissade finit, ou dès la fin de l'arrêt quand rien ne le déplace : son corps n'est plus à
    //     terre. Il compte tombé dès le coup, comme un autre. `tempsAvantLeRetour` temps après le dernier temps atteint, il revient,
    //     la vie pleine : sa vie de départ, celle du réglage, endurcie quand la run a pris la contrainte de vie.
    //   - Suspendu (la pause ouverte) : il ne marche pas, ne décide rien, et abandonne l'attaque annoncée sans frapper.
    //   - Encaisser (`Encaisser` avec la force d'un coup du héros, son sens, du héros vers lui, la part du recul et l'arrêt
    //     de sa ligne) :
    //       - son corps se fige le temps de l'arrêt (`Arret`) : sa marche, sa décision en approche et le déplacement du coup
    //         ne lisent que le temps de jeu qui dépasse l'arrêt ; l'annonce, la résolution, la récupération et la chute,
    //         lues sur l'horloge audio, ne s'arrêtent pas. Un nouveau coup relance l'arrêt sans l'additionner ;
    //       - un coup le repousse de la part du recul fois `distanceDuRecul`, en `dureeDuRecul`, sans changer son état ; sauf
    //         s'il est sans recul, en annonce (il reste planté, sa zone et son coup ne bougent pas) ou à terre. Son recul
    //         fini, il perd son élan (`DureeDeLaPerteDElan`, en secondes de jeu, comptées de la fin du recul) : il ne marche
    //         ni ne décide ;
    //       - un coup fort le projette de `distanceDuCoupFort` en `dureeDuCoupFort` et le met à terre : son annonce est
    //         abandonnée, sa zone s'efface, aucun coup ne se résout. S'il reste debout au coup fort, il recule de cette
    //         distance sans changer d'état et garde son annonce. À terre, un coup fort ne le déplace plus. Sans horloge,
    //         il est projeté sans aller à terre.
    //     Le déplacement compte en secondes de jeu, d'un pas constant, et remplace sa marche tant qu'il dure : il ne
    //     marche ni ne décide pendant qu'il glisse. Un nouveau coup remplace le déplacement en cours.
    //   - À terre : il ne marche ni ne décide ; un coup le blesse sans le déplacer. `tempsATerre` temps après le dernier
    //     temps atteint, il se relève et approche : sa prochaine attaque s'annonce en entier.
    // Sans horloge, rien de ce qui se compte en temps ne s'écoule. Tous les chiffres viennent du réglage.
    public sealed class Ennemi
    {
        readonly ReglagesDeLEnnemi reglage;
        // L'instant du morceau où la récupération, l'étourdissement, la chute, le temps à terre ou la sortie finit.
        double finDeLEtat;
        // L'instant du morceau où sa marque laisse place à la sortie du sol ; il ne vaut que dans l'état Sortie.
        double debutDeLaSortie;
        // Le déplacement d'encaissement en cours : sa direction au sol, de longueur 1, son pas en mètres par seconde de
        // jeu, la distance et les secondes de jeu qui lui restent.
        Vector2 sensDuDeplacement;
        float vitesseDuDeplacement;
        float resteDuDeplacement;
        float tempsDuDeplacement;
        // Le déplacement en cours est le recul d'un coup, l'ennemi debout : sa fin ouvre la perte d'élan.
        bool reculDUnCoup;
        // Les secondes de jeu de perte d'élan qui restent ; 0 hors d'elle.
        float perteDElan;
        // L'arrêt sur image du dernier coup qui l'a touché : il fige son corps, jamais l'horloge de ses attaques.
        readonly ArretSurImage arret = new ArretSurImage();

        public EtatDeLEnnemi Etat { get; private set; } = EtatDeLEnnemi.Attente;
        // Faux tant qu'il attend à sa place.
        public bool Eveille => Etat != EtatDeLEnnemi.Attente;
        // L'attaque annoncée ; elle ne vaut que dans l'état Annonce.
        public AttaqueDeLEnnemi Attaque { get; private set; }
        public float PointsDeVie { get; private set; }
        // Compte les attaques décidées.
        public int AttaquesLancees { get; private set; }
        // La zone de l'attaque, telle que le dernier pas l'a lue sur l'horloge audio.
        public bool ZoneVisible { get; private set; }
        public float PartRemplie { get; private set; }
        // Le tir de l'attaque, tel que le dernier pas l'a lu sur l'horloge audio : parti ou non, et la part du couloir
        // qu'il a parcourue.
        public bool TirParti { get; private set; }
        public float PartDuTir { get; private set; }
        // Vrai tant qu'un coup le déplace, arrêt sur image compris.
        public bool Repousse => tempsDuDeplacement > 0;
        // L'arrêt sur image de son corps : les secondes qui restent se lisent sur lui.
        public ArretSurImage Arret => arret;
        // Vrai tant qu'il a perdu son élan, après le recul d'un coup : il ne marche ni ne décide.
        public bool PerdSonElan => perteDElan > 0;
        // Sa sortie de la neige, telle que le dernier pas l'a lue sur l'horloge audio : vrai pendant la marque seule, puis la
        // part de la sortie, de 0 au début de la sortie à 1 à sa fin ; 0 pendant la marque, 1 hors de l'état Sortie.
        public bool EnMarque { get; private set; }
        public float PartDeLaSortie { get; private set; } = 1;
        // Les ennemis de son type avec qui il va à plusieurs autour du héros ; nulle, il va seul droit sur le héros. Il la
        // quitte en tombant.
        public MeuteDesEnnemis Meute { get; set; }
        // Vrai si son type sort de la neige : sa marque et sa sortie sont réglées.
        public bool SortDeLaNeige => reglage.tempsDeLaMarque > 0 && reglage.tempsDeLaSortie > 0;
        // L'instant du morceau où son corps tombé est retiré ; moins l'infini sans morceau qui joue à sa chute.
        public double InstantDuCorpsRetire { get; private set; } = double.NegativeInfinity;

        // Vrai si, tombé, son corps est encore à terre à l'instant `instant` du morceau : jamais une fois éclaté.
        public bool CorpsATerre(double instant) => Etat == EtatDeLEnnemi.Tombe && !Eclate && instant < InstantDuCorpsRetire;
        // Vrai depuis le pas où, tombé, un type qui éclate en tombant a éclaté : sa glissade finie, ou son arrêt fini quand
        // rien ne le déplace. Faux pour un type réglé « non », et de nouveau faux à son retour.
        public bool Eclate { get; private set; }
        // Tombé, il éclatera : son type éclate en tombant.
        bool eclatera;
        // L'instant du morceau où il se relève ; il ne vaut que dans l'état À terre.
        public double InstantDuRelever => finDeLEtat;

        // La vie avec laquelle il part et revient après sa chute : celle du réglage, ou, endurcie par une contrainte de la
        // run, celle du réglage fois le facteur, arrondie au point supérieur.
        public float VieDeDepart { get; }

        public Ennemi(ReglagesDeLEnnemi reglage) : this(reglage, 1m)
        {
        }

        // Un ennemi dont la vie de départ est celle du réglage fois `facteurDeVie` (1 ou plus, le facteur de vie des
        // contraintes de la run), arrondie au point supérieur par le cœur ; à 1, celle du réglage, telle quelle.
        public Ennemi(ReglagesDeLEnnemi reglage, decimal facteurDeVie)
        {
            this.reglage = reglage;
            VieDeDepart = facteurDeVie == 1m
                ? reglage.pointsDeVie
                : ChiffresDesContraintes.VieEndurcie((int)System.Math.Ceiling(reglage.pointsDeVie), facteurDeVie);
            PointsDeVie = VieDeDepart;
        }

        // Le tire de son attente : il approche dès le pas suivant. Déjà éveillé, rien ne change.
        public void Eveiller()
        {
            if (Etat == EtatDeLEnnemi.Attente) Etat = EtatDeLEnnemi.Approche;
        }

        // Le fait sortir de la neige depuis son attente : sa marque court du temps en cours (`echantillons` joués sur
        // `horloge`) jusqu'à `tempsDeLaMarque` temps plus loin, puis il sort pendant `tempsDeLaSortie` temps. Un type sans
        // marque, ou sans morceau qui joue, s'éveille tout de suite. Déjà éveillé, rien ne change.
        public void SortirDeLaNeige(Horloge horloge, long echantillons)
        {
            if (Etat != EtatDeLEnnemi.Attente) return;
            if (horloge == null || !SortDeLaNeige)
            {
                Eveiller();
                return;
            }
            long temps = DernierTemps(horloge, echantillons);
            debutDeLaSortie = InstantDuTemps(horloge, temps + reglage.tempsDeLaMarque);
            finDeLEtat = InstantDuTemps(horloge, temps + reglage.tempsDeLaMarque + reglage.tempsDeLaSortie);
            Etat = EtatDeLEnnemi.Sortie;
            LireLaSortie(horloge.Instant(echantillons));
        }

        // La marque et la part de la sortie à l'instant `instant` du morceau.
        void LireLaSortie(double instant)
        {
            if (Etat != EtatDeLEnnemi.Sortie)
            {
                EnMarque = false;
                PartDeLaSortie = 1;
                return;
            }
            EnMarque = instant < debutDeLaSortie;
            double duree = finDeLEtat - debutDeLaSortie;
            PartDeLaSortie = EnMarque ? 0 : duree > 0 && !double.IsInfinity(duree) ? Mathf.Clamp01((float)((instant - debutDeLaSortie) / duree)) : 0;
        }

        // Fait passer `dt` secondes de jeu. `horloge` est nulle quand aucun morceau ne joue, ou qu'il n'a pas commencé ;
        // `echantillons` sont alors ignorés. `retardDeResolution`, en secondes, va de la frappe à la résolution du coup.
        // `suspendu` (la pause ouverte, le héros tombé) : en attente, il ne s'éveille pas ; en approche, il ne marche pas
        // et ne décide rien ; une attaque annoncée est
        // abandonnée, sans frappe, et il revient en approche ; la récupération, l'étourdissement et la chute continuent
        // de s'écouler sur l'horloge audio. À la reprise, sa prochaine attaque s'annonce donc en entier.
        public PasDeLEnnemi Avancer(float dt, Vector2 ici, Vector2 heros, Horloge horloge, long echantillons, double retardDeResolution, bool suspendu = false)
        {
            var deplacement = Vector2.zero;
            bool frappe = false;
            bool revenu = false;
            var resolue = default(AttaqueDeLEnnemi);
            double instant = horloge != null ? horloge.Instant(echantillons) : double.NegativeInfinity;
            if (Etat == EtatDeLEnnemi.Attente && !suspendu && Vector2.Distance(heros, ici) < reglage.porteeDEveil) Eveiller();
            // Le corps ne vit que le temps qui dépasse l'arrêt sur image : figé, il ne glisse, ne marche ni ne décide. Ce qui
            // se lit sur l'horloge audio (l'annonce, la résolution, la récupération, la chute) ne passe pas par l'arrêt.
            bool figeAvant = arret.EnCours;
            float dtDuCorps = arret.Filtrer(dt);
            bool fige = figeAvant && !(dtDuCorps > 0);
            // La perte d'élan en cours s'use du temps du corps ; le pas qui la finit lui appartient en entier.
            bool sansElan = PerdSonElan;
            if (sansElan) perteDElan = Mathf.Max(0, perteDElan - dtDuCorps);
            // Le pas qui finit le déplacement d'un coup lui appartient en entier : la marche reprend au pas suivant. Le
            // déplacement finit avec sa durée, au pas qui l'atteint, et fait alors tout ce qui lui reste de distance : la
            // somme de ses pas est sa distance, quels que soient les arrondis. La fin d'un recul debout ouvre la perte d'élan,
            // diminuée de ce que ce pas a passé au-delà du recul.
            bool repousse = Repousse;
            var encaisse = Vector2.zero;
            if (repousse)
            {
                bool dernier = dtDuCorps >= tempsDuDeplacement;
                float pasDuCoup = dernier ? resteDuDeplacement : Mathf.Min(vitesseDuDeplacement * dtDuCorps, resteDuDeplacement);
                encaisse = sensDuDeplacement * pasDuCoup;
                resteDuDeplacement -= pasDuCoup;
                if (dernier && reculDUnCoup) perteDElan = Mathf.Max(0, reglage.DureeDeLaPerteDElan - (dtDuCorps - tempsDuDeplacement));
                if (dernier) reculDUnCoup = false;
                tempsDuDeplacement = dernier ? 0 : tempsDuDeplacement - dtDuCorps;
            }
            switch (Etat)
            {
                case EtatDeLEnnemi.Approche when suspendu || repousse || fige || sansElan:
                    break;
                case EtatDeLEnnemi.Annonce when suspendu:
                    Etat = EtatDeLEnnemi.Approche;
                    break;
                case EtatDeLEnnemi.Approche when Meute != null:
                    deplacement = ApprocherEnMeute(dtDuCorps, ici, heros, horloge, echantillons, retardDeResolution);
                    break;
                case EtatDeLEnnemi.Approche:
                    var vers = heros - ici;
                    float distance = vers.magnitude;
                    var direction = distance > 0 ? vers / distance : Vector2.up;
                    if (distance > reglage.porteeDeDeclenchement)
                    {
                        float pas = reglage.vitesseDApproche * dtDuCorps;
                        float reste = distance - reglage.porteeDeDeclenchement;
                        deplacement = direction * Mathf.Min(pas, reste);
                        if (pas < reste) break;
                        // Ce pas l'amène à sa portée : il décide depuis là, sans attendre un pas de plus. Le reste d'un
                        // pas plus court que le plus petit déplacement de son corps ne serait jamais fait, et il resterait
                        // planté en approche à un cheveu de sa portée.
                        ici += deplacement;
                    }
                    if (horloge != null && AttaqueDeLEnnemi.Preparer(horloge, echantillons, reglage, retardDeResolution, ici, direction, out var attaque))
                    {
                        Attaque = attaque;
                        AttaquesLancees++;
                        Etat = EtatDeLEnnemi.Annonce;
                    }
                    break;
                case EtatDeLEnnemi.Annonce:
                    if (horloge != null && Attaque.Resolue(instant))
                    {
                        frappe = true;
                        resolue = Attaque;
                        Etat = EtatDeLEnnemi.Recuperation;
                        finDeLEtat = InstantDuTemps(horloge, Attaque.Frappe + reglage.tempsDeRecuperation);
                    }
                    break;
                case EtatDeLEnnemi.Recuperation:
                case EtatDeLEnnemi.Etourdi:
                case EtatDeLEnnemi.ATerre:
                case EtatDeLEnnemi.Sortie:
                    if (instant >= finDeLEtat) Etat = EtatDeLEnnemi.Approche;
                    break;
                case EtatDeLEnnemi.Tombe:
                    if (instant >= finDeLEtat)
                    {
                        PointsDeVie = VieDeDepart;
                        Etat = EtatDeLEnnemi.Approche;
                        Arreter();
                        arret.Lever();
                        Eclate = false;
                        eclatera = false;
                        revenu = true;
                    }
                    break;
            }
            // Tombé, un type qui éclate éclate au pas où sa glissade finit, ou dès la fin de son arrêt quand rien ne le déplace.
            if (Etat == EtatDeLEnnemi.Tombe && eclatera && !Eclate && !Repousse && !arret.EnCours) Eclate = true;
            bool zone = Etat == EtatDeLEnnemi.Annonce && horloge != null;
            ZoneVisible = zone && Attaque.Visible(instant);
            PartRemplie = zone ? Attaque.PartRemplie(instant) : 0;
            TirParti = zone && Attaque.TirParti(instant);
            PartDuTir = zone ? Attaque.PartDuTir(instant) : 0;
            LireLaSortie(instant);
            return new PasDeLEnnemi(deplacement + encaisse, frappe, resolue, revenu);
        }

        // L'approche à plusieurs : il va vers le point que sa meute lui donne (sa place, la place où il passe, ou l'anneau
        // d'attente), autour du héros sans le traverser, à la vitesse qu'elle dit. Arrivé à une place qu'il tient, il y
        // décide son attaque au même pas si la meute le laisse annoncer ; sinon il tourne vers la place suivante. Rend son
        // déplacement.
        Vector2 ApprocherEnMeute(float dt, Vector2 ici, Vector2 heros, Horloge horloge, long echantillons, double retardDeResolution)
        {
            var but = Meute.But(this, ici, heros, out float vitesse, out bool saPlace);
            var pas = MeuteDesEnnemis.PasAutourDuHeros(ici, heros, but, vitesse * dt, out bool arrive);
            if (!arrive || !saPlace) return pas;
            Meute.Arriver(this);
            ici += pas;
            var vers = heros - ici;
            var direction = vers.sqrMagnitude > 0 ? vers.normalized : Vector2.up;
            if (horloge == null) return pas;
            if (Meute.PeutAnnoncer(this) && AttaqueDeLEnnemi.Preparer(horloge, echantillons, reglage, retardDeResolution, ici, direction, out var attaque))
            {
                Attaque = attaque;
                AttaquesLancees++;
                Etat = EtatDeLEnnemi.Annonce;
            }
            else Meute.Tourner(this);
            return pas;
        }

        // Son coup lui est renvoyé : l'attaque en cours est perdue, et il reste étourdi `tempsDEtourdissement` temps après
        // le dernier temps atteint. Tombé, il reste tombé ; dans la neige, il n'a pas de coup à perdre.
        public void Etourdir(Horloge horloge, long echantillons)
        {
            if (Etat == EtatDeLEnnemi.Tombe || Etat == EtatDeLEnnemi.Sortie || horloge == null) return;
            Etat = EtatDeLEnnemi.Etourdi;
            finDeLEtat = InstantDuTemps(horloge, DernierTemps(horloge, echantillons) + reglage.tempsDEtourdissement);
            EffacerLaZone();
        }

        // L'ennemi perd `degats` points de vie, et le coup le tire de son attente ; à zéro, il tombe, et revient `tempsAvantLeRetour` temps après le dernier
        // temps atteint. Vrai s'il vient de tomber. Tombé, il ne perd plus rien. Debout, il encaisse la `force` du coup
        // dans son `sens` (du héros vers lui) : un coup du héros le repousse, un coup fort le projette ; sans force (un
        // coup renvoyé), il ne bouge pas. Un coup le repousse de `partDuRecul` fois son recul (la part de la ligne du coup,
        // déjà sous son plafond). En tombant, il glisse dans le sens du coup : de sa distance de coup fort pour un coup fort,
        // de sa part de recul pour un coup, sans bouger sinon ; son corps reste à terre `tempsDuCorpsATerre` temps après le
        // dernier temps atteint. Touché, debout ou tombé, son corps se fige `arretDuCoup` secondes de jeu (celui de la ligne,
        // déjà sous son plafond) : un nouveau coup relance l'arrêt sans l'additionner, et son déplacement ne commence qu'à la
        // fin de l'arrêt.
        public bool Encaisser(float degats, Horloge horloge, long echantillons, ForceDuCoup force = ForceDuCoup.SansForce, Vector2 sens = default,
            float partDuRecul = 1, float arretDuCoup = 0)
        {
            // Tombé ou encore dans la neige, il ne perd rien.
            if (Etat == EtatDeLEnnemi.Tombe || Etat == EtatDeLEnnemi.Sortie) return false;
            Eveiller();
            arret.Declencher(arretDuCoup);
            PointsDeVie = Mathf.Max(0, PointsDeVie - degats);
            if (PointsDeVie > 0)
            {
                Encaisser(force, sens, horloge, echantillons, partDuRecul);
                return false;
            }
            Etat = EtatDeLEnnemi.Tombe;
            eclatera = reglage.eclateEnTombant;
            Eclate = false;
            Meute?.Quitter(this);
            finDeLEtat = horloge != null
                ? InstantDuTemps(horloge, DernierTemps(horloge, echantillons) + reglage.tempsAvantLeRetour)
                : double.PositiveInfinity;
            InstantDuCorpsRetire = horloge != null
                ? InstantDuTemps(horloge, DernierTemps(horloge, echantillons) + reglage.tempsDuCorpsATerre)
                : double.NegativeInfinity;
            Arreter();
            if (force == ForceDuCoup.CoupFort) Deplacer(sens, reglage.distanceDuCoupFort, reglage.dureeDuCoupFort);
            else if (force == ForceDuCoup.Coup && !reglage.sansRecul) Deplacer(sens, partDuRecul * reglage.distanceDuRecul, reglage.dureeDuRecul);
            EffacerLaZone();
            return true;
        }

        // Ce que la force d'un coup fait à sa place et à son état ; le tempo n'y entre pas. Le recul d'un coup, debout, est
        // suivi de la perte d'élan.
        void Encaisser(ForceDuCoup force, Vector2 sens, Horloge horloge, long echantillons, float partDuRecul)
        {
            if (Etat == EtatDeLEnnemi.ATerre) return;
            if (force == ForceDuCoup.Coup)
            {
                if (reglage.sansRecul || Etat == EtatDeLEnnemi.Annonce) return;
                if (Deplacer(sens, partDuRecul * reglage.distanceDuRecul, reglage.dureeDuRecul)) reculDUnCoup = true;
            }
            else if (force == ForceDuCoup.CoupFort)
            {
                Deplacer(sens, reglage.distanceDuCoupFort, reglage.dureeDuCoupFort);
                if (reglage.resteDeboutAuCoupFort || horloge == null) return;
                Etat = EtatDeLEnnemi.ATerre;
                finDeLEtat = InstantDuTemps(horloge, DernierTemps(horloge, echantillons) + reglage.tempsATerre);
                EffacerLaZone();
            }
        }

        // Lance un déplacement de `distance` mètres en `duree` secondes de jeu, dans `sens` ; il remplace celui en cours, et
        // la perte d'élan en cours. Sans sens, ou sans distance ou durée réglées, rien ne bouge. Vrai s'il est lancé.
        bool Deplacer(Vector2 sens, float distance, float duree)
        {
            if (sens == Vector2.zero || !(distance > 0) || !(duree > 0)) return false;
            sensDuDeplacement = sens.normalized;
            vitesseDuDeplacement = distance / duree;
            resteDuDeplacement = distance;
            tempsDuDeplacement = duree;
            reculDUnCoup = false;
            perteDElan = 0;
            return true;
        }

        // Arrête le déplacement en cours, là où il en est, et la perte d'élan.
        void Arreter()
        {
            resteDuDeplacement = 0;
            tempsDuDeplacement = 0;
            reculDUnCoup = false;
            perteDElan = 0;
        }

        void EffacerLaZone()
        {
            ZoneVisible = false;
            PartRemplie = 0;
            TirParti = false;
            PartDuTir = 0;
        }

        static long DernierTemps(Horloge horloge, long echantillons) => System.Math.Max(0, horloge.TempsEnCours(echantillons));

        // L'instant du temps `indice` ; jamais, si la liste d'un morceau à tempo variable finit avant.
        static double InstantDuTemps(Horloge horloge, long indice)
        {
            long nombre = horloge.Carte.NombreDeTemps;
            return nombre >= 0 && indice >= nombre ? double.PositiveInfinity : horloge.Carte.InstantDuTemps(indice);
        }
    }
}
