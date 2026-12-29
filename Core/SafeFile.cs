using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace Paynamic.Core;

/// <summary>
/// Penyimpanan yang tahan mati listrik: ditulis ke berkas sementara lalu ditukar, dan salinan sebelumnya disimpan
/// sebagai .bak. Penulisan ditunda sebentar dan berjalan di latar belakang supaya klik beruntun tidak membuat UI tersendat.
/// </summary>
public static class SafeFile
{
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };
    static readonly object Gate = new();
    static readonly Dictionary<string, string> Pending = new();
    static Timer? _timer;

    public static string DataDir =>
        Environment.GetEnvironmentVariable("PAYNAMIC_DATA") is { Length: > 0 } d ? d
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Paynamic");

    public static T? Load<T>(string path) where T : class
    {
        foreach (var p in new[] { path, path + ".bak" })
        {
            try
            {
                if (!File.Exists(p)) continue;
                var v = JsonSerializer.Deserialize<T>(File.ReadAllText(p));
                if (v != null) return v;
            }
            catch { /* rusak atau terkunci: coba salinan cadangan */ }
        }
        return null;
    }

    public static void SaveSoon(string path, object value)
    {
        string json = JsonSerializer.Serialize(value, value.GetType(), Opt);
        lock (Gate)
        {
            Pending[path] = json;
            _timer ??= new Timer(_ => Flush());
            _timer.Change(350, Timeout.Infinite);
        }
    }

    /// <summary>Tulis semua yang tertunda sekarang juga (dipanggil saat aplikasi atau Windows ditutup).</summary>
    public static void Flush()
    {
        lock (Gate)
        {
            foreach (var (path, json) in Pending) WriteAtomic(path, json);
            Pending.Clear();
        }
    }

    public static bool WriteAtomic(string path, string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string tmp = path + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var w = new StreamWriter(fs))
            {
                w.Write(text);
                w.Flush();
                fs.Flush(true);
            }
            if (File.Exists(path)) File.Replace(tmp, path, path + ".bak", true);
            else File.Move(tmp, path);
            return true;
        }
        catch { return false; }
    }
}
