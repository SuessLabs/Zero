using System.Security.Cryptography;
using Lite.Addins;
using Lite.Addins.Setup;

internal static class SmokeTest
{
  public static async Task Run()
  {
    var temp = Directory.CreateTempSubdirectory();
    try
    {
      var registry = temp.CreateSubdirectory("registry").FullName;
      var output = Path.Combine(temp.FullName, "site");
      var manifest = Path.Combine(temp.FullName, "Example.addin.xml");
      File.WriteAllText(manifest, """
        <Addin id="Example" version="2.0" name="Example">
          <Dependencies><Addin id="Zero.Ide" version="1.0" /></Dependencies>
        </Addin>
        """);
      using var local = new AddinRegistry(temp.FullName);
      var setup = new SetupService(local);
      var progress = new ConsoleProgressStatus(0);
      var bytes = File.ReadAllBytes(setup.BuildPackage(progress, temp.FullName, manifest).Single());
      File.WriteAllText(Path.Combine(registry, "1.0.json"), $$"""
        [{"id":"Example","version":"2.0","channel":"Stable","platform":"win64",
          "packageUrl":"https://github.com/example/demo/releases/download/v2/Example.mpack",
          "sha256":"{{Convert.ToHexString(SHA256.HashData(bytes))}}"}]
        """);
      File.WriteAllText(Path.Combine(registry, "1.1.json"), "[]");
      await Program.Build([registry, output], _ => Task.FromResult(bytes));
      foreach (var channel in new[] { "Stable", "Beta", "Alpha" })
      {
        foreach (var version in new[] { "1.0", "1.1" })
        {
          var url = new Uri(Path.Combine(output, channel, "win64", version, "main.mrep")).AbsoluteUri;
          setup.Repositories.RegisterRepository(progress, url, true);
          var expected = channel == "Stable" && version == "1.0" ? 1 : 0;
          if (setup.Repositories.GetAvailableAddins(url).Length != expected)
            throw new InvalidDataException($"Unexpected contents of {url}");
        }
      }

      try
      {
        await Program.Build([registry, output + "-bad"], _ => Task.FromResult(Array.Empty<byte>()));
        throw new Exception("Accepted a bad checksum.");
      }
      catch (InvalidDataException error) when (error.Message.Contains("Checksum mismatch"))
      {
        Console.WriteLine("Checksum rejection passed.");
      }
    }
    finally
    {
      temp.Delete(true);
    }
  }
}
