using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Необязательный trigger-датчик, блокирующий ручное переключение стрелки,
/// пока объект с Rigidbody находится в зоне стрелки.
/// </summary>
[RequireComponent(typeof(Collider))]
[DisallowMultipleComponent]
public sealed class RailwayTurnoutOccupancySensor : MonoBehaviour
{
    [Header("Фильтр объектов")]
    [SerializeField] private LayerMask occupantLayers = ~0;
    [Tooltip("Если включено, учитываются только коллайдеры, связанные с Rigidbody. Это помогает не считать неподвижные рельсы и окружение.")]
    [SerializeField] private bool requireRigidbody = true;
    [Tooltip("Необязательный тег корневого объекта, например Draisine. Оставьте пустым, чтобы не фильтровать по тегу.")]
    [SerializeField] private string requiredRootTag = string.Empty;

    private readonly Dictionary<EntityId, int> colliderCountsByRoot = new Dictionary<EntityId, int>();

    public bool IsOccupied => colliderCountsByRoot.Count > 0;
    public int OccupantCount => colliderCountsByRoot.Count;

    private void Reset()
    {
        Collider sensorCollider = GetComponent<Collider>();
        if (sensorCollider != null)
            sensorCollider.isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!TryGetRootId(other, out EntityId rootId))
            return;

        if (colliderCountsByRoot.TryGetValue(rootId, out int count))
            colliderCountsByRoot[rootId] = count + 1;
        else
            colliderCountsByRoot.Add(rootId, 1);
    }

    private void OnTriggerExit(Collider other)
    {
        if (!TryGetRootId(other, out EntityId rootId))
            return;

        if (!colliderCountsByRoot.TryGetValue(rootId, out int count))
            return;

        if (count <= 1)
            colliderCountsByRoot.Remove(rootId);
        else
            colliderCountsByRoot[rootId] = count - 1;
    }

    private bool TryGetRootId(Collider other, out EntityId rootId)
    {
        rootId = default;
        if (other == null)
            return false;

        if ((occupantLayers.value & (1 << other.gameObject.layer)) == 0)
            return false;

        Rigidbody body = other.attachedRigidbody;
        if (requireRigidbody && body == null)
            return false;

        Transform root = body != null ? body.transform.root : other.transform.root;
        if (!string.IsNullOrWhiteSpace(requiredRootTag) && !root.CompareTag(requiredRootTag))
            return false;

        rootId = root.GetEntityId();
        return true;
    }

    private void OnDisable()
    {
        colliderCountsByRoot.Clear();
    }
}
