# Measurement and calibration research

**Status: offline research only.** PipeLab 1.9.0 remains an offline toolkit for completed test exports. This note describes general engineering findings from investigating compatibility with legacy test-machine software. No native driver, controller calls, vendor binaries, live measurements, production data or press control are supplied. It is not a procedure for operating or calibrating a machine.

## Findings

- A vendor software stack can expose distinct diagnostic and operational implementations of the same API. A diagnostic implementation may return raw signed integer readings, while engineering-unit getters are unimplemented in that mode. Identical function names do not establish an identical implementation or units.
- Configuration can determine the operational implementation. One reviewed legacy architecture loads calibration points from an INI file into a separate calibration-map object in the vendor measurement library. The application prepares the map; the library can perform conversion, offsets and mode-dependent processing.
- The investigated map uses piecewise-linear interpolation between adjacent calibration points and extrapolates using the end segments. A match near zero is useful diagnostic evidence, not validation of scale, linearity, repeatability or hysteresis across the range.
- Displacement may have alternative paths: calibrated mapping, scaled counter with zero offset, and additional corrections. A stored coefficient or a stationary zero counter cannot establish that reported travel is calibrated specimen deflection.
- A PCI transport library or DMA-buffer transfer does not define sample semantics. Device-specific formats, mode selection, timestamps, channel assignments and errors require independent verification.

## Mathematical example (synthetic)

For two artificial adjacent points `(x0,y0)` and `(x1,y1)`, with distinct x values, linear interpolation is:

```
y = y0 + (x - x0) * (y1 - y0) / (x1 - x0)
```

Example: synthetic points (100,0), (200,10), (300,22) yield 5 at x=150 and 16 at x=250. The first-segment extension yields -5 at x=50, which is outside the artificial calibration interval and must not be reported as a validated measurement. This is an educational example, not a machine coefficient. A real pipeline would also need documented direction, range, offsets, units, uncertainty and error treatment.

## Before a calibrated data interface can be considered

- Confirm the actual sensor and acquisition channel using qualified engineering documentation.
- Obtain a traceable calibration record and validate each required range against a reference system. Distinguish platen travel from specimen deflection.
- Document the supported interface, version, units, error and stale-data behavior; validate on an isolated, approved system.
- Preserve raw source records and evidence, and distinguish diagnostic values from verified results.
- Validate calculations under the applicable method and customer specification; stiffness metrics from different standards are not interchangeable.

Machine control, motion commands and safety functions are out of scope for PipeLab. This note changes no runtime behavior. Existing imports, replay, draft worksheets and QC register continue to work on saved test data.

## Current verification

The public 1.9.0 release was built for x86 .NET Framework 3.5 and passed its synthetic self-test under Mono. Actual Windows GUI/Jet/printing validation and automated Windows CI remain pending. No independent live calibrated acquisition or machine control is claimed.
