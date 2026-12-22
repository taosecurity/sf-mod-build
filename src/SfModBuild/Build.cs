// sf-mod-build build [sfmod.json]: the whole build in order: compile, plugin, voice (with a voice section), pack, zip, check. It stops at the first
// step that doesn't exit 0 and returns that step's exit code. One RESULT line at the end names the step that stopped
// it, or says the build is done.
namespace SfModBuild;

internal static class Build
{
    public const string Usage =
        "usage: sf-mod-build build [<sfmod.json or its folder>] [--game <game folder>] [--checker <exe>] [--masters-dir <folder>]... [--wwise <folder>] [--vgmstream <folder>] [--source-date <time>] [--require-check] [--verbose] [--log <file>]\n" +
        "  compile, plugin, voice (only with a voice section in sfmod.json), pack, zip and check in order; stops at the first step that fails\n" +
        "  the plugin step shows BuildKit's gap check result (--verbose shows the builder's other lines)\n" +
        "  the check step checks the PC zip (each zip, for a mod with parts); the Creations check runs on the creationsOut folder (default creations-out), or on each plugin's folder in it when a part has archives (a part's with --masters-dir <dist>, where its master is): sf-mod-check release <folder> --profile creations";

    public static readonly ArgSpec Spec = new(Check.Spec.ValueOptions.Append("--wwise").Append("--vgmstream").Append("--source-date").ToArray(), Check.Spec.Flags, Check.Spec.MaxPositionals, Check.Spec.Repeatable);

    public static int Run(ParsedArgs p, IHostEnv env, TextWriter stdout)
    {
        // a wrong --masters-dir stops the build before it starts, not after the zip is made
        if (Check.MastersDirs(p, stdout, "CANNOT BUILD") == null) return ExitCodes.BadInput;
        var hasVoice = Common.LoadProject(p, TextWriter.Null, "")?.Voice != null;
        var steps = new List<(string Name, Func<ParsedArgs, IHostEnv, TextWriter, int> Run)>
        {
            ("compile", Compile.Run),
            ("plugin", Plugin.Run),
        };
        if (hasVoice) steps.Add(("voice", Voice.Run));
        steps.AddRange(new (string, Func<ParsedArgs, IHostEnv, TextWriter, int>)[]
        {
            ("pack", Pack.Run),
            ("zip", Zip.Run),
            ("check", Check.Run),
        });
        List<string> zipPaths = new();
        string? creationsNote = null;
        foreach (var (name, run) in steps)
        {
            stdout.WriteLine($"== {name}");
            Log.Write($"build: step {name}");
            var code = run(p, env, stdout);
            Log.Write($"build: step {name} exit code {code}");
            if (code != ExitCodes.Ok)
            {
                stdout.WriteLine($"RESULT: BUILD STOPPED at {name} (exit code {code}; see the {name} RESULT line above)");
                return code;
            }
            if (name == "zip")
            {
                var project = Common.LoadProject(p, TextWriter.Null, "");
                zipPaths = project == null ? new() : Zip.ZipPaths(project);
                if (project is { Xbox: true })
                    creationsNote = project.ArchiveNames.Any()
                        ? $"note: the Creations check runs on the creations-out folder{(project.CreationsSplit ? " of each plugin" : "")}, not on the PC zip, and build does not run it. Run: "
                          + string.Join(" and ", project.CreationsSets.Select((x, i) => $"sf-mod-check release \"{Path.GetFullPath(project.CreationsFolder(x))}\" --profile creations"
                              // a part's folder doesn't hold its master, the main plugin (check does the same for its zip)
                              + (i > 0 ? $" --masters-dir \"{Path.GetFullPath(project.Dist)}\"" : "")))
                        : $"note: this mod has nothing to pack, so no creations-out folder is made; the Creations check runs on the plugin in dist, and build does not run it. Run: sf-mod-check release \"{Path.GetFullPath(project.Dist)}\" --profile creations";
            }
        }
        if (creationsNote != null) stdout.WriteLine(creationsNote);
        stdout.WriteLine(zipPaths.Count > 1 ? $"RESULT: OK, built {zipPaths.Count} zips: {string.Join("; ", zipPaths)}" : $"RESULT: OK, built {(zipPaths.Count == 1 ? zipPaths[0] : "")}");
        return ExitCodes.Ok;
    }
}
