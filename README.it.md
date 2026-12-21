# FLIX per Windows

FLIX converte un file sul computer locale dal menu contestuale di Esplora file. Selezioni un file, apri **Converti con FLIX**, scegli un formato e la finestra **FLIX — Conversione** esegue quella conversione. Quando la finestra si chiude, il processo termina. Non c'è un host residente.

Questo albero di lavoro non è una release scaricabile. **PUBLIC_RELEASE: NO-GO.** La strategia di distribuzione approvata (**G-220**) è **Full MSIX** (profilo Isolation A di laboratorio); gli installer Inno/sparse restano nell’albero ma sono **sospesi** come percorso primario fino al superamento dei gate MSIX. Gli script del Setup Manager interattivo servono ai collaudi M7 di laboratorio; non sostituiscono il target di deployment MSIX.

## Compilazione

Installa il [.NET 10 SDK per Windows x64](https://dotnet.microsoft.com/download/dotnet/10.0). Dalla radice del repository:

```powershell
.\scripts\Build.ps1 -Output C:\percorso\nuovo\flix
```

Lo script pubblica `Flix.exe` nella cartella indicata. Se quella cartella contiene già `Flip.exe`, lo script si ferma e non cancella nulla. Usa una cartella nuova. Compilare questo branch non produce una release pubblica.

**Build predefinita attuale:** dipendente dal framework (richiede .NET 10 Windows Desktop Runtime x64).

**Opzione esistente:** `-SelfContained` su `Build.ps1` per un layout self-contained in uso locale/laboratorio. Questo passo documentale **non** modifica `scripts/Build.ps1`.

**Target distributivo approvato (G-220):** Full MSIX self-contained x64 — qualificazione produttiva ancora **aperta** (**PUBLIC_RELEASE: NO-GO**).

Progetto: `src/Flix/Flix.csproj`. Namespace: `Flix`. Target: `net10.0-windows`, x64. Librerie dirette: PDFtoImage e PdfPig. Vedi [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Uso

1. Seleziona un file in Esplora file.
2. **Converti con FLIX**.
3. Scegli un formato di uscita mostrato dal menu.
4. Osserva la finestra di avanzamento.
5. Il risultato è un file nuovo accanto al sorgente. Un file già presente non viene sovrascritto.

Nei collaudi storici, l’installazione dei menu M5 registrava il verbo padre con `flix-xf.ico` accanto a `Flix.exe`. Il branding padre/taskbar corrente resta **VERIFY** (**G-VIS-ICO**): `flix-xf.ico` non è un asset approvato nell’albero di lavoro attuale. Le destinazioni usano `flix-menu-*-premium-v2.ico`. Al successo la finestra di avanzamento resta aperta finché si preme Chiudi.

Le installazioni nuove usano gli identificativi `Flix.Convert.*` e il valore proprietario `FlixOwner`. `LegacyIdentity` riconosce le chiavi precedenti scritte da questa applicazione. Non rimuove il menu protetto `*\shell\Flip.Convert` né un'anteprima di un altro proprietario.

`Flix.exe` è accettato da `%LOCALAPPDATA%\Programs\Flix` e, per un layout già presente, da `%LOCALAPPDATA%\Programs\Flip`. I percorsi di laboratorio usano il segmento `Flip-Lab`, perché l'account di collaudo si chiama ancora così. I flag di conversione sono `--convert-menu`, `--convert` e `--files`.

I log diagnostici di questa build stanno in `%LOCALAPPDATA%\Flix\logs`. Una cartella di log precedente non viene eliminata.

## Motori

Le conversioni native di immagini, testo e dati strutturati non richiedono un programma esterno. I menu audio e video si installano solo se FFmpeg è rilevato. I menu documenti si installano se Pandoc è rilevato. LibreOffice è un'installazione opzionale separata, usata quando un documento viene reso in PDF o in un'immagine. Una pubblicazione normale di `scripts/Build.ps1` non include FFmpeg, Pandoc o LibreOffice.

`scripts/Build.ps1 -MediaEngine` è l'unica modalità che copia `tools\ffmpeg.exe`. Si ferma prima della pubblicazione se mancano, insieme, l'eseguibile della build GPL-3 `N-119546-g87b0561c88-20250516` con SHA-256 `C25CA9014CE4617C6485F803CE74287B0AA77587B2D58525B370D029DBC6EA39`, il testo della GNU GPL versione 3 e il sorgente corrispondente. Il solo testo della licenza non basta. Quel sorgente non è in questo repository, quindi qui il pacchetto multimediale non viene prodotto. FFmpeg resta opzionale per le conversioni native.

Il menu mostra i formati che i motori rilevati possono offrire. Windows 10 e Windows 11 sono le piattaforme previste. Il monogramma XF sul tema chiaro e le icone di destinazione unificate attendono ancora il controllo in Esplora file su FlipLab. Quel controllo non è un PASS.

## Controlli registrati

La build isolata di identità conservata fuori da questo repository, in `FLIX-AUDIT-ARCHIVE-20261124/_local/flix-identity-20261124`, ha superato 175 controlli di input e 107 controlli di conversione. Otto controlli dipendenti da LibreOffice non sono stati eseguiti. Quelle cifre restano di quella build.

La validazione di questa pulizia, il 24 novembre 2026, ha usato un `Flix.exe` isolato e Pandoc 3.12.1 già presente sulla macchina. Controlli di input: 175 superati, 0 falliti. Controlli di conversione: 107 superati, 0 falliti, 8 non eseguiti perché LibreOffice è assente. Quelle cifre appartengono a quel sorgente consolidato. Non sono un collaudo FlipLab. Il lavoro successivo, non committato, è in [ROADMAP.md](ROADMAP.md) alle sezioni FLIX-UI-REFINEMENT, FLIX-GRAPHICS-AND-PACKAGING-FIX e FLIX-UNIFIED-ICONS TASK 2.1. Il secondo collaudo FlipLab ha superato i controlli funzionali indicati lì, comprese due conversioni video simultanee. Non ha approvato il monogramma sul tema chiaro né le icone premium dei sottomenu. Le icone di destinazione unificate non sono state controllate in Esplora file. Il catalogo formale delle conversioni (E.2.8) risulta 313/313 PASS sulle baseline Flip-Lab del 27 novembre 2026; dettaglio in [TEST_RESULTS.md](TEST_RESULTS.md). FLIX-FINAL-VALIDATION resta aperta finché non chiude il collaudo Explorer su FlipLab. M7 di laboratorio è stata implementata nel perimetro storico; **Full MSIX** è il percorso primario approvato ma non qualificato in produzione. La pubblicazione binaria resta NO-GO.

## Provenienza

Il remoto è `https://github.com/giovamolinaro/FLIX.git`. La rinomina GitHub e la rinomina della cartella locale sono concluse. La radice locale è `PROGETTI CURSOR\FLIX`. Il branch `sviluppo-personalizzato` è consolidato a `6599ca5713199f06ac3b628d37d5af0b05e7e209`. Le release pubblicate su [`thetinyfoundry/FLIP`](https://github.com/thetinyfoundry/FLIP), incluse [FLIP 0.5.1](https://github.com/thetinyfoundry/FLIP/releases/tag/v0.5.1) e [FLIP v0.6.1 AURA Edition](https://github.com/thetinyfoundry/FLIP/releases/tag/v0.6.1), conservano il nome con cui sono state pubblicate. Non sono questo albero di lavoro e non sono una release di questo fork. FLIX-FINAL-VALIDATION resta aperta fino al collaudo FlipLab. Vedi [Stato di pubblicazione](docs/PUBLICATION-STATUS.md). Branding icone padre/taskbar: **VERIFY** (`flix-xf.ico` eliminato nell'albero; `flix.ico` non tracciato) — **G-VIS-ICO**; né il vecchio XF né il nuovo asset sono approvati automaticamente.

## Licenza

Il file [LICENSE](LICENSE) di questo fork è la licenza MIT. La riga di copyright resta `Copyright (c) 2026 Flip contributors`. Il `LICENSE` AURA di upstream, alle versioni v0.6.0 e v0.6.1, dichiara GPL-3.0-only. Quel testo non rilicenzia questo fork. I componenti di terze parti mantengono le proprie licenze: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

Le conversioni restano in locale. Rivedi i log prima di condividerli. Vedi [SECURITY.md](SECURITY.md).

[English](README.md) · [Contribuisci](CONTRIBUTING.md) · [Changelog](CHANGELOG.md) · [Architettura](ARCHITECTURE.md) · [Sicurezza](SECURITY.md)
