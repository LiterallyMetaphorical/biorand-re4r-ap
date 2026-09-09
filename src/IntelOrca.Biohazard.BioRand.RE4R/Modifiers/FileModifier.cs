using System;
using System.Linq;
using System.Numerics;
using chainsaw;
using IntelOrca.Biohazard.BioRand.RE4R.Extensions;
using IntelOrca.Biohazard.BioRand.RE4R.Services;
using IntelOrca.Biohazard.REE.Messages;
using IntelOrca.Biohazard.REE.Rsz;

namespace IntelOrca.Biohazard.BioRand.RE4R.Modifiers
{
    internal class FileModifier : Modifier
    {
        public override void Apply(ChainsawRandomizer randomizer, RandomizerLogger logger)
        {
            var fileService = randomizer.GetService<FileService>();
            // The note is now the AP getting-started guide, not BioRand flavour,
            // so it belongs in every AP preset - including MODE 1 (apMode &&
            // !random-items), whose players need the tutorial just as much. The
            // old skip kept a flavour note out of the vanilla-reading Mode 1
            // world; that reason no longer applies. Outside AP the fork is
            // running as plain BioRand, where an Archipelago tutorial would make
            // no sense, so it is placed only under AP.
            if (randomizer.ApManifestConfiguration.Enabled)
                PlaceWelcomeDocument();
            foreach (var placement in fileService.FilePlacements)
            {
                PlaceFileGimmick(placement);
                BuildFile(placement);
            }

            void PlaceWelcomeDocument()
            {
                fileService.FilePlacements.Add(new FilePlacement()
                {
                    TemplateId = 32,
                    Id = 1,
                    // Moved to the opening area so the guide is the first thing
                    // a new player walks into, rather than waiting in the first
                    // cabin (Cam, 2026-08-21). Position is runtime truth: Cam
                    // stood where he wanted the desk and used the Debug tab's
                    // Save Current Point, which wrote
                    //   40501,-255.909,5.218,32.103
                    // to warp.csv. This transform drives all three of the
                    // gimmick's Transform component, the StaticDataReadFile
                    // Position in the save table, and the FindBestArea stage
                    // lookup, so desk and document move together.
                    //
                    // The note is the READABLE only - GimmickTemplate.Get
                    // pulls one GameObject carrying a chainsaw.GmReadFile and
                    // nothing else. At its original cabin spot it only LOOKED
                    // furnished because the coordinates landed it on the
                    // vanilla chapter 1 typewriter desk; the move left it
                    // floating, and the interim fix stood it upright like a
                    // held-out page (live 2026-08-21, never verified).
                    //
                    // Now it lies flat again, on furniture of our own:
                    // ApTypewriterModifier places a save desk at this same
                    // spot (Cam, 2026-08-24 - QoL typewriters exist in every
                    // AP mode). Y here is the desk-surface guess above that
                    // placement's floor Y; tune both live with the Gimmick
                    // Nudger and rebake the pair together.
                    // Rotation dial-in live 2026-08-24: same triple as the
                    // typewriter so both sit parallel on the chest lid.
                    Stage = 40501,
                    X = -258.000f,
                    Y = 6.350f,
                    Z = 32.800f,
                    Yaw = 105,
                    Pitch = 26.7f,
                    Roll = -3.2f,
                    Content =
                        $"""
                        <COLOR FFFF00>Resident Evil 4 - Archipelago</COLOR>
                        <PAGE>
                        Dear <COL FILE>{randomizer.User}</COL>,

                        Welcome to Resident Evil 4 Archipelago (RE4R AP). This mod randomizes the contents of RE4R amongst all the other games in your Multiworld, set up by your Archipelago Host. From the Hunter's Lodge onward you will start to see items appearing as the Archipelago logo. Collecting one sends a Check to another player in the Multiworld, and their findings send items to you - weapons, herbs, key items, anything.

                        <COL FILE>WARNING</COL>
                        You may receive a key item early, but using it early may have unintended side effects, including a softlock. If you're unsure, just proceed through the playthrough in the intended order.

                        <PAGE>
                        <COLOR 00FFFF>Reporting a Bug</COLOR>

                        For every bug or issue, open the RE4R AP Wizard and press Generate Bug Report (bottom right). It packs everything I need into one .zip, which you can send to me in the Archipelago After Dark Discord, in the Resident Evil 4 discussion: 

                        discord.gg/fqvNCCRsu4

                        Ideally, do this before you relaunch the game (not viable for a crash, obviously), since RE4R wipes its log file every time it starts. The Wizard keeps a copy of the last log it saw, but the freshest evidence is the log from the run where things went wrong.

                        <PAGE>
                        <COLOR 00FFFF>Starting Arsenal</COLOR>

                        Unless disabled, you start with 2 random weapons as your Starting Arsenal, drawn from up to 23 guns: the Merchant's original stock, the three guns found in the world, the Deluxe and Separate Ways guns that work in Leon's campaign, and the Bonus Weapons (Handcannon and Chicago Sweeper). The guns you start with leave the AP pool; the rest are scattered amongst the Multiworld. Your starting guns can also spawn with attachments. A scope-supported gun starts with its scope 100% of the time, and every other gun has a 50% chance of one compatible attachment.

                        The Bonus Weapons (Handcannon, Chicago Sweeper, and the Primal Knife as the second knife upgrade) are in the pool like the rest of the Merchant's gear. The mod stops the game from handing them out for free or deleting them, and nothing is ever written to your game profile.

                        <PAGE>
                        <COLOR 00FFFF>The Merchant: Buy Tab</COLOR>

                        - The Merchant deals in Checks now, on both the Buy and Trade tabs.
                        - With Shuffle Merchant Gear on (the default), everything he sold as gear is in the AP Pool: weapons, attachments, case upgrades, knives, recipes, body armor and his trade stock.
                        - Buy tab Checks cost 2,500 / 7,500 / 15,000 pesetas by tier. Buying another player's item refunds you 1 / 3 / 6 Spinel, so helping a friend costs money up front and pays back in trade currency. Your own items are normal spending and refund nothing.
                        - New Checks are unlocked at every Chapter. The Buy tab shows at most 20 unbought Checks at once; the rest sit in a queue until you buy more. 
                        - The shop is restocked every Chapter with "Staples" to aid you with healing and crafting.

                        <PAGE>
                        <COLOR 00FFFF>The Merchant: Trade Tab</COLOR>

                        - Trade tab Checks cost 1 / 3 / 6 Spinel by tier, on seven tiles that rotate as you buy. 
                        - Exchange Velvet Blue at 2 Spinel, as often as you like, and the three gemstones at 3, 4 and 5 Spinel, restocked every Chapter. 
                        - Turn Spinel into money quickly with Velvet Blue, or invest into gems to slot into your Treasures for a larger profit.
                        - The Multiworld mints exactly enough Spinel to afford every Trade Check, and the Merchant's Requests provide more on top of that, so there’s a bit of forgiveness if a Spinel check is left behind.
                        - A tile with nothing behind it displays the "Claimed" state. 
                        - Trade Checks never refund.

                        <PAGE>
                        <COLOR 00FFFF>Receiving Items</COLOR>

                        - Items arrive while the game is playable, never mid-load or in a cutscene; anything sent while you’re not in a “playable” state is queued until you are
                        - Guns, grenades, and knives go to typewriter Storage, never your case. 
                        - Ammo, health, gunpowder and resources go into your case; if it is full, or nothing fits, they go to Storage too. 
                        - Key items, tokens, charms and recipes reach the Key Items tab, treasures the Treasure tab, Pesetas and Spinel your wallet.
                        - Case upgrades and knives are progressive: each Progressive Attache Case is the next size up from the one you carry, each Progressive Knife the next knife you do not own (the Fighting Knife, then the Primal).

                        <PAGE>
                        <COLOR 00FFFF>Typewriters</COLOR>

                        You're likely familiar with the Typewriters spread out across the world of RE4R, like the one beside this note. They save your game - you're encouraged to save often. AP items you send out and receive are saved and mirrored by the AP server, but any "normal" items in RE4R will be lost, just like normal progression.

                        Typewriters also allow you to Warp back to them once discovered (or from the start, if your settings file unlocked them). Be warned that this should be a last resort, and is known to have issues with unloaded areas, strange lighting, etc.

                        <PAGE>
                        <COLOR 00FFFF>REFramework, Menus, & Displays</COLOR>

                        Press Insert at any time to open the Archipelago window (this is REFramework's toggle key, which will hide/show menus at any time).

                        The UI Overlay sits in the top right corner and always shows your current Chapter, Area & number of Checks you have found there.

                        The Checklist tab is your hub for progress across everything in the room: the Main Campaign, The Mercenaries, and (eventually) Separate Ways. The bar at the top counts every Check found against every Check the room holds. Below it, each content has its own section with its own count and bar. Main Campaign lists every Typewriter & the Checks near it. Open a Typewriter to see the Chapters & Areas it covers, and a Warp button. Merchant and Mercenaries each have their own sections as well.

                        <PAGE>
                        The Guidance tab controls various assistance features that come with RE4R AP. Unchecked AP item locations show a floating [AP] Marker with the distance, the chapter it belongs to, and how far above or below you it is. The Guidance tab allows you to turn Markers on or off, adjust how far away they appear, and make them more or less detailed. You may also view this Tutorial again at any time inside the Guidance tab.

                        The Hints tab spends hint points to learn where an item is. Hints for items in your world will automatically show their [AP] Marker, while Hints about your items in other worlds get pinned on screen under Multiworld Hints. Multiworld Hints can be hidden in the Guidance tab.

                        Something's Wrong has recovery tools if a Check refuses to send. If you've run into a bug or issue of some kind, you're encouraged to report it in the Discord with a bug report generated from inside the Wizard (bottom right).

                        <PAGE>
                        <COLOR 00FFFF>Debug Tab & Developer Tools</COLOR>

                        The Debug tab is hidden by default and nothing in it is needed to play. To show it, open the REFramework menu (Insert), find ArchipelagoRE4R under Script Generated UI, and tick "Developer Tools (Debug tab)".

                        The one tool you may need is Item Injection. If an item another player sent you never arrived, first reconnect from the Server tab: the mod re-delivers anything it missed. If it is still not there, open Item Injection. The items you were sent most recently sit under Recent, one button each; anything else you can find by Category and name. Set the Count, press Inject Item, and the Status line tells you where it landed. Only inject what the Multiworld actually sent you.

                        The rest of the tab is for the people fixing bugs. One warning: the DeathLink simulation really does kill you.

                        <PAGE>
                        <COLOR 00FFFF>The Mercenaries</COLOR>

                        If your settings file includes The Mercenaries, the mode is part of your Multiworld. Each character and stage pair has rank Checks (Rank A always; S, S+ and S++ depending on your settings), and the characters and stages themselves are the items: one of each starts with you, the rest stay locked until their item arrives. Only Rank A can hold anything another player needs, so no seed depends on a top score.

                        Campaign items that arrive while you are in The Mercenaries wait until you are back in the campaign. A room can also be Mercenaries only, with no campaign at all; the goal is then Rank A on every character and stage combination.

                        <PAGE>
                        <COLOR 00FFFF>Keys, Drawers and Ashley</COLOR>

                        By default, Small Keys stay in your own world, each placed no later than the drawer it opens. A locked drawer is never waiting on another player. If Small Keys get shuffled into other Worlds, it's possible they could get to you after you pass the drawer.

                        While you play as Ashley, her own keys reach her directly, even mid-section. Everything else waits until you are Leon again.

                        <PAGE>
                        <COLOR 00FFFF>Known Issues</COLOR>

                        - Some pickups can grant the item and send nothing. The tell is an Archipelago logo left in your inventory. Force Check it in Something's Wrong and report the location.
                        - A key sent by another player can vanish from a door's "use" list before the door opens. The mod puts it back on offer while you stand at the door holding it. If the door still refuses, report it; your host can open the way from the room's console.
                        - Typewriter Warps can land you in an area that has not finished loading, with odd lighting or missing objects. Save first; last resort only.
                        - An inbound DeathLink shows the game-over screen with no death animation.
                        - A summoned boat may face an odd direction at its pier.
                        - The overlay's counters can briefly disagree with the server. The server is right.
                        - Hardcore and Professional runs have one Check fewer by design (a Bindery stone the game will not hand over). If another stone there refuses to be picked up, report it.
                        - Random Events are experimental. A moved Check keeps its name but not its old spot; its Marker follows it.
                        - Picking up a weapon while playing as Ashley destroys her lantern for good, and her section stays dark. The weapon itself is safe: it reaches Leon when he is back. Leave weapons in her section for later if you would rather keep the light.

                        <PAGE>
                        <COLOR 00FFFF>Credits</COLOR>

                        - The Archipelago project and its contributors, for the Multiworld framework, protocol, and server.
                        - <COL FILE>praydog</COL>, for REFramework, the in-game scripting foundation.
                        - <COL FILE>black-sliver</COL>, for the Archipelago client binding (lua-apclientpp).
                        - <COL FILE>CriminalENT</COL>, for the in-game repack and model swap that placed the Archipelago logo in the game.
                        - <COL FILE>snowzzrra</COL>, for advice, development help, Linux Support, and the entire Mercenaries AP Support.
                        - <COL FILE>chenstack</COL>, for Item Adder and Item Indicator, the foundations for Multiworld item injection and the in-world Markers.
                        - <COL FILE>JumperDenfer</COL>, for the RE4 Warp Mod, the foundation for the Typewriter warp system.
                        - <COL FILE>Amondo</COL>, for many dozens of bug reports and feedback throughout the playtest.
                        - <COL FILE>The Resident Evil Modding Community</COL>, for the tools and knowledge that made the world patches possible.
                        <PAGE>
                        <COLOR FFFF00>The World Patcher: BioRand</COLOR>

                        The world you are fighting through - the enemies, the ambushes, the shape of each seed - is the work of BioRand, the Resident Evil 4 randomizer by <COL FILE>IntelOrca</COL>. RE4R AP runs on a fork of it that takes its item placements from the Multiworld.

                        Your settings file also decides how far BioRand randomizes weapon upgrades: untouched, rerolled stats, or full random upgrade trees (recent upstream work by <COL FILE>Mark Parton</COL> made the middle option possible).

                        BioRand's own welcome note follows, as it was written.
                        <PAGE>
                        <COLOR FFFF00>Welcome to BioRand 2.0</COLOR>

                        Dear <COL FILE>{randomizer.User}</COL>,

                        Welcome to the 2.0 version of the Resident Evil 4 remake Randomizer. I'm thrilled to see how popular this randomizer has become, and I'm deeply grateful for the incredible support I have received for it.

                        With this new version, there are lots of new exciting features to keep you on edge and surprise you with each seed.
                        <PAGE>
                        <COLOR 00FFFF>Random events</COLOR>
                        Each seed will have a number of events that occur. You may occasionally find yourself locked in a room or area forcing you to fight foes until the doors unlock.

                        Keys will not always be where they normally are. Some will be held by a tough enemy nearby, others will be completely relocated. Keep your eyes open for files that provide clues.
                        <PAGE>
                        <COLOR 00FFFF>Rare legendary weapons</COLOR>

                        Hidden within certain seeds are powerful, one-of-a-kind weapons. These weapons contain powerful memes and unique mechanics.

                        Gun rhymes with fun for a reason.
                        <PAGE>
                        This project wouldn't have been possible without the help of some amazing contributors:

                        - <COL FILE>7rayD</COL>
                        - <COL FILE>MightKusKus</COL>
                        - <COL FILE>Afkkun</COL>
                        - <COL FILE>Shinypockets</COL>
                        - <COL FILE>404runnotfound</COL>
                        <PAGE>
                        I hope this randomizer continues to surprise, challenge, and entertain you for many runs to come.

                        Thank you for playing!
                        IntelOrca
                        """
                });
            }

            void PlaceFileGimmick(FilePlacement placement)
            {
                var contextId = randomizer.FlagService.AllocateContextId(1, 1);
                var transform = new Transform
                {
                    Position = new Vector3(placement.X, placement.Y, placement.Z),
                    Eular = new EulerAngles(placement.Yaw, placement.Pitch, placement.Roll),
                    Scale = Vector3.One
                };

                var gimmick = randomizer.GetService<GimmickTemplate>().Get("Biorand_Document").Clone();
                gimmick = gimmick.AddOrUpdateComponent(transform.ToComponent(randomizer.FileRepository));
                gimmick = gimmick.WithGimmickContextId(contextId);

                var gmReadFile = gimmick.FindComponent("chainsaw.GmReadFile")!;
                gmReadFile = gmReadFile.Set("_Userdata", new RszUserDataNode(
                    randomizer.FileRepository.TypeRepository.FromName("chainsaw.DetailSearchFileUserdata")!,
                    $"_Chainsaw/LevelDesign/Prefab/ReadFile/File_{placement.Id:000}/File_{placement.Id:000}_00_FileUserdata.user"));
                gimmick = gimmick.AddOrUpdateComponent(gmReadFile);

                var area = randomizer.AreaService.FindBestArea(AreaKind.Gimmicks, placement.Stage);
                area.Scene = area.Scene.Add(gimmick);
                area.GimmickSaveData.Add(new GimmickSaveDataTable.Data()
                {
                    ID = contextId,
                    Save = new GimmickContext.SaveData()
                    {
                        Attr = [0, 0, 0, 0]
                    },
                    Static = new chainsaw.GmContextReadFile.StaticDataReadFile()
                    {
                        Position = transform.Position,
                        DocID = placement.Id,
                        Stage = placement.Stage
                    },
                    ContextType = "chainsaw.GmContextReadFile"
                });
            }

            void BuildFile(FilePlacement placement)
            {
                // Replace text
                var msgPath = $"natives/stm/_chainsaw/message/mes_main_file/ch_mes_main_file_{placement.Id:000}.msg.22";
                var msgFile = randomizer.FileRepository.GetMsgFile(msgPath).ToBuilder();
                var titleGuid = SetContent(msgFile, placement.Id, placement.Content, out var numPages);
                randomizer.FileRepository.SetMsgFile(msgPath, msgFile.Build());

                // Update metadata
                randomizer.FileRepository.ModifyUserFile<chainsaw.FileSettingUserdata>("natives/stm/_chainsaw/appsystem/ui/userdata/filesettinguserdata.user.2", root =>
                {
                    var template = root._Datas[placement.TemplateId];

                    var index = root._Datas.FindIndex(x => x._FileID == placement.Id);
                    root._Datas[index] = new FileSettingUserdata.Data()
                    {
                        _Enable = true,
                        _FileID = placement.Id,
                        _LocationType = 1,
                        _MsgID = titleGuid,
                        _EachPage = Enumerable.Range(0, numPages).Select(x => new FileSettingUserdata.EachPage() { _BackTextureID = template._EachPage[0]._BackTextureID }).ToList()
                    };
                    return root;
                });

                // DetailSerarchFileUserdata
                {
                    var sourcePath = GetDetailSearchFileUserdataPath(placement.TemplateId);
                    var targetPath = GetDetailSearchFileUserdataPath(placement.Id);
                    var userDataFile = randomizer.FileRepository.GetUserFile(sourcePath).ToBuilder(randomizer.FileRepository.TypeRepository);
                    var userData = RszSerializer.Deserialize<chainsaw.DetailSearchFileUserdata>(userDataFile.Objects[0])!;
                    userData._ID = placement.Id;
                    userDataFile.Objects =
                    [
                        randomizer.FileRepository.TypeRepository.Serialize(userData)
                    ];
                    randomizer.FileRepository.SetUserFile(targetPath, userDataFile.Build());
                }
            }

            static Guid SetContent(MsgFile.Builder file, int id, string content, out int numPages)
            {
                var titleGuid = file.FindMessage($"CH_Mes_Main_File_{id:000}_00")?.Guid ?? Guid.NewGuid();
                file.Attributes.Clear();
                file.Messages.Clear();

                var pages = content.Trim().Split("<PAGE>").Append("<END>").ToArray();
                for (var i = 0; i < pages.Length; i++)
                {
                    var name = $"CH_Mes_Main_File_{id:000}_{i:00}";
                    var guid = i == 0 ? titleGuid : name.GetGuidHash();
                    file.Create(guid, name, pages[i].Trim());
                }
                numPages = pages.Length - 1;
                return titleGuid;
            }

            static string GetDetailSearchFileUserdataPath(int id) => $"natives/stm/_chainsaw/leveldesign/prefab/readfile/file_{id:000}/file_{id:000}_00_fileuserdata.user.2";
        }
    }
}
