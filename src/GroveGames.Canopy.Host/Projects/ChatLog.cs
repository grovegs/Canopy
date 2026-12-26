using System.Collections.Immutable;
using System.Text.Json;

namespace GroveGames.Canopy.Host.Projects;

// The conversation of a project as the user saw it, one JSON object per line. The agent's own memory stays with its CLI.
public sealed class ChatLog
{
    private const int MaxEntries = 400;
    private const int MaxTitle = 100;
    private const string SavedFolder = "chats";
    private const string Extension = ".jsonl";

    private readonly string _path;
    private readonly string _savedDirectory;
    private string? _sessionId;
    private string? _agentId;
    private string _firstLine;
    private string _name;

    public string? SessionId => _sessionId;
    public string? AgentId => _agentId;
    public string Title => _name.Length > 0 ? _name : _firstLine;
    public bool HasSaved => Directory.Exists(_savedDirectory) && Directory.EnumerateFiles(_savedDirectory, "*" + Extension).Any();

    public ChatLog(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        _path = path;
        _savedDirectory = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, SavedFolder);
        _firstLine = string.Empty;
        _name = string.Empty;
    }

    public ImmutableArray<ChatEntry> Load()
    {
        Reset();

        if (!File.Exists(_path))
        {
            return [];
        }

        var entries = new List<ChatEntry>();

        foreach (var line in File.ReadLines(_path))
        {
            if (!TryRead(line, out var entry))
            {
                continue;
            }

            Remember(entry);

            if (entry.Kind is ChatEntryKind.User or ChatEntryKind.Agent)
            {
                entries.Add(entry);
            }
        }

        if (entries.Count <= MaxEntries)
        {
            return [.. entries];
        }

        entries.RemoveRange(0, entries.Count - MaxEntries);
        Rewrite(entries);
        return [.. entries];
    }

    public void SetSession(string? sessionId)
    {
        if (_sessionId == sessionId)
        {
            return;
        }

        Append(new ChatEntry(ChatEntryKind.Session, sessionId ?? string.Empty));
    }

    public void SetAgent(string agentId)
    {
        ArgumentException.ThrowIfNullOrEmpty(agentId);

        if (_agentId != agentId)
        {
            Append(new ChatEntry(ChatEntryKind.Owner, agentId));
        }
    }

    public void Append(ChatEntry entry)
    {
        Remember(entry);
        using var stream = PrivateFiles.Open(_path, FileMode.Append);
        Write(stream, entry);
    }

    // Starts an empty conversation. The current one moves to the saved ones, unless nothing was said in it.
    public void StartNew()
    {
        Reset();

        if (!File.Exists(_path))
        {
            return;
        }

        if (ReadTitle(_path) is null)
        {
            File.Delete(_path);
            return;
        }

        PrivateFiles.CreateDirectory(_savedDirectory);
        File.Move(_path, Path.Combine(_savedDirectory, Guid.NewGuid().ToString("N") + Extension));
    }

    // Makes a saved conversation the current one. Load reads it. The id can come from another device.
    public void Open(string id)
    {
        if (!Guid.TryParseExact(id, "N", out _))
        {
            return;
        }

        var path = Path.Combine(_savedDirectory, id + Extension);

        if (!File.Exists(path))
        {
            return;
        }

        StartNew();
        File.Move(path, _path);
    }

    public ImmutableArray<SavedChat> ListSaved()
    {
        if (!Directory.Exists(_savedDirectory))
        {
            return [];
        }

        var chats = new List<SavedChat>();

        foreach (var path in Directory.EnumerateFiles(_savedDirectory, "*" + Extension))
        {
            chats.Add(new SavedChat(Path.GetFileNameWithoutExtension(path), ReadTitle(path) ?? string.Empty, File.GetLastWriteTime(path)));
        }

        chats.Sort(static (left, right) => right.ChangedAt.CompareTo(left.ChangedAt));
        return [.. chats];
    }

    private void Rewrite(List<ChatEntry> entries)
    {
        var temporary = _path + ".new";

        using (var stream = PrivateFiles.Open(temporary, FileMode.Create))
        {
            Write(stream, new ChatEntry(ChatEntryKind.Session, _sessionId ?? string.Empty));
            Write(stream, new ChatEntry(ChatEntryKind.Title, Title));

            if (_agentId is not null)
            {
                Write(stream, new ChatEntry(ChatEntryKind.Owner, _agentId));
            }

            foreach (var entry in entries)
            {
                Write(stream, entry);
            }
        }

        File.Move(temporary, _path, overwrite: true);
    }

    private void Reset()
    {
        _sessionId = null;
        _agentId = null;
        _firstLine = string.Empty;
        _name = string.Empty;
    }

    private void Remember(ChatEntry entry)
    {
        switch (entry.Kind)
        {
            case ChatEntryKind.Session:
                _sessionId = entry.Text.Length > 0 ? entry.Text : null;
                break;
            case ChatEntryKind.Owner:
                _agentId = entry.Text;
                break;
            case ChatEntryKind.Title:
                _name = GetFirstLine(entry.Text);
                break;
            case ChatEntryKind.User when _firstLine.Length == 0:
                _firstLine = GetFirstLine(entry.Text);
                break;
        }
    }

    // The name the user gave, else the first line they wrote, or null when they wrote nothing.
    private static string? ReadTitle(string path)
    {
        string? firstLine = null;
        var name = string.Empty;

        foreach (var line in File.ReadLines(path))
        {
            if (!TryRead(line, out var entry))
            {
                continue;
            }

            if (entry.Kind == ChatEntryKind.Title)
            {
                name = GetFirstLine(entry.Text);
            }
            else if (entry.Kind == ChatEntryKind.User)
            {
                firstLine ??= GetFirstLine(entry.Text);
            }
        }

        return firstLine is not null && name.Length > 0 ? name : firstLine;
    }

    private static string GetFirstLine(string text)
    {
        var line = text.AsSpan().Trim();
        var end = line.IndexOfAny('\r', '\n');
        line = end < 0 ? line : line[..end];
        return (line.Length > MaxTitle ? line[..MaxTitle] : line).ToString();
    }

    private static void Write(Stream stream, ChatEntry entry)
    {
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("kind"u8, GetName(entry.Kind));
            writer.WriteString("text"u8, entry.Text);
            writer.WriteEndObject();
        }

        stream.WriteByte((byte)'\n');
    }

    // A crash can leave half a line, which is skipped.
    private static bool TryRead(string line, out ChatEntry entry)
    {
        entry = default;

        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("kind"u8, out var kind)
                || !root.TryGetProperty("text"u8, out var text)
                || text.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            foreach (var candidate in (ReadOnlySpan<ChatEntryKind>)[ChatEntryKind.Session, ChatEntryKind.User, ChatEntryKind.Agent, ChatEntryKind.Title, ChatEntryKind.Owner])
            {
                if (kind.ValueKind == JsonValueKind.String && kind.ValueEquals(GetName(candidate)))
                {
                    entry = new ChatEntry(candidate, text.GetString()!);
                    return true;
                }
            }

            return false;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string GetName(ChatEntryKind kind)
    {
        return kind switch
        {
            ChatEntryKind.Session => "session",
            ChatEntryKind.User => "user",
            ChatEntryKind.Title => "title",
            ChatEntryKind.Owner => "owner",
            _ => "agent",
        };
    }
}
