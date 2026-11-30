using System;
using System.Collections.Generic;
using MasteringLinq.Models;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Data;

public partial class StarWarsContext : DbContext
{
    public StarWarsContext(DbContextOptions<StarWarsContext> options)
        : base(options)
    {
    }

    public virtual DbSet<Company> Companies { get; set; }

    public virtual DbSet<Faction> Factions { get; set; }

    public virtual DbSet<FactionPlanet> FactionPlanets { get; set; }

    public virtual DbSet<Good> Goods { get; set; }

    public virtual DbSet<Inhabitant> Inhabitants { get; set; }

    public virtual DbSet<Market> Markets { get; set; }

    public virtual DbSet<MarketGood> MarketGoods { get; set; }

    public virtual DbSet<Planet> Planets { get; set; }

    public virtual DbSet<PlanetSpecy> PlanetSpecies { get; set; }

    public virtual DbSet<Sector> Sectors { get; set; }

    public virtual DbSet<Species> Species { get; set; }

    public virtual DbSet<StarSystem> StarSystems { get; set; }

    public virtual DbSet<Starship> Starships { get; set; }

    public virtual DbSet<StarshipCargo> StarshipCargos { get; set; }

    public virtual DbSet<Trade> Trades { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
//        modelBuilder.Entity<Planet>().Navigation(p => p.Markets).AutoInclude();

        modelBuilder.Entity<Company>(entity =>
        {
            entity.HasOne(d => d.Headquarters).WithMany(p => p.Companies).OnDelete(DeleteBehavior.ClientSetNull);
        });

        modelBuilder.Entity<FactionPlanet>(entity =>
        {
            entity.HasOne(d => d.Faction).WithMany(p => p.FactionPlanets).OnDelete(DeleteBehavior.ClientSetNull);
        });

        modelBuilder.Entity<Inhabitant>(entity =>
        {
            entity.HasOne(d => d.Species).WithMany(p => p.Inhabitants).OnDelete(DeleteBehavior.ClientSetNull);
        });

        modelBuilder.Entity<MarketGood>(entity =>
        {
            entity.HasOne(d => d.Good).WithMany(p => p.MarketGoods).OnDelete(DeleteBehavior.ClientSetNull);
        });

        modelBuilder.Entity<PlanetSpecy>(entity =>
        {
            entity.HasOne(d => d.Species).WithMany(p => p.PlanetSpecies).OnDelete(DeleteBehavior.ClientSetNull);
        });

        modelBuilder.Entity<StarshipCargo>(entity =>
        {
            entity.HasOne(d => d.Good).WithMany(p => p.StarshipCargos).OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasOne(d => d.Market).WithMany(p => p.StarshipCargos).OnDelete(DeleteBehavior.ClientSetNull);
        });

        modelBuilder.Entity<Trade>(entity =>
        {
            entity.HasOne(d => d.Company).WithMany(p => p.Trades).OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasOne(d => d.Good).WithMany(p => p.Trades).OnDelete(DeleteBehavior.ClientSetNull);
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
