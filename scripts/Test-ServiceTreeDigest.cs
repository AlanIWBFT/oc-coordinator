#!/usr/bin/env dotnet
#:property PublishAot=false
#:package System.IO.Hashing@11.0.0
#:include ServiceTreeDigest.cs

using LocalFork;

var root = Directory.CreateTempSubdirectory("fork-service-hash-").FullName;
try
{
    string Assemble(string name, bool reverse)
    {
        var dir = Path.Combine(root, name);
        Directory.CreateDirectory(Path.Combine(dir, "assets"));
        foreach (var entry in (reverse ? new[] { "assets/native.dll", "serve.mjs" } : ["serve.mjs", "assets/native.dll"]))
            File.WriteAllText(Path.Combine(dir, entry), "same");
        return dir;
    }
    var left = Assemble("left", false);
    var right = Assemble("right", true);
    // Reference digest from xxhsum -H128 over the framed fixture files.
    const string expected = "78c2bfb7a792947067eceb8f818d717c";
    if (ServiceTreeDigest.Xxh128(left) != expected) throw new Exception("Service tree digest differs from the XXH128 reference");
    if (ServiceTreeDigest.Xxh128(right) != expected) throw new Exception("Digest depends on root or creation order");
    var dll = Path.Combine(right, "assets", "native.dll");
    File.WriteAllText(dll, "edit");
    if (ServiceTreeDigest.Xxh128(right) == expected) throw new Exception("Missed nested asset content");
    File.WriteAllText(dll, "same");
    File.Move(dll, dll + ".renamed");
    if (ServiceTreeDigest.Xxh128(right) == expected) throw new Exception("Missed renamed asset");
    Console.WriteLine("Service directory digest: XXH128 reference, relocation, ordering, nested edit and rename passed.");
}
finally { Directory.Delete(root, true); }
