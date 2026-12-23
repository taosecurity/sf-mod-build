// sf-mod-build compile [sfmod.json]: compiles the mod's Papyrus scripts with the Creation Kit's own compiler, one call
// per script, into <stage>/Scripts (and each part's scripts into <stage>/parts/<part>/Scripts). The game's script sources (needed as imports) are unpacked once from
// Tools/ContentResources.zip into a cache folder per zip version. Never with -release: it strips every Debug.Trace.
// compile --check-only --out <folder> compiles the same scripts into <folder> instead, leaving stage and dist alone.
// Exit 0 when every script compiled, 1 when one failed (the compiler's last lines are shown), 2 bad input or setup.
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace SfModBuild;

/// <summary>One script to compile: the source folder it is in, and its name under it as "Namespace\Name" (no .psc).</summary>
internal sealed record ScriptToCompile(string SourceFolder, string Name)
{
    public string RelativePsc => Name.Replace('\\', Path.DirectorySeparatorChar) + ".psc";
    public string RelativePex => Name.Replace('\\', Path.DirectorySeparatorChar) + ".pex";
}

internal static class Compile
{
    public const string Usage =
        "usage: sf-mod-build compile [<sfmod.json or its folder>] [--game <game folder>] [--check-only --out <folder>] [--verbose] [--log <file>]\n" +
        "  compiles the mod's Papyrus scripts with the Creation Kit's compiler into <stage>/Scripts (stage is emptied first),\n" +
        "  and each part's scripts into <stage>/parts/<part plugin without extension>/Scripts\n" +
        "  --check-only --out <folder>   only check that every script compiles: the .pex files go into <folder>/Scripts\n" +
        "                                (and <folder>/parts/<part>/Scripts); the stage and dist are never touched and\n" +
        "                                <folder> is never emptied. <folder> may not be or hold, or be inside, the stage,\n" +
        "                                dist, creations-out, voice.out, a script source folder or the game's folder\n" +
        "  never with -release: it removes every Debug.Trace, so the mod's log and debug switch would stop working";

    public static readonly ArgSpec Spec = new(new[] { "--game", "--out" }, new[] { "--check-only" }, MaxPositionals: 1);

    public const string FlagsFile = "Starfield_Papyrus_Flags.flg";
    public static readonly TimeSpan PerScriptTimeout = TimeSpan.FromMinutes(5);

    public const string ReleaseReason =
        "sf-mod-build never compiles with -release (or -r): it removes every Debug.Trace call from the scripts, so the " +
        "mod's Papyrus log and its debug switch stop working, and testers' logs show nothing.";

    /// <summary>The reason a compiler option is refused, or null when it is allowed. -release and its short form -r
    /// (with - or /, any case, with or without a value) are refused.</summary>
    public static string? RefusedOption(string token)
    {
        var t = token.Trim().Trim('"');
        return Regex.IsMatch(t, @"^(?:--?|/)(?:release|r)(?:[=:].*)?$", RegexOptions.IgnoreCase) ? ReleaseReason : null;
    }

    /// <summary>Given the command's own arguments, an exit message when one of them asks for -release; else null.
    /// (There is no such option; this says why instead of only "unknown option".)</summary>
    // Only tokens in option position count: the value after --game, --checker or --log, and a path that exists
    // (a project folder at /r on Linux), are never mistaken for -release.
    public static string? ReleaseAsked(IReadOnlyList<string> args, ArgSpec spec)
    {
        var values = new HashSet<string>(spec.ValueOptions.Concat(Args.CommonValues), StringComparer.Ordinal);
        for (var i = 0; i < args.Count; i++)
        {
            // the parser takes the next token as the value only when it isn't another option
            if (values.Contains(args[i]))
            {
                if (i + 1 < args.Count && args[i + 1].Trim().Length > 0 && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) i++;
                continue;
            }
            if (RefusedOption(args[i]) is not { } why) continue;
            if (args[i].StartsWith('/') && !OperatingSystem.IsWindows() && (Directory.Exists(args[i]) || File.Exists(args[i]))) continue;
            return why;
        }
        return null;
    }

    public static int Run(ParsedArgs p, IHostEnv env, TextWriter stdout)
    {
        var checkOnly = p.Has("--check-only");
        var outArg = p.Get("--out");
        if (checkOnly && outArg == null)
        {
            stdout.WriteLine("RESULT: CANNOT COMPILE (--check-only needs --out <folder>, the folder the check's .pex files go to). Fix: add --out with a scratch folder of its own, for example --out .check.");
            return ExitCodes.BadInput;
        }
        if (!checkOnly && outArg != null)
        {
            stdout.WriteLine("RESULT: CANNOT COMPILE (--out is only for --check-only: a normal compile always writes into the stage folder). Fix: add --check-only, or leave out --out.");
            return ExitCodes.BadInput;
        }
        string? checkOut = null;
        if (outArg != null)
            try { checkOut = Common.Full(outArg); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            {
                stdout.WriteLine($"RESULT: CANNOT COMPILE (the --out folder \"{outArg}\" isn't a usable path: {e.Message}).");
                return ExitCodes.BadInput;
            }

        var project = Common.LoadProject(p, stdout, "CANNOT COMPILE");
        if (project == null) return ExitCodes.BadInput;
        var scripts = ScriptList(project);
        if (scripts.Count == 0 && !project.Parts.Any(x => x.Scripts != null))
        {
            stdout.WriteLine("RESULT: OK, nothing to compile (the project has no scripts)");
            return ExitCodes.Ok;
        }

        var game = Common.FindGame(p.Get("--game"), env, out var error);
        if (game == null)
        {
            stdout.WriteLine($"RESULT: CANNOT COMPILE ({error})");
            return ExitCodes.BadInput;
        }
        var compiler = Path.Combine(game.Folder, "Tools", "Papyrus Compiler", "PapyrusCompiler.exe");
        var zip = Path.Combine(game.Folder, "Tools", "ContentResources.zip");
        foreach (var (what, file) in new[] { ("the Papyrus compiler", compiler), ("the script sources zip", zip) })
            if (!File.Exists(file))
            {
                stdout.WriteLine($"RESULT: CANNOT COMPILE ({what} isn't at {file}. {Doctor.CkHowTo})");
                return ExitCodes.BadInput;
            }

        // the mark comes before the first change to disk: the unpack below can fail too
        if (checkOut == null && MarkStage(project, Common.GameFolders(game.Folder, env), stdout) is { } refused) return refused;
        var cacheRoot = VanillaCache.Root(env, out error);
        var vanilla = cacheRoot == null ? null : VanillaCache.Ensure(zip, cacheRoot, out error);
        if (vanilla == null)
        {
            stdout.WriteLine($"RESULT: CANNOT COMPILE ({error})");
            return ExitCodes.BadInput;
        }
        stdout.WriteLine($"game script sources: {vanilla}");
        return CompileAll(project, scripts, compiler, vanilla, env, stdout, game.Folder, checkOut);
    }

    /// <summary>Every script the project names: each .psc in &lt;source&gt;/&lt;namespace&gt;/ (the first source folder
    /// that has that namespace), then scripts.files, each once, sorted by name.</summary>
    public static List<ScriptToCompile> ScriptList(SfModProject project) => ScriptList(project.Scripts);

    /// <summary>The same for one scripts section (the top-level one or a part's); empty for null.</summary>
    public static List<ScriptToCompile> ScriptList(SfModProject.ScriptsSection? s)
    {
        var list = new List<ScriptToCompile>();
        if (s == null) return list;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string source, string name)
        {
            if (seen.Add(name)) list.Add(new ScriptToCompile(source, name));
        }
        foreach (var ns in s.Namespaces)
        {
            var nsPath = ns.Replace('\\', Path.DirectorySeparatorChar);
            var source = s.Sources.FirstOrDefault(x => Directory.Exists(Path.Combine(x, nsPath)));
            if (source == null) continue; // the loader has already refused this
            foreach (var f in Directory.EnumerateFiles(Path.Combine(source, nsPath), "*.psc"))
                Add(source, ns + "\\" + Path.GetFileNameWithoutExtension(f));
        }
        foreach (var name in s.Files)
        {
            var rel = name.Replace('\\', Path.DirectorySeparatorChar) + ".psc";
            var source = s.Sources.FirstOrDefault(x => File.Exists(Path.Combine(x, rel)));
            if (source != null) Add(source, name);
        }
        list.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        return list;
    }

    /// <summary>The compiler's command line for one script:
    /// "NS\Name.psc" -i="own1;own2;vanilla" -f="Starfield_Papyrus_Flags.flg" -o="stage\Scripts" -optimize.
    /// -optimize is left out when optimize is false (scripts.optimize). Extra options are added at the end; -release is
    /// refused (throws) whatever the source.</summary>
    public static string CommandLine(ScriptToCompile script, IEnumerable<string> imports, string output, IEnumerable<string>? extra = null, bool optimize = true)
    {
        var extras = (extra ?? Array.Empty<string>()).ToList();
        foreach (var e in extras)
            if (RefusedOption(e) is { } why) throw new InvalidOperationException($"compiler option \"{e}\": {why}");
        static string Clean(string path)
        {
            var t = Path.TrimEndingDirectorySeparator(path);
            // a quote in a path would break the command line; Windows paths can't hold one anyway
            if (t.Contains('"')) throw new ArgumentException($"the path {t} contains a quote mark, which the compiler's command line can't carry.");
            return t;
        }
        var line = $"\"{Clean(script.RelativePsc)}\" -i=\"{string.Join(";", imports.Select(Clean))}\" -f=\"{FlagsFile}\" -o=\"{Clean(output)}\"" + (optimize ? " -optimize" : "");
        if (extras.Count > 0) line += " " + string.Join(" ", extras);
        return line;
    }

    /// <summary>Why emptying the stage folder would be unsafe (it is or holds the mod's folder, its sources or its
    /// builder, or is a drive root), or null when it is safe.</summary>
    public static string? UnsafeStage(SfModProject project, IEnumerable<string>? gameFolders = null)
    {
        var keep = new List<string> { project.Folder, project.Dist, project.CreationsOut };
        keep.AddRange(project.BuilderFolders);
        keep.AddRange(project.AllScriptSources);
        return Common.UnsafeToEmpty("stage", project.Stage, project.Folder, keep, gameFolders);
    }

    /// <summary>Why compile --check-only may not write into <paramref name="checkOut"/>, or null when it may: a drive
    /// root, the mod's own folder or a folder holding it, or a folder that is, holds or is inside the stage, dist,
    /// creations-out, voice.out, a script source folder, the builder's folder or a game folder. The check writes
    /// only .pex files there and empties nothing, but it must never write into the mod's own output or sources.</summary>
    public static string? UnsafeCheckOut(SfModProject project, string checkOut, IEnumerable<string>? gameFolders = null)
    {
        var f = Common.Full(checkOut);
        if (Path.GetPathRoot(f) is { } root && Common.Same(Path.TrimEndingDirectorySeparator(root), f))
            return $"the --out folder {f} is a drive root";
        var mod = Common.Full(project.Folder);
        if (Common.Same(mod, f) || Common.Under(mod, f))
            return $"the --out folder {f} is or holds the mod's folder {mod}";
        var own = new List<(string What, string Path)>
        {
            ("stage", project.Stage), ("dist", project.Dist), ("creations-out", project.CreationsOut),
        };
        if (project.Voice != null) own.Add(("voice.out", project.Voice.Out));
        own.AddRange(project.AllScriptSources.Select(s => ("script source", s)));
        own.AddRange(project.BuilderFolders.Select(s => ("builder", s)));
        own.AddRange((gameFolders ?? Array.Empty<string>()).Select(s => ("game", s)));
        foreach (var (what, path) in own)
        {
            var k = Common.Full(path);
            if (Common.Same(k, f) || Common.Under(k, f) || Common.Under(f, k))
                return $"the --out folder {f} is, holds or is inside the {what} folder {k}";
        }
        return null;
    }

    const string MarkName = "compile-unfinished.txt";

    /// <summary>In the stage from before compile first changes anything on disk until it ends OK, so a failed or killed run leaves
    /// it, and pack refuses: old scripts may still be there, and a compiler stopped while it writes leaves a .pex that is
    /// cut short.</summary>
    public static string UnfinishedMark(SfModProject project) => Path.Combine(project.Stage, MarkName);

    /// <summary>Checks that the stage may be emptied, then writes the mark there (the folder is made when it isn't there). Null
    /// when done, else the exit code (with the RESULT line).</summary>
    static int? MarkStage(SfModProject project, List<string> games, TextWriter stdout)
    {
        if (UnsafeStage(project, games) is { } unsafeWhy)
            stdout.WriteLine($"RESULT: CANNOT COMPILE ({unsafeWhy}). Fix: {Common.EmptyFix(unsafeWhy, "stage", project.File, ".build/stage")}.");
        else if (WriteStageMark(project) is { } why)
            stdout.WriteLine($"RESULT: CANNOT COMPILE ({why}).");
        else return null;
        return ExitCodes.BadInput;
    }

    static string? WriteStageMark(SfModProject project)
    {
        // no mark yet: of a link only the link is deleted, and a --log file in the stage is refused before anything changes
        if ((new DirectoryInfo(project.Stage).LinkTarget != null || Common.LogIn(project.Stage) != null) && Common.Empty(project.Stage) is { } why) return why;
        try
        {
            Directory.CreateDirectory(project.Stage);
            Common.WriteMark(UnfinishedMark(project), new[] { "sf-mod-build compile was writing the files here and hasn't ended OK since, so pack refuses them. Run sf-mod-build compile again: it deletes this file when it ends OK." });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"{UnfinishedMark(project)} can't be written: {e.Message} Fix: check that this account can write there and close any program using it";
        }
        return null;
    }

    /// <summary>Empties the stage folder, then compiles each script in turn, stopping at the first failure. With
    /// <paramref name="checkOut"/> (compile --check-only), compiles into that folder instead and leaves the stage alone.</summary>
    public static int CompileAll(SfModProject project, IReadOnlyList<ScriptToCompile> scripts, string compiler, string vanillaSource, IHostEnv env, TextWriter stdout, string? gameFolder = null, string? checkOut = null)
    {
        // every install found, plus the game in use when one is given
        var games = Common.GameFolders(gameFolder, env);
        if (checkOut != null)
        {
            if (UnsafeCheckOut(project, checkOut, games) is { } outWhy)
            {
                var instead = outWhy.EndsWith("is a drive root", StringComparison.Ordinal)
                    ? "a folder of its own inside a drive, not the drive itself" : "a scratch folder of its own, apart from the folder named (not it, not around it, not inside it)";
                stdout.WriteLine($"RESULT: CANNOT COMPILE ({outWhy}). Fix: give --out {instead}, for example {Path.Combine(project.Folder, ".check")}.");
                return ExitCodes.BadInput;
            }
            Log.Write($"check only: compiling into {checkOut}; the stage {project.Stage} is left as it is");
        }
        else if (MarkStage(project, games, stdout) is { } refused) return refused;
        else if (Common.Empty(project.Stage, keep: MarkName) is { } emptyError)
        {
            stdout.WriteLine($"RESULT: CANNOT COMPILE ({emptyError}).");
            return ExitCodes.BadInput;
        }
        var root = checkOut ?? project.Stage;
        // the top-level scripts into <root>/Scripts, then each part's into <root>/parts/<plugin base>/Scripts; a
        // part's own source folders come first in its imports, then the top-level ones, so its scripts can use the mod's
        var jobs = new List<(string Output, List<string> Imports, IReadOnlyList<ScriptToCompile> Scripts, bool Optimize)>();
        if (project.Scripts != null)
            jobs.Add((Path.Combine(root, "Scripts"), project.Scripts.Sources.Select(Path.GetFullPath).Append(vanillaSource).ToList(), scripts, project.Scripts.Optimize));
        foreach (var part in project.Parts)
            if (part.Scripts != null)
                jobs.Add((Path.Combine(part.StageIn(root), "Scripts"),
                    part.Scripts.Sources.Concat(project.Scripts?.Sources ?? Array.Empty<string>()).Select(Path.GetFullPath)
                        .Distinct(StringComparer.OrdinalIgnoreCase).Append(vanillaSource).ToList(),
                    ScriptList(part.Scripts), part.Scripts.Optimize));
        foreach (var (folder, _, _, _) in jobs)
            try { Directory.CreateDirectory(folder); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                stdout.WriteLine($"RESULT: CANNOT COMPILE (the folder {folder} can't be made: {e.Message}). Fix: check that this account can write to {root}.");
                return ExitCodes.BadInput;
            }


        var total = jobs.Sum(j => j.Scripts.Count);
        var n = 0;
        foreach (var (output, imports, list, optimize) in jobs)
        foreach (var script in list)
        {
            var args = CommandLine(script, imports, output, optimize: optimize);
            var pex = Path.Combine(output, script.RelativePex);
            // --out isn't emptied, so an earlier check's .pex there mustn't count as this one's
            if (checkOut != null && File.Exists(pex))
                try { File.Delete(pex); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    stdout.WriteLine($"RESULT: CANNOT COMPILE (the earlier check's {pex} can't be deleted: {e.Message}). Fix: close any program using it, or give --out an empty folder.");
                    return ExitCodes.BadInput;
                }
            Log.Write($"compile {script.Name}: in {script.SourceFolder}: \"{compiler}\" {args}");
            var r = env.Exec(compiler, args, script.SourceFolder, PerScriptTimeout);
            Log.Write($"compiler exit code {r.ExitCode}{(r.Why != null ? $" ({r.Why})" : "")}; output:\n{r.Output.TrimEnd()}");
            string? failed = r.Why != null ? $"the compiler couldn't be run: {r.Why}"
                : r.ExitCode != 0 ? $"the compiler exited with code {r.ExitCode}"
                : !File.Exists(pex) ? $"the compiler said OK but wrote no {pex}"
                : null;
            if (failed != null)
            {
                stdout.WriteLine($"FAILED   {script.Name}.psc: {failed}");
                Common.ShowLastLines(stdout, r.Output);
                stdout.WriteLine($"RESULT: FAILED, {script.RelativePsc} in {script.SourceFolder} didn't compile ({n} of {total} compiled before it). Fix the error the compiler names above and run again.");
                return ExitCodes.Failed;
            }
            n++;
            stdout.WriteLine($"compiled {script.Name}.psc{(jobs.Count > 1 || project.Scripts == null ? $" into {output}" : "")}");
        }
        if (checkOut != null)
        {
            stdout.WriteLine($"RESULT: OK, {n} script(s) compile (check only: the .pex files are in {checkOut}; the stage and dist weren't touched)");
            return ExitCodes.Ok;
        }
        try { File.Delete(UnfinishedMark(project)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stdout.WriteLine($"RESULT: CANNOT COMPILE ({UnfinishedMark(project)} can't be deleted: {e.Message}). Fix: close any program using it and run again.");
            return ExitCodes.BadInput;
        }
        stdout.WriteLine(jobs.Count == 1
            ? $"RESULT: OK, {n} script(s) compiled into {jobs[0].Output}"
            : $"RESULT: OK, {n} script(s) compiled into {string.Join(" and ", jobs.Select(j => j.Output))}");
        return ExitCodes.Ok;
    }
}

/// <summary>The game's Papyrus sources (and the compiler's flags file), unpacked once per ContentResources.zip version
/// into &lt;cache&gt;/vanilla/&lt;sha256 of the zip&gt;/.</summary>
internal static class VanillaCache
{
    /// <summary>The tool's data folder: %LOCALAPPDATA%\sf-mod-build on Windows, $XDG_DATA_HOME/sf-mod-build (or
    /// ~/.local/share/sf-mod-build) elsewhere.</summary>
    public static string? Root(IHostEnv env, out string? error)
    {
        error = null;
        string? baseDir = env.IsWindows
            ? env.EnvVar("LOCALAPPDATA")
            : env.EnvVar("XDG_DATA_HOME") is { Length: > 0 } x ? x
            : env.EnvVar("HOME") is { Length: > 0 } h ? Path.Combine(h, ".local", "share") : null;
        if (string.IsNullOrWhiteSpace(baseDir))
        {
            error = env.IsWindows
                ? "the LOCALAPPDATA environment variable isn't set, so there is nowhere to keep the game's script sources. Fix: run from a normal Windows sign-in."
                : "neither XDG_DATA_HOME nor HOME is set, so there is nowhere to keep the game's script sources. Fix: set HOME.";
            return null;
        }
        return Path.Combine(baseDir, "sf-mod-build");
    }

    /// <summary>Wanted entries: Scripts/Source/**.psc and Scripts/Source/**.flg.</summary>
    public static bool Wanted(string entryName)
    {
        var n = entryName.Replace('\\', '/');
        return n.StartsWith("Scripts/Source/", StringComparison.OrdinalIgnoreCase)
               && (n.EndsWith(".psc", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".flg", StringComparison.OrdinalIgnoreCase));
    }

    public static string Sha256(string file)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();
    }

    /// <summary>The folder that holds the unpacked Scripts\Source (the compiler's import folder), unpacking it first
    /// when this zip hasn't been unpacked before. The unpack goes into a temp folder beside it, renamed only when
    /// complete, so a half-done unpack is never used.</summary>
    public static string? Ensure(string zip, string cacheRoot, out string? error)
    {
        error = null;
        string sha;
        var started = DateTime.UtcNow;
        try { sha = Sha256(zip); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            error = $"{zip} can't be read ({e.Message}). Fix: check that this account can read the game's Tools folder.";
            return null;
        }
        Log.Write($"{zip}: sha256 {sha} ({(DateTime.UtcNow - started).TotalSeconds:0.0} s)");
        var vanillaDir = Path.Combine(cacheRoot, "vanilla");
        var final = Path.Combine(vanillaDir, sha);
        var source = Path.Combine(final, "Scripts", "Source");
        if (File.Exists(Path.Combine(source, Compile.FlagsFile)))
        {
            Log.Write($"game script sources already unpacked: {final}");
            return source;
        }
        if (Directory.Exists(final))
        {
            // ours, but incomplete (someone deleted files in it): unpack again
            Log.Write($"{final} has no {Compile.FlagsFile}; unpacking again");
            try { Directory.Delete(final, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                error = $"{final} is incomplete and can't be deleted ({e.Message}). Fix: delete that folder by hand and run again.";
                return null;
            }
        }
        var temp = Path.Combine(vanillaDir, $"{sha}.partial-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(temp);
            var tempFull = Path.GetFullPath(temp) + Path.DirectorySeparatorChar;
            var count = 0;
            using (var archive = ZipFile.OpenRead(zip))
                foreach (var entry in archive.Entries)
                {
                    if (!Wanted(entry.FullName) || entry.FullName.EndsWith('/')) continue;
                    var dest = Path.GetFullPath(Path.Combine(temp, entry.FullName.Replace('\\', '/')));
                    if (!dest.StartsWith(tempFull, StringComparison.OrdinalIgnoreCase))
                    {
                        Log.Write($"skipped {entry.FullName}: it points outside the folder");
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    entry.ExtractToFile(dest, overwrite: true);
                    count++;
                }
            Log.Write($"unpacked {count} file(s) from {zip} into {temp}");
            if (!File.Exists(Path.Combine(temp, "Scripts", "Source", Compile.FlagsFile)))
            {
                TryDelete(temp);
                error = $"{zip} has no Scripts/Source/{Compile.FlagsFile}, so it isn't the Creation Kit's script sources zip. Fix: reinstall the Creation Kit (Steam: Library, Tools, Starfield Creation Kit, then Properties, Installed Files, Verify).";
                return null;
            }
            try { Directory.Move(temp, final); }
            catch (IOException) when (File.Exists(Path.Combine(source, Compile.FlagsFile)))
            {
                // another sf-mod-build run finished the same unpack first: use that one
                TryDelete(temp);
            }
            Log.Write($"game script sources ready: {final}");
            return source;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            TryDelete(temp);
            error = $"the game's script sources couldn't be unpacked from {zip} into {vanillaDir} ({e.Message}). Fix: check the disk has room (about 60 MB) and that this account can write there.";
            return null;
        }
    }

    static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"couldn't delete {dir}: {e.Message}"); }
    }
}
