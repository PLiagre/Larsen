using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Larsen.Coeur;
using UnityEditor;
using UnityEngine;

namespace Larsen
{
    // La porte par laquelle un morceau découpé (`musique/morceaux/<nom>/` : percussions.wav, basse.wav, reste.wav,
    // voix.wav, carte.txt) entre dans le jeu, et son relevé :
    //   Unity -batchmode -projectPath unity -executeMethod Larsen.MorceauxDeposes.Importer -larsenMorceau <nom|dossier>
    //         [-larsenPremierTemps <k>] [-larsenMesures <n>]
    //   Unity -batchmode -projectPath unity -executeMethod Larsen.MorceauxDeposes.Relever [-larsenMorceau <nom|dossier>]
    // Un nom seul se cherche dans `musique/morceaux/`. Codes de sortie : 0 accepté, ou rien de déposé ; 1 refusé ;
    // 2 un argument faux.
    //   - L'import vérifie le dossier avant toute copie, par la vérification du jeu (`BoucleDuMorceau.Verifier`) nourrie
    //     des en-têtes des WAV et du texte de la carte : un refus ne laisse rien dans le projet. Accepté, le dossier est
    //     copié sous `Musique/Morceaux/<nom>/` (un import précédent du même nom est remplacé en entier), ses pistes réglées
    //     pour être jouées telles quelles (fréquence et stéréo gardées, PCM, décompressées au chargement), puis la donnée
    //     `MorceauDepose.asset` s'écrit à côté : premier temps 0 (ou `-larsenPremierTemps`), et autant de mesures entières
    //     que le morceau en tient après ce temps (ou `-larsenMesures`). Les clips importés sont revérifiés ; refusés, le
    //     dossier est retiré. La donnée des salles (`Resources/MorceauDesSalles.asset`) nomme enfin le morceau.
    //   - Le relevé d'un dossier dit le nom, le tempo, la boucle, les quatre pistes, puis « accepté » ou « refusé :
    //     <raison> ». Sans argument, il relève le morceau que la donnée des salles nomme, ou dit qu'aucun n'est déposé.
    // Le nombre de temps d'une mesure vient des réglages des couches livrés. Les fonctions qui font le travail prennent
    // leurs dossiers en paramètres : un test importe ailleurs que dans `Morceaux/` et la donnée des salles.
    public static class MorceauxDeposes
    {
        public const string DOSSIER_DES_MORCEAUX = "Assets/Larsen/Musique/Morceaux";
        public const string CHEMIN_DU_MORCEAU_DES_SALLES = "Assets/Larsen/Musique/Resources/MorceauDesSalles.asset";
        public const string CHEMIN_DES_COUCHES = "Assets/Larsen/Musique/ReglagesDesCouches.asset";
        public const string NOM_DE_LA_DONNEE = "MorceauDepose.asset";
        public const string NOM_DE_LA_CARTE = "carte.txt";
        public const string EXTENSION = ".wav";
        public const string ACCEPTE = "accepté";
        public const string REFUSE = "refusé : ";

        public const int CODE_ACCEPTE = 0;
        public const int CODE_REFUSE = 1;
        public const int CODE_ARGUMENT = 2;

        const string LARGEUR = "{0,-15}";

        // Le dossier où la découpe écrit les morceaux acceptés.
        public static string DossierDeLaDecoupe => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "musique", "morceaux"));

        // Ce qu'un relevé a vu : son texte, son verdict et son code de sortie ; le plan de la boucle quand elle est acceptée.
        public sealed class Releve
        {
            public string Nom;
            public string Texte;
            public string Raison;
            public PlanDeLaBoucle Plan;
            public IReadOnlyList<PisteDeposee> Pistes;
            public bool AucunMorceau;
            public bool Accepte => Raison == null;
            public int Code => Accepte ? CODE_ACCEPTE : CODE_REFUSE;
        }

        // ------------------------------- les commandes

        public static void Importer()
        {
            string dossier = DossierDemande(Argument("-larsenMorceau"));
            if (dossier == null)
            {
                Sortir(CODE_ARGUMENT, "MORCEAU DÉPOSÉ : -larsenMorceau <nom|dossier> nomme un dossier découpé qui existe (un nom se cherche dans " + DossierDeLaDecoupe + ")");
                return;
            }
            if (!Entier("-larsenPremierTemps", 0, out int premierTemps) || !Entier("-larsenMesures", -1, out int mesures))
            {
                Sortir(CODE_ARGUMENT, "MORCEAU DÉPOSÉ : -larsenPremierTemps et -larsenMesures prennent un nombre entier");
                return;
            }
            var couches = AssetDatabase.LoadAssetAtPath<ReglagesDesCouches>(CHEMIN_DES_COUCHES);
            if (couches == null)
            {
                Sortir(CODE_ARGUMENT, "MORCEAU DÉPOSÉ : les réglages des couches ne sont pas à " + CHEMIN_DES_COUCHES);
                return;
            }
            var releve = ImporterLeDossier(dossier, DOSSIER_DES_MORCEAUX, CHEMIN_DU_MORCEAU_DES_SALLES, couches.tempsParMesure, premierTemps, mesures);
            Sortir(releve.Code, releve.Texte);
        }

        public static void Relever()
        {
            string demande = Argument("-larsenMorceau");
            Releve releve;
            if (demande == null)
            {
                releve = ReleverLaDonnee(AssetDatabase.LoadAssetAtPath<MorceauDesSalles>(CHEMIN_DU_MORCEAU_DES_SALLES), TempsParMesureLivres());
            }
            else
            {
                string dossier = DossierDemande(demande);
                if (dossier == null)
                {
                    Sortir(CODE_ARGUMENT, "MORCEAU DÉPOSÉ : « " + demande + " » n'est pas un dossier découpé (un nom se cherche dans " + DossierDeLaDecoupe + ")");
                    return;
                }
                releve = ReleverLeDossier(dossier, TempsParMesureLivres());
            }
            Sortir(releve.Code, releve.Texte);
        }

        static int TempsParMesureLivres()
        {
            var couches = AssetDatabase.LoadAssetAtPath<ReglagesDesCouches>(CHEMIN_DES_COUCHES);
            return couches != null ? couches.tempsParMesure : 0;
        }

        static string Argument(string nom)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, nom);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        // L'argument entier `nom`, ou `defaut` s'il manque ; faux s'il n'est pas un entier.
        static bool Entier(string nom, int defaut, out int valeur)
        {
            string texte = Argument(nom);
            valeur = defaut;
            return texte == null || int.TryParse(texte, NumberStyles.Integer, CultureInfo.InvariantCulture, out valeur);
        }

        // Le dossier découpé que l'argument nomme : un dossier qui existe, ou un nom de `musique/morceaux/` ; nul sinon.
        static string DossierDemande(string demande)
        {
            if (string.IsNullOrEmpty(demande)) return null;
            if (Directory.Exists(demande)) return Path.GetFullPath(demande);
            string parNom = Path.Combine(DossierDeLaDecoupe, demande);
            return Directory.Exists(parNom) ? parNom : null;
        }

        // Imprime `texte` au journal et sort avec `code` en mode sans écran.
        static void Sortir(int code, string texte)
        {
            if (code == CODE_ACCEPTE) Debug.Log(texte);
            else Debug.LogError(texte);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        // ------------------------------- le relevé

        // Relève le dossier découpé `dossier`, sa boucle partant au temps `premierTemps` et durant `mesures` mesures
        // (-1 : toutes celles que le morceau tient après ce temps).
        public static Releve ReleverLeDossier(string dossier, int tempsParMesure, int premierTemps = 0, int mesures = -1)
        {
            var noms = PistesDuMorceau.Noms;
            var pistes = new PisteDeposee[noms.Count];
            string illisible = null;
            for (int i = 0; i < noms.Count; i++)
            {
                string chemin = Path.Combine(dossier, noms[i] + EXTENSION);
                if (!File.Exists(chemin))
                {
                    pistes[i] = PisteDeposee.Absente(noms[i]);
                    continue;
                }
                try
                {
                    var enTete = FichierWav.LireEnTete(chemin);
                    pistes[i] = new PisteDeposee(noms[i], true, enTete.Trames, enTete.Frequence, enTete.Canaux);
                }
                catch (FichierWavRefuse e)
                {
                    pistes[i] = PisteDeposee.Absente(noms[i]);
                    if (illisible == null) illisible = "la piste « " + noms[i] + " » est illisible : " + e.Message;
                }
            }
            string carte = Path.Combine(dossier, NOM_DE_LA_CARTE);
            string texteDeLaCarte = File.Exists(carte) ? File.ReadAllText(carte, Encoding.UTF8) : null;
            string nom = new DirectoryInfo(dossier).Name;
            return Juger(nom, dossier, pistes, texteDeLaCarte, premierTemps, mesures, tempsParMesure, illisible);
        }

        // Relève le morceau déposé que la donnée des salles nomme ; aucun : la synthèse joue, et c'est dit.
        public static Releve ReleverLaDonnee(MorceauDesSalles donnee, int tempsParMesure)
        {
            var morceau = donnee != null ? donnee.morceau : null;
            if (morceau == null)
                return new Releve { AucunMorceau = true, Texte = HorlogeDuMorceau.AUCUN_MORCEAU_DEPOSE };
            return ReleverLeMorceau(morceau, tempsParMesure);
        }

        // Relève un morceau déposé du projet comme le jeu le lit : ses clips, sa carte, son premier temps et ses mesures.
        public static Releve ReleverLeMorceau(MorceauDepose morceau, int tempsParMesure)
        {
            if (morceau == null) throw new ArgumentNullException(nameof(morceau));
            var noms = PistesDuMorceau.Noms;
            var clips = morceau.Pistes();
            var pistes = new PisteDeposee[noms.Count];
            for (int i = 0; i < noms.Count; i++) pistes[i] = PisteDeposee.DuClip(noms[i], i < clips.Length ? clips[i] : null);
            string ou = AssetDatabase.GetAssetPath(morceau);
            return Juger(morceau.Nom, ou, pistes, morceau.carte != null ? morceau.carte.text : null, morceau.premierTemps, morceau.mesures, tempsParMesure, null);
        }

        // Le verdict et le texte du relevé. `mesures` à -1 : toutes celles que le morceau tient après le premier temps.
        static Releve Juger(string nom, string ou, IReadOnlyList<PisteDeposee> pistes, string texteDeLaCarte, int premierTemps, int mesures, int tempsParMesure, string illisible)
        {
            var releve = new Releve { Nom = nom, Pistes = pistes };
            if (mesures < 0) mesures = MesuresTenues(pistes, texteDeLaCarte, premierTemps, tempsParMesure);
            if (illisible != null) releve.Raison = illisible;
            else
            {
                try
                {
                    releve.Plan = BoucleDuMorceau.Verifier(pistes, texteDeLaCarte, premierTemps, mesures, tempsParMesure);
                }
                catch (MorceauDeposeRefuse e)
                {
                    releve.Raison = e.Message;
                }
            }

            var texte = new StringBuilder();
            Ligne(texte, "morceau", nom);
            Ligne(texte, "dossier", ou);
            Ligne(texte, "tempo", Tempo(texteDeLaCarte));
            if (releve.Plan != null)
            {
                var p = releve.Plan;
                Ligne(texte, "boucle", "depuis le temps " + p.PremierTemps + ", " + p.Mesures + " mesures de " + p.TempsParMesure + " temps, "
                    + Secondes(p.DureeEnSecondes) + " s (trames " + p.Debut + " à " + (p.Debut + p.Longueur) + ")");
            }
            else Ligne(texte, "boucle", "depuis le temps " + premierTemps + ", " + mesures + " mesures de " + tempsParMesure + " temps");
            foreach (var piste in pistes)
                Ligne(texte, piste.Nom, piste.Presente
                    ? piste.Frequence + " Hz, " + piste.Canaux + " canaux, " + piste.Trames + " trames (" + Secondes((double)piste.Trames / piste.Frequence) + " s)"
                    : "absente");
            texte.Append(releve.Accepte ? ACCEPTE : REFUSE + releve.Raison);
            releve.Texte = texte.ToString();
            return releve;
        }

        // Le plus grand nombre de mesures que la vérification accepte depuis le premier temps ; 0 quand elle refuse dès la
        // première, pour cette raison ou pour une autre.
        static int MesuresTenues(IReadOnlyList<PisteDeposee> pistes, string texteDeLaCarte, int premierTemps, int tempsParMesure)
        {
            int mesures = 0;
            while (true)
            {
                try
                {
                    BoucleDuMorceau.Verifier(pistes, texteDeLaCarte, premierTemps, mesures + 1, tempsParMesure);
                }
                catch (MorceauDeposeRefuse)
                {
                    return mesures;
                }
                mesures++;
            }
        }

        static string Tempo(string texteDeLaCarte)
        {
            if (texteDeLaCarte == null) return "aucune carte";
            try
            {
                var carte = CarteDesTemps.Lire(texteDeLaCarte);
                return carte.Tempo.ToString("0.###", CultureInfo.InvariantCulture) + " battements par minute, premier temps à "
                    + Secondes(carte.Decalage) + " s";
            }
            catch (CarteRefusee e)
            {
                return "carte refusée (" + e.Message + ")";
            }
        }

        static void Ligne(StringBuilder texte, string cle, string valeur) =>
            texte.Append(string.Format(CultureInfo.InvariantCulture, LARGEUR, cle)).Append(valeur).Append('\n');

        static string Secondes(double s) => s.ToString("F3", CultureInfo.InvariantCulture);

        // ------------------------------- l'import

        // Fait entrer le dossier découpé `source` dans le projet, sous `destination/<nom>/` (un chemin du projet,
        // `Assets/...`), et le nomme dans la donnée des salles `cheminDeLaDonnee` (créée si elle manque ; nul : aucune).
        // Rend le relevé ; refusé, rien n'est écrit dans le projet.
        public static Releve ImporterLeDossier(string source, string destination, string cheminDeLaDonnee, int tempsParMesure, int premierTemps = 0, int mesures = -1)
        {
            var releve = ReleverLeDossier(source, tempsParMesure, premierTemps, mesures);
            if (!releve.Accepte) return releve;

            string dossier = destination + "/" + releve.Nom;
            if (AssetDatabase.IsValidFolder(dossier)) AssetDatabase.DeleteAsset(dossier);
            CreerLeDossier(dossier);
            var fichiers = new List<string>();
            foreach (var nom in PistesDuMorceau.Noms) fichiers.Add(nom + EXTENSION);
            fichiers.Add(NOM_DE_LA_CARTE);
            foreach (var fichier in fichiers)
            {
                File.Copy(Path.Combine(source, fichier), Absolu(dossier + "/" + fichier), true);
                AssetDatabase.ImportAsset(dossier + "/" + fichier, ImportAssetOptions.ForceSynchronousImport);
            }
            foreach (var nom in PistesDuMorceau.Noms) RegleLaPiste(dossier + "/" + nom + EXTENSION);

            var morceau = ScriptableObject.CreateInstance<MorceauDepose>();
            morceau.nom = releve.Nom;
            morceau.premierTemps = releve.Plan.PremierTemps;
            morceau.mesures = releve.Plan.Mesures;
            morceau.percussions = Clip(dossier, PistesDuMorceau.Noms[0]);
            morceau.basse = Clip(dossier, PistesDuMorceau.Noms[1]);
            morceau.reste = Clip(dossier, PistesDuMorceau.Noms[2]);
            morceau.voix = Clip(dossier, PistesDuMorceau.Noms[3]);
            morceau.carte = AssetDatabase.LoadAssetAtPath<TextAsset>(dossier + "/" + NOM_DE_LA_CARTE);

            // Les clips importés se revérifient : un import qui changerait une longueur, une fréquence ou les canaux se voit.
            var importe = ReleverLeMorceau(morceau, tempsParMesure);
            if (!importe.Accepte || !MemesPistes(releve, importe, morceau))
            {
                UnityEngine.Object.DestroyImmediate(morceau);
                AssetDatabase.DeleteAsset(dossier);
                releve.Raison = "les pistes importées ne sont pas celles du dossier (" + (importe.Raison ?? "canaux, longueur ou fréquence changés") + ")";
                releve.Plan = null;
                releve.Texte = releve.Texte.Substring(0, releve.Texte.LastIndexOf('\n') + 1) + REFUSE + releve.Raison;
                return releve;
            }
            AssetDatabase.CreateAsset(morceau, dossier + "/" + NOM_DE_LA_DONNEE);

            if (cheminDeLaDonnee != null)
            {
                var donnee = AssetDatabase.LoadAssetAtPath<MorceauDesSalles>(cheminDeLaDonnee);
                if (donnee == null)
                {
                    donnee = ScriptableObject.CreateInstance<MorceauDesSalles>();
                    AssetDatabase.CreateAsset(donnee, cheminDeLaDonnee);
                }
                donnee.morceau = morceau;
                EditorUtility.SetDirty(donnee);
            }
            AssetDatabase.SaveAssets();
            return releve;
        }

        // Les clips importés ont les canaux, la longueur et la fréquence que les en-têtes disaient.
        static bool MemesPistes(Releve releve, Releve importe, MorceauDepose morceau)
        {
            var clips = morceau.Pistes();
            for (int i = 0; i < clips.Length; i++)
            {
                var avant = releve.Pistes[i];
                if (clips[i] == null || clips[i].frequency != avant.Frequence || clips[i].samples != avant.Trames || clips[i].channels != avant.Canaux) return false;
            }
            return importe.Plan != null && importe.Plan.Debut == releve.Plan.Debut && importe.Plan.Longueur == releve.Plan.Longueur;
        }

        static AudioClip Clip(string dossier, string piste) => AssetDatabase.LoadAssetAtPath<AudioClip>(dossier + "/" + piste + EXTENSION);

        // Une piste jouée telle qu'elle est déposée : sa fréquence et ses canaux gardés, en PCM, décompressée au
        // chargement (le jeu y lit sa boucle), chargée avec la scène.
        static void RegleLaPiste(string chemin)
        {
            var importeur = (AudioImporter)AssetImporter.GetAtPath(chemin);
            importeur.forceToMono = false;
            importeur.loadInBackground = false;
            importeur.ambisonic = false;
            var reglage = importeur.defaultSampleSettings;
            reglage.loadType = AudioClipLoadType.DecompressOnLoad;
            reglage.compressionFormat = AudioCompressionFormat.PCM;
            reglage.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            reglage.preloadAudioData = true;
            importeur.defaultSampleSettings = reglage;
            importeur.SaveAndReimport();
        }

        // Crée le dossier du projet `chemin` (`Assets/...`) et ses parents qui manquent.
        static void CreerLeDossier(string chemin)
        {
            if (AssetDatabase.IsValidFolder(chemin)) return;
            int barre = chemin.LastIndexOf('/');
            string parent = chemin.Substring(0, barre);
            CreerLeDossier(parent);
            AssetDatabase.CreateFolder(parent, chemin.Substring(barre + 1));
        }

        // Le chemin sur le disque d'un chemin du projet.
        public static string Absolu(string cheminDuProjet) => Path.GetFullPath(Path.Combine(Application.dataPath, "..", cheminDuProjet));
    }
}
