using System;
using System.Collections.Generic;
using System.Linq;
using IntelOrca.Biohazard.REE.Rsz;

namespace IntelOrca.Biohazard.BioRand.RE4R.Modifiers
{
    // D4, the AP-aware merchant post-pass: BioRand proposes, AP disposes.
    // Runs directly after MerchantShopModifier over whichever base the mode
    // produced (the untouched vanilla shop in Modes 1-2, the random-merchant
    // rewrite in Mode 3) and owns everything Archipelago about the shop:
    //
    //   - Pool exclusion. The multiworld's unique items are never SOLD.
    //     Purchasable rows for excluded ids go behind the obtained-once gate
    //     (vanilla's cond=4, the SG-09 R / Punisher semantics), which closes
    //     pre-delivery purchase - the upgrade-merge hole and the
    //     buy-your-own-check anticlimax - while sell prices and post-delivery
    //     buy-back keep working. Restock additions and spinel rewards
    //     offering excluded ids are removed outright.
    //
    //   - Check slots. One catalog row per manifest slot on a launcher-owned
    //     stand-in item id: unlock timing = the slot's physical chapter
    //     (waypoint unlocks are cumulative and the row carries no sale
    //     windows, so a slot never expires), stock max 1 = the native
    //     SOLD OUT state after purchase, price = the credit-check tier for
    //     the slot's classification, caption/name = the real multiworld item
    //     and owner, baked at patch time.
    //
    //   - Stand-in plumbing. Each slot id gets the SW - Glasses placeholder
    //     recipe (ApPlaceholderItemPatch): item definition, message ids,
    //     KeyTreasure GUI resource and shop model settings copied from the
    //     Separate Ways user files with the id swapped. A purchase that ever
    //     slips past the client interception therefore leaks a worthless
    //     sell-for-zero treasure, not anything real.
    //
    // The canonical stand-in id table (launcher-owned; kept here for
    // reference and for hand-written test manifests) is 24 cut ids the
    // ItemID enum knows and neither campaign uses:
    //   120481600, 120960000, 118880000, 118881600, 118883200, 118884800,
    //   118886400, 118892800, 118894400, 118896000, 118897600, 118899200,
    //   118900800, 118902400, 118908800, 118910400, 118918400, 123689600,
    //   123691200, 123692800, 112809600, 112811200, 112812800, 119291200
    // The last four already carry vanilla catalog sell rows or defs; their
    // definitions are left as-is when present (messages still repoint), so
    // prefer the front of the table - the apworld's slot order does.
    internal class ApMerchantShopModifier : Modifier
    {
        private const int PlaceholderItemId = 120486400; // SW - Glasses

        private const string ItemDefinitionPathAo = "natives/stm/_anotherorder/appsystem/ui/userdata/itemdefinitionuserdata_ao.user.2";
        private const string ItemDefinitionPathMain = "natives/stm/_chainsaw/appsystem/ui/userdata/itemdefinitionuserdata.user.2";
        private const string ItemMessagePathAo = "natives/stm/_anotherorder/appsystem/ui/userdata/itemmessageidsettinguserdata_ao.user.2";
        private const string ItemMessagePathMain = "natives/stm/_chainsaw/appsystem/ui/userdata/itemmessageidsettinguserdata.user.2";
        private const string KeyTreasureResourcePathAo = "natives/stm/_anotherorder/appsystem/ui/userdata/guiresourcesettinguserdata_keytreasure_ao.user.2";
        private const string KeyTreasureResourcePathMain = "natives/stm/_chainsaw/appsystem/ui/userdata/guiresource/guiresourcesettinguserdata_keytreasure.user.2";
        private const string ShopItemModelPathAo = "natives/stm/_anotherorder/appsystem/ui/userdata/ingameshopitemmodelsettinguserdata_ao.user.2";
        private const string ShopItemModelPath1st = "natives/stm/_chainsaw/appsystem/ui/userdata/ingameshopitemmodelsettinguserdata_1st.user.2";
        private const string ShopItemModelPath2nd = "natives/stm/_chainsaw/appsystem/ui/userdata/ingameshopitemmodelsettinguserdata_2nd.user.2";
        // [Stand-in shop models] One minted main-campaign prefab shows the AP
        // logo for every check row: the fuel canister's shop prefab is the
        // donor frame (FlamethrowerPatch mints from the same template), and
        // the mesh swap targets the logo that ap_placeholder_model.zip
        // installs over sm75_304.
        // One minted prefab PER stand-in (2026-09-02). Every stand-in used to
        // share ingameshop_itemmodel_ap_check_00.pfb, whose single GameObject
        // carries one name - and the shop showed the AP model for exactly one
        // stand-in per session on the shelf and for none on the trade tab,
        // with every entry verified pointing at that one shared file in the
        // patched pak. Vanilla gives every item its own prefab and its own
        // object name, so the takeover now does the same: file and object are
        // both named after the item id.
        private const string ApCheckShopModelPrefabDir = "_chainsaw/appsystem/prefab/gui/ingameshop/itemmodel/";
        private static string ApCheckShopModelPrefabRef(int itemId)
            => $"{ApCheckShopModelPrefabDir}ingameshop_itemmodel_ap_check_{itemId}.pfb";
        private static string ApCheckShopModelPrefabPath(int itemId)
            => $"natives/stm/{ApCheckShopModelPrefabRef(itemId)}.17";
        private static string ApCheckShopModelObjectName(int itemId)
            => $"InGameShop_ItemModel_ap_check_{itemId}";
        private const string ShopModelDonorPrefabPath = "natives/stm/_chainsaw/appsystem/prefab/gui/ingameshop/itemmodel/ingameshop_itemmodel_sm70_500_00.pfb.17";

        // [Key item models, 2026-09-03] A local check shows its real item's
        // model: the mod hands the game the real id and the game instantiates
        // that id's model entry. Key items have no entry (vanilla never sells
        // them), so those rows showed nothing. Every such item now gets a
        // shop prefab minted from the donor with the item's own mesh, read
        // from the valuables-tab prefab that every key item has; a row in
        // both main model tables; and a framing row in the merchant's model
        // param table cloned from a vanilla key item's (the Level 3 Keycard:
        // a flat card, square-on, offset (0.34, 0.004, 0.15), no tilt).
        // Items with no valuables-tab prefab (the bonus weapons, the gold
        // case) are left to the AP logo, and the mod refuses to swap a row to
        // an item the game cannot model.
        private const string KeyTreasurePrefabDir = "natives/stm/_chainsaw/appsystem/prefab/gui/keytreasure/itemmodel/";
        private const string ShopItemModelParamPathMain = "natives/stm/_chainsaw/appsystem/character/ch2a7z0/userdata/weaponmerchantitemmodelparamuserdata.user.2";
        private const int ShopModelParamTemplateItemId = 119214400;
        private static string ApItemShopModelPrefabRef(int itemId)
            => $"{ApCheckShopModelPrefabDir}ingameshop_itemmodel_ap_item_{itemId}.pfb";
        private static string ApItemShopModelPrefabPath(int itemId)
            => $"natives/stm/{ApItemShopModelPrefabRef(itemId)}.17";
        private static string ApItemShopModelObjectName(int itemId)
            => $"InGameShop_ItemModel_ap_item_{itemId}";

        // sm7x prop ids are 112000000 + 1600 * (1000 * (family - 70) + index),
        // so the mesh family and index fall straight out of the id.
        private static string MeshNameOf(int itemId)
        {
            var index = (itemId - 112000000) / 1600;
            return $"sm{70 + index / 1000}_{index % 1000:000}";
        }
        private const string ApLogoMeshPath = "_chainsaw/environment/sm/sm7x/sm75/sm75_304/sm75_304_00.mesh";
        private const string ApLogoMaterialPath = "_chainsaw/environment/sm/sm7x/sm75/sm75_304/sm75_304_00_mat.mdf2";
        private const string ItemNameMsgPath = "natives/stm/_chainsaw/message/mes_main_item/ch_mes_main_item_name.msg.22";
        private const string ItemCaptionMsgPath = "natives/stm/_chainsaw/message/mes_main_item/ch_mes_main_item_caption.msg.22";

        public override void Apply(ChainsawRandomizer randomizer, RandomizerLogger logger)
        {
            var manifest = randomizer.ApManifestConfiguration;
            if (!manifest.Enabled)
                return;
            if (randomizer.Campaign != Campaign.Leon)
                return;
            // The two tabs are gated SEPARATELY. A room can legitimately turn
            // the buy tab off and keep the Trade takeover on
            // (merchant_checks_per_chapter: 0 with the gear shuffle still on),
            // and an early return on a null MerchantShop would silently leave
            // that room's Trade tab exactly as BioRand made it - vanilla stock,
            // no check slots, and a player wondering where the feature went.
            if (manifest.MerchantShop == null && manifest.TradeShop == null)
                return;

            var fileRepository = randomizer.FileRepository;
            var shop = ChainsawMerchantShop.FromData(fileRepository, randomizer.Campaign);

            if (manifest.MerchantShop is { } config)
            {
                logger.Push("AP merchant shop");
                StripExcludedItems(shop, config, logger);
                StripExtraContentConversions(fileRepository, config, logger);
                var captionRng = randomizer.GetRng("modifier/apmerchantcaption");
                var rowCaptionMsgIds = MintRows(fileRepository, config, captionRng, logger);
                BakeCheckText(fileRepository, config, logger);
                AddCheckRows(shop, config, rowCaptionMsgIds, logger);
                AddStockAdditions(shop, config, logger);
                RestockStaples(shop, config, logger);
                logger.Pop();
            }

            // [Trade takeover, Phase 2] The tab next door. Deliberately after
            // the buy tab and on the same ChainsawMerchantShop instance, so
            // both halves land in one Save.
            if (manifest.TradeShop is { } tradeConfig)
            {
                logger.Push("AP merchant trade");
                ApplyTradeTab(shop, fileRepository, tradeConfig, logger);
                logger.Pop();
            }

            shop.Save(fileRepository);
        }

        // [Trade takeover, Phase 2] Reward-id layout. The measured budget is
        // ids 0-31 (id 32 registers but its claim does NOT survive a
        // save/reload - live, 2026-08-31, MERCHANT_TRADE_DESIGN.md 4.6.5), and
        // a claim that does not persist re-arms the slot on reload, which
        // double-charges the player for a check the server already banked. So
        // check slots take the LOWEST ids and the exchange rows sit above
        // them: the claimable half of the tab is as far from the edge as it
        // can get.
        private const int TradeCheckSlotFirstRewardId = 0;

        // The exchange row's item. Selecting it by "the first unlimited row"
        // was WRONG and a real patch run caught it: vanilla's Trade tab has
        // TWO _RecieveType 1 rows - Velvet Blue (this) and the Gold Token
        // (119288000) - and the Gold Token comes FIRST. That logic repriced
        // the Gold Token to the Velvet Blue's spinel cost and stripped the
        // actual Velvet Blue. It only looked correct in testing because
        // BioRand's own trade randomization had already rewritten the table
        // before this pass ran; with that randomization off, it would ship.
        //
        // The row is now WRITTEN, not preserved, so nothing depends on what
        // survived upstream. The price is the seed's (manifest), the identity
        // is the game's (this constant), same split as the drop catalogs.
        private const int VelvetBlueItemId = 120864000;

        // The OTHER vanilla unlimited exchange row, kept rather than stripped
        // (Cam, 2026-08-31). Gold Tokens cost 3 spinel and are infinitely
        // claimable in vanilla, so preserving the row changes nothing - it is
        // vanilla functionality surviving the takeover, not a new lever.
        //
        // The 2026-08-31 exchange haircut deliberately does NOT apply. That
        // haircut prices the spinel -> pesetas loop, and Gold Token has no
        // value entry: it cannot be sold at all, so there is no loop to price.
        // It is also NOT a money faucet for the same reason, which is why it
        // leaves the 2,500-per-spinel invariant alone.
        //
        // Its window is vanilla's too. Everything else this pass writes is
        // always-visible because the mod owns check gating, but this row is
        // not a check - it is vanilla stock, so it keeps vanilla's chapters.
        private const int GoldTokenItemId = 119288000;
        private const int GoldTokenSpinel = 3;
        private const int GoldTokenStartChapter = 10;
        private const int GoldTokenEndChapter = 16;

        // What a trade slot says when it has nothing to show (Cam's wording,
        // 2026-09-02). The pak bakes every slot open because at patch time
        // nothing knows which slots will hold a check on a given day; the mod
        // closes the empty ones at runtime and points them at this text. It
        // is also what the tab reads with the mod absent, so it has to be
        // honest on its own.
        private const string EmptyTradeSlotName = "[AP] Nothing to Trade";
        private const string EmptyTradeSlotCaption =
            "Nothing to Trade here yet, Stranger -\r\ncome find me again later for more.";

        // A check's caption: the buy tab's line, so the Merchant is one
        // character across both tabs (Cam, 2026-09-02). For a LOCAL check the
        // mod swaps in the item's own caption at runtime, as the buy tab does.
        private const string TradeCheckCaption =
            "Not from this village, nor this world.\r\nThe Merchant is holding it for a stranger.";

        /// <summary>
        /// Rewrite the Trade tab: strip what the multiworld now holds, keep the
        /// exchange, and mint the rotating check window.
        ///
        /// The strip is by ROW TYPE, not by item id. Every vanilla one-shot row
        /// goes - all eleven, the Fighting Knife included - and only the single
        /// unlimited Velvet Blue row survives. That is stricter than matching
        /// stripped-item-ids and it is deliberate: a row this pass fails to
        /// remove sells a player an item the multiworld is also holding, and
        /// the id list can only ever describe what the apworld KNOWS it pooled.
        /// The list is still checked, so a disagreement is logged rather than
        /// silently absorbed.
        /// </summary>
        private static void ApplyTradeTab(
            ChainsawMerchantShop shop,
            FileRepository fileRepository,
            ApTradeShopConfiguration config,
            RandomizerLogger logger)
        {
            var settings = shop.Rewards._Settings;

            // Everything the tab had goes; the exchange rows are written from
            // scratch below. Nothing is "preserved", so this pass does not care
            // what BioRand's own trade randomization left behind, and there is
            // no survivor to pick wrongly.
            var stripped = settings.ToArray();
            foreach (var row in stripped)
            {
                var note = config.StrippedItemIds.Contains(row._RewardItemId)
                    ? ""
                    : " (NOT in the room's strip list)";
                logger.LogLine(
                    $"Stripped trade row {row._RewardId}: item {row._RewardItemId} " +
                    $"at {row._SpinelCount} spinel{note}");
            }
            var unstripped = config.StrippedItemIds
                .Where(itemId => !stripped.Any(row => row._RewardItemId == itemId))
                .ToArray();
            if (unstripped.Length > 0)
            {
                // Not fatal: the room may pool an item whose row this build of
                // the game does not carry. Worth a line so a real drift is
                // visible in the log rather than inferred from a bug report.
                logger.LogLine(
                    "Room expected to strip item id(s) with no vanilla trade row: " +
                    string.Join(", ", unstripped));
            }

            // Every stand-in needs to be a real item before a slot can show it:
            // definition, message setting, the key/treasure GUI resource, and
            // (since 2026-09-02, parity with the shelf) a shop MODEL entry. The
            // trade tab instantiates a selected row's 3D model through the same
            // InGameShopManager path the buy tab uses, and a stand-in with no
            // model entry simply shows nothing. With the entry pointed at the
            // minted AP prefab, a remote tile shows the Archipelago logo and
            // the mod swaps a local tile's model to its real item, exactly as
            // the shelf rows do.
            var slotItemIds = config.Slots.Select(slot => slot.ItemId).ToArray();
            if (slotItemIds.Length > 0)
            {
                CopyAoEntries(fileRepository, slotItemIds, ItemDefinitionPathAo, [ItemDefinitionPathMain], "_Datas", "_ItemId");
                CopyAoEntries(fileRepository, slotItemIds, ItemMessagePathAo, [ItemMessagePathMain], "_Settings", "_ItemId");
                CopyAoEntries(fileRepository, slotItemIds, KeyTreasureResourcePathAo, [KeyTreasureResourcePathMain], "_Settings", "_ItemId");
                CopyAoEntries(fileRepository, slotItemIds, ShopItemModelPathAo, [ShopItemModelPath1st, ShopItemModelPath2nd], "_Datas", "_ItemId");
                RepointStandinShopModels(fileRepository, slotItemIds, logger);
                MintShopModelsForLocalItems(fileRepository, config.Checks.Select(check => check.ItemId), logger);
            }

            settings.Clear();

            var rewardId = TradeCheckSlotFirstRewardId;
            foreach (var slot in config.Slots)
            {
                settings.Add(new chainsaw.InGameShopRewardSingleSetting
                {
                    _Enable = true,
                    _RewardId = rewardId++,
                    _RewardItemId = slot.ItemId,
                    _ItemCount = 1,
                    _SpinelCount = slot.PriceSpinel,
                    // One-shot. The mod un-claims a slot with
                    // setRewardProgress(id, 0) to rotate the next check onto
                    // it - proven live, 4.6.5 round 4 - so "unlimited" would
                    // hand out an infinite supply of one check instead.
                    _RecieveType = 0,
                    _Progress = 0,
                    _DisplaySetting = AlwaysVisible(),
                });
            }
            if (config.Slots.Count > 0)
            {
                logger.LogLine(
                    $"Minted {config.Slots.Count} trade check slot(s) at reward ids " +
                    $"{TradeCheckSlotFirstRewardId}-{rewardId - 1} for {config.Checks.Count} check(s)");
            }

            foreach (var gem in config.Gems)
            {
                settings.Add(new chainsaw.InGameShopRewardSingleSetting
                {
                    _Enable = true,
                    _RewardId = rewardId++,
                    _RewardItemId = gem.ItemId,
                    _ItemCount = 1,
                    _SpinelCount = gem.Spinel,
                    // Also one-shot, restocked the same way a check slot
                    // rotates: the mod resets progress at chapter waypoints.
                    // This replaced the old plan of nine to eighteen windowed
                    // one-shot rows (4.6.5).
                    _RecieveType = 0,
                    _Progress = 0,
                    _DisplaySetting = AlwaysVisible(),
                });
                logger.LogLine(
                    $"Trade exchange: {gem.Name} (item {gem.ItemId}) at {gem.Spinel} spinel, " +
                    $"reward id {rewardId - 1}");
            }

            var velvetBlueRewardId = rewardId++;
            settings.Add(new chainsaw.InGameShopRewardSingleSetting
            {
                _Enable = true,
                _RewardId = velvetBlueRewardId,
                _RewardItemId = VelvetBlueItemId,
                _ItemCount = 1,
                _SpinelCount = config.VelvetBlueSpinel,
                // Spinel's floor price, and the one slot that never needs
                // restocking. Always-visible is a DELIBERATE departure from
                // vanilla, which windows this row to chapters 12-16: section
                // 4.5 wants the floor available from the start, since it is
                // what gives spinel a value at all.
                _RecieveType = 1,
                _Progress = 0,
                _DisplaySetting = AlwaysVisible(),
            });
            logger.LogLine(
                $"Trade exchange: Velvet Blue (item {VelvetBlueItemId}) at " +
                $"{config.VelvetBlueSpinel} spinel, unlimited, reward id {velvetBlueRewardId}");

            // Vanilla's Gold Token row, preserved verbatim. Costs nothing
            // structurally: it uses a real engine id, so unlike a check slot it
            // never touches the 20 safe stand-ins, and the check window stays
            // exactly as wide (MERCHANT_TRADE_DESIGN.md 4.6.11).
            var goldTokenRewardId = rewardId++;
            settings.Add(new chainsaw.InGameShopRewardSingleSetting
            {
                _Enable = true,
                _RewardId = goldTokenRewardId,
                _RewardItemId = GoldTokenItemId,
                _ItemCount = 1,
                _SpinelCount = GoldTokenSpinel,
                _RecieveType = 1,
                _Progress = 0,
                _DisplaySetting = new chainsaw.InGameShopRewardDisplaySetting
                {
                    _Mode = 1,
                    _StartTiming = GoldTokenStartChapter,
                    _EndTiming = GoldTokenEndChapter,
                },
            });
            logger.LogLine(
                $"Trade exchange: Gold Token (item {GoldTokenItemId}) at {GoldTokenSpinel} spinel, " +
                $"unlimited, chapters {GoldTokenStartChapter}-{GoldTokenEndChapter} (vanilla), " +
                $"reward id {goldTokenRewardId}");

            BakeTradeText(fileRepository, config, logger);
        }

        private static chainsaw.InGameShopRewardDisplaySetting AlwaysVisible()
        {
            // Mode 0 with no end timing is the vanilla "always" window (the
            // Fighting Knife and Velvet Blue rows both use it). Chapter gating
            // is the MOD's job here, not the pak's: a check's release chapter
            // comes from server truth on every shop open, the same way the buy
            // tab derives its shelf.
            return new chainsaw.InGameShopRewardDisplaySetting
            {
                _Mode = 0,
                _StartTiming = 0,
                _EndTiming = -1,
            };
        }

        /// <summary>
        /// Baseline text for every trade slot, plus each CHECK's text baked at
        /// the GUIDs the launcher assigned.
        ///
        /// Same split as the buy tab: the slot text is what the tab reads on
        /// the first frame and if the mod is absent, and the per-check text is
        /// what the mod points a slot at once it knows which check that slot is
        /// showing. Strings are free, so every check gets its text up front
        /// rather than the runtime inventing any.
        /// </summary>
        private static void BakeTradeText(
            FileRepository fileRepository,
            ApTradeShopConfiguration config,
            RandomizerLogger logger)
        {
            if (config.Slots.Count == 0 && config.Checks.Count == 0)
                return;

            var itemMessage = fileRepository.DeserializeUserFile<chainsaw.ItemMessageIdSettingUserdata>(ItemMessagePathMain);
            var nameBuilder = fileRepository.GetMsgFile(ItemNameMsgPath).ToBuilder();
            var captionBuilder = fileRepository.GetMsgFile(ItemCaptionMsgPath).ToBuilder();

            // The EMPTY-slot text, baked ONCE and shared by every slot. At the
            // launcher's GUIDs when the manifest carries them (2026-09-02), so
            // the mod can point an emptied slot back at this text instead of
            // leaving it wearing the name of the check it just sold. An older
            // manifest gets fresh GUIDs and the pre-fix look.
            Guid emptyNameMsgId;
            if (config.EmptySlotNameMsgGuid != Guid.Empty)
            {
                nameBuilder.Create(config.EmptySlotNameMsgGuid, "trade-slot-empty", EmptyTradeSlotName);
                emptyNameMsgId = config.EmptySlotNameMsgGuid;
            }
            else
            {
                emptyNameMsgId = nameBuilder.Create(EmptyTradeSlotName).Guid;
            }
            Guid emptyCaptionMsgId;
            if (config.EmptySlotCaptionMsgGuid != Guid.Empty)
            {
                captionBuilder.Create(config.EmptySlotCaptionMsgGuid, "trade-slot-empty:caption", EmptyTradeSlotCaption);
                emptyCaptionMsgId = config.EmptySlotCaptionMsgGuid;
            }
            else
            {
                emptyCaptionMsgId = captionBuilder.Create(EmptyTradeSlotCaption).Guid;
            }

            foreach (var slot in config.Slots)
            {
                var setting = itemMessage._Settings.FirstOrDefault(x => x._ItemId == slot.ItemId)
                    ?? throw new RandomizerUserException(
                        $"Trade slot {slot.ItemId} has no item message setting to repoint.");
                setting._NameMsgId = emptyNameMsgId;
                setting._CaptionMsgId = emptyCaptionMsgId;
            }

            foreach (var check in config.Checks)
            {
                // Every trade check wears the [AP] tag, matching the buy tab's
                // 2026-08-28 rule. A check carrying an engine item id is one of
                // the player's OWN items and the mod dresses the slot as the
                // real thing, but the tag stays: on this tab the price is
                // spinel either way, so "it looks like a normal trade" would be
                // the misleading reading.
                //
                // The display name arrives already shaped by the launcher's
                // one naming rule for both tabs (2026-09-02, parity): your own
                // item plain, someone else's as "<player>'s <item>". Nothing
                // is appended here, so the two tabs cannot drift.
                var display = string.IsNullOrWhiteSpace(check.DisplayName) ? "Archipelago Check" : check.DisplayName;
                nameBuilder.Create(check.NameMsgGuid, check.Identity, $"[AP] {display}");
                captionBuilder.Create(
                    check.CaptionMsgGuid,
                    check.Identity + ":caption",
                    TradeCheckCaption);
            }

            fileRepository.SerializeUserFile(ItemMessagePathMain, itemMessage);
            fileRepository.SetMsgFile(ItemNameMsgPath, nameBuilder.Build());
            fileRepository.SetMsgFile(ItemCaptionMsgPath, captionBuilder.Build());
            logger.LogLine(
                $"Baked text for {config.Slots.Count} trade slot(s) and {config.Checks.Count} check(s); " +
                (config.EmptySlotNameMsgGuid != Guid.Empty
                    ? $"empty-slot text at {config.EmptySlotNameMsgGuid}"
                    : "empty-slot text at fresh GUIDs (manifest carried none)"));
        }

        private static void StripExcludedItems(
            ChainsawMerchantShop shop,
            ApMerchantShopConfiguration config,
            RandomizerLogger logger)
        {
            if (config.ExcludedItemIds.Count == 0)
                return;

            foreach (var shopItem in shop.Items._Datas)
            {
                if (!config.ExcludedItemIds.Contains(shopItem._ItemId))
                    continue;

                var purchasable = shopItem._PriceSettings
                    .Any(x => x._Price._PurchasePrice > 0);
                if (!purchasable)
                    continue;
                // Belt: the obtained-once gate hides ordinary pool weapons.
                shopItem._UnlockSetting._UnlockCondition = 4;
                shopItem._UnlockSetting._UnlockFlag = Guid.Empty;
                shopItem._UnlockSetting._SpCondition = 1;
                shopItem._SaleSetting._Settings.Clear();
                logger.LogLine($"Pool item {shopItem._ItemId} parked behind the obtained-once gate");
            }

            // Braces: the gate above governs ordinary weapons only. The bonus
            // DLC guns (Handcannon, Chicago Sweeper) are entitlement-driven, so
            // the unlock flag never applied to them and they stayed on the
            // shelf at 50,000 on a BRAND NEW save while Killer7, an ordinary
            // pool gun, hid correctly (live 2026-08-16). Stock is not the gate
            // either: both were sitting there reading zero. Taking the id out
            // of the purchase category is the only answer that does not depend
            // on which DLC the player's account owns. The Items row stays, so
            // selling the gun still works if the multiworld hands it over.
            foreach (var categorySetting in shop.Categories._Settings)
            {
                var removed = categorySetting._Datas.RemoveAll(
                    x => config.ExcludedItemIds.Contains(x._ItemId));
                if (removed > 0)
                {
                    logger.LogLine(
                        $"Removed {removed} pool item(s) from buy category {categorySetting._Category}");
                }
            }

            // The category strip clears the real tabs but NOT the ALL listing,
            // which is built from shop.Items rather than by unioning the
            // categories (confirmed live 2026-08-17: the Handcannon vanished
            // from every weapon tab and stayed purchasable at 50,000 under
            // ALL). The Items row has to stay so selling still works, so make
            // it unbuyable instead: -1 is the same "not for sale" price the AP
            // placeholder already ships with.
            var unpriced = 0;
            foreach (var row in shop.Items._Datas)
            {
                if (!config.ExcludedItemIds.Contains(row._ItemId))
                    continue;
                foreach (var priceSetting in row._PriceSettings)
                {
                    if (priceSetting._Price is { } price && price._PurchasePrice >= 0)
                    {
                        price._PurchasePrice = -1;
                        unpriced++;
                    }
                }
            }
            if (unpriced > 0)
            {
                logger.LogLine($"Priced {unpriced} pool row(s) at -1 so the ALL tab cannot sell them");
            }

            foreach (var stockAddition in shop.StockAdditions._Settings)
            {
                foreach (var setting in stockAddition._Settings)
                {
                    var removed = setting._Datas.RemoveAll(x => config.ExcludedItemIds.Contains(x._AddItemId));
                    if (removed > 0)
                    {
                        logger.LogLine($"Removed {removed} pool restock addition(s) at waypoint {stockAddition._FlagType}");
                    }
                }
            }

            var removedRewards = shop.Rewards._Settings.RemoveAll(
                x => config.ExcludedItemIds.Contains(x._RewardItemId));
            if (removedRewards > 0)
            {
                logger.LogLine($"Removed {removedRewards} spinel reward(s) offering pool items");
            }
        }

        // [Bonus Weapons] Close the Extra Content ENTITLEMENT route for
        // scattered bonus guns. The shop-side gates above hide the rows, but
        // the conversion table is what turns a profile unlock into ExShop
        // availability at all (Handcannon and Chicago Sweeper stood
        // purchasable at 50,000 through three shop-side fixes before this
        // was root-caused, 2026-08-17; layout finally read 2026-08-28).
        // Since 2026-09-05 the three Extra Content weapons (Chicago Sweeper,
        // Handcannon, Primal Knife) leave the shop in EVERY AP room, scattered
        // or not: the in-game mod vetoes the game's grant of them into
        // Storage everywhere (Cam: "in any AP room the trio should never land
        // in Storage"), so a 50,000 purchase here would hand over nothing.
        // Any other pooled gun's conversion goes with them as before.
        private static readonly int[] ExtraContentWeaponItemIds = { 275157056, 275638656, 276445056 };

        // A price or stock setting applies to ONE CampaignManager.Difficulty,
        // so anything written for a single bucket is missing wherever the
        // player actually is.
        private static readonly int[] AllDifficulties = [10, 20, 30, 40];

        /// <summary>
        /// Every row the shop holds for an item. There can be more than one -
        /// the catalog carries a Data per difficulty for some items - and the
        /// game reads whichever matches the difficulty being played. Taking
        /// only the first left the others untouched, which is why a shelf
        /// written for Assisted still came out Standard at runtime (live
        /// 2026-09-06: the manifest said 10, the patched rows still read 20).
        /// </summary>
        private static List<chainsaw.InGameShopItemSettingUserdata.Data> RowsFor(
            ChainsawMerchantShop shop, int itemId) =>
            shop.Items._Datas.Where(x => x._ItemId == itemId).ToList();

        private static void StripExtraContentConversions(
            FileRepository fileRepository,
            ApMerchantShopConfiguration config,
            RandomizerLogger logger)
        {
            fileRepository.ModifyUserFile<chainsaw.ExShopIDConvertUserData>(
                "natives/stm/_chainsaw/appsystem/ui/userdata/exshopidconvertuserdata.user.2",
                root =>
                {
                    var removedConversions = root._ItemIds.RemoveAll(
                        x => config.ExcludedItemIds.Contains(x.ItemId)
                            || ExtraContentWeaponItemIds.Contains(x.ItemId));
                    if (removedConversions > 0)
                    {
                        logger.LogLine($"Removed {removedConversions} Extra Content weapon conversion(s): the bonus trio never sells in an AP room, pooled guns go with them");
                    }
                    return root;
                });
        }

        /// <summary>
        /// Mint the SHELF: one working item per row id, from the placeholder
        /// recipe. Rows are generic now - a row does not belong to a check, it
        /// displays whichever check the mod puts on it - so the baked text is
        /// only the baseline the shelf shows before the mod registers its
        /// runtime overwrite. BakeCheckText writes the real per-check text.
        /// </summary>
        // 1 in 4096, the shiny rate, per ROW. A seed almost never has one, but
        // across everyone playing somebody eventually opens the buy tab and
        // finds it. Community joke, honoured at Cam's request 2026-08-17: the
        // Archipelago logo model is a string of coloured beads, and somebody
        // said the quiet part out loud.
        private const int BeadsOneIn = 4096;
        private static readonly string BeadsCaption =
            "Looks like anal beads of some sort." + "\r\n"
            + "Might be worth something to someone." + "\r\n"
            + "-Solidus Snake 08/17/2026";

        private Dictionary<int, Guid> MintRows(
            FileRepository fileRepository,
            ApMerchantShopConfiguration config,
            Rng rng,
            RandomizerLogger logger)
        {
            var result = new Dictionary<int, Guid>();
            if (config.Rows.Count == 0)
                return result;

            var slotItemIds = config.Rows.Select(x => x.ItemId).ToArray();

            // The placeholder recipe, once per slot id: definition, message
            // setting, treasure GUI resource, shop model settings. Add-if-
            // absent like ApPlaceholderItemPatch - an id that already has a
            // main-campaign entry keeps it (messages are repointed below
            // either way).
            CopyAoEntries(fileRepository, slotItemIds, ItemDefinitionPathAo, [ItemDefinitionPathMain], "_Datas", "_ItemId");
            CopyAoEntries(fileRepository, slotItemIds, ItemMessagePathAo, [ItemMessagePathMain], "_Settings", "_ItemId");
            CopyAoEntries(fileRepository, slotItemIds, KeyTreasureResourcePathAo, [KeyTreasureResourcePathMain], "_Settings", "_ItemId");
            CopyAoEntries(fileRepository, slotItemIds, ShopItemModelPathAo, [ShopItemModelPath1st, ShopItemModelPath2nd], "_Datas", "_ItemId");
            RepointStandinShopModels(fileRepository, slotItemIds, logger);
            MintShopModelsForLocalItems(fileRepository, config.Slots.Where(slot => !slot.Remote).Select(slot => slot.ItemId), logger);

            // Baseline text per row. The mod overwrites both at runtime the
            // moment it knows which check the row is showing, so this is what
            // the shelf reads for the first frame and if the mod is absent.
            var itemMessage = fileRepository.DeserializeUserFile<chainsaw.ItemMessageIdSettingUserdata>(ItemMessagePathMain);
            var nameBuilder = fileRepository.GetMsgFile(ItemNameMsgPath).ToBuilder();
            var captionBuilder = fileRepository.GetMsgFile(ItemCaptionMsgPath).ToBuilder();
            foreach (var row in config.Rows)
            {
                var setting = itemMessage._Settings.FirstOrDefault(x => x._ItemId == row.ItemId)
                    ?? throw new RandomizerUserException(
                        $"Shop row {row.ItemId} has no item message setting to repoint.");

                var nameMsgId = nameBuilder.Create("[AP] Archipelago Check").Guid;
                var rolledBeads = rng.Next(0, BeadsOneIn) == 0;
                if (rolledBeads)
                {
                    logger.LogLine($"Row {row.ItemId} rolled the 1-in-{BeadsOneIn} caption");
                }
                var captionMsgId = captionBuilder
                    // The shop row's OWN caption is the only one that reaches
                    // the buy panel - the per-check text baked below rides the
                    // item-message channel, which this panel does not read. So
                    // this one string is what every check row says. It echoes
                    // the refund toast's "fellow stranger" wording so the
                    // merchant sounds like one character across surfaces.
                    .Create(rolledBeads
                        ? BeadsCaption
                        : "Not from this village, nor this world.\r\nThe Merchant is holding it for a stranger.")
                    .Guid;
                setting._NameMsgId = nameMsgId;
                setting._CaptionMsgId = captionMsgId;
                result[row.ItemId] = captionMsgId;
            }
            fileRepository.SerializeUserFile(ItemMessagePathMain, itemMessage);
            fileRepository.SetMsgFile(ItemNameMsgPath, nameBuilder.Build());
            fileRepository.SetMsgFile(ItemCaptionMsgPath, captionBuilder.Build());

            logger.LogLine($"Minted {config.Rows.Count} shelf row(s) from the placeholder recipe");
            return result;
        }

        /// <summary>
        /// Bake every CHECK's name and caption into the message files, at the
        /// GUIDs the launcher assigned. Nothing points at these entries in the
        /// pak; the mod points a row at them at runtime when that row starts
        /// showing that check. Strings are free, so every check gets its text
        /// up front rather than the runtime inventing any.
        ///
        /// A check that carries an engine item id is one of the player's OWN
        /// RE4R items, and the mod dresses that row as the real item - its own
        /// name, caption, icon and model. So it gets no [AP] tag here: the
        /// baked text is its fallback, and the fallback should already read
        /// the way the row is going to look.
        /// </summary>
        private static void BakeCheckText(
            FileRepository fileRepository,
            ApMerchantShopConfiguration config,
            RandomizerLogger logger)
        {
            if (config.Slots.Count == 0)
                return;

            var nameBuilder = fileRepository.GetMsgFile(ItemNameMsgPath).ToBuilder();
            var captionBuilder = fileRepository.GetMsgFile(ItemCaptionMsgPath).ToBuilder();
            var tagged = 0;
            foreach (var slot in config.Slots)
            {
                // EVERY check row wears the [AP] prefix (Cam, 2026-08-28,
                // reversing the 2026-08-16 rule that a row wearing a real
                // item needs no marking). Rotation changed what a row IS: a
                // check row is one-shot, sends a location when bought, and
                // re-labels into a DIFFERENT check after purchase - nothing
                // the shop's own stock does - so a row that reads exactly
                // like native stock lies about all three. The prefix is the
                // same [AP] vocabulary the world markers use; scanning the
                // shelf for it counts your checks. A LOCAL row keeps its
                // real item's icon, model, and caption behind the tag: the
                // identity stays native, only the promise is marked.
                var wearsRealItem = !slot.Remote && slot.ItemId > 0;
                var name = $"[AP] {slot.DisplayName}";
                if (wearsRealItem)
                    tagged++;

                var caption = slot.Remote
                    ? $"{slot.PlayerName}'s item, found in your world.\r\nBuying it sends it to them and refunds\r\nyou in spinel."
                    : "Your own item, held by the Merchant.\r\nBuying it delivers it to you.";

                nameBuilder.Create(slot.NameMsgGuid, slot.Identity, name);
                captionBuilder.Create(slot.CaptionMsgGuid, slot.Identity + ":caption", caption);
            }
            fileRepository.SetMsgFile(ItemNameMsgPath, nameBuilder.Build());
            fileRepository.SetMsgFile(ItemCaptionMsgPath, captionBuilder.Build());

            logger.LogLine(
                $"Baked text for {config.Slots.Count} check(s), all wearing the [AP] tag; "
                + $"{tagged} keep their real item's name behind it");
        }

        // The cloned setting entries inherit the placeholder's Separate Ways
        // prefab: its transform frames the original accessory, and an
        // _anotherorder prefab streams unreliably in Leon's campaign, so the
        // AP model floated over the tab bar and needed a hover-away to appear
        // at all (live 2026-08-16). Mint one main-campaign prefab instead -
        // the fuel canister's donor frame with its mesh swapped to the AP
        // logo - and point every stand-in row at it.
        private static void RepointStandinShopModels(
            FileRepository fileRepository,
            IReadOnlyList<int> slotItemIds,
            RandomizerLogger logger)
        {
            // One prefab per stand-in, minted if absent. Both tabs call this
            // (the shelf first, the trade window after it, or the trade window
            // alone when the buy tab is off); ids never overlap between them,
            // and a repeated call for the same id is a no-op.
            var donor = fileRepository.GetFile(ShopModelDonorPrefabPath)
                ?? throw new RandomizerUserException(
                    $"AP merchant shop: donor shop prefab missing: '{ShopModelDonorPrefabPath}'.");
            var minted = 0;
            foreach (var itemId in slotItemIds)
            {
                if (MintShopPrefab(fileRepository, donor, ApCheckShopModelPrefabPath(itemId),
                        ApCheckShopModelObjectName(itemId), ApLogoMeshPath, ApLogoMaterialPath))
                    minted++;
            }

            var slotIdSet = slotItemIds.ToHashSet();
            foreach (var path in new[] { ShopItemModelPath1st, ShopItemModelPath2nd })
            {
                fileRepository.ModifyUserFile(path, root =>
                {
                    var items = root.Get<RszArrayNode>("_Datas");
                    for (var i = 0; i < items.Length; i++)
                    {
                        var node = items[i];
                        var itemId = node.Get<int>("_ItemId");
                        if (!slotIdSet.Contains(itemId))
                            continue;
                        items = items.SetItem(i, node.Set("_Prefab.Path", ApCheckShopModelPrefabRef(itemId)));
                    }
                    return root.Set("_Datas", items);
                });
            }

            logger.LogLine(
                $"Shop model: {slotItemIds.Count} stand-in row(s) point at their own minted AP prefab " +
                $"({minted} minted this pass)");
        }

        // The donor's frame (root object + DispModel child) with the mesh and
        // material swapped. False when the prefab already exists: both tabs
        // mint, and a repeated id is a no-op.
        private static bool MintShopPrefab(
            FileRepository fileRepository,
            byte[] donor,
            string prefabPath,
            string objectName,
            string meshPath,
            string materialPath)
        {
            if (fileRepository.GetFile(prefabPath) != null)
                return false;
            fileRepository.SetFile(prefabPath, donor);

            fileRepository.ModifyPfbFile(prefabPath, scene =>
            {
                var gameObjectTarget = scene.Children.OfType<RszGameObject>().FirstOrDefault()!;
                gameObjectTarget = gameObjectTarget.WithName(objectName);
                scene = scene.UpdateGameObject(gameObjectTarget);
                return scene;
            });

            fileRepository.ModifyPfbFile(prefabPath, scene =>
            {
                var gameObjectP1 = scene.Children.OfType<RszGameObject>().FirstOrDefault()!;
                var gameObjectTarget = gameObjectP1.Children.OfType<RszGameObject>().FirstOrDefault()!;
                var component = gameObjectTarget.FindComponent("via.render.Mesh")!;
                component = component
                    .Set("Mesh", new RszResourceNode(meshPath))
                    .Set("Material", new RszResourceNode(materialPath));
                gameObjectTarget = gameObjectTarget.AddOrUpdateComponent(component);
                gameObjectP1 = gameObjectP1.AddOrUpdateChild(gameObjectTarget);
                scene = scene.UpdateGameObject(gameObjectP1);
                return scene;
            });
            return true;
        }

        // A model entry for every local check item that lacks one. See the
        // note at KeyTreasurePrefabDir.
        private static void MintShopModelsForLocalItems(
            FileRepository fileRepository,
            IEnumerable<int> localItemIds,
            RandomizerLogger logger)
        {
            var wanted = localItemIds.Where(id => id > 0).Distinct().OrderBy(id => id).ToList();
            if (wanted.Count == 0)
                return;

            var modelled = new HashSet<int>();
            foreach (var path in new[] { ShopItemModelPath1st, ShopItemModelPath2nd })
            {
                var root = fileRepository.GetUserFile(path).GetObjects(fileRepository.TypeRepository)[0];
                foreach (var node in root.Get<RszArrayNode>("_Datas").OfType<RszObjectNode>())
                    modelled.Add(node.Get<int>("_ItemId"));
            }
            var missing = wanted.Where(id => !modelled.Contains(id)).ToList();
            if (missing.Count == 0)
                return;

            var donor = fileRepository.GetFile(ShopModelDonorPrefabPath)
                ?? throw new RandomizerUserException(
                    $"AP merchant shop: donor shop prefab missing: '{ShopModelDonorPrefabPath}'.");
            var minted = new List<int>();
            var skipped = new List<string>();
            foreach (var itemId in missing)
            {
                var keyTreasurePath = $"{KeyTreasurePrefabDir}keytreasure_itemmodel_{MeshNameOf(itemId)}.pfb.17";
                if (fileRepository.GetFile(keyTreasurePath) == null)
                {
                    skipped.Add($"{itemId} (no valuables-tab prefab)");
                    continue;
                }
                var scene = fileRepository.GetPfbFile(keyTreasurePath).ToBuilder(fileRepository.TypeRepository).Scene;
                RszObjectNode? meshComponent = null;
                foreach (var gameObject in scene.Children.OfType<RszGameObject>())
                {
                    meshComponent = FindDispModelMesh(gameObject);
                    if (meshComponent != null)
                        break;
                }
                var meshPath = meshComponent?.Get<RszResourceNode>("Mesh").Value;
                var materialPath = meshComponent?.Get<RszResourceNode>("Material").Value;
                if (string.IsNullOrEmpty(meshPath) || string.IsNullOrEmpty(materialPath))
                {
                    skipped.Add($"{itemId} (valuables-tab prefab carries no DispModel mesh)");
                    continue;
                }
                MintShopPrefab(fileRepository, donor, ApItemShopModelPrefabPath(itemId),
                    ApItemShopModelObjectName(itemId), meshPath, materialPath);
                minted.Add(itemId);
            }

            if (minted.Count > 0)
            {
                foreach (var path in new[] { ShopItemModelPath1st, ShopItemModelPath2nd })
                {
                    fileRepository.ModifyUserFile(path, root =>
                    {
                        var items = root.Get<RszArrayNode>("_Datas");
                        var template = items.OfType<RszObjectNode>().First();
                        var existing = items.OfType<RszObjectNode>().Select(x => x.Get<int>("_ItemId")).ToHashSet();
                        foreach (var itemId in minted)
                        {
                            if (existing.Contains(itemId))
                                continue;
                            items = items.Add(template
                                .Set("_ItemId", itemId)
                                .Set("_Prefab.Path", ApItemShopModelPrefabRef(itemId)));
                        }
                        return root.Set("_Datas", items);
                    });
                }
                fileRepository.ModifyUserFile(ShopItemModelParamPathMain, root =>
                {
                    var items = root.Get<RszArrayNode>("_ItemDatas");
                    var template = items.OfType<RszObjectNode>()
                        .FirstOrDefault(x => x.Get<int>("_ItemID") == ShopModelParamTemplateItemId)
                        ?? throw new RandomizerUserException(
                            $"AP merchant shop: framing template item {ShopModelParamTemplateItemId} not found in '{ShopItemModelParamPathMain}'.");
                    var existing = items.OfType<RszObjectNode>().Select(x => x.Get<int>("_ItemID")).ToHashSet();
                    foreach (var itemId in minted)
                    {
                        if (existing.Contains(itemId))
                            continue;
                        items = items.Add(template.Set("_ItemID", itemId));
                    }
                    return root.Set("_ItemDatas", items);
                });
            }

            var line = $"Shop model: {minted.Count} local check item(s) had no model entry and got one minted from their valuables-tab mesh";
            if (minted.Count > 0)
                line += $" ({string.Join(", ", minted)})";
            if (skipped.Count > 0)
                line += $"; {skipped.Count} left to the AP logo: {string.Join(", ", skipped)}";
            logger.LogLine(line);
        }

        private static RszObjectNode? FindDispModelMesh(RszGameObject gameObject)
        {
            if (gameObject.Name == "DispModel")
            {
                var mesh = gameObject.FindComponent("via.render.Mesh");
                if (mesh != null)
                    return mesh;
            }
            foreach (var child in gameObject.Children.OfType<RszGameObject>())
            {
                var found = FindDispModelMesh(child);
                if (found != null)
                    return found;
            }
            return null;
        }

        private static void CopyAoEntries(
            FileRepository fileRepository,
            IReadOnlyList<int> slotItemIds,
            string sourcePath,
            string[] targetPaths,
            string arrayField,
            string idField)
        {
            var sourceUserFile = fileRepository.GetUserFile(sourcePath);
            var sourceRoot = sourceUserFile.GetObjects(fileRepository.TypeRepository)[0];
            var sourceItems = sourceRoot.Get<RszArrayNode>(arrayField);
            var sourceNode = sourceItems
                .OfType<RszObjectNode>()
                .FirstOrDefault(x => x.Get<int>(idField) == PlaceholderItemId);
            if (sourceNode == null)
                throw new RandomizerUserException(
                    $"AP merchant shop: placeholder entry {PlaceholderItemId} not found in '{sourcePath}'.");

            foreach (var path in targetPaths)
            {
                fileRepository.ModifyUserFile(path, root =>
                {
                    var items = root.Get<RszArrayNode>(arrayField);
                    var existingIds = items
                        .OfType<RszObjectNode>()
                        .Select(x => x.Get<int>(idField))
                        .ToHashSet();
                    foreach (var itemId in slotItemIds)
                    {
                        if (existingIds.Contains(itemId))
                            continue;
                        items = items.Add(sourceNode.Set(idField, itemId));
                    }
                    return root.Set(arrayField, items);
                });
            }
        }

        private static void AddCheckRows(
            ChainsawMerchantShop shop,
            ApMerchantShopConfiguration config,
            Dictionary<int, Guid> captionMsgIds,
            RandomizerLogger logger)
        {
            if (config.Rows.Count == 0)
                return;

            const int CheckRowCategory = 3;
            var category = shop.Categories._Settings.FirstOrDefault(x => x._Category == CheckRowCategory);
            var nextPriority = category == null || category._Datas.Count == 0
                ? 4000
                : category._Datas.Max(x => x._SortPriority) + 10;

            foreach (var shelfRow in config.Rows)
            {
                var price = shelfRow.Price;

                var existingRows = RowsFor(shop, shelfRow.ItemId);
                var row = existingRows.FirstOrDefault();
                if (row == null)
                {
                    row = new chainsaw.InGameShopItemSettingUserdata.Data()
                    {
                        _ItemId = shelfRow.ItemId,
                    };
                    shop.Items._Datas.Add(row);
                }

                // Priced on every difficulty. A price setting applies to ONE
                // of them, the same way the stock additions do, so writing a
                // single bucket leaves the row unpriced wherever the player
                // actually is.
                row._PriceSettings = AllDifficulties
                    .Select(difficulty => new chainsaw.gui.shop.ItemPriceSetting()
                    {
                        _Difficulty = difficulty,
                        _Price = new chainsaw.gui.shop.ItemPrice()
                        {
                            _PurchasePrice = price,
                            _SellingPrice = 0,
                        }
                    })
                    .ToList();

                // Every row unlocks at the first chapter and never expires,
                // following MerchantShopModifier's proven "no condition at
                // all" shape. Rows no longer carry a chapter of their own:
                // WHEN a check becomes buyable is decided by the mod, which
                // only shelves a row once it has a released check to show.
                // Putting a chapter gate here as well would double-gate it.
                row._UnlockSetting._UnlockCondition = 0;
                row._UnlockSetting._SpCondition = 0;
                row._UnlockSetting._UnlockTiming = 0;
                row._UnlockSetting._UnlockFlag = Guid.Empty;

                // DefaultStock stays 0 like every vanilla stocked item: the
                // per-save stock pool is filled by the waypoint addition
                // table (AddStockAdditions below), never by this field. With
                // no addition the row never reaches the shelf at all - the
                // live 2026-08-14 empty-shelf test.
                // Stock rules go on EVERY row the shop holds for this item,
                // each keeping its own difficulty, because the game reads the
                // one matching the difficulty being played. A row we minted
                // ourselves has none, so it takes the room's.
                foreach (var stockRow in RowsFor(shop, shelfRow.ItemId))
                {
                    if (!existingRows.Contains(stockRow))
                    {
                        stockRow._StockSetting._Difficulty = config.Difficulty;
                    }
                    stockRow._StockSetting._EnableStockSetting = true;
                    stockRow._StockSetting._EnableSelectCount = false;
                    stockRow._StockSetting._MaxStock = 1;
                }
                row._StockSetting._DefaultStock = 0;

                row._SaleSetting._Settings.Clear();

                if (captionMsgIds.TryGetValue(shelfRow.ItemId, out var captionMsgId))
                    row._CaptionSetting._CaptionMsgId = captionMsgId;

                if (category != null && !category._Datas.Any(x => x._ItemId == shelfRow.ItemId))
                {
                    category._Datas.Add(new chainsaw.InGameShopPurchaseCategorySingleSetting.Data()
                    {
                        _ItemId = shelfRow.ItemId,
                        _SortPriority = nextPriority,
                    });
                    nextPriority += 10;
                }

                logger.LogLine(
                    $"Row {shelfRow.ItemId}: {shelfRow.Classification} at {price:n0} pesetas");
            }

            var byTier = string.Join(", ", config.Rows
                .GroupBy(x => x.Classification, StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
                .Select(x => $"{x.Count()} {x.Key}"));
            logger.LogLine(
                $"Shelf is {config.Rows.Count} row(s) ({byTier}) carrying {config.Slots.Count} check(s)");
        }

        /// <summary>
        /// Put a baseline consumable supply back on the shelf.
        ///
        /// The AP rows took the buy tab away from healing and crafting. Most
        /// of that supply moved into the multiworld, but the pool delivers on
        /// the multiworld's clock rather than the player's, so the shelf keeps
        /// a small reliable stock as a safety net.
        ///
        /// ENSURE semantics throughout, never overwrite: a staple the shop
        /// already sells keeps its vanilla price and only has its stock topped
        /// up, and MaxStock is only ever raised. That is what makes this pass
        /// safe without first knowing exactly what the base shop carries, and
        /// idempotent if it ever runs twice over the same data.
        /// </summary>
        private static void RestockStaples(
            ChainsawMerchantShop shop,
            ApMerchantShopConfiguration config,
            RandomizerLogger logger)
        {
            if (config.Staples.Count == 0)
                return;

            // Every chapter waypoint restocks, so a run-long supply is
            // PerChapter x this. Vanilla's waypoint flags run 0..15.
            const int restockWaypoints = 16;
            const int ConsumableCategory = 3;
            var category = shop.Categories._Settings.FirstOrDefault(x => x._Category == ConsumableCategory);
            var nextPriority = category == null || category._Datas.Count == 0
                ? 1000
                : category._Datas.Max(x => x._SortPriority) + 10;

            var minted = 0;
            var kept = 0;
            var priced = 0;
            var rowsSeen = 0;
            foreach (var staple in config.Staples)
            {
                var existingStapleRows = RowsFor(shop, staple.ItemId);
                var row = existingStapleRows.FirstOrDefault();
                if (row == null)
                {
                    row = new chainsaw.InGameShopItemSettingUserdata.Data()
                    {
                        _ItemId = staple.ItemId,
                    };
                    shop.Items._Datas.Add(row);
                    row._PriceSettings = AllDifficulties
                        .Select(difficulty => new chainsaw.gui.shop.ItemPriceSetting()
                        {
                            _Difficulty = difficulty,
                            _Price = new chainsaw.gui.shop.ItemPrice()
                            {
                                _PurchasePrice = staple.Price,
                                _SellingPrice = 0,
                            }
                        })
                        .ToList();
                    row._UnlockSetting._UnlockCondition = 0;
                    row._UnlockSetting._SpCondition = 0;
                    row._UnlockSetting._UnlockTiming = 0;
                    row._UnlockSetting._UnlockFlag = Guid.Empty;
                    row._SaleSetting._Settings.Clear();
                    minted++;
                }
                else
                {
                    // The row exists, but nearly every consumable is SELL-ONLY:
                    // the catalog entry is there so the player can sell herbs,
                    // with _PurchasePrice -1. Stock and categories mean nothing
                    // while a row is not purchasable, which is exactly how the
                    // restock landed in the pak and never reached the shelf -
                    // dumped 2026-08-17, every staple read catalog 1, category
                    // 1, stock 64, and none of them were on the buy tab.
                    var alreadyForSale = row._PriceSettings
                        .Any(x => x._Price._PurchasePrice > 0);
                    if (!alreadyForSale)
                    {
                        if (row._PriceSettings.Count == 0)
                        {
                            row._PriceSettings =
                            [
                                new chainsaw.gui.shop.ItemPriceSetting()
                                {
                                    _Difficulty = config.Difficulty,
                                    _Price = new chainsaw.gui.shop.ItemPrice()
                                    {
                                        _PurchasePrice = staple.Price,
                                        _SellingPrice = 0,
                                    }
                                }
                            ];
                        }
                        else
                        {
                            // Leave _SellingPrice alone - selling herbs is
                            // vanilla behaviour and none of our business.
                            foreach (var priceSetting in row._PriceSettings)
                            {
                                if (priceSetting._Price._PurchasePrice <= 0)
                                {
                                    priceSetting._Price._PurchasePrice = staple.Price;
                                }
                            }
                        }
                        priced++;
                    }
                    // And it has to be unlocked from the start, or the buy tab
                    // never lists it however much stock it has.
                    row._UnlockSetting._UnlockCondition = 0;
                    row._UnlockSetting._SpCondition = 0;
                    row._UnlockSetting._UnlockTiming = 0;
                    row._UnlockSetting._UnlockFlag = Guid.Empty;
                    row._SaleSetting._Settings.Clear();
                    kept++;
                }

                // Stock has to be enabled and the ceiling has to clear a whole
                // run's additions, or the later ones are quietly clamped away.
                var ceiling = staple.PerChapter * restockWaypoints;
                // Same rule as the check rows: every Data for this item gets
                // the stock rule, each keeping the difficulty it already
                // carries, and a row we minted takes the room's.
                var stapleRows = RowsFor(shop, staple.ItemId);
                rowsSeen += stapleRows.Count;
                foreach (var stockRow in stapleRows)
                {
                    if (!existingStapleRows.Contains(stockRow))
                    {
                        stockRow._StockSetting._Difficulty = config.Difficulty;
                    }
                    stockRow._StockSetting._EnableStockSetting = true;
                    stockRow._StockSetting._EnableSelectCount = true;
                    stockRow._StockSetting._MaxStock =
                        Math.Max(stockRow._StockSetting._MaxStock, ceiling);
                }

                if (category != null && !category._Datas.Any(x => x._ItemId == staple.ItemId))
                {
                    category._Datas.Add(new chainsaw.InGameShopPurchaseCategorySingleSetting.Data()
                    {
                        _ItemId = staple.ItemId,
                        _SortPriority = nextPriority,
                    });
                    nextPriority += 10;
                }

                for (var flagType = 0; flagType < restockWaypoints; flagType++)
                {
                    var flagSetting = shop.StockAdditions._Settings
                        .FirstOrDefault(x => x._FlagType == flagType);
                    if (flagSetting == null)
                    {
                        flagSetting = new chainsaw.InGameShopStockAdditionSingleSetting
                        {
                            _FlagType = flagType,
                        };
                        shop.StockAdditions._Settings.Add(flagSetting);
                    }

                    foreach (var difficulty in AllDifficulties)
                    {
                        var setting = flagSetting._Settings.FirstOrDefault(x => x._Difficulty == difficulty);
                        if (setting == null)
                        {
                            setting = new chainsaw.InGameShopStockAdditionSingleSetting.Setting
                            {
                                _Difficulty = difficulty,
                            };
                            flagSetting._Settings.Add(setting);
                        }

                        // Top up rather than add a second entry: an existing
                        // vanilla addition already supplies some of this.
                        var existing = setting._Datas.FirstOrDefault(x => x._AddItemId == staple.ItemId);
                        if (existing == null)
                        {
                            setting._Datas.Add(new chainsaw.InGameShopStockAdditionSingleSetting.Data
                            {
                                _AddItemId = staple.ItemId,
                                _AddCount = staple.PerChapter,
                            });
                        }
                        else
                        {
                            existing._AddCount = Math.Max(existing._AddCount, staple.PerChapter);
                        }
                    }
                }
            }

            logger.LogLine(
                $"Restocked {config.Staples.Count} staple(s) at every chapter: "
                + $"{minted} new row(s), {kept} existing row(s) reused, "
                + $"{priced} of those were sell-only and are now purchasable");
            logger.LogLine(
                "Staples: " + string.Join(", ", config.Staples.Select(x => $"{x.Name} x{x.PerChapter}/chapter"))
                + $"; {rowsSeen} catalog row(s) across them, stock written for difficulty "
                + $"{config.Difficulty} on rows we minted and left as authored on the rest");
        }

        private static void AddStockAdditions(
            ChainsawMerchantShop shop,
            ApMerchantShopConfiguration config,
            RandomizerLogger logger)
        {
            if (config.Rows.Count == 0)
                return;

            // Stock-enabled rows draw their per-save shelf stock from the
            // waypoint addition table, never from DefaultStock: every vanilla
            // stocked item (First Aid Spray, rockets, Resources) starts at 0
            // and is introduced by a +1 at a waypoint. Without an addition a
            // row never reaches the shelf at all, which is exactly the live
            // 2026-08-14 empty-shelf failure.
            //
            // Every row now takes its +1 at waypoint 0 (campaign start),
            // because a row is no longer tied to a chapter. The MOD owns which
            // rows are actually stocked from there: it reduces a row to zero
            // when it has no released check to show and restores it when it
            // does, reconciled from server truth on connect and on shop open.
            // Chapter pacing lives in that reconciler, not in the pak.
            //
            // _FlagType is chainsaw.gui.shop.InGameShopUpdateFlagType: enum 0
            // (cp10_chp1_1_00) fires at campaign start, enum N-1 fires
            // entering display chapter N. The original Max(1, chapter-1)
            // clamp put chapter-1 slots on the CHAPTER 2 flag, so they ran a
            // chapter late (live 2026-08-16, Cam's first sighting of the
            // rows). Chapter-1 slots belong on enum 0, where the
            // Flamethrower's own addition provably fires and shelves.
            //
            // Additions are also written into EVERY difficulty bucket of the
            // flag group (creating the standard four when the group is new):
            // a Setting applies to ONE CampaignManager.Difficulty, so the old
            // first-bucket-only write starved every difficulty but whichever
            // happened to sit first.
            var added = 0;
            foreach (var shelfRow in config.Rows)
            {
                const int flagType = 0;
                var flagSetting = shop.StockAdditions._Settings
                    .FirstOrDefault(x => x._FlagType == flagType);
                if (flagSetting == null)
                {
                    flagSetting = new chainsaw.InGameShopStockAdditionSingleSetting
                    {
                        _FlagType = flagType,
                    };
                    shop.StockAdditions._Settings.Add(flagSetting);
                }

                foreach (var difficulty in AllDifficulties)
                {
                    var setting = flagSetting._Settings.FirstOrDefault(x => x._Difficulty == difficulty);
                    if (setting == null)
                    {
                        setting = new chainsaw.InGameShopStockAdditionSingleSetting.Setting
                        {
                            _Difficulty = difficulty,
                        };
                        flagSetting._Settings.Add(setting);
                    }

                    if (!setting._Datas.Any(x => x._AddItemId == shelfRow.ItemId))
                    {
                        setting._Datas.Add(new chainsaw.InGameShopStockAdditionSingleSetting.Data
                        {
                            _AddItemId = shelfRow.ItemId,
                            _AddCount = 1,
                        });
                        added++;
                    }
                }
            }

            logger.LogLine($"Stocked {added} shelf row addition(s) across difficulties at campaign start");
        }
    }
}
