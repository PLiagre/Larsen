using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les sons des coups, sur le héros de l'arène, avec les réglages livrés :
    //   - chaque ligne de son livrée est réglée ; une ligne remise à zéro est une faute nommée (`FautesDesSons`), dite au
    //     journal au démarrage du héros, qui reste allumé et joue ;
    //   - chaque coup de la suite, le coup de dash et la spéciale annoncent leur départ (`UnCoupPart`) une fois, avec le
    //     sifflement de leur ligne, à l'image où ils partent : dans l'appel de la pression, ou, gardés, au pas où ils
    //     partent ; un appui perdu et l'ultime n'annoncent rien ;
    //   - le volume et la hauteur d'une ligne se lisent sous leurs plafonds, et le champ muet retire le repli d'un
    //     sifflement ;
    //   - l'habilleur du Studio fait partir un sifflement et un seul par coup qui part, à l'image où il part, au volume et à
    //     la hauteur de sa ligne ; un appui perdu ne siffle pas, l'ultime ne joue que sa banque ; chaque ligne joue sa banque
    //     quand elle est livrée, sinon son repli à la hauteur du repli, sinon rien, et le dit une fois au journal ; une ligne
    //     réglée au-delà part ramenée au plafond, et le champ muet fait taire le sifflement d'emprunt ;
    //   - le tableau « Les sons des coups » de `docs/REGLES.md` dit, case par case, ce que l'asset dit.
    public class SonsDesCoupsTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-450, 0, 450);
        // Le pas d'une image du joueur scripté : 5 ms.
        const float PAS = 0.005f;
        const int PAS_MAXIMAL = 2000;

        // Un départ annoncé : le coup, son sifflement, et le numéro d'attaque de l'automate à l'annonce.
        struct Depart
        {
            public ActionDuHeros action;
            public LigneDeSon sifflement;
            public int numero;
        }

        ReglagesDuHeros r;
        ControleDuHeros controle;
        readonly List<Object> aDetruire = new List<Object>();
        readonly List<Depart> departs = new List<Depart>();

        [SetUp]
        public void Preparer() => r = HerosTests.ReglageLivre();

        [TearDown]
        public void Ranger()
        {
            for (int i = aDetruire.Count - 1; i >= 0; i--)
                if (aDetruire[i] != null) Object.DestroyImmediate(aDetruire[i]);
            aDetruire.Clear();
            departs.Clear();
            controle = null;
            if (r != null) Object.DestroyImmediate(r);
        }

        void PoserLeHeros()
        {
            var objet = new GameObject("Héros des sons");
            aDetruire.Add(objet);
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = r;
            controle.Placer(AILLEURS);
            controle.UnCoupPart += (action, ligne) => departs.Add(new Depart { action = action, sifflement = ligne, numero = controle.Automate.NumeroDAttaque });
            Physics.SyncTransforms();
        }

        // Hors du mode Jeu, Unity n'appelle pas Awake : le test l'appelle comme il le ferait au démarrage. Le rendu des
        // traces qu'il pose à part dans la scène part avec le test.
        void Demarrer(ControleDuHeros heros)
        {
            typeof(ControleDuHeros).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(heros, null);
            aDetruire.Add(heros.Traces.gameObject);
        }

        // Fait passer des pas jusqu'à ce que le héros soit libre.
        void JusquALaLiberte()
        {
            for (int i = 0; i < PAS_MAXIMAL && controle.Automate.Etat != EtatDuHeros.Libre; i++) controle.Avancer(PAS);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros ne redevient pas libre");
        }

        // Les cinq banques que le Studio doit livrer pour ce combat.
        static readonly string[] LES_CINQ_NEUVES =
        {
            HabilleurStudio.SON_LAME, HabilleurStudio.SON_IMPACT_LOURD, HabilleurStudio.SON_COUP_DE_DASH,
            HabilleurStudio.SON_ENNEMI_TOUCHE, HabilleurStudio.SON_ENNEMI_TOMBE,
        };

        // Un catalogue d'essai qui a une variation sous chaque clé de `cles`, et rien d'autre.
        CatalogueDesAssetsStudio CatalogueForge(params string[] cles)
        {
            var catalogue = ScriptableObject.CreateInstance<CatalogueDesAssetsStudio>();
            aDetruire.Add(catalogue);
            foreach (string cle in cles)
            {
                var clip = AudioClip.Create(cle + "_1", 1024, 1, 48000, false);
                aDetruire.Add(clip);
                Assert.That(catalogue.Assigner("sfx:" + cle, new Object[] { clip }, out string erreur), Is.True, erreur);
            }
            return catalogue;
        }

        // Une copie du catalogue livré sans les cinq banques neuves : ce que le jeu joue tant que le Studio ne les a pas
        // livrées, quel que soit le jour où il le fait.
        CatalogueDesAssetsStudio CatalogueLivreSansLesCinq()
        {
            var livre = Resources.Load<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.NOM_RESSOURCE);
            Assert.That(livre, Is.Not.Null, "le catalogue du Studio n'est pas livré");
            var copie = Object.Instantiate(livre);
            aDetruire.Add(copie);
            copie.sons.RemoveAll(s => LES_CINQ_NEUVES.Contains(s.cle));
            Assert.That(copie.ClipsSon(HabilleurStudio.SON_DASH).Any(c => c != null), Is.True, "le catalogue livré n'a pas dash, le repli des sifflements : le test ne prouve rien");
            Assert.That(copie.ClipsSon(HabilleurStudio.SON_IMPACT).Any(c => c != null), Is.True, "le catalogue livré n'a pas impact, le repli des claquements : le test ne prouve rien");
            return copie;
        }

        HabilleurStudio PoserLHabilleur(CatalogueDesAssetsStudio catalogue)
        {
            var hote = new GameObject("Habilleur des sons");
            aDetruire.Add(hote);
            var habilleur = hote.AddComponent<HabilleurStudio>();
            habilleur.catalogue = catalogue;
            habilleur.Suivre(controle);
            return habilleur;
        }

        // `parti` est le son de `ligne`, joué de la banque `cle` à la hauteur `hauteur`, au volume de la ligne, dans les coups.
        static void AssertLeSon(HabilleurStudio.SonParti parti, LigneDeSon ligne, string cle, float hauteur, string qui)
        {
            Assert.That(parti.banqueDeLaLigne, Is.EqualTo(ligne.banque), qui + " : le son ne vient pas de sa ligne");
            Assert.That(parti.cle, Is.EqualTo(cle), qui + " : le son ne joue pas la banque " + cle);
            Assert.That(parti.hauteur, Is.EqualTo(hauteur), qui + " : le son n'est pas à la hauteur de ce qui joue");
            Assert.That(parti.volume, Is.EqualTo(ligne.volume), qui + " : le son n'est pas au volume de sa ligne");
            Assert.That(parti.famille, Is.EqualTo(FamilleDuSon.Coups), qui + " : le son ne part pas dans les coups");
        }

        static void AssertMemeLigne(LigneDeSon vue, LigneDeSon attendue, string qui)
        {
            Assert.That(vue.banque, Is.EqualTo(attendue.banque), qui + " : la banque n'est pas celle de sa ligne");
            Assert.That(vue.volume, Is.EqualTo(attendue.volume), qui + " : le volume n'est pas celui de sa ligne");
            Assert.That(vue.hauteur, Is.EqualTo(attendue.hauteur), qui + " : la hauteur n'est pas celle de sa ligne");
            Assert.That(vue.repli, Is.EqualTo(attendue.repli), qui + " : le repli n'est pas celui de sa ligne");
            Assert.That(vue.hauteurDuRepli, Is.EqualTo(attendue.hauteurDuRepli), qui + " : la hauteur du repli n'est pas celle de sa ligne");
        }

        // ------------------------------- les lignes réglées

        // Rouge d'abord : une ligne de sifflement remise à zéro est une faute nommée, dite au journal au démarrage ; le
        // héros reste allumé, et son attaque part.
        [Test]
        public void UneLigneDeSifflementNonRegleeEstUneFauteNommee()
        {
            Assert.That(r.FautesDesSons(), Is.Empty, "les lignes de son livrées ont des fautes : la preuve ne part pas du vert");

            r.suiteDeLAttaque[1].sifflement = default;
            r.sonDeLEnnemiTombe.hauteurDuRepli = 0;
            var fautes = r.FautesDesSons();
            Assert.That(fautes, Has.Count.EqualTo(2), string.Join(", ", fautes));
            Assert.That(fautes, Has.Some.EqualTo("le sifflement du coup 2 de la suite n'est pas réglé"));
            Assert.That(fautes, Has.Some.Contains("l'ennemi qui tombe"), "un repli nommé sans hauteur n'est pas une faute");
            Assert.That(r.Fautes(), Is.Empty, "un sifflement non réglé rend l'attaque injouable");

            PoserLeHeros();
            LogAssert.Expect(LogType.Warning, new Regex("^" + Regex.Escape(ControleDuHeros.PHRASE_SONS_NON_REGLES) + ".*coup 2 de la suite"));
            Demarrer(controle);
            Assert.That(controle.enabled, Is.True, "un sifflement non réglé éteint le héros");
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "l'attaque ne part pas");
        }

        [Test]
        public void LesLignesDeSonLivreesSontReglees()
        {
            var lignes = r.suiteDeLAttaque.Select(c => c.sifflement)
                .Concat(new[] { r.coupDeDash.sifflement, r.sifflementDeLaSpeciale, r.sonDeLEnnemiTouche, r.sonDeLEnnemiTombe }).ToList();
            Assert.That(lignes, Has.Count.EqualTo(r.suiteDeLAttaque.Length + 4), "les lignes de son ne sont pas toutes lues : le contrôle ne prouve rien");
            foreach (var ligne in lignes) Assert.That(ligne.EstReglee, Is.True, "la ligne " + ligne.banque + " n'est pas réglée");
            Assert.That(r.sonDeLEnnemiTouche.ARepli, Is.False, "l'ennemi touché a un repli : il doit rester muet tant que sa banque est vide");
            Assert.That(r.sonDeLEnnemiTombe.ARepli, Is.True, "l'ennemi qui tombe n'a pas de repli");
        }

        // ------------------------------- le départ annoncé

        // Chaque coup de la suite, puis le coup de dash et la spéciale annoncent leur départ une fois, avec leur sifflement,
        // à l'image où ils partent : le premier dans l'appel de sa pression, les deux suivants pressés pendant le coup
        // d'avant, gardés, au pas où ils partent.
        [Test]
        public void ChaqueCoupAnnonceSonDepartUneFoisAvecSonSifflement()
        {
            PoserLeHeros();
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "le premier coup ne part pas");
            Assert.That(departs, Has.Count.EqualTo(1), "le premier coup n'annonce pas son départ dans l'appel de sa pression");
            AssertMemeLigne(departs[0].sifflement, r.suiteDeLAttaque[0].sifflement, "le coup 1");

            for (int rang = 1; rang < r.suiteDeLAttaque.Length; rang++)
            {
                int numeroAvant = controle.Automate.NumeroDAttaque;
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.False, "le coup " + (rang + 1) + " part pendant l'élan du précédent : le test ne prouve rien");
                Assert.That(controle.Appui.Garde, Is.True, "l'appui du coup " + (rang + 1) + " n'est pas gardé");
                Assert.That(departs, Has.Count.EqualTo(rang), "un appui gardé annonce son départ à sa pression");
                for (int i = 0; i < PAS_MAXIMAL && controle.Automate.NumeroDAttaque == numeroAvant; i++)
                {
                    controle.Avancer(PAS);
                    if (controle.Automate.NumeroDAttaque == numeroAvant)
                        Assert.That(departs, Has.Count.EqualTo(rang), "le coup " + (rang + 1) + " annonce son départ avant de partir");
                }
                Assert.That(controle.Automate.NumeroDAttaque, Is.EqualTo(numeroAvant + 1), "l'appui gardé du coup " + (rang + 1) + " ne part pas");
                Assert.That(departs, Has.Count.EqualTo(rang + 1), "le coup " + (rang + 1) + " gardé n'annonce pas son départ au pas où il part");
                Assert.That(departs[rang].numero, Is.EqualTo(numeroAvant + 1), "l'annonce du coup " + (rang + 1) + " n'est pas celle de son départ");
                AssertMemeLigne(departs[rang].sifflement, r.suiteDeLAttaque[rang].sifflement, "le coup " + (rang + 1));
            }

            JusquALaLiberte();
            int faits = departs.Count;
            Assert.That(controle.Commander(ActionDuHeros.Dash, Vector2.up), Is.True, "le dash ne part pas");
            controle.Avancer(r.dureeDuDash / 2);
            Assert.That(departs, Has.Count.EqualTo(faits), "le dash annonce un coup");
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "le coup de dash ne part pas");
            Assert.That(controle.Automate.AttaqueEnCours.duDash, Is.True, "l'attaque pressée pendant le dash n'est pas le coup de dash : le test ne prouve rien");
            Assert.That(departs, Has.Count.EqualTo(faits + 1), "le coup de dash n'annonce pas son départ une fois");
            Assert.That(departs[faits].action, Is.EqualTo(ActionDuHeros.Attaque));
            AssertMemeLigne(departs[faits].sifflement, r.coupDeDash.sifflement, "le coup de dash");

            JusquALaLiberte();
            Assert.That(controle.Commander(ActionDuHeros.Speciale, Vector2.up), Is.True, "la spéciale ne part pas");
            Assert.That(departs, Has.Count.EqualTo(faits + 2), "la spéciale n'annonce pas son départ une fois");
            Assert.That(departs[faits + 1].action, Is.EqualTo(ActionDuHeros.Speciale));
            AssertMemeLigne(departs[faits + 1].sifflement, r.sifflementDeLaSpeciale, "la spéciale");

            JusquALaLiberte();
            Assert.That(departs, Has.Count.EqualTo(faits + 2), "un coup annonce son départ deux fois");
        }

        // Un appui refusé que sa fenêtre perd n'annonce rien, et l'ultime, qui n'a que sa banque, non plus.
        [Test]
        public void UnAppuiPerduEtLUltimeNAnnoncentAucunDepart()
        {
            PoserLeHeros();
            Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True, "la parade ne part pas");
            int numero = controle.Automate.NumeroDAttaque;
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.False, "l'attaque part pendant la parade : le test ne prouve rien");
            Assert.That(controle.Appui.Garde, Is.True, "l'attaque refusée n'est pas gardée");
            for (int i = 0; i < PAS_MAXIMAL && controle.Appui.Garde; i++) controle.Avancer(PAS);
            Assert.That(controle.Appui.Garde, Is.False, "l'appui gardé ne se perd pas");
            Assert.That(controle.Automate.NumeroDAttaque, Is.EqualTo(numero), "l'appui refusé est parti : le test ne prouve rien");
            Assert.That(departs, Is.Empty, "un appui perdu annonce un départ");

            JusquALaLiberte();
            for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) controle.Automate.Charger();
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.True, "l'ultime chargé ne part pas");
            JusquALaLiberte();
            Assert.That(departs, Is.Empty, "l'ultime annonce le départ d'un coup sifflé");
        }

        // ------------------------------- les plafonds et le sifflement d'emprunt

        [Test]
        public void UneLigneRegleeAuDelaDesPlafondsEstRamenee()
        {
            var ligne = new LigneDeSon { banque = "lame", volume = r.volumeMaximalDUnSon * 2, hauteur = r.hauteurMaximaleDUnSon * 2, repli = "dash", hauteurDuRepli = r.hauteurMinimaleDUnSon / 2 };
            var bornee = r.SonBorne(ligne);
            Assert.That(bornee.volume, Is.EqualTo(r.volumeMaximalDUnSon), "un volume au-delà n'est pas ramené au plafond");
            Assert.That(bornee.hauteur, Is.EqualTo(r.hauteurMaximaleDUnSon), "une hauteur au-delà n'est pas ramenée au plafond");
            Assert.That(bornee.hauteurDuRepli, Is.EqualTo(r.hauteurMinimaleDUnSon), "une hauteur de repli en deçà n'est pas ramenée au plancher");
            var livree = r.suiteDeLAttaque[0].sifflement;
            var telle = r.SonBorne(livree);
            Assert.That(telle.volume, Is.EqualTo(livree.volume), "une ligne livrée passe le plafond du volume");
            Assert.That(telle.hauteur, Is.EqualTo(livree.hauteur), "une ligne livrée passe les bornes de la hauteur");
            Assert.That(telle.hauteurDuRepli, Is.EqualTo(livree.hauteurDuRepli), "un repli livré passe les bornes de la hauteur");
        }

        [Test]
        public void LeChampMuetRetireLeRepliDUnSifflement()
        {
            var ligne = r.suiteDeLAttaque[0].sifflement;
            Assert.That(ligne.ARepli, Is.True, "le sifflement livré n'a pas de repli : le test ne prouve rien");
            Assert.That(r.sifflementsDEmpruntMuets, Is.False, "le sifflement d'emprunt est muet dans l'asset livré");
            AssertMemeLigne(r.SifflementQuiJoue(ligne), ligne, "le sifflement d'emprunt sonore");
            r.sifflementsDEmpruntMuets = true;
            var muet = r.SifflementQuiJoue(ligne);
            Assert.That(muet.ARepli, Is.False, "le champ muet laisse le repli du sifflement");
            Assert.That(muet.banque, Is.EqualTo(ligne.banque), "le champ muet change la banque du sifflement");
        }

        // ------------------------------- le sifflement, joué par l'habilleur

        // Rouge d'abord : chaque coup de la suite, le coup de dash et la spéciale lancés dans le vide font partir un
        // sifflement et un seul, à l'image où le coup part, au volume et à la hauteur de sa ligne ; un appui gardé ne siffle
        // qu'au pas où il part. Une liste de sons partis vide échoue.
        [Test]
        public void ChaqueCoupLanceDansLeVideFaitPartirUnSeulSifflement()
        {
            PoserLeHeros();
            var habilleur = PoserLHabilleur(CatalogueForge(HabilleurStudio.SON_LAME));
            var sons = habilleur.SonsPartis;

            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "le premier coup ne part pas");
            Assert.That(sons, Has.Count.EqualTo(1), "le premier coup ne fait pas partir un sifflement à sa pression");
            AssertLeSon(sons[0], r.suiteDeLAttaque[0].sifflement, HabilleurStudio.SON_LAME, r.suiteDeLAttaque[0].sifflement.hauteur, "le coup 1");

            for (int rang = 1; rang < r.suiteDeLAttaque.Length; rang++)
            {
                int numeroAvant = controle.Automate.NumeroDAttaque;
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.False, "le coup " + (rang + 1) + " part pendant l'élan du précédent : le test ne prouve rien");
                Assert.That(sons, Has.Count.EqualTo(rang), "un appui gardé siffle à sa pression");
                for (int i = 0; i < PAS_MAXIMAL && controle.Automate.NumeroDAttaque == numeroAvant; i++)
                {
                    controle.Avancer(PAS);
                    if (controle.Automate.NumeroDAttaque == numeroAvant)
                        Assert.That(sons, Has.Count.EqualTo(rang), "le coup " + (rang + 1) + " siffle avant de partir");
                }
                Assert.That(sons, Has.Count.EqualTo(rang + 1), "le coup " + (rang + 1) + " gardé ne siffle pas au pas où il part");
                var ligne = r.suiteDeLAttaque[rang].sifflement;
                AssertLeSon(sons[rang], ligne, HabilleurStudio.SON_LAME, ligne.hauteur, "le coup " + (rang + 1));
            }

            JusquALaLiberte();
            int faits = sons.Count;
            Assert.That(controle.Commander(ActionDuHeros.Dash, Vector2.up), Is.True, "le dash ne part pas");
            controle.Avancer(r.dureeDuDash / 2);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "le coup de dash ne part pas");
            Assert.That(controle.Automate.AttaqueEnCours.duDash, Is.True, "l'attaque pressée pendant le dash n'est pas le coup de dash : le test ne prouve rien");
            Assert.That(sons, Has.Count.EqualTo(faits + 1), "le coup de dash ne fait pas partir un seul sifflement");
            AssertLeSon(sons[faits], r.coupDeDash.sifflement, HabilleurStudio.SON_LAME, r.coupDeDash.sifflement.hauteur, "le coup de dash");

            JusquALaLiberte();
            Assert.That(controle.Commander(ActionDuHeros.Speciale, Vector2.up), Is.True, "la spéciale ne part pas");
            Assert.That(sons, Has.Count.EqualTo(faits + 2), "la spéciale ne fait pas partir un seul sifflement");
            AssertLeSon(sons[faits + 1], r.sifflementDeLaSpeciale, HabilleurStudio.SON_LAME, r.sifflementDeLaSpeciale.hauteur, "la spéciale");

            JusquALaLiberte();
            Assert.That(sons, Has.Count.EqualTo(faits + 2), "un coup siffle deux fois");
            Assert.That(controle.CoupsPortes, Is.EqualTo(0), "un coup lancé dans le vide touche une cible");
        }

        // Un appui refusé que sa fenêtre perd ne siffle pas ; l'ultime ne fait partir que sa banque.
        [Test]
        public void UnAppuiPerduNeSiffleEtLUltimeNeJoueQueSaBanque()
        {
            PoserLeHeros();
            var habilleur = PoserLHabilleur(CatalogueForge(HabilleurStudio.SON_LAME, HabilleurStudio.SON_ULTIME, HabilleurStudio.SON_PARADE));
            Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True, "la parade ne part pas");
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.False, "l'attaque part pendant la parade : le test ne prouve rien");
            for (int i = 0; i < PAS_MAXIMAL && controle.Appui.Garde; i++) controle.Avancer(PAS);
            Assert.That(controle.Appui.Garde, Is.False, "l'appui gardé ne se perd pas");
            Assert.That(habilleur.SonsPartis.Select(s => s.cle), Is.EqualTo(new[] { HabilleurStudio.SON_PARADE }), "un appui perdu siffle, ou la parade ne sonne pas : le test ne prouve rien");

            JusquALaLiberte();
            int avant = habilleur.SonsPartis.Count;
            for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) controle.Automate.Charger();
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.True, "l'ultime chargé ne part pas");
            JusquALaLiberte();
            var partis = habilleur.SonsPartis.Skip(avant).Select(s => s.cle).ToList();
            Assert.That(partis, Is.EqualTo(new[] { HabilleurStudio.SON_ULTIME }), "l'ultime fait partir autre chose que sa banque : " + string.Join(", ", partis));
        }

        // Tant que le Studio n'a pas livré `lame`, chaque sifflement joue son repli, `dash`, à la hauteur du repli.
        [Test]
        public void SansLameLeSifflementJoueSonRepliALaHauteurDuRepli()
        {
            PoserLeHeros();
            var habilleur = PoserLHabilleur(CatalogueLivreSansLesCinq());
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "le premier coup ne part pas");
            JusquALaLiberte();
            controle.Avancer(r.delaiDeLaSuite + r.fenetreDuCoupDeDash);
            Assert.That(controle.Commander(ActionDuHeros.Speciale, Vector2.up), Is.True, "la spéciale ne part pas");

            var sifflements = habilleur.SonsPartis.Where(s => s.banqueDeLaLigne == HabilleurStudio.SON_LAME).ToList();
            Assert.That(sifflements, Has.Count.EqualTo(2), "le coup et la spéciale ne font pas partir un sifflement chacun");
            var premier = r.suiteDeLAttaque[0].sifflement;
            Assert.That(premier.repli, Is.EqualTo(HabilleurStudio.SON_DASH), "le sifflement livré n'emprunte pas dash : le test ne prouve rien");
            AssertLeSon(sifflements[0], premier, HabilleurStudio.SON_DASH, premier.hauteurDuRepli, "le coup 1 sans lame");
            AssertLeSon(sifflements[1], r.sifflementDeLaSpeciale, HabilleurStudio.SON_DASH, r.sifflementDeLaSpeciale.hauteurDuRepli, "la spéciale sans lame");
        }

        // Chaque ligne du héros joue sa banque quand le catalogue l'a (les cinq clés neuves), et son repli à la hauteur du
        // repli avec le catalogue livré sans elles ; l'ennemi touché, sans repli, est alors muet.
        [Test]
        public void ChaqueLigneJoueSaBanqueLivreeSinonSonRepli()
        {
            var avecLesCinq = CatalogueForge(LES_CINQ_NEUVES.Concat(new[] { HabilleurStudio.SON_IMPACT, HabilleurStudio.SON_DASH }).ToArray());
            var sansLesCinq = CatalogueLivreSansLesCinq();
            var lignes = LignesDeSon(r);
            Assert.That(lignes.Select(l => l.ligne.banque).Distinct(), Is.SupersetOf(LES_CINQ_NEUVES), "les lignes du héros ne nomment pas les cinq banques neuves : le test ne prouve rien");
            foreach (var (nom, ligne) in lignes)
            {
                Assert.That(HabilleurStudio.SonQuiJoue(avecLesCinq, ligne, out string banque, out float hauteur), Is.True, nom + " ne joue rien quand sa banque est livrée");
                Assert.That(banque, Is.EqualTo(ligne.banque), nom + " ne joue pas sa banque livrée");
                Assert.That(hauteur, Is.EqualTo(ligne.hauteur), nom + " ne joue pas à sa hauteur");

                bool joue = HabilleurStudio.SonQuiJoue(sansLesCinq, ligne, out banque, out hauteur);
                if (!LES_CINQ_NEUVES.Contains(ligne.banque))
                {
                    Assert.That(joue && banque == ligne.banque && hauteur == ligne.hauteur, Is.True, nom + " ne joue plus sa banque livrée");
                    continue;
                }
                if (!ligne.ARepli)
                {
                    Assert.That(joue, Is.False, nom + " joue un son alors que ni sa banque ni un repli n'en ont");
                    continue;
                }
                Assert.That(joue, Is.True, nom + " ne joue pas son repli");
                Assert.That(banque, Is.EqualTo(ligne.repli), nom + " ne joue pas son repli");
                Assert.That(hauteur, Is.EqualTo(ligne.hauteurDuRepli), nom + " ne joue pas son repli à la hauteur du repli");
            }
        }

        // Une ligne dont la banque et le repli sont vides reste muette, et le journal le dit une fois.
        [Test]
        public void UneLigneSansBanqueNiRepliEstMuetteEtSeDitUneFois()
        {
            r.suiteDeLAttaque[0].sifflement.repli = null;
            r.suiteDeLAttaque[0].sifflement.hauteurDuRepli = 0;
            PoserLeHeros();
            var habilleur = PoserLHabilleur(CatalogueLivreSansLesCinq());
            LogAssert.Expect(LogType.Log, HabilleurStudio.PhraseDuSonMuet(r.suiteDeLAttaque[0].sifflement));
            for (int fois = 0; fois < 2; fois++)
            {
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "le premier coup ne part pas");
                Assert.That(controle.Automate.AttaqueEnCours.rang, Is.EqualTo(0), "l'attaque n'est pas le premier coup : le test ne prouve rien");
                JusquALaLiberte();
                controle.Avancer(r.delaiDeLaSuite + r.fenetreDuCoupDeDash);
            }
            LogAssert.NoUnexpectedReceived();
            Assert.That(habilleur.SonsPartis.Where(s => s.banqueDeLaLigne == HabilleurStudio.SON_LAME), Is.Empty, "une ligne sans banque ni repli fait partir un son");
        }

        // Un volume ou une hauteur réglés au-delà partent ramenés au plafond.
        [Test]
        public void UnSifflementRegleAuDelaPartRameneAuPlafond()
        {
            r.suiteDeLAttaque[0].sifflement.volume = r.volumeMaximalDUnSon * 2;
            r.suiteDeLAttaque[0].sifflement.hauteur = r.hauteurMaximaleDUnSon * 2;
            PoserLeHeros();
            var habilleur = PoserLHabilleur(CatalogueForge(HabilleurStudio.SON_LAME));
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "le premier coup ne part pas");
            Assert.That(habilleur.SonsPartis, Has.Count.EqualTo(1), "le premier coup ne siffle pas");
            Assert.That(habilleur.SonsPartis[0].volume, Is.EqualTo(r.volumeMaximalDUnSon), "un volume au-delà n'est pas ramené au plafond");
            Assert.That(habilleur.SonsPartis[0].hauteur, Is.EqualTo(r.hauteurMaximaleDUnSon), "une hauteur au-delà n'est pas ramenée au plafond");
        }

        // Le champ muet fait taire le sifflement d'emprunt ; le sifflement d'une banque livrée joue toujours.
        [Test]
        public void LeChampMuetFaitTaireLeSifflementDEmprunt()
        {
            r.sifflementsDEmpruntMuets = true;
            PoserLeHeros();
            var habilleur = PoserLHabilleur(CatalogueLivreSansLesCinq());
            LogAssert.Expect(LogType.Log, HabilleurStudio.PhraseDuSonMuet(r.SifflementQuiJoue(r.suiteDeLAttaque[0].sifflement)));
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "le premier coup ne part pas");
            Assert.That(habilleur.SonsPartis, Is.Empty, "le sifflement d'emprunt sonne alors que le champ muet est vrai");

            JusquALaLiberte();
            controle.Avancer(r.delaiDeLaSuite + r.fenetreDuCoupDeDash);
            var avecLame = PoserLHabilleur(CatalogueForge(HabilleurStudio.SON_LAME));
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "le coup suivant ne part pas");
            Assert.That(avecLame.SonsPartis.Select(s => s.cle), Is.EqualTo(new[] { HabilleurStudio.SON_LAME }), "le champ muet fait taire une banque livrée");
        }

        // ------------------------------- le tableau « Les sons des coups »

        // Les lignes de son du héros, avec le nom que le tableau leur donne.
        static List<(string nom, LigneDeSon ligne)> LignesDeSon(ReglagesDuHeros reglages)
        {
            var lignes = new List<(string, LigneDeSon)>();
            for (int i = 0; i < reglages.suiteDeLAttaque.Length; i++)
            {
                lignes.Add(("suiteDeLAttaque[" + i + "].sifflement", reglages.suiteDeLAttaque[i].sifflement));
                lignes.Add(("suiteDeLAttaque[" + i + "].impact", reglages.suiteDeLAttaque[i].impact.Son));
            }
            lignes.Add(("coupDeDash.sifflement", reglages.coupDeDash.sifflement));
            lignes.Add(("coupDeDash.impact", reglages.coupDeDash.impact.Son));
            lignes.Add(("sifflementDeLaSpeciale", reglages.sifflementDeLaSpeciale));
            lignes.Add(("impactDeLaSpeciale", reglages.impactDeLaSpeciale.Son));
            lignes.Add(("sonDeLEnnemiTouche", reglages.sonDeLEnnemiTouche));
            lignes.Add(("sonDeLEnnemiTombe", reglages.sonDeLEnnemiTombe));
            return lignes;
        }

        // Le tableau « Les sons des coups » de la section du héros : le champ entre backticks de la première colonne → sa
        // ligne (volume, hauteur, banque, repli). Une case illisible est une erreur de format, qui nomme la ligne.
        static Dictionary<string, LigneDeSon> TableauDesSons(string section)
        {
            var tableau = new Dictionary<string, LigneDeSon>();
            bool dedans = false;
            foreach (var brute in section.Split('\n'))
            {
                string texte = brute.Trim();
                if (!texte.StartsWith("|"))
                {
                    if (dedans) break;
                    continue;
                }
                var cases = texte.Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                if (!dedans)
                {
                    dedans = cases.Length == 5 && cases[0] == "son" && cases[1] == "volume" && cases[3] == "banque" && cases[4] == "repli";
                    continue;
                }
                if (cases[0].StartsWith("---")) continue;
                if (cases.Length != 5) throw new FormatException("la ligne « " + texte + " » n'a pas cinq cases");
                var champ = Regex.Match(cases[0], "`([^`]+)`");
                if (!champ.Success) throw new FormatException("la ligne « " + texte + " » n'a pas de champ entre backticks");
                string nom = champ.Groups[1].Value;
                var banque = Regex.Match(cases[3], "^`([^`]+)`$");
                if (!banque.Success) throw new FormatException("`" + nom + "` : la banque « " + cases[3] + " » n'est pas « `banque` »");
                var (repli, hauteurDuRepli) = ImpactsTests.LireLeRepli(cases[4], "`" + nom + "`");
                tableau.Add(nom, new LigneDeSon
                {
                    volume = ReglesDuHerosTests.Nombre(cases[1]),
                    hauteur = ReglesDuHerosTests.Nombre(cases[2]),
                    banque = banque.Groups[1].Value,
                    repli = repli,
                    hauteurDuRepli = hauteurDuRepli,
                });
            }
            return tableau;
        }

        // Les fautes entre le tableau lu et les lignes de son de `reglages` qui n'ont pas de tableau à elles (les sifflements
        // et les sons de l'ennemi ; les claquements sont dans « Les impacts ») : une ligne qui manque, une case qui diffère,
        // une ligne pour un champ qui n'existe pas.
        static List<string> FautesDuTableauDesSons(Dictionary<string, LigneDeSon> tableau, ReglagesDuHeros reglages)
        {
            var fautes = new List<string>();
            var lignes = LignesDeSon(reglages).Where(l => !l.nom.EndsWith(".impact") && l.nom != "impactDeLaSpeciale").ToList();
            if (tableau.Count == 0) fautes.Add("le tableau des sons des coups est vide : le contrôle ne prouve rien");
            foreach (var (nom, asset) in lignes)
            {
                if (!tableau.TryGetValue(nom, out var dit))
                {
                    fautes.Add("la ligne `" + nom + "` manque dans le tableau des sons des coups");
                    continue;
                }
                if (dit.banque != asset.banque) fautes.Add("`" + nom + "` : la banque du tableau est « " + dit.banque + " », celle de l'asset « " + asset.banque + " »");
                if (Mathf.Abs(dit.volume - asset.volume) > 1e-4f) fautes.Add("`" + nom + "` : le volume du tableau est " + dit.volume + ", celui de l'asset " + asset.volume);
                if (Mathf.Abs(dit.hauteur - asset.hauteur) > 1e-4f) fautes.Add("`" + nom + "` : la hauteur du tableau est " + dit.hauteur + ", celle de l'asset " + asset.hauteur);
                if ((dit.repli ?? "") != (asset.repli ?? "")) fautes.Add("`" + nom + "` : le repli du tableau est « " + dit.repli + " », celui de l'asset « " + asset.repli + " »");
                else if (asset.ARepli && Mathf.Abs(dit.hauteurDuRepli - asset.hauteurDuRepli) > 1e-4f) fautes.Add("`" + nom + "` : la hauteur du repli du tableau est " + dit.hauteurDuRepli + ", celle de l'asset " + asset.hauteurDuRepli);
            }
            foreach (var nom in tableau.Keys)
                if (!lignes.Any(l => l.nom == nom)) fautes.Add("la ligne `" + nom + "` du tableau des sons des coups ne répond à aucune ligne de son des réglages");
            return fautes;
        }

        static string SectionDuHeros()
        {
            string chemin = ReglesDuHerosTests.CheminDesRegles;
            Assert.That(System.IO.File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(System.IO.File.ReadAllText(chemin));
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « Le héros »");
            return section;
        }

        [Test]
        public void LeTableauDesSonsDesCoupsEstCeluiDeLAsset()
        {
            var tableau = TableauDesSons(SectionDuHeros());
            Assert.That(tableau.Count, Is.EqualTo(r.suiteDeLAttaque.Length + 4), "le tableau des sons des coups n'a pas ses lignes : " + string.Join(" / ", tableau.Keys));
            var fautes = FautesDuTableauDesSons(tableau, r);
            Assert.That(fautes, Is.Empty, "le tableau des sons des coups de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        // Rouge d'abord : une case changée dans le texte, ou un repli changé dans le tableau lu, est vu, et la faute nomme la
        // ligne.
        [Test]
        public void UnTableauDesSonsFauxEstVu()
        {
            string section = SectionDuHeros();
            Assert.That(FautesDuTableauDesSons(TableauDesSons(section), r), Is.Empty, "le tableau livré a des fautes : le contrôle ne prouve rien");

            string faux = section.Replace("| `dash` à 1,7 |", "| `dash` à 1,8 |");
            Assert.That(faux, Is.Not.EqualTo(section), "la case du repli du coup de dash n'est pas dans le tableau : le contrôle ne prouve rien");
            Assert.That(FautesDuTableauDesSons(TableauDesSons(faux), r), Has.Some.Contain("coupDeDash.sifflement"), "une hauteur de repli fausse dans le texte n'est pas vue");

            var lu = TableauDesSons(section);
            var ligne = lu["sonDeLEnnemiTouche"];
            ligne.repli = HabilleurStudio.SON_IMPACT;
            ligne.hauteurDuRepli = 1;
            lu["sonDeLEnnemiTouche"] = ligne;
            var fautes = FautesDuTableauDesSons(lu, r);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("sonDeLEnnemiTouche"), "la faute ne nomme pas la ligne");

            lu = TableauDesSons(section);
            lu.Remove("sifflementDeLaSpeciale");
            Assert.That(FautesDuTableauDesSons(lu, r), Has.Some.Matches<string>(f => f.Contains("sifflementDeLaSpeciale") && f.Contains("manque")), "une ligne manquante n'est pas vue");
        }
    }
}
