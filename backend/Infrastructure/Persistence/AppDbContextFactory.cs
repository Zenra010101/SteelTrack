using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SteelTrack.Infrastructure.Persistence;

/// <summary>Design-time factory for <c>dotnet ef migrations</c> (PostgreSQL).</summary>
public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(
                Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
                ?? "Host=aws-1-ap-northeast-1.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.blvulduifeidvtbdieat;Password=ShanghaiSteelDatabase;SSL Mode=Require;Trust Server Certificate=true;")
            .Options;

        return new AppDbContext(options);
    }
}
