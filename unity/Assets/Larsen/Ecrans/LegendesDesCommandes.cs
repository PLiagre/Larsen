using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine.InputSystem;

namespace Larsen
{
    // Une icône du panneau des commandes : un bouton (la liaison d'une action, dans la famille de l'appareil du joueur) ou
    // un pictogramme. Elle dit le dessin à tracer (`DessinDesIcones`), l'étiquette du dessin qui s'allume (le bouton
    // pressé), le signe qui se pose dessus (une lettre, le nom d'une touche), la forme qui s'y pose (sur une manette
    // PlayStation) et, pour un pictogramme de coup, le coup qu'il dit : il s'allume quand ce coup part.
    public readonly struct IconeDuPanneau
    {
        public readonly string action;
        public readonly string dessin;
        public readonly string allume;
        public readonly string signe;
        public readonly string forme;
        public readonly string coup;

        public IconeDuPanneau(string action, string dessin, string allume, string signe, string forme, string coup)
        {
            this.action = action;
            this.dessin = dessin;
            this.allume = allume;
            this.signe = signe;
            this.forme = forme;
            this.coup = coup;
        }

        // Un bouton : l'icône a une action.
        public bool EstUnBouton => action != null;

        public static IconeDuPanneau Pictogramme(string dessin, string coup = null) => new IconeDuPanneau(null, dessin, null, null, null, coup);
    }

    // Une rangée du panneau : un enchaînement, ses boutons puis les coups qu'ils donnent.
    public sealed class RangeeDuPanneau
    {
        public readonly string nom;
        public readonly IReadOnlyList<IconeDuPanneau> boutons;
        public readonly IReadOnlyList<IconeDuPanneau> coups;

        public RangeeDuPanneau(string nom, IReadOnlyList<IconeDuPanneau> boutons, IReadOnlyList<IconeDuPanneau> coups)
        {
            this.nom = nom;
            this.boutons = boutons;
            this.coups = coups;
        }
    }

    // Les légendes de l'arène, dérivées des liaisons réelles : jamais une ligne écrite à la main.
    //   - Les rangées du panneau (`Rangees`) : autant d'appuis d'attaque que la suite de l'arme portée a de coups, puis ses
    //     coups ; le dash puis l'attaque, puis le coup de dash ; la parade ; la spéciale ; l'ultime ; puis marcher, dasher,
    //     équiper et la pause, chacun son bouton puis son pictogramme. La rangée repliée (`RangeeRepliee`) : les coups de la
    //     suite, le coup de dash, la parade, la spéciale, l'ultime, puis le bouton de la pause. Chaque action publique
    //     d'`EntreesDuHeros` a sa rangée : une action ajoutée sans icône, une liaison sans icône, ou une icône sans dessin
    //     lève une erreur qui la nomme, jamais une case vide.
    //   - Un bouton est la première liaison de l'action dans la famille de l'appareil du joueur (`FamilleDAppareil`) : la
    //     manette (lettres sur une Xbox ou un Steam Deck, formes sur une PlayStation, noms des tranches et des gâchettes de
    //     chacune), ou le clavier et la souris (une touche et son nom dans la disposition du joueur, la souris et son bouton).
    //   - La page « Commandes et règles » de la pause montre ces mêmes rangées en icônes (`EcranDuTemps`) : aucune ligne en
    //     texte ne les double.
    //   - Une action se lit dans `bindings` : les liaisons de la manette d'un côté, celles du clavier et de la souris de
    //     l'autre. Un composite est regroupé en un nom, ses parties dans l'ordre haut, gauche, bas, droite : « ZQSD » ; quatre
    //     flèches se disent « flèches ». La carte du butin dit les touches d'une action en mots courts (`TouchesCourtes`).
    //   - Un bouton de manette se dit par sa lettre sur une manette Xbox ou un Steam Deck ; une touche de lettre, le nom que
    //     lui donne la disposition du joueur (la touche `w` est le Z d'un AZERTY), ou son propre nom sans clavier.
    //   - Une liaison sans nom en français, une action sans manette ou sans clavier lèvent une erreur qui la nomme : rien ne
    //     s'oublie en silence.
    //   - Les phrases disent ce que l'écran montre : la zone, le hors-temps, la vie, et le combo, dont chaque chiffre se
    //     lit dans les réglages des couches.
    public static class LegendesDesCommandes
    {
        public const string PHRASE_DE_LA_ZONE = "La zone qui se remplit sous l'ennemi annonce son coup : il tombe quand elle est pleine.";
        public const string PHRASE_HORS_DU_TEMPS = "Hors du temps, rien n'est perdu : le geste part quand même.";
        public const string PHRASE_DE_LA_VIE = "Vie : chaque coup reçu éteint des carrés. Au dernier, le héros tombe : un geste relance la run, la vie pleine.";
        const string PHRASE_DU_COMBO = "Combo : +1 par geste sur le temps, −{0} par coup reçu. Sans geste juste, les carrés à côté du combo s'éteignent, un par temps ; les {1} éteints, −{2} par temps.";
        const string PHRASE_DE_L_ULTIME = "Ultime : chaque geste sur le temps ajoute {0} à sa jauge. Pleine ({1}), il peut partir, et elle se vide.";

        const string PREFIXE = "LÉGENDES : ";
        const string MANETTE = "Gamepad";
        const string CLAVIER = "Keyboard";
        const string SOURIS = "Mouse";

        static readonly Dictionary<string, string> BOUTONS_DE_MANETTE = new Dictionary<string, string>
        {
            { "buttonSouth", "A" },
            { "buttonEast", "B" },
            { "buttonWest", "X" },
            { "buttonNorth", "Y" },
            { "leftShoulder", "LB" },
            { "rightShoulder", "RB" },
            { "leftTrigger", "LT" },
            { "rightTrigger", "RT" },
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
        // et ce que l'érosion retire une fois tous éteints. Le combo n'ouvre aucune couche : la phrase ne parle pas du
        // morceau, que le joueur entend monter en combattant.
        public static string PhraseDuCombo(ReglagesDesCouches couches)
        {
            if (couches == null) throw new InvalidOperationException(PREFIXE + "sans les réglages des couches, ce que compte le combo n'est pas connu");
            return string.Format(PHRASE_DU_COMBO, couches.chuteSurUnCoup, couches.tempsAvantLErosion, couches.erosionParTemps);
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

        // Les touches d'une action en mots courts, la manette puis le clavier, tirées de ses liaisons : « B | F ». Un bouton
        // de manette se dit par sa lettre ; plusieurs liaisons d'un côté se joignent par « ou ». `nomDeLaTouche` donne le nom
        // d'une touche de lettre dans la disposition du joueur ; sans lui, celle du clavier courant.
        public static string TouchesCourtes(InputAction action, Func<string, string> nomDeLaTouche = null)
        {
            if (action == null) throw new InvalidOperationException(PREFIXE + "aucune action dont dire les touches");
            var nomDeLaLettre = nomDeLaTouche ?? NomDeLaToucheDuJoueur;
            var manette = new List<string>();
            var clavier = new List<string>();
            var liaisons = action.bindings;
            for (int i = 0; i < liaisons.Count; i++)
            {
                if (liaisons[i].isPartOfComposite) continue;
                if (!liaisons[i].isComposite)
                {
                    var (peripherique, nom) = Nommer(action, liaisons[i].effectivePath, nomDeLaLettre);
                    (peripherique == MANETTE ? manette : clavier).Add(nom);
                    continue;
                }
                var parties = new List<(string place, string peripherique, string touche)>();
                for (int j = i + 1; j < liaisons.Count && liaisons[j].isPartOfComposite; j++)
                {
                    var (peripherique, touche) = Decouper(action, liaisons[j].effectivePath);
                    parties.Add((liaisons[j].name, peripherique, touche));
                }
                var groupe = Grouper(action, parties.OrderBy(p => Rang(p.place)).ToList(), nomDeLaLettre);
                (groupe.peripherique == MANETTE ? manette : clavier).Add(groupe.nom);
            }
            if (manette.Count == 0) throw new InvalidOperationException(PREFIXE + "l'action " + action.name + " n'a aucune liaison de manette");
            if (clavier.Count == 0) throw new InvalidOperationException(PREFIXE + "l'action " + action.name + " n'a aucune liaison de clavier ni de souris");
            return string.Join(" ou ", manette) + " | " + string.Join(" ou ", clavier);
        }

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

        // ------------------------------- les rangées du panneau en icônes

        // Les coups que les pictogrammes disent, et qui s'allument quand ils partent.
        public const string COUP_DE_DASH = "coup-de-dash";
        public const string PARADE = "parade";
        public const string SPECIALE = "speciale";
        public const string ULTIME = "ultime";
        // Le pictogramme posé entre les boutons d'une rangée et les coups qu'ils donnent.
        public const string PUIS = "puis";

        // Le coup de rang `rang` de la suite : « coup-1 » pour le premier.
        public static string CoupDeLaSuite(int rang) => "coup-" + (rang + 1);

        // Le pictogramme des actions qui ne sont pas des coups : ce qu'elles font.
        static readonly Dictionary<string, string> PICTOGRAMMES = new Dictionary<string, string>
        {
            { "Marche", "marcher" },
            { "Dash", "dasher" },
            { "Equiper", "equiper" },
            { "Ouvrir", "pause" },
        };

        // Un bouton de manette dessiné : le dessin, l'étiquette qui s'allume, son signe sur une manette à lettres, son signe
        // et sa forme sur une manette PlayStation.
        static readonly Dictionary<string, (string dessin, string allume, string lettre, string signe, string forme)> BOUTONS_DESSINES =
            new Dictionary<string, (string, string, string, string, string)>
            {
                { "buttonSouth", ("losange", "sud", "A", null, "forme-croix") },
                { "buttonEast", ("losange", "est", "B", null, "forme-rond") },
                { "buttonWest", ("losange", "ouest", "X", null, "forme-carre") },
                { "buttonNorth", ("losange", "nord", "Y", null, "forme-triangle") },
                { "leftShoulder", ("tranche", "presse", "LB", "L1", null) },
                { "rightShoulder", ("tranche", "presse", "RB", "R1", null) },
                { "leftTrigger", ("gachette", "presse", "LT", "L2", null) },
                { "rightTrigger", ("gachette", "presse", "RT", "R2", null) },
                { "leftStick", ("stick", "presse", "LS", "L", null) },
                { "rightStick", ("stick", "presse", "RS", "R", null) },
                { "start", ("menu", "presse", "Start", "Options", null) },
                { "select", ("menu", "presse", "Select", "Share", null) },
            };

        // Les boutons de la souris dessinés : l'étiquette de la souris qui s'allume.
        static readonly Dictionary<string, string> CLICS_DESSINES = new Dictionary<string, string>
        {
            { "leftButton", "gauche" },
            { "rightButton", "droite" },
            { "middleButton", "milieu" },
        };

        const string TOUCHE = "touche";
        const string SOURIS_DESSINEE = "souris";

        // Les rangées du panneau entier pour la famille `famille`, la suite de l'arme portée comptant `coupsDeLaSuite` coups.
        // `nomDeLaTouche` donne le nom d'une touche de lettre dans la disposition du joueur (sans lui, celle du clavier
        // courant) ; `dessinConnu`, s'il est donné, dit si un dessin existe : une icône sans dessin est une erreur.
        public static List<RangeeDuPanneau> Rangees(EntreesDuHeros heros, EntreesDuTemps temps, int coupsDeLaSuite, FamilleDAppareil famille,
            Func<string, string> nomDeLaTouche = null, Func<string, bool> dessinConnu = null)
        {
            var actions = ActionsParNom(heros, temps);
            if (coupsDeLaSuite <= 0) throw new InvalidOperationException(PREFIXE + "la suite de l'arme n'a aucun coup : la rangée de l'attaque serait vide");
            var nom = nomDeLaTouche ?? NomDeLaToucheDuJoueur;
            IconeDuPanneau B(string action) => Bouton(Trouver(actions, action), famille, nom);

            var attaques = new List<IconeDuPanneau>();
            var coups = new List<IconeDuPanneau>();
            for (int rang = 0; rang < coupsDeLaSuite; rang++)
            {
                attaques.Add(B("Attaque"));
                coups.Add(IconeDuPanneau.Pictogramme(CoupDeLaSuite(rang), CoupDeLaSuite(rang)));
            }
            var rangees = new List<RangeeDuPanneau>
            {
                new RangeeDuPanneau("suite", attaques, coups),
                new RangeeDuPanneau(COUP_DE_DASH, new[] { B("Dash"), B("Attaque") }, new[] { IconeDuPanneau.Pictogramme(COUP_DE_DASH, COUP_DE_DASH) }),
                new RangeeDuPanneau(PARADE, new[] { B("Parade") }, new[] { IconeDuPanneau.Pictogramme(PARADE, PARADE) }),
                new RangeeDuPanneau(SPECIALE, new[] { B("Speciale") }, new[] { IconeDuPanneau.Pictogramme(SPECIALE, SPECIALE) }),
                new RangeeDuPanneau(ULTIME, new[] { B("Ultime") }, new[] { IconeDuPanneau.Pictogramme(ULTIME, ULTIME) }),
            };
            foreach (string action in new[] { "Marche", "Dash", "Equiper", "Ouvrir" })
                rangees.Add(new RangeeDuPanneau(PICTOGRAMMES[action], new[] { B(action) }, new[] { IconeDuPanneau.Pictogramme(PICTOGRAMMES[action]) }));

            var montrees = new HashSet<string>(rangees.SelectMany(r => r.boutons).Select(b => b.action));
            foreach (var action in actions.Keys)
                if (!montrees.Contains(action))
                    throw new InvalidOperationException(PREFIXE + "l'action " + action + " n'a pas d'icône : elle n'aurait pas de rangée");
            Verifier(rangees.SelectMany(r => r.boutons.Concat(r.coups)), dessinConnu);
            if (dessinConnu != null && !dessinConnu(PUIS)) throw new InvalidOperationException(PREFIXE + "l'icône « " + PUIS + " » n'est pas dessinée");
            return rangees;
        }

        // La rangée du panneau replié : les coups de la suite, le coup de dash, la parade, la spéciale, l'ultime, puis le
        // bouton de la pause dans la famille `famille`.
        public static List<IconeDuPanneau> RangeeRepliee(EntreesDuHeros heros, EntreesDuTemps temps, int coupsDeLaSuite, FamilleDAppareil famille,
            Func<string, string> nomDeLaTouche = null, Func<string, bool> dessinConnu = null)
        {
            var actions = ActionsParNom(heros, temps);
            if (coupsDeLaSuite <= 0) throw new InvalidOperationException(PREFIXE + "la suite de l'arme n'a aucun coup : la rangée repliée serait vide");
            var icones = new List<IconeDuPanneau>();
            for (int rang = 0; rang < coupsDeLaSuite; rang++) icones.Add(IconeDuPanneau.Pictogramme(CoupDeLaSuite(rang), CoupDeLaSuite(rang)));
            foreach (string coup in new[] { COUP_DE_DASH, PARADE, SPECIALE, ULTIME }) icones.Add(IconeDuPanneau.Pictogramme(coup, coup));
            icones.Add(Bouton(Trouver(actions, "Ouvrir"), famille, nomDeLaTouche ?? NomDeLaToucheDuJoueur));
            Verifier(icones, dessinConnu);
            return icones;
        }

        // Les actions publiques du héros et l'ouverture de la pause, par leur nom.
        static Dictionary<string, InputAction> ActionsParNom(EntreesDuHeros heros, EntreesDuTemps temps)
        {
            if (temps == null) throw new InvalidOperationException(PREFIXE + "aucune entrée de l'écran du temps : la pause n'aurait pas de bouton");
            var actions = ActionsPubliques(heros).ToDictionary(a => a.name);
            actions[temps.Ouvrir.name] = temps.Ouvrir;
            return actions;
        }

        static InputAction Trouver(Dictionary<string, InputAction> actions, string nom)
        {
            if (!actions.TryGetValue(nom, out var action)) throw new InvalidOperationException(PREFIXE + "aucune action " + nom + " : sa rangée n'aurait pas de bouton");
            return action;
        }

        // Chaque dessin et chaque forme des icônes existe, si `dessinConnu` est donné.
        static void Verifier(IEnumerable<IconeDuPanneau> icones, Func<string, bool> dessinConnu)
        {
            if (dessinConnu == null) return;
            foreach (var icone in icones)
            {
                string quoi = icone.EstUnBouton ? "du bouton de l'action " + icone.action : "du pictogramme";
                if (!dessinConnu(icone.dessin)) throw new InvalidOperationException(PREFIXE + "l'icône « " + icone.dessin + " » " + quoi + " n'est pas dessinée");
                if (icone.forme != null && !dessinConnu(icone.forme)) throw new InvalidOperationException(PREFIXE + "la forme « " + icone.forme + " » " + quoi + " n'est pas dessinée");
            }
        }

        // Le bouton de `action` dans la famille `famille` : sa première liaison de la manette, ou du clavier et de la souris.
        // Une action sans liaison de cette famille, ou une liaison sans icône, lève une erreur.
        public static IconeDuPanneau Bouton(InputAction action, FamilleDAppareil famille, Func<string, string> nomDeLaTouche = null)
        {
            if (action == null) throw new InvalidOperationException(PREFIXE + "aucune action dont dessiner le bouton");
            var nom = nomDeLaTouche ?? NomDeLaToucheDuJoueur;
            bool manette = famille != FamilleDAppareil.Clavier;
            var liaisons = action.bindings;
            for (int i = 0; i < liaisons.Count; i++)
            {
                if (liaisons[i].isPartOfComposite) continue;
                if (liaisons[i].isComposite)
                {
                    var parties = new List<(string place, string peripherique, string touche)>();
                    for (int j = i + 1; j < liaisons.Count && liaisons[j].isPartOfComposite; j++)
                    {
                        var (p, t) = Decouper(action, liaisons[j].effectivePath);
                        parties.Add((liaisons[j].name, p, t));
                    }
                    if (parties.Count == 0 || (parties[0].peripherique == MANETTE) != manette) continue;
                    var groupe = Grouper(action, parties.OrderBy(p => Rang(p.place)).ToList(), nom);
                    if (groupe.peripherique != CLAVIER)
                        throw new InvalidOperationException(PREFIXE + "un composite de l'action " + action.name + " sur " + groupe.peripherique + " n'a pas d'icône");
                    return new IconeDuPanneau(action.name, TOUCHE, null, groupe.nom, null, null);
                }
                var (peripherique, controle) = Decouper(action, liaisons[i].effectivePath);
                if ((peripherique == MANETTE) != manette) continue;
                return IconeDe(action, peripherique, controle, famille, nom);
            }
            throw new InvalidOperationException(PREFIXE + "l'action " + action.name + " n'a aucune liaison " + (manette ? "de manette" : "de clavier ni de souris") + " : elle n'aurait pas de bouton");
        }

        static IconeDuPanneau IconeDe(InputAction action, string peripherique, string controle, FamilleDAppareil famille, Func<string, string> nomDeLaTouche)
        {
            string sansIcone = PREFIXE + "la liaison <" + peripherique + ">/" + controle + " de l'action " + action.name + " n'a pas d'icône";
            if (peripherique == MANETTE)
            {
                if (!BOUTONS_DESSINES.TryGetValue(controle, out var b)) throw new InvalidOperationException(sansIcone);
                bool formes = famille == FamilleDAppareil.PlayStation;
                string signe = formes ? b.signe : b.lettre;
                string forme = formes ? b.forme : null;
                return new IconeDuPanneau(action.name, b.dessin, b.allume, signe, forme, null);
            }
            if (peripherique == SOURIS)
            {
                if (!CLICS_DESSINES.TryGetValue(controle, out string clic)) throw new InvalidOperationException(sansIcone);
                return new IconeDuPanneau(action.name, SOURIS_DESSINEE, clic, null, null, null);
            }
            string touche = NomDuControle(peripherique, controle, nomDeLaTouche);
            if (touche == null) throw new InvalidOperationException(sansIcone);
            return new IconeDuPanneau(action.name, TOUCHE, null, touche, null, null);
        }
    }
}
