using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;

// Hover text is refreshed every frame. Keep the table request while it loads,
// and cache only the translated name. Price and portions remain live.
internal sealed class ItemNameLookup
{
    private Locale locale;
    private string tableName;
    private AsyncOperationHandle<StringTable> table;
    private string cachedKey;
    private string translation;

    public string Resolve(string collection, string key, string fallback)
    {
        if (string.IsNullOrWhiteSpace(collection) || string.IsNullOrWhiteSpace(key) ||
            !LocalizationSettings.HasSettings)
            return fallback;

        var initialization = LocalizationSettings.InitializationOperation;
        if (!initialization.IsValid() || initialization.Status != AsyncOperationStatus.Succeeded)
            return fallback;

        var selected = LocalizationSettings.SelectedLocaleAsync;
        if (!selected.IsValid() || selected.Status != AsyncOperationStatus.Succeeded || selected.Result == null)
            return fallback;

        collection = collection.Trim();
        key = key.Trim();
        if (!table.IsValid() || locale != selected.Result || tableName != collection)
        {
            // Localization owns GetTableAsync handles and releases them on locale changes.
            locale = selected.Result;
            tableName = collection;
            table = LocalizationSettings.StringDatabase.GetTableAsync(collection, locale);
            cachedKey = null;
        }

        if (!table.IsValid() || table.Status != AsyncOperationStatus.Succeeded || table.Result == null)
            return fallback;

        if (key != cachedKey)
        {
            translation = table.Result.GetEntry(key)?.GetLocalizedString();
            cachedKey = key;
        }

        return string.IsNullOrWhiteSpace(translation) ? fallback : translation;
    }
}
