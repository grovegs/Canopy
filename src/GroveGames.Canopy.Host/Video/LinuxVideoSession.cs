using System.Globalization;
using System.Runtime.Versioning;
using static GroveGames.Canopy.Host.Video.LinuxMedia;

namespace GroveGames.Canopy.Host.Video;

[SupportedOSPlatform("linux")]
internal sealed unsafe class LinuxVideoSession : IVideoSession
{
    private const int FramesPerSecond = 60;
    private const ulong Patience = 2_000_000_000;
    private const ulong AnyTime = ulong.MaxValue;
    private const string Colors = "2:4:5:1";

    // Each maker calls these differently, and one that an encoder does not have is left out.
    private static readonly (string Name, string Value)[] s_settings =
    [
        ("rate-control", "cbr"),
        ("rc-mode", "cbr"),
        ("b-frames", "0"),
        ("bframes", "0"),
        ("max-bframes", "0"),
        ("key-int-max", "1024"),
        ("keyframe-period", "1024"),
        ("gop-size", "-1"),
        ("zerolatency", "true"),
        ("tune", "zerolatency"),
    ];

    private readonly int _width;
    private readonly int _height;
    private readonly int _stride;
    private nint _pipeline;
    private nint _source;
    private nint _encoder;
    private nint _sink;
    private byte[] _encoded;
    private bool _disposed;

    public bool IsOpen => _pipeline != 0;
    public int Width => _width;
    public int Height => _height;

    public LinuxVideoSession(int width, int height, int bitRate, params ReadOnlySpan<string> encoders)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitRate);

        _width = width;
        _height = height;
        _stride = (width + 3) & ~3;
        _encoded = [];

        foreach (var encoder in encoders)
        {
            if (HasElement(encoder) && TryOpen(encoder, bitRate))
            {
                return;
            }

            Close();
        }
    }

    public void SetBitRate(int bitRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitRate);

        Set(_encoder, "bitrate", (bitRate / 1000).ToString(CultureInfo.InvariantCulture));
    }

    public int Encode(ReadOnlySpan<byte> picture, long time, bool isKeyFrame, ref byte[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfLessThan(picture.Length, _width * _height * 3 / 2);

        if (isKeyFrame)
        {
            _ = gst_element_send_event(_encoder, gst_video_event_new_upstream_force_key_unit(AnyTime, 1, 0));
        }

        if (gst_app_src_push_buffer(_source, CreateBuffer(picture)) != 0)
        {
            return 0;
        }

        var sample = gst_app_sink_try_pull_sample(_sink, Patience);

        if (sample == 0)
        {
            return 0;
        }

        var output = gst_sample_get_buffer(sample);
        var length = (int)gst_buffer_get_size(output);

        if (_encoded.Length < length)
        {
            _encoded = new byte[length * 2];
        }

        fixed (byte* target = _encoded)
        {
            _ = gst_buffer_extract(output, 0, target, (nuint)length);
        }

        gst_mini_object_unref(sample);
        return EncodedPicture.Convert(_encoded.AsSpan(0, length), default, ref buffer);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Close();
    }

    private bool TryOpen(string encoder, int bitRate)
    {
        nint error = 0;
        _pipeline = gst_parse_launch(string.Create(CultureInfo.InvariantCulture,
            $"appsrc name=source is-live=true format=time do-timestamp=true caps=video/x-raw,format=NV12,width={_width},height={_height},framerate={FramesPerSecond}/1,colorimetry={Colors} "
            + $"! {encoder} name=encoder ! video/x-h264,profile=main ! h264parse config-interval=-1 ! video/x-h264,stream-format=byte-stream,alignment=au ! appsink name=sink sync=false"), &error);

        if (error != 0)
        {
            g_error_free(error);
            return false;
        }

        _source = gst_bin_get_by_name(_pipeline, "source");
        _encoder = gst_bin_get_by_name(_pipeline, "encoder");
        _sink = gst_bin_get_by_name(_pipeline, "sink");

        foreach (var (name, value) in s_settings)
        {
            Set(_encoder, name, value);
        }

        SetBitRate(bitRate);
        return gst_element_set_state(_pipeline, Playing) != 0;
    }

    private void Close()
    {
        if (_pipeline != 0)
        {
            _ = gst_element_set_state(_pipeline, Stopped);
        }

        foreach (var instance in (ReadOnlySpan<nint>)[_source, _encoder, _sink, _pipeline])
        {
            if (instance != 0)
            {
                gst_object_unref(instance);
            }
        }

        (_source, _encoder, _sink, _pipeline) = (0, 0, 0, 0);
    }

    private nint CreateBuffer(ReadOnlySpan<byte> picture)
    {
        var rows = _height * 3 / 2;
        var buffer = gst_buffer_new_allocate(0, (nuint)(_stride * rows), 0);

        fixed (byte* source = picture)
        {
            if (_stride == _width)
            {
                _ = gst_buffer_fill(buffer, 0, source, (nuint)(_width * rows));
                return buffer;
            }

            for (var y = 0; y < rows; y++)
            {
                _ = gst_buffer_fill(buffer, (nuint)(y * _stride), source + y * _width, (nuint)_width);
            }
        }

        return buffer;
    }
}
