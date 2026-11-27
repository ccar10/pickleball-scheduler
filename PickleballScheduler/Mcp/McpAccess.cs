using System.Security.Cryptography;
using System.Text;

namespace PickleballScheduler.Mcp;

/// <summary>Secret-URL key check for the MCP endpoint.</summary>
public static class McpAccess
{
    /// <summary>
    /// True only when a key is configured and the provided key matches it exactly
    /// (ordinal, case-sensitive, constant-time). No configured key = endpoint off.
    /// </summary>
    public static bool IsAuthorized(string? configuredKey, string? providedKey)
    {
        if (string.IsNullOrEmpty(configuredKey) || string.IsNullOrEmpty(providedKey)) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(configuredKey), Encoding.UTF8.GetBytes(providedKey));
    }
}
