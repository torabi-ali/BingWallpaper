using DaywardGallery.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DaywardGallery.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.ApplyConfiguration(new ImageInfoConfiguration());

        base.OnModelCreating(builder);
    }

    public DbSet<ImageInfo> Images { get; set; }

    internal DbSet<BingPhotoMetadata> BingPhotoMetadata { get; set; }
}
