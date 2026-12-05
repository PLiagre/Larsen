using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les poses des corps ne changent rien au combat. Le même combat se joue deux fois, avec les mêmes pressions du héros
    // aux mêmes images : une fois sans jamais actualiser les gestes, une fois en actualisant, à chaque image et après que
    // l'image a joué, les gestes du héros, de chaque ennemi vivant et du boss. Deux combats sont joués ainsi : une salle
    // du jeu, sur son harnais (sans arme, à l'estoc et à la masse), et le boss du jeu, sur le sien. À chaque image on relève la position du héros, de chaque
    // ennemi et du boss, la vie du héros, des ennemis et la part du boss, les coups portés et reçus du héros et les coups
    // résolus des ennemis et du boss ; on relève aussi le récit, la suite ordonnée des issues des coups. Tout est égal
    // d'un combat à l'autre : les positions à l'arrondi près des flottants, le reste exactement.
    // Trois gardes empêchent la comparaison de ne rien prouver : dans le combat avec poses, l'habit du héros, celui d'un
    // ennemi (ou du boss) a vraiment quitté son repos d'au moins `ECARTE_M` ; des coups se sont résolus ; et le héros a
    // fait ses gestes. Seul ne pas actualiser les gestes tient lieu de « sans poses » : le jeu n'a aucun réglage qui les coupe.
    public class GestesSansEffetTests
    {
        const float ECARTE_M = 0.01f;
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

        // `arme` est le nom de l'objet du fichier du jeu que le héros porte ; nul : sans arme.
        static Releve JouerLaSalle(bool avecLesPoses, string arme = null)
        {
            var releve = new Releve();
            var reglagesDeLaSalle = Object.Instantiate(PremierCoupTests.ReglagesLivres());
            var corps = PosesDuCorpsTests.CorpsLivres();
            var aDetruire = new List<Object>();
            try
            {
                using (var essai = new SalleLivreeEnEssai(PremierCoupTests.TexteLivre(), reglagesDeLaSalle, AILLEURS))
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
                    }

                    int image = 0;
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
                            releve.EcartDuHeros = Mathf.Max(releve.EcartDuHeros, gestesDuHeros.Ecart);
                            foreach (var ennemi in salle.Ennemis.ToList())
                            {
                                var gestes = ennemi.GetComponent<GestesDeLEnnemi>();
                                Assert.That(gestes, Is.Not.Null, "le catalogue ne pose pas les gestes de l'ennemi");
                                gestes.reglages = corps;
                                gestes.Actualiser(dt);
                                releve.EcartDUnEnnemi = Mathf.Max(releve.EcartDUnEnnemi, gestes.Ecart);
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
            var sans = JouerLaSalle(false, arme);
            var avec = JouerLaSalle(true, arme);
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

        // Le boss du jeu, dans le harnais du boss en scène : le héros engage le boss, puis le combat se joue à cadence
        // irrégulière, les gestes du héros aux mêmes images.
        public class AvecLeBoss : BossEnSceneEnEssai
        {
            const double SECONDES_DE_COMBAT = 14;

            Releve Combattre(bool avecLesPoses)
            {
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
                        releve.EcartDuHeros = Mathf.Max(releve.EcartDuHeros, gestesDuHeros.Ecart);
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
                return releve;
            }

            [Test]
            public void LesPosesNeChangentRienAuCombatDuBoss()
            {
                var sans = Combattre(false);
                Ranger();
                var avec = Combattre(true);
                TestContext.WriteLine("boss : " + avec.Images.Count + " images, " + avec.Recit.Count + " coups résolus, " + avec.GestesLances
                    + " gestes du héros ; écart du héros " + avec.EcartDuHeros + " m, du boss " + avec.EcartDuBoss + " m");
                Assert.That(sans.Recit.Count, Is.GreaterThanOrEqualTo(2), "le boss n'a pas frappé deux fois sans les poses : le combat ne prouve rien");
                Assert.That(avec.Recit.Count, Is.GreaterThanOrEqualTo(2), "le boss n'a pas frappé deux fois avec les poses : le combat ne prouve rien");
                Assert.That(avec.GestesLances, Is.GreaterThanOrEqualTo(GESTES.Length), "le héros n'a pas fait ses gestes : le combat ne prouve rien");
                Assert.That(avec.EcartDuHeros, Is.GreaterThan(ECARTE_M), "l'habit du héros n'a pas bougé : la comparaison ne prouve rien");
                Assert.That(avec.EcartDuBoss, Is.GreaterThan(ECARTE_M), "l'habit du boss n'a pas bougé : la comparaison ne prouve rien");
                Egaux(sans, avec);
            }
        }
    }
}
