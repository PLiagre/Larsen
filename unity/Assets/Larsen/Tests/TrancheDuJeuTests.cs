using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Larsen.Tests
{
    // La tranche du jeu : un lieu, un boss, une arme. Sur la scène d'essai de la run (« RunEnSceneEnEssai »), reliée au fichier
    // de run du jeu et au fichier d'objets du jeu, comparés aux fichiers complets gardés hors du build (`RunDesDeuxLieux.txt`,
    // `ObjetsAGenres.txt`).
    //   - La borne des lieux ne se dresse jamais : ni au départ, ni à la relance après une chute, ni après le boss vaincu au
    //     bout de la run ; le joueur ne peut jamais changer de lieu.
    //   - La run ne charge que les douze salles de la fonderie, chacune une fois, et sa porte du boss engage le premier boss.
    //   - Graine pour graine, la run du jeu est celle de la fonderie du fichier complet, avec le butin à genres : les mêmes
    //     salles, les mêmes objets posés sur les seuils, les mêmes étals, les mêmes portes et le même boss.
    //   - Sur 1 000 tirages par emplacement, le fichier d'objets du jeu tire les mêmes objets que le fichier à genres, objet
    //     pour objet ; un échantillon vide est une faute, et un poids changé est vu.
    //   - Chacune des cinq armes, portée, donne à l'attaque les sept chiffres de `ReglagesDuHeros.asset`, lus dans l'asset,
    //     et aucun genre.
    //   - Un fichier du joueur qui avait choisi les Orgues et gardé une arme à genre se relit au lancement : le lieu est ignoré
    //     et dit au journal, la run part à la fonderie et le morceau des salles joue dès la première note, l'arme gardée est
    //     portée, sans genre, et le répertoire, les victoires et les contraintes se relisent tels quels.
    //   - Hors d'une run, le fichier de run et le fichier d'objets changent, pour les scénarios du code gelé : la run se relit
    //     sur eux, l'état du joueur aussi, et l'objet gardé est porté de nouveau. Pendant une run, rien ne change.
    //   - Les fichiers complets restent hors du build : les scènes du build dépendent des fichiers du jeu, jamais d'eux.
    // Rouge d'abord : sur les fichiers complets, la borne se dresse, une arme porte un genre, le lieu n'est pas ignoré, et
    // ces tests le voient.
    public class TrancheDuJeuTests : RunEnSceneEnEssai
    {
        // Les graines sur lesquelles la run du jeu se compare à la fonderie du fichier complet.
        static readonly ulong[] GRAINES = { 1, 2, 3, 7, 42, 384000, 1234567, 987654321 };
        // Les tirages comparés par emplacement.
        const int TIRAGES = 1000;
        const int ARMES = 5;
        const string ARME = "arme";
        const string LANCE = "lance-a-bobine";
        const string COUPS_LOURDS = "coups-lourds";

        // ------------------------------- la borne

        // La borne posée comme celle de l'arène, reliée à la run d'essai.
        BorneDesLieux PoserLaBorne()
        {
            var borne = Poser(new GameObject("Borne d'essai")).AddComponent<BorneDesLieux>();
            borne.reglages = reglagesDeLaRun;
            borne.run = run;
            borne.heros = controle;
            borne.seuil = seuil;
            borne.salle = salle;
            borne.boss = boss;
            borne.horloge = horloge;
            borne.matiere = salle.matiereDuCercle;
            return borne;
        }

        // La borne ne se dresse pas, et le lieu ne change pas, `quand`. L'état du joueur est lu : le refus ne vient pas d'un
        // état absent.
        void LaBorneNeSeDressePas(BorneDesLieux borne, string quand)
        {
            Assert.That(run.EtatDuJoueur, Is.Not.Null, "l'état du joueur n'est pas lu " + quand + " : le contrôle ne prouve rien");
            Assert.That(run.Partie, Is.False, "la run est partie " + quand + " : le contrôle ne prouve rien");
            borne.Actualiser();
            Assert.That(run.PeutChangerDeLieu, Is.False, "le joueur peut changer de lieu " + quand);
            Assert.That(borne.DoitSeDresser, Is.False, "la borne veut se dresser " + quand);
            Assert.That(borne.Dressee, Is.False, "la borne est dressée " + quand);
            Assert.That(run.LieuSuivant, Is.Null, "la borne mènerait au lieu « " + run.LieuSuivant + " » " + quand);
            Assert.That(run.ChangerDeLieu(), Is.False, "le lieu change " + quand);
            Assert.That(run.Lieu, Is.EqualTo(FONDERIE), "la run n'est pas à la fonderie " + quand);
        }

        // Rouge d'abord : au départ, la borne ne se dresse pas ; le héros tombé dans la première salle, la relance ne la
        // dresse pas non plus.
        [Test]
        public void LaBorneNeSeDresseNiAuDepartNiALaRelance()
        {
            UtiliserUnFichierDuJoueur(null);
            var borne = PoserLaBorne();
            LaBorneNeSeDressePas(borne, "au départ");

            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True, "le héros ne tombe pas : le test ne prouve rien");
            relance.Relancer();
            LaBorneNeSeDressePas(borne, "après la relance");
        }

        // Rouge d'abord : la run du jeu charge ses douze salles, toutes de la fonderie, chacune une fois, dans l'ordre que le
        // cœur a tiré, et sa troisième halte n'a qu'une porte, vers le premier boss, ses réglages et son morceau. Sa chute
        // finit la run ; relancée par l'écran de fin, la borne ne se dresse toujours pas.
        [Test]
        public void LaRunJoueLaFonderiePuisLePremierBossEtLaBorneNeSeDressePasApresLui()
        {
            UtiliserUnFichierDuJoueur(null);
            var borne = PoserLaBorne();
            Assert.That(run.Plan.Lieux.Count, Is.EqualTo(1), "le fichier de run du jeu n'a pas un seul lieu");
            Assert.That(run.Plan.Lieux[0].Nom, Is.EqualTo(FONDERIE));
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Assert.That(run.Run.Lieu.Nom, Is.EqualTo(FONDERIE), "la run ne part pas à la fonderie");

            var chargees = new List<string>();
            JouerJusquALaHalteDuBoss(ou =>
            {
                if (run.Run.Etat == EtatDeRun.SurLeSeuil) chargees.Add(salle.fichier.name);
            });
            Assert.That(chargees, Has.Count.EqualTo(12), "la run ne joue pas douze salles");
            Assert.That(chargees, Is.SubsetOf(NOMS_DES_SALLES), "la run charge une salle qui n'est pas de la fonderie");
            Assert.That(chargees, Is.Unique, "une salle de la fonderie revient dans la run");
            Assert.That(chargees, Is.EqualTo(run.Run.SallesTirees.SelectMany(s => s)), "les salles jouées ne sont pas celles que le cœur a tirées");
            Assert.That(run.Run.Portes, Is.EqualTo(new[] { PorteDeRun.VersLeBoss }), "la troisième halte n'a pas pour seule porte celle du boss");

            Franchir(0);
            Assert.That(boss.Engage, Is.True, "la porte du boss n'engage aucun boss");
            Assert.That(boss.Fichier, Is.SameAs(boss.fichier), "la porte du boss n'engage pas le premier boss");
            Assert.That(boss.Fichier.name, Is.EqualTo("BossDuJeu"));
            Assert.That(boss.Reglages, Is.SameAs(boss.catalogue.boss), "le boss engagé n'a pas les réglages du premier boss");
            Assert.That(horloge.ReglagesEnSections, Is.SameAs(morceauDuBoss), "la porte du boss ne fait pas partir le morceau du premier boss");

            BattreLeBoss();
            fin.Avancer(reglages.delaiAvantLaRelance, false, false);
            fin.Avancer(IMAGE_S, true, true);
            Assert.That(relance.Relances, Is.EqualTo(1), "le geste de l'écran de fin ne relance pas");
            Assert.That(boss.Combat, Is.Null, "la relance ne remet pas le boss");
            Assert.That(run.EtatDuJoueur.Victoires, Is.EqualTo(1), "la victoire n'est pas comptée : le test ne prouve rien");
            LaBorneNeSeDressePas(borne, "après le boss vaincu");
        }

        // ------------------------------- la run, graine pour graine

        // Pour chaque graine, la run du jeu et la fonderie du fichier complet, menées avec les mêmes choix jusqu'au boss
        // vaincu, sont la même run : salles, seuils, étals, portes et boss, nommés dans l'ordre. Le fichier complet a bien
        // deux lieux, et la run passe par le boss et par des étals : la comparaison prouve quelque chose.
        [Test]
        public void LaRunDuJeuEstLaFonderieDuFichierCompletGrainePourGraine()
        {
            var salles = run.salles.Select(f => f.name).ToList();
            var bossConnus = new[] { boss.fichier.name, SonneurTests.NOM_DU_FICHIER };
            var jeu = PlanDeRun.Lire(Texte(CHEMIN_DE_LA_RUN), salles, bossConnus);
            var complet = PlanDeRun.Lire(Texte(CHEMIN_DE_LA_RUN_COMPLETE), salles, bossConnus);
            Assert.That(complet.Lieux.Select(l => l.Nom), Is.EqualTo(new[] { FONDERIE, ORGUES }), "le fichier complet n'a pas ses deux lieux : la comparaison ne prouve rien");
            var butinDuJeu = Butin.Lire(Texte(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS));
            var butinAGenres = Butin.Lire(Texte(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS_A_GENRES));

            foreach (var graine in GRAINES)
            {
                var reference = Derouler(new Run(complet, butinAGenres, graine, EtatDuJoueur.Depart(butinAGenres)));
                var duJeu = Derouler(new Run(jeu, butinDuJeu, graine, EtatDuJoueur.Depart(butinDuJeu)));
                Assert.That(duJeu, Is.EqualTo(reference), "la run du jeu n'est pas la fonderie du fichier complet, graine " + graine);
                Assert.That(duJeu, Has.Some.StartsWith("boss " + boss.fichier.name), "la run ne passe pas par le boss : la comparaison ne prouve rien");
                Assert.That(duJeu, Has.Some.StartsWith("etal "), "la run ne passe par aucun étal : la comparaison ne prouve rien");
            }
        }

        // La run du cœur `r` menée jusqu'à sa fin, par la porte suivante à tour de rôle, le boss vaincu : chaque salle,
        // l'objet posé sur son seuil, chaque halte et son étal, chaque jeu de portes, et le boss, dans l'ordre, par leurs noms.
        static List<string> Derouler(Run r)
        {
            var pas = new List<string>();
            int choix = 0;
            while (r.Etat != EtatDeRun.Finie)
            {
                Assert.That(pas.Count, Is.LessThan(200), "la run du cœur ne finit pas");
                if (r.Etat == EtatDeRun.AuBoss)
                {
                    pas.Add("boss " + r.Lieu.Boss);
                    r.VaincreLeBoss();
                    continue;
                }
                if (r.Etat == EtatDeRun.EnSalle)
                {
                    pas.Add("salle " + r.Salle);
                    r.Nettoyer();
                    pas.Add("seuil " + (r.AuSeuil != null ? r.AuSeuil.Nom : "rien"));
                }
                else
                {
                    pas.Add("halte");
                    if (r.Etal != null)
                        pas.Add("etal " + string.Join(", ", r.Butin.Emplacements.Select(e => e + " " + (r.Etal.AVendre(e)?.Nom ?? "rien") + " " + r.Etal.Prix(e))));
                }
                pas.Add("portes " + string.Join(", ", r.Portes.Select(p => p.ToString())));
                r.Prendre(choix++ % r.Portes.Count);
            }
            return pas;
        }

        // ------------------------------- le tirage du butin

        // Les fautes entre les tirages de `a` et de `b` : pour chaque emplacement de `a`, `tirages` tirages sur des graines
        // successives, sans rien porter, chacun nommé ; une faute par tirage qui diffère. Aucun tirage, ou aucun objet tiré,
        // est une faute : l'échantillon ne prouve rien.
        static List<string> FautesDesTirages(Butin a, Butin b, int tirages)
        {
            var fautes = new List<string>();
            int tires = 0;
            foreach (var emplacement in a.Emplacements)
            {
                for (int i = 0; i < tirages; i++)
                {
                    ulong graine = (ulong)i + 1;
                    var deA = new Tirage(a, graine).TirerDansLEmplacement(new Equipement(a), emplacement);
                    var deB = new Tirage(b, graine).TirerDansLEmplacement(new Equipement(b), emplacement);
                    if (deA != null) tires++;
                    if (deA?.Nom != deB?.Nom)
                        fautes.Add(emplacement + ", graine " + graine + " : « " + (deA?.Nom ?? "rien") + " » au lieu de « " + (deB?.Nom ?? "rien") + " »");
                }
            }
            if (tires == 0) fautes.Add("aucun objet tiré : l'échantillon est vide");
            return fautes;
        }

        // Sur 1 000 tirages par emplacement, le fichier d'objets du jeu tire les mêmes objets que le fichier à genres, objet
        // pour objet : ses objets, ses raretés, son départ, ses poids et ses plafonds sont les mêmes. Le tirage ne lit pas
        // les effets : le fichier à genres garde les siens, le fichier du jeu a les siens.
        [Test]
        public void LeFichierDObjetsDuJeuTireLesMemesObjetsQueLeFichierAGenres()
        {
            var duJeu = Butin.Lire(Texte(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS));
            var aGenres = Butin.Lire(Texte(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS_A_GENRES));
            Assert.That(aGenres.Genres, Is.Not.Empty, "le fichier à genres n'a pas de genre : la comparaison ne prouve rien");
            Assert.That(duJeu.Emplacements, Is.EqualTo(aGenres.Emplacements));
            Assert.That(duJeu.Objets.Select(o => o.Nom + " " + o.Emplacement + " " + o.Rarete),
                Is.EqualTo(aGenres.Objets.Select(o => o.Nom + " " + o.Emplacement + " " + o.Rarete)),
                "les objets ou leurs raretés ont changé");
            Assert.That(duJeu.Depart.Select(o => o.Nom), Is.EqualTo(aGenres.Depart.Select(o => o.Nom)), "le départ a changé");
            foreach (Rarete rarete in Enum.GetValues(typeof(Rarete)))
                Assert.That(duJeu.Poids(rarete), Is.EqualTo(aGenres.Poids(rarete)), "le poids " + Butin.Nom(rarete) + " a changé");
            foreach (TypeDEffet effet in Enum.GetValues(typeof(TypeDEffet)))
                Assert.That(duJeu.Plafond(effet), Is.EqualTo(aGenres.Plafond(effet)), "le plafond " + Butin.Nom(effet) + " a changé");

            var fautes = FautesDesTirages(duJeu, aGenres, TIRAGES);
            Assert.That(fautes, Is.Empty, "le fichier du jeu ne tire pas les objets du fichier à genres :\n" + string.Join("\n", fautes.Take(20)));
        }

        // Le fichier d'objets à genres, gardé hors du build, garde les valeurs d'avant : un commun porte l'effet fort (4 points,
        // 1 m, 2 crans), un rare l'effet faible (2 points, 0,5 m, 1 cran), un légendaire aucun effet. Il a des objets de chaque
        // rareté, sans quoi le test ne prouve rien.
        [Test]
        public void LeFichierAGenresGardeLesValeursDEffetDAvant()
        {
            var aGenres = Butin.Lire(Texte(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS_A_GENRES));
            var forts = new System.Collections.Generic.Dictionary<TypeDEffet, double> { { TypeDEffet.Degats, 4 }, { TypeDEffet.Dash, 1 }, { TypeDEffet.Ultime, 2 } };
            var faibles = new System.Collections.Generic.Dictionary<TypeDEffet, double> { { TypeDEffet.Degats, 2 }, { TypeDEffet.Dash, 0.5 }, { TypeDEffet.Ultime, 1 } };
            foreach (Rarete rarete in Enum.GetValues(typeof(Rarete)))
                Assert.That(aGenres.Objets.Any(o => o.Rarete == rarete), Is.True, "le fichier à genres n'a aucun objet « " + Butin.Nom(rarete) + " » : le test ne prouve rien");
            foreach (var objet in aGenres.Objets)
            {
                if (objet.Rarete == Rarete.Legendaire)
                {
                    Assert.That(objet.Effet, Is.Null, "« " + objet.Nom + " » (légendaire) du fichier à genres a pris un effet");
                    continue;
                }
                Assert.That(objet.Effet, Is.Not.Null, "« " + objet.Nom + " » du fichier à genres ne porte aucun effet");
                var attendues = objet.Rarete == Rarete.Commun ? forts : faibles;
                Assert.That(objet.ValeurDEffet, Is.EqualTo(attendues[objet.Effet.Value]).Within(1e-9),
                    "« " + objet.Nom + " » du fichier à genres n'a plus la valeur d'avant de sa rareté");
            }
        }

        // Rouge d'abord : aucun tirage est une faute, et un poids changé fait tirer d'autres objets, que la comparaison voit.
        [Test]
        public void UnEchantillonVideOuUnPoidsChangeEstVu()
        {
            var duJeu = Butin.Lire(Texte(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS));
            Assert.That(FautesDesTirages(duJeu, duJeu, 0), Is.Not.Empty, "un échantillon vide passe la comparaison");

            string texte = Texte(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            var motif = new Regex(@"^poids commun \d+", RegexOptions.Multiline);
            Assert.That(motif.IsMatch(texte), Is.True, "le fichier du jeu n'a pas de ligne « poids commun » : le contrôle ne prouve rien");
            var fausse = Butin.Lire(motif.Replace(texte, "poids commun " + (duJeu.Poids(Rarete.Commun) * 3)));
            Assert.That(FautesDesTirages(fausse, duJeu, TIRAGES), Is.Not.Empty, "un poids changé tire les mêmes objets : la comparaison ne voit rien");
        }

        // ------------------------------- les armes

        // Rouge d'abord : chacune des cinq armes du fichier du jeu, portée, donne à l'attaque qui part les sept chiffres du
        // premier coup de la suite de `ReglagesDuHeros.asset`, lus dans l'asset : l'élan, le coup, la récupération, la portée,
        // le demi-angle, les dégâts, et elle enchaîne ; aucune ne porte de genre. Chaque arme frappe d'une attaque fraîche,
        // le délai de la suite passé : la suite ne mêle pas un coup suivant à la comparaison.
        [Test]
        public void ChaqueArmePorteeDonneLAttaqueDuReglage()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(livre, Is.Not.Null, "le réglage du héros n'est pas à " + HerosTests.CHEMIN_DU_REGLAGE);
            var premier = livre.suiteDeLAttaque[0];
            Assert.That(Butin.Genres, Is.Empty, "le fichier d'objets du jeu déclare des genres : " + string.Join(", ", Butin.Genres.Select(g => g.Nom)));
            controle.equipement = equipement;
            var armes = Butin.Objets.Where(o => o.Emplacement == ARME).ToList();
            Assert.That(armes, Has.Count.EqualTo(ARMES), "le fichier du jeu n'a pas cinq armes");

            foreach (var arme in armes)
            {
                Assert.That(arme.Genre, Is.Null, arme.Nom + " porte le genre « " + arme.Genre?.Nom + " »");
                equipement.Echanger(arme.Emplacement, arme);
                Assert.That(equipement.Equipement.Porte(ARME), Is.SameAs(arme), arme.Nom + " n'est pas portée : le test ne prouve rien");
                Assert.That(controle.Genre, Is.Null, arme.Nom + " portée donne un genre au héros");
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "l'attaque ne part pas avec " + arme.Nom);
                var a = controle.Automate.AttaqueEnCours;
                Assert.That(a.genre, Is.Null, arme.Nom + " : l'attaque porte un genre");
                Assert.That(a.rang == 0 && !a.duDash, Is.True, arme.Nom + " : l'attaque n'est pas un premier coup de la suite, le test ne prouve rien");
                Assert.That(a.elan, Is.EqualTo(premier.elan), arme.Nom + " : l'élan");
                Assert.That(a.coup, Is.EqualTo(premier.coup), arme.Nom + " : le coup");
                Assert.That(a.recuperation, Is.EqualTo(premier.recuperation), arme.Nom + " : la récupération");
                Assert.That(a.portee, Is.EqualTo(premier.portee), arme.Nom + " : la portée");
                Assert.That(a.demiAngle, Is.EqualTo(premier.demiAngle), arme.Nom + " : le demi-angle");
                Assert.That(a.degats, Is.EqualTo(premier.degats), arme.Nom + " : les dégâts");
                Assert.That(a.enchaine, Is.True, arme.Nom + " : l'attaque n'enchaîne pas");
                for (int pas = 0; pas < 2000 && controle.Automate.Etat != EtatDuHeros.Libre; pas++) controle.Avancer(0.01f);
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros ne redevient pas libre après le coup de " + arme.Nom);
                // Une attaque pressée dans le délai de la suite lancerait le coup suivant : le délai passe, et l'arme
                // suivante frappe d'un premier coup.
                controle.Avancer(livre.delaiDeLaSuite + 0.01f);
            }
        }

        // ------------------------------- le fichier du joueur

        // Rouge d'abord : au lancement, un fichier du joueur qui avait choisi les Orgues et gardé la lance à bobine se relit.
        // La ligne du lieu est ignorée et dite au journal ; la run est à la fonderie, sans morceau du lieu, et le morceau qui
        // part est celui des salles, dès la première note, sans changement de morceau. La lance est portée, sans genre ; le
        // répertoire, l'objet gardé, les victoires et les contraintes sont ceux du fichier, relu sans sa ligne de lieu.
        [Test]
        public void UnFichierDuJoueurAuxOrguesSeReliALaFonderieAvecSonObjetGarde()
        {
            const string SANS_LIEU = "connu faux-a-cable\nconnu cape-de-suie\ngarde " + LANCE + "\nvictoires 2\ncontrainte " + COUPS_LOURDS + "\n";
            string chemin = CheminDUnFichierDuJoueur();
            Directory.CreateDirectory(Path.GetDirectoryName(chemin));
            File.WriteAllText(chemin, SANS_LIEU + "lieu " + ORGUES + "\n");

            // Le jeu lancé : un morceau neuf, pas encore parti, un équipement neuf et une run neuve sur ce fichier du joueur.
            var morceau = Poser(new GameObject("Morceau du lancement", typeof(AudioSource))).AddComponent<HorlogeDuMorceau>();
            morceau.reglages = temps;
            morceau.couches = couches;
            morceau.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            morceau.FabriqueDesSorties = (c, audio) => new SortieMuette();
            var equipementNeuf = Poser(new GameObject("Équipement du lancement")).AddComponent<EquipementDuHeros>();
            equipementNeuf.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(equipementNeuf.Preparer(), Is.True, "le fichier d'objets du jeu est refusé : " + equipementNeuf.Refus);
            var lancee = Poser(new GameObject("Run du lancement")).AddComponent<ControleDeLaRun>();
            lancee.fichier = run.fichier;
            lancee.salles = run.salles;
            lancee.lieux = run.lieux;
            lancee.salle = salle;
            lancee.heros = controle;
            lancee.horloge = morceau;
            lancee.equipement = equipementNeuf;
            lancee.seuil = seuil;
            lancee.reglages = reglagesDeLaRun;
            lancee.boss = boss;
            lancee.UtiliserLeFichierDuJoueur(chemin);

            LogAssert.Expect(LogType.Warning, new Regex("^" + Regex.Escape(FichierDuJoueur.MARQUE_DU_JOURNAL) + "le lieu « " + ORGUES + " » .*ignoré"));
            Assert.That(lancee.Preparer(), Is.True, "la run du lancement ne se prépare pas : " + lancee.Refus);
            Assert.That(lancee.FichierDuJoueurLu, Is.True, "le fichier du joueur est jugé abîmé");
            Assert.That(lancee.Lieu, Is.EqualTo(FONDERIE), "la run du lancement n'est pas à la fonderie");
            Assert.That(lancee.PlaceDuLieu, Is.Not.Null, "la fonderie n'a pas de place dans la scène");
            Assert.That(lancee.PlaceDuLieu.morceau, Is.Null, "la fonderie a un morceau du lieu");
            Assert.That(morceau.ReglagesEnSections, Is.Null, "avant la première note, le morceau d'un autre lieu est choisi");
            Assert.That(morceau.Demarrer(new SourceAudioPosee { TempsDsp = 3 }), Is.True);
            Assert.That(morceau.ReglagesEnSections, Is.Null, "au lancement, le morceau qui part n'est pas celui des salles");
            Assert.That(morceau.NumeroDuMorceau, Is.EqualTo(0), "au lancement, le morceau arrive par un changement de morceau");

            var butin = equipementNeuf.Butin;
            var lance = butin.Trouver(LANCE);
            Assert.That(lance, Is.Not.Null, "le fichier du jeu n'a plus la lance à bobine : le test ne prouve rien");
            Assert.That(lance.Genre, Is.Null, "la lance à bobine porte encore un genre");
            Assert.That(equipementNeuf.Equipement.Portes, Is.EqualTo(new[] { lance }), "l'objet gardé n'est pas porté avant le cercle");

            var attendu = EtatDuJoueur.Lire(SANS_LIEU, butin, lancee.Plan);
            var lu = lancee.EtatDuJoueur;
            Assert.That(lu.Lieu, Is.Null.Or.EqualTo(FONDERIE), "l'état garde le lieu ignoré");
            Assert.That(lu.Repertoire.Select(o => o.Nom), Is.EqualTo(attendu.Repertoire.Select(o => o.Nom)), "le répertoire n'est pas relu tel quel");
            Assert.That(lu.Gardes.Select(o => o.Nom), Is.EqualTo(new[] { LANCE }), "l'objet gardé n'est pas relu tel quel");
            Assert.That(lu.Victoires, Is.EqualTo(2), "les victoires ne sont pas relues telles quelles");
            Assert.That(lu.Contraintes, Is.EqualTo(new[] { COUPS_LOURDS }), "les contraintes ne sont pas relues telles quelles");
        }

        // ------------------------------- les fichiers changés hors d'une run

        // Le fichier de run ne change pas pendant une run. Hors d'une run, il change : la run se relit sur le fichier complet,
        // et le fichier du joueur, relu, rend les Orgues qu'il avait choisies, leur morceau, la borne possible et l'objet gardé
        // porté, et le dit une fois ; revenue au fichier du jeu, la run ignore de nouveau les Orgues, au journal, et repart à
        // la fonderie.
        [Test]
        public void LeFichierDeRunChangeHorsDUneRunEtLaRunSeRelit()
        {
            const string SANS_LIEU = "garde " + LANCE + "\nvictoires 1\n";
            string chemin = CheminDUnFichierDuJoueur();
            Directory.CreateDirectory(Path.GetDirectoryName(chemin));
            File.WriteAllText(chemin, SANS_LIEU + "lieu " + ORGUES + "\n");
            var jeu = run.fichier;
            var complet = AssetDatabase.LoadAssetAtPath<TextAsset>(CHEMIN_DE_LA_RUN_COMPLETE);
            Assert.That(complet, Is.Not.Null, "le fichier de run complet n'est pas à " + CHEMIN_DE_LA_RUN_COMPLETE);
            var lieuIgnore = new Regex("^" + Regex.Escape(FichierDuJoueur.MARQUE_DU_JOURNAL) + "le lieu « " + ORGUES + " » .*ignoré");
            LogAssert.Expect(LogType.Warning, lieuIgnore);
            run.UtiliserLeFichierDuJoueur(chemin);
            Assert.That(run.Preparer(), Is.True, "la run ne se prépare pas : " + run.Refus);
            Assert.That(run.Lieu, Is.EqualTo(FONDERIE));

            // Pendant une run, le fichier ne change pas.
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Assert.That(run.UtiliserLeFichierDeRun(complet), Is.False, "le fichier de run change pendant une run");
            Assert.That(run.fichier, Is.SameAs(jeu));
            Assert.That(run.Partie, Is.True, "la run s'arrête quand on essaie de changer son fichier");
            Assert.That(run.Plan.Lieux.Count, Is.EqualTo(1));
            controle.Recevoir(controle.PointsDeVie);
            relance.Relancer();
            Assert.That(run.Partie, Is.False, "la relance ne clôt pas la run : le test ne prouve rien");
            // La run close a enregistré son état sans le lieu ignoré : le fichier du joueur le reprend.
            File.WriteAllText(chemin, SANS_LIEU + "lieu " + ORGUES + "\n");

            int changements = 0;
            run.LeLieuAChange += () => changements++;
            Assert.That(run.UtiliserLeFichierDeRun(complet), Is.True, "le fichier de run complet est refusé : " + run.Refus);
            Assert.That(run.fichier, Is.SameAs(complet));
            Assert.That(run.Plan.Lieux.Select(l => l.Nom), Is.EqualTo(new[] { FONDERIE, ORGUES }), "la run ne s'est pas relue sur le fichier complet");
            Assert.That(run.FichierDuJoueurLu, Is.True, "le fichier du joueur n'est pas relu");
            Assert.That(run.Lieu, Is.EqualTo(ORGUES), "le lieu du fichier du joueur n'est pas rendu");
            Assert.That(changements, Is.EqualTo(1), "le changement de lieu n'est pas dit une fois");
            Assert.That(run.PeutChangerDeLieu, Is.True, "sur le fichier complet, le joueur ne peut pas changer de lieu");
            Assert.That(horloge.ReglagesEnSections, Is.SameAs(run.lieux[1].morceau), "le morceau des Orgues ne joue pas");
            Assert.That(equipement.Equipement.Portes, Is.EqualTo(new[] { Butin.Trouver(LANCE) }), "l'objet gardé n'est pas porté");
            Assert.That(run.EtatDuJoueur.Victoires, Is.EqualTo(1));

            LogAssert.Expect(LogType.Warning, lieuIgnore);
            Assert.That(run.UtiliserLeFichierDeRun(jeu), Is.True, "le fichier de run du jeu est refusé : " + run.Refus);
            Assert.That(run.Lieu, Is.EqualTo(FONDERIE), "revenue au fichier du jeu, la run n'est pas à la fonderie");
            Assert.That(changements, Is.EqualTo(2));
            Assert.That(run.PeutChangerDeLieu, Is.False);
            Assert.That(horloge.ReglagesEnSections, Is.Null, "revenue au fichier du jeu, le morceau des salles ne joue pas");
            Assert.That(equipement.Equipement.Portes, Is.EqualTo(new[] { Butin.Trouver(LANCE) }), "l'objet gardé n'est plus porté");
        }

        // Le fichier d'objets change hors d'une run : l'équipement relit le butin à genres, le dit, et la run relit le fichier
        // du joueur sur lui : l'objet gardé, la lance, est porté de nouveau, avec son genre, et l'état est celui de ce butin.
        // Pendant une run, il ne change pas.
        [Test]
        public void LeFichierDObjetsChangeHorsDUneRunEtLObjetGardeEstPorte()
        {
            UtiliserUnFichierDuJoueur("garde " + LANCE + "\n");
            controle.equipement = equipement;
            var avant = equipement.Butin;
            Assert.That(equipement.Equipement.Portes, Is.EqualTo(new[] { avant.Trouver(LANCE) }), "la lance gardée n'est pas portée : le test ne prouve rien");
            int changes = 0, vides = 0;
            equipement.LeButinAChange += () => changes++;
            equipement.EstVide += () => vides++;
            var aGenres = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS_A_GENRES);
            Assert.That(aGenres, Is.Not.Null, "le fichier d'objets à genres n'est pas à " + ButinSurLeSeuilTests.CHEMIN_DES_OBJETS_A_GENRES);

            Assert.That(equipement.UtiliserLeFichierDObjets(aGenres), Is.True, "le fichier d'objets à genres est refusé : " + equipement.Refus);
            Assert.That(equipement.fichier, Is.SameAs(aGenres));
            Assert.That(equipement.Butin, Is.Not.SameAs(avant), "le butin n'est pas relu");
            Assert.That(equipement.Butin.Genres.Select(g => g.Nom), Is.EquivalentTo(new[] { "estoc", "masse" }), "le butin relu n'a pas les genres du fichier");
            Assert.That(changes, Is.EqualTo(1), "le changement de butin n'est pas dit une fois");
            Assert.That(vides, Is.GreaterThan(0), "l'équipement vidé ne le dit pas");
            var lance = equipement.Butin.Trouver(LANCE);
            Assert.That(lance.Genre, Is.Not.Null.And.Property("Nom").EqualTo("estoc"), "la lance du fichier à genres n'est pas un estoc : le test ne prouve rien");
            Assert.That(equipement.Equipement.Portes, Is.EqualTo(new[] { lance }), "l'objet gardé n'est pas porté de nouveau, sur le nouveau butin");
            Assert.That(run.EtatDuJoueur.Butin, Is.SameAs(equipement.Butin), "l'état du joueur n'est pas relu sur le nouveau butin");
            Assert.That(controle.Genre, Is.SameAs(lance.Genre), "la lance portée ne donne pas son genre au héros");

            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            var pendant = equipement.Butin;
            var duJeu = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(equipement.UtiliserLeFichierDObjets(duJeu), Is.False, "le fichier d'objets change pendant une run");
            Assert.That(equipement.fichier, Is.SameAs(aGenres));
            Assert.That(equipement.Butin, Is.SameAs(pendant), "le butin change pendant une run");
            Assert.That(changes, Is.EqualTo(1));
            Assert.That(run.Partie, Is.True);
        }

        // ------------------------------- le build

        // Les fichiers complets restent hors du build : aucune scène du build n'en dépend, de près ou de loin, alors qu'elles
        // dépendent des deux fichiers du jeu. Une liste de scènes vide, ou des dépendances sans les fichiers du jeu, échouent :
        // le contrôle ne prouverait rien.
        [Test]
        public void LesFichiersCompletsNeSontPasDansLeBuild()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToList();
            Assert.That(scenes, Has.Member("Assets/Larsen/Scenes/Arene.unity"), "l'arène n'est pas une scène du build : le contrôle ne prouve rien");
            var dependances = AssetDatabase.GetDependencies(scenes.ToArray(), true);
            Assert.That(dependances, Has.Member(CHEMIN_DE_LA_RUN), "le build ne dépend pas du fichier de run du jeu : le contrôle ne prouve rien");
            Assert.That(dependances, Has.Member(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS), "le build ne dépend pas du fichier d'objets du jeu : le contrôle ne prouve rien");
            Assert.That(dependances, Has.No.Member(CHEMIN_DE_LA_RUN_COMPLETE), "le fichier de run complet entre dans le build");
            Assert.That(dependances, Has.No.Member(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS_A_GENRES), "le fichier d'objets à genres entre dans le build");
            Assert.That(CHEMIN_DE_LA_RUN_COMPLETE, Does.Not.Contain("/Resources/"), "le fichier de run complet est dans un dossier Resources : le build l'embarquerait");
            Assert.That(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS_A_GENRES, Does.Not.Contain("/Resources/"), "le fichier d'objets à genres est dans un dossier Resources : le build l'embarquerait");
        }

        // ------------------------------- les outils

        // Le texte d'un fichier du projet ; échoue s'il n'y est pas.
        static string Texte(string chemin)
        {
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(chemin);
            Assert.That(fichier, Is.Not.Null, "le fichier n'est pas à " + chemin);
            return fichier.text;
        }
    }
}
