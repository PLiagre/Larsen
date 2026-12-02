using System;
using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // La run en scène : elle joue ce que le cœur décide (`Run`), salle après salle, dans la même scène, sans chargement.
    //   - Le fichier de run du jeu nomme ses salles ; chacune est un fichier de salle de `salles`, nommé comme elle. Le
    //     cœur lit le plan une fois, avec la liste de ces noms : un fichier refusé (sans série, une salle qu'aucun fichier
    //     ne porte…) est dit au journal (`RUN : …`, avec sa raison et sa ligne), et la run ne part jamais.
    //   - La run part quand le héros entre dans le cercle de la première salle : sa graine est le nombre d'échantillons
    //     joués à cet instant sur l'horloge audio, par tous les morceaux depuis son départ. Ce compte ne revient jamais en
    //     arrière, même quand le morceau des salles repart après celui du boss : la run suivante part toujours sur une
    //     graine neuve. La salle charge alors la première salle que le cœur a tirée, et s'ouvre sur le temps suivant. Ce que le héros porte est celui de la run, vide au départ.
    //   - La salle nettoyée paie la bourse (le gain de la salle, plus celui du cuivre si sa porte en promettait) et pose
    //     sur le seuil l'objet que sa porte promettait, à cette image ; ses portes s'ouvrent, une ou deux, selon ce que la
    //     run propose.
    //   - La porte franchie fait passer la run : la salle suivante se charge sur place et s'ouvre aussitôt, sans cercle, le
    //     héros posé à sa place de départ ; il garde sa vie, son ultime, son combo, ce qu'il porte et sa bourse. La halte
    //     est une salle sans ennemi aux portes ouvertes : le héros y entre la vie pleine (le seul soin du jeu), et le combo
    //     n'y fond pas (`ComboDuHeros` lit `EnHalte`). L'étal du cœur s'y montre (`MarchandDeLaHalte`) : `EchangerALEtal`
    //     y achète ou y reprend un achat, par le cœur. Après la dernière salle, sans boss, la run est finie.
    //   - Le boss : un fichier de run qui nomme un boss n'est accepté que si la scène relie un boss qui se joue, nommé
    //     comme son fichier de boss ; sinon il est refusé, pour que la run ne mène jamais à une porte que la scène ne sait
    //     pas jouer. Après la dernière série, la halte n'a qu'une porte, vers lui. La franchir pose le héros à sa place
    //     de départ sans rien lui retirer, remet la salle (portes fermées, plus repérées) et engage le boss comme son
    //     cercle le ferait : le morceau du boss part, au plafond de ce que le héros porte. Le boss tombé, la run est finie.
    //   - `Abandonner` : le héros est tombé, dans une salle ou face au boss. La run est close (sa bourse et ce qu'il porte
    //     se vident), et la suivante attendra de nouveau le cercle, sur une graine neuve.
    //   - La durée de la run se lit sur l'horloge audio : les échantillons joués de son départ à sa fin, sans ceux passés
    //     combat suspendu (la pause ouverte). Ceux de la halte et du boss comptent : la halte n'est pas une pause.
    public sealed class ControleDeLaRun : MonoBehaviour
    {
        [Tooltip("le fichier de run du jeu (docs/REGLES.md, « La run »)")]
        public TextAsset fichier;
        [Tooltip("les fichiers des salles de la run, chacun nommé comme la salle que le fichier de run nomme")]
        public TextAsset[] salles;
        [Tooltip("la salle de la scène : elle joue chaque salle de la run, l'une après l'autre")]
        public ControleDeLaSalle salle;
        public ControleDuHeros heros;
        [Tooltip("le morceau : ses échantillons joués donnent la graine de la run et sa durée")]
        public HorlogeDuMorceau horloge;
        [Tooltip("ce que le héros porte : le butin lu y donne celui de la run")]
        public EquipementDuHeros equipement;
        [Tooltip("le butin du seuil : il pose l'objet que la salle nettoyée donne")]
        public ButinDuSeuil seuil;
        [Tooltip("les réglages de la run à l'écran : la salle les donne aux repères du bord, qui laissent la place du compteur de la bourse")]
        public ReglagesDeLaRun reglages;
        [Tooltip("le boss de la scène : la run qui en nomme un l'engage après sa dernière halte ; sans lui, elle est refusée")]
        public ControleDuBoss boss;

        // La bourse vient de gagner tant de cuivre : la salle est nettoyée à cette image.
        public event Action<int> LaBourseAGagne;
        // Une porte vient d'être passée : la run est dans la salle suivante, à la halte ou finie.
        public event Action UnePorteEstPassee;

        readonly Dictionary<string, TextAsset> fichiersDesSalles = new Dictionary<string, TextAsset>();
        PlanDeRun plan;
        bool lu;
        Run run;
        ControleDeLaSalle salleBranchee;
        ControleDuBoss bossBranche;
        Vector3 place;
        Quaternion regard;
        bool placeNotee;
        // Le dernier nombre d'échantillons joués lu pour la durée ; -1 hors d'une run.
        long dernierEchantillon = -1;

        // Le plan lu ; nul tant qu'il n'est pas lu, ou s'il est refusé.
        public PlanDeRun Plan => Preparer() ? plan : null;
        // La raison du refus du fichier de run ; nulle s'il est accepté.
        public string Refus { get; private set; }
        // La run du cœur ; nulle avant son départ et après la mort du héros.
        public Run Run => run;
        public bool Partie => run != null;
        public bool Finie => run != null && run.Etat == EtatDeRun.Finie;
        public bool EnHalte => run != null && run.Etat == EtatDeRun.ALaHalte;
        // La run a passé la porte du boss, et le boss n'est pas encore tombé.
        public bool AuBoss => run != null && run.Etat == EtatDeRun.AuBoss;
        // Le nombre de runs parties depuis le début.
        public int Departs { get; private set; }
        // Le cuivre de la bourse ; 0 hors d'une run.
        public int Cuivre => run != null ? run.Bourse.Cuivre : 0;
        // Les salles que joue toute la run ; 0 sans plan lu.
        public int NombreDeSalles => Preparer() ? plan.NombreDeSalles : 0;
        // Le rang de la salle en cours dans toute la run, à partir de 1 ; à la halte, celui de la salle qu'elle suit ; 1
        // avant le départ.
        public int NumeroDeLaSalle
        {
            get
            {
                if (run == null) return 1;
                int numero = run.Rang + 1;
                for (int s = 0; s < run.Serie; s++) numero += run.SallesTirees[s].Count;
                return numero;
            }
        }
        // Les échantillons joués depuis le départ de la run, sans ceux passés combat suspendu, jusqu'à sa fin.
        public long EchantillonsDeLaRun { get; private set; }
        // La durée de la run en secondes, lue sur l'horloge audio ; 0 sans morceau.
        public double Duree => horloge != null && horloge.Horloge != null ? EchantillonsDeLaRun / (double)horloge.Horloge.Frequence : 0;
        // La place de départ du héros, où la porte franchie le pose ; celle de la scène tant qu'elle n'est pas notée.
        public Vector3 PlaceDeDepart => placeNotee || heros == null ? place : heros.transform.position;

        void Awake() => Brancher();

        void OnDestroy() => Debrancher();

        void Update() => Actualiser();

        // Note la place de départ du héros, une seule fois, et prend la main sur le départ, le nettoyage et la sortie de
        // la salle, et sur la chute du boss, une seule fois même si on l'appelle deux fois.
        public void Brancher()
        {
            if (heros != null && !placeNotee)
            {
                place = heros.transform.position;
                regard = heros.transform.rotation;
                placeNotee = true;
            }
            Debrancher();
            if (boss != null)
            {
                bossBranche = boss;
                bossBranche.EstVaincu += VaincreLeBoss;
            }
            if (salle == null) return;
            salleBranchee = salle;
            salleBranchee.ReglagesDeLaRun = reglages;
            salleBranchee.AvantDOuvrir = Partir;
            salleBranchee.Sortir = PasserLaPorte;
            salleBranchee.EstNettoyee += Nettoyer;
        }

        void Debrancher()
        {
            if (bossBranche != null)
            {
                bossBranche.EstVaincu -= VaincreLeBoss;
                bossBranche = null;
            }
            if (salleBranchee == null) return;
            salleBranchee.EstNettoyee -= Nettoyer;
            if (salleBranchee.AvantDOuvrir == (Func<bool>)Partir) salleBranchee.AvantDOuvrir = null;
            salleBranchee = null;
        }

        // Lit le fichier de run une seule fois, avec les noms des fichiers de salle et celui du boss relié s'il se joue.
        // Faux s'il ne peut pas se jouer.
        public bool Preparer()
        {
            if (lu) return plan != null;
            lu = true;
            if (fichier == null || salle == null || heros == null || horloge == null || equipement == null)
            {
                Refuser("il manque le fichier de run, la salle, le héros, le morceau ou l'équipement", -1);
                return false;
            }
            foreach (var fichierDeSalle in salles ?? Array.Empty<TextAsset>())
            {
                if (fichierDeSalle == null) continue;
                if (fichiersDesSalles.ContainsKey(fichierDeSalle.name))
                {
                    Refuser("deux fichiers de salle se nomment « " + fichierDeSalle.name + " »", -1);
                    return false;
                }
                fichiersDesSalles.Add(fichierDeSalle.name, fichierDeSalle);
            }
            bool bossJouable = boss != null && boss.fichier != null && boss.Preparer();
            PlanDeRun lecture;
            try
            {
                // Sans boss qui se joue, le nom du boss n'est pas jugé ici : le refus qui suit dit pourquoi.
                lecture = PlanDeRun.Lire(fichier.text, fichiersDesSalles.Keys, bossJouable ? new[] { boss.fichier.name } : null);
            }
            catch (RunRefusee refus)
            {
                Refuser(refus.Message, refus.Ligne);
                return false;
            }
            if (lecture.Boss != null && !bossJouable)
            {
                Refuser("la run mène au boss « " + lecture.Boss + " », mais la scène ne relie aucun boss qui se joue"
                    + (boss != null && boss.Refus != null ? " (" + boss.Refus + ")" : ""), -1);
                return false;
            }
            plan = lecture;
            return true;
        }

        void Refuser(string raison, int ligne)
        {
            Refus = raison;
            Debug.LogError("RUN : " + name + " ne peut pas se jouer : " + raison + (ligne >= 0 ? " (ligne " + ligne + ")" : ""));
        }

        // Une image : la durée de la run avance des échantillons joués.
        public void Actualiser() => Compter();

        // Ajoute à la durée les échantillons joués depuis la dernière lecture, sauf combat suspendu ; rien hors d'une run
        // en cours. Ils se comptent sur tous les morceaux joués : au changement de morceau, la durée ne perd ni ne gagne
        // rien.
        void Compter()
        {
            if (horloge == null || !horloge.Commence) return;
            long joues = horloge.EchantillonsDeTousLesMorceaux;
            bool enCours = run != null && run.Etat != EtatDeRun.Finie && run.Etat != EtatDeRun.Morte;
            if (enCours && dernierEchantillon >= 0 && !(heros != null && heros.CombatSuspendu))
                EchantillonsDeLaRun += Math.Max(0, joues - dernierEchantillon);
            dernierEchantillon = enCours ? joues : -1;
        }

        // Le héros entre dans le cercle : la run part, sur les échantillons joués, et la salle charge sa première salle.
        // Faux si elle ne peut pas partir : la salle ne s'ouvre pas.
        bool Partir()
        {
            if (!Preparer() || equipement.Butin == null || horloge == null || !horloge.Commence) return false;
            long graine = horloge.EchantillonsDeTousLesMorceaux;
            run = new Run(plan, equipement.Butin, (ulong)graine);
            equipement.Adopter(run.Equipement);
            EchantillonsDeLaRun = 0;
            dernierEchantillon = horloge.EchantillonsDeTousLesMorceaux;
            Departs++;
            if (salle.Charger(fichiersDesSalles[run.Salle])) return true;
            run = null;
            dernierEchantillon = -1;
            return false;
        }

        // La salle est nettoyée : la run paie la bourse, tire l'objet promis et ses portes ; les portes s'ouvrent et
        // l'objet se pose, à cette image.
        void Nettoyer()
        {
            if (run == null || run.Etat != EtatDeRun.EnSalle) return;
            Compter();
            int avant = run.Bourse.Cuivre;
            run.Nettoyer();
            salle.OuvrirLesPortes(run.Portes.Count);
            if (seuil != null) seuil.Poser(run.AuSeuil);
            int gain = run.Bourse.Cuivre - avant;
            if (gain > 0) LaBourseAGagne?.Invoke(gain);
        }

        // Le héros a franchi une porte ouverte : la run la prend, et la salle devient la suivante, la halte, laisse la place
        // au boss, ou reste ouverte sur la fin.
        void PasserLaPorte()
        {
            if (run == null || (run.Etat != EtatDeRun.SurLeSeuil && run.Etat != EtatDeRun.ALaHalte)) return;
            int indice = salle.PorteFranchie;
            if (indice < 0 || indice >= run.Portes.Count) return;
            Compter();
            if (seuil != null) seuil.Retirer();
            run.Prendre(indice);
            switch (run.Etat)
            {
                case EtatDeRun.EnSalle:
                    RamenerLeHeros();
                    if (salle.Charger(fichiersDesSalles[run.Salle])) salle.Lancer();
                    break;
                case EtatDeRun.ALaHalte:
                    RamenerLeHeros();
                    if (heros != null) heros.Soigner();
                    salle.OuvrirLaHalte(run.Portes.Count);
                    break;
                case EtatDeRun.AuBoss:
                    // Le héros garde tout ; la salle remise ferme ses portes, et son cercle de départ, retiré, n'ouvre rien.
                    RamenerLeHeros();
                    salle.Remettre();
                    salle.RetirerLeCercle();
                    if (boss == null || !boss.Engager())
                        Debug.LogError("RUN : " + name + " a passé la porte du boss, mais le boss ne s'engage pas");
                    break;
                case EtatDeRun.Finie:
                    // L'écran de fin a la parole : les portes restent ouvertes, mais ne se repèrent plus au bord de l'écran.
                    if (salle.porte != null) salle.NePlusReperer(salle.porte.transform);
                    if (salle.secondePorte != null) salle.NePlusReperer(salle.secondePorte.transform);
                    break;
            }
            UnePorteEstPassee?.Invoke();
        }

        // À la halte, le geste de l'étal à cet emplacement : l'achat de l'objet à vendre, ou la reprise de l'achat qui y a été
        // fait. Le cœur décide et le récit le garde ; vrai si l'équipement et la bourse ont changé. Faux hors de la halte,
        // sans objet à vendre ni achat à reprendre, ou sans assez de cuivre : rien ne change.
        public bool EchangerALEtal(string emplacement)
        {
            if (run == null || run.Etat != EtatDeRun.ALaHalte || run.Etal == null) return false;
            return run.Etal.Achete(emplacement) ? run.Reprendre(emplacement) : run.Acheter(emplacement);
        }

        // Pose le héros à sa place de départ, sans rien changer d'autre en lui.
        void RamenerLeHeros()
        {
            Brancher();
            if (heros == null || !placeNotee) return;
            heros.Placer(place);
            heros.transform.rotation = regard;
            Physics.SyncTransforms();
        }

        // Le boss engagé par la run est tombé : la run est finie, sans rien payer, et sa durée s'arrête à cette image. Le
        // boss engagé par son cercle, sans run, ne finit rien.
        void VaincreLeBoss()
        {
            if (run == null || run.Etat != EtatDeRun.AuBoss) return;
            Compter();
            run.VaincreLeBoss();
        }

        // Le héros est tombé : la run est close, sa bourse et ce qu'il porte se vident. La suivante attend le cercle.
        public void Abandonner()
        {
            if (run == null) return;
            Compter();
            if (run.Etat == EtatDeRun.EnSalle || run.Etat == EtatDeRun.AuBoss) run.Mourir();
            run = null;
            EchantillonsDeLaRun = 0;
            dernierEchantillon = -1;
        }
    }
}
