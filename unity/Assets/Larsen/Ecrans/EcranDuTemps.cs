using System;
using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Les deux lignes de l'écran du temps.
    public enum LigneDeLEcran { Fenetre, Calibrage }

    // L'écran de réglage du temps : la fenêtre du jugement et le calibrage du matériel, sur une toile posée par-dessus
    // le jeu et fabriquée par script, à la première demande.
    //   - Il s'ouvre et se ferme par ses entrées (`EntreesDuTemps`). Ouvert, il coupe les entrées du héros, qui
    //     s'arrête ; il ne touche ni à la musique, ni à `Time.timeScale`, ni à l'anneau : le morceau continue et
    //     l'anneau bat.
    //   - Deux lignes, qu'on change en montant ou en descendant. Sur la fenêtre, gauche la rétrécit et droite
    //     l'élargit d'un cran, dans les bornes des réglages, et chaque changement s'enregistre.
    //   - Sur le calibrage, la première validation le lance, sans tape ; chaque suivante est une tape, lue sur
    //     l'horloge audio du morceau. À la dernière tape demandée, le décalage mesuré par le cœur remplace celui du
    //     joueur et s'enregistre, sauf si les tapes sont trop dispersées : le calibrage est alors refusé, et l'écran dit de
    //     recommencer. Sans morceau qui joue, ou avant son premier échantillon, rien ne se lance.
    //   - Un calibrage interrompu (écran fermé ou rouvert, ligne changée) ne change rien : ni le décalage, ni le
    //     fichier.
    // Tous les chiffres viennent des réglages du temps de `horloge`.
    public sealed class EcranDuTemps : MonoBehaviour
    {
        public HorlogeDuMorceau horloge;
        public ControleDuHeros heros;

        readonly List<long> tapes = new List<long>();
        EntreesDuTemps entrees;
        GameObject toile;
        Text affichage;
        string texte;

        public bool Ouvert { get; private set; }
        public LigneDeLEcran Ligne { get; private set; }
        public bool CalibrageEnCours { get; private set; }
        public int TapesFaites => tapes.Count;
        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public Text Affichage => affichage;

        // Ce que l'écran affiche, recalculé à chaque changement.
        public string Texte
        {
            get
            {
                if (texte == null) Actualiser();
                return texte;
            }
        }

        EntreesDuTemps Entrees => entrees ?? (entrees = new EntreesDuTemps());

        void OnEnable() => Entrees.Activer();

        void OnDisable()
        {
            entrees?.Couper();
            Fermer();
        }

        void OnDestroy()
        {
            Fermer();
            entrees?.Dispose();
            entrees = null;
            Detruire(toile);
            toile = null;
            affichage = null;
        }

        void Update()
        {
            var image = Entrees.Lire(horloge != null && horloge.reglages != null ? horloge.reglages.seuilDuStick : 0);
            if (image.ouvrir) Basculer();
            if (!Ouvert) return;
            if (image.monter) Monter();
            if (image.descendre) Descendre();
            if (image.gauche) Gauche();
            if (image.droite) Droite();
            if (image.valider) Valider();
        }

        public void Ouvrir()
        {
            Construire();
            Annuler();
            CalibrageRefuse = false;
            Ligne = LigneDeLEcran.Fenetre;
            Ouvert = true;
            if (heros != null) heros.CouperLesEntrees(true);
            if (toile != null) toile.SetActive(true);
            Actualiser();
        }

        public void Fermer()
        {
            if (!Ouvert) return;
            Ouvert = false;
            Annuler();
            if (heros != null) heros.CouperLesEntrees(false);
            if (toile != null) toile.SetActive(false);
            Actualiser();
        }

        public void Basculer()
        {
            if (Ouvert) Fermer();
            else Ouvrir();
        }

        public void Monter() => ChangerDeLigne();

        public void Descendre() => ChangerDeLigne();

        // Deux lignes : monter ou descendre passe de l'une à l'autre.
        void ChangerDeLigne()
        {
            Annuler();
            Ligne = Ligne == LigneDeLEcran.Fenetre ? LigneDeLEcran.Calibrage : LigneDeLEcran.Fenetre;
            Actualiser();
        }

        public void Gauche() => ElargirLaFenetre(-1);

        public void Droite() => ElargirLaFenetre(1);

        void ElargirLaFenetre(int crans)
        {
            if (Ligne != LigneDeLEcran.Fenetre) return;
            var preferences = Preferences();
            if (preferences == null) return;
            preferences.ElargirLaFenetre(crans);
            Enregistrer(preferences);
            Actualiser();
        }

        // Sur le calibrage : la première pression lance, les suivantes tapent, la dernière demandée mesure.
        public void Valider()
        {
            if (Ligne != LigneDeLEcran.Calibrage) return;
            var preferences = Preferences();
            if (preferences == null || horloge == null || !horloge.Commence) return;
            int demandees = horloge.reglages.tapesDuCalibrage;
            if (demandees <= 0)
            {
                Debug.LogError("ÉCRAN DU TEMPS : le calibrage demande au moins une tape dans les réglages de " + horloge.name);
                return;
            }

            if (!CalibrageEnCours)
            {
                CalibrageEnCours = true;
                CalibrageRefuse = false;
                tapes.Clear();
                Actualiser();
                return;
            }

            tapes.Add(horloge.EchantillonsJoues);
            if (tapes.Count >= demandees)
            {
                // Des tapes trop dispersées (au hasard, ou un retard proche d'un demi-temps) ne mesurent rien : le
                // décalage reste tel quel, et l'écran demande de recommencer.
                CalibrageRefuse = Calibrage.Dispersion(horloge.Horloge, tapes) > horloge.reglages.dispersionMaxDuCalibrage;
                if (!CalibrageRefuse)
                {
                    preferences.ReglerLeDecalage((float)Calibrage.Mesurer(horloge.Horloge, tapes, demandees));
                    Enregistrer(preferences);
                }
                Annuler();
            }
            Actualiser();
        }

        // Le dernier calibrage fini a été refusé, ses tapes trop dispersées ; il se recommence par une validation.
        public bool CalibrageRefuse { get; private set; }

        // Abandonne le calibrage en cours, sans rien changer aux préférences.
        void Annuler()
        {
            CalibrageEnCours = false;
            tapes.Clear();
        }

        PreferencesDuTemps Preferences() => horloge != null ? horloge.Preferences : null;

        // Un disque qui refuse l'écriture ne coupe pas le réglage : il vaut pour la session.
        static void Enregistrer(PreferencesDuTemps preferences)
        {
            try
            {
                preferences.Enregistrer();
            }
            catch (Exception e)
            {
                Debug.LogWarning("ÉCRAN DU TEMPS : les préférences ne s'enregistrent pas : " + e.Message);
            }
        }

        // Fabrique la toile une seule fois : un fond plein écran et un texte centré par-dessus. Éteinte tant que
        // l'écran est fermé. Aucun EventSystem : l'écran lit ses propres entrées.
        public void Construire()
        {
            if (toile != null) return;
            if (horloge == null || horloge.reglages == null)
            {
                Debug.LogError("ÉCRAN DU TEMPS : aucun réglage du temps sur " + name);
                return;
            }
            var reglages = horloge.reglages;

            toile = new GameObject("Toile du temps", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            toile.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            var fond = new GameObject("Fond", typeof(Image)).GetComponent<Image>();
            fond.transform.SetParent(toile.transform, false);
            fond.color = reglages.couleurDuFondDeLEcran;
            PleinEcran(fond.rectTransform);

            affichage = new GameObject("Texte", typeof(Text)).GetComponent<Text>();
            affichage.transform.SetParent(toile.transform, false);
            PleinEcran(affichage.rectTransform);
            affichage.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            affichage.fontSize = reglages.tailleDuTexteDeLEcran;
            affichage.alignment = TextAnchor.MiddleCenter;
            affichage.color = Color.white;

            toile.SetActive(Ouvert);
            Actualiser();
        }

        static void PleinEcran(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        // Recalcule le texte de l'écran et le pose dans la toile.
        void Actualiser()
        {
            texte = Composer();
            if (affichage != null) affichage.text = texte;
        }

        // Le titre, puis une ligne par réglage ; la ligne choisie porte « > ».
        string Composer()
        {
            var preferences = Preferences();
            if (preferences == null || horloge.reglages == null) return "Le temps\nLes réglages du temps manquent";

            string fenetre = string.Format("Fenêtre : ±{0:0} ms", preferences.DemiFenetreMs);
            string calibrage = CalibrageEnCours
                ? string.Format("Calibrage : tape sur le temps ({0} / {1})", TapesFaites, horloge.reglages.tapesDuCalibrage)
                : CalibrageRefuse
                    ? string.Format("Calibrage : tapes trop dispersées, recommence (décalage {0:+0;-0;0} ms)", preferences.DecalageMs)
                    : string.Format("Calibrage : décalage {0:+0;-0;0} ms (valider pour commencer)", preferences.DecalageMs);
            return string.Join("\n", "Le temps", Marque(LigneDeLEcran.Fenetre) + fenetre, Marque(LigneDeLEcran.Calibrage) + calibrage);
        }

        string Marque(LigneDeLEcran ligne) => Ligne == ligne ? "> " : "  ";

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
