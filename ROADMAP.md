# Roadmap

**Architettura e prodotto finale vincolanti:** [docs/FINAL-ARCHITECTURE.md](docs/FINAL-ARCHITECTURE.md)

**FLIX** è l'unica identità del prodotto in questo albero: `src/Flix/Flix.csproj`, namespace `Flix`, eseguibile `Flix.exe`, menu **Converti con FLIX**. Non è una release distribuita. Il repository remoto è `giovamolinaro/FLIX`. La cartella locale è `PROGETTI CURSOR\FLIX`. La rinomina GitHub e quella locale sono concluse. Il commit di consolidamento è `6599ca5713199f06ac3b628d37d5af0b05e7e209`, sul branch `sviluppo-personalizzato`. **FLIP 0.5.1** è la base storica documentata di questo fork. Non è l'ultima release pubblica upstream e non è una release di questo branch. Vedi [docs/PUBLICATION-STATUS.md](docs/PUBLICATION-STATUS.md).

Le fasi **M5–M7** riportate di seguito sono la roadmap ufficiale. Gli stati descrivono l'albero consolidato a `6599ca5`, salvo **stato corrente G-220** indicato esplicitamente. FLIX-FINAL-VALIDATION resta aperta fino al collaudo FlipLab. Il contenuto storico più avanti nel file resta riferimento anteriore. Non è un piano attivo.

**Stato corrente M7 e distribuzione (G-220, dicembre 2026):** M7 (Setup Manager, `Setup.ps1`, `SetupManagerCore`, packaging Inno/sparse di laboratorio) è stata **implementata e collaudata** nel rispettivo perimetro storico (mandati A/B/FINAL, novembre 2026), con anomalie e limitazioni in [TEST_RESULTS.md](TEST_RESULTS.md) e in [M7 — Distribuzione](#m7--distribuzione). M7/Inno/Sparse **non** costituiscono più la strategia distributiva primaria. **Full MSIX** è la direzione approvata ma **non** è ancora qualificata per la produzione. Non dichiarare M7 integralmente qualificata per **PUBLIC_RELEASE**.

## Strategia distribuzione approvata — Full MSIX (G-220)

**Gate G-220:** approvato (dicembre 2026). Consolidamento documentale **definitivo G-220** (master ChatGPT). STEP **220.2** resta **evidenza di origine**, non fonte master vincolante. **PUBLIC_RELEASE:** **NO-GO** fino a **G-RELEASE** e a tutti i gate obbligatori della riqualificazione.

| Voce | Stato documentale |
|------|-------------------|
| Strategia primaria distribuzione | **Full MSIX** (un pacchetto, `runFullTrust`, self-contained) |
| Profilo manifest LAB di riferimento | **Isolation A** — COM + `IExplorerCommand` (`FlixShellModern06A.dll`) + menu Esplora **desktop4/desktop5**; **senza** virtualizzazione `desktop6` personalizzata e **senza** `unvirtualizedResources` |
| Virtualizzazione dati | Modello **predefinito MSIX** (proposta primaria; politica dati definitiva ancora **DECISIONE** — G-ARCH-02) |
| Installazione / aggiornamento / disinstallazione (target) | Deployment Windows (`Add-AppxPackage` / Impostazioni); **non** Inno come percorso primario |
| Inno Setup + sparse MSIX | **Sospesi** come primari fino a dismissione controllata (**G-INNO-***), non per il solo fatto che MakeAppx produca un `.msix` |
| Adattamenti codice (`FlixInstallLayout`, `EngineRuntime`, …) | Solo dopo **VERIFY**; poi **ADAPT** se strettamente necessario |
| Matrice menu / conversioni | **313** celle, **270** comandi, **40** estensioni — perimetro invariato; **NON ESEGUITA** su build Full MSIX qualificata |
| Windows 10 e menu classico HKCU | Requisiti da **qualificare** (**G-OS-10**, **G-MENU-C**) |
| Identità produzione MSIX, firma, canale, Store | **Decisioni aperte** (non approvare implicitamente) |

**Protezione baseline:** **G-BASELINE.1** — FAIL procedurale storico; **G-BASELINE.2** — PASS (checkpoint recuperabile verificato). Non sostituisce i gate di collaudo prodotto.

**Evidenze Full MSIX (non qualificazione pubblica):** STEP **219** — PASS di **fattibilità** su VM (variante Isolation A LAB); aggiornamento testato con **solo** bump versione manifest; Lab217 **FAIL** (`0x80073CF6`, causa **non dimostrata**). **MF03** resta **BLOCKED**; **INST-03_A** **FAIL**; INST-03 B/C/D **NOT_RUN**. Lacuna rapporto originale STEP **216** documentata. Anomalie aperte: icona taskbar, attivazione manuale menu principale Win11, Win10 e menu classico non qualificati, Pandoc/LibreOffice non qualificati sotto Full MSIX.

**Ordine vincolante — dodici macrofasi** (allineato al consolidamento G-220 definitivo):

1. Consolidamento e approvazione (G-220)  
2. Protezione baseline (G-BASELINE)  
3. Definizione architettura Full MSIX (G-ARCH-*)  
4. Packaging Full MSIX in repository (G-PKG-*)  
5. Adattamenti applicativi strettamente necessari (G-CODE-*, VERIFY → ADAPT)  
6. Collaudi funzionali e regressioni (G-TST-*, **G-TST-313**)  
7. Compatibilità Windows 10 e menu classico (G-OS-10, G-MENU-C)  
8. Validazione percorsi, dati, motori (G-DATA-*, G-ENG-*)  
9. Dismissione controllata Inno/Sparse (G-INNO-*)  
10. Pulizia strutturale progressiva (G-AUDIT-FULL, G-CLEAN-*)  
11. Riqualificazione finale (sicurezza, licenze, FLIP, FV)  
12. Firma e distribuzione pubblica (G-SIGN-*, G-DIST-*, **G-RELEASE**)

### Gate obbligatori di rilascio (riferimento G-220)

Perimetro invariato: **313** celle di conversione, **270** comandi, **40** estensioni; menu moderno e classico; compatibilità Windows 10 e Windows 11. **G-STORE-01** obbligatorio **solo** se sarà scelto Microsoft Store. Non trasformare attività opzionali o **VERIFY** in implementazioni obbligatorie indiscriminate.

| Area | Gate (secondo pertinenza) |
|------|---------------------------|
| Baseline | G-BASELINE |
| Architettura | G-ARCH-01..04 |
| Packaging | G-PKG-01..04 |
| Codice | G-CODE-01..04 |
| Sistemi operativi | G-OS-10, G-OS-11, G-OS-10-SUPPORT |
| Menu | G-MENU-M, G-MENU-C, G-MENU-UX |
| Lifecycle | G-LCY-01, G-LCY-02, G-LCY-04 |
| Dati | G-DATA-01..03 |
| Motori | G-ENG-01..04 |
| Test | G-TST-01..03, G-TST-FV, G-TST-313 |
| Sicurezza | G-SEC-01..03 |
| UX / icone / diagnostica | G-UX-01, G-VIS-ICO, G-ERR-01 |
| Dismissione Inno | G-INNO-00..03 |
| Pulizia | G-AUDIT-FULL, G-CLEAN per ogni blocco pertinente |
| Documentazione | G-DOC-01..03 |
| Firma e distribuzione | G-SIGN-01..02, G-DIST-01, G-RELEASE |

Identificativi da recuperare nei rapporti locali (**non** inventare mapping o esito): UX-SILENT, UX01, UX12, UX13, UX11 revisione 2, UX08, UX10. **O-01** (icona taskbar) resta **aperto**. **O-02** riguarda l’attivazione manuale della voce FLIX nel menu contestuale **principale** di Windows 11 tramite Impostazioni Windows e guida utente (nessun hack di Registro per forzarla) — resta **aperto**. Il menu classico HKCU è un requisito distinto: **O-04** / **G-MENU-C**.

**Registro FV** (rivalutare sul percorso Full MSIX senza cancellare esiti storici): **aperti** FV-006, FV-009, FV-010, FV-011, FV-012, FV-013, FV-014, FV-015, FV-016; **parziali o da rivalidare** FV-002, FV-003, FV-007; **risolti nel perimetro storico** FV-001, FV-004, FV-005, FV-008 (FV-005: risolto nei casi di conversione validati; cancellazione download ancora da qualificare). Non trasferire automaticamente questi esiti alla nuova baseline Full MSIX.

**Regole operative:** **G-AUDIT-FULL** prima della pulizia; inventario approvato prima delle rimozioni; assenza di riferimenti testuali non sufficiente per dichiarare un file inutile; dismissione Inno/Sparse solo dopo i gate previsti; **532** file è misura storica del PoC; mapping packaging dinamico; identità pacchetto da sola non distingue Full MSIX da Sparse; non basarsi esclusivamente su `WindowsApps`; **VERIFY** prima di **ADAPT**.

**Branding / icone (VERIFY — G-VIS-ICO):** `src/Flix/flix-xf.ico` risulta **eliminato** nell'albero di lavoro corrente; `src/Flix/flix.ico` **non tracciato**. Non indicare automaticamente il vecchio branding XF come corrente né approvare automaticamente il nuovo.

**Decisioni ancora aperte** (non approvare implicitamente): politica dati (**G-ARCH-02**); identità MSIX produzione; publisher e versioning; firma e canale distributivo; Microsoft Store e costi; migrazione e coesistenza Inno/MSIX; adattamenti applicativi; dismissione legacy; compatibilità effettiva Windows 10.

Questa sezione **non** descrive codice o packaging MSIX di produzione già presenti nel repository. Il percorso implementato oggi include ancora script Inno/sparse e `Setup.ps1` (mandati M7 di laboratorio). Non avviare la macrofase 4+ senza mandato applicativo dedicato.

## Stato corrente — decisione suite LAB vs SHIP (STEP 234; chiusura G-TST-01/02/03 STEP 243)

**Decisione STEP 234 (approvata):** le suite **InputTests**, **SetupTests** e **ConversionTests** restano **LAB**: esecuzione su host con build `FlixLabBuild=true` e in **CI**. Il **`Flix.exe`** nel pacchetto **Full MSIX Isolation A LAB** è **SHIP** (`FlixLabBuild=false`). **Non** inserire InputTests né ConversionTests nel pacchetto SHIP.

Comportamento SHIP documentato: `--test-input` e `--test-conversions` sono **rifiutati** con **exit 2** e messaggio *Argomento non disponibile*. Il pacchetto installato si collauda come **prodotto**: rifiuto argomenti LAB, `--convert-menu`, menu Esplora **Converti con FLIX**.

| Gate / rilascio | Stato |
|-----------------|--------|
| **G-TST-01** | **Chiuso** (STEP 243, perimetro STEP 234) |
| **G-TST-02** | **Chiuso** (STEP 243, perimetro STEP 234) |
| **G-TST-03** | **Chiuso** (STEP 243, perimetro STEP 234) |
| **G-TST-313** | **Aperto** — matrice **non eseguita** |
| **PUBLIC_RELEASE** | **NO-GO** |

**Note perimetro collaudo (STEP 234):** **SetupTests.AddChecks** è invocato dentro **InputTests.Run** (`--test-input`). I placement **T20–T23** restano **NOT_RUN**, riservati al pacchetto MSIX, **fuori** da **G-TST-02**. La **CI** esegue `--test-input`, **non** `--test-conversions`; **ConversionTests** restano evidenza host **STEP 235.2**.

**Evidenze (chiusura G-TST-01/02/03 registrata STEP 243; G-TST-313 resta aperto):**

- **CI GitHub** run [51041923227](https://github.com/giovamolinaro/FLIX/actions/runs/51041923227) su commit `56b3fa1`: restore LAB, build LAB 0/0, `--test-input` con esito positivo.
- **CI GitHub** run [51019096732](https://github.com/giovamolinaro/FLIX/actions/runs/51019096732) su commit `40998e5`: restore e build LAB, `--test-input` con esito positivo.
- **STEP 235.2:** ConversionTests LAB su host — 115 PASS, 0 FAIL, 0 SKIP; evidenza `evidence/step-235.2`.
- **STEP 236** (VM `FLIX-MSIX-VM`): `Flix.exe` SHA-256 `627B1CE31605344200D17FFAEE058E5465441CA919AAD6BA4263846321452604`; `--test-input` rifiutato exit 2; `--convert-menu` verso PDF riuscito (due PDF perché la conversione è partita due volte: il secondo è `(1)`, il primo non sovrascritto).
- **STEP 237:** stesso hash `Flix.exe`; menu Esplora; `t237-source.txt` SHA-256 `174C3AB714CDD7D208CD00C80C9506C1585F771315A331E239125ABD314E328B` invariato; PDF `t237-source.converted.pdf` SHA-256 `71FAD9999C5D10451BD4120EE3053AE73FEECAAB18CEF8618A4FC7A0890253E1`, 254287 byte; `PDF (1)` assente.
- **STEP 232.1:** campione precedente menu Esplora TXT → PDF sullo stesso pacchetto.

Il master Flip-Lab `FLIX-ROADMAP.md` è stato allineato nello **STEP 239** e aggiornato nello **STEP 243** (chiusura **G-TST-01/02/03**). **G-TST-313** resta **aperto**.

## M5 — Menu contestuale e conversioni

| Fase | Contenuto | Stato |
|------|-----------|--------|
| **M5.1** | Piano menu PNG definitivo | Implementata. |
| **M5.2** | Menu contestuali immagini. Il piano e il comando PNG restano M5.1 | Implementata e consolidata. |
| **M5.3** | Menu PDF, TXT e dati | Implementata e consolidata. |
| **M5.4** | Menu contestuali audio e video. Dipendenza da FFmpeg. 15 estensioni e 86 destinazioni | Implementata. Collaudo reale isolato M5.4.6: PASS, nel perimetro di [docs/FINAL-ARCHITECTURE.md](docs/FINAL-ARCHITECTURE.md). |
| **M5.5** | Menu contestuali documenti con i motori disponibili. Fase distinta dai menu PDF, TXT e dati di M5.3 | Implementata nell'albero di lavoro. Senza Pandoc il piano non viene scritto. |
| **M5.6** | Collaudo funzionale complessivo | Il collaudo Esplora file di M6 ha dato PASS su cinque conversioni, annullamento, concorrenza interprocesso e rimozione dei menu. Non ha eseguito a mano ogni destinazione. |

M5.4.6 ha constatato i 15 menu audio/video e gli 86 comandi di destinazione. Le conversioni di quel collaudo restano quelle elencate in [docs/FINAL-ARCHITECTURE.md](docs/FINAL-ARCHITECTURE.md).

## M6 — Pulizia definitiva

Chiusa nel perimetro registrato sull'applicazione in esecuzione. Non è una GitHub Release.

- Ruota, tray, gesture, suoni, avvio automatico, host residente, mutex e IPC legacy non fanno parte del processo.
- Il processo di una conversione termina con la finestra M4.
- Collaudo Esplora file M6: cinque conversioni PASS, nessun host residente, nessuna tray, annullamento M4 PASS, concorrenza interprocesso PASS, menu rimossi.
- Build Release di quella chiusura: PASS. InputTests di quella chiusura: 174/174. ConversionTests: 107 PASS, 0 FAIL, 8 non eseguiti perché LibreOffice era assente.

## Rebranding FLIX — dopo M6 e prima di M7

Implementato nell'albero di lavoro. Il collaudo visivo in FlipLab non è stato eseguito. Il mockup di riferimento è archiviato fuori dal repository in `FLIX-AUDIT-ARCHIVE-20261124/branding/Screenshot_3.png`. Il sorgente nel tree è `branding/Monogramma XF in bianco fluido.png`. Non è stato generato un altro monogramma.

- Menu padre: **Converti con FLIX**.
- Icona padre: `flix-xf.ico`, 16, 24, 32, 48, 64, 128 e 256 px, canale alfa conservato.
- Il segno bianco di quella generazione era leggibile su menu scuro e tenue su menu chiaro. Il disegno approvato non era stato modificato. L'aspetto successivo è in FLIX-UI-REFINEMENT.
- Icone delle destinazioni: `flix-menu-*-premium-v2.ico`. Il disegno premium non è stato ridisegnato.
- Identificativi nuovi: `Flix.Convert.*`, valore `FlixOwner`, provenienza `FlixCreatedAncestors`, anteprima `Flix.Convert.Preview` con `FlixPrototype`. I nomi precedenti restano solo in `LegacyIdentity`.
- Le chiavi precedenti di proprietà vengono riconosciute e rimosse in installazione e rimozione. Il menu originale `*\shell\Flip.Convert` e un'anteprima di un altro proprietario non vengono cancellati.
- Build isolata del rebranding: InputTests 175/175, ConversionTests 107 PASS, 0 FAIL, 8 non eseguiti perché LibreOffice era assente. Quella build non è più nell'albero. È archiviata fuori dal repository in `FLIX-AUDIT-ARCHIVE-20261124/_local/flix-identity-20261124`. I risultati delle build precedenti restano attribuiti a quelle build.
- *(Valore storico, 24 nov 2026 — prima dei mandati M7 di laboratorio:)* l'integrazione nel Setup Manager apparteneva a M7 e non era ancora stata fatta.

## FLIX-AUDIT

Completata il 24 novembre 2026 sull'albero di lavoro, senza commit. Sono stati esaminati 3002 file, inclusi ignorati e non tracciati. Il backup completo fuori dal repository è stato verificato: stessi percorsi, stesse dimensioni, campioni letti e confrontati. La struttura interna di `.git` non è stata modificata.

## FLIX-CLEAN

Completata il 24 novembre 2026, senza commit. Sono stati rimossi `src/Flix/bin`, `src/Flix/obj` e le tre icone non premium non usate dal progetto. Sono stati archiviati fuori dal repository, con hash SHA-256 verificati, la cartella `app`, `evidence`, gli asset di copertina e il suono della ruota non referenziati, e le evidenze locali diverse dal sorgente del monogramma e dal laboratorio M552. `packages` resta, perché `Flix.csproj` lo usa come cache di restore. Il laboratorio M552 locale non è stato modificato.

## FLIX-IDENTITY

Verificata il 24 novembre 2026. L'identità operativa del sorgente, del progetto, delle icone di menu, degli script attivi e dei documenti correnti è FLIX. I letterali precedenti restano in `LegacyIdentity` e nei riferimenti al pacchetto storico e all'upstream `thetinyfoundry/FLIP`. Il repository di questo fork è `giovamolinaro/FLIX`. Lo script di manutenzione del monogramma scrive `src/Flix/flix-xf.ico`.

## FLIX-REPOSITORY

Conclusa. Il remoto è `https://github.com/giovamolinaro/FLIX.git`. La cartella locale è `PROGETTI CURSOR\FLIX`. Il commit di consolidamento è `6599ca5713199f06ac3b628d37d5af0b05e7e209`, sul branch `sviluppo-personalizzato`. Le release upstream su `thetinyfoundry/FLIP` conservano il nome pubblicato.

## FLIX-FINAL-VALIDATION

Aperta. Il collaudo funzionale FlipLab del 24 novembre 2026 è PASS nel perimetro effettivamente eseguito: quattro gruppi di menu installati e rimossi, cinque conversioni PASS, integrità dei sorgenti 5/5 PASS, annullamento M4 PASS, nessun processo residuo, Registro identico prima e dopo, nessun menu residuo. La sovrapposizione manuale di due conversioni non è stata osservata perché le operazioni sono terminate troppo in fretta: non è un FAIL e non è un PASS. Il controllo visivo in Esplora file delle icone corrette qui sotto non è stato eseguito. *(In quella data il laboratorio M7 non era ancora iniziato.)*

Il 24 novembre 2026 una misura precedente, senza Pandoc, aveva registrato una build Release isolata con 0 errori e 0 avvisi, InputTests 175/175 e ConversionTests 64 PASS, 22 FAIL, 6 NON ESEGUITI. I 22 FAIL dipendevano dall'assenza di Pandoc. I 6 NON ESEGUITI dipendevano da LibreOffice. Quella misura non chiude questa fase.

La validazione successiva è registrata in FLIX-CLEAN-FINALIZE: InputTests 175 PASS e ConversionTests 107 PASS, 0 FAIL, 8 NON ESEGUITI perché LibreOffice è assente. Quei risultati restano del sorgente consolidato. Non sono il collaudo FlipLab. Il secondo collaudo FlipLab, sul pacchetto di FLIX-UI-REFINEMENT, è registrato nella sezione seguente: la concorrenza reale è PASS. Il controllo visivo delle icone non è PASS.

## FLIX-UI-REFINEMENT

Eseguita il 24 novembre 2026 sull'albero di lavoro, dopo il collaudo FlipLab e prima di M7. Nessun commit, nessun push, nessuna scrittura nel Registro e nessuna installazione di menu. Il laboratorio M552, la build di M6 e `FLIX-final-validation-20261124` non sono stati modificati.

Difetti osservati in FlipLab, non dichiarati risolti finché Esplora file non viene ricontrollato:

- il monogramma XF bianco era quasi invisibile sul menu chiaro, piccolo sul menu scuro e meno definito delle icone di sistema;
- le icone `flix-menu-*-premium-v2.ico` apparivano piccole e poco definite nei sottomenu.

Limite del tema. Il valore `Icon` di un verbo statico è un percorso o un indice di risorsa. Microsoft lo documenta come icona assegnata, non come icona che cambia colore con il tema ([assegnare un'icona a un tipo di file](https://learn.microsoft.com/en-us/windows/win32/shell/how-to-assign-a-custom-icon-to-a-file-type), [scelta del metodo di menu](https://learn.microsoft.com/en-us/windows/win32/shell/shortcut-choose-method)). Un file ICO non ha un campo tema. `IExplorerCommand` potrebbe fornire un'icona diversa a runtime, ma è un handler COM nel processo di Explorer: non è compatibile con il vincolo di M6. Non è stato aggiunto un host, un servizio o un watcher. Il requisito «nero sul chiaro, bianco sullo scuro» tramite adattamento automatico non è soddisfatto.

Soluzione praticabile messa nell'albero. `flix-xf.ico` resta il monogramma ricavato da `branding/Monogramma XF in bianco fluido.png`. Il disegno è ritagliato sul proprio inchiostro, ingrandito nello slot del menu e disegnato come corpo chiaro con un contorno scuro, senza riquadro opaco. Sul menu chiaro si legge il contorno; sul menu scuro si legge il corpo chiaro. È lo stesso bitmap, non una selezione di tema. Le 31 icone premium conservano il disegno e i nomi. I frame di menu sono 16, 20, 24, 32 e 40 px, oltre a 48, 64, 128 e 256 richiesti dal controllo di installazione. Sono ricalcolati dal frame grande, senza ingrandire un raster da 16 px.

Finestra M4. Al successo la barra arriva a 100%, lo stato è «Conversione completata» e il pulsante è «Chiudi». La finestra resta aperta. Non c'è più «Apri cartella», non si apre una cartella e non c'è un timer. Chiudi, Esc o la chiusura della finestra terminano il processo. Annullamento ed errore restano manuali: la conversione si arresta, l'errore resta visibile, nessuna chiusura automatica sostitutiva.

Verifiche di questa build isolata, `%USERPROFILE%\Documents\PROGETTI CURSOR\FLIX-ui-refinement-20261124`: pubblicazione Release x64 con avvisi trattati come errori, 0 errori e 0 avvisi. InputTests da `Flix.exe`: 176 PASS, 0 FAIL, incluso `menu_progress_close_without_timeout`. ConversionTests: 107 PASS, 0 FAIL, 8 NON ESEGUITI perché LibreOffice è assente (`LibreOffice disponibile`, `testo italiano.converted.docx → PDF`, `testo italiano.converted.epub → PDF`, `esempio.md → PDF`, `esempio.html → PDF`, `esempio.html → PNG`, `documento.md → PDF`, `PDF da cartella profonda conserva testo`). Pandoc 3.12.1 era accanto all'eseguibile, SHA-256 `EB392D2661D35ABC597A6288A548CC82F6291B179DA28B24BC5A5D06C742D35D`. Queste cifre non sono un PASS visivo. Quel pacchetto non contiene `tools\ffmpeg.exe`.

Il collaudo FlipLab successivo è nella sezione FLIX-GRAPHICS-AND-PACKAGING-FIX. Lo script `scripts/Prepare-OverlapCheck.ps1` copia i file e scrive la procedura. Non avvia `Flix.exe`.

## FLIX-GRAPHICS-AND-PACKAGING-FIX

Eseguita il 25 novembre 2026 sull'albero di lavoro, senza commit, senza push, senza scrittura in HKCU e senza avviare M7. Le build `FLIX-final-validation-20261124` e `FLIX-ui-refinement-20261124` non sono state modificate. Il laboratorio M552 non è stato modificato.

Collaudo FlipLab del pacchetto UI, già eseguito prima di questo intervento. Non è stato ripetuto qui.

- Quattro gruppi di menu installati e rimossi.
- Conversioni reali e integrità SHA-256 dei sorgenti.
- Annullamento M4, finestra senza timeout, pulsante finale Chiudi.
- Due conversioni video simultanee: due processi `Flix.exe`, due processi `ffmpeg.exe`, due finestre M4, entrambe al 100% fino a Chiudi, output WEBM distinti.
- Nessun processo residuo e nessuna cartella `.flix-job-*`.
- Registro iniziale e finale identici. Menu assenti su PNG e MP4 dopo la rimozione.
- Anomalie residue: monogramma XF non approvato sul tema chiaro; icone premium poco leggibili nei sottomenu; FFmpeg assente dal pacchetto UI.

Monogramma. Il tema scuro dell'asset attuale è approvato. Il tema chiaro no. `flix-xf.ico` non è stato sostituito. SHA-256 `B0C4943DDCD39D10A0259A97EA213126447C2A5EE7AFB17432BCD84FE3B18452`. Il valore `Icon` di un verbo statico è un solo percorso o indice, come negli esempi di [menu a cascata statici](https://learn.microsoft.com/en-us/windows/win32/shell/how-to-create-cascading-menus-with-the-extendedsubcommandskey-registry-entry) e nella [scelta del metodo](https://learn.microsoft.com/en-us/windows/win32/shell/shortcut-choose-method). Non esiste un valore documentato per una coppia chiaro/scuro. Le varianti `altform-unplated` riguardano le icone di un'app pacchettizzata, non un ICO di verbo statico ([costruzione delle icone](https://learn.microsoft.com/en-us/windows/apps/design/iconography/app-icon-construction)). Il menu moderno di Windows 11 passa da `IExplorerCommand` e da un'identità di pacchetto ([integrazione con Esplora file](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/integrate-packaged-app-with-file-explorer)). Quel percorso è un handler COM. Non è compatibile con M6. Non è stato aggiunto un host, un servizio, un watcher o una scrittura ricorrente nel Registro. Il requisito automatico nero sul chiaro e bianco sullo scuro è un blocco architetturale. Le anteprime non registrate a inchiostro pieno sono `branding/xf-solid-black-*.png` e `branding/xf-solid-white-*.png`. Non sono state installate.

Icone premium. I frame 16, 20 e 24 delle 31 `flix-menu-*-premium-v2.ico` sono ricalcolati dal disegno grande: la fascia dell'etichetta perde il testo illeggibile, il simbolo viene separato dallo sfondo della pagina e l'alfa parziale viene eliminato. I frame da 32 px in su restano quelli precedenti. La tavola è `branding/preview-menu-compare.png`. Il controllo in Esplora file non è stato rifatto e non è un PASS.

FFmpeg. Il binario locale di `FLIX-final-validation-20261124\tools\ffmpeg.exe`, identico a `C:\ffmpeg\bin\ffmpeg.exe`, ha SHA-256 `C25CA9014CE4617C6485F803CE74287B0AA77587B2D58525B370D029DBC6EA39` e si presenta come `N-119546-g87b0561c88-20250516` con `--enable-gpl` e `--enable-version3`. È una build GPL-3, non LGPL. Accanto c'è solo il testo della GPL-3, in `licenses\ffmpeg\LICENSE.txt`. Il sorgente corrispondente non è nel repository. `scripts/Build.ps1 -MediaEngine` si interrompe prima della pubblicazione se manca l'eseguibile, la licenza o il sorgente, e non copia un sostituto. La pubblicazione normale non include FFmpeg. La build isolata di questa fase è `%USERPROFILE%\Documents\PROGETTI CURSOR\FLIX-graphics-packaging-20261125`. Non contiene `tools\ffmpeg.exe`.

FLIX-FINAL-VALIDATION resta aperta. *(Valore storico alla data della sezione: M7 di laboratorio non ancora avviata.)*

## FLIX-UNIFIED-ICONS TASK 2.1

Eseguita il 25 novembre 2026 sull'albero di lavoro, senza commit, senza push, senza scrittura in HKCU, senza installazione di menu nell'account ITC e senza avviare M7. Le build `FLIX-final-validation-20261124`, `FLIX-ui-refinement-20261124` e `FLIX-graphics-packaging-20261125` non sono state modificate. `flix-xf.ico` non è stato sostituito. SHA-256 `B0C4943DDCD39D10A0259A97EA213126447C2A5EE7AFB17432BCD84FE3B18452`.

Le 31 icone di destinazione in `src/Flix/flix-menu-*-premium-v2.ico` sono i candidati approvati di TASK 2, copiati da `branding/unified-prototypes/candidates/ico/`. Il disegno è uniforme: foglio bianco, orecchio triangolare, bordo nero, fascia colorata, sigla bianca, tre righe inferiori. I nove frame sono 16, 20, 24, 32, 40, 48, 64, 128 e 256. I nomi coincidono con `Flix.csproj` e `ContextMenuNext`. La copia precedente è in `%USERPROFILE%\Documents\PROGETTI CURSOR\FLIX-premium-ico-pre-unified-20261125`.

XML. La fascia `#EF6C00` aveva contrasto 3,08:1 sul testo bianco, il valore più basso dei 31. È stata scurita a `#B45309` (Amber 700, 5,02:1) senza cambiare la geometria. Sono stati rigenerati soltanto gli asset XML e le tavole che li mostrano. Gli altri 30 ICO candidati sono rimasti identici.

Build isolata: `%USERPROFILE%\Documents\PROGETTI CURSOR\FLIX-unified-icons-20261125`. Pubblicazione Release x64 con avvisi trattati come errori, 0 errori e 0 avvisi. InputTests da `Flix.exe`: 176 PASS, 0 FAIL. ConversionTests: 107 PASS, 0 FAIL, 8 NON ESEGUITI perché LibreOffice è assente. Il pacchetto non contiene `tools\ffmpeg.exe`. Il collaudo visivo in Esplora file su FlipLab non è stato eseguito e non è un PASS. FLIX-FINAL-VALIDATION resta aperta. *(Valore storico: M7 non ancora avviata.)*

## FLIX-CLEAN-FINALIZE

Eseguita il 24 novembre 2026, senza commit, senza push e senza rinomina del repository. Il backup `FLIX-AUDIT-BACKUP-20261124` coincide con l'inventario su tutti i 3002 percorsi e su tutte le dimensioni. Gli hash SHA-256 dell'archivio precedente, 1107 file, coincidono con il backup e con `INDEX-SHA256.txt`. L'unica differenza di byte sul file vivo `.git/index` è la cache delle statistiche: `git ls-files -s` è identico, 109 voci. Non ci sono reparse point.

La validazione ha usato una build Release isolata fuori dal repository e la copia già verificata di `pandoc.exe` 3.12.1, SHA-256 `EB392D2661D35ABC597A6288A548CC82F6291B179DA28B24BC5A5D06C742D35D`, messa in `tools\pandoc.exe` accanto a `Flix.exe`. Restore bloccato e offline, senza nuove dipendenze. InputTests avviati da `Flix.exe`: 175 PASS, 0 FAIL. ConversionTests: 107 PASS, 0 FAIL, 8 NON ESEGUITI perché LibreOffice è assente. Un avvio tramite `dotnet Flix.dll` ha dato 173 PASS e 2 FAIL su `menu_retired_process_exits` e `menu_concurrent_processes`, perché quei controlli richiedono che il processo si chiami `Flix.exe`. Non sono una regressione del motore. HKCU non è stato scritto da queste suite. *(Valore storico: M7 non ancora avviata.)*

## M7 — Distribuzione

**Mandato A (27 nov 2026):** Setup Manager (`scripts/Setup.ps1`), bootstrap (`scripts/Launch-Flix.ps1`), contratti condivisi (`contracts/engine-catalog.json`, layout in `FlixInstallLayout`), catalogo menu visibile (313/270/40), test in `SetupTests` e `InputTests`.

**Mandato B (27 nov 2026):** `EngineManager`, `EngineRuntime`, integrazione catalogo runtime (`ConversionPlanner`: Immediate / NeedsAcquisition / Unsupported), finestra unica con pipeline prerequisiti→conversione in `MenuSession`, acquisizione **simulata** e download reale disabilitato per fonti non autorizzate (`acquisitionEnabled: false`). InputTests lab: **196 PASS, 0 FAIL**. Collaudo interattivo FlipLab: in attesa. Nessun commit; nessuna pubblicazione.

**Mandato FINAL closeout (27 nov 2026):** fonti Pandoc 3.12.1 e FFmpeg essentials 9.0.2 (gyan.dev) qualificate nel catalogo con `acquisitionEnabled: true`; acquisizioni reali esercitate nel laboratorio `FLIX-M7-FINAL-20261127`; `MenuSession` usa acquisizione reale quando il catalogo lo consente; bootstrap .NET privato verificato (`dot.net/v1/dotnet-install.ps1`, PATH invariato). InputTests **201 PASS, 0 FAIL**. LibreOffice MSI: NOT RUN (sistema già 26.8.3.1). Collaudo FlipLab HKCU: in attesa su `ITC-PC\FlipLab`. **Pubblicazione: NO-GO.** Nessun commit.

Il **pacchetto installabile firmato per PUBLIC_RELEASE** resta **NO-GO**. I requisiti di esperienza approvati (menu, M4, protezione file) restano in [docs/FINAL-ARCHITECTURE.md](docs/FINAL-ARCHITECTURE.md). La **strategia primaria di distribuzione** approvata con **G-220** è **Full MSIX Isolation A** (sezione precedente); il Setup Manager PowerShell e Inno restano nell'albero come percorso storico/laboratorio fino ai gate **G-INNO-***.

- Pacchetto Full MSIX di produzione — **pianificato**, non qualificato.
- Setup Manager CLI (`Setup.ps1`) — presente per collaudi M7 di laboratorio; non sostituisce il deployment MSIX target.
- Installazione menu moderno via manifest COM/desktop5 sul percorso MSIX target.
- Aggiornamento/disinstallazione via deployment Windows sul percorso MSIX target.
- Pubblicazione HTTPS / App Installer / Store — **decisione aperta**.
- Firma Authenticode produzione — **G-SIGN-01** non eseguito.
- Test su PC puliti Windows 10 e 11 sotto Full MSIX — **NON ESEGUITI** (salvo campione STEP 219 Win11 LAB).

---

## Contenuto storico (contesto pre-architettura definitiva)

Note storiche del percorso precedente. Non sono requisiti attivi di M5–M7.

## Before public executable release
- Recheck after the installer-requested Windows restart. Authorized LibreOffice 26.8.1 upgrade and the corrected pre-restart conversion suite passed.
- Complete physical Explorer/Desktop drag with configurable keys in both orders, OLE Escape/cancellation and mixed-DPI monitor/edge checks.
- Validate the new tic on actual output devices and the revised transparency over busy folders.
- Confirm startup after actual sign-in/reboot, not just registration/manual quiet launch.
- Validate an isolated clean build/runtime and finish exact bundle notices/source obligations, packaging and signing.

## Source publication
Review the 22 October 2026 pre-publication review, archived outside the repository as `FLIX-AUDIT-ARCHIVE-20261124/PUBLIC_RELEASE_REVIEW.md`. Close the chosen publication gates, run repository privacy checks, and use a clean source export/initial repository.
Keep development evidence privately in _local. Do not publish the whole workspace or app directory.
No remote publication is automatic.

## Later
Improve accidental multi-selection handling and the optional batch panel.
Reduce distribution/debug-symbol size and profile cold-start and active conversion cost.
Evaluate audio/video, archives, OCR and office spreadsheet/presentation categories as separate modules with tested source/destination matrices.
Do not promise arbitrary conversion of every file type or unsupported Pages output.
