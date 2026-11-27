namespace PickleballScheduler.Mcp;

/// <summary>
/// Shortens full names to the club's "First L." style for connector-created events.
/// "Chris Caruso" → "Chris C."; "Mary Ann Smith" → "Mary S."; single or already-short names
/// are left alone. Players who would collide ("Chris Caruso", "Chris Cole") get more letters
/// of the last name ("Chris Ca.", "Chris Co."); a full last name gets no period. Identical
/// full names are left identical for the caller's "(2)" suffixing.
/// </summary>
public static class PlayerNameFormatter
{
    private static readonly HashSet<string> Suffixes = new(StringComparer.OrdinalIgnoreCase)
        { "Jr.", "Jr", "Sr.", "Sr", "II", "III", "IV" };

    private sealed record Parsed(string First, string? Last, string AsIs);

    public static List<string> ShortenAll(IReadOnlyList<string> names)
    {
        var parsed = names.Select(Parse).ToList();
        var prefixLength = new int[parsed.Count];
        Array.Fill(prefixLength, 1);

        // Collision groups: same first name + same initial, among shortenable names.
        var groups = parsed
            .Select((p, i) => (p, i))
            .Where(x => x.p.Last != null)
            .GroupBy(x => (x.p.First.ToLowerInvariant(), char.ToUpperInvariant(x.p.Last![0])));

        foreach (var group in groups)
        {
            var distinctLasts = group.Select(x => x.p.Last!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (distinctLasts.Count < 2) continue;

            var k = 1;
            var longest = distinctLasts.Max(l => l.Length);
            while (k < longest &&
                   distinctLasts.Select(l => Prefix(l, k)).Distinct(StringComparer.OrdinalIgnoreCase).Count() < distinctLasts.Count)
                k++;

            foreach (var (_, i) in group) prefixLength[i] = k;
        }

        return parsed.Select((p, i) => p.Last == null ? p.AsIs : Render(p.First, p.Last, prefixLength[i])).ToList();
    }

    private static Parsed Parse(string name)
    {
        // Booking-system tags like "(Guest)" or "[Waitlist]" aren't part of the name.
        name = System.Text.RegularExpressions.Regex.Replace(name, @"\([^)]*\)|\[[^\]]*\]", " ");

        // "Caruso, Chris" → "Chris Caruso".
        var comma = name.IndexOf(',');
        if (comma > 0 && comma < name.Length - 1)
            name = name[(comma + 1)..] + " " + name[..comma];

        var tokens = name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
        // Trailing markers such as "*" or "-" aren't a last name.
        while (tokens.Count > 1 && !char.IsLetter(tokens[^1][0])) tokens.RemoveAt(tokens.Count - 1);
        if (tokens.Count > 2 && Suffixes.Contains(tokens[^1])) tokens.RemoveAt(tokens.Count - 1);

        var asIs = string.Join(" ", tokens);
        if (tokens.Count < 2) return new Parsed(asIs, null, asIs);

        var last = tokens[^1];
        var alreadyShort = last.TrimEnd('.').Length == 1;
        return new Parsed(tokens[0], alreadyShort ? null : last, asIs);
    }

    private static string Prefix(string last, int k) => last.Length <= k ? last : last[..k];

    private static string Render(string first, string last, int k)
    {
        var prefix = Prefix(last, k);
        var shown = char.ToUpperInvariant(prefix[0]) + prefix[1..];
        return prefix.Length == last.Length ? $"{first} {shown}" : $"{first} {shown}.";
    }
}
