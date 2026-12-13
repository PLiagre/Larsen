using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La scène de la run montée loin de l'arène : un vrai héros, son morceau sur une horloge audio posée par le test, son
    // combo, ce qu'il porte, une salle à deux portes, le seuil, le marchand, la relance, la bourse, les mots, l'écran de
    // fin, et la run
    // reliée au fichier de run du jeu (ou au fichier complet, à deux lieux, pour un test du code gelé), aux vingt-quatre salles
    // livrées et aux places des deux lieux. Les essais y jouent leurs gestes ; les ennemis sont
    // abattus par le test, chacun à la première image où il se touche : celle qui suit son entrée, ou la fin de sa sortie
    // de la neige.
    public abstract class RunEnSceneEnEssai : InputTestFixture
    {
        public const string CHEMIN_DE_LA_RUN = "Assets/Larsen/Run/RunDuJeu.txt";
        // Le fichier de run à deux lieux, la fonderie puis les orgues, gardé hors du build : les tests du code gelé (les
        // lieux, la borne, le sonneur) se jouent sur lui.
        public const string CHEMIN_DE_LA_RUN_COMPLETE = "Assets/Larsen/Run/RunDesDeuxLieux.txt";
        public const string DOSSIER_DES_SALLES = "Assets/Larsen/Salles/Run";
        public const string DOSSIER_DES_SALLES_DES_ORGUES = "Assets/Larsen/Salles/Orgues";
        public const string CHEMIN_DE_L_AMBIANCE = "Assets/Larsen/Ambiance/ReglagesDeLAmbiance.asset";
        public const string FONDERIE = "fonderie";
        public const string ORGUES = "orgues";
        public const string CHEMIN_DES_REGLAGES_DE_LA_RUN = "Assets/Larsen/Run/ReglagesDeLaRun.asset";
        protected static readonly Vector3 AILLEURS = new Vector3(-900, 0, 900);
        protected static readonly string[] ENTREES = { "nord-est", "nord-ouest", "sud-est", "sud-ouest" };
        protected const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel le héros entre dans le cercle : la première salle s'ouvre au temps suivant.
        protected const int TEMPS_DE_L_ENTREE = 8;
        // Une image tous les quarts de temps.
        protected const double PAS = 0.25;
        // Le plus de temps qu'une salle peut durer avant que le test la dise bloquée : ses vagues partent au plus tard au
        // temps 64 après son ouverture.
        protected const int TEMPS_MAX_PAR_SALLE = 200;
        // Les temps qu'une pause dure, et ceux qu'on reste dans une halte.
        protected const int TEMPS_DE_PAUSE = 40;
        protected const int TEMPS_A_LA_HALTE = 2;
        // Les gestes justes qui font monter le combo et charger l'ultime avant de passer une porte.
        protected const int GESTES = 3;
        protected const string HALTE = "halte";
        // La taille de l'écran sur lequel les mots se placent.
        protected const int LARGEUR_DE_L_ECRAN = 1600, HAUTEUR_DE_L_ECRAN = 900;
        protected const float IMAGE_S = 1f / 60f;
        // Des points qui vident n'importe quelle part du boss d'un seul coup.
        protected const float COUP_QUI_VIDE = 100000;
        // Les douze salles de la fonderie, puis les douze des Orgues, dans l'ordre de leur nom.
        protected static readonly string[] NOMS_DES_SALLES = Enumerable.Range(1, 3).SelectMany(s => Enumerable.Range(1, 4).Select(r => "serie-" + s + "-salle-" + r)).ToArray();
        protected static readonly string[] NOMS_DES_SALLES_DES_ORGUES = Enumerable.Range(1, 3).SelectMany(s => Enumerable.Range(1, 4).Select(r => "orgues-" + s + "-" + r)).ToArray();

        protected sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        // Une source qui ne joue rien : l'horloge ne se recale pas sur elle.
        protected sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        protected ReglagesDuHeros reglages;
        protected ReglagesDuTemps temps;
        protected ReglagesDesCouches couches;
        protected ReglagesDeLaSalle reglagesDeLaSalle;
        protected ReglagesDuButin reglagesDuButin;
        protected ReglagesDeLaRun reglagesDeLaRun;
        protected ControleDuHeros controle;
        protected HorlogeDuMorceau horloge;
        protected ComboDuHeros combo;
        protected EquipementDuHeros equipement;
        protected ControleDeLaSalle salle;
        protected Porte porte;
        protected Porte secondePorte;
        protected ButinDuSeuil seuil;
        protected EmplacementsDuHeros cases;
        protected BourseDuHeros bourse;
        protected Relance relance;
        protected ControleDeLaRun run;
        protected MarchandDeLaHalte marchand;
        protected MotsDesPortes mots;
        protected EcranDeFin fin;
        protected ReglagesDuMorceauEnSections morceauDuBoss;
        protected ReglagesDuMorceauEnSections morceauDuSonneur;
        protected ControleDuBoss boss;
        protected Camera vue;
        protected SourceAudioPosee source;
        // Le temps du morceau en cours que la dernière image a atteint, compté sur ce morceau.
        protected double atteint;
        // Le morceau sur lequel `atteint` se compte, et la durée d'un de ses temps.
        int morceauAtteint;
        double dureeAtteinte;
        protected readonly List<Object> aDetruire = new List<Object>();

        protected double DureeDUnTemps => 60.0 / temps.tempo;
        // La durée d'un temps du morceau qui joue : celui des salles, ou celui du boss.
        protected double DureeDUnTempsEnCours => horloge.ReglagesEnSections != null ? 60.0 / horloge.ReglagesEnSections.tempo : DureeDUnTemps;
        protected Butin Butin => equipement.Butin;
        // Le fichier de run que la run d'essai lit : celui du jeu, ou le fichier complet pour un test du code gelé.
        protected virtual string CheminDuFichierDeRun => CHEMIN_DE_LA_RUN;

        // Les vingt-quatre fichiers de salle livrés : les douze de la fonderie, puis les douze des Orgues, chaque dossier dans
        // l'ordre de leur nom.
        public static TextAsset[] SallesLivrees() => SallesDuDossier(DOSSIER_DES_SALLES).Concat(SallesDuDossier(DOSSIER_DES_SALLES_DES_ORGUES)).ToArray();

        // Les fichiers de salle d'un dossier du projet (`Assets/…`), dans l'ordre de leur nom.
        public static TextAsset[] SallesDuDossier(string dossierDuProjet)
        {
            var dossier = Path.Combine(Application.dataPath, "..", dossierDuProjet);
            Assert.That(Directory.Exists(dossier), Is.True, "le dossier des salles est introuvable : " + dossier);
            return Directory.GetFiles(dossier, "*.txt").OrderBy(f => f, StringComparer.Ordinal)
                .Select(f => AssetDatabase.LoadAssetAtPath<TextAsset>(dossierDuProjet + "/" + Path.GetFileName(f))).ToArray();
        }

        // Les deux lieux du jeu, comme l'arène les relie : la fonderie sur le morceau des salles et l'ambiance de l'arène,
        // les Orgues sur leur morceau et leur ambiance.
        public static LieuEnScene[] LieuxLivres()
        {
            var ambiance = AssetDatabase.LoadAssetAtPath<ReglagesDeLAmbiance>(CHEMIN_DE_L_AMBIANCE);
            var morceauDesOrgues = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(MorceauDesOrguesTests.CHEMIN);
            var ambianceDesOrgues = AssetDatabase.LoadAssetAtPath<ReglagesDeLAmbiance>(AmbianceDesOrguesTests.CHEMIN);
            Assert.That(ambiance, Is.Not.Null, "l'ambiance de l'arène n'est pas à " + CHEMIN_DE_L_AMBIANCE);
            Assert.That(morceauDesOrgues, Is.Not.Null, "le morceau des Orgues n'est pas à " + MorceauDesOrguesTests.CHEMIN);
            Assert.That(ambianceDesOrgues, Is.Not.Null, "l'ambiance des Orgues n'est pas à " + AmbianceDesOrguesTests.CHEMIN);
            return new[]
            {
                new LieuEnScene { nom = FONDERIE, morceau = null, ambiance = ambiance },
                new LieuEnScene { nom = ORGUES, morceau = morceauDesOrgues, ambiance = ambianceDesOrgues },
            };
        }

        // Les boss des autres lieux, comme l'arène les relie : le sonneur des Orgues, son fichier de boss, `morceau` pour son
        // morceau (une copie du morceau livré) et son type au catalogue.
        public static BossDUnLieu[] AutresBossLivres(ReglagesDuMorceauEnSections morceau)
        {
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(SonneurTests.CHEMIN_DU_FICHIER);
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(SonneurTests.CHEMIN_DES_REGLAGES);
            Assert.That(fichier, Is.Not.Null, "le fichier du sonneur n'est pas à " + SonneurTests.CHEMIN_DU_FICHIER);
            Assert.That(reglages, Is.Not.Null, "les réglages du sonneur ne sont pas à " + SonneurTests.CHEMIN_DES_REGLAGES);
            return new[] { new BossDUnLieu { fichier = fichier, morceau = morceau, type = reglages.type } };
        }

        public override void Setup()
        {
            base.Setup();
            reglages = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();
            reglagesDeLaSalle = SalleEnSceneTests.ReglagesLivres();
            aDetruire.AddRange(new Object[] { reglages, temps, couches, reglagesDeLaSalle });
            reglagesDuButin = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            Assert.That(reglagesDuButin, Is.Not.Null);
            reglagesDeLaRun = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(CHEMIN_DES_REGLAGES_DE_LA_RUN);
            Assert.That(reglagesDeLaRun, Is.Not.Null, "les réglages de la run ne sont pas à " + CHEMIN_DES_REGLAGES_DE_LA_RUN);

            controle = Poser(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(AILLEURS + Vector3.up);

            horloge = Poser(new GameObject("Morceau d'essai", typeof(AudioSource))).AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            horloge.FabriqueDesSorties = (c, audio) => new SortieMuette();
            source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            equipement = Poser(new GameObject("Équipement d'essai")).AddComponent<EquipementDuHeros>();
            equipement.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(equipement.Preparer(), Is.True, "le fichier d'objets du jeu est refusé : " + equipement.Refus);

            combo = Poser(new GameObject("Combo d'essai")).AddComponent<ComboDuHeros>();
            combo.heros = controle;
            combo.horloge = horloge;
            combo.reglages = couches;
            combo.Brancher();

            PoserLaSalle();

            seuil = Poser(new GameObject("Seuil d'essai")).AddComponent<ButinDuSeuil>();
            seuil.reglages = reglagesDuButin;
            seuil.equipement = equipement;
            seuil.salle = salle;
            seuil.heros = controle;
            seuil.horloge = horloge;
            seuil.matiere = salle.matiereDuCercle;
            salle.seuil = seuil;

            run = Poser(new GameObject("Run d'essai")).AddComponent<ControleDeLaRun>();
            run.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(CheminDuFichierDeRun);
            Assert.That(run.fichier, Is.Not.Null, "le fichier de run n'est pas à " + CheminDuFichierDeRun);
            run.salles = SallesLivrees();
            run.lieux = LieuxLivres();
            run.salle = salle;
            run.heros = controle;
            run.horloge = horloge;
            run.equipement = equipement;
            run.seuil = seuil;
            run.reglages = reglagesDeLaRun;

            // Les boss du jeu, que la run engage après la dernière halte de leur lieu : le premier à la fonderie, le sonneur
            // aux Orgues. Leur cercle et leur arrivée posés dans la salle d'essai, à l'écart du cercle de départ et des portes.
            morceauDuBoss = SectionsEnSceneTests.BossLivre();
            morceauDuSonneur = MorceauDuSonneurTests.SonneurLivre();
            aDetruire.Add(morceauDuBoss);
            aDetruire.Add(morceauDuSonneur);
            boss = Poser(new GameObject("Boss d'essai")).AddComponent<ControleDuBoss>();
            boss.catalogue = TroisEnnemisTests.CatalogueLivre();
            boss.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(TroisEnnemisTests.CHEMIN_DU_FICHIER_DU_BOSS);
            boss.morceau = morceauDuBoss;
            boss.autresBoss = AutresBossLivres(morceauDuSonneur);
            boss.heros = controle;
            boss.horloge = horloge;
            boss.salle = salle;
            boss.run = run;
            boss.cercle = Enfant(salle.transform, "Cercle du boss", new Vector3(-3.5f, 0, -3.5f));
            boss.arrivee = Enfant(salle.transform, "Arrivée du boss", new Vector3(0, 0, 6.5f));
            Assert.That(boss.Preparer(), Is.True, "le boss du jeu ne se prépare pas : " + boss.Refus);
            Assert.That(boss.SeJoue(SonneurTests.NOM_DU_FICHIER), Is.True, "le sonneur ne se joue pas : " + boss.PourquoiIlNeSeJouePas(SonneurTests.NOM_DU_FICHIER));
            run.boss = boss;
            run.Brancher();
            portesPassees = 0;
            run.UnePorteEstPassee += () => portesPassees++;
            combo.run = run;

            marchand = Poser(new GameObject("Marchand d'essai")).AddComponent<MarchandDeLaHalte>();
            marchand.reglages = reglagesDeLaRun;
            marchand.run = run;
            marchand.heros = controle;
            marchand.equipement = equipement;
            marchand.seuil = seuil;
            marchand.salle = salle;
            marchand.matiere = salle.matiereDuCercle;
            marchand.decor = DecorDesSallesTests.DecorLivre();
            marchand.veilleuse = AssetDatabase.LoadAssetAtPath<CorpsDeLaVeilleuse>(CorpsDeLaVeilleuseAuBuild.CHEMIN);
            Assert.That(marchand.veilleuse, Is.Not.Null, "le corps de la veilleuse n'est pas à " + CorpsDeLaVeilleuseAuBuild.CHEMIN);
            marchand.Brancher();

            cases = Poser(new GameObject("Cases d'essai")).AddComponent<EmplacementsDuHeros>();
            cases.equipement = equipement;
            cases.reglages = reglagesDuButin;
            cases.combo = combo;

            bourse = Poser(new GameObject("Bourse d'essai")).AddComponent<BourseDuHeros>();
            bourse.reglages = reglagesDeLaRun;
            bourse.run = run;
            bourse.cases = cases;
            bourse.horloge = horloge;
            bourse.Brancher();

            relance = Poser(new GameObject("Relance d'essai")).AddComponent<Relance>();
            relance.heros = controle;
            relance.salle = salle;
            relance.combo = combo;
            relance.equipement = equipement;
            relance.seuil = seuil;
            relance.run = run;
            relance.boss = boss;
            relance.Brancher();

            // La caméra des mots : au-dessus de la salle d'essai, tournée vers ses portes.
            vue = Poser(new GameObject("Caméra d'essai")).AddComponent<Camera>();
            vue.transform.position = AILLEURS + new Vector3(0, 12, 2);
            vue.transform.LookAt(AILLEURS + new Vector3(0, 0.5f, 10));

            mots = Poser(new GameObject("Mots d'essai")).AddComponent<MotsDesPortes>();
            mots.reglages = reglagesDeLaRun;
            mots.run = run;
            mots.salle = salle;
            mots.heros = controle;
            mots.vue = vue;

            fin = Poser(new GameObject("Écran de fin d'essai")).AddComponent<EcranDeFin>();
            fin.horloge = horloge;
            fin.heros = controle;
            fin.combo = combo;
            fin.relance = relance;
            fin.run = run;
            fin.boss = boss;

            Physics.SyncTransforms();
            morceauAtteint = horloge.NumeroDuMorceau;
            dureeAtteinte = DureeDUnTempsEnCours;
            Image(TEMPS_DE_L_ENTREE - 1);
        }

        public override void TearDown()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
            foreach (var dossier in dossiersDuJoueur)
                if (Directory.Exists(dossier)) Directory.Delete(dossier, true);
            dossiersDuJoueur.Clear();
            base.TearDown();
        }

        readonly List<string> dossiersDuJoueur = new List<string>();

        // Un chemin de fichier du joueur dans un dossier temporaire neuf, supprimé après le test ; le fichier n'existe pas.
        protected string CheminDUnFichierDuJoueur()
        {
            string dossier = Path.Combine(Path.GetTempPath(), "larsen-joueur-" + Guid.NewGuid().ToString("N"));
            dossiersDuJoueur.Add(dossier);
            return Path.Combine(dossier, FichierDuJoueur.NOM_DU_FICHIER);
        }

        // La run lit et enregistre l'état du joueur dans un fichier à elle, qui contient `texte` (nul : aucun fichier) ; rend
        // son chemin. L'objet que ce fichier garde est porté tout de suite.
        protected string UtiliserUnFichierDuJoueur(string texte)
        {
            string chemin = CheminDUnFichierDuJoueur();
            if (texte != null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(chemin));
                File.WriteAllText(chemin, texte);
            }
            run.UtiliserLeFichierDuJoueur(chemin);
            Assert.That(run.Preparer(), Is.True, "la run ne se prépare pas : " + run.Refus);
            return chemin;
        }

        protected GameObject Poser(GameObject objet)
        {
            aDetruire.Add(objet);
            return objet;
        }

        static Transform Enfant(Transform parent, string nom, Vector3 ou)
        {
            var enfant = new GameObject(nom).transform;
            enfant.SetParent(parent, false);
            enfant.localPosition = ou;
            return enfant;
        }

        // La salle d'essai : son cercle de départ à l'écart du héros, quatre entrées aux coins, deux portes au nord, de part
        // et d'autre du milieu.
        protected void PoserLaSalle()
        {
            var objet = Poser(new GameObject("Salle d'essai"));
            objet.transform.position = AILLEURS;
            salle = objet.AddComponent<ControleDeLaSalle>();
            salle.reglages = reglagesDeLaSalle;
            salle.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Larsen/Salles/SalleDuJeu.txt");
            salle.catalogue = TroisEnnemisTests.CatalogueLivre();
            salle.heros = controle;
            salle.horloge = horloge;
            salle.matiereDuCercle = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Anneau.mat");
            salle.matiereDesEntrees = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Repere.mat");

            var depart = new GameObject("Départ");
            depart.transform.SetParent(objet.transform, false);
            depart.transform.localPosition = new Vector3(3.5f, 0, -3.5f);
            salle.depart = depart.transform;

            var coins = new[] { new Vector3(7, 0, 7), new Vector3(-7, 0, 7), new Vector3(7, 0, -7), new Vector3(-7, 0, -7) };
            salle.entrees = new Transform[ENTREES.Length];
            for (int i = 0; i < ENTREES.Length; i++)
            {
                var entree = new GameObject(ENTREES[i]);
                entree.transform.SetParent(objet.transform, false);
                entree.transform.localPosition = coins[i];
                salle.entrees[i] = entree.transform;
            }

            porte = PoserUnePorte("Porte d'essai", -2.5f);
            secondePorte = PoserUnePorte("Seconde porte d'essai", 2.5f);
            salle.porte = porte;
            salle.secondePorte = secondePorte;
        }

        protected Porte PoserUnePorte(string nom, float x)
        {
            var battant = Poser(GameObject.CreatePrimitive(PrimitiveType.Cube));
            battant.name = nom;
            battant.transform.position = AILLEURS + new Vector3(x, 0.5f, 10);
            battant.transform.localScale = new Vector3(3, 1, 0.5f);
            return battant.AddComponent<Porte>();
        }

        // Pose l'horloge audio au temps `t` du morceau qui joue, puis joue une image : le combo, la salle, la run, le boss.
        // Quand le morceau a changé depuis l'image d'avant (la porte du boss, la relance), `t` se comptait encore sur
        // l'ancien, depuis `atteint` : l'horloge audio avance d'autant, sans saut, et les temps se recomptent sur le
        // nouveau, délai de son départ compris (un temps négatif).
        protected void Image(double t)
        {
            if (horloge.NumeroDuMorceau != morceauAtteint)
            {
                double instant = source.TempsDsp + (t - atteint) * dureeAtteinte;
                morceauAtteint = horloge.NumeroDuMorceau;
                t = (instant - horloge.Depart) / DureeDUnTempsEnCours;
            }
            atteint = t;
            dureeAtteinte = DureeDUnTempsEnCours;
            source.TempsDsp = horloge.Depart + t * dureeAtteinte;
            combo.Actualiser();
            salle.Actualiser();
            run.Actualiser();
            // Le boss ne marche pas : seul le temps de l'horloge audio le fait jouer.
            boss.Actualiser(0);
            marchand.Actualiser();
            cases.Actualiser();
            bourse.Actualiser();
            mots.Actualiser(LARGEUR_DE_L_ECRAN, HAUTEUR_DE_L_ECRAN);
            fin.Avancer(0, false, false);
        }

        // Joue une image tous les quarts de temps, du temps `de` au temps `a`. Chaque image part de celle d'avant : quand le
        // morceau change en chemin, les quarts de temps suivants se comptent sur le nouveau.
        protected void Jouer(double de, double a)
        {
            double duree = a - de;
            if (duree < 0) return;
            Image(de);
            for (double joue = PAS; joue <= duree; joue += PAS) Image(atteint + PAS);
        }

        // Le héros entre dans le cercle au milieu du temps `temps` : la run part, et sa première salle s'ouvre au temps suivant.
        protected void EntrerDansLeCercle(double temps)
        {
            controle.Placer(salle.depart.position + Vector3.up);
            Physics.SyncTransforms();
            Image(temps + 0.5);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "le héros dans le cercle ne lance pas la première salle");
        }

        // Un coup qui retire à l'ennemi toute la vie qu'il a, celle du réglage ou celle qu'une contrainte a endurcie. Un
        // ennemi encore dans la neige à l'horloge posée ne se touche pas, et le coup ne lui fait rien.
        protected void Abattre(ControleDeLEnnemi ennemi)
        {
            SalleLivreeEnEssai.FinirLaSortie(ennemi);
            ennemi.Encaisser(reglages, ennemi.Automate.PointsDeVie);
        }

        // Joue la salle en cours image par image, chaque ennemi abattu à la première image où il se touche : celle qui suit
        // son entrée, ou la fin de sa sortie de la neige. Jusqu'à l'image qui la nettoie. Rend les ennemis abattus et le
        // cuivre que la bourse a gagné à cette image ; avant elle, la bourse ne bouge pas.
        protected (int abattus, int gain) Nettoyer()
        {
            int abattus = 0;
            double fin = atteint + TEMPS_MAX_PAR_SALLE;
            while (true)
            {
                Assert.That(atteint, Is.LessThan(fin), "la salle " + salle.fichier.name + " ne se nettoie pas");
                foreach (var ennemi in salle.Ennemis.ToList())
                {
                    if (!SalleLivreeEnEssai.FinirLaSortie(ennemi)) continue;
                    Abattre(ennemi);
                    abattus++;
                }
                int avant = run.Cuivre;
                int notes = bourse.NotesJouees;
                Assert.That(seuil.Pose, Is.False, "un objet est posé avant que la salle soit nettoyée");
                Image(atteint + PAS);
                if (salle.Etat == EtatDeLaSalle.Nettoyee) return (abattus, run.Cuivre - avant);
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat));
                Assert.That(run.Cuivre, Is.EqualTo(avant), "la bourse gagne avant que la salle soit nettoyée");
                Assert.That(bourse.NotesJouees, Is.EqualTo(notes), "une note sonne avant que la salle soit nettoyée");
                Assert.That(bourse.Ecrit, Is.EqualTo(avant + " cuivre"), "le compteur bouge avant que la salle soit nettoyée");
            }
        }

        // Le héros va sur le seuil et équipe l'objet posé.
        protected void EquiperAuSeuil()
        {
            controle.Placer(seuil.Seuil + Vector3.up);
            Physics.SyncTransforms();
            Assert.That(seuil.Equiper(), Is.True, "le héros sur le seuil n'équipe pas l'objet");
        }

        // Le héros passe la porte `indice` (0 la première, 1 la seconde) à l'image suivante, puis une image passe tous les
        // quarts de temps jusqu'à celle du plus noir, où la run prend la porte : à la sortie, la salle a changé, le voile
        // commence à se lever. La porte de la fin est prise à l'image même. Échoue si le passage ne part pas, ou si la salle
        // ne change pas au bout de la fermeture.
        protected void Franchir(int indice)
        {
            var cible = indice == 0 ? porte : secondePorte;
            Assert.That(cible.Ouverte, Is.True, "la porte " + indice + " est fermée : le héros ne peut pas la passer");
            int passees = portesPassees;
            controle.Placer(cible.transform.position + Vector3.forward * 1.5f);
            Physics.SyncTransforms();
            Image(atteint + PAS);
            Assert.That(run.EnPassage || portesPassees > passees, Is.True, "le héros au-delà de la porte " + indice + " ne lance pas le passage");
            int images = (int)Math.Ceiling(reglagesDeLaRun.tempsDeFermeture / PAS) + 1;
            for (int i = 0; i < images && portesPassees == passees; i++) Image(atteint + PAS);
            Assert.That(portesPassees, Is.EqualTo(passees + 1), "la porte " + indice + " n'est pas prise au bout de la fermeture du voile");
        }

        // Les portes que la run a prises depuis le début du test, comptées par `UnePorteEstPassee`.
        protected int portesPassees;

        // Fait monter l'intensité de cibles touchées, au temps posé, jusqu'au seuil de la couche `couche` (0 pour la première) :
        // le morceau veut alors au moins `couche + 1` couches.
        protected void MonterLIntensiteJusquALaCouche(int couche)
        {
            int seuil = combo.Intensite.Regles.Seuils[couche];
            for (int k = 0; k < couches.intensiteMaximale && combo.Intensite.Valeur < seuil; k++) combo.Signaler(EvenementDuCombat.CibleTouchee);
            Assert.That(combo.Intensite.Valeur, Is.GreaterThanOrEqualTo(seuil), "l'intensité n'atteint pas le seuil de la couche " + (couche + 1) + " : le test ne prouve rien");
            Assert.That(horloge.PlanDesCouches.CouchesVoulues, Is.GreaterThanOrEqualTo(couche + 1), "le morceau ne veut pas " + (couche + 1) + " couches à ce seuil : le test ne prouve rien");
        }

        // `n` parades pressées chacune pile sur un temps, à partir du temps `premier` : le héros ne quitte pas sa place.
        protected void GestesJustes(int n, long premier)
        {
            for (int i = 0; i < n; i++)
            {
                Image(premier + i);
                Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True, "la parade ne part pas");
                for (int pas = 0; pas < 2000 && controle.Automate.Etat != EtatDuHeros.Libre; pas++) controle.Avancer(0.01f);
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros ne redevient pas libre");
            }
        }

        // Le temps de combat sur lequel la salle lancée à l'image `t` doit s'ouvrir : celui qui suit le temps de `t`.
        protected long OuvertureApres(double t) => (long)Math.Floor(t) + 1 - salle.TempsSuspendus;

        // Les ennemis que le cœur lit dans le fichier de la salle `nom`.
        protected int EnnemisDuFichier(string nom)
        {
            var fichier = run.salles.First(f => f.name == nom);
            return Salle.Lire(fichier.text).Vagues.Sum(v => v.Ennemis.Count());
        }

        // Les portes de la salle : celles que la run propose, ouvertes une à une, et deux portes ne promettent jamais la
        // même chose.
        protected void LesPortesSontCellesDe(Run reference, string ou)
        {
            Assert.That(run.Run.Portes.Select(p => p.ToString()), Is.EqualTo(reference.Portes.Select(p => p.ToString())), "les portes ne sont pas celles du cœur, " + ou);
            Assert.That(porte.Ouverte, Is.EqualTo(reference.Portes.Count >= 1), "la première porte, " + ou);
            Assert.That(secondePorte.Ouverte, Is.EqualTo(reference.Portes.Count >= 2), "la seconde porte ne suit pas le nombre de portes proposées, " + ou);
            // Une transformée sans enfant se compare à une autre comme une collection vide : on cherche celle-là, et pas une autre.
            Assert.That(salle.PointsAReperer.Contains(porte.transform), Is.True, "la porte ouverte n'est pas repérée au bord de l'écran, " + ou);
            Assert.That(salle.PointsAReperer.Contains(secondePorte.transform), Is.EqualTo(reference.Portes.Count >= 2), "la seconde porte n'est pas repérée quand elle est ouverte, " + ou);
            if (reference.Portes.Count == 2)
                Assert.That(reference.Portes[0].ToString(), Is.Not.EqualTo(reference.Portes[1].ToString()), "deux portes promettent la même récompense, " + ou);
        }

        // La porte que le test prend : tour à tour celle du cuivre et celle d'un objet, quand la run les propose ; sinon la
        // dernière, pour passer aussi par la seconde porte.
        protected static int Choisir(IReadOnlyList<PorteDeRun> portes, int choix)
        {
            var voulue = choix % 2 == 0 ? NatureDeRecompense.Cuivre : NatureDeRecompense.Objet;
            for (int i = 0; i < portes.Count; i++)
                if (portes[i].Recompense.HasValue && portes[i].Recompense.Value.Nature == voulue) return i;
            return portes.Count - 1;
        }

        // Le mot que dit une porte de la run, écrit à part de `MotsDesPortes.Mot` : « halte », « fin », « boss », « cuivre »,
        // ou le nom de l'emplacement de l'objet promis.
        protected static string MotAttendu(PorteDeRun porte)
        {
            if (porte.Destination == DestinationDePorte.Halte) return "halte";
            if (porte.Destination == DestinationDePorte.Fin) return "fin";
            if (porte.Destination == DestinationDePorte.Boss) return "boss";
            var promesse = porte.Recompense.Value;
            return promesse.Nature == NatureDeRecompense.Cuivre ? "cuivre" : promesse.Emplacement;
        }

        // Joue la run partie jusqu'à sa fin, une salle ou une halte après l'autre : la salle nettoyée, l'objet équipé, puis
        // `aLaPorte` à l'image où les portes sont ouvertes, avant que le héros en passe une. Le héros passe tour à tour la
        // porte du cuivre et celle d'un objet. Au bout, il bat le boss ; `pendantLeBoss` se fait à chaque image du combat,
        // avant la chute.
        protected void JouerLaRunJusquALaFin(Action<string> aLaPorte, Action pendantLeBoss = null)
        {
            int choix = 0;
            while (!run.Finie)
            {
                if (run.AuBoss)
                {
                    BattreLeBoss(pendantLeBoss);
                    continue;
                }
                string ou;
                if (run.Run.Etat == EtatDeRun.EnSalle)
                {
                    ou = "salle " + run.NumeroDeLaSalle;
                    Assert.That(mots.Mots, Is.Empty, "un mot se montre pendant le combat, " + ou);
                    Nettoyer();
                    if (seuil.AuSol != null) EquiperAuSeuil();
                }
                else
                {
                    ou = "halte après la salle " + run.NumeroDeLaSalle;
                    Jouer(atteint + PAS, atteint + TEMPS_A_LA_HALTE);
                }
                aLaPorte(ou);
                Franchir(Choisir(run.Run.Portes, choix++));
            }
        }

        // Joue la première série depuis le cercle, chaque salle nettoyée et son objet équipé, jusqu'à la dernière salle de
        // la série nettoyée : sa seule porte mène à la halte, et le héros ne l'a pas encore passée.
        protected void AllerJusquALaPorteDeLaHalte()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            int choix = 0;
            for (int salles = 0; salles <= run.Plan.Series[0].SallesJouees; salles++)
            {
                Assert.That(run.Run.Etat, Is.EqualTo(EtatDeRun.EnSalle), "la run n'est pas dans une salle de la première série");
                Nettoyer();
                if (seuil.AuSol != null) EquiperAuSeuil();
                if (run.Run.Portes[0].Destination == DestinationDePorte.Halte) return;
                Franchir(Choisir(run.Run.Portes, choix++));
            }
            Assert.Fail("la première série ne mène pas à la halte");
        }

        // Le héros se pose sur la place de l'étal de `emplacement` : elle est à portée.
        protected void AllerA(string emplacement)
        {
            controle.Placer(marchand.PositionDe(emplacement) + Vector3.up);
            Physics.SyncTransforms();
            Assert.That(marchand.EmplacementAPortee(), Is.EqualTo(emplacement), "le héros sur la place de « " + emplacement + " » ne l'a pas à portée");
        }

        // Le héros passe la seule porte de la dernière salle de la série : la run est à la halte.
        protected void EntrerDansLaHalte()
        {
            Assert.That(run.Run.Portes, Is.EqualTo(new[] { PorteDeRun.VersLaHalte }), "la dernière salle de la série n'a pas pour seule porte celle de la halte");
            Franchir(0);
            Assert.That(run.EnHalte, Is.True, "la porte de la dernière salle de la série ne mène pas à la halte");
            Assert.That(salle.EnHalte, Is.True);
        }

        // Mène la run du cœur jusqu'à sa fin sans jouer ses salles ni le combat : chaque salle nettoyée, la dernière porte
        // prise, le boss vaincu ; puis une image.
        protected void FinirLaRunParLeCoeur()
        {
            while (run.Run.Etat != EtatDeRun.Finie)
            {
                if (run.Run.Etat == EtatDeRun.AuBoss)
                {
                    run.Run.VaincreLeBoss();
                    continue;
                }
                if (run.Run.Etat == EtatDeRun.EnSalle) run.Run.Nettoyer();
                run.Run.Prendre(run.Run.Portes.Count - 1);
            }
            Image(atteint + PAS);
        }

        // Joue le combat du boss que la porte de la run a engagé, une image tous les quarts de temps du morceau du boss : à
        // l'image où chaque phase entre, sa part est vidée d'un coup, avant qu'aucun coup n'ait pu frapper le héros. Le boss
        // tombé, la run est finie. `avantLaChute` se fait à chaque image où il est encore debout. Rend les parts vidées.
        protected int BattreLeBoss(Action avantLaChute = null)
        {
            Assert.That(run.AuBoss, Is.True, "la run n'est pas au boss");
            Assert.That(boss.Engage, Is.True, "la porte du boss n'engage pas le boss");
            int videes = 0;
            for (int images = 0; !boss.Vaincu; images++)
            {
                Assert.That(images, Is.LessThan(TEMPS_MAX_PAR_SALLE / PAS), "le boss ne tombe pas");
                Image(atteint + PAS);
                var combat = boss.Combat;
                if (boss.Vaincu || combat == null) continue;
                avantLaChute?.Invoke();
                if (combat.Phase != videes || combat.Chancelle) continue;
                boss.Corps.Encaisser(reglages, COUP_QUI_VIDE, true);
                videes++;
            }
            // Le coup qui vide la dernière part tombe entre deux images, comme celui du héros : l'image où le boss tombe se
            // finit au même temps de l'horloge, et ce qui passe après le héros (l'écran de fin) lit la chute.
            Image(atteint);
            Assert.That(controle.Tombe, Is.False, "le héros est tombé pendant le combat du boss");
            Assert.That(run.Finie, Is.True, "le boss tombé ne finit pas la run");
            return videes;
        }

        // Joue la run partie, chaque salle nettoyée et son objet équipé, chaque porte prise tour à tour vers le cuivre ou un
        // objet, jusqu'à la halte qui suit la dernière série : sa seule porte mène au boss, et le héros ne l'a pas passée.
        // `aLaPorte` se fait à chaque porte ouverte, avant que le héros la passe.
        protected void JouerJusquALaHalteDuBoss(Action<string> aLaPorte = null)
        {
            Assert.That(run.Partie, Is.True, "la run n'est pas partie");
            int choix = 0;
            for (int passages = 0; ; passages++)
            {
                Assert.That(passages, Is.LessThan(run.NombreDeSalles + run.Plan.Haltes), "la run n'arrive pas à la halte du boss");
                string ou;
                if (run.Run.Etat == EtatDeRun.EnSalle)
                {
                    ou = "salle " + run.NumeroDeLaSalle;
                    Nettoyer();
                    if (seuil.AuSol != null) EquiperAuSeuil();
                }
                else
                {
                    Assert.That(run.EnHalte, Is.True, "la run n'est ni dans une salle ni à la halte");
                    ou = "halte après la salle " + run.NumeroDeLaSalle;
                    Jouer(atteint + PAS, atteint + TEMPS_A_LA_HALTE);
                    if (run.Run.Portes[0].Destination == DestinationDePorte.Boss) return;
                }
                aLaPorte?.Invoke(ou);
                Franchir(Choisir(run.Run.Portes, choix++));
            }
        }

        // Le plus rare des objets, à rareté égale celui du premier emplacement : ce que la run garde sans choix ; nul sans
        // objet. Écrit à part de `ControleDeLaRun.NoterLaFin`.
        protected static Objet LePlusRare(IEnumerable<Objet> objets)
        {
            Objet choisi = null;
            foreach (var objet in objets)
                if (choisi == null || (int)objet.Rarete > (int)choisi.Rarete) choisi = objet;
            return choisi;
        }

        // Le héros ne porte que `garde` (rien s'il est nul) : sa case a la couleur de sa rareté, les autres celle d'une case
        // vide.
        protected void SeulLeGardeEstPorte(Objet garde, string ou)
        {
            var attendus = garde != null ? new[] { garde } : new Objet[0];
            Assert.That(equipement.Equipement.Portes, Is.EqualTo(attendus), ou + " : le héros ne porte pas seulement l'objet gardé");
            cases.Actualiser();
            Assert.That(cases.Cases, Has.Count.EqualTo(Butin.Emplacements.Count));
            for (int i = 0; i < Butin.Emplacements.Count; i++)
            {
                bool pleine = garde != null && garde.Emplacement == Butin.Emplacements[i];
                var attendue = pleine ? reglagesDuButin.couleursDesRaretes[(int)garde.Rarete] : reglagesDuButin.couleurDUneCaseVide;
                Assert.That(cases.Cases[i].color, Is.EqualTo(attendue), ou + " : la case « " + Butin.Emplacements[i] + " » devrait être " + (pleine ? "pleine" : "vide"));
            }
        }

        // Une image du jeu, dans l'ordre du jeu : le héros, puis l'écran de fin.
        protected void ImageJouee(float dt = IMAGE_S)
        {
            controle.JouerUneImage(dt);
            fin.JouerUneImage(dt);
        }
    }
}
