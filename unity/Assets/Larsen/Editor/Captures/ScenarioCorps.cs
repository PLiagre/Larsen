using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Les corps qui jouent leurs gestes (groupe « corps » : `-larsenScenario corps`), sept photos dans l'ordre de leur nom.
    // Chacune montre une pose du corps entier à son plus lisible, la caméra de trois quarts et de près : le corps remplit une
    // bonne part de l'image et se voit de côté, un peu de face, un peu de haut.
    //   - « a-frappe-du-heros » : le héros face au mannequin, à l'instant où son coup touche : il se fend, avancé et penché
    //     en avant, la pose pleine.
    //   - « b-dash-du-heros » : le héros à mi-dash, couché dans sa course : avancé, penché en avant et écrasé.
    //   - « c-garde-du-heros » : le héros en parade, la pose pleine : reculé, penché et écrasé derrière sa garde.
    //   - « d-contact-a-mi-annonce », « f-lourd-a-mi-annonce » : l'ennemi, face au héros, à mi-annonce de son coup ; le contact
    //     est penché en avant, le lourd cabré en arrière, haussé et étiré.
    //   - « e-tireur-a-mi-annonce » : le tireur à mi-annonce de son tir, ramassé.
    //   - « g-boss-avant-sa-frappe » : le boss engagé, à 90 % de l'annonce de son premier coup : sa pose est presque pleine,
    //     il se lève et se cambre.
    // Quand le héros mène un corps à squelette, ses trois photos vérifient que le lecteur joue le geste de son état et
    // cadrent l'enveloppe des rendus de ce corps, pas celle de l'habit, qui ne bouge plus.
    // Le temps du jeu est arrêté dès que le héros est dans son geste (`Time.timeScale = 0`), et le scénario mène le héros
    // lui-même d'un pas fixe : l'automate ne vieillit plus, donc la pose tient. Les ennemis et le boss lisent leur annonce
    // sur l'horloge audio : elle est figée à l'instant voulu, sur une sortie muette. Chaque scénario range ce que le
    // précédent a posé (les ennemis fabriqués, le héros relevé), et le temps reste arrêté pour la photo, prise après la fin
    // du scénario. Chacun échoue si la pose n'est pas là : la photo ne montrerait qu'un repos.
    static class ScenarioCorps
    {
        const string CHEMIN_DU_CATALOGUE = "Assets/Larsen/Ennemis/CatalogueDesEnnemis.asset";
        const int FREQUENCE = 48000;
        const int IMAGES_DE_POSE = 6;
        const int IMAGES_MAX_POUR_TOUCHER = 300;
        // Le pas que le scénario donne au héros à chaque image, le temps du jeu figé : une image à soixante par seconde.
        const float PAS_DU_HEROS_S = 1f / 60f;

        // La caméra : à `AZIMUT_DEG` du regard du corps, au-dessus de lui de `TANGAGE_DEG`, assez près pour que l'enveloppe de
        // son habit remplisse l'image, à `MARGE_DU_CADRAGE` près, en `TOURS_DE_CADRAGE` approches.
        const float AZIMUT_DEG = 65f;
        const float TANGAGE_DEG = 26f;
        const float MARGE_DU_CADRAGE = 0.1f;
        const int TOURS_DE_CADRAGE = 4;
        // L'enveloppe entière de l'habit se voit dans l'image hors de ces marges, en parts de l'image.
        const float MARGE_DES_COTES = 0.04f;
        const float MARGE_DU_BAS = 0.08f;
        const float MARGE_DU_HAUT = 0.04f;

        // Le temps du morceau au milieu duquel l'ennemi décide son attaque.
        const int TEMPS_DE_LA_DECISION = 8;
        // Un ennemi de mêlée se pose à cette part de sa portée de déclenchement ; le tireur, à cette distance du héros.
        internal const float PART_DE_LA_PORTEE = 0.8f;
        internal const float DISTANCE_DU_TIREUR_M = 6f;
        // L'annonce de l'ennemi à mi-chemin, et du boss à neuf dixièmes.
        internal const float MILIEU_DE_L_ANNONCE = 0.5f;
        const float ANNONCE_DU_BOSS = 0.9f;
        internal const float TOLERANCE_DE_LA_PART = 0.05f;
        // L'écart de la pose à son repos au-delà duquel elle se lit à l'œil, en mètres.
        internal const float ECART_MINIMAL_M = 0.01f;

        // Le boss : l'instant du morceau des salles au départ, le pas de l'horloge (une part de temps), les pas qu'une
        // attente peut durer, la distance du héros au boss.
        const double INSTANT_DU_MORCEAU_DES_SALLES_S = 0.5;
        const int PAS_PAR_TEMPS = 8;
        const int PAS_MAX = 400;
        const int IMAGES_POUR_ENTRER = 8;
        const float DISTANCE_DU_HEROS_AU_BOSS_M = 5f;

        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        // Une sortie qui ne joue rien : l'horloge figée ne se recale sur aucune source, au passage au morceau du boss non plus.
        sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        static readonly List<ControleDeLEnnemi> fabriques = new List<ControleDeLEnnemi>();
        // Là où le héros se tenait avant le premier scénario : les ennemis et le boss se posent autour de ce point.
        static Vector3? depart;

        // ----- le héros -----

        [ScenarioDeCapture("corps", "a-frappe-du-heros")]
        static IEnumerator FrappeDuHeros(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            if (depart == null) depart = controle.transform.position;
            Time.timeScale = 0f;

            var vers = PlacerFaceAuMannequin(controle, mannequin);
            int avant = mannequin.CoupsRecus;
            if (!controle.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z)))
                throw new InvalidOperationException("l'attaque du héros ne part pas");
            int images = 0;
            while (mannequin.CoupsRecus <= avant)
            {
                if (++images > IMAGES_MAX_POUR_TOUCHER)
                    throw new InvalidOperationException("le coup n'a pas touché le mannequin en " + IMAGES_MAX_POUR_TOUCHER + " images");
                controle.Avancer(PAS_DU_HEROS_S);
                // Le temps du jeu est figé : un corps à squelette ne lit le pas que le scénario lui donne.
                if (controle.Gestes.MeneUnSquelette) controle.Gestes.Actualiser(PAS_DU_HEROS_S);
                yield return null;
            }

            CadrerLeHeros(camera, controle);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierLeHeros(camera, controle, EtatDuHeros.Coup);
        }

        [ScenarioDeCapture("corps", "b-dash-du-heros")]
        static IEnumerator DashDuHeros(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            Time.timeScale = 0f;
            if (mannequin.CoupsRecus != 0) mannequin.Remettre();
            if (mannequin.Toile != null) mannequin.Toile.gameObject.SetActive(false);

            // Le dash court de côté, devant le mannequin, sans le traverser ; il part de la moitié de sa distance en arrière :
            // à mi-dash, le héros est là où il frappait.
            var vers = PlacerFaceAuMannequin(controle, mannequin);
            var cote = Vector3.Cross(Vector3.up, vers).normalized;
            var milieu = controle.transform.position;
            controle.Placer(milieu - cote * (controle.Automate.DistanceDuDash / 2f));
            Physics.SyncTransforms();
            controle.Automate.Diriger(new Vector2(cote.x, cote.z));
            if (!controle.Commander(ActionDuHeros.Dash)) throw new InvalidOperationException("le dash du héros ne part pas");
            controle.Automate.Diriger(Vector2.zero);
            controle.Avancer(controle.reglages.dureeDuDash / 2f);
            yield return null;

            CadrerLeHeros(camera, controle);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierLeHeros(camera, controle, EtatDuHeros.Dash);
        }

        [ScenarioDeCapture("corps", "c-garde-du-heros")]
        static IEnumerator GardeDuHeros(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            Time.timeScale = 0f;
            if (mannequin.CoupsRecus != 0) mannequin.Remettre();
            if (mannequin.Toile != null) mannequin.Toile.gameObject.SetActive(false);

            var vers = PlacerFaceAuMannequin(controle, mannequin);
            controle.Automate.Diriger(new Vector2(vers.x, vers.z));
            if (!controle.Commander(ActionDuHeros.Parade)) throw new InvalidOperationException("la parade du héros ne part pas");
            controle.Automate.Diriger(Vector2.zero);
            controle.Avancer(controle.reglages.dureeDeLaParade / 4f);
            yield return null;

            CadrerLeHeros(camera, controle);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            VerifierLeHeros(camera, controle, EtatDuHeros.Parade);
        }

        // Relève le héros, tourné vers le mannequin, à mi-chemin entre le contact des deux corps et le bout de la portée du
        // coup ; rend la direction du mannequin, de longueur 1, dans le plan du sol.
        internal static Vector3 PlacerFaceAuMannequin(ControleDuHeros controle, Mannequin mannequin)
        {
            var reglages = controle.reglages;
            if (reglages == null) throw new InvalidOperationException("le héros n'a pas de réglages");
            float contact = controle.Corps.radius + mannequin.Rayon;
            float bout = AttaqueDuHeros.DeLaSuite(reglages, 0).portee + mannequin.Rayon;
            var versLeHeros = Vector3.ProjectOnPlane(controle.transform.position - mannequin.transform.position, Vector3.up);
            if (versLeHeros == Vector3.zero) versLeHeros = -Vector3.forward;
            versLeHeros.Normalize();
            var position = mannequin.transform.position + versLeHeros * ((contact + bout) / 2f);
            position.y = controle.transform.position.y;
            controle.Relever(position, Quaternion.LookRotation(-versLeHeros, Vector3.up));
            Physics.SyncTransforms();
            return -versLeHeros;
        }

        // Le héros est dans l'état du geste, son corps est dans l'image, et sa pose est celle du geste : avec un corps à
        // squelette, le lecteur joue le geste de l'état ; avec l'habit, la pose est pleine (sa part près de 1) et se lit.
        static void VerifierLeHeros(Camera camera, ControleDuHeros controle, EtatDuHeros etat)
        {
            if (controle.Automate.Etat != etat)
                throw new InvalidOperationException("le héros n'est pas dans l'état " + etat + " : " + controle.Automate.Etat);
            var gestes = controle.Gestes;
            if (gestes == null) throw new InvalidOperationException("le héros n'a pas ses gestes");
            if (gestes.MeneUnSquelette)
            {
                string joue = gestes.Animation != null ? gestes.Animation.Geste : null;
                string attendu = gestes.Animation != null
                    ? AnimationDuHeros.GesteJoue(etat, controle.Automate.AttaqueEnCours, gestes.Animation.GestesJouables)
                    : AnimationDuHeros.GesteDeLEtat(etat);
                if (joue != attendu)
                    throw new InvalidOperationException("le lecteur du héros joue « " + joue + " » au lieu de « " + attendu + " » (" + etat + ")");
                VerifierQueLeCorpsSeVoit(camera, "le héros", Enveloppe(CorpsDuSquelette(gestes)));
                return;
            }
            if (Mathf.Abs(gestes.Part - 1) > TOLERANCE_DE_LA_PART)
                throw new InvalidOperationException("la pose du héros (" + etat + ") n'est pas pleine : sa part est " + gestes.Part);
            if (!(gestes.Ecart > ECART_MINIMAL_M))
                throw new InvalidOperationException("la pose du héros (" + etat + ") ne déplace pas son habit : écart " + gestes.Ecart + " m");
            VerifierQueLeCorpsSeVoit(camera, "le héros", Enveloppe(gestes.Habit));
        }

        // ----- les ennemis -----

        [ScenarioDeCapture("corps", "d-contact-a-mi-annonce")]
        static IEnumerator ContactAMiAnnonce(Camera camera) => AMiAnnonce(camera, "contact");

        [ScenarioDeCapture("corps", "e-tireur-a-mi-annonce")]
        static IEnumerator TireurAMiAnnonce(Camera camera) => AMiAnnonce(camera, "tireur");

        [ScenarioDeCapture("corps", "f-lourd-a-mi-annonce")]
        static IEnumerator LourdAMiAnnonce(Camera camera) => AMiAnnonce(camera, "lourd");

        // L'ennemi du type `type`, éveillé, face au héros, photographié à mi-annonce de son coup, l'horloge audio figée.
        static IEnumerator AMiAnnonce(Camera camera, string type)
        {
            Ranger();
            Time.timeScale = 0f;
            var catalogue = Catalogue();
            var controle = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            CacherLeMannequin();

            var source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            double duree = 60.0 / horloge.reglages.tempo;

            var reglages = catalogue.Trouver(type);
            if (reglages == null) throw new InvalidOperationException("le catalogue ne connaît pas le type « " + type + " »");
            float distance = reglages.avanceDuDepart > 0 ? DISTANCE_DU_TIREUR_M : reglages.porteeDeDeclenchement * PART_DE_LA_PORTEE;
            var ici = Depart();
            var versLEnnemi = Vector3.right;
            controle.Relever(ici, Quaternion.LookRotation(versLEnnemi, Vector3.up));
            var auSol = new Vector3(ici.x, 0, ici.z) + versLEnnemi * distance;
            var ennemi = catalogue.Fabriquer(type, auSol, controle, horloge, -versLEnnemi);
            fabriques.Add(ennemi);
            ennemi.Automate.Eveiller();
            Physics.SyncTransforms();

            source.TempsDsp = horloge.Depart + (TEMPS_DE_LA_DECISION + 0.5) * duree;
            yield return null;
            if (ennemi.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("le " + type + " n'annonce pas son coup : " + ennemi.Automate.Etat);
            var attaque = ennemi.Automate.Attaque;
            double instant = attaque.Debut + (attaque.Frappe - attaque.Debut) * (double)MILIEU_DE_L_ANNONCE;
            source.TempsDsp = horloge.Depart + instant * duree;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            var gestes = ennemi.GetComponent<GestesDeLEnnemi>();
            if (gestes == null) throw new InvalidOperationException("le " + type + " n'a pas ses gestes");
            CadrerLeCorps(camera, ennemi.transform, EnveloppeDeLEnnemi(gestes));
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (ennemi.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("le " + type + " a quitté son annonce : " + ennemi.Automate.Etat);
            if (ennemi.CoupsResolus != 0) throw new InvalidOperationException("le coup du " + type + " a frappé pendant la pose");
            if (Mathf.Abs(gestes.Part - MILIEU_DE_L_ANNONCE) > TOLERANCE_DE_LA_PART)
                throw new InvalidOperationException("le " + type + " n'est pas à mi-annonce : sa part est " + gestes.Part);
            if (!(gestes.Ecart > ECART_MINIMAL_M))
                throw new InvalidOperationException("la pose du " + type + " ne déplace pas son corps : écart " + gestes.Ecart + " m");
            VerifierQueLeCorpsSeVoit(camera, "le " + type, EnveloppeDeLEnnemi(gestes));
        }

        static CatalogueDesEnnemis Catalogue()
        {
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(CHEMIN_DU_CATALOGUE);
            if (catalogue == null) throw new InvalidOperationException("le catalogue des ennemis n'est pas à " + CHEMIN_DU_CATALOGUE);
            var fautes = catalogue.Fautes();
            if (fautes.Count > 0) throw new InvalidOperationException("le catalogue des ennemis est incomplet :\n" + string.Join("\n", fautes));
            return catalogue;
        }

        // Range les ennemis qu'un scénario précédent a fabriqués, et ceux que la scène porte.
        static void Ranger()
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            foreach (var ennemi in fabriques)
                if (ennemi != null) Object.Destroy(ennemi.gameObject);
            fabriques.Clear();
        }

        // Le mannequin se tient là où la scène pose le boss et les ennemis : il cacherait leur corps.
        static void CacherLeMannequin()
        {
            var mannequin = Object.FindFirstObjectByType<Mannequin>();
            if (mannequin == null) return;
            if (mannequin.Toile != null) mannequin.Toile.gameObject.SetActive(false);
            mannequin.gameObject.SetActive(false);
        }

        static Vector3 Depart()
        {
            if (depart == null) throw new InvalidOperationException("« a-frappe-du-heros » n'a pas noté où se tenait le héros : les ennemis se jouent après lui");
            return depart.Value;
        }

        // ----- le boss -----

        [ScenarioDeCapture("corps", "g-boss-avant-sa-frappe")]
        static IEnumerator BossAvantSaFrappe(Camera camera)
        {
            Ranger();
            CacherLeMannequin();
            var heros = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var boss = Retrouver<ControleDuBoss>();
            var run = Retrouver<ControleDeLaRun>();
            var salle = Retrouver<ControleDeLaSalle>();
            if (boss.heros != heros || boss.horloge != horloge || boss.salle != salle) throw new InvalidOperationException("le boss ne suit pas le héros, le morceau et la salle de la scène");
            if (!run.Preparer()) throw new InvalidOperationException("la run ne peut pas se jouer : " + run.Refus);
            if (!boss.Preparer()) throw new InvalidOperationException("le boss ne peut pas se jouer : " + boss.Refus);
            if (boss.Engage || run.Partie || salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la scène n'est pas au départ : le boss n'est pas engagé avant ce scénario");
            float hauteurDuHeros = Depart().y;
            heros.Relever(Depart(), Quaternion.identity);

            // Le morceau des salles repart sur une horloge audio figée, sans source qui joue : elle ne se recale sur rien, au
            // passage au morceau du boss non plus.
            Time.timeScale = 0f;
            var source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.FabriqueDesSorties = (rang, audio) => new SortieMuette();
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            source.TempsDsp = horloge.Depart + INSTANT_DU_MORCEAU_DES_SALLES_S;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            if (!boss.CercleOuvert) throw new InvalidOperationException("le cercle du boss n'est pas ouvert : le héros ne peut pas l'engager");

            // Le héros entre dans le cercle du boss : le combat s'engage. Il revient ensuite à sa place, face au boss, qui reste
            // à son arrivée : le temps du jeu est arrêté.
            var cercle = boss.cercle.position;
            heros.Placer(new Vector3(cercle.x, hauteurDuHeros, cercle.z));
            Physics.SyncTransforms();
            for (int i = 0; i < IMAGES_POUR_ENTRER && !boss.Engage; i++)
                yield return null;
            if (!boss.Engage) throw new InvalidOperationException("le héros dans le cercle du boss ne l'engage pas");
            if (horloge.ReglagesEnSections != boss.morceau) throw new InvalidOperationException("le morceau du boss ne remplace pas celui des salles");
            var arrivee = boss.arrivee.position;
            heros.Placer(new Vector3(arrivee.x, hauteurDuHeros, arrivee.z - DISTANCE_DU_HEROS_AU_BOSS_M));
            Physics.SyncTransforms();
            source.TempsDsp = horloge.Depart;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            // L'horloge avance par pas d'une part de temps, une image chacun, jusqu'à ce que le boss pose la zone de son
            // premier coup ; puis elle se pose à 90 % de son annonce.
            double pas = 60.0 / horloge.Horloge.Carte.Tempo / PAS_PAR_TEMPS;
            double instant = 0;
            ZoneDuBoss zone = null;
            for (int n = 0; zone == null; n++)
            {
                if (n > PAS_MAX) throw new InvalidOperationException("le boss ne pose aucune zone en " + PAS_MAX + " pas");
                instant += pas;
                source.TempsDsp = horloge.Depart + instant;
                yield return null;
                SoignerLeHeros(heros, instant);
                foreach (var z in boss.Zones)
                    if (zone == null && z != null && z.Visible && !z.Frappee) zone = z;
            }
            var attaque = zone.Attaque;
            double voulu = attaque.InstantDuDebut + (attaque.InstantDeLaFrappe - attaque.InstantDuDebut) * ANNONCE_DU_BOSS;
            if (voulu < instant) throw new InvalidOperationException("la zone « " + zone.Nom + " » est déjà passée à 90 % de son annonce");
            while (instant < voulu)
            {
                instant = Math.Min(voulu, instant + pas);
                source.TempsDsp = horloge.Depart + instant;
                yield return null;
                SoignerLeHeros(heros, instant);
            }
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            var corps = boss.Corps;
            if (corps == null) throw new InvalidOperationException("le boss n'a pas de corps");
            var gestes = corps.GetComponent<GestesDuBoss>();
            if (gestes == null) throw new InvalidOperationException("le boss n'a pas ses gestes");
            CadrerLeCorps(camera, corps.transform, gestes.Habit);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            SoignerLeHeros(heros, instant);

            if (!boss.Zones.Contains(zone)) throw new InvalidOperationException("la zone « " + zone.Nom + " » a disparu avant la photo");
            if (zone.Frappee || boss.CoupsResolus != 0) throw new InvalidOperationException("le coup du boss a frappé pendant la pose");
            if (Mathf.Abs(gestes.Part - ANNONCE_DU_BOSS) > TOLERANCE_DE_LA_PART)
                throw new InvalidOperationException("le boss n'est pas à 90 % de son annonce : sa part est " + gestes.Part);
            if (!(gestes.Ecart > ECART_MINIMAL_M))
                throw new InvalidOperationException("la pose du boss ne déplace pas son habit : écart " + gestes.Ecart + " m");
            VerifierQueLeCorpsSeVoit(camera, "le boss", Enveloppe(gestes.Habit));
        }

        // Le boss ne frappe pas pendant que le scénario mène l'horloge : le héros a toute sa vie à chaque pas.
        static void SoignerLeHeros(ControleDuHeros heros, double instant)
        {
            if (heros.Tombe) throw new InvalidOperationException("le héros est tombé pendant que le scénario menait l'horloge, à l'instant " + instant + " s");
            heros.Soigner();
        }

        // ----- la caméra -----

        // L'enveloppe de l'habit tel qu'il est posé : la boîte de toutes ses formes.
        internal static Bounds Enveloppe(HabitDuCorps habit)
        {
            Bounds? boite = null;
            foreach (var partie in habit.Parties())
                foreach (var rendu in partie.GetComponentsInChildren<Renderer>())
                {
                    if (!rendu.enabled) continue;
                    if (boite == null) boite = rendu.bounds;
                    else
                    {
                        var plus = boite.Value;
                        plus.Encapsulate(rendu.bounds);
                        boite = plus;
                    }
                }
            if (boite == null) throw new InvalidOperationException("l'habit n'a aucune forme qui se voie : rien à photographier");
            return boite.Value;
        }

        // L'enveloppe des rendus du corps à squelette que le héros a posé : la boîte de tous ceux qui sont allumés.
        internal static Bounds Enveloppe(GameObject corps)
        {
            Bounds? boite = null;
            foreach (var rendu in corps.GetComponentsInChildren<Renderer>())
            {
                if (!rendu.enabled) continue;
                if (boite == null) boite = rendu.bounds;
                else
                {
                    var plus = boite.Value;
                    plus.Encapsulate(rendu.bounds);
                    boite = plus;
                }
            }
            if (boite == null) throw new InvalidOperationException("le corps " + corps.name + " n'a aucun rendu allumé : rien à photographier");
            return boite.Value;
        }

        // L'enveloppe d'un ennemi tel qu'il est posé : celle de son corps à squelette quand il le mène (ses rendus suivent la
        // pose), celle de son habit sinon.
        internal static Bounds EnveloppeDeLEnnemi(GestesDeLEnnemi gestes)
        {
            if (!gestes.MeneUnSquelette) return Enveloppe(gestes.Habit);
            var corps = gestes.CorpsPose;
            if (corps == null) throw new InvalidOperationException("l'ennemi mène son squelette, mais son corps n'est pas posé");
            foreach (var peau in corps.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                peau.updateWhenOffscreen = true;
            return Enveloppe(corps);
        }

        // Le corps à squelette que le héros a posé, dont les rendus suivent la pose à chaque image : leurs bornes ne gardent
        // pas celles d'un corps debout quand il se couche, et l'enveloppe lue ici est celle de la pose.
        internal static GameObject CorpsDuSquelette(GestesDuHeros gestes)
        {
            var corps = gestes.CorpsPose;
            if (corps == null) throw new InvalidOperationException("le héros mène son squelette, mais son corps n'est pas posé");
            foreach (var peau in corps.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                peau.updateWhenOffscreen = true;
            return corps;
        }

        // Cadre le héros : l'enveloppe de son corps à squelette quand il le mène, celle de son habit sinon.
        static void CadrerLeHeros(Camera camera, ControleDuHeros controle)
        {
            var gestes = controle.Gestes;
            if (gestes.MeneUnSquelette) CadrerLeCorps(camera, controle.transform, Enveloppe(CorpsDuSquelette(gestes)));
            else CadrerLeCorps(camera, controle.transform, gestes.Habit);
        }

        internal static void CadrerLeCorps(Camera camera, Transform racine, HabitDuCorps habit) =>
            CadrerLeCorps(camera, racine, Enveloppe(habit));

        // La caméra se place de trois quarts : à `azimut` degrés du regard du corps (`AZIMUT_DEG` par défaut), du côté du sol
        // que la caméra du jeu voit (le sud), `TANGAGE_DEG` au-dessus de l'enveloppe. Elle part d'une distance où la sphère
        // qui contient l'enveloppe tient dans l'image, puis s'approche jusqu'à ce que les coins de l'enveloppe laissent
        // `MARGE_DU_CADRAGE` de l'image autour d'eux : le corps y tient en entier, quelle que soit sa pose, et le plus gros
        // possible.
        internal static void CadrerLeCorps(Camera camera, Transform racine, Bounds enveloppe, float azimut = AZIMUT_DEG)
        {
            if (camera.orthographic) throw new InvalidOperationException("la caméra est orthographique : le cadrage attend une perspective");
            var regard = Vector3.ProjectOnPlane(racine.forward, Vector3.up);
            if (regard.sqrMagnitude < 1e-6f) throw new InvalidOperationException("le corps " + racine.name + " regarde le ciel : pas de côté à choisir");
            regard.Normalize();
            var aDroite = Quaternion.AngleAxis(azimut, Vector3.up) * regard;
            var aGauche = Quaternion.AngleAxis(-azimut, Vector3.up) * regard;
            bool droite = aDroite.z < aGauche.z - 1e-4f || (Mathf.Abs(aDroite.z - aGauche.z) <= 1e-4f && aDroite.x > aGauche.x);
            var versLaCamera = droite ? aDroite : aGauche;
            float tangage = TANGAGE_DEG * Mathf.Deg2Rad;
            var direction = (versLaCamera * Mathf.Cos(tangage) + Vector3.up * Mathf.Sin(tangage)).normalized;
            float distance = enveloppe.extents.magnitude / Mathf.Sin(camera.fieldOfView * Mathf.Deg2Rad / 2) * 1.1f;
            camera.transform.rotation = Quaternion.LookRotation(-direction, Vector3.up);
            for (int tour = 0; tour < TOURS_DE_CADRAGE; tour++)
            {
                camera.transform.position = enveloppe.center + direction * distance;
                float rapport = 0;
                foreach (var coin in Coins(enveloppe))
                {
                    var e = Ecran(camera, coin);
                    rapport = Mathf.Max(rapport, Mathf.Abs(e.x - 0.5f) / (0.5f - MARGE_DU_CADRAGE), Mathf.Abs(e.y - 0.5f) / (0.5f - MARGE_DU_CADRAGE));
                }
                if (!(rapport > 0)) throw new InvalidOperationException("l'enveloppe de l'habit est réduite à un point : rien à cadrer");
                distance *= rapport;
            }
            camera.transform.position = enveloppe.center + direction * distance;
        }

        internal static IEnumerable<Vector3> Coins(Bounds boite)
        {
            for (int i = 0; i < 8; i++)
                yield return boite.center + Vector3.Scale(boite.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
        }

        // Le point d'écran de `point` pour la caméra, sur l'écran de la capture : x et y en parts de la largeur et de la hauteur
        // depuis le coin bas gauche. Un point derrière la caméra est une erreur.
        internal static Vector2 Ecran(Camera camera, Vector3 point)
        {
            var projection = Matrix4x4.Perspective(camera.fieldOfView, (float)Capture.LARGEUR / Capture.HAUTEUR, camera.nearClipPlane, camera.farClipPlane);
            var clip = projection * camera.worldToCameraMatrix * new Vector4(point.x, point.y, point.z, 1);
            if (!(clip.w > 0)) throw new InvalidOperationException("le point " + point + " est derrière la caméra");
            return new Vector2((clip.x / clip.w + 1) / 2, (clip.y / clip.w + 1) / 2);
        }

        // Les huit coins de l'enveloppe de l'habit sont dans l'image, hors des marges.
        internal static void VerifierQueLeCorpsSeVoit(Camera camera, string quoi, Bounds enveloppe)
        {
            foreach (var coin in Coins(enveloppe))
            {
                var e = Ecran(camera, coin);
                if (e.x < MARGE_DES_COTES || e.x > 1 - MARGE_DES_COTES || e.y < MARGE_DU_BAS || e.y > 1 - MARGE_DU_HAUT)
                    throw new InvalidOperationException(quoi + " sort du cadre : un coin de son enveloppe est en (" + e.x.ToString("0.00") + ", " + e.y.ToString("0.00") + ") de l'image");
            }
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
