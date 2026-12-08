using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskManagement.Domain.Entities;
using TaskManagement.Infrastructure.Persistence.Seeding;

namespace TaskManagement.Infrastructure.Persistence.Configurations;

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("Categories");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.Name).HasMaxLength(Category.NameMaxLength).IsRequired();

        // A name must be unique among active categories; a deleted name can be reused.
        builder.HasIndex(c => c.Name).IsUnique().HasFilter("[IsDeleted] = 0");

        builder.ConfigureSoftDelete();
        builder.HasData(DefaultCategories.All);
    }
}
