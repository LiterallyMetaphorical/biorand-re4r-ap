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

                        Welcome to Resident Evil 4 in Archipelago. Your item pickups are now checks: collecting one sends an item to another player in the multiworld, and their finds send items to you - weapons, herbs, key items, anything.

                        Items belonging to other players appear in the world as the Archipelago logo. Grab them like any other pickup; they go to their owner, not into your inventory.
                        <PAGE>
                        <COLOR 00FFFF>Finding your checks</COLOR>

                        Unchecked spots show a floating [AP] Marker with the distance, the chapter it belongs to, and how far above or below you it is.

                        The Guidance tab turns Markers on or off, sets how far away they appear, and can make them more detailed - up to naming the item you would be finding.

                        The on-screen header always shows your area and how many checks you have found there.
                        <PAGE>
                        <COLOR 00FFFF>When you get stuck</COLOR>

                        Press Insert at any time to open the Archipelago window (this is REFramework's menu key).

                        The Checklist tab lists every save point with how many checks are still waiting near it, and warps you there once you have visited it. The Hints tab spends hint points to reveal where an item is.

                        Something's Wrong has recovery tools if a check refuses to send. Waiting on another player is normal in a multiworld: your next key item may be in someone else's game.
                        <PAGE>
                        <COLOR 00FFFF>Credits</COLOR>

                        - The Archipelago project and its contributors, for the multiworld framework, protocol, and server.
                        - praydog, for REFramework, the in-game scripting foundation.
                        - black-sliver, for the Archipelago client binding (lua-apclientpp).
                        - <COL FILE>CriminalENT</COL>, for the in-game repack and model swap that placed the Archipelago logo in the game.
                        - <COL FILE>snowzzrra</COL>, for the Linux release.
                        - chenstack, for Item Adder and Item Indicator, the foundations for multiworld item injection and the in-world Markers.
                        - JumperDenfer, for the RE4 Warp Mod, the foundation for the typewriter warp system.
                        - The Resident Evil modding community, for the tools and knowledge that made the world patches possible.
                        <PAGE>
                        <COLOR 00FFFF>The world patcher: BioRand</COLOR>

                        Your seed's item placements are built by a fork of BioRand, by <COL FILE>IntelOrca</COL>, with contributions from:

                        - <COL FILE>7rayD</COL>
                        - <COL FILE>MightKusKus</COL>
                        - <COL FILE>Afkkun</COL>
                        - <COL FILE>Shinypockets</COL>
                        - <COL FILE>404runnotfound</COL>

                        Thank you for playing!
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
