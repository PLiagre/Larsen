using System;
using System.Collections;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // La mort et la relance (groupe « mort » : `-larsenScenario mort`), deux photos avec la caméra de jeu, dans l'ordre
    // de leur nom ; ce que la première pose reste pour la seconde.
    //   - « a-ecran » : la run partie, sa première salle lancée, sa première vague entrée, le combo monté ; le héros reçoit
    //     son dernier coup. L'écran de mort dit la salle où il tombe, ce qui l'a porté et le meilleur combo, son bouton
    //     de relance de la run déjà choisi, allumé une fois le délai passé. Le bandeau se tait, et le panneau des commandes
    //     n'a que son rappel de la pause.
    //   - « b-relancee » : un seul geste, et la run est relancée sur place : le héros à sa place de départ, la vie pleine,
    //     plus aucun ennemi, le cercle de départ revenu, le bandeau qui dit « Salle 1 sur 12 », le panneau des commandes
    //     entier de nouveau.
    // L'horloge audio est figée et le temps du jeu arrêté : rien ne dépend de la cadence de la capture.
    static class ScenarioMort
    {
        const int IMAGES_DE_POSE = 10;
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel le héros entre dans le cercle.
        const int TEMPS_DE_L_ENTREE = 2;
        // Les gestes justes qui montent le combo avant le coup fatal.
        const int GESTES = 12;
        const string TYPE_QUI_FRAPPE = "contact";

        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        static Vector3 placeDeDepart;

        [ScenarioDeCapture("mort", "a-ecran")]
        static IEnumerator Ecran(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var combo = Retrouver<ComboDuHeros>();
            var ecran = Retrouver<EcranDeMort>();
            var relance = Retrouver<Relance>();
            var bandeau = Retrouver<BandeauDeLArene>();
            var panneau = Retrouver<PanneauDesCommandes>();
            var run = Retrouver<ControleDeLaRun>();
            if (ecran.heros != controle || ecran.relance != relance || ecran.combo != combo || ecran.run != run) throw new InvalidOperationException("l'écran de mort ne suit pas le héros, le combo, la relance et la run de la scène");
            if (relance.heros != controle || relance.salle != salle || relance.combo != combo) throw new InvalidOperationException("la relance ne remet pas le héros, la salle et le combo de la scène");
            placeDeDepart = controle.transform.position;
            if (relance.PlaceDeDepart != placeDeDepart) throw new InvalidOperationException("la relance n'a pas noté la place de départ du héros");

            Time.timeScale = 0f;
            var source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            double duree = 60.0 / horloge.reglages.tempo;

            // Le héros entre dans le cercle, la salle s'ouvre, et sa première vague entre sur son temps.
            controle.Placer(salle.depart.position + Vector3.up * placeDeDepart.y);
            Physics.SyncTransforms();
            source.TempsDsp = horloge.Depart + (TEMPS_DE_L_ENTREE + 0.5) * duree;
            yield return null;
            if (salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la salle : " + salle.Etat);
            long vague = salle.TempsDOuverture + salle.Donnees.Vagues[0].TempsApres;
            source.TempsDsp = horloge.Depart + vague * duree;
            yield return null;
            if (salle.VaguesParties != 1 || salle.EnnemisVivants == 0) throw new InvalidOperationException("la première vague n'est pas entrée");

            // Le combo monte, puis le coup fatal tombe : l'écran de mort s'ouvre à l'image suivante.
            for (int i = 0; i < GESTES; i++) combo.Combo.GesteJuste(vague + i, vague + i);
            source.TempsDsp = horloge.Depart + (vague + GESTES) * duree;
            yield return null;
            if (combo.Valeur != GESTES) throw new InvalidOperationException("le combo vaut " + combo.Valeur + " au lieu de " + GESTES);
            if (ecran.Ouvert) throw new InvalidOperationException("l'écran de mort est ouvert sur un héros debout");
            string auteur = salle.catalogue.Trouver(TYPE_QUI_FRAPPE).nomALEcran;
            controle.Recevoir(controle.PointsDeVie, auteur);
            if (!controle.Tombe) throw new InvalidOperationException("le héros n'est pas tombé");
            yield return null;
            if (!ecran.Ouvert) throw new InvalidOperationException("l'écran de mort ne s'ouvre pas à la chute");
            if (relance.Relances != 0) throw new InvalidOperationException("la salle se relance sans geste");

            // Le délai passe sans pression : le bouton s'allume.
            ecran.Avancer(controle.reglages.delaiAvantLaRelance, false, false);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (!ecran.RelancePossible) throw new InvalidOperationException("le délai passé, le geste qui relance n'est pas lu");
            if (ecran.Bouton.color != horloge.reglages.couleurDuChoix) throw new InvalidOperationException("le bouton de relance n'est pas allumé");
            if (!ecran.Coup.text.Contains(auteur)) throw new InvalidOperationException("l'écran ne dit pas ce qui a porté le dernier coup : « " + ecran.Coup.text + " »");
            if (!ecran.Meilleur.text.EndsWith(GESTES.ToString())) throw new InvalidOperationException("l'écran ne dit pas le meilleur combo, " + GESTES + " : « " + ecran.Meilleur.text + " »");
            string chute = string.Format(BandeauDeLArene.PHRASE_DE_LA_SALLE, run.NumeroDeLaSalle, run.NombreDeSalles);
            if (!run.Partie || ecran.Salle.text != chute) throw new InvalidOperationException("l'écran ne dit pas « " + chute + " » : « " + ecran.Salle.text + " »");
            if (ecran.Bouton.text != EcranDeMort.BOUTON) throw new InvalidOperationException("l'écran n'a pas son bouton « " + EcranDeMort.BOUTON + " » : « " + ecran.Bouton.text + " »");
            bandeau.Actualiser();
            if (bandeau.Visible) throw new InvalidOperationException("le bandeau parle sous l'écran de mort : « " + bandeau.Phrase + " »");
            if (panneau.Visible) throw new InvalidOperationException("le panneau des commandes reste entier sous l'écran de mort");
            if (!panneau.RappelVisible) throw new InvalidOperationException("la run partie, le rappel de la pause ne reste pas sous l'écran de mort");
            if (relance.Relances != 0) throw new InvalidOperationException("la salle s'est relancée pendant la pose");
        }

        [ScenarioDeCapture("mort", "b-relancee")]
        static IEnumerator Relancee(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var combo = Retrouver<ComboDuHeros>();
            var ecran = Retrouver<EcranDeMort>();
            var relance = Retrouver<Relance>();
            var bandeau = Retrouver<BandeauDeLArene>();
            var panneau = Retrouver<PanneauDesCommandes>();
            var jauge = Retrouver<JaugeDeVie>();
            if (!ecran.Ouvert || !ecran.RelancePossible) throw new InvalidOperationException("l'écran de mort n'est pas resté ouvert, prêt à relancer");

            // Un seul geste.
            ecran.Avancer(0, true, true);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (relance.Relances != 1) throw new InvalidOperationException("un geste ne relance pas la salle une fois : " + relance.Relances);
            if (relance.DureeDeLaDerniereRelance < 0 || relance.DureeDeLaDerniereRelance > 1) throw new InvalidOperationException("la relance a pris " + relance.DureeDeLaDerniereRelance + " s");
            if (ecran.Ouvert) throw new InvalidOperationException("l'écran de mort reste sur le héros relevé");
            if (controle.Tombe || controle.PointsDeVie != controle.reglages.pointsDeVie) throw new InvalidOperationException("le héros n'a pas retrouvé toute sa vie");
            if (controle.transform.position != placeDeDepart) throw new InvalidOperationException("le héros n'est pas à sa place de départ : " + controle.transform.position);
            if (jauge.MarquesAllumees != controle.reglages.pointsDeVie) throw new InvalidOperationException("la jauge ne montre pas la vie pleine");
            if (salle.Etat != EtatDeLaSalle.Attente || salle.VaguesParties != 0) throw new InvalidOperationException("la salle n'est pas revenue à son attente : " + salle.Etat);
            if (Object.FindObjectsByType<ControleDeLEnnemi>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length != 0)
                throw new InvalidOperationException("un ennemi reste dans la salle relancée");
            if (Object.FindObjectsByType<ZoneDuDanger>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length != 0)
                throw new InvalidOperationException("une zone du danger reste dans la salle relancée");
            if (salle.Cercle == null || !salle.Cercle.enabled) throw new InvalidOperationException("le cercle de départ n'est pas revenu");
            if (combo.Valeur != 0 || combo.Meilleur != 0) throw new InvalidOperationException("le combo n'est pas revenu à zéro");
            bandeau.Actualiser();
            string attente = ScenarioSalle.PhraseDuBandeau(bandeau.run, "");
            if (bandeau.run == null || bandeau.Phrase != attente) throw new InvalidOperationException("le bandeau ne dit pas « " + attente + " » : « " + bandeau.Phrase + " »");
            if (Retrouver<ControleDeLaRun>().Partie) throw new InvalidOperationException("la run est restée partie après la relance");
            if (!panneau.Visible) throw new InvalidOperationException("le panneau des commandes n'est pas revenu");
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
