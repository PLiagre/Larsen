using System;
using System.Collections;
using UnityEngine;

namespace Larsen.Captures
{
    // Le geste sur le temps (groupe « geste-sur-le-temps » : `-larsenScenario geste-sur-le-temps`) : l'anneau éclaté
    // sous le héros qui frappe le mannequin pile sur un temps, puis la pause ouverte, calibrage en cours. Les deux se
    // jouent dans l'ordre de leur nom : « anneau » pose le héros et fige l'horloge audio, « reglages » ouvre la pause
    // par-dessus.
    static class ScenarioGesteSurLeTemps
    {
        // La caméra garde sa rotation de la scène et recule le long de son axe de visée, vers le milieu héros-mannequin :
        // à cette distance, l'anneau éclaté, le héros et le mannequin remplissent le milieu de l'image.
        const float DISTANCE_M = 11f;
        const int IMAGES_DE_POSE = 10;
        const int IMAGES_MAX_POUR_TOUCHER = 300;
        // Le pas que le scénario donne au héros à chaque image, le temps du jeu figé : une image à soixante par seconde.
        const float PAS_DU_HEROS_S = 1f / 60f;
        // Le temps du morceau où le geste tombe, et la fréquence de l'horloge audio figée.
        const int TEMPS_DU_GESTE = 8;
        const int FREQUENCE = 48000;
        // Les tapes déjà faites quand l'écran du calibrage est photographié.
        const int TAPES_PHOTOGRAPHIEES = 3;

        // Une horloge audio arrêtée là où le scénario la pose : l'éclat de l'anneau, compté en temps audio, reste tel
        // qu'au geste quelle que soit la cadence de la capture.
        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        static SourceAudioFigee source;

        // Le héros face au mannequin frappe pile sur un temps : l'anneau éclate sous lui. Le temps du jeu se fige
        // (`Time.timeScale = 0`) et le scénario mène le héros d'un pas fixe jusqu'au coup, comme pour la frappe du héros.
        [ScenarioDeCapture("geste-sur-le-temps", "anneau")]
        static IEnumerator Anneau(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var anneau = Retrouver<AnneauDuTemps>();
            if (controle.horloge != horloge) throw new InvalidOperationException("le héros n'est pas jugé sur le morceau de la scène");

            // De centre à centre : à mi-chemin entre le contact des deux corps et le bout de la portée du coup.
            var reglages = controle.reglages;
            float distance = (controle.Corps.radius + mannequin.Rayon + reglages.porteeDuCoup + mannequin.Rayon) / 2f;
            var versLeHeros = controle.transform.position - mannequin.transform.position;
            versLeHeros.y = 0f;
            if (versLeHeros == Vector3.zero) versLeHeros = -Vector3.forward;
            var position = mannequin.transform.position + versLeHeros.normalized * distance;
            position.y = controle.transform.position.y;
            controle.Placer(position);
            Physics.SyncTransforms();

            // Le morceau repart sur une horloge audio figée, avec les préférences de départ : le fichier du joueur ne
            // déplace pas la fenêtre de la photo.
            source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            // La musique se tait : l'horloge figée ne doit pas se recaler sur une source qui, elle, avancerait.
            horloge.Taire();
            source.TempsDsp = horloge.Depart + TEMPS_DU_GESTE * 60.0 / horloge.reglages.tempo;

            camera.transform.position = (controle.transform.position + mannequin.transform.position) / 2f - camera.transform.forward * DISTANCE_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            Time.timeScale = 0f;
            int avant = mannequin.CoupsRecus;
            bool surLeTemps = false;
            Action<GesteDuHeros> noter = geste => surLeTemps = geste.SurLeTemps;
            controle.UnGesteEstJuge += noter;
            var vers = mannequin.transform.position - controle.transform.position;
            bool part = controle.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z));
            controle.UnGesteEstJuge -= noter;
            if (!part) throw new InvalidOperationException("l'attaque du héros ne part pas");
            if (!surLeTemps) throw new InvalidOperationException("l'attaque pile sur le temps n'est pas jugée sur le temps");

            int images = 0;
            while (mannequin.CoupsRecus <= avant)
            {
                if (++images > IMAGES_MAX_POUR_TOUCHER)
                    throw new InvalidOperationException("le coup n'a pas touché le mannequin en " + IMAGES_MAX_POUR_TOUCHER + " images");
                controle.Avancer(PAS_DU_HEROS_S);
                yield return null;
            }
            anneau.Actualiser();
            if (!anneau.EclatEnCours) throw new InvalidOperationException("l'anneau n'a pas éclaté");
            if (anneau.SonsJoues == 0) throw new InvalidOperationException("le son de réussite n'a pas joué");
            if (mannequin.DerniersDegats <= reglages.degatsDuCoup) throw new InvalidOperationException("le coup sur le temps n'a pas porté son bonus");
        }

        // La pause ouverte par-dessus l'arène, sur la ligne du retard du son, calibrage en cours, quelques tapes faites.
        [ScenarioDeCapture("geste-sur-le-temps", "reglages")]
        static IEnumerator Reglages(Camera camera)
        {
            var ecran = Retrouver<EcranDuTemps>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            if (!horloge.Joue) throw new InvalidOperationException("le morceau ne joue pas");

            ecran.Ouvrir();
            ecran.Descendre();
            ecran.Descendre();
            if (ecran.Ligne != LigneDeLEcran.RetardDuSon) throw new InvalidOperationException("la pause n'est pas sur la ligne du retard du son");
            ecran.Valider();
            for (int i = 0; i < TAPES_PHOTOGRAPHIEES; i++)
            {
                if (source != null) source.TempsDsp += 60.0 / horloge.reglages.tempo;
                ecran.Valider();
            }
            if (!ecran.CalibrageEnCours || ecran.TapesFaites != TAPES_PHOTOGRAPHIEES)
                throw new InvalidOperationException("le calibrage n'est pas en cours : " + ecran.Texte);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
        }

        static T Retrouver<T>() where T : UnityEngine.Object
        {
            var trouve = UnityEngine.Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
