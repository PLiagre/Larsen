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
    //   - Ils ne masquent jamais une attaque ennemie : plus bas que la zone du danger de chaque type d'ennemi, avec une
    //     matière dessinée avant celle du danger, dans une couleur froide.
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
            Assert.That(effets.NotesJouees, Is.EqualTo(1), "l'ultime qui part ne fait pas entendre sa note, une fois");
            // L'onde est un anneau entier autour du héros : son bord extérieur au rayon de l'ultime, large de son épaisseur.
            var bornes = effets.MaillageDeLOnde.bounds;
            Assert.That(bornes.extents.x, Is.EqualTo(r.rayonDeLUltime).Within(0.05f));
            Assert.That(bornes.extents.z, Is.EqualTo(r.rayonDeLUltime).Within(0.05f));
            var rayons = effets.MaillageDeLOnde.vertices.Select(s => s.magnitude).ToList();
            Assert.That(rayons.Max(), Is.EqualTo(r.rayonDeLUltime).Within(1e-3));
            Assert.That(rayons.Min(), Is.EqualTo(r.rayonDeLUltime - r.epaisseurDeLOnde).Within(1e-3), "l'onde n'est pas un anneau de son épaisseur : elle couvrirait le sol");
            Assert.That(r.epaisseurDeLOnde, Is.LessThan(r.rayonDeLUltime / 4), "l'anneau de l'onde est si large qu'il couvre le sol");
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
