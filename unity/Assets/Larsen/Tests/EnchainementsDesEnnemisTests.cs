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
    // des animations que le passage joue (`SautDePose.MesurerLePassage`), telles qu'il les joue : la marche, qui suit la
    // distance parcourue, se lit au pas où la vitesse d'approche du type la fait avancer. Avec des fondus de 0 seconde, des
    // passages sont refusés, chacun nommé ; une liste de passages vide est refusée.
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

        // La référence de chaque geste de chaque type : le plus grand écart entre deux images voisines de son animation, lue
        // à la cadence de la mesure.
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
                var instance = Object.Instantiate(duType.corps);
                try
                {
                    var animateur = instance.GetComponent<Animator>();
                    var parGeste = new Dictionary<string, float>();
                    foreach (var paire in duType.Animations())
                    {
                        bool boucle = CalageDesGestes.ENNEMI.Boucle(paire.Key);
                        var poses = ControleDesModeles.PosesDe(animateur, paire.Value, boucle, modeles.imagesParSecondeDeLaMesure);
                        parGeste[paire.Key] = SautDePose.PlusGrandEcartVoisin(poses);
                    }
                    // La marche suit la distance parcourue : à la vitesse d'approche du type, elle avance son animation de
                    // plus d'une image par image, et sa référence est l'écart de deux images voisines telle qu'elle se joue.
                    // Cette référence large ne vaut que pour une marche jouée bien au-delà de sa vitesse : une course livrée
                    // pour le type, jouée près de la sienne, se remesure, et la marge des fondus avec elle.
                    var r = TroisEnnemisTests.ReglageLivre(type);
                    try
                    {
                        var marche = duType.Animation(AnimationDeLEnnemi.MARCHE);
                        float cycle = duType.Calage.gestes[AnimationDeLEnnemi.MARCHE].cycle;
                        double vitesse = VitesseDeLaMarche(r.vitesseDApproche, cycle, marche.length);
                        float jouee = SautDePose.PlusGrandEcartVoisin(PosesEnBoucle(animateur, marche, vitesse / modeles.imagesParSecondeDeLaMesure));
                        TestContext.Out.WriteLine(type + " : la marche joue à " + vitesse.ToString("0.##", CultureInfo.InvariantCulture) + " fois sa vitesse à "
                            + r.vitesseDApproche.ToString(CultureInfo.InvariantCulture) + " m/s ; son écart voisin tel qu'elle se joue est de "
                            + jouee.ToString("0.##", CultureInfo.InvariantCulture) + "°");
                        parGeste[AnimationDeLEnnemi.MARCHE] = Mathf.Max(parGeste[AnimationDeLEnnemi.MARCHE], jouee);
                    }
                    finally
                    {
                        Object.DestroyImmediate(r);
                    }
                    references[type] = parGeste;
                    TestContext.Out.WriteLine(type + " : " + string.Join(", ", parGeste.Select(p => p.Key + " " + p.Value.ToString("0.##", CultureInfo.InvariantCulture) + "°")));
                }
                finally
                {
                    Object.DestroyImmediate(instance);
                }
            }
        }

        // La vitesse, en fois la sienne, à laquelle la marche (`duree` secondes pour `cycle` mètres) joue quand le corps avance
        // de `metresParSeconde` : la distance parcourue fait avancer son cycle.
        public static double VitesseDeLaMarche(float metresParSeconde, float cycle, float duree) =>
            cycle > 0 && duree > 0 ? metresParSeconde / cycle * duree : 0;

        // Les poses d'une boucle lue tous les `pas` secondes de son animation, sur un cycle entier et une image de plus.
        static List<Quaternion[]> PosesEnBoucle(Animator animateur, AnimationClip clip, double pas)
        {
            var poses = new List<Quaternion[]>();
            using (var lecteur = new LecteurDuModele(animateur, clip, true))
            {
                double duree = lecteur.Duree;
                int images = pas > 0 ? (int)Math.Ceiling(duree / pas) + 1 : 1;
                for (int k = 0; k <= images; k++)
                {
                    lecteur.Poser(duree > 0 ? (k * pas) % duree : 0);
                    poses.Add(SautDePose.LirePose(animateur));
                }
            }
            return poses;
        }

        // La vitesse de la marche que REGLES écrit pour chaque dossier nommé (« La marche joue à la vitesse du corps ») : le
        // pillard de Meshy à 14,9 fois, les deux corps d'essai à 1 fois. Un corps ou une vitesse d'approche qui change la fait
        // changer ici et dans REGLES.
        static readonly Dictionary<string, double> VITESSES_DE_LA_MARCHE_ECRITES = new Dictionary<string, double>
        {
            { "pillard", 14.9 }, { "archer-essai", 1 }, { "porte-bouclier-essai", 1 },
        };

        // La vitesse de la marche de chaque type, à sa vitesse d'approche, se lit sur son calage livré, et c'est celle que
        // REGLES écrit, au vingtième près : le pillard de Meshy la joue bien au-delà de sa vitesse, sans que la vitesse du
        // pillard change.
        [Test]
        public void LaVitesseDeLaMarcheSeLitSurLeCalage()
        {
            Assert.That(VitesseDeLaMarche(5.5f, 2.033f, 5.5f), Is.EqualTo(14.88).Within(0.01));
            Assert.That(VitesseDeLaMarche(3.5f, 3.5f, 1), Is.EqualTo(1).Within(1e-6));
            Assert.That(VitesseDeLaMarche(5.5f, 0, 1), Is.EqualTo(0));
            var corps = BancDeLEnnemi.CorpsLivres();
            foreach (var type in GestesDesEnnemisTests.TypesASquelette())
            {
                var duType = corps.Trouver(type);
                var r = TroisEnnemisTests.ReglageLivre(type);
                try
                {
                    double vitesse = VitesseDeLaMarche(r.vitesseDApproche, duType.Calage.gestes[AnimationDeLEnnemi.MARCHE].cycle, duType.Animation(AnimationDeLEnnemi.MARCHE).length);
                    Assert.That(vitesse, Is.GreaterThan(0), type + " : la vitesse de sa marche ne se lit pas");
                    Assert.That(VITESSES_DE_LA_MARCHE_ECRITES.TryGetValue(duType.nom, out double ecrite), Is.True, type + " (" + duType.nom + ") : REGLES n'écrit pas la vitesse de sa marche");
                    Assert.That(vitesse, Is.EqualTo(ecrite).Within(0.05), type + " (" + duType.nom + ") : sa marche joue à " + vitesse + " fois sa vitesse, REGLES écrit " + ecrite);
                    TestContext.Out.WriteLine(type + " : à " + r.vitesseDApproche.ToString(CultureInfo.InvariantCulture) + " m/s, la marche joue à " + vitesse.ToString("0.##", CultureInfo.InvariantCulture) + " fois sa vitesse");
                }
                finally
                {
                    Object.DestroyImmediate(r);
                }
            }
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
            float reference = joues.Max(g => references[banc.type][g]);
            return SautDePose.MesurerLePassage(poses, reference, banc.modeles.margeDuFonduDUnEnnemi);
        }

        // Chaque passage refusé, une faute par passage, commençant par son nom ; une liste vide est une faute : elle ne
        // prouverait rien.
        static List<string> Fautes(IList<(string nom, SautDePose.Mesure mesure)> releves)
        {
            if (releves == null || releves.Count == 0) return new List<string> { "aucun passage joué : le contrôle ne prouve rien" };
            return releves.SelectMany(r => r.mesure.fautes.Select(f => r.nom + " : " + f)).ToList();
        }

        static List<(string nom, SautDePose.Mesure mesure)> JouerTout(string type, ReglagesDesModeles modeles)
        {
            var releves = new List<(string nom, SautDePose.Mesure mesure)>();
            using (var banc = new BancDeLEnnemi(type, true, modeles))
            {
                foreach (var p in Passages(banc.reglages))
                    releves.Add((type + ", " + p.nom, Jouer(banc, p)));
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

        [Test]
        public void UneListeDePassagesVideEchoue()
        {
            Assert.That(Fautes(new List<(string, SautDePose.Mesure)>()), Has.Count.EqualTo(1));
            Assert.That(Fautes(null), Has.Count.EqualTo(1));
        }
    }
}
