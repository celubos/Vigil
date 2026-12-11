using System.Diagnostics;
using System.Windows.Threading;

namespace Vigil.Core;

internal static class Preview
{
    internal static Task TryLockAsync() => TryAsync("--try");

    internal static Task TryAlarmAsync() => TryAsync("--try-alarm");

    private static async Task TryAsync(string how)
    {
        StopAlarm();
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, how) { UseShellExecute = false });
            if (p is not null) await p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
        }
        catch (Exception ex) { Log.Write("Try: " + ex.GetType().Name); }
    }

    private static Siren? playing;
    private static CancellationTokenSource? stop;

    internal static void StopAlarm()
    {
        stop?.Cancel();
        playing?.Stop();
        playing = null;
    }

    internal static async Task PlayAsync(VigilConfig config, AlarmPart part)
    {
        StopAlarm();
        var mine = stop = new CancellationTokenSource();
        Siren? siren = null;
        try
        {
            var c = ConfigStore.Clone(config);
            c.AlarmSound = true;
            await Speech.PrepareAsync(c);
            if (mine.IsCancellationRequested) return;
            siren = playing = new Siren(c);
            siren.Start(part, delay: false);
            if (part == AlarmPart.Count)
            {
                siren.StartCount();
                if (siren.CountStarted) await Task.Delay(Whole(siren, AlarmPart.Count), mine.Token);
                else for (int n = 0; n < 4; n++) { siren.Beep(); await Task.Delay(1000, mine.Token); }
            }
            else await Task.Delay(part == AlarmPart.Voice ? Whole(siren, AlarmPart.Voice) : TimeSpan.FromSeconds(part == AlarmPart.All ? 9 : 4), mine.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Write("Preview: " + ex.GetType().Name); }
        finally
        {
            siren?.Stop();
            if (ReferenceEquals(playing, siren)) playing = null;
            if (ReferenceEquals(stop, mine)) stop = null;
        }
    }

    private static TimeSpan Whole(Siren siren, AlarmPart part)
    {
        for (var frame = Stopwatch.StartNew(); siren.Length(part) is null && frame.ElapsedMilliseconds < 600;)
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
        var length = siren.Length(part) ?? TimeSpan.FromSeconds(4);
        return length > TimeSpan.FromSeconds(30) ? TimeSpan.FromSeconds(30) : length + TimeSpan.FromMilliseconds(250);
    }
}
