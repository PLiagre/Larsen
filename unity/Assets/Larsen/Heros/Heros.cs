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
    //     dash (qu'elle coupe) : élan, coup, récupération, puis Libre. Le héros reste planté pendant l'élan et le coup ;
    //     il ne touche que pendant le coup, chaque cible une fois par attaque. Elle est refusée pendant l'élan et le
    //     coup d'une attaque, d'une spéciale ou d'un ultime, pendant la parade et sa récupération.
    //   - L'attaque est celle de l'arme portée (`Genre`, `Arme`) : les durées, la portée, le demi-angle et les dégâts de
    //     son genre, ou ceux du premier coup de la suite des réglages sans genre. Elle se fige à sa pression (`AttaqueEnCours`) : changer d'arme en plein
    //     coup ne change pas ce coup. Une attaque qui n'enchaîne pas (la masse) garde le héros planté pendant sa
    //     récupération : ni l'attaque ni la spéciale ne la coupent, un mouvement ne l'abrège pas ; le dash, la parade et
    //     l'ultime en sortent.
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
    // La charge de l'ultime monte d'un cran par appel de `Charger` (un geste sur le temps), sans dépasser la charge qu'il
    // faut (`ChargeQuIlFaut`).
    // Les effets de l'équipement (`Effets`, déjà bornés par le cœur) s'ajoutent aux réglages : la distance du dash, figée
    // à sa pression et parcourue dans la même durée ; des crans en moins sur la charge qu'il faut à l'ultime, qui ne
    // descend jamais sous un cran. Changer d'effets ne retire rien à une charge déjà acquise : une charge qui atteint ce
    // qu'il faut rend l'ultime prêt. L'effet de dégâts s'ajoute à ceux de l'attaque, figé à sa pression comme elle. Sans
    // effet et sans genre, chaque chiffre est celui du réglage.
    // Le temps qui dépasse une phase passe à la suivante : un long pas ne fait durer aucune phase. Toutes les
    // durées et la charge viennent du réglage.
    public sealed class Heros
    {
        readonly ReglagesDuHeros reglage;
        readonly HashSet<object> touchees = new HashSet<object>();
        Vector2 direction;
        Vector2 directionDuDash;
        // La distance du dash en cours, figée à sa pression : le réglage plus l'effet porté alors.
        float distanceDuDashEnCours;
        // L'attaque en cours et l'effet de dégâts porté, figés à sa pression.
        AttaqueDuHeros attaqueEnCours;
        float degatsAjoutesEnCours;

        // Ce que l'équipement ajoute aux gestes ; aucun effet tant que personne n'en pose.
        public EffetsDuButin Effets { get; set; } = EffetsDuButin.Aucun;
        // Le genre de l'arme portée ; nul sans arme, ou avec une arme sans genre, tant que personne n'en pose.
        public GenreDArme Genre { get; set; }
        // L'attaque d'une pression maintenant : celle du genre porté, le premier coup de la suite des réglages sans genre.
        public AttaqueDuHeros Arme => AttaqueDuHeros.De(reglage, Genre);
        // L'attaque en cours, figée à sa pression, pendant son élan, son coup et sa récupération ; hors d'une attaque,
        // celle d'une pression maintenant.
        public AttaqueDuHeros AttaqueEnCours => EnAttaque ? attaqueEnCours : Arme;
        // Les dégâts du coup de l'attaque, hors bonus du temps : ceux de l'attaque plus l'effet de dégâts porté, figés à la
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
        public EtatDuHeros Etat { get; private set; } = EtatDuHeros.Libre;
        // Le temps passé dans l'état, en secondes de jeu.
        public float TempsDansLEtat { get; private set; }
        // Où le héros regarde, de longueur 1 : là que part son coup.
        public Vector2 Regard { get; private set; } = Vector2.up;
        // Compte les coups partis (attaque, spéciale, ultime) : chacun a ses cibles touchées.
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

        public Heros(ReglagesDuHeros reglage)
        {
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
                    Frapper(EtatDuHeros.Elan);
                    return true;
                case ActionDuHeros.Speciale:
                    if (EnCoup || EnParade || EnRecuperationPlantee || Etat == EtatDuHeros.RecuperationDeLaSpeciale) return false;
                    Viser(visee);
                    Frapper(EtatDuHeros.ElanDeLaSpeciale);
                    return true;
                case ActionDuHeros.Parade:
                    if (Etat == EtatDuHeros.Dash || EnParade) return false;
                    if (Bouge) Regard = direction.normalized;
                    Entrer(EtatDuHeros.Parade);
                    return true;
                case ActionDuHeros.Ultime:
                    if (!UltimePret || EnUltime) return false;
                    ChargeDeLUltime = 0;
                    Frapper(EtatDuHeros.ElanDeLUltime);
                    return true;
                default:
                    if (Etat == EtatDuHeros.Dash) return false;
                    directionDuDash = Bouge ? direction.normalized : Regard;
                    distanceDuDashEnCours = DistanceDuDash;
                    Regard = directionDuDash;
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
                        deplacement += direction * (reglage.vitesseDeMarche * dt);
                        TempsDansLEtat += dt;
                        dt = 0;
                        break;
                    case EtatDuHeros.Elan:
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
                        if (marche > 0) deplacement += direction * (reglage.vitesseDeMarche * marche);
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

        void Entrer(EtatDuHeros etat)
        {
            if (((etat == EtatDuHeros.Recuperation && attaqueEnCours.enchaine) || etat == EtatDuHeros.RecuperationDeLUltime) && Bouge) etat = EtatDuHeros.Libre;
            if (etat == EtatDuHeros.Libre && Bouge) Regard = direction.normalized;
            Etat = etat;
            TempsDansLEtat = 0;
        }
    }
}
