namespace SCMJF.Telefonia.Core.Utilities;

public static class MacAddressNormalizer
{
    public static string Normalize(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var characters = new List<char>(12);
        foreach (var character in value)
        {
            if (char.IsAsciiHexDigit(character))
            {
                characters.Add(char.ToUpperInvariant(character));
                continue;
            }

            if (character is ':' or '-' or '.' || char.IsWhiteSpace(character))
            {
                continue;
            }

            throw new FormatException("O endereço MAC contém caracteres inválidos.");
        }

        var normalized = new string(characters.ToArray());
        if (normalized.Length != 12)
        {
            throw new FormatException("O endereço MAC deve conter exatamente 12 dígitos hexadecimais.");
        }

        return normalized;
    }

    public static string? NormalizeOrOriginal(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        try
        {
            return Normalize(value);
        }
        catch (FormatException)
        {
            return value.Trim();
        }
    }
}
