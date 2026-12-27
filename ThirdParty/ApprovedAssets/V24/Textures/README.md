# SPACE CLEANER V2.4 — approved interior textures

The four material sets below were approved for the ship interior. This directory stores original 1K PBR source maps and a provenance manifest.

| Approval | Material | Use |
|---|---|---|
| FLOOR-01 B | [Metal Plate](https://polyhaven.com/a/metal_plate) | Main room floor |
| WALL-01 A | [Metal Plates 001](https://ambientcg.com/view?id=MetalPlates001) | Wall panels |
| CEILING-01 A | [Metal Plates 015 B](https://ambientcg.com/view?id=MetalPlates015B) | Main ceiling panels |
| CEILING-01 C | [Hexagonal Black Perforated Metal Grille Mesh](https://www.texturecan.com/details/609/) | Ceiling inserts |

The original bytes are unchanged. Only filenames are normalized. The 23 maps include source OpenGL normals and the available color, roughness, metallic, ambient occlusion, and height maps. See [manifest.json](manifest.json) for source filenames, dimensions, download locations, and SHA-256 checksums.

Use Base Color as sRGB and PBR data maps as linear. Import the original NormalGL map as a Unity normal map and verify its orientation in the scene. Derive URP smoothness as `1 - Roughness` and use the original metallic channel. The wall set has no separate ambient-occlusion map. The grille set has no separate opacity map. Height maps are reference data until a material specifically requires them.

## License notices

- Metal Plate by Poly Haven is [CC0 1.0](https://polyhaven.com/license).
- Metal Plates 001 and Metal Plates 015 B by ambientCG are [CC0 1.0](https://docs.ambientcg.com/license/).
- Hexagonal Black Perforated Metal Grille Mesh by TextureCan is included with the game project under the [TextureCan license](https://www.texturecan.com/license/).

These are source textures. Unity materials, imports, and scene assignments are handled by the V2.4 implementation.
