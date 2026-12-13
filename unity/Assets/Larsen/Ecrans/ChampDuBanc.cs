using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Larsen
{
    // Un champ décimal d'une donnée, trouvé par son chemin : `champ`, `champ.sous` ou `champ[i].sous`, chaque pas un champ
    // public de la donnée ou de la structure où mène le pas d'avant, un indice dans un tableau. Il se lit et s'écrit dans
    // la donnée même : une structure copiée en chemin (un coup de la suite, une ligne d'impact) est réécrite dans son
    // tableau ou dans son champ, jusqu'à la donnée. Un chemin qui ne mène pas à un nombre décimal (un champ absent, un
    // indice hors du tableau, un entier) n'est pas résolu : `Resoudre` rend nul et dit pourquoi.
    public sealed class ChampDuBanc
    {
        // Les groupes nommés d'un pas : le nom du champ, puis l'indice dans le tableau, s'il y en a un.
        const string CHAMP = "champ";
        const string INDICE = "indice";
        static readonly Regex UN_PAS = new Regex(@"^(?<champ>[A-Za-z_][A-Za-z0-9_]*)(?:\[(?<indice>\d+)\])?$");

        // Un pas du chemin : le champ, puis l'indice dans le tableau qu'il porte ; -1 sans indice.
        readonly struct Pas
        {
            public readonly FieldInfo champ;
            public readonly int indice;

            public Pas(FieldInfo champ, int indice)
            {
                this.champ = champ;
                this.indice = indice;
            }
        }

        readonly Pas[] pas;

        public ScriptableObject Asset { get; }
        public string Chemin { get; }

        ChampDuBanc(ScriptableObject asset, string chemin, Pas[] pas)
        {
            Asset = asset;
            Chemin = chemin;
            this.pas = pas;
        }

        // Le champ `chemin` de `asset` ; nul s'il ne mène pas à un nombre décimal, avec la raison dans `faute`.
        public static ChampDuBanc Resoudre(ScriptableObject asset, string chemin, out string faute)
        {
            faute = null;
            if (asset == null)
            {
                faute = "aucune donnée pour « " + chemin + " »";
                return null;
            }
            if (string.IsNullOrEmpty(chemin))
            {
                faute = "aucun champ nommé dans " + asset.name;
                return null;
            }
            var suite = new List<Pas>();
            Type type = asset.GetType();
            object courant = asset;
            foreach (var morceau in chemin.Split('.'))
            {
                var lu = UN_PAS.Match(morceau);
                if (!lu.Success)
                {
                    faute = "le chemin « " + chemin + " » de " + asset.name + " est mal formé à « " + morceau + " »";
                    return null;
                }
                var champ = type.GetField(lu.Groups[CHAMP].Value, BindingFlags.Instance | BindingFlags.Public);
                if (champ == null)
                {
                    faute = asset.name + " n'a pas de champ « " + chemin + " » : « " + lu.Groups[CHAMP].Value + " » n'existe pas";
                    return null;
                }
                type = champ.FieldType;
                courant = courant != null ? champ.GetValue(courant) : null;
                int indice = -1;
                if (lu.Groups[INDICE].Success)
                {
                    indice = int.Parse(lu.Groups[INDICE].Value);
                    var tableau = courant as Array;
                    if (!type.IsArray || tableau == null || indice >= tableau.Length)
                    {
                        faute = asset.name + " n'a pas de case " + indice + " à « " + lu.Groups[CHAMP].Value + " » (chemin « " + chemin + " »)";
                        return null;
                    }
                    type = type.GetElementType();
                    courant = tableau.GetValue(indice);
                }
                suite.Add(new Pas(champ, indice));
            }
            if (type != typeof(float))
            {
                faute = "« " + chemin + " » de " + asset.name + " n'est pas un nombre décimal : " + type.Name;
                return null;
            }
            return new ChampDuBanc(asset, chemin, suite.ToArray());
        }

        // Le chiffre que la donnée porte maintenant.
        public float Lire()
        {
            object courant = Asset;
            foreach (var p in pas)
            {
                courant = p.champ.GetValue(courant);
                if (p.indice >= 0) courant = ((Array)courant).GetValue(p.indice);
            }
            return (float)courant;
        }

        // Pose `valeur` dans la donnée.
        public void Ecrire(float valeur) => Poser(Asset, 0, valeur);

        // Pose `valeur` au bout du chemin à partir du pas `k`, dans `conteneur` (la donnée, ou une structure en boîte), et
        // rend le conteneur : une structure lue d'un champ est une copie, que le pas d'avant réécrit à sa place.
        object Poser(object conteneur, int k, float valeur)
        {
            var p = pas[k];
            bool dernier = k == pas.Length - 1;
            if (p.indice < 0)
            {
                p.champ.SetValue(conteneur, dernier ? valeur : Poser(p.champ.GetValue(conteneur), k + 1, valeur));
                return conteneur;
            }
            var tableau = (Array)p.champ.GetValue(conteneur);
            tableau.SetValue(dernier ? valeur : Poser(tableau.GetValue(p.indice), k + 1, valeur), p.indice);
            return conteneur;
        }
    }
}
