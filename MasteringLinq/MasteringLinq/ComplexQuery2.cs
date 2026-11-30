using Dapper;
using MasteringLinq.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace MasteringLinq;

/// <summary>
/// Requête « tableau de bord des compagnies » (lourde : agrège 6 M d'échanges + 3 M de cargaisons + 2 M de vaisseaux) :
///   Pour chaque RÉGION, le TOP 20 des compagnies rentables (marge = ventes − achats &gt; 0), ayant au moins un vaisseau
///   opérationnel, avec : ventes, achats, marge, nb d'échanges, nb de marchés distincts, nb de vaisseaux opérationnels,
///   capacité de fret, charge actuellement en soute, planète du siège, propriétaire et sa faction.
///
/// Trois implémentations, mêmes résultats attendus :
///   1. EF Core optimisé (AsNoTracking, agrégats poussés en SQL, projection directe vers un record, 1 seul aller-retour)
///   2. SQL pur  (ADO.NET : SqlCommand + SqlDataReader, lecture par ordinal)
///   3. Dapper   (même SQL, mapping automatique)
/// </summary>
public static class ComplexQuery2
{
    public sealed record Ligne(
        int Region, int Rang, int CompanyId, string Societe, string Siege,
        string? ProprietairePrenom, string? ProprietaireNom, string? Faction,
        decimal Ventes, decimal Achats, decimal Marge,
        int NbEchanges, int NbMarches, int NbVaisseaux, long CapaciteFret, long ChargeEnSoute);

    const int TopParRegion = 20;
    static readonly DateTime Debut = new(2023, 1, 1);
    static readonly DateTime Fin = new(2026, 1, 1);

    public static string SqlEf = "";

    // ═════════════════════════ 1. EF Core optimisé ═════════════════════════
    public static async Task<List<Ligne>> ViaEfAsync(DbContextOptions<StarWarsContext> options)
    {
        await using var db = new StarWarsContext(options);

        // Une seule passe sur Trades, agrégats conditionnels (SUM(CASE WHEN ...)), pas de chargement d'entités.
        var echanges = db.Trades.AsNoTracking()
            .Where(t => t.TradedAt >= Debut && t.TradedAt < Fin)
            .GroupBy(t => t.CompanyId)
            .Select(g => new
            {
                CompanyId = g.Key,
                Ventes = g.Sum(t => t.TradeType == 1 ? t.Quantity * t.UnitPrice : 0m),
                Achats = g.Sum(t => t.TradeType == 0 ? t.Quantity * t.UnitPrice : 0m),
                Nb = g.Count(),
                Marches = g.Select(t => t.MarketId).Distinct().Count()
            });

        var flotte = db.Starships.AsNoTracking()
            .Where(s => s.IsOperational)
            .GroupBy(s => s.CompanyId)
            .Select(g => new { CompanyId = g.Key, Nb = g.Count(), Capacite = g.Sum(s => (long)s.CargoCapacity) });

        var soute = db.StarshipCargos.AsNoTracking()
            .Where(c => c.Starship.IsOperational)
            .GroupBy(c => c.Starship.CompanyId)
            .Select(g => new { CompanyId = g.Key, Charge = g.Sum(c => (long)c.Quantity) });

        var compagnies =
            from c in db.Companies.AsNoTracking()
            join e in echanges on c.Id equals e.CompanyId
            join f in flotte on c.Id equals f.CompanyId
            join s in soute on c.Id equals s.CompanyId into souteGroup
            from s in souteGroup.DefaultIfEmpty()
            where e.Ventes - e.Achats > 0
            select new
            {
                c.Id,
                Societe = c.Name,
                Region = c.Headquarters.StarSystem.Sector.Region,
                Siege = c.Headquarters.Name,
                Prenom = c.OwnerInhabitant!.FirstName,
                Nom = c.OwnerInhabitant!.LastName,
                Faction = c.OwnerInhabitant!.Faction!.Name,
                e.Ventes,
                e.Achats,
                Marge = e.Ventes - e.Achats,
                e.Nb,
                e.Marches,
                Vaisseaux = f.Nb,
                f.Capacite,
                Charge = (long?)s.Charge ?? 0L
            };

        // Top N par région en LINQ « direct » : SelectMany corrélé sur les régions → CROSS APPLY.
        // ✘ Les 3 agrégats (Trades, Starships, StarshipCargos) sont RECALCULÉS pour chaque région.
        // (GroupBy(Region).SelectMany(Take) → ROW_NUMBER n'est pas traduisible sur cette source : essayé, exception.)
        var regions = db.Sectors.Select(x => x.Region).Distinct();
        var requete = regions.SelectMany(r => compagnies
                .Where(x => x.Region == r)
                .OrderByDescending(x => x.Marge).ThenBy(x => x.Id)
                .Take(TopParRegion))
            .OrderBy(x => x.Region).ThenByDescending(x => x.Marge).ThenBy(x => x.Id)
            .Select(x => new Ligne(x.Region, 0, x.Id, x.Societe, x.Siege, x.Prenom, x.Nom, x.Faction,
                                   x.Ventes, x.Achats, x.Marge, x.Nb, x.Marches, x.Vaisseaux, x.Capacite, x.Charge));

        SqlEf = requete.ToQueryString();
        var lignes = await requete.ToListAsync();

        // Pas de RANK() en LINQ : rang calculé côté client (20 lignes par région).
        return lignes.GroupBy(l => l.Region)
                     .SelectMany(g => g.Select((l, i) => l with { Rang = i + 1 }))
                     .ToList();
    }

    // ═════════════════ 1bis. EF Core optimisé en DEUX PHASES ═════════════════
    //  Phase 1 : classement LÉGER (Id, Région, Marge) de toutes les compagnies rentables — une seule passe sur Trades,
    //            sans COUNT(DISTINCT), vaisseaux testés par EXISTS ; top 20 par région calculé en mémoire.
    //  Phase 2 : détail des 120 gagnants seulement, via sous-requêtes corrélées (index IX_Trades_CompanyId...).
    public static async Task<List<Ligne>> ViaEfDeuxPhasesAsync(DbContextOptions<StarWarsContext> options)
    {
        await using var db = new StarWarsContext(options);

        // ── Phase 1 ──
        var marges = db.Trades.AsNoTracking()
            .Where(t => t.TradedAt >= Debut && t.TradedAt < Fin)
            .GroupBy(t => t.CompanyId)
            .Select(g => new
            {
                CompanyId = g.Key,
                Marge = g.Sum(t => t.TradeType == 1 ? t.Quantity * t.UnitPrice : 0m)
                      - g.Sum(t => t.TradeType == 0 ? t.Quantity * t.UnitPrice : 0m)
            })
            .Where(m => m.Marge > 0);

        var candidats = await (
            from c in db.Companies.AsNoTracking()
            join m in marges on c.Id equals m.CompanyId
            where c.Starships.Any(s => s.IsOperational)
            select new { c.Id, Region = c.Headquarters.StarSystem.Sector.Region, m.Marge }).ToListAsync();

        var gagnants = candidats
            .GroupBy(x => x.Region)
            .SelectMany(g => g.OrderByDescending(x => x.Marge).ThenBy(x => x.Id).Take(TopParRegion).Select((x, i) => (x.Id, x.Region, Rang: i + 1)))
            .ToList();
        var ids = gagnants.Select(g => g.Id).ToList();

        // ── Phase 2 ──
        var details = await db.Companies.AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .Select(c => new
            {
                c.Id,
                Societe = c.Name,
                Siege = c.Headquarters.Name,
                Prenom = c.OwnerInhabitant!.FirstName,
                Nom = c.OwnerInhabitant!.LastName,
                Faction = c.OwnerInhabitant!.Faction!.Name,
                Ventes = c.Trades.Where(t => t.TradedAt >= Debut && t.TradedAt < Fin).Sum(t => t.TradeType == 1 ? t.Quantity * t.UnitPrice : 0m),
                Achats = c.Trades.Where(t => t.TradedAt >= Debut && t.TradedAt < Fin).Sum(t => t.TradeType == 0 ? t.Quantity * t.UnitPrice : 0m),
                Nb = c.Trades.Count(t => t.TradedAt >= Debut && t.TradedAt < Fin),
                Marches = c.Trades.Where(t => t.TradedAt >= Debut && t.TradedAt < Fin).Select(t => t.MarketId).Distinct().Count(),
                Vaisseaux = c.Starships.Count(s => s.IsOperational),
                Capacite = c.Starships.Where(s => s.IsOperational).Sum(s => (long)s.CargoCapacity),
                Charge = c.Starships.Where(s => s.IsOperational).SelectMany(s => s.StarshipCargos).Sum(sc => (long)sc.Quantity)
            })
            .ToDictionaryAsync(x => x.Id);

        return gagnants.OrderBy(g => g.Region).ThenBy(g => g.Rang)
            .Select(g =>
            {
                var d = details[g.Id];
                return new Ligne(g.Region, g.Rang, d.Id, d.Societe, d.Siege, d.Prenom, d.Nom, d.Faction,
                                 d.Ventes, d.Achats, d.Ventes - d.Achats, d.Nb, d.Marches, d.Vaisseaux, d.Capacite, d.Charge);
            }).ToList();
    }

    // ═════════════════════════ SQL partagé (SQL pur + Dapper) ═════════════════════════
    const string Sql = """
        WITH Echanges AS (
            SELECT  t.CompanyId,
                    SUM(CASE WHEN t.TradeType = 1 THEN t.Quantity * t.UnitPrice ELSE 0 END) AS Ventes,
                    SUM(CASE WHEN t.TradeType = 0 THEN t.Quantity * t.UnitPrice ELSE 0 END) AS Achats,
                    COUNT(*)                     AS NbEchanges,
                    COUNT(DISTINCT t.MarketId)   AS NbMarches
            FROM    dbo.Trades t
            WHERE   t.TradedAt >= @Debut AND t.TradedAt < @Fin
            GROUP BY t.CompanyId
        ),
        Flotte AS (
            SELECT  s.CompanyId, COUNT(*) AS NbVaisseaux, SUM(CAST(s.CargoCapacity AS bigint)) AS CapaciteFret
            FROM    dbo.Starships s
            WHERE   s.IsOperational = 1
            GROUP BY s.CompanyId
        ),
        Soute AS (
            SELECT  s.CompanyId, SUM(CAST(sc.Quantity AS bigint)) AS ChargeEnSoute
            FROM    dbo.StarshipCargos sc
            JOIN    dbo.Starships s ON s.Id = sc.StarshipId
            WHERE   s.IsOperational = 1
            GROUP BY s.CompanyId
        ),
        Base AS (
            SELECT  c.Id AS CompanyId, c.Name AS Societe, sec.Region, p.Name AS Siege,
                    i.FirstName AS ProprietairePrenom, i.LastName AS ProprietaireNom, fa.Name AS Faction,
                    e.Ventes, e.Achats, e.Ventes - e.Achats AS Marge,
                    e.NbEchanges, e.NbMarches, f.NbVaisseaux, f.CapaciteFret,
                    ISNULL(so.ChargeEnSoute, 0) AS ChargeEnSoute
            FROM    dbo.Companies c
            JOIN    Echanges e        ON e.CompanyId  = c.Id
            JOIN    Flotte f          ON f.CompanyId  = c.Id
            LEFT JOIN Soute so        ON so.CompanyId = c.Id
            JOIN    dbo.Planets p     ON p.Id   = c.HeadquartersId
            JOIN    dbo.StarSystems ss ON ss.Id = p.StarSystemId
            JOIN    dbo.Sectors sec   ON sec.Id = ss.SectorId
            LEFT JOIN dbo.Inhabitants i ON i.Id = c.OwnerInhabitantId
            LEFT JOIN dbo.Factions fa   ON fa.Id = i.FactionId
            WHERE   e.Ventes - e.Achats > 0
        ),
        Classement AS (
            SELECT  b.*, ROW_NUMBER() OVER (PARTITION BY b.Region ORDER BY b.Marge DESC, b.CompanyId) AS Rang
            FROM    Base b
        )
        SELECT  Region, CAST(Rang AS int) AS Rang, CompanyId, Societe, Siege,
                ProprietairePrenom, ProprietaireNom, Faction,
                Ventes, Achats, Marge, NbEchanges, NbMarches, NbVaisseaux, CapaciteFret, ChargeEnSoute
        FROM    Classement
        WHERE   Rang <= @Top
        ORDER BY Region, Rang;
        """;

    // ═════════════════════════ 2. SQL pur (ADO.NET) ═════════════════════════
    public static async Task<List<Ligne>> ViaSqlPurAsync(string cs)
    {
        await using var cn = new SqlConnection(cs);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(Sql, cn) { CommandTimeout = 300 };
        cmd.Parameters.Add("@Debut", System.Data.SqlDbType.DateTime2).Value = Debut;
        cmd.Parameters.Add("@Fin", System.Data.SqlDbType.DateTime2).Value = Fin;
        cmd.Parameters.Add("@Top", System.Data.SqlDbType.Int).Value = TopParRegion;

        var res = new List<Ligne>(128);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            res.Add(new Ligne(
                r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetString(3), r.GetString(4),
                r.IsDBNull(5) ? null : r.GetString(5),
                r.IsDBNull(6) ? null : r.GetString(6),
                r.IsDBNull(7) ? null : r.GetString(7),
                r.GetDecimal(8), r.GetDecimal(9), r.GetDecimal(10),
                r.GetInt32(11), r.GetInt32(12), r.GetInt32(13), r.GetInt64(14), r.GetInt64(15)));
        }
        return res;
    }

    // ═════════════════════════ 3. Dapper ═════════════════════════
    public static async Task<List<Ligne>> ViaDapperAsync(string cs)
    {
        await using var cn = new SqlConnection(cs);
        var cmd = new CommandDefinition(Sql, new { Debut, Fin, Top = TopParRegion }, commandTimeout: 300);
        return (await cn.QueryAsync<Ligne>(cmd)).AsList();
    }

    // ═════════════════════════ Comparaison ═════════════════════════
    public static async Task RunAsync(string cs, DbContextOptions<StarWarsContext> options, bool afficherSql)
    {
        Console.WriteLine("Échauffement (JIT, plans de requête, cache de pages)...");
        var ef0 = await ViaEfDeuxPhasesAsync(options);
        var ef1 = await ViaEfAsync(options);
        var pur0 = await ViaSqlPurAsync(cs);
        var dap0 = await ViaDapperAsync(cs);
        if (afficherSql) Console.WriteLine("\n--- SQL généré par EF ---\n" + SqlEf + "\n");

        Console.WriteLine($"Identiques ? EF 2 phases=Pur : {Identiques(ef0, pur0)} | EF APPLY=Pur : {Identiques(ef1, pur0)} | Dapper=Pur : {Identiques(dap0, pur0)} ({pur0.Count} lignes)\n");

        const int N = 4;
        (string Nom, Func<Task<List<Ligne>>> F)[] approches =
        [
            ("EF v1 : CROSS APPLY", () => ViaEfAsync(options)),
            ("EF v2 : 2 phases", () => ViaEfDeuxPhasesAsync(options)),
            ("SQL pur (ADO.NET)", () => ViaSqlPurAsync(cs)),
            ("Dapper", () => ViaDapperAsync(cs)),
        ];
        var mesures = approches.ToDictionary(a => a.Nom, _ => new List<(long ms, double mo)>());
        Console.WriteLine($"Mesure : {N} itérations × {approches.Length} approches, ordre tournant...");
        for (int i = 0; i < N; i++)   // ordre tournant pour ne favoriser personne (cache SQL)
        {
            var ordre = approches.Skip(i % approches.Length).Concat(approches.Take(i % approches.Length));

            foreach (var (nom, f) in ordre)
            {
                GC.Collect(); GC.WaitForPendingFinalizers();
                long a0 = GC.GetTotalAllocatedBytes(true);
                var sw = Stopwatch.StartNew();
                await f();
                sw.Stop();
                mesures[nom].Add((sw.ElapsedMilliseconds, (GC.GetTotalAllocatedBytes(true) - a0) / 1_048_576.0));
            }
        }

        Console.WriteLine($"{"Approche",-22} {"min",7} {"médiane",8} {"max",7}   {"alloc. client (Mo)",18}");
        foreach (var (nom, v) in mesures)
        {
            var ms = v.Select(x => x.ms).Order().ToList();
            Console.WriteLine($"{nom,-22} {ms[0],5} ms {ms[ms.Count / 2],6} ms {ms[^1],5} ms   {v.Select(x => x.mo).Order().ElementAt(v.Count / 2),14:N2}");
        }

        Console.WriteLine("\nTop 5 de la région 0 :");
        foreach (var l in pur0.Where(l => l.Region == pur0[0].Region).Take(5))
            Console.WriteLine($"  #{l.Rang} {l.Societe,-34} marge {l.Marge,16:N0} | {l.NbEchanges,3} éch. | {l.NbVaisseaux} vaisseaux | {l.ProprietairePrenom} {l.ProprietaireNom} ({l.Faction ?? "sans faction"})");
    }

    static bool Identiques(List<Ligne> a, List<Ligne> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First == p.Second);
}
