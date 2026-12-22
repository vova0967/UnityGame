using UnityEngine;

// Coordinates in the suspension plane are outward and up, in metres.
// The lower ball follows its arm. The upper ball is the outer intersection
// of the upper arm circle and the upright circle.
internal static class WishboneGeometry
{
    internal static bool Solve(Vector2 upperPivot, Vector2 lowerPivot, float upperLength,
        float lowerLength, float upright, float lowerHeight, out Vector2 top, out Vector2 bottom)
    {
        top = bottom = Vector2.zero;
        float dy = lowerHeight - lowerPivot.y;
        float run = lowerLength * lowerLength - dy * dy;
        if (run <= 0f) return false;
        bottom = new Vector2(lowerPivot.x + Mathf.Sqrt(run), lowerHeight);
        Vector2 axis = bottom - upperPivot;
        float distance = axis.magnitude;
        if (distance < .0001f) return false;
        float x = (upperLength * upperLength + distance * distance - upright * upright) / (2 * distance);
        float h2 = upperLength * upperLength - x * x;
        if (h2 < 0f) return false;
        axis /= distance;
        top = upperPivot + axis * x + new Vector2(-axis.y, axis.x) * Mathf.Sqrt(h2);
        return true;
    }
}

internal sealed class MarussiaCorner
{
    // Solve the four-bar in design units. Convert only at the world-space boundary.
    private const float Size = MarussiaGarage.Size;
    internal const float WheelInertia=1.65f*Size*Size;
    internal readonly CarPart upper, lower, hub, shock, disc, caliper, link;
    internal readonly PartSlot wheelSlot;
    internal readonly bool rear;
    internal readonly int side;
    internal readonly float axle;
    internal float toe, camber = -.6f, height, damping = 1f;
    internal float pressure
    {
        get => Tire ? Tire.pressure : 2.1f;
        set { if (Tire) Tire.pressure=value; }
    }
    internal float imbalance
    {
        get => Rim ? Rim.imbalance : 0f;
        set { if (Rim) Rim.imbalance=value; }
    }
    internal float omega, compression, load, slip, travelVelocity;
    internal readonly CarPart adjuster;
    internal bool tuned => adjuster.isBolted;
    internal string road = "воздух";
    internal CarPart Rim => wheelSlot.Occupant;
    private CarPart cachedRim;
    private PartSlot tireSlot;
    internal CarPart Tire
    {
        get
        {
            if (cachedRim!=Rim)
            {
                cachedRim=Rim;
                tireSlot=cachedRim ? cachedRim.GetComponentInChildren<PartSlot>() : null;
            }
            return tireSlot ? tireSlot.Occupant : null;
        }
    }
    internal bool Linked => upper.IsAttached && lower.IsAttached && hub.IsAttached;
    internal bool Rolling => Linked && shock.IsAttached && Rim && Tire;
    internal bool Connected => link.isBolted && Rolling;
    internal bool Ready => (!adjuster.IsAttached || tuned) && Connected && upper.isBolted && lower.isBolted && hub.isBolted &&
        Rim.isBolted && shock.isBolted && caliper.isBolted && disc.isBolted;

    private readonly Transform frame;
    private readonly Rigidbody body;
    private readonly Vector2 upPivot, lowPivot;
    private readonly float upLength, lowLength, upright;
    private readonly Vector3 upVector, lowVector, topJoint, bottomJoint, spindle;
    private readonly Quaternion lowerRest;
    private readonly RaycastHit[] hits = new RaycastHit[24];
    private RaycastHit ground;
    private bool grounded;
    private float radius, spin, steering, surfaceGrip, nextSurface;
    private Collider lastSurface;
    private Vector3 center, wheelForward;

    internal MarussiaCorner(Transform frame, Rigidbody body, int side, bool rear, CarPart upper,
        CarPart lower, CarPart hub, CarPart shock, CarPart disc, CarPart caliper, CarPart link, CarPart adjuster, PartSlot wheelSlot)
    {
        this.frame = frame;
        this.body = body;
        this.side = side;
        this.rear = rear;
        this.upper = upper;
        this.lower = lower;
        this.hub = hub;
        this.shock = shock;
        this.disc = disc;
        this.caliper = caliper;
        this.link = link;
        this.adjuster = adjuster;
        this.wheelSlot = wheelSlot;
        axle = rear ? -3.27f : -.83f;
        lowerRest = side > 0 ? Quaternion.Euler(0, 0, 180) : Quaternion.identity;
        upVector = Marker(upper, "Joint_To_Hub");
        lowVector = lowerRest * Marker(lower, "Joint_To_Hub");
        topJoint = Marker(hub, "Top_Mount_Point");
        bottomJoint = Marker(hub, "Bottom_Mount_Point");
        spindle = Marker(hub, "Steering_Axis");
        upright = Vector3.Distance(topJoint, bottomJoint);
        upLength = new Vector2(upVector.y, upVector.z).magnitude;
        lowLength = new Vector2(lowVector.y, lowVector.z).magnitude;
        lowPivot = new Vector2(.68f - Mathf.Sqrt(lowLength * lowLength - .04f * .04f), -.29f);
        upPivot = new Vector2(.67f - upLength, -.33f + upright);
    }

    private static Vector3 Marker(CarPart part, string name) =>
        Vector3.Scale(part.transform.Find(name).localPosition, part.transform.lossyScale) / Size;

    private Vector3 World(Vector2 point) => frame.TransformPoint(side * point.x, point.y, axle);

    private void Arm(CarPart part, Vector2 pivot, Vector2 joint, Vector3 vector, Quaternion rest)
    {
        if (!part.IsAttached) return;
        Vector3 a = World(pivot) + frame.forward * (vector.x * Size);
        Quaternion basis = body.rotation;
        Quaternion turn = Quaternion.FromToRotation(basis * vector, World(joint) - a);
        part.transform.SetPositionAndRotation(a, turn * basis * rest);
        part.Slot.AdjustPose(part.transform);
    }

    internal void Pose()
    {
        if (!WishboneGeometry.Solve(upPivot, lowPivot, upLength, lowLength, upright,
                -.33f + compression, out Vector2 top, out Vector2 bottom)) return;
        Arm(upper, upPivot, top, upVector, Quaternion.identity);
        Arm(lower, lowPivot, bottom, lowVector, lowerRest);
        if (!Linked) return;
        Vector3 axis = (World(top) - World(bottom)).normalized;
        Quaternion alignment = Quaternion.FromToRotation(body.rotation * (topJoint - bottomJoint), axis);
        Quaternion rotation = Quaternion.AngleAxis(steering, axis) * alignment * body.rotation;
        hub.transform.SetPositionAndRotation(World(bottom) - rotation * (bottomJoint * Size), rotation);
        hub.Slot.AdjustPose(hub.transform);
        rotation = hub.transform.rotation;
        // Camber adjustment is outboard of the upright so neither ball joint separates.
        Quaternion wheelPose = Quaternion.AngleAxis(-side * camber, rotation * Vector3.left) * rotation;
        Vector3 bearing = hub.transform.position + rotation * (spindle * Size);
        if (link.IsAttached)
        {
            Vector3 inner = frame.TransformPoint(side*(rear?.14f:.5f),-.21f,axle-(rear?0:.24f));
            Vector3 outer = bearing + rotation * Vector3.right * (rear?0:.14f*Size);
            link.transform.position = (inner + outer) * .5f;
            link.transform.rotation = Quaternion.LookRotation(Vector3.Cross(outer-inner,frame.up),frame.up);
            link.Slot.AdjustPose(link.transform);
            link.transform.GetChild(0).localScale = new Vector3(Vector3.Distance(inner,outer)/Size,.034f,.034f);
        }
        center = bearing - wheelPose * Vector3.up * (.17f * side * Size);
        // Correct the neutral spindle BEFORE spin. A lateral edit must not make
        // the contact patch orbit the hub as the wheel rolls.
        Quaternion mirror = side < 0 ? Quaternion.Euler(180, 0, 0) : Quaternion.identity;
        Quaternion spinRotation = Quaternion.AngleAxis(-spin, Vector3.up);
        Quaternion rimPose = wheelPose;
        if (wheelSlot.layout != null)
        {
            center += wheelPose * mirror * wheelSlot.layout.offset;
            rimPose *= mirror * wheelSlot.layout.rotation * Quaternion.Inverse(mirror);
        }
        wheelForward = rimPose * Vector3.left;
        wheelSlot.transform.SetPositionAndRotation(center, rimPose * spinRotation * mirror);
        if (disc.IsAttached)
        {
            var hubCenter = bearing - wheelPose * Vector3.up * (.096f * side * Size);
            var correction = disc.Slot.layout;
            if (correction != null)
            {
                hubCenter += wheelPose * correction.offset;
                wheelPose *= correction.rotation;
            }
            disc.transform.SetPositionAndRotation(hubCenter, wheelPose * spinRotation);
        }
    }

    internal void Sample(float steer, float dt)
    {
        steering = (rear || !link.isBolted ? 0f : steer) - toe * side;
        float previous = compression;
        bool hadContact = grounded;
        grounded = false;
        load = slip = 0;
        radius = .336f * Size * Mathf.Clamp(.95f + .024f * pressure, .85f, 1.03f);
        compression = -.11f;
        if (!upper.IsAttached && !lower.IsAttached) return;
        if (Rolling)
        {
            Vector3 start = frame.TransformPoint(.85f * side, .12f, axle);
            int count = Physics.RaycastNonAlloc(start, -frame.up, hits, .9f * Size,
                Physics.DefaultRaycastLayers & ~((1<<6)|(1<<7)|(1<<8)|(1<<10)|(1<<11)), QueryTriggerInteraction.Ignore);
            float closest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = hits[i];
                if (h.distance >= closest || h.collider.transform.IsChildOf(body.transform) ||
                    h.collider.attachedRigidbody || Vector3.Dot(h.normal, frame.up) < .35f) continue;
                closest = h.distance;
                ground = h;
            }
            if (closest < float.MaxValue)
            {
                float offset = .12f - closest / Size + (radius / Size) / Mathf.Max(.7f, Vector3.Dot(ground.normal, frame.up))
                    + .33f - (spindle.z - bottomJoint.z);
                grounded = offset >= -.11f;
                compression = Mathf.Clamp(offset, -.11f, .105f);
            }
        }
        Pose();
        if (grounded)
        {
            // The spindle moves sideways as both arms turn. Correct the contact height
            // against the measured plane, including camber and the rim offset.
            float error = (radius-Vector3.Dot(center-ground.point,ground.normal)) /
                          Mathf.Max(.35f,Vector3.Dot(frame.up,ground.normal));
            if (Mathf.Abs(error)>.0005f)
            {
                compression=Mathf.Clamp(compression+error/Size,-.11f,.105f);
                Pose();
            }
        }
        else { road = "воздух"; lastSurface = null; }
        travelVelocity = grounded && hadContact ? (compression - previous) / dt : 0f;
    }

    internal void Forces(float torque, float brake, float rollForce, float wetness, float dt)
    {
        if (!Rolling) { omega = 0; return; }
        brake *= caliper.isBolted && disc.isBolted ? Mathf.Lerp(.4f, 1, caliper.condition) : 0;
        const float inertia = WheelInertia;
        float drag = .18f * omega;
        if (grounded)
        {
            float rate = rear ? 27800f : 32200f;
            float damper = (travelVelocity > 0 ? 1900f : 3100f) *
                (tuned ? damping : 1f) * Mathf.Lerp(.22f, 1, shock.condition);
            float stop = Mathf.Max(0, compression - .078f);
            float vibration = imbalance * radius * omega * omega * Mathf.Sin(spin * Mathf.Deg2Rad);
            load = Mathf.Clamp(rate * (compression + .089f + (tuned ? height : 0f)) +
                damper * travelVelocity + stop * 145000f + rollForce + vibration, 0, 21000);
            Vector3 normal = ground.normal;
            Vector3 fwd = Vector3.ProjectOnPlane(wheelForward, normal).normalized;
            Vector3 right = Vector3.Cross(normal, fwd);
            Vector3 v = body.GetPointVelocity(ground.point);
            float vx = Vector3.Dot(v, fwd), vy = Vector3.Dot(v, right);
            if (lastSurface != ground.collider || Time.time >= nextSurface) ReadSurface();
            float grip = surfaceGrip * Mathf.Lerp(1, .66f, wetness) * Mathf.Lerp(.47f, 1, Tire.condition) *
                Mathf.Clamp(1 - .19f * Mathf.Abs(pressure - 2.1f) - .025f * Mathf.Abs(camber), .23f, 1);
            // Integrate wheel torque in small steps to avoid reversing wheel slip at low speed.
            const int steps = 8;
            float h = dt / steps;
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < steps; i++)
            {
                omega = Mathf.MoveTowards(omega + (torque - drag) * h / inertia, 0, brake * h / inertia);
                float diff = radius * omega - vx;
                slip = diff / Mathf.Max(2, Mathf.Abs(vx));
                float fx = Mathf.Clamp(slip * load * 9f, -Mathf.Abs(diff) * inertia / (radius * radius * h),
                    Mathf.Abs(diff) * inertia / (radius * radius * h));
                float fy = Mathf.Clamp(-vy * load * 6f / Mathf.Max(3, Mathf.Abs(vx)), -Mathf.Abs(vy) * 6500, Mathf.Abs(vy) * 6500);
                Vector2 force = Vector2.ClampMagnitude(new Vector2(fx, fy), grip * load);
                sum += force;
                omega -= force.x * radius * h / inertia;
            }
            sum /= steps;
            body.AddForceAtPosition(normal * load + fwd * sum.x + right * sum.y, ground.point);
            Tire.condition = Mathf.Max(0, Tire.condition - dt * load *
                (Mathf.Abs(slip * vx) + Mathf.Abs(vy) + Mathf.Abs(vx) * .03f) * 1e-8f);
        }
        else omega = Mathf.MoveTowards(omega + (torque - drag) * dt / inertia, 0, brake * dt / inertia);
        spin = Mathf.Repeat(spin + omega * dt * Mathf.Rad2Deg, 360f);
    }

    private void ReadSurface()
    {
        lastSurface = ground.collider;
        nextSurface = Time.time + .25f;
        string surface = lastSurface.name.ToLowerInvariant();
        if (lastSurface is TerrainCollider tc && tc.terrainData)
        {
            TerrainData data = tc.terrainData;
            Vector3 p = ground.point - tc.transform.position;
            int x = Mathf.Clamp((int)(data.alphamapWidth * p.x / data.size.x), 0, data.alphamapWidth - 1);
            int y = Mathf.Clamp((int)(data.alphamapHeight * p.z / data.size.z), 0, data.alphamapHeight - 1);
            if (data.alphamapLayers > 0)
            {
                float[,,] weights = data.GetAlphamaps(x, y, 1, 1);
                int best = 0;
                for (int i = 1; i < weights.GetLength(2); i++)
                    if (weights[0,0,i] > weights[0,0,best]) best = i;
                TerrainLayer layer = data.terrainLayers[best];
                if (layer) surface = layer.name.ToLowerInvariant();
            }
        }
        bool grass = surface.Contains("grass") || surface.Contains("трав");
        bool dirt = surface.Contains("dirt") || surface.Contains("gravel") || surface.Contains("ground") ||
                    surface.Contains("soil") || surface.Contains("грунт") || surface.Contains("terrain");
        road = grass ? "трава" : dirt ? "грунт" : "асфальт";
        surfaceGrip = grass ? .49f : dirt ? .69f : 1.03f;
    }
}
