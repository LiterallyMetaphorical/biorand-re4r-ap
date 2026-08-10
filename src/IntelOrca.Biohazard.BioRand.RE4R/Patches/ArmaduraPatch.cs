using IntelOrca.Biohazard.REE.Rsz;

namespace IntelOrca.Biohazard.BioRand.RE4R.Patches
{
    internal class ArmaduraPatch(IPatchContext context) : IPatch
    {
        public void Apply()
        {
            // Player-visible option (enemy behavior change); default ON preserves the
            // long-standing always-applied behavior. Part of the 2026-07-29
            // sweep giving every built-in patch a switch (AP_MODE_PATCHES_AUDIT.md).
            if (!context.ExportingMod && !context.GetConfigOption("armadura-bridges", true))
                return;

            // Allow Armadura to cross bridges
            context.ModifyUserFile("natives/stm/_chainsaw/appsystem/character/ch1d6z0/userdata/ch1d6z0configuration.user.2", root =>
            {
                return root
                    .Set("_SuspensionBridgeDetectorConfiguration.isEnable", true);
            });
        }
    }
}
