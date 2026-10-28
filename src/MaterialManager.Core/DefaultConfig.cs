namespace MaterialManager.Core;

/// <summary>
/// 初回起動時の設定。人や PC によって変わるものは入れず、誰にでも当てはまる最小限だけにする
/// （YMM4 のフォルダ・立ち絵のまとめ方などは ymmp・YMM4・Eagle から実行時に読み取る）。
/// 配布元ルールは代表的なフリー素材サイトだけ。ほかはアプリの「設定」画面で追加する。
/// </summary>
public static class DefaultConfig
{
    public const string FileName = "default-config.json";

    public static CreditConfig Create() => new()
    {
        // 見た目の素材 → 音声 → エフェクト・プラグイン → 編集ソフト（YMM4 は必ず入る）→ その他
        CategoryOrder = ["立ち絵", "画像", "動画", "音声", "BGM", "映像エフェクト", "音声エフェクト", "プラグイン", "編集ソフト", "その他"],
        HiddenCategories = ["カスタムボイス", "フォント"],
        Sources =
        [
            new SourceRule { Name = "効果音ラボ", Domains = ["soundeffect-lab.info"], Display = DisplayMode.AuthorOnly },
            new SourceRule { Name = "いらすとや", Domains = ["irasutoya.com"], Display = DisplayMode.Summary },
            new SourceRule { Name = "イラストAC", Domains = ["ac-illust.com"], Display = DisplayMode.Summary },
        ],
    };

    /// <summary>default-config.json の先頭に付ける説明（読み込み時はコメントとして無視される）</summary>
    public const string Header =
        "// NYくれじっとめーかー for YMM4 の既定の設定。初めて起動したときに、これを元にユーザーの config.json を作ります。\n" +
        "// 自動で生成したファイルです。編集してもかまいません（削除すると次の起動時に作り直します）。\n";
}
