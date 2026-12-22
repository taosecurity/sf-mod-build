// sf-mod-build kit [sfmod.json] --site nexus|creations --tested <sha256 or checksum file> --out <new folder>: puts what
// you upload to a site in one new folder: the tested zip (for Creations, the plugin and archives out of that zip and
// their console copies from creations-out), the store texts, the page fields and the pictures sfmod.json's "kit"
// section names, and MANIFEST.txt with the SHA-256 of every file. A zip that isn't the tested one stops it. With
// --update <the last upload's folder> it also shows what changes on the page, old and new, and writes it to update.txt.
// sf-mod-build kit --archive <kit folder> --to <new folder> --uploaded "<date and link>": after your upload, proves every
// file still matches MANIFEST.txt, moves the kit there and writes the upload in its MANIFEST.txt.
// It never uploads, never writes over a file, and a run that fails leaves no half-made folder.
// Exit 0 made or filed, 1 a problem stopped it, 2 it can't run (a wrong option or project file).
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace SfModBuild;

internal static class Kit
{
    public const string Usage =
        "usage: sf-mod-build kit [<sfmod.json or its folder>] --site nexus|creations --tested <SHA-256 or checksum file> --out <new folder>\n" +
        "                        [--zip <zip>] [--update <folder of the last upload>] [--verbose] [--log <file>]\n" +
        "       sf-mod-build kit --archive <kit folder> --to <new folder> --uploaded \"<date and link>\"\n" +
        "  makes a folder with everything one upload needs, from the zip you tested and sfmod.json's \"kit\" section:\n" +
        "    \"kit\": {\n" +
        "      \"nexus\": {\n" +
        "        \"texts\": [\"store/nexus-description.bbcode.txt\", \"store/short-description.txt\"],\n" +
        "        \"fields\": [\"store/page.md\"],\n" +
        "        \"pictures\": \"store/nexus-pictures\"\n" +
        "      },\n" +
        "      \"creations\": { \"texts\": [\"store/creations-description.txt\"], \"pictures\": \"store/creations-pictures\" }\n" +
        "    }\n" +
        "  texts      the store texts, copied byte for byte\n" +
        "  fields     your notes for the page's other fields and the upload steps; {version}, {name}, {plugin} and {zip} in\n" +
        "             them are filled in, and everything else stays as it is\n" +
        "  pictures   a folder; its .png, .jpg, .jpeg, .webp and .gif files go in the kit's images folder\n" +
        "  the paths may hold {name}, {plugin} (the plugin in the zip, so each part can have its own) and {version}\n" +
        "             (not in a text's file name: --update finds the last upload's text by its name)\n" +
        "  --site     nexus: the zip goes in as it is. creations: the plugin and archives come out of the zip byte for byte,\n" +
        "             and with \"xbox\": true the _xbox and _ps archives come from creations-out, once its other files are\n" +
        "             proved to be the zip's\n" +
        "  --tested   the SHA-256 the zip had when you tested it, or a checksum file with a \"<sha256>  <zip name>\" line\n" +
        "  --zip      the zip (default: the one zip writes for the mod's version); a part's zip needs it. One\n" +
        "             without the version in its name gets a WARNING: kit can't tell whether it was built at that version\n" +
        "  --out      the kit's folder; it must be new or empty\n" +
        "  --update   the folder with the texts that are on the page now, such as the last kit you filed: every text that\n" +
        "             changed is shown, old and new, and written to update.txt with the pictures that changed\n" +
        "  --archive  after you uploaded: checks every file against the kit's MANIFEST.txt and moves the kit to --to\n" +
        "  --uploaded when and where it went up, for MANIFEST.txt, for example \"2026-12-22 https://www.nexusmods.com/starfield/mods/0\"\n" +
        "  kit uploads nothing; that step is yours\n" +
        "  exit codes: 0 made or filed, 1 a problem stopped it (nothing made or moved; or RESULT: FILED, when only\n" +
        "  the old kit folder is left to delete), 2 it couldn't run";

    public static readonly ArgSpec Spec = new(
        new[] { "--site", "--zip", "--tested", "--out", "--update", "--archive", "--to", "--uploaded" }, Array.Empty<string>(), MaxPositionals: 1,
        Texts: new Dictionary<string, (string, string)>
        {
            ["--site"] = ("the site", "nexus"),
            ["--zip"] = ("the zip you tested", "MyMod-0.1.0.zip"),
            ["--tested"] = ("the tested zip's SHA-256 or a checksum file", "tested.sha256"),
            ["--out"] = ("a new folder for the kit", "upload/nexus"),
            ["--update"] = ("the last upload's folder", "uploads/2026-12-01"),
            ["--archive"] = ("the kit's folder", "upload/nexus"),
            ["--to"] = ("a new folder to file the kit in", "uploads/2026-12-22"),
            ["--uploaded"] = ("the upload's date and link", "\"2026-12-22 https://www.nexusmods.com/starfield/mods/0\""),
        });

    public const string Manifest = "MANIFEST.txt";
    public const string UpdateFile = "update.txt";
    const string Images = "images";
    const string UploadedLine = "# uploaded: ";
    const string NotYet = "not yet";
    const string KitMark = ", upload kit for ";
    static readonly string[] PictureTypes = { ".png", ".jpg", ".jpeg", ".webp", ".gif" };
    static readonly UTF8Encoding Utf8 = new(false, true);

    // "<sha256>  <name>", "<sha256> *<name>", or the hash alone
    static readonly Regex SumLine = new(@"^\s*([0-9a-fA-F]{64})(?:\s+\*?(.+?))?\s*$", RegexOptions.CultureInvariant);

    public static int Run(ParsedArgs p, TextWriter stdout)
    {
        string? Given(params string[] options) => options.FirstOrDefault(o => p.Get(o) != null);
        if (p.Get("--archive") is { } kit)
        {
            if (p.Positionals.Count > 0 || Given("--site", "--zip", "--tested", "--out", "--update") != null)
                return Cannot(stdout, "--archive takes only the kit's folder, --to and --uploaded. Fix: leave the rest off");
            if (p.Get("--to") is not { } to || p.Get("--uploaded") is not { } uploaded)
                return Cannot(stdout, "--archive needs the folder to file the kit in and the upload's date and link. Fix: add --to <new folder> --uploaded \"<date and link>\"");
            return Archive(Common.Full(kit), Common.Full(to), Common.OneLine(uploaded.Trim()), stdout);
        }
        if (Given("--to", "--uploaded") is { } only)
            return Cannot(stdout, $"{only} goes with --archive. Fix: add --archive <kit folder>, or leave {only} off");
        var site = p.Get("--site");
        if (site is not ("nexus" or "creations"))
            return Cannot(stdout, $"{(site == null ? "the site is missing" : $"\"{Common.OneLine(site)}\" isn't a site kit knows")}. Fix: add --site nexus or --site creations");
        if (p.Get("--tested") is not { } tested)
            return Cannot(stdout, "the tested zip's SHA-256 is missing. Fix: add --tested <SHA-256 or checksum file>; zip prints it on its \"sha256\" line, so write it down when the zip passes its test");
        if (p.Get("--out") is not { } outOption)
            return Cannot(stdout, "the kit's folder is missing. Fix: add --out <new folder>");
        var output = Common.Full(outOption);
        if (Taken(output) is { } taken) return Cannot(stdout, $"--out {taken}. Fix: give a new folder");
        var project = Common.LoadProject(p, stdout, "CANNOT MAKE THE KIT");
        if (project == null) return ExitCodes.BadInput;
        if (Common.Unfinished(project, "kit") is { } unfinished) return Cannot(stdout, unfinished);
        if (!project.KitSites.TryGetValue(site, out var section))
            return Cannot(stdout, $"{project.File} has no \"kit\" section for {site}. Fix: add \"kit\": {{ \"{site}\": {{ \"texts\": [\"store/description.txt\"] }} }} (sf-mod-build kit --help shows a full one)");
        var zip = Path.GetFullPath(p.Get("--zip") ?? project.ZipPath);
        if (!File.Exists(zip)) return Cannot(stdout, $"there is no zip at {zip}. Fix: give the zip you tested with --zip");
        var update = p.Get("--update") is { } u ? Common.Full(u) : null;
        if (update != null && !Directory.Exists(update)) return Cannot(stdout, $"--update {update} isn't a folder. Fix: give the folder that holds the texts on the page now");
        try
        {
            if (TestedHash(tested, Path.GetFileName(zip), out var why) is not { } want) return Cannot(stdout, why!);
            return Make(project, site, section, zip, want, output, update, stdout);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Write($"kit: {e}");
            return Failed(stdout, $"{e.Message.TrimEnd('.')}. Fix: check that the files the kit takes are whole and not open in another program, then run again");
        }
    }

    static int Cannot(TextWriter stdout, string why)
    {
        stdout.WriteLine($"RESULT: CANNOT MAKE THE KIT ({why})");
        return ExitCodes.BadInput;
    }

    static int Failed(TextWriter stdout, string why)
    {
        stdout.WriteLine($"RESULT: NO KIT, nothing was made ({why})");
        return ExitCodes.Failed;
    }

    /// <summary>Why a folder to be made is taken (it is a file, or holds something), else null.</summary>
    static string? Taken(string folder) =>
        File.Exists(folder) ? $"{folder} is a file"
        : Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any() ? $"{folder} already holds files, and kit never writes over any" : null;

    /// <summary>The SHA-256 --tested gives: itself, or the line of a checksum file that names the zip.</summary>
    static string? TestedHash(string tested, string zipName, out string? error)
    {
        error = null;
        if (Regex.IsMatch(tested, @"^[0-9a-fA-F]{64}\z")) return tested.ToLowerInvariant();
        var file = Path.GetFullPath(tested);
        if (!File.Exists(file))
        {
            error = $"--tested \"{Common.OneLine(tested)}\" is neither a SHA-256 (64 letters and digits) nor a file. Fix: give the SHA-256 the zip had when you tested it, or a checksum file";
            return null;
        }
        if (file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            error = $"--tested {file} is a zip, not a checksum. Fix: give that zip with --zip, and the SHA-256 it had when you tested it with --tested";
            return null;
        }
        var lines = File.ReadLines(file).Select(l => SumLine.Match(l)).Where(m => m.Success)
            .Select(m => (Hash: m.Groups[1].Value.ToLowerInvariant(), Name: m.Groups[2].Value.Split('/', '\\')[^1])).ToList();
        var hits = lines.Where(l => Common.Same(l.Name, zipName)).Select(l => l.Hash).Distinct().ToList();
        if (hits.Count == 0 && lines.Count == 1 && lines[0].Name.Length == 0) hits.Add(lines[0].Hash);
        if (hits.Count == 1) return hits[0];
        error = $"{file} has {(hits.Count == 0 ? "no" : "more than one")} SHA-256 for {zipName}. Fix: give a file with one line \"<sha256>  {zipName}\", or the SHA-256 itself";
        return null;
    }

    /// <summary>One file of the kit: its name there and how it is written.</summary>
    sealed record Item(string Name, Action<string> Write);

    static int Make(SfModProject project, string site, SfModProject.KitSite section, string zip, string want, string output, string? update, TextWriter stdout)
    {
        var zipName = Path.GetFileName(zip);
        var got = Zip.Sha256(zip);
        if (got != want)
            return Failed(stdout, $"{zip} isn't the tested zip: its SHA-256 is {got}, and the tested one's is {want}. Fix: give the zip you tested with --zip, or test this one and give its SHA-256");
        stdout.WriteLine($"tested   {Common.OneLine(zipName)} ({got})");

        var problems = new List<string>();
        var names = Zip.ZipPaths(project).Select(x => Path.GetFileName(x)!).ToList();
        if (!names.Contains(zipName, StringComparer.OrdinalIgnoreCase))
            problems.Add($"{zipName} isn't a zip this project makes at version {project.Version} ({string.Join(", ", names)}), so the kit's version and names could be wrong. Fix: use the sfmod.json the zip was built with. If repack wrote it under a new name, rename it to the zip it came from");
        else if (!zipName.Contains(project.Version, StringComparison.Ordinal))
            stdout.WriteLine($"WARNING  {Common.OneLine(zipName)} doesn't have {project.Version}, the version in sfmod.json, in its name, so kit can't tell whether it was built at that version, which goes in the page fields. Check that it was");

        using var archive = ZipFile.OpenRead(zip);
        var top = archive.Entries.Where(e => e.Name.Length > 0 && e.Name == e.FullName).ToList();
        var plugins = top.Where(e => Zip.IsPluginFile(e.Name)).ToList();
        var own = project.Parts.Select(x => x.Plugin).Prepend(project.Plugin).ToList();
        // with zip.split false, zip ships a plugin sfmod.json doesn't name beside the mod's own
        if (project.ZipSplit ? plugins.Count == 0 || plugins.Any(e => !own.Contains(e.Name, StringComparer.OrdinalIgnoreCase)) : !plugins.Any(e => Common.Same(e.Name, project.Plugin)))
            problems.Add($"{zipName} holds {(plugins.Count == 0 ? "no plugin" : string.Join(", ", plugins.Select(e => e.Name)))}, and this project's is {string.Join(", ", own)}. Fix: give this project's zip");
        var plugin = Path.GetFileNameWithoutExtension(plugins.Count == 1 ? plugins[0].Name : project.Plugin);
        var values = new Dictionary<string, string> { ["name"] = project.Name, ["plugin"] = plugin, ["version"] = project.Version, ["zip"] = zipName };
        string Here(string path) => Common.Full(Path.Combine(project.Folder, SfModProject.Expand(path, values).Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar)));

        foreach (var e in top.Where(IsArchive))
        {
            using var s = e.Open();
            if (!Common.WholeArchive(s)) problems.Add($"\"{e.Name}\" in {zipName} {Common.NotWhole}. Fix: run sf-mod-build pack again, then sf-mod-build zip, and test the new zip");
        }
        var items = new List<Item>();
        if (site == "nexus") items.Add(new(zipName, to => Common.CopyFile(zip, to)));
        else
        {
            if (plugins.Count > 1)
                problems.Add($"{zipName} holds {plugins.Count} plugins, and one Creation takes one. Fix: let zip write one zip for each plugin (leave zip.split out of sfmod.json), test them, and make a kit for each");
            var upload = plugins.Concat(top.Where(IsArchive)).ToList();
            // an entry made on Unix may have a backslash in its Name, which Windows reads as a folder
            foreach (var e in upload)
                if (Repack.UnsafeName(e.Name) is { } bad) problems.Add($"{zipName} has an entry with an unsafe name, \"{e.Name}\" ({bad}), that could land outside the kit. Fix: rebuild the zip with sf-mod-build zip and test it");
            foreach (var e in upload) items.Add(new(e.Name, to => e.ExtractToFile(to)));
            if (project.Xbox && upload.Any(IsArchive)) AddConsole(project, project.CreationsFolder(plugin), upload, items, problems);
            var left = archive.Entries.Where(e => e.Name.Length > 0 && !upload.Contains(e)).Select(e => e.FullName).ToList();
            if (left.Count > 0) stdout.WriteLine($"left out {Common.OneLine(string.Join(", ", left))} (in the zip, but not part of a Creation)");
        }

        var texts = new List<(string Name, string Text)>();
        foreach (var file in section.Texts.Select(Here))
        {
            if (ReadText(file, "kit.texts", problems) is not { } text) continue;
            texts.Add((Path.GetFileName(file), text));
            items.Add(new(Path.GetFileName(file), to => Common.CopyFile(file, to)));
        }
        foreach (var file in section.Fields.Select(Here))
            if (ReadText(file, "kit.fields", problems) is { } text)
                items.Add(new(Path.GetFileName(file), to => File.WriteAllText(to, SfModProject.Expand(text, values), Utf8)));
        var pictures = new List<(string Name, string File)>();
        if (section.Pictures is { } pictureFolder)
        {
            var folder = Here(pictureFolder);
            if (!Directory.Exists(folder)) problems.Add($"there is no folder {folder} (kit.pictures). Fix: put the pictures there, or change the path in {project.File}");
            else
            {
                foreach (var sub in Directory.GetDirectories(folder).Order(StringComparer.OrdinalIgnoreCase))
                    stdout.WriteLine($"left out {Common.OneLine(sub)} (a folder; kit takes only the pictures directly in {Common.OneLine(folder)})");
                foreach (var file in Directory.GetFiles(folder).Order(StringComparer.OrdinalIgnoreCase))
                    if (PictureTypes.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)) pictures.Add(($"{Images}/{Path.GetFileName(file)}", file));
                    else stdout.WriteLine($"left out {Common.OneLine(file)} (not a picture)");
                if (pictures.Count == 0) problems.Add($"{folder} (kit.pictures) holds no picture ({string.Join(", ", PictureTypes)}). Fix: put the pictures there, or leave kit.pictures out");
            }
        }

        if (update != null && problems.Count == 0)
        {
            var changes = Changes(update, texts, pictures, problems);
            if (problems.Count == 0)
            {
                changes.Insert(0, $"{zipName}, {site}: what changes on the page");
                foreach (var line in changes) stdout.WriteLine($"update   {Common.OneLine(line)}".TrimEnd());
                items.Add(new(UpdateFile, to => File.WriteAllText(to, string.Join("\n", changes) + "\n", Utf8)));
            }
        }
        items.AddRange(pictures.Select(x => new Item(x.Name, to => Common.CopyFile(x.File, to))));
        foreach (var twice in items.Select(i => i.Name).Append(Manifest).GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            problems.Add($"two files of the kit would be named {twice.Key}. Fix: rename the one sfmod.json's kit section lists");
        if (problems.Count > 0)
        {
            foreach (var x in problems) stdout.WriteLine($"PROBLEM  {Common.OneLine(x)}");
            return Failed(stdout, $"{problems.Count} PROBLEM(S)");
        }

        // made beside its place and moved there when whole, so a run that fails leaves no half-made kit
        var partial = output + Zip.PartialSuffix;
        if (Taken(partial) is { } old) return Failed(stdout, $"{old}: a run that was stopped left it. Fix: delete it and run again");
        try
        {
            Directory.CreateDirectory(partial);
            if (pictures.Count > 0) Directory.CreateDirectory(Path.Combine(partial, Images));
            var manifest = new StringBuilder()
                .Append($"# {zipName}{KitMark}{site}, made by sf-mod-build {App.Version}\n")
                .Append($"# the tested zip's SHA-256: {got}\n")
                .Append(UploadedLine).Append(NotYet).Append('\n')
                .Append("# SHA-256 of every file (sha256sum -c checks them)\n");
            foreach (var i in items)
            {
                var to = Path.Combine(partial, i.Name);
                i.Write(to);
                manifest.Append(Zip.Sha256(to)).Append("  ").Append(i.Name).Append('\n');
            }
            // the zip that went in is the one that was checked, even if it changed in between
            if (site == "nexus" && Zip.Sha256(Path.Combine(partial, zipName)) != want) throw new IOException($"{zip} changed while it was copied");
            File.WriteAllText(Path.Combine(partial, Manifest), manifest.ToString(), Utf8);
            if (Directory.Exists(output)) Directory.Delete(output);   // empty, or Delete refuses
            Directory.Move(partial, output);
        }
        catch
        {
            Discard(partial);
            throw;
        }
        foreach (var i in items) stdout.WriteLine($"in kit   {Common.OneLine(i.Name)}");
        stdout.WriteLine($"in kit   {Manifest}");
        // --zip may name an older zip than the last pack's
        if (top.Any(IsArchive) && Common.OlderArchives(project, Common.OneLine(zipName), "an earlier pack") is { } older) stdout.WriteLine(older);
        stdout.WriteLine($"RESULT: OK, the {site} kit of {Common.OneLine(zipName)} is in {output} ({items.Count + 1} files). Next: upload it yourself, then file it with sf-mod-build kit --archive");
        return ExitCodes.Ok;
    }

    /// <summary>True for a folder kit made, filed or not (rename, retarget and bump leave it as it went up).</summary>
    internal static bool IsKit(string folder)
    {
        var file = Path.Combine(folder, Manifest);
        try { return File.Exists(file) && File.ReadLines(file).FirstOrDefault()?.Contains(KitMark, StringComparison.Ordinal) == true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"{file}: {e.Message}"); return false; }
    }

    static bool IsArchive(ZipArchiveEntry e) => e.Name.EndsWith(".ba2", StringComparison.OrdinalIgnoreCase);

    static void Discard(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"{folder} couldn't be deleted: {e.Message}"); }
    }

    /// <summary>Adds the _xbox and _ps copy of every archive in the zip. They come from creations-out, which must hold
    /// the zip's own plugin and archives byte for byte: else its console archives are another build's, never tested.</summary>
    static void AddConsole(SfModProject project, string set, List<ZipArchiveEntry> upload, List<Item> items, List<string> problems)
    {
        const string fix = "Fix: put back the creations-out made with the tested zip, or build again and test the new zip (\"xbox\": false makes a PC kit)";
        foreach (var e in upload)
        {
            var file = Common.FilesNamed(set, e.Name).FirstOrDefault();
            if (file == null) problems.Add($"{set} has no {e.Name}, so its console archives can't be matched to the tested zip. {fix}");
            else if (Zip.Sha256(file) != Hash(e)) problems.Add($"{file} isn't the {e.Name} in the tested zip, so the console archives beside it are another build's. {fix}");
            if (!IsArchive(e)) continue;
            foreach (var console in new[] { "_xbox", "_ps" }.Select(s => Path.GetFileNameWithoutExtension(e.Name) + s + ".ba2"))
                if (Common.FilesNamed(set, console).FirstOrDefault() is { } copy)
                {
                    using (var s = File.OpenRead(copy))
                        if (!Common.WholeArchive(s)) problems.Add($"{copy} {Common.NotWhole}. Fix: run sf-mod-build pack again; if kit then says that creations-out isn't the tested zip's, make and test a new zip");
                    items.Add(new(console, to => Common.CopyFile(copy, to)));
                }
                else problems.Add($"{set} has no {console}, so that console's players would get the plugin without it. {fix}");
        }
    }

    static string Hash(ZipArchiveEntry e)
    {
        using var s = e.Open();
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(s)).ToLowerInvariant();
    }

    /// <summary>A text file's text as it is (a byte order mark included), or null with a problem.</summary>
    static string? ReadText(string file, string field, List<string> problems)
    {
        if (!File.Exists(file)) { problems.Add($"there is no file {file} ({field}). Fix: write it, or change the path in sfmod.json"); return null; }
        var data = File.ReadAllBytes(file);
        if (!Repack.IsText(data)) { problems.Add($"{file} ({field}) isn't UTF-8 text. Fix: save it as UTF-8"); return null; }
        var text = Utf8.GetString(data);
        if (text.Trim('\uFEFF').Trim().Length > 0) return text;
        problems.Add($"{file} ({field}) is empty. Fix: write its text");
        return null;
    }

    /// <summary>What changes on the page: each text against the file with its name in the last upload's folder, line by
    /// line, and each picture against the one in its images folder.</summary>
    static List<string> Changes(string last, List<(string Name, string Text)> texts, List<(string Name, string File)> pictures, List<string> problems)
    {
        var lines = new List<string>();
        var found = 0;
        foreach (var (name, text) in texts)
        {
            lines.Add("");
            var file = Path.Combine(last, name);
            if (!File.Exists(file)) { lines.Add($"{name}: new (the last upload's folder has none)"); continue; }
            found++;
            if (ReadText(file, "--update", problems) is not { } old) continue;
            var diff = Diff(Lines(old), Lines(text));
            lines.Add(diff.Count == 0 ? $"{name}: no change" : $"{name}: {diff.Count} change{(diff.Count == 1 ? "" : "s")}");
            foreach (var (at, gone, added) in diff)
            {
                lines.Add($"line {at}");
                lines.AddRange(gone.Select(l => $"  Old: {l}"));
                lines.AddRange(added.Select(l => $"  New: {l}"));
            }
        }
        if (texts.Count > 0 && found == 0)
            problems.Add($"{last} (--update) has none of the texts ({string.Join(", ", texts.Select(t => t.Name))}). Fix: give the folder that holds the texts on the page now, under the same names");
        var images = Path.Combine(last, Images);
        if (pictures.Count == 0 && !Directory.Exists(images)) return lines;
        lines.Add("");
        if (!Directory.Exists(images)) { lines.Add($"pictures: not compared (the last upload's folder has no {Images} folder)"); return lines; }
        var before = lines.Count;
        foreach (var (name, file) in pictures)
        {
            var old = Path.Combine(last, name);
            if (!File.Exists(old)) lines.Add($"{name}: new");
            else if (Zip.Sha256(old) != Zip.Sha256(file)) lines.Add($"{name}: changed");
        }
        foreach (var old in Directory.GetFiles(images).Select(f => $"{Images}/{Path.GetFileName(f)}").Order(StringComparer.OrdinalIgnoreCase))
            if (PictureTypes.Contains(Path.GetExtension(old), StringComparer.OrdinalIgnoreCase) && !pictures.Any(x => Common.Same(x.Name, old))) lines.Add($"{old}: not in this kit");
        if (lines.Count == before) lines.Add("pictures: no change");
        return lines;
    }

    static string[] Lines(string text) => text.Trim('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n').Split('\n');

    /// <summary>The places where the lines differ: the line in the new text, the old lines and the new ones there.</summary>
    internal static List<(int Line, List<string> Old, List<string> New)> Diff(string[] a, string[] b)
    {
        // common[i, j]: the most lines a from i and b from j share, in order
        var common = new int[a.Length + 1, b.Length + 1];
        for (var i = a.Length - 1; i >= 0; i--)
            for (var j = b.Length - 1; j >= 0; j--)
                common[i, j] = a[i] == b[j] ? common[i + 1, j + 1] + 1 : Math.Max(common[i + 1, j], common[i, j + 1]);
        var found = new List<(int, List<string>, List<string>)>();
        for (int x = 0, y = 0; x < a.Length || y < b.Length;)
        {
            if (x < a.Length && y < b.Length && a[x] == b[y]) { x++; y++; continue; }
            var (at, gone, added) = (y + 1, new List<string>(), new List<string>());
            while ((x < a.Length || y < b.Length) && !(x < a.Length && y < b.Length && a[x] == b[y]))
                if (y >= b.Length || (x < a.Length && common[x + 1, y] >= common[x, y + 1])) gone.Add(a[x++]);
                else added.Add(b[y++]);
            found.Add((at, gone, added));
        }
        return found;
    }

    /// <summary>Files a kit after its upload: checks it against its manifest, copies it, proves the copy and deletes
    /// the kit.</summary>
    static int Archive(string kit, string to, string uploaded, TextWriter stdout)
    {
        int CannotFile(string why) { stdout.WriteLine($"RESULT: CANNOT FILE THE KIT ({why})"); return ExitCodes.BadInput; }
        int NotFiled(string why) { stdout.WriteLine($"RESULT: NOT FILED, nothing was moved ({why})"); return ExitCodes.Failed; }

        var manifestFile = Path.Combine(kit, Manifest);
        if (!File.Exists(manifestFile)) return CannotFile($"{kit} has no {Manifest}, so it isn't a kit. Fix: give the folder kit made");
        if (Taken(to) is { } taken) return CannotFile($"--to {taken}. Fix: give a new folder, such as one named for the upload's date");
        if (Common.Same(to, kit) || Common.Under(to, kit)) return CannotFile($"--to {to} is in the kit's own folder. Fix: give a folder outside it");
        var partial = to + Zip.PartialSuffix;
        if (Taken(partial) is { } old) return CannotFile($"{old}: a run that was stopped left it. Fix: delete it and run again");
        try
        {
            var lines = File.ReadAllLines(manifestFile, Utf8);
            var at = Array.FindIndex(lines, l => l.StartsWith(UploadedLine, StringComparison.Ordinal));
            if (at < 0) return CannotFile($"{manifestFile} isn't one kit wrote (it has no \"{UploadedLine.Trim()}\" line). Fix: give the folder kit made");
            if (lines[at] != UploadedLine + NotYet) return CannotFile($"{kit} was filed before ({Common.OneLine(lines[at][UploadedLine.Length..])}). Fix: leave it where it is");
            var listed = lines.Select(l => SumLine.Match(l)).Where(m => m.Success && m.Groups[2].Success)
                .Select(m => (Name: m.Groups[2].Value, Hash: m.Groups[1].Value.ToLowerInvariant())).ToList();

            var problems = new List<string>();
            foreach (var (name, hash) in listed)
                if (Repack.UnsafeName(name) is { } bad) problems.Add($"{Manifest} names \"{name}\" ({bad}), which isn't a file of the kit. Fix: make the kit again");
                else if (!File.Exists(Path.Combine(kit, name))) problems.Add($"{name} is in {Manifest} but not in the kit. Fix: put it back");
                else if (Zip.Sha256(Path.Combine(kit, name)) != hash)
                    problems.Add($"{name} changed after the kit was made. Fix: put the kit's file back, or make the same change in your project and make the kit again, so what you file is what you uploaded");
            // Explorer writes its own files into a folder of pictures
            foreach (var extra in Directory.GetFiles(kit, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(kit, f).Replace('\\', '/')).Order(StringComparer.OrdinalIgnoreCase))
                if (extra != Manifest && !listed.Any(x => Common.Same(x.Name, extra)) && !SfModProject.SkippedAssetNames.Contains(Path.GetFileName(extra), StringComparer.OrdinalIgnoreCase))
                    problems.Add($"{extra} isn't in {Manifest}. Fix: move it out of the kit");
            if (problems.Count > 0)
            {
                foreach (var x in problems) stdout.WriteLine($"PROBLEM  {Common.OneLine(x)}");
                return NotFiled($"{problems.Count} PROBLEM(S)");
            }

            try
            {
                Directory.CreateDirectory(partial);
                foreach (var (name, hash) in listed)
                {
                    var copy = Path.Combine(partial, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                    Common.CopyFile(Path.Combine(kit, name), copy);
                    if (Zip.Sha256(copy) != hash) throw new IOException($"the copy of {name} doesn't match");
                }
                lines[at] = UploadedLine + uploaded;
                File.WriteAllText(Path.Combine(partial, Manifest), string.Join("\n", lines) + "\n", Utf8);
                if (Directory.Exists(to)) Directory.Delete(to);   // empty, or Delete refuses
                Directory.Move(partial, to);
            }
            catch
            {
                Discard(partial);
                throw;
            }
            foreach (var (name, _) in listed) stdout.WriteLine($"filed    {Common.OneLine(name)}");
            stdout.WriteLine($"filed    {Manifest} (uploaded: {uploaded})");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            Log.Write($"kit --archive: {e}");
            return NotFiled($"{e.Message.TrimEnd('.')}. Fix: close any program using the kit and check you may write to {to}, then run again");
        }
        try { Directory.Delete(kit, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stdout.WriteLine($"RESULT: FILED in {to}, but the kit in {kit} couldn't be deleted ({e.Message.TrimEnd('.')}). Fix: delete that folder yourself");
            return ExitCodes.Failed;
        }
        stdout.WriteLine($"RESULT: OK, the kit is filed in {to}, and {kit} is gone. For the next update, give that folder to kit with --update");
        return ExitCodes.Ok;
    }
}
