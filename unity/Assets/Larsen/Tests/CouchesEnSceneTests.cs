using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using SourceAudioSimulee = Larsen.Tests.HorlogeDuMorceauTests.SourceAudioSimulee;

namespace Larsen.Tests
{
    // Le morceau en quatre couches, en scène. Les quatre sources partent ensemble et ne s'arrêtent jamais : après cinq
    // minutes, pause comprise, elles jouent le même échantillon de leur clip, et c'est celui que le gain de chacune
    // calcule sur l'horloge audio. Le gain d'une couche ne change d'état qu'au premier échantillon d'une mesure.
    // La sortie audio est simulée : une horloge audio qui avance par tampons entiers, lue à des images irrégulières, et
    // des sources qui jouent leur clip en boucle depuis leur départ, que la pause fige. Le fil audio applique les gains
    // à chaque tampon mixé, avant que le jeu lise l'horloge. Deux fautes sont vues, une couche partie une image plus tard
    // et un clip plus long d'un échantillon : le contrôle sait échouer.
    public class CouchesEnSceneTests
    {
        public const string CHEMIN_DES_COUCHES = "Assets/Larsen/Musique/ReglagesDesCouches.asset";

        const double CINQ_MINUTES_S = 300;
        // Les durées des images, en millisecondes, jouées en boucle : de 7 à 33 ms, irrégulières.
        static readonly double[] IMAGES_MS = { 16.7, 7, 33, 11, 25, 16.7, 9, 31, 14, 20, 8.3 };
        // La pause du jeu : les sources se figent pendant que l'horloge audio avance.
        const double DEBUT_DE_LA_PAUSE_S = 150;
        const double DUREE_DE_LA_PAUSE_S = 1.3;
        // Le joueur scripté, en temps du morceau : sur chaque cycle, il joue juste les premiers temps, reçoit un coup à
        // chacun des temps de `COUPS`, puis laisse le combo s'éroder. Le combo traverse ainsi les quatre seuils, montant
        // et retombant.
        const int CYCLE = 50;
        const int TEMPS_JOUES = 22;
        static readonly int[] COUPS = { 24, 26 };
        // Une image à soixante par seconde : le retard de la couche fautive.
        const double UNE_IMAGE_S = 1.0 / 60;
        // La couche que les fautes touchent.
        const int COUCHE_FAUTIVE = 2;

        // Une copie des réglages des couches livrés : un test qui la change ne touche pas à l'asset.
        public static ReglagesDesCouches CouchesLivrees()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDesCouches>(CHEMIN_DES_COUCHES);
            Assert.That(livre, Is.Not.Null, "les réglages des couches ne sont pas à " + CHEMIN_DES_COUCHES);
            return Object.Instantiate(livre);
        }

        public enum Faute { Aucune, CoucheEnRetardDUneImage, ClipPlusLongDUnEchantillon }

        // Une source simulée : elle joue son clip en boucle depuis son départ sur l'horloge audio simulée ; suspendue, elle
        // reste sur son échantillon, et reprend de là. Fautive, elle part une image plus tard, ou joue un clip d'un
        // échantillon de plus.
        sealed class SortieSimulee : ISortieDuMorceau
        {
            readonly SourceAudioSimulee source;
            readonly Faute faute;
            double depart;
            long longueur;
            bool programmee;
            bool suspendue;
            double debutDeLaSuspension;

            public int Programmations;
            public double DepartProgramme = -1;

            public SortieSimulee(SourceAudioSimulee source, Faute faute)
            {
                this.source = source;
                this.faute = faute;
            }

            public void Programmer(AudioClip clip, double depart)
            {
                Programmations++;
                DepartProgramme = depart;
                this.depart = depart + (faute == Faute.CoucheEnRetardDUneImage ? UNE_IMAGE_S : 0);
                longueur = clip.samples + (faute == Faute.ClipPlusLongDUnEchantillon ? 1 : 0);
                programmee = true;
                suspendue = false;
            }

            public void Arreter() => programmee = false;

            public bool Joue => programmee && !suspendue;

            public long Position
            {
                get
                {
                    double t = suspendue ? debutDeLaSuspension : source.TempsDsp;
                    long joues = (long)Math.Round((t - depart) * source.Frequence);
                    return joues <= 0 ? 0 : joues % longueur;
                }
            }

            public void Suspendre()
            {
                if (suspendue) return;
                suspendue = true;
                debutDeLaSuspension = source.TempsDsp;
            }

            public void Reprendre()
            {
                if (!suspendue) return;
                depart += source.TempsDsp - debutDeLaSuspension;
                suspendue = false;
            }
        }

        GameObject objet;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;

        HorlogeDuMorceau PoserLeMorceau(bool avecCouches = true)
        {
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesLivrees();
            objet = new GameObject("Morceau d'essai", typeof(AudioSource));
            var horloge = objet.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = avecCouches ? couches : null;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            return horloge;
        }

        [TearDown]
        public void Ranger()
        {
            if (objet != null) Object.DestroyImmediate(objet);
            if (temps != null) Object.DestroyImmediate(temps);
            if (couches != null) Object.DestroyImmediate(couches);
        }

        // ------------------------------- la mesure

        // Ce que la simulation a vu.
        sealed class Releve
        {
            public long Longueur;
            public long[] Positions;
            public long[] Filtres;
            public int[] Programmations;
            public readonly List<long>[] Debuts = Enumerable.Range(0, PistesDuMorceau.Noms.Count).Select(_ => new List<long>()).ToArray();
            public readonly List<string> Fautes = new List<string>();
            public readonly HashSet<int> CouchesVoulues = new HashSet<int>();
            public int Recalages;
            public int Gestes;
            public int Coups;
            public int Tampons;
        }

        // Joue cinq minutes de morceau, image après image, pause comprise, avec le joueur scripté. `relever` applique les
        // gains à chaque tampon mixé et relève où chaque gain change.
        Releve Jouer(int frequence, int tampon, Faute faute, bool relever)
        {
            var horloge = PoserLeMorceau();
            var source = new SourceAudioSimulee(frequence, tampon);
            var simulees = new List<SortieSimulee>();
            horloge.FabriqueDesSorties = (c, audio) =>
            {
                var sortie = new SortieSimulee(source, c == COUCHE_FAUTIVE ? faute : Faute.Aucune);
                simulees.Add(sortie);
                return sortie;
            };
            Assert.That(horloge.Demarrer(source), Is.True);
            var plan = horloge.PlanDesCouches;
            Assert.That(plan, Is.Not.Null, "le morceau n'a pas de plan des couches");
            Assert.That(simulees, Has.Count.EqualTo(PistesDuMorceau.Noms.Count));

            var combo = objet.AddComponent<ComboDuHeros>();
            combo.horloge = horloge;
            combo.reglages = couches;

            var releve = new Releve();
            int nombre = simulees.Count;
            decimal parMesure = couches.tempsParMesure * 60m * frequence / (decimal)temps.tempo;
            var donnees = new float[tampon];
            var fin = Enumerable.Repeat(long.MinValue, nombre).ToArray();
            var precedent = new float[nombre];
            var enMouvement = new bool[nombre];
            var debut = new long[nombre];

            double depart = horloge.Depart;
            bool pauseFaite = false;
            bool enPause = false;
            double finDeLaPause = 0;
            long dernierGeste = -1;
            long dernierCoup = -1;
            for (int i = 0; ; i++)
            {
                long avant = source.Mixes;
                source.Avancer(IMAGES_MS[i % IMAGES_MS.Length] / 1000);
                // Le fil audio a mixé ces tampons avant que le jeu lise l'horloge.
                for (long b = avant; relever && b < source.Mixes; b += tampon)
                {
                    double dsp = source.TempsDspA(b);
                    for (int c = 0; c < nombre; c++)
                    {
                        if (!simulees[c].Joue) continue;
                        releve.Tampons++;
                        for (int j = 0; j < tampon; j++) donnees[j] = 1f;
                        var gain = horloge.Gains[c];
                        long premier = gain.Echantillon(dsp);
                        gain.Filtrer(donnees, 1, dsp);
                        // Un tampon qui ne suit pas le précédent : le morceau a sauté (le recalage après la pause), il n'y
                        // a pas de changement à lire à la jointure.
                        bool suit = premier == fin[c];
                        for (int j = 0; j < tampon; j++)
                        {
                            long s = premier + j;
                            float g = donnees[j];
                            if (suit || j > 0)
                            {
                                bool change = g != precedent[c];
                                if (change && !enMouvement[c])
                                {
                                    releve.Debuts[c].Add(s);
                                    debut[c] = s;
                                    if (!EstUnDebutDeMesure(s, parMesure))
                                        releve.Fautes.Add("la couche " + PistesDuMorceau.Noms[c] + " change à l'échantillon " + s + ", au milieu d'une mesure");
                                }
                                enMouvement[c] = change;
                                if (g != 0f && g != 1f && !(enMouvement[c] && s - debut[c] < plan.Rampe))
                                    releve.Fautes.Add("la couche " + PistesDuMorceau.Noms[c] + " a un gain de " + g + " hors d'une rampe, à l'échantillon " + s);
                            }
                            precedent[c] = g;
                        }
                        fin[c] = premier + tampon;
                    }
                }

                double audio = source.TempsDsp - depart;
                if (audio > CINQ_MINUTES_S) break;
                if (!pauseFaite && audio >= DEBUT_DE_LA_PAUSE_S)
                {
                    foreach (var sortie in simulees) sortie.Suspendre();
                    pauseFaite = enPause = true;
                    finDeLaPause = source.TempsDsp + DUREE_DE_LA_PAUSE_S;
                }
                if (enPause)
                {
                    // Le jeu est en pause : aucune image ne passe.
                    if (source.TempsDsp < finDeLaPause) continue;
                    foreach (var sortie in simulees) sortie.Reprendre();
                    enPause = false;
                }

                if (horloge.Actualiser() != 0) releve.Recalages++;
                if (horloge.Commence)
                {
                    if (horloge.Juger(out var geste) && geste.SurLeTemps && geste.Indice != dernierGeste && geste.Indice % CYCLE < TEMPS_JOUES)
                    {
                        combo.Noter(new GesteDuHeros(ActionDuHeros.Attaque, true, geste));
                        dernierGeste = geste.Indice;
                        releve.Gestes++;
                    }
                    long k = horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues);
                    if (k >= 0 && k != dernierCoup && COUPS.Contains((int)(k % CYCLE)))
                    {
                        combo.RecevoirUnCoup();
                        dernierCoup = k;
                        releve.Coups++;
                    }
                }
                combo.Actualiser();
                releve.CouchesVoulues.Add(plan.CouchesVoulues);
            }

            releve.Longueur = horloge.Clip.samples;
            releve.Positions = simulees.Select(s => s.Position).ToArray();
            releve.Filtres = horloge.Gains.Select(g => Modulo(g.Echantillon(source.TempsDsp), releve.Longueur)).ToArray();
            releve.Programmations = simulees.Select(s => s.Programmations).ToArray();
            return releve;
        }

        static long Modulo(long a, long n) => (a % n + n) % n;

        // Vrai si `s` est le premier échantillon d'une mesure : celui dont l'instant atteint son premier temps, calculé en
        // décimal depuis le tempo, sans passer par le plan.
        static bool EstUnDebutDeMesure(long s, decimal parMesure)
        {
            if (s < 0) return false;
            long m = (long)Math.Round(s / (double)parMesure);
            for (long n = Math.Max(0, m - 1); n <= m + 1; n++)
                if ((long)decimal.Ceiling(n * parMesure) == s) return true;
            return false;
        }

        // Le plus grand écart entre les échantillons que jouent les couches, dans une boucle de `longueur` échantillons.
        // Sans couche, il ne prouve rien : il lève.
        static long EcartEntreLesCouches(IReadOnlyList<long> positions, long longueur)
        {
            if (positions == null || positions.Count == 0) throw new InvalidOperationException("aucune couche relevée : l'écart ne prouve rien");
            long ecart = 0;
            foreach (long a in positions)
                foreach (long b in positions)
                {
                    long d = Modulo(a - b, longueur);
                    ecart = Math.Max(ecart, Math.Min(d, longueur - d));
                }
            return ecart;
        }

        [TestCase(48000, 256)]
        [TestCase(48000, 512)]
        [TestCase(48000, 1024)]
        [TestCase(44100, 256)]
        [TestCase(44100, 512)]
        [TestCase(44100, 1024)]
        public void SurCinqMinutesLesQuatreCouchesJouentLeMemeEchantillon(int frequence, int tampon)
        {
            var releve = Jouer(frequence, tampon, Faute.Aucune, true);

            TestContext.WriteLine("positions " + string.Join(", ", releve.Positions) + " sur " + releve.Longueur + " ; gains " + string.Join(", ", releve.Filtres)
                + " ; " + releve.Gestes + " gestes, " + releve.Coups + " coups, " + releve.Recalages + " recalages ; changements "
                + string.Join(", ", releve.Debuts.Select((d, c) => PistesDuMorceau.Noms[c] + " " + d.Count)));
            Assert.That(releve.Recalages, Is.GreaterThanOrEqualTo(1), "la pause n'a pas été rattrapée : le test ne prouve rien");
            Assert.That(releve.Programmations, Is.All.EqualTo(1), "une source a été programmée plus d'une fois : elle a été arrêtée ou déplacée");
            Assert.That(EcartEntreLesCouches(releve.Positions, releve.Longueur), Is.EqualTo(0), "les couches ne jouent pas le même échantillon");
            Assert.That(releve.Filtres, Is.EqualTo(releve.Positions), "le gain d'une couche ne lit pas l'échantillon que joue sa source");

            Assert.That(releve.Tampons, Is.GreaterThan(0), "aucun tampon mixé : le relevé ne prouve rien");
            Assert.That(releve.Fautes, Is.Empty, string.Join("\n", releve.Fautes.Take(20)));
            Assert.That(releve.CouchesVoulues, Is.SupersetOf(Enumerable.Range(1, PistesDuMorceau.Noms.Count)), "le combo n'a pas traversé les quatre seuils");
            Assert.That(releve.Debuts[0], Is.Empty, "la couche des tambours se ferme alors que son seuil est 0");
            for (int c = 1; c < releve.Debuts.Length; c++)
                Assert.That(releve.Debuts[c].Count, Is.GreaterThanOrEqualTo(4), "la couche " + PistesDuMorceau.Noms[c] + " ne s'ouvre et ne se ferme pas plusieurs fois");
        }

        [TestCase(Faute.CoucheEnRetardDUneImage)]
        [TestCase(Faute.ClipPlusLongDUnEchantillon)]
        public void UneCoucheFautiveEstVue(Faute faute)
        {
            var releve = Jouer(48000, 256, faute, false);

            long ecart = EcartEntreLesCouches(releve.Positions, releve.Longueur);
            TestContext.WriteLine(faute + " : écart de " + ecart + " échantillons");
            Assert.That(ecart, Is.GreaterThan(0));
        }

        [Test]
        public void UnEcartSansCoucheNeProuveRien()
        {
            Assert.Throws<InvalidOperationException>(() => EcartEntreLesCouches(new long[0], 100));
        }

        // ------------------------------- le morceau en couches

        [Test]
        public void SansReglagesDesCouchesLeMorceauJoueSesTamboursSeuls()
        {
            var horloge = PoserLeMorceau(avecCouches: false);
            Assert.That(horloge.Demarrer(new SourceAudioSimulee(48000, 256)), Is.True);

            Assert.That(horloge.Sorties, Has.Count.EqualTo(1));
            Assert.That(horloge.PlanDesCouches, Is.Null);
            Assert.That(horloge.Pistes, Is.Null);
            Assert.That(horloge.Gains, Is.Empty);
            Assert.That(horloge.Clip.samples, Is.EqualTo(horloge.Morceau.Echantillons.Length));
            Assert.That(objet.transform.childCount, Is.EqualTo(0), "des sources de couches sans couches");
        }

        [Test]
        public void LesQuatreCouchesOntLaMemeLongueurEtPartentEnsemble()
        {
            var horloge = PoserLeMorceau();
            var source = new SourceAudioSimulee(48000, 256);
            var simulees = new List<SortieSimulee>();
            var audios = new List<AudioSource>();
            horloge.FabriqueDesSorties = (c, audio) =>
            {
                audios.Add(audio);
                var sortie = new SortieSimulee(source, Faute.Aucune);
                simulees.Add(sortie);
                return sortie;
            };
            Assert.That(horloge.Demarrer(source), Is.True);

            int nombre = PistesDuMorceau.Noms.Count;
            Assert.That(horloge.Clips, Has.Count.EqualTo(nombre));
            Assert.That(horloge.Clips.Select(c => c.samples), Is.All.EqualTo(horloge.Morceau.Echantillons.Length), "les clips n'ont pas la longueur de la boucle");
            Assert.That(horloge.Clips.Select(c => c.frequency), Is.All.EqualTo(48000));
            Assert.That(simulees.Select(s => s.DepartProgramme), Is.All.EqualTo(horloge.Depart), "les couches ne partent pas au même instant");
            Assert.That(simulees.Select(s => s.Programmations), Is.All.EqualTo(1));
            Assert.That(audios[0], Is.SameAs(objet.GetComponent<AudioSource>()), "les tambours ne jouent pas sur la source du morceau");
            Assert.That(audios.Distinct().Count(), Is.EqualTo(nombre), "deux couches partagent une source");
            Assert.That(objet.transform.childCount, Is.EqualTo(nombre - 1));

            var tambours = new float[horloge.Clip.samples];
            horloge.Clip.GetData(tambours, 0);
            Assert.That(tambours, Is.EqualTo(horloge.Pistes.Couches[0]), "le clip des tambours n'est pas la piste des percussions");
            Assert.That(horloge.Gains.Select(g => g.Couche), Is.EqualTo(Enumerable.Range(0, nombre)));
            Assert.That(horloge.Gains.Select(g => g.Depart), Is.All.EqualTo(horloge.Depart));
            Assert.That(horloge.Gains.Select(g => g.Plan), Is.All.SameAs(horloge.PlanDesCouches));
            Assert.That(horloge.PlanDesCouches.CouchesVoulues, Is.EqualTo(couches.CouchesAuDepart()), "le morceau ne part pas sur les couches d'un combo nul");

            horloge.Taire();
            Assert.That(simulees.Select(s => s.Joue), Is.All.False, "Taire laisse jouer une couche");
        }

        [Test]
        public void UnDeuxiemeDepartReprendLesMemesSources()
        {
            var horloge = PoserLeMorceau();
            var source = new SourceAudioSimulee(48000, 256);
            horloge.FabriqueDesSorties = (c, audio) => new SortieSimulee(source, Faute.Aucune);
            Assert.That(horloge.Demarrer(source), Is.True);
            var premieres = horloge.Gains.ToArray();
            Assert.That(horloge.Demarrer(source), Is.True);

            Assert.That(objet.transform.childCount, Is.EqualTo(PistesDuMorceau.Noms.Count - 1));
            Assert.That(horloge.Gains, Is.EqualTo(premieres), "un deuxième départ fabrique d'autres gains");
            Assert.That(objet.GetComponents<GainDeLaCouche>(), Has.Length.EqualTo(1));
        }

        [Test]
        public void UnRecalageSeTransmetAuxGains()
        {
            var horloge = PoserLeMorceau();
            var source = new SourceAudioSimulee(48000, 256);
            horloge.FabriqueDesSorties = (c, audio) => new SortieSimulee(source, Faute.Aucune);
            Assert.That(horloge.Demarrer(source), Is.True);
            source.Avancer(temps.delaiDuDepart + 2);

            long annoncee = horloge.EchantillonsJoues % horloge.Clip.samples;
            Assert.That(horloge.Recaler(annoncee - 10000), Is.Not.EqualTo(0));
            Assert.That(horloge.Gains.Select(g => g.Depart), Is.All.EqualTo(horloge.Depart), "un gain garde l'ancien départ");
        }

        [Test]
        public void DesCouchesRefuseesLaissentLesTamboursSeuls()
        {
            var horloge = PoserLeMorceau();
            couches.volumeDesChoeurs = 0.9f;
            LogAssert.Expect(LogType.Error, new Regex("MORCEAU.*couches"));

            Assert.That(horloge.Demarrer(new SourceAudioSimulee(48000, 256)), Is.True, "le morceau part quand même");
            Assert.That(horloge.PlanDesCouches, Is.Null);
            Assert.That(horloge.Sorties, Has.Count.EqualTo(1));
        }

        // ------------------------------- les réglages des couches

        [Test]
        public void LAssetDesCouchesEstEntierementRegle()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDesCouches>(CHEMIN_DES_COUCHES);
            Assert.That(asset, Is.Not.Null, "les réglages des couches ne sont pas à " + CHEMIN_DES_COUCHES);
            var champs = typeof(ReglagesDesCouches).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int)).ToList();
            Assert.That(champs, Is.Not.Empty, "aucun champ lu : le contrôle ne prouve rien");
            var nonRegles = champs.Where(f => !(Convert.ToDouble(f.GetValue(asset)) > 0)).Select(f => f.Name).ToList();
            Assert.That(nonRegles, Is.Empty, "champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));

            Assert.That(asset.seuils, Has.Length.EqualTo(PistesDuMorceau.Noms.Count), "un seuil par couche");
            Assert.That(asset.couchesDisponibles, Is.EqualTo(PistesDuMorceau.Noms.Count), "à l'étape 0, les quatre couches sont disponibles");
            Assert.DoesNotThrow(() => asset.Regles());
            foreach (var liste in new[] { asset.fondamentales, asset.rapportsDeLAccord, asset.rapportsDesChoeurs })
                Assert.That(liste, Is.Not.Empty);
        }

        // Un joueur qui tient le temps monte au maximum du combo, et y reste : depuis là, un seul coup reçu doit encore
        // faire retomber le morceau. La référence se tire des réglages livrés : le combo est monté par autant de gestes
        // justes que le maximum, et quelques-uns de plus.
        [Test]
        public void DepuisLeMaximumDeLAssetUnSeulCoupRecuFermeUneCouche()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDesCouches>(CHEMIN_DES_COUCHES);
            Assert.That(asset, Is.Not.Null);
            var combo = new Combo(asset.Regles());
            for (int k = 0; k < asset.comboMaximal + asset.seuils.Length; k++) combo.GesteJuste(k, k);

            Assert.That(combo.Valeur, Is.EqualTo(asset.comboMaximal), "le combo dépasse son maximum");
            int avant = combo.CouchesOuvertes;
            Assert.That(avant, Is.EqualTo(asset.couchesDisponibles), "le maximum n'ouvre pas toutes les couches disponibles");
            combo.CoupRecu();
            Assert.That(combo.CouchesOuvertes, Is.LessThan(avant), "au maximum, un coup reçu ne fait retomber aucune couche");
        }

        [TestCase(48000)]
        [TestCase(44100)]
        public void LesCouchesDeLAssetSeFabriquentAuxFrequencesCourantes(int frequence)
        {
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDesCouches>(CHEMIN_DES_COUCHES);
            var temps = AssetDatabase.LoadAssetAtPath<ReglagesDuTemps>(HorlogeDuMorceauTests.CHEMIN_DES_REGLAGES);
            Assert.That(asset, Is.Not.Null);
            Assert.That(temps, Is.Not.Null);

            var pistes = CouchesDeSynthese.Fabriquer(asset.Recette(temps.Recette()), frequence);
            Assert.That(pistes.Couches, Has.Count.EqualTo(PistesDuMorceau.Noms.Count));
            Assert.That(pistes.Couches.Select(p => p.Max(x => Math.Abs(x))), Is.All.GreaterThan(0f), "une couche est muette");
        }
    }
}
