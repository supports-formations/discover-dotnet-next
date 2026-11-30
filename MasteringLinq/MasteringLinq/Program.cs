using MasteringLinq.Data;
using MasteringLinq.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using System.Data.Common;
using System.Diagnostics;

const string Cs = "Server=localhost,1433;Database=StarWarsTrade;User Id=sa;Password=StarWars_Pwd123!;TrustServerCertificate=True;Encrypt=False;Connect Timeout=15";

var compteur = new CompteurSql();

// Démarrage à froid, modèle normal vs compilé :  dotnet run -c Release -- --coldstart
if (args.Contains("--coldstart-once")) { await MasteringLinq.ColdStartBenchmark.RunOnceAsync(args[^1]); return; }
if (args.Contains("--coldstart")) { await MasteringLinq.ColdStartBenchmark.OrchestrerAsync(10); return; }

// ToListAsync vs AsAsyncEnumerable :  dotnet run -c Release -- --stream
if (args.Contains("--stream"))
{
    await MasteringLinq.StreamingBenchmark.RunAsync(Cs);
    return;
}

// Requête très lourde : EF optimisé vs SQL pur vs Dapper :  dotnet run -c Release -- --complex2 [--sql]
if (args.Contains("--complex2"))
{
    var opts2 = new DbContextOptionsBuilder<StarWarsContext>().UseSqlServer(Cs, o => o.CommandTimeout(300)).Options;
    await MasteringLinq.ComplexQuery2.RunAsync(Cs, opts2, args.Contains("--sql"));
    return;
}

// Comparaison requête complexe LINQ vs Dapper :  dotnet run -c Release -- --complex
if (args.Contains("--complex"))
{
    var opts = new DbContextOptionsBuilder<StarWarsContext>().UseSqlServer(Cs, o => o.CommandTimeout(300)).Options;
    await MasteringLinq.ComplexQuery.RunAsync(Cs, opts);
    return;
}

StarWarsContext NewDb(bool afficherSql = false)
{
    var b = new DbContextOptionsBuilder<StarWarsContext>()
        .UseSqlServer(Cs, o => o.CommandTimeout(300))
        .AddInterceptors(compteur);
    if (afficherSql)
        b.LogTo(Console.WriteLine, new[] { DbLoggerCategory.Database.Command.Name }, LogLevel.Information)
         .EnableSensitiveDataLogging();            // montre les VALEURS des paramètres (jamais en production)
    return new StarWarsContext(b.Options);
}

// EXEMPLE 00 : 
// await Mesurer("exemple", async db => await db.Goods.CountAsync());

// EXEMPLE 01 : 
//await Mesurer("AVANT : Appel simple sans NoTracking", db =>
//{
//    Func<Good, bool> contrebande = g => g.IsContraband && g.BasePrice > 99_000;
//    return Task.FromResult(db.Goods.Where(contrebande).ToList().Count);
//}, afficherSql: true);

//await Mesurer("APRES : Appel simple avec NoTracking", db =>
//{
//    Func<Good, bool> contrebande = g => g.IsContraband && g.BasePrice > 99_000;
//    return Task.FromResult(db.Goods.AsNoTracking().Where(contrebande).ToList().Count);
//}, afficherSql: true);


// EXEMPLE 02 : 
//await Mesurer("AVANT : Func (filtre en mémoire)", db =>
//{
//    Func<Good, bool> contrebande = g => g.IsContraband && g.BasePrice > 99_000;
//    return Task.FromResult(db.Goods.AsNoTracking().Where(contrebande).ToList().Count);
//}, afficherSql: true);

//// ✔ Expression : traduite en WHERE
//await Mesurer("APRÈS : Expression (filtre en SQL)", async db =>
//{
//    System.Linq.Expressions.Expression<Func<Good, bool>> contrebande = g => g.IsContraband && g.BasePrice > 99_000;
//    return (await db.Goods.AsNoTracking().Where(contrebande).ToListAsync()).Count;
//}, afficherSql: true);

// EXEMPLE  03 : 
//// ❌ 4 énumérations de la même recette = 4 requêtes SQL, donc 4 parcours de la table Planets (3 M)
//await Mesurer("AVANT : Any + Count + Max + ToList", async db =>
//{
//    var q = db.Planets.AsNoTracking().Where(p => p.HasSpaceport && p.Population > 99_000_000_000);
//    var any = await q.AnyAsync();
//    var n = await q.CountAsync();
//    var max = await q.MaxAsync(p => p.Population);
//    var l = await q.ToListAsync();
//    return $"any={any} n={n} max={max} liste={l.Count}";
//}, afficherSql: true);

//// ✔ On exécute une fois, on exploite le résultat en mémoire
//await Mesurer("APRÈS : une exécution", async db =>
//{
//    var l = await db.Planets.AsNoTracking().Where(p => p.HasSpaceport && p.Population > 99_000_000_000).ToListAsync();
//    return $"any={l.Count > 0} n={l.Count} max={l.Max(p => p.Population)} liste={l.Count}";
//});

// EXEMPLE 04 :
// ❌ Le classique : Count() et Skip(i).First() réexécutés à CHAQUE tour de boucle
//await Mesurer("AVANT : boucle for", async db =>
//{
//    var q = db.Goods.AsNoTracking().Where(g => g.IsContraband).OrderBy(g => g.Id).Take(30);
//    decimal somme = 0;
//    for (var i = 0; i < await q.CountAsync(); i++)
//        somme += (await q.Skip(i).FirstAsync()).BasePrice;
//    return somme;
//});
//await Mesurer("APRÈS : boucle sur la liste", async db =>
//{
//    var l = await db.Goods.AsNoTracking().Where(g => g.IsContraband).OrderBy(g => g.Id).Take(30).ToListAsync();
//    decimal somme = 0;
//    for (var i = 0; i < l.Count; i++) somme += l[i].BasePrice;
//    return somme;
//});

// EXEMPLE 05 :
//// ❌ 1 M d'entités en mémoire avant le premier calcul
//await Mesurer("AVANT : ToListAsync", async db =>
//{
//    var tous = await db.Goods.AsNoTracking().ToListAsync();
//    return tous.Sum(g => g.BasePrice);
//});

//// ✔ Une ligne à la fois, sans suivi
//await Mesurer("APRÈS : streaming", async db =>
//{
//    decimal somme = 0;
//    await foreach (var g in db.Goods.AsNoTracking().AsAsyncEnumerable()) somme += g.BasePrice;
//    return somme;
//});

//// ✔ Si le suivi est indispensable : le vider par lots
//await Mesurer("APRÈS : tracking + Clear() par 10 000", async db =>
//{
//    decimal capital = 0; var i = 0;
//    await foreach (var c in db.Companies.AsAsyncEnumerable())
//    {
//        capital += c.Capital;
//        if (++i % 10_000 == 0) db.ChangeTracker.Clear();
//    }
//    return $"capital={capital:N0} entités suivies={db.ChangeTracker.Entries().Count():N0}";
//});

// EXEMPLE 06 :
//// ❌ Pipeline complet à chaque appel (2 000 lectures par clé)
//await Mesurer("AVANT : requête normale ×2000", async db =>
//{
//    long s = 0;
//    for (var i = 1; i <= 2000; i++) s += (await db.Goods.AsNoTracking().FirstOrDefaultAsync(g => g.Id == i))!.Id;
//    return s;
//});

//await Mesurer("APRÈS : requête compilée ×2000", async db =>
//{
//    long s = 0;
//    for (var i = 1; i <= 2000; i++) s += (await Requetes.GoodById(db, i))!.Id;
//    return s;
//});

// EXEMPLE 07 :
//await Mesurer("AVANT : EF.Constant ×2000", async db =>
//{
//    long s = 0;
//    for (var i = 1; i <= 2000; i++) { var id = i; s += (await db.Goods.AsNoTracking().Where(g => g.Id == EF.Constant(id)).FirstAsync()).Id; }
//    return s;
//});


//// ✔ Variable capturée = paramètre SQL = une seule forme
//await Mesurer("APRÈS : paramètre ×2000", async db =>
//{
//    long s = 0;
//    for (var i = 1; i <= 2000; i++) { var id = i; s += (await db.Goods.AsNoTracking().Where(g => g.Id == id).FirstAsync()).Id; }
//    return s;
//});

// EXEMPLE 08 :
//var rx = new System.Text.RegularExpressions.Regex("^Kyber .*steel$");
//await Mesurer("AVANT : Regex côté client", db =>
//    Task.FromResult(db.Goods.AsNoTracking().AsEnumerable().Count(g => rx.IsMatch(g.Name))), true);

//// ✔ Exprimer le critère avec une fonction traduite en SQL
//await Mesurer("APRÈS : EF.Functions.Like", db =>
//    db.Goods.CountAsync(g => EF.Functions.Like(g.Name, "Kyber %steel")), afficherSql: true);

// Exemple 09 :
// ❌ Le client fait le travail de SQL : top 5 des sociétés par valeur échangée en 2025
//var depuis = new DateTime(2025, 1, 1);
//await Mesurer("AVANT : GroupBy en C#", async db =>
//{
//    var l = await db.Trades.AsNoTracking().Where(t => t.TradedAt >= depuis)
//        .Select(t => new { t.CompanyId, t.Quantity, t.UnitPrice }).ToListAsync();
//    var top = l.GroupBy(t => t.CompanyId).Select(g => new { g.Key, V = g.Sum(t => t.Quantity * t.UnitPrice) })
//               .OrderByDescending(x => x.V).Take(5).ToList();
//    return $"n°1 = société {top[0].Key} ({top[0].V:N0})";
//}, afficherSql: true);

//await Mesurer("APRÈS : GroupBy en SQL", async db =>
//{
//    var top = await db.Trades.Where(t => t.TradedAt >= depuis)
//        .GroupBy(t => t.CompanyId)
//        .Select(g => new { g.Key, V = g.Sum(t => t.Quantity * t.UnitPrice) })
//        .OrderByDescending(x => x.V).Take(5).ToListAsync();
//    return $"n°1 = société {top[0].Key} ({top[0].V:N0})";
//}, afficherSql: true);


// Exemple 10 :
//await Mesurer("RÉFÉRENCE : normale ×10", async db =>
//{ var s = 0; for (var i = 0; i < 10; i++) s += await db.Trades.CountAsync(t => t.Quantity == 500 && t.TradeType == 1); return s; });

//await Mesurer("① CPU : compilée ×10", async db =>
//{ var s = 0; for (var i = 0; i < 10; i++) s += await Requetes2.CompterQte(db, 500); return s; });

// Exemple 11 :
//await Mesurer("AVANT : entité complète", async db =>
//    (await db.Inhabitants.Where(i => i.PlanetId < 50_000).ToListAsync()).Count, afficherSql: true);

//await Mesurer("APRÈS : projection", async db =>
//    (await db.Inhabitants.Where(i => i.PlanetId < 50_000)
//        .Select(i => new { i.FirstName, i.LastName }).ToListAsync()).Count, afficherSql: true);

// Exemple 12 :
//await Mesurer("AVANT : Include", async db =>
//    (await db.Planets.Include(p => p.Markets).Where(p => p.Id < 2_000).ToListAsync()).Count, afficherSql: true);

//await Mesurer("APRÈS : Select + sous-collection", async db =>
//    (await db.Planets.Where(p => p.Id < 2_000)
//        .Select(p => new { p.Name, Marches = p.Markets.Select(m => m.Name).ToList() }).ToListAsync()).Count, afficherSql: true);

// Exemple 13 : 
//await Mesurer("AVANT : N+1", async db =>
//{
//    var planetes = await db.Planets.AsNoTracking().Where(p => p.Id < 2_000).ToListAsync();
//    var total = 0;
//    foreach (var p in planetes)
//        total += (await db.Markets.AsNoTracking().Where(m => m.PlanetId == p.Id).ToListAsync()).Count;   // 1 requête par planète
//    return total;
//});

//await Mesurer("APRÈS : SelectMany", async db =>
//    (await db.Planets.AsNoTracking().Where(p => p.Id < 2_000)
//        .SelectMany(p => p.Markets, (p, m) => new { Planete = p.Name, Marche = m.Name }).ToListAsync()).Count, afficherSql: true);

// Exemple 14 :
//await Mesurer("AVANT : Skip(3 000 000)", async db =>
//    (await db.Inhabitants.AsNoTracking().OrderBy(i => i.Id).Skip(3_000_000).Take(50).ToListAsync()).Count, afficherSql: true);

//await Mesurer("APRÈS : keyset (Id > 3 000 000)", async db =>
//    (await db.Inhabitants.AsNoTracking().Where(i => i.Id > 3_000_000).OrderBy(i => i.Id).Take(50).ToListAsync()).Count, afficherSql: true);

// Exemple 15 : 
//await Mesurer("AVANT : Count() > 0", async db =>
//    await db.Trades.CountAsync(t => t.Quantity == 500) > 0, afficherSql: true);
//await Mesurer("APRÈS : Any", db => db.Trades.AnyAsync(t => t.Quantity == 500), afficherSql: true);

// Exemple 16 : 
//await Mesurer("AVANT : Except en mémoire", async db =>
//{
//    var toutes = await db.Planets.AsNoTracking().Where(p => p.Id < 300_000).Select(p => p.Id).ToListAsync();
//    var avecMarche = await db.Markets.AsNoTracking().Where(m => m.PlanetId < 300_000).Select(m => m.PlanetId).Distinct().ToListAsync();
//    return toutes.Except(avecMarche).Count();
//});

//await Mesurer("APRÈS : NOT EXISTS", db =>
//    db.Planets.Where(p => p.Id < 300_000 && !p.Markets.Any()).CountAsync(), afficherSql: true);


// Exemple 16 : 
//await Mesurer("AVANT : Aggregate en mémoire", db =>
//    Task.FromResult(db.Goods.AsNoTracking().AsEnumerable().Aggregate(0m, (acc, g) => acc + g.BasePrice)));
//await Mesurer("APRÈS : SumAsync", async db => await db.Goods.AsNoTracking().SumAsync(g => g.BasePrice));

// Exemple 17 : 
//await Mesurer("AVANT : GroupBy en mémoire", async db =>
//{
//    var l = await db.Inhabitants.AsNoTracking().Select(i => new { i.Gender, i.Credits }).ToListAsync();
//    var g = l.GroupBy(x => x.Gender).Select(x => new { x.Key, N = x.Count(), Moy = x.Average(y => y.Credits) }).ToList();
//    return string.Join(" | ", g.Select(x => $"{x.Key}: {x.N} / {x.Moy:N0}"));
//});

//await Mesurer("APRÈS : GroupBy SQL", async db =>
//{
//    var g = await db.Inhabitants.AsNoTracking().GroupBy(i => i.Gender)
//        .Select(x => new { x.Key, N = x.Count(), Moy = x.Average(y => y.Credits) }).ToListAsync();
//    return string.Join(" | ", g.Select(x => $"{x.Key}: {x.N} / {x.Moy:N0}"));
//}, afficherSql: true);

// Exemple 18 : 
//await Mesurer("AVANT : join en mémoire", async db =>
//{
//    var marches = await db.Markets.AsNoTracking().Where(m => m.IsBlackMarket && m.PlanetId < 300_000).ToListAsync();
//    var planetes = await db.Planets.AsNoTracking().Where(p => p.Id < 300_000).ToListAsync();
//    return marches.Join(planetes, m => m.PlanetId, p => p.Id, (m, p) => new { p.Name, Marche = m.Name }).Count();
//});

//await Mesurer("APRÈS : navigation", async db =>
//    (await db.Markets.AsNoTracking().Where(m => m.IsBlackMarket && m.PlanetId < 300_000)
//        .Select(m => new { m.Planet.Name, Marche = m.Name }).ToListAsync()).Count, afficherSql: true);

// Exemple 19 : 
//await Mesurer("AVANT : Union", async db =>
//{
//    var a = db.Trades.AsNoTracking().Where(t => t.TradeType == 0 && t.GoodId < 20_000).Select(t => t.Id);
//    var b = db.Trades.AsNoTracking().Where(t => t.TradeType == 1 && t.GoodId < 20_000).Select(t => t.Id);
//    return await a.Union(b).CountAsync();
//}, afficherSql: true);

//await Mesurer("APRÈS : Concat", async db =>
//{
//    var a = db.Trades.AsNoTracking().Where(t => t.TradeType == 0 && t.GoodId < 20_000).Select(t => t.Id);
//    var b = db.Trades.AsNoTracking().Where(t => t.TradeType == 1 && t.GoodId < 20_000).Select(t => t.Id);
//    return await a.Concat(b).CountAsync();
//}, afficherSql: true);

// Exemple 20 :
//await Mesurer("AVANT : Distinct", async db => (await db.Trades.AsNoTracking().Select(t => t.GoodId).Distinct().ToListAsync()).Count);
//await Mesurer("APRÈS : Any (EXISTS)", db => db.Goods.AsNoTracking().Where(g => g.Id < 200_000 && g.Trades.Any()).CountAsync(), afficherSql: true);

// Exemple 21 :
//var echanges = await NewDb().Trades.AsNoTracking().Take(1_000_000)
//    .Select(t => new { t.GoodId, t.TradeType, t.Quantity }).ToListAsync();

//await Mesurer("AVANT : GroupBy + Sum", db =>
//    Task.FromResult(echanges.GroupBy(t => t.TradeType).Select(g => (g.Key, S: g.Sum(t => (long)t.Quantity))).ToList().Count));

//await Mesurer("APRÈS : AggregateBy", db =>
//    Task.FromResult(echanges.AggregateBy(t => t.TradeType, 0L, (acc, t) => acc + t.Quantity).ToList().Count));

// Exemple 22 : 
//await using var db = NewDb(true);
//var q = db.Goods.TagWithCallSite().TagWith("demo-2.1")
//          .Where(g => g.IsContraband && g.Name.Contains("Kyber")).OrderBy(g => g.BasePrice).Take(10);
//Console.WriteLine(q.ToQueryString());

// Exemple 23  :
//await Mesurer("AVANT : Split côté client", db =>
//    Task.FromResult(db.Companies.AsNoTracking().AsEnumerable().Count(c => c.Name.Split(' ')[0].Length > 8)));

//await Mesurer("APRÈS : IndexOf traduit", db =>
//    db.Companies.AsNoTracking().CountAsync(c => c.Name.IndexOf(' ') > 8), afficherSql: true);

// Exemple 24 : 
//await Mesurer("AVANT : Year/Month sur la colonne", db =>
//    db.Trades.CountAsync(t => t.TradedAt.Year == 2025 && t.TradedAt.Month == 3), afficherSql: true);

//var debut = new DateTime(2025, 3, 1); var fin = debut.AddMonths(1);
//await Mesurer("APRÈS : intervalle", db => db.Trades.CountAsync(t => t.TradedAt >= debut && t.TradedAt < fin), afficherSql: true);

// Exemple 25 : 
//await MesurerReseau("AVANT : single query, 2 collections", async db =>
//    (await db.Goods.AsNoTracking().Where(g => g.Id <= 2_000)
//        .Include(g => g.Trades).Include(g => g.MarketGoods).ToListAsync()).Count);

//await MesurerReseau("APRÈS : AsSplitQuery", async db =>
//    (await db.Goods.AsNoTracking().Where(g => g.Id <= 2_000)
//        .Include(g => g.Trades).Include(g => g.MarketGoods).AsSplitQuery().ToListAsync()).Count);

// ❌ AsNoTracking + Include : une copie de la société par échange
//await Mesurer("AVANT : AsNoTracking + Include", async db =>
//{
//    var l = await db.Trades.AsNoTracking().Where(t => t.CompanyId <= 20_000).Include(t => t.Company).ToListAsync();
//    var distinctes = l.Select(t => t.Company).Distinct(ReferenceEqualityComparer.Instance).Count();
//    return $"{l.Count:N0} échanges, {distinctes:N0} objets Company distincts";
//});

//await Mesurer("APRÈS : AsNoTrackingWithIdentityResolution", async db =>
//{
//    var l = await db.Trades.AsNoTrackingWithIdentityResolution().Where(t => t.CompanyId <= 20_000).Include(t => t.Company).ToListAsync();
//    var distinctes = l.Select(t => t.Company).Distinct(ReferenceEqualityComparer.Instance).Count();
//    return $"{l.Count:N0} échanges, {distinctes:N0} objets Company distincts, suivies : {db.ChangeTracker.Entries().Count()}";
//});

// Exemple 26 : 
await Mesurer("AVANT : ToList puis traitement", async db =>
{
    var l = await db.Trades.AsNoTracking().Where(t => t.GoodId < 50_000).ToListAsync();
    return l.Sum(t => Lourd(t));
});

await Mesurer("APRÈS : flux + paquets parallèles", async db =>
{
    var total = 0L; var paquet = new List<Trade>(10_000);
    async Task Vider() { var p = paquet.ToArray(); paquet.Clear(); total += await Task.Run(() => p.AsParallel().Sum(Lourd)); }
    await foreach (var t in db.Trades.AsNoTracking().Where(t => t.GoodId < 50_000).AsAsyncEnumerable())
    { paquet.Add(t); if (paquet.Count == 10_000) await Vider(); }
    if (paquet.Count > 0) await Vider();
    return total;
});

static long Lourd(Trade t) { var h = 0L; for (var i = 0; i < 200; i++) h += (t.Id * 31 + i) % 7; return h; }

#region Mesures
async Task<T> MesurerReseau<T>(string nom, Func<StarWarsContext, Task<T>> action)
{
    await using var db = NewDb();
    await db.Database.OpenConnectionAsync();
    var cn = (SqlConnection)db.Database.GetDbConnection();
    cn.StatisticsEnabled = true; cn.ResetStatistics();
    compteur.Reset();
    var sw = Stopwatch.StartNew();
    var r = await action(db);
    sw.Stop();
    var s = cn.RetrieveStatistics();
    Console.WriteLine($"{nom,-50} {sw.ElapsedMilliseconds,7:N0} ms | SQL: {compteur.Requetes} req, {compteur.Lignes:N0} lignes |" +
                      $" {Convert.ToInt64(s["BytesReceived"]) / 1_048_576.0,7:N1} Mo reçus | {r}");
    return r;
}

async Task<T> Mesurer<T>(string nom, Func<StarWarsContext, Task<T>> action, bool afficherSql = false)
{
    await using var db = NewDb(afficherSql);
    compteur.Reset();
    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
    long a0 = GC.GetTotalAllocatedBytes(true);
    int g0 = GC.CollectionCount(0), g2 = GC.CollectionCount(2);

    var sw = Stopwatch.StartNew();
    var resultat = await action(db);
    sw.Stop();

    Console.WriteLine($"{nom,-52} {sw.ElapsedMilliseconds,7:N0} ms | {(GC.GetTotalAllocatedBytes(true) - a0) / 1_048_576.0,8:N1} Mo alloués" +
                      $" | GC0:{GC.CollectionCount(0) - g0} GC2:{GC.CollectionCount(2) - g2}" +
                      $" | SQL: {compteur.Requetes} req, {compteur.Lignes:N0} lignes | résultat: {resultat}");
    return resultat;
}

public sealed class CompteurSql : DbCommandInterceptor
{
    public int Requetes; public long Lignes;
    public void Reset() { Requetes = 0; Lignes = 0; }

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand c, CommandEventData e, InterceptionResult<DbDataReader> r)
    { Requetes++; return r; }
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand c, CommandEventData e, InterceptionResult<DbDataReader> r, CancellationToken ct = default)
    { Requetes++; return new(r); }
    public override InterceptionResult<int> NonQueryExecuting(DbCommand c, CommandEventData e, InterceptionResult<int> r)
    { Requetes++; return r; }
    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand c, CommandEventData e, InterceptionResult<int> r, CancellationToken ct = default)
    { Requetes++; return new(r); }
    public override InterceptionResult DataReaderDisposing(DbCommand c, DataReaderDisposingEventData e, InterceptionResult r)
    { Lignes += e.ReadCount; return r; }
}

// ✔ Requête compilée : à déclarer dans une classe statique (en bas de Program.cs)
public static class Requetes
{
    public static readonly Func<StarWarsContext, int, Task<Good?>> GoodById =
        EF.CompileAsyncQuery((StarWarsContext c, int id) =>
            c.Goods.AsNoTracking().FirstOrDefault(g => g.Id == id));
}

public static class Requetes2
{
    public static readonly Func<StarWarsContext, int, Task<int>> CompterQte =
        EF.CompileAsyncQuery((StarWarsContext c, int q) => c.Trades.Count(t => t.Quantity == q && t.TradeType == 1));
}
#endregion