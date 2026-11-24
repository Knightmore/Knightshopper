using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace YourPlugin.Integrations;

// These names match Knightshopper's currency names, not FFXIV currency item IDs.
public enum KnightshopperListCurrency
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

public readonly record struct KnightshopperListItem(
    uint ItemId,
    uint Quantity);

public static class KnightshopperListExport
{
    /// <summary>Creates JSON for Knightshopper's clipboard list importer.</summary>
    /// <remarks>Knightshopper resolves vendor, shop, and subtype when the user imports it.</remarks>
    public static string Encode(
        KnightshopperListCurrency currency,
        string name,
        IEnumerable<KnightshopperListItem> items)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(items);
        if (!Enum.IsDefined(typeof(KnightshopperListCurrency), currency))
            throw new ArgumentOutOfRangeException(nameof(currency));
        name = name.Trim();
        if (name.Length > 100)
            throw new ArgumentException("List names must be at most 100 characters.", nameof(name));

        var rows = new List<object>();
        foreach (var item in items)
        {
            if (rows.Count == 500)
                throw new ArgumentException("Lists must contain at most 500 items.", nameof(items));
            if (item.ItemId == 0 || item.Quantity == 0)
                throw new ArgumentException("Items need a nonzero ID and quantity.", nameof(items));

            rows.Add(new { itemId = item.ItemId, quantity = item.Quantity });
        }

        var json = JsonSerializer.Serialize(new { name, currency = currency.ToString(), items = rows });
        if (json.Length > 65_536 || Encoding.UTF8.GetByteCount(json) > 262_144)
            throw new ArgumentException("The export exceeds Knightshopper's size limits.", nameof(items));
        return json;
    }
}
