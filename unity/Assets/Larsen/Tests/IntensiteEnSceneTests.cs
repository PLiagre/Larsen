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
    // L'intensité du combat en scène, par un vrai héros dans la salle livrée, jouée loin de l'arène à ses mesures
    // (`SalleLivreeEnEssai`). L'horloge audio est posée par le test, seize images par temps ; à chaque image : la salle et
    // ses ennemis, le geste du héros s'il est dû, le héros d'une image, puis le combo du héros, qui porte l'intensité.
    //   - Des coups tous pressés hors du temps, au milieu des temps, sur les ennemis des vagues, ouvrent les quatre
    //     couches : sous l'ancienne règle, où seuls les gestes sur le temps montaient le combo qui ouvrait les couches, le
    //     morceau restait à sa première.
    //   - Chaque changement que le plan date tombe au premier échantillon d'une mesure, calculé en décimal depuis le tempo,
    //     et les couches entendues y changent ; ce contrôle échoue sur un relevé sans changement.
    //   - Le héros immobile, depuis le maximum, il ne reste que la première couche après le délai que les réglages livrés
    //     donnent : la retombée, plus les temps qu'il faut pour passer sous le deuxième seuil ; elle s'entend au premier
    //     début de mesure qui suit.
    //   - Vingt coups sur le temps sur le mannequin n'ouvrent rien.
    //   - Un légendaire équipé ne change ni l'intensité ni ce que le plan a daté.
    //   - 60 s de pause ne changent rien, et la retombée reprend où elle en était ; le même temps sans pause la vide.
    //   - Le héros tombé, le morceau ne veut que sa première couche.
    //   - La salle nettoyée par la chute de son dernier pillard, l'intensité au maximum, retombe à 0 à l'image du
    //     nettoyage, et la première couche seule s'entend au premier début de mesure qui suit.
    // Les chiffres viennent des réglages livrés.
    public class IntensiteEnSceneTests
    {
        static readonly Vector3 AILLEURS = new Vector3(900, 0, -900);
        const int IMAGES_PAR_TEMPS = SalleLivreeEnEssai.IMAGES_PAR_TEMPS;
        // Le temps au milieu duquel le héros entre dans le cercle : la salle s'ouvre au temps suivant.
        const double TEMPS_DE_L_ENTREE = 8.5;
        // Les temps joués du combat : bien plus qu'il n'en faut aux vagues pour entrer et au héros pour les frapper.
        const int TEMPS_DU_COMBAT = 120;
        // Assez de vie pour que les coups des vagues ne fassent pas tomber le héros pendant le combat joué.
        const int VIE_DU_HEROS = 100000;
        // L'espace laissé entre le bord du héros et celui de sa cible quand il s'en approche, en mètres.
        const float ECART_M = 0.2f;
        // Le temps où les essais hors du combat commencent : le morceau a commencé, et le héros n'a rien fait.
        const int PREMIER_TEMPS = 4;
        // Les coups portés au mannequin.
        const int COUPS_SUR_LE_MANNEQUIN = 20;
        // Les cibles touchées qui montent l'intensité pour les essais de la pause et de l'équipement : assez pour ouvrir une
        // couche au-delà de la première sans les ouvrir toutes.
        const int CIBLES_TOUCHEES = 12;
        // Les temps passés en combat avant la pause : moins que le délai de la retombée.
        const int TEMPS_AVANT_LA_PAUSE = 2;
        const double PAUSE_S = 60;

        ReglagesDeLaSalle reglagesDeLaSalle;
        SalleLivreeEnEssai essai;
        ComboDuHeros combo;
        readonly List<Object> aDetruire = new List<Object>();
        readonly List<GesteDuHeros> gestes = new List<GesteDuHeros>();
        // Les cibles touchées par un coup du héros, hors le mannequin.
        int ennemisTouches;

        CouchesDuMorceau Plan => essai.Horloge.PlanDesCouches;
        ReglagesDesCouches Couches => essai.Horloge.couches;
        ControleDuHeros Heros => essai.Heros;
        float Dt => (float)(essai.DureeDUnTemps / IMAGES_PAR_TEMPS);

        // La salle livrée (ou celle du texte donné), son héros et son morceau, et un combo du héros sur ce morceau, aux
        // réglages des couches livrés.
        void Poser(string texte = null)
        {
            reglagesDeLaSalle = Object.Instantiate(PremierCoupTests.ReglagesLivres());
            essai = new SalleLivreeEnEssai(texte ?? PremierCoupTests.TexteLivre(), reglagesDeLaSalle, AILLEURS);
            Heros.reglages.pointsDeVie = VIE_DU_HEROS;
            Heros.UnGesteEstJuge += gestes.Add;
            Heros.UneCibleEstTouchee += cible => { if (!(cible is Mannequin)) ennemisTouches++; };

            var objet = new GameObject("Combo d'essai");
            aDetruire.Add(objet);
            combo = objet.AddComponent<ComboDuHeros>();
            combo.heros = Heros;
            combo.horloge = essai.Horloge;
            combo.reglages = Couches;
            combo.Brancher();
            Assert.That(Plan, Is.Not.Null, "le morceau de l'essai n'a pas de plan des couches : le test ne prouve rien");
        }

        [TearDown]
        public void Ranger()
        {
            Time.timeScale = 1f;
            essai?.Dispose();
            essai = null;
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
            if (reglagesDeLaSalle != null) Object.DestroyImmediate(reglagesDeLaSalle);
            gestes.Clear();
            ennemisTouches = 0;
        }

        // Une image au temps `t` : la salle et ses ennemis, puis `geste` (le geste du héros, s'il est dû), puis le héros d'une
        // image, puis le combo.
        void Image(double t, Action geste = null)
        {
            essai.Image(t);
            geste?.Invoke();
            Heros.Avancer(Dt);
            combo.Actualiser();
        }

        // Les images de `depuis` à `jusqua`, en temps, seize par temps.
        void Jouer(double depuis, double jusqua)
        {
            for (int i = 0; depuis + (double)i / IMAGES_PAR_TEMPS <= jusqua + 1e-9; i++) Image(depuis + (double)i / IMAGES_PAR_TEMPS);
        }

        static bool AuMilieuDUnTemps(double t) => Math.Abs(t - Math.Floor(t) - 0.5) < 1e-9;
        static bool SurUnTemps(double t) => Math.Abs(t - Math.Round(t)) < 1e-9;

        // Pose le héros au bord de `cible`, tourné vers elle : rend la direction de son coup, dans le plan du sol.
        Vector2 Approcher(Cible cible)
        {
            var ici = Heros.transform.position;
            var la = cible.transform.position;
            var vers = la - ici;
            vers.y = 0;
            if (vers.sqrMagnitude < 1e-6f) vers = Vector3.forward;
            vers.Normalize();
            var place = la - vers * (cible.Rayon + Heros.Corps.radius + ECART_M);
            place.y = essai.HauteurDuHeros;
            Heros.Placer(place);
            Physics.SyncTransforms();
            return new Vector2(vers.x, vers.z);
        }

        // L'ennemi touchable le plus proche du héros ; nul s'il n'y en a pas.
        ControleDeLEnnemi PlusProche() =>
            essai.Salle.Ennemis.Where(e => e != null && e.Touchable)
                .OrderBy(e => Vector3.Distance(e.transform.position, Heros.transform.position)).FirstOrDefault();

        // Ce que le combat a vu.
        sealed class Combat
        {
            public int Pressions;
            public int CouchesMaximales;
            public List<ChangementDeCouches> Changements;
        }

        // Le joueur scripté : il entre dans le cercle et lance la salle ; au milieu de chaque temps, hors du temps, il
        // s'approche de l'ennemi touchable le plus proche et l'attaque. `TEMPS_DU_COMBAT` temps après son entrée.
        Combat Combattre()
        {
            var combat = new Combat { CouchesMaximales = Plan.CouchesVoulues };
            essai.PlacerLeHerosDansLeCercle();
            Assert.That(essai.Salle.HerosDansLeCercle(), Is.True, "le héros n'est pas dans le cercle : il ne lance pas la salle");
            int images = TEMPS_DU_COMBAT * IMAGES_PAR_TEMPS;
            for (int i = 0; i < images; i++)
            {
                double t = TEMPS_DE_L_ENTREE + (double)i / IMAGES_PAR_TEMPS;
                Image(t, () =>
                {
                    if (!AuMilieuDUnTemps(t)) return;
                    var cible = PlusProche();
                    if (cible == null) return;
                    if (Heros.Commander(ActionDuHeros.Attaque, Approcher(cible))) combat.Pressions++;
                });
                combat.CouchesMaximales = Math.Max(combat.CouchesMaximales, Plan.CouchesVoulues);
            }
            combat.Changements = Plan.Changements.ToList();
            Assert.That(essai.Salle.VaguesParties, Is.GreaterThan(0), "aucune vague n'est entrée : le combat ne prouve rien");
            Assert.That(Heros.Tombe, Is.False, "le héros est tombé pendant le combat : le relevé ne dit que la chute");
            return combat;
        }

        // Rouge d'abord : des coups tous pressés hors du temps, sur les ennemis des vagues, ouvrent les quatre couches.
        [Test]
        public void DesCoupsHorsDuTempsOuvrentLesQuatreCouches()
        {
            Poser();
            var combat = Combattre();

            TestContext.WriteLine(combat.Pressions + " attaques, " + ennemisTouches + " ennemis touchés, intensité finale " + combo.Intensite.Valeur
                + " ; changements : " + string.Join(" ; ", combat.Changements));
            Assert.That(combat.Pressions, Is.GreaterThan(0), "le héros n'a attaqué personne : le combat ne prouve rien");
            Assert.That(gestes, Has.Count.EqualTo(combat.Pressions));
            Assert.That(gestes.TrueForAll(g => g.Juge), Is.True, "une attaque n'a pas été jugée : le tempo n'est pas éprouvé");
            Assert.That(gestes.Count(g => g.SurLeTemps), Is.EqualTo(0), "une attaque est partie sur le temps : la preuve n'est pas hors du temps");
            Assert.That(combo.Valeur, Is.EqualTo(0), "le combo est monté : une attaque était sur le temps");
            Assert.That(ennemisTouches, Is.GreaterThan(0), "aucun ennemi n'a été touché : le combat ne prouve rien");
            Assert.That(combat.CouchesMaximales, Is.EqualTo(Plan.NombreDeCouches), "des coups hors du temps n'ouvrent pas les quatre couches");
            Assert.That(combat.Changements.Select(c => c.Couches), Has.Member(Plan.NombreDeCouches), "le plan ne date jamais les quatre couches");
        }

        // Chaque changement que le plan a daté pendant le combat tombe au premier échantillon d'une mesure, et les couches
        // entendues y passent de l'ancienne valeur à la nouvelle.
        [Test]
        public void ChaqueChangementTombeAuPremierEchantillonDUneMesure()
        {
            Poser();
            var combat = Combattre();

            Assert.That(combat.Changements, Has.Count.GreaterThanOrEqualTo(Plan.NombreDeCouches - 1), "le combat n'a pas ouvert les couches une à une : le relevé ne prouve rien");
            var fautes = FautesDesChangements(combat.Changements);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        [Test]
        public void UnReleveSansChangementNeProuveRien()
        {
            Poser();
            Assert.Throws<InvalidOperationException>(() => FautesDesChangements(new List<ChangementDeCouches>()));
        }

        // Les échantillons d'une mesure, en décimal depuis le tempo, sans passer par le plan.
        decimal EchantillonsParMesure => Couches.tempsParMesure * 60m * essai.Horloge.Horloge.Frequence / (decimal)essai.Horloge.reglages.tempo;

        // Vrai si `s` est le premier échantillon d'une mesure : celui dont l'instant atteint son premier temps.
        bool EstUnDebutDeMesure(long s)
        {
            if (s < 0) return false;
            decimal parMesure = EchantillonsParMesure;
            long m = (long)Math.Round(s / (double)parMesure);
            for (long n = Math.Max(0, m - 1); n <= m + 1; n++)
                if ((long)decimal.Ceiling(n * parMesure) == s) return true;
            return false;
        }

        // Les changements qui ne tombent pas au premier échantillon d'une mesure, ou où les couches entendues ne passent pas
        // de la valeur d'avant à la nouvelle. Un relevé sans changement ne prouve rien : il lève.
        List<string> FautesDesChangements(IReadOnlyList<ChangementDeCouches> changements)
        {
            if (changements == null || changements.Count == 0) throw new InvalidOperationException("le relevé ne porte aucun changement de couches : il ne prouve rien");
            var fautes = new List<string>();
            foreach (var changement in changements)
            {
                long s = changement.Echantillon;
                if (!EstUnDebutDeMesure(s)) fautes.Add(changement + " : au milieu d'une mesure");
                if (Plan.CouchesEntendues(s) != changement.Couches) fautes.Add(changement + " : les couches entendues à cet échantillon sont " + Plan.CouchesEntendues(s));
                if (s > 0 && Plan.CouchesEntendues(s - 1) == changement.Couches) fautes.Add(changement + " : les couches entendues changent avant cet échantillon");
            }
            return fautes;
        }

        // Le délai, en temps, entre le maximum de l'intensité et la première couche seule, tiré des réglages : la retombée
        // attend son délai, puis retire son pas par temps jusqu'à passer sous le deuxième seuil.
        static int DelaiDepuisLeMaximum(ReglagesDesCouches c) =>
            c.tempsAvantLaRetombee + (int)Math.Ceiling((c.intensiteMaximale - c.seuils[1] + 1) / (double)c.retombeeParTemps);

        // Monte l'intensité au temps `t` de `n` cibles touchées, le morceau joué jusque-là.
        void ToucherAuTemps(double t, int n)
        {
            essai.Image(t);
            for (int k = 0; k < n; k++) combo.Signaler(EvenementDuCombat.CibleTouchee);
        }

        // Le héros immobile, depuis le maximum : le morceau ne veut plus que sa première couche au temps que le délai tiré
        // des réglages donne, pas avant, et la première couche seule s'entend au premier début de mesure strictement après
        // l'échantillon lu plus la marge, au plus une mesure plus la marge après ce temps.
        [Test]
        public void LeHerosImmobileIlNeRestePlusQueLaPremiereCoucheDansLeDelaiDesReglages()
        {
            Poser();
            essai.PlacerLeHerosAuDepart();
            var place = Heros.transform.position;
            Jouer(1, PREMIER_TEMPS - 1.0 / IMAGES_PAR_TEMPS);
            ToucherAuTemps(PREMIER_TEMPS, Couches.intensiteMaximale + 1);
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(Couches.intensiteMaximale), "l'intensité n'est pas au maximum : le délai ne se mesure pas depuis lui");
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(Plan.NombreDeCouches), "le maximum n'ouvre pas les quatre couches");

            int delai = DelaiDepuisLeMaximum(Couches);
            TestContext.WriteLine("délai tiré des réglages : " + delai + " temps");
            double premierTemps = -1;
            long lu = -1;
            double fin = PREMIER_TEMPS + delai + 2 * Couches.tempsParMesure;
            for (int i = 1; PREMIER_TEMPS + (double)i / IMAGES_PAR_TEMPS <= fin; i++)
            {
                double t = PREMIER_TEMPS + (double)i / IMAGES_PAR_TEMPS;
                Image(t);
                if (premierTemps < 0 && Plan.CouchesVoulues == 1)
                {
                    premierTemps = t;
                    lu = essai.Horloge.EchantillonsJoues;
                }
            }

            Assert.That(premierTemps, Is.GreaterThanOrEqualTo(0), "la première couche seule ne revient jamais");
            Assert.That(premierTemps, Is.GreaterThanOrEqualTo(PREMIER_TEMPS + delai - 1e-9), "la première couche seule revient avant le délai tiré des réglages");
            Assert.That(premierTemps, Is.LessThanOrEqualTo(PREMIER_TEMPS + delai + 1.0 / IMAGES_PAR_TEMPS + 1e-9), "la première couche seule revient après le délai tiré des réglages");
            var seule = Plan.Changements.LastOrDefault(c => c.Couches == 1 && c.Echantillon > lu);
            Assert.That(seule.Couches, Is.EqualTo(1), "le plan ne date pas la première couche seule");
            long mesure = Plan.Horloge.TempsEnCours(lu + Plan.Marge) / Plan.TempsParMesure + 1;
            Assert.That(seule.Echantillon, Is.EqualTo(Plan.PremierEchantillonDeLaMesure(mesure)), "la première couche seule n'est pas datée au premier début de mesure après l'échantillon lu plus la marge");
            Assert.That(EstUnDebutDeMesure(seule.Echantillon), Is.True, "la première couche seule tombe au milieu d'une mesure");
            Assert.That(seule.Echantillon - lu, Is.LessThanOrEqualTo((long)Math.Ceiling(EchantillonsParMesure) + Plan.Marge), "la première couche seule attend plus d'une mesure plus la marge");
            Assert.That(Vector3.Distance(Heros.transform.position, place), Is.LessThan(1e-3f), "le héros a bougé : il n'est plus immobile");
            Assert.That(essai.Salle.EnCombat, Is.False, "la salle s'est ouverte : des ennemis pourraient changer l'intensité");
        }

        // Pose le héros au bord du mannequin, du côté opposé au cercle de départ, pour qu'il ne lance pas la salle : rend la
        // direction de son coup, vers le mannequin.
        Vector2 ApprocherDuMannequin(Mannequin mannequin)
        {
            var la = mannequin.transform.position;
            var loinDuCercle = la - essai.DansLeCercle;
            loinDuCercle.y = 0;
            if (loinDuCercle.sqrMagnitude < 1e-6f) loinDuCercle = Vector3.back;
            loinDuCercle.Normalize();
            var place = la + loinDuCercle * (mannequin.Rayon + Heros.Corps.radius + ECART_M);
            place.y = essai.HauteurDuHeros;
            Heros.Placer(place);
            Physics.SyncTransforms();
            return new Vector2(-loinDuCercle.x, -loinDuCercle.z);
        }

        // Rouge d'abord : vingt coups pressés sur le temps contre le mannequin le touchent vingt fois et n'ouvrent rien. Sous
        // l'ancienne règle, vingt gestes justes montaient le combo jusqu'aux quatre couches.
        [Test]
        public void VingtCoupsSurLeMannequinNOuvrentRien()
        {
            Poser();
            essai.PlacerLeHerosAuDepart();
            var mannequin = essai.Mannequin;
            Assert.That(mannequin.Touchable, Is.True);
            Jouer(1, PREMIER_TEMPS - 1.0 / IMAGES_PAR_TEMPS);
            int pressions = 0;
            double t = PREMIER_TEMPS;
            for (int i = 0; pressions < COUPS_SUR_LE_MANNEQUIN && i < 4 * COUPS_SUR_LE_MANNEQUIN * IMAGES_PAR_TEMPS; i++)
            {
                t = PREMIER_TEMPS + (double)i / IMAGES_PAR_TEMPS;
                double ici = t;
                Image(t, () =>
                {
                    if (!SurUnTemps(ici)) return;
                    if (Heros.Commander(ActionDuHeros.Attaque, ApprocherDuMannequin(mannequin))) pressions++;
                });
            }
            // Le dernier coup a le temps de toucher, sans que le combo commence à s'éroder.
            Jouer(t + 1.0 / IMAGES_PAR_TEMPS, t + 1);

            Assert.That(pressions, Is.EqualTo(COUPS_SUR_LE_MANNEQUIN), "le héros n'a pas pressé vingt attaques");
            Assert.That(mannequin.CoupsRecus, Is.EqualTo(COUPS_SUR_LE_MANNEQUIN), "les coups ne touchent pas le mannequin : le test ne prouve rien");
            Assert.That(gestes.Count(g => g.SurLeTemps), Is.EqualTo(COUPS_SUR_LE_MANNEQUIN), "une attaque n'est pas sur le temps : sous l'ancienne règle, le test n'aurait rien ouvert non plus");
            Assert.That(combo.Valeur, Is.GreaterThanOrEqualTo(Couches.seuils[Couches.seuils.Length - 1]), "le combo n'a pas atteint le dernier seuil : le test ne prouve rien");
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(0), "le mannequin fait monter l'intensité");
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(1), "les coups sur le mannequin ouvrent une couche");
            Assert.That(Plan.Changements, Is.Empty, "les coups sur le mannequin font dater un changement de couches");
            Assert.That(essai.Salle.EnCombat, Is.False, "la salle s'est ouverte : le héros n'a pas frappé que le mannequin");
        }

        // Un légendaire équipé, l'intensité montée au-delà du deuxième seuil : ni l'intensité, ni les couches voulues, ni ce
        // que le plan a daté ne changent.
        [Test]
        public void UnLegendaireEquipeNeChangeNiLePlanNiLIntensite()
        {
            Poser();
            essai.PlacerLeHerosAuDepart();
            var porteur = new GameObject("Équipement d'essai");
            aDetruire.Add(porteur);
            var equipement = porteur.AddComponent<EquipementDuHeros>();
            equipement.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(equipement.Preparer(), Is.True, "le fichier d'objets du jeu est refusé : " + equipement.Refus);
            Heros.equipement = equipement;

            Jouer(1, PREMIER_TEMPS - 1.0 / IMAGES_PAR_TEMPS);
            ToucherAuTemps(PREMIER_TEMPS, CIBLES_TOUCHEES);
            Image(PREMIER_TEMPS + 1.0 / 3);
            int intensite = combo.Intensite.Valeur;
            int voulues = Plan.CouchesVoulues;
            var dates = Plan.Changements.ToList();
            Assert.That(voulues, Is.GreaterThan(1).And.LessThan(Plan.NombreDeCouches), "l'intensité n'ouvre pas une couche sans les ouvrir toutes : un changement ne se verrait pas");

            var legendaire = equipement.Butin.Objets.First(o => o.Rarete == Rarete.Legendaire);
            equipement.Echanger(legendaire.Emplacement, legendaire);
            Image(PREMIER_TEMPS + 1.0 / 3 + 1.0 / IMAGES_PAR_TEMPS);

            Assert.That(equipement.Porte(legendaire.Emplacement), Is.SameAs(legendaire), "le légendaire n'est pas porté : le test ne prouve rien");
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(intensite), "le légendaire change l'intensité");
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(voulues), "le légendaire change les couches voulues");
            Assert.That(Plan.Changements, Is.EqualTo(dates), "le légendaire fait dater un changement de couches");
        }

        // L'intensité montée, `TEMPS_AVANT_LA_PAUSE` temps de combat, puis la pause : rend le temps où elle s'ouvre.
        double MonterPuisAttendre()
        {
            essai.PlacerLeHerosAuDepart();
            Jouer(1, PREMIER_TEMPS - 1.0 / IMAGES_PAR_TEMPS);
            ToucherAuTemps(PREMIER_TEMPS, CIBLES_TOUCHEES);
            Jouer(PREMIER_TEMPS + 1.0 / IMAGES_PAR_TEMPS, PREMIER_TEMPS + TEMPS_AVANT_LA_PAUSE);
            Assert.That(TEMPS_AVANT_LA_PAUSE, Is.LessThan(Couches.tempsAvantLaRetombee), "la retombée commencerait avant la pause");
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(CIBLES_TOUCHEES * Couches.parCibleTouchee), "l'intensité n'est pas celle des cibles touchées");
            return PREMIER_TEMPS + TEMPS_AVANT_LA_PAUSE;
        }

        // Combat suspendu pendant 60 s d'horloge audio, lue image par image : l'intensité, les couches voulues et ce que le
        // plan a daté ne bougent pas ; à la reprise, la retombée attend le reste de son délai, puis reprend.
        [Test]
        public void SoixanteSecondesDePauseNeChangentRien()
        {
            Poser();
            double ouverture = MonterPuisAttendre();
            int intensite = combo.Intensite.Valeur;
            int voulues = Plan.CouchesVoulues;
            var dates = Plan.Changements.ToList();
            Assert.That(voulues, Is.GreaterThan(1), "l'intensité n'ouvre aucune couche : le test ne prouve rien");

            Heros.SuspendreLeCombat(true);
            double fin = ouverture + PAUSE_S / essai.DureeDUnTemps;
            double t = ouverture;
            for (; t <= fin; t += 0.5)
            {
                Image(t);
                Assert.That(combo.Intensite.Valeur, Is.EqualTo(intensite), "l'intensité bouge pendant la pause, au temps " + t);
            }
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(voulues), "les couches voulues changent pendant la pause");
            Assert.That(Plan.Changements, Is.EqualTo(dates), "la pause fait dater un changement de couches");

            // La reprise : la première image lue après elle tombe dans le temps `reprise` du morceau. Les temps de combat
            // repartent de celui où la pause s'est ouverte ; il restait `tempsAvantLaRetombee` − 2 temps de délai.
            Heros.SuspendreLeCombat(false);
            double reprise = Math.Floor(t);
            int reste = Couches.tempsAvantLaRetombee - TEMPS_AVANT_LA_PAUSE;
            Jouer(t, reprise + reste + 1 - 1.0 / IMAGES_PAR_TEMPS);
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(intensite), "la reprise fait payer la pause, ou la retombée reprend avant le reste de son délai");
            Jouer(reprise + reste + 1, reprise + reste + 2);
            Assert.That(combo.Intensite.Valeur, Is.LessThan(intensite), "après la pause, l'intensité ne retombe plus jamais");
        }

        // Le même temps passé sans pause vide l'intensité : la preuve du gel peut échouer.
        [Test]
        public void LeMemeTempsSansPauseVideLIntensite()
        {
            Poser();
            double ouverture = MonterPuisAttendre();
            double fin = ouverture + PAUSE_S / essai.DureeDUnTemps;
            for (double t = ouverture; t <= fin; t += 0.5) Image(t);
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(0), "soixante secondes sans rien ne vident pas l'intensité");
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(1));
        }

        // L'intensité au maximum, le héros tombe : le morceau ne veut que sa première couche, à l'image de la chute et
        // tant qu'il reste à terre.
        [Test]
        public void LeHerosTombeLaPremiereCoucheSeule()
        {
            Poser();
            essai.PlacerLeHerosAuDepart();
            Jouer(1, PREMIER_TEMPS - 1.0 / IMAGES_PAR_TEMPS);
            ToucherAuTemps(PREMIER_TEMPS, Couches.intensiteMaximale + 1);
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(Plan.NombreDeCouches), "le maximum n'ouvre pas les quatre couches : la chute ne se verrait pas");
            // Les quatre couches s'entendent avant la chute : la demande de la chute ne fait pas qu'effacer un changement
            // pas encore mixé.
            long quatre = Plan.Changements.Last(c => c.Couches == Plan.NombreDeCouches).Echantillon;
            double t = PREMIER_TEMPS;
            while (essai.Horloge.EchantillonsJoues <= quatre + Plan.Marge)
            {
                t += 1.0 / IMAGES_PAR_TEMPS;
                Image(t);
            }
            Assert.That(Plan.CouchesEntendues(essai.Horloge.EchantillonsJoues), Is.EqualTo(Plan.NombreDeCouches), "les quatre couches ne s'entendent pas avant la chute");

            Heros.Recevoir(Heros.PointsDeVie);
            Assert.That(Heros.Tombe, Is.True, "le héros ne tombe pas : le test ne prouve rien");
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(1), "le héros tombé, le morceau veut plus que sa première couche");
            long lu = essai.Horloge.EchantillonsJoues;

            Jouer(t + 1.0 / IMAGES_PAR_TEMPS, t + 2 * Couches.tempsParMesure);
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(1), "le héros à terre, une couche revient");
            Assert.That(Plan.Changements.Where(c => c.Echantillon > lu).Select(c => c.Couches), Is.EqualTo(new[] { 1 }),
                "le plan ne date pas la seule première couche après la chute");
            Assert.That(combo.Intensite.Valeur, Is.GreaterThanOrEqualTo(Couches.seuils[Couches.seuils.Length - 1]), "l'intensité retombe pendant que le combat est suspendu");
        }

        // La première salle jouée jusqu'à son dernier pillard, l'intensité au maximum et toutes les couches entendues : à
        // l'image où il tombe et nettoie la salle, l'intensité retombe à 0, et la première couche seule s'entend au premier
        // début de mesure qui suit. Sans la fin de salle, l'intensité serait encore au maximum à cette image.
        [Test]
        public void LaSalleNettoyeeAuMaximumNeLaisseQueLaPremiereCoucheAuDebutDeLaMesureSuivante()
        {
            Time.timeScale = 1f;
            Poser(PremiereSalleTests.TexteLivre());
            essai.Salle.Fin.Combo = combo;
            double pas = 1.0 / IMAGES_PAR_TEMPS;
            var releve = FinDeSalleTests.JouerJusquAuDernier(essai);
            Assert.That(releve.Fautes, Is.Empty, string.Join("\n", releve.Fautes.Take(20)));

            // L'intensité au maximum, et toutes les couches entendues avant que le dernier pillard tombe : la demande de la
            // salle nettoyée ne fait pas qu'effacer un changement pas encore mixé. Le combo est signalé à chaque image.
            double t = releve.Temps;
            for (int k = 0; k <= Couches.intensiteMaximale; k++) combo.Signaler(EvenementDuCombat.CibleTouchee);
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(Plan.NombreDeCouches), "le maximum n'ouvre pas toutes les couches : le test ne prouve rien");
            long toutes = Plan.Changements.Last(c => c.Couches == Plan.NombreDeCouches).Echantillon;
            for (int i = 0; essai.Horloge.EchantillonsJoues <= toutes + Plan.Marge; i++)
            {
                Assert.That(i, Is.LessThan(4 * Plan.TempsParMesure * IMAGES_PAR_TEMPS), "les couches ne s'entendent jamais toutes");
                FinDeSalleTests.Image(essai, t += pas);
                combo.Signaler(EvenementDuCombat.CibleTouchee);
            }
            Assert.That(Plan.CouchesEntendues(essai.Horloge.EchantillonsJoues), Is.EqualTo(Plan.NombreDeCouches), "toutes les couches ne s'entendent pas avant le nettoyage");
            Assert.That(essai.Salle.EnnemisVivants, Is.EqualTo(1), "il ne reste pas un seul pillard : le test ne prouve rien");
            Assert.That(essai.Salle.Etat, Is.Not.EqualTo(EtatDeLaSalle.Nettoyee), "la salle est nettoyée avant la chute du dernier pillard");
            long tempsDuSignal = essai.Horloge.Horloge.TempsEnCours(essai.Horloge.EchantillonsJoues);

            // Le témoin : sans la chute du dernier pillard, rien ne fait retomber l'intensité.
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(Couches.intensiteMaximale), "l'intensité n'est pas au maximum : le test ne prouve rien");
            combo.Actualiser();
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(Couches.intensiteMaximale), "l'intensité retombe avant le nettoyage");
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(Plan.NombreDeCouches), "les couches voulues changent avant le nettoyage");

            FinDeSalleTests.Abattre(essai, essai.Salle.Ennemis[0]);
            FinDeSalleTests.Image(essai, t += pas);
            Assert.That(essai.Salle.Etat, Is.EqualTo(EtatDeLaSalle.Nettoyee), "le dernier pillard abattu, la salle n'est pas nettoyée");
            long lu = essai.Horloge.EchantillonsJoues;
            long tempsDuNettoyage = essai.Horloge.Horloge.TempsEnCours(lu);
            Assert.That(tempsDuNettoyage - tempsDuSignal, Is.LessThan(combo.Intensite.Regles.TempsAvantLaRetombee),
                "le nettoyage vient après le délai de la retombée : sans la fin de salle, l'intensité serait déjà retombée");
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(0), "la salle nettoyée ne ramène pas l'intensité à 0");
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(1), "la salle nettoyée ne demande pas la première couche");

            var dernier = Plan.Changements.Last();
            long e = dernier.Echantillon;
            long m = Plan.ProchaineMesure(lu);
            Assert.That(dernier.Couches, Is.EqualTo(1), "le dernier changement du plan n'est pas la première couche seule");
            Assert.That(e, Is.EqualTo(Plan.PremierEchantillonDeLaMesure(m)), "la première couche seule n'est pas datée au premier début de mesure qui suit");
            Assert.That(e, Is.GreaterThan(lu + Plan.Marge), "la première couche seule est datée avant ce que le fil audio a pu mixer");
            Assert.That(Plan.CouchesEntendues(e - 1), Is.EqualTo(Plan.NombreDeCouches), "les couches changent avant le début de la mesure");
            Assert.That(Plan.CouchesEntendues(e), Is.EqualTo(1), "la première couche seule ne s'entend pas au début de la mesure");
            var horloge = essai.Horloge.Horloge;
            Assert.That(horloge.TempsEnCours(e), Is.EqualTo(m * Plan.TempsParMesure), "le changement ne tombe pas sur le premier échantillon d'un temps");
            Assert.That(horloge.TempsEnCours(e - 1), Is.EqualTo(m * Plan.TempsParMesure - 1), "le changement ne tombe pas sur le premier échantillon de son temps");
            Assert.That(Plan.Gain(1, e - 1), Is.EqualTo(1f), "la deuxième couche ne joue pas encore à fond avant le début de la mesure");
            if (Plan.Rampe <= 1) Assert.That(Plan.Gain(1, e), Is.EqualTo(0f), "la deuxième couche ne se tait pas d'un coup au début de la mesure");
            else Assert.That(Plan.Gain(1, e), Is.LessThan(1f), "la deuxième couche ne commence pas à se taire au début de la mesure");
        }
    }
}
