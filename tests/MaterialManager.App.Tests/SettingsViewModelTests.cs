using System.IO;
using System.Text.Json;
using MaterialManager.App.ViewModels;
using MaterialManager.Core;

namespace MaterialManager.App.Tests;

public sealed class SettingsViewModelTests
{
    static CreditConfig DefaultConfig() => Core.DefaultConfig.Create();

    static string Json<T>(T value) => JsonSerializer.Serialize(value, CreditConfig.JsonOptions);

    [Fact]
    public void 何も変えずに書き戻すと設定は変わらない()
    {
        var raw = DefaultConfig();
        var back = new SettingsViewModel(raw).ToConfig();

        Assert.Equal(Json(raw.Sources), Json(back.Sources));
        Assert.Equal(Json(raw.Works), Json(back.Works));
        Assert.Equal(Json(raw.Pinned), Json(back.Pinned));
        Assert.Equal(Json(raw.Outputs), Json(back.Outputs));
        Assert.Equal(Json(raw.Format), Json(back.Format));
        Assert.Equal(raw.HiddenCategories, back.HiddenCategories);
        Assert.Equal(raw.SelfLabels, back.SelfLabels);
        Assert.Equal(raw.SelfAuthors, back.SelfAuthors);
        Assert.Equal(raw.TachieRoots, back.TachieRoots);
        Assert.Equal(raw.ExcludePaths, back.ExcludePaths);
        // 並び順にない分類（概要欄に出さない分類）は末尾に加わるだけ
        Assert.Equal(raw.CategoryOrder, back.CategoryOrder.Take(raw.CategoryOrder.Count));
    }

    [Fact]
    public void 設定画面で扱わない項目は元の値を引き継ぐ()
    {
        var raw = DefaultConfig();
        raw.Overrides["eagle:ABC"] = new MaterialOverride { Author = "誰か" };
        raw.Plugins["Foo"] = new MaterialOverride { Title = "プラグイン" };
        raw.Projects.Add(new ProjectRule { ProjectPattern = "x.ymmp", Exclude = ["im1234567"] });
        raw.Cast["キャラA"] = new CastOverride { Engine = "A.I.VOICE2" };

        var back = new SettingsViewModel(raw).ToConfig();

        Assert.Equal("誰か", back.Overrides["eagle:ABC"].Author);
        Assert.Equal("プラグイン", back.Plugins["Foo"].Title);
        Assert.Equal(["im1234567"], back.Projects.Single().Exclude);
        Assert.Equal("A.I.VOICE2", back.Cast["キャラA"].Engine);
    }

    [Fact]
    public void 分類の表示切り替えと並び替えが書き戻される()
    {
        var vm = new SettingsViewModel(DefaultConfig(), ["効果音"]);
        var bgm = vm.Categories.Single(c => c.Name == "BGM");
        bgm.ShowInCredit = false;
        vm.Categories.Single(c => c.Name == "フォント").ShowInCredit = true;
        vm.Categories.Single(c => c.Name == "効果音").SelfLabel = "自作の効果音";
        vm.MoveCategoryCommand.Execute(bgm);

        var c = vm.ToConfig();
        Assert.Contains("BGM", c.HiddenCategories);
        Assert.DoesNotContain("フォント", c.HiddenCategories);
        Assert.Equal("自作の効果音", c.SelfLabels["効果音"]);
        Assert.True(c.CategoryOrder.IndexOf("BGM") < c.CategoryOrder.IndexOf("音声"));
    }

    [Fact]
    public void 配布元ルールの表記方式と分類ごとの表記が書き戻される()
    {
        var vm = new SettingsViewModel(DefaultConfig());
        var s = vm.Sources.Single(x => x.Name == "いらすとや");
        s.Display = "grouped";
        s.DisplayByCategoryText = "画像: summary\n動画: 制作者名のみ\nBGM: 作品IDのみ";
        s.AllowShorten = false;
        s.AliasesText = "みんちり, みんちりえ様FV";

        var rule = vm.ToConfig().Sources.Single(x => x.Name == "いらすとや");
        Assert.Equal(DisplayMode.Grouped, rule.Display);
        Assert.Equal(DisplayMode.Summary, rule.DisplayByCategory["画像"]);
        Assert.Equal(DisplayMode.AuthorOnly, rule.DisplayByCategory["動画"]);
        Assert.Equal(DisplayMode.IdsOnly, rule.DisplayByCategory["BGM"]);
        Assert.False(rule.AllowShorten);
        Assert.Equal(["みんちり", "みんちりえ様FV"], rule.Aliases);
        Assert.Empty(vm.Validate());
    }

    [Fact]
    public void 入力の誤りを保存前に検出する()
    {
        var vm = new SettingsViewModel(DefaultConfig());
        vm.Sources[0].NamePatternsText = "([壊れた";
        vm.Sources[1].Name = vm.Sources[0].Name;
        vm.Works.Add(new WorkSetting { Id = "abc123", Title = "x" });
        vm.ExcludeRules.Add(new ExcludeRuleSetting());
        vm.Outputs[0].MaxLength = 0;

        var errors = vm.Validate();
        Assert.Contains(errors, e => e.Contains("正規表現として正しくありません"));
        Assert.Contains(errors, e => e.Contains("が重複しています") && e.StartsWith("配布元ルール"));
        Assert.Contains(errors, e => e.Contains("abc123"));
        Assert.Contains(errors, e => e.Contains("すべての素材を除外"));
        Assert.Contains(errors, e => e.Contains("1 以上"));
    }

    [Fact]
    public void 書式のプレビューに出力先の記号と各表記方式が反映される()
    {
        var vm = new SettingsViewModel(DefaultConfig());
        vm.Outputs[0].AuthorPrefix = "＠";
        var preview = vm.Preview;
        // 既定は ID を括弧で囲む（ニコニコの概要欄で作品IDのリンクになる）。ID が無ければ括弧ごと消える
        Assert.Contains("・素材名1(nc9999999)＠素材配布元A", preview);
        Assert.Contains("・素材名2＠素材配布元B", preview);
        Assert.Contains("・素材名3ほか＠素材配布元C", preview);
        Assert.Contains("素材配布元E\n・素材名4(nc9999998)\n・素材名5\n", preview);

        vm.ItemFormat = "{title}_{ids}{at}{author}";
        Assert.Contains("・素材名1_nc9999999＠素材配布元A", vm.Preview);
        Assert.Contains("・素材名2＠素材配布元B", vm.Preview);
    }

    [Fact]
    public void ルールの無いプロジェクトの作者も並べ変えたときだけ保存する()
    {
        var vm = new SettingsViewModel(DefaultConfig(), projectAuthors: ["みんちりえ", "いらすとや", "Sotheiフリー素材", "みんちりえ"]);

        var detected = vm.Sources.Where(s => s.IsDetected).Select(s => s.Name).ToList();
        Assert.Equal(["Sotheiフリー素材", "みんちりえ"], detected);
        Assert.Contains("未登録", vm.Sources.Single(s => s.Name == "みんちりえ").Summary);

        // 変えていなければ保存しない
        Assert.DoesNotContain(vm.ToConfig().Sources, s => s.Name == "みんちりえ");

        var minchirie = vm.Sources.Single(s => s.Name == "みんちりえ");
        minchirie.Display = "grouped";
        Assert.DoesNotContain("未登録", minchirie.Summary);
        var saved = vm.ToConfig().Sources;
        Assert.Equal(DisplayMode.Grouped, saved.Single(s => s.Name == "みんちりえ").Display);
        Assert.DoesNotContain(saved, s => s.Name == "Sotheiフリー素材");
        Assert.Empty(vm.Validate());
    }

    [Fact]
    public void 配布元ルールのメモを保存しEagleのメモは読むだけで押したときだけ追加する()
    {
        var raw = DefaultConfig();
        raw.Sources[1].Note = "商用は20点まで";
        var notes = new Dictionary<string, IReadOnlyList<string>>
        {
            ["いらすとや"] = ["利用規約: https://example.com/terms", "商用は20点まで"],
            ["素材配布元A"] = ["クレジット表記は不要"],
        };
        var vm = new SettingsViewModel(raw, projectAuthors: ["素材配布元A"], eagleNotes: notes);

        var irasutoya = vm.Sources.Single(s => s.Name == "いらすとや");
        Assert.Equal("商用は20点まで", irasutoya.Note);
        Assert.Equal(2, irasutoya.EagleNotes.Count);
        // 開いただけではルールのメモは変わらない（Eagle の内容は写さない）
        Assert.Equal("商用は20点まで", vm.ToConfig().Sources.Single(s => s.Name == "いらすとや").Note);

        irasutoya.AppendNoteCommand.Execute("利用規約: https://example.com/terms");
        irasutoya.AppendNoteCommand.Execute("商用は20点まで");
        Assert.Equal("商用は20点まで\n利用規約: https://example.com/terms", vm.ToConfig().Sources.Single(s => s.Name == "いらすとや").Note);

        // ルールの無い作者にも Eagle のメモが付く
        Assert.Equal(["クレジット表記は不要"], vm.Sources.Single(s => s.Name == "素材配布元A").EagleNotes);
        Assert.False(vm.Sources.Single(s => s.Name == "効果音ラボ").HasEagleNotes);
    }

    [Fact]
    public void 折り畳んだ詳細設定の見出しに入力済みの項目を出す()
    {
        var vm = new SettingsViewModel(DefaultConfig());
        var s = vm.Sources.Single(x => x.Name == "効果音ラボ");
        Assert.Equal("入力あり: ドメイン", s.DetailSummary);

        var changed = new List<string?>();
        s.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        s.AliasesText = "効果音ラボ様";
        Assert.Contains(nameof(SourceSetting.DetailSummary), changed);
        Assert.Equal("入力あり: ドメイン・別名", s.DetailSummary);

        Assert.StartsWith("未入力", new SourceSetting { Name = "新しい配布元" }.DetailSummary);
    }

    [Fact]
    public void 配布元ルールを編集で作者のルールを選んだ状態で開く()
    {
        var raw = DefaultConfig();
        raw.Sources[1].Aliases = ["いらすとや様"];
        var vm = new SettingsViewModel(raw);

        vm.SelectSourceFor("イラストac");
        Assert.Equal(2, vm.PageIndex);
        Assert.Equal("イラストAC", vm.SelectedSource!.Name);

        vm.SelectSourceFor("いらすとや様");
        Assert.Equal("いらすとや", vm.SelectedSource!.Name);

        // ルールが無い作者は「未登録」として足して選ぶ（変えなければ保存しない）
        vm.SelectSourceFor("素材配布元A");
        Assert.True(vm.SelectedSource!.IsDetected);
        Assert.Equal("素材配布元A", vm.SelectedSource.Name);
        Assert.DoesNotContain(vm.ToConfig().Sources, s => s.Name == "素材配布元A");

        // 作者が分からなければページを開くだけ
        var other = new SettingsViewModel(DefaultConfig());
        other.SelectSourceFor(null);
        Assert.Equal(2, other.PageIndex);
        Assert.Equal("効果音ラボ", other.SelectedSource!.Name);
    }

    [Fact]
    public void 別名で登録済みの作者と自分の名義は並べない()
    {
        var raw = DefaultConfig();
        raw.Sources[0].Aliases = ["効果音ラボ様"];
        raw.SelfAuthors = ["自分"];
        var vm = new SettingsViewModel(raw, projectAuthors: ["効果音ラボ様", "自分"]);

        Assert.DoesNotContain(vm.Sources, s => s.IsDetected);
    }

    [Fact]
    public void 分類の見出しの書式がプレビューと設定に反映される()
    {
        var vm = new SettingsViewModel(DefaultConfig()) { CategoryHeader = "■{category}" };
        Assert.Contains("■画像\n", vm.Preview);
        Assert.Equal("■{category}", vm.ToConfig().Format.CategoryHeader);
        Assert.Empty(vm.Validate());

        vm.CategoryHeader = "■画像";
        Assert.Contains(vm.Validate(), e => e.Contains("{category}"));
    }

    [Fact]
    public void 一般の表記方式からリンクで書式_出力のページへ移る()
    {
        var vm = new SettingsViewModel(DefaultConfig());
        vm.GoToPageCommand.Execute("6");
        Assert.Equal("書式・出力", vm.Pages[vm.PageIndex].Title);
        vm.GoToPageCommand.Execute("2");
        Assert.Equal("配布元ルール", vm.Pages[vm.PageIndex].Title);
    }

    [Fact]
    public void 設定画面から保存すると元のconfig_jsonを一度だけ残す()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mm-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "config.json");
            new ConfigStore(path).EnsureCreated(Path.Combine(dir, "default-config.json"));
            var originalText = File.ReadAllText(path);
            var store = new ConfigStore(path);

            var vm = new SettingsViewModel(store.LoadRaw()) { SelfAuthorsText = "自分の名義、別名義" };
            store.SaveConfig(vm.ToConfig());
            Assert.Equal(originalText, File.ReadAllText(store.OriginalConfigPath));
            Assert.Equal(["自分の名義", "別名義"], store.LoadRaw().SelfAuthors);

            // 2回目の保存ではコメント付きの元ファイルを上書きしない
            store.SaveConfig(new SettingsViewModel(store.LoadRaw()) { RequireIdOrAuthor = false }.ToConfig());
            Assert.Equal(originalText, File.ReadAllText(store.OriginalConfigPath));
            Assert.False(store.LoadRaw().RequireIdOrAuthor);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
