using System;
using System.Linq;
using DungeonGO2.Battle;

namespace DungeonGO2.BattleLab
{
    /// <summary>판 하나가 끝난 모습. Outcome 이 Unfinished 나 Error 면 숫자는 멈춘 때의 값이다.</summary>
    internal sealed class GameResult
    {
        public int Seed { get; set; }
        public Outcome Outcome { get; set; }
        public EndReason Reason { get; set; }
        public int Rounds { get; set; }
        public int PlayerHp { get; set; }
        public int PlayerMaxHp { get; set; }
        public int EnemyHpLeft { get; set; }
        /// <summary>플레이 방식이 고른 플레이어 턴 수. auto 는 0 이다.</summary>
        public int Decisions { get; set; }
        public string Error { get; set; }
    }

    internal enum Outcome { Win, Lose, Unfinished, Error }

    /// <summary>시드 하나로 전투를 만들고 플레이 방식대로 끝까지 돌린다.</summary>
    internal static class GameRunner
    {
        public static GameResult Play(Func<int, BattleSimulation> create, PlayStyle style, int seed, int stepLimit)
        {
            var battle = create(seed);
            var result = new GameResult { Seed = seed };
            try
            {
                style.Begin(seed);
                battle.SetAutoBattle(!style.Manual);
                var steps = 0;
                StepResult step;
                while ((step = battle.Step()) != StepResult.Ended)
                {
                    if (++steps > stepLimit)
                    {
                        result.Outcome = Outcome.Unfinished;
                        return Fill(result, battle);
                    }

                    if (step == StepResult.WaitingForInput) Submit(battle, style.Decide(battle.State.Units[0], battle.State), result);
                }

                result.Outcome = battle.State.Result == Result.Win ? Outcome.Win : Outcome.Lose;
            }
            catch (Exception e) when (!(e is OutOfMemoryException))
            {
                result.Outcome = Outcome.Error;
                result.Error = e.GetType().Name + ": " + e.Message.ReplaceLineEndings(" ");
            }

            return Fill(result, battle);
        }

        private static void Submit(BattleSimulation battle, Decision decision, GameResult result)
        {
            result.Decisions++;
            if (decision.Auto)
            {
                // 그 턴만 자동전투로 행동하고 다시 수동으로 돌아온다.
                battle.SetAutoBattle(true);
                battle.Step();
                battle.SetAutoBattle(false);
                return;
            }

            var accepted = decision.Skill == null
                ? battle.SubmitAction(ActionType.BasicAttack)
                : battle.SubmitAction(ActionType.Skill, decision.Skill.InstanceId);
            if (!accepted) throw new InvalidOperationException("the battle did not accept the action of the play style");
        }

        private static GameResult Fill(GameResult result, BattleSimulation battle)
        {
            var state = battle.State;
            var player = state.Units[0];
            result.Reason = state.EndReason;
            result.Rounds = state.Round;
            result.PlayerHp = player.CurrentHp;
            result.PlayerMaxHp = player.MaxHp;
            result.EnemyHpLeft = state.Units.Where(unit => unit.Side == Side.Enemy && unit.IsAlive).Sum(unit => unit.CurrentHp);
            return result;
        }
    }
}
