using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le butin sur le seuil.
    //   - Les données que le jeu livre : le fichier d'objets, lu par le cœur, porte les neuf objets sans effet, un de chaque
    //     rareté par emplacement, et l'asset des réglages n'a aucun champ laissé à 0, un élément par rareté dans ses
    //     tableaux.
    //   - Le morceau : un vrai héros, son combo et ce qu'il porte, sur une horloge audio posée par le test, loin de
    //     l'arène. Le plafond des couches suit l'équipement à l'image de l'échange, et l'aperçu du nouveau plafond part au
    //     premier début de mesure après l'échantillon lu plus la marge, puis revient au combo après les mesures d'aperçu.
    //     Les références se tirent des données livrées et des débuts de mesure que le plan calcule.
    public class ButinSurLeSeuilTests
    {
        public const string CHEMIN_DES_REGLAGES = "Assets/Larsen/Butin/ReglagesDuButin.asset";
        public const string CHEMIN_DES_OBJETS = "Assets/Larsen/Butin/ObjetsDuJeu.txt";

        static Butin LireLeFichierDuJeu()
        {
            var texte = AssetDatabase.LoadAssetAtPath<TextAsset>(CHEMIN_DES_OBJETS);
            Assert.That(texte, Is.Not.Null, "le fichier d'objets du jeu n'est pas à " + CHEMIN_DES_OBJETS);
            Butin butin = null;
            Assert.DoesNotThrow(() => butin = Butin.Lire(texte.text), "le cœur refuse le fichier d'objets du jeu");
            return butin;
        }

        [Test]
        public void LeFichierDuJeuPorteNeufObjetsSansEffet()
        {
            Butin butin = LireLeFichierDuJeu();
            var raretes = Enum.GetValues(typeof(Rarete)).Cast<Rarete>().ToList();

            Assert.That(butin.Emplacements, Has.Count.EqualTo(3), "le fichier du jeu n'a pas trois emplacements : " + string.Join(", ", butin.Emplacements));
            Assert.That(butin.Objets, Has.Count.EqualTo(butin.Emplacements.Count * raretes.Count),
                "il faut un objet de chaque rareté par emplacement : " + string.Join(", ", butin.Objets.Select(o => o.Nom)));
            Assert.That(butin.Objets, Has.Count.EqualTo(9), "le fichier du jeu n'a pas neuf objets");
            Assert.That(butin.CouchesSansObjet, Is.EqualTo(2), "le fichier du jeu ne donne pas deux couches sans objet");

            foreach (Rarete rarete in raretes)
            {
                var deCetteRarete = butin.Objets.Where(o => o.Rarete == rarete).ToList();
                Assert.That(deCetteRarete, Has.Count.EqualTo(butin.Emplacements.Count),
                    "le fichier du jeu n'a pas un objet « " + Butin.Nom(rarete) + " » par emplacement : " + string.Join(", ", deCetteRarete.Select(o => o.Nom)));
            }
            foreach (string emplacement in butin.Emplacements)
            {
                foreach (Rarete rarete in raretes)
                {
                    int combien = butin.Objets.Count(o => o.Emplacement == emplacement && o.Rarete == rarete);
                    Assert.That(combien, Is.EqualTo(1), "l'emplacement « " + emplacement + " » n'a pas exactement un objet « " + Butin.Nom(rarete) + " »");
                }
            }
            foreach (Objet objet in butin.Objets)
            {
                Assert.That(objet.Couches, Is.EqualTo((int)objet.Rarete),
                    "« " + objet.Nom + " » (" + Butin.Nom(objet.Rarete) + ") ne rend pas " + (int)objet.Rarete + " couche(s)");
                Assert.That(objet.Effet, Is.Null, "« " + objet.Nom + " » porte un effet : le fichier du jeu n'en a aucun");
            }
        }

        [Test]
        public void LAssetDuButinEstEntierementRegle()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(CHEMIN_DES_REGLAGES);
            Assert.That(asset, Is.Not.Null, "les réglages du butin ne sont pas à " + CHEMIN_DES_REGLAGES);
            var champs = typeof(ReglagesDuButin).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int)).ToList();
            Assert.That(champs, Is.Not.Empty, "aucun champ lu : le contrôle ne prouve rien");
            var nonRegles = champs.Where(f => !(Convert.ToDouble(f.GetValue(asset)) > 0)).Select(f => f.Name).ToList();
            Assert.That(nonRegles, Is.Empty, "champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));

            int raretes = Enum.GetValues(typeof(Rarete)).Length;
            Assert.That(asset.couleursDesRaretes, Has.Length.EqualTo(raretes), "une couleur par rareté");
            Assert.That(asset.frequencesDesRaretes, Has.Length.EqualTo(raretes), "une fréquence par rareté");
            Assert.That(asset.frequencesDesRaretes, Is.All.GreaterThan(0f), "une rareté n'a pas de note");
            Assert.That(asset.couleursDesRaretes.Select(c => c.a), Is.All.GreaterThan(0f), "la couleur d'une rareté est transparente");

            Assert.That(asset.couleurDuFondDeLaCarte.a, Is.GreaterThan(0f), "le fond de la carte est transparent");
            Assert.That(asset.couleurDuTexteDeLaCarte.a, Is.GreaterThan(0f), "le texte de la carte est transparent");
            Assert.That(asset.couleurDUneCaseVide.a, Is.GreaterThan(0f), "une case vide est transparente");
        }

        // ------------------------------- le morceau

        static readonly Vector3 AILLEURS = new Vector3(-300, 0, -300);
        // Le temps du morceau où les gestes commencent : assez loin du départ pour que rien ne tombe avant.
        const int PREMIER_TEMPS = 8;
        // Les images lues par temps quand le test fait passer le morceau.
        const int IMAGES_PAR_TEMPS = 4;
        // Les pressions de la mesure de l'écart, et les temps entre deux : assez pour que l'aperçu de l'une soit fini et
        // entendu avant la suivante.
        const int PRESSIONS = 200;
        const int TEMPS_ENTRE_DEUX_PRESSIONS = 20;
        // La part d'une mesure dont chaque pression avance sur la précédente : irrationnelle, pour que les pressions se
        // répartissent sur toute la mesure.
        static readonly double PAS_DANS_LA_MESURE = (Math.Sqrt(5) - 1) / 2;

        // Une horloge audio arrêtée, que le test pose où il veut.
        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence { get; }
            public SourceAudioPosee(int frequence) { Frequence = frequence; }
        }

        ReglagesDuHeros reglagesDuHeros;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        ComboDuHeros combo;
        EquipementDuHeros equipement;
        SourceAudioPosee source;
        readonly List<GameObject> poses = new List<GameObject>();
        int gestes;

        double DureeDUnTemps => 60.0 / temps.tempo;
        CouchesDuMorceau Plan => horloge.PlanDesCouches;
        Butin Butin => equipement.Butin;

        void Poser()
        {
            reglagesDuHeros = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();

            var heros = Poser(new GameObject("Héros d'essai"));
            controle = heros.AddComponent<ControleDuHeros>();
            controle.reglages = reglagesDuHeros;
            controle.Placer(AILLEURS + Vector3.up);
            controle.UnGesteEstJuge += _ => gestes++;

            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            // L'horloge audio est posée par le test, sans musique entendue : des sources qui ne jouent pas, pour que le
            // recalage ne la ramène pas sur la position d'une vraie source.
            horloge.FabriqueDesSorties = (c, audio) => new SortieMuette();
            source = new SourceAudioPosee(48000) { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            Assert.That(Plan, Is.Not.Null, "le morceau n'a pas de plan des couches : le test ne prouve rien");
            controle.horloge = horloge;

            equipement = Poser(new GameObject("Équipement d'essai")).AddComponent<EquipementDuHeros>();
            equipement.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(CHEMIN_DES_OBJETS);
            Assert.That(equipement.Preparer(), Is.True, "le fichier d'objets du jeu est refusé : " + equipement.Refus);

            combo = Poser(new GameObject("Combo d'essai")).AddComponent<ComboDuHeros>();
            combo.heros = controle;
            combo.horloge = horloge;
            combo.reglages = couches;
            combo.equipement = equipement;
            combo.Brancher();
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            gestes = 0;
            foreach (var reglage in new Object[] { reglagesDuHeros, temps, couches })
                if (reglage != null) Object.DestroyImmediate(reglage);
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        // Pose l'horloge audio au temps `t` du morceau, qui peut tomber entre deux temps.
        void PoserLHorloge(double t) => source.TempsDsp = horloge.Depart + t * DureeDUnTemps;

        // Fait passer le morceau de `depuis` à `jusqua`, en temps, image par image : le combo lit chaque image.
        void Jouer(double depuis, double jusqua)
        {
            for (double t = depuis; t < jusqua; t += 1.0 / IMAGES_PAR_TEMPS)
            {
                PoserLHorloge(t);
                combo.Actualiser();
            }
            PoserLHorloge(jusqua);
            combo.Actualiser();
        }

        // `n` dashs pressés pile sur les temps, à partir du temps `premier`, chacun mené jusqu'au bout.
        void GestesJustes(int n, long premier = PREMIER_TEMPS)
        {
            for (int i = 0; i < n; i++)
            {
                PoserLHorloge(premier + i);
                Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash ne part pas");
                controle.Avancer(reglagesDuHeros.dureeDuDash * 2);
                combo.Actualiser();
            }
        }

        Objet UnRare() => Butin.Objets.First(o => o.Rarete == Rarete.Rare);

        // Le nombre de seuils que `valeur` atteint : les couches que le combo ouvrirait sans plafond.
        int SeuilsAtteints(int valeur) => couches.seuils.Count(s => s <= valeur);

        // Le premier échantillon du premier début de mesure strictement après `echantillon` plus la marge du plan.
        long PremierDebutDeMesureApres(long echantillon)
        {
            long mesure = Plan.Horloge.TempsEnCours(echantillon + Plan.Marge) / Plan.TempsParMesure + 1;
            return Plan.PremierEchantillonDeLaMesure(mesure);
        }

        // La mesure qui commence à `echantillon`, qui doit être un premier échantillon de mesure.
        long MesureQuiCommenceA(long echantillon)
        {
            long mesure = Plan.Horloge.TempsEnCours(echantillon) / Plan.TempsParMesure;
            Assert.That(Plan.PremierEchantillonDeLaMesure(mesure), Is.EqualTo(echantillon), "le changement ne tombe pas sur le premier échantillon d'une mesure");
            return mesure;
        }

        // Les changements que le plan a datés après l'échantillon `pression`.
        List<ChangementDeCouches> ChangementsApres(long pression) => Plan.Changements.Where(c => c.Echantillon > pression).ToList();

        // Sans objet, le plafond est celui des couches sans objet du fichier : à combo 12, qui atteindrait la troisième
        // couche, le morceau n'en veut que deux.
        [Test]
        public void AComboDouzeSansObjetLePlanVeutLePlafondDeDeuxCouches()
        {
            Poser();
            GestesJustes(12);

            Assert.That(combo.Valeur, Is.EqualTo(12));
            int plafond = Math.Min(Butin.CouchesSansObjet, couches.couchesDisponibles);
            Assert.That(plafond, Is.EqualTo(2), "sans objet, le plafond n'est pas de deux couches");
            Assert.That(SeuilsAtteints(combo.Valeur), Is.GreaterThan(plafond), "le combo n'atteint pas de seuil au-delà du plafond : le test ne prouve rien");
            Assert.That(combo.Plafond, Is.EqualTo(plafond), "le plafond du combo ne suit pas l'équipement vide");
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(plafond), "le morceau ouvre une couche que le plafond n'ouvre pas");
        }

        // Un rare équipé à l'échantillon s, à combo 12 : le plafond passe à trois à l'image de l'échange, et le plan date
        // les trois couches au premier début de mesure après s plus la marge. Ni le combo, ni ses temps avant l'érosion,
        // ni l'ultime ne bougent, et aucun geste n'est jugé.
        [Test]
        public void UnRareEquipeEstDateAuPremierDebutDeMesureApresLaMarge()
        {
            Poser();
            GestesJustes(12);
            // Un temps et un tiers après le dernier geste, avant que l'érosion commence, en milieu de mesure.
            PoserLHorloge(PREMIER_TEMPS + 12 + 1.0 / 3);
            combo.Actualiser();
            int valeur = combo.Valeur;
            int avantLErosion = combo.TempsAvantLErosion;
            int charge = controle.Automate.ChargeDeLUltime;
            int juges = gestes;
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(2));

            var rare = UnRare();
            Assert.That(equipement.Echanger(rare.Emplacement, rare), Is.Null, "l'emplacement n'était pas vide");
            long s = horloge.EchantillonsJoues;

            int plafond = Math.Min(Butin.CouchesSansObjet + rare.Couches, couches.couchesDisponibles);
            Assert.That(plafond, Is.EqualTo(3));
            Assert.That(combo.Plafond, Is.EqualTo(plafond), "le plafond ne suit pas l'équipement à l'image de l'échange");
            var apres = ChangementsApres(s);
            Assert.That(apres, Is.Not.Empty, "le plan n'a rien daté après l'échange");
            Assert.That(apres[0], Is.EqualTo(new ChangementDeCouches(PremierDebutDeMesureApres(s), plafond)),
                "les couches du rare ne sont pas datées au premier début de mesure après l'échantillon lu plus la marge");

            Assert.That(combo.Valeur, Is.EqualTo(valeur), "équiper change le combo");
            Assert.That(combo.TempsAvantLErosion, Is.EqualTo(avantLErosion), "équiper repousse ou avance l'érosion");
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(charge), "équiper charge l'ultime");
            Assert.That(gestes, Is.EqualTo(juges), "équiper est jugé comme un geste");
        }

        // À combo nul, l'échange fait entendre l'aperçu : le plafond au premier début de mesure après s plus la marge, puis
        // la première couche exactement les mesures d'aperçu du fichier plus tard, et rien d'autre.
        [Test]
        public void AComboNulLApercuDateLePlafondPuisLaPremiereCoucheExactementDeuxMesuresPlusTard()
        {
            Poser();
            Jouer(0, PREMIER_TEMPS + 0.6);
            Assert.That(combo.Valeur, Is.EqualTo(0));
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(1), "à combo nul, le morceau ne joue pas sa seule première couche");

            var rare = UnRare();
            equipement.Echanger(rare.Emplacement, rare);
            long s = horloge.EchantillonsJoues;
            Jouer(PREMIER_TEMPS + 0.6, PREMIER_TEMPS + 0.6 + (Butin.MesuresDApercu + 2) * couches.tempsParMesure);

            Assert.That(Butin.MesuresDApercu, Is.EqualTo(2), "le fichier du jeu ne donne pas deux mesures d'aperçu");
            int plafond = combo.Plafond;
            Assert.That(plafond, Is.EqualTo(3));
            var apres = ChangementsApres(s);
            Assert.That(apres, Has.Count.EqualTo(2), "l'aperçu ne date pas exactement deux changements : " + string.Join(" ; ", apres));
            long debut = PremierDebutDeMesureApres(s);
            Assert.That(apres[0], Is.EqualTo(new ChangementDeCouches(debut, plafond)), "le plafond n'est pas daté au premier début de mesure après la marge");
            long mesure = MesureQuiCommenceA(debut);
            Assert.That(apres[1], Is.EqualTo(new ChangementDeCouches(Plan.PremierEchantillonDeLaMesure(mesure + Butin.MesuresDApercu), 1)),
                "la première couche ne revient pas exactement " + Butin.MesuresDApercu + " mesures après le début de l'aperçu");
        }

        // Sur 200 échanges à des instants répartis sur toute la mesure, à combo nul, en alternant un rare et rien à sa
        // place : le premier changement daté après chaque pression porte le nouveau plafond, tombe au premier début de
        // mesure après la marge, et jamais plus d'une mesure plus la marge après la pression. Un relevé vide échoue.
        [Test]
        public void LEcartEntreLaPressionEtLePremierChangementNeDepassePasUneMesurePlusLaMarge()
        {
            Poser();
            var rare = UnRare();
            double uneMesure = couches.tempsParMesure * DureeDUnTemps * Plan.Horloge.Frequence;
            long borne = (long)Math.Ceiling(uneMesure) + Plan.Marge;
            var ecarts = new List<long>();
            double lu = 0;
            for (int i = 0; i < PRESSIONS; i++)
            {
                double part = (i * PAS_DANS_LA_MESURE) % 1;
                double instant = PREMIER_TEMPS + i * TEMPS_ENTRE_DEUX_PRESSIONS + part * couches.tempsParMesure;
                Jouer(lu, instant);
                lu = instant;
                Assert.That(Plan.CouchesVoulues, Is.EqualTo(1), "avant la pression " + i + ", l'aperçu précédent n'est pas fini");

                equipement.Echanger(rare.Emplacement, i % 2 == 0 ? rare : null);
                long s = horloge.EchantillonsJoues;
                var apres = ChangementsApres(s);
                Assert.That(apres, Is.Not.Empty, "la pression " + i + " n'a rien daté");
                Assert.That(apres[0].Couches, Is.EqualTo(combo.Plafond), "la pression " + i + " ne fait pas entendre le nouveau plafond");
                Assert.That(apres[0].Echantillon, Is.EqualTo(PremierDebutDeMesureApres(s)), "la pression " + i + " n'est pas datée au premier début de mesure après la marge");
                ecarts.Add(apres[0].Echantillon - s);
            }

            Assert.That(ecarts, Has.Count.EqualTo(PRESSIONS), "le relevé n'a pas toutes ses pressions");
            Assert.That(ecarts.Max(), Is.LessThanOrEqualTo(borne), "une pression attend plus d'une mesure plus la marge");
            Assert.That(ecarts.Min(), Is.GreaterThan(Plan.Marge), "un changement tombe avant ce que le fil audio a pu mixer");
            Assert.That(ecarts.Max() - ecarts.Min(), Is.GreaterThan(uneMesure / 2), "les pressions ne se répartissent pas sur la mesure : le relevé ne prouve rien");
        }

        // L'équipement vidé ramène le plafond de départ et arrête l'aperçu en cours : le plafond perdu ne se rouvre pas.
        [Test]
        public void LEquipementVideRameneLePlafondDeDepartEtArreteLApercu()
        {
            Poser();
            Jouer(0, PREMIER_TEMPS + 0.6);
            var rare = UnRare();
            equipement.Echanger(rare.Emplacement, rare);
            Assert.That(combo.Plafond, Is.EqualTo(3));
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(3), "l'échange ne demande pas l'aperçu");

            equipement.Vider();
            Assert.That(combo.Plafond, Is.EqualTo(Butin.CouchesSansObjet), "le plafond ne revient pas aux couches sans objet");
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(1), "l'aperçu d'un équipement perdu continue");
            Assert.That(equipement.Porte(rare.Emplacement), Is.Null);
            Assert.That(equipement.PremierTirage, Is.True, "la tentative suivante n'a pas son premier tirage");
        }
    }
}
