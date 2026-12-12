using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le boss des Orgues, le sonneur, en données : son fichier de boss, lu par le cœur avec les sections de son morceau et
    // les attaques de ses réglages ; ses réglages en scène, sans faute, chaque attaque à sa forme (le glas autour de lui, le
    // battant loin devant, la volée en couloir depuis le bord de son corps) ; trois notes qu'aucun ennemi ni le premier
    // boss ne porte ; des couleurs hors de la famille du danger ; une silhouette haute et étroite qu'on ne confond avec
    // aucun ennemi ni avec le premier boss. Chaque contrôle a son rouge, joué sur une copie : l'asset livré n'est jamais
    // changé.
    public class SonneurTests
    {
        public const string CHEMIN_DU_FICHIER = "Assets/Larsen/Boss/BossDesOrgues.txt";
        public const string CHEMIN_DES_REGLAGES = "Assets/Larsen/Boss/ReglagesDuSonneur.asset";
        // Le nom par lequel le fichier de run nomme le sonneur : celui de son fichier de boss.
        public const string NOM_DU_FICHIER = "BossDesOrgues";
        public static readonly string[] ATTAQUES = { "battant", "volee", "glas" };
        static readonly Vector3 AILLEURS = new Vector3(-400, 0, 400);

        readonly List<Object> aDetruire = new List<Object>();

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
        }

        static ReglagesDuBoss Reglages()
        {
            var r = AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(CHEMIN_DES_REGLAGES);
            Assert.That(r, Is.Not.Null, "les réglages du sonneur ne sont pas à " + CHEMIN_DES_REGLAGES);
            return r;
        }

        static ReglagesDuBoss PremierBoss()
        {
            var r = AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(TroisEnnemisTests.CHEMIN_DU_BOSS);
            Assert.That(r, Is.Not.Null, "les réglages du premier boss ne sont pas à " + TroisEnnemisTests.CHEMIN_DU_BOSS);
            return r;
        }

        static string Texte()
        {
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(CHEMIN_DU_FICHIER);
            Assert.That(fichier, Is.Not.Null, "le fichier du sonneur n'est pas à " + CHEMIN_DU_FICHIER);
            return fichier.text;
        }

        static List<string> Sections()
        {
            var morceau = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(MorceauDuSonneurTests.CHEMIN_DU_MORCEAU);
            Assert.That(morceau, Is.Not.Null, "le morceau du sonneur n'est pas à " + MorceauDuSonneurTests.CHEMIN_DU_MORCEAU);
            return morceau.sections.Select(s => s.nom).ToList();
        }

        // Le numéro (compté depuis 1) de la première ligne du texte qui commence par `debut`, relu dans le texte lui-même.
        static int LigneQuiCommencePar(string texte, string debut)
        {
            var lignes = texte.Split('\n');
            for (int i = 0; i < lignes.Length; i++)
                if (lignes[i].TrimStart().StartsWith(debut, StringComparison.Ordinal)) return i + 1;
            Assert.Fail("aucune ligne ne commence par « " + debut + " » : le contrôle ne prouve rien");
            return -1;
        }

        // ------------------------------- le fichier

        [Test]
        public void LeFichierDuSonneurEstLuAvecLesSectionsDeSonMorceauEtLesAttaquesDeSesReglages()
        {
            var sections = Sections();
            Assert.That(sections, Is.EqualTo(MorceauDuSonneurTests.NOMS_DES_SECTIONS));
            Assert.That(Reglages().NomsDesAttaques(), Is.EqualTo(ATTAQUES), "les réglages ne dessinent pas les trois attaques du sonneur");
            var plan = PlanDuBoss.Lire(Texte(), sections, Reglages().NomsDesAttaques());

            Assert.That(plan.Attaques.Select(a => a.Nom), Is.EquivalentTo(ATTAQUES));
            Assert.That(plan.Phases.Select(p => p.Section), Is.EqualTo(sections), "les phases ne suivent pas les sections du morceau, dans leur ordre");
            Assert.That(plan.VieTotale, Is.EqualTo(1300));

            var fichierDuPremier = AssetDatabase.LoadAssetAtPath<TextAsset>(TroisEnnemisTests.CHEMIN_DU_FICHIER_DU_BOSS);
            Assert.That(fichierDuPremier, Is.Not.Null, "le fichier du premier boss n'est pas à " + TroisEnnemisTests.CHEMIN_DU_FICHIER_DU_BOSS);
            Assert.That(plan.VieTotale, Is.GreaterThan(PlanDuBoss.Lire(fichierDuPremier.text).VieTotale), "le sonneur n'est pas plus solide que le premier boss");
        }

        // Le rouge : des réglages où le glas porte un autre nom font refuser le fichier, à la ligne qui déclare le glas.
        [Test]
        public void UnGlasRenommeDansLesReglagesFaitRefuserLeFichierASaLigne()
        {
            string texte = Texte();
            var copie = Object.Instantiate(Reglages());
            aDetruire.Add(copie);
            var attaques = (AttaqueDuBossEnScene[])copie.attaques.Clone();
            int glas = Array.FindIndex(attaques, a => a.nom == "glas");
            Assert.That(glas, Is.GreaterThanOrEqualTo(0), "les réglages n'ont pas de glas : le contrôle ne prouve rien");
            attaques[glas].nom = "tocsin";
            copie.attaques = attaques;

            var refus = Assert.Throws<BossRefuse>(() => PlanDuBoss.Lire(texte, Sections(), copie.NomsDesAttaques()));
            Assert.That(refus.Ligne, Is.EqualTo(LigneQuiCommencePar(texte, "attaque glas")), refus.Message);
            Assert.That(refus.Raison, Does.Contain("glas"));
        }

        // Le rouge : un morceau sans pont fait refuser le fichier, à la ligne de la phase du pont.
        [Test]
        public void UnMorceauSansPontFaitRefuserLeFichierASaLigne()
        {
            string texte = Texte();
            var sansPont = Sections().Where(s => s != "pont").ToList();
            Assert.That(sansPont, Has.Count.EqualTo(MorceauDuSonneurTests.NOMS_DES_SECTIONS.Length - 1), "le morceau n'a pas de pont : le contrôle ne prouve rien");

            var refus = Assert.Throws<BossRefuse>(() => PlanDuBoss.Lire(texte, sansPont, Reglages().NomsDesAttaques()));
            Assert.That(refus.Ligne, Is.EqualTo(LigneQuiCommencePar(texte, "phase pont")), refus.Message);
            Assert.That(refus.Raison, Does.Contain("pont"));
        }

        // ------------------------------- les réglages

        static AttaqueDuBossEnScene Attaque(ReglagesDuBoss r, string nom)
        {
            Assert.That(r.Attaque(nom, out var attaque), Is.True, "le sonneur ne sait pas dessiner « " + nom + " »");
            return attaque;
        }

        [Test]
        public void LesReglagesDuSonneurSontSansFaute()
        {
            var r = Reglages();
            Assert.That(r.Fautes(), Is.Empty, string.Join("\n", r.Fautes()));
            Assert.That(r.type, Is.EqualTo("sonneur"));
            Assert.That(r.nomALEcran, Is.EqualTo("le sonneur"));
            Assert.That(r.type, Is.Not.EqualTo(PremierBoss().type), "le sonneur porte le type du premier boss : le Studio les habillerait pareil");
            Assert.That(TroisEnnemisTests.TYPES, Has.No.Member(r.type), "le sonneur porte le type d'un ennemi");

            var champs = typeof(ReglagesDuBoss).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int)).ToList();
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");
            var nonRegles = champs.Where(f => !(Convert.ToSingle(f.GetValue(r)) > 0)).Select(f => f.Name).ToList();
            Assert.That(nonRegles, Is.Empty, "champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));
        }

        // Chaque champ chiffré d'une attaque est réglé, sauf ceux qui sont sans objet pour sa forme : le rayon d'un couloir,
        // la longueur, la largeur et l'avance du départ d'un disque. L'avancée d'un disque est jugée à part : le glas est
        // centré sur le sonneur.
        [TestCase("battant")]
        [TestCase("volee")]
        [TestCase("glas")]
        public void ChaqueAttaqueEstEntierementRegleeSelonSaForme(string nom)
        {
            var a = Attaque(Reglages(), nom);
            bool couloir = a.formeDeLaZone == FormeDeLaZone.Couloir;
            var sansObjet = new HashSet<string>(couloir
                ? new[] { "rayonDeLaZone" }
                : new[] { "longueurDeLaZone", "largeurDeLaZone", "avanceDuDepart" });
            var aPart = new HashSet<string> { "avanceeDeLaZone" };
            var champs = typeof(AttaqueDuBossEnScene).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int)).ToList();
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");
            foreach (string champ in sansObjet.Concat(aPart)) Assert.That(champs.Select(f => f.Name), Has.Member(champ), "le champ " + champ + " n'existe plus");
            object boite = a;
            var nonRegles = champs.Where(f => !sansObjet.Contains(f.Name) && !aPart.Contains(f.Name) && !(Convert.ToSingle(f.GetValue(boite)) > 0)).Select(f => f.Name).ToList();
            Assert.That(nonRegles, Is.Empty, nom + " : champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));
            var regles = champs.Where(f => sansObjet.Contains(f.Name) && Convert.ToSingle(f.GetValue(boite)) != 0).Select(f => f.Name).ToList();
            Assert.That(regles, Is.Empty, nom + " : champs sans objet pour sa forme, mais réglés : " + string.Join(", ", regles));
        }

        // Le jeu « dedans, dehors » lu dans les données : le glas frappe autour du sonneur et fait sortir, le battant tombe
        // loin devant lui, au-delà de son corps, et ramène au contact, où il ne touche pas ; la volée part du bord du corps
        // en couloir, et son trait part sur le contretemps.
        [Test]
        public void LesTroisAttaquesOntLeurForme()
        {
            var r = Reglages();
            var battant = Attaque(r, "battant");
            var volee = Attaque(r, "volee");
            var glas = Attaque(r, "glas");

            Assert.That(glas.formeDeLaZone, Is.EqualTo(FormeDeLaZone.Disque));
            Assert.That(glas.avanceeDeLaZone, Is.EqualTo(0f), "le glas n'est pas centré sur le sonneur");
            Assert.That(glas.rayonDeLaZone, Is.GreaterThan(r.rayonDuCorps), "le glas ne frappe pas au-delà du corps : rien n'oblige à sortir");
            Assert.That(glas.degatsDuCoup, Is.GreaterThan(battant.degatsDuCoup), "le glas ne fait pas plus mal que le battant");

            Assert.That(battant.formeDeLaZone, Is.EqualTo(FormeDeLaZone.Disque));
            Assert.That(battant.avanceeDeLaZone - battant.rayonDeLaZone, Is.GreaterThan(r.rayonDuCorps), "le bord proche du battant touche le corps : le contact n'y échappe pas");
            Assert.That(battant.avanceeDeLaZone + battant.rayonDeLaZone, Is.GreaterThan(glas.rayonDeLaZone), "le battant ne tombe pas plus loin que le glas");

            Assert.That(volee.formeDeLaZone, Is.EqualTo(FormeDeLaZone.Couloir));
            Assert.That(volee.avanceeDeLaZone, Is.EqualTo(r.rayonDuCorps).Within(1e-4f), "la volée ne part pas du bord du corps");
            Assert.That(volee.longueurDeLaZone, Is.GreaterThan(volee.largeurDeLaZone), "la volée n'est pas un couloir");
            Assert.That(volee.avanceDuDepart, Is.GreaterThan(0f).And.LessThan(1f), "le trait de la volée ne part pas avant la frappe");
        }

        // ------------------------------- les notes

        // Une faute par note du sonneur qu'une autre attaque du sonneur, un type du catalogue ou une attaque du premier
        // boss porte déjà.
        public static List<string> NotesDejaPrises(ReglagesDuBoss sonneur, CatalogueDesEnnemis catalogue, ReglagesDuBoss premier)
        {
            var prises = new List<(string qui, float note)>();
            foreach (string type in TroisEnnemisTests.TYPES)
                prises.Add((type, catalogue.Trouver(type).frequenceDuSon));
            foreach (var a in premier.attaques)
                prises.Add((a.nom + " du premier boss", a.frequenceDuSon));
            var fautes = new List<string>();
            var attaques = sonneur.attaques;
            for (int i = 0; i < attaques.Length; i++)
            {
                for (int j = i + 1; j < attaques.Length; j++)
                    if (attaques[i].frequenceDuSon == attaques[j].frequenceDuSon)
                        fautes.Add(attaques[i].nom + " et " + attaques[j].nom + " ont la même note");
                foreach (var (qui, note) in prises)
                    if (attaques[i].frequenceDuSon == note)
                        fautes.Add(attaques[i].nom + " a la note de " + qui + " : " + note.ToString(CultureInfo.InvariantCulture) + " Hz");
            }
            return fautes;
        }

        [Test]
        public void LesTroisNotesDuSonneurNeSontCellesDAucunAutre()
        {
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            var r = Reglages();
            Assert.That(r.attaques, Has.Length.EqualTo(ATTAQUES.Length));
            var fautes = NotesDejaPrises(r, catalogue, PremierBoss());
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // Le rouge : un glas qui reprend la note de l'onde du premier boss est vu.
        [Test]
        public void UnGlasALaNoteDeLOndeEstVu()
        {
            var premier = PremierBoss();
            Assert.That(premier.Attaque("onde", out var onde), Is.True, "le premier boss n'a pas d'onde : le contrôle ne prouve rien");
            var copie = Object.Instantiate(Reglages());
            aDetruire.Add(copie);
            var attaques = (AttaqueDuBossEnScene[])copie.attaques.Clone();
            int glas = Array.FindIndex(attaques, a => a.nom == "glas");
            attaques[glas].frequenceDuSon = onde.frequenceDuSon;
            copie.attaques = attaques;
            var fautes = NotesDejaPrises(copie, TroisEnnemisTests.CatalogueLivre(), premier);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("onde du premier boss"));
        }

        // ------------------------------- les couleurs

        [Test]
        public void AucuneCouleurDuSonneurNEstDeLaFamilleDuDanger()
        {
            var lues = CouleurDuDangerTests.CouleursDuReglage(CHEMIN_DES_REGLAGES).ToList();
            Assert.That(lues.Select(l => l.ou), Is.EquivalentTo(new[]
            {
                CHEMIN_DES_REGLAGES + " couleurDeLaPart", CHEMIN_DES_REGLAGES + " couleurDuFondDeLaPart", CHEMIN_DES_REGLAGES + " couleurDUnePartEteinte",
            }), "les couleurs lues ne sont pas celles de la barre du sonneur : le contrôle ne prouve rien");
            Assert.That(lues.Select(l => l.couleur.a), Is.All.GreaterThan(0f), "une couleur de la barre est transparente : le contrôle ne prouve rien");
            var fautes = CouleurDuDangerTests.Fautes(lues, CouleurDuDangerTests.CouleurDuDanger());
            Assert.That(fautes, Is.Empty, "des couleurs du sonneur se lisent comme le danger :\n" + string.Join("\n", fautes));

            var duDanger = lues.Select(l => (l.ou, couleur: CouleurDuDangerTests.UneCouleurDeLaFamille())).ToList();
            Assert.That(CouleurDuDangerTests.Fautes(duDanger, CouleurDuDangerTests.CouleurDuDanger()), Has.Count.EqualTo(lues.Count), "une barre de la couleur du danger n'est pas vue");
        }

        // ------------------------------- la silhouette

        CorpsDuBoss FabriquerLeBoss(ReglagesDuBoss r)
        {
            var boss = TroisEnnemisTests.CatalogueLivre().FabriquerLeBoss(r, AILLEURS);
            aDetruire.Add(boss.gameObject);
            return boss;
        }

        ControleDeLEnnemi FabriquerLEnnemi(ReglagesDeLEnnemi r)
        {
            var ennemi = TroisEnnemisTests.CatalogueLivre().Fabriquer(r, AILLEURS, null, null);
            aDetruire.Add(ennemi.gameObject);
            aDetruire.Add(ennemi.Zone.gameObject);
            return ennemi;
        }

        static Bounds Enveloppe(Component corps)
        {
            var rendus = corps.GetComponentsInChildren<Renderer>();
            Assert.That(rendus, Is.Not.Empty, "le corps n'a aucune forme : le contrôle ne prouve rien");
            var enveloppe = rendus[0].bounds;
            foreach (var rendu in rendus) enveloppe.Encapsulate(rendu.bounds);
            return enveloppe;
        }

        // Le sonneur ne recouvre au-delà du seuil aucun des types du catalogue ni le premier boss, sous aucune des trois vues,
        // et sa silhouette tient dans la grille.
        [Test]
        public void LaSilhouetteDuSonneurNeSeConfondAvecAucuneAutre()
        {
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            var sonneur = FabriquerLeBoss(Reglages());
            var autres = TroisEnnemisTests.TYPES.ToDictionary(t => t, t => (Component)FabriquerLEnnemi(catalogue.Trouver(t)));
            autres.Add("premier boss", FabriquerLeBoss(PremierBoss()));
            var releve = new List<string>();
            foreach (var (vue, droite, haut) in SilhouettesTests.VUES)
            {
                var sienne = SilhouettesTests.Silhouette(sonneur, droite, haut);
                Assert.That(SilhouettesTests.Surface(sienne), Is.GreaterThan(0), "la silhouette du sonneur " + vue + " est vide : la comparaison ne prouve rien");
                Assert.That(SilhouettesTests.SortDeLaGrille(sienne), Is.False, "la silhouette du sonneur " + vue + " sort de la grille : elle est coupée");
                foreach (var autre in autres)
                {
                    float part = SilhouettesTests.Recouvrement(sienne, SilhouettesTests.Silhouette(autre.Value, droite, haut));
                    releve.Add("sonneur et " + autre.Key + ", " + vue + " : " + part.ToString("P0", CultureInfo.InvariantCulture));
                    Assert.That(part, Is.LessThanOrEqualTo(SilhouettesTests.SEUIL_DE_RECOUVREMENT),
                        "vues " + vue + ", les silhouettes du sonneur et du " + autre.Key + " se recouvrent à " + part.ToString("P0", CultureInfo.InvariantCulture) + " : on les confond");
                }
            }
            Assert.That(releve, Has.Count.EqualTo(SilhouettesTests.VUES.Length * (TroisEnnemisTests.TYPES.Length + 1)), "toutes les paires n'ont pas été comparées sous toutes les vues");
            TestContext.WriteLine(string.Join("\n", releve));
        }

        // Le rouge : un sonneur fait des formes du premier boss se confond avec lui.
        [Test]
        public void UnSonneurAuxFormesDuPremierBossEstVuConfondu()
        {
            var premier = PremierBoss();
            var faux = Object.Instantiate(Reglages());
            aDetruire.Add(faux);
            faux.silhouette = premier.silhouette;
            var vrai = FabriquerLeBoss(premier);
            var copie = FabriquerLeBoss(faux);
            foreach (var (vue, droite, haut) in SilhouettesTests.VUES)
                Assert.That(SilhouettesTests.Recouvrement(SilhouettesTests.Silhouette(vrai, droite, haut), SilhouettesTests.Silhouette(copie, droite, haut)),
                    Is.GreaterThan(SilhouettesTests.SEUIL_DE_RECOUVREMENT), "vues " + vue + ", un sonneur fait des formes du premier boss n'est pas vu confondu avec lui");
        }

        // Haute et étroite : la silhouette est plus haute que large, ne dépasse pas en largeur le corps que les bords
        // arrêtent, et monte au moins jusqu'au haut de ce corps.
        [Test]
        public void LaSilhouetteDuSonneurEstHauteEtEtroite()
        {
            var r = Reglages();
            Assert.That(r.hauteurDuCorps, Is.GreaterThanOrEqualTo(2 * r.rayonDuCorps), "son corps est plus large que haut, la physique le ramènerait");
            var sonneur = FabriquerLeBoss(r);
            var enveloppe = Enveloppe(sonneur);
            Assert.That(enveloppe.size.y, Is.GreaterThan(Mathf.Max(enveloppe.size.x, enveloppe.size.z)), "la silhouette du sonneur n'est pas plus haute que large");
            Assert.That(enveloppe.size.x, Is.LessThanOrEqualTo(2 * r.rayonDuCorps + 1e-3f), "la silhouette du sonneur est plus large que son corps");
            Assert.That(enveloppe.max.y - sonneur.transform.position.y, Is.GreaterThanOrEqualTo(r.hauteurDuCorps / 2 - 0.01f), "sa silhouette est plus basse que son corps");
            var premier = Enveloppe(FabriquerLeBoss(PremierBoss()));
            Assert.That(enveloppe.size.x, Is.LessThan(premier.size.x), "le sonneur n'est pas plus étroit que le premier boss");
        }
    }
}
