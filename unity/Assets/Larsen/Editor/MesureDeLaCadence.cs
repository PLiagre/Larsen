using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Larsen.Coeur;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Larsen
{
    // La mesure de la cadence d'images, prise sans écran sur le PC :
    //   Unity -batchmode -projectPath unity -executeMethod Larsen.MesureDeLaCadence.Mesurer -larsenReleve <fichier>
    //         [-larsenAffichage <chemin d'un asset ReglagesDeLAffichage>]
    // Sans `-quit` : la mesure entre en Play, et c'est elle qui rend la main.
    //   - Le nombre de corps se lit dans les douze fichiers de salle de la run : le plus grand nombre d'ennemis qu'une
    //     salle peut avoir en vie ensemble, plus le héros (`CorpsDeLaRun`).
    //   - La première scène du build s'ouvre et entre en Play. La synchronisation verticale et le plafond d'images sont
    //     coupés. Un corps de moins que le compte est posé en témoin dans le champ de la caméra du jeu, à contours,
    //     chacun mené à chaque image par son lecteur à l'instant lu sur l'horloge audio : le dernier corps est le héros de
    //     la scène, sur son propre squelette, qu'il mène lui-même. La caméra du jeu rend à chaque image dans une cible de
    //     1600 × 900.
    //   - Le héros joue ses gestes pendant la mesure, par ses vraies commandes (`Commander`) : à chaque temps du morceau
    //     de la scène, lu sur son horloge audio, une action, dans l'ordre attaque, spéciale, dash, parade, ultime (la
    //     jauge de l'ultime se charge à plein avant sa pression). Une action refusée ne fait rien. Il reste où il est,
    //     sans stick ; le cercle de départ de la salle se retire pour qu'aucun ennemi n'entre, et la mesure échoue si la
    //     salle se lance ou si le héros est touché.
    //   - Après la chauffe, la durée de chaque image est relevée pendant la mesure ; le jugement (`Juger`) veut qu'au
    //     moins `partDesImagesTenues` des images durent au plus 1 / `imagesParSecondeAuMoins` seconde, sur les
    //     réglages de l'affichage livrés ou sur ceux de `-larsenAffichage`.
    // Le relevé dit le nombre de corps, la durée, les images, la part tenue, les gestes que le héros a joués et le
    // verdict. La mesure sort 0 si le seuil est tenu, 1 s'il ne l'est pas ou si la mesure ne prouve rien (un témoin ou le
    // héros hors du champ, l'horloge audio arrêtée, le héros sans squelette ou qui n'a pas joué au moins
    // `GESTES_DISTINCTS_MIN` gestes différents), 2 si elle n'a pas pu commencer.
    [InitializeOnLoad]
    public static class MesureDeLaCadence
    {
        public const string REGLAGES_LIVRES = "Assets/Larsen/Affichage/Resources/ReglagesDeLAffichage.asset";
        public const string DOSSIER_DES_SALLES = "Assets/Larsen/Salles/Run";

        const string Actif = "Larsen.Cadence.Actif";
        const string Releve = "Larsen.Cadence.Releve";
        const string Affichage = "Larsen.Cadence.Affichage";
        const string Corps = "Larsen.Cadence.Corps";
        const string Ennemis = "Larsen.Cadence.Ennemis";
        const string Sortie = "Larsen.Cadence.Sortie";
        const int CODE_REFUS = 2;

        // Les images que la scène prend pour se poser avant les témoins, la chauffe et la durée de la mesure.
        const int IMAGES_D_ATTENTE = 30;
        const double CHAUFFE_S = 2;
        const double DUREE_S = 10;
        // Les témoins se rangent en lignes devant le point que regarde la caméra, à cet écart l'un de l'autre.
        const int TEMOINS_PAR_LIGNE = 4;
        const float ECART_DES_TEMOINS_M = 1.3f;
        // L'horloge audio doit avancer au moins de cette part de la mesure : sans quoi les témoins n'étaient pas animés.
        const double PART_DE_L_HORLOGE_MIN = 0.5;
        // Le nombre de gestes différents (hors repos) que le lecteur du héros doit avoir joués pendant le relevé.
        public const int GESTES_DISTINCTS_MIN = 2;
        // Les actions que le héros presse, une par temps du morceau, dans cet ordre en boucle.
        static readonly ActionDuHeros[] ACTIONS_DU_HEROS =
            { ActionDuHeros.Attaque, ActionDuHeros.Speciale, ActionDuHeros.Dash, ActionDuHeros.Parade, ActionDuHeros.Ultime };

        // ---- Le jugement, en fonctions pures ----

        // Le plus grand nombre d'ennemis que la salle peut avoir en vie ensemble. Une vague qui part par ses temps peut
        // partir tous les ennemis d'avant encore en vie : elle s'y ajoute. Une vague qui ne part que par `restants` part
        // quand il en reste au plus ce nombre.
        public static int EnnemisEnVieEnsemble(Salle salle)
        {
            int vivants = 0, plus = 0;
            foreach (var vague in salle.Vagues)
            {
                if (vague.TempsApres >= 0) vivants += vague.Ennemis.Count;
                else vivants = Math.Min(vivants, vague.EnnemisRestants) + vague.Ennemis.Count;
                plus = Math.Max(plus, vivants);
            }
            return plus;
        }

        // Le plus grand nombre d'ennemis en vie ensemble sur les salles données ; -1 sans aucune salle.
        public static int EnnemisDeLaSalleLaPlusChargee(IEnumerable<Salle> salles)
        {
            int plus = -1;
            foreach (var salle in salles) plus = Math.Max(plus, EnnemisEnVieEnsemble(salle));
            return plus;
        }

        // Les salles de la run, lues dans leur dossier, dans l'ordre de leur nom.
        public static List<Salle> SallesDeLaRun()
        {
            if (!Directory.Exists(DOSSIER_DES_SALLES)) throw new DirectoryNotFoundException("le dossier des salles de la run, " + DOSSIER_DES_SALLES + ", est introuvable");
            return Directory.GetFiles(DOSSIER_DES_SALLES, "*.txt").OrderBy(f => f, StringComparer.Ordinal).Select(f => Salle.LireFichier(f)).ToList();
        }

        // Le nombre de corps de la mesure : la salle la plus chargée de la run, plus le héros.
        public static int CorpsDeLaRun() => EnnemisDeLaSalleLaPlusChargee(SallesDeLaRun()) + 1;

        public sealed class Jugement
        {
            public int images;
            public int tenues;
            public double part;
            public List<string> fautes = new List<string>();
            public bool Tenu => fautes.Count == 0;
        }

        // Juge les durées d'images `durees` (en secondes) : la part de celles qui durent au plus 1 / `imagesParSecondeAuMoins`
        // doit atteindre `partDesImagesTenues`. Un échantillon vide, ou un seuil qui n'est pas au-dessus de 0, échoue.
        public static Jugement Juger(IReadOnlyList<double> durees, int imagesParSecondeAuMoins, float partDesImagesTenues)
        {
            var jugement = new Jugement { images = durees?.Count ?? 0 };
            if (imagesParSecondeAuMoins <= 0)
            {
                jugement.fautes.Add("le seuil de " + imagesParSecondeAuMoins + " images par seconde n'est pas au-dessus de 0 : la mesure ne prouve rien");
                return jugement;
            }
            if (jugement.images == 0)
            {
                jugement.fautes.Add("aucune image mesurée : la mesure ne prouve rien");
                return jugement;
            }
            double plusLongue = 1.0 / imagesParSecondeAuMoins;
            jugement.tenues = durees.Count(d => d <= plusLongue);
            jugement.part = (double)jugement.tenues / jugement.images;
            // La part se compare en simple précision, comme la donnée : 99 images sur 100 tiennent 0,99.
            if ((float)jugement.part < partDesImagesTenues)
                jugement.fautes.Add(Pour100(jugement.part) + " des images tiennent " + imagesParSecondeAuMoins + " images par seconde, il en faut " + Pour100(partDesImagesTenues));
            return jugement;
        }

        // Juge les gestes que le lecteur du héros a joués : au moins `GESTES_DISTINCTS_MIN` noms différents, hors le repos,
        // qui n'est pas un geste. Aucun geste, ou un seul nom, échoue.
        public static List<string> JugerLesGestes(IEnumerable<string> joues)
        {
            var distincts = (joues ?? Enumerable.Empty<string>()).Where(g => !string.IsNullOrEmpty(g) && g != AnimationDuHeros.REPOS).Distinct().OrderBy(g => g, StringComparer.Ordinal).ToList();
            var fautes = new List<string>();
            if (distincts.Count < GESTES_DISTINCTS_MIN)
                fautes.Add("le héros n'a joué que " + distincts.Count + " geste(s) distinct(s)" + (distincts.Count > 0 ? " (" + string.Join(", ", distincts) + ")" : "")
                    + ", il en faut au moins " + GESTES_DISTINCTS_MIN + " : la mesure ne prouve rien");
            return fautes;
        }

        static string Pour100(double part) => (part * 100).ToString("0.#", CultureInfo.InvariantCulture) + " %";

        // ---- La commande ----

        static MesureDeLaCadence()
        {
            EditorApplication.update += Tick;
        }

        static string Argument(string nom)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, nom);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        public static void Mesurer()
        {
            string releve = Argument("-larsenReleve");
            string affichage = Argument("-larsenAffichage") ?? REGLAGES_LIVRES;
            string scene = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).FirstOrDefault();
            try
            {
                if (releve == null) throw new ArgumentException("il manque -larsenReleve <fichier>");
                if (scene == null) throw new InvalidOperationException("aucune scène au build");
                if (AssetDatabase.LoadAssetAtPath<ReglagesDeLAffichage>(affichage) == null) throw new FileNotFoundException("aucun réglage de l'affichage à " + affichage);
                int ennemis = EnnemisDeLaSalleLaPlusChargee(SallesDeLaRun());
                if (ennemis <= 0) throw new InvalidOperationException("aucun ennemi lu dans les salles de la run : la mesure ne prouverait rien");
                SessionState.SetString(Releve, Path.GetFullPath(releve));
                SessionState.SetString(Affichage, affichage);
                SessionState.SetInt(Ennemis, ennemis);
                SessionState.SetInt(Corps, ennemis + 1);
            }
            catch (Exception e)
            {
                Debug.LogError("CADENCE : la mesure ne commence pas : " + e.Message);
                EditorApplication.Exit(CODE_REFUS);
                return;
            }
            SessionState.EraseInt(Sortie);
            SessionState.SetBool(Actif, true);
            Remettre();
            EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        // L'état de la mesure en cours, en Play : il ne passe pas de rechargement, la mesure n'en fait aucun.
        static int imagesVues, derniere = -1;
        static Camera camera;
        static RenderTexture cible;
        static double debutDeLaChauffe = -1, debutDeLaMesure = -1, derniereImage = -1, horlogeAuDebut;
        static readonly List<double> durees = new List<double>();
        // Les rendus de la caméra du jeu et les images de la chauffe : si le moteur ne la rend pas de lui-même (sans
        // écran, rien ne le lui demande), la mesure la fait rendre une fois par image.
        static int rendus, imagesDeChauffe;
        static bool rendueParLaMesure;
        // Le héros de la scène et le morceau qui juge ses gestes ; les rendus de son corps à squelette et leurs plans de
        // champ ; le dernier temps du morceau où une action est partie, et le rang de la prochaine action.
        static ControleDuHeros heros;
        static HorlogeDuMorceau morceau;
        static ControleDeLaSalle salle;
        static Renderer[] rendusDuHeros;
        static readonly Plane[] plansDuChamp = new Plane[6];
        static long dernierTemps = -1;
        static int rangDeLAction;
        // Les noms des gestes vus au lecteur du héros pendant le relevé, les pressions tentées et acceptées, et la première
        // image où le héros est sorti du champ (-1 : jamais).
        static readonly HashSet<string> gestesVus = new HashSet<string>();
        static int pressionsTentees, pressionsAcceptees, imageDeLaSortie = -1;

        static void Remettre()
        {
            heros = null;
            morceau = null;
            salle = null;
            rendusDuHeros = null;
            dernierTemps = -1;
            rangDeLAction = pressionsTentees = pressionsAcceptees = 0;
            imageDeLaSortie = -1;
            gestesVus.Clear();
            imagesVues = 0;
            derniere = -1;
            camera = null;
            cible = null;
            rendus = imagesDeChauffe = 0;
            rendueParLaMesure = false;
            debutDeLaChauffe = debutDeLaMesure = derniereImage = -1;
            durees.Clear();
        }

        // Quitter l'éditeur en plein Play peut le laisser pendre : la mesure sort d'abord du Play, et `Tick` ferme
        // l'éditeur une fois revenu en édition.
        static void Terminer(int code)
        {
            SessionState.SetBool(Actif, false);
            TemoinEnScene.Retirer();
            RenderPipelineManager.endCameraRendering -= CompterUnRendu;
            if (camera != null) camera.targetTexture = null;
            if (cible != null)
            {
                cible.Release();
                UnityEngine.Object.Destroy(cible);
            }
            Remettre();
            if (!EditorApplication.isPlaying)
            {
                EditorApplication.Exit(code);
                return;
            }
            SessionState.SetInt(Sortie, code);
            EditorApplication.ExitPlaymode();
        }

        // Pose les témoins dans le champ de la caméra du jeu, en lignes autour du point du sol qu'elle regarde.
        static void PoserLesTemoins(int nombre)
        {
            var regard = new Ray(camera.transform.position, camera.transform.forward);
            var sol = new Plane(Vector3.up, Vector3.zero);
            if (!sol.Raycast(regard, out float distance)) throw new InvalidOperationException("la caméra du jeu ne regarde pas le sol");
            var centre = regard.GetPoint(distance);
            var droite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            var devant = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            int lignes = (nombre + TEMOINS_PAR_LIGNE - 1) / TEMOINS_PAR_LIGNE;
            for (int i = 0; i < nombre; i++)
            {
                int ligne = i / TEMOINS_PAR_LIGNE, colonne = i % TEMOINS_PAR_LIGNE;
                int dansLaLigne = Math.Min(TEMOINS_PAR_LIGNE, nombre - ligne * TEMOINS_PAR_LIGNE);
                var place = centre
                    + droite * ((colonne - (dansLaLigne - 1) / 2f) * ECART_DES_TEMOINS_M)
                    + devant * ((ligne - (lignes - 1) / 2f) * ECART_DES_TEMOINS_M);
                // Face à la caméra, et chacun à un autre moment de sa marche.
                float cap = Quaternion.LookRotation(-devant).eulerAngles.y;
                TemoinEnScene.Poser(" " + (i + 1), place, cap, i * 0.13);
            }
            var plans = GeometryUtility.CalculateFrustumPlanes(camera);
            var hors = TemoinEnScene.Poses.Where(t => !GeometryUtility.TestPlanesAABB(plans, t.Enveloppe)).Select(t => t.corps.name).ToList();
            if (hors.Count > 0) throw new InvalidOperationException("des témoins sont hors du champ de la caméra : " + string.Join(", ", hors));
        }

        // Prend le héros de la scène pour dernier corps : il doit mener son squelette, avoir posé son corps et être dans le
        // champ de la caméra du jeu. La salle reste en attente : son cercle de départ se retire, comme le fait le boss, pour
        // qu'aucun ennemi n'entre et ne touche le héros.
        static void PreparerLeHeros()
        {
            heros = UnityEngine.Object.FindFirstObjectByType<ControleDuHeros>();
            if (heros == null) throw new InvalidOperationException("aucun héros dans la scène : la mesure ne prouve rien");
            var gestes = heros.Gestes;
            if (!gestes.MeneUnSquelette) throw new InvalidOperationException("le héros ne mène pas de squelette : la mesure ne prouve rien");
            if (gestes.CorpsPose == null || gestes.Animation == null) throw new InvalidOperationException("le héros mène son squelette, mais n'a pas posé son corps : la mesure ne prouve rien");
            morceau = heros.horloge != null ? heros.horloge : UnityEngine.Object.FindFirstObjectByType<HorlogeDuMorceau>();
            if (morceau == null) throw new InvalidOperationException("aucun morceau dans la scène : les gestes du héros ne se règlent sur rien, la mesure ne prouve rien");
            rendusDuHeros = gestes.CorpsPose.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.enabled).ToArray<Renderer>();
            if (rendusDuHeros.Length == 0) throw new InvalidOperationException("le corps du héros n'a aucun rendu à squelette allumé : la mesure ne prouve rien");
            salle = UnityEngine.Object.FindFirstObjectByType<ControleDeLaSalle>();
            if (salle != null && !salle.CercleRetire) salle.RetirerLeCercle();
            if (HerosHorsDuChamp()) throw new InvalidOperationException("le héros est hors du champ de la caméra : la mesure ne prouve rien");
        }

        // Vrai si l'enveloppe des rendus du corps du héros est tout entière hors du champ de la caméra du jeu.
        static bool HerosHorsDuChamp()
        {
            var enveloppe = rendusDuHeros[0].bounds;
            for (int i = 1; i < rendusDuHeros.Length; i++) enveloppe.Encapsulate(rendusDuHeros[i].bounds);
            GeometryUtility.CalculateFrustumPlanes(camera, plansDuChamp);
            return !GeometryUtility.TestPlanesAABB(plansDuChamp, enveloppe);
        }

        // Le héros joue ses gestes : à chaque nouveau temps du morceau, lu sur son horloge audio, l'action suivante est
        // pressée par sa vraie commande. Il reste où il est, et doit rester en vie, la salle en attente. Pendant le
        // relevé, les gestes du lecteur, les pressions et la sortie du champ se notent.
        static void LeHerosJoue(bool releve)
        {
            if (heros.Tombe || heros.CoupsRecus > 0) throw new InvalidOperationException("le héros a été touché pendant la mesure : elle ne prouve rien");
            if (salle != null && salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la salle s'est lancée pendant la mesure : elle ne prouve rien");
            if (morceau.Commence)
            {
                long temps = morceau.Horloge.TempsEnCours(morceau.EchantillonsJoues);
                if (temps != dernierTemps)
                {
                    dernierTemps = temps;
                    var action = ACTIONS_DU_HEROS[rangDeLAction++ % ACTIONS_DU_HEROS.Length];
                    if (action == ActionDuHeros.Ultime)
                        for (int i = 0; i < heros.reglages.chargeMaximaleDeLUltime; i++) heros.Automate.Charger();
                    bool acceptee = heros.Commander(action);
                    if (releve)
                    {
                        pressionsTentees++;
                        if (acceptee) pressionsAcceptees++;
                    }
                }
            }
            if (!releve) return;
            gestesVus.Add(heros.Gestes.Animation.Geste);
            if (imageDeLaSortie < 0 && HerosHorsDuChamp()) imageDeLaSortie = durees.Count;
        }

        static void Tick()
        {
            int code = SessionState.GetInt(Sortie, -1);
            if (code >= 0)
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                SessionState.EraseInt(Sortie);
                EditorApplication.Exit(code);
                return;
            }
            if (!SessionState.GetBool(Actif, false) || !Application.isPlaying || derniere == Time.frameCount) return;
            derniere = Time.frameCount;
            try
            {
                if (camera == null)
                {
                    if (++imagesVues < IMAGES_D_ATTENTE) return;
                    Commencer();
                    return;
                }
                Image();
            }
            catch (Exception e)
            {
                Debug.LogError("CADENCE : la mesure a échoué : " + e);
                Ecrire(new List<string> { "verdict : la mesure a échoué, " + e.Message });
                Terminer(1);
            }
        }

        static void Commencer()
        {
            camera = Camera.main ?? UnityEngine.Object.FindFirstObjectByType<Camera>();
            if (camera == null) throw new InvalidOperationException("aucune caméra dans la scène");
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            RenduAContours.AppliquerLesReglagesLivres();
            cible = new RenderTexture(Capture.LARGEUR, Capture.HAUTEUR, 24, RenderTextureFormat.ARGB32);
            cible.Create();
            camera.targetTexture = cible;
            RenderPipelineManager.endCameraRendering += CompterUnRendu;
            // Le héros de la scène est l'un des corps : les témoins sont les autres.
            PoserLesTemoins(SessionState.GetInt(Corps, 0) - 1);
            PreparerLeHeros();
            debutDeLaChauffe = Time.realtimeSinceStartupAsDouble;
            Debug.Log("CADENCE : " + TemoinEnScene.Poses.Count + " témoins posés et le héros sur son squelette, la chauffe commence");
        }

        static void CompterUnRendu(ScriptableRenderContext contexte, Camera rendue)
        {
            if (rendue == camera) rendus++;
        }

        // Une image : les témoins à l'instant de l'horloge audio, la caméra rendue, et la durée de l'image relevée.
        static void Image()
        {
            double maintenant = Time.realtimeSinceStartupAsDouble;
            double instant = AudioSettings.dspTime;
            foreach (var temoin in TemoinEnScene.Poses) temoin.Poser(instant);
            LeHerosJoue(debutDeLaMesure >= 0);
            if (rendueParLaMesure) RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = cible });

            if (debutDeLaMesure < 0)
            {
                imagesDeChauffe++;
                if (maintenant - debutDeLaChauffe < CHAUFFE_S) return;
                rendueParLaMesure = rendus * 2 < imagesDeChauffe;
                Debug.Log("CADENCE : la caméra du jeu a rendu " + rendus + " fois en " + imagesDeChauffe + " images de chauffe ; "
                    + (rendueParLaMesure ? "la mesure la fait rendre à chaque image" : "le moteur la rend de lui-même"));
                debutDeLaMesure = maintenant;
                derniereImage = maintenant;
                horlogeAuDebut = instant;
                return;
            }
            durees.Add(maintenant - derniereImage);
            derniereImage = maintenant;
            if (maintenant - debutDeLaMesure < DUREE_S) return;
            Conclure(maintenant - debutDeLaMesure, instant - horlogeAuDebut);
        }

        static void Conclure(double duree, double avanceeDeLHorloge)
        {
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDeLAffichage>(SessionState.GetString(Affichage, REGLAGES_LIVRES));
            var jugement = Juger(durees, reglages.imagesParSecondeAuMoins, reglages.partDesImagesTenues);
            if (avanceeDeLHorloge < PART_DE_L_HORLOGE_MIN * duree)
                jugement.fautes.Add("l'horloge audio n'a avancé que de " + Secondes(avanceeDeLHorloge) + " : les témoins n'étaient pas animés, la mesure ne prouve rien");
            jugement.fautes.AddRange(JugerLesGestes(gestesVus));
            if (!heros.Gestes.MeneUnSquelette)
                jugement.fautes.Add("le héros ne mène plus de squelette : la mesure ne prouve rien");
            if (imageDeLaSortie >= 0)
                jugement.fautes.Add("le héros est sorti du champ de la caméra à l'image " + imageDeLaSortie + " du relevé : la mesure ne prouve rien");
            int ennemis = SessionState.GetInt(Ennemis, 0);
            double plusLongue = durees.Count > 0 ? durees.Max() : 0;
            var joues = gestesVus.Where(g => g != AnimationDuHeros.REPOS).OrderBy(g => g, StringComparer.Ordinal).ToList();
            var lignes = new List<string>
            {
                "corps : " + (TemoinEnScene.Poses.Count + 1) + " corps à contours, " + TemoinEnScene.Poses.Count + " témoins animés et le héros sur son squelette (" + ennemis + " ennemis en vie ensemble au plus dans une salle de la run, et le héros)",
                "gestes du héros : " + joues.Count + " gestes distincts joués (" + string.Join(", ", joues) + "), " + pressionsAcceptees + " pressions acceptées sur " + pressionsTentees + " tentées, une par temps du morceau",
                "durée : " + Secondes(duree) + " de mesure, après " + Secondes(CHAUFFE_S) + " de chauffe, sans synchronisation verticale ni plafond, en " + Capture.LARGEUR + " × " + Capture.HAUTEUR,
                "images : " + jugement.images + ", soit " + (jugement.images / Math.Max(duree, 1e-9)).ToString("0.#", CultureInfo.InvariantCulture) + " images par seconde en moyenne ; la plus longue a duré "
                    + (plusLongue * 1000).ToString("0.#", CultureInfo.InvariantCulture) + " ms",
                "part tenue : " + Pour100(jugement.part) + " des images durent au plus 1/" + reglages.imagesParSecondeAuMoins + " s (" + jugement.tenues + " sur " + jugement.images + ")",
                "seuil : " + reglages.imagesParSecondeAuMoins + " images par seconde, tenu par " + Pour100(reglages.partDesImagesTenues) + " des images",
                "horloge audio : avancée de " + Secondes(avanceeDeLHorloge),
                "caméra du jeu : " + (rendueParLaMesure ? "rendue par la mesure à chaque image (le moteur ne la rend pas sans écran)" : "rendue par le moteur à chaque image"),
                "verdict : " + (jugement.Tenu ? "tenu" : "non tenu, " + string.Join(" ; ", jugement.fautes)),
            };
            Ecrire(lignes);
            Terminer(jugement.Tenu ? 0 : 1);
        }

        static string Secondes(double s) => s.ToString("0.0#", CultureInfo.InvariantCulture) + " s";

        static void Ecrire(List<string> lignes)
        {
            foreach (var ligne in lignes) Debug.Log("CADENCE : " + ligne);
            string chemin = SessionState.GetString(Releve, "");
            if (chemin.Length > 0) File.WriteAllLines(chemin, lignes, new System.Text.UTF8Encoding(false));
        }
    }
}
