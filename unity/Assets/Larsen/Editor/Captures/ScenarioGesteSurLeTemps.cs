using System;
using System.Collections;
using UnityEngine;

namespace Larsen.Captures
{
    // Le geste sur le temps (groupe « geste-sur-le-temps » : `-larsenScenario geste-sur-le-temps`) : le temps ne se montre
    // qu'à la réussite. Trois photos, jouées dans l'ordre de leur nom, chacune reprenant ce que la précédente a posé :
    //   - « 1-sol-nu » : le héros face au mannequin, l'horloge audio figée pile sur un temps, le battement au sol caché
    //     (préférences de départ, sans fichier) : rien ne se dessine sous lui. Le scénario échoue si l'anneau se dessine.
    //   - « 2-eclat » : le héros frappe le mannequin pile sur ce temps : l'éclat blanc s'ouvre à ses pieds, et le coup porte
    //     son bonus. Le scénario échoue si l'anneau n'est pas allumé à la taille de l'éclat, si le coup ne porte pas son
    //     bonus, ou si, l'habilleur du Studio présent, la pression fait partir autre chose qu'un seul son de la banque
    //     `geste_juste` et le sifflement du coup, une fois s'il a de quoi jouer.
    //   - « 3-reglages » : la pause ouverte par-dessus, calibrage en cours.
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
        // L'écart toléré sur la taille de l'anneau, en part de son rayon.
        const float TOLERANCE_DE_LA_TAILLE = 1e-3f;

        // Une horloge audio arrêtée là où le scénario la pose : l'éclat de l'anneau, compté en temps audio, reste tel
        // qu'au geste quelle que soit la cadence de la capture.
        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        static SourceAudioFigee source;

        // Le héros face au mannequin, à portée de coup, l'horloge audio figée pile sur un temps, le battement au sol caché :
        // le sol est nu sous lui.
        [ScenarioDeCapture("geste-sur-le-temps", "1-sol-nu")]
        static IEnumerator SolNu(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var anneau = Retrouver<AnneauDuTemps>();
            if (controle.horloge != horloge) throw new InvalidOperationException("le héros n'est pas jugé sur le morceau de la scène");

            // De centre à centre : à mi-chemin entre le contact des deux corps et le bout de la portée du coup.
            var reglages = controle.reglages;
            float distance = (controle.Corps.radius + mannequin.Rayon + AttaqueDuHeros.DeLaSuite(reglages, 0).portee + mannequin.Rayon) / 2f;
            var versLeHeros = controle.transform.position - mannequin.transform.position;
            versLeHeros.y = 0f;
            if (versLeHeros == Vector3.zero) versLeHeros = -Vector3.forward;
            var position = mannequin.transform.position + versLeHeros.normalized * distance;
            position.y = controle.transform.position.y;
            controle.Placer(position);
            Physics.SyncTransforms();

            // Le morceau repart sur une horloge audio figée, avec les préférences de départ : le fichier du joueur ne
            // déplace ni la fenêtre de la photo, ni le battement au sol, caché au départ.
            source = new SourceAudioFigee { TempsDsp = 1 };
            var preferences = new PreferencesDuTemps(horloge.reglages, null);
            if (preferences.BattementAuSol) throw new InvalidOperationException("le battement au sol est affiché au départ");
            horloge.UtiliserLesPreferences(preferences);
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            // La musique se tait : l'horloge figée ne doit pas se recaler sur une source qui, elle, avancerait.
            horloge.Taire();
            source.TempsDsp = horloge.Depart + TEMPS_DU_GESTE * 60.0 / horloge.reglages.tempo;

            camera.transform.position = (controle.transform.position + mannequin.transform.position) / 2f - camera.transform.forward * DISTANCE_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues) != TEMPS_DU_GESTE)
                throw new InvalidOperationException("l'horloge n'est pas sur le temps du geste");
            anneau.Actualiser();
            if (anneau.Allume) throw new InvalidOperationException("l'anneau se dessine sans geste juste, pile sur un temps : le sol n'est pas nu");
        }

        // Le héros frappe le mannequin pile sur le temps : l'éclat s'ouvre sous lui. Le temps du jeu se fige
        // (`Time.timeScale = 0`) et le scénario mène le héros d'un pas fixe jusqu'au coup, comme pour la frappe du héros ;
        // l'horloge audio, figée, ne laisse pas l'éclat s'éteindre avant la photo.
        [ScenarioDeCapture("geste-sur-le-temps", "2-eclat")]
        static IEnumerator Eclat(Camera camera)
        {
            if (source == null) throw new InvalidOperationException("« 1-sol-nu » n'a pas posé l'horloge figée : « 2-eclat » se joue après lui");
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var anneau = Retrouver<AnneauDuTemps>();
            var habilleur = UnityEngine.Object.FindFirstObjectByType<HabilleurStudio>();
            if (anneau.GetComponentsInChildren<AudioSource>(true).Length > 0) throw new InvalidOperationException("l'anneau a une source audio : un second son partirait");

            Time.timeScale = 0f;
            int avant = mannequin.CoupsRecus;
            int sonsAvant = habilleur != null ? habilleur.SonsPartis.Count : 0;
            bool surLeTemps = false;
            Action<GesteDuHeros> noter = geste => surLeTemps = geste.SurLeTemps;
            controle.UnGesteEstJuge += noter;
            var vers = mannequin.transform.position - controle.transform.position;
            bool part = controle.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z));
            controle.UnGesteEstJuge -= noter;
            if (!part) throw new InvalidOperationException("l'attaque du héros ne part pas");
            if (!surLeTemps) throw new InvalidOperationException("l'attaque pile sur le temps n'est pas jugée sur le temps");

            // À l'image de la pression : l'anneau allumé, et un seul son, celui du geste juste.
            if (!anneau.Allume) throw new InvalidOperationException("le geste juste n'allume pas l'anneau à l'image de la pression");
            if (habilleur != null)
            {
                // Un seul son du temps, de la banque du geste juste, et le sifflement du coup, une fois s'il a de quoi jouer.
                var sifflement = controle.reglages.SifflementQuiJoue(controle.Automate.AttaqueEnCours.sifflement);
                string lame = sifflement.banque;
                int sifflementsVoulus = HabilleurStudio.SonQuiJoue(habilleur.catalogue, sifflement, out _, out _) ? 1 : 0;
                int justes = 0, sifflements = 0;
                for (int i = sonsAvant; i < habilleur.SonsPartis.Count; i++)
                {
                    var parti = habilleur.SonsPartis[i];
                    if (parti.cle == HabilleurStudio.SON_GESTE_JUSTE) justes++;
                    else if (parti.banqueDeLaLigne == lame) sifflements++;
                    else throw new InvalidOperationException("la pression du geste juste fait partir un son de la banque « " + parti.cle + " », ni du geste juste ni du sifflement du coup");
                }
                if (justes != 1) throw new InvalidOperationException("la pression du geste juste fait partir " + justes + " sons du geste juste au lieu d'un");
                if (sifflements != sifflementsVoulus) throw new InvalidOperationException("la pression du geste juste fait partir " + sifflements + " sifflements au lieu de " + sifflementsVoulus);
            }
            else Debug.Log("CAPTURE : aucun habilleur du Studio dans la scène, le son du geste juste n'est pas vérifié");

            int images = 0;
            while (mannequin.CoupsRecus <= avant)
            {
                if (++images > IMAGES_MAX_POUR_TOUCHER)
                    throw new InvalidOperationException("le coup n'a pas touché le mannequin en " + IMAGES_MAX_POUR_TOUCHER + " images");
                controle.Avancer(PAS_DU_HEROS_S);
                yield return null;
            }
            anneau.Actualiser();
            var r = horloge.reglages;
            if (!anneau.EclatEnCours || !anneau.Allume) throw new InvalidOperationException("l'anneau n'est pas allumé par l'éclat");
            if (Mathf.Abs(anneau.Taille - (1 + r.tailleDeLEclat)) > TOLERANCE_DE_LA_TAILLE)
                throw new InvalidOperationException("l'anneau n'est pas à la taille de l'éclat : " + anneau.Taille + " au lieu de " + (1 + r.tailleDeLEclat));
            // Le coup vient de toucher : l'attaque en cours est la sienne, et ses dégâts hors bonus sont ceux de ce coup.
            if (mannequin.DerniersDegats <= controle.DegatsDe(ActionDuHeros.Attaque)) throw new InvalidOperationException("le coup sur le temps n'a pas porté son bonus");
        }

        // La pause ouverte par-dessus l'arène, sur la ligne du retard du son, calibrage en cours, quelques tapes faites.
        [ScenarioDeCapture("geste-sur-le-temps", "3-reglages")]
        static IEnumerator Reglages(Camera camera)
        {
            var ecran = Retrouver<EcranDuTemps>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            if (!horloge.Joue) throw new InvalidOperationException("le morceau ne joue pas");

            ecran.Ouvrir();
            ecran.Choisir(LigneDeLEcran.RetardDuSon);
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
