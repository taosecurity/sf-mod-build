// sf-mod-build retarget [folder] --from net9.0 --to net10.0 [--sdk <version>] [--package <id>=<version>]... [--write]:
// moves a .NET tool's folder from one .NET version to the next. It edits only the three kinds of place where the value
// can mean one thing: TargetFramework, the version of each package named with --package, and the SDK version in
// .github/workflows and global.json. Every other place that names the old version (docs, output paths, lock files,
// conditions, lists of targets or SDKs) is listed with its line, since only a restore can make a lock file and only the
// author knows which text is history. It uses no network, starts no program and never looks up a newest version.
// Without --write nothing is written.
// sf-mod-build retarget [folder] --to net10.0 --runtimeconfig <file>: reads the <program>.runtimeconfig.json that ships
// with the program, says which .NET it needs, and checks README.md and AGENTS.md against it (".NET 10 or later" is
// true only when the program rolls forward to a newer major version). It writes nothing.
// Exit 0 when it edited (or would edit) or found nothing to edit, places left by hand or not; 1 when a problem stopped
// it; 2 when it can't run (a wrong option or folder).
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SfModBuild;

internal static class Retarget
{
    public const string Usage =
        "usage: sf-mod-build retarget [folder] --from <netN.0> --to <netN.0> [--sdk <version>] [--package <id>=<version>]...\n" +
        "                             [--write] [--verbose] [--log <file>]\n" +
        "       sf-mod-build retarget [folder] --to <netN.0> --runtimeconfig <file> [--verbose] [--log <file>]\n" +
        "  moves a .NET tool's folder (such as a mod's builder) from one .NET version to the next. It edits only:\n" +
        "  - TargetFramework in .csproj, .fsproj, .vbproj, .props and .targets files (net9.0-windows keeps -windows)\n" +
        "  - the version of each package named with --package (a pin's brackets stay: [0.3.1] becomes [0.8.0])\n" +
        "  - the SDK version in .github/workflows (dotnet-version: 9.0.x) and global.json: --sdk is the new one. Without\n" +
        "    --sdk, 9.0.x becomes 10.0.x and an exact version is listed\n" +
        "  Everything else that names the old version is listed with its line for you to change: lock files (only a restore\n" +
        "  can make them), docs, scripts, output paths, conditions, TargetFrameworks, lists of SDKs, RollForward and the\n" +
        "  packages you didn't name. CHANGELOG, HISTORY and NOTES files (.md) are history and get one line with a count.\n" +
        "  A workflow that sets up .NET but makes no global.json gets a WARNING with the steps to paste.\n" +
        "  without --write nothing is written: it lists what would change. It uses no network and runs no other program\n" +
        "  skipped folders: ones starting with \".\" (other than .github/workflows), bin, obj, node_modules and dist\n" +
        "  --runtimeconfig checks the <program>.runtimeconfig.json that ships with the program and writes nothing: it says\n" +
        "  which .NET the program needs, and a README.md or AGENTS.md in the folder that says \".NET 10 or later\" when the\n" +
        "  program won't start on a later one is a PROBLEM. Other lines that name a .NET version are listed. A single-file\n" +
        "  exe has no such file beside it: give the one in bin\\Release\\<version>\\<rid>\\\n" +
        "  example: sf-mod-build retarget . --from net9.0 --to net10.0 --sdk 10.0.405 --package xunit=2.9.3 --write\n" +
        "  example: sf-mod-build retarget . --to net10.0 --runtimeconfig bin\\Release\\net10.0\\MyTool.runtimeconfig.json\n" +
        "  exit codes: 0 edited (or would edit), or nothing to edit, 1 a problem stopped it (nothing written) or the runtime\n" +
        "  check found one, 2 it couldn't run (a wrong option or folder)";

    public static readonly ArgSpec Spec = new(
        new[] { "--from", "--to", "--sdk", "--package", "--runtimeconfig" }, new[] { "--write" },
        MaxPositionals: 1, Repeatable: new[] { "--package" },
        Texts: new Dictionary<string, (string What, string Example)>
        {
            ["--from"] = ("the .NET version the tool is on now", "net9.0"),
            ["--to"] = ("the .NET version to move to", "net10.0"),
        });

    static readonly string[] ProjectExtensions = { ".csproj", ".fsproj", ".vbproj", ".props", ".targets" };
    /// <summary>Text files read here and not by rename: project kinds a mod doesn't have.</summary>
    static readonly string[] MoreTextExtensions = { ".fsproj", ".vbproj", ".pubxml", ".md" };
    const int MaxLineShown = 160;

    static readonly Regex Target = new(@"^net([0-9]{1,3})\.0$", RegexOptions.CultureInvariant);
    static readonly Regex FullSdk = new(@"^([0-9]{1,3})\.0\.[0-9]{3}(-[0-9A-Za-z.\-]+)?$", RegexOptions.CultureInvariant);
    const string OneVersion = @"[0-9]+(?:\.[0-9]+){0,3}(?:-[0-9A-Za-z.\-]+)?(?:\+[0-9A-Za-z.\-]+)?";
    static readonly Regex NewVersion = new("^" + OneVersion + "$", RegexOptions.CultureInvariant);
    static readonly Regex EditableVersion = new(@"^(\s*\[?\s*)(" + OneVersion + @")(\s*\]?\s*)$", RegexOptions.CultureInvariant);

    static readonly Regex XmlComment = new("<!--.*?-->", RegexOptions.CultureInvariant | RegexOptions.Singleline);
    const string Attributes = "(?<attrs>(?:\"[^\"]*\"|'[^']*'|[^>\"'])*)";
    static readonly Regex PackageElement = new(@"<(?<kind>PackageReference|PackageVersion|GlobalPackageReference)\b" + Attributes + ">", RegexOptions.CultureInvariant);
    static readonly Regex PackageId = new(@"\b(?:Include|Update)\s*=\s*(?:""(?<v>[^""]*)""|'(?<v>[^']*)')", RegexOptions.CultureInvariant);
    static readonly Regex VersionAttribute = new(@"\bVersion\s*=\s*(?:""(?<v>[^""]*)""|'(?<v>[^']*)')", RegexOptions.CultureInvariant);
    static readonly Regex VersionOverride = new(@"\bVersionOverride\s*=\s*(?:""(?<v>[^""]*)""|'(?<v>[^']*)')", RegexOptions.CultureInvariant);
    static readonly Regex VersionChild = new(@"<Version(?:Override)?\s*>(?<v>[^<]*)</Version", RegexOptions.CultureInvariant);
    static readonly Regex Condition = new(@"\bCondition\s*=\s*(?:""(?<v>[^""]*)""|'(?<v>[^']*)')", RegexOptions.CultureInvariant);
    static readonly Regex RollForward = new(@"<RollForward\b[^>]*>\s*(?<v>[A-Za-z]+)\s*</RollForward>", RegexOptions.CultureInvariant);
    static readonly Regex ProgramOutput = new(@"<OutputType\b[^>]*>\s*(?:Win)?Exe\s*</OutputType>", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    static readonly Regex HistoryFile = new(@"^(?:CHANGELOG|HISTORY|NOTES).*\.md$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    static readonly Regex LockFile = new(@"^packages.*\.lock\.json$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    static readonly Regex WorkflowValue = new(@"^[ \t]*(?:-[ \t]+)?[A-Za-z0-9_-]*dotnet[A-Za-z0-9_-]*[ \t]*:[ \t]*(?<q>[""']?)(?<v>[0-9][0-9A-Za-z.\-]*)\k<q>[ \t]*(?:[ \t]#[^\r\n]*)?\r?$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Multiline);
    static readonly Regex SaysDotnet = new(@"dotnet|\.NET", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    // docs wrap, so a space may be a line break
    const string Gap = @"(?:[ \t]+|[ \t]*\r?\n[ \t]*)";
    /// <summary>".NET ", ".NET SDK ", "the ASP.NET Core Runtime " up to its version number.</summary>
    const string DotNet = @"(?<!\w)(?:ASP)?\.NET(?:" + Gap + "(?:SDK|Runtime|Desktop|Core|version))*" + Gap + "?v?";
    const string NumberEnds = @"(?!\w|\.[0-9])";

    /// <summary>One edit in a file: the characters it replaces and what the report calls it.</summary>
    sealed record Edit(int Start, int Length, string New, string Label);

    /// <summary>A text file read once. Lines are numbered from 1; an edit never adds or removes one.</summary>
    sealed class Source(string path, string relative, string text, bool utf8, bool project, bool workflow)
    {
        readonly int[] starts = new[] { 0 }.Concat(Enumerable.Range(0, text.Length).Where(i => text[i] == '\n').Select(i => i + 1)).ToArray();
        public string Path => path;
        public string Relative => relative;
        public string Text => text;
        public bool Utf8 => utf8;
        public bool IsProject => project;
        public bool IsWorkflow => workflow;
        public string Name => System.IO.Path.GetFileName(path);
        public bool IsGlobalJson => Name.Equals("global.json", StringComparison.OrdinalIgnoreCase);
        public List<Edit> Edits { get; } = new();
        /// <summary>Lines with an entry of their own, which the list of other mentions leaves out.</summary>
        public HashSet<int> Listed { get; } = new();

        public int Line(int index)
        {
            var i = Array.BinarySearch(starts, index);
            return i >= 0 ? i + 1 : ~i;
        }

        public string At(int index) => $"{Common.OneLine(relative)}:{Line(index)}";

        /// <summary>The file with its edits made.</summary>
        public string Edited()
        {
            var sb = new StringBuilder(text);
            foreach (var e in Edits.OrderByDescending(e => e.Start)) sb.Remove(e.Start, e.Length).Insert(e.Start, e.New);
            return sb.ToString();
        }
    }

    sealed record NamedPackage(string Id, string Version);

    /// <summary>The whole report: what would change, what is left by hand, and what stops it.</summary>
    sealed class Plan
    {
        public List<Source> Files { get; } = new();
        public List<(string Relative, int Line, string Text)> ByHand { get; } = new();
        public List<string> History { get; } = new();
        public List<string> Warnings { get; } = new();
        public List<string> Problems { get; } = new();
        public bool StepsToPaste { get; set; }

        public void Hand(Source f, int index, string text)
        {
            var line = f.Line(index);
            f.Listed.Add(line);
            ByHand.Add((f.Relative, line, text));
        }
    }

    public static int Run(ParsedArgs p, TextWriter stdout)
    {
        var from = p.Get("--from");
        var to = p.Get("--to");
        var sdk = p.Get("--sdk");
        var runtimeConfig = p.Get("--runtimeconfig");
        if (to == null) return Cannot(stdout, "say which .NET version to move to with --to, for example: --to net10.0");
        if (Major(to) is not { } toMajor) return Cannot(stdout, NotATarget("--to", to, "net10.0"));
        if (runtimeConfig != null)
        {
            var extra = new[] { "--from", "--sdk" }.Where(o => p.Get(o) != null).Concat(p.GetAll("--package").Count > 0 ? new[] { "--package" } : Array.Empty<string>())
                .Concat(p.Has("--write") ? new[] { "--write" } : Array.Empty<string>()).ToList();
            if (extra.Count > 0) return Cannot(stdout, $"--runtimeconfig only checks and takes --to alone; leave out {string.Join(", ", extra)}");
        }
        else
        {
            if (from == null) return Cannot(stdout, "say which .NET version the tool is on now with --from, for example: --from net9.0");
        }

        var target = Path.GetFullPath(p.Positionals.Count > 0 ? p.Positionals[0] : ".");
        var root = File.Exists(target) ? Path.GetDirectoryName(target)! : target;
        if (!Directory.Exists(root)) return Cannot(stdout, $"{Common.OneLine(root)} isn't a folder. Give the tool's folder (the one with its project, README and .github)");
        if (runtimeConfig != null) return CheckRuntime(stdout, root, to, toMajor, Path.GetFullPath(runtimeConfig));

        if (Major(from!) is not { } fromMajor) return Cannot(stdout, NotATarget("--from", from!, "net9.0"));
        if (toMajor <= fromMajor) return Cannot(stdout, $"--to {to} must be higher than --from {from}");
        if (sdk != null && (FullSdk.Match(sdk) is not { Success: true } s || int.Parse(s.Groups[1].Value) != toMajor))
            return Cannot(stdout, $"--sdk {sdk} isn't a full SDK version of {to}, for example: --sdk {toMajor}.0.405 (dotnet --list-sdks shows yours)");
        var packages = new List<NamedPackage>();
        foreach (var raw in p.GetAll("--package"))
        {
            var eq = raw.IndexOf('=');
            if (eq <= 0 || !NewVersion.IsMatch(raw[(eq + 1)..].Trim()))
                return Cannot(stdout, $"--package {raw} isn't <id>=<version> with one version (a pin's brackets stay as they are in the project), for example: --package xunit=2.9.3");
            var named = new NamedPackage(raw[..eq].Trim(), raw[(eq + 1)..].Trim());
            if (packages.Any(x => x.Id.Equals(named.Id, StringComparison.OrdinalIgnoreCase)))
                return Cannot(stdout, $"--package names {named.Id} twice; give each package once");
            packages.Add(named);
        }

        var plan = new Plan();
        ReadFiles(root, plan, new Mentions(fromMajor), packages);
        if (!plan.Files.Any(f => f.IsProject) && plan.Problems.Count == 0)
            return Cannot(stdout, $"{Common.OneLine(root)} holds no .NET project file (.csproj, .fsproj, .vbproj, .props or .targets). Give the tool's folder");

        var write = p.Has("--write");
        stdout.WriteLine($"retarget: {Common.OneLine(root)}");
        stdout.WriteLine($"  target: {from} to {to}, {(sdk != null ? "SDK " + sdk : "no --sdk given")}");
        if (!write) stdout.WriteLine("  dry run: nothing is written (add --write to change the files)");
        MakePlan(plan, from!, fromMajor, to, toMajor, sdk, packages, File.Exists(Path.Combine(root, "global.json")));

        var changed = plan.Files.Where(f => f.Edits.Count > 0).ToList();
        foreach (var f in changed) stdout.WriteLine($"changed  {Common.OneLine(f.Relative)}: {Labels(f)}");
        foreach (var (relative, line, text) in plan.ByHand.OrderBy(b => b.Relative, StringComparer.Ordinal).ThenBy(b => b.Line))
            stdout.WriteLine($"by hand  {Common.OneLine(relative)}{(line > 0 ? ":" + line : "")}: {Common.OneLine(text)}");
        foreach (var h in plan.History) stdout.WriteLine($"history  {h}");
        foreach (var w in plan.Warnings) stdout.WriteLine($"WARNING  {w}");
        if (plan.StepsToPaste) stdout.WriteLine(PinSteps(sdk ?? $"{toMajor}.0.xxx"));
        foreach (var pr in plan.Problems) stdout.WriteLine($"PROBLEM  {pr}");

        var edits = changed.Sum(f => f.Edits.Count);
        var made = $"{Count(edits, "edit")} in {Count(changed.Count, "file")}; {Count(plan.ByHand.Count, "place")} left by hand";
        if (plan.Problems.Count > 0)
        {
            stdout.WriteLine($"RESULT: NOT RETARGETED ({Count(plan.Problems.Count, "problem")}; nothing written). Fix each PROBLEM line, then run again");
            return ExitCodes.Failed;
        }
        if (edits == 0)
        {
            stdout.WriteLine($"RESULT: OK, nothing to edit; {Count(plan.ByHand.Count, "place")} left by hand");
            return ExitCodes.Ok;
        }
        if (!write)
        {
            stdout.WriteLine($"RESULT: OK, dry run: would make {made}. Run again with --write to make the edits");
            return ExitCodes.Ok;
        }
        try
        {
            foreach (var f in changed) Rename.ReplaceFile(f.Path, new UTF8Encoding(false).GetBytes(f.Edited()), ".sfmb-retarget.tmp");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"retarget: {ex}");
            stdout.WriteLine($"RESULT: CANNOT WRITE ({ex.Message}). Files before it may already be edited: fix what stopped it, then run the same command again, which makes only the edits that are left");
            return ExitCodes.BadInput;
        }
        stdout.WriteLine($"RESULT: OK, made {made}. Next: go through the by hand lines, restore with the new SDK, then build and test");
        return ExitCodes.Ok;
    }

    static int Cannot(TextWriter stdout, string why)
    {
        stdout.WriteLine($"RESULT: CANNOT RETARGET ({why})");
        return ExitCodes.BadInput;
    }

    static string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";

    /// <summary>9 for net9.0; null for anything that isn't netN.0 with N 5 or more.</summary>
    static int? Major(string target) => Target.Match(target) is { Success: true } m && int.Parse(m.Groups[1].Value) is >= 5 and var n ? n : null;

    static string NotATarget(string option, string value, string example) =>
        $"{option} {value} isn't a .NET version this command moves between: it takes netN.0 with N 5 or more and no platform after it, for example: {option} {example}";

    static string Labels(Source f)
    {
        var parts = f.Edits.OrderBy(e => e.Start).GroupBy(e => e.Label).Select(g =>
            g.Key == SdkLabel ? Count(g.Count(), "SDK version") : g.Count() == 1 ? g.Key : $"{g.Count()} x {g.Key}");
        return Common.OneLine(string.Join(", ", parts));
    }

    const string SdkLabel = "SDK";

    /// <summary>What names the old .NET version in text.</summary>
    sealed class Mentions(int major)
    {
        readonly Regex sure = new(
            $@"(?<![A-Za-z0-9])net{major}\.0(?!\.?[0-9]|[A-Za-z])" +
            $@"|{DotNet}{major}(?:\.0(?:\.[0-9]+)?)?{NumberEnds}" +
            $@"|dotnet/(?:[a-z\-]+[:/])?{major}(?:\.0(?:\.[0-9]+)?)?{NumberEnds}" +
            $@"|(?<![A-Za-z0-9_])NET{major}_0(?!\w)" +   // #if NET9_0 (NET9_0_OR_GREATER stays true on a newer target)
            $@"|(?<![A-Za-z0-9])(?:dotnet|aspnetcore)(?:-[a-z]+)*[-@]{major}(?:\.0(?:\.[0-9]+)?)?{NumberEnds}" +
            $@"|Microsoft\.DotNet\.[a-z.]+\.{major}{NumberEnds}|-channel[ \t]+{major}\.0{NumberEnds}" +
            $@"|(?<![0-9A-Za-z_.])v?{major}\.0\.(?:x|[0-9]xx|[0-9]{{3}}){NumberEnds}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        // 9.x may be another program's version, so the line must say dotnet or .NET
        readonly Regex wide = new($@"(?<![0-9A-Za-z_.])v?{major}\.x(?!\w)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        // 9, 9.0 or 9.x in a workflow's list under a key that names dotnet: [8.0, 9.0], or lines that each hold one version
        readonly Regex entry = new($@"(?<![0-9A-Za-z_.])(?={major})(?<=dotnet[\w-]*[ \t]*:[ \t]*(?:\[[^\]]*|[|>]?[+-]?[ \t]*(?:#[^\n]*)?\r?\n(?:{Entry}[0-9][\w.\-]*[""']?[ \t]*(?:#[^\n]*)?\r?\n)*{Entry})){major}(?:\.0|\.x)?{NumberEnds}",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        const string Entry = @"[ \t]*(?:-[ \t]+)?[""']?";

        public IEnumerable<int> In(string text, bool workflow) =>
            sure.Matches(text).Select(m => m.Index)
                .Concat(wide.Matches(text).Select(m => m.Index).Where(i => SaysDotnet.IsMatch(LineAt(text, i))))
                .Concat(workflow ? entry.Matches(text).Select(m => m.Index) : Array.Empty<int>());
    }

    static string LineAt(string text, int index)
    {
        var start = index == 0 ? 0 : text.LastIndexOf('\n', index - 1) + 1;
        var end = text.IndexOf('\n', index);
        return text[start..(end < 0 ? text.Length : end)].TrimEnd('\r');
    }

    /// <summary>The line an index is on, for the report: trimmed, and a long one cut to the part around the index.</summary>
    static string Shown(string text, int index)
    {
        var line = LineAt(text, index);
        if (line.Trim().Length <= MaxLineShown) return line.Trim().TrimStart('\uFEFF');
        var at = index - (index == 0 ? 0 : text.LastIndexOf('\n', index - 1) + 1);
        var start = Math.Clamp(at - MaxLineShown / 2, 0, line.Length - MaxLineShown);
        return (start > 0 ? "..." : "") + line.Substring(start, MaxLineShown).Trim() + (start + MaxLineShown < line.Length ? "..." : "");
    }

    /// <summary>Reads the folder's text files as rename does, with .github/workflows too. A project file, workflow or
    /// global.json that needs a change but isn't UTF-8 is a PROBLEM; other text that isn't is only listed.</summary>
    static void ReadFiles(string root, Plan plan, Mentions old, IReadOnlyList<NamedPackage> packages)
    {
        var workflows = Path.Combine(root, ".github", "workflows");
        var files = Rename.Files(root, Rename.Folders(root)).Select(f => (Path: f, Workflow: false));
        if (IsPlainFolder(Path.Combine(root, ".github")) && IsPlainFolder(workflows))
            files = files.Concat(Rename.Files(workflows, Array.Empty<string>())
                .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".yml" or ".yaml").Select(f => (Path: f, Workflow: true)));
        foreach (var (file, workflow) in files)
        {
            var ext = Path.GetExtension(file);
            if (!Rename.TextExtensions.Contains(ext) && !MoreTextExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase)
                && !Path.GetFileName(file).Equals("Dockerfile", StringComparison.OrdinalIgnoreCase)) continue;
            if (Log.FilePath is { } logPath && string.Equals(Path.GetFullPath(file), logPath, StringComparison.OrdinalIgnoreCase)) continue;
            var rel = Path.GetRelativePath(root, file);
            if (new FileInfo(file).Length > Rename.MaxTextBytes) { Log.Write($"retarget: {rel} skipped (over 16 MB)"); continue; }
            var data = Rename.ReadBytes(file);
            if (data == null && Rename.IsReportBeingWritten(file)) { Log.Write($"retarget: {rel} skipped (a report being written)"); continue; }
            if (data == null) { plan.Warnings.Add($"{Common.OneLine(rel)} couldn't be read; not changed or searched"); continue; }
            var text = Decode(data, out var utf8);
            if (text == null) { Log.Write($"retarget: {rel} skipped (binary)"); continue; }
            if (Rename.OwnOutput.IsMatch(text)) { Log.Write($"retarget: {rel} skipped (sf-mod-build's own report or log)"); continue; }
            var source = new Source(file, rel, text, utf8, ProjectExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase), workflow);
            if (!utf8 && (source.IsProject || source.IsWorkflow || source.IsGlobalJson))
            {
                if (old.In(text, workflow).Any() || packages.Any(k => text.Contains(k.Id, StringComparison.OrdinalIgnoreCase)))
                    plan.Problems.Add($"{Common.OneLine(rel)} isn't UTF-8 text and names the old version or a package, which can't be changed; save it as UTF-8 and run again");
                continue;
            }
            plan.Files.Add(source);
        }
    }

    static bool IsPlainFolder(string dir) => Directory.Exists(dir) && !File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint);

    /// <summary>A file's text: UTF-8, UTF-16 with its mark, or else one character for each byte (enough to find a version
    /// number in it); null for a binary file.</summary>
    static string? Decode(byte[] data, out bool utf8)
    {
        utf8 = false;
        if (data is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(data, 2, data.Length - 2);
        if (data is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2);
        if (data.AsSpan().IndexOf((byte)0) >= 0) return null;
        try
        {
            var text = new UTF8Encoding(false, true).GetString(data);
            utf8 = true;
            return text;
        }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(data); }
    }

    static void MakePlan(Plan plan, string from, int fromMajor, string to, int toMajor, string? sdk, IReadOnlyList<NamedPackage> packages, bool ownGlobalJson)
    {
        var projects = plan.Files.Where(f => f.IsProject).ToList();
        var changed = new HashSet<(string Id, string OldVersion)>();
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var versioned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in projects)
        {
            PlanTargets(plan, f, from, to);
            PlanPackages(plan, f, to, packages, changed, found, versioned);
        }
        PlanRollForward(plan, projects, from, to);
        foreach (var k in packages)
        {
            if (!found.Contains(k.Id)) plan.Problems.Add($"no project file has the package {k.Id}; check its spelling, or leave that --package out");
            else if (!versioned.Contains(k.Id)) plan.Problems.Add($"the package {k.Id} has no version in any project file here, so there is nothing to change; leave that --package out");
        }

        foreach (var f in plan.Files.Where(f => f.IsWorkflow))
        {
            PlanWorkflow(plan, f, fromMajor, toMajor, sdk);
            if (!ownGlobalJson && f.Text.Contains("actions/setup-dotnet", StringComparison.OrdinalIgnoreCase) && !f.Text.Contains("global.json", StringComparison.OrdinalIgnoreCase))
            {
                plan.Warnings.Add($"{Common.OneLine(f.Relative)} sets up .NET but makes no global.json, so when the runner also has a newer SDK, dotnet uses that one. Paste the two steps below, the first before setup-dotnet and the second after it{(sdk == null ? $", with your SDK version in place of {toMajor}.0.xxx" : "")}");
                plan.StepsToPaste = true;
            }
        }
        foreach (var f in plan.Files.Where(f => f.IsGlobalJson)) PlanGlobalJson(plan, f, fromMajor, sdk);
        PlanMentions(plan, projects, from, fromMajor, changed, sdk);
    }

    static void PlanTargets(Plan plan, Source f, string from, string to)
    {
        var comments = Comments(f.Text);
        var value = Regex.Escape(from) + @"(?=(?:-[A-Za-z0-9.]+)?\s*</TargetFramework>)";
        foreach (Match m in Regex.Matches(f.Text, @"(?<=<TargetFramework(?:\s[^<>]*)?>\s*)" + value, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase))
            if (!comments(m.Index)) f.Edits.Add(new Edit(m.Index, m.Length, to, "TargetFramework"));
        foreach (Match m in Regex.Matches(f.Text, @"<TargetFrameworks\b[^<>]*>(?<v>[^<]*)</TargetFrameworks>", RegexOptions.CultureInvariant))
            if (!comments(m.Index) && NamesTarget(m.Groups["v"].Value, from))
                plan.Hand(f, m.Index, $"TargetFrameworks {m.Groups["v"].Value.Trim()} (more than one target: add {to} or replace {from} yourself)");
        foreach (Match m in Condition.Matches(f.Text))
            if (!comments(m.Index) && NamesTarget(m.Groups["v"].Value, from))
                plan.Hand(f, m.Index, $"a Condition names {from}: {m.Groups["v"].Value.Trim()}");
    }

    static bool NamesTarget(string value, string target) =>
        Regex.IsMatch(value, "(?<![A-Za-z0-9])" + Regex.Escape(target) + "(?![0-9A-Za-z.])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>True for an index inside an XML comment of the text.</summary>
    static Func<int, bool> Comments(string text)
    {
        var spans = XmlComment.Matches(text).Select(m => (m.Index, End: m.Index + m.Length)).ToList();
        return i => spans.Any(s => i >= s.Index && i < s.End);
    }

    static void PlanPackages(Plan plan, Source f, string to, IReadOnlyList<NamedPackage> packages, HashSet<(string Id, string OldVersion)> changed, HashSet<string> found, HashSet<string> versioned)
    {
        var comments = Comments(f.Text);
        foreach (Match m in PackageElement.Matches(f.Text))
        {
            if (comments(m.Index)) continue;
            var attrs = m.Groups["attrs"];
            if (PackageId.Match(attrs.Value) is not { Success: true } idMatch) continue;
            var id = idMatch.Groups["v"].Value.Trim();
            var named = packages.FirstOrDefault(k => k.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (named != null) found.Add(id);
            var attribute = VersionAttribute.Match(attrs.Value);
            var at = attrs.Index + attribute.Groups["v"].Index;
            var version = attribute.Groups["v"].Value;
            var other = VersionOverride.Match(attrs.Value).Groups["v"];
            if (!attribute.Success && other.Success) (at, version) = (attrs.Index + other.Index, other.Value);
            else if (!attribute.Success)
            {
                // a version of its own line: <PackageReference Include="..."><Version>1.0.0</Version></PackageReference>
                var end = attrs.Value.TrimEnd().EndsWith('/') ? -1 : f.Text.IndexOf("</" + m.Groups["kind"].Value, m.Index, StringComparison.Ordinal);
                var child = end < 0 ? Match.Empty : VersionChild.Match(f.Text, m.Index, end - m.Index);
                if (!child.Success) continue;   // its version is in another file (Directory.Packages.props)
                (at, version) = (child.Groups["v"].Index, child.Groups["v"].Value);
            }
            f.Listed.Add(f.Line(at));
            var one = attribute.Success ? EditableVersion.Match(version) : Match.Empty;
            if (one.Success && one.Groups[1].Value.Contains('[') != one.Groups[3].Value.Contains(']')) one = Match.Empty;
            if (named == null)
            {
                plan.Hand(f, at, $"package {id} {version.Trim()} (not named with --package; check that it works on {to})");
                continue;
            }
            versioned.Add(id);
            if (!one.Success)
            {
                plan.Problems.Add($"{f.At(at)}: the version of {Common.OneLine(id)} is {Common.OneLine(version.Trim())}{(attribute.Success ? ", which isn't one version" : ", not in a Version=\"...\" attribute")}, so it can't be changed for you; change it by hand and leave that --package out");
                continue;
            }
            var old = one.Groups[2].Value;
            if (old.Equals(named.Version, StringComparison.OrdinalIgnoreCase)) continue;
            changed.Add((named.Id, old));
            var pin = one.Groups[1].Value.Contains('[');
            string Shape(string v) => pin ? $"[{v}]" : v;
            f.Edits.Add(new Edit(at + one.Groups[2].Index, old.Length, named.Version, $"{id} {Shape(old)} -> {Shape(named.Version)}"));
        }
    }

    /// <summary>A program without RollForward starts only on its own major .NET version, which the docs must not
    /// contradict, so each program's setting (or its absence) is listed.</summary>
    static void PlanRollForward(Plan plan, List<Source> projects, string from, string to)
    {
        static bool Shared(Source f) => Path.GetExtension(f.Path).ToLowerInvariant() is ".props" or ".targets";
        // one set in Directory.Build.props counts for every project, and so does a target set there
        var (sharedSet, sharedTarget) = (false, false);
        bool Moves(Source f) => NamesTarget(f.Text, from) || NamesTarget(f.Text, to);
        foreach (var f in projects.OrderBy(f => !Shared(f)))
        {
            var comments = Comments(f.Text);
            var set = RollForward.Matches(f.Text).Where(m => !comments(m.Index)).ToList();
            foreach (var m in set)
                plan.Hand(f, m.Index, $"RollForward is {m.Groups["v"].Value}: {NewerWord(m.Groups["v"].Value)}; check that the docs say the same");
            if (Shared(f)) { sharedSet |= set.Count > 0; sharedTarget |= Moves(f); continue; }
            if (set.Count > 0 || sharedSet || !ProgramOutput.IsMatch(f.Text) || !(Moves(f) || (sharedTarget && !f.Text.Contains("<TargetFramework", StringComparison.Ordinal)))) continue;
            plan.ByHand.Add((f.Relative, 0, "no RollForward: unless .NET is built in, the program starts only on its own major .NET version, not a newer one. <RollForward>Major</RollForward> allows a newer one; check that the docs say the same"));
        }
    }

    static bool AllowsNewer(string? rollForward) => rollForward != null && (rollForward.Equals("Major", StringComparison.OrdinalIgnoreCase) || rollForward.Equals("LatestMajor", StringComparison.OrdinalIgnoreCase));

    static string NewerWord(string rollForward) => AllowsNewer(rollForward)
        ? "the program also starts on a newer major .NET version"
        : "the program starts only on its own major .NET version, not a newer one";

    static void PlanWorkflow(Plan plan, Source f, int fromMajor, int toMajor, string? sdk)
    {
        foreach (Match m in WorkflowValue.Matches(f.Text))
        {
            var v = m.Groups["v"];
            if (v.Value == $"{fromMajor}" || v.Value == $"{fromMajor}.0") plan.Hand(f, v.Index, Shown(f.Text, v.Index));
            else if (v.Value.Equals($"{fromMajor}.0.x", StringComparison.OrdinalIgnoreCase)) f.Edits.Add(new Edit(v.Index, v.Length, sdk ?? $"{toMajor}.0.x", SdkLabel));
            else if (v.Value.Equals($"{fromMajor}.x", StringComparison.OrdinalIgnoreCase)) f.Edits.Add(new Edit(v.Index, v.Length, sdk ?? $"{toMajor}.x", SdkLabel));
            else if (FullSdk.IsMatch(v.Value)) PlanExactSdk(plan, f, v.Index, v.Value, fromMajor, sdk);
        }
    }

    /// <summary>An exact SDK version of the old .NET (9.0.321) becomes --sdk; without it, it is listed.</summary>
    static void PlanExactSdk(Plan plan, Source f, int index, string value, int fromMajor, string? sdk)
    {
        if (!value.StartsWith($"{fromMajor}.", StringComparison.Ordinal)) return;
        if (sdk != null) f.Edits.Add(new Edit(index, value.Length, sdk, SdkLabel));
        else plan.Hand(f, index, $"SDK {value} is an exact version; give --sdk to change it");
    }

    /// <summary>global.json's sdk.version, found by its place in the JSON, so another "version" in the file stays.
    /// Every value there is an SDK version, 9.0.0 (with a rollForward: any .NET 9 SDK) too.</summary>
    static void PlanGlobalJson(Plan plan, Source f, int fromMajor, string? sdk)
    {
        var mark = f.Text.StartsWith('\uFEFF') ? 1 : 0;
        var bytes = Encoding.UTF8.GetBytes(f.Text[mark..]);
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        try
        {
            string? top = null;
            while (reader.Read())
            {
                if (reader.TokenType != JsonTokenType.PropertyName) continue;
                if (reader.CurrentDepth == 1) top = reader.GetString();
                if (reader.CurrentDepth != 2 || top != "sdk" || reader.GetString() != "version") continue;
                if (!reader.Read() || reader.TokenType != JsonTokenType.String) return;
                var start = mark + Encoding.UTF8.GetCharCount(bytes, 0, (int)reader.TokenStartIndex) + 1;
                var value = reader.GetString()!;
                if (string.CompareOrdinal(f.Text, start, value, 0, value.Length) == 0) PlanExactSdk(plan, f, start, value, fromMajor, sdk);
                return;
            }
        }
        catch (JsonException e) { plan.ByHand.Add((f.Relative, 0, $"isn't JSON that can be read ({e.Message}), so its SDK version wasn't looked for")); }
    }

    /// <summary>Every place that still names the old .NET version, or a named package's old one, once the edits are made.</summary>
    static void PlanMentions(Plan plan, List<Source> projects, string from, int fromMajor, HashSet<(string Id, string OldVersion)> changed, string? sdk)
    {
        var old = new Mentions(fromMajor);
        var packageVersion = changed.Count == 0 ? null : new Regex(@"(?<![0-9A-Za-z_.])v?(?:" + string.Join("|", changed.Select(c => Regex.Escape(c.OldVersion)).Distinct()) + @")(?!\w|\.[0-9])", RegexOptions.CultureInvariant);
        var lockTarget = new Regex("\"" + Regex.Escape(from) + "(?:-[^\"/]*)?(?:/[^\"]*)?\"\\s*:", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        foreach (var f in plan.Files)
        {
            if (LockFile.IsMatch(f.Name))
            {
                // a changed package makes it out of date whatever its project's target is
                var package = changed.Select(c => c.Id).FirstOrDefault(id => Regex.IsMatch(f.Text, "\"" + Regex.Escape(id) + "\"\\s*:\\s*\\{", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase));
                var why = lockTarget.IsMatch(f.Text) ? $"made for {from}" : package != null ? $"has the old {package}" : null;
                if (why == null) continue;
                var with = $"--force-evaluate with {(sdk != null ? "SDK " + sdk : "the SDK your CI uses")}";
                var beside = projects.Where(x => Path.GetDirectoryName(x.Path) == Path.GetDirectoryName(f.Path) && Path.GetExtension(x.Path).EndsWith("proj", StringComparison.OrdinalIgnoreCase)).ToList();
                var project = beside.Count == 1 ? beside[0].Relative : "<its project>";
                plan.ByHand.Add((f.Relative, 0, f.Name.Equals("packages.lock.json", StringComparison.OrdinalIgnoreCase)
                    ? $"{why}; run dotnet restore {project} {with}"
                    : $"{why}; only the command that names this file (NuGetLockFilePath) makes it, so run that command as a dotnet restore {with}"));
                continue;
            }
            // edits never add or remove a line, so line numbers are the same in the text before them
            var text = f.Edited();
            var edited = new Source(f.Path, f.Relative, text, f.Utf8, f.IsProject, f.IsWorkflow);
            var changedLines = f.Edits.Select(e => f.Line(e.Start)).ToHashSet();
            var hits = old.In(text, f.IsWorkflow).Select(i => (Line: edited.Line(i), Index: i))
                .Concat(packageVersion == null ? Array.Empty<(int, int)>() : packageVersion.Matches(text).Select(m => (Line: edited.Line(m.Index), m.Index)).Where(h => !changedLines.Contains(h.Line)))
                .Where(h => !f.Listed.Contains(h.Line))
                .GroupBy(h => h.Line).Select(g => g.MinBy(h => h.Index)).OrderBy(h => h.Line).ToList();
            if (hits.Count == 0) continue;
            if (HistoryFile.IsMatch(f.Name))
                plan.History.Add($"{Common.OneLine(f.Relative)}: {hits.Count} {(hits.Count == 1 ? "line names" : "lines name")} the old .NET or package versions; not listed");
            else
                foreach (var (line, index) in hits) plan.ByHand.Add((f.Relative, line, Shown(text, index)));
        }
    }

    /// <summary>The two workflow steps that make dotnet use one SDK, as sf-mod-build's own ci.yml has them.</summary>
    static string PinSteps(string sdk) => string.Join(Environment.NewLine,
        "      - name: Pin the .NET SDK (global.json)",
        "        shell: bash",
        "        run: printf '{\"sdk\":{\"version\":\"%s\",\"rollForward\":\"disable\"}}\\n' \"" + sdk + "\" > global.json",
        "      - name: The pinned SDK is the one in use",
        "        shell: bash",
        "        run: v=$(dotnet --version); [ \"$v\" = \"" + sdk + "\" ] || { echo \"dotnet uses SDK $v, not " + sdk + "\"; exit 1; }");

    // ---- the runtime check (--runtimeconfig)

    static readonly Regex AnyVersion = new($@"{DotNet}(?<n>[0-9]+)(?:\.[0-9]+)*(?!\w)|(?<![A-Za-z0-9])net(?<n>[0-9]+)\.0(?!\.?[0-9]|[A-Za-z])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    /// <summary>".NET 10 or later", ".NET 10 runtime (or a newer .NET)", ".NET 10+". Only words may stand between, so
    /// ".NET 10 on Windows 10 or later" isn't one.</summary>
    static readonly Regex OrNewer = new($@"{DotNet}(?<n>[0-9]+)(?:\.[0-9]+)*(?:\+|[)*_`]*,?(?:{Gap}[A-Za-z()*_`\-]+,?){{0,5}}?{Gap}\(?(?:or{Gap}(?:(?:a|any){Gap})?(?:later|newer|higher|above|greater|up)|and{Gap}(?:later|newer|higher|above|up(?!{Gap}to\b)))\b)",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    static readonly Regex SentenceEnd = new(@"[.!?][)*""'`]*\s|\n[ \t]*\r?\n|\n[ \t]*(?:[-*#>|]|[0-9]+\.)[ \t]", RegexOptions.CultureInvariant);
    static readonly Regex AboutBuilding = new(@"\b(?:SDK|build|builds|building|compile|compiling|from\s+source)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    static readonly Regex Negation = new(@"\b(?:not|never|cannot)\b|n['\u2019]t\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    static readonly Regex HeadingLine = new(@"^#{1,6}[ \t][^\n]*", RegexOptions.CultureInvariant | RegexOptions.Multiline);
    static readonly string[] RollForwardValues = { "LatestPatch", "Minor", "LatestMinor", "Major", "LatestMajor", "Disable" };

    static int CheckRuntime(TextWriter stdout, string root, string to, int toMajor, string file)
    {
        if (!File.Exists(file))
            return Cannot(stdout, $"{Common.OneLine(file)} isn't a file. Build the program, then give its <program>.runtimeconfig.json (in bin\\Release\\{to}\\; for a single-file exe, in the <rid> folder there)");
        if (ReadRuntimeConfig(file) is not { } config)
            return Cannot(stdout, $"{Common.OneLine(file)} isn't a runtimeconfig.json that names a .NET version. Give the <program>.runtimeconfig.json that dotnet build or publish made");
        var name = Common.OneLine(Path.GetFileName(file));
        stdout.WriteLine($"retarget: {Common.OneLine(root)}");
        stdout.WriteLine($"  runtime check of {Common.OneLine(file)} for {to}; nothing is written");

        var newer = config.Included || AllowsNewer(config.RollForward);
        var needs = config.Included ? $"The program has .NET {config.Major} inside it; no .NET has to be installed."
            : AllowsNewer(config.RollForward) ? $"The program needs the .NET {config.Major} runtime or a newer one."
            : "Disable".Equals(config.RollForward, StringComparison.OrdinalIgnoreCase) ? $"The program needs exactly the .NET {config.Version} runtime."
            : $"The program needs the .NET {config.Major} runtime; a newer major version alone won't run it.";
        stdout.WriteLine($"runtime  {needs}");

        var problems = new List<string>();
        var checks = new List<string>();
        if (config.Major != toMajor) problems.Add($"{name} is for .NET {config.Major}, not {to}. Give the file from the {to} build, or build the program again");
        foreach (var doc in new[] { "README.md", "AGENTS.md" })
        {
            var path = Path.Combine(root, doc);
            if (!File.Exists(path)) continue;
            if (Rename.ReadBytes(path) is not { } data || Decode(data, out _) is not { } text)
            {
                problems.Add($"{doc} couldn't be read, so it wasn't checked");
                continue;
            }
            var source = new Source(path, doc, text, true, false, false);
            foreach (Match m in OrNewer.Matches(text))
            {
                // about building it, or what doesn't work, or a program with .NET inside (it runs anywhere), or true: only listed, below
                var holds = config.Included || (newer && int.TryParse(m.Groups["n"].Value, out var n) && n >= config.Major);
                if (holds || AboutBuilding.IsMatch(Sentence(text, m)) || Negation.IsMatch(Sentence(text, m, before: true)) || AboutBuilding.IsMatch(Heading(text, m)) || !source.Listed.Add(source.Line(m.Index))) continue;
                var says = Regex.Replace(m.Value, @"\s+", " ");
                problems.Add($"{source.At(m.Index)}: says \"{Common.OneLine(says)}\", which {name} doesn't allow. Say \"{needs}\"{(newer ? "" : " Or put <RollForward>Major</RollForward> in the project and build again")}");
            }
            foreach (var line in AnyVersion.Matches(text).GroupBy(m => source.Line(m.Index)).Where(g => !source.Listed.Contains(g.Key)))
                checks.Add($"{doc}:{line.Key}: {Common.OneLine(Shown(text, line.First().Index))}");
        }
        foreach (var c in checks) stdout.WriteLine($"check    {c}");
        foreach (var pr in problems) stdout.WriteLine($"PROBLEM  {pr}");
        var left = checks.Count == 0 ? "" : $"; {Count(checks.Count, "line")} to check by hand";
        stdout.WriteLine(problems.Count > 0
            ? $"RESULT: NOT OK ({Count(problems.Count, "problem")}){left}"
            : $"RESULT: OK, the program is for {to} and no doc promises a .NET version it won't start on{left}");
        return problems.Count > 0 ? ExitCodes.Failed : ExitCodes.Ok;
    }

    /// <summary>The sentence a match stands in: from the end of the one before it (or a blank line, list entry or
    /// heading) to its own end, or with <paramref name="before"/> only to the match.</summary>
    static string Sentence(string text, Match m, bool before = false)
    {
        var start = 0;
        foreach (Match e in SentenceEnd.Matches(text))
        {
            if (e.Index + e.Length <= m.Index) { start = e.Index + e.Length; continue; }
            if (before) break;
            if (e.Index >= m.Index + m.Length) return text[start..e.Index];
        }
        return before ? text[start..m.Index] : text[start..];
    }

    /// <summary>The Markdown heading a match stands under; empty when there is none.</summary>
    static string Heading(string text, Match m) => HeadingLine.Matches(text).LastOrDefault(h => h.Index < m.Index)?.Value ?? "";

    sealed record RuntimeConfig(int Major, string Version, string? RollForward, bool Included);

    /// <summary>What a runtimeconfig.json says the program needs; null when it isn't one.</summary>
    static RuntimeConfig? ReadRuntimeConfig(string file)
    {
        if (Rename.ReadBytes(file) is not { } data) return null;
        try
        {
            using var json = JsonDocument.Parse(data is [0xEF, 0xBB, 0xBF, ..] ? data.AsMemory(3) : data, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (Get(json.RootElement, "runtimeOptions", JsonValueKind.Object) is not { } options) return null;
            var rollForward = Get(options, "rollForward", JsonValueKind.String)?.GetString();
            if (rollForward != null && !RollForwardValues.Contains(rollForward, StringComparer.OrdinalIgnoreCase)) return null;
            var included = Get(options, "includedFrameworks", JsonValueKind.Array);
            var frameworks = (included ?? Get(options, "frameworks", JsonValueKind.Array))?.EnumerateArray().ToList() ?? new();
            if (Get(options, "framework", JsonValueKind.Object) is { } single) frameworks.Add(single);
            // every framework of a program (NETCore, WindowsDesktop, AspNetCore) has the same major version
            foreach (var framework in frameworks)
                if (Get(framework, "version", JsonValueKind.String)?.GetString() is { } version && int.TryParse(version.Split('.')[0], out var major))
                    return new RuntimeConfig(major, version, rollForward, included != null);
            return null;
        }
        catch (JsonException) { return null; }
    }

    static JsonElement? Get(JsonElement parent, string name, JsonValueKind kind) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var v) && v.ValueKind == kind ? v : null;
}
