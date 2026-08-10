using System.Linq;
using IntelOrca.Biohazard.REE.Rsz;

namespace IntelOrca.Biohazard.BioRand.RE4R.Patches
{
    // The AP multiworld placeholder (the physical stand-in for another
    // player's item) is SW - Glasses (120486400): a Separate Ways-exclusive
    // treasure with zero main-campaign integration. A non-weapon placeholder
    // has no owned-weapon spawn suppression and no acquisition screen, and
    // duplicates are ordinary, so a pickup that slips past the Lua
    // interception is a worthless trinket instead of a save-poisoning
    // weapon. This patch gives Leon's campaign just enough item plumbing
    // for the placeholder to exist there:
    //   - DropItemCatalog entry - ground-drop model resolution; without it
    //     the engine silently never instantiates the drop (the same silent
    //     no-spawn the SW Blast Crossbow hit before FixDropItemCatalog)
    //   - ItemDefinition - inventory semantics
    //   - Item message ids, renamed "AP Multiworld Item"
    //   - KeyTreasure GUI resource - valuables-tab render
    //   - Shop item setting with _SellingPrice zeroed and its model
    //     setting - a leaked placeholder is visibly worthless at the
    //     merchant instead of a 3,500 peseta economy leak
    // Every source entry lives in the Separate Ways (_anotherorder) user
    // files and every referenced prefab ships in the shared pak chain, so
    // this works on installs without the SW DLC entitlement. AP-mode +
    // Leon-only; every copy is idempotent.
    [Order(11)]
    internal class ApPlaceholderItemPatch(IPatchContext context) : IPatch
    {
        private const int PlaceholderItemId = 120486400; // SW - Glasses

        public void Apply()
        {
            var randomizer = (context as FileRepository)?.Randomizer;
            if (randomizer == null)
                return;
            if (!randomizer.ApManifestConfiguration.Enabled)
                return;
            if (randomizer.Campaign != Campaign.Leon)
                return;

            FixDropItemCatalog();
            FixItemDefinition();
            FixItemMessages();
            FixKeyTreasureResource();
            FixShopItemSetting();
            FixShopItemModelSetting();
        }

        private void FixDropItemCatalog()
        {
            CopyEntry(
                "natives/stm/_anotherorder/environment/catalog/item/dropitemcataloguserdata_ao.user.2",
                [
                    "natives/stm/_chainsaw/environment/catalog/item/dropitemcataloguserdata_1st.user.2",
                    "natives/stm/_chainsaw/environment/catalog/item/dropitemcataloguserdata_main.user.2",
                ],
                arrayField: "Items",
                idField: "ID");
        }

        private void FixItemDefinition()
        {
            CopyEntry(
                "natives/stm/_anotherorder/appsystem/ui/userdata/itemdefinitionuserdata_ao.user.2",
                ["natives/stm/_chainsaw/appsystem/ui/userdata/itemdefinitionuserdata.user.2"],
                arrayField: "_Datas",
                idField: "_ItemId");
        }

        private void FixItemMessages()
        {
            var settingPath = "natives/stm/_chainsaw/appsystem/ui/userdata/itemmessageidsettinguserdata.user.2";
            CopyEntry(
                "natives/stm/_anotherorder/appsystem/ui/userdata/itemmessageidsettinguserdata_ao.user.2",
                [settingPath],
                arrayField: "_Settings",
                idField: "_ItemId");

            // Re-point the copied setting at main-campaign message entries so
            // the placeholder reads "AP Multiworld Item" rather than the SW
            // treasure's name (same technique as the Explosive Arrows rename).
            // Create() fills every language with the same string (verified via
            // MsgFile.GetString across locales).
            var itemNamePath = "natives/stm/_chainsaw/message/mes_main_item/ch_mes_main_item_name.msg.22";
            var itemCaptionPath = "natives/stm/_chainsaw/message/mes_main_item/ch_mes_main_item_caption.msg.22";

            var itemMessage = context.DeserializeUserFile<chainsaw.ItemMessageIdSettingUserdata>(settingPath);
            var setting = itemMessage._Settings.FirstOrDefault(x => x._ItemId == PlaceholderItemId);
            if (setting == null)
                return;

            var itemName = context.GetMsgFile(itemNamePath).ToBuilder();
            var itemCaption = context.GetMsgFile(itemCaptionPath).ToBuilder();
            setting._NameMsgId = itemName.Create("AP Multiworld Item").Guid;
            setting._CaptionMsgId = itemCaption.Create("An item from another world.\r\nThe Archipelago delivers it to its owner\r\nthe moment it is found.").Guid;

            context.SerializeUserFile(settingPath, itemMessage);
            context.SetMsgFile(itemNamePath, itemName.Build());
            context.SetMsgFile(itemCaptionPath, itemCaption.Build());
        }

        private void FixKeyTreasureResource()
        {
            CopyEntry(
                "natives/stm/_anotherorder/appsystem/ui/userdata/guiresourcesettinguserdata_keytreasure_ao.user.2",
                ["natives/stm/_chainsaw/appsystem/ui/userdata/guiresource/guiresourcesettinguserdata_keytreasure.user.2"],
                arrayField: "_Settings",
                idField: "_ItemId");
        }

        private void FixShopItemSetting()
        {
            CopyEntry(
                "natives/stm/_anotherorder/appsystem/ui/userdata/ingameshopitemsettinguserdata_ao.user.2",
                ["natives/stm/_chainsaw/appsystem/ui/userdata/ingameshopitemsettinguserdata.user.2"],
                arrayField: "_Datas",
                idField: "_ItemId",
                mutate: node => node.Set("_PriceSettings[0]._Price._SellingPrice", 0));
        }

        private void FixShopItemModelSetting()
        {
            CopyEntry(
                "natives/stm/_anotherorder/appsystem/ui/userdata/ingameshopitemmodelsettinguserdata_ao.user.2",
                [
                    "natives/stm/_chainsaw/appsystem/ui/userdata/ingameshopitemmodelsettinguserdata_1st.user.2",
                    "natives/stm/_chainsaw/appsystem/ui/userdata/ingameshopitemmodelsettinguserdata_2nd.user.2",
                ],
                arrayField: "_Datas",
                idField: "_ItemId");
        }

        private void CopyEntry(
            string sourcePath,
            string[] targetPaths,
            string arrayField,
            string idField,
            System.Func<RszObjectNode, RszObjectNode>? mutate = null)
        {
            var sourceUserFile = context.GetUserFile(sourcePath);
            var sourceRoot = sourceUserFile.GetObjects(context.TypeRepository)[0];
            var sourceItems = sourceRoot.Get<RszArrayNode>(arrayField);
            var sourceNode = sourceItems
                .OfType<RszObjectNode>()
                .FirstOrDefault(x => x.Get<int>(idField) == PlaceholderItemId);
            if (sourceNode == null)
                return;

            if (mutate != null)
                sourceNode = mutate(sourceNode);

            foreach (var path in targetPaths)
            {
                context.ModifyUserFile(path, root =>
                {
                    var items = root.Get<RszArrayNode>(arrayField);
                    if (items.OfType<RszObjectNode>().Any(x => x.Get<int>(idField) == PlaceholderItemId))
                        return root;

                    return root.Set(arrayField, items.Add(sourceNode));
                });
            }
        }
    }
}
