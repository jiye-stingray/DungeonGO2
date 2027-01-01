using DungeonGO2.Battle;

namespace DungeonGO2.Run
{
    /// <summary>
    /// 런 시드 하나에서 쓰임마다 따로 난수 줄기를 만든다(규칙 4-8). 줄기는 (런 시드, 쓰임, 번호)로만 정해져,
    /// 전투가 난수를 몇 번 썼는지가 카드에 닿지 않고 카드를 어떻게 골랐는지가 다음 전투 시드에 닿지 않는다.
    /// </summary>
    public static class RunSeeds
    {
        private const uint BattleUse = 1;
        private const uint OfferUse = 2;
        private const uint PlayerUse = 3;

        /// <summary>판 번호(0 부터)의 전투 시드.</summary>
        public static int Battle(int runSeed, int battleIndex) => Mix(runSeed, BattleUse, battleIndex);

        /// <summary>3택 번호(0 부터)의 카드 뽑기 난수.</summary>
        public static BattleRandom Offer(int runSeed, int offerIndex) => new BattleRandom(Mix(runSeed, OfferUse, offerIndex));

        /// <summary>런을 대신 플레이하는 쪽(AI 플레이어)이 쓰는 난수. 게임 규칙은 쓰지 않는다.</summary>
        public static BattleRandom Player(int runSeed, int salt) => new BattleRandom(Mix(runSeed, PlayerUse, salt));

        /// <summary>SplitMix64 의 섞기 함수로 세 값을 한 시드로 만든다.</summary>
        private static int Mix(int runSeed, uint use, int index)
        {
            unchecked
            {
                var z = ((ulong)(uint)runSeed << 32 | (uint)index) + use * 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
                return (int)(uint)(z ^ (z >> 32));
            }
        }
    }
}
