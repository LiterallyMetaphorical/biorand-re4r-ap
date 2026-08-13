using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace IntelOrca.Biohazard.BioRand.RE4R
{
    /// <summary>
    /// The "ap-merchant-shop" manifest section (D4, AP-aware merchant).
    ///
    /// The launcher writes it from the apworld's merchant_shop slot_data plus
    /// its own scout of each slot's contents:
    ///   - excluded-item-ids: engine item ids the shop must never SELL this
    ///     seed (the multiworld pool's unique items - the weapons and the
    ///     Biosensor Scope class). Rows keep their sell prices; purchasable
    ///     rows are parked behind the obtained-once gate instead.
    ///   - tiers: classification -> peseta price (the credit-check economy;
    ///     refund gem ids ride the launcher -> mod room file, not this).
    ///   - slots: one entry per shop check, already resolved to a stand-in
    ///     engine item id by the launcher (the fork consumes ids blindly so
    ///     the id table has exactly one owner).
    /// </summary>
    internal sealed class ApMerchantShopConfiguration
    {
        public IReadOnlySet<int> ExcludedItemIds { get; }
        public IReadOnlyDictionary<string, int> TierPrices { get; }
        public IReadOnlyList<ApMerchantShopSlot> Slots { get; }

        private ApMerchantShopConfiguration(
            IReadOnlySet<int> excludedItemIds,
            IReadOnlyDictionary<string, int> tierPrices,
            IReadOnlyList<ApMerchantShopSlot> slots)
        {
            ExcludedItemIds = excludedItemIds;
            TierPrices = tierPrices;
            Slots = slots;
        }

        public static ApMerchantShopConfiguration? FromJson(JsonElement root)
        {
            if (!root.TryGetProperty("ap-merchant-shop", out var element))
                return null;
            if (element.ValueKind != JsonValueKind.Object)
                throw new RandomizerUserException("'ap-merchant-shop' must be a JSON object.");

            var excluded = new HashSet<int>();
            if (element.TryGetProperty("excluded-item-ids", out var excludedElement))
            {
                if (excludedElement.ValueKind != JsonValueKind.Array)
                    throw new RandomizerUserException("'excluded-item-ids' must be a JSON array.");
                foreach (var entry in excludedElement.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Number || !entry.TryGetInt32(out var itemId))
                        throw new RandomizerUserException("'excluded-item-ids' entries must be integer item ids.");
                    excluded.Add(itemId);
                }
            }

            var tierPrices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (element.TryGetProperty("tiers", out var tiersElement))
            {
                if (tiersElement.ValueKind != JsonValueKind.Object)
                    throw new RandomizerUserException("'tiers' must be a JSON object.");
                foreach (var tierProperty in tiersElement.EnumerateObject())
                {
                    if (tierProperty.Value.ValueKind != JsonValueKind.Object
                        || !tierProperty.Value.TryGetProperty("price", out var priceElement)
                        || priceElement.ValueKind != JsonValueKind.Number
                        || !priceElement.TryGetInt32(out var price)
                        || price < 1)
                    {
                        throw new RandomizerUserException(
                            $"Tier '{tierProperty.Name}' must be an object with a positive integer 'price'.");
                    }
                    tierPrices[tierProperty.Name] = price;
                }
            }

            var slots = new List<ApMerchantShopSlot>();
            if (element.TryGetProperty("slots", out var slotsElement))
            {
                if (slotsElement.ValueKind != JsonValueKind.Array)
                    throw new RandomizerUserException("'slots' must be a JSON array.");
                foreach (var slotElement in slotsElement.EnumerateArray())
                {
                    slots.Add(ParseSlot(slotElement));
                }
            }

            var duplicateStandins = slots
                .GroupBy(x => x.StandinItemId)
                .Where(x => x.Count() > 1)
                .Select(x => x.Key)
                .ToArray();
            if (duplicateStandins.Length != 0)
            {
                throw new RandomizerUserException(
                    "'ap-merchant-shop' slots reuse stand-in item id(s) "
                    + string.Join(", ", duplicateStandins)
                    + " - the shop catalog and sold-out state key on the item id, so every slot needs its own.");
            }
            var excludedStandins = slots
                .Where(x => excluded.Contains(x.StandinItemId))
                .Select(x => x.StandinItemId)
                .ToArray();
            if (excludedStandins.Length != 0)
            {
                throw new RandomizerUserException(
                    "'ap-merchant-shop' stand-in item id(s) "
                    + string.Join(", ", excludedStandins)
                    + " also appear in 'excluded-item-ids'.");
            }
            foreach (var slot in slots)
            {
                if (!tierPrices.ContainsKey(slot.Classification))
                {
                    throw new RandomizerUserException(
                        $"Shop slot {slot.Index} has classification '{slot.Classification}' "
                        + "but 'tiers' carries no price for it.");
                }
            }

            return new ApMerchantShopConfiguration(excluded, tierPrices, slots);
        }

        private static ApMerchantShopSlot ParseSlot(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object)
                throw new RandomizerUserException("'slots' entries must be JSON objects.");

            var index = GetInt(element, "index");
            var locationCode = GetLong(element, "location-code");
            var unlockChapter = GetInt(element, "unlock-chapter");
            var standinItemId = GetInt(element, "standin-item-id");
            var displayName = GetNonEmptyString(element, "display-name");
            var playerName = GetNonEmptyString(element, "player-name");
            var classification = GetNonEmptyString(element, "classification");
            var remote = GetBool(element, "remote");

            if (unlockChapter is < 1 or > 16)
                throw new RandomizerUserException($"Shop slot {index} has an out-of-range 'unlock-chapter' ({unlockChapter}).");

            return new ApMerchantShopSlot(
                index, locationCode, unlockChapter, standinItemId,
                displayName, playerName, classification, remote);
        }

        private static int GetInt(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value)
                || value.ValueKind != JsonValueKind.Number
                || !value.TryGetInt32(out var result))
            {
                throw new RandomizerUserException($"Shop slot entries must carry an integer '{name}'.");
            }
            return result;
        }

        private static long GetLong(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value)
                || value.ValueKind != JsonValueKind.Number
                || !value.TryGetInt64(out var result))
            {
                throw new RandomizerUserException($"Shop slot entries must carry an integer '{name}'.");
            }
            return result;
        }

        private static string GetNonEmptyString(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
                throw new RandomizerUserException($"Shop slot entries must carry a string '{name}'.");
            var result = value.GetString();
            if (string.IsNullOrWhiteSpace(result))
                throw new RandomizerUserException($"Shop slot '{name}' must not be empty.");
            return result!;
        }

        private static bool GetBool(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value)
                || (value.ValueKind != JsonValueKind.True && value.ValueKind != JsonValueKind.False))
            {
                throw new RandomizerUserException($"Shop slot entries must carry a boolean '{name}'.");
            }
            return value.GetBoolean();
        }
    }

    internal readonly record struct ApMerchantShopSlot(
        int Index,
        long LocationCode,
        int UnlockChapter,
        int StandinItemId,
        string DisplayName,
        string PlayerName,
        string Classification,
        bool Remote);
}
