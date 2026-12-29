namespace Generic;

public static class DictionaryExtentions
{
    public static IDictionary<TKey, TValueNew> MapValue<TKey, TValue, TValueNew>(
        this IDictionary<TKey, TValue> dictionary,
        Func<TValue, TValueNew> mapper) where TKey : notnull
    {
        return dictionary
            .Select(kvp => new KeyValuePair<TKey,TValueNew>(kvp.Key, mapper(kvp.Value)))
            .ToDictionary();
    }
    
    public static IReadOnlyDictionary<TKey, TValueNew> MapValueToReadonly<TKey, TValue, TValueNew>(
        this IReadOnlyDictionary<TKey, TValue> dictionary,
        Func<TValue, TValueNew> mapper) where TKey : notnull
    {
        return dictionary
            .Select(kvp => new KeyValuePair<TKey,TValueNew>(kvp.Key, mapper(kvp.Value)))
            .ToDictionary();
    }
    
    public static void AppendElement<Tkey, TElement>(
        this IDictionary<Tkey, List<TElement>> dictionary,
        Tkey key,
        TElement element)
    {
        if (dictionary.ContainsKey(key))
            dictionary[key].Add(element);
        else
            dictionary[key] = [element];
    }
}
