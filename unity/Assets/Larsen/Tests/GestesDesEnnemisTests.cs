using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'annonce se lit sur le corps, à toute cadence. Chaque type du catalogue livré, puis le boss, joue ses attaques sur une
    // horloge audio simulée qui avance par tampons de mixage, à 30, 60 et 144 images par seconde, avec ses formes simples
    // puis avec un modèle (celui du Studio quand il existe, sinon un modèle d'essai posé comme le Studio pose le sien). À
    // chaque image, la part de la pose est relevée :
    //   - à mi-annonce, la pose s'écarte du repos, et l'habit qu'on voit bouge ;
    //   - à la première image qui a joué l'échantillon de la frappe, la pose est pleine à une image près, et l'image d'avant
    //     aussi : une image, c'est sa durée plus un tampon de mixage ;
    //   - l'habit ne déborde jamais de son corps au-delà du débord maximal ;
    //   - l'étourdi vacille.
    // Le relevé compte ses annonces : un relevé vide échoue, et un ennemi qui n'attaque pas le prouve. Le boss qui chancelle
    // penche son corps de la même inclinaison, et sa racine tourne pareil, avec et sans les poses.
    // Sur son corps à squelette (chaque type que nomment les réglages des modèles), l'ennemi joue de même ses attaques, à 30,
    // 60 et 144 images par seconde, et le relevé lit l'instant de l'animation `annonce` que son lecteur pose :
    //   - à mi-annonce, l'animation est à la moitié de sa montée, à une image près ;
    //   - à la première image qui a joué l'échantillon du départ du coup (la frappe, ou le départ du tir), elle est à son
    //     repère de coup, à une image près ; un lecteur en retard d'une image est vu ;
    //   - des images qui passent sans que l'horloge bouge ne changent pas la pose ;
    //   - un ennemi qui n'attaque pas donne un relevé vide, qui échoue.
    public class GestesDesEnnemisTests
    {
        public static readonly int[] CADENCES = { 30, 60, 144 };
        public const int FREQUENCE = 48000;
        public const int TAMPON = 512;
        // Les attaques relevées par cas, et le temps de jeu au-delà duquel un cas qui ne les a pas toutes échoue.
        public const int ATTAQUES = 3;
        public const double SECONDES_MAX = 60;
        // Le pillard de Meshy : son dossier de Modeles/, et le type d'ennemi qui le porte.
        public const string NOM_DU_PILLARD_DE_MESHY = "pillard";
        public const string TYPE_DU_PILLARD_DE_MESHY = "contact";
        public const float ECARTE_M = 0.01f;
        // L'arrondi des flottants dans les comparaisons de parts et de débords.
        public const float ARRONDI = 1e-4f;
        static readonly Vector3 AILLEURS = new Vector3(-500, 0, 500);
        // Un ennemi de mêlée se pose à cette part de sa portée de déclenchement : il frappe sans approcher.
        const float PART_DE_LA_PORTEE = 0.8f;
        const int VIE_DU_HEROS = 1000000;

        // Ce qu'une annonce a montré sur le corps, image par image.
        public sealed class Releve
        {
            public long Debut, Frappe;
            public double InstantDuDebut, InstantDeLaFrappe, Detente;
            public double DistanceAuMilieu = double.MaxValue;
            public float PartAuMilieu = -1, EcartAuMilieu = -1;
            public bool BougeAuMilieu;
            public double InstantAvant = double.NaN, InstantApres = double.NaN;
            public float PartAvant = -1, PartApres = -1, EcartApres = -1;

            public bool AFrappe => !double.IsNaN(InstantApres);

            // Une image vue à l'instant audio `instant` : la part et l'écart que les gestes y montrent.
            public void Noter(double instant, float part, float ecart, bool bouge)
            {
                if (instant < InstantDuDebut || AFrappe) return;
                if (instant < InstantDeLaFrappe)
                {
                    double milieu = (InstantDuDebut + InstantDeLaFrappe) / 2;
                    if (Math.Abs(instant - milieu) < DistanceAuMilieu)
                    {
                        DistanceAuMilieu = Math.Abs(instant - milieu);
                        PartAuMilieu = part;
                        EcartAuMilieu = ecart;
                        BougeAuMilieu = bouge;
                    }
                    InstantAvant = instant;
                    PartAvant = part;
                    return;
                }
                InstantApres = instant;
                PartApres = part;
                EcartApres = ecart;
            }
        }

        // Ce que le relevé a de faux ; vide s'il tient. `image` est la plus longue distance, en secondes du morceau, entre
        // deux images : sa durée plus un tampon. `seul` : une seule annonce à la fois, la part à mi-annonce est la sienne ;
        // sinon (le boss), une annonce plus avancée peut la porter plus haut.
        public static List<string> Fautes(IList<Releve> releves, double image, bool seul)
        {
            var fautes = new List<string>();
            if (releves.Count == 0)
            {
                fautes.Add("aucune annonce relevée : le contrôle ne prouve rien");
                return fautes;
            }
            foreach (var r in releves)
            {
                string nom = "l'annonce frappant au temps " + r.Frappe;
                double annonce = r.InstantDeLaFrappe - r.InstantDuDebut;
                double toleranceDuMilieu = image / annonce + ARRONDI;
                if (r.PartAuMilieu < 0) fautes.Add(nom + " : aucune image pendant l'annonce");
                else
                {
                    if (r.PartAuMilieu < 0.5 - toleranceDuMilieu || seul && r.PartAuMilieu > 0.5 + toleranceDuMilieu)
                        fautes.Add(nom + " : la part à mi-annonce vaut " + r.PartAuMilieu);
                    if (!(r.EcartAuMilieu > ECARTE_M)) fautes.Add(nom + " : la pose à mi-annonce ne quitte pas le repos (" + r.EcartAuMilieu + " m)");
                    if (!r.BougeAuMilieu) fautes.Add(nom + " : à mi-annonce, l'habit qu'on voit ne bouge pas");
                }
                if (!r.AFrappe)
                {
                    fautes.Add(nom + " : aucune image n'a joué l'échantillon de la frappe");
                    continue;
                }
                if (r.InstantApres - r.InstantDeLaFrappe > image + ARRONDI) fautes.Add(nom + " : la première image après la frappe vient " + (r.InstantApres - r.InstantDeLaFrappe) + " s après");
                if (r.PartApres < 1 - image / r.Detente - ARRONDI) fautes.Add(nom + " : la pose n'est pas pleine à l'image de la frappe (" + r.PartApres + ")");
                if (!(r.EcartApres > ECARTE_M)) fautes.Add(nom + " : la pose de la frappe ne quitte pas le repos");
                if (double.IsNaN(r.InstantAvant) || r.PartAvant < 1 - image / annonce - ARRONDI) fautes.Add(nom + " : l'image d'avant la frappe n'est pas à une image du plein (" + r.PartAvant + ")");
            }
            return fautes;
        }

        // Une horloge audio qui avance par tampons entiers de mixage, depuis le départ du morceau.
        sealed class SourceEnTampons : ISourceAudio, ITamponDeMixage
        {
            long mixes;
            double ecoule;
            public double Origine;
            public int Frequence => FREQUENCE;
            public int Tampon => TAMPON;
            public double TempsDsp => Origine + (double)mixes / FREQUENCE;

            public void Avancer(double secondes)
            {
                ecoule += secondes;
                long voulus = (long)Math.Floor(ecoule * FREQUENCE);
                while (mixes + TAMPON <= voulus) mixes += TAMPON;
            }
        }

        ReglagesDuHeros reglages;
        ReglagesDuTemps temps;
        ControleDuHeros heros;
        HorlogeDuMorceau horloge;
        SourceEnTampons source;
        ControleDeLEnnemi ennemi;
        GestesDeLEnnemi gestes;
        ReglagesDesCorps corps;
        readonly List<(Transform partie, Vector3 position, Quaternion rotation, Vector3 taille)> repos = new List<(Transform, Vector3, Quaternion, Vector3)>();
        readonly List<Object> aDetruire = new List<Object>();

        [TearDown]
        public void Ranger()
        {
            gestes?.Liberer();
            gestes = null;
            if (ennemi != null && ennemi.Zone != null)
            {
                // Hors du jeu, la destruction d'un composant n'appelle pas son `OnDestroy` : la zone part à la main.
                if (ennemi.Zone.MaillageDuContour != null) Object.DestroyImmediate(ennemi.Zone.MaillageDuContour);
                if (ennemi.Zone.MaillageDuRemplissage != null) Object.DestroyImmediate(ennemi.Zone.MaillageDuRemplissage);
                Object.DestroyImmediate(ennemi.Zone.gameObject);
            }
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
            repos.Clear();
        }

        // Un modèle pour le type `type` : celui du Studio s'il en a un, sinon un modèle d'essai, que l'habillage nomme
        // comme le Studio nomme le sien.
        GameObject Modele(string type)
        {
            var catalogue = Resources.Load<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.NOM_RESSOURCE);
            var duStudio = catalogue != null ? catalogue.ModeleEnnemi(type) : null;
            if (duStudio != null) return duStudio;
            var essai = GameObject.CreatePrimitive(PrimitiveType.Cube);
            essai.name = "Modèle d'essai " + type;
            essai.transform.position = AILLEURS + Vector3.down * 100;
            aDetruire.Add(essai);
            return essai;
        }

        // Note la place de repos de chaque partie de l'habit.
        public static void NoterLeRepos(HabitDuCorps habit, List<(Transform, Vector3, Quaternion, Vector3)> repos)
        {
            repos.Clear();
            foreach (var partie in habit.Parties())
                repos.Add((partie, partie.localPosition, partie.localRotation, partie.localScale));
            Assert.That(repos, Is.Not.Empty, "l'habit n'a aucune partie : le test ne prouve rien");
        }

        // Une partie de l'habit a quitté sa place de repos.
        public static bool Bouge(List<(Transform partie, Vector3 position, Quaternion rotation, Vector3 taille)> repos) =>
            repos.Any(r => Vector3.Distance(r.partie.localPosition, r.position) > ECARTE_M / 10
                || Quaternion.Angle(r.partie.localRotation, r.rotation) > ECARTE_M
                || Vector3.Distance(r.partie.localScale, r.taille) > ECARTE_M / 10);

        // L'habit est le modèle, seul, et les formes simples sont éteintes ; ou ce sont les formes simples.
        public static void VerifierLHabit(Transform racine, HabitDuCorps habit, bool modele)
        {
            var parties = habit.Parties();
            var silhouettes = Enumerable.Range(0, racine.childCount).Select(racine.GetChild).Where(t => t.name.StartsWith(HabitDuCorps.PREFIXE_SILHOUETTE)).ToList();
            Assert.That(silhouettes, Is.Not.Empty, "le corps n'a pas de formes simples : le test ne prouve rien");
            if (modele)
            {
                Assert.That(parties, Is.EqualTo(new[] { racine.Find(HabilleurStudio.NOM_MODELE) }), "l'habit n'est pas le modèle");
                Assert.That(silhouettes.All(s => !s.gameObject.activeSelf), Is.True, "une forme simple reste allumée sous le modèle");
            }
            else Assert.That(parties, Is.EquivalentTo(silhouettes), "l'habit n'est pas fait des formes simples");
        }

        // L'ennemi du type `type`, fabriqué par le catalogue livré face au héros, à `distance` de lui (à portée de frappe si
        // négative), éveillé si `eveiller`, habillé d'un modèle si `modele` ; ses gestes lisent les réglages livrés. Avec
        // `dossierDuCorps`, il porte le corps de ce dossier de Modeles/, lu comme le build le lit, au lieu du corps livré de
        // son type : rien ne s'enregistre.
        void Monter(string type, bool modele, float distance = -1, bool eveiller = true, bool squelette = false, string dossierDuCorps = null)
        {
            reglages = HerosTests.ReglageLivre();
            reglages.pointsDeVie = VIE_DU_HEROS;
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            aDetruire.Add(reglages);
            aDetruire.Add(temps);

            var morceau = new GameObject("Morceau des gestes", typeof(AudioSource));
            aDetruire.Add(morceau);
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            source = new SourceEnTampons { Origine = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            source.Origine = horloge.Depart;

            var objet = new GameObject("Héros des gestes des ennemis");
            aDetruire.Add(objet);
            heros = objet.AddComponent<ControleDuHeros>();
            heros.reglages = reglages;
            heros.horloge = horloge;
            heros.Placer(AILLEURS + Vector3.up);

            var catalogue = TroisEnnemisTests.CatalogueLivre();
            var r = catalogue.Trouver(type);
            float d = distance >= 0 ? distance : r.porteeDeDeclenchement * PART_DE_LA_PORTEE;
            ennemi = catalogue.Fabriquer(type, AILLEURS + Vector3.right * d, heros, horloge, Vector3.left);
            aDetruire.Add(ennemi.gameObject);
            if (eveiller) ennemi.Automate.Eveiller();
            if (modele) Assert.That(HabilleurStudio.HabillerEnnemi(ennemi, Modele(type)), Is.Not.Null);
            Physics.SyncTransforms();

            gestes = ennemi.GetComponent<GestesDeLEnnemi>();
            Assert.That(gestes, Is.Not.Null, "le catalogue ne pose pas les gestes de l'ennemi");
            corps = PosesDuCorpsTests.CorpsLivres();
            gestes.reglages = corps;
            if (dossierDuCorps != null)
            {
                var lu = CorpsDesEnnemisAuBuild.Lire(type, dossierDuCorps);
                Assert.That(lu.Fautes(), Is.Empty, "le corps « " + dossierDuCorps + " » ne joue pas :\n" + string.Join("\n", lu.Fautes()));
                var porte = ScriptableObject.CreateInstance<CorpsDesEnnemis>();
                porte.types = new List<CorpsDesEnnemis.CorpsDUnType> { lu };
                aDetruire.Add(porte);
                gestes.corps = porte;
            }
            if (squelette)
            {
                Assert.That(gestes.MeneUnSquelette, Is.True, type + " ne mène pas son corps à squelette : le test ne prouve rien");
                gestes.Actualiser(0);
                Assert.That(gestes.CorpsPose, Is.Not.Null, type + " n'a pas posé son corps");
                Assert.That(gestes.Animation, Is.Not.Null, type + " n'a pas d'animation");
                return;
            }
            // L'habit seul : sans corps à squelette, il prend ses poses.
            gestes.corps = null;
            Assert.That(gestes.MeneUnSquelette, Is.False);
            gestes.Actualiser(0);
            VerifierLHabit(ennemi.transform, gestes.Habit, modele);
            NoterLeRepos(gestes.Habit, repos);
        }

        double Instant => horloge.Horloge.Instant(horloge.EchantillonsJoues);

        // Une image de `dt` secondes : l'horloge avance de ses tampons, l'ennemi joue, puis ses gestes posent l'habit, qui ne
        // déborde jamais au-delà du plafond et ne déplace pas le corps.
        void Image(float dt)
        {
            source.Avancer(dt);
            ennemi.Avancer(dt);
            var position = ennemi.transform.position;
            var rotation = ennemi.transform.rotation;
            gestes.Actualiser(dt);
            Assert.That(Vector3.Distance(ennemi.transform.position, position), Is.LessThan(ARRONDI), "la pose déplace le corps de l'ennemi");
            Assert.That(Quaternion.Angle(ennemi.transform.rotation, rotation), Is.LessThan(ARRONDI), "la pose tourne le corps de l'ennemi");
            Assert.That(gestes.Debord, Is.LessThanOrEqualTo(corps.debordMaximal + ARRONDI), "l'habit de l'ennemi déborde au-delà du plafond");
        }

        // Joue l'ennemi à `cadence` images par seconde jusqu'à `attaques` annonces frappées, ou pendant `secondes` au plus ;
        // rend le relevé de chaque annonce.
        List<Releve> Jouer(int cadence, int attaques, double secondes)
        {
            float dt = 1f / cadence;
            var releves = new List<Releve>();
            Assert.That(corps.Trouver(ennemi.reglages.type, out var g), Is.True);
            for (double joue = 0; joue < secondes && releves.Count(x => x.AFrappe) < attaques; joue += dt)
            {
                Image(dt);
                var automate = ennemi.Automate;
                if (automate.Etat == EtatDeLEnnemi.Annonce || automate.Etat == EtatDeLEnnemi.Recuperation)
                {
                    var a = automate.Attaque;
                    if (!releves.Any(x => x.Frappe == a.Frappe))
                        releves.Add(new Releve
                        {
                            Debut = a.Debut,
                            Frappe = a.Frappe,
                            InstantDuDebut = a.InstantDuDebut,
                            InstantDeLaFrappe = a.InstantDeLaFrappe,
                            Detente = PoseDuCorps.DureeDesTemps(horloge.Horloge.Carte, a.Frappe, g.tempsDeDetente),
                        });
                }
                bool bouge = Bouge(repos);
                foreach (var r in releves) r.Noter(Instant, gestes.Part, gestes.Ecart, bouge);
            }
            return releves;
        }

        public static double DureeDUneImage(int cadence) => 1.0 / cadence + (double)TAMPON / FREQUENCE;

        static IEnumerable<TestCaseData> ChaqueTypeAChaqueCadence()
        {
            foreach (var type in TroisEnnemisTests.TYPES)
                foreach (var cadence in CADENCES)
                    foreach (var modele in new[] { false, true })
                        yield return new TestCaseData(type, cadence, modele);
        }

        [TestCaseSource(nameof(ChaqueTypeAChaqueCadence))]
        public void LaPoseDeLAnnonceEstPleineALaFrappe(string type, int cadence, bool modele)
        {
            Monter(type, modele);
            var releves = Jouer(cadence, ATTAQUES, SECONDES_MAX);
            Assert.That(releves.Count(r => r.AFrappe), Is.GreaterThanOrEqualTo(ATTAQUES), type + " n'a pas frappé " + ATTAQUES + " fois");
            var fautes = Fautes(releves.Where(r => r.AFrappe).ToList(), DureeDUneImage(cadence), true);
            Assert.That(fautes, Is.Empty, type + " à " + cadence + " images par seconde :\n" + string.Join("\n", fautes));
        }

        [Test]
        public void UnEnnemiQuiNAttaquePasDonneUnReleveVideQuiEchoue()
        {
            // Loin du héros et jamais éveillé, le contact attend à sa place : aucune annonce.
            Monter("contact", false, 30, false);
            var releves = Jouer(CADENCES[0], ATTAQUES, 3);
            Assert.That(releves, Is.Empty, "l'ennemi qui attend a annoncé une attaque");
            Assert.That(Fautes(releves, DureeDUneImage(CADENCES[0]), true), Has.Some.Contains("aucune annonce"));
        }

        [Test]
        public void UnRelevePleinTropTardEstVu()
        {
            // Une annonce dont la pose ne serait pleine qu'une image après la frappe : le contrôle la voit.
            var r = new Releve { Frappe = 4, InstantDuDebut = 1, InstantDeLaFrappe = 2, Detente = 0.25 };
            r.Noter(1.5, 0.5f, 1, true);
            r.Noter(1.99, 0.99f, 1, true);
            r.Noter(2.0, 0.5f, 1, true);
            Assert.That(Fautes(new[] { r }, DureeDUneImage(CADENCES[1]), true), Has.Some.Contains("pas pleine à l'image de la frappe"));
        }

        [Test]
        public void LEnnemiEtourdiVacilleSansDeborder([ValueSource(typeof(TroisEnnemisTests), nameof(TroisEnnemisTests.TYPES))] string type, [Values(false, true)] bool modele)
        {
            Monter(type, modele, 20, false);
            Image(1f / CADENCES[1]);
            ennemi.Automate.Etourdir(horloge.Horloge, horloge.EchantillonsJoues);
            Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Etourdi), "l'ennemi n'est pas étourdi : le test ne prouve rien");
            float ecart = 0;
            bool bouge = false;
            while (ennemi.Automate.Etat == EtatDeLEnnemi.Etourdi)
            {
                Image(1f / CADENCES[1]);
                ecart = Mathf.Max(ecart, gestes.Ecart);
                bouge |= Bouge(repos);
                Assert.That(Instant, Is.LessThan(SECONDES_MAX), "l'étourdissement ne finit jamais");
            }
            Assert.That(ecart, Is.GreaterThan(ECARTE_M), type + " étourdi ne vacille pas");
            Assert.That(bouge, Is.True, type + " étourdi : l'habit qu'on voit ne bouge pas");
        }

        // ---- Sur le corps à squelette ----

        // Les types qui mènent un corps à squelette : ceux que nomment les réglages des modèles livrés.
        public static string[] TypesASquelette() =>
            BancDuHeros.ModelesLivres().ennemis.Where(e => e != null && !string.IsNullOrWhiteSpace(e.type)).Select(e => e.type).ToArray();

        // Ce qu'une annonce a montré sur le squelette : l'instant de l'animation `annonce` à l'image la plus proche du milieu
        // de sa montée, à la dernière image avant le départ du coup et à la première qui l'a joué. Sa montée va de son départ
        // (`Depart`, le « depuis » du calage, 0 sans lui) à son repère.
        public sealed class ReleveDuSquelette
        {
            public long Frappe;
            public double InstantDuDebut, InstantDuDepart, Depart, Repere, Duree, Detente;
            public double DistanceAuMilieu = double.MaxValue, InstantAuMilieu = double.NaN, AnimationAuMilieu = double.NaN;
            public double AnimationAvant = double.NaN;
            public double InstantApres = double.NaN, AnimationApres = double.NaN;
            public string GesteApres;

            public bool APartir => !double.IsNaN(InstantApres);

            // Une image vue à l'instant audio `instant` : le geste et l'instant de l'animation que le lecteur pose.
            public void Noter(double instant, string geste, double animation)
            {
                if (instant < InstantDuDebut || APartir) return;
                if (instant < InstantDuDepart)
                {
                    double milieu = (InstantDuDebut + InstantDuDepart) / 2;
                    if (Math.Abs(instant - milieu) < DistanceAuMilieu)
                    {
                        DistanceAuMilieu = Math.Abs(instant - milieu);
                        InstantAuMilieu = instant;
                        AnimationAuMilieu = geste == AnimationDeLEnnemi.ANNONCE ? animation : double.NaN;
                    }
                    AnimationAvant = geste == AnimationDeLEnnemi.ANNONCE ? animation : double.NaN;
                    return;
                }
                InstantApres = instant;
                AnimationApres = animation;
                GesteApres = geste;
            }

            // Ce que l'animation avance en `image` secondes du morceau : pendant la montée, et pendant la détente.
            public double UneImageDeMontee(double image) => image * (Repere - Depart) / Math.Max(InstantDuDepart - InstantDuDebut, 1e-9);
            // Le milieu de la montée, de son départ à son repère.
            public double MilieuDeLaMontee => Depart + (Repere - Depart) / 2;
            public double UneImageDeDetente(double image) => Detente > 0 ? image * (Duree - Repere) / Detente : Duree - Repere;
        }

        // Ce que le relevé du squelette a de faux ; vide s'il tient. `image` est la plus longue distance, en secondes du
        // morceau, entre deux images : sa durée plus un tampon.
        public static List<string> FautesDuSquelette(IList<ReleveDuSquelette> releves, double image)
        {
            var fautes = new List<string>();
            if (releves == null || releves.Count == 0)
            {
                fautes.Add("aucune annonce relevée : le contrôle ne prouve rien");
                return fautes;
            }
            foreach (var r in releves)
            {
                string nom = "l'annonce frappant au temps " + r.Frappe;
                if (!(r.Repere > 0)) fautes.Add(nom + " : le calage n'a pas de repère de coup");
                if (double.IsNaN(r.AnimationAuMilieu)) fautes.Add(nom + " : à mi-annonce, le corps ne joue pas l'annonce");
                else
                {
                    double attendu = r.Depart + (r.Repere - r.Depart) * (r.InstantAuMilieu - r.InstantDuDebut) / (r.InstantDuDepart - r.InstantDuDebut);
                    if (Math.Abs(r.AnimationAuMilieu - attendu) > r.UneImageDeMontee(image) + ARRONDI || Math.Abs(r.AnimationAuMilieu - r.MilieuDeLaMontee) > r.UneImageDeMontee(image) + ARRONDI)
                        fautes.Add(nom + " : à mi-annonce, l'animation est à " + r.AnimationAuMilieu + " s, la moitié de sa montée est à " + r.MilieuDeLaMontee + " s");
                }
                if (!r.APartir)
                {
                    fautes.Add(nom + " : aucune image n'a joué l'échantillon du départ du coup");
                    continue;
                }
                if (r.InstantApres - r.InstantDuDepart > image + ARRONDI) fautes.Add(nom + " : la première image après le départ vient " + (r.InstantApres - r.InstantDuDepart) + " s après");
                if (r.GesteApres != AnimationDeLEnnemi.ANNONCE) fautes.Add(nom + " : au départ du coup, le corps joue « " + r.GesteApres + " »");
                else if (r.AnimationApres < r.Repere - ARRONDI || r.AnimationApres > r.Repere + r.UneImageDeDetente(image) + ARRONDI)
                    fautes.Add(nom + " : à la première image du départ, l'animation est à " + r.AnimationApres + " s, son repère de coup est à " + r.Repere + " s");
            }
            return fautes;
        }

        // Joue l'ennemi sur son squelette à `cadence` images par seconde jusqu'à `attaques` départs, ou pendant `secondes` au
        // plus ; rend le relevé de chaque annonce. Une image où l'horloge n'a pas bougé ne change ni le geste, ni l'instant
        // de l'animation, ni la pose.
        List<ReleveDuSquelette> JouerLeSquelette(int cadence, int attaques, double secondes)
        {
            float dt = 1f / cadence;
            var releves = new List<ReleveDuSquelette>();
            Assert.That(corps.Trouver(ennemi.reglages.type, out var g), Is.True);
            var duType = gestes.CorpsDuType;
            Assert.That(duType, Is.Not.Null);
            double duree = duType.Animation(AnimationDeLEnnemi.ANNONCE).length;
            double dernierInstant = double.NaN;
            string dernierGeste = null;
            double derniereAnimation = double.NaN;
            Quaternion[] dernierePose = null;
            var dernierEtat = ennemi.Automate.Etat;
            for (double joue = 0; joue < secondes && releves.Count(x => x.APartir) < attaques; joue += dt)
            {
                Image(dt);
                var pose = SautDePose.LirePose(gestes.Animateur);
                var animation = gestes.Animation;
                // La marche suit la distance parcourue, et un changement d'état (décidé sur les secondes de jeu) change le
                // geste à l'image où il arrive : hors d'eux, l'horloge seule fait avancer la pose.
                bool memeEtat = ennemi.Automate.Etat == dernierEtat;
                dernierEtat = ennemi.Automate.Etat;
                if (Instant == dernierInstant && memeEtat)
                {
                    Assert.That(animation.Geste, Is.EqualTo(dernierGeste), "une image sans que l'horloge bouge ni que l'état change change le geste");
                    if (animation.Geste != AnimationDeLEnnemi.MARCHE)
                    {
                        Assert.That(animation.Instant, Is.EqualTo(derniereAnimation), "une image sans que l'horloge bouge change l'instant de l'animation");
                        Assert.That(SautDePose.Ecart(pose, dernierePose), Is.LessThan(ARRONDI), "une image sans que l'horloge bouge change la pose");
                    }
                }
                dernierInstant = Instant;
                dernierGeste = animation.Geste;
                derniereAnimation = animation.Instant;
                dernierePose = pose;
                var automate = ennemi.Automate;
                if (automate.Etat == EtatDeLEnnemi.Annonce || automate.Etat == EtatDeLEnnemi.Recuperation)
                {
                    var a = automate.Attaque;
                    if (!releves.Any(x => x.Frappe == a.Frappe))
                        releves.Add(new ReleveDuSquelette
                        {
                            Frappe = a.Frappe,
                            InstantDuDebut = a.InstantDuDebut,
                            InstantDuDepart = a.InstantDuDepart,
                            Depart = animation.DepartDeLAnnonce,
                            Repere = animation.RepereDeLAnnonce,
                            Duree = duree,
                            Detente = PoseDuCorps.DureeDesTemps(horloge.Horloge.Carte, a.Frappe, g.tempsDeDetente),
                        });
                }
                foreach (var r in releves) r.Noter(Instant, animation.Geste, animation.Instant);
            }
            return releves;
        }

        static IEnumerable<TestCaseData> ChaqueTypeASqueletteAChaqueCadence()
        {
            foreach (var type in TypesASquelette())
                foreach (var cadence in CADENCES)
                    yield return new TestCaseData(type, cadence).SetName("Squelette_" + type + "_a_" + cadence + "ips");
        }

        // La montée de l'annonce part de son « depuis » : l'animation y reste jusqu'au début de l'annonce, va en ligne droite
        // jusqu'au repère, qu'elle atteint à l'échantillon du départ du coup, puis joue sa détente. Sans départ, elle part du
        // début de l'animation, comme avant ; un départ hors de 0 à repère est borné.
        [Test]
        public void LAnnonceMonteDeSonDepartASonRepere()
        {
            const double tempo = 120, depuis = 0.9, repere = 1.517, duree = 1.833, detente = 0.5;
            var horloge = new Larsen.Coeur.Horloge(Larsen.Coeur.CarteDesTemps.ATempoConstant(tempo, 0), FREQUENCE);
            Assert.That(AttaqueDeLEnnemi.Poser(horloge, 4, 5, 0, 0, FormeDeLaZone.Disque, Vector2.zero, Vector2.up, 1, 0, 0, out var a), Is.True);
            Assert.That(a.InstantDuDepart - a.InstantDuDebut, Is.EqualTo(60 / tempo).Within(1e-9), "l'annonce d'essai ne dure pas un temps");
            double milieu = (a.InstantDuDebut + a.InstantDuDepart) / 2;

            Assert.That(AnimationDeLEnnemi.InstantDeLAnnonce(a, a.InstantDuDebut - 0.2, depuis, repere, duree, detente), Is.EqualTo(depuis).Within(1e-9), "avant le début de l'annonce, le corps ne tient pas son départ");
            Assert.That(AnimationDeLEnnemi.InstantDeLAnnonce(a, a.InstantDuDebut, depuis, repere, duree, detente), Is.EqualTo(depuis).Within(1e-9), "au début de l'annonce, le corps n'est pas à son départ");
            Assert.That(AnimationDeLEnnemi.InstantDeLAnnonce(a, milieu, depuis, repere, duree, detente), Is.EqualTo((depuis + repere) / 2).Within(1e-9), "à mi-annonce, l'animation n'est pas à mi-chemin du départ au repère");
            Assert.That(AnimationDeLEnnemi.InstantDeLAnnonce(a, a.InstantDuDepart, depuis, repere, duree, detente), Is.EqualTo(repere).Within(1e-9), "au départ du coup, l'animation n'est pas à son repère");
            Assert.That(AnimationDeLEnnemi.InstantDeLAnnonce(a, a.InstantDuDepart + detente, depuis, repere, duree, detente), Is.EqualTo(duree).Within(1e-9), "après la détente, l'animation n'est pas à sa fin");

            // Sans départ, la montée part du début de l'animation : la mi-annonce est à la moitié du repère.
            Assert.That(AnimationDeLEnnemi.InstantDeLAnnonce(a, milieu, repere, duree, detente), Is.EqualTo(repere / 2).Within(1e-9));
            Assert.That(AnimationDeLEnnemi.InstantDeLAnnonce(a, milieu, 0, repere, duree, detente), Is.EqualTo(repere / 2).Within(1e-9));
            // Le départ lu ne change rien d'autre : à mi-annonce, il fait toute la différence, et c'est vu.
            Assert.That(AnimationDeLEnnemi.InstantDeLAnnonce(a, milieu, depuis, repere, duree, detente), Is.Not.EqualTo(repere / 2).Within(1e-3));
            // Un départ après le repère est borné au repère : l'animation n'y recule pas.
            Assert.That(AnimationDeLEnnemi.InstantDeLAnnonce(a, milieu, repere + 0.2, repere, duree, detente), Is.EqualTo(repere).Within(1e-9));
        }

        // Le départ de l'annonce se lit dans le calage du corps : son « depuis », ou 0 sans lui.
        [Test]
        public void LeDepartDeLAnnonceSeLitDansLeCalage()
        {
            var modeles = BancDuHeros.ModelesLivres();
            var durees = new Dictionary<string, float> { { AnimationDeLEnnemi.ANNONCE, 1.833f } };
            var avec = new AnimationDeLEnnemi(modeles, CalageDesGestes.LireLeCalage("annonce : une fois ; coup 1,517 ; depuis 0,9"), durees, 1);
            Assert.That(avec.DepartDeLAnnonce, Is.EqualTo(0.9).Within(1e-6));
            Assert.That(avec.RepereDeLAnnonce, Is.EqualTo(1.517).Within(1e-6));
            var sans = new AnimationDeLEnnemi(modeles, CalageDesGestes.LireLeCalage("annonce : une fois ; coup 1,517"), durees, 1);
            Assert.That(sans.DepartDeLAnnonce, Is.EqualTo(0));
        }

        // Le pillard de Meshy (`Modeles/pillard`), le corps livré du type contact, en jeu dans l'automate : son annonce monte de
        // son « depuis » à son repère de coup, qu'elle atteint à la première image qui a joué le départ du coup, à une image
        // près, à chaque cadence. Relevée comme si elle partait du début de l'animation, la même annonce est vue fausse à
        // mi-annonce : le départ est bien joué.
        [Test]
        public void LAnnonceDuPillardDeMeshyEstASonRepereAuDepartDuCoup([ValueSource(nameof(CADENCES))] int cadence)
        {
            Monter(TYPE_DU_PILLARD_DE_MESHY, false, squelette: true);
            Assert.That(gestes.CorpsDuType.nom, Is.EqualTo(NOM_DU_PILLARD_DE_MESHY), "le contact ne porte pas le pillard de Meshy : le test ne prouve rien");
            Assert.That(gestes.Animation.DepartDeLAnnonce, Is.GreaterThan(0), "le calage du pillard ne dit pas d'où part son annonce");
            var lame = ArmeTenue.PieceDe(ArmeTenue.MainDroite(gestes.CorpsPose));
            Assert.That(lame, Is.Not.Null, "le corps posé du pillard ne tient pas la lame de son type dans sa main droite");
            Assert.That(lame.GetComponentsInChildren<Renderer>().Any(r => r.enabled), Is.True, "la lame du pillard ne se voit pas");
            var releves = JouerLeSquelette(cadence, ATTAQUES, SECONDES_MAX);
            var partis = releves.Where(r => r.APartir).ToList();
            Assert.That(partis.Count, Is.GreaterThanOrEqualTo(ATTAQUES), "le pillard n'a pas frappé " + ATTAQUES + " fois");
            var fautes = FautesDuSquelette(partis, DureeDUneImage(cadence));
            Assert.That(fautes, Is.Empty, "le pillard à " + cadence + " images par seconde :\n" + string.Join("\n", fautes));
            foreach (var r in partis)
                TestContext.Out.WriteLine("frappe au temps " + r.Frappe + " : à mi-annonce " + r.AnimationAuMilieu + " s, au départ " + r.AnimationApres + " s, de " + r.Depart + " s à " + r.Repere + " s");

            foreach (var r in partis)
            {
                var sansDepart = new ReleveDuSquelette
                {
                    Frappe = r.Frappe, InstantDuDebut = r.InstantDuDebut, InstantDuDepart = r.InstantDuDepart, Depart = 0, Repere = r.Repere, Duree = r.Duree, Detente = r.Detente,
                    InstantAuMilieu = r.InstantAuMilieu, AnimationAuMilieu = r.AnimationAuMilieu, DistanceAuMilieu = r.DistanceAuMilieu,
                    InstantApres = r.InstantApres, AnimationApres = r.AnimationApres, GesteApres = r.GesteApres,
                };
                Assert.That(FautesDuSquelette(new[] { sansDepart }, DureeDUneImage(cadence)), Has.Some.Contains("à mi-annonce"),
                    "relevée sans son départ, l'annonce du pillard n'est pas vue fausse : le départ ne se voit pas");
            }
        }

        // À 30, 60 et 144 images par seconde, le coup reçu du pillard de Meshy, touché en approche, pèse puis retombe à 0 au
        // plus tard `dureeDuCoupRecuDUnEnnemi` secondes du morceau après le coup, à une image près ; son clip entier ne
        // tiendrait pas dans cette durée sous `vitesseMaximaleDUnGeste`.
        [Test]
        public void LeCoupRecuDuPillardDeMeshyFinitASaDuree([ValueSource(nameof(CADENCES))] int cadence)
        {
            float image = 1f / cadence;
            using (var banc = new BancDeLEnnemi(TYPE_DU_PILLARD_DE_MESHY, false))
            {
                Assert.That(banc.corps.nom, Is.EqualTo(NOM_DU_PILLARD_DE_MESHY), "le contact ne porte pas le pillard de Meshy : le test ne prouve rien");
                float duree = banc.modeles.dureeDuCoupRecuDUnEnnemi;
                Assert.That(banc.corps.Durees()[AnimationDeLEnnemi.COUP_RECU] / duree, Is.GreaterThan(banc.modeles.vitesseMaximaleDUnGeste),
                    "le clip entier du coup reçu tient sous le plafond : l'essai ne prouve rien");
                for (int i = 0; i < cadence / 2; i++) banc.Image(image);
                Assert.That(banc.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "le pillard n'est pas en approche");
                double coup = banc.Instant;
                banc.Automate.Encaisser(0.01f, banc.horloge, banc.Echantillons, ForceDuCoup.Coup, Vector2.down);
                Assert.That(banc.Automate.PointsDeVie, Is.GreaterThan(0), "le pillard tombe au coup : son coup reçu ne joue pas");
                double fin = -1;
                bool pese = false;
                for (int i = 0; i < 3 * cadence && fin < 0; i++)
                {
                    banc.Image(image);
                    if (banc.Animation.PoidsDuCoupRecu > 0) pese = true;
                    else if (pese) fin = banc.Instant - coup;
                }
                Assert.That(pese, Is.True, "le coup reçu n'a jamais de poids : le test ne prouve rien");
                Assert.That(fin, Is.GreaterThan(0), "le coup reçu ne retombe jamais");
                Assert.That(fin, Is.LessThanOrEqualTo(duree + image + 1e-6), "le coup reçu pèse encore " + fin + " s après le coup, au-delà de " + duree + " s");
            }
        }

        // Un pillard de Meshy frappé pendant la montée de son annonce, moins de `dureeDuCoupRecuDUnEnnemi` avant le départ de
        // son coup : son coup reçu se voit sur son corps, puis, à la première image qui a joué l'échantillon du départ (son
        // disque plein), il ne pèse plus, et le corps a la pose exacte d'un pillard témoin que rien n'a touché, l'annonce à
        // son repère de coup à une image près, là où le contrôle des modèles juge son arme devant le corps. Sa durée seule
        // le laisserait encore peser : c'est le départ du coup qui le finit.
        [Test]
        public void LePillardFrappePendantSonAnnonceMontreSonCoupAuDepart([ValueSource(nameof(CADENCES))] int cadence)
        {
            float image = 1f / cadence;
            using (var touche = new BancDeLEnnemi(TYPE_DU_PILLARD_DE_MESHY, true))
            using (var temoin = new BancDeLEnnemi(TYPE_DU_PILLARD_DE_MESHY, true))
            {
                Assert.That(touche.corps.nom, Is.EqualTo(NOM_DU_PILLARD_DE_MESHY), "le contact ne porte pas le pillard de Meshy : le test ne prouve rien");
                float duree = touche.modeles.dureeDuCoupRecuDUnEnnemi;
                foreach (var b in new[] { touche, temoin }) b.AmenerLeHeros();
                for (int i = 0; i < SECONDES_MAX * cadence && touche.Automate.Etat != EtatDeLEnnemi.Annonce; i++)
                {
                    touche.Image(image);
                    temoin.Image(image);
                }
                Assert.That(touche.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "le pillard n'annonce jamais son coup");
                Assert.That(temoin.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "le témoin n'annonce pas le même coup");
                var attaque = touche.Automate.Attaque;
                Assert.That(temoin.Automate.Attaque.Frappe, Is.EqualTo(attaque.Frappe), "le témoin n'annonce pas le même coup");
                double depart = attaque.InstantDuDepart;
                double visee = depart - duree / 2;
                Assert.That(visee, Is.GreaterThan(touche.Instant), "la montée est trop courte pour y frapper le pillard : l'essai ne prouve rien");
                while (touche.Instant + image < visee)
                {
                    touche.Image(image);
                    temoin.Image(image);
                }
                touche.Automate.Encaisser(0.01f, touche.horloge, touche.Echantillons, ForceDuCoup.Coup, Vector2.down);
                Assert.That(touche.Automate.PointsDeVie, Is.GreaterThan(0), "le pillard tombe au coup : son coup reçu ne joue pas");
                double coup = touche.Instant;
                // Sans la fin au départ, son poids au départ serait celui de sa descente, `duree - (depart - coup)` sur le fondu
                // vers une boucle : au-dessus de 0.
                Assert.That(depart - coup, Is.LessThan(duree - image),
                    "sa durée seule finirait le coup reçu avant le départ : l'essai ne prouve rien");

                bool vu = false;
                for (int i = 0; i < 3 * cadence && touche.Instant < depart; i++)
                {
                    touche.Image(image);
                    temoin.Image(image);
                    Assert.That(touche.Automate.Etat, Is.EqualTo(temoin.Automate.Etat), "le coup reçu change l'état de l'automate");
                    if (touche.Instant < depart && touche.Animation.PoidsDuCoupRecu > 0 && SautDePose.Ecart(touche.Pose(), temoin.Pose()) > 1f) vu = true;
                }
                Assert.That(vu, Is.True, "le coup reçu ne se voit jamais sur le corps avant le départ : le test ne prouve rien");
                Assert.That(touche.Instant, Is.GreaterThanOrEqualTo(depart), "l'échantillon du départ n'est pas joué");
                Assert.That(touche.Animation.PoidsDuCoupRecu, Is.EqualTo(0), "le coup reçu pèse encore au départ du coup : la lame levée ne se lit pas");
                Assert.That(touche.Animation.Geste, Is.EqualTo(AnimationDeLEnnemi.ANNONCE));
                float ecart = SautDePose.Ecart(touche.Pose(), temoin.Pose());
                Assert.That(ecart, Is.LessThan(0.01f), "au départ du coup, le pillard frappé n'a pas la pose du témoin : un os s'en écarte de " + ecart + "°");
                double repere = touche.Animation.RepereDeLAnnonce;
                double detente = PoseDuCorps.DureeDesTemps(touche.horloge.Carte, attaque.Frappe, touche.tempsDeDetente);
                double uneImageApres = AnimationDeLEnnemi.InstantDeLAnnonce(attaque, depart + image, touche.Animation.DepartDeLAnnonce, repere,
                    touche.corps.Durees()[AnimationDeLEnnemi.ANNONCE], detente);
                Assert.That(touche.Animation.Instant, Is.GreaterThanOrEqualTo(repere - 1e-6).And.LessThanOrEqualTo(uneImageApres + 1e-6),
                    "au départ du coup, l'annonce n'est pas à son repère à une image près");
            }
        }

        // Chaque type à squelette, monté par le catalogue livré, pose sur son corps l'éclaircissement que les réglages des
        // modèles donnent à son type, sur les rendus de son corps. Le pillard de Meshy, porté par le type contact avec des
        // réglages dont la part du contact est forcée au plafond, éclaircit chaque rendu de son corps de cette part et de ce
        // ton, et jamais la lame que sa main droite tient ; frappé, il porte l'éclair par-dessus, et l'éclair éteint lui laisse
        // son éclaircissement.
        [Test]
        public void LeCorpsPoseRecoitLEclaircissementDeSonType()
        {
            foreach (var type in TypesASquelette())
            {
                Monter(type, false, squelette: true);
                var duType = gestes.modeles.DuType(type);
                Assert.That(duType, Is.Not.Null, "les réglages des modèles ne disent rien de « " + type + " »");
                var e = gestes.CorpsPose.GetComponent<EclaircissementDuCorps>();
                Assert.That(e, Is.Not.Null, "le corps posé de « " + type + " » n'a pas d'éclaircissement");
                Assert.That(e.part, Is.EqualTo(duType.partDEclaircissement), type);
                Assert.That(e.ton, Is.EqualTo(duType.tonDEclaircissement), type);
                Assert.That(e.rendus, Is.Not.Empty, "l'éclaircissement de « " + type + " » n'a aucun rendu");
                Assert.That(e.rendus.All(r => r.transform.IsChildOf(gestes.CorpsPose.transform)), Is.True, type);
                aDetruire.Remove(ennemi.gameObject);
                gestes.Liberer();
                Object.DestroyImmediate(ennemi.gameObject);
            }

            Monter(TYPE_DU_PILLARD_DE_MESHY, false, squelette: true);
            var copie = Object.Instantiate(gestes.modeles);
            aDetruire.Add(copie);
            var contact = copie.DuType(TYPE_DU_PILLARD_DE_MESHY);
            contact.partDEclaircissement = copie.partMaximaleDEclaircissement;
            Assert.That(copie.Fautes(), Is.Empty, string.Join("\n", copie.Fautes()));
            gestes.modeles = copie;
            gestes.Liberer();
            gestes.Actualiser(0);
            Assert.That(gestes.MeneUnSquelette, Is.True, "le pillard ne mène plus son squelette avec la part au plafond");

            var lame = ArmeTenue.PieceDe(ArmeTenue.MainDroite(gestes.CorpsPose));
            Assert.That(lame, Is.Not.Null, "le pillard ne tient pas sa lame : l'essai ne prouve rien");
            var rendusDeLaLame = lame.GetComponentsInChildren<Renderer>(true);
            Assert.That(rendusDeLaLame, Is.Not.Empty, "la lame n'a pas de rendu : l'essai ne prouve rien");
            var rendusDuCorps = gestes.CorpsPose.GetComponentsInChildren<Renderer>(true).Except(rendusDeLaLame).ToList();
            Assert.That(rendusDuCorps, Is.Not.Empty);
            foreach (var rendu in rendusDuCorps)
                Assert.That(EclairDuCoup.LireLEclaircissement(rendu, null, out _), Is.EqualTo(contact.partDEclaircissement).Within(1e-6), "le rendu « " + rendu.name + " » du pillard n'est pas éclairci à sa part");
            foreach (var rendu in rendusDeLaLame)
                Assert.That(EclairDuCoup.LireLEclaircissement(rendu, null, out _), Is.Zero, "la lame « " + rendu.name + " » est éclaircie");

            ennemi.Encaisser(reglages, 0.01f);
            Assert.That(ennemi.Eclaire, Is.True, "le pillard frappé ne s'éclaire pas : l'essai ne prouve rien");
            foreach (var rendu in rendusDuCorps)
            {
                Assert.That(EclairDuCoup.Porte(rendu), Is.True, "le rendu « " + rendu.name + " » frappé ne porte pas l'éclair");
                Assert.That(EclairDuCoup.LireLEclaircissement(rendu, null, out _), Is.EqualTo(contact.partDEclaircissement).Within(1e-6), "l'éclair efface l'éclaircissement de « " + rendu.name + " »");
            }
            ennemi.Avancer(ennemi.reglages.dureeDeLEclair + 0.01f);
            Assert.That(ennemi.Eclaire, Is.False, "l'éclair du pillard ne s'éteint pas : l'essai ne prouve rien");
            foreach (var rendu in rendusDuCorps)
            {
                Assert.That(EclairDuCoup.Porte(rendu), Is.False, "l'éclair reste sur « " + rendu.name + " »");
                Assert.That(EclairDuCoup.LireLEclaircissement(rendu, null, out _), Is.EqualTo(contact.partDEclaircissement).Within(1e-6), "l'éclair éteint emporte l'éclaircissement de « " + rendu.name + " »");
            }
            foreach (var rendu in rendusDeLaLame)
                Assert.That(rendu.HasPropertyBlock(), Is.False, "l'éclair éteint, la lame « " + rendu.name + " » garde un bloc");
        }

        // Ce que la main droite d'un corps porte n'est jamais éclairci : une arme que le modèle accrocherait déjà à l'os de sa
        // main (forgée ici, un cube sous la main du pillard de Meshy) est écartée des rendus du corps, qui gardent tout le
        // reste ; un corps sans main droite les garde tous.
        [Test]
        public void CeQueLaMainDroiteTientNEstPasEclairci()
        {
            var modele = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(ImportDesModeles.DOSSIER + "/" + NOM_DU_PILLARD_DE_MESHY + "/" + NOM_DU_PILLARD_DE_MESHY + ".fbx");
            Assert.That(modele, Is.Not.Null, "le pillard de Meshy ne se charge pas");
            var corps = Object.Instantiate(modele);
            aDetruire.Add(corps);
            var main = ArmeTenue.MainDroite(corps);
            Assert.That(main, Is.Not.Null, "le pillard n'a pas de main droite : l'essai ne prouve rien");
            var arme = GameObject.CreatePrimitive(PrimitiveType.Cube);
            arme.transform.SetParent(main, false);
            var renduDeLArme = arme.GetComponent<Renderer>();
            Assert.That(corps.GetComponentsInChildren<Renderer>(true), Has.Member(renduDeLArme), "l'arme forgée n'est pas un rendu du corps : l'essai ne prouve rien");

            var rendus = EclaircissementDuCorps.RendusDuCorps(corps);
            Assert.That(rendus, Has.No.Member(renduDeLArme), "l'arme que la main droite tient est éclaircie");
            Assert.That(rendus, Is.EquivalentTo(corps.GetComponentsInChildren<Renderer>(true).Where(r => r != renduDeLArme)), "un rendu du corps n'est pas éclairci");
            Assert.That(rendus, Is.Not.Empty);

            var sansMain = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            aDetruire.Add(sansMain);
            Assert.That(EclaircissementDuCorps.RendusDuCorps(sansMain), Is.EqualTo(new[] { sansMain.GetComponent<Renderer>() }));
            Assert.That(EclaircissementDuCorps.RendusDuCorps(null), Is.Empty);
        }

        // Les fautes de la chute des corps à squelette : tué, un ennemi reste à terre jusqu'au dernier temps atteint à
        // l'image du coup plus `tempsDuCorpsATerre` ; le coup peut tomber à la fin d'un temps, et son corps reste alors
        // `tempsDuCorpsATerre - 1` temps. Sa chute (l'animation `chute`, jouée à sa vitesse) doit y tenir en entier, au tempo
        // le plus rapide des morceaux où il se bat ; une ligne par type dont la chute serait coupée.
        public static List<string> FautesDeLaChute(IEnumerable<(string type, float chute, int tempsDuCorpsATerre)> types, double tempo)
        {
            var fautes = new List<string>();
            double temps = 60.0 / tempo;
            foreach (var (type, chute, tempsATerre) in types)
            {
                double auMoins = (tempsATerre - 1) * temps;
                if (chute > auMoins + 1e-6)
                    fautes.Add(type + " : sa chute dure " + chute + " s, son corps peut ne rester que " + auMoins + " s à terre (" + tempsATerre + " temps au tempo " + tempo + ")");
            }
            return fautes;
        }

        // Les fautes de la chute des corps qui éclatent en tombant : l'éclatement vient au plus tard `eclatement` secondes
        // après le début de la chute (l'arrêt sur image le plus long et la glissade du coup fort) ; une chute qui ne dure pas
        // plus laisserait le corps tenir sa dernière pose avant d'éclater. Une ligne par type fautif.
        public static List<string> FautesDeLaChuteQuiEclate(IEnumerable<(string type, float chute, float eclatement)> types)
        {
            var fautes = new List<string>();
            foreach (var (type, chute, eclatement) in types)
                if (!(chute > eclatement))
                    fautes.Add(type + " : sa chute dure " + chute + " s, et il peut n'éclater que " + eclatement + " s après son début : il tiendrait sa dernière pose");
            return fautes;
        }

        // Le corps tué d'un ennemi à squelette qui reste à terre joue sa chute en entier avant de disparaître, au tempo des
        // morceaux des deux lieux (le plus rapide) ; avec un temps à terre de moins, chaque chute serait coupée, et c'est vu.
        // Celui d'un type qui éclate en tombant (le pillard) disparaît à son éclatement, avant la fin de sa chute : son temps
        // à terre ne compte pas, et une chute plus courte que l'instant de son éclatement est vue.
        [Test]
        public void LaChuteDUnCorpsASqueletteTientDansSonTempsATerre()
        {
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            var corps = BancDeLEnnemi.CorpsLivres();
            float DureeDeLaChute(string type)
            {
                var corpsDuType = corps.Trouver(type);
                Assert.That(corpsDuType, Is.Not.Null, "aucun corps livré pour « " + type + " »");
                var duree = corpsDuType.Durees();
                Assert.That(duree.ContainsKey(AnimationDeLEnnemi.CHUTE), Is.True, "le corps de « " + type + " » n'a pas de chute");
                return duree[AnimationDeLEnnemi.CHUTE];
            }
            var types = TypesASquelette();
            Assert.That(types, Is.Not.Empty, "aucun type à squelette : le contrôle ne prouve rien");

            // Un type qui éclate en tombant disparaît à son éclatement : son temps à terre ne compte pas pour lui, et sa chute
            // doit durer plus que l'instant où il éclate au plus tard, pour qu'il ne tienne jamais sa dernière pose.
            var heros = UnityEditor.AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(heros, Is.Not.Null, "les réglages du héros ne sont pas à " + HerosTests.CHEMIN_DU_REGLAGE);
            var eclatent = types.Where(t => catalogue.Trouver(t).eclateEnTombant)
                .Select(t => (type: t, chute: DureeDeLaChute(t), eclatement: heros.arretSurImageMaximal + catalogue.Trouver(t).dureeDuCoupFort)).ToList();
            Assert.That(eclatent, Is.Not.Empty, "aucun type à squelette n'éclate en tombant : le contrôle de l'éclatement ne prouve rien");
            var fautesDeLEclatement = FautesDeLaChuteQuiEclate(eclatent);
            Assert.That(fautesDeLEclatement, Is.Empty, string.Join("\n", fautesDeLEclatement));
            foreach (var e in eclatent)
                Assert.That(FautesDeLaChuteQuiEclate(new[] { (e.type, e.eclatement * 0.9f, e.eclatement) }), Has.Count.EqualTo(1),
                    e.type + " : une chute plus courte que l'instant de l'éclatement passe : le contrôle ne prouve rien");

            var lignes = types.Where(t => !catalogue.Trouver(t).eclateEnTombant)
                .Select(type => (type, DureeDeLaChute(type), catalogue.Trouver(type).tempsDuCorpsATerre)).ToList();
            Assert.That(lignes, Is.Not.Empty, "aucun type à squelette ne reste à terre : le contrôle du temps à terre ne prouve rien");
            var orgues = UnityEditor.AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(MorceauDesOrguesTests.CHEMIN);
            Assert.That(orgues, Is.Not.Null, "le morceau des Orgues n'est pas à " + MorceauDesOrguesTests.CHEMIN);
            double tempo = Math.Max(HorlogeDuMorceauTests.ReglagesLivres().tempo, orgues.tempo);
            var fautes = FautesDeLaChute(lignes, tempo);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

            var unDeMoins = lignes.Select(l => (l.type, l.Item2, l.Item3 - 1)).ToList();
            Assert.That(FautesDeLaChute(unDeMoins, tempo), Has.Count.EqualTo(lignes.Count), "avec un temps à terre de moins, une chute tient encore : le contrôle ne prouve rien");
        }

        [Test]
        public void LesTypesASqueletteSontDuCatalogue()
        {
            var types = TypesASquelette();
            Assert.That(types, Is.Not.Empty, "les réglages des modèles ne nomment aucun type d'ennemi : les tests du squelette ne prouvent rien");
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            foreach (var type in types) Assert.That(catalogue.Trouver(type), Is.Not.Null, "« " + type + " » n'est pas un type du catalogue des ennemis");
            Assert.That(catalogue.corpsDesEnnemis, Is.Not.Null, "le catalogue ne donne pas les corps des ennemis à ses ennemis");
            Assert.That(catalogue.modeles, Is.Not.Null, "le catalogue ne donne pas les réglages des modèles à ses ennemis");
        }

        [TestCaseSource(nameof(ChaqueTypeASqueletteAChaqueCadence))]
        public void LAnnonceDuSqueletteEstASonRepereAuDepartDuCoup(string type, int cadence)
        {
            Monter(type, false, squelette: true);
            var releves = JouerLeSquelette(cadence, ATTAQUES, SECONDES_MAX);
            Assert.That(releves.Count(r => r.APartir), Is.GreaterThanOrEqualTo(ATTAQUES), type + " n'a pas frappé " + ATTAQUES + " fois");
            var partis = releves.Where(r => r.APartir).ToList();
            var fautes = FautesDuSquelette(partis, DureeDUneImage(cadence));
            Assert.That(fautes, Is.Empty, type + " à " + cadence + " images par seconde :\n" + string.Join("\n", fautes));

            // Un lecteur en retard d'une image poserait, à la première image du départ, la pose de l'image d'avant.
            foreach (var r in partis)
            {
                var enRetard = new ReleveDuSquelette
                {
                    Frappe = r.Frappe, InstantDuDebut = r.InstantDuDebut, InstantDuDepart = r.InstantDuDepart, Depart = r.Depart, Repere = r.Repere, Duree = r.Duree, Detente = r.Detente,
                    InstantAuMilieu = r.InstantAuMilieu, AnimationAuMilieu = r.AnimationAuMilieu, DistanceAuMilieu = r.DistanceAuMilieu,
                    InstantApres = r.InstantApres, AnimationApres = r.AnimationAvant, GesteApres = r.GesteApres,
                };
                Assert.That(FautesDuSquelette(new[] { enRetard }, DureeDUneImage(cadence)), Has.Some.Contains("première image du départ"),
                    type + " : un lecteur en retard d'une image n'est pas vu");
            }
        }

        [Test]
        public void UnEnnemiASqueletteQuiNAttaquePasDonneUnReleveVideQuiEchoue([ValueSource(nameof(TypesASquelette))] string type)
        {
            // Loin du héros et jamais éveillé, il attend à sa place : aucune annonce.
            Monter(type, false, 30, false, true);
            var releves = JouerLeSquelette(CADENCES[0], ATTAQUES, 3);
            Assert.That(releves, Is.Empty, type + " qui attend a annoncé une attaque");
            Assert.That(FautesDuSquelette(releves, DureeDUneImage(CADENCES[0])), Has.Some.Contains("aucune annonce"));
            Assert.That(FautesDuSquelette(null, DureeDUneImage(CADENCES[0])), Has.Some.Contains("aucune annonce"));
            Assert.That(gestes.Animation.Geste, Is.EqualTo(AnimationDeLEnnemi.REPOS), type + " qui attend ne joue pas son repos");
        }

        [Test]
        public void LEnnemiASqueletteEtourdiJoueSonEtourdissement([ValueSource(nameof(TypesASquelette))] string type)
        {
            Monter(type, false, 20, false, true);
            Image(1f / CADENCES[1]);
            ennemi.Automate.Etourdir(horloge.Horloge, horloge.EchantillonsJoues);
            Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Etourdi), "l'ennemi n'est pas étourdi : le test ne prouve rien");
            float ecart = 0;
            while (ennemi.Automate.Etat == EtatDeLEnnemi.Etourdi)
            {
                Image(1f / CADENCES[1]);
                if (ennemi.Automate.Etat == EtatDeLEnnemi.Etourdi)
                    Assert.That(gestes.Animation.Geste, Is.EqualTo(AnimationDeLEnnemi.ETOURDI), type + " étourdi ne joue pas son étourdissement");
                ecart = Mathf.Max(ecart, gestes.Ecart);
                Assert.That(Instant, Is.LessThan(SECONDES_MAX), "l'étourdissement ne finit jamais");
            }
            Assert.That(ecart, Is.GreaterThan(ECARTE_M), type + " étourdi : ses os ne bougent pas");
        }

        // Le boss du jeu, dans le harnais du boss en scène : son cercle, son morceau, son combat que le cœur mène.
        public class DuBoss : BossEnSceneEnEssai
        {
            GestesDuBoss gestes;
            ReglagesDesCorps corps;
            readonly List<(Transform partie, Vector3 position, Quaternion rotation, Vector3 taille)> repos = new List<(Transform, Vector3, Quaternion, Vector3)>();

            // Le boss engagé, dans sa première phase, habillé d'un modèle si `modele` ; ses gestes lisent les réglages livrés.
            void Engager(bool modele)
            {
                images = 0;
                Monter(FREQUENCE, TAMPON);
                Entrer();
                AttendreLaPremierePhase();
                Assert.That(boss.Corps, Is.Not.Null);
                if (modele)
                {
                    var catalogue = Resources.Load<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.NOM_RESSOURCE);
                    var modeleDuBoss = catalogue != null ? catalogue.ModeleEnnemi(boss.Reglages.type) : null;
                    if (modeleDuBoss == null)
                    {
                        modeleDuBoss = Poser(GameObject.CreatePrimitive(PrimitiveType.Cube));
                        modeleDuBoss.name = "Modèle d'essai du boss";
                        modeleDuBoss.transform.position = AILLEURS + Vector3.down * 100;
                    }
                    Assert.That(HabilleurStudio.HabillerBoss(boss.Corps, modeleDuBoss), Is.Not.Null);
                }
                gestes = boss.Corps.GetComponent<GestesDuBoss>();
                Assert.That(gestes, Is.Not.Null, "le catalogue ne pose pas les gestes du boss");
                Assert.That(gestes.Controle, Is.SameAs(boss), "les gestes ne trouvent pas le contrôle du boss");
                corps = PosesDuCorpsTests.CorpsLivres();
                gestes.reglages = corps;
                gestes.Actualiser(0);
                VerifierLHabit(boss.Corps.transform, gestes.Habit, modele);
                NoterLeRepos(gestes.Habit, repos);
            }

            // Une image : le boss joue, puis ses gestes posent l'habit, sans tourner ni déplacer la racine du corps, ni
            // changer l'inclinaison du chancellement, et sans déborder au-delà du plafond.
            void ImageAvecLesPoses(float dt)
            {
                Image(dt);
                var t = boss.Corps.transform;
                var position = t.position;
                var rotation = t.rotation;
                float inclinaison = boss.Inclinaison;
                gestes.Actualiser(dt);
                Assert.That(Vector3.Distance(t.position, position), Is.LessThan(ARRONDI), "la pose déplace le corps du boss");
                Assert.That(Quaternion.Angle(t.rotation, rotation), Is.LessThan(ARRONDI), "la pose tourne la racine du corps du boss");
                Assert.That(boss.Inclinaison, Is.EqualTo(inclinaison), "la pose change l'inclinaison du boss");
                Assert.That(gestes.Debord, Is.LessThanOrEqualTo(corps.debordMaximal + ARRONDI), "l'habit du boss déborde au-delà du plafond");
            }

            [Test]
            public void LaPoseDuBossEstPleineALaFrappe([ValueSource(typeof(GestesDesEnnemisTests), nameof(CADENCES))] int cadence, [Values(false, true)] bool modele)
            {
                Engager(modele);
                Assert.That(corps.Trouver(boss.Reglages.type, out var g), Is.True);
                float dt = 1f / cadence;
                var releves = new List<Releve>();
                for (double joue = 0; releves.Count(x => x.AFrappe) < ATTAQUES; joue += dt)
                {
                    Assert.That(joue, Is.LessThan(SECONDES_MAX), "le boss n'a pas frappé " + ATTAQUES + " fois");
                    ImageAvecLesPoses(dt);
                    foreach (var zone in boss.Zones)
                    {
                        var a = zone.Attaque;
                        if (releves.Any(x => x.Debut == a.Debut && x.Frappe == a.Frappe)) continue;
                        releves.Add(new Releve
                        {
                            Debut = a.Debut,
                            Frappe = a.Frappe,
                            InstantDuDebut = a.InstantDuDebut,
                            InstantDeLaFrappe = a.InstantDeLaFrappe,
                            Detente = PoseDuCorps.DureeDesTemps(horloge.Horloge.Carte, a.Frappe, g.tempsDeDetente),
                        });
                    }
                    bool bouge = Bouge(repos);
                    foreach (var r in releves) r.Noter(Instant, gestes.Part, gestes.Ecart, bouge);
                }
                var fautes = Fautes(releves.Where(r => r.AFrappe).ToList(), DureeDUneImage(cadence), false);
                Assert.That(fautes, Is.Empty, "le boss à " + cadence + " images par seconde :\n" + string.Join("\n", fautes));
            }

            [Test]
            public void LeBossEtourdiVacilleSansDeborder([Values(false, true)] bool modele)
            {
                Engager(modele);
                Combat.Renvoyer(Temps);
                Assert.That(Combat.Chancelle, Is.False, "le renvoi a vidé la part : le test ne prouve rien");
                Assert.That(Combat.FinDeLEtourdissement, Is.GreaterThan(Temps), "le boss n'est pas étourdi : le test ne prouve rien");
                float ecart = 0;
                bool bouge = false;
                for (double joue = 0; Combat.FinDeLEtourdissement > Temps; joue += 1.0 / CADENCES[1])
                {
                    Assert.That(joue, Is.LessThan(SECONDES_MAX), "l'étourdissement du boss ne finit jamais");
                    ImageAvecLesPoses(1f / CADENCES[1]);
                    ecart = Mathf.Max(ecart, gestes.Ecart);
                    bouge |= Bouge(repos);
                }
                Assert.That(ecart, Is.GreaterThan(ECARTE_M), "le boss étourdi ne vacille pas");
                Assert.That(bouge, Is.True, "le boss étourdi : l'habit qu'on voit ne bouge pas");
            }

            // Le même chancellement joué deux fois, sans les poses puis avec : l'inclinaison du boss et la rotation de la
            // racine de son corps sont les mêmes à chaque image.
            [Test]
            public void LeChancellementPencheLeBossPareilAvecEtSansLesPoses()
            {
                var releves = new List<List<(float inclinaison, Quaternion rotation)>>();
                foreach (bool avecLesPoses in new[] { false, true })
                {
                    Engager(false);
                    ViderLaPart();
                    Assert.That(Combat.Chancelle, Is.True, "la part vidée ne fait pas chanceler le boss");
                    var releve = new List<(float, Quaternion)>();
                    float dt = 1f / CADENCES[1];
                    for (int i = 0; i < CADENCES[1] * 2; i++)
                    {
                        if (avecLesPoses) ImageAvecLesPoses(dt);
                        else Image(dt);
                        releve.Add((boss.Inclinaison, boss.Corps.transform.rotation));
                    }
                    releves.Add(releve);
                    Ranger();
                }
                var sans = releves[0];
                var avec = releves[1];
                Assert.That(sans.Max(x => x.inclinaison), Is.GreaterThan(0), "le boss ne penche pas : le test ne prouve rien");
                Assert.That(avec.Count, Is.EqualTo(sans.Count));
                for (int i = 0; i < sans.Count; i++)
                {
                    Assert.That(avec[i].inclinaison, Is.EqualTo(sans[i].inclinaison), "l'inclinaison change avec les poses à l'image " + i);
                    Assert.That(Quaternion.Angle(avec[i].rotation, sans[i].rotation), Is.LessThan(ARRONDI), "la racine du corps tourne autrement avec les poses à l'image " + i);
                }
            }
        }
    }
}
