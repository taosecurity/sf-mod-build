using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace SfModBuild.Tests;

/// <summary>Checks the dotnet new sfmod template (templates\sfmod, copied into the test output as template\) with
/// no game: its sfmod.json passes validation, and the names the template engine replaces line up.</summary>
public class TemplateTests
{
    static readonly string Template = Path.Combine(AppContext.BaseDirectory, "template");

    static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Template, .. parts]));

    [Fact]
    public void TemplateSfmodJsonPassesValidation()
    {
        var problems = new List<ProjectProblem>();
        var p = SfModProject.Load(Path.Combine(Template, "sfmod.json"), problems);
        Assert.True(problems.Count == 0, string.Join("\n", problems.Select(x => x.Format("sfmod.json"))));
        Assert.NotNull(p);
        Assert.Equal("MyMod.esm", p!.Plugin);
        Assert.Equal("0.1.0", p.Version);
    }

    [Fact]
    public void TemplateConfigNamesMatchTheFiles()
    {
        using var doc = JsonDocument.Parse(Read(".template.config", "template.json"));
        var root = doc.RootElement;
        Assert.Equal("sfmod", root.GetProperty("shortName").GetString());
        Assert.Equal("MyMod", root.GetProperty("sourceName").GetString());
        var prefix = root.GetProperty("symbols").GetProperty("prefix");
        Assert.Equal("MYM", prefix.GetProperty("defaultValue").GetString());
        // The prefix the user types is cleaned into a Papyrus-safe namespace before it replaces MYM.
        var safe = root.GetProperty("symbols").GetProperty("safePrefix");
        Assert.Equal("prefix", safe.GetProperty("parameters").GetProperty("source").GetString());
        Assert.Equal("MYM", safe.GetProperty("replaces").GetString());
        Assert.Equal("MYM", safe.GetProperty("fileRename").GetString());

        // The script sits in the prefix's namespace folder, and the builder attaches it by that name.
        var psc = Read("Scripts", "Source", "MYM", "StarterQuestScript.psc");
        Assert.StartsWith("Scriptname MYM:StarterQuestScript extends Quest", psc);
        Assert.Contains("GameplayOption Property MYM_Option_Debug Auto Const Mandatory", psc);
        Assert.Contains("Debug.Trace(\"[MyMod] \"", psc);
        var program = Read("Builder", "Program.cs");
        Assert.Contains("\"MYM:StarterQuestScript\"", program);
        Assert.Contains("Name = \"MYM_Option_Debug\"", program);
        Assert.Contains("GameplayOptions.Debug(mod, \"MYM_Option_Debug\"", program);
        Assert.Contains("Plugin.New(\"MyMod.esm\"", program);
    }

    [Fact]
    public void AuthorOptionIsModAuthorOnTheCommandLine()
    {
        // "--author" is one of dotnet new's own options, so without this the option shows up as --param:author.
        using var doc = JsonDocument.Parse(Read(".template.config", "dotnetcli.host.json"));
        var info = doc.RootElement.GetProperty("symbolInfo");
        Assert.Equal("mod-author", info.GetProperty("author").GetProperty("longName").GetString());
        Assert.Equal("prefix", info.GetProperty("prefix").GetProperty("longName").GetString());
        using var template = JsonDocument.Parse(Read(".template.config", "template.json"));
        Assert.Equal("AUTHOR_NAME", template.RootElement.GetProperty("symbols").GetProperty("author").GetProperty("replaces").GetString());
    }

    [Fact]
    public void TemplateBuilderPinsExactVersions()
    {
        var csproj = Read("Builder", "MyMod.Builder.csproj");
        // The numbers live in the project file alone; TheDocsNameTheTemplatesPins compares the docs with it.
        TemplatePin("Taosecurity.Starfield.BuildKit");
        TemplatePin("Mutagen.Bethesda.Starfield");
        Assert.Contains("<TargetFramework>net10.0</TargetFramework>", csproj);
        Assert.Contains("<RollForward>Major</RollForward>", csproj);
    }

    /// <summary>The version the template pins a package to. An exact pin, [x.y.z], or the test fails.</summary>
    static string TemplatePin(string package)
    {
        var m = Regex.Match(Read("Builder", "MyMod.Builder.csproj"),
            "<PackageReference Include=\"" + Regex.Escape(package) + "\" Version=\"\\[(\\d+\\.\\d+\\.\\d+)\\]\" />");
        Assert.True(m.Success, $"the template doesn't pin {package} to one exact version, [x.y.z]");
        return m.Groups[1].Value;
    }

    /// <summary>BuildKit 0.9.1's RecordCopy can write wrong record links with no message.</summary>
    [Fact]
    public void TheTemplatesBuildKitWritesTheLinksOfCopiedRecordsRight()
    {
        var pin = TemplatePin("Taosecurity.Starfield.BuildKit");
        Assert.True(Version.Parse(pin) >= new Version(0, 10, 2), $"the template pins BuildKit {pin}, older than 0.10.2");
    }

    [Fact]
    public void TheDocsNameTheTemplatesPins()
    {
        var buildKit = TemplatePin("Taosecurity.Starfield.BuildKit");
        var mutagen = TemplatePin("Mutagen.Bethesda.Starfield");

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root != null && !(File.Exists(Path.Combine(root.FullName, "README.md")) && Directory.Exists(Path.Combine(root.FullName, "src"))))
            root = root.Parent;
        Assert.True(root != null, "README.md and src weren't found above the test output, so the docs can't be checked");
        // Line breaks and indents become one space, so a sentence may wrap anywhere.
        string Doc(string name) => Regex.Replace(File.ReadAllText(Path.Combine(root!.FullName, name)), @"\s+", " ");

        Assert.Contains($"BuildKit {buildKit} is built and tested with Mutagen.Bethesda.Starfield {mutagen}.",
            Read("Builder", "MyMod.Builder.csproj"));
        Assert.Contains($"`Taosecurity.Starfield.BuildKit` {buildKit} and `Mutagen.Bethesda.Starfield` {mutagen}, both pinned exactly",
            Doc("README.md"));
        Assert.Contains($"builder pins `Taosecurity.Starfield.BuildKit` `[{buildKit}]` and `Mutagen.Bethesda.Starfield` `[{mutagen}]`",
            Doc("AGENTS.md"));
        // The newest entry is the first in the file.
        var line = Regex.Match(File.ReadAllText(Path.Combine(root!.FullName, "CHANGELOG.md")),
            @"^(?:- )?The `sfmod` template's builder pins `Taosecurity\.Starfield\.BuildKit` `\[(\d+\.\d+\.\d+)\]`", RegexOptions.Multiline);
        Assert.True(line.Success, "CHANGELOG.md has no line that says which BuildKit the template pins");
        Assert.Equal(buildKit, line.Groups[1].Value);
    }

    /// <summary>The starter makes no name in code, so renaming its prefix must not list one (0.9.0 listed the prefix
    /// in the builder's header comment).</summary>
    [Fact]
    public void RenamingTheStartersPrefixListsNoNameMadeInCode()
    {
        var o = new StringWriter();
        var code = App.Run(["rename", Template, "--from", "MYM_", "--to", "BejMYM_"], new FakeHostEnv(), o);
        Assert.True(code == 0, o.ToString());
        Assert.Contains("changed  Builder", o.ToString());
        Assert.DoesNotContain("a name made in code", o.ToString());
    }

    [Fact]
    public void TemplateReadmeSaysHowToTurnOnPapyrusLogging()
    {
        var readme = Read("README.md");
        Assert.Contains("bEnableLogging=1", readme);
        Assert.Contains("bEnableTrace=1", readme);
        Assert.Contains("Show Debug Messages (PC only)", readme);
        Assert.True(File.Exists(Path.Combine(Template, "LICENSE")));
        Assert.True(File.Exists(Path.Combine(Template, ".gitignore")));
    }
}
