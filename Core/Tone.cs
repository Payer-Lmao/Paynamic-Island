using System;
using System.IO;

namespace Paynamic.Core;

/// <summary>
/// Membuat bunyi lonceng lembut langsung dari rumus. Suara sistem Windows bisa dimatikan pengguna lewat skema suara,
/// dan alarm yang diam sama saja tidak ada.
/// </summary>
public static class Tone
{
    const int Rate = 22050;

    /// <summary>Berkas WAV 16-bit mono: rangkaian nada (Hz, mulai detik ke-) dengan ekor memudar.</summary>
    public static byte[] Bells(double seconds, double gain, params (double Hz, double At)[] notes)
    {
        int n = (int)(seconds * Rate);
        var mix = new double[n];
        foreach (var (hz, at) in notes)
            for (int i = (int)(at * Rate); i < n; i++)
            {
                double t = i / (double)Rate - at, a = Math.Min(1, t / 0.006) * Math.Exp(-t * 4.2);
                if (a < 0.0005 && t > 0.1) break;
                mix[i] += a * (Math.Sin(2 * Math.PI * hz * t) + 0.35 * Math.Sin(2 * Math.PI * hz * 2.01 * t) * Math.Exp(-t * 5) + 0.12 * Math.Sin(2 * Math.PI * hz * 3.9 * t) * Math.Exp(-t * 9));
            }
        double max = 1e-9;
        foreach (var v in mix) max = Math.Max(max, Math.Abs(v));

        using var ms = new MemoryStream(44 + n * 2);
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2);
        foreach (var v in mix) w.Write((short)(v / max * gain * short.MaxValue));
        w.Flush();
        return ms.ToArray();
    }

    public static byte[] Soft() => Bells(1.6, 0.42, (659.3, 0), (880, 0.16), (1318.5, 0.32));

    /// <summary>Alarm: pola yang sama diulang tiga kali, makin keras.</summary>
    public static byte[] Alarm()
    {
        var notes = new (double, double)[12];
        for (int r = 0; r < 3; r++)
            for (int k = 0; k < 4; k++) notes[r * 4 + k] = (new[] { 784.0, 987.8, 1174.7, 1568 }[k], r * 1.7 + k * 0.17);
        return Bells(5.6, 0.75, notes);
    }
}
