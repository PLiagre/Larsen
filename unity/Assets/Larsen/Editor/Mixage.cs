using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using Larsen.Coeur;
using UnityEditor;
using UnityEngine;

namespace Larsen
{
    // Le relevé du mixage, et ce qu'il mesure :
    //   Unity -batchmode -projectPath unity -executeMethod Larsen.Mixage.Relever
    // Codes de sortie : 0 accepté ; 1 sous la marge (un son de coup sous `margeDesCoupsSurLaMusique`, un sifflement ou
    // l'ennemi touché à moins de `ecartSousLeClaquement` sous son claquement, une crête au-delà de
    // `creteMaximaleDeLaMusique`, un son de coup muet, sans clip ni repli, un morceau qui ne se mesure pas) ; 2 une donnée
    // livrée manque.
    //   - Le morceau mesuré est celui que jouent les salles : le morceau déposé que nomme la donnée des salles, coupé à sa
    //     boucle comme le jeu le coupe ; sans lui, ou refusé, la synthèse fabriquée depuis les réglages livrés, à
    //     `FREQUENCE_DE_LA_SYNTHESE`. Ses quatre pistes sont toutes ouvertes et sommées, au niveau de la musique.
    //   - Sa crête est celle de cette somme ; le niveau de la musique est la valeur efficace de sa mesure la plus forte.
    //   - Chaque son de coup se mesure une fois par usage (`Usages`) : chaque ligne d'impact des réglages du héros, la chute
    //     de l'ennemi, chaque sifflement et l'ennemi touché, à leur volume, et chaque geste pressé qui fait partir sa banque
    //     (`HabilleurStudio.SONS_DES_GESTES`), à pleine échelle ; chaque variation de la banque qui joue vraiment
    //     (`HabilleurStudio.SonQuiJoue` : la sienne, ou son repli tant qu'elle n'a aucun clip), lue dans son clip importé.
    //     Une banque vide qui joue son repli s'imprime « attend le Studio, joue <repli> », sans faute ; sans repli,
    //     « attend le Studio, muet », une faute pour un son jugé sur la musique. Son niveau est la valeur efficace de ses
    //     `dureeDuNiveau` premières secondes, portée par son volume et le niveau des coups ; sa marge, ce niveau moins celui
    //     de la musique. Les claquements, la chute et les gestes pressés tiennent la marge sur la musique ; un sifflement et
    //     l'ennemi touché n'en ont pas, et sonnent au moins `ecartSousLeClaquement` sous la plus faible variation du
    //     claquement de leur coup. La hauteur d'une ligne n'y entre pas.
    //   - Les notes d'annonce des ennemis, de synthèse, sont imprimées « non jugées » : aucun son ne les remplace encore.
    // Les fonctions qui font le travail prennent leurs données en paramètres : un test mesure un catalogue, une musique ou
    // un mixage changés.
    public static class Mixage
    {
        public const string CHEMIN_DU_HEROS = "Assets/Larsen/Heros/ReglagesDuHeros.asset";
        public const string CHEMIN_DU_TEMPS = "Assets/Larsen/Musique/ReglagesDuTemps.asset";
        public const string CHEMIN_DES_ENNEMIS = "Assets/Larsen/Ennemis/CatalogueDesEnnemis.asset";
        public const string CHEMIN_DU_MIXAGE = "Assets/Larsen/Musique/Resources/ReglagesDuMixage.asset";
        public const string CHEMIN_DU_CATALOGUE = CatalogueDesAssetsStudio.CHEMIN_ASSET;

        public const int CODE_ACCEPTE = 0;
        public const int CODE_SOUS_LA_MARGE = 1;
        public const int CODE_DONNEE_ABSENTE = 2;

        // La fréquence à laquelle la synthèse se fabrique pour être mesurée : celle de la sortie audio du jeu.
        public const int FREQUENCE_DE_LA_SYNTHESE = 48000;

        public const string ACCEPTE = "accepté";
        public const string SOUS_LA_MARGE = "sous la marge : ";
        public const string NON_JUGEE = "non jugée";
        public const string NOTE_DE_SYNTHESE = "note de synthèse";
        // L'usage d'une banque qui part à la pression d'un geste.
        public const string GESTE_PRESSE = "geste pressé";

        // L'écart toléré entre le volume d'une source et le niveau de sa famille.
        const float TOLERANCE_DU_VOLUME = 1e-4f;

        static readonly CultureInfo CHIFFRES = CultureInfo.InvariantCulture;

        public const string ATTEND_LE_STUDIO = "attend le Studio, ";
        public const string JOUE = "joue ";
        public const string MUET = "muet";
        public const string AUCUN_CLIP = "aucun clip";

        // Ce qu'est un usage, et sur quoi il se juge : un claquement (une ligne d'impact), la chute d'un ennemi et un geste
        // pressé passent au-dessus de la musique ; un sifflement et l'ennemi touché sonnent sous le claquement de leur coup.
        public enum GenreDUsage { Claquement, Chute, Geste, Sifflement, Toucher }

        // Un usage d'une banque de coups : ce qui la fait partir, à quel volume, la ligne de son entière, repli compris, telle
        // que l'habilleur la joue, son genre, et, pour un usage jugé sous le claquement, les claquements sous lesquels il
        // sonne (le plus faible compte).
        public struct Usage
        {
            public string Banque;
            public string Nom;
            public float Volume;
            public LigneDeSon Ligne;
            public GenreDUsage Genre;
            public string[] SousLe;

            public bool SurLaMusique => Genre != GenreDUsage.Sifflement && Genre != GenreDUsage.Toucher;
        }

        // Le morceau mesuré : ses pistes entrelacées, toutes de même longueur, et la carte que le jeu lui fait suivre.
        public sealed class MusiqueMesuree
        {
            public string Nom;
            public IReadOnlyList<float[]> Pistes;
            public int Canaux;
            public int Frequence;
            public CarteDesTemps Carte;
            public int TempsParMesure;
            // Ce que le relevé dit du morceau avant de le mesurer (un morceau déposé refusé) ; nul sinon.
            public string Remarque;
        }

        // Un son mesuré : la banque qui joue, celle que sa ligne nomme, son usage, son clip, son niveau et sa marge en
        // décibels ; pour un usage jugé sous le claquement, ce claquement et l'écart du son sous lui ; ce qu'il attend du
        // Studio, quand sa banque est vide.
        public sealed class SonMesure
        {
            public string Banque;
            public string BanqueDeLaLigne;
            public string Usage;
            public string Clip;
            // Le clip importé mesuré ; nul pour une note de synthèse et pour un usage muet.
            public AudioClip ClipMesure;
            public double Niveau;
            public double Marge;
            // Vrai pour un son jugé sur la musique ; faux pour une note d'annonce, imprimée « non jugée », un usage jugé sous
            // le claquement et un usage muet.
            public bool Juge;
            // Le claquement sous lequel il sonne, et son écart sous la plus faible variation de ce claquement ; nul et NaN
            // sinon.
            public string SousLe;
            public double EcartSousLeClaquement = double.NaN;
            // « attend le Studio, joue <repli> » ou « attend le Studio, muet » quand sa banque n'a aucun clip ; nul sinon.
            public string Attente;
        }

        // Ce que le relevé a vu, son verdict et son code de sortie.
        public sealed class Releve
        {
            public string Morceau;
            public string Remarque;
            public double Crete;
            public double CreteMaximale;
            public int Mesure = -1;
            public double NiveauDeLaMesure = double.NegativeInfinity;
            public double MargeVoulue;
            public readonly List<SonMesure> Sons = new List<SonMesure>();
            public readonly List<string> Fautes = new List<string>();
            public bool Accepte => Fautes.Count == 0;
            public int Code => Accepte ? CODE_ACCEPTE : CODE_SOUS_LA_MARGE;

            public string Texte()
            {
                var t = new StringBuilder();
                t.AppendLine("MIXAGE : le relevé du mixage");
                Ligne(t, "morceau", Morceau);
                if (Remarque != null) Ligne(t, "", Remarque);
                Ligne(t, "crête", Nombre(Crete, "F3") + " (au plus " + Nombre(CreteMaximale, "F3") + ")");
                Ligne(t, "mesure", Mesure >= 0 ? "la plus forte, " + Mesure + " : " + Decibels(NiveauDeLaMesure) : "aucune");
                Ligne(t, "marge voulue", Decibels(MargeVoulue));
                foreach (var son in Sons)
                {
                    string jugement = son.SousLe != null
                        ? "sous " + son.SousLe + " de " + Decibels(son.EcartSousLeClaquement)
                        : son.ClipMesure == null && son.Attente != null ? "" : "marge " + Decibels(son.Marge) + (son.Juge ? "" : "   " + NON_JUGEE);
                    t.AppendLine(string.Format(CHIFFRES, "{0,-14} {1,-30} {2,-34} niveau {3,9}   {4}{5}",
                        son.BanqueDeLaLigne ?? son.Banque, son.Usage, son.Clip, Decibels(son.Niveau), jugement, son.Attente != null ? "   " + son.Attente : ""));
                }
                t.Append(Accepte ? ACCEPTE : SOUS_LA_MARGE + Fautes.Count + " faute(s)");
                foreach (var faute in Fautes) t.Append("\n  - ").Append(faute);
                return t.ToString();
            }

            static void Ligne(StringBuilder t, string cle, string valeur) => t.AppendLine(string.Format(CHIFFRES, "{0,-15}{1}", cle, valeur));
        }

        // ------------------------------- la commande

        public static void Relever()
        {
            var heros = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(CHEMIN_DU_HEROS);
            var temps = AssetDatabase.LoadAssetAtPath<ReglagesDuTemps>(CHEMIN_DU_TEMPS);
            var couches = AssetDatabase.LoadAssetAtPath<ReglagesDesCouches>(MorceauxDeposes.CHEMIN_DES_COUCHES);
            var mixage = AssetDatabase.LoadAssetAtPath<ReglagesDuMixage>(CHEMIN_DU_MIXAGE);
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesAssetsStudio>(CHEMIN_DU_CATALOGUE);
            var ennemis = AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(CHEMIN_DES_ENNEMIS);
            var salles = AssetDatabase.LoadAssetAtPath<MorceauDesSalles>(MorceauxDeposes.CHEMIN_DU_MORCEAU_DES_SALLES);
            var manquants = new List<string>();
            if (heros == null) manquants.Add(CHEMIN_DU_HEROS);
            if (temps == null) manquants.Add(CHEMIN_DU_TEMPS);
            if (couches == null) manquants.Add(MorceauxDeposes.CHEMIN_DES_COUCHES);
            if (mixage == null) manquants.Add(CHEMIN_DU_MIXAGE);
            if (catalogue == null) manquants.Add(CHEMIN_DU_CATALOGUE);
            if (manquants.Count > 0)
            {
                Sortir(CODE_DONNEE_ABSENTE, "MIXAGE : des données livrées manquent : " + string.Join(", ", manquants));
                return;
            }
            var releve = Mesurer(MusiqueDesSalles(temps, couches, salles != null ? salles.morceau : null), catalogue, heros, mixage, ennemis);
            Sortir(releve.Code, releve.Texte());
        }

        // Imprime `texte` au journal et sort avec `code` en mode sans écran.
        static void Sortir(int code, string texte)
        {
            if (code == CODE_ACCEPTE) Debug.Log(texte);
            else Debug.LogError(texte);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        // ------------------------------- ce qui se mesure

        // Les usages des banques de coups, chacun tel que l'habilleur le joue (sous les plafonds des réglages du héros, le
        // sifflement sans repli quand les sifflements d'emprunt sont muets) :
        //   - les claquements : chaque ligne d'impact de tête de `heros`, dans l'ordre de ses champs, puis celle de chaque coup
        //     de la suite (`suiteDeLAttaque[0].impact`…) et du coup de dash (`coupDeDash.impact`) ;
        //   - la chute d'un ennemi (`sonDeLEnnemiTombe`) ;
        //   - chaque geste pressé qui fait partir sa banque, à pleine échelle ;
        //   - le sifflement de chaque coup de la suite, du coup de dash et de la spéciale, sous le claquement de son coup ;
        //   - l'ennemi touché (`sonDeLEnnemiTouche`), sous les claquements des coups portés (la suite, le coup de dash, la
        //     spéciale, l'ultime) : il suit chacun d'eux.
        public static List<Usage> Usages(ReglagesDuHeros heros)
        {
            var usages = new List<Usage>();
            var portes = new List<string>();
            foreach (var champ in typeof(ReglagesDuHeros).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (champ.FieldType != typeof(ImpactDUnCoup)) continue;
                Ajouter(usages, heros, champ.Name, ((ImpactDUnCoup)champ.GetValue(heros)).Son, GenreDUsage.Claquement);
                if (champ.Name == nameof(ReglagesDuHeros.impactDeLaSpeciale) || champ.Name == nameof(ReglagesDuHeros.impactDeLUltime)) portes.Add(champ.Name);
            }
            var suite = heros.suiteDeLAttaque ?? new CoupDeLaSuite[0];
            for (int i = 0; i < suite.Length; i++)
            {
                string nom = "suiteDeLAttaque[" + i + "].impact";
                Ajouter(usages, heros, nom, suite[i].impact.Son, GenreDUsage.Claquement);
                portes.Add(nom);
            }
            const string IMPACT_DU_DASH = "coupDeDash.impact";
            Ajouter(usages, heros, IMPACT_DU_DASH, heros.coupDeDash.impact.Son, GenreDUsage.Claquement);
            portes.Add(IMPACT_DU_DASH);
            Ajouter(usages, heros, nameof(ReglagesDuHeros.sonDeLEnnemiTombe), heros.sonDeLEnnemiTombe, GenreDUsage.Chute);
            foreach (var banque in HabilleurStudio.SONS_DES_GESTES)
                usages.Add(new Usage { Banque = banque, Nom = GESTE_PRESSE, Volume = 1, Ligne = new LigneDeSon { banque = banque, volume = 1, hauteur = 1 }, Genre = GenreDUsage.Geste });
            for (int i = 0; i < suite.Length; i++)
                Ajouter(usages, heros, "suiteDeLAttaque[" + i + "].sifflement", heros.SifflementQuiJoue(suite[i].sifflement), GenreDUsage.Sifflement, "suiteDeLAttaque[" + i + "].impact");
            Ajouter(usages, heros, "coupDeDash.sifflement", heros.SifflementQuiJoue(heros.coupDeDash.sifflement), GenreDUsage.Sifflement, IMPACT_DU_DASH);
            Ajouter(usages, heros, nameof(ReglagesDuHeros.sifflementDeLaSpeciale), heros.SifflementQuiJoue(heros.sifflementDeLaSpeciale), GenreDUsage.Sifflement, nameof(ReglagesDuHeros.impactDeLaSpeciale));
            Ajouter(usages, heros, nameof(ReglagesDuHeros.sonDeLEnnemiTouche), heros.sonDeLEnnemiTouche, GenreDUsage.Toucher, portes.ToArray());
            return usages;
        }

        // L'usage `nom` de `ligne`, sous les plafonds des réglages `heros`, de genre `genre`, jugé sous les claquements
        // `sousLe` s'il en a.
        static void Ajouter(List<Usage> usages, ReglagesDuHeros heros, string nom, LigneDeSon ligne, GenreDUsage genre, params string[] sousLe)
        {
            var bornee = heros.SonBorne(ligne);
            usages.Add(new Usage { Banque = bornee.banque, Nom = nom, Volume = bornee.volume, Ligne = bornee, Genre = genre, SousLe = sousLe });
        }

        // Le morceau que jouent les salles : `depose` coupé à sa boucle s'il est accepté ; la synthèse des réglages livrés
        // sinon, avec la raison du refus en remarque.
        public static MusiqueMesuree MusiqueDesSalles(ReglagesDuTemps temps, ReglagesDesCouches couches, MorceauDepose depose)
        {
            string remarque = null;
            if (depose != null)
            {
                try
                {
                    return MusiqueDeposee(depose, couches.tempsParMesure);
                }
                catch (MorceauDeposeRefuse e)
                {
                    remarque = "le morceau déposé " + depose.Nom + " est refusé (" + e.Message + ") : la synthèse joue";
                }
            }
            var pistes = CouchesDeSynthese.Fabriquer(couches.Recette(temps.Recette()), FREQUENCE_DE_LA_SYNTHESE);
            return new MusiqueMesuree
            {
                Nom = "la synthèse des salles, " + pistes.Couches.Count + " pistes à " + FREQUENCE_DE_LA_SYNTHESE + " Hz",
                Pistes = pistes.Couches,
                Canaux = 1,
                Frequence = FREQUENCE_DE_LA_SYNTHESE,
                Carte = pistes.Carte,
                TempsParMesure = couches.tempsParMesure,
                Remarque = remarque,
            };
        }

        // Le morceau déposé, coupé à sa boucle comme le jeu la coupe ; refusé, avec sa raison.
        static MusiqueMesuree MusiqueDeposee(MorceauDepose depose, int tempsParMesure)
        {
            var boucle = BoucleDuMorceau.Decouper(depose, tempsParMesure);
            try
            {
                var pistes = new List<float[]>();
                foreach (var clip in boucle.Clips)
                {
                    var donnees = Echantillons(clip);
                    if (donnees == null) throw new MorceauDeposeRefuse("la piste " + clip.name + " ne se lit pas");
                    pistes.Add(donnees);
                }
                return new MusiqueMesuree
                {
                    Nom = "le morceau déposé " + depose.Nom + ", " + pistes.Count + " pistes à " + boucle.Frequence + " Hz, " + boucle.Clips[0].channels + " canaux",
                    Pistes = pistes,
                    Canaux = boucle.Clips[0].channels,
                    Frequence = boucle.Frequence,
                    Carte = boucle.Carte,
                    TempsParMesure = tempsParMesure,
                };
            }
            finally
            {
                boucle.Detruire();
            }
        }

        // Les échantillons entrelacés de `clip`, tels qu'il sonne : chargés s'il ne l'est pas ; nuls s'il ne se lit pas.
        public static float[] Echantillons(AudioClip clip)
        {
            if (clip == null) return null;
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            var donnees = new float[clip.samples * clip.channels];
            return clip.GetData(donnees, 0) ? donnees : null;
        }

        // Mesure `musique` à pleines couches au niveau de la musique de `mixage`, puis chaque variation de chaque usage des
        // banques de coups de `catalogue`, et les notes d'annonce des types de `ennemis` s'il est donné.
        public static Releve Mesurer(MusiqueMesuree musique, CatalogueDesAssetsStudio catalogue, ReglagesDuHeros heros, ReglagesDuMixage mixage, CatalogueDesEnnemis ennemis)
        {
            var releve = new Releve
            {
                Morceau = musique.Nom,
                Remarque = musique.Remarque,
                CreteMaximale = mixage.creteMaximaleDeLaMusique,
                MargeVoulue = mixage.margeDesCoupsSurLaMusique,
            };
            double efficaceDeLaMusique;
            try
            {
                releve.Crete = NiveauxDuSon.Crete(musique.Pistes, mixage.niveauDeLaMusique);
                var mesure = NiveauxDuSon.LaMesureLaPlusForte(musique.Pistes, musique.Canaux, musique.Frequence, musique.Carte, musique.TempsParMesure);
                releve.Mesure = mesure.Indice;
                efficaceDeLaMusique = mesure.Efficace;
                releve.NiveauDeLaMesure = NiveauxDuSon.Decibels(efficaceDeLaMusique * mixage.niveauDeLaMusique);
            }
            catch (ArgumentException e)
            {
                releve.Fautes.Add("le morceau ne se mesure pas : " + e.Message);
                return releve;
            }
            if (!(releve.Crete <= mixage.creteMaximaleDeLaMusique))
                releve.Fautes.Add("la crête du morceau à pleines couches est " + Nombre(releve.Crete, "F3") + ", au-delà de " + Nombre(mixage.creteMaximaleDeLaMusique, "F3"));

            // Les variations mesurées de chaque usage, par nom : les claquements y sont cherchés par les usages qui sonnent sous
            // eux.
            var mesures = new Dictionary<string, List<SonMesure>>();
            var sousLeClaquement = new List<Usage>();
            foreach (var usage in Usages(heros))
            {
                // La banque qui joue vraiment, comme l'habilleur la choisit : celle de la ligne, ou son repli tant qu'elle n'a
                // aucun clip. Rien ne joue : l'usage est muet, une faute pour un son jugé sur la musique.
                if (!HabilleurStudio.SonQuiJoue(catalogue, usage.Ligne, out string joue, out _))
                {
                    releve.Sons.Add(new SonMesure
                    {
                        Banque = usage.Banque,
                        BanqueDeLaLigne = usage.Banque,
                        Usage = usage.Nom,
                        Clip = AUCUN_CLIP,
                        Niveau = double.NegativeInfinity,
                        Marge = double.NegativeInfinity,
                        Attente = ATTEND_LE_STUDIO + MUET,
                    });
                    if (usage.SurLaMusique)
                        releve.Fautes.Add("la banque " + usage.Banque + " (" + usage.Nom + ") " + ATTEND_LE_STUDIO + MUET + " : un son de coup n'a aucun clip au catalogue" + (usage.Ligne.ARepli ? ", ni son repli " + usage.Ligne.repli : ", et pas de repli"));
                    continue;
                }
                string attente = joue == usage.Banque ? null : ATTEND_LE_STUDIO + JOUE + joue;
                var sons = new List<SonMesure>();
                foreach (var clip in catalogue.ClipsSon(joue))
                {
                    if (clip == null) continue;
                    var donnees = Echantillons(clip);
                    if (donnees == null)
                    {
                        releve.Fautes.Add("le clip " + clip.name + " de la banque " + joue + " ne se lit pas : il doit être décompressé au chargement");
                        continue;
                    }
                    double efficace = NiveauxDuSon.Efficace(donnees, clip.channels, clip.frequency, mixage.dureeDuNiveau);
                    double gain = usage.Volume * mixage.niveauDesCoups;
                    var son = new SonMesure
                    {
                        Banque = joue,
                        BanqueDeLaLigne = usage.Banque,
                        Usage = usage.Nom,
                        Clip = clip.name,
                        ClipMesure = clip,
                        Niveau = NiveauxDuSon.Decibels(efficace * gain),
                        Marge = NiveauxDuSon.Marge(efficace, gain, efficaceDeLaMusique, mixage.niveauDeLaMusique),
                        Juge = usage.SurLaMusique,
                        Attente = attente,
                    };
                    releve.Sons.Add(son);
                    sons.Add(son);
                    if (son.Juge && !(son.Marge >= mixage.margeDesCoupsSurLaMusique))
                        releve.Fautes.Add(son.Banque + " (" + son.Usage + ", " + son.Clip + ") ne dépasse la musique que de " + Decibels(son.Marge));
                }
                mesures[usage.Nom] = sons;
                if (!usage.SurLaMusique) sousLeClaquement.Add(usage);
            }

            // Un sifflement, et l'ennemi touché, sonnent sous le claquement de leur coup : leur variation la plus forte, au
            // moins `ecartSousLeClaquement` sous la plus faible variation du plus faible de leurs claquements. Un usage muet
            // n'a rien à juger ; un claquement muet est déjà une faute.
            foreach (var usage in sousLeClaquement)
            {
                var sons = mesures[usage.Nom];
                if (sons.Count == 0) continue;
                string sous = null;
                double plancher = double.PositiveInfinity;
                foreach (string claquement in usage.SousLe ?? new string[0])
                {
                    if (!mesures.TryGetValue(claquement, out var variations) || variations.Count == 0) continue;
                    double faible = variations.Min(v => v.Niveau);
                    if (faible < plancher)
                    {
                        plancher = faible;
                        sous = claquement;
                    }
                }
                if (sous == null) continue;
                foreach (var son in sons)
                {
                    son.SousLe = sous;
                    son.EcartSousLeClaquement = plancher - son.Niveau;
                }
                var plusFort = sons.OrderBy(s => s.EcartSousLeClaquement).First();
                if (!(plusFort.EcartSousLeClaquement >= mixage.ecartSousLeClaquement))
                    releve.Fautes.Add(plusFort.Banque + " (" + usage.Nom + ", " + plusFort.Clip + ") ne sonne que " + Decibels(plusFort.EcartSousLeClaquement) + " sous son claquement " + sous + ", au lieu de " + Decibels(mixage.ecartSousLeClaquement));
            }

            if (ennemis != null && ennemis.types != null)
            {
                foreach (var type in ennemis.types)
                {
                    if (type == null || !(type.dureeDuSon > 0)) continue;
                    var donnees = SonDeReussite.Fabriquer(type.RecetteDuSon(), FREQUENCE_DE_LA_SYNTHESE);
                    double efficace = NiveauxDuSon.Efficace(donnees, 1, FREQUENCE_DE_LA_SYNTHESE, mixage.dureeDuNiveau);
                    releve.Sons.Add(new SonMesure
                    {
                        Banque = type.type,
                        Usage = "l'annonce",
                        Clip = NOTE_DE_SYNTHESE,
                        Niveau = NiveauxDuSon.Decibels(efficace * mixage.niveauDesCoups),
                        Marge = NiveauxDuSon.Marge(efficace, mixage.niveauDesCoups, efficaceDeLaMusique, mixage.niveauDeLaMusique),
                        Juge = false,
                    });
                }
            }
            return releve;
        }

        // Les sources qui jouent hors du mixage : sans famille sur leur objet, ou à un autre volume que le niveau de leur
        // famille dans `mixage`. Une phrase par source.
        public static List<string> SourcesHorsDuMixage(IEnumerable<AudioSource> sources, ReglagesDuMixage mixage)
        {
            var fautes = new List<string>();
            foreach (var source in sources)
            {
                if (source == null) continue;
                var rangement = source.GetComponent<SourceDuMixage>();
                if (rangement == null)
                {
                    fautes.Add(Chemin(source.transform) + " joue sans famille");
                    continue;
                }
                float niveau = mixage.Niveau(rangement.Famille);
                if (Mathf.Abs(source.volume - niveau) > TOLERANCE_DU_VOLUME)
                    fautes.Add(Chemin(source.transform) + " joue à " + Nombre(source.volume, "F3") + " au lieu du niveau " + Nombre(niveau, "F3") + " de la famille " + rangement.Famille);
            }
            return fautes;
        }

        static string Chemin(Transform objet) => objet.parent == null ? objet.name : Chemin(objet.parent) + "/" + objet.name;

        static string Nombre(double valeur, string format) => valeur.ToString(format, CHIFFRES);

        static string Decibels(double valeur) => double.IsNegativeInfinity(valeur) ? "-inf dB" : valeur.ToString("F2", CHIFFRES) + " dB";
    }
}
