using System.IO;
using DungeonGO2.Battle;
using NUnit.Framework;

namespace DungeonGO2.Tests.EditMode.Battle
{
    public class BattleAssemblyTests
    {
        private static readonly string[] ForbiddenInSource =
        {
            "UnityEngine", "UnityEditor", "System.Random", "new Random(", "float", "double"
        };

        [Test]
        public void RulesAssembly_DoesNotReferenceEngine()
        {
            foreach (var reference in typeof(BattleRandom).Assembly.GetReferencedAssemblies())
            {
                StringAssert.DoesNotStartWith("UnityEngine", reference.Name);
                StringAssert.DoesNotStartWith("UnityEditor", reference.Name);
            }
        }

        [Test]
        public void RulesSource_HasNoForbiddenText()
        {
            var files = Directory.GetFiles(FindSourceFolder(), "*.cs", SearchOption.AllDirectories);
            Assert.IsNotEmpty(files);

            foreach (var file in files)
            {
                var source = File.ReadAllText(file);
                foreach (var forbidden in ForbiddenInSource)
                {
                    StringAssert.DoesNotContain(forbidden, source, file);
                }
            }
        }

        private static string FindSourceFolder()
        {
            for (var folder = new DirectoryInfo(Directory.GetCurrentDirectory()); folder != null; folder = folder.Parent)
            {
                var candidate = Path.Combine(folder.FullName, "Assets", "Scripts", "Battle");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }

            throw new DirectoryNotFoundException("Assets/Scripts/Battle");
        }
    }
}
