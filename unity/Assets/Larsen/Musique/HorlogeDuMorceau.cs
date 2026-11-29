using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Le morceau en scène : il fabrique la boucle de synthèse à la fréquence de la sortie audio, la programme sur
    // l'horloge audio (`PlayScheduled`) à un instant connu, et dit où en est le morceau en échantillons joués depuis
    // cet instant. Le temps du jeu se lit là : rien ici ne lit `Time` ni l'horloge du système. Le jugement d'un
    // geste passe par son `Juge`, sur l'horloge du cœur.
    // Sans sortie audio (fréquence nulle), le morceau ne part pas et le dit : aucun geste n'est alors sur le temps,
    // et chacun garde son effet normal. Avant le premier échantillon (le délai du départ), rien n'est jugé non plus.
    // L'horloge suit la musique entendue : à chaque image, la position que la source joue se compare à celle que
    // l'horloge annonce, et au-delà de `ecartDeRecalage` le départ se recale sur elle. Une pause du jeu, qui arrête la
    // source pendant que l'horloge audio continue, ne laisse donc pas l'anneau et le jugement décalés de la musique.
    [RequireComponent(typeof(AudioSource))]
    public sealed class HorlogeDuMorceau : MonoBehaviour
    {
        public ReglagesDuTemps reglages;

        LectureDuMorceau lecture;
        AudioClip clip;

        public bool Joue => lecture != null;
        // Le morceau joue et son premier échantillon est passé.
        public bool Commence => lecture != null && lecture.Commence;
        public ISourceAudio Source { get; private set; }
        public MorceauDeSynthese Morceau { get; private set; }
        public AudioClip Clip => clip;
        public Horloge Horloge => lecture?.Horloge;
        public JugeDuTemps Juge => lecture?.Juge;
        // Les échantillons joués depuis le premier du morceau ; zéro tant qu'il n'est pas parti.
        public long EchantillonsJoues => lecture != null ? lecture.EchantillonsJoues : 0;
        // L'instant de l'horloge audio où le premier échantillon du morceau joue ; -1 tant qu'il n'est pas programmé.
        public double Depart => lecture != null ? lecture.Depart : -1;

        PreferencesDuTemps preferences;

        // La fenêtre et le décalage du joueur, lus à la première demande dans son fichier de préférences.
        public PreferencesDuTemps Preferences
        {
            get
            {
                if (preferences == null && reglages != null) preferences = PreferencesDuTemps.Lire(reglages, PreferencesDuTemps.CheminDuJoueur);
                return preferences;
            }
        }

        // D'autres préférences que celles du fichier du joueur : un test, ou un écran qui les remplace.
        public void UtiliserLesPreferences(PreferencesDuTemps autres) => preferences = autres;

        // Juge un geste fait maintenant, à l'échantillon que l'horloge audio dit joué, avec la fenêtre et le décalage
        // du joueur. Faux si le morceau ne joue pas ou n'a pas commencé : le geste n'est alors pas sur le temps.
        public bool Juger(out GesteJuge geste)
        {
            var p = Preferences;
            if (lecture == null || !lecture.Commence || p == null)
            {
                geste = default;
                return false;
            }
            geste = lecture.Juge.Juger(lecture.EchantillonsJoues, p.DemiFenetreMs, p.DecalageMs);
            return true;
        }

        void Start()
        {
            if (!Joue) Demarrer(new SourceAudioDuJeu());
        }

        void Update()
        {
            var sortie = GetComponent<AudioSource>();
            if (sortie != null && sortie.isPlaying) Recaler(sortie.timeSamples);
        }

        // Recale l'horloge sur la musique entendue : `positionDeLaMusique` est l'échantillon que la source joue dans
        // la boucle. Rend l'écart rattrapé, en échantillons ; 0 si l'horloge suivait déjà la musique.
        public long Recaler(long positionDeLaMusique)
        {
            if (lecture == null || clip == null || reglages == null) return 0;
            long seuil = (long)System.Math.Round(reglages.ecartDeRecalage * lecture.Horloge.Frequence);
            return lecture.Recaler(positionDeLaMusique, clip.samples, seuil);
        }

        // Fabrique le morceau à la fréquence de `source` et le programme `delaiDuDepart` secondes plus loin sur son
        // horloge. Vrai si le morceau part.
        public bool Demarrer(ISourceAudio source)
        {
            if (reglages == null)
            {
                Debug.LogError("MORCEAU : aucun réglage du temps sur " + name);
                return false;
            }
            int frequence = source.Frequence;
            if (frequence <= 0)
            {
                Debug.LogError("MORCEAU : la sortie audio n'a pas de fréquence ; le morceau ne part pas");
                return false;
            }
            Arreter();
            Source = source;
            Morceau = MorceauDeSynthese.Fabriquer(reglages.Recette(), frequence);
            clip = AudioClip.Create("Morceau de synthèse", Morceau.Echantillons.Length, 1, frequence, false);
            clip.SetData(Morceau.Echantillons, 0);

            double depart = source.TempsDsp + reglages.delaiDuDepart;
            var sortie = GetComponent<AudioSource>();
            sortie.clip = clip;
            sortie.loop = true;
            sortie.playOnAwake = false;
            sortie.PlayScheduled(depart);
            lecture = new LectureDuMorceau(source, Morceau.Carte, depart);
            return true;
        }

        void Arreter()
        {
            var sortie = GetComponent<AudioSource>();
            if (sortie != null) sortie.Stop();
            lecture = null;
            if (clip == null) return;
            if (sortie != null && sortie.clip == clip) sortie.clip = null;
            if (Application.isPlaying) Destroy(clip);
            else DestroyImmediate(clip);
            clip = null;
        }

        void OnDestroy() => Arreter();
    }
}
