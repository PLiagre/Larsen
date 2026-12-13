using System;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using UnityEngine;

[assembly: Larsen.Tests.TempsDuJeuRendu]

namespace Larsen.Tests
{
    // Le temps du jeu (`Time.timeScale`) est global dans l'éditeur, d'un test à l'autre, et la fin de salle le ralentit à
    // chaque salle nettoyée par la chute d'un ennemi. Chaque test du projet part d'un temps entier et le rend entier : aucun
    // ne dépend de l'ordre où ils sont joués.
    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class TempsDuJeuRenduAttribute : Attribute, ITestAction
    {
        public ActionTargets Targets => ActionTargets.Test;

        public void BeforeTest(ITest test) => Time.timeScale = 1f;

        public void AfterTest(ITest test) => Time.timeScale = 1f;
    }
}
