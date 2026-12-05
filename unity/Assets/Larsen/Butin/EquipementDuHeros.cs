using System;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Ce que le héros porte, en scène : le butin du jeu, lu une fois de son fichier par le cœur, et l'équipement du cœur,
    // un objet au plus par emplacement.
    //   - `Echanger` pose un objet (ou rien) à son emplacement et rend ce qui s'y trouvait (ou rien) : c'est le geste du
    //     seuil, où l'ancien prend la place du nouveau au sol. Chaque échange qui change l'équipement le signale
    //     (`EstEchange`) : le morceau en fait entendre l'aperçu.
    //   - `Annoncer` signale de même un changement que la run a fait dans l'équipement adopté : un achat ou une reprise à
    //     l'étal de la halte.
    //   - `Vider` retire tout ; il le signale (`EstVide`), sans aperçu : la mort ne s'annonce pas comme un objet.
    //   - `Adopter` fait de l'équipement d'une run, du même butin, ce que le héros porte : la run tire ses objets et ses
    //     portes d'après lui, et le seuil y échange. Ce que le héros portait avant est perdu, et le signale comme `Vider`,
    //     sauf quand la run porte déjà les mêmes objets (l'objet gardé) : rien n'est alors signalé.
    //   - `PorterLesGardes` équipe les objets que l'état du joueur garde : la relance et le lancement du jeu les rendent,
    //     et l'équipement qui change se signale comme un échange, avec son aperçu.
    //   - `PlafondDesCouches` dit combien de couches l'équipement rend disponibles, borné au nombre de couches du morceau.
    //   - `UtiliserLeFichierDObjets` prend un autre fichier d'objets, quand `PeutChangerDeFichier` le permet (la run du jeu
    //     le refuse pendant une run) : il est relu, ce que le héros portait est vidé, et `LeButinAChange` le dit, pour que la
    //     run relise l'état du joueur sur ce butin et refasse porter l'objet gardé.
    // Un fichier que le cœur refuse est dit au journal (`BUTIN : …`, avec sa raison et sa ligne) : rien ne se tire, rien
    // ne s'équipe, et le plafond est celui d'un héros qui ne porte rien qu'on puisse lire, le nombre de couches du morceau.
    public sealed class EquipementDuHeros : MonoBehaviour
    {
        [Tooltip("le fichier des objets du jeu (docs/REGLES.md, « Le butin »)")]
        public TextAsset fichier;

        // L'équipement vient d'être échangé sur le seuil : un objet posé, ou rien remis à sa place.
        public event Action EstEchange;
        // L'équipement vient d'être vidé : une nouvelle tentative commence.
        public event Action EstVide;
        // Le butin vient d'être relu d'un autre fichier, et l'équipement vidé.
        public event Action LeButinAChange;

        // Dit si le fichier d'objets peut changer à cet instant : la run du jeu le refuse pendant une run. Nul : toujours.
        public Func<bool> PeutChangerDeFichier;

        Butin butin;
        Equipement equipement;
        bool lu;

        // Le butin lu ; nul tant qu'il n'est pas lu, ou s'il est refusé.
        public Butin Butin => Preparer() ? butin : null;
        // L'équipement du cœur ; nul si le butin est refusé.
        public Equipement Equipement => Preparer() ? equipement : null;
        // La raison du refus du fichier ; nulle s'il est accepté.
        public string Refus { get; private set; }

        // Lit le fichier une seule fois. Faux s'il manque ou si le cœur le refuse.
        public bool Preparer()
        {
            if (lu) return butin != null;
            lu = true;
            if (fichier == null)
            {
                Refuser("il manque le fichier des objets", -1);
                return false;
            }
            try
            {
                butin = Butin.Lire(fichier.text);
            }
            catch (ButinRefuse refus)
            {
                Refuser(refus.Message, refus.Ligne);
                return false;
            }
            equipement = new Equipement(butin);
            return true;
        }

        // Prend `autre` pour fichier des objets : il est relu par le cœur, ce que le héros portait est vidé et le signale
        // (`EstVide`), puis `LeButinAChange` le dit. Faux, et rien ne change, quand `PeutChangerDeFichier` le refuse ; faux
        // aussi quand le cœur refuse le nouveau fichier, dit au journal : rien ne se tire ni ne s'équipe plus.
        public bool UtiliserLeFichierDObjets(TextAsset autre)
        {
            if (PeutChangerDeFichier != null && !PeutChangerDeFichier()) return false;
            fichier = autre;
            lu = false;
            butin = null;
            equipement = null;
            Refus = null;
            bool pret = Preparer();
            EstVide?.Invoke();
            LeButinAChange?.Invoke();
            return pret;
        }

        void Refuser(string raison, int ligne)
        {
            Refus = raison;
            Debug.LogError("BUTIN : " + name + " ne peut pas se lire : " + raison + (ligne >= 0 ? " (ligne " + ligne + ")" : ""));
        }

        // Les couches que l'équipement rend disponibles, bornées à `couchesDuMorceau` ; sans butin lu, `couchesDuMorceau`.
        public int PlafondDesCouches(int couchesDuMorceau) => Preparer() ? equipement.PlafondDesCouches(couchesDuMorceau) : couchesDuMorceau;

        // L'objet porté à `emplacement` ; nul s'il est vide, ou sans butin lu.
        public Objet Porte(string emplacement) => Preparer() ? equipement.Porte(emplacement) : null;

        // Pose `objet` à `emplacement` (rien quand il est nul) et rend ce qui s'y trouvait (nul s'il était vide). Un objet
        // d'un autre emplacement ou d'un autre butin est refusé. L'échange se signale quand l'équipement change.
        public Objet Echanger(string emplacement, Objet objet)
        {
            if (!Preparer()) return null;
            if (objet != null && objet.Emplacement != emplacement)
                throw new ArgumentException("l'objet " + objet.Nom + " se porte à l'emplacement « " + objet.Emplacement + " », pas « " + emplacement + " »", nameof(objet));
            var ancien = equipement.Porte(emplacement);
            if (objet != null) equipement.Equiper(objet);
            else if (ancien != null) equipement.Retirer(emplacement);
            if (!ReferenceEquals(ancien, objet)) EstEchange?.Invoke();
            return ancien;
        }

        // Signale un changement que la run vient de faire dans l'équipement adopté, à l'étal d'une halte (un achat, une
        // reprise) : il se signale comme un échange du seuil, et le morceau en fait entendre l'aperçu.
        public void Annoncer() => EstEchange?.Invoke();

        // Retire tout ce que le héros porte.
        public void Vider()
        {
            if (Preparer()) equipement = new Equipement(butin);
            EstVide?.Invoke();
        }

        // Fait de `adopte`, l'équipement d'une run, ce que le héros porte. Il doit venir du butin lu : un autre est refusé.
        // Ce que le héros portait avant est perdu, et le signale comme `Vider` ; quand l'équipement adopté porte les mêmes
        // objets (la run part avec l'objet gardé que le héros portait déjà), rien n'est perdu ni signalé, et l'aperçu en
        // cours continue.
        public void Adopter(Equipement adopte)
        {
            if (adopte == null) throw new ArgumentNullException(nameof(adopte));
            if (!Preparer()) return;
            if (!ReferenceEquals(adopte.Butin, butin)) throw new ArgumentException("l'équipement adopté vient d'un autre butin", nameof(adopte));
            if (ReferenceEquals(adopte, equipement)) return;
            bool memes = MemesObjets(adopte, equipement);
            equipement = adopte;
            if (!memes) EstVide?.Invoke();
        }

        // Porte les objets que `etat` garde, chacun à son emplacement, en plus de ce que le héros porte : la relance et le
        // lancement du jeu les rendent avant le cercle. Un état d'un autre butin est refusé. L'équipement qui change se
        // signale comme un échange : le morceau fait entendre l'aperçu du nouveau plafond.
        public void PorterLesGardes(EtatDuJoueur etat)
        {
            if (etat == null) throw new ArgumentNullException(nameof(etat));
            if (!Preparer()) return;
            if (!ReferenceEquals(etat.Butin, butin)) throw new ArgumentException("l'état du joueur vient d'un autre butin", nameof(etat));
            bool change = false;
            foreach (var garde in etat.Gardes)
            {
                if (ReferenceEquals(equipement.Porte(garde.Emplacement), garde)) continue;
                equipement.Equiper(garde);
                change = true;
            }
            if (change) EstEchange?.Invoke();
        }

        // Vrai si les deux équipements portent les mêmes objets, emplacement par emplacement.
        bool MemesObjets(Equipement a, Equipement b)
        {
            foreach (string emplacement in butin.Emplacements)
                if (!ReferenceEquals(a.Porte(emplacement), b.Porte(emplacement))) return false;
            return true;
        }
    }
}
