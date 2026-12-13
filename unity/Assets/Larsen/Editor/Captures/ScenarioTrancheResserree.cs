using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Larsen.Coeur;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // La tranche resserrée : un lieu, un boss, une arme (groupe « tranche-resserree » : `-larsenScenario tranche-resserree`),
    // deux photos dans l'ordre de leur nom ; ce que la première laisse dans la scène, la seconde le reprend. La scène, la run,
    // la borne, les pierres, la carte, le seuil et les effets sont ceux du jeu, sur les fichiers du jeu. Le fichier du joueur
    // vit dans un dossier temporaire neuf, jamais celui de la machine : il compte une victoire (les pierres des contraintes se
    // dressent) et le répertoire de départ du butin ; la dernière photo le supprime, comme tout échec.
    //   - « a-depart » : la salle de départ autour du héros, à sa place : le mannequin, le cercle de départ, le cercle du boss
    //     et les quatre pierres. Elle échoue si le fichier de run a plus d'un lieu, si la borne des lieux se dresse ou veut se
    //     dresser, ou si la carte du butin dit « changer de lieu », le héros posé là où la borne se tiendrait.
    //   - « b-seuil-arme » : la run part du cercle ; ses salles sont nettoyées, et le héros prend une porte « arme » dès qu'on
    //     lui en propose une. La salle derrière elle nettoyée, l'arme tombe sur le seuil ; le héros l'équipe, puis frappe vers
    //     la salle, et la photo le prend au milieu du coup, vu par la caméra du jeu. Elle échoue si l'arme porte un genre, si
    //     l'attaque n'a pas les sept chiffres de `ReglagesDuHeros.asset`, ou si la trace n'a pas la portée et le demi-angle du
    //     réglage : l'éventail court, quelle que soit l'arme.
    // L'horloge audio est figée sur une sortie muette et le temps du jeu arrêté : rien ne dépend de la cadence de la capture.
    static class ScenarioTrancheResserree
    {
        const string ARME = "arme";
        const string CHANGER_DE_LIEU = "changer de lieu";
        const int PIERRES = 4;
        const int IMAGES_DE_POSE = 10;
        // Le héros entre dans le cercle à cette part de temps après le temps en cours : au milieu d'un temps.
        const double PART_DE_L_ENTREE = 0.5;
        // Le héros s'approche du seuil jusqu'à cette part du rayon du butin, de côté : il ne cache pas l'objet.
        const float PART_DU_RAYON = 0.6f;
        // Le pas que le scénario donne à l'automate du héros, le temps du jeu figé, et le plus de pas qu'une avance attend.
        const float PAS_DU_HEROS_S = 1f / 240f;
        const int PAS_MAX = 2000;
        const float TOLERANCE_M = 1e-3f;
        const float TOLERANCE_DE_L_ANGLE = 0.5f;

        // Le dossier temporaire du fichier du joueur et son chemin ; nuls avant « a-depart » et après « b-seuil-arme ».
        static string dossier;
        static string chemin;
        // L'écart de la caméra du jeu au héros et sa rotation, au départ de la scène : la seconde photo est prise par elle.
        static Vector3 ecartDeJeu;
        static Quaternion regardDuJeu;

        [ScenarioDeCapture("tranche-resserree", "a-depart")]
        static IEnumerator Depart(Camera camera)
        {
            bool fini = false;
            try
            {
                ScenarioEnnemi.MettreLEnnemiDeCote();
                var s = ScenarioAmbiance.Retrouver();
                var borne = Retrouver<BorneDesLieux>();
                var pierres = Retrouver<PierresDesContraintes>();
                var carte = Retrouver<CarteDuButin>();
                var mannequin = Retrouver<Mannequin>();
                if (borne.run != s.run || pierres.run != s.run || carte.borne != borne || carte.pierres != pierres)
                    throw new InvalidOperationException("la borne, les pierres ou la carte ne suivent pas la run de la scène");
                if (!s.run.Preparer()) throw new InvalidOperationException("la run ne peut pas se jouer : " + s.run.Refus);
                if (!s.boss.Preparer()) throw new InvalidOperationException("le boss ne peut pas se jouer : " + s.boss.Refus);
                if (s.run.Partie || s.boss.Engage || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la scène n'est pas au départ : « a-depart » se joue avant toute entrée");
                if (s.run.Plan.Lieux.Count != 1) throw new InvalidOperationException("le fichier de run du jeu a " + s.run.Plan.Lieux.Count + " lieux au lieu d'un : " + string.Join(", ", s.run.Plan.Lieux.Select(l => l.Nom)));

                // Le fichier du joueur : une victoire et le répertoire de départ, rien de pris ni de gardé.
                dossier = Path.Combine(Path.GetTempPath(), "larsen-tranche-" + Guid.NewGuid().ToString("N"));
                chemin = Path.Combine(dossier, FichierDuJoueur.NOM_DU_FICHIER);
                if (File.Exists(chemin)) throw new InvalidOperationException("le fichier du joueur existe déjà : " + chemin);
                var butin = s.run.equipement.Butin;
                if (butin == null) throw new InvalidOperationException("la run n'a pas de butin : " + s.run.equipement.Refus);
                Directory.CreateDirectory(dossier);
                File.WriteAllText(chemin, new EtatDuJoueur(butin, butin.Depart, new Objet[0], 1, new string[0]).Ecrire(), new UTF8Encoding(false));
                s.run.UtiliserLeFichierDuJoueur(chemin);
                if (!s.run.FichierDuJoueurLu || s.run.EtatDuJoueur == null || s.run.EtatDuJoueur.Victoires != 1)
                    throw new InvalidOperationException("le fichier du joueur n'est pas lu avec sa victoire : " + chemin);

                ScenarioAmbiance.hauteurDuHeros = s.heros.transform.position.y;
                ecartDeJeu = camera.transform.position - s.heros.transform.position;
                regardDuJeu = camera.transform.rotation;

                // Le morceau des salles repart sur une horloge audio figée, sans aucune source qui joue.
                Time.timeScale = 0f;
                ScenarioAmbiance.source = new ScenarioAmbiance.SourceAudioFigee { TempsDsp = 1 };
                s.horloge.FabriqueDesSorties = (rang, audio) => new ScenarioAmbiance.SortieMuette();
                s.horloge.UtiliserLesPreferences(new PreferencesDuTemps(s.horloge.reglages, null));
                if (!s.horloge.Demarrer(ScenarioAmbiance.source)) throw new InvalidOperationException("le morceau ne part pas");
                // L'horloge passe un temps après le premier échantillon du morceau : il a commencé, et le cercle peut lancer
                // la run.
                ScenarioAmbiance.source.TempsDsp = s.horloge.Depart + ScenarioAmbiance.DureeDUnTemps(s);
                for (int i = 0; i < IMAGES_DE_POSE; i++) yield return null;
                if (!s.horloge.Commence) throw new InvalidOperationException("le morceau n'a pas commencé sur l'horloge figée");
                borne.Actualiser();
                pierres.Actualiser();
                LaBorneNeSeDressePas(s, borne);
                if (!pierres.Dressees || pierres.Noms.Count != PIERRES) throw new InvalidOperationException("les pierres des contraintes ne sont pas dressées, quatre, pour un joueur à une victoire");

                // Le héros là où la borne se tiendrait : la carte ne parle d'aucun lieu.
                var depart = s.run.PlaceDeDepart;
                var ouLaBorne = BorneDesLieux.Place(borne.reglages, depart, MarchandDeLaHalte.MilieuDesPortes(s.salle, depart), MarchandDeLaHalte.SolDe(s.salle));
                s.heros.Placer(new Vector3(ouLaBorne.x, ScenarioAmbiance.hauteurDuHeros, ouLaBorne.z));
                Physics.SyncTransforms();
                for (int i = 0; i < IMAGES_DE_POSE; i++) yield return null;
                borne.Actualiser();
                carte.Actualiser();
                LaBorneNeSeDressePas(s, borne);
                LaCarteNeParlePasDeLieu(carte, "le héros là où la borne se tiendrait");
                if (s.run.Partie || s.salle.HerosDansLeCercle()) throw new InvalidOperationException("le héros posé là où la borne se tiendrait est dans le cercle de départ");

                // Le héros revient à sa place de départ ; la vue montre ce qui l'entoure.
                s.heros.Placer(depart);
                Physics.SyncTransforms();
                var points = ScenarioOrgues.PointsDuHeros(s).ToList();
                var piedDuMannequin = mannequin.transform.position;
                points.Add(("le mannequin", piedDuMannequin));
                points.AddRange(BordsDuRendu("le cercle de départ", s.salle.Cercle));
                points.AddRange(BordsDuRendu("le cercle du boss", s.boss.RenduDuCercle));
                foreach (var nom in pierres.Noms) points.Add(("la pierre « " + nom + " »", pierres.PositionDe(nom)));
                ScenarioOrgues.Cadrer(camera, points);
                for (int i = 0; i < IMAGES_DE_POSE; i++) yield return null;
                borne.Actualiser();
                pierres.Actualiser();
                carte.Actualiser();

                LaBorneNeSeDressePas(s, borne);
                LaCarteNeParlePasDeLieu(carte, "le héros à sa place de départ");
                if (!mannequin.gameObject.activeInHierarchy || mannequin.Retire) throw new InvalidOperationException("le mannequin n'est pas dans la salle de départ");
                if (!s.boss.CercleOuvert) throw new InvalidOperationException("le cercle du boss n'est pas ouvert au départ");
                if (!s.salle.Cercle.enabled) throw new InvalidOperationException("le cercle de départ ne se voit pas");
                foreach (var nom in pierres.Noms)
                    if (!pierres.FormeVisible(nom)) throw new InvalidOperationException("la pierre « " + nom + " » ne se voit pas");
                foreach (var (quoi, point) in points) ScenarioAmbiance.VerifierQueCelaSeVoit(camera, quoi, point);
                fini = true;
            }
            finally
            {
                if (!fini) Nettoyer();
            }
        }

        [ScenarioDeCapture("tranche-resserree", "b-seuil-arme")]
        static IEnumerator SeuilArme(Camera camera)
        {
            try
            {
                var s = ScenarioAmbiance.Retrouver();
                var seuil = Retrouver<ButinDuSeuil>();
                var effets = Retrouver<EffetsDuHeros>();
                var equipement = s.run.equipement;
                if (chemin == null || ScenarioAmbiance.source == null || s.run.Partie) throw new InvalidOperationException("« a-depart » n'a pas posé le fichier du joueur ni figé l'horloge : « b-seuil-arme » se joue après lui");
                if (s.heros.equipement != equipement || seuil.equipement != equipement) throw new InvalidOperationException("le héros ou le seuil ne portent pas l'équipement de la run");
                var source = ScenarioAmbiance.source;
                double duree = ScenarioAmbiance.DureeDUnTemps(s);

                // Le héros entre dans le cercle au milieu d'un temps : la run part, et sa première salle s'ouvre sur le suivant.
                s.heros.Placer(s.salle.depart.position + Vector3.up * ScenarioAmbiance.hauteurDuHeros);
                Physics.SyncTransforms();
                double temps = Math.Floor((source.TempsDsp - s.horloge.Depart) / duree);
                source.TempsDsp = s.horloge.Depart + (temps + PART_DE_L_ENTREE) * duree;
                yield return null;
                if (!s.run.Partie || s.salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la run : " + s.salle.Etat);

                // Les salles sont nettoyées ; le héros prend une porte « arme » dès qu'on lui en propose une, sinon celle de la
                // halte ou la première. La salle derrière la porte « arme » nettoyée, son arme est sur le seuil.
                bool parUnePorteArme = false;
                for (int passages = 0; ; passages++)
                {
                    if (passages > s.run.NombreDeSalles + s.run.Plan.Haltes) throw new InvalidOperationException("la run n'a proposé aucune porte « arme »");
                    if (s.run.Run.Etat == EtatDeRun.EnSalle)
                    {
                        foreach (var image in ScenarioAmbiance.NettoyerLaSalle(s)) yield return null;
                        if (parUnePorteArme) break;
                    }
                    else if (!s.run.EnHalte) throw new InvalidOperationException("la run n'est ni dans une salle ni à la halte : " + s.run.Run.Etat);
                    int porte = PorteArme(s);
                    parUnePorteArme = porte >= 0;
                    if (!parUnePorteArme) porte = ScenarioAmbiance.IndiceDeLaPorte(s);
                    if (s.run.Run.Portes[porte].Destination == DestinationDePorte.Boss) throw new InvalidOperationException("la run mène au boss sans avoir proposé de porte « arme »");
                    foreach (var image in ScenarioAmbiance.PasserLaPorte(s, porte)) yield return null;
                }
                var arme = seuil.AuSol;
                if (!seuil.Pose || arme == null || arme.Emplacement != ARME) throw new InvalidOperationException("la salle derrière la porte « arme » ne pose pas d'arme sur le seuil : « " + (arme != null ? arme.Nom : "rien") + " »");
                if (arme.Genre != null) throw new InvalidOperationException("l'arme « " + arme.Nom + " » porte le genre « " + arme.Genre.Nom + " »");

                // Le héros s'approche du seuil, de côté, et équipe l'arme.
                s.heros.Placer(new Vector3(seuil.Seuil.x, ScenarioAmbiance.hauteurDuHeros, seuil.Seuil.z) + Vector3.right * (seuil.reglages.rayonDuButin * PART_DU_RAYON));
                Physics.SyncTransforms();
                yield return null;
                if (!seuil.HerosAPortee()) throw new InvalidOperationException("le héros placé près du seuil n'est pas à portée");
                if (!seuil.Equiper()) throw new InvalidOperationException("le héros à portée n'équipe pas l'arme du seuil");
                if (equipement.Porte(ARME) != arme) throw new InvalidOperationException("l'arme équipée n'est pas portée : « " + (equipement.Porte(ARME)?.Nom ?? "rien") + " »");
                if (s.heros.Genre != null) throw new InvalidOperationException("l'arme portée donne au héros le genre « " + s.heros.Genre.Nom + " »");

                // Le héros frappe vers la salle, à l'opposé de la porte ; la photo le prend au milieu du coup.
                var vers = Vector3.ProjectOnPlane(-s.salle.porte.transform.forward, Vector3.up).normalized;
                var automate = s.heros.Automate;
                if (automate.Etat != EtatDuHeros.Libre) throw new InvalidOperationException("le héros n'est pas libre avant le coup : " + automate.Etat);
                if (!s.heros.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z))) throw new InvalidOperationException("l'attaque du héros ne part pas");
                var attaque = automate.AttaqueEnCours;
                for (int pas = 0; !(automate.Etat == EtatDuHeros.Coup && automate.TempsDansLEtat >= attaque.coup / 2f); pas++)
                {
                    if (automate.Etat != EtatDuHeros.Elan && automate.Etat != EtatDuHeros.Coup) throw new InvalidOperationException("le milieu du coup est passé : l'automate est dans l'état " + automate.Etat);
                    if (pas >= PAS_MAX) throw new InvalidOperationException("le milieu du coup n'arrive pas en " + PAS_MAX + " pas");
                    s.heros.Avancer(PAS_DU_HEROS_S);
                }
                camera.transform.SetPositionAndRotation(s.heros.transform.position + ecartDeJeu, regardDuJeu);
                effets.Actualiser();
                s.heros.Gestes.Actualiser(0);
                for (int i = 0; i < IMAGES_DE_POSE; i++) yield return null;
                effets.Actualiser();
                s.heros.Gestes.Actualiser(0);

                VerifierLAttaqueDuReglage(s.heros.reglages, attaque, arme);
                VerifierLaTrace(effets, s.heros.reglages, attaque, arme);
                foreach (var (quoi, point) in ScenarioOrgues.PointsDuHeros(s)) ScenarioAmbiance.VerifierQueCelaSeVoit(camera, quoi, point);
                ScenarioAmbiance.VerifierQueCelaSeVoit(camera, "la pointe de la trace", s.heros.transform.position + vers * effets.RayonDeLaTrace);
            }
            finally
            {
                Nettoyer();
            }
        }

        // Le centre et les quatre bords au sol d'un rendu posé à plat (un cercle) : la vue le montre entier.
        static IEnumerable<(string quoi, Vector3 point)> BordsDuRendu(string quoi, Renderer rendu)
        {
            if (rendu == null || !rendu.enabled) throw new InvalidOperationException(quoi + " n'a pas de rendu allumé");
            var b = rendu.bounds;
            yield return (quoi, b.center);
            yield return ("le bord est du " + quoi, b.center + Vector3.right * b.extents.x);
            yield return ("le bord ouest du " + quoi, b.center + Vector3.left * b.extents.x);
            yield return ("le bord nord du " + quoi, b.center + Vector3.forward * b.extents.z);
            yield return ("le bord sud du " + quoi, b.center + Vector3.back * b.extents.z);
        }

        // La borne des lieux ne se dresse pas et ne le voudrait pas : le joueur ne peut pas changer de lieu.
        static void LaBorneNeSeDressePas(ScenarioAmbiance.Scene s, BorneDesLieux borne)
        {
            if (s.run.PeutChangerDeLieu) throw new InvalidOperationException("le joueur peut changer de lieu");
            if (s.run.LieuSuivant != null) throw new InvalidOperationException("la borne mènerait au lieu « " + s.run.LieuSuivant + " »");
            if (borne.DoitSeDresser || borne.Dressee) throw new InvalidOperationException("la borne des lieux se dresse");
            if ((borne.Fut != null && borne.Fut.activeInHierarchy) || (borne.Tete != null && borne.Tete.activeInHierarchy)) throw new InvalidOperationException("une forme de la borne des lieux se voit");
        }

        static void LaCarteNeParlePasDeLieu(CarteDuButin carte, string ou)
        {
            if (carte.DevantLaBorne) throw new InvalidOperationException("la carte décrit la borne des lieux, " + ou);
            if (carte.Texte.Contains(CHANGER_DE_LIEU)) throw new InvalidOperationException("la carte dit « " + CHANGER_DE_LIEU + " », " + ou + " : « " + carte.Texte.Replace("\n", " / ") + " »");
        }

        // L'indice de la porte qui promet une arme ; -1 si aucune.
        static int PorteArme(ScenarioAmbiance.Scene s)
        {
            var portes = s.run.Run.Portes;
            for (int i = 0; i < portes.Count; i++)
            {
                var promesse = portes[i].Recompense;
                if (promesse.HasValue && promesse.Value.Nature == NatureDeRecompense.Objet && promesse.Value.Emplacement == ARME) return i;
            }
            return -1;
        }

        // L'attaque partie avec `arme` portée est un coup de la suite du réglage du héros, celui de son rang : sans genre,
        // ses trois durées, sa portée, son demi-angle, ses dégâts, et elle enchaîne.
        static void VerifierLAttaqueDuReglage(ReglagesDuHeros r, AttaqueDuHeros a, Objet arme)
        {
            string avec = "avec « " + arme.Nom + " »";
            if (a.genre != null) throw new InvalidOperationException("l'attaque " + avec + " porte le genre « " + a.genre.Nom + " »");
            if (a.duDash) throw new InvalidOperationException("l'attaque " + avec + " est le coup de dash, pas un coup de la suite");
            var c = AttaqueDuHeros.DeLaSuite(r, a.rang);
            var ecarts = new List<string>();
            if (a.elan != c.elan) ecarts.Add("élan " + a.elan + " au lieu de " + c.elan);
            if (a.coup != c.coup) ecarts.Add("coup " + a.coup + " au lieu de " + c.coup);
            if (a.recuperation != c.recuperation) ecarts.Add("récupération " + a.recuperation + " au lieu de " + c.recuperation);
            if (a.portee != c.portee) ecarts.Add("portée " + a.portee + " au lieu de " + c.portee);
            if (a.demiAngle != c.demiAngle) ecarts.Add("demi-angle " + a.demiAngle + " au lieu de " + c.demiAngle);
            if (a.degats != c.degats) ecarts.Add("dégâts " + a.degats + " au lieu de " + c.degats);
            if (!a.enchaine) ecarts.Add("elle n'enchaîne pas");
            if (ecarts.Count > 0) throw new InvalidOperationException("l'attaque " + avec + " n'est pas le coup " + a.rang + " de la suite du réglage : " + string.Join(", ", ecarts));
        }

        // La trace du coup `a` se voit, entière : le rayon de sa portée, plafonné, et son demi-angle.
        static void VerifierLaTrace(EffetsDuHeros effets, ReglagesDuHeros r, AttaqueDuHeros a, Objet arme)
        {
            string avec = "avec « " + arme.Nom + " »";
            if (!effets.TraceVisible) throw new InvalidOperationException("la trace du coup " + avec + " ne se voit pas");
            if (effets.RenduDeLaTrace == null || !effets.RenduDeLaTrace.enabled || effets.MaillageDeLaTrace == null || effets.MaillageDeLaTrace.vertexCount < 2)
                throw new InvalidOperationException("la trace du coup " + avec + " n'a ni rendu ni maillage");
            float rayon = EffetsDuHeros.RayonDessine(a.portee, r);
            if (Mathf.Abs(effets.RayonDeLaTrace - rayon) > TOLERANCE_M)
                throw new InvalidOperationException("la trace du coup " + avec + " est dessinée sur " + effets.RayonDeLaTrace + " m au lieu de " + rayon + " m");
            var sommets = effets.MaillageDeLaTrace.vertices;
            float angle = sommets.Skip(1).Max(p => Vector3.Angle(Vector3.forward, p));
            if (Mathf.Abs(angle - a.demiAngle) > TOLERANCE_DE_L_ANGLE)
                throw new InvalidOperationException("la trace du coup " + avec + " s'ouvre sur " + angle + "° de part et d'autre au lieu de " + a.demiAngle + "°");
        }

        static void Nettoyer()
        {
            if (dossier != null && Directory.Exists(dossier)) Directory.Delete(dossier, true);
            dossier = null;
            chemin = null;
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
