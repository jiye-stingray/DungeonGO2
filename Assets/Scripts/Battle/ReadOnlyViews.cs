using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>목록을 읽게만 한다. ReadOnlyCollection 은 SyncRoot 로 원본을 내주므로 쓰지 않는다.</summary>
    internal sealed class ReadOnlyListView<T> : IReadOnlyList<T>
    {
        private readonly IReadOnlyList<T> _items;

        public ReadOnlyListView(IReadOnlyList<T> items)
        {
            _items = items;
        }

        public int Count => _items.Count;
        public T this[int index] => _items[index];
        public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>사전을 읽게만 한다. 사전의 Keys 와 Values 도 원본을 내주므로 하나씩 옮겨 준다.</summary>
    internal sealed class ReadOnlyDictionaryView<TKey, TValue> : IReadOnlyDictionary<TKey, TValue>
    {
        private readonly IReadOnlyDictionary<TKey, TValue> _items;

        public ReadOnlyDictionaryView(IReadOnlyDictionary<TKey, TValue> items)
        {
            _items = items;
        }

        public int Count => _items.Count;
        public TValue this[TKey key] => _items[key];
        public IEnumerable<TKey> Keys => _items.Select(item => item.Key);
        public IEnumerable<TValue> Values => _items.Select(item => item.Value);
        public bool ContainsKey(TKey key) => _items.ContainsKey(key);
        public bool TryGetValue(TKey key, out TValue value) => _items.TryGetValue(key, out value);
        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() => _items.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    internal static class ReadOnlyViews
    {
        public static IReadOnlyList<T> ToReadOnlyView<T>(this IEnumerable<T> items) => new ReadOnlyListView<T>(items.ToArray());
    }
}
