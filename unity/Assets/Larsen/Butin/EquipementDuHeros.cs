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
    //   - `Vider` retire tout et ouvre une nouvelle tentative, dont le premier tirage sera au moins rare ; il le signale
    //     (`EstVide`), sans aperçu : la mort ne s'annonce pas comme un objet.
    //   - `Tirer` tire un objet qui n'est pas porté, sur la graine qu'on lui donne (le jeu donne les échantillons joués sur
    //     l'horloge audio) ; seul le premier tirage d'une tentative a le plancher « au moins rare ».
    //   - `PlafondDesCouches` dit combien de couches l'équipement rend disponibles, borné au nombre de couches du morceau.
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

        Butin butin;
        Equipement equipement;
        bool lu;

        // Le butin lu ; nul tant qu'il n'est pas lu, ou s'il est refusé.
        public Butin Butin => Preparer() ? butin : null;
        // L'équipement du cœur ; nul si le butin est refusé.
        public Equipement Equipement => Preparer() ? equipement : null;
        // La raison du refus du fichier ; nulle s'il est accepté.
        public string Refus { get; private set; }
        // Vrai tant que la tentative n'a pas fait son premier tirage.
        public bool PremierTirage { get; private set; } = true;
        // Le nombre de tentatives ouvertes par `Vider`.
        public int Tentatives { get; private set; }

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
            if (objet != null)
            {
                equipement.Equiper(objet);
            }
            else if (ancien != null)
            {
                // Le cœur n'a pas de geste pour retirer un objet : l'équipement se refait avec tout le reste.
                var reste = equipement.Portes;
                equipement = new Equipement(butin);
                foreach (var porte in reste)
                    if (!ReferenceEquals(porte, ancien)) equipement.Equiper(porte);
            }
            if (!ReferenceEquals(ancien, objet)) EstEchange?.Invoke();
            return ancien;
        }

        // Retire tout ce que le héros porte et ouvre une nouvelle tentative.
        public void Vider()
        {
            if (Preparer()) equipement = new Equipement(butin);
            PremierTirage = true;
            Tentatives++;
            EstVide?.Invoke();
        }

        // Tire un objet qui n'est pas porté, sur `graine` ; nul quand rien ne convient, ou sans butin lu. Seul le premier
        // tirage d'une tentative est au moins rare.
        public Objet Tirer(ulong graine)
        {
            if (!Preparer()) return null;
            var tirage = new Tirage(butin, graine, PremierTirage);
            var objet = tirage.Tirer(equipement);
            PremierTirage = tirage.PremierTirage;
            return objet;
        }
    }
}
