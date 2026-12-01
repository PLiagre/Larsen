using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Garde le cœur du jeu sans Unity : aucune assembly d'Unity dans son projet,
    /// aucun <c>using</c> d'Unity, ni lecture de l'horloge du système, ni hasard sans graine dans ses sources.
    /// Le temps se lit sur l'horloge audio, que le cœur reçoit en paramètre ; le hasard sort du générateur à
    /// graine du cœur, qui donne la même suite sous dotnet et sous Unity. Le même dossier est un
    /// paquet Unity, compilé depuis ses sources : son asmdef ferme le cœur au moteur, le manifeste
    /// d'Unity le désigne, et chacun de ses fichiers a son .meta.
    /// </summary>
    public class ProjetSansUnityTests
    {
        private static readonly Regex UsingUnity = new Regex(
            @"^\s*(global\s+)?using\s+(static\s+)?(\w+\s*=\s*)?Unity(Engine|Editor)\b",
            RegexOptions.Compiled);

        private static readonly Regex LectureDeLHorloge = new Regex(
            @"\b(DateTimeOffset|DateTime|Stopwatch)\b|\bEnvironment\s*\.\s*TickCount(64)?\b",
            RegexOptions.Compiled);

        // Un hasard qui ne sort pas du générateur à graine du cœur : sa suite dépend du moteur, ou de l'instant.
        private static readonly Regex HasardSansGraine = new Regex(
            @"\b(Random|RandomNumberGenerator)\b|\bGuid\s*\.\s*NewGuid\b",
            RegexOptions.Compiled);

        // Un nom désigne Unity quand un segment du nom, délimité par un séparateur
        // de chemin ou un point, est UnityEngine, UnityEditor ou Unity suivi d'un point.
        private static readonly Regex NomUnity = new Regex(
            @"(^|[/\\.])(UnityEngine|UnityEditor)($|[/\\.])|(^|[/\\])Unity\.",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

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

        /// <summary>Rend, avec leur numéro, les lignes d'une source qui importent Unity, lisent l'horloge du système ou tirent au hasard sans graine.</summary>
        internal static List<string> LecturesInterdites(string source)
        {
            var fautives = new List<string>();
            string[] lignes = source.Split('\n');
            for (int i = 0; i < lignes.Length; i++)
            {
                string ligne = lignes[i].TrimEnd('\r');
                string code = SansCommentaireDeFin(ligne);
                if (UsingUnity.IsMatch(code) || LectureDeLHorloge.IsMatch(code) || HasardSansGraine.IsMatch(code))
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
        public void UneSourceQuiTireAuHasardSansGraineEstDetectee()
        {
            Assert.That(LecturesInterdites("var r = new Random();"), Is.Not.Empty, "new Random()");
            Assert.That(LecturesInterdites("var r = new System.Random(3);"), Is.Not.Empty, "System.Random, même à graine : sa suite dépend du moteur");
            Assert.That(LecturesInterdites("int n = Random.Shared.Next();"), Is.Not.Empty, "Random.Shared");
            Assert.That(LecturesInterdites("RandomNumberGenerator.Fill(octets);"), Is.Not.Empty, "RandomNumberGenerator");
            Assert.That(LecturesInterdites("var g = Guid.NewGuid();"), Is.Not.Empty, "Guid.NewGuid");
            Assert.That(
                LecturesInterdites("var g = new GenerateurAGraine(graine); // pas de Random ici\nlong n = g.Entier(3);"),
                Is.Empty,
                "le générateur à graine du cœur");
        }

        [Test]
        public void LeProjetDuCoeurNeReferenceAucuneAssemblyDUnity()
        {
            string csproj = Path.Combine(DossierDuCoeur.Racine(), "Larsen.Coeur", "Larsen.Coeur.csproj");
            Assert.That(File.Exists(csproj), $"Projet introuvable : {csproj}");

            List<string> references = ReferencesUnity(File.ReadAllText(csproj));

            Assert.That(references, Is.Empty, "Références à Unity trouvées : " + string.Join(" ; ", references));
        }

        [Test]
        public void LesSourcesDuCoeurNeLisentNiUnityNiLHorlogeDuSystemeNiLeHasardSansGraine()
        {
            string projet = Path.Combine(DossierDuCoeur.Racine(), "Larsen.Coeur");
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

        // Ce que dotnet fabrique : bin et obj, ou bin~ et obj~ quand le projet est aussi un paquet Unity.
        private static bool EstSousBinOuObj(string projet, string fichier)
        {
            string premier = Path.GetRelativePath(projet, fichier)
                .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0].TrimEnd('~');
            return premier == "bin" || premier == "obj";
        }

        // ------------------------------- le cœur, paquet Unity

        private const string NomDuPaquet = "com.larsen.coeur";

        /// <summary>
        /// Ce qu'une définition d'assembly d'Unity ouvre au moteur : sans <c>noEngineReferences</c> vrai,
        /// UnityEngine y est visible ; une référence, une assembly précompilée ou des références
        /// imposées y feraient entrer autre chose que le cœur.
        /// </summary>
        internal static List<string> OuverturesAuMoteur(string texteDeLAsmdef)
        {
            using JsonDocument document = JsonDocument.Parse(texteDeLAsmdef);
            JsonElement racine = document.RootElement;
            var ouvertures = new List<string>();
            if (!racine.TryGetProperty("noEngineReferences", out JsonElement sansMoteur) || sansMoteur.ValueKind != JsonValueKind.True)
            {
                ouvertures.Add("noEngineReferences n'est pas vrai : UnityEngine est visible");
            }
            foreach (string liste in new[] { "references", "precompiledReferences" })
            {
                if (racine.TryGetProperty(liste, out JsonElement valeurs) && valeurs.ValueKind == JsonValueKind.Array && valeurs.GetArrayLength() > 0)
                {
                    ouvertures.Add($"{liste} n'est pas vide : {valeurs.GetRawText()}");
                }
            }
            if (racine.TryGetProperty("overrideReferences", out JsonElement imposees) && imposees.ValueKind == JsonValueKind.True)
            {
                ouvertures.Add("overrideReferences est vrai");
            }
            return ouvertures;
        }

        /// <summary>
        /// Les fichiers du paquet sans leur .meta, et les .meta sans leur fichier. Unity ignore les noms qui
        /// commencent par un point ou finissent par « ~ ».
        /// </summary>
        internal static List<string> MetasEnFaute(IEnumerable<string> nomsDuDossier)
        {
            var noms = new HashSet<string>(nomsDuDossier.Where(n => !n.StartsWith(".") && !n.EndsWith("~")), StringComparer.Ordinal);
            var fautes = new List<string>();
            foreach (string nom in noms.OrderBy(n => n, StringComparer.Ordinal))
            {
                if (nom.EndsWith(".meta", StringComparison.Ordinal))
                {
                    if (!noms.Contains(nom.Substring(0, nom.Length - ".meta".Length)))
                    {
                        fautes.Add($"{nom} n'a pas de fichier");
                    }
                }
                else if (!noms.Contains(nom + ".meta"))
                {
                    fautes.Add($"{nom} n'a pas de .meta");
                }
            }
            return fautes;
        }

        [Test]
        public void UneAsmdefOuverteAuMoteurEstDetectee()
        {
            Assert.That(OuverturesAuMoteur("{\"name\":\"A\",\"noEngineReferences\":true,\"references\":[]}"), Is.Empty, "une asmdef fermée");
            Assert.That(OuverturesAuMoteur("{\"name\":\"A\"}"), Has.Count.EqualTo(1), "sans noEngineReferences");
            Assert.That(OuverturesAuMoteur("{\"name\":\"A\",\"noEngineReferences\":false}"), Has.Count.EqualTo(1), "noEngineReferences faux");
            Assert.That(OuverturesAuMoteur("{\"name\":\"A\",\"noEngineReferences\":true,\"references\":[\"Unity.Mathematics\"]}"), Has.Count.EqualTo(1), "une référence");
            Assert.That(OuverturesAuMoteur("{\"name\":\"A\",\"noEngineReferences\":true,\"overrideReferences\":true,\"precompiledReferences\":[\"x.dll\"]}"),
                Has.Count.EqualTo(2), "des références imposées et précompilées");
        }

        [Test]
        public void UnFichierSansMetaOuUnMetaSansFichierEstDetecte()
        {
            Assert.That(MetasEnFaute(new[] { "A.cs", "A.cs.meta", "bin~", "obj~", ".vs" }), Is.Empty);
            Assert.That(MetasEnFaute(new[] { "A.cs", "A.cs.meta", "B.cs" }), Is.EqualTo(new[] { "B.cs n'a pas de .meta" }));
            Assert.That(MetasEnFaute(new[] { "A.cs", "A.cs.meta", "C.cs.meta" }), Is.EqualTo(new[] { "C.cs.meta n'a pas de fichier" }));
        }

        [Test]
        public void LAsmdefDuPaquetFermeLeCoeurAuMoteur()
        {
            string asmdef = Path.Combine(DossierDuCoeur.Racine(), "Larsen.Coeur", "Larsen.Coeur.asmdef");
            Assert.That(File.Exists(asmdef), $"Définition d'assembly introuvable : {asmdef}");

            using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(asmdef)))
            {
                Assert.That(document.RootElement.GetProperty("name").GetString(), Is.EqualTo("Larsen.Coeur"),
                    "l'assembly d'Unity porte le nom de celle de dotnet");
            }
            List<string> ouvertures = OuverturesAuMoteur(File.ReadAllText(asmdef));
            Assert.That(ouvertures, Is.Empty, string.Join(" ; ", ouvertures));
        }

        [Test]
        public void LeProjetUnityLitLePaquetDuCoeur()
        {
            string paquet = Path.Combine(DossierDuCoeur.Racine(), "Larsen.Coeur");
            using (JsonDocument description = JsonDocument.Parse(File.ReadAllText(Path.Combine(paquet, "package.json"))))
            {
                Assert.That(description.RootElement.GetProperty("name").GetString(), Is.EqualTo(NomDuPaquet));
            }

            string dossierDesPaquets = Path.Combine(DossierDuCoeur.Racine(), "..", "unity", "Packages");
            using JsonDocument manifeste = JsonDocument.Parse(File.ReadAllText(Path.Combine(dossierDesPaquets, "manifest.json")));
            Assert.That(manifeste.RootElement.GetProperty("dependencies").TryGetProperty(NomDuPaquet, out JsonElement source),
                $"unity/Packages/manifest.json ne lit pas {NomDuPaquet}");
            string? valeur = source.GetString();
            Assert.That(valeur, Does.StartWith("file:"), "le cœur est un paquet local : Unity lit ses sources telles quelles");
            string dossier = Path.GetFullPath(Path.Combine(dossierDesPaquets, valeur!.Substring("file:".Length)));
            Assert.That(dossier, Is.EqualTo(Path.GetFullPath(paquet)), "le manifeste désigne un autre dossier que le cœur");
        }

        [Test]
        public void ChaqueFichierDuPaquetASonMeta()
        {
            // Unity écrirait un .meta manquant au premier passage du PC, avec un guid au hasard : un fichier
            // ajouté au cœur sans le sien est une faute ici, qui se voit sans Unity. Un .meta s'écrit à la
            // main : « fileFormatVersion: 2 », puis « guid: » et 32 chiffres hexadécimaux neufs.
            string paquet = Path.Combine(DossierDuCoeur.Racine(), "Larsen.Coeur");
            string[] noms = Directory.EnumerateFileSystemEntries(paquet).Select(Path.GetFileName).Select(n => n!).ToArray();
            Assert.That(noms.Count(n => n.EndsWith(".cs", StringComparison.Ordinal)), Is.GreaterThan(0), "aucune source : le contrôle ne prouve rien");

            List<string> fautes = MetasEnFaute(noms);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

            var guids = new Dictionary<string, string>();
            foreach (string meta in noms.Where(n => n.EndsWith(".meta", StringComparison.Ordinal)))
            {
                Match guid = Regex.Match(File.ReadAllText(Path.Combine(paquet, meta)), @"^guid: ([0-9a-f]{32})\s*$", RegexOptions.Multiline);
                Assert.That(guid.Success, $"{meta} n'a pas de guid");
                Assert.That(guids.TryAdd(guid.Groups[1].Value, meta), $"{meta} a le guid de {guids.GetValueOrDefault(guid.Groups[1].Value)}");
            }
        }
    }
}
