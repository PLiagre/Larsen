using System;
using System.Collections;
using System.Linq;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen.Captures
{
    // Le combo et les couches (groupe « combo-et-couches » : `-larsenScenario combo-et-couches`) : le héros a fait douze
    // gestes, chacun pile sur un temps, et le compteur du combo dit 12 au-dessus de son épaule. Le héros ne porte rien :
    // le plan des couches veut les couches de son plafond, et n'annonce pas celle que le combo atteint au-delà. Les deux
    // se jouent dans l'ordre de
    // leur nom, « retombe » suivant « compteur » sur la même scène, la même horloge figée et la même caméra.
    //   - « compteur » : l'horloge, figée, avance d'un temps après le dernier geste. La rangée fixe sous la jauge de
    //     l'ultime dit « Combo 12 · retombe dans », montre des marques allumées et une éteinte, puis « temps » ; la phrase
    //     du seuil de la prochaine couche tient sur sa propre ligne, dessous, à la marge.
    //   - « retombe » : l'horloge avance jusqu'au bout du délai de l'érosion. La rangée dit « Combo 12 · retombe : −1 par
    //     temps », sans marque ni mot du délai ; la phrase du seuil reste dessous.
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

        // La source que « compteur » pose sous l'horloge du morceau : « retombe » la reprend pour avancer le temps.
        static SourceAudioFigee source;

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
            source = new SourceAudioFigee { TempsDsp = 1 };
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

            // Le combo et les couches que douze gestes justes, chacun sur son temps, donnent avec ces réglages, sous le
            // plafond de ce que le héros porte : sans objet, il retient la couche que le combo atteindrait.
            var attendu = new Combo(combo.reglages.Regles());
            attendu.ChangerLePlafond(combo.Plafond);
            for (int i = 0; i < GESTES; i++) attendu.GesteJuste(PREMIER_TEMPS + i, PREMIER_TEMPS + i);
            int annoncees = attendu.CouchesOuvertes;
            int atteintes = combo.reglages.seuils.Count(s => s <= attendu.Valeur);
            if (atteintes <= annoncees)
                throw new InvalidOperationException("douze gestes n'atteignent aucun seuil au-delà du plafond de " + combo.Plafond + " couches : la photo ne montre pas le plafond");

            compteur.Actualiser();
            if (compteur.Texte != attendu.Valeur.ToString())
                throw new InvalidOperationException("le compteur dit « " + compteur.Texte + " » au lieu de " + attendu.Valeur + " (le combo vaut " + combo.Valeur + ")");
            var ou = compteur.PositionALEcran;
            if (!compteur.Visible || ou.x < 0 || ou.y < 0 || ou.x > camera.pixelWidth || ou.y > camera.pixelHeight)
                throw new InvalidOperationException("le compteur sort du cadre : il est posé en " + ou + " sur " + camera.pixelWidth + " × " + camera.pixelHeight);


            // Le plan veut les couches du plafond, et n'en annonce aucune au-delà : la couche que le combo atteint sans que
            // le plafond l'ouvre ne s'entendra pas.
            long joues = horloge.EchantillonsJoues;
            var changements = plan.Changements;
            if (plan.CouchesVoulues != annoncees || plan.CouchesEntendues(joues) != annoncees)
                throw new InvalidOperationException("le plan ne veut pas les " + annoncees + " couches du plafond : il attend " + plan.CouchesVoulues
                    + " couches et en fait entendre " + plan.CouchesEntendues(joues) + " à l'échantillon " + joues);
            foreach (var changement in changements)
                if (changement.Couches > annoncees)
                    throw new InvalidOperationException("le plan annonce une couche au-delà du plafond : " + changement);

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

            string phrase = PhraseAttendue(combo, attendu.Valeur);
            if (compteur.Seuil.text != phrase)
                throw new InvalidOperationException("la rangée dit « " + compteur.Seuil.text + " » au lieu de « " + phrase + " »");

            // Les mots du délai entourent les marques, et l'érosion se tait : le combo a encore des temps devant lui.
            if (!compteur.MotsDuDelaiVisibles)
                throw new InvalidOperationException("« retombe dans » et « temps » ne se voient pas, un temps après le dernier geste");
            if (compteur.MotRetombe.text != "· retombe dans" || compteur.MotTemps.text != "temps")
                throw new InvalidOperationException("les mots du délai disent « " + compteur.MotRetombe.text + " » et « " + compteur.MotTemps.text + " » au lieu de « · retombe dans » et « temps »");
            if (compteur.MarquesVisibles != delai)
                throw new InvalidOperationException(compteur.MarquesVisibles + " marque(s) se voient au lieu de " + delai + ", un temps après le dernier geste");
            if (compteur.ErosionVisible)
                throw new InvalidOperationException("l'érosion se voit (« " + compteur.Erosion.text + " »), un temps après le dernier geste");

            // La phrase du seuil a sa ligne : son haut passe sous le bas de « Combo n » et de chaque marque, et sa gauche
            // est celle de « Combo n ». Les objets de la rangée sont ancrés au coin haut gauche : leur haut sous le haut de
            // l'écran est l'opposé de leur position verticale.
            float hautDuSeuil = -compteur.Seuil.rectTransform.anchoredPosition.y;
            float basDuCombo = -compteur.TexteFixe.rectTransform.anchoredPosition.y + compteur.TexteFixe.rectTransform.sizeDelta.y;
            if (hautDuSeuil < basDuCombo)
                throw new InvalidOperationException("la phrase du seuil, haut à " + hautDuSeuil + " px sous le haut de l'écran, passe sur « Combo n », dont le bas est à " + basDuCombo + " px");
            foreach (var marque in compteur.Marques)
            {
                float basDeLaMarque = -marque.rectTransform.anchoredPosition.y + marque.rectTransform.sizeDelta.y;
                if (hautDuSeuil < basDeLaMarque)
                    throw new InvalidOperationException("la phrase du seuil, haut à " + hautDuSeuil + " px sous le haut de l'écran, passe sur une marque, dont le bas est à " + basDeLaMarque + " px");
            }
            float gaucheDuSeuil = compteur.Seuil.rectTransform.anchoredPosition.x;
            float gaucheDuCombo = compteur.TexteFixe.rectTransform.anchoredPosition.x;
            if (!Mathf.Approximately(gaucheDuSeuil, gaucheDuCombo))
                throw new InvalidOperationException("la phrase du seuil commence à " + gaucheDuSeuil + " px du bord gauche, et « Combo n » à " + gaucheDuCombo + " px");
        }

        // Le délai de l'érosion passé : la ligne dit « Combo 12 · retombe : −1 par temps », sans marque ni mot du délai, et
        // le combo, que l'érosion n'a pas encore entamé, vaut toujours 12.
        [ScenarioDeCapture("combo-et-couches", "retombe")]
        static IEnumerator Retombe(Camera camera)
        {
            if (source == null) throw new InvalidOperationException("« compteur » n'a pas posé la source audio figée : « retombe » se joue après lui");
            var horloge = Retrouver<HorlogeDuMorceau>();
            var combo = Retrouver<ComboDuHeros>();
            var compteur = Retrouver<CompteurDuCombo>();

            // Le dernier geste est au temps PREMIER_TEMPS + GESTES - 1 : l'horloge avance de tous les temps du délai, plus
            // un dixième de temps pour ne pas tomber pile sur la frontière.
            double dureeDUnTemps = 60.0 / horloge.reglages.tempo;
            int delai = combo.reglages.tempsAvantLErosion;
            source.TempsDsp = horloge.Depart + (PREMIER_TEMPS + GESTES - 1 + delai + 0.1) * dureeDUnTemps;
            combo.Actualiser();
            compteur.Actualiser();
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            combo.Actualiser();
            compteur.Actualiser();

            // Le combo attendu : celui des douze gestes justes, que le délai qui vient de passer n'a pas encore érodé.
            var attendu = new Combo(combo.reglages.Regles());
            for (int i = 0; i < GESTES; i++) attendu.GesteJuste(PREMIER_TEMPS + i, PREMIER_TEMPS + i);
            long tempsLu = horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues);
            int attendues = attendu.TempsAvantLErosionRestants(tempsLu);
            if (combo.Valeur != attendu.Valeur)
                throw new InvalidOperationException("le délai passé, le combo vaut " + combo.Valeur + " au lieu de " + attendu.Valeur);
            if (attendues != 0)
                throw new InvalidOperationException("le cœur donne " + attendues + " temps avant l'érosion au temps " + tempsLu + ", au lieu de 0 : le délai est passé");

            string erosion = "· retombe : −" + combo.reglages.erosionParTemps + " par temps";
            if (!compteur.ErosionVisible)
                throw new InvalidOperationException("l'érosion ne se voit pas, le délai passé");
            if (compteur.Erosion.text != erosion)
                throw new InvalidOperationException("l'érosion dit « " + compteur.Erosion.text + " » au lieu de « " + erosion + " »");
            if (compteur.MotsDuDelaiVisibles)
                throw new InvalidOperationException("« retombe dans » et « temps » se voient encore, le délai passé");
            if (compteur.MarquesVisibles != 0)
                throw new InvalidOperationException(compteur.MarquesVisibles + " marque(s) se voient encore, le délai passé");
            if (compteur.TexteFixe.text != "Combo " + attendu.Valeur)
                throw new InvalidOperationException("la rangée dit « " + compteur.TexteFixe.text + " » au lieu de « Combo " + attendu.Valeur + " »");
            string phrase = PhraseAttendue(combo, attendu.Valeur);
            if (!compteur.Seuil.enabled || compteur.Seuil.text != phrase)
                throw new InvalidOperationException("la phrase du seuil dit « " + compteur.Seuil.text + " »" + (compteur.Seuil.enabled ? "" : " (cachée)") + " au lieu de « " + phrase + " »");
        }

        // La phrase du prochain seuil que le compteur doit dire pour un combo de `valeur` : la règle du compteur, sous le
        // plafond que le combo porte.
        static string PhraseAttendue(ComboDuHeros combo, int valeur) =>
            CompteurDuCombo.PhraseDuSeuil(combo.reglages, combo.Plafond, valeur);

        static T Retrouver<T>() where T : UnityEngine.Object
        {
            var trouve = UnityEngine.Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
