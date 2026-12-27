using RDCore.SDK.Workspace.Pictures;

namespace RDCore.SDK.Workspace.Forms;

/// <summary>
/// Conversions between the pixel, 1/96 inch, and the other units of a form's lengths: twips (Visual Basic 6.0), points (Microsoft Forms) and inches.
/// </summary>
/// <remarks>
/// A pixel here is a device-independent pixel, 1/96 inch at any scaling of the screen: 15 twips and 0.75 point. A conversion keeps fractions and rounds
/// nothing. A result past what a <see cref="double"/> holds is infinity.
/// </remarks>
public static class LengthUnits
{
    /// <summary>
    /// The twips in a pixel: 15, as a twip is 1/1440 inch.
    /// </summary>
    public const double TwipsPerPixel = 15;

    /// <summary>
    /// The points in a pixel: 0.75, as a point is 1/72 inch.
    /// </summary>
    public const double PointsPerPixel = 0.75;

    /// <summary>
    /// The pixels in an inch: <see cref="PictureHeader.PixelsPerInch"/>.
    /// </summary>
    public const double PixelsPerInch = PictureHeader.PixelsPerInch;

    /// <summary>
    /// A length in twips, in pixels.
    /// </summary>
    /// <param name="twips">The length in twips.</param>
    /// <returns><paramref name="twips"/> over <see cref="TwipsPerPixel"/>.</returns>
    public static double TwipsToPixels(double twips) => twips / TwipsPerPixel;

    /// <summary>
    /// A length in pixels, in twips.
    /// </summary>
    /// <param name="pixels">The length in pixels.</param>
    /// <returns><paramref name="pixels"/> times <see cref="TwipsPerPixel"/>.</returns>
    public static double PixelsToTwips(double pixels) => pixels * TwipsPerPixel;

    /// <summary>
    /// A length in points, in pixels.
    /// </summary>
    /// <param name="points">The length in points.</param>
    /// <returns><paramref name="points"/> over <see cref="PointsPerPixel"/>.</returns>
    public static double PointsToPixels(double points) => points / PointsPerPixel;

    /// <summary>
    /// A length in pixels, in points.
    /// </summary>
    /// <param name="pixels">The length in pixels.</param>
    /// <returns><paramref name="pixels"/> times <see cref="PointsPerPixel"/>.</returns>
    public static double PixelsToPoints(double pixels) => pixels * PointsPerPixel;

    /// <summary>
    /// A length in inches, in pixels.
    /// </summary>
    /// <param name="inches">The length in inches.</param>
    /// <returns><paramref name="inches"/> times <see cref="PixelsPerInch"/>.</returns>
    public static double InchesToPixels(double inches) => inches * PixelsPerInch;

    /// <summary>
    /// A length in pixels, in inches.
    /// </summary>
    /// <param name="pixels">The length in pixels.</param>
    /// <returns><paramref name="pixels"/> over <see cref="PixelsPerInch"/>.</returns>
    public static double PixelsToInches(double pixels) => pixels / PixelsPerInch;
}
