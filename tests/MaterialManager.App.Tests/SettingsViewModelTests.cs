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
        Assert.True(c.CategoryOrder.IndexOf("BGM") < c.CategoryOrder.IndexOf("MMD"));
    }

    [Fact]
    public void 配布元ルールの表記方式と分類ごとの表記が書き戻される()
    {
        var vm = new SettingsViewModel(DefaultConfig());
        var s = vm.Sources.Single(x => x.Name == "いらすとや");
        s.Display = "grouped";
        s.DisplayByCategoryText = "画像: summary\n動画: 制作者名のみ";
        s.AllowShorten = false;
        s.AliasesText = "みんちり, みんちりえ様FV";

        var rule = vm.ToConfig().Sources.Single(x => x.Name == "いらすとや");
        Assert.Equal(DisplayMode.Grouped, rule.Display);
        Assert.Equal(DisplayMode.Summary, rule.DisplayByCategory["画像"]);
        Assert.Equal(DisplayMode.AuthorOnly, rule.DisplayByCategory["動画"]);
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
        vm.ItemFormat = "{title}({ids}){at}{author}";
        var preview = vm.Preview;
        Assert.Contains("・教室の前の方（日中）(nc295951)＠みんちりえ", preview);
        Assert.Contains("・放送室のマイク＠Sotheiフリー素材", preview);
        Assert.Contains("・ノアの箱舟ほか＠いらすとや", preview);
        Assert.Contains("みんちりのfanbox\n・レトロな図書室（日中）", preview);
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
