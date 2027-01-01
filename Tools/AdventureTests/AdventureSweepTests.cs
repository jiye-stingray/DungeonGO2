using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Adventure;
using DungeonGO2.Tests.EditMode.Adventure;
using NUnit.Framework;

namespace DungeonGO2.AdventureTests
{
    /// <summary>시드 수천 개로 모험 전체를 도는 시험. 오래 걸려 .NET 에서만 돈다.</summary>
    public class AdventureSweepTests
    {
        [Test]
        public void RandomAdventuresEndAndRestoreAtEveryStep()
        {
            var data = AdventureFixture.Data;
            for (var seed = 1; seed <= 300; seed++)
            {
                var session = new AdventureSession(data, AdventureFixture.Start, seed);
                AdventurePilot.Play(session, AdventurePilot.RandomChoice(seed), AdventurePilot.FakeWin(), s =>
                {
                    var copy = AdventureSession.Restore(data, s.State);
                    Assert.That(AdventurePilot.Describe(copy), Is.EqualTo(AdventurePilot.Describe(s)), "seed " + seed);
                });
            }
        }
    }
}
