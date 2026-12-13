using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Larsen.Tests
{
    // Ce que la chaîne attend de la capture avant de la lancer : des scénarios qu'elle sait jouer, et une mesure
    // de ce qui a changé depuis le plan fixe qui ne dit pas « rien » quand elle ne sait pas.
    public class CaptureTests
    {
        [Test]
        public void ChaqueScenarioDuProjetEstBienForme()
        {
            var scenarios = Capture.Scenarios();
            Assert.That(scenarios, Is.Not.Empty, "aucun scénario de capture dans le projet : l'exemple au moins doit s'y trouver");
            var defauts = scenarios.Where(s => s.defaut != null)
                .Select(s => s.methode.DeclaringType + "." + s.methode.Name + " : " + s.defaut).ToArray();
            Assert.That(defauts, Is.Empty);
        }

        [Test]
        public void UnGroupeRendSesScenariosDansLOrdreDeLeurNom()
        {
            var noms = Capture.Scenarios().Where(s => s.marque.Groupe == "exemple").Select(s => s.marque.Nom).ToArray();
            Assert.That(noms, Is.Not.Empty);
            Assert.That(noms, Is.Ordered.Using<string>(string.CompareOrdinal));
            Assert.That(Capture.ScenariosDuGroupe("exemple").Length, Is.EqualTo(noms.Length));
        }

        // Les scénarios des légendes s'enchaînent : la salle attend, le panneau entier aux boutons de la manette, puis au clavier,
        // puis le mannequin frappé d'un coup, puis la salle est lancée et un ennemi annonce son coup, puis la salle en combat,
        // le panneau replié en une rangée d'icônes dont celle du coup lancé est allumée. Leurs noms doivent se trier dans cet
        // ordre.
        [Test]
        public void LeGroupeLegendesJoueLePanneauALaManettePuisAuClavierPuisLEnnemiAPorteePuisLaSalleEnCombat()
        {
            var noms = Capture.ScenariosDuGroupe("legendes").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[]
            {
                "arene-au-depart-a-la-manette", "arene-au-depart-au-clavier", "arene-au-depart-mannequin", "ennemi-a-portee", "salle-en-combat-coup-allume",
            }));
        }

        // Les chiffres des dégâts : les trois coups de la suite sur le mannequin, puis le coup reçu par le héros, puis les
        // pillards de la première salle et leurs zones, puis la pause sur sa ligne des chiffres ; chacun reprend ce que le
        // précédent a laissé (le mannequin frappé, le héros blessé, la salle lancée).
        [Test]
        public void LeGroupeChiffresJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("chiffres").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[]
            {
                "a-trois-coups-sur-le-mannequin", "b-coup-recu-sur-le-heros", "c-pillards-et-leurs-zones", "d-pause-sur-les-chiffres",
            }));
        }

        // Le nom entier à côté du panneau, puis le chiffre du coup, puis le nom en combat, le panneau replié : le premier
        // scénario du groupe pose le héros avant que le second ne frappe, et le troisième remet le nom avant de lancer la salle.
        [Test]
        public void LeGroupeMannequinMontreLeNomLeChiffreEtLeNomEnCombat()
        {
            var noms = Capture.ScenariosDuGroupe("mannequin").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-nom-a-cote-du-panneau", "b-chiffre-hors-du-temps", "c-nom-en-combat" }));
        }

        // La salle attend, puis le mannequin porte le chiffre d'un coup, puis elle compte, puis le héros fait passer une entrée
        // allumée sous les jauges, puis sa première vague entre, puis sa deuxième, puis sa porte s'ouvre : chacun reprend la
        // salle que le précédent a laissée.
        [Test]
        public void LeGroupeSalleJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("salle").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-depart", "a-mannequin", "b-compte", "b-compte-sous-les-jauges", "c-premiere-vague", "d-deuxieme-vague", "e-nettoyee" }));
        }

        // Les salles de la run : la dernière vague de la salle 4 de la série qui présente, puis de celle qui mêle, puis de celle
        // qui presse. Leurs noms doivent se trier dans cet ordre.
        [Test]
        public void LeGroupeSallesDeLaRunJoueLesTroisSeriesDansLOrdre()
        {
            var noms = Capture.ScenariosDuGroupe("salles-de-la-run").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-serie-1", "b-serie-2", "c-serie-3" }));
        }

        // L'écran de mort, la salle relancée d'un geste depuis cet écran, puis l'écran de mort du héros tombé face au boss.
        [Test]
        public void LeGroupeMortJoueLEcranLaRelanceEtLaChuteAuBoss()
        {
            var noms = Capture.ScenariosDuGroupe("mort").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-ecran", "b-relancee", "c-au-boss" }));
        }

        // La spéciale, puis l'ultime, puis la jauge pleine : chacun reprend le héros que le précédent a laissé.
        [Test]
        public void LeGroupeSpecialeEtUltimeJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("speciale-et-ultime").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-speciale", "b-ultime", "c-pret" }));
        }

        // La suite des coups : les trois coups de la suite, puis le coup de dash, puis la traînée du dash ; chacun reprend le
        // héros que le précédent a laissé, et « a-coup-1 » note la scène du groupe.
        [Test]
        public void LeGroupeSuiteJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("suite").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-coup-1", "b-coup-2", "c-coup-3", "d-coup-de-dash", "e-trainee" }));
        }

        // Le coup porté : la traînée de chacun des trois coups de la suite, puis celle du coup de dash, puis les éclats sur un
        // pillard, le pillard touché en annonce et le pillard qui éclate ; chacun range ce que le précédent a posé et relève
        // le héros à la place que « a-trainee-coup-1 » a notée.
        [Test]
        public void LeGroupeCoupPorteJoueSesScenariosDansLOrdre()
        {
            var noms = Capture.ScenariosDuGroupe("coup-porte").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[]
            {
                "a-trainee-coup-1", "b-trainee-coup-2", "c-trainee-coup-3", "d-trainee-coup-de-dash", "e-eclats-sur-un-pillard",
                "f-pillard-en-annonce-touche", "g-pillard-qui-eclate",
            }));
        }

        // Les scénarios de la pause reprennent la pause que le premier a ouverte, avec ses préférences sans fichier : le
        // battement au sol s'y affiche ; la mesure commence dans « calibrage » et finit dans « mesure-refusee » ; la page des
        // commandes, laissée ouverte pour sa photo, se referme dans « quitter ».
        [Test]
        public void LeGroupePauseJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("pause").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "annonce", "battement-au-sol", "calibrage", "mesure-refusee", "page-des-commandes", "quitter", "retard-a-la-main" }));
        }

        // Le geste sur le temps : le sol nu, puis l'éclat du coup juste sur la même horloge figée, puis la pause par-dessus.
        [Test]
        public void LeGroupeDuGesteSurLeTempsJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("geste-sur-le-temps").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "1-sol-nu", "2-eclat", "3-reglages" }));
        }

        // Le butin : le seuil, la carte, l'objet équipé, la pause, les effets, puis la carte d'un légendaire ; chacun reprend ce
        // que le précédent a laissé, « e-effets » ferme la pause que « d-pause » a ouverte, et « f-legendaire » pose le légendaire
        // au sol là où « e-effets » a laissé un objet.
        [Test]
        public void LeGroupeButinJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("butin").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-seuil", "b-carte", "c-equipe", "d-pause", "e-effets", "f-legendaire" }));
        }

        // Les armes : la trace sans arme, celle de l'estoc, la masse dressée, son coup, puis la carte de la lance ; « a-taille »
        // pose la scène du groupe, et « d-masse » reprend l'élan que « c-masse-dressee » a laissé.
        [Test]
        public void LeGroupeArmesJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("armes").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-taille", "b-estoc", "c-masse-dressee", "d-masse", "e-carte-estoc" }));
        }

        // La tranche resserrée : la salle de départ sans borne, puis l'arme d'une porte « arme » équipée et son coup ; le second
        // reprend le fichier du joueur et l'horloge figée que le premier a posés.
        [Test]
        public void LeGroupeTrancheResserreeMontreLeDepartPuisLaPorteArme()
        {
            var noms = Capture.ScenariosDuGroupe("tranche-resserree").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-depart", "b-seuil-arme" }));
        }

        // La run, de salle en salle jusqu'au boss : les deux portes de la première salle, la bourse d'une salle « cuivre », la
        // halte, la troisième halte et sa porte « boss », le boss engagé, la chute au boss, puis la relance et une run menée
        // jusqu'à la chute du boss et l'écran de fin ; chacun reprend la run que le précédent a laissée.
        [Test]
        public void LeGroupeRunJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("run").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-portes", "b-bourse", "c-halte", "d-halte-du-boss", "e-boss", "f-tombe-au-boss", "g-run-finie" }));
        }

        // Le butin habillé par le Studio : le gilet sur le seuil, puis sur l'étal à côté d'un objet sans modèle ; l'étal reprend
        // la run et le gilet que le seuil a laissés.
        // La fin de salle : le dernier coup au plus fort du ralenti, puis l'objet à mi-sortie de la neige, puis la salle rendue ;
        // chacun reprend la salle nettoyée et l'horloge que le précédent a laissées.
        [Test]
        public void LeGroupeFinDeSalleJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("fin-de-salle").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-dernier-coup", "b-objet-mi-sortie", "c-salle-rendue" }));
        }

        [Test]
        public void LeGroupeStudioButinJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("studio-butin").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-seuil", "b-etal" }));
        }

        // La halte et son marchand : l'étal posé, la carte devant l'objet qu'on va acheter, l'achat, puis le refus d'un objet trop
        // cher, puis la carte la plus large de l'étal, qui tient dans sa place, puis la carte d'un légendaire de l'étal, puis la
        // veilleuse qui se tourne vers le héros ; chacun reprend la run, la bourse et l'étal que le précédent a laissés.
        [Test]
        public void LeGroupeHalteJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("halte").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-etal", "b-carte", "c-achat", "d-refus", "e-carte-la-plus-large", "f-legendaire", "g-veilleuse" }));
        }

        // Le répertoire et l'objet gardé : l'objet nouveau de l'étal, l'écran de mort et son choix, le départ avec l'objet choisi
        // dans sa case, puis la page du répertoire de la pause ; chacun reprend la run, le fichier du joueur et les écrans que le
        // précédent a laissés.
        [Test]
        public void LeGroupeRepertoireJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("repertoire").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-etal-nouveau", "b-mort-je-garde", "c-depart-case-pleine", "d-pause-repertoire" }));
        }

        // Les contraintes : les quatre pierres éteintes devant le cercle, puis la deuxième allumée avec sa carte, puis la troisième
        // prise et la pause qui dit les deux ; chacun reprend le fichier du joueur et les pierres que le précédent a laissés.
        [Test]
        public void LeGroupeContraintesJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("contraintes").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-pierres-eteintes", "b-pierre-allumee-carte", "c-pause-contraintes" }));
        }

        // Les lieux : la borne et sa carte à la fonderie, puis l'arène sous la lumière des Orgues, puis leur première série en
        // combat, puis leur halte ; chacun reprend la run, la borne et l'horloge figée que le précédent a laissées.
        [Test]
        public void LeGroupeLieuxJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("lieux").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "1-borne", "2-arene-orgues", "3-combat", "4-halte" }));
        }

        // Le boss : les deux cercles, le mot du boss à côté du panneau des commandes, puis le couplet, le refrain, le chancellement,
        // le pont, le final et la chute ; chacun reprend le combat que le précédent a laissé. Le chancellement se joue avant le
        // pont : vider la dernière part fait tomber le boss.
        [Test]
        public void LeGroupeBossJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("boss").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-cercle", "a-mot-pres-du-panneau", "b-couplet", "c-refrain", "d-chancelle", "e-pont", "f-final", "g-vaincu" }));
        }

        // Le sonneur : le cercle « boss » sous la lumière des Orgues, puis le battant, le glas, la volée, le chancellement et la
        // chute ; chacun reprend le combat que le précédent a laissé. Le chancellement se joue avant la chute : vider la dernière
        // part fait tomber le sonneur.
        [Test]
        public void LeGroupeSonneurJoueSesScenariosDansLOrdreOuIlsSEnchainent()
        {
            var noms = Capture.ScenariosDuGroupe("sonneur").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[] { "a-cercle", "b-battant", "c-glas", "d-volee", "e-chancelle", "f-vaincu" }));
        }

        // Les corps : le héros en pleine frappe, en plein dash puis en garde, puis le contact, le tireur et le lourd à
        // mi-annonce, puis le boss juste avant sa frappe ; chacun range ce que le précédent a posé, et les ennemis se posent
        // autour de l'endroit que le premier a noté.
        [Test]
        public void LeGroupeCorpsJoueLeHerosPuisLesEnnemisPuisLeBossDansLOrdre()
        {
            var noms = Capture.ScenariosDuGroupe("corps").Select(m => m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom).ToArray();
            Assert.That(noms, Is.EqualTo(new[]
            {
                "a-frappe-du-heros", "b-dash-du-heros", "c-garde-du-heros",
                "d-contact-a-mi-annonce", "e-tireur-a-mi-annonce", "f-lourd-a-mi-annonce", "g-boss-avant-sa-frappe",
            }));
        }

        [Test]
        public void UnGroupeInconnuOuVideNAAucunScenario()
        {
            Assert.That(Capture.ScenariosDuGroupe(""), Is.Empty);
            Assert.That(Capture.ScenariosDuGroupe(null), Is.Empty);
            Assert.That(Capture.ScenariosDuGroupe("groupe-que-personne-n-a-ecrit"), Is.Empty);
        }

        [TestCase("heros", "frappe", true)]
        [TestCase("geste-sur-le-temps", "anneau-2", true)]
        [TestCase("Heros", "frappe", false)]
        [TestCase("heros", "frappe au sol", false)]
        [TestCase("héros", "frappe", false)]
        [TestCase("", "frappe", false)]
        [TestCase("heros", null, false)]
        public void UnNomDeScenarioNAQueDesMinusculesDesChiffresEtDesTirets(string groupe, string nom, bool permis)
        {
            Assert.That(new ScenarioDeCaptureAttribute(groupe, nom).Defaut() == null, Is.EqualTo(permis));
        }

        static Color32[] Image(int taille, byte gris) => Enumerable.Repeat(new Color32(gris, gris, gris, 255), taille).ToArray();

        [Test]
        public void DeuxImagesPareillesNOntAucunEcart()
        {
            Assert.That(Capture.Ecart(Image(100, 80), Image(100, 80)), Is.EqualTo(0));
        }

        [Test]
        public void LEcartEstLaPartDesPixelsQuiOntChange()
        {
            var photo = Image(100, 80);
            for (int i = 0; i < 25; i++) photo[i] = new Color32(200, 80, 80, 255);
            Assert.That(Capture.Ecart(Image(100, 80), photo), Is.EqualTo(0.25).Within(1e-9));
        }

        [Test]
        public void UnFremissementSousLeSeuilNeComptePas()
        {
            Assert.That(Capture.Ecart(Image(100, 80), Image(100, 90)), Is.EqualTo(0));
        }

        [Test]
        public void SansPlanFixeComparableToutEstDitChange()
        {
            Assert.That(Capture.Ecart(null, Image(100, 80)), Is.EqualTo(1));
            Assert.That(Capture.Ecart(Image(100, 80), null), Is.EqualTo(1));
            Assert.That(Capture.Ecart(Image(100, 80), Image(64, 80)), Is.EqualTo(1));
            Assert.That(Capture.Ecart(new Color32[0], new Color32[0]), Is.EqualTo(1));
        }
    }
}
