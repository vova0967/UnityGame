using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.AI.Navigation;

/// <summary>
/// Специальный NavMeshLink для прохода NPC через дверь.
///
/// Использует современный Unity.AI.Navigation.NavMeshLink.
/// Закрытая дверь может вырезать обычный NavMesh через Carving,
/// но NavMeshLink продолжает соединять обе стороны прохода.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshLink))]
public sealed class NPCDoorLink :
    MonoBehaviour
{
    [Header("Ссылки")]
    [SerializeField]
    private DoorController door;

    [SerializeField]
    private DoorNavMeshBlocker blocker;

    [SerializeField]
    private NavMeshLink navMeshLink;

    [Header("После прохода")]
    [SerializeField]
    private bool closeAfterPassing =
        true;

    [SerializeField, Min(0f)]
    private float closeDelay =
        1f;

    [SerializeField]
    private bool closeOnlyIfOpenedByNPC =
        true;

    [Header("Runtime Debug")]
    [SerializeField]
    private int activeNPCCount;

    [SerializeField]
    private bool openedByNPC;

    private readonly HashSet<
        NPCDoorInteractionController>
        activeNPCs =
            new HashSet<
                NPCDoorInteractionController>();

    private Coroutine closeRoutine;

    public DoorController Door =>
        door;

    public NavMeshLink Link =>
        navMeshLink;

    public int ActiveNPCCount =>
        activeNPCCount;

    private void Awake()
    {
        ResolveReferences();
        ConfigureLink();
    }

    private void OnEnable()
    {
        ResolveReferences();
        ConfigureLink();
    }

    private void OnDisable()
    {
        CancelClose();

        activeNPCs.Clear();
        activeNPCCount = 0;

        if (blocker != null)
        {
            blocker.SetForcedPassable(
                false);
        }
    }

    public void BeginPassage(
        NPCDoorInteractionController npc)
    {
        if (npc == null ||
            door == null)
        {
            return;
        }

        CancelClose();

        bool first =
            activeNPCs.Count == 0;

        activeNPCs.Add(
            npc);

        activeNPCCount =
            activeNPCs.Count;

        if (!first)
        {
            return;
        }

        bool alreadyOpen =
            door.IsOpen &&
            !door.IsMoving;

        openedByNPC =
            !alreadyOpen;

        if (blocker != null)
        {
            blocker.SetForcedPassable(
                true);
        }

        door.Open();
    }

    public void EndPassage(
        NPCDoorInteractionController npc)
    {
        if (npc != null)
        {
            activeNPCs.Remove(
                npc);
        }

        activeNPCCount =
            activeNPCs.Count;

        if (activeNPCCount > 0)
        {
            return;
        }

        if (!closeAfterPassing ||
            door == null)
        {
            ReleaseForcedPassable();
            openedByNPC = false;
            return;
        }

        if (closeOnlyIfOpenedByNPC &&
            !openedByNPC)
        {
            ReleaseForcedPassable();
            return;
        }

        CancelClose();

        closeRoutine =
            StartCoroutine(
                CloseAfterDelay());
    }

    private IEnumerator CloseAfterDelay()
    {
        float delay =
            Mathf.Max(
                0f,
                closeDelay);

        if (delay > 0f)
        {
            yield return
                new WaitForSeconds(
                    delay);
        }

        if (activeNPCs.Count == 0 &&
            door != null)
        {
            door.Close();

            /*
             * Blocker сам включится только после полного
             * закрытия DoorController.
             */
            ReleaseForcedPassable();

            openedByNPC =
                false;
        }

        closeRoutine =
            null;
    }

    private void ReleaseForcedPassable()
    {
        if (blocker != null)
        {
            blocker.SetForcedPassable(
                false);
        }
    }

    private void CancelClose()
    {
        if (closeRoutine == null)
        {
            return;
        }

        StopCoroutine(
            closeRoutine);

        closeRoutine =
            null;
    }

    private void ResolveReferences()
    {
        if (navMeshLink == null)
        {
            navMeshLink =
                GetComponent<
                    NavMeshLink>();
        }

        if (door == null)
        {
            door =
                GetComponentInParent<
                    DoorController>();
        }

        if (blocker == null &&
            door != null)
        {
            blocker =
                door.GetComponentInChildren<
                    DoorNavMeshBlocker>(
                        true);
        }
    }

    private void ConfigureLink()
    {
        if (navMeshLink == null)
        {
            return;
        }

        /*
         * Актуальные свойства NavMeshLink.
         * Старое biDirectional намеренно не используем.
         */
        navMeshLink.activated =
            true;

        navMeshLink.bidirectional =
            true;

        /*
         * Дверь статична относительно здания.
         * Если Start/End Transform передвигаются вручную в runtime,
         * NavMeshLink сам сможет обновляться.
         */
        navMeshLink.autoUpdate =
            true;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        closeDelay =
            Mathf.Max(
                0f,
                closeDelay);

        ResolveReferences();
        ConfigureLink();
    }
#endif
}
