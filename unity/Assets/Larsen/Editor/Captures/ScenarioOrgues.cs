using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Les Orgues, le second lieu (groupe « orgues » : `-larsenScenario orgues`), cinq photos dans l'ordre de leur nom ; ce
    // que l'une laisse dans la scène, la suivante le reprend. La run passe aux Orgues (`ControleDeLaRun.ChangerDeLieu`) :
    // le morceau des Orgues joue, et l'ambiance de l'arène prend leurs réglages (`AmbianceDesOrgues.asset`), posés tout de
    // suite. Les ennemis sont fabriqués par le catalogue du jeu.
    //   - « 1-lumiere-creux », « 2-lumiere-sommet », « 3-halte » : les trois premières photos de l'ambiance (« ScenarioAmbiance »),
    //     rejouées aux Orgues : la salle au creux du battement, puis au premier temps d'une mesure, avec le témoin de la zone
    //     du danger, puis la halte. Chacune échoue si la run n'est pas aux Orgues, si leur morceau ne joue pas, si
    //     l'ambiance n'est pas la leur, ou si la lumière n'a pas la couleur des Orgues pour son lieu. Comme celles de
    //     l'ambiance, elles échouent aussi si la neige ne montre aucun flocon ou si le témoin ne porte pas la matière du
    //     danger : la neige et le témoin sont les mêmes sous la lumière des Orgues.
    //   - « 4-cinq-silhouettes » : la relance rend la salle ; le contact, le tireur et le lourd en rang au fond, qui attendent ;
    //     devant eux, le héros, le rôdeur à sa gauche et le mortier à sa droite, posé à sa portée. Le rôdeur et le mortier
    //     sont pris au même instant à mi-annonce : leurs zones sont à moitié remplies, et le héros est dans les deux.
    //   - « 5-disque-du-mortier » : le mortier seul, toujours à mi-annonce : son disque est posé à son avancée, loin devant
    //     lui, et le héros est dedans.
    // Chaque photo échoue si une zone ne se voit pas ou n'est pas à moitié, si le disque du mortier n'est pas à son avancée,
    // ou si un sujet sort de l'image. L'horloge audio est figée (« 1-salle-creux ») et le temps du jeu arrêté : aucun coup ne
    // frappe pendant la pose.
    static class ScenarioOrgues
    {
        internal const string CHEMIN_DE_L_AMBIANCE = "Assets/Larsen/Ambiance/AmbianceDesOrgues.asset";
        const string LIEU = "orgues";
        internal const string RODEUR = "rodeur";
        internal const string MORTIER = "mortier";
        static readonly string[] RANG = { "contact", "tireur", "lourd" };
        internal const int IMAGES_DE_POSE = 6;
        // Les temps laissés devant l'instant en cours avant que le mortier décide : le temps de poser les ennemis.
        internal const int TEMPS_D_AVANCE = 2;
        // Le mortier se pose à cette part de sa portée de déclenchement, le rôdeur aussi : ils décident sans approcher.
        internal const float PART_DE_LA_PORTEE = 0.95f;
        internal const float PART_DE_LA_PORTEE_DU_RODEUR = 0.8f;
        // Le rang du fond : sa distance au héros, vers le nord, et l'écart entre deux ennemis ; assez loin pour qu'aucun ne
        // s'éveille.
        const float FOND_DU_RANG_M = 6f;
        const float ECART_DU_RANG_M = 3.5f;
        const float DECALAGE_DU_RANG_M = 0.5f;
        // La vue : inclinée de trois quarts, tournée vers le nord, reculée jusqu'à ce que tout se voie à droite du panneau
        // des commandes.
        const float INCLINAISON = 50f;
        const float DISTANCE_MIN_M = 14f;
        const float DISTANCE_MAX_M = 46f;
        const float PAS_DE_DISTANCE_M = 1f;
        const float GAUCHE_LIBRE = 0.3f;
        const float TOLERANCE = 0.01f;
        const float TOLERANCE_DE_LA_COULEUR = 1e-3f;

        internal static ReglagesDeLAmbiance orgues;
        static readonly List<ControleDeLEnnemi> fabriques = new List<ControleDeLEnnemi>();
        static ControleDeLEnnemi mortier;
        static ControleDeLEnnemi rodeur;

        // ----- les scénarios -----

        [ScenarioDeCapture("orgues", "1-lumiere-creux")]
        static IEnumerator LumiereAuCreux(Camera camera)
        {
            var s = ScenarioAmbiance.Retrouver();
            orgues = AssetDatabase.LoadAssetAtPath<ReglagesDeLAmbiance>(CHEMIN_DE_L_AMBIANCE);
            if (orgues == null) throw new InvalidOperationException("l'ambiance des Orgues n'est pas à " + CHEMIN_DE_L_AMBIANCE);
            var fautes = orgues.Fautes();
            if (fautes.Count > 0) throw new InvalidOperationException("l'ambiance des Orgues est incomplète : " + string.Join(" ; ", fautes));
            if (s.ambiance.reglages == orgues) throw new InvalidOperationException("la scène porte déjà l'ambiance des Orgues : elle devait partir de celle de la fonderie");
            // Les Orgues sont gelées hors du build : le fichier de run complet est repris, puis les Orgues choisies par la run,
            // comme la borne le fait : leur morceau et leur ambiance, posée tout de suite.
            FichiersComplets.Reprendre();
            if (!s.run.ChangerDeLieu() || s.run.Lieu != LIEU) throw new InvalidOperationException("la run ne passe pas aux Orgues : elle est au lieu « " + s.run.Lieu + " »");
            s.ambiance.Remettre();
            var pas = ScenarioAmbiance.SalleAuCreux(camera);
            while (pas.MoveNext()) yield return pas.Current;
            VerifierLesOrgues(s, AmbianceDeLArene.Lieu.Salle);
        }

        [ScenarioDeCapture("orgues", "2-lumiere-sommet")]
        static IEnumerator LumiereAuSommet(Camera camera)
        {
            var s = ScenarioAmbiance.Retrouver();
            VerifierLesOrgues(s, AmbianceDeLArene.Lieu.Salle);
            var pas = ScenarioAmbiance.SalleAuSommet(camera);
            while (pas.MoveNext()) yield return pas.Current;
            VerifierLesOrgues(s, AmbianceDeLArene.Lieu.Salle);
            if (!(s.ambiance.Battement > 0f)) throw new InvalidOperationException("le battement est nul au sommet : la lumière des Orgues ne bat pas");
        }

        [ScenarioDeCapture("orgues", "3-halte")]
        static IEnumerator Halte(Camera camera)
        {
            var s = ScenarioAmbiance.Retrouver();
            VerifierLesOrgues(s, AmbianceDeLArene.Lieu.Salle);
            var pas = ScenarioAmbiance.Halte(camera);
            while (pas.MoveNext()) yield return pas.Current;
            VerifierLesOrgues(s, AmbianceDeLArene.Lieu.Halte);
        }

        [ScenarioDeCapture("orgues", "4-cinq-silhouettes")]
        static IEnumerator CinqSilhouettes(Camera camera)
        {
            var s = ScenarioAmbiance.Retrouver();
            if (orgues == null || !s.run.EnHalte) throw new InvalidOperationException("« 3-halte » n'a pas laissé la run à la halte sous la lumière des Orgues : « 4-cinq-silhouettes » se joue après lui");
            ScenarioEnnemi.MettreLEnnemiDeCote();

            // La relance rend la salle, et sa lumière des Orgues tout de suite ; le témoin des photos d'avant part.
            s.relance.Relancer();
            if (s.run.Partie) throw new InvalidOperationException("la relance ne clôt pas la run");
            var temoin = GameObject.Find("Zone du danger témoin de l'ambiance");
            if (temoin != null) Object.Destroy(temoin);
            var mannequin = Object.FindFirstObjectByType<Mannequin>();
            if (mannequin != null) mannequin.gameObject.SetActive(false);
            foreach (var image in ScenarioAmbiance.Attendre(IMAGES_DE_POSE)) yield return null;
            VerifierLesOrgues(s, AmbianceDeLArene.Lieu.Salle);

            var catalogue = s.salle.catalogue;
            var fautes = catalogue.Fautes();
            if (fautes.Count > 0) throw new InvalidOperationException("le catalogue des ennemis est incomplet :\n" + string.Join("\n", fautes));
            var ici = s.heros.transform.position;
            var auSol = new Vector3(ici.x, 0, ici.z);

            // Le rang du fond : il attend, le héros trop loin pour l'éveiller.
            for (int i = 0; i < RANG.Length; i++)
            {
                var place = auSol + Vector3.forward * FOND_DU_RANG_M + Vector3.right * ((i - (RANG.Length - 1) / 2f) * ECART_DU_RANG_M + DECALAGE_DU_RANG_M);
                if (Vector3.Distance(place, auSol) <= catalogue.Trouver(RANG[i]).porteeDEveil) throw new InvalidOperationException("le " + RANG[i] + " du rang est à portée d'éveil du héros");
                fabriques.Add(catalogue.Fabriquer(RANG[i], place, s.heros, s.horloge, Vector3.back));
            }

            // Le mortier, à droite du héros, décide le premier ; son attaque frappe sur un temps de son motif.
            var reglagesDuMortier = catalogue.Trouver(MORTIER);
            mortier = catalogue.Fabriquer(MORTIER, auSol + Vector3.right * (reglagesDuMortier.porteeDeDeclenchement * PART_DE_LA_PORTEE), s.heros, s.horloge, Vector3.left);
            fabriques.Add(mortier);
            mortier.Automate.Eveiller();
            Physics.SyncTransforms();
            double duree = ScenarioAmbiance.DureeDUnTemps(s);
            long temps = (long)Math.Floor(ScenarioAmbiance.Instant(s) / duree) + TEMPS_D_AVANCE;
            ScenarioAmbiance.PoserALInstant(s, (temps + 0.5) * duree);
            foreach (var image in ScenarioAmbiance.Attendre(2)) yield return null;
            var duMortier = AttaqueAnnoncee(mortier);

            // Le rôdeur, à gauche, décide un temps après le début de l'annonce du mortier : son annonce d'un temps tombe
            // alors au milieu de celle du mortier, et les deux sont à moitié au même instant.
            ScenarioAmbiance.PoserALInstant(s, (duMortier.Debut + 0.5) * duree);
            var reglagesDuRodeur = catalogue.Trouver(RODEUR);
            rodeur = catalogue.Fabriquer(RODEUR, auSol + Vector3.left * (reglagesDuRodeur.porteeDeDeclenchement * PART_DE_LA_PORTEE_DU_RODEUR), s.heros, s.horloge, Vector3.right);
            fabriques.Add(rodeur);
            rodeur.Automate.Eveiller();
            Physics.SyncTransforms();
            foreach (var image in ScenarioAmbiance.Attendre(2)) yield return null;
            var duRodeur = AttaqueAnnoncee(rodeur);
            double milieu = (duMortier.Debut + duMortier.Frappe) / 2.0;
            if (Math.Abs((duRodeur.Debut + duRodeur.Frappe) / 2.0 - milieu) > 1e-9)
                throw new InvalidOperationException("les annonces du rôdeur (" + duRodeur.Debut + " → " + duRodeur.Frappe + ") et du mortier (" + duMortier.Debut + " → " + duMortier.Frappe + ") n'ont pas le même milieu");

            ScenarioAmbiance.PoserALInstant(s, milieu * duree);
            var points = PointsDuRang().Concat(PointsDuHeros(s)).Concat(PointsDeLAnnonce(mortier)).Concat(PointsDeLAnnonce(rodeur)).ToList();
            Cadrer(camera, points);
            foreach (var image in ScenarioAmbiance.Attendre(IMAGES_DE_POSE)) yield return null;

            VerifierLesOrgues(s, AmbianceDeLArene.Lieu.Salle);
            if (fabriques.Count != RANG.Length + 2) throw new InvalidOperationException("la photo n'a pas ses cinq ennemis");
            foreach (var ennemi in fabriques.Take(RANG.Length))
            {
                if (ennemi.Eveille) throw new InvalidOperationException("le " + ennemi.reglages.type + " du rang s'est éveillé");
                VerifierLaSilhouette(ennemi);
            }
            VerifierLaSilhouette(rodeur);
            VerifierLaSilhouette(mortier);
            VerifierLAnnonce(s, rodeur, catalogue);
            VerifierLAnnonce(s, mortier, catalogue);
            VerifierLeDisqueDuMortier(s);
            foreach (var (quoi, point) in points) ScenarioAmbiance.VerifierQueCelaSeVoit(camera, quoi, point);
        }

        [ScenarioDeCapture("orgues", "5-disque-du-mortier")]
        static IEnumerator DisqueDuMortier(Camera camera)
        {
            var s = ScenarioAmbiance.Retrouver();
            if (mortier == null || mortier.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("« 4-cinq-silhouettes » n'a pas laissé le mortier à mi-annonce : « 5-disque-du-mortier » se joue après lui");

            // Les autres ennemis partent ; l'horloge ne bouge pas : le mortier reste à mi-annonce.
            foreach (var ennemi in fabriques)
                if (ennemi != null && ennemi != mortier) Object.Destroy(ennemi.gameObject);
            fabriques.RemoveAll(e => e != mortier);
            rodeur = null;
            var points = PointsDuHeros(s).Concat(PointsDeLAnnonce(mortier)).ToList();
            Cadrer(camera, points);
            foreach (var image in ScenarioAmbiance.Attendre(IMAGES_DE_POSE)) yield return null;

            VerifierLesOrgues(s, AmbianceDeLArene.Lieu.Salle);
            if (Object.FindObjectsByType<ControleDeLEnnemi>(FindObjectsSortMode.None).Length != 1) throw new InvalidOperationException("le mortier n'est pas seul dans l'arène");
            VerifierLaSilhouette(mortier);
            VerifierLAnnonce(s, mortier, s.salle.catalogue);
            VerifierLeDisqueDuMortier(s);
            foreach (var (quoi, point) in points) ScenarioAmbiance.VerifierQueCelaSeVoit(camera, quoi, point);
        }

        // ----- ce que les photos vérifient -----

        // L'ambiance lue est celle des Orgues, dans le lieu attendu, son fondu fini : la lumière a la couleur de ce lieu.
        internal static void VerifierLesOrgues(ScenarioAmbiance.Scene s, AmbianceDeLArene.Lieu lieu)
        {
            if (orgues == null || s.ambiance.reglages != orgues) throw new InvalidOperationException("l'ambiance lue n'est pas celle des Orgues");
            if (s.run.Lieu != LIEU) throw new InvalidOperationException("la run n'est pas aux Orgues : elle est au lieu « " + s.run.Lieu + " »");
            var morceau = s.run.PlaceDuLieu != null ? s.run.PlaceDuLieu.morceau : null;
            if (morceau == null || s.horloge.ReglagesEnSections != morceau) throw new InvalidOperationException("le morceau qui joue n'est pas celui des Orgues");
            if (s.ambiance.LieuEnCours != lieu) throw new InvalidOperationException("l'ambiance est celle du lieu « " + s.ambiance.LieuEnCours + " » au lieu de « " + lieu + " »");
            if (s.ambiance.PartDuFondu != 1f) throw new InvalidOperationException("le fondu vers la lumière des Orgues n'est pas fini : " + s.ambiance.PartDuFondu);
            var attendue = (lieu == AmbianceDeLArene.Lieu.Halte ? orgues.halte : orgues.salle).couleurDeLaLumiere;
            var vue = s.ambiance.lumiere.color;
            if (Mathf.Abs(vue.r - attendue.r) > TOLERANCE_DE_LA_COULEUR || Mathf.Abs(vue.g - attendue.g) > TOLERANCE_DE_LA_COULEUR || Mathf.Abs(vue.b - attendue.b) > TOLERANCE_DE_LA_COULEUR)
                throw new InvalidOperationException("la lumière est " + vue + " au lieu de la lumière des Orgues " + attendue + " pour le lieu « " + lieu + " »");
        }

        // L'ennemi annonce son coup, sur un temps de son motif ; rend son attaque.
        internal static AttaqueDeLEnnemi AttaqueAnnoncee(ControleDeLEnnemi ennemi)
        {
            if (ennemi.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("le " + ennemi.reglages.type + " n'annonce pas son coup : " + ennemi.Automate.Etat);
            var attaque = ennemi.Automate.Attaque;
            var r = ennemi.reglages;
            if (!MotifDeLEnnemi.Contient(attaque.Frappe, r.periodeDuMotif, r.tempsDuMotif)) throw new InvalidOperationException("le " + r.type + " frappe au temps " + attaque.Frappe + ", hors de son motif");
            if (attaque.Frappe - attaque.Debut != r.tempsDAnnonce) throw new InvalidOperationException("l'annonce du " + r.type + " ne dure pas ses " + r.tempsDAnnonce + " temps");
            return attaque;
        }

        // La zone de l'ennemi se voit, à la couleur du danger, remplie à moitié ; le héros est dedans ; aucun coup n'a frappé.
        internal static void VerifierLAnnonce(ScenarioAmbiance.Scene s, ControleDeLEnnemi ennemi, CatalogueDesEnnemis catalogue)
        {
            var r = ennemi.reglages;
            var attaque = AttaqueAnnoncee(ennemi);
            var zone = ennemi.Zone;
            if (zone == null || !zone.Visible) throw new InvalidOperationException("la zone du " + r.type + " ne se voit pas pendant son annonce");
            if (zone.RenduDuContour.sharedMaterial != catalogue.matiereDuDanger) throw new InvalidOperationException("la zone du " + r.type + " n'a pas la couleur du danger");
            if (Mathf.Abs(zone.RayonDuRemplissage - r.rayonDeLaZone / 2f) > TOLERANCE) throw new InvalidOperationException("la zone du " + r.type + " n'est pas à moitié remplie : " + zone.RayonDuRemplissage + " m sur " + r.rayonDeLaZone);
            var ici = s.heros.transform.position;
            if (!attaque.Touche(new Vector2(ici.x, ici.z), s.heros.Corps.radius)) throw new InvalidOperationException("le héros n'est pas dans la zone du " + r.type);
            if (ennemi.CoupsResolus != 0) throw new InvalidOperationException("le coup du " + r.type + " a frappé pendant la pose");
        }

        // Le disque du mortier est posé à son avancée, vers le héros, et loin devant lui : il ne touche pas son corps.
        static void VerifierLeDisqueDuMortier(ScenarioAmbiance.Scene s)
        {
            var r = mortier.reglages;
            var attaque = mortier.Automate.Attaque;
            var lui = new Vector2(mortier.transform.position.x, mortier.transform.position.z);
            float avancee = Vector2.Distance(attaque.Centre, lui);
            if (Mathf.Abs(avancee - r.avanceeDeLaZone) > TOLERANCE) throw new InvalidOperationException("le disque du mortier est à " + avancee + " m de lui au lieu de son avancée, " + r.avanceeDeLaZone + " m");
            if (!(avancee > r.rayonDeLaZone + r.rayonDuCorps)) throw new InvalidOperationException("le disque du mortier touche son corps : on ne serait pas à l'abri collé à lui");
            var ici = s.heros.transform.position;
            var versLeHeros = new Vector2(ici.x, ici.z) - lui;
            if (Vector2.Angle(attaque.Centre - lui, versLeHeros) > 1f) throw new InvalidOperationException("le disque du mortier n'est pas posé vers le héros");
        }

        // La silhouette a toutes ses formes, ou le modèle du Studio.
        internal static void VerifierLaSilhouette(ControleDeLEnnemi ennemi)
        {
            bool modeleStudio = ennemi.transform.Find(HabilleurStudio.NOM_MODELE) != null;
            int rendusActifs = ennemi.GetComponentsInChildren<Renderer>().Length;
            if (modeleStudio ? rendusActifs == 0 : rendusActifs != ennemi.reglages.silhouette.Length)
                throw new InvalidOperationException("la silhouette du " + ennemi.reglages.type + " n'a pas toutes ses formes");
        }

        // ----- la vue -----

        static IEnumerable<(string quoi, Vector3 point)> PointsDuRang()
        {
            foreach (var ennemi in fabriques.Take(RANG.Length))
            {
                var r = ennemi.reglages;
                var bas = ennemi.transform.position - Vector3.up * (r.hauteurDuCorps / 2);
                yield return ("le pied du " + r.type, bas);
                yield return ("la tête du " + r.type, bas + Vector3.up * r.hauteurDuCorps);
            }
        }

        internal static IEnumerable<(string quoi, Vector3 point)> PointsDuHeros(ScenarioAmbiance.Scene s) =>
            ScenarioBoss.PointsDUnCorps(s.heros.transform, s.heros.Corps).Select(p => ("le héros", p));

        // L'ennemi, debout, et les quatre bords de sa zone au sol.
        internal static IEnumerable<(string quoi, Vector3 point)> PointsDeLAnnonce(ControleDeLEnnemi ennemi)
        {
            var r = ennemi.reglages;
            var bas = ennemi.transform.position - Vector3.up * (r.hauteurDuCorps / 2);
            yield return ("le pied du " + r.type, bas);
            yield return ("la tête du " + r.type, bas + Vector3.up * r.hauteurDuCorps);
            var centre = ennemi.Automate.Attaque.Centre;
            var auSol = new Vector3(centre.x, bas.y, centre.y);
            foreach (var cote in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                yield return ("le bord de la zone du " + r.type, auSol + cote * r.rayonDeLaZone);
        }

        // La caméra, inclinée de trois quarts vers le nord, vise le milieu des points et recule, depuis `distanceMin`, jusqu'à ce
        // que chacun se voie, à droite du panneau des commandes.
        internal static void Cadrer(Camera camera, List<(string quoi, Vector3 point)> points, float distanceMin = DISTANCE_MIN_M)
        {
            if (points.Count == 0) throw new InvalidOperationException("rien à cadrer");
            var min = points[0].point;
            var max = points[0].point;
            foreach (var (_, p) in points)
            {
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            var regard = Quaternion.Euler(INCLINAISON, 0f, 0f);
            for (float distance = distanceMin; distance <= DISTANCE_MAX_M; distance += PAS_DE_DISTANCE_M)
            {
                // La cible est décalée vers la gauche : les sujets passent à droite du panneau.
                var cible = (min + max) / 2f + Vector3.left * (distance * GAUCHE_LIBRE / 2f);
                camera.transform.SetPositionAndRotation(cible + regard * new Vector3(0f, 0f, -distance), regard);
                if (points.All(p => ScenarioAmbiance.SeVoit(camera, p.point) && ScenarioAmbiance.Ecran(camera, p.point).x > GAUCHE_LIBRE)) return;
            }
            throw new InvalidOperationException("aucune distance de " + distanceMin + " à " + DISTANCE_MAX_M + " m ne montre tous les sujets à droite du panneau");
        }
    }
}
