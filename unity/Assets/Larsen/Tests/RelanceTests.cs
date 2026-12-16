using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La mort et la relance, en scène, loin de l'arène : un héros, un morceau sur une horloge audio posée par le test, un
    // combo, ce qu'il porte, une salle et sa porte, une run de deux salles qui jouent le même fichier, la relance, la pause
    // et l'écran de mort. Le clavier, la souris et la manette sont simulés par le paquet Input System.
    //   - Après une relance, la run, la salle, le héros, le combo, son intensité et les couches sont à leur état de départ : le relevé
    //     pris au départ et celui d'après la relance sont égaux, et celui d'avant la mort diffère des deux sur chacun des
    //     cinq. La salle relancée se rejoue comme la première fois.
    //   - De la chute au premier geste possible, le joueur validant dès qu'il le peut : cinq secondes au plus, la relance
    //     de la run comprise. Un délai de six secondes dans la donnée dépasse la borne, et la mesure le voit. Tombé au boss
    //     au bout de la run, le héros est de nouveau devant la première salle, sur le morceau des salles, dans la même borne.
    //   - L'écran de mort s'ouvre à l'image de la chute, dit la salle de la run où le héros tombe (rien sans run reliée ;
    //     « Au boss » quand le héros tombe pendant le combat du boss), ce
    //     qui a porté le dernier coup et le meilleur combo, et son bouton, qui relance la run, est déjà choisi. Un seul geste relance, une fois, et pas avant le délai. Ce geste ne fait ni dasher ni
    //     frapper le héros relevé. La pause ouverte par-dessus ne relance rien, sa fermeture non plus.
    //   - À la chute, le morceau retombe à sa première couche au début d'une mesure, sans s'arrêter, quelle que soit l'intensité du
    //     combat ; la relance remet l'intensité à zéro.
    // Tous les chiffres viennent des réglages livrés, copiés pour qu'un test puisse en changer un.
    public class RelanceTests : InputTestFixture
    {
        static readonly Vector3 AILLEURS = new Vector3(-600, 0, -600);
        static readonly string[] ENTREES = { "nord-est", "nord-ouest", "sud-est", "sud-ouest" };
        const string SALLE = "vague apres 2 : contact@nord-est tireur@nord-ouest\nvague apres 4 : lourd@sud-est\n";
        // Une run d'une série de deux salles, `premiere` et `seconde`, qui jouent toutes deux `SALLE`.
        const string RUN = "serie 2 : premiere seconde\ngain salle 10\ngain cuivre 30\nprix commun 20\nprix rare 45\nprix legendaire 90\n";
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel le héros entre dans le cercle : la salle s'ouvre au temps suivant.
        const int TEMPS_DE_L_ENTREE = 8;
        const int OUVERTURE = TEMPS_DE_L_ENTREE + 1;
        // Les gestes justes du milieu du combat : de quoi donner un combo non nul, sans que le combo ouvre quoi que ce soit.
        const int GESTES_DU_MILIEU = 6;
        // La règle : de la mort au premier geste possible, chargement compris.
        const double BORNE_DE_LA_RELANCE_S = 5;
        const float IMAGE_S = 1f / 60f;
        // Le plus d'images qu'une attente peut durer avant que le test ne la dise bloquée : dix secondes.
        const int IMAGES_MAX = 600;

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        // Une source qui ne joue rien : l'horloge ne se recale pas sur elle.
        sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        ReglagesDuHeros reglages;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ReglagesDeLaSalle reglagesDeLaSalle;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        ComboDuHeros combo;
        ControleDeLaSalle salle;
        Porte porte;
        EquipementDuHeros equipement;
        ControleDeLaRun run;
        Relance relance;
        EcranDuTemps pause;
        EcranDeMort ecran;
        SourceAudioPosee source;
        Keyboard clavier;
        Mouse souris;
        Gamepad manette;
        double atteint;
        readonly List<Object> aDetruire = new List<Object>();
        readonly List<GesteDuHeros> gestes = new List<GesteDuHeros>();
        readonly List<DepartDeVague> departs = new List<DepartDeVague>();

        double DureeDUnTemps => 60.0 / temps.tempo;
        Vector3 PlaceDeDepart => AILLEURS + Vector3.up;
        string NomDuTireur => TroisEnnemisTests.CatalogueLivre().Trouver("tireur").nomALEcran;

        public override void Setup()
        {
            base.Setup();
            clavier = InputSystem.AddDevice<Keyboard>();
            souris = InputSystem.AddDevice<Mouse>();
            manette = InputSystem.AddDevice<Gamepad>();

            reglages = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();
            reglagesDeLaSalle = SalleEnSceneTests.ReglagesLivres();
            aDetruire.AddRange(new Object[] { reglages, temps, couches, reglagesDeLaSalle });

            controle = Poser(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(PlaceDeDepart);
            controle.UnGesteEstJuge += gestes.Add;

            horloge = Poser(new GameObject("Morceau d'essai", typeof(AudioSource))).AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            horloge.FabriqueDesSorties = (c, audio) => new SortieMuette();
            source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            combo = Poser(new GameObject("Combo d'essai")).AddComponent<ComboDuHeros>();
            combo.heros = controle;
            combo.horloge = horloge;
            combo.reglages = couches;
            combo.Brancher();

            PoserLaSalle();

            equipement = Poser(new GameObject("Équipement d'essai")).AddComponent<EquipementDuHeros>();
            equipement.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);

            run = Poser(new GameObject("Run d'essai")).AddComponent<ControleDeLaRun>();
            run.fichier = Texte("run", RUN);
            run.salles = new[] { Texte("premiere", SALLE), Texte("seconde", SALLE) };
            run.salle = salle;
            run.heros = controle;
            run.horloge = horloge;
            run.equipement = equipement;
            run.Brancher();

            relance = Poser(new GameObject("Relance d'essai")).AddComponent<Relance>();
            relance.heros = controle;
            relance.salle = salle;
            relance.combo = combo;
            relance.equipement = equipement;
            relance.run = run;
            relance.Brancher();

            pause = Poser(new GameObject("Pause d'essai")).AddComponent<EcranDuTemps>();
            pause.horloge = horloge;
            pause.heros = controle;
            pause.Quitter = () => { };

            ecran = Poser(new GameObject("Écran de mort d'essai")).AddComponent<EcranDeMort>();
            ecran.horloge = horloge;
            ecran.heros = controle;
            ecran.combo = combo;
            ecran.relance = relance;
            ecran.run = run;

            Physics.SyncTransforms();
            gestes.Clear();
            departs.Clear();
            Image(TEMPS_DE_L_ENTREE - 1);
        }

        public override void TearDown()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
            base.TearDown();
        }

        GameObject Poser(GameObject objet)
        {
            aDetruire.Add(objet);
            return objet;
        }

        // Un fichier texte nommé `nom`, détruit avec le reste.
        TextAsset Texte(string nom, string texte)
        {
            var fichier = new TextAsset(texte) { name = nom };
            aDetruire.Add(fichier);
            return fichier;
        }

        // La salle d'essai : son cercle de départ à l'écart du héros, quatre entrées aux coins, une porte au nord.
        void PoserLaSalle()
        {
            var objet = Poser(new GameObject("Salle d'essai"));
            objet.transform.position = AILLEURS;
            salle = objet.AddComponent<ControleDeLaSalle>();
            salle.reglages = reglagesDeLaSalle;
            var fichier = new TextAsset(SALLE);
            aDetruire.Add(fichier);
            salle.fichier = fichier;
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

            var battant = Poser(GameObject.CreatePrimitive(PrimitiveType.Cube));
            battant.name = "Porte d'essai";
            battant.transform.position = AILLEURS + new Vector3(0, 0.5f, 10);
            battant.transform.localScale = new Vector3(3, 1, 0.5f);
            porte = battant.AddComponent<Porte>();
            salle.porte = porte;
            salle.UneVagueEstPartie += departs.Add;
        }

        // Pose l'horloge audio au temps `t` du morceau (fractions comprises), puis joue une image : le combo, la salle, la run.
        void Image(double t)
        {
            atteint = t;
            source.TempsDsp = horloge.Depart + t * DureeDUnTemps;
            combo.Actualiser();
            salle.Actualiser();
            run.Actualiser();
        }

        // Joue la salle d'un quart de temps en quart de temps, du temps `de` au temps `a`.
        void Jouer(double de, double a)
        {
            for (double t = de; t <= a; t += 0.25) Image(t);
        }

        // Le héros entre dans le cercle au milieu du temps `temps` : la salle s'ouvre au temps suivant.
        void EntrerDansLeCercle(double temps)
        {
            controle.Placer(salle.depart.position + Vector3.up);
            Image(temps + 0.5);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "le héros dans le cercle ne lance pas la salle");
        }

        // `n` parades pressées chacune pile sur un temps, à partir du temps `premier` : le héros ne quitte pas sa place.
        void GestesJustes(int n, long premier)
        {
            for (int i = 0; i < n; i++)
            {
                Image(premier + i);
                Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True, "la parade ne part pas");
                for (int pas = 0; pas < 2000 && controle.Automate.Etat != EtatDuHeros.Libre; pas++) controle.Avancer(0.01f);
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros ne redevient pas libre");
            }
        }

        // Fait tomber l'ennemi d'un coup qui lui retire toute sa vie. Un ennemi encore dans la neige ne se touche pas.
        void Abattre(ControleDeLEnnemi ennemi)
        {
            Assert.That(SalleLivreeEnEssai.FinirLaSortie(ennemi), Is.True, "l'ennemi frappé est encore dans la neige : le test le frappe trop tôt");
            ennemi.Encaisser(reglages, ennemi.reglages.pointsDeVie);
        }

        // L'ennemi de la première vague qui se touche dès son entrée : le tireur, qui ne sort pas de la neige.
        ControleDeLEnnemi LeTireur() => salle.Ennemis.First(e => e.reglages.type == "tireur");

        // Le héros perd toute la vie qui lui reste, du fait du tireur.
        void Tuer() => controle.Recevoir(controle.PointsDeVie, NomDuTireur);

        // Le délai passe, sans aucune pression : l'écran lit le geste à partir de là.
        void PasserLeDelai()
        {
            ecran.Avancer(0, false, false);
            Assert.That(ecran.Ouvert, Is.True, "l'écran de mort ne s'ouvre pas à la chute");
            ecran.Avancer(reglages.delaiAvantLaRelance, false, false);
            Assert.That(ecran.RelancePossible, Is.True, "le délai passé, le geste n'est pas lu");
        }

        // Ce que valent la run, la salle, le héros, le combo et les couches, chacun en une ligne.
        Dictionary<string, string> Releve()
        {
            var plan = horloge.PlanDesCouches;
            var ou = controle.transform.position - AILLEURS;
            var regard = controle.transform.forward;
            return new Dictionary<string, string>
            {
                ["run"] = string.Join(" ; ", "partie " + run.Partie, "salle " + run.NumeroDeLaSalle, "bourse " + run.Cuivre,
                    "porté " + (equipement.Equipement != null ? equipement.Equipement.Portes.Count : -1), "durée " + run.EchantillonsDeLaRun),
                ["salle"] = string.Join(" ; ", salle.Etat, "vagues parties " + salle.VaguesParties, "vivants " + salle.EnnemisVivants,
                    "ouverte au temps " + salle.TempsDOuverture, "porte ouverte " + porte.Ouverte, "porte pleine " + porte.GetComponent<Collider>().enabled,
                    "porte visible " + porte.GetComponent<Renderer>().enabled, "cercle visible " + (salle.Cercle != null && salle.Cercle.enabled),
                    "ennemis posés " + salle.GetComponentsInChildren<ControleDeLEnnemi>(true).Count(e => !e.EnReserve), "zones posées " + salle.GetComponentsInChildren<ZoneDuDanger>(true).Count(z => z.ennemi == null || !z.ennemi.EnReserve)),
                ["héros"] = string.Join(" ; ", "vie " + controle.PointsDeVie, "tombé " + controle.Tombe, "en " + ou.ToString("F3"), "regard " + regard.ToString("F3"),
                    controle.Automate.Etat, "ultime " + controle.Automate.ChargeDeLUltime, "coups reçus " + controle.CoupsRecus, "coups portés " + controle.CoupsPortes,
                    "dernier coup de " + (controle.DernierCoupRecu ?? "personne"), "parade " + controle.TempsDeLaDerniereParade, "dash " + controle.TempsDuDernierDash,
                    "combat suspendu " + controle.CombatSuspendu, "éclairé " + controle.Eclaire),
                ["combo"] = string.Join(" ; ", "valeur " + combo.Valeur, "meilleur " + combo.Meilleur, "intensité " + combo.Intensite.Valeur,
                    "couches ouvertes par l'intensité " + combo.CouchesOuvertes),
                ["couches"] = "couches voulues " + plan.CouchesVoulues,
            };
        }

        // Une tentative jouée jusqu'au milieu du combat : la salle lancée, sa première vague entrée, un ennemi tombé, un
        // coup reçu, quelques gestes justes pour le combo, puis assez de cibles touchées pour que l'intensité ouvre la
        // troisième couche. Rend le temps du morceau atteint.
        long JouerJusquAuMilieuDuCombat()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Jouer(OUVERTURE, OUVERTURE + 2);
            Assert.That(salle.VaguesParties, Is.EqualTo(1), "la première vague n'est pas entrée : le test ne prouve rien");
            Abattre(LeTireur());
            controle.Recevoir(1, NomDuTireur);
            GestesJustes(GESTES_DU_MILIEU, OUVERTURE + 3);
            Image(OUVERTURE + 3 + GESTES_DU_MILIEU - 0.5);
            MonterLIntensiteJusquALaCouche(2);
            return OUVERTURE + 3 + GESTES_DU_MILIEU;
        }

        // Fait monter l'intensité de cibles touchées, au temps posé, jusqu'au seuil de la couche `couche` (0 pour la première) :
        // le morceau veut alors cette couche, et celles d'en dessous.
        void MonterLIntensiteJusquALaCouche(int couche)
        {
            int seuil = combo.Intensite.Regles.Seuils[couche];
            for (int k = 0; k < couches.intensiteMaximale && combo.Intensite.Valeur < seuil; k++) combo.Signaler(EvenementDuCombat.CibleTouchee);
            Assert.That(combo.Intensite.Valeur, Is.GreaterThanOrEqualTo(seuil), "l'intensité n'atteint pas le seuil de la couche " + (couche + 1) + " : le test ne prouve rien");
            Assert.That(horloge.PlanDesCouches.CouchesVoulues, Is.GreaterThanOrEqualTo(couche + 1), "le morceau ne veut pas " + (couche + 1) + " couches à ce seuil : le test ne prouve rien");
        }

        // ------------------------------- l'état de départ

        // Rouge d'abord : au milieu du combat, la salle, le héros, le combo et les couches ont tous quitté leur état de
        // départ ; après la mort et la relance, ils y sont tous revenus.
        [Test]
        public void ApresUneRelanceLaSalleLeHerosLeComboEtLesCouchesSontALEtatDeDepart()
        {
            var depart = Releve();
            Assert.That(depart["salle"], Does.StartWith(EtatDeLaSalle.Attente.ToString()).And.Contain("cercle visible True").And.Contain("porte ouverte False"));
            Assert.That(depart["héros"], Does.Contain("vie " + reglages.pointsDeVie).And.Contain("ultime 0"));
            Assert.That(depart["combo"], Does.StartWith("valeur 0"));

            JouerJusquAuMilieuDuCombat();
            var auMilieu = Releve();
            foreach (var sujet in depart.Keys)
                Assert.That(auMilieu[sujet], Is.Not.EqualTo(depart[sujet]), "au milieu du combat, " + sujet + " est encore à l'état de départ : le test ne prouve rien");

            Tuer();
            Assert.That(controle.Tombe, Is.True);
            PasserLeDelai();
            ecran.Avancer(IMAGE_S, true, true);
            Assert.That(relance.Relances, Is.EqualTo(1), "le geste ne relance pas la salle");

            var apres = Releve();
            foreach (var sujet in depart.Keys)
                Assert.That(apres[sujet], Is.EqualTo(depart[sujet]), "après la relance, " + sujet + " n'est pas à l'état de départ");
            Assert.That(controle.transform.position, Is.EqualTo(PlaceDeDepart), "le héros relevé n'est pas à sa place de départ");
            Assert.That(salle.HerosDansLeCercle(), Is.False, "le héros relevé est dans le cercle : la salle repartirait seule");
        }

        [Test]
        public void LaSalleRelanceeSeRejoueCommeLaPremiereFois()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Jouer(OUVERTURE, OUVERTURE + 8);
            Assert.That(salle.VaguesParties, Is.EqualTo(2));
            var premiere = departs.Select(d => (d.Indice, d.Temps - salle.TempsDOuverture)).ToList();
            var ennemis = salle.Ennemis.Select(e => (e.reglages.type, (e.transform.position - AILLEURS).ToString("F2"))).ToList();
            Assert.That(ennemis, Has.Count.EqualTo(3));

            Tuer();
            PasserLeDelai();
            ecran.Avancer(IMAGE_S, true, true);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente));
            departs.Clear();

            // Tant que le héros ne retourne pas dans le cercle, rien n'entre.
            Jouer(OUVERTURE + 9, OUVERTURE + 30);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la salle relancée repart seule");
            Assert.That(salle.EnnemisVivants, Is.EqualTo(0));

            long entree = OUVERTURE + 31;
            EntrerDansLeCercle(entree);
            long ouverture = salle.TempsDOuverture;
            Jouer(entree + 1, entree + 9);
            Assert.That(departs.Select(d => (d.Indice, d.Temps - ouverture)), Is.EqualTo(premiere), "les vagues de la salle relancée n'entrent pas aux mêmes temps");
            Assert.That(salle.Ennemis.Select(e => (e.reglages.type, (e.transform.position - AILLEURS).ToString("F2"))), Is.EqualTo(ennemis),
                "la salle relancée ne fait pas entrer les mêmes ennemis aux mêmes entrées");
        }

        // ------------------------------- cinq secondes

        // De la chute au premier geste possible, en secondes : le joueur presse à chaque image, comme quelqu'un qui valide
        // dès que l'écran le lit ; s'y ajoute ce que la relance a coûté, en temps réel. -1 si le héros ne se relève pas.
        double MesurerLaRelance()
        {
            Tuer();
            Assert.That(controle.Tombe, Is.True, "le héros n'est pas tombé : la mesure ne prouve rien");
            int images = 0;
            while (images < IMAGES_MAX)
            {
                ecran.Avancer(images == 0 ? 0 : IMAGE_S, true, true);
                images++;
                if (controle.Tombe) continue;
                Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True, "le héros relevé ne peut pas faire un geste");
                return (images - 1) * (double)IMAGE_S + relance.DureeDeLaDerniereRelance;
            }
            return -1;
        }

        // Rouge d'abord : de la mort au premier geste possible, cinq secondes au plus, chargement compris.
        [Test]
        public void DeLaMortAuPremierGestePossibleMoinsDeCinqSecondes()
        {
            JouerJusquAuMilieuDuCombat();
            Assert.That(relance.DureeDeLaDerniereRelance, Is.EqualTo(-1), "une relance est mesurée avant d'avoir eu lieu");
            double duree = MesurerLaRelance();
            Assert.That(duree, Is.GreaterThan(0), "la relance n'a pas eu lieu, ou sa mesure est vide");
            Assert.That(duree, Is.LessThanOrEqualTo(BORNE_DE_LA_RELANCE_S), "de la mort au premier geste possible : " + duree + " s");
            Assert.That(duree, Is.GreaterThanOrEqualTo(reglages.delaiAvantLaRelance - IMAGE_S), "la relance part avant le délai de la donnée");
            Assert.That(relance.Relances, Is.EqualTo(1));
            // Sur place, sans chargement : la relance elle-même se compte en millisecondes.
            Assert.That(relance.DureeDeLaDerniereRelance, Is.InRange(0, 1), "la relance elle-même prend plus d'une seconde");
        }

        // Un délai de six secondes dans la donnée dépasse la borne : la mesure le voit. La preuve peut échouer.
        [Test]
        public void UnDelaiDeSixSecondesDepasseLaBorneEtLaMesureLeVoit()
        {
            reglages.delaiAvantLaRelance = 6;
            double duree = MesurerLaRelance();
            Assert.That(duree, Is.GreaterThan(BORNE_DE_LA_RELANCE_S), "un délai de six secondes n'est pas vu par la mesure");
        }

        [Test]
        public void LeDelaiLivreEstRegleEtLaisseDeLaMargeSousLaBorne()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(livre.delaiAvantLaRelance, Is.GreaterThan(0), "le délai avant la relance n'est pas réglé");
            Assert.That(livre.delaiAvantLaRelance, Is.LessThan(BORNE_DE_LA_RELANCE_S / 2), "le délai avant la relance prend plus de la moitié des cinq secondes");
        }

        // ------------------------------- l'écran de mort

        [Test]
        public void LEcranSOuvreALImageDeLaChuteEtDitCeQuiAFrappeEtLeMeilleurCombo()
        {
            JouerJusquAuMilieuDuCombat();
            int meilleur = combo.Valeur;
            Assert.That(meilleur, Is.GreaterThan(0));
            ecran.Avancer(IMAGE_S, true, true);
            Assert.That(ecran.Ouvert, Is.False, "l'écran de mort s'ouvre sur un héros debout");
            Assert.That(ecran.Toile, Is.Null, "la toile de l'écran de mort est fabriquée avant la première chute");

            Tuer();
            Assert.That(combo.Valeur, Is.LessThan(meilleur), "le coup fatal ne fait pas retomber le combo : le meilleur ne se distingue pas");
            ecran.Avancer(0, false, false);
            Assert.That(ecran.Ouvert, Is.True, "l'écran de mort ne s'ouvre pas à l'image de la chute");
            Assert.That(ecran.Toile.gameObject.activeSelf, Is.True);
            Assert.That(ecran.Titre.text, Is.EqualTo(EcranDeMort.TITRE));
            Assert.That(ecran.SalleDeLaChute, Is.EqualTo(1), "l'écran ne lit pas la salle de la chute dans la run");
            Assert.That(ecran.Salle.text, Is.EqualTo("Salle 1 sur 2"), "l'écran ne dit pas la salle où le héros est tombé");
            Assert.That(ecran.Salle.gameObject.activeSelf, Is.True);
            Assert.That(ecran.Salle.transform.GetSiblingIndex(), Is.EqualTo(ecran.Titre.transform.GetSiblingIndex() + 1), "la salle n'est pas juste sous le titre");
            Assert.That(ecran.Auteur, Is.EqualTo(NomDuTireur));
            Assert.That(ecran.Coup.text, Is.EqualTo("Dernier coup reçu : " + NomDuTireur + "."), "l'écran ne dit pas ce qui a fait tomber le héros");
            Assert.That(ecran.Coup.gameObject.activeSelf, Is.True);
            Assert.That(ecran.MeilleurCombo, Is.EqualTo(meilleur));
            Assert.That(ecran.Meilleur.text, Is.EqualTo("Meilleur combo : " + meilleur), "l'écran ne dit pas le meilleur combo de la tentative");
            Assert.That(ecran.Bouton.text, Is.EqualTo("» Relancer la run"), "le bouton de relance n'est pas déjà choisi, ou ne dit pas la run");
            Assert.That(ecran.Salle.fontSize, Is.EqualTo(ecran.Meilleur.fontSize), "la ligne de la salle n'a pas la taille des autres lignes");
            Assert.That(ecran.Salle.color, Is.EqualTo(ecran.Meilleur.color), "la ligne de la salle n'a pas la couleur des autres lignes");
            foreach (string touche in new[] { "bouton du bas", "Espace", "Entrée", "clic" })
                Assert.That(ecran.Aide.text, Does.Contain(touche), "l'écran ne nomme pas « " + touche + " » parmi ce qui relance");
            Assert.That(ecran.Aide.text, Does.Contain("relancer"));

            // Sous la pause, au-dessus du reste, sans entrée par la toile.
            Assert.That(ecran.Toile.sortingOrder, Is.LessThan(EcranDuTemps.ORDRE_DE_LA_TOILE).And.GreaterThan(0));
            Assert.That(ecran.Toile.GetComponentsInChildren<UnityEngine.UI.Graphic>(true), Has.All.Matches<UnityEngine.UI.Graphic>(g => !g.raycastTarget));
            Assert.That(ecran.Panneau.color, Is.EqualTo(temps.couleurDuPanneau));
            Assert.That(ecran.Voile.color, Is.EqualTo(temps.couleurDuFondDeLEcran));
        }

        [Test]
        public void SansAuteurConnuLEcranNeNommePersonne()
        {
            controle.Recevoir(reglages.pointsDeVie);
            ecran.Avancer(0, false, false);
            Assert.That(ecran.Ouvert, Is.True);
            Assert.That(ecran.Auteur, Is.Null);
            Assert.That(ecran.Coup.gameObject.activeSelf, Is.False, "l'écran garde une ligne vide pour un coup sans auteur");
            Assert.That(ecran.Meilleur.text, Is.EqualTo("Meilleur combo : 0"));
        }

        // L'écran lit le rang de la salle de la chute sur la run reliée, à l'ouverture ; la relance clôt ensuite la run.
        [Test]
        public void LEcranDitLaSalleOuLeHerosTombeDansLaRun()
        {
            Assert.That(run.NombreDeSalles, Is.EqualTo(2), "la run d'essai n'a pas deux salles : le test ne prouve rien");
            JouerJusquAuMilieuDuCombat();
            Tuer();
            ecran.Avancer(0, false, false);
            Assert.That(ecran.Salle.text, Is.EqualTo(string.Format(BandeauDeLArene.PHRASE_DE_LA_SALLE, run.NumeroDeLaSalle, run.NombreDeSalles)));

            PasserLeDelai();
            ecran.Avancer(IMAGE_S, true, true);
            Assert.That(relance.Relances, Is.EqualTo(1));
            Assert.That(run.Partie, Is.False, "la relance garde la run");
            Assert.That(ecran.Ouvert, Is.False);
        }

        [Test]
        public void SansRunRelieeALEcranLaLigneDeLaSalleEstCachee()
        {
            ecran.run = null;
            Tuer();
            ecran.Avancer(0, false, false);
            Assert.That(ecran.Ouvert, Is.True);
            Assert.That(ecran.SalleDeLaChute, Is.EqualTo(-1), "sans run, l'écran lit une salle");
            Assert.That(ecran.Salle.text, Is.EqualTo(""));
            Assert.That(ecran.Salle.gameObject.activeSelf, Is.False, "l'écran garde une ligne vide pour une salle sans run");
            Assert.That(ecran.Bouton.text, Is.EqualTo(EcranDeMort.BOUTON));
        }

        [Test]
        public void ChaqueTypeDEnnemiASonNomALEcranEtUnCoupLeDonne()
        {
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            var noms = TroisEnnemisTests.TYPES.Select(t => catalogue.Trouver(t).nomALEcran).ToList();
            Assert.That(noms, Has.All.Not.Null.And.All.Not.Empty, "un type d'ennemi n'a pas de nom à l'écran");
            Assert.That(noms.Distinct().Count(), Is.EqualTo(noms.Count), "deux types ont le même nom à l'écran");
            Assert.That(catalogue.Fautes(), Is.Empty);
            var sansNom = Object.Instantiate(catalogue);
            aDetruire.Add(sansNom);
            var copie = Object.Instantiate(sansNom.types[0]);
            aDetruire.Add(copie);
            copie.nomALEcran = "";
            sansNom.types[0] = copie;
            Assert.That(sansNom.Fautes(), Has.Some.Contains("nom à l'écran"), "un type sans nom à l'écran n'est pas vu par le catalogue");
        }

        // Rouge d'abord : pendant le délai, le geste ne relance rien et le bouton est éteint ; le délai passé, le bouton
        // s'allume et un seul geste relance, une seule fois.
        [Test]
        public void UnSeulGesteRelanceUneFoisEtPasAvantLeDelai()
        {
            Tuer();
            ecran.Avancer(0, true, true);
            Assert.That(relance.Relances, Is.EqualTo(0), "le geste relance à l'image même de la chute");
            Assert.That(ecran.RelancePossible, Is.False);
            Assert.That(ecran.Bouton.color, Is.EqualTo(temps.couleurDeLaFlecheEteinte), "le bouton est allumé pendant le délai");
            float presque = reglages.delaiAvantLaRelance * 0.9f;
            ecran.Avancer(presque, true, true);
            Assert.That(relance.Relances, Is.EqualTo(0), "le geste relance avant le délai");
            Assert.That(controle.Tombe, Is.True);

            ecran.Avancer(reglages.delaiAvantLaRelance - presque, false, false);
            Assert.That(ecran.RelancePossible, Is.True, "le délai passé, le geste n'est pas lu");
            Assert.That(ecran.Bouton.color, Is.EqualTo(temps.couleurDuChoix), "le délai passé, le bouton ne s'allume pas");
            Assert.That(relance.Relances, Is.EqualTo(0), "la salle se relance sans geste");

            ecran.Avancer(IMAGE_S, true, true);
            Assert.That(relance.Relances, Is.EqualTo(1), "un geste ne relance pas la salle");
            Assert.That(controle.Tombe, Is.False);
            Assert.That(ecran.Ouvert, Is.False, "l'écran de mort reste sur le héros relevé");
            Assert.That(ecran.Toile.gameObject.activeSelf, Is.False);
            for (int i = 0; i < 30; i++) ecran.Avancer(IMAGE_S, i % 2 == 0, true);
            Assert.That(relance.Relances, Is.EqualTo(1), "le bouton tenu ou repressé relance le héros debout");
        }

        // Une seconde mort demande un nouveau délai et un nouveau geste.
        [Test]
        public void UneSecondeMortRouvreLEcranAvecSonDelai()
        {
            Tuer();
            PasserLeDelai();
            ecran.Avancer(IMAGE_S, true, true);
            Assert.That(relance.Relances, Is.EqualTo(1));

            controle.Recevoir(reglages.pointsDeVie, "le lourd");
            ecran.Avancer(0, true, true);
            Assert.That(ecran.Ouvert, Is.True, "l'écran ne se rouvre pas à la seconde mort");
            Assert.That(ecran.Ecoule, Is.EqualTo(0));
            Assert.That(ecran.Coup.text, Does.Contain("le lourd"), "l'écran dit encore l'auteur de la première mort");
            Assert.That(relance.Relances, Is.EqualTo(1), "la seconde mort relance sans attendre son délai");
            ecran.Avancer(reglages.delaiAvantLaRelance, false, false);
            ecran.Avancer(IMAGE_S, true, true);
            Assert.That(relance.Relances, Is.EqualTo(2));
        }

        [Test]
        public void SansRelanceRelieeLEcranLeDitEtResteOuvert()
        {
            ecran.relance = null;
            Tuer();
            PasserLeDelai();
            LogAssert.Expect(LogType.Error, new Regex("ÉCRAN DE MORT"));
            ecran.Avancer(IMAGE_S, true, true);
            Assert.That(ecran.Ouvert, Is.True);
            Assert.That(controle.Tombe, Is.True);
        }

        // L'écran de mort face au boss, dans l'arène du boss montée loin de l'arène : le héros, à une seule vie, tombe d'un coup
        // du boss ; l'écran dit « Au boss » à la place de la salle et le nom du boss pour le dernier coup. Tombé dans une salle de
        // la run, sans boss engagé, il dit la salle comme avant. L'écran se joue sans entrées : seul son état compte ici.
        public class FaceAuBoss : BossEnSceneEnEssai
        {
            // Une minute de jeu : de quoi laisser le boss marcher jusqu'au héros et frapper.
            const double BORNE_DE_LA_CHUTE_S = 60;

            EcranDeMort ecranDeMort;

            // Pose l'écran de mort relié à l'horloge, au héros, au combo, à la run et au boss.
            void PoserLEcran()
            {
                ecranDeMort = Poser(new GameObject("Écran de mort d'essai")).AddComponent<EcranDeMort>();
                ecranDeMort.horloge = horloge;
                ecranDeMort.heros = controle;
                ecranDeMort.combo = combo;
                ecranDeMort.run = run;
                ecranDeMort.boss = boss;
            }

            [Test]
            public void UnHerosTombeDUnCoupDuBossLEcranDitAuBossEtNommeLeBoss()
            {
                Monter();
                reglages.pointsDeVie = 1;
                Assert.That(controle.Tombe, Is.False, "le héros est tombé avant le combat : le test ne prouve rien");
                PoserLEcran();
                var relance = PoserLaRelance(true);
                ecranDeMort.relance = relance;
                Entrer();
                JouerJusqua(() => controle.Tombe, BORNE_DE_LA_CHUTE_S, "le boss ne fait pas tomber le héros en une minute de jeu");
                Assert.That(boss.Engage, Is.True, "le boss n'est plus engagé à la chute : le test ne prouve rien");
                Assert.That(run.Partie, Is.False, "une run est partie : l'arène du boss n'est plus celle du cercle, le test ne prouve rien");
                Assert.That(boss.CoupsResolus, Is.GreaterThan(0), "aucun coup du boss ne s'est résolu : le héros n'est pas tombé de son fait");

                ecranDeMort.Avancer(0, false, false);
                Assert.That(ecranDeMort.Ouvert, Is.True, "l'écran de mort ne s'ouvre pas à la chute");
                Assert.That(ecranDeMort.Titre.text, Is.EqualTo(EcranDeMort.TITRE));
                Assert.That(ecranDeMort.TombeAuBoss, Is.True, "l'écran ne voit pas la chute au boss");
                Assert.That(ecranDeMort.Salle.text, Is.EqualTo("Au boss"));
                Assert.That(ecranDeMort.Salle.text, Is.EqualTo(EcranDeMort.PHRASE_DU_BOSS));
                Assert.That(ecranDeMort.Salle.gameObject.activeSelf, Is.True, "la ligne « Au boss » est cachée");
                Assert.That(ecranDeMort.Coup.text, Is.EqualTo("Dernier coup reçu : le boss."));
                Assert.That(controle.DernierCoupRecu, Is.EqualTo(boss.Reglages.nomALEcran), "le héros ne retient pas le boss pour dernier coup");
                Assert.That(ecranDeMort.Auteur, Is.EqualTo(boss.Reglages.nomALEcran));

                // Sans run à relancer, le bouton dit « Repartir », comme l'écran « Boss vaincu » ; le geste relance quand même.
                Assert.That(ecranDeMort.RunPartieALaChute, Is.False, "l'écran voit une run partie là où le cercle du boss n'en a lancé aucune");
                Assert.That(EcranDeFin.BOUTON, Is.EqualTo("» Repartir"), "le bouton de l'écran de fin n'est plus « Repartir » : le test ne prouve rien");
                Assert.That(ecranDeMort.Bouton.text, Is.EqualTo(EcranDeFin.BOUTON), "le bouton ne dit pas « Repartir » au boss sans run");
                Assert.That(ecranDeMort.Bouton.text, Is.Not.EqualTo(EcranDeMort.BOUTON));
                Assert.That(ecranDeMort.Aide.text, Does.EndWith(": repartir").And.Not.Contain("relancer"), "la ligne des touches ne dit pas « repartir » comme le bouton");
                ecranDeMort.Avancer(reglages.delaiAvantLaRelance, false, false);
                Assert.That(relance.Relances, Is.EqualTo(0), "la relance part sans geste");
                ecranDeMort.Avancer(IMAGE_S, true, true);
                Assert.That(relance.Relances, Is.EqualTo(1), "le geste ne relance pas au boss sans run");
                Assert.That(controle.Tombe, Is.False, "le héros n'est pas relevé");
                Assert.That(ecranDeMort.Ouvert, Is.False, "l'écran de mort reste ouvert après la relance");
            }

            // Pose la relance reliée au héros, à la salle, au combo, à l'équipement, à la run et, si demandé, au boss ; la
            // place du héros est notée là où il est.
            Relance PoserLaRelance(bool avecLeBoss)
            {
                var relance = Poser(new GameObject("Relance d'essai")).AddComponent<Relance>();
                relance.heros = controle;
                relance.salle = salle;
                relance.combo = combo;
                relance.equipement = equipement;
                relance.run = run;
                relance.boss = avecLeBoss ? boss : null;
                relance.Brancher();
                return relance;
            }

            // Ce qui ne revient pas à son départ après une relance qui suit une mort au boss : le boss encore là, le morceau
            // du boss qui joue encore (ou un morceau qui n'a pas changé), un des deux cercles caché, le héros hors de sa
            // place, tombé ou la vie entamée, le combo non nul.
            public static List<string> FautesApresLaRelance(ControleDuBoss boss, HorlogeDuMorceau horloge, int numeroAuBoss, ControleDeLaSalle salle,
                ControleDuHeros heros, ComboDuHeros combo, Vector3 place)
            {
                var fautes = new List<string>();
                if (boss.Combat != null || boss.Corps != null) fautes.Add("le boss est encore dans l'arène");
                if (horloge.ReglagesEnSections != null) fautes.Add("le morceau du boss joue encore");
                if (horloge.NumeroDuMorceau <= numeroAuBoss) fautes.Add("le jeu n'est pas revenu au morceau des salles");
                if (boss.RenduDuCercle == null || !boss.RenduDuCercle.enabled) fautes.Add("le cercle du boss ne se voit pas");
                if (salle.CercleRetire || salle.Cercle == null || !salle.Cercle.enabled) fautes.Add("le cercle de départ ne se voit pas");
                var ecart = heros.transform.position - place;
                ecart.y = 0;
                if (ecart.magnitude > 1e-3f) fautes.Add("le héros n'est pas à sa place de départ (" + ecart.magnitude + " m)");
                if (heros.Tombe || heros.PointsDeVie != heros.reglages.pointsDeVie) fautes.Add("le héros n'a pas sa vie pleine");
                if (combo.Valeur != 0) fautes.Add("le combo vaut " + combo.Valeur);
                return fautes;
            }

            // Le héros tombe au boss, puis la relance : les deux cercles, le héros à sa place la vie pleine, le combo à zéro et
            // le morceau des salles reviennent ; de la chute au premier geste, changement de morceau compris, moins de cinq
            // secondes.
            [Test]
            public void LaRelanceApresUneMortAuBossRameneLesDeuxCerclesLeHerosLeComboEtLeMorceauDesSalles()
            {
                Monter();
                reglages.pointsDeVie = 1;
                var relance = PoserLaRelance(true);
                var place = controle.transform.position;
                Entrer();
                JouerJusqua(() => controle.Tombe, BORNE_DE_LA_CHUTE_S, "le boss ne fait pas tomber le héros en une minute de jeu");
                Assert.That(horloge.ReglagesEnSections, Is.SameAs(morceauDuBoss), "le morceau du boss ne joue pas à la chute : le test ne prouve rien");
                Assert.That(salle.CercleRetire, Is.True, "le cercle de départ n'est pas retiré : le test ne prouve rien");
                int numero = horloge.NumeroDuMorceau;

                relance.Relancer();
                Image(ProchaineImage);
                var fautes = FautesApresLaRelance(boss, horloge, numero, salle, controle, combo, place);
                Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
                Assert.That(relance.DureeDeLaDerniereRelance, Is.GreaterThanOrEqualTo(0), "la relance n'est pas mesurée");
                double total = relance.DureeDeLaDerniereRelance + reglages.delaiAvantLaRelance + temps.delaiDuDepart;
                TestContext.WriteLine("relance " + relance.DureeDeLaDerniereRelance + " s + délai " + reglages.delaiAvantLaRelance + " s + départ du morceau " + temps.delaiDuDepart + " s");
                Assert.That(total, Is.LessThan(BORNE_DE_LA_RELANCE_S), "de la chute au boss au premier geste, plus de cinq secondes");
            }

            // La même scène, la relance sans le boss : le boss reste, son morceau joue, son cercle manque, et le contrôle le voit.
            [Test]
            public void UneRelanceQuiNeRemetPasLeBossEstVueFautive()
            {
                Monter();
                reglages.pointsDeVie = 1;
                var relance = PoserLaRelance(false);
                var place = controle.transform.position;
                Entrer();
                JouerJusqua(() => controle.Tombe, BORNE_DE_LA_CHUTE_S, "le boss ne fait pas tomber le héros en une minute de jeu");
                int numero = horloge.NumeroDuMorceau;

                relance.Relancer();
                Image(ProchaineImage);
                var fautes = FautesApresLaRelance(boss, horloge, numero, salle, controle, combo, place);
                Assert.That(fautes, Has.Some.Contains("morceau du boss"), "le morceau du boss qui joue encore n'est pas vu");
                Assert.That(fautes, Has.Some.Contains("boss est encore"), "le boss resté dans l'arène n'est pas vu");
            }

            [Test]
            public void UnHerosTombeDansUneSalleDeLaRunSansBossLEcranDitLaSalleCommeAvant()
            {
                Monter();
                PoserLEcran();
                controle.Placer(salle.depart.position + Vector3.up);
                Physics.SyncTransforms();
                Image(ProchaineImage);
                Assert.That(run.Partie, Is.True, "le cercle de départ ne lance pas la run : le test ne prouve rien");
                Assert.That(boss.Engage, Is.False, "le boss est engagé : le test ne prouve rien");
                controle.Recevoir(controle.PointsDeVie, "le tireur");
                Assert.That(controle.Tombe, Is.True);

                ecranDeMort.Avancer(0, false, false);
                Assert.That(ecranDeMort.Ouvert, Is.True);
                Assert.That(ecranDeMort.TombeAuBoss, Is.False, "l'écran voit un boss qui n'est pas engagé");
                Assert.That(run.NumeroDeLaSalle, Is.EqualTo(1), "la run n'est pas à sa première salle : le test ne prouve rien");
                Assert.That(ecranDeMort.Salle.text, Is.EqualTo(string.Format(BandeauDeLArene.PHRASE_DE_LA_SALLE, 1, run.NombreDeSalles)));
                Assert.That(ecranDeMort.Salle.text, Does.StartWith("Salle 1 sur "));
                Assert.That(ecranDeMort.Salle.gameObject.activeSelf, Is.True);
                Assert.That(ecranDeMort.Coup.text, Is.EqualTo("Dernier coup reçu : le tireur."));
            }
        }

        // La chute au boss au bout de la run, dans la scène de la run montée loin de l'arène : le héros joue les douze salles et
        // les trois haltes, passe la porte du boss et tombe face à lui. L'écran de mort dit « Au boss » ; de la chute au premier
        // geste possible devant la première salle, le joueur validant dès qu'il le peut, moins de cinq secondes, le départ du
        // morceau des salles compris.
        public class AuBossDeLaRun : RunEnSceneEnEssai
        {
            EcranDeMort ecranDeMort;

            public override void Setup()
            {
                base.Setup();
                ecranDeMort = Poser(new GameObject("Écran de mort d'essai")).AddComponent<EcranDeMort>();
                ecranDeMort.horloge = horloge;
                ecranDeMort.heros = controle;
                ecranDeMort.combo = combo;
                ecranDeMort.relance = relance;
                ecranDeMort.run = run;
                ecranDeMort.boss = boss;
                ecranDeMort.reglagesDuButin = reglagesDuButin;
            }

            [Test]
            public void DeLaChuteAuBossAuPremierGestePossibleDevantLaPremiereSalleMoinsDeCinqSecondes()
            {
                EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
                JouerJusquALaHalteDuBoss();
                Franchir(0);
                Assert.That(run.AuBoss, Is.True, "la porte du boss ne mène pas la run au boss : le test ne prouve rien");
                for (int i = 0; boss.Combat.Phase < 0; i++)
                {
                    Assert.That(i, Is.LessThan(TEMPS_MAX_PAR_SALLE / PAS), "le boss n'entre pas dans sa première phase");
                    Image(atteint + PAS);
                }
                Assert.That(horloge.ReglagesEnSections, Is.SameAs(morceauDuBoss), "le morceau du boss ne joue pas à la chute : le test ne prouve rien");
                int numero = horloge.NumeroDuMorceau;

                controle.Recevoir(controle.PointsDeVie, boss.Reglages.nomALEcran);
                Assert.That(controle.Tombe, Is.True);
                ecranDeMort.Avancer(0, false, false);
                Assert.That(ecranDeMort.Ouvert, Is.True, "l'écran de mort ne s'ouvre pas à la chute au boss");
                Assert.That(ecranDeMort.Titre.text, Is.EqualTo(EcranDeMort.TITRE));
                Assert.That(ecranDeMort.TombeAuBoss, Is.True, "l'écran ne voit pas la chute au boss de la run");
                Assert.That(ecranDeMort.Salle.text, Is.EqualTo(EcranDeMort.PHRASE_DU_BOSS), "l'écran ne dit pas « Au boss » à la place de la salle");
                Assert.That(ecranDeMort.Salle.gameObject.activeSelf, Is.True, "la ligne « Au boss » est cachée");
                Assert.That(ecranDeMort.RunPartieALaChute, Is.True, "l'écran ne voit pas la run partie par la porte du boss");
                Assert.That(ecranDeMort.Bouton.text, Is.EqualTo(EcranDeMort.BOUTON), "au boss de la run, le bouton ne relance plus la run");
                Assert.That(ecranDeMort.Aide.text, Does.EndWith(": relancer"), "au boss de la run, la ligne des touches ne dit plus « relancer »");
                Assert.That(ecranDeMort.Rangee.Visible, Is.True, "au boss de la run, la rangée des objets portés ne se voit pas : la mesure ne la compte pas");

                // Le joueur valide à chaque image, la rangée ouverte : l'écran relance dès que son délai le permet.
                double duree = -1;
                bool rangeeVue = false;
                for (int images = 0; images < IMAGES_MAX; )
                {
                    ecranDeMort.Avancer(images == 0 ? 0 : IMAGE_S, true, true);
                    images++;
                    if (controle.Tombe)
                    {
                        rangeeVue |= ecranDeMort.Rangee.Visible;
                        continue;
                    }
                    Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True, "le héros relevé ne peut pas faire un geste");
                    duree = (images - 1) * (double)IMAGE_S + relance.DureeDeLaDerniereRelance;
                    break;
                }
                Assert.That(duree, Is.GreaterThan(0), "la relance n'a pas eu lieu, ou sa mesure est vide");
                Assert.That(rangeeVue, Is.True, "la rangée ne s'est pas montrée pendant la mesure : la mesure ne la compte pas");
                Assert.That(relance.Relances, Is.EqualTo(1));
                Assert.That(duree, Is.GreaterThanOrEqualTo(reglages.delaiAvantLaRelance - IMAGE_S), "la relance part avant le délai de la donnée");
                Assert.That(horloge.ReglagesEnSections, Is.Null, "le morceau du boss joue encore devant la première salle");
                Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(numero + 1), "la relance ne revient pas au morceau des salles");
                Assert.That(run.Partie, Is.False, "la chute au boss ne clôt pas la run");
                Assert.That(run.NumeroDeLaSalle, Is.EqualTo(1));
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la première salle n'attend pas");
                Assert.That(salle.Cercle.enabled, Is.True, "la première salle ne montre pas son cercle");

                double total = duree + temps.delaiDuDepart;
                TestContext.WriteLine("de la chute au premier geste " + duree + " s, + départ du morceau des salles " + temps.delaiDuDepart + " s");
                Assert.That(total, Is.LessThan(BORNE_DE_LA_RELANCE_S), "de la chute au boss au premier geste devant la première salle, plus de cinq secondes");
            }
        }

        // La relance avec la rangée des objets gardés ouverte, sur la scène de la run du jeu, qui garde un objet : le héros
        // tombe dans la première salle avec un commun, un rare et un légendaire, et le joueur valide à chaque image. De la
        // chute au premier geste possible, cinq secondes au plus, ce que la relance a coûté compris ; un délai de six
        // secondes dans la donnée est vu.
        public class AvecLaRangeeDesObjetsGardes : RunEnSceneEnEssai
        {
            EcranDeMort ecranDeMort;

            public override void Setup()
            {
                base.Setup();
                ecranDeMort = Poser(new GameObject("Écran de mort d'essai")).AddComponent<EcranDeMort>();
                ecranDeMort.horloge = horloge;
                ecranDeMort.heros = controle;
                ecranDeMort.combo = combo;
                ecranDeMort.relance = relance;
                ecranDeMort.run = run;
                ecranDeMort.boss = boss;
                ecranDeMort.reglagesDuButin = reglagesDuButin;
            }

            // De la chute au premier geste possible, en secondes, la rangée des trois objets ouverte pendant le délai ; -1
            // si le héros ne se relève pas.
            double MesurerLaRelance()
            {
                EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
                foreach (var nom in new[] { "masse-de-ferraille", "broigne-a-fusibles", "oeil-du-haut-parleur" })
                {
                    var objet = Butin.Trouver(nom);
                    Assert.That(objet, Is.Not.Null, "le fichier d'objets du jeu n'a pas « " + nom + " »");
                    equipement.Echanger(objet.Emplacement, objet);
                }
                controle.Recevoir(controle.PointsDeVie);
                Assert.That(controle.Tombe, Is.True, "le héros n'est pas tombé : la mesure ne prouve rien");
                bool rangeeVue = false;
                for (int images = 0; images < IMAGES_MAX; )
                {
                    ecranDeMort.Avancer(images == 0 ? 0 : IMAGE_S, true, true);
                    images++;
                    if (controle.Tombe)
                    {
                        rangeeVue |= ecranDeMort.Rangee != null && ecranDeMort.Rangee.Visible && ecranDeMort.Rangee.Objets.Count == 3;
                        continue;
                    }
                    Assert.That(rangeeVue, Is.True, "la rangée des trois objets ne s'est pas montrée pendant la mesure : la mesure ne la compte pas");
                    Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True, "le héros relevé ne peut pas faire un geste");
                    return (images - 1) * (double)IMAGE_S + relance.DureeDeLaDerniereRelance;
                }
                return -1;
            }

            // Rouge d'abord : la rangée ouverte, de la chute au premier geste possible, cinq secondes au plus ; la relance
            // rend l'objet choisi, le légendaire, seul.
            [Test]
            public void DeLaChuteAuPremierGestePossibleMoinsDeCinqSecondesAvecLaRangeeOuverte()
            {
                double duree = MesurerLaRelance();
                Assert.That(duree, Is.GreaterThan(0), "la relance n'a pas eu lieu, ou sa mesure est vide");
                Assert.That(duree, Is.LessThanOrEqualTo(BORNE_DE_LA_RELANCE_S), "de la chute au premier geste possible, la rangée ouverte : " + duree + " s");
                Assert.That(duree, Is.GreaterThanOrEqualTo(reglages.delaiAvantLaRelance - IMAGE_S), "la relance part avant le délai de la donnée");
                Assert.That(relance.Relances, Is.EqualTo(1));
                Assert.That(relance.DureeDeLaDerniereRelance, Is.InRange(0, 1), "la relance elle-même prend plus d'une seconde");
                SeulLeGardeEstPorte(Butin.Trouver("oeil-du-haut-parleur"), "après la relance");
            }

            // Un délai de six secondes dans la donnée dépasse la borne, la rangée ouverte : la mesure le voit.
            [Test]
            public void UnDelaiDeSixSecondesDepasseLaBorneAvecLaRangeeOuverte()
            {
                reglages.delaiAvantLaRelance = 6;
                double duree = MesurerLaRelance();
                Assert.That(duree, Is.GreaterThan(BORNE_DE_LA_RELANCE_S), "un délai de six secondes n'est pas vu par la mesure, la rangée ouverte");
            }
        }

        // ------------------------------- le geste qui relance, par les vraies entrées

        // Une image du jeu, dans l'ordre du jeu : la pause, puis le héros, puis l'écran de mort.
        void ImageJouee(float dt = IMAGE_S)
        {
            pause.Traiter(pause.Entrees.Lire(temps.seuilDuStick));
            controle.JouerUneImage(dt);
            ecran.JouerUneImage(dt);
        }

        ButtonControl Bouton(string moyen) =>
            moyen == "espace" ? clavier.spaceKey : moyen == "entree" ? clavier.enterKey : moyen == "sud" ? manette.buttonSouth : (ButtonControl)souris.leftButton;

        // Rouge d'abord : le bouton sud est aussi le dash, Espace aussi, et le clic est aussi l'attaque. La pression qui
        // relance ne fait aucun geste du héros, à son image comme aux suivantes tant que le bouton reste tenu.
        [TestCase("sud", true, ActionDuHeros.Dash)]
        [TestCase("espace", true, ActionDuHeros.Dash)]
        [TestCase("clic", true, ActionDuHeros.Attaque)]
        [TestCase("entree", false, ActionDuHeros.Dash)]
        public void LaPressionQuiRelanceNEstPasUnGesteDuHeros(string moyen, bool estAussiUnGeste, ActionDuHeros geste)
        {
            controle.Entrees.Activer();
            pause.Entrees.Activer();
            ecran.Entrees.Activer();
            Tuer();
            ImageJouee(0);
            Assert.That(ecran.Ouvert, Is.True);
            ImageJouee(reglages.delaiAvantLaRelance);
            Assert.That(ecran.RelancePossible, Is.True);
            gestes.Clear();

            var bouton = Bouton(moyen);
            Press(bouton);
            ImageJouee();
            Assert.That(relance.Relances, Is.EqualTo(1), moyen + " ne relance pas la salle");
            Assert.That(controle.Tombe, Is.False);
            Assert.That(gestes, Is.Empty, moyen + " qui relance fait aussi " + (gestes.Count > 0 ? gestes[0].Action.ToString() : ""));
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre));
            for (int i = 0; i < 30; i++)
            {
                InputSystem.Update();
                ImageJouee();
            }
            Assert.That(gestes, Is.Empty, moyen + " tenu après la relance fait un geste");
            Assert.That(relance.Relances, Is.EqualTo(1), moyen + " tenu relance encore");
            Release(bouton);
            ImageJouee();
            Assert.That(gestes, Is.Empty, "relâcher fait un geste");

            if (!estAussiUnGeste) return;
            Press(bouton);
            ImageJouee();
            Assert.That(gestes.Select(g => g.Action), Is.EqualTo(new[] { geste }), moyen + " pressé héros debout ne fait pas " + geste + " : le test ne prouve rien");
        }

        // L'ordre des images du jeu : la pause avant le héros, l'écran de mort après lui.
        [Test]
        public void LEcranDeMortPasseApresLeHerosEtLaPauseAvant()
        {
            int Ordre(Type type) => type.GetCustomAttribute<DefaultExecutionOrder>()?.order ?? 0;
            Assert.That(Ordre(typeof(EcranDeMort)), Is.GreaterThan(Ordre(typeof(ControleDuHeros))), "l'écran de mort passe avant le héros : la pression qui relance le ferait dasher");
            Assert.That(Ordre(typeof(EcranDuTemps)), Is.LessThan(Ordre(typeof(ControleDuHeros))));
        }

        // La pause ouverte sur l'écran de mort prend la main : valider ne relance rien, et la pression qui la referme non
        // plus, tant qu'elle reste tenue.
        [Test]
        public void LaPauseOuverteParDessusNeRelanceRienEtSaFermetureNonPlus()
        {
            controle.Entrees.Activer();
            pause.Entrees.Activer();
            ecran.Entrees.Activer();
            Tuer();
            ImageJouee(0);
            ImageJouee(reglages.delaiAvantLaRelance);
            Assert.That(ecran.RelancePossible, Is.True);

            Press(clavier.escapeKey);
            ImageJouee();
            Release(clavier.escapeKey);
            ImageJouee();
            Assert.That(pause.Ouvert, Is.True, "Échap n'ouvre pas la pause sur l'écran de mort");
            Assert.That(ecran.Ouvert, Is.True, "la pause ferme l'écran de mort");
            Assert.That(ecran.RelancePossible, Is.False, "l'écran de mort lit encore sous la pause");
            Assert.That(ecran.Bouton.color, Is.EqualTo(temps.couleurDeLaFlecheEteinte));

            // Valider sur « Reprendre » ferme la pause : la même pression ne relance pas la salle.
            Press(manette.buttonSouth);
            ImageJouee();
            Assert.That(pause.Ouvert, Is.False, "valider ne reprend pas");
            Assert.That(relance.Relances, Is.EqualTo(0), "la pression qui ferme la pause relance la salle");
            for (int i = 0; i < 30; i++)
            {
                InputSystem.Update();
                ImageJouee();
            }
            Assert.That(relance.Relances, Is.EqualTo(0), "le bouton tenu après la pause relance la salle");
            Release(manette.buttonSouth);
            ImageJouee();
            Assert.That(ecran.RelancePossible, Is.True, "le bouton relâché, l'écran de mort ne lit plus");
            Assert.That(controle.Tombe, Is.True);

            Press(manette.buttonSouth);
            ImageJouee();
            Assert.That(relance.Relances, Is.EqualTo(1), "une nouvelle pression ne relance pas");
        }

        // ------------------------------- le morceau

        // À la chute, le morceau retombe à sa première couche, au début d'une mesure à venir, quelle que soit l'intensité du
        // combat ; il ne s'arrête pas, la relance remet l'intensité à zéro, et un geste du héros relevé se juge sur la même
        // horloge.
        [Test]
        public void ALaChuteLeMorceauRetombeASaPremiereCoucheSurLaMesureSansSArreter()
        {
            long temps = JouerJusquAuMilieuDuCombat();
            var plan = horloge.PlanDesCouches;
            Assert.That(plan.CouchesVoulues, Is.GreaterThan(1), "l'intensité n'a ouvert aucune couche : le test ne prouve rien");
            double depart = horloge.Depart;

            // Un coup qui ne tue pas : l'intensité monte, le morceau garde les couches qu'elle ouvre.
            int intensite = combo.Intensite.Valeur;
            controle.Recevoir(1, NomDuTireur);
            Image(temps);
            Assert.That(controle.Tombe, Is.False);
            Assert.That(combo.Intensite.Valeur, Is.GreaterThanOrEqualTo(intensite), "un coup reçu fait retomber l'intensité");
            Assert.That(plan.CouchesVoulues, Is.EqualTo(Math.Min(combo.CouchesOuvertes, plan.NombreDeCouches)), "le morceau ne suit pas l'intensité après un coup reçu");
            Assert.That(plan.CouchesVoulues, Is.GreaterThan(1), "un coup reçu qui ne tue pas ferme des couches");

            // Les couches que l'intensité ouvre s'entendent avant le coup fatal : demandée avant que leur changement soit
            // mixé, la chute ne ferait que l'effacer, en revenant aux couches entendues, sans dater de retombée.
            var ouvertes = plan.Changements[plan.Changements.Count - 1];
            Assert.That(ouvertes.Couches, Is.GreaterThan(1), "le plan n'a daté aucune couche ouverte par l'intensité : le test ne prouve rien");
            double t = temps;
            while (horloge.EchantillonsJoues <= ouvertes.Echantillon + plan.Marge)
            {
                t += 0.25;
                Assert.That(t, Is.LessThan(temps + 2 * couches.tempsParMesure), "les couches de l'intensité ne s'entendent jamais");
                Image(t);
            }
            long apres = (long)Math.Ceiling(t);
            Image(apres);
            Assert.That(plan.CouchesEntendues(horloge.EchantillonsJoues), Is.GreaterThan(1), "les couches de l'intensité ne s'entendent pas avant la chute : le test ne prouve rien");
            Assert.That(controle.Tombe, Is.False, "le héros est tombé avant le coup fatal : le test ne prouve rien");

            // Le coup fatal : l'intensité garde de quoi ouvrir des couches, c'est la chute du héros qui les retire.
            Tuer();
            Assert.That(controle.Tombe, Is.True, "le héros ne tombe pas : le test ne prouve rien");
            Assert.That(combo.CouchesOuvertes, Is.GreaterThan(1), "l'intensité n'ouvre plus de couche : le test ne prouve pas que la chute la retire");
            Image(apres);
            Assert.That(plan.CouchesVoulues, Is.EqualTo(1), "le héros tombé, le morceau garde ses couches");
            var dernier = plan.Changements[plan.Changements.Count - 1];
            Assert.That(dernier.Couches, Is.EqualTo(1));
            Assert.That(dernier.Echantillon, Is.GreaterThanOrEqualTo(horloge.EchantillonsJoues), "la retombée est datée dans le passé");
            long mesure = 0;
            while (plan.PremierEchantillonDeLaMesure(mesure) < dernier.Echantillon) mesure++;
            Assert.That(plan.PremierEchantillonDeLaMesure(mesure), Is.EqualTo(dernier.Echantillon), "le morceau ne retombe pas sur un début de mesure");

            PasserLeDelai();
            ecran.Avancer(IMAGE_S, true, true);
            Image(apres + 0.5);
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(0), "la relance ne remet pas l'intensité à zéro");
            Assert.That(plan.CouchesVoulues, Is.EqualTo(1), "la relance rouvre des couches");
            Assert.That(horloge.Commence, Is.True, "le morceau s'est arrêté");
            Assert.That(horloge.Depart, Is.EqualTo(depart), "le morceau est reparti de son début");

            // Le premier geste du héros relevé, pile sur un temps, est jugé juste : le combo repart de un.
            gestes.Clear();
            GestesJustes(1, apres + 2);
            Assert.That(gestes, Has.Count.EqualTo(1));
            Assert.That(gestes[0].SurLeTemps, Is.True, "le geste du héros relevé n'est pas jugé sur le temps du morceau");
            Assert.That(combo.Valeur, Is.EqualTo(1));
            Assert.That(plan.CouchesVoulues, Is.EqualTo(1), "un geste juste du héros relevé ouvre une couche : seule l'intensité en ouvre");
        }

        // ------------------------------- la salle remise

        // La salle remise en plein combat ne garde ni ennemi, ni zone, ni vague en attente.
        [Test]
        public void LaSalleRemiseEnPleinCombatNeGardeRien()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Jouer(OUVERTURE, OUVERTURE + 2);
            Assert.That(salle.EnnemisVivants, Is.EqualTo(2));
            Abattre(LeTireur());
            Assert.That(salle.GetComponentsInChildren<ControleDeLEnnemi>(true).Count(e => !e.EnReserve), Is.EqualTo(2), "l'ennemi tombé est déjà retiré : le test ne prouve rien");

            salle.Remettre();
            Assert.That(salle.EnnemisVivants, Is.EqualTo(0));
            Assert.That(salle.GetComponentsInChildren<ControleDeLEnnemi>(true).Where(e => !e.EnReserve), Is.Empty, "un ennemi reste dans la salle remise, hors de sa réserve");
            Assert.That(salle.GetComponentsInChildren<ZoneDuDanger>(true).Where(z => z.ennemi == null || !z.ennemi.EnReserve), Is.Empty, "une zone du danger reste dans la salle remise, hors de sa réserve");
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente));
            Assert.That(salle.VaguesParties, Is.EqualTo(0));
            Assert.That(salle.TempsDOuverture, Is.EqualTo(-1));
            // Le héros, resté dans le cercle, relance la salle au temps suivant : rien n'entre avant le délai de la vague.
            Image(OUVERTURE + 2.5);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat));
            Assert.That(salle.EnnemisVivants, Is.EqualTo(0), "une vague de la tentative d'avant entre dans la salle remise");
        }
    }
}
