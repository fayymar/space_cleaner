
## Phase 1 — 2026-12-13 22:35:31

- GPU: NVIDIA GeForce GTX 1660 SUPER, API Direct3D12
- Monitor: 'Mi monitor', desktop 3440x1440 @60 Hz
- Screen now: 3440x1440 FullScreenWindow @60Hz
- Applies to screen: True

| Result | Check | Detail |
|---|---|---|
| PASS | Screen.resolutions reports the monitor's modes | 168 modes: 3440x1440 (180/165/144/120/100/60) 2560x1440 (180/165/144/120/100/59.95) 1920x1440 (180/165/144/120/100/59.95) 1920x1200 (180/165/144/120/100/59.89) 1920x1080 (180/165/144/120/100/60/50) 1600x1200 (180/165/144/120/100/60) 1680x1050 (180/165/144/120/100/59.95) 1600x1024 (180/165/144/120/100/59.95) 1440x1080 (180/165/144/120/100/60/50) 1600x900 (180/165/144/120/100/60) 1280x1024 (180/165/144/120/100/75.03/60.02) 1440x900 (180/165/144/120/100/59.89) 1280x960 (180/165/144/120/100/75.03/60.02) 1366x768 (180/165/144/120/100/59.89) 1360x768 (180/165/144/120/100/59.89) 1280x800 (180/165/144/120/100/59.81) 1152x864 (180/165/144/120/100/75.03/60.02) 1280x768 (180/165/144/120/100/59.81) 1280x720 (180/165/144/120/100/60/50) 1024x768 (180/165/144/120/100/75.03/70.07/60)  |
| PASS | first launch: the desktop resolution, borderless | 3440x1440 Borderless |
| PASS | first launch applied | 3440x1440 FullScreenWindow @60Hz |
| PASS | resolution list = system list (borderless) | 20 items |
| PASS | windowed 1280x720 without restart | 1280x720 Windowed @60Hz |
| PASS | windowed 1920x1080 without restart | 1920x1080 Windowed @60Hz |
| PASS | borderless at the desktop size | 3440x1440 FullScreenWindow @60Hz |
| PASS | borderless 1920x1080 (scaled to the desktop) | 1920x1080 FullScreenWindow @60Hz |
| PASS | exclusive 3440x1440 @180 Hz | 3440x1440 ExclusiveFullScreen @180Hz, focused True, foreground True |
| PASS | exclusive 3440x1440 @165 Hz | 3440x1440 ExclusiveFullScreen @165Hz, focused True, foreground True |
| PASS | exclusive 3440x1440 @144 Hz | 3440x1440 ExclusiveFullScreen @144Hz, focused True, foreground True |
| PASS | exclusive 2560x1440 @180 Hz | 2560x1440 ExclusiveFullScreen @180Hz |
| PASS | VSync on, limit Без ограничений at 180 Hz → vSyncCount 1 | 112.3 FPS, expected ≈180 (without VSync 141), vSyncCount 1 |
| PASS | VSync on, limit 60 FPS at 180 Hz → vSyncCount 3 | 60.0 FPS, expected ≈60 (without VSync 141), vSyncCount 3 |
| PASS | unconfirmed change is on screen | 1280x720 Windowed @60Hz |
| PASS | rolled back after ~15 s without confirmation | 14.1 s (some of the 15 s passed while switching) |
| PASS | the previous working setup is back | 1920x1080 ExclusiveFullScreen @180Hz (expected 1920x1080 ExclusiveFullscreen @180Hz) |
| PASS | Cancel restores the previous setup | 1920x1080 ExclusiveFullScreen @180Hz |
| PASS | FPS limit Без ограничений (VSync off) | 67.6 FPS, vSyncCount 0, target -1 |
| PASS | FPS limit 30 FPS (VSync off) | 30.0 FPS, vSyncCount 0, target 30 |
| PASS | FPS limit 60 FPS (VSync off) | 60.0 FPS, vSyncCount 0, target 60 |
| PASS | FPS limit 120 FPS (VSync off) | 67.6 FPS, vSyncCount 0, target 120 |
| PASS | VSync on, no limit → the monitor rate | 60.0 FPS at 60 Hz, vSyncCount 1 |
| PASS | VSync on + 60 limit → every 1. refresh | 60.0 FPS, expected ≈60, vSyncCount 1 |
| PASS | game progress untouched by all the switches | credits 4321, world units 564385 |
| PASS | final setup for the restart check | 1920x1080 Windowed @60Hz |

Phase 1: 26 passed, 0 failed.

## Phase 2 — 2026-12-13 22:36:46

- GPU: NVIDIA GeForce GTX 1660 SUPER, API Direct3D12
- Monitor: 'Mi monitor', desktop 3440x1440 @60 Hz
- Screen now: 1920x1080 Windowed @60Hz
- Applies to screen: True

| Result | Check | Detail |
|---|---|---|
| PASS | the confirmed setup was stored (separately from the save) | 1920x1080 Windowed |
| PASS | …and is on screen after the restart | 1920x1080 Windowed @60Hz |
| PASS | FPS limit and VSync came back | 120 / VSync False |
| PASS | …and are applied | target 120, vSyncCount 0 |

Phase 2: 4 passed, 0 failed.

## Phase 3 — 2026-12-13 22:36:55

- GPU: NVIDIA GeForce GTX 1660 SUPER, API Direct3D12
- Monitor: 'Mi monitor', desktop 3440x1440 @60 Hz
- Screen now: 3440x1440 FullScreenWindow @60Hz
- Applies to screen: True

| Result | Check | Detail |
|---|---|---|
| PASS | a stored 7680x4320 exclusive mode → safe borderless desktop | 3440x1440 Borderless |
| PASS | …on screen | 3440x1440 FullScreenWindow @60Hz |
| PASS | the safe setup replaced the stored one | 3440x1440 |

Phase 3: 3 passed, 0 failed.
