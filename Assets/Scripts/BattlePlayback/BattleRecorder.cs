using System;
using System.Linq;

namespace DungeonGO2.Battle.Playback
{
    /// <summary>전투 한 판을 끝까지 돌려 재생할 것을 만든다.</summary>
    public static class BattleRecorder
    {
        /// <summary>
        /// 전투를 만들고 첫 진행 전에 유닛을 찍어 둔 뒤 끝까지 돌린다. 플레이어의 입력을 기다리면 자동전투를 켠다.
        /// </summary>
        public static PlaybackScript Record(BattleSetup setup, IBattleRules rules)
        {
            if (setup == null) throw new ArgumentNullException(nameof(setup));

            var battle = new BattleSimulation(setup, rules);
            var start = battle.State.Units.Select(UnitSnapshot.Of).ToArray();

            StepResult result;
            while ((result = battle.Step()) != StepResult.Ended)
            {
                if (result == StepResult.WaitingForInput) battle.SetAutoBattle(true);
            }

            return PlaybackScript.Build(start, battle.State, setup.Config?.SpeedOptions);
        }
    }
}
