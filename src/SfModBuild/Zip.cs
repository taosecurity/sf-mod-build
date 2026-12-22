// sf-mod-build zip [sfmod.json]: writes the mod's Vortex/MO2 zip reproducibly: the same files give the same bytes on
// every run on the same operating system and .NET version (the zip records the system that made it, and another
// .NET may compress differently). A plugin in parts, or a part's archive, missing from dist stops it. Contents: dist's top-level files (never zips or .psc) plus each zip.files entry
// under its name in the zip. A .ba2 in dist that this build doesn't make is refused (sf-mod-build ships only the archives
// it builds and the ones zip.archives lists); the mod's own archives go in under their own spelling, whatever their letter case in dist. Entries
// are sorted by name (ordinal), use forward slashes, the mod's source time (--source-date, else SOURCE_DATE_EPOCH, else the mod's last git commit, else its newest file) and deflate. The zip is
// written to a temp file beside it and then moved into place. Beside each zip goes <zip>.files.sha256 (sha256sum format).
// Exit 0 when the zip was written, 1 when writing it failed, 2 bad input or setup (no plugin in dist, a missing file,
// two files with the same name, an archive this build doesn't make or that isn't whole).
using System.IO.Compression;

namespace SfModBuild;

internal static class Zip
{
    public const string Usage =
        "usage: sf-mod-build zip [<sfmod.json or its folder>] [--source-date <seconds since 1970 or 2026-12-01T10:00:00Z>] [--verbose] [--log <file>]\n" +
        "  writes the mod's zip (dist's files plus zip.files; zip.archives lists the archives your builder writes there) with a fixed order and the mod's source time\n" +
        "  on every file, so the same files and commit give the same bytes (on the same operating system and .NET version)\n" +
        "  the time is --source-date, else the SOURCE_DATE_EPOCH variable, else the time of the mod folder's last git commit, else the newest file going in the zip\n" +
        "  beside each zip it writes <zip>.files.sha256 (one \"<sha256>  <name in the zip>\" line per file; check the zip's unpacked files with sha256sum -c,\n" +
        "  or compare the zip with dist, another zip or the game's Data folder with sf-mod-build verify)\n" +
        "  a mod with parts gets one zip per plugin: {name}-{version}.zip and {name}-<Part>-{version}.zip (zip.split false keeps one zip)";

    public static readonly ArgSpec Spec = new(new[] { "--source-date" }, Array.Empty<string>(), MaxPositionals: 1);

    public const string PartialSuffix = ".sfmb-partial";

    /// <summary>The ending of the checksum list written beside each zip.</summary>
    public const string SumsSuffix = ".files.sha256";

    static readonly DateTimeOffset DosMin = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset DosMax = new(2107, 12, 31, 23, 59, 58, TimeSpan.Zero);

    /// <summary>Reads --source-date or SOURCE_DATE_EPOCH: whole seconds since 1970, or a date such as 2026-12-01 or
    /// 2026-12-01T10:00:00Z (a date with no zone counts as UTC). Null when it is neither.</summary>
    public static DateTimeOffset? ParseSourceDate(string text)
    {
        text = text.Trim();
        if (text.Length > 0 && text.All(char.IsAsciiDigit))
            return long.TryParse(text, out var secs) && secs <= 253402300799 ? DateTimeOffset.FromUnixTimeSeconds(secs) : null;
        return DateTimeOffset.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var d) ? d.ToUniversalTime() : null;
    }

    /// <summary>The time every entry gets (a zip can hold 1980 to 2107, in even seconds): the option, else
    /// SOURCE_DATE_EPOCH, else the mod folder's last git commit, else the newest file going in. Null (with the reason)
    /// when the option or the variable can't be read. Says where the time came from in why.</summary>
    public static DateTimeOffset? SourceTime(SfModProject project, IEnumerable<string> sources, IHostEnv? env, string? option, out string? error, out string why)
    {
        error = null;
        DateTimeOffset t;
        if (option != null)
        {
            if (ParseSourceDate(option) is not { } o) { error = $"--source-date \"{option}\" isn't a time. Fix: give seconds since 1970 (such as 1796119200) or a date (such as 2026-12-01T10:00:00Z)"; why = ""; return null; }
            t = o; why = "--source-date";
        }
        else if (env?.EnvVar("SOURCE_DATE_EPOCH") is { Length: > 0 } fromEnv)
        {
            if (ParseSourceDate(fromEnv) is not { } e) { error = $"SOURCE_DATE_EPOCH \"{fromEnv}\" isn't a time. Fix: set it to seconds since 1970 (such as 1796119200), or remove it"; why = ""; return null; }
            t = e; why = "SOURCE_DATE_EPOCH";
        }
        else if (GitTime(project, env) is { } g) { t = g; why = "the mod's last git commit"; }
        else
        {
            var newest = DateTimeOffset.MinValue;
            foreach (var f in sources)
            {
                var m = new DateTimeOffset(File.GetLastWriteTimeUtc(f), TimeSpan.Zero);
                if (m > newest) newest = m;
            }
            t = newest == DateTimeOffset.MinValue ? DosMin : newest;
            why = "the newest file in the zip (no git commit found)";
        }
        if (t < DosMin) t = DosMin;
        if (t > DosMax) t = DosMax;
        // the zip format keeps even seconds only
        t = DateTimeOffset.FromUnixTimeSeconds(t.ToUnixTimeSeconds() / 2 * 2);
        return t;
    }

    /// <summary>The arguments of the git call that reads the mod's last commit time (-c must come before log).</summary>
    internal const string GitTimeArguments = "-c core.fsmonitor= -c protocol.allow=never log --no-show-signature -1 --format=%ct -- .";

    static DateTimeOffset? GitTime(SfModProject project, IHostEnv? env)
    {
        if (env == null || PathSearch.Find(env, "git") is not { } git) return null;
        // The mod folder's own .git\config is read by git here, so turn off the parts that can run a program:
        // signature checks (log.showSignature runs gpg.program) and the file-system monitor (an empty value, since git
        // before 2.36 reads core.fsmonitor as a hook path and would run a program named "false"). protocol.allow=never
        // stops a partial clone from fetching missing objects (a lazy fetch) from its remote during zip.
        var r = env.Exec(git, GitTimeArguments, project.Folder, TimeSpan.FromSeconds(30));
        if (r.Why != null || r.ExitCode != 0) { Log.Write($"zip: git gave no commit time ({r.Why ?? "exit code " + r.ExitCode})"); return null; }
        var line = r.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        return line.Length > 0 && line.All(char.IsAsciiDigit) && long.TryParse(line, out var secs) && secs < 253402300799 ? DateTimeOffset.FromUnixTimeSeconds(secs) : null;
    }

    public static int Run(ParsedArgs p, IHostEnv env, TextWriter stdout)
    {
        var project = Common.LoadProject(p, stdout, "CANNOT ZIP");
        if (project == null) return ExitCodes.BadInput;
        return Write(project, stdout, env, p.Get("--source-date"));
    }

    /// <summary>What goes in the zip, sorted by name in the zip: (full path here, name in the zip). Null (with the
    /// reason) when something is missing or two files would get the same name.</summary>
    public static List<(string Source, string NameInZip)>? Entries(SfModProject project, out string? error)
    {
        error = Common.Unfinished(project, "zip");
        if (error != null) return null;
        var plugin = Path.Combine(project.Dist, project.Plugin);
        if (!File.Exists(plugin))
        {
            error = $"there is no {project.Plugin} in {project.Dist}. Fix: run sf-mod-build plugin first (or sf-mod-build build)";
            return null;
        }
        foreach (var part in project.Parts)
        {
            if (!File.Exists(Path.Combine(project.Dist, part.Plugin)))
            {
                error = $"there is no {part.Plugin} in {project.Dist}, and {project.File} lists it in parts. Fix: run sf-mod-build plugin first (or sf-mod-build build)";
                return null;
            }
            if (part.ArchiveNames.FirstOrDefault(a => Common.FilesNamed(project.Dist, a).Count == 0) is { } lacking)
            {
                var (has, compile) = lacking == part.TexturesBa2Name ? ("loose textures", "") : part.Scripts != null ? ("scripts", "sf-mod-build compile and ") : ("loose files", "");
                error = $"there is no \"{lacking}\" in {project.Dist}, and the part {part.Plugin} has {has}. Fix: run {compile}sf-mod-build pack first (or sf-mod-build build)";
                return null;
            }
        }
        // a first voice run that made nothing leaves no file that says the mod has a Main archive, only its mark
        if (project.Voice is { } voice && File.Exists(Voice.UnfinishedMark(voice)) && Common.FilesNamed(project.Dist, project.Ba2Name).Count == 0)
        {
            error = $"there is no \"{project.Ba2Name}\" in {project.Dist}, and the last voice run didn't end OK. Fix: run sf-mod-build voice until it ends OK, then sf-mod-build pack (or sf-mod-build build)";
            return null;
        }
        if (project.HasMainArchive && Common.FilesNamed(project.Dist, project.Ba2Name).Count == 0)
        {
            error = $"there is no \"{project.Ba2Name}\" in {project.Dist}, and the mod has {(project.Scripts != null ? "scripts" : "loose files")}. Fix: run {(project.Scripts != null ? "sf-mod-build compile and " : "")}sf-mod-build pack first (or sf-mod-build build)";
            return null;
        }
        if (project.HasTexturesArchive && Common.FilesNamed(project.Dist, project.TexturesBa2Name).Count == 0)
        {
            error = $"there is no \"{project.TexturesBa2Name}\" in {project.Dist}, and the mod has loose textures. Fix: run sf-mod-build pack first (or sf-mod-build build)";
            return null;
        }
        foreach (var a in project.Archives)
            if (Common.FilesNamed(project.Dist, a.Name).Count == 0)
            {
                error = $"there is no \"{a.Name}\" in {project.Dist}, and {project.File} lists it in archives. Fix: run sf-mod-build pack first (or sf-mod-build build)";
                return null;
            }
        foreach (var a in project.ZipArchives)
            if (Common.FilesNamed(project.Dist, a).Count == 0)
            {
                error = $"there is no \"{a}\" in {project.Dist}, and {project.File} lists it in zip.archives. Fix: make your builder write it into dist, or take it out of zip.archives";
                return null;
            }
        var list = new List<(string, string)>();
        // sorted, so the stray archive reported is the same on every disk
        foreach (var f in Directory.GetFiles(project.Dist).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(f);
            if (!Common.Shippable(f))
            {
                Log.Write($"zip: left out {f}");
                continue;
            }
            if (Common.StrayArchive(project, f))
            {
                error = Common.StrayArchiveError(project, f, "the zip");
                return null;
            }
            // an archive this build makes goes in under its own spelling, even when dist has it in other letter case
            name = project.ArchiveNames.Concat(project.ZipArchives).FirstOrDefault(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase)) ?? name;
            list.Add((f, name));
        }
        var given = new List<(string Field, string NameInZip)>();
        foreach (var (field, files, mine) in new[] { ("zip.files", project.ZipFiles, true) }.Concat(project.Parts.Select((x, i) => ($"parts[{i}].files", x.ZipFiles, !Splits(project)))))
            foreach (var (source, inZip) in files)
            {
                if (!File.Exists(source))
                {
                    error = $"{source} (in {field} of {project.File}) isn't there. Fix: put the file back, or take it out of {field}";
                    return null;
                }
                // with one zip per plugin, Plan puts a part's files in the part's zip
                if (!mine) continue;
                list.Add((source, inZip));
                given.Add((field, inZip));
            }
        // Windows and most unzip tools treat names that differ only in case as the same file
        var dup = list.GroupBy(x => x.Item2, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (dup != null)
        {
            var fields = given.Where(x => string.Equals(x.NameInZip, dup.Key, StringComparison.OrdinalIgnoreCase)).Select(x => x.Field).Distinct().ToList();
            error = $"two files would both be \"{dup.Key}\" in the zip: {string.Join(" and ", dup.Select(x => x.Item1))}. Fix: {(fields.Count == 0 ? "" : $"give the {string.Join(" or ", fields)} entry in {project.File} another name, or ")}remove the extra file from dist";
            return null;
        }
        list.Sort((a, b) => string.CompareOrdinal(a.Item2, b.Item2));
        return list;
    }

    /// <summary>One zip to write: where, and what goes in it (full path here, name in the zip, sorted by name).</summary>
    public sealed record Job(string ZipPath, List<(string Source, string NameInZip)> Entries);

    /// <summary>The word in a part's zip name: zipPart, else the part plugin's name without extension with a leading
    /// mod name taken off and only letters and digits left (the whole plugin name cleaned when nothing is left).
    /// Empty when even that leaves nothing.</summary>
    public static string PartLabel(SfModProject project, SfModProject.Part part)
    {
        if (!string.IsNullOrEmpty(part.ZipPart)) return part.ZipPart;
        static string Clean(string x) => new(x.Where(char.IsAsciiLetterOrDigit).ToArray());
        var b = part.PluginBase;
        if (project.Name.Length > 0 && b.StartsWith(project.Name, StringComparison.OrdinalIgnoreCase)) b = b[project.Name.Length..];
        var c = Clean(b);
        return c.Length > 0 ? c : Clean(part.PluginBase);
    }

    /// <summary>The part's zip: {name}-&lt;Part&gt;-{version}.zip beside the main zip. Null when the part has no usable label.</summary>
    public static string? PartZipPath(SfModProject project, SfModProject.Part part)
    {
        var label = PartLabel(project, part);
        return label.Length == 0 ? null : Path.Combine(project.ZipFolder, $"{project.Name}-{label}-{project.Version}.zip");
    }

    /// <summary>True when the build writes one zip per plugin: it has parts and zip.split isn't false.</summary>
    public static bool Splits(SfModProject project) => project.ZipSplit && project.Parts.Count > 0;

    /// <summary>Every zip this build writes, main zip first. Doesn't look at dist, so check can use it.</summary>
    public static List<string> ZipPaths(SfModProject project)
    {
        var list = new List<string> { Path.GetFullPath(project.ZipPath) };
        if (Splits(project))
            foreach (var part in project.Parts)
                if (PartZipPath(project, part) is { } z) list.Add(Path.GetFullPath(z));
        return list;
    }

    /// <summary>A LICENSE or COPYING file's name for a part's zip: {name} in it becomes {name}-&lt;Part&gt;, else
    /// -{name}-&lt;Part&gt; goes before the extension (so no two zips hold the same file).</summary>
    public static string PartDocName(string fileName, string modName, string label)
    {
        var at = modName.Length == 0 ? -1 : fileName.IndexOf(modName, StringComparison.OrdinalIgnoreCase);
        if (at >= 0) return fileName[..(at + modName.Length)] + "-" + label + fileName[(at + modName.Length)..];
        var dot = fileName.LastIndexOf('.');
        return dot > 0 ? fileName[..dot] + $"-{modName}-{label}" + fileName[dot..] : fileName + $"-{modName}-{label}";
    }

    /// <summary>Whose zip a zip.archives entry goes in: -1 the main plugin, k the part k, null when no plugin's name
    /// followed by " - " starts it (the longest name wins).</summary>
    public static int? ArchiveOwner(SfModProject project, string archive)
    {
        var owners = new List<(string Base, int Index)> { (project.PluginBase, -1) };
        for (var k = 0; k < project.Parts.Count; k++) owners.Add((project.Parts[k].PluginBase, k));
        return owners.Where(o => archive.StartsWith(o.Base + " - ", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(o => o.Base.Length).Select(o => (int?)o.Index).FirstOrDefault();
    }

    /// <summary>The reason zip.archives entry has no owner, with the fix (no closing period).</summary>
    public static string NoOwnerError(SfModProject project, string archive) =>
        $"zip can't tell which plugin owns the archive \"{archive}\" (zip.archives): no plugin's name followed by \" - \" starts it. Fix: name it \"<plugin> - <suffix>.ba2\", for example \"{project.PluginBase} - Extra.ba2\", so it goes with that plugin";

    /// <summary>A zip name two of the split zips would share (a part named like the main zip, or two parts alike), else null.</summary>
    public static string? SharedZipName(SfModProject project) =>
        ZipPaths(project).GroupBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1)?.Key;

    internal static bool IsPluginFile(string name) =>
        name.EndsWith(".esm", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".esp", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".esl", StringComparison.OrdinalIgnoreCase);

    /// <summary>The zips to write. Without parts (or with zip.split false) it is the one zip of Entries. With parts each
    /// plugin gets its own zip, and nothing is guessed: a file whose owner can't be told stops the zip. Null (with the
    /// reason) when something is missing or unclear.</summary>
    public static List<Job>? Plan(SfModProject project, out string? error)
    {
        var entries = Entries(project, out error);
        if (entries == null) return null;
        var main = new Job(Path.GetFullPath(project.ZipPath), entries);
        if (!Splits(project) && project.ZipSplit == false) return new List<Job> { main };
        // unless zip.split is false (documented), a plugin in dist that the project doesn't name would ship silently, so it stops the zip
        var named = new[] { project.Plugin }.Concat(project.Parts.Select(x => x.Plugin)).ToList();
        foreach (var (source, inZip) in entries)
            if (IsDistFile(project, source) && IsPluginFile(inZip) && !named.Contains(inZip, StringComparer.OrdinalIgnoreCase))
            {
                error = $"{source} is a plugin in dist that {project.File} doesn't name (plugin is {project.Plugin}{(project.Parts.Count > 0 ? ", parts lists " + string.Join(" and ", project.Parts.Select(x => x.Plugin)) : "")}), so zip can't tell which zip it belongs in. Fix: list it in parts, or delete it from dist";
                return null;
            }
        if (project.Parts.Count == 0) return new List<Job> { main };

        var mainJob = main with { Entries = new List<(string, string)>() };
        var jobs = new List<Job> { mainJob };
        var partJobs = new List<Job>();
        var labels = new List<string>();
        foreach (var part in project.Parts)
        {
            var label = PartLabel(project, part);
            var path = PartZipPath(project, part);
            if (path == null)
            {
                error = $"the part {part.Plugin} has no letters or digits to name its zip with. Fix: set \"zipPart\" on it in {project.File}";
                return null;
            }
            labels.Add(label);
            partJobs.Add(new Job(Path.GetFullPath(path), new List<(string, string)>()));
        }
        // two zips with one name (a part named like the main zip, or two parts alike) would overwrite each other
        var all = jobs.Concat(partJobs).ToList();
        var same = all.GroupBy(j => Path.GetFileName(j.ZipPath), StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (same != null)
        {
            error = $"two zips would both be \"{same.Key}\". Fix: set \"zipPart\" on one of the parts in {project.File}, or change zip.name";
            return null;
        }
        foreach (var (source, inZip) in entries)
        {
            var target = mainJob;
            if (IsDistFile(project, source))
            {
                int idx = -1;
                var found = false;
                var k = project.Parts.ToList().FindIndex(x => string.Equals(x.Plugin, inZip, StringComparison.OrdinalIgnoreCase));
                if (k >= 0) { idx = k; found = true; }
                else if (inZip.EndsWith(".ba2", StringComparison.OrdinalIgnoreCase))
                {
                    k = project.Parts.ToList().FindIndex(x => x.ArchiveNames.Contains(inZip, StringComparer.OrdinalIgnoreCase));
                    if (k >= 0) { idx = k; found = true; }
                    else if (project.ArchiveNames.Any(a => string.Equals(a, inZip, StringComparison.OrdinalIgnoreCase)) && !project.Parts.Any(x => string.Equals(x.Ba2Name, inZip, StringComparison.OrdinalIgnoreCase))) found = true;
                    else
                    {
                        // zip.archives: the builder's own archive, owned by the plugin whose name starts it
                        if (ArchiveOwner(project, inZip) is not { } owner)
                        {
                            error = NoOwnerError(project, inZip);
                            return null;
                        }
                        idx = owner;
                        found = true;
                    }
                }
                if (found && idx >= 0) target = partJobs[idx];
            }
            Log.Write($"zip: {inZip} goes in {Path.GetFileName(target.ZipPath)}");
            target.Entries.Add((source, inZip));
        }
        for (var k = 0; k < partJobs.Count; k++)
            foreach (var (source, inZip) in project.Parts[k].ZipFiles)
            {
                partJobs[k].Entries.Add((source, inZip));
                Log.Write($"zip: {inZip} goes in {Path.GetFileName(partJobs[k].ZipPath)}");
            }
        // a copy of each LICENSE/COPYING for every part zip, named for the part, so the zips don't share a file (the
        // part's own files come first: one of that name is the part's own license)
        var docs = mainJob.Entries.Where(e => IsLicenseName(Path.GetFileName(e.NameInZip))).ToList();
        for (var k = 0; k < partJobs.Count; k++)
            foreach (var (source, inZip) in docs)
            {
                var slash = inZip.LastIndexOf('/');
                var dir = slash >= 0 ? inZip[..(slash + 1)] : "";
                var renamed = dir + PartDocName(inZip[(slash + 1)..], project.Name, labels[k]);
                if (project.Parts[k].ZipFiles.Any(f => string.Equals(f.NameInZip, renamed, StringComparison.OrdinalIgnoreCase))) continue;
                partJobs[k].Entries.Add((source, renamed));
                Log.Write($"zip: {renamed} (a copy of {inZip}) goes in {Path.GetFileName(partJobs[k].ZipPath)}");
            }
        foreach (var job in all)
        {
            var dup = job.Entries.GroupBy(x => x.NameInZip, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (dup != null)
            {
                error = $"two files would both be \"{dup.Key}\" in {Path.GetFileName(job.ZipPath)}: {string.Join(" and ", dup.Select(x => x.Source))}. Fix: rename one of the files, or set \"zipPart\" on the part in {project.File}";
                return null;
            }
            job.Entries.Sort((a, b) => string.CompareOrdinal(a.NameInZip, b.NameInZip));
        }
        return all;
    }

    static bool IsLicenseName(string fileName) =>
        fileName.StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase) || fileName.StartsWith("COPYING", StringComparison.OrdinalIgnoreCase);

    static bool IsDistFile(SfModProject project, string source) =>
        string.Equals(Path.GetFullPath(Path.GetDirectoryName(source) ?? ""), Path.GetFullPath(project.Dist), StringComparison.OrdinalIgnoreCase);

    public static int Write(SfModProject project, TextWriter stdout, IHostEnv? env = null, string? sourceDate = null)
    {
        var jobs = Plan(project, out var error);
        if (jobs == null)
        {
            stdout.WriteLine($"RESULT: CANNOT ZIP ({error}).");
            return ExitCodes.BadInput;
        }
        var stamp = SourceTime(project, jobs.SelectMany(j => j.Entries.Select(x => x.Source)).Distinct(), env, sourceDate, out var timeError, out var timeWhy);
        if (stamp == null)
        {
            stdout.WriteLine($"RESULT: CANNOT ZIP ({timeError}).");
            return ExitCodes.BadInput;
        }
        Log.Write($"zip: every entry gets {stamp:yyyy-MM-dd HH:mm:ss} UTC ({timeWhy})");
        // two names that sfmod.json gives are validate's WARNING; what the builder writes into dist is known only here
        if (jobs.Count > 1)
            for (var k = 0; k < project.Parts.Count; k++)
                foreach (var (source, inZip) in project.Parts[k].ZipFiles)
                    foreach (var other in jobs[0].Entries.Where(x => string.Equals(x.NameInZip, inZip, StringComparison.OrdinalIgnoreCase) && IsDistFile(project, x.Source)))
                        stdout.WriteLine($"WARNING  {Path.GetFileName(jobs[0].ZipPath)} and {Path.GetFileName(jobs[k + 1].ZipPath)} both hold \"{other.NameInZip}\" ({other.Source} and {source}), so with both installed, one replaces the other. Fix: give the parts[{k}].files entry in {project.File} another name");
        if (timeWhy.StartsWith("the newest file", StringComparison.Ordinal))
            stdout.WriteLine("note     no git commit found for the mod folder, so the zip's entry times come from its newest file and change when dist is rebuilt. Give --source-date or SOURCE_DATE_EPOCH for the same bytes every time");
        // every zip goes to its temp file first and all are moved in after, so a zip that can't be written replaces
        // nothing; a move that fails names the zips already replaced
        var temps = new List<(Job Job, string Temp)>();
        var sumTemps = new List<(string Final, string Temp)>();
        var current = jobs[0].ZipPath;
        var replaced = new List<string>();
        try
        {
            foreach (var (source, inZip) in jobs.SelectMany(j => j.Entries).Where(x => x.NameInZip.EndsWith(".ba2", StringComparison.OrdinalIgnoreCase)))
            {
                using (var s = File.OpenRead(source))
                    if (Common.WholeArchive(s)) continue;
                var ready = project.Archives.FirstOrDefault(a => Common.Same(a.Name, inZip))?.File;
                var fix = project.ZipArchives.Contains(inZip, StringComparer.OrdinalIgnoreCase) ? "your builder writes that one, so run sf-mod-build build again"
                    : ready != null ? $"check that {ready} is whole, then run sf-mod-build pack again (or sf-mod-build build)"
                    : "run sf-mod-build pack again (or sf-mod-build build)";
                stdout.WriteLine($"RESULT: CANNOT ZIP ({source} {Common.NotWhole}. Fix: {fix}).");
                return ExitCodes.BadInput;
            }
            foreach (var job in jobs)
            {
                current = job.ZipPath;
                var temp = job.ZipPath + PartialSuffix;
                Directory.CreateDirectory(Path.GetDirectoryName(job.ZipPath)!);
                if (File.Exists(temp)) File.Delete(temp);
                temps.Add((job, temp));
                var sums = new System.Text.StringBuilder();
                using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                    foreach (var (source, inZip) in job.Entries)
                    {
                        var e = zip.CreateEntry(inZip, CompressionLevel.Optimal);
                        e.LastWriteTime = stamp.Value;
                        using var to = e.Open();
                        using var from = File.OpenRead(source);
                        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
                        var buffer = new byte[81920];
                        int n;
                        while ((n = from.Read(buffer, 0, buffer.Length)) > 0) { hash.AppendData(buffer, 0, n); to.Write(buffer, 0, n); }
                        sums.Append(Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant()).Append("  ").Append(inZip).Append('\n');
                        Log.Write($"zip: {inZip} <- {source} ({new FileInfo(source).Length} bytes)");
                    }
                var sumFinal = job.ZipPath + SumsSuffix;
                var sumTemp = sumFinal + PartialSuffix;
                File.WriteAllText(sumTemp, sums.ToString(), new System.Text.UTF8Encoding(false));
                sumTemps.Add((sumFinal, sumTemp));
            }
            foreach (var (job, temp) in temps)
            {
                current = job.ZipPath;
                File.Move(temp, job.ZipPath, overwrite: true);
                replaced.Add(Path.GetFileName(job.ZipPath));
            }
            foreach (var (final, temp) in sumTemps)
            {
                current = final;
                File.Move(temp, final, overwrite: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            foreach (var temp in temps.Select(x => x.Temp).Concat(sumTemps.Select(x => x.Temp)))
                try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { /* best effort */ }
            var already = replaced.Count == 0 ? "" : $"; already replaced: {string.Join(", ", replaced)}";
            stdout.WriteLine($"RESULT: FAILED, {current} wasn't written ({e.Message}{already}). Fix: close any program that has the zip or its files open (Vortex, an archive viewer) and run again.");
            return ExitCodes.Failed;
        }
        foreach (var job in jobs)
        {
            if (jobs.Count > 1) stdout.WriteLine($"zip      {Path.GetFileName(job.ZipPath)}");
            foreach (var (_, inZip) in job.Entries) stdout.WriteLine($"zipped   {inZip}");
            stdout.WriteLine($"sha256   {Sha256(job.ZipPath)}");
            stdout.WriteLine($"files    {Path.GetFileName(job.ZipPath)}{SumsSuffix}");
        }
        // a part zip left from an earlier build (a part since removed) is never deleted
        if (jobs.Count > 1 || Splits(project))
        {
            var made = jobs.Select(j => Path.GetFileName(j.ZipPath)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var prefix = project.Name + "-";
            var suffix = "-" + project.Version + ".zip";
            if (Directory.Exists(project.ZipFolder))
                foreach (var old in Directory.GetFiles(project.ZipFolder, prefix + "*" + suffix).Select(Path.GetFileName).Order(StringComparer.Ordinal))
                    if (old != null && !made.Contains(old))
                        stdout.WriteLine($"note: {old} in {Path.GetFullPath(project.ZipFolder)} is from an earlier build and wasn't touched; delete it if its plugin is gone");
        }
        if (Common.OlderArchives(project, jobs.Count == 1 ? Path.GetFileName(jobs[0].ZipPath) : "these zips", "the last pack") is { } older) stdout.WriteLine(older);
        if (jobs.Count == 1)
            stdout.WriteLine($"RESULT: OK, {jobs[0].ZipPath} written ({jobs[0].Entries.Count} files, {new FileInfo(jobs[0].ZipPath).Length} bytes)");
        else
            stdout.WriteLine($"RESULT: OK, {jobs.Count} zips written in {Path.GetFullPath(project.ZipFolder)} ({string.Join("; ", jobs.Select(j => $"{Path.GetFileName(j.ZipPath)}: {j.Entries.Count} files, {new FileInfo(j.ZipPath).Length} bytes"))})");
        return ExitCodes.Ok;
    }

    public static string Sha256(string file)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(s)).ToLowerInvariant();
    }
}
