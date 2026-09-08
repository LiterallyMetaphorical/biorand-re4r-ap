using System;
using System.Collections.Generic;
using System.Numerics;
using IntelOrca.Biohazard.BioRand.RE4R.Extensions;
using IntelOrca.Biohazard.BioRand.RE4R.Services;
using IntelOrca.Biohazard.REE.Rsz;

namespace IntelOrca.Biohazard.BioRand.RE4R.Modifiers
{
    internal class ApTypewriterModifier : Modifier
    {
        private readonly record struct Placement(
            int Stage, float X, float Y, float Z, float Yaw, float Pitch = 0f, float Roll = 0f);

        // QoL save desks for Archipelago seeds. Placed HERE and not through
        // gimmicks.csv deliberately: GimmickPlaceModifier skips every extra
        // gimmick in Mode 1 to keep that world vanilla-reading, and these are
        // accessibility furniture that belongs in every AP mode (Cam,
        // 2026-08-24). Future desks (Lakeside Settlement, Fish Farm, Docks,
        // ...) are one line each; a desk that should also be a warp anchor
        // needs a warp.csv row on the mod side as well.
        private static readonly Placement[] Placements =
        [
            // Cam's Gimmick Nudger bake, round 11 live 2026-08-24. Bake
            // euler angles in CANONICAL form (yaw as intended, pitch small,
            // roll 0): the nudger's decoder shows the twin triple
            // (180-yaw, pitch-180, roll-180) for any yaw outside +-90 - same
            // rotation, different numbers - so logged triples with a big
            // pitch/roll pair get canonicalized before landing here.
            //
            // ROTATION CAVEATS (live rounds 9-16). Non-yaw rotation makes
            // the engine place the interact volume and the mesh around
            // DIFFERENT pivots, so prompt and mesh drift apart - settle
            // rotation FIRST, then do the last position pass. Axis map at
            // yaw 90, proven by the two-object test: PITCH tilts nose-down
            // (and tips a flat page up from its short edge); ROLL tilts
            // around the long edge.
            // Rotation dial-in live 2026-08-24. Pitch/roll are anchored to
            // WORLD axes, not the object (proven when a 15-degree yaw turn
            // re-read the nose tilt as a side lean): after any yaw change,
            // re-mix the tilt by rotating the (pitch, roll) vector through
            // the yaw delta. These values are (25, -10) at yaw 90 re-mixed
            // for yaw 105.
            new(Stage: 40501, X: -258.000f, Y: 6.400f, Z: 33.300f, Yaw: 105f, Pitch: 26.7f, Roll: -3.2f),
        ];

        public override void Apply(ChainsawRandomizer randomizer, RandomizerLogger logger)
        {
            if (!randomizer.ApManifestConfiguration.Enabled)
                return;
            // The placements are Leon-campaign spots, and this modifier runs
            // for both campaigns.
            if (randomizer.Campaign != Campaign.Leon)
                return;

            for (var index = 0; index < Placements.Length; index++)
            {
                AddTypewriter(randomizer, logger, Placements[index], index);
            }
        }

        private static void AddTypewriter(
            ChainsawRandomizer randomizer, RandomizerLogger logger, Placement placement, int index)
        {
            var rng = randomizer.GetRng("modifier/ap_typewriter", index);
            var contextId = randomizer.FlagService.AllocateContextId(5, 1, 50_000);

            var gimmick = CloneWithFreshGuids(randomizer, "Biorand_Typewriter", rng)
                .WithName($"AP_Typewriter_{index}");
            gimmick = gimmick.WithGimmickContextId(contextId);

            var transform = new Transform
            {
                Position = new Vector3(placement.X, placement.Y, placement.Z),
                Eular = new EulerAngles(placement.Yaw, placement.Pitch, placement.Roll),
                Scale = Vector3.One
            };
            gimmick = gimmick.AddOrUpdateComponent(transform.ToComponent(randomizer.FileRepository));

            var area = randomizer.AreaService.FindBestArea(AreaKind.Gimmicks, placement.Stage);
            area.Scene = area.Scene.Add(gimmick);
            area.GimmickSaveData.AddBasic("", contextId);
            randomizer.AreaService.AddGuidToArea(gimmick.Guid, area);
            logger.LogLine(
                area.Path, gimmick.Guid, gimmick.Name,
                placement.Stage, placement.X, placement.Y, placement.Z);
        }

        // Same shape as GimmickPlaceModifier's template clone: every child
        // gets a fresh guid so a second desk from this template cannot
        // collide with the first, and internal references follow the map.
        private static RszGameObject CloneWithFreshGuids(
            ChainsawRandomizer randomizer, string kind, Rng rng)
        {
            var map = new Dictionary<Guid, Guid>();
            var root = randomizer.GetService<GimmickTemplate>()
                .Get(kind)
                .VisitGameObjects(gameObject =>
                {
                    var newGuid = rng.NextGuid();
                    map[gameObject.Guid] = newGuid;
                    return gameObject.WithGuid(newGuid);
                });

            return root.Visit(node =>
            {
                if (node is RszValueNode valueNode && valueNode.Type == RszFieldType.GameObjectRef)
                {
                    var refGuid = valueNode.Get<Guid>();
                    if (map.TryGetValue(refGuid, out var newGuid))
                    {
                        return RszSerializer.Serialize(RszFieldType.GameObjectRef, newGuid);
                    }
                }

                return node;
            });
        }
    }
}
