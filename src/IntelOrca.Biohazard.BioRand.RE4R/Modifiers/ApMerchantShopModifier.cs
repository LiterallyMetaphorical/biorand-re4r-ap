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
        private const string ApCheckShopModelPrefabPath = "natives/stm/_chainsaw/appsystem/prefab/gui/ingameshop/itemmodel/ingameshop_itemmodel_ap_check_00.pfb.17";
        private const string ApCheckShopModelPrefabRef = "_chainsaw/appsystem/prefab/gui/ingameshop/itemmodel/ingameshop_itemmodel_ap_check_00.pfb";
        private const string ShopModelDonorPrefabPath = "natives/stm/_chainsaw/appsystem/prefab/gui/ingameshop/itemmodel/ingameshop_itemmodel_sm70_500_00.pfb.17";
        private const string ApLogoMeshPath = "_chainsaw/environment/sm/sm7x/sm75/sm75_304/sm75_304_00.mesh";
        private const string ApLogoMaterialPath = "_chainsaw/environment/sm/sm7x/sm75/sm75_304/sm75_304_00_mat.mdf2";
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
            StripExtraContentConversions(fileRepository, config, logger);
            var captionRng = randomizer.GetRng("modifier/apmerchantcaption");
            var rowCaptionMsgIds = MintRows(fileRepository, config, captionRng, logger);
            BakeCheckText(fileRepository, config, logger);
            AddCheckRows(shop, config, rowCaptionMsgIds, logger);
            AddStockAdditions(shop, config, logger);
            RestockStaples(shop, config, logger);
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
        // With the row gone, the record unlock the mod sets under
        // bonus_weapons consent is pure possession protection. Only rows
        // the pool actually holds are touched, so unscattered seeds keep
        // their vanilla Extra Content shop.
        private static void StripExtraContentConversions(
            FileRepository fileRepository,
            ApMerchantShopConfiguration config,
            RandomizerLogger logger)
        {
            if (config.ExcludedItemIds.Count == 0)
                return;

            fileRepository.ModifyUserFile<chainsaw.ExShopIDConvertUserData>(
                "natives/stm/_chainsaw/appsystem/ui/userdata/exshopidconvertuserdata.user.2",
                root =>
                {
                    var removedConversions = root._ItemIds.RemoveAll(
                        x => config.ExcludedItemIds.Contains(x.ItemId));
                    if (removedConversions > 0)
                    {
                        logger.LogLine($"Removed {removedConversions} Extra Content weapon conversion(s) for scattered bonus guns");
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
                        : "Not from this village, nor this world.\r\nThe merchant is holding it for a stranger.")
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
                // The 2D icon is code-derived from the item id, so a stand-in
                // row cannot mark itself as an AP check with its picture - the
                // name does it, in the same [AP] vocabulary the world markers
                // use (Cam, 2026-08-16). A row wearing a real item needs no
                // such marking, because it IS that item.
                var wearsRealItem = !slot.Remote && slot.ItemId > 0;
                var name = wearsRealItem ? slot.DisplayName : $"[AP] {slot.DisplayName}";
                if (!wearsRealItem)
                    tagged++;

                var caption = slot.Remote
                    ? $"{slot.PlayerName}'s item, found in your world.\r\nBuying it sends it to them and refunds\r\na gemstone of equal value."
                    : "Your own item, held by the merchant.\r\nBuying it delivers it to you.";

                nameBuilder.Create(slot.NameMsgGuid, slot.Identity, name);
                captionBuilder.Create(slot.CaptionMsgGuid, slot.Identity + ":caption", caption);
            }
            fileRepository.SetMsgFile(ItemNameMsgPath, nameBuilder.Build());
            fileRepository.SetMsgFile(ItemCaptionMsgPath, captionBuilder.Build());

            logger.LogLine(
                $"Baked text for {config.Slots.Count} check(s); {tagged} wear the [AP] tag, "
                + $"{config.Slots.Count - tagged} wear their real item's name");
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
            var donor = fileRepository.GetFile(ShopModelDonorPrefabPath)
                ?? throw new RandomizerUserException(
                    $"AP merchant shop: donor shop prefab missing: '{ShopModelDonorPrefabPath}'.");
            fileRepository.SetFile(ApCheckShopModelPrefabPath, donor);

            fileRepository.ModifyPfbFile(ApCheckShopModelPrefabPath, scene =>
            {
                var gameObjectTarget = scene.Children.OfType<RszGameObject>().FirstOrDefault()!;
                gameObjectTarget = gameObjectTarget.WithName("InGameShop_ItemModel_ap_check_00");
                scene = scene.UpdateGameObject(gameObjectTarget);
                return scene;
            });

            fileRepository.ModifyPfbFile(ApCheckShopModelPrefabPath, scene =>
            {
                var gameObjectP1 = scene.Children.OfType<RszGameObject>().FirstOrDefault()!;
                var gameObjectTarget = gameObjectP1.Children.OfType<RszGameObject>().FirstOrDefault()!;
                var component = gameObjectTarget.FindComponent("via.render.Mesh")!;
                component = component
                    .Set("Mesh", new RszResourceNode(ApLogoMeshPath))
                    .Set("Material", new RszResourceNode(ApLogoMaterialPath));
                gameObjectTarget = gameObjectTarget.AddOrUpdateComponent(component);
                gameObjectP1 = gameObjectP1.AddOrUpdateChild(gameObjectTarget);
                scene = scene.UpdateGameObject(gameObjectP1);
                return scene;
            });

            var slotIdSet = slotItemIds.ToHashSet();
            foreach (var path in new[] { ShopItemModelPath1st, ShopItemModelPath2nd })
            {
                fileRepository.ModifyUserFile(path, root =>
                {
                    var items = root.Get<RszArrayNode>("_Datas");
                    for (var i = 0; i < items.Length; i++)
                    {
                        var node = items[i];
                        if (!slotIdSet.Contains(node.Get<int>("_ItemId")))
                            continue;
                        items = items.SetItem(i, node.Set("_Prefab.Path", ApCheckShopModelPrefabRef));
                    }
                    return root.Set("_Datas", items);
                });
            }

            logger.LogLine($"Shop model: {slotItemIds.Count} stand-in row(s) point at the minted AP prefab");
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

                var row = shop.Items._Datas.FirstOrDefault(x => x._ItemId == shelfRow.ItemId);
                if (row == null)
                {
                    row = new chainsaw.InGameShopItemSettingUserdata.Data()
                    {
                        _ItemId = shelfRow.ItemId,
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
                row._StockSetting._Difficulty = 20;
                row._StockSetting._EnableStockSetting = true;
                row._StockSetting._EnableSelectCount = false;
                row._StockSetting._MaxStock = 1;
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
            int[] allDifficulties = [10, 20, 30, 40];
            const int ConsumableCategory = 3;
            var category = shop.Categories._Settings.FirstOrDefault(x => x._Category == ConsumableCategory);
            var nextPriority = category == null || category._Datas.Count == 0
                ? 1000
                : category._Datas.Max(x => x._SortPriority) + 10;

            var minted = 0;
            var kept = 0;
            var priced = 0;
            foreach (var staple in config.Staples)
            {
                var row = shop.Items._Datas.FirstOrDefault(x => x._ItemId == staple.ItemId);
                if (row == null)
                {
                    row = new chainsaw.InGameShopItemSettingUserdata.Data()
                    {
                        _ItemId = staple.ItemId,
                    };
                    shop.Items._Datas.Add(row);
                    row._PriceSettings =
                    [
                        new chainsaw.gui.shop.ItemPriceSetting()
                        {
                            _Difficulty = 20,
                            _Price = new chainsaw.gui.shop.ItemPrice()
                            {
                                _PurchasePrice = staple.Price,
                                _SellingPrice = 0,
                            }
                        }
                    ];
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
                                    _Difficulty = 20,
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
                row._StockSetting._Difficulty = 20;
                row._StockSetting._EnableStockSetting = true;
                row._StockSetting._EnableSelectCount = true;
                row._StockSetting._MaxStock = Math.Max(row._StockSetting._MaxStock, ceiling);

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
                "Staples: " + string.Join(", ", config.Staples.Select(x => $"{x.Name} x{x.PerChapter}/chapter")));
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
            int[] allDifficulties = [10, 20, 30, 40];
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
