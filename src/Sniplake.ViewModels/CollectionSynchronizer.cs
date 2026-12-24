using System.Collections.ObjectModel;

namespace Sniplake.ViewModels;

/// <summary>
/// Brings an observable collection to a new list of items changing only what differs: items that stay keep their place and
/// their instance, the others are removed, moved, replaced or inserted. A list that is read again after every save then does
/// not flash (clearing it and filling it again makes every row disappear and come back).
/// </summary>
public static class CollectionSynchronizer
{
    /// <param name="target">The collection that is shown.</param>
    /// <param name="source">What it should hold, in order.</param>
    /// <param name="keyOf">The identity of an item (a path, an id); an item with the same key in both is the same item.</param>
    /// <param name="isSame">Whether two items with the same key also look the same (the old one is then kept).</param>
    public static void Sync<T, TKey>(ObservableCollection<T> target, IReadOnlyList<T> source, Func<T, TKey> keyOf, Func<T, T, bool> isSame)
        where TKey : notnull
    {
        var wanted = new HashSet<TKey>(source.Select(keyOf));
        for (var i = 0; i < source.Count; i++)
        {
            var item = source[i];
            var key = keyOf(item);

            while (i < target.Count && !wanted.Contains(keyOf(target[i])))
            {
                target.RemoveAt(i); // no longer in the list
            }

            if (i < target.Count && EqualityComparer<TKey>.Default.Equals(keyOf(target[i]), key))
            {
                if (!isSame(target[i], item))
                {
                    target[i] = item;
                }

                continue;
            }

            var found = IndexOfKey(target, key, keyOf, i + 1);
            if (found >= 0)
            {
                target.Move(found, i); // it only changed its place
                if (!isSame(target[i], item))
                {
                    target[i] = item;
                }
            }
            else
            {
                target.Insert(i, item);
            }
        }

        while (target.Count > source.Count)
        {
            target.RemoveAt(target.Count - 1);
        }
    }

    private static int IndexOfKey<T, TKey>(ObservableCollection<T> items, TKey key, Func<T, TKey> keyOf, int from)
    {
        for (var i = from; i < items.Count; i++)
        {
            if (EqualityComparer<TKey>.Default.Equals(keyOf(items[i]), key))
            {
                return i;
            }
        }

        return -1;
    }
}
