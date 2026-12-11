using System;
using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Un geste du héros : la pose qu'il atteint à son plein, et la durée de sa montée (pour le coup reçu, celle de toute la
    // bosse).
    [Serializable]
    public struct GesteDuCorps
    {
        [Tooltip("la pose du geste à son plein")]
        public PoseDuCorps pleine;
        [Tooltip("s de jeu : la montée vers le plein ; pour le coup reçu, l'aller et le retour")]
        public float duree;
    }

    // Les gestes d'un type d'ennemi, ou d'un boss, nommé comme au catalogue : la pose armée de son annonce, pleine à la
    // frappe ; le recul de son tir, s'il tire ; sa détente après la frappe ; le vacillement de l'étourdi. Ses durées se
    // comptent en temps du morceau, lus sur l'horloge audio.
    [Serializable]
    public struct GestesDUnEnnemi
    {
        [Tooltip("le nom du type au catalogue des ennemis : contact, tireur, lourd, ou celui d'un boss")]
        public string type;
        [Tooltip("la pose de l'annonce : de rien au début de l'annonce à son plein à la frappe")]
        public PoseDuCorps armee;
        [Tooltip("le recul du tir, en entier dès qu'il part ; sans objet pour un coup qui ne part pas en avance")]
        public PoseDuCorps recul;
        [Tooltip("temps : après la frappe, la pose revient au repos en ce nombre de temps")]
        public float tempsDeDetente;
        [Tooltip("la pose du vacillement de l'étourdi, à son plein ; il va de là à son opposé")]
        public PoseDuCorps vacillement;
        [Tooltip("temps : la période d'un aller et retour du vacillement")]
        public float tempsDuVacillement;
    }

    // Les chiffres des corps : ce que l'habit fait de chaque geste, et le plafond au-delà duquel il ne déborde jamais de son
    // corps. L'habit bouge, jamais le corps qui touche. Les valeurs sont à revoir manette en main. Le jeu lit l'asset rangé
    // dans `Resources` sous `NOM_RESSOURCE`.
    [CreateAssetMenu(menuName = "Larsen/Réglages des corps", fileName = "ReglagesDesCorps")]
    public sealed class ReglagesDesCorps : ScriptableObject
    {
        public const string NOM_RESSOURCE = "ReglagesDesCorps";

        [Header("Le héros")]
        [Tooltip("il se fend vers l'avant : l'attaque sans arme, ou d'une arme dont le genre n'a pas de geste")]
        public GesteDuCorps attaque;
        [Tooltip("il se fend loin : l'attaque d'une arme du genre estoc")]
        public GesteDuCorps estoc;
        [Tooltip("il s'abat : l'attaque d'une arme du genre masse ; pendant l'élan, il se dresse vers l'opposé de cette pose")]
        public GesteDuCorps masse;
        [Tooltip("il se couche dans sa course")]
        public GesteDuCorps dash;
        [Tooltip("il se ramasse derrière sa garde")]
        public GesteDuCorps parade;
        [Tooltip("il tourne")]
        public GesteDuCorps speciale;
        [Tooltip("il se dresse")]
        public GesteDuCorps ultime;
        [Tooltip("il recule, touché")]
        public GesteDuCorps coupRecu;
        [Tooltip("il s'effondre, tombé")]
        public GesteDuCorps chute;

        [Header("Les ennemis et les boss")]
        [Tooltip("les gestes de chaque type du catalogue, par son nom")]
        public GestesDUnEnnemi[] ennemis;
        [Tooltip("les gestes du boss, sous son nom au catalogue")]
        public GestesDUnEnnemi boss;
        [Tooltip("les gestes des boss des autres lieux, chacun sous son nom au catalogue")]
        public GestesDUnEnnemi[] autresBoss;
        [Tooltip("la pose de l'ennemi tombé ou à terre, à son plein, pour un coup qui le pousse droit devant lui : elle bascule vers le sens du coup")]
        public PoseDuCorps chuteDeLEnnemi;
        [Tooltip("temps : l'ennemi tombé ou à terre bascule jusqu'à son plein en ce nombre de temps")]
        public float tempsDeLaChuteDeLEnnemi;

        [Header("La borne")]
        [Tooltip("m : aucune pose ne fait sortir l'enveloppe de l'habit de son corps de plus que cela")]
        public float debordMaximal;
        [Tooltip("le nombre de dichotomies qui ramènent une pose qui déborde vers le repos")]
        public int iterationsDeLaBorne;

        // Les réglages que le jeu lit ; nuls s'ils ne sont pas rangés dans `Resources`.
        public static ReglagesDesCorps Livres() => Resources.Load<ReglagesDesCorps>(NOM_RESSOURCE);

        // Les gestes du type `type`, ou d'un boss (un des autres lieux, puis le premier) s'il porte ce nom ; faux si aucun
        // n'est réglé.
        public bool Trouver(string type, out GestesDUnEnnemi gestes)
        {
            foreach (var g in ennemis ?? Array.Empty<GestesDUnEnnemi>())
                if (!string.IsNullOrEmpty(type) && g.type == type)
                {
                    gestes = g;
                    return true;
                }
            foreach (var g in autresBoss ?? Array.Empty<GestesDUnEnnemi>())
                if (!string.IsNullOrEmpty(type) && g.type == type)
                {
                    gestes = g;
                    return true;
                }
            gestes = boss;
            return !string.IsNullOrEmpty(type) && boss.type == type;
        }

        // `pose`, ramenée sous le débord maximal pour un corps de `hauteur` et de `rayon`.
        public PoseDuCorps Borner(PoseDuCorps pose, float hauteur, float rayon) =>
            PoseDuCorps.Borner(pose, hauteur, rayon, debordMaximal, iterationsDeLaBorne);

        // Le nom du geste de la masse : son attaque se dresse pendant l'élan, puis s'abat pendant le coup.
        public const string MASSE = nameof(masse);

        // Les gestes d'arme, au nom du genre qu'ils jouent.
        IEnumerable<(string nom, GesteDuCorps geste)> GestesDArme()
        {
            yield return (nameof(estoc), estoc);
            yield return (nameof(masse), masse);
        }

        // Vrai si le genre `genre` a son geste d'arme.
        public bool AUnGeste(GenreDArme genre)
        {
            if (genre == null) return false;
            foreach (var (nom, _) in GestesDArme())
                if (nom == genre.Nom) return true;
            return false;
        }

        // Le geste de l'attaque du genre `genre` : celui qui porte son nom ; l'attaque sans arme, ou pour un genre sans geste.
        public GesteDuCorps GesteDeLAttaque(GenreDArme genre)
        {
            if (genre != null)
                foreach (var (nom, geste) in GestesDArme())
                    if (nom == genre.Nom) return geste;
            return attaque;
        }

        // Les gestes du héros, par leur nom.
        public IEnumerable<(string nom, GesteDuCorps geste)> GestesDuHeros()
        {
            yield return (nameof(attaque), attaque);
            foreach (var arme in GestesDArme()) yield return arme;
            yield return (nameof(dash), dash);
            yield return (nameof(parade), parade);
            yield return (nameof(speciale), speciale);
            yield return (nameof(ultime), ultime);
            yield return (nameof(coupRecu), coupRecu);
            yield return (nameof(chute), chute);
        }

        // Ce qui manque aux réglages ; vide s'ils sont complets. Avec un catalogue, chacun de ses types et chacun de ses boss
        // doivent avoir leurs gestes ; avec un butin, chacun de ses genres d'arme doit avoir le sien.
        public List<string> Fautes(CatalogueDesEnnemis catalogue = null, Butin butin = null)
        {
            var fautes = FautesSansCatalogue();
            if (butin != null)
                foreach (var genre in butin.Genres)
                    if (!AUnGeste(genre)) fautes.Add("le genre « " + genre.Nom + " » n'a pas de geste du héros");
            if (catalogue == null) return fautes;
            foreach (var reglages in catalogue.types ?? Array.Empty<ReglagesDeLEnnemi>())
            {
                if (reglages == null) continue;
                if (!Trouver(reglages.type, out var g)) fautes.Add("le type « " + reglages.type + " » n'a pas de gestes");
                else if (reglages.avanceDuDepart > 0 && EstLeRepos(g.recul)) fautes.Add(reglages.type + " : son tir part sans recul");
            }
            if (catalogue.boss != null && boss.type != catalogue.boss.type) fautes.Add("le boss « " + catalogue.boss.type + " » n'a pas de gestes");
            foreach (var autre in catalogue.autresBoss ?? Array.Empty<ReglagesDuBoss>())
                if (autre != null && !Trouver(autre.type, out _)) fautes.Add("le boss « " + autre.type + " » n'a pas de gestes");
            return fautes;
        }

        // Ce qui manque aux réglages eux-mêmes : la borne, les gestes du héros, ceux des ennemis et des boss, leur chute.
        List<string> FautesSansCatalogue()
        {
            var fautes = new List<string>();
            if (!(debordMaximal > 0)) fautes.Add("le débord maximal n'est pas réglé");
            if (iterationsDeLaBorne < 1) fautes.Add("la borne n'a aucune dichotomie");
            foreach (var (nom, geste) in GestesDuHeros())
            {
                if (EstLeRepos(geste.pleine)) fautes.Add("le geste « " + nom + " » du héros ne bouge pas");
                if (!(geste.duree > 0)) fautes.Add("le geste « " + nom + " » du héros n'a pas de durée");
                if (!(geste.pleine.ecrasement < 1)) fautes.Add("le geste « " + nom + " » du héros s'écrase de toute sa hauteur");
            }
            var vus = new HashSet<string>();
            var tous = new List<GestesDUnEnnemi>(ennemis ?? Array.Empty<GestesDUnEnnemi>()) { boss };
            tous.AddRange(autresBoss ?? Array.Empty<GestesDUnEnnemi>());
            foreach (var g in tous)
            {
                if (string.IsNullOrEmpty(g.type))
                {
                    fautes.Add("des gestes d'ennemi n'ont pas de type");
                    continue;
                }
                if (!vus.Add(g.type)) fautes.Add("deux gestes d'ennemi portent le type « " + g.type + " »");
                if (EstLeRepos(g.armee)) fautes.Add(g.type + " : son annonce ne bouge pas");
                if (!(g.tempsDeDetente > 0)) fautes.Add(g.type + " : sa détente n'a pas de durée");
                if (EstLeRepos(g.vacillement)) fautes.Add(g.type + " : son vacillement ne bouge pas");
                if (!(g.tempsDuVacillement > 0)) fautes.Add(g.type + " : son vacillement n'a pas de période");
                if (!(g.armee.ecrasement < 1) || !(g.recul.ecrasement < 1)) fautes.Add(g.type + " : il s'écrase de toute sa hauteur");
            }
            if (EstLeRepos(chuteDeLEnnemi)) fautes.Add("la chute d'un ennemi ne bouge pas");
            if (!(tempsDeLaChuteDeLEnnemi > 0)) fautes.Add("la chute d'un ennemi n'a pas de durée");
            if (!(chuteDeLEnnemi.ecrasement < 1)) fautes.Add("la chute d'un ennemi s'écrase de toute sa hauteur");
            // L'opposé de la masse est sa pose dressée : il ne doit pas s'écraser de toute sa hauteur non plus.
            if (!(-masse.pleine.ecrasement < 1)) fautes.Add("le geste « " + nameof(masse) + " » du héros, dressé, s'écrase de toute sa hauteur");
            return fautes;
        }

        static bool EstLeRepos(PoseDuCorps pose) => pose.Equals(PoseDuCorps.Repos);
    }
}
