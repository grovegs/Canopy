using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Agents.Acp;

public sealed class AcpAgent : IAgent
{
    private static readonly TimeSpan s_usageTimeout = TimeSpan.FromSeconds(15);

    private readonly AcpAgentInfo _info;
    private readonly string? _configuredCommand;
    private readonly TimeProvider _timeProvider;
    private readonly ConcurrentDictionary<string, AcpOffer> _offers;
    private readonly AgentUsage _usage;
    private string? _command;
    private string? _path;

    public string Id => _info.Id;
    public string Name => _info.Name;
    public string Icon => _info.Icon;
    public string InstallCommand => _info.InstallCommand;
    public ImmutableArray<AgentSignInMethod> SignInMethods => [_info.SignInMethod];
    public bool LocksChats => _info.LockError.Length > 0;
    public AgentUsage Usage => _usage;

    public AcpAgent(AcpAgentInfo info, string? command, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _info = info;
        _configuredCommand = command;
        _timeProvider = timeProvider;
        _offers = new ConcurrentDictionary<string, AcpOffer>();
        _usage = new AgentUsage();
    }

    public async Task<bool> IsInstalledAsync(CancellationToken cancellationToken)
    {
        _path = await LoginShell.GetPathAsync(cancellationToken).ConfigureAwait(false);
        _command = _configuredCommand ?? LoginShell.Find(_info.Command, LoginShell.AddUserFolder(_path));
        return _command is not null;
    }

    public Task<AgentInstallResult> InstallAsync(CancellationToken cancellationToken)
    {
        return AgentInstaller.RunAsync(InstallCommand, cancellationToken);
    }

    public async Task<AgentStatus> GetStatusAsync(string directory, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        if (!await IsInstalledAsync(cancellationToken).ConfigureAwait(false))
        {
            return AgentStatus.NotInstalled;
        }

        return await LoadOfferAsync(directory, string.Empty, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> SignInAsync(string methodId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(methodId);

        await using var connection = new AcpConnection(CreateStartInfo(null, []));
        var greeting = await connection.RequestAsync("initialize", AcpRequest.WriteInitialize, cancellationToken).ConfigureAwait(false);

        if (greeting.IsError)
        {
            return false;
        }

        var answer = await connection.RequestAsync("authenticate", writer => writer.WriteString("methodId"u8, methodId), cancellationToken).ConfigureAwait(false);
        return !answer.IsError;
    }

    public async Task<AgentFeatures> GetFeaturesAsync(string directory, ImmutableArray<AgentSetting> chosen, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        var model = chosen.FirstOrDefault(static setting => setting.Id == AcpOptions.ModelId).Value;

        if (!_offers.TryGetValue(GetKey(directory, model), out var offer))
        {
            await LoadOfferAsync(directory, model, cancellationToken).ConfigureAwait(false);

            if (!_offers.TryGetValue(GetKey(directory, model), out offer))
            {
                return default;
            }
        }

        return new AgentFeatures(AcpOptions.Apply(AcpOptions.AddStartMode(offer.Options, _info), chosen), offer.Commands);
    }

    public Task<IAgentSession> StartAsync(AgentSessionOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult<IAgentSession>(new AcpSession(new AcpConnection(CreateStartInfo(options.WorkingDirectory, options.Settings)), _info, options, _usage));
    }

    public string GetChatVersion(string sessionId)
    {
        return GetChatPath(sessionId) is { } path ? FileVersions.Read(path, path + "-wal") : string.Empty;
    }

    public async Task<string?> FindHolderAsync(string sessionId, CancellationToken cancellationToken)
    {
        return (await FindProgramAsync(sessionId, cancellationToken).ConfigureAwait(false))?.Name;
    }

    public async Task<bool> CloseHolderAsync(string sessionId, string holder, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(holder);

        var found = await FindProgramAsync(sessionId, cancellationToken).ConfigureAwait(false);
        return found is null || (found.Name == holder && await found.CloseAsync(_timeProvider, cancellationToken).ConfigureAwait(false));
    }

    private Task<HoldingProgram?> FindProgramAsync(string sessionId, CancellationToken cancellationToken)
    {
        return GetChatPath(sessionId) is { } path ? HoldingProgram.FindByFileAsync(path, Environment.ProcessId, _info.Name, cancellationToken) : Task.FromResult<HoldingProgram?>(null);
    }

    private string? GetChatPath(string sessionId)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        return _info.ChatDirectory.Length > 0 && Path.GetFileName(sessionId) == sessionId ? Path.Combine(_info.ChatDirectory, sessionId + _info.ChatExtension) : null;
    }

    private static string GetKey(string directory, string model)
    {
        return directory + "\n" + model;
    }

    private async Task<AgentStatus> LoadOfferAsync(string directory, string model, CancellationToken cancellationToken)
    {
        ImmutableArray<AgentSetting> settings = model.Length > 0 ? [new AgentSetting(AcpOptions.ModelId, model)] : [];

        AcpSession session;

        try
        {
            session = new AcpSession(new AcpConnection(CreateStartInfo(directory, [])), _info, new AgentSessionOptions(directory, string.Empty, null, settings), _usage);
        }
        catch (Win32Exception)
        {
            return AgentStatus.NotInstalled;
        }

        var isLeftOpen = false;

        try
        {
            var offer = await session.GetOfferAsync(_timeProvider, cancellationToken).ConfigureAwait(false);

            if (offer is null)
            {
                return session.NeedsSignIn ? AgentStatus.SignedOut : AgentStatus.NotInstalled;
            }

            _offers[GetKey(directory, model)] = offer;
            isLeftOpen = session.TellsUsage;
            return AgentStatus.Ready;
        }
        finally
        {
            if (isLeftOpen)
            {
                _ = LoadUsageAsync(session, cancellationToken);
            }
            else
            {
                await session.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private async Task LoadUsageAsync(AcpSession session, CancellationToken cancellationToken)
    {
        await using (session)
        {
            using var timeout = new CancellationTokenSource(s_usageTimeout, _timeProvider);
            using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

            try
            {
                await session.LoadUsageAsync(source.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or IOException)
            {
            }
        }
    }

    private ProcessStartInfo CreateStartInfo(string? directory, ImmutableArray<AgentSetting> settings)
    {
        if (_command is null)
        {
            throw new InvalidOperationException("The agent is not installed.");
        }

        var startInfo = new ProcessStartInfo(_command, [.. AcpOptions.GetStartArguments(_info, settings)]);
        startInfo.Environment["PATH"] = _path;

        if (directory is not null)
        {
            startInfo.WorkingDirectory = directory;
        }

        return startInfo;
    }
}
