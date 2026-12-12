# SPCHabitatsGen4VRC_Unity

Blender側（SPCHabitatsGen4VRC_Blender）が生成した受け渡しパッケージ（`colony.fbx`＋`colony.colony.json`＋テクスチャ＋`validation-a.json`）をUnity 2022.3.22f1＋VRChat Worlds SDK 3.10.xへインポートし、VRChatワールドとしてアップロード可能な状態に設定するUnity側ツール（インポート自動化＋シーンビルダー＋検証レポート）。

## 状態

ChatGPT Plus無料トライアルのCodex課題として実施中。詳細は [docs/brief.md](docs/brief.md) を参照。

## 検証コマンド

前提：.NET SDKはCodex標準イメージに含まれていないため、セットアップで導入し、NuGet復元もセットアップ時に済ませる。

```bash
dotnet test src/Colony.Core.Tests/Colony.Core.Tests.csproj
```

エディタ依存部分とゴールデンマーカー検証は、ユーザーの実環境（Unity 2022.3.22f1＋VRChat Worlds SDK 3.10.x）で実施する。

## ライセンス

MIT License（[LICENSE](LICENSE) 参照）

## 開発と検証

Unity 依存コードは `Assets/Colony/Editor/`、純粋 C# は同ディレクトリの
`Core/` にある。後者を `src/Colony.Core/Colony.Core.csproj` からも直接コンパイルする。
Unity にテスト用 DLL をコピーしない。共有部分は C# 9.0、netstandard2.1、
Newtonsoft.Json 13.0.3 を使用する。テスト用 SDK は .NET 10。

オンラインのセットアップ時にリポジトリ直下で以下を実行する。

```bash
dotnet restore src/Colony.Core.Tests/Colony.Core.Tests.csproj
dotnet test src/Colony.Core.Tests/Colony.Core.Tests.csproj --no-restore
```

`tests/fixtures/` の正常系3件と異常系18件を読み込み、異常系は
[manifest](tests/fixtures/invalid/manifest.md) の種別、パス、件数を照合する。
トップレベルの追加項目は読み飛ばす。既知オブジェクト内は manifest に従って
未知キーを拒否し、生成パラメーターや exporter kwargs は自由形式として扱う。
異常時は最初の構造違反で停止する。フィクスチャは FBX との組み合わせ試験には使わない。

## Unity への導入

1. VCC で用意した Unity 2022.3.22f1 の PC Worlds プロジェクトで、
   VRChat Worlds SDK 3.10.x のパッチ番号と Unity 公式
   `com.unity.nuget.newtonsoft-json`（Json.NET 13 系）の導入を確認する。
   `Assets/Colony` を配置し、コンソールのコンパイル結果を確認する。
2. 空の検証シーンで[ゴールデン手順](docs/golden-marker-procedure.md)を実施する。
   `Assets/Colony/Imported/` に候補 FBX を置き、Project で選択して
   **Colony → Validate golden** を実行する。対象は `golden-A.fbx` から
   `golden-D.fbx`。未選択時は `golden.fbx`。候補ごとにレポートを退避する。
   軸ベイクは A/C が有効、B/D が無効。通常 FBX は暫定 A。
   B/D が合格した場合は通常用の設定を合わせ、GetVersion を上げて再インポートする。
   再現試験が終わるまで設定ペアは未確定。
3. 通常用の単一シーンに切り替える。既存の SceneDescriptor は再利用する。
   `Imported/` 直下に `colony.fbx`、`colony.colony.json`、`validation-a.json`、
   星空用の既存 Skybox マテリアル `Stars.mat` を用意する。
   外部 PNG は JSON 記載の相対パスに置く。
4. **Colony → Build scene** を実行する。生成マテリアルは
   `Assets/Colony/Generated/` に別名で保存する。メニュー実行時のシーン保存は手動。
   再実行には生成前のシーンを使う。既存の COLONY_ROOT がある場合は停止する。
5. **Colony → Validation report** で直近の結果を確認する。
   `Library/ColonyValidation.json` は実行ごとに更新される。失敗時はコンソールにも
   出力する。SDK の Build & Test、アップロード、実機確認は手動で行う。

バッチ実行例（Unity の実行ファイルとプロジェクト絶対パスを指定する）。

```bash
"$UNITY" -batchmode -projectPath "$PROJECT" -executeMethod Colony.ColonySceneBuilder.Golden -logFile -
"$UNITY" -batchmode -projectPath "$PROJECT" -executeMethod Colony.ColonySceneBuilder.Build -logFile -
```

Golden はシーンを保存しない。Build は空の新規シーンで実行し、成功時のみ
`Assets/Colony/Colony.unity`（既存なら別名）へ保存する。終了コードは成功 0、失敗 1。

## 実機で照合する点

- [境界仕様](docs/boundary-spec-v0.1.md) と [ブリーフ](docs/brief.md) の差異は
  今回のアンリット方針を優先する。ライトは位置照合用の空オブジェクトとして残し、
  音声、ミラー、ポータル、ライトマップ UV、接線生成は無効。頂点色用に組み込み
  Particles/Standard Unlit を使用する。metallic と roughness は範囲検証のみ。
- テクスチャの具体的な項目構造は正常例が空配列のため未確定。
  現状はマテリアルごとにベースカラー PNG 1枚まで（相対パス文字列または file キー）。
  星空素材は同梱しない。validation-a.json は JSON オブジェクトとして読み込み、
  レポートに記録する。A 側の合否形式は未確定。FBX の SHA-256 は直接照合する。
- 各ゾーンの AABB 底面を歩行領域とし、カプセル直径以下の間隔でセル中心を検査する。
  100% はサンプル点での命中率。レイヤー監査は生成階層を対象とする。
  スロット数は全レンダラーの sharedMaterials.Length の合計。正常例の
  rendererCount 38、materialSlots 11 は各レンダラーが1スロット以上なら両立しない。
  実 FBX で A 側の集計単位を確認する。差異があれば不合格のまま報告する。
- SDK の spawns、spawnOrder、RespawnHeightY は SerializedObject で書き込み、
  読み戻して確認する。フィールド名や列挙値が異なる場合は停止する。
  Unity 上のコンパイル、SDK 検証、星空・AO の見え方、実 FBX の計測はクラウドでは未実施。
