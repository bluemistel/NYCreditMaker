using MaterialManager.App.ViewModels;

namespace MaterialManager.App.Tests;

/// <summary>素材一覧の検索</summary>
public sealed class SearchTests
{
    [Fact]
    public void 検索欄をクリアボタンで消したnullは空欄と同じですべて一致する()
    {
        // MaterialDesign のクリアボタンは Text に null を入れる。以前は null で例外になり、
        // 一覧が絞り込まれたまま戻らず、続けて「すべて表示」を押すとアプリが落ちていた
        Assert.True(MainViewModel.MatchesSearch(null, "素材名1"));
        Assert.True(MainViewModel.MatchesSearch("", "素材名1"));
        Assert.True(MainViewModel.MatchesSearch(" 　", "素材名1"));
    }

    [Fact]
    public void スペース区切りの語がすべて含まれる素材だけ一致する()
    {
        var text = "素材名1\n素材配布元A\nnc9999999";
        Assert.True(MainViewModel.MatchesSearch("素材名 配布元a", text));
        Assert.True(MainViewModel.MatchesSearch("nc9999999　素材", text));
        Assert.False(MainViewModel.MatchesSearch("素材名 配布元B", text));
    }
}
