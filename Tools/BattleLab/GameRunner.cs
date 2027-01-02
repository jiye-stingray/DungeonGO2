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
        public bool Finished => Outcome == Outcome.Win || Outcome == Outcome.Lose;
        public EndReason Reason { get; set; }
        public int Rounds { get; set; }
        public int PlayerHp { get; set; }
        public int PlayerMaxHp { get; set; }
        /// <summary>살아 있는 적의 HP 합. 적마다 32비트 끝까지 갈 수 있어 64비트로 더한다.</summary>
        public long EnemyHpLeft { get; set; }
        /// <summary>플레이 방식이 고른 플레이어 턴 수. auto 는 0 이다.</summary>
        public int Decisions { get; set; }
        /// <summary>플레이어가 회복 스킬을 쓴 횟수. 누가 골랐는지는 따지지 않는다.</summary>
        public int Heals { get; set; }
        public string Error { get; set; }
    }

    internal enum Outcome { Win, Lose, Unfinished, Error }

    /// <summary>시드 하나로 전투를 만들고 플레이 방식대로 끝까지 돌린다.</summary>
    internal static class GameRunner
    {
        /// <summary>Step 을 stepLimit 번 부르고도 끝나지 않으면 더 부르지 않고 Unfinished 로 멈춘다.</summary>
        public static GameResult Play(Func<int, BattleSimulation> create, PlayStyle style, int seed, int stepLimit)
        {
            var battle = create(seed);
            var result = new GameResult { Seed = seed };
            try
            {
                style.Begin(seed);
                battle.SetAutoBattle(!style.Manual);
                var steps = 0;
                while (true)
                {
                    if (steps++ == stepLimit)
                    {
                        result.Outcome = Outcome.Unfinished;
                        return Fill(result, battle);
                    }

                    var step = battle.Step();
                    if (step == StepResult.Ended) break;
                    if (step != StepResult.WaitingForInput) continue;

                    result.Decisions++;
                    var decision = style.Decide(battle.State.Units[0]);
                    if (decision.Kind == DecisionKind.LeaveToAutoBattle)
                    {
                        // 다음 Step 한 번이 그 턴의 행동이다. 그 턴만 자동전투로 두고 다시 수동으로 돌아온다.
                        battle.SetAutoBattle(true);
                        if (steps++ == stepLimit)
                        {
                            result.Outcome = Outcome.Unfinished;
                            return Fill(result, battle);
                        }

                        var acted = battle.Step();
                        battle.SetAutoBattle(false);
                        if (acted == StepResult.Ended) break;
                        continue;
                    }

                    var accepted = decision.Kind == DecisionKind.Basic
                        ? battle.SubmitAction(ActionType.BasicAttack)
                        : battle.SubmitAction(ActionType.Skill, decision.Skill.InstanceId);
                    if (!accepted) throw new InvalidOperationException("the battle did not accept the action of the play style");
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

        private static GameResult Fill(GameResult result, BattleSimulation battle)
        {
            var state = battle.State;
            var player = state.Units[0];
            result.Reason = state.EndReason;
            result.Rounds = state.Round;
            result.PlayerHp = player.CurrentHp;
            result.PlayerMaxHp = player.MaxHp;
            result.EnemyHpLeft = state.Units.Where(unit => unit.Side == Side.Enemy && unit.IsAlive).Sum(unit => (long)unit.CurrentHp);
            result.Heals = state.Events
                .Where(e => e.Type == EventType.ActionChosen && e.ActorId == player.UnitId)
                .Select(e => ((ActionChosenPayload)e.Payload).SkillInstanceId)
                .Count(id => id != null && player.Skills.First(skill => skill.InstanceId == id).Def.Heals);
            return result;
        }
    }
}
