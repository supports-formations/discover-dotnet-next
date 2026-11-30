using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Models;

[Index("HomeworldId", Name = "IX_Species_HomeworldId")]
public partial class Species
{
    [Key]
    public int Id { get; set; }

    [StringLength(100)]
    public string Name { get; set; } = null!;

    public int Classification { get; set; }

    [StringLength(60)]
    public string Language { get; set; } = null!;

    public int AverageLifespan { get; set; }

    [Column(TypeName = "decimal(6, 1)")]
    public decimal AverageHeightCm { get; set; }

    public bool IsSentient { get; set; }

    public int? HomeworldId { get; set; }

    [ForeignKey("HomeworldId")]
    [InverseProperty("Species")]
    public virtual Planet? Homeworld { get; set; }

    [InverseProperty("Species")]
    public virtual ICollection<Inhabitant> Inhabitants { get; set; } = new List<Inhabitant>();

    [InverseProperty("Species")]
    public virtual ICollection<PlanetSpecy> PlanetSpecies { get; set; } = new List<PlanetSpecy>();
}
