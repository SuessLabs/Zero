using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Lite.Addins;
using Lite.Addins.Description;
using Lite.Addins.Setup;

if (args is ["--self-test"])
{
  await SmokeTest.Run();
  return;
}

using var http = new HttpClient();
await Build(args, http.GetStreamAsync);

/// <summary>Builds the public feed and website catalog from reviewed GitHub Release registrations.</summary>
internal partial class Program
{
  internal const string ChecksumProperty = "PackageSha256";
  private const string MainFeed = "main.mrep";
  private const string RootFeed = "root.mrep";
  private const string SupportDirectory = "_addin_files";

  /// <summary>Creates a fresh site and validates each registration before publishing its metadata.</summary>
  internal static async Task Build(string[] args, Func<string, Task<Stream>> download)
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
    // <summary>Build an independent set of feeds for every supported IDE API version.</summary>
    foreach (var file in Directory.GetFiles(args[0], "*.json").Order())
    {
      var compatibility = Path.GetFileNameWithoutExtension(file);
      Require(CompatibilityRegex().IsMatch(compatibility), file);
      var entries = JsonSerializer.Deserialize<Registration[]>(File.ReadAllText(file), options)
        ?? throw new InvalidDataException(file);

      // <summary>Validate all publisher URLs and digests before fetching any assets.</summary>
      foreach (var entry in entries)
      {
        Require(channels.Contains(entry.Channel) && entry.Platform == "win64", file);
        Require(AddinIdRegex().IsMatch(entry.Id) &&
          VersionRegex().IsMatch(entry.Version), file);
        Require(ReleaseUrlRegex().IsMatch(entry.PackageUrl) &&
          !entry.PackageUrl.Contains("/../") && !entry.PackageUrl.Contains("/./"), entry.PackageUrl);
        Require(Sha256Regex().IsMatch(entry.Sha256), entry.Id);
      }

      // <summary>Write an index even for channels with no published packages.</summary>
      foreach (var channel in channels)
      {
        var path = $"{channel}/win64/{compatibility}";
        var folder = Directory.CreateDirectory(Path.Combine(output, path)).FullName;
        var channelEntries = entries.Where(e => e.Channel == channel);
        var packages = await BuildFeed(setup, folder, compatibility, channelEntries, download);
        feeds.Add(new(channel, "win64", compatibility, $"{path}/{MainFeed}", packages));
      }
    }

    Require(feeds.Count > 0, "No compatibility versions registered");
    var catalog = JsonSerializer.Serialize(new { feeds }, new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
      WriteIndented = true
    });
    await File.WriteAllTextAsync(Path.Combine(output, "catalog.json"), catalog);
  }

  /// <summary>Validates release assets in temporary storage and publishes only feed metadata and support files.</summary>
  private static async Task<List<CatalogPackage>> BuildFeed(SetupService setup, string folder, string compatibility,
    IEnumerable<Registration> entries, Func<string, Task<Stream>> download)
  {
    var stage = Directory.CreateTempSubdirectory("zero-feed-");
    try
    {
      var packages = new List<CatalogPackage>();
      var registrations = new Dictionary<string, Registration>(StringComparer.OrdinalIgnoreCase);

      // <summary>Verify the exact bytes of every release before Lite.Addins reads its archive.</summary>
      foreach (var entry in entries)
      {
        var name = $"{entry.Id}-{entry.Version}.mpack";
        Require(registrations.TryAdd(name, entry), $"Duplicate package {name}");
        var package = Path.Combine(stage.FullName, name);
        await using (var input = await download(entry.PackageUrl))
        await using (var file = File.Create(package))
        {
          await input.CopyToAsync(file);
          file.Position = 0;
          var hash = await SHA256.HashDataAsync(file);
          Require(Convert.ToHexString(hash).Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase),
            $"Checksum mismatch for {name}");
        }

        var header = SetupService.ReadAddinHeader(package);
        Require(Addin.GetIdName(header.Id) == entry.Id && header.Version == entry.Version, name);
        // <summary>Keep existing packages without an explicit IDE dependency compatible.</summary>
        foreach (var dependency in header.Dependencies.OfType<AddinDependency>())
        {
          if (Addin.GetFullId(header.Namespace, dependency.AddinId, null) == "Zero.Ide")
            Require(dependency.Version == compatibility, $"Wrong IDE version for {name}");
        }

        packages.Add(new(entry.Id, header.Name, entry.Version, header.Author, header.Description,
          header.Category, entry.PackageUrl, entry.Sha256));
      }

      setup.BuildRepository(new ConsoleProgressStatus(0), stage.FullName);
      File.Copy(Path.Combine(stage.FullName, MainFeed), Path.Combine(folder, MainFeed));
      if (packages.Count > 0)
        PublishEntries(stage.FullName, folder, registrations);

      return packages;
    }
    finally
    {
      stage.Delete(recursive: true);
    }
  }

  /// <summary>Maps the pinned Lite.Addins builder's local filenames to approved URLs and digests.</summary>
  private static void PublishEntries(string stage, string folder, Dictionary<string, Registration> registrations)
  {
    var feed = XDocument.Load(Path.Combine(stage, RootFeed));
    // <summary>Replace the package URL, preserving the separate website URL inside its header.</summary>
    foreach (var package in feed.Root!.Elements("Addin"))
    {
      var url = package.Element("Url") ?? throw new InvalidDataException("Missing package URL.");
      if (!registrations.Remove(url.Value, out var entry))
        throw new InvalidDataException($"Unregistered package {url.Value}.");

      url.Value = entry.PackageUrl;
      var header = package.Element("Addin") ?? throw new InvalidDataException("Missing add-in header.");
      var properties = header.Element("Properties") ?? throw new InvalidDataException("Missing feed properties.");
      properties.Elements("Property").Where(p => (string?)p.Attribute("name") == ChecksumProperty).Remove();
      properties.Add(new XElement("Property", new XAttribute("name", ChecksumProperty), entry.Sha256));
    }

    Require(registrations.Count == 0, "Missing published packages");
    feed.Save(Path.Combine(folder, RootFeed));

    var support = Path.Combine(stage, SupportDirectory);
    if (!Directory.Exists(support))
      return;

    var target = Directory.CreateDirectory(Path.Combine(folder, SupportDirectory));
    // <summary>Copy only extracted support files, never package archives or the generated HTML.</summary>
    foreach (var file in Directory.EnumerateFiles(support))
    {
      Require(!file.EndsWith(".mpack", StringComparison.OrdinalIgnoreCase), "Unexpected package in support files");
      File.Copy(file, Path.Combine(target.FullName, Path.GetFileName(file)));
    }
  }

  /// <summary>One channel and API version in the website catalog.</summary>
  record Feed(string Channel, string Platform, string Compatibility, string Url, List<CatalogPackage> Packages);
  /// <summary>Describes a release asset linked directly from the website.</summary>
  record CatalogPackage(string Id, string Name, string Version, string Author, string Description,
    string Category, string DownloadUrl, string Sha256);

  /// <summary>Validates the IDE API version in the registry filename.</summary>
  /// <returns>A cached expression matching the entire input.</returns>
  [GeneratedRegex(@"\A[0-9]+\.[0-9]+\z")]
  private static partial Regex CompatibilityRegex();

  /// <summary>Validates the add-in identifier used in package filenames.</summary>
  /// <returns>A cached expression matching the entire input.</returns>
  [GeneratedRegex(@"\A[A-Za-z0-9_]+(?:[.-][A-Za-z0-9_]+)*\z")]
  private static partial Regex AddinIdRegex();

  /// <summary>Validates the package version with two to four numeric components.</summary>
  /// <returns>A cached expression matching the entire input.</returns>
  [GeneratedRegex(@"\A[0-9]+(?:\.[0-9]+){1,3}\z")]
  private static partial Regex VersionRegex();

  /// <summary>Validates the public GitHub Release asset URL for a package.</summary>
  /// <returns>A cached expression matching the entire input.</returns>
  [GeneratedRegex(@"\Ahttps://github\.com/[\w-]+/[\w.-]+/releases/download/[\w.+-]+/[\w.+-]+\.mpack\z")]
  private static partial Regex ReleaseUrlRegex();

  /// <summary>Validates the hexadecimal SHA-256 digest supplied by a publisher.</summary>
  /// <returns>A cached expression matching the entire input.</returns>
  [GeneratedRegex(@"\A[a-fA-F0-9]{64}\z")]
  private static partial Regex Sha256Regex();

  /// <summary>Stops publication if a registration or generated entry fails validation.</summary>
  static void Require(bool condition, string detail)
  {
    if (!condition)
      throw new InvalidDataException($"Invalid registry entry: {detail}");
  }

  /// <summary>Identifies an approved package by release URL and checksum.</summary>
  record Registration(string Id, string Version, string Channel, string Platform, string PackageUrl, string Sha256);

}
