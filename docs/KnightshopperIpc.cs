using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using System.Numerics;

namespace Knightshopper.Ipc;

public sealed class KnightshopperIpc : IDisposable
{
    private readonly ICallGateSubscriber<int> apiVersion;
    private readonly ICallGateSubscriber<bool> isBusy;
    private readonly ICallGateSubscriber<int, (int Result, Guid OperationId, string Message)> start;
    private readonly ICallGateSubscriber<int, Guid, (int Result, Guid OperationId, string Message)> startShoppingList;
    private readonly ICallGateSubscriber<int, (uint ItemId, uint Quantity)[], (int Result, Guid OperationId, string Message)> startItems;
    private readonly ICallGateSubscriber<int, uint, uint, uint, (int Result, Guid OperationId, string Message)> startItemFromVendor;
    private readonly ICallGateSubscriber<int, uint, int, CancellationToken,
        Task<(uint VendorId, uint ShopId, uint ActorId, uint TerritoryId, Vector3 Position, int SubCurrency)?>> findClosestVendor;
    private readonly ICallGateSubscriber<int, string, (uint ItemId, uint Quantity)[], (int Result, Guid ListId, string Message)> syncShoppingList;
    private readonly ICallGateSubscriber<int, (Guid Id, string Name)[]> getShoppingLists;
    private readonly ICallGateSubscriber<string, (uint ItemId, uint AmountToBuy)[], Task<(int Result, string Message)>> openImportPreview;
    private readonly ICallGateSubscriber<Guid, (int State, int CurrentIndex, int TotalItems, uint CurrentItemId, string Message)> getStatus;
    private readonly ICallGateSubscriber<Guid, bool> isRunning;
    private readonly ICallGateSubscriber<Guid, bool> cancel;
    private readonly ICallGateSubscriber<Guid, int, string, object> finished;
    private bool disposed;

    public KnightshopperIpc(IDalamudPluginInterface pluginInterface)
    {
        apiVersion = pluginInterface.GetIpcSubscriber<int>("Knightshopper.ApiVersion");
        isBusy = pluginInterface.GetIpcSubscriber<bool>("Knightshopper.IsBusy");
        start = pluginInterface.GetIpcSubscriber<int, (int Result, Guid OperationId, string Message)>("Knightshopper.Purchase.Start");
        startShoppingList = pluginInterface.GetIpcSubscriber<int, Guid, (int Result, Guid OperationId, string Message)>("Knightshopper.Purchase.StartShoppingList");
        startItems = pluginInterface.GetIpcSubscriber<int, (uint ItemId, uint Quantity)[], (int Result, Guid OperationId, string Message)>("Knightshopper.Purchase.StartItems");
        startItemFromVendor = pluginInterface.GetIpcSubscriber<int, uint, uint, uint, (int Result, Guid OperationId, string Message)>("Knightshopper.Purchase.StartItemFromVendor");
        findClosestVendor = pluginInterface.GetIpcSubscriber<int, uint, int, CancellationToken,
            Task<(uint VendorId, uint ShopId, uint ActorId, uint TerritoryId, Vector3 Position, int SubCurrency)?>>(
            "Knightshopper.Vendor.FindClosestVendor");
        syncShoppingList = pluginInterface.GetIpcSubscriber<int, string, (uint ItemId, uint Quantity)[], (int Result, Guid ListId, string Message)>("Knightshopper.List.SyncShoppingList");
        getShoppingLists = pluginInterface.GetIpcSubscriber<int, (Guid Id, string Name)[]>("Knightshopper.List.GetShoppingLists");
        openImportPreview = pluginInterface.GetIpcSubscriber<string, (uint ItemId, uint AmountToBuy)[], Task<(int Result, string Message)>>(
            "Knightshopper.List.OpenImportPreview");
        getStatus = pluginInterface.GetIpcSubscriber<Guid, (int State, int CurrentIndex, int TotalItems, uint CurrentItemId, string Message)>("Knightshopper.Purchase.GetStatus");
        isRunning = pluginInterface.GetIpcSubscriber<Guid, bool>("Knightshopper.Purchase.IsRunning");
        cancel = pluginInterface.GetIpcSubscriber<Guid, bool>("Knightshopper.Purchase.Cancel");
        finished = pluginInterface.GetIpcSubscriber<Guid, int, string, object>("Knightshopper.Purchase.Finished");
        finished.Subscribe(OnFinished);
    }

    public event Action<PurchaseFinished>? Finished;

    public bool IsAvailable => apiVersion.HasFunction;

    public bool CanOpenImportPreview => openImportPreview.HasFunction;

    public int ApiVersion => apiVersion.InvokeFunc();

    public bool IsBusy => isBusy.InvokeFunc();

    public StartResponse Start(CurrencyId currency)
    {
        var response = start.InvokeFunc((int)currency);
        return new StartResponse((StartResult)response.Result, response.OperationId, response.Message);
    }

    // Requires API version 4. Starts a saved list without changing the selected list.
    public StartResponse StartShoppingList(CurrencyId currency, Guid listId)
    {
        var response = startShoppingList.InvokeFunc((int)currency, listId);
        return new StartResponse((StartResult)response.Result, response.OperationId, response.Message);
    }

    // Quantities are target inventory totals. Duplicate IDs use the largest quantity.
    // Unique items are capped at one. Purchases are grouped across the fewest unlocked vendors.
    // Full inventory or a rejected transaction fails the operation and reports a message.
    public StartResponse StartItems(CurrencyId currency, (uint ItemId, uint Quantity)[] items)
    {
        var response = startItems.InvokeFunc((int)currency, items);
        return new StartResponse((StartResult)response.Result, response.OperationId, response.Message);
    }

    // Requires API version 5. Amount is the target total for this item.
    public StartResponse StartItemFromVendor(CurrencyId currency, uint itemId, uint amount, uint vendorId)
    {
        var response = startItemFromVendor.InvokeFunc((int)currency, itemId, amount, vendorId);
        return new StartResponse((StartResult)response.Result, response.OperationId, response.Message);
    }

    // Requires API version 7 and MappingTheRealm API 7. A subtype of -1 allows any subtype.
    public Task<(uint VendorId, uint ShopId, uint ActorId, uint TerritoryId, Vector3 Position, int SubCurrency)?>
        FindClosestVendorAsync(CurrencyId currency, uint itemId, int subCurrency = -1, CancellationToken token = default) =>
        findClosestVendor.InvokeFunc((int)currency, itemId, subCurrency, token);

    // Requires API version 3. Replaces the named saved list without starting purchases.
    public SyncResponse SyncShoppingList(CurrencyId currency, string name, (uint ItemId, uint Quantity)[] items)
    {
        var response = syncShoppingList.InvokeFunc((int)currency, name, items);
        return new SyncResponse((SyncResult)response.Result, response.ListId, response.Message);
    }

    // Requires API version 4. Returns every saved list for the currency in display order.
    public (Guid Id, string Name)[] GetShoppingLists(CurrencyId currency) =>
        getShoppingLists.InvokeFunc((int)currency);

    // Requires API version 8. If you have 3 and want 10 total, pass AmountToBuy = 7.
    public Task<(int Result, string Message)> OpenImportPreviewAsync(string listName, (uint ItemId, uint AmountToBuy)[] items) =>
        openImportPreview.InvokeFunc(listName, items);

    public PurchaseStatus GetStatus(Guid operationId)
    {
        var status = getStatus.InvokeFunc(operationId);
        return new PurchaseStatus(
            (PurchaseState)status.State,
            status.CurrentIndex,
            status.TotalItems,
            status.CurrentItemId,
            status.Message);
    }

    public bool IsRunning(Guid operationId) => isRunning.InvokeFunc(operationId);

    public bool Cancel(Guid operationId) => cancel.InvokeFunc(operationId);

    public async Task<PurchaseStatus> WaitForCompletionAsync(
        Guid operationId,
        TimeSpan? pollInterval = null,
        CancellationToken cancellationToken = default)
    {
        var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Handler(PurchaseFinished value)
        {
            if (value.OperationId == operationId)
                signal.TrySetResult();
        }

        Finished += Handler;
        try
        {
            var interval = pollInterval ?? TimeSpan.FromMilliseconds(500);
            while (true)
            {
                var status = GetStatus(operationId);
                if (status.State == PurchaseState.Unknown)
                    throw new InvalidOperationException("Knightshopper does not know this operation.");
                if (status.IsFinished)
                    return status;

                var delay = Task.Delay(interval, cancellationToken);
                await Task.WhenAny(signal.Task, delay).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
        finally
        {
            Finished -= Handler;
        }
    }

    private void OnFinished(Guid operationId, int state, string message) =>
        Finished?.Invoke(new PurchaseFinished(operationId, (PurchaseState)state, message));

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        finished.Unsubscribe(OnFinished);
    }
}

public enum CurrencyId
{
    BicolorGemstone = 0,
    CompanySeal = 1,
    Gil = 2,
    Hunt = 3,
    MGP = 4,
    PVP = 5,
    Scrip = 6,
    Tomestone = 7,
    Firmament = 8,
    Cosmocredits = 9,
    OccultCrescent = 10,
}

public enum StartResult
{
    Started = 0,
    Busy = 1,
    InvalidCurrency = 2,
    EmptyList = 3,
    NotReady = 4,
    NotLoggedIn = 5,
    NotAllowed = 6,
    ItemUnavailable = 7,
    InvalidQuantity = 8,
    ListNotFound = 9,
    BelowCurrencyThreshold = 10,
}

public enum SyncResult
{
    Synced = 0,
    InvalidCurrency = 2,
    NotReady = 4,
    NotLoggedIn = 5,
    NotAllowed = 6,
    ItemUnavailable = 7,
    InvalidName = 9,
    InvalidItems = 10,
    AmbiguousName = 11,
}

public readonly record struct SyncResponse(SyncResult Result, Guid ListId, string Message)
{
    public bool Synced => Result == SyncResult.Synced;
}

public enum PurchaseState
{
    Unknown = 0,
    Running = 1,
    CancellationRequested = 2,
    Succeeded = 3,
    Failed = 4,
    Cancelled = 5,
}

public readonly record struct StartResponse(StartResult Result, Guid OperationId, string Message)
{
    public bool Started => Result == StartResult.Started;
}

public readonly record struct PurchaseStatus(
    PurchaseState State,
    int CurrentIndex,
    int TotalItems,
    uint CurrentItemId,
    string Message)
{
    public bool IsFinished => State is PurchaseState.Succeeded or PurchaseState.Failed or PurchaseState.Cancelled;
}

public readonly record struct PurchaseFinished(Guid OperationId, PurchaseState State, string Message);
