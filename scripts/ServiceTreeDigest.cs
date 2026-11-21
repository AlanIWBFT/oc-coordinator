using System.Diagnostics;
using System.Text;

namespace LocalFork;

internal static class ServiceTreeDigest
{
    public static string Blake3(string directory)
    {
        var files = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(directory, file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal).ToArray();
        if (files.Length == 0) throw new InvalidOperationException($"Empty service directory: {directory}");
        var start = new ProcessStartInfo("b3sum") {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
        };
        start.ArgumentList.Add("--no-names");
        using var child = Process.Start(start) ?? throw new InvalidOperationException("Cannot start b3sum.");
        var digest = child.StandardOutput.ReadToEndAsync();
        using (var pipe = child.StandardInput.BaseStream)
        using (var writer = new BinaryWriter(pipe, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write("openchamber-service-tree-v1\0"u8);
            foreach (var relative in files)
            {
                var name = Encoding.UTF8.GetBytes(relative);
                using var file = File.OpenRead(Path.Combine(directory, relative));
                writer.Write(name.Length);
                writer.Write(name);
                writer.Write(file.Length);
                file.CopyTo(pipe);
            }
        }
        child.WaitForExit();
        var value = digest.GetAwaiter().GetResult().Trim();
        if (child.ExitCode != 0 || value.Length != 64 || !value.All(char.IsAsciiHexDigit))
            throw new InvalidOperationException($"b3sum could not digest {directory}.");
        return value.ToLowerInvariant();
    }
}
