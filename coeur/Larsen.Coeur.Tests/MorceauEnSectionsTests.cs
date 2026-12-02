using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Le morceau en sections : chaque section fait un nombre entier de mesures et tourne sans couture, chaque coup de
    /// tambour tombe sur l'échantillon que le tempo lui donne, le mélange reste borné par la somme des volumes, deux
    /// sections ne partagent jamais leurs tambours, et chaque recette fausse est refusée avec sa raison. La recette
    /// d'ici est une recette d'essai : celle du jeu vit dans ses réglages.
    /// </summary>
    public class MorceauEnSectionsTests
    {
        // 150 battements par minute : un temps de 0,4 s, une croche de 0,2 s, une mesure de 1,6 s, quatre mesures par
        // section. La somme des volumes fait 0,84.
        private static RecetteDuMorceauEnSections Recette() => new RecetteDuMorceauEnSections
        {
            Tempo = 150,
            TempsParMesure = 4,
            MesuresParSection = 4,
            Graine = 4242,
            DureeDeLaGrosseCaisse = 0.18,
            FrequenceDeDepartDeLaGrosseCaisse = 150,
            FrequenceDArriveeDeLaGrosseCaisse = 50,
            VolumeDeLaGrosseCaisse = 0.25,
            DureeDeLaCaisseClaire = 0.15,
            VolumeDeLaCaisseClaire = 0.12,
            DureeDuCharleston = 0.04,
            VolumeDuCharleston = 0.05,
            RapportDuChant = 2,
            DureeDuChant = 0.8,
            VolumeDuChant = 0.08,
            RapportDeLaBasse = 1,
            DureeDeLaBasse = 0.15,
            VolumeDeLaBasse = 0.14,
            RapportDesGuitares = 2,
            RapportsDeLAccord = new[] { 1.0, 1.5, 2.0 },
            DureeDesGuitares = 0.3,
            SaturationDesGuitares = 4,
            VolumeDesGuitares = 0.1,
            RapportsDesChoeurs = new[] { 4.0, 5.0, 6.0 },
            DureeDesChoeurs = 1.5,
            VolumeDesChoeurs = 0.1,
            Sections = new[]
            {
                Section("couplet", "x...x...", "..x...x.", "x.x.x.x.", 55.0, 43.654),
                Section("refrain", "x.x.x.x.", "..x...x.", "xxxxxxxx", 65.406, 49.0),
                Section("pont", "x.......", "....x...", "..x...x.", 41.203),
                Section("final", "x..x..x.", "..x...xx", "xxxxxxxx", 55.0, 61.735, 65.406, 73.416),
            },
        };

        private static RecetteDUneSection Section(string nom, string grosseCaisse, string caisseClaire, string charleston, params double[] fondamentales)
            => new RecetteDUneSection
            {
                Nom = nom,
                GrosseCaisse = grosseCaisse,
                CaisseClaire = caisseClaire,
                Charleston = charleston,
                Fondamentales = fondamentales,
            };

        // La recette d'essai où seul `instrument` s'entend : les autres tambours et les quatre instruments sont muets.
        private static RecetteDuMorceauEnSections Seul(Instrument instrument)
        {
            RecetteDuMorceauEnSections recette = Recette();
            if (instrument != Instrument.GrosseCaisse) recette.VolumeDeLaGrosseCaisse = 0;
            if (instrument != Instrument.CaisseClaire) recette.VolumeDeLaCaisseClaire = 0;
            if (instrument != Instrument.Charleston) recette.VolumeDuCharleston = 0;
            recette.VolumeDuChant = 0;
            recette.VolumeDeLaBasse = 0;
            recette.VolumeDesGuitares = 0;
            recette.VolumeDesChoeurs = 0;
            return recette;
        }

        private static string Motif(RecetteDUneSection section, Instrument instrument) => instrument switch
        {
            Instrument.GrosseCaisse => section.GrosseCaisse!,
            Instrument.CaisseClaire => section.CaisseClaire!,
            _ => section.Charleston!,
        };

        private static double Duree(RecetteDuMorceauEnSections recette, Instrument instrument) => instrument switch
        {
            Instrument.GrosseCaisse => recette.DureeDeLaGrosseCaisse,
            Instrument.CaisseClaire => recette.DureeDeLaCaisseClaire,
            _ => recette.DureeDuCharleston,
        };

        private static readonly Instrument[] Tambours = { Instrument.GrosseCaisse, Instrument.CaisseClaire, Instrument.Charleston };

        [TestCase(48000, 19200)]
        [TestCase(44100, 17640)]
        public void ChaqueSectionFaitUnNombreEntierDeMesuresSurQuatrePistes(int frequence, long parTemps)
        {
            MorceauEnSections morceau = MorceauEnSections.Fabriquer(Recette(), frequence);

            Assert.That(morceau.EchantillonsParTemps, Is.EqualTo(parTemps), "150 battements par minute font un nombre entier et pair d'échantillons par temps");
            Assert.That(morceau.Carte.Tempo, Is.EqualTo(150.0));
            Assert.That(morceau.LongueurDUneSection, Is.EqualTo(parTemps * 4 * 4), "quatre mesures de quatre temps");
            Assert.That(morceau.Sections.Select(s => s.Nom), Is.EqualTo(new[] { "couplet", "refrain", "pont", "final" }));
            foreach (SectionDuMorceau section in morceau.Sections)
            {
                Assert.That(section.Pistes.Couches.Count, Is.EqualTo(PistesDuMorceau.Noms.Count));
                Assert.That(section.Pistes.Frequence, Is.EqualTo(frequence));
                Assert.That(section.Pistes.Longueur, Is.EqualTo(morceau.LongueurDUneSection), $"la section « {section.Nom} » a la longueur des autres");
                Assert.That(section.Pistes.Longueur % (parTemps * 4), Is.EqualTo(0), "un nombre entier de mesures");
                Assert.That(section.Pistes.Carte, Is.SameAs(morceau.Carte), "toutes les sections partagent la carte du morceau");
            }
        }

        // Chaque attaque tombe à l'échantillon que le tempo donne à sa croche, calculé en décimal depuis le tempo, à 0
        // échantillon d'écart, et chaque frappe du motif en a une, à chaque mesure.
        [TestCase(48000)]
        [TestCase(44100)]
        public void ChaqueCoupDeTamboursTombeSurSonEchantillon(int frequence)
        {
            RecetteDuMorceauEnSections recette = Recette();
            MorceauEnSections morceau = MorceauEnSections.Fabriquer(recette, frequence);
            decimal parCroche = frequence * 60m / 150m / 2m;
            int relevees = 0;

            for (int s = 0; s < morceau.Sections.Count; s++)
            {
                RecetteDUneSection demandee = recette.Sections![s];
                var attendues = new List<Attaque>();
                for (int m = 0; m < 4; m++)
                {
                    for (int c = 0; c < 8; c++)
                    {
                        foreach (Instrument instrument in Tambours)
                        {
                            if (Motif(demandee, instrument)[c] != 'x') continue;
                            decimal echantillon = (m * 8 + c) * parCroche;
                            Assert.That(echantillon, Is.EqualTo(decimal.Truncate(echantillon)), "la croche tombe sur un échantillon entier");
                            attendues.Add(new Attaque(instrument, (long)echantillon));
                        }
                    }
                }
                IReadOnlyList<Attaque> attaques = morceau.Sections[s].Attaques;
                Assert.That(attaques.Select(a => (a.Instrument, a.Echantillon)), Is.EqualTo(attendues.Select(a => (a.Instrument, a.Echantillon))),
                    $"les coups de la section « {demandee.Nom} »");
                relevees += attaques.Count;
            }
            Assert.That(relevees, Is.GreaterThan(0), "un relevé sans coup ne prouve rien");
        }

        // Un tambour seul : chaque coup commence pile à son attaque (le son est nul juste avant, et s'entend dès elle ou
        // l'échantillon suivant), se tait avant la frappe suivante du même tambour, et le dernier coup de la section,
        // quand il dépasse sa fin, reprend au début de la boucle sans toucher la première frappe.
        [TestCase(48000)]
        [TestCase(44100)]
        public void ChaqueSectionTourneSansCouture(int frequence)
        {
            foreach (Instrument instrument in Tambours)
            {
                RecetteDuMorceauEnSections recette = Seul(instrument);
                long duree = (long)Math.Round(Duree(recette, instrument) * frequence);
                MorceauEnSections morceau = MorceauEnSections.Fabriquer(recette, frequence);
                long longueur = morceau.LongueurDUneSection;
                foreach (SectionDuMorceau section in morceau.Sections)
                {
                    float[] son = section.Pistes.Couches[0];
                    long[] frappes = section.Attaques.Where(a => a.Instrument == instrument).Select(a => a.Echantillon).ToArray();
                    Assert.That(frappes, Is.Not.Empty);
                    for (int i = 0; i < frappes.Length; i++)
                    {
                        long debut = frappes[i];
                        long suivante = i + 1 < frappes.Length ? frappes[i + 1] : frappes[0] + longueur;
                        Assert.That(son[(debut - 1 + longueur) % longueur], Is.EqualTo(0f), $"{instrument} de « {section.Nom} » : rien ne sonne juste avant la frappe {debut}");
                        Assert.That(Math.Max(Math.Abs(son[debut]), Math.Abs(son[(debut + 1) % longueur])), Is.GreaterThan(0f),
                            $"{instrument} de « {section.Nom} » : la frappe {debut} s'entend dès son échantillon");
                        Assert.That(debut + duree, Is.LessThanOrEqualTo(suivante), $"{instrument} de « {section.Nom} » : le coup {debut} tient avant la frappe suivante");
                        for (long n = debut + duree; n < suivante; n++)
                        {
                            Assert.That(son[n % longueur], Is.EqualTo(0f), $"{instrument} de « {section.Nom} » : le coup {debut} est éteint à l'échantillon {n % longueur}");
                        }
                    }
                }
            }
        }

        // Un charleston de 0,5 s sur les croches 3 et 7 (quatre croches d'écart, boucle comprise) : le coup de la
        // dernière croche de la section déborde de 0,3 s, et cette fin s'entend au début de la boucle, avant la
        // première frappe. Sans cette reprise, la boucle aurait un trou à sa jointure.
        [Test]
        public void UnCoupQuiDepasseLaFinReprendAuDebutDeLaBoucle()
        {
            RecetteDuMorceauEnSections recette = CharlestonLong();
            MorceauEnSections morceau = MorceauEnSections.Fabriquer(recette, 48000);
            float[] son = morceau.Sections[2].Pistes.Couches[0];
            int croche = 9600;
            int deborde = 24000 - croche;

            Assert.That(son.Take(deborde).Max(Math.Abs), Is.GreaterThan(0.01f), "la fin du dernier coup s'entend au début de la boucle");
            Assert.That(son.Skip(deborde).Take(3 * croche - deborde).Max(Math.Abs), Is.EqualTo(0f), "et s'éteint avant la première frappe");
            Assert.That(son[3 * croche], Is.Not.EqualTo(0f), "la première frappe part à sa croche");
        }

        // Le même charleston sur la première et la dernière croche : à la jointure de deux mesures (et de la boucle), ses
        // frappes ne sont qu'à une croche l'une de l'autre, et un coup de 0,5 s les ferait se chevaucher.
        [Test]
        public void UnCoupQuiChevaucheraitLaFrappeDeLaBoucleSuivanteEstRefuse()
        {
            RecetteDuMorceauEnSections recette = CharlestonLong();
            recette.Sections![2].Charleston = "x......x";

            ArgumentException refus = Assert.Catch<ArgumentException>(() => MorceauEnSections.Fabriquer(recette, 48000))!;
            Assert.That(refus.Message, Does.Contain("« pont »").And.Contain("1 croche(s)"));
        }

        // Le charleston seul, de 0,5 s, sur les croches 3 et 7 de chaque section : les grosses caisses, toutes
        // différentes, gardent les sections distinctes.
        private static RecetteDuMorceauEnSections CharlestonLong()
        {
            RecetteDuMorceauEnSections recette = Seul(Instrument.Charleston);
            recette.DureeDuCharleston = 0.5;
            foreach (RecetteDUneSection section in recette.Sections!)
            {
                section.Charleston = "...x...x";
            }
            return recette;
        }

        [TestCase(48000)]
        [TestCase(44100)]
        public void LaCreteDuMelangeNeDepassePasUn(int frequence)
        {
            RecetteDuMorceauEnSections recette = Recette();
            double volumes = recette.VolumeDeLaGrosseCaisse + recette.VolumeDeLaCaisseClaire + recette.VolumeDuCharleston
                + recette.VolumeDuChant + recette.VolumeDeLaBasse + recette.VolumeDesGuitares + recette.VolumeDesChoeurs;
            Assert.That(volumes, Is.LessThanOrEqualTo(1.0), "la somme des volumes de la recette d'essai");

            MorceauEnSections morceau = MorceauEnSections.Fabriquer(recette, frequence);
            foreach (SectionDuMorceau section in morceau.Sections)
            {
                double crete = 0;
                for (long i = 0; i < section.Pistes.Longueur; i++)
                {
                    double somme = 0;
                    foreach (float[] piste in section.Pistes.Couches)
                    {
                        somme += piste[i];
                    }
                    crete = Math.Max(crete, Math.Abs(somme));
                }
                Assert.That(crete, Is.LessThanOrEqualTo(1.0), $"la crête de « {section.Nom} »");
                Assert.That(crete, Is.GreaterThan(0.3), $"le mélange de « {section.Nom} » s'entend");
                for (int c = 0; c < 4; c++)
                {
                    Assert.That(section.Pistes.Couches[c].Max(Math.Abs), Is.GreaterThan(0.04f), $"la couche {PistesDuMorceau.Noms[c]} de « {section.Nom} » s'entend");
                }
            }
        }

        // Les sections se reconnaissent aux tambours seuls : sans chant, les percussions de deux sections diffèrent
        // toujours. Deux sections aux mêmes tambours, même avec d'autres fondamentales, font échouer la fabrication.
        [Test]
        public void DeuxSectionsNOntJamaisLesMemesTambours()
        {
            RecetteDuMorceauEnSections recette = Recette();
            recette.VolumeDuChant = 0;
            MorceauEnSections morceau = MorceauEnSections.Fabriquer(recette, 48000);
            for (int a = 0; a < morceau.Sections.Count; a++)
            {
                for (int b = a + 1; b < morceau.Sections.Count; b++)
                {
                    Assert.That(morceau.Sections[a].Pistes.Couches[0], Is.Not.EqualTo(morceau.Sections[b].Pistes.Couches[0]),
                        $"« {morceau.Sections[a].Nom} » et « {morceau.Sections[b].Nom} » se confondent aux tambours seuls");
                }
            }

            RecetteDuMorceauEnSections pareilles = Recette();
            RecetteDUneSection couplet = pareilles.Sections![0];
            pareilles.Sections = new[]
            {
                couplet,
                Section("refrain", couplet.GrosseCaisse!, couplet.CaisseClaire!, couplet.Charleston!, 98.0),
            };
            ArgumentException refus = Assert.Catch<ArgumentException>(() => MorceauEnSections.Fabriquer(pareilles, 48000))!;
            Assert.That(refus.Message, Does.Contain("mêmes tambours"));
        }

        [Test]
        public void UnMorceauSansSectionEstRefuse()
        {
            RecetteDuMorceauEnSections vide = Recette();
            vide.Sections = new RecetteDUneSection[0];
            Assert.That(Assert.Catch<ArgumentException>(() => MorceauEnSections.Fabriquer(vide, 48000))!.Message, Does.Contain("aucune section"));

            RecetteDuMorceauEnSections nulle = Recette();
            nulle.Sections = null;
            Assert.That(Assert.Catch<ArgumentException>(() => MorceauEnSections.Fabriquer(nulle, 48000))!.Message, Does.Contain("aucune section"));
        }

        [Test]
        public void LaFabricationEstDeterministe()
        {
            MorceauEnSections un = MorceauEnSections.Fabriquer(Recette(), 48000);
            MorceauEnSections deux = MorceauEnSections.Fabriquer(Recette(), 48000);

            for (int s = 0; s < un.Sections.Count; s++)
            {
                for (int c = 0; c < 4; c++)
                {
                    Assert.That(un.Sections[s].Pistes.Couches[c], Is.EqualTo(deux.Sections[s].Pistes.Couches[c]),
                        $"la couche {PistesDuMorceau.Noms[c]} de « {un.Sections[s].Nom} » se refait à l'identique");
                }
            }
        }

        // Une section se fabrique pareil à sa place dans le morceau ou seule : son bruit ne dépend pas des autres.
        [Test]
        public void UneSectionNeDependPasDeCellesQuiLaPrecedent()
        {
            RecetteDuMorceauEnSections recette = Recette();
            MorceauEnSections entier = MorceauEnSections.Fabriquer(recette, 48000);
            RecetteDuMorceauEnSections seule = Recette();
            seule.Sections = new[] { seule.Sections![3] };
            MorceauEnSections final = MorceauEnSections.Fabriquer(seule, 48000);

            Assert.That(final.Sections[0].Pistes.Couches[0], Is.EqualTo(entier.Sections[3].Pistes.Couches[0]));
        }

        // Les fondamentales d'une section suivent ses mesures, reprises en boucle : une section de quatre fondamentales
        // joue une basse différente à chaque mesure, une section d'une fondamentale la même.
        [Test]
        public void LesFondamentalesSuiventLesMesuresDeLaSection()
        {
            MorceauEnSections morceau = MorceauEnSections.Fabriquer(Recette(), 48000);
            int mesure = 19200 * 4;
            float[] Mesure(float[] piste, int m) => piste.Skip(m * mesure).Take(mesure).ToArray();

            float[] basseDuPont = morceau.Sections[2].Pistes.Couches[1];
            Assert.That(Mesure(basseDuPont, 1), Is.EqualTo(Mesure(basseDuPont, 0)));
            Assert.That(Mesure(basseDuPont, 3), Is.EqualTo(Mesure(basseDuPont, 0)));

            float[] basseDuFinal = morceau.Sections[3].Pistes.Couches[1];
            for (int m = 1; m < 4; m++)
            {
                Assert.That(Mesure(basseDuFinal, m), Is.Not.EqualTo(Mesure(basseDuFinal, 0)), $"la mesure {m} du final a sa fondamentale");
            }
        }

        private sealed class Refus
        {
            public string Nom = "";
            public int Frequence = 48000;
            public Action<RecetteDuMorceauEnSections> Abime = _ => { };
            public string Mot = "";
        }

        private static Refus Cas(string nom, Action<RecetteDuMorceauEnSections> abime, string mot, int frequence = 48000)
            => new Refus { Nom = nom, Abime = abime, Mot = mot, Frequence = frequence };

        private static IEnumerable<TestCaseData> LesRefus()
        {
            var cas = new List<Refus>
            {
                Cas("tempo nul", r => r.Tempo = 0, "tempo"),
                Cas("tempo non fini", r => r.Tempo = double.NaN, "tempo"),
                Cas("tempo plus court qu'un échantillon", r => r.Tempo = 1e9, "tempo"),
                Cas("temps qui ne tombe pas sur un échantillon", r => r.Tempo = 128, "retomberait pas juste", 44100),
                Cas("temps de 23 625 échantillons, croche impaire", r => r.Tempo = 112, "impair", 44100),
                Cas("mesure sans temps", r => r.TempsParMesure = 0, "au moins un temps"),
                Cas("section sans mesure", r => r.MesuresParSection = 0, "au moins une mesure"),
                Cas("graine nulle", r => r.Graine = 0, "graine"),
                Cas("grosse caisse sans durée", r => r.DureeDeLaGrosseCaisse = 0, "durée"),
                Cas("caisse claire de volume négatif", r => r.VolumeDeLaCaisseClaire = -0.1, "volume"),
                Cas("charleston de durée non finie", r => r.DureeDuCharleston = double.NaN, "durée"),
                Cas("grosse caisse au-delà de la moitié de la sortie", r => r.FrequenceDeDepartDeLaGrosseCaisse = 30000, "moitié"),
                Cas("sections absentes", r => r.Sections = null, "aucune section"),
                Cas("sections vides", r => r.Sections = new RecetteDUneSection[0], "aucune section"),
                Cas("section nulle", r => r.Sections = new RecetteDUneSection[] { null! }, "absente"),
                Cas("section sans nom", r => r.Sections![1].Nom = " ", "pas de nom"),
                Cas("deux sections de même nom", r => r.Sections![1].Nom = "couplet", "se nomment"),
                Cas("motif absent", r => r.Sections![0].GrosseCaisse = null, "croches"),
                Cas("motif trop court", r => r.Sections![0].CaisseClaire = "..x.", "croches"),
                Cas("motif trop long", r => r.Sections![0].Charleston = "x.x.x.x.x", "croches"),
                Cas("motif d'une lettre inconnue", r => r.Sections![0].GrosseCaisse = "x...X...", "seuls"),
                Cas("motif sans frappe", r => r.Sections![2].CaisseClaire = "........", "aucune frappe"),
                Cas("coup plus long que l'écart entre deux frappes", r => r.DureeDeLaCaisseClaire = 0.25, "chevaucheraient"),
                Cas("coup qui chevauche la frappe de la mesure suivante", r => { r.Sections![2].GrosseCaisse = "x......x"; r.DureeDeLaGrosseCaisse = 0.3; }, "chevaucheraient"),
                Cas("deux sections aux mêmes tambours", r => { r.Sections![1].GrosseCaisse = "x...x..."; r.Sections[1].Charleston = "x.x.x.x."; }, "mêmes tambours"),
                Cas("fondamentales absentes", r => r.Sections![0].Fondamentales = null, "fondamentales"),
                Cas("fondamentales qui ne divisent pas les mesures", r => r.Sections![0].Fondamentales = new[] { 55.0, 60.0, 65.0 }, "ne divisent pas"),
                Cas("fondamentale négative", r => r.Sections![3].Fondamentales = new[] { 55.0, -60.0 }, "fondamentales"),
                Cas("basse plus longue qu'une croche", r => r.DureeDeLaBasse = 0.25, "dure plus"),
                Cas("chœurs plus longs qu'une mesure", r => r.DureeDesChoeurs = 1.7, "dure plus"),
                Cas("guitares au-delà de la moitié de la sortie", r => r.RapportDesGuitares = 1000, "moitié"),
                Cas("saturation inférieure à 1", r => r.SaturationDesGuitares = 0.5, "saturation"),
                Cas("accord vide", r => r.RapportsDeLAccord = new double[0], "accord"),
                Cas("somme des volumes au-delà de 1", r => r.VolumeDesChoeurs = 0.3, "au-delà de 1"),
            };
            foreach (Refus c in cas)
            {
                yield return new TestCaseData(c).SetName("UneRecetteFausseEstRefusee(" + c.Nom + ")");
            }
        }

        [TestCaseSource(nameof(LesRefus))]
        public void UneRecetteFausseEstRefusee(object cas)
        {
            var refus = (Refus)cas;
            RecetteDuMorceauEnSections recette = Recette();
            refus.Abime(recette);

            // Une recette juste passe, à la même fréquence : le refus vient bien du défaut.
            Assert.DoesNotThrow(() => MorceauEnSections.Fabriquer(Recette(), refus.Frequence));
            ArgumentException refusee = Assert.Catch<ArgumentException>(() => MorceauEnSections.Fabriquer(recette, refus.Frequence))!;
            Assert.That(refusee.Message, Does.Contain(refus.Mot), "la raison du refus est dite");
        }

        [Test]
        public void UneRecetteNulleOuSansFrequenceEstRefusee()
        {
            Assert.Throws<ArgumentNullException>(() => MorceauEnSections.Fabriquer(null!, 48000));
            Assert.Throws<ArgumentOutOfRangeException>(() => MorceauEnSections.Fabriquer(Recette(), 0));
            Assert.Catch<ArgumentException>(() => MorceauEnSections.Fabriquer(new RecetteDuMorceauEnSections(), 48000), "une recette vide");
        }
    }
}
