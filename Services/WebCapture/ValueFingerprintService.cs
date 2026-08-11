using System.Security.Cryptography;
using System.Text;

namespace NewDesk.Services.WebCapture;

public static class ValueFingerprintService
{
    public static string Create(string value)
    {
        string normalized = SelectedValueNormalizer.Normalize(value).Original;
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(hash.AsSpan(0, 12));
    }
}
