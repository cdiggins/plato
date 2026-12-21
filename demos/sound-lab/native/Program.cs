using Ara3D.Geometry;
using System.Diagnostics;

namespace Plato.Demos;

public static class Program
{
    public static void Main(string[] args)
    {
        var folder = args.Single();
        Directory.CreateDirectory(folder);
        var surface = 0.StartSculpture().AdjustForm(31, 27, -11, 110, 35).Surface();
        Measure("Sculpture", () => SaveImage(Path.Combine(folder, "rings.bmp"), surface));
        Measure("Waveform", () => SaveAudio(Path.Combine(folder, "rings.wav"), surface));
        var sand = 2.PlatePreset().ScatterPlate(14, 10).NextPlateFrame(8);
        var voice = 2.TopologyStart().TopologyVoices()[1];
        Console.WriteLine($"Grain X = {sand.Grains[4].X.Value:R}, canon voice = {voice.Hertz.Value:R} Hz");
    }

    private static void Measure(string label, Action action)
    {
        var timer = Stopwatch.StartNew();
        var start = GC.GetAllocatedBytesForCurrentThread();
        action();
        var bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Console.WriteLine($"{label} including file output: {timer.Elapsed.TotalMilliseconds:F1} ms, {bytes:N0} allocated bytes");
    }

    // Top-down 32-bit BMP. The generated field already supplies camera-space pixels.
    private static void SaveImage(string file, SculptField surface)
    {
        const int size = 640;
        const int bytes = size * size * 4;
        using var writer = new BinaryWriter(File.Create(file));
        writer.Write("BM"u8);
        writer.Write(54 + bytes);
        writer.Write(0);
        writer.Write(54);
        writer.Write(40);
        writer.Write(size);
        writer.Write(-size);
        writer.Write((short)1);
        writer.Write((short)32);
        writer.Write(0);
        writer.Write(bytes);
        writer.Write(new byte[16]);
        var pixels = surface.RenderSurface(size);
        for (var i = 0; i < pixels.Count; ++i)
        {
            var p = pixels[i];
            writer.Write(Channel(p.Blue));
            writer.Write(Channel(p.Green));
            writer.Write(Channel(p.Red));
            writer.Write((byte)255);
        }
    }

    private static byte Channel(Number value)
        => (byte)Math.Clamp(Math.Round(value.Value), 0, 255);

    // Play the sculpture's timbre through the harmonic instrument at 240 and 360 Hz.
    private static void SaveAudio(string file, SculptField surface)
    {
        const int rate = 48000;
        const int count = 3 * rate;
        var terms = surface.SliceWave(-0.11).AnalyzeWave(32).ToArray();
        var samples = 2.IntervalPair(45, 0.5).SynthesizePair(terms, rate / 120).Samples.ToArray();
        var recording = samples.RecordCycle(count, rate / 40);
        using var writer = new BinaryWriter(File.Create(file));
        writer.Write("RIFF"u8);
        writer.Write(36 + count * 2);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(count * 2);
        for (var i = 0; i < count; ++i)
            writer.Write((short)(recording[i].Value * 12000));
    }
}
