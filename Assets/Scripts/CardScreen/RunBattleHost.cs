using System;
using System.Collections.Generic;
using DungeonGO2.Battle;
using DungeonGO2.Battle.View.Screen;
using UnityEngine;

namespace DungeonGO2.CardScreen
{
    /// <summary>
    /// 런이 판 하나를 맡기는 곳. 런 화면(RunScreen)은 판을 넘기고 끝나면 결과와 남은 HP 를 받는다. 판을 어떻게 보여 주는지는 모른다.
    /// </summary>
    public abstract class RunBattleHost : MonoBehaviour
    {
        /// <summary>판의 승패가 났다(결과 창이 뜨는 때). 결과(Win, Lose)와 끝났을 때 플레이어의 HP 다. 한 판에 한 번, <see cref="Finished"/> 보다 먼저 온다.</summary>
        public event Action<Result, int> Decided;

        /// <summary>판이 끝나고 플레이어가 다음으로 넘어가기로 했다. 결과(Win, Lose)와 끝났을 때 플레이어의 HP 다.</summary>
        public event Action<Result, int> Finished;

        /// <summary>판을 시작해 화면에 보인다. makeSetup 은 부를 때마다 같은 판을 새로 만든다(런의 PrepareBattle).</summary>
        public abstract void Play(Func<BattleSetup> makeSetup);

        /// <summary>판을 감춘다. 카드 화면이나 런 결과가 뜰 때 부른다. 감춘 동안은 입력을 받지 않는다.</summary>
        public abstract void Hide();

        /// <summary>다음 판부터 위 벽에 보일 유물(얻은 순서). 판을 그리지 않는 곳은 무시한다.</summary>
        public virtual void SetRelics(IReadOnlyList<RelicBadge> relics) { }

        /// <summary>다음 판을 이기면 결과 창에 보일 코인. 판을 그리지 않는 곳은 무시한다.</summary>
        public virtual void SetReward(int coins) { }

        /// <summary>다음 판부터 쓸 배속과 자동전투. 판을 그리지 않는 곳은 무시한다.</summary>
        public virtual void UseSettings(int speed, bool autoBattle) { }

        /// <summary>플레이어가 판 안에서 배속이나 자동전투를 바꿨다(배속, 자동전투).</summary>
        public event Action<int, bool> SettingsChanged;

        protected void ChangeSettings(int speed, bool autoBattle) => SettingsChanged?.Invoke(speed, autoBattle);

        protected void Decide(Result result, int hpLeft) => Decided?.Invoke(result, hpLeft);

        protected void Finish(Result result, int hpLeft) => Finished?.Invoke(result, hpLeft);
    }

    /// <summary>
    /// 판을 그리지 않고 자동전투로 바로 끝내는 곳. 카드 화면만 따로 시험하거나 볼 때 쓴다. 한 프레임 뒤에 결과를 알린다.
    /// </summary>
    public sealed class HeadlessBattleHost : RunBattleHost
    {
        private BattleSetup _pending;
        private int _playedFrame;

        public override void Play(Func<BattleSetup> makeSetup)
        {
            if (makeSetup == null) throw new ArgumentNullException(nameof(makeSetup));
            _pending = makeSetup();
            _playedFrame = Time.frameCount;
        }

        public override void Hide() { }

        private void Update()
        {
            if (_pending == null || Time.frameCount <= _playedFrame) return;
            var setup = _pending;
            _pending = null;
            var (result, hp) = RunAutoBattle(setup);
            Decide(result, hp);
            Finish(result, hp);
        }

        /// <summary>자동전투를 켜고 판을 끝까지 돌린다. 런 규칙 시험과 같은 방법이다.</summary>
        public static (Result Result, int HpLeft) RunAutoBattle(BattleSetup setup)
        {
            setup.AutoBattle = true;
            var battle = new BattleSimulation(setup, new TemporaryBattleRules());
            for (var guard = 0; guard < 100000 && battle.State.Result == Result.None; guard++) battle.Step();
            if (battle.State.Result == Result.None) throw new InvalidOperationException("the battle did not end");
            return (battle.State.Result, Math.Max(0, battle.State.Units[0].CurrentHp));
        }
    }
}
