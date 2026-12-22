// sf-mod-build validate [sfmod.json]: reads a project file and reports every problem in it, each naming the file, the
// field and the fix. Exit 0 when the file is usable (warnings allowed), 2 when it has a problem. It changes nothing.
namespace SfModBuild;

internal static class Validate
{
    public const string Usage =
        "usage: sf-mod-build validate [<sfmod.json or its folder>] [--verbose] [--log <file>]\n" +
        "  checks the project file (default: sfmod.json in the current folder) and prints what a build would use,\n" +
        "  with each command it would run on a \"runs:\" line (read them before building a downloaded mod)";

    public static readonly ArgSpec Spec = new(Array.Empty<string>(), Array.Empty<string>(), MaxPositionals: 1);

    public static int Run(ParsedArgs p, TextWriter stdout)
    {
        var path = p.Positionals.Count > 0 ? p.Positionals[0] : Path.Combine(Environment.CurrentDirectory, SfModProject.FileName);
        var problems = new List<ProjectProblem>();
        var project = SfModProject.Load(path, problems);
        var shown = Path.GetFullPath(path);
        if (Directory.Exists(shown)) shown = Path.Combine(shown, SfModProject.FileName);
        foreach (var x in problems)
        {
            stdout.WriteLine(x.Format(shown));
            Log.Write(x.Format(shown));
        }
        var errors = problems.Count(x => !x.IsWarning);
        if (project == null)
        {
            stdout.WriteLine($"RESULT: {errors} PROBLEM(S) in {shown}; fix them and run validate again");
            return ExitCodes.BadInput;
        }
        // every line goes through OneLine, not only the runs: lines: a raw ESC on a later line (a zip.files target, a
        // dist path) could otherwise move the cursor back up and overwrite a runs: line on a VT terminal
        Print(project, new OneLineWriter(stdout));
        var warnings = problems.Count - errors;
        stdout.WriteLine(warnings == 0 ? "RESULT: OK" : $"RESULT: OK (with {warnings} WARNING(S): see above)");
        return ExitCodes.Ok;
    }

    static void ScriptLines(SfModProject.ScriptsSection s, string first, TextWriter o)
    {
        o.WriteLine($"{first}from {string.Join("; ", s.Sources)}");
        if (s.Namespaces.Count > 0) o.WriteLine($"          namespaces {string.Join(", ", s.Namespaces)}");
        if (s.Files.Count > 0) o.WriteLine($"          files {string.Join(", ", s.Files)}");
        if (!s.Optimize) o.WriteLine("          compiled without -optimize (scripts.optimize is false)");
    }

    static void Print(SfModProject p, TextWriter o)
    {
        o.WriteLine($"project:  {p.File}");
        o.WriteLine($"mod:      {p.Name} {p.Version}");
        // before the voice step has run its files aren't on disk, but a build makes them and pack puts them in Main,
        // so the archive lines show Main (and its console copies) for a voice mod from the start
        var mainLater = !p.HasMainArchive && p.Voice != null;
        var archives = p.ArchiveNames.ToList();
        if (mainLater) archives.Insert(0, p.Ba2Name);
        o.WriteLine(archives.Count switch
        {
            0 when p.ZipArchives.Count > 0 => $"plugin:   {p.Plugin} (pack makes no archive: no scripts or loose files; zip.archives lists {string.Join(" and ", p.ZipArchives.Select(a => $"\"{a}\""))})",
            0 => $"plugin:   {p.Plugin} (no archive: no scripts or loose files)",
            1 => $"plugin:   {p.Plugin} (archive \"{archives[0]}\")",
            _ => $"plugin:   {p.Plugin} (archives {string.Join(" and ", archives.Select(a => $"\"{a}\""))})",
        });
        if (p.Assets == null) o.WriteLine("assets:   none");
        else
        {
            o.WriteLine($"assets:   from {p.Assets.Source}: {p.Assets.General.Count} general file(s), {p.Assets.Textures.Count} texture(s)"
                + (p.Assets.UncompressedMain ? " (sound or lip files, so Main is packed uncompressed)" : ""));
            if (p.Assets.XboxTextures != null) o.WriteLine($"          Xbox textures from {p.Assets.XboxTextures}: {p.Assets.XboxTextureFiles.Count} file(s)");
        }
        if (p.Voice != null)
        {
            o.WriteLine((p.Voice.Source != null ? $"voice:    WAVs from {Voice.WavRoot(p.Voice.Source, p.Plugin)}: {Voice.IndexWavs(Voice.WavRoot(p.Voice.Source, p.Plugin)).Count} line WAV(s)"
                    : p.Voice.Reuse.Count > 0 ? "voice:    no WAVs (reuse only)" : "voice:    no WAVs (console copies of the voice .wem in assets.source only)")
                + $"; made files in {p.Voice.Data}: {p.Voice.Files.Count} (packed into Main, uncompressed)");
            foreach (var r in p.Voice.Reuse)
                o.WriteLine($"          reuse: lines with no WAV take {r.From}'s recording of the same voice type and number, from "
                    + string.Join(", ", r.Sources.Append("--masters-dir").Append("the game's Data")));
            foreach (var m in p.Voice.Replace)
            {
                var root = p.Voice.Source != null ? Voice.ReplaceRoot(p.Voice.Source, m) : null;
                o.WriteLine($"          replace: {m}'s lines get new recordings from " + (root != null ? $"{root}: {Voice.IndexWavs(root).Count} WAV(s)" : $"{p.Voice.Source}\\Sound\\Voice\\{m} (not there yet)"));
            }
            if (p.Voice.Source != null)
                o.WriteLine($"          Wwise project {p.Voice.WwiseProject ?? "a copy of the Creation Kit's Tools\\wwise\\Starfield"}, conversion \"{p.Voice.Conversion}\"" +
                (p.Voice.Faces.Count > 0 ? $"; faces {string.Join(", ", p.Voice.Faces.Select(f => $"{f.Key} {f.Value}"))}" : "") +
                (p.Voice.Spoken.Count > 0 ? $"; spoken text for {p.Voice.Spoken.Count} line(s)" : ""));
        }
        foreach (var a in p.Archives)
            o.WriteLine(a.File != null ? $"archive:  \"{a.Name}\" copied from {a.File}"
                : $"archive:  \"{a.Name}\" packed from {a.Source}" + (a.Uncompressed ? ", uncompressed" : "") + (a.Dds ? ", format DDS" : ""));
        if (p.Scripts == null) o.WriteLine("scripts:  none");
        else ScriptLines(p.Scripts, "scripts:  ", o);
        foreach (var part in p.Parts)
        {
            var own = part.ArchiveNames.Select(a => $"\"{a}\"").ToList();
            o.WriteLine($"part:     {part.Plugin} " + own.Count switch
            {
                0 => part.Assets == null ? "(no scripts, so no archive)" : "(no archive: no scripts or loose files)",
                1 => $"(archive {own[0]})",
                _ => $"(archives {string.Join(" and ", own)})",
            });
            if (part.Assets != null)
                o.WriteLine($"          assets from {part.Assets.Source}: {part.Assets.General.Count} general file(s), {part.Assets.Textures.Count} texture(s)"
                    + (part.Assets.UncompressedMain ? " (sound or lip files, so Main is packed uncompressed)" : part.Assets.Stored ? " (Main is packed uncompressed)" : ""));
            if (part.Scripts != null) ScriptLines(part.Scripts, "          scripts ", o);
        }
        if (p.BuilderPrebuilt != null)
            o.WriteLine($"builder:  prebuilt {p.BuilderPrebuilt}, copied into dist as {p.Plugin}");
        else
        {
            o.WriteLine(Common.OneLine(p.BuilderProject != null ? $"builder:  {p.BuilderProject}" : $"builder:  command {p.BuilderCommand![0]}"));
            // quoted as the build quotes them, so one argument with a space doesn't look like two
            o.WriteLine(Common.OneLine($"          args {Plugin.Join(p.BuilderArgs, p.BuilderCommand?[0])}"));
            // every program a build would run, so a downloaded mod's sfmod.json can be read before it is built; the
            // loader already refuses control characters in them, and OneLine is a second guard for these lines
            o.WriteLine(Common.OneLine($"runs:     {Plugin.Shown(p)}"));
        }
        foreach (var line in Steps.Shown(p)) o.WriteLine(Common.OneLine($"runs:     {line}"));
        o.WriteLine($"dist:     {p.Dist}");
        o.WriteLine($"stage:    {p.Stage}");
        var xboxArchives = (p.HasMainArchive || mainLater ? new[] { p.XboxBa2Name, p.PsBa2Name } : Array.Empty<string>())
            .Concat(p.HasTexturesArchive ? new[] { p.XboxTexturesBa2Name, p.PsTexturesBa2Name } : Array.Empty<string>()).ToList();
        o.WriteLine($"xbox:     {(!p.Xbox ? "no" : xboxArchives.Count == 0 ? p.CreationsSplit ? $"yes, {p.Plugin} without archives in {p.CreationsFolder(p.PluginBase)}" : $"yes, but there is nothing to pack for it; {p.CreationsOut} isn't made" : $"yes, {string.Join(", ", xboxArchives.Select(a => $"\"{a}\""))} in {p.CreationsFolder(p.PluginBase)}")}"
            + (p.Xbox && p.Voice != null ? $"; console voice: yes ({ConsoleWems(p.Voice.DataXbox)} file(s) in {p.Voice.DataXbox})" : ""));
        foreach (var x in p.CreationsSplit ? p.Parts : Array.Empty<SfModProject.Part>())
        {
            var console = (x.HasMainArchive ? new[] { x.XboxBa2Name, x.PsBa2Name } : Array.Empty<string>())
                .Concat(x.HasTexturesArchive ? new[] { x.XboxTexturesBa2Name, x.PsTexturesBa2Name } : Array.Empty<string>()).ToList();
            o.WriteLine($"          {(console.Count == 0 ? $"{x.Plugin} without archives" : string.Join(", ", console.Select(a => $"\"{a}\"")))} in {p.CreationsFolder(x.PluginBase)}");
        }
        if (!Zip.Splits(p))
        {
            o.WriteLine($"zip:      {p.ZipPath}");
            o.WriteLine($"          holds {p.Plugin}" + string.Concat(p.Parts.Select(x => $", {x.Plugin}")) + string.Concat(archives.Concat(p.ZipArchives).Select(a => $", {a}")) + string.Concat(p.ZipFiles.Concat(p.Parts.SelectMany(x => x.ZipFiles)).Select(f => $", {f.NameInZip}")));
        }
        else
        {
            // one zip per plugin: the main zip holds what no part owns, each part zip its plugin and its own archive
            var mine = archives.Where(a => !p.Parts.Any(x => x.ArchiveNames.Contains(a, StringComparer.OrdinalIgnoreCase)))
                .Concat(p.ZipArchives.Where(a => Zip.ArchiveOwner(p, a) == -1));
            o.WriteLine($"zip:      {p.ZipPath}");
            o.WriteLine($"          holds {p.Plugin}" + string.Concat(mine.Select(a => $", {a}")) + string.Concat(p.ZipFiles.Select(f => $", {f.NameInZip}")) + ", and the other top-level files in dist");
            for (var k = 0; k < p.Parts.Count; k++)
            {
                var x = p.Parts[k];
                var z = Zip.PartZipPath(p, x);
                var own = p.ZipArchives.Where(a => Zip.ArchiveOwner(p, a) == k);
                o.WriteLine($"zip:      {(z ?? "(no name: set zipPart on " + x.Plugin + ")")}");
                o.WriteLine($"          holds {x.Plugin}" + string.Concat(x.ArchiveNames.Concat(own).Select(a => $", {a}")) + string.Concat(x.ZipFiles.Select(f => $", {f.NameInZip}")) + ", and a copy of each LICENSE or COPYING file");
            }
        }
        // check.checker is a program a build runs and check.args go to it, so this line is escaped like the runs: lines
        o.WriteLine(Common.OneLine($"check:    {p.Checker ?? "sf-mod-check or sfmodcheck from PATH"}{(p.CheckRequired ? ", required" : ", a missing checker is a WARNING")}"
            + (p.CheckArgs.Count > 0 ? $", extra options {Plugin.Join(p.CheckArgs, p.Checker)}" : "")
            + p.CheckMovedRefs switch
            {
                MovedRefsMode.Auto => ", moved references compared (a zip named with spike is a spike)",
                MovedRefsMode.Spike => ", moved references compared (as a spike)",
                MovedRefsMode.Release => ", moved references compared (as a release)",
                _ => "",
            }));
    }

    /// <summary>The .wem files the voice step made for Xbox so far (0 when the folder isn't there or can't be read).</summary>
    static int ConsoleWems(string folder)
    {
        try { return Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.wem", SearchOption.AllDirectories).Count() : 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    /// <summary>Writes each line through <see cref="Common.OneLine"/>, so no value from sfmod.json can move the cursor
    /// or start a new line in validate's report. Every Write and WriteLine overload ends in one of these (the base
    /// class turns numbers, objects and spans into strings or char arrays), and WriteLine() writes a real line break.</summary>
    internal sealed class OneLineWriter(TextWriter inner) : TextWriter
    {
        public override System.Text.Encoding Encoding => inner.Encoding;
        public override void Write(char value) => inner.Write(Common.OneLine(value.ToString()));
        public override void Write(char[] buffer, int index, int count) => inner.Write(Common.OneLine(new string(buffer, index, count)));
        public override void Write(string? value) => inner.Write(Common.OneLine(value ?? ""));
        public override void WriteLine() => inner.WriteLine();
        public override void WriteLine(string? value) => inner.WriteLine(Common.OneLine(value ?? ""));
    }
}
