namespace MaterialManager.Core;

/// <summary>ymmp・PC から自動で見つけた情報（設定に書かなくても動くようにするためのもの）</summary>
public sealed record PipelineEnvironment(
    /// <summary>YMM4 のフォルダ（見つからなければ null）</summary>
    string? Ymm4Directory,
    /// <summary>読み込んだ YMM4 の使用素材一覧の設定</summary>
    string? Ymm4SettingsFile,
    /// <summary>「編集ソフト」の行</summary>
    PinnedItem? Application,
    ResolveContext Context);

public sealed class PipelineResult
{
    public required ScanResult Scan { get; init; }
    public required List<ResolvedMaterial> Materials { get; init; }
    public required List<CreditLine> Lines { get; init; }
    public required List<CreditText> Texts { get; init; }
    public required string IdList { get; init; }
    /// <summary>キャスト（キャスト欄の並び順）</summary>
    public required List<CastEntry> Cast { get; init; }
    /// <summary>クレジット文の行の並び（一覧の「クレジット順」・手動の並べ替え用）</summary>
    public List<CreditOrderItem> CreditOrder { get; init; } = [];
    /// <summary>キャストの並び（キャラクタータブの並べ替え用）</summary>
    public List<CreditOrderItem> CastOrder { get; init; } = [];
    public required PipelineEnvironment Environment { get; init; }
    public string CommonText { get; init; } = "";
    /// <summary>タイムスタンプを概要欄に入れるか（無効でも入力内容は Timestamps に入る）</summary>
    public bool TimestampsEnabled { get; init; }
    public List<TimestampEntry> Timestamps { get; init; } = [];
    public string? Ymm4SettingsFile => Environment.Ymm4SettingsFile;
}

/// <summary>ymmp の走査 → 判定 → クレジット文の生成をまとめて行う（CLI とアプリで共通）</summary>
public static class CreditPipeline
{
    /// <param name="cachedScan">設定の編集だけなら前回の走査結果を使い回せる（ymmp の読み直しを省く）</param>
    public static PipelineResult Run(CreditConfig config, string ymmpPath, ScanResult? cachedScan = null)
    {
        var scan = cachedScan ?? YmmpScanner.Scan(ymmpPath, new ScanOptions { AlwaysUsedTimelines = config.AlwaysUsedTimelinesFor(ymmpPath) });
        var ymm4Dir = Ymm4Locator.Find(config.Ymm4Directory, scan, config.AutoDetectYmm4);
        var ymm4 = Ymm4ResourceSettings.Load(ymm4Dir);

        // 立ち絵のまとめ方: 設定のフォルダ ＋ キャラクターの立ち絵フォルダから推定したもの
        var (roots, units) = TachieInference.Infer(scan);
        var context = new ResolveContext(
            config.TachieRoots.Concat(roots).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            units,
            // YMM4 のフォルダ（同梱素材・YMM4 内のキャプチャ）はクレジット対象外
            config.ExcludePaths.Concat(ymm4Dir is null ? [] : [ymm4Dir]).Distinct(StringComparer.OrdinalIgnoreCase).ToList());

        var resolver = new MaterialResolver(config, ymm4, new EagleLibraryCache(), new PluginDetailsReader(ymm4Dir), context);
        var materials = resolver.Resolve(scan);
        var env = new PipelineEnvironment(ymm4Dir, ymm4.SourceFile, config.IncludeApplication ? ApplicationCredit(ymm4, ymm4Dir) : null, context);
        return Build(config, scan, materials, env);
    }

    /// <summary>判定結果からクレジット文だけ作り直す</summary>
    public static PipelineResult Build(CreditConfig config, ScanResult scan, List<ResolvedMaterial> materials, PipelineEnvironment env)
    {
        var builder = new CreditBuilder(config, env.Application);
        var lines = builder.BuildLines(materials, scan.ProjectPath);
        var castEntries = builder.OrderCast(builder.ResolveCast(scan.Cast), scan.ProjectPath);
        var cast = CreditBuilder.BuildCast(castEntries);
        var commonText = config.Projects
            .Where(p => scan.ProjectPath.Contains(p.ProjectPattern, StringComparison.OrdinalIgnoreCase))
            .Select(p => p.CommonText).LastOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? "";
        var projects = config.Projects.Where(p => scan.ProjectPath.Contains(p.ProjectPattern, StringComparison.OrdinalIgnoreCase)).ToList();
        var timestampsEnabled = projects.Any(p => p.TimestampsEnabled);
        var timestamps = projects.Select(p => p.Timestamps).LastOrDefault(t => t.Count > 0) ?? Core.Timestamps.Defaults();
        return new PipelineResult
        {
            Scan = scan,
            Materials = materials,
            Lines = lines,
            Texts = config.Outputs.Select(o => builder.BuildText(lines, cast, o, commonText, timestampsEnabled ? timestamps : null)).ToList(),
            Cast = castEntries,
            CreditOrder = builder.CreditOrder(lines),
            CastOrder = CreditBuilder.CastOrder(castEntries),
            CommonText = commonText,
            TimestampsEnabled = timestampsEnabled,
            Timestamps = timestamps,
            IdList = builder.BuildIdList(materials, scan.ProjectPath, castEntries),
            Environment = env,
        };
    }

    /// <summary>
    /// 「編集ソフト」の行。YMM4 の使用素材一覧の設定（app://）にあればその名前・作者・IDを使う。
    /// 設定が無ければ YMM4 自体のクレジット（ニコニ・コモンズ nc236011 / 饅頭遣い）
    /// </summary>
    static PinnedItem? ApplicationCredit(Ymm4ResourceSettings ymm4, string? ymm4Dir)
    {
        if (ymm4.Entries.FirstOrDefault(e => e.Key.StartsWith("app://", StringComparison.OrdinalIgnoreCase)) is { } app)
        {
            return new PinnedItem
            {
                Category = "編集ソフト",
                Title = app.Name ?? app.Key["app://".Length..],
                Author = app.Author,
                ContentIds = app.ContentId is { } id ? [id] : [],
            };
        }
        if (ymm4Dir is null) return null;
        var lite = Path.GetFileName(ymm4Dir).Contains("Lite", StringComparison.OrdinalIgnoreCase);
        return new PinnedItem
        {
            Category = "編集ソフト",
            Title = lite ? "ゆっくりMovieMaker4 Lite" : "ゆっくりMovieMaker4",
            Author = "饅頭遣い",
            ContentIds = ["nc236011"],
        };
    }
}
