using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Options;

namespace GroveGames.RemoteDev.Relay;

/// <summary>Runs Unity CLI commands for the quick buttons (Play, Stop, Recompile...) without going through Claude.</summary>
public sealed class UnityControl(IOptions<RelayOptions> options, Broadcaster hub, ILogger<UnityControl> logger)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public IReadOnlyCollection<string> Actions => options.Value.UnityActions.Keys;

    public async Task RunAsync(string action, CancellationToken cancellationToken)
    {
        var o = options.Value;
        if (!o.UnityActions.TryGetValue(action, out var args))
        {
            hub.Publish(Events.Unity(action, ok: false, $"Unknown action '{action}'."));
            return;
        }

        // One editor command at a time; a second tap waits instead of racing the first.
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var psi = new ProcessStartInfo(o.UnityCliPath)
            {
                WorkingDirectory = o.UnityProjectPath,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var arg in args)
            {
                psi.ArgumentList.Add(arg);
            }
            psi.ArgumentList.Add("--project-path");
            psi.ArgumentList.Add(o.UnityProjectPath);
            psi.ArgumentList.Add("--no-banner");
            psi.Environment["UNITY_NO_AGENT_HINTS"] = "1";

            using var process = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start '{o.UnityCliPath}'.");
            var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderr = process.StandardError.ReadToEndAsync(cancellationToken);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(o.UnityCommandTimeoutSeconds));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                hub.Publish(Events.Unity(action, ok: false, "Timed out."));
                return;
            }

            var output = (await stdout).Trim();
            var error = (await stderr).Trim();
            var ok = process.ExitCode == 0;
            hub.Publish(Events.Unity(action, ok, ok ? output : $"exit {process.ExitCode}\n{output}\n{error}".Trim()));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Unity action {Action} failed", action);
            hub.Publish(Events.Unity(action, ok: false, ex.Message));
        }
        finally
        {
            _gate.Release();
        }
    }
}
