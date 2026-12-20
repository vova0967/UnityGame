using System;

// Only completed events go into the save. The next page, its price and the
// location of the work are derived again on every visit.
[Flags]
internal enum VillageEvent
{
    None = 0, Arrived = 1, Home = 2, Bottle = 4, Boris = 8, Keys = 16,
    Tamara = 32, Survey = 64, Cable = 128, Line = 256, Power = 512,
    Pulley = 1024, Timber = 2048, Gravel = 4096, Trees = 8192,
    Crossing = 16384, Road = 32768, Roof = 65536, House = 131072,
    Notice = 262144, Family = 524288
}

internal enum VillagePlace
{
    None, Market, Halt, Home, Boris, Tamara, Shop, Substation, Pole,
    Windfall, Creek, Washout, EmptyHouse, Car
}

internal enum VillageAction { Read, Start, Work, Lunch, Shift, Ride, Refuel, Winch }

internal readonly struct VillagePage
{
    public readonly string Title, Text, Button;
    public readonly VillagePlace Place;
    public readonly VillageAction Action;
    public readonly VillageEvent Grant, Consume;
    public readonly int Price;

    public VillagePage(string title, string text, VillagePlace place = VillagePlace.None,
        string button = null, VillageEvent grant = 0, int price = 0, VillageEvent consume = 0,
        VillageAction action = VillageAction.Read)
    {
        Title = title;
        Text = text;
        Place = place;
        Button = button;
        Grant = grant;
        Price = price;
        Consume = consume;
        Action = grant != 0 ? VillageAction.Work : action;
    }
}

internal static class VillageChapter
{
    public enum Topic { Letter, Boris, Power, Road, Neighbours, Food, Parts, Building, Shop, Freight, Uaz, Rescue, Count }
    public static bool Has(this VillageEvent state, VillageEvent flags) => (state & flags) == flags;

    public static int Items(Topic topic) => topic == Topic.Building ? 4 :
        topic == Topic.Food || topic == Topic.Parts ? 2 : 1;

    public static VillagePage Page(Topic topic, VillageEvent s, bool started, bool inTown, int item = 0)
    {
        if (!started)
            return new VillagePage("Не та остановка",
                "На билете — Раздолькино. Автобус уехал, а я всё стою с дедовым письмом. Спрашиваю у женщины с бидоном, далеко ли до их дома.\n\n" +
                "«Да ты, милый, деревней ошибся! Твои в Гнетышах, за тайгой. Дорогу ещё в паводок смыло. Видишь дрезину? Дед сам собрал. Ключ под сиденьем».",
                VillagePlace.None, "Начать главу на станции Раздолькино", action: VillageAction.Start);

        bool arrived = s.Has(VillageEvent.Arrived);
        if (!arrived && topic == Topic.Letter)
            return new VillagePage("По дедовой узкоколейке",
                "На обороте письма карандашом нарисованы две стрелки. Дед приписал: «Держись главного пути до самого упора. В Гнетышах остановись, дальше пешком».\n\n" +
                "Пока стоишь в Раздолькино, можно закупить груз. В дороге закрой журнал. R — мотор, W и S — регулятор, пробел — тормоз, E — сесть или выйти.",
                VillagePlace.Halt);

        switch (topic)
        {
            case Topic.Letter:
                if (!s.Has(VillageEvent.Home))
                    return new VillagePage("Три дымка над тайгой",
                        "Гнетыши. На всей улице дымят три трубы. У Петровича лавка, у Бориса во дворе старая «Буханка», а у бабы Тамары на окне керосиновая лампа.\n\n" +
                        "На конверте знакомый почерк бабушки: «Ключ от дома в жестянке, где раньше хранили пуговицы».",
                        VillagePlace.Home, "Открыть дом и заглянуть в гараж", VillageEvent.Home);
                return new VillagePage("Наследство",
                    "В гараже — разобранная Marussia. На верстаке записка: «Заведёшь — прокати бабушку до станции. Я ей обещал».\n\n" +
                    "Ключи от дома у меня. На обороте — два имени. Борис поможет с дорогой, баба Тамара — со светом.",
                    VillagePlace.Home);
            case Topic.Boris:
                if (!s.Has(VillageEvent.Boris))
                    return new VillagePage("Борис  /  Ключ в замке",
                        "Из-за калитки тянет перегаром. «Тебе „Буханка“ нужна? В грязи она как дома. Дед твой лебёдку ставил. Принеси бутылку водки из Раздолькино — разрешу ездить. Только машина моя, уговор?»",
                        VillagePlace.Boris, "Поговорить с Борисом (Y)", VillageEvent.Boris);
                if (s.Has(VillageEvent.Keys))
                    return new VillagePage("Борис  /  Можно ехать",
                        "«На просеке ступай по колее. Завал бери с блоком. А увязнешь на своей — оставь её, выходи на твёрдое и тяни оттуда».\n\n«Буханка» доступна для расчистки, эвакуации и поездок по восстановленной дороге.");
                if (!s.Has(VillageEvent.Bottle)) return Bottle();
                return new VillagePage("Борис  /  Уговор",
                    "«А я думал, забудешь. Ключ в замке. Только трос после дела смотай, а то зимой встанет колом».",
                    VillagePlace.Boris, "Отдать бутылку и получить разрешение на поездки", VillageEvent.Keys, 0, VillageEvent.Bottle);
            case Topic.Power:
                if (!s.Has(VillageEvent.Tamara))
                    return new VillagePage("Баба Тамара  /  Последняя свечка",
                        "«В ту ночь сосна упала. По всей улице разом погасло. Вот уже год керосин из Раздолькино вожу. Сходи на подстанцию, там в журнале обходчик место обрыва отметил».",
                        VillagePlace.Tamara, "Забрать у Тамары схему линии", VillageEvent.Tamara);
                if (!s.Has(VillageEvent.Survey))
                    return new VillagePage("Линия на Гнетыши",
                        "Из журнала обходчика: «Посёлок отключён. Обрыв на опоре за околицей. Для бригады нужны провод и изоляторы».",
                        VillagePlace.Substation, "Оформить заявку на ремонт", VillageEvent.Survey);
                if (!s.Has(VillageEvent.Cable) && !s.Has(VillageEvent.Line)) return Cable();
                if (!s.Has(VillageEvent.Line))
                    return new VillagePage("Опора за околицей",
                        "Катушка приехала. Бригада на месте, просит подвезти провод и коробку изоляторов к просеке.",
                        VillagePlace.Pole, "Передать материалы бригаде", VillageEvent.Line, 0, VillageEvent.Cable);
                if (!s.Has(VillageEvent.Power))
                    return new VillagePage("Проверка линии", "Мастер расписался за ремонт. Осталось дождаться проверки и подачи напряжения на подстанции.",
                        VillagePlace.Substation, "Принять работу и вернуть свет", VillageEvent.Power);
                return new VillagePage("Свет в окне", "«Ты бы видел, как Петрович обрадовался. Включил холодильник, а сам сидит и слушает, как гудит». — Тамара");
            case Topic.Road:
                if (!s.Has(VillageEvent.Keys))
                    return new VillagePage("Старая дорога", "За деревней лес лёг поперёк дороги. Дальше размыло переправу и насыпь. Сначала договорись с Борисом о «Буханке» с лебёдкой.", VillagePlace.Boris);
                if (!s.Has(VillageEvent.Trees))
                {
                    if (!s.Has(VillageEvent.Pulley)) return Pulley();
                    return new VillagePage("01  /  Бурелом", "За поворотом раскисла колея, но «Буханка» прошла. Блок лебёдки пригодится для тяжёлых стволов. Вытащим их на обочину.",
                        VillagePlace.Windfall, "Растащить завал лебёдкой", VillageEvent.Trees);
                }
                if (!s.Has(VillageEvent.Crossing))
                {
                    if (!s.Has(VillageEvent.Timber)) return Timber();
                    return new VillagePage("02  /  Чёрный ручей", "Вода унесла старый настил. Закажем укладку трубы и укрепление берегов.",
                        VillagePlace.Creek, "Сдать трубу и брус на переправу", VillageEvent.Crossing, 0, VillageEvent.Timber);
                }
                if (!s.Has(VillageEvent.Road))
                {
                    if (!s.Has(VillageEvent.Gravel)) return Gravel();
                    return new VillagePage("03  /  Размытая насыпь", "Осталась колея у поворота на Раздолькино. Самосвалы ждут на сухой стороне.",
                        VillagePlace.Washout, "Принять щебень и открыть проезд", VillageEvent.Road, 0, VillageEvent.Gravel);
                }
                return new VillagePage("Дорога открыта", "До Раздолькино снова можно доехать на «Буханке». Рейсы отправляются с обеих станций. Пора подыскать соседей.");
            case Topic.Neighbours:
                if (!s.Has(VillageEvent.Home | VillageEvent.Power | VillageEvent.Road))
                    return new VillagePage("Чтобы деревня жила", "Тамара бережёт ключи от соседнего дома. У её дочки двое детей. Они бы вернулись, будь здесь свет и дорога.\n\nСначала открой родной дом, восстанови линию и проезд.");
                if (!s.Has(VillageEvent.House))
                {
                    if (!s.Has(VillageEvent.Roof))
                        return Roof();
                    return new VillagePage("Пустой дом", "Дом проветрили. Осталось залатать крышу и вставить выбитые стёкла.",
                        VillagePlace.EmptyHouse, "Закончить ремонт дома", VillageEvent.House, 0, VillageEvent.Roof);
                }
                if (!s.Has(VillageEvent.Notice))
                    return new VillagePage("Письмо из Гнетышей", "Тамара просит передать с автобусом письмо дочке. В конверте — ключ и фотография освещённых окон.",
                        VillagePlace.Market, "Передать письмо водителю", VillageEvent.Notice);
                if (!s.Has(VillageEvent.Family))
                    return new VillagePage("Первый рейс", "Из Раздолькино приехала семья с двумя ребятишками. Тамара машет с крыльца.",
                        VillagePlace.EmptyHouse, "Помочь занести вещи", VillageEvent.Family);
                return new VillagePage("Четвёртый дымок", "На верёвке у соседей сохнут детские варежки. Теперь в Гнетышах шесть жителей, не считая меня. Дед, кажется, ты этого и хотел.");
            case Topic.Food:
                if (item == 0) return !s.Has(VillageEvent.Bottle) && !s.Has(VillageEvent.Keys) ? Bottle() :
                    new VillagePage("Продукты", "Последнюю бутылку уже продали. Остались пирожки и чай.");
                return Lunch(true);
            case Topic.Parts:
                if (item == 0) return !s.Has(VillageEvent.Pulley) ? Pulley() :
                    new VillagePage("Автозапчасти", "Блок с серьгой уже в комплекте лебёдки.");
                return new VillagePage("Автозапчасти", "Для поездок между станциями можно пополнить бак дрезины.", VillagePlace.Market,
                    "Купить 2 л бензина для дрезины", price: 12, action: VillageAction.Refuel);
            case Topic.Building:
                VillagePage order;
                bool used;
                switch (item)
                {
                    case 0: order = Cable(); used = s.Has(VillageEvent.Line); break;
                    case 1: order = Timber(); used = s.Has(VillageEvent.Crossing); break;
                    case 2: order = Gravel(); used = s.Has(VillageEvent.Road); break;
                    default: order = Roof(); used = s.Has(VillageEvent.House); break;
                }
                return used || s.Has(order.Grant) ? new VillagePage(order.Title, order.Text + " Заказ уже получен.") : order;
            case Topic.Shop: return Lunch(false);
            case Topic.Freight:
                return new VillagePage("Подработка на станции", "Грузчики ищут сменщика. Час разгрузки — 40 руб. Забрать плату можно сразу.",
                    inTown ? VillagePlace.Market : VillagePlace.Halt, "Разгрузить вагон  /  +40 руб.", action: VillageAction.Shift);
            case Topic.Uaz:
                if (!s.Has(VillageEvent.Road)) return new VillagePage("Между деревнями", "Пока не восстановлена насыпь, через тайгу идёт только дрезина. Для проезда на «Буханке» закончи все три участка дороги.");
                return new VillagePage("Рейс на «Буханке»", "Дрезина останется у платформы. Поездка по старой дороге займёт полчаса.",
                    inTown ? VillagePlace.Market : VillagePlace.Halt, inTown ? "В Гнетыши" : "В Раздолькино", action: VillageAction.Ride);
            default:
                if (!s.Has(VillageEvent.Keys)) return new VillagePage("Эвакуация", "Сначала получи у Бориса ключи от «Буханки».");
                return new VillagePage("Лебёдка «Буханки»", "Заглуши Marussia, выйди и отойди на 6–24 м в сторону твёрдой земли. Трос потянет кузов к выбранной точке. Повторное нажатие отпустит трос.",
                    VillagePlace.Car, "Включить или отпустить лебёдку", action: VillageAction.Winch);
        }
    }

    static VillagePage Bottle() => new VillagePage("Продукты  /  Раздолькино", "На нижней полке осталась бутылка с выцветшей этикеткой. Продавщица сразу спрашивает: «Опять для Бориса?»",
        VillagePlace.Market, "Взять бутылку водки", VillageEvent.Bottle, 20);
    static VillagePage Pulley() => new VillagePage("Автозапчасти  /  Раздолькино", "Для завала нужен усиленный блок с серьгой под трос «Буханки».",
        VillagePlace.Market, "Купить блок лебёдки", VillageEvent.Pulley, 35);
    static VillagePage Cable() => new VillagePage("Стройматериалы  /  Раздолькино", "Комплект для ремонта линии на Гнетыши.",
        VillagePlace.Market, "Заказать провод и изоляторы", VillageEvent.Cable, 55);
    static VillagePage Timber() => new VillagePage("Стройматериалы  /  Раздолькино", "Со склада отправят брус и водопропускную трубу к ручью.",
        VillagePlace.Market, "Оплатить трубу и брус", VillageEvent.Timber, 75);
    static VillagePage Roof() => new VillagePage("Стройматериалы  /  Раздолькино", "У печки сухо, зато над детской течёт. На складе отложили кровельное железо и доски для соседнего дома.",
        VillagePlace.Market, "Забрать кровлю и доски", VillageEvent.Roof, 65);
    static VillagePage Gravel() => new VillagePage("Стройматериалы  /  Раздолькино", "Две машины щебня для восстановления насыпи.",
        VillagePlace.Market, "Оплатить доставку щебня", VillageEvent.Gravel, 90);
    static VillagePage Lunch(bool town) => new VillagePage(town ? "Продукты" : "Лавка Петровича",
        town ? "Горячие пирожки и чай у автобусной остановки." : "«Бери хлеб, консервы и воду. С запчастями и стройкой — в Раздолькино, у меня только самое необходимое».",
        town ? VillagePlace.Market : VillagePlace.Shop, "Поесть и попить", price: town ? 5 : 7, action: VillageAction.Lunch);
}
