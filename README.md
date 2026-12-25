# Costume Clipping Checker

アバターに一般的な姿勢を取らせて、衣装の貫通（体が服を突き抜ける所）を調べるツール

## Install

### VCC用インストーラーunitypackageによる方法（おすすめ）

https://github.com/Narazaka/costume-clipping-checker/releases/latest から `net.narazaka.vrchat.costume-clipping-checker-installer.zip` をダウンロードして解凍し、対象のプロジェクトにインポートする。

### VCCによる方法

1. https://vpm.narazaka.net/ から「Add to VCC」ボタンを押してリポジトリをVCCにインストールします。
2. VCCでSettings→Packages→Installed Repositoriesの一覧中で「Narazaka VPM Listing」にチェックが付いていることを確認します。
3. アバタープロジェクトの「Manage Project」から「Costume Clipping Checker」をインストールします。

## Usage

1. メニューの「Tools」→「Costume Clipping Checker」を開き、アバターを指定します。体のメッシュと調べる服は自動で選ばれます。違うときは直してください。
2. 「調べる」を押すと、貫通した姿勢が面積の大きい順に並びます。
3. 姿勢を選ぶと、その姿勢のアバターと貫通した所（赤）が表示されます。ドラッグで回転、ホイールで拡大縮小できます。

元のアバターは変更しません。

### 調べる姿勢

- 座る、しゃがむ、万歳、前にかがむなど、よくある姿勢
- 関節を1つずつ、可動域の両端まで動かした姿勢

### 貫通とみなす条件

直立時に服で覆われていた肌（服までの距離が体の高さの約3%以内）のうち、次をすべて満たす所を数えます。カメラの向きには左右されません。

- 肌の外側に服が無く、すぐ下（体の高さの約2%以内）に服がある
- いずれかの方向から見える（曲げた関節の内側などに隠れた所は数えない）

面積は、いちばんよく見える向きから見える分です。

直立時から貫通している所は「直立」に出し、ほかの姿勢では数えません。

### Modular Avatarの扱い

- Merge Armature、Bone Proxy: ビルド後と同じように服を体に付けて調べます。
- Shape Changer: 有効な物を反映します。削除される肌は数えません。「Shape Changer が削除する肌も調べる」にチェックを入れると、素体隠しを外したら貫通するかを確かめられます。
- Mesh Cutter: 反映しません。無い場合にどこが貫通するかを調べます。

### 分からないこと

- PhysBoneの揺れは再現しません。揺れる部分の貫通には「揺れ物」と付きます。
- 体から離れた服（広がったスカートなど）は、肌を覆っているとみなさないため対象になりません。
- 透明な部分のある服も、面があれば覆っているとみなします。

## 更新履歴

- 0.1.0: リリース

## License

[Zlib License](LICENSE.txt)
