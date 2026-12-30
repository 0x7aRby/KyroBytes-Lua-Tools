using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using KyroBytes.Auth;

namespace KyroBytesLuaTools.Handlers;

/// <summary>
/// Tracks the active KeyAuth session and periodically verifies it against the server.
/// Distinguishes explicit server revocations from transient network drops.
/// </summary>
public static class AuthSession
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(2);
    private const int MaxConsecutiveNetworkFailures = 3;

    private static readonly object Sync = new();
    private static CancellationTokenSource? _heartbeatCts;

    public static KeyAuthApp? Current { get; private set; }
    public static event Action<string>? SessionInvalidated;

    public static void Activate(KeyAuthApp client)
    {
        StopHeartbeat();
        Current = client;
    }

    public static void StartHeartbeat()
    {
        lock (Sync)
        {
            if (Current == null || _heartbeatCts != null) return;
            _heartbeatCts = new CancellationTokenSource();
            var token = _heartbeatCts.Token;
            var client = Current;
            _ = Task.Run(() => RunLoopAsync(client, token), token);
        }
    }

    public static void StopHeartbeat()
    {
        CancellationTokenSource? cts;
        lock (Sync)
        {
            cts = _heartbeatCts;
            _heartbeatCts = null;
        }

        if (cts != null)
        {
            try { cts.Cancel(); }
            finally { cts.Dispose(); }
        }
    }

    public static void Clear()
    {
        StopHeartbeat();
        Current = null;
    }

    private static async Task RunLoopAsync(KeyAuthApp client, CancellationToken token)
    {
        int consecutiveNetworkFailures = 0;

        try
        {
            using var timer = new PeriodicTimer(CheckInterval);
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                var result = await client.CheckSessionAsync(token).ConfigureAwait(false);
                if (token.IsCancellationRequested) return;

                if (result.Success)
                {
                    consecutiveNetworkFailures = 0;
                    continue;
                }

                if (result.IsNetworkError)
                {
                    consecutiveNetworkFailures++;
                    if (consecutiveNetworkFailures < MaxConsecutiveNetworkFailures)
                        continue;

                    NotifyInvalidated("Lost connection to the authentication server. Please sign in again.");
                    return;
                }

                string reason = string.IsNullOrWhiteSpace(result.Message)
                    ? "Your session is no longer valid. Please sign in again."
                    : result.Message;
                NotifyInvalidated(reason);
                return;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Normal shutdown or sign-out.
        }
    }

    private static void NotifyInvalidated(string reason)
    {
        Clear();
        Application.Current?.Dispatcher.BeginInvoke(() => SessionInvalidated?.Invoke(reason));
    }
}
