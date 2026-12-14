using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Un modèle 3D importé par la chaîne secondaire pour un type d'ennemi du catalogue (`contact`, `tireur`, `lourd`, `boss`).
    [Serializable]
    public struct EntreeModeleEnnemi
    {
        public string type;
        public GameObject modele;
    }

    // Une banque de variations audio (WAV 48 kHz) reliée à un événement de combat ou d'interface (`impact`, `parade`, `dash`, …).
    [Serializable]
    public struct EntreeSonStudio
    {
        public string cle;
        public AudioClip[] clips;
    }

    // Un modèle 3D enregistré pour un objet, une arme ou un décor (`objet:<id>`, `arme:<id>`, `decor:<id>`).
    [Serializable]
    public struct EntreeObjetStudio
    {
        public string cle;
        public GameObject modele;
    }

    // Registre de données des assets importés automatiquement par la chaîne secondaire (Studio).
    // Vivant dans `Assets/Larsen/Studio/Resources/CatalogueDesAssetsStudio.asset`, il est mis à jour en mode
    // sans écran par `Larsen.IntegrationStudio.Integrer` et lu au lancement par `HabilleurStudio`.
    // Tant qu'un emplacement est vide, le jeu garde ses formes simples ou ses sons de synthèse sans erreur.
    [CreateAssetMenu(menuName = "Larsen/Catalogue des assets Studio", fileName = "CatalogueDesAssetsStudio")]
    public sealed class CatalogueDesAssetsStudio : ScriptableObject
    {
        public const string NOM_RESSOURCE = "CatalogueDesAssetsStudio";
        public const string CHEMIN_ASSET = "Assets/Larsen/Studio/Resources/CatalogueDesAssetsStudio.asset";

        [Header("Personnages")]
        [Tooltip("modèle 3D du héros (slot : heros)")]
        public GameObject modeleHeros;

        [Tooltip("modèles 3D des ennemis, indexés par `ReglagesDeLEnnemi.type` (slots : ennemi:contact, ennemi:tireur, ennemi:lourd, ennemi:boss)")]
        public List<EntreeModeleEnnemi> modelesEnnemis = new List<EntreeModeleEnnemi>();

        [Header("Sons (SFX 48 kHz)")]
        [Tooltip("variations audio par clé logique (slots : sfx:impact, sfx:parade, sfx:dash, sfx:geste_juste, sfx:ultime, sfx:coup_recu, sfx:ui_clic, sfx:lame, sfx:impact_lourd, sfx:coup_de_dash, sfx:ennemi_touche, sfx:ennemi_tombe)")]
        public List<EntreeSonStudio> sons = new List<EntreeSonStudio>();

        [Header("Objets, armes et décors")]
        [Tooltip("modèles 3D enregistrés pour les objets, armes et décors (slots : objet:<cle>, arme:<cle>, decor:<cle>)")]
        public List<EntreeObjetStudio> objets = new List<EntreeObjetStudio>();

        public bool EstVide
        {
            get
            {
                if (modeleHeros != null) return false;
                if (modelesEnnemis != null)
                {
                    for (int i = 0; i < modelesEnnemis.Count; i++)
                        if (modelesEnnemis[i].modele != null) return false;
                }
                if (sons != null)
                {
                    for (int i = 0; i < sons.Count; i++)
                        if (ContientUnClip(sons[i].clips)) return false;
                }
                if (objets != null)
                {
                    for (int i = 0; i < objets.Count; i++)
                        if (objets[i].modele != null) return false;
                }
                return true;
            }
        }

        public GameObject ModeleEnnemi(string type)
        {
            if (string.IsNullOrEmpty(type) || modelesEnnemis == null) return null;
            for (int i = 0; i < modelesEnnemis.Count; i++)
                if (string.Equals(modelesEnnemis[i].type, type, StringComparison.OrdinalIgnoreCase))
                    return modelesEnnemis[i].modele;
            return null;
        }

        public AudioClip[] ClipsSon(string cle)
        {
            if (string.IsNullOrEmpty(cle) || sons == null) return Array.Empty<AudioClip>();
            for (int i = 0; i < sons.Count; i++)
                if (string.Equals(sons[i].cle, cle, StringComparison.OrdinalIgnoreCase))
                    return sons[i].clips ?? Array.Empty<AudioClip>();
            return Array.Empty<AudioClip>();
        }

        public GameObject ModeleObjet(string cle)
        {
            if (string.IsNullOrEmpty(cle) || objets == null) return null;
            for (int i = 0; i < objets.Count; i++)
                if (string.Equals(objets[i].cle, cle, StringComparison.OrdinalIgnoreCase))
                    return objets[i].modele;
            return null;
        }

        // Relie les assets importés au slot logique demandé. Refuse un slot inconnu ou des assets incompatibles
        // en renseignant `erreur`.
        public bool Assigner(string slot, Object[] assets, out string erreur)
        {
            erreur = null;
            string nettoye = (slot ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(nettoye))
            {
                erreur = "slot vide";
                return false;
            }

            if (nettoye == "heros")
            {
                var modele = PremierDeType<GameObject>(assets);
                if (modele == null)
                {
                    erreur = "aucun modèle 3D (GameObject) fourni pour le slot `heros`";
                    return false;
                }
                modeleHeros = modele;
                return true;
            }

            int separateur = nettoye.IndexOf(':');
            if (separateur <= 0 || separateur == nettoye.Length - 1)
            {
                erreur = "slot inconnu `" + nettoye + "` (attendu : heros, ennemi:<type>, sfx:<cle>, objet:<cle>, arme:<cle>, decor:<cle>)";
                return false;
            }

            string prefixe = nettoye.Substring(0, separateur);
            string cle = nettoye.Substring(separateur + 1).Trim();
            if (string.IsNullOrEmpty(cle))
            {
                erreur = "clé vide dans le slot `" + nettoye + "`";
                return false;
            }

            if (prefixe == "ennemi")
            {
                var modele = PremierDeType<GameObject>(assets);
                if (modele == null)
                {
                    erreur = "aucun modèle 3D (GameObject) fourni pour le slot `" + nettoye + "`";
                    return false;
                }
                if (modelesEnnemis == null) modelesEnnemis = new List<EntreeModeleEnnemi>();
                for (int i = 0; i < modelesEnnemis.Count; i++)
                {
                    if (string.Equals(modelesEnnemis[i].type, cle, StringComparison.OrdinalIgnoreCase))
                    {
                        modelesEnnemis[i] = new EntreeModeleEnnemi { type = cle, modele = modele };
                        return true;
                    }
                }
                modelesEnnemis.Add(new EntreeModeleEnnemi { type = cle, modele = modele });
                return true;
            }

            if (prefixe == "sfx")
            {
                var clips = TousDeType<AudioClip>(assets);
                if (clips.Length == 0)
                {
                    erreur = "aucun AudioClip fourni pour le slot `" + nettoye + "`";
                    return false;
                }
                if (sons == null) sons = new List<EntreeSonStudio>();
                for (int i = 0; i < sons.Count; i++)
                {
                    if (string.Equals(sons[i].cle, cle, StringComparison.OrdinalIgnoreCase))
                    {
                        sons[i] = new EntreeSonStudio { cle = cle, clips = clips };
                        return true;
                    }
                }
                sons.Add(new EntreeSonStudio { cle = cle, clips = clips });
                return true;
            }

            if (prefixe == "objet" || prefixe == "arme" || prefixe == "decor")
            {
                var modele = PremierDeType<GameObject>(assets);
                if (modele == null)
                {
                    erreur = "aucun modèle 3D (GameObject) fourni pour le slot `" + nettoye + "`";
                    return false;
                }
                if (objets == null) objets = new List<EntreeObjetStudio>();
                for (int i = 0; i < objets.Count; i++)
                {
                    if (string.Equals(objets[i].cle, nettoye, StringComparison.OrdinalIgnoreCase))
                    {
                        objets[i] = new EntreeObjetStudio { cle = nettoye, modele = modele };
                        return true;
                    }
                }
                objets.Add(new EntreeObjetStudio { cle = nettoye, modele = modele });
                return true;
            }

            erreur = "préfixe de slot inconnu `" + prefixe + "` dans `" + nettoye + "`";
            return false;
        }

        static bool ContientUnClip(AudioClip[] clips)
        {
            if (clips == null) return false;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null) return true;
            return false;
        }

        static T PremierDeType<T>(Object[] assets) where T : Object
        {
            if (assets == null) return null;
            for (int i = 0; i < assets.Length; i++)
                if (assets[i] is T trouve) return trouve;
            return null;
        }

        static T[] TousDeType<T>(Object[] assets) where T : Object
        {
            if (assets == null) return Array.Empty<T>();
            var liste = new List<T>();
            for (int i = 0; i < assets.Length; i++)
                if (assets[i] is T trouve) liste.Add(trouve);
            return liste.ToArray();
        }
    }
}
