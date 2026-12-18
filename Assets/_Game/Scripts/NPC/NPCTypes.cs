using System;

[Flags]
public enum NPCWeekdayMask
{
    None = 0,
    Monday = 1 << 0,
    Tuesday = 1 << 1,
    Wednesday = 1 << 2,
    Thursday = 1 << 3,
    Friday = 1 << 4,
    Saturday = 1 << 5,
    Sunday = 1 << 6,

    Weekdays =
        Monday |
        Tuesday |
        Wednesday |
        Thursday |
        Friday,

    Weekend =
        Saturday |
        Sunday,

    EveryDay =
        Weekdays |
        Weekend
}

public enum NPCActivityKind
{
    Idle = 0,
    Sleep = 1,
    Work = 2,
    ShopWork = 3,
    Eat = 4,
    Leisure = 5,
    Wander = 6,
    Travel = 7,
    Custom = 100
}

public enum NPCBrainState
{
    Disabled = 0,
    NoSchedule = 1,
    WaitingForPoint = 2,
    Travelling = 3,
    AtActivity = 4,
    Reacting = 5
}
