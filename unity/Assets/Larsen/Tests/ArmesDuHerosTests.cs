using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'arme portée change l'attaque du héros : trois armes, trois rythmes.
    //   - Sur l'automate, sans scène : à chaque tempo du jeu (celui des salles, celui du boss), sur 8 temps, l'estoc pressé
    //     à chaque croche porte 16 coups, la taille pressée à chaque temps 8, la masse pressée à chaque temps 4 (une
    //     pression sur deux refusée, sans rien mettre en attente). Un compte vide est une faute.
    //   - La mesure des armes du cœur, nourrie du premier coup de la suite des réglages livrés (la taille), des genres du
    //     fichier d'objets à genres et des tempos des salles et du boss, trouve trois rythmes (croche, temps, deux temps) et aucune arme qui domine ; une
    //     masse faussée aussi rapide que la taille est vue.
    //   - En scène, sur une horloge audio posée par le test : chaque arme porte ses dégâts exacts hors du temps, × (1 +
    //     bonus) sur le temps ; l'effet de dégâts s'ajoute sous son plafond ; un échange au seuil pendant un coup ne change
    //     pas ce coup ; sans arme, ou avec une arme sans genre, chaque chiffre est celui des réglages ; un estoc pressé au
    //     contretemps part entier, sans bonus et sans charge.
    // L'estoc et la masse sont gelés hors du build : ces tests jugent leur code sur le fichier d'objets à genres gardé
    // (`ObjetsAGenres.txt`). Les chiffres viennent des réglages livrés et de ce fichier ; ceux de la fiche (26 et 39 pour la
    // masse de ferraille, 8 et 12 pour la lance à bobine) sont écrits ici pour que la donnée ne puisse pas dériver sans être
    // vue.
    public class ArmesDuHerosTests
    {
        public const string CHEMIN_DU_MORCEAU_DU_BOSS = "Assets/Larsen/Musique/MorceauDuBoss.asset";
        const string ESTOC = "estoc";
        const string MASSE = "masse";
        const string TAILLE = "taille";
        // Les temps joués par le compte des coups.
        const int TEMPS_JOUES = 8;
        // Les pas de l'automate entre deux pressions : assez fins pour qu'aucune fenêtre de coup ne passe entre deux.
        const int PAS_ENTRE_DEUX_PRESSIONS = 48;
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, 300);
        const int TEMPS_VISE = 8;
        const float PAS = 0.005f;
        const int PAS_MAX = 2000;
        const float TOLERANCE = 1e-4f;

        // Les dégâts que la fiche promet, hors du temps et sur le temps.
        const float MASSE_DE_FERRAILLE_HORS_DU_TEMPS = 26;
        const float MASSE_DE_FERRAILLE_SUR_LE_TEMPS = 39;
        const float LANCE_A_BOBINE_HORS_DU_TEMPS = 8;
        const float LANCE_A_BOBINE_SUR_LE_TEMPS = 12;

        // Le texte du fichier d'objets à genres, gardé hors du build : celui sur lequel l'estoc et la masse se jugent.
        public static string TexteAGenres()
        {
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS_A_GENRES);
            Assert.That(fichier, Is.Not.Null, "le fichier d'objets à genres n'est pas à " + ButinSurLeSeuilTests.CHEMIN_DES_OBJETS_A_GENRES);
            return fichier.text;
        }

        // Le genre `nom` du fichier d'objets à genres ; échoue s'il n'y est pas.
        public static GenreDArme GenreGarde(string nom)
        {
            var genre = Butin.Lire(TexteAGenres()).Genres.FirstOrDefault(g => g.Nom == nom);
            Assert.That(genre, Is.Not.Null, "le fichier d'objets à genres ne déclare pas le genre « " + nom + " » : le test ne prouve rien");
            return genre;
        }

        static float TempoDesSalles()
        {
            var temps = HorlogeDuMorceauTests.ReglagesLivres();
            float tempo = temps.tempo;
            Object.DestroyImmediate(temps);
            return tempo;
        }

        static float TempoDuBoss()
        {
            var morceau = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(CHEMIN_DU_MORCEAU_DU_BOSS);
            Assert.That(morceau, Is.Not.Null, "le morceau du boss n'est pas à " + CHEMIN_DU_MORCEAU_DU_BOSS);
            return morceau.tempo;
        }

        static float Tempo(string morceau)
        {
            float tempo = morceau == "boss" ? TempoDuBoss() : TempoDesSalles();
            Assert.That(tempo, Is.GreaterThan(0), "le tempo " + morceau + " n'est pas réglé");
            return tempo;
        }

        // ------------------------------- trois rythmes, sur l'automate

        // Presse l'attaque `pressionsParTemps` fois par temps, à intervalles égaux, pendant `TEMPS_JOUES` temps au tempo
        // `tempo`, et compte les coups portés (les fenêtres de coup ouvertes, chacune sur une cible neuve) et les pressions
        // refusées. Une pression refusée ne change ni l'état, ni son temps, ni le compte des attaques.
        static (int coups, int refusees) Jouer(Heros h, float tempo, int pressionsParTemps)
        {
            float intervalle = 60f / tempo / pressionsParTemps;
            var cible = new object();
            int coups = 0;
            int refusees = 0;
            for (int i = 0; i < TEMPS_JOUES * pressionsParTemps; i++)
            {
                var etat = h.Etat;
                float tempsDansLEtat = h.TempsDansLEtat;
                int attaques = h.NumeroDAttaque;
                if (!h.Presser(ActionDuHeros.Attaque))
                {
                    refusees++;
                    Assert.That(h.Etat, Is.EqualTo(etat), "une pression refusée change l'état");
                    Assert.That(h.TempsDansLEtat, Is.EqualTo(tempsDansLEtat), "une pression refusée relance l'état");
                    Assert.That(h.NumeroDAttaque, Is.EqualTo(attaques), "une pression refusée compte une attaque");
                }
                for (int p = 0; p < PAS_ENTRE_DEUX_PRESSIONS; p++)
                {
                    h.Avancer(intervalle / PAS_ENTRE_DEUX_PRESSIONS);
                    if (h.Toucher(cible)) coups++;
                }
            }
            return (coups, refusees);
        }

        // La faute d'un compte de coups : vide (il ne prouve rien), ou différent de l'attendu ; nulle sinon.
        static string FauteDuCompte(int coups, int attendu)
        {
            if (coups <= 0) return "aucun coup porté : le compte ne prouve rien";
            if (coups != attendu) return coups + " coups au lieu de " + attendu;
            return null;
        }

        // Rouge d'abord : l'estoc porte deux coups par temps, la taille un, la masse un tous les deux temps, aux tempos des
        // salles et du boss.
        [TestCase("salles", ESTOC, 2, 16, 0)]
        [TestCase("salles", TAILLE, 1, 8, 0)]
        [TestCase("salles", MASSE, 1, 4, 4)]
        [TestCase("boss", ESTOC, 2, 16, 0)]
        [TestCase("boss", TAILLE, 1, 8, 0)]
        [TestCase("boss", MASSE, 1, 4, 4)]
        public void ChaqueArmeFrappeASonRythme(string morceau, string arme, int pressionsParTemps, int coupsAttendus, int refuseesAttendues)
        {
            var r = HerosTests.ReglageLivre();
            try
            {
                var h = new Heros(r) { Genre = arme == TAILLE ? null : GenreGarde(arme) };
                var (coups, refusees) = Jouer(h, Tempo(morceau), pressionsParTemps);
                string faute = FauteDuCompte(coups, coupsAttendus);
                Assert.That(faute, Is.Null, arme + " pressée " + pressionsParTemps + " fois par temps à " + Tempo(morceau) + " : " + faute);
                Assert.That(refusees, Is.EqualTo(refuseesAttendues), arme + " : pressions refusées");
                Assert.That(h.NumeroDAttaque, Is.EqualTo(coups), arme + " : une attaque est partie sans porter son coup, ou une pression mise en attente a frappé");
            }
            finally
            {
                Object.DestroyImmediate(r);
            }
        }

        [Test]
        public void UnCompteVideOuFauxEstUneFaute()
        {
            Assert.That(FauteDuCompte(0, 0), Is.Not.Null, "un compte vide passe");
            Assert.That(FauteDuCompte(8, 4), Is.Not.Null, "une masse aussi rapide que la taille passe");
            Assert.That(FauteDuCompte(4, 4), Is.Null);
        }

        // ------------------------------- la mesure des armes du cœur

        // Un nombre de la donnée, écrit comme le fichier d'objets le lit : en décimal, avec un point.
        static string Ecrit(float valeur) => ((decimal)valeur).ToString(CultureInfo.InvariantCulture);

        // La ligne d'un genre aux chiffres donnés.
        static string LigneDuGenre(string nom, float elan, float coup, float recuperation, float portee, float demiAngle, float degats, bool enchaine) =>
            "genre " + nom + " : elan " + Ecrit(elan) + " coup " + Ecrit(coup) + " recuperation " + Ecrit(recuperation) + " portee " + Ecrit(portee)
            + " demi-angle " + Ecrit(demiAngle) + " degats " + Ecrit(degats) + " enchaine " + (enchaine ? "oui" : "non");

        // Le fichier d'objets à genres, plus la taille : le premier coup de la suite des réglages livrés, écrit en genre.
        static string AvecLaTaille(string texte, ReglagesDuHeros r)
        {
            var premier = AttaqueDuHeros.DeLaSuite(r, 0);
            return texte + "\n" + LigneDuGenre(TAILLE, premier.elan, premier.coup, premier.recuperation, premier.portee, premier.demiAngle, premier.degats, true) + "\n";
        }

        static MesureDesArmes Mesurer(string texte) =>
            MesureDesArmes.Mesurer(Butin.Lire(texte).Genres, new[] { (decimal)TempoDesSalles(), (decimal)TempoDuBoss() });

        [Test]
        public void LaMesureDesArmesTrouveTroisRythmesEtAucuneArmeQuiDomine()
        {
            var r = HerosTests.ReglageLivre();
            try
            {
                var mesure = Mesurer(AvecLaTaille(TexteAGenres(), r));
                Assert.That(mesure.Genres.Select(g => g.Nom), Is.EquivalentTo(new[] { ESTOC, TAILLE, MASSE }), "la mesure n'a pas les trois armes");
                Assert.That(mesure.MemesRythmes, Is.Empty, "deux armes ont le même rythme");
                Assert.That(mesure.RythmesChangeants, Is.Empty, "le rythme d'une arme change d'un tempo à l'autre");
                Assert.That(mesure.Dominations.Select(d => d.Dominant.Nom + " domine " + d.Domine.Nom), Is.Empty, "une arme en domine une autre");
                Assert.That(mesure.Accepte, Is.True);
                var croches = new Dictionary<string, int> { { ESTOC, 1 }, { TAILLE, 2 }, { MASSE, 4 } };
                foreach (var genre in mesure.Genres)
                    foreach (var tempo in mesure.Tempos)
                        Assert.That(mesure.Rythme(genre, tempo), Is.EqualTo(croches[genre.Nom]), genre.Nom + " à " + tempo + " ne tient pas son rythme");
            }
            finally
            {
                Object.DestroyImmediate(r);
            }
        }

        // Rouge d'abord : une masse réglée aussi vite que la taille, ses autres chiffres gardés, a le même rythme qu'elle.
        [Test]
        public void UneMasseAussiRapideQueLaTailleEstVue()
        {
            var r = HerosTests.ReglageLivre();
            try
            {
                var masse = GenreGarde(MASSE);
                var premier = AttaqueDuHeros.DeLaSuite(r, 0);
                string faussee = LigneDuGenre(MASSE, premier.elan, premier.coup, premier.recuperation,
                    (float)masse.Portee, (float)masse.DemiAngle, (float)masse.Degats, masse.Enchaine);
                var motif = new Regex("^genre " + MASSE + " :[^\r\n]*", RegexOptions.Multiline);
                string texte = TexteAGenres();
                Assert.That(motif.IsMatch(texte), Is.True, "le fichier d'objets à genres n'a pas de ligne « genre masse » : le test ne prouve rien");
                var mesure = Mesurer(AvecLaTaille(motif.Replace(texte, faussee), r));
                Assert.That(mesure.Accepte, Is.False, "une masse aussi rapide que la taille passe la mesure");
                var paires = mesure.MemesRythmes.Select(m => new[] { m.Premier.Nom, m.Second.Nom }.OrderBy(n => n).Aggregate((a, b) => a + "+" + b)).ToList();
                Assert.That(paires, Has.Count.EqualTo(2), "la paire taille et masse n'est pas vue à chaque tempo");
                Assert.That(paires, Has.All.EqualTo(MASSE + "+" + TAILLE));
            }
            finally
            {
                Object.DestroyImmediate(r);
            }
        }

        // ------------------------------- en scène : les dégâts

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => 48000;
        }

        ReglagesDuHeros reglages;
        ReglagesDuTemps temps;
        ControleDuHeros controle;
        Mannequin mannequin;
        HorlogeDuMorceau horloge;
        SourceAudioPosee source;
        EquipementDuHeros equipement;
        readonly List<GesteDuHeros> gestes = new List<GesteDuHeros>();
        readonly List<Object> poses = new List<Object>();

        double DureeDUnTemps => 60.0 / temps.tempo;
        double DemiTempsMs => DureeDUnTemps * 1000 / 2;

        void PoserLaScene()
        {
            frappes = 0;
            reglages = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();

            var objet = Poser(new GameObject("Héros d'essai"));
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(AILLEURS + Vector3.up);
            gestes.Clear();
            controle.UnGesteEstJuge += gestes.Add;

            var corps = Poser(GameObject.CreatePrimitive(PrimitiveType.Cylinder));
            corps.name = "Mannequin d'essai";
            mannequin = corps.AddComponent<Mannequin>();
            mannequin.reglages = reglages;
            Physics.SyncTransforms();
            // Au contact des deux corps, et un peu plus : à portée de chaque arme, droit devant.
            Eloigner(controle.Corps.radius + mannequin.Rayon + 0.2f);

            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            var porteur = Poser(new GameObject("Équipement d'essai")).AddComponent<EquipementDuHeros>();
            porteur.fichier = Poser(new TextAsset(TexteAGenres()));
            equipement = porteur;
            controle.equipement = equipement;
            Assert.That(equipement.Preparer(), Is.True, "le fichier d'objets à genres est refusé : " + equipement.Refus);
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            if (reglages != null) Object.DestroyImmediate(reglages);
            if (temps != null) Object.DestroyImmediate(temps);
        }

        T Poser<T>(T objet) where T : Object
        {
            poses.Add(objet);
            return objet;
        }

        // Pose le mannequin à `distance` du héros, de centre à centre, droit devant (+z).
        void Eloigner(float distance)
        {
            mannequin.transform.position = controle.transform.position + Vector3.forward * distance;
            Physics.SyncTransforms();
        }

        // Porte l'objet `nom` du fichier d'objets à genres.
        Objet Porter(string nom)
        {
            var objet = equipement.Butin.Trouver(nom);
            Assert.That(objet, Is.Not.Null, "le fichier d'objets à genres n'a pas « " + nom + " » : le test ne prouve rien");
            equipement.Echanger(objet.Emplacement, objet);
            return objet;
        }

        void PoserLHorloge(int tempsDuMorceau, double ecartMs) =>
            source.TempsDsp = horloge.Depart + tempsDuMorceau * DureeDUnTemps + ecartMs / 1000;

        int frappes;

        // Le héros attaque vers +z, son geste jugé à `ecartMs` d'un temps ; il avance jusqu'au coup qui touche le
        // mannequin, puis jusqu'à être libre. Rend ce qu'a valu le coup.
        float Frapper(double ecartMs)
        {
            PoserLHorloge(TEMPS_VISE + 2 * frappes++, ecartMs);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "l'attaque est refusée");
            int avant = mannequin.CoupsRecus;
            for (int pas = 0; mannequin.CoupsRecus == avant; pas++)
            {
                Assert.That(pas, Is.LessThan(PAS_MAX), "le coup n'a pas touché le mannequin");
                controle.Avancer(PAS);
            }
            Libre();
            return mannequin.DerniersDegats;
        }

        float HorsDuTemps() => Frapper(DemiTempsMs);
        float SurLeTemps() => Frapper(0);

        void Libre()
        {
            for (int pas = 0; pas < PAS_MAX && controle.Automate.Etat != EtatDuHeros.Libre; pas++) controle.Avancer(PAS);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros ne redevient pas libre");
        }

        // Les dégâts qu'une arme doit porter hors du temps, tirés des données : ceux de son genre, ou du réglage sans genre,
        // plus l'effet de dégâts de l'équipement, sous son plafond.
        float Attendu(Objet arme)
        {
            float base_ = arme != null && arme.Genre != null ? (float)arme.Genre.Degats : reglages.suiteDeLAttaque[0].degats;
            return base_ + (float)equipement.Equipement.Effet(TypeDEffet.Degats);
        }

        // Rouge d'abord : chaque arme porte ses dégâts exacts hors du temps, et × (1 + bonus) sur le temps.
        [TestCase(null)]
        [TestCase("hache-du-grand-ampli")]
        [TestCase("faux-a-cable")]
        [TestCase("pic-a-ressort")]
        [TestCase("lance-a-bobine")]
        [TestCase("masse-de-ferraille")]
        public void ChaqueArmePorteSesDegatsExactsHorsDuTempsEtLeBonusSurLeTemps(string nom)
        {
            PoserLaScene();
            var arme = nom != null ? Porter(nom) : null;
            float attendu = Attendu(arme);
            float hors = HorsDuTemps();
            Assert.That(gestes[gestes.Count - 1].Juge && !gestes[gestes.Count - 1].SurLeTemps, Is.True, "le coup au demi-temps n'est pas jugé hors du temps : le test ne prouve rien");
            Assert.That(hors, Is.EqualTo(attendu).Within(TOLERANCE), (nom ?? "sans arme") + " : hors du temps, le coup ne porte pas ses dégâts entiers");
            float sur = SurLeTemps();
            Assert.That(gestes[gestes.Count - 1].SurLeTemps, Is.True, "le coup pile sur le temps n'est pas jugé sur le temps : le test ne prouve rien");
            Assert.That(sur, Is.EqualTo(attendu * (1 + temps.bonusDeDegats)).Within(TOLERANCE), (nom ?? "sans arme") + " : sur le temps, le coup n'a pas le bonus du temps");
        }

        // Les chiffres de la fiche : la masse de ferraille vaut 22 + 4 = 26, et 39 sur le temps ; la lance à bobine 6 + 2 = 8,
        // et 12 sur le temps.
        [TestCase("masse-de-ferraille", MASSE_DE_FERRAILLE_HORS_DU_TEMPS, MASSE_DE_FERRAILLE_SUR_LE_TEMPS)]
        [TestCase("lance-a-bobine", LANCE_A_BOBINE_HORS_DU_TEMPS, LANCE_A_BOBINE_SUR_LE_TEMPS)]
        public void LEffetDeDegatsSAjouteAuCoupDuGenre(string nom, float hors, float sur)
        {
            PoserLaScene();
            Porter(nom);
            mannequin.Fabriquer();
            Assert.That(HorsDuTemps(), Is.EqualTo(hors).Within(TOLERANCE), nom + " hors du temps");
            Assert.That(ChiffresDesDegatsTests.Dernier(controle).texte, Is.EqualTo(Mathf.RoundToInt(hors).ToString()), "le chiffre du coup de " + nom + " n'est pas ses dégâts");
            Assert.That(mannequin.Ecrit, Is.Empty, "le mannequin touché garde son nom");
            Assert.That(SurLeTemps(), Is.EqualTo(sur).Within(TOLERANCE), nom + " sur le temps");
            Assert.That(controle.DegatsDe(ActionDuHeros.Speciale), Is.EqualTo(reglages.degatsDeLaSpeciale), "l'arme change la spéciale");
            Assert.That(controle.DegatsDe(ActionDuHeros.Ultime), Is.EqualTo(reglages.degatsDeLUltime), "l'arme change l'ultime");
        }

        // Ce que la démo promet : un coup de masse de ferraille sur le temps retire 39 points au lourd, celui du catalogue livré.
        [Test]
        public void UnCoupDeMasseSurLeTempsRetire39PointsAuLourd()
        {
            PoserLaScene();
            Porter("masse-de-ferraille");
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            var reglagesDuLourd = catalogue.Trouver("lourd");
            Assert.That(reglagesDuLourd, Is.Not.Null, "le catalogue n'a pas de lourd : le test ne prouve rien");
            Assert.That(reglagesDuLourd.pointsDeVie, Is.GreaterThan(MASSE_DE_FERRAILLE_SUR_LE_TEMPS), "le lourd tombe d'un coup de masse : le test ne lirait pas ce qu'il perd");
            // Le mannequin s'écarte : seul le lourd est devant le héros, au contact et un peu plus.
            Eloigner(-10);
            var pieds = controle.transform.position;
            pieds.y = controle.Corps.bounds.min.y;
            var lourd = catalogue.Fabriquer("lourd", pieds + Vector3.forward * (controle.Corps.radius + reglagesDuLourd.rayonDuCorps + 0.2f), controle, horloge, Vector3.back);
            Poser(lourd.gameObject);
            Poser(lourd.Zone.gameObject);
            Physics.SyncTransforms();

            PoserLHorloge(TEMPS_VISE, 0);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            Assert.That(gestes[gestes.Count - 1].SurLeTemps, Is.True, "le coup pile sur le temps n'est pas jugé sur le temps : le test ne prouve rien");
            for (int pas = 0; pas < PAS_MAX && lourd.Automate.PointsDeVie == reglagesDuLourd.pointsDeVie; pas++) controle.Avancer(PAS);
            Assert.That(reglagesDuLourd.pointsDeVie - lourd.Automate.PointsDeVie, Is.EqualTo(MASSE_DE_FERRAILLE_SUR_LE_TEMPS).Within(TOLERANCE),
                "le coup de masse sur le temps ne retire pas 39 points au lourd");
        }

        // Le plafond de l'effet de dégâts tient sur le coup du genre : la masse de ferraille (+4), la peau à clous (+2) et le
        // croc de fonte (+4) font 22 + 5, pas 22 + 10.
        [Test]
        public void LePlafondDesDegatsTientSurLeCoupDuGenre()
        {
            PoserLaScene();
            var masse = Porter("masse-de-ferraille");
            Porter("peau-a-clous");
            Porter("croc-de-fonte");
            double plafond = equipement.Butin.Plafond(TypeDEffet.Degats);
            double somme = equipement.Equipement.Portes.Where(o => o.Effet == TypeDEffet.Degats).Sum(o => o.ValeurDEffet);
            Assert.That(somme, Is.GreaterThan(plafond), "les objets portés ne dépassent pas le plafond : le test ne prouve rien");
            Assert.That(HorsDuTemps(), Is.EqualTo((float)masse.Genre.Degats + (float)plafond).Within(TOLERANCE), "l'effet de dégâts passe son plafond sur le coup de la masse");
        }

        // Un échange au seuil pendant l'élan ne change pas le coup parti : la lance pressée garde son élan, sa portée et ses
        // dégâts quand la masse prend sa place ; la masse pressée garde les siens quand la lance prend sa place. La pression
        // suivante prend l'arme portée.
        [Test]
        public void UnEchangePendantLElanNeChangePasLeCoup()
        {
            PoserLaScene();
            var lance = Porter("lance-a-bobine");
            var masse = equipement.Butin.Trouver("masse-de-ferraille");
            // Hors de la portée de la masse, à celle de la lance : la portée du coup se voit au mannequin touché.
            Eloigner((float)masse.Genre.Portee + mannequin.Rayon + ((float)lance.Genre.Portee - (float)masse.Genre.Portee) / 2);

            PoserLHorloge(TEMPS_VISE, DemiTempsMs);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            float elanDeLaLance = (float)lance.Genre.Elan;
            controle.Avancer(elanDeLaLance / 2);
            equipement.Echanger(masse.Emplacement, masse);
            Assert.That(controle.Genre, Is.SameAs(masse.Genre), "l'échange n'a pas changé l'arme portée : le test ne prouve rien");
            controle.Avancer(elanDeLaLance / 2 + PAS);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Coup), "le coup de la lance prend l'élan de la masse");
            Assert.That(controle.Automate.AttaqueEnCours.genre, Is.SameAs(lance.Genre));
            Assert.That(mannequin.CoupsRecus, Is.EqualTo(1), "le coup de la lance ne porte plus à sa portée");
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(LANCE_A_BOBINE_HORS_DU_TEMPS).Within(TOLERANCE), "le coup de la lance prend les dégâts de la masse");
            Libre();

            // La pression suivante prend la masse ; un échange pour la lance pendant son élan ne l'abrège pas.
            Eloigner(controle.Corps.radius + mannequin.Rayon + 0.2f);
            PoserLHorloge(TEMPS_VISE + 2, DemiTempsMs);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            Assert.That(controle.Automate.AttaqueEnCours.genre, Is.SameAs(masse.Genre), "la pression qui suit l'échange ne prend pas l'arme portée");
            equipement.Echanger(lance.Emplacement, lance);
            controle.Avancer((float)masse.Genre.Elan / 2);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Elan), "l'élan de la masse prend celui de la lance");
            int avant = mannequin.CoupsRecus;
            for (int pas = 0; pas < PAS_MAX && mannequin.CoupsRecus == avant; pas++) controle.Avancer(PAS);
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(MASSE_DE_FERRAILLE_HORS_DU_TEMPS).Within(TOLERANCE), "le coup de la masse prend les dégâts de la lance");
        }

        // Sans arme, ou avec une arme sans genre, chaque chiffre de l'attaque est celui du premier coup de la suite des réglages livrés,
        // et ses phases durent ce qu'il dit.
        [TestCase(null)]
        [TestCase("hache-du-grand-ampli")]
        [TestCase("faux-a-cable")]
        public void SansGenreChaqueChiffreEstCeluiDesReglages(string nom)
        {
            PoserLaScene();
            if (nom != null) Assert.That(Porter(nom).Genre, Is.Null, nom + " nomme un genre : le test ne prouve rien");
            Assert.That(controle.Genre, Is.Null);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            var a = controle.Automate.AttaqueEnCours;
            var premier = reglages.suiteDeLAttaque[0];
            Assert.That(a.genre, Is.Null);
            Assert.That(a.elan, Is.EqualTo(premier.elan));
            Assert.That(a.coup, Is.EqualTo(premier.coup));
            Assert.That(a.recuperation, Is.EqualTo(premier.recuperation));
            Assert.That(a.portee, Is.EqualTo(premier.portee));
            Assert.That(a.demiAngle, Is.EqualTo(premier.demiAngle));
            Assert.That(a.degats, Is.EqualTo(premier.degats));
            Assert.That(a.enchaine, Is.True, "l'attaque sans genre n'enchaîne pas");

            var h = controle.Automate;
            h.Avancer(premier.elan * 0.99f);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Elan));
            h.Avancer(premier.elan * 0.02f);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Coup));
            h.Avancer(premier.coup);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Recuperation));
            h.Avancer(premier.recuperation);
            Assert.That(h.Etat, Is.EqualTo(EtatDuHeros.Libre));
        }

        // Avec un genre, chaque chiffre de l'attaque est celui du fichier d'objets à genres.
        [TestCase("lance-a-bobine", ESTOC)]
        [TestCase("pic-a-ressort", ESTOC)]
        [TestCase("masse-de-ferraille", MASSE)]
        public void AvecUnGenreChaqueChiffreEstCeluiDuFichier(string nom, string genre)
        {
            PoserLaScene();
            var objet = Porter(nom);
            Assert.That(objet.Genre, Is.Not.Null.And.Property("Nom").EqualTo(genre), nom + " ne nomme pas le genre " + genre);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            var a = controle.Automate.AttaqueEnCours;
            var g = objet.Genre;
            Assert.That(a.genre, Is.SameAs(g));
            Assert.That(a.elan, Is.EqualTo((float)g.Elan));
            Assert.That(a.coup, Is.EqualTo((float)g.Coup));
            Assert.That(a.recuperation, Is.EqualTo((float)g.Recuperation));
            Assert.That(a.portee, Is.EqualTo((float)g.Portee));
            Assert.That(a.demiAngle, Is.EqualTo((float)g.DemiAngle));
            Assert.That(a.degats, Is.EqualTo((float)g.Degats));
            Assert.That(a.enchaine, Is.EqualTo(g.Enchaine));
        }

        // Seul le temps récompense : un estoc pressé au contretemps part entier, sans bonus et sans charger l'ultime.
        [Test]
        public void UnEstocAuContretempsPartEntierSansBonusNiCharge()
        {
            PoserLaScene();
            Porter("lance-a-bobine");
            Assert.That(HorsDuTemps(), Is.EqualTo(LANCE_A_BOBINE_HORS_DU_TEMPS).Within(TOLERANCE), "l'estoc au contretemps ne part pas entier");
            var geste = gestes[gestes.Count - 1];
            Assert.That(geste.Juge, Is.True, "le geste n'a pas été jugé : le test ne prouve rien");
            Assert.That(geste.SurLeTemps, Is.False, "le contretemps est jugé sur le temps");
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(0), "l'estoc au contretemps charge l'ultime");
        }
    }
}
