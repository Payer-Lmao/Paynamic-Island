using System;
using System.IO;

namespace Paynamic.Services;

internal static class Log
{
    static readonly string FilePath = Path.Combine(Core.SafeFile.DataDir, "log.txt");

    public static void Write(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 256 * 1024) File.Delete(FilePath);
            File.AppendAllText(FilePath, $"[{DateTime.Now:s}] {ex}\n\n");
        }
        catch { /* jangan sampai logging menjatuhkan aplikasi */ }
    }
}
