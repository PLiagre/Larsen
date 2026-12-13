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
    // Le changement de morceau : `ChangerDeMorceau` quitte le morceau qui joue pour un morceau en sections (celui du
    // boss), `RevenirAuMorceauDesSalles` revient au morceau des salles. Le morceau quitté se tait, le nouveau part
    // `delaiDuDepart` plus loin sur une horloge neuve, dont les temps repartent de zéro : avant son premier échantillon,
    // rien n'est jugé. `NumeroDuMorceau` augmente à chaque changement, et ce qui retient un temps du morceau le lit pour
    // l'oublier. Les échantillons joués par les morceaux quittés, comptés à l'instant du changement, s'ajoutent à ceux du
    // morceau en cours (`EchantillonsDeTousLesMorceaux`) : une durée comptée de part et d'autre ne perd ni ne gagne rien.
    // Le nouveau plan des couches part sur les couches voulues de l'ancien.
    // Le morceau du lieu (`MorceauDuLieu`) : celui que le lieu choisi fait jouer hors du boss, un morceau en sections, ou
    // aucun pour le morceau des salles. `ChoisirLeMorceauDuLieu` le prend : avant le départ, `Demarrer` le joue dès la
    // première note ; tant qu'aucun morceau n'a fait entendre un échantillon, le morceau repart dessus ; ensuite, il y
    // passe par le changement de morceau. `RevenirAuMorceauDuLieu` y revient après le boss.
    // Le morceau en sections joue une source par section et par couche, seize pour quatre sections : la source de cet
    // objet joue les percussions de la première section, et chaque autre a un objet enfant nommé « <section> <piste> »,
    // fabriqué au premier départ et repris aux suivants. Toutes partent par le même `PlayScheduled(depart)` et ne
    // s'arrêtent jamais : une section se tait par son gain, comme une couche. Une source s'entend quand sa couche est
    // ouverte et que sa section est celle du plan des sections (`DemanderLaSection`). Les clips ont tous la longueur
    // d'une section, celle sur laquelle l'horloge se recale.
    // Le morceau déposé (`ChoisirLeMorceauDesSalles`) : un morceau découpé que la donnée de `Resources`
    // (`MorceauDesSalles`) nomme, lue au `Start`. Accepté, il remplace la synthèse comme morceau des salles : ses quatre
    // pistes, coupées à sa boucle (`BoucleDuMorceau`), jouent chacune sur sa source, en stéréo, à leur fréquence, et
    // partent par le même `PlayScheduled(depart)` ; l'horloge suit la carte de la boucle, à la fréquence de la sortie,
    // et se recale sur la position du clip des percussions ramenée à cette fréquence. Les couches s'y ferment par leur
    // gain, comme celles de la synthèse. Au retour du boss, il repart au début de sa boucle. Vide, la synthèse joue et
    // le journal le dit une fois ; refusé, ou sans les réglages des couches, il est dit, et la synthèse joue.
    // Chaque source du morceau, celle de cet objet comme celle de chaque enfant, est rangée dans la famille de la musique
    // (`SourceDuMixage`) quand le morceau la programme : son volume est le niveau de la musique, pas celui de la scène.
    [RequireComponent(typeof(AudioSource))]
    public sealed class HorlogeDuMorceau : MonoBehaviour
    {
        public ReglagesDuTemps reglages;
        [Tooltip("les couches du morceau et le combo qui les ouvre ; sans elles, le morceau joue ses tambours seuls")]
        public ReglagesDesCouches couches;

        public const string AUCUN_MORCEAU_DEPOSE = "aucun morceau déposé : la synthèse joue";

        LectureDuMorceau lecture;
        // Les clips des sources qui jouent ; `fabriques` sont ceux que l'horloge a faits et détruit à l'arrêt (ceux d'une
        // boucle déposée vivent avec elle).
        readonly List<AudioClip> clips = new List<AudioClip>();
        readonly List<AudioClip> fabriques = new List<AudioClip>();
        // La boucle du morceau déposé des salles ; nulle : la synthèse.
        BoucleDuMorceau boucleDesSalles;
        bool morceauDesSallesChoisi;
        readonly List<AudioSource> audios = new List<AudioSource>();
        readonly List<ISortieDuMorceau> sorties = new List<ISortieDuMorceau>();
        readonly List<GainDeLaCouche> gains = new List<GainDeLaCouche>();
        CouchesDuMorceau plan;
        SectionsDuMorceau planDesSections;
        // Les échantillons joués par les morceaux quittés depuis le dernier départ, chacun compté à l'instant où il a été
        // quitté.
        long echantillonsDesMorceauxQuittes;

        public bool Joue => lecture != null;
        // Le morceau joue et son premier échantillon est passé.
        public bool Commence => lecture != null && lecture.Commence;
        public ISourceAudio Source { get; private set; }
        // Le morceau des salles de synthèse ; nul quand un morceau en sections ou le morceau déposé joue.
        public MorceauDeSynthese Morceau { get; private set; }
        // La boucle du morceau déposé qui joue ; nulle quand c'est la synthèse ou un morceau en sections.
        public BoucleDuMorceau Boucle { get; private set; }
        // La boucle du morceau déposé que les salles jouent ; nulle : elles jouent la synthèse.
        public BoucleDuMorceau BoucleDesSalles => boucleDesSalles;
        // Les quatre pistes du morceau des salles de synthèse en couches ; null quand il joue ses tambours seuls, ou quand
        // un morceau en sections ou le morceau déposé joue.
        public PistesDuMorceau Pistes { get; private set; }
        // Les réglages du morceau en sections qui joue ; nuls quand c'est le morceau des salles.
        public ReglagesDuMorceauEnSections ReglagesEnSections { get; private set; }
        // Le morceau en sections qui joue ; nul quand c'est le morceau des salles.
        public MorceauEnSections MorceauEnSections { get; private set; }
        // Le morceau du lieu choisi, en sections ; nul : le morceau des salles.
        public ReglagesDuMorceauEnSections MorceauDuLieu { get; private set; }
        // Le morceau qui joue est celui du lieu.
        public bool JoueLeMorceauDuLieu => lecture != null && ReglagesEnSections == MorceauDuLieu;
        // Le clip des tambours, celui de la source de cet objet.
        public AudioClip Clip => clips.Count > 0 ? clips[0] : null;
        public IReadOnlyList<AudioClip> Clips => clips;
        // Les sorties du morceau qui joue : une par couche, ou une par section et par couche (rang : section × couches +
        // couche) dans un morceau en sections.
        public IReadOnlyList<ISortieDuMorceau> Sorties => sorties;
        public IReadOnlyList<GainDeLaCouche> Gains => gains;
        // Le plan des couches ; null quand le morceau joue ses tambours seuls.
        public CouchesDuMorceau PlanDesCouches => plan;
        // Le plan des sections ; null hors d'un morceau en sections.
        public SectionsDuMorceau PlanDesSections => planDesSections;
        public Horloge Horloge => lecture?.Horloge;
        public JugeDuTemps Juge => lecture?.Juge;
        // Les échantillons joués depuis le premier du morceau ; zéro tant qu'il n'est pas parti.
        public long EchantillonsJoues => lecture != null ? lecture.EchantillonsJoues : 0;
        // Les échantillons joués par tous les morceaux depuis le dernier départ : ceux des morceaux quittés, plus ceux du
        // morceau en cours.
        public long EchantillonsDeTousLesMorceaux => echantillonsDesMorceauxQuittes + EchantillonsJoues;
        // Le nombre de changements de morceau depuis la création : un temps retenu sous un autre numéro est celui d'un
        // morceau quitté. Un départ (`Demarrer`) ne le change pas.
        public int NumeroDuMorceau { get; private set; }
        // L'instant de l'horloge audio où le premier échantillon du morceau joue ; -1 tant qu'il n'est pas programmé.
        public double Depart => lecture != null ? lecture.Depart : -1;

        // Ce qui fabrique la sortie de chaque source, d'après son rang et sa source ; une source d'Unity par défaut. Un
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
            if (!morceauDesSallesChoisi) ChoisirLeMorceauDesSalles(MorceauDesSalles.MorceauLivre());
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
        // joue dans la boucle, à la fréquence de son clip. Rend l'écart rattrapé, en échantillons ; 0 si l'horloge suivait déjà la musique. Un
        // recalage se transmet aux gains des couches.
        public long Recaler(long positionDeLaMusique)
        {
            if (lecture == null || Clip == null || reglages == null) return 0;
            long seuil = (long)Math.Round(reglages.ecartDeRecalage * lecture.Horloge.Frequence);
            long ecart = lecture.Recaler(positionDeLaMusique, Clip.samples, Clip.frequency, seuil);
            if (ecart != 0) BrancherLesGains();
            return ecart;
        }

        // Fait taire le morceau : chaque source s'arrête, l'horloge reste où elle est.
        public void Taire()
        {
            foreach (var sortie in sorties) sortie.Arreter();
        }

        // Fabrique le morceau du lieu (celui des salles sans morceau du lieu) à la fréquence de `source` et le programme
        // `delaiDuDepart` secondes plus loin sur son horloge, sur les couches d'un combo nul. Vrai si le morceau part. Un
        // morceau du lieu refusé, ou sans les réglages des couches, est dit, et le morceau des salles part à sa place. Le
        // compte des morceaux quittés repart de zéro.
        public bool Demarrer(ISourceAudio source)
        {
            if (reglages == null)
            {
                Debug.LogError("MORCEAU : aucun réglage du temps sur " + name);
                return false;
            }
            if (source.Frequence <= 0)
            {
                Debug.LogError("MORCEAU : la sortie audio n'a pas de fréquence ; le morceau ne part pas");
                return false;
            }
            Arreter();
            Source = source;
            echantillonsDesMorceauxQuittes = 0;
            if (MorceauDuLieu == null || !PartirSurLeMorceauDuLieu()) PartirSurLesSalles(-1);
            return true;
        }

        // Le lieu choisi fait jouer `morceau`, en sections, ou aucun : le morceau des salles. Sans morceau qui joue, il est
        // retenu pour le départ. Tant qu'aucun morceau n'a fait entendre un échantillon, le morceau repart dessus, sans
        // changement de morceau. Ensuite, s'il ne joue pas déjà, le morceau change pour lui (`ChangerDeMorceau`,
        // `RevenirAuMorceauDesSalles`) : il part `delaiDuDepart` plus loin sur une horloge neuve. Faux si ce changement est
        // refusé : le morceau en cours continue.
        public bool ChoisirLeMorceauDuLieu(ReglagesDuMorceauEnSections morceau)
        {
            MorceauDuLieu = morceau;
            if (lecture == null || Source == null || JoueLeMorceauDuLieu) return true;
            if (NumeroDuMorceau == 0 && echantillonsDesMorceauxQuittes == 0 && !lecture.Commence) return Demarrer(Source);
            return morceau != null ? ChangerDeMorceau(morceau) : RevenirAuMorceauDesSalles();
        }

        // Revient au morceau du lieu après un autre (celui du boss), comme `ChoisirLeMorceauDuLieu` y passe. Faux, et rien
        // ne change, quand il joue déjà, quand aucun morceau ne joue, ou quand le changement est refusé.
        public bool RevenirAuMorceauDuLieu()
        {
            if (lecture == null || Source == null || JoueLeMorceauDuLieu) return false;
            return MorceauDuLieu != null ? ChangerDeMorceau(MorceauDuLieu) : RevenirAuMorceauDesSalles();
        }

        // Les salles jouent le morceau déposé `morceau`, coupé à sa boucle, ou la synthèse s'il est nul : le journal dit
        // alors « aucun morceau déposé : la synthèse joue ». Un morceau refusé, ou sans les réglages des couches (le nombre
        // de temps d'une mesure, les gains), est dit, et la synthèse joue. Vrai si le morceau déposé est accepté. Le
        // changement prend effet comme dans `ChoisirLaBoucleDesSalles`.
        public bool ChoisirLeMorceauDesSalles(MorceauDepose morceau)
        {
            morceauDesSallesChoisi = true;
            if (morceau == null)
            {
                Debug.Log("MORCEAU : " + AUCUN_MORCEAU_DEPOSE);
                ChoisirLaBoucleDesSalles(null);
                return false;
            }
            if (couches == null)
            {
                Debug.LogError("MORCEAU : le morceau déposé " + morceau.Nom + " demande les réglages des couches sur " + name + " ; la synthèse joue à sa place");
                ChoisirLaBoucleDesSalles(null);
                return false;
            }
            BoucleDuMorceau boucle;
            try
            {
                boucle = BoucleDuMorceau.Decouper(morceau, couches.tempsParMesure);
            }
            catch (MorceauDeposeRefuse e)
            {
                Debug.LogError("MORCEAU : le morceau déposé " + morceau.Nom + " est refusé (" + e.Message + ") ; la synthèse joue à sa place");
                ChoisirLaBoucleDesSalles(null);
                return false;
            }
            ChoisirLaBoucleDesSalles(boucle);
            return true;
        }

        // Les salles jouent `boucle`, ou la synthèse si elle est nulle. L'horloge la garde, et la détruit quand une autre la
        // remplace ou qu'elle-même disparaît. Sans morceau qui joue, ou pendant un morceau en sections, elle part au
        // prochain départ des salles. Quand les salles jouent un autre morceau : tant qu'aucun échantillon ne s'est fait
        // entendre, le morceau repart dessus ; ensuite, il y passe par un changement de morceau, sur les couches voulues.
        public void ChoisirLaBoucleDesSalles(BoucleDuMorceau boucle)
        {
            morceauDesSallesChoisi = true;
            var ancienne = boucleDesSalles;
            if (ancienne == boucle) return;
            boucleDesSalles = boucle;
            if (lecture != null && Source != null && ReglagesEnSections == null)
            {
                if (NumeroDuMorceau == 0 && echantillonsDesMorceauxQuittes == 0 && !lecture.Commence) Demarrer(Source);
                else
                {
                    int couchesDeDepart = plan != null ? plan.CouchesVoulues : -1;
                    Quitter();
                    PartirSurLesSalles(couchesDeDepart);
                    NumeroDuMorceau++;
                }
            }
            if (ancienne != null) ancienne.Detruire();
        }

        // Fait partir le morceau du lieu, sur sa première section et les couches d'un combo nul. Faux, et c'est dit, sans les
        // réglages des couches ou si le cœur le refuse : rien n'est parti.
        bool PartirSurLeMorceauDuLieu()
        {
            if (couches == null)
            {
                Debug.LogError("MORCEAU : " + MorceauDuLieu.name + " demande les réglages des couches sur " + name + " ; le morceau des salles part à sa place");
                return false;
            }
            MorceauEnSections fabrique;
            int couchesDeDepart;
            try
            {
                fabrique = MorceauEnSections.Fabriquer(MorceauDuLieu.Recette(), Source.Frequence);
                couchesDeDepart = couches.CouchesAuDepart();
            }
            catch (ArgumentException e)
            {
                Debug.LogError("MORCEAU : " + MorceauDuLieu.name + " est refusé (" + e.Message + ") ; le morceau des salles part à sa place");
                return false;
            }
            PartirEnSections(MorceauDuLieu, fabrique, couchesDeDepart);
            return true;
        }

        // Quitte le morceau qui joue pour le morceau en sections `morceau`, fabriqué à la fréquence de la sortie, qui part
        // `delaiDuDepart` secondes plus loin sur une horloge neuve, sur sa première section et sur les couches voulues du
        // morceau quitté. Faux, et le morceau en cours continue, si aucun morceau ne joue, si les réglages des couches
        // manquent (leur marge et leur rampe servent aux sections), ou si le cœur refuse le morceau.
        public bool ChangerDeMorceau(ReglagesDuMorceauEnSections morceau)
        {
            if (lecture == null || Source == null)
            {
                Debug.LogError("MORCEAU : aucun morceau ne joue sur " + name + " ; il n'y a rien à changer");
                return false;
            }
            if (morceau == null)
            {
                Debug.LogError("MORCEAU : aucun morceau en sections demandé sur " + name);
                return false;
            }
            if (couches == null)
            {
                Debug.LogError("MORCEAU : " + morceau.name + " demande les réglages des couches sur " + name + " ; le morceau en cours continue");
                return false;
            }
            MorceauEnSections fabrique;
            int couchesDeDepart;
            try
            {
                fabrique = MorceauEnSections.Fabriquer(morceau.Recette(), Source.Frequence);
                couchesDeDepart = plan != null ? plan.CouchesVoulues : couches.CouchesAuDepart();
            }
            catch (ArgumentException e)
            {
                Debug.LogError("MORCEAU : " + morceau.name + " est refusé (" + e.Message + ") ; le morceau en cours continue");
                return false;
            }
            Quitter();
            PartirEnSections(morceau, fabrique, couchesDeDepart);
            NumeroDuMorceau++;
            return true;
        }

        // Quitte le morceau en sections pour revenir au morceau des salles, qui repart `delaiDuDepart` secondes plus loin sur
        // une horloge neuve, sur les couches voulues du morceau quitté. Faux, et rien ne change, quand c'est déjà le morceau
        // des salles qui joue, ou quand aucun ne joue.
        public bool RevenirAuMorceauDesSalles()
        {
            if (lecture == null || Source == null || ReglagesEnSections == null) return false;
            int couchesDeDepart = plan != null ? plan.CouchesVoulues : -1;
            Quitter();
            PartirSurLesSalles(couchesDeDepart);
            NumeroDuMorceau++;
            return true;
        }

        // Le jeu, qui lit l'horloge recalée, demande la section `section` du morceau en sections : elle s'entendra au
        // premier début de mesure strictement après l'échantillon lu plus la marge. Rend cet échantillon, ou -1 si rien
        // n'est programmé (elle s'entend déjà, ou aucun morceau en sections ne joue).
        public long DemanderLaSection(int section)
        {
            if (planDesSections == null) return -1;
            Actualiser();
            return planDesSections.Vouloir(section, EchantillonsJoues);
        }

        // Le morceau qui joue est quitté : ses échantillons joués comptent pour la suite, puis il se tait.
        void Quitter()
        {
            echantillonsDesMorceauxQuittes += EchantillonsJoues;
            Arreter();
        }

        // Le morceau des salles part, sur `couchesDeDepart` couches (-1 : celles d'un combo nul) : le morceau déposé s'il
        // y en a un et qu'il part, la synthèse sinon.
        void PartirSurLesSalles(int couchesDeDepart)
        {
            if (boucleDesSalles != null && PartirSurLaBoucle(boucleDesSalles, couchesDeDepart)) return;
            int frequence = Source.Frequence;
            Morceau = MorceauDeSynthese.Fabriquer(reglages.Recette(), frequence);
            double depart = Source.TempsDsp + reglages.delaiDuDepart;
            lecture = new LectureDuMorceau(Source, Morceau.Carte, depart);
            PreparerLesCouches(frequence, couchesDeDepart);

            var pistes = Pistes != null ? Pistes.Couches : new[] { Morceau.Echantillons };
            Programmer(pistes, c => c == 0 ? "Morceau de synthèse" : "Couche " + PistesDuMorceau.Noms[c], c => "Couche " + PistesDuMorceau.Noms[c], depart);
        }

        // Le morceau déposé part au début de sa boucle, `delaiDuDepart` plus loin, sur `couchesDeDepart` couches (-1 :
        // celles d'un combo nul). Faux, et c'est dit, sans les réglages des couches ou s'ils sont refusés : rien n'est parti.
        bool PartirSurLaBoucle(BoucleDuMorceau boucle, int couchesDeDepart)
        {
            if (couches == null)
            {
                Debug.LogError("MORCEAU : le morceau déposé " + boucle.Nom + " demande les réglages des couches sur " + name + " ; la synthèse joue à sa place");
                return false;
            }
            int nombre = boucle.Clips.Count;
            int voulues;
            try
            {
                voulues = couchesDeDepart >= 0 ? Math.Min(couchesDeDepart, nombre) : couches.CouchesAuDepart();
            }
            catch (ArgumentException e)
            {
                Debug.LogError("MORCEAU : les couches de " + couches.name + " sont refusées (" + e.Message + ") ; la synthèse joue à la place du morceau déposé");
                return false;
            }
            Morceau = null;
            Pistes = null;
            Boucle = boucle;
            double depart = Source.TempsDsp + reglages.delaiDuDepart;
            lecture = new LectureDuMorceau(Source, boucle.Carte, depart);
            plan = new CouchesDuMorceau(lecture.Horloge, couches.tempsParMesure, nombre, voulues, Marge(), Rampe());
            ProgrammerLesClips(boucle.Clips, c => "Couche " + PistesDuMorceau.Noms[c], depart);
            return true;
        }

        // Le morceau en sections part, sur sa première section et sur `couchesDeDepart` couches.
        void PartirEnSections(ReglagesDuMorceauEnSections reglagesDuMorceau, MorceauEnSections morceau, int couchesDeDepart)
        {
            ReglagesEnSections = reglagesDuMorceau;
            MorceauEnSections = morceau;
            Morceau = null;
            Pistes = null;
            double depart = Source.TempsDsp + reglages.delaiDuDepart;
            lecture = new LectureDuMorceau(Source, morceau.Carte, depart);
            int nombre = PistesDuMorceau.Noms.Count;
            plan = new CouchesDuMorceau(lecture.Horloge, morceau.TempsParMesure, nombre, Math.Min(couchesDeDepart, nombre), Marge(), Rampe());
            planDesSections = new SectionsDuMorceau(lecture.Horloge, morceau.TempsParMesure, morceau.Sections.Count, 0, Marge(), Rampe());

            var pistes = new List<float[]>();
            foreach (var section in morceau.Sections) pistes.AddRange(section.Pistes.Couches);
            string Nom(int i) => morceau.Sections[i / nombre].Nom + " " + PistesDuMorceau.Noms[i % nombre];
            Programmer(pistes, Nom, Nom, depart);
        }

        // Fait un clip mono par piste, à la fréquence de la sortie, et les programme (`ProgrammerLesClips`) ; l'horloge
        // les détruit à l'arrêt.
        void Programmer(IReadOnlyList<float[]> pistes, Func<int, string> nomDuClip, Func<int, string> nomDeLaSource, double depart)
        {
            int frequence = Source.Frequence;
            var faits = new List<AudioClip>();
            for (int i = 0; i < pistes.Count; i++)
            {
                var clip = AudioClip.Create(nomDuClip(i), pistes[i].Length, 1, frequence, false);
                clip.SetData(pistes[i], 0);
                faits.Add(clip);
            }
            fabriques.AddRange(faits);
            ProgrammerLesClips(faits, nomDeLaSource, depart);
        }

        // Fait la source de chaque clip (celle de cet objet pour le premier, un enfant nommé pour les autres) et sa sortie,
        // branche les gains, puis programme toutes les sorties au même instant `depart`.
        void ProgrammerLesClips(IReadOnlyList<AudioClip> aJouer, Func<int, string> nomDeLaSource, double depart)
        {
            for (int i = 0; i < aJouer.Count; i++)
            {
                clips.Add(aJouer[i]);
                var audio = SourceNommee(i == 0 ? null : nomDeLaSource(i));
                audios.Add(audio);
                sorties.Add(FabriqueDesSorties != null ? FabriqueDesSorties(i, audio) : new SortieAudio(audio));
            }
            BrancherLesGains();
            // Toutes les sources partent ensemble, au même instant de l'horloge audio.
            for (int i = 0; i < sorties.Count; i++) sorties[i].Programmer(clips[i], depart);
        }

        // Fabrique les pistes et le plan des couches du morceau des salles, si le morceau en a ; des couches refusées le
        // laissent à ses tambours seuls.
        void PreparerLesCouches(int frequence, int couchesDeDepart)
        {
            Pistes = null;
            plan = null;
            if (couches == null) return;
            try
            {
                var pistes = CouchesDeSynthese.Fabriquer(couches.Recette(reglages.Recette()), frequence);
                int nombre = pistes.Couches.Count;
                int depart = couchesDeDepart >= 0 ? Math.Min(couchesDeDepart, nombre) : couches.CouchesAuDepart();
                plan = new CouchesDuMorceau(lecture.Horloge, couches.tempsParMesure, nombre, depart, Marge(), Rampe());
                Pistes = pistes;
            }
            catch (ArgumentException e)
            {
                plan = null;
                Debug.LogError("MORCEAU : les couches de " + couches.name + " sont refusées (" + e.Message + ") ; le morceau joue ses tambours seuls");
            }
        }

        // Ce que le fil audio a pu mixer au-delà de l'échantillon lu, en échantillons : `tamponsDAvance` tampons de mixage.
        long Marge()
        {
            int tampon = Source is ITamponDeMixage t ? t.Tampon : SourceAudioDuJeu.TamponDeLaSortie();
            return (long)couches.tamponsDAvance * tampon;
        }

        // Le passage d'un gain à l'autre, en échantillons.
        long Rampe() => (long)Math.Round(couches.rampeDesCouches * Source.Frequence);

        // La source de cet objet sans nom, celle de l'objet enfant `nom` sinon, fabriqué au premier départ et repris aux
        // suivants. Chacune est rangée dans la musique, et prend son niveau.
        AudioSource SourceNommee(string nom)
        {
            if (nom == null) return SourceDuMixage.Ranger(gameObject, FamilleDuSon.Musique);
            var enfant = transform.Find(nom);
            if (enfant == null)
            {
                var objet = new GameObject(nom);
                objet.transform.SetParent(transform, false);
                enfant = objet.transform;
            }
            return SourceDuMixage.Ranger(enfant.gameObject, FamilleDuSon.Musique);
        }

        // Transmet les plans et le départ au gain de chaque source ; sans plan des couches, les gains se débranchent et
        // laissent passer le son. Dans un morceau en sections, la source de rang i joue la couche i % couches de la
        // section i / couches.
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
            int nombre = plan.NombreDeCouches;
            for (int i = 0; i < gains.Count; i++)
            {
                if (planDesSections != null) gains[i].Brancher(plan, i % nombre, planDesSections, i / nombre, lecture.Depart);
                else gains[i].Brancher(plan, i, lecture.Depart);
            }
        }

        void Arreter()
        {
            foreach (var sortie in sorties) sortie.Arreter();
            foreach (var gain in gains)
                if (gain != null) gain.Debrancher();
            foreach (var audio in audios)
                if (audio != null && clips.Contains(audio.clip)) audio.clip = null;
            foreach (var clip in fabriques)
            {
                if (clip == null) continue;
                if (Application.isPlaying) Destroy(clip);
                else DestroyImmediate(clip);
            }
            sorties.Clear();
            gains.Clear();
            audios.Clear();
            clips.Clear();
            fabriques.Clear();
            lecture = null;
            plan = null;
            planDesSections = null;
            Pistes = null;
            Boucle = null;
            ReglagesEnSections = null;
            MorceauEnSections = null;
        }

        void OnDestroy()
        {
            Arreter();
            if (boucleDesSalles != null) boucleDesSalles.Detruire();
            boucleDesSalles = null;
        }
    }
}
