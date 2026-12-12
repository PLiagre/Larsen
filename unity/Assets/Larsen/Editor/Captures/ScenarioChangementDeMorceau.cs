using System;
using System.Collections;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen.Captures
{
    // Le combo gardé au changement de morceau (groupe « changement-de-morceau » : `-larsenScenario changement-de-morceau`) :
    // le héros a fait douze gestes, chacun pile sur un temps du morceau des salles, puis le jeu passe au morceau du boss.
    // Le combo vaut toujours 12, et la rangée fixe sous la jauge de l'ultime dit « Combo 12 · retombe dans », avec toutes
    // les marques du délai allumées, puis « temps » : le délai de l'érosion repart entier depuis le premier temps du
    // nouveau morceau, et l'érosion ne se voit pas. Le compteur dit 12 au-dessus de l'épaule du héros.
    static class ScenarioChangementDeMorceau
    {
        // La caméra garde sa rotation de la scène et recule le long de son axe de visée, vers le héros : à cette distance,
        // le héros et son compteur tiennent au milieu de l'image.
        const float DISTANCE_M = 11f;
        const int IMAGES_DE_POSE = 10;
        // Le pas que le scénario donne au héros à chaque image, le temps du jeu figé : une image à soixante par seconde.
        const float PAS_DU_HEROS_S = 1f / 60f;
        // Assez de pas pour qu'une attaque finisse : elle dure moins d'un temps.
        const int PAS_MAX_ENTRE_DEUX_GESTES = 120;
        // Les gestes tombent sur les temps 8 à 19 du morceau des salles.
        const int PREMIER_TEMPS = 8;
        const int GESTES = 12;
        const int FREQUENCE = 48000;
        const string CHEMIN_DU_BOSS = "Assets/Larsen/Musique/MorceauDuBoss.asset";

        // Une horloge audio arrêtée là où le scénario la pose : chaque geste tombe pile sur son temps, quelle que soit la
        // cadence de la capture.
        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        [ScenarioDeCapture("changement-de-morceau", "combo-garde")]
        static IEnumerator ComboGarde(Camera camera)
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

            // Le morceau des salles repart sur une horloge audio figée, avec les préférences de départ : le fichier du
            // joueur ne déplace pas la fenêtre de la photo. La musique se tait : l'horloge figée ne doit pas se recaler sur
            // une source qui, elle, avancerait.
            var source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();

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
                    // Une pression refusée est gardée et part dans un pas du héros : l'attaque est partie dès que son numéro change.
                    int numero = controle.Automate.NumeroDAttaque;
                    while (controle.Automate.NumeroDAttaque == numero && !controle.Commander(ActionDuHeros.Attaque))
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

            // Un temps après le dernier geste : le combo vaut 12 et la rangée allume une marque de moins que le délai.
            source.TempsDsp = horloge.Depart + (PREMIER_TEMPS + GESTES) * dureeDUnTemps;
            combo.Actualiser();
            compteur.Actualiser();
            int delai = combo.reglages.tempsAvantLErosion;
            if (combo.Valeur != GESTES)
                throw new InvalidOperationException("un temps après le dernier geste, le combo vaut " + combo.Valeur + " au lieu de " + GESTES);
            if (compteur.MarquesAllumees != delai - 1)
                throw new InvalidOperationException("un temps après le dernier geste, la rangée allume " + compteur.MarquesAllumees + " marque(s) au lieu de " + (delai - 1));

            // Le jeu passe au morceau du boss, sans toucher à l'heure de la source figée. Les sources du boss viennent
            // d'être programmées sur l'horloge audio réelle : elles se taisent, car une source qui joue ferait recaler
            // l'horloge figée.
            var boss = UnityEditor.AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(CHEMIN_DU_BOSS);
            if (boss == null) throw new InvalidOperationException("le morceau du boss manque : " + CHEMIN_DU_BOSS);
            if (!horloge.ChangerDeMorceau(boss)) throw new InvalidOperationException("le changement vers le morceau du boss n'a pas lieu");
            horloge.Taire();
            if (horloge.Horloge.Carte.Tempo != boss.tempo)
                throw new InvalidOperationException("le morceau en cours est à " + horloge.Horloge.Carte.Tempo + " battements par minute au lieu des " + boss.tempo + " du boss");

            // L'horloge figée se pose sur le premier temps du boss : le combo garde sa valeur, et le délai de l'érosion
            // repart entier depuis ce temps.
            source.TempsDsp = horloge.Depart;
            combo.Actualiser();
            compteur.Actualiser();
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            combo.Actualiser();
            compteur.Actualiser();

            if (combo.Valeur != GESTES)
                throw new InvalidOperationException("au premier temps du boss, le combo vaut " + combo.Valeur + " au lieu de " + GESTES);
            if (!compteur.RangeeVisible) throw new InvalidOperationException("la rangée fixe du combo ne se voit pas");
            if (compteur.TexteFixe.text != "Combo " + GESTES)
                throw new InvalidOperationException("la rangée dit « " + compteur.TexteFixe.text + " » au lieu de « Combo " + GESTES + " »");
            if (!compteur.MotsDuDelaiVisibles)
                throw new InvalidOperationException("« retombe dans » et « temps » ne se voient pas, au premier temps du boss");
            if (compteur.MotRetombe.text != "· retombe dans" || compteur.MotTemps.text != "temps")
                throw new InvalidOperationException("les mots du délai disent « " + compteur.MotRetombe.text + " » et « " + compteur.MotTemps.text + " » au lieu de « · retombe dans » et « temps »");
            if (compteur.MarquesAllumees != delai)
                throw new InvalidOperationException("la rangée allume " + compteur.MarquesAllumees + " marque(s) au lieu des " + delai + " du délai : il n'est pas reparti entier");
            if (compteur.MarquesVisibles != delai)
                throw new InvalidOperationException(compteur.MarquesVisibles + " marque(s) se voient au lieu de " + delai + ", au premier temps du boss");
            if (compteur.ErosionVisible)
                throw new InvalidOperationException("l'érosion se voit (« " + compteur.Erosion.text + " »), au premier temps du boss");

            if (compteur.Texte != GESTES.ToString())
                throw new InvalidOperationException("le compteur dit « " + compteur.Texte + " » au lieu de " + GESTES + " (le combo vaut " + combo.Valeur + ")");
            var ou = compteur.PositionALEcran;
            if (!compteur.Visible || ou.x < 0 || ou.y < 0 || ou.x > camera.pixelWidth || ou.y > camera.pixelHeight)
                throw new InvalidOperationException("le compteur sort du cadre : il est posé en " + ou + " sur " + camera.pixelWidth + " × " + camera.pixelHeight);
        }

        static T Retrouver<T>() where T : UnityEngine.Object
        {
            var trouve = UnityEngine.Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
