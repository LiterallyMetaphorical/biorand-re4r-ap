using System;
using System.Collections.Generic;
using System.Text.Json;

namespace IntelOrca.Biohazard.BioRand.RE4R
{
    internal sealed class ApManifestConfiguration
    {
        public static readonly ApManifestConfiguration Disabled = new(false, [], null, null, null, null);

        public bool Enabled { get; }
        public IReadOnlyDictionary<Guid, ApPlacement> Placements { get; }

        /// <summary>
        /// The AP-aware merchant section (D4). Null when the manifest predates
        /// the feature or the seed has no shop checks: the merchant post-pass
        /// then does nothing at all. The launcher owns slot -> stand-in item
        /// id assignment and the exclusion policy; the fork consumes both.
        /// </summary>
        public ApMerchantShopConfiguration? MerchantShop { get; }

        /// <summary>
        /// The AP-aware Trade tab (Trade takeover, Phase 2). Null when the
        /// manifest predates the feature or the seed leaves the tab to
        /// BioRand: the trade post-pass then does nothing at all.
        /// </summary>
        public ApTradeShopConfiguration? TradeShop { get; }

        /// <summary>
        /// The complete event set Archipelago chose at generation time, as event
        /// tree full names. Null means the key was absent and BioRand rolls its
        /// own events as usual. An empty list is a valid set: random events run
        /// with no event firing at all. See EventModifier.ApplyForcedEvents.
        /// </summary>
        public IReadOnlyList<string>? ForcedEvents { get; }

        /// <summary>
        /// [Starting Arsenal] Engine ids the multiworld precollected into the
        /// player's hands. Their ammo paces from chapter zero
        /// (ValuableDistributor.IsAmmoAvailableYet) so drops match the guns
        /// actually held. Empty when the room predates the option.
        /// </summary>
        public IReadOnlyList<int> StartingWeaponIds { get; }

        /// <summary>
        /// [Starting attachments] The attachments the generator rolled into
        /// the starting case beside the arsenal (50% per gun, scopes
        /// guaranteed on scope-fit guns). Null when the key is absent - a
        /// room from an apworld that predates the roll, which keeps the
        /// legacy arsenal-aimed roll in RandomizeStartLoadout alive; empty
        /// means the generator owns the roll and granted nothing. Kept apart
        /// from StartingWeaponIds because that list feeds ammo pacing.
        /// </summary>
        public IReadOnlyList<int>? StartingAttachmentIds { get; }

        /// <summary>
        /// Expected sha256 over the four event source CSVs, as computed by the
        /// apworld's build_event_tree.py. When present alongside ForcedEvents,
        /// EventModifier verifies it against the data it actually loaded so a
        /// drifted events.csv fails the patch instead of desyncing the logic.
        /// </summary>
        public string? EventDataHash { get; }

        private ApManifestConfiguration(bool enabled, Dictionary<Guid, ApPlacement> placements,
            IReadOnlyList<string>? forcedEvents, string? eventDataHash,
            ApMerchantShopConfiguration? merchantShop,
            ApTradeShopConfiguration? tradeShop,
            IReadOnlyList<int>? startingWeaponIds = null,
            IReadOnlyList<int>? startingAttachmentIds = null)
        {
            Enabled = enabled;
            Placements = placements;
            ForcedEvents = forcedEvents;
            EventDataHash = eventDataHash;
            MerchantShop = merchantShop;
            TradeShop = tradeShop;
            StartingWeaponIds = startingWeaponIds ?? [];
            StartingAttachmentIds = startingAttachmentIds;
        }

        public static ApManifestConfiguration FromJson(string? rawConfigurationJson)
        {
            if (string.IsNullOrWhiteSpace(rawConfigurationJson))
                return Disabled;

            using var document = JsonDocument.Parse(rawConfigurationJson);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new RandomizerUserException("Config JSON root must be an object.");

            var enabled = GetBoolean(root, "ap-mode");
            var startingWeaponIds = new List<int>();
            if (root.TryGetProperty("ap-start-weapons", out var startWeaponsElement)
                && startWeaponsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var weapon in startWeaponsElement.EnumerateArray())
                {
                    if (weapon.TryGetInt32(out var weaponId) && weaponId > 0)
                        startingWeaponIds.Add(weaponId);
                }
            }

            // Null when absent: the null/empty distinction is load-bearing
            // (see the StartingAttachmentIds doc).
            List<int>? startingAttachmentIds = null;
            if (root.TryGetProperty("ap-start-attachments", out var startAttachmentsElement)
                && startAttachmentsElement.ValueKind == JsonValueKind.Array)
            {
                startingAttachmentIds = new List<int>();
                foreach (var attachment in startAttachmentsElement.EnumerateArray())
                {
                    if (attachment.TryGetInt32(out var attachmentId) && attachmentId > 0)
                        startingAttachmentIds.Add(attachmentId);
                }
            }
            var forcedEvents = GetForcedEvents(root);
            var eventDataHash = GetString(root, "ap-event-data-hash");
            var merchantShop = ApMerchantShopConfiguration.FromJson(root);
            var tradeShop = ApTradeShopConfiguration.FromJson(root);
            if (forcedEvents != null && !enabled)
                throw new RandomizerUserException("'ap-forced-events' requires 'ap-mode'.");
            if (merchantShop != null && !enabled)
                throw new RandomizerUserException("'ap-merchant-shop' requires 'ap-mode'.");
            if (tradeShop != null && !enabled)
                throw new RandomizerUserException("'ap-trade-shop' requires 'ap-mode'.");
            if (!root.TryGetProperty("ap-placements", out var placementsElement))
            {
                return enabled
                    ? throw new RandomizerUserException("'ap-mode' requires an 'ap-placements' object.")
                    : Disabled;
            }

            if (placementsElement.ValueKind != JsonValueKind.Object)
                throw new RandomizerUserException("'ap-placements' must be a JSON object.");

            var placements = new Dictionary<Guid, ApPlacement>();
            foreach (var placementProperty in placementsElement.EnumerateObject())
            {
                if (!Guid.TryParse(placementProperty.Name, out var guid))
                    throw new RandomizerUserException($"Invalid AP placement GUID '{placementProperty.Name}'.");
                if (!placements.TryAdd(guid, ParsePlacement(placementProperty)))
                    throw new RandomizerUserException($"Duplicate AP placement GUID '{placementProperty.Name}'.");
            }

            return new ApManifestConfiguration(enabled, placements, forcedEvents, eventDataHash, merchantShop, tradeShop, startingWeaponIds, startingAttachmentIds);
        }

        // A placement is either the legacy bare item id (quantity 1) or an
        // {item, count} object. The engine id alone cannot express the amount:
        // distinct AP items (Rifle Ammo x4 / Rifle Ammo x5) share one engine
        // id, so manifests written since launcher 0.3.3 carry the quantity and
        // world drops match what the received-item path delivers.
        private static ApPlacement ParsePlacement(JsonProperty placementProperty)
        {
            var value = placementProperty.Value;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var bareItemId))
                return new ApPlacement(bareItemId, 1);

            if (value.ValueKind == JsonValueKind.Object)
            {
                if (!value.TryGetProperty("item", out var itemElement)
                    || itemElement.ValueKind != JsonValueKind.Number
                    || !itemElement.TryGetInt32(out var itemId))
                {
                    throw new RandomizerUserException($"AP placement '{placementProperty.Name}' object must carry an integer 'item'.");
                }

                var count = 1;
                if (value.TryGetProperty("count", out var countElement))
                {
                    if (countElement.ValueKind != JsonValueKind.Number || !countElement.TryGetInt32(out count) || count < 1)
                        throw new RandomizerUserException($"AP placement '{placementProperty.Name}' has an invalid 'count'.");
                }

                return new ApPlacement(itemId, count);
            }

            throw new RandomizerUserException($"AP placement '{placementProperty.Name}' must be an item id or an {{item, count}} object.");
        }

        private static IReadOnlyList<string>? GetForcedEvents(JsonElement root)
        {
            if (!root.TryGetProperty("ap-forced-events", out var element))
                return null;
            if (element.ValueKind != JsonValueKind.Array)
                throw new RandomizerUserException("'ap-forced-events' must be a JSON array of event names.");

            var names = new List<string>();
            foreach (var item in element.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                    throw new RandomizerUserException("'ap-forced-events' entries must be strings.");
                var name = item.GetString()!;
                if (string.IsNullOrWhiteSpace(name))
                    throw new RandomizerUserException("'ap-forced-events' entries must not be empty.");
                names.Add(name);
            }
            return names;
        }

        private static string? GetString(JsonElement root, string propertyName)
        {
            if (!root.TryGetProperty(propertyName, out var element))
                return null;
            if (element.ValueKind != JsonValueKind.String)
                throw new RandomizerUserException($"'{propertyName}' must be a string.");
            return element.GetString();
        }

        private static bool GetBoolean(JsonElement root, string propertyName)
        {
            if (!root.TryGetProperty(propertyName, out var element))
                return false;
            if (element.ValueKind != JsonValueKind.True && element.ValueKind != JsonValueKind.False)
                throw new RandomizerUserException($"'{propertyName}' must be a boolean.");
            return element.GetBoolean();
        }
    }

    internal readonly record struct ApPlacement(int ItemId, int Count);
}
