# SPCHabitatsGen4VRC_Unity

Blender側（SPCHabitatsGen4VRC_Blender）が生成した受け渡しパッケージ（`colony.fbx`＋`colony.colony.json`＋テクスチャ＋`validation-a.json`）をUnity 2022.3.22f1＋VRChat Worlds SDK 3.10.xへインポートし、VRChatワールドとしてアップロード可能な状態に設定するUnity側ツール（インポート自動化＋シーンビルダー＋検証レポート）。

## 状態

ChatGPT Plus無料トライアルのCodex課題として実施中。詳細は [docs/brief.md](docs/brief.md) を参照。

## 実験的なシェーダー指定

不透明なマテリアルに `overrides.shader: "radial"` を指定すると、同梱の `Colony/RadialLit` が居住区の中心軸に向かう方向で拡散光を計算します。頂点色と `doubleSided` に対応します。`MAT_GLASS` では指定を無視し、その他のマテリアルでアルファが 1 未満の場合やシェーダーが利用できない場合は警告を出して既定の lit 処理に戻ります。

サイドカーの各マテリアルの `overrides.shader` に `liltoon`（lilToon）または `nontoon`（Shader Core）を指定できます。対象シェーダーは事前に Unity に導入してください。`_Color` があれば色とアルファを適用します。未導入・非対応の場合は警告を出して標準のアンリットに戻ります。`MAT_GLASS` はこの指定を無視し、従来の透明処理を維持します。

## 検証コマンド

前提：.NET SDKはCodex標準イメージに含まれていないため、セットアップで導入し、NuGet復元もセットアップ時に済ませる。

```bash
dotnet test src/Colony.Core.Tests/Colony.Core.Tests.csproj
```

エディタ依存部分とゴールデンマーカー検証は、ユーザーの実環境（Unity 2022.3.22f1＋VRChat Worlds SDK 3.10.x）で実施する。

## ライセンス

MIT License（[LICENSE](LICENSE) 参照）

## 開発と検証

エディタ処理は `Assets/Colony/Editor/`、Udon は `Assets/Colony/Runtime/` にある。
純粋 C# の `Editor/Core/` と `Runtime/SectorMath.cs` を `src/Colony.Core/Colony.Core.csproj` からも直接コンパイルする。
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
   UdonSharp は Worlds SDK に同梱される。見つからない場合は Unity を閉じ、
   VCC の Manage Project から VRChat SDK - Worlds（com.vrchat.worlds）
   3.10.x を追加または修復し、Unity を開き直す。旧単体版は重ねて導入しない。
   `Assets/Colony` を Runtime ごと配置し、コンソールのコンパイル結果を確認する。
   SectorTeleport の UdonSharp Program Asset が自動生成されない場合は、
   Project で Create → Udon Sharp → UdonSharp Program Asset を選び、
   Source Script に `Runtime/SectorTeleport.cs` を指定して UdonSharp をコンパイルする。
   静的クラス SectorMath に Program Asset は不要。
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

- [境界仕様 v0.2](docs/boundary-spec-v0.1.md) と [ブリーフ](docs/brief.md) に従う。
  頂点色 AO 用に Particles/Standard Unlit を使用する。外部 PNG はトップレベルの
  textures で列挙し、現行出力は空。材質への割当規約は未定。星空素材は同梱しない。
- validation-a.json をレポートに記録し、FBX の SHA-256 は直接照合する。
  ゾーンは位置のみを照合し、最下部デッキ上の各スポーンで床とクリアランスを検査する。
  スロット数は全レンダラーの sharedMaterials.Length の合計。
- SDK の spawns、spawnOrder、RespawnHeightY は SerializedObject で書き込み、
  読み戻して確認する。フィールド名や列挙値が異なる場合は停止する。
  Unity 上のコンパイル、SDK 検証、星空・AO の見え方、実 FBX の計測はクラウドでは未実施。

## セクタテレポート（第1段階）

旧シーンの透明壁は自動更新されない。生成前のシーンで Build scene を実行し直す。
生成される SectorBoundary の UdonBehaviour がローカルプレイヤーの位置を毎フレーム監視する。
Build scene は `habitat.sectorWidthDegrees` をセクタ幅 W としてテレポートと RRP に設定する。
360° を割り切り、セクタ数 N = 360° / W が偶数になる正の幅のみ使用できる。
`habitat` のない旧形式は従来どおり 30° 固定。幅を変更した場合はシーンを再生成する。

回転中心は (0, R, 0)。R はトーラスでは bounds.max.x + bounds.min.y、Kalpana では指定半径を使う。
下端からの角度 atan2(x, R − y) が +W/2 を超えると位置・姿勢・速度を Z 軸まわりに
−W 回転し、logicalSector を 1 増やす。−W/2 未満では逆方向に処理する。
境界上では移動せず、移動後 0.2 秒は再判定を抑止する。番号は −N/2 ～ N/2 − 1 で循環する。
30° の場合は境界が ±15°、番号が −6～+5 になる。

logicalSector × W を基準に、中心構造・建物・太陽光は負方向、スポークは正方向に回転補償する。
重力は Unity 下向きのまま。

実機では両方向の歩行・ジャンプ・直後の引き返しと一周を試し、位置、速度、視点、
VRChat が姿勢のロールを保持するか、中心構造の見え方とスポークの干渉を確認する。

## RRP（マルチプレイ再配置）と制限

PlayerObject内のStationを使い、他プレイヤーをセクタ相対位置へ再配置する。
所有者側StationはMobile、他クライアント側はImmobilizeForVehicleに分ける。
Origin相対の連続座標・向きをContinuous同期する。
受信側は初回の有効な姿勢を即時反映し、以降はOrigin空間で位置・回転を指数補間する。観察側のセクタ変更は補間後にそのフレームで反映する。

制限:
- ピックアップは非同期（保持したまま境界を越える動作は保証しない）。
- 非ヒューマノイドアバターは非対応（強制Station入室が成立しない場合、
  リモート表示は物理位置のままになる）。

### lit シーンの影の比較

通常の **Colony → Build scene** は従来角度・影距離上書きなし。
**Colony → Build with lighting options** では、各回空のシーンから
Current (50, −30, 0)、Axial (50, 0, 0)、Overhead (75, −30, 0) と
**Override shadow distance** を独立に選び、ウィンドウ内の Build scene を押す。
上書き用の Program Asset が自動生成されない場合は、SectorTeleport と同じ手順で
`Runtime/ColonyShadowDistance.cs` を指定する。

まず Current のまま上書きの有無を比較する。オンでは VRChat の PC Low / Medium / High に
100 / 150 / 200 m、非 PC に 50 m を指定する。ユーザー設定に警告が表示され、
影の範囲が広がると描画負荷が増え得る。次に距離を固定して角度だけを変える。
生成レポートの Sun と Shadow distance の項目を確認し、両形状で同じ視点・品質から
影の切れ目、境界往復時の影の連続性、フレーム時間を比較する。
