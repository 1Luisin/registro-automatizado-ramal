using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SCMJF.Telefonia.AppIconGenerator;

internal static class Program
{
    private static readonly int[] IconSizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
    private static readonly Typeface PhoneTypeface = new(
        new FontFamily("Segoe MDL2 Assets"),
        FontStyles.Normal,
        FontWeights.Normal,
        FontStretches.Normal);
    private static readonly Brush TileBrush = new SolidColorBrush(Color.FromRgb(0x09, 0x6A, 0x9D));
    private static readonly Brush GlyphBrush = Brushes.White;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length is < 1 or > 2)
        {
            Console.Error.WriteLine("Uso: AppIconGenerator <saida.ico> [visualizacao.png]");
            return 1;
        }

        if (!PhoneTypeface.TryGetGlyphTypeface(out var glyphTypeface) ||
            !glyphTypeface.CharacterToGlyphMap.ContainsKey('\uE717'))
        {
            Console.Error.WriteLine("A fonte Segoe MDL2 Assets com o glifo E717 não está disponível.");
            return 2;
        }

        var iconPath = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(Path.GetDirectoryName(iconPath)!);

        var frames = IconSizes
            .Select(size => EncodePng(RenderIcon(size)))
            .ToArray();

        WriteIco(iconPath, IconSizes, frames);

        if (args.Length == 2)
        {
            var previewPath = Path.GetFullPath(args[1]);
            Directory.CreateDirectory(Path.GetDirectoryName(previewPath)!);
            File.WriteAllBytes(previewPath, EncodePng(RenderIcon(256)));
        }

        Console.WriteLine($"Ícone gerado: {iconPath} ({string.Join(", ", IconSizes)} px)");
        return 0;
    }

    private static RenderTargetBitmap RenderIcon(int size)
    {
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            var radius = size * 0.24;
            drawing.DrawRoundedRectangle(TileBrush, null, new Rect(0, 0, size, size), radius, radius);

            var text = new FormattedText(
                "\uE717",
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                PhoneTypeface,
                size * 0.54,
                GlyphBrush,
                1.0);
            var origin = new Point(
                Math.Round((size - text.WidthIncludingTrailingWhitespace) / 2, MidpointRounding.AwayFromZero),
                Math.Round((size - text.Height) / 2, MidpointRounding.AwayFromZero));
            drawing.DrawText(text, origin);
        }

        RenderOptions.SetEdgeMode(visual, EdgeMode.Unspecified);
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static byte[] EncodePng(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    private static void WriteIco(string outputPath, int[] sizes, byte[][] frames)
    {
        using var stream = File.Create(outputPath);
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: false);

        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)frames.Length);

        var frameOffset = 6 + (16 * frames.Length);
        for (var index = 0; index < frames.Length; index++)
        {
            var size = sizes[index];
            writer.Write((byte)(size == 256 ? 0 : size));
            writer.Write((byte)(size == 256 ? 0 : size));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write((uint)frames[index].Length);
            writer.Write((uint)frameOffset);
            frameOffset += frames[index].Length;
        }

        foreach (var frame in frames)
        {
            writer.Write(frame);
        }
    }
}
