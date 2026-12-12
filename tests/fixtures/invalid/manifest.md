# 異常系フィクスチャ manifest

各ファイルは正常系 `valid/valid-01-torus-standard.json` から1点だけを変更したもので、検出されるべきエラーは下表の1種別のみである。
エラー報告には種別コード、JSONパス、期待値と実測値の対比が含まれること（format-spec.md §13）。

| ファイル | 検出されるべきエラー種別 | 違反箇所（JSONパス） | 違反内容 |
|---|---|---|---|
| invalid-01-missing-required.json | `missing-required` | `$.zones[0].gravityMode` | 必須フィールド `gravityMode` の欠落 |
| invalid-02-type-mismatch.json | `type-mismatch` | `$.expected.triangleCount` | 整数であるべき値が文字列 `"120000"` |
| invalid-03-unknown-key.json | `unknown-key` | `$.frame.scaleFactor` | 既知オブジェクト `frame` 内の未知キー（トップレベルの未知フィールドは無視が正） |
| invalid-04-value-out-of-range.json | `value-out-of-range` | `$.materials[0].roughness` | `roughness` が1.5（許容0〜1） |
| invalid-05-duplicate-id.json | `duplicate-id` | `$.spawns[1].id` | スポーンID `spawn-main` の重複 |
| invalid-06-dangling-reference.json | `dangling-reference` | `$.zones[0].lights[0]` | 存在しないライトID `light-missing` への参照 |
| invalid-07-spawn-outside-walkable.json | `spawn-outside-walkable` | `$.spawns[0].position` | スポーンがコロニー中心軸上（いずれのゾーンbounds外） |
| invalid-08-budget-exceeded.json | `budget-exceeded` | `$.expected.triangleCount` | 150,001（上限150,000） |
| invalid-09-bounds-inverted.json | `bounds-inverted` | `$.bounds.min[0]` | `min[0]=651` が `max[0]=650` 以上 |
| invalid-10-invalid-enum.json | `invalid-enum` | `$.zones[0].gravityMode` | 列挙外の値 `"zero-g"` |
| invalid-11-invalid-id-format.json | `invalid-id-format` | `$.spawns[1].id` | ID `Spawn_Sub` がケバブケースでない |
| invalid-12-respawn-too-high.json | `respawn-too-high` | `$.worldHints.respawnHeightY` | `-1`（`bounds.min[1] − 5` より上） |
| invalid-13-collider-size-negative.json | `value-out-of-range` | `$.colliders[1].size[1]` | boxコライダーの `size` 成分が負 |
| invalid-14-schema-version-major.json | `unsupported-version` | `$.schemaVersion` | メジャーバージョン `1`（受理は `0` のみ） |
| invalid-15-model-hash-format.json | `invalid-format` | `$.generation.modelSha256` | 小文字16進数64文字でない |
| invalid-16-spawn-count.json | `spawn-count` | `$.spawns` | スポーン1件（2件以上が必要） |
| invalid-17-material-count-budget.json | `budget-exceeded` | `$.materials` | マテリアル9件（上限8件） |
| invalid-18-frame-units.json | `invalid-value` | `$.frame.units` | 固定値 `"metre"` に対し `"centimetre"` |

注記:

- `name-mismatch`（鏡像命名の不一致）は単独フィクスチャを作っていない。ID変更に伴う派生違反として現れやすく、1点違反の原則と両立しにくいため。バリデーター実装時は `emptyName` / `objectName` の不一致を単体テストで別途表明すること。
- 正常系は `valid/` の3件（標準・外半径400m端・外半径900m端）。いずれもエラー0件で受理されること。
