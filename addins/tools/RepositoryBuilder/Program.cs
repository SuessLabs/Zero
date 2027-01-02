using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Lite.Addins;
using Lite.Addins.Description;
using Lite.Addins.Setup;

if (args is ["--self-test"])
{
  await SmokeTest.Run();
  return;
}

using var http = new HttpClient { MaxResponseContentBufferSize = 100 * 1024 * 1024 };
await Build(args, http.GetByteArrayAsync);

internal partial class Program
{
  internal static async Task Build(string[] args, Func<string, Task<byte[]>> download)
  {
    if (args.Length != 2)
      throw new ArgumentException("Expected registry directory and new output directory.");

    var output = Path.GetFullPath(args[1]);
    if (Directory.Exists(output))
      throw new IOException($"Use a fresh output directory to avoid stale packages: {output}");

    string[] channels = ["Stable", "Beta", "Alpha"];
    var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
      RespectRequiredConstructorParameters = true,
      RespectNullableAnnotations = true,
      UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
      AllowDuplicateProperties = false
    };
    var setup = new SetupService();
    var feeds = new List<Feed>();
    foreach (var file in Directory.GetFiles(args[0], "*.json").Order())
    {
      var compatibility = Path.GetFileNameWithoutExtension(file);
      Require(Regex.IsMatch(compatibility, @"\A[0-9]+\.[0-9]+\z"), file);
      var entries = JsonSerializer.Deserialize<Registration[]>(File.ReadAllText(file), options)
        ?? throw new InvalidDataException(file);

      foreach (var entry in entries)
      {
        Require(channels.Contains(entry.Channel) && entry.Platform == "win64", file);
        Require(Regex.IsMatch(entry.Id, @"\A[A-Za-z0-9_]+(?:[.-][A-Za-z0-9_]+)*\z") &&
          Regex.IsMatch(entry.Version, @"\A[0-9]+(?:\.[0-9]+){1,3}\z"), file);
        Require(Regex.IsMatch(entry.PackageUrl,
          @"\Ahttps://github\.com/[\w-]+/[\w.-]+/releases/download/[\w.+-]+/[\w.+-]+\.mpack\z") &&
          !entry.PackageUrl.Contains("/../") && !entry.PackageUrl.Contains("/./"), entry.PackageUrl);
        Require(Regex.IsMatch(entry.Sha256, @"\A[a-fA-F0-9]{64}\z"), entry.Id);
      }

      foreach (var channel in channels)
      {
        var path = $"{channel}/win64/{compatibility}";
        var folder = Directory.CreateDirectory(Path.Combine(output, path)).FullName;
        var packages = new List<CatalogPackage>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries.Where(e => e.Channel == channel))
        {
          var name = $"{entry.Id}-{entry.Version}.mpack";
          Require(names.Add(name), $"Duplicate package {path}/{name}");
          var bytes = await download(entry.PackageUrl);
          Require(Convert.ToHexString(SHA256.HashData(bytes)).Equals(entry.Sha256,
            StringComparison.OrdinalIgnoreCase), $"Checksum mismatch for {name}");
          var package = Path.Combine(folder, name);
          await File.WriteAllBytesAsync(package, bytes);
          var header = SetupService.ReadAddinHeader(package);
          Require(Addin.GetIdName(header.Id) == entry.Id && header.Version == entry.Version, name);
          foreach (var dependency in header.Dependencies.OfType<AddinDependency>())
            if (Addin.GetFullId(header.Namespace, dependency.AddinId, null) == "Zero.Ide")
              Require(dependency.Version == compatibility, $"Wrong IDE version for {name}");
          packages.Add(new(entry.Id, header.Name, entry.Version, header.Author, header.Description,
            header.Category, $"{path}/{name}", entry.Sha256));
        }

        setup.BuildRepository(new ConsoleProgressStatus(0), folder);
        // Keep the generated package descriptions out of HTML on the Pages origin.
        File.Delete(Path.Combine(folder, "index.html"));
        feeds.Add(new(channel, "win64", compatibility, $"{path}/main.mrep", packages));
      }
    }

    Require(feeds.Count > 0, "No compatibility versions registered");
    var catalog = JsonSerializer.Serialize(new { feeds }, new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
      WriteIndented = true
    });
    await File.WriteAllTextAsync(Path.Combine(output, "catalog.json"), catalog);
  }

  record Feed(string Channel, string Platform, string Compatibility, string Url, List<CatalogPackage> Packages);
  record CatalogPackage(string Id, string Name, string Version, string Author, string Description,
    string Category, string DownloadUrl, string Sha256);

  static void Require(bool condition, string detail)
  {
    if (!condition)
      throw new InvalidDataException($"Invalid registry entry: {detail}");
  }

  record Registration(string Id, string Version, string Channel, string Platform, string PackageUrl, string Sha256);

}
