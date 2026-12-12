using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using SourceAudioSimulee = Larsen.Tests.HorlogeDuMorceauTests.SourceAudioSimulee;

namespace Larsen.Tests
{
    // La commande qui fait entrer un morceau découpé dans le projet, et son relevé. Le morceau d'essai est écrit dans un
    // dossier hors du projet, puis importé sous `Tests/MorceauDEssaiImporte/` (jamais dans `Morceaux/` ni dans la donnée
    // des salles de `Resources`), nettoyé avant et après chaque cas.
    //   - Importé, il a ses clips à 44 100 Hz, en stéréo, réglés pour être joués tels quels, sa donnée au premier temps 0
    //     et à 16 mesures, et la donnée des salles le nomme ; joué par l'horloge sur une sortie simulée à 48 000 Hz, il
    //     tient les 10 ms sur plus d'une boucle.
    //   - Une piste retirée, une piste plus courte, une carte sans tempo, une boucle trop longue : refusés avec leur
    //     raison, et rien n'entre dans le projet.
    //   - Le relevé dit le nom, le tempo, la boucle, les pistes et « accepté » (code 0), ou « refusé : <raison> »
    //     (code 1) ; une donnée vide dit que la synthèse joue (code 0).
    public class MorceauxDeposesTests
    {
        const string DOSSIER = "Assets/Larsen/Tests/MorceauDEssaiImporte";
        const string DONNEE = DOSSIER + "/MorceauDesSalles.asset";
        const string NOM = "essai";
        const int SORTIE = 48000;
        const int TAMPON = 256;
        const double SEUIL_MS = 10;
        const double DUREE_S = 45;
        static readonly double[] IMAGES_MS = { 16.7, 7, 33, 11, 25, 16.7, 9, 31, 14, 20, 8.3 };

        readonly List<string> temporaires = new List<string>();
        readonly List<Object> aDetruire = new List<Object>();
        GameObject objet;

        static int TempsParMesure => MorceauDEssai.TEMPS_PAR_MESURE;

        [SetUp]
        public void Nettoyer() => EffacerLImport();

        [TearDown]
        public void Ranger()
        {
            if (objet != null) Object.DestroyImmediate(objet);
            foreach (var o in aDetruire)
                if (o != null) Object.DestroyImmediate(o);
            aDetruire.Clear();
            EffacerLImport();
            foreach (var dossier in temporaires)
                if (Directory.Exists(dossier)) Directory.Delete(dossier, true);
            temporaires.Clear();
        }

        static void EffacerLImport()
        {
            if (AssetDatabase.IsValidFolder(DOSSIER)) AssetDatabase.DeleteAsset(DOSSIER);
            string disque = MorceauxDeposes.Absolu(DOSSIER);
            if (Directory.Exists(disque)) Directory.Delete(disque, true);
            if (File.Exists(disque + ".meta")) File.Delete(disque + ".meta");
        }

        // Le morceau d'essai écrit hors du projet, dans un dossier nommé comme lui ; une faute s'il en faut une.
        string EcrireLEssai(MorceauDEssai.Faute? faute = null)
        {
            string parent = Path.Combine(Path.GetTempPath(), "larsen-depot-" + Guid.NewGuid().ToString("N"));
            temporaires.Add(parent);
            string dossier = Path.Combine(parent, NOM);
            if (faute.HasValue) MorceauDEssai.EcrireAvecFaute(dossier, faute.Value);
            else MorceauDEssai.Ecrire(dossier);
            return dossier;
        }

        static MorceauxDeposes.Releve Importer(string dossier, int mesures = -1) =>
            MorceauxDeposes.ImporterLeDossier(dossier, DOSSIER, DONNEE, TempsParMesure, 0, mesures);

        static MorceauDepose Importe() => AssetDatabase.LoadAssetAtPath<MorceauDepose>(DOSSIER + "/" + NOM + "/" + MorceauxDeposes.NOM_DE_LA_DONNEE);

        static void RienNEstImporte()
        {
            Assert.That(AssetDatabase.IsValidFolder(DOSSIER + "/" + NOM), Is.False, "le dossier du morceau refusé est entré dans le projet");
            Assert.That(Directory.Exists(MorceauxDeposes.Absolu(DOSSIER + "/" + NOM)), Is.False, "le dossier du morceau refusé est sur le disque du projet");
            if (AssetDatabase.IsValidFolder(DOSSIER))
                Assert.That(AssetDatabase.FindAssets(string.Empty, new[] { DOSSIER }), Is.Empty, "un fichier du morceau refusé est entré dans le projet");
            Assert.That(AssetDatabase.LoadAssetAtPath<MorceauDesSalles>(DONNEE), Is.Null, "la donnée des salles a été écrite pour un morceau refusé");
        }

        // ------------------------------- l'import

        [Test]
        public void LEssaiImporteGardeSaFrequenceSaStereoEtSaBoucle()
        {
            var releve = Importer(EcrireLEssai());
            Assert.That(releve.Code, Is.EqualTo(MorceauxDeposes.CODE_ACCEPTE), "l'essai est refusé :\n" + releve.Texte);

            var morceau = Importe();
            Assert.That(morceau, Is.Not.Null, "la donnée du morceau n'est pas écrite");
            Assert.That(morceau.nom, Is.EqualTo(NOM));
            Assert.That(morceau.premierTemps, Is.EqualTo(0), "la boucle ne part pas du premier temps");
            Assert.That(morceau.mesures, Is.EqualTo(MorceauDEssai.MESURES), "la boucle ne tient pas toutes les mesures du morceau");
            Assert.That(morceau.carte, Is.Not.Null, "la carte n'est pas reliée");
            Assert.That(morceau.carte.text, Is.EqualTo(MorceauDEssai.TexteDeLaCarte()), "la carte importée n'est pas celle du dossier");
            var clips = morceau.Pistes();
            for (int i = 0; i < clips.Length; i++)
            {
                string nom = PistesDuMorceau.Noms[i];
                Assert.That(clips[i], Is.Not.Null, "la piste « " + nom + " » n'est pas reliée");
                Assert.That(clips[i].name, Is.EqualTo(nom), "la piste « " + nom + " » n'est pas reliée à son fichier");
                Assert.That(clips[i].frequency, Is.EqualTo(MorceauDEssai.FREQUENCE), "« " + nom + " » a changé de fréquence à l'import");
                Assert.That(clips[i].channels, Is.EqualTo(MorceauDEssai.CANAUX), "« " + nom + " » n'est plus en stéréo");
                Assert.That(clips[i].samples, Is.EqualTo(MorceauDEssai.Trames), "« " + nom + " » a changé de longueur à l'import");
                var importeur = (AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clips[i]));
                Assert.That(importeur.forceToMono, Is.False);
                Assert.That(importeur.defaultSampleSettings.loadType, Is.EqualTo(AudioClipLoadType.DecompressOnLoad), "« " + nom + " » n'est pas décompressée au chargement");
                Assert.That(importeur.defaultSampleSettings.compressionFormat, Is.EqualTo(AudioCompressionFormat.PCM), "« " + nom + " » n'est pas en PCM");
                Assert.That(importeur.defaultSampleSettings.sampleRateSetting, Is.EqualTo(AudioSampleRateSetting.PreserveSampleRate), "« " + nom + " » ne garde pas sa fréquence");
            }
            var donnee = AssetDatabase.LoadAssetAtPath<MorceauDesSalles>(DONNEE);
            Assert.That(donnee, Is.Not.Null, "la donnée des salles n'est pas écrite");
            Assert.That(donnee.morceau, Is.SameAs(morceau), "la donnée des salles ne nomme pas le morceau importé");
            var livree = AssetDatabase.LoadAssetAtPath<MorceauDesSalles>(MorceauxDeposes.CHEMIN_DU_MORCEAU_DES_SALLES);
            Assert.That(livree, Is.Not.Null, "la donnée des salles livrée n'est pas à " + MorceauxDeposes.CHEMIN_DU_MORCEAU_DES_SALLES);
            Assert.That(livree.morceau, Is.Not.SameAs(morceau), "l'import d'essai a touché la donnée des salles livrée");
        }

        [Test]
        public void LEssaiImporteJoueParLHorlogeTientLesDixMillisecondes()
        {
            Assert.That(Importer(EcrireLEssai()).Accepte, Is.True);
            var morceau = Importe();

            var temps = HorlogeDuMorceauTests.ReglagesLivres();
            var couches = CouchesEnSceneTests.CouchesLivrees();
            aDetruire.Add(temps);
            aDetruire.Add(couches);
            objet = new GameObject("Morceau importé", typeof(AudioSource));
            var horloge = objet.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            var source = new SourceAudioSimulee(SORTIE, TAMPON);
            horloge.FabriqueDesSorties = (rang, audio) => new SortieDuMorceauSimulee(source, rang);
            Assert.That(horloge.ChoisirLeMorceauDesSalles(morceau), Is.True, "le morceau importé est refusé par le jeu");
            Assert.That(horloge.Demarrer(source), Is.True);
            Assert.That(horloge.Boucle, Is.Not.Null, "le morceau importé ne joue pas");
            Assert.That(horloge.Clips.Select(c => c.channels), Is.All.EqualTo(MorceauDEssai.CANAUX), "le morceau importé ne joue pas en stéréo");
            Assert.That(horloge.Clips.Select(c => c.frequency), Is.All.EqualTo(MorceauDEssai.FREQUENCE), "le morceau importé ne joue pas à sa fréquence");

            double tempsDeLaBoucle = (double)MorceauDEssai.MESURES * couches.tempsParMesure;
            double unTempsMs = 60000 / MorceauDEssai.TEMPO;
            double fin = source.TempsDsp + DUREE_S;
            double pire = 0;
            int lectures = 0;
            for (int i = 0; source.TempsDsp < fin; i++)
            {
                source.Avancer(IMAGES_MS[i % IMAGES_MS.Length] / 1000);
                horloge.Actualiser();
                if (!horloge.Commence) continue;
                var h = horloge.Horloge;
                double annonce = (h.Instant(horloge.EchantillonsJoues) - h.Carte.Decalage) * h.Carte.Tempo / 60;
                double entendu = horloge.Sorties[0].Position / (double)MorceauDEssai.FREQUENCE * MorceauDEssai.TEMPO / 60;
                double ecart = ((annonce - entendu) % tempsDeLaBoucle + tempsDeLaBoucle) % tempsDeLaBoucle;
                pire = Math.Max(pire, Math.Min(ecart, tempsDeLaBoucle - ecart) * unTempsMs);
                lectures++;
            }
            Assert.That(lectures, Is.GreaterThan(0), "aucune lecture : le relevé ne prouve rien");
            Assert.That(horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues), Is.GreaterThan(tempsDeLaBoucle), "moins d'une boucle a été jouée");
            Assert.That(pire, Is.LessThanOrEqualTo(SEUIL_MS), "le temps annoncé s'écarte du temps entendu sur le morceau importé");
        }

        // ------------------------------- les refus

        [TestCase(MorceauDEssai.Faute.PisteRetiree, "la piste « voix » est absente")]
        [TestCase(MorceauDEssai.Faute.PisteCourte, "la piste « basse » fait")]
        [TestCase(MorceauDEssai.Faute.CarteSansTempo, "la carte est refusée")]
        public void UnDossierFautifEstRefuseEtRienNEntre(MorceauDEssai.Faute faute, string raison)
        {
            var releve = Importer(EcrireLEssai(faute));
            Assert.That(releve.Code, Is.EqualTo(MorceauxDeposes.CODE_REFUSE), "le dossier fautif est accepté :\n" + releve.Texte);
            Assert.That(releve.Raison, Does.Contain(raison));
            Assert.That(releve.Texte, Does.EndWith(MorceauxDeposes.REFUSE + releve.Raison), "le relevé ne finit pas par le refus et sa raison");
            RienNEstImporte();
        }

        [Test]
        public void UneBoucleTropLongueEstRefuseeEtRienNEntre()
        {
            var releve = Importer(EcrireLEssai(), MorceauDEssai.MESURES + 1);
            Assert.That(releve.Code, Is.EqualTo(MorceauxDeposes.CODE_REFUSE), "une boucle plus longue que le morceau est acceptée :\n" + releve.Texte);
            Assert.That(releve.Raison, Does.Contain("après la fin du morceau"));
            RienNEstImporte();
        }

        // ------------------------------- le relevé

        [Test]
        public void LeReleveDeLEssaiDitSonNomSonTempoSaBoucleSesPistesEtAccepte()
        {
            var releve = MorceauxDeposes.ReleverLeDossier(EcrireLEssai(), TempsParMesure);
            Assert.That(releve.Code, Is.EqualTo(0), "le relevé de l'essai ne sort pas 0 :\n" + releve.Texte);
            var lignes = releve.Texte.Split('\n');
            Assert.That(lignes[0], Does.StartWith("morceau").And.EndWith(NOM), "le relevé ne nomme pas le morceau");
            Assert.That(releve.Texte, Does.Contain("tempo").And.Contain("100 battements par minute"), "le relevé ne dit pas le tempo");
            Assert.That(releve.Texte, Does.Contain("depuis le temps 0, 16 mesures de 4 temps, 38.400 s"), "le relevé ne dit pas la boucle");
            foreach (var nom in PistesDuMorceau.Noms)
                Assert.That(lignes.Any(l => l.StartsWith(nom) && l.Contains("44100 Hz, 2 canaux, " + MorceauDEssai.Trames + " trames")), Is.True,
                    "le relevé ne dit pas la piste « " + nom + " »:\n" + releve.Texte);
            Assert.That(lignes.Last(), Is.EqualTo(MorceauxDeposes.ACCEPTE), "le relevé ne finit pas par « accepté »");
        }

        [Test]
        public void LeReleveDUneCopieAmputeeSortUnEtDitSaRaison()
        {
            var releve = MorceauxDeposes.ReleverLeDossier(EcrireLEssai(MorceauDEssai.Faute.PisteRetiree), TempsParMesure);
            Assert.That(releve.Code, Is.EqualTo(1), "le relevé d'une copie amputée ne sort pas 1");
            Assert.That(releve.Texte, Does.EndWith("refusé : la piste « voix » est absente"), "le relevé ne dit pas la raison du refus :\n" + releve.Texte);
            Assert.That(releve.Texte.Split('\n').Any(l => l.StartsWith("voix") && l.EndsWith("absente")), Is.True, "le relevé ne dit pas la piste absente");
            RienNEstImporte();
        }

        [Test]
        public void UneDonneeVideDitQueLaSyntheseJoue()
        {
            var vide = ScriptableObject.CreateInstance<MorceauDesSalles>();
            aDetruire.Add(vide);
            foreach (var donnee in new[] { null, vide })
            {
                var releve = MorceauxDeposes.ReleverLaDonnee(donnee, TempsParMesure);
                Assert.That(releve.Code, Is.EqualTo(0), "une donnée vide ne sort pas 0");
                Assert.That(releve.AucunMorceau, Is.True);
                Assert.That(releve.Texte, Is.EqualTo("aucun morceau déposé : la synthèse joue"));
            }
        }

        [Test]
        public void LeReleveDeLaDonneeImporteeLaJugeCommeLeJeu()
        {
            Assert.That(Importer(EcrireLEssai()).Accepte, Is.True);
            var releve = MorceauxDeposes.ReleverLaDonnee(AssetDatabase.LoadAssetAtPath<MorceauDesSalles>(DONNEE), TempsParMesure);
            Assert.That(releve.Code, Is.EqualTo(0), "la donnée importée est refusée :\n" + releve.Texte);
            Assert.That(releve.Plan.Mesures, Is.EqualTo(MorceauDEssai.MESURES));
            Assert.That(releve.Plan.Longueur, Is.EqualTo(MorceauDEssai.TramesDeLaBoucle));
        }
    }
}
