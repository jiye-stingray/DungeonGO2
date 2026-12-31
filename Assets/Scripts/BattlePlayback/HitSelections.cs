using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Playback
{
    /// <summary>
    /// 피격이 어느 대상 고름에서 나왔나를 이벤트로 짐작한다. 피격 묶음을 나누는 데 쓴다.
    /// 고름은 유닛과 스킬(기본 공격은 스킬 없음)마다 따로 센다. 피격은 자기 스킬 번호를 지니고,
    /// 효과가 고른 TargetsResolved 는 그 유닛이 마지막으로 시작한 스킬(행동 또는 패시브)의 것으로 본다.
    /// 행동의 대상은 ActionChosen 이 고른 대상을 요청한 TargetsResolved 이고, 패시브의 대상은 그 패시브가 발동한 뒤 처음 고른 것이다.
    /// 대상을 따로 고르지 않는 효과는 이 대상을 쓴다.
    /// </summary>
    internal sealed class HitSelections
    {
        /// <summary>유닛·스킬마다 마지막으로 상대를 고른 것. 효과마다 새로 고르면 바뀐다.</summary>
        private readonly Dictionary<(int, int?), Selection> _latest = new Dictionary<(int, int?), Selection>();
        /// <summary>유닛·스킬마다 행동이나 패시브가 처음 고른 것.</summary>
        private readonly Dictionary<(int, int?), Selection> _whole = new Dictionary<(int, int?), Selection>();
        /// <summary>발동했고 아직 고르지 않은 패시브.</summary>
        private readonly HashSet<(int, int?)> _starting = new HashSet<(int, int?)>();
        /// <summary>행동을 골랐고 그 대상의 TargetsResolved 를 아직 받지 않은 유닛과 고른 대상.</summary>
        private readonly Dictionary<int, IReadOnlyList<int>> _choosing = new Dictionary<int, IReadOnlyList<int>>();
        /// <summary>유닛마다 이번 행동의 스킬과 마지막으로 시작한 스킬.</summary>
        private readonly Dictionary<int, int?> _actionSkill = new Dictionary<int, int?>();
        private readonly Dictionary<int, int?> _current = new Dictionary<int, int?>();

        public void TurnStarted()
        {
            _latest.Clear();
            _whole.Clear();
            _starting.Clear();
            _choosing.Clear();
            _actionSkill.Clear();
            _current.Clear();
        }

        public void ActionChosen(int actorId, int? skillId, IReadOnlyList<int> chosen)
        {
            _choosing[actorId] = chosen;
            foreach (var key in _latest.Keys.Where(key => key.Item1 == actorId).ToArray()) _latest.Remove(key);
            foreach (var key in _whole.Keys.Where(key => key.Item1 == actorId).ToArray()) _whole.Remove(key);
            _actionSkill[actorId] = skillId;
            _current[actorId] = skillId;
        }

        public void PassiveTriggered(int actorId, int skillId)
        {
            var key = (actorId, (int?)skillId);
            _latest.Remove(key);
            _whole.Remove(key);
            _starting.Add(key);
            _current[actorId] = skillId;
        }

        /// <summary>
        /// requested 가 행동이 고른 대상이면 행동의 대상이다. 다만 막 발동한 패시브가 처음 고른 것이면 그 패시브의 대상이다.
        /// opponents 는 고른 것 중 상대 진영이고, 자기·아군만 고른 것은 피격의 대상이 아니다.
        /// </summary>
        public void TargetsResolved(int actorId, IReadOnlyList<int> requested, TargetType type, IReadOnlyList<int> opponents)
        {
            _current.TryGetValue(actorId, out var skillId);
            var key = (actorId, skillId);
            var selection = new Selection(opponents, type == TargetType.RandomEnemy || type == TargetType.LowestHpEnemy);
            if (_starting.Remove(key))
            {
                _whole[key] = selection;
            }
            else if (_choosing.TryGetValue(actorId, out var chosen) && chosen.SequenceEqual(requested))
            {
                _choosing.Remove(actorId);
                skillId = _actionSkill[actorId];
                _current[actorId] = skillId;
                key = (actorId, skillId);
                _whole[key] = selection;
            }

            if (opponents.Count > 0) _latest[key] = selection;
        }

        /// <summary>
        /// 이 피격의 고름. 마지막으로 고른 것에 있고 아직 안 맞았으면 그것이다.
        /// 그렇지 않으면 같은 효과의 다음 히트인지, 대상을 따로 고르지 않는 다음 효과의 첫 히트인지 이벤트로는 가릴 수 없다.
        /// 행동(또는 패시브)이 고른 대상이 따로 있고 이 적이 거기 들거나 그 대상이 히트마다 다시 고르면 그 대상을 따른다.
        /// 그 밖에는 마지막으로 고른 것을 따른다. 여럿을 함께 치면 다음 히트이고, 다시 고르면 혼자 맞는다.
        /// </summary>
        public Selection Of(int? actorId, int? skillId, int targetId)
        {
            if (!actorId.HasValue) return Selection.Alone(targetId);

            _current[actorId.Value] = skillId;
            var key = (actorId.Value, skillId);
            _latest.TryGetValue(key, out var latest);
            _whole.TryGetValue(key, out var whole);
            if (latest != null && latest.Ids.Contains(targetId) && !latest.Hit.Contains(targetId)) return latest;

            var follow = whole != null && whole != latest && (whole.Repicks || whole.Ids.Contains(targetId)) ? whole : latest;
            if (follow == null || !follow.HitsTogether || !follow.Ids.Contains(targetId)) return Selection.Alone(targetId);

            _latest[key] = follow;
            if (follow.Hit.Contains(targetId)) follow.Hit.Clear();
            return follow;
        }
    }

    /// <summary>고른 대상 하나. Hit 은 이 고름에서 이미 맞은 유닛이다.</summary>
    internal sealed class Selection
    {
        public Selection(IReadOnlyList<int> ids, bool repicks)
        {
            Ids = ids;
            Repicks = repicks;
            HitsTogether = !repicks && ids.Count > 1;
        }

        public IReadOnlyList<int> Ids { get; }
        /// <summary>히트마다 다시 고른다(무작위, 최저 HP).</summary>
        public bool Repicks { get; }
        /// <summary>한 히트에 여럿을 함께 친다. 히트마다 다시 고르는 대상은 한 번에 하나다.</summary>
        public bool HitsTogether { get; }
        public HashSet<int> Hit { get; } = new HashSet<int>();

        public static Selection Alone(int targetId) => new Selection(new[] { targetId }, false);
    }
}
