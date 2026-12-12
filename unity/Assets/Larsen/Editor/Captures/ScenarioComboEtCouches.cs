using System;
using System.Collections;
using System.Linq;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.UI;

namespace Larsen.Captures
{
    // Le combo (groupe « combo-et-couches » : `-larsenScenario combo-et-couches`) : le héros a porté douze attaques, chacune
    // pile sur un temps, contre le mannequin, et le compteur du combo dit 12 au-dessus de son épaule. Le combo n'ouvre
    // aucune couche du morceau et le mannequin ne fait pas monter l'intensité : le plan des couches ne veut que la première
    // et n'a daté aucun changement depuis le premier geste, et aucun texte de la toile du compteur ne nomme une couche. Les
    // deux se jouent dans l'ordre de leur nom, « retombe » suivant « compteur » sur la même scène, la même horloge figée et
    // la même caméra.
    //   - « compteur » : l'horloge, figée, avance d'un temps après le dernier geste. La rangée fixe sous la jauge de
    //     l'ultime dit « Combo 12 · retombe dans », montre des marques allumées et une éteinte, puis « temps ».
    //   - « retombe » : l'horloge avance jusqu'au bout du délai de l'érosion. La rangée dit « Combo 12 · retombe : −1 par
    //     temps », sans marque ni mot du délai.
    static class ScenarioComboEtCouches
    {
        // La caméra garde sa rotation de la scène et recule le long de son axe de visée, vers le héros : à cette distance,
        // le héros, le mannequin et le compteur tiennent au milieu de l'image.
        const float DISTANCE_M = 11f;
        const int IMAGES_DE_POSE = 10;
        // Le pas que le scénario donne au héros à chaque image, le temps du jeu figé : une image à soixante par seconde.
        const float PAS_DU_HEROS_S = 1f / 60f;
        // Assez de pas pour qu'une attaque finisse : elle dure moins d'un temps.
        const int PAS_MAX_ENTRE_DEUX_GESTES = 120;
        // Les gestes tombent sur les temps 8 à 19.
        const int PREMIER_TEMPS = 8;
        const int GESTES = 12;
        const int FREQUENCE = 48000;
        // L'écart entre le bord du héros et celui du mannequin, et celui entre le héros et le cercle de départ de la salle :
        // il se tient au contact du mannequin sans lancer la salle.
        const float ECART_AU_CONTACT_M = 0.3f;
        const float MARGE_DU_CERCLE_M = 0.5f;
        // Le bord de l'image que le héros et le mannequin ne passent pas, en part de l'image.
        const float MARGE_DE_L_IMAGE = 0.02f;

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
            var mannequin = Retrouver<Mannequin>();
            if (controle.horloge != horloge) throw new InvalidOperationException("le héros n'est pas jugé sur le morceau de la scène");
            if (combo.heros != controle || combo.horloge != horloge) throw new InvalidOperationException("le combo ne suit pas le héros et le morceau de la scène");
            if (compteur.combo != combo) throw new InvalidOperationException("le compteur ne dit pas le combo de la scène");
            if (combo.Valeur != 0) throw new InvalidOperationException("le combo ne part pas de zéro : il vaut " + combo.Valeur);
            if (combo.Intensite.Valeur != 0) throw new InvalidOperationException("l'intensité ne part pas de zéro : elle vaut " + combo.Intensite.Valeur);

            // Le morceau repart sur une horloge audio figée, avec les préférences de départ : le fichier du joueur ne
            // déplace pas la fenêtre de la photo. La musique se tait : l'horloge figée ne doit pas se recaler sur une
            // source qui, elle, avancerait.
            source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            var plan = horloge.PlanDesCouches;
            if (plan == null) throw new InvalidOperationException("le morceau n'a pas de couches");

            // Le héros se tient au bord du mannequin, tourné vers lui, hors du cercle de départ ; la caméra le cadre là.
            var vers = PlacerLeHerosAuBordDuMannequin(camera, controle, mannequin);
            compteur.vue = camera;
            camera.transform.position = controle.transform.position - camera.transform.forward * DISTANCE_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierQueLeHerosEtLeMannequinSeVoient(camera, controle, mannequin);

            // Le temps du jeu se fige (`Time.timeScale = 0`) : le scénario mène le héros d'un pas fixe d'un geste à
            // l'autre, et pose l'horloge audio pile sur le temps de chacun.
            Time.timeScale = 0f;
            double dureeDUnTemps = 60.0 / horloge.reglages.tempo;
            var changementsAvant = plan.Changements.ToList();
            int coupsAvant = mannequin.CoupsRecus;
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
                    while (controle.Automate.NumeroDAttaque == numero && !controle.Commander(ActionDuHeros.Attaque, vers))
                    {
                        if (++pas > PAS_MAX_ENTRE_DEUX_GESTES)
                            throw new InvalidOperationException("l'attaque " + (i + 1) + " ne part pas en " + PAS_MAX_ENTRE_DEUX_GESTES + " pas");
                        controle.Avancer(PAS_DU_HEROS_S);
                    }
                    if (!surLeTemps) throw new InvalidOperationException("l'attaque " + (i + 1) + ", pile sur le temps " + (PREMIER_TEMPS + i) + ", n'est pas jugée sur le temps");
                    combo.Actualiser();
                    yield return null;
                }
                // La dernière attaque finit son coup : le mannequin l'a reçue.
                for (int pas = 0; controle.Automate.Etat != EtatDuHeros.Libre; pas++)
                {
                    if (pas > PAS_MAX_ENTRE_DEUX_GESTES) throw new InvalidOperationException("la dernière attaque ne finit pas en " + PAS_MAX_ENTRE_DEUX_GESTES + " pas");
                    controle.Avancer(PAS_DU_HEROS_S);
                }
            }
            finally
            {
                controle.UnGesteEstJuge -= noter;
            }
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            if (mannequin.CoupsRecus != coupsAvant + GESTES)
                throw new InvalidOperationException("le mannequin a reçu " + (mannequin.CoupsRecus - coupsAvant) + " coup(s) au lieu de " + GESTES);

            // Le combo que douze gestes justes, chacun sur son temps, donnent avec ces réglages.
            var attendu = new Combo(combo.reglages.Regles());
            for (int i = 0; i < GESTES; i++) attendu.GesteJuste(PREMIER_TEMPS + i, PREMIER_TEMPS + i);

            compteur.Actualiser();
            if (compteur.Texte != attendu.Valeur.ToString())
                throw new InvalidOperationException("le compteur dit « " + compteur.Texte + " » au lieu de " + attendu.Valeur + " (le combo vaut " + combo.Valeur + ")");
            var ou = compteur.PositionALEcran;
            if (!compteur.Visible || ou.x < 0 || ou.y < 0 || ou.x > camera.pixelWidth || ou.y > camera.pixelHeight)
                throw new InvalidOperationException("le compteur sort du cadre : il est posé en " + ou + " sur " + camera.pixelWidth + " × " + camera.pixelHeight);
            VerifierQueLaRangeeSeVoit(camera, controle, combo);
            VerifierQueLeHerosEtLeMannequinSeVoient(camera, controle, mannequin);

            // Le mannequin ne fait pas monter l'intensité : le plan ne veut que la première couche et n'a daté aucun
            // changement depuis le premier geste.
            if (combo.Intensite.Valeur != 0)
                throw new InvalidOperationException("douze coups sur le mannequin font monter l'intensité à " + combo.Intensite.Valeur);
            if (plan.CouchesVoulues != 1)
                throw new InvalidOperationException("le plan veut " + plan.CouchesVoulues + " couches au lieu de la première seule");
            if (!plan.Changements.SequenceEqual(changementsAvant))
                throw new InvalidOperationException("le plan a daté un changement de couches depuis le premier geste : " + string.Join(", ", plan.Changements.Except(changementsAvant)));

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

            // Les mots du délai entourent les marques, et l'érosion se tait : le combo a encore des temps devant lui.
            if (!compteur.MotsDuDelaiVisibles)
                throw new InvalidOperationException("« retombe dans » et « temps » ne se voient pas, un temps après le dernier geste");
            if (compteur.MotRetombe.text != "· retombe dans" || compteur.MotTemps.text != "temps")
                throw new InvalidOperationException("les mots du délai disent « " + compteur.MotRetombe.text + " » et « " + compteur.MotTemps.text + " » au lieu de « · retombe dans » et « temps »");
            if (compteur.MarquesVisibles != delai)
                throw new InvalidOperationException(compteur.MarquesVisibles + " marque(s) se voient au lieu de " + delai + ", un temps après le dernier geste");
            if (compteur.ErosionVisible)
                throw new InvalidOperationException("l'érosion se voit (« " + compteur.Erosion.text + " »), un temps après le dernier geste");
            VerifierQueLaToileNeNommeAucuneCouche(compteur, "un temps après le dernier geste");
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
            VerifierQueLaToileNeNommeAucuneCouche(compteur, "le délai passé");
        }

        // Aucun texte de la toile du compteur, caché ou visible, ne nomme une couche ni un seuil : le combo n'en ouvre aucune.
        static void VerifierQueLaToileNeNommeAucuneCouche(CompteurDuCombo compteur, string quand)
        {
            foreach (var texte in compteur.Toile.GetComponentsInChildren<Text>(true))
            {
                string dit = texte.text.ToLowerInvariant();
                if (dit.Contains("couche") || dit.Contains("seuil"))
                    throw new InvalidOperationException("le texte « " + texte.text + " » (" + texte.name + ") du compteur nomme une couche, " + quand);
            }
        }

        // Pose le héros au contact du mannequin, tourné vers lui, au bout d'un axe de la caméra qui le garde hors du cercle de
        // départ : il ne lance pas la salle sous la photo. Rend la visée vers le mannequin, dans le plan du sol.
        static Vector2 PlacerLeHerosAuBordDuMannequin(Camera camera, ControleDuHeros controle, Mannequin mannequin)
        {
            var salle = Retrouver<ControleDeLaSalle>();
            float hauteur = controle.transform.position.y;
            var milieu = new Vector3(mannequin.transform.position.x, hauteur, mannequin.transform.position.z);
            var cercle = new Vector3(salle.depart.position.x, hauteur, salle.depart.position.z);
            float horsDuCercle = salle.reglages.rayonDuDepart + controle.Corps.radius + MARGE_DU_CERCLE_M;
            float contact = controle.Corps.radius + mannequin.Rayon + ECART_AU_CONTACT_M;
            var axes = new[] { camera.transform.right, -camera.transform.right, camera.transform.forward, -camera.transform.forward };
            foreach (var axe in axes)
            {
                var plat = Vector3.ProjectOnPlane(axe, Vector3.up).normalized;
                var place = milieu - plat * contact;
                if (Vector3.Distance(place, cercle) < horsDuCercle) continue;
                controle.Placer(place);
                Physics.SyncTransforms();
                return new Vector2(plat.x, plat.z);
            }
            throw new InvalidOperationException("aucun axe ne met le héros au contact du mannequin hors du cercle de départ : il lancerait la salle sous la photo");
        }

        // Le héros et le mannequin tiennent dans l'image, hors de ses bords.
        static void VerifierQueLeHerosEtLeMannequinSeVoient(Camera camera, ControleDuHeros controle, Mannequin mannequin)
        {
            foreach (var (nom, point) in new[] { ("le héros", controle.transform.position), ("le mannequin", mannequin.transform.position) })
            {
                var v = camera.WorldToViewportPoint(point);
                if (v.z <= 0 || v.x < MARGE_DE_L_IMAGE || v.x > 1 - MARGE_DE_L_IMAGE || v.y < MARGE_DE_L_IMAGE || v.y > 1 - MARGE_DE_L_IMAGE)
                    throw new InvalidOperationException(nom + " ne tient pas dans l'image : le point " + point + " tombe en " + v);
            }
        }

        // La rangée fixe du combo, calculée des réglages, tient dans l'image.
        static void VerifierQueLaRangeeSeVoit(Camera camera, ControleDuHeros controle, ComboDuHeros combo)
        {
            var rangee = CompteurDuCombo.RectangleDeLaRangee(controle.reglages, combo.reglages, camera.pixelHeight);
            if (rangee.xMin < 0 || rangee.yMin < 0 || rangee.xMax > camera.pixelWidth || rangee.yMax > camera.pixelHeight)
                throw new InvalidOperationException("la rangée du combo " + rangee + " sort de l'image de " + camera.pixelWidth + " × " + camera.pixelHeight);
        }

        static T Retrouver<T>() where T : UnityEngine.Object
        {
            var trouve = UnityEngine.Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
