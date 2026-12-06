using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Larsen.Tests
{
    // Le mannequin face au boss, dans la scène d'essai de la run (« RunEnSceneEnEssai ») où un mannequin est posé, comme
    // dans l'arène, et relié au boss. Ses cas aux Orgues ont besoin de deux lieux : la scène lit le fichier de run complet
    // gardé (`RunDesDeuxLieux.txt`), dont la fonderie est celle du jeu.
    //   - Avant le combat, il se voit, et le nom au-dessus de lui aussi.
    //   - À l'image où le boss est engagé, par son cercle comme par la porte de la run, à la fonderie comme aux Orgues, il
    //     se retire avec son nom : à l'instant même où le boss entre (`ControleDuBoss.EstEntre`), il ne se voit plus, ne se
    //     touche plus, et son nom non plus.
    //   - La relance le rend, son nom réécrit.
    //   - En salle, il reste où il est, avec son nom.
    //   - Rouge d'abord : un boss qui n'est relié à aucun mannequin le laisse dans l'arène avec son nom, et le contrôle le voit.
    public class MannequinFaceAuBossTests : RunEnSceneEnEssai
    {
        Mannequin mannequin;

        protected override string CheminDuFichierDeRun => CHEMIN_DE_LA_RUN_COMPLETE;

        public override void Setup()
        {
            base.Setup();
            // Au sud de l'arrivée du boss, là où l'arène pose le sien, à l'écart des deux cercles et des portes.
            var corps = Poser(GameObject.CreatePrimitive(PrimitiveType.Capsule));
            corps.name = "Mannequin d'essai";
            corps.transform.position = AILLEURS + new Vector3(0, 1, 2.5f);
            mannequin = corps.AddComponent<Mannequin>();
            mannequin.reglages = reglages;
            mannequin.Brancher();
            mannequin.Fabriquer();
            boss.mannequin = mannequin;
            Physics.SyncTransforms();
        }

        // Ce qui se voit encore du mannequin : vide quand il est retiré avec son nom.
        static List<string> CeQuiSeVoit(Mannequin m)
        {
            var vus = new List<string>();
            if (m.gameObject.activeInHierarchy)
            {
                vus.Add("le mannequin est allumé");
                foreach (var rendu in m.GetComponentsInChildren<Renderer>())
                    if (rendu.enabled) vus.Add("le rendu « " + rendu.name + " » du mannequin se voit");
                if (Cible.Toutes.Contains(m)) vus.Add("le mannequin se touche encore");
            }
            var toile = m.Toile;
            if (toile != null && toile.enabled && toile.gameObject.activeInHierarchy) vus.Add("le nom du mannequin se voit : « " + m.Ecrit + " »");
            return vus;
        }

        void IlEstLaAvecSonNom(string quand)
        {
            Assert.That(mannequin.Retire, Is.False, quand + " : le mannequin est retiré");
            Assert.That(mannequin.gameObject.activeInHierarchy, Is.True, quand + " : le mannequin est éteint");
            Assert.That(Cible.Toutes.Contains(mannequin), Is.True, quand + " : le mannequin ne se touche pas");
            Assert.That(mannequin.Toile, Is.Not.Null, quand + " : le mannequin n'a pas de nom");
            Assert.That(mannequin.Toile.enabled && mannequin.Toile.gameObject.activeInHierarchy, Is.True, quand + " : le nom du mannequin ne se voit pas");
            Assert.That(mannequin.Ecrit, Is.EqualTo(Mannequin.NOM), quand + " : le mannequin ne dit pas son nom");
        }

        // Retient, à l'instant où le boss entre, ce qui se voit encore du mannequin.
        List<string> SurveillerLEntree()
        {
            var vusALEntree = new List<string> { "le boss n'est pas entré" };
            boss.EstEntre += () =>
            {
                vusALEntree.Clear();
                vusALEntree.AddRange(CeQuiSeVoit(mannequin));
            };
            return vusALEntree;
        }

        // Le héros entre dans le cercle du boss du lieu choisi (les Orgues si `auxOrgues`) : le mannequin se retire avec son
        // nom à l'image où le boss est engagé ; la relance le rend.
        [TestCase(false, TestName = "LeMannequinSeRetireQuandLeCercleEngageLePremierBoss")]
        [TestCase(true, TestName = "LeMannequinSeRetireQuandLeCercleEngageLeSonneur")]
        public void LeCercleDuBossRetireLeMannequinEtLaRelanceLeRend(bool auxOrgues)
        {
            UtiliserUnFichierDuJoueur(null);
            if (auxOrgues) Assert.That(run.ChangerDeLieu(), Is.True);
            Image(atteint + PAS);
            IlEstLaAvecSonNom("avant le combat");
            var vusALEntree = SurveillerLEntree();

            controle.Placer(boss.cercle.position + Vector3.up);
            Physics.SyncTransforms();
            Image(atteint + PAS);
            Assert.That(boss.Engage, Is.True, "le héros dans le cercle n'engage pas le boss : le test ne prouve rien");
            Assert.That(boss.Fichier.name, Is.EqualTo(auxOrgues ? SonneurTests.NOM_DU_FICHIER : boss.fichier.name));
            Assert.That(vusALEntree, Is.Empty, "à l'image où le boss entre, le mannequin est encore là :\n" + string.Join("\n", vusALEntree));
            Assert.That(mannequin.Retire, Is.True);
            Jouer(atteint + PAS, atteint + 4);
            Assert.That(CeQuiSeVoit(mannequin), Is.Empty, "pendant le combat, le mannequin revient");

            relance.Relancer();
            IlEstLaAvecSonNom("après la relance");
        }

        // La porte du boss de la run, à la fonderie comme aux Orgues : le mannequin se retire avec son nom à l'image où elle
        // engage le boss ; la relance le rend. Dans les salles et les haltes d'avant, il reste là.
        [TestCase(false, TestName = "LeMannequinSeRetireQuandLaPorteEngageLePremierBoss")]
        [TestCase(true, TestName = "LeMannequinSeRetireQuandLaPorteEngageLeSonneur")]
        public void LaPorteDuBossRetireLeMannequinEtLaRelanceLeRend(bool auxOrgues)
        {
            UtiliserUnFichierDuJoueur(null);
            if (auxOrgues) Assert.That(run.ChangerDeLieu(), Is.True);
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            JouerJusquALaHalteDuBoss(ou => IlEstLaAvecSonNom(ou));
            IlEstLaAvecSonNom("à la halte du boss");
            var vusALEntree = SurveillerLEntree();

            Franchir(0);
            Assert.That(run.AuBoss && boss.Engage, Is.True, "la porte du boss n'engage pas le boss : le test ne prouve rien");
            Assert.That(boss.Fichier.name, Is.EqualTo(auxOrgues ? SonneurTests.NOM_DU_FICHIER : boss.fichier.name));
            Assert.That(vusALEntree, Is.Empty, "à l'image où la porte engage le boss, le mannequin est encore là :\n" + string.Join("\n", vusALEntree));
            Assert.That(mannequin.Retire, Is.True);

            controle.Recevoir(controle.PointsDeVie, boss.Reglages.nomALEcran);
            relance.Relancer();
            IlEstLaAvecSonNom("après la relance");
        }

        // En salle, le mannequin reste où il est, avec son nom.
        [Test]
        public void EnSalleLeMannequinReste()
        {
            UtiliserUnFichierDuJoueur(null);
            var place = mannequin.transform.position;
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Jouer(atteint + PAS, atteint + 8);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "la salle n'est pas en combat : le test ne prouve rien");
            IlEstLaAvecSonNom("en salle");
            Assert.That(mannequin.transform.position, Is.EqualTo(place), "le mannequin a bougé en salle");
        }

        // Rouge d'abord : un boss qui n'est relié à aucun mannequin, engagé par son cercle, le laisse dans l'arène avec son
        // nom, et le contrôle le voit.
        [Test]
        public void UnBossSansMannequinRelieLeLaisseEtLeControleLeVoit()
        {
            boss.mannequin = null;
            UtiliserUnFichierDuJoueur(null);
            Image(atteint + PAS);
            controle.Placer(boss.cercle.position + Vector3.up);
            Physics.SyncTransforms();
            Image(atteint + PAS);
            Assert.That(boss.Engage, Is.True, "le héros dans le cercle n'engage pas le boss : le test ne prouve rien");
            var vus = CeQuiSeVoit(mannequin);
            Assert.That(vus, Has.Some.StartsWith("le mannequin est allumé"), "le contrôle ne voit pas le mannequin resté dans l'arène");
            Assert.That(vus, Has.Some.StartsWith("le nom du mannequin se voit"), "le contrôle ne voit pas le nom resté au-dessus de lui");
        }
    }
}
