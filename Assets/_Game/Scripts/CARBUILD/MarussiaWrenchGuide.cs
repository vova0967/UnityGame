using UnityEngine;

// Run before the ordinary camera raycast. Only the optional precision mode
// owns the scroll wheel while Alt is down.
[DefaultExecutionOrder(-100)]
public sealed class MarussiaWrenchGuide : MonoBehaviour
{
    private CameraRayManager player;
    private Camera view;
    private PlayerWrenchIKController ik;
    private PlayerNeedsActivityController activity;
    private AudioSource sound;
    private CarBolt selected;
    private LayerMask previousMask;
    private bool guiding;

    internal void Bind(CameraRayManager manager)
    {
        player = manager;
        view = player.GetComponent<Camera>();
        if (!view) view = Camera.main;
        if (!view) { enabled = false; return; }
        ik = view.GetComponent<PlayerWrenchIKController>();
        sound = view.GetComponent<AudioSource>();
        activity = FindAnyObjectByType<PlayerNeedsActivityController>();
    }

    private void Update()
    {
        if (!player || !player.isActiveAndEnabled || !player.IsHeldItemInHand ||
            !Input.GetKey(KeyCode.LeftAlt) || !player.HeldObject ||
            !player.HeldObject.TryGetComponent(out WrenchTool tool) || Time.timeScale == 0)
        {
            selected = null;
            return;
        }

        // Prevent a second fastener directly under the reticle from turning too.
        previousMask = player.boltLayer;
        player.boltLayer = 0;
        guiding = true;
        if (ik && ik.IsUsingWrench) return;

        Ray ray = view.ViewportPointToRay(new Vector3(.5f,.5f,0));
        float reach = Mathf.Min(player.maxDistance,tool.MaximumUseDistance);
        if (!selected || !selected.InReach(ray,reach,tool) || Input.GetKeyDown(KeyCode.T))
            selected = CarBolt.SelectNearby(ray,reach,tool,selected);

        float scroll = Input.mouseScrollDelta.y;
        if (!selected || Mathf.Approximately(scroll,0) || Input.GetKeyDown(KeyCode.R)) return;
        var target = selected;
        float direction = Mathf.Sign(scroll);
        if (!ik || !ik.TryUseWrench(tool,target,direction,() => Turn(tool,target,direction)))
            Turn(tool,target,direction);
    }

    private void Turn(WrenchTool tool, CarBolt bolt, float direction)
    {
        if (!bolt || !bolt.isActiveAndEnabled || !tool || !player || player.HeldObject != tool.gameObject ||
            !bolt.TryScrew(tool,direction,out float delta)) return;
        // Notify the existing private handler without requiring a new public API on the player.
        if (activity && activity.isActiveAndEnabled)
            activity.SendMessage("HandleWrenchWorked", delta, SendMessageOptions.DontRequireReceiver);
        if (sound && player.wrenchScrewSound) sound.PlayOneShot(player.wrenchScrewSound);
    }

    private void LateUpdate()
    {
        bool precision = guiding;
        RestoreMask();
        if (!player || !player.isActiveAndEnabled || !player.itemHoverText) return;
        if (precision && selected)
        {
            player.ShowWrenchIcon(true);
            string label = selected.RequiredWrenchSizeMm == 1 ? "Винт" : $"Болт {selected.RequiredWrenchSizeMm} мм";
            player.itemHoverText.text = $"{label} ({selected.progress:0}%)   T — следующий";
            return;
        }

        // The original camera formats all tools as metric wrenches. Size 1 is the screwdriver.
        string text = player.itemHoverText.text;
        if (string.IsNullOrEmpty(text) || !text.Contains("1 мм")) return;
        if (text.StartsWith("Болт 1 мм"))
            player.itemHoverText.text = text.Contains("нужен") ? "Винт — нужна отвёртка" : text.Replace("Болт 1 мм","Винт");
        else if (text.StartsWith("Гаечный ключ 1 мм") || text.StartsWith("Отвёртка (1 мм)"))
            player.itemHoverText.text = "Отвёртка";
        else if (text.Contains("(в руке 1 мм)"))
            player.itemHoverText.text = text.Replace("(в руке 1 мм)","(в руке отвёртка)");
    }

    private void OnGUI()
    {
        if (!selected || !selected.isActiveAndEnabled || !view || !player || !player.IsHeldItemInHand) return;
        var p = view.WorldToScreenPoint(selected.transform.position);
        if (p.z > 0) GUI.Box(new Rect(p.x-10,Screen.height-p.y-10,20,20),"+");
    }

    private void RestoreMask()
    {
        if (guiding && player) player.boltLayer = previousMask;
        guiding = false;
    }

    private void OnDisable()
    {
        RestoreMask();
        selected = null;
    }
}
