// sf-mod-build check [sfmod.json]: runs the release checker (sf-mod-check, called sfmodcheck before its rename) on the
// mod's zip: <checker> release "<zip>" [--data "<game>\Data"] [--masters-dir "<folder>"]... <check.args>. The checker is --checker, else
// check.checker in sfmod.json, else sf-mod-check or sfmodcheck on PATH. --data is added when the game is known and
// check.args doesn't give it, so a Game Pass or other non-default install is checked against its own Data folder.
// Exit: the checker's own code (0 OK, 1 FAIL, 2 it couldn't run). No checker: a WARNING and exit 0, unless
// --require-check or check.required is set (then exit 2).
// check.movedRefs (0.9.0): each zip is also compared with an older build of it (MovedRefs.cs finds it) with
// --moved-since <older zip>; a release adds --moved-as-problem, so a moved reference fails it, and a spike gets a
// WARNING for the test notes. No older build: a WARNING, and the zip is checked without the comparison.
namespace SfModBuild;

internal static class Check
{
    public const string Usage =
        "usage: sf-mod-build check [<sfmod.json or its folder>] [--game <game folder>] [--checker <exe>] [--masters-dir <folder>]... [--require-check] [--verbose] [--log <file>]\n" +
        "  runs sf-mod-check (or sfmodcheck) release on the mod's zip (on each zip for a mod with parts, a part's zip\n" +
        "  with --masters-dir <dist> added); without a checker this is a WARNING,\n" +
        "  or a failure with --require-check (or \"check\": { \"required\": true } in sfmod.json);\n" +
        "  --masters-dir (can be given more than once) is passed to the checker, for a master that isn't in the Data folder;\n" +
        "  with \"check\": { \"movedRefs\": true } it also compares each zip with its older build in the zip folder for\n" +
        "  moved persistent references: a spike (spike in the zip's name) with the newest older build, a WARNING for the\n" +
        "  test notes; a release with the newest older release, and a move fails it; a part's zip with the same part\n" +
        "  at the version of the main zip's older build; this needs sf-mod-check 0.31.0 or later";

    public static readonly ArgSpec Spec = new(new[] { "--game", "--checker", "--masters-dir" }, new[] { "--require-check" }, MaxPositionals: 1, Repeatable: new[] { "--masters-dir" });

    /// <summary>The --masters-dir folders as full paths, or null (with the RESULT line printed) when one isn't a folder.</summary>
    public static List<string>? MastersDirs(ParsedArgs p, TextWriter stdout, string cannot = "CANNOT CHECK")
    {
        var dirs = new List<string>();
        foreach (var given in p.GetAll("--masters-dir"))
        {
            string full;
            try { full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(given.Trim().Trim('"'))); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            {
                stdout.WriteLine($"RESULT: {cannot} (--masters-dir \"{given}\" isn't a usable folder path: {e.Message}. Fix: give the folder that holds the master plugin).");
                return null;
            }
            if (!Directory.Exists(full))
            {
                stdout.WriteLine($"RESULT: {cannot} (--masters-dir {full} isn't a folder. Fix: give the folder that holds the master plugin).");
                return null;
            }
            dirs.Add(full);
        }
        return dirs;
    }

    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(15);

    public static int Run(ParsedArgs p, IHostEnv env, TextWriter stdout)
    {
        var project = Common.LoadProject(p, stdout, "CANNOT CHECK");
        if (project == null) return ExitCodes.BadInput;
        var required = p.Has("--require-check") || project.CheckRequired;
        var masters = MastersDirs(p, stdout);
        if (masters == null) return ExitCodes.BadInput;

        string? checker;
        if (p.Get("--checker") is { } given)
        {
            try { checker = Path.GetFullPath(given.Trim().Trim('"')); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            {
                stdout.WriteLine($"RESULT: CANNOT CHECK (--checker \"{given}\" isn't a usable file path: {e.Message}. Fix: give the full path of sf-mod-check.exe or sfmodcheck.exe).");
                return ExitCodes.BadInput;
            }
            if (!File.Exists(checker))
            {
                stdout.WriteLine($"RESULT: CANNOT CHECK (--checker {checker} isn't there. Fix: give the full path of sf-mod-check.exe or sfmodcheck.exe).");
                return ExitCodes.BadInput;
            }
        }
        else checker = project.Checker ?? PathSearch.Find(env, "sf-mod-check", "sfmodcheck");

        if (checker == null)
        {
            if (required)
            {
                stdout.WriteLine($"RESULT: CANNOT CHECK (no checker was found, and a check is required{(project.CheckRequired ? $" by check.required in {project.File}" : " by --require-check")}. Fix: {Doctor.CheckerHowTo})");
                return ExitCodes.BadInput;
            }
            stdout.WriteLine($"WARNING  the zip wasn't checked: sf-mod-check (or sfmodcheck) isn't on PATH. {Doctor.CheckerHowTo}");
            stdout.WriteLine("RESULT: OK, not checked (no checker)");
            return ExitCodes.Ok;
        }

        var zips = Zip.ZipPaths(project);
        foreach (var z in zips)
            if (!File.Exists(z))
            {
                stdout.WriteLine($"RESULT: CANNOT CHECK (there is no zip at {z}. Fix: run sf-mod-build zip first, or sf-mod-build build).");
                return ExitCodes.BadInput;
            }

        // a part's zip is checked with the main plugin in dist, which a failed or killed plugin step may have left wrong
        if (zips.Count > 1 && Common.Unfinished(project, "check") is { } unfinished)
        {
            stdout.WriteLine($"RESULT: CANNOT CHECK ({unfinished}).");
            return ExitCodes.BadInput;
        }

        var hasData = project.CheckArgs.Any(a => a == "--data" || a.StartsWith("--data=", StringComparison.Ordinal));
        string? data = null;
        if (!hasData)
        {
            var game = Common.FindGame(p.Get("--game"), env, out var error);
            if (game == null && p.Get("--game") != null)
            {
                stdout.WriteLine($"RESULT: CANNOT CHECK ({error})");
                return ExitCodes.BadInput;
            }
            if (game != null) data = Path.Combine(game.Folder, "Data");
            else Log.Write("check: the game wasn't found, so the checker uses its own default Data folder");
        }
        // check.movedRefs: a spike or a release, decided once from the main zip's name (a part zip's name has no spike word)
        var moved = project.CheckMovedRefs;
        if (moved != MovedRefsMode.Off && project.CheckArgs.Any(a => a == "--moved-since" || a.StartsWith("--moved-since=", StringComparison.Ordinal)))
        {
            stdout.WriteLine("note: check.args gives --moved-since, so check.movedRefs doesn't look for an older build");
            moved = MovedRefsMode.Off;
        }
        var spike = moved == MovedRefsMode.Spike || (moved == MovedRefsMode.Auto && MovedRefs.IsSpike(Path.GetFileName(zips[0]), project.Name));
        // older builds are told apart by name only, so a spike named like a release passes for one later
        if (moved == MovedRefsMode.Spike && !MovedRefs.IsSpike(Path.GetFileName(zips[0]), project.Name))
            stdout.WriteLine(Common.OneLine($"WARNING  {Path.GetFileName(zips[0])} is checked as a spike (check.movedRefs \"spike\"), but its name has no word spike, so the check of a later release takes it for a release and compares with it, not with the release players have. Fix: put spike in zip.name (\"{{name}}-spike-{{version}}.zip\") and set check.movedRefs to true, or take this zip out of {Path.GetDirectoryName(zips[0])} before the release."));

        // one check per zip, and the worst result counts. A part zip lacks its master (the main plugin), so the
        // checker is also pointed at dist, where the main plugin is
        var worst = ExitCodes.Ok;
        string? mainOlder = null, olderVersion = null;
        for (var n = 0; n < zips.Count; n++)
        {
            var mastersFor = n == 0 ? masters : masters.Append(Path.TrimEndingDirectorySeparator(Path.GetFullPath(project.Dist))).ToList();
            var extra = new List<string>();
            string? older = null;
            if (moved != MovedRefsMode.Off)
            {
                // a part zip's name has no spike word, so it is compared with the part of the main zip's older build
                var want = n > 0 && olderVersion != null ? MovedRefs.PartAt(zips[n], project.Version, olderVersion) : null;
                if (n == 0)
                {
                    older = mainOlder = MovedRefs.FindOlder(zips[n], project.Version, spike, project.Name);
                    olderVersion = older == null ? null : MovedRefs.VersionOf(older, zips[n], project.Version, spike, project.Name);
                }
                else if (want != null)
                {
                    older = File.Exists(want) ? want : null;
                    Log.Write(older != null ? $"check: the older build of {zips[n]} is {older}" : $"check: no {want} for {zips[n]}");
                }
                if (older == null && want != null)
                    stdout.WriteLine(Common.OneLine($"WARNING  moved references weren't checked for {Path.GetFileName(zips[n])}: {Path.GetFileName(mainOlder)}, the older build of the main zip, has no {Path.GetFileName(want)} beside it. Fix: none for a part that is new since then; otherwise put that zip there."));
                else if (older == null)
                    stdout.WriteLine(Common.OneLine($"WARNING  moved references weren't checked for {Path.GetFileName(zips[n])}: there is no older {(spike ? "build" : "release")} of it in {Path.GetDirectoryName(zips[n])} (a zip named like it{(spike && MovedRefs.SpikeTwin(Path.GetFileName(zips[n]), project.Name) != null ? ", or like its release," : "")} with a lower version). Fix: none for a first {(spike ? "build" : "release")}; otherwise put the older zip there, or name it in check.args: \"--moved-since\", \"<older zip>\"."));
                else
                {
                    extra.Add("--moved-since");
                    extra.Add(older);
                    if (!spike) extra.Add("--moved-as-problem");
                    stdout.WriteLine(Common.OneLine($"moved references: comparing {Path.GetFileName(zips[n])} with {Path.GetFileName(older)} ({(spike ? "a spike: a move is a WARNING" : "a release: a move fails the check")})"));
                }
            }
            var code = CheckZip(project, env, stdout, checker, zips[n], data, mastersFor, extra, spike ? older : null);
            if (code != ExitCodes.Ok && (worst == ExitCodes.Ok || code == ExitCodes.BadInput)) worst = code;
        }
        return worst;
    }

    /// <summary>Runs the checker on one zip. spikeOlder: the older build a spike is compared with, so moved references
    /// get the test-notes WARNING.</summary>
    static int CheckZip(SfModProject project, IHostEnv env, TextWriter stdout, string checker, string zip, string? data, List<string> masters, List<string> extra, string? spikeOlder)
    {
        var line = CommandLine(zip, data, masters.SelectMany(m => new[] { "--masters-dir", m }).Concat(project.CheckArgs).Concat(extra));
        stdout.WriteLine(Common.OneLine($"checking {Path.GetFileName(zip)} with {Path.GetFileName(checker)}"));
        Log.Write(Common.OneLine($"checker: in {project.Folder}: \"{checker}\" {line}"));
        var r = env.Exec(checker, line, project.Folder, Timeout);
        Log.Write($"checker exit code {r.ExitCode}{(r.Why != null ? $" ({r.Why})" : "")}; output:\n{r.Output.TrimEnd()}");
        if (r.Why != null)
        {
            stdout.WriteLine(Common.OneLine($"RESULT: CANNOT CHECK ({checker} couldn't be run: {r.Why}). Fix: run it by hand to see why, or give another one with --checker."));
            return ExitCodes.BadInput;
        }
        if (r.ExitCode == 0)
        {
            // its findings (warnings, notes) and its own RESULT line
            foreach (var l in Common.LastLines(r.Output, int.MaxValue).Where(l => !l.StartsWith("log: ", StringComparison.Ordinal)))
                stdout.WriteLine($"         {l}");
            if (spikeOlder != null && MovedRefs.CountMoved(r.Output) is var count and > 0)
            {
                var older = Path.GetFileName(spikeOlder);
                stdout.WriteLine(Common.OneLine($"WARNING  {count} persistent reference{(count == 1 ? "" : "s")} moved since {older} (the moved-ref lines above). For the test notes: a save made with {older} or an earlier build keeps {(count == 1 ? "its old place" : "their old places")}, so test {Path.GetFileName(zip)} on a save made before the mod was ever installed. Before a release, give {(count == 1 ? "it a new FormID" : "each a new FormID")}."));
            }
            stdout.WriteLine(r.Incomplete
                ? $"RESULT: OK, {Path.GetFileName(zip)} passed the release check (exit code 0), but the checker's output was cut short, so some of its findings may be missing above. Run the checker by hand to see them all."
                : $"RESULT: OK, {Path.GetFileName(zip)} passed the release check");
            return ExitCodes.Ok;
        }
        Common.ShowLastLines(stdout, r.Output, 30);
        if (r.ExitCode == ExitCodes.BadInput)
        {
            // --moved-since came with sf-mod-check 0.31.0; an older checker refuses it as an unknown option
            var movedHint = extra.Contains("--moved-since") ? "; check.movedRefs needs sf-mod-check 0.31.0 or later" : "";
            stdout.WriteLine($"RESULT: CANNOT CHECK (the checker couldn't run, exit code 2; see its message above). Fix: what it says{movedHint}, then run again.");
            return ExitCodes.BadInput;
        }
        stdout.WriteLine($"RESULT: FAILED, {Path.GetFileName(zip)} didn't pass the release check (exit code {r.ExitCode}). Fix: the PROBLEM lines above, then build again.");
        return ExitCodes.Failed;
    }

    /// <summary>release "&lt;zip&gt;" [--data "&lt;Data&gt;"] &lt;args&gt;, each quoted as needed. The moved-reference options
    /// (check.movedRefs) come last.</summary>
    public static string CommandLine(string zip, string? data, IEnumerable<string> args)
    {
        var line = $"release {Common.Quote(zip)}";
        if (data != null) line += $" --data {Common.Quote(Path.TrimEndingDirectorySeparator(Path.GetFullPath(data)))}";
        foreach (var a in args) line += " " + Common.Quote(a);
        return line;
    }
}
