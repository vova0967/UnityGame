using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace CityBuilder
{
    public sealed class BuildPanel : MonoBehaviour
    {
        public WorldGrid grid;
        public Camera worldCamera;
        public BuildingCatalog catalog;
        public Material validMaterial, invalidMaterial;

        Font font;
        RectTransform list;
        ScrollRect scroll;
        Text categoryLabel, starterProgressText;
        RectTransform topBarRoot, toggle, gameMenuRoot, stockButton, categoryPicker;
        bool stockDialog;
        float hudHeight=MobileUI.RowHeight;
        public static float HudHeight=>active?active.hudHeight:MobileUI.RowHeight;
        public static float HudScreenHeight=>active&&active.canvas?active.hudHeight*active.canvas.scaleFactor:MobileUI.RowHeight;
        public static float CatalogueScreenWidth=>active&&active.canvas&&CatalogueVisible?(active.panelWidth*active.catalogueSlide+MenuButtonSize)*active.canvas.scaleFactor:0f;
        Canvas canvas;
        static BuildPanel active;
        public static bool CatalogueVisible=>active&&active.catalogueSlide>.001f;
        public static bool BlocksWorldInput=>PointerUI.ModalReleaseConsumed||active&&((active.infoOverlay&&active.infoOverlay.gameObject.activeInHierarchy));
        Text feedbackText, buildToggleLabel; Image buildToggleIcon; RectTransform feedbackRoot; float feedbackUntil;

        Text goldText, woodText, stoneText, ironText, griffinText, foodText, waterText, residentsText, placesText;
        
        
        Text calendarText;
        bool calendarDialog;
        float nextCalendarDetails;
        
        Image[] tickCells;
        RectTransform hudContent, tickRoot;
        readonly RectTransform[] resourceItems = new RectTransform[9],resourceIcons=new RectTransform[9];
        readonly Text[] resourceValues = new Text[9];
        CanvasGroup catalogueVisibility;
        bool catalogueOpen = false, hudLayoutDirty = true;
        Rect lastSafeArea;
        Vector2 lastScreenSize, lastParentSize;

        readonly List<BuildingDefinition> definitions = new List<BuildingDefinition>();
        sealed class CatalogueCard
        {
            public BuildingDefinition Definition;
            public Image Handle;
            public Text Limit,Duration;
            public readonly List<(string id, int amount, Text label)> Costs = new List<(string, int, Text)>();
        }
        readonly List<CatalogueCard> cards = new List<CatalogueCard>();
        RectTransform infoOverlay, infoDialog;
        Text infoTitle, infoDetails;
        ScrollRect infoScroll; RectTransform infoBody;
        Texture2D buildingAtlas;
        float catalogueSlide = 0f, panelWidth = Width, safeRight, safeTop, safeBottom;
        const float SlideSeconds = .23f;
        internal static readonly string[] ThumbnailIds = { "barracks", "bench", "clinic", "farm", "flowerbed", "forester", "griffin_mine", "griffin_press", "house", "iron_mine", "iron_smelter", "lumberjack", "outpost", "palisade", "road", "statue", "stonecutter", "treasury", "warehouse", "watchtower", "wolf_pit", "wooden_gate", "worker_hut" };
        int categoryIndex;
        int lastStarterCount = -1, lastBuildingCount = -1, lastHallLevel=-1;
        bool lastStartupComplete;
        GameObject previousCategory, nextCategory;

        const float Width = 352f;
        const float CardHeight = 174f;
        const float TopBarHeight = MobileUI.RowHeight;
        float MenuTopOffset => hudHeight;
        const float MenuButtonSize = MobileUI.MenuSize;
        const float HudIconSize = 30f;
        const int HudFontSize = 24;
        const float IconValueGap = 2f;
        const float HudEdgePadding = 6f;
        const float TickCellWidth = 15f, TickCellHeight = 24f, TickCellGap = 2f, TickPadding = 4f;
        const float TickBarWidth = 12f * TickCellWidth + 11f * TickCellGap + 2f * TickPadding;
        static readonly string[] ShortCategories = { "Все", "Жильё", "Производство", "Услуги", "Досуг", "Декор", "Управление", "Оборона", "Дороги" };
        static readonly string[] Categories = { "Все постройки", "Жилые", "Производство", "Услуги и здоровье", "Развлечения", "Украшения", "Администрация", "Укрепления", "Дороги" };
        static readonly Color BarColor = MobileUI.Panel;
        static readonly Color ButtonColor = MobileUI.Action;
        static readonly Color TickDoneColor = new Color(1f, .53f, .15f, 1f);
        static readonly Color TickBaseColor = MobileUI.Panel;
        static readonly Color TickLastBaseColor = new Color(.45f, .18f, .18f, 1f);
        static readonly Color TickLastDoneColor = new Color(.86f, .30f, .30f, 1f);

        internal enum ResourceIconKind { Gold, Wood, Stone, Iron, Griffin, Food, Residents, Housing, Clock, Ore, Powder, Wool, Fabric, Clothing, Planks, StoneBlocks, Grain, Flour, Bread, Tools, Weapons, Armor, Water, Meat }

        void Start()
        {
            if (!grid || !worldCamera || !grid.Ready)
            {
                Debug.LogError("BuildPanel: missing world or camera.", this);
                enabled = false;
                return;
            }

            active=this;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
#if ENABLE_INPUT_SYSTEM
            if (EventSystem.current && EventSystem.current.TryGetComponent<InputSystemUIInputModule>(out var input))
                if (input.actionsAsset == null || input.point == null || input.point.action == null || input.leftClick == null || input.leftClick.action == null)
                    input.AssignDefaultActions();
#endif
            var panel = (RectTransform)transform;
            canvas = GetComponentInParent<Canvas>();
            if (canvas && canvas.TryGetComponent<CanvasScaler>(out var scaler))
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = Application.isMobilePlatform ? new Vector2(1190, 670) : new Vector2(1600, 900);
                scaler.matchWidthOrHeight = .50f;
                if(EventSystem.current)EventSystem.current.pixelDragThreshold=Mathf.RoundToInt(PointerUI.DragThresholdPixels);
            }

            CameraRotationControls.Ensure(canvas, worldCamera);
            WallExtensionControls.Ensure(grid, worldCamera);
            NatureContextUI.Ensure(canvas, grid, worldCamera);

            panel.anchorMin = new Vector2(1, 0);
            panel.anchorMax = new Vector2(1, 1);
            panel.pivot = new Vector2(1, .5f);
            // Keep the catalogue directly beneath the HUD.
            panel.offsetMin = new Vector2(-Width, 0);
            panel.offsetMax = new Vector2(0, -MenuTopOffset);
            var bg = GetComponent<Image>();
            if (!bg) bg = gameObject.AddComponent<Image>();
            bg.color = BarColor;
            bg.raycastTarget = true;
            catalogueVisibility = GetComponent<CanvasGroup>();
            if (!catalogueVisibility) catalogueVisibility = gameObject.AddComponent<CanvasGroup>();
            SetCatalogueVisible(false);
            // Keep this component active so the HUD and slide animation still update.
            ApplyCataloguePosition();
            buildingAtlas = Resources.Load<Texture2D>("BuildingCardAtlas");

            var categories = Make("Categories", panel);
            Stretch(categories, new Vector2(0, 1), Vector2.one, new Vector2(6, -52), new Vector2(-6, -4));
            var previous = Make("Previous", categories);
            Stretch(previous, Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(48, 0));
            MakeButton(previous, "‹", 38, () => ChangeCategory(-1));
            previousCategory = previous.gameObject;

            var next = Make("Next", categories);
            Stretch(next, new Vector2(1, 0), Vector2.one, new Vector2(-48, 0), Vector2.zero);
            MakeButton(next, "›", 38, () => ChangeCategory(1));
            nextCategory = next.gameObject;

            var cat = Make("Current", categories);
            Stretch(cat, Vector2.zero, Vector2.one, new Vector2(52, 0), new Vector2(-52, 0));
            categoryLabel = MakeButton(cat, "", 24, ToggleCategories);

            var area = Make("Viewport", panel);
            Stretch(area, Vector2.zero, Vector2.one, new Vector2(6, 6), new Vector2(-6, -56));
            area.gameObject.AddComponent<RectMask2D>();
            var areaImage = area.gameObject.AddComponent<Image>();
            areaImage.color = Color.clear;
            areaImage.raycastTarget = true;
            scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.viewport = area;

            list = Make("Buildings", area);
            list.anchorMin = new Vector2(0, 1);
            list.anchorMax = Vector2.one;
            list.pivot = new Vector2(.5f, 1);
            list.anchoredPosition = Vector2.zero;
            list.sizeDelta = Vector2.zero;
            scroll.content = list;
            categoryPicker=Make("CategoryPicker",panel);
            Stretch(categoryPicker,new Vector2(0,1),Vector2.one,new Vector2(6,-284),new Vector2(-6,-56));
            categoryPicker.gameObject.AddComponent<Image>().color=MobileUI.Panel;
            for(int index=0;index<Categories.Length;index++)
            {
                int choice=index;int col=index%3,row=index/3;
                var entry=Make("Category_"+index,categoryPicker);
                Stretch(entry,new Vector2(col/3f,1-(row+1)/3f),new Vector2((col+1)/3f,1-row/3f),new Vector2(3,3),new Vector2(-3,-3));
                MakeButton(entry,ShortCategories[index],22,()=>ChooseCategory(choice));
            }
            categoryPicker.gameObject.SetActive(false);

            BuildTopHud(panel.parent);
            UpdateCalendar();
            BuildGameButtons(panel.parent);
            feedbackRoot=Make("ActionFeedback",panel.parent);
            Stretch(feedbackRoot,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(-270,108),new Vector2(270,164));
            var notice=feedbackRoot.gameObject.AddComponent<Image>();notice.color=new Color(.12f,.16f,.14f,.94f);notice.raycastTarget=false;
            feedbackText=AddText(feedbackRoot,"",24);feedbackRoot.gameObject.SetActive(false);

            DebuffHUD.Ensure(canvas, grid);
            LostBuildingsHUD.Ensure(canvas,grid,catalog);
            QuestHUD.Ensure(canvas, grid);
            // Resource events may fire many times per frame. The existing 4 Hz refresh reads a consistent snapshot instead.

            var ids = new HashSet<string>(System.StringComparer.Ordinal);
            if (catalog)
            {
                foreach (var d in catalog.Definitions)
                {
                    if (!BuildingCatalog.IsValid(d)) { Debug.LogWarning("Invalid catalogue entry", catalog); continue; }
                    if (!ids.Add(d.id)) { Debug.LogWarning("Duplicate building ID: " + d.id, d); continue; }
                    if (d.showInCatalog && d != grid.townHall) definitions.Add(d);
                }
            }
            else Debug.LogError("Building catalog is not assigned.", this);

            Rebuild();
            LayoutTopHud();
            ApplyCataloguePosition();
        }

        void BuildTopHud(Transform parent)
        {
            topBarRoot = Make("TopBarHUD", parent);
            Stretch(topBarRoot, new Vector2(0, 1), Vector2.one,
                new Vector2(0, -TopBarHeight), Vector2.zero);
            var topBg = topBarRoot.gameObject.AddComponent<Image>();
            topBg.color = BarColor;
            topBg.raycastTarget = false;

            // Resources stay tightly packed on the left; the raid meter stays
            // at the right edge. Both share the same scale on narrow displays.
            hudContent = Make("CompactContent", topBarRoot);
            hudContent.anchorMin = hudContent.anchorMax = new Vector2(0, 1);
            hudContent.pivot = new Vector2(0, .5f);
            hudContent.sizeDelta = new Vector2(0, TopBarHeight);
            goldText = CreateCompactResource(hudContent, 0, ResourceIconKind.Gold, "0");
            woodText = CreateCompactResource(hudContent, 1, ResourceIconKind.Wood, "0");
            stoneText = CreateCompactResource(hudContent, 2, ResourceIconKind.Stone, "0");
            ironText = CreateCompactResource(hudContent, 3, ResourceIconKind.Iron, "0");
            griffinText = CreateCompactResource(hudContent, 4, ResourceIconKind.Griffin, "0");
            foodText = CreateCompactResource(hudContent, 5, ResourceIconKind.Food, "0 (0)");
            waterText = CreateCompactResource(hudContent, 6, ResourceIconKind.Water, "0");
            residentsText = CreateCompactResource(hudContent, 7, ResourceIconKind.Residents, "0");
            placesText = CreateCompactResource(hudContent, 8, ResourceIconKind.Housing, "0");

            tickRoot = Make("TickBar", hudContent);
            tickRoot.anchorMin = tickRoot.anchorMax = new Vector2(0, .5f);
            tickRoot.pivot = new Vector2(0, .5f);
            tickRoot.sizeDelta = new Vector2(TickBarWidth, 56f);
            var tickBg = tickRoot.gameObject.AddComponent<Image>();
            tickBg.color = new Color(.12f, .12f, .13f, .98f);
            tickBg.raycastTarget = false;
            tickCells = new Image[SettlementEconomy.VisibleTicks];
            for (int i = 0; i < tickCells.Length; i++)
            {
                var cell = Make("Cell_" + i, tickRoot);
                cell.anchorMin = cell.anchorMax = new Vector2(0, .5f);
                cell.pivot = new Vector2(0, .5f);
                cell.anchoredPosition = new Vector2(TickPadding + i * (TickCellWidth + TickCellGap), -12f);
                cell.sizeDelta = new Vector2(TickCellWidth, TickCellHeight);
                var img = cell.gameObject.AddComponent<Image>();
                img.color = i == 11 ? TickLastBaseColor : TickBaseColor;
                img.raycastTarget = false;
                tickCells[i] = img;
            }
            // Share the existing raid meter's width and safe-area scaling, rather than crowding resources.
            var calendar = Make("CalendarButton", tickRoot);
            Stretch(calendar, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            calendarText = MakeButton(calendar, "Календарь", 20, ShowCalendar);
            calendar.GetComponent<Image>().color=new Color(0,0,0,.01f);
            Stretch(calendarText.rectTransform,new Vector2(0,.52f),Vector2.one,new Vector2(2,0),new Vector2(-2,-2));
            calendarText.resizeTextMinSize = 12;
            calendarText.fontStyle = FontStyle.Bold;
            stockButton=Make("StockButton",hudContent);stockButton.anchorMin=stockButton.anchorMax=new Vector2(0,.5f);stockButton.pivot=new Vector2(0,.5f);
            MakeButton(stockButton,"Запасы",22,ShowStock);
        }

        void LayoutTopHud()
        {
            if (!topBarRoot || !hudContent || !tickRoot) return;
            var parent = topBarRoot.parent as RectTransform;
            if (!parent) return;
            Vector2 size = parent.rect.size;
            // Device.Screen is also aware of the device profile in Unity's Device Simulator.
            var screen = new Vector2(UnityEngine.Device.Screen.width, UnityEngine.Device.Screen.height);
            Rect safe = UnityEngine.Device.Screen.safeArea;
            if (size.x <= 0 || size.y <= 0 || screen.x <= 0 || screen.y <= 0) return;
            if (safe.width <= 0 || safe.height <= 0) safe = new Rect(0, 0, screen.x, screen.y);
            if (!hudLayoutDirty && size == lastParentSize && screen == lastScreenSize && safe == lastSafeArea) return;
            lastParentSize = size;
            lastScreenSize = screen;
            lastSafeArea = safe;
            if(EventSystem.current)EventSystem.current.pixelDragThreshold=Mathf.RoundToInt(PointerUI.DragThresholdPixels);
            hudLayoutDirty = false;

            float left = Mathf.Clamp01(safe.xMin / screen.x) * size.x;
            float right = (1f - Mathf.Clamp01(safe.xMax / screen.x)) * size.x;
            float top = (1f - Mathf.Clamp01(safe.yMax / screen.y)) * size.y;
            float bottom = Mathf.Clamp01(safe.yMin / screen.y) * size.y;
            float available = Mathf.Max(0f, size.x - left - right - 2f * HudEdgePadding);
            hudHeight=MobileUI.HudHeight(available);
            bool compact=hudHeight>MobileUI.RowHeight;
            hudContent.sizeDelta=new Vector2(available,hudHeight);
            hudContent.localScale=Vector3.one;
            hudContent.anchoredPosition=new Vector2(left+HudEdgePadding,-top-hudHeight*.5f);
            float calendarWidth=MobileUI.CalendarWidth(available,TickBarWidth);
            float inventoryWidth=MobileUI.InventoryWidth(available);
            // Fixed slots: exact values stay in their own cells even when digits change.
            if(compact)
            {
                LayoutResourceRow(0,5,available-inventoryWidth-4,MobileUI.RowHeight*.5f);
                LayoutResourceRow(5,9,available-calendarWidth-4,-MobileUI.RowHeight*.5f);
                stockButton.anchoredPosition=new Vector2(available-inventoryWidth,MobileUI.RowHeight*.5f);
                tickRoot.anchoredPosition=new Vector2(available-calendarWidth,-MobileUI.RowHeight*.5f);
            }
            else
            {
                LayoutResourceRow(0,9,available-calendarWidth-inventoryWidth-8,0);
                stockButton.anchoredPosition=new Vector2(available-calendarWidth-inventoryWidth-4,0);
                tickRoot.anchoredPosition=new Vector2(available-calendarWidth,0);
            }
            stockButton.sizeDelta=new Vector2(inventoryWidth,MobileUI.RowHeight-6);
            tickRoot.sizeDelta=new Vector2(calendarWidth,MobileUI.RowHeight);
            tickRoot.localScale=Vector3.one;
            float gap=Mathf.Min(TickCellGap,calendarWidth/48f),padding=Mathf.Min(TickPadding,calendarWidth/24f);
            float cellWidth=Mathf.Max(0,(calendarWidth-2*padding-(tickCells.Length-1)*gap)/tickCells.Length);
            for(int i=0;i<tickCells.Length;i++)
            {
                var cell=tickCells[i].rectTransform;cell.anchoredPosition=new Vector2(padding+i*(cellWidth+gap),-12);cell.sizeDelta=new Vector2(cellWidth,TickCellHeight);
            }
            topBarRoot.offsetMin=new Vector2(0,-hudHeight-top);
            // The save menu is flush with the physical left edge of the canvas.
            // Its vertical position still follows the top bar. The catalogue
            // retains its safe-right positioning and slide animation.
            if (gameMenuRoot) gameMenuRoot.anchoredPosition = new Vector2(left+4f, -MenuTopOffset - top);
            if(feedbackRoot){float half=Mathf.Min(270,available*.45f);Stretch(feedbackRoot,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(-half,bottom+108),new Vector2(half,bottom+164));}
            safeRight = right; safeTop = top; safeBottom = bottom;
            if(categoryPicker){float height=Mathf.Clamp(size.y-top-bottom-hudHeight-60,72,228);categoryPicker.offsetMin=new Vector2(6,-56-height);}
            panelWidth = Mathf.Min(Width, Mathf.Max(0f, size.x - left - right - MenuButtonSize - 12f));
            ApplyCataloguePosition();
            if (infoDialog)
            {
                infoDialog.sizeDelta = new Vector2(Mathf.Min((calendarDialog||stockDialog)?740f:650f, available), Mathf.Min((calendarDialog||stockDialog)?720f:550f, Mathf.Max(0f, size.y-top-bottom-20f)));
                infoDialog.anchoredPosition=new Vector2((left-right)*.5f,(bottom-top)*.5f);
                ResizeInfo();
            }
        }

        void LayoutResourceRow(int start,int end,float width,float y)
        {
            int weights=0;for(int i=start;i<end;i++)weights+=MobileUI.ResourceWeight(i);
            float x=0;for(int i=start;i<end;i++)
            {
                float slot=MobileUI.SlotWidth(width,MobileUI.ResourceWeight(i),weights);
                resourceItems[i].anchoredPosition=new Vector2(x,y);
                resourceItems[i].sizeDelta=new Vector2(Mathf.Max(1,slot-3),MobileUI.RowHeight);
                float iconSize=Mathf.Min(HudIconSize,slot*.36f);
                resourceIcons[i].sizeDelta=Vector2.one*iconSize;
                resourceValues[i].rectTransform.offsetMin=new Vector2(iconSize+4,0);
                x+=slot;
            }
        }
        void ApplyCataloguePosition()
        {
            var panel = (RectTransform)transform;
            float eased = Mathf.SmoothStep(0f, 1f, catalogueSlide);
            float displacement = panelWidth * (1f - eased);
            panel.offsetMin = new Vector2(-safeRight - panelWidth + displacement, safeBottom);
            panel.offsetMax = new Vector2(-safeRight + displacement, -MenuTopOffset - safeTop);
            if (toggle) toggle.anchoredPosition = new Vector2(-safeRight - panelWidth * eased, -MenuTopOffset - safeTop);
            if (catalogueVisibility)
            {
                catalogueVisibility.alpha = catalogueSlide > .0001f ? 1f : 0f;
                bool ready = catalogueOpen && catalogueSlide >= .999f;
                catalogueVisibility.interactable = ready;
                catalogueVisibility.blocksRaycasts = ready;
            }
        }

        void BuildGameButtons(Transform parent)
        {
            gameMenuRoot = Make("GameMenuRoot", parent);
            gameMenuRoot.anchorMin = gameMenuRoot.anchorMax = new Vector2(0, 1);
            gameMenuRoot.pivot = new Vector2(0, 1);
            gameMenuRoot.anchoredPosition = new Vector2(0, -MenuTopOffset);
            gameMenuRoot.sizeDelta = new Vector2(250, MenuButtonSize + 350f);

            var menuButton = Make("MenuButton", gameMenuRoot);
            menuButton.anchorMin = menuButton.anchorMax = new Vector2(0, 1);
            menuButton.pivot = new Vector2(0, 1);
            menuButton.sizeDelta = Vector2.one * MenuButtonSize;
            menuButton.anchoredPosition = Vector2.zero;
            var menuLabel = MakeButton(menuButton, "☰", 44, ToggleGameMenu);
            menuLabel.color = Color.white;

            var quickMap=Make("Neighbor",gameMenuRoot);
            quickMap.anchorMin=quickMap.anchorMax=new Vector2(0,1);quickMap.pivot=new Vector2(0,1);
            quickMap.anchoredPosition=new Vector2(MenuButtonSize+5,0);quickMap.sizeDelta=new Vector2(132,MenuButtonSize);
            MakeButton(quickMap,"Сосед",26,OpenValley);
            toggle = Make("ToggleBuildPanel", parent);
            toggle.anchorMin = toggle.anchorMax = new Vector2(1, 1);
            toggle.pivot = new Vector2(1, 1);
            toggle.sizeDelta = Vector2.one * MenuButtonSize;
            toggle.anchoredPosition = new Vector2(0, -MenuTopOffset);
            Image buildIcon = null;
            Text toggleLabel = null;
            toggleLabel = MakeButton(toggle, "", 22, () =>
            {
                bool show = !catalogueOpen;
                if (!show && BuildingDrag.Active) BuildingDrag.Active.Cancel();
                if (!show) grid.GetComponent<WallExtensionControls>()?.EndSession();
                SetCatalogueVisible(show);
                
                if (show)
                {
                    if (lastStartupComplete != grid.StartupComplete || lastHallLevel!=grid.TownHallLevel || lastBuildingCount != grid.PlacedBuildings.Count || !grid.StartupComplete && lastStarterCount != grid.StarterCount) Rebuild();
                    else UpdateWallet();
                }
            });
            // No emoji dependency: use the already-drawn housing sprite.
            var buildIconRoot = Make("BuildIcon", toggle);
            Stretch(buildIconRoot, Vector2.zero, Vector2.one, new Vector2(21, 33), new Vector2(-21, -8));
            buildIcon = buildIconRoot.gameObject.AddComponent<Image>();
            buildToggleLabel=toggleLabel;buildToggleIcon=buildIcon;
            buildIcon.sprite = CreateIconSprite(ResourceIconKind.Housing);
            buildIcon.preserveAspect = true;
            buildIcon.raycastTarget = false;
            SetCatalogueVisible(catalogueOpen);
        }

        void SetCatalogueVisible(bool visible)
        {
            catalogueOpen = visible;
            if(buildToggleLabel)
            {
                buildToggleLabel.text=visible?"Закрыть":"Строить";
                Stretch(buildToggleLabel.rectTransform,Vector2.zero,visible?Vector2.one:new Vector2(1,.38f),new Vector2(2,2),new Vector2(-2,-2));
            }
            if(!visible&&categoryPicker)categoryPicker.gameObject.SetActive(false);
            if(buildToggleIcon)buildToggleIcon.enabled=!visible;
            if (!visible && infoOverlay) infoOverlay.gameObject.SetActive(false);
            if (catalogueVisibility)
            {
                catalogueVisibility.interactable = visible && catalogueSlide >= .999f;
                catalogueVisibility.blocksRaycasts = visible && catalogueSlide >= .999f;
            }
        }

        Text CreateCompactResource(RectTransform parent, int index, ResourceIconKind iconKind, string initialValue)
        {
            var item = Make("Resource_" + index, parent);
            item.anchorMin = item.anchorMax = new Vector2(0, .5f);
            item.pivot = new Vector2(0, .5f);
            item.sizeDelta = new Vector2(HudIconSize, TopBarHeight);
            var backing=Make("Pill",item);
            Stretch(backing,Vector2.zero,Vector2.one,new Vector2(0,4),new Vector2(-2,-4));
            var face=MobileUI.Skin(backing.gameObject.AddComponent<Image>());face.color=MobileUI.Well;face.raycastTarget=false;
            var icon = Make("Icon", item);
            icon.anchorMin = icon.anchorMax = new Vector2(0, .5f);
            icon.pivot = new Vector2(0, .5f);
            icon.anchoredPosition = new Vector2(3,0);
            icon.sizeDelta = Vector2.one * HudIconSize;
            var image = icon.gameObject.AddComponent<Image>();
            image.sprite = CreateIconSprite(iconKind);
            image.color = Color.white;
            image.preserveAspect = true;
            image.raycastTarget = false;

            var valueRt = Make("Value", item);
            Stretch(valueRt, Vector2.zero, Vector2.one, new Vector2(HudIconSize + IconValueGap, 0), Vector2.zero);
            var value = AddText(valueRt, initialValue, HudFontSize);
            value.alignment = TextAnchor.MiddleLeft;
            value.fontStyle = FontStyle.Bold;
            value.resizeTextForBestFit = true;
            value.resizeTextMinSize=12;value.resizeTextMaxSize=HudFontSize;
            value.horizontalOverflow = HorizontalWrapMode.Wrap;
            value.verticalOverflow = VerticalWrapMode.Truncate;
            resourceItems[index] = item;resourceIcons[index]=icon;
            resourceValues[index] = value;
            return value;
        }

        static readonly Dictionary<ResourceIconKind, Sprite> IconCache = new Dictionary<ResourceIconKind, Sprite>();
        internal static Sprite CreateIconSprite(ResourceIconKind kind)
        {
            if (IconCache.TryGetValue(kind, out var cached) && cached) return cached;
            var sunvale = Resources.Load<Sprite>("SunvaleItems/" + kind);
            if (sunvale) { IconCache[kind] = sunvale; return sunvale; }
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            var clear = new Color(0, 0, 0, 0);
            var pixels = new Color[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;
            tex.SetPixels(pixels);

            void Set(int x, int y, Color c)
            {
                if (x >= 0 && x < size && y >= 0 && y < size) tex.SetPixel(x, y, c);
            }
            void FillRect(int x0, int y0, int x1, int y1, Color c)
            {
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) Set(x, y, c);
            }
            void FillCircle(int cx, int cy, int r, Color c)
            {
                int rr = r * r;
                for (int y = cy - r; y <= cy + r; y++)
                    for (int x = cx - r; x <= cx + r; x++)
                    {
                        int dx = x - cx, dy = y - cy;
                        if (dx * dx + dy * dy <= rr) Set(x, y, c);
                    }
            }
            void FillDiamond(int cx, int cy, int rx, int ry, Color c)
            {
                for (int y = cy - ry; y <= cy + ry; y++)
                    for (int x = cx - rx; x <= cx + rx; x++)
                        if (Mathf.Abs(x - cx) * ry + Mathf.Abs(y - cy) * rx <= rx * ry) Set(x, y, c);
            }
            void FillTriangleUp(int cx, int bottomY, int halfWidth, int height, Color c)
            {
                for (int dy = 0; dy < height; dy++)
                {
                    int w = Mathf.RoundToInt((dy / (float)height) * halfWidth);
                    int y = bottomY - dy;
                    for (int x = cx - w; x <= cx + w; x++) Set(x, y, c);
                }
            }
            void FillTriangleDown(int cx, int topY, int halfWidth, int height, Color c)
            {
                for (int dy = 0; dy < height; dy++)
                {
                    int w = Mathf.RoundToInt((dy / (float)height) * halfWidth);
                    int y = topY + dy;
                    for (int x = cx - w; x <= cx + w; x++) Set(x, y, c);
                }
            }
            Color col1, col2;
            switch (kind)
            {
                case ResourceIconKind.Gold:
                    col1 = new Color(1f, .9f, .18f, 1f); col2 = new Color(.95f, .65f, .08f, 1f);
                    FillCircle(16, 16, 12, col1); FillCircle(12, 20, 3, col2); FillCircle(20, 11, 2, Color.white * .95f); break;
                case ResourceIconKind.Wood:
                    col1 = new Color(.73f, .48f, .25f, 1f); col2 = new Color(.52f, .30f, .14f, 1f);
                    FillRect(7, 8, 24, 24, col1); FillRect(9, 10, 22, 22, new Color(.80f, .57f, .33f,1f)); FillRect(13, 8, 14, 24, col2); FillRect(18, 8, 19, 24, col2); break;
                case ResourceIconKind.Stone:
                    col1 = new Color(.82f, .82f, .84f, 1f); col2 = new Color(.62f, .62f, .66f, 1f);
                    FillDiamond(16, 17, 11, 9, col1); FillDiamond(12, 12, 4, 3, Color.white); FillTriangleUp(19, 24, 6, 6, col2); break;
                case ResourceIconKind.Iron:
                    col1 = new Color(.88f, .90f, .96f, 1f); col2 = new Color(.62f, .67f, .76f, 1f);
                    FillRect(6, 11, 25, 20, col1); FillRect(8, 13, 23, 18, new Color(.95f,.97f,.99f,1f)); FillRect(6, 11, 25, 12, col2); FillRect(6, 19, 25, 20, col2); break;
                case ResourceIconKind.Griffin:
                    col1 = new Color(1f, .83f, .12f, 1f); col2 = new Color(.95f, .56f, .06f, 1f);
                    FillCircle(11, 16, 8, col1); FillRect(15, 12, 18, 19, col1); FillTriangleUp(22, 23, 6, 11, col2); FillTriangleDown(22, 9, 6, 9, col2); break;
                case ResourceIconKind.Food:
                    col1 = new Color(.19f, .64f, .97f, 1f); col2 = new Color(.93f, .93f, .97f, 1f);
                    FillRect(6, 10, 25, 19, col1); FillCircle(16, 18, 10, col1); FillRect(10, 22, 22, 24, new Color(.57f, .36f, .20f, 1f)); FillRect(9, 12, 22, 14, col2); break;
                case ResourceIconKind.Residents:
                    col1 = new Color(.93f, .93f, .96f, 1f); col2 = new Color(.38f, .74f, .98f, 1f);
                    FillCircle(16, 11, 6, col1); FillCircle(16, 22, 9, col2); break;
                case ResourceIconKind.Clock:
                    FillCircle(16, 16, 13, new Color(.85f, .86f, .88f, 1f));
                    FillCircle(16, 16, 10, new Color(.18f, .18f, .2f, 1f));
                    FillRect(15, 16, 17, 24, Color.white); FillRect(16, 15, 22, 17, Color.white); break;
                case ResourceIconKind.Ore:
                    FillDiamond(16, 16, 13, 10, new Color(.43f, .40f, .38f, 1f));
                    FillDiamond(12, 17, 4, 3, new Color(.76f, .48f, .25f, 1f)); FillDiamond(21, 14, 3, 3, new Color(.87f, .56f, .34f, 1f)); break;
                case ResourceIconKind.Wool:
                    FillCircle(10,15,7,new Color(.86f,.83f,.73f));FillCircle(20,15,8,Color.white);FillCircle(15,21,8,Color.white);break;
                case ResourceIconKind.Fabric:
                    FillRect(5,9,25,24,new Color(.70f,.47f,.25f));FillRect(8,10,22,22,new Color(.91f,.74f,.48f));FillRect(22,9,26,24,new Color(.48f,.31f,.16f));break;
                case ResourceIconKind.Clothing:
                    FillRect(10,5,22,24,new Color(.42f,.66f,.78f));FillRect(5,16,10,24,new Color(.42f,.66f,.78f));FillRect(22,16,27,24,new Color(.42f,.66f,.78f));FillRect(13,20,19,24,new Color(.18f,.31f,.38f));break;
                case ResourceIconKind.Planks:
                    for(int i=0;i<3;i++){int y=7+i*7;FillRect(4,y,27,y+5,new Color(.86f,.62f,.33f));FillRect(4,y,27,y+1,new Color(.53f,.34f,.18f));FillRect(8,y+3,23,y+3,new Color(.96f,.75f,.45f));}break;
                case ResourceIconKind.StoneBlocks:
                    FillRect(4,6,15,14,new Color(.65f,.68f,.71f));FillRect(17,6,28,14,new Color(.71f,.73f,.75f));FillRect(8,16,24,25,new Color(.82f,.83f,.83f));FillRect(8,16,24,17,new Color(.48f,.51f,.54f));break;
                case ResourceIconKind.Grain:
                    FillRect(15,4,17,28,new Color(.63f,.41f,.15f));for(int i=0;i<3;i++){FillDiamond(11,10+i*6,5,3,new Color(.94f,.72f,.23f));FillDiamond(21,13+i*6,5,3,new Color(.98f,.80f,.35f));}break;
                case ResourceIconKind.Flour:
                    FillCircle(16,14,11,new Color(.80f,.70f,.52f));FillRect(11,20,21,25,new Color(.80f,.70f,.52f));FillRect(10,24,22,26,new Color(.54f,.39f,.22f));FillCircle(16,14,6,new Color(.98f,.95f,.84f));break;
                case ResourceIconKind.Bread:
                    FillCircle(11,15,8,new Color(.76f,.40f,.13f));FillCircle(21,15,8,new Color(.76f,.40f,.13f));FillRect(10,7,22,23,new Color(.76f,.40f,.13f));FillRect(10,13,22,21,new Color(.94f,.66f,.30f));for(int i=0;i<3;i++)FillRect(10+i*5,17,11+i*5,22,new Color(.99f,.82f,.47f));break;
                case ResourceIconKind.Tools:
                    FillRect(14,4,18,22,new Color(.63f,.39f,.17f));FillRect(5,20,27,26,new Color(.67f,.72f,.76f));FillRect(7,24,25,27,new Color(.86f,.89f,.90f));break;
                case ResourceIconKind.Weapons:
                    FillRect(14,4,18,12,new Color(.62f,.39f,.17f));FillRect(8,11,24,14,new Color(.86f,.67f,.30f));FillRect(13,14,19,26,new Color(.79f,.84f,.88f));FillTriangleUp(16,26,3,4,new Color(.87f,.91f,.93f));break;
                case ResourceIconKind.Armor:
                    FillRect(9,8,23,25,new Color(.65f,.73f,.80f));FillRect(5,17,9,24,new Color(.51f,.59f,.66f));FillRect(23,17,27,24,new Color(.51f,.59f,.66f));FillRect(9,14,23,16,new Color(.38f,.46f,.52f));FillRect(13,23,19,26,new Color(.30f,.35f,.39f));break;
                case ResourceIconKind.Meat:
                    FillCircle(13,15,9,new Color(.68f,.24f,.20f));FillCircle(18,18,8,new Color(.82f,.35f,.29f));FillRect(18,19,24,24,new Color(.89f,.83f,.68f));FillCircle(24,24,4,new Color(.95f,.91f,.79f));FillCircle(11,14,4,new Color(.93f,.57f,.44f));break;
                case ResourceIconKind.Water:
                    col1=new Color(.16f,.66f,.96f); FillCircle(16,12,9,col1); for(int y=12;y<=28;y++){int w=Mathf.RoundToInt(9*(28-y)/16f);FillRect(16-w,y,16+w,y,col1);} FillCircle(12,13,3,new Color(.72f,.91f,1f));break;
                case ResourceIconKind.Powder:
                    FillDiamond(16, 12, 12, 6, new Color(.51f, .30f, .75f, 1f)); FillCircle(16, 16, 6, new Color(.74f, .50f, .95f, 1f)); break;
                default:
                    col1 = new Color(.77f, .55f, .20f, 1f); col2 = new Color(.58f, .34f, .11f, 1f);
                    FillTriangleUp(16, 23, 10, 11, col1); FillRect(10, 8, 21, 16, new Color(.95f,.95f,.95f,1f)); FillRect(14, 8, 17, 14, col2); break;
            }
            // Trim unused transparent pixels: make the existing drawings legible
            // without enlarging the space between neighbouring resources.
            int minX = size, minY = size, maxX = -1, maxY = -1;
            var drawn = tex.GetPixels32();
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    if (drawn[y * size + x].a != 0)
                    {
                        minX = Mathf.Min(minX, x); minY = Mathf.Min(minY, y);
                        maxX = Mathf.Max(maxX, x); maxY = Mathf.Max(maxY, y);
                    }
            var bounds = maxX >= minX && maxY >= minY
                ? new Rect(minX, minY, maxX - minX + 1, maxY - minY + 1)
                : new Rect(0, 0, size, size);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, bounds, new Vector2(.5f, .5f), 32f, 0, SpriteMeshType.FullRect);
            IconCache[kind] = sprite;
            return sprite;
        }

        float nextRaidHud;
        bool raidHudWasActive;

        void LateUpdate()
        {
            if(feedbackRoot&&feedbackRoot.gameObject.activeSelf&&Time.unscaledTime>=feedbackUntil)feedbackRoot.gameObject.SetActive(false);
            if (grid && grid.Economy != null && (grid.RaidActive || raidHudWasActive || tickCells != null) && Time.unscaledTime >= nextRaidHud)
            {
                nextRaidHud = Time.unscaledTime + .25f;
                raidHudWasActive = grid.RaidActive;
                UpdateWallet();
            }
            LayoutTopHud();
            float target = catalogueOpen ? 1f : 0f;
            if (!Mathf.Approximately(catalogueSlide, target))
            {
                catalogueSlide = Mathf.MoveTowards(catalogueSlide, target, Time.unscaledDeltaTime / SlideSeconds);
                ApplyCataloguePosition();
            }
            if (catalogueOpen && grid && list && !BuildingDrag.Active && !PlacementConfirmation.IsPending && (lastStartupComplete != grid.StartupComplete || lastHallLevel!=grid.TownHallLevel || lastBuildingCount != grid.PlacedBuildings.Count || !grid.StartupComplete && lastStarterCount != grid.StarterCount))
                Rebuild(true);
        }

        void OpenValley()
        {
            SetCatalogueVisible(false);TownShell.Neighbor();
        }
        void ToggleCategories()
        {
            if(!grid.StartupComplete||BuildingDrag.Active||PlacementConfirmation.IsPending||!categoryPicker)return;
            categoryPicker.gameObject.SetActive(!categoryPicker.gameObject.activeSelf);
        }
        void ChooseCategory(int choice)
        {
            if(!grid.StartupComplete||BuildingDrag.Active||PlacementConfirmation.IsPending)return;
            categoryPicker.gameObject.SetActive(false);grid.GetComponent<WallExtensionControls>()?.EndSession();categoryIndex=choice;Rebuild();
        }
        void ToggleGameMenu()
        {
            SetCatalogueVisible(false);TownShell.Menu();
        }
        void ChangeCategory(int direction)
        {
            if (!grid.StartupComplete || BuildingDrag.Active || PlacementConfirmation.IsPending) return;
            grid.GetComponent<WallExtensionControls>()?.EndSession();
            if(categoryPicker)categoryPicker.gameObject.SetActive(false);
            categoryIndex = (categoryIndex + direction + Categories.Length) % Categories.Length;
            Rebuild();
        }

        void Rebuild(bool preserveScroll=false)
        {
            float previousScroll=preserveScroll&&lastStartupComplete&&grid.StartupComplete?scroll.verticalNormalizedPosition:1f;
            foreach (Transform child in list) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            starterProgressText = null;
            cards.Clear();
            lastStarterCount = grid.StarterCount;
            lastBuildingCount = grid.PlacedBuildings.Count;
            lastHallLevel=grid.TownHallLevel;
            lastStartupComplete = grid.StartupComplete;
            if (!lastStartupComplete) categoryIndex = 0;
            previousCategory.SetActive(lastStartupComplete);
            nextCategory.SetActive(lastStartupComplete);
            categoryLabel.text = lastStartupComplete ? Categories[categoryIndex]+" ▾" : $"Обучение · этап {grid.StarterStage + 1}/{WorldGrid.StarterStageCount}";

            int i = 0;
            if (!lastStartupComplete)
            {
                foreach (var id in WorldGrid.StarterIds)
                    foreach (var d in definitions)
                        if (d.id == id && grid.StarterAvailable(d)) { CreateCard(d, i++); break; }

                if (i == 0)
                {
                    var waiting = Make("Starter_ConstructionProgress", list);
                    waiting.anchorMin = new Vector2(0, 1);
                    waiting.anchorMax = Vector2.one;
                    waiting.pivot = new Vector2(.5f, 1);
                    waiting.anchoredPosition = Vector2.zero;
                    waiting.sizeDelta = new Vector2(0, 220);
                    waiting.gameObject.AddComponent<Image>().color = new Color(.19f, .26f, .20f, 1f);
                    var textRoot = Make("Progress", waiting);
                    Stretch(textRoot, Vector2.zero, Vector2.one, new Vector2(12, 10), new Vector2(-12, -10));
                    starterProgressText = AddText(textRoot, "Ожидаем завершения строительства\n" + grid.StarterProgress, 25);
                }
            }
            else
            {
                foreach (var d in definitions)
                {
                    if (d.requiredTownHallLevel>grid.TownHallLevel||!grid.CanAddBuilding(d)) continue;
                    if (categoryIndex != 0 && (int)d.category != categoryIndex - 1) continue;
                    CreateCard(d, i++);
                }
            }

            list.sizeDelta = new Vector2(0, starterProgressText ? 220f : i * CardHeight);
            list.anchoredPosition = Vector2.zero;
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = Mathf.Clamp01(previousScroll);
            UpdateWallet();
        }

        void CreateCard(BuildingDefinition d, int index)
        {
            var card = Make("Card_" + d.id, list);
            card.anchorMin = new Vector2(0, 1); card.anchorMax = Vector2.one;
            card.pivot = new Vector2(.5f, 1);
            card.anchoredPosition = new Vector2(0, -index * CardHeight);
            card.sizeDelta = new Vector2(0, CardHeight - 6);
            MobileUI.Skin(card.gameObject.AddComponent<Image>()).color = MobileUI.Surface;
            var state = new CatalogueCard { Definition = d };
            cards.Add(state);

            // Left: actual resource costs and work duration. Right: dedicated
            // drag handle, model thumbnail, title and information button.
            var prices = Make("Costs", card);
            Stretch(prices, Vector2.zero, new Vector2(.35f, 1), new Vector2(3, 3), new Vector2(-2, -3));
            MobileUI.Skin(prices.gameObject.AddComponent<Image>()).color = MobileUI.Well;
            var ordered = new List<KeyValuePair<string, int>>();
            if (d.TryGetCosts(out var costMap))
            {
                string[] order = { ResourceStock.Gold, ResourceStock.Wood, ResourceStock.Stone, ResourceStock.Iron, ResourceStock.Food, ResourceStock.Griffin, ResourceStock.IronOre, ResourceStock.GriffinPowder };
                foreach (string id in order)
                    if (costMap.TryGetValue(id, out int amount) && amount > 0) ordered.Add(new KeyValuePair<string, int>(id, amount));
                foreach (var pair in costMap)
                    if (System.Array.IndexOf(order, pair.Key) < 0 && pair.Value > 0) ordered.Add(pair);
            }
            float rowHeight = Mathf.Min(54f, (CardHeight - 22f) / (ordered.Count + 1));
            int row = 0;
            foreach (var pair in ordered)
            {
                var label = AddCostRow(prices, row++, rowHeight, CostIcon(pair.Key), pair.Value.ToString());
                state.Costs.Add((pair.Key, pair.Value, label));
            }
            state.Duration = AddCostRow(prices, row, rowHeight, ResourceIconKind.Clock, d.constructionSeconds > 0 ? $"{Mathf.CeilToInt(d.constructionSeconds/(grid?.Economy?.Research.ConstructionSpeed??1f))} с" : "0 с");

            var visual = Make("Building", card);
            Stretch(visual, new Vector2(.35f, 0), Vector2.one, new Vector2(3, 3), new Vector2(-3, -3));
            var handle = Make("BuildDrag", visual);
            Stretch(handle, new Vector2(0, 1), Vector2.one, new Vector2(2, -51), new Vector2(-2, -2));
            state.Handle = MobileUI.Skin(handle.gameObject.AddComponent<Image>());
            state.Handle.color = ButtonColor;
            var handleLabel = Make("Label", handle); Stretch(handleLabel, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var ht = AddText(handleLabel, "Строить", 25); ht.fontStyle = FontStyle.Bold;
            var drag = handle.gameObject.AddComponent<BuildingDrag>();
            drag.grid = grid; drag.worldCamera = worldCamera; drag.definition = d;
            drag.validMaterial = validMaterial; drag.invalidMaterial = invalidMaterial; drag.Report = Report;drag.OnTapPlacement=()=>SetCatalogueVisible(false);
            var thumb = Make("Thumbnail", visual);
            Stretch(thumb, Vector2.zero, Vector2.one, new Vector2(2, 35), new Vector2(-102, -53));
            AddBuildingThumbnail(thumb, d);
            var name = Make("Name", visual);
            Stretch(name, Vector2.zero, new Vector2(1, 0), new Vector2(3, 1), new Vector2(-3, 35));
            AddText(name, d.displayName, 25).fontStyle = FontStyle.Bold;
            var limit = Make("Limit", visual);
            Stretch(limit, Vector2.zero, new Vector2(1, 0), new Vector2(109, 35), new Vector2(-2, 65));
            state.Limit = AddText(limit, "", 20);
            var details = Make("Information", visual);
            Stretch(details, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-90, 67), new Vector2(-5, 109));
            MakeButton(details, "О здании", 18, () => ShowBuildingInfo(d)).fontStyle = FontStyle.Bold;
        }

        Text AddCostRow(RectTransform parent, int row, float height, ResourceIconKind kind, string value)
        {
            var line = Make("Cost_" + row, parent);
            Stretch(line, new Vector2(0, 1), Vector2.one, new Vector2(5, -4 - (row + 1) * height), new Vector2(-3, -4 - row * height));
            var icon = Make("Icon", line);
            icon.anchorMin = icon.anchorMax = new Vector2(0, .5f); icon.pivot = new Vector2(0, .5f);
            float side = Mathf.Min(38f, height - 4f); icon.sizeDelta = Vector2.one * side; icon.anchoredPosition = new Vector2(3,0);
            var image = icon.gameObject.AddComponent<Image>(); image.sprite = CreateIconSprite(kind); image.preserveAspect = true; image.raycastTarget = false;
            var number = Make("Value", line);
            Stretch(number, Vector2.zero, Vector2.one, new Vector2(side + 3f, 0), Vector2.zero);
            var text = AddText(number, value, 28); text.fontStyle = FontStyle.Bold; text.alignment = TextAnchor.MiddleLeft;
            return text;
        }

        internal static ResourceIconKind CostIcon(string id)
        {
            switch (id)
            {
                case ResourceStock.Gold: return ResourceIconKind.Gold;
                case ResourceStock.Wood: return ResourceIconKind.Wood;
                case ResourceStock.Stone: return ResourceIconKind.Stone;
                case ResourceStock.Iron: return ResourceIconKind.Iron;
                case ResourceStock.Griffin: return ResourceIconKind.Griffin;
                case ResourceStock.Food: return ResourceIconKind.Food;
                case ResourceStock.IronOre: return ResourceIconKind.Ore;
                case ResourceStock.Wool: return ResourceIconKind.Wool;
                case ResourceStock.Fabric: return ResourceIconKind.Fabric;
                case ResourceStock.Clothing: return ResourceIconKind.Clothing;
                case ResourceStock.Planks: return ResourceIconKind.Planks;
                case ResourceStock.StoneBlocks: return ResourceIconKind.StoneBlocks;
                case ResourceStock.Grain: return ResourceIconKind.Grain;
                case ResourceStock.Flour: return ResourceIconKind.Flour;
                case ResourceStock.Bread: return ResourceIconKind.Bread;
                case ResourceStock.Tools: return ResourceIconKind.Tools;
                case ResourceStock.Weapons: return ResourceIconKind.Weapons;
                case ResourceStock.Armor: return ResourceIconKind.Armor;
                case ResourceStock.Water: return ResourceIconKind.Water;
                case ResourceStock.Meat: return ResourceIconKind.Meat;
                default: return ResourceIconKind.Powder;
            }
        }

        internal static readonly string[] TextileIds={"sheep_farm","spinnery","weavery"};
        Texture2D textileAtlas, scoutTradeAtlas;
        internal static readonly string[] ScoutTradeIds={"scout_tent","trading_post"};
        void AddBuildingThumbnail(RectTransform parent, BuildingDefinition d)
        {
            var art = Make("Art", parent);
            Stretch(art, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            if (d.icon)
            {
                var image = art.gameObject.AddComponent<Image>(); image.sprite = d.icon; image.preserveAspect = true; image.raycastTarget = false;
                return;
            }
            int scoutTradeIndex=System.Array.IndexOf(ScoutTradeIds,d.id);
            if(scoutTradeIndex>=0)
            {if(!scoutTradeAtlas)scoutTradeAtlas=Resources.Load<Texture2D>("ScoutTradeAtlas");if(scoutTradeAtlas){var preview=art.gameObject.AddComponent<RawImage>();preview.texture=scoutTradeAtlas;preview.raycastTarget=false;preview.uvRect=new Rect(scoutTradeIndex*.5f,0,.5f,1);var fit=art.gameObject.AddComponent<AspectRatioFitter>();fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;fit.aspectRatio=1;return;}}
            int textileIndex=System.Array.IndexOf(TextileIds,d.id);
            if(textileIndex>=0)
            {
                if(!textileAtlas)textileAtlas=Resources.Load<Texture2D>("TextileAtlas");
                if(textileAtlas){var preview=art.gameObject.AddComponent<RawImage>();preview.texture=textileAtlas;preview.raycastTarget=false;preview.uvRect=new Rect(textileIndex%2*.5f,(1-textileIndex/2)*.5f,.5f,.5f);var fit=art.gameObject.AddComponent<AspectRatioFitter>();fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;fit.aspectRatio=1;return;}
            }
            int index = System.Array.IndexOf(ThumbnailIds, d.id);
            if (buildingAtlas && index >= 0)
            {
                var raw = art.gameObject.AddComponent<RawImage>(); raw.texture = buildingAtlas; raw.raycastTarget = false;
                raw.uvRect = new Rect((index % 6) / 6f, (3 - index / 6) / 4f, 1f / 6f, 1f / 4f);
                var aspect = art.gameObject.AddComponent<AspectRatioFitter>();
                aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent; aspect.aspectRatio = 1f;
            }
            else AddText(art, d.displayName, 22);
        }

        void EnsureInfoDialog()
        {
            if (!infoOverlay)
            {
                infoOverlay = Make("BuildingInfoOverlay", canvas.transform);
                Stretch(infoOverlay, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                infoOverlay.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .66f);
                infoDialog = Make("Dialog", infoOverlay);
                infoDialog.anchorMin = infoDialog.anchorMax = new Vector2(.5f, .5f); infoDialog.pivot = new Vector2(.5f, .5f);
                infoDialog.anchoredPosition = Vector2.zero;
                infoDialog.gameObject.AddComponent<Image>().color = BarColor;
                var title = Make("Title", infoDialog); Stretch(title, new Vector2(0, 1), Vector2.one, new Vector2(16, -58), new Vector2(-16, -6));
                infoTitle = AddText(title, "", 32); infoTitle.fontStyle = FontStyle.Bold;
                var body = Make("Details", infoDialog); Stretch(body, Vector2.zero, Vector2.one, new Vector2(22, 76), new Vector2(-22, -66));
                body.gameObject.AddComponent<Image>().color=Color.clear;body.gameObject.AddComponent<RectMask2D>();
                infoScroll=body.gameObject.AddComponent<ScrollRect>();infoScroll.viewport=body;infoScroll.horizontal=false;infoScroll.vertical=true;infoScroll.movementType=ScrollRect.MovementType.Clamped;
                infoBody=Make("ScrollableText",body);infoBody.anchorMin=new Vector2(0,1);infoBody.anchorMax=Vector2.one;infoBody.pivot=new Vector2(.5f,1);infoBody.anchoredPosition=Vector2.zero;infoBody.sizeDelta=Vector2.zero;infoScroll.content=infoBody;
                infoDetails = AddText(infoBody, "", 24); infoDetails.resizeTextForBestFit=false;infoDetails.verticalOverflow=VerticalWrapMode.Overflow;infoDetails.alignment = TextAnchor.UpperLeft;
                var close = Make("Close", infoDialog); Stretch(close, new Vector2(0, 0), new Vector2(1, 0), new Vector2(16, 10), new Vector2(-16, 66));
                MakeButton(close, "Закрыть", 28, () => {PointerUI.ConsumeModalRelease();infoOverlay.gameObject.SetActive(false);});
            }
            var root = (RectTransform)canvas.transform;
            infoDialog.sizeDelta = new Vector2(Mathf.Min(650f, root.rect.width - 32f), Mathf.Min(550f, root.rect.height - 32f));
        }

        void ResizeInfo(bool reset=false)
        {
            if(!infoScroll||!infoBody||!infoDetails)return;
            if(reset)Canvas.ForceUpdateCanvases();
            float height=Mathf.Max(infoScroll.viewport.rect.height,infoDetails.preferredHeight+12f);
            if(Mathf.Abs(infoBody.sizeDelta.y-height)>.5f)infoBody.sizeDelta=new Vector2(0,height);
            if(reset){infoScroll.StopMovement();infoScroll.verticalNormalizedPosition=1f;}
        }
        void ShowCalendar()
        {
            if (BuildingDrag.Active || PlacementConfirmation.IsPending || !canvas || !grid || grid.Economy==null) return;
            EnsureInfoDialog();
            stockDialog=false;calendarDialog = true;
            nextCalendarDetails = 0f;
            infoDetails.resizeTextMinSize = 14;
            hudLayoutDirty = true;
            LayoutTopHud();
            infoTitle.text = "Календарь поселения";
            infoOverlay.gameObject.SetActive(true); infoOverlay.SetAsLastSibling();
            UpdateCalendar();ResizeInfo(true);
        }

        void ShowStock()
        {
            if(BuildingDrag.Active||PlacementConfirmation.IsPending||!grid||!canvas)return;
            EnsureInfoDialog();calendarDialog=false;stockDialog=true;nextCalendarDetails=0;hudLayoutDirty=true;
            infoTitle.text="Запасы поселения";infoOverlay.gameObject.SetActive(true);infoOverlay.SetAsLastSibling();LayoutTopHud();UpdateStock();ResizeInfo(true);
        }
        void UpdateStock()
        {
            if(!stockDialog||!infoOverlay||!infoOverlay.gameObject.activeSelf||Time.unscaledTime<nextCalendarDetails)return;
            nextCalendarDetails=Time.unscaledTime+.5f;
            var stock=grid.Stock;var b=new System.Text.StringBuilder();
            b.AppendLine($"Склады: {stock.Used}/{stock.Capacity} · свободно {stock.Free}");
            b.AppendLine($"Готовая пища всего: {stock.AvailableFood:0.##} · производство +{ProjectedFoodIncome()}/мин.");
            b.AppendLine($"Жители: {grid.Economy.Residents}/{grid.Economy.HousingCapacity}");
            b.AppendLine();b.AppendLine($"Золото: {stock.Get(ResourceStock.Gold)} · Грифоны: {stock.Get(ResourceStock.Griffin)}");
            foreach(var id in ResourceStock.MaterialIds)b.AppendLine(ResourceStock.Name(id)+": "+stock.GetExact(id).ToString("0.##"));
            string text=b.ToString();if(infoDetails.text!=text){infoDetails.text=text;ResizeInfo();}
        }
        void UpdateCalendar()
        {
            if (!calendarText || !grid || grid.Economy==null) return;
            var date = grid.Economy.Calendar;
            string label = date.ShortLabel;
            if(date.Started)label = $"Год {date.Year} · {SettlementCalendar.Name(date.Season)} {date.Day}/{SettlementCalendar.DaysPerSeason}";
            if(grid.Economy.SeasonalEvent.Active!=SeasonalEventKind.None)label += " · !";
            int threats=grid.Valley?.state.units.Count??0;
            if(threats>0)label += " · !"+threats;
            if (calendarText.text != label) calendarText.text = label;
            Color color = Color.white;
            if (date.Started)
            {
                switch (date.Season)
                {
                    case SettlementSeason.Spring: color = new Color(.70f,.91f,.64f); break;
                    case SettlementSeason.Summer: color = new Color(.99f,.87f,.49f); break;
                    case SettlementSeason.Autumn: color = new Color(1f,.69f,.40f); break;
                    case SettlementSeason.Winter: color = new Color(.73f,.87f,1f); break;
                }
            }
            if(threats>0)color=new Color(1f,.49f,.41f);
            if (calendarText.color != color) calendarText.color = color;
            if (calendarDialog && infoDetails && infoOverlay && infoOverlay.gameObject.activeSelf)
            {
                // Stock change callbacks can arrive many times per frame. Forecasts scan
                // residents and housing, so refresh the open calendar at most twice a second.
                if(Time.unscaledTime<nextCalendarDetails)return;
                nextCalendarDetails=Time.unscaledTime+.5f;
                int seconds=Mathf.CeilToInt(date.SecondsUntilSeason);
                string state=grid.Economy.GameOver?"Игра окончена":grid.IsPaused?"Пауза":grid.RaidActive?"Рейд: календарь остановлен":"Календарь идёт";
                string dateDetails=date.Started?$"{date.ShortLabel} · день года {date.DayOfYear}/{SettlementCalendar.DaysPerYear}\n{state} · {SettlementCalendar.Name(date.NextSeason)} через {seconds/60:00}:{seconds%60:00}\nДень {SettlementCalendar.MinutesPerDay} мин. · сезон {SettlementCalendar.MinutesPerSeason} мин. · год {SettlementCalendar.MinutesPerYear} мин.":date.Description(grid.RaidActive,grid.IsPaused,grid.Economy.GameOver);
                string details = dateDetails+"\n\n"+grid.Economy.Weather.Description+"\n"+grid.Economy.SeasonalEvent.Description+"\n\n"+grid.Economy.WinterReserveStatus+"\n\n"+grid.Economy.WinterHeatStatus;
                if(threats>0)details+="\nВойско соседа · "+threats;
                if (infoDetails.text != details){infoDetails.text = details;ResizeInfo();}
            }
        }

        void ShowBuildingInfo(BuildingDefinition d)
        {
            if (BuildingDrag.Active || PlacementConfirmation.IsPending || !canvas) return;
            EnsureInfoDialog();
            stockDialog=false;calendarDialog = false;
            infoDetails.resizeTextMinSize = 17;
            hudLayoutDirty = true;
            LayoutTopHud();
            infoTitle.text = d.displayName;
            var b = new System.Text.StringBuilder();
            
            b.AppendLine($"Размер: {d.footprint.x} × {d.footprint.y} · Прочность: {d.maxHealth:0} HP");
            b.AppendLine("Стоимость: " + d.CostLabel());
            b.AppendLine(d.constructionSeconds > 0 ? $"Строительство: {d.constructionSeconds/(grid?.Economy?.Research.ConstructionSpeed??1f):0.#} с после доставки" : "Строительство: сразу");
            if (d.requiredTownHallLevel > 0) b.AppendLine($"Требуется ратуша уровня {d.requiredTownHallLevel}");
            if (d.workerRole != WorkerRole.None && d.workerSlots > 0) b.AppendLine($"Работники: {d.workerSlots}");
            if (d.residentCapacity > 0) b.AppendLine($"Жилые места: {d.HousingAt(d.BaseLevel)}");
            if (d.storageCapacity > 0) b.AppendLine($"Вместимость: {d.storageCapacity}");
            if (d.barracksCapacity > 0) b.AppendLine($"Вместимость казармы: {d.barracksCapacity}");
            if (d.outpostCapacity > 0) b.AppendLine($"Воины на посту: {d.outpostCapacity}");
            if (d.treatmentSlots > 0) b.AppendLine($"Места лечения: {d.treatmentSlots}");
            if (ResearchService.IsRole(d.workerRole)) b.AppendLine($"Исследования: {grid.Economy.Research.PerWorker(d,d.BaseLevel)} оч. / мин. на учёного");
            if (LeisureService.IsRole(d.workerRole)) b.AppendLine($"Места отдыха: {LeisureService.Capacity(d,d.BaseLevel,d.workerSlots,grid.Economy.Research.LeisureCapacityBonus)} / мин. · до +{LeisureService.FullComfort} довольствия по поселению");
            if (WaterSupply.IsRole(d.workerRole)) b.AppendLine(WaterSupply.Summary(d,d.BaseLevel,grid.Economy.Research.WaterOutputBonus));
            if (d.upkeepGold > 0) b.AppendLine($"Содержание: {d.upkeepGold} золота / мин");
            if (d.MaxLevel > d.BaseLevel) b.AppendLine($"Уровни: {d.BaseLevel}–{d.MaxLevel}");
            int limit = grid.BuildingLimit(d);
            if (limit > 0) b.AppendLine($"Размещено: {grid.CountBuildings(d)}/{limit}");
            infoDetails.text = b.ToString();
            infoOverlay.gameObject.SetActive(true); infoOverlay.SetAsLastSibling();ResizeInfo(true);
        }

        void Report(string value)
        {
            if(!feedbackRoot||string.IsNullOrEmpty(value))return;
            if(feedbackText.text!=value)feedbackText.text=value;
            if(!feedbackRoot.gameObject.activeSelf){feedbackRoot.gameObject.SetActive(true);feedbackRoot.SetAsLastSibling();}
            feedbackUntil=Time.unscaledTime+2.5f;
        }

        int ProjectedFoodIncome()
        {
            if (grid == null || grid.Workers == null) return 0;
            int total = 0;
            foreach (var b in grid.PlacedBuildings)
                if (b && b.IsComplete && b.Definition && b.Definition.workerRole == WorkerRole.Farmer && FoodProduction.HarvestResource(b.Definition)==ResourceStock.Food)
                    total += grid.Economy.FarmYield(b.Definition,grid.Workers.ActiveStaff(b),b.Level);
                else if(b&&b.IsComplete&&b.Definition.workerRole==WorkerRole.Shepherd)total+=TextileProduction.FoodPerShepherd(b.Definition,b.Level)*grid.Workers.ActiveStaff(b);
            return total+FoodProduction.ProjectedBread(grid);
        }

        void UpdateTickCells()
        {
            if (tickCells == null || grid == null || grid.Economy == null) return;
            int filled = Mathf.Clamp(grid.Economy.CompletedRaidCells, 0, SettlementEconomy.VisibleTicks);
            for (int i = 0; i < tickCells.Length; i++)
            {
                bool done = i < filled;
                tickCells[i].color = i == tickCells.Length - 1 ? (done ? TickLastDoneColor : TickLastBaseColor) : (done ? TickDoneColor : TickBaseColor);
            }
        }

        void UpdateWallet()
        {
            if (!grid || grid.Wallet == null || grid.Economy == null || grid.Stock == null) return;
            SetValue(goldText, grid.Wallet.Balance.ToString());
            SetValue(woodText, grid.Stock.Get(ResourceStock.Wood).ToString());
            SetValue(stoneText, grid.Stock.Get(ResourceStock.Stone).ToString());
            SetValue(ironText, grid.Stock.Get(ResourceStock.Iron).ToString());
            SetValue(griffinText, grid.Stock.Get(ResourceStock.Griffin).ToString());
            SetValue(foodText, $"{System.Math.Floor(grid.Stock.AvailableFood)}");
            if(foodText)foodText.color=grid.Economy.LastFoodShortage>0m?new Color(1f,.45f,.40f):Color.white;
            SetValue(waterText, grid.Stock.Get(ResourceStock.Water).ToString());
            if(waterText)waterText.color=grid.Economy.WaterRequired&&grid.Economy.LastWaterShortage>0?new Color(1f,.45f,.40f):Color.white;
            SetValue(residentsText, grid.Economy.Residents.ToString());
            SetValue(placesText, grid.Economy.HousingCapacity.ToString());
            UpdateTickCells();
            UpdateCalendar();
            UpdateStock();
            LayoutTopHud();
            if (!catalogueOpen) return;

            if (!grid.StartupComplete && starterProgressText)
                starterProgressText.text = "Ожидаем завершения строительства\n" + grid.StarterProgress;

            foreach (var card in cards)
            {
                var d = card.Definition;
                int limit = grid.BuildingLimit(d);
                bool unlocked = grid.StarterAvailable(d) && grid.TownHallLevel >= d.requiredTownHallLevel && grid.CanAddBuilding(d);
                bool affordable = unlocked && d.CanStartConstruction(grid.Stock);
                string label = !grid.StartupComplete && !grid.StarterAvailable(d) ? "Обучение" : grid.TownHallLevel < d.requiredTownHallLevel ? $"Ратуша ур. {d.requiredTownHallLevel}" : limit > 0 ? $"{grid.CountBuildings(d)}/{limit}" : $"{d.footprint.x} × {d.footprint.y}";
                if (card.Limit.text != label) card.Limit.text = label;
                card.Limit.color = unlocked ? Color.white : new Color(1f, .55f, .48f);
                card.Handle.color = affordable ? MobileUI.Action : MobileUI.Well;
                if(card.Duration){string duration=$"{Mathf.CeilToInt(d.constructionSeconds/grid.Economy.Research.ConstructionSpeed)} с";if(card.Duration.text!=duration)card.Duration.text=duration;}
                foreach (var cost in card.Costs)
                    cost.label.color = grid.Stock.CanAfford(cost.id, cost.amount) ? Color.white : new Color(1f, .55f, .48f);
            }
        }

        void SetValue(Text target, string value)
        {
            if (target && target.text != value)
            {
                target.text = value;
            }
        }

        void OnDestroy()
        {
            if(active==this)active=null;
            if(feedbackRoot)Destroy(feedbackRoot.gameObject);
            if (toggle) Destroy(toggle.gameObject);
            if (topBarRoot) Destroy(topBarRoot.gameObject);
            if (gameMenuRoot) Destroy(gameMenuRoot.gameObject);
            if (infoOverlay) Destroy(infoOverlay.gameObject);
        }

        static RectTransform Make(string name, Transform parent)
        {
            var obj = new GameObject(name, typeof(RectTransform));
            obj.layer = parent.gameObject.layer;
            var rt = (RectTransform)obj.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        static void Stretch(RectTransform rt, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        Text MakeButton(RectTransform rt, string value, int size, UnityEngine.Events.UnityAction action)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.color = ButtonColor;
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = img;
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            MobileUI.ButtonFeedback(button);
            button.onClick.AddListener(action);
            var child = Make("Label", rt);
            Stretch(child, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            return AddText(child, value, size);
        }

        Text AddText(RectTransform rt, string value, int size)
        {
            var t = rt.GetComponent<Text>();
            if (!t)
            {
                if (rt.GetComponent<Graphic>())
                {
                    rt = Make("TextLabel", rt);
                    Stretch(rt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                }
                t = rt.gameObject.AddComponent<TownText>();
            }
            t.font = font;
            t.text = value;
            t.fontSize = size;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white;
            t.raycastTarget = false;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 10;
            t.resizeTextMaxSize = size;
            return t;
        }
    }
}
