using System.Text.Json;

namespace CDSE.Core.Saves;

internal static class Embedded
{
    internal static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };
    internal static Stream Open(string name) => typeof(Embedded).Assembly.GetManifestResourceStream(name) ?? throw new InvalidDataException($"Missing resource {name}.");
    internal static T Load<T>(string name)
    {
        using var stream = Open(name);
        return JsonSerializer.Deserialize<T>(stream, Options)!;
    }
}
