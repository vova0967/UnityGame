using UnityEngine;
using Topic = VillageChapter.Topic;

public sealed partial class VillageJourney
{
    static readonly string[] Tabs = {
        "Дедово письмо", "Уговор с Борисом", "Линия электропередачи", "Старая дорога",
        "Новые соседи", "Продукты", "Автозапчасти", "Стройматериалы",
        "Лавка Петровича", "Подработка", "Рейс на УАЗике", "Эвакуация"
    };
    static readonly string[] Places = {
        "", "Раздолькино", "Гнетыши · платформа", "Дом дедушки и бабушки", "Калитка Бориса",
        "Баба Тамара", "Лавка Петровича", "Подстанция", "Опора ЛЭП", "Бурелом",
        "Чёрный ручей", "Насыпь", "Соседний дом", "Marussia"
    };
    static readonly Color Ink = new Color(.075f, .103f, .108f, .96f);
    static readonly Color Amber = new Color(1, .79f, .44f);
    static readonly Color Sage = new Color(.69f, .87f, .79f);
    GUIStyle text, small, heading;

    string Guide(VillagePage page)
    {
        if (!started) return "Не та остановка   /   Начать историю";
        if (Aboard && !vehicle.IsStopped)
        {
            bool inbound = rail.FacingStart == (vehicle.Direction == RailwayDraisineVehicle.TravelDirection.Forward);
            float along = rail.CurrentSpline == main ? rail.DistanceOnSpline : junction.JunctionDistance + rail.DistanceOnSpline;
            if (rail.CurrentSpline != branch && (rail.CurrentSpline != main || rail.DistanceOnSpline > junction.JunctionDistance))
                return "Боковая ветка · остановись и включи реверс X";
            return (inbound ? "Гнетыши  " : "Раздолькино  ") +
                Mathf.RoundToInt(inbound ? along : branchEnd + junction.JunctionDistance - along) +
                " м   /   " + vehicle.SpeedKmh.ToString("F0") + " км/ч   /   Пробел — тормоз";
        }
        if (Aboard && !open)
            return (AtMarket || AtHalt ? "T — в сторону выезда   " : "") + "R — мотор   W/S — ход   E — выйти";
        if (page.Place == VillagePlace.None) return page.Title;
        Vector3 target = Point(page.Place);
        string name = Places[(int)page.Place];
        if (!Arrived && !Aboard && page.Place == VillagePlace.Halt)
        { target = vehicle.transform.position; name = "Дрезина · E"; }
        Vector3 view = Vector3.ProjectOnPlane(rider.transform.forward, Vector3.up);
        float angle = Vector3.SignedAngle(view, Vector3.ProjectOnPlane(target - player.transform.position, Vector3.up), Vector3.up);
        string direction = Mathf.Abs(angle) > 150 ? "сзади" : angle > 15 ? "справа" : angle < -15 ? "слева" : "прямо";
        return name + "   /   " + Mathf.RoundToInt(Distance(target)) + " м   " + direction;
    }

    static void Fill(float x, float y, float w, float h, Color color)
    {
        var prior = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
        GUI.color = prior;
    }

    static void Label(float x, float y, float w, float h, string value, GUIStyle style, Color color)
    {
        style.normal.textColor = color;
        GUI.Label(new Rect(x, y, w, h), value, style);
    }

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || !CanUse) return;
        if (text == null)
        {
            text = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true, richText = false };
            small = new GUIStyle(text) { fontSize = 15 };
            heading = new GUIStyle(text) { fontSize = 21, fontStyle = FontStyle.Bold };
        }
        var page = Page;
        bool notice = Time.unscaledTime < until;
        var previous = GUI.matrix;
        float scale = Mathf.Min(1f, Screen.width / 930f, Screen.height / 565f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
        if (!open)
        {
            float x = (Screen.width / scale - 572) * .5f;
            Fill(x, 8, 572, 34, Ink);
            Label(x + 12, 13, 552, 26, notice ? message : "Tab  /  " + Guide(page), small, notice ? Amber : Sage);
            GUI.matrix = previous;
            return;
        }
        GUI.BeginGroup(new Rect((Screen.width / scale - 888) * .5f, (Screen.height / scale - 520) * .5f, 888, 520));
        Fill(0, 0, 888, 520, Ink);
        Fill(0, 0, 888, 3, Amber);
        Label(22, 16, 400, 34, "Путевой журнал", heading, Amber);
        var wallet = PlayerMoneySystem.Instance;
        Label(528, 20, 350, 25, (wallet ? wallet.Balance + " руб." : "") + "       ↑ ↓   раздел      Tab   закрыть", small, Sage);
        int row = 0;
        for (int i = 0; i < Tabs.Length; i++)
        {
            if (!Visible((Topic)i)) continue;
            float y = 62 + row++ * 33;
            if (i == (int)topic) Fill(14, y, 223, 31, new Color(.21f, .29f, .28f));
            Label(22, y + 3, 212, 27, Tabs[i], small, i == (int)topic ? Amber : Color.white);
        }
        Label(265, 63, 605, 38, page.Title, heading, Color.white);
        int items = VillageChapter.Items(topic);
        if (items > 1) Label(699, 69, 175, 28, "← →   Товар  " + (item + 1) + " / " + items, small, Amber);
        Label(265, 110, 585, 205, page.Text, text, Color.white);
        if (started && !readIntro)
        {
            Label(265, 320, 595, 32, Guide(page), text, Sage);
            Label(265, 354, 592, 51, "Груз   /   " + Inventory(), small, Color.white);
        }
        Label(265, 414, 600, 48, readIntro ? "Enter   /   Достать ключ из-под сиденья" : page.Button == null ? "Tab   /   Вернуться к игре" :
            "Enter   /   " + page.Button + (page.Price > 0 ? "   ·   " + page.Price + " руб." : ""), text, Amber);
        Label(22, 477, 854, 36, notice ? message : readIntro ? "Раздолькино   /   Конечная автобуса" : !started ? "Tab   /   Остаться в свободном режиме" :
            "Гнетыши     •     Свет " + (state.Has(VillageEvent.Power) ? "есть" : "отключён") +
            "     •     Дорога " + (state.Has(VillageEvent.Road) ? "открыта" : "закрыта") +
            "     •     Жителей " + (state.Has(VillageEvent.Family) ? 6 : 3), small, notice ? Amber : Sage);
        GUI.EndGroup();
        GUI.matrix = previous;
    }

    string Inventory()
    {
        string list = "";
        if (state.Has(VillageEvent.Bottle)) list += "водка · ";
        if (state.Has(VillageEvent.Keys)) list += "ключи УАЗа · ";
        if (state.Has(VillageEvent.Pulley)) list += "блок · ";
        if (state.Has(VillageEvent.Cable)) list += "провод · ";
        if (state.Has(VillageEvent.Timber)) list += "брус и труба · ";
        if (state.Has(VillageEvent.Gravel)) list += "щебень · ";
        if (state.Has(VillageEvent.Roof)) list += "кровля · ";
        return list.Length == 0 ? "пусто" : list.Substring(0, list.Length - 3);
    }
}
