using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MaterialManager.App.ViewModels;

/// <summary>
/// 詳細パネルの音声素材の試聴（再生・一時停止・停止・シーク・音量）。
/// 再生は Windows の MediaPlayer なので、対応形式は PC のコーデックによる（ogg などは再生できないことがある）
/// </summary>
public sealed class AudioPlayer : ObservableObject
{
    /// <summary>試聴できる拡張子（素材の判定で「音声」にする拡張子と同じ）</summary>
    public static readonly IReadOnlySet<string> AudioExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp3", ".wav", ".ogg", ".m4a", ".flac", ".aac", ".wma" };

    readonly MediaPlayer player = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    string? path;
    bool isPlaying, isMuted;
    double position, duration, volume = 0.5;
    string? error;

    public AudioPlayer()
    {
        player.Volume = volume;
        player.MediaOpened += (_, _) =>
        {
            Duration = player.NaturalDuration.HasTimeSpan ? player.NaturalDuration.TimeSpan.TotalSeconds : 0;
        };
        player.MediaEnded += (_, _) => Stop();
        player.MediaFailed += (_, e) =>
        {
            Stop();
            Error = "再生できませんでした（この形式に対応していない可能性があります）: " + e.ErrorException.Message;
        };
        timer.Tick += (_, _) => UpdatePosition(player.Position.TotalSeconds);

        PlayPauseCommand = new RelayCommand(PlayPause, () => IsAvailable);
        StopCommand = new RelayCommand(Stop, () => IsAvailable);
        ToggleMuteCommand = new RelayCommand(() => IsMuted = !IsMuted);
    }

    public ICommand PlayPauseCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand ToggleMuteCommand { get; }

    /// <summary>試聴できる音声ファイルか（拡張子とファイルの有無）</summary>
    public static bool CanPlay(string? path) =>
        path is not null && AudioExtensions.Contains(Path.GetExtension(path)) && File.Exists(path);

    /// <summary>選んだ素材の音声を読み込む（試聴できなければ null を渡して閉じる）。再生中のものは止める</summary>
    public void Load(string? newPath)
    {
        if (string.Equals(newPath, path, StringComparison.OrdinalIgnoreCase)) return;
        Stop();
        player.Close();
        path = CanPlay(newPath) ? newPath : null;
        Duration = 0;
        Error = null;
        if (path is not null) player.Open(new Uri(path));
        OnPropertyChanged(nameof(IsAvailable));
        OnPropertyChanged(nameof(FileName));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>試聴できる音声を読み込んでいる</summary>
    public bool IsAvailable => path is not null;
    public string FileName => path is null ? "" : Path.GetFileName(path);

    public bool IsPlaying { get => isPlaying; private set => Set(ref isPlaying, value); }

    void PlayPause()
    {
        if (path is null) return;
        if (IsPlaying)
        {
            player.Pause();
            timer.Stop();
            IsPlaying = false;
        }
        else
        {
            Error = null;
            player.Play();
            timer.Start();
            IsPlaying = true;
        }
    }

    /// <summary>停止して先頭に戻す</summary>
    public void Stop()
    {
        player.Stop();
        timer.Stop();
        IsPlaying = false;
        UpdatePosition(0);
    }

    /// <summary>再生位置（秒）。スライダーで動かすとその位置へ移る</summary>
    public double Position
    {
        get => position;
        set
        {
            if (!Set(ref position, Math.Clamp(value, 0, Math.Max(0, Duration)))) return;
            player.Position = TimeSpan.FromSeconds(position);
            OnPropertyChanged(nameof(TimeText));
        }
    }

    /// <summary>再生中の位置の更新（スライダーからの操作と区別して、シークしない）</summary>
    void UpdatePosition(double seconds)
    {
        position = seconds;
        OnPropertyChanged(nameof(Position));
        OnPropertyChanged(nameof(TimeText));
    }

    public double Duration
    {
        get => duration;
        private set { if (Set(ref duration, value)) OnPropertyChanged(nameof(TimeText)); }
    }

    public string TimeText => $"{Format(Position)} / {(Duration > 0 ? Format(Duration) : "--:--")}";

    /// <summary>音量（0〜100）</summary>
    public double Volume
    {
        get => volume * 100;
        set
        {
            if (!Set(ref volume, Math.Clamp(value, 0, 100) / 100)) return;
            if (volume > 0) IsMuted = false;
            player.Volume = volume;
        }
    }

    public bool IsMuted
    {
        get => isMuted;
        set { if (Set(ref isMuted, value)) player.IsMuted = value; }
    }

    public string? Error { get => error; private set { if (Set(ref error, value)) OnPropertyChanged(nameof(HasError)); } }
    public bool HasError => Error is not null;

    /// <summary>「1:05」「12:30」「1:02:03」</summary>
    public static string Format(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{(int)t.TotalMinutes}:{t.Seconds:00}";
    }

    /// <summary>アプリを閉じるとき</summary>
    public void Close()
    {
        Stop();
        player.Close();
    }
}
