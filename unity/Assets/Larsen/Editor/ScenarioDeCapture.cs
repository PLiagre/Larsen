using System;
using System.Text.RegularExpressions;

namespace Larsen
{
    // Un scénario de capture : ce qu'on pose ou joue dans la scène avant une photo. Le plan fixe (la caméra de la
    // scène, sans rien toucher) ne montre ni un ennemi qu'on n'a pas posé, ni un geste qu'on n'a pas joué, ni un
    // écran qu'on n'a pas ouvert.
    //
    // Un scénario est une méthode statique d'un script d'éditeur, de la forme
    //     [ScenarioDeCapture("heros", "frappe")]
    //     static IEnumerator Jouer(Camera camera) { … yield return null; … }
    // Son groupe dit ce qu'il montre. La capture (`Capture.Photographier`, avec `-larsenScenario heros`) prend
    // d'abord le plan fixe, puis joue chaque scénario du groupe dans l'ordre de leur nom : `yield return null`
    // laisse passer une image, et quand le scénario a fini, la caméra qu'il a reçue (déplacée ou non) est
    // photographiée sous `<scène>--<nom>.png`. Exemple : `Captures/ScenarioExemple.cs`.
    // Un `yield return` d'un autre IEnumerator ne l'exécute pas (ce n'est pas une coroutine) : pour attendre
    // plusieurs images, `for (…) yield return null;`.
    // Un scénario qui charge une autre scène fait `yield return` de la caméra de cette scène : c'est elle que la
    // capture photographie désormais, pour ce scénario et les suivants du groupe.
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class ScenarioDeCaptureAttribute : Attribute
    {
        static readonly Regex NomPermis = new Regex("^[a-z0-9]+(-[a-z0-9]+)*$");

        public string Groupe { get; }
        public string Nom { get; }

        public ScenarioDeCaptureAttribute(string groupe, string nom)
        {
            Groupe = groupe;
            Nom = nom;
        }

        // null si le scénario est bien nommé, sinon ce qui ne va pas.
        public string Defaut()
        {
            if (Groupe == null || !NomPermis.IsMatch(Groupe)) return "groupe « " + Groupe + " » : minuscules, chiffres et tirets seulement";
            if (Nom == null || !NomPermis.IsMatch(Nom)) return "nom « " + Nom + " » : minuscules, chiffres et tirets seulement";
            return null;
        }
    }
}
