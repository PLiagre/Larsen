using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Larsen.Tests
{
    // Les lieux de la run en scène, loin de l'arène : la scène de la run (« RunEnSceneEnEssai »), reliée au fichier de run
    // du jeu, à ses vingt-quatre salles et à ses deux lieux, la fonderie puis les Orgues.
    //   - Le lieu choisi est celui que l'état du joueur porte, la fonderie sans choix. `ChangerDeLieu` passe au suivant, à
    //     tour de rôle, l'enregistre tout de suite et le dit (`LeLieuAChange`) ; la run partie ou le boss engagé, rien ne
    //     change.
    //   - Partie aux Orgues, la run ne charge sur ses douze salles que des fichiers des Orgues, passe ses deux haltes, et
    //     finit après la douzième par la seule porte « fin » : l'écran de fin s'ouvre sans « Boss vaincu », et la run ne
    //     compte aucune victoire. Relancée, elle repart aux Orgues.
    //   - Partie à la fonderie, elle joue, graine pour graine, les mêmes salles, les mêmes portes, les mêmes objets et le
    //     même boss que le fichier de run du jeu sans ses lieux, tel qu'il était avant eux.
    //   - Rouge d'abord : un lieu qui nomme une salle qu'aucun fichier ne porte, ou qui n'a pas de place dans la scène, est
    //     refusé (`RUN : …`), et le héros dans le cercle ne lance rien.
    //   - Le fichier du joueur relu rend le lieu choisi ; un lieu que le fichier de run ne déclare pas y est ignoré et dit
    //     au journal (`SAUVEGARDE : …`) : la run part de la fonderie.
    //   - Aux Orgues, sans boss, le cercle du boss est caché et le héros qui s'y tient n'engage rien ; revenu à la fonderie,
    //     il l'engage.
    //   - Le temps du lieu : les Orgues choisies, leur morceau remplace celui des salles par le changement de morceau (rien
    //     de jugé avant son premier échantillon, le combo gardé), et l'horloge lit 100 battements par minute ; une vague
    //     des Orgues entre sur le temps de sa donnée, compté sur ce morceau. Leur ambiance arrive en fondu, sa part étant le
    //     temps audio passé sur sa durée. Au lancement, le fichier du joueur aux Orgues, leur morceau est le premier et leur
    //     ambiance est là sans fondu. Tombé aux Orgues, la relance rend leur morceau et leur ambiance en moins de cinq
    //     secondes.
    public class LieuxEnSceneTests : RunEnSceneEnEssai
    {
        // Les graines sur lesquelles la fonderie se compare au fichier d'avant les lieux.
        static readonly ulong[] GRAINES = { 1, 2, 3, 7, 42, 384000, 1234567, 987654321 };

        // ------------------------------- le choix du lieu

        // Sans choix, la run est à la fonderie, et son boss se joue. `ChangerDeLieu` passe aux Orgues, puis revient à la
        // fonderie, à tour de rôle : à chaque fois l'état porte le nouveau lieu, le fichier du joueur l'écrit tout de suite,
        // et `LeLieuAChange` le dit une fois. `LieuSuivant` nomme le lieu où le prochain changement mène.
        [Test]
        public void ChangerDeLieuPasseAuSuivantATourDeRoleEtLEnregistre()
        {
            string chemin = UtiliserUnFichierDuJoueur(null);
            int changements = 0;
            run.LeLieuAChange += () => changements++;
            Assert.That(run.Lieu, Is.EqualTo(FONDERIE), "sans choix, la run n'est pas au premier lieu");
            Assert.That(run.LieuSuivant, Is.EqualTo(ORGUES));
            Assert.That(run.BossDuLieuSeJoue, Is.True, "le boss de la fonderie ne se joue pas");
            Assert.That(run.PeutChangerDeLieu, Is.True);

            Assert.That(run.ChangerDeLieu(), Is.True, "le lieu ne change pas");
            Assert.That(run.Lieu, Is.EqualTo(ORGUES));
            Assert.That(run.EtatDuJoueur.Lieu, Is.EqualTo(ORGUES), "l'état ne porte pas le lieu choisi");
            Assert.That(changements, Is.EqualTo(1), "le changement n'est pas dit une fois");
            Assert.That(File.Exists(chemin), Is.True, "le changement de lieu n'est pas enregistré");
            Assert.That(LignesDuLieu(chemin), Is.EqualTo(new[] { "lieu " + ORGUES }), "le fichier du joueur n'écrit pas le lieu choisi");
            Assert.That(run.LieuSuivant, Is.EqualTo(FONDERIE), "après le dernier lieu, le suivant n'est pas le premier");
            Assert.That(run.BossDuLieuSeJoue, Is.False, "les Orgues ont un boss qui se joue");
            Assert.That(run.NombreDeSalles, Is.EqualTo(12));

            Assert.That(run.ChangerDeLieu(), Is.True);
            Assert.That(run.Lieu, Is.EqualTo(FONDERIE), "le tour des lieux ne revient pas au premier");
            Assert.That(changements, Is.EqualTo(2));
            Assert.That(LignesDuLieu(chemin), Is.EqualTo(new[] { "lieu " + FONDERIE }));
        }

        // La run partie, ou le boss engagé par son cercle (puis vaincu, jusqu'à sa remise), le lieu ne change pas : ni
        // l'état, ni le fichier, ni l'annonce.
        [Test]
        public void LeLieuNeChangePasRunPartieNiBossEngage()
        {
            string chemin = UtiliserUnFichierDuJoueur(null);
            int changements = 0;
            run.LeLieuAChange += () => changements++;

            // Le boss engagé par son cercle, à la fonderie.
            controle.Placer(boss.cercle.position + Vector3.up);
            Physics.SyncTransforms();
            Image(atteint + PAS);
            Assert.That(boss.Engage, Is.True, "le héros dans le cercle du boss ne l'engage pas : le test ne prouve rien");
            Assert.That(run.PeutChangerDeLieu, Is.False);
            Assert.That(run.ChangerDeLieu(), Is.False, "le lieu change le boss engagé");
            Assert.That(run.Lieu, Is.EqualTo(FONDERIE));
            Assert.That(File.Exists(chemin), Is.False, "le fichier du joueur s'écrit le boss engagé");
            Assert.That(changements, Is.EqualTo(0));

            // La remise du boss : le lieu change de nouveau.
            relance.Relancer();
            Assert.That(run.ChangerDeLieu(), Is.True, "le lieu ne change pas après la remise du boss");
            Assert.That(run.Lieu, Is.EqualTo(ORGUES));
            Assert.That(changements, Is.EqualTo(1));

            // La run partie aux Orgues.
            string avant = File.ReadAllText(chemin);
            EntrerDansLeCercle(atteint + 1);
            Assert.That(run.Run.Lieu.Nom, Is.EqualTo(ORGUES), "la run ne part pas dans le lieu choisi");
            Assert.That(run.PeutChangerDeLieu, Is.False);
            Assert.That(run.ChangerDeLieu(), Is.False, "le lieu change pendant la run");
            Assert.That(run.Lieu, Is.EqualTo(ORGUES));
            Assert.That(File.ReadAllText(chemin), Is.EqualTo(avant), "le fichier du joueur change pendant la run");
            Assert.That(changements, Is.EqualTo(1));
        }

        // ------------------------------- la run aux Orgues

        // Partie aux Orgues, la run joue ses douze salles, chacune chargée d'un fichier des Orgues, une seule fois, dans
        // l'ordre que le cœur a tiré ; aucune porte ne mène au boss, et la douzième n'a qu'une porte, vers la fin. La porte
        // passée, la run est finie : l'écran de fin dit « Run finie » et douze salles, sans « Boss vaincu », et l'état ne
        // compte aucune victoire. Le geste de l'écran de fin relance aux Orgues : le cercle du boss reste caché, et la run
        // suivante part aux Orgues.
        [Test]
        public void PartieAuxOrguesLaRunNeChargeQueLesSallesDesOrguesEtFinitSansBoss()
        {
            UtiliserUnFichierDuJoueur(null);
            Assert.That(run.ChangerDeLieu(), Is.True);
            Assert.That(run.Lieu, Is.EqualTo(ORGUES));
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Assert.That(run.Run.Lieu.Nom, Is.EqualTo(ORGUES), "la run ne part pas aux Orgues");
            Assert.That(run.Run.Lieu.Boss, Is.Null);

            var chargees = new List<string>();
            var dernieresPortes = new List<PorteDeRun>();
            JouerLaRunJusquALaFin(ou =>
            {
                Assert.That(run.Run.Portes.Any(p => p.Destination == DestinationDePorte.Boss), Is.False, "une porte mène au boss aux Orgues, " + ou);
                if (run.Run.Etat != EtatDeRun.SurLeSeuil) return;
                chargees.Add(salle.fichier.name);
                dernieresPortes = run.Run.Portes.ToList();
            });

            Assert.That(chargees, Has.Count.EqualTo(12), "la run aux Orgues ne joue pas douze salles");
            Assert.That(chargees, Has.All.StartsWith("orgues-"), "la run aux Orgues charge une salle de la fonderie");
            Assert.That(chargees, Is.Unique, "une salle des Orgues revient dans la run");
            Assert.That(chargees, Is.SubsetOf(NOMS_DES_SALLES_DES_ORGUES));
            Assert.That(chargees, Is.EqualTo(run.Run.SallesTirees.SelectMany(s => s)), "les salles jouées ne sont pas celles que le cœur a tirées");
            Assert.That(dernieresPortes, Is.EqualTo(new[] { PorteDeRun.VersLaFin }), "la douzième salle des Orgues n'a pas pour seule porte celle de la fin");

            Image(atteint + PAS);
            Assert.That(run.Finie, Is.True, "la run aux Orgues n'est pas finie après sa douzième salle");
            Assert.That(boss.Combat, Is.Null, "un boss est engagé aux Orgues");
            Assert.That(fin.Ouvert, Is.True, "l'écran de fin ne s'ouvre pas à la fin de la run aux Orgues");
            Assert.That(fin.Titre.text, Is.EqualTo("Run finie"));
            Assert.That(fin.Salles.text, Is.EqualTo("Salles jouées : 12"));
            Assert.That(fin.BossVaincuDansLaRun, Is.False, "l'écran de fin dit un boss vaincu aux Orgues");
            Assert.That(fin.LigneDuBoss.gameObject.activeSelf, Is.False, "la ligne « Boss vaincu » se voit à la fin d'une run sans boss");
            Assert.That(run.EtatDuJoueurLu.Victoires, Is.EqualTo(0), "la run aux Orgues, sans boss, compte une victoire");
            Assert.That(run.EtatDuJoueurLu.Lieu, Is.EqualTo(ORGUES), "la fin de la run oublie le lieu choisi");

            fin.Avancer(reglages.delaiAvantLaRelance, false, false);
            fin.Avancer(IMAGE_S, true, true);
            Assert.That(relance.Relances, Is.EqualTo(1), "le geste de l'écran de fin ne relance pas");
            Assert.That(run.Partie, Is.False);
            Assert.That(run.Lieu, Is.EqualTo(ORGUES), "la relance ne repart pas aux Orgues");
            Assert.That(boss.CercleOuvert, Is.False, "le cercle du boss se montre aux Orgues après la relance");
            EntrerDansLeCercle(atteint + 1);
            Assert.That(run.Run.Lieu.Nom, Is.EqualTo(ORGUES), "la run suivante ne part pas aux Orgues");
            Assert.That(salle.fichier.name, Does.StartWith("orgues-"));
        }

        // ------------------------------- la run à la fonderie

        // La fonderie est la run d'avant les lieux : pour chaque graine, la run du fichier du jeu partie à la fonderie (le
        // lieu choisi, ou sans choix) et celle du même fichier sans ses lieux (les lignes `lieu` et les séries et le boss des
        // Orgues retirés) tirent les mêmes salles, mènent au même boss, et, menées avec les mêmes choix, ont les mêmes
        // portes, les mêmes objets posés et le même boss au bout.
        [Test]
        public void PartieALaFonderieLaRunEstCelleDAvantLesLieuxGrainePourGraine()
        {
            var jeu = run.Plan;
            Assert.That(jeu, Is.Not.Null, "le fichier de run du jeu est refusé : " + run.Refus);
            var avant = PlanDAvantLesLieux();
            Assert.That(avant.ALieux, Is.False);
            Assert.That(avant.Boss, Is.EqualTo(boss.fichier.name), "le fichier d'avant les lieux ne mène pas au boss du jeu");
            var depart = EtatDuJoueur.Depart(Butin);

            foreach (var graine in GRAINES)
            {
                var reference = Derouler(new Run(avant, Butin, graine, depart));
                foreach (var etat in new[] { depart, depart.ChoisirLeLieu(FONDERIE) })
                {
                    var fonderie = new Run(jeu, Butin, graine, etat);
                    Assert.That(fonderie.Lieu.Nom, Is.EqualTo(FONDERIE));
                    string quand = "graine " + graine + (etat.Lieu != null ? ", la fonderie choisie" : ", sans choix");
                    Assert.That(Derouler(fonderie), Is.EqualTo(reference), "la fonderie ne joue pas la run d'avant les lieux, " + quand);
                }
            }
            Assert.That(Derouler(new Run(avant, Butin, GRAINES[0], depart)), Has.Some.StartsWith("boss " + boss.fichier.name), "la run d'avant les lieux ne passe pas par le boss : la comparaison ne prouve rien");
        }

        // En scène, revenue des Orgues à la fonderie, la run partie dans le cercle tire, sur la graine lue à l'entrée, les
        // salles que le fichier d'avant les lieux tire pour cette graine, et mène au même boss ; sa première salle est celle
        // de la fonderie.
        [Test]
        public void EnSceneLaFonderieTireLesSallesDAvantLesLieux()
        {
            UtiliserUnFichierDuJoueur(null);
            Assert.That(run.ChangerDeLieu(), Is.True);
            Assert.That(run.ChangerDeLieu(), Is.True);
            Assert.That(run.Lieu, Is.EqualTo(FONDERIE));
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            var partie = run.Run;
            var e = partie.EtatDeDepart;
            var reference = new Run(PlanDAvantLesLieux(), Butin, partie.Graine, new EtatDuJoueur(Butin, e.Repertoire, e.Gardes, e.Victoires, e.Contraintes));
            Assert.That(partie.Lieu.Nom, Is.EqualTo(FONDERIE));
            Assert.That(partie.SallesTirees, Is.EqualTo(reference.SallesTirees), "la fonderie ne tire pas les salles d'avant les lieux");
            Assert.That(partie.Lieu.Boss, Is.EqualTo(boss.fichier.name));
            Assert.That(salle.fichier.name, Is.EqualTo(reference.Salle), "la première salle chargée n'est pas celle d'avant les lieux");
            Assert.That(salle.fichier.name, Does.StartWith("serie-1-"));
        }

        // ------------------------------- les refus

        // Rouge d'abord : le fichier de run du jeu dont les Orgues nomment une salle qu'aucun fichier ne porte, ou dont les
        // Orgues n'ont pas de place dans la scène, est refusé et dit au journal, en nommant la salle ou le lieu : le héros
        // dans le cercle ne lance rien, et rien n'entre. Le même fichier, intact et avec ses deux places, est accepté.
        [TestCase(true, TestName = "UnLieuQuiNommeUneSalleSansFichierEstRefuse")]
        [TestCase(false, TestName = "UnLieuSansPlaceDansLaSceneEstRefuse")]
        public void UnLieuQuiNePeutPasSeJouerEstRefuseEtLeCercleNeLanceRien(bool sallePerdue)
        {
            Assert.That(run.Plan, Is.Not.Null, "le fichier de run du jeu intact est refusé : " + run.Refus);
            string texte = run.fichier.text;
            string attendu;
            LieuEnScene[] lieux = run.lieux;
            if (sallePerdue)
            {
                attendu = "orgues-sans-fichier";
                texte = texte.Replace("orgues-2-3", attendu);
                Assert.That(texte, Is.Not.EqualTo(run.fichier.text), "le fichier de run ne nomme pas orgues-2-3 : le test ne prouve rien");
            }
            else
            {
                attendu = ORGUES;
                lieux = run.lieux.Where(l => l.nom != ORGUES).ToArray();
                Assert.That(lieux, Has.Length.EqualTo(run.lieux.Length - 1), "la scène d'essai n'a pas de place pour les Orgues : le test ne prouve rien");
            }
            var faux = new TextAsset(texte) { name = "RunDuJeu" };
            aDetruire.Add(faux);
            run = RunSur(faux, lieux);
            LogAssert.Expect(LogType.Error, new Regex("^RUN : .*" + Regex.Escape(attendu)));
            controle.Placer(salle.depart.position + Vector3.up);
            Physics.SyncTransforms();
            Jouer(TEMPS_DE_L_ENTREE + 0.5, TEMPS_DE_L_ENTREE + 20);
            Assert.That(run.Refus, Does.Contain(attendu), "le refus ne nomme pas ce qui manque");
            Assert.That(run.Plan, Is.Null);
            Assert.That(run.Partie, Is.False, "une run part d'un fichier refusé");
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la salle s'ouvre sur une run refusée");
            Assert.That(salle.EnnemisVivants, Is.EqualTo(0));
        }

        // ------------------------------- le fichier du joueur

        // Le lieu choisi s'enregistre, et un fichier relu le rend : pointée vers un fichier neuf, la run est à la fonderie ;
        // ramenée vers celui où les Orgues ont été choisies, elle est aux Orgues, et le dit. Le lieu choisi ne touche ni le
        // répertoire, ni les victoires, ni les contraintes.
        [Test]
        public void LeFichierDuJoueurReluRendLeLieuChoisi()
        {
            string chemin = UtiliserUnFichierDuJoueur(null);
            var repertoire = run.Repertoire.ToList();
            Assert.That(run.ChangerDeLieu(), Is.True);
            Assert.That(LignesDuLieu(chemin), Is.EqualTo(new[] { "lieu " + ORGUES }));

            int changements = 0;
            run.LeLieuAChange += () => changements++;
            UtiliserUnFichierDuJoueur(null);
            Assert.That(run.Lieu, Is.EqualTo(FONDERIE), "un fichier neuf ne part pas du premier lieu");
            Assert.That(changements, Is.EqualTo(1), "le lieu relu n'est pas dit");
            run.UtiliserLeFichierDuJoueur(chemin);
            Assert.That(run.FichierDuJoueurLu, Is.True, "le fichier du joueur ne se relit pas");
            Assert.That(run.Lieu, Is.EqualTo(ORGUES), "le fichier relu ne rend pas le lieu choisi");
            Assert.That(changements, Is.EqualTo(2));
            Assert.That(run.Repertoire, Is.EqualTo(repertoire), "le choix du lieu change le répertoire");
            Assert.That(run.EtatDuJoueur.Victoires, Is.EqualTo(0));
            Assert.That(run.EtatDuJoueur.Contraintes, Is.Empty);
            Assert.That(boss.CercleOuvert, Is.False, "relue aux Orgues, la run montre le cercle du boss");
        }

        // Un fichier du joueur dont le lieu n'est plus dans le fichier de run se lit sans lui : la ligne est ignorée et dite
        // au journal, en nommant le lieu, et la run part de la fonderie ; le reste du fichier est lu.
        [Test]
        public void UnLieuInconnuDuFichierDuJoueurEstIgnoreEtDitAuJournal()
        {
            string chemin = UtiliserUnFichierDuJoueur(null);
            Assert.That(run.ChangerDeLieu(), Is.True);
            string texte = File.ReadAllText(chemin);
            string perdu = texte.Replace("lieu " + ORGUES, "lieu marais");
            Assert.That(perdu, Is.Not.EqualTo(texte), "le fichier du joueur n'écrit pas le lieu : le test ne prouve rien");
            File.WriteAllText(chemin, perdu);

            LogAssert.Expect(LogType.Warning, new Regex("^" + Regex.Escape(FichierDuJoueur.MARQUE_DU_JOURNAL) + "le lieu « marais » .*ignoré"));
            run.UtiliserLeFichierDuJoueur(chemin);
            Assert.That(run.FichierDuJoueurLu, Is.True, "le fichier du joueur est jugé abîmé pour un lieu disparu");
            Assert.That(run.Lieu, Is.EqualTo(FONDERIE), "un lieu disparu ne laisse pas la run au premier lieu");
            Assert.That(run.EtatDuJoueur.Lieu, Is.Null.Or.EqualTo(FONDERIE));
            Assert.That(run.Repertoire, Is.Not.Empty, "le reste du fichier n'est pas lu");
            Assert.That(boss.CercleOuvert, Is.True, "à la fonderie, le cercle du boss ne se montre pas");
        }

        // ------------------------------- le cercle du boss

        // Rouge d'abord : aux Orgues, sans boss, le cercle du boss est caché et le héros qui s'y tient n'engage rien, et le
        // morceau des salles continue ; revenu à la fonderie, le même héros, à la même place, l'engage à l'image suivante.
        [Test]
        public void AuxOrguesLeCercleDuBossEstCacheEtNEngageRien()
        {
            UtiliserUnFichierDuJoueur(null);
            Image(atteint + PAS);
            Assert.That(boss.CercleOuvert, Is.True, "à la fonderie, le cercle du boss n'est pas ouvert : le test ne prouve rien");
            Assert.That(boss.RenduDuCercle, Is.Not.Null, "le cercle du boss n'est pas posé");
            Assert.That(boss.RenduDuCercle.enabled, Is.True);

            Assert.That(run.ChangerDeLieu(), Is.True);
            controle.Placer(boss.cercle.position + Vector3.up);
            Physics.SyncTransforms();
            Jouer(atteint + PAS, atteint + 8);
            Assert.That(boss.CercleOuvert, Is.False, "aux Orgues, le cercle du boss est ouvert");
            Assert.That(boss.RenduDuCercle.enabled, Is.False, "aux Orgues, le cercle du boss se voit");
            Assert.That(boss.Combat, Is.Null, "aux Orgues, le héros dans le cercle engage le boss");
            Assert.That(horloge.ReglagesEnSections, Is.Not.SameAs(morceauDuBoss), "aux Orgues, le morceau du boss part");

            Assert.That(run.ChangerDeLieu(), Is.True);
            Image(atteint + PAS);
            Assert.That(boss.Engage, Is.True, "revenu à la fonderie, le héros dans le cercle n'engage pas le boss");
        }

        // ------------------------------- le morceau du lieu

        // Les Orgues choisies, leur morceau remplace celui des salles par le changement de morceau : il part sur une horloge
        // neuve, aucun geste n'est jugé avant son premier échantillon, le combo garde sa valeur, et l'horloge lit 100
        // battements par minute, un temps tous les 0,6 s. Revenu à la fonderie, le morceau des salles revient, à 120.
        [Test]
        public void ChoisirLesOrguesFaitJouerLeurMorceauA100BattementsParMinute()
        {
            UtiliserUnFichierDuJoueur(null);
            long premier = (long)Math.Ceiling(atteint) + 1;
            GestesJustes(GESTES, premier);
            Image(premier + GESTES - 0.5);
            int valeur = combo.Valeur;
            Assert.That(valeur, Is.GreaterThan(0), "le combo n'est pas monté : le test ne prouve rien");
            int numero = horloge.NumeroDuMorceau;

            Assert.That(run.ChangerDeLieu(), Is.True);
            var desOrgues = run.PlaceDuLieu.morceau;
            Assert.That(desOrgues, Is.Not.Null.And.SameAs(run.lieux[1].morceau), "les Orgues n'ont pas leur morceau");
            Assert.That(horloge.MorceauDuLieu, Is.SameAs(desOrgues));
            Assert.That(horloge.ReglagesEnSections, Is.SameAs(desOrgues), "le morceau des Orgues ne remplace pas celui des salles");
            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(numero + 1), "le morceau ne change pas par le changement de morceau");
            Assert.That(horloge.Juger(out _), Is.False, "un geste est jugé avant le premier échantillon du morceau des Orgues");
            Image(atteint + PAS);
            Assert.That(combo.Valeur, Is.EqualTo(valeur), "le combo ne garde pas sa valeur au changement de lieu");

            Jouer(atteint + PAS, atteint + 2);
            Assert.That(horloge.Commence, Is.True, "le morceau des Orgues ne commence pas");
            Assert.That(horloge.Horloge.Carte.Tempo, Is.EqualTo(100.0), "l'horloge ne lit pas 100 battements par minute aux Orgues");
            Assert.That(DureeDUnTempsEnCours, Is.EqualTo(0.6).Within(1e-9));
            LesTempsTombentA(100);

            Assert.That(run.ChangerDeLieu(), Is.True);
            Assert.That(horloge.ReglagesEnSections, Is.Null, "revenu à la fonderie, le morceau des salles ne revient pas");
            Jouer(atteint + PAS, atteint + 2);
            Assert.That(horloge.Horloge.Carte.Tempo, Is.EqualTo((double)temps.tempo));
            LesTempsTombentA(temps.tempo);
        }

        // Une vague des Orgues entre sur le temps que sa donnée dit, compté sur le morceau des Orgues : `apres` temps après
        // l'ouverture, à l'instant de l'horloge audio de ce temps à 0,6 s le temps, à une image près ; compté à 120
        // battements par minute, elle serait loin de là.
        [Test]
        public void UneVagueDesOrguesEntreSurLeTempsDeSaDonneeCompteSurLeurMorceau()
        {
            UtiliserUnFichierDuJoueur(null);
            Assert.That(run.ChangerDeLieu(), Is.True);
            var departs = new List<(DepartDeVague depart, double instant)>();
            salle.UneVagueEstPartie += d => departs.Add((d, source.TempsDsp));
            EntrerDansLeCercle(atteint + 1);
            Assert.That(salle.fichier.name, Does.StartWith("orgues-"), "la première salle n'est pas des Orgues");
            Assert.That(horloge.ReglagesEnSections, Is.SameAs(run.lieux[1].morceau), "le morceau des Orgues ne joue pas dans leur salle");

            double fin = atteint + TEMPS_MAX_PAR_SALLE;
            while (departs.Count == 0)
            {
                Assert.That(atteint, Is.LessThan(fin), "aucune vague n'entre");
                Image(atteint + PAS);
            }
            var (depart, instant) = departs[0];
            int apres = salle.Donnees.Vagues[0].TempsApres;
            Assert.That(depart.Indice, Is.EqualTo(0));
            Assert.That(depart.Temps, Is.EqualTo(salle.TempsDOuverture + apres), "la première vague n'entre pas « apres » temps après l'ouverture");
            double duree = 60.0 / horloge.ReglagesEnSections.tempo;
            Assert.That(duree, Is.EqualTo(0.6).Within(1e-9));
            double instantDuTemps = horloge.Depart + (depart.Temps + salle.TempsSuspendus) * duree;
            Assert.That(instant, Is.InRange(instantDuTemps - 1e-9, instantDuTemps + PAS * duree + 1e-9), "la vague n'entre pas sur son temps du morceau des Orgues");
            double a120 = horloge.Depart + (depart.Temps + salle.TempsSuspendus) * 60.0 / temps.tempo;
            Assert.That(Math.Abs(instant - a120), Is.GreaterThan(PAS * duree), "comptée à 120, la vague entrerait aussi là : le test ne prouve rien");
        }

        // L'ambiance de l'arène, reliée à la run : à la fonderie, celle de l'arène ; les Orgues choisies, la leur arrive par
        // le fondu, depuis ce qui se voyait. À chaque image, la part du fondu est le temps audio passé depuis le choix sur
        // `dureeDuFondu`, et la lumière est le mélange des deux à cette part ; au bout, c'est la lumière des Orgues.
        [Test]
        public void LaLumiereDesOrguesArriveEnFonduSurLHorlogeAudio()
        {
            UtiliserUnFichierDuJoueur(null);
            var ambianteDeLaScene = RenderSettings.ambientLight;
            try
            {
                var ambiance = AmbianceDeLAreneTests.PoserLAmbiance(aDetruire, AILLEURS, horloge, run, boss, relance);
                ambiance.Actualiser();
                var fonderie = run.lieux[0].ambiance;
                var orgues = run.lieux[1].ambiance;
                Assert.That(ambiance.reglages, Is.SameAs(fonderie), "à la fonderie, l'ambiance n'est pas celle de son lieu");
                Assert.That(ambiance.PartDuFondu, Is.EqualTo(1f));
                MemeCouleur(ambiance.CouleurDeLaLumiere, fonderie.salle.couleurDeLaLumiere, "la lumière de la fonderie");
                Assert.That(Proche(fonderie.salle.couleurDeLaLumiere, orgues.salle.couleurDeLaLumiere), Is.False, "les deux lumières sont égales : le test ne prouve rien");

                Assert.That(run.ChangerDeLieu(), Is.True);
                double debut = source.TempsDsp;
                ambiance.Actualiser();
                Assert.That(ambiance.reglages, Is.SameAs(orgues), "l'ambiance des Orgues ne remplace pas celle de la fonderie");
                Assert.That(ambiance.PartDuFondu, Is.EqualTo(0f), "le fondu ne part pas du choix");
                MemeCouleur(ambiance.CouleurDeLaLumiere, fonderie.salle.couleurDeLaLumiere, "au choix, la lumière part de celle de la fonderie");

                float duree = orgues.dureeDuFondu;
                Assert.That(duree, Is.GreaterThan(0f));
                int milieu = 0;
                while (ambiance.PartDuFondu < 1)
                {
                    Assert.That(source.TempsDsp - debut, Is.LessThan(duree + 0.5), "le fondu ne finit pas en sa durée");
                    Image(atteint + PAS);
                    ambiance.Actualiser();
                    double voulue = Math.Min(1, (source.TempsDsp - debut) / duree);
                    Assert.That(ambiance.PartDuFondu, Is.EqualTo(voulue).Within(1e-4), "la part du fondu ne suit pas l'horloge audio");
                    MemeCouleur(ambiance.CouleurDeLaLumiere, Color.Lerp(fonderie.salle.couleurDeLaLumiere, orgues.salle.couleurDeLaLumiere, ambiance.PartDuFondu), "la lumière au milieu du fondu");
                    if (ambiance.PartDuFondu > 0 && ambiance.PartDuFondu < 1) milieu++;
                }
                Assert.That(milieu, Is.GreaterThan(1), "aucune image au milieu du fondu : il ne prouve rien");
                MemeCouleur(ambiance.CouleurDeLaLumiere, orgues.salle.couleurDeLaLumiere, "au bout du fondu, la lumière des Orgues");
                MemeCouleur(ambiance.lumiere.color, orgues.salle.couleurDeLaLumiere, "la lumière de la scène au bout du fondu");
            }
            finally
            {
                RenderSettings.ambientLight = ambianteDeLaScene;
            }
        }

        // Au lancement du jeu, le fichier du joueur aux Orgues : le premier morceau est le leur, qu'il soit choisi avant le
        // départ du morceau ou juste après, avant son premier échantillon, sans changement de morceau ; et l'ambiance est la
        // leur dès sa première lecture, sans fondu.
        [TestCase(true, TestName = "AuLancementLesOrguesSontLaDesLaPremiereNoteRunLueAvantLeMorceau")]
        [TestCase(false, TestName = "AuLancementLesOrguesSontLaDesLaPremiereNoteMorceauPartiAvantLaRun")]
        public void AuLancementLesOrguesSontLaDesLaPremiereNote(bool runLueAvant)
        {
            string chemin = UtiliserUnFichierDuJoueur(null);
            Assert.That(run.ChangerDeLieu(), Is.True);
            Assert.That(LignesDuLieu(chemin), Is.EqualTo(new[] { "lieu " + ORGUES }));

            // Le jeu lancé : un morceau neuf, pas encore parti, et une run neuve sur le même fichier du joueur.
            var morceau = Poser(new GameObject("Morceau du lancement", typeof(AudioSource))).AddComponent<HorlogeDuMorceau>();
            morceau.reglages = temps;
            morceau.couches = couches;
            morceau.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            morceau.FabriqueDesSorties = (c, audio) => new SortieMuette();
            var sortie = new SourceAudioPosee { TempsDsp = 3 };
            var lancee = Poser(new GameObject("Run du lancement")).AddComponent<ControleDeLaRun>();
            lancee.fichier = run.fichier;
            lancee.salles = run.salles;
            lancee.lieux = run.lieux;
            lancee.salle = salle;
            lancee.heros = controle;
            lancee.horloge = morceau;
            lancee.equipement = equipement;
            lancee.seuil = seuil;
            lancee.reglages = reglagesDeLaRun;
            lancee.boss = boss;
            lancee.UtiliserLeFichierDuJoueur(chemin);

            if (runLueAvant)
            {
                Assert.That(lancee.Preparer(), Is.True, "la run du lancement ne se prépare pas : " + lancee.Refus);
                Assert.That(morceau.Joue, Is.False);
                Assert.That(morceau.Demarrer(sortie), Is.True);
            }
            else
            {
                Assert.That(morceau.Demarrer(sortie), Is.True);
                Assert.That(morceau.ReglagesEnSections, Is.Null, "le morceau part déjà aux Orgues : le test ne prouve rien");
                Assert.That(lancee.Preparer(), Is.True, "la run du lancement ne se prépare pas : " + lancee.Refus);
            }
            Assert.That(lancee.Lieu, Is.EqualTo(ORGUES), "la run du lancement n'est pas aux Orgues");
            Assert.That(morceau.ReglagesEnSections, Is.SameAs(run.lieux[1].morceau), "au lancement, le morceau des Orgues ne joue pas");
            Assert.That(morceau.NumeroDuMorceau, Is.EqualTo(0), "au lancement, le morceau des Orgues arrive par un changement de morceau");
            Assert.That(morceau.EchantillonsDeTousLesMorceaux, Is.EqualTo(0), "un autre morceau s'est fait entendre avant celui des Orgues");
            Assert.That(morceau.Clip.name, Does.StartWith(run.lieux[1].morceau.sections[0].nom), "le premier clip programmé n'est pas celui des Orgues");

            var ambianteDeLaScene = RenderSettings.ambientLight;
            try
            {
                var ambiance = AmbianceDeLAreneTests.PoserLAmbiance(aDetruire, AILLEURS, morceau, lancee, boss, null);
                Assert.That(ambiance.reglages, Is.Not.SameAs(run.lieux[1].ambiance), "l'ambiance d'essai est déjà celle des Orgues : le test ne prouve rien");
                ambiance.Actualiser();
                Assert.That(ambiance.reglages, Is.SameAs(run.lieux[1].ambiance), "au lancement, l'ambiance n'est pas celle des Orgues");
                Assert.That(ambiance.PartDuFondu, Is.EqualTo(1f), "au lancement, l'ambiance des Orgues arrive en fondu");
                MemeCouleur(ambiance.CouleurDeLaLumiere, run.lieux[1].ambiance.salle.couleurDeLaLumiere, "la lumière au lancement");
            }
            finally
            {
                RenderSettings.ambientLight = ambianteDeLaScene;
            }
        }

        // Tombé aux Orgues, le héros est relancé aux Orgues : leur morceau continue sans changer, leur ambiance est celle de
        // leur salle tout de suite, le cercle de départ attend et celui du boss reste caché, la borne est dressée et mène à
        // la fonderie ; et de la chute au premier geste
        // (la relance, plus `delaiAvantLaRelance`, plus `delaiDuDepart`), moins de cinq secondes. La run suivante part aux
        // Orgues.
        [Test]
        public void TombeAuxOrguesLaRelanceRendLeurMorceauEtLeurAmbiance()
        {
            UtiliserUnFichierDuJoueur(null);
            var ambianteDeLaScene = RenderSettings.ambientLight;
            try
            {
                var ambiance = AmbianceDeLAreneTests.PoserLAmbiance(aDetruire, AILLEURS, horloge, run, boss, relance);
                Assert.That(run.ChangerDeLieu(), Is.True);
                ambiance.Actualiser();
                EntrerDansLeCercle(atteint + 1);
                Jouer(atteint + PAS, atteint + 4);
                var desOrgues = run.lieux[1].morceau;
                Assert.That(horloge.ReglagesEnSections, Is.SameAs(desOrgues), "le morceau des Orgues ne joue pas dans leur salle : le test ne prouve rien");
                int numero = horloge.NumeroDuMorceau;

                controle.Recevoir(controle.PointsDeVie);
                Assert.That(controle.Tombe, Is.True);
                relance.Relancer();
                Assert.That(run.Partie, Is.False, "la chute ne clôt pas la run");
                Assert.That(run.Lieu, Is.EqualTo(ORGUES), "la relance ne reste pas aux Orgues");
                Assert.That(horloge.ReglagesEnSections, Is.SameAs(desOrgues), "la relance ne rend pas le morceau des Orgues");
                Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(numero), "la relance change de morceau aux Orgues");
                Assert.That(ambiance.reglages, Is.SameAs(run.lieux[1].ambiance), "la relance ne rend pas l'ambiance des Orgues");
                Assert.That(ambiance.LieuEnCours, Is.EqualTo(AmbianceDeLArene.Lieu.Salle));
                Assert.That(ambiance.PartDuFondu, Is.EqualTo(1f), "la relance rend l'ambiance en fondu");
                MemeCouleur(ambiance.CouleurDeLaLumiere, run.lieux[1].ambiance.salle.couleurDeLaLumiere, "la lumière après la relance");
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente));
                Assert.That(salle.Cercle.enabled, Is.True, "la première salle ne montre pas son cercle");
                Assert.That(boss.CercleOuvert, Is.False, "le cercle du boss se montre aux Orgues après la relance");
                var borne = Poser(new GameObject("Borne d'essai")).AddComponent<BorneDesLieux>();
                borne.reglages = reglagesDeLaRun;
                borne.run = run;
                borne.heros = controle;
                borne.seuil = seuil;
                borne.salle = salle;
                borne.boss = boss;
                borne.horloge = horloge;
                borne.Actualiser();
                Assert.That(borne.Dressee, Is.True, "la borne n'est pas dressée après la relance aux Orgues");
                Assert.That(run.LieuSuivant, Is.EqualTo(FONDERIE), "la borne ne mène pas à la fonderie depuis les Orgues");
                Assert.That(relance.DureeDeLaDerniereRelance, Is.GreaterThanOrEqualTo(0), "la relance n'est pas mesurée");
                double total = relance.DureeDeLaDerniereRelance + reglages.delaiAvantLaRelance + temps.delaiDuDepart;
                TestContext.WriteLine("relance " + relance.DureeDeLaDerniereRelance + " s + délai " + reglages.delaiAvantLaRelance + " s + départ du morceau " + temps.delaiDuDepart + " s");
                Assert.That(total, Is.LessThan(5.0), "de la chute aux Orgues au premier geste, plus de cinq secondes");

                Image(atteint + PAS);
                EntrerDansLeCercle(atteint + 1);
                Assert.That(run.Run.Lieu.Nom, Is.EqualTo(ORGUES), "la run suivante ne part pas aux Orgues");
            }
            finally
            {
                RenderSettings.ambientLight = ambianteDeLaScene;
            }
        }

        // ------------------------------- les outils

        static bool Proche(Color a, Color b) => Mathf.Abs(a.r - b.r) < 1e-4f && Mathf.Abs(a.g - b.g) < 1e-4f && Mathf.Abs(a.b - b.b) < 1e-4f;

        static void MemeCouleur(Color lue, Color voulue, string quoi) => Assert.That(Proche(lue, voulue), Is.True, quoi + " : " + lue + " au lieu de " + voulue);

        // Les temps du morceau qui joue tombent tous les `60 ÷ tempo` secondes : juste après le temps k, l'horloge dit k.
        void LesTempsTombentA(double tempo)
        {
            int frequence = horloge.Horloge.Frequence;
            for (int k = 1; k <= 8; k++)
            {
                long juste = (long)Math.Ceiling(k * 60.0 / tempo * frequence) + 1;
                Assert.That(horloge.Horloge.TempsEnCours(juste), Is.EqualTo(k), "le temps " + k + " ne tombe pas à " + (k * 60.0 / tempo) + " s");
            }
        }

        // Les lignes `lieu` du fichier du joueur à `chemin`.
        static string[] LignesDuLieu(string chemin) =>
            File.ReadAllLines(chemin).Select(l => l.Trim()).Where(l => l.StartsWith(EtatDuJoueur.CleLieu + " ")).ToArray();

        // Le plan du fichier de run du jeu tel qu'il était avant les lieux : sans ses lignes `lieu`, ni les séries et le boss
        // des lieux qui suivent le premier ; les lignes communes restent. Lu avec les salles et le boss de la scène.
        PlanDeRun PlanDAvantLesLieux()
        {
            var texte = new StringBuilder();
            int lieux = 0;
            foreach (var ligne in run.fichier.text.Split('\n'))
            {
                string utile = ligne.Split('#')[0];
                var mots = utile.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                string cle = mots.Length > 0 ? mots[0] : "";
                if (cle == PlanDeRun.CleLieu)
                {
                    lieux++;
                    continue;
                }
                if (lieux > 1 && (cle == PlanDeRun.CleSerie || cle == PlanDeRun.CleBoss)) continue;
                texte.Append(ligne).Append('\n');
            }
            Assert.That(lieux, Is.EqualTo(2), "le fichier de run du jeu n'a pas deux lignes « lieu » : la comparaison ne prouve rien");
            return PlanDeRun.Lire(texte.ToString(), run.salles.Select(f => f.name).ToList(), new[] { boss.fichier.name });
        }

        // La run du cœur `r` menée jusqu'à sa fin, toujours par la porte suivante à tour de rôle, le boss vaincu : chaque
        // salle, l'objet posé sur son seuil, chaque halte, chaque jeu de portes, et le boss, dans l'ordre.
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
                else pas.Add("halte");
                pas.Add("portes " + string.Join(", ", r.Portes.Select(p => p.ToString())));
                r.Prendre(choix++ % r.Portes.Count);
            }
            return pas;
        }

        // Une run sur `fichier`, aux places `lieux`, reliée comme celle de l'essai, qui prend la main sur la salle et sur le
        // cercle du boss à sa place.
        ControleDeLaRun RunSur(TextAsset fichier, LieuEnScene[] lieux)
        {
            var neuve = Poser(new GameObject("Run d'essai sur un autre fichier")).AddComponent<ControleDeLaRun>();
            neuve.fichier = fichier;
            neuve.salles = run.salles;
            neuve.lieux = lieux;
            neuve.salle = salle;
            neuve.heros = controle;
            neuve.horloge = horloge;
            neuve.equipement = equipement;
            neuve.seuil = seuil;
            neuve.reglages = reglagesDeLaRun;
            neuve.boss = boss;
            boss.run = neuve;
            neuve.Brancher();
            return neuve;
        }
    }
}
