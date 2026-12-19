using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;
using E = Larsen.Captures.ScenarioEnnemisEncaissent;

namespace Larsen.Captures
{
    // Les sons des coups que le héros porte, tels que l'habilleur du Studio les fait partir (groupe « sons-des-coups » :
    // `-larsenScenario sons-des-coups`), deux photos dans l'ordre de leur nom. Le temps du jeu est arrêté et l'horloge audio
    // figée entre deux temps, hors de toute fenêtre : aucun geste n'est sur le temps, et seuls les sons du coup partent. Le
    // scénario donne à l'automate du héros (et à l'ennemi) de petits pas fixes, et lit `HabilleurStudio.SonsPartis` après
    // chaque geste. Il échoue, en disant lequel, si un son attendu manque, s'il en part un de trop, ou si un son joue une
    // autre banque que celle de sa ligne (un repli, ou `dash` à la place de `lame`). Il dit au journal, geste par geste, ce
    // qui a joué.
    //   - « a-trois-coups-sur-le-mannequin » : le héros enchaîne les trois coups de la suite sur le mannequin : chaque coup
    //     siffle de `lame` puis claque, de `impact` pour les deux premiers et de `impact_lourd` pour le troisième. Puis, sur
    //     le même mannequin, un coup de dash (le dash, le sifflement, puis `coup_de_dash`) et la spéciale (le sifflement, puis
    //     `impact_lourd`). La photo est prise sur l'éclat de la spéciale, avec le héros et le mannequin dans l'image.
    //   - « b-pillard-touche-puis-abattu » : un pillard annonce son coup à portée du héros, qui enchaîne les trois coups de la
    //     suite : chacun des deux premiers le touche sans l'abattre (le sifflement, le claquement, puis `ennemi_touche`), le
    //     troisième l'abat (le sifflement et `impact_lourd`, sans `ennemi_touche`). `ennemi_tombe` ne part pas avant son
    //     éclatement, et part une fois à l'image où il éclate. La photo est prise sur ses éclats, avec le héros dans l'image.
    // Le cercle de départ de la salle lancerait le combat sous la photo si le héros s'y tenait : il se retire alors.
    static class ScenarioSonsDesCoups
    {
        const string GROUPE = "sons-des-coups";
        const string TYPE_DU_PILLARD = "contact";
        const int IMAGES_DE_POSE = E.IMAGES_DE_POSE;
        // Le pas que le scénario donne à l'automate du héros, le temps du jeu figé, et le plus de pas qu'une avance attend :
        // une avance qui n'arrive pas échoue au lieu de tourner.
        const float PAS_S = 1f / 240f;
        const int PAS_MAX = 2000;
        // Le temps du morceau où les coups du mannequin partent : à un demi-temps de chaque temps, hors de toute fenêtre.
        const double TEMPS_DU_COUP = 4.5;
        const double MI_TEMPS = 0.5;
        // Les pas du héros qui suivent l'image où son dernier coup touche, ou l'éclatement du pillard : un douzième de seconde,
        // pour que les éclats, partis tous du même point, aient volé et se voient chacun.
        const int PAS_APRES_LE_TOUCHER = 20;
        // La part de la portée de la spéciale où le héros se tient du mannequin.
        const float PART_DE_LA_PORTEE_DE_LA_SPECIALE = 0.5f;

        // Où le héros se tient au départ du groupe : le second scénario l'y relève.
        static Vector3? depart;

        [ScenarioDeCapture(GROUPE, "a-trois-coups-sur-le-mannequin")]
        static IEnumerator TroisCoupsSurLeMannequin(Camera camera)
        {
            E.Ranger();
            Time.timeScale = 0f;
            var controle = E.Retrouver<ControleDuHeros>();
            var mannequin = E.Retrouver<Mannequin>();
            var horloge = E.Retrouver<HorlogeDuMorceau>();
            var habilleur = Habilleur();
            var r = controle.reglages;
            E.Exiger(controle.Genre == null, "le héros porte une arme de genre « " + (controle.Genre != null ? controle.Genre.Nom : "") + " » : la suite des coups ne se joue que sans arme");
            E.Exiger(r.suiteDeLAttaque.Length >= 3, "la suite du héros n'a pas trois coups : " + r.suiteDeLAttaque.Length);
            E.Exiger(mannequin.CoupsRecus == 0, "le mannequin a déjà reçu un coup");
            if (depart == null) depart = controle.transform.position;
            GarderLaSalleEnAttente();
            E.Exiger(controle.Automate.Etat == EtatDuHeros.Libre, "le héros n'est pas libre au départ : " + controle.Automate.Etat);

            var temps = new E.HorlogeFigee(horloge);
            temps.Aller(TEMPS_DU_COUP);
            var versLeHeros = E.Horizontal(controle.transform.position - mannequin.transform.position);
            if (versLeHeros == Vector3.zero) versLeHeros = -Vector3.forward;
            versLeHeros.Normalize();
            var journal = new List<string>();

            // Les trois coups de la suite, chacun pressé à la récupération du précédent.
            string[] claquements = { HabilleurStudio.SON_IMPACT, HabilleurStudio.SON_IMPACT, HabilleurStudio.SON_IMPACT_LOURD };
            for (int rang = 0; rang < 3; rang++)
            {
                if (rang == 0) PlacerDevant(controle, mannequin, versLeHeros, DistanceDeCoup(controle, mannequin, r.suiteDeLAttaque[0].portee));
                int avant = habilleur.SonsPartis.Count;
                Presser(controle, VersLeMannequin(controle, mannequin), rang);
                AvancerJusqua(controle, () => mannequin.CoupsRecus == rang + 1, () => !Coupant(controle.Automate.Etat), "le coup " + (rang + 1) + " touche le mannequin");
                VerifierLesSons(habilleur, avant, "le coup " + (rang + 1) + " de la suite", new[] { HabilleurStudio.SON_LAME, claquements[rang] }, true, journal);
                AvancerJusqua(controle, () => !Coupant(controle.Automate.Etat), () => false, "la fin du coup " + (rang + 1));
            }

            // Le coup de dash : le dash, puis l'attaque pressée dans le même instant le coupe. Le héros se remet à portée.
            FinirLeGeste(controle);
            Avancer(controle, r.delaiDeLaSuite + r.fenetreDuCoupDeDash);
            PlacerDevant(controle, mannequin, versLeHeros, DistanceDeCoup(controle, mannequin, r.coupDeDash.portee));
            int avantLeDash = habilleur.SonsPartis.Count;
            int recusAvantLeDash = mannequin.CoupsRecus;
            E.Exiger(controle.Commander(ActionDuHeros.Dash), "le dash ne part pas : " + controle.Automate.Etat);
            E.Exiger(controle.Commander(ActionDuHeros.Attaque, VersLeMannequin(controle, mannequin)), "l'attaque ne part pas au milieu du dash : " + controle.Automate.Etat);
            E.Exiger(controle.Automate.AttaqueEnCours.duDash, "l'attaque pressée pendant le dash n'est pas le coup de dash");
            AvancerJusqua(controle, () => mannequin.CoupsRecus > recusAvantLeDash, () => !Coupant(controle.Automate.Etat), "le coup de dash touche le mannequin");
            VerifierLesSons(habilleur, avantLeDash, "le coup de dash", new[] { HabilleurStudio.SON_DASH, HabilleurStudio.SON_LAME, HabilleurStudio.SON_COUP_DE_DASH }, false, journal);

            // La spéciale, lancée du même mannequin.
            FinirLeGeste(controle);
            PlacerDevant(controle, mannequin, versLeHeros, r.porteeDeLaSpeciale * PART_DE_LA_PORTEE_DE_LA_SPECIALE);
            int avantLaSpeciale = habilleur.SonsPartis.Count;
            int recusAvantLaSpeciale = mannequin.CoupsRecus;
            E.Exiger(controle.Commander(ActionDuHeros.Speciale, VersLeMannequin(controle, mannequin)), "la spéciale est refusée : " + controle.Automate.Etat);
            AvancerJusqua(controle, () => mannequin.CoupsRecus > recusAvantLaSpeciale, () => !Coupant(controle.Automate.Etat), "la spéciale touche le mannequin");
            VerifierLesSons(habilleur, avantLaSpeciale, "la spéciale", new[] { HabilleurStudio.SON_LAME, HabilleurStudio.SON_IMPACT_LOURD }, true, journal);

            // La photo est prise sur l'éclat de la spéciale : le temps du jeu est arrêté, ils restent en vol.
            for (int i = 0; i < PAS_APRES_LE_TOUCHER; i++)
                Pas(controle, PAS_S);
            var heros = controle.transform.position;
            var cible = mannequin.transform.position;
            var eclats = PositionsDesEclats(controle);
            E.Cadrer(camera, controle, (heros + cible) / 2f, new[] { heros, cible }, eclats);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle);

            E.VerifierLeCadre(camera, controle, new[] { controle.transform.position, mannequin.transform.position }, PositionsDesEclats(controle));
            Dire("a-trois-coups-sur-le-mannequin", journal);
        }

        [ScenarioDeCapture(GROUPE, "b-pillard-touche-puis-abattu")]
        static IEnumerator PillardToucheDabordPuisAbattu(Camera camera)
        {
            var droite = E.DroiteDeLaCamera(camera);
            var controle = MettreEnPlace(droite);
            var horloge = E.Retrouver<HorlogeDuMorceau>();
            var temps = new E.HorlogeFigee(horloge);
            var habilleur = Habilleur();
            var r = controle.reglages;
            var ennemi = E.PoserAPortee(E.Catalogue(), TYPE_DU_PILLARD, controle, horloge, droite);
            E.Exiger(ennemi.reglages.eclateEnTombant, "le pillard livré n'éclate pas en tombant");
            var suite = r.suiteDeLAttaque;
            E.Exiger(suite.Length >= 3, "la suite du héros n'a pas trois coups : " + suite.Length);
            E.Exiger(ennemi.reglages.pointsDeVie > suite[0].degats + suite[1].degats && ennemi.reglages.pointsDeVie <= suite.Sum(c => c.degats),
                "le pillard (" + ennemi.reglages.pointsDeVie + " points) ne survit pas à deux coups de la suite et ne tombe pas au troisième");

            // Le pillard décide son attaque à la première image, puis plus rien ne bouge sur l'horloge : il reste en annonce, planté.
            temps.Aller(E.TEMPS_DE_LA_DECISION + MI_TEMPS);
            yield return null;
            E.Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Annonce, "le pillard n'annonce pas son coup : " + ennemi.Automate.Etat);
            var journal = new List<string>();

            // Les trois coups de la suite : les deux premiers le touchent sans l'abattre, le troisième l'abat.
            var visee = new Vector2(droite.x, droite.z);
            for (int rang = 0; rang < 3; rang++)
            {
                int avant = habilleur.SonsPartis.Count;
                Presser(controle, visee, rang);
                AvancerJusqua(controle, () => controle.CoupsPortes > rang, () => !Coupant(controle.Automate.Etat), "le coup " + (rang + 1) + " touche le pillard");
                if (rang < 2)
                {
                    E.Exiger(ennemi.Touchable, "le coup " + (rang + 1) + " abat le pillard : il devait rester debout");
                    VerifierLesSons(habilleur, avant, "le coup " + (rang + 1) + " sur le pillard", new[] { HabilleurStudio.SON_LAME, HabilleurStudio.SON_IMPACT, HabilleurStudio.SON_ENNEMI_TOUCHE }, false, journal);
                }
                else
                {
                    E.Exiger(ennemi.Automate.Etat == EtatDeLEnnemi.Tombe, "le troisième coup n'abat pas le pillard : " + ennemi.Automate.Etat);
                    VerifierLesSons(habilleur, avant, "le coup qui abat le pillard", new[] { HabilleurStudio.SON_LAME, HabilleurStudio.SON_IMPACT_LOURD }, true, journal);
                }
                AvancerJusqua(controle, () => !Coupant(controle.Automate.Etat), () => false, "la fin du coup " + (rang + 1));
            }

            // Abattu, il glisse : la chute ne part pas avant son éclatement, et part une fois à l'image où il éclate.
            int avantLEclatement = habilleur.SonsPartis.Count;
            for (int pas = 0; !ennemi.Automate.Eclate; pas++)
            {
                E.Exiger(pas < PAS_MAX, "le pillard n'éclate pas en " + PAS_MAX + " pas : il est " + ennemi.Automate.Etat);
                E.Exiger(habilleur.SonsPartis.Count == avantLEclatement, "un son part avant l'éclatement du pillard : " + Liste(habilleur, avantLEclatement));
                ennemi.Avancer(E.PAS_DU_JEU_S);
            }
            VerifierLesSons(habilleur, avantLEclatement, "l'éclatement du pillard", new[] { HabilleurStudio.SON_ENNEMI_TOMBE }, true, journal);

            for (int i = 0; i < PAS_APRES_LE_TOUCHER; i++)
                Pas(controle, PAS_S);
            var heros = controle.transform.position;
            var eclatement = ennemi.transform.position;
            E.Exiger(controle.Eclats.Vivants > 0, "aucun éclat n'est en vol après l'éclatement du pillard");
            E.Cadrer(camera, controle, (heros + eclatement) / 2f, new[] { heros, eclatement }, PositionsDesEclats(controle));
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            PoserLaPose(controle);

            E.Exiger(ennemi != null && ennemi.Automate.Eclate, "le pillard n'est plus éclaté à la photo");
            E.VerifierLeCadre(camera, controle, new[] { controle.transform.position, ennemi.transform.position }, PositionsDesEclats(controle));
            Dire("b-pillard-touche-puis-abattu", journal);
        }

        // ----- les sons -----

        static HabilleurStudio Habilleur()
        {
            var habilleur = Object.FindFirstObjectByType<HabilleurStudio>();
            E.Exiger(habilleur != null, "la scène n'a pas d'habilleur du Studio : aucun son ne se lit");
            E.Exiger(habilleur.catalogue != null && !habilleur.catalogue.EstVide, "l'habilleur du Studio n'a pas de catalogue");
            return habilleur;
        }

        // Les clés des sons partis depuis le rang `depuis`, dans l'ordre.
        static string Liste(HabilleurStudio habilleur, int depuis) =>
            string.Join(", ", habilleur.SonsPartis.Skip(depuis).Select(s => s.cle));

        // Les sons partis depuis `depuis` sont ceux de `attendus`, ni plus ni moins, dans l'ordre si `dansLOrdre`, sinon dans
        // un ordre quelconque mais le premier est celui de `attendus[0]`. Chacun joue la banque de sa ligne, jamais un repli, et
        // part dans la famille des coups. Échoue en nommant le son qui manque, qui est de trop, ou qui joue un repli.
        static void VerifierLesSons(HabilleurStudio habilleur, int depuis, string quoi, string[] attendus, bool dansLOrdre, List<string> journal)
        {
            var partis = habilleur.SonsPartis.Skip(depuis).ToList();
            var cles = partis.Select(s => s.cle).ToList();
            foreach (var parti in partis)
            {
                E.Exiger(parti.cle == parti.banqueDeLaLigne, quoi + " : le son de la banque « " + parti.banqueDeLaLigne + " » joue « " + parti.cle + " », un repli");
                E.Exiger(parti.famille == FamilleDuSon.Coups, quoi + " : le son « " + parti.cle + " » ne part pas dans les coups : " + parti.famille);
            }
            foreach (var attendu in attendus.Distinct())
                E.Exiger(cles.Count(c => c == attendu) == attendus.Count(a => a == attendu),
                    quoi + " : " + cles.Count(c => c == attendu) + " son(s) « " + attendu + " » au lieu de " + attendus.Count(a => a == attendu) + " (partis : " + string.Join(", ", cles) + ")");
            var deTrop = cles.Where(c => !attendus.Contains(c)).Distinct().ToList();
            E.Exiger(deTrop.Count == 0, quoi + " : un son de trop, « " + string.Join("», «", deTrop) + " » (partis : " + string.Join(", ", cles) + ")");
            if (dansLOrdre)
                E.Exiger(cles.SequenceEqual(attendus), quoi + " : les sons ne partent pas dans l'ordre « " + string.Join(", ", attendus) + " » mais « " + string.Join(", ", cles) + " »");
            else
                E.Exiger(cles.Count > 0 && cles[0] == attendus[0], quoi + " : le premier son n'est pas « " + attendus[0] + " » mais « " + (cles.Count > 0 ? cles[0] : "aucun") + " »");
            journal.Add(quoi + " : " + string.Join(", ", partis.Select(s => s.cle + " ×" + s.volume.ToString("0.##") + " à " + s.hauteur.ToString("0.##"))));
        }

        static void Dire(string photo, List<string> journal)
        {
            Debug.Log("SONS DES COUPS : " + photo + "\n  " + string.Join("\n  ", journal));
        }

        // ----- la mise en scène -----

        // Range ce que le scénario précédent a fabriqué, fige le temps du jeu, retire le mannequin, et relève le héros à sa
        // place de départ, tourné vers `vers` : sans cible dans la scène, ses coups ne touchent rien.
        static ControleDuHeros MettreEnPlace(Vector3 vers)
        {
            E.Ranger();
            Time.timeScale = 0f;
            var controle = E.Retrouver<ControleDuHeros>();
            if (depart == null) depart = controle.transform.position;
            var mannequin = Object.FindFirstObjectByType<Mannequin>();
            if (mannequin != null) mannequin.Retirer();
            E.Exiger(controle.Genre == null, "le héros porte une arme de genre « " + (controle.Genre != null ? controle.Genre.Nom : "") + " » : la suite des coups ne se joue que sans arme");
            controle.Relever(depart.Value, Quaternion.LookRotation(vers, Vector3.up));
            Physics.SyncTransforms();
            GarderLaSalleEnAttente();
            E.Exiger(controle.Automate.Etat == EtatDuHeros.Libre, "le héros n'est pas libre au départ : " + controle.Automate.Etat);
            return controle;
        }

        // Pose le héros à `distance` du centre du mannequin, du côté `sens` (du mannequin vers lui), à sa hauteur.
        static void PlacerDevant(ControleDuHeros controle, Mannequin mannequin, Vector3 sens, float distance)
        {
            var place = mannequin.transform.position + sens * distance;
            place.y = controle.transform.position.y;
            controle.Placer(place);
            Physics.SyncTransforms();
        }

        // La distance à laquelle le héros se tient du centre du mannequin pour un coup de portée `portee` : à mi-chemin entre
        // le contact des deux corps et le bout de la portée.
        static float DistanceDeCoup(ControleDuHeros controle, Mannequin mannequin, float portee) =>
            (controle.Corps.radius + mannequin.Rayon + portee + mannequin.Rayon) / 2f;

        static Vector2 VersLeMannequin(ControleDuHeros controle, Mannequin mannequin)
        {
            var vers = mannequin.transform.position - controle.transform.position;
            return new Vector2(vers.x, vers.z);
        }

        // Presse l'attaque vers `visee`, comme le bouton du joueur : elle part, et c'est le coup de rang `rang` de la suite,
        // pas le coup de dash.
        static void Presser(ControleDuHeros controle, Vector2 visee, int rang)
        {
            E.Exiger(controle.Commander(ActionDuHeros.Attaque, visee), "l'attaque du coup " + (rang + 1) + " ne part pas : " + controle.Automate.Etat);
            var attaque = controle.Automate.AttaqueEnCours;
            E.Exiger(!attaque.duDash && attaque.rang == rang, "l'attaque pressée n'est pas le coup " + (rang + 1) + " de la suite : rang " + attaque.rang + (attaque.duDash ? ", coup de dash" : ""));
        }

        // Le héros est dans l'élan ou le coup d'une attaque ou de la spéciale : il n'est pas encore dans sa récupération.
        static bool Coupant(EtatDuHeros etat) =>
            etat == EtatDuHeros.Elan || etat == EtatDuHeros.Coup || etat == EtatDuHeros.ElanDeLaSpeciale || etat == EtatDuHeros.CoupDeLaSpeciale;

        // Un pas de `dt` secondes : l'automate avance, et le corps à squelette lit le même pas, le temps du jeu étant figé.
        static void Pas(ControleDuHeros controle, float dt)
        {
            controle.Avancer(dt);
            if (controle.Gestes.MeneUnSquelette) controle.Gestes.Actualiser(dt);
            GarderLaSalleEnAttente();
        }

        // Fait passer `duree` secondes de jeu par pas fixes.
        static void Avancer(ControleDuHeros controle, float duree)
        {
            for (float t = 0; t < duree; t += PAS_S)
                Pas(controle, PAS_S);
        }

        // Donne à l'automate du héros des pas fixes jusqu'à `but`. Échoue si `perdu` dit que `but` ne viendra plus, ou si
        // `PAS_MAX` pas n'y suffisent.
        static void AvancerJusqua(ControleDuHeros controle, Func<bool> but, Func<bool> perdu, string quoi)
        {
            for (int pas = 0; !but(); pas++)
            {
                E.Exiger(!perdu(), quoi + " n'arrive pas : l'automate est dans l'état " + controle.Automate.Etat + " depuis " + controle.Automate.TempsDansLEtat + " s");
                E.Exiger(pas < PAS_MAX, quoi + " n'arrive pas en " + PAS_MAX + " pas : l'automate est dans l'état " + controle.Automate.Etat + " depuis " + controle.Automate.TempsDansLEtat + " s");
                Pas(controle, PAS_S);
            }
        }

        // Fait passer le temps jusqu'à ce que le héros soit libre.
        static void FinirLeGeste(ControleDuHeros controle) =>
            AvancerJusqua(controle, () => controle.Automate.Etat == EtatDuHeros.Libre, () => false, "le héros libre");

        // Le cercle de départ de la salle lancerait le combat sous la photo si le héros s'y tenait : il se retire alors.
        static void GarderLaSalleEnAttente()
        {
            var salle = Object.FindFirstObjectByType<ControleDeLaSalle>();
            if (salle != null && salle.HerosDansLeCercle()) salle.RetirerLeCercle();
        }

        // Le rendu et la pose du héros lisent l'état tel qu'il est : la dernière image avant la photo le leur dit encore, sans
        // compter sur l'ordre des mises à jour.
        static void PoserLaPose(ControleDuHeros controle)
        {
            controle.Gestes.Actualiser(0f);
            controle.Traces.Dessiner();
        }

        // Les éclats vivants, là où ils sont.
        static Vector3[] PositionsDesEclats(ControleDuHeros controle)
        {
            controle.Traces.Dessiner();
            var eclats = controle.Eclats;
            return Enumerable.Range(0, eclats.Capacite).Where(i => eclats.Vivant(i)).Select(i => eclats.Position(i)).ToArray();
        }
    }
}
