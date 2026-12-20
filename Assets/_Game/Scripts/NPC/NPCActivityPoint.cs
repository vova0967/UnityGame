using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Режим использования ActivityPoint.
///
/// Shared:
/// точкой могут одновременно пользоваться несколько NPC.
/// Используйте для Wander-зон, площадей и других общих областей.
///
/// Exclusive:
/// точка резервируется одним NPC ещё ДО начала движения.
/// Используйте для кровати, стула, места на лавке, кассы,
/// рабочего места и других физических мест.
/// </summary>
public enum NPCActivityPointUsageMode
{
    Shared = 0,
    Exclusive = 1
}

/// <summary>
/// Универсальная точка деятельности NPC в мире.
///
/// Несколько точек могут иметь одинаковый Point Id.
/// Это основной способ создать несколько физических мест одной группы.
///
/// Пример лавки на 3 места:
/// BenchSeat_A -> Point Id = park_bench_01 -> Exclusive
/// BenchSeat_B -> Point Id = park_bench_01 -> Exclusive
/// BenchSeat_C -> Point Id = park_bench_01 -> Exclusive
///
/// NPCBrainController выберет ближайшее свободное место и
/// зарезервирует его ещё до движения.
/// </summary>
[DisallowMultipleComponent]
public sealed class NPCActivityPoint :
    MonoBehaviour
{
    private static readonly Dictionary<
        string,
        List<NPCActivityPoint>>
        Registry =
            new Dictionary<
                string,
                List<NPCActivityPoint>>();

    [Header("Идентификация")]
    [SerializeField]
    private string pointId;
    internal void InitializeId(string id) => pointId = id;

    [Header("Позиция")]
    [Tooltip(
        "Если назначено, NPC идёт именно сюда. " +
        "Если пусто — используется Transform этого объекта."
    )]
    [SerializeField]
    private Transform arrivalTransform;

    [Tooltip(
        "Повернуть NPC по rotation Arrival Transform после прибытия."
    )]
    [SerializeField]
    private bool applyArrivalRotation =
        true;

    [SerializeField, Min(0.05f)]
    private float arrivalRadius =
        0.25f;

    [Header("Занятость")]
    [Tooltip(
        "Shared — точкой могут пользоваться несколько NPC. " +
        "Exclusive — место резервируется только одним NPC."
    )]
    [SerializeField]
    private NPCActivityPointUsageMode usageMode =
        NPCActivityPointUsageMode.Shared;

    [Header("Действия на месте")]
    [Tooltip("Необязательное полное имя состояния, например Base Layer.Read. После ухода возвращается предыдущая анимация.")]
    public string animatorState;
    public UnityEvent<NPCBrainController> onArrive = new UnityEvent<NPCBrainController>();
    public UnityEvent<NPCBrainController> onUse = new UnityEvent<NPCBrainController>();
    [Min(0f)] public float repeatUseSeconds;
    public UnityEvent<NPCBrainController> onLeave = new UnityEvent<NPCBrainController>();

    [Header("Runtime Debug")]
    [SerializeField]
    private NPCBrainController reservedBy;

    [SerializeField]
    private string reservedByNPCId;

    public string PointId =>
        pointId;

    public Transform ArrivalTransform =>
        arrivalTransform != null
            ? arrivalTransform
            : transform;

    public Vector3 Position =>
        ArrivalTransform.position;

    public Quaternion Rotation =>
        ArrivalTransform.rotation;

    public bool ApplyArrivalRotation =>
        applyArrivalRotation;

    public float ArrivalRadius =>
        Mathf.Max(
            0.05f,
            arrivalRadius);

    public NPCActivityPointUsageMode UsageMode =>
        usageMode;

    public bool IsExclusive =>
        usageMode ==
        NPCActivityPointUsageMode.Exclusive;

    public bool IsReserved =>
        IsExclusive &&
        reservedBy != null;

    public NPCBrainController ReservedBy =>
        reservedBy;

    public string ReservedByNPCId =>
        reservedByNPCId ??
        string.Empty;

    private void OnEnable()
    {
        Register();
        RefreshReservationDebug();
    }

    private void OnDisable()
    {
        ClearReservation();
        Unregister();
    }

    private void OnDestroy()
    {
        ClearReservation();
        Unregister();
    }

    /// <summary>
    /// Возвращает true, если этот NPC может использовать точку.
    /// Shared всегда доступна.
    /// Exclusive доступна, если свободна или уже зарезервирована этим NPC.
    /// </summary>
    public bool CanBeUsedBy(
        NPCBrainController npc)
    {
        if (!isActiveAndEnabled)
        {
            return false;
        }

        if (!IsExclusive)
        {
            return true;
        }

        return
            reservedBy == null ||
            reservedBy == npc;
    }

    /// <summary>
    /// Резервирует физическое место.
    /// Для Shared ничего не блокируется, метод просто возвращает true.
    /// </summary>
    public bool TryReserve(
        NPCBrainController npc)
    {
        if (npc == null ||
            !isActiveAndEnabled)
        {
            return false;
        }

        if (!IsExclusive)
        {
            return true;
        }

        if (reservedBy != null &&
            reservedBy != npc)
        {
            return false;
        }

        reservedBy =
            npc;

        RefreshReservationDebug();

        return true;
    }

    /// <summary>
    /// Освобождает точку только если её держит указанный NPC.
    /// </summary>
    public void Release(
        NPCBrainController npc)
    {
        if (!IsExclusive ||
            reservedBy == null ||
            reservedBy != npc)
        {
            return;
        }

        ClearReservation();
    }

    public bool IsReservedBy(
        NPCBrainController npc)
    {
        return
            IsExclusive &&
            npc != null &&
            reservedBy == npc;
    }

    /// <summary>
    /// Ищет ближайшую активную точку с указанным ID,
    /// которую может использовать конкретный NPC.
    ///
    /// При нескольких Exclusive-точках с одинаковым ID
    /// занятые места автоматически пропускаются.
    /// </summary>
    public static bool TryFindClosestAvailable(
        string id,
        Vector3 fromPosition,
        NPCBrainController npc,
        out NPCActivityPoint point)
    {
        point = null;

        if (string.IsNullOrWhiteSpace(id) ||
            !Registry.TryGetValue(
                id,
                out List<NPCActivityPoint> points) ||
            points == null)
        {
            return false;
        }

        float bestDistance =
            float.PositiveInfinity;

        for (int i = points.Count - 1;
             i >= 0;
             i--)
        {
            NPCActivityPoint candidate =
                points[i];

            if (candidate == null)
            {
                points.RemoveAt(i);
                continue;
            }

            if (!candidate.isActiveAndEnabled ||
                !candidate.CanBeUsedBy(
                    npc))
            {
                continue;
            }

            float sqrDistance =
                (
                    candidate.Position -
                    fromPosition
                ).sqrMagnitude;

            if (point == null ||
                sqrDistance <
                bestDistance)
            {
                point =
                    candidate;

                bestDistance =
                    sqrDistance;
            }
        }

        return point != null;
    }

    /// <summary>
    /// Совместимость со старым API.
    /// Не учитывает занятость.
    /// Для NPCBrainController используйте TryFindClosestAvailable.
    /// </summary>
    public static bool TryFindClosest(
        string id,
        Vector3 fromPosition,
        out NPCActivityPoint point)
    {
        point = null;

        if (string.IsNullOrWhiteSpace(id) ||
            !Registry.TryGetValue(
                id,
                out List<NPCActivityPoint> points) ||
            points == null)
        {
            return false;
        }

        float bestDistance =
            float.PositiveInfinity;

        for (int i = points.Count - 1;
             i >= 0;
             i--)
        {
            NPCActivityPoint candidate =
                points[i];

            if (candidate == null)
            {
                points.RemoveAt(i);
                continue;
            }

            if (!candidate.isActiveAndEnabled)
            {
                continue;
            }

            float sqrDistance =
                (
                    candidate.Position -
                    fromPosition
                ).sqrMagnitude;

            if (point == null ||
                sqrDistance <
                bestDistance)
            {
                point =
                    candidate;

                bestDistance =
                    sqrDistance;
            }
        }

        return point != null;
    }

    /// <summary>
    /// Нужен Brain для различия:
    /// "точек с таким ID вообще нет"
    /// и
    /// "точки есть, но все Exclusive-места заняты".
    /// </summary>
    public static bool HasRegisteredPoint(
        string id)
    {
        if (string.IsNullOrWhiteSpace(id) ||
            !Registry.TryGetValue(
                id,
                out List<NPCActivityPoint> points) ||
            points == null)
        {
            return false;
        }

        for (int i = points.Count - 1;
             i >= 0;
             i--)
        {
            NPCActivityPoint candidate =
                points[i];

            if (candidate == null)
            {
                points.RemoveAt(i);
                continue;
            }

            if (candidate.isActiveAndEnabled)
            {
                return true;
            }
        }

        return false;
    }

    private void Register()
    {
        if (string.IsNullOrWhiteSpace(
                pointId))
        {
            return;
        }

        if (!Registry.TryGetValue(
                pointId,
                out List<NPCActivityPoint> points))
        {
            points =
                new List<NPCActivityPoint>();

            Registry.Add(
                pointId,
                points);
        }

        if (!points.Contains(this))
        {
            points.Add(this);
        }
    }

    private void Unregister()
    {
        if (string.IsNullOrWhiteSpace(
                pointId) ||
            !Registry.TryGetValue(
                pointId,
                out List<NPCActivityPoint> points))
        {
            return;
        }

        points.Remove(this);

        if (points.Count == 0)
        {
            Registry.Remove(
                pointId);
        }
    }

    private void ClearReservation()
    {
        reservedBy =
            null;

        reservedByNPCId =
            string.Empty;
    }

    private void RefreshReservationDebug()
    {
        if (!IsExclusive ||
            reservedBy == null)
        {
            reservedByNPCId =
                string.Empty;

            return;
        }

        reservedByNPCId =
            reservedBy.NPCId;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        arrivalRadius =
            Mathf.Max(
                0.05f,
                arrivalRadius);

        RefreshReservationDebug();
    }

    private void OnDrawGizmosSelected()
    {
        Transform target =
            ArrivalTransform;

        Gizmos.DrawWireSphere(
            target.position,
            ArrivalRadius);

        Gizmos.DrawLine(
            target.position,
            target.position +
            target.forward * 0.5f);
    }
#endif
}
