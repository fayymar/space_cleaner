# M14 stress 1920x1080 (NVIDIA GeForce GTX 1660 SUPER, AMD Ryzen 7 2700 Eight-Core Processor , 16336 MB RAM, 5966 MB VRAM)

| Target | Pieces shown (objects / far / outer, aggregates) | Scenario | FPS avg | 1% low FPS | ms p99 | ms max | CPU ms | GPU ms | Draw calls | Batches | Tris | GC/frame | RAM | VRAM (Gfx) | Physics ms | Note |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1000 | 1248 (240 / 1008 / 0, 0) | Static | 111 | 53 | 10.9 | 56.9 | 9.02 | 4.17 | 3735 | 3644 | 4017363 | ~0 B | 864 MB | n/a | n/a | rebuild max 37.9 ms; chunks loaded 0; near r 18 m |
| 1000 | 1248 (240 / 1008 / 0, 0) | Turn | 126 | 93 | 10.3 | 11.9 | 7.93 | 3.55 | 3033 | 2939 | 3610106 | ~0 B | 881 MB | n/a | n/a | rebuild max 9.2 ms; chunks loaded 0; near r 18 m |
| 1000 | 1248 (240 / 1008 / 0, 0) | Fly | 111 | 47 | 20.3 | 22.2 | 8.98 | 3.99 | 1587 | 1570 | 2772273 | ~0 B | 877 MB | n/a | n/a | rebuild max 9.4 ms; chunks loaded 0; near r 12 m |
| 1000 | 1248 (240 / 1008 / 0, 0) | MassCollect | 103 | 50 | 18.1 | 24.5 | 9.68 | 4.32 | 3149 | 2803 | 3535836 | ~0 B | 886 MB | n/a | n/a | 240 collected; rebuild max 9.9 ms; chunks loaded 0; near r 12 m |
| 1000 | 1248 (240 / 1008 / 0, 0) | SectorChange | 122 | 57 | 12.3 | 25.3 | 8.23 | 3.90 | 1427 | 1419 | 2728520 | ~0 B | 880 MB | n/a | n/a | rebuild max 15.6 ms; chunks loaded 8; near r 18 m |
| 5000 | 4996 (1240 / 3756 / 0, 0) | Static | 62 | 52 | 18.9 | 19.7 | 16.16 | 7.74 | 12512 | 11166 | 13015847 | ~0 B | 958 MB | n/a | n/a | rebuild max 31.0 ms; chunks loaded 0; near r 29 m |
| 5000 | 4996 (1240 / 3756 / 0, 0) | Turn | 85 | 59 | 16.7 | 17.3 | 11.80 | 5.78 | 10150 | 9765 | 12590034 | ~0 B | 963 MB | n/a | n/a | rebuild max 10.8 ms; chunks loaded 0; near r 29 m |
| 5000 | 4996 (1240 / 3756 / 0, 0) | Fly | 69 | 35 | 27.5 | 28.9 | 14.51 | 6.73 | 3131 | 3028 | 8883893 | ~0 B | 947 MB | n/a | n/a | rebuild max 12.1 ms; chunks loaded 12; near r 22 m |
| 5000 | 3756 (0 / 3756 / 0, 0) | MassCollect | 92 | 28 | 17.1 | 80.4 | 10.86 | 9.48 | 2313 | 2298 | 9189137 | ~0 B | 991 MB | n/a | n/a | 39 collected; rebuild max 22.5 ms; chunks loaded 74; near r 70 m |
| 5000 | 5004 (1248 / 3756 / 0, 0) | SectorChange | 70 | 34 | 23.6 | 41.7 | 14.37 | 6.57 | 1805 | 1785 | 8193178 | ~0 B | 970 MB | n/a | n/a | rebuild max 25.4 ms; chunks loaded 42; near r 33 m |
| 10000 | 10000 (2500 / 7500 / 0, 0) | Static | 39 | 33 | 29.9 | 30.1 | 25.71 | 12.43 | 19502 | 18125 | 26399962 | ~0 B | 1026 MB | n/a | n/a | rebuild max 24.1 ms; chunks loaded 0; near r 36 m |
| 10000 | 10000 (2500 / 7500 / 0, 0) | Turn | 58 | 37 | 25.0 | 29.8 | 17.32 | 8.87 | 33834 | 15036 | 43403997 | ~0 B | 1023 MB | n/a | n/a | rebuild max 24.1 ms; chunks loaded 0; near r 36 m |
| 10000 | 10000 (2500 / 7500 / 0, 0) | Fly | 40 | 25 | 39.4 | 39.6 | 25.08 | 10.48 | 4731 | 4028 | 16834351 | ~0 B | 1005 MB | n/a | n/a | rebuild max 24.1 ms; chunks loaded 0; near r 26 m |
| 10000 | 10000 (2500 / 7500 / 0, 0) | MassCollect | 38 | 24 | 40.1 | 41.3 | 26.03 | 12.45 | 20318 | 16895 | 22977062 | ~0 B | 1025 MB | n/a | n/a | 240 collected; rebuild max 14.2 ms; chunks loaded 0; near r 36 m |
| 10000 | 9996 (2496 / 7500 / 0, 0) | SectorChange | 46 | 24 | 31.5 | 51.3 | 21.67 | 10.39 | 2552 | 2517 | 16398049 | ~0 B | 1011 MB | n/a | n/a | rebuild max 27.1 ms; chunks loaded 83; near r 45 m |
| 25000 | 25000 (2500 / 22500 / 0, 0) | Static | 32 | 27 | 37.2 | 37.3 | 31.25 | 25.05 | 23672 | 19717 | 63220836 | ~0 B | 1185 MB | n/a | n/a | rebuild max 117.3 ms; chunks loaded 0; near r 36 m |
| 25000 | 25000 (2500 / 22500 / 0, 0) | Turn | 42 | 27 | 32.5 | 40.2 | 23.75 | 20.71 | 16980 | 14943 | 27367707 | ~0 B | 1196 MB | n/a | n/a | rebuild max 117.3 ms; chunks loaded 0; near r 36 m |
| 25000 | 24980 (2480 / 22500 / 0, 0) | Fly | 28 | 19 | 50.6 | 51.4 | 36.00 | 17.70 | 5206 | 4886 | 51522259 | ~0 B | 1174 MB | n/a | n/a | rebuild max 117.3 ms; chunks loaded 13; near r 24 m |
| 25000 | 25000 (2500 / 22500 / 0, 0) | MassCollect | 34 | 22 | 45.4 | 46.1 | 29.51 | 21.69 | 11973 | 9725 | 32718060 | ~0 B | 1195 MB | n/a | n/a | 240 collected; rebuild max 21.7 ms; chunks loaded 0; near r 29 m |
| 25000 | 24996 (2496 / 22500 / 0, 0) | SectorChange | 33 | 13 | 44.0 | 77.2 | 30.30 | 22.46 | 2752 | 2717 | 50445599 | ~0 B | 1175 MB | n/a | n/a | rebuild max 53.0 ms; chunks loaded 71; near r 45 m |
| 50000 | 50004 (2500 / 47504 / 0, 0) | Static | 21 | 17 | 54.4 | 57.2 | 47.97 | 44.51 | 21211 | 16522 | 88805749 | ~0 B | 1369 MB | n/a | n/a | rebuild max 143.6 ms; chunks loaded 0; near r 36 m |
| 50000 | 50004 (2500 / 47504 / 0, 0) | Turn | 25 | 18 | 53.1 | 54.8 | 40.83 | 40.11 | 18055 | 15831 | 97097609 | ~0 B | 1396 MB | n/a | n/a | rebuild max 143.6 ms; chunks loaded 0; near r 36 m |
| 50000 | 49844 (2340 / 47504 / 0, 0) | Fly | 15 | 13 | 78.2 | 78.2 | 64.16 | 34.49 | 5746 | 5812 | 103773158 | ~0 B | 1385 MB | n/a | n/a | rebuild max 143.6 ms; chunks loaded 8; near r 30 m |
| 50000 | 50004 (2500 / 47504 / 0, 0) | MassCollect | 20 | 15 | 67.3 | 67.9 | 50.49 | 39.64 | 19903 | 18059 | 71746380 | ~0 B | 1404 MB | n/a | n/a | 240 collected; rebuild max 37.2 ms; chunks loaded 0; near r 36 m |
| 50000 | 50004 (2496 / 47508 / 0, 0) | SectorChange | 20 | 10 | 67.9 | 102.6 | 50.40 | 41.15 | 3609 | 3593 | 90248561 | ~0 B | 1410 MB | n/a | n/a | rebuild max 74.9 ms; chunks loaded 71; near r 45 m |
| 100000 | 97504 (0 / 97504 / 0, 0) | Static | 13 | 12 | 80.3 | 80.3 | 78.85 | 78.81 | 4108 | 4075 | 179535507 | ~0 B | 1744 MB | n/a | n/a | rebuild max 94.3 ms; chunks loaded 0; near r 70 m |
| 100000 | 100004 (2500 / 97504 / 0, 0) | Turn | 13 | 8 | 123.0 | 123.0 | 78.52 | 74.93 | 17016 | 15167 | 181781226 | ~0 B | 1763 MB | n/a | n/a | rebuild max 63.6 ms; chunks loaded 0; near r 36 m |
| 100000 | 99784 (2280 / 97504 / 0, 0) | Fly | 9 | 7 | 141.8 | 141.8 | 111.87 | 55.70 | 5686 | 5482 | 141099394 | ~0 B | 1767 MB | n/a | n/a | rebuild max 90.1 ms; chunks loaded 11; near r 26 m |
| 100000 | 100004 (2500 / 97504 / 0, 0) | MassCollect | 10 | 7 | 144.7 | 144.7 | 103.07 | 63.79 | 22935 | 20740 | 188868095 | ~0 B | 1769 MB | n/a | n/a | 244 collected; rebuild max 67.2 ms; chunks loaded 0; near r 36 m |
| 100000 | 99600 (2088 / 97512 / 0, 0) | SectorChange | 10 | 8 | 126.6 | 126.6 | 103.17 | 65.88 | 4096 | 4087 | 182144967 | ~0 B | 1769 MB | n/a | n/a | rebuild max 90.9 ms; chunks loaded 49; near r 45 m |
