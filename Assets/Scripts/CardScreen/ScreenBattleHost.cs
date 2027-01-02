using System;
using System.Collections.Generic;
using DungeonGO2.Battle;
using DungeonGO2.Battle.View.Screen;
using UnityEngine;

namespace DungeonGO2.CardScreen
{
    /// <summary>
    /// 판을 전투 화면(BattleScreen)으로 직접 하게 한다. 결과 창이 뜨면 승패를, "계속"을 누르면 다시 결과와 플레이어의 남은 HP 를 런에 알린다.
    /// 런 도중에는 진 판을 "다시"로 되돌릴 수 없다. 카드 화면이나 런 결과가 떠 있는 동안 전투 화면은 입력을 받지 않는다.
    /// </summary>
    public sealed class ScreenBattleHost : RunBattleHost
    {
        public BattleScreen screen;

        private bool _subscribed;

        private void Awake()
        {
            screen.AllowRetry = false;
            screen.Ended += OnEnded;
            screen.Closed += OnClosed;
            screen.SettingsChanged += OnSettingsChanged;
            _subscribed = true;
        }

        private void OnDestroy()
        {
            if (!_subscribed || screen == null) return;
            screen.Ended -= OnEnded;
            screen.Closed -= OnClosed;
            screen.SettingsChanged -= OnSettingsChanged;
        }

        public override void Play(Func<BattleSetup> makeSetup)
        {
            screen.enabled = true;
            screen.StartBattle(makeSetup);
        }

        public override void Hide() => screen.enabled = false;

        public override void SetRelics(IReadOnlyList<RelicBadge> relics) => screen.SetRelics(relics);

        public override void UseSettings(int speed, bool autoBattle) => screen.UseSettings(speed, autoBattle);

        public override void SetReward(int coins) => screen.temporaryReward = coins;

        private void OnSettingsChanged() => ChangeSettings(screen.Speed, screen.AutoBattleSetting);

        private void OnEnded(ResultView result) => Decide(result.Result, HpLeft(result));

        private void OnClosed(ResultView result) => Finish(result.Result, HpLeft(result));

        private int HpLeft(ResultView result) => result.Result == Result.Win ? screen.Battle.State.Units[0].CurrentHp : 0;
    }
}
