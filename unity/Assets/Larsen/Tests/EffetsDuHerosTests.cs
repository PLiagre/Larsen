using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les effets du héros et la jauge de l'ultime.
    //   - La trace de l'attaque s'ouvre pendant son élan, à la portée et au demi-angle de l'arme portée (sans arme, l'estoc,
    //     la masse), reste entière pendant son coup et s'éteint après, ou quand le dash coupe le coup. L'estoc et la masse
    //     sont gelés hors du build : leurs armes se prennent dans le fichier d'objets à genres gardé (`ObjetsAGenres.txt`).
    //   - L'éventail de la spéciale s'ouvre pendant son élan et reste entier pendant son coup ; l'onde de l'ultime de
    //     même. Ils sont plafonnés : jamais plus grands que `tailleMaximaleDesEffets`, jamais plus opaques que
    //     `opaciteMaximaleDesEffets`, à toutes les images d'un geste et quels que soient la portée et la couleur que la
    //     donnée leur donne. Une portée ou une opacité au-delà du plafond est ramenée dessous : la preuve peut échouer.
    //   - La traînée du dash est cachée au repos ; pendant le dash, elle va du départ du dash au héros, pleine (à
    //     l'opacité plafonnée des effets), à la hauteur des effets ; après lui, elle s'éteint en `dureeDeLaTraineeDuDash`,
    //     d'une opacité qui décroît à chaque image. Un dash coupé par une attaque la laisse où le héros était à la coupe.
    //     Elle est à part : aucun des autres effets ne s'allume avec elle. Sa largeur, sa durée et son opacité viennent
    //     de la donnée. Le contrôle du héros retient d'où le dash est parti, où il s'est arrêté et le temps de l'image passé
    //     depuis.
    //   - Ils ne masquent jamais une attaque ennemie : plus bas que la zone du danger de chaque type d'ennemi, avec une
    //     matière dessinée avant celle du danger, dans une couleur froide ; la traînée de même.
    //   - La jauge montre un cran par cran de charge, allume ceux qui sont chargés, et dit « prêt » quand l'ultime l'est.
    // Tous les chiffres viennent des réglages livrés.
    public class EffetsDuHerosTests
    {
        public const string CHEMIN_DE_LA_MATIERE = "Assets/Larsen/Rendu/EffetDuHeros.mat";
        const string CHEMIN_DU_DANGER = "Assets/Larsen/Rendu/Danger.mat";
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, -300);
        const float TOLERANCE = 1e-4f;
        // Le pas des images d'un geste suivi de bout en bout.
        const float PAS = 0.005f;

        ReglagesDuHeros r;
        ControleDuHeros controle;
        EffetsDuHeros effets;
        JaugeDeLUltime jauge;
        Material matiere;
        readonly List<Object> aDetruire = new List<Object>();

        [SetUp]
        public void Preparer()
        {
            r = HerosTests.ReglageLivre();
            matiere = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DE_LA_MATIERE);
            Assert.That(matiere, Is.Not.Null, "la matière des effets du héros n'est pas à " + CHEMIN_DE_LA_MATIERE);

            var objet = new GameObject("Héros d'essai");
            aDetruire.Add(objet);
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = r;
            controle.Placer(AILLEURS + Vector3.up);
            Physics.SyncTransforms();

            var plan = new GameObject("Effets d'essai");
            aDetruire.Add(plan);
            effets = plan.AddComponent<EffetsDuHeros>();
            effets.heros = controle;
            effets.matiere = matiere;

            var toile = new GameObject("Jauge d'essai");
            aDetruire.Add(toile);
            jauge = toile.AddComponent<JaugeDeLUltime>();
            jauge.heros = controle;
        }

        [TearDown]
        public void Ranger()
        {
            // Hors du jeu, la destruction d'un composant n'appelle pas son `OnDestroy` : les maillages se rendent à la main.
            if (effets != null)
            {
                if (effets.MaillageDeLEventail != null) Object.DestroyImmediate(effets.MaillageDeLEventail);
                if (effets.MaillageDeLOnde != null) Object.DestroyImmediate(effets.MaillageDeLOnde);
                if (effets.MaillageDeLaTrace != null) Object.DestroyImmediate(effets.MaillageDeLaTrace);
                if (effets.MaillageDeLaTrainee != null) Object.DestroyImmediate(effets.MaillageDeLaTrainee);
            }
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
            Object.DestroyImmediate(r);
        }

        void Charger()
        {
            for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) controle.Automate.Charger();
        }

        // Joue le geste `action` de bout en bout, image par image, et relève à chaque image ce que les effets dessinent.
        List<(EtatDuHeros etat, float eventail, float onde, float opacite)> Suivre(ActionDuHeros action)
        {
            if (action == ActionDuHeros.Ultime) Charger();
            Assert.That(controle.Commander(action, Vector2.up), Is.True, action + " est refusée");
            var releve = new List<(EtatDuHeros, float, float, float)>();
            for (int i = 0; i < 2000 && controle.Automate.Etat != EtatDuHeros.Libre; i++)
            {
                effets.Actualiser();
                releve.Add((controle.Automate.Etat, effets.RayonDeLEventail, effets.RayonDeLOnde, effets.Opacite));
                controle.Avancer(PAS);
            }
            effets.Actualiser();
            return releve;
        }

        // ------------------------------- ce que les effets montrent

        // Au repos, rien n'est allumé ; l'attaque n'allume que sa trace ; le dash et la parade n'allument rien.
        [Test]
        public void AuReposAucunEffetNeSeVoit()
        {
            effets.Actualiser();
            Assert.That(effets.TraceVisible || effets.EventailVisible || effets.OndeVisible, Is.False);
            Assert.That(effets.RenduDeLaTrace, Is.Not.Null, "la trace de l'attaque n'est pas fabriquée");
            Assert.That(effets.RenduDeLaTrace.enabled || effets.RenduDeLEventail.enabled || effets.RenduDeLOnde.enabled, Is.False, "un effet du héros est allumé au repos");
            Assert.That(effets.Opacite, Is.EqualTo(0));
            foreach (var action in new[] { ActionDuHeros.Attaque, ActionDuHeros.Dash, ActionDuHeros.Parade })
            {
                Assert.That(controle.Commander(action), Is.True);
                controle.Avancer(PAS);
                effets.Actualiser();
                Assert.That(effets.EventailVisible || effets.OndeVisible, Is.False, action + " allume un effet de la spéciale ou de l'ultime");
                Assert.That(effets.TraceVisible, Is.EqualTo(action == ActionDuHeros.Attaque), action + (action == ActionDuHeros.Attaque ? " n'allume pas sa trace" : " allume la trace de l'attaque"));
                Assert.That(effets.RenduDeLaTrace.enabled, Is.EqualTo(effets.TraceVisible));
                for (int i = 0; i < 400 && controle.Automate.Etat != EtatDuHeros.Libre; i++) controle.Avancer(PAS);
            }
        }

        // ------------------------------- la trace de l'attaque

        // Porte l'objet `nom` du fichier d'objets à genres ; rien quand il est nul.
        void Porter(string nom)
        {
            if (nom == null) return;
            if (controle.equipement == null)
            {
                var porteur = new GameObject("Équipement d'essai");
                aDetruire.Add(porteur);
                var equipement = porteur.AddComponent<EquipementDuHeros>();
                var fichier = new TextAsset(ArmesDuHerosTests.TexteAGenres());
                aDetruire.Add(fichier);
                equipement.fichier = fichier;
                Assert.That(equipement.Preparer(), Is.True, "le fichier d'objets à genres est refusé : " + equipement.Refus);
                controle.equipement = equipement;
            }
            var objet = controle.equipement.Butin.Trouver(nom);
            Assert.That(objet, Is.Not.Null, "le fichier d'objets à genres n'a pas « " + nom + " » : le test ne prouve rien");
            controle.equipement.Echanger(objet.Emplacement, objet);
        }

        // Joue l'attaque de bout en bout, image par image, et relève à chaque image le rayon de la trace et l'opacité.
        List<(EtatDuHeros etat, float trace, float opacite)> SuivreLAttaque()
        {
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "l'attaque est refusée");
            var releve = new List<(EtatDuHeros, float, float)>();
            for (int i = 0; i < 2000 && controle.Automate.Etat != EtatDuHeros.Libre; i++)
            {
                effets.Actualiser();
                releve.Add((controle.Automate.Etat, effets.RayonDeLaTrace, effets.Opacite));
                controle.Avancer(PAS);
            }
            effets.Actualiser();
            return releve;
        }

        // Rouge d'abord : pour chaque arme, la trace grandit pendant l'élan, a la portée et le demi-angle de l'arme pendant
        // le coup, regarde où le héros frappe et s'éteint après ; à chaque image, elle reste sous la taille et l'opacité
        // maximales.
        [TestCase(null)]
        [TestCase("lance-a-bobine")]
        [TestCase("masse-de-ferraille")]
        public void LaTraceDeChaqueArmeSOuvrePendantLElanEtALaPorteeDeLArme(string arme)
        {
            Porter(arme);
            var attaque = controle.Automate.Arme;
            Assert.That(arme == null ? attaque.genre == null : attaque.genre != null, Is.True, "l'arme portée n'est pas celle voulue : le test ne prouve rien");
            var releve = SuivreLAttaque();
            var elan = releve.Where(x => x.etat == EtatDuHeros.Elan).ToList();
            var coup = releve.Where(x => x.etat == EtatDuHeros.Coup).ToList();
            var apres = releve.Where(x => x.etat == EtatDuHeros.Recuperation).ToList();
            Assert.That(elan.Count, Is.GreaterThan(3), "l'élan n'a pas été suivi : le relevé ne prouve rien");
            Assert.That(coup, Is.Not.Empty);
            Assert.That(apres, Is.Not.Empty);

            for (int i = 1; i < elan.Count; i++)
                Assert.That(elan[i].trace, Is.GreaterThan(elan[i - 1].trace), "la trace ne grandit pas pendant l'élan, à l'image " + i);
            float portee = EffetsDuHeros.RayonDessine(attaque.portee, r);
            Assert.That(coup.Select(x => x.trace), Has.All.EqualTo(portee).Within(TOLERANCE), "pendant le coup, la trace n'a pas la portée de l'arme");
            Assert.That(apres.Select(x => x.trace), Has.All.EqualTo(0), "la trace reste pendant la récupération");
            Assert.That(effets.TraceVisible, Is.False, "la trace reste allumée, le héros redevenu libre");
            foreach (var image in releve)
            {
                Assert.That(image.trace, Is.LessThanOrEqualTo(r.tailleMaximaleDesEffets + TOLERANCE), "la trace dépasse la taille maximale pendant " + image.etat);
                Assert.That(image.opacite, Is.LessThanOrEqualTo(r.opaciteMaximaleDesEffets + TOLERANCE), "la trace dépasse l'opacité maximale pendant " + image.etat);
            }
            Assert.That(releve.Any(x => x.opacite > 0), Is.True, "la trace ne s'est jamais vue : le relevé ne prouve rien");

            // Le maillage : à la portée de l'arme, dans son demi-angle de part et d'autre de z, à plat, de la matière des
            // effets ; la trace regarde où le héros frappe.
            var sommets = effets.MaillageDeLaTrace.vertices;
            Assert.That(sommets.Max(s => s.magnitude), Is.EqualTo(portee).Within(1e-3), "la trace n'a pas la portée de l'arme");
            Assert.That(sommets.Skip(1).Max(s => Vector3.Angle(Vector3.forward, s)), Is.EqualTo(attaque.demiAngle).Within(0.5f), "la trace n'a pas l'angle de l'arme");
            foreach (var normale in effets.MaillageDeLaTrace.normals) Assert.That(normale, Is.EqualTo(Vector3.up));
            Assert.That(effets.RenduDeLaTrace.sharedMaterial, Is.SameAs(matiere));
        }

        // La trace suit l'arme d'un coup à l'autre : un éventail court sans arme, puis le large éventail de la masse, puis le
        // trait fin et long de l'estoc ; elle regarde où le héros frappe.
        [Test]
        public void LaTraceSuitLArmeDUnCoupALAutre()
        {
            var attendus = new List<(string arme, float portee, float angle)>();
            foreach (var arme in new[] { (string)null, "masse-de-ferraille", "lance-a-bobine" })
            {
                Porter(arme);
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.right), Is.True);
                // L'arme se pose sur l'automate à la pression : l'attaque en cours est celle de l'arme portée.
                var a = controle.Automate.AttaqueEnCours;
                Assert.That(a.genre, Is.SameAs(controle.Genre), (arme ?? "sans arme") + " : l'attaque partie n'est pas celle de l'arme portée");
                controle.Avancer(a.elan + a.coup / 2);
                effets.Actualiser();
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Coup));
                Assert.That(effets.TraceVisible, Is.True, (arme ?? "sans arme") + " : la trace ne se voit pas pendant le coup");
                Assert.That(Vector3.Angle(effets.transform.forward, Vector3.right), Is.LessThan(0.1f), "la trace ne regarde pas où le héros frappe");
                var sommets = effets.MaillageDeLaTrace.vertices;
                attendus.Add((arme, sommets.Max(s => s.magnitude), sommets.Skip(1).Max(s => Vector3.Angle(Vector3.forward, s))));
                Assert.That(attendus[attendus.Count - 1].portee, Is.EqualTo(EffetsDuHeros.RayonDessine(a.portee, r)).Within(1e-3), (arme ?? "sans arme") + " : la trace garde la portée d'une autre arme");
                Assert.That(attendus[attendus.Count - 1].angle, Is.EqualTo(a.demiAngle).Within(0.5f), (arme ?? "sans arme") + " : la trace garde l'angle d'une autre arme");
                for (int i = 0; i < 2000 && controle.Automate.Etat != EtatDuHeros.Libre; i++) controle.Avancer(PAS);
            }
            Assert.That(attendus.Select(x => x.angle).Distinct().Count(), Is.EqualTo(3), "les trois armes n'ont pas trois traces différentes : le test ne prouve rien");
        }

        // Un coup coupé par le dash éteint sa trace, à l'image même.
        [TestCase(null)]
        [TestCase("masse-de-ferraille")]
        public void UnCoupCoupeParLeDashEteintSaTrace(string arme)
        {
            Porter(arme);
            var a = controle.Automate.Arme;
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            controle.Avancer(a.elan / 2);
            effets.Actualiser();
            Assert.That(effets.TraceVisible, Is.True, "la trace ne se voit pas pendant l'élan : le test ne prouve rien");
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash ne coupe pas l'attaque");
            effets.Actualiser();
            Assert.That(effets.TraceVisible, Is.False, "le coup coupé garde sa trace");
            Assert.That(effets.RenduDeLaTrace.enabled, Is.False, "le coup coupé garde sa trace allumée");
            Assert.That(effets.RayonDeLaTrace, Is.EqualTo(0));
        }

        [Test]
        public void LEventailSOuvrePendantLElanDeLaSpecialeEtResteEntierPendantSonCoup()
        {
            var releve = Suivre(ActionDuHeros.Speciale);
            var elan = releve.Where(x => x.etat == EtatDuHeros.ElanDeLaSpeciale).ToList();
            var coup = releve.Where(x => x.etat == EtatDuHeros.CoupDeLaSpeciale).ToList();
            var apres = releve.Where(x => x.etat == EtatDuHeros.RecuperationDeLaSpeciale).ToList();
            Assert.That(elan.Count, Is.GreaterThan(10), "l'élan de la spéciale n'a pas été suivi : le relevé ne prouve rien");
            Assert.That(coup, Is.Not.Empty);
            Assert.That(apres, Is.Not.Empty);

            // L'élan se lit : l'éventail grandit d'image en image, du héros jusqu'à la portée.
            for (int i = 1; i < elan.Count; i++)
                Assert.That(elan[i].eventail, Is.GreaterThan(elan[i - 1].eventail), "l'éventail ne grandit pas pendant l'élan, à l'image " + i);
            Assert.That(elan[1].eventail, Is.LessThan(r.porteeDeLaSpeciale / 5), "l'éventail est déjà grand au début de l'élan");
            Assert.That(coup.Select(x => x.eventail), Has.All.EqualTo(r.porteeDeLaSpeciale).Within(TOLERANCE), "pendant le coup, l'éventail n'a pas la portée de la spéciale");
            Assert.That(apres.Select(x => x.eventail), Has.All.EqualTo(0), "l'éventail reste après le coup");
            Assert.That(releve.Select(x => x.onde), Has.All.EqualTo(0), "la spéciale allume l'onde de l'ultime");
            Assert.That(effets.EventailVisible, Is.False, "l'éventail reste allumé, le héros redevenu libre");
        }

        [Test]
        public void LEventailALAngleEtLaPorteeDeLaSpecialeEtRegardeOuLeHerosFrappe()
        {
            Assert.That(controle.Commander(ActionDuHeros.Speciale, Vector2.right), Is.True);
            controle.Avancer(r.dureeDeLElanDeLaSpeciale + r.dureeDuCoupDeLaSpeciale / 2);
            effets.Actualiser();
            Assert.That(effets.EventailVisible, Is.True);
            Assert.That(Vector3.Angle(effets.transform.forward, Vector3.right), Is.LessThan(0.1f), "l'éventail ne regarde pas où le héros frappe");

            // Le maillage : tous ses sommets à la portée au plus, et dans l'angle de la spéciale de part et d'autre de z.
            var sommets = effets.MaillageDeLEventail.vertices;
            Assert.That(sommets.Length, Is.GreaterThan(3));
            Assert.That(sommets.Max(s => s.magnitude), Is.EqualTo(r.porteeDeLaSpeciale).Within(1e-3));
            Assert.That(sommets.Skip(1).Max(s => Vector3.Angle(Vector3.forward, s)), Is.EqualTo(r.demiAngleDeLaSpeciale).Within(0.5f), "l'éventail n'a pas l'angle de la spéciale");
            foreach (var normale in effets.MaillageDeLEventail.normals) Assert.That(normale, Is.EqualTo(Vector3.up));
            Assert.That(effets.RenduDeLEventail.sharedMaterial, Is.SameAs(matiere));
        }

        [Test]
        public void LOndeGranditPendantLElanDeLUltimeEtResteEntierePendantSonCoup()
        {
            var releve = Suivre(ActionDuHeros.Ultime);
            var elan = releve.Where(x => x.etat == EtatDuHeros.ElanDeLUltime).ToList();
            var coup = releve.Where(x => x.etat == EtatDuHeros.CoupDeLUltime).ToList();
            Assert.That(elan.Count, Is.GreaterThan(10), "l'élan de l'ultime n'a pas été suivi : le relevé ne prouve rien");
            Assert.That(coup, Is.Not.Empty);
            for (int i = 1; i < elan.Count; i++)
                Assert.That(elan[i].onde, Is.GreaterThan(elan[i - 1].onde), "l'onde ne grandit pas pendant l'élan, à l'image " + i);
            Assert.That(coup.Select(x => x.onde), Has.All.EqualTo(r.rayonDeLUltime).Within(TOLERANCE), "pendant le coup, l'onde n'a pas le rayon de l'ultime");
            Assert.That(releve.Select(x => x.eventail), Has.All.EqualTo(0), "l'ultime allume l'éventail de la spéciale");
            // L'onde est un anneau entier autour du héros : son bord extérieur au rayon de l'ultime, large de son épaisseur.
            var bornes = effets.MaillageDeLOnde.bounds;
            Assert.That(bornes.extents.x, Is.EqualTo(r.rayonDeLUltime).Within(0.05f));
            Assert.That(bornes.extents.z, Is.EqualTo(r.rayonDeLUltime).Within(0.05f));
            var rayons = effets.MaillageDeLOnde.vertices.Select(s => s.magnitude).ToList();
            Assert.That(rayons.Max(), Is.EqualTo(r.rayonDeLUltime).Within(1e-3));
            Assert.That(rayons.Min(), Is.EqualTo(r.rayonDeLUltime - r.epaisseurDeLOnde).Within(1e-3), "l'onde n'est pas un anneau de son épaisseur : elle couvrirait le sol");
            Assert.That(r.epaisseurDeLOnde, Is.LessThan(r.rayonDeLUltime / 4), "l'anneau de l'onde est si large qu'il couvre le sol");
        }

        // ------------------------------- la traînée du dash

        // L'écart toléré, en mètres, entre une longueur dessinée et une distance mesurée sur les positions du héros.
        const float ECART_DE_LA_TRAINEE = 1e-3f;

        // Presse le dash vers +x, stick poussé ; rend le point d'où il part.
        Vector3 Dasher()
        {
            controle.Automate.Diriger(Vector2.right);
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash est refusé");
            return controle.transform.position;
        }

        // Fait passer le dash en cours jusqu'à sa fin, image par image.
        void FinirLeDash()
        {
            for (int i = 0; i < 2000 && controle.Automate.Etat == EtatDuHeros.Dash; i++) controle.Avancer(PAS);
            Assert.That(controle.Automate.Etat, Is.Not.EqualTo(EtatDuHeros.Dash), "le dash ne finit pas : le test ne prouve rien");
        }

        // La distance entre deux points, dans le plan du sol.
        static float AuSol(Vector3 a, Vector3 b) => new Vector2(b.x - a.x, b.z - a.z).magnitude;

        // La couleur que la traînée a posée sur son rendu.
        Color CouleurDeLaTrainee()
        {
            var bloc = new MaterialPropertyBlock();
            effets.RenduDeLaTrainee.GetPropertyBlock(bloc);
            return bloc.GetColor(Shader.PropertyToID("_BaseColor"));
        }

        // Au repos, la traînée est fabriquée et cachée : aucun dash n'est parti.
        [Test]
        public void AuReposLaTraineeEstCachee()
        {
            effets.Actualiser();
            Assert.That(effets.RenduDeLaTrainee, Is.Not.Null, "la traînée du dash n'est pas fabriquée");
            Assert.That(effets.TraineeVisible, Is.False);
            Assert.That(effets.RenduDeLaTrainee.enabled, Is.False, "la traînée est allumée au repos");
            Assert.That(effets.OpaciteDeLaTrainee, Is.EqualTo(0));
            Assert.That(effets.LongueurDeLaTrainee, Is.EqualTo(0));
            Assert.That(controle.DepuisLaFinDuDash, Is.EqualTo(-1), "un dash est compté avant d'être parti");
            controle.Avancer(PAS);
            effets.Actualiser();
            Assert.That(effets.TraineeVisible, Is.False, "la traînée se voit sans dash");
        }

        // Rouge d'abord : pendant le dash, la traînée est visible, va du départ au héros, à la hauteur des effets, pleine à
        // l'opacité plafonnée ; aucun autre effet ne s'allume avec elle.
        [Test]
        public void PendantLeDashLaTraineeVaDuDepartAuHerosPleineEtALaHauteurDesEffets()
        {
            var depart = Dasher();
            int images = 0;
            for (int i = 0; i < 2000 && controle.Automate.Etat == EtatDuHeros.Dash; i++)
            {
                controle.Avancer(PAS);
                effets.Actualiser();
                var ici = controle.transform.position;
                string quand = " à l'image " + i + " du dash";
                Assert.That(effets.TraineeVisible, Is.True, "la traînée ne se voit pas" + quand);
                Assert.That(effets.RenduDeLaTrainee.enabled, Is.True, "le rendu de la traînée est éteint" + quand);
                Assert.That(effets.LongueurDeLaTrainee, Is.EqualTo(AuSol(depart, ici)).Within(ECART_DE_LA_TRAINEE), "la traînée n'a pas la longueur du dash parcouru" + quand);
                Assert.That(effets.OpaciteDeLaTrainee, Is.EqualTo(EffetsDuHeros.OpaciteDessinee(r)).Within(TOLERANCE), "la traînée n'est pas pleine" + quand);
                Assert.That(effets.OpaciteDeLaTrainee, Is.LessThanOrEqualTo(r.opaciteMaximaleDesEffets + TOLERANCE), "la traînée dépasse l'opacité maximale" + quand);
                Assert.That(effets.RenduDeLaTrainee.transform.position.y - controle.Corps.bounds.min.y, Is.EqualTo(r.hauteurDesEffets).Within(TOLERANCE), "la traînée n'est pas à la hauteur des effets" + quand);
                Assert.That(effets.TraceVisible || effets.EventailVisible || effets.OndeVisible, Is.False, "la traînée allume un autre effet" + quand);
                Assert.That(effets.Opacite, Is.EqualTo(0), "la traînée est comptée dans l'opacité des autres effets" + quand);
                images++;
            }
            Assert.That(images, Is.GreaterThan(5), "le dash n'a pas été suivi : le test ne prouve rien");
            Assert.That(effets.LongueurDeLaTrainee, Is.GreaterThan(r.distanceDuDash / 2), "la traînée est bien plus courte que le dash");
        }

        // Rouge d'abord : après le dash, la traînée garde sa longueur, sa pleine opacité d'abord, puis son opacité décroît
        // strictement à chaque image jusqu'à 0 ; elle est cachée au bout de sa durée.
        [Test]
        public void ApresLeDashLaTraineeSEteintEnSaDureeDUneOpaciteQuiDecroit()
        {
            var depart = Dasher();
            FinirLeDash();
            float duree = r.dureeDeLaTraineeDuDash;
            var fin = controle.FinDuDash;
            var opacites = new List<float>();
            for (int i = 0; i < 2000 && controle.DepuisLaFinDuDash < duree; i++)
            {
                effets.Actualiser();
                string quand = " à " + controle.DepuisLaFinDuDash + " s après le dash";
                Assert.That(effets.TraineeVisible, Is.True, "la traînée s'éteint avant sa durée" + quand);
                Assert.That(effets.LongueurDeLaTrainee, Is.EqualTo(AuSol(depart, fin)).Within(ECART_DE_LA_TRAINEE), "la traînée change de longueur après le dash" + quand);
                Assert.That(effets.OpaciteDeLaTrainee, Is.EqualTo(EffetsDuHeros.OpaciteDessinee(r) * (1 - controle.DepuisLaFinDuDash / duree)).Within(TOLERANCE), "l'opacité de la traînée ne suit pas son extinction" + quand);
                Assert.That(effets.OpaciteDeLaTrainee, Is.LessThanOrEqualTo(r.opaciteMaximaleDesEffets + TOLERANCE), "la traînée dépasse l'opacité maximale" + quand);
                opacites.Add(effets.OpaciteDeLaTrainee);
                controle.Avancer(PAS);
            }
            Assert.That(opacites.Count, Is.GreaterThan(10), "l'extinction n'a pas été suivie : le test ne prouve rien");
            Assert.That(opacites[0], Is.EqualTo(EffetsDuHeros.OpaciteDessinee(r)).Within(TOLERANCE), "la traînée n'est pas pleine à la fin du dash");
            for (int i = 1; i < opacites.Count; i++)
                Assert.That(opacites[i], Is.LessThan(opacites[i - 1]), "l'opacité de la traînée ne décroît pas, à l'image " + i + " après le dash");

            effets.Actualiser();
            Assert.That(effets.TraineeVisible, Is.False, "la traînée reste après sa durée");
            Assert.That(effets.RenduDeLaTrainee.enabled, Is.False);
            Assert.That(effets.OpaciteDeLaTrainee, Is.EqualTo(0));
            Assert.That(effets.LongueurDeLaTrainee, Is.EqualTo(0));
        }

        // La durée vient de la donnée : une durée de traînée doublée la garde visible à la durée livrée, et l'éteint à la sienne.
        [Test]
        public void LaDureeDeLaTraineeVientDeLaDonnee()
        {
            float livree = r.dureeDeLaTraineeDuDash;
            r.dureeDeLaTraineeDuDash = livree * 2;
            Dasher();
            FinirLeDash();
            for (int i = 0; i < 2000 && controle.DepuisLaFinDuDash < livree; i++) controle.Avancer(PAS);
            Assert.That(controle.DepuisLaFinDuDash, Is.GreaterThanOrEqualTo(livree), "le temps après le dash n'a pas passé la durée livrée : le test ne prouve rien");
            effets.Actualiser();
            Assert.That(effets.TraineeVisible, Is.True, "la traînée s'éteint à la durée livrée malgré une durée doublée");
            Assert.That(effets.OpaciteDeLaTrainee, Is.GreaterThan(0));
            for (int i = 0; i < 2000 && controle.DepuisLaFinDuDash < r.dureeDeLaTraineeDuDash; i++) controle.Avancer(PAS);
            effets.Actualiser();
            Assert.That(effets.TraineeVisible, Is.False, "la traînée reste après sa durée doublée");
        }

        // Un dash coupé par une attaque : la traînée s'arrête où le héros était à la coupe, même quand le coup l'avance
        // plus loin, puis s'éteint en sa durée.
        [Test]
        public void UnDashCoupeParUneAttaqueLaisseLaTraineeOuLeHerosEtaitPuisLEteint()
        {
            var depart = Dasher();
            for (int i = 0; i < 5; i++) controle.Avancer(PAS);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Dash), "le dash est fini avant la coupe : le test ne prouve rien");
            var coupe = controle.transform.position;
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.right), Is.True, "l'attaque ne coupe pas le dash");
            Assert.That(controle.Automate.AttaqueEnCours.duDash, Is.True, "l'attaque pressée pendant le dash n'est pas le coup de dash");
            Assert.That(controle.Automate.AttaqueEnCours.avancee, Is.GreaterThan(0), "le coup de dash n'avance pas le héros : le test ne prouve rien");

            float duree = r.dureeDeLaTraineeDuDash;
            float longueur = AuSol(depart, coupe);
            var opacites = new List<float>();
            for (int i = 0; i < 2000; i++)
            {
                controle.Avancer(PAS);
                effets.Actualiser();
                if (controle.DepuisLaFinDuDash >= duree) break;
                string quand = " à " + controle.DepuisLaFinDuDash + " s après la coupe";
                Assert.That(effets.TraineeVisible, Is.True, "la traînée s'éteint avant sa durée" + quand);
                Assert.That(effets.LongueurDeLaTrainee, Is.EqualTo(longueur).Within(ECART_DE_LA_TRAINEE), "la traînée ne s'arrête pas où le héros était à la coupe" + quand);
                opacites.Add(effets.OpaciteDeLaTrainee);
            }
            Assert.That(AuSol(coupe, controle.transform.position), Is.GreaterThan(longueur / 10), "le héros n'a pas avancé après la coupe : le test ne prouve rien");
            Assert.That(opacites.Count, Is.GreaterThan(10), "l'extinction n'a pas été suivie : le test ne prouve rien");
            for (int i = 1; i < opacites.Count; i++)
                Assert.That(opacites[i], Is.LessThan(opacites[i - 1]), "l'opacité de la traînée ne décroît pas après la coupe, à l'image " + i);
            Assert.That(effets.TraineeVisible, Is.False, "la traînée reste après sa durée");
            Assert.That(effets.OpaciteDeLaTrainee, Is.EqualTo(0));
        }

        // La bande : plate, face vers le haut, de la largeur de la donnée, centrée sur l'axe du dash, du départ jusqu'au héros,
        // à la hauteur des effets ; une largeur doublée dans la donnée la double.
        [Test]
        public void LaTraineeEstUneBandePlateDeLaLargeurDeLaDonneeSurLAxeDuDash()
        {
            var depart = Dasher();
            for (int i = 0; i < 10; i++) controle.Avancer(PAS);
            effets.Actualiser();
            Assert.That(effets.TraineeVisible, Is.True, "la traînée ne se voit pas : le test ne prouve rien");

            var maillage = effets.MaillageDeLaTrainee;
            var sommets = maillage.vertices;
            var triangles = maillage.triangles;
            Assert.That(triangles.Length, Is.GreaterThanOrEqualTo(3), "le maillage de la traînée n'a pas de triangle");
            foreach (var normale in maillage.normals) Assert.That(normale, Is.EqualTo(Vector3.up));
            for (int i = 0; i + 2 < triangles.Length; i += 3)
                Assert.That(Vector3.Cross(sommets[triangles[i + 1]] - sommets[triangles[i]], sommets[triangles[i + 2]] - sommets[triangles[i]]).y, Is.GreaterThan(0), "un triangle de la traînée ne fait pas face vers le haut");
            Assert.That(effets.RenduDeLaTrainee.sharedMaterial, Is.SameAs(matiere));

            var ici = controle.transform.position;
            var objet = effets.RenduDeLaTrainee.transform;
            var monde = sommets.Select(s => objet.TransformPoint(s)).ToList();
            Assert.That(monde.Min(s => s.x), Is.EqualTo(depart.x).Within(ECART_DE_LA_TRAINEE), "la traînée ne part pas du départ du dash");
            Assert.That(monde.Max(s => s.x), Is.EqualTo(ici.x).Within(ECART_DE_LA_TRAINEE), "la traînée n'arrive pas au héros");
            Assert.That(monde.Max(s => s.z) - monde.Min(s => s.z), Is.EqualTo(r.largeurDeLaTraineeDuDash).Within(ECART_DE_LA_TRAINEE), "la traînée n'a pas la largeur de la donnée");
            Assert.That((monde.Max(s => s.z) + monde.Min(s => s.z)) / 2, Is.EqualTo(depart.z).Within(ECART_DE_LA_TRAINEE), "la traînée n'est pas centrée sur l'axe du dash");
            Assert.That(monde.Select(s => s.y), Has.All.EqualTo(controle.Corps.bounds.min.y + r.hauteurDesEffets).Within(TOLERANCE), "la traînée n'est pas à plat à la hauteur des effets");

            float largeur = r.largeurDeLaTraineeDuDash;
            r.largeurDeLaTraineeDuDash = largeur * 2;
            effets.Actualiser();
            monde = sommets.Select(s => objet.TransformPoint(s)).ToList();
            Assert.That(monde.Max(s => s.z) - monde.Min(s => s.z), Is.EqualTo(largeur * 2).Within(ECART_DE_LA_TRAINEE), "la largeur de la traînée ne vient pas de la donnée");
        }

        // Le contrôle retient d'où le dash part, où le héros en est, et le temps de l'image passé depuis, arrêt sur image
        // compris ; la relance l'oublie.
        [Test]
        public void LeControleRetientLeDepartLaFinEtLeTempsDuDash()
        {
            Assert.That(controle.DepuisLaFinDuDash, Is.EqualTo(-1), "un dash est compté avant d'être parti");
            controle.Avancer(PAS);
            Assert.That(controle.DepuisLaFinDuDash, Is.EqualTo(-1), "le temps court sans dash");

            var depart = Dasher();
            Assert.That(controle.DepartDuDash, Is.EqualTo(depart));
            Assert.That(controle.FinDuDash, Is.EqualTo(depart));
            Assert.That(controle.DepuisLaFinDuDash, Is.EqualTo(0), "le temps ne part pas de 0 à la pression du dash");
            controle.Avancer(PAS);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Dash));
            Assert.That(controle.DepartDuDash, Is.EqualTo(depart), "le départ du dash bouge pendant le dash");
            Assert.That(controle.FinDuDash, Is.EqualTo(controle.transform.position), "la fin du dash ne suit pas le héros pendant le dash");
            Assert.That(controle.FinDuDash, Is.Not.EqualTo(depart), "le héros n'a pas bougé : le test ne prouve rien");
            Assert.That(controle.DepuisLaFinDuDash, Is.EqualTo(0), "le temps court pendant le dash");

            FinirLeDash();
            var fin = controle.FinDuDash;
            Assert.That(controle.DepuisLaFinDuDash, Is.EqualTo(0), "l'image qui finit le dash n'est pas encore passée");
            controle.Avancer(PAS);
            Assert.That(controle.DepuisLaFinDuDash, Is.EqualTo(PAS).Within(TOLERANCE));
            Assert.That(controle.FinDuDash, Is.EqualTo(fin), "la fin du dash bouge après le dash");

            // Le temps de la traînée est celui de l'image : l'arrêt sur image ne le filtre pas.
            controle.Arret.Declencher(1);
            float avant = controle.DepuisLaFinDuDash;
            controle.Avancer(PAS);
            Assert.That(controle.Arret.EnCours, Is.True, "l'arrêt sur image est fini : le test ne prouve rien");
            Assert.That(controle.DepuisLaFinDuDash, Is.EqualTo(avant + PAS).Within(TOLERANCE), "l'arrêt sur image filtre le temps de la traînée");

            controle.Relever(AILLEURS + Vector3.up, Quaternion.identity);
            Assert.That(controle.DepuisLaFinDuDash, Is.EqualTo(-1), "la relance garde le dash");
            effets.Actualiser();
            Assert.That(effets.TraineeVisible, Is.False, "la traînée reste après la relance");
        }

        // Un dash gardé, qui part à la fin du précédent, pose son départ là où le héros est une fois le pas fait : à de gros
        // pas, le héros marche encore après la fin du premier dash dans le pas où le second part.
        [Test]
        public void UnDashGardeLaisseSonDepartOuLeHerosEstQuandIlPart()
        {
            const float PAS_LONG = 0.055f;
            var premier = Dasher();
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.False, "un dash pressé pendant le dash part");
            Assert.That(controle.Appui.Garde, Is.True, "le dash pressé pendant le dash n'est pas gardé : le test ne prouve rien");
            for (int i = 0; i < 2000 && controle.Appui.Garde; i++) controle.Avancer(PAS_LONG);
            Assert.That(controle.Appui.Garde, Is.False, "le dash gardé ne part pas : le test ne prouve rien");
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Dash), "le dash gardé n'a pas lancé un dash");
            Assert.That(Vector3.Distance(controle.DepartDuDash, controle.transform.position), Is.LessThan(ECART_DE_LA_TRAINEE), "le dash gardé ne part pas d'où le héros est");
            Assert.That(AuSol(premier, controle.DepartDuDash), Is.GreaterThan(r.distanceDuDash / 2), "le départ du dash gardé reste celui du premier dash");
            Assert.That(controle.DepuisLaFinDuDash, Is.EqualTo(0));
        }

        // ------------------------------- les plafonds

        // Rouge d'abord : à aucune image de la spéciale ni de l'ultime, un effet ne dépasse sa taille ni son opacité
        // maximales.
        [TestCase(ActionDuHeros.Speciale)]
        [TestCase(ActionDuHeros.Ultime)]
        public void AAucuneImageUnEffetNeDepasseSaTailleNiSonOpaciteMaximales(ActionDuHeros action)
        {
            Assert.That(r.tailleMaximaleDesEffets, Is.GreaterThan(0), "le plafond de taille n'est pas réglé");
            Assert.That(r.opaciteMaximaleDesEffets, Is.InRange(0.01f, 0.99f), "le plafond d'opacité n'atténue rien, ou éteint tout");
            var releve = Suivre(action);
            Assert.That(releve.Count, Is.GreaterThan(20), "le geste n'a pas été suivi : le relevé ne prouve rien");
            Assert.That(releve.Any(x => x.opacite > 0), Is.True, "aucun effet ne s'est vu : le relevé ne prouve rien");
            foreach (var image in releve)
            {
                Assert.That(Mathf.Max(image.eventail, image.onde), Is.LessThanOrEqualTo(r.tailleMaximaleDesEffets + TOLERANCE), "un effet dépasse la taille maximale pendant " + image.etat);
                Assert.That(image.opacite, Is.LessThanOrEqualTo(r.opaciteMaximaleDesEffets + TOLERANCE), "un effet dépasse l'opacité maximale pendant " + image.etat);
            }
        }

        // Une portée et une couleur au-delà des plafonds, dans la donnée, sont ramenées dessous : les effets ne suivent
        // plus le coup, ils s'arrêtent au plafond.
        [Test]
        public void UnePorteeOuUneOpaciteAuDelaDuPlafondEstRameneeDessous()
        {
            r.tailleMaximaleDesEffets = 3;
            r.opaciteMaximaleDesEffets = 0.2f;
            r.rayonDeLUltime = 9;
            r.porteeDeLaSpeciale = 5;
            r.couleurDesEffets = new Color(0.7f, 0.9f, 1, 0.95f);
            Assert.That(EffetsDuHeros.RayonDessine(r.rayonDeLUltime, r), Is.EqualTo(3));
            Assert.That(EffetsDuHeros.RayonDessine(1.5f, r), Is.EqualTo(1.5f), "un effet plus petit que le plafond est agrandi");
            Assert.That(EffetsDuHeros.OpaciteDessinee(r), Is.EqualTo(0.2f).Within(TOLERANCE));

            foreach (var action in new[] { ActionDuHeros.Speciale, ActionDuHeros.Ultime })
            {
                var releve = Suivre(action);
                Assert.That(releve.Max(x => Mathf.Max(x.eventail, x.onde)), Is.EqualTo(3).Within(TOLERANCE), action + " : l'effet ne s'arrête pas au plafond de taille");
                Assert.That(releve.Max(x => x.opacite), Is.EqualTo(0.2f).Within(TOLERANCE), action + " : l'effet ne s'arrête pas au plafond d'opacité");
            }
            Assert.That(effets.MaillageDeLOnde.bounds.extents.x, Is.LessThanOrEqualTo(3 + 0.01f), "le maillage de l'onde dépasse le plafond");
        }

        // Le contrôle des plafonds sait échouer : sans plafond (un plafond porté très haut), l'onde suit le rayon de
        // l'ultime et dépasse l'ancien plafond.
        [Test]
        public void SansPlafondLOndeDepasseraitLaTailleMaximaleLivree()
        {
            float plafond = r.tailleMaximaleDesEffets;
            r.rayonDeLUltime = plafond * 2;
            r.tailleMaximaleDesEffets = plafond * 10;
            var releve = Suivre(ActionDuHeros.Ultime);
            Assert.That(releve.Max(x => x.onde), Is.GreaterThan(plafond), "une onde deux fois plus grande que le plafond livré ne le dépasse pas : la preuve ne sait pas échouer");
        }

        [Test]
        public void LaCouleurDessineeEstCelleDesReglagesASonOpacitePlafonnee()
        {
            Assert.That(controle.Commander(ActionDuHeros.Speciale, Vector2.up), Is.True);
            controle.Avancer(r.dureeDeLElanDeLaSpeciale / 2);
            effets.Actualiser();
            var bloc = new MaterialPropertyBlock();
            effets.RenduDeLEventail.GetPropertyBlock(bloc);
            var couleur = bloc.GetColor(Shader.PropertyToID("_BaseColor"));
            Assert.That(couleur.a, Is.EqualTo(EffetsDuHeros.OpaciteDessinee(r)).Within(TOLERANCE));
            Assert.That(new Color(couleur.r, couleur.g, couleur.b), Is.EqualTo(new Color(r.couleurDesEffets.r, r.couleurDesEffets.g, r.couleurDesEffets.b)));
        }

        // ------------------------------- ils ne masquent jamais une attaque ennemie

        [Test]
        public void LesEffetsPassentSousLesZonesDuDangerDeChaqueTypeDEnnemi()
        {
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            Assert.That(catalogue.types, Is.Not.Empty);
            foreach (var type in catalogue.types)
                Assert.That(r.hauteurDesEffets, Is.LessThan(type.hauteurDeLaZone), "les effets du héros se dessinent au-dessus de la zone du " + type.type);
            Assert.That(r.hauteurDesEffets, Is.GreaterThan(0), "les effets se confondent avec le sol");

            effets.Actualiser();
            Assert.That(effets.transform.position.y, Is.EqualTo(controle.Corps.bounds.min.y + r.hauteurDesEffets).Within(TOLERANCE), "les effets ne sont pas à leur hauteur au-dessus des pieds du héros");
        }

        [Test]
        public void LaMatiereDesEffetsEstFroideTransparenteEtDessineeAvantCelleDuDanger()
        {
            var danger = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DU_DANGER);
            Assert.That(danger, Is.Not.Null);
            Assert.That(matiere.renderQueue, Is.LessThan(danger.renderQueue), "la matière des effets du héros se dessine par-dessus celle du danger");
            Assert.That(matiere.renderQueue, Is.GreaterThan(2500), "la matière des effets n'est pas transparente");
            var couleur = matiere.GetColor("_BaseColor");
            Assert.That(couleur.a, Is.LessThanOrEqualTo(r.opaciteMaximaleDesEffets + TOLERANCE), "la matière est plus opaque que le plafond");
            Assert.That(CouleurDuDangerTests.DansLaFamilleDuDanger(couleur, danger.GetColor("_BaseColor")), Is.False, "la matière des effets est de la couleur du danger");
            Assert.That(CouleurDuDangerTests.DansLaFamilleDuDanger(r.couleurDesEffets, danger.GetColor("_BaseColor")), Is.False, "la couleur des effets est celle du danger");
            Assert.That(r.couleurDesEffets.b, Is.GreaterThan(r.couleurDesEffets.r), "la couleur des effets n'est pas froide");
        }

        // La traînée passe sous la zone du danger de chaque type d'ennemi et du boss : sa hauteur est celle des effets,
        // avec la matière des effets (celle qui se dessine avant le danger), froide, sous le plafond d'opacité.
        [Test]
        public void LaTraineePasseSousLesZonesDuDangerDeChaqueTypeDEnnemi()
        {
            var danger = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DU_DANGER);
            Assert.That(danger, Is.Not.Null);
            Dasher();
            for (int i = 0; i < 5; i++) controle.Avancer(PAS);
            effets.Actualiser();
            Assert.That(effets.TraineeVisible, Is.True, "la traînée ne se voit pas : le test ne prouve rien");

            float hauteur = effets.RenduDeLaTrainee.transform.position.y - controle.Corps.bounds.min.y;
            Assert.That(hauteur, Is.GreaterThan(0), "la traînée se confond avec le sol");
            Assert.That(hauteur, Is.EqualTo(r.hauteurDesEffets).Within(TOLERANCE), "la traînée n'est pas à la hauteur des effets");
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            Assert.That(catalogue.types, Is.Not.Empty);
            foreach (var type in catalogue.types)
                Assert.That(hauteur, Is.LessThan(type.hauteurDeLaZone), "la traînée se dessine au-dessus de la zone du " + type.type);
            Assert.That(catalogue.boss, Is.Not.Null, "le catalogue n'a pas de boss : le test ne prouve rien");
            Assert.That(hauteur, Is.LessThan(catalogue.boss.hauteurDeLaZone), "la traînée se dessine au-dessus de la zone du boss");

            Assert.That(effets.RenduDeLaTrainee.sharedMaterial, Is.SameAs(matiere), "la traînée n'a pas la matière des effets");
            Assert.That(effets.RenduDeLaTrainee.sharedMaterial.renderQueue, Is.LessThan(danger.renderQueue), "la traînée se dessine par-dessus la zone du danger");

            var couleur = CouleurDeLaTrainee();
            Assert.That(new Color(couleur.r, couleur.g, couleur.b), Is.EqualTo(new Color(r.couleurDesEffets.r, r.couleurDesEffets.g, r.couleurDesEffets.b)), "la traînée n'a pas la couleur des effets");
            Assert.That(couleur.b, Is.GreaterThan(couleur.r), "la traînée n'est pas froide");
            Assert.That(CouleurDuDangerTests.DansLaFamilleDuDanger(couleur, danger.GetColor("_BaseColor")), Is.False, "la traînée est de la couleur du danger");
            Assert.That(couleur.a, Is.EqualTo(effets.OpaciteDeLaTrainee).Within(TOLERANCE), "l'alpha posé n'est pas l'opacité de la traînée");
            Assert.That(couleur.a, Is.LessThanOrEqualTo(r.opaciteMaximaleDesEffets + TOLERANCE), "la traînée est plus opaque que le plafond");
        }

        // Le plafond d'opacité tient : une couleur des effets opaque dans la donnée ne rend pas la traînée plus opaque que
        // `opaciteMaximaleDesEffets`, pendant le dash comme après.
        [Test]
        public void UneCouleurOpaqueNeRendPasLaTraineePlusOpaqueQueLePlafond()
        {
            r.couleurDesEffets = new Color(0.7f, 0.9f, 1, 1);
            Assert.That(r.opaciteMaximaleDesEffets, Is.InRange(0.01f, 0.99f), "le plafond d'opacité n'atténue rien : le test ne prouve rien");
            Dasher();
            float plus = 0;
            for (int i = 0; i < 2000 && controle.DepuisLaFinDuDash < r.dureeDeLaTraineeDuDash; i++)
            {
                controle.Avancer(PAS);
                effets.Actualiser();
                if (!effets.TraineeVisible) continue;
                plus = Mathf.Max(plus, effets.OpaciteDeLaTrainee);
                Assert.That(effets.OpaciteDeLaTrainee, Is.LessThanOrEqualTo(r.opaciteMaximaleDesEffets + TOLERANCE), "la traînée dépasse l'opacité maximale");
                Assert.That(CouleurDeLaTrainee().a, Is.LessThanOrEqualTo(r.opaciteMaximaleDesEffets + TOLERANCE), "l'alpha posé sur la traînée dépasse l'opacité maximale");
            }
            Assert.That(plus, Is.EqualTo(r.opaciteMaximaleDesEffets).Within(TOLERANCE), "la traînée n'atteint pas le plafond d'opacité : une couleur opaque ne la plafonne pas");
        }

        [Test]
        public void SansHerosOuSansMatiereLesEffetsSeDesactivent()
        {
            var seul = new GameObject("Effets sans héros");
            aDetruire.Add(seul);
            var sans = seul.AddComponent<EffetsDuHeros>();
            LogAssert.Expect(LogType.Error, new Regex("EFFETS DU HÉROS"));
            typeof(EffetsDuHeros).GetMethod("Awake", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(sans, null);
            Assert.That(sans.enabled, Is.False);
            sans.Actualiser();
            Assert.That(sans.RenduDeLEventail, Is.Null);
        }

        // ------------------------------- la traînée de lame et les éclats

        // Le rendu des traces du héros d'essai ; son objet part avec le test.
        TracesDuCoup Traces()
        {
            var traces = controle.Traces;
            if (!aDetruire.Contains(traces.gameObject)) aDetruire.Add(traces.gameObject);
            return traces;
        }

        // Trois pillards sans morceau devant le héros, à portée du premier coup, à -30°, 0° et 30° de son regard : sans
        // horloge, ils ne décident jamais d'attaque, et le test ne les fait pas avancer.
        List<ControleDeLEnnemi> PoserTroisPillards()
        {
            var pillard = EnnemiTests.ReglageLivre();
            aDetruire.Add(pillard);
            var poses = new List<ControleDeLEnnemi>();
            foreach (float angle in new[] { -30f, 0f, 30f })
            {
                var corps = new GameObject("Pillard d'essai " + angle);
                aDetruire.Add(corps);
                corps.AddComponent<MeshFilter>();
                corps.AddComponent<MeshRenderer>();
                var ennemi = corps.AddComponent<ControleDeLEnnemi>();
                ennemi.reglages = pillard;
                ennemi.heros = controle;
                ennemi.CorpsDeLEnnemi.enabled = false;
                var sens = new Vector3(Mathf.Sin(angle * Mathf.Deg2Rad), 0, Mathf.Cos(angle * Mathf.Deg2Rad));
                ennemi.transform.position = controle.transform.position + sens * (r.suiteDeLAttaque[0].portee * 0.7f);
                ennemi.CorpsDeLEnnemi.enabled = true;
                poses.Add(ennemi);
            }
            Physics.SyncTransforms();
            return poses;
        }

        // Ce que les traces dessinent à une image, et les éclats de la réserve.
        struct ImageDesTraces
        {
            public bool ruban;
            public float opaciteDuRuban, rayonDuRuban, largeurDuRuban;
            public int eclatsDessines, vivants;
            public float plusGrandEclat, opaciteDesEclats;
        }

        ImageDesTraces Relever(TracesDuCoup traces)
        {
            traces.Dessiner();
            return new ImageDesTraces
            {
                ruban = traces.RubanVisible,
                opaciteDuRuban = traces.OpaciteDuRuban,
                rayonDuRuban = traces.RayonDuRuban,
                largeurDuRuban = traces.LargeurDuRuban,
                eclatsDessines = traces.EclatsDessines,
                vivants = controle.Eclats.Vivants,
                plusGrandEclat = traces.PlusGrandEclat,
                opaciteDesEclats = traces.OpaciteDesEclats,
            };
        }

        // Joue, image par image, la suite entière (ou un dash suivi du coup de dash) sur les trois pillards, et relève les traces
        // à chaque image et les éclats émis par chaque coup, jusqu'à ce que le héros soit libre et les traces éteintes.
        (List<ImageDesTraces> images, List<long> parCoup) JouerSurTroisPillards(bool coupDeDash)
        {
            PoserTroisPillards();
            var traces = Traces();
            var images = new List<ImageDesTraces>();
            var parCoup = new List<long>();
            int coups = coupDeDash ? 1 : r.suiteDeLAttaque.Length;
            for (int rang = 0; rang < coups; rang++)
            {
                if (rang > 0)
                    for (int i = 0; i < 2000 && controle.Automate.Etat != EtatDuHeros.Recuperation; i++)
                    {
                        controle.Avancer(PAS);
                        images.Add(Relever(traces));
                    }
                if (coupDeDash) Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash est refusé");
                long avant = controle.Eclats.Emis;
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "l'attaque est refusée");
                Assert.That(controle.Automate.AttaqueEnCours.duDash, Is.EqualTo(coupDeDash), "le coup lancé n'est pas celui voulu : le test ne prouve rien");
                for (int i = 0; i < 2000 && controle.Automate.Etat != EtatDuHeros.Recuperation; i++)
                {
                    controle.Avancer(PAS);
                    images.Add(Relever(traces));
                }
                parCoup.Add(controle.Eclats.Emis - avant);
            }
            for (int i = 0; i < 4000 && (controle.Automate.Etat != EtatDuHeros.Libre || controle.Lame.Visible || controle.Eclats.Vivants > 0); i++)
            {
                controle.Avancer(PAS);
                images.Add(Relever(traces));
            }
            return (images, parCoup);
        }

        // Les fautes d'un relevé des traces face aux plafonds : un ruban ou un éclat trop grand ou trop opaque, trop d'éclats
        // vivants, un coup qui fait partir trop d'éclats. Un relevé où ni le ruban ni un éclat ne se voit ne prouve rien.
        static List<string> FautesDesTraces(IList<ImageDesTraces> images, IList<long> parCoup, ReglagesDuHeros plafonds)
        {
            var fautes = new List<string>();
            if (!images.Any(i => i.ruban) || !images.Any(i => i.eclatsDessines > 0)) fautes.Add("ni la traînée ni un éclat ne s'est vu : le relevé ne prouve rien");
            for (int k = 0; k < images.Count; k++)
            {
                var i = images[k];
                if (i.rayonDuRuban > plafonds.tailleMaximaleDesEffets + TOLERANCE) fautes.Add("image " + k + " : la traînée s'étend à " + i.rayonDuRuban + " m");
                if (i.opaciteDuRuban > plafonds.opaciteMaximaleDesTraces + TOLERANCE) fautes.Add("image " + k + " : la traînée est opaque à " + i.opaciteDuRuban);
                if (i.plusGrandEclat > plafonds.tailleMaximaleDUnEclat + TOLERANCE) fautes.Add("image " + k + " : un éclat mesure " + i.plusGrandEclat + " m");
                if (i.opaciteDesEclats > plafonds.opaciteMaximaleDesTraces + TOLERANCE) fautes.Add("image " + k + " : un éclat est opaque à " + i.opaciteDesEclats);
                if (i.vivants > plafonds.eclatsVivantsMaximaux) fautes.Add("image " + k + " : " + i.vivants + " éclats vivants");
            }
            for (int c = 0; c < parCoup.Count; c++)
                if (parCoup[c] > plafonds.eclatsMaximauxParCoup) fautes.Add("le coup " + (c + 1) + " fait partir " + parCoup[c] + " éclats, au-delà de " + plafonds.eclatsMaximauxParCoup);
            return fautes;
        }

        // Rouge d'abord : à chaque image d'une suite entière et d'un coup de dash sur trois pillards, la traînée et les éclats
        // restent sous leurs plafonds de taille, d'opacité et de nombre ; trois cibles demandent plus d'éclats que le plafond
        // d'un coup, qui les borne.
        [TestCase(false)]
        [TestCase(true)]
        public void ALaSuiteEtAuCoupDeDashLesTracesRestentSousLeursPlafonds(bool coupDeDash)
        {
            var (images, parCoup) = JouerSurTroisPillards(coupDeDash);
            Assert.That(images.Count, Is.GreaterThan(20), "le geste n'a pas été suivi : le relevé ne prouve rien");
            Assert.That(parCoup.Max(), Is.EqualTo(r.eclatsMaximauxParCoup), "aucun coup n'atteint le plafond d'éclats : trois cibles n'en demandent pas assez, le test ne prouve rien");
            var fautes = FautesDesTraces(images, parCoup, r);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            Assert.That(images.Last().ruban || images.Last().eclatsDessines > 0, Is.False, "la traînée ou les éclats ne s'éteignent pas");
        }

        // Le contrôle sait échouer : sans plafond d'éclats par coup (porté très haut), le troisième coup sur trois pillards fait
        // partir plus d'éclats que le plafond livré, et c'est vu.
        [Test]
        public void SansPlafondLesEclatsDUnCoupDepasseraientLeCompteLivre()
        {
            var livres = HerosTests.ReglageLivre();
            aDetruire.Add(livres);
            r.eclatsMaximauxParCoup = livres.eclatsMaximauxParCoup * 100;
            var (images, parCoup) = JouerSurTroisPillards(false);
            Assert.That(parCoup.Max(), Is.GreaterThan(livres.eclatsMaximauxParCoup), "sans plafond, trois cibles ne demandent pas plus que le plafond livré : le test ne prouve rien");
            Assert.That(FautesDesTraces(images, parCoup, livres), Has.Some.Contain("éclats, au-delà"), "un coup qui fait partir trop d'éclats n'est pas vu");
        }

        // La réserve ne garde jamais plus d'éclats vivants que sa capacité : pleine, le plus vieux laisse sa place ; ses
        // directions sont dans le cône, réparties sans hasard ; elle s'éteint en sa durée, en temps de l'image.
        [Test]
        public void LaReserveGardeSaCapaciteEtSesEclatsDansLeCone()
        {
            var reserve = new EclatsDuCombat(r.eclatsVivantsMaximaux);
            int deTrop = r.eclatsVivantsMaximaux + r.eclatsMaximauxParCoup;
            Assert.That(reserve.Emettre(Vector3.zero, Vector2.right, deTrop, r.vitesseDesEclats, r.ouvertureDesEclats, r.tailleDUnEclat, r.dureeDesEclats, r.couleurDesEclats), Is.EqualTo(deTrop));
            Assert.That(reserve.Emis, Is.EqualTo(deTrop));
            Assert.That(reserve.Vivants, Is.EqualTo(r.eclatsVivantsMaximaux), "la réserve garde plus d'éclats que sa capacité");
            var deux = new EclatsDuCombat(r.eclatsVivantsMaximaux);
            deux.Emettre(Vector3.zero, Vector2.right, r.eclatsMaximauxParCoup, r.vitesseDesEclats, r.ouvertureDesEclats, r.tailleDUnEclat, r.dureeDesEclats, r.couleurDesEclats);
            var trois = new EclatsDuCombat(r.eclatsVivantsMaximaux);
            trois.Emettre(Vector3.zero, Vector2.right, r.eclatsMaximauxParCoup, r.vitesseDesEclats, r.ouvertureDesEclats, r.tailleDUnEclat, r.dureeDesEclats, r.couleurDesEclats);
            for (int i = 0; i < r.eclatsMaximauxParCoup; i++)
            {
                var v = deux.Vitesse(i);
                float angle = Vector2.Angle(Vector2.right, new Vector2(v.x, v.z));
                Assert.That(angle, Is.LessThanOrEqualTo(r.ouvertureDesEclats + TOLERANCE), "un éclat part hors du cône");
                Assert.That(v.magnitude, Is.EqualTo(r.vitesseDesEclats).Within(TOLERANCE));
                Assert.That(v, Is.EqualTo(trois.Vitesse(i)), "deux émissions égales ne partent pas pareil : il y a du hasard");
            }
            deux.Avancer(r.dureeDesEclats * 0.99f);
            Assert.That(deux.Vivants, Is.EqualTo(r.eclatsMaximauxParCoup), "les éclats s'éteignent avant leur durée");
            Assert.That(deux.Couleur(0).a, Is.LessThan(r.couleurDesEclats.a), "l'éclat ne s'éteint pas en opacité");
            deux.Avancer(r.dureeDesEclats * 0.02f);
            Assert.That(deux.Vivants, Is.EqualTo(0), "les éclats vivent au-delà de leur durée");
        }

        // L'angle au sol, en degrés depuis la droite du héros, de la pointe de la traînée.
        static float AngleDeLaPointe(TraineeDeLame lame, float tailleMaximale)
        {
            var p = TraineeDeLame.Pointe(lame.Coup, lame.Part, tailleMaximale);
            return Mathf.Atan2(p.z, p.x) * Mathf.Rad2Deg;
        }

        // Le chemin de la pointe pendant la fenêtre d'un coup : son angle et son rayon à la première et à la dernière image où
        // la traînée se voit pendant la fenêtre.
        (float angleDuDebut, float angleDeLaFin, float rayonDuDebut, float rayonDeLaFin) CheminDeLaPointe()
        {
            var lame = controle.Lame;
            float a0 = float.NaN, a1 = float.NaN, r0 = float.NaN, r1 = float.NaN;
            for (int i = 0; i < 2000 && controle.Automate.Etat != EtatDuHeros.Recuperation; i++)
            {
                controle.Avancer(PAS);
                if (controle.Automate.Etat != EtatDuHeros.Coup || !lame.Visible) continue;
                float a = AngleDeLaPointe(lame, r.tailleMaximaleDesEffets);
                float d = TraineeDeLame.Pointe(lame.Coup, lame.Part, r.tailleMaximaleDesEffets).magnitude;
                if (float.IsNaN(a0)) { a0 = a; r0 = d; }
                a1 = a;
                r1 = d;
            }
            Assert.That(float.IsNaN(a0), Is.False, "la traînée ne se voit pas pendant la fenêtre du coup");
            return (a0, a1, r0, r1);
        }

        // Un sens de traînée par coup : le premier balaie de la droite vers la gauche du héros, le deuxième en sens inverse, le
        // troisième plus large que les deux ; celle du coup de dash va droit devant, de près vers loin.
        [Test]
        public void ChaqueCoupASaTraineeEtCelleDuCoupDeDashEstDroite()
        {
            var balayages = new List<float>();
            for (int rang = 0; rang < r.suiteDeLAttaque.Length; rang++)
            {
                if (rang > 0)
                    for (int i = 0; i < 2000 && controle.Automate.Etat != EtatDuHeros.Recuperation; i++) controle.Avancer(PAS);
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
                Assert.That(controle.Automate.RangDansLaSuite, Is.EqualTo(rang));
                var (a0, a1, _, _) = CheminDeLaPointe();
                balayages.Add(a1 - a0);
            }
            Assert.That(balayages[0], Is.GreaterThan(0), "le premier coup ne balaie pas de la droite vers la gauche");
            Assert.That(balayages[1], Is.LessThan(0), "le deuxième coup ne balaie pas en sens inverse du premier");
            Assert.That(Mathf.Abs(balayages[2]), Is.GreaterThan(Mathf.Max(Mathf.Abs(balayages[0]), Mathf.Abs(balayages[1]))), "le troisième coup ne balaie pas plus large que les deux premiers");

            for (int i = 0; i < 2000 && controle.Automate.Etat != EtatDuHeros.Recuperation; i++) controle.Avancer(PAS);
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            Assert.That(controle.Automate.AttaqueEnCours.duDash, Is.True, "l'attaque au sortir du dash n'est pas le coup de dash");
            var (d0, d1, r0, r1) = CheminDeLaPointe();
            Assert.That(d1 - d0, Is.EqualTo(0).Within(TOLERANCE), "la traînée du coup de dash ne va pas droit");
            Assert.That(d0, Is.EqualTo(90).Within(TOLERANCE), "la traînée du coup de dash ne va pas droit devant le héros");
            Assert.That(r1, Is.GreaterThan(r0), "la traînée du coup de dash ne va pas de près vers loin");
        }

        // La traînée suit le coup figé à la pression : un réglage changé en plein coup ne la change pas ; le ruban dessiné va
        // jusqu'à la pointe du coup figé. Après la fenêtre, elle s'éteint en sa durée, en temps de l'image.
        [Test]
        public void LaTraineeSuitLeCoupFigeALaPressionEtSEteintEnSaDuree()
        {
            var traces = Traces();
            var fige = r.suiteDeLAttaque[0];
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            r.suiteDeLAttaque[0].angleDArriveeDeLaLame = fige.angleDeDepartDeLaLame;
            r.suiteDeLAttaque[0].rayonDArriveeDeLaLame = fige.rayonDeDepartDeLaLame / 2;
            for (int i = 0; i < 2000 && controle.Automate.Etat != EtatDuHeros.Recuperation; i++) controle.Avancer(PAS);
            traces.Dessiner();
            var lame = controle.Lame;
            Assert.That(lame.Part, Is.EqualTo(1), "la pointe n'est pas arrivée à la fin de la fenêtre");
            Assert.That(lame.Coup.angleDArriveeDeLaLame, Is.EqualTo(fige.angleDArriveeDeLaLame), "la traînée lit le réglage changé en plein coup");
            Assert.That(traces.RubanVisible, Is.True, "le ruban ne se voit pas à la fin de la fenêtre");
            var tete = TraineeDeLame.Pointe(lame.Coup, 1, r.tailleMaximaleDesEffets);
            var regard = Quaternion.LookRotation(new Vector3(lame.Regard.x, 0, lame.Regard.y), Vector3.up);
            var attendue = lame.Origine + Vector3.up * r.hauteurDeLaLame + regard * tete;
            var sommets = traces.MaillageDuRuban.vertices;
            var milieu = (sommets[sommets.Length - 1] + sommets[sommets.Length - 1 - 1]) / 2;
            Assert.That(Vector3.Distance(milieu, attendue), Is.LessThan(1e-3f), "le ruban ne va pas jusqu'à la pointe du coup figé");
            Assert.That(milieu.y - lame.Origine.y, Is.EqualTo(r.hauteurDeLaLame).Within(TOLERANCE), "le ruban n'est pas à la hauteur de la lame");

            float eteinte = 0;
            for (int i = 0; i < 2000 && lame.Visible; i++)
            {
                controle.Avancer(PAS);
                eteinte += PAS;
            }
            Assert.That(lame.Visible, Is.False, "la traînée ne s'éteint pas");
            Assert.That(eteinte, Is.EqualTo(r.dureeDeLaTraineeDeLame).Within(PAS + TOLERANCE), "la traînée ne s'éteint pas en sa durée");
        }

        // Les traces ne masquent jamais une attaque : leur matière est celle des réglages, transparente, dessinée avant celle
        // du danger, et aucune couleur qu'elles posent n'est de la famille du danger.
        [Test]
        public void LaMatiereDesTracesPasseAvantLeDangerEtSesCouleursNeSontPasDuDanger()
        {
            var danger = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DU_DANGER);
            Assert.That(danger, Is.Not.Null);
            var (_, _) = JouerSurTroisPillardsJusquALaTouche();
            var traces = Traces();
            traces.Dessiner();
            Assert.That(traces.RubanVisible && traces.EclatsDessines > 0, Is.True, "la traînée et les éclats ne se voient pas : le test ne prouve rien");
            foreach (var rendu in new[] { traces.RenduDuRuban, traces.RenduDesEclats })
            {
                Assert.That(rendu.sharedMaterial, Is.SameAs(r.matiereDesTraces), rendu.name + " n'a pas la matière des traces");
                Assert.That(rendu.sharedMaterial.renderQueue, Is.LessThan(danger.renderQueue), rendu.name + " se dessine par-dessus le danger");
                Assert.That(rendu.sharedMaterial.renderQueue, Is.GreaterThan(2500), rendu.name + " n'est pas transparent");
                Assert.That(rendu.transform.IsChildOf(controle.transform), Is.False, rendu.name + " est posé dans le héros : son éclair le peindrait");
            }
            var couleurs = traces.MaillageDuRuban.colors.Concat(traces.MaillageDesEclats.colors).Where(c => c.a > 0).ToList();
            Assert.That(couleurs, Is.Not.Empty, "aucune couleur posée : le test ne prouve rien");
            foreach (var c in couleurs)
            {
                Assert.That(CouleurDuDangerTests.DansLaFamilleDuDanger(c, danger.GetColor("_BaseColor")), Is.False, "une couleur des traces est de la famille du danger : " + c);
                Assert.That(c.a, Is.LessThanOrEqualTo(r.opaciteMaximaleDesTraces + TOLERANCE), "une couleur des traces passe le plafond d'opacité");
            }
        }

        // Lance le premier coup sur trois pillards et joue jusqu'à l'image qui les touche, quelques images de plus.
        (int, int) JouerSurTroisPillardsJusquALaTouche()
        {
            PoserTroisPillards();
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            for (int i = 0; i < 2000 && controle.CoupsPortes == 0; i++) controle.Avancer(PAS);
            Assert.That(controle.CoupsPortes, Is.GreaterThan(0), "le coup ne touche aucun pillard : le test ne prouve rien");
            controle.Avancer(PAS);
            return (controle.CoupsPortes, controle.Eclats.Vivants);
        }

        // ------------------------------- la jauge de l'ultime

        [Test]
        public void LaJaugeAUnCranParCranDeChargeSousLaJaugeDeVie()
        {
            jauge.Fabriquer();
            Assert.That(jauge.Toile, Is.Not.Null);
            Assert.That(jauge.Toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(jauge.Crans.Count, Is.EqualTo(r.chargeMaximaleDeLUltime), "il n'y a pas un cran par cran de charge");
            Assert.That(jauge.Mot.text, Is.EqualTo("Ultime"));
            Assert.That(jauge.Mot.color, Is.EqualTo(r.couleurDuMotVie));
            float haut = r.margeDeLaJauge + r.tailleDUneMarque + r.ecartDeLaJaugeDeLUltime;
            Assert.That(JaugeDeLUltime.Haut(r), Is.EqualTo(haut));
            float gauche = float.MinValue;
            foreach (var cran in jauge.Crans)
            {
                var rect = cran.rectTransform;
                Assert.That(rect.sizeDelta, Is.EqualTo(new Vector2(r.tailleDUnCran, r.tailleDUnCran)));
                Assert.That(rect.anchoredPosition.y, Is.EqualTo(-haut), "un cran n'est pas sous la jauge de vie, à son écart");
                Assert.That(rect.anchoredPosition.x, Is.GreaterThanOrEqualTo(gauche + r.tailleDUnCran), "deux crans se chevauchent");
                gauche = rect.anchoredPosition.x;
                Assert.That(cran.raycastTarget, Is.False);
            }
            // Le mot ne passe pas sur le premier cran, ni « prêt » sur le dernier.
            Assert.That(jauge.Mot.preferredWidth, Is.LessThanOrEqualTo(jauge.Crans[0].rectTransform.anchoredPosition.x - r.margeDeLaJauge), "le mot « Ultime » passe sur le premier cran");
            Assert.That(jauge.MotPret.rectTransform.anchoredPosition.x, Is.GreaterThanOrEqualTo(gauche + r.tailleDUnCran), "le mot « prêt » passe sur le dernier cran");
            Assert.That(jauge.GetComponentsInChildren<EventSystem>(true), Is.Empty);
            Assert.That(jauge.Toile.GetComponent<GraphicRaycaster>(), Is.Null);

            jauge.Fabriquer();
            Assert.That(jauge.GetComponentsInChildren<Canvas>(true).Length, Is.EqualTo(1), "une seconde fabrication a posé une seconde toile");
            Assert.That(jauge.Crans.Count, Is.EqualTo(r.chargeMaximaleDeLUltime));
        }

        [Test]
        public void LesCransSAllumentAvecLaChargeEtLaJaugeDitPretAPlein()
        {
            jauge.Actualiser();
            Assert.That(jauge.CransAllumes, Is.EqualTo(0), "des crans sont allumés sans charge");
            Assert.That(jauge.MotPret.enabled, Is.False, "la jauge dit « prêt » sans charge");
            for (int i = 1; i < r.chargeMaximaleDeLUltime; i++)
            {
                controle.Automate.Charger();
                jauge.Actualiser();
                Assert.That(jauge.CransAllumes, Is.EqualTo(i), "la jauge ne montre pas " + i + " crans chargés");
                Assert.That(jauge.Crans[i - 1].color, Is.EqualTo(r.couleurDUnCranCharge));
                Assert.That(jauge.Crans[i].color, Is.EqualTo(r.couleurDUnCranVide));
                Assert.That(jauge.MotPret.enabled, Is.False, "la jauge dit « prêt » à " + i + " crans");
            }
            controle.Automate.Charger();
            jauge.Actualiser();
            Assert.That(jauge.MotPret.enabled, Is.True, "à plein, la jauge ne dit pas « prêt »");
            Assert.That(jauge.MotPret.text, Is.EqualTo("prêt"));
            Assert.That(jauge.Crans.Select(c => c.color), Has.All.EqualTo(r.couleurDeLUltimePret), "à plein, les crans ne prennent pas la couleur de l'ultime prêt");
            Assert.That(r.couleurDeLUltimePret, Is.Not.EqualTo(r.couleurDUnCranCharge), "l'ultime prêt ne se distingue pas d'un cran chargé");

            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.True);
            jauge.Actualiser();
            Assert.That(jauge.CransAllumes, Is.EqualTo(0), "l'ultime parti, la jauge ne se vide pas");
            Assert.That(jauge.MotPret.enabled, Is.False);
        }

        [Test]
        public void LesCouleursDeLaJaugeSontFroidesJamaisCelleDuDanger()
        {
            var danger = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DU_DANGER).GetColor("_BaseColor");
            foreach (var couleur in new[] { r.couleurDUnCranCharge, r.couleurDUnCranVide, r.couleurDeLUltimePret })
            {
                Assert.That(CouleurDuDangerTests.DansLaFamilleDuDanger(couleur, danger), Is.False, "une couleur de la jauge de l'ultime est celle du danger");
                Assert.That(couleur.b, Is.GreaterThanOrEqualTo(couleur.r), "une couleur de la jauge de l'ultime n'est pas froide");
            }
        }

        [Test]
        public void UneChargeMaximaleChangeeDansLaDonneeChangeLeNombreDeCrans()
        {
            r.chargeMaximaleDeLUltime += 4;
            jauge.Fabriquer();
            Assert.That(jauge.Crans.Count, Is.EqualTo(r.chargeMaximaleDeLUltime));
        }
    }
}
