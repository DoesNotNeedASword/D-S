# Unity Project Context

Baseline inspected on 2026-11-04. The initial workspace had no Git metadata. Development now tracks main in the D-S repository.

- Unity 6000.6.8f1, URP 17.6 via the quality profiles, Input System 1.20.1, uGUI 2.6.
- The original project contained only the URP SampleScene, template readme scripts and a default input asset.
- No gameplay assemblies, tests, CI, localization package, multiplayer package or Unity MCP bridge were found.
- Sources include ProjectVersion.txt, Packages/manifest.json, EditorBuildSettings.asset, QualitySettings.asset and Assets.
- The versioned design source is Docs/GameDesign.md, synchronized with the adjacent Docs/GDD_Lavka_i_Podzemelye_v0_5.md. Sections 13 and 17 define the playable MVP.

## Item Workshop, 2026-12-21

- [Workshop guide, file map and checks](../Items/README.md). Use **Tools → Items → Item Workshop** and **Tools → Items → Validate Workshop**. Core and Xlsx have no engine references. Runtime asset providers live in Game.Items.Unity. Only Game.Items.Editor depends on UnityEditor.
- The workshop uses schema version 1. The game loads 25 built-in definitions and workshop extensions from Assets/Resources/GameItems. World saves v12 resolve saved item IDs against the session index. Peers compare catalog signatures. Use Tools → Prototype → Validate rules, TCP and Play Mode to test the full trade and loot cycle.

## Prototype update, 2026-12-20

- [Playable controls](../Prototype.md), [furniture and storage](../Furniture.md), [shopper decisions](../Market.md), [dungeon generation](../Dungeon.md), [combat](../Combat.md) and [raid art](../RaidArt.md) describe the current implementation.
- Version 11 adds ammunition, projectile power, loot flags and per-formula crate batches to version 10. Selection only equips an item. The host validates a separate use, deposit or bow release command. See [Archery.cs](../../Assets/Prototype/Domain/Archery.cs) and [HandTransfers.cs](../../Assets/Prototype/Domain/HandTransfers.cs). Both peers must use the same version. The host resolves placement and trade, assigns the party's route until dawn and opens the guardian gate on request. Run **Tools → Prototype → Validate rules, TCP and Play Mode** after changing the game loop.
- The main scene is `Assets/Scenes/Prototype.unity`. Shop and dungeon objects are constructed at runtime. Model review, automated play tests and game saves have separate output locations.
