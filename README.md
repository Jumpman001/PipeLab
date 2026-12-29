# PipeLab — offline pipe testing data toolkit

**Version 1.9.0 — early public prototype, not a certified product.** A Windows C# / WinForms prototype adapted from an existing lab workflow. It helps engineers inspect completed mechanical test exports, replay curves, record specimen information, calculate pipe stiffness (PS), and produce draft worksheets. No machine control, live sensing, device initialization, calibration, or vendor binaries. Never use the program to operate a press or certify a material; follow qualified procedures and applicable licensed standards.

## Features
- Import completed TXT and paired LT/LD/LE/ET curve files; plot force, time, extension, displacement.
- Copy-only archived MDB reader (requires locally installed Microsoft Jet provider); never use a live machine database.
- Synthetic archive replay, CSV and spreadsheet XML exports; manual specimen card and print preview.
- PS calculation and guarded review; it does not equate PS with SN or establish compliance with an entire standard.
- Watch a dedicated export folder; copy files after they stabilize, de-duplicate by SHA-256.
- QC register: searchable work protocols, original TXT snapshots, SHA-256 integrity checks and Excel XML index. Save is explicit and does not overwrite existing records; changed sources are rejected. The checks detect file changes, not forgery or certification.

## Build and test
Windows with .NET Framework C# compiler (3.5 preferred; 4.x compiler fallback). Run `BUILD.cmd`, then `TEST.cmd`. Launch `PipeLab.exe` separately. Review locale/encoding and Jet availability. The bundled examples are artificial, not field results. Version 1.9.0 builds as x86 against .NET Framework 3.5 reference assemblies and passes synthetic self-tests under Mono 6.12. Windows GUI, Jet compatibility and Windows CI validation are still pending.

## Project direction
Independent post-processing for older laboratory equipment, with portable data formats and reproducible tests. Improvement areas: English UI, validated standard-specific workflows, robust file validation, reporting, automated Windows CI, and community contributions. ISO calculations/tensile workflows are not implemented. Hardware control is out of scope.

## Measurement research
Read [Measurement and calibration research](CALIBRATION_RESEARCH.md) for the offline findings: mode-dependent APIs, calibration maps, displacement and the evidence required before validated measurements. The experimental source-only R4 module includes offline PS at two candidate deflections, stiffness-factor arithmetic, provisional zero-fitting and conservative curve guards, with synthetic self-tests. New safeguards include a bounded default zero shift with an explicitly recorded manual override, initial-load warning, first contiguous fitting window, sensitivity across three windows, and explicitly selected displacement direction. Large-diameter rounding is reported as unresolved until the adopted edition is checked. All diagnostic thresholds are software heuristics, not standard tolerances. It is not wired into the 1.9.0 GUI, not a verified standard implementation and not a calibrated machine interface. Only the experimental offline math changed; no private lab files or hardware interfaces are included.

## Русский
Автономный прототип для инженеров ОТК: чтение готовых экспортов, графики, архивная симуляция, карточки, расчёт PS и черновой протокол. В 1.9.0 добавлен журнал ОТК с поиском, сохранением исходного TXT, проверкой SHA-256 и экспортом реестра в Excel XML. Нет драйверов и управления прессом. Примеры синтетические. Сборка x86 .NET 3.5 и синтетический самотест проверены вне Windows. Интерфейс Windows и Jet ещё не проверены. Не использовать как сертификат соответствия.

## Licensing
MIT License; see LICENSE. No third-party manuals, proprietary binaries, actual production records or native diagnostics included. Product names describe file compatibility only; no vendor affiliation is implied.
