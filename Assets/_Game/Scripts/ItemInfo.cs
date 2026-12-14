using UnityEngine;

public class ItemInfo : MonoBehaviour
{
    [Header("Настройки Локализации")]
    [Tooltip("Название таблицы локализации строк (например, DialoguesTable)")]
    public string tableName = "DialoguesTable";

    [Tooltip("Строковый ключ названия предмета из таблицы локализации (например: item_wrench_01). Если пусто — будет использоваться имя ниже.")]
    public string itemLocalizationKey;

    [Header("Запасной вариант (Без локализации)")]
    [Tooltip("Имя предмета, которое отобразится, если поле ключа выше оставлено пустым")]
    public string itemName;
}