// sfmod.json: one project file per mod. It says what the mod is called, where its Papyrus sources are, how to run its
// Mutagen builder, where the build output goes and what else goes into the zip. Paths are relative to the folder that
// holds sfmod.json. Comments (// and /* */) and trailing commas are allowed.
//
//   {
//     "plugin": "MyMod.esm",                       the plugin file the builder writes into dist (required)
//     "name": "MyMod",                             the mod's name for the zip (default: the plugin name without .esm)
//     "version": "0.1.0",                          numbers and dots (required)
//     "scripts": {                                 leave out when the mod has no scripts
//       "source": "Scripts/Source",                one folder, or a list of folders (default Scripts/Source)
//       "namespaces": ["MYM"],                     every .psc in <source>/<namespace>/ ...
//       "files": ["MYM/MyQuestScript"],            ... or an explicit list (namespace/name, .psc optional)
//       "optimize": true                           false compiles without -optimize (default true)
//     },
//     "builder": {                                 exactly one of project, command and prebuilt (required)
//       "project": "Builder",                      a folder holding one .csproj, or the .csproj itself, run with dotnet run
//       "command": ["python", "tools/build.py"],   ... or any program and its first arguments (a list, never a shell)
//       "prebuilt": "Original/MyMod.esm",          ... or a ready plugin, copied into dist under the plugin name
//       "args": ["{data}", "{dist}", "{version}"]  what the builder is given; placeholders below (required with
//     },                                           project and command, refused with prebuilt)
//     "steps": {                                   your own commands, each a list like builder.command (leave out
//       "afterPlugin": [["python", "tools/copy_voice.py", "{dist}"]],  when unused): run at the end of plugin ...
//       "afterPack": [["tools/check_archives.cmd", "{dist}"]]          ... and at the end of pack, in order
//     },
//     "dist": "dist",                              the plugin and the BA2 go here (default dist)
//     "stage": ".build/stage",                     compiled scripts go here (default .build/stage)
//     "xbox": false,                               also make "<plugin> - Main_xbox.ba2" in creations-out (default false)
//     "creationsOut": "creations-out",             where the Creations upload set goes (default creations-out)
//     "assets": {                                  loose files to pack (leave out when the mod has none)
//       "source": "Assets",                        a folder laid out like Data: Meshes\, Materials\, Textures\, ...
//       "xboxTextures": "Assets-xbox"              optional: Xbox-format .dds files for the _xbox texture archive
//     },
//     "archives": [                                more archives pack makes in dist, "<plugin> - <suffix>.ba2" (leave
//       { "suffix": "Voices", "source": "Voices",  out when unused): a folder laid out like Data, packed with Archive2;
//         "compression": "none" },                 compression "default" or "none" (sound), format "general" or "dds"
//       { "suffix": "Extra", "file": "Original/MyMod - Extra.ba2" }   ... or a ready archive, copied as it is
//     ],                                           Main or Textures only when pack doesn't make that one; not with xbox
//     "parts": [                                   other plugins your builder writes into dist (leave out when unused)
//       { "plugin": "MyMod-Extra.esm",             each ships in the zip; with scripts (same shape as above, source
//         "scripts": { "namespaces": ["MYMX"] } }, defaulting to the top-level source) it gets "<part> - Main.ba2"
//       { "plugin": "MyMod-Patch.esm" }            ... or none (a records-only plugin)
//       ...                                        each part also gets its own zip {name}-<Part>-{version}.zip; "zipPart":
//                                                  "Patch" picks <Part> (default: the plugin name, cleaned); "files":
//                                                  { "Docs/Patch.md": "README-{plugin}.md" } go in that zip, like zip.files
//                                                  ({plugin} is the part's); "assets": { "source": "Assets-Patch" } are
//                                                  the part's own loose files, packed like the top-level assets into
//                                                  "<part> - Main.ba2" and "<part> - Textures.ba2";
//                                                  "compression": "none" beside source stores that Main uncompressed;
//                                                  with xbox, once a part has archives, each plugin's Creations set
//                                                  goes in creations-out/<plugin without extension> (a part's assets
//                                                  may then hold no .wem)
//     ],
//     "zip": {
//       "name": "{name}-{version}.zip",            the zip's name (default {name}-{version}.zip)
//       "folder": ".",                             where the zip is written (default: the sfmod.json folder)
//       "files": { "README.md": "README-{name}.md" },  extra files: file here -> name inside the zip (never .psc)
//       "archives": ["MyMod - Extra.ba2"],         archives your builder writes into dist itself: they ship in the zip
//       "split": true                              with parts: one zip per plugin (default); false: one zip for all
//     },
//     "check": {
//       "checker": "path/to/sf-mod-check.exe",     default: sf-mod-check or sfmodcheck on PATH
//       "required": false,                         true: a missing checker fails the build
//       "args": [],                                extra options for the checker's release command
//       "movedRefs": true                          compare each zip with an older build of it for moved persistent
//                                                  references (default false): true decides by the zip's name (the word
//                                                  spike in it makes a spike), or "spike" or "release". A spike is
//                                                  compared with the newest older zip (spike or release) and a move is a
//                                                  WARNING with a line for the test notes; a release with the newest older
//                                                  release zip, and a move fails the check. Older zips are looked for in
//                                                  zip.folder (same name, lower {version}); --moved-since in args wins
//     },
//     "voice": {                                   new voice lines from WAVs (leave out when unused); with xbox it also
//                                                  makes the console copies of every voice .wem (WAV or decoded PC .wem)
//       "source": "Voice",                         WAVs as <voice type>\<FILENAME>.wav (Voice Cloner's output works,
//                                                  also with its Sound\Voice\<plugin>\ folders above them)
//       "faces": { "npcfmyvoice": "female" },      the lip face set per voice type: female, male or none (default:
//                                                  the voice type's sex from sf-mod-check voice-lines)
//       "spoken": { "npcfmyvoice/0001A2B3":        the words a line's recording says, for its lip file, when the
//                   "Eighteen thousand." },        subtitle differs ("18,000."); <master>/ first for a replaced line
//       "out": ".build/voice",                     where the voice step works and keeps the .wem and .ffxanim files
//       "wwiseProject": "Wwise/Starfield",         your own Wwise project (a .wproj or its folder); default: a copy of
//                                                  the Creation Kit's Tools\wwise\Starfield in out
//       "conversion": "Voice Conversion",          the Wwise conversion setting (default Voice Conversion)
//       "reuse": [ { "from": "Starfield.esm",      lines with no WAV copy that plugin's recording of the same voice
//                    "sources": ["C:/Mods/X"] } ], type and number (sources: optional folders or .ba2 files, looked in
//                                                  before --masters-dir and the game's Data); source may then be left out
//       "replace": ["HelperCrew.esm"]              masters whose lines get new recordings from WAVs in
//                                                  source\Sound\Voice\<master>\<voice type>\ (each must be a master)
//     },
//     "creations": {                               what the description command reads (leave out for the defaults)
//       "features": "FEATURES.md",                 the Markdown the Creations description is made from (default:
//                                                  FEATURES-{name}.md, else FEATURES.md, beside sfmod.json)
//       "drop": ["Building from source"],          headings (## or ###) left out with everything under them
//       "dropSentences": ["See the zip."]          sentences left out, as they read in the plain text (each once)
//     },
//     "bump": {                                    the other places the bump command changes the version in (leave out
//       "number": [1000, 100, 1],                  when unused); number: what each part counts in {number} (0.8.7 is 807)
//       "places": {                                file here -> pieces of its text, each there once, with {version} or
//         "README.md": ["Version: {version}"]      {number} where the version stands; any other { } is plain text
//       }
//     },
//     "kit": {                                     what the kit command puts in an upload folder (leave out when
//       "nexus": {                                unused), for nexus, creations or both; every key is optional
//         "texts": ["store/description.txt"],      store texts, copied byte for byte
//         "fields": ["store/page.md"],             page fields and upload steps, with {version}, {name}, {plugin} and
//                                                  {zip} filled in
//         "pictures": "store/pictures/nexus"       a folder of pictures; the paths may hold {name}, {plugin} (the
//       }                                          plugin in the zip) and {version}
//     },
//     "publicCopy": {                              what the public-copy command shares (leave out when unused)
//       "files": ["README.md", "Scripts/Source"],  the files and folders to copy (required)
//       "leaveOut": ["Scripts/Source/Draft.psc"],  what stays private inside those folders
//       "own": ["AGENTS.md"],                      what the public folder has of its own: never written
//       "ignored": ["release"],                    what is there but isn't published: never looked at
//       "words": "private-words.txt"               one private word per line; a shared file that holds one stops it
//     },
//     "art": {                                     the store pictures the art command makes (leave out when unused)
//       "font": "store/fonts/Title.ttf",           the title's font file (required for a title or a caption)
//       "textFont": "store/fonts/Text.ttf",        the subtitle's and captions' font file (default: font)
//       "out": "store/pictures",                   where they go, in a folder for each site
//       "accent": "#d98f40",                       the color of the rule, the subtitle and the tag
//       "tag": "MY MOD",                           a short name at the right of each caption bar
//       "pictures": [{                             one picture for each entry (required)
//         "size": "nexus-banner",                  the site's size (art --help lists them)
//         "file": "banner.png",                    its file name, .png or .jpg
//         "source": "store/shots/ship.png",        the snapshot
//         "crop": [0, 40, 2560],                   left, top and width in it; the height follows from the size
//         "cover": [[0, 0, 900, 26, "#101418"]],   rectangles to paint over in it: left, top, width, height, color
//         "title": {
//           "lines": ["MY MOD"], "subtitle": "OPENS DOORS",
//           "height": 72, "center": [990, 140],    a capital letter's height and the title's middle, in the picture
//           "bar": "right"                         darkens that side behind it: left, right, top, bottom or none
//         },
//         "caption": "The new door"                a caption bar along the bottom
//       }]
//     }
//   }
//
// Builder placeholders (in builder.args and in builder.command after the program): {data} the game's Data folder,
// {dist}, {scripts} the (first) script source folder, {stage}, {version}. Zip name and zip file name placeholders:
// {name}, {plugin} (without extension), {version}.
//
// Steps placeholders: the builder's, plus {name} and {plugin} (without extension).
//
// builder.command and steps run programs named in this file, so sfmod.json is trusted input, like the builder project
// itself: read a downloaded mod's sfmod.json (validate prints every command as a "runs:" line) before building it. A
// program with a / or \ in it is a path relative to this file's folder; a bare name is looked up on PATH. The working
// folder is this file's folder. A step command that exits non-zero stops plugin or pack, naming the command.
//
// A part's scripts compile into <stage>/parts/<part plugin without extension>/Scripts, with the part's source folders
// and then the top-level ones as imports, and pack makes "<part plugin without extension> - Main.ba2" from them. A
// part plugin can't share its name (without the extension) with the main plugin or another part, and a script can be
// in only one place (the top level or one part). plugin checks that the builder wrote every part plugin into dist, so
// parts can't be used with builder.prebuilt.
//
// An archives source folder must be inside the mod's folder and apart from dist, stage and creations-out; it may be
// filled by an afterPlugin step, so pack (not validate) checks that it is there and holds files, with the assets rules
// (no files at its top; no .psc, plugins, archives or zips). A ready archive (file) may sit anywhere; it is only read.
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SfModBuild;

/// <summary>One problem in an sfmod.json: the field (a JSON path such as builder.args[1]), what is wrong and the fix.</summary>
internal sealed record ProjectProblem(string Field, string Problem, string Fix, bool IsWarning = false)
{
    public string Format(string file) =>
        Common.OneLine($"{(IsWarning ? "WARNING" : "PROBLEM")}: {file}: {Field}: {Problem} Fix: {Fix}");
}

/// <summary>check.movedRefs: off, or on with the kind of build (Auto: the zip's name says).</summary>
internal enum MovedRefsMode { Off, Auto, Spike, Release }

/// <summary>A loaded sfmod.json with every path made absolute.</summary>
internal sealed class SfModProject
{
    public required string File { get; init; }
    public required string Folder { get; init; }
    public required string Name { get; init; }
    public required string Version { get; init; }
    /// <summary>The plugin file name, such as MyMod.esm.</summary>
    public required string Plugin { get; init; }
    public string PluginBase => Path.GetFileNameWithoutExtension(Plugin);
    public string Ba2Name => $"{PluginBase} - Main.ba2";
    public string XboxBa2Name => $"{PluginBase} - Main_xbox.ba2";
    public string PsBa2Name => $"{PluginBase} - Main_ps.ba2";
    public string TexturesBa2Name => $"{PluginBase} - Textures.ba2";
    public string XboxTexturesBa2Name => $"{PluginBase} - Textures_xbox.ba2";
    /// <summary>The PlayStation texture archive in the Creations set: a copy of the PC one (PS5 takes PC-format textures).</summary>
    public string PsTexturesBa2Name => $"{PluginBase} - Textures_ps.ba2";
    public ScriptsSection? Scripts { get; init; }
    public AssetsSection? Assets { get; init; }
    /// <summary>True when the build makes "&lt;plugin&gt; - Main.ba2": the mod has scripts or general loose files.</summary>
    public bool HasMainArchive => Scripts != null || Assets is { General.Count: > 0 } || Voice is { Files.Count: > 0 };
    /// <summary>True when Main holds sound or lip files (from the assets or the voice step), so it is packed uncompressed.</summary>
    public bool UncompressedMain => Assets is { UncompressedMain: true } || Voice is { Files.Count: > 0 };
    /// <summary>The voice section: new voice lines made from WAVs by the voice step, or null.</summary>
    public VoiceSection? Voice { get; init; }

    /// <summary>The voice section, with its paths made absolute.</summary>
    public sealed class VoiceSection
    {
        /// <summary>The WAV folder as given, or null when the section only reuses recordings.</summary>
        public string? Source { get; init; }
        /// <summary>voice.reuse: plugins whose recordings fill my lines that have no WAV, by voice type and number, in order.</summary>
        public IReadOnlyList<ReuseEntry> Reuse { get; init; } = Array.Empty<ReuseEntry>();
        /// <summary>voice.replace: masters whose lines get new recordings from WAVs under Sound\Voice\&lt;master&gt;.</summary>
        public IReadOnlyList<string> Replace { get; init; } = Array.Empty<string>();
        /// <summary>The voice step's own folder: work files, the Wwise project copy, and data\ (laid out like Data).</summary>
        public required string Out { get; init; }
        /// <summary>out\data: the .wem and .ffxanim files the voice step made, which pack puts in Main.</summary>
        public string Data => System.IO.Path.Combine(Out, "data");
        /// <summary>out\data-xbox: the Xbox (XboxCreation, WEM Opus) copy of every voice .wem, with "xbox" on.</summary>
        public string DataXbox => System.IO.Path.Combine(Out, "data-xbox");
        /// <summary>out\data-ps: the PlayStation (PS5Creation, WEM Opus) copy of every voice .wem, with "xbox" on.</summary>
        public string DataPs => System.IO.Path.Combine(Out, "data-ps");
        /// <summary>Face set per voice type (lower case): "female", "male" or "none".</summary>
        public required IReadOnlyDictionary<string, string> Faces { get; init; }
        /// <summary>voice.spoken: the words LipGenerator gets instead of the line's text, by line: "voicetype\FILENAME",
        /// or "master\voicetype\FILENAME" for a replaced line (see Voice.SpokenKey).</summary>
        public IReadOnlyDictionary<string, string> Spoken { get; init; } = new Dictionary<string, string>();
        /// <summary>The modder's own .wproj, or null to use a copy of the Creation Kit's project.</summary>
        public string? WwiseProject { get; init; }
        public required string Conversion { get; init; }
        /// <summary>The files in out\data when the project was loaded, for pack.</summary>
        public required IReadOnlyList<AssetFile> Files { get; init; }
    }

    /// <summary>One entry of voice.reuse: the plugin whose files are copied, and the extra places (folders laid out
    /// like Data, or .ba2 files) looked in before --masters-dir and the game's Data.</summary>
    public sealed record ReuseEntry(string From, IReadOnlyList<string> Sources);
    /// <summary>True when the build makes "&lt;plugin&gt; - Textures.ba2": the mod has loose .dds files.</summary>
    public bool HasTexturesArchive => Assets is { Textures.Count: > 0 };
    /// <summary>The archives pack puts in dist, in the order it makes them: Main and Textures from the scripts and
    /// assets, then the entries of the top-level archives list.</summary>
    public IEnumerable<string> ArchiveNames =>
        (HasMainArchive ? new[] { Ba2Name } : Array.Empty<string>()).Concat(HasTexturesArchive ? new[] { TexturesBa2Name } : Array.Empty<string>())
        .Concat(Parts.SelectMany(x => x.ArchiveNames))
        .Concat(Archives.Select(a => a.Name));
    /// <summary>parts: the other plugins the builder writes into dist, each with its own scripts or none.</summary>
    public IReadOnlyList<Part> Parts { get; init; } = Array.Empty<Part>();
    /// <summary>Every script source folder: the top-level ones and each part's (never emptied, never packed).</summary>
    public IEnumerable<string> AllScriptSources =>
        (Scripts?.Sources ?? Array.Empty<string>()).Concat(Parts.SelectMany(x => x.Scripts?.Sources ?? Array.Empty<string>()))
        .Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>One entry of parts: another plugin in dist and, optionally, its own scripts, which compile into
    /// &lt;stage&gt;/parts/&lt;plugin base&gt;/Scripts and are packed into "&lt;plugin base&gt; - Main.ba2", its own loose
    /// files (packed there and into "&lt;plugin base&gt; - Textures.ba2") and its own files for its zip.</summary>
    public sealed record Part(string Plugin, ScriptsSection? Scripts, string? ZipPart = null)
    {
        public string PluginBase => Path.GetFileNameWithoutExtension(Plugin);
        public string Ba2Name => $"{PluginBase} - Main.ba2";
        public string TexturesBa2Name => $"{PluginBase} - Textures.ba2";
        public string XboxBa2Name => $"{PluginBase} - Main_xbox.ba2";
        public string PsBa2Name => $"{PluginBase} - Main_ps.ba2";
        public string XboxTexturesBa2Name => $"{PluginBase} - Textures_xbox.ba2";
        public string PsTexturesBa2Name => $"{PluginBase} - Textures_ps.ba2";
        /// <summary>assets: the part's own loose files, or null.</summary>
        public AssetsSection? Assets { get; init; }
        /// <summary>files: what goes in the part's zip (its README, say): full path here, name inside the zip.</summary>
        public IReadOnlyList<(string Source, string NameInZip)> ZipFiles { get; init; } = Array.Empty<(string, string)>();
        public bool HasMainArchive => Scripts != null || Assets is { General.Count: > 0 };
        public bool HasTexturesArchive => Assets is { Textures.Count: > 0 };
        /// <summary>The archives pack makes for the part in dist.</summary>
        public IEnumerable<string> ArchiveNames =>
            (HasMainArchive ? new[] { Ba2Name } : Array.Empty<string>()).Concat(HasTexturesArchive ? new[] { TexturesBa2Name } : Array.Empty<string>());
        /// <summary>The part's stage folder (the archive's root): &lt;stage&gt;/parts/&lt;plugin base&gt;.</summary>
        public string StageIn(string stage) => System.IO.Path.Combine(stage, "parts", PluginBase);
    }
    /// <summary>True when each plugin's Creations set goes in a folder of its own, creationsOut/&lt;plugin base&gt;: with
    /// "xbox" on and a part that has archives. Each set is one upload, and sf-mod-check reads a folder with its
    /// subfolders as one Creation, so no set may hold another. Otherwise creationsOut is the one set.</summary>
    public bool CreationsSplit => Xbox && Parts.Any(x => x.ArchiveNames.Any());
    /// <summary>Where the set of the plugin with this base name (the main plugin's or a part's) goes.</summary>
    public string CreationsFolder(string pluginBase) => CreationsSplit ? System.IO.Path.Combine(CreationsOut, pluginBase) : CreationsOut;
    /// <summary>The base names of the plugins with a set, the main one first.</summary>
    public IEnumerable<string> CreationsSets => CreationsSplit ? Parts.Select(x => x.PluginBase).Prepend(PluginBase) : new[] { PluginBase };
    /// <summary>The top-level archives list: more archives pack makes in dist, each "&lt;plugin&gt; - &lt;suffix&gt;.ba2".</summary>
    public IReadOnlyList<ExtraArchive> Archives { get; init; } = Array.Empty<ExtraArchive>();

    /// <summary>One entry of the archives list: the archive's file name, and either the folder packed into it (with
    /// Archive2's compression and format) or a ready archive copied as it is.</summary>
    public sealed record ExtraArchive(string Name, string? Source, string? File, bool Uncompressed, bool Dds);
    /// <summary>builder.project: the .csproj run with dotnet run, or null when another kind of builder is used.</summary>
    public string? BuilderProject { get; init; }
    /// <summary>builder.command: the program (a full path when it was given as a path, else the bare name looked up
    /// on PATH) and its leading arguments, or null.</summary>
    public IReadOnlyList<string>? BuilderCommand { get; init; }
    /// <summary>builder.prebuilt: the full path of a ready plugin copied into dist, or null.</summary>
    public string? BuilderPrebuilt { get; init; }
    /// <summary>builder.args (empty with prebuilt).</summary>
    public required IReadOnlyList<string> BuilderArgs { get; init; }
    /// <summary>"project", "command" or "prebuilt".</summary>
    public string BuilderKind => BuilderProject != null ? "project" : BuilderCommand != null ? "command" : "prebuilt";
    /// <summary>The folders holding the builder (its project, its program when given as a path, or the ready plugin):
    /// never emptied and never packed.</summary>
    public IEnumerable<string> BuilderFolders =>
        BuilderProject != null ? new[] { Path.GetDirectoryName(BuilderProject)! }
        : BuilderCommand != null ? (Path.IsPathRooted(BuilderCommand[0]) ? new[] { Path.GetDirectoryName(BuilderCommand[0])! } : Array.Empty<string>())
        : new[] { Path.GetDirectoryName(BuilderPrebuilt!)! };
    /// <summary>steps.afterPlugin: commands run at the end of plugin, each the program (resolved like builder.command's)
    /// and its arguments with the placeholders still in.</summary>
    public IReadOnlyList<IReadOnlyList<string>> AfterPlugin { get; init; } = Array.Empty<IReadOnlyList<string>>();
    /// <summary>steps.afterPack: commands run at the end of pack.</summary>
    public IReadOnlyList<IReadOnlyList<string>> AfterPack { get; init; } = Array.Empty<IReadOnlyList<string>>();
    public required string Dist { get; init; }
    public required string Stage { get; init; }
    public bool Xbox { get; init; }
    public required string CreationsOut { get; init; }
    public required string ZipName { get; init; }
    public required string ZipFolder { get; init; }
    public string ZipPath => Path.Combine(ZipFolder, ZipName);
    /// <summary>zip.split (default true): with parts, one zip per plugin. False keeps every plugin in the one zip.</summary>
    public bool ZipSplit { get; init; } = true;
    /// <summary>Extra zip files in the order written: full path here, name inside the zip.</summary>
    public required IReadOnlyList<(string Source, string NameInZip)> ZipFiles { get; init; }
    /// <summary>zip.archives: the .ba2 files the builder itself writes into dist; they ship in the zip and aren't stray.</summary>
    public IReadOnlyList<string> ZipArchives { get; init; } = Array.Empty<string>();
    public string? Checker { get; init; }
    public bool CheckRequired { get; init; }
    public required IReadOnlyList<string> CheckArgs { get; init; }
    /// <summary>check.movedRefs: whether check compares the zip with an older build for moved persistent references,
    /// and as what kind of build.</summary>
    public MovedRefsMode CheckMovedRefs { get; init; }
    /// <summary>creations.features: the Markdown file the description command reads (full path), or null for the default
    /// (FEATURES-{name}.md, else FEATURES.md, beside sfmod.json).</summary>
    public string? CreationsFeatures { get; init; }
    /// <summary>creations.drop: headings left out of the Creations description with everything under them.</summary>
    public IReadOnlyList<string> CreationsDrop { get; init; } = Array.Empty<string>();
    /// <summary>creations.dropSentences: sentences left out of the Creations description, as they read in the plain text.</summary>
    public IReadOnlyList<string> CreationsDropSentences { get; init; } = Array.Empty<string>();

    /// <summary>bump.number: what each part of the version counts in {number}, highest first (empty when not given).</summary>
    public IReadOnlyList<int> BumpNumber { get; init; } = Array.Empty<int>();
    /// <summary>bump.places: each file (full path) the bump command changes, with the pieces of its text that hold the version.</summary>
    public IReadOnlyList<(string File, IReadOnlyList<string> Patterns)> BumpPlaces { get; init; } = Array.Empty<(string, IReadOnlyList<string>)>();

    /// <summary>kit: what an upload folder holds beside the mod's files, by site ("nexus", "creations").</summary>
    public IReadOnlyDictionary<string, KitSite> KitSites { get; init; } = new Dictionary<string, KitSite>();

    /// <summary>One site of kit: the paths as sfmod.json has them ({plugin} is known only with the zip).</summary>
    public sealed record KitSite(IReadOnlyList<string> Texts, IReadOnlyList<string> Fields, string? Pictures);

    /// <summary>publicCopy: what the public-copy command shares; null when sfmod.json has none.</summary>
    public ShareList? PublicCopy { get; init; }

    /// <summary>The publicCopy section: paths relative to the project's folder (and to the public one), and the words
    /// file's full path.</summary>
    public sealed record ShareList(IReadOnlyList<string> Files, IReadOnlyList<string> LeaveOut, IReadOnlyList<string> Own, IReadOnlyList<string> Ignored, string? Words);

    /// <summary>art: the store pictures the art command makes; null when sfmod.json has none.</summary>
    public ArtSection? Art { get; init; }

    /// <summary>The art section. Paths are full; colors are "#rrggbb".</summary>
    public sealed record ArtSection(string Out, string? Font, string? TextFont, string Accent, string? Tag, IReadOnlyList<ArtPicture> Pictures);

    /// <summary>One picture: Crop is left, top and width in the snapshot (null: as much of its middle as fits).</summary>
    public sealed record ArtPicture(ArtSize Size, string File, string Source, IReadOnlyList<int>? Crop, IReadOnlyList<(IReadOnlyList<int> Box, string Color)> Cover, ArtTitle? Title, string? Caption);

    /// <summary>A picture's title: Height is a capital letter's; Center is null for the middle of the visible area.</summary>
    public sealed record ArtTitle(IReadOnlyList<string> Lines, string? Subtitle, int Height, IReadOnlyList<int>? Center, string Bar);

    /// <summary>True for a version sfmod.json takes: up to four numbers with dots.</summary>
    public static bool IsVersion(string text) => Regex.IsMatch(text, @"^[0-9]+(\.[0-9]+){0,3}\z");

    public sealed class ScriptsSection
    {
        public required IReadOnlyList<string> Sources { get; init; }
        public required IReadOnlyList<string> Namespaces { get; init; }
        /// <summary>Explicit scripts as "Namespace\Name" (no .psc); empty when the namespaces' folders are used.</summary>
        public required IReadOnlyList<string> Files { get; init; }
        /// <summary>Whether the compiler gets -optimize (scripts.optimize, default true).</summary>
        public bool Optimize { get; init; } = true;
    }

    /// <summary>One loose file: its full path here and its path inside the archive (relative to the assets folder,
    /// with the system's separator), such as Meshes\MyMod\Box.nif.</summary>
    public sealed record AssetFile(string Full, string Relative);

    /// <summary>The mod's loose files, read from the assets folder when the project is loaded.</summary>
    public sealed class AssetsSection
    {
        public required string Source { get; init; }
        /// <summary>The folder of Xbox-format textures, or null to pack the PC textures into the _xbox archive too.</summary>
        public string? XboxTextures { get; init; }
        /// <summary>Everything that isn't a .dds, for "&lt;plugin&gt; - Main.ba2", sorted by path.</summary>
        public required IReadOnlyList<AssetFile> General { get; init; }
        /// <summary>The .dds files, for "&lt;plugin&gt; - Textures.ba2", sorted by path.</summary>
        public required IReadOnlyList<AssetFile> Textures { get; init; }
        /// <summary>The .dds files from XboxTextures (empty when it isn't given).</summary>
        public required IReadOnlyList<AssetFile> XboxTextureFiles { get; init; }
        /// <summary>compression "none" (a part's assets only): Main is packed with -compression=None whatever it holds.</summary>
        public bool Stored { get; init; }
        /// <summary>True when Main holds a .wem or .ffxanim: those play silent when stored compressed, so Main is
        /// packed with -compression=None.</summary>
        public bool UncompressedMain => General.Any(f => Uncompressed(f.Relative));
        public static bool Uncompressed(string path) =>
            path.EndsWith(".wem", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".ffxanim", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Two loose files whose paths differ only in case: the words validate and pack both use.</summary>
    public static string CaseTwinProblem(string field, string file, string other) =>
        $"{file} and {other} in {field} differ only in case, so they would be one file in the archive (the game and Windows don't tell them apart).";
    public const string CaseTwinFix = "keep one of them and delete or rename the other.";

    public const string FileName = "sfmod.json";

    /// <summary>Null when the folder and its subfolders can be listed, else why not (a locked or permission-denied folder).</summary>
    static string? Unreadable(string folder)
    {
        try
        {
            foreach (var _ in Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)) { }
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
    }

    static readonly string[] TopFields = { "$schema", "name", "version", "plugin", "scripts", "builder", "steps", "dist", "stage", "xbox", "creationsOut", "assets", "archives", "parts", "zip", "check", "voice", "creations", "bump", "kit", "publicCopy", "art" };
    static readonly string[] ArtFields = { "font", "textFont", "out", "accent", "tag", "pictures" };
    static readonly string[] ArtPictureFields = { "size", "file", "source", "crop", "cover", "title", "caption" };
    static readonly string[] ArtTitleFields = { "lines", "subtitle", "height", "center", "bar" };
    static readonly string[] ArtBars = { "left", "right", "top", "bottom", "none" };
    static readonly string[] PublicCopyFields = { "files", "leaveOut", "own", "ignored", "words" };
    static readonly string[] KitFields = { "nexus", "creations" };
    static readonly string[] KitSiteFields = { "texts", "fields", "pictures" };
    static readonly string[] BumpFields = { "number", "places" };
    static readonly string[] CreationsFields = { "features", "drop", "dropSentences" };
    static readonly string[] VoiceFields = { "source", "faces", "out", "wwiseProject", "conversion", "reuse", "replace", "spoken" };
    static readonly string[] ReuseFields = { "from", "sources" };
    public static readonly string[] FaceKinds = { "female", "male", "none" };
    static readonly string[] PartFields = { "plugin", "scripts", "zipPart", "files", "assets" };
    static readonly string[] PartAssetsFields = { "source", "compression" };
    static readonly string[] ArchiveFields = { "suffix", "source", "file", "compression", "format" };
    static readonly string[] StepsFields = { "afterPlugin", "afterPack" };
    public static readonly string[] StepPlaceholders = { "data", "dist", "scripts", "stage", "version", "name", "plugin" };
    static readonly string[] AssetsFields = { "source", "xboxTextures" };
    // Never packed into an archive: plugins and archives belong at the top of the zip, Papyrus source never ships.
    public static readonly string[] RefusedAssetExtensions = { ".psc", ".esm", ".esp", ".esl", ".ba2", ".zip", ".7z", ".rar" };
    // Artists' source formats the game doesn't read; packed anyway, with a warning, in case the modder means it.
    static readonly string[] SourceArtExtensions = { ".tif", ".tiff", ".fbx", ".wav", ".psd", ".blend", ".png", ".tga", ".jpg", ".jpeg", ".xcf", ".spp" };
    // Left out without a word: system clutter and dot files such as .gitkeep.
    public static readonly string[] SkippedAssetNames ={ "Thumbs.db", "desktop.ini" };
    static readonly string[] ScriptsFields = { "source", "namespaces", "files", "optimize" };
    static readonly string[] BuilderFields = { "project", "command", "prebuilt", "args" };
    static readonly string[] ZipFields = { "name", "folder", "files", "archives", "split" };
    static readonly string[] CheckFields = { "checker", "required", "args", "movedRefs" };
    public static readonly string[] BuilderPlaceholders = { "data", "dist", "scripts", "stage", "version" };
    public static readonly string[] ZipPlaceholders = { "name", "plugin", "version" };
    static readonly string[] PluginExtensions = { ".esm", ".esp", ".esl" };
    // Starfield drops a plugin from Plugins.txt when its name ends in an official plugin's name.
    static readonly string[] OfficialEndings = { "Starfield", "Constellation", "OldMars", "ShatteredSpace" };
    // Official Creations' plugins (SFBGS003.esm and so on): a mod must never take one of these names.
    static readonly System.Text.RegularExpressions.Regex SfbgsName =
        new(@"^SFBGS[0-9A-Fa-f]{3}$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    static readonly System.Text.RegularExpressions.Regex SfbgsEnding =
        new(@".SFBGS[0-9A-Fa-f]{3}$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>Reads and checks an sfmod.json. Returns null when it has a PROBLEM; problems (and warnings) are
    /// listed either way.</summary>
    public static SfModProject? Load(string file, List<ProjectProblem> problems)
    {
        var full = Path.GetFullPath(file);
        if (Directory.Exists(full)) full = Path.Combine(full, FileName);
        Log.Write($"project file: {full}");
        if (!System.IO.File.Exists(full))
        {
            problems.Add(new("(file)", $"there is no {Path.GetFileName(full)} at {Path.GetDirectoryName(full)}.",
                $"run the command in the mod's folder, give the path to its {FileName}, or make one (dotnet new sfmod makes a starter project)."));
            return null;
        }
        string text;
        try { text = System.IO.File.ReadAllText(full); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problems.Add(new("(file)", $"it can't be read ({e.Message}).", "check that the file isn't open elsewhere and that this account can read it."));
            return null;
        }
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException e)
        {
            var where = e.LineNumber is { } l ? $" at line {l + 1}, column {(e.BytePositionInLine ?? 0) + 1}" : "";
            problems.Add(new("(file)", $"it isn't valid JSON{where}: {FirstSentence(e.Message)}",
                "look for a missing comma, quote or bracket just before that spot. Backslashes in paths must be doubled (\\\\) or written as /."));
            return null;
        }
        using (doc)
        {
            var r = new Reader(Path.GetDirectoryName(full)!, problems);
            var p = r.Project(doc.RootElement, full);
            var errors = problems.Count(x => !x.IsWarning);
            Log.Write($"project file read: {errors} problem(s), {problems.Count - errors} warning(s)");
            return errors == 0 ? p : null;
        }
    }

    static string FirstSentence(string message)
    {
        var i = message.IndexOf(". ", StringComparison.Ordinal);
        return i > 0 ? message[..(i + 1)] : message;
    }

    /// <summary>Puts values into a template such as "{name}-{version}.zip". Unknown placeholders are left as they are
    /// (the loader has already refused them).</summary>
    public static string Expand(string template, IReadOnlyDictionary<string, string> values) =>
        Regex.Replace(template, @"\{([A-Za-z]+)\}", m => values.TryGetValue(m.Groups[1].Value, out var v) ? v : m.Value);

    sealed class Reader
    {
        readonly string folder;
        readonly List<ProjectProblem> problems;
        public Reader(string folder, List<ProjectProblem> problems) { this.folder = folder; this.problems = problems; }

        void Error(string field, string problem, string fix) => problems.Add(new(field, problem, fix));
        void Warn(string field, string problem, string fix) => problems.Add(new(field, problem, fix, IsWarning: true));

        public SfModProject? Project(JsonElement root, string file)
        {
            if (root.ValueKind != JsonValueKind.Object)
            {
                Error("(file)", $"it holds a JSON {Kind(root)}, not an object.", "wrap the settings in { }, for example { \"plugin\": \"MyMod.esm\", ... }.");
                return null;
            }
            Fields(root, "", TopFields);

            var plugin = String(root, "plugin", required: true, example: "\"MyMod.esm\"");
            if (plugin != null) plugin = CheckPlugin(plugin);
            var name = String(root, "name", required: false, example: "\"MyMod\"");
            if (name != null && (!GoodFileName(name) || name.Contains('/') || name.Contains('\\')))
                Error("name", $"\"{name}\" can't be part of a file name (it has / \\ : * ? \" < > | or is empty).", "use letters, digits, dashes and dots, for example \"MyMod\".");
            name ??= plugin != null ? Path.GetFileNameWithoutExtension(plugin) : null;

            var version = String(root, "version", required: true, example: "\"0.1.0\"");
            if (version != null && !IsVersion(version))
                Error("version", $"\"{version}\" isn't a version made of numbers and dots.", "write it like \"0.1.0\" or \"1.2\" (up to four numbers).");

            var scripts = Scripts(root);
            var builder = Builder(root);
            var steps = Steps(root, scripts != null);
            var dist = Folder(root, "dist", "dist");
            var stage = Folder(root, "stage", Path.Combine(".build", "stage"));
            if (dist != null && stage != null && SamePath(dist, stage))
                Error("stage", "it is the same folder as dist.", "use separate folders, for example \"dist\" and \".build/stage\" (stage is emptied on every build).");
            if (stage != null && SamePath(stage, folder))
                Error("stage", "it is the mod's own folder, which every build empties.", "use a folder of its own, for example \".build/stage\".");
            if (dist != null && SamePath(dist, folder))
                Error("dist", "it is the mod's own folder.", "use a folder of its own, for example \"dist\".");
            var xbox = Bool(root, "xbox", false);
            var creationsOut = Folder(root, "creationsOut", "creations-out");
            if (creationsOut != null && SamePath(creationsOut, folder))
                Error("creationsOut", "it is the mod's own folder, where pack deletes the files earlier builds made when xbox is on.","use a folder of its own, for example \"creations-out\".");
            var parts = Parts(root, plugin, name, version, scripts, builder?.Prebuilt != null);
            // The tool empties stage and deletes its own earlier files in dist and creations-out before writing, so
            // these three must be folders of their own inside the mod's folder.
            foreach (var (field, path) in new[] { ("dist", dist), ("stage", stage), ("creationsOut", creationsOut) })
                if (path != null && !SamePath(path, folder) && !IsUnder(path, folder))
                    Error(field, $"{path} isn't inside the mod's folder {folder}, and every build {(field == "stage" ? "empties it" : "deletes the files earlier builds made there")}.",
                        $"give a folder inside the mod's folder, relative to sfmod.json, for example \"{(field == "stage" ? ".build/stage" : field == "dist" ? "dist" : "creations-out")}\".");
            // a builder file inside an output folder could be deleted or refused before it is used
            var programs = new List<(string Field, string? File)>();
            if (builder != null)
                programs.AddRange(new[] { ("builder.command[0]", builder.Command is { } c && Path.IsPathRooted(c[0]) ? c[0] : null), ("builder.prebuilt", builder.Prebuilt) });
            if (steps is { } st)
                foreach (var (list, commands) in new[] { ("afterPlugin", st.AfterPlugin), ("afterPack", st.AfterPack) })
                    for (var i = 0; i < commands.Count; i++)
                        if (Path.IsPathRooted(commands[i][0])) programs.Add(($"steps.{list}[{i}][0]", commands[i][0]));
            foreach (var (bField, bFile) in programs)
                if (bFile != null)
                    foreach (var (field, path) in new[] { ("dist", dist), ("stage", stage), ("creationsOut", creationsOut) })
                        if (path != null && IsUnder(bFile, path))
                            Error(bField, $"{bFile} is inside {field} ({path}), {Clears(field)}.",
                                "keep it in a folder of its own, outside dist, stage and creations-out.");
            var assetsOk = true;
            AssetsSection? assets = null;
            var keep = new List<(string, string)>();
            var hold = new List<(string, string)>();
            if (dist != null && stage != null && creationsOut != null)
            {
                keep.AddRange(new[] { ("dist", dist), ("stage", stage), ("creationsOut", creationsOut) });
                if (builder?.Project != null) hold.Add(("the builder", Path.GetDirectoryName(builder.Project)!));
                if (builder?.Command is { } cmd && Path.IsPathRooted(cmd[0])) hold.Add(("the builder program", cmd[0]));
                if (builder?.Prebuilt != null) hold.Add(("the prebuilt plugin", builder.Prebuilt));
                hold.AddRange(programs.Where(x => x.Field.StartsWith("steps.", StringComparison.Ordinal)).Select(x => ("a steps program", x.File!)));
                if (scripts != null) hold.AddRange(scripts.Sources.Select(s => ("a script source folder", s)));
                if (parts != null)
                    hold.AddRange(parts.SelectMany(x => x.Scripts?.Sources ?? Array.Empty<string>()).Select(s => ("a part's script source folder", s)));
                assets = Assets(root, xbox, keep, hold, out assetsOk);
            }
            var packed = new List<(string, string)>();
            if (assets?.Source != null) packed.Add(("assets.source", assets.Source));
            if (assets?.XboxTextures != null) packed.Add(("assets.xboxTextures", assets.XboxTextures));
            var voiceOk = true;
            VoiceSection? voice = null;
            if (dist != null && stage != null && creationsOut != null)
                voice = Voice(root, plugin, xbox, assets?.General.Any(f => SfModBuild.Voice.IsVoiceWem(f.Relative)) == true,
                    new List<(string, string)> { ("dist", dist), ("stage", stage), ("creationsOut", creationsOut) }, packed, out voiceOk);
            if (voice != null) packed.Add(("voice.out", voice.Out));
            var extra = Archives(root, plugin, xbox, scripts != null || assets is { General.Count: > 0 } || voice != null, assets is { Textures.Count: > 0 },
                dist, stage, creationsOut, packed);
            if (parts != null && keep.Count > 0) parts = PartAssets(root, parts, xbox, keep, hold, packed);
            // the WAV folder must not overlap a folder a build empties (dist, stage, creationsOut) or one pack ships as it
            // is (assets.source, assets.xboxTextures, an archives source), either way round: the WAVs would be deleted
            // or shipped. voice.out is checked in Voice().
            if (voice?.Source != null)
                foreach (var (field, path) in new List<(string, string)> { ("dist", dist!), ("stage", stage!), ("creationsOut", creationsOut!) }.Concat(packed))
                    if (field != "voice.out" && (SamePath(voice.Source, path) || IsUnder(voice.Source, path) || IsUnder(path, voice.Source)))
                    {
                        Error("voice.source", $"{voice.Source} is, holds or is inside {field} ({path}), which a build empties or packs as it is, so the WAVs could be deleted or shipped.", "keep the WAVs in a folder of their own, apart from the others, for example \"Voice\".");
                        break;
                    }
            var (zipName, zipFolder, zipFiles, zipArchives) = Zip(root, name, plugin, version);
            // creationsOut inside dist: the next build's plugin step empties dist and would delete the user's files there
            if (creationsOut != null && dist != null && (SamePath(creationsOut, dist) || IsUnder(creationsOut, dist)))
                Error("creationsOut", $"it is {(SamePath(creationsOut, dist) ? "the same folder as" : "inside")} dist ({dist}), which the plugin step empties on every build, files you added included.", "use a folder of its own, for example \"creations-out\".");
            // dist or creationsOut inside stage: every build empties stage (compile refuses it too), so say it here
            foreach (var (field, path) in new[] { ("dist", dist), ("creationsOut", creationsOut) })
                if (path != null && stage != null && IsUnder(path, stage))
                    Error(field, $"it is inside stage ({stage}), which every build empties, so the files made there would be deleted.", $"use a folder of its own outside stage, for example \"{(field == "dist" ? "dist" : "creations-out")}\".");
            // zip.folder in stage: every build empties stage and the zips would go with it
            if (zipFolder != null && stage != null && (SamePath(zipFolder, stage) || IsUnder(zipFolder, stage)))
                Error("zip.folder", $"it is {(SamePath(zipFolder, stage) ? "the same folder as" : "inside")} stage ({stage}), which every build empties.", "use a folder outside stage, for example the mod's own folder (the default); a folder inside dist is allowed.");
            var zipSplit = true;
            if (root.TryGetProperty("zip", out var zsec) && zsec.ValueKind == JsonValueKind.Object && zsec.TryGetProperty("split", out var zs) && zs.ValueKind != JsonValueKind.Null)
            {
                if (zs.ValueKind is JsonValueKind.True or JsonValueKind.False) zipSplit = zs.GetBoolean();
                else Error("zip.split", $"it is a {Kind(zs)}, not true or false.", "write true (one zip per plugin, the default) or false (every plugin in one zip).");
            }
            var (checker, checkRequired, checkArgs, movedRefs) = Check(root);
            var (featuresFile, creationsDrop, creationsDropSentences) = Creations(root);
            var (bumpNumber, bumpPlaces) = Bump(root);
            var kitSites = Kit(root);
            var share = PublicCopy(root);
            var art = Art(root);

            if (plugin == null || name == null || version == null || builder == null || steps == null || dist == null
                || stage == null || creationsOut == null || parts == null || !assetsOk || !voiceOk || extra == null || zipName == null || zipFolder == null || zipFiles == null || zipArchives == null || checkArgs == null)
                return null;
            var p = new SfModProject
            {
                File = file, Folder = folder, Name = name, Version = version, Plugin = plugin, Scripts = scripts, Assets = assets,
                BuilderProject = builder.Project, BuilderCommand = builder.Command, BuilderPrebuilt = builder.Prebuilt,
                BuilderArgs = builder.Args, AfterPlugin = steps.Value.AfterPlugin, AfterPack = steps.Value.AfterPack, Dist = dist, Stage = stage, Xbox = xbox,
                CreationsOut = creationsOut, Parts = parts, Archives = extra, ZipName = zipName, ZipFolder = zipFolder, ZipFiles = zipFiles, ZipArchives = zipArchives,
                Checker = checker, CheckRequired = checkRequired, CheckArgs = checkArgs, CheckMovedRefs = movedRefs, ZipSplit = zipSplit, Voice = voice,
                CreationsFeatures = featuresFile, CreationsDrop = creationsDrop, CreationsDropSentences = creationsDropSentences,
                BumpNumber = bumpNumber, BumpPlaces = bumpPlaces, KitSites = kitSites, PublicCopy = share, Art = art,
            };
            // pack leaves the folder that holds zip.folder out when it looks for the user's files in creations-out, and it
            // writes each plugin's own Creations set into a folder there
            if (p.CreationsSplit)
                foreach (var set in parts.Select(x => (x.Plugin, x.PluginBase)).Prepend((p.Plugin, p.PluginBase)))
                    if (p.CreationsFolder(set.PluginBase) is var own && (SamePath(zipFolder, own) || IsUnder(zipFolder, own)))
                        Error("zip.folder", $"it is {(SamePath(zipFolder, own) ? "" : "inside ")}{own}, where pack makes the Creations set of {set.Plugin}.", "use a folder outside creationsOut, for example the mod's own folder (the default); creationsOut itself is allowed too.");
            foreach (var a in zipArchives)
                if (extra.Any(x => string.Equals(x.Name, a, StringComparison.OrdinalIgnoreCase)))
                    Error("zip.archives", $"\"{a}\" is also in the archives list, which pack makes.", "list it in one place only: in archives when pack makes or copies it, in zip.archives when your builder writes it.");
            // a part's archive may not take a name another archive of this build has
            var otherArchives = new[] { p.Ba2Name, p.TexturesBa2Name, p.XboxBa2Name, p.XboxTexturesBa2Name, p.PsBa2Name, p.PsTexturesBa2Name }
                .Concat(extra.Select(x => x.Name)).Concat(zipArchives).ToList();
            for (var i = 0; i < parts.Count; i++)
                foreach (var a in parts[i].ArchiveNames.Where(a => otherArchives.Contains(a, StringComparer.OrdinalIgnoreCase)))
                    Error($"parts[{i}].plugin", $"its archive \"{a}\" has the name of another archive of this build.", "give the part plugin another name, or rename the other archive's suffix.");
            // archives are refused per entry above, so only the plugins' names are left to check
            var given = zipFiles.Select(f => (Field: "zip.files", f.Item2)).Concat(parts.SelectMany((x, i) => x.ZipFiles.Select(f => (Field: $"parts[{i}].files", f.NameInZip)))).ToList();
            foreach (var (field, inZip) in given)
                if (string.Equals(inZip, p.Plugin, StringComparison.OrdinalIgnoreCase) || parts.Any(x => string.Equals(inZip, x.Plugin, StringComparison.OrdinalIgnoreCase)))
                    Error(field, $"\"{inZip}\" is a name the build itself puts in the zip (the plugin and its archives come from dist).", $"leave the plugin and the archives out of {field}.");
            // README-{name}.md copied from zip.files into a part's files is the main zip's README again
            foreach (var same in given.GroupBy(x => x.Item2, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            {
                var (first, last) = (same.First().Field, same.Last().Field);
                const string fix = "give each file its own name, for example \"README-{plugin}.md\" ({plugin} is the part's own plugin name in a part's files).";
                if (SfModBuild.Zip.Splits(p))
                    Warn(last, $"\"{same.Key}\" is also in {first}, so two of the zips hold a file of that name and, with both installed, one replaces the other.", fix);
                else Error(last, $"\"{same.Key}\" is also in {first}, and zip.split is false, so two files would have one name in the zip.", fix);
            }
            // all four of pack's names are refused, made by this build or not: pack deletes the PC ones from dist as
            // old leftovers and writes the Xbox ones into creations-out over whatever is there
            var packNames = new[] { p.Ba2Name, p.TexturesBa2Name, p.XboxBa2Name, p.XboxTexturesBa2Name, p.PsBa2Name, p.PsTexturesBa2Name };
            foreach (var a in zipArchives)
                if (packNames.Contains(a, StringComparer.OrdinalIgnoreCase))
                    Error("zip.archives", $"\"{a}\" is a name that sf-mod-build pack uses for its own archives.", "give your builder's archive another name (for example \"MyMod - Extra.ba2\"), and list only archives your builder writes.");
            // the Creations set needs an Xbox build of every archive, and pack can make one only of its own archives
            if (xbox && zipArchives.Count > 0)
                Error("zip.archives", "it can't be used with \"xbox\": true, because pack can't make the Xbox copies of archives your builder writes, so the Creations set would lack them.",
                    "leave \"xbox\" off for this mod, or have pack make the archives instead (put the files in assets.source and leave zip.archives out).");
            // one zip per plugin: the same refusals zip makes, so validate reports them before a build
            if (SfModBuild.Zip.Splits(p))
            {
                for (var i = 0; i < parts.Count; i++)
                    if (SfModBuild.Zip.PartZipPath(p, parts[i]) == null)
                        Error($"parts[{i}].plugin", $"the part {parts[i].Plugin} has no letters or digits to name its zip with.", "set \"zipPart\" on it, for example \"zipPart\": \"Patch\".");
                if (SfModBuild.Zip.SharedZipName(p) is { } shared)
                    Error("parts", $"two zips would both be \"{shared}\".", "set \"zipPart\" on one of the parts, or change zip.name.");
                foreach (var a in zipArchives)
                    if (SfModBuild.Zip.ArchiveOwner(p, a) == null)
                        Error("zip.archives", $"zip can't tell which plugin owns the archive \"{a}\": no plugin's name followed by \" - \" starts it.",
                            $"name it \"<plugin> - <suffix>.ba2\", for example \"{p.PluginBase} - Extra.ba2\", so it goes with that plugin, or set \"split\": false.");
            }
            return p;
        }

        /// <summary>parts: the other plugins the builder writes into dist, each with optional scripts of its own (the
        /// source defaults to the top-level source folders) and files for its zip. Empty when left out; null when it
        /// has a PROBLEM. <see cref="PartAssets"/> reads their assets, once every other packed folder is known.</summary>
        List<SfModProject.Part>? Parts(JsonElement root, string? plugin, string? modName, string? version, SfModProject.ScriptsSection? scripts, bool prebuilt)
        {
            var list = new List<SfModProject.Part>();
            if (!root.TryGetProperty("parts", out var l) || l.ValueKind == JsonValueKind.Null) return list;
            const string example = "[ { \"plugin\": \"MyMod-Extra.esm\", \"scripts\": { \"namespaces\": [\"MYMX\"] } } ]";
            if (l.ValueKind != JsonValueKind.Array)
            {
                Error("parts", $"it is a {Kind(l)}, not a list.", $"write it as a list of plugins, for example \"parts\": {example}.");
                return null;
            }
            var before = problems.Count(x => !x.IsWarning);
            if (prebuilt && l.GetArrayLength() > 0)
                Error("parts", "a prebuilt plugin copies only the one plugin, so the part plugins would never be in dist.",
                    "use \"command\" with a program that writes every plugin into dist (it may only copy them), or leave parts out.");
            // the stems are compared, because a plugin's archive is named after its stem: MyMod.esm and MyMod.esp share one
            var stems = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (plugin != null) stems[Path.GetFileNameWithoutExtension(plugin)] = "the main plugin";
            var owner = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in Compile.ScriptList(scripts)) owner[x.Name] = "the top-level scripts";
            var i = 0;
            foreach (var e in l.EnumerateArray())
            {
                var at = $"parts[{i++}]";
                if (e.ValueKind != JsonValueKind.Object)
                {
                    Error(at, $"it is a {Kind(e)}, not an object.", $"write each part as an object, for example {example}.");
                    continue;
                }
                Fields(e, at + ".", PartFields);
                var name = String(e, "plugin", required: true, example: "\"MyMod-Extra.esm\"", field: at + ".plugin");
                if (name != null) name = CheckPlugin(name, at + ".plugin");
                if (name != null && stems.TryGetValue(Path.GetFileNameWithoutExtension(name), out var clash))
                {
                    Error(at + ".plugin", $"\"{name}\" has the same name as {clash} (without the extension), so the two would share one archive name.", "give each plugin a name of its own, for example \"MyMod-Extra.esm\".");
                    name = null;
                }
                if (name != null) stems[Path.GetFileNameWithoutExtension(name)] = $"{at}.plugin";
                var own = Scripts(e, at + ".scripts", scripts?.Sources, scripts?.Optimize ?? true);
                if (own != null)
                {
                    foreach (var x in Compile.ScriptList(own))
                        if (owner.TryGetValue(x.Name, out var first))
                            Error(at + ".scripts", $"the script {x.Name} is also in {first}, so two archives would hold it and whichever loaded last would win.", "list each script in one place only.");
                        else owner[x.Name] = at + ".scripts";
                }
                string? zipPart = null;
                if (e.TryGetProperty("zipPart", out var zp) && zp.ValueKind != JsonValueKind.Null)
                {
                    zipPart = String(e, "zipPart", false, "\"Patch\"", at + ".zipPart");
                    if (zipPart != null && (zipPart.Length == 0 || !zipPart.All(char.IsAsciiLetterOrDigit)))
                    {
                        Error(at + ".zipPart", $"\"{zipPart}\" isn't letters and digits only.", "give the word that goes in the part's zip name, such as \"Patch\" (letters and digits only, no spaces), or leave zipPart out.");
                        zipPart = null;
                    }
                }
                List<(string, string)>? files = null;
                if (e.TryGetProperty("files", out var pf) && pf.ValueKind != JsonValueKind.Null)
                    files = FilesForZip(pf, at + ".files", ZipValues(modName, name, version));
                if (name != null) list.Add(new SfModProject.Part(name, own, zipPart) { ZipFiles = files ?? new() });
            }
            return problems.Count(x => !x.IsWarning) == before ? list : null;
        }

        /// <summary>The parts with their assets sections read, by the rules of the top-level one; each folder must also
        /// be apart from every other packed folder. Null when one has a PROBLEM.</summary>
        List<SfModProject.Part>? PartAssets(JsonElement root, List<SfModProject.Part> parts, bool xbox, List<(string Name, string Path)> outputs, List<(string What, string Path)> mustNotHold,
            List<(string Field, string Path)> packed)
        {
            var before = problems.Count(x => !x.IsWarning);
            var list = new List<SfModProject.Part>();
            foreach (var part in parts)
            {
                var sf = $"parts[{list.Count}].assets";
                // parts holds every entry of the list, in order (one with a PROBLEM leaves no list)
                var assets = Assets(root.GetProperty("parts")[list.Count], xbox, outputs, mustNotHold, out _, sf, PartAssetsFields);
                list.Add(part with { Assets = assets });
                if (assets == null) continue;
                foreach (var (field, path) in packed)
                    if (SamePath(assets.Source, path) || IsUnder(assets.Source, path) || IsUnder(path, assets.Source))
                    {
                        Error(sf + ".source", $"{assets.Source} is, holds or is inside {field} ({path}), which is packed into another archive, so the same files would ship twice.",
                            "keep the part's files in a folder of their own, beside the others, for example \"Assets-Extra\".");
                        break;
                    }
                packed.Add((sf + ".source", assets.Source));
            }
            return problems.Count(x => !x.IsWarning) == before ? list : null;
        }

        /// <summary>The top-level archives list: more archives pack makes in dist. A source folder is only checked for
        /// where it is (an afterPlugin step may fill it; pack checks its files); a file must exist now. Empty when left
        /// out; null when it has a PROBLEM.</summary>
        List<SfModProject.ExtraArchive>? Archives(JsonElement root, string? plugin, bool xbox, bool hasMain, bool hasTextures, string? dist, string? stage, string? creationsOut,
            List<(string Field, string Path)> packed)
        {
            // packed: folders already packed into an archive (assets.source, assets.xboxTextures and, as the list is
            // read, each earlier entry's source); a source that is, holds or is inside one would ship files twice
            var list = new List<SfModProject.ExtraArchive>();
            if (!root.TryGetProperty("archives", out var l) || l.ValueKind == JsonValueKind.Null) return list;
            const string example = "[ { \"suffix\": \"Voices\", \"source\": \"Voices\", \"compression\": \"none\" } ]";
            if (l.ValueKind != JsonValueKind.Array)
            {
                Error("archives", $"it is a {Kind(l)}, not a list.", $"write it as a list of archives, for example \"archives\": {example}.");
                return null;
            }
            var before = problems.Count(x => !x.IsWarning);
            if (xbox && l.GetArrayLength() > 0)
                Error("archives", "it can't be used with \"xbox\": true in this version: pack can't make a correct Xbox copy of these archives (a PC .wem plays silent on Xbox, and a copied archive has no Xbox copy), so the Creations set would lack them.",
                    "leave \"xbox\" off for this mod, or put the files in assets.source so pack makes Main and Textures for both platforms.");
            var stem = plugin != null ? Path.GetFileNameWithoutExtension(plugin) : null;
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var i = 0;
            foreach (var e in l.EnumerateArray())
            {
                var at = $"archives[{i++}]";
                if (e.ValueKind != JsonValueKind.Object)
                {
                    Error(at, $"it is a {Kind(e)}, not an object.", $"write each archive as an object, for example {example}.");
                    continue;
                }
                Fields(e, at + ".", ArchiveFields);
                var suffix = String(e, "suffix", required: true, example: "\"Voices\"", field: at + ".suffix");
                if (suffix != null)
                {
                    if (!GoodFileName(suffix) || suffix.Contains('/') || suffix.Contains('\\') || suffix.EndsWith(".ba2", StringComparison.OrdinalIgnoreCase))
                    {
                        Error(at + ".suffix", $"\"{suffix}\" can't be the end of an archive name (it has / \\ : * ? \" < > |, spaces at an end, or .ba2).", "give only the word after \"<plugin> - \", for example \"Voices\" (the archive is then \"MyMod - Voices.ba2\").");
                        suffix = null;
                    }
                    else if (suffix.Equals("Main", StringComparison.OrdinalIgnoreCase) || suffix.Equals("Textures", StringComparison.OrdinalIgnoreCase))
                    {
                        var main = suffix.Equals("Main", StringComparison.OrdinalIgnoreCase);
                        suffix = main ? "Main" : "Textures";
                        if (main ? hasMain : hasTextures)
                        {
                            Error(at + ".suffix", main ? "pack already makes \"<plugin> - Main.ba2\" from the scripts, the general loose files and the voice files."
                                : "pack already makes \"<plugin> - Textures.ba2\" from the .dds files in assets.source.",
                                "give the archive another suffix, or move its files into assets.source and remove this entry.");
                            suffix = null;
                        }
                    }
                    else if (suffix.Equals("Main_xbox", StringComparison.OrdinalIgnoreCase) || suffix.Equals("Textures_xbox", StringComparison.OrdinalIgnoreCase))
                    {
                        Error(at + ".suffix", $"\"{suffix}\" is the name pack uses for its own Xbox archives.", "give the archive another suffix, for example \"Voices\".");
                        suffix = null;
                    }
                }
                string? name = suffix != null && stem != null ? $"{stem} - {suffix}.ba2" : null;
                if (name != null && !taken.Add(name))
                {
                    Error(at + ".suffix", $"\"{name}\" is in the archives list twice.", "give each archive its own suffix.");
                    name = null;
                }
                var kinds = new[] { "source", "file" }.Where(k => e.TryGetProperty(k, out var v) && v.ValueKind != JsonValueKind.Null).ToList();
                if (kinds.Count != 1)
                {
                    Error(at, kinds.Count == 0 ? "it gives neither \"source\" nor \"file\"." : "it gives both \"source\" and \"file\".",
                        "give exactly one: \"source\", a folder laid out like Data to pack, or \"file\", a ready .ba2 to copy as it is.");
                    continue;
                }
                string? source = null, file = null;
                bool uncompressed = false, dds = false;
                if (kinds[0] == "source")
                {
                    source = Folder(e, "source", "Voices", at + ".source");
                    if (source != null && !IsUnder(source, folder))
                    {
                        Error(at + ".source", $"{source} isn't a folder inside the mod's folder {folder}.", "give a folder inside the mod's folder, relative to sfmod.json, for example \"Voices\".");
                        source = null;
                    }
                    foreach (var (field, path) in new[] { ("dist", dist), ("stage", stage), ("creationsOut", creationsOut) })
                        if (source != null && path != null && (SamePath(source, path) || IsUnder(source, path) || IsUnder(path, source)))
                        {
                            Error(at + ".source", $"{source} is, holds or is inside {field} ({path}), {Clears(field)}.", "keep the archive's files in a folder of their own, for example \"Voices\".");
                            source = null;
                        }
                    foreach (var (field, path) in packed)
                        if (source != null && (SamePath(source, path) || IsUnder(source, path) || IsUnder(path, source)))
                        {
                            Error(at + ".source", $"{source} is, holds or is inside {field} ({path}), which is packed into another archive, so the same files would ship twice.",
                                "keep this archive's files in a folder of their own, beside the others, for example \"Voices\".");
                            source = null;
                        }
                    if (source != null) packed.Add((at + ".source", source));
                    var format = String(e, "format", required: false, example: "\"dds\"", field: at + ".format") ?? "general";
                    if (format is not ("general" or "dds"))
                        Error(at + ".format", $"\"{format}\" isn't an archive format pack knows.", "write \"general\" (meshes, sounds and other files) or \"dds\" (textures only).");
                    uncompressed = NoCompression(e, at);
                    dds = format == "dds";
                }
                else
                {
                    foreach (var k in new[] { "compression", "format" })
                        if (e.TryGetProperty(k, out var v) && v.ValueKind != JsonValueKind.Null)
                            Error($"{at}.{k}", "a ready archive is copied as it is, so it isn't packed with a compression or format.", $"remove {k}, or use \"source\" to have pack make the archive.");
                    var value = String(e, "file", required: true, example: "\"Original/MyMod - Voices.ba2\"", field: at + ".file");
                    if (value != null && PathOf(value, at + ".file") is { } full)
                    {
                        if (!full.EndsWith(".ba2", StringComparison.OrdinalIgnoreCase))
                            Error(at + ".file", $"\"{value}\" doesn't end in .ba2.", "give the ready archive file, for example \"Original/MyMod - Voices.ba2\".");
                        else if (NamesFolder(value) || !System.IO.File.Exists(full))
                            Error(at + ".file", Directory.Exists(full) ? $"{full} is a folder, not an archive." : $"{full} isn't there.", "give the ready archive file, relative to sfmod.json.");
                        else if (new[] { ("dist", dist), ("stage", stage), ("creationsOut", creationsOut) }.FirstOrDefault(x => x.Item2 != null && IsUnder(full, x.Item2)) is { Item1: { } field, Item2: { } path })
                            Error(at + ".file", $"{full} is inside {field} ({path}), {Clears(field)}.", "keep the ready archive in a folder of its own, outside dist, stage and creations-out.");
                        else file = full;
                    }
                }
                if (name != null && (source != null || file != null))
                    list.Add(new SfModProject.ExtraArchive(name, source, file, uncompressed, dds));
            }
            return problems.Count(x => !x.IsWarning) == before ? list : null;
        }

        /// <summary>True when the entry's compression is "none" ("default" when left out).</summary>
        bool NoCompression(JsonElement e, string at)
        {
            var compression = String(e, "compression", required: false, example: "\"none\"", field: at + ".compression") ?? "default";
            if (compression is not ("default" or "none"))
                Error(at + ".compression", $"\"{compression}\" isn't a compression pack knows.", "write \"default\", or \"none\" for sound (.wem) and lip files, which play silent when stored compressed.");
            return compression == "none";
        }

        /// <summary>The assets section: the folder of loose files and, optionally, Xbox-format textures. Every file is
        /// read now, so validate can list problems before a build. ok is false when the section has a PROBLEM. A part's
        /// section is read the same way: root is then the part, sf its name in messages and fields what it may hold.</summary>
        SfModProject.AssetsSection? Assets(JsonElement root, bool xbox, List<(string Name, string Path)> outputs, List<(string What, string Path)> mustNotHold, out bool ok,
            string sf = "assets", string[]? fields = null)
        {
            ok = true;
            if (!root.TryGetProperty("assets", out var a) || a.ValueKind == JsonValueKind.Null) return null;
            var before = problems.Count(x => !x.IsWarning);
            if (a.ValueKind != JsonValueKind.Object)
            {
                Error(sf, $"it is a {Kind(a)}, not an object.", "write it like \"assets\": { \"source\": \"Assets\" }, or leave it out when the mod has no loose files.");
                ok = false;
                return null;
            }
            Fields(a, sf + ".", fields ?? AssetsFields);
            var stored = fields != null && NoCompression(a, sf);
            var source = AssetFolder(a, sf, "source", required: true, outputs, mustNotHold);
            var xboxFolder = fields != null ? null : AssetFolder(a, sf, "xboxTextures", required: false, outputs, mustNotHold);
            if (source != null && xboxFolder != null && (SamePath(source, xboxFolder) || IsUnder(xboxFolder, source) || IsUnder(source, xboxFolder)))
            {
                Error("assets.xboxTextures", $"{xboxFolder} is, holds or is inside assets.source {source}, so the same files would be packed twice.", "keep the Xbox textures in a folder of their own, beside the assets folder, for example \"Assets-xbox\".");
                xboxFolder = null;
            }
            if (xboxFolder != null && !xbox)
                Warn("assets.xboxTextures", "it is given, but \"xbox\" is off, so no Xbox archive is made and these files aren't used.", "set \"xbox\": true to make the Creations set, or remove assets.xboxTextures.");

            var general = new List<SfModProject.AssetFile>();
            var textures = new List<SfModProject.AssetFile>();
            if (source != null)
            {
                foreach (var f in ScanAssets(source, sf + ".source"))
                {
                    var ext = Path.GetExtension(f.Relative);
                    var field = $"{sf}.source ({f.Relative})";
                    if (RefusedAssetExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
                    {
                        Error(field, ext.Equals(".psc", StringComparison.OrdinalIgnoreCase)
                                ? "Papyrus source (.psc) never ships; the compiled scripts come from the scripts section."
                                : $"a {ext} file doesn't go inside an archive (plugins and archives go at the top of the zip).",
                            ext.Equals(".psc", StringComparison.OrdinalIgnoreCase)
                                ? "move it to the script source folder (scripts.source), or delete it from the assets folder."
                                : "move it out of the assets folder; a plugin comes from the builder, and any other file can go in zip.files.");
                        continue;
                    }
                    if (!f.Relative.Contains(Path.DirectorySeparatorChar))
                    {
                        Error(field, "it is at the top of the assets folder, where the game never looks inside an archive.",
                            "put it in the Data folder it belongs to (Meshes\\, Materials\\, Textures\\, Sound\\ and so on, inside the assets folder), or move it out.");
                        continue;
                    }
                    if (SourceArtExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
                        Warn(field, $"{ext} is an artist's source format that the game doesn't read; it will be packed anyway.",
                            "convert it first (textures to .dds, models to .nif and .mesh, sound to .wem with the Creation Kit's tools), and keep the source outside the assets folder.");
                    (ext.Equals(".dds", StringComparison.OrdinalIgnoreCase) ? textures : general).Add(f);
                }
                if (general.Count + textures.Count == 0 && problems.Count(x => !x.IsWarning) == before)
                    Warn(sf + ".source", $"{source} holds no files to pack.", "put the mod's loose files there (laid out like Data: Meshes\\, Textures\\ ...), or remove the assets section.");
                // with "xbox", every .wem needs a console (WEM Opus) copy, which only the voice step makes, and only of
                // voice lines: a PC .wem in a console archive plays silent on Xbox and PlayStation 5
                // (and only for the main plugin, so a part may hold no .wem at all)
                if (xbox && fields != null)
                {
                    if (general.FirstOrDefault(f => f.Relative.EndsWith(".wem", StringComparison.OrdinalIgnoreCase)) is { } wem)
                        Error($"{sf}.source ({wem.Relative})", "it is a .wem sound in a part and \"xbox\" is on. The voice step makes console copies only for the main plugin, and the PC .wem would play silent on Xbox and PlayStation 5.",
                            "leave \"xbox\" off for this mod, or take the .wem files out of the part and use the game's own sounds for the Creation.");
                }
                else if (xbox && general.FirstOrDefault(f => f.Relative.EndsWith(".wem", StringComparison.OrdinalIgnoreCase) && !SfModBuild.Voice.IsVoiceWem(f.Relative)) is { } effect)
                    Error($"assets.source ({effect.Relative})", "it is a .wem sound effect (outside Sound\\Voice\\) and \"xbox\" is on. Pack can't make a console copy of a sound effect, and the PC .wem would play silent on Xbox and PlayStation 5.",
                        "leave \"xbox\" off for this mod, or use the game's own sounds for the Creation.");
                if (xbox && fields == null && general.Any(f => SfModBuild.Voice.IsVoiceWem(f.Relative))
                    && (!root.TryGetProperty("voice", out var vs) || vs.ValueKind == JsonValueKind.Null))
                    Error("assets.source", "it holds voice .wem files (under Sound\\Voice\\) and \"xbox\" is on, but there is no voice section, so nothing makes their console copies and the PC .wem would play silent on Xbox and PlayStation 5.",
                        "add \"voice\": {} so the voice step (sf-mod-build voice) makes the console copies.");
            }
            var xboxFiles = new List<SfModProject.AssetFile>();
            if (xboxFolder != null)
            {
                foreach (var f in ScanAssets(xboxFolder, "assets.xboxTextures"))
                {
                    if (!Path.GetExtension(f.Relative).Equals(".dds", StringComparison.OrdinalIgnoreCase))
                        Error($"assets.xboxTextures ({f.Relative})", "only .dds textures go in the Xbox texture folder.", "keep other files in assets.source; they go into the Main archives for both platforms.");
                    else xboxFiles.Add(f);
                }
                var pc = new HashSet<string>(textures.Select(t => t.Relative), StringComparer.OrdinalIgnoreCase);
                var xb = new HashSet<string>(xboxFiles.Select(t => t.Relative), StringComparer.OrdinalIgnoreCase);
                var missing = pc.Where(x => !xb.Contains(x)).Order(StringComparer.OrdinalIgnoreCase).ToList();
                var extra = xb.Where(x => !pc.Contains(x)).Order(StringComparer.OrdinalIgnoreCase).ToList();
                // With xbox on, the given folder is the whole Xbox texture archive: an empty one would be packed as
                // an empty archive, and a texture it lacks is simply missing on Xbox (the console never reads the PC
                // archive). Filling the gaps from the PC set would mix formats without a word, so both are refused.
                // A mod with no PC textures makes no texture archive, so an empty folder is harmless (pack agrees).
                if (xbox && xboxFiles.Count == 0 && textures.Count > 0)
                    Error("assets.xboxTextures", $"{xboxFolder} holds no .dds textures, so the Xbox texture archive would be empty.", "put the Xbox-format .dds files there (laid out like the PC textures), or remove assets.xboxTextures to pack the PC textures for Xbox too.");
                else if (missing.Count > 0)
                {
                    var (problem, fix) = ($"{missing.Count} PC texture(s) have no Xbox copy, so they would be missing on Xbox: {Few(missing)}.", "export an Xbox version of each, or remove assets.xboxTextures to pack the PC textures for Xbox too.");
                    if (xbox) Error("assets.xboxTextures", problem, fix);
                    else Warn("assets.xboxTextures", problem, fix);
                }
                if (extra.Count > 0)
                    Warn("assets.xboxTextures", $"{extra.Count} Xbox texture(s) have no PC copy in assets.source: {Few(extra)}.", "check the paths match the PC textures, folder for folder.");
            }
            CaseTwins(general, sf + ".source");
            CaseTwins(textures, sf + ".source");
            CaseTwins(xboxFiles, "assets.xboxTextures");
            ok = problems.Count(x => !x.IsWarning) == before;
            if (source == null) return null;
            return new SfModProject.AssetsSection { Source = source, XboxTextures = xboxFolder, General = general, Textures = textures, XboxTextureFiles = xboxFiles, Stored = stored };
        }

        /// <summary>The voice section: the WAV folder (only read, so it may be anywhere), the voice step's own out
        /// folder (inside the mod, apart from every other output and packed folder), the face sets, the Wwise project
        /// and conversion. ok is false when it has a PROBLEM. With xbox on and voice .wem in assets.source
        /// (assetsVoice), the section may have no source and no reuse: its job is then the console copies.</summary>
        SfModProject.VoiceSection? Voice(JsonElement root, string? plugin, bool xbox, bool assetsVoice, List<(string Name, string Path)> outputs, List<(string Field, string Path)> packed, out bool ok)
        {
            ok = true;
            if (!root.TryGetProperty("voice", out var v) || v.ValueKind == JsonValueKind.Null) return null;
            var before = problems.Count(x => !x.IsWarning);
            if (v.ValueKind != JsonValueKind.Object)
            {
                Error("voice", $"it is a {Kind(v)}, not an object.", "write it like \"voice\": { \"source\": \"Voice\" }, or leave it out when the mod has no new voice lines.");
                ok = false;
                return null;
            }
            Fields(v, "voice.", VoiceFields);
            string? source = null;
            var hasReuse = v.TryGetProperty("reuse", out var rv) && rv.ValueKind == JsonValueKind.Array && rv.GetArrayLength() > 0;
            var consoleOnly = xbox && assetsVoice;
            if (!v.TryGetProperty("source", out var sv) || sv.ValueKind == JsonValueKind.Null)
            {
                // a section that only reuses recordings needs no WAVs, nor one that only makes the console copies of
                // the voice .wem in assets.source
                if (!hasReuse && !consoleOnly)
                    Error("voice.source", "it is missing.", "add \"source\": \"Voice\" (the folder of WAVs, one folder per voice type), or a reuse list.");
            }
            else source = Folder(v, "source", "Voice", "voice.source");
            if (source != null && !Directory.Exists(source))
            {
                Error("voice.source", $"the folder {source} isn't there.", "give the folder that holds the WAVs (<voice type>\\<FILENAME>.wav), relative to sfmod.json.");
                source = null;
            }
            if (source != null && Unreadable(source) is { } why)
            {
                Error("voice.source", $"the folder {source} can't be read ({why}).", "give the folder that holds the WAVs, one you may read, and close any program that locks it.");
                source = null;
            }
            var output = Folder(v, "out", Path.Combine(".build", "voice"), "voice.out");
            if (output != null)
            {
                if (SamePath(output, folder) || !IsUnder(output, folder))
                {
                    Error("voice.out", $"{output} isn't a folder of its own inside the mod's folder {folder}, and the voice step deletes the files it made there earlier.", "give a folder inside the mod's folder, for example \".build/voice\".");
                    output = null;
                }
                else
                    foreach (var (name, path) in outputs.Concat(packed))
                        if (SamePath(output, path) || IsUnder(output, path) || IsUnder(path, output))
                        {
                            Error("voice.out", $"{output} is, holds or is inside {name} ({path}).", "give the voice step a folder of its own, for example \".build/voice\".");
                            output = null;
                            break;
                        }
            }
            if (source != null && output != null && (SamePath(source, output) || IsUnder(source, output) || IsUnder(output, source)))
            {
                Error("voice.source", $"{source} is, holds or is inside voice.out ({output}), where the voice step deletes and replaces its own files.", "keep the WAVs in a folder of their own, for example \"Voice\".");
                source = null;
            }
            var faces = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (v.TryGetProperty("faces", out var fv) && fv.ValueKind != JsonValueKind.Null)
            {
                if (fv.ValueKind != JsonValueKind.Object)
                    Error("voice.faces", $"it is a {Kind(fv)}, not an object.", "write it like \"faces\": { \"npcfmyvoice\": \"female\" }.");
                else
                    foreach (var f in fv.EnumerateObject())
                    {
                        var value = f.Value.ValueKind == JsonValueKind.String ? f.Value.GetString()!.Trim().ToLowerInvariant() : null;
                        if (!Regex.IsMatch(f.Name, "^[A-Za-z0-9_]+$"))
                            Error($"voice.faces.{f.Name}", "it isn't a voice type EditorID (letters, digits and _ only).", "give the voice type's EditorID, for example \"npcfmyvoice\".");
                        else if (value == null || !FaceKinds.Contains(value))
                            Error($"voice.faces.{f.Name}", "it isn't \"female\", \"male\" or \"none\".", "write \"female\" or \"male\" for the face set the lip sync uses, or \"none\" for a voice with no lip file (a robot).");
                        else if (!faces.TryAdd(f.Name, value))
                            Error($"voice.faces.{f.Name}", "this voice type is given twice.", "keep one of them.");
                    }
            }
            string? wproj = null;
            if (String(v, "wwiseProject", false, "\"Wwise/Starfield\"", "voice.wwiseProject") is { } wp && PathOf(wp, "voice.wwiseProject") is { } wfull)
            {
                if (Directory.Exists(wfull))
                {
                    string[] found;
                    try { found = Directory.GetFiles(wfull, "*.wproj"); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        Error("voice.wwiseProject", $"the folder {wfull} can't be read ({e.Message}).", "give a Wwise project folder you may read, and close any program that locks it.");
                        found = Array.Empty<string>();
                        wfull = "";
                    }
                    if (wfull.Length == 0) { }
                    else if (found.Length == 1) wproj = found[0];
                    else Error("voice.wwiseProject", found.Length == 0 ? $"{wfull} holds no .wproj file." : $"{wfull} holds {found.Length} .wproj files.", "give the folder that holds your Wwise project's one .wproj file, or the .wproj itself.");
                }
                else if (System.IO.File.Exists(wfull) && wfull.EndsWith(".wproj", StringComparison.OrdinalIgnoreCase)) wproj = wfull;
                else Error("voice.wwiseProject", $"{wfull} isn't a .wproj file or a folder holding one.", "give your own copy of the Starfield Wwise project, or leave it out to use a copy of the Creation Kit's.");
            }
            var conversion = String(v, "conversion", false, "\"Voice Conversion\"", "voice.conversion") ?? "Voice Conversion";
            if (conversion.IndexOfAny(new[] { '"', '<', '>', '&' }) >= 0 || conversion.Any(char.IsControl))
                Error("voice.conversion", $"\"{conversion}\" isn't a conversion setting name.", "give the name of a Wwise conversion setting in the project, such as \"Voice Conversion\".");
            var reuse = Reuse(v, plugin, outputs, output);
            var replace = Replace(v, plugin);
            if (replace.Count > 0 && (!v.TryGetProperty("source", out var given) || given.ValueKind == JsonValueKind.Null))
                Error("voice.replace", "it needs WAVs, but voice.source isn't given.", "add \"source\": \"Voice\" with the new recordings under Voice\\Sound\\Voice\\<master>\\<voice type>\\<FILENAME>.wav.");
            var spoken = Spoken(v, plugin, source, replace);
            var files = new List<SfModProject.AssetFile>();
            if (output != null && Directory.Exists(Path.Combine(output, "data")))
                files = ScanAssets(Path.Combine(output, "data"), "voice.out");
            ok = problems.Count(x => !x.IsWarning) == before;
            if (!ok || output == null || (source == null && reuse.Count == 0 && !consoleOnly)) return null;
            return new SfModProject.VoiceSection { Source = source, Out = output, Faces = faces, WwiseProject = wproj, Conversion = conversion, Files = files, Reuse = reuse, Replace = replace, Spoken = spoken };
        }

        /// <summary>A plugin file name for voice.reuse and voice.replace: .esm, .esp or .esl, no folders. The game's own
        /// plugins are allowed (their recordings and lines are what these fields are for), the mod's own plugin isn't.</summary>
        string? OtherPlugin(string? value, string? plugin, string field, string what)
        {
            if (value == null) return null;
            var name = value.Trim();
            if (!PluginExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase) || !GoodFileName(name) || name.Contains('/') || name.Contains('\\'))
            {
                Error(field, $"\"{value}\" isn't a plugin file name (.esm, .esp or .esl, with no folder).", $"give the plugin's file name, for example \"Starfield.esm\".");
                return null;
            }
            if (plugin != null && name.Equals(plugin, StringComparison.OrdinalIgnoreCase))
            {
                Error(field, $"\"{value}\" is this mod's own plugin.", what);
                return null;
            }
            return name;
        }

        /// <summary>voice.reuse: a list of { "from": plugin, "sources": [folders or .ba2 files] }. Each source is only
        /// read, so it may be anywhere, but not in a folder a build empties or the voice step's own folder.</summary>
        List<SfModProject.ReuseEntry> Reuse(JsonElement v, string? plugin, List<(string Name, string Path)> outputs, string? voiceOut)
        {
            var list = new List<SfModProject.ReuseEntry>();
            if (!v.TryGetProperty("reuse", out var r) || r.ValueKind == JsonValueKind.Null) return list;
            const string example = "[ { \"from\": \"Starfield.esm\" } ]";
            if (r.ValueKind != JsonValueKind.Array)
            {
                Error("voice.reuse", $"it is a {Kind(r)}, not a list.", $"write it as a list, for example \"reuse\": {example}.");
                return list;
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var i = 0;
            foreach (var e in r.EnumerateArray())
            {
                var at = $"voice.reuse[{i++}]";
                if (e.ValueKind != JsonValueKind.Object)
                {
                    Error(at, $"it is a {Kind(e)}, not an object.", $"write each entry as an object, for example {example}.");
                    continue;
                }
                Fields(e, at + ".", ReuseFields);
                var from = OtherPlugin(String(e, "from", required: true, "\"Starfield.esm\"", at + ".from"), plugin, at + ".from",
                    "reuse copies another plugin's recordings; your own lines' files come from your WAVs.");
                if (from != null && !seen.Add(from))
                {
                    Error(at + ".from", $"\"{from}\" is in the reuse list twice.", "keep one entry per plugin (an entry may list several sources).");
                    from = null;
                }
                var sources = new List<string>();
                var j = 0;
                foreach (var s in StringList(e, "sources", at + ".sources", "[\"C:/Mods/HelperCrew\"]"))
                {
                    var field = $"{at}.sources[{j++}]";
                    if (PathOf(s, field) is not { } full) continue;
                    if (System.IO.File.Exists(full) && !full.EndsWith(".ba2", StringComparison.OrdinalIgnoreCase))
                    {
                        Error(field, $"{full} is a file but not a .ba2 archive.", "give a folder laid out like Data, or a .ba2 file.");
                        continue;
                    }
                    if (!System.IO.File.Exists(full) && !Directory.Exists(full))
                    {
                        Error(field, $"{full} isn't there.", "give a folder laid out like Data (with Sound\\Voice\\<plugin>\\ in it), or a .ba2 file, relative to sfmod.json or a full path.");
                        continue;
                    }
                    var clash = outputs.Concat(voiceOut != null ? new[] { ("voice.out", voiceOut) } : Array.Empty<(string, string)>())
                        .FirstOrDefault(o => SamePath(full, o.Item2) || IsUnder(full, o.Item2) || IsUnder(o.Item2, full));
                    if (clash.Item1 != null)
                    {
                        Error(field, $"{full} is, holds or is inside {clash.Item1} ({clash.Item2}), which a build empties or the voice step writes into.", "give the folder or archive where the other plugin's files are kept, apart from this mod's build folders.");
                        continue;
                    }
                    sources.Add(full);
                }
                if (from != null) list.Add(new SfModProject.ReuseEntry(from, sources));
            }
            return list;
        }

        /// <summary>voice.spoken: { "voicetype/FILENAME": "the words" }, with "master/" first for a replaced line. An
        /// entry with no WAV is a WARNING (which only validate prints; the voice step says it for every unused entry).</summary>
        Dictionary<string, string> Spoken(JsonElement v, string? plugin, string? source, List<string> replace)
        {
            var spoken = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!v.TryGetProperty("spoken", out var sv) || sv.ValueKind == JsonValueKind.Null) return spoken;
            const string example = "\"spoken\": { \"npcfmyvoice/0001A2B3\": \"Eighteen thousand credits.\" }";
            if (sv.ValueKind != JsonValueKind.Object)
            {
                Error("voice.spoken", $"it is a {Kind(sv)}, not an object.", $"write it like {example}.");
                return spoken;
            }
            var wavs = new Dictionary<string, Dictionary<string, string>>(); // each WAV folder is listed once
            foreach (var e in sv.EnumerateObject())
            {
                var field = $"voice.spoken.{e.Name}";
                var words = e.Value.ValueKind == JsonValueKind.String ? e.Value.GetString()!.Trim() : "";
                var parts = e.Name.Split('/', '\\');
                if (parts.Length is not (2 or 3) || !Regex.IsMatch(parts[^2], @"^[A-Za-z0-9_]+\z") || !Regex.IsMatch(parts[^1], @"^[0-9A-Fa-f]{8}\z"))
                    Error(field, "it isn't a line (<voice type>/<FILENAME>, the FILENAME being 8 hex digits).", $"write it like {example}, with the voice type and FILENAME of the WAV.");
                else if (parts.Length == 3 && !replace.Contains(parts[0], StringComparer.OrdinalIgnoreCase))
                    Error(field, $"\"{parts[0]}\" isn't in voice.replace.", "for a line of this mod's own plugin, write only <voice type>/<FILENAME>; for a master's line, add the master to voice.replace.");
                else if (words.Length == 0)
                    Error(field, "it has no words (it must be a text).", $"give the words the recording says, for example {example}, or remove the entry.");
                else if (words.Any(char.IsControl))
                    Error(field, "its text has a line break or another control character.", "write the words on one line.");
                else
                {
                    var line = parts[^2] + "\\" + parts[^1];
                    if (!spoken.TryAdd(parts.Length == 3 ? SfModBuild.Voice.SpokenKey(parts[0], line) : line, words))
                    {
                        Error(field, "this line is given twice.", "keep one of them.");
                        continue;
                    }
                    var root = source == null || plugin == null ? null : parts.Length == 3 ? SfModBuild.Voice.ReplaceRoot(source, parts[0]) : SfModBuild.Voice.WavRoot(source, plugin);
                    if (root != null && !wavs.ContainsKey(root)) wavs[root] = SfModBuild.Voice.IndexWavs(root);
                    if (root == null || !wavs[root].ContainsKey(line))
                        Warn(field, $"there is no WAV {line}.wav{(root != null ? $" in {root}" : "")}, so the entry isn't used.", "check the voice type and the FILENAME, or remove the entry.");
                }
            }
            return spoken;
        }

        /// <summary>voice.replace: a list of master plugin names whose lines get new recordings.</summary>
        List<string> Replace(JsonElement v, string? plugin)
        {
            var list = new List<string>();
            var i = 0;
            foreach (var s in StringList(v, "replace", "voice.replace", "[\"HelperCrew.esm\"]"))
            {
                var field = $"voice.replace[{i++}]";
                var name = OtherPlugin(s, plugin, field, "your own lines' new recordings go in voice.source as they are; replace is for a master's lines.");
                if (name == null) continue;
                if (list.Contains(name, StringComparer.OrdinalIgnoreCase))
                    Error(field, $"\"{name}\" is in the replace list twice.", "keep one of them.");
                else list.Add(name);
            }
            return list;
        }

        /// <summary>A PROBLEM for each pair of files whose archive paths differ only in case (a case-sensitive folder,
        /// as on Linux, can hold both): they would be one file in the archive. Pack refuses them with the same words.</summary>
        void CaseTwins(List<SfModProject.AssetFile> files, string field)
        {
            var taken = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                if (taken.TryGetValue(f.Relative, out var other)) Error(field, CaseTwinProblem(field, f.Full, other), CaseTwinFix);
                else taken[f.Relative] = f.Full;
            }
        }

        static string Few(List<string> names) => string.Join(", ", names.Take(3)) + (names.Count > 3 ? $" and {names.Count - 3} more" : "");

        /// <summary>An assets folder: it must exist and be a folder of its own, apart from every folder the tool
        /// empties (their files would be lost or packed twice) and from the builder and the script sources.</summary>
        string? AssetFolder(JsonElement a, string sf, string name, bool required, List<(string Name, string Path)> outputs, List<(string What, string Path)> mustNotHold)
        {
            var field = sf + "." + name;
            var example = name == "xboxTextures" ? "Assets-xbox" : sf == "assets" ? "Assets" : "Assets-Extra";
            if (!a.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null)
            {
                if (required) Error(field, "it is missing.", $"add \"{name}\": \"{example}\" (the folder that holds the mod's loose files, laid out like Data).");
                return null;
            }
            var full = Folder(a, name, example, field);
            if (full == null) return null;
            if (!Directory.Exists(full))
            {
                Error(field, $"the folder {full} isn't there.", "give the folder that holds the loose files (Meshes\\, Textures\\ ... inside it), relative to sfmod.json.");
                return null;
            }
            if (SamePath(full, folder) || IsUnder(folder, full))
            {
                Error(field, $"{full} is or holds the mod's own folder, so the project file, the builder and the build output would be packed.", $"give a folder of its own inside the mod, for example \"{example}\".");
                return null;
            }
            foreach (var (outName, outPath) in outputs)
                if (SamePath(full, outPath) || IsUnder(full, outPath) || IsUnder(outPath, full))
                {
                    Error(field, $"{full} is, holds or is inside {outName} ({outPath}), {Clears(outName)}.", $"keep the loose files in a folder of their own, for example \"{example}\".");
                    return null;
                }
            foreach (var (what, path) in mustNotHold)
                if (SamePath(full, path) || IsUnder(path, full))
                {
                    Error(field, $"{full} is or holds {what} ({path}), whose files would be packed.", $"give a folder that holds only the loose files, for example \"{example}\".");
                    return null;
                }
            return full;
        }

        /// <summary>Every file under the folder, sorted by path. Links and junctions are left out (with a warning),
        /// so a folder can't pull in files from elsewhere; so are dot files and Windows clutter.</summary>
        List<SfModProject.AssetFile> ScanAssets(string root, string field)
        {
            var list = new List<SfModProject.AssetFile>();
            var pending = new Stack<DirectoryInfo>();
            pending.Push(new DirectoryInfo(root));
            while (pending.Count > 0)
            {
                var dir = pending.Pop();
                FileSystemInfo[] entries;
                try { entries = dir.GetFileSystemInfos(); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Error(field, $"{dir.FullName} can't be read ({e.Message}).", "check that this account can read the folder.");
                    continue;
                }
                foreach (var e in entries)
                {
                    if (e.Name.StartsWith('.') || SkippedAssetNames.Contains(e.Name, StringComparer.OrdinalIgnoreCase))
                    {
                        Log.Write($"assets: left out {e.FullName}");
                        continue;
                    }
                    string? link;
                    try { link = e.LinkTarget; }
                    catch (Exception x) when (x is IOException or UnauthorizedAccessException)
                    {
                        Error(field, $"{e.FullName} can't be checked ({x.Message}).", "check that this account can read it, or move it out of the assets folder.");
                        continue;
                    }
                    if (link != null)
                    {
                        Warn(field, $"{e.FullName} is a link or junction (to {link}), so it is left out.", "copy the files themselves into the assets folder.");
                        continue;
                    }
                    if (e is DirectoryInfo d) pending.Push(d);
                    else list.Add(new SfModProject.AssetFile(e.FullName, Path.GetRelativePath(root, e.FullName)));
                }
            }
            list.Sort((x, y) => string.Compare(x.Relative, y.Relative, StringComparison.OrdinalIgnoreCase));
            Log.Write($"assets: {list.Count} file(s) in {root}");
            return list;
        }

        string? CheckPlugin(string plugin, string field = "plugin")
        {
            var ext = Path.GetExtension(plugin);
            if (!PluginExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
            {
                Error(field, $"\"{plugin}\" doesn't end in .esm, .esp or .esl.", "give the plugin's file name with its extension, for example \"MyMod.esm\".");
                return null;
            }
            if (!GoodFileName(plugin) || plugin.Contains('/') || plugin.Contains('\\'))
            {
                Error(field, $"\"{plugin}\" isn't a plain file name.", "give only the file name the builder writes into dist, for example \"MyMod.esm\" (no folder).");
                return null;
            }
            var stem = Path.GetFileNameWithoutExtension(plugin);
            if (OfficialEndings.Any(o => stem.Equals(o, StringComparison.OrdinalIgnoreCase)) || SfbgsName.IsMatch(stem))
            {
                Error(field, ext.Equals(".esm", StringComparison.OrdinalIgnoreCase)
                        ? $"\"{plugin}\" is the name of one of the game's own plugins; installing the mod would replace it."
                        : $"\"{plugin}\" uses the name of one of the game's own plugins; Starfield removes such names from Plugins.txt, so the mod would stop loading.",
                    $"give the mod a name of its own, for example \"My{stem}Addon{ext}\".");
                return null;
            }
            foreach (var official in OfficialEndings)
                if (stem.Length > official.Length && stem.EndsWith(official, StringComparison.OrdinalIgnoreCase))
                    Error(field, $"\"{plugin}\" ends in the official plugin name \"{official}\"; Starfield removes such names from Plugins.txt, so the mod would stop loading.",
                        $"add a word after it, for example \"{stem}Addon{ext}\".");
            if (stem.StartsWith("BlueprintShips-", StringComparison.OrdinalIgnoreCase))
                Error(field, $"\"{plugin}\" starts with \"BlueprintShips-\", which Starfield removes from Plugins.txt, so the mod would stop loading.",
                    "pick a name that doesn't start with BlueprintShips-.");
            // Official Creations are named SFBGS001.esm and so on. Endings like "-SFBGS003" are untested in game,
            // but the names the game is known to drop are all official ones, so warn rather than refuse.
            if (SfbgsEnding.IsMatch(stem))
                Warn(field, $"\"{plugin}\" ends in an official Creation's name (SFBGS...); Starfield may remove it from Plugins.txt like other official names, so the mod could stop loading.",
                    $"add a word after it, for example \"{stem}Addon{ext}\".");
            return plugin;
        }

        SfModProject.ScriptsSection? Scripts(JsonElement root, string sf = "scripts", IReadOnlyList<string>? defaultSources = null, bool defaultOptimize = true)
        {
            if (!root.TryGetProperty("scripts", out var s) || s.ValueKind == JsonValueKind.Null) return null;
            if (s.ValueKind != JsonValueKind.Object)
            {
                Error(sf, $"it is a {Kind(s)}, not an object.", "write it like \"scripts\": { \"source\": \"Scripts/Source\", \"namespaces\": [\"MYM\"] }, or leave it out when the mod has no scripts.");
                return null;
            }
            Fields(s, sf + ".", ScriptsFields);
            var sources = new List<string>();
            if (s.TryGetProperty("source", out var src))
            {
                if (src.ValueKind == JsonValueKind.String) AddSource(src.GetString()!, sf + ".source", sources);
                else if (src.ValueKind == JsonValueKind.Array)
                {
                    var i = 0;
                    foreach (var e in src.EnumerateArray())
                    {
                        if (e.ValueKind == JsonValueKind.String) AddSource(e.GetString()!, $"{sf}.source[{i}]", sources);
                        else Error($"{sf}.source[{i}]", $"it is a {Kind(e)}, not a folder name.", "write each folder as a string, for example \"Scripts/Source\".");
                        i++;
                    }
                    if (i == 0) Error(sf + ".source", "the list is empty.", "give at least one folder, for example \"Scripts/Source\".");
                }
                else Error(sf + ".source", $"it is a {Kind(src)}.", "give a folder, for example \"Scripts/Source\", or a list of folders.");
            }
            else if (defaultSources != null) sources.AddRange(defaultSources);
            else AddSource("Scripts/Source", sf + ".source (default Scripts/Source)", sources);

            var namespaces = StringList(s, "namespaces", sf + ".namespaces", "[\"MYM\"]");
            var files = StringList(s, "files", sf + ".files", "[\"MYM/MyQuestScript\"]");
            if (namespaces.Count == 0 && files.Count == 0)
                Error(sf, "it lists neither namespaces nor files, so there is nothing to compile.",
                    "add \"namespaces\": [\"<the folder under the source folder that holds your scripts>\"], or leave out \"scripts\" when the mod has none.");
            if (sources.Count == 0) return null;

            var nsFound = new List<string>();
            for (var i = 0; i < namespaces.Count; i++)
            {
                var ns = namespaces[i];
                if (!Regex.IsMatch(ns, @"^[A-Za-z_][A-Za-z0-9_]*(?:[/\\][A-Za-z_][A-Za-z0-9_]*)*$"))
                {
                    Error($"{sf}.namespaces[{i}]", $"\"{ns}\" isn't a Papyrus namespace (letters, digits and _, starting with a letter; / between levels).", "give the folder name under the source folder, for example \"MYM\".");
                    continue;
                }
                var nsPath = ns.Replace('/', '\\').Replace('\\', Path.DirectorySeparatorChar);
                var where = sources.Select(x => Path.Combine(x, nsPath)).FirstOrDefault(Directory.Exists);
                if (where == null)
                    Error($"{sf}.namespaces[{i}]", $"there is no folder \"{ns}\" in {string.Join(" or ", sources)}.", "check the spelling, or move the scripts into <source>/<namespace>/.");
                else if (!Directory.EnumerateFiles(where, "*.psc").Any())
                    Error($"{sf}.namespaces[{i}]", $"{where} holds no .psc files.", "put the namespace's scripts there, or remove it from the list.");
                else nsFound.Add(ns.Replace('/', '\\'));
            }
            var fileNames = new List<string>();
            for (var i = 0; i < files.Count; i++)
            {
                var f = files[i].Replace('/', '\\');
                if (f.EndsWith(".psc", StringComparison.OrdinalIgnoreCase)) f = f[..^4];
                if (!Regex.IsMatch(f, @"^(?:[A-Za-z_][A-Za-z0-9_]*\\)*[A-Za-z_][A-Za-z0-9_]*$"))
                {
                    Error($"{sf}.files[{i}]", $"\"{files[i]}\" isn't a script name like \"Namespace/ScriptName\".", "give the namespace folder and the script name, for example \"MYM/MyQuestScript\".");
                    continue;
                }
                var rel = f.Replace('\\', Path.DirectorySeparatorChar) + ".psc";
                if (!sources.Any(x => System.IO.File.Exists(Path.Combine(x, rel))))
                    Error($"{sf}.files[{i}]", $"there is no {rel} in {string.Join(" or ", sources)}.", "check the spelling and the namespace folder.");
                else if (fileNames.Contains(f, StringComparer.OrdinalIgnoreCase))
                    Warn($"{sf}.files[{i}]", $"\"{files[i]}\" is listed twice.", "list each script once.");
                else fileNames.Add(f);
            }
            // a part's scripts follow the top-level value unless they set their own
            var optimize = Bool(s, "optimize", defaultOptimize, sf + ".optimize");
            return new SfModProject.ScriptsSection { Sources = sources, Namespaces = nsFound, Files = fileNames, Optimize = optimize };
        }

        void AddSource(string value, string field, List<string> sources)
        {
            var full = PathOf(value, field);
            if (full == null) return;
            if (!Directory.Exists(full))
                Error(field, $"the script source folder {full} isn't there.", "give the folder that holds your namespace folders (the one with MYM\\MyScript.psc under it), relative to sfmod.json.");
            else sources.Add(full);
        }

        sealed record BuilderSpec(string? Project, List<string>? Command, string? Prebuilt, List<string> Args);

        /// <summary>The builder section: exactly one of project, command and prebuilt, and args (none with prebuilt).
        /// Null when it has a PROBLEM.</summary>
        BuilderSpec? Builder(JsonElement root)
        {
            if (!root.TryGetProperty("builder", out var b))
            {
                Error("builder", "it is missing.", "add \"builder\": { \"project\": \"Builder\", \"args\": [\"{data}\", \"{dist}\", \"{version}\"] } (the Mutagen project that writes the plugin), or use \"command\" or \"prebuilt\" instead of \"project\".");
                return null;
            }
            if (b.ValueKind != JsonValueKind.Object)
            {
                Error("builder", $"it is a {Kind(b)}, not an object.", "write it like \"builder\": { \"project\": \"Builder\", \"args\": [\"{data}\", \"{dist}\"] }.");
                return null;
            }
            var before = problems.Count(x => !x.IsWarning);
            Fields(b, "builder.", BuilderFields);
            var kinds = new[] { "project", "command", "prebuilt" }.Where(k => b.TryGetProperty(k, out var v) && v.ValueKind != JsonValueKind.Null).ToList();
            if (kinds.Count == 0)
            {
                Error("builder", "it names no builder.", "give exactly one of \"project\" (a .NET builder project), \"command\" (a program and its arguments, as a list) or \"prebuilt\" (a ready plugin file to copy).");
                return null;
            }
            if (kinds.Count > 1)
            {
                Error("builder", $"it gives both {string.Join(" and ", kinds.Select(k => $"\"{k}\""))}.", "keep exactly one of \"project\", \"command\" and \"prebuilt\".");
                return null;
            }
            string? project = null, prebuilt = null;
            List<string>? command = null;
            if (kinds[0] == "project") project = BuilderProject(b);
            else if (kinds[0] == "command") command = BuilderCommand(b);
            else prebuilt = BuilderPrebuilt(b);

            var args = new List<string>();
            if (kinds[0] == "prebuilt")
            {
                if (b.TryGetProperty("args", out var pa) && pa.ValueKind != JsonValueKind.Null)
                    Error("builder.args", "a prebuilt plugin is copied, not run, so it takes no arguments.", "remove builder.args, or use \"command\" to run a program that writes the plugin.");
            }
            else if (BuilderArgs(b) is { } list) args = list;
            else return null;
            return problems.Count(x => !x.IsWarning) == before ? new BuilderSpec(project, command, prebuilt, args) : null;
        }

        /// <summary>builder.command: a list, the program first. A program with a slash is a file relative to sfmod.json
        /// (made a full path); a bare name stays as it is and is looked up on PATH when the plugin is built.</summary>
        List<string>? BuilderCommand(JsonElement b) =>
            Command(b.GetProperty("command"), "builder.command", BuilderPlaceholders, "[\"python\", \"tools/build.py\"]");

        /// <summary>One command (builder.command or a steps entry): a list of strings, the program first. A program with
        /// a slash is a file relative to sfmod.json (made a full path); a bare name stays as it is and is looked up on
        /// PATH when the command runs. Null when it has a PROBLEM.</summary>
        List<string>? Command(JsonElement c, string field, string[] placeholders, string example)
        {
            if (c.ValueKind != JsonValueKind.Array)
            {
                Error(field, $"it is a {Kind(c)}, not a list.", $"write the program and its arguments as a list, for example {example} (it is never run through a shell).");
                return null;
            }
            var raw = new List<string>();
            var i = 0;
            foreach (var e in c.EnumerateArray())
            {
                if (e.ValueKind == JsonValueKind.String && e.GetString()!.Trim().Length > 0)
                {
                    if (Printable(e.GetString()!, $"{field}[{i}]")) raw.Add(e.GetString()!);
                }
                else Error($"{field}[{i}]", e.ValueKind == JsonValueKind.String ? "it is empty." : $"it is a {Kind(e)}, not a string.", $"write each entry as a string, for example {example}.");
                i++;
            }
            if (raw.Count != i) return null;
            if (raw.Count == 0)
            {
                Error(field, "the list is empty.", $"give the program first, then its arguments, for example {example}.");
                return null;
            }
            var program = raw[0];
            if (program.Contains('{') || program.Contains('}'))
            {
                Error($"{field}[0]", $"\"{program}\" is the program, which can't hold a placeholder.", "give the program's name (found on PATH) or its path relative to sfmod.json, and put placeholders in the arguments after it.");
                return null;
            }
            if (program.Contains('/') || program.Contains('\\'))
            {
                var full = PathOf(program, $"{field}[0]");
                if (full == null) return null;
                if (NamesFolder(program) || !System.IO.File.Exists(full))
                {
                    Error($"{field}[0]", Directory.Exists(full) ? $"{full} is a folder, not a program." : $"{full} isn't there.",
                        "give the program's path relative to sfmod.json, or a bare name such as \"python\" to find it on PATH.");
                    return null;
                }
                program = full;
            }
            else if (!GoodFileName(program))
            {
                Error($"{field}[0]", $"\"{program}\" isn't a program name.", "give a program found on PATH, such as \"python\" or \"dotnet\", or a path relative to sfmod.json.");
                return null;
            }
            var ok = true;
            for (var j = 1; j < raw.Count; j++) ok &= Placeholders(raw[j], $"{field}[{j}]", placeholders);
            if (!ok) return null;
            return raw.Skip(1).Prepend(program).ToList();
        }

        /// <summary>The steps section: commands run at the end of plugin (afterPlugin) and of pack (afterPack). Both
        /// lists are empty when it is left out; null when it has a PROBLEM.</summary>
        (List<List<string>> AfterPlugin, List<List<string>> AfterPack)? Steps(JsonElement root, bool hasScripts)
        {
            var afterPlugin = new List<List<string>>();
            var afterPack = new List<List<string>>();
            if (!root.TryGetProperty("steps", out var s) || s.ValueKind == JsonValueKind.Null) return (afterPlugin, afterPack);
            const string example = "[\"python\", \"tools/copy_voice.py\", \"{dist}\"]";
            if (s.ValueKind != JsonValueKind.Object)
            {
                Error("steps", $"it is a {Kind(s)}, not an object.", $"write it like \"steps\": {{ \"afterPlugin\": [ {example} ] }}.");
                return null;
            }
            var before = problems.Count(x => !x.IsWarning);
            Fields(s, "steps.", StepsFields);
            foreach (var (name, list) in new[] { ("afterPlugin", afterPlugin), ("afterPack", afterPack) })
            {
                if (!s.TryGetProperty(name, out var l) || l.ValueKind == JsonValueKind.Null) continue;
                if (l.ValueKind != JsonValueKind.Array)
                {
                    Error($"steps.{name}", $"it is a {Kind(l)}, not a list of commands.", $"write it as a list of commands, each a list, for example [ {example} ].");
                    continue;
                }
                var i = 0;
                foreach (var e in l.EnumerateArray())
                {
                    var field = $"steps.{name}[{i++}]";
                    if (Command(e, field, StepPlaceholders, example) is not { } command) continue;
                    if (!hasScripts && command.Skip(1).Any(a => a.Contains("{scripts}")))
                        Error(field, "it uses {scripts}, but the project has no \"scripts\" section.", "add the scripts section, or take {scripts} out of the command.");
                    else list.Add(command);
                }
            }
            return problems.Count(x => !x.IsWarning) == before ? (afterPlugin, afterPack) : null;
        }

        /// <summary>builder.prebuilt: a plugin file that already exists (it may be outside the mod; it is only read).</summary>
        string? BuilderPrebuilt(JsonElement b)
        {
            var value = String(b, "prebuilt", required: true, example: "\"Original/MyMod.esm\"", field: "builder.prebuilt");
            if (value == null || PathOf(value, "builder.prebuilt") is not { } full) return null;
            if (!PluginExtensions.Contains(Path.GetExtension(full), StringComparer.OrdinalIgnoreCase))
            {
                Error("builder.prebuilt", $"\"{value}\" doesn't end in .esm, .esp or .esl.", "give the ready plugin file, for example \"Original/MyMod.esm\".");
                return null;
            }
            if (NamesFolder(value) || !System.IO.File.Exists(full))
            {
                Error("builder.prebuilt", Directory.Exists(full) ? $"{full} is a folder, not a plugin file." : $"{full} isn't there.", "give the ready plugin file, relative to sfmod.json.");
                return null;
            }
            return full;
        }

        string? BuilderProject(JsonElement b)
        {
            string? project = null;
            var value = String(b, "project", required: true, example: "\"Builder\"", field: "builder.project");
            if (value != null && PathOf(value, "builder.project") is { } full)
            {
                if (!NamesFolder(value) && System.IO.File.Exists(full) && full.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)) project = full;
                else if (Directory.Exists(full))
                {
                    var projects = Directory.GetFiles(full, "*.csproj");
                    if (projects.Length == 1) project = projects[0];
                    else if (projects.Length == 0) Error("builder.project", $"{full} holds no .csproj file.", "point it at the folder of your Mutagen builder project (the one with the .csproj).");
                    else Error("builder.project", $"{full} holds {projects.Length} .csproj files.", $"name the one to run, for example \"{value.TrimEnd('/', '\\')}/{Path.GetFileName(projects[0])}\".");
                }
                else if (NamesFolder(value) && System.IO.File.Exists(full)) Error("builder.project", $"\"{value}\" ends in a slash, so it names a folder, not the .csproj.", "give the .csproj without the slash, or the builder's folder.");
                else Error("builder.project", $"{full} isn't there (or isn't a .csproj file).", "give the builder's folder or its .csproj, relative to sfmod.json.");
            }
            return project;
        }

        List<string>? BuilderArgs(JsonElement b)
        {
            List<string>? args = null;
            if (!b.TryGetProperty("args", out var a))
                Error("builder.args", "it is missing.", "list what your builder expects, in its order, for example [\"{data}\", \"{dist}\", \"{version}\"]. Look at its Program.cs or the old build script's dotnet run line.");
            else if (a.ValueKind != JsonValueKind.Array)
                Error("builder.args", $"it is a {Kind(a)}, not a list.", "write it as a list, for example [\"{data}\", \"{dist}\"].");
            else
            {
                args = new List<string>();
                var i = 0;
                foreach (var e in a.EnumerateArray())
                {
                    if (e.ValueKind != JsonValueKind.String)
                        Error($"builder.args[{i}]", $"it is a {Kind(e)}.", "write each argument as a string, for example \"{dist}\" or \"--fast\".");
                    else
                    {
                        var s = e.GetString()!;
                        if (Printable(s, $"builder.args[{i}]")) Placeholders(s, $"builder.args[{i}]", BuilderPlaceholders);
                        args.Add(s);
                    }
                    i++;
                }
                var command = b.TryGetProperty("command", out var c) && c.ValueKind == JsonValueKind.Array
                    ? c.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Skip(1) : Enumerable.Empty<string>();
                if (args.Count > 0 && !args.Concat(command).Any(x => x.Contains("{dist}")))
                    Warn("builder.args", "no argument holds {dist}, so the builder isn't told where to write the plugin.",
                        "add \"{dist}\" where your builder expects its output folder, unless it always writes to dist by itself.");
            }
            return args;
        }

        static Dictionary<string, string> ZipValues(string? name, string? plugin, string? version) => new()
        {
            ["name"] = name ?? "", ["plugin"] = plugin != null ? Path.GetFileNameWithoutExtension(plugin) : "", ["version"] = version ?? "",
        };

        (string?, string?, List<(string, string)>?, List<string>?) Zip(JsonElement root, string? name, string? plugin, string? version)
        {
            var values = ZipValues(name, plugin, version);
            JsonElement z = default;
            var has = root.TryGetProperty("zip", out z) && z.ValueKind != JsonValueKind.Null;
            if (has && z.ValueKind != JsonValueKind.Object)
            {
                Error("zip", $"it is a {Kind(z)}, not an object.", "write it like \"zip\": { \"files\": { \"README.md\": \"README-{name}.md\" } }.");
                return (null, null, null, null);
            }
            if (has) Fields(z, "zip.", ZipFields);

            var nameTemplate = has ? String(z, "name", false, "\"{name}-{version}.zip\"", "zip.name") : null;
            nameTemplate ??= "{name}-{version}.zip";
            string? zipName = null;
            if (Placeholders(nameTemplate, "zip.name", ZipPlaceholders))
            {
                zipName = Expand(nameTemplate, values);
                if (!zipName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    Error("zip.name", $"\"{nameTemplate}\" doesn't end in .zip.", "end it in .zip, for example \"{name}-{version}.zip\".");
                else if (!GoodFileName(zipName) || zipName.Contains('/') || zipName.Contains('\\'))
                    Error("zip.name", $"\"{zipName}\" isn't a plain file name.", "give only the file name; put the folder in zip.folder.");
            }
            var zipFolder = has && z.TryGetProperty("folder", out _) ? Folder(z, "folder", ".", "zip.folder") : folder;

            var files = new List<(string, string)>();
            if (has && z.TryGetProperty("files", out var f) && f.ValueKind != JsonValueKind.Null)
            {
                if (FilesForZip(f, "zip.files", values) is not { } given) return (zipName, zipFolder, null, null);
                files = given;
            }
            var archives = new List<string>();
            if (has && z.TryGetProperty("archives", out var ar) && ar.ValueKind != JsonValueKind.Null)
            {
                if (ar.ValueKind != JsonValueKind.Array)
                {
                    Error("zip.archives", $"it is a {Kind(ar)}, not a list.", "list the archive file names your builder writes into dist, for example [\"MyMod - Extra.ba2\"].");
                    return (zipName, zipFolder, files, null);
                }
                var seenArchives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var i = 0;
                foreach (var e in ar.EnumerateArray())
                {
                    var field = $"zip.archives[{i++}]";
                    if (e.ValueKind != JsonValueKind.String)
                    {
                        Error(field, $"it is a {Kind(e)}.", "give the archive's file name as a string, for example \"MyMod - Extra.ba2\".");
                        continue;
                    }
                    var a = e.GetString()!;
                    if (!a.EndsWith(".ba2", StringComparison.OrdinalIgnoreCase) || a.Length <= ".ba2".Length || !GoodFileName(a) || a.Contains('/') || a.Contains('\\'))
                    {
                        Error(field, $"\"{a}\" isn't a plain archive file name ending in .ba2.", "give only the file name of an archive in dist, for example \"MyMod - Extra.ba2\".");
                        continue;
                    }
                    if (!seenArchives.Add(a))
                    {
                        Error(field, $"\"{a}\" is listed twice.", "list each archive once.");
                        continue;
                    }
                    archives.Add(a);
                }
            }
            return (zipName, zipFolder, files, archives);
        }

        /// <summary>Files for a zip (zip.files, or a part's files, named by list): file here -> name in the zip, with the
        /// zip placeholders filled in. Null when it isn't an object; any other problem leaves that file out.</summary>
        List<(string, string)>? FilesForZip(JsonElement f, string list, Dictionary<string, string> values)
        {
            var files = new List<(string, string)>();
            if (f.ValueKind != JsonValueKind.Object)
            {
                Error(list, $"it is a {Kind(f)}, not an object.", "map each file here to its name in the zip, for example { \"README.md\": \"README-{name}.md\", \"LICENSE\": \"LICENSE-{name}.txt\" }.");
                return null;
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in f.EnumerateObject())
            {
                var field = $"{list}[\"{e.Name}\"]";
                if (e.Value.ValueKind != JsonValueKind.String)
                {
                    Error(field, $"it is a {Kind(e.Value)}.", "give the name in the zip as a string, for example \"README-{name}.md\".");
                    continue;
                }
                var target = e.Value.GetString()!;
                if (IsScriptSource(e.Name) || IsScriptSource(target))
                {
                    Error(field, "Papyrus source (.psc) never goes in the zip: players need only the compiled scripts, which are in the BA2.", $"remove it from {list} (share source on GitHub instead, if you like).");
                    continue;
                }
                if (e.Name.EndsWith(".ba2", StringComparison.OrdinalIgnoreCase) || target.EndsWith(".ba2", StringComparison.OrdinalIgnoreCase))
                {
                    Error(field, $"it is an archive (.ba2); {list} takes other files only (README, LICENSE and the like).", $"remove it from {list}; if your builder writes it into dist, list its name in zip.archives instead.");
                    continue;
                }
                var source = PathOf(e.Name, field);
                if (source != null && (NamesFolder(e.Name) || !System.IO.File.Exists(source)))
                {
                    var missing = !Directory.Exists(source) && !NamesFolder(e.Name);
                    Error(field, Directory.Exists(source) ? $"{source} is a folder; {list} takes files."
                        : NamesFolder(e.Name) ? $"\"{e.Name}\" ends in a slash, so it names a folder; {list} takes files."
                        : $"{source} isn't there.",
                        missing ? "give a file that is there before the build, relative to sfmod.json. A file that your builder or a steps command makes goes in dist instead, because zip takes dist's files as they are (a steps.afterPlugin command can rename it there)."
                            : "give a file, relative to sfmod.json.");
                    source = null;
                }
                if (!Placeholders(target, field, ZipPlaceholders)) continue;
                var inZip = Expand(target, values).Replace('\\', '/');
                // each part must also be a name Windows can unpack (no < > : " | ? * or control character, no
                // space at either end), or players on Windows get an error when they extract the zip
                if (inZip.Length == 0 || inZip.StartsWith('/') || inZip.Contains(':') || inZip.Split('/').Any(x => x is "" or "." or ".." || !GoodFileName(x)))
                {
                    Error(field, $"\"{target}\" isn't a usable name inside the zip.", "use a plain name such as \"README-{name}.md\", or a folder inside the zip such as \"Docs/README.md\" (no .., no drive, no leading /, none of < > : \" | ? * and no space at the start or end of a name).");
                    continue;
                }
                if (!seen.Add(inZip))
                {
                    Error(field, $"two files would both be \"{inZip}\" in the zip.", "give each file its own name in the zip.");
                    continue;
                }
                if (source != null) files.Add((source, inZip));
            }
            return files;
        }

        (string?, bool, List<string>?, MovedRefsMode) Check(JsonElement root)
        {
            if (!root.TryGetProperty("check", out var c) || c.ValueKind == JsonValueKind.Null) return (null, false, new List<string>(), MovedRefsMode.Off);
            if (c.ValueKind != JsonValueKind.Object)
            {
                Error("check", $"it is a {Kind(c)}, not an object.", "write it like \"check\": { \"required\": true }, or leave it out.");
                return (null, false, null, MovedRefsMode.Off);
            }
            Fields(c, "check.", CheckFields);
            string? checker = null;
            if (String(c, "checker", false, "\"tools/sf-mod-check.exe\"", "check.checker") is { } value && PathOf(value, "check.checker") is { } full)
            {
                if (NamesFolder(value) || !System.IO.File.Exists(full)) Error("check.checker", NamesFolder(value) ? $"\"{value}\" ends in a slash, so it names a folder, not the checker program." : Directory.Exists(full) ? $"{full} is a folder, not the checker program." : $"{full} isn't there.", "give the checker program's path, or leave check.checker out to find sf-mod-check (or sfmodcheck) on PATH.");
                else checker = full;
                if (Path.IsPathRooted(value))
                    Warn("check.checker", "it is a full path, which other people building your mod won't have.", "leave it out (the checker is found on PATH) or give it on the command line with --checker.");
            }
            var required = Bool(c, "required", false, "check.required");
            var args = StringList(c, "args", "check.args", "[\"--strict\"]");
            return (checker, required, args, MovedRefs(c));
        }

        /// <summary>check.movedRefs: false (default), true (the zip's name tells a spike from a release), "spike" or "release".</summary>
        MovedRefsMode MovedRefs(JsonElement c)
        {
            if (!c.TryGetProperty("movedRefs", out var v) || v.ValueKind == JsonValueKind.Null) return MovedRefsMode.Off;
            const string fix = "write true (a zip whose name has the word spike is a spike, any other a release), \"spike\", \"release\" or false.";
            switch (v.ValueKind)
            {
                case JsonValueKind.True: return MovedRefsMode.Auto;
                case JsonValueKind.False: return MovedRefsMode.Off;
                case JsonValueKind.String when v.GetString() == "spike": return MovedRefsMode.Spike;
                case JsonValueKind.String when v.GetString() == "release": return MovedRefsMode.Release;
                case JsonValueKind.String:
                    Error("check.movedRefs", $"\"{v.GetString()}\" isn't a value it takes.", fix);
                    return MovedRefsMode.Off;
                default:
                    Error("check.movedRefs", $"it is a {Kind(v)}, not true, false, \"spike\" or \"release\".", fix);
                    return MovedRefsMode.Off;
            }
        }

        /// <summary>The creations section, read by the description command: the FEATURES file (null for the default),
        /// the headings and the sentences left out.</summary>
        (string?, List<string>, List<string>) Creations(JsonElement root)
        {
            if (!root.TryGetProperty("creations", out var c) || c.ValueKind == JsonValueKind.Null) return (null, new(), new());
            if (c.ValueKind != JsonValueKind.Object)
            {
                Error("creations", $"it is a {Kind(c)}, not an object.", "write it like \"creations\": { \"drop\": [\"Building from source\"] }, or leave it out.");
                return (null, new(), new());
            }
            Fields(c, "creations.", CreationsFields);
            string? features = null;
            if (String(c, "features", false, "\"FEATURES.md\"", "creations.features") is { } value && PathOf(value, "creations.features") is { } full)
            {
                if (NamesFolder(value) || Directory.Exists(full))
                    Error("creations.features", $"\"{value}\" names a folder, not a Markdown file.", "give the FEATURES file's path relative to sfmod.json, for example \"FEATURES.md\".");
                else features = full;
            }
            var drop = StringList(c, "drop", "creations.drop", "[\"Building from source\"]");
            var sentences = StringList(c, "dropSentences", "creations.dropSentences", "[\"The full text is in the zip.\"]");
            return (features, drop, sentences);
        }

        /// <summary>The bump section: what each part of the version counts in {number}, and the files and pieces of text
        /// that hold the version. Whether the files hold them is the bump command's check, not a build's.</summary>
        (List<int>, List<(string, IReadOnlyList<string>)>) Bump(JsonElement root)
        {
            var number = new List<int>();
            var places = new List<(string File, IReadOnlyList<string>)>();
            if (!root.TryGetProperty("bump", out var b) || b.ValueKind == JsonValueKind.Null) return (number, places);
            const string example = "\"places\": { \"README.md\": [\"Version: {version}\"] }";
            if (b.ValueKind != JsonValueKind.Object)
            {
                Error("bump", $"it is a {Kind(b)}, not an object.", $"write it like \"bump\": {{ {example} }}, or leave it out.");
                return (number, places);
            }
            Fields(b, "bump.", BumpFields);
            if (b.TryGetProperty("number", out var n) && n.ValueKind != JsonValueKind.Null)
            {
                if (n.ValueKind == JsonValueKind.Array)
                    foreach (var e in n.EnumerateArray())
                        number.Add(e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var w) ? w : 0);
                if (number.Count is 0 or > 4 || number.Any(w => w <= 0) || number.Zip(number.Skip(1)).Any(x => x.First <= x.Second))
                    Error("bump.number", "it isn't a list of one to four whole numbers, each lower than the one before.", "write what each part of the version counts, for example \"number\": [1000, 100, 1] (0.8.7 is 807).");
            }
            if (!b.TryGetProperty("places", out var all) || all.ValueKind == JsonValueKind.Null) return (number, places);
            if (all.ValueKind != JsonValueKind.Object)
            {
                Error("bump.places", $"it is a {Kind(all)}, not an object.", $"write each file with its pieces of text, for example {example}.");
                return (number, places);
            }
            foreach (var place in all.EnumerateObject())
            {
                var field = $"bump.places[\"{place.Name}\"]";
                if (place.Name.Trim().Length == 0 || NamesFolder(place.Name))
                {
                    Error(field, "it doesn't name a file.", $"give the file's path relative to sfmod.json, for example {example}.");
                    continue;
                }
                if (PathOf(place.Name, field) is not { } full) continue;
                if (!IsUnder(full, folder)) Error(field, $"{full} isn't inside the mod's folder {folder}.", "name only files of this mod; bump changes nothing outside its folder.");
                if (places.Any(x => SamePath(x.File, full))) Error(field, "the file is given twice.", "keep one entry for the file, with every piece of text in its list.");
                var problemsBefore = problems.Count;
                var patterns = place.Value.ValueKind == JsonValueKind.Null ? new List<string>() : StringListOf(place.Value, field, "[\"Version: {version}\"]");
                if (patterns.Count == 0 && problems.Count == problemsBefore) Error(field, "it has no text to look for.", "give at least one piece of the file's text, for example [\"Version: {version}\"].");
                foreach (var text in patterns)
                {
                    if (!text.Contains("{version}") && !text.Contains("{number}"))
                        Error(field, $"\"{text}\" has no {{version}} or {{number}}.", "write {version} where the version stands, for example \"Version: {version}\".");
                    if (text.Contains("{number}") && number.Count == 0)
                        Error(field, $"\"{text}\" has {{number}}, but bump.number isn't given.", "say what each part of the version counts, for example \"number\": [1000, 100, 1] (0.8.7 is 807).");
                }
                places.Add((full, patterns));
            }
            return (number, places);
        }

        /// <summary>The kit section. Whether the files are there is the kit command's check, not a build's.</summary>
        Dictionary<string, KitSite> Kit(JsonElement root)
        {
            var sites = new Dictionary<string, KitSite>();
            if (!root.TryGetProperty("kit", out var k) || k.ValueKind == JsonValueKind.Null) return sites;
            const string example = "\"nexus\": { \"texts\": [\"store/description.txt\"] }";
            if (k.ValueKind != JsonValueKind.Object)
            {
                Error("kit", $"it is a {Kind(k)}, not an object.", $"write it like \"kit\": {{ {example} }}, or leave it out.");
                return sites;
            }
            Fields(k, "kit.", KitFields);
            foreach (var site in KitFields)
            {
                if (!k.TryGetProperty(site, out var s) || s.ValueKind == JsonValueKind.Null) continue;
                var field = $"kit.{site}";
                if (s.ValueKind != JsonValueKind.Object)
                {
                    Error(field, $"it is a {Kind(s)}, not an object.", $"write it like {example}.");
                    continue;
                }
                Fields(s, field + ".", KitSiteFields);
                var texts = StringList(s, "texts", $"{field}.texts", "[\"store/description.txt\"]");
                var notes = StringList(s, "fields", $"{field}.fields", "[\"store/page.md\"]");
                var pictures = String(s, "pictures", false, "\"store/pictures\"", $"{field}.pictures");
                foreach (var (name, path) in texts.Select(x => ("texts", x)).Concat(notes.Select(x => ("fields", x))))
                {
                    if (NamesFolder(path)) Error($"{field}.{name}", $"\"{path}\" names a folder, not a file.", "give each file's path relative to sfmod.json.");
                    if (Placeholders(path, $"{field}.{name}", ZipPlaceholders)) PathOf(path, $"{field}.{name}");
                }
                foreach (var path in texts.Where(x => x.Split('/', '\\')[^1].Contains("{version}", StringComparison.Ordinal)))
                    Error($"{field}.texts", $"\"{path}\" has {{version}} in a text's file name, so kit --update couldn't find the last upload's text, which has another name.", "keep one name for every version, or put {version} in a folder's name.");
                if (pictures != null && Placeholders(pictures, $"{field}.pictures", ZipPlaceholders)) PathOf(pictures, $"{field}.pictures");
                sites[site] = new KitSite(texts, notes, pictures);
            }
            return sites;
        }

        /// <summary>The publicCopy section. Whether the files are there is the public-copy command's check, not a build's.</summary>
        ShareList? PublicCopy(JsonElement root)
        {
            if (!root.TryGetProperty("publicCopy", out var c) || c.ValueKind == JsonValueKind.Null) return null;
            const string example = "\"files\": [\"README.md\", \"Scripts/Source\"]";
            if (c.ValueKind != JsonValueKind.Object)
            {
                Error("publicCopy", $"it is a {Kind(c)}, not an object.", $"write it like \"publicCopy\": {{ {example} }}, or leave it out.");
                return null;
            }
            Fields(c, "publicCopy.", PublicCopyFields);
            List<string> Paths(string name)
            {
                var field = $"publicCopy.{name}";
                var paths = new List<string>();
                foreach (var path in StringList(c, name, field, "[\"README.md\"]"))
                {
                    if (PathOf(path, field) is not { } full) continue;
                    // git's own folder holds every old version, the private ones too
                    if (name == "files" && IsUnder(full, folder) && Path.GetRelativePath(folder, full).Split(Path.DirectorySeparatorChar).Contains(".git", StringComparer.OrdinalIgnoreCase))
                        Error(field, $"\"{path}\" is git's own folder or in it, which holds the private project's history.", "take it out.");
                    else if (IsUnder(full, folder)) paths.Add(Path.GetRelativePath(folder, full));
                    else Error(field, $"\"{path}\" isn't a file or folder inside the mod's folder.", "name each file or folder by its path from sfmod.json, for example \"Scripts/Source\".");
                }
                return paths;
            }
            var before = problems.Count;
            var files = Paths("files");
            if (files.Count == 0 && problems.Count == before) Error("publicCopy.files", "it names no file, so there is nothing to share.", $"list the files and folders to share, for example {example}.");
            var words = String(c, "words", false, "\"private-words.txt\"", "publicCopy.words");
            return new ShareList(files, Paths("leaveOut"), Paths("own"), Paths("ignored"), words == null ? null : PathOf(words, "publicCopy.words"));
        }

        /// <summary>The art section. Whether the snapshots and fonts are there is the art command's check, not a build's.</summary>
        ArtSection? Art(JsonElement root)
        {
            if (!root.TryGetProperty("art", out var a) || a.ValueKind == JsonValueKind.Null) return null;
            const string example = "{ \"size\": \"nexus-main\", \"file\": \"main.png\", \"source\": \"store/shots/ship.png\" }";
            if (a.ValueKind != JsonValueKind.Object)
            {
                Error("art", $"it is a {Kind(a)}, not an object.", $"write it like \"art\": {{ \"pictures\": [{example}] }}, or leave it out.");
                return null;
            }
            Fields(a, "art.", ArtFields);
            string? FileOf(JsonElement obj, string name, string field, bool required, string text)
            {
                if (String(obj, name, required, text, field) is not { } value) return null;
                if (!NamesFolder(value)) return PathOf(value, field);
                Error(field, $"\"{value}\" names a folder, not a file.", $"give the file's path relative to sfmod.json, for example {text}.");
                return null;
            }
            var font = FileOf(a, "font", "art.font", false, "\"store/fonts/Title.ttf\"");
            var textFont = FileOf(a, "textFont", "art.textFont", false, "\"store/fonts/Text.ttf\"");
            var output = Folder(a, "out", "store/pictures", "art.out");
            if (output != null && !IsUnder(output, folder)) Error("art.out", $"{output} isn't a folder inside the mod's folder.", "give a folder of its own there, for example \"store/pictures\".");
            var accent = String(a, "accent", false, "\"#d98f40\"", "art.accent") ?? "#d98f40";
            Color(accent, "art.accent");
            var tag = String(a, "tag", false, "\"MY MOD\"", "art.tag");
            var pictures = new List<ArtPicture>();
            if (!a.TryGetProperty("pictures", out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == 0)
                Error("art.pictures", "it isn't a list with at least one picture.", $"write it like \"pictures\": [{example}].");
            else
                for (var i = 0; i < list.GetArrayLength(); i++)
                    if (ArtPicture(list[i], $"art.pictures[{i}]", example, FileOf) is { } picture) pictures.Add(picture);
            foreach (var twice in pictures.GroupBy(p => $"{p.Size.Site}/{p.File}", StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
                Error("art.pictures", $"{twice.Count()} pictures would be {twice.Key}.", "give each its own file name.");
            return output == null ? null : new ArtSection(output, font, textFont ?? font, accent, tag, pictures);
        }

        ArtPicture? ArtPicture(JsonElement e, string field, string example, Func<JsonElement, string, string, bool, string, string?> fileOf)
        {
            if (e.ValueKind != JsonValueKind.Object)
            {
                Error(field, $"it is a {Kind(e)}, not an object.", $"write it like {example}.");
                return null;
            }
            Fields(e, field + ".", ArtPictureFields);
            var sizeName = String(e, "size", true, "\"nexus-main\"", field + ".size");
            var size = SfModBuild.Art.Sizes.FirstOrDefault(s => s.Name == sizeName);
            if (sizeName != null && size == null) Error(field + ".size", $"\"{sizeName}\" isn't a size art knows.", $"use one of {string.Join(", ", SfModBuild.Art.Sizes.Select(s => s.Name))}.");
            var file = String(e, "file", true, "\"main.png\"", field + ".file");
            if (file != null && (!GoodFileName(file) || file.IndexOfAny(new[] { '/', '\\' }) >= 0 || !SfModBuild.Art.Types.Contains(Path.GetExtension(file).ToLowerInvariant())))
            {
                Error(field + ".file", $"\"{file}\" isn't a plain file name ending in {string.Join(" or ", SfModBuild.Art.Types)}.", "give only the name, for example \"main.png\"; art.out says where it goes.");
                file = null;
            }
            var source = fileOf(e, "source", field + ".source", true, "\"store/shots/ship.png\"");
            var crop = Numbers(e, "crop", 3, field + ".crop", "[0, 40, 2560] (left, top, width)");
            if (crop is [_, _, < 1]) Error(field + ".crop", "its width is less than 1.", "give left, top and width in the snapshot's pixels, for example [0, 40, 2560].");
            var cover = new List<(IReadOnlyList<int>, string)>();
            const string rectangle = "[0, 0, 900, 26] or [0, 0, 900, 26, \"#101418\"] (left, top, width, height, color)";
            if (e.TryGetProperty("cover", out var c) && c.ValueKind != JsonValueKind.Null)
            {
                if (c.ValueKind != JsonValueKind.Array) Error(field + ".cover", $"it is a {Kind(c)}, not a list.", $"write it as a list of rectangles, each {rectangle}.");
                else
                    for (var i = 0; i < c.GetArrayLength(); i++)
                    {
                        var (r, at) = (c[i], $"{field}.cover[{i}]");
                        var parts = r.ValueKind == JsonValueKind.Array ? r.EnumerateArray().ToList() : new List<JsonElement>();
                        var color = parts.Count == 5 && parts[4].ValueKind == JsonValueKind.String ? parts[4].GetString()! : "#080c10";
                        var box = parts.Take(4).Select(Whole).ToList();
                        if (parts.Count is not (4 or 5) || (parts.Count == 5 && parts[4].ValueKind != JsonValueKind.String) || box.Contains(null) || box[2] < 1 || box[3] < 1)
                            Error(at, "it isn't a rectangle.", $"write {rectangle}.");
                        else if (Color(color, at)) cover.Add((box.Select(n => n!.Value).ToList(), color));
                    }
            }
            ArtTitle? title = null;
            if (e.TryGetProperty("title", out var t) && t.ValueKind != JsonValueKind.Null)
            {
                if (t.ValueKind != JsonValueKind.Object) Error(field + ".title", $"it is a {Kind(t)}, not an object.", "write it like \"title\": { \"lines\": [\"MY MOD\"], \"height\": 72 }.");
                else
                {
                    Fields(t, field + ".title.", ArtTitleFields);
                    var lines = StringList(t, "lines", field + ".title.lines", "[\"MY MOD\"]");
                    if (lines.Count == 0) Error(field + ".title.lines", "it has no text.", "write each line of the title, for example [\"MY MOD\"].");
                    var height = t.TryGetProperty("height", out var h) ? Whole(h) : null;
                    if (height is not >= 8 || height > size?.Height) Error(field + ".title.height", "it isn't a whole number from 8 to the picture's height.", "give a capital letter's height in the finished picture, for example \"height\": 72.");
                    var bar = String(t, "bar", false, "\"right\"", field + ".title.bar") ?? "none";
                    if (!ArtBars.Contains(bar)) Error(field + ".title.bar", $"\"{bar}\" isn't a side.", $"use one of {string.Join(", ", ArtBars)}.");
                    title = new(lines, String(t, "subtitle", false, "\"OPENS DOORS\"", field + ".title.subtitle"), height ?? 8,
                        Numbers(t, "center", 2, field + ".title.center", "[990, 140] (across, down)"), bar);
                }
            }
            var caption = String(e, "caption", false, "\"The new door\"", field + ".caption");
            return size == null || file == null || source == null ? null : new ArtPicture(size, file, source, crop, cover, title, caption);
        }

        // ---- small readers ----

        /// <summary>A whole number a picture can use, else null.</summary>
        static int? Whole(JsonElement e) => e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var n) && n is >= -100_000 and <= 100_000 ? n : null;

        List<int>? Numbers(JsonElement obj, string name, int count, string field, string example)
        {
            if (!obj.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null) return null;
            var numbers = v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(Whole).ToList() : new List<int?>();
            if (numbers.Count == count && !numbers.Contains(null)) return numbers.Select(n => n!.Value).ToList();
            Error(field, $"it isn't a list of {count} whole numbers.", $"write it like \"{name}\": {example}.");
            return null;
        }

        bool Color(string text, string field)
        {
            if (Regex.IsMatch(text, @"^#[0-9a-fA-F]{6}\z")) return true;
            Error(field, $"\"{text}\" isn't a color.", "write # and six digits, for example \"#d98f40\".");
            return false;
        }

        void Fields(JsonElement obj, string prefix, string[] known)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var prop in obj.EnumerateObject())
            {
                if (!seen.Add(prop.Name))
                    Error(prefix + prop.Name, "it is given twice.", "keep one of them.");
                if (known.Contains(prop.Name, StringComparer.Ordinal)) continue;
                var near = known.Select(k => (k, d: Args.Distance(prop.Name.ToLowerInvariant(), k.ToLowerInvariant()))).OrderBy(x => x.d).First();
                var fix = near.d <= 3 ? $"did you mean \"{near.k}\"?" : $"remove it. The fields here are: {string.Join(", ", known.Where(k => k != "$schema"))}.";
                Error(prefix + prop.Name, "it isn't a field sf-mod-build knows.", fix);
            }
        }

        string? String(JsonElement obj, string name, bool required, string example, string? field = null)
        {
            field ??= name;
            if (!obj.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null)
            {
                if (required) Error(field, "it is missing.", $"add \"{name}\": {example}.");
                return null;
            }
            if (v.ValueKind != JsonValueKind.String)
            {
                Error(field, $"it is a {Kind(v)}, not a string.", $"write it in quotes, for example \"{name}\": {example}.");
                return null;
            }
            var s = v.GetString()!;
            if (s.Trim().Length == 0)
            {
                Error(field, "it is empty.", $"give a value, for example \"{name}\": {example}" + (required ? "." : ", or leave it out."));
                return null;
            }
            return s;
        }

        bool Bool(JsonElement obj, string name, bool fallback, string? field = null)
        {
            if (!obj.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null) return fallback;
            if (v.ValueKind is JsonValueKind.True or JsonValueKind.False) return v.GetBoolean();
            Error(field ?? name, $"it is a {Kind(v)}, not true or false.", $"write true or false without quotes, for example \"{name}\": true.");
            return fallback;
        }

        List<string> StringList(JsonElement obj, string name, string field, string example)
        {
            if (!obj.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null) return new List<string>();
            return StringListOf(v, field, example, $"\"{name}\": ");
        }

        List<string> StringListOf(JsonElement v, string field, string example, string before = "")
        {
            var list = new List<string>();
            if (v.ValueKind != JsonValueKind.Array)
            {
                Error(field, $"it is a {Kind(v)}, not a list.", $"write it as a list, for example {before}{example}.");
                return list;
            }
            var i = 0;
            foreach (var e in v.EnumerateArray())
            {
                if (e.ValueKind == JsonValueKind.String && e.GetString()!.Trim().Length > 0) list.Add(e.GetString()!);
                else Error($"{field}[{i}]", e.ValueKind == JsonValueKind.String ? "it is empty." : $"it is a {Kind(e)}, not a string.", $"write each entry as a string, for example {example}.");
                i++;
            }
            return list;
        }

        string? Folder(JsonElement obj, string name, string fallback, string? field = null)
        {
            field ??= name;
            var value = String(obj, name, false, $"\"{fallback.Replace('\\', '/')}\"", field) ?? (obj.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? null : fallback);
            if (value == null) return null;
            var full = PathOf(value, field);
            if (full != null && System.IO.File.Exists(full))
            {
                Error(field, $"{full} is a file, not a folder.", "give a folder name, relative to sfmod.json.");
                return null;
            }
            return full;
        }

        /// <summary>A path from the file made absolute (relative to the sfmod.json folder); / and \ both work.</summary>
        string? PathOf(string value, string field)
        {
            if (value.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || value.Contains('*') || value.Contains('?'))
            {
                Error(field, $"\"{value}\" isn't a usable path (it has a character paths can't hold, or a wildcard).", "give one plain path, relative to sfmod.json.");
                return null;
            }
            var native = value.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar);
            // a trailing separator is dropped (a drive or file-system root keeps its own), so "dist/" and "dist" are one
            // path to every check: on Linux, a link spelled "dist/" is followed by lstat, readlink and recursive delete
            try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(folder, native))); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            {
                Error(field, $"\"{value}\" isn't a usable path ({e.Message}).", "give one plain path, relative to sfmod.json.");
                return null;
            }
        }

        /// <summary>True when the value ends in / or \, so it names a folder: PathOf drops that separator, so a field that
        /// takes a file checks it here, and "LICENSE/" stays an error as it was before the drop.</summary>
        static bool NamesFolder(string value) => value.EndsWith('/') || value.EndsWith('\\');

        /// <summary>False (with a PROBLEM) when a command part holds a control or format character (a tab, line break,
        /// CR, ESC, a bidi mark): validate prints each command on its runs: line for the user to read before a build,
        /// and such a character could make that line show a different command from the one that runs.</summary>
        bool Printable(string text, string field)
        {
            if (!text.Contains('\t') && Common.OneLine(text) == text) return true;
            // name the first such character, so a soft hyphen or a variation selector isn't called a control character
            var at = Enumerable.Range(0, text.Length).First(i => text[i] == '\t' || Common.Hidden(text, i));
            var code = char.IsHighSurrogate(text[at]) && at + 1 < text.Length && char.IsLowSurrogate(text[at + 1])
                ? char.ConvertToUtf32(text[at], text[at + 1]) : text[at];
            var what = char.IsControl(text[at])
                ? $"a control character (U+{code:X4}: a tab, line break, carriage return, escape or the like)"
                : $"an invisible character (U+{code:X4}: a format mark, filler, variation selector or unassigned code point)";
            Error(field, $"it holds {what}, which could make validate's runs: line show a different command from the one that runs.",
                "remove the character; a command and its arguments are plain text on one line.");
            return false;
        }

        /// <summary>True when every {placeholder} in the text is one of the allowed ones.</summary>
        bool Placeholders(string text, string field, string[] allowed)
        {
            var ok = true;
            foreach (Match m in Regex.Matches(text, @"\{([^{}]*)\}"))
            {
                var name = m.Groups[1].Value;
                if (allowed.Contains(name, StringComparer.Ordinal)) continue;
                ok = false;
                var near = allowed.Select(k => (k, d: Args.Distance(name.ToLowerInvariant(), k))).OrderBy(x => x.d).First();
                Error(field, $"{{{name}}} isn't a placeholder here.",
                    (near.d <= 2 ? $"did you mean {{{near.k}}}? " : "") + $"The placeholders here are {string.Join(" ", allowed.Select(a => "{" + a + "}"))}.");
            }
            var stripped = Regex.Replace(text, @"\{[^{}]*\}", "");
            if (ok && (stripped.Contains('{') || stripped.Contains('}')))
            {
                Error(field, $"\"{text}\" has a {{ or }} that doesn't make a placeholder.", "check the braces: placeholders look like {version}.");
                ok = false;
            }
            return ok;
        }

        /// <summary>What the build does to an output folder, for messages: stage is emptied, while dist and
        /// creations-out only have the files earlier builds made there replaced.</summary>
        static string Clears(string field) => field == "stage" ? "which the build empties" : "where the build deletes and replaces the files it made earlier";

        /// <summary>True when <paramref name="inner"/> is inside <paramref name="outer"/> (not the same folder).</summary>
        bool IsUnder(string inner, string outer)
        {
            var o = Path.TrimEndingDirectorySeparator(outer);
            if (!Path.EndsInDirectorySeparator(o)) o += Path.DirectorySeparatorChar; // a drive root keeps its "\"
            var i = Path.TrimEndingDirectorySeparator(inner);
            return i.Length > o.Length && i.StartsWith(o, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }

        bool SamePath(string a, string b) =>
            string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    static bool IsScriptSource(string name) => name.TrimEnd().EndsWith(".psc", StringComparison.OrdinalIgnoreCase);

    static bool GoodFileName(string name) =>
        name.Trim().Length > 0 && name.IndexOfAny(new[] { '<', '>', ':', '"', '|', '?', '*' }) < 0 && !name.Any(char.IsControl) && name.Trim() == name;

    static string Kind(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => "object",
        JsonValueKind.Array => "list",
        JsonValueKind.String => "string",
        JsonValueKind.Number => "number",
        JsonValueKind.True or JsonValueKind.False => "true/false value",
        JsonValueKind.Null => "null",
        _ => "value",
    };
}
