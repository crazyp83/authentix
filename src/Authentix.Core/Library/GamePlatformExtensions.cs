namespace Authentix.Core.Library;

public static class GamePlatformExtensions
{
    public static string DisplayName(this GamePlatform platform) => platform switch
    {
        GamePlatform.MsDos => "MS-DOS",
        GamePlatform.Windows98 => "Windows 98",
        _ => platform.ToString(),
    };
}
