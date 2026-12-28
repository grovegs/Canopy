using static GroveGames.Canopy.Host.Video.AppleMedia;

namespace GroveGames.Canopy.Host.Video;

// The colors of a JPEG, which are the ones all our video has. Where nothing says so, the system guesses by the size of a picture,
// takes another guess after the first frame, and converts from one to the other.
internal static class AppleColors
{
    private const uint Propagate = 1;

    private static readonly nint s_matrixKey = GetConstant(CoreVideo, "kCVImageBufferYCbCrMatrixKey");
    private static readonly nint s_primariesKey = GetConstant(CoreVideo, "kCVImageBufferColorPrimariesKey");
    private static readonly nint s_transferKey = GetConstant(CoreVideo, "kCVImageBufferTransferFunctionKey");

    public static nint Matrix { get; } = GetConstant(CoreVideo, "kCVImageBufferYCbCrMatrix_ITU_R_601_4");
    public static nint Primaries { get; } = GetConstant(CoreVideo, "kCVImageBufferColorPrimaries_ITU_R_709_2");
    public static nint Transfer { get; } = GetConstant(CoreVideo, "kCVImageBufferTransferFunction_ITU_R_709_2");

    public static void Tag(nint pixels)
    {
        CVBufferSetAttachment(pixels, s_matrixKey, Matrix, Propagate);
        CVBufferSetAttachment(pixels, s_primariesKey, Primaries, Propagate);
        CVBufferSetAttachment(pixels, s_transferKey, Transfer, Propagate);
    }
}
