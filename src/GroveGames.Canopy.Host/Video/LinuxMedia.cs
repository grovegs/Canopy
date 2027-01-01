using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GroveGames.Canopy.Host.Video;

[SupportedOSPlatform("linux")]
internal static unsafe partial class LinuxMedia
{
    public const int Stopped = 1;
    public const int Playing = 4;

    private const string Core = "libgstreamer-1.0.so.0";
    private const string Application = "libgstapp-1.0.so.0";
    private const string Media = "libgstvideo-1.0.so.0";
    private const string Objects = "libgobject-2.0.so.0";
    private static readonly Lazy<bool> s_isStarted = new(Start);
    private static readonly Lazy<bool> s_hasEncoder = new(static () => Encoders.Any(HasElement));

    // VA-API is Intel and AMD, the second one for new cards of Intel. NVENC is NVIDIA. The last one is VA-API before GStreamer 1.22.
    public static ImmutableArray<string> Encoders { get; } = ["vah264enc", "vah264lpenc", "nvh264enc", "vaapih264enc"];

    public static bool HasEncoder => s_hasEncoder.Value;

    public static bool HasElement(string name)
    {
        if (!s_isStarted.Value)
        {
            return false;
        }

        var factory = gst_element_factory_find(name);

        if (factory == 0)
        {
            return false;
        }

        gst_object_unref(factory);
        return true;
    }

    public static void Set(nint element, string name, string value)
    {
        if (g_object_class_find_property(*(nint*)element, name) != 0)
        {
            gst_util_set_object_arg(element, name, value);
        }
    }

    private static bool Start()
    {
        return NativeLibrary.TryLoad(Core, out _) && NativeLibrary.TryLoad(Application, out _) && NativeLibrary.TryLoad(Media, out _)
            && NativeLibrary.TryLoad(Objects, out _) && gst_init_check(0, 0, 0) != 0;
    }

    [LibraryImport(Core)]
    private static partial int gst_init_check(nint count, nint arguments, nint error);

    [LibraryImport(Core, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint gst_element_factory_find(string name);

    [LibraryImport(Core, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void gst_util_set_object_arg(nint instance, string name, string value);

    [LibraryImport(Objects, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint g_object_class_find_property(nint type, string name);

    [LibraryImport(Core, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint gst_parse_launch(string description, nint* error);

    [LibraryImport(Core, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint gst_bin_get_by_name(nint pipeline, string name);

    [LibraryImport(Core)]
    public static partial int gst_element_set_state(nint element, int state);

    [LibraryImport(Core)]
    public static partial int gst_element_send_event(nint element, nint message);

    [LibraryImport(Core)]
    public static partial void gst_object_unref(nint instance);

    [LibraryImport(Core)]
    public static partial void gst_mini_object_unref(nint instance);

    [LibraryImport(Core)]
    public static partial nint gst_buffer_new_allocate(nint allocator, nuint size, nint parameters);

    [LibraryImport(Core)]
    public static partial nuint gst_buffer_fill(nint buffer, nuint offset, byte* source, nuint size);

    [LibraryImport(Core)]
    public static partial nuint gst_buffer_extract(nint buffer, nuint offset, byte* target, nuint size);

    [LibraryImport(Core)]
    public static partial nuint gst_buffer_get_size(nint buffer);

    [LibraryImport(Core)]
    public static partial nint gst_sample_get_buffer(nint sample);

    [LibraryImport(Application)]
    public static partial int gst_app_src_push_buffer(nint source, nint buffer);

    [LibraryImport(Application)]
    public static partial nint gst_app_sink_try_pull_sample(nint sink, ulong timeout);

    [LibraryImport(Media)]
    public static partial nint gst_video_event_new_upstream_force_key_unit(ulong time, int withHeaders, uint count);

    [LibraryImport("libglib-2.0.so.0")]
    public static partial void g_error_free(nint error);
}
