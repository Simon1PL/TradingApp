namespace TradingApp.Persistence.Data;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System.Reflection;
using TradingApp.Persistence.Constants;
using TradingApp.Persistence.Entities.Instruments;

public class InstrumentsBaseInfoDbContext : DbContext
{
    public InstrumentsBaseInfoDbContext(DbContextOptions<InstrumentsBaseInfoDbContext> options)
        : base(options)
    {
    }

    public DbSet<InstrumentBaseInfoEntity> InstrumentsBaseInfo => Set<InstrumentBaseInfoEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<InstrumentBaseInfoEntity>(entity =>
        {
            entity.HasKey(x => x.Id);
        });

        modelBuilder.Entity<InstrumentBaseInfoEntity>()
           .HasIndex(x => x.Ticker)
           .IsUnique();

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
public class InstrumentsBaseInfoDbContextFactory
    : IDesignTimeDbContextFactory<InstrumentsBaseInfoDbContext>
{
    public InstrumentsBaseInfoDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<InstrumentsBaseInfoDbContext>();
        optionsBuilder.UseSqlite($"Data Source={SqlLiteDbPaths.InstrumentsBaseInfoDBPath}");
        return new InstrumentsBaseInfoDbContext(optionsBuilder.Options);
    }
}