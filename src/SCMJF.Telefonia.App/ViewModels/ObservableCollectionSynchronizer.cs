using System.Collections.ObjectModel;

namespace SCMJF.Telefonia.App.ViewModels;

public static class ObservableCollectionSynchronizer
{
    public static void SynchronizeByKey<T, TKey>(
        ObservableCollection<T> target,
        IReadOnlyList<T> source,
        Func<T, TKey> keySelector)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(keySelector);

        var sourceKeys = source.Select(keySelector).ToHashSet();
        for (var index = target.Count - 1; index >= 0; index--)
        {
            if (!sourceKeys.Contains(keySelector(target[index])))
            {
                target.RemoveAt(index);
            }
        }

        for (var desiredIndex = 0; desiredIndex < source.Count; desiredIndex++)
        {
            var desired = source[desiredIndex];
            var desiredKey = keySelector(desired);
            var currentIndex = FindIndex(target, desiredKey, keySelector);
            if (currentIndex < 0)
            {
                target.Insert(desiredIndex, desired);
                continue;
            }

            if (currentIndex != desiredIndex)
            {
                target.Move(currentIndex, desiredIndex);
            }

            if (!EqualityComparer<T>.Default.Equals(target[desiredIndex], desired))
            {
                target[desiredIndex] = desired;
            }
        }
    }

    private static int FindIndex<T, TKey>(
        ObservableCollection<T> target,
        TKey key,
        Func<T, TKey> keySelector)
        where TKey : notnull
    {
        var comparer = EqualityComparer<TKey>.Default;
        for (var index = 0; index < target.Count; index++)
        {
            if (comparer.Equals(keySelector(target[index]), key))
            {
                return index;
            }
        }

        return -1;
    }
}
