using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using Larsen.Coeur;
using UnityEditor;
using UnityEngine;

namespace Larsen
{
    // Le relevé du mixage, et ce qu'il mesure :
    //   Unity -batchmode -projectPath unity -executeMethod Larsen.Mixage.Relever
    // Codes de sortie : 0 accepté ; 1 sous la marge (un son de coup sous `margeDesCoupsSurLaMusique`, une crête au-delà de
    // `creteMaximaleDeLaMusique`, une banque de coups sans clip, un morceau qui ne se mesure pas) ; 2 une donnée livrée
    // manque.
    //   - Le morceau mesuré est celui que jouent les salles : le morceau déposé que nomme la donnée des salles, coupé à sa
    //     boucle comme le jeu le coupe ; sans lui, ou refusé, la synthèse fabriquée depuis les réglages livrés, à
    //     `FREQUENCE_DE_LA_SYNTHESE`. Ses quatre pistes sont toutes ouvertes et sommées, au niveau de la musique.
    //   - Sa crête est celle de cette somme ; le niveau de la musique est la valeur efficace de sa mesure la plus forte.
    //   - Chaque son de coup se mesure une fois par usage : chaque ligne d'impact des réglages du héros, à son volume, et
    //     chaque geste pressé qui fait partir sa banque (`HabilleurStudio.SONS_DES_GESTES`), à pleine échelle ; chaque
    //     variation de la banque qui joue vraiment (`HabilleurStudio.SonQuiJoue` : la sienne, ou son repli tant qu'elle n'a
    //     aucun clip), lue dans son clip importé. Son niveau est la valeur efficace de ses `dureeDuNiveau`
    //     premières secondes, portée par son volume et le niveau des coups ; sa marge, ce niveau moins celui de la musique.
    //     La hauteur d'une ligne n'y entre pas.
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

        // Un usage d'une banque de coups : ce qui la fait partir, à quel volume, et la ligne de son entière, repli compris.
        public struct Usage
        {
            public string Banque;
            public string Nom;
            public float Volume;
            public LigneDeSon Ligne;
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

        // Un son mesuré : sa banque, son usage, son clip, son niveau et sa marge en décibels.
        public sealed class SonMesure
        {
            public string Banque;
            public string Usage;
            public string Clip;
            // Le clip importé mesuré ; nul pour une note de synthèse.
            public AudioClip ClipMesure;
            public double Niveau;
            public double Marge;
            // Faux pour une note d'annonce : imprimée, jamais jugée.
            public bool Juge;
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
                    t.AppendLine(string.Format(CHIFFRES, "{0,-12} {1,-22} {2,-34} niveau {3,9}   marge {4,9}{5}",
                        son.Banque, son.Usage, son.Clip, Decibels(son.Niveau), Decibels(son.Marge), son.Juge ? "" : "   " + NON_JUGEE));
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

        // Les usages des banques de coups : chaque ligne d'impact de `heros`, à son volume, dans l'ordre de ses champs ; puis
        // chaque geste pressé qui fait partir sa banque, à pleine échelle.
        public static List<Usage> Usages(ReglagesDuHeros heros)
        {
            var usages = new List<Usage>();
            foreach (var champ in typeof(ReglagesDuHeros).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (champ.FieldType != typeof(ImpactDUnCoup)) continue;
                var ligne = (ImpactDUnCoup)champ.GetValue(heros);
                usages.Add(new Usage { Banque = ligne.banque, Nom = champ.Name, Volume = ligne.volume, Ligne = ligne.Son });
            }
            foreach (var banque in HabilleurStudio.SONS_DES_GESTES)
                usages.Add(new Usage { Banque = banque, Nom = GESTE_PRESSE, Volume = 1, Ligne = new LigneDeSon { banque = banque, volume = 1, hauteur = 1 } });
            return usages;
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

            foreach (var usage in Usages(heros))
            {
                // La banque qui joue vraiment : celle de la ligne, ou son repli tant qu'elle n'a aucun clip.
                if (!HabilleurStudio.SonQuiJoue(catalogue, usage.Ligne, out string joue, out _))
                {
                    releve.Fautes.Add("la banque " + usage.Banque + " (" + usage.Nom + ") n'a aucun clip au catalogue" + (usage.Ligne.ARepli ? ", ni son repli " + usage.Ligne.repli : ""));
                    continue;
                }
                var clips = catalogue.ClipsSon(joue);
                int mesures = 0;
                foreach (var clip in clips)
                {
                    if (clip == null) continue;
                    mesures++;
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
                        Usage = usage.Nom,
                        Clip = clip.name,
                        ClipMesure = clip,
                        Niveau = NiveauxDuSon.Decibels(efficace * gain),
                        Marge = NiveauxDuSon.Marge(efficace, gain, efficaceDeLaMusique, mixage.niveauDeLaMusique),
                        Juge = true,
                    };
                    releve.Sons.Add(son);
                    if (!(son.Marge >= mixage.margeDesCoupsSurLaMusique))
                        releve.Fautes.Add(son.Banque + " (" + son.Usage + ", " + son.Clip + ") ne dépasse la musique que de " + Decibels(son.Marge));
                }
                if (mesures == 0) releve.Fautes.Add("la banque " + usage.Banque + " (" + usage.Nom + ") n'a aucun clip au catalogue");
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
