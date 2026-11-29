using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Garde le cœur du jeu sans Unity : aucune assembly d'Unity dans son projet,
    /// aucun <c>using</c> d'Unity ni lecture de l'horloge du système dans ses sources.
    /// Le temps se lit sur l'horloge audio, que le cœur reçoit en paramètre.
    /// </summary>
    public class ProjetSansUnityTests
    {
        private const string NomDeLaSolution = "Larsen.Coeur.sln";

        private static readonly Regex UsingUnity = new Regex(
            @"^\s*(global\s+)?using\s+(static\s+)?(\w+\s*=\s*)?Unity(Engine|Editor)\b",
            RegexOptions.Compiled);

        private static readonly Regex LectureDeLHorloge = new Regex(
            @"\b(DateTimeOffset|DateTime|Stopwatch)\b|\bEnvironment\s*\.\s*TickCount(64)?\b",
            RegexOptions.Compiled);

        // Un nom désigne Unity quand un segment du nom, délimité par un séparateur
        // de chemin ou un point, est UnityEngine, UnityEditor ou Unity suivi d'un point.
        private static readonly Regex NomUnity = new Regex(
            @"(^|[/\\.])(UnityEngine|UnityEditor)($|[/\\.])|(^|[/\\])Unity\.",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>Remonte depuis le dossier des tests jusqu'au dossier qui contient la solution.</summary>
        internal static string RacineDuCoeur()
        {
            string depart = TestContext.CurrentContext.TestDirectory;
            DirectoryInfo? dossier = new DirectoryInfo(depart);
            while (dossier != null)
            {
                if (File.Exists(Path.Combine(dossier.FullName, NomDeLaSolution)))
                {
                    return dossier.FullName;
                }
                dossier = dossier.Parent;
            }
            Assert.Fail($"Le dossier du cœur est introuvable : aucun {NomDeLaSolution} en remontant depuis {depart}.");
            throw new InvalidOperationException("inatteignable");
        }

        /// <summary>Rend les références d'un .csproj qui nomment une assembly d'Unity.</summary>
        internal static List<string> ReferencesUnity(string texteDuCsproj)
        {
            XDocument document = XDocument.Parse(texteDuCsproj);
            var trouvees = new List<string>();
            foreach (XElement element in document.Descendants())
            {
                string nom = element.Name.LocalName;
                if (nom == "HintPath")
                {
                    string chemin = element.Value.Trim();
                    if (NomUnity.IsMatch(chemin))
                    {
                        trouvees.Add($"HintPath {chemin}");
                    }
                    continue;
                }
                if (nom != "Reference" && nom != "PackageReference" && nom != "ProjectReference")
                {
                    continue;
                }
                foreach (string attribut in new[] { "Include", "Update" })
                {
                    string? valeur = element.Attributes()
                        .FirstOrDefault(a => a.Name.LocalName == attribut)?.Value;
                    if (valeur != null && NomUnity.IsMatch(valeur.Trim()))
                    {
                        trouvees.Add($"{nom} {attribut}=\"{valeur}\"");
                    }
                }
            }
            return trouvees;
        }

        /// <summary>Rend, avec leur numéro, les lignes d'une source qui importent Unity ou lisent l'horloge du système.</summary>
        internal static List<string> LecturesInterdites(string source)
        {
            var fautives = new List<string>();
            string[] lignes = source.Split('\n');
            for (int i = 0; i < lignes.Length; i++)
            {
                string ligne = lignes[i].TrimEnd('\r');
                string code = SansCommentaireDeFin(ligne);
                if (UsingUnity.IsMatch(code) || LectureDeLHorloge.IsMatch(code))
                {
                    fautives.Add($"ligne {i + 1} : {ligne.Trim()}");
                }
            }
            return fautives;
        }

        private static string SansCommentaireDeFin(string ligne)
        {
            int debut = ligne.IndexOf("//", StringComparison.Ordinal);
            return debut < 0 ? ligne : ligne.Substring(0, debut);
        }

        [Test]
        public void UnCsprojQuiReferenceUnityEstDetecte()
        {
            const string parAssembly =
                "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup>" +
                "<Reference Include=\"UnityEngine\"><HintPath>C:\\Unity\\Editor\\Data\\Managed\\UnityEngine.dll</HintPath></Reference>" +
                "</ItemGroup></Project>";
            const string parPaquet =
                "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup>" +
                "<PackageReference Include=\"Unity.Mathematics\" />" +
                "</ItemGroup></Project>";
            const string propre =
                "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>" +
                "<TargetFramework>netstandard2.1</TargetFramework>" +
                "</PropertyGroup><ItemGroup>" +
                "<PackageReference Include=\"Community.Toolkit\" Version=\"1.0.0\" />" +
                "</ItemGroup></Project>";

            Assert.That(ReferencesUnity(parAssembly), Is.Not.Empty, "Reference + HintPath vers UnityEngine");
            Assert.That(ReferencesUnity(parPaquet), Is.Not.Empty, "PackageReference Unity.Mathematics");
            Assert.That(ReferencesUnity(propre), Is.Empty, "un csproj propre, « Community » compris");
        }

        [Test]
        public void UneSourceQuiLitLHorlogeDuSystemeEstDetectee()
        {
            Assert.That(LecturesInterdites("var t = DateTime.Now;"), Is.Not.Empty, "DateTime");
            Assert.That(LecturesInterdites("var c = Stopwatch.StartNew();"), Is.Not.Empty, "Stopwatch");
            Assert.That(LecturesInterdites("var n = Environment.TickCount;"), Is.Not.Empty, "Environment.TickCount");
            Assert.That(LecturesInterdites("using UnityEngine;"), Is.Not.Empty, "using UnityEngine");
            Assert.That(LecturesInterdites("using UnityEditor.Callbacks;"), Is.Not.Empty, "using UnityEditor.*");
            Assert.That(
                LecturesInterdites("namespace A\n{\n    public sealed class B { public int Temps() { return 1; } } // pas de DateTime ici\n}"),
                Is.Empty,
                "une source propre");
        }

        [Test]
        public void LeProjetDuCoeurNeReferenceAucuneAssemblyDUnity()
        {
            string csproj = Path.Combine(RacineDuCoeur(), "Larsen.Coeur", "Larsen.Coeur.csproj");
            Assert.That(File.Exists(csproj), $"Projet introuvable : {csproj}");

            List<string> references = ReferencesUnity(File.ReadAllText(csproj));

            Assert.That(references, Is.Empty, "Références à Unity trouvées : " + string.Join(" ; ", references));
        }

        [Test]
        public void LesSourcesDuCoeurNeLisentNiUnityNiLHorlogeDuSysteme()
        {
            string projet = Path.Combine(RacineDuCoeur(), "Larsen.Coeur");
            string[] sources = Directory.EnumerateFiles(projet, "*.cs", SearchOption.AllDirectories)
                .Where(f => !EstSousBinOuObj(projet, f))
                .OrderBy(f => f, StringComparer.Ordinal)
                .ToArray();

            Assert.That(sources, Is.Not.Empty, $"Aucune source .cs sous {projet} : un échantillon vide ne prouve rien.");

            var fautes = new List<string>();
            foreach (string source in sources)
            {
                string relatif = Path.GetRelativePath(projet, source);
                foreach (string faute in LecturesInterdites(File.ReadAllText(source)))
                {
                    fautes.Add($"{relatif}, {faute}");
                }
            }

            Assert.That(fautes, Is.Empty, "Lectures interdites :\n" + string.Join("\n", fautes));
        }

        private static bool EstSousBinOuObj(string projet, string fichier)
        {
            string premier = Path.GetRelativePath(projet, fichier)
                .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
            return premier == "bin" || premier == "obj";
        }
    }
}
