using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les sons de l'ennemi touché et de l'ennemi qui tombe, du coup du héros jusqu'à l'habilleur du Studio, avec les réglages
    // livrés du héros et les pillards (et l'archer) livrés, sans morceau : un ennemi sans morceau n'annonce aucune attaque, et
    // reste là où le test le pose. Une image est un pas du héros puis un pas de chaque ennemi posé, à pas fixe.
    //   - Un coup qui touche un pillard sans l'abattre fait partir le son du toucher une fois, à l'image de la touche, au
    //     volume de sa ligne, dans les coups ; un coup qui en touche trois n'en fait partir qu'un, et le coup suivant en fait
    //     partir un de plus. Le mannequin ne le fait jamais partir.
    //   - Un pillard abattu ne fait partir le son de sa chute ni à l'image du coup ni pendant sa glissade : à l'image de son
    //     éclatement, une fois ; deux pillards abattus par le même coup, qui éclatent à la même image, n'en font partir
    //     qu'un. Un type qui n'éclate pas en tombant le fait partir à l'image du coup.
    //   - Avec le catalogue livré, tel quel, le pillard touché joue `ennemi_touche` et le pillard qui éclate `ennemi_tombe`,
    //     chacun de sa banque, à la hauteur de sa ligne, sans repli et sans rien dire au journal.
    //   - Avec une copie du catalogue livré sans les cinq banques du combat (un son qu'on refait), la chute joue son repli
    //     (impact, à la hauteur du repli) et le toucher, qui n'a pas de repli, reste muet et se dit une fois au journal.
    public class SonsDesEnnemisTests
    {
        static readonly Vector3 AILLEURS = new Vector3(700, 0, 700);
        // Un pas de 1/60 s : le coup du héros part au quatrième pas, l'éclatement au plus tôt après la glissade.
        const float PAS = 1f / 60;
        const int IMAGES_MAXIMALES = 2000;
        // L'écart au regard des pillards posés de côté : dans le cône du coup, et assez grand pour que deux corps ne se
        // chevauchent pas.
        const float ECART_ANGULAIRE = 35f;
        // La part de la portée du premier coup où les ennemis se tiennent : à portée du coup, et à moins de leur portée de
        // déclenchement, pour qu'aucun ne marche.
        const float PART_DE_LA_PORTEE = 2f / 3;

        static readonly string[] LES_CINQ_NEUVES =
        {
            HabilleurStudio.SON_LAME, HabilleurStudio.SON_IMPACT_LOURD, HabilleurStudio.SON_COUP_DE_DASH,
            HabilleurStudio.SON_ENNEMI_TOUCHE, HabilleurStudio.SON_ENNEMI_TOMBE,
        };

        readonly List<Object> aDetruire = new List<Object>();
        readonly List<ControleDeLEnnemi> ennemis = new List<ControleDeLEnnemi>();
        readonly Dictionary<ControleDeLEnnemi, Vector3> places = new Dictionary<ControleDeLEnnemi, Vector3>();
        ReglagesDuHeros r;
        ControleDuHeros heros;
        HabilleurStudio habilleur;

        [SetUp]
        public void Preparer() => r = HerosTests.ReglageLivre();

        [TearDown]
        public void Ranger()
        {
            if (heros != null && heros.ChiffresFabriques != null) Object.DestroyImmediate(heros.ChiffresFabriques.gameObject);
            for (int i = aDetruire.Count - 1; i >= 0; i--)
                if (aDetruire[i] != null) Object.DestroyImmediate(aDetruire[i]);
            aDetruire.Clear();
            ennemis.Clear();
            places.Clear();
            heros = null;
            habilleur = null;
            if (r != null) Object.DestroyImmediate(r);
        }

        // ------------------------------- la mise en place

        Vector3 Depart => AILLEURS + Vector3.up;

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

        // Le catalogue du Studio tel qu'il est livré.
        static CatalogueDesAssetsStudio CatalogueLivre()
        {
            var livre = Resources.Load<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.NOM_RESSOURCE);
            Assert.That(livre, Is.Not.Null, "le catalogue du Studio n'est pas livré");
            return livre;
        }

        // Une copie du catalogue livré sans les cinq banques du combat : ce que le jeu joue d'un son qu'on refait, tant que le
        // Studio n'a pas livré le nouveau.
        CatalogueDesAssetsStudio CatalogueLivreSansLesCinq()
        {
            var copie = Object.Instantiate(CatalogueLivre());
            aDetruire.Add(copie);
            copie.sons.RemoveAll(s => LES_CINQ_NEUVES.Contains(s.cle));
            Assert.That(copie.ClipsSon(HabilleurStudio.SON_IMPACT).Any(c => c != null), Is.True, "le catalogue livré n'a pas impact, le repli de l'ennemi qui tombe : le test ne prouve rien");
            return copie;
        }

        // Le héros loin de tout, sans morceau, et l'habilleur qui le suit avec `catalogue`.
        void PoserLeHerosEtLHabilleur(CatalogueDesAssetsStudio catalogue)
        {
            var objet = new GameObject("Héros des sons de l'ennemi");
            aDetruire.Add(objet);
            heros = objet.AddComponent<ControleDuHeros>();
            heros.reglages = r;
            heros.Placer(Depart);
            Physics.SyncTransforms();

            var hote = new GameObject("Habilleur des sons de l'ennemi");
            aDetruire.Add(hote);
            habilleur = hote.AddComponent<HabilleurStudio>();
            habilleur.catalogue = catalogue;
            habilleur.Suivre(heros);
        }

        // Le point à `angle` degrés du regard du héros (vers +z), à la part de la portée du premier coup de la suite.
        Vector3 Devant(float angle) =>
            Depart + Quaternion.Euler(0, angle, 0) * Vector3.forward * (r.suiteDeLAttaque[0].portee * PART_DE_LA_PORTEE);

        // Un ennemi du type `type` livré, éveillé, devant le héros à `angle` degrés ; `regler` change sa copie des réglages
        // avant que son automate ne soit fabriqué.
        ControleDeLEnnemi PoserLEnnemi(string type, float angle, Action<ReglagesDeLEnnemi> regler = null)
        {
            Assert.That(Mathf.Abs(angle), Is.LessThan(r.suiteDeLAttaque[0].demiAngle), "l'ennemi n'est pas dans le cône du premier coup : le test ne prouve rien");
            var reglages = TroisEnnemisTests.ReglageLivre(type);
            aDetruire.Add(reglages);
            regler?.Invoke(reglages);
            var place = Devant(angle);
            Assert.That(Vector3.Distance(place, Depart), Is.LessThan(reglages.porteeDeDeclenchement), "l'ennemi " + type + " est hors de sa portée de déclenchement : il marcherait, le test ne prouve rien");

            var corps = new GameObject("Ennemi d'essai " + type);
            aDetruire.Add(corps);
            corps.AddComponent<MeshFilter>();
            corps.AddComponent<MeshRenderer>();
            var ennemi = corps.AddComponent<ControleDeLEnnemi>();
            ennemi.reglages = reglages;
            ennemi.heros = heros;
            ennemi.CorpsDeLEnnemi.enabled = false;
            ennemi.transform.position = place;
            ennemi.CorpsDeLEnnemi.enabled = true;
            Physics.SyncTransforms();
            ennemi.Automate.Eveiller();
            ennemis.Add(ennemi);
            places[ennemi] = place;
            return ennemi;
        }

        // Un pillard que le premier coup de la suite abat d'un coup.
        void AbattuParLePremierCoup(ReglagesDeLEnnemi reglages) => reglages.pointsDeVie = r.suiteDeLAttaque[0].degats;

        // Un mannequin devant le héros, dans le cône de son premier coup.
        Mannequin PoserUnMannequin()
        {
            var corps = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            aDetruire.Add(corps);
            var mannequin = corps.AddComponent<Mannequin>();
            corps.transform.position = Devant(0);
            Physics.SyncTransforms();
            return mannequin;
        }

        // Remet le héros et chaque ennemi à leur place de départ.
        void Replacer()
        {
            heros.Placer(Depart);
            foreach (var ennemi in ennemis)
            {
                ennemi.CorpsDeLEnnemi.enabled = false;
                ennemi.transform.position = places[ennemi];
                ennemi.CorpsDeLEnnemi.enabled = true;
            }
            Physics.SyncTransforms();
        }

        // ------------------------------- les images

        // Une image : le pas du héros, puis celui de chaque ennemi.
        void UneImage()
        {
            heros.Avancer(PAS);
            foreach (var ennemi in ennemis) ennemi.Avancer(PAS);
        }

        // Fait passer des images jusqu'à ce que le héros ait porté un coup de plus ; rend l'image du héros où il le porte. Le
        // son du toucher ne part pas avant.
        int JusquALaTouche(Func<bool> lancer, string qui)
        {
            int coups = heros.CoupsPortes;
            int touchesAvant = Sons(HabilleurStudio.SON_ENNEMI_TOUCHE);
            Assert.That(lancer(), Is.True, qui + " ne part pas");
            for (int i = 0; i < IMAGES_MAXIMALES; i++)
            {
                UneImage();
                if (heros.CoupsPortes > coups) return heros.Images;
                Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOUCHE), Is.EqualTo(touchesAvant), "le son du toucher part avant que " + qui + " ne touche");
            }
            Assert.Fail(qui + " ne touche rien : le test ne prouve rien");
            return -1;
        }

        // Le premier coup de la suite, pressé vers +z.
        bool LeCoupPart() => heros.Commander(ActionDuHeros.Attaque, Vector2.up);

        // Fait passer des images jusqu'à ce que le héros soit libre et que plus aucun ennemi ne glisse ni ne soit figé.
        void JusquALaLiberte()
        {
            for (int i = 0; i < IMAGES_MAXIMALES && !EstAuRepos(); i++) UneImage();
            Assert.That(EstAuRepos(), Is.True, "le héros ne redevient pas libre, ou un ennemi glisse encore");
        }

        bool EstAuRepos() =>
            heros.Automate.Etat == EtatDuHeros.Libre && ennemis.All(e => !e.Automate.Repousse && !e.Automate.Arret.EnCours);

        void ChargerLUltime()
        {
            for (int i = 0; i < IMAGES_MAXIMALES && !heros.Automate.UltimePret; i++) heros.Automate.Charger();
            Assert.That(heros.Automate.UltimePret, Is.True, "l'ultime ne se charge pas");
        }

        // Le nombre de sons partis dont la ligne nomme la banque `banque`.
        int Sons(string banque) => habilleur.SonsPartis.Count(s => s.banqueDeLaLigne == banque);

        // `parti` est le son de `ligne`, joué de la banque `cle` à la hauteur `hauteur`, au volume de la ligne bornée, dans les
        // coups.
        void AssertLeSon(HabilleurStudio.SonParti parti, LigneDeSon ligne, string cle, float hauteur, string qui)
        {
            var bornee = r.SonBorne(ligne);
            Assert.That(parti.banqueDeLaLigne, Is.EqualTo(ligne.banque), qui + " : le son ne vient pas de sa ligne");
            Assert.That(parti.cle, Is.EqualTo(cle), qui + " : le son ne joue pas la banque " + cle);
            Assert.That(parti.hauteur, Is.EqualTo(hauteur), qui + " : le son n'est pas à la hauteur de ce qui joue");
            Assert.That(parti.volume, Is.EqualTo(bornee.volume), qui + " : le son n'est pas au volume de sa ligne");
            Assert.That(parti.famille, Is.EqualTo(FamilleDuSon.Coups), qui + " : le son ne part pas dans les coups");
        }

        // ------------------------------- l'ennemi touché

        // Rouge d'abord : sans le son du toucher, la liste des sons de la ligne est vide. Le pillard touché sans tomber, à
        // l'image de la touche, fait partir un son de la banque `ennemi_touche`, et aucun de la chute.
        [Test]
        public void UnPillardToucheSansTomberFaitPartirLeSonDuToucherUneFois()
        {
            PoserLeHerosEtLHabilleur(CatalogueForge(HabilleurStudio.SON_ENNEMI_TOUCHE, HabilleurStudio.SON_ENNEMI_TOMBE, HabilleurStudio.SON_IMPACT));
            var pillard = PoserLEnnemi("contact", 0);
            Assert.That(pillard.reglages.pointsDeVie, Is.GreaterThan(r.suiteDeLAttaque[0].degats), "le premier coup abat le pillard livré : le test ne prouve rien");

            JusquALaTouche(LeCoupPart, "le premier coup");
            Assert.That(pillard.Touchable, Is.True, "le coup abat le pillard : le test ne prouve rien");
            var touches = habilleur.SonsPartis.Where(s => s.banqueDeLaLigne == HabilleurStudio.SON_ENNEMI_TOUCHE).ToList();
            Assert.That(touches, Has.Count.EqualTo(1), "le son du toucher ne part pas, une fois, à l'image de la touche");
            AssertLeSon(touches[0], r.sonDeLEnnemiTouche, HabilleurStudio.SON_ENNEMI_TOUCHE, r.SonBorne(r.sonDeLEnnemiTouche).hauteur, "le pillard touché");

            JusquALaLiberte();
            Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOUCHE), Is.EqualTo(1), "le son du toucher repart pour le même coup");
            Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOMBE), Is.EqualTo(0), "un pillard debout fait partir le son de la chute");
        }

        // Rouge d'abord : l'ultime touche les trois pillards, qui restent debout ; un son part par coup, quel que soit le
        // nombre d'ennemis touchés, et le coup suivant en fait partir un de plus.
        [Test]
        public void UnCoupQuiToucheTroisPillardsNeFaitPartirQuUnSon()
        {
            PoserLeHerosEtLHabilleur(CatalogueForge(HabilleurStudio.SON_ENNEMI_TOUCHE, HabilleurStudio.SON_ENNEMI_TOMBE, HabilleurStudio.SON_IMPACT));
            // Deux ultimes ne les abattent pas.
            float vie = r.degatsDeLUltime * 3;
            foreach (float angle in new[] { -ECART_ANGULAIRE, 0, ECART_ANGULAIRE })
                PoserLEnnemi("contact", angle, reglages => reglages.pointsDeVie = Mathf.Max(reglages.pointsDeVie, vie));
            Assert.That(ennemis, Has.Count.EqualTo(3));

            ChargerLUltime();
            JusquALaTouche(() => heros.Commander(ActionDuHeros.Ultime), "l'ultime");
            Assert.That(heros.CoupsPortes, Is.EqualTo(3), "l'ultime ne touche pas les trois pillards : le test ne prouve rien");
            Assert.That(ennemis.All(e => e.Touchable), Is.True, "un pillard tombe : le test ne prouve rien");
            Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOUCHE), Is.EqualTo(1), "trois pillards touchés par un coup ne font pas partir un seul son");

            JusquALaLiberte();
            Replacer();
            ChargerLUltime();
            JusquALaTouche(() => heros.Commander(ActionDuHeros.Ultime), "le second ultime");
            Assert.That(heros.CoupsPortes, Is.EqualTo(6), "le second ultime ne touche pas les trois pillards : le test ne prouve rien");
            Assert.That(ennemis.All(e => e.Touchable), Is.True, "un pillard tombe sous le second ultime : le test ne prouve rien");
            Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOUCHE), Is.EqualTo(2), "le second coup ne fait pas partir un second son, un seul");

            JusquALaLiberte();
            Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOUCHE), Is.EqualTo(2), "un son du toucher repart après les deux coups");
            Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOMBE), Is.EqualTo(0), "un pillard debout fait partir le son de la chute");
        }

        // Rouge d'abord : le coup touche bien le mannequin (le héros le compte, l'habilleur fait sonner le claquement du coup),
        // et ni le son du toucher ni celui de la chute ne part.
        [Test]
        public void LeMannequinNeFaitJamaisPartirLeSonDuToucher()
        {
            PoserLeHerosEtLHabilleur(CatalogueForge(HabilleurStudio.SON_ENNEMI_TOUCHE, HabilleurStudio.SON_ENNEMI_TOMBE, HabilleurStudio.SON_IMPACT));
            PoserUnMannequin();

            JusquALaTouche(LeCoupPart, "le premier coup");
            Assert.That(heros.CoupsPortes, Is.GreaterThan(0), "le coup ne touche pas le mannequin : le test ne prouve rien");
            JusquALaLiberte();
            Assert.That(habilleur.SonsPartis.Count(s => s.cle == HabilleurStudio.SON_IMPACT), Is.GreaterThan(0), "l'habilleur ne suit pas le héros : le test ne prouve rien");
            Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOUCHE), Is.EqualTo(0), "le mannequin touché fait partir le son de l'ennemi touché");
            Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOMBE), Is.EqualTo(0), "le mannequin touché fait partir le son de l'ennemi qui tombe");
        }

        // ------------------------------- l'ennemi qui tombe

        // Rouge d'abord : abattu, le pillard ne fait partir la chute ni à l'image du coup ni pendant sa glissade ; à l'image où
        // il éclate, un son de la banque `ennemi_tombe` part, un seul, et rien de plus ensuite.
        [Test]
        public void UnPillardAbattuFaitPartirLaChuteALImageDeSonEclatement()
        {
            PoserLeHerosEtLHabilleur(CatalogueForge(HabilleurStudio.SON_ENNEMI_TOUCHE, HabilleurStudio.SON_ENNEMI_TOMBE, HabilleurStudio.SON_IMPACT));
            var pillard = PoserLEnnemi("contact", 0, AbattuParLePremierCoup);
            Assert.That(pillard.reglages.eclateEnTombant, Is.True, "le pillard livré n'éclate pas en tombant : le test ne prouve rien");

            int imageDuCoup = JusquALaTouche(LeCoupPart, "le premier coup");
            Assert.That(pillard.Touchable, Is.False, "le coup n'abat pas le pillard : le test ne prouve rien");
            Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOMBE), Is.EqualTo(0), "la chute part à l'image du coup : elle doit attendre l'éclatement du pillard");

            int imageDeLEclatement = -1;
            for (int i = 0; i < IMAGES_MAXIMALES && imageDeLEclatement < 0; i++)
            {
                UneImage();
                if (pillard.Automate.Eclate) imageDeLEclatement = heros.Images;
                else Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOMBE), Is.EqualTo(0), "la chute part pendant la glissade du pillard");
            }
            Assert.That(imageDeLEclatement, Is.GreaterThan(imageDuCoup), "le pillard n'éclate pas après l'image du coup : le test ne prouve rien");
            var chutes = habilleur.SonsPartis.Where(s => s.banqueDeLaLigne == HabilleurStudio.SON_ENNEMI_TOMBE).ToList();
            Assert.That(chutes, Has.Count.EqualTo(1), "la chute ne part pas, une fois, à l'image où le pillard éclate");
            AssertLeSon(chutes[0], r.sonDeLEnnemiTombe, HabilleurStudio.SON_ENNEMI_TOMBE, r.SonBorne(r.sonDeLEnnemiTombe).hauteur, "le pillard qui éclate");

            for (int i = 0; i < 60; i++) UneImage();
            Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOMBE), Is.EqualTo(1), "la chute repart après l'éclatement");
        }

        // Rouge d'abord : deux pillards abattus par le même coup, à la même distance et au même recul, éclatent à la même
        // image ; un seul son de chute part, pas deux.
        [Test]
        public void DeuxPillardsAbattusALaMemeImageNeFontPartirQuUneChute()
        {
            PoserLeHerosEtLHabilleur(CatalogueForge(HabilleurStudio.SON_ENNEMI_TOUCHE, HabilleurStudio.SON_ENNEMI_TOMBE, HabilleurStudio.SON_IMPACT));
            PoserLEnnemi("contact", -ECART_ANGULAIRE, AbattuParLePremierCoup);
            PoserLEnnemi("contact", ECART_ANGULAIRE, AbattuParLePremierCoup);

            int imageDuCoup = JusquALaTouche(LeCoupPart, "le premier coup");
            Assert.That(heros.CoupsPortes, Is.EqualTo(2), "le coup ne touche pas les deux pillards : le test ne prouve rien");
            Assert.That(ennemis.All(e => !e.Touchable), Is.True, "le coup n'abat pas les deux pillards : le test ne prouve rien");

            var imagesDEclatement = new[] { -1, -1 };
            for (int i = 0; i < IMAGES_MAXIMALES && imagesDEclatement.Contains(-1); i++)
            {
                UneImage();
                for (int k = 0; k < ennemis.Count; k++)
                    if (imagesDEclatement[k] < 0 && ennemis[k].Automate.Eclate) imagesDEclatement[k] = heros.Images;
                if (imagesDEclatement.Contains(-1)) Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOMBE), Is.EqualTo(0), "la chute part avant l'éclatement des pillards");
            }
            Assert.That(imagesDEclatement[0], Is.GreaterThan(imageDuCoup), "les pillards n'éclatent pas après l'image du coup : le test ne prouve rien");
            Assert.That(imagesDEclatement[1], Is.EqualTo(imagesDEclatement[0]), "les deux pillards n'éclatent pas à la même image : le test ne prouve rien");
            Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOMBE), Is.EqualTo(1), "deux pillards qui éclatent à la même image ne font pas partir une seule chute");

            for (int i = 0; i < 60; i++) UneImage();
            Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOMBE), Is.EqualTo(1), "une chute repart après l'éclatement");
        }

        // Rouge d'abord : un type qui n'éclate pas en tombant (l'archer) fait partir la chute à l'image même du coup, et il
        // ne l'attend pas.
        [Test]
        public void UnTypeQuiNEclatePasTombeALImageDuCoup()
        {
            PoserLeHerosEtLHabilleur(CatalogueForge(HabilleurStudio.SON_ENNEMI_TOUCHE, HabilleurStudio.SON_ENNEMI_TOMBE, HabilleurStudio.SON_IMPACT));
            var archer = PoserLEnnemi("tireur", 0, AbattuParLePremierCoup);
            Assert.That(archer.reglages.eclateEnTombant, Is.False, "l'archer livré éclate en tombant : le test ne prouve rien");

            JusquALaTouche(LeCoupPart, "le premier coup");
            Assert.That(archer.Touchable, Is.False, "le coup n'abat pas l'archer : le test ne prouve rien");
            var chutes = habilleur.SonsPartis.Where(s => s.banqueDeLaLigne == HabilleurStudio.SON_ENNEMI_TOMBE).ToList();
            Assert.That(chutes, Has.Count.EqualTo(1), "la chute ne part pas, une fois, à l'image du coup");
            AssertLeSon(chutes[0], r.sonDeLEnnemiTombe, HabilleurStudio.SON_ENNEMI_TOMBE, r.SonBorne(r.sonDeLEnnemiTombe).hauteur, "l'archer qui tombe");

            for (int i = 0; i < 120; i++) UneImage();
            Assert.That(archer.Automate.Eclate, Is.False, "l'archer éclate : le test ne prouve rien");
            Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOMBE), Is.EqualTo(1), "la chute de l'archer repart après le coup");
        }

        // ------------------------------- le catalogue livré, tel quel

        // Rouge d'abord : avec le catalogue livré, le pillard touché sans tomber joue `ennemi_touche` et ne dit rien au
        // journal ; celui qu'un coup abat éclate en jouant `ennemi_tombe`, à la hauteur de sa banque et non de son repli, et
        // aucun son parti n'est celui d'une autre banque que celle de sa ligne. Sans l'une des deux banques le même scénario
        // échoue : c'est ce que prouve le test qui suit.
        [Test]
        public void AvecLeCatalogueLivreLePillardToucheCraqueEtLePillardAbattuEclate()
        {
            foreach (string banque in new[] { HabilleurStudio.SON_ENNEMI_TOUCHE, HabilleurStudio.SON_ENNEMI_TOMBE })
                Assert.That(CatalogueLivre().ClipsSon(banque).Any(c => c != null), Is.True, "le catalogue livré n'a aucun clip pour " + banque + " : le test ne prouve rien");
            PoserLeHerosEtLHabilleur(CatalogueLivre());

            string phrase = HabilleurStudio.PhraseDuSonMuet(r.sonDeLEnnemiTouche);
            int dites = 0;
            Application.LogCallback compter = (message, pile, type) =>
            {
                if (type == LogType.Log && message.StartsWith(HabilleurStudio.PHRASE_BANQUE_VIDE)) dites++;
            };
            Application.logMessageReceived += compter;
            try
            {
                float vie = 2 * r.suiteDeLAttaque.Sum(c => c.degats);
                var survivant = PoserLEnnemi("contact", 0, reglages => reglages.pointsDeVie = Mathf.Max(reglages.pointsDeVie, vie));
                JusquALaTouche(LeCoupPart, "le premier coup");
                Assert.That(survivant.Touchable, Is.True, "le coup abat le pillard : le test ne prouve rien");
                var touches = habilleur.SonsPartis.Where(s => s.banqueDeLaLigne == HabilleurStudio.SON_ENNEMI_TOUCHE).ToList();
                Assert.That(touches, Has.Count.EqualTo(1), "le pillard touché ne fait pas partir `ennemi_touche`, une fois");
                AssertLeSon(touches[0], r.sonDeLEnnemiTouche, HabilleurStudio.SON_ENNEMI_TOUCHE, r.SonBorne(r.sonDeLEnnemiTouche).hauteur, "le pillard touché");

                JusquALaLiberte();
                var tombant = PoserLEnnemi("contact", ECART_ANGULAIRE, AbattuParLePremierCoup);
                Replacer();
                JusquALaTouche(LeCoupPart, "le second coup");
                Assert.That(tombant.Touchable, Is.False, "le second coup n'abat pas le pillard : le test ne prouve rien");
                for (int i = 0; i < IMAGES_MAXIMALES && !tombant.Automate.Eclate; i++) UneImage();
                Assert.That(tombant.Automate.Eclate, Is.True, "le pillard n'éclate pas : le test ne prouve rien");
                var chutes = habilleur.SonsPartis.Where(s => s.banqueDeLaLigne == HabilleurStudio.SON_ENNEMI_TOMBE).ToList();
                Assert.That(chutes, Has.Count.EqualTo(1), "le pillard qui éclate ne fait pas partir `ennemi_tombe`, une fois");
                AssertLeSon(chutes[0], r.sonDeLEnnemiTombe, HabilleurStudio.SON_ENNEMI_TOMBE, r.SonBorne(r.sonDeLEnnemiTombe).hauteur, "le pillard qui éclate");
                Assert.That(r.SonBorne(r.sonDeLEnnemiTombe).hauteur, Is.Not.EqualTo(r.SonBorne(r.sonDeLEnnemiTombe).hauteurDuRepli), "la banque et son repli sont à la même hauteur : le test ne distingue pas le repli");

                Assert.That(habilleur.SonsPartis.All(s => s.cle == s.banqueDeLaLigne), Is.True, "un son joue un repli : " + string.Join(", ", habilleur.SonsPartis.Where(s => s.cle != s.banqueDeLaLigne).Select(s => s.banqueDeLaLigne + " -> " + s.cle)));
                Assert.That(dites, Is.EqualTo(0), "le journal dit une banque vide : " + phrase);
            }
            finally
            {
                Application.logMessageReceived -= compter;
            }
        }

        // ------------------------------- une copie du catalogue livré sans les cinq banques

        // Rouge d'abord : sans la banque `ennemi_touche`, qui n'a pas de repli, le pillard touché reste muet, et le journal le
        // dit une fois, quels que soient les coups. Sans la banque `ennemi_tombe`, la chute joue son repli : impact, à la
        // hauteur du repli et au volume de la ligne. Les replis restent dans la donnée pour un son qu'on refait.
        [Test]
        public void SansLesCinqBanquesLaChuteJoueImpactEtLeToucherResteMuet()
        {
            Assert.That(r.sonDeLEnnemiTouche.ARepli, Is.False, "l'ennemi touché a un repli : le test ne prouve rien");
            Assert.That(r.sonDeLEnnemiTombe.repli, Is.EqualTo(HabilleurStudio.SON_IMPACT), "l'ennemi qui tombe ne se replie pas sur impact : le test ne prouve rien");
            Assert.That(r.SonBorne(r.sonDeLEnnemiTombe).hauteurDuRepli, Is.Not.EqualTo(r.SonBorne(r.sonDeLEnnemiTombe).hauteur), "le repli est à la hauteur de la banque : le test ne distingue pas la hauteur du repli");
            PoserLeHerosEtLHabilleur(CatalogueLivreSansLesCinq());

            string phrase = HabilleurStudio.PhraseDuSonMuet(r.sonDeLEnnemiTouche);
            int dites = 0;
            Application.LogCallback compter = (message, pile, type) =>
            {
                if (type == LogType.Log && message == phrase) dites++;
            };
            Application.logMessageReceived += compter;
            try
            {
                LogAssert.Expect(LogType.Log, phrase);
                // Il survit à deux coups de n'importe quel rang de la suite.
                float vie = 2 * r.suiteDeLAttaque.Sum(c => c.degats);
                var survivant = PoserLEnnemi("contact", 0, reglages => reglages.pointsDeVie = Mathf.Max(reglages.pointsDeVie, vie));
                JusquALaTouche(LeCoupPart, "le premier coup");
                Assert.That(survivant.Touchable, Is.True, "le coup abat le pillard : le test ne prouve rien");
                Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOUCHE), Is.EqualTo(0), "le toucher joue sans sa banque ni repli");
                Assert.That(habilleur.SonsPartis.Count(s => s.cle == HabilleurStudio.SON_ENNEMI_TOUCHE), Is.EqualTo(0), "la banque du toucher joue sans clip");
                Assert.That(dites, Is.EqualTo(1), "le toucher muet ne se dit pas, une fois, au journal");

                // Un second coup touche encore le survivant, et abat un second pillard.
                JusquALaLiberte();
                var tombant = PoserLEnnemi("contact", ECART_ANGULAIRE, AbattuParLePremierCoup);
                Replacer();
                JusquALaTouche(LeCoupPart, "le second coup");
                Assert.That(tombant.Touchable, Is.False, "le second coup n'abat pas le pillard : le test ne prouve rien");
                Assert.That(survivant.Touchable, Is.True, "le survivant tombe : le test ne prouve rien");
                Assert.That(dites, Is.EqualTo(1), "le toucher muet se dit de nouveau au journal");
                Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOUCHE), Is.EqualTo(0), "le toucher joue sans sa banque ni repli");
                Assert.That(Sons(HabilleurStudio.SON_ENNEMI_TOMBE), Is.EqualTo(0), "la chute part avant l'éclatement du pillard");

                for (int i = 0; i < IMAGES_MAXIMALES && !tombant.Automate.Eclate; i++) UneImage();
                Assert.That(tombant.Automate.Eclate, Is.True, "le pillard n'éclate pas : le test ne prouve rien");
                var chutes = habilleur.SonsPartis.Where(s => s.banqueDeLaLigne == HabilleurStudio.SON_ENNEMI_TOMBE).ToList();
                Assert.That(chutes, Has.Count.EqualTo(1), "la chute ne joue pas son repli, une fois, à l'éclatement du pillard");
                AssertLeSon(chutes[0], r.sonDeLEnnemiTombe, HabilleurStudio.SON_IMPACT, r.SonBorne(r.sonDeLEnnemiTombe).hauteurDuRepli, "la chute sans sa banque");
                Assert.That(dites, Is.EqualTo(1), "le toucher muet se dit plus d'une fois au journal");
            }
            finally
            {
                Application.logMessageReceived -= compter;
            }
        }
    }
}
