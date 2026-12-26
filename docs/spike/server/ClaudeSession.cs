using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace GroveGames.RemoteDev.Relay;

/// <summary>
/// One long-lived headless Claude Code process in the Unity project folder.
/// Input:  one JSON user message per line on stdin  (--input-format stream-json)
/// Output: one JSON event per line on stdout         (--output-format stream-json)
/// If the process exits or is interrupted, the next message restarts it with --resume so context is kept.
/// </summary>
public sealed class ClaudeSession(
    IOptions<RelayOptions> options,
    Broadcaster hub,
    ILogger<ClaudeSession> logger) : IAsyncDisposable
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private Process? _process;
    private string? _sessionId;

    public bool IsRunning => _process is { HasExited: false };

    public async Task SendAsync(string text, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var process = EnsureStarted();
            hub.Publish(Events.User(text));
            await process.StandardInput.WriteLineAsync(Events.ClaudeUserMessage(text).AsMemory(), cancellationToken);
            await process.StandardInput.FlushAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Stops the current turn. The session resumes on the next message.</summary>
    public async Task InterruptAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_process is { HasExited: false } process)
            {
                process.Kill(entireProcessTree: true);
                hub.Publish(Events.Log("Interrupted."));
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private Process EnsureStarted()
    {
        if (_process is { HasExited: false } running)
        {
            return running;
        }

        _process?.Dispose();

        var o = options.Value;
        var psi = new ProcessStartInfo(o.ClaudePath)
        {
            WorkingDirectory = o.UnityProjectPath,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardInputEncoding = Utf8NoBom,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        foreach (var arg in (string[])["-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose"])
        {
            psi.ArgumentList.Add(arg);
        }

        if (_sessionId is not null)
        {
            psi.ArgumentList.Add("--resume");
            psi.ArgumentList.Add(_sessionId);
        }

        foreach (var arg in o.ClaudeExtraArgs)
        {
            psi.ArgumentList.Add(arg);
        }

        var process = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start '{o.ClaudePath}'.");
        _process = process;

        logger.LogInformation("Claude started (pid {Pid}, resume {SessionId})", process.Id, _sessionId ?? "-");
        hub.Publish(Events.Status(running: true, _sessionId));

        _ = Task.Run(() => PumpStdoutAsync(process));
        _ = Task.Run(() => PumpStderrAsync(process));
        return process;
    }

    private async Task PumpStdoutAsync(Process process)
    {
        try
        {
            while (await process.StandardOutput.ReadLineAsync() is { } line)
            {
                if (line.Length == 0)
                {
                    continue;
                }

                CaptureSessionId(line);
                hub.Publish(Events.Claude(line));
            }

            await process.WaitForExitAsync();
            logger.LogInformation("Claude exited with code {Code}", process.ExitCode);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Claude output pump failed");
        }
        finally
        {
            hub.Publish(Events.Status(running: false, _sessionId));
        }
    }

    private async Task PumpStderrAsync(Process process)
    {
        try
        {
            while (await process.StandardError.ReadLineAsync() is { } line)
            {
                if (line.Length > 0)
                {
                    hub.Publish(Events.Log(line));
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Claude stderr pump ended");
        }
    }

    private void CaptureSessionId(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            if (doc.RootElement.TryGetProperty("session_id", out var id) && id.ValueKind == JsonValueKind.String)
            {
                _sessionId = id.GetString();
            }
        }
        catch (JsonException)
        {
            // Not JSON; forwarded as a log line.
        }
    }

    public ValueTask DisposeAsync()
    {
        if (_process is { HasExited: false } process)
        {
            process.Kill(entireProcessTree: true);
        }
        _process?.Dispose();
        _gate.Dispose();
        return ValueTask.CompletedTask;
    }
}
