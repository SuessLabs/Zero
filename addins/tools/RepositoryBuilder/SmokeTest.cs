using System.Security.Cryptography;
using System.Text.Json;
using Lite.Addins;
using Lite.Addins.Setup;

/// <summary>Checks the published metadata using Lite.Addins without contacting GitHub.</summary>
internal static class SmokeTest
{
  /// <summary>Verifies direct links, checksum rejection and empty channel support.</summary>
  public static async Task Run()
  {
    var temp = Directory.CreateTempSubdirectory();
    try
    {
      const string packageUrl = "https://github.com/example/demo/releases/download/v2/Example.mpack";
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
          "packageUrl":"{{packageUrl}}",
          "sha256":"{{Convert.ToHexString(SHA256.HashData(bytes))}}"}]
        """);
      File.WriteAllText(Path.Combine(registry, "1.1.json"), "[]");
      await Program.Build([registry, output], _ => Task.FromResult<Stream>(new MemoryStream(bytes)));
      if (Directory.EnumerateFiles(output, "*.mpack", SearchOption.AllDirectories).Any())
        throw new InvalidDataException("A package was copied to the published site.");
      using var catalog = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "catalog.json")));
      var feeds = catalog.RootElement.GetProperty("feeds");
      if (feeds.GetArrayLength() != 6)
        throw new InvalidDataException("Expected all six feeds in the catalog.");
      // <summary>Check every channel, including the two empty ones.</summary>
      foreach (var channel in new[] { "Stable", "Beta", "Alpha" })
      {
        // <summary>Read the published feed through the same client used by the IDE.</summary>
        foreach (var version in new[] { "1.0", "1.1" })
        {
          var url = new Uri(Path.Combine(output, channel, "win64", version, "main.mrep")).AbsoluteUri;
          setup.Repositories.RegisterRepository(progress, url, true);
          var expected = channel == "Stable" && version == "1.0" ? 1 : 0;
          var feed = feeds.EnumerateArray().Single(f =>
            f.GetProperty("channel").GetString() == channel &&
            f.GetProperty("compatibility").GetString() == version &&
            f.GetProperty("platform").GetString() == "win64");
          var packages = feed.GetProperty("packages");
          if (feed.GetProperty("url").GetString() != $"{channel}/win64/{version}/main.mrep" ||
              packages.GetArrayLength() != expected)
            throw new InvalidDataException($"Catalog mismatch for {url}");
          if (expected == 1)
          {
            var package = packages[0];
            var published = setup.Repositories.GetAvailableAddins(url).Single();
            var checksum = Convert.ToHexString(SHA256.HashData(bytes));
            if (published.Url != packageUrl || published.Addin.Properties.GetPropertyValue(Program.ChecksumProperty) != checksum)
              throw new InvalidDataException("Feed URL or digest differs from the registration.");
            if (package.GetProperty("name").GetString() != "Example" ||
                package.GetProperty("version").GetString() != "2.0" ||
                package.GetProperty("downloadUrl").GetString() != packageUrl ||
                package.GetProperty("sha256").GetString() != checksum)
              throw new InvalidDataException("Invalid catalog package.");
          }
          if (setup.Repositories.GetAvailableAddins(url).Length != expected)
            throw new InvalidDataException($"Unexpected contents of {url}");
        }
      }

      try
      {
        await Program.Build([registry, output + "-bad"], _ => Task.FromResult<Stream>(Stream.Null));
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
