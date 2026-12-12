using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Le mixage au milieu du combat (groupe « mixage » : `-larsenScenario mixage`), avec la caméra de jeu : la première salle
    // est en combat, sa première vague est entrée et ses ennemis sont autour du héros, l'intensité est au maximum et le
    // morceau joue ses quatre couches. Les deux se jouent dans l'ordre de leur nom, « b-ultime » suivant « a-pleines-couches »
    // sur la même scène, la même horloge audio figée et la même caméra. Le temps du jeu est arrêté ; le scénario mène le héros
    // d'un pas fixe, et aucun ennemi ne frappe : l'horloge audio, que lisent les vagues et les ennemis, ne passe jamais le temps
    // où le scénario la pose.
    //   - « a-pleines-couches » : le héros frappe un ennemi, hors du temps, au milieu de la vague. Le scénario échoue si le
    //     plan des couches ne veut pas toutes les couches du morceau, si le coup du héros ne touche aucun ennemi ou ne fait
    //     partir aucun son de la famille des coups depuis l'habilleur du Studio, s'il n'y a pas d'habilleur, si aucune
    //     source de la famille de la musique ou de celle des coups n'existe dans la scène (le contrôle ne prouverait rien), ou
    //     si une source de la scène, l'habilleur et ses enfants compris, joue sans famille ou à un autre volume que le niveau
    //     de sa famille (`Mixage.SourcesHorsDuMixage`) : le message liste ces fautes. Le nombre de sources par famille est écrit
    //     au journal.
    //   - « b-ultime » : l'ultime chargé à plein part pile sur un temps au milieu des ennemis, et le héros avance jusqu'au coup
    //     de l'ultime, l'onde entière autour de lui. Le scénario échoue si la pression ne fait pas partir exactement les sons
    //     qu'un geste ne joue qu'une fois : sur le temps, un son de la banque `ultime` et un de `geste_juste`, rien d'autre ;
    //     hors du temps, le seul son de la banque `ultime` ; si le héros porte une source audio (un second son partirait de
    //     lui) ; si l'ultime ne touche aucun ennemi ou que son onde ne se voit pas ; ou si une source de la scène joue hors du
    //     mixage, comme au premier scénario.
    static class ScenarioMixage
    {
        const int IMAGES_DE_POSE = 10;
        // La fréquence de l'horloge audio figée.
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel le héros entre dans le cercle de départ : la salle s'ouvre sur le suivant.
        const int TEMPS_DE_L_ENTREE = 2;
        // Un demi-temps : à ce point d'un temps, un geste est hors de toute fenêtre du temps.
        const double DEMI_TEMPS = 0.5;
        // Le temps de l'ultime, en temps après l'entrée de la première vague : pile sur un temps, pour que la pression soit
        // jugée sur le temps.
        const double TEMPS_DE_L_ULTIME = 1;
        // Là où le héros se bat, dans l'arène.
        static readonly Vector3 PLACE_DU_COMBAT = new Vector3(2.5f, 0, -2.5f);
        // L'ennemi que le héros frappe se pose à cette part de la portée de son coup, du côté droit de l'écran ; les autres, à
        // cette part du rayon de l'ultime, de sorte que l'ultime les atteint.
        const float PART_DE_LA_PORTEE = 0.8f;
        const float PART_DU_RAYON_DE_L_ULTIME = 0.6f;
        // Les ennemis se répartissent sur un tour complet autour du héros, en degrés.
        const float TOUR_COMPLET_DEG = 360f;
        // Le pas que le scénario donne au héros pour mener un coup jusqu'à son impact, et pour finir un geste, en secondes ; le
        // nombre de pas au-delà duquel un coup ou un geste est dit ne pas finir.
        const float PAS_S = 0.005f;
        const float PAS_DE_FIN_S = 0.01f;
        const int PAS_MAXIMAL = 2000;
        // Le bord de l'image que le héros et les ennemis ne passent pas, en part de l'image.
        const float MARGE_DE_L_IMAGE = 0.02f;

        // Une horloge audio arrêtée là où le scénario la pose : la salle, les ennemis et le jugement du temps ne dépendent pas
        // de la cadence de la capture.
        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        // Ce que « a-pleines-couches » pose et que « b-ultime » reprend : l'horloge figée, l'écart de la caméra au héros, la
        // hauteur du héros et le temps où la première vague est entrée.
        static SourceAudioFigee source;
        static Vector3 ecartDeJeu;
        static float hauteurDuHeros;
        static long tempsDeLaPremiere;

        [ScenarioDeCapture("mixage", "a-pleines-couches")]
        static IEnumerator PleinesCouches(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var combo = Retrouver<ComboDuHeros>();
            var habilleur = RetrouverLHabilleur();
            if (controle.horloge != horloge || combo.heros != controle || combo.horloge != horloge)
                throw new InvalidOperationException("le héros ou son combo ne suivent pas le morceau de la scène");
            if (salle.heros != controle || salle.horloge != horloge) throw new InvalidOperationException("la salle ne suit pas le héros et le morceau de la scène");
            if (!salle.Preparer()) throw new InvalidOperationException("la salle du jeu est refusée : " + salle.Refus);
            if (salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la salle n'attend pas avant d'être lancée : " + salle.Etat);
            if (salle.Donnees.Vagues.Count == 0) throw new InvalidOperationException("la salle du jeu n'a aucune vague");

            // La salle se joue seule, sur son fichier : la run ne charge pas la sienne à l'entrée du cercle.
            salle.AvantDOuvrir = null;
            ecartDeJeu = camera.transform.position - controle.transform.position;
            hauteurDuHeros = controle.transform.position.y;

            // Le morceau repart sur une horloge audio figée, avec les préférences de départ : le fichier du joueur ne déplace
            // pas la fenêtre du temps. La musique se tait : l'horloge figée ne doit pas se recaler sur une source qui avancerait.
            Time.timeScale = 0f;
            source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            double duree = 60.0 / horloge.reglages.tempo;

            // Le héros entre dans le cercle au milieu d'un temps : la salle s'ouvre sur le suivant ; la première vague entre
            // sur son temps.
            controle.Placer(salle.depart.position + Vector3.up * hauteurDuHeros);
            Physics.SyncTransforms();
            camera.transform.position = controle.transform.position + ecartDeJeu;
            source.TempsDsp = horloge.Depart + (TEMPS_DE_L_ENTREE + DEMI_TEMPS) * duree;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            if (salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la salle : " + salle.Etat);
            tempsDeLaPremiere = salle.TempsDOuverture + salle.Donnees.Vagues[0].TempsApres;
            source.TempsDsp = horloge.Depart + tempsDeLaPremiere * duree;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            if (salle.VaguesParties < 1 || salle.EnnemisVivants == 0)
                throw new InvalidOperationException("la première vague n'est pas entrée sur son temps : " + salle.VaguesParties + " vague(s), " + salle.EnnemisVivants + " ennemi(s)");

            // L'intensité monte par le chemin du jeu : chaque cible touchée est signalée au combo, jusqu'au maximum.
            int maximum = combo.Intensite.Regles.Maximum;
            for (int i = 0; i <= maximum && combo.Intensite.Valeur < maximum; i++)
                combo.Signaler(EvenementDuCombat.CibleTouchee);
            if (combo.Intensite.Valeur < maximum)
                throw new InvalidOperationException("l'intensité reste à " + combo.Intensite.Valeur + " sur " + maximum + " après " + (maximum + 1) + " cibles touchées");
            VerifierQueToutesLesCouchesSontVoulues(horloge);

            // Le héros se bat dans l'arène, la caméra avec lui, au milieu des ennemis de la vague ; l'un d'eux est à portée.
            controle.Placer(PLACE_DU_COMBAT + Vector3.up * hauteurDuHeros);
            camera.transform.position = controle.transform.position + ecartDeJeu;
            var (ennemis, vise) = Encercler(camera, controle, salle, PART_DE_LA_PORTEE * AttaqueDuHeros.DeLaSuite(controle.reglages, 0).portee);
            source.TempsDsp = horloge.Depart + (tempsDeLaPremiere + DEMI_TEMPS) * duree;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueTousSeVoient(camera, controle, ennemis);

            // Le héros frappe l'ennemi à portée, hors du temps : seul le son de l'impact part de l'habilleur.
            int partisAvant = habilleur.SonsPartis.Count;
            int ennemisTouches = 0;
            Action<Cible> toucher = cible =>
            {
                if (cible is ControleDeLEnnemi) ennemisTouches++;
            };
            controle.UneCibleEstTouchee += toucher;
            bool part = controle.Commander(ActionDuHeros.Attaque, vise);
            if (part)
            {
                for (int pas = 0; pas < PAS_MAXIMAL && ennemisTouches == 0; pas++)
                    controle.Avancer(PAS_S);
            }
            controle.UneCibleEstTouchee -= toucher;
            if (!part) throw new InvalidOperationException("l'attaque du héros ne part pas");
            if (ennemisTouches == 0) throw new InvalidOperationException("le coup du héros ne touche aucun ennemi en " + PAS_MAXIMAL + " pas");
            int sonsDesCoups = 0;
            for (int i = partisAvant; i < habilleur.SonsPartis.Count; i++)
                if (habilleur.SonsPartis[i].famille == FamilleDuSon.Coups) sonsDesCoups++;
            if (sonsDesCoups == 0)
                throw new InvalidOperationException("le coup du héros sur un ennemi ne fait partir aucun son de la famille des coups depuis l'habilleur du Studio (banque du coup : « " + controle.LigneDe(CoupRendu.Attaque).banque + " »)");

            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueToutesLesCouchesSontVoulues(horloge);
            VerifierLeMixage("après le coup du héros");
        }

        [ScenarioDeCapture("mixage", "b-ultime")]
        static IEnumerator Ultime(Camera camera)
        {
            if (source == null) throw new InvalidOperationException("« a-pleines-couches » n'a pas posé l'horloge audio figée : « b-ultime » se joue après lui");
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var effets = Retrouver<EffetsDuHeros>();
            var habilleur = RetrouverLHabilleur();
            var r = controle.reglages;
            if (salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("la salle n'est pas restée en combat : " + salle.Etat);
            double duree = 60.0 / horloge.reglages.tempo;

            // Le coup d'avant se finit, puis le héros revient au milieu des ennemis encore en vie, tous à portée de l'ultime ;
            // l'horloge audio se pose pile sur un temps.
            FinirLeGeste(controle);
            controle.Placer(PLACE_DU_COMBAT + Vector3.up * hauteurDuHeros);
            camera.transform.position = controle.transform.position + ecartDeJeu;
            var (ennemis, vise) = Encercler(camera, controle, salle, r.rayonDeLUltime * PART_DU_RAYON_DE_L_ULTIME);
            source.TempsDsp = horloge.Depart + (tempsDeLaPremiere + TEMPS_DE_L_ULTIME) * duree;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueTousSeVoient(camera, controle, ennemis);

            // L'ultime chargé à plein part : la pression fait partir ses sons, une fois chacun.
            for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) controle.Automate.Charger();
            if (!controle.Automate.UltimePret) throw new InvalidOperationException("l'ultime n'est pas prêt, sa jauge pleine");
            int partisAvant = habilleur.SonsPartis.Count;
            int touchesAvant = controle.CoupsPortes;
            bool juge = false;
            GesteDuHeros geste = default;
            Action<GesteDuHeros> noter = g =>
            {
                juge = true;
                geste = g;
            };
            controle.UnGesteEstJuge += noter;
            bool part = controle.Commander(ActionDuHeros.Ultime, vise);
            controle.UnGesteEstJuge -= noter;
            if (!part) throw new InvalidOperationException("l'ultime ne part pas, sa jauge pleine");
            if (!juge) throw new InvalidOperationException("la pression de l'ultime n'a rendu aucun geste jugé");

            var partis = new List<HabilleurStudio.SonParti>();
            for (int i = partisAvant; i < habilleur.SonsPartis.Count; i++) partis.Add(habilleur.SonsPartis[i]);
            var attendus = new List<string> { HabilleurStudio.SON_ULTIME };
            if (geste.SurLeTemps) attendus.Add(HabilleurStudio.SON_GESTE_JUSTE);
            var cles = partis.Select(s => s.cle).OrderBy(c => c, StringComparer.Ordinal).ToList();
            attendus.Sort(StringComparer.Ordinal);
            string quand = geste.SurLeTemps ? "sur le temps" : "hors du temps";
            Debug.Log("CAPTURE : la pression de l'ultime, " + quand + ", fait partir : " + (cles.Count > 0 ? string.Join(", ", cles) : "aucun son"));
            if (!cles.SequenceEqual(attendus))
                throw new InvalidOperationException("la pression de l'ultime, " + quand + ", fait partir « " + string.Join(", ", cles) + " » au lieu de « " + string.Join(", ", attendus) + " » : un geste ne sonne qu'une fois, par sa banque");
            if (partis.Any(s => s.famille != FamilleDuSon.Coups))
                throw new InvalidOperationException("la pression de l'ultime fait partir un son hors de la famille des coups");
            if (controle.GetComponentsInChildren<AudioSource>(true).Length > 0)
                throw new InvalidOperationException("le héros porte une source audio : un second son partirait de lui");

            // Le héros avance jusqu'au coup de l'ultime : l'onde entière est autour de lui, au milieu des ennemis.
            for (int pas = 0; pas < PAS_MAXIMAL && controle.Automate.Etat != EtatDuHeros.CoupDeLUltime; pas++)
                controle.Avancer(PAS_DE_FIN_S);
            if (controle.Automate.Etat != EtatDuHeros.CoupDeLUltime) throw new InvalidOperationException("le héros n'arrive pas au coup de son ultime : " + controle.Automate.Etat);
            controle.Avancer(r.dureeDuCoupDeLUltime / 2);
            if (controle.CoupsPortes == touchesAvant) throw new InvalidOperationException("l'ultime ne touche aucun ennemi, au milieu d'eux");
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            effets.Actualiser();
            if (controle.Automate.Etat != EtatDuHeros.CoupDeLUltime) throw new InvalidOperationException("le héros n'est pas dans le coup de son ultime : " + controle.Automate.Etat);
            if (!effets.OndeVisible) throw new InvalidOperationException("l'onde de l'ultime ne se voit pas pendant son coup");
            VerifierLeMixage("après l'ultime");
        }

        // Le plan des couches veut toutes les couches du morceau, et le morceau en a autant que de pistes.
        static void VerifierQueToutesLesCouchesSontVoulues(HorlogeDuMorceau horloge)
        {
            var plan = horloge.PlanDesCouches;
            if (plan == null) throw new InvalidOperationException("le morceau n'a pas de plan des couches");
            int pistes = PistesDuMorceau.Noms.Count;
            if (plan.NombreDeCouches != pistes) throw new InvalidOperationException("le plan a " + plan.NombreDeCouches + " couches au lieu des " + pistes + " pistes du morceau");
            if (plan.CouchesVoulues != plan.NombreDeCouches)
                throw new InvalidOperationException("l'intensité au maximum, le plan veut " + plan.CouchesVoulues + " couches sur " + plan.NombreDeCouches);
        }

        // Toutes les sources audio de la scène, inactives et enfants de l'habilleur compris, jouent au niveau de leur famille.
        // Écrit au journal le nombre de sources par famille. Échoue aussi si la scène n'a aucune source de la musique ou des
        // coups : le contrôle ne prouverait rien.
        static void VerifierLeMixage(string quand)
        {
            var reglages = ReglagesDuMixage.Livres();
            if (reglages == null) throw new InvalidOperationException("les réglages du mixage manquent dans Resources (" + ReglagesDuMixage.NOM_RESSOURCE + ")");
            var sources = Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var familles = (FamilleDuSon[])Enum.GetValues(typeof(FamilleDuSon));
            var nombre = new int[familles.Length];
            int sansFamille = 0;
            foreach (var audio in sources)
            {
                var rangement = audio.GetComponent<SourceDuMixage>();
                if (rangement == null) sansFamille++;
                else nombre[(int)rangement.Famille]++;
            }
            var compte = new List<string>();
            foreach (var famille in familles) compte.Add(famille + " " + nombre[(int)famille]);
            compte.Add("sans famille " + sansFamille);
            Debug.Log("CAPTURE : les " + sources.Length + " sources audio de la scène " + quand + " : " + string.Join(", ", compte));

            var fautes = Mixage.SourcesHorsDuMixage(sources, reglages);
            if (fautes.Count > 0)
                throw new InvalidOperationException(fautes.Count + " source(s) jouent hors du mixage " + quand + " :\n" + string.Join("\n", fautes));
            foreach (var famille in new[] { FamilleDuSon.Musique, FamilleDuSon.Coups })
                if (nombre[(int)famille] == 0)
                    throw new InvalidOperationException("aucune source de la famille " + famille + " dans la scène " + quand + " : le contrôle du mixage ne prouverait rien");
        }

        // Pose les ennemis en vie de la salle autour du héros, répartis sur un tour complet à partir de la droite de l'écran :
        // le premier à `distanceDuPremier`, les autres sur le cercle de l'ultime. Rend les ennemis posés et la visée du héros
        // vers le premier, dans le plan du sol.
        static (List<ControleDeLEnnemi> ennemis, Vector2 vise) Encercler(Camera camera, ControleDuHeros controle, ControleDeLaSalle salle, float distanceDuPremier)
        {
            var vivants = salle.Ennemis.ToList();
            if (vivants.Count == 0) throw new InvalidOperationException("aucun ennemi en vie autour du héros");
            var droite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            var ici = controle.transform.position;
            float anneau = controle.reglages.rayonDeLUltime * PART_DU_RAYON_DE_L_ULTIME;
            for (int i = 0; i < vivants.Count; i++)
            {
                var sens = Quaternion.AngleAxis(TOUR_COMPLET_DEG * i / vivants.Count, Vector3.up) * droite;
                Deplacer(vivants[i], ici + sens * (i == 0 ? distanceDuPremier : anneau));
            }
            Physics.SyncTransforms();
            return (vivants, new Vector2(droite.x, droite.z));
        }

        // Déplace l'ennemi au sol en `ou`, sans toucher à ce qu'il est : éveillé, il le reste.
        static void Deplacer(ControleDeLEnnemi ennemi, Vector3 ou)
        {
            ennemi.CorpsDeLEnnemi.enabled = false;
            ennemi.transform.position = new Vector3(ou.x, ennemi.transform.position.y, ou.z);
            ennemi.CorpsDeLEnnemi.enabled = true;
        }

        // Le héros et chaque ennemi posé tiennent dans l'image, hors de ses bords.
        static void VerifierQueTousSeVoient(Camera camera, ControleDuHeros controle, IReadOnlyList<ControleDeLEnnemi> ennemis)
        {
            var points = new List<(string nom, Vector3 point)> { ("le héros", controle.transform.position) };
            foreach (var ennemi in ennemis) points.Add(("l'ennemi " + ennemi.reglages.type, ennemi.transform.position));
            foreach (var (nom, point) in points)
            {
                var v = camera.WorldToViewportPoint(point);
                if (v.z <= 0 || v.x < MARGE_DE_L_IMAGE || v.x > 1 - MARGE_DE_L_IMAGE || v.y < MARGE_DE_L_IMAGE || v.y > 1 - MARGE_DE_L_IMAGE)
                    throw new InvalidOperationException(nom + " ne tient pas dans l'image : le point " + point + " tombe en " + v);
            }
        }

        // Le geste d'avant se finit, par petits pas, jusqu'au repos.
        static void FinirLeGeste(ControleDuHeros controle)
        {
            for (int pas = 0; pas < PAS_MAXIMAL && controle.Automate.Etat != EtatDuHeros.Libre; pas++)
                controle.Avancer(PAS_DE_FIN_S);
            if (controle.Automate.Etat != EtatDuHeros.Libre) throw new InvalidOperationException("le geste d'avant ne se finit pas : " + controle.Automate.Etat);
        }

        static HabilleurStudio RetrouverLHabilleur()
        {
            var habilleur = Object.FindFirstObjectByType<HabilleurStudio>();
            if (habilleur == null) throw new InvalidOperationException("la scène n'a pas d'habilleur du Studio : aucun son de coup ne part, le contrôle ne prouverait rien");
            return habilleur;
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
