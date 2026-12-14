using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Ce que le héros porte change ses gestes, des effets bornés que le cœur calcule de l'équipement : des points au coup de
    // l'attaque, avant le bonus du temps ; des mètres au dash, parcourus dans la même durée ; des crans en moins sur la
    // charge qu'il faut à l'ultime, sans jamais faire perdre une charge acquise. Sans objet, chaque chiffre est celui des
    // réglages livrés ; aucun effet ne passe son plafond, lu dans le fichier des objets du jeu.
    // Les objets d'essai s'ajoutent au texte du fichier du jeu, dont ils gardent les emplacements et les plafonds : leurs
    // valeurs sont celles de la fiche ; les légendaires du jeu (la hache, le harnois, l'œil) se jouent, eux, sur les objets du
    // fichier, chacun portant à lui seul le plafond de son effet. Le héros, le mannequin et le morceau sont posés loin de l'arène, l'horloge audio là
    // où le test la veut, et détruits après chaque test.
    public class EffetsDuButinTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, -300);
        // Le temps du morceau où les gestes se jouent : assez loin du départ pour que rien ne tombe avant.
        const int TEMPS_VISE = 8;
        // Le pas que le test donne au héros : une fraction de la durée du coup.
        const int PAS_PAR_COUP = 5;
        const int PAS_MAX = 400;
        const float TOLERANCE = 1e-4f;

        // Les chiffres de la fiche : ceux du héros sans objet, et les plafonds du fichier du jeu.
        const float COUP_SANS_OBJET = 15;
        const float DASH_SANS_OBJET = 3.6f;
        const int CRANS_SANS_OBJET = 8;
        const double PLAFOND_DES_DEGATS = 5;
        const double PLAFOND_DU_DASH = 1.5;
        const double PLAFOND_DE_L_ULTIME = 3;

        // Une horloge audio arrêtée, que le test pose où il veut.
        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence { get; }
            public SourceAudioPosee(int frequence) { Frequence = frequence; }
        }

        ReglagesDuHeros reglages;
        ReglagesDuTemps temps;
        ControleDuHeros controle;
        Mannequin mannequin;
        HorlogeDuMorceau horloge;
        SourceAudioPosee source;
        EquipementDuHeros equipement;
        string texteDuJeu;
        readonly List<Object> poses = new List<Object>();

        float Pas => reglages.suiteDeLAttaque[0].coup / PAS_PAR_COUP;
        double DureeDUnTemps => 60.0 / temps.tempo;
        double DemiTempsMs => DureeDUnTemps * 1000 / 2;

        [SetUp]
        public void Preparer()
        {
            reglages = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(fichier, Is.Not.Null, "le fichier d'objets du jeu n'est pas à " + ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            texteDuJeu = fichier.text;

            var objet = Poser(new GameObject("Héros d'essai"));
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(AILLEURS + Vector3.up);

            var corps = Poser(GameObject.CreatePrimitive(PrimitiveType.Cylinder));
            corps.name = "Mannequin d'essai";
            mannequin = corps.AddComponent<Mannequin>();
            mannequin.reglages = reglages;
            Physics.SyncTransforms();
            // De centre à centre : à mi-chemin entre le contact des deux corps et le bout de la portée du coup.
            float distance = (controle.Corps.radius + mannequin.Rayon + reglages.suiteDeLAttaque[0].portee + mannequin.Rayon) / 2;
            corps.transform.position = controle.transform.position + Vector3.forward * distance;
            Physics.SyncTransforms();

            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            source = new SourceAudioPosee(48000) { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            equipement = Relier(AvecLesObjetsDEssai(texteDuJeu));
            Assert.That(equipement.Preparer(), Is.True, "le fichier du jeu et ses objets d'essai sont refusés : " + equipement.Refus);
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            Object.DestroyImmediate(reglages);
            Object.DestroyImmediate(temps);
        }

        T Poser<T>(T objet) where T : Object
        {
            poses.Add(objet);
            return objet;
        }

        // Un équipement qui lit `texte`, relié au héros.
        EquipementDuHeros Relier(string texte)
        {
            var porteur = Poser(new GameObject("Équipement d'essai")).AddComponent<EquipementDuHeros>();
            porteur.fichier = Poser(new TextAsset(texte));
            controle.equipement = porteur;
            return porteur;
        }

        // Le texte du fichier du jeu, plus des objets d'essai sur chacun de ses emplacements : +3 points, +1 m, +0,5 m,
        // −2 crans, −1 cran. Ils gardent les plafonds du fichier.
        static string AvecLesObjetsDEssai(string texte)
        {
            var emplacements = Butin.Lire(texte).Emplacements;
            var ecrit = new StringBuilder(texte).Append('\n');
            foreach (string e in emplacements)
            {
                ecrit.Append("objet ").Append(NomDEssai("degats-3", e)).Append(" : ").Append(e).Append(" commun degats 3\n");
                ecrit.Append("objet ").Append(NomDEssai("dash-1", e)).Append(" : ").Append(e).Append(" commun dash 1\n");
                ecrit.Append("objet ").Append(NomDEssai("dash-demi", e)).Append(" : ").Append(e).Append(" commun dash 0.5\n");
                ecrit.Append("objet ").Append(NomDEssai("ultime-2", e)).Append(" : ").Append(e).Append(" commun ultime 2\n");
                ecrit.Append("objet ").Append(NomDEssai("ultime-1", e)).Append(" : ").Append(e).Append(" commun ultime 1\n");
            }
            return ecrit.ToString();
        }

        static string NomDEssai(string effet, string emplacement) => "essai-" + effet + "-" + emplacement;

        // Le texte où la ligne du plafond de `effet` est remplacée par `ligne` (rien : la ligne est retirée).
        static string AvecLePlafond(string texte, string effet, string ligne)
        {
            var motif = new Regex("^plafond " + effet + "[^\r\n]*", RegexOptions.Multiline);
            Assert.That(motif.IsMatch(texte), Is.True, "le fichier n'a pas de ligne « plafond " + effet + " » : le test ne prouve rien");
            return motif.Replace(texte, ligne);
        }

        string Emplacement(int rang) => equipement.Butin.Emplacements[rang];

        // Porte l'objet d'essai `effet` à l'emplacement de rang `rang`.
        void Porter(string effet, int rang)
        {
            var objet = equipement.Butin.Trouver(NomDEssai(effet, Emplacement(rang)));
            Assert.That(objet, Is.Not.Null, "l'objet d'essai " + NomDEssai(effet, Emplacement(rang)) + " n'est pas lu");
            equipement.Echanger(objet.Emplacement, objet);
        }

        // Pose l'horloge audio à `ecartMs` du temps visé.
        void PoserLHorloge(double ecartMs) =>
            source.TempsDsp = horloge.Depart + TEMPS_VISE * DureeDUnTemps + ecartMs / 1000;

        // Le héros attaque le mannequin d'un premier coup de la suite, avance jusqu'au coup qui le touche, puis jusqu'à être
        // libre et au-delà du délai de la suite, pour que le coup suivant soit encore un premier coup ; rend ce qu'a valu le
        // coup.
        float Frapper(double ecartMs)
        {
            PoserLHorloge(ecartMs);
            var vers = mannequin.transform.position - controle.transform.position;
            Assert.That(controle.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z)), Is.True);
            var coup = controle.Automate.AttaqueEnCours;
            Assert.That(coup.rang == 0 && !coup.duDash, Is.True, "l'attaque n'est pas un premier coup : les chiffres comparés ne sont pas les siens");
            int avant = mannequin.CoupsRecus;
            for (int pas = 0; mannequin.CoupsRecus == avant; pas++)
            {
                Assert.That(pas, Is.LessThan(PAS_MAX), "le coup n'a pas touché le mannequin");
                controle.Avancer(Pas);
            }
            Libre();
            controle.Avancer(reglages.delaiDeLaSuite + Pas);
            return mannequin.DerniersDegats;
        }

        float HorsDuTemps() => Frapper(DemiTempsMs);
        float SurLeTemps() => Frapper(0);

        void Libre()
        {
            for (int pas = 0; pas < PAS_MAX && controle.Automate.Etat != EtatDuHeros.Libre; pas++) controle.Avancer(Pas);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre));
        }

        // Le héros dashe vers la gauche, hors du temps ; rend la distance parcourue au sol.
        float Dasher()
        {
            PoserLHorloge(DemiTempsMs);
            var depart = controle.transform.position;
            controle.Automate.Diriger(Vector2.left);
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True);
            controle.Automate.Diriger(Vector2.zero);
            for (int pas = 0; pas < PAS_MAX && controle.Automate.Etat == EtatDuHeros.Dash; pas++) controle.Avancer(Pas);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre));
            var arrivee = controle.transform.position;
            // La fenêtre du coup de dash passe : l'attaque suivante est un premier coup.
            controle.Avancer(reglages.fenetreDuCoupDeDash + Pas);
            return Vector2.Distance(new Vector2(depart.x, depart.z), new Vector2(arrivee.x, arrivee.z));
        }

        // Charge l'ultime de `crans` crans, comme autant de gestes sur le temps.
        void Charger(int crans)
        {
            for (int i = 0; i < crans; i++) controle.Automate.Charger();
        }

        // ------------------------------- sans objet

        // Rouge d'abord : sans objet, le coup vaut 15 (celui du premier coup de la suite), le dash 3,6 m et l'ultime demande 8 crans,
        // les chiffres des réglages livrés, sur le temps comme hors du temps ; le héros sans équipement relié joue de même.
        [Test]
        public void SansObjetChaqueChiffreEstCeluiDesReglages()
        {
            Assert.That(reglages.suiteDeLAttaque[0].degats, Is.EqualTo(COUP_SANS_OBJET));
            Assert.That(reglages.distanceDuDash, Is.EqualTo(DASH_SANS_OBJET));
            Assert.That(reglages.chargeMaximaleDeLUltime, Is.EqualTo(CRANS_SANS_OBJET));
            Assert.That(equipement.Equipement.Portes, Is.Empty);

            Assert.That(HorsDuTemps(), Is.EqualTo(COUP_SANS_OBJET), "sans objet, le coup hors du temps ne vaut pas les dégâts du réglage");
            Assert.That(SurLeTemps(), Is.EqualTo(COUP_SANS_OBJET * (1 + temps.bonusDeDegats)).Within(TOLERANCE));
            Assert.That(controle.Automate.ChargeQuIlFaut, Is.EqualTo(CRANS_SANS_OBJET));
            Assert.That(controle.DegatsDe(ActionDuHeros.Speciale), Is.EqualTo(reglages.degatsDeLaSpeciale));
            Assert.That(controle.DegatsDe(ActionDuHeros.Ultime), Is.EqualTo(reglages.degatsDeLUltime));

            // Sans équipement relié, de même ; le coup se donne avant le dash, qui éloigne le héros du mannequin.
            controle.equipement = null;
            Assert.That(HorsDuTemps(), Is.EqualTo(COUP_SANS_OBJET), "sans équipement relié, le coup change");
            Assert.That(controle.Automate.ChargeQuIlFaut, Is.EqualTo(CRANS_SANS_OBJET));
            Assert.That(Dasher(), Is.EqualTo(DASH_SANS_OBJET).Within(controle.Corps.skinWidth), "sans objet, le dash ne parcourt pas la distance du réglage");
            controle.equipement = equipement;
            Assert.That(Dasher(), Is.EqualTo(DASH_SANS_OBJET).Within(controle.Corps.skinWidth), "équipement vide, le dash ne parcourt pas la distance du réglage");
        }

        // ------------------------------- un effet

        // +3 points : le mannequin encaisse 18 hors du temps et son chiffre l'écrit, 27 sur le temps (18 × (1 + 0,5)). La spéciale et l'ultime ne
        // changent pas.
        [Test]
        public void TroisPointsDeDegatsSAjoutentAvantLeBonusDuTemps()
        {
            Porter("degats-3", 0);
            mannequin.Fabriquer();
            Assert.That(HorsDuTemps(), Is.EqualTo(18f), "hors du temps, +3 points ne font pas un coup de 18");
            Assert.That(ChiffresDesDegatsTests.Dernier(controle).texte, Is.EqualTo("18"), "le chiffre du coup ne dit pas ses 18 points");
            Assert.That(SurLeTemps(), Is.EqualTo(18f * (1 + temps.bonusDeDegats)).Within(TOLERANCE), "sur le temps, le bonus ne s'applique pas à 18");
            Assert.That(controle.DegatsDe(ActionDuHeros.Speciale), Is.EqualTo(reglages.degatsDeLaSpeciale), "l'effet de dégâts change la spéciale");
            Assert.That(controle.DegatsDe(ActionDuHeros.Ultime), Is.EqualTo(reglages.degatsDeLUltime), "l'effet de dégâts change l'ultime");
        }

        // +1 m : le dash parcourt 4,6 m en 0,14 s, sur l'automate seul comme sur le héros en scène. La distance se fige à la
        // pression : un effet qui change pendant le dash ne l'allonge pas.
        [Test]
        public void UnMetreDeDashSeParcourtDansLaMemeDuree()
        {
            var automate = new Heros(reglages) { Effets = new EffetsDuButin(0, 1, 0) };
            Assert.That(automate.Presser(ActionDuHeros.Dash), Is.True);
            var avant = automate.Avancer(reglages.dureeDuDash - 0.001f);
            Assert.That(automate.Etat, Is.EqualTo(EtatDuHeros.Dash), "le dash allongé dure plus longtemps");
            automate.Effets = EffetsDuButin.Aucun;
            // Le pas passe la fin du dash : ce qui dépasse ne se parcourt pas.
            var total = avant + automate.Avancer(0.01f);
            Assert.That(automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le dash allongé ne finit pas dans sa durée");
            Assert.That(total.magnitude, Is.EqualTo(4.6f).Within(TOLERANCE), "le dash d'un mètre de plus ne parcourt pas 4,6 m");
            Assert.That(reglages.dureeDuDash, Is.EqualTo(0.14f));

            Porter("dash-1", 1);
            Assert.That(Dasher(), Is.EqualTo(4.6f).Within(controle.Corps.skinWidth), "le héros en scène ne dashe pas 4,6 m");
        }

        // −2 crans : l'ultime part à 6 crans, pas à 5.
        [Test]
        public void DeuxCransEnMoinsFontPartirLUltimeASix()
        {
            Porter("ultime-2", 2);
            controle.Avancer(0);
            Assert.That(controle.Automate.ChargeQuIlFaut, Is.EqualTo(6));
            Charger(5);
            Assert.That(controle.Automate.UltimePret, Is.False);
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.False, "l'ultime part à 5 crans");
            Charger(1);
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(6));
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.True, "l'ultime ne part pas à 6 crans");
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(0), "l'ultime ne se vide pas en partant");
            Charger(CRANS_SANS_OBJET * 2);
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(6), "la charge dépasse ce qu'il faut");
        }

        // Changer d'objet ne fait pas perdre une charge acquise : 6 crans sous un objet de −2 restent 6 l'objet retiré, et
        // l'ultime attend les 8 ; 7 crans sans objet rendent l'ultime prêt dès que l'objet de −2 est porté, et restent 7.
        [Test]
        public void UneChargeAcquiseNEstPasPerdueEnChangeantDObjet()
        {
            Porter("ultime-2", 2);
            controle.Avancer(0);
            Charger(6);
            Assert.That(controle.Automate.UltimePret, Is.True);
            equipement.Echanger(Emplacement(2), null);
            controle.Avancer(0);
            Assert.That(controle.Automate.ChargeQuIlFaut, Is.EqualTo(CRANS_SANS_OBJET));
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(6), "retirer l'objet fait perdre la charge");
            Assert.That(controle.Automate.UltimePret, Is.False);
            Charger(2);
            Assert.That(controle.Automate.UltimePret, Is.True);
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.True);
            Libre();

            Charger(7);
            Assert.That(controle.Automate.UltimePret, Is.False);
            Porter("ultime-2", 2);
            controle.Avancer(0);
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(7), "porter l'objet baisse la charge");
            Assert.That(controle.Automate.UltimePret, Is.True, "7 crans ne rendent pas l'ultime prêt quand il en faut 6");
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.True);
        }

        // La jauge compte la charge qu'il faut : 8 crans sans objet ; avec −2 crans, 6, et six coups sur le temps la
        // remplissent et lui font dire « prêt » ; l'objet retiré, elle remontre 8 crans dont les 6 acquis allumés. Le mot
        // « prêt » suit le dernier cran montré, et la jauge ne sort jamais de sa place, celle de la charge du réglage.
        [Test]
        public void LaJaugeDeLUltimeCompteLesCransQuIlFaut()
        {
            var jauge = Poser(new GameObject("Jauge d'essai")).AddComponent<JaugeDeLUltime>();
            jauge.heros = controle;
            jauge.Actualiser();
            Assert.That(jauge.Crans.Count, Is.EqualTo(CRANS_SANS_OBJET), "sans objet, la jauge n'a pas les crans du réglage");
            var place = JaugeDeLUltime.Rectangle(reglages, 900);

            Porter("ultime-2", 2);
            controle.Avancer(0);
            jauge.Actualiser();
            Assert.That(jauge.Crans.Count, Is.EqualTo(6), "avec −2 crans, la jauge ne montre pas 6 crans");
            Assert.That(jauge.CransAllumes, Is.EqualTo(0));
            CransEnPlace(jauge, place);

            for (int i = 1; i <= 6; i++)
            {
                SurLeTemps();
                jauge.Actualiser();
                Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(i), "un coup sur le temps ne charge pas l'ultime d'un cran");
                Assert.That(jauge.Crans.Count, Is.EqualTo(6));
                Assert.That(jauge.MotPret.enabled, Is.EqualTo(i == 6), "la jauge dit « prêt » à tort, à " + i + " crans");
                if (i < 6) Assert.That(jauge.CransAllumes, Is.EqualTo(i), "la jauge ne montre pas " + i + " crans chargés");
            }
            Assert.That(jauge.Crans.Select(c => c.color), Has.All.EqualTo(reglages.couleurDeLUltimePret), "à 6 crans sur 6, la jauge n'est pas pleine");

            equipement.Echanger(Emplacement(2), null);
            controle.Avancer(0);
            jauge.Actualiser();
            Assert.That(jauge.Crans.Count, Is.EqualTo(CRANS_SANS_OBJET), "l'objet retiré, la jauge ne remontre pas ses 8 crans");
            Assert.That(jauge.CransAllumes, Is.EqualTo(6), "l'objet retiré, la jauge perd la charge acquise");
            Assert.That(jauge.Crans[5].color, Is.EqualTo(reglages.couleurDUnCranCharge));
            Assert.That(jauge.Crans[6].color, Is.EqualTo(reglages.couleurDUnCranVide));
            Assert.That(jauge.MotPret.enabled, Is.False);
            CransEnPlace(jauge, place);
        }

        // Les crans de la jauge sont côte à côte sans se chevaucher, le mot « prêt » après le dernier, et le tout dans la place
        // de la jauge.
        void CransEnPlace(JaugeDeLUltime jauge, Rect place)
        {
            float gauche = float.MinValue;
            foreach (var cran in jauge.Crans)
            {
                float x = cran.rectTransform.anchoredPosition.x;
                Assert.That(x, Is.GreaterThanOrEqualTo(gauche + reglages.tailleDUnCran), "deux crans se chevauchent");
                gauche = x;
            }
            float pret = jauge.MotPret.rectTransform.anchoredPosition.x;
            Assert.That(pret, Is.GreaterThanOrEqualTo(gauche + reglages.tailleDUnCran), "le mot « prêt » passe sur le dernier cran");
            Assert.That(pret - gauche, Is.LessThanOrEqualTo(reglages.tailleDUnCran + reglages.ecartDuMotVie + 0.5f), "le mot « prêt » ne suit pas le dernier cran montré");
            Assert.That(pret + reglages.largeurDuMotUltime, Is.LessThanOrEqualTo(place.xMax + 0.5f), "la jauge sort de sa place");
        }

        // Le hors-temps n'est jamais puni : l'effet ajoute autant au coup hors du temps qu'au coup sans morceau.
        [Test]
        public void LEffetSAjoutePareilHorsDuTempsEtSansMorceau()
        {
            Porter("degats-3", 0);
            float horsDuTemps = HorsDuTemps();
            controle.horloge = null;
            float sansMorceau = Frapper(0);
            Assert.That(horsDuTemps, Is.EqualTo(sansMorceau));
            Assert.That(horsDuTemps - COUP_SANS_OBJET, Is.EqualTo(3f));
        }

        // ------------------------------- les légendaires du jeu

        // Porte l'objet du fichier du jeu `nom`, à son emplacement.
        Objet PorterDuJeu(string nom)
        {
            var objet = equipement.Butin.Trouver(nom);
            Assert.That(objet, Is.Not.Null, "le fichier du jeu n'a plus « " + nom + " » : le test ne prouve rien");
            equipement.Echanger(objet.Emplacement, objet);
            Assert.That(equipement.Porte(objet.Emplacement), Is.SameAs(objet), "« " + nom + " » n'est pas porté");
            return objet;
        }

        // Rouge d'abord : la hache du grand ampli, légendaire, porte à elle seule le plafond des dégâts : le coup vaut 20 hors
        // du temps (15 + 5), pas 15.
        [Test]
        public void LaHacheDuGrandAmpliFaitUnCoupDeVingt()
        {
            var hache = PorterDuJeu("hache-du-grand-ampli");
            Assert.That(hache.Rarete, Is.EqualTo(Rarete.Legendaire));
            Assert.That(hache.Effet, Is.EqualTo(TypeDEffet.Degats), "la hache ne porte pas un effet de dégâts");
            Assert.That(hache.ValeurDEffet, Is.EqualTo(equipement.Butin.Plafond(TypeDEffet.Degats)), "la hache ne porte pas le plafond des dégâts");
            float coup = HorsDuTemps();
            Assert.That(coup, Is.Not.EqualTo(COUP_SANS_OBJET), "la hache ne change pas le coup");
            Assert.That(coup, Is.EqualTo(20f), "la hache du grand ampli ne fait pas un coup de 20");
            Assert.That(FauteDuCoupBorne(coup), Is.Null);
        }

        // Rouge d'abord : le harnois des tempêtes, légendaire, porte à lui seul le plafond du dash : 1,5 m de plus, 5,1 m en
        // tout, pas 3,6 m.
        [Test]
        public void LeHarnoisDesTempetesFaitUnDashDeCinqMetresEtUnDixieme()
        {
            var harnois = PorterDuJeu("harnois-des-tempetes");
            Assert.That(harnois.Rarete, Is.EqualTo(Rarete.Legendaire));
            Assert.That(harnois.Effet, Is.EqualTo(TypeDEffet.Dash), "le harnois ne porte pas un effet de dash");
            Assert.That(harnois.ValeurDEffet, Is.EqualTo(equipement.Butin.Plafond(TypeDEffet.Dash)), "le harnois ne porte pas le plafond du dash");
            float dash = Dasher();
            Assert.That(dash, Is.Not.EqualTo(DASH_SANS_OBJET).Within(controle.Corps.skinWidth), "le harnois ne change pas le dash");
            Assert.That(dash, Is.EqualTo(5.1f).Within(controle.Corps.skinWidth), "le harnois des tempêtes ne fait pas un dash de 5,1 m");
        }

        // Rouge d'abord : l'œil du haut-parleur, légendaire, porte à lui seul le plafond de l'ultime : 3 crans en moins, il part à
        // 5 crans, pas à 8, et il est refusé à 4.
        [Test]
        public void LOeilDuHautParleurFaitPartirLUltimeACinqCrans()
        {
            var oeil = PorterDuJeu("oeil-du-haut-parleur");
            Assert.That(oeil.Rarete, Is.EqualTo(Rarete.Legendaire));
            Assert.That(oeil.Effet, Is.EqualTo(TypeDEffet.Ultime), "l'œil ne porte pas un effet d'ultime");
            Assert.That(oeil.ValeurDEffet, Is.EqualTo(equipement.Butin.Plafond(TypeDEffet.Ultime)), "l'œil ne porte pas le plafond de l'ultime");
            controle.Avancer(0);
            Assert.That(controle.Automate.ChargeQuIlFaut, Is.EqualTo(5), "l'œil du haut-parleur ne laisse pas 5 crans (8 − 3)");
            Charger(4);
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.False, "l'ultime part à 4 crans");
            Charger(1);
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.True, "l'ultime ne part pas à 5 crans");
        }

        // Rouge d'abord : la hache (+5) et le croc de fonte (+2) ensemble font 7 points bruts, bornés au plafond de 5 : le coup
        // vaut toujours 20, pas 22.
        [Test]
        public void LaHacheEtLeCrocDeFonteFontToujoursVingtPasVingtDeux()
        {
            var hache = PorterDuJeu("hache-du-grand-ampli");
            var croc = PorterDuJeu("croc-de-fonte");
            Assert.That(hache.Emplacement, Is.Not.EqualTo(croc.Emplacement), "la hache et le croc partagent un emplacement : le test ne prouve rien");
            double plafond = equipement.Butin.Plafond(TypeDEffet.Degats);
            Assert.That(hache.ValeurDEffet + croc.ValeurDEffet, Is.GreaterThan(plafond), "la hache et le croc ne dépassent pas le plafond : le test ne prouve rien");
            float coup = HorsDuTemps();
            Assert.That(coup, Is.Not.EqualTo(COUP_SANS_OBJET + (float)(hache.ValeurDEffet + croc.ValeurDEffet)), "les deux objets passent le plafond");
            Assert.That(coup, Is.EqualTo(20f), "la hache et le croc de fonte ne font pas un coup de 20");
            Assert.That(FauteDuCoupBorne(coup), Is.Null);
        }

        // ------------------------------- les plafonds

        // Le fichier du jeu porte les plafonds de la fiche.
        [Test]
        public void LeFichierDuJeuPorteLesPlafondsDeLaFiche()
        {
            var butin = Butin.Lire(texteDuJeu);
            Assert.That(butin.Plafond(TypeDEffet.Degats), Is.EqualTo(PLAFOND_DES_DEGATS));
            Assert.That(butin.Plafond(TypeDEffet.Dash), Is.EqualTo(PLAFOND_DU_DASH));
            Assert.That(butin.Plafond(TypeDEffet.Ultime), Is.EqualTo(PLAFOND_DE_L_ULTIME));
        }

        // Ce qui ne va pas dans un coup porté avec trois objets de +3 points : il doit valoir les dégâts du réglage plus le
        // plafond de la fiche ; nul s'il les vaut.
        string FauteDuCoupBorne(float coup)
        {
            float attendu = reglages.suiteDeLAttaque[0].degats + (float)PLAFOND_DES_DEGATS;
            return Mathf.Approximately(coup, attendu) ? null : "le coup vaut " + coup.ToString(CultureInfo.InvariantCulture) + " au lieu de " + attendu.ToString(CultureInfo.InvariantCulture);
        }

        // Trois objets de +3 points, un par emplacement : 9 points, bornés au plafond lu, font un coup de 20 et pas de 24.
        [Test]
        public void TroisObjetsDeDegatsSArretentAuPlafond()
        {
            for (int rang = 0; rang < 3; rang++) Porter("degats-3", rang);
            double plafond = equipement.Butin.Plafond(TypeDEffet.Degats);
            Assert.That(9, Is.GreaterThan(plafond), "les trois objets ne dépassent pas le plafond : le test ne prouve rien");
            float coup = HorsDuTemps();
            Assert.That(coup, Is.EqualTo(reglages.suiteDeLAttaque[0].degats + (float)plafond));
            Assert.That(coup, Is.EqualTo(20f), "trois objets de +3 points ne font pas un coup de 20");
            Assert.That(FauteDuCoupBorne(coup), Is.Null);
        }

        // +2,5 m (1, 1 et 0,5), bornés au plafond lu, font un dash de 5,1 m.
        [Test]
        public void LeDashSArreteAuPlafond()
        {
            Porter("dash-1", 0);
            Porter("dash-1", 1);
            Porter("dash-demi", 2);
            double plafond = equipement.Butin.Plafond(TypeDEffet.Dash);
            Assert.That(2.5, Is.GreaterThan(plafond), "les trois objets ne dépassent pas le plafond : le test ne prouve rien");
            float dash = Dasher();
            Assert.That(dash, Is.EqualTo(reglages.distanceDuDash + (float)plafond).Within(controle.Corps.skinWidth));
            Assert.That(dash, Is.EqualTo(5.1f).Within(controle.Corps.skinWidth), "+2,5 m ne font pas un dash de 5,1 m");
        }

        // −5 crans (2, 2 et 1), bornés au plafond lu, laissent 5 crans : l'ultime part à 5, pas à 4.
        [Test]
        public void LUltimeSArreteAuPlafond()
        {
            Porter("ultime-2", 0);
            Porter("ultime-2", 1);
            Porter("ultime-1", 2);
            double plafond = equipement.Butin.Plafond(TypeDEffet.Ultime);
            Assert.That(5, Is.GreaterThan(plafond), "les trois objets ne dépassent pas le plafond : le test ne prouve rien");
            controle.Avancer(0);
            Assert.That(controle.Automate.ChargeQuIlFaut, Is.EqualTo(reglages.chargeMaximaleDeLUltime - (int)plafond));
            Assert.That(controle.Automate.ChargeQuIlFaut, Is.EqualTo(5), "−5 crans ne laissent pas 5 crans");
            Charger(4);
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.False, "l'ultime part à 4 crans");
            Charger(1);
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.True);
        }

        // Le même fichier, son plafond des dégâts relevé à 20 : les trois objets font 24 (15 + 9), et le contrôle le voit fautif.
        [Test]
        public void UnPlafondReleveEstVu()
        {
            equipement = Relier(AvecLePlafond(AvecLesObjetsDEssai(texteDuJeu), "degats", "plafond degats 20"));
            Assert.That(equipement.Preparer(), Is.True, equipement.Refus);
            for (int rang = 0; rang < 3; rang++) Porter("degats-3", rang);
            float coup = HorsDuTemps();
            Assert.That(coup, Is.EqualTo(24f), "le plafond relevé ne laisse pas passer les 9 points");
            Assert.That(FauteDuCoupBorne(coup), Is.Not.Null, "le contrôle ne voit pas un coup de 24");
        }

        // Le même fichier sans sa ligne de plafond des dégâts est refusé : le jeu le dit, et aucun effet ne compte.
        [Test]
        public void UnPlafondRetireFaitRefuserLeFichier()
        {
            var texte = AvecLePlafond(AvecLesObjetsDEssai(texteDuJeu), "degats", "");
            LogAssert.Expect(LogType.Error, new Regex("^BUTIN : .*plafond"));
            equipement = Relier(texte);
            Assert.That(equipement.Preparer(), Is.False, "un fichier sans plafond des dégâts est accepté");
            Assert.That(equipement.Refus, Does.Contain("plafond"));
            Assert.That(HorsDuTemps(), Is.EqualTo(COUP_SANS_OBJET), "un fichier refusé change le coup");
        }
    }
}
