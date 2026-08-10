namespace IntelOrca.Biohazard.BioRand.RE4R.Patches
{
    /// <summary>
    /// Changes the title screen logo from RESIDENT EVIL/BIOHAZARD 4 to BIORAND.
    /// </summary>
    /// <param name="context"></param>
    internal class BiorandTitlePatch(IPatchContext context) : IPatch
    {
        public void Apply()
        {
            // Player-visible option (title-screen branding); default ON preserves the
            // long-standing always-applied behavior. Part of the 2026-07-29
            // sweep giving every built-in patch a switch (AP_MODE_PATCHES_AUDIT.md).
            if (!context.ExportingMod && !context.GetConfigOption("biorand-title", true))
                return;

            context.ApplyOverlay(context.GetSupplementFile("biorand_title.zip")!);
        }
    }
}
