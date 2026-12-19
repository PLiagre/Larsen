using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Deux animations d'un ennemi s'enchaînent sans saut de pose. Sur le corps livré de chaque type qui mène un squelette,
    // mené par son automate, son animation et son lecteur à `imagesParSecondeDeLaMesure` images par seconde, chaque passage
    // de l'automate est joué, coupé au début, au milieu et à la fin de l'état d'où il part :
    //   - de l'approche vers l'annonce, quand le héros arrive à sa portée ;
    //   - de l'approche, de l'annonce, de la récupération vers l'étourdi (son coup renvoyé), vers la projection (un coup
    //     fort, pour un type qu'il met à terre) et vers la chute ; de l'étourdi vers la projection et la chute ; de la
    //     projection vers la chute ;
    //   - et, une fois chacune, la fin naturelle de l'annonce (la frappe, puis la détente), de la récupération, de l'étourdi
    //     et de la projection.
    // On lit la pose de l'image d'avant le passage, puis de chaque image jusqu'après la fin du plus long fondu. Le plus grand
    // tour d'un os en une image, avec les fondus des ennemis (`fonduDUnEnnemiVersUnGeste`, `fonduDUnEnnemiVersUneBoucle`),
    // tient sous `margeDuFonduDUnEnnemi` fois la référence, le plus grand écart entre deux images voisines
    // des animations que le passage joue (`SautDePose.MesurerLePassage`). Avec des fondus de 0 seconde, des passages sont
    // refusés, chacun nommé ; une liste de passages vide est refusée. Le pillard de Meshy, que les réglages ne nomment pas
    // encore, est joué de même, porté par le type contact.
    public class EnchainementsDesEnnemisTests
    {
        enum Etat { Approche, Annonce, Recuperation, Etourdi, ATerre }
        enum Vers { Annonce, Etourdi, Projection, Chute, FinNaturelle }

        sealed class Passage
        {
            public string nom;
            public Etat depuis;
            // La part de l'état d'où il part, quand le passage commence : 0 une image après son début, 1 une image avant sa fin.
            public float part;
            public Vers vers;
        }

        static readonly (string nom, float part)[] COUPES = { ("au début", 0), ("au milieu", 0.5f), ("à la fin", 1) };

        // La référence de chaque geste de chaque corps, par le nom de son dossier : le plus grand écart entre deux images
        // voisines de son animation, lue à la cadence de la mesure.
        static Dictionary<string, Dictionary<string, float>> references;

        [OneTimeSetUp]
        public void LireLesReferences()
        {
            var modeles = BancDuHeros.ModelesLivres();
            var corps = BancDeLEnnemi.CorpsLivres();
            references = new Dictionary<string, Dictionary<string, float>>();
            foreach (var type in GestesDesEnnemisTests.TypesASquelette())
            {
                var duType = corps.Trouver(type);
                Assert.That(duType, Is.Not.Null, "« " + type + " » n'a pas de corps livré");
                LireLesReferences(duType, modeles);
            }
            LireLesReferences(CorpsDesEnnemisAuBuild.Lire(TYPE_DU_PILLARD_DE_MESHY, NOM_DU_PILLARD_DE_MESHY), modeles);
        }

        static void LireLesReferences(CorpsDesEnnemis.CorpsDUnType duCorps, ReglagesDesModeles modeles)
        {
            Assert.That(duCorps.Fautes(), Is.Empty, duCorps.nom + " :\n" + string.Join("\n", duCorps.Fautes()));
            var instance = Object.Instantiate(duCorps.corps);
            try
            {
                var animateur = instance.GetComponent<Animator>();
                var parGeste = new Dictionary<string, float>();
                foreach (var paire in duCorps.Animations())
                {
                    bool boucle = CalageDesGestes.ENNEMI.Boucle(paire.Key);
                    var poses = ControleDesModeles.PosesDe(animateur, paire.Value, boucle, modeles.imagesParSecondeDeLaMesure);
                    parGeste[paire.Key] = SautDePose.PlusGrandEcartVoisin(poses);
                }
                references[duCorps.nom] = parGeste;
                TestContext.Out.WriteLine(duCorps.type + " (" + duCorps.nom + ") : " + string.Join(", ", parGeste.Select(p => p.Key + " " + p.Value.ToString("0.##", CultureInfo.InvariantCulture) + "°")));
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        // Le pillard de Meshy : son dossier de Modeles/, et le type d'ennemi qui le portera.
        const string NOM_DU_PILLARD_DE_MESHY = "pillard";
        const string TYPE_DU_PILLARD_DE_MESHY = "contact";

        static string Nombre(double x) => x.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',');

        // La marche d'un ennemi avance son cycle de la distance que son corps parcourt : sa vitesse, en fois la sienne, se
        // lit sur son calage (ses mètres par cycle) et sa durée, à la vitesse d'approche de son type, et elle ne va jamais
        // au-delà de `vitesseMaximaleDeLElan`. Chaque type en jeu tient sur son corps livré, et le pillard de Meshy, jugé
        // pour le type contact qui le portera. La marche lente (2,033 m en 5,5 s) jouée à 5,5 m/s va à 14,88 fois sa
        // vitesse, et elle est refusée, comme une marche sans cycle au calage.
        [Test]
        public void LaVitesseDeLaMarcheSeLitSurLeCalage()
        {
            var modeles = BancDuHeros.ModelesLivres();
            float plafond = modeles.vitesseMaximaleDeLElan;
            Assert.That(plafond, Is.GreaterThanOrEqualTo(1));

            // La règle, sur des chiffres posés.
            var lente = CalageDesGestes.LireLeCalage("marche : boucle ; cycle 2,033 m");
            Assert.That(CalageDesGestes.VitesseDeLaMarche(5.5f, 2.033f, 5.5f), Is.EqualTo(14.88).Within(0.01));
            var fautes = CalageDesGestes.FautesDeLaMarche(lente, 5.5f, 5.5f, 2.5f);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("« marche » : à 5,5 m/s, la marche joue ses 2,033 m en 5,5 s à 14,88 fois sa vitesse, au-delà de 2,5 fois"));
            // Au plafond, elle passe ; un peu au-delà, elle le dépasse ; plus lente, elle tient.
            Assert.That(CalageDesGestes.FautesDeLaMarche(lente, 2.033f * 2.5f / 5.5f, 5.5f, 2.5f), Is.Empty);
            Assert.That(CalageDesGestes.FautesDeLaMarche(lente, 2.033f * 2.6f / 5.5f, 5.5f, 2.5f), Has.Count.EqualTo(1));
            Assert.That(CalageDesGestes.FautesDeLaMarche(lente, 5.5f, 2.033f / 5.5f, 2.5f), Is.Empty);
            // Rien à juger est une faute.
            Assert.That(CalageDesGestes.FautesDeLaMarche(CalageDesGestes.LireLeCalage("marche : boucle"), 5.5f, 5.5f, 2.5f),
                Is.EqualTo(new[] { "le calage ne dit pas les mètres que « marche » parcourt en un cycle : sa vitesse ne se juge pas" }));
            Assert.That(CalageDesGestes.FautesDeLaMarche(null, 5.5f, 5.5f, 2.5f), Has.Count.EqualTo(1));
            Assert.That(CalageDesGestes.FautesDeLaMarche(lente, 0, 5.5f, 2.5f), Has.Count.EqualTo(1).And.Some.Contains("n'a pas de durée"));
            Assert.That(CalageDesGestes.VitesseDeLaMarche(5.5f, 0, 1), Is.NaN);

            // Chaque type en jeu, sur son corps livré, à sa vitesse d'approche livrée.
            var catalogue = ControleDesModeles.CatalogueDesEnnemisLivre();
            Assert.That(catalogue, Is.Not.Null, "le catalogue des ennemis n'est pas à " + ControleDesModeles.CHEMIN_DU_CATALOGUE_DES_ENNEMIS);
            var corps = BancDeLEnnemi.CorpsLivres();
            var types = GestesDesEnnemisTests.TypesASquelette();
            Assert.That(types, Is.Not.Empty, "aucun type d'ennemi ne mène un squelette : le contrôle ne prouve rien");
            foreach (var type in types)
            {
                var duType = corps.Trouver(type);
                var r = catalogue.Trouver(type);
                Assert.That(duType, Is.Not.Null, type + " n'a pas de corps livré");
                Assert.That(r, Is.Not.Null, type + " n'est pas un type du catalogue");
                var marche = duType.Animation(AnimationDeLEnnemi.MARCHE);
                Assert.That(marche, Is.Not.Null, type + " n'a pas de marche");
                double vitesse = CalageDesGestes.VitesseDeLaMarche(r.vitesseDApproche, duType.Calage.gestes[AnimationDeLEnnemi.MARCHE].cycle, marche.length);
                TestContext.Out.WriteLine(type + " (" + duType.nom + ") : à " + Nombre(r.vitesseDApproche) + " m/s, la marche joue à " + Nombre(vitesse) + " fois sa vitesse");
                var duTypeFautes = CalageDesGestes.FautesDeLaMarche(duType.Calage, marche.length, r.vitesseDApproche, plafond);
                Assert.That(duTypeFautes, Is.Empty, type + " (" + duType.nom + ") :\n" + string.Join("\n", duTypeFautes));
            }

            // La course de Brandr, telle que le héros la joue à sa vitesse : un repère pour une course humanoïde.
            string heros = ControleDesModeles.NomDuHeros();
            var calageDuHeros = CalageDesGestes.LireLeCalage(System.IO.File.ReadAllText(ImportDesModeles.DOSSIER + "/" + heros + "/" + CalageDesGestes.FICHIER_DE_CALAGE));
            var course = ControleDesModeles.AnimationDe(ImportDesModeles.DOSSIER + "/" + heros + "/" + heros + "@" + CalageDesGestes.GESTE_A_CYCLE + ".fbx");
            var reglagesDuHeros = UnityEditor.AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(ControleDesModeles.CHEMIN_DES_REGLAGES_DU_HEROS);
            if (course != null && reglagesDuHeros != null && calageDuHeros.gestes.TryGetValue(CalageDesGestes.GESTE_A_CYCLE, out var cycleDuHeros))
                TestContext.Out.WriteLine(heros + " : à " + Nombre(reglagesDuHeros.vitesseDeMarche) + " m/s, sa course (" + Nombre(cycleDuHeros.cycle) + " m en " + Nombre(course.length)
                    + " s) joue à " + Nombre(CalageDesGestes.VitesseDeLaMarche(reglagesDuHeros.vitesseDeMarche, cycleDuHeros.cycle, course.length)) + " fois sa vitesse");

            // Le pillard de Meshy, que les réglages ne nomment pas encore, jugé pour le type contact.
            string dossier = ImportDesModeles.DOSSIER + "/" + NOM_DU_PILLARD_DE_MESHY;
            var calageDuPillard = CalageDesGestes.LireLeCalage(System.IO.File.ReadAllText(dossier + "/" + CalageDesGestes.FICHIER_DE_CALAGE));
            var marcheDuPillard = ControleDesModeles.AnimationDe(dossier + "/" + NOM_DU_PILLARD_DE_MESHY + "@" + AnimationDeLEnnemi.MARCHE + ".fbx");
            Assert.That(marcheDuPillard, Is.Not.Null, "le pillard de Meshy n'a pas de marche");
            var contact = catalogue.Trouver(TYPE_DU_PILLARD_DE_MESHY);
            TestContext.Out.WriteLine(NOM_DU_PILLARD_DE_MESHY + " : à " + Nombre(contact.vitesseDApproche) + " m/s, sa marche joue à "
                + Nombre(CalageDesGestes.VitesseDeLaMarche(contact.vitesseDApproche, calageDuPillard.gestes[AnimationDeLEnnemi.MARCHE].cycle, marcheDuPillard.length)) + " fois sa vitesse");
            var duPillard = ControleDesModeles.FautesDeLaMarcheDuDossier(NOM_DU_PILLARD_DE_MESHY, calageDuPillard, marcheDuPillard.length, modeles, catalogue, TYPE_DU_PILLARD_DE_MESHY);
            Assert.That(duPillard, Is.Empty, "le pillard de Meshy :\n" + string.Join("\n", duPillard));
        }

        // Le type met-il à terre sur un coup fort : sinon il n'a pas de projection.
        static bool SeCouche(ReglagesDeLEnnemi r) => !r.resteDeboutAuCoupFort;

        // Les passages d'un type, d'après ses réglages.
        static List<Passage> Passages(ReglagesDeLEnnemi r)
        {
            var passages = new List<Passage>();
            void Ajouter(Etat depuis, Vers vers)
            {
                foreach (var (coupe, part) in COUPES)
                    passages.Add(new Passage { nom = depuis + " " + coupe + ", vers " + vers, depuis = depuis, part = part, vers = vers });
            }
            bool couche = SeCouche(r);
            Ajouter(Etat.Approche, Vers.Annonce);
            foreach (var depuis in new[] { Etat.Approche, Etat.Annonce, Etat.Recuperation })
            {
                Ajouter(depuis, Vers.Etourdi);
                if (couche) Ajouter(depuis, Vers.Projection);
                Ajouter(depuis, Vers.Chute);
            }
            if (couche) Ajouter(Etat.Etourdi, Vers.Projection);
            Ajouter(Etat.Etourdi, Vers.Chute);
            if (couche) Ajouter(Etat.ATerre, Vers.Chute);
            var fins = new List<Etat> { Etat.Annonce, Etat.Recuperation, Etat.Etourdi };
            if (couche) fins.Add(Etat.ATerre);
            foreach (var depuis in fins)
                passages.Add(new Passage { nom = depuis + ", sa fin naturelle", depuis = depuis, part = 1, vers = Vers.FinNaturelle });
            return passages;
        }

        static EtatDeLEnnemi EtatDe(Etat e)
        {
            switch (e)
            {
                case Etat.Approche: return EtatDeLEnnemi.Approche;
                case Etat.Annonce: return EtatDeLEnnemi.Annonce;
                case Etat.Recuperation: return EtatDeLEnnemi.Recuperation;
                case Etat.Etourdi: return EtatDeLEnnemi.Etourdi;
                default: return EtatDeLEnnemi.ATerre;
            }
        }

        // Le geste que le passage doit atteindre : l'annonce suit la récupération, le héros restant à portée ; la marche
        // suit l'étourdi et la projection, le héros loin.
        static string Arrivee(Passage p)
        {
            switch (p.vers)
            {
                case Vers.Annonce: return AnimationDeLEnnemi.ANNONCE;
                case Vers.Etourdi: return AnimationDeLEnnemi.ETOURDI;
                case Vers.Projection: return AnimationDeLEnnemi.PROJECTION;
                case Vers.Chute: return AnimationDeLEnnemi.CHUTE;
            }
            return p.depuis == Etat.Annonce || p.depuis == Etat.Recuperation ? AnimationDeLEnnemi.ANNONCE : AnimationDeLEnnemi.MARCHE;
        }

        // Mène le banc d'image en image jusqu'à l'instant audio `instant`, sans quitter l'état `etat`.
        static void AllerJusquA(BancDeLEnnemi banc, double instant, EtatDeLEnnemi etat, float image, string nom)
        {
            for (int i = 0; banc.Instant + image <= instant + 1e-9; i++)
            {
                Assert.That(i, Is.LessThan(100000), nom + " : l'instant voulu n'arrive jamais");
                banc.Image(image);
                Assert.That(banc.Automate.Etat, Is.EqualTo(etat), nom + " : l'ennemi a quitté l'état voulu avant le passage, il ne prouve rien");
            }
        }

        // Mène le banc jusqu'à ce que l'automate soit dans `etat`.
        static void AttendreLEtat(BancDeLEnnemi banc, EtatDeLEnnemi etat, float image, string nom)
        {
            for (int i = 0; banc.Automate.Etat != etat; i++)
            {
                Assert.That(i, Is.LessThan(100000), nom + " : l'ennemi n'arrive jamais à " + etat);
                banc.Image(image);
            }
        }

        // Le temps du morceau `n` temps après le dernier temps atteint.
        static double ApresLeDernierTemps(BancDeLEnnemi banc, long n) =>
            banc.horloge.Carte.InstantDuTemps(Math.Max(0, banc.horloge.TempsEnCours(banc.Echantillons)) + n);

        // Mène le banc dans l'état d'où le passage part, à sa coupe. Rend l'instant audio où il y est entré et celui où il
        // en sortirait de lui-même.
        static void Amener(BancDeLEnnemi banc, Passage p, float image)
        {
            var r = banc.reglages;
            banc.Recommencer();
            banc.Image(image);
            double debut, fin;
            switch (p.depuis)
            {
                case Etat.Approche:
                    debut = banc.Instant;
                    fin = debut + banc.corps.Animation(AnimationDeLEnnemi.MARCHE).length;
                    break;
                case Etat.Annonce:
                case Etat.Recuperation:
                    banc.AmenerLeHeros();
                    AttendreLEtat(banc, EtatDeLEnnemi.Annonce, image, p.nom);
                    var attaque = banc.Automate.Attaque;
                    if (p.depuis == Etat.Annonce)
                    {
                        debut = banc.Instant;
                        fin = attaque.InstantDeResolution;
                    }
                    else
                    {
                        AttendreLEtat(banc, EtatDeLEnnemi.Recuperation, image, p.nom);
                        debut = banc.Instant;
                        fin = banc.horloge.Carte.InstantDuTemps(attaque.Frappe + r.tempsDeRecuperation);
                    }
                    break;
                case Etat.Etourdi:
                    fin = ApresLeDernierTemps(banc, r.tempsDEtourdissement);
                    banc.Automate.Etourdir(banc.horloge, banc.Echantillons);
                    banc.Image(image);
                    debut = banc.Instant;
                    break;
                default:
                    banc.Automate.Encaisser(0, banc.horloge, banc.Echantillons, ForceDuCoup.CoupFort, Vector2.down);
                    banc.Image(image);
                    debut = banc.Instant;
                    fin = banc.Automate.InstantDuRelever;
                    break;
            }
            var etat = EtatDe(p.depuis);
            Assert.That(banc.Automate.Etat, Is.EqualTo(etat), p.nom + " : l'ennemi n'est pas dans l'état voulu, le passage ne prouve rien");
            Assert.That(fin - debut, Is.GreaterThan(2 * image), p.nom + " : l'état est trop court pour être coupé");
            double coupe = p.part <= 0 ? debut + image : p.part >= 1 ? fin - image : debut + (fin - debut) * p.part;
            AllerJusquA(banc, coupe, etat, image, p.nom);
        }

        // Ce qui fait le passage, à l'image qui le commence.
        static void Declencher(BancDeLEnnemi banc, Vers vers)
        {
            switch (vers)
            {
                case Vers.Annonce:
                    banc.AmenerLeHeros();
                    break;
                case Vers.Etourdi:
                    banc.Automate.Etourdir(banc.horloge, banc.Echantillons);
                    break;
                case Vers.Projection:
                    banc.Automate.Encaisser(0, banc.horloge, banc.Echantillons, ForceDuCoup.CoupFort, Vector2.down);
                    break;
                case Vers.Chute:
                    banc.Automate.Encaisser(banc.Automate.PointsDeVie, banc.horloge, banc.Echantillons);
                    break;
            }
        }

        // Joue le passage `p` sur le banc : mène l'ennemi jusqu'à sa coupe, puis lit la pose de cette image et de chaque
        // image du passage. Rend la mesure du passage sous la marge des réglages du banc.
        static SautDePose.Mesure Jouer(BancDeLEnnemi banc, Passage p)
        {
            float image = 1f / banc.modeles.imagesParSecondeDeLaMesure;
            Amener(banc, p, image);
            var joues = new HashSet<string> { banc.Animation.Geste };
            var poses = new List<Quaternion[]> { banc.Pose() };
            Declencher(banc, p.vers);
            int images = Mathf.CeilToInt(Mathf.Max(banc.modeles.fonduDUnEnnemiVersUnGeste, banc.modeles.fonduDUnEnnemiVersUneBoucle) / image) + 3;
            for (int i = 0; i < images; i++)
            {
                banc.Image(image);
                joues.Add(banc.Animation.Geste);
                poses.Add(banc.Pose());
            }
            Assert.That(banc.Animation.Geste, Is.EqualTo(Arrivee(p)), p.nom + " : le passage n'arrive pas au geste voulu, il ne prouve rien");
            float reference = joues.Max(g => references[banc.corps.nom][g]);
            return SautDePose.MesurerLePassage(poses, reference, banc.modeles.margeDuFonduDUnEnnemi);
        }

        // Chaque passage refusé, une faute par passage, commençant par son nom ; une liste vide est une faute : elle ne
        // prouverait rien.
        static List<string> Fautes(IList<(string nom, SautDePose.Mesure mesure)> releves)
        {
            if (releves == null || releves.Count == 0) return new List<string> { "aucun passage joué : le contrôle ne prouve rien" };
            return releves.SelectMany(r => r.mesure.fautes.Select(f => r.nom + " : " + f)).ToList();
        }

        // Chaque passage du type `type` sous les réglages des modèles `modeles`, sur son corps livré ou, avec
        // `dossierDuCorps`, sur le corps de ce dossier ; les six passages les plus proches de la marge sont écrits.
        static List<(string nom, SautDePose.Mesure mesure)> JouerTout(string type, ReglagesDesModeles modeles, string dossierDuCorps = null)
        {
            var releves = new List<(string nom, SautDePose.Mesure mesure)>();
            using (var banc = new BancDeLEnnemi(type, true, modeles, dossierDuCorps))
            {
                foreach (var p in Passages(banc.reglages))
                    releves.Add((type + " (" + banc.corps.nom + "), " + p.nom, Jouer(banc, p)));
            }
            foreach (var r in releves.OrderByDescending(r => r.mesure.reference > 0 ? r.mesure.saut / r.mesure.reference : 0).Take(6))
                TestContext.Out.WriteLine(r.nom + " : saut " + r.mesure.saut.ToString("0.##", CultureInfo.InvariantCulture) + "°, référence "
                    + r.mesure.reference.ToString("0.##", CultureInfo.InvariantCulture) + "°, rapport "
                    + (r.mesure.reference > 0 ? r.mesure.saut / r.mesure.reference : 0).ToString("0.###", CultureInfo.InvariantCulture));
            return releves;
        }

        [Test]
        public void LaListeDesPassagesCouvreChaqueEtatEtChaqueFin([ValueSource(typeof(GestesDesEnnemisTests), nameof(GestesDesEnnemisTests.TypesASquelette))] string type)
        {
            var r = TroisEnnemisTests.ReglageLivre(type);
            try
            {
                var passages = Passages(r);
                int coupes = COUPES.Length;
                bool couche = SeCouche(r);
                Assert.That(passages.Count(p => p.vers == Vers.Annonce), Is.EqualTo(coupes));
                Assert.That(passages.Count(p => p.vers == Vers.Etourdi), Is.EqualTo(3 * coupes));
                Assert.That(passages.Count(p => p.vers == Vers.Projection), Is.EqualTo(couche ? 4 * coupes : 0));
                Assert.That(passages.Count(p => p.vers == Vers.Chute), Is.EqualTo((couche ? 5 : 4) * coupes));
                Assert.That(passages.Count(p => p.vers == Vers.FinNaturelle), Is.EqualTo(couche ? 4 : 3));
                Assert.That(passages.Select(p => p.nom).Distinct().Count(), Is.EqualTo(passages.Count), "deux passages portent le même nom");
            }
            finally
            {
                Object.DestroyImmediate(r);
            }
        }

        [Test]
        public void ChaquePassageTientSousLaMargeDuFondu([ValueSource(typeof(GestesDesEnnemisTests), nameof(GestesDesEnnemisTests.TypesASquelette))] string type)
        {
            var releves = JouerTout(type, BancDuHeros.ModelesLivres());
            var fautes = Fautes(releves);
            Assert.That(fautes, Is.Empty, "des passages sautent avec les fondus livrés :\n" + string.Join("\n", fautes));
        }

        [Test]
        public void UnPassageSecEstVu([ValueSource(typeof(GestesDesEnnemisTests), nameof(GestesDesEnnemisTests.TypesASquelette))] string type)
        {
            var sec = Object.Instantiate(BancDuHeros.ModelesLivres());
            try
            {
                sec.fonduDUnEnnemiVersUnGeste = 0;
                sec.fonduDUnEnnemiVersUneBoucle = 0;
                var releves = JouerTout(type, sec);
                var fautes = Fautes(releves);
                TestContext.Out.WriteLine(fautes.Count + " passages secs refusés sur " + releves.Count);
                Assert.That(fautes, Is.Not.Empty, "aucun passage sec n'est refusé : la marge du fondu ne sépare pas un fondu d'une coupure sèche");
                var noms = releves.Select(r => r.nom).ToList();
                Assert.That(fautes.All(f => noms.Any(n => f.StartsWith(n + " : "))), Is.True, "une faute ne nomme pas son passage :\n" + string.Join("\n", fautes));
            }
            finally
            {
                Object.DestroyImmediate(sec);
            }
        }

        // Le pillard de Meshy, porté par le type contact qui le portera : chaque passage, de sa course comme de ses autres
        // gestes, tient sous la marge livrée ; avec des fondus de 0 seconde, des passages sont refusés, chacun nommé.
        [Test]
        public void ChaquePassageDuPillardDeMeshyTientSousLaMargeDuFondu()
        {
            var releves = JouerTout(TYPE_DU_PILLARD_DE_MESHY, BancDuHeros.ModelesLivres(), NOM_DU_PILLARD_DE_MESHY);
            var fautes = Fautes(releves);
            Assert.That(fautes, Is.Empty, "des passages du pillard de Meshy sautent avec les fondus livrés :\n" + string.Join("\n", fautes));

            var sec = Object.Instantiate(BancDuHeros.ModelesLivres());
            try
            {
                sec.fonduDUnEnnemiVersUnGeste = 0;
                sec.fonduDUnEnnemiVersUneBoucle = 0;
                var secs = JouerTout(TYPE_DU_PILLARD_DE_MESHY, sec, NOM_DU_PILLARD_DE_MESHY);
                var fautesSeches = Fautes(secs);
                TestContext.Out.WriteLine(fautesSeches.Count + " passages secs du pillard de Meshy refusés sur " + secs.Count);
                Assert.That(fautesSeches, Is.Not.Empty, "aucun passage sec du pillard n'est refusé : la marge du fondu ne sépare pas un fondu d'une coupure sèche");
            }
            finally
            {
                Object.DestroyImmediate(sec);
            }
        }

        [Test]
        public void UneListeDePassagesVideEchoue()
        {
            Assert.That(Fautes(new List<(string, SautDePose.Mesure)>()), Has.Count.EqualTo(1));
            Assert.That(Fautes(null), Has.Count.EqualTo(1));
        }
    }
}
