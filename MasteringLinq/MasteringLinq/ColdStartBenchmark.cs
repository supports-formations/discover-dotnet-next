using MasteringLinq.CompiledModels;
using MasteringLinq.Data;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace MasteringLinq;

/// <summary>
/// Démarrage à froid : modèle EF construit à l'exécution vs modèle compilé (dotnet ef dbcontext optimize).
/// Chaque mesure tourne dans un PROCESSUS SÉPARÉ : le modèle n'est construit qu'une fois par processus.
///   --coldstart        : orchestrateur (lance N processus par mode, en alternance, et affiche les médianes)
///   --coldstart-once X : une mesure (X = normal | compiled), ligne "COLD|..." sur la sortie standard
/// </summary>
public static class ColdStartBenchmark
{
    const string Cs = "Server=localhost,1433;Database=StarWarsTrade;User Id=sa;Password=StarWars_Pwd123!;TrustServerCertificate=True;Encrypt=False;Connect Timeout=15";

    // ───────────── une mesure (dans le processus enfant) ─────────────
    public static async Task RunOnceAsync(string mode)
    {
        var sw = Stopwatch.StartNew();
        var b = new DbContextOptionsBuilder<StarWarsContext>().UseSqlServer(Cs);
        if (mode == "compiled") b.UseModel(StarWarsContextModel.Instance);

        await using var db = new StarWarsContext(b.Options);
        _ = db.Model;                                           // force la construction / le chargement du modèle
        double modele = Lap(ref sw);
        Console.Error.WriteLine($"INFO|mode={mode}|type={db.Model.GetType().Name}|estCompile={ReferenceEquals(db.Model, StarWarsContextModel.Instance)}|entites={db.Model.GetEntityTypes().Count()}");

        await db.Database.OpenConnectionAsync();                // connexion + login SQL (identique dans les deux modes)
        double connexion = Lap(ref sw);

        await db.Goods.AsNoTracking().Where(g => g.Id == 1).Select(g => g.Name).FirstOrDefaultAsync();
        double premiere = Lap(ref sw);                          // traduction LINQ → SQL + exécution

        await db.Goods.AsNoTracking().Where(g => g.Id == 2).Select(g => g.Name).FirstOrDefaultAsync();
        double seconde = Lap(ref sw);                           // même forme de requête : plan EF en cache

        Console.WriteLine(FormattableString.Invariant($"COLD|{modele:F1}|{connexion:F1}|{premiere:F1}|{seconde:F1}"));
    }

    static double Lap(ref Stopwatch sw) { var ms = sw.Elapsed.TotalMilliseconds; sw.Restart(); return ms; }

    // ───────────── orchestrateur ─────────────
    public static async Task OrchestrerAsync(int passes)
    {
        string dll = typeof(ColdStartBenchmark).Assembly.Location;
        var mesures = new Dictionary<string, List<(double modele, double cnx, double q1, double q2, double mur)>>
        {
            ["normal"] = [], ["compiled"] = []
        };

        Console.WriteLine($"Démarrage à froid : {passes} processus par mode, en alternance (le 1er de chaque mode sert d'échauffement disque/cache et est ignoré)...");
        for (int i = 0; i <= passes; i++)
        {
            foreach (var mode in i % 2 == 0 ? new[] { "normal", "compiled" } : new[] { "compiled", "normal" })
            {
                var psi = new ProcessStartInfo("dotnet", $"\"{dll}\" --coldstart-once {mode}")
                { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
                var mur = Stopwatch.StartNew();
                using var p = Process.Start(psi)!;
                string sortie = await p.StandardOutputReader();
                await p.WaitForExitAsync();
                mur.Stop();

                var ligne = sortie.Split('\n').FirstOrDefault(l => l.StartsWith("COLD|"));
                if (ligne is null) { Console.WriteLine($"[{mode}] sortie inattendue :\n{sortie}"); continue; }
                if (i == 0) continue;                                          // échauffement ignoré
                var v = ligne.Trim().Split('|').Skip(1).Select(s => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                mesures[mode].Add((v[0], v[1], v[2], v[3], mur.Elapsed.TotalMilliseconds));
            }
        }

        double Med(IEnumerable<double> s) { var l = s.Order().ToList(); return l[l.Count / 2]; }
        Console.WriteLine();
        Console.WriteLine($"{"Phase (médiane)",-34} {"modèle normal",14} {"modèle compilé",15} {"écart",9}");
        void Ligne(string nom, Func<(double modele, double cnx, double q1, double q2, double mur), double> f)
        {
            var n = Med(mesures["normal"].Select(f)); var c = Med(mesures["compiled"].Select(f));
            Console.WriteLine($"{nom,-34} {n,11:N1} ms {c,12:N1} ms {c - n,+8:N1} ms");
        }
        Ligne("Construction / chargement du modèle", m => m.modele);
        Ligne("Ouverture de la connexion SQL", m => m.cnx);
        Ligne("1re requête (traduction + exécution)", m => m.q1);
        Ligne("2e requête (plan en cache)", m => m.q2);
        Ligne("Processus complet (mur, hors dotnet)", m => m.mur);
        Console.WriteLine($"\nMin/max du temps « modèle » : normal {mesures["normal"].Min(m => m.modele):N1}–{mesures["normal"].Max(m => m.modele):N1} ms, " +
                          $"compilé {mesures["compiled"].Min(m => m.modele):N1}–{mesures["compiled"].Max(m => m.modele):N1} ms ({passes} mesures chacun)");
    }

    static async Task<string> StandardOutputReader(this Process p) => await p.StandardOutput.ReadToEndAsync();
}
