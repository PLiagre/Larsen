using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Un héros sans scène mené image par image, comme `ControleDuHeros` le mène : à chaque image, le stick, puis la
    // pression de l'image, puis le pas de jeu de l'automate ; ensuite son animation (`AnimationDuHeros`) lit l'automate, la
    // distance qu'il a parcourue, la chute et les coups reçus. Avec le corps livré, un lecteur (`LecteurDuSquelette`) pose son
    // squelette, et `Pose` en lit les os. Une image de 0 seconde est un arrêt sur image : rien ne passe.
    sealed class BancDuHeros : IDisposable
    {
        public readonly ReglagesDuHeros reglages;
        public readonly ReglagesDesModeles modeles;
        public readonly CorpsDuHeros corps;
        readonly bool reglagesAMoi;
        GameObject instance;

        public Heros Automate { get; private set; }
        public AnimationDuHeros Animation { get; private set; }
        public Animator Animateur { get; private set; }
        public LecteurDuSquelette Lecteur { get; private set; }
        public Vector2 Stick;
        public bool Tombe;
        public int CoupsRecus;
        // Les secondes de jeu menées depuis le départ.
        public double Temps { get; private set; }

        // Les réglages du héros livrés (copiés) sauf `reglagesDuHeros`, ceux des modèles livrés sauf `reglagesDesModeles`, le
        // corps livré sauf `corpsDuBanc` (que l'appelant détruit) ; avec `avecLeCorps`, le corps posé dans la scène et son
        // lecteur.
        public BancDuHeros(bool avecLeCorps, ReglagesDuHeros reglagesDuHeros = null, ReglagesDesModeles reglagesDesModeles = null, CorpsDuHeros corpsDuBanc = null)
        {
            reglagesAMoi = reglagesDuHeros == null;
            reglages = reglagesDuHeros != null ? reglagesDuHeros : HerosTests.ReglageLivre();
            modeles = reglagesDesModeles != null ? reglagesDesModeles : ModelesLivres();
            corps = corpsDuBanc != null ? corpsDuBanc : CorpsLivre();
            if (avecLeCorps)
            {
                Assert.That(corps.corps, Is.Not.Null, "le corps du héros n'a pas de modèle");
                instance = Object.Instantiate(corps.corps);
                Animateur = instance.GetComponent<Animator>();
                Assert.That(Animateur, Is.Not.Null, "le corps du héros n'a pas d'Animator");
                Lecteur = new LecteurDuSquelette(Animateur, corps.Animations());
            }
            Recommencer();
        }

        public static ReglagesDesModeles ModelesLivres()
        {
            var modeles = AssetDatabase.LoadAssetAtPath<ReglagesDesModeles>(AnimationDuModeleTests.CHEMIN_DES_REGLAGES);
            Assert.That(modeles, Is.Not.Null, "les réglages des modèles ne sont pas à " + AnimationDuModeleTests.CHEMIN_DES_REGLAGES);
            return modeles;
        }

        public static CorpsDuHeros CorpsLivre()
        {
            var corps = AssetDatabase.LoadAssetAtPath<CorpsDuHeros>(CorpsDuHerosAuBuild.CHEMIN);
            Assert.That(corps, Is.Not.Null, CorpsDuHerosAuBuild.CHEMIN + " ne se charge pas");
            Assert.That(corps.Fautes(), Is.Empty, string.Join("\n", corps.Fautes()));
            return corps;
        }

        // Le corps que donne le dossier du corps d'essai (`heros-essai`), ses neuf gestes et ses trois gestes facultatifs,
        // sans faute ; non enregistré, l'appelant le détruit.
        public static CorpsDuHeros CorpsDEssai()
        {
            var ecartes = new System.Collections.Generic.List<string>();
            var corps = CorpsDuHerosAuBuild.CorpsDuDossier(ModelesTests.NOM_D_ESSAI, ecartes);
            Assert.That(ecartes, Is.Empty, string.Join("\n", ecartes));
            Assert.That(corps.Fautes(), Is.Empty, string.Join("\n", corps.Fautes()));
            Assert.That(corps.GestesJouables(), Is.EquivalentTo(CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS), "le corps d'essai ne joue pas ses trois gestes facultatifs");
            return corps;
        }

        // Un héros neuf, libre, l'ultime chargé à plein, ni tombé ni touché, le stick lâché ; son animation pose son premier
        // geste, sans fondu.
        public void Recommencer()
        {
            Automate = new Heros(reglages);
            for (int i = 0; i < reglages.chargeMaximaleDeLUltime; i++) Automate.Charger();
            Animation = new AnimationDuHeros(reglages, modeles, corps);
            Stick = Vector2.zero;
            Tombe = false;
            CoupsRecus = 0;
            Temps = 0;
            Animation.Avancer(Automate, 0, 0, Tombe, CoupsRecus);
        }

        // La relance : un automate neuf, relevé, ses compteurs à zéro ; l'animation garde sa mémoire et doit la voir.
        public void Relancer()
        {
            Automate = new Heros(reglages);
            Tombe = false;
            CoupsRecus = 0;
        }

        // Une image de `dt` secondes de jeu, avec la pression `pression` s'il y en a une ; vrai si elle part (ou sans
        // pression).
        public bool Image(float dt, ActionDuHeros? pression = null)
        {
            Automate.Diriger(Stick);
            bool partie = !pression.HasValue || Automate.Presser(pression.Value, Vector2.zero);
            var deplacement = Automate.Avancer(dt);
            Animation.Avancer(Automate, dt, deplacement.magnitude, Tombe, CoupsRecus);
            Temps += dt;
            return partie;
        }

        // La pose du squelette, que le lecteur prend de l'animation.
        public Quaternion[] Pose()
        {
            Assert.That(Lecteur, Is.Not.Null, "le banc n'a pas de corps : il ne pose rien");
            Lecteur.Poser(Animation);
            return SautDePose.LirePose(Animateur);
        }

        public void Dispose()
        {
            Lecteur?.Dispose();
            Lecteur = null;
            if (instance != null) Object.DestroyImmediate(instance);
            if (reglagesAMoi && reglages != null) Object.DestroyImmediate(reglages);
        }
    }
}
