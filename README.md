<p align="center">
  <img src="resources/icon.png" width="128" alt="NYくれじっとめーかー for YMM4 のアイコン" />
</p>

# NYくれじっとめーかー for YMM4

**ゆっくりMovieMaker4（YMM4）のプロジェクトから、動画の概要欄に載せる素材クレジットと親作品IDを作るツール**です。
N はニコニコ、Y は YouTube。どちらの概要欄にもそのまま貼れる文を作ります。

> YMM4 の公式ツールではありません。YMM4 の作者・ニコニコ・YouTube・Eagle とは関係のない個人の制作物です。

## できること

- **使った素材を自動で洗い出す** — ymmp を開くだけで、立ち絵・画像・動画・音声・BGM・プラグイン・キャラクター（合成音声ソフト）を一覧にします。メインから使われていないシーンや非表示のアイテムは自動で外します。
- **作者と作品IDを自動で判定する** — YMM4 の「使用素材一覧」で入力した制作者、Eagle の URL・メモ・タグ、ファイル名の `@作者`・`nc123456`、配布サイトのドメインから判定します。分からないものは一覧で「作者不明」と知らせます。
- **ニコニコ用・YouTube 用のクレジット文を作る** — 書き方（1素材1行・「ほか」でまとめる・制作者名のみ・作品IDのみ・URL 付きなど）を選べます。ニコニコの 1200 文字の上限（改行を `<br>` として数える投稿画面と同じ数え方）に収まるよう自動で短くします。
- **親作品IDの一覧を作る** — コモンズの親作品登録にそのまま貼れる、スペース区切りの一覧です。
- **概要欄の全文をまとめてコピー** — 動画の説明・タイムスタンプ（ニコニコは `#mm:ss`、YouTube は `mm:ss`）・クレジットを合わせてプレビューし、コピーできます。
- **一度直せば次の動画から自動** — 作者や作品名の上書き、配布サイトごとの書き方は保存され、ほかの動画でも使われます。

## ダウンロード

[Releases](../../releases) から最新の `NYCreditMaker-vX.Y.Z-win-x64.zip` をダウンロードし、好きな場所に展開してください。
`NYCreditMaker.exe` を起動するだけで使えます（インストール不要、.NET のインストールも不要）。

**動作環境**: Windows 10 / 11（64 ビット）

> 署名をしていないため、初回起動時に Windows の「PC が保護されました」（SmartScreen）が出ることがあります。
> その場合は「詳細情報」→「実行」で起動できます。

## はじめかた

1. `NYCreditMaker.exe` を起動します。初回は **初回設定** が開き、クレジットの書き方・分類の並び・出力先などを例を見ながら決められます（「あとで設定する」で既定のまま始めても大丈夫です）。
2. YMM4 のプロジェクト（`.ymmp`）を **「開く」かウィンドウへのドラッグ＆ドロップ** で読み込みます。
3. 初めて開くプロジェクトでは **プロジェクト設定** が出ます。サムネイル用など、メインから使われていないシーンの素材も載せたいときはチェックします。
4. 素材一覧で「作者不明」「未記録」を確認し、必要なら作者や作品名を直します（一覧のセルをダブルクリック、または右側の「クレジット情報の上書き」）。
5. 画面下の **ニコニコ / YouTube / 親作品ID** タブで文を確認し、「全文コピー」で概要欄に貼り付けます。

使い方の詳細・設定項目の一覧は [docs/MANUAL.md](docs/MANUAL.md) を見てください。

## Eagle を使っている場合

[Eagle](https://eagle.cool/) で素材を管理していると、素材ごとの **URL・メモ・タグ・フォルダ** から作者や作品IDを読み取ります。
Eagle の URL 欄に配布ページを入れておくと、次からはそのサイトの素材の作者が自動で決まります。
Eagle が無くても使えます（素材ごとにダウンロード元の URL を手で入れられます）。

Eagle のライブラリは**読むだけで、書き換えません**。

## データの保存場所とプライバシー

- 設定と編集内容は `%APPDATA%\YMM4MaterialManager\`（`config.json`・`edits.json`）に保存されます。
- アプリはインターネットに接続しません。配布ページなどのリンクを押したときに、既定のブラウザで開くだけです。
- ymmp・YMM4 の設定・Eagle のライブラリ・プラグイン DLL は読むだけで、書き換えません。

## 開発

.NET 10 SDK が必要です。

```bash
# アプリを起動
dotnet run --project src/MaterialManager.App

# テスト
dotnet test

# 単体 exe（publish/NYCreditMaker.exe）を作る
dotnet publish src/MaterialManager.App -c Release -r win-x64 -o publish
```

| フォルダ | 中身 |
|---|---|
| `src/MaterialManager.Core` | ymmp の読み取り・作者の判定・クレジット文の生成（画面に依存しない） |
| `src/MaterialManager.App` | WPF のアプリ（[MaterialDesignInXamlToolkit](https://github.com/MaterialDesignInXAML/MaterialDesignInXamlToolkit)） |
| `src/MaterialManager.Cli` | コマンドライン版（`scan <ymmp>` で TSV とクレジット文を書き出す） |
| `tests/` | xUnit のテスト |
| `docs/` | 使い方の詳細（[MANUAL.md](docs/MANUAL.md)）・画面ルール（[UI_GUIDELINES.md](docs/UI_GUIDELINES.md)） |

アイコンは `resources/icon.png` から `python tools/make_icon.py`（Pillow が必要）で `resources/icon.ico` を作ります。

## ライセンス

[GNU General Public License v3.0](LICENSE)

使用しているライブラリのライセンスは [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) にあります。
