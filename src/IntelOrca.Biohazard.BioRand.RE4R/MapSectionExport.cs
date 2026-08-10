using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using IntelOrca.Biohazard.REE.Messages;
using IntelOrca.Biohazard.REE.Package;
using IntelOrca.Biohazard.REE.Rsz;

namespace IntelOrca.Biohazard.BioRand.RE4R
{
    /// <summary>
    /// AP fork: dumps the in-game map tables (sections, points, gimmick icons - the data the
    /// pause map is built from) plus the map-name message strings, as JSON. Consumed by the
    /// APworld's data_parser.py to translate (stage, position) -> player-facing section names.
    /// Generic RSZ-tree dump: no typed schema assumptions; read-only with respect to game data.
    /// </summary>
    public static class MapSectionExport
    {
        private const string TableFolder = "natives/stm/_chainsaw/leveldesign/table/map/";

        private static readonly string[] g_msgPaths =
        [
            "natives/stm/_chainsaw/message/mes_main_sys/ch_mes_main_sys_mapname.msg.22",
            "natives/stm/_chainsaw/message/mes_main_sys/ch_mes_main_sys_map.msg.22",
            "natives/stm/_chainsaw/message/mes_develop_misc/ch_mes_develop_sys_map.msg.22",
        ];

        public static string DumpJson(string gamePath)
        {
            var pak = new RePakCollection(gamePath);
            var repo = Re4rTypeRepository.FromVersion(6);

            var files = new SortedDictionary<string, object?>();
            var extraPaths = new[]
            {
                "natives/stm/_chainsaw/appsystem/ui/userdata/mapchaptermapsceneuserdata.user.2",
                "natives/stm/_chainsaw/appsystem/environment/stagespacemappingtable/loc4x_stagespacemapping.user.2",
                "natives/stm/_chainsaw/appsystem/environment/stagespacemappingtable/loc5x_stagespacemapping.user.2",
                "natives/stm/_chainsaw/appsystem/environment/stagespacemappingtable/loc6x_stagespacemapping.user.2",
            };
            var mapTablePaths = Re4rRandomizer.GetDefaultPakList().Entries
                .Where(x => x.StartsWith(TableFolder, StringComparison.OrdinalIgnoreCase))
                .Where(x => x.Contains(".user.", StringComparison.OrdinalIgnoreCase))
                .Concat(extraPaths);
            foreach (var path in mapTablePaths)
            {
                try
                {
                    var data = pak.GetEntryData(path);
                    if (data == null)
                    {
                        files[path] = "<not found>";
                        continue;
                    }

                    var userFile = new UserFile(data);
                    var roots = userFile.GetObjects(repo);
                    files[path] = roots.Select(ToPlain).ToArray();
                }
                catch (Exception ex)
                {
                    files[path] = $"<error: {ex.Message}>";
                }
            }

            var messages = new SortedDictionary<string, object>();
            foreach (var msgPath in g_msgPaths)
            {
                var data = pak.GetEntryData(msgPath);
                if (data == null)
                    continue;

                var msgFile = new MsgFile(data);
                var entries = new List<object>();
                var count = msgFile.Count;
                for (var i = 0; i < count; i++)
                {
                    var msg = msgFile.GetMessage(i);
                    entries.Add(new Dictionary<string, object?>
                    {
                        ["guid"] = msg.Guid.ToString(),
                        ["name"] = msg.Name,
                        ["en"] = msg[LanguageId.English],
                    });
                }
                messages[msgPath] = entries;
            }

            var result = new Dictionary<string, object?>
            {
                ["files"] = files,
                ["messages"] = messages,
            };
            return JsonSerializer.Serialize(result, new JsonSerializerOptions
            {
                IncludeFields = true,
                WriteIndented = true,
            });
        }

        private static object? ToPlain(IRszNode? node)
        {
            switch (node)
            {
                case null:
                    return null;
                case RszObjectNode obj:
                {
                    var dict = new Dictionary<string, object?>
                    {
                        ["$type"] = obj.Type.Name,
                    };
                    var fields = obj.Type.Fields;
                    for (var i = 0; i < fields.Length && i < obj.Children.Length; i++)
                    {
                        dict[fields[i].Name] = ToPlain(obj.Children[i]);
                    }
                    return dict;
                }
                case RszArrayNode arr:
                    return arr.Children.Select(ToPlain).ToArray();
                case RszValueNode value:
                    return PlainValue(value);
                default:
                    return $"<node:{node.GetType().Name}>";
            }
        }

        private static object? PlainValue(RszValueNode value)
        {
            try
            {
                var plain = RszSerializer.Deserialize(value);
                return plain switch
                {
                    null => null,
                    string or bool => plain,
                    Guid guid => guid.ToString(),
                    sbyte or byte or short or ushort or int or uint or long or ulong or float or double => plain,
                    _ => JsonFriendly(plain),
                };
            }
            catch
            {
                return $"<raw:{Convert.ToHexString(value.Data.Span)}>";
            }
        }

        private static object JsonFriendly(object value)
        {
            // Structs like vec3/Range serialize member-wise via reflection.
            var type = value.GetType();
            var dict = new Dictionary<string, object?> { ["$vtype"] = type.Name };
            foreach (var field in type.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                dict[field.Name] = Convert.ToString(field.GetValue(value), System.Globalization.CultureInfo.InvariantCulture);
            }
            foreach (var prop in type.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                if (prop.GetIndexParameters().Length == 0)
                    dict[prop.Name] = Convert.ToString(prop.GetValue(value), System.Globalization.CultureInfo.InvariantCulture);
            }
            return dict;
        }
    }
}
