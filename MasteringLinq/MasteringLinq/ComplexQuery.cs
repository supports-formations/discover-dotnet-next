using Dapper;
using MasteringLinq.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace MasteringLinq;

/// <summary>
/// Requête métier :
///   « Pour chaque RÉGION de la galaxie, le TOP 3 des marchandises (hors contrebande) par chiffre d'affaires de VENTES
///     en 2025, avec le nombre d'échanges, le nombre de sociétés distinctes et le prix moyen. »
///
/// Chemin de jointure : Trades → Goods (filtre) et Trades → Markets → Planets → StarSystems → Sectors (région).
/// Difficultés : 5 jointures, double clé de GROUP BY, COUNT(DISTINCT), top-N PAR GROUPE (ROW_NUMBER), tri multi-colonnes.
/// </summary>
public static class ComplexQuery
{
    public sealed record Ligne(int Region, int Rang, int GoodId, string Marchandise, decimal ChiffreAffaires,
                               int NbEchanges, int NbSocietes, decimal PrixMoyen);

    public static string SqlGenere = "";
    static readonly DateTime Debut = new(2025, 1, 1);
    static readonly DateTime Fin = new(2026, 1, 1);

    // ───────────────────────────── EF Core + LINQ ─────────────────────────────
    public static async Task<List<Ligne>> ViaLinqAsync(DbContextOptions<StarWarsContext> options)
    {
        await using var db = new StarWarsContext(options);

        // 1) CA par (région, marchandise) — une seule passe sur les 6 M de lignes
        var parRegionEtBien = db.Trades.AsNoTracking()
            .Where(t => t.TradeType == 1 && t.TradedAt >= Debut && t.TradedAt < Fin && !t.Good.IsContraband)
            .GroupBy(t => new { t.Market.Planet.StarSystem.Sector.Region, t.GoodId })
            .Select(g => new
            {
                g.Key.Region,
                g.Key.GoodId,
                Ca = g.Sum(t => t.Quantity * t.UnitPrice),
                Nb = g.Count(),
                Societes = g.Select(t => t.CompanyId).Distinct().Count(),
                PrixMoyen = g.Average(t => t.UnitPrice)
            });

        // 2) Top 3 PAR région.
        //    ✘ parRegionEtBien.GroupBy(x => x.Region).SelectMany(g => g.OrderByDescending(x => x.Ca).Take(3))
        //      → non traduisible par EF Core (GroupBy sur un résultat déjà agrégé).
        //    ✔ Contournement : une ligne par région + SelectMany corrélé → CROSS APPLY (TOP 3 par région).
        var regions = db.Sectors.Select(s => s.Region).Distinct();
        var top3 = regions.SelectMany(r => parRegionEtBien
            .Where(x => x.Region == r)
            .OrderByDescending(x => x.Ca)
            .Take(3));

        // 3) Jointure avec Goods pour le nom, tri final
        var requete = (from x in top3
                            join good in db.Goods on x.GoodId equals good.Id
                            orderby x.Region, x.Ca descending
                            select new
                            {
                                x.Region, x.GoodId, good.Name, x.Ca, x.Nb, x.Societes, x.PrixMoyen
                            });
        SqlGenere = requete.ToQueryString();
        var lignes = await requete.ToListAsync();

        // Le rang n'existe pas en LINQ-to-SQL (pas de RANK()) : on le calcule côté client sur 3 lignes/région.
        return lignes
            .GroupBy(l => l.Region)
            .SelectMany(g => g.Select((l, i) => new Ligne(l.Region, i + 1, l.GoodId, l.Name, l.Ca, l.Nb, l.Societes, l.PrixMoyen)))
            .ToList();
    }

    // ─────────────────────────────── Dapper ───────────────────────────────────
    const string Sql = """
        WITH Ventes AS (
            SELECT  s.Region,
                    t.GoodId,
                    SUM(t.Quantity * t.UnitPrice)  AS ChiffreAffaires,
                    COUNT(*)                       AS NbEchanges,
                    COUNT(DISTINCT t.CompanyId)    AS NbSocietes,
                    AVG(t.UnitPrice)               AS PrixMoyen
            FROM    Trades t
            JOIN    Goods       g  ON g.Id  = t.GoodId
            JOIN    Markets     m  ON m.Id  = t.MarketId
            JOIN    Planets     p  ON p.Id  = m.PlanetId
            JOIN    StarSystems ss ON ss.Id = p.StarSystemId
            JOIN    Sectors     s  ON s.Id  = ss.SectorId
            WHERE   t.TradeType = 1
              AND   t.TradedAt >= @Debut AND t.TradedAt < @Fin
              AND   g.IsContraband = 0
            GROUP BY s.Region, t.GoodId
        ),
        Classement AS (
            SELECT  v.*,
                    ROW_NUMBER() OVER (PARTITION BY v.Region ORDER BY v.ChiffreAffaires DESC) AS Rang
            FROM    Ventes v
        )
        SELECT  c.Region, CAST(c.Rang AS int) AS Rang, c.GoodId, g.Name AS Marchandise,
                c.ChiffreAffaires, c.NbEchanges, c.NbSocietes, c.PrixMoyen
        FROM    Classement c
        JOIN    Goods g ON g.Id = c.GoodId
        WHERE   c.Rang <= 3
        ORDER BY c.Region, c.Rang;
        """;

    public static async Task<List<Ligne>> ViaDapperAsync(string connectionString)
    {
        await using var cn = new SqlConnection(connectionString);
        var cmd = new CommandDefinition(Sql, new { Debut, Fin }, commandTimeout: 300);
        // Mapping par NOM de colonne vers le constructeur du record.
        return (await cn.QueryAsync<Ligne>(cmd)).AsList();
    }

    // ─────────────────────────────── Comparaison ──────────────────────────────
    public static async Task RunAsync(string cs, DbContextOptions<StarWarsContext> options)
    {
        // Échauffement (JIT, plan de requête, cache de pages SQL) : non mesuré.
        await ViaLinqAsync(options);
        await ViaDapperAsync(cs);

        // 10 itérations en alternance : une seule mesure est trop bruitée (cache SQL, GC, ...).
        const int N = 10;
        var tLinqs = new List<long>(); var tDappers = new List<long>();
        List<Ligne> linq = [], dapper = [];
        for (int i = 0; i < N; i++)
        {
            var (l, tl) = await Chrono(() => ViaLinqAsync(options)); linq = l; tLinqs.Add(tl);
            var (d, td) = await Chrono(() => ViaDapperAsync(cs)); dapper = d; tDappers.Add(td);
        }
        long Med(List<long> v) => v.Order().ElementAt(v.Count / 2);
        long tLinq = Med(tLinqs), tDapper = Med(tDappers);
        Console.WriteLine($"LINQ   : min {tLinqs.Min()} / médiane {tLinq} / max {tLinqs.Max()} ms");
        Console.WriteLine($"Dapper : min {tDappers.Min()} / médiane {tDapper} / max {tDappers.Max()} ms");
        Console.WriteLine("\n--- SQL généré par EF ---\n" + SqlGenere + "\n");

        Console.WriteLine();
        Console.WriteLine($"{"Région",6} {"Rang",4}  {"Marchandise",-32} {"CA",18} {"Éch.",8} {"Soc.",6} {"Prix moy.",10}");
        foreach (var l in dapper)
            Console.WriteLine($"{l.Region,6} {l.Rang,4}  {l.Marchandise,-32} {l.ChiffreAffaires,18:N0} {l.NbEchanges,8:N0} {l.NbSocietes,6:N0} {l.PrixMoyen,10:N2}");

        Console.WriteLine();
        Console.WriteLine($"EF Core + LINQ : {tLinq,6:N0} ms, {linq.Count} lignes");
        Console.WriteLine($"Dapper         : {tDapper,6:N0} ms, {dapper.Count} lignes");
        Console.WriteLine($"Résultats identiques : {SontIdentiques(linq, dapper)}");
    }

    static bool SontIdentiques(List<Ligne> a, List<Ligne> b) =>
        a.Count == b.Count && a.Zip(b).All(p =>
            (p.First.Region, p.First.Rang, p.First.GoodId, p.First.ChiffreAffaires, p.First.NbEchanges, p.First.NbSocietes) ==
            (p.Second.Region, p.Second.Rang, p.Second.GoodId, p.Second.ChiffreAffaires, p.Second.NbEchanges, p.Second.NbSocietes));

    static async Task<(T, long)> Chrono<T>(Func<Task<T>> f)
    {
        var sw = Stopwatch.StartNew();
        var r = await f();
        return (r, sw.ElapsedMilliseconds);
    }
}
