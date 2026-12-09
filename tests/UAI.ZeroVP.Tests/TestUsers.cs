namespace UAI.ZeroVP.Tests;

/// <summary>Fixed user identifiers shared by the tests.</summary>
internal static class TestUsers
{
    /// <summary>Text form of <see cref="Default"/> for raw JSON payloads.</summary>
    public const string DefaultText = "11111111-1111-1111-1111-111111111111";

    public static readonly Guid Default = Guid.Parse(DefaultText);
    public static readonly Guid Karel = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid Jana = Guid.Parse("33333333-3333-3333-3333-333333333333");
}
