using System.Security.Cryptography;

namespace Authentix.Core.Roms;

public static class RomHasher
{
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static RomFingerprint Compute(string path)
    {
        using var stream = File.OpenRead(path);
        return Compute(stream);
    }

    public static RomFingerprint Compute(Stream stream)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[64 * 1024];
        var crc = uint.MaxValue;
        long size = 0;
        int read;
        while ((read = stream.Read(buffer)) > 0)
        {
            var chunk = buffer.AsSpan(0, read);
            sha.AppendData(chunk);
            foreach (var b in chunk)
            {
                crc = CrcTable[(byte)(crc ^ b)] ^ (crc >> 8);
            }

            size += read;
        }

        return new RomFingerprint(size, Convert.ToHexStringLower(sha.GetHashAndReset()), $"{~crc:x8}");
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (var i = 0u; i < table.Length; i++)
        {
            var value = i;
            for (var bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xEDB88320 ^ (value >> 1) : value >> 1;
            }

            table[i] = value;
        }

        return table;
    }
}
