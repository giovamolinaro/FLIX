# Collaudo VM MF03 — installer e rollback (ISTRUZIONI)

Eseguire **solo** su VM **LABFLIX-VM**, utente **LabFlix**, PowerShell **5.1** **non elevato**. **Vietato** su ITC-PC.

## Artefatti (bundle `bundle-vm\`)

| Categoria | File | Payload |
|-----------|------|---------|
| **SHIP** | `FLIX-Setup-1.0.19.0-x64.exe` | `build-ship-installer` (no fault, no marker) |
| **LAB-FAULT** | `FLIX-Setup-LAB-1.0.19.0-x64.exe`, `FLIX-Setup-LAB-1.0.20.0-x64.exe` | `build-lab-installer` + `.flix-lab-fault-enabled` |
| Sparse | `Flix.ShellModern.Candidate.06C_1.0.8.0_neutral_desktop5_sparse.msix` (firma **Valid**, thumbprint LAB) |
| Evidenza | `MANIFEST-SHA256-bundle-vm.txt`, `lab-ship-payload-isolation.json`, `BASELINE-MF03.txt` |
| Harness | `Test-FlixInstallerRollbackVm.ps1` |

Verificare **SHA256 reali** dei payload (`Flix-SHIP.dll` vs `Flix-LAB.dll` nel manifest): stesso nome installer LAB ≠ build LAB.

## Sequenza rollback (cumulativa, snapshot manuale tra scenari)

```powershell
cd C:\Flip-Lab\MF03\bundle-vm
.\Test-FlixInstallerRollbackVm.ps1 -BundleDir . -EvidenceRoot C:\Flip-Lab\MF03\evidence-rollback\A -Scenarios A
# snapshot manuale, poi B, C, D
```

| Scen. | Descrizione | Fault |
|-------|-------------|-------|
| **A** | Prima installazione LAB 1.0.19, configure | `FLIX_LAB_INJECT_FAULT=configure` |
| **B** | Install LAB 1.0.19 OK; update 1.0.20 sparse block | `FLIX_BLOCK_SPARSE_REGISTER=1` (solo con marker LAB) |
| **C** | Install 1.0.20; uninstall prepare fault | `FLIX_LAB_INJECT_FAULT=uninstall-prepare` |
| **D** | Uninstall completo `/FLIXREMOVEUSERDATA=YES`; FV-022 / UX-08 | nessun fault |

Rollback **PASS** solo con inventario reale (hash DLL, digest manifest calcolato, Appx, registro uninstall). Sparse 1.0.8.0 condiviso: ripristino MSIX **non** qualificato per hash pacchetto.

## Regressione SHIP (senza fault)

Installare `FLIX-Setup-1.0.19.0-x64.exe` su snapshot pulito. Con `FLIX_LAB_INJECT_FAULT=configure` l’installazione **deve** completarsi (fault assente nel payload SHIP).

## UX-01

Vedi `UX-01-TASKBAR-LIMIT.md` nel bundle.