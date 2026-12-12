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
