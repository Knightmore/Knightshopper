# Export shopping lists from another plugin

Copy [KnightshopperListExport.cs](KnightshopperListExport.cs) into your plugin and adjust its namespace. It uses C# 10+ and .NET 6+ standard libraries. No Knightshopper assembly reference, Underlings dependency, compression, or IPC connection is needed.

## Format

Export one list per currency:

```json
{
  "name": "Crafting supplies",
  "currency": "Gil",
  "items": [
    { "itemId": 5333, "quantity": 20 },
    { "itemId": 5334, "quantity": 10 }
  ]
}
```

The IDs above illustrate the format; check your intended items against game data. Property and currency names are case-sensitive. Supply `name`, `currency`, and `items`; each item has exactly `itemId` and `quantity`. Both numbers must be integers from 1 through 4,294,967,295. Vendor IDs, shop IDs, and subtype indices are unnecessary.

Quantities are **target inventory totals**, matching IPC: owning two and requesting five means buying enough to reach five, subject to shop bundle sizes. Unique items are capped at one. Duplicate item IDs are combined using the largest target, not added together.

## Export button

In your Dalamud window's draw method:

```csharp
using System;
using System.Linq;
using Dalamud.Bindings.ImGui;
using YourPlugin.Integrations;

if (ImGui.Button("Export to Knightshopper"))
{
    try
    {
        var entries = yourShoppingList.Select(entry =>
            new KnightshopperListItem(entry.ItemId, entry.TargetQuantity));
        var json = KnightshopperListExport.Encode(
            KnightshopperListCurrency.Gil, "Crafting supplies", entries);
        ImGui.SetClipboardText(json);
    }
    catch (ArgumentException exception)
    {
        // Use your plugin's existing error UI or logger.
        pluginLog.Warning(exception, "Could not export the shopping list.");
    }
}
```

`yourShoppingList` and `pluginLog` stand for your own data and logger. You can also serialize the illustrated object yourself with `JsonSerializer.Serialize(...)`, or save the returned JSON in a text file for the user to copy. Do not prepend `KS1:` to JSON.

## Import and vendor selection

Log in, wait for vendor data to load, open the **same currency** in Knightshopper, open the shopping-list dropdown, and click **Paste**. Import creates and selects a new saved list. A name already used by a list for that currency is rejected. Existing lists remain intact and purchases do not start automatically.

Knightshopper resolves every entry, including items already owned, so the saved list remains usable later. Shops failing the current character's existing unlock checks are excluded. If one vendor sells the whole list, Knightshopper picks the common vendor with the lowest known nonzero territory ID. A vendor's lowest location territory ID is used; missing territory information ranks last, and equal ranks use vendor ID.

Otherwise, the existing IPC planner minimizes vendor count. Its search prefers greater item coverage, then lower territory IDs. This fallback does not guarantee the globally lowest territory IDs across every equally small vendor combination. Knightshopper chooses a subtype for multi-subtype currencies; users can adjust the resolved choices afterward.

**Lower territory IDs do not guarantee early-game access.** Shop quest/rank checks do not establish territory reachability. Logical vendors can have multiple locations, and physical route selection still happens when purchasing. Review the chosen vendors before buying.

If any item has no unlocked offer, the whole import is rejected with that item ID. Wrong currency pages, invalid JSON, and oversized lists are also rejected without changing existing lists.

## Currency names and limits

Use `BicolorGemstone`, `Gil`, `Hunt`, `MGP`, `PVP`, `Scrip`, `Tomestone`, `Firmament`, `Cosmocredits`, or `OccultCrescent`. `CompanySeal` is defined in the enum but has no saved-list offer resolver. These are Knightshopper category names, not FFXIV currency item IDs.

Limits: 500 input rows before duplicate merging, a trimmed name of 100 UTF-16 code units, 65,536 JSON characters, and 262,144 UTF-8 bytes. Blank names receive a default imported-list name. Empty lists are allowed.

JSON requires a Knightshopper build containing this importer; older builds only accept `KS1:`. Knightshopper's Copy button continues producing `KS1:`, preserving vendor, shop, and subtype choices. Existing `KS1:` imports keep working; JSON imports resolve offers afresh for the importing character.

Lists copied with **Use closest vendor** enabled preserve that setting for each flagged row. Importing those rows requires a Knightshopper build with closest-vendor support.

For purchasing directly without saving a list, use [StartItems IPC](IPC.md).

To create or update a named saved list directly, without a clipboard step, use [SyncShoppingList IPC](IPC.md#synchronize-a-saved-list) (API version 3). It accepts currency, name, and item/quantity pairs; omitted and zero-quantity entries are removed.

## Development check

Run `KnightshopperListExport.SelfTest()` once to check JSON structure and quantity validation. Then export real items, paste into the matching currency page, and check the name, quantities, vendors, and subtypes. Use items offered by several common vendors to exercise the territory preference.

The parser lives in `Knightshopper/Helpers/ShoppingListShare.cs`, shared offer planning in `Knightshopper/IPC/IpcPurchasePlan.cs`, and import validation/saving in `Knightshopper/Configuration.cs`.
