using System.Diagnostics;
using Microsoft.Win32;

namespace MaterialManager.Core;

/// <summary>
/// YMM4 のフォルダを探す。設定に書かなくても動くよう、次の順に探す:
/// 設定値 → ymmp が参照しているファイル（YMM4 同梱素材・user\project のキャプチャなど）の祖先 → .ymmp の関連付け → 起動中の YMM4
/// </summary>
public static class Ymm4Locator
{
    const string ExeName = "YukkuriMovieMaker.exe";

    public static bool IsYmm4Directory(string? dir) =>
        !string.IsNullOrWhiteSpace(dir) && File.Exists(Path.Combine(dir, ExeName));

    /// <param name="useSystem">false なら関連付け・起動中のプロセスは見ない（テスト用）</param>
    public static string? Find(string? configured, ScanResult? scan, bool useSystem = true)
    {
        if (IsYmm4Directory(configured)) return Path.GetFullPath(configured!);
        if (scan is not null && FromReferencedFiles(scan) is { } fromProject) return fromProject;
        if (!useSystem) return null;
        return FromFileAssociation() ?? FromRunningProcess();
    }

    static string? FromReferencedFiles(ScanResult scan)
    {
        var checkedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in scan.Materials.Where(m => m.Kind is MaterialKind.File or MaterialKind.CustomVoice))
        {
            var dir = Path.GetDirectoryName(m.Key);
            while (!string.IsNullOrEmpty(dir) && checkedDirs.Add(dir))
            {
                if (IsYmm4Directory(dir)) return dir;
                dir = Path.GetDirectoryName(dir);
            }
        }
        return null;
    }

    /// <summary>.ymmp を開くアプリ（YMM4 をインストール・関連付けしていれば登録されている）</summary>
    static string? FromFileAssociation()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var ext = Registry.ClassesRoot.OpenSubKey(".ymmp");
            if (ext?.GetValue(null) is not string progId) return null;
            using var cmd = Registry.ClassesRoot.OpenSubKey(progId + @"\shell\open\command");
            if (cmd?.GetValue(null) is not string command) return null;
            var exe = command.StartsWith('"') ? command[1..command.IndexOf('"', 1)] : command.Split(' ')[0];
            var dir = Path.GetDirectoryName(exe);
            return IsYmm4Directory(dir) ? dir : null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException or ArgumentException)
        {
            return null;
        }
    }

    static string? FromRunningProcess()
    {
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExeName)))
        {
            try
            {
                var dir = Path.GetDirectoryName(p.MainModule?.FileName);
                if (IsYmm4Directory(dir)) return dir;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            finally { p.Dispose(); }
        }
        return null;
    }
}

/// <summary>
/// 立ち絵のまとめ方を ymmp から推定する。
/// キャラクターが2人以上なら、各キャラクターの立ち絵の共通の親フォルダを「立ち絵フォルダ」とみなし、
/// その1階層目のフォルダを立ち絵1件にまとめる（おまけ画像なども同じ立ち絵としてまとまる）。
/// 1人だけ・共通の親が浅すぎる（ドキュメントなど）ときは、各キャラクターの立ち絵フォルダ自体を1件とする。
/// </summary>
public static class TachieInference
{
    public static (List<string> Roots, List<string> Units) Infer(ScanResult scan)
    {
        var dirs = scan.Cast
            .Select(c => c.TachiePath)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => Path.HasExtension(p) && !Directory.Exists(p) ? Path.GetDirectoryName(p)! : p!)
            .Select(p => Path.GetFullPath(p).TrimEnd('\\', '/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (dirs.Count >= 2 && CommonAncestor(dirs) is { } common && IsSpecificEnough(common) && dirs.All(d => !d.Equals(common, StringComparison.OrdinalIgnoreCase)))
            return ([common], []);
        return ([], dirs);
    }

    static string? CommonAncestor(List<string> dirs)
    {
        var parts = dirs.Select(d => d.Split('\\', '/')).ToList();
        var n = 0;
        while (parts.All(p => p.Length > n && p[n].Equals(parts[0][n], StringComparison.OrdinalIgnoreCase))) n++;
        return n == 0 ? null : string.Join('\\', parts[0].Take(n)) + (n == 1 ? "\\" : "");
    }

    /// <summary>ドライブ直下・ユーザーフォルダ・ドキュメントなど、何でも入っている場所は立ち絵フォルダとみなさない</summary>
    static bool IsSpecificEnough(string dir)
    {
        if (dir.Split('\\', '/', StringSplitOptions.RemoveEmptyEntries).Length < 3) return false;
        var broad = new[]
        {
            Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.Desktop,
            Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos,
        }.Select(Environment.GetFolderPath).Where(p => p.Length > 0).Select(p => p.TrimEnd('\\'));
        return !broad.Contains(dir.TrimEnd('\\'), StringComparer.OrdinalIgnoreCase);
    }
}
