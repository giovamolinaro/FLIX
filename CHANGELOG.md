# Changelog

## Unreleased

Not yet released. Development branch `sviluppo-personalizzato`, consolidated at `6599ca5713199f06ac3b628d37d5af0b05e7e209`. E.2.8 catalogs 313/313 conversion cells PASS on Flip-Lab baselines (27 Nov 2026). Unreleased working tree may include E.2.7-E27 XML DTD hardening (`SafeXml`). **PUBLIC_RELEASE: NO-GO.** Documentation: STEP 221 (Dec 2026) aligned repo docs to definitive **G-220**; STEP **221.2** (Dec 2026) corrects residual contradictions (M7 lab vs Full MSIX primary, gates/FV, STEP 219 evidence, branding VERIFY) without changing code. Primary distribution **Full MSIX**; Inno/sparse suspended as primary; STEP 219 = feasibility only. M7 laboratory Setup Manager implemented in-tree with historical collaudo — **not** production-qualified; **Full MSIX** target still open. See [Publication status](docs/PUBLICATION-STATUS.md).

- Complete the identity: `Flix.exe`, assembly product FLIX, progress window **FLIX — Conversione**, parent menu **Converti con FLIX**, namespace `Flix`, project `src/Flix/Flix.csproj`.
- *(Rebranding storico:)* Register `flix-xf.ico` only on the parent menu when that asset shipped beside `Flix.exe`. Current parent branding: **VERIFY** (**G-VIS-ICO**). Destination icons are `flix-menu-*-premium-v2.ico`.
- FLIX-UI-REFINEMENT, uncommitted: the XF monogram is cropped from the approved artwork and drawn as a light body with a dark contour, because a static menu `Icon` does not switch with the theme. Premium icons keep their artwork and gain the menu sizes 16, 20, 24, 32 and 40. On success the M4 window shows 100%, the button reads Chiudi, and it stays open until the user closes it. Open Folder and the 3.2 second timer are gone.
- FlipLab collaudo of that UI package, still not a visual pass of the icons: four menu groups installed and removed, real conversions, source SHA-256 integrity, M4 cancellation, the window staying at 100% until Chiudi, two simultaneous video conversions with two `Flix.exe` and two `ffmpeg.exe` processes, distinct WEBM outputs, no leftover process or `.flix-job-*` folder, and the same registry before and after. Residual defects from that run: the XF monogram on the light theme, premium icons that are hard to read in the submenu, and `ffmpeg.exe` missing from `FLIX-ui-refinement-20261124`.
- FLIX-GRAPHICS-AND-PACKAGING-FIX, uncommitted: `flix-xf.ico` is unchanged *(at that date; current tree: parent branding **VERIFY**)*. Automatic black-on-light and white-on-dark is an architectural block for the static `Icon` value; unregistered solid-ink previews are in `branding/xf-solid-*.png`. Premium frames 16, 20 and 24 are redrawn for the menu; 32 and above stay the previous frames. Explorer has not accepted the new icons. `scripts/Build.ps1 -MediaEngine` stops before publish unless the pinned GPL-3 FFmpeg binary, the GPL-3 license text, and corresponding source of at least 1 MB are all present. The normal publish does not include FFmpeg. *(At the time of this note, before November 2026 M7 laboratory work, M7 had not started; M7 lab Setup Manager was subsequently implemented and collaudato in its historical perimeter — not production-qualified; **Full MSIX** primary path still open.)*
- FLIX-UNIFIED-ICONS TASK 2.1, uncommitted: the 31 destination `flix-menu-*-premium-v2.ico` files in `src/Flix/` are the approved unified family (white sheet, triangular fold, black border, coloured badge, white sigla, three lines). XML badge colour is `#B45309` (5.02:1 on white text); geometry is unchanged. `flix-xf.ico` is unchanged *(at that date; current tree: parent branding **VERIFY**)*. Explorer has not accepted the new icons. The FFmpeg packaging block remains open. *(Same M7 historical note as FLIX-GRAPHICS-AND-PACKAGING-FIX above.)*
- New registry values are `FlixOwner`, `FlixCreatedAncestors`, and preview id `Flix.Convert.Preview` with `FlixPrototype`. Historical names used to recognize and remove this application's own keys live only in `LegacyIdentity`. The original `*\shell\Flip.Convert` menu and a preview owned by someone else stay in place.
- Accept `Flix.exe` from `%LOCALAPPDATA%\Programs\Flix` and from an existing `%LOCALAPPDATA%\Programs\Flip` layout. Write new diagnostic logs under `%LOCALAPPDATA%\Flix\logs` without deleting the old log folder.
- M5.5 document menus and the M6 removal of the wheel, tray, startup, resident host, mutexes and legacy IPC are in this working tree. *(Historical note when written: M7 had not started; subsequently M7 lab was implemented in-tree — not production-qualified.)* The retired installer scripts are archived outside the repository. They are not a FLIX installer. The `Install-FLIP.cmd` of the published 0.5.1 ZIP is a different file, inside that ZIP.
- The working tree no longer contains generated `src/Flix/bin` and `src/Flix/obj`, the previous `app` folder, or the three unused non-premium icons `flix-menu-jpg.ico`, `flix-menu-pdf.ico` and `flix-menu-webp.ico`. Historical local evidence, the old `Flip.exe` output and the unused wheel cover and tick assets are archived outside the repository. *(Historical note when written: M7 had not started; subsequently M7 lab was implemented in-tree — not production-qualified.)*

- M4 (`8c4b758`): Add a central progress window for conversions started from context menus.
- M5.1 (`b0bb71e`): Add the initial PNG context-menu path.
- M5.2 (`61c2666`): Add context menus for the image formats, with dedicated tests and protections.
- M5.3 (`2a44518`): Add PDF, TXT, and data context menus, with dedicated registration and tests.
- M5.4 (`e6cfcf0`): Add audio and video context menus: 8 audio extensions, 7 video extensions, 15 menus in total, and 86 destination commands. Installation depends on a detected local FFmpeg. Destination entries use premium icons. Registry writes use FlipOwner checks and best-effort backup/rollback. Add the dedicated test suite and conversion matrix.
- Isolated real testing of M5.4 (M5.4.6) in the FlipLab Windows account passed in the recorded perimeter: installation of 15 menus; registration of 86 destination commands; WAV and MP4 menus shown; conversions MP4 → MKV, MP4 → MP3, and WAV → MP3; source integrity; output validation and decode; menu removal; absence of the 15 keys after removal; post-removal visual check. That run did not exercise all 86 conversions by hand.

Still open, and not done here: the FlipLab visual check of the XF icon; a hand run of every destination; M7 Setup Manager. The M6 Explorer run already recorded five conversions, cancellation, interprocess concurrency and menu removal.

## 0.5.1

- Fix `Install.ps1` when run directly from the extracted ZIP. After installing the .NET 10 Windows Desktop Runtime x64, extract the entire ZIP, double-click `Install-FLIP.cmd` inside that ZIP, then start FLIP from the Desktop or Start menu shortcut. That command is the installer in the published ZIP. It is not a script of this working tree.
- Detect FFmpeg placed in `%LOCALAPPDATA%\Flip\tools`. Restart FLIP after copying `ffmpeg.exe` to that folder to enable audio and video conversions.
- Default to A4 when converting DOCX to PDF through Pandoc and LibreOffice.
- Explain how to open the wheel in the multiple-conversion window, using the configured shortcut.

## 0.5.0-beta.1

- Add native structured-data conversions for JSON, YAML, XML and CSV (into JSON, YAML, XML, CSV, TXT, HTML, Markdown and PDF) without external dependencies.
- Add audio conversions (MP3, WAV, FLAC, OGG, M4A, AAC) and video conversions/audio extraction (MP4, MKV, WebM, AVI, MOV, plus MP3/WAV audio extraction) powered by local FFmpeg.
- Keep the radial wheel open during active conversions with an animated circular progress arc, radial sweep line, live percentage counter and Escape cancellation.
- Add a GitHub release update check in the tray context menu (`Verifica aggiornamenti su GitHub…`).

## 0.4.0-beta.3

- Add tray Settings with arrow presets and custom single-key capture; default to Down Arrow on new installations.
- Reserve the chosen key during Explorer/Desktop gestures so it does not also reach Explorer; preserve normal keyboard use and pair captured key-up/repeat events.
- Support dragging before the key press and holding the key before starting the drag; cancel stale ordering state and keep the wheel open after key release.
- Keep the original wheel tick and its mute control. Do not change Windows system sounds.
- Create Desktop/Start shortcuts and enable per-user startup by default in the installer, with `-NoShortcuts` and `-NoStartup` opt-outs.
## 0.4.0-beta.2

- Replace Ctrl drag activation with `<>`; migrate old saved choices to `<>`.
- Play the original tick directly from pinned memory; remove the hover debounce and per-sector disk logging.
- Clean LibreOffice read-only lock files only inside validated owned job directories.
- Validate missing CLI option values and stop file lists before following options.
- Add a per-user installer with backup/checksum checks and an explicit-region screen recorder.
- Expand repository audit to historical filenames, new source files and commit metadata; document installation, release gates and reference products.

## 0.4.0-beta.1
- Show every compatible format in a dynamic wheel, including RTF/ODT; add tested FB2/RST document conversions.
- Restore core TXT-to-PDF/images and PDF-to-TXT without Pandoc.
- Slightly more translucent backing, larger outer margin and an original 40 ms tic.
- Harden container/batch bounds, timeout reporting, busy UI and private log rotation.
- Keep isolated LibreOffice profiles short and clean them on exit; add deep-folder conversion coverage and external-tool exit codes after validating LibreOffice 26.8.1.
- Scope development-engine fallback, normalize source paths and remove hidden global shortcuts.
- Prepare clean publication helpers, Italian README and release review; public binary release remains blocked.

## 0.3.0
- Add a tray sound-test command and bounded audio-request diagnostics; retain the existing sound player after intermittent user reports.
- Remove the extra-formats button from the wheel and center the filename/status area.
- Optional startup at Windows sign-in, controllable from the tray menu.
- Desktop and Start-menu shortcut installation/removal commands.
- Quiet background startup without opening a panel or spawning duplicate hosts.
- Original 120 ms wheel sound with mute and persistent preferences.
- Denser charcoal wheel to reduce visual interference from the folder underneath.
- Prevent child-control drag-leave transitions from repeatedly clearing the selected sector.
- Source publication preparation: ignore private files, document dependencies and add build CI.

## 0.2.0
- Real image, PDF and document conversions with collision-safe output beside the source.
- Batch selection and multiple output formats.
- Right/left Ctrl gesture and swapped mouse button support.
- Explanation for incompatible batches.
