# FLIX for Windows

FLIX converts a file on the local machine from the Explorer context menu. Select a file, open **Converti con FLIX**, choose a format, and the progress window **FLIX — Conversione** runs that conversion. When the window closes, the process exits. There is no resident host.

This working tree is not a downloadable release. **PUBLIC_RELEASE: NO-GO.** Approved distribution strategy (**G-220**) is **Full MSIX** (Isolation A LAB profile); Inno/sparse installers remain in the tree but are **suspended** as the primary path until MSIX gates pass. Interactive Setup Manager scripts exist for M7 lab work; they do not replace the MSIX deployment target.

## Build

Install the [.NET 10 SDK for Windows x64](https://dotnet.microsoft.com/download/dotnet/10.0). From the repository root:

```powershell
.\scripts\Build.ps1 -Output C:\path\new\flix
```

The script publishes `Flix.exe` into the folder you pass. If that folder already contains `Flip.exe`, it stops and deletes nothing. Pass a new folder. Building this branch does not produce a public release.

**Default publish today:** framework-dependent (`Flix.exe` needs the .NET 10 Windows Desktop Runtime x64 on the machine).

**Existing script option:** `-SelfContained` (when passed to `Build.ps1`) publishes a self-contained layout for local/lab use. This repository step does not modify `scripts/Build.ps1`.

**Approved distribution target (G-220):** Full MSIX, self-contained x64 — **not** yet qualified for production release (**PUBLIC_RELEASE: NO-GO**).

Project: `src/Flix/Flix.csproj`. Namespace: `Flix`. Target: `net10.0-windows`, x64. Direct libraries: PDFtoImage and PdfPig. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Use

1. Select a file in Explorer.
2. **Converti con FLIX**.
3. Choose an output format shown by the menu.
4. Watch the progress window.
5. The result is a new file beside the source. An existing file is not overwritten.

Historically, M5 menu installation registered the parent verb with `flix-xf.ico` beside `Flix.exe`. Current parent/taskbar branding remains **VERIFY** (**G-VIS-ICO**): `flix-xf.ico` is not present as an approved asset in the working tree. Destination entries use `flix-menu-*-premium-v2.ico`. On success the progress window stays open until Chiudi is pressed.

New installations use menu ids `Flix.Convert.*` and the owner value `FlixOwner`. `LegacyIdentity` recognizes older keys written by this application. It does not remove the protected menu `*\shell\Flip.Convert` or a preview owned by someone else.

`Flix.exe` is accepted from `%LOCALAPPDATA%\Programs\Flix` and, for a layout already present, from `%LOCALAPPDATA%\Programs\Flip`. Laboratory paths use the segment `Flip-Lab` because the collaudo account is still named that way. Conversion flags are `--convert-menu`, `--convert`, and `--files`.

Diagnostic logs of this build go to `%LOCALAPPDATA%\Flix\logs`. An older log folder is not deleted.

## Engines

Native image, text, and structured-data conversions do not need an external program. Audio and video menus are installed only when FFmpeg is detected. Document menus are installed when Pandoc is detected. LibreOffice is a separate optional installation used when a document is rendered to PDF or to an image. A normal `scripts/Build.ps1` publish does not bundle FFmpeg, Pandoc, or LibreOffice.

`scripts/Build.ps1 -MediaEngine` is the only publish mode that copies `tools\ffmpeg.exe`. It stops before publish unless three local files match the pinned GPL-3 build `N-119546-g87b0561c88-20250516`: the executable at SHA-256 `C25CA9014CE4617C6485F803CE74287B0AA77587B2D58525B370D029DBC6EA39`, the GNU GPL version 3 text, and the corresponding source. The license text alone is not enough. That source is not in this repository, so the media package is not produced here. FFmpeg remains optional for native conversions.

The menu shows formats that the detected engines can offer. Windows 10 and Windows 11 are the intended platforms. The light-theme XF monogram and the unified destination icons still need an Explorer check in FlipLab. That check is not a pass.

## Recorded checks

The isolated identity build kept outside this repository, in `FLIX-AUDIT-ARCHIVE-20261124/_local/flix-identity-20261124`, passed 175 input checks and 107 conversion checks. Eight LibreOffice-dependent checks were not executed. Those figures stay with that build.

The validation of this cleanup, on 24 November 2026, used an isolated `Flix.exe` and Pandoc 3.12.1 already present on the machine. Input checks: 175 passed, 0 failed. Conversion checks: 107 passed, 0 failed, 8 not executed because LibreOffice is absent. Those figures belong to that consolidated source. They are not a FlipLab collaudo. Later uncommitted work is recorded in [ROADMAP.md](ROADMAP.md) under FLIX-UI-REFINEMENT, FLIX-GRAPHICS-AND-PACKAGING-FIX, and FLIX-UNIFIED-ICONS TASK 2.1. The second FlipLab run passed the functional checks listed there, including two simultaneous video conversions. It did not accept the light-theme monogram or the premium submenu icons. The unified destination icons have not been checked in Explorer. The formal conversion catalog (E.2.8) is 313/313 PASS on the 27 Nov 2026 Flip-Lab baselines; see [TEST_RESULTS.md](TEST_RESULTS.md). FLIX-FINAL-VALIDATION stays open until Explorer collaudo on FlipLab. M7 lab (Setup Manager) was implemented in the historical perimeter; **Full MSIX** is the approved primary path but is not production-qualified. Public binary release remains NO-GO.

## Provenance

The remote is `https://github.com/giovamolinaro/FLIX.git`. The GitHub rename and the local folder rename are done. The local root is `PROGETTI CURSOR\FLIX`. Branch `sviluppo-personalizzato` is consolidated at `6599ca5713199f06ac3b628d37d5af0b05e7e209`. Published releases on [`thetinyfoundry/FLIP`](https://github.com/thetinyfoundry/FLIP), including [FLIP 0.5.1](https://github.com/thetinyfoundry/FLIP/releases/tag/v0.5.1) and [FLIP v0.6.1 AURA Edition](https://github.com/thetinyfoundry/FLIP/releases/tag/v0.6.1), keep the names they were published under. They are not this working tree and they are not a release of this fork. FLIX-FINAL-VALIDATION stays open until the FlipLab collaudo. See [Publication status](docs/PUBLICATION-STATUS.md). Parent/taskbar icon branding: **VERIFY** (`flix-xf.ico` removed from working tree; `flix.ico` untracked) — **G-VIS-ICO**; neither old XF nor new asset is auto-approved.

## License

The [LICENSE](LICENSE) file in this fork is the MIT License. The copyright line remains `Copyright (c) 2026 Flip contributors`. The upstream AURA `LICENSE` at v0.6.0 and v0.6.1 states GPL-3.0-only. That text does not relicense this fork. Third-party components keep their own licenses: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

Conversions run locally. Review logs before sharing them. See [SECURITY.md](SECURITY.md).

[Italiano](README.it.md) · [Contributing](CONTRIBUTING.md) · [Changelog](CHANGELOG.md) · [Architecture](ARCHITECTURE.md) · [Security](SECURITY.md)
