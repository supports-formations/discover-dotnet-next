using MasteringLinq.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace MasteringLinq;

/// <summary>
/// ToListAsync() vs AsAsyncEnumerable() sur ~2 M de lignes de Trades (année 2025).
///   1. Temps, temps au premier élément, allocations
///   2. Mémoire vivante maximale
///   3. Consommateur lent : la requête reste active côté SQL Server (wait type ASYNC_NETWORK_IO)
///   4. Piège : filtrer APRÈS AsAsyncEnumerable() (côté client) au lieu d'avant (côté SQL)
///   5. Opérateur bloquant : ORDER BY sur index (flux immédiat) vs ORDER BY sans index (tri complet avant la 1re ligne)
/// </summary>
public static class StreamingBenchmark
{
    public sealed record Mini(long Id, int CompanyId, int Quantity, decimal UnitPrice);

    const string App = "MasteringLinqStream";
    static readonly DateTime Debut = new(2025, 1, 1);

    static StarWarsContext NewDb(string cs) => new(new DbContextOptionsBuilder<StarWarsContext>()
        .UseSqlServer(cs + ";Application Name=" + App, o => o.CommandTimeout(300)).Options);

    static IQueryable<Mini> Source(StarWarsContext db) => db.Trades.AsNoTracking()
        .Where(t => t.TradedAt >= Debut)
        .Select(t => new Mini(t.Id, t.CompanyId, t.Quantity, t.UnitPrice));

    public static async Task RunAsync(string cs)
    {
        Console.WriteLine("Échauffement...");
        await using (var db = NewDb(cs)) { await Source(db).Take(1000).ToListAsync(); }

        // ───────────────────────────── 1. Temps et allocations ─────────────────────────────
        Console.WriteLine("\n══ 1. Temps, premier élément, allocations (3 passes, médiane) ══");
        var liste = new List<(double total, double premier, double alloc, int gc2, long n)>();
        var flux = new List<(double total, double premier, double alloc, int gc2, long n)>();
        for (int i = 0; i < 3; i++)
        {
            liste.Add(await Mesurer(async db =>
            {
                var l = await Source(db).ToListAsync();
                return (l.Count, -1.0);                  // premier élément = après la fin
            }));
            flux.Add(await Mesurer(async db =>
            {
                long n = 0; double premier = -1; var sw = Stopwatch.StartNew();
                await foreach (var _ in Source(db).AsAsyncEnumerable())
                {
                    if (n++ == 0) premier = sw.Elapsed.TotalMilliseconds;
                }
                return (n, premier);
            }));
        }
        Console.WriteLine($"{"",-24} {"total",9} {"1er élément",12} {"alloué",10} {"GC2",4}  lignes");
        Afficher("ToListAsync", liste);
        Afficher("AsAsyncEnumerable", flux);

        // ───────────────────────────── 2. Mémoire vivante ─────────────────────────────
        Console.WriteLine("\n══ 2. Mémoire managée VIVANTE maximale (GC forcé, hors temps) ══");
        {
            GC.Collect(); var b0 = GC.GetTotalMemory(true);
            await using var db = NewDb(cs);
            var l = await Source(db).ToListAsync();
            var vive = (GC.GetTotalMemory(true) - b0) / 1_048_576.0;
            GC.KeepAlive(l);
            Console.WriteLine($"ToListAsync        : {vive,8:N1} Mo vivants ({l.Count:N0} objets en mémoire)");
        }
        {
            GC.Collect(); var b0 = GC.GetTotalMemory(true);
            await using var db = NewDb(cs);
            long n = 0, max = 0;
            await foreach (var _ in Source(db).AsAsyncEnumerable())
                if (++n % 200_000 == 0) max = Math.Max(max, GC.GetTotalMemory(true) - b0);
            Console.WriteLine($"AsAsyncEnumerable  : {max / 1_048_576.0,8:N1} Mo vivants au maximum ({n:N0} lignes lues)");
        }

        // ───────────────────────────── 3. Consommateur lent ─────────────────────────────
        Console.WriteLine("\n══ 3. Consommateur lent : pause de 500 ms toutes les 200 000 lignes ══");
        Console.WriteLine("   (échantillonnage de sys.dm_exec_requests toutes les 50 ms depuis une autre connexion)");
        await Surveille(cs, "ToListAsync puis traitement", async () =>
        {
            await using var db = NewDb(cs);
            var l = await Source(db).ToListAsync();     // la requête SQL est terminée ici
            for (int i = 1; i <= l.Count / 200_000; i++) await Task.Delay(500);
        });
        await Surveille(cs, "AsAsyncEnumerable + traitement", async () =>
        {
            await using var db = NewDb(cs);
            long n = 0;
            await foreach (var _ in Source(db).AsAsyncEnumerable())
                if (++n % 200_000 == 0) await Task.Delay(500);   // la requête SQL reste ouverte
        });

        // ───────────────────────────── 4. Piège du filtre côté client ─────────────────────────────
        Console.WriteLine("\n══ 4. Piège : filtre APRÈS AsAsyncEnumerable() (Quantity == 500) ══");
        {
            await using var db = NewDb(cs);
            var sw = Stopwatch.StartNew(); long lus = 0, gardes = 0;
            await foreach (var t in db.Trades.AsNoTracking()
                               .Where(t => t.TradedAt >= Debut && t.Quantity == 500)      // filtre traduit en WHERE
                               .Select(t => new Mini(t.Id, t.CompanyId, t.Quantity, t.UnitPrice))
                               .AsAsyncEnumerable()) { lus++; gardes++; }
            Console.WriteLine($"Where AVANT (SQL)   : {sw.ElapsedMilliseconds,6:N0} ms | {lus,10:N0} lignes transférées | {gardes:N0} gardées");
        }
        {
            await using var db = NewDb(cs);
            var sw = Stopwatch.StartNew(); long lus = 0, gardes = 0;
            await foreach (var t in Source(db).AsAsyncEnumerable()) { lus++; if (t.Quantity == 500) gardes++; }
            Console.WriteLine($"Filtre APRÈS (C#)   : {sw.ElapsedMilliseconds,6:N0} ms | {lus,10:N0} lignes transférées | {gardes:N0} gardées");
        }

        // ───────────────────────────── 5. Opérateur bloquant ─────────────────────────────
        Console.WriteLine("\n══ 5. Temps au premier élément : tri sur l'index clusterisé vs tri complet ══");
        await PremierElement(cs, "ORDER BY Id (index PK, pas de tri)", db => db.Trades.AsNoTracking().Where(t => t.TradedAt >= Debut).OrderBy(t => t.Id));
        await PremierElement(cs, "ORDER BY UnitPrice (tri complet)   ", db => db.Trades.AsNoTracking().Where(t => t.TradedAt >= Debut).OrderBy(t => t.UnitPrice).ThenBy(t => t.Id));
    }

    // ───────────────────────────── utilitaires ─────────────────────────────
    static async Task<(double total, double premier, double alloc, int gc2, long n)> Mesurer(Func<StarWarsContext, Task<(long n, double premier)>> f)
    {
        await using var db = NewDb(Cs);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long a0 = GC.GetTotalAllocatedBytes(true); int g2 = GC.CollectionCount(2);
        var sw = Stopwatch.StartNew();
        var (n, premier) = await f(db);
        sw.Stop();
        double total = sw.Elapsed.TotalMilliseconds;
        return (total, premier < 0 ? total : premier, (GC.GetTotalAllocatedBytes(true) - a0) / 1_048_576.0, GC.CollectionCount(2) - g2, n);
    }

    const string Cs = "Server=localhost,1433;Database=StarWarsTrade;User Id=sa;Password=StarWars_Pwd123!;TrustServerCertificate=True;Encrypt=False;Connect Timeout=15";

    static void Afficher(string nom, List<(double total, double premier, double alloc, int gc2, long n)> v)
    {
        double Med(Func<(double total, double premier, double alloc, int gc2, long n), double> s) => v.Select(s).Order().ElementAt(v.Count / 2);
        Console.WriteLine($"{nom,-24} {Med(x => x.total),6:N0} ms {Med(x => x.premier),9:N0} ms {Med(x => x.alloc),7:N0} Mo {Med(x => x.gc2),4:N0}  {v[0].n:N0}");
    }

    static async Task Surveille(string cs, string nom, Func<Task> travail)
    {
        using var cts = new CancellationTokenSource();
        var moniteur = Echantillonner(cs, cts.Token);
        var sw = Stopwatch.StartNew();
        await travail();
        sw.Stop();
        cts.Cancel();
        var (actif, reseau) = await moniteur;
        Console.WriteLine($"{nom,-32} durée totale {sw.Elapsed.TotalSeconds,5:N1} s | requête SQL active ≈ {actif * 0.05,5:N1} s" +
                          $" | dont en attente du client (ASYNC_NETWORK_IO) ≈ {reseau * 0.05,5:N1} s");
    }

    static async Task<(int actif, int reseau)> Echantillonner(string cs, CancellationToken ct)
    {
        int actif = 0, reseau = 0;
        await using var cn = new SqlConnection(cs + ";Application Name=MoniteurBench");
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(
            "SELECT r.wait_type FROM sys.dm_exec_sessions s JOIN sys.dm_exec_requests r ON r.session_id = s.session_id WHERE s.program_name = @app", cn);
        cmd.Parameters.AddWithValue("@app", App);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await using (var r = await cmd.ExecuteReaderAsync())
                    if (await r.ReadAsync())
                    {
                        actif++;
                        if (!r.IsDBNull(0) && r.GetString(0) == "ASYNC_NETWORK_IO") reseau++;
                    }
                await Task.Delay(50, ct);
            }
        }
        catch (OperationCanceledException) { }
        return (actif, reseau);
    }

    static async Task PremierElement(string cs, string nom, Func<StarWarsContext, IOrderedQueryable<MasteringLinq.Models.Trade>> q)
    {
        await using var db = NewDb(cs);
        var sw = Stopwatch.StartNew(); double premier = 0; long n = 0;
        await foreach (var _ in q(db).Select(t => new Mini(t.Id, t.CompanyId, t.Quantity, t.UnitPrice)).AsAsyncEnumerable())
            if (n++ == 0) premier = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"{nom} 1er élément : {premier,7:N0} ms | total : {sw.Elapsed.TotalMilliseconds,7:N0} ms | {n:N0} lignes");
    }
}
