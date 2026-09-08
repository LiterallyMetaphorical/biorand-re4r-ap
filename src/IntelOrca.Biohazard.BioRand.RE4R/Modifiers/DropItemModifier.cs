using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using IntelOrca.Biohazard.BioRand.RE4R.Extensions;
using IntelOrca.Biohazard.BioRand.RE4R.Services;
using IntelOrca.Biohazard.REE.Rsz;

namespace IntelOrca.Biohazard.BioRand.RE4R.Modifiers
{
    internal class DropItemModifier : Modifier
    {
        public override void LogState(ChainsawRandomizer randomizer, RandomizerLogger logger)
        {
            var areaService = randomizer.AreaService;
            foreach (var area in areaService.Areas)
            {
                var items = area.Items.ToArray();
                if (items.Length == 0)
                    continue;

                logger.Push($"{area.FileName}");
                foreach (var go in items)
                {
                    var dropItem = go.FindComponent("chainsaw.DropItem");
                    if (dropItem == null)
                        continue;

                    var stage = dropItem.Get<int>("_ItemData.StageID");
                    var itemId = dropItem.Get<int>("_ItemData.ItemID");
                    var itemCount = dropItem.Get<int>("_ItemData.Count");
                    // dropItem.Get<int>("_ItemData.AmmoItemID");
                    // dropItem.Get<int>("_ItemData.AmmoCount");

                    var contextId = dropItem.Get<chainsaw.ContextID>("_ID");
                    var position = new Transform(go).Position;
                    var item = new Item(itemId, itemCount);
                    logger.LogLine(
                        go.Guid,
                        item,
                        stage,
                        position.X.ToString("0.0"),
                        position.Y.ToString("0.0"),
                        position.Z.ToString("0.0"),
                        contextId);
                }
                logger.Pop();
            }
        }

        public override void Apply(ChainsawRandomizer randomizer, RandomizerLogger logger)
        {
            var randomItemsEnabled = randomizer.GetConfigOption<bool>("random-items");
            var apManifest = randomizer.ApManifestConfiguration;
            var apModeEnabled = apManifest.Enabled;
            if (!randomItemsEnabled && !apModeEnabled)
                return;

            var preserveModels = randomizer.GetConfigOption<bool>("preserve-item-models");

            var areaService = randomizer.AreaService;
            var itemService = randomizer.GetService<ItemService>();

            PopulateItemPlacementContextIds(areaService, itemService);

            var result = new Dictionary<chainsaw.ContextID, Item>();
            var modelResult = new Dictionary<chainsaw.ContextID, Item>();
            ItemPlacement[] itemsToRemove = [];

            if (randomItemsEnabled)
            {
                itemsToRemove = itemService.ItemPlacements
                    .Where(x => x.Campaign == randomizer.Campaign)
                    .Where(x => x.Tags.Contains(ItemTags.Remove))
                    .ToArray();

                var itemsToChange = itemService.ItemPlacements
                    .Where(x => x.Campaign == randomizer.Campaign)
                    .Where(x => !x.Tags.Contains(ItemTags.Remove))
                    .Where(x => CanChangeItem(randomizer, x))
                    .ToArray();

                var randomizedItems = Randomize(randomizer, itemsToChange, logger);
                MergePlacements(result, randomizedItems);
                if (!preserveModels)
                {
                    MergePlacements(modelResult, randomizedItems);
                }
            }

            // Both of these name specific drops in LEON's scenes, so they can
            // only run while his campaign is the one being built. Under Ada
            // the relocation threw on its first guid, because a Leon drop is
            // not in any of her area scenes (2026-09-07, first Separate Ways
            // patch attempt).
            var leonCampaign = randomizer.Campaign == Campaign.Leon;

            if (apModeEnabled && leonCampaign)
            {
                RelocateRevisitDrops(areaService, logger);
            }

            if (apModeEnabled)
            {
                var apPlacements = BuildApPlacements(randomizer, itemService, logger);
                MergePlacements(result, apPlacements);
                MergePlacements(modelResult, apPlacements);
            }

            foreach (var area in areaService.Areas)
            {
                if (modelResult.Count != 0)
                {
                    UpdateModels(area, modelResult);
                }
                if (result.Count != 0)
                {
                    area.ItemSaveData.Update(result);
                }
            }

            if (apModeEnabled && leonCampaign)
            {
                CanonicalizeDifficultyVariantDrops(areaService, itemService, logger);
            }

            if (!randomItemsEnabled)
                return;

            foreach (var item in itemsToRemove)
            {
                var area = areaService.FindAreaContainingGameObject(item.Guid);
                if (area == null)
                    continue;

                area.Scene = area.Scene.RemoveGameObject(item.Guid);
                area.ItemSaveData.Remove(item.ContextId);
            }

            foreach (var item in itemService.ItemPlacements)
            {
                if (item.Campaign != randomizer.Campaign)
                    continue;

                var positionChange = !item.IsExtra && (item.X != 0 || item.Y != 0 || item.Z != 0);
                var conditionChange = item.Condition != default;
                if (!positionChange && !conditionChange)
                    continue;

                var area = areaService.FindAreaContainingGameObject(item.GuidOrAuto);
                if (area == null)
                    continue;

                var gameObject = area.Scene.FindGameObject(item.GuidOrAuto);
                if (gameObject == null)
                    continue;

                if (positionChange)
                {
                    var transform = new Transform(gameObject)
                    {
                        Position = item.Position,
                        Eular = item.Eular
                    };
                    gameObject = gameObject.AddOrUpdateComponent(transform.ToComponent(randomizer.FileRepository));

                    var itemDrop = gameObject.FindComponent("chainsaw.DropItem")!;
                    itemDrop = itemDrop.Set("_ItemData.StageID", item.Stage);
                    gameObject = gameObject.AddOrUpdateComponent(itemDrop);

                    area.ItemSaveData.UpdateStage(item.ContextId, item.Stage);
                }

                if (conditionChange)
                {
                    gameObject = gameObject.AddOrUpdateComponent(
                        randomizer.FileRepository.TypeRepository.Create("chainsaw.ObjectHide")
                            .Set("Enabled", true)
                            .Set("Settings", new[]
                            {
                                new chainsaw.RuleStratum.StratumBool()
                                {
                                    _Enable = new chainsaw.RuleStratum.Rule()
                                    {
                                        Logic = 0,
                                        Matters =
                                        [
                                            new()
                                            {
                                                _Data = new chainsaw.RuleStratum.ParticleFlag()
                                                {
                                                    Flags = new chainsaw.FlagCondition()
                                                    {
                                                        _Logic = 0,
                                                        _CheckFlags =
                                                        [
                                                            new chainsaw.CheckFlagInfo()
                                                            {
                                                                _CheckFlag = item.Condition,
                                                                _CompareValue = false
                                                            }
                                                        ]
                                                    }
                                                }
                                            }
                                        ]
                                    },
                                    Value = true
                                }
                            }));
                }

                area.Scene = area.Scene.UpdateGameObject(gameObject);
            }
        }

        // Exactly three AP-pool drops sit inside a "再探索" (re-exploration)
        // scene folder, which the scenario system only activates in the
        // late-game castle revisit state: the Gallery brown chicken egg, the
        // Wine Cellar depraved idol, and the Mines ornate-beetle drawer
        // content. Anything the multiworld places there is unreachable until
        // that state flips, while the AP dataset's stage-derived chapter
        // labels (8/8/9) promise first-visit availability - a logic/physical
        // mismatch that stranded a progression item live (Cam's Lithographic
        // Stone D at the egg spot, 2026-07-30). AP mode relocates the three
        // GameObjects to their scene root so they spawn from the area's first
        // load, making the labels truthful. Verified safe: the egg and idol
        // drops carry no gimmick relation, and the beetle's locked-drawer
        // gimmick (gm84_902, ctx 1/11/3635) sits ungated at gimmick-scene
        // root, so the always-present drawer simply has its related content
        // registered from the start.
        private static readonly Guid[] RevisitDropGuids =
        [
            new("c579fc1d-5015-4b55-a2f9-c19d92ffd058"), // Gallery brown chicken egg
            new("b8db5d3f-c67b-48bf-9857-891db4b65769"), // Wine Cellar depraved idol
            new("377cda0f-d9de-4ecc-84da-9e12d125ce2e"), // Mines ornate beetle (drawer)
        ];

        private static void RelocateRevisitDrops(AreaService areaService, RandomizerLogger logger)
        {
            logger.Push("Relocating revisit-gated drops");
            foreach (var guid in RevisitDropGuids)
            {
                var area = areaService.FindAreaContainingGameObject(guid)
                    ?? throw new RandomizerUserException(
                        $"Revisit-gated drop '{guid}' was not found in any area scene.");
                var gameObject = area.Scene.FindGameObject(guid)
                    ?? throw new RandomizerUserException(
                        $"Revisit-gated drop '{guid}' was not found in its area scene.");
                area.Scene = area.Scene.RemoveGameObject(guid);
                area.Scene = area.Scene.Add(gameObject);
                logger.LogLine($"{guid} relocated out of the revisit folder to scene root");
            }
            logger.Pop();
        }

        // The Bindery lithographic stones are the only AP-pool drops whose spawn
        // is difficulty-gated (chainsaw.CheckFlagSettings referencing the
        // DifficultySettingCatalog flags in catalog_1st.scn). The game ships two
        // variants of each stone - Assisted/Standard positions and
        // Hardcore/Professional positions - plus a hardcore-only Velvet Blue at
        // the standard Stone D spot. Only one set can ever spawn on a given
        // save, so keeping both sets as AP locations strands 3-4 checks (and
        // whatever the multiworld placed on them) on every save. AP mode
        // canonicalizes the room to the standard layout on every difficulty:
        // the standard three lose their difficulty condition, the hardcore four
        // are removed outright. Leaving the hardcore set in place would spawn
        // vanilla stones next to the AP replacements on hardcore saves and
        // short-circuit the stone-door progression the multiworld shuffles.
        // The apworld excludes the same four GUIDs from the location pool
        // (data_parser.py hard-variant exclusion) - keep the two lists in sync.
        private static readonly Guid[] StandardVariantDropGuids =
        [
            new("989dc5a8-5de0-4c6e-ac0e-97b2c9a00481"), // Lithographic Stone B
            new("51053e64-b90f-43f4-8845-d2a3194f2a7c"), // Lithographic Stone C
            new("4ce682fe-d46b-46f2-8deb-b72c14a48ac2"), // Lithographic Stone D
        ];

        private static readonly Guid[] HardVariantDropGuids =
        [
            new("32ead8bf-4613-47fc-a5b3-8458668d74d7"), // Lithographic Stone B (hardcore)
            new("e6d63768-091b-4706-bce4-837b940915a1"), // Lithographic Stone C (hardcore)
            new("51990017-8109-465d-a21e-4a55ff35ac21"), // Lithographic Stone D (hardcore)
            new("7a1598f0-749c-4e55-a23d-424a6b8e9911"), // Velvet Blue (hardcore stand-in for Stone D)
        ];

        private static void CanonicalizeDifficultyVariantDrops(
            AreaService areaService,
            ItemService itemService,
            RandomizerLogger logger)
        {
            logger.Push("Canonicalizing difficulty-variant drops");

            foreach (var guid in StandardVariantDropGuids)
            {
                var area = areaService.FindAreaContainingGameObject(guid)
                    ?? throw new RandomizerUserException(
                        $"Difficulty-variant drop '{guid}' was not found in any area scene.");
                var gameObject = area.Scene.FindGameObject(guid)
                    ?? throw new RandomizerUserException(
                        $"Difficulty-variant drop '{guid}' was not found in its area scene.");
                // Raw node surgery on purpose: CheckFlagSettings carries the
                // engine's one GENERIC field (OptionSettings<Param>), and the
                // serializer cannot match its CLR name against the RSZ name -
                // a typed FindComponent<chainsaw.CheckFlagSettings>() here
                // crashed every AP-mode generation. Only the non-generic
                // empty FlagCondition is ever serialized.
                var componentNode = gameObject.FindComponent("chainsaw.CheckFlagSettings")
                    ?? throw new RandomizerUserException(
                        $"Difficulty-variant drop '{guid}' has no CheckFlagSettings component.");
                var typeRepository = gameObject.Settings.Type.Repository;

                var optionSettingsNode = (RszObjectNode)componentNode["_Params"];
                var paramsArray = (RszArrayNode)optionSettingsNode["_Params"];
                var paramChildren = paramsArray.Children;
                for (var i = 0; i < paramChildren.Length; i++)
                {
                    var paramNode = (RszObjectNode)paramChildren[i];
                    paramChildren = paramChildren.SetItem(
                        i,
                        paramNode.Set("_FlagCondition", typeRepository.Serialize(new chainsaw.FlagCondition())));
                }
                componentNode = componentNode.Set(
                    "_Params",
                    optionSettingsNode.Set("_Params", paramsArray.WithChildren(paramChildren)));

                gameObject = gameObject.AddOrUpdateComponent(componentNode);
                area.Scene = area.Scene.UpdateGameObject(gameObject);
                logger.LogLine($"{guid} spawns on all difficulties");
            }

            foreach (var guid in HardVariantDropGuids)
            {
                var placement = itemService.FromGuid(guid)
                    ?? throw new RandomizerUserException(
                        $"Difficulty-variant drop '{guid}' was not found in BioRand item data.");
                var area = areaService.FindAreaContainingGameObject(guid)
                    ?? throw new RandomizerUserException(
                        $"Difficulty-variant drop '{guid}' was not found in any area scene.");

                area.Scene = area.Scene.RemoveGameObject(guid);
                area.ItemSaveData.Remove(placement.ContextId);
                logger.LogLine($"{guid} removed (hard-difficulty variant)");
            }

            logger.Pop();
        }

        private static void PopulateItemPlacementContextIds(AreaService areaService, ItemService itemService)
        {
            foreach (var area in areaService.Areas)
            {
                foreach (var gameObject in area.Items)
                {
                    var placement = itemService.FromGuid(gameObject.Guid);
                    if (placement == null)
                        continue;

                    var itemDrop = gameObject.FindComponent("chainsaw.DropItem")!;
                    var itemData = itemDrop.Get<chainsaw.DropItemContext.SaveData>("_ItemData");
                    placement.OldItem = new Item(itemData.ItemID, itemData.Count);
                    placement.ContextId = itemDrop.Get<chainsaw.ContextID>("_ID");
                }
            }
        }

        private static Dictionary<chainsaw.ContextID, Item> BuildApPlacements(ChainsawRandomizer randomizer, ItemService itemService, RandomizerLogger logger)
        {
            var result = new Dictionary<chainsaw.ContextID, Item>();
            logger.Push("Applying AP manifest");
            foreach (var manifestPlacement in randomizer.ApManifestConfiguration.Placements.OrderBy(x => x.Key))
            {
                var placement = itemService.FromGuid(manifestPlacement.Key)
                    ?? throw new RandomizerUserException($"AP manifest GUID '{manifestPlacement.Key}' was not found in BioRand item data.");

                if (placement.Campaign != randomizer.Campaign)
                    throw new RandomizerUserException($"AP manifest GUID '{manifestPlacement.Key}' belongs to {placement.Campaign}, not {randomizer.Campaign}.");

                if (placement.ContextId.Equals(new chainsaw.ContextID()))
                    throw new RandomizerUserException($"AP manifest GUID '{manifestPlacement.Key}' did not resolve to a scene ContextID.");

                var newItem = new Item(manifestPlacement.Value.ItemId, manifestPlacement.Value.Count);
                result[placement.ContextId] = newItem;
                logger.LogLine($"{placement.GuidOrAuto} becomes {newItem} (AP)");
            }
            logger.Pop();
            return result;
        }

        private static void MergePlacements(Dictionary<chainsaw.ContextID, Item> destination, Dictionary<chainsaw.ContextID, Item> source)
        {
            foreach (var kvp in source)
            {
                destination[kvp.Key] = kvp.Value;
            }
        }

        private static void UpdateModels(Area area, Dictionary<chainsaw.ContextID, Item> placements)
        {
            area.Scene = area.Scene.VisitGameObjects(go =>
            {
                var itemDrop = go.FindComponent("chainsaw.DropItem");
                if (itemDrop != null)
                {
                    var contextId = itemDrop.Get<chainsaw.ContextID>("_ID");
                    if (placements.TryGetValue(contextId, out var item))
                    {
                        go = go.AddOrUpdateComponent(itemDrop
                            .Set("_ItemData.ItemID", item.Id)
                            .Set("_ItemData.Count", item.Count)
                            .Set("_ItemData.AmmoItemID", 0)
                            .Set("_ItemData.AmmoCount", item.Count));
                    }
                }
                return go;
            });
        }

        private static Dictionary<chainsaw.ContextID, Item> Randomize(ChainsawRandomizer randomizer, IEnumerable<ItemPlacement> placements, RandomizerLogger logger)
        {
            var result = new Dictionary<chainsaw.ContextID, Item>();
            var randomItemSettings = new RandomItemSettings
            {
                ItemRatioKeyFunc = (dropKind) => randomizer.GetConfigOption<double>($"item-drop-ratio-{dropKind}"),
                MinAmmoQuantity = randomizer.GetConfigOption("item-drop-ammo-min", 0.1),
                MaxAmmoQuantity = randomizer.GetConfigOption("item-drop-ammo-max", 1.0),
                MinMoneyQuantity = randomizer.GetConfigOption("item-drop-money-min", 100),
                MaxMoneyQuantity = randomizer.GetConfigOption("item-drop-money-max", 1000),
            };
            var ammoOnlyAvailableWeapons = randomizer.GetConfigOption("item-drop-ammo-only-available-weapons", true);

            logger.Push($"Randomizing items");

            var itemRandomizer = randomizer.ItemRandomizer;
            var valuableDistributor = randomizer.ValuableDistributor;
            foreach (var kvp in placements.GroupBy(x => x.Chapter).OrderBy(x => x.Key))
            {
                var chapter = kvp.Key;
                var chapterItems = kvp.ToHashSet();

                logger.Push($"Chapter {chapter}");

                // Valuables
                var rng = randomizer.GetRng("modifier/dropitem");
                var valuableItems = chapterItems
                    .Where(x => x.Exclude.IsDefaultOrEmpty && !x.Tags.Contains(ItemTags.Dlc))
                    .Shuffle(rng)
                    .ToList();

                // [AP scatter integrity] Item-bucket entries whose id the
                // multiworld owns are schedule-only: GuardApExcluded keeps
                // them so ammo pacing still sees their chapter, but
                // materializing one hands out a real out-of-pool copy at a
                // spot the manifest never overwrites (live 2026-08-16: a
                // pooled Handcannon at a chapter-6 valuable spot).
                var apExcludedItemIds = randomizer.ApManifestConfiguration.MerchantShop?.ExcludedItemIds;
                var valuables = valuableDistributor.GetItems(chapter, ItemDiscovery.Item)
                    .Where(x => apExcludedItemIds == null || !apExcludedItemIds.Contains(x.Definition.Id));
                logger.Push("Valuables");
                foreach (var valuable in valuables)
                {
                    var placement = TakeRandomHighValueItem(valuableItems, rng);
                    if (placement == null)
                        break;

                    chapterItems.Remove(placement);
                    var newItem = new Item(valuable.Definition.Id, 1);
                    result[placement.ContextId] = newItem;
                    LogItemChange(placement, newItem);
                }
                logger.Pop();

                // General items
                logger.Push("General");
                var generalItems = chapterItems.Shuffle(rng).ToQueue();
                while (generalItems.TryDequeue(out var placement))
                {
                    if (ammoOnlyAvailableWeapons)
                    {
                        randomItemSettings.ValidateDropKind = (drop) =>
                        {
                            var ammoType = DropKinds.GetAmmoType(drop);
                            return ammoType == null || randomizer.ValuableDistributor.IsAmmoAvailableYet(ammoType.Value, placement.Chapter);
                        };
                    }
                    var randomItem = itemRandomizer.GetNextGeneralDrop(rng, randomItemSettings);
                    if (randomItem is Item newItem)
                    {
                        result[placement.ContextId] = newItem;
                        LogItemChange(placement, newItem);
                    }
                }
                logger.Pop();
                logger.Pop();
            }

            logger.Pop();
            return result;

            void LogItemChange(ItemPlacement placement, Item item)
            {
                logger.LogLine($"{placement.GuidOrAuto} becomes {item}");
            }
        }

        private static bool CanChangeItem(ChainsawRandomizer randomizer, ItemPlacement placement)
        {
            var oldItemDefinition = ItemDefinitionRepository.Default.Find(placement.OldItem.Id);
            if (oldItemDefinition != null && oldItemDefinition.Kind == ItemKinds.Key)
            {
                if (!placement.Tags.Contains(ItemTags.ChangeKey))
                {
                    return false;
                }
            }

            if (placement.Tags.Contains(ItemTags.Preserve))
                return false;

            return true;
        }

        private static ItemPlacement? TakeRandomHighValueItem(List<ItemPlacement> items, Rng rng)
        {
            if (items.Count == 0)
                return null;

            var index = -1;
            var valuableOrder = new[] { "boss", "multikey", "bawk", "ashley", "smallkey", "long", "key", "display", "chest" };
            foreach (var v in valuableOrder)
            {
                if (v == "boss" || rng.NextProbability(80))
                {
                    index = items.FindIndex(x => x.Container == v);
                    if (index != -1)
                        break;
                }
            }

            if (index == -1)
                index = rng.Next(0, items.Count);

            var result = items[index];
            items.RemoveAt(index);
            return result;
        }

        private class ItemPlacementThing
        {
            public required ItemPlacement Placement { get; init; }
            public required ImmutableArray<RszGameObject> GameObjects { get; init; }
            public required ImmutableArray<chainsaw.DropItemSaveDataTable.Data> Data { get; init; }
        }
    }
}
