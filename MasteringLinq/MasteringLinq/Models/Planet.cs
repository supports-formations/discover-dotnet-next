using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Models;

[Index("StarSystemId", Name = "IX_Planets_StarSystemId")]
public partial class Planet
{
    [Key]
    public int Id { get; set; }

    public int StarSystemId { get; set; }

    [StringLength(100)]
    public string Name { get; set; } = null!;

    public int Climate { get; set; }

    public int Terrain { get; set; }

    public int DiameterKm { get; set; }

    public long Population { get; set; }

    [Column(TypeName = "decimal(4, 2)")]
    public decimal Gravity { get; set; }

    public bool HasSpaceport { get; set; }

    public DateOnly DiscoveredOn { get; set; }

    [InverseProperty("Headquarters")]
    public virtual ICollection<Company> Companies { get; set; } = new List<Company>();

    [InverseProperty("Planet")]
    public virtual ICollection<FactionPlanet> FactionPlanets { get; set; } = new List<FactionPlanet>();

    [InverseProperty("Planet")]
    public virtual ICollection<Inhabitant> Inhabitants { get; set; } = new List<Inhabitant>();

    [InverseProperty("Planet")]
    public virtual ICollection<Market> Markets { get; set; } = new List<Market>();

    [InverseProperty("Planet")]
    public virtual ICollection<PlanetSpecy> PlanetSpecies { get; set; } = new List<PlanetSpecy>();

    [InverseProperty("Homeworld")]
    public virtual ICollection<Species> Species { get; set; } = new List<Species>();

    [ForeignKey("StarSystemId")]
    [InverseProperty("Planets")]
    public virtual StarSystem StarSystem { get; set; } = null!;
}
