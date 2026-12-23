// sf-mod-build voice [sfmod.json]: makes the game's voice files for the plugin's new lines from WAVs.
//   1. sf-mod-check voice-lines lists every voiced line the built plugin (dist\<plugin>) adds: voice type, file
//      number, text and the voice type's sex (needs sf-mod-check 0.21.0 or later).
//   2. Each line is matched with voice.source\<voice type>\<FILENAME>.wav (Voice Cloner's layout; its
//      Sound\Voice\<plugin>\ folders above them work too). A line with no WAV is a WARNING (it stays silent) unless
//      assets.source already has its .wem; a WAV with no line is a WARNING and isn't used.
//   3. The modder's own Audiokinetic Wwise (2021.1, like the Creation Kit) converts the WAVs to .wem, with the
//      Creation Kit's Wwise project (a copy in voice.out, or voice.wwiseProject) and its "Voice Conversion" setting.
//   4. The Creation Kit's LipGenerator and FaceFX ffxc make the .ffxanim lip file of each line, with the face set of
//      the voice type's sex (voice.faces overrides it; "none" makes no lip file).
//   5. Both go into voice.out\data\Sound\Voice\<plugin>\<voice type>\, which pack puts in "<plugin> - Main.ba2"
//      (uncompressed). Files there that no current line with a WAV has are deleted, so the WAVs must stay.
//      A line with no text gets its .wem but no lip file (LipGenerator needs the words).
//      voice.spoken (0.10.0) gives a line the words its recording says when they differ from its text ("18,000");
//      only LipGenerator gets them, so the plugin and its subtitle stay as they are.
// Lines another plugin owns (0.7.0):
//   - voice.reuse: a line of mine with no WAV (and no shipped .wem) takes the recording with the same voice type and
//     number from the first listed plugin that has one, copied as it is: the .wem, and the .ffxanim when there is one
//     (a WARNING when not). Looked for in the entry's sources, each --masters-dir folder and the game's Data: loose
//     files first, then "<plugin> - *.ba2" (read with sf-mod-check ba2 list and extract) in reverse name order. A line
//     found nowhere stays silent, with the WARNING above.
//   - voice.replace: WAVs under voice.source\Sound\Voice\<master>\<voice type>\ give a master's lines new recordings
//     at the master's own paths, made like my own lines with the master's text (from voice-lines on the master). The
//     master must be one of my plugin's masters, so my archive loads after its own.
//   - One source per path: a WAV for a line assets.source or an archives source folder already ships is refused
//     before Wwise runs, and such a line needs no WAV.
// Console copies (0.8.0, with "xbox": true): a PC .wem (Vorbis) plays silent on Xbox and PlayStation, so every voice
// .wem the PC Main gets (each line made from a WAV, each reused copy, each .wem under Sound\Voice\ in assets.source)
// is also made for the Creation Kit's XboxCreation and PS5Creation platforms (WEM Opus, format tag 0x3041), in one
// Wwise run, into voice.out\data-xbox and voice.out\data-ps (only .wem: the lip files are the same on every platform).
// A line with a WAV is made from it; a reused or shipped .wem is first decoded to a WAV by the user's own vgmstream
// (--vgmstream, else vgmstream-cli on PATH; never bundled). With "xbox" off both folders are deleted.
// A line whose WAV, text and face set haven't changed since the last run is skipped (voice.out\cache.json), so a
// rerun needs no Wwise when nothing changed. Wwise is never shipped or bundled: the voice step uses the modder's own
// install, found by --wwise, WWISEROOT, or the Audiokinetic folder on each drive.
// Exit 0 when every line with a WAV has its files, 1 when Wwise, LipGenerator or ffxc failed, 2 bad input or setup.
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SfModBuild;

internal static class Voice
{
    public const string Usage =
        "usage: sf-mod-build voice [<sfmod.json or its folder>] [--game <game folder>] [--checker <exe>] [--wwise <folder or exe>] [--vgmstream <folder or exe>] [--masters-dir <folder>]... [--verbose] [--log <file>]\n" +
        "  makes the .wem voice files and .ffxanim lip files of the plugin's new lines from the WAVs in voice.source:\n" +
        "  sf-mod-check voice-lines (0.21.0 or later) lists the lines, your own Wwise 2021.1 converts the WAVs, and the\n" +
        "  Creation Kit's LipGenerator and ffxc make the lip files; they go into voice.out\\data, which pack puts in Main.\n" +
        "  voice.reuse copies another plugin's recording (same voice type and number) for a line with no WAV;\n" +
        "  voice.replace makes new recordings for a master's lines from WAVs in voice.source\\Sound\\Voice\\<master>.\n" +
        "  voice.spoken gives LipGenerator the words a recording says when the subtitle differs (\"18,000 credits\").\n" +
        "  example, in sfmod.json: \"voice\": { \"source\": \"Voice\", \"spoken\": { \"npcfmyvoice/0001A2B3\": \"Eighteen thousand credits.\" } }\n" +
        "  --wwise: the Wwise folder (such as C:\\Audiokinetic\\Wwise2021.1.14.8108) or its WwiseConsole.exe\n" +
        "  (default: WWISEROOT, then the Audiokinetic folder on each drive); unchanged lines are skipped\n" +
        "  with \"xbox\": true it also makes the Xbox and PlayStation copies of every voice .wem (WEM Opus) in\n" +
        "  voice.out\\data-xbox and data-ps; a reused or shipped .wem with no WAV is decoded first with vgmstream:\n" +
        "  --vgmstream: its folder or vgmstream-cli.exe (default: vgmstream-cli on PATH)";

    public static readonly ArgSpec Spec = new(new[] { "--game", "--checker", "--masters-dir", "--wwise", "--vgmstream" }, Array.Empty<string>(), MaxPositionals: 1, Repeatable: new[] { "--masters-dir" });

    public static readonly TimeSpan DecodeTimeout = TimeSpan.FromMinutes(2);

    /// <summary>The Wwise platforms of the console copies, in one run: the Creation Kit's project defines both, and
    /// each gets its own subfolder (named as the platform) under --output.</summary>
    public const string ConsolePlatforms = "XboxCreation PS5Creation";

    /// <summary>The fmt format tag of WEM Opus, what the consoles play (a PC voice .wem is Vorbis, 0xFFFF).</summary>
    public const ushort OpusTag = 0x3041;

    public const string VgmstreamHowTo =
        "Download vgmstream's Windows command-line build (the zip that holds vgmstream-cli.exe) from https://github.com/vgmstream/vgmstream/releases, " +
        "unzip it to a folder of its own, and give that folder with --vgmstream <folder> (or put it on PATH)";

    public static readonly TimeSpan ListTimeout = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan WwiseTimeout = TimeSpan.FromMinutes(60);
    public static readonly TimeSpan LipTimeout = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan FfxcTimeout = TimeSpan.FromMinutes(30);

    public const string WwiseHowTo =
        "Install Audiokinetic Wwise 2021.1 (the version the Creation Kit's project is made for, such as 2021.1.14.8108) with the Audiokinetic Launcher " +
        "from https://www.audiokinetic.com (a free account; Authoring and the Windows platform), or give its folder with --wwise <folder>. " +
        "Wwise's license is Audiokinetic's: register your mod as a non-commercial project there.";

    /// <summary>One row of the voice-lines list.</summary>
    public sealed record Line(string VoiceType, string File, string Text, string Sex)
    {
        public string Key => VoiceType + "\\" + File;
    }

    /// <summary>The key of a replaced master's line in voice.spoken (my own lines use Line.Key as it is).</summary>
    public static string SpokenKey(string master, string line) => master + "\\" + line;

    static readonly Regex VoiceTypeName = new("^[a-z0-9_]+$");
    static readonly Regex FileNumber = new("^[0-9A-F]{8}$");

    /// <summary>Why deleting the voice step's old files under voice.out would be unsafe, or null (the dist and stage
    /// checks: a drive root, outside the mod's folder, a link or junction on the way, holding the mod's other folders,
    /// or in the game's folder). Each folder the step empties or deletes in is checked: voice.out\data (its old files
    /// are deleted one by one, so data must not be a link either), work, reuse-cache and the Wwise copy.</summary>
    public static string? UnsafeOut(SfModProject project, SfModProject.VoiceSection voice, IEnumerable<string> gameFolders) =>
        UnsafeOut(project, voice, gameFolders, out _);

    /// <summary>As above, with the fix that fits the cause (a different voice.out, removing a link inside it, or
    /// making it readable).</summary>
    public static string? UnsafeOut(SfModProject project, SfModProject.VoiceSection voice, IEnumerable<string> gameFolders, out string fix)
    {
        fix = "";
        var keep = new List<string> { project.Folder, project.Dist, project.Stage, project.CreationsOut };
        keep.AddRange(project.BuilderFolders);
        keep.AddRange(project.AllScriptSources);
        if (voice.Source != null) keep.Add(voice.Source);
        // the user's own Wwise project: emptying work or the Wwise copy must never delete it
        if (voice.WwiseProject != null && Path.GetDirectoryName(Path.GetFullPath(voice.WwiseProject)) is { } wwiseFolder) keep.Add(wwiseFolder);
        var games = gameFolders.ToList();
        foreach (var folder in new[] { voice.Out, voice.Data, voice.DataXbox, voice.DataPs, Path.Combine(voice.Out, "work"), Path.Combine(voice.Out, "reuse-cache"), Path.Combine(voice.Out, "wwise", "Starfield") })
            if (Common.UnsafeToEmpty("voice.out", folder, project.Folder, keep, games) is { } why)
            {
                fix = Common.EmptyFix(why, "voice.out", project.File, ".build/voice");
                return why;
            }
        // work: the console step empties work\console without emptying work first (when no PC line is made), so a
        // link on work would lead that delete out of the mod's folder
        var workFolder = Path.Combine(voice.Out, "work");
        try
        {
            if (new DirectoryInfo(workFolder).LinkTarget is { } workTarget)
            {
                fix = $"remove the link or junction {workFolder} (removing a link leaves what it points to alone; the voice step makes the folder again), or in {project.File} set voice.out to a new folder of its own inside the mod's folder";
                return $"the voice.out work folder {workFolder} is a link or junction to {workTarget}, and the voice step deletes and writes files there";
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            fix = $"make sure this account can read {workFolder} and that no other program has it open, then run the step again";
            return $"the voice.out folder {workFolder} couldn't be checked ({e.Message})";
        }
        // data, data-xbox and data-ps: the old-file sweeps walk all of each (and data-xbox and data-ps are deleted
        // whole with "xbox" off)
        foreach (var folder in new[] { voice.Data, voice.DataXbox, voice.DataPs })
            try
            {
                var data = new DirectoryInfo(folder);
                if (data.LinkTarget is { } target)
                {
                    fix = $"remove the link or junction {folder} (removing a link leaves what it points to alone; the voice step makes the folder again), or in {project.File} set voice.out to a new folder of its own inside the mod's folder";
                    return $"the voice.out data folder {folder} is a link or junction to {target}, and the voice step deletes its old files there";
                }
                // a link anywhere inside it (data\Sound, a file) would lead the deletes and the new files outside the
                // mod, so nothing under it may be a link either (as pack checks); each entry is checked before the
                // walk goes into it, so the walk never goes through a link; a folder that can't be read is reported
                // (IgnoreInaccessible off) instead of skipped
                var pending = new Stack<DirectoryInfo>();
                if (data.Exists) pending.Push(data);
                while (pending.TryPop(out var dir))
                    foreach (var e in dir.EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }))
                    {
                        if (e.LinkTarget is { } inner)
                        {
                            fix = $"remove the link or junction {e.FullName} (removing a link leaves what it points to alone), or in {project.File} set voice.out to a new folder of its own inside the mod's folder";
                            return $"{e.FullName} in the voice.out folder {folder} is a link or junction to {inner}, and the voice step deletes and writes files there";
                        }
                        if (e is DirectoryInfo sub) pending.Push(sub);
                    }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                fix = $"make sure this account can read every folder under {folder} and that no other program has it open, then run the step again";
                return $"the voice.out folder {folder} couldn't be checked ({e.Message})";
            }
        // the files the step rewrites in place: a file link there would make it write over the file it points to
        foreach (var file in new[] { UnfinishedMark(voice), Path.Combine(voice.Out, "cache.json"), Path.Combine(voice.Out, ConsoleMadeFile), Path.Combine(voice.Out, "wwise", "copied-from.txt") })
            try
            {
                if (new FileInfo(file).LinkTarget is { } target)
                {
                    fix = $"remove the link {file} (removing a link leaves what it points to alone); the voice step makes the file again";
                    return $"{file} in the voice.out folder is a link to {target}, and the voice step writes that file";
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                fix = $"make sure this account can read {file} and that no other program has it open, then run the step again";
                return $"{file} in the voice.out folder couldn't be checked ({e.Message})";
            }
        return null;
    }

    public static int Run(ParsedArgs p, IHostEnv env, TextWriter stdout)
    {
        var project = Common.LoadProject(p, stdout, "CANNOT MAKE VOICE");
        if (project == null) return ExitCodes.BadInput;
        var voice = project.Voice;
        if (voice == null)
        {
            stdout.WriteLine("RESULT: OK, nothing to do (the project has no voice section)");
            return ExitCodes.Ok;
        }
        // the lines come out of the plugin in dist
        if (Common.Unfinished(project, "voice") is { } unfinished)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({unfinished}).");
            return ExitCodes.BadInput;
        }
        var plugin = Path.Combine(project.Dist, project.Plugin);
        if (!File.Exists(plugin))
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE (there is no plugin at {plugin}. Fix: run sf-mod-build plugin first, or sf-mod-build build).");
            return ExitCodes.BadInput;
        }
        var masters = Check.MastersDirs(p, stdout, "CANNOT MAKE VOICE");
        if (masters == null) return ExitCodes.BadInput;
        var game = Common.FindGame(p.Get("--game"), env, out var gameError);
        if (game == null)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({gameError})");
            return ExitCodes.BadInput;
        }
        // the voice step deletes its own old files under voice.out (data, work, reuse-cache and the Wwise copy), so
        // voice.out gets the same checks as dist and stage: no link on the way, not the game's folder
        if (UnsafeOut(project, voice, Common.GameFolders(game.Folder, env), out var unsafeFix) is { } unsafeWhy)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({unsafeWhy}). Fix: {unsafeFix}.");
            return ExitCodes.BadInput;
        }
        var checker = FindChecker(p, project, env, stdout);
        if (checker == null) return ExitCodes.BadInput;

        // the mark comes before the first change to disk (the list of lines), and only a run that ends OK deletes it, so
        // every failing exit from here on leaves it, and so does a killed run
        var earlierMark = File.Exists(UnfinishedMark(voice));
        if (!MarkUnfinished(voice, stdout)) return ExitCodes.BadInput;

        // 1. the list of lines
        var data = Path.Combine(game.Folder, "Data");
        var lines = ListLines(project, env, stdout, checker, plugin, project.Plugin, Path.Combine(voice.Out, "lines.tsv"), data, masters);
        if (lines == null) return ExitCodes.BadInput;
        string Rel(string owner, Line l, string ext) => Path.Combine("Sound", "Voice", owner, l.VoiceType, l.File + ext);

        // what assets.source and the archives source folders already ship: such a line needs no WAV, and one with a
        // WAV (or a replace WAV) would put its path in two places
        var shipped = Shipped(project, stdout);
        if (shipped == null) return ExitCodes.BadInput;

        // 2. the WAVs of my own lines
        var wavRoot = voice.Source != null ? WavRoot(voice.Source, project.Plugin) : null;
        var wavs = wavRoot != null ? IndexWavs(wavRoot) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var own = new List<Item>();
        var unfilled = new List<Line>();
        var clashes = new List<string>();
        int inAssets = 0, inArchives = 0;
        foreach (var l in lines)
        {
            var hasWav = wavs.TryGetValue(l.Key, out var wav);
            if (shipped.TryGetValue(Rel(project.Plugin, l, ".wem"), out var by))
            {
                if (hasWav) clashes.Add($"{wav} would make {Rel(project.Plugin, l, ".wem")}, which {by.Field} already ships ({by.File})");
                else if (by.Field == "assets.source") inAssets++;
                else inArchives++;
            }
            else if (hasWav) own.Add(new Item(project.Plugin, l, wav!));
            else unfilled.Add(l);
        }
        var listed = new HashSet<string>(lines.Select(l => l.Key), StringComparer.OrdinalIgnoreCase);
        var orphans = wavs.Keys.Where(k => !listed.Contains(k)).Order(StringComparer.OrdinalIgnoreCase).ToList();
        if (orphans.Count > 0)
            stdout.WriteLine($"WARNING  {orphans.Count} WAV(s) in {wavRoot} match no line of the plugin and aren't used: {Few(orphans)}. Fix: check the voice type folder and the file number, or delete them.");
        var groups = new List<Group> { new(project.Plugin, wavRoot, own) };

        // 3. new recordings for a master's lines (voice.replace), from voice.source\Sound\Voice\<master>
        if (voice.Replace.Count > 0)
        {
            var mine = ReadMasters(plugin, out var why);
            if (mine == null)
            {
                stdout.WriteLine($"RESULT: CANNOT MAKE VOICE (the masters of {plugin} can't be read: {why}. Fix: build the plugin again with sf-mod-build plugin).");
                return ExitCodes.BadInput;
            }
            foreach (var m in voice.Replace)
            {
                if (!mine.Contains(m, StringComparer.OrdinalIgnoreCase))
                {
                    stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({m} is in voice.replace, but it isn't a master of {project.Plugin}, so its archive could load after this mod's and the new recordings would never play. Fix: make {m} a master of the plugin in your builder, or remove it from voice.replace).");
                    return ExitCodes.BadInput;
                }
                var root = ReplaceRoot(voice.Source!, m);
                var mwavs = root != null ? IndexWavs(root) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (mwavs.Count == 0)
                {
                    stdout.WriteLine($"WARNING  voice.replace lists {m}, but there are no WAVs in {Path.Combine(voice.Source!, "Sound", "Voice", m)}, so none of its lines get a new recording. Fix: put them there as <voice type>\\<FILENAME>.wav, or remove {m} from voice.replace.");
                    continue;
                }
                var masterFile = FindPlugin(m, masters, data);
                if (masterFile == null)
                {
                    stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({m} is in voice.replace, but it isn't in a --masters-dir folder or in the game's Data folder {data}, so its lines can't be listed. Fix: give the folder that holds it with --masters-dir).");
                    return ExitCodes.BadInput;
                }
                var mlines = ListLines(project, env, stdout, checker, masterFile, m, Path.Combine(voice.Out, $"lines-{m}.tsv"), data, masters);
                if (mlines == null) return ExitCodes.BadInput;
                var items = new List<Item>();
                foreach (var l in mlines)
                    if (mwavs.TryGetValue(l.Key, out var w))
                    {
                        if (shipped.TryGetValue(Rel(m, l, ".wem"), out var by))
                            clashes.Add($"{w} would make {Rel(m, l, ".wem")}, which {by.Field} already ships ({by.File})");
                        else items.Add(new Item(m, l, w));
                    }
                var mlisted = new HashSet<string>(mlines.Select(l => l.Key), StringComparer.OrdinalIgnoreCase);
                var morphans = mwavs.Keys.Where(k => !mlisted.Contains(k)).Order(StringComparer.OrdinalIgnoreCase).ToList();
                if (morphans.Count > 0)
                    stdout.WriteLine($"WARNING  {morphans.Count} WAV(s) in {root} match no line of {m} and aren't used: {Few(morphans)}. Fix: check the voice type folder and the file number (the list is {Path.Combine(voice.Out, $"lines-{m}.tsv")}), or delete them.");
                groups.Add(new Group(m, root, items));
            }
        }
        if (voice.Source != null)
            foreach (var stray in OtherPluginFolders(voice.Source, project.Plugin, voice.Replace))
                stdout.WriteLine($"WARNING  {stray} holds WAVs for a plugin that is neither {project.Plugin} nor in voice.replace, so they aren't used. Fix: add the plugin to voice.replace (it must be a master), or move the folder out of voice.source.");
        // one source per path, said before Wwise runs (pack checks it again)
        if (clashes.Count > 0)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({clashes.Count} line(s) would have two sound files: {string.Join("; ", clashes.Take(3))}{(clashes.Count > 3 ? $"; and {clashes.Count - 3} more" : "")}. Fix: keep one source for each line: delete the WAV, or remove the shipped file).");
            return ExitCodes.BadInput;
        }

        var cachePath = Path.Combine(voice.Out, "cache.json");
        var cache = ReadCache(cachePath);

        // 4. lines with no WAV and nothing shipped take the recording of the same voice type and number from a
        // voice.reuse plugin, copied as it is
        var reused = new List<Reused>();
        var reuseRan = false;
        if (voice.Reuse.Count > 0 && unfilled.Count > 0)
        {
            reuseRan = true;
            if (!Forget(cachePath, cache, unfilled.Select(l => l.Key), stdout)) return ExitCodes.BadInput;
            var found = Reuse(project, voice, env, stdout, checker, data, masters, unfilled, (l, ext) => Path.Combine(voice.Data, Rel(project.Plugin, l, ext)));
            if (found == null) return ExitCodes.BadInput;
            reused = found;
            var got = new HashSet<string>(reused.Select(x => x.Line.Key), StringComparer.OrdinalIgnoreCase);
            unfilled = unfilled.Where(l => !got.Contains(l.Key)).ToList();
            var noLip = reused.Where(x => x.Ffxanim == null).Select(x => x.Line.Key).ToList();
            if (noLip.Count > 0)
                stdout.WriteLine($"WARNING  {noLip.Count} reused line(s) have no lip file where their recording was found, so they play but the lips don't move: {Few(noLip)}.");
        }
        if (unfilled.Count > 0)
        {
            var noWav = unfilled.Select(l => l.Key).ToList();
            stdout.WriteLine($"WARNING  {noWav.Count} line(s) have no WAV{(wavRoot != null ? $" in {wavRoot}" : "")}{(voice.Reuse.Count > 0 ? " and no recording to reuse" : "")}, so they stay silent: {Few(noWav)}. Fix: make each one as <voice type>\\<FILENAME>.wav (the voice-lines list is {Path.Combine(voice.Out, "lines.tsv")}){(voice.Reuse.Count > 0 ? ", or check that a voice.reuse plugin has a recording with the same voice type and number" : "")}.");
        }

        // voice.spoken: from here on such a line's text is what its recording says; it feeds only the lip file and the
        // cache key
        var fromSpoken = new List<Line>();
        var unusedSpoken = new HashSet<string>(voice.Spoken.Keys, StringComparer.OrdinalIgnoreCase);
        foreach (var g in groups)
            for (var i = 0; i < g.Items.Count; i++)
            {
                var line = g.Items[i].Line;
                var spokenKey = g.Owner == project.Plugin ? line.Key : SpokenKey(g.Owner, line.Key);
                if (!voice.Spoken.TryGetValue(spokenKey, out var words)) continue;
                unusedSpoken.Remove(spokenKey);
                Log.Write($"voice: {spokenKey}: lip text \"{words}\" (voice.spoken) instead of \"{line.Text}\"");
                g.Items[i] = g.Items[i] with { Line = line with { Text = words } };
                fromSpoken.Add(g.Items[i].Line);
            }
        // a master's lines have a list of their own, which isn't made when the master has no WAVs
        var lists = unusedSpoken.Select(k => voice.Replace.FirstOrDefault(r => k.StartsWith(SpokenKey(r, ""), StringComparison.OrdinalIgnoreCase)) is { } master ? $"lines-{master}.tsv" : "lines.tsv")
            .Distinct().Order(StringComparer.Ordinal).Select(f => Path.Combine(voice.Out, f)).Where(File.Exists).ToList();
        if (unusedSpoken.Count > 0)
            stdout.WriteLine($"WARNING  {unusedSpoken.Count} voice.spoken entr{(unusedSpoken.Count == 1 ? "y matches" : "ies match")} no line with a WAV and {(unusedSpoken.Count == 1 ? "isn't" : "aren't")} used: {Few(unusedSpoken.Order(StringComparer.OrdinalIgnoreCase).Select(k => k.Replace('\\', '/')).ToList())}. Fix: check the voice type and the FILENAME{(lists.Count == 0 ? "" : $" (the voice-lines {(lists.Count == 1 ? "list is" : "lists are")} {string.Join(" and ", lists)})")}, or remove the entry from voice.spoken.");

        // 5. the face set of each voice type that has a line with text (LipGenerator needs the line's words, so a
        // line with no text, such as a sigh or a laugh, gets its .wem but no lip file)
        var work = groups.SelectMany(g => g.Items).ToList();
        var faces = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var spoken = work.Where(w => w.Line.Text.Length > 0).ToList();
        foreach (var vt in spoken.Select(w => w.Line.VoiceType).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var sex = spoken.First(w => w.Line.VoiceType == vt).Line.Sex.ToLowerInvariant();
            var face = voice.Faces.TryGetValue(vt, out var given) ? given : sex is "female" or "male" ? sex : null;
            if (face == null)
            {
                stdout.WriteLine($"WARNING  the voice type {vt} has no known sex, so its lines get no lip file. Fix: set \"faces\": {{ \"{vt}\": \"female\" }} (or \"male\", or \"none\" for a voice with no lips) in voice.");
                face = "none";
            }
            faces[vt] = face;
        }
        string FaceOf(Line l) => l.Text.Length == 0 ? "none" : faces[l.VoiceType];
        var noText = work.Where(w => w.Line.Text.Length == 0 && !(voice.Faces.TryGetValue(w.Line.VoiceType, out var f) && f == "none")).Select(w => w.Owner == project.Plugin ? w.Line.Key : SpokenKey(w.Owner, w.Line.Key)).ToList();
        if (noText.Count > 0)
            stdout.WriteLine($"WARNING  {noText.Count} line(s) have no text, so they get a .wem but no lip file: {Few(noText)}. Fix: give the line its words in the plugin, or in voice.spoken, if the face should move.");
        var replacedNoLip = work.Where(w => w.Owner != project.Plugin && FaceOf(w.Line) == "none").Select(w => w.Owner + "\\" + w.Line.Key).ToList();
        if (replacedNoLip.Count > 0)
            stdout.WriteLine($"WARNING  {replacedNoLip.Count} replaced line(s) get no lip file of their own (no text, or the face set \"none\"), so the master's lip file plays with the new recording and the lips won't match: {Few(replacedNoLip)}.");

        // 6. which lines need making (the cache key is the line's whole target, so a master's line and my own line
        // with the same number never share an entry; my own lines keep their 0.6.0 keys)
        var wwiseChoice = new WwiseChoice(p.Get("--wwise"));
        var newCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var todo = new Dictionary<Group, List<(Line Line, string Wav, string Face)>>();
        var todoKeys = new List<string>();
        foreach (var g in groups)
        {
            todo[g] = new List<(Line, string, string)>();
            foreach (var w in g.Items)
            {
                var face = FaceOf(w.Line);
                string hash;
                try { hash = Hash(w.Wav, w.Line.Text, face, voice.Conversion); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({w.Wav} can't be read: {e.Message}. Fix: close any program using it and run again).");
                    return ExitCodes.BadInput;
                }
                var key = g.Owner == project.Plugin ? w.Line.Key : g.Owner.ToLowerInvariant() + "\\" + w.Line.Key;
                newCache[key] = hash;
                var made = File.Exists(Path.Combine(voice.Data, Rel(g.Owner, w.Line, ".wem"))) && (face == "none" || File.Exists(Path.Combine(voice.Data, Rel(g.Owner, w.Line, ".ffxanim"))));
                if (!(made && cache.TryGetValue(key, out var old) && old == hash))
                {
                    todo[g].Add((w.Line, w.Wav, face));
                    todoKeys.Add(key);
                }
            }
        }
        var ownTodo = todo[groups[0]].Count;
        var shippedNote = (inAssets > 0 ? $", {inAssets} already in assets.source" : "") + (inArchives > 0 ? $", {inArchives} already in an archives source" : "");
        stdout.WriteLine($"lines    {lines.Count} voiced line(s): {own.Count} with a WAV ({ownTodo} to make, {own.Count - ownTodo} unchanged){(voice.Reuse.Count > 0 ? $", {reused.Count} reused" : "")}{shippedNote}, {unfilled.Count} without");
        if (fromSpoken.Count(l => FaceOf(l) != "none") is > 0 and var lipSpoken)
            stdout.WriteLine($"spoken   {lipSpoken} line(s) get their lip file from voice.spoken, not the subtitle");
        foreach (var g in groups.Skip(1))
            stdout.WriteLine($"replace  {g.Owner}: {g.Items.Count} line(s) with a new recording ({todo[g].Count} to make, {g.Items.Count - todo[g].Count} unchanged)");

        var toMake = todo.Values.Sum(t => t.Count);
        if (toMake > 0)
        {
            var tools = Path.Combine(game.Folder, "Tools");
            if (WwiseReady(voice, env, stdout, wwiseChoice, tools) is not { } wwise)
            {
                // the one exception: a missing program is a run refused before it starts, and no voice file has changed
                // (when the mark can't be deleted it stays, and pack refuses)
                if (wwiseChoice.Missing && !earlierMark && !reuseRan) DeleteMark(voice, TextWriter.Null);
                return ExitCodes.BadInput;
            }
            var workDir = Path.Combine(voice.Out, "work");
            if (Common.Empty(workDir) is { } why)
            {
                stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({why}).");
                return ExitCodes.BadInput;
            }
            if (!Forget(cachePath, cache, todoKeys, stdout)) return ExitCodes.BadInput;
            // one Wwise run and one lip pass per plugin folder: my own lines as in 0.6.0, each replaced master in
            // work\replace\<master>, so lines with the same voice type and number never meet
            foreach (var g in groups.Where(g => todo[g].Count > 0))
            {
                var dir = g.Owner == project.Plugin ? workDir : Path.Combine(workDir, "replace", g.Owner);
                Directory.CreateDirectory(dir);
                string GroupRel(Line l, string ext) => Rel(g.Owner, l, ext);
                var code = Convert(voice, env, stdout, wwise, g.WavRoot!, todo[g], dir, GroupRel);
                if (code != ExitCodes.Ok) return code;
                code = Lips(voice, env, stdout, tools, todo[g], dir, GroupRel);
                if (code != ExitCodes.Ok) return code;
                foreach (var (l, wav, _) in todo[g])
                    if (g.Owner != project.Plugin) Log.Write($"voice: replaced {Rel(g.Owner, l, ".wem")} with a new recording from {wav}");
            }
        }

        // 7. files no current line has are left from an earlier build: deleted
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in work)
        {
            keep.Add(Path.Combine(voice.Data, Rel(w.Owner, w.Line, ".wem")));
            if (FaceOf(w.Line) != "none") keep.Add(Path.Combine(voice.Data, Rel(w.Owner, w.Line, ".ffxanim")));
        }
        foreach (var x in reused)
        {
            keep.Add(Path.GetFullPath(x.Wem));
            if (x.Ffxanim != null) keep.Add(Path.GetFullPath(x.Ffxanim));
        }
        var removed = 0;
        try
        {
            if (Directory.Exists(voice.Data))
            {
                foreach (var f in Directory.GetFiles(voice.Data, "*", SearchOption.AllDirectories))
                    if (!keep.Contains(Path.GetFullPath(f)))
                    {
                        File.Delete(f);
                        removed++;
                        Log.Write($"voice: deleted {f} (no current line has it)");
                    }
            }
            // with "xbox", the console entries of the last run stay until the console step writes its own, so a
            // console step that fails doesn't make the next run convert every console file again
            var written = new Dictionary<string, string>(newCache, StringComparer.OrdinalIgnoreCase);
            if (project.Xbox)
                foreach (var (k, v) in cache)
                    if (k.StartsWith("console\\", StringComparison.OrdinalIgnoreCase)) written.TryAdd(k, v);
            WriteCache(cachePath, written);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({voice.Data} can't be tidied: {e.Message}. Fix: close any program using files there and run again).");
            return ExitCodes.BadInput;
        }
        // 8. the console copies (with "xbox" on): every voice .wem the PC Main gets, made again for Xbox and
        // PlayStation; with "xbox" off the console folders go, so a stale console set never ships
        var consoleNote = "";
        if (project.Xbox)
        {
            var files = new List<ConsoleFile>();
            foreach (var w in work) files.Add(new ConsoleFile(Rel(w.Owner, w.Line, ".wem"), w.Wav, Decode: false, Path.Combine(voice.Data, Rel(w.Owner, w.Line, ".wem"))));
            foreach (var x in reused) files.Add(new ConsoleFile(Rel(project.Plugin, x.Line, ".wem"), x.Wem, Decode: true, x.Wem));
            foreach (var f in project.Assets?.General ?? Array.Empty<SfModProject.AssetFile>())
                if (IsVoiceWem(f.Relative)) files.Add(new ConsoleFile(f.Relative, f.Full, Decode: true, f.Full));
            var code = ConsoleCopies(voice, env, stdout, p, wwiseChoice, tools: Path.Combine(game.Folder, "Tools"), files, cache, newCache, cachePath);
            if (code != ExitCodes.Ok) return code;
            consoleNote = $"; {files.Count} console cop{(files.Count == 1 ? "y" : "ies")} each in {voice.DataXbox} and {voice.DataPs}";
        }
        else
            foreach (var folder in new[] { voice.DataXbox, voice.DataPs })
                try
                {
                    if (!Directory.Exists(folder)) continue;
                    Directory.Delete(folder, recursive: true);
                    Log.Write($"voice: deleted {folder} (\"xbox\" is off)");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({folder} holds console copies from an earlier build and can't be deleted: {e.Message}. Fix: close any program using files there and run again).");
                    return ExitCodes.BadInput;
                }
        if (!DeleteMark(voice, stdout)) return ExitCodes.BadInput;
        var lipCount = work.Count(w => FaceOf(w.Line) != "none") + reused.Count(x => x.Ffxanim != null);
        stdout.WriteLine($"RESULT: OK, {work.Count + reused.Count} voice line(s) in {voice.Data} ({toMake} made, {work.Count - toMake} unchanged{(reused.Count > 0 ? $", {reused.Count} reused" : "")}; {lipCount} with a lip file{(removed > 0 ? $"; {removed} old file(s) deleted" : "")}){consoleNote}");
        return ExitCodes.Ok;
    }

    /// <summary>One file that gets console copies: its path in the archive (Sound\Voice\...), what it is made from (a
    /// WAV, or a PC .wem that vgmstream decodes first) and the PC .wem the PC Main gets for it.</summary>
    sealed record ConsoleFile(string Rel, string Source, bool Decode, string Pc);

    /// <summary>voice.out\console-made.json: for each console voice file (Sound\Voice\... with backslashes), the
    /// SHA-256 of the PC .wem its console copies were made or checked for, written when the console step succeeds.
    /// pack compares it with the PC .wem it packs, so console copies made for an older PC .wem never ship.</summary>
    public const string ConsoleMadeFile = "console-made.json";

    /// <summary>The SHA-256 (hex) of a file.</summary>
    public static string FileHash(string path)
    {
        using var s = File.OpenRead(path);
        return System.Convert.ToHexString(SHA256.HashData(s));
    }

    /// <summary>The console-made record of the last console step that succeeded (empty when there is none or it
    /// can't be read).</summary>
    public static Dictionary<string, string> ReadConsoleMade(SfModProject.VoiceSection voice) => ReadCache(Path.Combine(voice.Out, ConsoleMadeFile));

    /// <summary>True when a path in an archive (either separator) is a .wem under Sound\Voice\.</summary>
    public static bool IsVoiceWem(string relative)
    {
        var r = relative.Replace('\\', '/');
        return r.StartsWith("sound/voice/", StringComparison.OrdinalIgnoreCase) && r.EndsWith(".wem", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The fmt chunk's format tag of a RIFF .wem (0x3041 WEM Opus, 0xFFFF Vorbis), or null when the file
    /// isn't a RIFF WAVE file or has no fmt chunk in its first 64 KB.</summary>
    public static ushort? WemFormat(string path)
    {
        try
        {
            using var s = File.OpenRead(path);
            var head = new byte[Math.Min(s.Length, 65536)];
            s.ReadExactly(head);
            if (head.Length < 12 || Encoding.ASCII.GetString(head, 0, 4) != "RIFF" || Encoding.ASCII.GetString(head, 8, 4) != "WAVE") return null;
            var pos = 12;
            while (pos + 8 <= head.Length)
            {
                var id = Encoding.ASCII.GetString(head, pos, 4);
                var size = BitConverter.ToUInt32(head, pos + 4);
                if (id == "fmt ") return pos + 10 <= head.Length ? BitConverter.ToUInt16(head, pos + 8) : null;
                var next = pos + 8L + size + (size & 1);
                if (next > head.Length) return null;
                pos = (int)next;
            }
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"voice: {path} can't be read for its format ({e.Message})");
            return null;
        }
    }

    /// <summary>vgmstream-cli: --vgmstream (its folder or the exe), else vgmstream-cli on PATH. Null (with the error)
    /// when there is none.</summary>
    public static string? FindVgmstream(string? option, IHostEnv env, out string? error)
    {
        error = null;
        var exeName = env.IsWindows ? "vgmstream-cli.exe" : "vgmstream-cli";
        if (option != null)
        {
            string full;
            try { full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(option.Trim().Trim('"'))); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            {
                error = $"--vgmstream \"{option}\" isn't a usable path ({e.Message}). Give the folder that holds {exeName}";
                return null;
            }
            if (File.Exists(full) && Path.GetFileName(full).StartsWith("vgmstream", StringComparison.OrdinalIgnoreCase)) return full;
            if (File.Exists(Path.Combine(full, exeName))) return Path.Combine(full, exeName);
            error = $"--vgmstream {full}: there is no {exeName} there. Give the folder that holds {exeName}, or the file itself";
            return null;
        }
        if (PathSearch.Find(env, "vgmstream-cli") is { } found) return found;
        error = $"vgmstream wasn't found (it decodes a PC .wem that has no WAV, so Wwise can make its console copy). {VgmstreamHowTo}";
        return null;
    }

    /// <summary>Makes the Xbox and PlayStation copies (one Wwise run for both platforms) of the files that changed
    /// since the last run, checks each is WEM Opus, puts them in voice.out\data-xbox and data-ps, deletes the old
    /// files there, and writes the cache with the console entries added.</summary>
    static int ConsoleCopies(SfModProject.VoiceSection voice, IHostEnv env, TextWriter stdout, ParsedArgs p, WwiseChoice wwiseChoice, string tools, List<ConsoleFile> files,
        Dictionary<string, string> cache, Dictionary<string, string> newCache, string cachePath)
    {
        static string Under(string folder, string rel) => Path.Combine(folder, rel.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar));
        var todo = new List<ConsoleFile>();
        var todoKeys = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files)
        {
            if (!seen.Add(f.Rel.Replace('/', '\\'))) continue;
            var key = "console\\" + f.Rel.Replace('/', '\\')["Sound\\Voice\\".Length..];
            string hash;
            try
            {
                using var s = File.OpenRead(f.Source);
                var all = SHA256.HashData(s).Concat(Encoding.UTF8.GetBytes($"\n{voice.Conversion}\n{ConsolePlatforms}")).ToArray();
                hash = System.Convert.ToHexString(SHA256.HashData(all));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({f.Source} can't be read: {e.Message}. Fix: close any program using it and run again).");
                return ExitCodes.BadInput;
            }
            newCache[key] = hash;
            var made = File.Exists(Under(voice.DataXbox, f.Rel)) && File.Exists(Under(voice.DataPs, f.Rel));
            if (!(made && cache.TryGetValue(key, out var old) && old == hash)) { todo.Add(f); todoKeys.Add(key); }
        }
        stdout.WriteLine($"console  {seen.Count} voice file(s) for Xbox and PlayStation: {todo.Count} to make, {seen.Count - todo.Count} unchanged");

        if (todo.Count > 0)
        {
            var workDir = Path.Combine(voice.Out, "work", "console");
            if (Common.Empty(workDir) is { } why)
            {
                stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({why}).");
                return ExitCodes.BadInput;
            }
            var wavDir = Path.Combine(workDir, "wav");
            var output = Path.Combine(workDir, "wem");
            // the WAV of each: copied, or decoded from the PC .wem by the user's own vgmstream
            string? vgmstream = null;
            var decode = todo.Count(t => t.Decode);
            if (decode > 0)
            {
                vgmstream = FindVgmstream(p.Get("--vgmstream"), env, out var error);
                if (vgmstream == null)
                {
                    stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({error}; {decode} voice file(s) have no WAV: {Few(todo.Where(t => t.Decode).Select(t => t.Rel).ToList())}).");
                    return ExitCodes.BadInput;
                }
                stdout.WriteLine($"decode   {decode} PC .wem file(s) to WAV with {vgmstream}");
            }
            foreach (var t in todo)
            {
                var wav = Under(wavDir, Path.ChangeExtension(t.Rel, ".wav"));
                Directory.CreateDirectory(Path.GetDirectoryName(wav)!);
                if (!t.Decode)
                {
                    Common.CopyFile(t.Source, wav, overwrite: true);
                    continue;
                }
                var args = $"-o {Common.Quote(wav)} {Common.Quote(t.Source)}";
                Log.Write($"vgmstream: in {workDir}: \"{vgmstream}\" {args}");
                var r = env.Exec(vgmstream!, args, workDir, DecodeTimeout);
                Log.Write($"vgmstream exit code {r.ExitCode}{(r.Why != null ? $" ({r.Why})" : "")}; output:\n{r.Output.TrimEnd()}");
                if (r.Why != null)
                {
                    stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({vgmstream} couldn't be run: {r.Why}).");
                    return ExitCodes.BadInput;
                }
                if (r.ExitCode != 0 || !File.Exists(wav))
                {
                    Common.ShowLastLines(stdout, r.Output, 10);
                    stdout.WriteLine($"RESULT: FAILED, vgmstream couldn't decode {t.Source} (exit code {r.ExitCode}; see its message above). Fix: check that the file is a PC voice .wem that plays, or give the line a WAV.");
                    return ExitCodes.Failed;
                }
            }

            var tool = WwiseReady(voice, env, stdout, wwiseChoice, tools);
            if (tool == null) return ExitCodes.BadInput;
            var (wwise, wproj) = tool.Value;
            // Data-style paths in Root and Destination, so one run covers my own lines and every replaced master's
            var sources = Path.Combine(workDir, "convert.wsources");
            var xml = new StringBuilder();
            xml.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n");
            xml.Append($"<ExternalSourcesList SchemaVersion=\"1\" Root=\"{Xml(Path.GetFullPath(wavDir))}\">\r\n");
            foreach (var t in todo)
            {
                var rel = t.Rel.Replace('/', '\\');
                xml.Append($"  <Source Path=\"{Xml(Path.ChangeExtension(rel, ".wav"))}\" Conversion=\"{Xml(voice.Conversion)}\" Destination=\"{Xml(rel)}\"/>\r\n");
            }
            xml.Append("</ExternalSourcesList>\r\n");
            File.WriteAllText(sources, xml.ToString(), new UTF8Encoding(false));
            var wargs = $"convert-external-source {Common.Quote(wproj)} --platform {ConsolePlatforms} --source-file {Common.Quote(sources)} --output {Common.Quote(output)}";
            stdout.WriteLine($"wwise    converting {todo.Count} WAV(s) for XboxCreation and PS5Creation with {wwise}");
            Log.Write($"wwise: in {workDir}: \"{wwise}\" {wargs}");
            var wr = env.Exec(wwise, wargs, workDir, WwiseTimeout);
            Log.Write($"wwise exit code {wr.ExitCode}{(wr.Why != null ? $" ({wr.Why})" : "")}; output:\n{wr.Output.TrimEnd()}");
            if (wr.Why != null)
            {
                stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({wwise} couldn't be run: {wr.Why}).");
                return ExitCodes.BadInput;
            }
            // every file for both platforms, each WEM Opus, before any is copied
            var platforms = ConsolePlatforms.Split(' ');
            var missing = new List<string>();
            var notOpus = new List<string>();
            foreach (var t in todo)
                foreach (var platform in platforms)
                {
                    var made = Under(Path.Combine(output, platform), t.Rel);
                    if (!File.Exists(made)) missing.Add($"{platform}\\{t.Rel}");
                    else if (WemFormat(made) is var tag && tag != OpusTag) notOpus.Add($"{platform}\\{t.Rel} ({(tag is { } x ? $"0x{x:X4}" : "not a RIFF file")})");
                }
            if (missing.Count > 0)
            {
                Common.ShowLastLines(stdout, wr.Output, 20);
                stdout.WriteLine($"RESULT: FAILED, Wwise made no console .wem for {missing.Count} file(s) (exit code {wr.ExitCode}): {Few(missing)}. Fix: see Wwise's message above (run with --log for all of it); the Wwise project must have the XboxCreation and PS5Creation platforms (the Creation Kit's has them, so leave voice.wwiseProject out or use a copy of it) and the conversion setting \"{voice.Conversion}\".");
                return ExitCodes.Failed;
            }
            if (notOpus.Count > 0)
            {
                stdout.WriteLine($"RESULT: FAILED, {notOpus.Count} console .wem file(s) aren't WEM Opus (format 0x3041), so they would play silent on Xbox and PlayStation: {Few(notOpus)}. Fix: use the Creation Kit's Wwise project (leave voice.wwiseProject out), whose \"{voice.Conversion}\" setting makes Opus for both consoles.");
                return ExitCodes.Failed;
            }
            if (wr.ExitCode != 0) stdout.WriteLine($"note     Wwise exited with code {wr.ExitCode} but made every console .wem (the log has its messages)");
            // what is true until they are in place: every entry but theirs
            if (!Forget(cachePath, new Dictionary<string, string>(newCache, StringComparer.OrdinalIgnoreCase), todoKeys, stdout)) return ExitCodes.BadInput;
            // and the record pack trusts
            if (!Forget(Path.Combine(voice.Out, ConsoleMadeFile), ReadConsoleMade(voice), todo.Select(t => t.Rel.Replace('/', '\\')), stdout)) return ExitCodes.BadInput;
            foreach (var t in todo)
                foreach (var (platform, folder) in new[] { (platforms[0], voice.DataXbox), (platforms[1], voice.DataPs) })
                    if (!PutInPlace(Under(Path.Combine(output, platform), t.Rel), Under(folder, t.Rel), stdout)) return ExitCodes.BadInput;
        }

        // files no current voice file has are left from an earlier build: deleted
        try
        {
            foreach (var folder in new[] { voice.DataXbox, voice.DataPs })
            {
                if (!Directory.Exists(folder)) continue;
                var keep = new HashSet<string>(seen.Select(rel => Path.GetFullPath(Under(folder, rel))), StringComparer.OrdinalIgnoreCase);
                foreach (var f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                    if (!keep.Contains(Path.GetFullPath(f)))
                    {
                        File.Delete(f);
                        Log.Write($"voice: deleted {f} (no current voice file has it)");
                    }
            }
            WriteCache(cachePath, newCache);
            // which PC .wem each console copy now stands for, so a lone pack can tell a stale console copy
            var made = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
                made.TryAdd(f.Rel.Replace('/', '\\'), FileHash(f.Pc));
            WriteCache(Path.Combine(voice.Out, ConsoleMadeFile), made);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({voice.DataXbox} or {voice.DataPs} can't be tidied, or {ConsoleMadeFile} written: {e.Message}. Fix: close any program using files there and run again).");
            return ExitCodes.BadInput;
        }
        return ExitCodes.Ok;
    }

    /// <summary>One line made from a WAV: the plugin folder its files go under (mine, or a replaced master's).</summary>
    sealed record Item(string Owner, Line Line, string Wav);

    /// <summary>The lines of one plugin folder, made in one Wwise run: my own, or one replaced master's.</summary>
    sealed record Group(string Owner, string? WavRoot, List<Item> Items);

    /// <summary>A reused line: its copied .wem, and its .ffxanim when the source had one.</summary>
    public sealed record Reused(Line Line, string Wem, string? Ffxanim);

    internal static string Few(IReadOnlyList<string> names) => string.Join(", ", names.Take(5)) + (names.Count > 5 ? $" and {names.Count - 5} more" : "");

    /// <summary>The checker: --checker, else check.checker, else sf-mod-check or sfmodcheck on PATH. Null (with the
    /// RESULT line printed) when there is none: the voice step can't run without it.</summary>
    static string? FindChecker(ParsedArgs p, SfModProject project, IHostEnv env, TextWriter stdout)
    {
        if (p.Get("--checker") is { } given)
        {
            string full;
            try { full = Path.GetFullPath(given.Trim().Trim('"')); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            {
                stdout.WriteLine($"RESULT: CANNOT MAKE VOICE (--checker \"{given}\" isn't a usable file path: {e.Message}. Fix: give the full path of sf-mod-check.exe).");
                return null;
            }
            if (File.Exists(full)) return full;
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE (--checker {full} isn't there. Fix: give the full path of sf-mod-check.exe).");
            return null;
        }
        var found = project.Checker ?? PathSearch.Find(env, "sf-mod-check", "sfmodcheck");
        if (found == null)
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE (sf-mod-check isn't on PATH, and the voice step needs its voice-lines command (0.21.0 or later) to list the lines. Fix: {Doctor.CheckerHowTo})");
        return found;
    }

    /// <summary>Runs voice-lines on a plugin (mine, or a replaced master) into the tsv and reads it. Null (with the
    /// RESULT line) when it failed.</summary>
    static List<Line>? ListLines(SfModProject project, IHostEnv env, TextWriter stdout, string checker, string plugin, string pluginName, string tsv, string data, List<string> masters)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(tsv)!);
            if (File.Exists(tsv)) File.Delete(tsv);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({tsv} can't be replaced: {e.Message}. Fix: close any program using it and run again).");
            return null;
        }
        var line = $"voice-lines {Common.Quote(plugin)} --out {Common.Quote(tsv)} --utf8 --data {Common.Quote(Path.TrimEndingDirectorySeparator(Path.GetFullPath(data)))}";
        foreach (var m in masters) line += $" --masters-dir {Common.Quote(m)}";
        stdout.WriteLine($"listing  the voiced lines of {pluginName} with {Path.GetFileName(checker)} voice-lines");
        Log.Write($"voice-lines: in {project.Folder}: \"{checker}\" {line}");
        var r = env.Exec(checker, line, project.Folder, ListTimeout);
        Log.Write($"voice-lines exit code {r.ExitCode}{(r.Why != null ? $" ({r.Why})" : "")}; output:\n{r.Output.TrimEnd()}");
        if (r.Why != null)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({checker} couldn't be run: {r.Why}). Fix: run it by hand to see why, or give another one with --checker.");
            return null;
        }
        foreach (var l in Common.LastLines(r.Output, int.MaxValue).Where(l => l.StartsWith("WARNING", StringComparison.Ordinal) || l.StartsWith("NOTE", StringComparison.Ordinal)))
            stdout.WriteLine($"         {l}");
        if (r.ExitCode != 0 || !File.Exists(tsv))
        {
            Common.ShowLastLines(stdout, r.Output, 15);
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE (sf-mod-check voice-lines didn't write the list (exit code {r.ExitCode}; see its message above). Fix: what it says; voice-lines needs sf-mod-check 0.21.0 or later).");
            return null;
        }
        string text;
        try { text = File.ReadAllText(tsv, new UTF8Encoding(false)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({tsv} can't be read: {e.Message}. Fix: close any program using it and run again).");
            return null;
        }
        var lines = ParseList(text, out var error, out var skipped);
        if (lines == null)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({tsv}: {error}. Fix: use sf-mod-check 0.21.0 or later).");
            return null;
        }
        foreach (var s in skipped) stdout.WriteLine($"WARNING  {s}");
        return lines;
    }

    /// <summary>Reads a voice-lines list (tab-separated, a header line, a field with a quote quoted CSV-style). Null
    /// (with the error) when the header lacks a needed column. Rows whose voice type or file number isn't in the
    /// expected form are left out and named in skipped, since they would become paths.</summary>
    public static List<Line>? ParseList(string text, out string? error, out List<string> skipped)
    {
        error = null;
        skipped = new List<string>();
        var rows = text.Replace("\r\n", "\n").Split('\n').Where(r => r.Length > 0).Select(SplitRow).ToList();
        if (rows.Count == 0)
        {
            error = "it is empty (no header line)";
            return null;
        }
        var header = rows[0].Select(h => h.Trim().ToUpperInvariant()).ToList();
        int Col(string name) => header.IndexOf(name);
        int vt = Col("VOICE TYPE"), fn = Col("FILENAME"), rt = Col("RESPONSE TEXT"), sx = Col("SEX");
        var missing = new[] { ("VOICE TYPE", vt), ("FILENAME", fn), ("RESPONSE TEXT", rt), ("SEX", sx) }.Where(x => x.Item2 < 0).Select(x => x.Item1).ToList();
        if (missing.Count > 0)
        {
            error = $"its header lacks the column(s) {string.Join(", ", missing)}";
            return null;
        }
        var list = new List<Line>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows.Skip(1))
        {
            string Get(int i) => i < row.Count ? row[i] : "";
            var line = new Line(Get(vt).Trim().ToLowerInvariant(), Get(fn).Trim().ToUpperInvariant(), Get(rt).Trim(), Get(sx).Trim());
            if (!VoiceTypeName.IsMatch(line.VoiceType) || !FileNumber.IsMatch(line.File))
            {
                skipped.Add($"the voice-lines row \"{Get(vt)}\" \"{Get(fn)}\" was left out: a voice type must be letters, digits and _, and a file number 8 hex digits.");
                continue;
            }
            if (seen.Add(line.Key)) list.Add(line);
        }
        return list;
    }

    /// <summary>One tab-separated row; a field that starts with a quote runs to the closing quote, with "" for a quote.</summary>
    static List<string> SplitRow(string row)
    {
        var fields = new List<string>();
        var i = 0;
        while (true)
        {
            var sb = new StringBuilder();
            if (i < row.Length && row[i] == '"')
            {
                i++;
                while (i < row.Length)
                {
                    if (row[i] == '"')
                    {
                        if (i + 1 < row.Length && row[i + 1] == '"') { sb.Append('"'); i += 2; continue; }
                        i++;
                        break;
                    }
                    sb.Append(row[i++]);
                }
                while (i < row.Length && row[i] != '\t') sb.Append(row[i++]);
            }
            else
                while (i < row.Length && row[i] != '\t') sb.Append(row[i++]);
            fields.Add(sb.ToString());
            if (i >= row.Length) break;
            i++; // the tab
        }
        return fields;
    }

    /// <summary>The folder holding the voice type folders: source\Sound\Voice\&lt;plugin&gt; when Voice Cloner's
    /// whole output folder is given, else source itself.</summary>
    public static string WavRoot(string source, string plugin)
    {
        foreach (var parts in new[] { new[] { "Sound", "Voice", plugin }, new[] { "Voice", plugin }, new[] { plugin } })
            if (FindCi(source, parts, folder: true) is { } found) return found;
        return source;
    }

    /// <summary>The folder of a replaced master's WAVs: source\Sound\Voice\&lt;master&gt; (also source\Voice\&lt;master&gt;
    /// or source\&lt;master&gt;), or null when there is none.</summary>
    public static string? ReplaceRoot(string source, string master)
    {
        foreach (var parts in new[] { new[] { "Sound", "Voice", master }, new[] { "Voice", master }, new[] { master } })
            if (FindCi(source, parts, folder: true) is { } found) return found;
        return null;
    }

    /// <summary>The WAV folders in voice.source named for a plugin that is neither mine nor in voice.replace.</summary>
    static IEnumerable<string> OtherPluginFolders(string source, string plugin, IReadOnlyList<string> replace)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var parts in new[] { new[] { "Sound", "Voice" }, new[] { "Voice" }, Array.Empty<string>() })
        {
            if (FindCi(source, parts, folder: true) is not { } dir) continue;
            string[] subs;
            try { subs = Directory.GetDirectories(dir); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var d in subs.Order(StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(d);
                if (Regex.IsMatch(name, @"\.(esm|esp|esl)$", RegexOptions.IgnoreCase) && !name.Equals(plugin, StringComparison.OrdinalIgnoreCase)
                    && !replace.Contains(name, StringComparer.OrdinalIgnoreCase) && seen.Add(Path.GetFullPath(d)))
                    yield return d;
            }
        }
    }

    /// <summary>root\parts... as a file (or a folder), matching each part without case: the game's files are named in
    /// any case, and a Linux disk tells them apart. Null when it isn't there.</summary>
    static string? FindCi(string root, string[] parts, bool folder = false)
    {
        var direct = Path.Combine(new[] { root }.Concat(parts).ToArray());
        if (folder ? Directory.Exists(direct) : File.Exists(direct)) return direct;
        if (OperatingSystem.IsWindows()) return null;
        var cur = root;
        foreach (var part in parts)
        {
            if (!Directory.Exists(cur)) return null;
            string? next;
            try { next = Directory.EnumerateFileSystemEntries(cur).FirstOrDefault(e => Path.GetFileName(e).Equals(part, StringComparison.OrdinalIgnoreCase)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
            if (next == null) return null;
            cur = next;
        }
        return (folder ? Directory.Exists(cur) : File.Exists(cur)) ? cur : null;
    }

    /// <summary>A plugin file: the first --masters-dir folder that has it, else the game's Data.</summary>
    static string? FindPlugin(string name, List<string> masters, string data)
    {
        foreach (var dir in masters.Append(data))
            if (FindCi(dir, new[] { name }) is { } found) return found;
        return null;
    }

    /// <summary>The master file names in a plugin's TES4 header (its MAST fields), in order. Null (with why) when the
    /// header can't be read.</summary>
    public static List<string>? ReadMasters(string plugin, out string? why)
    {
        why = null;
        try
        {
            using var s = File.OpenRead(plugin);
            using var br = new BinaryReader(s);
            if (s.Length < 24 || Encoding.ASCII.GetString(br.ReadBytes(4)) != "TES4")
            {
                why = "it doesn't start with a TES4 header";
                return null;
            }
            var size = br.ReadUInt32();
            s.Position = 24;
            var end = Math.Min(s.Length, 24L + size);
            var list = new List<string>();
            long big = -1;
            while (s.Position + 6 <= end)
            {
                var type = Encoding.ASCII.GetString(br.ReadBytes(4));
                long len = br.ReadUInt16();
                if (big >= 0) { len = big; big = -1; }
                if (type == "XXXX" && len == 4 && s.Position + 4 <= end) { big = br.ReadUInt32(); continue; }
                if (s.Position + len > end) break;
                var bytes = br.ReadBytes((int)len);
                if (type == "MAST") list.Add(Encoding.UTF8.GetString(bytes).TrimEnd('\0'));
            }
            return list;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            why = e.Message;
            return null;
        }
    }

    /// <summary>The files assets.source and the archives source folders ship, keyed by their path in the archive
    /// (Sound\Voice\...), with the field and the file. Null (with the RESULT line) when a folder can't be read.</summary>
    static Dictionary<string, (string Field, string File)>? Shipped(SfModProject project, TextWriter stdout)
    {
        var shipped = new Dictionary<string, (string Field, string File)>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in project.Assets?.General ?? Array.Empty<SfModProject.AssetFile>())
            shipped.TryAdd(f.Relative, ("assets.source", f.Full));
        foreach (var a in project.Archives.Where(a => a.Source != null))
        {
            if (FindCi(a.Source!, new[] { "Sound", "Voice" }, folder: true) is not { } voiceDir) continue;
            try
            {
                foreach (var f in Directory.EnumerateFiles(voiceDir, "*", SearchOption.AllDirectories))
                    shipped.TryAdd(Path.GetRelativePath(a.Source!, f), ($"the archives source for \"{a.Name}\"", f));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({voiceDir} can't be read: {e.Message}. Fix: check that this account can read it).");
                return null;
            }
        }
        return shipped;
    }

    /// <summary>One place a reused recording may be: a folder laid out like Data (its loose files), or an archive.</summary>
    sealed record Place(string Path, bool Archive);

    /// <summary>The places to look for a voice.reuse plugin's files, first match wins: the entry's sources, then each
    /// --masters-dir folder, then the game's Data. In a folder, loose files come first, then the archives named
    /// "&lt;plugin&gt; - *.ba2" in reverse name order, so Voices02 wins over Voices01 and the Patch archives over both, as
    /// the game's own archive lists load them. Texture archives, console archives (_xbox, _ps) and other languages'
    /// voice archives are left out.</summary>
    static List<Place> Places(SfModProject.ReuseEntry entry, List<string> masters, string data)
    {
        var places = new List<Place>();
        void Folder(string folder)
        {
            if (!Directory.Exists(folder)) return;
            places.Add(new Place(folder, false));
            var stem = Path.GetFileNameWithoutExtension(entry.From) + " - ";
            string[] archives;
            try { archives = Directory.GetFiles(folder, "*.ba2", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive }); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Write($"voice: reuse can't list the archives in {folder} ({e.Message})");
                return;
            }
            foreach (var a in archives.OrderByDescending(a => Path.GetFileName(a), StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(a);
                if (!name.StartsWith(stem, StringComparison.OrdinalIgnoreCase)) continue;
                var suffix = name[stem.Length..^4];
                if (suffix.StartsWith("Textures", StringComparison.OrdinalIgnoreCase)) continue;
                // the console copies (Main_xbox, Main_ps, Voices_en_ps) sort ahead of the PC archive, and Xbox audio isn't PC audio
                if (suffix.EndsWith("_xbox", StringComparison.OrdinalIgnoreCase) || suffix.EndsWith("_ps", StringComparison.OrdinalIgnoreCase)) continue;
                var lang = Regex.Match(suffix, "^voices_([a-z]{2})(?![a-z])", RegexOptions.IgnoreCase);
                if (lang.Success && !lang.Groups[1].Value.Equals("en", StringComparison.OrdinalIgnoreCase)) continue;
                places.Add(new Place(a, true));
            }
        }
        foreach (var s in entry.Sources)
            if (File.Exists(s)) places.Add(new Place(s, true));
            else Folder(s);
        foreach (var m in masters) Folder(m);
        Folder(data);
        return places;
    }

    // only the name column: sf-mod-check writes the size column in the current culture (12,345, 12 345, 12’345)
    static readonly Regex ListedName = new(@"\s(sound[/\\]voice[/\\][^\r\n]+?)[ \t]*\r?$", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    /// <summary>Fills the lines from the voice.reuse plugins, in list order: each line takes the .wem with its voice
    /// type and number from the first plugin that has it, and that plugin's .ffxanim when it has one (each file from
    /// the first place that holds it, as the game takes them). Archives are read with sf-mod-check ba2 list and
    /// extract, into voice.out\reuse-cache. The copies go where target says. Null (with the RESULT line) when a place
    /// can't be read.</summary>
    static List<Reused>? Reuse(SfModProject project, SfModProject.VoiceSection voice, IHostEnv env, TextWriter stdout, string checker, string data, List<string> masters,
        List<Line> want, Func<Line, string, string> target)
    {
        var cacheDir = Path.Combine(voice.Out, "reuse-cache");
        if (Common.Empty(cacheDir) is { } emptyWhy)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({emptyWhy}).");
            return null;
        }
        var result = new List<Reused>();
        var left = want.ToList();
        foreach (var entry in voice.Reuse)
        {
            if (left.Count == 0) break;
            var from = entry.From;
            var found = new Dictionary<string, (Place Place, string Name)>(StringComparer.OrdinalIgnoreCase);
            string Want(Line l, string ext) => l.Key + ext;
            foreach (var place in Places(entry, masters, data))
            {
                if (left.All(l => found.ContainsKey(Want(l, ".wem")) && found.ContainsKey(Want(l, ".ffxanim")))) break;
                Dictionary<string, string>? names = null;
                if (place.Archive)
                {
                    names = ListArchive(env, stdout, checker, place.Path, from, project.Folder);
                    if (names == null) return null;
                    if (names.Count == 0) continue;
                }
                foreach (var l in left)
                    foreach (var ext in new[] { ".wem", ".ffxanim" })
                    {
                        if (found.ContainsKey(Want(l, ext))) continue;
                        if (place.Archive)
                        {
                            if (names!.TryGetValue($"sound/voice/{from}/{l.VoiceType}/{l.File}{ext}".ToLowerInvariant(), out var stored))
                                found[Want(l, ext)] = (place, stored);
                        }
                        else if (FindCi(place.Path, new[] { "Sound", "Voice", from, l.VoiceType, l.File + ext }) is { } loose)
                            found[Want(l, ext)] = (place, loose);
                    }
            }
            var still = new List<Line>();
            foreach (var l in left)
            {
                if (!found.TryGetValue(Want(l, ".wem"), out var wem))
                {
                    still.Add(l);
                    continue;
                }
                var wemTo = target(l, ".wem");
                if (!Copy(env, stdout, checker, wem, wemTo, cacheDir, project.Folder)) return null;
                string? ffxTo = null;
                var hasFfx = found.TryGetValue(Want(l, ".ffxanim"), out var ffx);
                if (hasFfx)
                {
                    ffxTo = target(l, ".ffxanim");
                    if (!Copy(env, stdout, checker, ffx, ffxTo, cacheDir, project.Folder)) return null;
                }
                Log.Write($"voice: reused {l.Key} from {from}: the .wem from {Where(wem)}" + (hasFfx ? $", the .ffxanim from {Where(ffx)}" : ", no .ffxanim"));
                result.Add(new Reused(l, wemTo, ffxTo));
            }
            left = still;
        }
        return result;
    }

    static string Where((Place Place, string Name) f) => f.Place.Archive ? $"{f.Place.Path} ({f.Name})" : f.Name;

    /// <summary>Copies one found file to its target: a loose file directly, an archive's file through sf-mod-check ba2
    /// extract. True when done; false (with the RESULT line) when not.</summary>
    static bool Copy(IHostEnv env, TextWriter stdout, string checker, (Place Place, string Name) from, string to, string cacheDir, string workDir)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            if (!from.Place.Archive)
            {
                Common.CopyFile(from.Name, to, overwrite: true);
                return true;
            }
            var args = $"ba2 extract {Common.Quote(from.Place.Path)} {Common.Quote(from.Name)} --out {Common.Quote(cacheDir)}";
            Log.Write($"voice: \"{checker}\" {args}");
            var r = env.Exec(checker, args, workDir, ListTimeout);
            Log.Write($"ba2 extract exit code {r.ExitCode}{(r.Why != null ? $" ({r.Why})" : "")}; output:\n{r.Output.TrimEnd()}");
            var extracted = Path.Combine(cacheDir, from.Name.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));
            if (r.Why != null || r.ExitCode != 0 || !File.Exists(extracted))
            {
                Common.ShowLastLines(stdout, r.Output, 10);
                stdout.WriteLine($"RESULT: CANNOT MAKE VOICE (sf-mod-check ba2 extract couldn't take {from.Name} out of {from.Place.Path} ({r.Why ?? $"exit code {r.ExitCode}"}; see its message above). Fix: what it says; reuse needs sf-mod-check 0.22.0 or later).");
                return false;
            }
            Common.CopyFile(extracted, to, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({from.Name} can't be copied to {to}: {e.Message}. Fix: close any program using it and run again).");
            return false;
        }
    }

    /// <summary>The voice files of one plugin in an archive (sf-mod-check ba2 list), keyed by their lower-case name
    /// with / separators, the value as the archive stores it. Empty when it has none; null (with the RESULT line)
    /// when the archive can't be read.</summary>
    static Dictionary<string, string>? ListArchive(IHostEnv env, TextWriter stdout, string checker, string archive, string from, string workDir)
    {
        var args = $"ba2 list {Common.Quote(archive)} {Common.Quote($"sound\\voice\\{from}\\*")} --quiet";
        Log.Write($"voice: \"{checker}\" {args}");
        var r = env.Exec(checker, args, workDir, ListTimeout);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        if (r.Why == null && r.ExitCode is 0 or 1)
        {
            foreach (Match m in ListedName.Matches(r.Output))
                names.TryAdd(m.Groups[1].Value.Replace('\\', '/').ToLowerInvariant(), m.Groups[1].Value);
            Log.Write($"ba2 list exit code {r.ExitCode}: {names.Count} voice file(s) of {from} in {archive}");
            return names;
        }
        Log.Write($"ba2 list exit code {r.ExitCode}{(r.Why != null ? $" ({r.Why})" : "")}; output:\n{r.Output.TrimEnd()}");
        Common.ShowLastLines(stdout, r.Output, 10);
        stdout.WriteLine($"RESULT: CANNOT MAKE VOICE (sf-mod-check ba2 list couldn't read {archive} ({r.Why ?? $"exit code {r.ExitCode}"}; see its message above). Fix: what it says; reuse needs sf-mod-check 0.22.0 or later).");
        return null;
    }

    /// <summary>Every &lt;voice type&gt;\&lt;8 hex digits&gt;.wav under the root, keyed "voicetype\FILENAME" (voice type
    /// in lower case, file number in upper case).</summary>
    public static Dictionary<string, string> IndexWavs(string root)
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(root)) return found;
        foreach (var dir in Directory.GetDirectories(root).Order(StringComparer.OrdinalIgnoreCase))
        {
            var vt = Path.GetFileName(dir).ToLowerInvariant();
            if (!VoiceTypeName.IsMatch(vt)) continue;
            foreach (var wav in Directory.GetFiles(dir, "*.wav").Order(StringComparer.OrdinalIgnoreCase))
            {
                var id = Path.GetFileNameWithoutExtension(wav).ToUpperInvariant();
                if (FileNumber.IsMatch(id)) found.TryAdd(vt + "\\" + id, wav);
            }
        }
        return found;
    }

    static string Hash(string wav, string text, string face, string conversion)
    {
        using var sha = SHA256.Create();
        using (var s = File.OpenRead(wav))
        {
            var fileHash = sha.ComputeHash(s);
            var all = fileHash.Concat(Encoding.UTF8.GetBytes($"\n{text}\n{face}\n{conversion}")).ToArray();
            return System.Convert.ToHexString(SHA256.HashData(all));
        }
    }

    static Dictionary<string, string> ReadCache(string path)
    {
        try
        {
            if (File.Exists(path) && System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) is { } d)
                return new Dictionary<string, string>(d, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Log.Write($"voice: the cache {path} can't be read ({e.Message}); every line is made again");
        }
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>voice.out\voice-unfinished.txt: there from before a run first changes anything on disk until a run ends OK, so a
    /// failed or killed run leaves it, and pack refuses the files. The one exception is in Run: a run that has a line to
    /// make, has changed no voice file and finds no Wwise takes its own mark away again.</summary>
    public static string UnfinishedMark(SfModProject.VoiceSection voice) => Path.Combine(voice.Out, "voice-unfinished.txt");

    /// <summary>Writes the mark, unless it is there. False (with the RESULT line) when it can't be written.</summary>
    static bool MarkUnfinished(SfModProject.VoiceSection voice, TextWriter stdout)
    {
        var mark = UnfinishedMark(voice);
        if (File.Exists(mark)) return true;
        try
        {
            Directory.CreateDirectory(voice.Out);
            File.WriteAllText(mark, "sf-mod-build voice was making the files here and hasn't ended OK since, so pack refuses them. Run sf-mod-build voice again: it deletes this file when it ends OK.\n");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({mark} can't be written: {e.Message}. Fix: close any program using it and run again).");
            return false;
        }
    }

    /// <summary>Deletes the mark. False (with the RESULT line) when it can't be deleted.</summary>
    static bool DeleteMark(SfModProject.VoiceSection voice, TextWriter stdout)
    {
        var mark = UnfinishedMark(voice);
        try
        {
            File.Delete(mark);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({mark} can't be deleted: {e.Message}. Fix: close any program using it and run again).");
            return false;
        }
    }

    /// <summary>Copies a file the step made to its place in voice.out, over the old one. False (with the RESULT line) when it
    /// can't be written, such as when a player has the old one open.</summary>
    static bool PutInPlace(string made, string to, TextWriter stdout)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            Common.CopyFile(made, to, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({to} can't be written: {e.Message} Fix: {Common.DeleteFix(e)}).");
            return false;
        }
    }

    /// <summary>Takes lines out of the cache, on disk too, before their files in voice.out are replaced. If the run
    /// then fails, the cache doesn't say those files still match the old WAVs and texts. False (with the RESULT line)
    /// when the cache can't be written.</summary>
    static bool Forget(string path, Dictionary<string, string> cache, IEnumerable<string> keys, TextWriter stdout)
    {
        if (keys.Count(cache.Remove) == 0) return true;
        try
        {
            WriteCache(path, cache);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({path} can't be written: {e.Message}. Fix: close any program using it and run again).");
            return false;
        }
    }

    static void WriteCache(string path, Dictionary<string, string> cache) =>
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new SortedDictionary<string, string>(cache, StringComparer.OrdinalIgnoreCase), new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));

    /// <summary>WwiseConsole.exe: --wwise (a Wwise folder or the exe), else WWISEROOT, else the newest 2021.1 (else
    /// the newest of any version) in an Audiokinetic folder on each drive or in Program Files.</summary>
    public static string? FindWwise(string? option, IHostEnv env, out string? error)
    {
        error = null;
        static string Exe(string root) => Path.Combine(root, "Authoring", "x64", "Release", "bin", "WwiseConsole.exe");
        if (option != null)
        {
            string full;
            try { full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(option.Trim().Trim('"'))); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            {
                error = $"--wwise \"{option}\" isn't a usable path ({e.Message}). Give the Wwise folder, such as C:\\Audiokinetic\\Wwise2021.1.14.8108";
                return null;
            }
            if (File.Exists(full) && Path.GetFileName(full).Equals("WwiseConsole.exe", StringComparison.OrdinalIgnoreCase)) return full;
            if (File.Exists(Exe(full))) return Exe(full);
            error = $"--wwise {full}: there is no WwiseConsole.exe there or at {Exe(full)}. Give the Wwise folder, such as C:\\Audiokinetic\\Wwise2021.1.14.8108";
            return null;
        }
        if (env.EnvVar("WWISEROOT") is { Length: > 0 } root)
        {
            var exe = Exe(root.Trim().Trim('"'));
            if (File.Exists(exe)) return exe;
            Log.Write($"WWISEROOT is {root}, but {exe} isn't there");
        }
        var parents = env.DriveRoots().Select(d => Path.Combine(d, "Audiokinetic")).ToList();
        foreach (var pf in new[] { env.EnvVar("ProgramFiles(x86)"), env.EnvVar("ProgramFiles") })
            if (pf is { Length: > 0 }) parents.Add(Path.Combine(pf, "Audiokinetic"));
        var candidates = new List<(string Exe, Version Version)>();
        foreach (var parent in parents.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string[] dirs;
            try { dirs = Directory.Exists(parent) ? Directory.GetDirectories(parent, "Wwise*") : Array.Empty<string>(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var d in dirs)
                if (File.Exists(Exe(d))) candidates.Add((Exe(d), WwiseVersion(Exe(d)) ?? new Version(0, 0)));
        }
        var best = candidates.Where(c => c.Version.Major == 2021 && c.Version.Minor == 1).OrderByDescending(c => c.Version).Concat(candidates.OrderByDescending(c => c.Version)).FirstOrDefault();
        if (best.Exe != null) return best.Exe;
        error = "Audiokinetic Wwise wasn't found (it converts the WAVs to .wem). " + WwiseHowTo;
        return null;
    }

    /// <summary>The version in the Wwise folder's name (Wwise2021.1.14.8108), from WwiseConsole.exe's path; null
    /// when the name has none.</summary>
    public static Version? WwiseVersion(string wwiseConsole)
    {
        foreach (var part in wwiseConsole.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            var m = Regex.Match(part, @"^Wwise[ _-]?v?(\d+)\.(\d+)\.(\d+)(?:\.(\d+))?$", RegexOptions.IgnoreCase);
            if (m.Success) return new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : 0);
        }
        return null;
    }

    /// <summary>The Wwise project: voice.wwiseProject, else a copy of the Creation Kit's Tools\wwise\Starfield in
    /// voice.out\wwise (made again when the Creation Kit's project file changes). Null (with the RESULT line) when neither is
    /// there or the copy can't be made.</summary>
    static string? WwiseProject(SfModProject.VoiceSection voice, WwiseChoice choice, string tools, TextWriter stdout)
    {
        if (voice.WwiseProject != null) return voice.WwiseProject;
        var ck = Path.Combine(tools, "wwise", "Starfield");
        var ckProject = Path.Combine(ck, "Starfield.wproj");
        if (!File.Exists(ckProject))
        {
            choice.Missing = true;
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE (the Creation Kit's Wwise project isn't at {ckProject}. {Doctor.CkHowTo} Or give your own copy with voice.wwiseProject).");
            return null;
        }
        var copy = Path.Combine(voice.Out, "wwise", "Starfield");
        var stamp = Path.Combine(voice.Out, "wwise", "copied-from.txt");
        var info = new FileInfo(ckProject);
        var want = $"{ckProject}\n{info.Length}\n{info.LastWriteTimeUtc:O}";
        try
        {
            if (File.Exists(stamp) && File.ReadAllText(stamp) == want && File.Exists(Path.Combine(copy, "Starfield.wproj"))) return Path.Combine(copy, "Starfield.wproj");
            if (Directory.Exists(copy)) Directory.Delete(copy, recursive: true);
            CopyTree(ck, copy);
            File.WriteAllText(stamp, want);
            Log.Write($"voice: copied the Creation Kit's Wwise project {ck} to {copy}");
            return Path.Combine(copy, "Starfield.wproj");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE (the Creation Kit's Wwise project couldn't be copied into {copy}: {e.Message}).");
            return null;
        }
    }

    static void CopyTree(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) Common.CopyFile(f, Path.Combine(to, Path.GetFileName(f)), overwrite: true);
        foreach (var d in Directory.GetDirectories(from))
            if (!Path.GetFileName(d).StartsWith('.') && new DirectoryInfo(d).LinkTarget == null) CopyTree(d, Path.Combine(to, Path.GetFileName(d)));
    }

    /// <summary>WwiseConsole.exe and the Wwise project, or null (with the RESULT line) when either is missing.</summary>
    static (string Wwise, string Project)? WwiseReady(SfModProject.VoiceSection voice, IHostEnv env, TextWriter stdout, WwiseChoice choice, string tools)
    {
        var wwise = FindWwise(choice.Option, env, out var error);
        if (wwise == null)
        {
            choice.Missing = true;
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({error})");
            return null;
        }
        // once a run: the PC lines, each replaced master and the console copies each run Wwise
        if (!choice.Warned && WwiseVersion(wwise) is { } version && !(version.Major == 2021 && version.Minor == 1))
        {
            choice.Warned = true;
            stdout.WriteLine($"WARNING  {wwise} is Wwise {version}, but the Creation Kit's project is made for Wwise 2021.1, so this one may refuse or change the project. Fix: install Wwise 2021.1 (such as 2021.1.14.8108) and give it with --wwise.");
        }
        return WwiseProject(voice, choice, tools, stdout) is { } wproj ? (wwise, wproj) : null;
    }

    /// <summary>The --wwise option of a run, whether its version WARNING has been printed (once a run), and whether
    /// Wwise or the Creation Kit's Wwise project wasn't there.</summary>
    sealed class WwiseChoice(string? option)
    {
        public string? Option { get; } = option;
        public bool Warned { get; set; }
        public bool Missing { get; set; }
    }

    /// <summary>Converts the WAVs to .wem with WwiseConsole convert-external-source, in one run.</summary>
    static int Convert(SfModProject.VoiceSection voice, IHostEnv env, TextWriter stdout, (string Wwise, string Project) tool, string wavRoot,
        List<(Line Line, string Wav, string Face)> todo, string workDir, Func<Line, string, string> rel)
    {
        var (wwise, wproj) = tool;
        var sources = Path.Combine(workDir, "convert.wsources");
        var output = Path.Combine(workDir, "wem");
        var xml = new StringBuilder();
        xml.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n");
        xml.Append($"<ExternalSourcesList SchemaVersion=\"1\" Root=\"{Xml(Path.GetFullPath(wavRoot))}\">\r\n");
        foreach (var (l, wav, _) in todo)
            xml.Append($"  <Source Path=\"{Xml(Path.GetRelativePath(wavRoot, wav))}\" Conversion=\"{Xml(voice.Conversion)}\" Destination=\"{Xml(l.VoiceType + "\\" + l.File + ".wem")}\"/>\r\n");
        xml.Append("</ExternalSourcesList>\r\n");
        File.WriteAllText(sources, xml.ToString(), new UTF8Encoding(false));
        var args = $"convert-external-source {Common.Quote(wproj)} --platform Windows --source-file {Common.Quote(sources)} --output {Common.Quote(output)}";
        stdout.WriteLine($"wwise    converting {todo.Count} WAV(s) with {wwise}");
        Log.Write($"wwise: in {workDir}: \"{wwise}\" {args}");
        var r = env.Exec(wwise, args, workDir, WwiseTimeout);
        Log.Write($"wwise exit code {r.ExitCode}{(r.Why != null ? $" ({r.Why})" : "")}; output:\n{r.Output.TrimEnd()}");
        if (r.Why != null)
        {
            stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({wwise} couldn't be run: {r.Why}).");
            return ExitCodes.BadInput;
        }
        var missing = new List<string>();
        foreach (var (l, _, _) in todo)
        {
            var made = Path.Combine(output, "Windows", l.VoiceType, l.File + ".wem");
            if (!File.Exists(made)) { missing.Add(l.Key); continue; }
            if (!PutInPlace(made, Path.Combine(voice.Data, rel(l, ".wem")), stdout)) return ExitCodes.BadInput;
        }
        if (missing.Count > 0)
        {
            Common.ShowLastLines(stdout, r.Output, 20);
            stdout.WriteLine($"RESULT: FAILED, Wwise made no .wem for {missing.Count} line(s) (exit code {r.ExitCode}): {Few(missing)}. Fix: see Wwise's message above (run with --log for all of it); check that the WAVs play and that the project has the conversion setting \"{voice.Conversion}\".");
            return ExitCodes.Failed;
        }
        if (r.ExitCode != 0) stdout.WriteLine($"note     Wwise exited with code {r.ExitCode} but made every .wem (the log has its messages)");
        return ExitCodes.Ok;
    }

    static string Xml(string s) => System.Security.SecurityElement.Escape(s) ?? "";

    /// <summary>Makes the lip files: LipGenerator per line (WAV + text + face set into an .animset), then ffxc per voice
    /// type (the .animset files into .ffxanim), each in work\lip\&lt;voice type&gt;.</summary>
    static int Lips(SfModProject.VoiceSection voice, IHostEnv env, TextWriter stdout, string tools, List<(Line Line, string Wav, string Face)> todo, string workDir, Func<Line, string, string> rel)
    {
        var withLips = todo.Where(t => t.Face != "none").ToList();
        if (withLips.Count == 0) return ExitCodes.Ok;
        var lipGenerator = Path.Combine(tools, "LipGenerator", "LipGenerator.exe");
        var ffxc = Path.Combine(tools, "FaceFX", "ffxc.exe");
        var genesis = Path.Combine(tools, "FaceFX", "GenesisDefault.facefx");
        foreach (var needed in new[] { lipGenerator, ffxc, genesis })
            if (!File.Exists(needed))
            {
                stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({needed} isn't there; it makes the lip files. {Doctor.CkHowTo})");
                return ExitCodes.BadInput;
            }
        stdout.WriteLine($"lips     making {withLips.Count} lip file(s) with LipGenerator and ffxc");
        foreach (var group in withLips.GroupBy(t => t.Line.VoiceType, StringComparer.OrdinalIgnoreCase))
        {
            var faceFile = group.First().Face == "male" ? "StarfieldHumanMale.facefx" : "StarfieldHumanFemale.facefx";
            var faceSet = Path.Combine(tools, "FaceFX", faceFile);
            if (!File.Exists(faceSet))
            {
                stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({faceSet} isn't there; it is the face set the lip files are made for. {Doctor.CkHowTo})");
                return ExitCodes.BadInput;
            }
            var dir = Path.Combine(workDir, "lip", group.Key);
            Directory.CreateDirectory(dir);
            Common.CopyFile(faceSet, Path.Combine(dir, faceFile), overwrite: true);
            var n = 0;
            foreach (var (l, wav, _) in group)
            {
                Common.CopyFile(wav, Path.Combine(dir, l.File + ".wav"), overwrite: true);
                // LipGenerator is given the line's text for its phonemes; a quote inside it would end the argument
                var text = l.Text.Replace('"', '\'');
                var args = $"{l.File}.wav {Common.Quote(text)} {Common.Quote(faceSet)} {Common.Quote(genesis)} -OutputFileName:{l.File}.animset";
                Log.Write($"lip: in {dir}: \"{lipGenerator}\" {args}");
                var r = env.Exec(lipGenerator, args, dir, LipTimeout);
                Log.Write($"lip exit code {r.ExitCode}{(r.Why != null ? $" ({r.Why})" : "")}; output:\n{r.Output.TrimEnd()}");
                if (r.Why != null || !File.Exists(Path.Combine(dir, l.File + ".animset")))
                {
                    Common.ShowLastLines(stdout, r.Output, 15);
                    stdout.WriteLine($"RESULT: FAILED, LipGenerator made no animation set for {l.Key} ({r.Why ?? $"exit code {r.ExitCode}"}). Fix: see its message above; check that {wav} plays.");
                    return ExitCodes.Failed;
                }
                if (++n % 50 == 0) stdout.WriteLine($"         {group.Key}: {n} of {group.Count()}");
            }
            var proj = Path.Combine(dir, group.Key + ".ffxcproj");
            var yaml = new StringBuilder("version: 1\nitems:\n");
            yaml.Append($"  - facefx_file: {faceFile}\n    mount_files:\n");
            foreach (var (l, _, _) in group) yaml.Append($"      - {l.File}.animset\n");
            File.WriteAllText(proj, yaml.ToString(), new UTF8Encoding(false));
            var outDir = Path.Combine(dir, "out");
            var ffxArgs = $"--nologo -p=x86 {Common.Quote("-o=" + outDir)} {Common.Quote(proj)}";
            Log.Write($"ffxc: in {dir}: \"{ffxc}\" {ffxArgs}");
            var fr = env.Exec(ffxc, ffxArgs, dir, FfxcTimeout);
            Log.Write($"ffxc exit code {fr.ExitCode}{(fr.Why != null ? $" ({fr.Why})" : "")}; output:\n{fr.Output.TrimEnd()}");
            if (fr.Why != null)
            {
                stdout.WriteLine($"RESULT: CANNOT MAKE VOICE ({ffxc} couldn't be run: {fr.Why}).");
                return ExitCodes.BadInput;
            }
            var made = Directory.Exists(outDir)
                ? Directory.GetFiles(outDir, "*.ffxanim", SearchOption.AllDirectories).GroupBy(f => Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var missing = group.Where(t => !made.ContainsKey(t.Line.File)).Select(t => t.Line.Key).ToList();
            if (missing.Count > 0)
            {
                Common.ShowLastLines(stdout, fr.Output, 20);
                stdout.WriteLine($"RESULT: FAILED, ffxc made no lip file for {missing.Count} line(s) (exit code {fr.ExitCode}): {Few(missing)}. Fix: see its message above (run with --log for all of it).");
                return ExitCodes.Failed;
            }
            foreach (var (l, _, _) in group)
                if (!PutInPlace(made[l.File], Path.Combine(voice.Data, rel(l, ".ffxanim")), stdout)) return ExitCodes.BadInput;
        }
        return ExitCodes.Ok;
    }
}
