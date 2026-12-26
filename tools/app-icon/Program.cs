using System.IO;
using System.Windows.Media.Imaging;
using PedalOverlay.App;

// Usage: dotnet run --project tools/app-icon -- src/PedalOverlay.App/app.ico
// An .ico with PNG-compressed images at the sizes Windows asks for.
var output = args.Length > 0 ? args[0] : "app.ico";
int[] sizes = [16, 20, 24, 32, 40, 48, 64, 256];

var images = sizes.Select(size =>
{
    var encoder = new PngBitmapEncoder();
    encoder.Frames.Add(BitmapFrame.Create(AppIcon.Render(size)));
    using var ms = new MemoryStream();
    encoder.Save(ms);
    return (size, png: ms.ToArray());
}).ToList();

using var file = File.Create(output);
using var w = new BinaryWriter(file);
w.Write((ushort)0); // reserved
w.Write((ushort)1); // type: icon
w.Write((ushort)images.Count);
int offset = 6 + 16 * images.Count;
foreach (var (size, png) in images)
{
    w.Write((byte)(size >= 256 ? 0 : size)); // 0 means 256
    w.Write((byte)(size >= 256 ? 0 : size));
    w.Write((byte)0); // no palette
    w.Write((byte)0);
    w.Write((ushort)1); // planes
    w.Write((ushort)32); // bits per pixel
    w.Write(png.Length);
    w.Write(offset);
    offset += png.Length;
}
foreach (var (_, png) in images) w.Write(png);
Console.WriteLine($"Wrote {output} ({string.Join(", ", sizes)} px)");
