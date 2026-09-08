using System.Linq;
using IntelOrca.Biohazard.BioRand.RE4R.Services;

namespace IntelOrca.Biohazard.BioRand.RE4R.Modifiers
{
    internal class InventoryModifier : Modifier
    {
        private ChainsawPlayerInventory? _inventory;

        public override void LogState(ChainsawRandomizer randomizer, RandomizerLogger logger)
        {
            _inventory ??= ChainsawPlayerInventory.FromData(randomizer.FileRepository, randomizer.Campaign);
            var inventory = _inventory;

            logger.LogLine($"PTAS = {inventory.PTAS}");
            logger.LogLine($"Spinels = {inventory.SpinelCount}");

            var itemsById = inventory.PlayerData.InventoryData.InventoryItems
                .GroupBy(x => x.Item._ItemId)
                .OrderBy(x => x.Key)
                .ToArray();
            foreach (var itemGroup in itemsById)
            {
                var item = itemGroup.First();
                var count = itemGroup.Sum(x => x.Item._CurrentItemCount);
                var itemName = ItemDefinitionRepository.Default.GetName(item.Item._ItemId);
                logger.LogLine($"{itemName} {count}");
            }
        }

        public override void Apply(ChainsawRandomizer randomizer, RandomizerLogger logger)
        {
            _inventory ??= ChainsawPlayerInventory.FromData(randomizer.FileRepository, randomizer.Campaign);
            var inventory = _inventory;

            var itemRandomizer = randomizer.ItemRandomizer;
            if (!randomizer.GetConfigOption<bool>("random-inventory"))
            {
                itemRandomizer.MarkItemPlaced(ItemIds.SG09R);
                itemRandomizer.MarkItemPlaced(ItemIds.CombatKnife);
                AddStartingArsenal(randomizer, inventory, itemRandomizer, logger);
                return;
            }

            var itemData = ChainsawItemData.FromRandomizer(randomizer);
            var rng = randomizer.GetRng("modifier/inventory");

            inventory.PTAS = rng.Next(0, 200) * 100;
            inventory.SpinelCount = rng.Next(0, 5);
            inventory.ClearItems();

            // Weapons
            var weapons = randomizer.ValuableDistributor.GetItems(ItemDiscovery.Start);
            var addedClasses = new System.Collections.Generic.HashSet<string>();
            foreach (var weapon in weapons)
            {
                var weaponClass = weapon.Definition.Class ?? string.Empty;
                // The class dedupe exists to stop two rolled GUNS of one
                // class. Attachments ride the Start discovery too and all
                // share an empty class, so only weapons take part - two
                // starting attachments must both land. The ammo roll is
                // weapons-only for the same reason: a classless attachment
                // used to pull a random unfiltered ammo stack in with it.
                var isWeapon = weapon.Definition.Kind == ItemKinds.Weapon;
                if (isWeapon)
                {
                    if (addedClasses.Contains(weaponClass))
                        continue;

                    addedClasses.Add(weaponClass);
                }

                inventory.AddItem(new Item(weapon.Definition.Id));
                if (!isWeapon)
                    continue;

                var ammo = itemRandomizer.GetRandomItemDefinition(rng, ItemKinds.Ammo, weapon.Definition.Class);
                if (ammo != null)
                {
                    inventory.AddItem(new Item(ammo.Id));
                }
            }

            AddRandomStuff(randomizer, inventory, rng);
            inventory.UpdateWeapons(itemData);
            inventory.AutoSort(itemData);
            inventory.AssignShortcuts();
            inventory.Save(randomizer.FileRepository);

            foreach (var item in inventory.PlayerData.InventoryData.InventoryItems)
            {
                var size = itemData.GetSize(item.Item._ItemId);
                var width = size.Width;
                var height = size.Height;
                if (item.CurrDirection != 0)
                {
                    (width, height) = (height, width);
                }
                logger.LogLine($"Add item {item.Item} ({item.STRUCT_SlotIndex_Column}, {item.STRUCT_SlotIndex_Row}) ({width}x{height}) Rotation = {item.CurrDirection}");
            }
        }

        // [Starting Arsenal] With random-inventory off the vanilla kit stays,
        // and the multiworld's precollected guns join it, ammo to match - the
        // same landing BioRand's own random loadout gives them. With it on
        // they ride GetItems(Start) through the normal path instead, ordered
        // ahead of BioRand's rolls by RandomizeStartLoadout.
        private void AddStartingArsenal(ChainsawRandomizer randomizer, ChainsawPlayerInventory inventory, ItemRandomizer itemRandomizer, RandomizerLogger logger)
        {
            var startingWeaponIds = randomizer.ApManifestConfiguration.StartingWeaponIds;
            var startingAttachmentIds = randomizer.ApManifestConfiguration.StartingAttachmentIds ?? [];
            if (startingWeaponIds.Count == 0 && startingAttachmentIds.Count == 0)
                return;

            var itemData = ChainsawItemData.FromRandomizer(randomizer);
            var rng = randomizer.GetRng("modifier/inventory");
            foreach (var startingWeaponId in startingWeaponIds)
            {
                var definition = ItemDefinitionRepository.Default.Find(startingWeaponId);
                if (definition == null)
                    continue;

                inventory.AddItem(new Item(definition.Id));
                itemRandomizer.MarkItemPlaced(definition.Id);
                var ammo = itemRandomizer.GetRandomItemDefinition(rng, ItemKinds.Ammo, definition.Class);
                if (ammo != null)
                {
                    inventory.AddItem(new Item(ammo.Id));
                }
                logger.LogLine($"Starting arsenal: {definition}" + (ammo != null ? $" (+{ammo})" : ""));
            }

            // [Starting attachments] Rolled by the generator beside the guns
            // and added the same way, minus the ammo lookup (attachments have
            // no ammo class). MarkItemPlaced mirrors the guns so BioRand's
            // own rolls never mint a duplicate.
            foreach (var startingAttachmentId in startingAttachmentIds)
            {
                var definition = ItemDefinitionRepository.Default.Find(startingAttachmentId);
                if (definition == null)
                    continue;

                inventory.AddItem(new Item(definition.Id));
                itemRandomizer.MarkItemPlaced(definition.Id);
                logger.LogLine($"Starting attachment: {definition}");
            }

            inventory.UpdateWeapons(itemData);
            inventory.AutoSort(itemData);
            inventory.AssignShortcuts();
            inventory.Save(randomizer.FileRepository);
        }

        private void AddRandomStuff(ChainsawRandomizer randomizer, ChainsawPlayerInventory inventory, Rng rng, int count = 10)
        {
            var randomKinds = new[] {
                ItemKinds.Fish,
                ItemKinds.Fish,
                ItemKinds.Viper,
                ItemKinds.Viper,
                ItemKinds.Health,
                ItemKinds.Health,
                ItemKinds.Egg,
                ItemKinds.Egg,
                ItemKinds.Grenade,
                ItemKinds.Grenade,
                ItemKinds.Knife,
                ItemKinds.Knife,
                ItemKinds.Gunpowder,
                ItemKinds.Gunpowder,
                ItemKinds.Resource,
                ItemKinds.Resource
            };

            var itemRandomizer = randomizer.ItemRandomizer;
            var bag = new EndlessBag<string>(rng, randomKinds);
            for (var i = 0; i < count; i++)
            {
                var kind = bag.Next();
                var randomItem = itemRandomizer.GetRandomItemDefinition(rng, kind);
                if (randomItem != null)
                    inventory.AddItem(new Item(randomItem.Id, -1));
            }
        }
    }
}
