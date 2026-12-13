using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les types d'ennemis du catalogue : le contact, le tireur et le lourd, puis le rôdeur et le mortier. Chacun a son asset
    // de réglages, et le catalogue les rassemble.
    //   - Le motif : sur une horloge audio simulée (tampons de 256 ou 512 échantillons, 48 000 ou 44 100 Hz, images de 7 à
    //     33 ms), chaque type enchaîne 200 attaques. Chacune frappe sur un temps de son motif, son annonce dure ses temps
    //     entiers, et le tir du tireur part sur le contretemps. Un motif vide ne lance aucune attaque : son relevé est
    //     vide, donc fautif. Un relevé jugé sur le motif d'un autre type est vu fautif.
    //   - Le couloir du tireur : ce qu'il touche, le trait qui le parcourt du départ du tir à sa frappe.
    //   - La défense est la même face aux trois : hors du temps, la parade bloque le coup du lourd comme tout coup.
    //   - Le catalogue fabrique chaque type : son corps, sa silhouette sans collision, son contrôle et sa zone.
    // Tous les chiffres viennent des réglages livrés.
    public class TroisEnnemisTests
    {
        public const string CHEMIN_DU_CATALOGUE = "Assets/Larsen/Ennemis/CatalogueDesEnnemis.asset";
        public const string CHEMIN_DU_TIREUR = "Assets/Larsen/Ennemis/ReglagesDuTireur.asset";
        public const string CHEMIN_DU_LOURD = "Assets/Larsen/Ennemis/ReglagesDuLourd.asset";
        public const string CHEMIN_DU_RODEUR = "Assets/Larsen/Ennemis/ReglagesDuRodeur.asset";
        public const string CHEMIN_DU_MORTIER = "Assets/Larsen/Ennemis/ReglagesDuMortier.asset";
        // Les types du catalogue livré, dans son ordre.
        public static readonly string[] TYPES = { "contact", "tireur", "lourd", "rodeur", "mortier" };

        const int ATTAQUES = 200;
        const int IMAGES_MAX = 2000000;
        static readonly double[] IMAGES_S = { 0.0167, 0.007, 0.033, 0.011, 0.025, 0.0167, 0.009, 0.031, 0.014, 0.02, 0.0083 };
        const double RETARD_S = 0.09;
        const double TEMPO = 120;
        const double DERIVE = 1e-4;
        static readonly Vector3 AILLEURS = new Vector3(300, 0, -300);

        static double Tolerance(int frequence, int tampon) => IMAGES_S.Max() * (1 + DERIVE) + (double)tampon / frequence;

        public static CatalogueDesEnnemis CatalogueLivre()
        {
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(CHEMIN_DU_CATALOGUE);
            Assert.That(catalogue, Is.Not.Null, "le catalogue des ennemis n'est pas à " + CHEMIN_DU_CATALOGUE);
            return catalogue;
        }

        // Une copie des réglages livrés du type `nom` : un test qui la change ne touche pas à l'asset.
        public static ReglagesDeLEnnemi ReglageLivre(string nom)
        {
            var livre = CatalogueLivre().Trouver(nom);
            Assert.That(livre, Is.Not.Null, "le catalogue ne connaît pas le type " + nom);
            return Object.Instantiate(livre);
        }

        readonly List<Object> aDetruire = new List<Object>();

        ReglagesDeLEnnemi Copie(string nom)
        {
            var copie = ReglageLivre(nom);
            aDetruire.Add(copie);
            return copie;
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
        }

        // ------------------------------- le motif, en fonctions pures

        [Test]
        public void UnMotifFauxEstDit()
        {
            Assert.That(MotifDeLEnnemi.Faute(1, new[] { 0 }), Is.Null);
            Assert.That(MotifDeLEnnemi.Faute(4, new[] { 1, 3 }), Is.Null);
            Assert.That(MotifDeLEnnemi.Faute(2, new int[0]), Does.Contain("vide"));
            Assert.That(MotifDeLEnnemi.Faute(2, null), Does.Contain("vide"));
            Assert.That(MotifDeLEnnemi.Faute(0, new[] { 0 }), Does.Contain("période"));
            Assert.That(MotifDeLEnnemi.Faute(2, new[] { 2 }), Does.Contain("sort de son cycle"));
            Assert.That(MotifDeLEnnemi.Faute(2, new[] { -1 }), Does.Contain("sort de son cycle"));
        }

        [Test]
        public void LaProchaineFrappeEstLePremierTempsDuMotif()
        {
            Assert.That(MotifDeLEnnemi.ProchaineFrappe(7, 1, new[] { 0 }), Is.EqualTo(7), "sur chaque temps, le temps demandé convient");
            Assert.That(MotifDeLEnnemi.ProchaineFrappe(7, 2, new[] { 0 }), Is.EqualTo(8), "un temps sur deux, pair");
            Assert.That(MotifDeLEnnemi.ProchaineFrappe(8, 2, new[] { 0 }), Is.EqualTo(8));
            Assert.That(MotifDeLEnnemi.ProchaineFrappe(8, 2, new[] { 1 }), Is.EqualTo(9), "un temps sur deux, impair");
            Assert.That(MotifDeLEnnemi.ProchaineFrappe(5, 4, new[] { 0, 3 }), Is.EqualTo(7));
            Assert.That(MotifDeLEnnemi.ProchaineFrappe(-3, 2, new[] { 1 }), Is.EqualTo(1));
            Assert.That(MotifDeLEnnemi.ProchaineFrappe(8, 2, new int[0]), Is.EqualTo(-1), "un motif vide a une prochaine frappe");
            Assert.That(MotifDeLEnnemi.Contient(8, 2, new[] { 0 }), Is.True);
            Assert.That(MotifDeLEnnemi.Contient(9, 2, new[] { 0 }), Is.False);
            Assert.That(MotifDeLEnnemi.Contient(9, 2, new int[0]), Is.False);
        }

        // ------------------------------- deux cents attaques par type

        // Ce qu'on a vu d'une attaque ; -1 pour un instant que le relevé n'a pas vu.
        public sealed class Releve
        {
            public long Debut, Frappe;
            public double DepartPrevu, FrappePrevue;
            public double Apparition = -1, DepartVu = -1, Resolution = -1;
            public bool EstUnTir;
        }

        // Joue l'ennemi, éveillé, le héros à portée, jusqu'à `attaques` attaques résolues ; rend leur relevé.
        static List<Releve> Jouer(ReglagesDeLEnnemi reglage, int frequence, int tampon, int attaques)
        {
            var source = new HorlogeDuMorceauTests.SourceAudioSimulee(frequence, tampon, DERIVE);
            var lecture = new LectureDuMorceau(source, CarteDesTemps.ATempoConstant(TEMPO, 0), source.TempsDsp + IMAGES_S[0]);
            var ennemi = new Ennemi(reglage);
            ennemi.Eveiller();
            var heros = Vector2.right * (reglage.porteeDeDeclenchement / 2);
            var releves = new List<Releve>();
            Releve enCours = null;
            int resolues = 0;
            for (int i = 0; i < IMAGES_MAX && resolues < attaques; i++)
            {
                double dt = IMAGES_S[i % IMAGES_S.Length];
                source.Avancer(dt);
                var horloge = lecture.Commence ? lecture.Horloge : null;
                long joues = lecture.EchantillonsJoues;
                double instant = horloge != null ? horloge.Instant(joues) : double.NaN;

                int avant = ennemi.AttaquesLancees;
                var pas = ennemi.Avancer((float)dt, Vector2.zero, heros, horloge, joues, RETARD_S);
                if (ennemi.AttaquesLancees > avant)
                {
                    var a = ennemi.Attaque;
                    enCours = new Releve { Debut = a.Debut, Frappe = a.Frappe, DepartPrevu = a.InstantDuDepart, FrappePrevue = a.InstantDeLaFrappe, EstUnTir = a.EstUnTir };
                    releves.Add(enCours);
                }
                if (enCours != null && ennemi.ZoneVisible && enCours.Apparition < 0) enCours.Apparition = instant;
                if (enCours != null && ennemi.TirParti && enCours.DepartVu < 0) enCours.DepartVu = instant;
                if (pas.Frappe)
                {
                    Assert.That(enCours, Is.Not.Null, "un coup se résout sans attaque décidée");
                    enCours.Resolution = instant;
                    resolues++;
                    enCours = null;
                }
                // Avant toute image qui pourrait lancer une attaque, un motif faux se voit : l'ennemi ne décide jamais.
                if (i > IMAGES_MAX / 100 && releves.Count == 0) break;
            }
            return releves.Where(x => x.Resolution >= 0).ToList();
        }

        // Les fautes d'un relevé face au motif d'un type : chaque attaque frappe sur un temps du motif, `tempsDAnnonce`
        // temps après son début ; sa zone apparaît au plus `tolerance` secondes après le temps du début, jamais avant ;
        // son tir, s'il en a un, part `avance` d'un temps avant la frappe (le contretemps pour une moitié) et se voit
        // parti au plus `tolerance` après, jamais avant ; le coup ne se résout pas avant la frappe. Un relevé vide est une
        // faute : il ne prouve rien.
        public static List<string> Fautes(IList<Releve> releves, CarteDesTemps carte, int periode, int[] motif, int tempsDAnnonce, float avance, double tolerance)
        {
            var fautes = new List<string>();
            if (releves.Count == 0)
            {
                fautes.Add("aucune attaque relevée : le contrôle ne prouve rien");
                return fautes;
            }
            for (int i = 0; i < releves.Count; i++)
            {
                var a = releves[i];
                string nom = "attaque " + i + " (temps " + a.Debut + " → " + a.Frappe + ")";
                if (!MotifDeLEnnemi.Contient(a.Frappe, periode, motif)) fautes.Add(nom + " : elle frappe hors de son motif");
                if (a.Frappe - a.Debut != tempsDAnnonce) fautes.Add(nom + " : elle frappe " + (a.Frappe - a.Debut) + " temps après son début, au lieu de " + tempsDAnnonce);
                if (a.Debut < 0 || a.Frappe < 1) continue;
                double debut = carte.InstantDuTemps(a.Debut);
                double frappe = carte.InstantDuTemps(a.Frappe);
                double apparition = a.Apparition - debut;
                if (a.Apparition < 0 || apparition < 0 || apparition > tolerance)
                    fautes.Add(nom + " : sa zone apparaît à " + (apparition * 1000).ToString("F1") + " ms de son temps");
                if (Math.Abs(a.FrappePrevue - frappe) > 1e-9) fautes.Add(nom + " : l'instant de sa frappe n'est pas celui de son temps");
                double depart = frappe - avance * (frappe - carte.InstantDuTemps(a.Frappe - 1));
                if (Math.Abs(a.DepartPrevu - depart) > 1e-9) fautes.Add(nom + " : son coup part à " + ((a.DepartPrevu - depart) * 1000).ToString("F3") + " ms de l'instant attendu");
                if ((avance > 0) != a.EstUnTir) fautes.Add(nom + " : " + (a.EstUnTir ? "c'est un tir alors que son coup ne part pas en avance" : "ce n'est pas un tir alors que son coup part en avance"));
                if (avance > 0)
                {
                    double vu = a.DepartVu - depart;
                    if (a.DepartVu < 0 || vu < 0 || vu > tolerance) fautes.Add(nom + " : son tir se voit parti à " + (vu * 1000).ToString("F1") + " ms de son instant");
                }
                else if (a.DepartVu >= 0) fautes.Add(nom + " : un tir est vu parti alors que le coup n'en est pas un");
                if (a.Resolution < frappe) fautes.Add(nom + " : le coup se résout avant son temps");
            }
            return fautes;
        }

        static IEnumerable<TestCaseData> ChaqueTypeAChaqueHorloge()
        {
            foreach (string type in TYPES)
                foreach (var (frequence, tampon) in new[] { (48000, 256), (48000, 512), (44100, 256), (44100, 512) })
                    yield return new TestCaseData(type, frequence, tampon).SetName("DeuxCentsAttaquesPartentSurLeMotif_" + type + "_" + frequence + "_" + tampon);
        }

        [TestCaseSource(nameof(ChaqueTypeAChaqueHorloge))]
        public void DeuxCentsAttaquesPartentSurLeMotif(string type, int frequence, int tampon)
        {
            var r = Copie(type);
            var releves = Jouer(r, frequence, tampon, ATTAQUES);
            Assert.That(releves, Has.Count.EqualTo(ATTAQUES), "le " + type + " n'a pas mené ses " + ATTAQUES + " attaques");
            var fautes = Fautes(releves, CarteDesTemps.ATempoConstant(TEMPO, 0), r.periodeDuMotif, r.tempsDuMotif, r.tempsDAnnonce, r.avanceDuDepart, Tolerance(frequence, tampon));
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes.Take(20)));
        }

        // Ce que la fiche promet de chaque motif : le contact peut frapper sur chaque temps, le lourd un temps sur deux,
        // le tireur sur l'autre, et son tir part sur le contretemps.
        [Test]
        public void LesTroisMotifsSontCeuxDesTroisEnnemis()
        {
            var contact = Copie("contact");
            var tireur = Copie("tireur");
            var lourd = Copie("lourd");
            Assert.That(Enumerable.Range(0, 8).All(k => MotifDeLEnnemi.Contient(k, contact.periodeDuMotif, contact.tempsDuMotif)), Is.True, "le contact ne peut pas frapper sur chaque temps");
            Assert.That(contact.avanceDuDepart, Is.EqualTo(0));

            var tempsDuLourd = Enumerable.Range(0, 8).Where(k => MotifDeLEnnemi.Contient(k, lourd.periodeDuMotif, lourd.tempsDuMotif)).ToArray();
            var tempsDuTireur = Enumerable.Range(0, 8).Where(k => MotifDeLEnnemi.Contient(k, tireur.periodeDuMotif, tireur.tempsDuMotif)).ToArray();
            Assert.That(tempsDuLourd, Is.EqualTo(new[] { 0, 2, 4, 6 }), "le lourd ne frappe pas un temps sur deux");
            Assert.That(tempsDuTireur, Is.EqualTo(new[] { 1, 3, 5, 7 }), "le tir ne frappe pas sur l'autre temps");
            Assert.That(tempsDuLourd.Intersect(tempsDuTireur), Is.Empty, "le lourd et le tireur frappent sur le même temps");
            Assert.That(tireur.avanceDuDepart, Is.EqualTo(0.5f), "le tir ne part pas sur le contretemps");
            Assert.That(lourd.avanceDuDepart, Is.EqualTo(0));
            Assert.That(lourd.tempsDAnnonce, Is.GreaterThan(contact.tempsDAnnonce), "le lourd ne s'annonce pas plus longtemps que le contact");
        }

        [Test]
        public void UnMotifVideNeLanceAucuneAttaqueEtSonReleveEchoue()
        {
            var r = Copie("lourd");
            r.tempsDuMotif = new int[0];
            var releves = Jouer(r, 48000, 256, ATTAQUES);
            Assert.That(releves, Is.Empty, "un ennemi au motif vide attaque quand même");
            var fautes = Fautes(releves, CarteDesTemps.ATempoConstant(TEMPO, 0), r.periodeDuMotif, r.tempsDuMotif, r.tempsDAnnonce, r.avanceDuDepart, Tolerance(48000, 256));
            Assert.That(fautes, Is.Not.Empty, "un relevé vide passe");
        }

        // Le relevé d'un type jugé sur le motif d'un autre est fautif : le contrôle distingue les motifs.
        [Test]
        public void UnReleveJugeSurLeMotifDUnAutreTypeEstVu()
        {
            var contact = Copie("contact");
            var tireur = Copie("tireur");
            var lourd = Copie("lourd");
            var carte = CarteDesTemps.ATempoConstant(TEMPO, 0);
            double tolerance = Tolerance(48000, 256);

            var duLourd = Jouer(lourd, 48000, 256, ATTAQUES / 10);
            Assert.That(Fautes(duLourd, carte, tireur.periodeDuMotif, tireur.tempsDuMotif, lourd.tempsDAnnonce, lourd.avanceDuDepart, tolerance).Count,
                Is.GreaterThanOrEqualTo(duLourd.Count), "le lourd jugé sur les temps du tireur n'est pas vu");

            // Le contact frappe sur n'importe quel temps : jugé sur un temps sur deux, une part de ses attaques est hors motif.
            var duContact = Jouer(contact, 48000, 256, ATTAQUES);
            Assert.That(Fautes(duContact, carte, lourd.periodeDuMotif, lourd.tempsDuMotif, contact.tempsDAnnonce, contact.avanceDuDepart, tolerance), Is.Not.Empty,
                "le contact jugé sur le motif du lourd n'est pas vu");

            // Un tir jugé comme un coup de mêlée (sans avance), ou parti un quart de temps avant la frappe, est vu.
            var duTireur = Jouer(tireur, 48000, 256, ATTAQUES / 10);
            Assert.That(Fautes(duTireur, carte, tireur.periodeDuMotif, tireur.tempsDuMotif, tireur.tempsDAnnonce, 0, tolerance).Count, Is.GreaterThanOrEqualTo(duTireur.Count));
            Assert.That(Fautes(duTireur, carte, tireur.periodeDuMotif, tireur.tempsDuMotif, tireur.tempsDAnnonce, 0.25f, tolerance).Count, Is.GreaterThanOrEqualTo(duTireur.Count));
        }

        [Test]
        public void LeMotifVientDeLaDonnee()
        {
            var r = Copie("contact");
            r.periodeDuMotif = 4;
            r.tempsDuMotif = new[] { 3 };
            var releves = Jouer(r, 48000, 256, ATTAQUES / 10);
            Assert.That(releves, Has.Count.EqualTo(ATTAQUES / 10));
            Assert.That(releves.All(a => a.Frappe % 4 == 3), Is.True, "le motif changé dans la donnée ne déplace pas les frappes");
        }

        // ------------------------------- le couloir du tireur

        static Horloge HorlogeDEssai() => new Horloge(CarteDesTemps.ATempoConstant(TEMPO, 0), 48000);

        static long Echantillons(Horloge h, double temps) => (long)Math.Round(temps * 60 / TEMPO * h.Frequence);

        // L'attaque d'un tireur posé à l'origine, tourné vers +x, décidée au milieu du temps 2.
        static AttaqueDeLEnnemi Tir(ReglagesDeLEnnemi tireur, Horloge h)
        {
            Assert.That(AttaqueDeLEnnemi.Preparer(h, Echantillons(h, 2.5), tireur, RETARD_S, Vector2.zero, Vector2.right, out var attaque), Is.True);
            return attaque;
        }

        [Test]
        public void LeTirFrappeSurSonMotifEtPartSurLeContretemps()
        {
            var tireur = Copie("tireur");
            var h = HorlogeDEssai();
            var attaque = Tir(tireur, h);
            // Décidé au temps 2,5 : la frappe au plus tôt au temps 3 + 2 = 5, qui est du motif (impair).
            Assert.That(attaque.Frappe, Is.EqualTo(5));
            Assert.That(attaque.Debut, Is.EqualTo(5 - tireur.tempsDAnnonce));
            Assert.That(attaque.EstUnTir, Is.True);
            Assert.That(attaque.InstantDuDepart, Is.EqualTo(4.5 * 60 / TEMPO).Within(1e-9), "le tir ne part pas sur le contretemps");
            Assert.That(attaque.InstantDeLaFrappe, Is.EqualTo(5 * 60 / TEMPO).Within(1e-9));
            Assert.That(attaque.Forme, Is.EqualTo(FormeDeLaZone.Couloir));
        }

        [Test]
        public void LeCouloirToucheCeQuiEstDevantLeTireurDansSaLargeur()
        {
            var tireur = Copie("tireur");
            var attaque = Tir(tireur, HorlogeDEssai());
            float corps = 0.5f;
            float debut = tireur.avanceeDeLaZone;
            float fin = debut + tireur.longueurDeLaZone;
            float bord = tireur.largeurDeLaZone / 2 + corps;

            Assert.That(attaque.Centre.x, Is.EqualTo(debut).Within(1e-5), "le couloir ne commence pas à son avancée devant le tireur");
            Assert.That(attaque.Touche(new Vector2(debut + 1, 0), corps), Is.True, "le héros dans l'axe du tir n'est pas touché");
            Assert.That(attaque.Touche(new Vector2(fin - 0.1f, 0), corps), Is.True, "le bout du couloir ne touche pas");
            Assert.That(attaque.Touche(new Vector2(fin + corps + 0.1f, 0), corps), Is.False, "le tir touche au-delà de sa longueur");
            Assert.That(attaque.Touche(new Vector2(debut - corps - 0.1f, 0), corps), Is.False, "le tir touche derrière le tireur");
            Assert.That(attaque.Touche(new Vector2(debut + 3, bord - 0.05f), corps), Is.True, "le bord du couloir ne touche pas un corps qui le chevauche");
            Assert.That(attaque.Touche(new Vector2(debut + 3, bord + 0.05f), corps), Is.False, "un pas de côté ne sort pas du couloir");
            Assert.That(attaque.Touche(new Vector2(debut + 3, -bord - 0.05f), corps), Is.False);
        }

        [Test]
        public void LeCouloirSuitLaDirectionDuTir()
        {
            var tireur = Copie("tireur");
            var h = HorlogeDEssai();
            var enBiais = new Vector2(1, 1).normalized;
            Assert.That(AttaqueDeLEnnemi.Preparer(h, Echantillons(h, 2.5), tireur, RETARD_S, new Vector2(4, -2), enBiais, out var attaque), Is.True);
            var auMilieu = new Vector2(4, -2) + enBiais * (tireur.avanceeDeLaZone + tireur.longueurDeLaZone / 2);
            Assert.That(attaque.Touche(auMilieu, 0.5f), Is.True, "le milieu du couloir en biais n'est pas touché");
            var surLeCote = auMilieu + new Vector2(-enBiais.y, enBiais.x) * (tireur.largeurDeLaZone / 2 + 0.6f);
            Assert.That(attaque.Touche(surLeCote, 0.5f), Is.False, "un pas de côté ne sort pas du couloir en biais");
        }

        [Test]
        public void LeTirCourtLeLongDuCouloirDeSonDepartASaFrappe()
        {
            var tireur = Copie("tireur");
            var attaque = Tir(tireur, HorlogeDEssai());
            double depart = attaque.InstantDuDepart, frappe = attaque.InstantDeLaFrappe;
            Assert.That(attaque.TirParti(depart - 0.001), Is.False, "le tir est parti avant son instant");
            Assert.That(attaque.PartDuTir(depart - 0.001), Is.EqualTo(0));
            Assert.That(attaque.TirParti(depart), Is.True);
            Assert.That(attaque.PartDuTir((depart + frappe) / 2), Is.EqualTo(0.5f).Within(1e-5));
            Assert.That(attaque.PartDuTir(frappe), Is.EqualTo(1));
            Assert.That(attaque.PartRemplie((attaque.InstantDuDebut + frappe) / 2), Is.EqualTo(0.5f).Within(1e-5), "le couloir ne se remplit pas en ligne droite");
        }

        // Un coup de mêlée n'est pas un tir : il part en frappant.
        [Test]
        public void UnCoupDeMeleeNEstPasUnTir()
        {
            var h = HorlogeDEssai();
            foreach (string type in new[] { "contact", "lourd" })
            {
                Assert.That(AttaqueDeLEnnemi.Preparer(h, Echantillons(h, 2.5), Copie(type), RETARD_S, Vector2.zero, Vector2.right, out var attaque), Is.True);
                Assert.That(attaque.EstUnTir, Is.False, type);
                Assert.That(attaque.InstantDuDepart, Is.EqualTo(attaque.InstantDeLaFrappe), type);
                Assert.That(attaque.TirParti(attaque.InstantDeLaFrappe + 1), Is.False, type);
                Assert.That(attaque.Forme, Is.EqualTo(FormeDeLaZone.Disque), type);
            }
        }

        // ------------------------------- la même défense face aux trois

        // Le tempo récompense et ne punit jamais : aucun type n'a de coup qui retire son effet à une parade pressée hors
        // du temps. Les réglages d'un ennemi n'ont aucun champ qui le permette.
        [Test]
        public void AucunTypeNePunitUneParadeHorsDuTemps()
        {
            var champs = typeof(ReglagesDeLEnnemi).GetFields().Select(f => f.Name.ToLowerInvariant()).ToList();
            Assert.That(champs, Is.Not.Empty);
            Assert.That(champs.Where(c => c.Contains("perce") || c.Contains("imparable")), Is.Empty, "un réglage d'ennemi retire son effet à un geste hors du temps");
            // La parade en cours, pressée hors du temps, bloque ; sur le temps, elle renvoie.
            Assert.That(Defense.Juger(8, -1, -1, true, true), Is.EqualTo(IssueDuCoup.Bloque));
            Assert.That(Defense.Juger(8, 8, -1, true, true), Is.EqualTo(IssueDuCoup.Renvoye));
        }

        // ------------------------------- le catalogue

        [Test]
        public void LeCatalogueLivreConnaitSesCinqTypesEtNAucuneFaute()
        {
            var catalogue = CatalogueLivre();
            Assert.That(catalogue.Noms(), Is.EqualTo(TYPES));
            Assert.That(catalogue.Fautes(), Is.Empty, string.Join("\n", catalogue.Fautes()));
            Assert.That(catalogue.Trouver("contact"), Is.SameAs(AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE)));
            Assert.That(catalogue.Trouver("tireur"), Is.SameAs(AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(CHEMIN_DU_TIREUR)));
            Assert.That(catalogue.Trouver("lourd"), Is.SameAs(AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(CHEMIN_DU_LOURD)));
            Assert.That(catalogue.Trouver("rodeur"), Is.SameAs(AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(CHEMIN_DU_RODEUR)));
            Assert.That(catalogue.Trouver("mortier"), Is.SameAs(AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(CHEMIN_DU_MORTIER)));
            Assert.That(catalogue.Trouver("dragon"), Is.Null);
            Assert.That(catalogue.matiereDuCorps, Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Ennemi.mat")));
            Assert.That(catalogue.matiereDuDanger, Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Danger.mat")));
            // La marque d'un ennemi qui sort de la neige est froide : la matière de l'anneau et du cercle de départ.
            Assert.That(catalogue.matiereDeLaMarque, Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Anneau.mat")));
        }

        // Une sortie de la neige incomplète, une marque sans matière, ou une marque à la matière du danger, est une faute du
        // catalogue.
        [Test]
        public void UneSortieDeLaNeigeIncompleteOuSansMatiereFroideEstUneFaute()
        {
            var catalogue = Object.Instantiate(CatalogueLivre());
            aDetruire.Add(catalogue);
            Assert.That(catalogue.Fautes(), Is.Empty, "le catalogue livré a déjà une faute : le test ne prouve rien");
            var sansRayon = Copie("contact");
            Assert.That(sansRayon.tempsDeLaMarque, Is.GreaterThan(0), "le pillard livré ne sort pas de la neige : le test ne prouve rien");
            sansRayon.rayonDeLaMarque = 0;
            catalogue.types = new[] { sansRayon };
            Assert.That(string.Join("\n", catalogue.Fautes()), Does.Contain("contact : sa sortie de la neige"));

            catalogue.types = new[] { Copie("contact") };
            catalogue.matiereDeLaMarque = null;
            Assert.That(string.Join("\n", catalogue.Fautes()), Does.Contain("la matière de la marque manque"));
            catalogue.matiereDeLaMarque = catalogue.matiereDuDanger;
            Assert.That(string.Join("\n", catalogue.Fautes()), Does.Contain("la matière de la marque est celle du danger"));
        }

        [Test]
        public void UnCatalogueIncompletDitCeQuiManque()
        {
            var catalogue = Object.Instantiate(CatalogueLivre());
            aDetruire.Add(catalogue);
            var sansMotif = Copie("contact");
            sansMotif.tempsDuMotif = new int[0];
            var sansCorps = Copie("tireur");
            sansCorps.rayonDuCorps = 0;
            sansCorps.silhouette = new PartieDeSilhouette[0];
            var doublon = Copie("contact");
            var sansZone = Copie("lourd");
            sansZone.rayonDeLaZone = 0;
            catalogue.types = new[] { sansMotif, sansCorps, doublon, sansZone, null };
            catalogue.matiereDuDanger = null;

            var fautes = string.Join("\n", catalogue.Fautes());
            Assert.That(fautes, Does.Contain("motif est vide"));
            Assert.That(fautes, Does.Contain("tireur : son corps n'a pas de mesures"));
            Assert.That(fautes, Does.Contain("tireur : sa silhouette est vide"));
            Assert.That(fautes, Does.Contain("deux types s'appellent « contact »"));
            Assert.That(fautes, Does.Contain("lourd : sa zone en disque n'a pas de rayon"));
            Assert.That(fautes, Does.Contain("n'a pas de réglages"));
            Assert.That(fautes, Does.Contain("la matière du danger manque"));

            catalogue.types = new ReglagesDeLEnnemi[0];
            Assert.That(catalogue.Fautes(), Has.Some.Contains("aucun type"));
        }

        // ------------------------------- le boss du catalogue

        public const string CHEMIN_DU_BOSS = "Assets/Larsen/Boss/ReglagesDuBoss.asset";
        public const string CHEMIN_DU_FICHIER_DU_BOSS = "Assets/Larsen/Boss/BossDuJeu.txt";
        public static readonly string[] ATTAQUES_DU_BOSS = { "frappe", "salve", "onde" };

        [Test]
        public void LeCatalogueLivrePorteLeBossAPartDeSesTypes()
        {
            var catalogue = CatalogueLivre();
            Assert.That(catalogue.boss, Is.SameAs(AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(CHEMIN_DU_BOSS)), "le catalogue ne porte pas le boss livré");
            Assert.That(catalogue.boss.type, Is.EqualTo("boss"));
            Assert.That(catalogue.boss.nomALEcran, Is.EqualTo("le boss"));
            Assert.That(catalogue.boss.Fautes(), Is.Empty, string.Join("\n", catalogue.boss.Fautes()));
            Assert.That(catalogue.Noms(), Is.EqualTo(TYPES), "le boss est parmi les types qu'une salle peut demander");
            Assert.That(catalogue.Trouver("boss"), Is.Null, "une salle trouverait le boss");
            Assert.That(catalogue.boss.NomsDesAttaques(), Is.EqualTo(ATTAQUES_DU_BOSS), "le boss ne dessine pas les trois attaques de son fichier");
        }

        [Test]
        public void UnCatalogueSansBossOuAuBossIncompletLeDit()
        {
            var catalogue = Object.Instantiate(CatalogueLivre());
            aDetruire.Add(catalogue);
            catalogue.boss = null;
            Assert.That(catalogue.Fautes(), Has.Some.Contains("le boss manque"));
            Assert.That(() => catalogue.FabriquerLeBoss(AILLEURS), Throws.InvalidOperationException);

            var incomplet = Object.Instantiate(CatalogueLivre().boss);
            aDetruire.Add(incomplet);
            incomplet.rayonDuCorps = 0;
            incomplet.silhouette = new PartieDeSilhouette[0];
            var attaques = (AttaqueDuBossEnScene[])incomplet.attaques.Clone();
            attaques[0].rayonDeLaZone = 0;
            attaques[1].longueurDeLaZone = 0;
            attaques[2].nom = attaques[0].nom;
            incomplet.attaques = attaques;
            catalogue.boss = incomplet;
            var fautes = string.Join("\n", catalogue.Fautes());
            Assert.That(fautes, Does.Contain("le corps du boss n'a pas de mesures"));
            Assert.That(fautes, Does.Contain("la silhouette du boss est vide"));
            Assert.That(fautes, Does.Contain("frappe du boss : sa zone en disque n'a pas de rayon"));
            Assert.That(fautes, Does.Contain("salve du boss : sa zone en couloir n'a pas de longueur ou de largeur"));
            Assert.That(fautes, Does.Contain("deux attaques du boss s'appellent « frappe »"));

            var homonyme = Object.Instantiate(CatalogueLivre().boss);
            aDetruire.Add(homonyme);
            homonyme.type = "lourd";
            catalogue.boss = homonyme;
            Assert.That(catalogue.Fautes(), Has.Some.Contains("le boss porte le nom du type « lourd »"));
        }

        // Le corps du boss : un CharacterController à ses mesures, sa silhouette à la matière du corps et sans collision,
        // sa cible au registre, et le coup du héros passé à qui l'écoute ; caché, il ne se touche plus.
        [Test]
        public void LeCatalogueFabriqueLeCorpsDuBoss()
        {
            var catalogue = CatalogueLivre();
            var boss = catalogue.FabriquerLeBoss(AILLEURS, Vector3.back);
            aDetruire.Add(boss.gameObject);
            var r = catalogue.boss;
            var corps = boss.GetComponent<CharacterController>();
            Assert.That(corps, Is.Not.Null);
            Assert.That(corps.radius, Is.EqualTo(r.rayonDuCorps));
            Assert.That(corps.height, Is.EqualTo(r.hauteurDuCorps));
            Assert.That(boss.transform.position.y, Is.EqualTo(AILLEURS.y + r.hauteurDuCorps / 2).Within(1e-4f), "le milieu du corps n'est pas à mi-hauteur");
            Assert.That(Vector3.Angle(boss.transform.forward, Vector3.back), Is.LessThan(1e-3f), "le boss ne regarde pas où on le tourne");

            var parties = boss.GetComponentsInChildren<MeshRenderer>(true);
            Assert.That(parties, Has.Length.EqualTo(r.silhouette.Length), "la silhouette n'a pas toutes ses formes");
            foreach (var partie in parties)
            {
                Assert.That(partie.name, Does.StartWith("Silhouette"), "une forme ne se nomme pas comme une silhouette : le Studio ne saurait pas l'éteindre");
                Assert.That(partie.sharedMaterial, Is.SameAs(catalogue.matiereDuCorps), "une forme n'a pas la matière froide du corps");
                Assert.That(partie.GetComponent<Collider>() == null || !partie.GetComponent<Collider>().enabled, Is.True, "une forme a une collision");
            }

            Assert.That(Cible.Toutes, Does.Contain(boss), "le corps du boss n'est pas une cible");
            float recu = -1;
            boss.UnCoupEstRecu += d => recu = d;
            boss.Encaisser(null, 12.5f, true);
            Assert.That(recu, Is.EqualTo(12.5f), "le coup du héros n'est pas passé au contrôle du boss");
            Assert.That(boss.Eclaire, Is.True, "le boss touché ne s'éclaire pas");

            boss.Montrer(false);
            recu = -1;
            Assert.That(boss.Touchable, Is.False);
            Assert.That(corps.enabled, Is.False, "caché, le corps arrête encore");
            boss.Encaisser(null, 12.5f, true);
            Assert.That(recu, Is.EqualTo(-1f), "caché, le boss reçoit encore des coups");
        }

        // Le fichier de boss du jeu se lit par le cœur avec les sections du morceau du boss et les attaques que le boss sait
        // dessiner, et dit ce que dit le fichier d'essai du cœur : ses attaques, son renvoi, son étourdissement, ses phases.
        [Test]
        public void LeFichierDuBossDuJeuSeLitEtEgaleLeFichierDEssai()
        {
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(CHEMIN_DU_FICHIER_DU_BOSS);
            Assert.That(fichier, Is.Not.Null, "le fichier de boss du jeu n'est pas à " + CHEMIN_DU_FICHIER_DU_BOSS);
            var morceau = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(SectionsEnSceneTests.CHEMIN_DU_BOSS);
            Assert.That(morceau, Is.Not.Null, "le morceau du boss n'est pas à " + SectionsEnSceneTests.CHEMIN_DU_BOSS);
            var sections = morceau.sections.Select(s => s.nom).ToList();
            var jeu = PlanDuBoss.Lire(fichier.text, sections, CatalogueLivre().boss.NomsDesAttaques());

            string essai = System.IO.Path.Combine(Application.dataPath, "..", "..", "coeur", "boss", "essai.txt");
            var reference = PlanDuBoss.LireFichier(essai);
            Assert.That(jeu.Attaques.Select(a => (a.Nom, a.Annonce)), Is.EqualTo(reference.Attaques.Select(a => (a.Nom, a.Annonce))));
            Assert.That(jeu.Renvoi, Is.EqualTo(reference.Renvoi));
            Assert.That(jeu.Etourdissement, Is.EqualTo(reference.Etourdissement));
            Assert.That(jeu.Phases.Select(p => p.Section + " " + p.Vie + " " + p.Cycle + " " + string.Join(" ", p.Coups)),
                Is.EqualTo(reference.Phases.Select(p => p.Section + " " + p.Vie + " " + p.Cycle + " " + string.Join(" ", p.Coups))));
            Assert.That(jeu.Phases.Select(p => p.Section), Is.EqualTo(sections), "les phases ne suivent pas les sections du morceau, dans leur ordre");
            Assert.That(() => PlanDuBoss.Lire(fichier.text, sections, new[] { "frappe", "onde" }), Throws.TypeOf<BossRefuse>(),
                "un boss qui ne sait pas dessiner la salve accepte quand même le fichier");
        }

        // Un héros d'essai et un morceau posés loin de l'arène, pour fabriquer des ennemis qui les visent.
        (ControleDuHeros heros, HorlogeDuMorceau horloge) PoserLeHerosEtLeMorceau()
        {
            var reglages = HerosTests.ReglageLivre();
            aDetruire.Add(reglages);
            var temps = HorlogeDuMorceauTests.ReglagesLivres();
            aDetruire.Add(temps);
            var objet = new GameObject("Héros d'essai");
            aDetruire.Add(objet);
            var heros = objet.AddComponent<ControleDuHeros>();
            heros.reglages = reglages;
            heros.Placer(AILLEURS + Vector3.up);
            var morceau = new GameObject("Morceau d'essai", typeof(AudioSource));
            aDetruire.Add(morceau);
            var horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            heros.horloge = horloge;
            return (heros, horloge);
        }

        [TestCase("contact")]
        [TestCase("tireur")]
        [TestCase("lourd")]
        [TestCase("rodeur")]
        [TestCase("mortier")]
        public void LeCatalogueFabriqueUnEnnemiCompletDeChaqueType(string type)
        {
            var catalogue = CatalogueLivre();
            var livre = catalogue.Trouver(type);
            var (heros, horloge) = PoserLeHerosEtLeMorceau();
            var auSol = AILLEURS + Vector3.right * 20;

            var ennemi = catalogue.Fabriquer(type, auSol, heros, horloge, Vector3.left);
            aDetruire.Add(ennemi.gameObject);
            aDetruire.Add(ennemi.Zone.gameObject);
            Physics.SyncTransforms();

            Assert.That(ennemi.reglages, Is.SameAs(livre), "l'ennemi fabriqué n'a pas les réglages de son type");
            Assert.That(ennemi.heros, Is.SameAs(heros));
            Assert.That(ennemi.horloge, Is.SameAs(horloge));
            Assert.That(ennemi.Eveille, Is.False, "l'ennemi fabriqué n'attend pas");
            Assert.That(ennemi.transform.position.y, Is.EqualTo(auSol.y + livre.hauteurDuCorps / 2).Within(1e-4), "le milieu du corps n'est pas à mi-hauteur au-dessus du sol");
            Assert.That(Vector3.Angle(ennemi.transform.forward, Vector3.left), Is.LessThan(0.1f), "l'ennemi ne regarde pas où on le tourne");

            var corps = ennemi.CorpsDeLEnnemi;
            Assert.That(corps.radius, Is.EqualTo(livre.rayonDuCorps));
            Assert.That(corps.height, Is.EqualTo(livre.hauteurDuCorps));
            Assert.That(ennemi.Rayon, Is.EqualTo(livre.rayonDuCorps).Within(0.01f), "le rayon que le coup du héros lit n'est pas celui du corps");
            Assert.That(Cible.Toutes, Has.Member(ennemi), "l'ennemi fabriqué n'est pas une cible");

            var rendus = ennemi.GetComponentsInChildren<Renderer>(true);
            Assert.That(rendus.Length, Is.EqualTo(livre.silhouette.Length), "la silhouette n'a pas une forme par partie des réglages");
            foreach (var rendu in rendus)
            {
                Assert.That(rendu.sharedMaterial, Is.SameAs(catalogue.matiereDuCorps), "une partie de la silhouette n'a pas la matière froide du corps");
                Assert.That(rendu.GetComponent<Collider>(), Is.Null, "une partie de la silhouette a une collision : seul le corps arrête");
            }
            Assert.That(ennemi.GetComponentsInChildren<Collider>(true), Is.EqualTo(new Collider[] { corps }));

            var zone = ennemi.Zone;
            Assert.That(zone, Is.Not.Null, "l'ennemi fabriqué n'a pas de zone");
            Assert.That(zone.ennemi, Is.SameAs(ennemi));
            Assert.That(zone.matiere, Is.SameAs(catalogue.matiereDuDanger));
            Assert.That(zone.transform.parent, Is.Null, "la zone est un enfant de l'ennemi : elle doit rester posée au sol");
            Assert.That(zone.transform.position.y, Is.EqualTo(auSol.y));
        }

        [Test]
        public void UnTypeInconnuNeSeFabriquePas()
        {
            var (heros, horloge) = PoserLeHerosEtLeMorceau();
            Assert.That(() => CatalogueLivre().Fabriquer("dragon", AILLEURS, heros, horloge),
                Throws.InvalidOperationException.With.Message.Contains("« dragon »").And.Message.Contains("contact, tireur, lourd"));
        }

        // ------------------------------- les assets

        // Les champs chiffrés de la classe des réglages.
        static List<System.Reflection.FieldInfo> ChampsChiffres() =>
            typeof(ReglagesDeLEnnemi).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int)).ToList();

        // Les champs sans objet pour ce type : le rayon d'un couloir, la longueur d'un disque, l'avance d'un coup qui n'est
        // pas un tir, le trait d'une zone qui n'est pas un couloir, la distance et la durée d'un recul qu'il n'a pas et la perte
        // d'élan qui le suivrait, les éclats d'un éclatement qu'il ne fait pas, le
        // temps à terre d'un ennemi que le coup fort laisse debout, la marque et la sortie d'un type qui apparaît d'un coup
        // (aucun des trois chiffres de sa sortie de la neige n'est réglé).
        static HashSet<string> ChampsSansObjet(ReglagesDeLEnnemi asset)
        {
            var sansObjet = new HashSet<string>(asset.formeDeLaZone == FormeDeLaZone.Couloir
                ? new[] { "rayonDeLaZone" }
                : new[] { "longueurDeLaZone", "largeurDeLaZone", "rayonDuTrait", "avanceDuDepart" });
            if (asset.sansRecul)
                foreach (var champ in CHAMPS_DU_RECUL) sansObjet.Add(champ);
            if (asset.resteDeboutAuCoupFort) sansObjet.Add("tempsATerre");
            if (!asset.eclateEnTombant)
                foreach (var champ in CHAMPS_DE_L_ECLATEMENT) sansObjet.Add(champ);
            if (!(asset.tempsDeLaMarque > 0) && !(asset.tempsDeLaSortie > 0) && !(asset.rayonDeLaMarque > 0))
                foreach (var champ in CHAMPS_DE_LA_SORTIE) sansObjet.Add(champ);
            if (!(asset.ecartAutourDuHeros > 0) && !(asset.annoncesEnsemble > 0) && !(asset.vitesseEnTournant > 0))
                foreach (var champ in CHAMPS_A_PLUSIEURS) sansObjet.Add(champ);
            return sansObjet;
        }

        // Les chiffres du recul et de la perte d'élan qui le suit : tous réglés pour un type qui recule, tous à 0 pour un type
        // sans recul.
        static readonly string[] CHAMPS_DU_RECUL = { "distanceDuRecul", "dureeDuRecul", "dureeDeLaPerteDElan", "dureeMaximaleDeLaPerteDElan" };
        // Les chiffres de l'éclatement : tous réglés pour un type qui éclate en tombant, tous à 0 pour un type qui reste couché.
        static readonly string[] CHAMPS_DE_L_ECLATEMENT =
        {
            "eclatsDeLEclatement", "eclatsMaximauxDeLEclatement", "dureeDesEclatsDeLEclatement", "vitesseDesEclatsDeLEclatement",
            "ouvertureDesEclatsDeLEclatement", "tailleDesEclatsDeLEclatement",
        };
        // Les chiffres de la sortie de la neige : tous réglés pour un type qui sort de la neige, tous à 0 pour un autre.
        static readonly string[] CHAMPS_DE_LA_SORTIE = { "tempsDeLaMarque", "tempsDeLaSortie", "rayonDeLaMarque" };
        // Les chiffres de l'approche à plusieurs : tous réglés pour un type qui va à plusieurs autour du héros, tous à 0 pour
        // un type qui va seul droit sur lui.
        static readonly string[] CHAMPS_A_PLUSIEURS = { "ecartAutourDuHeros", "annoncesEnsemble", "vitesseEnTournant" };

        // Les champs chiffrés qui ne sont pas sans objet et valent 0 ou moins : non réglés.
        static List<string> ChampsNonRegles(ReglagesDeLEnnemi asset)
        {
            var sansObjet = ChampsSansObjet(asset);
            return ChampsChiffres().Where(f => !sansObjet.Contains(f.Name) && !(Convert.ToSingle(f.GetValue(asset)) > 0)).Select(f => f.Name).ToList();
        }

        // Les champs sans objet qui ne valent pas 0 : réglés pour rien.
        static List<string> ChampsSansObjetReglesPourRien(ReglagesDeLEnnemi asset)
        {
            var sansObjet = ChampsSansObjet(asset);
            return ChampsChiffres().Where(f => sansObjet.Contains(f.Name) && Convert.ToSingle(f.GetValue(asset)) != 0).Select(f => f.Name).ToList();
        }

        // Chaque champ chiffré d'un type est réglé, sauf ceux qui sont sans objet pour lui (voir `ChampsSansObjet`).
        [TestCase("contact")]
        [TestCase("tireur")]
        [TestCase("lourd")]
        [TestCase("rodeur")]
        [TestCase("mortier")]
        public void ChaqueTypeEstEntierementRegle(string type)
        {
            var asset = CatalogueLivre().Trouver(type);
            var sansObjet = ChampsSansObjet(asset);
            var champs = ChampsChiffres();
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");
            var noms = champs.Select(f => f.Name).ToList();
            foreach (string nom in sansObjet) Assert.That(noms, Has.Member(nom), "le champ sans objet " + nom + " n'existe plus");
            foreach (string nom in new[] { "tempsATerre" }.Concat(CHAMPS_DU_RECUL).Concat(CHAMPS_DE_L_ECLATEMENT).Concat(CHAMPS_DE_LA_SORTIE).Concat(CHAMPS_A_PLUSIEURS))
                Assert.That(noms, Has.Member(nom), "le champ " + nom + " n'existe plus");
            var nonRegles = ChampsNonRegles(asset);
            Assert.That(nonRegles, Is.Empty, type + " : champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));
            var regles = ChampsSansObjetReglesPourRien(asset);
            Assert.That(regles, Is.Empty, type + " : champs sans objet pour lui, mais réglés : " + string.Join(", ", regles));
            Assert.That(asset.type, Is.EqualTo(type));
            Assert.That(asset.silhouette, Is.Not.Empty);
            Assert.That(MotifDeLEnnemi.Faute(asset.periodeDuMotif, asset.tempsDuMotif), Is.Null);
        }

        // Un ennemi qui recule ou qui tombe doit avoir réglé son recul et son temps à terre : le lourd copié, à qui l'on
        // retire son « sans recul » sans lui donner de chiffres, est vu non réglé. Et l'inverse : un recul réglé chez qui
        // n'en a pas est vu.
        [Test]
        public void UnEnnemiQuiReculeSansChiffresDeReculNEstPasRegle()
        {
            var lourd = Copie("lourd");
            Assert.That(lourd.sansRecul, Is.True, "le lourd livré a du recul : le test ne prouve rien");
            Assert.That(ChampsNonRegles(lourd), Is.Empty);
            lourd.sansRecul = false;
            lourd.distanceDuRecul = 0;
            lourd.dureeDuRecul = 0;
            Assert.That(ChampsNonRegles(lourd), Is.EquivalentTo(CHAMPS_DU_RECUL),
                "un ennemi qui peut reculer sans distance ni durée de recul, ni perte d'élan, passe pour réglé");

            lourd.distanceDuRecul = 0.5f;
            lourd.dureeDuRecul = 0.1f;
            lourd.dureeDeLaPerteDElan = 0.25f;
            Assert.That(ChampsNonRegles(lourd), Is.EquivalentTo(new[] { "dureeMaximaleDeLaPerteDElan" }),
                "un ennemi qui perd son élan sans plafond de la perte d'élan passe pour réglé");
            lourd.dureeMaximaleDeLaPerteDElan = 0.5f;
            lourd.resteDeboutAuCoupFort = false;
            Assert.That(ChampsNonRegles(lourd), Is.EquivalentTo(new[] { "tempsATerre" }),
                "un ennemi projeté à terre sans temps à terre passe pour réglé");

            var contact = Copie("contact");
            contact.sansRecul = true;
            Assert.That(ChampsSansObjetReglesPourRien(contact), Is.EquivalentTo(CHAMPS_DU_RECUL),
                "un recul ou une perte d'élan réglés chez un ennemi qui n'en a pas passent pour justes");
            contact.resteDeboutAuCoupFort = true;
            Assert.That(ChampsSansObjetReglesPourRien(contact), Has.Member("tempsATerre"),
                "un temps à terre réglé chez un ennemi qui reste debout passe pour juste");
        }

        // Le pillard éclate en tombant et règle ses éclats ; réglé « non », ses éclats réglés sont vus pour rien. Un type qui
        // reste couché, réglé « oui » sans chiffres d'éclatement, est vu non réglé.
        [Test]
        public void UnEnnemiQuiEclateSansChiffresDEclatementNEstPasRegle()
        {
            var pillard = Copie("contact");
            Assert.That(pillard.eclateEnTombant, Is.True, "le pillard livré n'éclate pas en tombant : le test ne prouve rien");
            Assert.That(ChampsNonRegles(pillard), Is.Empty);
            pillard.eclateEnTombant = false;
            Assert.That(ChampsSansObjetReglesPourRien(pillard), Is.EquivalentTo(CHAMPS_DE_L_ECLATEMENT),
                "des éclats réglés chez un ennemi qui n'éclate pas passent pour justes");

            var archer = Copie("tireur");
            Assert.That(archer.eclateEnTombant, Is.False, "l'archer livré éclate en tombant : le test ne prouve rien");
            Assert.That(ChampsNonRegles(archer), Is.Empty);
            archer.eclateEnTombant = true;
            Assert.That(ChampsNonRegles(archer), Is.EquivalentTo(CHAMPS_DE_L_ECLATEMENT),
                "un ennemi qui éclate sans chiffres d'éclatement passe pour réglé");
        }

        // Les noms que l'écran de mort donne aux trois premiers types.
        [Test]
        public void LesNomsALEcranDesTroisPremiersTypesSontCeuxDuJeu()
        {
            var catalogue = CatalogueLivre();
            Assert.That(catalogue.Trouver("contact").nomALEcran, Is.EqualTo("le pillard"));
            Assert.That(catalogue.Trouver("tireur").nomALEcran, Is.EqualTo("l'archer de tertre"));
            Assert.That(catalogue.Trouver("lourd").nomALEcran, Is.EqualTo("le porte-bouclier"));
        }

        // Ce qui distingue les trois à la manette, lu dans les données : le tireur frappe de loin, le lourd est lent, large
        // et solide.
        [Test]
        public void LesTroisTypesNeSeJouentPasPareil()
        {
            var catalogue = CatalogueLivre();
            var contact = catalogue.Trouver("contact");
            var tireur = catalogue.Trouver("tireur");
            var lourd = catalogue.Trouver("lourd");
            Assert.That(tireur.formeDeLaZone, Is.EqualTo(FormeDeLaZone.Couloir));
            Assert.That(tireur.porteeDeDeclenchement, Is.GreaterThan(2 * contact.porteeDeDeclenchement), "le tireur ne frappe pas de loin");
            Assert.That(tireur.longueurDeLaZone + tireur.avanceeDeLaZone, Is.GreaterThan(tireur.porteeDeDeclenchement), "le tir n'atteint pas le héros à sa portée de déclenchement");
            Assert.That(lourd.vitesseDApproche, Is.LessThan(contact.vitesseDApproche), "le lourd n'est pas plus lent que le contact");
            Assert.That(lourd.rayonDeLaZone, Is.GreaterThan(contact.rayonDeLaZone), "la zone du lourd n'est pas plus large");
            Assert.That(lourd.pointsDeVie, Is.GreaterThan(contact.pointsDeVie), "le lourd n'est pas plus solide");
            Assert.That(lourd.degatsDuCoup, Is.GreaterThan(contact.degatsDuCoup), "le coup du lourd ne fait pas plus mal");
            Assert.That(new[] { contact.frequenceDuSon, tireur.frequenceDuSon, lourd.frequenceDuSon }.Distinct().Count(), Is.EqualTo(3), "deux types ont la même note");
        }
    }
}
