# Third-party components

The product in this tree is FLIX. Its source code, icon and interface are MIT licensed. The copyright line in [LICENSE](LICENSE) stays `Copyright (c) 2026 Flip contributors`. This license does not replace third-party licenses.

That MIT statement is the text of this fork's [LICENSE](LICENSE). It does not describe upstream AURA releases from v0.6.0. [docs/PUBLICATION-STATUS.md](docs/PUBLICATION-STATUS.md) records that their LICENSE file states GPL-3.0-only. This notice does not import AURA components. FFmpeg is an optional separate program. The local binary used by `FLIX-final-validation-20261124\tools\ffmpeg.exe`, SHA-256 `C25CA9014CE4617C6485F803CE74287B0AA77587B2D58525B370D029DBC6EA39`, reports `N-119546-g87b0561c88-20250516` and a configuration with `--enable-gpl` and `--enable-version3`. That is GNU GPL version 3, not LGPL. The same hash is on `C:\ffmpeg\bin\ffmpeg.exe`. The GPL-3 text beside the validation copy does not include the corresponding source. This repository does not ship that binary. `scripts/Build.ps1 -MediaEngine` refuses to copy it until the executable, the GPL-3 text, and the corresponding source are all present. FLIX starts FFmpeg as its own process. That does not relicense the FLIX source.

| Component | Pinned version | License / upstream |
|---|---|---|
| PDFtoImage | 5.4.0 | MIT, https://github.com/sungaila/PDFtoImage |
| PdfPig | 0.1.16 | Apache-2.0, https://github.com/UglyToad/PdfPig |
| SkiaSharp and native assets | 4.150.1 | MIT and native third-party notices, https://github.com/mono/SkiaSharp |
| PDFium Windows native binaries | 152.0.7961 | BSD-style and third-party notices, https://github.com/bblanchon/pdfium-binaries |
| Pandoc (optional external executable) | 3.12.1 | GPL-2.0-or-later, https://github.com/jgm/pandoc/tree/3.12.1 |
| LibreOffice (separate user installation) | Not bundled | MPL-2.0 and additional licenses, https://www.libreoffice.org/about-us/licenses/ |
| .NET | 10 | MIT and runtime notices, https://github.com/dotnet/runtime |

The source repository does not contain Pandoc, LibreOffice, NuGet package archives or compiled native DLLs. NuGet restores dependencies from their publishers.
The optional build-script download is from Pandoc's official release, verified by SHA256 before extraction. It preserves the supplied Pandoc copyright/license files in the local build.

The radial interaction of the historical package credits [Tangerine for Mac](https://www.tangerineformac.com/press) as inspiration, with no affiliation or feature-parity claim, and [Tangerine for Windows](https://github.com/CristianO2601/tangerine-windows) as an existing drag-to-convert Windows project. [File Converter](https://file-converter.io/) is an established open-source Explorer context-menu converter, with a different interaction. Those notes are attribution. They are not a claim that FLIX is the first Windows implementation, and they do not describe the FLIX interface.

A source repository being MIT does not make a binary bundle automatically MIT-only. Before distributing executable bundles, collect the exact native library notices and satisfy redistribution and corresponding-source requirements for every included component. Binary release publication is intentionally separate from source preparation.

## Approved distribution shape (G-220) — descriptive only

The **primary** planned end-user delivery is a **Full MSIX** package (self-contained publish, `runFullTrust`). Optional engines (Pandoc, FFmpeg, LibreOffice) remain subject to their licenses if bundled inside or downloaded by the app; **G-ENG-03** audit is not complete for MSIX layout. **PUBLIC_RELEASE: NO-GO.** This paragraph does not change any license text above and does not claim a shipping MSIX bundle exists.
