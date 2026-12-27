# PipeLab — offline pipe testing data toolkit

**Early public prototype, not a certified product.** A Windows C# / WinForms prototype adapted from an existing lab workflow. It helps engineers inspect completed mechanical test exports, replay curves, record specimen information, calculate pipe stiffness (PS), and produce draft worksheets. No machine control, live sensing, device initialization, calibration, or vendor binaries. Never use the program to operate a press or certify a material; follow qualified procedures and applicable licensed standards.

## Features
- Import completed TXT and paired LT/LD/LE/ET curve files; plot force, time, extension, displacement.
- Copy-only archived MDB reader (requires locally installed Microsoft Jet provider); never use a live machine database.
- Synthetic archive replay, CSV and spreadsheet XML exports; manual specimen card and print preview.
- PS calculation and guarded review; it does not equate PS with SN or establish compliance with an entire standard.
- Watch a dedicated export folder; copy files after they stabilize, de-duplicate by SHA-256.

## Build and test
Windows with .NET Framework C# compiler (4.x preferred, 3.5 compatibility not revalidated for this derivative). Run `BUILD.cmd`, then `TEST.cmd`. Launch `PipeLab.exe` separately. Review locale/encoding and Jet availability. The bundled examples are artificial, not field results. The first public build is pending Windows CI validation; earlier internal prototypes are not evidence of this build passing.

## Project direction
Independent post-processing for older laboratory equipment, with portable data formats and reproducible tests. Improvement areas: English UI, validated standard-specific workflows, robust file validation, reporting, automated Windows CI, and community contributions. ISO calculations/tensile workflows are not implemented. Hardware control is out of scope.

## Русский
Автономный прототип для инженеров ОТК: чтение готовых экспортов, графики, архивная симуляция, карточки, расчёт PS и черновой протокол. Нет драйверов и управления прессом. Примеры синтетические. Сборка и тесты очищенной версии ещё не проверены на Windows. Не использовать как сертификат соответствия.

## Licensing
MIT License; see LICENSE. No third-party manuals, proprietary binaries, actual production records or native diagnostics included. Product names describe file compatibility only; no vendor affiliation is implied.
