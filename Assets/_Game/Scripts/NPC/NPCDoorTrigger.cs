using UnityEngine;

/// <summary>
/// УСТАРЕЛО.
/// Система дверей NPC теперь использует OffMeshLink + NPCDoorLink.
///
/// Компонент оставлен, чтобы старые сцены не получили Missing Script.
/// Удалите NPCDoorTrigger и его старый большой trigger после перехода
/// на новую систему.
/// </summary>
[DisallowMultipleComponent]
public sealed class NPCDoorTrigger :
    MonoBehaviour
{
    [Header("Устаревший компонент")]
    [SerializeField]
    private bool disabledByNewDoorSystem =
        true;

    public bool DisabledByNewDoorSystem =>
        disabledByNewDoorSystem;
}
