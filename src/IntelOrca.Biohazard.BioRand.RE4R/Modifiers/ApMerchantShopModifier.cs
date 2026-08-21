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
        private const string ItemNameMsgPath = "natives/stm/_chainsaw/message/mes_main_item/ch_mes_main_item_name.msg.22";
        private const string ItemCaptionMsgPath = "natives/stm/_chainsaw/message/mes_main_item/ch_mes_main_item_caption.msg.22";

        public override void Apply(ChainsawRandomizer randomizer, RandomizerLogger logger)
        {
            var manifest = randomizer.ApManifestConfiguration;
            if (!manifest.Enabled || manifest.MerchantShop == null)
                return;
            if (randomizer.Campaign != Campaign.Leon)
                return;

            var config = manifest.MerchantShop;
            var fileRepository = randomizer.FileRepository;
            var shop = ChainsawMerchantShop.FromData(fileRepository, randomizer.Campaign);

            logger.Push("AP merchant shop");
            StripExcludedItems(shop, config, logger);
            var captionMsgIds = MintStandins(fileRepository, config, logger);
            AddCheckRows(shop, config, captionMsgIds, logger);
            AddStockAdditions(shop, config, logger);
            logger.Pop();

            shop.Save(fileRepository);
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
                // No already-condition-4 skip here: a veteran system save
                // counts a vanilla bonus gun as obtained, so its stock row is
                // LIVE for that player (live 2026-08-16: pooled Handcannon
                // buyable at 50k on a fresh AP save). Overwriting the unlock
                // fields parks the row for everyone.
                shopItem._UnlockSetting._UnlockCondition = 4;
                shopItem._UnlockSetting._UnlockFlag = Guid.Empty;
                shopItem._UnlockSetting._SpCondition = 1;
                shopItem._SaleSetting._Settings.Clear();
                logger.LogLine($"Pool item {shopItem._ItemId} parked behind the obtained-once gate");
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

        private Dictionary<int, Guid> MintStandins(
            FileRepository fileRepository,
            ApMerchantShopConfiguration config,
            RandomizerLogger logger)
        {
            var result = new Dictionary<int, Guid>();
            if (config.Slots.Count == 0)
                return result;

            var slotItemIds = config.Slots.Select(x => x.StandinItemId).ToArray();

            // The placeholder recipe, once per slot id: definition, message
            // setting, treasure GUI resource, shop model settings. Add-if-
            // absent like ApPlaceholderItemPatch - an id that already has a
            // main-campaign entry keeps it (messages are repointed below
            // either way).
            CopyAoEntries(fileRepository, slotItemIds, ItemDefinitionPathAo, [ItemDefinitionPathMain], "_Datas", "_ItemId");
            CopyAoEntries(fileRepository, slotItemIds, ItemMessagePathAo, [ItemMessagePathMain], "_Settings", "_ItemId");
            CopyAoEntries(fileRepository, slotItemIds, KeyTreasureResourcePathAo, [KeyTreasureResourcePathMain], "_Settings", "_ItemId");
            CopyAoEntries(fileRepository, slotItemIds, ShopItemModelPathAo, [ShopItemModelPath1st, ShopItemModelPath2nd], "_Datas", "_ItemId");

            // Per-slot name + caption: the real multiworld item and its
            // owner, baked into the main item message files at patch time.
            var itemMessage = fileRepository.DeserializeUserFile<chainsaw.ItemMessageIdSettingUserdata>(ItemMessagePathMain);
            var nameBuilder = fileRepository.GetMsgFile(ItemNameMsgPath).ToBuilder();
            var captionBuilder = fileRepository.GetMsgFile(ItemCaptionMsgPath).ToBuilder();
            foreach (var slot in config.Slots)
            {
                var setting = itemMessage._Settings.FirstOrDefault(x => x._ItemId == slot.StandinItemId)
                    ?? throw new RandomizerUserException(
                        $"Shop slot {slot.Index}: stand-in item {slot.StandinItemId} has no item message setting to repoint.");

                var caption = slot.Remote
                    ? $"{slot.PlayerName}'s item, found in your world.\r\nBuying it sends it to them and refunds\r\na gemstone of equal value."
                    : "Your own item, held by the merchant.\r\nBuying it delivers it to you.";
                var nameMsgId = nameBuilder.Create(slot.DisplayName).Guid;
                var captionMsgId = captionBuilder.Create(caption).Guid;
                setting._NameMsgId = nameMsgId;
                setting._CaptionMsgId = captionMsgId;
                result[slot.StandinItemId] = captionMsgId;
            }
            fileRepository.SerializeUserFile(ItemMessagePathMain, itemMessage);
            fileRepository.SetMsgFile(ItemNameMsgPath, nameBuilder.Build());
            fileRepository.SetMsgFile(ItemCaptionMsgPath, captionBuilder.Build());

            logger.LogLine($"Minted {config.Slots.Count} stand-in item(s) from the placeholder recipe");
            return result;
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
            if (config.Slots.Count == 0)
                return;

            const int CheckRowCategory = 3;
            var category = shop.Categories._Settings.FirstOrDefault(x => x._Category == CheckRowCategory);
            var nextPriority = category == null || category._Datas.Count == 0
                ? 4000
                : category._Datas.Max(x => x._SortPriority) + 10;

            foreach (var slot in config.Slots.OrderBy(x => x.Index))
            {
                var price = config.TierPrices[slot.Classification];

                var row = shop.Items._Datas.FirstOrDefault(x => x._ItemId == slot.StandinItemId);
                if (row == null)
                {
                    row = new chainsaw.InGameShopItemSettingUserdata.Data()
                    {
                        _ItemId = slot.StandinItemId,
                    };
                    shop.Items._Datas.Add(row);
                }

                row._PriceSettings =
                [
                    new chainsaw.gui.shop.ItemPriceSetting()
                    {
                        _Difficulty = 20,
                        _Price = new chainsaw.gui.shop.ItemPrice()
                        {
                            _PurchasePrice = price,
                            _SellingPrice = 0,
                        }
                    }
                ];

                // Chapter 1 rows follow MerchantShopModifier's proven
                // "unlock at first chapter" shape (no condition at all);
                // later rows ride the cumulative chapter waypoints. Both
                // shapes never expire and carry no sale windows.
                if (slot.UnlockChapter <= 1)
                {
                    row._UnlockSetting._UnlockCondition = 0;
                    row._UnlockSetting._SpCondition = 0;
                    row._UnlockSetting._UnlockTiming = 0;
                }
                else
                {
                    row._UnlockSetting._UnlockCondition = 2;
                    row._UnlockSetting._SpCondition = 0;
                    row._UnlockSetting._UnlockTiming = slot.UnlockChapter - 1;
                }
                row._UnlockSetting._UnlockFlag = Guid.Empty;

                // DefaultStock stays 0 like every vanilla stocked item: the
                // per-save stock pool is filled by the waypoint addition
                // table (AddStockAdditions below), never by this field. With
                // no addition the row never reaches the shelf at all - the
                // live 2026-08-14 empty-shelf test.
                row._StockSetting._Difficulty = 20;
                row._StockSetting._EnableStockSetting = true;
                row._StockSetting._EnableSelectCount = false;
                row._StockSetting._MaxStock = 1;
                row._StockSetting._DefaultStock = 0;

                row._SaleSetting._Settings.Clear();

                if (captionMsgIds.TryGetValue(slot.StandinItemId, out var captionMsgId))
                    row._CaptionSetting._CaptionMsgId = captionMsgId;

                if (category != null && !category._Datas.Any(x => x._ItemId == slot.StandinItemId))
                {
                    category._Datas.Add(new chainsaw.InGameShopPurchaseCategorySingleSetting.Data()
                    {
                        _ItemId = slot.StandinItemId,
                        _SortPriority = nextPriority,
                    });
                    nextPriority += 10;
                }

                logger.LogLine(
                    $"Slot {slot.Index}: '{slot.DisplayName}' ({slot.PlayerName}, {slot.Classification})"
                    + $" | chapter {slot.UnlockChapter} | {price:n0} pesetas | stand-in {slot.StandinItemId}");
            }
        }

        private static void AddStockAdditions(
            ChainsawMerchantShop shop,
            ApMerchantShopConfiguration config,
            RandomizerLogger logger)
        {
            if (config.Slots.Count == 0)
                return;

            // Stock-enabled rows draw their per-save shelf stock from the
            // waypoint addition table, never from DefaultStock: every vanilla
            // stocked item (First Aid Spray, rockets, Resources) starts at 0
            // and is introduced by a +1 at a waypoint. Each check slot gets
            // its single native unit at its own unlock waypoint; buying it
            // then flips the row to the same SOLD OUT bookkeeping vanilla
            // uses.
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
            int[] allDifficulties = [10, 20, 30, 40];
            var added = 0;
            foreach (var slot in config.Slots)
            {
                var flagType = Math.Clamp(slot.UnlockChapter - 1, 0, 15);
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

                foreach (var difficulty in allDifficulties)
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

                    if (!setting._Datas.Any(x => x._AddItemId == slot.StandinItemId))
                    {
                        setting._Datas.Add(new chainsaw.InGameShopStockAdditionSingleSetting.Data
                        {
                            _AddItemId = slot.StandinItemId,
                            _AddCount = 1,
                        });
                        added++;
                    }
                }
            }

            logger.LogLine($"Stocked {added} check slot addition(s) across difficulties via waypoint flags");
        }
    }
}
