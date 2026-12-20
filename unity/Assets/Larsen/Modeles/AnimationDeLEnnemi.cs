using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // L'animation d'un ennemi sur son squelette, sans scène ni image : l'automate mène, l'animation suit. À chaque image, on
    // lui donne l'automate (`Ennemi`), l'horloge du morceau et les échantillons joués, et la distance que son corps a
    // parcourue ; elle rend les places à poser (un geste, l'instant de son animation, son poids) et la couche du coup
    // reçu. Le temps se lit sur l'horloge audio, jamais sur les images : des images qui passent sans que l'horloge bouge ne
    // changent pas la pose, et le même état donne les mêmes places, quelle que soit la cadence. Sans morceau qui joue, rien
    // de ce qui se compte en temps ne s'écoule.
    //   - Le geste de chaque état : en attente, `repos`, qui boucle ; en approche, `marche`, qui avance son cycle de la
    //     distance parcourue sur les mètres par cycle du calage, sauf quand un coup le repousse ; en annonce et en
    //     récupération, `annonce` ; étourdi, `etourdi`, qui boucle depuis le début de l'étourdissement ; à terre après un
    //     coup fort, `projection`, joué de l'image où il y est jusqu'à l'instant où il se relève : il est debout à la fin ;
    //     tombé, `chute`, joué une fois depuis sa chute, qui tient sa dernière pose.
    //   - L'annonce se lit sur l'attaque : l'animation reste à son départ (le « depuis » du calage, ou son début) jusqu'au
    //     temps du début de l'annonce, puis va de ce départ à son repère de coup (le seul instant du calage), en ligne
    //     droite, jusqu'à l'échantillon du départ du coup, qui est celui de la frappe sauf pour un tir. Après ce départ, le
    //     reste de l'animation se joue en `tempsDeDetente` temps du morceau, puis tient sa dernière pose jusqu'à la fin de
    //     la récupération. Le contrôle des modèles borne la vitesse de cette montée (`CalageDesGestes.FautesDeLAnnonce`).
    //   - Le coup reçu (ses points de vie qui baissent sans qu'il tombe) est une couche par-dessus, pendant
    //     `dureeDuCoupRecuDUnEnnemi` secondes du morceau : il joue sa portion (celle du calage, ou son animation entière) en
    //     cette durée ; son poids monte en `fonduDUnEnnemiVersUnGeste` et redescend en `fonduDUnEnnemiVersUneBoucle`
    //     jusqu'à 0 à sa fin ; il ne change pas le geste en cours. Pendant l'annonce, il finit au plus tard au départ du
    //     coup de l'attaque en cours : à cet échantillon, son poids est 0 et la pose est celle de l'annonce, l'arme à son
    //     repère de coup. Un coup reçu pendant un autre reprend du poids où l'autre en était.
    //   - Les fondus. Un nouveau geste (un autre geste, ou une nouvelle attaque) fige les places en cours à leur instant, et
    //     le nouveau monte de 0 à 1 : en `fonduDUnEnnemiVersUneBoucle` vers une boucle (le repos, la marche, l'étourdi), en
    //     `fonduDUnEnnemiVersUnGeste` vers tout autre geste. Le fondu commence à l'image du changement d'état, son âge
    //     compte en secondes du morceau. Les places figées sont au plus `AnimationDuHeros.PLACES_MAX` moins une ; les plus
    //     légères partent.
    //   - La relance (un autre automate, ou le retour après sa chute) rend le geste de l'état sans fondu ni coup reçu. Le
    //     premier passage aussi.
    // Le fondu ne retarde rien : l'automate a déjà changé d'état, et l'animation ne lui rend rien.
    public sealed class AnimationDeLEnnemi : IAnimationDuSquelette
    {
        public const string REPOS = "repos";
        public const string MARCHE = "marche";
        public const string ANNONCE = "annonce";
        public const string COUP_RECU = "coup-recu";
        public const string PROJECTION = "projection";
        public const string CHUTE = "chute";
        public const string ETOURDI = "etourdi";

        readonly ReglagesDesModeles modeles;
        readonly CalageDesGestes.Calage calage;
        readonly IReadOnlyDictionary<string, float> durees;
        readonly float tempsDeDetente;

        readonly List<AnimationDuHeros.Place> figees = new List<AnimationDuHeros.Place>();
        readonly List<AnimationDuHeros.Place> places = new List<AnimationDuHeros.Place>();
        bool commence;
        Ennemi suivi;
        EtatDeLEnnemi etatVu;
        float vieVue;
        long frappeVue;
        string geste;
        double instant;
        float ageDuFondu;
        float dureeDuFondu;
        // L'instant du morceau de la dernière image ; NaN sans morceau qui joue.
        double dernierInstant = double.NaN;
        // L'instant du morceau où le geste en cours a commencé ; NaN s'il a commencé sans morceau qui joue.
        double debutDuGeste = double.NaN;
        double tempsDuRepos;
        double distanceDeLaMarche;
        // Le coup reçu : son âge (négatif quand il ne joue pas), l'instant figé de celui qu'il a remplacé (négatif sans), et
        // le poids d'où il est reparti.
        double ageDuCoupRecu = -1;
        double ancienCoupRecu = -1;
        float poidsDeDepartDuCoupRecu;
        // L'âge auquel le coup reçu en cours finit : sa durée, ou moins pendant une annonce, au départ de son coup.
        double finDuCoupRecu;

        // `tempsDeDetente` : les temps du morceau en lesquels le reste de l'annonce se joue après le départ du coup.
        public AnimationDeLEnnemi(ReglagesDesModeles modeles, CalageDesGestes.Calage calage, IReadOnlyDictionary<string, float> durees, float tempsDeDetente)
        {
            this.modeles = modeles ?? throw new ArgumentNullException(nameof(modeles));
            this.calage = calage ?? throw new ArgumentNullException(nameof(calage));
            this.durees = durees ?? throw new ArgumentNullException(nameof(durees));
            this.tempsDeDetente = tempsDeDetente;
        }

        public AnimationDeLEnnemi(ReglagesDesModeles modeles, CorpsDesEnnemis.CorpsDUnType corps, float tempsDeDetente)
            : this(modeles, corps.Calage, corps.Durees(), tempsDeDetente) { }

        public IReadOnlyList<AnimationDuHeros.Place> Places => places;
        public string Geste => geste;
        public double Instant => instant;
        public bool EnFondu => figees.Count > 0;
        public float PoidsDuCoupRecu { get; private set; }
        public double InstantDuCoupRecu => ageDuCoupRecu < 0 ? 0 : AnimationDuHeros.InstantDansLaPortion(calage, COUP_RECU, Duree(COUP_RECU), ageDuCoupRecu, modeles.dureeDuCoupRecuDUnEnnemi);
        public double InstantDuCoupRecuRemplace => ancienCoupRecu < 0 ? 0 : ancienCoupRecu;
        public float PartDuCoupRecuRemplace { get; private set; }
        // L'instant du repère de coup de l'annonce, en secondes de son animation ; 0 si le calage ne le dit pas.
        public double RepereDeLAnnonce => calage.gestes.TryGetValue(ANNONCE, out var c) && c.repere != null ? Math.Max(0, c.debut) : 0;
        // L'instant d'où part la montée de l'annonce, en secondes de son animation : son « depuis », borné entre 0 et le
        // repère ; 0 si le calage ne le dit pas.
        public double DepartDeLAnnonce => calage.gestes.TryGetValue(ANNONCE, out var c) && c.repere != null ? Math.Max(0, Math.Min(c.DepartDeLElan, RepereDeLAnnonce)) : 0;

        // Une image : l'automate `automate` a joué ; `horloge` (nulle sans morceau qui joue) a joué `echantillons` ; son corps a
        // parcouru `distance` mètres à l'horizontale.
        public void Avancer(Ennemi automate, Horloge horloge, long echantillons, float distance)
        {
            if (automate == null) return;
            double maintenant = horloge != null ? horloge.Instant(echantillons) : double.NaN;
            float dt = !double.IsNaN(maintenant) && !double.IsNaN(dernierInstant) ? (float)Math.Max(0, maintenant - dernierInstant) : 0;
            if (!double.IsNaN(maintenant)) dernierInstant = maintenant;
            var etat = automate.Etat;
            bool relance = commence && (!ReferenceEquals(automate, suivi) || (etatVu == EtatDeLEnnemi.Tombe && etat != EtatDeLEnnemi.Tombe));
            if (!commence || relance)
            {
                Remettre(automate, horloge, maintenant);
                return;
            }

            if (automate.PointsDeVie < vieVue && etat != EtatDeLEnnemi.Tombe) DemarrerLeCoupRecu(dt);
            else if (ageDuCoupRecu >= 0) ageDuCoupRecu += dt;
            vieVue = automate.PointsDeVie;
            if (ageDuCoupRecu >= 0)
            {
                // Pendant l'annonce, le coup reçu finit au plus tard au départ du coup : l'attaque se lit sur le corps. La fin
                // ne fait que reculer, jusqu'au prochain coup reçu.
                if (etat == EtatDeLEnnemi.Annonce && !double.IsNaN(maintenant))
                    finDuCoupRecu = Math.Min(finDuCoupRecu, ageDuCoupRecu + Math.Max(0, automate.Attaque.InstantDuDepart - maintenant));
                if (ageDuCoupRecu >= finDuCoupRecu) ageDuCoupRecu = ancienCoupRecu = -1;
            }

            string nouveau = GesteDeLEtat(etat);
            bool nouvelleAttaque = nouveau == ANNONCE && automate.Attaque.Frappe != frappeVue;
            if (nouveau != geste || nouvelleAttaque)
            {
                Figer();
                geste = nouveau;
                frappeVue = automate.Attaque.Frappe;
                ageDuFondu = dt;
                dureeDuFondu = CalageDesGestes.ENNEMI.Boucle(nouveau) ? modeles.fonduDUnEnnemiVersUneBoucle : modeles.fonduDUnEnnemiVersUnGeste;
                debutDuGeste = maintenant;
                tempsDuRepos = dt;
                distanceDeLaMarche = 0;
            }
            else
            {
                ageDuFondu += dt;
                tempsDuRepos += dt;
                if (double.IsNaN(debutDuGeste)) debutDuGeste = maintenant;
            }
            if (geste == MARCHE && !automate.Repousse && distance > 0) distanceDeLaMarche += distance;
            instant = InstantDe(automate, horloge, maintenant);
            if (figees.Count > 0 && (dureeDuFondu <= 0 || ageDuFondu >= dureeDuFondu)) figees.Clear();
            etatVu = etat;
            Composer();
        }

        // Le geste de l'état, sans fondu ni coup reçu.
        void Remettre(Ennemi automate, Horloge horloge, double maintenant)
        {
            commence = true;
            suivi = automate;
            etatVu = automate.Etat;
            vieVue = automate.PointsDeVie;
            figees.Clear();
            ageDuCoupRecu = ancienCoupRecu = -1;
            geste = GesteDeLEtat(automate.Etat);
            frappeVue = automate.Attaque.Frappe;
            ageDuFondu = 0;
            dureeDuFondu = 0;
            debutDuGeste = maintenant;
            tempsDuRepos = 0;
            distanceDeLaMarche = 0;
            instant = InstantDe(automate, horloge, maintenant);
            Composer();
        }

        // Le geste que joue l'état `etat` de l'automate.
        public static string GesteDeLEtat(EtatDeLEnnemi etat)
        {
            switch (etat)
            {
                case EtatDeLEnnemi.Approche: return MARCHE;
                case EtatDeLEnnemi.Annonce:
                case EtatDeLEnnemi.Recuperation: return ANNONCE;
                case EtatDeLEnnemi.Etourdi: return ETOURDI;
                case EtatDeLEnnemi.ATerre: return PROJECTION;
                case EtatDeLEnnemi.Tombe: return CHUTE;
                default: return REPOS;
            }
        }

        double InstantDe(Ennemi automate, Horloge horloge, double maintenant)
        {
            double depuis = double.IsNaN(maintenant) || double.IsNaN(debutDuGeste) ? 0 : Math.Max(0, maintenant - debutDuGeste);
            switch (geste)
            {
                case REPOS: return EnBoucle(tempsDuRepos, Duree(REPOS));
                case MARCHE:
                    float cycle = calage.gestes.TryGetValue(MARCHE, out var c) ? c.cycle : 0;
                    return cycle > 0 ? EnBoucle(distanceDeLaMarche / cycle * Duree(MARCHE), Duree(MARCHE)) : 0;
                case ETOURDI: return EnBoucle(depuis, Duree(ETOURDI));
                case CHUTE: return Math.Min(depuis, Duree(CHUTE));
                case PROJECTION:
                {
                    if (double.IsNaN(maintenant)) return instant;
                    double duree = Duree(PROJECTION);
                    double vol = automate.InstantDuRelever - debutDuGeste;
                    return vol > 0 && !double.IsInfinity(vol) ? duree * Part(maintenant - debutDuGeste, vol) : duree;
                }
                case ANNONCE:
                {
                    if (horloge == null || double.IsNaN(maintenant)) return instant;
                    var a = automate.Attaque;
                    double detente = PoseDuCorps.DureeDesTemps(horloge.Carte, a.Frappe, tempsDeDetente);
                    return InstantDeLAnnonce(a, maintenant, DepartDeLAnnonce, RepereDeLAnnonce, Duree(ANNONCE), detente);
                }
                default: return 0;
            }
        }

        // L'instant de l'animation `annonce` (de durée `duree`, son coup à `repere`) que l'attaque `attaque` tient à l'instant
        // `maintenant` du morceau, sa montée partant du début de l'animation.
        public static double InstantDeLAnnonce(AttaqueDeLEnnemi attaque, double maintenant, double repere, double duree, double detente) =>
            InstantDeLAnnonce(attaque, maintenant, 0, repere, duree, detente);

        // L'instant de l'animation `annonce` (de durée `duree`, son coup à `repere`, sa montée partant de `depuis`) que
        // l'attaque `attaque` tient à l'instant `maintenant` du morceau : `depuis` jusqu'au début de l'annonce ; de `depuis`
        // au repère, en ligne droite, jusqu'au départ du coup ; puis le reste de l'animation en `detente` secondes du
        // morceau, et sa fin.
        public static double InstantDeLAnnonce(AttaqueDeLEnnemi attaque, double maintenant, double depuis, double repere, double duree, double detente)
        {
            double depart = attaque.InstantDuDepart;
            depuis = Math.Max(0, Math.Min(depuis, repere));
            if (maintenant <= attaque.InstantDuDebut) return depuis;
            if (maintenant < depart)
                return depart > attaque.InstantDuDebut ? depuis + (repere - depuis) * (maintenant - attaque.InstantDuDebut) / (depart - attaque.InstantDuDebut) : repere;
            return repere + (duree - repere) * Part(maintenant - depart, detente);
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
            if (figees.Count < AnimationDuHeros.PLACES_MAX) return;
            var gardees = figees.OrderByDescending(p => p.poids).Take(AnimationDuHeros.PLACES_MAX - 1).ToList();
            float total = gardees.Sum(p => p.poids);
            figees.Clear();
            foreach (var p in gardees)
                figees.Add(new AnimationDuHeros.Place { geste = p.geste, instant = p.instant, poids = total > 0 ? p.poids / total : 1f / gardees.Count });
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
            finDuCoupRecu = modeles.dureeDuCoupRecuDUnEnnemi;
        }

        // Le poids d'un fondu de `duree` après `age` secondes, de 0 à 1 ; 1 pour un fondu nul.
        static float Montee(double age, float duree) => duree > 0 ? (float)(age / duree) : 1;

        void Composer()
        {
            places.Clear();
            float w = figees.Count == 0 ? 1 : Mathf.Clamp01(Montee(ageDuFondu, dureeDuFondu));
            if (w < 1)
                foreach (var p in figees) places.Add(new AnimationDuHeros.Place { geste = p.geste, instant = p.instant, poids = p.poids * (1 - w) });
            places.Add(new AnimationDuHeros.Place { geste = geste, instant = instant, poids = w });

            if (ageDuCoupRecu < 0)
            {
                PoidsDuCoupRecu = 0;
                PartDuCoupRecuRemplace = 0;
                return;
            }
            float montee = Montee(ageDuCoupRecu, modeles.fonduDUnEnnemiVersUnGeste);
            float descente = Montee(finDuCoupRecu - ageDuCoupRecu, modeles.fonduDUnEnnemiVersUneBoucle);
            PoidsDuCoupRecu = Mathf.Clamp01(Mathf.Min(poidsDeDepartDuCoupRecu + montee, descente));
            PartDuCoupRecuRemplace = ancienCoupRecu >= 0 ? 1 - Mathf.Clamp01(montee) : 0;
        }
    }
}
