using System;
using System.Collections;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // La spéciale et l'ultime (groupe « speciale-et-ultime » : `-larsenScenario speciale-et-ultime`), avec la caméra de
    // jeu. L'ennemi de la scène est mis de côté ; le temps du jeu est figé, et le scénario fait avancer le héros à la
    // main : la photo ne dépend pas de la cadence de la capture.
    //   - « a-speciale » : le héros à mi-élan de sa spéciale, l'éventail à demi ouvert devant lui, le mannequin dedans.
    //     La jauge de l'ultime est à moitié chargée.
    //   - « b-ultime » : l'ultime chargé à plein vient de partir ; le héros est dans son coup, l'onde entière autour de
    //     lui, et la jauge s'est vidée.
    //   - « c-pret » : l'ultime chargé à plein, le héros au repos : la jauge dit « prêt ».
    static class ScenarioSpecialeEtUltime
    {
        const int IMAGES_DE_POSE = 10;
        const float TOLERANCE = 0.01f;

        [ScenarioDeCapture("speciale-et-ultime", "a-speciale")]
        static IEnumerator Speciale(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            Time.timeScale = 0f;
            var controle = Retrouver<ControleDuHeros>();
            var effets = Retrouver<EffetsDuHeros>();
            var jauge = Retrouver<JaugeDeLUltime>();
            var mannequin = Retrouver<Mannequin>();
            var r = controle.reglages;
            if (effets.heros != controle || jauge.heros != controle) throw new InvalidOperationException("les effets ou la jauge ne suivent pas le héros de la scène");

            // Le mannequin à portée de la spéciale, hors de celle de l'attaque, devant le héros.
            var vers = Vector3.ProjectOnPlane(camera.transform.right - camera.transform.forward, Vector3.up).normalized;
            mannequin.transform.position = controle.transform.position + vers * (r.porteeDeLaSpeciale - mannequin.Rayon);
            Physics.SyncTransforms();
            for (int i = 0; i < r.chargeMaximaleDeLUltime / 2; i++) controle.Automate.Charger();

            if (!controle.Commander(ActionDuHeros.Speciale, new Vector2(vers.x, vers.z))) throw new InvalidOperationException("la spéciale ne part pas");
            controle.Avancer(r.dureeDeLElanDeLaSpeciale / 2);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (controle.Automate.Etat != EtatDuHeros.ElanDeLaSpeciale) throw new InvalidOperationException("le héros n'est pas dans l'élan de sa spéciale : " + controle.Automate.Etat);
            if (!effets.EventailVisible) throw new InvalidOperationException("l'éventail de la spéciale ne se voit pas pendant son élan");
            if (Mathf.Abs(effets.RayonDeLEventail - r.porteeDeLaSpeciale / 2) > TOLERANCE)
                throw new InvalidOperationException("l'éventail n'est pas à moitié ouvert : " + effets.RayonDeLEventail + " m");
            if (effets.Opacite > r.opaciteMaximaleDesEffets + TOLERANCE) throw new InvalidOperationException("l'éventail dépasse l'opacité maximale : " + effets.Opacite);
            if (jauge.CransAllumes != r.chargeMaximaleDeLUltime / 2) throw new InvalidOperationException("la jauge ne montre pas la moitié de sa charge : " + jauge.CransAllumes);
        }

        [ScenarioDeCapture("speciale-et-ultime", "b-ultime")]
        static IEnumerator Ultime(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var effets = Retrouver<EffetsDuHeros>();
            var jauge = Retrouver<JaugeDeLUltime>();
            var r = controle.reglages;

            // La spéciale du scénario précédent se finit, puis l'ultime se charge à plein et part.
            for (int i = 0; i < 2000 && controle.Automate.Etat != EtatDuHeros.Libre; i++) controle.Avancer(0.01f);
            for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) controle.Automate.Charger();
            if (!controle.Automate.UltimePret) throw new InvalidOperationException("l'ultime n'est pas prêt, sa jauge pleine");
            if (!controle.Commander(ActionDuHeros.Ultime)) throw new InvalidOperationException("l'ultime ne part pas, sa jauge pleine");
            controle.Avancer(r.dureeDeLElanDeLUltime + r.dureeDuCoupDeLUltime / 2);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (controle.Automate.Etat != EtatDuHeros.CoupDeLUltime) throw new InvalidOperationException("le héros n'est pas dans le coup de son ultime : " + controle.Automate.Etat);
            if (!effets.OndeVisible) throw new InvalidOperationException("l'onde de l'ultime ne se voit pas pendant son coup");
            float attendu = EffetsDuHeros.RayonDessine(r.rayonDeLUltime, r);
            if (Mathf.Abs(effets.RayonDeLOnde - attendu) > TOLERANCE) throw new InvalidOperationException("l'onde n'a pas son rayon : " + effets.RayonDeLOnde + " m au lieu de " + attendu);
            if (effets.RayonDeLOnde > r.tailleMaximaleDesEffets + TOLERANCE) throw new InvalidOperationException("l'onde dépasse la taille maximale des effets");
            if (jauge.CransAllumes != 0) throw new InvalidOperationException("la jauge ne s'est pas vidée : " + jauge.CransAllumes + " crans allumés");
            if (Retrouver<Mannequin>().CoupsRecus == 0) throw new InvalidOperationException("l'ultime n'a pas touché le mannequin dans son rayon");
        }

        [ScenarioDeCapture("speciale-et-ultime", "c-pret")]
        static IEnumerator Pret(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var effets = Retrouver<EffetsDuHeros>();
            var jauge = Retrouver<JaugeDeLUltime>();
            var r = controle.reglages;

            for (int i = 0; i < 2000 && controle.Automate.Etat != EtatDuHeros.Libre; i++) controle.Avancer(0.01f);
            for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) controle.Automate.Charger();
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (controle.Automate.Etat != EtatDuHeros.Libre) throw new InvalidOperationException("le héros n'est pas au repos : " + controle.Automate.Etat);
            if (effets.EventailVisible || effets.OndeVisible) throw new InvalidOperationException("un effet reste allumé, le héros au repos");
            if (jauge.CransAllumes != r.chargeMaximaleDeLUltime) throw new InvalidOperationException("la jauge n'est pas pleine : " + jauge.CransAllumes);
            if (jauge.MotPret == null || !jauge.MotPret.enabled) throw new InvalidOperationException("la jauge pleine ne dit pas « prêt »");
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
