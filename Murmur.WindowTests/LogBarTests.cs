using Murmur.Store;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestLogBar()
    {
        var logs = plugin.Logs;
        logs.IsOpen = true;
        for (var until = DateTime.Now.AddSeconds(3); (logs.Reading || DateTime.Now > until.AddSeconds(-2.5)) && DateTime.Now < until; )
            Frames(1);
        Frames(3);
        Ok("logs: no bar when there is nothing to wait for", logs.Bar == 0, logs.Bar);

        // One that takes its time.
        var reader = typeof(LogWindow).GetField("reader", Any)!.GetValue(logs)!;
        var kind = typeof(LogReader).GetNestedType("Search", Any)!;
        var slow = Activator.CreateInstance(kind)!;
        var work = new TaskCompletionSource<LogReader.Result?>();
        kind.GetField("Work")!.SetValue(slow, work.Task);
        typeof(LogReader).GetField("now", Any)!.SetValue(reader, slow);
        typeof(LogWindow).GetField("began", Any)!.SetValue(logs, DateTime.UtcNow);
        typeof(LogWindow).GetField("filled", Any)!.SetValue(logs, 0f);
        kind.GetField("Done")!.SetValue(slow, 0.4f);
        Frames(2);
        Ok("logs: nor in the first moment", logs.Bar == 0, logs.Bar);
        Thread.Sleep(300);
        Frames(120);
        var some = logs.Bar;
        Shot("99c-log-bar");
        kind.GetField("Done")!.SetValue(slow, 0.8f);
        Frames(120);
        Ok(
            "logs: a bar while it reads, as far as it is",
            Math.Abs(some - 0.4f) < 0.02f && Math.Abs(logs.Bar - 0.8f) < 0.02f,
            $"{some} {logs.Bar}"
        );
        work.SetResult(new LogReader.Result([], [], [], false));
        Frames(3);
        Ok("logs: gone when it's done", logs.Bar == 0 && !logs.Reading, logs.Bar);
        logs.IsOpen = false;
        Frames(2);
    }
}
