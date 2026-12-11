# Knightshopper IPC

Knightshopper can list or synchronize saved shopping lists, start the selected list for a currency, or buy a supplied list of item IDs. Purchase operations copy the list when they start.

Copy [KnightshopperIpc.cs](KnightshopperIpc.cs) into your plugin for a typed client.

## Basic use

```csharp
private readonly KnightshopperIpc knightshopper;

public Plugin(IDalamudPluginInterface pluginInterface)
{
    knightshopper = new KnightshopperIpc(pluginInterface);
}

public async Task BuyGilList(CancellationToken cancellationToken)
{
    if (!knightshopper.IsAvailable)
        return;

    var start = knightshopper.Start(CurrencyId.Gil);
    if (!start.Started)
    {
        PluginLog.Warning("Knightshopper did not start: {Message}", start.Message);
        return;
    }

    var result = await knightshopper.WaitForCompletionAsync(start.OperationId, cancellationToken: cancellationToken);
    if (result.State == PurchaseState.Failed)
        PluginLog.Error("Knightshopper failed: {Message}", result.Message);
}

public void Dispose()
{
    knightshopper.Dispose();
}
```

Cancelling the token passed to `WaitForCompletionAsync` only stops the wait. Call `Cancel` with the operation ID to stop the purchase.

## Buy specific items

Use `StartItems` to supply item IDs instead of using Knightshopper's saved shopping list. This call requires API version 2. Each quantity is the **target inventory total**: if you already own two and request five, Knightshopper aims to bring your total to five, subject to shop bundle sizes. Items must be available for the selected currency.

```csharp
public async Task BuyGilItems(uint firstItemId, uint secondItemId, CancellationToken cancellationToken)
{
    if (!knightshopper.IsAvailable || knightshopper.ApiVersion < 2)
        return;

    var start = knightshopper.StartItems(CurrencyId.Gil,
        [(firstItemId, 5u), (secondItemId, 2u)]);
    if (!start.Started)
    {
        PluginLog.Warning("Knightshopper did not start: {Message}", start.Message);
        return;
    }

    var result = await knightshopper.WaitForCompletionAsync(start.OperationId, cancellationToken: cancellationToken);
    if (result.State == PurchaseState.Failed)
        PluginLog.Error("Knightshopper failed: {Message}", result.Message);
}
```

Duplicate item IDs use the highest requested total. Unique items are capped at one. `StartItems` chooses available unlocked vendors and groups purchases across as few vendors as possible. An empty array returns `EmptyList`; a zero quantity returns `InvalidQuantity`.

## Buy one item from a specific vendor

`StartItemFromVendor` requires API version 5. Call it on Dalamud's framework thread with the currency ID, item ID, target amount, and vendor ID in that order. It starts a purchase operation directly without creating or selecting a shopping list.

```csharp
if (knightshopper.IsAvailable && knightshopper.ApiVersion >= 5)
{
    var start = knightshopper.StartItemFromVendor(CurrencyId.Gil, itemId, 5u, vendorId);
    if (start.Started)
        await knightshopper.WaitForCompletionAsync(start.OperationId, cancellationToken: cancellationToken);
}
```

The amount is the target total, like `StartItems`. If you already own two and request five, Knightshopper aims to bring your total to five, subject to bundle sizes and the player's configured storage settings. Zero returns `InvalidQuantity`, and unique items are capped at one.

Use the vendor's NPC base ID. Equivalent NPC variants grouped under that vendor share the same stock and can be resolved to a reachable placement. If the vendor has no unlocked offer for the item in the requested currency, the call returns `ItemUnavailable` without falling back to another vendor. For Company Seals, pass the quartermaster for the current character's Grand Company.

## Minimum balances for IPC purchases

Players set IPC minimum balances using the plug fields beside their currency balances in Knightshopper. Starting with API version 6, all four purchase start calls enforce these settings when the request starts. A setting of zero allows purchases at any balance. A positive setting requires a known balance at or above that amount.

The purchase operation includes only eligible entries. For example, with an IPC minimum of 1,000 Poetics and 0 Mathematics, a request made with 999 Poetics skips the Poetics entries and can still buy its Mathematics entries. For item ID requests, Knightshopper picks from eligible offers. If every requested purchase is blocked by the thresholds, the call returns `BelowCurrencyThreshold` with `Guid.Empty`.

The **Keep at least** reserve still limits how much a purchase can spend. Manual purchases and saved-list synchronization do not use the IPC minimum.

## Find the closest vendor for an item

`FindClosestVendorAsync` requires Knightshopper API 7 and MappingTheRealm API 7. It ranks the current character's eligible offers by MTR's estimated travel cost. Pass a subtype index to keep the lookup in that subtype, or `-1` for any subtype. The result identifies the logical vendor, shop, and exact NPC actor, territory, and position. A null result means no eligible reachable placement was found. The call neither starts a purchase nor moves the character, and it does not require purchase IPC permission.

## Open a shopping-list import preview

When the user requests an import, check `CanOpenImportPreview` and await `OpenImportPreviewAsync` with the list name, item IDs, and quantities to buy. If the character owns 3 and wants 10 total, send `AmountToBuy: 7u`.

Send a name of 1 to 100 characters and 1 to 500 rows with positive item IDs and amounts. Duplicate item IDs use the largest amount. Knightshopper groups the proposed purchases by currency and shows unavailable items. The player confirms the save in the preview. The call can run without purchase IPC permission and never starts a purchase.

The result codes are `0` for preview queued, `1` for invalid input, `2` when Knightshopper or vendor data is unavailable, `3` when another import preview is active, and `4` when building the preview fails. The result arrives before the player confirms or closes the preview.

## Calls

| Name | Signature | Result |
| --- | --- | --- |
| `Knightshopper.ApiVersion` | `int()` | Current API version: 8. |
| `Knightshopper.IsBusy` | `bool()` | True while any Knightshopper task is running. |
| `Knightshopper.Purchase.Start` | `(int Result, Guid OperationId, string Message)(int)` | Start result, operation ID, and message. |
| `Knightshopper.Purchase.StartShoppingList` | `(int Result, Guid OperationId, string Message)(int, Guid)` | Start a saved list by ID for the requested currency. Requires API version 4. |
| `Knightshopper.Purchase.StartItems` | `(int Result, Guid OperationId, string Message)(int, (uint ItemId, uint Quantity)[])` | Start result, operation ID, and message for a supplied item list. |
| `Knightshopper.Purchase.StartItemFromVendor` | `(int Result, Guid OperationId, string Message)(int currency, uint itemId, uint amount, uint vendorId)` | Start one item purchase from a specified vendor. Requires API version 5. |
| `Knightshopper.Vendor.FindClosestVendor` | `Task<(uint VendorId, uint ShopId, uint ActorId, uint TerritoryId, Vector3 Position, int SubCurrency)?>(int currency, uint itemId, int subCurrency, CancellationToken token)` | Look up the cheapest reachable vendor placement by estimated travel cost. Requires API version 7. |
| `Knightshopper.List.SyncShoppingList` | `(int Result, Guid ListId, string Message)(int, string, (uint ItemId, uint Quantity)[])` | Sync result, saved list ID, and message. Requires API version 3. |
| `Knightshopper.List.GetShoppingLists` | `(Guid Id, string Name)[](int)` | All saved lists for a currency, in display order. Requires API version 4. |
| `Knightshopper.List.OpenImportPreview` | `Task<(int Result, string Message)>(string listName, (uint ItemId, uint AmountToBuy)[] items)` | Queue an import preview. Requires API version 8. |
| `Knightshopper.Purchase.GetStatus` | `(int State, int CurrentIndex, int TotalItems, uint CurrentItemId, string Message)(Guid)` | State, current index, item count, current item ID, and message. |
| `Knightshopper.Purchase.IsRunning` | `bool(Guid)` | True while the operation is running or stopping. |
| `Knightshopper.Purchase.Cancel` | `bool(Guid)` | True when cancellation was requested. |

## List saved shopping lists

`GetShoppingLists` returns a snapshot of every saved list's ID and name for the requested currency. Call it on Dalamud's framework thread. It works without a logged-in character or vendor data. An unknown currency returns an empty array. This read-only call does not require purchase IPC permission.

Tuple element names are defined by the caller's C# type. When subscribing directly, declare the return type as `(Guid Id, string Name)[]` to access `.Id` and `.Name` instead of `.Item1` and `.Item2`.

```csharp
if (knightshopper.IsAvailable && knightshopper.ApiVersion >= 4)
{
    foreach (var list in knightshopper.GetShoppingLists(CurrencyId.Gil))
        PluginLog.Information("Saved list: {Name} ({Id})", list.Name, list.Id);
}
```

## Buy a saved list by ID

`StartShoppingList` takes a currency and a list ID returned by `GetShoppingLists`. It starts that list without changing the selected list. A list ID from another currency, or a deleted list ID, returns `ListNotFound`. The purchase uses the list's items at the time it starts.

```csharp
if (knightshopper.IsAvailable && knightshopper.ApiVersion >= 4)
{
    var start = knightshopper.StartShoppingList(CurrencyId.Gil, listId);
    if (!start.Started)
        PluginLog.Warning("Knightshopper did not start: {Message}", start.Message);
}
```

## Synchronize a saved list

`SyncShoppingList` takes the currency ID, list name, and item/quantity pairs, the same data as the [JSON exporter](ListExport.md). Call it on Dalamud's framework thread. Both IPC permission switches must be enabled and the caller must be on the allowed plugin list, as for `StartItems`.

```csharp
if (knightshopper.IsAvailable && knightshopper.ApiVersion >= 3)
{
    var result = knightshopper.SyncShoppingList(CurrencyId.Gil, "Supplies",
        [(firstItemId, 20u), (secondItemId, 0u), (thirdItemId, 5u)]);
    if (!result.Synced)
        PluginLog.Warning("Knightshopper did not sync: {Message}", result.Message);
}
```

The name is trimmed, must contain 1–100 UTF-16 code units, and is matched exactly (case-sensitive) within that currency. List names are unique per currency. A missing list is created; an existing list keeps its ID and name. Sync creates or replaces the whole list: present entries get the supplied target quantities, new entries are added, omitted entries and zero-quantity entries are removed. An empty array clears the list, or creates an empty list if it is missing. Null arrays, zero item IDs, and more than 500 input rows are rejected.

Duplicate item IDs use the largest positive target; a zero row is ignored if the same ID also has a positive row. Quantities are target inventory totals; unique items are capped at one. All remaining entries are resolved together using JSON import's vendor rules: unlocked shops, a shared vendor where possible, lower territory IDs preferred. Existing vendor/shop/subtype choices may change when syncing. Items already owned still get offers for later purchases.

The character must be logged in and vendor data ready. If any entry cannot be resolved, the existing list and selection remain unchanged. On success the list is saved and selected. This call never starts buying, returns no purchase operation, and emits no purchase completion event. Running purchases use their existing snapshots, so syncing does not modify them. Use a distinctive list name: any allowed plugin syncing the same currency/name updates that same list.

| Value | Sync result |
| ---: | --- |
| 0 | Synced |
| 2 | InvalidCurrency |
| 4 | NotReady |
| 5 | NotLoggedIn |
| 6 | NotAllowed |
| 7 | ItemUnavailable |
| 9 | InvalidName |
| 10 | InvalidItems |
| 11 | AmbiguousName |

Older saved lists with duplicate names are given numbered suffixes when loaded. Their IDs and items are preserved. `AmbiguousName` remains a result for any duplicate names still present in memory.

The returned GUID is the **saved list ID**, not an operation ID; failures return `Guid.Empty`. Existing version 1/2 purchase calls and result codes are unchanged.

## Completion event

Subscribe to `Knightshopper.Purchase.Finished` with this signature:

```csharp
Action<Guid, int, string>
```

The values are the operation ID, final state, and message. The event is sent once for success, failure, or cancellation.

Status polling remains available after the event. Knightshopper keeps recent operation results so callers can handle an event that happened before they subscribed.

## Start results

| Value | Name |
| ---: | --- |
| 0 | Started |
| 1 | Busy |
| 2 | InvalidCurrency |
| 3 | EmptyList |
| 4 | NotReady |
| 5 | NotLoggedIn |
| 6 | NotAllowed |
| 7 | ItemUnavailable |
| 8 | InvalidQuantity |
| 9 | ListNotFound |
| 10 | BelowCurrencyThreshold |

Both IPC permission switches must be enabled to start a purchase. The allowed plugin list applies to `Purchase.Start`, `Purchase.StartShoppingList`, `Purchase.StartItems`, and `Purchase.StartItemFromVendor`. An empty list denies all callers. Knightshopper reads the caller's internal name from Dalamud's IPC context.

## Operation states

| Value | Name |
| ---: | --- |
| 0 | Unknown |
| 1 | Running |
| 2 | CancellationRequested |
| 3 | Succeeded |
| 4 | Failed |
| 5 | Cancelled |

`Cancel` only accepts the ID of the active IPC operation. A return value of `true` means cancellation was requested. Poll the status or wait for the completion event to confirm that the operation stopped.

## Currency IDs

| Value | Currency |
| ---: | --- |
| 0 | BicolorGemstone |
| 1 | CompanySeal |
| 2 | Gil |
| 3 | Hunt |
| 4 | MGP |
| 5 | PVP |
| 6 | Scrip |
| 7 | Tomestone |
| 8 | Firmament |
| 9 | Cosmocredits |
| 10 | OccultCrescent |
