using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Playback
{
    /// <summary>
    /// 목록을 읽게만 한다. 받은 것을 복사해 두므로 밖에서 원본을 바꿔도, 돌려준 것을 형변환해도 바뀌지 않는다.
    /// 규칙 어셈블리의 ReadOnlyListView 와 같은 약속이다(그것은 internal 이라 쓸 수 없다).
    /// </summary>
    internal sealed class ReadOnlyItems<T> : IReadOnlyList<T>
    {
        private readonly T[] _items;

        public ReadOnlyItems(IEnumerable<T> items)
        {
            _items = items.ToArray();
        }

        public int Count => _items.Length;
        public T this[int index] => _items[index];
        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)_items).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    internal static class ReadOnlyItems
    {
        public static IReadOnlyList<T> Of<T>(IEnumerable<T> items) => new ReadOnlyItems<T>(items);
    }
}
