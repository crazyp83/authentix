using System.Text.Json;
using System.Text.Json.Serialization;
using Authentix.Core.Backends;
using Authentix.Core.GitHub;
using Authentix.Core.Library;
using Authentix.Core.Roms;

namespace Authentix.Core.Common;

[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    WriteIndented = true,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(GameLibraryDocument))]
[JsonSerializable(typeof(InstalledBackendsDocument))]
[JsonSerializable(typeof(RomProfileDocument))]
[JsonSerializable(typeof(RomSetManifest))]
[JsonSerializable(typeof(XtideUpstream))]
[JsonSerializable(typeof(IReadOnlyList<LaunchBoxEntry>))]
internal sealed partial class CoreJson : JsonSerializerContext;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(GitHubRelease))]
[JsonSerializable(typeof(List<GitHubRelease>))]
internal sealed partial class GitHubJson : JsonSerializerContext;
