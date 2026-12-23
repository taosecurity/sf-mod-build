# sf-mod-build: audits

## Release review of 0.12.2 (2026-12-23)

- Two reviews ran on the changes from v0.12.1 to f578b72: a code review at high effort and a security review, both on Opus. The code review was also told to report small points and problems older than this release. They ran after a bug hunt that found nothing blocking. After f578b72 only this section and the date in the CHANGELOG were added.
- The code review took 6 rounds (4, 1, 2, 2, 1 and 0 blocking). All 10 blocking findings were about this release's text in the README, CHANGELOG and AGENTS.md. None was about the new BuildKit pin or its tests.
  - Who should act, and how (rounds 1, 3, 4 and 5): the text didn't name every affected BuildKit version, or the armor addon case that needs no `RecordCopy`. It didn't say that BuildKit 0.10.2 leaves out a copied quest's dialogue branches, that the installed starter template needs its own update, or that a project from an older starter needs three lines changed instead of one. All of this is in the CHANGELOG now.
  - New README lines on packing voice files that are already made (rounds 1, 2 and 3) were wrong three times in a row, so they were taken out. That paragraph has its 0.12.1 text again.
- The security review took one round (v0.12.1..f578b72) and found nothing. It read the code and built or ran none of it. The template still pins one exact version of the same package, and nuget.org lists 0.10.2 under the same owner. The change adds no package source, build script or workflow change.
- The main findings judged not blocking are left in 0.12.2:
  - BuildKit's warnings about text that may not fit on the screen show only with `--verbose` or `--log`.
  - A project you already have keeps the comment "BuildKit 0.9.1 is built and tested with ..." above its pins after you change them. It changes nothing in the build.
  - A builder with the old `Quests.Fragments(quest)` call doesn't compile with BuildKit 0.10.2. The error names the new call.
  - The test that compares the docs with the pins fails when the built tests are run outside the repo.

## Release review of 0.12.1 (2026-12-22)

- Two reviews ran on the changes from v0.12.0 to the release: a code review at high effort and a security review, both on Opus. The code review was also told to report small points and problems older than this release. They ran after a bug hunt that found and fixed one problem first: in a mod with voice lines and nothing else to pack, `zip` ended OK with the plugin alone when Wwise had made nothing in the first `voice` run.
- The code review took 9 rounds (6, 4, 2, 3, 2, 1, 0, 2 and 0 blocking). Most blocking findings were about the marks that a failed or stopped step now leaves, so that the later steps refuse its files.
  - Older faults of the same kind, found in rounds 1 to 6 and fixed: `compile` that couldn't empty its stage folder, or was stopped while it did; `check` and `voice` that took the plugin a failed step had left or changed; and `voice` that couldn't read a WAV, replace its list of lines or list the lines.
  - Faults in this release's own new code (rounds 1 to 4), never in a released version: `plugin` could delete a user's file in dist that had the name of an earlier build's file, the builder found a leftover list in dist, `compile` could write its mark through a link to a file outside the mod, and `plugin` could end OK and still leave its mark. These fixes made the code simpler: the marks no longer hold names, commands or paths.
  - Lines in the README, AGENTS.md and PRIVACY.md that weren't true (rounds 1, 2, 4, 5 and 8).
- After round 6, `voice` and `compile` were changed to write their marks in one place, before they change anything on disk, instead of at one exit after another. Round 7 (v0.12.0..cb8e582) read that change and found nothing blocking.
- After round 7, `voice` was changed once more: it now keeps its mark when a new line or recording is waiting and it finds no Wwise. Before, `pack` run by itself then packed the old take. Round 8 (v0.12.0..97a7e3e) read that change. Its two blocking findings were lines in the docs that weren't true, one of them in this file. Round 9 (v0.12.0..c79acc5) read those corrections and found nothing blocking.
- The security review took two rounds (v0.12.0..cb8e582 and v0.12.0..c79acc5) and found nothing. It read the code and ran nothing. It checked these and found each safe:
  - A link in the place of a mark is removed or refused, so no mark is written through it to another file.
  - What a mark holds is fixed text with no path or name in it. It is only compared, never used as a path or given to a program.
  - Emptying a folder removes a link in it as a link and doesn't follow it. The names in dist's made list are still only plain file names, matched against what is really in dist.
  - `repack` tests an archive inside a zip after its checks of the entry names, and unpacks nothing to do so.
  - The programs the steps start get their arguments as before, and only a program that sf-mod-build started itself is stopped at its time limit.
  - The marks sit outside the folders that `pack` and `zip` take files from.
- The main findings judged not blocking are left in 0.12.1:
  - `compile` and `voice` leave no mark when they are refused before they change anything, such as when the game folder or sf-mod-check isn't found. `pack` run by itself then packs what the last good run made. In the same way, `zip` run after a `pack` that was refused at its start takes the last good archives with no WARNING. The README says both.
  - `pack` doesn't notice that `voice` was never run or that a WAV is newer than its last run, and it takes the `.pex` of a script that was removed from the project after the last `compile`.
  - `kit` also refuses an older, tested zip while dist has the mark of a failed step.
  - After a failed `steps.afterPack` command that changed a console archive in creations-out, `plugin` and then `kit --site creations`, with no `pack` between them, takes that archive. The README says so.
  - `description --check` misses a forbidden text that shares only a part with an allowed name.
  - By its code, `pack` with nothing to pack can write and delete its mark through a junction in a folder above dist. The mark's name and text are fixed, and `plugin` refuses such a project.
  - `public-copy --write` copies `dist-unfinished.txt` when dist is inside a shared folder and a step had failed. The next `public-copy` names the file.
  - A few messages could be clearer, such as the general `CANNOT RUN` line when another program holds `dist-unfinished.txt`.

## Release review of 0.12.0 (2026-12-22)

- Two reviews ran on the changes from v0.11.0 to the release: a code review at high effort and a security review, both on Opus. The code review was also told to report small points and problems older than this release. They ran after a bug hunt that found and fixed one small problem first: `art` counted a problem with `art.font` twice.
- The code review took 11 rounds (6, 4, 3, 4, 1, 1, 1, 1, 0, 1 and 0 blocking). Most blocking findings were in two of the three new commands, `kit` and `public-copy`.
  - `kit` (rounds 1, 2, 3, 5 and 8): it refused some good mods (one without archives that has `"xbox": true`, one whose zip has a plugin that `sfmod.json` doesn't name) and never found an old text with `{version}` in its file name. A README example filed a kit in a folder already in use. When `zip.name` has no `{version}`, the page fields could name a newer version than the zip's; that now gets a WARNING. A zip that `repack` wrote under a new name was refused with advice that didn't help.
  - `public-copy` (rounds 1 to 4, 6 and 7): a wrong name in `leaveOut` was ignored, so the file it meant was shared. The search for private words missed words in several encodings, a name of two words across a line end, and a word with a comment after it. After three rounds with findings there, the search was made simpler, and the help and README now name what it can still miss.
  - `art` (round 2): a crop that ends exactly at the snapshot's edge could come out with a blurred edge.
  - Older code, fixed too: round 1 found that `voice` could keep rejected Xbox and PlayStation copies after a failed run, and round 4 that `pack` left a cut-short archive when Archive2 failed, which `zip` run by itself then packed.
- After round 9 and the first security round, `zip` and `kit` were changed to refuse any archive that isn't whole, because a `pack` stopped with Ctrl+C left a cut-short one too. Round 10 found that this check refused a good archive made without file names (Archive2's `-nostrings`), which is accepted again. Round 11 (v0.11.0..54668d4) read that fix and found nothing blocking.
- The security review took two rounds (1 and 0 blocking).
  - Round 1 found that a crafted zip could make `kit --site creations` write a `.ba2` outside the `--out` folder. `kit` is new in 0.12.0, so no released version has this. Each name `kit` takes out of a zip is now checked first, as `repack` does.
  - Round 2 (v0.11.0..54668d4) found nothing. It read that fix and the check for whole archives too.
- The main findings judged not blocking are left in 0.12.0:
  - `pack` run by itself after a failed `voice` run packs the voice files that run left. It is a Known limits line in the README, and 0.11.0 does it too.
  - A cut-short archive made without file names is taken, because there is no list of names to check. `pack` never makes such an archive.
  - `kit --update` doesn't name a text you took out of the `kit` section, and by its code doesn't compare the page fields.
  - `kit --site creations` can't notice an Xbox archive packed from other textures than the tested build's.
  - On Windows, `kit --out .` and `kit --archive --to .` fail when run from inside the empty folder they name. Nothing is made or moved.
  - By their code, `kit` takes a file outside the mod's folder and `public-copy` a path inside `.git` when `sfmod.json` names one. Neither was tried. As the README says, build only an `sfmod.json` you trust.
  - On Windows, `public-copy` keeps a shared file's old name when only its letter case changed. On Linux, it doesn't handle names that differ only by letter case.
  - `art` doesn't remove old pictures from `art.out`, and doesn't refuse an `art.out` in a folder the build packs or empties. The default, `store/pictures`, is safe.
  - `art` can load `libSkiaSharp.dll` from the current folder when the file is missing beside the program, so keep the two together.
  - `kit`, `public-copy` and `art` write less to the `--log` file than to the screen.

## Release review of 0.11.0 (2026-12-22)

- Two reviews ran on the changes from v0.10.0 to the release: a code review at high effort and a security review, both on Opus. They ran after a bug hunt that found and fixed one small problem first: `bump` listed a wrong number (0) beside its PROBLEM when `bump.number` can't hold the new version.
- The code review took 12 rounds (6, 8, 1, 2, 2, 1, 3, 1, 1, 1, 1 and 0 blocking). The findings were in the three new features: `bump`, a part's own files and archives, and `description --check`.
  - Rounds 1 to 4 found places where `bump` read a version wrongly (a place such as `{version}.0`, or 1.2 found in the front of 1.2.5) or said nothing was left while a web page or a `VERSION` file held the old version. Round 7 found that `bump --write` took the execute mark off a shell script on Linux; `rename` and `retarget` have that fix too.
  - Rounds 1 and 2 also found that a part's `"compression": "none"` was ignored in one case, that the Creations check command of a part didn't name its master's folder, and that `pack` could delete a user's own console archive that had a part's name.
  - Rounds 4 to 8 each found a good page that `description --check` called wrong. Four of its keys (`listIntro`, `header`, `sections` and `itemEnd`) were taken out instead of being patched again, so 0.11.0 checks fixed lines, stray brackets, forbidden text and nested lists, and compares with the live text. Round 9 found that a file that isn't UTF-8 passed with a forbidden mark in it; such a file is now refused.
  - Rounds 10 and 11 found that `pack`, with a Creations set for each plugin, deleted a user's own file at the top of creations-out, or in a folder there with a plugin's name. Both now stop `pack`, and nothing is deleted.
  - Round 12 (v0.10.0..132fcde) found nothing blocking.
- The findings that rounds 11 and 12 judged not blocking are left in 0.11.0:
  - `description --check` misses a forbidden text that holds an allowed name (`"allowed": ["[TOAST]"]` with `"forbidden": ["[TOAST] internal"]`), because allowed names are taken out first.
  - `rename`, `retarget` and `bump` might fail with `--write` on a drive that refuses a change of permissions. It wasn't reproduced: WSL's default mount of a Windows drive works, and a network share wasn't tested.
  - `pack` replaces a user's own files in creations-out in a folder named like a plugin when `zip.folder` is that folder or inside it. It is a Known limits line in the README.
- The security review took one round (v0.10.0..132fcde) and found nothing at high confidence. It checked these and found each safe:
  - `bump` writes only to files inside the mod's folder that `sfmod.json` names, refuses a link on the way, and takes only digits and dots as a version.
  - The names of parts can't hold a path, and the names in a part's `files` go through the same checks as `zip.files`, so no zip entry can point outside the folder it is unpacked in.
  - What `pack` deletes in creations-out is only plain files, in folders that aren't links and that its own list names.
  - `description --check` only reads the files given on the command line, and writes nothing.
  - Archive2, the only program the new code starts, gets quoted arguments with no shell.
  - Its two notes were judged missing safeguards rather than holes, since a project's `sfmod.json` can already run programs at build time. A plugin's folder in creations-out that is a junction isn't refused when `zip.folder` points at it. A plugin named `...esm` puts its Creations set one folder up, which is still inside the mod.

## Release review of 0.10.0 (2026-12-22)

- Two reviews ran on the changes from v0.9.0 to the release: a code review at high effort and a security review, both on Opus. They ran after a bug hunt that found and fixed two small problems in the new `retarget` command first: a program whose target is set in `Directory.Build.props` got no "no RollForward" line, and the steps it printed didn't say to put the SDK version in.
- The code review took nine rounds (8, 8, 3, 2, 1, 1, 1, 1 and 0 blocking). Every blocking finding was in `retarget`; none was in `voice.spoken`, the `rename` fixes or the workflows.
  - Rounds 1 and 2 found places that name the old .NET version and weren't listed, and edits that changed too much, so round 2 cut two options (`--package` and `--runtimeconfig`) instead of patching them again. Packages are now listed with their versions.
  - Rounds 3 and 4 found more forms and kinds of file that weren't listed, advice about `global.json` that could stop CI or replace a tool's own settings, and a test that failed on Linux. The README now names every kind of file `retarget` searches.
  - Rounds 5 to 7 each found a workflow that still needed the old .NET where the edit or the advice was wrong. `retarget` now never changes a workflow: it lists the SDK versions there and leaves the choice to the author.
  - Round 8 found that naming one project file moved every other project in its folder too. `retarget` now takes only a folder and says so.
  - Round 9 (v0.9.0..be7f97a) found nothing blocking. Of its three notes, two are a Known limits line in the README; the third is that a mistyped `--to net010.0` is accepted (the dry run shows it).
- The security review took one round (v0.9.0..be7f97a) and found nothing. It checked these and found each safe:
  - `retarget` starts no program, uses no network and writes only to project files and `global.json` files it found itself, skipping links. The text it writes comes only from the checked `--to` and `--sdk` values.
  - `rename` and `retarget` now open their temporary file as new, after deleting anything at that name, so neither writes through a link planted there (the next step left from the 0.9.0 review).
  - The words in `voice.spoken` go to LipGenerator as one quoted argument with no shell, and its keys are only looked up, never used as a path to write.
  - The job that pushes to nuget.org now also runs `actions/setup-dotnet` beside the publishing token, to pin the .NET SDK. The action is pinned to the commit of its v6.1.0 release, the same one that already built the package in 0.9.0, and the job checks out no repo code.

## Release review of 0.9.0 (2026-12-17)

- Two reviews ran on the changes from v0.8.1 to the release: a code review at high effort and a security review, both on Opus. They ran after a bug hunt that found and fixed two problems first: `rename --namespace` left the namespace in `sfmod.json` and the starter builder, and `validate` didn't show `check.movedRefs`.
- The code review took 13 rounds (6, 6, 4, 2, 2, 3, 2, 1, 1, 1, 1, 2 and 0 blocking). Almost every finding was in the new `rename` command, whose job (renaming names across many kinds of files) has many edge cases.
  - Rounds 1 to 3 found that `rename` changed things it should leave alone or missed things it should move. It renamed a plugin's own file name and its archive and ModKey names. It moved nothing when another file or folder was named with a changed name. It missed namespace folders that held only sub-namespaces, and `.psc` files named with the prefix. It treated old names as clashes when the old prefix started with the new one. `check.movedRefs` compared a part zip with the wrong older part. Each was fixed; another file named with a changed name now stops the run with a PROBLEM.
  - Rounds 4 to 7 found smaller cases. A name spelled in two letter cases crashed it. A non-UTF-8 or UTF-16 file holding old names was only warned about (now a PROBLEM, so nothing is half renamed). It missed a script folder in another case, a file with an old name before a dot, and a sub-namespace script saved with a byte order mark. `check.movedRefs` needed sf-mod-check 0.31.0 (the docs said 0.7.0). `"spike"` on a zip named like a release fooled a later compare.
  - Rounds 7 and 8 found most of their findings in code earlier rounds had added, so round 8 cut `--namespace` back instead of patching it again. It now renames `OLD:Script`, moves the script folders and updates `sfmod.json`; every other namespace path is listed with its line for a hand edit.
  - Rounds 9 to 12 found one or two cases each. A saved dry-run report or `--log` file in the project made `--write` refuse; `rename` now skips its own output. Names that `bej-exceptions.txt` or `--keep` lists are now kept in any letter case. A sub-project with its own `bej-exceptions.txt` is now left out with a WARNING to rename it on its own. A `namespaces` entry now follows `--namespace`.
  - Round 13 (v0.8.1..e29a4ab) found nothing blocking. Its one note (a project whose only `bej-exceptions.txt` sits in a subfolder) became clearer docs and a Known limits line.
  - Other notes the rounds judged not blocking are Known limits lines in the README.
- The security review took one round (v0.8.1..57ef7b9) and found nothing at high confidence. It checked these and found each safe:
  - The names `rename` moves files and folders to are built only from letters, digits and `_`, inside folders it found itself, and it skips links.
  - `check.movedRefs` picks the older zip only by its own name pattern in the zip's folder, and passes it to sf-mod-check as a quoted argument with no shell.
  - `console-made.json` is read as plain text pairs and is covered by the voice step's existing refusal of links.
  - Its one candidate (`rename --write` writes its temp file without first checking for a link at that name) was judged a missing safeguard rather than a hole, since a project's `sfmod.json` can already run programs at build time. Opening the temp file as new, as `repack` and `zip` do, is a next step.

## Release review of 0.8.1 (2026-12-10)

- Two reviews ran on the changes from v0.8.0 (origin/main 3a7d2d5) to the release: a code review at high effort and a security review, both on Opus.
- The code review took four rounds. Round 1 found that the whole release job held the permission to ask GitHub for a nuget.org token (`id-token: write`), so every build step could have used it. The nuget push is now its own job, the only one with that permission. It also found that the API key was written into the script text, so it now goes through an environment variable. Round 3 found that the new job still ran an action pinned only by tag next to the token, and that step was removed. Round 4 found nothing blocking: two notes remain (on Linux, two folders that differ only in letter case, and a warning that names a folder in fixed letter case).
- The security review took four rounds and found nothing at high confidence each time. Its optional hardening note (the key through `env`) was done.
- Each finding was a flaw in the release job's new nuget push, which only runs once nuget.org Trusted Publishing is set up. The tool's own code had no blocking finding.

## Release review of 0.8.0 (2026-12-10)

- Two reviews ran on the changes from v0.7.2 to the release: a code review at high effort and a security review, both on Opus. They ran after a bug hunt that did a full voice build of a made-up mod with the real Wwise and LipGenerator, for both the PC and the consoles.
- The code review took five rounds (1, 1, 2, 1 and 0 blocking).
  - Round 1 found one blocking problem. When no PC line was made, the console voice step emptied `voice.out\work\console` without first emptying `work`. A link or junction on `work` could therefore lead that delete outside the mod's folder. The voice step now refuses a link on `voice.out\work`.
  - Round 2 found one. In `description`, a link written as "text at address" kept a period or comma right after the address, so clicking it opened a broken address.
  - Round 3 found two, both in `description`. Without `--out`, the text went to the console in its code page, so dashes, curly quotes and accented letters came out wrong; it is now UTF-8. A `dropSentences` entry that was only part of a sentence cut the sentence in two and still exited 0; it must now be a whole sentence.
  - Round 4 found one. A whole list item couldn't be left out, and leaving out a list's first item joined the list to the paragraph above. A whole line now goes with its indent and one line break.
  - Round 5 (v0.7.2..a107af6) found nothing blocking.
- The security review took one round (v0.7.2..a107af6) and found nothing. It checked these and found each safe:
  - `repack` copies entries stream to stream, never unpacking anything to disk, and refuses unsafe entry names and links.
  - Every console voice path is built from the checked voice-line list or the mod's own assets.
  - Every folder the voice step and pack delete or read is checked for links.
  - Process arguments are quoted, and the Wwise source list is XML-escaped.
  - The git call runs with `core.fsmonitor` empty and `protocol.allow=never`.
- What 0.8.0 adds:
  - Console voice with `"xbox": true` (WEM Opus copies for Xbox and PlayStation 5, packed into `Main_xbox` and `Main_ps`, plus `Textures_ps`).
  - `compile --check-only --out`.
  - `repack` for the text files of a passed zip.
  - `description` for the Creations Description box.
  - Ride-along fixes for hidden characters, the git call and output folders.
- The reviews also noted small items that wait for a later release, kept as Known limits. Examples: `compile --check-only --out` may point into a packed source folder, and a lone `pack` doesn't check that the console copies match the current PC `.wem`. None of them was judged to break normal use or security.

## Release review of 0.7.2 (2026-12-04)

- Two reviews ran on the changes from v0.7.1 to the release: a code review at high effort and a security review, both on Opus, after a bug hunt on the new build. The bug hunt found nothing blocking. A full voice run needs Wwise and couldn't be done, so only the voice step's new refusal was checked there.
- The code review took three rounds. Round 1 found one blocking problem: the voice step checked links only on the way to `voice.out\data`, but its old-file sweep walks everything under data, so a link deeper inside (such as `data\Sound`) could lead the deletes outside the mod's folder. The step now refuses a link anywhere inside data. Round 2 found one: the refusal's single "Fix:" text was wrong for a link inside data or a folder that couldn't be read. Each cause now gets its own fix text, and a folder under data that can't be read is refused instead of skipped. Round 3 (v0.7.1..2056ecd) found nothing blocking; its one wording note on the CHANGELOG example was fixed in a docs-only commit (ebd3570).
- The security review took one round (v0.7.1..ebd3570) and found nothing.
- What 0.7.2 fixes: `zip` reads the time of the mod's last commit with git's signature checks and file-system monitor turned off, so a mod whose own `.git` folder sets `log.showSignature` and a `gpg.program` no longer makes `zip` run that program. The README and AGENTS.md now say that a mod's own `.git` folder is trusted input too. The voice step checks every folder it deletes in the way dist, stage and creations-out are checked, and refuses a link or junction on the way to `voice.out`, on or inside its data folder, and a `voice.out` inside the game's folder, before it deletes anything.
- The reviews also noted small items, mostly older than 0.7.2, that wait for a later release (among them per-cause fix texts for the dist, stage and creations-out refusals, and invisible Unicode characters that the `runs:` lines don't escape yet); none of them was judged to break normal use or security in this release.

## Release review of 0.7.1 (2026-12-03)

- Two reviews ran on the changes from v0.7.0 to the release: a code review at high effort and a security review, both on Opus, after a bug hunt on the release build.
- The bug hunt found one blocking problem: the README said validate's `runs:` lines show every command a build runs, but the checker named in `check.checker` also runs, and the `check:` line printed `check.args` as it was. That line now escapes control characters, and the README and AGENTS.md say to read it too.
- The code review took four rounds. Round 1 found three blocking text problems (wording about tabs, which fields the loader refuses, and the voice-only Main message), all fixed. Round 2 found one: invisible format characters above U+FFFF (the Unicode tag characters) slipped past the check, fixed in `Common.OneLine`. Rounds 3 (v0.7.0..28a536c) and 4 (v0.7.0..95ff024) found nothing blocking; round 4's one wording note about tabs was fixed in a docs-only commit (cab7e67).
- The security review took two rounds. Round 1 (v0.7.0..28a536c) found one blocking problem: a terminal escape sequence in a `zip.files` target could move the cursor back and overwrite the real command on a `runs:` line. Validate now escapes every line it prints. Round 2 (v0.7.0..cab7e67) found nothing.
- What 0.7.1 fixes: a carriage return, escape or other control or invisible format character in `builder.command`, `builder.args` or a `steps` entry of sfmod.json is refused with a PROBLEM that names the field, and validate escapes every line it prints, so a downloaded sfmod.json can't show one command while another one runs. It also carries small fixes: pack prints a line for the PS5 copy of the Main archive, validate prints the Wwise line only when the voice section has a `source` folder, a voice-only mod with an archive of suffix `Main` fails at validate instead of at pack, the `--masters-dir` error names the right command, and the starter project pins BuildKit 0.6.3.
- The reviews also noted small items, mostly older than 0.7.1, that wait for a later release; none of them breaks normal use or security.
