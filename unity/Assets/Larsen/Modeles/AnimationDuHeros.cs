using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Larsen
{
    // L'animation du héros sur son squelette, sans scène ni image : l'automate mène, l'animation suit. À chaque image, on
    // lui donne l'automate (`Heros`), le pas de jeu (déjà filtré par l'arrêt sur image), la distance parcourue, la chute et
    // le compte des coups reçus ; elle rend les places à poser (un geste, l'instant de son animation, son poids) et la
    // couche du coup reçu. Elle ne lit ni les images ni l'horloge du système : le même état donne les mêmes places, quelle
    // que soit la cadence.
    //   - Le calage. L'élan de l'attaque, de la spéciale et de l'ultime joue l'animation de son départ (le « depuis » du
    //     calage, ou son début) au début du coup, en la durée de l'élan, jamais à plus de `vitesseMaximaleDeLElan` fois sa
    //     vitesse : un élan trop court part plus tard dans l'animation ; le coup, du début à la fin du coup, en la durée du coup ; la récupération, le reste, en sa
    //     durée. Les durées de l'attaque sont celles de l'attaque figée à sa pression : un genre joue `attaque` à ses
    //     durées. Chaque coup de la suite et le coup de dash jouent leur geste quand le corps le porte et que son calage dit
    //     son coup (`CalageDesGestes.GesteDuCoup` : `attaque-2`, `attaque-3`, `coup-de-dash`), calé sur ses propres
    //     repères ; sinon `attaque`. Le rang et le coup de dash se lisent sur l'attaque figée à la pression. Le dash joue
    //     sa portion (`CalageDesGestes.PortionDe` : celle du calage, ou son animation entière) en `dureeDuDash`. La parade lève sa garde au rythme de l'animation, bornée par
    //     la durée de la parade, joue la portion de garde jusqu'à la fin du blocage, puis la relâche en la durée de sa
    //     récupération.
    //   - Libre, le héros court si le stick pousse et qu'il a parcouru une distance à cette image, et la course avance de
    //     cette distance sur les mètres par cycle du calage ; stick lâché, ou bloqué, il est au repos, qui boucle en
    //     secondes de jeu. Une image sans pas de jeu (un arrêt sur image) garde le geste.
    //   - La chute joue une fois et tient sa dernière pose. Le coup reçu est une couche par-dessus, pendant
    //     `dureeDuCoupRecu` secondes de jeu : il joue sa portion (celle du calage, ou son animation entière) en cette
    //     durée ; son poids monte et redescend en `fonduVersLeRepos`, jusqu'à 0 à la fin de la durée ;
    //     il s'efface devant le dash, son poids réduit de la part du dash dans les places ; il ne change pas le geste en
    //     cours. Un coup reçu pendant un autre reprend du poids où l'autre en était, l'ancienne
    //     pose figée s'effaçant pendant la montée.
    //   - Les fondus. Un nouveau geste (un autre geste, ou un nouveau coup) fige les places en cours à leur instant, et le
    //     nouveau monte de 0 à 1 : en `fonduVersUnGeste` vers une action, en `fonduVersLeRepos` vers le repos ou la course.
    //     L'âge du fondu compte dès l'image de la pression : le temps passé dans le nouvel état quand l'état a changé, le
    //     pas de jeu sinon. Les places figées sont au plus `PLACES_MAX` moins une ; les plus légères partent.
    //   - La relance (un autre automate, la fin de la chute, ou le compte des coups reçus qui redescend) rend le repos sans
    //     fondu. Le premier passage aussi pose son geste sans fondu.
    // Le fondu ne retarde rien : l'automate a déjà changé d'état, et l'animation ne lui rend rien.
    public sealed class AnimationDuHeros : IAnimationDuSquelette
    {
        public const string REPOS = "repos";
        public const string COURSE = "course";
        public const string ATTAQUE = CalageDesGestes.ATTAQUE;
        public const string ATTAQUE_2 = CalageDesGestes.ATTAQUE_2;
        public const string ATTAQUE_3 = CalageDesGestes.ATTAQUE_3;
        public const string COUP_DE_DASH = CalageDesGestes.COUP_DE_DASH;
        public const string SPECIALE = "speciale";
        public const string ULTIME = "ultime";
        public const string DASH = "dash";
        public const string PARADE = "parade";
        public const string COUP_RECU = "coup-recu";
        public const string CHUTE = "chute";
        // Les places que le lecteur mêle au plus : la place en cours et les places figées.
        public const int PLACES_MAX = 4;

        // Un geste posé : son animation, l'instant de cette animation en secondes, et son poids dans le mélange.
        public struct Place
        {
            public string geste;
            public double instant;
            public float poids;
        }

        readonly ReglagesDuHeros heros;
        readonly ReglagesDesModeles modeles;
        readonly CalageDesGestes.Calage calage;
        readonly IReadOnlyDictionary<string, float> durees;
        // Les gestes facultatifs que ce corps joue : leur animation est là et le calage dit leur coup.
        readonly HashSet<string> jouables;

        readonly List<Place> figees = new List<Place>();
        readonly List<Place> places = new List<Place>();
        bool commence;
        Heros suivi;
        EtatDuHeros etatVu;
        bool tombeVu;
        int coupsRecusVus;
        string geste;
        double instant;
        int numero;
        float ageDuFondu;
        float dureeDuFondu;
        double tempsDuRepos;
        double distanceDeLaCourse;
        double depuisLaChute;
        // Le coup reçu : son âge (négatif quand il ne joue pas), l'instant figé de celui qu'il a remplacé (négatif sans), et
        // le poids d'où il est reparti.
        double ageDuCoupRecu = -1;
        double ancienCoupRecu = -1;
        float poidsDeDepartDuCoupRecu;

        public AnimationDuHeros(ReglagesDuHeros heros, ReglagesDesModeles modeles, CalageDesGestes.Calage calage, IReadOnlyDictionary<string, float> durees)
        {
            this.heros = heros ?? throw new ArgumentNullException(nameof(heros));
            this.modeles = modeles ?? throw new ArgumentNullException(nameof(modeles));
            this.calage = calage ?? throw new ArgumentNullException(nameof(calage));
            this.durees = durees ?? throw new ArgumentNullException(nameof(durees));
            jouables = CalageDesGestes.GestesJouables(calage, durees.ToDictionary(p => p.Key, p => p.Value));
        }

        // Les gestes facultatifs que ce corps joue.
        public IReadOnlyCollection<string> GestesJouables => jouables;

        public AnimationDuHeros(ReglagesDuHeros heros, ReglagesDesModeles modeles, CorpsDuHeros corps)
            : this(heros, modeles, corps.Calage, corps.Durees()) { }

        // Les places à poser, la dernière étant le geste en cours ; leurs poids font 1.
        public IReadOnlyList<Place> Places => places;
        // Le geste en cours et l'instant de son animation.
        public string Geste => geste;
        public double Instant => instant;
        // Vrai tant qu'un fondu mêle des places figées au geste en cours.
        public bool EnFondu => figees.Count > 0;
        // La couche du coup reçu : son poids (0 quand il ne joue pas), l'instant de son animation, l'instant figé de celui
        // qu'il remplace et la part de ce dernier dans la couche.
        public float PoidsDuCoupRecu { get; private set; }
        public double InstantDuCoupRecu => ageDuCoupRecu < 0 ? 0 : InstantDansLaPortion(calage, COUP_RECU, Duree(COUP_RECU), ageDuCoupRecu, modeles.dureeDuCoupRecu);
        public double InstantDuCoupRecuRemplace => ancienCoupRecu < 0 ? 0 : ancienCoupRecu;
        public float PartDuCoupRecuRemplace { get; private set; }

        // Une image : l'automate `automate` a joué `dt` secondes de jeu, le héros a parcouru `distance` mètres à l'horizontale,
        // il est tombé ou non, et il a reçu `coupsRecus` coups depuis sa relance.
        public void Avancer(Heros automate, float dt, float distance, bool tombe, int coupsRecus)
        {
            if (automate == null) return;
            if (!(dt > 0)) dt = 0;
            bool relance = commence && (!ReferenceEquals(automate, suivi) || (tombeVu && !tombe) || coupsRecus < coupsRecusVus);
            if (!commence || relance)
            {
                Remettre(automate, tombe, coupsRecus);
                return;
            }

            bool etatChange = automate.Etat != etatVu;
            if (coupsRecus > coupsRecusVus) DemarrerLeCoupRecu(dt);
            else if (ageDuCoupRecu >= 0)
            {
                ageDuCoupRecu += dt;
                if (ageDuCoupRecu >= modeles.dureeDuCoupRecu) ageDuCoupRecu = ancienCoupRecu = -1;
            }
            coupsRecusVus = coupsRecus;

            if (tombe && !tombeVu) depuisLaChute = dt;
            else if (tombe) depuisLaChute += dt;
            tombeVu = tombe;

            string nouveau = GesteVoulu(automate, dt, distance, tombe);
            bool nouvelleInstance = nouveau != geste || (EstUnCoup(nouveau) && automate.NumeroDAttaque != numero);
            if (nouvelleInstance)
            {
                Figer();
                geste = nouveau;
                numero = automate.NumeroDAttaque;
                ageDuFondu = etatChange && !tombe ? automate.TempsDansLEtat : dt;
                dureeDuFondu = nouveau == REPOS || nouveau == COURSE ? modeles.fonduVersLeRepos : modeles.fonduVersUnGeste;
                tempsDuRepos = ageDuFondu;
                // La course ne compte que ce que le héros a parcouru depuis qu'il est libre : la part de l'image passée
                // dans le nouvel état, à vitesse égale sur l'image.
                distanceDeLaCourse = etatChange && dt > 0 ? distance * Math.Min(1, ageDuFondu / dt) : distance;
            }
            else
            {
                ageDuFondu += dt;
                tempsDuRepos += dt;
                distanceDeLaCourse += distance;
            }
            instant = InstantDe(geste, automate);
            if (figees.Count > 0 && (dureeDuFondu <= 0 || ageDuFondu >= dureeDuFondu)) figees.Clear();
            etatVu = automate.Etat;
            Composer();
        }

        // Le repos, ou la chute si le héros est tombé, sans fondu ni coup reçu.
        void Remettre(Heros automate, bool tombe, int coupsRecus)
        {
            commence = true;
            suivi = automate;
            etatVu = automate.Etat;
            tombeVu = tombe;
            coupsRecusVus = coupsRecus;
            figees.Clear();
            ageDuCoupRecu = ancienCoupRecu = -1;
            tempsDuRepos = 0;
            distanceDeLaCourse = 0;
            depuisLaChute = 0;
            geste = GesteVoulu(automate, 0, 0, tombe);
            numero = automate.NumeroDAttaque;
            ageDuFondu = 0;
            dureeDuFondu = 0;
            instant = InstantDe(geste, automate);
            Composer();
        }

        string GesteVoulu(Heros automate, float dt, float distance, bool tombe)
        {
            if (tombe) return CHUTE;
            if (automate.Etat != EtatDuHeros.Libre) return GesteJoue(automate.Etat, automate.AttaqueEnCours, jouables);
            if (dt <= 0) return geste == COURSE ? COURSE : REPOS;
            return automate.Direction.sqrMagnitude > 0 && distance > 0 ? COURSE : REPOS;
        }

        static bool EstUnCoup(string geste) =>
            geste == ATTAQUE || geste == ATTAQUE_2 || geste == ATTAQUE_3 || geste == COUP_DE_DASH || geste == SPECIALE || geste == ULTIME;

        // Le geste que joue l'état `etat`, l'attaque `attaque` figée à sa pression, sur un corps qui joue les gestes
        // facultatifs `jouables` : celui de l'état, et pour l'élan, le coup et la récupération de l'attaque, le geste de ce
        // coup (`CalageDesGestes.GesteDuCoup`). Nul pour Libre.
        public static string GesteJoue(EtatDuHeros etat, AttaqueDuHeros attaque, IEnumerable<string> jouables)
        {
            string g = GesteDeLEtat(etat);
            return g == ATTAQUE ? CalageDesGestes.GesteDuCoup(attaque, jouables) : g;
        }

        // La famille de geste que joue l'état `etat` de l'automate : `attaque` pour tout coup de l'attaque, quel que soit le
        // geste qui le joue (`GesteJoue`) ; nul pour Libre, qui joue le repos ou la course.
        public static string GesteDeLEtat(EtatDuHeros etat)
        {
            switch (etat)
            {
                case EtatDuHeros.Elan:
                case EtatDuHeros.Coup:
                case EtatDuHeros.Recuperation: return ATTAQUE;
                case EtatDuHeros.Dash: return DASH;
                case EtatDuHeros.Parade:
                case EtatDuHeros.RecuperationDeLaParade: return PARADE;
                case EtatDuHeros.ElanDeLaSpeciale:
                case EtatDuHeros.CoupDeLaSpeciale:
                case EtatDuHeros.RecuperationDeLaSpeciale: return SPECIALE;
                case EtatDuHeros.ElanDeLUltime:
                case EtatDuHeros.CoupDeLUltime:
                case EtatDuHeros.RecuperationDeLUltime: return ULTIME;
                default: return null;
            }
        }

        double InstantDe(string g, Heros automate)
        {
            switch (g)
            {
                case REPOS: return EnBoucle(tempsDuRepos, Duree(REPOS));
                case COURSE:
                    float cycle = calage.gestes.TryGetValue(COURSE, out var c) ? c.cycle : 0;
                    return cycle > 0 ? EnBoucle(distanceDeLaCourse / cycle * Duree(COURSE), Duree(COURSE)) : 0;
                case CHUTE: return Math.Min(depuisLaChute, Duree(CHUTE));
                default: return InstantDansLEtat(automate.Etat, automate.TempsDansLEtat, automate.AttaqueEnCours, heros, calage, durees, modeles.vitesseMaximaleDeLElan, g);
            }
        }

        // L'instant de l'animation `geste` que joue l'état `etat` après `temps` secondes de jeu dedans, d'après son calage ;
        // 0 pour Libre. Sans `geste`, celui de la famille de l'état (`GesteDeLEtat`). `attaque` est l'attaque figée à sa
        // pression. L'élan joue de son départ (`DepartDeLElan`) jusqu'au début du coup, jamais à plus de
        // `vitesseMaximaleDeLElan` fois la vitesse de l'animation.
        public static double InstantDansLEtat(EtatDuHeros etat, float temps, AttaqueDuHeros attaque, ReglagesDuHeros r, CalageDesGestes.Calage calage,
            IReadOnlyDictionary<string, float> durees, float vitesseMaximaleDeLElan, string geste = null)
        {
            string g = GesteDeLEtat(etat);
            if (g == null) return 0;
            if (geste != null) g = geste;
            double duree = durees != null && durees.TryGetValue(g, out float d) ? d : 0;
            calage.gestes.TryGetValue(g, out var cale);
            double debut = cale != null && cale.repere != null ? cale.debut : 0;
            double fin = cale != null && cale.repere != null ? cale.fin : duree;
            double depuis = cale != null && cale.repere != null ? cale.DepartDeLElan : 0;
            switch (etat)
            {
                case EtatDuHeros.Elan: return JouerLElan(temps, attaque.elan, depuis, debut, vitesseMaximaleDeLElan);
                case EtatDuHeros.Coup: return debut + Part(temps, attaque.coup) * (fin - debut);
                case EtatDuHeros.Recuperation: return fin + Part(temps, attaque.recuperation) * (duree - fin);
                case EtatDuHeros.ElanDeLaSpeciale: return JouerLElan(temps, r.dureeDeLElanDeLaSpeciale, depuis, debut, vitesseMaximaleDeLElan);
                case EtatDuHeros.CoupDeLaSpeciale: return debut + Part(temps, r.dureeDuCoupDeLaSpeciale) * (fin - debut);
                case EtatDuHeros.RecuperationDeLaSpeciale: return fin + Part(temps, r.dureeDeLaRecuperationDeLaSpeciale) * (duree - fin);
                case EtatDuHeros.ElanDeLUltime: return JouerLElan(temps, r.dureeDeLElanDeLUltime, depuis, debut, vitesseMaximaleDeLElan);
                case EtatDuHeros.CoupDeLUltime: return debut + Part(temps, r.dureeDuCoupDeLUltime) * (fin - debut);
                case EtatDuHeros.RecuperationDeLUltime: return fin + Part(temps, r.dureeDeLaRecuperationDeLUltime) * (duree - fin);
                case EtatDuHeros.Dash: return InstantDansLaPortion(calage, g, duree, temps, r.dureeDuDash);
                case EtatDuHeros.Parade:
                    // La garde se lève à la vitesse de l'animation, en la durée de la parade au plus, puis la portion de
                    // garde dure le reste du blocage.
                    double levee = Math.Min(debut, r.dureeDeLaParade);
                    if (temps < levee) return levee > 0 ? temps / levee * debut : debut;
                    double tenue = r.dureeDeLaParade - levee;
                    return tenue > 0 ? debut + Part(temps - levee, tenue) * (fin - debut) : fin;
                case EtatDuHeros.RecuperationDeLaParade: return fin + Part(temps, r.dureeDeLaRecuperationDeLaParade) * (duree - fin);
                default: return 0;
            }
        }

        // L'instant où commence l'élan de `elan` secondes de jeu qui finit au début du coup `debut` : son départ `depuis`, ou
        // plus tard si l'élan devait aller à plus de `vitesseMaximale` fois la vitesse de l'animation ; entre 0 et `debut`.
        public static double DepartJoue(double elan, double depuis, double debut, double vitesseMaximale)
        {
            double depart = Math.Max(0, depuis);
            if (vitesseMaximale > 0) depart = Math.Max(depart, debut - vitesseMaximale * Math.Max(0, elan));
            return Math.Min(depart, debut);
        }

        // L'instant de l'animation après `temps` secondes d'un élan de `elan` secondes, de son départ joué au début du coup.
        static double JouerLElan(double temps, double elan, double depuis, double debut, double vitesseMaximale)
        {
            double depart = DepartJoue(elan, depuis, debut, vitesseMaximale);
            return depart + Part(temps, elan) * (debut - depart);
        }

        // L'instant de l'animation `geste` (de `duree` secondes) d'un geste d'un seul tenant joué depuis `temps` secondes en
        // `dureeDeJeu` : sa portion (`CalageDesGestes.PortionDe`), du début à la fin, au prorata.
        public static double InstantDansLaPortion(CalageDesGestes.Calage calage, string geste, double duree, double temps, double dureeDeJeu)
        {
            var (debut, fin) = CalageDesGestes.PortionDe(calage, geste, duree);
            return debut + Part(temps, dureeDeJeu) * (fin - debut);
        }

        // La part écoulée de `duree` après `temps` secondes, de 0 à 1 ; 1 pour une durée nulle.
        static double Part(double temps, double duree) => duree > 0 ? Math.Max(0, Math.Min(1, temps / duree)) : 1;

        static double EnBoucle(double temps, double duree)
        {
            if (duree <= 0) return 0;
            double reste = temps % duree;
            return reste < 0 ? reste + duree : reste;
        }

        double Duree(string g) => durees.TryGetValue(g, out float d) ? d : 0;

        // Les places en cours deviennent les places figées, à l'instant où elles en sont ; les plus légères partent pour
        // laisser une place au nouveau geste.
        void Figer()
        {
            figees.Clear();
            figees.AddRange(places.Where(p => p.poids > 0));
            if (figees.Count < PLACES_MAX) return;
            var gardees = figees.OrderByDescending(p => p.poids).Take(PLACES_MAX - 1).ToList();
            float total = gardees.Sum(p => p.poids);
            figees.Clear();
            foreach (var p in gardees) figees.Add(new Place { geste = p.geste, instant = p.instant, poids = total > 0 ? p.poids / total : 1f / gardees.Count });
        }

        void DemarrerLeCoupRecu(float dt)
        {
            if (ageDuCoupRecu >= 0)
            {
                ancienCoupRecu = InstantDuCoupRecu;
                poidsDeDepartDuCoupRecu = PoidsDuCoupRecu;
            }
            else
            {
                ancienCoupRecu = -1;
                poidsDeDepartDuCoupRecu = 0;
            }
            ageDuCoupRecu = dt;
        }

        // Le poids d'un fondu de `duree` après `age` secondes, de 0 à 1 ; 1 pour un fondu nul.
        static float Montee(double age, float duree) => duree > 0 ? (float)(age / duree) : 1;

        void Composer()
        {
            places.Clear();
            float w = figees.Count == 0 ? 1 : Mathf.Clamp01(Montee(ageDuFondu, dureeDuFondu));
            if (w < 1)
                foreach (var p in figees) places.Add(new Place { geste = p.geste, instant = p.instant, poids = p.poids * (1 - w) });
            places.Add(new Place { geste = geste, instant = instant, poids = w });

            if (ageDuCoupRecu < 0)
            {
                PoidsDuCoupRecu = 0;
                PartDuCoupRecuRemplace = 0;
                return;
            }
            // La couche monte et redescend en `fonduVersLeRepos` : plus courte, la montée laisserait passer à plein la
            // secousse que le clip du coup reçu porte en son début.
            float montee = Montee(ageDuCoupRecu, modeles.fonduVersLeRepos);
            float descente = Montee(modeles.dureeDuCoupRecu - ageDuCoupRecu, modeles.fonduVersLeRepos);
            // Le coup reçu s'efface devant le dash : son poids est réduit de la part du dash dans les places. Mêlée à la
            // roulade, presque à l'opposé, sa pose ferait tourner un os d'un coup.
            float partDuDash = places.Where(p => p.geste == DASH).Sum(p => p.poids);
            PoidsDuCoupRecu = Mathf.Clamp01(Mathf.Min(poidsDeDepartDuCoupRecu + montee, descente)) * Mathf.Clamp01(1 - partDuDash);
            PartDuCoupRecuRemplace = ancienCoupRecu >= 0 ? 1 - Mathf.Clamp01(montee) : 0;
        }
    }
}
