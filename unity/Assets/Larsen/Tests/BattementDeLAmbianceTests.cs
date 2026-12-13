using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using SourceAudioSimulee = Larsen.Tests.HorlogeDuMorceauTests.SourceAudioSimulee;

namespace Larsen.Tests
{
    // Le battement de l'ambiance, lu sur l'horloge audio simulée : une horloge par tampons entiers, lue à des images de
    // cadence fixe (30, 60 et 144 par seconde), sur le morceau des salles puis sur celui du boss. Le temps vrai se calcule
    // en décimal depuis le tempo de chaque morceau, sans passer par la carte que le battement lit : le sommet relevé tombe
    // sur chaque temps à une image près, rien ne bat avant le premier échantillon d'un morceau, et le battement ne dépasse
    // jamais son plafond. Le morceau des Orgues, choisi comme morceau du lieu après celui des salles, bat de même à son
    // tempo. Le contrôle des sommets sait échouer : sur un relevé vide, sur un battement en retard de deux images, et sur
    // le morceau du boss ou celui des Orgues jugés au tempo des salles.
    public class BattementDeLAmbianceTests
    {
        const int FREQUENCE = 48000;
        const int TAMPON = 256;
        // Ce que chaque morceau joue dans les relevés : assez pour une vingtaine de temps au moins.
        const double SECONDES_PAR_MORCEAU = 12;
        const int TEMPS_MIN_PAR_MORCEAU = 20;
        const double TOLERANCE = 1e-5;

        GameObject objet;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ReglagesDuMorceauEnSections boss;
        ReglagesDuMorceauEnSections orgues;
        ReglagesDeLAmbiance ambiance;
        SourceAudioSimulee source;

        // Une image du relevé : le morceau qui joue, ce que l'horloge audio dit joué, et le battement lu.
        struct Image
        {
            public int Morceau;
            public bool Commence;
            public long Echantillons;
            public long Temps;
            public float Amplitude;
        }

        // Le morceau des salles en scène, sur la sortie simulée ; `regler` change la copie des réglages de l'ambiance.
        HorlogeDuMorceau PoserLeMorceau(Action<ReglagesDeLAmbiance> regler = null)
        {
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();
            boss = SectionsEnSceneTests.BossLivre();
            ambiance = Object.Instantiate(ReglagesDeLAmbianceTests.ReglagesLivres());
            regler?.Invoke(ambiance);
            objet = new GameObject("Morceau d'essai", typeof(AudioSource));
            var horloge = objet.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            source = new SourceAudioSimulee(FREQUENCE, TAMPON);
            horloge.FabriqueDesSorties = (rang, audio) => new SortieDuMorceauSimulee(source, rang);
            Assert.That(horloge.Demarrer(source), Is.True);
            return horloge;
        }

        [TearDown]
        public void Ranger()
        {
            if (objet != null) Object.DestroyImmediate(objet);
            if (temps != null) Object.DestroyImmediate(temps);
            if (couches != null) Object.DestroyImmediate(couches);
            if (boss != null) Object.DestroyImmediate(boss);
            if (orgues != null) Object.DestroyImmediate(orgues);
            if (ambiance != null) Object.DestroyImmediate(ambiance);
        }

        // Joue `secondes` d'horloge audio à `imagesParSeconde` images régulières ; à chaque image, l'horloge se recale sur
        // la musique entendue, comme en jeu, puis le battement se lit.
        List<Image> Jouer(HorlogeDuMorceau horloge, int imagesParSeconde, double secondes)
        {
            var releve = new List<Image>();
            double pas = 1.0 / imagesParSeconde;
            int images = (int)Math.Ceiling(secondes * imagesParSeconde);
            for (int i = 0; i < images; i++)
            {
                source.Avancer(pas);
                horloge.Actualiser();
                bool commence = horloge.Commence;
                long echantillons = commence ? horloge.EchantillonsJoues : 0;
                releve.Add(new Image
                {
                    Morceau = horloge.NumeroDuMorceau,
                    Commence = commence,
                    Echantillons = echantillons,
                    Temps = commence ? horloge.Horloge.TempsEnCours(echantillons) : -1,
                    Amplitude = BattementDeLAmbiance.Amplitude(horloge, ambiance),
                });
            }
            return releve;
        }

        // Le morceau des salles, puis le changement vers celui du boss, chacun joué `SECONDES_PAR_MORCEAU`.
        List<Image> JouerLesDeuxMorceaux(int imagesParSeconde, double secondesParMorceau = SECONDES_PAR_MORCEAU, Action<ReglagesDeLAmbiance> regler = null)
        {
            var horloge = PoserLeMorceau(regler);
            var releve = Jouer(horloge, imagesParSeconde, secondesParMorceau);
            Assert.That(horloge.ChangerDeMorceau(boss), Is.True, "le morceau du boss ne part pas");
            releve.AddRange(Jouer(horloge, imagesParSeconde, secondesParMorceau));
            return releve;
        }

        double TempoDuMorceau(int numero) => numero == 0 ? temps.tempo : boss.tempo;

        // Pour chaque morceau du relevé, chaque temps k tombe à l'échantillon k × 60 × fréquence ÷ tempo, calculé en
        // décimal. La première image qui l'atteint doit porter le sommet du battement entre le milieu du temps précédent
        // et le temps suivant, à une image près, et ce sommet doit battre. Rend les fautes et le nombre de temps vus par
        // morceau ; un relevé sans aucun temps est une faute.
        static (List<string> fautes, Dictionary<int, int> vus) Sommets(List<Image> releve, Func<int, double> tempo, int frequence)
        {
            var fautes = new List<string>();
            var vus = new Dictionary<int, int>();
            foreach (var groupe in releve.Where(im => im.Commence).GroupBy(im => im.Morceau))
            {
                var images = groupe.ToList();
                decimal parTemps = 60m * frequence / (decimal)tempo(groupe.Key);
                long dernier = images[images.Count - 1].Echantillons;
                var premieres = new List<int>();
                for (long k = 0; k * parTemps <= dernier; k++)
                {
                    decimal echantillon = k * parTemps;
                    premieres.Add(images.FindIndex(im => im.Echantillons >= echantillon));
                }
                for (int k = 0; k < premieres.Count; k++)
                {
                    int debut = k == 0 ? 0 : (premieres[k - 1] + premieres[k] + 1) / 2;
                    int fin = k + 1 < premieres.Count ? premieres[k + 1] : images.Count;
                    int sommet = debut;
                    for (int i = debut; i < fin; i++)
                        if (images[i].Amplitude > images[sommet].Amplitude) sommet = i;
                    if (!(images[sommet].Amplitude > 0))
                        fautes.Add("morceau " + groupe.Key + " : le temps " + k + " ne bat pas");
                    else if (Math.Abs(sommet - premieres[k]) > 1)
                        fautes.Add("morceau " + groupe.Key + " : le sommet du temps " + k + " tombe à " + (sommet - premieres[k]) + " images du temps");
                }
                vus[groupe.Key] = premieres.Count;
            }
            if (vus.Values.Sum() == 0) fautes.Add("aucun temps relevé : le relevé ne prouve rien");
            return (fautes, vus);
        }

        // ------------------------------- le sommet sur le temps

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void LeSommetTombeSurLeTempsAUneImagePres(int imagesParSeconde)
        {
            var releve = JouerLesDeuxMorceaux(imagesParSeconde);

            var (fautes, vus) = Sommets(releve, TempoDuMorceau, FREQUENCE);

            Assert.That(fautes, Is.Empty, "à " + imagesParSeconde + " images par seconde :\n" + string.Join("\n", fautes));
            Assert.That(vus.Keys, Is.EquivalentTo(new[] { 0, 1 }), "les deux morceaux ne sont pas relevés");
            Assert.That(vus.Values, Is.All.GreaterThanOrEqualTo(TEMPS_MIN_PAR_MORCEAU), "trop peu de temps relevés pour prouver quelque chose");
        }

        // Le boss bat à son tempo dès son premier temps : jugé au tempo des salles, ses sommets ne tombent plus sur les
        // temps, ce qui prouve que le relevé distingue les deux tempos.
        [TestCase(60)]
        public void LeBattementSuitLeMorceauDuBossDesSonPremierTemps(int imagesParSeconde)
        {
            var releve = JouerLesDeuxMorceaux(imagesParSeconde);
            var duBoss = releve.Where(im => im.Morceau == 1).ToList();
            Assert.That(boss.tempo, Is.Not.EqualTo(temps.tempo), "les deux tempos sont égaux : le test ne prouve rien");

            var (fautes, vus) = Sommets(duBoss, _ => boss.tempo, FREQUENCE);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            Assert.That(vus[1], Is.GreaterThanOrEqualTo(TEMPS_MIN_PAR_MORCEAU));

            var premiere = duBoss.First(im => im.Commence);
            Assert.That(premiere.Temps, Is.EqualTo(0), "la première image du boss n'est pas sur son premier temps");
            Assert.That(premiere.Amplitude, Is.GreaterThan(0), "le premier temps du boss ne bat pas");

            var (auTempoDesSalles, _) = Sommets(duBoss, _ => temps.tempo, FREQUENCE);
            Assert.That(auTempoDesSalles, Is.Not.Empty, "le boss battrait aussi au tempo des salles : le relevé ne distingue rien");
        }

        // Le lieu des Orgues choisi après le morceau des salles : la lumière bat à leur tempo dès leur premier temps, chaque
        // sommet sur un temps à une image près ; jugés au tempo des salles, ces sommets ne tombent plus sur les temps.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void LeBattementSuitLeMorceauDesOrguesChoisiDesSonPremierTemps(int imagesParSeconde)
        {
            var horloge = PoserLeMorceau();
            orgues = Object.Instantiate(AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(MorceauDesOrguesTests.CHEMIN));
            Assert.That(orgues.tempo, Is.Not.EqualTo(temps.tempo), "les deux tempos sont égaux : le test ne prouve rien");
            var releve = Jouer(horloge, imagesParSeconde, SECONDES_PAR_MORCEAU);
            Assert.That(horloge.ChoisirLeMorceauDuLieu(orgues), Is.True, "le morceau des Orgues ne part pas");
            Assert.That(horloge.ReglagesEnSections, Is.SameAs(orgues));
            releve.AddRange(Jouer(horloge, imagesParSeconde, SECONDES_PAR_MORCEAU));

            var (fautes, vus) = Sommets(releve, numero => numero == 0 ? temps.tempo : orgues.tempo, FREQUENCE);
            Assert.That(fautes, Is.Empty, "à " + imagesParSeconde + " images par seconde :\n" + string.Join("\n", fautes));
            Assert.That(vus.Keys, Is.EquivalentTo(new[] { 0, 1 }), "les deux morceaux ne sont pas relevés");
            Assert.That(vus.Values, Is.All.GreaterThanOrEqualTo(TEMPS_MIN_PAR_MORCEAU), "trop peu de temps relevés pour prouver quelque chose");

            var desOrgues = releve.Where(im => im.Morceau == 1).ToList();
            var premiere = desOrgues.First(im => im.Commence);
            Assert.That(premiere.Temps, Is.EqualTo(0), "la première image des Orgues n'est pas sur leur premier temps");
            Assert.That(premiere.Amplitude, Is.GreaterThan(0), "le premier temps des Orgues ne bat pas");
            var (auTempoDesSalles, _) = Sommets(desOrgues, _ => temps.tempo, FREQUENCE);
            Assert.That(auTempoDesSalles, Is.Not.Empty, "les Orgues battraient aussi au tempo des salles : le relevé ne distingue rien");
        }

        // ------------------------------- les feux du décor

        static readonly int EMISSION = Shader.PropertyToID("_EmissionColor");

        // Un feu du décor des salles, posé loin, et l'ambiance de la salle qui le fait battre sur le morceau des salles : à
        // chaque image, l'ambiance s'applique, et la part dont la lumière du feu et l'émission de son rendu montent au-dessus de
        // la lueur au repos est relevée. Elles sont la même, celle du battement ; chaque sommet tombe sur un temps à une image
        // près, le premier temps de la mesure monte plus haut que les autres, et rien ne dépasse le plafond.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void LaLueurEtLaLumiereDUnFeuBattentSurChaqueTemps(int imagesParSeconde)
        {
            var horloge = PoserLeMorceau();
            var aDetruire = new List<Object>();
            var ambianteAvant = RenderSettings.ambientLight;
            try
            {
                var feu = AmbianceDeLAreneTests.PoserUnFeu(aDetruire, new Vector3(-700, -60, 700));
                var lumiere = new GameObject("Lumière d'essai").AddComponent<Light>();
                lumiere.type = LightType.Directional;
                aDetruire.Add(lumiere.gameObject);
                var a = new GameObject("Ambiance d'essai").AddComponent<AmbianceDeLArene>();
                aDetruire.Add(a.gameObject);
                a.reglages = ambiance;
                a.horloge = horloge;
                a.lumiere = lumiere;
                a.decorDesSalles = feu;

                var repos = ambiance.salle.lueurDuDecor;
                Assert.That(repos.r, Is.GreaterThan(0), "la lueur de la salle n'a pas de rouge : la part relevée ne se lit pas");
                var releve = new List<Image>();
                var ecarts = new List<string>();
                var bloc = new MaterialPropertyBlock();
                double pas = 1.0 / imagesParSeconde;
                int images = (int)Math.Ceiling(SECONDES_PAR_MORCEAU * imagesParSeconde);
                for (int i = 0; i < images; i++)
                {
                    source.Avancer(pas);
                    horloge.Actualiser();
                    a.Actualiser();
                    float parLaLumiere = feu.LumieresDesFeux[0].color.r / repos.r - 1;
                    feu.RendusDesFeux[0].GetPropertyBlock(bloc);
                    float parLEmission = bloc.GetColor(EMISSION).r / repos.r - 1;
                    if (Math.Abs(parLaLumiere - parLEmission) > 1e-4) ecarts.Add("image " + i + " : la lumière monte de " + parLaLumiere + ", l'émission de " + parLEmission);
                    if (Math.Abs(parLaLumiere - a.Battement) > 1e-4) ecarts.Add("image " + i + " : la lumière du feu monte de " + parLaLumiere + ", le battement vaut " + a.Battement);
                    bool commence = horloge.Commence;
                    long echantillons = commence ? horloge.EchantillonsJoues : 0;
                    releve.Add(new Image
                    {
                        Morceau = horloge.NumeroDuMorceau,
                        Commence = commence,
                        Echantillons = echantillons,
                        Temps = commence ? horloge.Horloge.TempsEnCours(echantillons) : -1,
                        Amplitude = parLaLumiere,
                    });
                }
                Assert.That(ecarts, Is.Empty, "le feu ne porte pas le battement :\n" + string.Join("\n", ecarts.Take(10)));

                var (fautes, vus) = Sommets(releve, TempoDuMorceau, FREQUENCE);
                Assert.That(fautes, Is.Empty, "à " + imagesParSeconde + " images par seconde, le feu :\n" + string.Join("\n", fautes));
                Assert.That(vus[0], Is.GreaterThanOrEqualTo(TEMPS_MIN_PAR_MORCEAU), "trop peu de temps relevés pour prouver quelque chose");

                Assert.That(releve.Max(im => im.Amplitude), Is.LessThanOrEqualTo(ambiance.amplitudeMaximale + 1e-4f), "le feu monte au-delà du plafond");
                var accentues = releve.Where(im => im.Commence && im.Temps >= 0 && im.Temps % ParMesure(im.Morceau) == 0).Select(im => im.Amplitude).ToList();
                var autres = releve.Where(im => im.Commence && im.Temps >= 0 && im.Temps % ParMesure(im.Morceau) != 0).Select(im => im.Amplitude).ToList();
                Assert.That(accentues, Is.Not.Empty, "aucun premier temps de mesure relevé : l'accent n'est pas éprouvé");
                Assert.That(accentues.Max(), Is.GreaterThan(autres.Max()), "le feu ne bat pas plus fort sur le premier temps de la mesure");
            }
            finally
            {
                foreach (var objet in aDetruire)
                    if (objet != null) Object.DestroyImmediate(objet);
                RenderSettings.ambientLight = ambianteAvant;
            }
        }

        // ------------------------------- avant le premier échantillon

        [TestCase(30)]
        [TestCase(144)]
        public void RienNeBatAvantLePremierEchantillon(int imagesParSeconde)
        {
            var releve = JouerLesDeuxMorceaux(imagesParSeconde);

            foreach (int morceau in new[] { 0, 1 })
            {
                var duMorceau = releve.Where(im => im.Morceau == morceau).ToList();
                var avant = duMorceau.TakeWhile(im => !im.Commence).ToList();
                Assert.That(avant, Is.Not.Empty, "morceau " + morceau + " : aucune image avant son premier échantillon, le test ne prouve rien");
                Assert.That(avant.Select(im => im.Amplitude), Is.All.EqualTo(0f), "morceau " + morceau + " : la lumière bat avant le premier échantillon");
                var premiere = duMorceau.First(im => im.Commence);
                Assert.That(premiere.Amplitude, Is.GreaterThan(0), "morceau " + morceau + " : le premier temps ne bat pas dès qu'il s'entend");
            }
        }

        [Test]
        public void SansMorceauQuiJoueRienNeBat()
        {
            PoserLeMorceau();
            var muet = new GameObject("Morceau muet", typeof(AudioSource)).AddComponent<HorlogeDuMorceau>();
            try
            {
                muet.reglages = temps;
                Assert.That(muet.Joue, Is.False);
                Assert.That(BattementDeLAmbiance.Amplitude(muet, ambiance), Is.EqualTo(0));
                Assert.That(BattementDeLAmbiance.Amplitude((HorlogeDuMorceau)null, ambiance), Is.EqualTo(0));
            }
            finally
            {
                Object.DestroyImmediate(muet.gameObject);
            }
        }

        // ------------------------------- l'accent et le plafond

        // Pile sur chaque temps, le battement vaut l'amplitude, et l'amplitude accentuée au premier temps de la mesure ;
        // au bout de sa durée, il est revenu au repos.
        [Test]
        public void LePremierTempsDeLaMesurePorteLAccent()
        {
            var horloge = PoserLeMorceau();
            int parMesure = BattementDeLAmbiance.TempsParMesure(horloge);
            Assert.That(parMesure, Is.EqualTo(couches.tempsParMesure), "la mesure du morceau des salles n'est pas celle des couches");
            Assert.That(parMesure, Is.GreaterThan(1), "une mesure d'un temps ne distingue pas le premier");
            decimal parTemps = 60m * FREQUENCE / (decimal)temps.tempo;
            float accentuee = Mathf.Min(ambiance.amplitudeDuBattement * (1 + ambiance.accentDeLaMesure), ambiance.amplitudeMaximale);
            Assert.That(accentuee, Is.GreaterThan(ambiance.amplitudeDuBattement), "l'asset n'a pas d'accent : le test ne prouve rien");

            for (int k = 0; k < 3 * parMesure; k++)
            {
                long surLeTemps = (long)Math.Ceiling(k * parTemps);
                float attendue = k % parMesure == 0 ? accentuee : ambiance.amplitudeDuBattement;
                Assert.That(BattementDeLAmbiance.Amplitude(horloge.Horloge, surLeTemps, parMesure, ambiance), Is.EqualTo(attendue).Within(TOLERANCE), "pile sur le temps " + k);
                long auRepos = (long)Math.Ceiling(k * parTemps + parTemps * (decimal)ambiance.dureeDuBattement);
                Assert.That(BattementDeLAmbiance.Amplitude(horloge.Horloge, auRepos, parMesure, ambiance), Is.EqualTo(0), "au bout du battement du temps " + k);
            }
            Assert.That(BattementDeLAmbiance.Amplitude(horloge.Horloge, -1, parMesure, ambiance), Is.EqualTo(0), "avant le premier échantillon");
        }

        // Sur une minute de jeu, salles puis boss, le battement lu ne dépasse jamais `amplitudeMaximale`, et le relevé
        // contient bien des premiers temps de mesure accentués.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void LAmplitudeNeDepasseJamaisLePlafond(int imagesParSeconde)
        {
            var releve = JouerLesDeuxMorceaux(imagesParSeconde, 30);
            Assert.That(releve.Count(im => im.Commence), Is.GreaterThanOrEqualTo(55 * imagesParSeconde), "le relevé ne couvre pas une minute de jeu");

            float pire = releve.Max(im => im.Amplitude);
            Assert.That(pire, Is.LessThanOrEqualTo(ambiance.amplitudeMaximale), "le battement dépasse son plafond");

            var accentues = releve.Where(im => im.Commence && im.Temps >= 0 && im.Temps % ParMesure(im.Morceau) == 0).Select(im => im.Amplitude).ToList();
            var autres = releve.Where(im => im.Commence && im.Temps >= 0 && im.Temps % ParMesure(im.Morceau) != 0).Select(im => im.Amplitude).ToList();
            Assert.That(accentues.Max(), Is.GreaterThan(autres.Max()), "aucun premier temps de mesure accentué n'est relevé : le plafond n'est pas éprouvé");
        }

        int ParMesure(int morceau) => morceau == 0 ? couches.tempsParMesure : boss.tempsParMesure;

        // Le plafond mord : abaissé à l'amplitude d'un temps ordinaire, sous l'amplitude accentuée, il est atteint aux
        // premiers temps de la mesure et jamais dépassé, sur les deux morceaux.
        [Test]
        public void LePlafondMordQuandLAccentLeDepasse()
        {
            float plafond = 0;
            var releve = JouerLesDeuxMorceaux(60, SECONDES_PAR_MORCEAU, r =>
            {
                plafond = r.amplitudeDuBattement;
                r.amplitudeMaximale = plafond;
            });
            Assert.That(ambiance.amplitudeDuBattement * (1 + ambiance.accentDeLaMesure), Is.GreaterThan(plafond), "l'accent ne dépasse pas le plafond abaissé : le test ne prouve rien");

            foreach (int morceau in new[] { 0, 1 })
            {
                float pire = releve.Where(im => im.Commence && im.Morceau == morceau).Max(im => im.Amplitude);
                Assert.That(pire, Is.EqualTo(plafond).Within(TOLERANCE), "morceau " + morceau + " : le plafond abaissé n'est pas atteint, ou il est dépassé");
            }
        }

        // ------------------------------- le contrôle sait échouer

        [Test]
        public void UnReleveSansAucunTempsEchoue()
        {
            var (vide, _) = Sommets(new List<Image>(), _ => 120, FREQUENCE);
            Assert.That(vide, Has.Some.Contains("aucun temps"), "un relevé vide passe");

            var avantLeDepart = new List<Image> { new Image { Morceau = 0, Commence = false, Temps = -1 } };
            var (muet, _) = Sommets(avantLeDepart, _ => 120, FREQUENCE);
            Assert.That(muet, Has.Some.Contains("aucun temps"), "un relevé d'avant le premier échantillon passe");
        }

        [Test]
        public void UnBattementEnRetardDeDeuxImagesEstVu()
        {
            var releve = JouerLesDeuxMorceaux(60);
            var enRetard = new List<Image>(releve);
            for (int i = enRetard.Count - 1; i >= 2; i--)
            {
                var im = enRetard[i];
                im.Amplitude = releve[i - 2].Amplitude;
                enRetard[i] = im;
            }
            var (fautes, _) = Sommets(enRetard, TempoDuMorceau, FREQUENCE);
            Assert.That(fautes, Is.Not.Empty, "un battement en retard de deux images n'est pas vu");
        }
    }
}
