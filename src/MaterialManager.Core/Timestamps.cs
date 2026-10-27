using System.Globalization;

namespace MaterialManager.Core;

/// <summary>タイムスタンプ（チャプター）1行。時刻は「時:分:秒」「分:秒」「秒」のどれでも入力できる</summary>
public sealed class TimestampEntry
{
    public string Time { get; set; } = "";
    public string Label { get; set; } = "";
}

/// <summary>概要欄のタイムスタンプの書き方</summary>
public enum TimestampStyle
{
    /// <summary>ニコニコ: 「#mm:ss」（mm は分の合計。1時間以上でも #62:03）</summary>
    Niconico,
    /// <summary>YouTube: 「mm:ss」（1時間以上は「h:mm:ss」）</summary>
    YouTube,
}

/// <summary>タイムスタンプの入力補助（共通記入欄の下に付けて、出力先ごとの書き方で概要欄に入れる）</summary>
public static class Timestamps
{
    /// <summary>入力欄の初期値（YouTube のチャプターは3つ以上・最初が 0:00 である必要がある）</summary>
    public static List<TimestampEntry> Defaults() =>
    [
        new() { Time = "0:00:00", Label = "チャプター1" },
        new() { Time = "0:01:00", Label = "チャプター2" },
        new() { Time = "0:02:00", Label = "チャプター3" },
    ];

    /// <summary>「1:02:03」「2:03」「45」を時間にする。読めなければ null</summary>
    public static TimeSpan? Parse(string? text)
    {
        var parts = (text ?? "").Trim().Replace('：', ':').Split(':');
        if (parts.Length is 0 or > 3 || parts.Any(p => !int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out _))) return null;
        var n = parts.Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray();
        // 時刻の先頭以外は 0〜59（分・秒）
        if (n.Skip(1).Any(x => x > 59)) return null;
        var (h, m, s) = n.Length switch { 3 => (n[0], n[1], n[2]), 2 => (0, n[0], n[1]), _ => (0, 0, n[0]) };
        return new TimeSpan(h, m, s);
    }

    /// <summary>出力先の書き方にする（ニコニコ「#00:01」、YouTube「00:01」「1:02:03」）</summary>
    public static string Format(TimeSpan t, TimestampStyle style) => style switch
    {
        TimestampStyle.Niconico => $"#{(int)t.TotalMinutes:00}:{t.Seconds:00}",
        _ => t.Hours > 0 || t.Days > 0 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}",
    };

    /// <summary>概要欄に入れる文（1行に「時刻 見出し」）。時刻が読めない行は入れない</summary>
    public static string Render(IEnumerable<TimestampEntry> entries, TimestampStyle style) =>
        string.Join("\n", entries
            .Select(e => (Time: Parse(e.Time), Label: e.Label.Trim()))
            .Where(e => e.Time is not null)
            .Select(e => (Format(e.Time!.Value, style) + " " + e.Label).TrimEnd()));

    /// <summary>入力の確認（読めない時刻、YouTube のチャプターの条件）。問題が無ければ空</summary>
    public static List<string> Check(IReadOnlyList<TimestampEntry> entries)
    {
        var problems = new List<string>();
        foreach (var e in entries.Where(e => Parse(e.Time) is null))
            problems.Add($"「{e.Time}」は時刻として読めません（例: 0:01:30）");
        var times = entries.Select(e => Parse(e.Time)).OfType<TimeSpan>().ToList();
        if (times.Count < 3) problems.Add("YouTube のチャプターにはタイムスタンプが3つ以上必要です");
        if (times.Count > 0 && times[0] != TimeSpan.Zero) problems.Add("YouTube のチャプターは最初を 0:00:00 にする必要があります");
        for (var i = 1; i < times.Count; i++)
        {
            if (times[i] <= times[i - 1]) { problems.Add("時刻は上から順に大きくしてください"); break; }
            if (times[i] - times[i - 1] < TimeSpan.FromSeconds(10)) { problems.Add("YouTube のチャプターは10秒以上の間隔が必要です"); break; }
        }
        return problems;
    }
}
