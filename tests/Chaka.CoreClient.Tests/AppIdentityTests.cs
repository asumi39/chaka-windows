using System.Reflection;
using System.Reflection.Emit;
using Xunit;

namespace Chaka.CoreClient.Tests;

public class AppIdentityTests
{
    [Fact]
    public void ResolveApplicationId_DefaultsWhenUnset()
    {
        Assert.Equal(AppIdentity.DefaultApplicationId, AppIdentity.ResolveApplicationId());
    }

    [Fact]
    public void ResolveApplicationId_UsesTrimmedEnvOverride()
    {
        Assert.Equal(
            "org.example.chaka",
            AppIdentity.ResolveApplicationId(envOverride: "  org.example.chaka  "));
    }

    [Fact]
    public void ResolveApplicationId_IgnoresBlankEnvOverride()
    {
        Assert.Equal(
            AppIdentity.DefaultApplicationId,
            AppIdentity.ResolveApplicationId(envOverride: "   "));
    }

    [Fact]
    public void ResolveApplicationId_ReadsAssemblyMetadata()
    {
        var ctor = typeof(AssemblyMetadataAttribute).GetConstructor([typeof(string), typeof(string)])!;
        var attrBuilder = new CustomAttributeBuilder(ctor, [AppIdentity.MetadataKey, "  org.example.chaka  "]);
        var dynAsm = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("ChakaAppIdentityTestDynamic"),
            AssemblyBuilderAccess.Run,
            [attrBuilder]);

        Assert.Equal("org.example.chaka", AppIdentity.ResolveApplicationId(assembly: dynAsm));
    }
}
