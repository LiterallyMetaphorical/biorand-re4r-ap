using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using IntelOrca.Biohazard.REE.Package;
using IntelOrca.Biohazard.REE.Rsz;

namespace IntelOrca.Biohazard.BioRand.RE4R
{
    /// <summary>
    /// AP fork: dumps every GameObject GUID -> world position from the Leon campaign
    /// scene files (areas.json: general + items + gimmicks). items.csv carries 0,0,0
    /// for all GUID-backed placement rows, so this is the source of truth for where
    /// AP check locations physically are (section naming + world markers).
    /// World position is approximated by summing via.Transform positions up the
    /// GameObject parent chain (parent rotation/scale ignored - item placements
    /// are not nested under rotated parents in practice).
    /// </summary>
    public static class ItemPositionExport
    {
        // Leon campaign scenes plus Separate Ways: the AP items.csv includes rows
        // whose GameObjects only exist in _anotherorder scenes (BioRand imports
        // those placements into the Leon campaign, e.g. "SW - ..." rows).
        private static readonly string[] g_scenePrefixes =
        [
            "natives/stm/_chainsaw/leveldesign/",
            "natives/stm/_chainsaw/environment/scene/gimmick/",
            "natives/stm/_anotherorder/leveldesign/",
            "natives/stm/_anotherorder/environment/scene/gimmick/",
        ];

        public static string DumpJson(string gamePath)
        {
            var pak = new RePakCollection(gamePath);
            var repo = Re4rTypeRepository.FromVersion(6);
            var scenePaths = Re4rRandomizer.GetDefaultPakList().Entries
                .Where(x => g_scenePrefixes.Any(prefix => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                .Where(x => x.Contains(".scn.", StringComparison.OrdinalIgnoreCase));

            var positions = new SortedDictionary<string, object>(StringComparer.Ordinal);
            var errors = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var fileCount = 0;
            foreach (var path in scenePaths)
            {
                if (string.IsNullOrEmpty(path))
                    continue;

                try
                {
                    var data = pak.GetEntryData(path);
                    if (data == null)
                    {
                        errors[path] = "not found in pak";
                        continue;
                    }

                    var scene = new ScnFile(20, data).ReadScene(repo);
                    fileCount++;
                    foreach (var child in scene.Children)
                    {
                        Walk(child, Vector3.Zero, path, positions);
                    }
                }
                catch (Exception ex)
                {
                    errors[path] = ex.Message;
                }
            }

            var result = new Dictionary<string, object?>
            {
                ["file_count"] = fileCount,
                ["guid_count"] = positions.Count,
                ["positions"] = positions,
                ["errors"] = errors,
            };
            return JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        }

        private static void Walk(object node, Vector3 parentPosition, string path, SortedDictionary<string, object> positions)
        {
            switch (node)
            {
                case RszGameObject gameObject:
                {
                    var position = parentPosition + GetLocalPosition(gameObject);
                    var key = gameObject.Guid.ToString().ToLowerInvariant();
                    if (!positions.ContainsKey(key))
                    {
                        positions[key] = new Dictionary<string, object>
                        {
                            ["x"] = Math.Round(position.X, 3),
                            ["y"] = Math.Round(position.Y, 3),
                            ["z"] = Math.Round(position.Z, 3),
                            ["name"] = gameObject.Name ?? "",
                            ["file"] = path,
                        };
                    }
                    foreach (var child in gameObject.Children)
                    {
                        Walk(child, position, path, positions);
                    }
                    break;
                }
                case IRszSceneNode sceneNode:
                {
                    // Folders carry no transform; pass the parent position through.
                    foreach (var child in sceneNode.Children)
                    {
                        Walk(child, parentPosition, path, positions);
                    }
                    break;
                }
            }
        }

        private static Vector3 GetLocalPosition(RszGameObject gameObject)
        {
            try
            {
                var transform = gameObject.FindComponent("via.Transform");
                if (transform == null || transform.Children.Length == 0)
                    return Vector3.Zero;

                if (transform.Children[0] is RszValueNode valueNode)
                {
                    var value = RszSerializer.Deserialize(valueNode);
                    if (value is Vector3 vector)
                        return vector;
                    if (value is Vector4 vector4)
                        return new Vector3(vector4.X, vector4.Y, vector4.Z);
                }
            }
            catch
            {
                // Fall through: treat unreadable transforms as origin.
            }
            return Vector3.Zero;
        }
    }
}
