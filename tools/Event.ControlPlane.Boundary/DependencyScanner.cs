// ABOUTME: Parses project XML and NuGet locks to reject cross-repository dependencies.
// ABOUTME: Ignores comments and repository metadata, not malformed dependency documents.

using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Event.ControlPlane.Boundary;

public static class DependencyScanner
{
    public static void Scan(string root, bool isPublic)
    {
        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException(root);

        foreach (string file in Directory.EnumerateFiles(root, "*", new EnumerationOptions
                 { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false }))
        {
            string name = Path.GetFileName(file);
            if (name == "packages.lock.json")
            {
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file));
                ScanLock(document.RootElement, file, isPublic);
                continue;
            }

            if (!new[] { ".csproj", ".proj", ".props", ".targets", ".slnx" }.Contains(Path.GetExtension(file))
                && !name.Equals("nuget.config", StringComparison.OrdinalIgnoreCase))
                continue;

            using var reader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            XDocument xml = XDocument.Load(reader);
            foreach (XElement element in xml.Descendants())
            {
                string kind = element.Name.LocalName;
                IEnumerable<string> paths = kind switch
                {
                    "ProjectReference" => Attributes(element, "Include", "Update"),
                    "Project" => Attributes(element, "Path"),
                    "Import" => Attributes(element, "Project"),
                    "HintPath" or "RestoreSources" or "RestoreAdditionalProjectSources"
                        or "RestoreFallbackFolders" or "RestoreAdditionalProjectFallbackFolders" => [element.Value],
                    "add" when element.Parent?.Name.LocalName == "packageSources" => Attributes(element, "value"),
                    _ => []
                };
                foreach (string path in paths)
                {
                    string normalized = path.Replace('\\', '/');
                    bool crosses = isPublic
                        ? normalized.Contains("Event-Control-Plane", StringComparison.OrdinalIgnoreCase)
                        : Regex.IsMatch(normalized, @"(^|[^A-Za-z0-9_.-])Event/", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    if (crosses) Refuse(file);
                }

                if (kind is "PackageReference" or "PackageDownload")
                    foreach (string package in Attributes(element, "Include", "Update").SelectMany(value => value.Split(';')))
                        if (ForbiddenPackage(package.Trim(), isPublic)) Refuse(file);
            }
        }
    }

    private static IEnumerable<string> Attributes(XElement element, params string[] names) =>
        element.Attributes().Where(attribute => names.Contains(attribute.Name.LocalName)).Select(attribute => attribute.Value);

    private static bool ForbiddenPackage(string name, bool isPublic) => Regex.IsMatch(name,
        isPublic ? @"^(ISLAMU\.)?Event\.ControlPlane(\.|$)" : @"^(ISLAMU\.)?Event(\.|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static void ScanLock(JsonElement element, string file, bool isPublic)
    {
        if (!element.TryGetProperty("dependencies", out JsonElement frameworks) || frameworks.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"Malformed dependency lock: {file}");
        foreach (JsonProperty framework in frameworks.EnumerateObject())
            foreach (JsonProperty package in framework.Value.EnumerateObject())
            {
                string? type = package.Value.GetProperty("type").GetString();
                if (type is not ("Project" or "Direct" or "Transitive" or "CentralTransitive"))
                    throw new InvalidDataException($"Malformed dependency lock: {file}");
                if (type != "Project" && ForbiddenPackage(package.Name, isPublic)) Refuse(file);
            }
    }

    private static void Refuse(string file) =>
        throw new InvalidDataException($"Dependency crosses the repository boundary: {file}");
}
