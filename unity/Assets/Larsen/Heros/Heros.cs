using System;
using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    public enum EtatDuHeros
    {
        Libre, Elan, Coup, Recuperation, Dash, Parade, RecuperationDeLaParade,
        ElanDeLaSpeciale, CoupDeLaSpeciale, RecuperationDeLaSpeciale,
        ElanDeLUltime, CoupDeLUltime, RecuperationDeLUltime,
    }

    public enum ActionDuHeros { Attaque, Dash, Parade, Speciale, Ultime }

    // L'automate du héros, sans scène ni image : il reçoit le stick (`Diriger`), les pressions (`Presser`) et le
    // temps qui passe (`Avancer`), et rend le déplacement de chaque pas dans le plan du sol (x, z).
    //
    // Une pression change l'état dans l'appel même : l'action part à l'image où le bouton est pressé, sans
    // attendre un pas de temps ni la musique. Une pression refusée ne relance rien. Cinq actions :
    //   - L'attaque part de Libre, de la récupération d'un coup (le sien, celui de la spéciale, celui de l'ultime) ou du
    //     dash (qu'elle coupe) : élan, coup, récupération, puis Libre. Pendant l'élan, le héros avance de l'avancée du
    //     coup dans son regard, en ligne droite ; il est planté pendant le coup. Il ne touche que pendant le coup, chaque
    //     cible une fois par coup. Elle est refusée pendant l'élan et le coup d'une attaque, d'une spéciale ou d'un
    //     ultime, pendant la parade et sa récupération.
    //   - Sans genre d'arme, l'attaque choisit son coup à la pression (`Arme`) :
    //       · pendant le dash, ou dans la fenêtre du coup de dash qui suit sa fin, c'est le coup de dash ;
    //       · pendant la récupération d'un coup de la suite, ou dans le délai de la suite qui suit sa fin (naturelle, ou
    //         abrégée par un mouvement), c'est le coup suivant de la suite ; après le dernier, le premier ;
    //       · sinon, le premier coup de la suite.
    //     Le coup de dash, un dash, une parade, une spéciale ou un ultime ferment la suite : l'attaque suivante repart du
    //     premier coup.
    //   - Avec un genre (`Genre`), l'attaque est le seul coup de ce genre, sans avancée. Une attaque qui n'enchaîne pas (la
    //     masse) garde le héros planté pendant sa récupération : ni l'attaque ni la spéciale ne la coupent, un mouvement ne
    //     l'abrège pas ; le dash, la parade et l'ultime en sortent.
    //   - Le coup se fige à sa pression (`AttaqueEnCours`) : changer d'arme en plein coup ne change pas ce coup.
    //   - La spéciale, plus lente et plus large, part de Libre, de la récupération de l'attaque ou de l'ultime, ou du dash
    //     (qu'elle coupe) : son élan, son coup, sa récupération, puis Libre. Le héros reste planté pendant les trois.
    //     Elle est refusée là où l'attaque l'est, et pendant sa propre récupération : elle ne s'enchaîne pas sur
    //     elle-même.
    //   - Le dash part de tout état sauf d'un dash : il coupe l'attaque, la spéciale et l'ultime à toutes leurs phases,
    //     qui ne touchent plus personne, et la parade. Sa direction se fige à la pression (le stick, sinon le regard) ; il
    //     parcourt sa distance en sa durée, et le héros traverse les corps pendant ce temps seulement.
    //   - La parade part de Libre, de l'attaque, de la spéciale et de l'ultime, à toutes leurs phases (elle les coupe,
    //     comme le dash). Elle est refusée pendant un dash, pendant la parade et sa récupération. Le héros reste planté
    //     pendant la parade, qui bloque (`Bloque`) le temps de sa durée ; vient ensuite la récupération de la parade, qui
    //     ne bloque plus : le héros y marche et le dash y part, mais l'attaque, la spéciale et une nouvelle parade
    //     attendent sa fin. Un mouvement ne l'abrège pas.
    //   - L'ultime ne part que chargé à plein (`UltimePret`), et se vide en partant. Il part alors de tout état, et
    //     coupe ce qu'il interrompt, sauf d'un ultime : pendant son élan et son coup, ni l'attaque, ni la spéciale, ni un
    //     second ultime ne partent ; seuls le dash et la parade le coupent. Coupé, il ne touche plus personne, et sa charge
    //     reste dépensée. Son coup touche tout ce qui est dans son rayon, chaque cible une fois.
    //   - Un mouvement pendant la récupération de l'attaque (si elle enchaîne) ou de l'ultime rend la main aussitôt ; pas
    //     pendant celle de la spéciale.
    // La marche (libre, et pendant la récupération de la parade) suit le stick : sa vitesse monte vers celle du stick en la
    // durée de la montée, et retombe à zéro, stick lâché, en la durée de l'arrêt, toutes deux sous leur plafond. La vitesse
    // change en ligne droite, et le déplacement d'un pas est son intégrale exacte : le même chemin à toute cadence. Toute
    // autre action part d'une vitesse nulle.
    // La charge de l'ultime monte d'un cran par appel de `Charger` (un geste sur le temps), sans dépasser la charge qu'il
    // faut (`ChargeQuIlFaut`).
    // Les effets de l'équipement (`Effets`, déjà bornés par le cœur) s'ajoutent aux réglages : la distance du dash, figée
    // à sa pression et parcourue dans la même durée ; des crans en moins sur la charge qu'il faut à l'ultime, qui ne
    // descend jamais sous un cran. Changer d'effets ne retire rien à une charge déjà acquise : une charge qui atteint ce
    // qu'il faut rend l'ultime prêt. L'effet de dégâts s'ajoute à ceux du coup, figé à sa pression comme lui. Sans
    // effet et sans genre, chaque chiffre est celui du réglage.
    // Le temps qui dépasse une phase passe à la suivante : un long pas ne fait durer aucune phase. Toutes les
    // durées, les fenêtres et la charge viennent du réglage ; des réglages refusés (`ReglagesDuHeros.Fautes`) ne font
    // pas d'automate.
    public sealed class Heros
    {
        readonly ReglagesDuHeros reglage;
        readonly HashSet<object> touchees = new HashSet<object>();
        Vector2 direction;
        Vector2 directionDuDash;
        // La vitesse de la marche, qui monte vers celle du stick et retombe à zéro.
        Vector2 vitesse;
        // La distance du dash en cours, figée à sa pression : le réglage plus l'effet porté alors.
        float distanceDuDashEnCours;
        // L'attaque en cours et l'effet de dégâts porté, figés à sa pression.
        AttaqueDuHeros attaqueEnCours;
        float degatsAjoutesEnCours;
        // Le rang du coup de la suite qui suit le dernier coup parti de la suite.
        int rangSuivant;
        // Les secondes, héros libre, où la suite reste ouverte, puis où l'attaque devient encore le coup de dash ; 0 :
        // fermées.
        float suiteOuverte;
        float coupDeDashOuvert;

        // Ce que l'équipement ajoute aux gestes ; aucun effet tant que personne n'en pose.
        public EffetsDuButin Effets { get; set; } = EffetsDuButin.Aucun;
        // Le genre de l'arme portée ; nul sans arme, ou avec une arme sans genre, tant que personne n'en pose.
        public GenreDArme Genre { get; set; }
        // Le coup qu'une pression d'attaque lancerait maintenant : celui du genre porté ; sans genre, le coup de dash, le
        // coup suivant de la suite ou son premier coup.
        public AttaqueDuHeros Arme
        {
            get
            {
                if (Genre != null) return AttaqueDuHeros.De(reglage, Genre);
                if (Etat == EtatDuHeros.Dash || (Etat == EtatDuHeros.Libre && coupDeDashOuvert > 0)) return AttaqueDuHeros.DuDash(reglage);
                return AttaqueDuHeros.DeLaSuite(reglage, SuiteOuverte ? rangSuivant : 0);
            }
        }
        // Le coup en cours, figé à sa pression, pendant son élan, son coup et sa récupération ; hors d'une attaque, celui
        // d'une pression maintenant.
        public AttaqueDuHeros AttaqueEnCours => EnAttaque ? attaqueEnCours : Arme;
        // Le rang dans la suite du coup en cours, ou de celui d'une pression maintenant ; 0 pour le coup de dash et un genre.
        public int RangDansLaSuite => AttaqueEnCours.rang;
        // Les dégâts du coup de l'attaque, hors bonus du temps : ceux du coup plus l'effet de dégâts porté, figés à la
        // pression pendant l'attaque ; hors d'une attaque, ceux d'une pression maintenant.
        public float DegatsDeLAttaque => EnAttaque ? attaqueEnCours.degats + degatsAjoutesEnCours : Arme.degats + Effets.degats;
        // La distance d'un dash pressé maintenant : le réglage plus l'effet porté.
        public float DistanceDuDash => reglage.distanceDuDash + Effets.dash;
        // La charge qu'il faut à l'ultime : le réglage moins les crans de l'effet porté, jamais sous un cran ; 0 si le réglage
        // n'en demande aucune (l'ultime n'est alors jamais prêt).
        public int ChargeQuIlFaut =>
            reglage.chargeMaximaleDeLUltime > 0 ? Mathf.Max(1, reglage.chargeMaximaleDeLUltime - Effets.crans) : reglage.chargeMaximaleDeLUltime;

        // Le stick, ramené dans le cercle unité, tel que `Diriger` l'a reçu.
        public Vector2 Direction => direction;
        // La vitesse de la marche, en mètres par seconde dans le plan du sol ; nulle hors de la marche.
        public Vector2 Vitesse => vitesse;
        public EtatDuHeros Etat { get; private set; } = EtatDuHeros.Libre;
        // Le temps passé dans l'état, en secondes de jeu.
        public float TempsDansLEtat { get; private set; }
        // Où le héros regarde, de longueur 1 : là que part son coup.
        public Vector2 Regard { get; private set; } = Vector2.up;
        // Compte les coups partis (chaque coup de la suite, le coup de dash, la spéciale, l'ultime) : chacun a ses cibles
        // touchées.
        public int NumeroDAttaque { get; private set; }
        // La charge de l'ultime, de 0 à la charge qu'il faut ; au-dessus quand un effet a baissé ce compte après coup.
        public int ChargeDeLUltime { get; private set; }

        public bool FenetreDuCoupOuverte => Etat == EtatDuHeros.Coup;
        public bool FenetreDeLaSpecialeOuverte => Etat == EtatDuHeros.CoupDeLaSpeciale;
        public bool FenetreDeLUltimeOuverte => Etat == EtatDuHeros.CoupDeLUltime;
        // Le coup en train de toucher : l'attaque, la spéciale ou l'ultime ; nul hors d'une fenêtre de coup.
        public ActionDuHeros? CoupOuvert =>
            FenetreDuCoupOuverte ? ActionDuHeros.Attaque
            : FenetreDeLaSpecialeOuverte ? ActionDuHeros.Speciale
            : FenetreDeLUltimeOuverte ? ActionDuHeros.Ultime
            : (ActionDuHeros?)null;
        public bool TraverseLesCorps => Etat == EtatDuHeros.Dash;
        // La parade bloque pendant sa durée, pas pendant sa récupération.
        public bool Bloque => Etat == EtatDuHeros.Parade;
        // L'ultime a la charge qu'il faut : sa pression part.
        public bool UltimePret => ChargeQuIlFaut > 0 && ChargeDeLUltime >= ChargeQuIlFaut;

        // Des réglages refusés (une suite vide, un coup non réglé) sont une faute qui les nomme.
        public Heros(ReglagesDuHeros reglage)
        {
            var fautes = reglage != null ? reglage.Fautes() : new List<string>();
            if (fautes.Count > 0) throw new ArgumentException("réglages du héros refusés : " + string.Join(" ; ", fautes), nameof(reglage));
            this.reglage = reglage;
        }

        // Le stick, ramené dans le cercle unité.
        public void Diriger(Vector2 stick)
        {
            direction = Vector2.ClampMagnitude(stick, 1f);
            if (RendLaMainAuMouvement && Bouge) Entrer(EtatDuHeros.Libre);
            if ((Etat == EtatDuHeros.Libre || Etat == EtatDuHeros.RecuperationDeLaParade) && Bouge) Regard = direction.normalized;
        }

        // Un geste sur le temps charge l'ultime d'un cran, sans dépasser la charge qu'il faut ; une charge déjà au-dessus
        // n'est jamais baissée.
        public void Charger()
        {
            if (ChargeDeLUltime >= ChargeQuIlFaut) return;
            ChargeDeLUltime = Mathf.Min(ChargeQuIlFaut, ChargeDeLUltime + reglage.chargeParGesteJuste);
        }

        // `visee` : un point visé (la souris), qui l'emporte sur le stick pour l'attaque et la spéciale ; zéro sinon.
        public bool Presser(ActionDuHeros action, Vector2 visee = default)
        {
            switch (action)
            {
                case ActionDuHeros.Attaque:
                    if (EnCoup || EnParade || EnRecuperationPlantee) return false;
                    Viser(visee);
                    attaqueEnCours = Arme;
                    degatsAjoutesEnCours = Effets.degats;
                    if (EstDeLaSuite(attaqueEnCours)) rangSuivant = (attaqueEnCours.rang + 1) % AttaqueDuHeros.CoupsDeLaSuite(reglage);
                    FermerLaSuite(attaqueEnCours.duDash);
                    Frapper(EtatDuHeros.Elan);
                    return true;
                case ActionDuHeros.Speciale:
                    if (EnCoup || EnParade || EnRecuperationPlantee || Etat == EtatDuHeros.RecuperationDeLaSpeciale) return false;
                    Viser(visee);
                    FermerLaSuite(true);
                    Frapper(EtatDuHeros.ElanDeLaSpeciale);
                    return true;
                case ActionDuHeros.Parade:
                    if (Etat == EtatDuHeros.Dash || EnParade) return false;
                    if (Bouge) Regard = direction.normalized;
                    FermerLaSuite(true);
                    Entrer(EtatDuHeros.Parade);
                    return true;
                case ActionDuHeros.Ultime:
                    if (!UltimePret || EnUltime) return false;
                    ChargeDeLUltime = 0;
                    FermerLaSuite(true);
                    Frapper(EtatDuHeros.ElanDeLUltime);
                    return true;
                default:
                    if (Etat == EtatDuHeros.Dash) return false;
                    directionDuDash = Bouge ? direction.normalized : Regard;
                    distanceDuDashEnCours = DistanceDuDash;
                    Regard = directionDuDash;
                    FermerLaSuite(true);
                    Entrer(EtatDuHeros.Dash);
                    return true;
            }
        }

        // Fait passer `dt` secondes de jeu ; rend le déplacement du héros pendant ce pas.
        public Vector2 Avancer(float dt)
        {
            var deplacement = Vector2.zero;
            while (dt > 0)
            {
                switch (Etat)
                {
                    case EtatDuHeros.Libre:
                        deplacement += Marcher(dt);
                        suiteOuverte = Mathf.Max(0, suiteOuverte - dt);
                        coupDeDashOuvert = Mathf.Max(0, coupDeDashOuvert - dt);
                        TempsDansLEtat += dt;
                        dt = 0;
                        break;
                    case EtatDuHeros.Elan:
                        float avance = Mathf.Min(dt, attaqueEnCours.elan - TempsDansLEtat);
                        if (avance > 0) deplacement += Regard * (attaqueEnCours.avancee / attaqueEnCours.elan * avance);
                        dt = Ecouler(dt, attaqueEnCours.elan, EtatDuHeros.Coup);
                        break;
                    case EtatDuHeros.Coup:
                        dt = Ecouler(dt, attaqueEnCours.coup, EtatDuHeros.Recuperation);
                        break;
                    case EtatDuHeros.Recuperation:
                        dt = Ecouler(dt, attaqueEnCours.recuperation, EtatDuHeros.Libre);
                        break;
                    case EtatDuHeros.Dash:
                        float pas = Mathf.Min(dt, reglage.dureeDuDash - TempsDansLEtat);
                        if (pas > 0) deplacement += directionDuDash * (distanceDuDashEnCours / reglage.dureeDuDash * pas);
                        dt = Ecouler(dt, reglage.dureeDuDash, EtatDuHeros.Libre);
                        break;
                    case EtatDuHeros.Parade:
                        dt = Ecouler(dt, reglage.dureeDeLaParade, EtatDuHeros.RecuperationDeLaParade);
                        break;
                    case EtatDuHeros.RecuperationDeLaParade:
                        float marche = Mathf.Min(dt, reglage.dureeDeLaRecuperationDeLaParade - TempsDansLEtat);
                        if (marche > 0) deplacement += Marcher(marche);
                        dt = Ecouler(dt, reglage.dureeDeLaRecuperationDeLaParade, EtatDuHeros.Libre);
                        break;
                    case EtatDuHeros.ElanDeLaSpeciale:
                        dt = Ecouler(dt, reglage.dureeDeLElanDeLaSpeciale, EtatDuHeros.CoupDeLaSpeciale);
                        break;
                    case EtatDuHeros.CoupDeLaSpeciale:
                        dt = Ecouler(dt, reglage.dureeDuCoupDeLaSpeciale, EtatDuHeros.RecuperationDeLaSpeciale);
                        break;
                    case EtatDuHeros.RecuperationDeLaSpeciale:
                        dt = Ecouler(dt, reglage.dureeDeLaRecuperationDeLaSpeciale, EtatDuHeros.Libre);
                        break;
                    case EtatDuHeros.ElanDeLUltime:
                        dt = Ecouler(dt, reglage.dureeDeLElanDeLUltime, EtatDuHeros.CoupDeLUltime);
                        break;
                    case EtatDuHeros.CoupDeLUltime:
                        dt = Ecouler(dt, reglage.dureeDuCoupDeLUltime, EtatDuHeros.RecuperationDeLUltime);
                        break;
                    case EtatDuHeros.RecuperationDeLUltime:
                        dt = Ecouler(dt, reglage.dureeDeLaRecuperationDeLUltime, EtatDuHeros.Libre);
                        break;
                }
            }
            return deplacement;
        }

        // Vrai si le coup en cours touche `cible` maintenant : une fenêtre de coup est ouverte, et ce coup ne l'a pas
        // encore touchée.
        public bool Toucher(object cible) => CoupOuvert.HasValue && touchees.Add(cible);

        public bool ADejaTouche(object cible) => touchees.Contains(cible);

        bool Bouge => direction.sqrMagnitude > 0;

        bool EnParade => Etat == EtatDuHeros.Parade || Etat == EtatDuHeros.RecuperationDeLaParade;

        // L'élan ou le coup de l'ultime : ni l'attaque, ni la spéciale, ni un second ultime n'en partent.
        bool EnUltime => Etat == EtatDuHeros.ElanDeLUltime || Etat == EtatDuHeros.CoupDeLUltime;

        // L'élan ou le coup d'une attaque, d'une spéciale ou d'un ultime : ni attaque ni spéciale n'en part.
        bool EnCoup => Etat == EtatDuHeros.Elan || Etat == EtatDuHeros.Coup
            || Etat == EtatDuHeros.ElanDeLaSpeciale || Etat == EtatDuHeros.CoupDeLaSpeciale || EnUltime;

        // L'élan, le coup ou la récupération de l'attaque : l'attaque figée à sa pression y joue.
        bool EnAttaque => Etat == EtatDuHeros.Elan || Etat == EtatDuHeros.Coup || Etat == EtatDuHeros.Recuperation;

        // La récupération d'une attaque qui n'enchaîne pas : ni attaque ni spéciale n'en part, aucun mouvement ne l'abrège.
        bool EnRecuperationPlantee => Etat == EtatDuHeros.Recuperation && !attaqueEnCours.enchaine;

        // Les récupérations qu'un mouvement abrège : celle d'une attaque qui enchaîne et celle de l'ultime.
        bool RendLaMainAuMouvement => (Etat == EtatDuHeros.Recuperation && attaqueEnCours.enchaine) || Etat == EtatDuHeros.RecuperationDeLUltime;

        // Un coup de la suite : ni un genre, ni le coup de dash.
        static bool EstDeLaSuite(AttaqueDuHeros a) => a.genre == null && !a.duDash;

        // La suite reste ouverte pendant la récupération d'un coup de la suite, puis, héros libre, pendant son délai.
        bool SuiteOuverte => (Etat == EtatDuHeros.Recuperation && EstDeLaSuite(attaqueEnCours)) || (Etat == EtatDuHeros.Libre && suiteOuverte > 0);

        // Ferme la fenêtre du coup de dash et le délai de la suite ; avec `suite`, la suite repart aussi du premier coup.
        void FermerLaSuite(bool suite)
        {
            coupDeDashOuvert = 0;
            suiteOuverte = 0;
            if (suite) rangSuivant = 0;
        }

        void Viser(Vector2 visee)
        {
            if (visee.sqrMagnitude > 0) Regard = visee.normalized;
            else if (Bouge) Regard = direction.normalized;
        }

        // Un coup part : ses cibles touchées repartent de zéro.
        void Frapper(EtatDuHeros elan)
        {
            NumeroDAttaque++;
            touchees.Clear();
            Entrer(elan);
        }

        // Passe `dt` dans une phase de `duree` ; rend ce qui dépasse, la phase finie, et entre dans `suivant`.
        float Ecouler(float dt, float duree, EtatDuHeros suivant)
        {
            float reste = duree - TempsDansLEtat;
            if (dt < reste)
            {
                TempsDansLEtat += dt;
                return 0;
            }
            Entrer(suivant);
            return dt - Mathf.Max(reste, 0);
        }

        // La marche pendant `dt` : la vitesse va en ligne droite vers celle du stick, au taux de la montée (ou de l'arrêt,
        // stick lâché), et le déplacement est l'aire exacte sous elle, la cible atteinte en cours de pas comprise. Une durée
        // nulle donne la vitesse du stick d'un coup.
        Vector2 Marcher(float dt)
        {
            var cible = direction * reglage.vitesseDeMarche;
            float duree = Bouge ? reglage.DureeDeLaMontee : reglage.DureeDeLArret;
            float ecart = (cible - vitesse).magnitude;
            if (ecart <= 0 || !(duree > 0) || !(reglage.vitesseDeMarche > 0))
            {
                vitesse = cible;
                return cible * dt;
            }
            float taux = reglage.vitesseDeMarche / duree;
            float atteinte = ecart / taux;
            if (atteinte >= dt)
            {
                var fin = Vector2.MoveTowards(vitesse, cible, taux * dt);
                var parcours = Milieu(vitesse, fin) * dt;
                vitesse = fin;
                return parcours;
            }
            var avant = Milieu(vitesse, cible) * atteinte + cible * (dt - atteinte);
            vitesse = cible;
            return avant;
        }

        // Le milieu de deux vitesses : la vitesse moyenne d'un changement en ligne droite.
        static Vector2 Milieu(Vector2 a, Vector2 b) => (a + b) / (1f + 1f);

        void Entrer(EtatDuHeros etat)
        {
            if (((etat == EtatDuHeros.Recuperation && attaqueEnCours.enchaine) || etat == EtatDuHeros.RecuperationDeLUltime) && Bouge) etat = EtatDuHeros.Libre;
            if (etat == EtatDuHeros.Libre)
            {
                // Un coup de la suite fini, ou sa récupération abrégée, ouvre le délai de la suite ; un dash fini, la
                // fenêtre du coup de dash.
                if (EnAttaque && EstDeLaSuite(attaqueEnCours)) suiteOuverte = reglage.delaiDeLaSuite;
                if (Etat == EtatDuHeros.Dash) coupDeDashOuvert = reglage.fenetreDuCoupDeDash;
                if (Bouge) Regard = direction.normalized;
            }
            // La marche ne passe que de Libre à la récupération de la parade, et retour : toute autre action part arrêtée.
            if (etat != EtatDuHeros.Libre && etat != EtatDuHeros.RecuperationDeLaParade) vitesse = Vector2.zero;
            Etat = etat;
            TempsDansLEtat = 0;
        }
    }
}
