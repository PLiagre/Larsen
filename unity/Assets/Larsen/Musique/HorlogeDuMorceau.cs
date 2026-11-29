using System;
using System.Collections.Generic;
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
    // L'horloge suit la musique entendue : à chaque image, la position que la source des tambours joue se compare à
    // celle que l'horloge annonce, et au-delà de `ecartDeRecalage` le départ se recale sur elle. Une pause du jeu, qui
    // arrête la source pendant que l'horloge audio continue, ne laisse donc pas l'anneau et le jugement décalés de la
    // musique.
    // Les couches (`couches`) : le morceau joue alors ses quatre pistes de synthèse, chacune sur sa source. Les
    // tambours restent sur la source de cet objet ; les trois autres couches ont chacune un objet enfant. Les quatre
    // clips ont la même longueur et partent par le même `PlayScheduled(depart)` ; aucune source n'est arrêtée ni
    // déplacée ensuite. Une couche se ferme par son gain (`GainDeLaCouche`), qui suit le plan des couches : le
    // départ du plan se transmet à chaque gain quand le morceau part et quand l'horloge se recale. Des couches
    // refusées sont dites, et le morceau joue ses tambours seuls, comme sans couches.
    [RequireComponent(typeof(AudioSource))]
    public sealed class HorlogeDuMorceau : MonoBehaviour
    {
        public ReglagesDuTemps reglages;
        [Tooltip("les couches du morceau et le combo qui les ouvre ; sans elles, le morceau joue ses tambours seuls")]
        public ReglagesDesCouches couches;

        LectureDuMorceau lecture;
        readonly List<AudioClip> clips = new List<AudioClip>();
        readonly List<AudioSource> audios = new List<AudioSource>();
        readonly List<ISortieDuMorceau> sorties = new List<ISortieDuMorceau>();
        readonly List<GainDeLaCouche> gains = new List<GainDeLaCouche>();
        CouchesDuMorceau plan;

        public bool Joue => lecture != null;
        // Le morceau joue et son premier échantillon est passé.
        public bool Commence => lecture != null && lecture.Commence;
        public ISourceAudio Source { get; private set; }
        public MorceauDeSynthese Morceau { get; private set; }
        // Les quatre pistes du morceau en couches ; null quand il joue ses tambours seuls.
        public PistesDuMorceau Pistes { get; private set; }
        // Le clip des tambours, celui de la source de cet objet.
        public AudioClip Clip => clips.Count > 0 ? clips[0] : null;
        public IReadOnlyList<AudioClip> Clips => clips;
        public IReadOnlyList<ISortieDuMorceau> Sorties => sorties;
        public IReadOnlyList<GainDeLaCouche> Gains => gains;
        // Le plan des couches ; null quand le morceau joue ses tambours seuls.
        public CouchesDuMorceau PlanDesCouches => plan;
        public Horloge Horloge => lecture?.Horloge;
        public JugeDuTemps Juge => lecture?.Juge;
        // Les échantillons joués depuis le premier du morceau ; zéro tant qu'il n'est pas parti.
        public long EchantillonsJoues => lecture != null ? lecture.EchantillonsJoues : 0;
        // L'instant de l'horloge audio où le premier échantillon du morceau joue ; -1 tant qu'il n'est pas programmé.
        public double Depart => lecture != null ? lecture.Depart : -1;

        // Ce qui fabrique la sortie de chaque couche, d'après son numéro et sa source ; une source d'Unity par défaut. Un
        // test la remplace par une sortie simulée.
        public Func<int, AudioSource, ISortieDuMorceau> FabriqueDesSorties;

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

        void Update() => Actualiser();

        // Ce que le morceau fait à chaque image : il recale son horloge sur la musique que joue la source des tambours.
        // Rend l'écart rattrapé, en échantillons ; 0 si rien n'a bougé.
        public long Actualiser()
        {
            if (sorties.Count == 0 || !sorties[0].Joue) return 0;
            return Recaler(sorties[0].Position);
        }

        // Recale l'horloge sur la musique entendue : `positionDeLaMusique` est l'échantillon que la source des tambours
        // joue dans la boucle. Rend l'écart rattrapé, en échantillons ; 0 si l'horloge suivait déjà la musique. Un
        // recalage se transmet aux gains des couches.
        public long Recaler(long positionDeLaMusique)
        {
            if (lecture == null || Clip == null || reglages == null) return 0;
            long seuil = (long)Math.Round(reglages.ecartDeRecalage * lecture.Horloge.Frequence);
            long ecart = lecture.Recaler(positionDeLaMusique, Clip.samples, seuil);
            if (ecart != 0) BrancherLesGains();
            return ecart;
        }

        // Fait taire le morceau : chaque source s'arrête, l'horloge reste où elle est.
        public void Taire()
        {
            foreach (var sortie in sorties) sortie.Arreter();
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
            double depart = source.TempsDsp + reglages.delaiDuDepart;
            lecture = new LectureDuMorceau(source, Morceau.Carte, depart);
            PreparerLesCouches(source, frequence);

            var pistes = Pistes != null ? Pistes.Couches : new[] { Morceau.Echantillons };
            for (int c = 0; c < pistes.Count; c++)
            {
                var clip = AudioClip.Create(c == 0 ? "Morceau de synthèse" : "Couche " + PistesDuMorceau.Noms[c], pistes[c].Length, 1, frequence, false);
                clip.SetData(pistes[c], 0);
                clips.Add(clip);
                var audio = SourceDeLaCouche(c);
                audios.Add(audio);
                sorties.Add(FabriqueDesSorties != null ? FabriqueDesSorties(c, audio) : new SortieAudio(audio));
            }
            BrancherLesGains();
            // Toutes les couches partent ensemble, au même instant de l'horloge audio.
            for (int c = 0; c < sorties.Count; c++) sorties[c].Programmer(clips[c], depart);
            return true;
        }

        // Fabrique les pistes et le plan des couches, si le morceau en a ; des couches refusées le laissent à ses
        // tambours seuls.
        void PreparerLesCouches(ISourceAudio source, int frequence)
        {
            Pistes = null;
            plan = null;
            if (couches == null) return;
            try
            {
                var pistes = CouchesDeSynthese.Fabriquer(couches.Recette(reglages.Recette()), frequence);
                int tampon = source is ITamponDeMixage t ? t.Tampon : SourceAudioDuJeu.TamponDeLaSortie();
                long marge = (long)couches.tamponsDAvance * tampon;
                long rampe = (long)Math.Round(couches.rampeDesCouches * frequence);
                plan = new CouchesDuMorceau(lecture.Horloge, couches.tempsParMesure, pistes.Couches.Count, couches.CouchesAuDepart(), marge, rampe);
                Pistes = pistes;
            }
            catch (ArgumentException e)
            {
                plan = null;
                Debug.LogError("MORCEAU : les couches de " + couches.name + " sont refusées (" + e.Message + ") ; le morceau joue ses tambours seuls");
            }
        }

        // La source de la couche `c` : celle de cet objet pour les tambours, celle d'un objet enfant pour les autres,
        // fabriqué au premier départ et repris aux suivants.
        AudioSource SourceDeLaCouche(int c)
        {
            var principale = GetComponent<AudioSource>();
            if (c == 0) return principale;
            string nom = "Couche " + PistesDuMorceau.Noms[c];
            var enfant = transform.Find(nom);
            if (enfant == null)
            {
                var objet = new GameObject(nom, typeof(AudioSource));
                objet.transform.SetParent(transform, false);
                enfant = objet.transform;
            }
            var audio = enfant.GetComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.volume = principale.volume;
            return audio;
        }

        // Transmet le plan et le départ au gain de chaque source ; sans plan, les gains se débranchent et laissent
        // passer le son.
        void BrancherLesGains()
        {
            if (plan == null)
            {
                foreach (var gain in gains) gain.Debrancher();
                return;
            }
            if (gains.Count == 0)
            {
                foreach (var audio in audios)
                {
                    var gain = audio.GetComponent<GainDeLaCouche>();
                    gains.Add(gain != null ? gain : audio.gameObject.AddComponent<GainDeLaCouche>());
                }
            }
            for (int c = 0; c < gains.Count; c++) gains[c].Brancher(plan, c, lecture.Depart);
        }

        void Arreter()
        {
            foreach (var sortie in sorties) sortie.Arreter();
            foreach (var gain in gains)
                if (gain != null) gain.Debrancher();
            foreach (var audio in audios)
                if (audio != null && clips.Contains(audio.clip)) audio.clip = null;
            foreach (var clip in clips)
            {
                if (clip == null) continue;
                if (Application.isPlaying) Destroy(clip);
                else DestroyImmediate(clip);
            }
            sorties.Clear();
            gains.Clear();
            audios.Clear();
            clips.Clear();
            lecture = null;
            plan = null;
            Pistes = null;
        }

        void OnDestroy() => Arreter();
    }
}
