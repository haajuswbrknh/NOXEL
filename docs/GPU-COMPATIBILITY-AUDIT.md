# GPU compatibility (NOXEL)

The owner reports successful feature testing on both NVIDIA and an AMD GPU. The AMD GPU model, driver version,
Windows build, and feature-by-feature results have not yet been recorded here. This is not a claim of compatibility
with every AMD GPU or configuration. The detailed NVIDIA test configuration is recorded in [TESTING.md](TESTING.md).

## Status per feature

Legend: **Verified** = tested on a recorded configuration · **Owner-tested (details pending)** = the owner reports
successful testing on an AMD GPU, but its exact configuration and per-feature results are not yet documented ·
**Implemented, untested** = implemented but not yet validated on that vendor/configuration · **Driver-dependent** =
Windows asks the driver, which may refuse · **Unsupported** = not implemented; the control is disabled with the reason.

| Feature | Mechanism | NVIDIA | AMD | Intel |
|---|---|---|---|---|
| Monitor detection, names, exact refresh, HDR state | `QueryDisplayConfig`, `DisplayConfigGetDeviceInfo` | Verified | Owner-tested (details pending) | Implemented, untested |
| Mode list, resolution / refresh switching | `EnumDisplaySettingsEx`, `ChangeDisplaySettingsEx` (test, apply, Keep/Revert, persist) | Verified | Owner-tested (details pending); modes come from the driver | Implemented, untested; modes come from the driver |
| Keep/Revert, crash rollback journal | NOXEL logic over the calls above | Verified | Owner-tested (details pending) | Implemented, untested |
| GPU scaling request (stretched) | `DEVMODE.dmDisplayFixedOutput` | Driver-dependent; not verified | Driver-dependent | Driver-dependent |
| Saturation, brightness, contrast, temperature | Windows full-screen color matrix (Magnification API) | Verified (SDR) | Owner-tested (details pending) | Implemented, untested (vendor-independent, DWM) |
| Gamma | `SetDeviceGammaRamp` | Driver-dependent; refused on the test PC, so disabled there | Driver-dependent | Driver-dependent |
| Digital vibrance | NVAPI `nvapi64.dll` (installed by the NVIDIA driver) | Verified | Unsupported (disabled with reason) | Unsupported (disabled with reason) |
| Interface rendering | WinUI 3 / Direct3D 11 | Verified | Owner-tested (details pending) | Implemented, untested |

Hybrid laptops (iGPU + NVIDIA dGPU): NVAPI only sees outputs driven by the NVIDIA GPU, so vibrance is offered only
for those monitors. Not tested.

## Vendor APIs investigated for vibrance-style saturation

* **AMD — ADLX** (AMD Device Library eXtra, `amdadlx64.dll` installed with Adrenalin drivers). Its display services
  include a custom-color interface (saturation, hue, brightness, contrast, temperature), which is the closest
  match to NVIDIA digital vibrance. Older drivers have ADL's display color functions instead.
* **Intel — IGCL** (Intel Graphics Control Library, `ControlLib.dll` installed with Arc / Xe drivers). It exposes
  display pixel-transformation (LUT / matrix) controls that a saturation control could be built on.

Neither vendor-specific backend is implemented. The owner's AMD hardware testing validates NOXEL's existing AMD-tested
path; it does not mean the separate AMD ADLX backend has been implemented or validated. Intel hardware validation
remains outstanding. The Windows color matrix remains the cross-vendor saturation path.

## Test matrix

| # | Configuration | Status |
|---|---|---|
| 1 | NVIDIA desktop GPU, Windows 11 | **Tested** (see TESTING.md) |
| 2 | NVIDIA desktop GPU, Windows 10 22H2 | Not tested |
| 3 | AMD GPU (exact model, driver and Windows build not recorded) | **Owner-tested; details pending** |
| 4 | AMD APU / Radeon iGPU driving a display | Not tested (present on the test PC, no monitor attached) |
| 5 | Intel Arc desktop GPU | Not tested |
| 6 | Intel UHD / Iris Xe laptop panel | Not tested |
| 7 | Hybrid laptop (iGPU + NVIDIA dGPU) | Not tested |
| 8 | DisplayLink / USB / virtual display adapters | Not tested |
| 9 | Remote Desktop session | Not tested |

## Checklist for each new configuration

1. Dashboard shows correct monitor names, native mode, current exact refresh, HDR state.
2. Display page lists the same modes as the vendor control panel / Windows Advanced display.
3. Apply a different refresh rate → Revert; apply → Keep → sign out and in → mode kept.
4. F6 native/stretched with a confirmed and an unconfirmed mode.
5. Color Studio capability card: which engines are available and the reason for any that aren't.
6. Each matrix control visibly changes the desktop; Exit restores it.
7. Vibrance: NVIDIA works; AMD / Intel show the disabled reason (no crash, no error dialog).
8. Gamma: note whether the driver allows ramps.
9. Idle CPU and private bytes with the window open and in the tray.
10. End NOXEL during a pending change and with vibrance applied → the next start restores both.
