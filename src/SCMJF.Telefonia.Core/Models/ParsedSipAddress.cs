namespace SCMJF.Telefonia.Core.Models;

public sealed record ParsedSipAddress(
    string RawValue,
    string? Scheme,
    string? User,
    string? Host,
    int? Port,
    IReadOnlyDictionary<string, string?> Parameters,
    IReadOnlyDictionary<string, string?> Headers);
