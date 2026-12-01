using System;
using System.Collections;
using UnityEngine;

namespace Larsen.Captures
{
    // Le mannequin après un coup : dans le groupe « legendes » (photo « arene-au-depart-mannequin », jouée juste après
    // « arene-au-depart »), et dans le groupe « salle » (photo « a-mannequin », que `ScenarioSalle` joue après « a-depart »).
    // Avec la caméra de jeu, qui suit le héros : il s'est avancé à portée du mannequin et l'a frappé d'un vrai coup, hors du
    // temps. Au-dessus du mannequin, son nom est écrit avant le coup, puis « 1 coup · dernier : 10, hors du temps ».
    // L'horloge audio est figée au milieu d'un temps : le coup est hors du temps quelle que soit la cadence de la
    // capture. Le temps du jeu est arrêté, et le scénario mène le héros d'un pas fixe par image jusqu'au coup qui
    // touche. Le combo est remis à zéro ensuite, pour les photos qui suivent.
    static class ScenarioMannequin
    {
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel le coup part : à un demi-temps de chaque temps, hors de toute fenêtre.
        const double TEMPS_DU_COUP = 4.5;
        const int IMAGES_DE_POSE = 10;
        const int IMAGES_MAX_POUR_TOUCHER = 300;
        // Le pas que le scénario donne au héros à chaque image, le temps du jeu figé : une image à soixante par seconde.
        const float PAS_DU_HEROS_S = 1f / 60f;

        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        // La caméra de jeu est là où la scène l'a posée : elle suit le héros depuis son écart.
        [ScenarioDeCapture("legendes", "arene-au-depart-mannequin")]
        static IEnumerator ApresUnCoup(Camera camera)
        {
            var ecart = camera.transform.position - Retrouver<ControleDuHeros>().transform.position;
            var coup = Frapper(camera, ecart);
            while (coup.MoveNext()) yield return coup.Current;
        }

        // Le héros s'avance à portée du mannequin et le frappe d'un vrai coup hors du temps ; la caméra le suit à `ecart`.
        // Échoue si le mannequin n'écrit pas ce coup au-dessus de lui.
        public static IEnumerator Frapper(Camera camera, Vector3 ecart)
        {
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var combo = Retrouver<ComboDuHeros>();
            var reglages = controle.reglages;
            if (mannequin.CoupsRecus != 0) throw new InvalidOperationException("le mannequin a déjà reçu un coup : « " + mannequin.Ecrit + " »");
            if (mannequin.Ecrit != Mannequin.NOM) throw new InvalidOperationException("le mannequin ne porte pas son nom avant le coup : « " + mannequin.Ecrit + " »");

            Time.timeScale = 0f;
            var source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            source.TempsDsp = horloge.Depart + TEMPS_DU_COUP * (60.0 / horloge.reglages.tempo);

            // De centre à centre : à mi-chemin entre le contact des deux corps et le bout de la portée du coup, du côté du
            // héros. La caméra de jeu le suit.
            float contact = controle.Corps.radius + mannequin.Rayon;
            float bout = reglages.porteeDuCoup + mannequin.Rayon;
            var versLeHeros = Vector3.ProjectOnPlane(controle.transform.position - mannequin.transform.position, Vector3.up);
            if (versLeHeros == Vector3.zero) versLeHeros = -Vector3.forward;
            var position = mannequin.transform.position + versLeHeros.normalized * ((contact + bout) / 2f);
            position.y = controle.transform.position.y;
            controle.Placer(position);
            camera.transform.position = controle.transform.position + ecart;
            Physics.SyncTransforms();
            yield return null;

            var vers = mannequin.transform.position - controle.transform.position;
            if (!controle.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z))) throw new InvalidOperationException("l'attaque du héros ne part pas");
            int images = 0;
            while (mannequin.CoupsRecus == 0)
            {
                if (++images > IMAGES_MAX_POUR_TOUCHER) throw new InvalidOperationException("le coup n'a pas touché le mannequin en " + IMAGES_MAX_POUR_TOUCHER + " images");
                controle.Avancer(PAS_DU_HEROS_S);
                yield return null;
            }
            // Le héros finit son coup : il redevient libre, prêt pour les photos qui suivent.
            for (int i = 0; i < IMAGES_MAX_POUR_TOUCHER && controle.Automate.Etat != EtatDuHeros.Libre; i++)
            {
                controle.Avancer(PAS_DU_HEROS_S);
                yield return null;
            }
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (mannequin.CoupsRecus != 1) throw new InvalidOperationException("le mannequin a reçu " + mannequin.CoupsRecus + " coups au lieu d'un");
            if (!Mathf.Approximately(mannequin.DerniersDegats, reglages.degatsDuCoup))
                throw new InvalidOperationException("le coup hors du temps vaut " + mannequin.DerniersDegats + " au lieu de " + reglages.degatsDuCoup + " : il a été jugé sur le temps");
            string attendu = Mannequin.Trace(1, reglages.degatsDuCoup, false);
            if (mannequin.Ecrit != attendu || mannequin.Texte == null || mannequin.Texte.text != attendu)
                throw new InvalidOperationException("le mannequin n'écrit pas « " + attendu + " » : « " + mannequin.Ecrit + " »");
            if (mannequin.Toile == null || !mannequin.Toile.enabled) throw new InvalidOperationException("la toile du mannequin est cachée");
            // L'écran que la caméra rend : celui que lit le texte pour se placer.
            var ecran = new Rect(0, 0, camera.pixelWidth, camera.pixelHeight);
            var point = camera.WorldToScreenPoint(mannequin.transform.position + Vector3.up * reglages.hauteurDuTexteDuMannequin);
            if (point.z <= 0 || !ecran.Contains(point)) throw new InvalidOperationException("le texte du mannequin est hors de l'écran : " + point + " (écran " + ecran + ")");
            combo.Remettre();
        }

        static T Retrouver<T>() where T : UnityEngine.Object
        {
            var trouve = UnityEngine.Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
