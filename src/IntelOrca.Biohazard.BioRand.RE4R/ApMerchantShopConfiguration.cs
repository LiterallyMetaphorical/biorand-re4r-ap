using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace IntelOrca.Biohazard.BioRand.RE4R
{
    /// <summary>
    /// The "ap-merchant-shop" manifest section (D4, AP-aware merchant, with
    /// slot rotation).
    ///
    /// The launcher writes it from the apworld's merchant_shop slot_data:
    ///   - excluded-item-ids: engine item ids the shop must never SELL this
    ///     seed (the multiworld pool's unique items - the weapons and the
    ///     Biosensor Scope class). Rows keep their sell prices; purchasable
    ///     rows are parked behind the obtained-once gate instead.
    ///   - tiers: classification -> peseta price (the credit-check economy;
    ///     refund ids and counts ride the launcher -> mod room file, not this).
    ///   - rows: the SHELF. One catalog row per entry, each with a FIXED tier
    ///     price. There are at most twenty because that is how many usable
    ///     stand-in ids exist, and they are a display window, not a home.
    ///   - slots: every CHECK in the room, which routinely outnumbers the
    ///     rows. The mod decides at runtime which check a row is showing, and
    ///     only ever puts a check on a row of its own classification, which is
    ///     what lets the price live in the pak.
    ///
    /// Each check also carries the message GUIDs the launcher assigned it. The
    /// fork bakes its name and caption at exactly those GUIDs, so the mod can
    /// point a row at that text at runtime without either side inventing
    /// strings or reporting anything back.
    /// </summary>
    internal sealed class ApMerchantShopConfiguration
    {
        public IReadOnlySet<int> ExcludedItemIds { get; }
        public IReadOnlyDictionary<string, int> TierPrices { get; }
        public IReadOnlyList<ApMerchantShopRow> Rows { get; }
        public IReadOnlyList<ApMerchantShopSlot> Slots { get; }
        public IReadOnlyList<ApMerchantStaple> Staples { get; }

        /// <summary>
        /// The CampaignManager.Difficulty this room is played on: 10 assisted,
        /// 20 standard, 30 hardcore, 40 professional. A row carries ONE stock
        /// setting and the game matches its difficulty against the one being
        /// played, so a shelf written for the wrong difficulty holds a single
        /// unit of everything (live 2026-09-06: the same save stocked on
        /// standard and did not on assisted). Defaults to standard, which is
        /// what every build before this one assumed.
        /// </summary>
        public int Difficulty { get; }

        private ApMerchantShopConfiguration(
            IReadOnlySet<int> excludedItemIds,
            IReadOnlyDictionary<string, int> tierPrices,
            IReadOnlyList<ApMerchantShopRow> rows,
            IReadOnlyList<ApMerchantShopSlot> slots,
            IReadOnlyList<ApMerchantStaple> staples,
            int difficulty)
        {
            ExcludedItemIds = excludedItemIds;
            TierPrices = tierPrices;
            Rows = rows;
            Slots = slots;
            Staples = staples;
            Difficulty = difficulty;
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

            var rows = new List<ApMerchantShopRow>();
            if (element.TryGetProperty("rows", out var rowsElement))
            {
                if (rowsElement.ValueKind != JsonValueKind.Array)
                    throw new RandomizerUserException("'rows' must be a JSON array.");
                foreach (var rowElement in rowsElement.EnumerateArray())
                {
                    rows.Add(ParseRow(rowElement));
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

            var staples = new List<ApMerchantStaple>();
            if (element.TryGetProperty("staples", out var staplesElement))
            {
                if (staplesElement.ValueKind != JsonValueKind.Array)
                    throw new RandomizerUserException("'staples' must be a JSON array.");
                foreach (var stapleElement in staplesElement.EnumerateArray())
                {
                    staples.Add(ParseStaple(stapleElement));
                }
            }

            Validate(excluded, tierPrices, rows, slots, staples);
            // 10 assisted, 20 standard, 30 hardcore, 40 professional. An
            // older manifest carries no difficulty and reads as standard,
            // which is what every build before this one wrote regardless.
            var difficulty = 20;
            if (element.TryGetProperty("difficulty", out var difficultyElement))
            {
                if (difficultyElement.ValueKind != JsonValueKind.Number
                    || !difficultyElement.TryGetInt32(out difficulty)
                    || (difficulty != 10 && difficulty != 20 && difficulty != 30 && difficulty != 40))
                {
                    throw new RandomizerUserException(
                        "'difficulty' must be 10, 20, 30 or 40 (assisted, standard, hardcore, professional).");
                }
            }

            return new ApMerchantShopConfiguration(excluded, tierPrices, rows, slots, staples, difficulty);
        }

        private static ApMerchantStaple ParseStaple(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object)
                throw new RandomizerUserException("'staples' entries must be JSON objects.");

            var itemId = GetInt(element, "item-id");
            var name = GetNonEmptyString(element, "name");
            var perChapter = GetInt(element, "per-chapter");
            var price = GetInt(element, "price");
            if (perChapter < 1)
                throw new RandomizerUserException($"Staple '{name}' must restock at least one per chapter.");
            if (price < 1)
                throw new RandomizerUserException($"Staple '{name}' must carry a positive 'price'.");

            return new ApMerchantStaple(itemId, name, perChapter, price);
        }

        private static void Validate(
            HashSet<int> excluded,
            Dictionary<string, int> tierPrices,
            List<ApMerchantShopRow> rows,
            List<ApMerchantShopSlot> slots,
            List<ApMerchantStaple> staples)
        {
            // A staple the multiworld owns would be a duplicate of a pool item
            // sitting on the shelf, which is the exact hole the exclusion pass
            // exists to close.
            var pooledStaples = staples
                .Where(x => excluded.Contains(x.ItemId))
                .Select(x => x.Name)
                .ToArray();
            if (pooledStaples.Length != 0)
            {
                throw new RandomizerUserException(
                    "'staples' would restock "
                    + string.Join(", ", pooledStaples)
                    + ", which 'excluded-item-ids' says the multiworld owns this seed.");
            }

            var stapleOnARow = staples
                .Where(x => rows.Any(row => row.ItemId == x.ItemId))
                .Select(x => x.Name)
                .ToArray();
            if (stapleOnARow.Length != 0)
            {
                throw new RandomizerUserException(
                    "'staples' collides with a shelf row id for "
                    + string.Join(", ", stapleOnARow)
                    + " - a row cannot be both a check and a consumable.");
            }

            if (slots.Count != 0 && rows.Count == 0)
            {
                throw new RandomizerUserException(
                    "'ap-merchant-shop' carries checks but no 'rows'. Rows are the shelf; without "
                    + "them no check can ever be displayed. This manifest was written by a launcher "
                    + "from before slot rotation.");
            }

            var duplicateRows = rows
                .GroupBy(x => x.ItemId)
                .Where(x => x.Count() > 1)
                .Select(x => x.Key)
                .ToArray();
            if (duplicateRows.Length != 0)
            {
                throw new RandomizerUserException(
                    "'ap-merchant-shop' reuses row item id(s) "
                    + string.Join(", ", duplicateRows)
                    + " - the shop catalog and sold-out state key on the item id, so every row needs its own.");
            }

            var excludedRows = rows
                .Where(x => excluded.Contains(x.ItemId))
                .Select(x => x.ItemId)
                .ToArray();
            if (excludedRows.Length != 0)
            {
                throw new RandomizerUserException(
                    "'ap-merchant-shop' row item id(s) "
                    + string.Join(", ", excludedRows)
                    + " also appear in 'excluded-item-ids'.");
            }

            var duplicateIdentities = slots
                .GroupBy(x => x.Identity, StringComparer.Ordinal)
                .Where(x => x.Count() > 1)
                .Select(x => x.Key)
                .ToArray();
            if (duplicateIdentities.Length != 0)
            {
                throw new RandomizerUserException(
                    "'ap-merchant-shop' reuses check identity "
                    + string.Join(", ", duplicateIdentities)
                    + " - the mod acknowledges checks by identity, so a duplicate silently loses one.");
            }

            foreach (var row in rows)
            {
                if (!tierPrices.ContainsKey(row.Classification))
                {
                    throw new RandomizerUserException(
                        $"Shop row {row.ItemId} has classification '{row.Classification}' "
                        + "but 'tiers' carries no price for it.");
                }
            }

            foreach (var slot in slots)
            {
                if (!tierPrices.ContainsKey(slot.Classification))
                {
                    throw new RandomizerUserException(
                        $"Shop check '{slot.Identity}' has classification '{slot.Classification}' "
                        + "but 'tiers' carries no price for it.");
                }

                // A row's price is baked, so a check can only ever be shown on
                // a row of its own classification. With no such row it would be
                // permanently invisible, which in Archipelago means a location
                // nobody can reach.
                if (!rows.Any(x => string.Equals(x.Classification, slot.Classification, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new RandomizerUserException(
                        $"Shop check '{slot.Identity}' is classified '{slot.Classification}' "
                        + "but no shelf row carries that classification, so it could never be displayed.");
                }
            }
        }

        private static ApMerchantShopRow ParseRow(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object)
                throw new RandomizerUserException("'rows' entries must be JSON objects.");

            var itemId = GetInt(element, "item-id");
            var classification = GetNonEmptyString(element, "classification");
            var price = GetInt(element, "price");
            if (price < 1)
                throw new RandomizerUserException($"Shop row {itemId} must carry a positive 'price'.");

            return new ApMerchantShopRow(itemId, classification, price);
        }

        private static ApMerchantShopSlot ParseSlot(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object)
                throw new RandomizerUserException("'slots' entries must be JSON objects.");

            var index = GetInt(element, "index");
            var identity = GetNonEmptyString(element, "identity");
            var locationCode = GetLong(element, "location-code");
            var unlockChapter = GetInt(element, "unlock-chapter");
            var displayName = GetNonEmptyString(element, "display-name");
            var playerName = GetNonEmptyString(element, "player-name");
            var classification = GetNonEmptyString(element, "classification");
            var remote = GetBool(element, "remote");
            var nameMsgGuid = GetGuid(element, "name-msg-guid");
            var captionMsgGuid = GetGuid(element, "caption-msg-guid");

            // Optional: zero for a remote check, and for a local one the item
            // table could not name. Zero means "keep the AP dressing".
            var itemId = 0;
            if (element.TryGetProperty("item-id", out var itemIdElement)
                && itemIdElement.ValueKind == JsonValueKind.Number)
            {
                itemIdElement.TryGetInt32(out itemId);
            }

            var chapterOrdinal = 1;
            if (element.TryGetProperty("chapter-ordinal", out var ordinalElement)
                && ordinalElement.ValueKind == JsonValueKind.Number)
            {
                ordinalElement.TryGetInt32(out chapterOrdinal);
            }

            if (unlockChapter is < 1 or > 16)
                throw new RandomizerUserException($"Shop check '{identity}' has an out-of-range 'unlock-chapter' ({unlockChapter}).");

            return new ApMerchantShopSlot(
                index, identity, locationCode, unlockChapter, chapterOrdinal,
                itemId, nameMsgGuid, captionMsgGuid,
                displayName, playerName, classification, remote);
        }

        private static int GetInt(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value)
                || value.ValueKind != JsonValueKind.Number
                || !value.TryGetInt32(out var result))
            {
                throw new RandomizerUserException($"Shop entries must carry an integer '{name}'.");
            }
            return result;
        }

        private static long GetLong(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value)
                || value.ValueKind != JsonValueKind.Number
                || !value.TryGetInt64(out var result))
            {
                throw new RandomizerUserException($"Shop entries must carry an integer '{name}'.");
            }
            return result;
        }

        private static string GetNonEmptyString(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
                throw new RandomizerUserException($"Shop entries must carry a string '{name}'.");
            var result = value.GetString();
            if (string.IsNullOrWhiteSpace(result))
                throw new RandomizerUserException($"Shop entry '{name}' must not be empty.");
            return result!;
        }

        private static Guid GetGuid(JsonElement element, string name)
        {
            var text = GetNonEmptyString(element, name);
            if (!Guid.TryParse(text, out var result) || result == Guid.Empty)
                throw new RandomizerUserException($"Shop entry '{name}' must be a non-empty GUID.");
            return result;
        }

        private static bool GetBool(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value)
                || (value.ValueKind != JsonValueKind.True && value.ValueKind != JsonValueKind.False))
            {
                throw new RandomizerUserException($"Shop entries must carry a boolean '{name}'.");
            }
            return value.GetBoolean();
        }
    }

    internal readonly record struct ApMerchantShopRow(
        int ItemId,
        string Classification,
        int Price);

    internal readonly record struct ApMerchantStaple(
        int ItemId,
        string Name,
        int PerChapter,
        int Price);

    internal readonly record struct ApMerchantShopSlot(
        int Index,
        string Identity,
        long LocationCode,
        int UnlockChapter,
        int ChapterOrdinal,
        int ItemId,
        Guid NameMsgGuid,
        Guid CaptionMsgGuid,
        string DisplayName,
        string PlayerName,
        string Classification,
        bool Remote);
}
