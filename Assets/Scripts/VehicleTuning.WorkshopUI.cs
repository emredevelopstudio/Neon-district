using UnityEngine;

public sealed partial class VehicleTuning
{
    private enum WorkshopPage { Root, Parts, Stages, Sliders, Detail, Dyno, Optics, VisualPart }
    private WorkshopPage workshopPage;
    private int rootSelection, partSelection, stageSelection, stageItem;
    private GUIStyle workshopText, workshopHit, workshopThumb;
    private Font workshopTypeface, workshopSymbols, workshopLight, workshopSemibold;
    private WorkshopPage renderedWorkshopPage;
    private bool workshopPageSeen;
    private float workshopPageStarted, workshopCardStarted;
    private int workshopCardDirection;
    private Texture2D workshopVignette, workshopSliderVignette;
    private Texture2D[] workshopStageAtlases;
    private static readonly string[] WorkshopSections = {
        "Leistung", "Fahrwerk", "Bremsen & Reifen", "Antrieb", "Optik", "Werkstatt verlassen"
    };
    private static readonly int[] WorkshopSectionIds = { 1, 2, 4, 5, 3 };
    private Texture2D workshopCatalogAtlas;
    private static readonly Color Ink = new Color(.94f, .95f, .95f);
    private static readonly Color SoftInk = new Color(.72f, .76f, .78f);
    private static readonly Color Rule = new Color(.81f, .85f, .87f, .22f);
    private static readonly Color Blue = new Color(.14f, .64f, .90f);
    private static readonly Color Gold = new Color(1f, .90f, .47f);
    private static readonly Color Lime = new Color(.72f, .91f, .44f);
    private static readonly Color Loss = new Color(1f, .66f, .51f);
    private static readonly Rect WorkshopPartsButton = new Rect(128, 865, 340, 51);

    private static float WorkshopUiScale => Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
    private static Vector2 WorkshopUiOffset(float scale) =>
        new Vector2((Screen.width - 1920f * scale) / 2f, (Screen.height - 1080f * scale) / 2f);

    private int PartMenuCount => MenuGroups[mainCategory].Length;
    private bool IsWorkshopCarousel => workshopPage == WorkshopPage.Stages || workshopPage == WorkshopPage.Parts && mainCategory != 3;

    private bool HandleWorkshopNavigation()
    {
        var pad = ReadWorkshopPad();
        bool keyboard = NeonInputBindings.ReadKey(KeyCode.Escape, true) || NeonInputBindings.ReadKey(KeyCode.Return, true) ||
            NeonInputBindings.ReadKey(KeyCode.LeftArrow, true) || NeonInputBindings.ReadKey(KeyCode.RightArrow, true) ||
            NeonInputBindings.ReadKey(KeyCode.UpArrow, true) || NeonInputBindings.ReadKey(KeyCode.DownArrow, true);
        keyboard|=VisualWorkshopOpen&&(NeonInputBindings.ReadKey(KeyCode.F1,true)||NeonInputBindings.ReadKey(KeyCode.F2,true)||NeonInputBindings.ReadKey(KeyCode.F3,true)||NeonInputBindings.ReadKey(KeyCode.F4,true));
        if (keyboard || Input.GetMouseButtonDown(0)) workshopUsingPad = false;
        if (pad.Any && !keyboard) workshopUsingPad = true;
        if(VisualWorkshopOpen) { HandleVisualNavigation(pad); return true; }
        if (NeonInputBindings.ReadKey(KeyCode.Escape, true) || pad.Back)
        {
            BackInWorkshop();
            return true;
        }
        if (NeonInputBindings.ReadKey(KeyCode.Return, true) || NeonInputBindings.ReadKey(KeyCode.KeypadEnter, true) || pad.Accept)
        {
            ConfirmWorkshopMenu();
            return true;
        }
        if (workshopPage == WorkshopPage.Dyno) return false;
        if (workshopPage == WorkshopPage.Sliders && mainCategory != 1 && (NeonInputBindings.ReadKey(KeyCode.Tab, true) || pad.Parts))
        {
            OpenPartsCarousel();
            return true;
        }
        int horizontal = (NeonInputBindings.ReadKey(KeyCode.RightArrow, true) ? 1 : 0) -
            (NeonInputBindings.ReadKey(KeyCode.LeftArrow, true) ? 1 : 0);
        int vertical = (NeonInputBindings.ReadKey(KeyCode.DownArrow, true) ? 1 : 0) -
            (NeonInputBindings.ReadKey(KeyCode.UpArrow, true) ? 1 : 0);
        if (horizontal == 0) horizontal = pad.Horizontal;
        if (vertical == 0) vertical = pad.Vertical;
        if (workshopPage == WorkshopPage.Stages && horizontal != 0)
            SetCarouselFocus(CarouselIndex(stageSelection + horizontal, WorkshopMax(stageItem) + 1));
        else if (IsWorkshopCarousel && horizontal != 0)
            SetCarouselFocus(CarouselIndex(partSelection + horizontal, NeonWorkshopCatalog.Group(mainCategory).Length));
        else if (vertical != 0) MoveWorkshopCursor(vertical);
        if (workshopPage == WorkshopPage.Detail || workshopPage == WorkshopPage.Sliders)
        {
            if (NeonInputBindings.GetDown(NeonInputBindings.Action.ShopCompare) || pad.Compare) SetComparison(!comparing);
            if (horizontal != 0) SetWorkshopLevel(WorkshopLevel(CurrentMenuItem) + horizontal);
        }
        return false;
    }

    private static int CarouselIndex(int index, int count) => (index + count) % count;

    private void OpenWorkshopSection(int index)
    {
        rootSelection = index;
        if (index == WorkshopSections.Length - 1)
        {
            CloseShop(false);
            return;
        }
        int category = WorkshopSectionIds[index];
        workshopPage = category == 3 ? NeonVisualParts.EnabledFor(profile.VehicleId) ? WorkshopPage.Optics : WorkshopPage.Parts : category == 1 ? WorkshopPage.Parts : WorkshopPage.Sliders;
        if(category==3&&NeonVisualParts.EnabledFor(profile.VehicleId)) EnterVisualWorkshop();
        partSelection = 0;
        while (partSelection + 1 < MenuGroups[category].Length && !MenuItemAvailable(MenuGroups[category][partSelection]))
            partSelection++;
        SelectMainCategory(category);
    }

    private void MoveWorkshopCursor(int direction)
    {
        if (workshopPage == WorkshopPage.Root)
        {
            rootSelection = Mathf.Clamp(rootSelection + direction, 0, WorkshopSections.Length - 1);
            return;
        }
        if (workshopPage != WorkshopPage.Parts && workshopPage != WorkshopPage.Sliders) return;
        int[] group = MenuGroups[mainCategory];
        for (int i = partSelection + direction; i >= 0 && i < PartMenuCount; i += direction)
        {
            if (!MenuItemAvailable(group[i])) continue;
            partSelection = i;
            if (workshopPage == WorkshopPage.Sliders)
            {
                SelectMenuItem(group[i]);
                SetStationCamera();
            }
            return;
        }
    }

    private void OpenWorkshopPart(int index)
    {
        partSelection = index;
        workshopPage = WorkshopPage.Detail;
        SelectMenuItem(MenuGroups[mainCategory][index]);
        SetStationCamera();
    }

    private void OpenPowerTile(int index)
    {
        partSelection = index;
        OpenStageList(NeonWorkshopCatalog.Group(mainCategory)[index]);
    }

    private void OpenPartsCarousel()
    {
        FinishWorkshopPreview(false, true);
        partSelection = 0;
        workshopPage = WorkshopPage.Parts;
        SetStationCamera();
    }

    private void OpenStageList(int item)
    {
        stageItem = item;
        stageSelection = WorkshopLevel(item, true);
        SelectMenuItem(item);
        workshopPage = WorkshopPage.Stages;
        SetStationCamera();
    }

    private void OpenStageDetail(int level)
    {
        stageSelection = level;
        workshopPage = WorkshopPage.Detail;
        SetWorkshopLevel(level);
        SetStationCamera();
    }

    private void ConfirmWorkshopMenu()
    {
        if (WorkshopTransitioning) return;
        switch (workshopPage)
        {
            case WorkshopPage.Optics: OpenVisualPoint(visualPoint); break;
            case WorkshopPage.VisualPart: ConfirmVisualPart(); break;
            case WorkshopPage.Root:
                OpenWorkshopSection(rootSelection);
                break;
            case WorkshopPage.Parts:
                if (mainCategory != 3) OpenPowerTile(partSelection);
                else if (MenuItemAvailable(MenuGroups[mainCategory][partSelection])) OpenWorkshopPart(partSelection);
                break;
            case WorkshopPage.Stages:
                OpenStageDetail(stageSelection);
                break;
            case WorkshopPage.Detail:
            case WorkshopPage.Sliders:
                if (!comparing && WorkshopSelectionChanged && FinishWorkshopPreview(true, true))
                {
                    notice = workshopPage == WorkshopPage.Sliders ? "Einstellungen gespeichert" : "Eingebaut und gespeichert";
                    noticeUntil = Time.time + 2.5f;
                }
                break;
            case WorkshopPage.Dyno:
                StartDynoRun();
                break;
        }
    }

    private void BackInWorkshop()
    {
        if(VisualWorkshopOpen){BackFromVisual();return;}
        switch (workshopPage)
        {
            case WorkshopPage.Root:
                CloseShop(false);
                return;
            case WorkshopPage.Detail:
                if (mainCategory != 3) stageSelection = WorkshopLevel(CurrentMenuItem, true);
                FinishWorkshopPreview(false, true);
                if (mainCategory != 3)
                {
                    SelectMenuItem(stageItem);
                    workshopPage = WorkshopPage.Stages;
                }
                else workshopPage = WorkshopPage.Parts;
                break;
            case WorkshopPage.Stages:
                FinishWorkshopPreview(false, true);
                workshopPage = WorkshopPage.Parts;
                break;
            case WorkshopPage.Parts when mainCategory != 1 && mainCategory != 3:
                workshopPage = WorkshopPage.Sliders;
                partSelection = 0;
                SelectMenuItem(MenuGroups[mainCategory][0]);
                break;
            case WorkshopPage.Sliders when mainCategory == 1:
                OpenPartsCarousel();
                return;
            case WorkshopPage.Dyno:
                if (workshopDyno.IsActive) { StopDynoRun(true); return; }
                if (workshopStation != 0) { ReturnToWorkshopCenter(); return; }
                workshopPage = WorkshopPage.Parts;
                break;
            default:
                FinishWorkshopPreview(false, true);
                workshopPage = WorkshopPage.Root;
                SelectMainCategory(0);
                break;
        }
        SetStationCamera();
    }

    private int WorkshopLevel(int item, bool installed = false)
    {
        if (NeonWorkshopCatalog.Contains(item))
        {
            int stored = installed ? profile.GetSavedLevel(item) : profile.GetLevel(item);
            if (stored > 0) return stored - 1;
            return profile.LegacyCatalogVariant(item, settingOriginal[0]);
        }
        if (item < NitroItem) return installed ? profile.GetSavedLevel(item) : profile.GetLevel(item);
        return (installed || comparing ? settingOriginal : settingPreview)[item - NitroItem];
    }

    private int WorkshopMax(int item) => item == GearsItem ? MaxGearCount : item == NitroItem ? 3 :
        item == WhistleItem ? 1 : NeonWorkshopCatalog.Contains(item) ? profile.MaxLevel(item) - 1 : profile.MaxLevel(item);

    private int LegacyCatalogLevel(int item) => profile.LegacyCatalogLevel(item, settingOriginal[0]);

    private bool HasLegacyCatalogPart(int item) => NeonWorkshopCatalog.Contains(item) && profile.GetSavedLevel(item) == 0 && LegacyCatalogLevel(item) > 0;

    private bool WorkshopPartOwned(int item, int level) =>
        NeonWorkshopCatalog.Contains(item) ? profile.OwnsCatalogPart(item, level, settingOriginal[0]) :
        profile.OwnsPart(item, level, WorkshopLevel(item, true));

    private int WorkshopPartPrice(int item, int level) =>
        NeonPlayerPropertyCatalog.DiscountedPartPrice(profile.PartPrice(item, level, settingOriginal[0]));

    private int WorkshopPreviewPrice => profile.PreviewPrice(settingOriginal[0], settingPreview[0]);
    private int WorkshopMissingClubRank(int item, int level) => NeonSaveSystem.LocalGarage == null ? 0 :
        profile.MissingClubRank(item, level, settingOriginal[0], NeonLateShift.Rank);
    private int WorkshopMissingCredits(int price) => NeonSaveSystem.LocalGarage?.MissingCredits(price) ?? 0;

    private bool WorkshopPartEquipped(int item, int level) => WorkshopLevel(item, true) == level && !HasLegacyCatalogPart(item);

    private void SetWorkshopLevel(int level)
    {
        if (comparing || WorkshopTransitioning || workshopDyno.IsActive) return;
        int item = CurrentMenuItem;
        int value = Mathf.Clamp(level, item == GearsItem ? MinGearCount : 0, WorkshopMax(item));
        if (NeonWorkshopCatalog.Contains(item))
        {
            bool originalStock = value == 0 && profile.GetSavedLevel(item) == 0 && LegacyCatalogLevel(item) == 0;
            profile.SetPreviewLevel(item, originalStock ? 0 : value + 1);
            return;
        }
        if (WorkshopLevel(item) != value) ChangeLevel(value - WorkshopLevel(item));
    }

    private bool WorkshopSelectionChanged
    {
        get
        {
            for (int i = 0; i < settingPreview.Length; i++)
                if (settingPreview[i] != settingOriginal[i]) return true;
            return profile.HasPreviewChanges;
        }
    }

    private string WorkshopPartName(int item)
    {
        switch (item)
        {
            case 9: return "Fahrwerkshöhe";
            case 16: return "Motorblock";
            case 17: return "Turbo";
            case 18: return "Steuergerät";
            case 19: return "Getriebe (Neon District)";
            case 21: return "Federhärte";
            case 20: return "Bremskraft";
            case 22: return "Reifenabstimmung (bisherig)";
            case 24: return "Abgasanlage";
            case 25: return "Antriebsart";
            case 30: return "Kühlung";
            case NitroItem: return "Nitro";
            case GearsItem: return "Anzahl Gänge";
            case WhistleItem: return "Turbo-Zischen";
            default: return profile.Categories[item];
        }
    }

    private string WorkshopOption(int item, bool installed = false)
    {
        int level = WorkshopLevel(item, installed);
        if (NeonWorkshopCatalog.Contains(item))
        {
            int stored = installed ? profile.GetSavedLevel(item) : profile.GetLevel(item);
            return stored == 0 && LegacyCatalogLevel(item) > 0 ? "Bisheriger Einbau" : NeonWorkshopCatalog.Get(item).Variants[level].Name;
        }
        if (item == GearsItem) return level + " Gänge";
        if (item == WhistleItem) return level == 0 ? "Aus" : "Ein";
        if (item == SuperchargerItem && level == 0) return "Serienantrieb";
        if (item == 17 && level == 0 && !car.ActivePhysicsProfile.usesForcedInduction) return "Serie · Saugmotor";
        if (item == NeonTuningProfile.HandlingStyleCategory)
            return level <= 0 ? "Drift-Setup" : level == 1 ? "Drift-betont" : level == 2 ? "Serie" : level == 3 ? "Grip-betont" : "Grip-Setup";
        return profile.OptionName(item);
    }

    private string WorkshopDescription(int item)
    {
        if (NeonWorkshopCatalog.Contains(item)) return NeonWorkshopCatalog.Get(item).Description;
        switch (item)
        {
            case NeonTuningProfile.HandlingStyleCategory: return "Ganz links Drift-Setup: 52° Lenkwinkel, Driftreifen hinten, gesperrtes Differenzial. Zum Driften Fahrhilfen aus (V). " +
                "Ganz rechts Grip-Setup: griffigere Reifen, direktere Lenkung, steifere Stabilisatoren. Mitte: Serie.";
            case NeonTuningProfile.DifferentialAdjustment: return "Bestimmt die Sperrwirkung des eingebauten Differenzials.";
            case NeonTuningProfile.HandbrakeAdjustment: return "Stimmt das Bremsmoment der eingebauten Handbremse ab.";
            case 9: return "Die Höhe ändert sich in 2-cm-Schritten. Tiefer bedeutet weniger Federweg.";
            case 21: return "Je Stufe 15 % härtere Federn gegen Nick- und Wankbewegungen.";
            case NeonTuningProfile.DamperCategory: return "Je Stufe 15 % mehr Dämpfung beim Ein- und Ausfedern.";
            case NeonTuningProfile.AntiRollCategory: return "Je Stufe 15 % steifere Stabilisatoren gegen Seitenneigung.";
            case 20: return "Je Stufe 15 % mehr Bremsmoment. Die Reifen begrenzen die Verzögerung.";
            case 22: return "Griffigere Reifen übertragen mehr Seiten- und Längskraft.";
            case 16: return "Der Motorblock hebt Leistung und Drehmoment an. Höhere Stufen können passende Nebenbauteile mit einbauen.";
            case NeonTuningProfile.CylinderHeadCategory: return "Bearbeitete Kanäle verbessern den Gaswechsel. Das erweitert das nutzbare Drehmomentband.";
            case NeonTuningProfile.CamshaftCategory: return "Andere Ventilsteuerzeiten verschieben die Leistungsentfaltung in Richtung höherer Drehzahlen.";
            case NeonTuningProfile.IgnitionCategory: return "Die Zündabstimmung verbessert das Drehmoment bei niedriger Drehzahl und hebt die verfügbare Leistung an.";
            case 17: return "Der Abgasturbo baut seinen Ladedruck mit steigender Drehzahl auf. Er ersetzt einen eingebauten Kompressor.";
            case SuperchargerItem: return "Der Riemenantrieb liefert Ladedruck früh im Drehzahlband. Der Kompressor ersetzt einen eingebauten Nachrüstturbo.";
            case 19: return "Engere mittlere Gänge und kürzere Schaltpausen halten den Motor im Leistungsband. Der höchste Gang folgt der Fahrzeugkalibrierung.";
            case 18: return "Die Motorsteuerung stimmt Zündung und Einspritzung auf die eingebauten Bauteile ab.";
            case 24: return "Die abgestimmte Abgasanlage unterstützt den Gaswechsel und erhöht das Leistungspotenzial des Motorpakets.";
            case 26: return "Die Ansaugung führt dem Motor mehr Luft zu. Der Leistungszuwachs hängt vom restlichen Motorpaket ab.";
            case 27: return "Das Kraftstoffsystem stellt die nötige Versorgung für höhere Last und stärkere Motorstufen bereit.";
            case 28: return "Die Ladeluftkühlung senkt die Temperatur der verdichteten Ansaugluft.";
            case 29: return "Verstärkte Motorinnereien schaffen Reserven für höhere Drehmomentstufen.";
            case 30: return "Die Motorkühlung schafft thermische Reserven für höhere Motorstufen. Kühlung und Ladeluftkühlung lassen sich getrennt abstimmen.";
            case 10: return "Diese Lackierung verändert die Karosseriefarbe. Die Werkstattvorschau zeigt sie direkt am Fahrzeug unter der Beleuchtung der Kabine.";
            case 11: return "Die Lackoberfläche beeinflusst Glanz und Reflexionen der Karosserie.";
            case 7: return "Die gewählte Oberfläche färbt die Felgen des eingebauten Radsatzes.";
            case 8: return "Die Beschichtung ändert die sichtbare Farbe der Bremssättel.";
            case 12: return "Die Tönung verändert die Lichtdurchlässigkeit der vorhandenen Scheiben.";
            case NitroItem:
                var bottle = GetComponent<VehicleNitro>();
                int level = WorkshopLevel(item);
                float duration = bottle.DurationForLevel(level);
                string nitroKey = NeonInputBindings.Label(NeonInputBindings.Action.Nitro);
                return $"Nitro liefert mit {nitroKey} zusätzlichen Schub beim Beschleunigen. Die gewählte Füllung reicht für {duration:0} Sekunden am Stück.";
            case GearsItem: return "Verteilt die vorhandene Übersetzung auf die gewählte Gangzahl. Mehr Gänge ändern die Gangabstufung.";
            case WhistleItem: return "Schaltet das hörbare Ablassgeräusch der Aufladung ein oder aus.";
            default: return profile.Describe(item);
        }
    }

    private void DrawWorkshopMenu()
    {
        if (workshopText == null)
        {
            workshopSymbols = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            workshopTypeface = Resources.Load<Font>("NeonWorkshopBarlowRegular") ?? workshopSymbols;
            workshopLight = Resources.Load<Font>("NeonWorkshopBarlowLight") ?? workshopTypeface;
            workshopSemibold = Resources.Load<Font>("NeonWorkshopBarlowSemiBold") ?? workshopTypeface;
            workshopText = new GUIStyle { font = workshopTypeface, padding = new RectOffset() };
            workshopHit = new GUIStyle();
            workshopThumb = new GUIStyle { fixedWidth = 24f, fixedHeight = 24f };
            workshopVignette = CreateWorkshopVignette(false);
            workshopSliderVignette = CreateWorkshopVignette(true);
            workshopStageAtlases = new Texture2D[6];
            for (int i = 0; i < workshopStageAtlases.Length; i++)
                workshopStageAtlases[i] = Resources.Load<Texture2D>("NeonWorkshopStageAtlas" + i);
            workshopCatalogAtlas = Resources.Load<Texture2D>("NeonWorkshopCatalogAtlas");
        }
        Matrix4x4 previous = GUI.matrix;
        float scale = WorkshopUiScale;
        GUI.matrix = Matrix4x4.TRS(WorkshopUiOffset(scale), Quaternion.identity, new Vector3(scale, scale, 1f));
        bool enabled = GUI.enabled;
        GUI.enabled = enabled && !WorkshopTransitioning;
        if(!VisualWorkshopOpen) GUI.DrawTexture(new Rect(0, 0, 1920, 1080), workshopPage == WorkshopPage.Sliders ? workshopSliderVignette : workshopVignette);
        if (!workshopPageSeen || renderedWorkshopPage != workshopPage)
        {
            workshopPageSeen = true; renderedWorkshopPage = workshopPage;
            workshopPageStarted = Time.unscaledTime;
        }
        var menuMatrix = GUI.matrix;
        var menuColor = GUI.color;
        float enter = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Time.unscaledTime - workshopPageStarted) / .18f));
        GUI.matrix *= Matrix4x4.Translate(new Vector3(20f * (1f - enter), 0f, 0f));
        GUI.color = new Color(menuColor.r, menuColor.g, menuColor.b, menuColor.a * Mathf.Lerp(.25f, 1f, enter));
        switch (workshopPage)
        {
            case WorkshopPage.Optics: DrawVisualOverview();break;
            case WorkshopPage.VisualPart: DrawVisualPart();break;
            case WorkshopPage.Root: DrawWorkshopList(true); break;
            case WorkshopPage.Parts:
                if (mainCategory != 3) DrawWorkshopCarousel(WorkshopSections[rootSelection].ToUpperInvariant() + "  ›  TEILE",
                    NeonWorkshopCatalog.Group(mainCategory), partSelection);
                else DrawWorkshopList(false);
                break;
            case WorkshopPage.Stages:
                DrawWorkshopCarousel(WorkshopPartName(stageItem).ToUpperInvariant() + "  ›  VARIANTEN", null, stageSelection);
                break;
            case WorkshopPage.Sliders: DrawWorkshopSliders(); break;
            case WorkshopPage.Detail: DrawWorkshopDetail(); break;
            case WorkshopPage.Dyno: DrawWorkshopDyno(); break;
        }
        GUI.matrix = menuMatrix;
        GUI.color = menuColor;
        if (!VisualWorkshopOpen)
        {
            WorkshopFooter();
            var garage = NeonSaveSystem.LocalGarage;
            if (garage != null)
            {
                var perk = NeonPlayerPropertyCatalog.WorkshopBenefit;
                string balance = $"Guthaben {NeonGarageInventory.FormatCredits(garage.Credits)}";
                if (perk != null) balance += $" · {perk.Name} −{perk.WorkshopDiscount} % auf Teile";
                Panel(new Rect(1240, 16, 532, 38), new Color(.03f, .06f, .08f, .88f), 3);
                WorkshopLabel(new Rect(1252, 16, 508, 38), balance, 22, Ink, TextAnchor.MiddleRight);
            }
        }
        if (WorkshopTransitioning || Time.time < noticeUntil)
        {
            Panel(new Rect(704, 50, 512, 38), new Color(.03f, .06f, .08f, .88f), 3);
            WorkshopLabel(new Rect(704, 50, 512, 38), WorkshopTransitioning ? transitionMessage : notice,
                22, Ink, TextAnchor.MiddleCenter);
        }
        GUI.enabled = enabled;
        GUI.matrix = previous;
    }

    private static Texture2D CreateWorkshopVignette(bool sliders)
    {
        const int width = 96, height = 54;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) {
            name = "Workshop edge shading", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
        };
        var colors = new Color[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float dx = (x / (width - 1f) - .5f) * 2f;
            float dy = (y / (height - 1f) - .5f) * 2f;
            float side = sliders ? .25f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.15f, .62f, dx)) : 0f;
            float edge = Mathf.Clamp01(dx * dx * .20f + dy * dy * .58f + side);
            colors[y * width + x] = new Color(.008f, .018f, .024f, edge);
        }
        texture.SetPixels(colors);
        texture.Apply(false, true);
        return texture;
    }

    private void DrawWorkshopList(bool root)
    {
        float x = root ? 1260f : 128f;
        Panel(new Rect(x, 128, 512, root ? 601 : 650), new Color(.045f, .065f, .085f, .72f));
        Line(x + 24, 184, 464);
        WorkshopLabel(new Rect(x + 24, 137, 464, 46), root ? "TUNINGWERKSTATT" : "OPTIK", 34, Ink, bold: true);
        int count = root ? WorkshopSections.Length : PartMenuCount;
        for (int i = 0; i < count; i++)
        {
            int item = root ? i : MenuGroups[mainCategory][i];
            bool available = root || MenuItemAvailable(item);
            Rect row = new Rect(x + 16, 207 + i * 66, 480, 58);
            bool focused = (root ? rootSelection : partSelection) == i;
            if (focused) { Panel(row, new Color(.26f, .44f, .55f, .40f)); Panel(new Rect(row.x, row.y, 4, row.height), Blue); }
            Color ink = focused ? Color.white : available ? SoftInk : new Color(.42f, .45f, .48f);
            WorkshopLabel(new Rect(row.x + 16, row.y, 420, 58), root ? WorkshopSections[i] : WorkshopPartName(item), 31, ink, bold: focused);
            WorkshopLabel(new Rect(row.x + 439, row.y, 32, 58), "›", 35, ink, TextAnchor.MiddleCenter);
            Line(row.x + 8, row.yMax + 2, 464);
            if (available && GUI.Button(row, GUIContent.none, workshopHit))
            {
                if (root) OpenWorkshopSection(i); else OpenWorkshopPart(i);
            }
        }
        if (!root) return;
        var villa = NeonPlayerPropertyCatalog.Find(NeonMeditationVilla.PropertyId);
        var saCala = NeonPlayerPropertyCatalog.Find(NeonVillaGarageStorage.PrimaryHomeId);
        WorkshopLabel(new Rect(x + 24, 625, 464, 36),
            $"{villa.Name} · {villa.WorkshopDiscount} % Teilerabatt · {villa.Capacity} Stellplätze", 21, SoftInk);
        WorkshopLabel(new Rect(x + 24, 666, 464, 36),
            $"{saCala.Name} · {saCala.WorkshopDiscount} % Teilerabatt · +{saCala.EventBonus} % Zeitrennen/Drift", 21, SoftInk);
    }

    private void DrawWorkshopCarousel(string title, int[] parts, int selection)
    {
        bool stages = parts == null;
        int count = stages ? WorkshopMax(stageItem) + 1 : parts.Length;
        Panel(new Rect(0, 0, 1920, 1080), new Color(.012f, .034f, .062f, .83f));
        WorkshopLabel(new Rect(128, 61, 880, 48), title, 29, SoftInk, bold: true);
        PowertrainMetrics motor = savedPartsMetrics ?? car.AppliedPowertrain;
        RefreshInstalledEstimate(motor, false);
        var shown = installedEstimate;
        if (stages)
        {
            RefreshPowertrainPreview();
            motor = previewPartsMetrics ?? motor;
            shown = previewEstimate;
        }
        DrawWorkshopSummary(motor, savedPartsMetrics ?? car.AppliedPowertrain, shown, installedEstimate, stages);
        if (stages)
        {
            var baseline = savedPartsMetrics ?? car.AppliedPowertrain;
            string change = "Vorschau gegenüber Einbau: " + (motor.PeakPowerPS - baseline.PeakPowerPS).ToString("+0.0;-0.0;0.0") + " PS   ·   " +
                (motor.PeakTorqueNm - baseline.PeakTorqueNm).ToString("+0.0;-0.0;0.0") + " Nm";
            change = stageItem switch {
                NeonWorkshopCatalog.Clutch => $"Schaltpause: {baseline.ShiftDurationSeconds:0.000} → {motor.ShiftDurationSeconds:0.000} s",
                NeonWorkshopCatalog.Tires => $"Reifen-Seitenhaftung: {profile.CatalogTireSideGrip(true):0.00} → {profile.CatalogTireSideGrip():0.00}",
                NeonWorkshopCatalog.Brakes => $"Bremsmoment: {profile.ServiceBrakeTorque(true):0} → {profile.ServiceBrakeTorque():0} Nm",
                NeonWorkshopCatalog.Handbrake => $"Handbremsmoment: {profile.HandbrakeTorque(true):0} → {profile.HandbrakeTorque():0} Nm",
                NeonWorkshopCatalog.Differential => $"Zusätzliche Sperrwirkung: {100f * profile.DifferentialKitLock(true):0.0} → {100f * profile.DifferentialKitLock():0.0} Punkte",
                NeonWorkshopCatalog.Suspension => $"Federsteifigkeit: {profile.SpringKitMultiplier(true):0.00} → {profile.SpringKitMultiplier():0.00}",
                NeonWorkshopCatalog.Sway => $"Stabilisatorsteifigkeit: {profile.AntiRollScale(true):0.00} → {profile.AntiRollScale():0.00}",
                NeonWorkshopCatalog.Nitro => "Nitro-Vorschau: Beschleunigung mit voller Flasche · Motorwerte ohne Nitro",
                _ => change
            };
            WorkshopLabel(new Rect(128, 898, 1664, 35), change, 24, SoftInk, TextAnchor.MiddleCenter);
        }

        Matrix4x4 cardsMatrix = GUI.matrix;
        float slide = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Time.unscaledTime - workshopCardStarted) / .16f));
        GUI.matrix *= Matrix4x4.Translate(new Vector3(workshopCardDirection * 48f * slide, 0f, 0f));
        int firstSide = count >= 3 ? -1 : 0;
        int lastSide = count >= 2 ? 1 : 0;
        for (int side = firstSide; side <= lastSide; side++)
        {
            int index = CarouselIndex(selection + side, count);
            int item = stages ? stageItem : parts[index];
            int level = stages ? index : WorkshopLevel(item, true);
            bool focused = side == 0;
            float x = 704 + 576 * side;
            Rect frame = new Rect(x - 30, 256, 572, 572);
            if (focused)
            {
                Panel(frame, new Color(.18f, .23f, .29f, .86f));
                WorkshopFrame(frame, new Color(.71f, .81f, .90f, .58f));
            }
            else
            {
                Line(x, 257, 512);
                Line(x, 826, 512);
            }
            var variant = NeonWorkshopCatalog.Get(item).Variants[level];
            string name = stages ? variant.Name : WorkshopPartName(item).ToUpperInvariant();
            WorkshopLabel(new Rect(x + 8, 268, 496, 79), name,
                stages ? 31 : 36, focused ? Ink : SoftInk, TextAnchor.MiddleCenter, true, stages);
            Line(x, 352, 512);

            Color tier = WorkshopTierColor(variant.Grade);
            string status = WorkshopStageStatus(item, level);
            if (stages && focused && !WorkshopPartEquipped(item, level)) status = "Vorschau · " + status;
            string caption = stages ? (variant.Grade.Length == 0 ? status : variant.Grade + " · " + status) : WorkshopOption(item, true);
            WorkshopLabel(new Rect(x + 8, 358, 496, 60), caption, 25, tier, TextAnchor.MiddleCenter, wrap: true);
            Rect image = new Rect(x, 423, 512, 256);
            DrawWorkshopPartArt(image, item, level);
            WorkshopFrame(image, focused ? tier : Color.Lerp(Rule, tier, .45f));
            if (variant.Grade.Length > 0)
            {
                Rect badge = new Rect(x + 12, 434, 46, 42);
                Panel(badge, new Color(.033f, .059f, .087f, .90f), 3);
                WorkshopLabel(badge, variant.Grade.Substring(0, 1), 28, tier, TextAnchor.MiddleCenter, true);
            }
            if (stages)
            {
                int price = WorkshopPartPrice(item, level);
                if (price > 0) WorkshopLabel(new Rect(x + 15, 683, 482, 36), $"{price:N0} Cr", 27,
                    WorkshopMissingCredits(price) > 0 ? Loss : Gold, TextAnchor.MiddleRight, true);
            }
            if (GUI.Button(image, GUIContent.none, workshopHit))
            {
                GUI.matrix = cardsMatrix;
                ActivateCarouselEntry(index);
                return;
            }
            if (focused && WorkshopButton(new Rect(x + 62, 727, 388, 51),
                stages ? "Variante ansehen" : "Teile ansehen", Blue))
            {
                GUI.matrix = cardsMatrix;
                ActivateCarouselEntry(index);
                return;
            }
        }
        GUI.matrix = cardsMatrix;
        if (count > 1 && CarouselArrow(new Rect(39, 518, 74, 70), "‹"))
            SetCarouselFocus(CarouselIndex(selection - 1, count));
        if (count > 1 && CarouselArrow(new Rect(1807, 518, 74, 70), "›"))
            SetCarouselFocus(CarouselIndex(selection + 1, count));
        WorkshopLabel(new Rect(704, 850, 512, 39), $"{selection + 1} / {count}", 25, SoftInk, TextAnchor.MiddleCenter);
        if (workshopPage == WorkshopPage.Parts && mainCategory == 1 &&
            WorkshopButton(new Rect(1418, 849, 374, 48), "Leistungsprüfstand", new Color(.19f, .28f, .36f, .90f)))
        {
            workshopPage = WorkshopPage.Dyno;
            SetStationCamera();
        }
    }

    private void ActivateCarouselEntry(int index)
    {
        if (workshopPage == WorkshopPage.Stages) OpenStageDetail(index);
        else OpenPowerTile(index);
    }

    private void SetCarouselFocus(int index)
    {
        int previous = workshopPage == WorkshopPage.Stages ? stageSelection : partSelection;
        if (previous != index)
        {
            int count = workshopPage == WorkshopPage.Stages ? WorkshopMax(stageItem) + 1 : NeonWorkshopCatalog.Group(mainCategory).Length;
            workshopCardDirection = CarouselIndex(index - previous, count) == 1 ? 1 : -1;
            workshopCardStarted = Time.unscaledTime;
            noticeUntil = 0f;
        }
        if (workshopPage == WorkshopPage.Stages)
        {
            stageSelection = index;
            SetWorkshopLevel(index);
        }
        else partSelection = index;
    }

    private bool CarouselArrow(Rect area, string symbol)
    {
        WorkshopLabel(area, symbol, 58, Ink, TextAnchor.MiddleCenter);
        return GUI.Button(area, GUIContent.none, workshopHit);
    }

    private static void WorkshopFrame(Rect frame, Color color)
    {
        Panel(new Rect(frame.x, frame.y, frame.width, 2f), color);
        Panel(new Rect(frame.x, frame.yMax - 2f, frame.width, 2f), color);
        Panel(new Rect(frame.x, frame.y, 2f, frame.height), color);
        Panel(new Rect(frame.xMax - 2f, frame.y, 2f, frame.height), color);
    }

    private string WorkshopStageStatus(int item, int level)
    {
        if (WorkshopPartEquipped(item, level)) return "Eingebaut";
        int rank = WorkshopMissingClubRank(item, level);
        return rank != 0 ? NeonClubUnlocks.Requirement(rank) : WorkshopPartOwned(item, level) ? "Gekauft" : "Verfügbar";
    }

    private static Color WorkshopTierColor(string grade) => grade switch {
        "Elite" => Gold, "Racing" or "Racing+" => new Color(.76f, .59f, .98f),
        "Performance" or "Performance+" => new Color(.51f, .76f, .99f),
        "Sport" or "Sport+" => new Color(.52f, .94f, .65f), _ => SoftInk
    };

    private void DrawWorkshopSliders()
    {
        string section = mainCategory == 1 ? "NEON-DISTRICT-ERWEITERUNGEN" : WorkshopSections[rootSelection].ToUpperInvariant();
        WorkshopLabel(new Rect(1303, 76, 441, 44), section, 26, SoftInk, TextAnchor.MiddleCenter, true);
        int[] group = MenuGroups[mainCategory];
        float rowHeight = mainCategory == 2 ? 102.4f : 128f;
        for (int i = 0; i < group.Length; i++)
        {
            int item = group[i];
            bool focused = i == partSelection;
            bool available = MenuItemAvailable(item);
            float top = i == 0 ? 125 : 321 + (i - 1) * rowHeight;
            float bottom = i == 0 ? 284 : top + rowHeight;
            if (focused)
            {
                Rect outline = new Rect(1260, top - 2, 532, bottom - top + 4);
                Panel(outline, new Color(.71f, .80f, .85f, .19f), 3);
                Panel(new Rect(outline.x, outline.y, outline.width, 2), Rule);
                Panel(new Rect(outline.x, outline.yMax - 2, outline.width, 2), Rule);
                Panel(new Rect(outline.x, outline.y, 2, outline.height), Rule);
                Panel(new Rect(outline.xMax - 2, outline.y, 2, outline.height), Rule);
            }
            Line(1303, top, 441);
            bool stiffness = item == 21 || item == NeonTuningProfile.DamperCategory || item == NeonTuningProfile.AntiRollCategory;
            bool style = item == NeonTuningProfile.HandlingStyleCategory;
            string left = style ? "Drift" : item == 9 ? "Hoch" : item == 25 ? "Heck" : item == GearsItem ? "3" : stiffness ? "Weich" : "Serie";
            string right = style ? "Grip" : item == 9 ? "Tief" : item == 25 ? "Allrad" : item == GearsItem ? "9" : stiffness ? "Steif" : "Stufe 3";
            WorkshopLabel(new Rect(1302, top + 12, 120, 42), left, 27, SoftInk);
            string label = WorkshopPartName(item);
            WorkshopLabel(new Rect(1387, top + 12, 278, 42), style ? label.ToUpperInvariant() : label,
                label.Length > 20 ? 26 : 30, available ? Ink : SoftInk, TextAnchor.MiddleCenter, i == 0);
            WorkshopLabel(new Rect(1627, top + 12, 123, 42), right, 27, SoftInk, TextAnchor.MiddleRight);
            float sliderY = top + (i == 0 ? 103 : mainCategory == 2 ? 71 : 88);
            if (available) WorkshopSlider(item, i, sliderY, focused);
            else WorkshopLabel(new Rect(1303, sliderY - 20, 441, 40), "Teil erforderlich", 22, SoftInk, TextAnchor.MiddleCenter);
        }
        Line(1303, 284, 441);
        Line(1303, 321 + (group.Length - 1) * rowHeight, 441);
        int chosen = CurrentMenuItem;
        string value = WorkshopOption(chosen);
        int price = WorkshopPreviewPrice;
        int missing = WorkshopMissingCredits(price);
        if (!comparing && price > 0)
            value += missing > 0 ? $" · {missing:N0} Cr fehlen" : $" · {price:N0} Cr";
        WorkshopLabel(new Rect(1304, 846, 440, 28), value, 25, Ink, TextAnchor.MiddleCenter, true);
        WorkshopLabel(new Rect(1304, 878, 440, 68), WorkshopDescription(chosen), 22, SoftInk, TextAnchor.UpperCenter, wrap: true);
        Line(1304, 950, 440);
        if (mainCategory != 1 && WorkshopButton(WorkshopPartsButton, workshopUsingPad ? "Teile ansehen  [Y]" : "Teile ansehen  [TAB]", Blue))
            OpenPartsCarousel();
    }

    private void WorkshopSlider(int item, int index, float y, bool focused)
    {
        int min = item == GearsItem ? MinGearCount : 0;
        int max = WorkshopMax(item);
        int value = WorkshopLevel(item);
        const float x = 1316, width = 420;
        Panel(new Rect(x, y - 1, width, 2), focused ? Ink : Rule);
        for (int level = min; level <= max; level++)
        {
            float px = x + width * Mathf.InverseLerp(min, max, level);
            if (level == WorkshopLevel(item, true))
            {
                Panel(new Rect(px - 7, y - 7, 14, 14), SoftInk, 7);
                Panel(new Rect(px - 4, y - 4, 8, 8), new Color(.15f, .19f, .22f), 4);
            }
            else Panel(new Rect(px - 4, y - 4, 8, 8), Rule, 4);
            if (value != level) continue;
            if (focused) Panel(new Rect(px - 21, y - 21, 42, 42), Ink, 21);
            Panel(new Rect(px - 15, y - 15, 30, 30), new Color(.035f, .075f, .10f), 15);
            Panel(new Rect(px - 11, y - 11, 22, 22), Blue, 11);
        }
        if (comparing) return;
        float next = GUI.HorizontalSlider(new Rect(x - 12, y - 13, width + 24, 26), value, min, max, workshopHit, workshopThumb);
        if (Mathf.RoundToInt(next) != value)
        {
            partSelection = index;
            SelectMenuItem(item);
            SetStationCamera();
            SetWorkshopLevel(Mathf.RoundToInt(next));
        }
        if (focused && GUI.Button(new Rect(1219, y - 22, 40, 44), GUIContent.none, workshopHit)) SetWorkshopLevel(value - 1);
        if (focused && GUI.Button(new Rect(1794, y - 22, 40, 44), GUIContent.none, workshopHit)) SetWorkshopLevel(value + 1);
        if (focused)
        {
            WorkshopLabel(new Rect(1219, y - 22, 40, 44), "‹", 34, SoftInk, TextAnchor.MiddleCenter);
            WorkshopLabel(new Rect(1794, y - 22, 40, 44), "›", 34, SoftInk, TextAnchor.MiddleCenter);
        }
    }

    private void DrawWorkshopDetail()
    {
        bool performance = mainCategory != 3;
        if (performance) Panel(new Rect(0, 0, 1920, 1080), new Color(.008f, .025f, .044f, .925f));
        int item = CurrentMenuItem;
        int value = WorkshopLevel(item);
        bool changed = WorkshopSelectionChanged;
        bool equipped = WorkshopPartEquipped(item, value) && !changed;
        bool owned = item == WhistleItem || WorkshopPartOwned(item, value);
        int price = performance ? WorkshopPartPrice(item, value) : 0;
        int total = changed ? WorkshopPreviewPrice : price;
        int missing = WorkshopMissingCredits(total);
        Panel(new Rect(128, 128, 512, 824), new Color(.15f, .19f, .24f, performance ? .96f : .73f));
        Color border = new Color(.78f, .83f, .90f, .56f);
        Panel(new Rect(128, 128, 512, 2), border);
        Panel(new Rect(128, 950, 512, 2), border);
        Panel(new Rect(128, 130, 2, 820), border);
        Panel(new Rect(638, 130, 2, 820), border);
        WorkshopLabel(new Rect(146, 130, 476, 30), performance ? "•     NEON  /  PERFORMANCE     •••" : "•     NEON  /  KAROSSERIE     •••",
            19, SoftInk, TextAnchor.MiddleCenter, true);
        PartStrip(160, WorkshopPartName(item).ToUpperInvariant());
        Rect picture = new Rect(130, 224, 508, 256);
        if (performance) DrawWorkshopPartArt(picture, item, value);
        else DrawAppearanceBadge(picture, item);
        if (performance && changed)
        {
            Panel(new Rect(148, 239, 120, 35), new Color(.035f, .13f, .21f, .92f), 4);
            WorkshopLabel(new Rect(148, 239, 120, 35), "VORSCHAU", 21, new Color(.55f, .85f, 1f),
                TextAnchor.MiddleCenter, true);
        }
        int rank = performance ? WorkshopMissingClubRank(item, value) : 0;
        string availability = performance ? equipped ? "EINGEBAUT" : owned ? "IM BESITZ" : rank != 0 ? "CLUB-TEIL" : $"{price:N0} Cr" :
            owned ? "IM BESITZ" : "VERFÜGBAR";
        WorkshopLabel(new Rect(149, 421, 466, 48), availability,
            34, Gold, TextAnchor.MiddleRight, true);
        string partName = item == 10 ? "Karosserielack" : WorkshopPartName(item);
        string grade = performance ? NeonWorkshopCatalog.Get(item).Variants[value].Grade : "";
        PartStrip(480, performance ? WorkshopOption(item) : partName + " · " + WorkshopOption(item));
        WorkshopLabel(new Rect(152, 553, 464, 50), "Beschreibung", 30, Ink, bold: true);
        Line(152, 609, 464);
        WorkshopLabel(new Rect(152, 624, 464, 140), WorkshopDescription(item), 27, SoftInk, TextAnchor.UpperLeft, wrap: true);
        if (performance)
        {
            WorkshopLabel(new Rect(152, 770, 464, 34), grade, 22, WorkshopTierColor(grade));
            if (WorkshopButton(new Rect(152, 812, 464, 48), "Varianten ansehen", new Color(.18f, .27f, .34f, .92f)))
            {
                BackInWorkshop();
                return;
            }
        }
        else WorkshopLabel(new Rect(152, 820, 464, 36), (comparing ? "Vergleich · " : "") + $"Auswahl {value + 1} / {WorkshopMax(item) + 1}",
            23, SoftInk, TextAnchor.MiddleCenter);
        if (equipped) WorkshopLabel(new Rect(152, 880, 464, 48), "Derzeit eingebaut", 30, Ink, TextAnchor.MiddleCenter, true);
        else if (rank != 0) WorkshopLabel(new Rect(152, 880, 464, 48), NeonClubUnlocks.Requirement(rank), 27, Gold, TextAnchor.MiddleCenter, true);
        else if (!comparing && WorkshopButton(new Rect(152, 880, 464, 48), missing > 0 ? $"Dir fehlen {missing:N0} Cr" :
            total > 0 ? $"Kaufen & einbauen · {total:N0} Cr" : "Teil einbauen", missing > 0 ? new Color(.46f, .17f, .13f) : Blue))
            ConfirmWorkshopMenu();
        if (GUI.Button(new Rect(73, 321, 49, 60), GUIContent.none, workshopHit)) SetWorkshopLevel(value - 1);
        if (GUI.Button(new Rect(646, 321, 50, 60), GUIContent.none, workshopHit)) SetWorkshopLevel(value + 1);
        WorkshopLabel(new Rect(73, 321, 49, 60), "‹", 46, value > 0 ? Ink : Rule, TextAnchor.MiddleCenter);
        WorkshopLabel(new Rect(646, 321, 50, 60), "›", 46, value < WorkshopMax(item) ? Ink : Rule, TextAnchor.MiddleCenter);
        if (performance) DrawUpgradeComparison(item);
    }

    private void PartStrip(float y, string label)
    {
        Panel(new Rect(130, y, 508, 64), new Color(.91f, .92f, .92f));
        WorkshopLabel(new Rect(152, y, 464, 64), label, label.Length > 33 ? 26 : 31,
            new Color(.22f, .25f, .26f), bold: true, wrap: true);
    }

    private void DrawUpgradeComparison(int item)
    {
        RefreshPowertrainPreview();
        PowertrainMetrics baseline = savedPartsMetrics ?? car.AppliedPowertrain;
        PowertrainMetrics candidate = previewPartsMetrics ?? baseline;
        RefreshInstalledEstimate(baseline);
        var after = previewEstimate;
        var before = installedEstimate;
        DrawWorkshopSummary(candidate, baseline, after, before, true);
        Line(704, 252, 1088);
        WorkshopLabel(new Rect(704, 258, 512, 86), WorkshopPartName(item).ToUpperInvariant(), 40, SoftInk, TextAnchor.MiddleCenter, true);
        WorkshopLabel(new Rect(1280, 258, 512, 86), "Änderungen zum Einbau", 37, Ink, TextAnchor.MiddleCenter, true);
        Line(704, 348, 512);
        Line(1280, 348, 512);
        string installedLabel = "Eingebaut · " + WorkshopOption(item, true);
        WorkshopLabel(new Rect(712, 351, 496, 60), installedLabel, 25, Ink, TextAnchor.MiddleCenter, wrap: true);
        DrawWorkshopPartArt(new Rect(704, 420, 512, 256), item, WorkshopLevel(item, true));
        if (LegacyCatalogLevel(item) > 0 && !comparing && profile.GetLevel(item) > 0 &&
            WorkshopButton(new Rect(704, 700, 512, 45), "Bisherigen Einbau wiederherstellen", new Color(.19f, .27f, .33f, .72f)))
        {
            profile.SetPreviewLevel(item, 0);
            return;
        }
        if (item == NeonWorkshopCatalog.Block && !comparing && WorkshopButton(new Rect(704, 755, 512, 45), "Motor auf Serie zurückbauen", new Color(.19f, .27f, .33f, .72f)))
        {
            if (profile.ResetEnginePreviewToStock())
            {
                notice = "Serienmotor als Vorschau · mit Einbauen bestätigen";
                noticeUntil = Time.time + 3f;
            }
        }

        Spec(0, "0–100 km/h [s]", before.zeroTo100, after.zeroTo100, "0.00", true);
        Spec(1, "0–160 km/h [s]", before.zeroTo160, after.zeroTo160, "0.00", true);
        Spec(2, "Bremsmoment [Nm]", profile.ServiceBrakeTorque(true), profile.ServiceBrakeTorque(), "0", false);
        Spec(3, "Höchstgeschwindigkeit [km/h]", before.topSpeed, after.topSpeed, "0", false);
        Spec(4, "Motorleistung [PS]", baseline.PeakPowerPS, candidate.PeakPowerPS, "0", false);
        Spec(5, "Max. Drehmoment [Nm]", baseline.PeakTorqueNm, candidate.PeakTorqueNm, "0", false);
        if (item == NeonWorkshopCatalog.Clutch) Spec(6, "Schaltzeit [s]", baseline.ShiftDurationSeconds, candidate.ShiftDurationSeconds, "0.000", true);
        else if (item == NeonWorkshopCatalog.Induction)
            Spec(6, "Drehmoment bei 1.700/min [Nm]", baseline.TorqueNmAtRpm(1700f), candidate.TorqueNmAtRpm(1700f), "0", false);
        else if (item == NeonWorkshopCatalog.Tires)
            Spec(6, "Seitenhaftung · Reifenfaktor", profile.CatalogTireSideGrip(true), profile.CatalogTireSideGrip(), "0.00", false);
        else if (item == NeonWorkshopCatalog.Brakes)
            Spec(6, "Bremsmoment [Nm]", profile.ServiceBrakeTorque(true), profile.ServiceBrakeTorque(), "0", false);
        else if (item == NeonWorkshopCatalog.Handbrake)
            Spec(6, "Handbremsmoment [Nm]", profile.HandbrakeTorque(true), profile.HandbrakeTorque(), "0", false);
        else if (item == NeonWorkshopCatalog.Differential)
            Spec(6, "Zusätzliche Sperrwirkung [Pkt.]", 100f * profile.DifferentialKitLock(true), 100f * profile.DifferentialKitLock(), "0.0", false);
        else if (item == NeonWorkshopCatalog.Suspension)
            Spec(6, "Federsteifigkeit · Faktor", profile.SpringKitMultiplier(true), profile.SpringKitMultiplier(), "0.00", false);
        else if (item == NeonWorkshopCatalog.Sway)
            Spec(6, "Stabilisatorsteifigkeit · Faktor", profile.AntiRollScale(true), profile.AntiRollScale(), "0.00", false);
        Line(704, 827, 1088);
        var build = profile.PerformanceBuild(false);
        build.GearCount = comparing ? settingOriginal[1] : settingPreview[1];
        var savedBuild = profile.PerformanceBuild(true);
        savedBuild.GearCount = settingOriginal[1];
        var savedRating = NeonVehiclePerformance.Evaluate(savedBuild);
        var candidateRating = NeonVehiclePerformance.Evaluate(build);
        WorkshopLabel(new Rect(704, 840, 515, 33),
            $"KLASSE / PI    {savedRating.Label}  →  {candidateRating.Label}", 25, Ink, bold: true);
        WorkshopLabel(new Rect(1280, 840, 512, 33),
            $"{candidate.PeakPowerPS:0} PS  ·  {candidate.PeakTorqueNm:0} Nm", 25, Ink, TextAnchor.MiddleRight, true);
        string note = item == NeonWorkshopCatalog.Nitro ? "Beschleunigungsprognose mit voller Nitroflasche · Vmax im Dauerbetrieb" :
            $"Prognose aus Motorkurve, Gangstufen und Fahrwiderstand · Begrenzer {candidate.ElectronicLimitKmh:0} km/h";
        WorkshopLabel(new Rect(704, 875, 1088, 31), note, 23, SoftInk);
        string detail = profile.CurrentPowertrainMigrated ? PowertrainLimit(WorkshopPowertrain(false), candidate) : "";
        string assumption = after.gearingLimited ? "Die Übersetzung begrenzt die Vmax. Längere Gänge sind unter Antrieb verfügbar." :
            $"Ebene Strecke · geschätzte Traktion · {candidate.ShiftDurationSeconds:0.000} s Schaltpause";
        WorkshopLabel(new Rect(704, 905, 1088, 29), detail.StartsWith("Engpass") ? detail : assumption, 22, SoftInk);
    }

    private void Spec(int index, string label, float before, float after, string format, bool lowerBetter)
    {
        float y = 349 + index * 64;
        float precision = format == "0" ? 1f : format == "0.000" ? 1000f : 100f;
        float delta = (Mathf.Round(after * precision) - Mathf.Round(before * precision)) / precision;
        bool changed = before >= 0 && after >= 0 && delta != 0;
        WorkshopLabel(new Rect(1280, y, 382, 64), label, 28, SoftInk);
        string value = changed ? (delta > 0f ? "+ " : "− ") + Mathf.Abs(delta).ToString(format) : before >= 0f && after >= 0f ? "± 0" : "—";
        Color ink = !changed ? Ink : (lowerBetter ? delta < 0f : delta > 0f) ? Lime : Loss;
        WorkshopLabel(new Rect(1670, y, 122, 64), value, 30, ink, TextAnchor.MiddleRight);
        if (index < 5) Line(1280, y + 63, 512);
    }

    private static int Trend(float before, float after) => before < 0f || after < 0f || Mathf.Abs(before - after) <= .015f
        ? 0 : after > before ? 1 : -1;
    private static string EstimateNumber(float value, string format) => value < 0 ? "—" : value.ToString(format);

    private void DrawAppearanceBadge(Rect area, int item)
    {
        Panel(area, new Color(.13f, .18f, .25f, .28f));
        Rect badge = new Rect(area.x + 56, area.y + 62, area.width - 112, 110);
        Panel(badge, new Color(.91f, .95f, 1f, .82f), 55);
        Panel(new Rect(badge.x + 3, badge.y + 3, badge.width - 6, badge.height - 6), new Color(.14f, .18f, .24f, .96f), 52);
        WorkshopLabel(badge, WorkshopOption(item).ToUpperInvariant(), 47, Ink, TextAnchor.MiddleCenter, true);
    }

    private void DrawWorkshopPartArt(Rect area, int item, int level)
    {
        var variant = NeonWorkshopCatalog.Get(item).Variants[level];
        int tile = item switch {
            NeonWorkshopCatalog.Intake => 0, NeonWorkshopCatalog.Electric => 1, NeonWorkshopCatalog.Headers => 2,
            NeonWorkshopCatalog.Clutch => 3, NeonWorkshopCatalog.Suspension => 4, NeonWorkshopCatalog.Differential => 5,
            NeonWorkshopCatalog.Tires => 6, NeonWorkshopCatalog.Brakes => level == 0 ? 11 : 7,
            NeonWorkshopCatalog.Handbrake => 8, NeonWorkshopCatalog.Sway => 9, _ => -1
        };
        Texture2D atlas = workshopCatalogAtlas;
        float rowHeight = .25f;
        if (tile < 0)
        {
            int first = item switch {
                NeonWorkshopCatalog.Air => 5, NeonWorkshopCatalog.Cooling => 53, NeonWorkshopCatalog.Fuel => 34,
                NeonWorkshopCatalog.Induction => variant.Calibration < 0f || level == 0 && !car.ActivePhysicsProfile.usesForcedInduction ? 25 : 20,
                NeonWorkshopCatalog.Ignition => 70, NeonWorkshopCatalog.Ecu => 10, NeonWorkshopCatalog.Block => 0,
                NeonWorkshopCatalog.Cam => 65, NeonWorkshopCatalog.Head => 60, NeonWorkshopCatalog.Exhaust => 39,
                _ => 44
            };
            int stage = first == 25 ? Mathf.Min(3, variant.Stage) : variant.Stage;
            int index = first + stage;
            bool fiveRows = index >= 60;
            atlas = workshopStageAtlases[fiveRows ? 5 : index / 12];
            tile = fiveRows ? index - 60 : index % 12;
            rowHeight = fiveRows ? .2f : .25f;
        }
        var uv = new Rect(tile % 3 / 3f + .002f, 1f - (tile / 3 + 1) * rowHeight + .004f,
            1f / 3f - .004f, rowHeight - .008f);
        Panel(area, new Color(.10f, .14f, .18f));
        if (atlas != null) GUI.DrawTextureWithTexCoords(area, atlas, uv);
        Panel(new Rect(area.x, area.yMax - 1.5f, area.width, 1.5f), Rule);
    }
    private void DrawWorkshopDyno()
    {
        Matrix4x4 previous = GUI.matrix;
        GUI.matrix = previous * Matrix4x4.Scale(new Vector3(1.5f, 1.5f, 1f));
        titleStyle.fontSize = 20;
        bodyStyle.fontSize = valueStyle.fontSize = 15;
        smallStyle.fontSize = 13;
        buttonStyle.fontSize = selectedStyle.fontSize = 13;
        showDetails = true;
        var styles = new[] { titleStyle, bodyStyle, valueStyle, smallStyle, buttonStyle, selectedStyle };
        var fonts = new Font[styles.Length];
        for (int i = 0; i < styles.Length; i++)
        {
            fonts[i] = styles[i].font;
            styles[i].font = i == 0 || i >= 4 ? workshopSemibold : i == 2 ? workshopLight : workshopTypeface;
        }
        DrawDynoInterface(new Color(.025f, .046f, .064f, .87f), Blue);
        for (int i = 0; i < styles.Length; i++) styles[i].font = fonts[i];
        GUI.matrix = previous;
    }

    private void WorkshopFooter()
    {
        string carName = VillaVehicleSelection.DisplayName(CurrentVehicleId);
        var installed = profile.InstalledPerformance;
        WorkshopLabel(new Rect(130, 954, 820, 54), $"{installed.Label}   ·   {carName}", 29, Gold, bold: true);
        bool edit = workshopPage == WorkshopPage.Sliders || workshopPage == WorkshopPage.Detail || IsWorkshopCarousel;
        if (edit)
        {
            string instructions = workshopUsingPad ? "Stick / D-Pad · Navigation" : workshopPage == WorkshopPage.Sliders ? "↑↓ Einstellung   ←→ Wert" :
                IsWorkshopCarousel ? "←→ Karte wechseln" : "←→ Stufe";
            if (workshopPage == WorkshopPage.Detail || workshopPage == WorkshopPage.Sliders)
                instructions += "   " + (workshopUsingPad ? "X" : NeonInputBindings.Label(NeonInputBindings.Action.ShopCompare)) + " Vergleich";
            WorkshopLabel(new Rect(846, 954, 574, 54), instructions, 23, SoftInk, TextAnchor.MiddleRight);
        }
        if (WorkshopHint(new Rect(1487, 956, 170, 48), workshopUsingPad ? "A" : "ENTER", workshopPage == WorkshopPage.Sliders ? "Bestätigen" : "Auswählen"))
            ConfirmWorkshopMenu();
        if (WorkshopHint(new Rect(1680, 956, 114, 48), workshopUsingPad ? "B" : "ESC", "Zurück")) BackInWorkshop();
    }

    private bool WorkshopHint(Rect area, string key, string label)
    {
        float width = key == "ENTER" ? 63 : 50;
        Rect cap = new Rect(area.x, area.y + 9, width, 29);
        Panel(cap, Ink, 5);
        WorkshopLabel(cap, key, 22, new Color(.12f, .15f, .17f), TextAnchor.MiddleCenter, true);
        WorkshopLabel(new Rect(cap.xMax + 9, area.y, area.width, area.height), label, 28, Ink);
        return GUI.Button(area, GUIContent.none, workshopHit);
    }

    private void WorkshopLabel(Rect area, string value, int size, Color color,
        TextAnchor alignment = TextAnchor.MiddleLeft, bool bold = false, bool wrap = false)
    {
        bool symbols = value.IndexOfAny(WorkshopSymbolCharacters) >= 0;
        Font bodyFont = bold ? workshopSemibold : size <= 23 ? workshopTypeface : workshopLight;
        workshopText.font = symbols ? workshopSymbols : bodyFont;
        workshopText.fontSize = size;
        workshopText.normal.textColor = color;
        workshopText.alignment = alignment;
        workshopText.fontStyle = FontStyle.Normal;
        workshopText.wordWrap = wrap;
        bool tracked = bold && !wrap && size >= 26 && value.Length > 2 && value == value.ToUpperInvariant();
        if (!wrap && (symbols || tracked))
        {
            WorkshopGlyphLabel(area, value, bodyFont, size, alignment, tracked ? .35f : 0f);
            return;
        }
        // Keep German part names readable without clipping or changing the card geometry.
        if (!wrap && !symbols)
            while (workshopText.fontSize > Mathf.Max(20, size - 6) && workshopText.CalcSize(new GUIContent(value)).x > area.width)
                workshopText.fontSize--;
        GUI.Label(area, value, workshopText);
    }
    private static readonly char[] WorkshopSymbolCharacters = { '↑', '↓', '←', '→', '▴', '▾' };

    private bool WorkshopButton(Rect area, string label, Color background)
    {
        Panel(new Rect(area.x, area.y + 2, area.width, area.height), new Color(0f, 0f, 0f, .25f), 2);
        Panel(area, background, 2);
        WorkshopLabel(area, label, 30, Ink, TextAnchor.MiddleCenter, true);
        return GUI.Button(area, GUIContent.none, workshopHit);
    }

    private static void Line(float x, float y, float width) => Panel(new Rect(x, y, width, 1.5f), Rule);
}
