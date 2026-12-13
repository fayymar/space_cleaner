# Perf probe 1920x1080 (NVIDIA GeForce GTX 1660 SUPER, AMD Ryzen 7 2700 Eight-Core Processor )

| Preset | Scenario | FPS avg | 1% low FPS | ms avg | ms p99 | ms max | CPU ms | GPU ms | Draw calls | Batches | SetPass | Tris | GC/frame | Unity mem | Process RAM | Gfx mem | Note |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Low | cabin | 184 | 97 | 5.44 | 6.70 | 22.93 | 5.44 | 5.29 | 1654 | 1603 | 381 | 2404978 | n/a | 130 MB | 875 MB | n/a |  |
| Low | debris_field | 265 | 112 | 3.78 | 8.38 | 10.00 | 3.78 | 1.28 | 1336 | 1326 | 237 | 1996692 | n/a | 128 MB | 877 MB | n/a |  |
| Low | wreck | 320 | 161 | 3.12 | 5.99 | 6.83 | 3.12 | 1.06 | 814 | 811 | 194 | 1251512 | n/a | 127 MB | 879 MB | n/a |  |
| Low | ship_earth | 380 | 279 | 2.63 | 3.22 | 4.61 | 2.63 | 0.91 | 427 | 427 | 211 | 604226 | n/a | 125 MB | 890 MB | n/a |  |
| Low | open_sectors | 210 | 104 | 4.75 | 9.35 | 10.13 | 4.75 | 2.40 | 2098 | 1964 | 171 | 5533724 | n/a | 136 MB | 896 MB | n/a |  |
| Low | stream_flythrough | 173 | 75 | 5.78 | 12.26 | 14.99 | 5.78 | 2.18 | 1464 | 1466 | 39 | 2997904 | n/a | 143 MB | 910 MB | n/a | 30 m/s, chunks streamed |
| Low | drones | 271 | 207 | 3.69 | 4.32 | 6.14 | 3.69 | 1.62 | 1474 | 1459 | 272 | 2419270 | n/a | 145 MB | 924 MB | n/a | 5/5 drones busy |
| Low | mass_collect | 276 | 72 | 3.62 | 4.63 | 21.32 | 3.62 | 1.26 | 1077 | 1074 | 253 | 1731770 | n/a | 144 MB | 924 MB | n/a | 72 pieces collected |
| Medium | cabin | 120 | 112 | 8.32 | 8.86 | 9.04 | 8.32 | 8.23 | 1408 | 1376 | 423 | 2258022 | n/a | 148 MB | 942 MB | n/a |  |
| Medium | debris_field | 243 | 63 | 4.12 | 10.87 | 48.26 | 4.11 | 2.28 | 1102 | 1102 | 263 | 1807371 | n/a | 146 MB | 946 MB | n/a |  |
| Medium | wreck | 297 | 143 | 3.37 | 4.21 | 9.02 | 3.37 | 1.76 | 795 | 780 | 197 | 1227780 | n/a | 146 MB | 947 MB | n/a |  |
| Medium | ship_earth | 334 | 215 | 3.00 | 3.62 | 7.27 | 3.00 | 1.68 | 448 | 446 | 236 | 742816 | n/a | 143 MB | 947 MB | n/a |  |
| Medium | open_sectors | 198 | 156 | 5.06 | 6.15 | 7.13 | 5.06 | 3.02 | 2195 | 2134 | 175 | 5598440 | n/a | 149 MB | 947 MB | n/a |  |
| Medium | stream_flythrough | 167 | 85 | 5.98 | 11.22 | 12.78 | 5.98 | 3.26 | 1697 | 1682 | 61 | 3268776 | n/a | 146 MB | 949 MB | n/a | 30 m/s, chunks streamed |
| Medium | drones | 248 | 136 | 4.03 | 4.80 | 11.57 | 4.03 | 2.08 | 1120 | 1120 | 292 | 2056114 | n/a | 148 MB | 950 MB | n/a | 5/5 drones busy |
| Medium | mass_collect | 251 | 61 | 3.98 | 10.85 | 19.94 | 3.98 | 2.17 | 777 | 774 | 272 | 1428028 | n/a | 146 MB | 951 MB | n/a | 72 pieces collected |
| High | cabin | 116 | 109 | 8.64 | 9.13 | 9.38 | 8.64 | 8.56 | 1114 | 1113 | 425 | 2014024 | n/a | 147 MB | 967 MB | n/a |  |
| High | debris_field | 272 | 117 | 3.68 | 4.56 | 15.64 | 3.68 | 1.96 | 774 | 774 | 258 | 1418380 | n/a | 145 MB | 967 MB | n/a |  |
| High | wreck | 295 | 222 | 3.38 | 4.20 | 5.12 | 3.38 | 1.59 | 698 | 697 | 221 | 1087518 | n/a | 146 MB | 968 MB | n/a |  |
| High | ship_earth | 272 | 170 | 3.68 | 4.95 | 11.23 | 3.68 | 1.77 | 456 | 456 | 240 | 1359644 | n/a | 146 MB | 968 MB | n/a |  |
| High | open_sectors | 190 | 152 | 5.26 | 6.33 | 7.03 | 5.26 | 3.21 | 2322 | 2194 | 175 | 5782368 | n/a | 151 MB | 908 MB | n/a |  |
| High | stream_flythrough | 165 | 83 | 6.06 | 11.27 | 12.99 | 6.06 | 3.42 | 1907 | 1898 | 61 | 3570336 | n/a | 147 MB | 906 MB | n/a | 30 m/s, chunks streamed |
| High | drones | 250 | 200 | 4.00 | 4.89 | 5.15 | 4.00 | 2.09 | 869 | 869 | 281 | 1731163 | n/a | 148 MB | 913 MB | n/a | 5/5 drones busy |
| High | mass_collect | 271 | 138 | 3.69 | 4.43 | 11.38 | 3.69 | 1.97 | 775 | 774 | 258 | 1412498 | n/a | 146 MB | 915 MB | n/a | 0 pieces collected |
| Ultra | cabin | 111 | 105 | 8.97 | 9.49 | 9.56 | 8.97 | 8.89 | 1198 | 1184 | 407 | 2181272 | n/a | 148 MB | 929 MB | n/a |  |
| Ultra | debris_field | 273 | 138 | 3.67 | 4.64 | 16.59 | 3.67 | 1.85 | 803 | 802 | 263 | 1523362 | n/a | 147 MB | 931 MB | n/a |  |
| Ultra | wreck | 291 | 230 | 3.43 | 4.15 | 4.84 | 3.43 | 1.62 | 750 | 749 | 220 | 1239400 | n/a | 147 MB | 931 MB | n/a |  |
| Ultra | ship_earth | 280 | 226 | 3.57 | 4.32 | 4.57 | 3.57 | 1.77 | 459 | 460 | 239 | 1465700 | n/a | 147 MB | 931 MB | n/a |  |
| Ultra | open_sectors | 189 | 150 | 5.30 | 6.39 | 7.27 | 5.30 | 3.45 | 2573 | 2432 | 189 | 6080090 | n/a | 152 MB | 931 MB | n/a |  |
| Ultra | stream_flythrough | 162 | 84 | 6.17 | 11.36 | 14.05 | 6.17 | 3.45 | 2228 | 2181 | 61 | 3998818 | n/a | 146 MB | 893 MB | n/a | 30 m/s, chunks streamed |
| Ultra | drones | 160 | 73 | 6.24 | 13.40 | 14.10 | 6.24 | 3.84 | 3536 | 2946 | 372 | 5273279 | n/a | 154 MB | 913 MB | n/a | 5/5 drones busy |
| Ultra | mass_collect | 270 | 151 | 3.71 | 4.53 | 10.97 | 3.71 | 1.95 | 809 | 808 | 263 | 1549310 | n/a | 148 MB | 910 MB | n/a | 0 pieces collected |

Measured outside the player during the same run (Windows performance counters, sampled every ~3 s):
GPU dedicated memory of the process avg 733 MB, max 889 MB; process working set avg 921 MB, max 969 MB.
"Gfx mem" and "GC/frame" are not exposed by a release player (n/a), CPU ms = FrameTimingManager cpuFrameTime
(includes the wait for the GPU/present), GPU ms = gpuFrameTime. mass_collect on High/Ultra collected 0 pieces:
the pieces within 60 m of the probe position had already been collected in the Low/Medium passes (sandbox save).