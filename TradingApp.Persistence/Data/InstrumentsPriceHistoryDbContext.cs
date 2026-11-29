namespace TradingApp.Persistence.Data;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System.Reflection;
using TradingApp.Persistence.Constants;
using TradingApp.Persistence.Entities.Instruments;

public class InstrumentsPriceHistoryDbContext : DbContext
{
    public InstrumentsPriceHistoryDbContext(DbContextOptions<InstrumentsPriceHistoryDbContext> options)
        : base(options)
    {
        this.ChangeTracker.AutoDetectChangesEnabled = false;
        // this.ChangeTracker.AutoDetectChangesEnabled = true;
    }

    public DbSet<PriceHistoryEntity> InstrumentsPriceHistory => Set<PriceHistoryEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PriceHistoryEntity>(entity =>
        {
            entity.HasKey(x => new { x.InstrumentId, x.Date });
        });

        modelBuilder.Entity<PriceHistoryEntity>()
           .HasIndex(x => x.Date);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                var propertyInfo = property.PropertyInfo;

                if (propertyInfo?.GetCustomAttribute<StringEnumAttribute>() != null)
                {
                    var enumType = property.ClrType;

                    var converterType = typeof(EnumToStringConverter<>)
                        .MakeGenericType(enumType);

                    var converter = (ValueConverter)Activator.CreateInstance(converterType)!;

                    property.SetValueConverter(converter);
                }
            }
        }
    }
}


// This factory is used for design-time services like migrations. It allows the tools to create an instance of the DbContext without having to rely on the application's dependency injection setup.
public class InstrumentsPriceHistoryDbContextFactory
    : IDesignTimeDbContextFactory<InstrumentsPriceHistoryDbContext>
{
    public InstrumentsPriceHistoryDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<InstrumentsPriceHistoryDbContext>();
        optionsBuilder.UseSqlite($"Data Source={SqlLiteDbPaths.InstrumentsPriceHistoryDBPath}");
        return new InstrumentsPriceHistoryDbContext(optionsBuilder.Options);
    }
}