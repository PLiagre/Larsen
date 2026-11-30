using System;
using System.Collections;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen.Captures
{
    // Le combo et les couches (groupe « combo-et-couches » : `-larsenScenario combo-et-couches`) : le héros a fait douze
    // gestes, chacun pile sur un temps, et le compteur du combo dit 12 au-dessus de son épaule. Le plan des couches
    // annonce la couche que ces gestes ouvrent pour le début de la mesure suivante. L'horloge, figée, avance d'un temps
    // après le dernier geste : la rangée fixe sous la jauge de l'ultime dit « Combo 12 », montre des marques allumées et
    // une éteinte, et annonce le seuil de la prochaine couche.
    static class ScenarioComboEtCouches
    {
        // La caméra garde sa rotation de la scène et recule le long de son axe de visée, vers le héros : à cette distance,
        // le héros et son compteur tiennent au milieu de l'image.
        const float DISTANCE_M = 11f;
        const int IMAGES_DE_POSE = 10;
        // Le pas que le scénario donne au héros à chaque image, le temps du jeu figé : une image à soixante par seconde.
        const float PAS_DU_HEROS_S = 1f / 60f;
        // Assez de pas pour qu'une attaque finisse : elle dure moins d'un temps.
        const int PAS_MAX_ENTRE_DEUX_GESTES = 120;
        // Les gestes tombent sur les temps 8 à 19. Les couches qu'ils doivent ouvrir se tirent des réglages des couches
        // (avec ceux livrés, la troisième, au seuil 10) ; la dernière ouverte s'entendra au début de la mesure suivante.
        const int PREMIER_TEMPS = 8;
        const int GESTES = 12;
        const int FREQUENCE = 48000;

        // Une horloge audio arrêtée là où le scénario la pose : chaque geste tombe pile sur son temps, quelle que soit la
        // cadence de la capture.
        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        [ScenarioDeCapture("combo-et-couches", "compteur")]
        static IEnumerator Compteur(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var controle = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var combo = Retrouver<ComboDuHeros>();
            var compteur = Retrouver<CompteurDuCombo>();
            if (controle.horloge != horloge) throw new InvalidOperationException("le héros n'est pas jugé sur le morceau de la scène");
            if (combo.heros != controle || combo.horloge != horloge) throw new InvalidOperationException("le combo ne suit pas le héros et le morceau de la scène");
            if (compteur.combo != combo) throw new InvalidOperationException("le compteur ne dit pas le combo de la scène");
            if (combo.Valeur != 0) throw new InvalidOperationException("le combo ne part pas de zéro : il vaut " + combo.Valeur);

            // Le morceau repart sur une horloge audio figée, avec les préférences de départ : le fichier du joueur ne
            // déplace pas la fenêtre de la photo. La musique se tait : l'horloge figée ne doit pas se recaler sur une
            // source qui, elle, avancerait.
            var source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            var plan = horloge.PlanDesCouches;
            if (plan == null) throw new InvalidOperationException("le morceau n'a pas de couches");

            compteur.vue = camera;
            camera.transform.position = controle.transform.position - camera.transform.forward * DISTANCE_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            // Le temps du jeu se fige (`Time.timeScale = 0`) : le scénario mène le héros d'un pas fixe d'un geste à
            // l'autre, et pose l'horloge audio pile sur le temps de chacun.
            Time.timeScale = 0f;
            double dureeDUnTemps = 60.0 / horloge.reglages.tempo;
            bool surLeTemps = false;
            Action<GesteDuHeros> noter = geste => surLeTemps = geste.SurLeTemps;
            controle.UnGesteEstJuge += noter;
            try
            {
                for (int i = 0; i < GESTES; i++)
                {
                    source.TempsDsp = horloge.Depart + (PREMIER_TEMPS + i) * dureeDUnTemps;
                    surLeTemps = false;
                    int pas = 0;
                    while (!controle.Commander(ActionDuHeros.Attaque))
                    {
                        if (++pas > PAS_MAX_ENTRE_DEUX_GESTES)
                            throw new InvalidOperationException("l'attaque " + (i + 1) + " ne part pas en " + PAS_MAX_ENTRE_DEUX_GESTES + " pas");
                        controle.Avancer(PAS_DU_HEROS_S);
                    }
                    if (!surLeTemps) throw new InvalidOperationException("l'attaque " + (i + 1) + ", pile sur le temps " + (PREMIER_TEMPS + i) + ", n'est pas jugée sur le temps");
                    combo.Actualiser();
                    yield return null;
                }
            }
            finally
            {
                controle.UnGesteEstJuge -= noter;
            }
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            // Le combo et les couches que douze gestes justes, chacun sur son temps, donnent avec ces réglages.
            var attendu = new Combo(combo.reglages.Regles());
            for (int i = 0; i < GESTES; i++) attendu.GesteJuste(PREMIER_TEMPS + i, PREMIER_TEMPS + i);
            int annoncees = attendu.CouchesOuvertes;

            compteur.Actualiser();
            if (compteur.Texte != attendu.Valeur.ToString())
                throw new InvalidOperationException("le compteur dit « " + compteur.Texte + " » au lieu de " + attendu.Valeur + " (le combo vaut " + combo.Valeur + ")");
            var ou = compteur.PositionALEcran;
            if (!compteur.Visible || ou.x < 0 || ou.y < 0 || ou.x > camera.pixelWidth || ou.y > camera.pixelHeight)
                throw new InvalidOperationException("le compteur sort du cadre : il est posé en " + ou + " sur " + camera.pixelWidth + " × " + camera.pixelHeight);


            long joues = horloge.EchantillonsJoues;
            var changements = plan.Changements;
            var dernier = changements.Count > 0 ? changements[changements.Count - 1] : default;
            if (plan.CouchesVoulues != annoncees || dernier.Couches != annoncees || dernier.Echantillon <= joues)
                throw new InvalidOperationException("le plan n'annonce pas " + annoncees + " couches à la mesure suivante : il attend "
                    + plan.CouchesVoulues + " couches, et son dernier changement est " + dernier + ", l'horloge étant à l'échantillon " + joues);
            if (plan.CouchesEntendues(joues) >= annoncees)
                throw new InvalidOperationException("la couche " + annoncees + " s'entend déjà, au milieu de la mesure");

            // La rangée fixe : l'horloge avance d'un temps après le dernier geste, pour que la photo montre des marques
            // allumées et une éteinte. Le combo n'a encore rien érodé : le délai dure plus d'un temps.
            source.TempsDsp = horloge.Depart + (PREMIER_TEMPS + GESTES) * dureeDUnTemps;
            combo.Actualiser();
            compteur.Actualiser();
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            combo.Actualiser();
            compteur.Actualiser();

            long tempsLu = horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues);
            int attendues = attendu.TempsAvantLErosionRestants(tempsLu);
            int delai = combo.reglages.tempsAvantLErosion;
            if (combo.Valeur != attendu.Valeur)
                throw new InvalidOperationException("un temps après le dernier geste, le combo vaut " + combo.Valeur + " au lieu de " + attendu.Valeur);
            if (!compteur.RangeeVisible) throw new InvalidOperationException("la rangée fixe du combo ne se voit pas");
            if (compteur.TexteFixe.text != "Combo " + attendu.Valeur)
                throw new InvalidOperationException("la rangée dit « " + compteur.TexteFixe.text + " » au lieu de « Combo " + attendu.Valeur + " »");
            if (compteur.Marques.Count != delai)
                throw new InvalidOperationException("la rangée a " + compteur.Marques.Count + " marques au lieu de " + delai + " temps avant l'érosion");
            if (attendues != delai - 1)
                throw new InvalidOperationException("le cœur donne " + attendues + " temps avant l'érosion, un temps après le geste, au lieu de " + (delai - 1));
            if (compteur.MarquesAllumees != attendues)
                throw new InvalidOperationException("la rangée allume " + compteur.MarquesAllumees + " marque(s) au lieu de " + attendues + " : le cœur les compte au temps " + tempsLu);

            // La prochaine couche : le premier seuil disponible au-dessus du combo, ou toutes les couches ouvertes.
            int suivant = -1;
            for (int i = 0; i < Math.Min(combo.reglages.couchesDisponibles, combo.reglages.seuils.Length); i++)
            {
                if (combo.reglages.seuils[i] <= attendu.Valeur) continue;
                suivant = combo.reglages.seuils[i];
                break;
            }
            string phrase = suivant < 0 ? "toutes les couches ouvertes" : "prochaine couche à " + suivant;
            if (compteur.Seuil.text != phrase)
                throw new InvalidOperationException("la rangée dit « " + compteur.Seuil.text + " » au lieu de « " + phrase + " »");
        }

        static T Retrouver<T>() where T : UnityEngine.Object
        {
            var trouve = UnityEngine.Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
