using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les deux ennemis des Orgues, au catalogue livré, par leurs seuls réglages : le code est celui des trois autres.
    //   - Le rôdeur, petit et vif : il peut frapper sur chaque temps, et aucun type ne s'annonce avant lui : seul le pillard est aussi bref, et plus vif.
    //   - Le mortier pilonne de loin : il frappe au temps 2 de chaque cycle de 4, son disque tombe loin devant lui, et un
    //     héros collé à lui est à l'abri ; un héros posé à sa portée de déclenchement est dedans.
    //   - Aucune note et aucun nom à l'écran n'est porté par deux types, boss compris : on sait lequel attaque sans le voir,
    //     et l'écran de mort dit qui a frappé.
    //   - Chaque type a sa pose armée, qui tient sous le débord maximal.
    // Tous les chiffres viennent des réglages livrés.
    public class EnnemisDesOrguesTests
    {
        const string RODEUR = "rodeur";
        const string MORTIER = "mortier";
        const double TEMPO = 100;
        const int FREQUENCE = 48000;
        // Les temps sur lesquels les motifs sont lus : deux cycles du mortier.
        const int TEMPS_LUS = 8;

        readonly List<Object> aDetruire = new List<Object>();

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
        }

        static ReglagesDeLEnnemi Livre(string type)
        {
            var r = TroisEnnemisTests.CatalogueLivre().Trouver(type);
            Assert.That(r, Is.Not.Null, "le catalogue livré ne connaît pas le type " + type);
            return r;
        }

        // Le rayon du corps d'un héros tel que le jeu le pose.
        float RayonDuHeros()
        {
            var objet = new GameObject("Héros des Orgues");
            aDetruire.Add(objet);
            var rayon = objet.AddComponent<ControleDuHeros>().Corps.radius;
            Assert.That(rayon, Is.GreaterThan(0f), "le héros n'a pas de corps : le contrôle ne prouve rien");
            return rayon;
        }

        // L'attaque que le type décide après `echantillons` joués, depuis l'origine, tournée vers +x.
        static AttaqueDeLEnnemi Attaque(ReglagesDeLEnnemi r, long echantillons = 0)
        {
            var horloge = new Horloge(CarteDesTemps.ATempoConstant(TEMPO, 0), FREQUENCE);
            Assert.That(AttaqueDeLEnnemi.Preparer(horloge, echantillons, r, 0, Vector2.zero, Vector2.right, out var attaque), Is.True, r.type + " ne décide aucune attaque");
            return attaque;
        }

        [Test]
        public void LeCatalogueLivreEstSansFauteAvecSesCinqTypes()
        {
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            Assert.That(catalogue.Noms(), Has.Count.EqualTo(5), "le catalogue n'a pas ses cinq types");
            Assert.That(catalogue.Noms(), Is.SupersetOf(new[] { RODEUR, MORTIER }));
            Assert.That(catalogue.Fautes(), Is.Empty, string.Join("\n", catalogue.Fautes()));
            var corps = PosesDuCorpsTests.CorpsLivres();
            Assert.That(corps.Fautes(catalogue), Is.Empty, string.Join("\n", corps.Fautes(catalogue)));
            Assert.That(Livre(RODEUR).nomALEcran, Is.EqualTo("le rôdeur"));
            Assert.That(Livre(MORTIER).nomALEcran, Is.EqualTo("le mortier"));
        }

        [Test]
        public void LeRodeurFrappeSurChaqueTempsEtLeMortierAuTemps2DeChaqueCycleDe4()
        {
            var rodeur = Livre(RODEUR);
            var mortier = Livre(MORTIER);
            var tempsDuRodeur = Enumerable.Range(0, TEMPS_LUS).Where(k => MotifDeLEnnemi.Contient(k, rodeur.periodeDuMotif, rodeur.tempsDuMotif)).ToArray();
            var tempsDuMortier = Enumerable.Range(0, TEMPS_LUS).Where(k => MotifDeLEnnemi.Contient(k, mortier.periodeDuMotif, mortier.tempsDuMotif)).ToArray();
            Assert.That(tempsDuRodeur, Is.EqualTo(Enumerable.Range(0, TEMPS_LUS).ToArray()), "le rôdeur ne peut pas frapper sur chaque temps");
            Assert.That(tempsDuMortier, Is.EqualTo(new[] { 2, 6 }), "le mortier ne frappe pas au temps 2 de chaque cycle de 4");
            Assert.That(rodeur.avanceDuDepart, Is.EqualTo(0), "le coup du rôdeur part en avance");
            Assert.That(mortier.avanceDuDepart, Is.EqualTo(0), "le coup du mortier part en avance : ce serait un tir");

            // Décidée au départ du morceau, l'attaque du mortier frappe au premier temps de son motif qui laisse ses temps
            // d'annonce : le temps 6, annoncé au temps 3.
            var attaque = Attaque(mortier);
            Assert.That(attaque.Frappe, Is.EqualTo(6));
            Assert.That(attaque.Debut, Is.EqualTo(6 - mortier.tempsDAnnonce));
            Assert.That(Attaque(rodeur).Frappe - Attaque(rodeur).Debut, Is.EqualTo(rodeur.tempsDAnnonce));
        }

        // Le rôdeur s'annonce en un temps : aucun type ne s'annonce avant lui, et il s'annonce plus vite que le tireur, le lourd et
        // le mortier. Le pillard, aussi court à s'annoncer, est plus vif que lui à l'approche.
        [Test]
        public void AucunTypeNeSAnnonceAvantLeRodeur()
        {
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            var rodeur = Livre(RODEUR);
            Assert.That(rodeur.tempsDAnnonce, Is.EqualTo(1), "l'annonce du rôdeur ne dure pas un temps");
            foreach (var nom in catalogue.Noms().Where(n => n != RODEUR))
                Assert.That(rodeur.tempsDAnnonce, Is.LessThanOrEqualTo(catalogue.Trouver(nom).tempsDAnnonce), "le " + nom + " s'annonce avant le rôdeur");
            var lesPlusLents = new[] { "tireur", "lourd", MORTIER };
            foreach (var nom in lesPlusLents)
            {
                var autre = Livre(nom);
                Assert.That(rodeur.tempsDAnnonce, Is.LessThan(autre.tempsDAnnonce), "le " + nom + " s'annonce aussi vite que le rôdeur");
                Assert.That(rodeur.vitesseDApproche, Is.GreaterThan(autre.vitesseDApproche), "le " + nom + " approche aussi vite que le rôdeur");
            }
            var pillard = Livre("contact");
            Assert.That(pillard.tempsDAnnonce, Is.LessThanOrEqualTo(rodeur.tempsDAnnonce), "le pillard s'annonce après le rôdeur");
            Assert.That(pillard.vitesseDApproche, Is.GreaterThan(rodeur.vitesseDApproche), "le pillard n'est pas plus vif que le rôdeur");
        }

        // Le mortier pilonne de loin : son disque tombe sur un héros posé à sa portée de déclenchement, et pas sur un héros
        // collé à lui. Le rôdeur, lui, frappe autour de lui : un héros collé est dans son disque.
        [Test]
        public void LeDisqueDuMortierTombeLoinDevantLuiEtEpargneLeHerosColle()
        {
            float rayonDuHeros = RayonDuHeros();
            var mortier = Livre(MORTIER);
            var attaque = Attaque(mortier);
            Assert.That(attaque.Forme, Is.EqualTo(FormeDeLaZone.Disque));
            Assert.That(attaque.Centre.x, Is.EqualTo(mortier.avanceeDeLaZone).Within(1e-4f), "le disque n'est pas posé à son avancée devant le mortier");
            Assert.That(attaque.Touche(Vector2.right * mortier.porteeDeDeclenchement, rayonDuHeros), Is.True, "le héros posé à la portée du mortier n'est pas dans son disque");
            float colle = mortier.rayonDuCorps + rayonDuHeros;
            Assert.That(attaque.Touche(Vector2.right * colle, rayonDuHeros), Is.False, "le héros collé au mortier est dans son disque : il ne peut pas le faire taire au contact");
            Assert.That(attaque.Touche(Vector2.up * colle, rayonDuHeros), Is.False, "le héros collé au flanc du mortier est dans son disque");

            var rodeur = Livre(RODEUR);
            Assert.That(Attaque(rodeur).Touche(Vector2.right * (rodeur.rayonDuCorps + rayonDuHeros), rayonDuHeros), Is.True, "le héros collé au rôdeur n'est pas dans son disque");
        }

        // Une note et un nom à l'écran par type, les deux boss compris (le premier et le sonneur) : aucun n'est porté par deux.
        [Test]
        public void ChaqueNoteEtChaqueNomALEcranNAppartiennentQuAUnType()
        {
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            var types = catalogue.Noms().Select(catalogue.Trouver).ToList();
            Assert.That(catalogue.boss, Is.Not.Null, "le catalogue n'a pas de boss : le contrôle ne prouve rien");
            var sonneur = AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(SonneurTests.CHEMIN_DES_REGLAGES);
            Assert.That(sonneur, Is.Not.Null, "le sonneur n'est pas à " + SonneurTests.CHEMIN_DES_REGLAGES + " : le contrôle ne prouve rien");
            var notes = types.Select(t => (qui: t.type, note: t.frequenceDuSon))
                .Concat(catalogue.boss.attaques.Select(a => (qui: "boss, " + a.nom, note: a.frequenceDuSon)))
                .Concat(sonneur.attaques.Select(a => (qui: "sonneur, " + a.nom, note: a.frequenceDuSon))).ToList();
            Assert.That(notes.Select(n => n.note), Has.All.GreaterThan(0f));
            var doublees = notes.GroupBy(n => n.note).Where(g => g.Count() > 1).Select(g => string.Join(" et ", g.Select(n => n.qui)) + " : " + g.Key + " Hz").ToList();
            Assert.That(doublees, Is.Empty, "deux sources portent la même note :\n" + string.Join("\n", doublees));
            var noms = types.Select(t => t.nomALEcran).Append(catalogue.boss.nomALEcran).Append(sonneur.nomALEcran).ToList();
            Assert.That(noms, Has.All.Not.Null.And.All.Not.Empty);
            Assert.That(noms.Distinct().Count(), Is.EqualTo(noms.Count), "deux types ont le même nom à l'écran : " + string.Join(", ", noms));
            Assert.That(Livre(RODEUR).frequenceDuSon, Is.EqualTo(392f));
            Assert.That(Livre(MORTIER).frequenceDuSon, Is.EqualTo(110f));
        }

        // Le rouge : un rôdeur qui reprend la note du battant du sonneur est vu.
        [Test]
        public void UnRodeurALaNoteDuSonneurEstVu()
        {
            var sonneur = AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(SonneurTests.CHEMIN_DES_REGLAGES);
            Assert.That(sonneur, Is.Not.Null, "le sonneur n'est pas à " + SonneurTests.CHEMIN_DES_REGLAGES);
            Assert.That(sonneur.attaques, Is.Not.Empty, "le sonneur n'a aucune attaque : le contrôle ne prouve rien");
            var catalogue = Object.Instantiate(TroisEnnemisTests.CatalogueLivre());
            aDetruire.Add(catalogue);
            var rodeur = TroisEnnemisTests.ReglageLivre(RODEUR);
            aDetruire.Add(rodeur);
            rodeur.frequenceDuSon = sonneur.attaques[0].frequenceDuSon;
            catalogue.types = catalogue.types.Select(t => t != null && t.type == RODEUR ? rodeur : t).ToArray();
            var fautes = SonneurTests.NotesDejaPrises(sonneur, catalogue, catalogue.boss);
            Assert.That(fautes, Has.Some.Contains(RODEUR), "un rôdeur à la note du sonneur n'est pas vu");
        }

        // La pose armée de chaque type du catalogue, et de chaque boss, quitte le repos et tient sous le débord maximal, sur son
        // propre corps ; le vacillement aussi, dans les deux sens.
        [Test]
        public void LaPoseArmeeDeChaqueTypeTientSousLeDebordMaximal()
        {
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            var corps = PosesDuCorpsTests.CorpsLivres();
            Assert.That(corps.debordMaximal, Is.GreaterThan(0f));
            var vus = new List<string>();
            foreach (var nom in catalogue.Noms())
            {
                var r = catalogue.Trouver(nom);
                Assert.That(corps.Trouver(nom, out var g), Is.True, nom + " n'a pas de gestes");
                var armee = g.armee + (r.avanceDuDepart > 0 ? g.recul : PoseDuCorps.Repos);
                Assert.That(PoseDuCorps.Ecart(g.armee, r.hauteurDuCorps, r.rayonDuCorps), Is.GreaterThan(GestesDesEnnemisTests.ECARTE_M), nom + " armé ne quitte pas le repos");
                Assert.That(PoseDuCorps.Debord(armee, r.hauteurDuCorps, r.rayonDuCorps), Is.LessThanOrEqualTo(corps.debordMaximal), nom + " armé déborde au-delà du plafond");
                Assert.That(PoseDuCorps.Debord(g.vacillement, r.hauteurDuCorps, r.rayonDuCorps), Is.LessThanOrEqualTo(corps.debordMaximal), nom + " qui vacille déborde");
                Assert.That(PoseDuCorps.Debord(g.vacillement * -1, r.hauteurDuCorps, r.rayonDuCorps), Is.LessThanOrEqualTo(corps.debordMaximal), nom + " qui vacille de l'autre côté déborde");
                vus.Add(nom);
            }
            Assert.That(vus, Is.SupersetOf(new[] { RODEUR, MORTIER }), "les poses des Orgues ne sont pas jugées");

            // Chaque boss des autres lieux, sur son propre corps : sa pose armée quitte le repos, et ni elle ni son vacillement
            // ne dépassent le plafond.
            Assert.That(catalogue.autresBoss, Is.Not.Null.And.Not.Empty, "aucun boss d'un autre lieu : le contrôle ne prouve rien");
            foreach (var b in catalogue.autresBoss)
            {
                Assert.That(corps.Trouver(b.type, out var g), Is.True, b.type + " n'a pas de gestes");
                Assert.That(PoseDuCorps.Ecart(g.armee, b.hauteurDuCorps, b.rayonDuCorps), Is.GreaterThan(GestesDesEnnemisTests.ECARTE_M), b.type + " armé ne quitte pas le repos");
                Assert.That(PoseDuCorps.Debord(g.armee, b.hauteurDuCorps, b.rayonDuCorps), Is.LessThanOrEqualTo(corps.debordMaximal), b.type + " armé déborde au-delà du plafond");
                Assert.That(PoseDuCorps.Debord(g.vacillement, b.hauteurDuCorps, b.rayonDuCorps), Is.LessThanOrEqualTo(corps.debordMaximal), b.type + " qui vacille déborde");
                Assert.That(PoseDuCorps.Debord(g.vacillement * -1, b.hauteurDuCorps, b.rayonDuCorps), Is.LessThanOrEqualTo(corps.debordMaximal), b.type + " qui vacille de l'autre côté déborde");
            }
        }
    }
}
