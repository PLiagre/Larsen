using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le son de l'interface : choisir une autre ligne de la pause ou en valider une, relancer depuis l'écran de mort ou
    // de fin, fait sonner `ui_clic` du catalogue, une fois par geste, à l'image qui suit. Un choix de la ligne déjà
    // choisie ne sonne pas ; sans `ui_clic` au catalogue, rien ne sonne ; un écran vu pour la première fois ne sonne pas
    // pour ce qu'il a déjà fait. En EditMode, l'image de l'habilleur est `SuivreLInterface`.
    // La pause, l'écran de mort et l'écran de fin sont posés sans rien relié (la pause fermée, aucune relance qui touche
    // un héros) : les compteurs montent, et rien d'autre ne bouge. Les écrans d'une scène ouverte sont suivis aussi : on
    // compte donc par différence, après un premier suivi.
    public class SonDeLInterfaceTests
    {
        const string CLIC = HabilleurStudio.SON_DE_L_INTERFACE;

        readonly List<Object> poses = new List<Object>();
        HabilleurStudio habilleur;
        EcranDuTemps pause;
        EcranDeMort mort;
        EcranDeFin fin;

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            habilleur = null;
            pause = null;
            mort = null;
            fin = null;
        }

        T Poser<T>(T objet) where T : Object
        {
            poses.Add(objet);
            return objet;
        }

        // Un catalogue qui porte `cle`, avec un clip de quoi partir.
        CatalogueDesAssetsStudio Catalogue(string cle)
        {
            var catalogue = Poser(ScriptableObject.CreateInstance<CatalogueDesAssetsStudio>());
            var clip = Poser(AudioClip.Create("clic", 512, 1, 48000, false));
            catalogue.sons.Add(new EntreeSonStudio { cle = cle, clips = new[] { clip } });
            return catalogue;
        }

        // Pose l'habilleur sur `catalogue`, une pause, un écran de mort et un écran de fin, puis fait un premier suivi : les
        // écrans de l'essai (et ceux d'une scène ouverte) prennent leur compte sans rien jouer.
        void Preparer(CatalogueDesAssetsStudio catalogue)
        {
            habilleur = Poser(new GameObject("Habilleur d'essai")).AddComponent<HabilleurStudio>();
            habilleur.catalogue = catalogue;
            pause = Poser(new GameObject("Pause d'essai")).AddComponent<EcranDuTemps>();
            mort = Poser(new GameObject("Écran de mort d'essai")).AddComponent<EcranDeMort>();
            fin = Poser(new GameObject("Écran de fin d'essai")).AddComponent<EcranDeFin>();
            var relance = Poser(new GameObject("Relance d'essai")).AddComponent<Relance>();
            mort.relance = relance;
            fin.relance = relance;
            habilleur.SuivreLInterface();
        }

        // Rouge d'abord : sans le suivi, choisir et valider ne feraient rien sonner ; avec lui, chacun sonne une fois, et
        // choisir la ligne déjà choisie ne sonne pas.
        [Test]
        public void ChoisirUneAutreLigneEtValiderSonnentDeuxFois()
        {
            Preparer(Catalogue(CLIC));
            int avant = habilleur.Joues(CLIC);

            var autre = pause.Ligne == LigneDeLEcran.CommandesEtRegles ? LigneDeLEcran.Reprendre : LigneDeLEcran.CommandesEtRegles;
            pause.Choisir(autre);
            habilleur.SuivreLInterface();
            Assert.That(habilleur.Joues(CLIC), Is.EqualTo(avant + 1), "choisir une autre ligne n'a pas fait sonner une fois");

            pause.Valider();
            habilleur.SuivreLInterface();
            Assert.That(habilleur.Joues(CLIC), Is.EqualTo(avant + 2), "valider n'a pas fait sonner une fois de plus");

            pause.Choisir(pause.Ligne);
            habilleur.SuivreLInterface();
            Assert.That(habilleur.Joues(CLIC), Is.EqualTo(avant + 2), "choisir la ligne déjà choisie a sonné");
        }

        // La ligne « Répertoire » sonne comme les autres : la choisir une fois, la valider une fois, quelle que soit la page
        // qu'elle ouvre.
        [Test]
        public void LaLigneRepertoireSonneAuChoixEtALaValidation()
        {
            Preparer(Catalogue(CLIC));
            int avant = habilleur.Joues(CLIC);

            pause.Choisir(LigneDeLEcran.Repertoire);
            habilleur.SuivreLInterface();
            Assert.That(habilleur.Joues(CLIC), Is.EqualTo(avant + 1), "choisir « Répertoire » n'a pas fait sonner une fois");

            pause.Valider();
            habilleur.SuivreLInterface();
            Assert.That(habilleur.Joues(CLIC), Is.EqualTo(avant + 2), "valider « Répertoire » n'a pas fait sonner une fois de plus");
        }

        // Rouge d'abord : relancer depuis l'écran de mort sonne une fois, puis depuis l'écran de fin une fois, et chacun a
        // compté une validation.
        [Test]
        public void LaRelanceDesEcransDeMortEtDeFinSonneUneFoisChacune()
        {
            Preparer(Catalogue(CLIC));
            int avant = habilleur.Joues(CLIC);

            mort.Relancer();
            habilleur.SuivreLInterface();
            Assert.That(habilleur.Joues(CLIC), Is.EqualTo(avant + 1), "relancer depuis l'écran de mort n'a pas fait sonner une fois");

            fin.Relancer();
            habilleur.SuivreLInterface();
            Assert.That(habilleur.Joues(CLIC), Is.EqualTo(avant + 2), "relancer depuis l'écran de fin n'a pas fait sonner une fois");

            Assert.That(mort.Validations, Is.EqualTo(1));
            Assert.That(fin.Validations, Is.EqualTo(1));
        }

        // Rouge d'abord : le catalogue n'a pas `ui_clic` (un autre son seulement) : choisir, valider et relancer ne
        // font rien sonner.
        [Test]
        public void SansClipRienNEstCompte()
        {
            Preparer(Catalogue(HabilleurStudio.SON_IMPACT));

            pause.Choisir(LigneDeLEcran.CommandesEtRegles);
            pause.Valider();
            mort.Relancer();
            fin.Relancer();
            habilleur.SuivreLInterface();

            Assert.That(pause.Choix, Is.GreaterThan(0), "la pause n'a rien compté : l'essai ne prouve rien");
            Assert.That(habilleur.Joues(CLIC), Is.EqualTo(0));
        }

        // Rouge d'abord : un écran dont le compteur a déjà monté avant le premier suivi ne fait rien sonner à ce premier
        // suivi ; le geste suivant, lui, sonne.
        [Test]
        public void UnEcranVuPourLaPremiereFoisNeSonnePas()
        {
            var catalogue = Catalogue(CLIC);
            habilleur = Poser(new GameObject("Habilleur d'essai")).AddComponent<HabilleurStudio>();
            habilleur.catalogue = catalogue;
            mort = Poser(new GameObject("Écran de mort d'essai")).AddComponent<EcranDeMort>();
            mort.relance = Poser(new GameObject("Relance d'essai")).AddComponent<Relance>();
            mort.Relancer();
            Assert.That(mort.Validations, Is.EqualTo(1), "l'écran n'a pas compté sa relance : l'essai ne prouve rien");

            habilleur.SuivreLInterface();
            Assert.That(habilleur.Joues(CLIC), Is.EqualTo(0), "un écran vu pour la première fois a fait sonner son passé");

            mort.Relancer();
            habilleur.SuivreLInterface();
            Assert.That(habilleur.Joues(CLIC), Is.EqualTo(1), "le geste qui suit le premier suivi n'a pas sonné");
        }
    }
}
