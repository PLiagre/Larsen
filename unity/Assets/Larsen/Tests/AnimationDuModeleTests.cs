using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Garde le lecteur d'un modèle et le saut de pose de ses boucles, sur le témoin et sa marche :
    //   - à deux instants, des os ont tourné ; une suite de poses toutes égales est refusée ;
    //   - le même instant donne la même pose, que le lecteur y arrive par des pas de 1/30, 1/60 ou 1/144 s ; une boucle se
    //     lit modulo sa durée ; le lecteur ne lit aucune horloge (son texte ne nomme ni le temps des images, ni l'horloge
    //     du système, ni celle de l'audio) ;
    //   - le saut de la boucle tient sous sa marge, et la même boucle coupée à 60 % de sa durée est vue ;
    //   - les tableaux « Le saut de pose » et « Le héros sur son squelette » de docs/REGLES.md sont égaux à
    //     `ReglagesDesModeles.asset` ; un fondu nul, une marge du fondu sous 1 sont dits ;
    //   - le tableau de l'éclaircissement des corps des ennemis est égal à l'asset, ligne par ligne ; une part négative, une
    //     part au-dessus de son plafond, un plafond hors de ]0 ; 1] et un ton de la famille du danger sont dits ;
    //   - les réglages livrés sont valides et nomment le dossier du héros.
    // Et sur les neuf gestes du corps d'essai (`Modeles/heros-essai/`) :
    //   - chaque geste donne deux poses différentes à deux instants ; une animation immobile qui ne boucle pas est refusée ;
    //   - `repos` et `course` bouclent sous leur marge, et chacune coupée à 60 % est vue ;
    //   - pour chaque coup, la pose au début du coup n'est pas celle du début de l'animation ;
    //   - chaque geste se joue comme il est écrit : la chute finit au sol, le tour de la spéciale fait un tour entier.
    // Le tableau « Les gestes d'un héros » de docs/REGLES.md, lui, est égal au calage du héros que les réglages nomment :
    // colonnes « depuis » (l'instant d'où part l'élan) et « portion » (la part du clip que joue un geste d'un seul tenant)
    // comprises ; une case changée ou une ligne retirée est vue, nommée.
    public class AnimationDuModeleTests
    {
        public const string CHEMIN_DES_REGLAGES = "Assets/Larsen/Modeles/ReglagesDesModeles.asset";
        const string CHEMIN_DU_LECTEUR = "Assets/Larsen/Modeles/LecteurDuModele.cs";
        const string TITRE_DE_LA_SECTION = "## Les modèles";
        const string TITRE_DU_SAUT = "### Le saut de pose";
        const string TITRE_DES_GESTES = "### Les gestes d'un héros";
        const string TITRE_DU_SQUELETTE = "### Le héros sur son squelette";
        const string TITRE_DES_ENNEMIS = "### Les ennemis sur leur squelette";
        // La case du tableau des gestes où le calage ne dit rien.
        const string VIDE_DU_TABLEAU = "—";

        // L'écart, en degrés, au-delà duquel un os a tourné entre deux instants.
        const float ECART_VISIBLE_DEG = 5f;
        // L'écart toléré entre deux poses du même instant, par composante de quaternion.
        const float MEME_POSE = 1e-4f;
        // L'instant où les trois cadences se retrouvent : un nombre entier d'images à 30, 60 et 144 images par seconde.
        const double INSTANT_COMMUN_S = 0.5;
        static readonly int[] CADENCES = { 30, 60, 144 };
        // La part de la boucle que garde une boucle tronquée.
        const double PART_TRONQUEE = 0.6;

        GameObject corps;
        LecteurDuModele lecteur;

        static ReglagesDesModeles ReglagesLivres()
        {
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDesModeles>(CHEMIN_DES_REGLAGES);
            Assert.That(reglages, Is.Not.Null, "les réglages des modèles ne sont pas à " + CHEMIN_DES_REGLAGES);
            return reglages;
        }

        // Les chiffres de l'asset, un par champ entier ou réel, trois par vecteur (écrit « (x ; y ; z) » au tableau, comme une
        // couleur opaque), dans le type de `ChampsDeLAmbiance`. Un champ texte, et la
        // liste des dossiers des ennemis (des paires de textes), sont laissés de côté (ce sont des noms de dossier, pas des
        // lignes du tableau) ; tout autre type lève une exception qui nomme le champ : un nouveau champ chiffré ne reste
        // jamais sans ligne au tableau.
        static List<(string champ, float[] valeur, float alpha)> ChampsChiffres(ReglagesDesModeles reglages)
        {
            var champs = new List<(string champ, float[] valeur, float alpha)>();
            foreach (var f in reglages.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (f.FieldType == typeof(string) || f.FieldType == typeof(List<ReglagesDesModeles.DossierDUnType>)) continue;
                if (f.FieldType == typeof(Vector3))
                {
                    var v = (Vector3)f.GetValue(reglages);
                    champs.Add((f.Name, new[] { v.x, v.y, v.z }, 1f));
                    continue;
                }
                if (f.FieldType != typeof(int) && f.FieldType != typeof(float))
                    throw new NotSupportedException("le champ « " + f.Name + " » de type " + f.FieldType.Name + " n'est ni un texte ni un chiffre");
                champs.Add((f.Name, new[] { Convert.ToSingle(f.GetValue(reglages)) }, 1f));
            }
            return champs;
        }

        public static AnimationClip MarcheDuTemoin()
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath(ModelesTests.MARCHE_DU_TEMOIN).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            Assert.That(clip, Is.Not.Null, "la marche du témoin n'a pas d'animation");
            return clip;
        }

        [SetUp]
        public void PoserLeTemoin()
        {
            var modele = AssetDatabase.LoadAssetAtPath<GameObject>(ModelesTests.CORPS_DU_TEMOIN);
            Assert.That(modele, Is.Not.Null, ModelesTests.CORPS_DU_TEMOIN + " ne se charge pas");
            corps = Object.Instantiate(modele);
            var animateur = corps.GetComponent<Animator>();
            Assert.That(animateur, Is.Not.Null, "le corps du témoin n'a pas d'Animator");
            lecteur = new LecteurDuModele(animateur, MarcheDuTemoin(), true);
        }

        [TearDown]
        public void RetirerLeTemoin()
        {
            lecteur?.Dispose();
            if (corps != null) Object.DestroyImmediate(corps);
        }

        Quaternion[] PoseA(double instant)
        {
            lecteur.Poser(instant);
            return SautDePose.LirePose(corps.GetComponent<Animator>());
        }

        static float PlusGrandEcartDeComposante(Quaternion[] a, Quaternion[] b)
        {
            Assert.That(a.Length, Is.EqualTo(b.Length));
            float plus = 0;
            for (int i = 0; i < a.Length; i++)
            {
                // q et -q sont la même rotation.
                float signe = Quaternion.Dot(a[i], b[i]) < 0 ? -1 : 1;
                for (int k = 0; k < 4; k++) plus = Mathf.Max(plus, Mathf.Abs(a[i][k] - signe * b[i][k]));
            }
            return plus;
        }

        // Les poses de l'animation lue à `cadence` images par seconde, de son début jusqu'avant `fin`.
        List<Quaternion[]> PosesJusquA(double fin, int cadence)
        {
            var poses = new List<Quaternion[]>();
            for (int k = 0; k / (double)cadence < fin - 1e-9; k++)
                poses.Add(PoseA(k / (double)cadence));
            return poses;
        }

        [Test]
        public void ADeuxInstantsDesOsOntTourne()
        {
            var debut = PoseA(0);
            var quart = PoseA(lecteur.Duree / 4);
            Assert.That(debut, Is.Not.Empty, "aucun os humain lu sur le témoin");
            float ecart = SautDePose.Ecart(debut, quart);
            Assert.That(ecart, Is.GreaterThan(ECART_VISIBLE_DEG), "entre le début et le quart de la marche, aucun os n'a tourné de plus de " + ECART_VISIBLE_DEG + "° (" + ecart + "°)");
        }

        [Test]
        public void UneSuiteImmobileOuVideEstRefusee()
        {
            var pose = PoseA(0);
            var immobile = SautDePose.Mesurer(new List<Quaternion[]> { pose, pose, pose }, ReglagesLivres().margeDuSautDePose);
            Assert.That(immobile.fautes, Has.Count.EqualTo(1).And.Some.Contains("immobile"), string.Join("\n", immobile.fautes));
            Assert.That(SautDePose.Mesurer(new List<Quaternion[]>(), 1.5f).fautes, Has.Count.EqualTo(1));
            Assert.That(SautDePose.Mesurer(new List<Quaternion[]> { pose }, 1.5f).fautes, Has.Count.EqualTo(1));
            Assert.That(SautDePose.Mesurer(new List<Quaternion[]> { new Quaternion[0], new Quaternion[0] }, 1.5f).fautes, Is.Not.Empty, "des poses sans os passent");
        }

        [Test]
        public void LeMemeInstantDonneLaMemePoseATouteCadence()
        {
            var poses = new List<Quaternion[]>();
            foreach (int cadence in CADENCES)
            {
                int images = (int)Math.Round(INSTANT_COMMUN_S * cadence);
                Assert.That(images / (double)cadence, Is.EqualTo(INSTANT_COMMUN_S).Within(1e-12), "l'instant commun n'est pas un nombre entier d'images à " + cadence);
                // Le lecteur repart de zéro et avance image par image jusqu'à l'instant commun.
                PoseA(0);
                Quaternion[] pose = null;
                for (int k = 1; k <= images; k++) pose = PoseA(k / (double)cadence);
                poses.Add(pose);
            }
            for (int i = 1; i < poses.Count; i++)
                Assert.That(PlusGrandEcartDeComposante(poses[0], poses[i]), Is.LessThanOrEqualTo(MEME_POSE), "à " + CADENCES[i] + " images par seconde, la pose diffère de celle à " + CADENCES[0]);

            // Le contrôle voit une image d'écart : sans quoi il ne prouverait rien.
            Assert.That(PlusGrandEcartDeComposante(PoseA(INSTANT_COMMUN_S), PoseA(INSTANT_COMMUN_S + 1.0 / 60)), Is.GreaterThan(MEME_POSE));
        }

        [Test]
        public void UneBoucleSeLitModuloSaDuree()
        {
            double duree = lecteur.Duree;
            Assert.That(duree, Is.GreaterThan(0));
            var quart = PoseA(duree / 4);
            Assert.That(PlusGrandEcartDeComposante(quart, PoseA(duree + duree / 4)), Is.LessThanOrEqualTo(MEME_POSE), "un tour plus tard");
            Assert.That(PlusGrandEcartDeComposante(quart, PoseA(3 * duree + duree / 4)), Is.LessThanOrEqualTo(MEME_POSE), "trois tours plus tard");
            Assert.That(PlusGrandEcartDeComposante(quart, PoseA(duree / 4 - duree)), Is.LessThanOrEqualTo(MEME_POSE), "un tour plus tôt");
        }

        [Test]
        public void UneAnimationQuiNeBouclePasSArreteASesBouts()
        {
            using (var simple = new LecteurDuModele(corps.GetComponent<Animator>(), MarcheDuTemoin(), false))
            {
                simple.Poser(simple.Duree * 0.9);
                var presqueFin = SautDePose.LirePose(corps.GetComponent<Animator>());
                simple.Poser(simple.Duree);
                var fin = SautDePose.LirePose(corps.GetComponent<Animator>());
                simple.Poser(simple.Duree * 3.5);
                Assert.That(PlusGrandEcartDeComposante(fin, SautDePose.LirePose(corps.GetComponent<Animator>())), Is.LessThanOrEqualTo(MEME_POSE), "après sa fin, l'animation repart");
                Assert.That(SautDePose.Ecart(presqueFin, fin), Is.GreaterThan(0), "la fin et le presque-fin sont la même pose : l'essai ne prouve rien");
                simple.Poser(-1);
                var avant = SautDePose.LirePose(corps.GetComponent<Animator>());
                simple.Poser(0);
                Assert.That(PlusGrandEcartDeComposante(avant, SautDePose.LirePose(corps.GetComponent<Animator>())), Is.LessThanOrEqualTo(MEME_POSE), "avant son début, l'animation n'est pas à sa première image");
            }
        }

        [Test]
        public void UnLecteurDetruitNePosePlus()
        {
            lecteur.Dispose();
            Assert.Throws<ObjectDisposedException>(() => lecteur.Poser(0));
            lecteur.Dispose();
            lecteur = null;
        }

        [Test]
        public void LeLecteurNeLitAucuneHorloge()
        {
            string chemin = Path.Combine(Application.dataPath, "..", CHEMIN_DU_LECTEUR);
            Assert.That(File.Exists(chemin), Is.True, CHEMIN_DU_LECTEUR + " est introuvable");
            // Le code seul : les commentaires peuvent nommer ce que le lecteur ne lit pas.
            string code = string.Join("\n", File.ReadAllLines(chemin).Select(l => Regex.Replace(l, "//.*$", "")));
            foreach (var horloge in new[] { "Time.", "DateTime", "Stopwatch", "dspTime", "realtimeSinceStartup", "timeAsDouble", "Environment.TickCount" })
                Assert.That(code, Does.Not.Contain(horloge), "le lecteur lit une horloge : « " + horloge + " »");
            Assert.That(code, Does.Contain("Poser(double instant)"), "le lecteur n'a plus de Poser(double instant) : le contrôle ne lit pas le bon texte");
        }

        [Test]
        public void LeSautDeLaBoucleDuTemoinTientSousSaMarge()
        {
            var reglages = ReglagesLivres();
            var poses = PosesJusquA(lecteur.Duree, reglages.imagesParSecondeDeLaMesure);
            var mesure = SautDePose.Mesurer(poses, reglages.margeDuSautDePose);
            TestContext.Out.WriteLine("la marche du témoin : " + poses.Count + " images, saut " + mesure.saut + "°, référence " + mesure.reference + "°, marge " + reglages.margeDuSautDePose);
            Assert.That(mesure.reference, Is.GreaterThan(0), "la marche du témoin est immobile");
            Assert.That(mesure.fautes, Is.Empty, string.Join("\n", mesure.fautes) + " (" + poses.Count + " images)");
        }

        [Test]
        public void UneBoucleTronqueeEstVue()
        {
            var reglages = ReglagesLivres();
            var poses = PosesJusquA(lecteur.Duree * PART_TRONQUEE, reglages.imagesParSecondeDeLaMesure);
            var mesure = SautDePose.Mesurer(poses, reglages.margeDuSautDePose);
            Assert.That(mesure.fautes, Has.Count.EqualTo(1), "la marche coupée à " + PART_TRONQUEE * 100 + " % passe : saut " + mesure.saut + "°, référence " + mesure.reference + "°");
            Assert.That(mesure.fautes[0], Does.StartWith("le saut"));
        }

        [Test]
        public void LesChiffresLivresSontValides()
        {
            var fautes = ReglagesLivres().Fautes();
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            Assert.That(ReglagesLivres().heros, Is.EqualTo(ModelesTests.HEROS_LIVRE));
            var faux = Object.Instantiate(ReglagesLivres());
            try
            {
                faux.margeDuSautDePose = 0.9f;
                faux.imagesParSecondeDeLaMesure = 0;
                faux.heros = "  ";
                Assert.That(faux.Fautes(), Has.Count.EqualTo(3), string.Join("\n", faux.Fautes()));
                Assert.That(faux.Fautes(), Has.Some.StartsWith("heros :"));
            }
            finally
            {
                Object.DestroyImmediate(faux);
            }
        }

        // ---- Les gestes du corps d'essai ----

        // Le bassin, couché, ne dépasse pas cette hauteur à la fin de la chute ; debout, il est à 0,95 m.
        const float BASSIN_COUCHE_M = 0.3f;
        // Pendant le coup de la spéciale, le bassin tourne au moins de cet angle autour de la verticale.
        const float TOUR_DE_LA_SPECIALE_DEG = 300f;

        static IEnumerable<string> GestesDuHeros() => CalageDesGestes.GESTES_DU_HEROS;

        // Le corps d'essai posé dans la scène, son animateur et le lecteur du geste `geste`, passés à `essai`, puis retirés.
        static void AvecLeCorpsDEssai(string geste, Action<Animator, LecteurDuModele> essai)
        {
            var modele = AssetDatabase.LoadAssetAtPath<GameObject>(ModelesTests.CORPS_D_ESSAI);
            Assert.That(modele, Is.Not.Null, ModelesTests.CORPS_D_ESSAI + " ne se charge pas");
            var clip = ControleDesModeles.AnimationDe(ModelesTests.GesteDEssai(geste));
            Assert.That(clip, Is.Not.Null, ModelesTests.GesteDEssai(geste) + " n'a pas d'animation");
            var heros = Object.Instantiate(modele);
            try
            {
                var animateur = heros.GetComponent<Animator>();
                Assert.That(animateur, Is.Not.Null, "le corps d'essai n'a pas d'Animator");
                using (var lecteurDuGeste = new LecteurDuModele(animateur, clip, CalageDesGestes.GESTES_EN_BOUCLE.Contains(geste)))
                    essai(animateur, lecteurDuGeste);
            }
            finally
            {
                Object.DestroyImmediate(heros);
            }
        }

        static Quaternion[] PoseDuHeros(Animator animateur, LecteurDuModele lecteurDuGeste, double instant)
        {
            lecteurDuGeste.Poser(instant);
            return SautDePose.LirePose(animateur);
        }

        static CalageDesGestes.CalageDUnGeste CalageDe(string geste) => CalageDesGestes.LireLeCalage(ModelesTests.TexteDuCalage()).gestes[geste];

        [TestCaseSource(nameof(GestesDuHeros))]
        public void ChaqueGesteDuCorpsDEssaiDonneDeuxPosesADeuxInstants(string geste)
        {
            AvecLeCorpsDEssai(geste, (animateur, l) =>
            {
                var debut = PoseDuHeros(animateur, l, 0);
                Assert.That(debut, Is.Not.Empty, "aucun os humain lu sur le corps d'essai");
                float ecart = SautDePose.Ecart(debut, PoseDuHeros(animateur, l, l.Duree / 4));
                Assert.That(ecart, Is.GreaterThan(ECART_VISIBLE_DEG), "« " + geste + " » : entre le début et le quart, aucun os n'a tourné de plus de " + ECART_VISIBLE_DEG + "° (" + ecart + "°)");
            });
        }

        [TestCase("repos")]
        [TestCase("course")]
        public void LaBoucleDuCorpsDEssaiTientSousSaMargeEtCoupeeEstVue(string geste)
        {
            var reglages = ReglagesLivres();
            AvecLeCorpsDEssai(geste, (animateur, l) =>
            {
                var poses = ControleDesModeles.PosesDe(animateur, l.Clip, true, reglages.imagesParSecondeDeLaMesure);
                var mesure = SautDePose.Mesurer(poses, reglages.margeDuSautDePose);
                TestContext.Out.WriteLine("« " + geste + " » : " + poses.Count + " images, saut " + mesure.saut + "°, référence " + mesure.reference + "°");
                Assert.That(mesure.reference, Is.GreaterThan(0), "« " + geste + " » est immobile");
                Assert.That(mesure.fautes, Is.Empty, string.Join("\n", mesure.fautes));

                var tronquee = new List<Quaternion[]>();
                for (int k = 0; k / (double)reglages.imagesParSecondeDeLaMesure < l.Duree * PART_TRONQUEE - 1e-9; k++)
                    tronquee.Add(PoseDuHeros(animateur, l, k / (double)reglages.imagesParSecondeDeLaMesure));
                var coupee = SautDePose.Mesurer(tronquee, reglages.margeDuSautDePose);
                Assert.That(coupee.fautes, Has.Count.EqualTo(1), "« " + geste + " » coupée à " + PART_TRONQUEE * 100 + " % passe : saut " + coupee.saut + "°, référence " + coupee.reference + "°");
                Assert.That(coupee.fautes[0], Does.StartWith("le saut"));
            });
        }

        [TestCase("attaque")]
        [TestCase("speciale")]
        [TestCase("ultime")]
        public void LaPoseAuDebutDuCoupNEstPasCelleDuDebutDeLAnimation(string geste)
        {
            var calage = CalageDe(geste);
            Assert.That(calage.repere, Is.EqualTo(CalageDesGestes.COUP), "« " + geste + " » n'a pas de coup au calage");
            AvecLeCorpsDEssai(geste, (animateur, l) =>
            {
                float ecart = SautDePose.Ecart(PoseDuHeros(animateur, l, 0), PoseDuHeros(animateur, l, calage.debut));
                Assert.That(ecart, Is.GreaterThan(ECART_VISIBLE_DEG), "« " + geste + " » : au début du coup (" + calage.debut + " s), la pose est celle de l'instant 0 (" + ecart + "°)");
            });
        }

        [Test]
        public void UneAnimationImmobileQuiNeBouclePasEstRefusee()
        {
            var pose = PoseA(0);
            var immobile = SautDePose.MesurerLeMouvement(new List<Quaternion[]> { pose, pose, pose });
            Assert.That(immobile.fautes, Has.Count.EqualTo(1).And.Some.Contains("immobile"), string.Join("\n", immobile.fautes));
            Assert.That(SautDePose.MesurerLeMouvement(new List<Quaternion[]> { pose }).fautes, Has.Count.EqualTo(1));

            // Un geste qui ne fait que tenir la place du corps pendant 0,4 s : aucun os ne tourne.
            var fige = new AnimationClip { name = "fige" };
            fige.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Constant(0f, 0.4f, 0f));
            try
            {
                var modele = AssetDatabase.LoadAssetAtPath<GameObject>(ModelesTests.CORPS_D_ESSAI);
                var fautes = ControleDesModeles.FautesDuMouvement(modele, new Dictionary<string, AnimationClip> { { "attaque", fige } }, ReglagesLivres());
                Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
                Assert.That(fautes[0], Does.StartWith("« attaque » :").And.Contains("immobile"));

                var vraie = ControleDesModeles.AnimationDe(ModelesTests.GesteDEssai("attaque"));
                Assert.That(ControleDesModeles.FautesDuMouvement(modele, new Dictionary<string, AnimationClip> { { "attaque", vraie } }, ReglagesLivres()), Is.Empty, "la vraie attaque est refusée");
            }
            finally
            {
                Object.DestroyImmediate(fige);
            }
        }

        [Test]
        public void LaChuteDuCorpsDEssaiFinitAuSol()
        {
            AvecLeCorpsDEssai("chute", (animateur, l) =>
            {
                var bassin = animateur.GetBoneTransform(HumanBodyBones.Hips);
                l.Poser(0);
                float debout = bassin.position.y;
                l.Poser(l.Duree);
                float couche = bassin.position.y;
                Assert.That(debout, Is.GreaterThan(0.8f), "au début de la chute, le corps d'essai n'est pas debout (bassin à " + debout + " m)");
                Assert.That(couche, Is.LessThan(BASSIN_COUCHE_M), "à la fin de la chute, le bassin est à " + couche + " m : le corps flotte, sa hauteur n'est pas jouée");
            });
        }

        [Test]
        public void LeTourDeLaSpecialeFaitUnTourEntier()
        {
            var calage = CalageDe("speciale");
            int cadence = ReglagesLivres().imagesParSecondeDeLaMesure;
            AvecLeCorpsDEssai("speciale", (animateur, l) =>
            {
                var bassin = animateur.GetBoneTransform(HumanBodyBones.Hips);
                Vector3 Regard(double instant)
                {
                    l.Poser(instant);
                    return Vector3.ProjectOnPlane(bassin.forward, Vector3.up);
                }
                float tour = 0;
                var avant = Regard(calage.debut);
                for (int k = 1; calage.debut + k / (double)cadence <= calage.fin + 1e-9; k++)
                {
                    var apres = Regard(calage.debut + k / (double)cadence);
                    tour += Vector3.SignedAngle(avant, apres, Vector3.up);
                    avant = apres;
                }
                Assert.That(Mathf.Abs(tour), Is.GreaterThanOrEqualTo(TOUR_DE_LA_SPECIALE_DEG), "pendant le coup de la spéciale, le bassin ne tourne que de " + tour + "° : son orientation n'est pas jouée");
            });
        }

        static string TexteDuSaut()
        {
            string chemin = Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DE_LA_SECTION);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DE_LA_SECTION + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, TITRE_DU_SAUT);
            Assert.That(sousSection, Is.Not.Null, "la section « " + TITRE_DE_LA_SECTION + " » n'a pas de sous-section « " + TITRE_DU_SAUT + " »");
            return sousSection;
        }

        static string TexteDuSquelette()
        {
            string chemin = Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DE_LA_SECTION);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DE_LA_SECTION + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, TITRE_DU_SQUELETTE);
            Assert.That(sousSection, Is.Not.Null, "la section « " + TITRE_DE_LA_SECTION + " » n'a pas de sous-section « " + TITRE_DU_SQUELETTE + " »");
            return sousSection;
        }

        // Le texte de la sous-section « Les ennemis sur leur squelette » de « Les modèles ».
        static string TexteDesEnnemis()
        {
            string chemin = Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DE_LA_SECTION);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DE_LA_SECTION + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, TITRE_DES_ENNEMIS);
            Assert.That(sousSection, Is.Not.Null, "la section « " + TITRE_DE_LA_SECTION + " » n'a pas de sous-section « " + TITRE_DES_ENNEMIS + " »");
            return sousSection;
        }

        // Les lignes des tableaux des réglages des modèles, « Le saut de pose », « Le héros sur son squelette » puis « Les
        // ennemis sur leur squelette » ; un champ écrit dans deux tableaux est refusé.
        static Dictionary<string, string> TableauxDesReglages(string saut, string squelette, string ennemis)
        {
            var tableau = new Dictionary<string, string>(ReglesDuHerosTests.Tableau(saut));
            foreach (var texte in new[] { squelette, ennemis })
                foreach (var ligne in ReglesDuHerosTests.Tableau(texte))
                {
                    if (tableau.ContainsKey(ligne.Key)) throw new FormatException("le champ `" + ligne.Key + "` est écrit dans deux tableaux");
                    tableau.Add(ligne.Key, ligne.Value);
                }
            return tableau;
        }

        // Chaque champ chiffré de `ReglagesDesModeles.asset` a sa ligne dans l'un des deux tableaux, avec sa valeur ; une case
        // changée dans l'un ou l'autre est vue.
        [Test]
        public void LeTableauDuSautDePoseEstEgalALAsset()
        {
            string saut = TexteDuSaut();
            string squelette = TexteDuSquelette();
            string ennemis = TexteDesEnnemis();
            Assert.That(ReglesDuHerosTests.Tableau(saut), Is.Not.Empty, "aucune ligne de tableau dans « Le saut de pose » : le contrôle ne prouve rien");
            Assert.That(ReglesDuHerosTests.Tableau(squelette), Is.Not.Empty, "aucune ligne de tableau dans « Le héros sur son squelette » : le contrôle ne prouve rien");
            Assert.That(ReglesDuHerosTests.Tableau(ennemis), Is.Not.Empty, "aucune ligne de tableau dans « Les ennemis sur leur squelette » : le contrôle ne prouve rien");
            var champs = ChampsChiffres(ReglagesLivres());
            Assert.That(champs.Select(c => c.champ), Is.EquivalentTo(new[] { "margeDuSautDePose", "imagesParSecondeDeLaMesure", "fonduVersUnGeste", "fonduVersLeRepos", "margeDuFondu", "reductionDuFondu", "fonduDUnEnnemiVersUnGeste", "fonduDUnEnnemiVersUneBoucle", "margeDuFonduDUnEnnemi",
                "vitesseMaximaleDeLElan", "vitesseMaximaleDeLAnnonce", "vitesseMaximaleDUnGeste", "dureeDuCoupRecu", "dureeDuCoupRecuDUnEnnemi", "dureeMaximaleDuCoupRecu", "longueurDeLArme", "longueurMaximaleDeLArme", "priseDeLArme", "angleDeLArme", "partMaximaleDEclaircissement" }));
            var fautes = ReglesDeLAmbianceTests.Fautes(TableauxDesReglages(saut, squelette, ennemis), champs);
            Assert.That(fautes, Is.Empty, "les tableaux de docs/REGLES.md disent autre chose que l'asset :\n" + string.Join("\n", fautes));

            string Changer(string texte, string champ, string ligne) =>
                string.Join("\n", texte.Split('\n').Select(l => l.StartsWith("|") && l.Contains("`" + champ + "`") ? ligne : l));

            string autreSaut = Changer(saut, "margeDuSautDePose", "| marge | `margeDuSautDePose` | 2 |");
            Assert.That(autreSaut, Is.Not.EqualTo(saut), "le texte n'a pas changé : l'essai ne prouve rien");
            var fautesDuSaut = ReglesDeLAmbianceTests.Fautes(TableauxDesReglages(autreSaut, squelette, ennemis), champs);
            Assert.That(fautesDuSaut, Has.Count.EqualTo(1), string.Join("\n", fautesDuSaut));
            Assert.That(fautesDuSaut[0], Does.StartWith("margeDuSautDePose :"));

            string autreSquelette = Changer(squelette, "fonduVersUnGeste", "| fondu vers un geste | `fonduVersUnGeste` | 0,05 s |");
            Assert.That(autreSquelette, Is.Not.EqualTo(squelette), "le texte n'a pas changé : l'essai ne prouve rien");
            var fautesDuSquelette = ReglesDeLAmbianceTests.Fautes(TableauxDesReglages(saut, autreSquelette, ennemis), champs);
            Assert.That(fautesDuSquelette, Has.Count.EqualTo(1), string.Join("\n", fautesDuSquelette));
            Assert.That(fautesDuSquelette[0], Does.StartWith("fonduVersUnGeste :"));

            string sansMarge = string.Join("\n", squelette.Split('\n').Where(l => !(l.StartsWith("|") && l.Contains("`margeDuFondu`"))));
            var fautesSansMarge = ReglesDeLAmbianceTests.Fautes(TableauxDesReglages(saut, sansMarge, ennemis), champs);
            Assert.That(fautesSansMarge, Has.Count.EqualTo(1), string.Join("\n", fautesSansMarge));
            Assert.That(fautesSansMarge[0], Does.StartWith("margeDuFondu :"));

            string autreVitesse = Changer(squelette, "vitesseMaximaleDeLElan", "| vitesse maximale de l'élan | `vitesseMaximaleDeLElan` | 3 fois sa vitesse |");
            Assert.That(autreVitesse, Is.Not.EqualTo(squelette), "le texte n'a pas changé : l'essai ne prouve rien");
            var fautesDeLaVitesse = ReglesDeLAmbianceTests.Fautes(TableauxDesReglages(saut, autreVitesse, ennemis), champs);
            Assert.That(fautesDeLaVitesse, Has.Count.EqualTo(1), string.Join("\n", fautesDeLaVitesse));
            Assert.That(fautesDeLaVitesse[0], Does.StartWith("vitesseMaximaleDeLElan :"));

            var prise = ReglagesLivres().priseDeLArme;
            string autrePrise = Changer(squelette, "priseDeLArme", "| prise | `priseDeLArme` | (" + (prise.x + 0.1f).ToString(CultureInfo.InvariantCulture).Replace('.', ',') + " ; "
                + prise.y.ToString(CultureInfo.InvariantCulture).Replace('.', ',') + " ; " + prise.z.ToString(CultureInfo.InvariantCulture).Replace('.', ',') + ") |");
            Assert.That(autrePrise, Is.Not.EqualTo(squelette), "le texte n'a pas changé : l'essai ne prouve rien");
            var fautesDeLaPrise = ReglesDeLAmbianceTests.Fautes(TableauxDesReglages(saut, autrePrise, ennemis), champs);
            Assert.That(fautesDeLaPrise, Has.Count.EqualTo(1), string.Join("\n", fautesDeLaPrise));
            Assert.That(fautesDeLaPrise[0], Does.StartWith("priseDeLArme :"));

            string autresEnnemis = Changer(ennemis, "fonduDUnEnnemiVersUneBoucle", "| fondu d'un ennemi vers une boucle | `fonduDUnEnnemiVersUneBoucle` | 0,3 s |");
            Assert.That(autresEnnemis, Is.Not.EqualTo(ennemis), "le texte n'a pas changé : l'essai ne prouve rien");
            var fautesDesEnnemis = ReglesDeLAmbianceTests.Fautes(TableauxDesReglages(saut, squelette, autresEnnemis), champs);
            Assert.That(fautesDesEnnemis, Has.Count.EqualTo(1), string.Join("\n", fautesDesEnnemis));
            Assert.That(fautesDesEnnemis[0], Does.StartWith("fonduDUnEnnemiVersUneBoucle :"));

            string autreAnnonce = Changer(ennemis, "vitesseMaximaleDeLAnnonce", "| vitesse maximale de l'annonce | `vitesseMaximaleDeLAnnonce` | 3 fois sa vitesse |");
            Assert.That(autreAnnonce, Is.Not.EqualTo(ennemis), "le texte n'a pas changé : l'essai ne prouve rien");
            var fautesDeLAnnonce = ReglesDeLAmbianceTests.Fautes(TableauxDesReglages(saut, squelette, autreAnnonce), champs);
            Assert.That(fautesDeLAnnonce, Has.Count.EqualTo(1), string.Join("\n", fautesDeLAnnonce));
            Assert.That(fautesDeLAnnonce[0], Does.StartWith("vitesseMaximaleDeLAnnonce :"));

            string autrePlafond = Changer(ennemis, "partMaximaleDEclaircissement", "| plafond de l'éclaircissement | `partMaximaleDEclaircissement` | 0,5 |");
            Assert.That(autrePlafond, Is.Not.EqualTo(ennemis), "le texte n'a pas changé : l'essai ne prouve rien");
            var fautesDuPlafond = ReglesDeLAmbianceTests.Fautes(TableauxDesReglages(saut, squelette, autrePlafond), champs);
            Assert.That(fautesDuPlafond, Has.Count.EqualTo(1), string.Join("\n", fautesDuPlafond));
            Assert.That(fautesDuPlafond[0], Does.StartWith("partMaximaleDEclaircissement :"));
        }

        // ---- L'éclaircissement des corps des ennemis ----

        // Le tableau de l'éclaircissement de « Les ennemis sur leur squelette » : chaque ligne dont la première colonne est un
        // type entre backticks donne `<type>.partDEclaircissement` (troisième colonne) et `<type>.tonDEclaircissement`
        // (quatrième). Un type écrit deux fois est refusé.
        static Dictionary<string, string> TableauDeLEclaircissement(string texte)
        {
            var tableau = new Dictionary<string, string>();
            foreach (var ligne in texte.Split('\n'))
            {
                string brute = ligne.Trim();
                if (!brute.StartsWith("|")) continue;
                var colonnes = brute.Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                if (colonnes.Length < 4) continue;
                string type = colonnes[0];
                if (type.Length < 3 || !type.StartsWith("`") || !type.EndsWith("`")) continue;
                type = type.Substring(1, type.Length - 2);
                if (tableau.ContainsKey(type + ".partDEclaircissement")) throw new FormatException("le type `" + type + "` est écrit deux fois dans le tableau de l'éclaircissement");
                tableau.Add(type + ".partDEclaircissement", colonnes[2]);
                tableau.Add(type + ".tonDEclaircissement", colonnes[3]);
            }
            return tableau;
        }

        // L'éclaircissement de chaque type de l'asset, sous les noms du tableau : sa part, et son ton (trois composantes et
        // son alpha).
        static List<(string champ, float[] valeur, float alpha)> ChampsDeLEclaircissement(ReglagesDesModeles reglages) =>
            reglages.ennemis.Where(e => e != null).SelectMany(e => new[]
            {
                (e.type + ".partDEclaircissement", new[] { e.partDEclaircissement }, 1f),
                (e.type + ".tonDEclaircissement", new[] { e.tonDEclaircissement.r, e.tonDEclaircissement.g, e.tonDEclaircissement.b }, e.tonDEclaircissement.a),
            }).ToList();

        // Le tableau de l'éclaircissement est égal à l'asset, ligne par ligne : une part ou un ton changé, une ligne retirée
        // sont vus et nommés.
        [Test]
        public void LeTableauDeLEclaircissementEstEgalALAsset()
        {
            var reglages = ReglagesLivres();
            string ennemis = TexteDesEnnemis();
            var tableau = TableauDeLEclaircissement(ennemis);
            Assert.That(tableau, Is.Not.Empty, "aucune ligne au tableau de l'éclaircissement : le contrôle ne prouve rien");
            var champs = ChampsDeLEclaircissement(reglages);
            Assert.That(champs, Has.Count.EqualTo(2 * reglages.ennemis.Count), "un type des réglages n'a pas son éclaircissement");
            var fautes = ReglesDeLAmbianceTests.Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau de l'éclaircissement dit autre chose que l'asset :\n" + string.Join("\n", fautes));

            string Changer(string type, Func<string[], string> ligne) =>
                string.Join("\n", ennemis.Split('\n').Select(l =>
                {
                    var c = l.Trim().Trim('|').Split('|').Select(x => x.Trim()).ToArray();
                    return l.Trim().StartsWith("|") && c.Length >= 4 && c[0] == "`" + type + "`" ? ligne(c) : l;
                }));
            var contact = reglages.DuType("contact");
            Assert.That(contact, Is.Not.Null, "les réglages n'ont pas de type contact");

            string autrePart = Changer("contact", c => "| `contact` | " + c[1] + " | " + (contact.partDEclaircissement + 0.1f).ToString(CultureInfo.InvariantCulture).Replace('.', ',') + " | " + c[3] + " |");
            Assert.That(autrePart, Is.Not.EqualTo(ennemis), "le texte n'a pas changé : l'essai ne prouve rien");
            var fautesDeLaPart = ReglesDeLAmbianceTests.Fautes(TableauDeLEclaircissement(autrePart), champs);
            Assert.That(fautesDeLaPart, Has.Count.EqualTo(1).And.Some.StartsWith("contact.partDEclaircissement :"), string.Join("\n", fautesDeLaPart));

            string autreTon = Changer("contact", c => "| `contact` | " + c[1] + " | " + c[2] + " | (0,1 ; 0,2 ; 0,3) |");
            var fautesDuTon = ReglesDeLAmbianceTests.Fautes(TableauDeLEclaircissement(autreTon), champs);
            Assert.That(fautesDuTon, Has.Count.EqualTo(1).And.Some.StartsWith("contact.tonDEclaircissement :"), string.Join("\n", fautesDuTon));

            string sansLigne = Changer("contact", c => "");
            var fautesSansLigne = ReglesDeLAmbianceTests.Fautes(TableauDeLEclaircissement(sansLigne), champs);
            Assert.That(fautesSansLigne, Has.Count.EqualTo(2), string.Join("\n", fautesSansLigne));
        }

        // Les bornes de l'éclaircissement : une part négative, une part au-dessus de son plafond, un plafond hors de ]0 ; 1]
        // sont dits par les réglages, chacun nommé ; un ton de la famille du danger, tiré de sa matière, est dit par le
        // contrôle des modèles et fait échouer les fautes du build. À 0 et au plafond, rien n'est refusé.
        [Test]
        public void UnEclaircissementHorsDeSesBornesEstDit()
        {
            var faux = Object.Instantiate(ReglagesLivres());
            try
            {
                Assert.That(faux.Fautes(), Is.Empty, string.Join("\n", faux.Fautes()));
                Assert.That(faux.partMaximaleDEclaircissement, Is.GreaterThan(0).And.LessThanOrEqualTo(1));
                var contact = faux.DuType("contact");
                Assert.That(contact, Is.Not.Null, "les réglages n'ont pas de type contact");

                contact.partDEclaircissement = 0;
                Assert.That(faux.Fautes(), Is.Empty, "une part de 0 est refusée");
                contact.partDEclaircissement = faux.partMaximaleDEclaircissement;
                Assert.That(faux.Fautes(), Is.Empty, "une part au plafond est refusée");

                contact.partDEclaircissement = -0.1f;
                var negative = faux.Fautes();
                Assert.That(negative, Has.Count.EqualTo(1).And.Some.Contains("« contact » : partDEclaircissement"), string.Join("\n", negative));
                contact.partDEclaircissement = faux.partMaximaleDEclaircissement + 0.01f;
                var auDela = faux.Fautes();
                Assert.That(auDela, Has.Count.EqualTo(1).And.Some.Contains("au-delà de partMaximaleDEclaircissement"), string.Join("\n", auDela));
                contact.partDEclaircissement = 0;

                foreach (float plafond in new[] { 0f, 1.1f })
                {
                    faux.partMaximaleDEclaircissement = plafond;
                    var fautes = faux.Fautes();
                    Assert.That(fautes, Has.Some.StartWith("partMaximaleDEclaircissement :"), "un plafond de " + plafond + " passe");
                }
                faux.partMaximaleDEclaircissement = 1;
                Assert.That(faux.Fautes(), Is.Empty, "un plafond de 1 est refusé");
                faux.partMaximaleDEclaircissement = ReglagesLivres().partMaximaleDEclaircissement;

                Assert.That(ControleDesModeles.CouleurDuDanger(out var danger), Is.True, "la matière du danger ne se lit pas");
                Assert.That(danger, Is.EqualTo(CouleurDuDangerTests.CouleurDuDanger()));
                Assert.That(ControleDesModeles.FautesDesTonsDEclaircissement(ReglagesLivres(), danger), Is.Empty, "un ton livré est de la famille du danger");
                Assert.That(ControleDesModeles.FautesDesReglages(ReglagesLivres()), Is.Empty, string.Join("\n", ControleDesModeles.FautesDesReglages(ReglagesLivres())));
                contact.tonDEclaircissement = danger;
                var tons = ControleDesModeles.FautesDesTonsDEclaircissement(faux, danger);
                Assert.That(tons, Has.Count.EqualTo(1).And.Some.Contains("« contact » : tonDEclaircissement"), string.Join("\n", tons));
                Assert.That(faux.Fautes(), Is.Empty, "le ton du danger est une faute du contrôle, pas des chiffres");
                Assert.That(ControleDesModeles.FautesDesReglages(faux), Has.Some.Contains("tonDEclaircissement"));
            }
            finally
            {
                Object.DestroyImmediate(faux);
            }
        }

        // Une vitesse maximale de l'annonce d'un ennemi sous 1 est dite, par son champ ; à 1, elle tient.
        [Test]
        public void UneVitesseDeLAnnonceSousUnEstDite()
        {
            var faux = Object.Instantiate(ReglagesLivres());
            try
            {
                Assert.That(faux.Fautes(), Is.Empty, string.Join("\n", faux.Fautes()));
                faux.vitesseMaximaleDeLAnnonce = 0.9f;
                var fautes = faux.Fautes();
                Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
                Assert.That(fautes[0], Does.StartWith("vitesseMaximaleDeLAnnonce :"));
                faux.vitesseMaximaleDeLAnnonce = 1;
                Assert.That(faux.Fautes(), Is.Empty, string.Join("\n", faux.Fautes()));
            }
            finally
            {
                Object.DestroyImmediate(faux);
            }
        }

        // Un fondu nul ou négatif, une marge du fondu sous 1, une réduction du fondu de 1 ou moins sont dits, chacun par son
        // champ.
        [Test]
        public void UnFonduNulOuUneMargeDuFonduSousUnSontDits()
        {
            var faux = Object.Instantiate(ReglagesLivres());
            try
            {
                Assert.That(faux.Fautes(), Is.Empty, string.Join("\n", faux.Fautes()));
                faux.fonduVersUnGeste = 0;
                faux.fonduVersLeRepos = -0.1f;
                faux.margeDuFondu = 0.9f;
                faux.fonduDUnEnnemiVersUnGeste = 0;
                faux.fonduDUnEnnemiVersUneBoucle = -0.1f;
                faux.margeDuFonduDUnEnnemi = 0.9f;
                faux.reductionDuFondu = 1;
                var fautes = faux.Fautes();
                Assert.That(fautes, Has.Count.EqualTo(7), string.Join("\n", fautes));
                Assert.That(fautes, Has.Some.StartsWith("reductionDuFondu :"));
                Assert.That(fautes, Has.Some.StartsWith("margeDuFonduDUnEnnemi :"));
                Assert.That(fautes, Has.Some.StartsWith("fonduDUnEnnemiVersUnGeste :"));
                Assert.That(fautes, Has.Some.StartsWith("fonduDUnEnnemiVersUneBoucle :"));
                Assert.That(fautes, Has.Some.StartsWith("fonduVersUnGeste :"));
                Assert.That(fautes, Has.Some.StartsWith("fonduVersLeRepos :"));
                Assert.That(fautes, Has.Some.StartsWith("margeDuFondu :"));
            }
            finally
            {
                Object.DestroyImmediate(faux);
            }
        }

        // Une vitesse maximale d'un geste d'un seul tenant sous 1, une durée du coup reçu nulle ou au-delà de son plafond, et
        // un plafond nul sont dits, chacun par son champ.
        [Test]
        public void UneVitesseDUnGesteSousUnOuUnCoupRecuHorsDeSaDureeSontDits()
        {
            var faux = Object.Instantiate(ReglagesLivres());
            try
            {
                Assert.That(faux.Fautes(), Is.Empty, string.Join("\n", faux.Fautes()));
                Assert.That(faux.dureeDuCoupRecu, Is.LessThanOrEqualTo(faux.dureeMaximaleDuCoupRecu));
                Assert.That(faux.dureeDuCoupRecuDUnEnnemi, Is.LessThanOrEqualTo(faux.dureeMaximaleDuCoupRecu));
                faux.vitesseMaximaleDUnGeste = 0.9f;
                faux.dureeDuCoupRecu = faux.dureeMaximaleDuCoupRecu + 0.1f;
                faux.dureeDuCoupRecuDUnEnnemi = 0;
                var fautes = faux.Fautes();
                Assert.That(fautes, Has.Count.EqualTo(3), string.Join("\n", fautes));
                Assert.That(fautes, Has.Some.StartsWith("vitesseMaximaleDUnGeste :"));
                Assert.That(fautes, Has.Some.StartsWith("dureeDuCoupRecu :").And.Some.Contains("au-delà de dureeMaximaleDuCoupRecu"));
                Assert.That(fautes, Has.Some.StartsWith("dureeDuCoupRecuDUnEnnemi :"));

                faux.vitesseMaximaleDUnGeste = 1;
                faux.dureeDuCoupRecu = 0.1f;
                faux.dureeDuCoupRecuDUnEnnemi = faux.dureeMaximaleDuCoupRecu + 0.1f;
                fautes = faux.Fautes();
                Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
                Assert.That(fautes[0], Does.StartWith("dureeDuCoupRecuDUnEnnemi :").And.Contains("au-delà de dureeMaximaleDuCoupRecu"));

                faux.dureeDuCoupRecuDUnEnnemi = 0.1f;
                faux.dureeMaximaleDuCoupRecu = 0;
                fautes = faux.Fautes();
                Assert.That(fautes, Has.Some.StartsWith("dureeMaximaleDuCoupRecu :"), string.Join("\n", fautes));
            }
            finally
            {
                Object.DestroyImmediate(faux);
            }
        }

        // Une vitesse maximale de l'élan sous 1, une arme plus longue que son plafond, une arme sans longueur et un plafond
        // nul sont dits, chacun par son champ.
        [Test]
        public void UneVitesseDeLElanSousUnOuUneArmeHorsDeSaLongueurSontDites()
        {
            var faux = Object.Instantiate(ReglagesLivres());
            try
            {
                Assert.That(faux.Fautes(), Is.Empty, string.Join("\n", faux.Fautes()));
                faux.vitesseMaximaleDeLElan = 0.9f;
                faux.longueurDeLArme = faux.longueurMaximaleDeLArme + 0.1f;
                var fautes = faux.Fautes();
                Assert.That(fautes, Has.Count.EqualTo(2), string.Join("\n", fautes));
                Assert.That(fautes, Has.Some.StartsWith("vitesseMaximaleDeLElan :"));
                Assert.That(fautes, Has.Some.StartsWith("longueurDeLArme :").And.Some.Contains("au-delà de longueurMaximaleDeLArme"));

                faux.vitesseMaximaleDeLElan = 1;
                faux.longueurDeLArme = 0;
                faux.longueurMaximaleDeLArme = 0;
                fautes = faux.Fautes();
                Assert.That(fautes, Has.Count.EqualTo(2), string.Join("\n", fautes));
                Assert.That(fautes, Has.Some.StartsWith("longueurDeLArme :"));
                Assert.That(fautes, Has.Some.StartsWith("longueurMaximaleDeLArme :"));
            }
            finally
            {
                Object.DestroyImmediate(faux);
            }
        }

        static string TexteDesGestes()
        {
            string chemin = Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DE_LA_SECTION);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DE_LA_SECTION + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, TITRE_DES_GESTES);
            Assert.That(sousSection, Is.Not.Null, "la section « " + TITRE_DE_LA_SECTION + " » n'a pas de sous-section « " + TITRE_DES_GESTES + " »");
            return sousSection;
        }

        // Le nombre en tête de `texte` (« 3,5 m » donne 3,5) égale `attendu` à 1e-4 près ; un texte sans nombre en tête ne
        // l'égale pas.
        static bool EgalAuNombreEnTete(string texte, float attendu)
        {
            try
            {
                return Math.Abs(ReglesDuHerosTests.Nombre(texte) - attendu) <= 1e-4f;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        // Une colonne de nombre du tableau du calage : « — » veut dire que le calage ne dit rien (`dit` faux) ; sinon le
        // nombre en tête du texte égale `valeur`. `texte` nul veut dire que la ligne n'a pas cette colonne.
        static void FauteDeLaColonne(List<string> fautes, string geste, string colonne, string texte, bool dit, float valeur)
        {
            string calage = dit ? valeur.ToString(CultureInfo.InvariantCulture) : "rien";
            if (texte == null) fautes.Add(geste + " : la colonne « " + colonne + " » manque");
            else if (texte == VIDE_DU_TABLEAU)
            {
                if (dit) fautes.Add(geste + " : la colonne « " + colonne + " » est vide, le calage dit " + calage);
            }
            else if (!dit) fautes.Add(geste + " : la colonne « " + colonne + " » dit « " + texte + " », le calage ne dit rien");
            else if (!EgalAuNombreEnTete(texte, valeur)) fautes.Add(geste + " : la colonne « " + colonne + " » dit « " + texte + " », le calage dit " + calage);
        }

        // La case « portion » : « — » veut dire que le calage ne dit pas de portion ; sinon « <début> à <fin> s », les deux
        // instants égaux à ceux du calage à 1e-4 près. `texte` nul veut dire que la ligne n'a pas cette colonne.
        static readonly Regex PORTION_DU_TABLEAU = new Regex(@"^([0-9]+(?:[,.][0-9]+)?) à ([0-9]+(?:[,.][0-9]+)?) s$");

        static void FauteDeLaPortion(List<string> fautes, string geste, string texte, CalageDesGestes.CalageDUnGeste g)
        {
            string calage = g.portion
                ? g.debutDeLaPortion.ToString(CultureInfo.InvariantCulture) + " à " + g.finDeLaPortion.ToString(CultureInfo.InvariantCulture)
                : "rien";
            if (texte == null)
            {
                fautes.Add(geste + " : la colonne « portion » manque");
                return;
            }
            if (texte == VIDE_DU_TABLEAU)
            {
                if (g.portion) fautes.Add(geste + " : la colonne « portion » est vide, le calage dit " + calage);
                return;
            }
            if (!g.portion)
            {
                fautes.Add(geste + " : la colonne « portion » dit « " + texte + " », le calage ne dit rien");
                return;
            }
            var m = PORTION_DU_TABLEAU.Match(texte);
            if (!m.Success)
            {
                fautes.Add(geste + " : la colonne « portion » dit « " + texte + " », ce n'est pas « <début> à <fin> s »");
                return;
            }
            float Lu(int i) => float.Parse(m.Groups[i].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture);
            if (Math.Abs(Lu(1) - g.debutDeLaPortion) > 1e-4f || Math.Abs(Lu(2) - g.finDeLaPortion) > 1e-4f)
                fautes.Add(geste + " : la colonne « portion » dit « " + texte + " », le calage dit " + calage);
        }

        // Chaque écart entre le tableau de la sous-section « Les gestes d'un héros » et le calage lu : une faute par écart,
        // commençant par le geste. Un tableau sans aucune ligne est une faute : il ne prouverait rien.
        public static List<string> FautesDuTableauDuCalage(string sousSection, CalageDesGestes.Calage calage)
        {
            var boucles = ReglesDuHerosTests.Tableau(sousSection, 2);
            if (boucles.Count == 0)
                return new List<string> { "aucune ligne de tableau dans « Les gestes d'un héros » : le contrôle ne prouve rien" };
            var cycles = ReglesDuHerosTests.Tableau(sousSection, 3);
            var debuts = ReglesDuHerosTests.Tableau(sousSection, 4);
            var fins = ReglesDuHerosTests.Tableau(sousSection, 5);
            var departs = ReglesDuHerosTests.Tableau(sousSection, 6);
            var portions = ReglesDuHerosTests.Tableau(sousSection, 7);
            string Lire(Dictionary<string, string> colonne, string geste) => colonne.TryGetValue(geste, out var texte) ? texte : null;

            var fautes = new List<string>();
            foreach (var g in calage.gestes.Values)
            {
                string nom = g.geste;
                if (!boucles.TryGetValue(nom, out string boucle))
                {
                    fautes.Add(nom + " : le calage le dit, le tableau n'a pas sa ligne");
                    continue;
                }
                if (boucle != "oui" && boucle != "non")
                    fautes.Add(nom + " : la colonne « boucle » dit « " + boucle + " », ni « oui » ni « non »");
                else if ((boucle == "oui") != g.boucle)
                    fautes.Add(nom + " : la colonne « boucle » dit « " + boucle + " », le calage dit « " + (g.boucle ? "boucle" : "une fois") + " »");
                FauteDeLaColonne(fautes, nom, "cycle", Lire(cycles, nom), g.cycle >= 0, g.cycle);
                FauteDeLaColonne(fautes, nom, "début", Lire(debuts, nom), g.repere != null, g.debut);
                FauteDeLaColonne(fautes, nom, "fin", Lire(fins, nom), g.repere != null, g.fin);
                FauteDeLaColonne(fautes, nom, "depuis", Lire(departs, nom), g.depart, g.depuis);
                FauteDeLaPortion(fautes, nom, Lire(portions, nom), g);
            }
            foreach (var nom in boucles.Keys)
                if (!calage.gestes.ContainsKey(nom))
                    fautes.Add(nom + " : le tableau a sa ligne, le calage ne le dit pas");
            return fautes;
        }

        // Un instant écrit comme le tableau le fait : en secondes, la virgule pour les décimales (« 0,08 s »).
        static string Secondes(float s) => s.ToString("0.0###", CultureInfo.InvariantCulture).Replace('.', ',') + " s";

        // Le tableau `texte`, la case de rang `colonne` (0 pour la première) de la ligne du geste `nom` remplacée par `valeur`.
        static string AvecLaCase(string texte, string nom, int colonne, string valeur) =>
            string.Join("\n", texte.Split('\n').Select(l =>
            {
                if (!(l.StartsWith("|") && l.Contains("`" + nom + "`"))) return l;
                var cases = l.TrimEnd().Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                cases[colonne] = valeur;
                return "| " + string.Join(" | ", cases) + " |";
            }));

        // Un instant ou une portion écrits comme le tableau le fait : « 0,817 à 1,166 s ».
        static string PortionEcrite(float debut, float fin) =>
            debut.ToString("0.0###", CultureInfo.InvariantCulture).Replace('.', ',') + " à " + fin.ToString("0.0###", CultureInfo.InvariantCulture).Replace('.', ',') + " s";

        [Test]
        public void LeTableauDuCalageEstEgalAuFichier()
        {
            var calage = CalageDesGestes.LireLeCalage(ModelesTests.TexteDuCalageDuHeros());
            Assert.That(calage.fautes, Is.Empty, "le calage livré est mal formé :\n" + string.Join("\n", calage.fautes));
            string texte = TexteDesGestes();
            var fautes = FautesDuTableauDuCalage(texte, calage);
            Assert.That(fautes, Is.Empty, "le tableau de docs/REGLES.md dit autre chose que calage.txt :\n" + string.Join("\n", fautes));

            // Un chiffre changé dans une case : une seule faute, qui nomme le geste. La ligne est écrite d'après le calage
            // livré, sa fin seule changée.
            var attaque = calage.gestes["attaque"];
            string ligneFausse = "| attaque | `attaque` | non | — | " + Secondes(attaque.debut) + " | " + Secondes(attaque.fin + 0.1f) + " | "
                + (attaque.depart ? Secondes(attaque.depuis) : VIDE_DU_TABLEAU) + " | " + VIDE_DU_TABLEAU + " |";
            string autre = string.Join("\n", texte.Split('\n').Select(l => l.StartsWith("|") && l.Contains("`attaque`") ? ligneFausse : l));
            Assert.That(autre, Is.Not.EqualTo(texte), "le texte n'a pas changé : l'essai ne prouve rien");
            var fautesAutre = FautesDuTableauDuCalage(autre, calage);
            Assert.That(fautesAutre, Has.Count.EqualTo(1), string.Join("\n", fautesAutre));
            Assert.That(fautesAutre[0], Does.StartWith("attaque :").And.Contains("fin"));

            // Une case « depuis » remplie alors que le calage ne dit pas de départ (le dash n'a pas d'élan à caler) : une seule
            // faute, qui nomme le geste.
            Assert.That(calage.gestes["dash"].depart, Is.False, "le calage livré dit un départ pour le dash : l'essai ne prouve rien");
            string avecUnDepart = AvecLaCase(texte, "dash", 6, "0,02 s");
            Assert.That(avecUnDepart, Is.Not.EqualTo(texte), "le texte n'a pas changé : l'essai ne prouve rien");
            var fautesDepart = FautesDuTableauDuCalage(avecUnDepart, calage);
            Assert.That(fautesDepart, Has.Count.EqualTo(1), string.Join("\n", fautesDepart));
            Assert.That(fautesDepart[0], Does.StartWith("dash :").And.Contains("depuis"));

            // Une case « portion » changée : le dash joue une portion au calage. Une fin changée, une case vidée, et une
            // portion écrite sur un geste qui n'en dit pas (la chute) sont chacune une seule faute, qui nomme le geste.
            var dash = calage.gestes["dash"];
            Assert.That(dash.portion, Is.True, "le calage livré ne dit pas de portion pour le dash : l'essai ne prouve rien");
            Assert.That(calage.gestes["chute"].portion, Is.False, "le calage livré dit une portion pour la chute : l'essai ne prouve rien");
            foreach (var (geste, valeur) in new[]
            {
                ("dash", PortionEcrite(dash.debutDeLaPortion, dash.finDeLaPortion + 0.1f)),
                ("dash", VIDE_DU_TABLEAU),
                ("chute", PortionEcrite(0.1f, 0.5f)),
            })
            {
                string autrePortion = AvecLaCase(texte, geste, 7, valeur);
                Assert.That(autrePortion, Is.Not.EqualTo(texte), "le texte n'a pas changé : l'essai ne prouve rien");
                var fautesPortion = FautesDuTableauDuCalage(autrePortion, calage);
                Assert.That(fautesPortion, Has.Count.EqualTo(1), string.Join("\n", fautesPortion));
                Assert.That(fautesPortion[0], Does.StartWith(geste + " :").And.Contains("portion"));
            }

            // Une ligne retirée : une seule faute, qui nomme le geste.
            string sans = string.Join("\n", texte.Split('\n').Where(l => !(l.StartsWith("|") && l.Contains("`parade`"))));
            Assert.That(sans, Is.Not.EqualTo(texte), "le texte n'a pas changé : l'essai ne prouve rien");
            var fautesSans = FautesDuTableauDuCalage(sans, calage);
            Assert.That(fautesSans, Has.Count.EqualTo(1), string.Join("\n", fautesSans));
            Assert.That(fautesSans[0], Does.StartWith("parade :"));

            var fautesVide = FautesDuTableauDuCalage("", calage);
            Assert.That(fautesVide, Has.Count.EqualTo(1), string.Join("\n", fautesVide));
            Assert.That(fautesVide[0], Does.Contain("aucune ligne"));
        }
    }
}
