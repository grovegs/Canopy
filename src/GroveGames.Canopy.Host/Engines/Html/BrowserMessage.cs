using System.Text.Json;

namespace GroveGames.Canopy.Host.Engines.Html;

// The parts of one message from the browser, without copying them.
internal readonly ref struct BrowserMessage
{
    private readonly long _id;
    private readonly ReadOnlySpan<byte> _method;
    private readonly ReadOnlySpan<byte> _content;

    // Zero for an event.
    public long Id => _id;
    public ReadOnlySpan<byte> Method => _method;

    // The parameters of an event or the result of a command. Empty when the command failed.
    public ReadOnlySpan<byte> Content => _content;

    private BrowserMessage(long id, ReadOnlySpan<byte> method, ReadOnlySpan<byte> content)
    {
        _id = id;
        _method = method;
        _content = content;
    }

    public static BrowserMessage Parse(ReadOnlySpan<byte> json)
    {
        var reader = new Utf8JsonReader(json);
        var id = 0L;
        ReadOnlySpan<byte> method = default;
        ReadOnlySpan<byte> content = default;
        reader.Read();

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var isId = reader.ValueTextEquals("id"u8);
            var isMethod = reader.ValueTextEquals("method"u8);
            var isContent = reader.ValueTextEquals("params"u8) || reader.ValueTextEquals("result"u8);
            reader.Read();
            var start = (int)reader.TokenStartIndex;

            if (isId)
            {
                id = reader.GetInt64();
            }
            else if (isMethod)
            {
                method = reader.ValueSpan;
            }

            reader.Skip();

            if (isContent)
            {
                content = json[start..(int)reader.BytesConsumed];
            }
        }

        return new BrowserMessage(id, method, content);
    }
}
