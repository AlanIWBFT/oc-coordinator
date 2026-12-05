using System.Buffers.Binary;
using System.IO.Hashing;
using System.Text;

namespace LocalFork;

internal static class ServiceTreeDigest
{
    public static string Xxh128(string directory)
    {
        var files = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(directory, file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal).ToArray();
        if (files.Length == 0) throw new InvalidOperationException($"Empty service directory: {directory}");
        var hash = new XxHash128();
        hash.Append("openchamber-service-tree-v1\0"u8);
        Span<byte> nameLength = stackalloc byte[sizeof(int)];
        Span<byte> fileLength = stackalloc byte[sizeof(long)];
        foreach (var relative in files)
        {
            var name = Encoding.UTF8.GetBytes(relative);
            using var file = File.OpenRead(Path.Combine(directory, relative));
            BinaryPrimitives.WriteInt32LittleEndian(nameLength, name.Length);
            hash.Append(nameLength);
            hash.Append(name);
            BinaryPrimitives.WriteInt64LittleEndian(fileLength, file.Length);
            hash.Append(fileLength);
            hash.Append(file);
        }
        return Convert.ToHexStringLower(hash.GetCurrentHash());
    }
}
