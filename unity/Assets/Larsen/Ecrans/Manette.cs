using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine.InputSystem;

namespace Larsen
{
    // Un geste du joueur sur un écran : son nom, et les actions qui le font. Un geste se fait au choix par l'une de ses
    // actions ; une action de la souris (clic, molette, pointeur) double un geste qu'une autre action fait à la manette.
    public sealed class GesteDuJoueur
    {
        public readonly string nom;
        public readonly IReadOnlyList<InputAction> actions;

        public GesteDuJoueur(string nom, params InputAction[] actions)
        {
            this.nom = nom;
            this.actions = actions ?? Array.Empty<InputAction>();
        }
    }

    // Le jeu se joue à la manette seule : chaque geste de chaque écran a au moins une liaison de manette. Lu dans les
    // liaisons des actions telles qu'elles valent (une liaison remplacée compte pour son remplaçant), parties de
    // composite comprises, jamais dans une liste recopiée.
    public static class Manette
    {
        const string MANETTE = "<Gamepad>";

        // Vrai si une liaison de `action` passe par la manette.
        public static bool AUneManette(InputAction action) =>
            action != null && action.bindings.Any(l => !l.isComposite && (l.effectivePath ?? "").StartsWith(MANETTE, StringComparison.OrdinalIgnoreCase));

        // Les gestes qu'aucune action ne fait à la manette, par leur nom. Une liste sans geste ne prouve rien : c'est une
        // faute.
        public static List<string> GestesSansManette(IEnumerable<GesteDuJoueur> gestes)
        {
            var liste = gestes?.ToList() ?? new List<GesteDuJoueur>();
            if (liste.Count == 0) return new List<string> { "aucun geste : le contrôle ne prouve rien" };
            return liste.Where(g => g == null || !g.actions.Any(AUneManette)).Select(g => g != null ? g.nom : "un geste nul").ToList();
        }

        // Les actions publiques de `entrees` (ses champs `InputAction`, lus par réflexion) qu'aucun geste ne nomme : une
        // action ajoutée sans geste n'échappe pas au contrôle de la manette.
        public static List<string> ActionsHorsDesGestes(object entrees, IEnumerable<GesteDuJoueur> gestes)
        {
            var nommees = new HashSet<InputAction>(gestes.Where(g => g != null).SelectMany(g => g.actions).Where(a => a != null));
            return entrees.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(InputAction))
                .Where(f => !nommees.Contains((InputAction)f.GetValue(entrees)))
                .Select(f => f.Name)
                .ToList();
        }
    }
}
