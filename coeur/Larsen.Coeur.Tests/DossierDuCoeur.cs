using System;
using System.IO;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>Retrouve le dossier `coeur/` depuis celui des tests, pour lire ses projets et ses données.</summary>
    internal static class DossierDuCoeur
    {
        private const string NomDeLaSolution = "Larsen.Coeur.sln";

        /// <summary>Remonte depuis le dossier des tests jusqu'au dossier qui contient la solution ; échoue s'il n'existe pas.</summary>
        internal static string Racine()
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
    }
}
