using System;
using System.Linq;
using System.Reflection;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Larsen.Tests
{
    // Les données du butin que le jeu livre : le fichier d'objets, lu par le cœur, porte les neuf objets sans effet, un
    // de chaque rareté par emplacement, et l'asset des réglages n'a aucun champ laissé à 0, un élément par rareté dans
    // ses tableaux.
    public class ButinSurLeSeuilTests
    {
        public const string CHEMIN_DES_REGLAGES = "Assets/Larsen/Butin/ReglagesDuButin.asset";
        public const string CHEMIN_DES_OBJETS = "Assets/Larsen/Butin/ObjetsDuJeu.txt";

        static Butin LireLeFichierDuJeu()
        {
            var texte = AssetDatabase.LoadAssetAtPath<TextAsset>(CHEMIN_DES_OBJETS);
            Assert.That(texte, Is.Not.Null, "le fichier d'objets du jeu n'est pas à " + CHEMIN_DES_OBJETS);
            Butin butin = null;
            Assert.DoesNotThrow(() => butin = Butin.Lire(texte.text), "le cœur refuse le fichier d'objets du jeu");
            return butin;
        }

        [Test]
        public void LeFichierDuJeuPorteNeufObjetsSansEffet()
        {
            Butin butin = LireLeFichierDuJeu();
            var raretes = Enum.GetValues(typeof(Rarete)).Cast<Rarete>().ToList();

            Assert.That(butin.Emplacements, Has.Count.EqualTo(3), "le fichier du jeu n'a pas trois emplacements : " + string.Join(", ", butin.Emplacements));
            Assert.That(butin.Objets, Has.Count.EqualTo(butin.Emplacements.Count * raretes.Count),
                "il faut un objet de chaque rareté par emplacement : " + string.Join(", ", butin.Objets.Select(o => o.Nom)));
            Assert.That(butin.Objets, Has.Count.EqualTo(9), "le fichier du jeu n'a pas neuf objets");
            Assert.That(butin.CouchesSansObjet, Is.EqualTo(2), "le fichier du jeu ne donne pas deux couches sans objet");

            foreach (Rarete rarete in raretes)
            {
                var deCetteRarete = butin.Objets.Where(o => o.Rarete == rarete).ToList();
                Assert.That(deCetteRarete, Has.Count.EqualTo(butin.Emplacements.Count),
                    "le fichier du jeu n'a pas un objet « " + Butin.Nom(rarete) + " » par emplacement : " + string.Join(", ", deCetteRarete.Select(o => o.Nom)));
            }
            foreach (string emplacement in butin.Emplacements)
            {
                foreach (Rarete rarete in raretes)
                {
                    int combien = butin.Objets.Count(o => o.Emplacement == emplacement && o.Rarete == rarete);
                    Assert.That(combien, Is.EqualTo(1), "l'emplacement « " + emplacement + " » n'a pas exactement un objet « " + Butin.Nom(rarete) + " »");
                }
            }
            foreach (Objet objet in butin.Objets)
            {
                Assert.That(objet.Couches, Is.EqualTo((int)objet.Rarete),
                    "« " + objet.Nom + " » (" + Butin.Nom(objet.Rarete) + ") ne rend pas " + (int)objet.Rarete + " couche(s)");
                Assert.That(objet.Effet, Is.Null, "« " + objet.Nom + " » porte un effet : le fichier du jeu n'en a aucun");
            }
        }

        [Test]
        public void LAssetDuButinEstEntierementRegle()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(CHEMIN_DES_REGLAGES);
            Assert.That(asset, Is.Not.Null, "les réglages du butin ne sont pas à " + CHEMIN_DES_REGLAGES);
            var champs = typeof(ReglagesDuButin).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int)).ToList();
            Assert.That(champs, Is.Not.Empty, "aucun champ lu : le contrôle ne prouve rien");
            var nonRegles = champs.Where(f => !(Convert.ToDouble(f.GetValue(asset)) > 0)).Select(f => f.Name).ToList();
            Assert.That(nonRegles, Is.Empty, "champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));

            int raretes = Enum.GetValues(typeof(Rarete)).Length;
            Assert.That(asset.couleursDesRaretes, Has.Length.EqualTo(raretes), "une couleur par rareté");
            Assert.That(asset.frequencesDesRaretes, Has.Length.EqualTo(raretes), "une fréquence par rareté");
            Assert.That(asset.frequencesDesRaretes, Is.All.GreaterThan(0f), "une rareté n'a pas de note");
            Assert.That(asset.couleursDesRaretes.Select(c => c.a), Is.All.GreaterThan(0f), "la couleur d'une rareté est transparente");

            Assert.That(asset.couleurDuFondDeLaCarte.a, Is.GreaterThan(0f), "le fond de la carte est transparent");
            Assert.That(asset.couleurDuTexteDeLaCarte.a, Is.GreaterThan(0f), "le texte de la carte est transparent");
            Assert.That(asset.couleurDUneCaseVide.a, Is.GreaterThan(0f), "une case vide est transparente");
        }
    }
}
