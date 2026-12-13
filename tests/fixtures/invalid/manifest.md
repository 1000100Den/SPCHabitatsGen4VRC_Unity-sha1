# 異常系フィクスチャ manifest

各ファイルは正常系 `valid/valid-01-torus-standard.json` から1点だけを変更したもので、検出されるべきエラーは下表の1種別のみである。
エラー報告には種別コード、JSONパス、期待値と実測値の対比が含まれること（format-spec.md §13）。

| ファイル | 検出されるべきエラー種別 | 違反箇所（JSONパス） | 違反内容 |
|---|---|---|---|
| invalid-01-missing-required.json | `missing-required` | `$.gravityMode` | 重力欠落 |
| invalid-02-type-mismatch.json | `type-mismatch` | `$.expected.triangles` | 三角形数が文字列 |
| invalid-03-unknown-key.json | `unknown-key` | `$.bounds.scaleFactor` | 未知キー |
| invalid-04-value-out-of-range.json | `value-out-of-range` | `$.materials[0].color[0]` | RGB範囲外 |
| invalid-05-duplicate-id.json | `duplicate-id` | `$.spawns[1].id` | スポーンID重複 |
| invalid-06-dangling-reference.json | `dangling-reference` | `$.modules[0].material` | 未定義マテリアル |
| invalid-07-spawn-outside-walkable.json | `spawn-outside-walkable` | `$.spawns[0].position` | トーラス中心に配置 |
| invalid-08-budget-exceeded.json | `budget-exceeded` | `$.expected.triangles` | 予算超過 |
| invalid-09-bounds-inverted.json | `bounds-inverted` | `$.bounds.min[0]` | 境界逆転 |
| invalid-10-invalid-enum.json | `invalid-enum` | `$.gravityMode` | 未知重力 |
| invalid-11-invalid-id-format.json | `invalid-id-format` | `$.spawns[1].id` | ID規約違反 |
| invalid-12-respawn-too-high.json | `respawn-too-high` | `$.bounds.min[1]` | 導出値が−5mと等しい |
| invalid-13-collider-size-negative.json | `value-out-of-range` | `$.colliders[1].size[1]` | 負の寸法 |
| invalid-14-schema-version-major.json | `unsupported-version` | `$.schemaVersion` | 非対応メジャー |
| invalid-15-model-hash-format.json | `invalid-format` | `$.modelSha256` | SHA形式違反 |
| invalid-16-spawn-count.json | `spawn-count` | `$.spawns` | 1地点のみ |
| invalid-17-material-count-budget.json | `budget-exceeded` | `$.materials` | 9材質 |
| invalid-18-root.json | `invalid-value` | `$.root` | 固定ルート名違反 |
