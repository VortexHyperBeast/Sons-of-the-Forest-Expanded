using RedLoader.Utils;

namespace ExpandedCore;

/// <summary>A dedicated server decides like any host, but nobody plays on it: no player, camera, menus or keys (docs/DEDICATED-SERVER.md).</summary>
internal static class Server
{
    public static bool IsDedicated { get; } = LoaderEnvironment.IsDedicatedServer;

    /// <summary>The world has loaded. Only needed where no player can tell.</summary>
    public static bool WorldIsUp { get; set; }
}
