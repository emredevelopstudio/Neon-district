using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(GarageFirstPerson))]
internal sealed class NeonDestinationDialog : MonoBehaviour
{
    internal enum Page { Closed, Welcome, Offers, Details, Purchase, Sale, Properties, PropertyPurchase, SaleComplete, UsedOffers, Deliveries, DeliveryDetails }
    private GarageFirstPerson walker;
    private VillaVehicleSelection selection;
    private GarageVehicleCollection garage;
    private NeonDealerSeller seller;
    private NeonDealerExhibit exhibit;
    private bool prologueDealer;
    private bool usedCounter;
    private NeonUsedCarInspection inspection;
    private NeonDestinations.Site Dealer => prologueDealer || usedCounter ? NeonFirstDrive.Dealer :
        seller != null ? seller.Site : exhibit != null ? exhibit.Site : null;
    private Vector2 offerScroll;
    private NeonVehicleTrade.Quote quote;
    private NeonUsedCarMarket.Offer usedOffer;
    private NeonCustomerDeliveryData.Job deliveryOrder;
    private NeonCustomerDeliveryData.Book DeliveryBook => NeonCustomerDeliveryData.Current;
    private bool HasDeliveries => !prologueDealer && seller != null && Dealer?.Id == NeonCustomerDeliveryData.Dealer &&
        NeonSaveSystem.LocalGarage != null && DeliveryBook != null;
    private static readonly Dictionary<string, NeonVehiclePerformance.Rating> stockRatings =
        new Dictionary<string, NeonVehiclePerformance.Rating>();
    private static GUIStyle prologueWords;
    private string model, response;
    private int highlighted, saleOpenedFrame;
    private bool release;
    internal Page CurrentPage { get; private set; }
    internal string CurrentModel => model;
    internal string Response => response;
    bool AtBroker => CurrentPage == Page.Properties || CurrentPage == Page.PropertyPurchase;
    bool AtSale => CurrentPage == Page.Sale || CurrentPage == Page.SaleComplete;
    private bool Listing => CurrentPage is Page.Offers or Page.UsedOffers or Page.Deliveries;
    private bool Scrolls => Listing || CurrentPage == Page.Welcome && HasDeliveries;
    private bool UsedListing => CurrentPage == Page.UsedOffers;
    private bool UsedDetails => CurrentPage == Page.Details && usedOffer != null;
    private bool UsedRefresh => UsedListing && !prologueDealer && NeonUsedCarMarket.HasRotation;
    private IReadOnlyList<NeonUsedCarMarket.Offer> UsedStock => prologueDealer ?
        NeonUsedCarMarket.At(Dealer?.Id) : NeonUsedCarMarket.VisibleAt(Dealer?.Id);
    private int ListingCount => CurrentPage == Page.Deliveries ? DeliveryBook.jobs.Length :
        UsedListing ? UsedStock.Count : Dealer.Models.Length;
    NeonPlayerPropertyCatalog.Property property;
    Camera brokerCamera;
    internal bool CanSign(string id) => CurrentPage == Page.PropertyPurchase && property != null && property.Id == id &&
        walker.VehicleMenuOpen && NeonPropertyBroker.CanSpeak(brokerCamera, walker.PlayerTransform);

    private void Awake()
    {
        walker = GetComponent<GarageFirstPerson>();
        selection = GetComponent<VillaVehicleSelection>();
    }

    internal bool TryOpenSeller(Camera camera)
    {
        if (NeonPrologueData.Pending) return TryOpenPrologueDealer();
        if (!CanOpen()) return false;
        if (NeonUsedCarMarket.Lot?.Contains(walker.PlayerTransform.position) == true)
        {
            if (TryOpenExhibit(camera)) return true;
            usedCounter = true;
            Change(Page.UsedOffers);
            walker.SetVehicleMenuOpen(true);
            return true;
        }
        if (NeonPropertyBroker.CanSpeak(camera, walker.PlayerTransform))
        {
            brokerCamera = camera;
            Change(Page.Properties);
            walker.SetVehicleMenuOpen(true);
            return true;
        }
        seller = NeonDealerSeller.Nearby(camera, walker.PlayerTransform);
        if (seller == null) return false;
        model = seller.Site.Models[0];
        Change(Page.Welcome);
        walker.SetVehicleMenuOpen(true);
        return true;
    }

    internal bool TryOpenPrologueDealer()
    {
        if (NeonPrologueData.Stage != NeonPrologueData.Phase.Shopping || !CanOpen() ||
            walker.PlayerTransform == null || !NeonPrologueData.AtMarket(walker.PlayerTransform.position) ||
            NeonUsedCarMarket.At(NeonUsedCarMarket.DealerId).Count == 0) return false;
        if (TryOpenExhibit(Camera.main)) return true;
        prologueDealer = true;
        Change(Page.UsedOffers);
        walker.SetVehicleMenuOpen(true);
        return true;
    }

    internal bool TryOpenSale(string modelId)
    {
        if (selection == null) selection = GetComponent<VillaVehicleSelection>();
        if (!CanOpen() || selection == null || !selection.IsInside || !selection.IsVehicleReachable(modelId)) return false;
        if (garage == null) garage = FindFirstObjectByType<GarageVehicleCollection>();
        quote = NeonVehicleTrade.Sale(garage != null ? garage.GetOwnedVehicle(modelId) : null);
        if (quote == null) return false;
        model = modelId;
        Change(Page.Sale);
        saleOpenedFrame = Time.frameCount;
        response = NeonVehicleTrade.Preview(quote, garage, selection.ActiveVehicleId);
        walker.SetVehicleMenuOpen(true);
        return true;
    }

    internal bool TryOpenExhibit(Camera camera)
    {
        if(!CanOpen() || NeonProloguePickup.Showing)return false;
        exhibit=NeonDealerExhibit.Nearby(camera,walker.PlayerTransform);
        if (exhibit == null || NeonPrologueData.Pending &&
            (NeonPrologueData.Stage != NeonPrologueData.Phase.Shopping || exhibit.UsedOffer == null))
        { exhibit = null; return false; }
        prologueDealer = NeonPrologueData.Pending;
        seller = null; model = exhibit.Model; usedOffer = exhibit.UsedOffer;
        Change(Page.Details); walker.SetVehicleMenuOpen(true);
        BeginInspection();
        return true;
    }

    internal bool ReopenUsed(NeonUsedCarMarket.Offer offer)
    {
        if (!CanOpen() || offer == null || NeonUsedCarMarket.Find(offer.Id, offer.model) != offer) return false;
        prologueDealer = NeonPrologueData.Stage == NeonPrologueData.Phase.Shopping;
        usedCounter = true;
        exhibit = NeonUsedCarLot.Active?.Find(offer);
        usedOffer = offer;
        model = offer.model;
        Change(Page.Details);
        walker.SetVehicleMenuOpen(true);
        BeginInspection();
        return true;
    }

    private void BeginInspection()
    {
        if (!UsedDetails) return;
        inspection ??= GetComponent<NeonUsedCarInspection>() ?? gameObject.AddComponent<NeonUsedCarInspection>();
        inspection.Begin(NeonUsedCarLot.Active?.Find(usedOffer));
    }

    private bool CanOpen() => !NeonProloguePickup.Showing && CurrentPage == Page.Closed && !release && !NeonCustomerDeliveryController.LoanRunning &&
        walker != null && walker.IsOnFoot && !walker.VehicleMenuOpen && !NeonPauseMenu.IsPaused;

    private void Update()
    {
        if (CurrentPage == Page.Closed)
        {
            if(Input.GetKeyDown(KeyCode.Tab))TryOpenExhibit(Camera.main);
            return;
        }
        if (!walker.IsOnFoot || !walker.VehicleMenuOpen || NeonWorldLoading.IsLoading ||
            (AtBroker ? !NeonPropertyBroker.CanSpeak(brokerCamera, walker.PlayerTransform) :
            AtSale ? CurrentPage == Page.Sale && (selection == null || !selection.IsVehicleReachable(model)) : Dealer == null))
        {
            Close();
            return;
        }
        if (CurrentPage == Page.Sale && saleOpenedFrame == Time.frameCount) return;
        if (Input.GetKeyDown(KeyCode.Escape)) { Close(); return; }
        if (UsedDetails && inspection?.Open != true && NeonUsedCarLot.Active?.Find(usedOffer) != null) BeginInspection();
        int actions = ActionCount();
        if (Input.GetKeyDown(KeyCode.UpArrow)) highlighted = (highlighted + actions - 1) % actions;
        if (Input.GetKeyDown(KeyCode.DownArrow)) highlighted = (highlighted + 1) % actions;
        if (Scrolls && (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow)))
            offerScroll.y = Mathf.Clamp(highlighted * 45f - 70f, 0f, Mathf.Max(0f, actions * 45f - 218f));
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Choose(highlighted);
    }

    private const int DeliveryOption = 3;
    private int ActionCount() => CurrentPage == Page.Welcome ? DeliveryOption + (HasDeliveries ? 2 : 1) :
        Listing ? ListingCount + (UsedRefresh ? 2 : 1) :
        CurrentPage == Page.Details || CurrentPage == Page.Properties ? 3 :
        CurrentPage == Page.SaleComplete ? 1 : 2;

    internal void Choose(int option)
    {
        if (CurrentPage == Page.Closed || option < 0 || option >= ActionCount()) return;
        switch (CurrentPage)
        {
            case Page.Properties:
                if (option == 2) { Close(); break; }
                property = PropertyAt(option);
                Change(Page.PropertyPurchase);
                break;
            case Page.PropertyPurchase:
                if (option == 0) response = NeonSaveSystem.Instance != null ?
                    NeonSaveSystem.Instance.PurchaseProperty(property.Id) : "Immobilienkauf im lokalen Fahrspiel verfügbar.";
                else Change(Page.Properties);
                break;
            case Page.Welcome:
                if (option == 0) Change(Page.Offers);
                else if (option == 1) Change(Page.Details);
                else if (option == 2) OpenPurchase();
                else if (option == DeliveryOption && HasDeliveries) Change(Page.Deliveries);
                else Close();
                break;
            case Page.Deliveries:
                if (option == ListingCount) Change(Page.Welcome);
                else { deliveryOrder = DeliveryBook.jobs[option]; Change(Page.DeliveryDetails); }
                break;
            case Page.DeliveryDetails:
                if (option == 1) { Change(Page.Deliveries); break; }
                var delivery = GetComponent<NeonCustomerDeliveryController>() ?? gameObject.AddComponent<NeonCustomerDeliveryController>();
                if (!delivery.StartOrder(deliveryOrder, out string deliveryMessage)) response = deliveryMessage;
                break;
            case Page.Offers:
            case Page.UsedOffers:
                if (UsedRefresh && option == ListingCount)
                {
                    if (NeonUsedCarMarket.TryRefresh())
                    {
                        NeonUsedCarLot.Active?.Refresh();
                        Change(Page.UsedOffers);
                        response = "Das neue Angebot steht in der Halle.";
                    }
                    else response = $"Das nächste Angebot kommt nach {NeonUsedCarMarket.RefreshDistanceLeft / 1000f:0.0} km eigener Fahrt.";
                }
                else if (option >= ListingCount)
                {
                    if (exhibit != null || prologueDealer || usedCounter) Close();
                    else Change(Page.Welcome);
                }
                else
                {
                    usedOffer = UsedListing ? UsedStock[option] : null;
                    model = usedOffer?.model ?? Dealer.Models[option];
                    Change(Page.Details);
                    BeginInspection();
                }
                break;
            case Page.Details:
                if (option == 0) OpenPurchase();
                else if (UsedDetails)
                {
                    if (option == 2)
                    {
                        if (exhibit != null) Close();
                        else Change(Page.UsedOffers);
                    }
                    else
                    {
                        var drive = GetComponent<NeonDealerTestDrive>() ?? gameObject.AddComponent<NeonDealerTestDrive>();
                        if (!drive.TryStart(usedOffer, out var reason)) response = reason;
                    }
                }
                else if (option == 1) Change(usedOffer == null ? Page.Offers : Page.UsedOffers);
                else if(exhibit!=null || prologueDealer)Close();else Change(Page.Welcome);
                break;
            case Page.Purchase:
            case Page.Sale:
                if (option == 0) Confirm();
                else if (CurrentPage == Page.Purchase) { Change(Page.Details); BeginInspection(); }
                else Close();
                break;
            case Page.SaleComplete:
                Close();
                break;
        }
    }

    private void OpenPurchase()
    {
        quote = usedOffer == null ? NeonVehicleTrade.Offer(Dealer, model) : NeonVehicleTrade.UsedOffer(Dealer, usedOffer);
        Change(Page.Purchase);
    }

    private static string OfferRank(string model, bool used)
    {
        var garage = NeonSaveSystem.LocalGarage;
        if (garage?.GetOwnedVehicle(model) != null) return "In deiner Garage";
        if (used) return null;
        int rank = NeonClubUnlocks.MissingRank(NeonClubUnlocks.VehicleRank(model), NeonLateShift.Rank, false);
        return rank == 0 ? null : NeonClubUnlocks.Requirement(rank);
    }

    private void Confirm()
    {
        var save = NeonSaveSystem.Instance;
        if (CurrentPage == Page.Purchase)
        {
            response = save != null ? save.Purchase(quote) : "Kauf im lokalen Fahrspiel verfügbar.";
            return;
        }
        if (save == null) { response = "Verkauf im lokalen Fahrspiel verfügbar."; return; }
        if (save.Sell(quote, out string saleResult)) Change(Page.SaleComplete);
        response = saleResult;
    }

    private void Change(Page page)
    {
        if (page != Page.Details && page != Page.Purchase) inspection?.End();
        if (page == Page.Welcome && (usedOffer != null || CurrentPage == Page.UsedOffers)) model = Dealer.Models[0];
        CurrentPage = page;
        if (page is Page.Welcome or Page.Offers or Page.UsedOffers or Page.Closed) usedOffer = null;
        highlighted = page == Page.Sale ? 1 : 0;
        response = null;
        offerScroll=Vector2.zero;
    }

    static NeonPlayerPropertyCatalog.Property PropertyAt(int i) => NeonPlayerPropertyCatalog.Find(
        i == 0 ? NeonMeditationVilla.PropertyId : NeonVillaGarageStorage.PrimaryHomeId);

    internal void Close()
    {
        if (CurrentPage == Page.Closed) return;
        Change(Page.Closed);
        seller = null;
        prologueDealer = false;
        usedCounter = false;
        brokerCamera = null;
        property = null;
        exhibit = null;
        quote = null;
        model = null;
        deliveryOrder = null;
        // Consume Escape while the pause menu also sees this frame.
        release = true;
    }

    private void LateUpdate()
    {
        if (!release) return;
        release = false;
        if (walker != null) walker.SetVehicleMenuOpen(false);
    }

    private void OnDisable()
    {
        if (CurrentPage == Page.Closed && !release) return;
        Close();
        LateUpdate();
    }

    private string ActionLabel(int index)
    {
        switch (CurrentPage)
        {
            case Page.Properties:
                if (index == 2) return "Verabschieden";
                var offer = PropertyAt(index);
                return offer.Name + (NeonVillaGarageStorage.IsOwned(offer.Id) ? "  ·  Dein Eigentum" :
                    $"  ·  {offer.ReferencePrice:N0} Credits");
            case Page.PropertyPurchase:
                if (index == 1) return "Zurück zum Angebot";
                return NeonVillaGarageStorage.IsOwned(property.Id) ? "Besitz prüfen" : "Kaufvertrag bestätigen";
            case Page.Welcome:
                return index == 0 ? "Neuwagen ansehen" : index == 1 ? "Fahrzeugdetails" : index == 2 ? "Kaufen" :
                    index == DeliveryOption && HasDeliveries ? DeliveryBook.ui.title : "Gespräch beenden";
            case Page.Deliveries:
                if (index == ListingCount) return DeliveryBook.ui.back;
                var order = DeliveryBook.jobs[index];
                return $"{order.destination} · {VillaVehicleSelection.DisplayName(order.model)} · {order.fee:N0} Cr";
            case Page.DeliveryDetails:
                return index == 0 ? DeliveryBook.ui.confirm : DeliveryBook.ui.back;
            case Page.Offers:
            case Page.UsedOffers:
                if (UsedRefresh && index == ListingCount) return "Neues Angebot prüfen";
                return exhibit != null || prologueDealer || usedCounter ? "Schließen" : "Zurück zum Gespräch";
            case Page.Details:
                if (UsedDetails) return index == 0 ? "Kaufen" : index == 1 ? "Probefahrt (2 Min.)" :
                    exhibit != null ? "Zurück in die Halle" : "Zurück zur Liste";
                return index == 0 ? "Kaufen" : index == 1 ? (usedOffer == null ? "Neuwagen ansehen" : "Gebrauchtwagen ansehen") :
                    exhibit!=null || prologueDealer ? "Schließen" : "Zurück zum Gespräch";
            case Page.Purchase:
                return index == 0 ? "Kauf bestätigen" : "Zurück";
            case Page.SaleComplete:
                return "Schließen";
            default:
                return index == 0 ? "Verkauf bestätigen" : "Abbrechen";
        }
    }

    private static NeonVehiclePerformance.Rating StockRating(string id)
    {
        if (!stockRatings.TryGetValue(id, out var rating))
        {
            rating = NeonVehiclePerformance.Evaluate(NeonVehiclePerformance.StockBuild(id));
            stockRatings.Add(id, rating);
        }
        return rating;
    }

    private bool DrawOfferRow(Rect row, int index)
    {
        var used = UsedListing ? UsedStock[index] : null;
        string id = used?.model ?? Dealer.Models[index];
        int price = used?.price ?? NeonVehicleTrade.Price(id);
        string status = OfferRank(id, used != null) ?? (used == null && index == 7 ? "Galerie" : null);
        bool clicked = NeonGarageMenuTheme.Button(row, "", selected: index == highlighted);
        NeonGarageMenuTheme.Label(new Rect(row.x + 14, row.y, row.width - 124, 21), VillaVehicleSelection.DisplayName(id), NeonGarageMenuTheme.Small);
        NeonGarageMenuTheme.Label(new Rect(row.x + 14, row.y + 18, row.width - 124, 20),
            status == null ? used == null ? $"{price:N0} Cr" : $"{price:N0} Cr · {used.kilometres:N0} km" :
                $"{price:N0} Cr · {status}", NeonGarageMenuTheme.Small);
        NeonVehiclePiBadge.Draw(new Rect(row.xMax - 112, row.y + 4, 100, 31), used?.Rating ?? StockRating(id));
        return clicked;
    }

    private void OnGUI()
    {
        if (NeonDroneMode.IsActive) return;
        if (CurrentPage == Page.Closed || (!AtBroker && !AtSale && Dealer == null)) return;
        NeonGarageMenuTheme.Initialize();
        float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        Matrix4x4 previous = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1280f * scale) * .5f,
            (Screen.height - 720f * scale) * .5f), Quaternion.identity, Vector3.one * scale);
        if (UsedDetails && inspection?.Open == true)
        {
            DrawUsedInspection();
            GUI.matrix = previous;
            return;
        }
        var panel = new Rect(665, 228, 557, 453);
        NeonGarageMenuTheme.Fill(panel, new Color(.025f, .061f, .073f, .97f));
        NeonGarageMenuTheme.Fill(new Rect(665, 228, 5, 453), Dealer != null ? Dealer.Accent : NeonGarageMenuTheme.Accent);
        string header = usedCounter || prologueDealer || usedOffer != null ? NeonUsedCarMarket.Lot.name.ToUpperInvariant() : AtBroker ? "STADTBLICK IMMOBILIEN  /  LEA" : Dealer != null ? Dealer.Name.ToUpperInvariant() + "  /  " + (exhibit!=null?"AUSSTELLUNG":Dealer.Seller) :
            "MEINE GARAGE  /  FAHRZEUGVERKAUF";
        NeonGarageMenuTheme.Label(new Rect(694, 249, 500, 24), header, NeonGarageMenuTheme.Small);
        string heading = CurrentPage == Page.Properties ? "Ein Zuhause für deine Sammlung" :
            CurrentPage == Page.PropertyPurchase ? property.Name : CurrentPage == Page.Welcome ? "Willkommen im Autohaus" :
            CurrentPage == Page.UsedOffers ? prologueDealer ? NeonUsedCarMarket.Title : "Gebrauchtwagenhof" :
            CurrentPage == Page.Offers ? "Neuwagen" : CurrentPage == Page.Deliveries ? DeliveryBook.ui.title :
            CurrentPage == Page.DeliveryDetails ? VillaVehicleSelection.DisplayName(deliveryOrder.model) : VillaVehicleSelection.DisplayName(model);
        NeonGarageMenuTheme.Label(new Rect(694, 274, 500, 48), heading, NeonGarageMenuTheme.Heading);
        int nextStockChapter = UsedListing ? NeonUsedCarMarket.NextExpansionChapter : 0;
        string line = CurrentPage == Page.Properties ? "Hier kannst du die Villa ansehen. Welches Haus interessiert dich?" :
            CurrentPage == Page.PropertyPurchase ? $"{property.Capacity} Stellplätze   ·   Kaufpreis {property.ReferencePrice:N0} Credits" :
            CurrentPage == Page.Welcome ? "Guten Tag. Welches Modell interessiert dich?" :
            CurrentPage == Page.Deliveries ? DeliveryBook.ui.intro : Listing ? response ??
                (nextStockChapter > 0 ? $"Ein weiteres Angebot ab Kapitel {nextStockChapter}." : "Wähle ein Fahrzeug.") :
            CurrentPage is Page.Details or Page.Purchase ? usedOffer == null ? "Serienzustand" :
                $"{usedOffer.kilometres:N0} km · {usedOffer.condition} · {usedOffer.Rating.PowerKw * 1.35962f:0} PS" :
            CurrentPage == Page.Sale ? "Eigener Wagen  ·  Bestand #" + quote.Identity.Substring(0, 8).ToUpperInvariant() :
            CurrentPage == Page.SaleComplete ? $"Guthaben {NeonGarageInventory.FormatCredits(NeonSaveSystem.LocalGarage?.Credits ?? 0)}" :
            "Ausstellungsmodell";
        if (prologueDealer && UsedListing)
        {
            prologueWords ??= new GUIStyle(NeonGarageMenuTheme.Small) { wordWrap = true, alignment = TextAnchor.UpperLeft };
            NeonGarageMenuTheme.Label(new Rect(695, 328, 495, 75), NeonPrologueData.Current.pickup.arrival.text, prologueWords);
        }
        else if (CurrentPage == Page.DeliveryDetails)
        {
            prologueWords ??= new GUIStyle(NeonGarageMenuTheme.Small) { wordWrap = true, alignment = TextAnchor.UpperLeft };
            NeonGarageMenuTheme.Label(new Rect(695, 325, 495, 45), deliveryOrder.description, prologueWords);
            string reward = string.Format(DeliveryBook.ui.fee, deliveryOrder.fee, deliveryOrder.bonus);
            NeonGarageMenuTheme.Label(new Rect(695, 373, 495, 44), response ?? reward + "\n" + DeliveryBook.ui.bonusRules, prologueWords);
        }
        else NeonGarageMenuTheme.Label(new Rect(695, 328, 495, 28), line);
        if (CurrentPage is Page.Details or Page.Purchase)
            NeonVehiclePiBadge.Draw(new Rect(1085, 327, 104, 29), usedOffer?.Rating ?? StockRating(model));
        if (usedOffer != null && !prologueDealer && CurrentPage is Page.Details or Page.Purchase)
            NeonGarageMenuTheme.Label(new Rect(695, 351, 490, 21),
                $"{usedOffer.price:N0} Cr gebraucht · {usedOffer.NewPrice:N0} Cr neu", NeonGarageMenuTheme.Small);
        else if (CurrentPage == Page.Sale && NeonVehiclePerformance.TrySaved(model, out var ownedRating))
            NeonVehiclePiBadge.Draw(new Rect(1085, 327, 104, 29), ownedRating);
        if (CurrentPage == Page.PropertyPurchase)
        {
            NeonGarageMenuTheme.Label(new Rect(695, 362, 505, 22), property.Benefits, NeonGarageMenuTheme.Small);
            NeonGarageMenuTheme.Label(new Rect(695, 385, 500, 26), response ??
                $"Guthaben {NeonGarageInventory.FormatCredits(NeonSaveSystem.LocalGarage?.Credits ?? 0, "Credits")}", NeonGarageMenuTheme.Small);
        }
        if (CurrentPage is Page.Details or Page.Purchase || AtSale)
        {
            string tradeLine = AtSale ? $"Verkaufserlös {NeonVehicleTrade.SalePrice(garage?.GetOwnedVehicle(model)):N0} Cr" :
                OfferRank(model, usedOffer != null) ??
                $"{(usedOffer?.price ?? NeonVehicleTrade.Price(model)):N0} Cr · Guthaben {NeonGarageInventory.FormatCredits(NeonSaveSystem.SessionGarage?.Credits ?? 0)}";
            NeonGarageMenuTheme.Label(new Rect(695, 370, 495, 24), response ?? tradeLine, NeonGarageMenuTheme.Small);
        }
        bool scrolling = Scrolls;
        if(scrolling)offerScroll=GUI.BeginScrollView(new Rect(695,410,507,218),offerScroll,new Rect(0,0,487,ActionCount()*45));
        for (int i = 0; i < ActionCount(); i++)
        {
            var row = scrolling ? new Rect(0, i * 45, 487, 39) : new Rect(695, 420 + i * 45f, 497, 39f);
            if (Listing && CurrentPage != Page.Deliveries && i < ListingCount ? DrawOfferRow(row, i) :
                NeonGarageMenuTheme.Button(row, ActionLabel(i), selected: i == highlighted))
            {
                Choose(i);
                break;
            }
        }
        if(scrolling)GUI.EndScrollView();
        NeonGarageMenuTheme.Label(new Rect(695, 644, 497, 22), "↑ ↓  AUSWÄHLEN     ENTER  BESTÄTIGEN     ESC  SCHLIESSEN", NeonGarageMenuTheme.Small);
        GUI.matrix = previous;
    }

    private void DrawUsedInspection()
    {
        var theme = NeonGarageMenuTheme.Small;
        NeonGarageMenuTheme.Fill(new Rect(909, 365, 337, 321), new Color(.028f, .041f, .044f, .95f));
        NeonGarageMenuTheme.Fill(new Rect(909, 365, 337, 2), NeonGarageMenuTheme.Accent);
        NeonGarageMenuTheme.Label(new Rect(928, 379, 204, 20), "GEBRAUCHTWAGEN", theme);
        NeonVehiclePiBadge.Draw(new Rect(1132, 376, 95, 25), usedOffer.Rating);
        NeonGarageMenuTheme.Label(new Rect(928, 402, 300, 30), VillaVehicleSelection.DisplayName(model), NeonGarageMenuTheme.Body);
        NeonGarageMenuTheme.Label(new Rect(928, 435, 300, 21),
            $"{usedOffer.kilometres:N0} km · {usedOffer.condition} · {usedOffer.Rating.PowerKw * 1.35962f:0} PS", theme);
        NeonGarageMenuTheme.Label(new Rect(928, 456, 300, 24), response ??
            $"{usedOffer.price:N0} Cr · Guthaben {NeonGarageInventory.FormatCredits(NeonSaveSystem.SessionGarage?.Credits ?? 0)}", theme);
        for (int i = 0; i < 3; i++)
        {
            if (!NeonGarageMenuTheme.Button(new Rect(928, 488 + i * 42, 299, 36), ActionLabel(i), selected: i == highlighted)) continue;
            Choose(i);
            break;
        }
        NeonGarageMenuTheme.Label(new Rect(928, 617, 300, 22), "↑ ↓  Wählen  ·  Enter  OK  ·  Esc  Schließen", theme);
        NeonGarageMenuTheme.Label(new Rect(928, 641, 300, 21), "Rechte Maustaste  Drehen  ·  Rad  Zoom", theme);
        NeonGarageMenuTheme.Label(new Rect(928, 662, 300, 16), "L  Licht     R  Motor", theme);
    }
}
