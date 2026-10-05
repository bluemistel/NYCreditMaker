using System.Text.RegularExpressions;

namespace MaterialManager.Core;

/// <summary>ニコニコの作品ID（sm/nc/im/td）の抽出とURL生成</summary>
public static partial class ContentIds
{
    // 英数字に挟まれた "im123" は誤検出なので除外する（例: "anim12345"）
    [GeneratedRegex(@"(?<![A-Za-z0-9])(sm|nc|im|td)(\d{4,9})(?!\d)")]
    private static partial Regex IdRegex();

    public static IEnumerable<string> Extract(string? text)
    {
        if (string.IsNullOrEmpty(text)) yield break;
        foreach (Match m in IdRegex().Matches(text))
            yield return m.Value;
    }

    public static bool IsContentId(string text) => IdRegex().IsMatch(text) && IdRegex().Match(text).Value == text;

    public static string? Url(string id) => id[..2] switch
    {
        "sm" => $"https://www.nicovideo.jp/watch/{id}",
        "nc" => $"https://commons.nicovideo.jp/works/{id}",
        "im" => $"https://seiga.nicovideo.jp/seiga/{id}",
        "td" => $"https://3d.nicovideo.jp/works/{id}",
        _ => null,
    };

    /// <summary>名前から ID 表記を取り除く（"nc295951_教室" → "教室"、"Foo(nc1234)" → "Foo"）</summary>
    public static string Strip(string text)
    {
        var s = Regex.Replace(text, @"[\(（]\s*(sm|nc|im|td)\d{4,9}\s*[\)）]", "");
        s = Regex.Replace(s, @"(?<![A-Za-z0-9])(sm|nc|im|td)\d{4,9}(?!\d)[_\s]?", "");
        return s;
    }
}
