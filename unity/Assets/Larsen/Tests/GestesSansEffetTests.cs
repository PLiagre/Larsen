using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les poses des corps ne changent rien au combat. Le même combat se joue avec les mêmes pressions du héros aux mêmes
    // images, sous trois modes : sans jamais actualiser les gestes ; en les actualisant, à chaque image et après que
    // l'image a joué, ceux du héros (son habit prend ses poses), de chaque ennemi vivant et du boss ; ou de même, mais avec
    // le héros qui porte le corps à squelette livré, que son lecteur pose au lieu de l'habit. Deux combats sont joués
    // ainsi : une salle du jeu, sur son harnais (sans arme, à l'estoc et à la masse), et le boss du jeu, sur le sien. À
    // chaque image on relève la position du héros, de chaque ennemi et du boss, la vie du héros, des ennemis et la part du
    // boss, les coups portés et reçus du héros et les coups résolus des ennemis et du boss ; on relève aussi le récit, la
    // suite ordonnée des issues des coups. Tout est égal d'un combat à l'autre : les positions à l'arrondi près des
    // flottants, le reste exactement.
    // Dans le combat avec poses, les ennemis gardent leur habit, sans corps à squelette ; dans le combat à squelette, chaque
    // ennemi d'un type qui en a un mène son corps à squelette, que son lecteur pose, comme le héros.
    // Trois gardes empêchent la comparaison de ne rien prouver : dans le combat avec poses, l'habit du héros, celui d'un
    // ennemi (ou du boss) a vraiment quitté son repos d'au moins `ECARTE_M` ; des coups se sont résolus ; et le héros a
    // fait ses gestes. Dans le combat à squelette, l'habit du héros ne joue plus : deux gardes s'y ajoutent, le squelette
    // a tourné d'au moins `TOUR_DU_SQUELETTE_DEG` depuis sa première pose, et son lecteur a joué au moins
    // `GESTES_DIFFERENTS_DU_SQUELETTE` gestes différents ; de même, le squelette d'un ennemi a tourné et les lecteurs des
    // ennemis ont joué au moins `GESTES_DIFFERENTS_DES_ENNEMIS` gestes différents. Seul ne pas actualiser les gestes
    // tient lieu de « sans poses » : le jeu n'a aucun réglage qui les coupe.
    public class GestesSansEffetTests
    {
        // Ce que le combat actualise : rien, les poses de l'habit du héros, ou le squelette du héros.
        enum ModeDesGestes { Sans, Habit, Squelette }

        const float ECARTE_M = 0.01f;
        // Ce dont un os du squelette doit avoir tourné, en degrés, depuis la première image, pour que le squelette ait bougé.
        const float TOUR_DU_SQUELETTE_DEG = 5f;
        // Le nombre de gestes différents que le lecteur du squelette doit avoir joués pendant le combat.
        const int GESTES_DIFFERENTS_DU_SQUELETTE = 3;
        // Le nombre de gestes différents que les lecteurs des squelettes des ennemis doivent avoir joués pendant le combat.
        const int GESTES_DIFFERENTS_DES_ENNEMIS = 2;
        // Ce que deux positions peuvent différer, en m, et rester les mêmes.
        const float ARRONDI_M = 1e-5f;
        // Une vie que les coups ne vident pas pendant l'essai : le héros reste debout et fait tous ses gestes.
        const int VIE_DU_HEROS = 1000000;
        // Le héros presse un geste toutes les `IMAGES_ENTRE_DEUX_GESTES` images, dans cet ordre, à partir de la première image
        // où la salle est lancée depuis un moment.
        const int IMAGES_ENTRE_DEUX_GESTES = 12;
        static readonly ActionDuHeros[] GESTES = { ActionDuHeros.Attaque, ActionDuHeros.Dash, ActionDuHeros.Parade, ActionDuHeros.Speciale };

        // Ce que le combat montre à une image : des positions et des nombres, chacun avec son nom.
        sealed class Instantane
        {
            public readonly List<(string nom, Vector3 position)> Positions = new List<(string, Vector3)>();
            public readonly List<(string nom, float valeur)> Valeurs = new List<(string, float)>();
        }

        // Un combat joué : ses images, son récit, et ce que les poses ont montré s'il les a jouées.
        sealed class Releve
        {
            public readonly List<Instantane> Images = new List<Instantane>();
            public readonly List<string> Recit = new List<string>();
            public float EcartDuHeros, EcartDUnEnnemi, EcartDuBoss;
            public int GestesLances;
            public int AttaquesLancees;
            // Le plus grand tour d'un os du squelette depuis sa pose de la première image, en degrés, et les gestes que son
            // lecteur a joués.
            public float TourDuSquelette;
            public readonly HashSet<string> GestesDuSquelette = new HashSet<string>();
            // De même pour les squelettes des ennemis : le plus grand tour d'un os depuis la première pose de son ennemi, les
            // gestes que leurs lecteurs ont joués, et les ennemis qui ont mené leur squelette.
            public float TourDesEnnemis;
            public readonly HashSet<string> GestesDesEnnemis = new HashSet<string>();
            public readonly Dictionary<GestesDeLEnnemi, Quaternion[]> PremieresPosesDesEnnemis = new Dictionary<GestesDeLEnnemi, Quaternion[]>();

            public void NoterLEnnemi(GestesDeLEnnemi gestes)
            {
                if (gestes.Animateur == null || gestes.Animation == null) return;
                var pose = SautDePose.LirePose(gestes.Animateur);
                if (!PremieresPosesDesEnnemis.TryGetValue(gestes, out var premiere)) PremieresPosesDesEnnemis[gestes] = premiere = pose;
                TourDesEnnemis = Mathf.Max(TourDesEnnemis, SautDePose.Ecart(premiere, pose));
                GestesDesEnnemis.Add(gestes.Animation.Geste);
            }

            public string DireLesEnnemis() => PremieresPosesDesEnnemis.Count + " ennemis à squelette, tour " + TourDesEnnemis + "°, gestes " + string.Join(", ", GestesDesEnnemis.OrderBy(g => g));
            Quaternion[] premierePose;

            // Relève le squelette du héros : sa pose de cette image contre celle de la première, et le geste joué.
            public void NoterLeSquelette(GestesDuHeros gestesDuHeros)
            {
                var pose = SautDePose.LirePose(gestesDuHeros.Animateur);
                if (premierePose == null) premierePose = pose;
                TourDuSquelette = Mathf.Max(TourDuSquelette, SautDePose.Ecart(premierePose, pose));
                GestesDuSquelette.Add(gestesDuHeros.Animation.Geste);
            }

            // Ce que le squelette a montré, pour la ligne du test.
            public string DireLeSquelette() => "tour du squelette " + TourDuSquelette + "°, gestes " + string.Join(", ", GestesDuSquelette.OrderBy(g => g));
        }

        // Pose le corps à squelette livré sur le héros : il doit le mener, sinon le combat ne prouve rien. Le corps porte le
        // dossier que les réglages nomment, et il tient son arme : la pièce qu'on lui pose dans la main droite, ou la sienne
        // quand son corps tient déjà une lame.
        static void DonnerLeSqueletteAuHeros(GestesDuHeros gestesDuHeros)
        {
            var corps = BancDuHeros.CorpsLivre();
            gestesDuHeros.corps = corps;
            gestesDuHeros.modeles = BancDuHeros.ModelesLivres();
            Assert.That(gestesDuHeros.MeneUnSquelette, Is.True, "le corps à squelette ne mène pas le héros : le combat ne prouve rien");
            gestesDuHeros.Actualiser(0);
            Assert.That(gestesDuHeros.CorpsPose, Is.Not.Null, "le squelette n'est pas posé : le combat ne prouve rien");
            Assert.That(corps.nom, Is.EqualTo(ControleDesModeles.NomDuHeros()), "le corps du héros ne porte pas le dossier que les réglages nomment");
            if (corps.arme != null)
                Assert.That(ArmeTenue.PieceDe(ArmeTenue.MainDroite(gestesDuHeros.CorpsPose)), Is.Not.Null, "la main droite du corps posé ne tient pas la pièce");
            else
                Assert.That(ControleDesModeles.TientUneArme(corps.corps), Is.True, "le corps du héros, sans pièce à poser, ne tient pas sa propre arme");
        }

        // Les gardes du combat à squelette : les os ont tourné et le lecteur a joué plusieurs gestes.
        static void LeSqueletteABouge(Releve releve)
        {
            Assert.That(releve.TourDuSquelette, Is.GreaterThan(TOUR_DU_SQUELETTE_DEG), "le squelette n'a pas bougé : la comparaison ne prouve rien");
            Assert.That(releve.GestesDuSquelette.Count, Is.GreaterThanOrEqualTo(GESTES_DIFFERENTS_DU_SQUELETTE),
                "le lecteur n'a joué que « " + string.Join(", ", releve.GestesDuSquelette) + " » : la comparaison ne prouve rien");
        }

        // Le héros du harnais est un objet nu : il prend, comme dans l'arène, le maillage d'une capsule, que son habit copie.
        static void DonnerUneCapsuleAuHeros(ControleDuHeros heros)
        {
            var source = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            heros.gameObject.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            heros.gameObject.AddComponent<MeshRenderer>().sharedMaterial = source.GetComponent<MeshRenderer>().sharedMaterial;
            Object.DestroyImmediate(source);
        }

        static void NoterLeHeros(Instantane image, ControleDuHeros heros)
        {
            image.Positions.Add(("héros", heros.transform.position));
            image.Valeurs.Add(("vie du héros", heros.PointsDeVie));
            image.Valeurs.Add(("coups portés du héros", heros.CoupsPortes));
            image.Valeurs.Add(("coups reçus du héros", heros.CoupsRecus));
        }

        // Tout est égal d'un combat à l'autre, image par image, puis le récit.
        static void Egaux(Releve sans, Releve avec)
        {
            Assert.That(avec.Images.Count, Is.EqualTo(sans.Images.Count), "les deux combats n'ont pas le même nombre d'images");
            for (int i = 0; i < sans.Images.Count; i++)
            {
                var a = sans.Images[i];
                var b = avec.Images[i];
                Assert.That(b.Positions.Select(p => p.nom).ToList(), Is.EqualTo(a.Positions.Select(p => p.nom).ToList()), "image " + i + " : les corps ne sont pas les mêmes avec les poses");
                for (int j = 0; j < a.Positions.Count; j++)
                    Assert.That(Vector3.Distance(b.Positions[j].position, a.Positions[j].position), Is.LessThan(ARRONDI_M),
                        "image " + i + " : la position de « " + a.Positions[j].nom + " » change avec les poses : " + a.Positions[j].position + " sans, " + b.Positions[j].position + " avec");
                Assert.That(b.Valeurs.Select(v => v.nom).ToList(), Is.EqualTo(a.Valeurs.Select(v => v.nom).ToList()), "image " + i + " : les relevés ne sont pas les mêmes avec les poses");
                for (int j = 0; j < a.Valeurs.Count; j++)
                    Assert.That(b.Valeurs[j].valeur, Is.EqualTo(a.Valeurs[j].valeur), "image " + i + " : « " + a.Valeurs[j].nom + " » change avec les poses");
            }
            Assert.That(avec.Recit, Is.EqualTo(sans.Recit), "le récit des coups change avec les poses");
        }

        // La salle livrée, loin de l'arène : le héros entre dans le cercle et lance la salle, ses ennemis entrent, annoncent
        // et frappent. Seize images par temps ; à chaque image : le geste du héros s'il est dû, l'image de la salle, puis le
        // héros avance d'une image.
        static readonly Vector3 AILLEURS = new Vector3(-700, 0, 700);
        const double TEMPS_DE_L_ENTREE = 8.5;
        const int TEMPS_JOUES = 40;
        const int PREMIERE_IMAGE_DES_GESTES = 32;

        // `arme` est le nom de l'objet du fichier du jeu que le héros porte ; nul : sans arme. `texteDeLaSalle` est la salle
        // jouée ; nul : la salle du jeu, qui mêle les trois ennemis.
        static Releve JouerLaSalle(ModeDesGestes mode, string arme = null, string texteDeLaSalle = null)
        {
            bool avecLesPoses = mode != ModeDesGestes.Sans;
            var releve = new Releve();
            var reglagesDeLaSalle = Object.Instantiate(PremierCoupTests.ReglagesLivres());
            var corps = PosesDuCorpsTests.CorpsLivres();
            var aDetruire = new List<Object>();
            try
            {
                using (var essai = new SalleLivreeEnEssai(texteDeLaSalle ?? PremierCoupTests.TexteLivre(), reglagesDeLaSalle, AILLEURS))
                {
                    var salle = essai.Salle;
                    var heros = essai.Heros;
                    heros.reglages.pointsDeVie = VIE_DU_HEROS;
                    DonnerUneCapsuleAuHeros(heros);
                    if (arme != null)
                    {
                        var porteur = new GameObject("Équipement d'essai");
                        aDetruire.Add(porteur);
                        var equipement = porteur.AddComponent<EquipementDuHeros>();
                        var fichier = new TextAsset(ArmesDuHerosTests.TexteAGenres());
                        aDetruire.Add(fichier);
                        equipement.fichier = fichier;
                        var objet = equipement.Butin.Trouver(arme);
                        Assert.That(objet, Is.Not.Null.And.Property("Genre").Not.Null, "« " + arme + " » n'est pas une arme à genre du fichier d'objets à genres : le combat ne prouve rien");
                        equipement.Echanger(objet.Emplacement, objet);
                        heros.equipement = equipement;
                        Assert.That(heros.Genre, Is.SameAs(objet.Genre), "le héros ne porte pas l'arme : le combat ne prouve rien");
                    }
                    GestesDuHeros gestesDuHeros = null;
                    if (avecLesPoses)
                    {
                        gestesDuHeros = heros.Gestes;
                        gestesDuHeros.reglages = corps;
                        if (mode == ModeDesGestes.Squelette) DonnerLeSqueletteAuHeros(gestesDuHeros);
                    }

                    int image = 0;
                    var gestesDesEnnemis = new HashSet<GestesDeLEnnemi>();
                    var suivis = new Dictionary<ControleDeLEnnemi, int>();
                    salle.UneVagueEstPartie += _ =>
                    {
                        foreach (var ennemi in salle.Ennemis)
                        {
                            if (suivis.ContainsKey(ennemi)) continue;
                            int numero = suivis.Count;
                            suivis.Add(ennemi, numero);
                            var type = ennemi.reglages.type;
                            ennemi.UnCoupEstResolu += issue => releve.Recit.Add("image " + image + " : ennemi " + numero + " (" + type + ") " + issue);
                        }
                    };

                    essai.PlacerLeHerosDansLeCercle();
                    Assert.That(salle.HerosDansLeCercle(), Is.True, "le héros n'est pas dans le cercle : il ne lance pas la salle");
                    float dt = (float)(essai.DureeDUnTemps / SalleLivreeEnEssai.IMAGES_PAR_TEMPS);
                    int images = TEMPS_JOUES * SalleLivreeEnEssai.IMAGES_PAR_TEMPS;
                    for (image = 0; image < images; image++)
                    {
                        int depuis = image - PREMIERE_IMAGE_DES_GESTES;
                        if (depuis >= 0 && depuis % IMAGES_ENTRE_DEUX_GESTES == 0)
                        {
                            var geste = GESTES[depuis / IMAGES_ENTRE_DEUX_GESTES % GESTES.Length];
                            if (heros.Commander(geste))
                            {
                                releve.GestesLances++;
                                if (geste == ActionDuHeros.Attaque) releve.AttaquesLancees++;
                            }
                        }
                        essai.Image(TEMPS_DE_L_ENTREE + (double)image / SalleLivreeEnEssai.IMAGES_PAR_TEMPS);
                        heros.Avancer(dt);
                        if (avecLesPoses)
                        {
                            gestesDuHeros.Actualiser(dt);
                            if (mode == ModeDesGestes.Squelette) releve.NoterLeSquelette(gestesDuHeros);
                            else releve.EcartDuHeros = Mathf.Max(releve.EcartDuHeros, gestesDuHeros.Ecart);
                            foreach (var ennemi in salle.Ennemis.ToList())
                            {
                                var gestes = ennemi.GetComponent<GestesDeLEnnemi>();
                                Assert.That(gestes, Is.Not.Null, "le catalogue ne pose pas les gestes de l'ennemi");
                                gestes.reglages = corps;
                                if (mode != ModeDesGestes.Squelette) gestes.corps = null;
                                gestesDesEnnemis.Add(gestes);
                                gestes.Actualiser(dt);
                                releve.EcartDUnEnnemi = Mathf.Max(releve.EcartDUnEnnemi, gestes.Ecart);
                                if (mode == ModeDesGestes.Squelette && gestes.MeneUnSquelette) releve.NoterLEnnemi(gestes);
                            }
                        }

                        var instantane = new Instantane();
                        NoterLeHeros(instantane, heros);
                        int rang = 0;
                        foreach (var ennemi in salle.Ennemis.ToList())
                        {
                            string nom = "ennemi " + rang++ + " (" + ennemi.reglages.type + ")";
                            instantane.Positions.Add((nom, ennemi.transform.position));
                            instantane.Valeurs.Add((nom + " : vie", ennemi.Automate.PointsDeVie));
                            instantane.Valeurs.Add((nom + " : coups résolus", ennemi.CoupsResolus));
                            instantane.Valeurs.Add((nom + " : dernière issue", (float)ennemi.DerniereIssue));
                        }
                        releve.Images.Add(instantane);
                    }
                    gestesDuHeros?.Liberer();
                    foreach (var gestes in gestesDesEnnemis) gestes.Liberer();
                    Assert.That(salle.VaguesParties, Is.GreaterThan(0), "aucune vague n'est entrée : le combat ne prouve rien");
                }
            }
            finally
            {
                Object.DestroyImmediate(reglagesDeLaSalle);
                foreach (var objet in aDetruire)
                    if (objet != null) Object.DestroyImmediate(objet);
            }
            return releve;
        }

        // Le même combat sans arme, avec la lance à bobine (l'estoc) et avec la masse de ferraille (la masse) : leurs poses
        // ne changent rien non plus. L'estoc et la masse sont gelés hors du build : leurs armes se prennent dans le fichier
        // d'objets à genres gardé (`ObjetsAGenres.txt`).
        [TestCase(null)]
        [TestCase("lance-a-bobine")]
        [TestCase("masse-de-ferraille")]
        public void LesPosesNeChangentRienAuCombatDUneSalle(string arme)
        {
            var sans = JouerLaSalle(ModeDesGestes.Sans, arme);
            var avec = JouerLaSalle(ModeDesGestes.Habit, arme);
            TestContext.WriteLine("salle" + (arme != null ? " avec " + arme : "") + " : " + avec.Images.Count + " images, " + avec.Recit.Count + " coups résolus, " + avec.GestesLances
                + " gestes du héros ; écart du héros " + avec.EcartDuHeros + " m, d'un ennemi " + avec.EcartDUnEnnemi + " m");
            Assert.That(avec.Recit, Is.Not.Empty, "aucun coup résolu : le combat ne prouve rien");
            Assert.That(sans.Recit, Is.Not.Empty, "aucun coup résolu sans les poses : le combat ne prouve rien");
            Assert.That(avec.GestesLances, Is.GreaterThanOrEqualTo(GESTES.Length), "le héros n'a pas fait ses gestes : le combat ne prouve rien");
            Assert.That(avec.AttaquesLancees, Is.GreaterThan(0), "le héros n'a pas attaqué : la pose de l'arme n'est pas jouée");
            Assert.That(avec.EcartDuHeros, Is.GreaterThan(ECARTE_M), "l'habit du héros n'a pas bougé : la comparaison ne prouve rien");
            Assert.That(avec.EcartDUnEnnemi, Is.GreaterThan(ECARTE_M), "l'habit d'aucun ennemi n'a bougé : la comparaison ne prouve rien");
            Egaux(sans, avec);
        }

        // Le même combat, le héros et les ennemis portant leurs corps à squelette livrés : leurs lecteurs posent les os,
        // les habits ne jouent plus, et le combat est le même que sans gestes.
        [TestCase(null)]
        [TestCase("lance-a-bobine")]
        [TestCase("masse-de-ferraille")]
        public void LesSquelettesNeChangentRienAuCombatDUneSalle(string arme)
        {
            var sans = JouerLaSalle(ModeDesGestes.Sans, arme);
            var avec = JouerLaSalle(ModeDesGestes.Squelette, arme);
            TestContext.WriteLine("salle squelette" + (arme != null ? " avec " + arme : "") + " : " + avec.Images.Count + " images, " + avec.Recit.Count + " coups résolus, " + avec.GestesLances
                + " gestes du héros ; " + avec.DireLeSquelette() + " ; écart d'un ennemi " + avec.EcartDUnEnnemi + " m");
            Assert.That(avec.Recit, Is.Not.Empty, "aucun coup résolu : le combat ne prouve rien");
            Assert.That(sans.Recit, Is.Not.Empty, "aucun coup résolu sans les gestes : le combat ne prouve rien");
            Assert.That(avec.GestesLances, Is.GreaterThanOrEqualTo(GESTES.Length), "le héros n'a pas fait ses gestes : le combat ne prouve rien");
            Assert.That(avec.AttaquesLancees, Is.GreaterThan(0), "le héros n'a pas attaqué : le geste de l'arme n'est pas joué");
            Assert.That(avec.EcartDUnEnnemi, Is.GreaterThan(ECARTE_M), "aucun ennemi n'a bougé : la comparaison ne prouve rien");
            LeSqueletteABouge(avec);
            TestContext.WriteLine(avec.DireLesEnnemis());
            Assert.That(avec.PremieresPosesDesEnnemis, Is.Not.Empty, "aucun ennemi n'a mené son squelette : la comparaison ne prouve rien");
            Assert.That(avec.TourDesEnnemis, Is.GreaterThan(TOUR_DU_SQUELETTE_DEG), "le squelette d'aucun ennemi n'a tourné : la comparaison ne prouve rien");
            Assert.That(avec.GestesDesEnnemis.Count, Is.GreaterThanOrEqualTo(GESTES_DIFFERENTS_DES_ENNEMIS),
                "les lecteurs des ennemis n'ont joué que « " + string.Join(", ", avec.GestesDesEnnemis) + " » : la comparaison ne prouve rien");
            Egaux(sans, avec);
        }

        // Le combat de la première salle de la run, celle du premier combat : ses pillards portent le corps que les réglages
        // des modèles nomment pour leur type, et le combat est le même que sans gestes.
        [Test]
        public void LesSquelettesNeChangentRienAuCombatDeLaPremiereSalle()
        {
            string premiere = PremiereSalleTests.TexteLivre();
            var sans = JouerLaSalle(ModeDesGestes.Sans, null, premiere);
            var avec = JouerLaSalle(ModeDesGestes.Squelette, null, premiere);
            TestContext.WriteLine("première salle squelette : " + avec.Images.Count + " images, " + avec.Recit.Count + " coups résolus, " + avec.GestesLances
                + " gestes du héros ; " + avec.DireLeSquelette() + " ; écart d'un ennemi " + avec.EcartDUnEnnemi + " m");
            Assert.That(avec.Recit, Is.Not.Empty, "aucun coup résolu : le combat ne prouve rien");
            Assert.That(sans.Recit, Is.Not.Empty, "aucun coup résolu sans les gestes : le combat ne prouve rien");
            Assert.That(avec.GestesLances, Is.GreaterThanOrEqualTo(GESTES.Length), "le héros n'a pas fait ses gestes : le combat ne prouve rien");
            Assert.That(avec.AttaquesLancees, Is.GreaterThan(0), "le héros n'a pas attaqué : le geste de l'arme n'est pas joué");
            LeSqueletteABouge(avec);
            TestContext.WriteLine(avec.DireLesEnnemis());
            Assert.That(avec.PremieresPosesDesEnnemis, Is.Not.Empty, "aucun ennemi n'a mené son squelette : la comparaison ne prouve rien");
            Assert.That(avec.TourDesEnnemis, Is.GreaterThan(TOUR_DU_SQUELETTE_DEG), "le squelette d'aucun ennemi n'a tourné : la comparaison ne prouve rien");
            Assert.That(avec.GestesDesEnnemis.Count, Is.GreaterThanOrEqualTo(GESTES_DIFFERENTS_DES_ENNEMIS),
                "les lecteurs des ennemis n'ont joué que « " + string.Join(", ", avec.GestesDesEnnemis) + " » : la comparaison ne prouve rien");
            Egaux(sans, avec);
        }

        // Le boss du jeu, dans le harnais du boss en scène : le héros engage le boss, puis le combat se joue à cadence
        // irrégulière, les gestes du héros aux mêmes images.
        public class AvecLeBoss : BossEnSceneEnEssai
        {
            const double SECONDES_DE_COMBAT = 14;

            Releve Combattre(ModeDesGestes mode)
            {
                bool avecLesPoses = mode != ModeDesGestes.Sans;
                var releve = new Releve();
                images = 0;
                Monter();
                DonnerUneCapsuleAuHeros(controle);
                Entrer();
                AttendreLaPremierePhase();
                Assert.That(boss.Corps, Is.Not.Null, "le boss n'a pas de corps");
                var corps = PosesDuCorpsTests.CorpsLivres();
                GestesDuHeros gestesDuHeros = null;
                GestesDuBoss gestesDuBoss = null;
                if (avecLesPoses)
                {
                    gestesDuHeros = controle.Gestes;
                    gestesDuHeros.reglages = corps;
                    if (mode == ModeDesGestes.Squelette) DonnerLeSqueletteAuHeros(gestesDuHeros);
                    gestesDuBoss = boss.Corps.GetComponent<GestesDuBoss>();
                    Assert.That(gestesDuBoss, Is.Not.Null, "le catalogue ne pose pas les gestes du boss");
                    gestesDuBoss.reglages = corps;
                }

                int image = 0;
                boss.UnCoupEstResolu += (zone, issue) => releve.Recit.Add("image " + image + " : boss, " + zone + " " + issue);
                var corpsDuBoss = boss.Corps.transform;
                for (double joue = 0; joue < SECONDES_DE_COMBAT; image++)
                {
                    if (image % IMAGES_ENTRE_DEUX_GESTES == 0 && controle.Commander(GESTES[image / IMAGES_ENTRE_DEUX_GESTES % GESTES.Length])) releve.GestesLances++;
                    double dt = ProchaineImage;
                    Image(dt);
                    joue += dt;
                    if (avecLesPoses)
                    {
                        gestesDuHeros.Actualiser((float)dt);
                        if (mode == ModeDesGestes.Squelette) releve.NoterLeSquelette(gestesDuHeros);
                        else releve.EcartDuHeros = Mathf.Max(releve.EcartDuHeros, gestesDuHeros.Ecart);
                        gestesDuBoss.Actualiser((float)dt);
                        releve.EcartDuBoss = Mathf.Max(releve.EcartDuBoss, gestesDuBoss.Ecart);
                    }

                    var instantane = new Instantane();
                    NoterLeHeros(instantane, controle);
                    instantane.Positions.Add(("boss", corpsDuBoss.position));
                    instantane.Valeurs.Add(("phase du boss", Combat != null ? Combat.Phase : -1));
                    instantane.Valeurs.Add(("part du boss", Combat != null ? Combat.VieDeLaPart : -1));
                    instantane.Valeurs.Add(("coups résolus du boss", boss.CoupsResolus));
                    instantane.Valeurs.Add(("dernière issue du boss", (float)boss.DerniereIssue));
                    releve.Images.Add(instantane);
                }
                gestesDuHeros?.Liberer();
                return releve;
            }

            [Test]
            public void LesPosesNeChangentRienAuCombatDuBoss()
            {
                var sans = Combattre(ModeDesGestes.Sans);
                Ranger();
                var avec = Combattre(ModeDesGestes.Habit);
                TestContext.WriteLine("boss : " + avec.Images.Count + " images, " + avec.Recit.Count + " coups résolus, " + avec.GestesLances
                    + " gestes du héros ; écart du héros " + avec.EcartDuHeros + " m, du boss " + avec.EcartDuBoss + " m");
                Assert.That(sans.Recit.Count, Is.GreaterThanOrEqualTo(2), "le boss n'a pas frappé deux fois sans les poses : le combat ne prouve rien");
                Assert.That(avec.Recit.Count, Is.GreaterThanOrEqualTo(2), "le boss n'a pas frappé deux fois avec les poses : le combat ne prouve rien");
                Assert.That(avec.GestesLances, Is.GreaterThanOrEqualTo(GESTES.Length), "le héros n'a pas fait ses gestes : le combat ne prouve rien");
                Assert.That(avec.EcartDuHeros, Is.GreaterThan(ECARTE_M), "l'habit du héros n'a pas bougé : la comparaison ne prouve rien");
                Assert.That(avec.EcartDuBoss, Is.GreaterThan(ECARTE_M), "l'habit du boss n'a pas bougé : la comparaison ne prouve rien");
                Egaux(sans, avec);
            }

            // Le même combat, le héros portant le corps à squelette livré : l'habit du héros ne joue plus, celui du boss si.
            [Test]
            public void LeSqueletteDuHerosNeChangeRienAuCombatDuBoss()
            {
                var sans = Combattre(ModeDesGestes.Sans);
                Ranger();
                var avec = Combattre(ModeDesGestes.Squelette);
                TestContext.WriteLine("boss squelette : " + avec.Images.Count + " images, " + avec.Recit.Count + " coups résolus, " + avec.GestesLances
                    + " gestes du héros ; " + avec.DireLeSquelette() + " ; écart du boss " + avec.EcartDuBoss + " m");
                Assert.That(sans.Recit.Count, Is.GreaterThanOrEqualTo(2), "le boss n'a pas frappé deux fois sans les gestes : le combat ne prouve rien");
                Assert.That(avec.Recit.Count, Is.GreaterThanOrEqualTo(2), "le boss n'a pas frappé deux fois avec le squelette : le combat ne prouve rien");
                Assert.That(avec.GestesLances, Is.GreaterThanOrEqualTo(GESTES.Length), "le héros n'a pas fait ses gestes : le combat ne prouve rien");
                Assert.That(avec.EcartDuBoss, Is.GreaterThan(ECARTE_M), "l'habit du boss n'a pas bougé : la comparaison ne prouve rien");
                LeSqueletteABouge(avec);
                Egaux(sans, avec);
            }
        }
    }
}
