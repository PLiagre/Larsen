using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEngine.InputSystem;

namespace Larsen
{
    // Une ligne du panneau des commandes : ce que fait l'action, les boutons de la manette, les touches du clavier ou de
    // la souris, et ce que le temps lui donne (vide quand il ne lui donne rien).
    public readonly struct LigneDeCommande
    {
        public readonly string action;
        public readonly string verbe;
        public readonly string manette;
        public readonly string clavier;
        public readonly string effetDuTemps;

        public LigneDeCommande(string action, string verbe, string manette, string clavier, string effetDuTemps)
        {
            this.action = action;
            this.verbe = verbe;
            this.manette = manette;
            this.clavier = clavier;
            this.effetDuTemps = effetDuTemps;
        }

        // La ligne telle que le joueur la lit : le verbe, la manette et le clavier côte à côte, puis ce que le temps donne.
        public string Texte => verbe + " : " + manette + " | " + clavier + (string.IsNullOrEmpty(effetDuTemps) ? "" : " — " + effetDuTemps);

        // La même ligne sur autant de rangées qu'elle en demande : la première dit l'action, la seconde ce que le temps lui
        // donne. Un panneau qui réserve ces rangées sait la hauteur de la ligne sans mesurer le texte.
        public string Rangees => verbe + " : " + manette + " | " + clavier + (string.IsNullOrEmpty(effetDuTemps) ? "" : "\n" + effetDuTemps);
        public int NombreDeRangees => 1 + (string.IsNullOrEmpty(effetDuTemps) ? 0 : 1);
    }

    // Les légendes de l'arène, dérivées des liaisons réelles : jamais une ligne écrite à la main.
    //   - Une ligne par action publique d'`EntreesDuHeros` (lues par réflexion : une action ajoutée a sa ligne ou fait
    //     échouer) et une pour l'ouverture de la pause (`EntreesDuTemps.Ouvrir`).
    //   - Une action se lit dans `bindings` : les liaisons de la manette d'un côté, celles du clavier et de la souris de
    //     l'autre. Un composite est regroupé en un nom, ses parties dans l'ordre haut, gauche, bas, droite : « ZQSD » ; quatre
    //     flèches se disent « flèches ».
    //   - Un bouton de manette porte sa lettre sur une manette Xbox ou un Steam Deck et sa place ; une touche de lettre,
    //     le nom que lui donne la disposition du joueur (la touche `w` est le Z d'un AZERTY), ou son propre nom sans clavier.
    //   - Une action sans verbe, une liaison sans nom en français, une action sans manette ou sans clavier, ou un jeu sans
    //     ligne lèvent une erreur qui le nomme : rien ne s'oublie en silence.
    //   - Ce que le temps donne à une action se dit sur sa ligne ; le bonus de frapper vient des réglages du temps.
    //   - Les phrases disent ce que l'écran montre : l'anneau, la zone, le hors-temps, la vie, et le combo, dont chaque
    //     chiffre se lit dans les réglages des couches.
    public static class LegendesDesCommandes
    {
        public const string PHRASE_DE_L_ANNEAU = "L'anneau sous le héros bat sur le temps.";
        public const string PHRASE_DE_LA_ZONE = "La zone qui se remplit sous l'ennemi annonce son coup : il tombe quand elle est pleine.";
        public const string PHRASE_HORS_DU_TEMPS = "Hors du temps, rien n'est perdu : le geste part quand même.";
        public const string PHRASE_DE_LA_VIE = "Vie : chaque coup reçu éteint des carrés. Au dernier, le héros tombe : un geste relance la run, la vie pleine.";
        const string PHRASE_DU_COMBO = "Combo : +1 par geste sur le temps, −{0} par coup reçu. Sans geste juste, les carrés à côté du combo s'éteignent, un par temps ; les {1} éteints, −{2} par temps.";
        const string PHRASE_DES_COUCHES = " À {0} de combo, le morceau gagne une couche.";
        const string PHRASE_DE_L_ULTIME = "Ultime : chaque geste sur le temps ajoute {0} à sa jauge. Pleine ({1}), il peut partir, et elle se vide.";

        const string PREFIXE = "LÉGENDES : ";
        const string MANETTE = "Gamepad";
        const string CLAVIER = "Keyboard";
        const string SOURIS = "Mouse";

        static readonly Dictionary<string, string> VERBES = new Dictionary<string, string>
        {
            { "Marche", "marcher" },
            { "Attaque", "frapper" },
            { "Dash", "dasher" },
            { "Parade", "parer" },
            { "Speciale", "spéciale" },
            { "Ultime", "ultime" },
            { "Equiper", "équiper" },
            { "Ouvrir", "pause" },
        };

        // Ce que le temps donne à une action, tel que docs/REGLES.md l'écrit. Frapper dit son bonus, lu des réglages.
        static readonly Dictionary<string, Func<ReglagesDuTemps, string>> EFFETS = new Dictionary<string, Func<ReglagesDuTemps, string>>
        {
            { "Attaque", r => "sur le temps : plus fort (+" + r.bonusDeDegats.ToString("P0", POURCENT) + ")" },
            { "Parade", r => "sur le temps : le coup est renvoyé" },
            { "Dash", r => "sur le temps : le coup est traversé" },
            { "Speciale", r => "plus large ; sur le temps : plus forte (+" + r.bonusDeDegats.ToString("P0", POURCENT) + ")" },
            { "Ultime", r => "jauge pleine ; sur le temps : plus fort (+" + r.bonusDeDegats.ToString("P0", POURCENT) + ")" },
        };

        // Un pourcentage écrit « 50 % », avec son espace.
        static readonly NumberFormatInfo POURCENT = new NumberFormatInfo { PercentPositivePattern = 0 };

        static readonly Dictionary<string, string> BOUTONS_DE_MANETTE = new Dictionary<string, string>
        {
            { "buttonSouth", "A (bouton du bas)" },
            { "buttonEast", "B (bouton de droite)" },
            { "buttonWest", "X (bouton de gauche)" },
            { "buttonNorth", "Y (bouton du haut)" },
            { "leftShoulder", "LB (bouton de tranche gauche)" },
            { "rightShoulder", "RB (bouton de tranche droit)" },
            { "leftTrigger", "LT (gâchette gauche)" },
            { "rightTrigger", "RT (gâchette droite)" },
            { "leftStick", "stick gauche" },
            { "rightStick", "stick droit" },
            { "start", "Start" },
            { "select", "Select" },
        };

        static readonly Dictionary<string, string> BOUTONS_DE_SOURIS = new Dictionary<string, string>
        {
            { "leftButton", "clic gauche" },
            { "rightButton", "clic droit" },
            { "middleButton", "clic molette" },
        };

        // Les touches qui ont un nom français, quelle que soit la disposition ; les touches de lettre prennent celui de la
        // disposition du joueur.
        static readonly Dictionary<string, string> TOUCHES = new Dictionary<string, string>
        {
            { "space", "Espace" },
            { "escape", "Échap" },
            { "enter", "Entrée" },
            { "tab", "Tab" },
            { "upArrow", "flèche haut" },
            { "downArrow", "flèche bas" },
            { "leftArrow", "flèche gauche" },
            { "rightArrow", "flèche droite" },
        };

        static readonly string[] FLECHES = { "upArrow", "downArrow", "leftArrow", "rightArrow" };

        // L'ordre où les parties d'un composite se disent.
        static readonly string[] ORDRE_DES_PARTIES = { "up", "left", "down", "right" };

        // Ce que compte le combo, avec les chiffres de ses règles : ce qui le fait monter, ce qu'un coup reçu retire, les
        // carrés à côté du combo qui s'éteignent un par temps sans geste juste (les temps qui restent avant qu'il retombe),
        // ce que l'érosion retire une fois tous éteints, et les combos où le morceau gagne une couche (les seuils des couches
        // que le plafond porté ouvre, dans la limite des couches disponibles, sauf le premier, qui joue toujours). Sans couche
        // à gagner, la phrase ne parle pas du morceau.
        public static string PhraseDuCombo(ReglagesDesCouches couches, int plafond)
        {
            if (couches == null) throw new InvalidOperationException(PREFIXE + "sans les réglages des couches, ce que compte le combo n'est pas connu");
            string phrase = string.Format(PHRASE_DU_COMBO, couches.chuteSurUnCoup, couches.tempsAvantLErosion, couches.erosionParTemps);
            int ouvertes = Math.Min(plafond, couches.couchesDisponibles);
            var seuils = (couches.seuils ?? new int[0]).Take(ouvertes).Skip(1).Select(s => s.ToString(CultureInfo.InvariantCulture)).ToList();
            if (seuils.Count == 0) return phrase;
            string liste = seuils.Count == 1 ? seuils[0] : string.Join(", ", seuils.Take(seuils.Count - 1)) + " et " + seuils[seuils.Count - 1];
            return phrase + string.Format(PHRASE_DES_COUCHES, liste);
        }

        // Ce qui charge l'ultime et ce qu'il lui faut pour partir, avec les chiffres des réglages du héros.
        public static string PhraseDeLUltime(ReglagesDuHeros heros)
        {
            if (heros == null) throw new InvalidOperationException(PREFIXE + "sans les réglages du héros, la charge de l'ultime n'est pas connue");
            return string.Format(PHRASE_DE_L_ULTIME, heros.chargeParGesteJuste, heros.chargeMaximaleDeLUltime);
        }

        // Le nom que la disposition du clavier du joueur donne à une touche, nommée par sa place (`w`) : nul sans clavier.
        public static string NomDeLaToucheDuJoueur(string touche)
        {
            var clavier = Keyboard.current;
            if (clavier == null) return null;
            string nom = clavier.TryGetChildControl(touche)?.displayName;
            return string.IsNullOrEmpty(nom) ? null : nom;
        }

        // Les actions publiques de `entrees`, dans l'ordre où la classe les déclare.
        public static List<InputAction> ActionsPubliques(object entrees)
        {
            if (entrees == null) throw new InvalidOperationException(PREFIXE + "aucune entrée à lire");
            return entrees.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(champ => champ.FieldType == typeof(InputAction))
                .OrderBy(champ => champ.MetadataToken)
                .Select(champ => (InputAction)champ.GetValue(entrees))
                .ToList();
        }

        // Les lignes du héros et de la pause. `nomDeLaTouche` donne le nom d'une touche de lettre dans la disposition du
        // joueur ; sans lui, celle du clavier courant.
        public static List<LigneDeCommande> Lignes(EntreesDuHeros heros, EntreesDuTemps temps, ReglagesDuTemps reglagesDuTemps, Func<string, string> nomDeLaTouche = null)
        {
            var actions = ActionsPubliques(heros);
            if (temps == null) throw new InvalidOperationException(PREFIXE + "aucune entrée de l'écran du temps : la pause n'aurait pas de ligne");
            actions.Add(temps.Ouvrir);
            return Lignes(actions, reglagesDuTemps, nomDeLaTouche);
        }

        public static List<LigneDeCommande> Lignes(IEnumerable<InputAction> actions, ReglagesDuTemps reglagesDuTemps, Func<string, string> nomDeLaTouche = null)
        {
            if (reglagesDuTemps == null) throw new InvalidOperationException(PREFIXE + "sans les réglages du temps, le bonus d'un geste sur le temps n'est pas connu");
            var lignes = new List<LigneDeCommande>();
            foreach (var action in actions ?? Enumerable.Empty<InputAction>())
                lignes.Add(Ligne(action, reglagesDuTemps, nomDeLaTouche ?? NomDeLaToucheDuJoueur));
            if (lignes.Count == 0) throw new InvalidOperationException(PREFIXE + "aucune action : le panneau n'aurait aucune ligne");
            return lignes;
        }

        static LigneDeCommande Ligne(InputAction action, ReglagesDuTemps reglagesDuTemps, Func<string, string> nomDeLaTouche)
        {
            if (!VERBES.TryGetValue(action.name, out string verbe))
                throw new InvalidOperationException(PREFIXE + "l'action " + action.name + " n'a pas de verbe : elle n'aurait pas de ligne");

            var manette = new List<string>();
            var clavier = new List<string>();
            var liaisons = action.bindings;
            for (int i = 0; i < liaisons.Count; i++)
            {
                if (liaisons[i].isPartOfComposite) continue;
                if (!liaisons[i].isComposite)
                {
                    var (peripherique, nom) = Nommer(action, liaisons[i].effectivePath, nomDeLaTouche);
                    (peripherique == MANETTE ? manette : clavier).Add(nom);
                    continue;
                }
                var parties = new List<(string place, string peripherique, string touche)>();
                for (int j = i + 1; j < liaisons.Count && liaisons[j].isPartOfComposite; j++)
                {
                    var (peripherique, touche) = Decouper(action, liaisons[j].effectivePath);
                    parties.Add((liaisons[j].name, peripherique, touche));
                }
                var groupe = Grouper(action, parties.OrderBy(p => Rang(p.place)).ToList(), nomDeLaTouche);
                (groupe.peripherique == MANETTE ? manette : clavier).Add(groupe.nom);
            }

            if (manette.Count == 0) throw new InvalidOperationException(PREFIXE + "l'action " + action.name + " n'a aucune liaison de manette");
            if (clavier.Count == 0) throw new InvalidOperationException(PREFIXE + "l'action " + action.name + " n'a aucune liaison de clavier ni de souris");

            string effet = reglagesDuTemps != null && EFFETS.TryGetValue(action.name, out var dire) ? dire(reglagesDuTemps) : "";
            return new LigneDeCommande(action.name, verbe, string.Join(" ou ", manette), string.Join(" ou ", clavier), effet);
        }

        // Les touches d'une action en mots courts, la manette puis le clavier, tirées de ses liaisons comme sa ligne : « B | F ».
        // Un bouton de manette se dit par sa lettre, sans sa place ; plusieurs liaisons d'un côté se joignent par « ou ».
        // `nomDeLaTouche` donne le nom d'une touche de lettre dans la disposition du joueur ; sans lui, celle du clavier
        // courant.
        public static string TouchesCourtes(InputAction action, Func<string, string> nomDeLaTouche = null)
        {
            if (action == null) throw new InvalidOperationException(PREFIXE + "aucune action dont dire les touches");
            var ligne = Ligne(action, null, nomDeLaTouche ?? NomDeLaToucheDuJoueur);
            return Court(ligne.manette) + " | " + Court(ligne.clavier);
        }

        // Des noms joints par « ou », chacun sans sa place entre parenthèses : « B (bouton de droite) » devient « B ».
        static string Court(string noms) => string.Join(" ou ", noms.Split(new[] { " ou " }, StringSplitOptions.None).Select(nom =>
        {
            int place = nom.IndexOf(" (", StringComparison.Ordinal);
            return place > 0 ? nom.Substring(0, place) : nom;
        }));

        // La place d'une partie de composite dans l'ordre où on la dit ; une partie inconnue passe après les autres, dans
        // l'ordre où elle a été ajoutée.
        static int Rang(string place)
        {
            int rang = Array.IndexOf(ORDRE_DES_PARTIES, place.ToLowerInvariant());
            return rang >= 0 ? rang : ORDRE_DES_PARTIES.Length;
        }

        // « <Keyboard>/w » : le périphérique, puis ce qui le suit.
        static (string peripherique, string controle) Decouper(InputAction action, string chemin)
        {
            int fin = chemin.IndexOf('>');
            if (!chemin.StartsWith("<") || fin < 0)
                throw new InvalidOperationException(PREFIXE + "la liaison " + chemin + " de l'action " + action.name + " n'a pas de nom en français");
            string peripherique = chemin.Substring(1, fin - 1);
            if (peripherique != MANETTE && peripherique != CLAVIER && peripherique != SOURIS)
                throw new InvalidOperationException(PREFIXE + "la liaison " + chemin + " de l'action " + action.name + " n'a pas de nom en français : le périphérique " + peripherique + " est inconnu");
            int barre = chemin.IndexOf('/', fin);
            return (peripherique, barre < 0 ? "" : chemin.Substring(barre + 1));
        }

        static (string peripherique, string nom) Nommer(InputAction action, string chemin, Func<string, string> nomDeLaTouche)
        {
            var (peripherique, controle) = Decouper(action, chemin);
            string nom = NomDuControle(peripherique, controle, nomDeLaTouche);
            if (nom == null)
                throw new InvalidOperationException(PREFIXE + "la liaison " + chemin + " de l'action " + action.name + " n'a pas de nom en français");
            return (peripherique, nom);
        }

        static string NomDuControle(string peripherique, string controle, Func<string, string> nomDeLaTouche)
        {
            if (peripherique == MANETTE) return BOUTONS_DE_MANETTE.TryGetValue(controle, out string bouton) ? bouton : null;
            if (peripherique == SOURIS) return BOUTONS_DE_SOURIS.TryGetValue(controle, out string clic) ? clic : null;
            if (TOUCHES.TryGetValue(controle, out string touche)) return touche;
            if (controle.Length != 1) return null;
            string nom = nomDeLaTouche(controle);
            return string.IsNullOrEmpty(nom) ? controle.ToUpperInvariant() : nom;
        }

        // Les parties d'un composite, dites en un nom : « flèches » pour quatre flèches, sinon leurs noms mis bout à bout.
        static (string peripherique, string nom) Grouper(InputAction action, List<(string place, string peripherique, string touche)> parties, Func<string, string> nomDeLaTouche)
        {
            if (parties.Count == 0) throw new InvalidOperationException(PREFIXE + "un composite de l'action " + action.name + " n'a aucune partie");
            string peripherique = parties[0].peripherique;
            if (parties.Any(p => p.peripherique != peripherique))
                throw new InvalidOperationException(PREFIXE + "un composite de l'action " + action.name + " mêle des périphériques : il n'a pas de nom en français");
            var noms = new List<string>();
            foreach (var partie in parties)
            {
                string nom = NomDuControle(peripherique, partie.touche, nomDeLaTouche);
                if (nom == null)
                    throw new InvalidOperationException(PREFIXE + "la liaison <" + peripherique + ">/" + partie.touche + " de l'action " + action.name + " n'a pas de nom en français");
                noms.Add(nom);
            }
            if (peripherique == CLAVIER && parties.All(p => FLECHES.Contains(p.touche))) return (peripherique, "flèches");
            return (peripherique, noms.All(n => n.Length == 1) ? string.Concat(noms) : string.Join(" ", noms));
        }
    }
}
