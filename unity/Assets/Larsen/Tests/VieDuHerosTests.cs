using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La vie du héros : ses points de départ viennent du réglage, un coup reçu en retire ses dégâts, l'éclaire en
    // blanc et fait trembler la caméra, et à zéro le héros tombe et l'annonce une seule fois. Le héros est posé loin
    // de l'arène et détruit après chaque test.
    public class VieDuHerosTests
    {
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");
        static readonly Vector3 AILLEURS = new Vector3(300, 0, -300);

        ReglagesDuHeros reglages;
        ControleDuHeros controle;
        Renderer corps;
        Renderer eclat;
        int chutes;

        [SetUp]
        public void Preparer()
        {
            reglages = HerosTests.ReglageLivre();
            var objet = new GameObject("Héros d'essai");
            corps = objet.AddComponent<MeshRenderer>();
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            eclat = new GameObject("Éclat d'essai").AddComponent<MeshRenderer>();
            eclat.transform.SetParent(objet.transform);
            controle.eclat = eclat;
            eclat.enabled = false;
            controle.Placer(AILLEURS + Vector3.up);
            controle.EstTombe += () => chutes++;
            chutes = 0;
        }

        [TearDown]
        public void Ranger()
        {
            Object.DestroyImmediate(controle.gameObject);
            Object.DestroyImmediate(reglages);
        }

        [Test]
        public void LeHerosCommenceAvecLesPointsDeVieDuReglage()
        {
            Assert.That(reglages.pointsDeVie, Is.GreaterThan(1), "le réglage n'a pas assez de points de vie pour que le test prouve quelque chose");
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie));
            Assert.That(controle.Tombe, Is.False);
        }

        [Test]
        public void LesPointsDeVieViennentDuReglage()
        {
            reglages.pointsDeVie += 3;
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie));
        }

        [Test]
        public void UnCoupRecuRetireSesDegatsEclaireEtFaitTrembler()
        {
            Assert.That(controle.Tremblement.EnCours, Is.False);
            controle.Recevoir(1);
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie - 1));
            Assert.That(controle.CoupsRecus, Is.EqualTo(1));
            Assert.That(controle.Tremblement.EnCours, Is.True, "la caméra ne tremble pas au coup reçu");
            Assert.That(controle.Eclaire, Is.True);
            Assert.That(CouleurPeinte(corps), Is.EqualTo(Color.white), "le héros touché ne s'éclaire pas en blanc");
            Assert.That(eclat.HasPropertyBlock(), Is.False, "l'éclat d'impact est peint par le coup reçu");
            Assert.That(chutes, Is.EqualTo(0));
        }

        [Test]
        public void LEclairSEteintAuBoutDeSaDuree()
        {
            controle.Recevoir(1);
            controle.Avancer(reglages.dureeDeLEclairDuHeros / 2);
            Assert.That(controle.Eclaire, Is.True, "l'éclair s'éteint avant sa durée");
            controle.Avancer(reglages.dureeDeLEclairDuHeros);
            Assert.That(controle.Eclaire, Is.False, "l'éclair dure au-delà de sa durée");
            Assert.That(corps.HasPropertyBlock(), Is.False, "le héros reste blanc");
        }

        [Test]
        public void AZeroLeHerosTombeEtLAnnonceUneSeuleFois()
        {
            controle.Recevoir(reglages.pointsDeVie - 1);
            Assert.That(controle.Tombe, Is.False);
            Assert.That(chutes, Is.EqualTo(0));

            controle.Recevoir(reglages.pointsDeVie);
            Assert.That(controle.PointsDeVie, Is.EqualTo(0), "les points de vie descendent sous zéro");
            Assert.That(controle.Tombe, Is.True);
            Assert.That(chutes, Is.EqualTo(1));

            controle.Recevoir(1);
            Assert.That(chutes, Is.EqualTo(1), "la chute est annoncée deux fois");
            Assert.That(controle.CoupsRecus, Is.EqualTo(2), "le héros tombé reçoit encore des coups");
        }

        [Test]
        public void UnCoupDeDegatsNegatifsEstRefuse()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => controle.Recevoir(-1));
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie));
        }

        static Color CouleurPeinte(Renderer rendu)
        {
            var bloc = new MaterialPropertyBlock();
            rendu.GetPropertyBlock(bloc);
            return bloc.GetColor(COULEUR);
        }
    }
}
