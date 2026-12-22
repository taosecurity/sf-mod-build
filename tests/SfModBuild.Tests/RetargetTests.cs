using System.Text;
using Xunit;

namespace SfModBuild.Tests;

/// <summary>0.10.0: sf-mod-build retarget moves a made-up tool's folder (MyTool) from one .NET version to the next: it
/// edits TargetFramework and the SDK versions in workflows and global.json, only with --write, and lists every other
/// place that names the old version, and each package.</summary>
public class RetargetTests
{
    static int RunApp(out string output, params string[] args)
    {
        var sw = new StringWriter();
        var code = App.Run(args, new FakeHostEnv(), sw);
        output = sw.ToString();
        return code;
    }

    /// <summary>Runs retarget from net9.0 to net10.0 on the folder, with the options given.</summary>
    static int Move(out string output, string root, params string[] options) =>
        RunApp(out output, new[] { "retarget", root, "--from", "net9.0", "--to", "net10.0" }.Concat(options).ToArray());

    static string P(params string[] parts) => Path.Combine(parts);
    static readonly string Ci = P(".github", "workflows", "ci.yml");
    static string Read(string root, string rel) => File.ReadAllText(Path.Combine(root, rel));

    static Dictionary<string, byte[]> Snapshot(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(root, f), File.ReadAllBytes);

    static void AssertUnchanged(string root, Dictionary<string, byte[]> before)
    {
        var after = Snapshot(root);
        Assert.Equal(before.Keys.OrderBy(k => k), after.Keys.OrderBy(k => k));
        foreach (var (k, v) in before) Assert.Equal(v, after[k]);
    }

    static string Project(string inside, string target = "net9.0") =>
        "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>" + target + "</TargetFramework>\n  </PropertyGroup>\n" + inside + "</Project>\n";

    static string Package(string id, string version) => $"  <ItemGroup><PackageReference Include=\"{id}\" Version=\"{version}\" /></ItemGroup>\n";

    /// <summary>A made-up tool: a program and a test project, lock files, a workflow, docs, a changelog and a bin folder
    /// the command must leave alone.</summary>
    static string MakeTool(TempDir t)
    {
        t.File("src/MyTool.csproj",
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>net9.0</TargetFramework>\n" +
            "  </PropertyGroup>\n  <ItemGroup>\n    <PackageReference Include=\"Made.Up.Kit\" Version=\"[0.3.1]\" />\n  </ItemGroup>\n</Project>\n");
        t.File("src/packages.lock.json", "{\n  \"version\": 1,\n  \"dependencies\": {\n    \"net9.0\": {}\n  }\n}\n");
        t.File("src/packages.win-x64.lock.json", "{\n  \"version\": 1,\n  \"dependencies\": {\n    \"net9.0\": {},\n    \"net9.0/win-x64\": {}\n  }\n}\n");
        t.File("src/Program.cs", "// Made.Up.Kit 0.3.1 refuses a bad header\nConsole.WriteLine(\"hello\");\n");
        t.File("tests/MyTool.Tests.csproj", Project(Package("xunit", "2.9.2")));
        t.File(".github/workflows/ci.yml",
            "jobs:\n  test:\n    steps:\n      - uses: actions/setup-dotnet@v5\n        with:\n          dotnet-version: \"9.0.321\"   # pinned\n");
        t.File("README.md", "# MyTool\n\nBuild it with the .NET SDK 9.0 or later.\nThe program is `src/bin/Release/net9.0/MyTool`.\n");
        t.File("CHANGELOG.md", "## 0.2.0\n- Moved to net9.0.\n- Made.Up.Kit 0.3.1.\n- Faster.\n");
        t.File("src/bin/Release/net9.0/note.txt", "net9.0");
        return t.Path;
    }

    static readonly string[] Sdk = { "--sdk", "10.0.405" };

    [Fact]
    public void DryRunListsEveryEditAndWritesNothing()
    {
        using var t = new TempDir();
        var root = MakeTool(t);
        var before = Snapshot(root);
        Assert.Equal(0, Move(out var o, root, Sdk));
        Assert.StartsWith("retarget: " + root, o);
        Assert.Contains("  target: net9.0 to net10.0, SDK 10.0.405", o);
        Assert.Contains("dry run: nothing is written (add --write to change the files)", o);
        Assert.Contains("changed  " + P("src", "MyTool.csproj") + ": TargetFramework" + Environment.NewLine, o);
        Assert.Contains("changed  " + P("tests", "MyTool.Tests.csproj") + ": TargetFramework" + Environment.NewLine, o);
        Assert.Contains("changed  " + Ci + ": 1 SDK version", o);
        Assert.Contains("by hand  " + P("src", "MyTool.csproj") + ":7: package Made.Up.Kit [0.3.1]: check that it works on net10.0", o);
        // 2 packages, 2 lock files, 2 README lines, no RollForward
        Assert.Contains("RESULT: OK, dry run: would make 3 edits in 3 files; 7 places left by hand. Run again with --write to make the edits", o);
        Assert.Equal(7, o.Split('\n').Count(l => l.StartsWith("by hand  ")));
        AssertUnchanged(root, before);
    }

    [Fact]
    public void WriteMakesThoseEditsAndASecondWriteFindsNothing()
    {
        using var t = new TempDir();
        var root = MakeTool(t);
        var before = Snapshot(root);
        Assert.Equal(0, Move(out var o, root, Sdk.Append("--write").ToArray()));
        Assert.Contains("RESULT: OK, made 3 edits in 3 files; 7 places left by hand", o);
        var project = Read(root, "src/MyTool.csproj");
        Assert.Contains("<TargetFramework>net10.0</TargetFramework>", project);
        Assert.Contains("Version=\"[0.3.1]\"", project);
        Assert.Equal(Project(Package("xunit", "2.9.2"), "net10.0"), Read(root, "tests/MyTool.Tests.csproj"));
        Assert.Contains("          dotnet-version: \"10.0.405\"   # pinned\n", Read(root, Ci));
        var changed = new[] { P("src", "MyTool.csproj"), P("tests", "MyTool.Tests.csproj"), Ci };
        var after = Snapshot(root);
        Assert.Equal(before.Keys.OrderBy(k => k), after.Keys.OrderBy(k => k));   // no temp file is left
        foreach (var (k, v) in before.Where(kv => !changed.Contains(kv.Key))) Assert.Equal(v, after[k]);

        Assert.Equal(0, Move(out var again, root, Sdk.Append("--write").ToArray()));
        Assert.Contains("RESULT: OK, nothing to edit;", again);
        Assert.DoesNotContain("changed  ", again);
        AssertUnchanged(root, after);
    }

    [Fact]
    public void TargetFrameworkKeepsItsPlatformAndCommentsTargetFrameworksAndConditionsStay()
    {
        using var t = new TempDir();
        t.File("a/A.csproj", Project("", "net9.0-windows"));
        t.File("Directory.Build.props", "<Project><PropertyGroup><TargetFramework>net9.0</TargetFramework></PropertyGroup></Project>\n");
        const string many = "<Project>\n  <!-- was <TargetFramework>net9.0</TargetFramework>\n  -->\n  <PropertyGroup>\n" +
            "    <TargetFrameworks>net8.0;net9.0</TargetFrameworks>\n  </PropertyGroup>\n" +
            "  <PropertyGroup Condition=\"'$(TargetFramework)' == 'net9.0'\">\n    <Nullable>enable</Nullable>\n  </PropertyGroup>\n</Project>\n";
        t.File("b/B.csproj", many);
        t.File("c/C.fsproj", Project("", "net8.0"));
        Assert.Equal(0, Move(out var o, t.Path, "--write"));
        Assert.Contains("<TargetFramework>net10.0-windows</TargetFramework>", Read(t.Path, "a/A.csproj"));
        Assert.Contains("<TargetFramework>net10.0</TargetFramework>", Read(t.Path, "Directory.Build.props"));
        Assert.Equal(many, Read(t.Path, "b/B.csproj"));
        Assert.Contains("<TargetFramework>net8.0</TargetFramework>", Read(t.Path, "c/C.fsproj"));
        var b = "by hand  " + P("b", "B.csproj");
        Assert.Contains(b + ":2: <!-- was", o);
        Assert.Contains(b + ":5: TargetFrameworks net8.0;net9.0", o);
        Assert.Contains(b + ":7: a Condition names net9.0", o);
        Assert.Contains("made 2 edits in 2 files; 3 places left by hand", o);
    }

    [Theory]
    [InlineData("<PackageReference Include=\"Made.Up.Kit\" Version=\"[0.3.1]\" />", "[0.3.1]")]
    [InlineData("<PackageReference Version=\"0.3.1\" Include=\"Made.Up.Kit\" />", "0.3.1")]
    [InlineData("<PackageVersion Include='Made.Up.Kit' Version='0.3.*' />", "0.3.*")]
    [InlineData("<PackageReference Include=\"Made.Up.Kit\" VersionOverride=\"0.3.1\" />", "0.3.1")]
    [InlineData("<GlobalPackageReference Include=\"Made.Up.Kit\" Version=\"$(KitVersion)\" />", "$(KitVersion)")]
    [InlineData("<PackageReference Include=\"Made.Up.Kit\"><Version>0.3.1</Version></PackageReference>", "0.3.1")]
    [InlineData("<PackageReference Include=\"Made.Up.Kit\" />", null)]     // its version is in Directory.Packages.props
    [InlineData("<!-- <PackageReference Include=\"Made.Up.Kit\" Version=\"0.3.1\" /> -->", null)]
    public void EachPackageVersionIsListedAndNeverChanges(string element, string? version)
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(element + "\n"));
        Assert.Equal(0, Move(out var o, t.Path, "--write"));
        Assert.Equal(Project(element + "\n", "net10.0"), Read(t.Path, "MyTool.csproj"));
        Assert.Equal(version != null, o.Contains($"by hand  MyTool.csproj:5: package Made.Up.Kit {version}: check that it works on net10.0"));
        Assert.Contains($"made 1 edit in 1 file; {(version != null ? "1 place" : "0 places")} left by hand", o);
    }

    [Theory]
    [InlineData("dotnet-version: 9.0.x", null, "dotnet-version: 10.0.x")]
    [InlineData("dotnet-version: 9.x", null, "dotnet-version: 10.x")]
    [InlineData("dotnet-version: '9.0.x'  # any 9", null, "dotnet-version: '10.0.x'  # any 9")]
    [InlineData("dotnet-version: 9.0.x", "10.0.405", "dotnet-version: 10.0.405")]
    [InlineData("DOTNET_SDK_VERSION: \"9.0.321\" # the SDK", "10.0.405", "DOTNET_SDK_VERSION: \"10.0.405\" # the SDK")]
    [InlineData("- dotnet-version: 9.0.321", "10.0.405", "- dotnet-version: 10.0.405")]
    public void AWorkflowsSdkVersionIsEdited(string before, string? sdk, string after)
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(""));
        t.File(".github/workflows/ci.yaml", $"env:\n  {before}\n");
        Assert.Equal(0, Move(out var o, t.Path, sdk == null ? new[] { "--write" } : new[] { "--sdk", sdk, "--write" }));
        Assert.Equal($"env:\n  {after}\n", Read(t.Path, P(".github", "workflows", "ci.yaml")));
        Assert.Contains("changed  " + P(".github", "workflows", "ci.yaml") + ": 1 SDK version", o);
    }

    /// <summary>A workflow that sets up both versions, or a project that keeps the old one, still needs the old SDK line.</summary>
    [Theory]
    [InlineData("- dotnet-version: 9.0.x\n- dotnet-version: 10.0.x\n", false, null, 1, "also names .NET 10")]
    [InlineData("- dotnet-version: '10.0.*'\n- dotnet-version: 9.0.321\n", false, "10.0.405", 2, "also names .NET 10")]
    [InlineData("  dotnet: ['9.0.x', '10.0.x']\n- dotnet-version: 9.0.x\n", false, null, 2, "also names .NET 10")]
    [InlineData("- dotnet-version: 9.0.x\n- dotnet-version: |\n    9.0\n    10.0\n", false, "10.0.405", 1, "also names .NET 10")]
    [InlineData("- with: { dotnet-version: 10.0.x }\n- dotnet-version: 9.0.x\n", false, null, 2, "also names .NET 10")]
    [InlineData("- dotnet-version: 9.0.x\n- dotnet-version: '10'\n", false, null, 1, "also names .NET 10")]
    [InlineData("- dotnet-version: 9.0.x\n", true, null, 1, "still lists net9.0 in TargetFrameworks")]
    [InlineData("- dotnet-version: 9.0.321\n", true, null, 1, "still lists net9.0 in TargetFrameworks")]
    [InlineData("- dotnet-version: 9.0.x\n- dotnet-version: 8.0.x # not 10.0.x\n# dotnet-version: 10.0.x\n", false, null, 0, "")]
    public void AnSdkVersionThatIsStillNeededIsListedAndStays(string yml, bool keeps, string? sdk, int line, string says)
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(""));
        if (keeps) t.File("lib/MyLib.csproj", "<Project><PropertyGroup><TargetFrameworks>net9.0;net10.0</TargetFrameworks></PropertyGroup></Project>\n");
        t.File(".github/workflows/ci.yml", yml);
        Assert.Equal(0, Move(out var o, t.Path, sdk == null ? new[] { "--write" } : new[] { "--sdk", sdk, "--write" }));
        if (line == 0) { Assert.Equal(yml.Replace("9.0.x", "10.0.x"), Read(t.Path, Ci)); return; }
        Assert.Equal(yml, Read(t.Path, Ci));
        Assert.Contains(o.Split('\n'), l => l.StartsWith($"by hand  {Ci}:{line}: - dotnet-version: 9.0.") && l.Contains(says));
    }

    [Fact]
    public void SdkVersionsAWorkflowCannotHaveEditedAreListed()
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(""));
        const string yml = "env:\n  DOTNET_SDK_VERSION: 9.0.321\nstrategy:\n  matrix:\n    dotnet: ['8.0.x', '9.0.x']\n" +
            "    node: [9.x]\nwith:\n  dotnet-version: |\n    8.x\n    9.x\n    9.0.3xx\nother:\n  dotnet-version: 9.0\n  python-version: 9.0\n";
        t.File(".github/workflows/ci.yml", yml);
        Assert.Equal(0, Move(out var o, t.Path, "--write"));
        Assert.Equal(yml, Read(t.Path, Ci));
        Assert.Contains($"by hand  {Ci}:2: SDK 9.0.321 is an exact version; give --sdk", o);
        foreach (var line in new[] { 5, 10, 11, 13 }) Assert.Contains($"by hand  {Ci}:{line}: ", o);
        foreach (var line in new[] { 6, 9, 14 }) Assert.DoesNotContain($"{Ci}:{line}:", o);
        Assert.Contains("5 places left by hand", o);
    }

    /// <summary>setup-dotnet also takes 9.0 and 9 in a list; the same numbers in another tool's list stay out.</summary>
    [Theory]
    [InlineData("    dotnet: ['8.0', '9.0']\n", 1)]
    [InlineData("    dotnet-version: [8, 9]\n", 1)]
    [InlineData("    dotnet: [\n      '8.0',\n      '9.0'\n    ]\n", 3)]
    [InlineData("  dotnet-version: |\n    8.0\n    9.0\n", 3)]
    [InlineData("  dotnet-version:   # both\n    - '8.0'   # old\n    - '9.0'\n", 3)]
    [InlineData("    python: ['8.0', '9.0']\n", 0)]
    [InlineData("  node-version: |\n    8.0\n    9.0\n", 0)]
    [InlineData("  dotnet-version: |\n    8.0\n  python-version: |\n    9.0\n", 0)]
    [InlineData("  - uses: actions/setup-dotnet@v9\n", 0)]
    public void AWorkflowsListOfSdksIsListed(string yml, int line)
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(""));
        t.File("global.json", "{}\n");
        t.File(".github/workflows/ci.yml", yml);
        Assert.Equal(0, Move(out var o, t.Path, "--write"));
        Assert.Equal(yml, Read(t.Path, Ci));
        Assert.Contains($"{(line > 0 ? "1 place" : "0 places")} left by hand", o);
        if (line > 0) Assert.Contains($"by hand  {Ci}:{line}: ", o);
    }

    [Theory]
    [InlineData("", false, true)]
    [InlineData("      - run: printf '{}' > global.json\n", false, false)]
    [InlineData("", true, false)]     // the repo's own global.json already picks the SDK
    public void AWorkflowThatMakesNoGlobalJsonGetsAWarningWithTheSteps(string step, bool ownFile, bool warns)
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(""));
        if (ownFile) t.File("global.json", "{ \"sdk\": { \"version\": \"10.0.405\" } }\n");
        t.File(".github/workflows/ci.yml", "    steps:\n" + step + "      - uses: actions/setup-dotnet@v5\n        with:\n          dotnet-version: 9.0.x\n");
        t.File(".github/workflows/docs.yml", "    steps:\n      - uses: actions/checkout@v5\n");
        Assert.Equal(0, Move(out var o, t.Path, "--sdk", "10.0.405"));
        Assert.Equal(warns, o.Contains($"WARNING  {Ci} sets up .NET but makes no global.json"));
        Assert.Equal(warns, o.Contains("run: printf '{\"sdk\":{\"version\":\"%s\",\"rollForward\":\"disable\"}}\\n' \"10.0.405\" > global.json"));
        Assert.DoesNotContain("docs.yml", o);
    }

    [Fact]
    public void GlobalJsonsSdkVersionIsEditedAndItsOtherVersionsStay()
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(""));
        const string json = "{\n  // the é SDK\n  \"msbuild-sdks\": { \"version\": \"9.0.321\" },\n  \"sdk\": { \"rollForward\": \"disable\", \"version\": \"9.0.321\" }\n}\n";
        t.File("global.json", json);
        Assert.Equal(0, Move(out var none, t.Path));
        Assert.Contains("by hand  global.json:4: SDK 9.0.321 is an exact version; give --sdk", none);
        Assert.Equal(0, Move(out var o, t.Path, "--sdk", "10.0.405", "--write"));
        Assert.Equal(json.Replace("\"disable\", \"version\": \"9.0.321\"", "\"disable\", \"version\": \"10.0.405\""), Read(t.Path, "global.json"));
        Assert.Contains("changed  global.json: 1 SDK version", o);
        Assert.Contains("by hand  global.json:3: ", o);
    }

    /// <summary>9.0.0 is no real SDK, but with a rollForward it means "any .NET 9 SDK".</summary>
    [Fact]
    public void GlobalJsonsShortSdkVersionIsEditedOrListed()
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(""));
        t.File("global.json", "{ \"sdk\": { \"version\": \"9.0.0\", \"rollForward\": \"latestMinor\" } }\n");
        Assert.Equal(0, Move(out var o, t.Path));
        Assert.Contains("by hand  global.json:1: SDK 9.0.0 is an exact version; give --sdk", o);
        Assert.Equal(0, Move(out o, t.Path, "--sdk", "10.0.405", "--write"));
        Assert.Equal("{ \"sdk\": { \"version\": \"10.0.405\", \"rollForward\": \"latestMinor\" } }\n", Read(t.Path, "global.json"));
    }

    [Fact]
    public void LockFilesAreListedWithTheirProjectAndNeverChange()
    {
        using var t = new TempDir();
        var root = MakeTool(t);
        t.File("tests/packages.lock.json", "{ \"version\": 1, \"dependencies\": { \"net8.0\": {} } }\n");
        var before = Snapshot(root);
        Assert.Equal(0, Move(out var o, root, "--sdk", "10.0.405", "--write"));
        Assert.Contains($"by hand  {P("src", "packages.lock.json")}: made for net9.0; run dotnet restore {P("src", "MyTool.csproj")} --force-evaluate with SDK 10.0.405", o);
        Assert.Contains($"by hand  {P("src", "packages.win-x64.lock.json")}: made for net9.0; only the command that names this file", o);
        Assert.DoesNotContain(P("tests", "packages.lock.json"), o);
        var after = Snapshot(root);
        foreach (var k in before.Keys.Where(k => k.EndsWith(".lock.json"))) Assert.Equal(before[k], after[k]);
    }

    [Fact]
    public void EveryOtherLineThatNamesTheOldVersionIsListedAndNoOther()
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(""));
        var named = new[]
        {
            "bin/Release/net9.0/MyTool", "dotnet run -f net9.0", "needs .NET 9", "the .NET 9.0 runtime", "the .NET SDK 9.0 or later", "ASP.NET Core 9",
            "https://dotnet.microsoft.com/download/dotnet/9.0", "FROM mcr.microsoft.com/dotnet/sdk:9.0", "SDK 9.0.x", "SDK 9.0.321.",
            "`dotnet --version` prints 9.x",
            "#if NET9_0", "winget install Microsoft.DotNet.SDK.9", "apt-get install -y dotnet-sdk-9.0", "apt-get install aspnetcore-runtime-9.0",
            "brew install dotnet@9", "./dotnet-install.sh --channel 9.0", "./dotnet-install.ps1 -Channel 9.0",
            "Install dotnet 9 first", "FROM mcr.microsoft.com/dotnet/nightly/sdk:9.0", "FROM mcr.microsoft.com/dotnet/sdk:9",
            "./dotnet-install.sh --channel=9.0", "./dotnet-install.ps1 -Channel \"9.0\"", "apt-get install dotnet-runtime-9",
            "ENV DOTNET_VERSION=9.0.4", "dotnet tool install dotnet-ef --version 9.0.4",
        };
        var other = new[] { ".NET 90", "net9.01", "19.0.321", "9.0.321.4", ".NET 9.5", "net9.0.1", "example.net 9", "node 9.x", "a .NET library",
            "#if NET9_0_OR_GREATER", "#if NET90_0", "Microsoft.DotNet.SDK.90", "dotnet-sdk-8.0", "--channel 9.5", "python 9.0", "python 9.0.4", "dotnet 90", "actions/setup-dotnet@v9" };
        var text = string.Join("\n", named.Concat(other)) + "\n";
        t.File("README.md", text);
        t.File("tools/release.py", text);
        t.File("Dockerfile", "FROM mcr.microsoft.com/dotnet/sdk:9.0\n");
        t.File("docs/NOTES-old.md", text);
        t.File("HISTORY.md", "Moved to .NET 9.\n");
        var before = Snapshot(t.Path);
        Assert.Equal(0, Move(out var o, t.Path, "--write"));
        foreach (var file in new[] { "README.md", P("tools", "release.py") })
        {
            for (var i = 0; i < named.Length; i++) Assert.Contains($"by hand  {file}:{i + 1}: {named[i]}{Environment.NewLine}", o);
            for (var i = 0; i < other.Length; i++) Assert.DoesNotContain($"{file}:{named.Length + i + 1}:", o);
        }
        Assert.Contains("by hand  Dockerfile:1: ", o);
        Assert.Contains($"history  {P("docs", "NOTES-old.md")}: {named.Length} lines name the old .NET version; not listed", o);
        Assert.Contains("history  HISTORY.md: 1 line names the old .NET version; not listed", o);
        Assert.Contains($"{2 * named.Length + 1} places left by hand", o);
        foreach (var (k, v) in before.Where(kv => kv.Key != "MyTool.csproj")) Assert.Equal(v, File.ReadAllBytes(Path.Combine(t.Path, k)));
    }

    /// <summary>Docs wrap, so ".NET" at the end of one line and "9" at the start of the next are one mention.</summary>
    [Fact]
    public void AVersionAcrossALineBreakIsListedOnce()
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(""));
        t.File("README.md", "MyTool needs the .NET SDK\r\n9.0 to build.\r\n");
        Assert.Equal(0, Move(out var o, t.Path));
        Assert.Contains("by hand  README.md:1: MyTool needs the .NET SDK", o);
        Assert.Contains("1 place left by hand", o);
    }

    [Theory]
    [InlineData("<OutputType>Exe</OutputType>", "by hand  MyTool.csproj: no RollForward")]
    [InlineData("<OutputType>WinExe</OutputType><RollForward>Major</RollForward>", "by hand  MyTool.csproj:1: RollForward is Major")]
    [InlineData("<OutputType>Library</OutputType>", null)]
    public void RollForwardOrItsAbsenceIsListedForAProgram(string properties, string? line)
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", $"<Project><PropertyGroup><TargetFramework>net9.0</TargetFramework>{properties}</PropertyGroup></Project>\n");
        Assert.Equal(0, Move(out var o, t.Path));
        if (line == null) Assert.DoesNotContain("RollForward", o);
        else Assert.Contains(line, o);
    }

    /// <summary>A program whose target is in Directory.Build.props names no version in its own file.</summary>
    [Theory]
    [InlineData("net9.0", "", true)]
    [InlineData("net8.0", "", false)]
    [InlineData("net9.0", "<TargetFramework>net8.0</TargetFramework>", false)]
    public void AProgramThatGetsItsTargetFromAPropsFileIsListedWithoutRollForward(string shared, string own, bool listed)
    {
        using var t = new TempDir();
        t.File("Directory.Build.props", "<Project><PropertyGroup><TargetFramework>" + shared + "</TargetFramework></PropertyGroup></Project>\n");
        t.File("src/MyTool.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType>" + own + "</PropertyGroup></Project>\n");
        Assert.Equal(0, Move(out var o, t.Path));
        Assert.Equal(listed, o.Contains("by hand  " + P("src", "MyTool.csproj") + ": no RollForward"));
    }

    /// <summary>Without --sdk the steps can't name the version, so the WARNING says to put it in.</summary>
    [Fact]
    public void TheStepsToPasteSayToPutTheSdkVersionInWhenNoneWasGiven()
    {
        using var t = new TempDir();
        var root = MakeTool(t);
        Assert.Equal(0, Move(out var o, root));
        Assert.Contains("\"10.0.xxx\" > global.json", o);
        Assert.Contains("with your SDK version in place of 10.0.xxx", o);
        Assert.Equal(0, Move(out o, root, "--sdk", "10.0.405"));
        Assert.DoesNotContain("xxx", o);
    }

    /// <summary>The steps allow one exact SDK, so setup-dotnet must install that one: 10.0.x installs the newest.</summary>
    [Theory]
    [InlineData("9.0.x", null, "10.0.xxx")]
    [InlineData("10.0.x", "10.0.405", "10.0.405")]     // moved in an earlier run
    public void TheStepsToPasteSayToGiveSetupDotnetTheSameVersion(string now, string? sdk, string says)
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(""));
        t.File(".github/workflows/ci.yml", $"    steps:\n      - uses: actions/setup-dotnet@v5\n        with:\n          dotnet-version: {now}\n");
        Assert.Equal(0, Move(out var o, t.Path, sdk == null ? Array.Empty<string>() : new[] { "--sdk", sdk }));
        Assert.Contains($"give setup-dotnet that same version (dotnet-version: {says})", o);
    }

    [Theory]
    [InlineData("<RuntimeFrameworkVersion>9.0.4</RuntimeFrameworkVersion>")]
    [InlineData("<DefineConstants Condition=\"'$(TargetFrameworkVersion)' == 'v9.0'\">OLD</DefineConstants>")]
    public void AFrameworkVersionInAProjectIsListed(string property)
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project($"  <PropertyGroup>\n    {property}\n  </PropertyGroup>\n"));
        Assert.Equal(0, Move(out var o, t.Path));
        Assert.Contains($"by hand  MyTool.csproj:6: {property}{Environment.NewLine}", o);
    }

    /// <summary>Packaging scripts take files from the output folder, which has the version in its name.</summary>
    [Theory]
    [InlineData("setup.iss")]
    [InlineData("MyTool.nuspec")]
    [InlineData("MyTool.wxs")]
    [InlineData("Dockerfile.linux")]
    [InlineData("app.Dockerfile")]
    public void APackagingFileIsSearched(string name)
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(""));
        t.File(name, "bin/Release/net9.0/publish\n");
        Assert.Equal(0, Move(out var o, t.Path));
        Assert.Contains($"by hand  {name}:1: bin/Release/net9.0/publish", o);
    }

    [Fact]
    public void AnEmptyProjectFileHeldByAnotherProgramIsAProblem()
    {
        if (!OperatingSystem.IsWindows()) return;   // elsewhere a file open for writing can still be read
        using var t = new TempDir();
        t.File("lib/Lib.csproj", Project(""));
        var file = t.File("src/App.csproj", "");
        using (new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
            Assert.Equal(1, Move(out _, t.Path, "--write"));
        Assert.Equal(Project(""), Read(t.Path, "lib/Lib.csproj"));
    }

    /// <summary>A minified data file: each version on its one line must not cost a read of the whole line.</summary>
    [Fact]
    public void ALongLineWithManyNumbersIsReadOnce()
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(""));
        t.File("points.json", "[" + string.Join(",", Enumerable.Repeat("9.0,1.25", 400_000)) + "]");
        var run = Task.Run(() => Move(out _, t.Path));
        Assert.True(run.Wait(TimeSpan.FromSeconds(60)), "took over 60 s");
        Assert.Equal(0, run.Result);
    }

    /// <summary>A global.json picks an SDK only with an sdk.version; one with other settings leaves the runner's newest.</summary>
    [Theory]
    [InlineData("{ \"test\": { \"runner\": \"Microsoft.Testing.Platform\" } }\n", true)]
    [InlineData("{ \"sdk\": { \"allowPrerelease\": false } }\n", true)]
    [InlineData("{ \"sdk\": { \"version\": \"9.0.321\" } }\n", false)]
    public void AGlobalJsonThatPicksNoSdkDoesNotTurnTheWarningOff(string json, bool warns)
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(""));
        t.File("global.json", json);
        t.File(".github/workflows/ci.yml", "    steps:\n      - uses: actions/setup-dotnet@v5\n");
        Assert.Equal(0, Move(out var o, t.Path, "--sdk", "10.0.405"));
        Assert.Equal(warns, o.Contains($"WARNING  {Ci} sets up .NET, but global.json names no SDK version"));
        // the steps to paste make a new global.json, which would replace the settings in this one
        Assert.DoesNotContain("makes no global.json", o);
        Assert.DoesNotContain("> global.json", o);
        Assert.Equal(warns, o.Contains("Add \"version\": \"10.0.405\" to the \"sdk\" section"));
        Assert.Equal(0, Move(out o, t.Path));
        Assert.Equal(warns, o.Contains("with your SDK version in place of 10.0.xxx"));
    }

    /// <summary>A key that names dotnet may hold a runtime's or a dotnet tool's version, which --sdk isn't.</summary>
    [Theory]
    [InlineData("DOTNET_RUNTIME_VERSION: 9.0.x")]
    [InlineData("dotnet-runtime-version: '9.0.4'")]
    [InlineData("DOTNET_EF_VERSION: 9.0.4")]
    [InlineData("dotnet-ef: 9.0.100")]
    [InlineData("DOTNET_VERSION: 9.0.4")]     // no SDK has this version
    public void AWorkflowKeyThatIsNotAnSdkVersionIsListed(string line)
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(""));
        t.File(".github/workflows/ci.yml", $"env:\n  {line}\n");
        Assert.Equal(0, Move(out var o, t.Path, "--sdk", "10.0.405", "--write"));
        Assert.Equal($"env:\n  {line}\n", Read(t.Path, Ci));
        Assert.Contains($"by hand  {Ci}:2: {line}{Environment.NewLine}", o);
        Assert.Contains("1 place left by hand", o);
    }

    /// <summary>Moving the rest without it would leave the folder half moved.</summary>
    [Theory]
    [InlineData("src/App.csproj", true)]
    [InlineData("global.json", true)]
    [InlineData(".github/workflows/ci.yml", true)]
    [InlineData("README.md", false)]
    public void AFileToEditThatCannotBeReadIsAProblemAndNothingIsWritten(string name, bool problem)
    {
        using var t = new TempDir();
        t.File("lib/Lib.csproj", Project(""));
        var file = t.File(name, "net9.0\n");
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(problem ? 1 : 0, Move(out var o, t.Path, "--write"));
            Assert.Contains((problem ? "PROBLEM  " : "WARNING  ") + Path.GetRelativePath(t.Path, Path.GetFullPath(file)) + " couldn't be read", o);
        }
        Assert.Equal(Project("", problem ? "net9.0" : "net10.0"), Read(t.Path, "lib/Lib.csproj"));
    }

    /// <summary>A Directory.Build.props counts only for the projects in its folder and below.</summary>
    [Theory]
    [InlineData("tests", true)]
    [InlineData("src", false)]
    [InlineData(".", false)]
    public void ARollForwardInAPropsFileCountsOnlyForProjectsBelowIt(string folder, bool listed)
    {
        using var t = new TempDir();
        t.File(folder + "/Directory.Build.props", "<Project><PropertyGroup><RollForward>Major</RollForward></PropertyGroup></Project>\n");
        t.File("src/app/MyTool.csproj", "<Project><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net9.0</TargetFramework></PropertyGroup></Project>\n");
        Assert.Equal(0, Move(out var o, t.Path));
        Assert.Equal(listed, o.Contains("by hand  " + P("src", "app", "MyTool.csproj") + ": no RollForward"));
    }

    [Fact]
    public void WriteKeepsLineEndsAndTheByteOrderMark()
    {
        using var t = new TempDir();
        var text = Project(Package("xunit", "2.9.2")).Replace("\n", "\r\n");
        byte[] Marked(string s) => new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(s)).ToArray();
        File.WriteAllBytes(P(t.Path, "MyTool.csproj"), Marked(text));
        File.WriteAllBytes(P(t.Path, "global.json"), Marked("{ \"sdk\": { \"version\": \"9.0.321\" } }\r\n"));
        t.File(".github/workflows/ci.yml", "with:\r\n  dotnet-version: 9.0.x\r\n");
        Assert.Equal(0, Move(out _, t.Path, "--sdk", "10.0.405", "--write"));
        Assert.Equal(Marked(text.Replace("net9.0", "net10.0")), File.ReadAllBytes(P(t.Path, "MyTool.csproj")));
        Assert.Equal(Marked("{ \"sdk\": { \"version\": \"10.0.405\" } }\r\n"), File.ReadAllBytes(P(t.Path, "global.json")));
        Assert.Equal("with:\r\n  dotnet-version: 10.0.405\r\n", Read(t.Path, Ci));
    }

    [Theory]
    [InlineData(true)]     // UTF-16
    [InlineData(false)]    // Windows-1252
    public void AProjectFileThatIsNotUtf8IsAProblemAndNothingIsWritten(bool wide)
    {
        using var t = new TempDir();
        t.File("a/A.csproj", Project(""));
        Directory.CreateDirectory(P(t.Path, "b"));
        var text = Project("<!-- caf\u00e9 -->\n");
        File.WriteAllBytes(P(t.Path, "b", "B.csproj"), wide ? Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(text)).ToArray() : Encoding.Latin1.GetBytes(text));
        var before = Snapshot(t.Path);
        Assert.Equal(1, Move(out var o, t.Path, "--write"));
        Assert.Contains("PROBLEM  " + P("b", "B.csproj") + " isn't UTF-8 text", o);
        AssertUnchanged(t.Path, before);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WriteDoesNotFollowALinkAtTheTempFilesName(bool symbolic)
    {
        using var t = new TempDir();
        var outside = t.File("outside.txt", "not the tool's");
        var project = t.File("tool/MyTool.csproj", Project(""));
        var temp = project + ".sfmb-retarget.tmp";
        if (symbolic)
        {
            try { File.CreateSymbolicLink(temp, outside); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; } // no file symlinks without admin or Developer Mode
        }
        else if (!AssetsTests.HardLink(temp, outside)) return;
        Assert.Equal(0, Move(out _, P(t.Path, "tool"), "--write"));
        Assert.Equal("not the tool's", File.ReadAllText(outside));
        Assert.Equal(Project("", "net10.0"), File.ReadAllText(project));
        Assert.False(File.Exists(temp));
    }

    /// <summary>A process Windows doesn't let through a junction can't reach the outside file either way, so there this
    /// passes without proving much; the CI machines can.</summary>
    [Theory]
    [InlineData(".github")]
    [InlineData(".github/workflows")]
    public void ALinkedWorkflowFolderIsNotFollowed(string linked)
    {
        using var t = new TempDir();
        t.File("tool/MyTool.csproj", Project(""));
        var outside = t.File("outside/workflows/ci.yml", "with:\n  dotnet-version: 9.0.x\n");
        var link = Path.GetFullPath(P(t.Path, "tool", linked));
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        AssetsTests.Link(link, linked == ".github" ? P(t.Path, "outside") : P(t.Path, "outside", "workflows"));
        Assert.Equal(0, Move(out var o, P(t.Path, "tool"), "--write"));
        Assert.DoesNotContain("ci.yml", o);
        Assert.Equal("with:\n  dotnet-version: 9.0.x\n", File.ReadAllText(outside));
    }

    /// <summary>A report or --log file saved in the folder names the old version on most lines; it isn't the tool's.</summary>
    [Fact]
    public void ASavedReportOrLogInTheFolderIsNotListed()
    {
        using var t = new TempDir();
        var root = MakeTool(t);
        Assert.Equal(0, Move(out var plan, root, Sdk));
        t.File("retarget-plan.txt", plan);
        File.WriteAllBytes(P(root, "retarget-plan-ps5.txt"), Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(plan)).ToArray());
        t.File("sf-mod-build-log.txt", "    0.00s  sf-mod-build 0.10.0 by Richard Bejtlich - GPL-3.0\n    0.01s  command line: sf-mod-build retarget . --from net9.0\n");
        Assert.Equal(0, Move(out var o, root, Sdk));
        Assert.Equal(plan, o);
        // and while the shell still holds it open for writing
        using var held = new FileStream(P(root, "retarget-now.txt"), FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite);
        Assert.Equal(0, Move(out o, root, Sdk));
        Assert.Equal(plan, o);
    }

    [Fact]
    public void AFailedWriteSaysToRunItAgain()
    {
        if (!OperatingSystem.IsWindows()) return;   // elsewhere a read-only file can be replaced
        using var t = new TempDir();
        t.File("a/A.csproj", Project(""));
        var b = t.File("b/B.csproj", Project(""));
        File.SetAttributes(b, FileAttributes.ReadOnly);
        try
        {
            Assert.Equal(2, Move(out var o, t.Path, "--write"));
            Assert.Contains("RESULT: CANNOT WRITE", o);
            Assert.Contains("run the same command again", o);
            Assert.False(File.Exists(b + ".sfmb-retarget.tmp"));
        }
        finally { File.SetAttributes(b, FileAttributes.Normal); }
        Assert.Equal(0, Move(out var again, t.Path, "--write"));
        Assert.Contains("made 1 edit in 1 file", again);
        Assert.Equal(Project("", "net10.0"), File.ReadAllText(b));
    }

    [Theory]
    [InlineData("--from|net9.0", "--to")]
    [InlineData("--to|net10.0", "--from")]
    [InlineData("--from|net48|--to|net10.0", "net48")]
    [InlineData("--from|netstandard2.0|--to|net10.0", "netstandard2.0")]
    [InlineData("--from|net9.0|--to|net10", "for example: --to net10.0")]
    [InlineData("--from|net9.0-windows|--to|net10.0", "net9.0-windows")]
    [InlineData("--from|net10.0|--to|net9.0", "higher")]
    [InlineData("--from|net9.0|--to|net9.0", "higher")]
    [InlineData("--from|net9.0|--to|net10.0|--sdk|9.0.321", "--sdk")]
    [InlineData("--from|net9.0|--to|net10.0|--sdk|10.0.x", "10.0.x")]
    public void BadInputIsRefusedAndNothingIsWritten(string joined, string says)
    {
        using var t = new TempDir();
        t.File("MyTool.csproj", Project(Package("xunit", "2.9.2")));
        var before = Snapshot(t.Path);
        Assert.Equal(2, RunApp(out var o, new[] { "retarget", t.Path }.Concat(joined.Split('|')).ToArray()));
        Assert.Contains("RESULT: CANNOT RETARGET (", o);
        Assert.Contains(says, o);
        AssertUnchanged(t.Path, before);
    }

    [Fact]
    public void AFolderThatIsMissingOrHoldsNoProjectIsRefused()
    {
        using var t = new TempDir();
        t.File("README.md", "net9.0\n");
        Assert.Equal(2, Move(out var o, P(t.Path, "nope")));
        Assert.Contains("isn't a folder", o);
        Assert.Equal(2, Move(out o, t.Path));
        Assert.Contains("holds no .NET project file", o);
    }

    /// <summary>--from and --to are rename's options too; a missing value is explained for the command that was run.</summary>
    [Fact]
    public void AMissingValueIsExplainedForThisCommand()
    {
        Assert.Null(Args.Parse(new[] { "--from" }, Retarget.Spec, out var error));
        Assert.Contains("--from needs the .NET version the tool is on now after it, for example: --from net9.0", error);
        Assert.Null(Args.Parse(new[] { "--sdk" }, Retarget.Spec, out error));
        Assert.Contains("for example: --sdk 10.0.405", error);
        Assert.Null(Args.Parse(new[] { "--from" }, Rename.Spec, out error));
        Assert.Contains("--from needs the old name prefix after it, for example: --from MyMod_", error);
    }

    [Theory]
    [InlineData("ci.yml")]
    [InlineData("Directory.Build.props")]
    [InlineData("MyTool.fsproj")]
    public void TheLogIsNotWrittenOverAFileThisCommandReads(string name)
    {
        using var t = new TempDir();
        var file = t.File(name, "keep");
        Assert.Equal(2, Move(out _, t.Path, "--log", file));
        Assert.Equal("keep", File.ReadAllText(file));
    }

    [Fact]
    public void TheHelpNamesTheCommand()
    {
        Assert.Equal(0, RunApp(out var o, "--help"));
        Assert.Contains("  retarget ", o);
        Assert.Equal(0, RunApp(out var h, "retarget", "--help"));
        Assert.Contains("example: sf-mod-build retarget . --from net9.0 --to net10.0", h);
    }
}
