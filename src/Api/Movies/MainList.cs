using System.Globalization;
using Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Api.Movies;

/// <summary>The main list comes with the code, in tamil.csv. A change to that file is reviewed and released like any other.</summary>
public static class MainList
{
    /// <summary>Makes the database match the file. Runs with every release.</summary>
    public static async Task LoadAsync(AppDbContext db, CancellationToken ct)
    {
        var known = await db.Movies.ToDictionaryAsync(m => (m.Title, m.Year), ct);
        foreach (var movie in known.Values)
        {
            movie.Listed = false;
        }

        foreach (var (title, letters, year) in Read())
        {
            if (known.TryGetValue((title, year), out var movie))
            {
                movie.Listed = true;
            }
            else
            {
                db.Movies.Add(new Movie { Id = Guid.CreateVersion7(), Title = title, Letters = letters, Year = year, Listed = true });
            }
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>No title may contain a comma. A test checks the file.</summary>
    public static IEnumerable<(string Title, string Letters, int Year)> Read()
    {
        using var reader = new StreamReader(typeof(MainList).Assembly.GetManifestResourceStream("tamil.csv")!);
        reader.ReadLine();
        while (reader.ReadLine() is { } line)
        {
            var parts = line.Split(',');
            yield return (parts[0], parts[1], int.Parse(parts[2], CultureInfo.InvariantCulture));
        }
    }
}
