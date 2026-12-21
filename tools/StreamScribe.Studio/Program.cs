using Avalonia;

namespace StreamScribe.Studio;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Known Avalonia/FreeDesktop shutdown race on Linux/Wayland
        // (AvaloniaUI/Avalonia#19523): Tmds.DBus teardown can surface a
        // TaskCanceledException after the main window has already closed.
        // The csproj pins Tmds.DBus.Protocol 0.92.0 (non-blocking Post since
        // 0.23.0, plus the GHSA-xrw6-gwf8-vvr9 security fixes), which fixes
        // it upstream; these handlers are a narrow safety net
        // so a teardown cancellation can never dump an unhandled exception
        // over an otherwise clean exit.
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        try
        {
            AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .WithInterFont()
                .LogToTrace()
                .StartWithClassicDesktopLifetime(args);
        }
        catch (OperationCanceledException ex) when (IsDbusTeardown(ex))
        {
            // The application was already shutting down; exit quietly.
        }
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        if (IsDbusTeardown(e.Exception))
        {
            e.SetObserved();
        }
    }

    private static bool IsDbusTeardown(Exception exception)
    {
        var pending = new Stack<Exception>();
        pending.Push(exception);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                {
                    pending.Push(inner);
                }
            }

            if (current is OperationCanceledException
                && current.ToString().Contains("Tmds.DBus", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
