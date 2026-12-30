using System.Reflection;

namespace Chaka.CoreClient;

/// <summary>
/// Resolves the reverse-DNS application identifier used for Windows AppUserModelID
/// without hardcoding private identifiers in public source control.
/// </summary>
public static class AppIdentity
{
    public const string DefaultApplicationId = "xyz.asumi.chaka";
    public const string MetadataKey = "Chaka.AppId";

    public static string ResolveApplicationId(Assembly? assembly = null, string? envOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(envOverride))
            return envOverride.Trim();

        if (assembly is not null)
        {
            foreach (var attr in assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
            {
                if (string.Equals(attr.Key, MetadataKey, StringComparison.Ordinal)
                    && !string.IsNullOrWhiteSpace(attr.Value))
                {
                    return attr.Value.Trim();
                }
            }
        }

        return DefaultApplicationId;
    }
}
