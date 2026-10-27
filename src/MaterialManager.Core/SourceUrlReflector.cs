namespace MaterialManager.Core;

/// <summary>素材の上書きで入れた URL を、配布元ルール（ダウンロード元のドメイン・クレジットに出す URL）に反映する</summary>
public static class SourceUrlReflector
{
    /// <summary>
    /// 多くの作者が同じドメインを使うサイト。ドメインを1人の作者に結び付けると、ほかの作者の素材まで
    /// その作者になってしまうので、ドメインは追加しない（xxx.booth.pm・xxx.fanbox.cc のような作者ごとのサブドメインは追加する）
    /// </summary>
    public static readonly IReadOnlySet<string> SharedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "booth.pm", "fanbox.cc", "pixiv.net", "nicovideo.jp", "commons.nicovideo.jp", "seiga.nicovideo.jp", "3d.nicovideo.jp",
        "youtube.com", "youtu.be", "x.com", "twitter.com", "github.com", "google.com", "drive.google.com", "dropbox.com",
        "bowlroll.net", "skima.jp", "dlsite.com", "note.com",
        // AC 系（作品ごとに作者が違う。既定の「イラストAC」のようにサイト名で載せるならルールの名前をサイト名にする）
        "ac-illust.com", "photo-ac.com", "silhouette-ac.com", "freebie-ac.jp", "new-year.bz", "video-ac.com",
        "design-ac.net", "ac-data.info", "meisai-ac.com",
        // 楽曲・素材の投稿サイト
        "opentracks.com", "dova-s.jp", "pixabay.com",
    };

    public sealed record Result(SourceRule Rule, bool CreatedRule, string? AddedDomain, bool SetUrl, bool SkippedSharedHost);

    /// <summary>
    /// author の配布元ルール（名前か別名が一致するもの。無ければ作る）に、url のドメインと、まだ無ければクレジットに出す URL を入れる。
    /// url が http(s) の URL でなければ null
    /// </summary>
    public static Result? Reflect(CreditConfig config, string author, string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return null;
        // www. は付けずに登録する（ドメインの照合はサブドメインも含めて一致とみなす）
        var host = u.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.Host[4..] : u.Host;

        var rule = config.Sources.FirstOrDefault(s => s.Name == author || s.Aliases.Contains(author));
        var created = rule is null;
        if (rule is null) config.Sources.Add(rule = new SourceRule { Name = author });

        var shared = SharedHosts.Contains(host);
        // ルール自体がそのサイト（既定の「イラストAC」と ac-illust.com など）
        var ownsHost = rule.Domains.Any(d => host.Equals(d, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + d, StringComparison.OrdinalIgnoreCase));
        string? added = null;
        if (!shared && !ownsHost)
        {
            rule.Domains.Add(host);
            added = host;
        }
        var setUrl = string.IsNullOrWhiteSpace(rule.Url);
        // 共有サイトの作者なら作者のページ（URL そのもの）、それ以外はサイトのトップ
        if (setUrl) rule.Url = shared && !ownsHost ? url.Trim() : CreditBuilder.SiteUrl(url);
        return new Result(rule, created, added, setUrl, shared);
    }
}
