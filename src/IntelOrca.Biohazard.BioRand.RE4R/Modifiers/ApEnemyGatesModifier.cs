using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace IntelOrca.Biohazard.BioRand.RE4R.Modifiers
{
    // The possession-keyed spawn gate's patch-time half: after EnemyModifier
    // rolls the roster, echo the identity of every spawn that landed in a
    // gated class (spawn controller GUID + engine spawn-param component) into
    // ap_enemy_gates.json. The launcher folds that file into the room file
    // and the Lua mod vetoes exactly those spawns at permitSpawn until the
    // gate's AP item is possessed. Vanilla spawns are never listed, so the
    // designed encounters cannot be touched by construction.
    internal class ApEnemyGatesModifier : Modifier
    {
        public override void Apply(ChainsawRandomizer randomizer, RandomizerLogger logger)
        {
            var gatesConfiguration = ApEnemyGatesConfiguration.FromJson(randomizer.RawConfigurationJson);
            if (!gatesConfiguration.Enabled)
                return;

            if (!randomizer.GetConfigOption<bool>("random-enemies"))
            {
                logger.LogLine("ap-enemy-gates present but random-enemies is off; nothing to gate.");
                return;
            }

            logger.Push("AP enemy gates");
            var membersByGate = gatesConfiguration.Gates.ToDictionary(
                g => g,
                g => new HashSet<string>(g.Members));

            var spawnsByGate = gatesConfiguration.Gates.ToDictionary(g => g, _ => new List<object>());
            var orphanCount = 0;
            foreach (var area in randomizer.AreaService.Areas)
            {
                foreach (var spawn in area.Enemies)
                {
                    var classKey = spawn.ChosenClass?.Key;
                    if (classKey == null)
                        continue;

                    var gate = membersByGate.FirstOrDefault(pair => pair.Value.Contains(classKey)).Key;
                    if (gate == null)
                        continue;

                    if (spawn.SpawnController == null)
                    {
                        // An orphan has no controller to veto through; it stays
                        // ungated. Counted loudly: silent coverage loss would
                        // read as "the gate covers everything" when it does not.
                        orphanCount++;
                        continue;
                    }

                    spawnsByGate[gate].Add(new
                    {
                        controller = spawn.SpawnController.Guid.ToString(),
                        component = spawn.ChosenClass!.Kind.ComponentName,
                        @class = classKey,
                        stage = spawn.Enemy.StageID,
                    });
                }
            }

            var payload = new
            {
                gates = gatesConfiguration.Gates.Select(gate => new
                {
                    key = gate.ClassKey,
                    item_id = gate.ItemId,
                    item_name = gate.ItemName,
                    spawns = spawnsByGate[gate],
                }).ToArray(),
                ungated_orphans = orphanCount,
            };

            randomizer.AddLogFile("ap_enemy_gates.json", JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                WriteIndented = true,
            }));

            foreach (var gate in gatesConfiguration.Gates)
            {
                logger.LogLine($"gate '{gate.ClassKey}' ({gate.ItemName}): {spawnsByGate[gate].Count} rolled spawn(s)");
            }
            if (orphanCount > 0)
            {
                logger.LogLine($"{orphanCount} gated-class spawn(s) have no spawn controller and stay ungated.");
            }
            logger.Pop();
        }
    }
}
