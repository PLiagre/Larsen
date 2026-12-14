using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Un personnage de `Modeles/<nom>/` posé dans la scène ouverte, pour l'éditeur seul (le scénario de capture d'un
    // personnage livré par le Studio) : son corps, et un geste joué à un instant. Il n'entre jamais dans une scène du build.
    //   - `Fautes` dit ce qui empêche un corps de jouer ses gestes comme le jeu les joue : sans Animator, sans avatar
    //     humanoïde valide, avec un rendu dont une matière n'est pas celle du rendu à contours, ou dont une matière reste
    //     blanche sans texture (la texture que son FBX nomme n'a pas été retrouvée à l'import). Le corps posé est refusé
    //     sur la première.
    //   - Le geste montré : celui du coup de son jeu de gestes (l'attaque d'un héros, l'annonce d'un ennemi), au milieu de
    //     son coup si le calage le dit, au milieu de l'animation sinon ; à défaut de ce geste, le premier fichier de geste du
    //     dossier, au milieu.
    //   - Le dossier du héros, si son corps ne tient rien dans sa main droite, y reçoit la pièce que le jeu lui pose
    //     (`ControleDesModeles.ArmeAPoser`, `ArmeTenue`).
    public static class PersonnageEnScene
    {
        public const string PREFIXE = "Personnage livré ";
        // Le ton et sa texture dans le rendu à contours (`Rendu/AContours.shader`).
        static readonly int TON = Shader.PropertyToID("_BaseColor");
        static readonly int TEXTURE_DU_TON = Shader.PropertyToID("_BaseMap");

        public sealed class Personnage
        {
            public string nom;
            public GameObject corps;
            public string geste;
            public double instant;
            public LecteurDuModele lecteur;

            public Renderer[] Rendus => corps.GetComponentsInChildren<Renderer>(true);
            public Bounds Enveloppe
            {
                get
                {
                    var rendus = Rendus;
                    var enveloppe = rendus[0].bounds;
                    foreach (var rendu in rendus.Skip(1)) enveloppe.Encapsulate(rendu.bounds);
                    return enveloppe;
                }
            }
        }

        static readonly List<Personnage> poses = new List<Personnage>();

        // Ce qui empêche le corps `corps` de jouer ses gestes comme le jeu les joue ; vide s'il le peut.
        public static List<string> Fautes(GameObject corps)
        {
            var fautes = new List<string>();
            if (corps == null) return new List<string> { "aucun corps" };
            var animateur = corps.GetComponent<Animator>();
            if (animateur == null) fautes.Add("le corps n'a pas d'Animator");
            else if (animateur.avatar == null || !animateur.avatar.isValid || !animateur.avatar.isHuman)
                fautes.Add("le corps n'a pas d'avatar humanoïde valide : ses gestes ne se rejoueraient pas sur son squelette");
            var rendus = corps.GetComponentsInChildren<Renderer>(true);
            if (rendus.Length == 0) fautes.Add("le corps n'a aucun rendu");
            foreach (var rendu in rendus)
                foreach (var matiere in rendu.sharedMaterials)
                    if (matiere == null || matiere.shader == null || matiere.shader.name != RenduAContours.NOM_DU_SHADER)
                        fautes.Add("le rendu « " + rendu.name + " » porte « " + (matiere == null ? "aucune matière" : matiere.shader == null ? matiere.name : matiere.shader.name)
                            + " », pas le rendu à contours (" + RenduAContours.NOM_DU_SHADER + ")");
                    else if (EstBlancheSansTexture(matiere))
                        fautes.Add("la matière « " + matiere.name + " » du rendu « " + rendu.name + " » n'a ni texture ni ton : elle rend le corps blanc");
            return fautes;
        }

        // Vrai pour une matière du rendu à contours sans texture de ton et d'un ton blanc : celle que l'import bâtit quand il
        // ne retrouve pas la texture que le FBX nomme.
        public static bool EstBlancheSansTexture(Material matiere)
        {
            if (matiere.GetTexture(TEXTURE_DU_TON) != null) return false;
            var ton = matiere.GetColor(TON);
            return ton.r >= 0.999f && ton.g >= 0.999f && ton.b >= 0.999f;
        }

        // Le geste que le dossier `dossier` montre, et l'instant de son animation : voir l'en-tête.
        public static (string geste, AnimationClip clip, double instant) GesteMontre(string dossier)
        {
            string nom = Path.GetFileName(dossier.TrimEnd('/'));
            var fichiers = Directory.Exists(dossier) ? Directory.GetFiles(dossier, "*.fbx").Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal).ToList() : new List<string>();
            var jeu = MesureDuCalage.JeuPorte(nom, fichiers);
            string geste = jeu?.GestesAuRepereDuCoup.FirstOrDefault();
            if (geste == null)
            {
                string premier = fichiers.FirstOrDefault(f => f.StartsWith(nom + "@", StringComparison.Ordinal));
                if (premier == null) throw new InvalidOperationException("le dossier " + dossier + " n'a aucun fichier de geste (" + nom + "@<geste>.fbx)");
                geste = Path.GetFileNameWithoutExtension(premier).Substring(nom.Length + 1);
            }
            var clip = ControleDesModeles.AnimationDe(dossier + "/" + nom + "@" + geste + ".fbx");
            if (clip == null) throw new InvalidOperationException(nom + "@" + geste + ".fbx n'a pas d'animation");
            double instant = clip.length / 2;
            string chemin = dossier + "/" + CalageDesGestes.FICHIER_DE_CALAGE;
            if (File.Exists(chemin) && CalageDesGestes.LireLeCalage(File.ReadAllText(chemin)).gestes.TryGetValue(geste, out var calage) && calage.repere == CalageDesGestes.COUP)
                instant = calage.instant ? calage.debut : (calage.debut + calage.fin) / 2;
            return (geste, clip, instant);
        }

        // Pose le personnage `nom` (`Modeles/<nom>/`) debout à `position`, tourné de `cap` degrés autour de la verticale, dans
        // le geste qu'il montre ; une exception si son corps manque ou si `Fautes` en dit une.
        public static Personnage Poser(string nom, Vector3 position, float cap)
        {
            string dossier = ImportDesModeles.DOSSIER + "/" + nom;
            var modele = AssetDatabase.LoadAssetAtPath<GameObject>(dossier + "/" + nom + ".fbx");
            if (modele == null) throw new InvalidOperationException("le personnage « " + nom + " » n'a pas de corps à " + dossier + "/" + nom + ".fbx");
            var fautes = Fautes(modele);
            if (fautes.Count > 0) throw new InvalidOperationException("le personnage « " + nom + " » : " + string.Join(" ; ", fautes));
            var (geste, clip, instant) = GesteMontre(dossier);
            var corps = Object.Instantiate(modele, position, Quaternion.Euler(0, cap, 0));
            corps.name = PREFIXE + nom;
            // Le héros qui ne tient rien dans sa main droite y reçoit la pièce que le jeu lui pose.
            var reglages = ControleDesModeles.Reglages();
            if (reglages != null && nom == reglages.heros)
                ArmeTenue.Tenir(corps, ControleDesModeles.ArmeAPoser(modele), reglages);
            var personnage = new Personnage { nom = nom, corps = corps, geste = geste, instant = instant };
            personnage.lecteur = new LecteurDuModele(corps.GetComponent<Animator>(), clip, false);
            personnage.lecteur.Poser(instant);
            poses.Add(personnage);
            return personnage;
        }

        // Retire tous les personnages posés, et détruit leurs lecteurs.
        public static void Retirer()
        {
            foreach (var personnage in poses)
            {
                personnage.lecteur?.Dispose();
                if (personnage.corps == null) continue;
                if (Application.isPlaying) Object.Destroy(personnage.corps);
                else Object.DestroyImmediate(personnage.corps);
            }
            poses.Clear();
        }
    }
}
