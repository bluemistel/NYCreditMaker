namespace MaterialManager.Core;

/// <summary>
/// クレジット文の1行（またはキャスト欄の1人）の並び。一覧の「クレジット順」と手動の並べ替えに使う。
/// </summary>
/// <param name="Category">分類（キャストは "キャスト"）。並べ替えは同じ分類の中だけ</param>
/// <param name="Group">まとまり（同じ制作者・同じ合成音声ソフト）。まとまりは常に連続して並ぶ</param>
/// <param name="Segment">分類の中の区画（通常の行 → 自作 → 作品IDのみ → 見出し表記）。区画をまたいでは動かせない</param>
/// <param name="Keys">一覧の行のキー（素材は UnitKey、キャストはキャラクター名）</param>
public sealed record CreditOrderItem(string Category, string Group, int Segment, IReadOnlyList<string> Keys);

/// <summary>↑↓ による手動の並べ替え</summary>
public static class CreditOrdering
{
    /// <summary>key を含む行を direction（-1 で上、+1 で下）に動かせるか</summary>
    public static bool CanMove(IReadOnlyList<CreditOrderItem> items, string key, int direction) =>
        Neighbor(items, key, direction) is not null;

    /// <summary>
    /// key を含む行を1つ上（direction = -1）か下（+1）に動かした並びを、全体のキーの並びで返す（動かせなければ null）。
    /// 隣が同じまとまりなら行どうしを入れ替え、別のまとまりならまとまりごと入れ替える
    /// （まとまりは連続して並ぶので、行だけ動かしても見た目が変わらないのを防ぐ）
    /// </summary>
    public static List<string>? Move(IReadOnlyList<CreditOrderItem> items, string key, int direction)
    {
        if (Neighbor(items, key, direction) is not { } n) return null;
        var list = items.ToList();
        var i = IndexOf(list, key);
        if (list[n].Group == list[i].Group)
        {
            (list[i], list[n]) = (list[n], list[i]);
        }
        else
        {
            var (first, second) = direction < 0 ? (Block(list, n), Block(list, i)) : (Block(list, i), Block(list, n));
            // first のまとまりと second のまとまりを入れ替える（second は first の直後にある）
            var a = list.GetRange(first.Start, first.Count);
            var b = list.GetRange(second.Start, second.Count);
            list.RemoveRange(first.Start, first.Count + second.Count);
            list.InsertRange(first.Start, b.Concat(a));
        }
        return list.SelectMany(x => x.Keys).ToList();
    }

    static int IndexOf(List<CreditOrderItem> list, string key) =>
        list.FindIndex(x => x.Keys.Contains(key, StringComparer.OrdinalIgnoreCase));

    /// <summary>同じ分類・同じ区画の隣の行の位置</summary>
    static int? Neighbor(IReadOnlyList<CreditOrderItem> items, string key, int direction)
    {
        var list = items as List<CreditOrderItem> ?? items.ToList();
        var i = IndexOf(list, key);
        if (i < 0) return null;
        var n = i + Math.Sign(direction);
        if (n < 0 || n >= list.Count) return null;
        return list[n].Category == list[i].Category && list[n].Segment == list[i].Segment ? n : null;
    }

    /// <summary>index を含むまとまり（同じ分類・区画・グループの連続した範囲）</summary>
    static (int Start, int Count) Block(List<CreditOrderItem> list, int index)
    {
        bool Same(int j) => list[j].Category == list[index].Category && list[j].Segment == list[index].Segment && list[j].Group == list[index].Group;
        var start = index;
        while (start > 0 && Same(start - 1)) start--;
        var end = index;
        while (end < list.Count - 1 && Same(end + 1)) end++;
        return (start, end - start + 1);
    }

    /// <summary>手動の並び（キーの並び）からキーごとの順位を作る。無いキーは後ろ</summary>
    public static Dictionary<string, int> Ranks(IEnumerable<string> order)
    {
        var ranks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var k in order) ranks.TryAdd(k, ranks.Count);
        return ranks;
    }
}
