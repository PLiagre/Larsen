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
    //     sifflement.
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
    }
}
