using System.Collections.Generic;
using System.Text.Json;

namespace IntelOrca.Biohazard.BioRand.RE4R
{
    /// <summary>
    /// The possession-keyed spawn gate section (`ap-enemy-gates`) of the launcher
    /// config. Each gate names an enemy CLASS bucket (launcher taxonomy), the
    /// class keys it covers, and the AP item whose possession admits those
    /// spawns at runtime. The fork's job is only to ECHO the gate back with the
    /// identities of the spawns it actually rolled into those classes
    /// (ApEnemyGatesModifier); the runtime veto lives in the Lua mod.
    ///
    /// Deliberately parseable WITHOUT `ap-mode`: the emission is inert data, and
    /// standalone parsing lets the offline census/A-B harnesses exercise the
    /// whole path with a plain BioRand config.
    /// </summary>
    internal sealed class ApEnemyGatesConfiguration
    {
        public static readonly ApEnemyGatesConfiguration Disabled = new([]);

        public IReadOnlyList<ApEnemyGate> Gates { get; }

        public bool Enabled => Gates.Count > 0;

        private ApEnemyGatesConfiguration(IReadOnlyList<ApEnemyGate> gates)
        {
            Gates = gates;
        }

        public static ApEnemyGatesConfiguration FromJson(string? rawConfigurationJson)
        {
            if (string.IsNullOrWhiteSpace(rawConfigurationJson))
                return Disabled;

            using var document = JsonDocument.Parse(rawConfigurationJson);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("ap-enemy-gates", out var gatesElement))
            {
                return Disabled;
            }

            if (gatesElement.ValueKind != JsonValueKind.Object)
                throw new RandomizerUserException("'ap-enemy-gates' must be a JSON object.");

            var gates = new List<ApEnemyGate>();
            foreach (var gateProperty in gatesElement.EnumerateObject())
            {
                var gate = gateProperty.Value;
                if (gate.ValueKind != JsonValueKind.Object)
                    throw new RandomizerUserException($"Enemy gate '{gateProperty.Name}' must be a JSON object.");

                if (!gate.TryGetProperty("members", out var membersElement)
                    || membersElement.ValueKind != JsonValueKind.Array)
                {
                    throw new RandomizerUserException($"Enemy gate '{gateProperty.Name}' must carry a 'members' array of class keys.");
                }

                var members = new List<string>();
                foreach (var member in membersElement.EnumerateArray())
                {
                    if (member.ValueKind != JsonValueKind.String)
                        throw new RandomizerUserException($"Enemy gate '{gateProperty.Name}' has a non-string member.");
                    members.Add(member.GetString()!);
                }

                if (!gate.TryGetProperty("item-id", out var itemIdElement)
                    || !itemIdElement.TryGetInt32(out var itemId))
                {
                    throw new RandomizerUserException($"Enemy gate '{gateProperty.Name}' must carry an integer 'item-id'.");
                }

                var itemName = gate.TryGetProperty("item-name", out var itemNameElement)
                    && itemNameElement.ValueKind == JsonValueKind.String
                        ? itemNameElement.GetString()!
                        : gateProperty.Name;

                gates.Add(new ApEnemyGate(gateProperty.Name, members, itemId, itemName));
            }

            return new ApEnemyGatesConfiguration(gates);
        }
    }

    internal sealed record ApEnemyGate(
        string ClassKey,
        IReadOnlyList<string> Members,
        int ItemId,
        string ItemName);
}
