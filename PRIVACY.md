# Privacy

sf-mod-build runs on your own computer. It collects no data and sends nothing anywhere.

## What it does not do

- It makes no network connections of its own.
- It has no telemetry, analytics, crash reporting or update checks.
- It never changes a game file, and it refuses a dist, stage or creations-out folder inside the game's folder, so it
  never builds, packs or deletes files there. (A `--log` file or a `zip.folder` goes wherever you point it.)

## What it reads

- your project: `sfmod.json`, the Papyrus sources, the assets folders, the builder project and the files `steps` and
  `builder.prebuilt` name;
- the game's folder, to find the Creation Kit's Papyrus compiler, Archive2 and the script sources zip: it looks at the
  Steam registry keys (`HKEY_CURRENT_USER\Software\Valve\Steam` and the `HKEY_LOCAL_MACHINE` Steam keys), Steam's
  `libraryfolders.vdf` and the usual Game Pass folders, or the folder you give with `--game`;
- the folders on `PATH`, to find `dotnet`, `sf-mod-check` and the programs your `builder.command` and `steps` name;
- for `doctor`: the game's Data folder and the INI files in your `Documents\My Games\Starfield` folder (or the folder
  you give with `--my-games`). `doctor` only reads them.
- for `kit`: the zip you give it, the checksum file, the texts, field notes and pictures your `kit` section names, the
  console archives in creations-out, and the folder you give with `--update`;
- for `public-copy`: your project's shared files, your words file and every file in the public folder that isn't listed
  in `ignored`;
- for `art`: your snapshots and your font files.

## What it writes

- In your mod's folder: `.build` (compiled scripts and staged files), `dist` (the plugin and the archives),
  `creations-out` with `"xbox": true`, the zip (in `zip.folder`, by default the mod's folder), and small made-lists
  (`.sf-mod-build-made`) that name the files it made in `dist` and `creations-out`, so it never deletes a file it didn't
  make. The folder names come from `sfmod.json`.
- While a step hasn't ended OK, a small mark file: `compile-unfinished.txt` in the stage folder,
  `voice-unfinished.txt` in `voice.out`, `dist-unfinished.txt` beside `dist`. The one `pack` writes lists the
  `steps.afterPack` commands it started, as `sfmod.json` gives them.
- The game's script sources, copied once from the Creation Kit's own zip to `%LOCALAPPDATA%\sf-mod-build\vanilla\`
  (on Linux `$XDG_DATA_HOME/sf-mod-build/vanilla/`, by default `~/.local/share/sf-mod-build/vanilla/`). That copy is the game's data from your own install; it stays on your
  computer. Delete the folder at any time and the next compile makes it again.
- With `rename --write` or `retarget --write`: the changes each one lists, in the source files of the folder you give
  it. With `bump --write`: the lines it lists, in `sfmod.json` and the files its `bump` section names. Without
  `--write` none of the three writes into your project.
- With `kit`: a new folder you name with `--out`, holding copies of the zip or its files, your texts, fields and
  pictures, and `MANIFEST.txt`. With `kit --archive`: it copies that folder to the one you name with `--to`, proves the
  copy, then deletes the kit folder. `MANIFEST.txt` holds the text you give with `--uploaded`.
- With `public-copy --write`: the shared files, into the folder you give with `--to`. It deletes nothing there.
- With `art --write`: the pictures, into `art.out` in your mod's folder (by default `store/pictures`); a picture of the
  same name there is replaced.
- A log file, only when you ask for one with `--log <file>`. The log lists the paths of your mod, the game and the
  tools it ran, so it can include your Windows user name; read it before you share it. `--verbose` prints the same
  lines on the console instead.

## Other programs it starts

It starts the programs your project names, and nothing else: the Creation Kit's Papyrus compiler and Archive2, `dotnet`
(for the `builder.project` builder), your `builder.command` program, the commands in `steps`, and `sf-mod-check` for the
last step. When you name a checker (`--checker` or `check.checker`), the plugin step also runs it once with `--version`
and, if it is 0.15.0 or later, gives its path to the builder (as `BUILDKIT_SFMODCHECK`), so BuildKit's gap check runs
`sf-mod-check gap` inside the builder. They run on your computer with your account's rights. What they do is covered by their own documents:
`dotnet` restores the builder's nuget packages (BuildKit and Mutagen in the starter project) from nuget.org on the
first build, which is a download from nuget.org and not something sf-mod-build sends. A builder or a step you write
yourself can do anything its code does, so read it before you run it.

## Personal data

sf-mod-build handles none. Its output shows the file names and folder paths of your project; if you post the output
somewhere, check those paths first (they can include your Windows user name).

## Downloading it

Downloading sf-mod-build from GitHub is covered by GitHub's own
[privacy statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement). The tool
and the template install from the downloaded files, with nothing fetched from the network when you install with
`--add-source`. The author receives only the public download counts GitHub shows.

## Questions

Open an issue at https://github.com/taosecurity/sf-mod-build/issues.
