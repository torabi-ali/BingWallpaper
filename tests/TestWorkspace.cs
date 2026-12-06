using DaywardGallery.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DaywardGallery.Tests;

internal sealed class TestWorkspace : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("DaywardGallery.Tests-");

    public string DirectoryPath => _directory.FullName;

    public string GetPath(string name) => Path.Combine(DirectoryPath, name);

    public ApplicationDbContext CreateDbContext(string databaseName = "DaywardGallery.db")
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = GetPath(databaseName),
            Pooling = false
        }.ToString();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connectionString).Options;
        return new ApplicationDbContext(options);
    }

    public void Dispose() => _directory.Delete(recursive: true);
}
