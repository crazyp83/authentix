using System.Text.Json;
using Authentix.Core.Common;

namespace Authentix.Core.Roms;

public static class RomProfileCatalog
{
    public const string OfficialSet = "86box-official";
    public const string Xtide = "xtide";

    private static readonly Lazy<IReadOnlyList<RomProfile>> LazyBuiltIn = new(Load);

    public static IReadOnlyList<RomProfile> BuiltIn => LazyBuiltIn.Value;

    private static IReadOnlyList<RomProfile> Load()
    {
        using var stream = typeof(RomProfileCatalog).Assembly.GetManifestResourceStream("RomProfiles.json")
            ?? throw new InvalidOperationException("RomProfiles.json is not embedded.");
        return JsonSerializer.Deserialize(stream, CoreJson.Default.RomProfileDocument)!.Profiles;
    }
}
