using System.Globalization;
using Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Api.Movies;

/// <summary>The main list comes with the code, one file for each language. A change is reviewed and released like any other.</summary>
public static class MainList
{
    /// <summary>Makes the database match the files. Runs with every release.</summary>
    public static async Task LoadAsync(AppDbContext db, CancellationToken ct)
    {
        var known = await db.Movies.ToDictionaryAsync(m => (m.Title, m.Year), ct);
        foreach (var movie in known.Values)
        {
            movie.Listed = false;
        }

        foreach (var (language, title, letters, year) in Enum.GetValues<Language>().SelectMany(Read))
        {
            if (known.TryGetValue((title, year), out var movie))
            {
                movie.Listed = true;
                movie.Language = language;
            }
            else
            {
                db.Movies.Add(new Movie { Id = Guid.CreateVersion7(), Title = title, Letters = letters, Year = year, Language = language, Listed = true });
            }
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>No title may contain a comma. A test checks the file.</summary>
    public static IEnumerable<(Language Language, string Title, string Letters, int Year)> Read(Language language)
    {
        using var reader = new StreamReader(typeof(MainList).Assembly.GetManifestResourceStream($"{language}.csv".ToLowerInvariant())!);
        reader.ReadLine();
        while (reader.ReadLine() is { } line)
        {
            var parts = line.Split(',');
            yield return (language, parts[0], parts[1], int.Parse(parts[2], CultureInfo.InvariantCulture));
        }
    }
}
