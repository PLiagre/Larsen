using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Larsen.Tests
{
    // Une vague sort de la neige sans rien fabriquer : la salle du départ, celle que le décor des salles déclare, jouée de
    // l'ouverture au nettoyage aux mesures de la première scène (`SalleLivreeEnEssai`), le corps de chaque ennemi actualisé
    // à chaque image comme en jeu, et chaque ennemi abattu dès qu'il est sorti de la neige.
    //   - Rouge d'abord : de l'ouverture au nettoyage, aucun ennemi n'est fabriqué par le catalogue
    //     (`CatalogueDesEnnemis.EnnemisFabriques`), aucun corps à squelette n'est posé (`GestesDeLEnnemi.CorpsPoses`) et
    //     aucun disque de marque n'est fabriqué (`ControleDeLEnnemi.MarquesFabriquees`). L'essai ne prouve rien si toutes
    //     les vagues ne sont pas parties, si un ennemi du fichier n'est pas entré, si un ennemi n'avait pas son corps quand
    //     il est sorti de la neige, ou si aucun n'a montré sa marque.
    //   - Avant l'ouverture, la réserve tient autant d'ennemis préparés de chaque type que les vagues en font entrer,
    //     éteints, chacun avec son corps à squelette. Une halte la vide.
    //   - L'ennemi préparé qui entre est celui qu'on vient de fabriquer au même endroit, à la même image, endurci, dans la
    //     même meute et sorti de la neige, jusqu'à la fin de sa sortie.
    public class VagueSansFabriqueTests
    {
        static readonly Vector3 AILLEURS = new Vector3(900, 0, -900);
        const int IMAGES_PAR_TEMPS = SalleLivreeEnEssai.IMAGES_PAR_TEMPS;
        // Le temps du morceau au milieu duquel le héros entre dans le cercle.
        const int TEMPS_DE_L_ENTREE = 8;
        // Les temps au-delà desquels une salle qui se bat encore fait échouer l'essai.
        const int TEMPS_AU_PLUS = 400;

        // Le texte du fichier de la salle du départ, lu dans le dossier de la run.
        public static string TexteDeLaSalleDuDepart()
        {
            string nom = DecorDesSallesTests.DecorLivre().salleDuDepart;
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Larsen/Salles/Run/" + nom + ".txt");
            Assert.That(fichier, Is.Not.Null, "la salle du départ « " + nom + " » n'est pas un fichier de la run");
            return fichier.text;
        }

        [Test]
        public void UneVagueSortDeLaNeigeSansRienFabriquer()
        {
            using (var essai = new SalleLivreeEnEssai(TexteDeLaSalleDuDepart(), SalleEnSceneTests.ReglagesLivres(), AILLEURS))
            {
                var salle = essai.Salle;
                essai.Image(TEMPS_DE_L_ENTREE);
                essai.PlacerLeHerosDansLeCercle();
                double t = TEMPS_DE_L_ENTREE + 0.5;
                essai.Image(t);
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "le héros dans le cercle ne lance pas la salle : l'essai ne prouve rien");
                Assert.That(salle.EnnemisVivants, Is.EqualTo(0), "des ennemis entrent à l'ouverture : l'essai ne prouve rien");

                long fabriques = CatalogueDesEnnemis.EnnemisFabriques, corps = GestesDeLEnnemi.CorpsPoses, marques = ControleDeLEnnemi.MarquesFabriquees;
                var entres = new HashSet<ControleDeLEnnemi>();
                int marquesVues = 0, corpsALaSortie = 0;
                float dt = (float)(essai.DureeDUnTemps / IMAGES_PAR_TEMPS);
                try
                {
                    while (salle.Etat == EtatDeLaSalle.Combat && t < TEMPS_DE_L_ENTREE + TEMPS_AU_PLUS)
                    {
                        t += 1.0 / IMAGES_PAR_TEMPS;
                        essai.Image(t);
                        foreach (var ennemi in salle.Ennemis.ToList())
                        {
                            var gestes = ennemi.GetComponent<GestesDeLEnnemi>();
                            Assert.That(gestes, Is.Not.Null, ennemi.name + " n'a pas de gestes : l'essai ne prouve rien");
                            gestes.Actualiser(dt);
                            if (entres.Add(ennemi) && ennemi.Marque != null) marquesVues++;
                            if (!SalleLivreeEnEssai.FinirLaSortie(ennemi)) continue;
                            if (gestes.MeneUnSquelette && gestes.CorpsPose != null) corpsALaSortie++;
                            ennemi.Encaisser(essai.Heros.reglages, ennemi.reglages.pointsDeVie);
                        }
                    }
                }
                finally
                {
                    // La salle nettoyée par une chute ralentit le temps du jeu : l'essai le rend entier aussitôt, avant que
                    // l'éditeur puisse enregistrer le ralenti dans les réglages du projet.
                    salle.Fin.Lever();
                    Time.timeScale = 1f;
                }

                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Nettoyee), "la salle n'est pas nettoyée au temps " + t + " : l'essai ne prouve rien");
                Assert.That(salle.VaguesParties, Is.EqualTo(salle.NombreDeVagues), "toutes les vagues ne sont pas parties : l'essai ne prouve rien");
                Assert.That(entres, Has.Count.EqualTo(salle.Donnees.NombreDEnnemis), "les ennemis du fichier ne sont pas tous entrés : l'essai ne prouve rien");
                Assert.That(corpsALaSortie, Is.EqualTo(entres.Count), "un ennemi est sorti de la neige sans son corps à squelette : l'essai ne prouve rien");
                Assert.That(marquesVues, Is.GreaterThan(0), "aucun ennemi n'a montré sa marque : l'essai ne prouve rien");

                Assert.That(CatalogueDesEnnemis.EnnemisFabriques - fabriques, Is.EqualTo(0), "des ennemis sont fabriqués pendant que les vagues se battent");
                Assert.That(GestesDeLEnnemi.CorpsPoses - corps, Is.EqualTo(0), "des corps à squelette sont posés pendant que les vagues se battent");
                Assert.That(ControleDeLEnnemi.MarquesFabriquees - marques, Is.EqualTo(0), "des disques de marque sont fabriqués pendant que les vagues se battent");
            }
        }

        // Avant l'ouverture, la réserve de la salle du départ tient autant d'ennemis préparés de chaque type que ses vagues en
        // font entrer, éteints : aucun n'est une cible ni ne se trouve dans les recherches de la scène, chacun a déjà son corps
        // à squelette.
        [Test]
        public void LaSalleSePrepareAvantLeCombat()
        {
            using (var essai = new SalleLivreeEnEssai(TexteDeLaSalleDuDepart(), SalleEnSceneTests.ReglagesLivres(), AILLEURS))
            {
                var salle = essai.Salle;
                essai.Image(TEMPS_DE_L_ENTREE);
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente));
                var demandes = salle.Donnees.Vagues.SelectMany(v => v.Ennemis).GroupBy(d => d.Type).ToList();
                Assert.That(demandes, Is.Not.Empty, "la salle du départ ne demande aucun ennemi : l'essai ne prouve rien");
                foreach (var type in demandes)
                    Assert.That(salle.EnnemisEnReserve(type.Key), Is.EqualTo(type.Count()), "la réserve n'a pas les « " + type.Key + " » que les vagues font entrer");
                var prepares = salle.GetComponentsInChildren<ControleDeLEnnemi>(true);
                Assert.That(prepares, Has.Length.EqualTo(salle.Donnees.NombreDEnnemis), "la salle porte d'autres ennemis que ceux de sa réserve");
                foreach (var ennemi in prepares)
                {
                    Assert.That(ennemi.EnReserve, Is.True, ennemi.name + " n'est pas en réserve");
                    Assert.That(ennemi.gameObject.activeSelf, Is.False, ennemi.name + " préparé reste allumé");
                    Assert.That(ennemi.Zone != null && !ennemi.Zone.gameObject.activeSelf, Is.True, ennemi.name + " préparé n'a pas sa zone, ou elle reste allumée");
                    Assert.That(Cible.Toutes, Has.No.Member(ennemi), ennemi.name + " préparé est une cible");
                    var gestes = ennemi.GetComponent<GestesDeLEnnemi>();
                    Assert.That(gestes.MeneUnSquelette && gestes.CorpsPose != null, Is.True, ennemi.name + " préparé n'a pas son corps à squelette");
                }
                Assert.That(Object.FindObjectsByType<ControleDeLEnnemi>(FindObjectsSortMode.None).Where(e => e.transform.IsChildOf(salle.transform)), Is.Empty,
                    "un ennemi préparé se trouve dans les recherches de la scène");
            }
        }

        // Une halte ne garde aucun ennemi préparé : la réserve de la salle d'avant est vidée à son ouverture, ses ennemis
        // retirés de la scène.
        [Test]
        public void LaHalteVideLaReserve()
        {
            using (var essai = new SalleLivreeEnEssai(TexteDeLaSalleDuDepart(), SalleEnSceneTests.ReglagesLivres(), AILLEURS))
            {
                var salle = essai.Salle;
                essai.Image(TEMPS_DE_L_ENTREE);
                var types = salle.Donnees.Vagues.SelectMany(v => v.Ennemis).Select(d => d.Type).Distinct().ToList();
                Assert.That(types.Sum(salle.EnnemisEnReserve), Is.GreaterThan(0), "la réserve est vide avant la halte : l'essai ne prouve rien");
                salle.OuvrirLaHalte(1);
                foreach (var type in types)
                    Assert.That(salle.EnnemisEnReserve(type), Is.Zero, "la halte garde des « " + type + " » préparés");
                Assert.That(salle.GetComponentsInChildren<ControleDeLEnnemi>(true), Is.Empty, "un ennemi préparé reste sous la halte");
            }
        }

        // Rouge d'abord : l'ennemi préparé qui entre avec la première vague, sous la contrainte de vie du fichier de run du
        // jeu, est celui qu'on vient de fabriquer au même endroit, à la même image, endurci, dans la même meute et sorti de la
        // neige : sa place, son regard, sa vie, son état, sa marque, son corps physique, sa zone ; puis, image après image
        // jusqu'à la fin de sa sortie, son geste et la pose de son squelette. Il a quitté la réserve, et sa chute le retire
        // des vivants.
        [Test]
        public void UnEnnemiPrepareEntreCommeUnEnnemiNeuf()
        {
            var plan = PlanDeRun.LireFichier(System.IO.Path.Combine(Application.dataPath, "Larsen", "Run", "RunDuJeu.txt"));
            var vie = plan.Contraintes.Where(c => c.Effet == EffetDeContrainte.VieDesEnnemis).ToList();
            Assert.That(vie, Has.Count.EqualTo(1), "le fichier de run du jeu ne déclare pas une contrainte de vie : l'essai ne prouve rien");
            var chiffres = new ChiffresDesContraintes(vie);
            Assert.That(chiffres.FacteurDeVie, Is.GreaterThan(1m), "la contrainte de vie n'endurcit pas : l'essai ne prouve rien");

            using (var essai = new SalleLivreeEnEssai("vague apres 2 : contact@nord-est\n", SalleEnSceneTests.ReglagesLivres(), AILLEURS))
            {
                var salle = essai.Salle;
                salle.Contraintes = chiffres;
                essai.Image(TEMPS_DE_L_ENTREE);
                Assert.That(salle.EnnemisEnReserve("contact"), Is.EqualTo(1), "le pillard n'est pas préparé : l'essai ne prouve rien");
                essai.PlacerLeHerosDansLeCercle();
                double t = TEMPS_DE_L_ENTREE + 0.5;
                essai.Image(t);
                while (salle.VaguesParties == 0 && t < TEMPS_DE_L_ENTREE + 16)
                {
                    t += 1.0 / IMAGES_PAR_TEMPS;
                    essai.PoserLHorloge(t);
                    salle.Actualiser();
                }
                Assert.That(salle.VaguesParties, Is.EqualTo(1), "la vague n'est pas partie : l'essai ne prouve rien");
                var prepare = salle.Ennemis.Single();
                Assert.That(prepare.EnReserve, Is.False, "l'ennemi entré se dit encore en réserve");
                Assert.That(salle.EnnemisEnReserve("contact"), Is.EqualTo(0), "l'ennemi entré n'a pas quitté la réserve");
                var gestesDuPrepare = prepare.GetComponent<GestesDeLEnnemi>();
                Assert.That(gestesDuPrepare.CorpsPose, Is.Not.Null, "l'ennemi entré n'a pas été préparé avec son corps : l'essai ne prouve rien");

                var entree = salle.entrees.Single(e => e.name == "nord-est").position;
                var versLeHeros = essai.Heros.transform.position - entree;
                versLeHeros.y = 0;
                var neuf = salle.catalogue.Fabriquer("contact", entree, essai.Heros, essai.Horloge, versLeHeros, salle.transform);
                neuf.Endurcir(chiffres.FacteurDeVie);
                neuf.Meute = salle.Meute("contact");
                neuf.SortirDeLaNeige();
                var gestesDuNeuf = neuf.GetComponent<GestesDeLEnnemi>();
                try
                {
                    Comparer(prepare, neuf, "à l'entrée");
                    float dt = (float)(essai.DureeDUnTemps / IMAGES_PAR_TEMPS);
                    int images = 0;
                    while (prepare.SortDuSol && t < TEMPS_DE_L_ENTREE + 32)
                    {
                        t += 1.0 / IMAGES_PAR_TEMPS;
                        essai.PoserLHorloge(t);
                        prepare.Avancer(dt);
                        neuf.Avancer(dt);
                        gestesDuPrepare.Actualiser(dt);
                        gestesDuNeuf.Actualiser(dt);
                        string quand = "au temps " + t.ToString("0.###");
                        Comparer(prepare, neuf, quand);
                        Assert.That(gestesDuPrepare.Animation.Geste, Is.EqualTo(gestesDuNeuf.Animation.Geste), quand + " : l'ennemi préparé ne joue pas le geste du neuf");
                        Assert.That(gestesDuPrepare.Ecart, Is.EqualTo(gestesDuNeuf.Ecart).Within(1e-3f), quand + " : le squelette de l'ennemi préparé n'a pas la pose du neuf");
                        Assert.That(gestesDuPrepare.CorpsPose.transform.localPosition, Is.EqualTo(gestesDuNeuf.CorpsPose.transform.localPosition), quand + " : le corps préparé n'est pas posé comme le neuf");
                        images++;
                    }
                    Assert.That(images, Is.GreaterThan(1), "aucune image de sortie comparée : l'essai ne prouve rien");
                    Assert.That(prepare.SortDuSol, Is.False, "la sortie ne finit pas : l'essai ne prouve rien");
                    Assert.That(gestesDuPrepare.Ecart, Is.GreaterThan(0), "le squelette de l'ennemi préparé ne bouge pas : l'essai ne prouve rien");

                    prepare.Encaisser(essai.Heros.reglages, prepare.reglages.pointsDeVie * (float)chiffres.FacteurDeVie);
                    Assert.That(salle.EnnemisVivants, Is.EqualTo(0), "la chute de l'ennemi préparé ne le retire pas des vivants");
                }
                finally
                {
                    gestesDuNeuf.Liberer();
                    if (neuf.Zone != null) Object.DestroyImmediate(neuf.Zone.gameObject);
                    Object.DestroyImmediate(neuf.gameObject);
                }
            }
        }

        // Les fautes d'un ennemi entré qui n'est pas le neuf : sa place, son regard, son type, son héros, son morceau, son
        // automate (état, vie, facteur, marque, sortie, contact), sa meute, sa marque, son corps physique, ses rendus et sa zone.
        static void Comparer(ControleDeLEnnemi prepare, ControleDeLEnnemi neuf, string quand)
        {
            Assert.That(Vector3.Distance(prepare.transform.position, neuf.transform.position), Is.LessThan(1e-4f), quand + " : l'ennemi préparé n'est pas à la place du neuf");
            Assert.That(Quaternion.Angle(prepare.transform.rotation, neuf.transform.rotation), Is.LessThan(1e-2f), quand + " : l'ennemi préparé ne regarde pas où regarde le neuf");
            Assert.That(prepare.reglages, Is.SameAs(neuf.reglages));
            Assert.That(prepare.heros, Is.SameAs(neuf.heros), quand + " : l'ennemi préparé ne vise pas le héros");
            Assert.That(prepare.horloge, Is.SameAs(neuf.horloge), quand + " : l'ennemi préparé ne frappe pas sur le morceau");
            var a = prepare.Automate;
            var b = neuf.Automate;
            Assert.That(a.Etat, Is.EqualTo(b.Etat), quand + " : l'état diffère");
            Assert.That(a.PointsDeVie, Is.EqualTo(b.PointsDeVie), quand + " : la vie diffère");
            Assert.That(prepare.FacteurDeVie, Is.EqualTo(neuf.FacteurDeVie), quand + " : l'ennemi préparé n'est pas endurci comme le neuf");
            Assert.That(a.EnMarque, Is.EqualTo(b.EnMarque), quand + " : la marque diffère");
            Assert.That(a.PartDeLaSortie, Is.EqualTo(b.PartDeLaSortie).Within(1e-5f), quand + " : la sortie diffère");
            Assert.That(prepare.Touchable, Is.EqualTo(neuf.Touchable), quand + " : l'un se touche et pas l'autre");
            Assert.That(prepare.Meute, Is.SameAs(neuf.Meute), quand + " : l'ennemi préparé n'est pas dans la meute du neuf");
            Assert.That(prepare.Marque != null, Is.EqualTo(neuf.Marque != null), quand + " : l'un montre sa marque et pas l'autre");
            if (prepare.Marque != null)
            {
                Assert.That(prepare.Marque.gameObject.activeInHierarchy && prepare.Marque.enabled, Is.True, quand + " : la marque de l'ennemi préparé ne se voit pas");
                Assert.That(Vector3.Distance(prepare.Marque.transform.position, neuf.Marque.transform.position), Is.LessThan(1e-4f), quand + " : la marque n'est pas où est celle du neuf");
                Assert.That(prepare.Marque.transform.lossyScale, Is.EqualTo(neuf.Marque.transform.lossyScale), quand + " : la marque n'a pas la taille de celle du neuf");
                Assert.That(prepare.Marque.sharedMaterial, Is.SameAs(neuf.Marque.sharedMaterial), quand + " : la marque n'a pas la matière de celle du neuf");
            }
            Assert.That(prepare.CorpsDeLEnnemi.enabled, Is.EqualTo(neuf.CorpsDeLEnnemi.enabled), quand + " : l'un arrête le héros et pas l'autre");
            Assert.That(prepare.GetComponentsInChildren<Renderer>().Any(r => r.enabled), Is.EqualTo(neuf.GetComponentsInChildren<Renderer>().Any(r => r.enabled)), quand + " : l'un se voit et pas l'autre");
            Assert.That(prepare.gameObject.activeInHierarchy, Is.True, quand + " : l'ennemi préparé reste éteint");
            Assert.That(prepare.Zone != null && prepare.Zone.gameObject.activeInHierarchy && prepare.Zone.ennemi == prepare, Is.True, quand + " : l'ennemi préparé n'a pas sa zone allumée");
            Assert.That(prepare.Zone.transform.position.y, Is.EqualTo(neuf.Zone.transform.position.y).Within(1e-4f), quand + " : la zone n'est pas au sol de l'entrée");
            Assert.That(prepare.Zone.Visible, Is.EqualTo(neuf.Zone.Visible), quand + " : l'une des deux zones se voit et pas l'autre");
            Assert.That(Cible.Toutes, Has.Member(prepare), quand + " : l'ennemi préparé n'est pas une cible");
        }
    }
}
