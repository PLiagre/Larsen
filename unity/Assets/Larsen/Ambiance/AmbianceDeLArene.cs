using UnityEngine;

namespace Larsen
{
    // L'ambiance de l'arène : la lumière principale, l'éclairage ambiant et la lueur des feux du décor des salles, selon le
    // lieu où en est le jeu, et le battement du morceau par-dessus.
    //   - Le lieu : le boss tant que son combat est là (engagé par le cercle ou par la porte de la run, puis vaincu, jusqu'à
    //     la remise) ; sinon la halte quand la run y est ; sinon la salle.
    //   - Au boss, la couleur de la lumière est la teinte de la section que le morceau fait entendre, lue sur le plan des
    //     sections à l'échantillon joué, jamais sur la section demandée ; la première avant le premier échantillon.
    //   - D'un lieu ou d'une teinte à l'autre, les couleurs et l'intensité passent en `dureeDuFondu`, compté sur l'horloge
    //     audio (le temps de la sortie du morceau), jamais sur les images. Un fondu interrompu repart de ce qui se voyait.
    //   - Le battement (`BattementDeLAmbiance`) fait monter l'intensité de la lumière, l'éclairage ambiant et la lueur du
    //     décor de sa part, au-dessus de l'ambiance au repos.
    //   - La lueur du décor, battement compris, est l'émission des rendus des feux que le décor des salles a posés
    //     (`PoseurDuDecor.RendusDesFeux`) et la couleur de leurs lumières, dont l'intensité reste celle de la donnée du décor.
    //     Les bords de l'arène ne luisent pas.
    //   - La relance rend l'ambiance de la salle tout de suite, sans fondu.
    //   - Le lieu de la run : quand la run lit un fichier à lieux, les réglages sont ceux de la place du lieu choisi
    //     (`ControleDeLaRun.PlaceDuLieuLue`). À la première lecture, ils sont posés sans fondu ; quand le lieu change, la
    //     nouvelle ambiance arrive par le même fondu, depuis ce qui se voyait. La relance rend la salle du lieu choisi. Sans
    //     place du lieu, les réglages de la scène restent.
    //   - `Figer` impose un lieu, une teinte et un battement (borné au plafond), sans fondu, jusqu'à `Liberer` : la mesure de
    //     la lisibilité juge ainsi chaque lieu au sommet du battement, sans dépendre de l'horloge.
    // Il ne touche que la lumière, l'éclairage ambiant de la scène (`RenderSettings.ambientLight`, la scène l'éclairant en
    // couleur unie), l'émission des rendus des feux, par un bloc de propriétés, et la couleur de leurs lumières : ni
    // collision, ni sol, ni distance, ni matière partagée. Tous les chiffres viennent de `reglages`.
    [DefaultExecutionOrder(2)]
    public sealed class AmbianceDeLArene : MonoBehaviour
    {
        static readonly int EMISSION = Shader.PropertyToID("_EmissionColor");

        public ReglagesDeLAmbiance reglages;
        public HorlogeDuMorceau horloge;
        [Tooltip("la run : sa halte a son ambiance")]
        public ControleDeLaRun run;
        [Tooltip("le boss : son combat a son ambiance, et sa teinte suit la section entendue")]
        public ControleDuBoss boss;
        [Tooltip("la relance : elle rend l'ambiance de la salle tout de suite")]
        public Relance relance;
        [Tooltip("la lumière principale de l'arène")]
        public Light lumiere;
        [Tooltip("le décor des salles : ses feux portent la lueur qui bat")]
        public PoseurDuDecor decorDesSalles;

        public enum Lieu { Salle, Halte, Boss }

        // Ce qui se voit au repos, sans le battement.
        struct Etat
        {
            public Color lumiere;
            public float intensite;
            public Color ambiante;
            public Color lueur;
        }

        Relance relanceBranchee;
        MaterialPropertyBlock bloc;
        bool pose;
        Etat vu;
        Etat depart;
        Etat cible;
        double debutDuFondu;
        Lieu lieuVise;
        int sectionVisee = -1;
        bool figee;
        Lieu lieuFige;
        int sectionFigee;
        float battementFige;

        // Vrai quand un lieu, une teinte et un battement sont imposés (`Figer`) : l'ambiance ne suit plus le jeu.
        public bool Figee => figee;

        // Le lieu dont l'ambiance est visée.
        public Lieu LieuEnCours { get; private set; }
        // Le rang de la section dont la teinte est visée au boss ; -1 hors du boss.
        public int Section { get; private set; } = -1;
        // La part du fondu en cours déjà passée, de 0 à 1 ; 1 hors d'un fondu.
        public float PartDuFondu { get; private set; } = 1;
        // Le battement appliqué à la dernière lecture.
        public float Battement { get; private set; }
        // Ce qui se voit au repos, sans le battement.
        public Color CouleurDeLaLumiere => vu.lumiere;
        public float IntensiteAuRepos => vu.intensite;
        public Color CouleurAmbianteAuRepos => vu.ambiante;
        public Color LueurAuRepos => vu.lueur;
        // Ce qui est appliqué : le repos et le battement.
        public float Intensite { get; private set; }
        public Color CouleurAmbiante { get; private set; }
        public Color Lueur { get; private set; }

        void OnEnable() => Brancher();

        void OnDisable() => Debrancher();

        void LateUpdate() => Actualiser();

        // S'abonne à la relance, une seule fois même si on l'appelle deux fois.
        public void Brancher()
        {
            Debrancher();
            if (relance == null) return;
            relanceBranchee = relance;
            relanceBranchee.EstRelancee += Remettre;
        }

        void Debrancher()
        {
            if (relanceBranchee == null) return;
            relanceBranchee.EstRelancee -= Remettre;
            relanceBranchee = null;
        }

        // La relance : l'ambiance de la salle du lieu choisi, tout de suite.
        public void Remettre()
        {
            PrendreLeLieu();
            if (reglages == null || reglages.salle == null) return;
            lieuVise = Lieu.Salle;
            sectionVisee = -1;
            LieuEnCours = Lieu.Salle;
            Section = -1;
            cible = Repos(Lieu.Salle, -1);
            vu = cible;
            depart = cible;
            debutDuFondu = double.NegativeInfinity;
            pose = true;
            PartDuFondu = 1;
            Appliquer();
        }

        // Impose le repos du `lieu` (au boss, la teinte de rang `section`), sans fondu, et un battement de `battement`, borné
        // à 0 et à `amplitudeMaximale` : l'ambiance ne lit plus ni le jeu ni l'horloge, jusqu'à `Liberer`. Une mesure ou un
        // scénario s'en sert pour juger un lieu au sommet du battement.
        public void Figer(Lieu lieu, int section, float battement)
        {
            figee = true;
            lieuFige = lieu;
            sectionFigee = section;
            battementFige = battement;
            Actualiser();
        }

        // Rend l'ambiance au jeu : elle reprend, sans fondu, le lieu où il en est.
        public void Liberer()
        {
            figee = false;
            pose = false;
            Actualiser();
        }

        // Lit le lieu, la section entendue et le battement sur l'horloge audio, fait avancer le fondu et applique.
        public void Actualiser()
        {
            bool ambianceChangee = PrendreLeLieu();
            if (reglages == null || reglages.salle == null || reglages.halte == null || reglages.boss == null) return;
            if (figee)
            {
                LieuEnCours = lieuFige;
                Section = lieuFige == Lieu.Boss ? Mathf.Max(0, sectionFigee) : -1;
                lieuVise = LieuEnCours;
                sectionVisee = Section;
                cible = Repos(LieuEnCours, Section);
                vu = cible;
                depart = cible;
                debutDuFondu = double.NegativeInfinity;
                pose = true;
                PartDuFondu = 1;
                Appliquer();
                return;
            }
            var lieu = LieuDuJeu();
            int section = lieu == Lieu.Boss ? SectionEntendue() : -1;
            double instant = Instant();

            if (!pose)
            {
                lieuVise = lieu;
                sectionVisee = section;
                cible = Repos(lieu, section);
                vu = cible;
                depart = cible;
                debutDuFondu = double.NegativeInfinity;
                pose = true;
            }
            else if (ambianceChangee || lieu != lieuVise || section != sectionVisee)
            {
                lieuVise = lieu;
                sectionVisee = section;
                depart = vu;
                cible = Repos(lieu, section);
                debutDuFondu = instant;
            }
            LieuEnCours = lieu;
            Section = section;

            double ecoule = instant - debutDuFondu;
            PartDuFondu = ecoule >= reglages.dureeDuFondu || !(reglages.dureeDuFondu > 0) ? 1 : ecoule <= 0 ? 0 : (float)(ecoule / reglages.dureeDuFondu);
            vu = Melange(depart, cible, PartDuFondu);
            Appliquer();
        }

        // Prend les réglages de la place du lieu que la run a choisi, s'ils ne sont pas déjà ceux-là. Vrai s'ils ont changé ;
        // faux sans run, sans plan lu, ou pour un fichier de run sans lieu : les réglages restent.
        bool PrendreLeLieu()
        {
            var place = run != null ? run.PlaceDuLieuLue : null;
            if (place == null || place.ambiance == null || place.ambiance == reglages) return false;
            reglages = place.ambiance;
            return true;
        }

        Lieu LieuDuJeu()
        {
            if (boss != null && boss.Combat != null) return Lieu.Boss;
            if (run != null && run.EnHalte) return Lieu.Halte;
            return Lieu.Salle;
        }

        // La section que le morceau fait entendre à l'échantillon joué ; la première avant le premier échantillon, ou quand
        // le morceau n'est pas en sections.
        int SectionEntendue()
        {
            if (horloge == null || !horloge.Commence || horloge.PlanDesSections == null) return 0;
            return horloge.PlanDesSections.SectionEntendue(horloge.EchantillonsJoues);
        }

        // L'instant de l'horloge audio ; 0 sans sortie, et le fondu se fait alors d'un coup à la première lecture.
        double Instant() => horloge != null && horloge.Source != null ? horloge.Source.TempsDsp : 0;

        Etat Repos(Lieu lieu, int section)
        {
            var a = lieu == Lieu.Boss ? reglages.boss : lieu == Lieu.Halte ? reglages.halte : reglages.salle;
            var etat = new Etat { lumiere = a.couleurDeLaLumiere, intensite = a.intensiteDeLaLumiere, ambiante = a.couleurAmbiante, lueur = a.lueurDuDecor };
            var teintes = reglages.teintesDesSections;
            if (lieu == Lieu.Boss && teintes != null && teintes.Length > 0)
                etat.lumiere = teintes[Mathf.Clamp(section, 0, teintes.Length - 1)];
            return etat;
        }

        static Etat Melange(Etat de, Etat a, float part) => new Etat
        {
            lumiere = Color.Lerp(de.lumiere, a.lumiere, part),
            intensite = Mathf.Lerp(de.intensite, a.intensite, part),
            ambiante = Color.Lerp(de.ambiante, a.ambiante, part),
            lueur = Color.Lerp(de.lueur, a.lueur, part),
        };

        // Le battement par-dessus le repos, appliqué à la lumière, à l'éclairage ambiant et aux feux du décor.
        void Appliquer()
        {
            Battement = figee ? Mathf.Clamp(battementFige, 0, reglages.amplitudeMaximale) : BattementDeLAmbiance.Amplitude(horloge, reglages);
            float monte = 1 + Battement;
            Intensite = vu.intensite * monte;
            CouleurAmbiante = Monter(vu.ambiante, monte);
            Lueur = Monter(vu.lueur, monte);

            if (lumiere != null)
            {
                lumiere.color = vu.lumiere;
                lumiere.intensity = Intensite;
            }
            RenderSettings.ambientLight = CouleurAmbiante;
            if (decorDesSalles == null) return;
            if (bloc == null) bloc = new MaterialPropertyBlock();
            foreach (var rendu in decorDesSalles.RendusDesFeux)
            {
                if (rendu == null) continue;
                rendu.GetPropertyBlock(bloc);
                bloc.SetColor(EMISSION, Lueur);
                rendu.SetPropertyBlock(bloc);
            }
            foreach (var feu in decorDesSalles.LumieresDesFeux)
                if (feu != null) feu.color = Lueur;
        }

        static Color Monter(Color c, float facteur) => new Color(c.r * facteur, c.g * facteur, c.b * facteur, c.a);
    }
}
