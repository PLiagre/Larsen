using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Larsen.Tests
{
    // La borne des lieux, dans la scène d'essai de la run (« RunEnSceneEnEssai ») avec une manette simulée : la borne
    // reliée comme celle de l'arène, au fichier de run complet et à ses deux lieux. La borne est gelée hors du build : ces
    // tests jugent son code sur le fichier complet gardé (`RunDesDeuxLieux.txt`).
    //   - Elle se dresse devant le cercle sans victoire, à sa place (`BorneDesLieux.Place`), en deux formes simples sans
    //     collision ni ombre portée, de ses deux couleurs ; le héros à sa place de départ ne l'a pas à portée.
    //   - À portée, le bouton d'équipement de la manette passe au lieu suivant, à tour de rôle : sa note sonne, le fichier
    //     du joueur l'enregistre, et le morceau des Orgues joue. Ni le combo ni l'ultime ne bougent.
    //   - Hors de portée, les entrées coupées (la pause), le combat suspendu ou le héros tombé, le bouton ne fait rien : ni
    //     lieu, ni note, ni fichier.
    //   - Le boss engagé ou la run partie, elle se retire, et le bouton pressé à sa place ne fait rien ; la relance la dresse
    //     de nouveau.
    //   - La carte du butin, reliée à la borne comme celle de l'arène : loin de la borne, elle est cachée et ne dit rien ; sur
    //     la borne, elle dit exactement deux lignes, le lieu où la borne mène puis les touches réelles du bouton, et la ligne
    //     passe de « orgues » à « fonderie » dès que le bouton a changé de lieu ; les entrées coupées la cachent, et la run
    //     partie, elle ne dit rien là où se tenait la borne.
    public class BorneDesLieuxTests : RunEnSceneEnEssai
    {
        Gamepad manette;
        BorneDesLieux borne;
        CarteDuButin carte;

        protected override string CheminDuFichierDeRun => CHEMIN_DE_LA_RUN_COMPLETE;

        public override void Setup()
        {
            base.Setup();
            manette = InputSystem.AddDevice<Gamepad>();
            // Hors du jeu lancé, le héros n'active pas ses entrées de lui-même.
            controle.Entrees.Activer();
            borne = Poser(new GameObject("Borne d'essai")).AddComponent<BorneDesLieux>();
            borne.reglages = reglagesDeLaRun;
            borne.run = run;
            borne.heros = controle;
            borne.seuil = seuil;
            borne.salle = salle;
            borne.boss = boss;
            borne.horloge = horloge;
            borne.matiere = salle.matiereDuCercle;
            carte = Poser(new GameObject("Carte d'essai")).AddComponent<CarteDuButin>();
            carte.seuil = seuil;
            carte.reglages = reglagesDuButin;
            carte.marchand = marchand;
            carte.borne = borne;
            carte.NomDeLaTouche = touche => touche.ToUpperInvariant();
        }

        public override void TearDown()
        {
            controle.Entrees.Dispose();
            base.TearDown();
        }

        // Une image jouée par le héros, puis par la borne, dans l'ordre du jeu.
        void ImageDeLaBorne()
        {
            controle.JouerUneImage(IMAGE_S);
            borne.Actualiser();
        }

        // Le bouton d'équipement de la manette pressé une image, puis relâché.
        void PresserEquiper()
        {
            Press(manette.buttonEast);
            ImageDeLaBorne();
            Release(manette.buttonEast);
            ImageDeLaBorne();
        }

        // Le héros posé sur la borne.
        void AllerALaBorne()
        {
            controle.Placer(borne.Position + Vector3.up);
            Physics.SyncTransforms();
        }

        // Rien n'a changé depuis le départ : la fonderie, aucun changement ni aucune note, et le fichier du joueur à `chemin`
        // n'est pas écrit.
        void RienNAChange(string chemin, string quand)
        {
            Assert.That(borne.Changements, Is.EqualTo(0), quand + " : le bouton change de lieu");
            Assert.That(borne.NotesJouees, Is.EqualTo(0), quand + " : une note sonne");
            Assert.That(run.Lieu, Is.EqualTo(FONDERIE), quand + " : le lieu a changé");
            Assert.That(File.Exists(chemin), Is.False, quand + " : le fichier du joueur s'écrit");
        }

        static void MemeCouleur(Color lue, Color voulue, string quoi) =>
            Assert.That(Vector4.Distance(lue, voulue), Is.LessThan(1e-3f), quoi + " : " + lue + " au lieu de " + voulue);

        // ------------------------------- où et comment elle se voit

        // Sans victoire, avant le cercle, la borne est dressée à sa place : `distanceDeLaBorne` devant la place de départ vers
        // les portes, `decalageDeLaBorne` à droite, au sol. Son fût et sa tête se voient, de leurs mesures et de leurs deux
        // couleurs, sans collision ni ombre portée. Le héros à sa place de départ ne l'a pas à portée.
        [Test]
        public void LaBorneSeDresseASaPlaceSansVictoireHorsDePorteeDuDepart()
        {
            UtiliserUnFichierDuJoueur(null);
            Assert.That(run.EtatDuJoueur.Victoires, Is.EqualTo(0));
            ImageDeLaBorne();
            Assert.That(borne.Dressee, Is.True, "sans victoire, la borne ne se dresse pas");
            var depart = run.PlaceDeDepart;
            var attendue = BorneDesLieux.Place(reglagesDeLaRun, depart, MarchandDeLaHalte.MilieuDesPortes(salle, depart), MarchandDeLaHalte.SolDe(salle));
            Assert.That(Vector3.Distance(borne.Position, attendue), Is.LessThan(1e-4f), "la borne n'est pas à sa place");
            var versLesPortes = MarchandDeLaHalte.VersLesPortes(depart, MarchandDeLaHalte.MilieuDesPortes(salle, depart));
            var ecart = borne.Position - depart;
            Assert.That(Vector3.Dot(ecart, versLesPortes), Is.EqualTo(reglagesDeLaRun.distanceDeLaBorne).Within(1e-4f), "la borne n'est pas à sa distance vers les portes");
            Assert.That(Vector3.Dot(ecart, Vector3.Cross(Vector3.up, versLesPortes)), Is.EqualTo(reglagesDeLaRun.decalageDeLaBorne).Within(1e-4f), "la borne n'est pas décalée à droite");
            Assert.That(borne.Position.y, Is.EqualTo(MarchandDeLaHalte.SolDe(salle)).Within(1e-4f), "la borne n'est pas au sol");

            foreach (var (forme, couleur, largeur, hauteur) in new[]
            {
                (borne.Fut, reglagesDeLaRun.couleurDeLaBorne, reglagesDeLaRun.largeurDeLaBorne, reglagesDeLaRun.hauteurDeLaBorne),
                (borne.Tete, reglagesDeLaRun.couleurDeLaTete, reglagesDeLaRun.largeurDeLaTete, reglagesDeLaRun.hauteurDeLaTete),
            })
            {
                Assert.That(forme, Is.Not.Null, "une forme de la borne n'est pas fabriquée");
                Assert.That(forme.activeSelf, Is.True, forme.name + " ne se voit pas");
                var collision = forme.GetComponent<Collider>();
                Assert.That(collision == null || !collision.enabled, Is.True, forme.name + " a une collision");
                Assert.That(forme.GetComponent<MeshRenderer>().shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), forme.name + " porte une ombre");
                Assert.That(forme.transform.lossyScale.x, Is.EqualTo(largeur).Within(1e-4f), forme.name + " n'a pas sa largeur");
                Assert.That(forme.transform.lossyScale.y, Is.EqualTo(hauteur).Within(1e-4f), forme.name + " n'a pas sa hauteur");
                MemeCouleur(BorneDesLieux.CouleurDe(forme), couleur, forme.name);
            }
            Assert.That(borne.Tete.transform.position.y - reglagesDeLaRun.hauteurDeLaTete / 2, Is.EqualTo(borne.Position.y + reglagesDeLaRun.hauteurDeLaBorne).Within(1e-4f), "la tête n'est pas posée sur le fût");

            controle.Placer(depart);
            Physics.SyncTransforms();
            Assert.That(borne.APortee(), Is.False, "le héros à sa place de départ a déjà la borne à portée");
        }

        // ------------------------------- le bouton

        // Rouge d'abord : hors de portée, le bouton ne fait rien. Sur la borne, il passe aux Orgues : la note sonne, le
        // fichier du joueur porte le lieu, le morceau des Orgues joue. Pressé encore, il revient à la fonderie. Ni le combo ni
        // l'ultime ne bougent.
        [Test]
        public void APorteeLeBoutonChangeDeLieuFaitSonnerSaNoteEtLEnregistre()
        {
            string chemin = UtiliserUnFichierDuJoueur(null);
            ImageDeLaBorne();
            Assert.That(borne.Dressee, Is.True);
            controle.Placer(run.PlaceDeDepart);
            Physics.SyncTransforms();
            PresserEquiper();
            RienNAChange(chemin, "hors de portée");

            AllerALaBorne();
            Assert.That(borne.APortee(), Is.True, "le héros sur la borne ne l'a pas à portée");
            PresserEquiper();
            Assert.That(borne.Changements, Is.EqualTo(1), "le bouton sur la borne ne change pas de lieu");
            Assert.That(borne.NotesJouees, Is.EqualTo(1), "aucune note ne sonne au changement de lieu");
            Assert.That(run.Lieu, Is.EqualTo(ORGUES));
            Assert.That(File.ReadAllLines(chemin).Select(l => l.Trim()), Has.Member("lieu " + ORGUES), "le changement de lieu ne s'enregistre pas tout de suite");
            Assert.That(horloge.ReglagesEnSections, Is.SameAs(run.lieux[1].morceau), "le morceau des Orgues ne joue pas");

            PresserEquiper();
            Assert.That(borne.Changements, Is.EqualTo(2), "le bouton pressé encore ne change pas de lieu");
            Assert.That(borne.NotesJouees, Is.EqualTo(2));
            Assert.That(run.Lieu, Is.EqualTo(FONDERIE), "le tour des lieux ne revient pas à la fonderie");
            Assert.That(File.ReadAllLines(chemin).Select(l => l.Trim()), Has.Member("lieu " + FONDERIE));
            Assert.That(combo.Valeur, Is.EqualTo(0), "le bouton de la borne nourrit le combo");
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(0), "le bouton de la borne charge l'ultime");
        }

        // Sur la borne, les entrées coupées (la pause), le combat suspendu ou le héros tombé, le bouton ne fait rien : ni lieu,
        // ni note, ni fichier.
        [TestCase("la pause", TestName = "SousLaPauseLeBoutonDeLaBorneNeFaitRien")]
        [TestCase("le combat suspendu", TestName = "LeCombatSuspenduLeBoutonDeLaBorneNeFaitRien")]
        [TestCase("le héros tombé", TestName = "LeHerosTombeLeBoutonDeLaBorneNeFaitRien")]
        public void LeBoutonDeLaBorneNeFaitRien(string quand)
        {
            string chemin = UtiliserUnFichierDuJoueur(null);
            ImageDeLaBorne();
            AllerALaBorne();
            Assert.That(borne.APortee(), Is.True, "le héros sur la borne ne l'a pas à portée : le test ne prouve rien");
            if (quand == "la pause") controle.CouperLesEntrees(true);
            else if (quand == "le combat suspendu") controle.SuspendreLeCombat(true);
            else controle.Recevoir(controle.PointsDeVie);
            Press(manette.buttonEast);
            borne.Actualiser();
            Release(manette.buttonEast);
            borne.Actualiser();
            RienNAChange(chemin, quand);
        }

        // ------------------------------- la run et le boss

        // Rouge d'abord : le boss engagé par son cercle, la borne se retire, et le bouton pressé à sa place ne fait rien ; la
        // relance la dresse de nouveau. La run partie, elle se retire de même ; le héros tombé, la relance la rend.
        [Test]
        public void LaBorneSeRetireBossEngageOuRunPartieEtRevientALaRelance()
        {
            string chemin = UtiliserUnFichierDuJoueur(null);
            ImageDeLaBorne();
            Assert.That(borne.Dressee, Is.True);
            var place = borne.Position;

            controle.Placer(boss.cercle.position + Vector3.up);
            Physics.SyncTransforms();
            Image(atteint + PAS);
            Assert.That(boss.Engage, Is.True, "le héros dans le cercle du boss ne l'engage pas : le test ne prouve rien");
            ImageDeLaBorne();
            Assert.That(borne.Dressee, Is.False, "la borne reste dressée le boss engagé");
            Assert.That(borne.Fut.activeSelf || borne.Tete.activeSelf, Is.False, "la borne se voit le boss engagé");
            controle.Placer(place + Vector3.up);
            Physics.SyncTransforms();
            PresserEquiper();
            RienNAChange(chemin, "le boss engagé");

            relance.Relancer();
            ImageDeLaBorne();
            Assert.That(borne.Dressee, Is.True, "la relance ne dresse pas la borne après le boss");
            Assert.That(borne.Fut.activeSelf && borne.Tete.activeSelf, Is.True);

            EntrerDansLeCercle(atteint + 1);
            Assert.That(run.Partie, Is.True);
            ImageDeLaBorne();
            Assert.That(borne.Dressee, Is.False, "la borne reste dressée la run partie");
            controle.Placer(place + Vector3.up);
            Physics.SyncTransforms();
            PresserEquiper();
            RienNAChange(chemin, "la run partie");

            controle.Recevoir(controle.PointsDeVie);
            Image(atteint + PAS);
            relance.Relancer();
            ImageDeLaBorne();
            Assert.That(borne.Dressee, Is.True, "la relance ne dresse pas la borne après la chute");
            AllerALaBorne();
            PresserEquiper();
            Assert.That(run.Lieu, Is.EqualTo(ORGUES), "après la relance, la borne ne change pas de lieu");
        }

        // ------------------------------- la carte devant la borne

        // Les touches du bouton d'équipement que la carte dit, comme dans ses autres preuves : « B | F ».
        const string TOUCHES_DE_LA_CARTE = "B | F";

        // Les lignes de la carte à cette image : la carte est actualisée, puis son texte coupé par ligne.
        string[] LignesDeLaCarte()
        {
            carte.Actualiser();
            return carte.Texte.Split('\n');
        }

        // Rouge d'abord : loin de la borne, la carte est cachée et ne dit rien. Sur la borne, elle se voit, dit qu'elle décrit la
        // borne et dit exactement deux lignes : le lieu où la borne mène (« orgues » depuis la fonderie) et « B | F : changer de
        // lieu ». Le bouton pressé change de lieu : la carte, restée montrée, dit « fonderie » à l'image suivante ; pressé encore,
        // elle redit « orgues ».
        [Test]
        public void DevantLaBorneLaCarteDitLeLieuOuElleMeneEtLeChangeAvecLeBouton()
        {
            UtiliserUnFichierDuJoueur(null);
            ImageDeLaBorne();
            Assert.That(borne.Dressee, Is.True, "la borne n'est pas dressée : le test ne prouve rien");
            Assert.That(run.Lieu, Is.EqualTo(FONDERIE), "la run ne commence pas à la fonderie : le test lit autre chose");
            controle.Placer(run.PlaceDeDepart);
            Physics.SyncTransforms();
            Assert.That(LignesDeLaCarte(), Is.EqualTo(new[] { "" }), "la carte dit quelque chose loin de la borne");
            Assert.That(carte.Visible, Is.False, "la carte se voit loin de la borne");
            Assert.That(carte.DevantLaBorne, Is.False);

            AllerALaBorne();
            Assert.That(LignesDeLaCarte(), Is.EqualTo(new[] { ORGUES, TOUCHES_DE_LA_CARTE + " : changer de lieu" }), "la carte devant la borne ne dit pas ses deux lignes");
            Assert.That(carte.Visible, Is.True, "la carte ne se voit pas sur la borne");
            Assert.That(carte.DevantLaBorne, Is.True, "la carte sur la borne ne dit pas qu'elle décrit la borne");
            Assert.That(carte.DevantUnePierre, Is.False);
            Assert.That(carte.DevantLEtal, Is.False);

            PresserEquiper();
            Assert.That(run.Lieu, Is.EqualTo(ORGUES), "le bouton n'a pas changé de lieu : le test ne prouve rien");
            Assert.That(LignesDeLaCarte(), Is.EqualTo(new[] { FONDERIE, TOUCHES_DE_LA_CARTE + " : changer de lieu" }), "la carte ne se refait pas au lieu changé");
            Assert.That(carte.Visible, Is.True, "la carte se cache quand le lieu change");

            PresserEquiper();
            Assert.That(LignesDeLaCarte(), Is.EqualTo(new[] { ORGUES, TOUCHES_DE_LA_CARTE + " : changer de lieu" }), "la carte ne redit pas « orgues » au tour revenu");

            controle.Placer(run.PlaceDeDepart);
            Physics.SyncTransforms();
            Assert.That(LignesDeLaCarte(), Is.EqualTo(new[] { "" }), "la carte reste montrée quand le héros s'éloigne de la borne");
            Assert.That(carte.Visible, Is.False);
        }

        // Rouge d'abord : sur la borne, la carte se cache dès que les entrées du héros sont coupées (la pause) et revient quand
        // elles reviennent.
        [Test]
        public void LesEntreesCoupeesCachentLaCarteDeLaBorne()
        {
            UtiliserUnFichierDuJoueur(null);
            ImageDeLaBorne();
            AllerALaBorne();
            carte.Actualiser();
            Assert.That(carte.Visible, Is.True, "la carte ne se voit pas sur la borne : le test ne prouve rien");
            controle.CouperLesEntrees(true);
            carte.Actualiser();
            Assert.That(carte.Visible, Is.False, "la carte reste montrée les entrées coupées");
            controle.CouperLesEntrees(false);
            carte.Actualiser();
            Assert.That(carte.Visible, Is.True, "la carte ne revient pas quand les entrées reviennent");
        }

        // Rouge d'abord : la run partie, la borne retirée, la carte ne dit rien là où elle se tenait.
        [Test]
        public void LaRunPartieLaCarteNeDitRienOuSeTenaitLaBorne()
        {
            UtiliserUnFichierDuJoueur(null);
            ImageDeLaBorne();
            var place = borne.Position;
            AllerALaBorne();
            carte.Actualiser();
            Assert.That(carte.Visible, Is.True, "la carte ne se voit pas sur la borne : le test ne prouve rien");

            EntrerDansLeCercle(atteint + 1);
            Assert.That(run.Partie, Is.True, "la run n'est pas partie : le test ne prouve rien");
            ImageDeLaBorne();
            Assert.That(borne.Dressee, Is.False, "la borne reste dressée la run partie : le test ne prouve rien");
            controle.Placer(place + Vector3.up);
            Physics.SyncTransforms();
            Assert.That(LignesDeLaCarte(), Is.EqualTo(new[] { "" }), "la carte dit quelque chose là où se tenait la borne, la run partie");
            Assert.That(carte.Visible, Is.False, "la carte se voit là où se tenait la borne, la run partie");
        }
    }
}
