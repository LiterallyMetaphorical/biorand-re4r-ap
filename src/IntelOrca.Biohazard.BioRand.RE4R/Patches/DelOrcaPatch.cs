using System;

namespace IntelOrca.Biohazard.BioRand.RE4R.Patches
{
    [ExportMod(
        FileName = "delorca",
        Name = "Del Orca",
        Description = "Changes Del Lago to Del Orca.",
        Version = "1.0",
        Author = "MightKusKus")]
    internal class DelOrcaPatch(IPatchContext context) : IPatch
    {
        public void Apply()
        {
            // Upstream ships this easter egg UNGATED, so every generated world
            // quietly swapped Del Lago for the orca (nobody reached the lake in
            // AP testing until 2026-07-29). Cosmetic and kind of funny, but the
            // player decides: off unless the config opts in (same pattern as
            // AutoBoltThrowerPatch; the standalone mod-export path keeps it).
            if (!context.ExportingMod && !context.GetConfigOption("del-orca", false))
                return;

            context.ApplyOverlay(context.GetSupplementFile("delorca.zip")
                ?? throw new Exception("delorca.zip not found"));
        }
    }
}
