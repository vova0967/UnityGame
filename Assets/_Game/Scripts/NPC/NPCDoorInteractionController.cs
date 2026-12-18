using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;

/// <summary>
/// Универсальный контроллер прохода NPC через дверные NavMeshLink.
///
/// В Unity новый компонент называется NavMeshLink,
/// однако NavMeshAgent API по-прежнему использует имена:
/// isOnOffMeshLink
/// currentOffMeshLinkData
/// CompleteOffMeshLink
///
/// Это нормальная актуальная API Unity.
///
/// Алгоритм:
/// 1) агент строит полный путь через NavMeshLink;
/// 2) доходит до начала ссылки;
/// 3) определяем владельца ссылки через OffMeshLinkData.owner;
/// 4) если это NPCDoorLink — открываем дверь;
/// 5) ждём;
/// 6) вручную проходим link;
/// 7) продолжаем исходный маршрут.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshAgent))]
public sealed class NPCDoorInteractionController :
    MonoBehaviour
{
    [Header("Ссылки")]
    [SerializeField]
    private NPCBrainController brain;

    [SerializeField]
    private NavMeshAgent agent;

    [Header("Разрешения")]
    [SerializeField]
    private bool canUseDoors =
        true;

    [Header("Проход")]
    [SerializeField, Min(0f)]
    private float openPadding =
        0.08f;

    [SerializeField, Min(0.05f)]
    private float minimumTraverseDuration =
        0.25f;

    [SerializeField, Min(0.1f)]
    private float traverseSpeedMultiplier =
        1f;

    [Header("Runtime Debug")]
    [SerializeField]
    private bool processingDoorLink;

    [SerializeField]
    private NPCDoorLink currentDoorLink;

    [SerializeField]
    private string currentLinkName;

    [SerializeField]
    private string currentLinkOwnerName;

    private Coroutine traversalRoutine;

    public bool CanUseDoors =>
        canUseDoors;

    public bool IsProcessingDoorLink =>
        processingDoorLink;

    private void Awake()
    {
        ResolveReferences();
        ConfigureAgent();
    }

    private void OnEnable()
    {
        ResolveReferences();
        ConfigureAgent();
    }

    private void OnDisable()
    {
        if (traversalRoutine != null)
        {
            StopCoroutine(
                traversalRoutine);

            traversalRoutine =
                null;
        }

        if (currentDoorLink) currentDoorLink.EndPassage(this);
        processingDoorLink =
            false;

        currentDoorLink =
            null;

        currentLinkName =
            string.Empty;

        currentLinkOwnerName =
            string.Empty;

        if (agent != null)
        {
            agent.updatePosition =
                true;

            agent.autoTraverseOffMeshLink =
                false;
        }
    }

    private void Update()
    {
        if (!canUseDoors ||
            processingDoorLink)
        {
            return;
        }

        ResolveReferences();

        if (agent == null ||
            !agent.isActiveAndEnabled ||
            !agent.isOnNavMesh ||
            !agent.isOnOffMeshLink)
        {
            return;
        }

        OffMeshLinkData data =
            agent.currentOffMeshLinkData;

        NPCDoorLink doorLink =
            ResolveDoorLink(
                data);

        if (doorLink == null)
        {
            traversalRoutine =
                StartCoroutine(
                    TraverseGenericLink(
                        data));

            return;
        }

        traversalRoutine =
            StartCoroutine(
                TraverseDoorLink(
                    data,
                    doorLink));
    }

    private NPCDoorLink ResolveDoorLink(
        OffMeshLinkData data)
    {
        Object owner =
            data.owner;

        currentLinkOwnerName =
            owner != null
                ? owner.name
                : string.Empty;

        if (owner == null)
        {
            return null;
        }

        /*
         * AI Navigation NavMeshLink обычно становится owner
         * созданной им внутренней NavMesh-ссылки.
         */
        NavMeshLink navMeshLink =
            owner as NavMeshLink;

        if (navMeshLink != null)
        {
            NPCDoorLink direct =
                navMeshLink.GetComponent<
                    NPCDoorLink>();

            if (direct != null)
            {
                return direct;
            }
        }

        /*
         * Запасные варианты на случай различий между
         * версиями пакета AI Navigation.
         */
        Component component =
            owner as Component;

        if (component != null)
        {
            NPCDoorLink fromComponent =
                component.GetComponent<
                    NPCDoorLink>();

            if (fromComponent != null)
            {
                return fromComponent;
            }

            fromComponent =
                component.GetComponentInParent<
                    NPCDoorLink>();

            if (fromComponent != null)
            {
                return fromComponent;
            }
        }

        GameObject gameObject =
            owner as GameObject;

        if (gameObject != null)
        {
            NPCDoorLink fromGameObject =
                gameObject.GetComponent<
                    NPCDoorLink>();

            if (fromGameObject != null)
            {
                return fromGameObject;
            }

            return
                gameObject.GetComponentInParent<
                    NPCDoorLink>();
        }

        return null;
    }

    private IEnumerator TraverseDoorLink(
        OffMeshLinkData data,
        NPCDoorLink doorLink)
    {
        processingDoorLink =
            true;

        currentDoorLink =
            doorLink;

        currentLinkName =
            doorLink.name;

        Vector3 rememberedDestination =
            agent.destination;

        agent.isStopped =
            true;

        doorLink.BeginPassage(
            this);

        DoorController door =
            doorLink.Door;

        float openingWait =
            Mathf.Max(
                0f,
                door != null
                    ? door.MovementDuration
                    : 0f) +
            Mathf.Max(
                0f,
                openPadding);

        if (openingWait > 0f)
        {
            yield return
                new WaitForSeconds(
                    openingWait);
        }

        /*
         * Один дополнительный кадр для обновления
         * carving после отключения blocker.
         */
        yield return null;

        yield return
            TraverseLinkSmooth(
                data);

        doorLink.EndPassage(
            this);

        currentDoorLink =
            null;

        currentLinkName =
            string.Empty;

        currentLinkOwnerName =
            string.Empty;

        processingDoorLink =
            false;

        traversalRoutine =
            null;

        if (agent != null &&
            agent.isActiveAndEnabled &&
            agent.isOnNavMesh)
        {
            agent.isStopped =
                false;

            if (IsFinite(
                    rememberedDestination))
            {
                agent.SetDestination(
                    rememberedDestination);
            }
        }
    }

    private IEnumerator TraverseGenericLink(
        OffMeshLinkData data)
    {
        processingDoorLink =
            true;

        yield return
            TraverseLinkSmooth(
                data);

        processingDoorLink =
            false;

        currentLinkOwnerName =
            string.Empty;

        traversalRoutine =
            null;

        if (agent != null &&
            agent.isActiveAndEnabled &&
            agent.isOnNavMesh)
        {
            agent.isStopped =
                false;
        }
    }

    private IEnumerator TraverseLinkSmooth(
        OffMeshLinkData data)
    {
        if (agent == null)
        {
            yield break;
        }

        Vector3 start =
            transform.position;

        Vector3 end =
            data.endPos +
            Vector3.up *
            agent.baseOffset;

        float distance =
            Vector3.Distance(
                start,
                end);

        float speed =
            Mathf.Max(
                0.1f,
                agent.speed *
                Mathf.Max(
                    0.1f,
                    traverseSpeedMultiplier));

        float duration =
            Mathf.Max(
                minimumTraverseDuration,
                distance / speed);

        bool previousUpdatePosition =
            agent.updatePosition;

        agent.updatePosition =
            false;

        float elapsed =
            0f;

        while (elapsed <
               duration)
        {
            elapsed +=
                Time.deltaTime;

            float t =
                duration > 0f
                    ? Mathf.Clamp01(
                        elapsed / duration)
                    : 1f;

            Vector3 position =
                Vector3.Lerp(
                    start,
                    end,
                    t);

            Vector3 direction =
                end -
                transform.position;

            direction.y = 0f;

            transform.position =
                position;

            agent.nextPosition =
                position;

            if (direction.sqrMagnitude >
                0.0001f)
            {
                Quaternion targetRotation =
                    Quaternion.LookRotation(
                        direction.normalized,
                        Vector3.up);

                transform.rotation =
                    Quaternion.RotateTowards(
                        transform.rotation,
                        targetRotation,
                        agent.angularSpeed *
                        Time.deltaTime);
            }

            yield return null;
        }

        transform.position =
            end;

        agent.nextPosition =
            end;

        if (agent.isOnOffMeshLink)
        {
            agent.CompleteOffMeshLink();
        }

        agent.updatePosition =
            previousUpdatePosition;

        agent.isStopped =
            false;

        yield return null;
    }

    private void ResolveReferences()
    {
        if (brain == null)
        {
            brain =
                GetComponent<
                    NPCBrainController>();
        }

        if (agent == null)
        {
            agent =
                GetComponent<
                    NavMeshAgent>();
        }
    }

    private void ConfigureAgent()
    {
        if (agent == null)
        {
            return;
        }

        /*
         * Отключаем автоматический проход,
         * иначе NPC пересечёт NavMeshLink до открытия двери.
         */
        agent.autoTraverseOffMeshLink =
            false;
    }

    private static bool IsFinite(
        Vector3 value)
    {
        return
            !float.IsNaN(value.x) &&
            !float.IsNaN(value.y) &&
            !float.IsNaN(value.z) &&
            !float.IsInfinity(value.x) &&
            !float.IsInfinity(value.y) &&
            !float.IsInfinity(value.z);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        openPadding =
            Mathf.Max(
                0f,
                openPadding);

        minimumTraverseDuration =
            Mathf.Max(
                0.05f,
                minimumTraverseDuration);

        traverseSpeedMultiplier =
            Mathf.Max(
                0.1f,
                traverseSpeedMultiplier);

        ResolveReferences();
    }
#endif
}
