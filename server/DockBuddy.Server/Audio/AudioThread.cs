using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;

namespace DockBuddy.Server.Audio;

/// <summary>Runs every Core Audio call on one dedicated MTA thread, whichever thread asked for it.</summary>
internal static class AudioThread
{
    private static readonly BlockingCollection<Action> Queue = new();

    static AudioThread()
    {
        var thread = new Thread(() => { foreach (var job in Queue.GetConsumingEnumerable()) job(); })
        { IsBackground = true, Name = "CoreAudio" };
        if (OperatingSystem.IsWindows()) thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    public static T Run<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>();
        Queue.Add(() =>
        {
            try { done.SetResult(work()); }
            catch (Exception ex) { Log(ex); done.SetException(ex); }
        });
        try { return done.Task.Result; }
        catch (AggregateException ex) { ExceptionDispatchInfo.Capture(ex.InnerException!).Throw(); throw; }
    }

    public static void Run(Action work) => Run(() => { work(); return true; });

    private static void Log(Exception ex)
    {
        Console.Error.WriteLine(ex);
        try { File.WriteAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "mezclador-error.txt"), ex.ToString()); }
        catch { /* the log is optional */ }
    }
}
