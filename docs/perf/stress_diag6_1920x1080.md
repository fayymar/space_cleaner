# M14 stress 1920x1080 (NVIDIA GeForce GTX 1660 SUPER, AMD Ryzen 7 2700 Eight-Core Processor , 16336 MB RAM, 5966 MB VRAM)

Seconds per scenario: 60 (late game: its own row)

| Target | Compass | Pieces shown (objects / far / outer, aggregates) | Scenario | FPS avg | 1% low | 0.1% low | ms p95 | ms p99 | ms max | CPU ms | GPU ms | Stream ms avg / max | Rebuild ms avg / max | Draw calls | Batches | Tris | GC/frame | RAM | VRAM (Gfx) | Physics ms | Note |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1000 | on | 1240 (240 / 1000 / 0, 0) | Static | 124 | 83 | 59 | 9.2 | 10.2 | 22.3 | 8.07 | 4.96 | 0.00 / 0.1 | 23.6 / 23.6 | 3245 | 3231 | 4127345 | ~0 B | 879 MB | n/a | n/a | tiers 50/0/0; chunks loaded 0; near r 18 m |
| 1000 | on | 1240 (240 / 1000 / 0, 0) | Turn | 160 | 106 | 76 | 8.0 | 8.7 | 22.8 | 6.24 | 3.67 | 0.00 / 0.1 | 0.2 / 0.2 | 2570 | 2542 | 3727340 | ~0 B | 877 MB | n/a | n/a | tiers 50/0/0; chunks loaded 0; near r 18 m |
| 1000 | on | 1240 (240 / 1000 / 0, 0) | Fly | 151 | 82 | 62 | 8.2 | 10.5 | 23.9 | 6.63 | 4.11 | 0.06 / 3.0 | 0.8 / 10.9 | 1201 | 1194 | 2904111 | ~0 B | 906 MB | n/a | n/a | tiers 50/0/0; chunks loaded 0; near r 12 m |
| 1000 | on | 1240 (240 / 1000 / 0, 0) | MassCollect | 170 | 79 | 67 | 7.3 | 12.1 | 21.9 | 5.87 | 3.81 | 0.00 / 0.2 | 0.2 / 0.2 | 758 | 758 | 2758100 | ~0 B | 911 MB | n/a | n/a | 240 collected; tiers 50/0/0; chunks loaded 0; near r 12 m |
| 1000 | on | 1008 (0 / 1008 / 0, 0) | SectorChange | 144 | 94 | 58 | 8.6 | 9.3 | 29.8 | 6.95 | 4.60 | 0.00 / 3.4 | 1.7 / 12.7 | 593 | 594 | 2256366 | ~0 B | 930 MB | n/a | n/a | tiers 0/84/0; chunks loaded 12; near r 70 m |
| 1000 | on | 1240 (240 / 1000 / 0, 0) | ToolsAndDrones | 158 | 75 | 54 | 8.6 | 12.3 | 29.9 | 6.34 | 4.17 | 0.00 / 0.1 | 0.2 / 0.3 | 0 | 0 | 0 | ~0 B | 930 MB | n/a | n/a | 0/5 drones busy, tool GravityCollector; 227 collected; tiers 50/0/0; chunks loaded 0; near r 18 m |
| 10000 | on | 10011 (1200 / 8811 / 0, 0) | Static | 66 | 51 | 28 | 16.2 | 17.1 | 40.9 | 15.12 | 9.95 | 0.01 / 0.1 | 1.4 / 8.6 | 9359 | 8149 | 14727257 | ~0 B | 1032 MB | n/a | n/a | tiers 283/384/0; chunks loaded 0; near r 29 m |
| 10000 | on | 10000 (1200 / 8800 / 0, 0) | Turn | 96 | 61 | 48 | 14.5 | 15.5 | 30.9 | 10.44 | 312686727.21 | 0.01 / 0.1 | 1.3 / 1.6 | 8107 | 7896 | 14128755 | ~0 B | 1036 MB | n/a | n/a | tiers 283/384/0; chunks loaded 0; near r 29 m |
| 10000 | on | 9843 (1029 / 8814 / 0, 0) | Fly | 85 | 48 | 35 | 16.4 | 19.2 | 33.0 | 11.84 | 7.14 | 0.26 / 4.8 | 1.7 / 18.4 | 2660 | 2548 | 10833802 | ~0 B | 1019 MB | n/a | n/a | tiers 247/381/0; chunks loaded 8; near r 14 m |
| 10000 | on | 8808 (0 / 8808 / 0, 0) | MassCollect | 93 | 52 | 29 | 14.5 | 16.7 | 79.2 | 10.74 | 7.27 | 0.01 / 4.8 | 1.5 / 8.8 | 668 | 666 | 4908268 | ~0 B | 1043 MB | n/a | n/a | 1200 collected; tiers 0/734/0; chunks loaded 60; near r 70 m |
| 10000 | on | 10008 (1200 / 8808 / 0, 0) | SectorChange | 78 | 50 | 36 | 17.6 | 18.6 | 36.1 | 12.77 | 7.58 | 0.02 / 7.0 | 1.4 / 19.8 | 1336 | 1293 | 9379348 | ~0 B | 998 MB | n/a | n/a | tiers 334/400/0; chunks loaded 40; near r 33 m |
| 10000 | on | 10013 (1200 / 8813 / 0, 0) | ToolsAndDrones | 90 | 51 | 36 | 16.6 | 18.3 | 36.5 | 11.11 | 7.74 | 0.01 / 0.1 | 1.3 / 4.2 | 733 | 729 | 9933478 | ~0 B | 1044 MB | n/a | n/a | 0/5 drones busy, tool GravityCollector; 1041 collected; tiers 284/387/0; chunks loaded 0; near r 29 m |
