using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le mixage, mesuré sur ce que le jeu livre (`Mixage`, qui fait aussi le relevé) :
    //   - chaque variation de la banque qui joue vraiment (la sienne, ou son repli), à chacun des usages jugés sur la musique
    //     (une ligne d'impact et la chute de l'ennemi à leur volume, un geste pressé à pleine échelle), dépasse de
    //     `margeDesCoupsSurLaMusique` la mesure la plus forte du morceau que jouent les salles, toutes couches ouvertes ; la
    //     crête de ce morceau tient sous `creteMaximaleDeLaMusique` ; chaque ligne d'impact joue, sa banque ou son repli ;
    //   - les cinq banques du combat (`lame`, `impact_lourd`, `coup_de_dash`, `ennemi_touche`, `ennemi_tombe`) jouent leurs
    //     clips : aucun de leurs usages n'attend le Studio ni ne joue un repli, et le relevé n'imprime aucune ligne « attend le
    //     Studio » ; chaque sifflement sonne au moins `ecartSousLeClaquement` sous le claquement de son coup, l'ennemi touché
    //     aussi ;
    //   - les replis restent dans la donnée : une copie du catalogue sans ces cinq banques fait jouer chaque sifflement sur
    //     `dash`, imprimé « attend le Studio, joue dash », et l'ennemi touché, sans repli, « attend le Studio, muet », sans
    //     faute ;
    //   - le contrôle sait échouer : une banque vide, un claquement sans banque ni repli, un sifflement monté au niveau de son
    //     claquement, la plus faible variation affaiblie de 12 dB, une musique montée au-dessus des coups et une crête trop
    //     haute sont vus, et le relevé sort alors 1 ;
    //   - après une salle jouée par un héros scripté, chaque source audio de la scène est rangée dans sa famille, au niveau
    //     de sa famille ; une source posée sans famille, ou à un autre volume, est vue ;
    //   - le tableau des réglages de la section « Le mixage » de `docs/REGLES.md` est égal à l'asset des réglages du
    //     mixage, champ par champ, et face à un asset changé il donne des fautes.
    public class MixageTests
    {
        const double AFFAIBLISSEMENT_DB = 12;
        // Ce dont la musique montée passe au-dessus du coup le plus faible.
        const double MUSIQUE_AU_DESSUS_DB = 3;
        const double PRECISION_DB = 0.01;

        readonly List<Object> aDetruire = new List<Object>();

        [TearDown]
        public void Ranger()
        {
            for (int i = aDetruire.Count - 1; i >= 0; i--)
                if (aDetruire[i] != null) Object.DestroyImmediate(aDetruire[i]);
            aDetruire.Clear();
        }

        T Poser<T>(T objet) where T : Object
        {
            aDetruire.Add(objet);
            return objet;
        }

        static CatalogueDesAssetsStudio CatalogueLivre()
        {
            var catalogue = Resources.Load<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.NOM_RESSOURCE);
            Assert.That(catalogue, Is.Not.Null, "le catalogue du Studio n'est pas livré");
            return catalogue;
        }

        static ReglagesDuMixage MixageLivre()
        {
            var mixage = ReglagesDuMixage.Livres();
            Assert.That(mixage, Is.Not.Null, "les réglages du mixage ne sont pas livrés dans Resources");
            return mixage;
        }

        static ReglagesDuHeros HerosLivre()
        {
            var heros = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(heros, Is.Not.Null, "le réglage du héros n'est pas à " + HerosTests.CHEMIN_DU_REGLAGE);
            return heros;
        }

        // Le morceau que jouent les salles : le morceau déposé livré, ou la synthèse des réglages livrés.
        static Mixage.MusiqueMesuree MusiqueLivree()
        {
            var temps = AssetDatabase.LoadAssetAtPath<ReglagesDuTemps>(HorlogeDuMorceauTests.CHEMIN_DES_REGLAGES);
            var couches = AssetDatabase.LoadAssetAtPath<ReglagesDesCouches>(CouchesEnSceneTests.CHEMIN_DES_COUCHES);
            Assert.That(temps, Is.Not.Null);
            Assert.That(couches, Is.Not.Null);
            return Mixage.MusiqueDesSalles(temps, couches, MorceauDesSalles.MorceauLivre());
        }

        static Mixage.Releve Mesurer(CatalogueDesAssetsStudio catalogue = null, ReglagesDuMixage mixage = null, Mixage.MusiqueMesuree musique = null, ReglagesDuHeros heros = null) =>
            Mixage.Mesurer(musique ?? MusiqueLivree(), catalogue ?? CatalogueLivre(), heros ?? HerosLivre(), mixage ?? MixageLivre(), TroisEnnemisTests.CatalogueLivre());

        // Les cinq banques du combat, livrées par le Studio.
        static readonly string[] LES_CINQ_NEUVES =
        {
            HabilleurStudio.SON_LAME, HabilleurStudio.SON_IMPACT_LOURD, HabilleurStudio.SON_COUP_DE_DASH,
            HabilleurStudio.SON_ENNEMI_TOUCHE, HabilleurStudio.SON_ENNEMI_TOMBE,
        };

        // Une copie du catalogue livré sans les cinq banques du combat : ce que le jeu joue d'un son qu'on refait, tant que le
        // Studio n'a pas livré le nouveau.
        CatalogueDesAssetsStudio CatalogueLivreSansLesCinq() => CatalogueLivreSans(LES_CINQ_NEUVES);

        // Une copie du catalogue livré sans les banques `cles`.
        CatalogueDesAssetsStudio CatalogueLivreSans(params string[] cles)
        {
            var copie = Poser(Object.Instantiate(CatalogueLivre()));
            copie.sons.RemoveAll(s => cles.Contains(s.cle));
            return copie;
        }

        // Ce que le relevé `releve` dit des cinq banques du combat qui n'est pas « elles jouent leurs clips » : un usage qui
        // attend le Studio, qui joue un repli ou qui n'a aucun clip mesuré, une banque sans aucun usage mesuré, une ligne
        // « attend le Studio » imprimée. Vide si chacune joue la sienne.
        static List<string> CeQuiAttendLeStudio(Mixage.Releve releve)
        {
            var fautes = new List<string>();
            foreach (var banque in LES_CINQ_NEUVES)
            {
                var sons = releve.Sons.Where(s => s.BanqueDeLaLigne == banque).ToList();
                if (sons.Count == 0) fautes.Add("aucun son de la banque " + banque + " n'est mesuré");
                foreach (var son in sons)
                {
                    if (son.Attente != null) fautes.Add(banque + " (" + son.Usage + ") " + son.Attente);
                    else if (son.Banque != son.BanqueDeLaLigne) fautes.Add(banque + " (" + son.Usage + ") joue " + son.Banque);
                    else if (son.ClipMesure == null) fautes.Add(banque + " (" + son.Usage + ") n'a aucun clip mesuré");
                }
            }
            if (releve.Texte().Contains(Mixage.ATTEND_LE_STUDIO)) fautes.Add("le relevé imprime une ligne « " + Mixage.ATTEND_LE_STUDIO.Trim() + " »");
            return fautes;
        }

        // Rouge d'abord : sans l'une des cinq banques, le même contrôle voit la banque qui attend le Studio ; avec le catalogue
        // livré, aucune des cinq n'attend, chacune joue ses clips, et chacune a des sons mesurés.
        [Test]
        public void LesCinqBanquesDuCombatJouentLeursClipsSansAttendreLeStudio()
        {
            foreach (var banque in LES_CINQ_NEUVES)
            {
                var sans = CeQuiAttendLeStudio(Mesurer(CatalogueLivreSans(banque)));
                Assert.That(sans, Is.Not.Empty, "sans la banque " + banque + ", le contrôle ne voit rien : il ne prouve rien");
                Assert.That(sans.Any(f => f.Contains(banque)), Is.True, "sans la banque " + banque + ", le contrôle ne la nomme pas :\n" + string.Join("\n", sans));
            }
            var releve = Mesurer();
            TestContext.WriteLine(releve.Texte());
            Assert.That(CeQuiAttendLeStudio(releve), Is.Empty, "une banque du combat attend le Studio ou joue un repli");
            foreach (var banque in LES_CINQ_NEUVES)
                Assert.That(releve.Sons.Count(s => s.BanqueDeLaLigne == banque && s.ClipMesure != null), Is.GreaterThan(0), "aucun son de la banque " + banque + " n'est mesuré");
            Assert.That(releve.Fautes, Is.Empty, "le mixage livré est refusé :\n" + string.Join("\n", releve.Fautes));
            Assert.That(releve.Code, Is.EqualTo(Mixage.CODE_ACCEPTE));
        }

        // Une copie des réglages livrés du héros.
        ReglagesDuHeros HerosCopie() => Poser(Object.Instantiate(HerosLivre()));

        // Le relevé livré, accepté : sans lui, les essais qui le dégradent ne prouvent rien.
        static Mixage.Releve ReleveLivreAccepte()
        {
            var releve = Mesurer();
            TestContext.WriteLine(releve.Texte());
            Assert.That(releve.Fautes, Is.Empty, "le mixage livré est refusé :\n" + string.Join("\n", releve.Fautes));
            return releve;
        }

        // Une copie du catalogue livré dont la banque `cle` a les clips `clips`.
        CatalogueDesAssetsStudio CatalogueAvec(string cle, AudioClip[] clips)
        {
            var copie = Poser(Object.Instantiate(CatalogueLivre()));
            int i = copie.sons.FindIndex(s => s.cle == cle);
            Assert.That(i, Is.GreaterThanOrEqualTo(0), "le catalogue livré n'a pas la banque " + cle);
            copie.sons[i] = new EntreeSonStudio { cle = cle, clips = clips };
            return copie;
        }

        // ------------------------------- la marge et la crête du jeu livré

        // Rouge d'abord : chaque variation de chaque banque de coups, à chacun de ses usages, dépasse la musique de la marge.
        [Test]
        public void ChaqueSonDeCoupLivreDepasseLaMusiqueDeLaMarge()
        {
            var releve = Mesurer();
            var mixage = MixageLivre();
            TestContext.WriteLine(releve.Texte());
            var juges = releve.Sons.Where(s => s.Juge).ToList();
            // Chaque banque des coups est mesurée sur elle-même, non sur un repli : une banque sans aucun son mesuré échoue.
            // Une banque qui a un usage jugé sur la musique y est mesurée ; les autres (le sifflement `lame`, l'ennemi
            // touché) le sont sous le claquement de leur coup.
            var banquesSurLaMusique = Mixage.Usages(HerosLivre()).Where(u => u.SurLaMusique).Select(u => u.Banque).ToList();
            foreach (var banque in HabilleurStudio.BANQUES_DES_COUPS)
            {
                Assert.That(releve.Sons.Count(s => s.ClipMesure != null && s.Banque == banque && s.BanqueDeLaLigne == banque), Is.GreaterThan(0), "aucun son de la banque " + banque + " n'est mesuré sur elle-même");
                if (banquesSurLaMusique.Contains(banque))
                    Assert.That(juges.Count(s => s.Banque == banque), Is.GreaterThan(0), "aucun son de la banque " + banque + " n'est jugé sur la musique");
            }
            // Chaque usage jugé sur la musique se mesure sur la banque qui joue vraiment : la sienne, ou son repli, imprimé
            // « attend le Studio » sans faute. Les sifflements et l'ennemi touché ne sont pas jugés sur la musique.
            var surLaMusique = Mixage.Usages(HerosLivre()).Where(u => u.SurLaMusique).ToList();
            int attendus = surLaMusique.Sum(u => HabilleurStudio.SonQuiJoue(CatalogueLivre(), u.Ligne, out string joue, out _) ? CatalogueLivre().ClipsSon(joue).Count(c => c != null) : 0);
            Assert.That(juges, Has.Count.EqualTo(attendus), "chaque variation de chaque usage jugé sur la musique n'est pas mesurée une fois");
            Assert.That(juges.Select(s => s.Usage).Distinct(), Is.EquivalentTo(surLaMusique.Select(u => u.Nom).Distinct()), "un usage jugé sur la musique n'est pas mesuré, ou un sifflement l'est");
            var sous = juges.Where(s => !(s.Marge >= mixage.margeDesCoupsSurLaMusique)).Select(s => s.Banque + " (" + s.Usage + ", " + s.Clip + ") : " + s.Marge.ToString("F2") + " dB").ToList();
            Assert.That(sous, Is.Empty, "des sons de coups ne dépassent pas la musique de " + mixage.margeDesCoupsSurLaMusique + " dB :\n" + string.Join("\n", sous));
            Assert.That(releve.Fautes, Is.Empty, string.Join("\n", releve.Fautes));
            Assert.That(releve.Code, Is.EqualTo(Mixage.CODE_ACCEPTE));
        }

        [Test]
        public void LaCreteDuMorceauAPleinesCouchesTientSousLeMaximum()
        {
            var musique = MusiqueLivree();
            var mixage = MixageLivre();
            Assert.That(musique.Pistes, Has.Count.EqualTo(PistesDuMorceau.Noms.Count), "le morceau mesuré n'a pas ses quatre couches ouvertes");
            double crete = NiveauxDuSon.Crete(musique.Pistes, mixage.niveauDeLaMusique);
            TestContext.WriteLine(musique.Nom + " : crête " + crete.ToString("F3"));
            Assert.That(crete, Is.GreaterThan(0), "le morceau est muet : le contrôle ne prouve rien");
            Assert.That(crete, Is.LessThanOrEqualTo(mixage.creteMaximaleDeLaMusique), "la crête du morceau à pleines couches dépasse le maximum");
            Assert.That(Mesurer(musique: musique).Crete, Is.EqualTo(crete).Within(1e-9), "le relevé ne dit pas la crête à pleines couches");
        }

        [Test]
        public void ChaqueBanqueQueNommeUneLigneDImpactASesClips()
        {
            var heros = HerosLivre();
            var catalogue = CatalogueLivre();
            // Chaque ligne d'impact : les champs de tête, chaque coup de la suite et le coup de dash.
            var lignes = typeof(ReglagesDuHeros).GetFields(BindingFlags.Public | BindingFlags.Instance).Where(f => f.FieldType == typeof(ImpactDUnCoup))
                .Select(f => (nom: f.Name, ligne: (ImpactDUnCoup)f.GetValue(heros))).ToList();
            for (int i = 0; i < heros.suiteDeLAttaque.Length; i++) lignes.Add(("suiteDeLAttaque[" + i + "].impact", heros.suiteDeLAttaque[i].impact));
            lignes.Add(("coupDeDash.impact", heros.coupDeDash.impact));
            Assert.That(lignes, Is.Not.Empty, "aucune ligne d'impact lue : le contrôle ne prouve rien");
            foreach (var (nom, ligne) in lignes)
            {
                Assert.That(ligne.banque, Is.Not.Empty, nom + " ne nomme aucune banque");
                // Une banque que le Studio n'a pas encore livrée joue son repli : la ligne sonne quand même.
                Assert.That(HabilleurStudio.SonQuiJoue(catalogue, ligne.Son, out string joue, out _), Is.True, nom + " nomme la banque " + ligne.banque + ", sans clip au catalogue livré ni repli qui en ait");
                Assert.That(catalogue.ClipsSon(joue).Count(c => c != null), Is.GreaterThan(0), nom + " joue " + joue + ", sans clip");
            }
            var claquements = Mixage.Usages(heros).Where(u => u.Genre == Mixage.GenreDUsage.Claquement).Select(u => u.Nom).ToList();
            Assert.That(claquements, Is.EquivalentTo(lignes.Select(l => l.nom)), "le relevé ne mesure pas chaque ligne d'impact comme un claquement");
        }

        // ------------------------------- le contrôle sait échouer

        [Test]
        public void UneBanqueVideEchoue()
        {
            ReleveLivreAccepte();
            var releve = Mesurer(CatalogueAvec(HabilleurStudio.SON_DASH, new AudioClip[0]));
            Assert.That(releve.Fautes.Any(f => f.Contains("banque " + HabilleurStudio.SON_DASH)), Is.True, "une banque de coups vide n'est pas vue :\n" + releve.Texte());
            Assert.That(releve.Code, Is.EqualTo(Mixage.CODE_SOUS_LA_MARGE));
        }

        // ------------------------------- le repli et l'écart sous le claquement

        // Les replis restent dans la donnée, pour un son qu'on refait. Avec une copie du catalogue livré sans les cinq banques du
        // combat : chaque sifflement s'imprime « attend le Studio, joue dash » et sonne sous son claquement de l'écart voulu ;
        // le claquement lourd et le coup de dash jouent `impact` ; l'ennemi touché, sans repli, est « attend le Studio,
        // muet », sans faute ; le relevé est accepté.
        [Test]
        public void UnCatalogueSansLesCinqBanquesFaitJouerLesReplisSansFaute()
        {
            var mixage = MixageLivre();
            var releve = Mesurer(CatalogueLivreSansLesCinq());
            string texte = releve.Texte();
            TestContext.WriteLine(texte);
            var sifflements = Mixage.Usages(HerosLivre()).Where(u => u.Genre == Mixage.GenreDUsage.Sifflement).ToList();
            Assert.That(sifflements, Has.Count.EqualTo(HerosLivre().suiteDeLAttaque.Length + 2), "le relevé n'a pas un sifflement par coup de la suite, pour le coup de dash et la spéciale");
            foreach (var usage in sifflements)
            {
                var sons = releve.Sons.Where(s => s.Usage == usage.Nom).ToList();
                Assert.That(sons, Is.Not.Empty, usage.Nom + " n'est pas mesuré : le contrôle ne prouve rien");
                Assert.That(sons.All(s => s.Attente == Mixage.ATTEND_LE_STUDIO + Mixage.JOUE + HabilleurStudio.SON_DASH), Is.True, usage.Nom + " ne s'imprime pas « attend le Studio, joue dash »");
                Assert.That(sons.All(s => !s.Juge && s.SousLe != null), Is.True, usage.Nom + " est jugé sur la musique, ou sous aucun claquement");
                Assert.That(sons.Min(s => s.EcartSousLeClaquement), Is.GreaterThanOrEqualTo(mixage.ecartSousLeClaquement), usage.Nom + " ne sonne pas assez sous son claquement");
            }
            Assert.That(texte, Does.Contain(Mixage.ATTEND_LE_STUDIO + Mixage.JOUE + HabilleurStudio.SON_DASH), "le relevé n'imprime pas « attend le Studio, joue dash »");
            Assert.That(releve.Sons.Where(s => s.Usage == "suiteDeLAttaque[2].impact").All(s => s.Banque == HabilleurStudio.SON_IMPACT && s.Attente != null), Is.True, "le troisième coup ne joue pas son repli impact en attendant le Studio");
            var touche = releve.Sons.Where(s => s.Usage == nameof(ReglagesDuHeros.sonDeLEnnemiTouche)).ToList();
            Assert.That(touche, Has.Count.EqualTo(1), "l'ennemi touché muet n'a pas sa ligne");
            Assert.That(touche[0].Attente, Is.EqualTo(Mixage.ATTEND_LE_STUDIO + Mixage.MUET), "l'ennemi touché sans banque ni repli ne s'imprime pas « attend le Studio, muet »");
            Assert.That(releve.Fautes, Is.Empty, "le relevé du catalogue livré est refusé :\n" + string.Join("\n", releve.Fautes));
            Assert.That(releve.Code, Is.EqualTo(Mixage.CODE_ACCEPTE));
        }

        // Rouge d'abord : un sifflement monté au niveau de son claquement (sa banque, son volume) ne sonne plus sous lui, est
        // vu et nommé, et le relevé sort 1.
        [Test]
        public void UnSifflementMonteAuNiveauDeSonClaquementEstVu()
        {
            ReleveLivreAccepte();
            var heros = HerosCopie();
            var claquement = heros.suiteDeLAttaque[0].impact;
            Assert.That(HabilleurStudio.SonQuiJoue(CatalogueLivre(), claquement.Son, out string joue, out _), Is.True, "le premier coup ne claque pas : le test ne prouve rien");
            heros.suiteDeLAttaque[0].sifflement = new LigneDeSon { banque = joue, volume = claquement.volume, hauteur = claquement.hauteur };
            var releve = Mesurer(heros: heros);
            TestContext.WriteLine(releve.Texte());
            var sons = releve.Sons.Where(s => s.Usage == "suiteDeLAttaque[0].sifflement").ToList();
            Assert.That(sons, Is.Not.Empty, "le sifflement monté n'est pas mesuré : le test ne prouve rien");
            Assert.That(sons.Min(s => s.EcartSousLeClaquement), Is.LessThanOrEqualTo(0), "un sifflement au niveau de son claquement sonne encore sous lui");
            Assert.That(releve.Fautes.Any(f => f.Contains("suiteDeLAttaque[0].sifflement") && f.Contains("sous son claquement")), Is.True, "le sifflement monté n'est pas vu :\n" + string.Join("\n", releve.Fautes));
            Assert.That(releve.Code, Is.EqualTo(Mixage.CODE_SOUS_LA_MARGE));
        }

        // Rouge d'abord : un claquement dont la banque est vide et qui n'a pas de repli est muet, et c'est une faute ; le même
        // avec un repli joue ce repli, sans faute.
        [Test]
        public void UneBanqueVideSansRepliSurUnClaquementEstUneFaute()
        {
            ReleveLivreAccepte();
            const string ABSENTE = "absente_du_catalogue";
            var sansRepli = HerosCopie();
            sansRepli.suiteDeLAttaque[0].impact.banque = ABSENTE;
            sansRepli.suiteDeLAttaque[0].impact.repli = null;
            sansRepli.suiteDeLAttaque[0].impact.hauteurDuRepli = 0;
            var releve = Mesurer(heros: sansRepli);
            Assert.That(releve.Fautes.Any(f => f.Contains(ABSENTE) && f.Contains("suiteDeLAttaque[0].impact") && f.Contains(Mixage.MUET)), Is.True, "un claquement muet n'est pas une faute :\n" + releve.Texte());
            Assert.That(releve.Sons.Single(s => s.Usage == "suiteDeLAttaque[0].impact").Attente, Is.EqualTo(Mixage.ATTEND_LE_STUDIO + Mixage.MUET), "le claquement muet ne s'imprime pas « attend le Studio, muet »");
            Assert.That(releve.Code, Is.EqualTo(Mixage.CODE_SOUS_LA_MARGE));

            var avecRepli = HerosCopie();
            avecRepli.suiteDeLAttaque[0].impact.banque = ABSENTE;
            avecRepli.suiteDeLAttaque[0].impact.repli = HabilleurStudio.SON_IMPACT;
            avecRepli.suiteDeLAttaque[0].impact.hauteurDuRepli = 1;
            releve = Mesurer(heros: avecRepli);
            Assert.That(releve.Fautes, Is.Empty, "un claquement qui joue son repli est une faute :\n" + string.Join("\n", releve.Fautes));
            Assert.That(releve.Sons.Where(s => s.Usage == "suiteDeLAttaque[0].impact").All(s => s.Attente == Mixage.ATTEND_LE_STUDIO + Mixage.JOUE + HabilleurStudio.SON_IMPACT), Is.True, "le claquement qui joue son repli ne s'imprime pas « attend le Studio, joue impact »");
        }

        [Test]
        public void LaPlusFaibleVariationAffaiblieDeDouzeDecibelsEstVue()
        {
            var livre = ReleveLivreAccepte();
            var plusFaible = livre.Sons.Where(s => s.Juge).OrderBy(s => s.Marge).First();
            var source = plusFaible.ClipMesure;
            var donnees = Mixage.Echantillons(source);
            float rapport = (float)NiveauxDuSon.Rapport(-AFFAIBLISSEMENT_DB);
            for (int i = 0; i < donnees.Length; i++) donnees[i] *= rapport;
            var affaibli = Poser(AudioClip.Create(source.name + " affaibli", source.samples, source.channels, source.frequency, false));
            affaibli.SetData(donnees, 0);
            var clips = CatalogueLivre().ClipsSon(plusFaible.Banque).Select(c => c == source ? affaibli : c).ToArray();

            var releve = Mesurer(CatalogueAvec(plusFaible.Banque, clips));
            var mesure = releve.Sons.Single(s => s.Juge && s.ClipMesure == affaibli && s.Usage == plusFaible.Usage);
            Assert.That(mesure.Marge, Is.EqualTo(plusFaible.Marge - AFFAIBLISSEMENT_DB).Within(PRECISION_DB), "le clip affaibli de 12 dB ne perd pas 12 dB de marge");
            Assert.That(releve.Fautes.Any(f => f.Contains(affaibli.name)), Is.True, "la variation affaiblie de 12 dB n'est pas vue sous la marge :\n" + releve.Texte());
            Assert.That(releve.Code, Is.EqualTo(Mixage.CODE_SOUS_LA_MARGE));
        }

        [Test]
        public void UneMusiqueMonteeAuDessusDesCoupsEstVue()
        {
            var livre = ReleveLivreAccepte();
            double plusFaible = livre.Sons.Where(s => s.Juge).Min(s => s.Marge);
            var montee = Poser(Object.Instantiate(MixageLivre()));
            montee.niveauDeLaMusique *= (float)NiveauxDuSon.Rapport(plusFaible + MUSIQUE_AU_DESSUS_DB);
            montee.creteMaximaleDeLaMusique = float.MaxValue;

            var releve = Mesurer(mixage: montee);
            Assert.That(releve.Sons.Where(s => s.Juge).Min(s => s.Marge), Is.EqualTo(-MUSIQUE_AU_DESSUS_DB).Within(PRECISION_DB), "la musique montée ne passe pas au-dessus du coup le plus faible");
            Assert.That(releve.Fautes, Is.Not.Empty, "une musique montée au-dessus des coups n'est pas vue");
            Assert.That(releve.Code, Is.EqualTo(Mixage.CODE_SOUS_LA_MARGE));
        }

        [Test]
        public void UneCreteTropHauteEstVue()
        {
            var livre = ReleveLivreAccepte();
            var serre = Poser(Object.Instantiate(MixageLivre()));
            serre.creteMaximaleDeLaMusique = (float)(livre.Crete / 2);
            var releve = Mesurer(mixage: serre);
            Assert.That(releve.Fautes.Any(f => f.Contains("crête")), Is.True, "une crête au-delà du maximum n'est pas vue :\n" + releve.Texte());
            Assert.That(releve.Sons.Where(s => s.Juge).Min(s => s.Marge), Is.EqualTo(livre.Sons.Where(s => s.Juge).Min(s => s.Marge)).Within(1e-9), "le maximum de la crête change les marges");
        }

        [Test]
        public void UnMorceauMuetEstVu()
        {
            var musique = MusiqueLivree();
            var muette = new Mixage.MusiqueMesuree
            {
                Nom = "un morceau muet",
                Pistes = musique.Pistes.Select(p => new float[p.Length]).ToList(),
                Canaux = musique.Canaux,
                Frequence = musique.Frequence,
                Carte = musique.Carte,
                TempsParMesure = musique.TempsParMesure,
            };
            var releve = Mesurer(musique: muette);
            Assert.That(releve.Fautes, Is.Not.Empty, "un morceau muet donne une marge à tout coup");
            Assert.That(releve.Code, Is.EqualTo(Mixage.CODE_SOUS_LA_MARGE));
        }

        // ------------------------------- le tableau des règles

        const string TITRE_DU_MIXAGE = "## Le mixage";

        // Le tableau des réglages du mixage dit, champ par champ, la valeur de son asset : chaque champ chiffré de
        // `ReglagesDuMixage` y a sa ligne, et aucune ligne ne parle d'un champ qui n'existe pas.
        [Test]
        public void LeTableauDesReglagesDuMixageEstEgalALAsset()
        {
            string chemin = ReglesDuHerosTests.CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DU_MIXAGE);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DU_MIXAGE + " »");

            var tableau = ReglesDuHerosTests.Tableau(section);
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la section « Le mixage » : le contrôle ne prouve rien");

            var champs = ReglesDuHerosTests.ChampsChiffres(MixageLivre());
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");

            var fautes = ReglesDuHerosTests.Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau du mixage de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        // Le contrôle sait échouer : le même tableau, face à un asset dont la marge est plus haute de 1, donne une faute.
        [Test]
        public void UnTableauDuMixageFauxDonneDesFautes()
        {
            string chemin = ReglesDuHerosTests.CheminDesRegles;
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DU_MIXAGE);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DU_MIXAGE + " »");
            var tableau = ReglesDuHerosTests.Tableau(section);
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la section « Le mixage » : le contrôle ne prouve rien");

            var faux = Poser(Object.Instantiate(MixageLivre()));
            faux.margeDesCoupsSurLaMusique += 1;
            var fautes = ReglesDuHerosTests.Fautes(tableau, ReglesDuHerosTests.ChampsChiffres(faux));
            Assert.That(fautes, Is.Not.Empty, "un tableau face à un asset changé ne donne aucune faute : le contrôle ne prouve rien");
            Assert.That(fautes.Any(f => f.StartsWith("margeDesCoupsSurLaMusique")), Is.True, "la marge changée n'est pas vue :\n" + string.Join("\n", fautes));
        }

        // ------------------------------- les familles en scène

        static readonly Vector3 AILLEURS = new Vector3(-900, 0, 900);
        const int IMAGES_PAR_TEMPS = SalleLivreeEnEssai.IMAGES_PAR_TEMPS;
        const double TEMPS_DE_L_ENTREE = 8.5;
        const int TEMPS_DU_COMBAT = 60;
        const int VIE_DU_HEROS = 100000;
        const float ECART_M = 0.2f;

        // Rouge d'abord : après une salle jouée par un héros scripté, que suit un habilleur sur le catalogue livré, chaque
        // source audio de la scène est rangée dans sa famille, au niveau de sa famille.
        [Test]
        public void ApresUneSalleJoueeChaqueSourceEstRangeeDansSaFamille()
        {
            var reglagesDeLaSalle = Poser(Object.Instantiate(PremierCoupTests.ReglagesLivres()));
            using (var essai = new SalleLivreeEnEssai(PremierCoupTests.TexteLivre(), reglagesDeLaSalle, AILLEURS))
            {
                var heros = essai.Heros;
                heros.reglages.pointsDeVie = VIE_DU_HEROS;
                var habilleur = Poser(new GameObject("Habilleur d'essai")).AddComponent<HabilleurStudio>();
                habilleur.catalogue = CatalogueLivre();
                habilleur.Suivre(heros);

                essai.PlacerLeHerosDansLeCercle();
                Assert.That(essai.Salle.HerosDansLeCercle(), Is.True, "le héros n'est pas dans le cercle : il ne lance pas la salle");
                float dt = (float)(essai.DureeDUnTemps / IMAGES_PAR_TEMPS);
                for (int i = 0; i < TEMPS_DU_COMBAT * IMAGES_PAR_TEMPS; i++)
                {
                    double t = TEMPS_DE_L_ENTREE + (double)i / IMAGES_PAR_TEMPS;
                    essai.Image(t);
                    if (i % IMAGES_PAR_TEMPS == 0)
                    {
                        var cible = essai.Salle.Ennemis.Where(e => e != null && e.Touchable)
                            .OrderBy(e => Vector3.Distance(e.transform.position, heros.transform.position)).FirstOrDefault();
                        if (cible != null) heros.Commander(ActionDuHeros.Attaque, Approcher(essai, cible));
                    }
                    heros.Avancer(dt);
                }
                Assert.That(essai.Salle.VaguesParties, Is.GreaterThan(0), "aucune vague n'est entrée : la salle ne prouve rien");
                Assert.That(habilleur.SonsPartis.Count(s => s.famille == FamilleDuSon.Coups), Is.GreaterThan(0), "aucun son de coup n'est parti : la salle ne prouve rien");

                var sources = Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                var familles = sources.Select(s => s.GetComponent<SourceDuMixage>()).Where(r => r != null).Select(r => r.Famille).ToList();
                TestContext.WriteLine(sources.Length + " sources : " + string.Join(", ", familles.GroupBy(f => f).Select(g => g.Key + " " + g.Count())));
                Assert.That(familles, Has.Member(FamilleDuSon.Musique), "aucune source du morceau n'est vue : le contrôle ne prouve rien");
                Assert.That(familles, Has.Member(FamilleDuSon.Coups), "aucune source des coups n'est vue : le contrôle ne prouve rien");
                Assert.That(essai.Horloge.GetComponentsInChildren<AudioSource>(true), Has.Length.EqualTo(PistesDuMorceau.Noms.Count), "le morceau ne joue pas ses quatre couches sur leurs sources");
                var fautes = Mixage.SourcesHorsDuMixage(sources, MixageLivre());
                Assert.That(fautes, Is.Empty, "des sources jouent hors du mixage :\n" + string.Join("\n", fautes));
            }
        }

        // Pose le héros au bord de `cible`, tourné vers elle : rend la direction de son coup, dans le plan du sol.
        static Vector2 Approcher(SalleLivreeEnEssai essai, Cible cible)
        {
            var heros = essai.Heros;
            var vers = cible.transform.position - heros.transform.position;
            vers.y = 0;
            if (vers.sqrMagnitude < 1e-6f) vers = Vector3.forward;
            vers.Normalize();
            var place = cible.transform.position - vers * (cible.Rayon + heros.Corps.radius + ECART_M);
            place.y = essai.HauteurDuHeros;
            heros.Placer(place);
            Physics.SyncTransforms();
            return new Vector2(vers.x, vers.z);
        }

        [Test]
        public void UneSourcePoseeSansFamilleOuAUnAutreVolumeEstVue()
        {
            var mixage = MixageLivre();
            var sansFamille = Poser(new GameObject("Source sans famille", typeof(AudioSource))).GetComponent<AudioSource>();
            var rangee = SourceDuMixage.Ranger(Poser(new GameObject("Source rangée")), FamilleDuSon.Coups);
            Assert.That(Mixage.SourcesHorsDuMixage(new[] { rangee }, mixage), Is.Empty, "une source rangée par le mixage est vue hors du mixage");

            var fautes = Mixage.SourcesHorsDuMixage(new[] { sansFamille, rangee }, mixage);
            Assert.That(fautes, Has.Count.EqualTo(1));
            Assert.That(fautes[0], Does.Contain("Source sans famille"), "une source sans famille n'est pas vue");

            rangee.volume = mixage.niveauDesCoups / 2;
            fautes = Mixage.SourcesHorsDuMixage(new[] { rangee }, mixage);
            Assert.That(fautes, Has.Count.EqualTo(1), "une source à un autre volume que sa famille n'est pas vue");
            Assert.That(fautes[0], Does.Contain("Source rangée"));
        }
    }
}
