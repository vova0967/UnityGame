using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

public sealed partial class MarussiaGarage
{
    internal bool CanWinch => chassis && !chassis.isKinematic && !driving && !running && !starter && !stands;
}

public sealed partial class VillageJourney
{
    // Points in title 3. The platform locations come from the actual track,
    // the doorsteps use the same coordinates as MarussiaService.
    Vector3 Point(VillagePlace place)
    {
        switch (place)
        {
            case VillagePlace.Market: return market;
            case VillagePlace.Halt: return halt;
            case VillagePlace.Home: return new Vector3(535, 61, 469);
            case VillagePlace.Boris: return boris ? boris.transform.position : new Vector3(416, 61, 460);
            case VillagePlace.Tamara: return new Vector3(450, 61, 473);
            case VillagePlace.Shop: return garage && garage.checkout ? garage.checkout.position : new Vector3(541, 60, 471);
            case VillagePlace.Substation: return substation;
            case VillagePlace.Pole: return new Vector3(485, 60, 419);
            case VillagePlace.Windfall: return Vector3.Lerp(Point(VillagePlace.Home), market, .24f);
            case VillagePlace.Creek: return Vector3.Lerp(Point(VillagePlace.Home), market, .51f);
            case VillagePlace.Washout: return Vector3.Lerp(Point(VillagePlace.Home), market, .77f);
            case VillagePlace.EmptyHouse: return new Vector3(510, 60, 447);
            case VillagePlace.Car: return garage && garage.chassis ? garage.chassis.worldCenterOfMass : player.transform.position;
            default: return player.transform.position;
        }
    }

    float Distance(Vector3 point)
    {
        Vector3 v = point - player.transform.position;
        v.y = 0;
        return v.magnitude;
    }

    bool Near(VillagePlace place)
    {
        float radius = 7;
        if (place == VillagePlace.Halt) radius = 18;
        // The last storefront is 20 metres south of the buffer stop.
        if (place == VillagePlace.Market) radius = 24;
        if (place == VillagePlace.Substation) radius = 14;
        return Distance(Point(place)) <= radius;
    }

    void SupplyPower()
    {
        AddLamp(Point(VillagePlace.Home) + Vector3.up * 2);
        AddLamp(Point(VillagePlace.Shop) + Vector3.up * 2);
    }

    void AddLamp(Vector3 position)
    {
        var lamp = new GameObject("Гнетыши • свет в окне");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lamp, gameObject.scene);
        lamp.transform.position = position;
        var light = lamp.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, .72f, .43f);
        light.range = 6;
        light.shadows = LightShadows.None;
        if (!lamp.GetComponent<HDAdditionalLightData>()) lamp.AddComponent<HDAdditionalLightData>();
        light.intensity = 100;
    }

    void TravelByRoad()
    {
        if (Aboard) { Tell("Сначала выйди из дрезины."); return; }
        var controller = player.controller;
        if (!controller || !controller.enabled) { Tell("Выйди из транспорта."); return; }
        Vector3 stop = InTown ? halt : market;
        // Never place the player inside the cart, a wall or a tree.
        for (int i = 0; i < 12; i++)
        {
            Vector3 start = stop + Quaternion.Euler(0, i * 30, 0) * Vector3.right * 6 + Vector3.up * 4;
            if (!Physics.Raycast(start, Vector3.down, out var ground, 10, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) || ground.normal.y < .8f ||
                !(ground.collider is TerrainCollider)) continue;
            Vector3 feet = ground.point + Vector3.up * .12f;
            float r = controller.radius + .08f;
            if (Physics.CheckCapsule(feet + Vector3.up * r, feet + Vector3.up * (2.1f - r), r,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            controller.enabled = false;
            player.transform.position = feet + Vector3.up * (controller.height * .5f - controller.center.y);
            controller.enabled = true;
            if (GameTimeSystem.Instance) GameTimeSystem.Instance.AdvanceHours(.5f);
            open = false;
            Tell(InTown ? "Раздолькино   /   Автостанция" : "Гнетыши   /   Старая дорога");
            return;
        }
        Tell("У станции нет свободного места для высадки.");
    }

    Vector3 anchor;
    float pullUntil;

    void ToggleWinch()
    {
        if (pullUntil > Time.time) { pullUntil = 0; Tell("Трос отпущен."); return; }
        if (Aboard || !garage || !garage.CanWinch || garage.chassis.linearVelocity.magnitude > .5f)
        { Tell("Выйди из транспорта. Машина должна стоять без опор, с выключенным мотором."); return; }
        float distance = Distance(garage.chassis.worldCenterOfMass);
        if (distance < 6 || distance > 24)
        { Tell("Встань в 6–24 м от Marussia."); return; }
        anchor = player.transform.position;
        pullUntil = Time.time + 12;
        Tell("Трос натянут. Отойди с пути машины.");
    }

    void FixedUpdate()
    {
        if (pullUntil <= Time.time) return;
        if (!garage || !garage.CanWinch || !CanUse || Aboard) { pullUntil = 0; return; }
        Rigidbody body = garage.chassis;
        Vector3 delta = Vector3.ProjectOnPlane(anchor - body.worldCenterOfMass, Vector3.up);
        if (delta.magnitude <= 4 || delta.magnitude > 25 ||
            Distance(body.worldCenterOfMass) < 4 || body.linearVelocity.magnitude > 3)
        { pullUntil = 0; Tell("Лебёдка остановлена."); return; }
        Vector3 direction = delta.normalized;
        float pull = Mathf.Clamp01((1.7f - Vector3.Dot(body.linearVelocity, direction)) * 2);
        body.AddForce(direction * (12000f * pull), ForceMode.Force);
    }
}
