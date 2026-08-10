using System.ComponentModel;
using Spectre.Console;
using Spectre.Console.Cli;

namespace IntelOrca.Biohazard.BioRand.RE4R.Commands
{
    // AP fork: exports GameObject GUID -> world position for the Leon campaign scene
    // files. See ItemPositionExport.
    internal sealed class DumpItemPositionsCommand : Command<DumpItemPositionsCommand.Settings>
    {
        public sealed class Settings : CommandSettings
        {
            [CommandOption("-i|--input")]
            [Description("Path to the vanilla game folder or input pak")]
            public string? InputPath { get; init; }

            [CommandOption("-o|--output")]
            [Description("Output JSON file path")]
            public string? OutputPath { get; init; }
        }

        public override ValidationResult Validate(CommandContext context, Settings settings)
        {
            if (settings.InputPath == null)
                return ValidationResult.Error("Input path not specified");
            if (settings.OutputPath == null)
                return ValidationResult.Error("Output path not specified");
            return base.Validate(context, settings);
        }

        public override int Execute(CommandContext context, Settings settings)
        {
            var json = ItemPositionExport.DumpJson(settings.InputPath!);
            File.WriteAllText(settings.OutputPath!, json);
            Console.WriteLine($"Wrote {settings.OutputPath}");
            return 0;
        }
    }
}
