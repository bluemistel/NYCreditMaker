using System.Text;
using MaterialManager.Core;

Console.OutputEncoding = Encoding.UTF8;

if (args.Length < 2 || args[0] != "scan")
{
    Console.WriteLine("""
        使い方: MaterialManager.Cli scan <ymmpファイル> [--config 設定.json] [--out 出力フォルダ]

        出力:
          materials.tsv       素材一覧（Excel/スプレッドシートで開ける。状態・除外理由・根拠・Eagleメモ付き）
          credit_*.txt        出力先（config の outputs）ごとのクレジット文。文字数を超えたら自動短縮
          ids.txt             親作品登録用ID（スペース区切り）
        """);
    return 1;
}

var ymmp = Path.GetFullPath(args[1]);
var store = new ConfigStore(Option("--config") ?? ConfigStore.DefaultConfigPath);
var outDir = Option("--out") ?? Path.Combine(Environment.CurrentDirectory, "out", Path.GetFileNameWithoutExtension(ymmp));

if (store.EnsureCreated())
    Console.WriteLine($"設定ファイルを作成しました: {store.ConfigPath}");
var config = store.Load();

var result = CreditPipeline.Run(config, ymmp);
var (scan, materials, lines, texts, ids) = (result.Scan, result.Materials, result.Lines, result.Texts, result.IdList);

Directory.CreateDirectory(outDir);
var utf8Bom = new UTF8Encoding(true);
File.WriteAllText(Path.Combine(outDir, "materials.tsv"), Tsv(materials), utf8Bom);
foreach (var t in texts)
    File.WriteAllText(Path.Combine(outDir, t.Profile.File), t.Combined, utf8Bom);
File.WriteAllText(Path.Combine(outDir, "ids.txt"), ids, utf8Bom);

Console.WriteLine($"プロジェクト: {ymmp}");
var env = result.Environment;
Console.WriteLine($"YMM4: {env.Ymm4Directory ?? "(見つかりません。config.json の ymm4Directory で指定できます)"}");
Console.WriteLine($"YMM4設定: {env.Ymm4SettingsFile ?? "(見つかりません)"}");
Console.WriteLine($"立ち絵: {string.Join(" / ", env.Context.TachieRoots.Concat(env.Context.TachieUnits).DefaultIfEmpty("(キャラクターの立ち絵なし)"))}");
Console.WriteLine($"シーン: {string.Join(" / ", scan.Timelines.Select(t => t.IsUsed ? t.Name : t.Name + "(未使用)"))}");
Console.WriteLine($"素材 {materials.Count} 件 / クレジット行 {lines.Count} 件");
foreach (var g in materials.GroupBy(m => m.Status).OrderBy(g => g.Key))
    Console.WriteLine($"  {Label(g.Key)}: {g.Count()}");
foreach (var t in texts)
{
    var limit = t.Profile.MaxLength is { } max ? $" / {max}" : "";
    var shortened = t.Shortened.Count > 0 ? "（短縮: " + string.Join(", ", t.Shortened) + "）" : "";
    Console.WriteLine($"{t.Profile.Name}: {t.Length}{limit} 文字{shortened}");
}
Console.WriteLine($"親作品ID: {ids.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length} 件");

Section("作者不明（作品IDはあるので概要欄に載ります。作者を overrides / works に追加してください）",
    materials.Where(m => m.Status == ResolveStatus.Unresolved && !config.HiddenCategories.Contains(m.Category)));
Section("未記録（IDも作者もないため候補外。載せるなら projects の include か overrides に追加）",
    materials.Where(m => m.Status == ResolveStatus.Unrecorded && !config.HiddenCategories.Contains(m.Category)));
Section("除外（作品IDや作者が記録されているもののみ表示）",
    materials.Where(m => m.Status == ResolveStatus.Excluded && m.ExcludeReason is not ("カスタムボイス" or "除外パス")
        && (m.Author is not null || m.ContentIds.Count > 0)),
    m => m.ExcludeReason);

Console.WriteLine();
Console.WriteLine($"出力先: {outDir}");
return 0;

void Section(string title, IEnumerable<ResolvedMaterial> items, Func<ResolvedMaterial, string?>? note = null)
{
    var groups = items.GroupBy(m => m.UnitKey).OrderBy(g => g.First().Category).ToList();
    if (groups.Count == 0) return;
    Console.WriteLine();
    Console.WriteLine($"■ {title}");
    foreach (var g in groups)
    {
        var m = g.First();
        var extra = string.Join("  ", new[] { note?.Invoke(m), string.Join(" ", m.ContentIds), m.Author, m.EagleUrl }.Where(x => !string.IsNullOrEmpty(x)));
        Console.WriteLine($"  [{m.Category}] {m.Title}  {extra}");
        Console.WriteLine($"      {(g.Count() > 1 ? m.UnitKey : m.Source.Key)}");
    }
}

string? Option(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

static string Label(ResolveStatus s) => s switch
{
    ResolveStatus.Resolved => "判明",
    ResolveStatus.Unresolved => "作者不明",
    ResolveStatus.Unrecorded => "未記録",
    _ => "除外",
};

static string Tsv(List<ResolvedMaterial> materials)
{
    var sb = new StringBuilder();
    sb.AppendLine("状態\t除外理由\t分類\t作品名\t作者\t作品ID\t配布ページ\t使用回数\t未使用回数\tシーン\t根拠\tEagle URL\tEagleメモ\tEagleタグ\tパス");
    foreach (var m in materials.OrderBy(m => m.Status).ThenBy(m => m.Category).ThenBy(m => m.Author).ThenBy(m => m.Title))
    {
        sb.AppendJoin('\t',
            Label(m.Status),
            m.ExcludeReason ?? "",
            m.Category,
            m.Title,
            m.Author ?? "",
            string.Join(" ", m.ContentIds),
            string.Join(" ", m.ContentIds.Select(ContentIds.Url)),
            m.Source.UseCount,
            m.Source.UnusedCount,
            string.Join("/", m.Source.Timelines),
            string.Join(",", m.Evidence),
            m.EagleUrl ?? "",
            Clean(m.EagleNote),
            string.Join(",", m.EagleTags),
            m.Source.Key);
        sb.AppendLine();
    }
    return sb.ToString();

    static string Clean(string? s) => (s ?? "").Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
}
