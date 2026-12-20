namespace Hector.Excel
{
    /// <summary>
    /// Glyph advance widths for Carlito Regular 11pt at 96 dpi, used to auto-fit column widths
    /// without a font rasterizer or <c>System.Drawing</c>. Carlito is metric-compatible with
    /// Calibri (Excel's default font), so these widths match what Excel actually renders.
    /// </summary>
    /// <remarks>
    /// Generated offline, once, from
    /// <see href="https://github.com/google/fonts/blob/main/ofl/carlito/Carlito-Regular.ttf">Carlito-Regular.ttf</see>
    /// (SIL Open Font License 1.1) using <c>fontTools</c>: for each character 0x20..0x7E, the glyph's
    /// <c>hmtx</c> advance width (font units, <c>head.unitsPerEm</c> = 2048) was converted to pixels
    /// with <c>px = advanceWidthUnits / unitsPerEm * 11 * (96 / 72)</c>. Only the resulting numbers are
    /// checked in here; the font file itself is not redistributed.
    /// </remarks>
    internal static class FontMetrics
    {
        private const float BoldFactor = 1.06f;

        // Index 0 = ' ' (0x20) .. index 94 = '~' (0x7E).
        private static readonly float[] CalibriRegular11 =
        [
            3.3158f, 4.7767f, 5.8796f, 7.3047f, 7.4336f, 10.4844f, 10.0046f, 3.2370f,
            4.4473f, 4.4473f, 7.3047f, 7.3047f, 3.6595f, 4.4902f, 3.7025f, 5.6647f,
            7.4336f, 7.4336f, 7.4336f, 7.4336f, 7.4336f, 7.4336f, 7.4336f, 7.4336f,
            7.4336f, 7.4336f, 3.9245f, 3.9245f, 7.3047f, 7.3047f, 7.3047f, 6.7962f,
            13.1126f, 8.4863f, 7.9779f, 7.8203f, 9.0234f, 7.1615f, 6.7389f, 9.2526f,
            9.1380f, 3.6953f, 4.6764f, 7.6198f, 6.1660f, 12.5397f, 9.4674f, 9.7109f,
            7.5768f, 9.8685f, 7.9635f, 6.7389f, 7.1471f, 9.4102f, 8.3216f, 13.0482f,
            7.6126f, 7.1471f, 6.8678f, 4.4974f, 5.6647f, 4.4974f, 7.3047f, 7.3047f,
            4.2682f, 7.0254f, 7.7057f, 6.2018f, 7.7057f, 7.2975f, 4.4759f, 6.9036f,
            7.7057f, 3.3659f, 3.5091f, 6.6673f, 3.3659f, 11.7161f, 7.7057f, 7.7344f,
            7.7057f, 7.7057f, 5.1133f, 5.7363f, 4.9128f, 7.7057f, 6.6243f, 10.4844f,
            6.3522f, 6.6387f, 5.7936f, 4.6120f, 6.7533f, 4.6120f, 7.3047f,
        ];

        /// <summary>
        /// Measures <paramref name="text"/> in pixels at the given font size. Non-ASCII characters
        /// fall back to the digit width; there is no CJK-specific table.
        /// </summary>
        public static float MeasurePx(string text, bool bold, float fontSize)
        {
            float px = 0f;

            foreach (char c in text)
            {
                int index = c - 32;
                px += (uint)index < CalibriRegular11.Length ? CalibriRegular11[index] : CalibriRegular11['0' - 32];
            }

            px *= fontSize / 11f;
            return bold ? px * BoldFactor : px;
        }
    }
}
