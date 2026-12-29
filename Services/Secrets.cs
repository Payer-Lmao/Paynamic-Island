using System;
using System.Security.Cryptography;
using System.Text;

namespace Paynamic.Services;

/// <summary>API key disimpan terenkripsi DPAPI (hanya bisa dibuka oleh akun Windows yang sama di PC ini).</summary>
internal static class Secrets
{
    public static string Protect(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        var enc = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(enc);
    }

    public static string Unprotect(string? b64)
    {
        if (string.IsNullOrEmpty(b64)) return "";
        try
        {
            var dec = ProtectedData.Unprotect(Convert.FromBase64String(b64), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(dec);
        }
        catch { return ""; }
    }
}
