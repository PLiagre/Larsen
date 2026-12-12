using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Larsen.Tests
{
    // Garde ce qui fait entrer un personnage de Meshy dans le jeu par `Modeles/<nom>/` : son calage mesuré sur ses
    // animations (`MesureDuCalage`), la pose que la capture d'un personnage livré refuse (`PersonnageEnScene.Fautes`), et
    // ce que l'intégration d'un slot `modele:<nom>` refuse. Le corps d'essai (`Modeles/brandr-essai/`), généré par Meshy et
    // livré tel quel, en est la preuve : il joue ses gestes sur son avatar humanoïde, porte sa texture, et son calage mesuré
    // se lit comme un calage du héros.
    public class PersonnagesDeMeshyTests
    {
        const string NOM = "brandr-essai";
        const string DOSSIER = ImportDesModeles.DOSSIER + "/" + NOM;
        const string CORPS = DOSSIER + "/" + NOM + ".fbx";

        readonly List<Object> aDetruire = new List<Object>();

        [TearDown]
        public void Ranger()
        {
            foreach (var o in aDetruire)
                if (o != null) Object.DestroyImmediate(o);
            aDetruire.Clear();
        }

        GameObject PoserLeCorps()
        {
            var modele = AssetDatabase.LoadAssetAtPath<GameObject>(CORPS);
            Assert.That(modele, Is.Not.Null, CORPS + " est introuvable");
            var corps = Object.Instantiate(modele);
            aDetruire.Add(corps);
            return corps;
        }

        static List<Vector3> Suite(int n, System.Func<int, Vector3> place) => Enumerable.Range(0, n).Select(place).ToList();

        [Test]
        public void LePicEstLaPlusGrandeValeurEtUneSuiteVideOuNulleNEnAPas()
        {
            Assert.That(MesureDuCalage.Pic(new List<float>()), Is.EqualTo(-1));
            Assert.That(MesureDuCalage.Pic(new List<float> { 0, 0, 0 }), Is.EqualTo(-1));
            Assert.That(MesureDuCalage.Pic(new List<float> { 1, 3, 2 }), Is.EqualTo(1));
        }

        [Test]
        public void LeCoupEstLaFenetreAutourDuPicEtLaGardeCelleAuDessusDuSeuil()
        {
            Assert.That(MesureDuCalage.FenetreAutourDuPic(new List<float> { 0, 1, 4, 5, 3, 1, 4 }, 0.5f), Is.EqualTo((2, 4)),
                "le coup s'arrête à la première image sous le seuil, même si une autre la dépasse plus loin");
            Assert.That(MesureDuCalage.FenetreAutourDuPic(new List<float>(), 0.5f), Is.EqualTo((-1, -1)));
            Assert.That(MesureDuCalage.FenetreAuDessus(new List<float> { 0, 0, 1, 1, 1, 0 }, 0.8f), Is.EqualTo((2, 4)));
            Assert.That(MesureDuCalage.FenetreAuDessus(new List<float> { 2, 2, 2 }, 0.8f), Is.EqualTo((-1, -1)), "une suite plate n'a pas de garde");
        }

        // Une course sur place glisse son pied posé sous un bassin immobile ; une course qui avance garde ses pieds posés sous
        // un bassin qui avance : les deux disent les mètres d'un cycle. Des suites vides n'en disent rien.
        [Test]
        public void UnCycleSeMesureSurPlaceCommeEnAvancant()
        {
            const int ips = 10, n = 11;
            var leve = Suite(n, i => new Vector3(0, 0.3f, 0));
            leve[0] = new Vector3(0, 0, 0);
            var surPlace = MesureDuCalage.MetresParCycle(Suite(n, i => Vector3.up), Suite(n, i => new Vector3(0, 0, -0.2f * i)), leve, ips, 1f, 0.04f);
            Assert.That(surPlace, Is.EqualTo(2f).Within(1e-4f));

            var enAvancant = MesureDuCalage.MetresParCycle(Suite(n, i => new Vector3(0, 1, 0.2f * i)), Suite(n, i => Vector3.zero), leve, ips, 1f, 0.04f);
            Assert.That(enAvancant, Is.EqualTo(2f).Within(1e-4f));

            Assert.That(MesureDuCalage.MetresParCycle(new List<Vector3>(), new List<Vector3>(), new List<Vector3>(), ips, 1f, 0.04f), Is.EqualTo(-1f));
        }

        // Une pointe qui ne bouge pas n'a pas de pic : le coup tient quand même une image, au début de l'animation.
        [Test]
        public void UnCoupSansPicDureUneImageDansSonAnimation()
        {
            var lecture = new MesureDuCalage.Lecture { duree = 0.4f, ips = 10 };
            for (int i = 0; i < 5; i++)
            {
                lecture.bassin.Add(Vector3.up);
                lecture.pointe.Add(Vector3.one);
            }
            var reglages = ScriptableObject.CreateInstance<ReglagesDeLaMesure>();
            aDetruire.Add(reglages);
            var coup = MesureDuCalage.MesurerUnGeste("attaque", lecture, CalageDesGestes.HEROS, reglages);
            Assert.That(coup.repere, Is.EqualTo(CalageDesGestes.COUP));
            Assert.That(coup.debut, Is.EqualTo(0f));
            Assert.That(coup.fin, Is.EqualTo(0.1f).Within(1e-5f));
        }

        [Test]
        public void LeJeuDeGestesSeLitAuxFichiersDuDossier()
        {
            var heros = CalageDesGestes.GESTES_DU_HEROS.Select(g => NOM + "@" + g + ".fbx").ToList();
            Assert.That(MesureDuCalage.JeuPorte(NOM, heros), Is.SameAs(CalageDesGestes.HEROS));
            var ennemi = CalageDesGestes.GESTES_D_UN_ENNEMI.Select(g => NOM + "@" + g + ".fbx").ToList();
            Assert.That(MesureDuCalage.JeuPorte(NOM, ennemi), Is.SameAs(CalageDesGestes.ENNEMI));
            Assert.That(MesureDuCalage.JeuPorte(NOM, heros.Skip(1)), Is.Null, "sans son repos, le dossier ne porte aucun jeu complet");
        }

        // Le calage mesuré du corps d'essai se lit comme un calage du héros, et tient dans ses animations.
        [Test]
        public void LeCalageMesureDuCorpsDEssaiTientCommeUnCalageDuHeros()
        {
            string chemin = Path.Combine(Application.dataPath, "..", DOSSIER, CalageDesGestes.FICHIER_DE_CALAGE);
            Assert.That(File.Exists(chemin), Is.True, "le corps d'essai n'a pas de calage");
            string texte = File.ReadAllText(chemin);
            Assert.That(texte, Does.Contain(MesureDuCalage.MARQUE), "le calage du corps d'essai doit dire qu'il est mesuré");
            var durees = CalageDesGestes.GESTES_DU_HEROS.ToDictionary(g => g, g => ControleDesModeles.AnimationDe(DOSSIER + "/" + NOM + "@" + g + ".fbx").length);
            var fautes = CalageDesGestes.FautesDuCalage(CalageDesGestes.LireLeCalage(texte), durees, CalageDesGestes.HEROS);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        [Test]
        public void LeCorpsDEssaiSePoseTelQuel()
        {
            var fautes = PersonnageEnScene.Fautes(PoserLeCorps());
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // Sans avatar humanoïde, les gestes ne se rejouent pas sur le squelette : le corps est refusé, qu'il n'ait pas
        // d'avatar, un avatar générique, ou pas d'Animator.
        [Test]
        public void UnCorpsSansAvatarHumanoideEstRefuse()
        {
            var sansAvatar = PoserLeCorps();
            sansAvatar.GetComponent<Animator>().avatar = null;
            Assert.That(PersonnageEnScene.Fautes(sansAvatar), Has.Some.Contains("avatar humanoïde"));

            var generique = PoserLeCorps();
            var avatar = AvatarBuilder.BuildGenericAvatar(generique, "");
            aDetruire.Add(avatar);
            Assert.That(avatar.isValid && !avatar.isHuman, Is.True, "l'avatar générique doit être valide et non humain");
            generique.GetComponent<Animator>().avatar = avatar;
            Assert.That(PersonnageEnScene.Fautes(generique), Has.Some.Contains("avatar humanoïde"));

            var sansAnimator = PoserLeCorps();
            Object.DestroyImmediate(sansAnimator.GetComponent<Animator>());
            Assert.That(PersonnageEnScene.Fautes(sansAnimator), Has.Some.Contains("Animator"));
        }

        // Une matière à contours sans texture et blanche est celle que l'import bâtit quand il ne trouve pas la texture du
        // FBX : le corps rendrait blanc. Avec sa texture, ou avec un ton, elle passe.
        [Test]
        public void UnCorpsResteBlancSansSaTextureEstRefuse()
        {
            var corps = PoserLeCorps();
            var rendu = corps.GetComponentsInChildren<Renderer>(true).First();
            var origine = rendu.sharedMaterial;
            Assert.That(origine.GetTexture("_BaseMap"), Is.Not.Null, "la matière du corps d'essai doit porter la texture extraite de son FBX");

            var blanche = new Material(origine) { name = "blanche" };
            aDetruire.Add(blanche);
            blanche.SetTexture("_BaseMap", null);
            blanche.SetColor("_BaseColor", Color.white);
            rendu.sharedMaterials = Enumerable.Repeat(blanche, rendu.sharedMaterials.Length).ToArray();
            Assert.That(PersonnageEnScene.Fautes(corps), Has.Some.Contains("ni texture ni ton"));

            blanche.SetColor("_BaseColor", new Color(0.4f, 0.5f, 0.6f));
            Assert.That(PersonnageEnScene.Fautes(corps), Is.Empty, "un ton choisi n'est pas une texture perdue");
        }

        [TestCase("modele:", DOSSIER + "/provenance.txt", "se nomme par son dossier")]
        [TestCase("modele:autre", DOSSIER + "/provenance.txt", "doit être livré dans")]
        public void UnPersonnageMalLivreEstRefuseSansToucherAuCatalogue(string slot, string chemin, string raison)
        {
            string catalogue = "Assets/Larsen/Tests/catalogue-jamais-ecrit.asset";
            bool ok = IntegrationStudio.IntegrerDansCatalogue(slot, new[] { chemin }, out string message, catalogue);
            Assert.That(ok, Is.False, message);
            Assert.That(message, Does.Contain(raison));
            Assert.That(File.Exists(Path.Combine(Application.dataPath, "..", catalogue)), Is.False, "un personnage n'entre jamais au catalogue");
        }
    }
}
