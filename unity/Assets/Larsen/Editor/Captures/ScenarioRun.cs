using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // La run, de salle en salle jusqu'au boss (groupe « run » : `-larsenScenario run`), sept photos dans l'ordre de leur nom ;
    // ce que l'une laisse dans la scène, la suivante le reprend. La scène, la run, la salle, le seuil, la bourse, les mots des
    // portes, le bandeau, le marchand, le boss et sa barre, l'écran de mort et l'écran de fin sont ceux du jeu : rien n'est
    // fabriqué à la main, la sortie de la salle, l'ouverture de la run et l'entrée du boss ne sont pas débranchées. Les salles et les portes viennent de la graine de la run, tirée sur
    // l'horloge audio figée : toujours les mêmes, mais aucun scénario ne suppose leur ordre, chacun lit ce que la run propose.
    // Chaque salle est nettoyée de la même façon : chaque ennemi qui entre tombe d'un coup qui lui retire toute sa vie, et
    // l'horloge avance d'un temps par image ; chaque porte est franchie en posant le héros au-delà d'elle, puis le passage qu'elle
    // lance se joue sur l'horloge figée jusqu'au voile levé (`PassageDesCaptures`). Pour la photo, le
    // héros est posé sur le seuil et la caméra le suit à l'écart où la scène la tient.
    //   - « a-portes » : depuis le départ de la scène, le héros entre dans le cercle, la run part, et sa première salle est
    //     nettoyée : l'objet attend sur le seuil, au moins rare, devant le milieu des deux portes ; les deux portes sont
    //     ouvertes, et un mot sur un fond plein flotte au-dessus de chacune, celui que la run lui donne ; le bandeau dit
    //     « Salle 1 sur 12 · nettoyée ». Rien n'était posé avant le nettoyage.
    //   - « b-bourse » : le héros prend une porte « cuivre » dès que la run en propose une (sinon la première, et la salle
    //     suivante est nettoyée, jusqu'à la fin de la première série) : la salle « cuivre » nettoyée paie le gain de la salle
    //     et celui du cuivre, une note sonne, et le compteur, à droite des cases, dit le cuivre de la bourse. La photo
    //     montre le compteur monté et les nouvelles portes, sans objet sur le seuil.
    //   - « c-halte » : le héros prend la première porte et nettoie chaque salle jusqu'à la halte : aucun ennemi n'y entre,
    //     elle est nettoyée d'avance, ses portes sont celles que la run propose avec leurs mots, le bandeau dit « Halte »,
    //     et le seuil est vide : aucun objet n'y est posé, l'étal du marchand est seul à montrer des objets (le groupe
    //     « halte » le regarde).
    //   - « d-halte-du-boss » : de la halte, le héros prend la première porte à chaque fois et nettoie chaque salle, jusqu'à
    //     la troisième halte ; aucune porte « boss » ne s'ouvre avant elle. Le héros y est à sa place de départ, la vie
    //     pleine ; l'étal est posé, et une seule porte est ouverte, la première, avec son mot « boss » ; le bandeau dit
    //     « Halte ». La caméra garde son angle et se décale pour montrer l'étal, la porte et son mot.
    //   - « e-boss » : le héros passe la porte du boss : il garde sa vie, sa bourse et ce qu'il porte, la salle ferme ses
    //     portes, le morceau change pour celui du boss et le boss est posé à son arrivée. Le héros est posé face à lui, au sud ;
    //     la première phase entre. Le bandeau dit « Boss », la barre a ses quatre parts, la première seule allumée. La caméra
    //     cadre le héros et le boss.
    //   - « f-tombe-au-boss » : le héros est entamé à la main jusqu'à son dernier point de vie, puis un vrai coup du boss le
    //     fait tomber : l'écran de mort dit « Tombé », « Au boss » à la place de la salle, et le boss pour le dernier coup.
    //   - « g-run-finie » : le geste de l'écran de mort relance : la première salle attend dans son cercle, la bourse est
    //     vide, les cases aussi sauf celle de l'objet gardé, le morceau des salles est revenu, le boss est retiré et son
    //     cercle se revoit. Une nouvelle run part
    //     du cercle, joue ses douze salles et ses trois haltes, passe la porte du boss, et chaque part du boss est vidée d'un
    //     coup à l'image où sa phase entre : le boss tombe, et l'écran de fin dit « Run finie », « Salles jouées : 12 »,
    //     « Boss vaincu », la durée de la run et le meilleur combo ; le bandeau, la barre et les mots se taisent. La caméra
    //     est celle du jeu.
    // L'horloge audio est figée sur une sortie muette et le temps du jeu arrêté : rien ne dépend de la cadence de la capture.
    // Personne ne marche ; seul le boss frappe, et seulement quand le scénario mène l'horloge pour lui.
    static class ScenarioRun
    {
        internal const int IMAGES_DE_POSE = 10;
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel le héros entre dans le cercle.
        internal const int TEMPS_DE_L_ENTREE = 2;
        // Le héros franchit une porte quand il est posé à cette distance au-delà d'elle, le long de son axe z.
        const float AU_DELA_DE_LA_PORTE_M = 1.5f;
        // Les vagues d'une salle partent au plus tard ce nombre de temps après son ouverture ; chaque vague en laisse quatre de
        // plus avant que le nettoyage soit déclaré en retard.
        const int TEMPS_DE_L_OUVERTURE_AU_PLUS = 64;
        const int TEMPS_PAR_VAGUE_EN_PLUS = 4;
        // Le héros se tient à cette part du rayon du butin du seuil, de côté.
        const float PART_DU_RAYON = 0.6f;
        // Les temps que la halte reste sous l'œil du scénario : aucun ennemi n'y entre.
        const int TEMPS_DE_LA_HALTE = 8;
        // Face au boss, l'horloge avance d'un quart de temps par image : une annonce dure au moins deux temps.
        const int PAS_PAR_TEMPS = 4;
        // Le plus de pas qu'une attente face au boss peut durer avant que le scénario la dise bloquée.
        internal const int PAS_MAX = 600;
        // Le héros se tient à cette distance au sud de l'arrivée du boss : dans la frappe du boss.
        internal const float DISTANCE_DU_BOSS_M = 4f;
        // Un coup du héros qui vide n'importe quelle part d'un seul coup.
        internal const float COUP_QUI_VIDE = 100000f;
        // Les images du geste qui relance : bien plus que le délai de l'écran de mort.
        const int IMAGES_DU_GESTE = 600;
        const float IMAGE_S = 1f / 60f;

        internal sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        // Une sortie qui ne joue rien : l'horloge figée ne se recale sur aucune source, au passage au morceau du boss non plus.
        internal sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        // Ce que la scène porte et que les scénarios lisent.
        internal sealed class Scene
        {
            public ControleDuHeros heros;
            public ControleDeLaSalle salle;
            public ControleDeLaRun run;
            public HorlogeDuMorceau horloge;
            public ButinDuSeuil seuil;
            public MotsDesPortes mots;
            public BourseDuHeros bourse;
            public BandeauDeLArene bandeau;
            public EcranDeFin fin;
            public EmplacementsDuHeros cases;
            public MarchandDeLaHalte marchand;
            public ControleDuBoss boss;
            public BarreDuBoss barre;
            public EcranDeMort mort;
        }

        internal static SourceAudioFigee source;
        internal static Vector3 ecartDeJeu;
        internal static float hauteurDuHeros;
        // Les salles que les scénarios ont nettoyées depuis le départ de la run.
        internal static int sallesNettoyees;
        // Le gain de la bourse et les notes sonnées à l'image où la dernière salle a été nettoyée.
        static int dernierGain;
        static int dernieresNotes;

        [ScenarioDeCapture("run", "a-portes")]
        static IEnumerator Portes(Camera camera)
        {
            foreach (var image in DemarrerLaRun(camera)) yield return null;
            var s = Retrouver();

            foreach (var image in NettoyerLaSalle()) yield return null;
            foreach (var image in PoserLaPhoto(camera)) yield return null;

            var objet = s.seuil.AuSol;
            if (!s.seuil.Pose || objet == null || !s.seuil.FormeVisible) throw new InvalidOperationException("la première salle nettoyée ne pose aucun objet sur le seuil");
            if (objet.Rarete < Rarete.Rare) throw new InvalidOperationException("le premier objet de la run n'est pas au moins rare : " + objet.Nom + " (" + objet.Rarete + ")");
            VerifierQueLObjetEstDevantLesPortes(s);
            if (s.run.Run.Portes.Count != 2) throw new InvalidOperationException("la run propose " + s.run.Run.Portes.Count + " porte(s) au lieu de deux");
            VerifierLesPortes(s);
            VerifierLesMots(s);
            VerifierQueCelaSeVoit(camera, s, "l'objet du seuil", s.seuil.Forme.transform.position);
            VerifierQueLeHerosNeCachePasLObjet(camera, s);
            VerifierQueLesPortesSeVoient(camera, s);
            VerifierLeBandeau(s, string.Format(BandeauDeLArene.PHRASE_DE_LA_SALLE, 1, s.run.NombreDeSalles) + BandeauDeLArene.SEPARATEUR + BandeauDeLArene.PHRASE_DE_LA_FIN);
            if (s.bandeau.Phrase != "Salle 1 sur 12 · nettoyée") throw new InvalidOperationException("le bandeau dit « " + s.bandeau.Phrase + " » au lieu de « Salle 1 sur 12 · nettoyée »");
        }

        [ScenarioDeCapture("run", "b-bourse")]
        static IEnumerator Bourse(Camera camera)
        {
            var s = Retrouver();
            if (source == null || !s.run.Partie || s.run.Run.Etat != EtatDeRun.SurLeSeuil) throw new InvalidOperationException("« a-portes » n'a pas laissé la première salle nettoyée : « b-bourse » se joue après lui");

            // Une porte « cuivre » dès que la run en propose une ; sinon la première porte, jusqu'à la fin de la première série.
            // Une porte vers la halte en mène à la halte, qui se passe sans rien nettoyer ; la halte est la dernière étape.
            for (int pas = 0; ; pas++)
            {
                int cuivre = IndiceDeLaPorteCuivre(s);
                if (cuivre >= 0)
                {
                    foreach (var image in PasserLaPorte(cuivre)) yield return null;
                    break;
                }
                if (s.run.Run.Serie > 0 || s.run.EnHalte || pas > s.run.Plan.Series[0].SallesJouees + 1)
                    throw new InvalidOperationException("aucune porte « cuivre » n'est proposée avant la fin de la première série : " + DirePortes(s));
                foreach (var image in PasserLaPorte(0)) yield return null;
                if (s.run.Run.Etat == EtatDeRun.EnSalle)
                    foreach (var image in NettoyerLaSalle()) yield return null;
            }
            if (s.run.Run.Etat != EtatDeRun.EnSalle || s.run.Run.Promesse.Nature != NatureDeRecompense.Cuivre) throw new InvalidOperationException("la porte « cuivre » ne mène pas à une salle qui paie du cuivre");
            foreach (var image in NettoyerLaSalle()) yield return null;
            foreach (var image in PoserLaPhoto(camera)) yield return null;

            // À l'image du nettoyage : le gain de la salle et celui du cuivre, et une note.
            int attendu = s.run.Plan.GainParSalle + s.run.Plan.GainDuCuivre;
            if (dernierGain != attendu) throw new InvalidOperationException("la salle « cuivre » paie " + dernierGain + " au lieu de " + attendu);
            if (dernieresNotes != 1) throw new InvalidOperationException("la bourse a sonné " + dernieresNotes + " note(s) au lieu d'une");

            s.bourse.Actualiser();
            string dit = s.run.Cuivre + " cuivre";
            if (s.run.Cuivre < attendu) throw new InvalidOperationException("la bourse dit " + s.run.Cuivre + " : moins que ce que la salle a payé");
            if (s.bourse.Ecrit != dit) throw new InvalidOperationException("le compteur dit « " + s.bourse.Ecrit + " » au lieu de « " + dit + " »");
            VerifierQueLeCompteurSeVoit(s);
            VerifierLesPortes(s);
            VerifierLesMots(s);
            VerifierQueLesPortesSeVoient(camera, s);
            if (s.seuil.Pose || s.seuil.FormeVisible) throw new InvalidOperationException("un objet est posé sur le seuil d'une salle qui paie du cuivre");
        }

        [ScenarioDeCapture("run", "c-halte")]
        static IEnumerator Halte(Camera camera)
        {
            var s = Retrouver();
            if (source == null || !s.run.Partie || s.run.Run.Etat != EtatDeRun.SurLeSeuil) throw new InvalidOperationException("« b-bourse » n'a pas laissé une salle nettoyée : « c-halte » se joue après lui");

            foreach (var image in ALaHalte()) yield return null;
            foreach (var image in ResterALaHalte(s)) yield return null;
            foreach (var image in PoserLaPhoto(camera)) yield return null;

            if (s.salle.EnnemisVivants != 0 || s.salle.VaguesParties != 0) throw new InvalidOperationException("un ennemi est dans la halte");
            if (!s.run.EnHalte || !s.salle.EnHalte) throw new InvalidOperationException("la run et la salle ne sont pas à la halte");
            if (s.salle.Etat != EtatDeLaSalle.Nettoyee) throw new InvalidOperationException("la halte n'est pas nettoyée : " + s.salle.Etat);
            VerifierLesPortes(s);
            VerifierLesMots(s);
            VerifierQueLesPortesSeVoient(camera, s);
            VerifierLeBandeau(s, BandeauDeLArene.PHRASE_DE_LA_HALTE);
            if (s.seuil.Pose || s.seuil.FormeVisible || s.seuil.AuSol != null) throw new InvalidOperationException("un objet est posé sur le seuil de la halte");
        }

        [ScenarioDeCapture("run", "d-halte-du-boss")]
        static IEnumerator HalteDuBoss(Camera camera)
        {
            var s = Retrouver();
            if (source == null || !s.run.EnHalte) throw new InvalidOperationException("« c-halte » n'a pas laissé la run à la halte : « d-halte-du-boss » se joue après lui");

            // De la halte, la première porte à chaque fois, jusqu'à la troisième halte : la porte « boss » ne s'ouvre pas avant.
            int derniere = s.run.Plan.Series.Count - 1;
            for (int portes = 0; !(s.run.EnHalte && s.run.Run.Serie == derniere); portes++)
            {
                if (portes > s.run.NombreDeSalles + s.run.Plan.Haltes) throw new InvalidOperationException("la run n'arrive pas à sa troisième halte après " + portes + " porte(s)");
                if (s.run.Finie || !s.run.Partie) throw new InvalidOperationException("la run finit avant le boss : " + s.run.Run?.Etat);
                if (s.run.Run.Portes.Any(p => p.Destination == DestinationDePorte.Boss)) throw new InvalidOperationException("une porte « boss » s'ouvre avant la troisième halte : " + DirePortes(s));
                foreach (var image in PasserLaPorte(0)) yield return null;
                if (s.run.Run.Etat == EtatDeRun.EnSalle)
                    foreach (var image in NettoyerLaSalle()) yield return null;
            }
            foreach (var image in ResterALaHalte(s)) yield return null;

            // Le héros est à sa place de départ, où la porte l'a posé ; la caméra garde son angle et se décale pour montrer
            // l'étal, la porte et son mot.
            var pointDuMot = s.salle.porte.transform.position + Vector3.up * s.mots.reglages.hauteurDesMots;
            var points = s.marchand.Emplacements.Select(e => s.marchand.PositionDe(e)).ToList();
            points.Add(s.salle.porte.transform.position);
            points.Add(pointDuMot);
            camera.transform.position = s.heros.transform.position + ecartDeJeu;
            ScenarioBoss.Cadrer(camera, points);
            for (int i = 0; i < IMAGES_DE_POSE; i++) yield return null;

            if (s.run.Run.Portes.Count != 1 || s.run.Run.Portes[0].Destination != DestinationDePorte.Boss) throw new InvalidOperationException("la troisième halte n'a pas une seule porte, vers le boss : " + DirePortes(s));
            VerifierLesPortes(s);
            VerifierLesMots(s);
            if (s.mots.Mots.Count != 1 || s.mots.Mots[0] != MotsDesPortes.MOT_DU_BOSS) throw new InvalidOperationException("la porte de la troisième halte ne dit pas « boss » : [" + string.Join(", ", s.mots.Mots) + "]");
            if (!s.marchand.Pose || s.marchand.Emplacements.Count == 0) throw new InvalidOperationException("le dernier étal ne se montre pas");
            foreach (var emplacement in s.marchand.Emplacements)
                VerifierQueCelaSeVoit(camera, s, "l'objet « " + emplacement + " » de l'étal", s.marchand.PositionDe(emplacement));
            VerifierQueCelaSeVoit(camera, s, "la porte du boss", s.salle.porte.transform.position);
            VerifierQueCelaSeVoit(camera, s, "le mot de la porte du boss", pointDuMot);
            VerifierLeBandeau(s, BandeauDeLArene.PHRASE_DE_LA_HALTE);
            if (s.heros.PointsDeVie != s.heros.reglages.pointsDeVie) throw new InvalidOperationException("le héros n'a pas la vie pleine à la troisième halte : " + s.heros.PointsDeVie);
            if (s.seuil.Pose || s.seuil.FormeVisible) throw new InvalidOperationException("un objet est posé sur le seuil de la troisième halte");
        }

        [ScenarioDeCapture("run", "e-boss")]
        static IEnumerator Boss(Camera camera)
        {
            var s = Retrouver();
            if (source == null || !s.run.EnHalte || s.run.Run.Portes.Count != 1 || s.run.Run.Portes[0].Destination != DestinationDePorte.Boss)
                throw new InvalidOperationException("« d-halte-du-boss » n'a pas laissé la run à la troisième halte : « e-boss » se joue après lui");
            int vie = s.heros.PointsDeVie;
            int cuivre = s.run.Cuivre;
            var porte = s.cases.equipement.Equipement.Portes.ToList();
            int numero = s.horloge.NumeroDuMorceau;

            foreach (var image in PasserLaPorte(0)) yield return null;
            if (s.horloge.NumeroDuMorceau != numero + 1 || s.horloge.ReglagesEnSections != s.boss.morceau) throw new InvalidOperationException("la porte du boss ne fait pas partir le morceau du boss");
            if (s.heros.PointsDeVie != vie || s.run.Cuivre != cuivre || !s.cases.equipement.Equipement.Portes.SequenceEqual(porte))
                throw new InvalidOperationException("la porte du boss ne laisse pas au héros sa vie, sa bourse et ce qu'il porte");
            if (s.salle.porte.Ouverte || s.salle.secondePorte.Ouverte) throw new InvalidOperationException("une porte reste ouverte face au boss");
            if (!s.salle.CercleRetire || (s.salle.Cercle != null && s.salle.Cercle.enabled)) throw new InvalidOperationException("le cercle de départ se voit face au boss");
            if (s.marchand.Pose) throw new InvalidOperationException("l'étal reste face au boss");

            // Le héros face au boss, au sud de son arrivée ; la première phase entre.
            s.heros.Placer(new Vector3(s.boss.arrivee.position.x, hauteurDuHeros, s.boss.arrivee.position.z - DISTANCE_DU_BOSS_M));
            Physics.SyncTransforms();
            for (int pas = 0; s.boss.Combat == null || s.boss.Combat.Phase < 0; pas++)
            {
                if (pas > PAS_MAX) throw new InvalidOperationException("le boss n'entre pas dans sa première phase");
                foreach (var image in UnPas(s, true)) yield return null;
            }
            ScenarioBoss.Cadrer(camera, PointsDuBossEtDuHeros(s));
            for (int i = 0; i < IMAGES_DE_POSE; i++) yield return null;

            VerifierLeBandeau(s, BandeauDeLArene.PHRASE_DU_BOSS);
            s.barre.Actualiser();
            if (!s.barre.Visible) throw new InvalidOperationException("la barre du boss ne se voit pas");
            if (s.barre.Fonds.Count != s.boss.Plan.Phases.Count || s.barre.Fonds.Count != 4) throw new InvalidOperationException("la barre du boss a " + s.barre.Fonds.Count + " part(s) au lieu de quatre");
            for (int i = 0; i < s.barre.Fonds.Count; i++)
                if (s.barre.Allumee(i) != (i == 0)) throw new InvalidOperationException("la part " + i + " de la barre est " + (s.barre.Allumee(i) ? "allumée" : "éteinte") + " pendant la première phase");
            if (s.boss.Corps == null || !s.boss.Corps.Visible) throw new InvalidOperationException("le corps du boss ne se voit pas");
            VerifierQueCelaSeVoit(camera, s, "le boss", s.boss.Corps.transform.position);
            VerifierQueCelaSeVoit(camera, s, "le héros", s.heros.transform.position);
            if (s.mots.Mots.Count != 0) throw new InvalidOperationException("un mot de porte se montre face au boss : " + string.Join(", ", s.mots.Mots));
        }

        [ScenarioDeCapture("run", "f-tombe-au-boss")]
        static IEnumerator TombeAuBoss(Camera camera)
        {
            var s = Retrouver();
            if (source == null || !s.run.AuBoss || !s.boss.Engage || s.boss.Combat.Phase < 0) throw new InvalidOperationException("« e-boss » n'a pas laissé le boss engagé : « f-tombe-au-boss » se joue après lui");

            // Le héros est entamé à la main jusqu'à son dernier point de vie : c'est un vrai coup du boss qui le fait tomber.
            int reste = s.heros.PointsDeVie - 1;
            if (reste > 0) s.heros.Recevoir(reste);
            int coups = s.boss.CoupsResolus;
            for (int pas = 0; !s.heros.Tombe; pas++)
            {
                if (pas > PAS_MAX) throw new InvalidOperationException("aucun coup du boss ne fait tomber le héros");
                foreach (var image in UnPas(s, false)) yield return null;
            }
            if (s.boss.CoupsResolus <= coups || s.heros.DernierCoupRecu != s.boss.Reglages.nomALEcran) throw new InvalidOperationException("le héros n'est pas tombé d'un coup du boss : « " + s.heros.DernierCoupRecu + " »");
            ScenarioBoss.Cadrer(camera, PointsDuBossEtDuHeros(s));
            for (int i = 0; i < IMAGES_DE_POSE; i++) yield return null;

            if (!s.mort.Ouvert) throw new InvalidOperationException("le héros tombé au boss, l'écran de mort ne s'ouvre pas");
            if (s.mort.Titre == null || s.mort.Titre.text != EcranDeMort.TITRE) throw new InvalidOperationException("l'écran de mort ne dit pas « " + EcranDeMort.TITRE + " »");
            if (!s.mort.TombeAuBoss || s.mort.Salle.text != EcranDeMort.PHRASE_DU_BOSS || !s.mort.Salle.gameObject.activeInHierarchy)
                throw new InvalidOperationException("l'écran de mort ne dit pas « " + EcranDeMort.PHRASE_DU_BOSS + " » : « " + s.mort.Salle.text + " »");
            if (!s.mort.Coup.text.Contains(s.boss.Reglages.nomALEcran)) throw new InvalidOperationException("l'écran de mort ne nomme pas le boss : « " + s.mort.Coup.text + " »");
        }

        [ScenarioDeCapture("run", "g-run-finie")]
        static IEnumerator RunFinie(Camera camera)
        {
            var s = Retrouver();
            if (source == null || !s.heros.Tombe || !s.mort.Ouvert) throw new InvalidOperationException("« f-tombe-au-boss » n'a pas laissé le héros tombé : « g-run-finie » se joue après lui");
            int numero = s.horloge.NumeroDuMorceau;
            int departs = s.run.Departs;
            // L'objet que la relance rend : celui que la run a choisi à la chute, le plus rare de ceux que le héros porte.
            s.run.NoterLaFin();
            var garde = s.run.Choix;
            if (s.run.ObjetsDeLaFin.Count > 0 && garde == null) throw new InvalidOperationException("le héros tombé porte des objets, mais la run n'en a choisi aucun");

            // Le geste, pressé à chaque image : l'écran de mort relance dès que son délai le permet.
            for (int i = 0; s.heros.Tombe; i++)
            {
                if (i > IMAGES_DU_GESTE) throw new InvalidOperationException("le geste de l'écran de mort ne relance pas");
                s.mort.Avancer(i == 0 ? 0 : IMAGE_S, true, true);
            }
            for (int i = 0; i < IMAGES_DE_POSE; i++) yield return null;
            s.bourse.Actualiser();
            if (s.run.Partie || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la relance ne ramène pas la première salle en attente : " + s.salle.Etat);
            if (s.salle.CercleRetire || s.salle.Cercle == null || !s.salle.Cercle.enabled) throw new InvalidOperationException("la première salle ne montre pas son cercle après la relance");
            var portesApres = s.cases.equipement.Equipement.Portes;
            if (portesApres.Count != (garde != null ? 1 : 0) || (garde != null && !ReferenceEquals(portesApres[0], garde)))
                throw new InvalidOperationException("la relance ne vide pas les cases, sauf celle de l'objet gardé : " + string.Join(", ", portesApres.Select(o => o.Nom)));
            if (s.bourse.Ecrit != "0 cuivre") throw new InvalidOperationException("la relance ne vide pas la bourse : « " + s.bourse.Ecrit + " »");
            if (s.horloge.ReglagesEnSections != null || s.horloge.NumeroDuMorceau != numero + 1) throw new InvalidOperationException("la relance ne revient pas au morceau des salles");
            if (s.boss.Combat != null || s.boss.Corps != null) throw new InvalidOperationException("le boss reste dans l'arène après la relance");
            if (s.boss.RenduDuCercle == null || !s.boss.RenduDuCercle.enabled) throw new InvalidOperationException("le cercle du boss ne se revoit pas après la relance");
            if (s.mort.Ouvert) throw new InvalidOperationException("l'écran de mort reste ouvert après la relance");

            // Une nouvelle run part du cercle, sur le morceau des salles revenu, au milieu d'un de ses temps.
            double duree = 60.0 / s.horloge.reglages.tempo;
            source.TempsDsp = s.horloge.Depart + (TEMPS_DE_L_ENTREE + 0.5) * duree;
            s.heros.Placer(s.salle.depart.position + Vector3.up * hauteurDuHeros);
            Physics.SyncTransforms();
            yield return null;
            if (!s.run.Partie || s.run.Departs != departs + 1 || s.salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne fait pas partir une nouvelle run");
            sallesNettoyees = 0;

            // Les douze salles et les trois haltes, la première porte à chaque fois, puis la porte du boss.
            foreach (var image in NettoyerLaSalle()) yield return null;
            for (int portes = 0; !s.run.AuBoss; portes++)
            {
                if (portes > s.run.NombreDeSalles + s.run.Plan.Haltes) throw new InvalidOperationException("la nouvelle run n'arrive pas au boss après " + portes + " porte(s)");
                if (s.fin.Ouvert) throw new InvalidOperationException("l'écran de fin s'ouvre avant le boss, à la salle " + s.run.NumeroDeLaSalle);
                foreach (var image in PasserLaPorte(0)) yield return null;
                if (s.run.Run.Etat == EtatDeRun.EnSalle)
                    foreach (var image in NettoyerLaSalle()) yield return null;
            }

            // Chaque part du boss est vidée d'un coup à l'image où sa phase entre, avant qu'aucun coup n'ait pu frapper.
            int videes = 0;
            for (int pas = 0; !s.boss.Vaincu; pas++)
            {
                if (pas > PAS_MAX) throw new InvalidOperationException("le boss ne tombe pas : " + videes + " part(s) vidée(s)");
                if (s.fin.Ouvert) throw new InvalidOperationException("l'écran de fin s'ouvre avant la chute du boss");
                foreach (var image in UnPas(s, true)) yield return null;
                var combat = s.boss.Combat;
                if (s.boss.Vaincu || combat == null || combat.Phase != videes || combat.Chancelle) continue;
                s.boss.Corps.Encaisser(s.heros.reglages, COUP_QUI_VIDE, true);
                videes++;
            }
            if (videes != s.boss.Plan.Phases.Count) throw new InvalidOperationException("le boss tombe après " + videes + " part(s) au lieu de " + s.boss.Plan.Phases.Count);
            if (!s.run.Finie) throw new InvalidOperationException("le boss tombé ne finit pas la run");

            // La caméra reste celle du jeu : le héros, et elle à son écart.
            camera.transform.position = s.heros.transform.position + ecartDeJeu;
            for (int i = 0; i < IMAGES_DE_POSE; i++) yield return null;
            s.fin.Actualiser();
            s.bandeau.Actualiser();
            s.barre.Actualiser();

            if (!s.fin.Ouvert) throw new InvalidOperationException("le boss de la run tombé, l'écran de fin ne s'ouvre pas");
            if (s.fin.AuBoss) throw new InvalidOperationException("l'écran de fin s'ouvre comme celui du boss seul");
            if (s.fin.Titre == null || s.fin.Titre.text != EcranDeFin.TITRE) throw new InvalidOperationException("le titre de l'écran de fin est « " + (s.fin.Titre != null ? s.fin.Titre.text : "aucun") + " » au lieu de « " + EcranDeFin.TITRE + " »");
            string salles = string.Format(CultureInfo.InvariantCulture, EcranDeFin.PHRASE_DES_SALLES, s.run.NombreDeSalles);
            if (sallesNettoyees != s.run.NombreDeSalles) throw new InvalidOperationException(sallesNettoyees + " salle(s) nettoyée(s) sur " + s.run.NombreDeSalles);
            if (s.fin.Salles.text != salles || s.fin.Salles.text != "Salles jouées : 12") throw new InvalidOperationException("l'écran de fin dit « " + s.fin.Salles.text + " » au lieu de « Salles jouées : 12 »");
            if (s.fin.LigneDuBoss == null || s.fin.LigneDuBoss.text != EcranDeFin.TITRE_DU_BOSS || !s.fin.LigneDuBoss.gameObject.activeInHierarchy)
                throw new InvalidOperationException("l'écran de fin ne dit pas « " + EcranDeFin.TITRE_DU_BOSS + " »");
            if (!Regex.IsMatch(s.fin.Duree.text, @"^Durée : \d+ min \d\d s$") || s.fin.SecondesJouees <= 0) throw new InvalidOperationException("l'écran de fin ne dit pas une durée : « " + s.fin.Duree.text + " »");
            if (!Regex.IsMatch(s.fin.Meilleur.text, @"^Meilleur combo : \d+$")) throw new InvalidOperationException("l'écran de fin ne dit pas un meilleur combo : « " + s.fin.Meilleur.text + " »");
            if (s.fin.Toile == null || !s.fin.Toile.enabled || !s.fin.Toile.gameObject.activeInHierarchy) throw new InvalidOperationException("la toile de l'écran de fin n'est pas à l'écran");
            if (s.bandeau.Visible) throw new InvalidOperationException("le bandeau parle sous l'écran de fin : « " + s.bandeau.Phrase + " »");
            if (s.barre.Visible) throw new InvalidOperationException("la barre du boss se voit sous l'écran de fin");
            if (s.mots.Mots.Count != 0 || (s.mots.Toile != null && s.mots.Toile.enabled)) throw new InvalidOperationException("les mots des portes se montrent sous l'écran de fin : " + string.Join(", ", s.mots.Mots));
        }

        // ----- les gestes de la run -----

        // Lance la run depuis le départ de la scène : l'horloge audio est figée sur une sortie muette et le temps du jeu arrêté,
        // puis le héros entre dans le cercle au milieu d'un temps ; la run part, et sa première salle s'ouvre sur le suivant. Elle
        // pose `source`, `ecartDeJeu`, `hauteurDuHeros` et `sallesNettoyees`, que les gestes qui suivent lisent.
        internal static IEnumerable DemarrerLaRun(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var s = Retrouver();
            VerifierLeCablage(s);
            if (!s.run.Preparer()) throw new InvalidOperationException("la run ne peut pas se jouer : " + s.run.Refus);
            if (s.run.Partie || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la run est déjà partie : la capture se joue depuis le départ de la scène");

            ecartDeJeu = camera.transform.position - s.heros.transform.position;
            hauteurDuHeros = s.heros.transform.position.y;
            sallesNettoyees = 0;

            Time.timeScale = 0f;
            source = new SourceAudioFigee { TempsDsp = 1 };
            s.horloge.FabriqueDesSorties = (rang, audio) => new SortieMuette();
            s.horloge.UtiliserLesPreferences(new PreferencesDuTemps(s.horloge.reglages, null));
            if (!s.horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            s.horloge.Taire();
            double duree = 60.0 / s.horloge.reglages.tempo;

            // Le héros entre dans le cercle au milieu d'un temps : la run part, et sa première salle s'ouvre sur le suivant.
            if (s.seuil.Pose || s.seuil.FormeVisible) throw new InvalidOperationException("un objet est posé sur le seuil avant le départ de la run");
            s.heros.Placer(s.salle.depart.position + Vector3.up * hauteurDuHeros);
            Physics.SyncTransforms();
            source.TempsDsp = s.horloge.Depart + (TEMPS_DE_L_ENTREE + 0.5) * duree;
            yield return null;
            if (!s.run.Partie) throw new InvalidOperationException("le héros dans le cercle ne fait pas partir la run");
            if (s.salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la première salle : " + s.salle.Etat);
        }

        // Nettoie la salle en cours : à chaque image, tous les ennemis vivants tombent, puis l'horloge avance d'un temps ; la
        // coroutine s'arrête une fois la salle nettoyée. Rien n'est posé sur le seuil et la bourse ne bouge pas avant
        // ; à l'image du nettoyage, la bourse gagne le gain de la salle (et celui du cuivre si sa porte le promettait) et
        // sonne une note. L'objet du seuil sort ensuite de la neige en `TempsDApparitionDeLaRecompense` temps de l'horloge
        // audio : ils passent, puis une image, avant que la coroutine s'arrête, pour que l'objet soit à sa hauteur.
        internal static IEnumerable NettoyerLaSalle()
        {
            var s = Retrouver();
            string nom = s.run.Run.Salle + " (salle " + s.run.NumeroDeLaSalle + ")";
            if (s.run.Run.Etat != EtatDeRun.EnSalle || s.salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("la salle " + nom + " n'est pas en combat : " + s.salle.Etat);
            double duree = 60.0 / s.horloge.reglages.tempo;
            var plan = s.run.Run.Plan;
            int promet = plan.GainParSalle + (s.run.Run.Promesse.Nature == NatureDeRecompense.Cuivre ? plan.GainDuCuivre : 0);
            int cuivreAvant = s.run.Cuivre;
            int notesAvant = s.bourse.NotesJouees;
            var run = s.run.Run;

            double temps = Math.Floor((source.TempsDsp - s.horloge.Depart) / duree);
            int bornes = TEMPS_DE_L_OUVERTURE_AU_PLUS + TEMPS_PAR_VAGUE_EN_PLUS * s.salle.NombreDeVagues;
            int tour = 0;
            while (s.salle.Etat == EtatDeLaSalle.Combat)
            {
                if (tour++ >= bornes) throw new InvalidOperationException("la salle " + nom + " n'est pas nettoyée après " + bornes + " temps : " + s.salle.EnnemisVivants + " ennemi(s), " + s.salle.VaguesParties + " vague(s) sur " + s.salle.NombreDeVagues);
                if (s.seuil.Pose || s.seuil.FormeVisible) throw new InvalidOperationException("un objet est posé sur le seuil de la salle " + nom + " avant son nettoyage");
                if (s.run.Cuivre != cuivreAvant) throw new InvalidOperationException("la bourse bouge avant le nettoyage de la salle " + nom);
                if (s.heros.Tombe) throw new InvalidOperationException("le héros est tombé dans la salle " + nom);
                foreach (var ennemi in s.salle.Ennemis.ToList()) ennemi.Encaisser(s.heros.reglages, ennemi.reglages.pointsDeVie);
                temps += 1;
                source.TempsDsp = s.horloge.Depart + temps * duree;
                yield return null;
            }
            if (s.salle.Etat != EtatDeLaSalle.Nettoyee || run.Etat != EtatDeRun.SurLeSeuil) throw new InvalidOperationException("la salle " + nom + " n'est pas nettoyée : " + s.salle.Etat + ", " + run.Etat);
            dernierGain = s.run.Cuivre - cuivreAvant;
            dernieresNotes = s.bourse.NotesJouees - notesAvant;
            if (dernierGain != promet) throw new InvalidOperationException("la salle " + nom + " paie " + dernierGain + " au lieu de " + promet);
            if (dernieresNotes != 1) throw new InvalidOperationException("la salle " + nom + " nettoyée fait sonner " + dernieresNotes + " note(s) au lieu d'une");
            if (s.seuil.AuSol != run.AuSeuil || s.seuil.Pose != (run.AuSeuil != null)) throw new InvalidOperationException("le seuil de la salle " + nom + " ne pose pas l'objet que la run donne");
            sallesNettoyees++;

            temps += s.salle.reglages.TempsDApparitionDeLaRecompense;
            source.TempsDsp = s.horloge.Depart + temps * duree;
            yield return null;
        }

        // Pose le héros au-delà de la porte ouverte `i`, le long de son axe z : il la franchit à l'image qui suit. Échoue si la run
        // ne propose aucune porte, si la porte n'existe pas ou n'est pas ouverte.
        internal static void PoserAuDelaDeLaPorte(Scene s, int i)
        {
            var run = s.run.Run;
            var avant = run.Etat;
            if (avant != EtatDeRun.SurLeSeuil && avant != EtatDeRun.ALaHalte) throw new InvalidOperationException("la run ne propose aucune porte : " + avant);
            if (i < 0 || i >= run.Portes.Count) throw new InvalidOperationException("la porte " + i + " n'existe pas : " + DirePortes(s));
            var battant = i == 0 ? s.salle.porte : s.salle.secondePorte;
            if (battant == null || !battant.Ouverte) throw new InvalidOperationException("la porte " + i + " n'est pas ouverte : " + DirePortes(s));

            var au = battant.transform.position + battant.transform.forward * AU_DELA_DE_LA_PORTE_M;
            au.y = hauteurDuHeros;
            s.heros.Placer(au);
            Physics.SyncTransforms();
        }

        // Fait franchir la porte `i` : le héros est posé au-delà d'elle, une image passe, puis le passage qu'elle lance se joue
        // sur l'horloge figée jusqu'au voile levé (`PassageDesCaptures`). Après elle, la salle suivante est en combat, ou à la
        // halte, ou le boss est engagé dans la salle remise, ou la run est finie. L'horloge a avancé : le temps des gestes qui
        // suivent se relit sur `source`.
        internal static IEnumerable PasserLaPorte(int i)
        {
            var s = Retrouver();
            var run = s.run.Run;
            var avant = run.Etat;
            PoserAuDelaDeLaPorte(s, i);
            var porte = run.Portes[i];
            yield return null;

            if (!s.run.EnPassage && s.run.Run == run && run.Etat == avant) throw new InvalidOperationException("le héros posé au-delà de la porte « " + MotsDesPortes.Mot(porte) + " » ne la franchit pas");
            foreach (var image in PassageDesCaptures.JusquAuVoileLeve(s.run, s.horloge, t => source.TempsDsp = t)) yield return null;
            if (s.run.Run != run || run.Etat == avant) throw new InvalidOperationException("le héros posé au-delà de la porte « " + MotsDesPortes.Mot(porte) + " » ne la franchit pas");
            switch (run.Etat)
            {
                case EtatDeRun.EnSalle:
                    if (s.salle.Etat != EtatDeLaSalle.Combat || s.salle.EnHalte) throw new InvalidOperationException("la salle suivante n'est pas en combat : " + s.salle.Etat);
                    break;
                case EtatDeRun.ALaHalte:
                    if (!s.salle.EnHalte || s.salle.Etat != EtatDeLaSalle.Nettoyee) throw new InvalidOperationException("la porte « halte » ne mène pas à la halte : " + s.salle.Etat);
                    break;
                case EtatDeRun.AuBoss:
                    if (!s.boss.Engage) throw new InvalidOperationException("la porte « boss » n'engage pas le boss");
                    if (s.salle.EnHalte || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la salle n'est pas remise face au boss : " + s.salle.Etat);
                    break;
                case EtatDeRun.Finie:
                    break;
                default:
                    throw new InvalidOperationException("la porte franchie laisse la run dans l'état " + run.Etat);
            }
        }

        // Passe la halte où la run est arrivée : le héros y est ramené à sa place, les portes sont ouvertes ; au besoin, la
        // porte qui y mène est prise, en nettoyant les salles, jusqu'à la halte.
        internal static IEnumerable ALaHalte()
        {
            var s = Retrouver();
            for (int portes = 0; !s.run.EnHalte; portes++)
            {
                if (portes > s.run.NombreDeSalles) throw new InvalidOperationException("la run n'arrive pas à la halte après " + portes + " porte(s)");
                if (s.run.Finie || !s.run.Partie) throw new InvalidOperationException("la run est finie sans être passée par la halte");
                foreach (var image in PasserLaPorte(0)) yield return null;
                if (s.run.Run.Etat == EtatDeRun.EnSalle)
                    foreach (var image in NettoyerLaSalle()) yield return null;
            }
        }

        // À la halte, aucun ennemi n'est là ni n'entre pendant quelques temps d'horloge.
        internal static IEnumerable ResterALaHalte(Scene s)
        {
            double duree = 60.0 / s.horloge.reglages.tempo;
            double temps = Math.Floor((source.TempsDsp - s.horloge.Depart) / duree);
            for (int i = 0; i < TEMPS_DE_LA_HALTE; i++)
            {
                if (s.salle.EnnemisVivants != 0 || s.salle.VaguesParties != 0) throw new InvalidOperationException("un ennemi est entré à la halte au temps " + i);
                temps += 1;
                source.TempsDsp = s.horloge.Depart + temps * duree;
                yield return null;
            }
        }

        // Un pas de l'horloge face au boss : un quart de temps du morceau qui joue, une image. Si `soigner`, le héros retrouve
        // toute sa vie après le pas, et le scénario échoue s'il est tombé.
        internal static IEnumerable UnPas(Scene s, bool soigner)
        {
            source.TempsDsp += 60.0 / s.horloge.Horloge.Carte.Tempo / PAS_PAR_TEMPS;
            yield return null;
            if (!soigner) yield break;
            if (s.heros.Tombe) throw new InvalidOperationException("le héros est tombé pendant que le scénario menait l'horloge face au boss");
            s.heros.Soigner();
        }

        // Le boss et le héros : de quoi voir leurs deux corps, et la distance qui les sépare.
        internal static List<Vector3> PointsDuBossEtDuHeros(Scene s)
        {
            if (s.boss.Corps == null) throw new InvalidOperationException("le boss n'a pas de corps à cadrer");
            var points = ScenarioBoss.PointsDUnCorps(s.heros.transform, s.heros.Corps).ToList();
            points.AddRange(ScenarioBoss.PointsDUnCorps(s.boss.Corps.transform, s.boss.Corps.CorpsDuControleur));
            return points;
        }

        // Pose le héros sur le seuil, à la hauteur qu'il a en jeu, et la caméra à son écart de jeu ; des images passent pour que
        // les mots des portes se placent dans leur `LateUpdate`. Le héros est du côté droit de l'écran, à portée de ce que le
        // seuil porte : debout dessus, il cacherait l'objet.
        internal static IEnumerable PoserLaPhoto(Camera camera)
        {
            var s = Retrouver();
            var versLaDroite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            s.heros.Placer(s.seuil.PointDuSeuil() + versLaDroite * (s.seuil.reglages.rayonDuButin * PART_DU_RAYON) + Vector3.up * hauteurDuHeros);
            Physics.SyncTransforms();
            camera.transform.position = s.heros.transform.position + ecartDeJeu;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
        }

        // ----- ce qui se vérifie -----

        static int IndiceDeLaPorteCuivre(Scene s)
        {
            var portes = s.run.Run.Portes;
            for (int i = 0; i < portes.Count; i++)
                if (MotsDesPortes.Mot(portes[i]) == MotsDesPortes.MOT_DU_CUIVRE && portes[i].Destination == DestinationDePorte.Salle) return i;
            return -1;
        }

        internal static string DirePortes(Scene s) => "portes de la run : [" + string.Join(", ", s.run.Run.Portes.Select(MotsDesPortes.Mot)) + "], état " + s.run.Run.Etat;

        // Les portes de la salle sont ouvertes comme la run les propose : les premières ouvertes, les autres fermées.
        internal static void VerifierLesPortes(Scene s)
        {
            int n = s.run.Run.Portes.Count;
            if (n < 1 || n > 2) throw new InvalidOperationException("la run propose " + n + " porte(s) : " + DirePortes(s));
            if (s.salle.porte == null || s.salle.secondePorte == null) throw new InvalidOperationException("la salle n'a pas ses deux portes");
            if (s.salle.Etat != EtatDeLaSalle.Nettoyee) throw new InvalidOperationException("la salle n'est pas nettoyée : " + s.salle.Etat);
            if (s.salle.porte.Ouverte != (n >= 1) || s.salle.secondePorte.Ouverte != (n > 1))
                throw new InvalidOperationException("les portes ne sont pas ouvertes comme la run les propose (" + n + ") : première " + s.salle.porte.Ouverte + ", seconde " + s.salle.secondePorte.Ouverte);
        }

        // L'objet est posé au sol, devant le milieu des deux portes, dans la salle.
        static void VerifierQueLObjetEstDevantLesPortes(Scene s)
        {
            var porte = s.salle.porte;
            var milieu = (porte.transform.position + s.salle.secondePorte.transform.position) / 2;
            var porteAuSol = new Vector3(milieu.x, s.seuil.Seuil.y, milieu.z);
            float distance = Vector3.Distance(porteAuSol, s.seuil.Seuil);
            if (Mathf.Abs(distance - s.seuil.reglages.distanceDuSeuil) > 1e-3f) throw new InvalidOperationException("l'objet est à " + distance + " m du milieu des portes au lieu de " + s.seuil.reglages.distanceDuSeuil);
            if (Vector3.Dot(porteAuSol - s.seuil.Seuil, porte.transform.forward) <= 0) throw new InvalidOperationException("l'objet est posé hors de la salle");
        }

        // Le mot de chaque porte montrée est celui que la run lui donne, dans l'ordre des portes, sur un fond qui tient à l'écran.
        internal static void VerifierLesMots(Scene s)
        {
            var attendus = s.run.Run.Portes.Select(MotsDesPortes.Mot).ToList();
            var montres = s.mots.Mots;
            if (!attendus.SequenceEqual(montres)) throw new InvalidOperationException("les mots des portes sont [" + string.Join(", ", montres) + "] au lieu de [" + string.Join(", ", attendus) + "]");
            if (s.mots.Places.Count != attendus.Count) throw new InvalidOperationException("les mots n'ont pas chacun leur place");
            var ecran = new Rect(0, 0, Capture.LARGEUR, Capture.HAUTEUR);
            foreach (var place in s.mots.Places)
                if (!(place.width > 0) || !(place.height > 0) || place.xMin < ecran.xMin || place.xMax > ecran.xMax || place.yMin < ecran.yMin || place.yMax > ecran.yMax)
                    throw new InvalidOperationException("un mot ne tient pas à l'écran : " + place);
            if (s.mots.Toile == null || !s.mots.Toile.enabled) throw new InvalidOperationException("la toile des mots des portes n'est pas à l'écran");
        }

        internal static void VerifierLeBandeau(Scene s, string attendu)
        {
            s.bandeau.Actualiser();
            if (!s.bandeau.Visible || s.bandeau.Phrase != attendu) throw new InvalidOperationException("le bandeau dit « " + s.bandeau.Phrase + " » au lieu de « " + attendu + " »");
            if (s.bandeau.Texte == null || s.bandeau.Texte.text != attendu) throw new InvalidOperationException("le texte du bandeau n'est pas « " + attendu + " »");
        }

        // Le compteur de la bourse tient à l'écran, à droite des cases de l'équipement, et son texte l'habite.
        internal static void VerifierQueLeCompteurSeVoit(Scene s)
        {
            var heros = s.heros.reglages;
            var combo = s.cases.combo.reglages;
            int n = s.cases.Nombre;
            var cases = EmplacementsDuHeros.Rectangle(s.cases.reglages, heros, combo, n, Capture.HAUTEUR);
            var compteur = BourseDuHeros.Rectangle(s.bourse.reglages, s.cases.reglages, heros, combo, n, Capture.HAUTEUR);
            var texte = s.bourse.Texte;
            if (n <= 0 || compteur.width <= 0 || compteur.height <= 0) throw new InvalidOperationException("le compteur de la bourse n'a pas de place");
            if (compteur.xMin < cases.xMax || compteur.xMin < 0 || compteur.xMax > Capture.LARGEUR || compteur.yMin < 0 || compteur.yMax > Capture.HAUTEUR)
                throw new InvalidOperationException("le compteur " + compteur + " ne tient pas à l'écran à droite des cases " + cases);
            if (texte == null || s.bourse.Toile == null || !s.bourse.Toile.enabled || !texte.enabled || !texte.gameObject.activeInHierarchy || texte.color.a <= 0)
                throw new InvalidOperationException("le compteur de la bourse n'est pas à l'écran");
            if (Mathf.Abs(texte.rectTransform.anchoredPosition.x - compteur.x) > 1e-3f || Mathf.Abs(texte.rectTransform.sizeDelta.x - compteur.width) > 1e-3f)
                throw new InvalidOperationException("le texte du compteur n'est pas à la place que ses réglages disent : " + texte.rectTransform.anchoredPosition + " pour " + compteur);
            if (compteur.xMin + texte.preferredWidth > Capture.LARGEUR) throw new InvalidOperationException("le texte du compteur sort de l'écran : " + texte.preferredWidth + " px de large depuis " + compteur.xMin);
        }

        // L'objet du seuil ne passe pas derrière le héros : leurs rectangles à l'écran, tirés de leurs volumes, ne se recouvrent pas.
        static void VerifierQueLeHerosNeCachePasLObjet(Camera camera, Scene s)
        {
            var herosAEcran = RectangleAEcran(camera, s.heros.Corps.bounds);
            var objetAEcran = RectangleAEcran(camera, ScenarioHalte.BornesDeLaForme(s.seuil.Forme, "l'objet du seuil"));
            if (herosAEcran.Overlaps(objetAEcran)) throw new InvalidOperationException("le héros " + herosAEcran + " cache l'objet du seuil " + objetAEcran);
        }

        // Le plus petit rectangle d'écran, en pixels, qui contient les huit coins du volume.
        internal static Rect RectangleAEcran(Camera camera, Bounds volume)
        {
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var coin = volume.center + Vector3.Scale(volume.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var ecran = camera.WorldToScreenPoint(coin);
                xMin = Mathf.Min(xMin, ecran.x);
                xMax = Mathf.Max(xMax, ecran.x);
                yMin = Mathf.Min(yMin, ecran.y);
                yMax = Mathf.Max(yMax, ecran.y);
            }
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        internal static void VerifierQueLesPortesSeVoient(Camera camera, Scene s)
        {
            int n = s.run.Run.Portes.Count;
            VerifierQueCelaSeVoit(camera, s, "la première porte", s.salle.porte.transform.position);
            if (n > 1) VerifierQueCelaSeVoit(camera, s, "la seconde porte", s.salle.secondePorte.transform.position);
        }

        // `point` tient dans la photo, hors de l'interface (y compris le compteur de la bourse) : il n'a pas besoin de repère au bord.
        internal static void VerifierQueCelaSeVoit(Camera camera, Scene s, string nom, Vector3 point)
        {
            var heros = s.salle.heros;
            var interfaceDeLEcran = ReperesAuBord.RectanglesDeLInterface(heros.reglages, heros.horloge != null ? heros.horloge.couches : null,
                s.salle.ReglagesDuButin, s.salle.Emplacements, Capture.LARGEUR, Capture.HAUTEUR, s.salle.ReglagesDeLaRun);
            var place = ReperesAuBord.Placer(camera, Capture.LARGEUR, Capture.HAUTEUR, point, s.salle.reglages.tailleDUnRepereAuBord, s.salle.reglages.margeDesReperesAuBord, interfaceDeLEcran);
            if (!place.Visible) throw new InvalidOperationException(nom + " ne se voit pas sur la photo : " + place.Position);
        }

        // La scène relie ses écrans à la run et à la salle que les scénarios jouent.
        internal static void VerifierLeCablage(Scene s)
        {
            if (s.run.salle != s.salle || s.run.heros != s.heros || s.run.seuil != s.seuil) throw new InvalidOperationException("la run ne joue pas la salle, le héros ou le seuil de la scène");
            if (s.seuil.salle != s.salle || s.seuil.heros != s.heros) throw new InvalidOperationException("le seuil ne suit pas la salle ou le héros de la scène");
            if (s.salle.porte == null || s.salle.secondePorte == null) throw new InvalidOperationException("la salle n'a pas ses deux portes");
            if (s.mots.run != s.run || s.mots.salle != s.salle) throw new InvalidOperationException("les mots des portes ne suivent pas la run et la salle de la scène");
            if (s.bourse.run != s.run) throw new InvalidOperationException("la bourse ne lit pas la run de la scène");
            if (s.bandeau.run != s.run || s.bandeau.salle != s.salle) throw new InvalidOperationException("le bandeau ne suit pas la run et la salle de la scène");
            if (s.fin.run != s.run) throw new InvalidOperationException("l'écran de fin ne lit pas la run de la scène");
            if (s.seuil.equipement == null || s.seuil.equipement.Butin == null) throw new InvalidOperationException("le seuil n'a pas d'équipement au butin lu : " + (s.seuil.equipement != null ? s.seuil.equipement.Refus : "aucun"));
            if (s.run.boss != s.boss || s.boss.run != s.run) throw new InvalidOperationException("la run n'engage pas le boss de la scène, ou le boss ne suit pas la run");
            if (s.boss.heros != s.heros || s.boss.horloge != s.horloge || s.boss.salle != s.salle) throw new InvalidOperationException("le boss ne suit pas le héros, le morceau et la salle de la scène");
            if (s.bandeau.boss != s.boss || s.barre.boss != s.boss || s.fin.boss != s.boss) throw new InvalidOperationException("le bandeau, la barre ou l'écran de fin ne suit pas le boss de la scène");
            if (s.mort.run != s.run || s.mort.boss != s.boss) throw new InvalidOperationException("l'écran de mort ne suit pas la run et le boss de la scène");
            if (s.marchand.run != s.run) throw new InvalidOperationException("le marchand ne montre pas l'étal de la run de la scène");
            if (s.cases.equipement == null) throw new InvalidOperationException("les cases ne lisent aucun équipement");
        }

        internal static Scene Retrouver() => new Scene
        {
            heros = Retrouver<ControleDuHeros>(),
            salle = Retrouver<ControleDeLaSalle>(),
            run = Retrouver<ControleDeLaRun>(),
            horloge = Retrouver<HorlogeDuMorceau>(),
            seuil = Retrouver<ButinDuSeuil>(),
            mots = Retrouver<MotsDesPortes>(),
            bourse = Retrouver<BourseDuHeros>(),
            bandeau = Retrouver<BandeauDeLArene>(),
            fin = Retrouver<EcranDeFin>(),
            cases = Retrouver<EmplacementsDuHeros>(),
            marchand = Retrouver<MarchandDeLaHalte>(),
            boss = Retrouver<ControleDuBoss>(),
            barre = Retrouver<BarreDuBoss>(),
            mort = Retrouver<EcranDeMort>(),
        };

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
