// sf-mod-build retarget [folder] --from net9.0 --to net10.0 [--sdk <version>] [--write]: moves a .NET tool's folder from
// one .NET version to the next. It edits only the two kinds of place where the value can mean one thing: TargetFramework,
// and the SDK version in .github/workflows and global.json. Every other place that names the old version (docs, output
// paths, lock files, conditions, lists of targets or SDKs) and every package version is listed with its line, since only
// a restore can make a lock file and only the author knows which text is history. It uses no network, starts no program
// and never looks up a newest version. Without --write nothing is written.
// Exit 0 when it edited (or would edit) or found nothing to edit, places left by hand or not; 1 when a problem stopped
// it; 2 when it can't run (a wrong option or folder).
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SfModBuild;

internal static class Retarget
{
    public const string Usage =
        "usage: sf-mod-build retarget [folder] --from <netN.0> --to <netN.0> [--sdk <version>] [--write] [--verbose]\n" +
        "                             [--log <file>]\n" +
        "  moves a .NET tool's folder (such as a mod's builder) from one .NET version to the next. It edits only:\n" +
        "  - TargetFramework in .csproj, .fsproj, .vbproj, .props and .targets files (net9.0-windows keeps -windows)\n" +
        "  - the SDK version in .github/workflows (dotnet-version, dotnet-sdk-version, DOTNET_VERSION or DOTNET_SDK_VERSION)\n" +
        "    and global.json: --sdk is the new one. Without --sdk, 9.0.x becomes 10.0.x and an exact version is listed\n" +
        "    A workflow's version is listed, not edited, when that workflow also names the new .NET or a project still lists\n" +
        "    the old one in TargetFrameworks\n" +
        "  Everything else that names the old version is listed with its line for you to change: lock files (only a restore\n" +
        "  can make them), docs, scripts, output paths, conditions, TargetFrameworks, lists of SDKs, RollForward and\n" +
        "  package versions. CHANGELOG, HISTORY and NOTES files (.md) are history and get one line with a count.\n" +
        "  Only text files of the kinds the README names are searched (code, scripts, data, docs, .iss, .nuspec, Dockerfile).\n" +
        "  A workflow that sets up .NET but makes no global.json gets a WARNING with the steps to paste, or, when the\n" +
        "  folder's own global.json names no SDK version, a WARNING to add one there.\n" +
        "  without --write nothing is written: it lists what would change. It uses no network and runs no other program\n" +
        "  skipped folders: ones starting with \".\" (other than .github/workflows), bin, obj, node_modules and dist\n" +
        "  example: sf-mod-build retarget . --from net9.0 --to net10.0 --sdk 10.0.405 --write\n" +
        "  exit codes: 0 edited (or would edit), or nothing to edit, 1 a problem stopped it (nothing written),\n" +
        "  2 it couldn't run (a wrong option or folder)";

    public static readonly ArgSpec Spec = new(
        new[] { "--from", "--to", "--sdk" }, new[] { "--write" }, MaxPositionals: 1,
        Texts: new Dictionary<string, (string What, string Example)>
        {
            ["--from"] = ("the .NET version the tool is on now", "net9.0"),
            ["--to"] = ("the .NET version to move to", "net10.0"),
        });

    static readonly string[] ProjectExtensions = { ".csproj", ".fsproj", ".vbproj", ".props", ".targets" };
    /// <summary>Text files read here and not by rename: project and packaging kinds a mod doesn't have.</summary>
    static readonly string[] MoreTextExtensions = { ".fsproj", ".vbproj", ".pubxml", ".md", ".nuspec", ".iss", ".wxs", ".dockerfile" };
    const int MaxLineShown = 160;

    static readonly Regex Target = new(@"^net([0-9]{1,3})\.0$", RegexOptions.CultureInvariant);
    static readonly Regex FullSdk = new(@"^([0-9]{1,3})\.0\.[0-9]{3}(-[0-9A-Za-z.\-]+)?$", RegexOptions.CultureInvariant);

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
    /// <summary>"dotnet-version: 9.0.x" in a workflow: any one-line key that names dotnet, with its value.</summary>
    static readonly Regex WorkflowValue = new(@"^[ \t]*(?:-[ \t]+)?(?<key>[A-Za-z0-9_-]*dotnet[A-Za-z0-9_-]*)[ \t]*:[ \t]*(?<q>[""']?)(?<v>[0-9][0-9A-Za-z.\-]*)\k<q>[ \t]*(?:[ \t]#[^\r\n]*)?\r?$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Multiline);
    /// <summary>The keys whose value is an SDK version; another one may name a runtime's or a dotnet tool's.</summary>
    static readonly Regex SdkKey = new(@"^dotnet[-_](?:sdk[-_])?version$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    static readonly Regex WorkflowComment = new(@"(?<=^|[ \t])#[^\r\n]*", RegexOptions.CultureInvariant | RegexOptions.Multiline);
    static readonly Regex SaysDotnet = new(@"dotnet|\.NET|FrameworkVersion", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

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

        /// <summary>The file with its edits made.</summary>
        public string Edited()
        {
            var sb = new StringBuilder(text);
            foreach (var e in Edits.OrderByDescending(e => e.Start)) sb.Remove(e.Start, e.Length).Insert(e.Start, e.New);
            return sb.ToString();
        }
    }

    /// <summary>The whole report: what would change, what is left by hand, and what stops it.</summary>
    sealed class Plan
    {
        public List<Source> Files { get; } = new();
        public List<(string Relative, int Line, string Text)> ByHand { get; } = new();
        public List<string> History { get; } = new();
        public List<string> Warnings { get; } = new();
        public List<string> Problems { get; } = new();
        public bool StepsToPaste { get; set; }
        /// <summary>A project's TargetFrameworks names the old target, so its tests may still need the old .NET.</summary>
        public bool KeepsOld { get; set; }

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
        if (to == null) return Cannot(stdout, "say which .NET version to move to with --to, for example: --to net10.0");
        if (Major(to) is not { } toMajor) return Cannot(stdout, NotATarget("--to", to, "net10.0"));
        if (from == null) return Cannot(stdout, "say which .NET version the tool is on now with --from, for example: --from net9.0");

        var target = Path.GetFullPath(p.Positionals.Count > 0 ? p.Positionals[0] : ".");
        var root = File.Exists(target) ? Path.GetDirectoryName(target)! : target;
        if (!Directory.Exists(root)) return Cannot(stdout, $"{Common.OneLine(root)} isn't a folder. Give the tool's folder (the one with its project, README and .github)");
        if (Major(from) is not { } fromMajor) return Cannot(stdout, NotATarget("--from", from, "net9.0"));
        if (toMajor <= fromMajor) return Cannot(stdout, $"--to {to} must be higher than --from {from}");
        if (sdk != null && (FullSdk.Match(sdk) is not { Success: true } s || int.Parse(s.Groups[1].Value) != toMajor))
            return Cannot(stdout, $"--sdk {sdk} isn't a full SDK version of {to}, for example: --sdk {toMajor}.0.405 (dotnet --list-sdks shows yours)");

        var plan = new Plan();
        ReadFiles(root, plan, new Mentions(fromMajor));
        if (!plan.Files.Any(f => f.IsProject) && plan.Problems.Count == 0)
            return Cannot(stdout, $"{Common.OneLine(root)} holds no .NET project file (.csproj, .fsproj, .vbproj, .props or .targets). Give the tool's folder");

        var write = p.Has("--write");
        stdout.WriteLine($"retarget: {Common.OneLine(root)}");
        stdout.WriteLine($"  target: {from} to {to}, {(sdk != null ? "SDK " + sdk : "no --sdk given")}");
        if (!write) stdout.WriteLine("  dry run: nothing is written (add --write to change the files)");
        MakePlan(plan, from, fromMajor, to, toMajor, sdk);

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
            // dotnet 9, dotnet@9, dotnet/9.0, dotnet-sdk-9.0, dotnet/nightly/sdk:9.0, aspnetcore-runtime-9.0
            $@"|(?<![A-Za-z0-9])(?:dotnet|aspnetcore)(?:[/\-][a-z]+)*[ \t:@/\-]{major}(?:\.0(?:\.[0-9]+)?)?{NumberEnds}" +
            $@"|(?<![A-Za-z0-9_])NET{major}_0(?!\w)" +   // #if NET9_0 (NET9_0_OR_GREATER stays true on a newer target)
            $@"|Microsoft\.DotNet\.[a-z.]+\.{major}{NumberEnds}" +
            $@"|(?<![0-9A-Za-z_.])v?{major}\.0\.(?:x|[0-9]xx|[0-9]{{3}}){NumberEnds}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        // 9.0, 9.0.4 and 9.x may be another program's version, so the line must say dotnet, .NET or FrameworkVersion
        readonly Regex wide = new($@"(?<![0-9A-Za-z_.])v?{major}\.(?:0(?:\.[0-9]+)?|x){NumberEnds}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        // 9, 9.0 or 9.x in a workflow under a key that names dotnet: its value, [8.0, 9.0], or lines that each hold one version
        readonly Regex entry = new($@"(?<![0-9A-Za-z_.])(?={major})(?<=dotnet[\w-]*[ \t]*:[ \t]*(?:[""']?|\[[^\]]*|[|>]?[+-]?[ \t]*(?:#[^\n]*)?\r?\n(?:{Entry}[0-9][\w.\-]*[""']?[ \t]*(?:#[^\n]*)?\r?\n)*{Entry})){major}(?:\.0|\.x)?{NumberEnds}",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        const string Entry = @"[ \t]*(?:-[ \t]+)?[""']?";

        public IEnumerable<int> In(string text, bool workflow) =>
            sure.Matches(text).Select(m => m.Index)
                .Concat(Wide(text))
                .Concat(workflow ? entry.Matches(text).Select(m => m.Index) : Array.Empty<int>());

        /// <summary>Looks at each line once, since a data file can hold thousands of numbers on one long line.</summary>
        IEnumerable<int> Wide(string text)
        {
            var (next, says) = (0, false);   // where the line after the last one looked at starts
            foreach (Match m in wide.Matches(text))
            {
                if (m.Index >= next)
                {
                    var line = LineAt(text, m.Index);
                    says = SaysDotnet.IsMatch(line);
                    next = text.IndexOf('\n', m.Index) is >= 0 and var end ? end + 1 : text.Length;
                }
                if (says) yield return m.Index;
            }
        }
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
    /// global.json that can't be read, or needs a change but isn't UTF-8, is a PROBLEM: moving the others without it would
    /// leave the folder half moved. Other text like that is a WARNING or only listed.</summary>
    static void ReadFiles(string root, Plan plan, Mentions old)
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
                && !Path.GetFileNameWithoutExtension(file).Equals("Dockerfile", StringComparison.OrdinalIgnoreCase)) continue;
            if (Log.FilePath is { } logPath && string.Equals(Path.GetFullPath(file), logPath, StringComparison.OrdinalIgnoreCase)) continue;
            var rel = Path.GetRelativePath(root, file);
            if (new FileInfo(file).Length > Rename.MaxTextBytes) { Log.Write($"retarget: {rel} skipped (over 16 MB)"); continue; }
            var data = Rename.ReadBytes(file);
            var project = ProjectExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase);
            var edits = project || workflow || Path.GetFileName(file).Equals("global.json", StringComparison.OrdinalIgnoreCase);
            if (data == null && !edits && Rename.IsReportBeingWritten(file)) { Log.Write($"retarget: {rel} skipped (a report being written)"); continue; }
            if (data == null)
            {
                if (edits) plan.Problems.Add($"{Common.OneLine(rel)} couldn't be read; close the program that holds it, or check its permissions, and run again");
                else plan.Warnings.Add($"{Common.OneLine(rel)} couldn't be read; not searched");
                continue;
            }
            var text = Decode(data, out var utf8);
            if (text == null) { Log.Write($"retarget: {rel} skipped (binary)"); continue; }
            if (Rename.OwnOutput.IsMatch(text)) { Log.Write($"retarget: {rel} skipped (sf-mod-build's own report or log)"); continue; }
            var source = new Source(file, rel, text, utf8, project, workflow);
            if (!utf8 && edits)
            {
                if (old.In(text, workflow).Any())
                    plan.Problems.Add($"{Common.OneLine(rel)} isn't UTF-8 text and names the old version, which can't be changed; save it as UTF-8 and run again");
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

    static void MakePlan(Plan plan, string from, int fromMajor, string to, int toMajor, string? sdk)
    {
        var projects = plan.Files.Where(f => f.IsProject).ToList();
        foreach (var f in projects)
        {
            PlanTargets(plan, f, from, to);
            ListPackages(plan, f, to);
        }
        PlanRollForward(plan, projects, from, to);

        var ownPin = false;   // the top folder's global.json picks the SDK in a workflow too
        foreach (var f in plan.Files.Where(f => f.IsGlobalJson)) ownPin |= PlanGlobalJson(plan, f, fromMajor, sdk) && f.Relative == f.Name;
        foreach (var f in plan.Files.Where(f => f.IsWorkflow))
        {
            PlanWorkflow(plan, f, fromMajor, toMajor, sdk);
            if (!ownPin && f.Text.Contains("actions/setup-dotnet", StringComparison.OrdinalIgnoreCase) && !f.Text.Contains("global.json", StringComparison.OrdinalIgnoreCase))
            {
                // the steps make a new global.json, which would replace the settings in the tool's own one
                var hasOwn = plan.Files.Any(g => g.IsGlobalJson && g.Relative == g.Name);
                var pin = sdk ?? $"{toMajor}.0.xxx";
                plan.Warnings.Add($"{Common.OneLine(f.Relative)} sets up .NET{(hasOwn ? ", but global.json names no SDK version" : " but makes no global.json")}, so when the runner also has a newer SDK, dotnet uses that one. "
                    + (hasOwn ? $"Add \"version\": \"{pin}\" to the \"sdk\" section of global.json (make the section if it has none)" : "Paste the two steps below, the first before setup-dotnet and the second after it,")
                    + $" and give setup-dotnet that same version (dotnet-version: {pin}){(sdk == null ? $", with your SDK version in place of {pin}" : "")}");
                plan.StepsToPaste |= !hasOwn;
            }
        }
        PlanMentions(plan, projects, from, fromMajor, sdk);
    }

    static void PlanTargets(Plan plan, Source f, string from, string to)
    {
        var comments = Comments(f.Text);
        var value = Regex.Escape(from) + @"(?=(?:-[A-Za-z0-9.]+)?\s*</TargetFramework>)";
        foreach (Match m in Regex.Matches(f.Text, @"(?<=<TargetFramework(?:\s[^<>]*)?>\s*)" + value, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase))
            if (!comments(m.Index)) f.Edits.Add(new Edit(m.Index, m.Length, to, "TargetFramework"));
        foreach (Match m in Regex.Matches(f.Text, @"<TargetFrameworks\b[^<>]*>(?<v>[^<]*)</TargetFrameworks>", RegexOptions.CultureInvariant))
            if (!comments(m.Index) && NamesTarget(m.Groups["v"].Value, from))
            {
                plan.Hand(f, m.Index, $"TargetFrameworks {m.Groups["v"].Value.Trim()} (more than one target: add {to} or replace {from} yourself)");
                plan.KeepsOld = true;
            }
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

    /// <summary>Lists each package with its version, since a package may need a newer one on the new target.</summary>
    static void ListPackages(Plan plan, Source f, string to)
    {
        var comments = Comments(f.Text);
        foreach (Match m in PackageElement.Matches(f.Text))
        {
            if (comments(m.Index)) continue;
            var attrs = m.Groups["attrs"];
            if (PackageId.Match(attrs.Value) is not { Success: true } id) continue;
            var version = VersionAttribute.Match(attrs.Value) is { Success: true } own ? own.Groups["v"] : VersionOverride.Match(attrs.Value).Groups["v"];
            var at = attrs.Index + version.Index;
            if (!version.Success)
            {
                // a version of its own line: <PackageReference Include="..."><Version>1.0.0</Version></PackageReference>
                var end = attrs.Value.TrimEnd().EndsWith('/') ? -1 : f.Text.IndexOf("</" + m.Groups["kind"].Value, m.Index, StringComparison.Ordinal);
                version = (end < 0 ? Match.Empty : VersionChild.Match(f.Text, m.Index, end - m.Index)).Groups["v"];
                if (!version.Success) continue;   // its version is in another file (Directory.Packages.props)
                at = version.Index;
            }
            plan.Hand(f, at, $"package {id.Groups["v"].Value.Trim()} {version.Value.Trim()}: check that it works on {to}");
        }
    }

    /// <summary>A program without RollForward starts only on its own major .NET version, which the docs must not
    /// contradict, so each program's setting (or its absence) is listed.</summary>
    static void PlanRollForward(Plan plan, List<Source> projects, string from, string to)
    {
        static bool Shared(Source f) => Path.GetExtension(f.Path).ToLowerInvariant() is ".props" or ".targets";
        // what Directory.Build.props sets counts for the projects in its folder and below
        static bool Below(Source f, List<Source> shared) => shared.Any(s => f.Path.StartsWith(Path.GetDirectoryName(s.Path)!.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal));
        var (sharedSet, sharedTarget) = (new List<Source>(), new List<Source>());
        bool Moves(Source f) => NamesTarget(f.Text, from) || NamesTarget(f.Text, to);
        foreach (var f in projects.OrderBy(f => !Shared(f)))
        {
            var comments = Comments(f.Text);
            var set = RollForward.Matches(f.Text).Where(m => !comments(m.Index)).ToList();
            foreach (var m in set)
                plan.Hand(f, m.Index, $"RollForward is {m.Groups["v"].Value}: {NewerWord(m.Groups["v"].Value)}; check that the docs say the same");
            if (Shared(f))
            {
                if (set.Count > 0) sharedSet.Add(f);
                if (Moves(f)) sharedTarget.Add(f);
                continue;
            }
            if (set.Count > 0 || Below(f, sharedSet) || !ProgramOutput.IsMatch(f.Text)) continue;
            if (!Moves(f) && (f.Text.Contains("<TargetFramework", StringComparison.Ordinal) || !Below(f, sharedTarget))) continue;
            plan.ByHand.Add((f.Relative, 0, "no RollForward: unless .NET is built in, the program starts only on its own major .NET version, not a newer one. <RollForward>Major</RollForward> allows a newer one; check that the docs say the same"));
        }
    }

    static string NewerWord(string rollForward) => rollForward.ToLowerInvariant() is "major" or "latestmajor"
        ? "the program also starts on a newer major .NET version"
        : "the program starts only on its own major .NET version, not a newer one";

    static void PlanWorkflow(Plan plan, Source f, int fromMajor, int toMajor, string? sdk)
    {
        // a workflow that names both versions (comments aside), or tests a project that keeps the old one, may still need the old line
        var needed = new Mentions(toMajor).In(WorkflowComment.Replace(f.Text, ""), workflow: true).Any()
            ? $"this workflow also names .NET {toMajor}, so keep, replace or remove this line yourself"
            : plan.KeepsOld ? $"a project still lists net{fromMajor}.0 in TargetFrameworks, so add .NET {toMajor} beside this version or replace it yourself" : null;
        foreach (Match m in WorkflowValue.Matches(f.Text))
        {
            var v = m.Groups["v"];
            if (v.Value.Split('.')[0] != $"{fromMajor}") continue;
            var isSdk = SdkKey.IsMatch(m.Groups["key"].Value);
            if (isSdk && needed != null) plan.Hand(f, v.Index, $"{Shown(f.Text, v.Index)} ({needed})");
            else if (isSdk && v.Value.Equals($"{fromMajor}.0.x", StringComparison.OrdinalIgnoreCase)) f.Edits.Add(new Edit(v.Index, v.Length, sdk ?? $"{toMajor}.0.x", SdkLabel));
            else if (isSdk && v.Value.Equals($"{fromMajor}.x", StringComparison.OrdinalIgnoreCase)) f.Edits.Add(new Edit(v.Index, v.Length, sdk ?? $"{toMajor}.x", SdkLabel));
            else if (isSdk && FullSdk.IsMatch(v.Value)) PlanExactSdk(plan, f, v.Index, v.Value, fromMajor, sdk);
            else plan.Hand(f, v.Index, Shown(f.Text, v.Index));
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
    /// Every value there is an SDK version, 9.0.0 (with a rollForward: any .NET 9 SDK) too. True when it has one.</summary>
    static bool PlanGlobalJson(Plan plan, Source f, int fromMajor, string? sdk)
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
                if (!reader.Read() || reader.TokenType != JsonTokenType.String) return false;
                var start = mark + Encoding.UTF8.GetCharCount(bytes, 0, (int)reader.TokenStartIndex) + 1;
                var value = reader.GetString()!;
                if (string.CompareOrdinal(f.Text, start, value, 0, value.Length) == 0) PlanExactSdk(plan, f, start, value, fromMajor, sdk);
                return true;
            }
        }
        catch (JsonException e) { plan.ByHand.Add((f.Relative, 0, $"isn't JSON that can be read ({e.Message}), so its SDK version wasn't looked for")); }
        return false;
    }

    /// <summary>Every place that still names the old .NET version once the edits are made.</summary>
    static void PlanMentions(Plan plan, List<Source> projects, string from, int fromMajor, string? sdk)
    {
        var old = new Mentions(fromMajor);
        var lockTarget = new Regex("\"" + Regex.Escape(from) + "(?:-[^\"/]*)?(?:/[^\"]*)?\"\\s*:", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        foreach (var f in plan.Files)
        {
            if (LockFile.IsMatch(f.Name))
            {
                if (!lockTarget.IsMatch(f.Text)) continue;
                var with = $"--force-evaluate with {(sdk != null ? "SDK " + sdk : "the SDK your CI uses")}";
                var beside = projects.Where(x => Path.GetDirectoryName(x.Path) == Path.GetDirectoryName(f.Path) && Path.GetExtension(x.Path).EndsWith("proj", StringComparison.OrdinalIgnoreCase)).ToList();
                var project = beside.Count == 1 ? beside[0].Relative : "<its project>";
                plan.ByHand.Add((f.Relative, 0, f.Name.Equals("packages.lock.json", StringComparison.OrdinalIgnoreCase)
                    ? $"made for {from}; run dotnet restore {project} {with}"
                    : $"made for {from}; only the command that names this file (NuGetLockFilePath) makes it, so run that command as a dotnet restore {with}"));
                continue;
            }
            // edits never add or remove a line, so line numbers are the same in the text before them
            var text = f.Edited();
            var edited = new Source(f.Path, f.Relative, text, f.Utf8, f.IsProject, f.IsWorkflow);
            var hits = old.In(text, f.IsWorkflow).Select(i => (Line: edited.Line(i), Index: i))
                .Where(h => !f.Listed.Contains(h.Line))
                .GroupBy(h => h.Line).Select(g => g.MinBy(h => h.Index)).OrderBy(h => h.Line).ToList();
            if (hits.Count == 0) continue;
            if (HistoryFile.IsMatch(f.Name))
                plan.History.Add($"{Common.OneLine(f.Relative)}: {hits.Count} {(hits.Count == 1 ? "line names" : "lines name")} the old .NET version; not listed");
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
}
