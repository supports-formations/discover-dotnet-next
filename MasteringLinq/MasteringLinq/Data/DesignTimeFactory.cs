using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MasteringLinq.Data;

/// <summary>Utilisée uniquement par les outils `dotnet ef` (migrations, dbcontext optimize) — jamais à l'exécution.</summary>
public sealed class StarWarsContextFactory : IDesignTimeDbContextFactory<StarWarsContext>
{
    public StarWarsContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<StarWarsContext>()
            .UseSqlServer("Server=localhost,1433;Database=StarWarsTrade;User Id=sa;Password=StarWars_Pwd123!;TrustServerCertificate=True;Encrypt=False")
            .Options);
}
