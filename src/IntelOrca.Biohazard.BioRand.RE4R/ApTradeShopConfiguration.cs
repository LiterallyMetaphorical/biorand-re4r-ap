using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace IntelOrca.Biohazard.BioRand.RE4R
{
    /// <summary>
    /// The "ap-trade-shop" manifest section (Trade takeover, Phase 2).
    ///
    /// The buy tab's twin is <see cref="ApMerchantShopConfiguration"/> and this
    /// reads the same way on purpose, because the tabs pose the same problem:
    /// far more checks than places to show them, so the pak bakes a small
    /// window of slots and the mod rotates checks through it.
    ///
    /// The launcher writes it from the apworld's trade_shop slot_data:
    ///   - velvet-blue-spinel: price of the one infinite exchange slot.
    ///   - gems: the three restocking exchange slots, name -> (item id,
    ///     spinel). These are REAL items, so they need no stand-in.
    ///   - spinel-item-id: the wallet currency, carried for the mod.
    ///   - stripped-item-ids: engine ids the multiworld holds instead of the
    ///     tab. Advisory here - the strip below is by row TYPE, which is
    ///     stricter - but logged so a mismatch is visible.
    ///   - slots: the rotating CHECK window. Stand-in ids with a FIXED spinel
    ///     price, disjoint from the shelf's rows (they partition one pool of
    ///     20 safe ids; MERCHANT_TRADE_DESIGN.md 4.6.9).
    ///   - checks: every trade check in the room, each carrying the message
    ///     GUIDs the launcher assigned so the fork can bake its text and the
    ///     mod can point a slot at it without inventing strings.
    ///
    /// Absent for rooms from an apworld that predates the takeover, which
    /// leaves the Trade tab exactly as BioRand made it.
    /// </summary>
    internal sealed class ApTradeShopConfiguration
    {
        public int VelvetBlueSpinel { get; }
        public int SpinelItemId { get; }
        public IReadOnlyList<ApTradeGem> Gems { get; }
        public IReadOnlySet<int> StrippedItemIds { get; }
        public IReadOnlyList<ApTradeSlot> Slots { get; }
        public IReadOnlyList<ApTradeCheck> Checks { get; }

        /// <summary>
        /// Where the EMPTY-slot text is baked (launcher-derived, 2026-09-02).
        /// The mod points a slot at it whenever the slot has nothing to show,
        /// so a slot that just sold its check stops advertising it.
        /// <see cref="Guid.Empty"/> when the manifest predates them; the bake
        /// then mints fresh GUIDs the mod cannot point at.
        /// </summary>
        public Guid EmptySlotNameMsgGuid { get; }
        public Guid EmptySlotCaptionMsgGuid { get; }

        private ApTradeShopConfiguration(
            int velvetBlueSpinel,
            int spinelItemId,
            IReadOnlyList<ApTradeGem> gems,
            IReadOnlySet<int> strippedItemIds,
            IReadOnlyList<ApTradeSlot> slots,
            IReadOnlyList<ApTradeCheck> checks,
            Guid emptySlotNameMsgGuid,
            Guid emptySlotCaptionMsgGuid)
        {
            VelvetBlueSpinel = velvetBlueSpinel;
            SpinelItemId = spinelItemId;
            Gems = gems;
            StrippedItemIds = strippedItemIds;
            Slots = slots;
            Checks = checks;
            EmptySlotNameMsgGuid = emptySlotNameMsgGuid;
            EmptySlotCaptionMsgGuid = emptySlotCaptionMsgGuid;
        }

        public static ApTradeShopConfiguration? FromJson(JsonElement root)
        {
            if (!root.TryGetProperty("ap-trade-shop", out var element))
                return null;
            if (element.ValueKind != JsonValueKind.Object)
                throw new RandomizerUserException("'ap-trade-shop' must be a JSON object.");

            var velvetBlueSpinel = ReadInt(element, "velvet-blue-spinel", minimum: 1);
            var spinelItemId = ReadInt(element, "spinel-item-id", minimum: 1);
            var emptySlotNameMsgGuid = ReadOptionalGuid(element, "empty-name-msg-guid");
            var emptySlotCaptionMsgGuid = ReadOptionalGuid(element, "empty-caption-msg-guid");

            var gems = new List<ApTradeGem>();
            if (element.TryGetProperty("gems", out var gemsElement))
            {
                if (gemsElement.ValueKind != JsonValueKind.Object)
                    throw new RandomizerUserException("'gems' must be a JSON object.");
                // Ordinal by name so the baked slot order is stable across
                // patches of the same room - a reordered tab would look like a
                // content change to a player comparing screenshots.
                foreach (var gemProperty in gemsElement.EnumerateObject().OrderBy(x => x.Name, StringComparer.Ordinal))
                {
                    if (gemProperty.Value.ValueKind != JsonValueKind.Object)
                        throw new RandomizerUserException($"Gem '{gemProperty.Name}' must be a JSON object.");
                    gems.Add(new ApTradeGem(
                        gemProperty.Name,
                        ReadInt(gemProperty.Value, "item-id", minimum: 1),
                        ReadInt(gemProperty.Value, "spinel", minimum: 1)));
                }
            }

            var stripped = new HashSet<int>();
            if (element.TryGetProperty("stripped-item-ids", out var strippedElement))
            {
                if (strippedElement.ValueKind != JsonValueKind.Array)
                    throw new RandomizerUserException("'stripped-item-ids' must be a JSON array.");
                foreach (var entry in strippedElement.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Number || !entry.TryGetInt32(out var itemId))
                        throw new RandomizerUserException("'stripped-item-ids' entries must be integer item ids.");
                    stripped.Add(itemId);
                }
            }

            var slots = new List<ApTradeSlot>();
            if (element.TryGetProperty("slots", out var slotsElement))
            {
                if (slotsElement.ValueKind != JsonValueKind.Array)
                    throw new RandomizerUserException("'slots' must be a JSON array.");
                foreach (var entry in slotsElement.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Object)
                        throw new RandomizerUserException("'slots' entries must be JSON objects.");
                    slots.Add(new ApTradeSlot(
                        ReadInt(entry, "item-id", minimum: 1),
                        ReadString(entry, "tier"),
                        ReadInt(entry, "price-spinel", minimum: 1)));
                }
            }

            // A stand-in shown twice would make one slot's runtime text
            // overwrite the other's - the exact reason the trade window has its
            // own ids instead of borrowing the shelf's.
            var duplicateSlotId = slots
                .GroupBy(slot => slot.ItemId)
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicateSlotId != null)
            {
                throw new RandomizerUserException(
                    $"Trade slot item id {duplicateSlotId.Key} appears more than once; " +
                    "each slot needs its own stand-in.");
            }

            var checks = new List<ApTradeCheck>();
            if (element.TryGetProperty("checks", out var checksElement))
            {
                if (checksElement.ValueKind != JsonValueKind.Array)
                    throw new RandomizerUserException("'checks' must be a JSON array.");
                foreach (var entry in checksElement.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Object)
                        throw new RandomizerUserException("'checks' entries must be JSON objects.");
                    checks.Add(new ApTradeCheck(
                        ReadString(entry, "identity"),
                        ReadString(entry, "tier"),
                        ReadInt(entry, "price-spinel", minimum: 1),
                        ReadInt(entry, "chapter", minimum: 1),
                        ReadOptionalInt(entry, "item-id"),
                        ReadGuid(entry, "name-msg-guid"),
                        ReadGuid(entry, "caption-msg-guid"),
                        ReadOptionalString(entry, "display-name"),
                        ReadOptionalString(entry, "player-name")));
                }
            }

            // Every check must have somewhere to appear. A tier with checks but
            // no slot would be permanently unbuyable, which on this tab means
            // permanently unsendable - a silent lost-check class, so it fails
            // the patch instead.
            var slotTiers = slots
                .Select(slot => slot.Tier)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var orphanTier = checks
                .Select(check => check.Tier)
                .FirstOrDefault(tier => !slotTiers.Contains(tier));
            if (checks.Count > 0 && orphanTier != null)
            {
                throw new RandomizerUserException(
                    $"Trade checks of tier '{orphanTier}' have no slot to display them. " +
                    "The room's trade slots and checks disagree; regenerate the seed.");
            }

            return new ApTradeShopConfiguration(
                velvetBlueSpinel, spinelItemId, gems, stripped, slots, checks,
                emptySlotNameMsgGuid, emptySlotCaptionMsgGuid);
        }

        private static int ReadInt(JsonElement element, string name, int minimum)
        {
            if (!element.TryGetProperty(name, out var value)
                || value.ValueKind != JsonValueKind.Number
                || !value.TryGetInt32(out var parsed)
                || parsed < minimum)
            {
                throw new RandomizerUserException(
                    $"Trade shop entries must carry an integer '{name}' of at least {minimum}.");
            }
            return parsed;
        }

        private static int ReadOptionalInt(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value)
                || value.ValueKind != JsonValueKind.Number
                || !value.TryGetInt32(out var parsed))
            {
                return 0;
            }
            return parsed;
        }

        private static string ReadString(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value)
                || value.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(value.GetString()))
            {
                throw new RandomizerUserException($"Trade shop entries must carry a non-empty '{name}'.");
            }
            return value.GetString()!;
        }

        private static string ReadOptionalString(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
                return string.Empty;
            return value.GetString() ?? string.Empty;
        }

        private static Guid ReadGuid(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value)
                || value.ValueKind != JsonValueKind.String
                || !Guid.TryParse(value.GetString(), out var parsed))
            {
                throw new RandomizerUserException($"Trade shop entries must carry a GUID '{name}'.");
            }
            return parsed;
        }

        private static Guid ReadOptionalGuid(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value)
                || value.ValueKind != JsonValueKind.String
                || !Guid.TryParse(value.GetString(), out var parsed))
            {
                return Guid.Empty;
            }
            return parsed;
        }
    }

    internal readonly record struct ApTradeGem(string Name, int ItemId, int Spinel);

    /// <summary>
    /// One trade display slot: a stand-in engine item id and the FIXED spinel
    /// price baked with it. The mod only shows a check of this tier here.
    /// </summary>
    internal readonly record struct ApTradeSlot(int ItemId, string Tier, int PriceSpinel);

    internal readonly record struct ApTradeCheck(
        string Identity,
        string Tier,
        int PriceSpinel,
        int Chapter,
        int ItemId,
        Guid NameMsgGuid,
        Guid CaptionMsgGuid,
        string DisplayName,
        string PlayerName);
}
