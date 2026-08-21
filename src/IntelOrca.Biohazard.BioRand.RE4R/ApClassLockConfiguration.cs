using System.Collections.Generic;
using System.Text.Json;

namespace IntelOrca.Biohazard.BioRand.RE4R
{
    /// <summary>
    /// The class lock (`ap-class-lock` in the launcher config): at low roster
    /// steps each spawn may only reroll within the class of its VANILLA
    /// occupant, so the campaign's designed threat map survives while enemy
    /// identity shuffles. Exempt classes stay eligible everywhere (the
    /// wandering cow rule).
    ///
    /// The launcher sends its class taxonomy as {class -> member class keys}.
    /// A vanilla spawn's kind maps to a class through the member whose CLASS
    /// key equals the KIND key (the identity classes); synthetic classes that
    /// borrow another kind (brute_hammer rides the villager kind) never form
    /// the mapping, only the allowed sets. Vanilla kinds with no identity
    /// class (designed bosses, NPCs, scripted one-offs) are left unfiltered.
    ///
    /// Parseable without `ap-mode`, like the gates section, so offline census
    /// A/Bs can exercise the whole path with a plain BioRand config.
    /// </summary>
    internal sealed class ApClassLockConfiguration
    {
        public static readonly ApClassLockConfiguration Disabled = new([], [], []);

        private readonly Dictionary<string, string> _classByIdentityKind;
        private readonly Dictionary<string, HashSet<string>> _membersByClass;
        private readonly HashSet<string> _exemptMembers;

        public bool Enabled => _membersByClass.Count > 0;

        private ApClassLockConfiguration(
            Dictionary<string, string> classByIdentityKind,
            Dictionary<string, HashSet<string>> membersByClass,
            HashSet<string> exemptMembers)
        {
            _classByIdentityKind = classByIdentityKind;
            _membersByClass = membersByClass;
            _exemptMembers = exemptMembers;
        }

        /// <summary>
        /// The class keys a spawn with this vanilla kind may reroll into, or
        /// null when the kind has no identity class and must stay unfiltered.
        /// Exempt members are always included.
        /// </summary>
        public HashSet<string>? GetAllowedClassKeys(string vanillaKindKey)
        {
            if (!_classByIdentityKind.TryGetValue(vanillaKindKey, out var classKey))
                return null;

            var allowed = new HashSet<string>(_membersByClass[classKey]);
            allowed.UnionWith(_exemptMembers);
            return allowed;
        }

        public static ApClassLockConfiguration FromJson(string? rawConfigurationJson)
        {
            if (string.IsNullOrWhiteSpace(rawConfigurationJson))
                return Disabled;

            using var document = JsonDocument.Parse(rawConfigurationJson);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("ap-class-lock", out var lockElement))
            {
                return Disabled;
            }

            if (lockElement.ValueKind != JsonValueKind.Object
                || !lockElement.TryGetProperty("classes", out var classesElement)
                || classesElement.ValueKind != JsonValueKind.Object)
            {
                throw new RandomizerUserException("'ap-class-lock' must carry a 'classes' object.");
            }

            var membersByClass = new Dictionary<string, HashSet<string>>();
            var classByIdentityKind = new Dictionary<string, string>();
            foreach (var classProperty in classesElement.EnumerateObject())
            {
                if (classProperty.Value.ValueKind != JsonValueKind.Array)
                    throw new RandomizerUserException($"Class lock class '{classProperty.Name}' must be an array of member keys.");

                var members = new HashSet<string>();
                foreach (var member in classProperty.Value.EnumerateArray())
                {
                    if (member.ValueKind != JsonValueKind.String)
                        throw new RandomizerUserException($"Class lock class '{classProperty.Name}' has a non-string member.");
                    members.Add(member.GetString()!);
                }

                membersByClass[classProperty.Name] = members;
            }

            var exemptMembers = new HashSet<string>();
            if (lockElement.TryGetProperty("exempt", out var exemptElement)
                && exemptElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var exemptClass in exemptElement.EnumerateArray())
                {
                    var exemptKey = exemptClass.GetString();
                    if (exemptKey != null && membersByClass.TryGetValue(exemptKey, out var members))
                    {
                        exemptMembers.UnionWith(members);
                    }
                }
            }

            // The identity mapping is resolved lazily against the enemy class
            // factory the first time a spawn asks; here every member that COULD
            // be an identity is indexed by its own key. FindEnemyKind decides
            // at runtime whether a vanilla kind actually matches one of these.
            foreach (var (classKey, members) in membersByClass)
            {
                foreach (var member in members)
                {
                    classByIdentityKind[member] = classKey;
                }
            }

            return new ApClassLockConfiguration(classByIdentityKind, membersByClass, exemptMembers);
        }
    }
}
