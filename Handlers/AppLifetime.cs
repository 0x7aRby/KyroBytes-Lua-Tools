using System.Threading;

namespace KyroBytesLuaTools.Handlers;

public static class AppLifetime
{
    private static readonly CancellationTokenSource shutdown = new();
    public static CancellationToken ShutdownToken => shutdown.Token;
    public static void Cancel() => shutdown.Cancel();
}
